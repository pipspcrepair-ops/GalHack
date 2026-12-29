using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Ui;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The tile table, through the game's own keys and mouse on a fresh world: with armour in hand the shape key opens it
/// on a page per shape family, every listed shape a tile on one of them; the page key turns to the next family; a tile
/// clicked is the shape built in and shuts the table, and the table opens again on that page with it lit. A door in
/// hand has its sizes in every style on it; a healing booth its styles; a weapon the weapons' pages (fixed guns, turrets, heavy
/// turrets), one tile each, the one clicked what goes down. With --shot=FILE (run windowed, so the icons
/// render) it saves the table open on the slopes, rounds and connectors pages, its icons drawn: FILE-slopes.png and so on.
///   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/TileTableTest.tscn
/// </summary>
public partial class TileTableTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    TileTable Tiles => _game.Menu.Tiles;

    public override void _Ready()
    {
        Backstop.Limit(12);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"-- {_game.World} --");
        _game.Zone.Wildlife.Frozen = true;
        Catalogue cat = _game.Zone.Data.Catalogue;

        string armour = _play.BlockItem("iron-plated"), door = _play.BlockItem("door-plain-1x2x1"), booth = _play.BlockItem("healing-booth"), gun = _play.BlockItem("gun-gatling");
        foreach (var id in new[] { armour, door, booth, gun }) _game.Pack.Add(id, 20);
        foreach (int x in _play.ToToolbar(armour, 1)) yield return x;
        foreach (int x in _play.ToToolbar(door, 2)) yield return x;
        foreach (int x in _play.ToToolbar(booth, 3)) yield return x;
        foreach (int x in _play.ToToolbar(gun, 4)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        foreach (int x in _play.Select(1)) yield return x;

        // The shape key: a page per family, every listed shape on one, opened on the page of the shape in hand.
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        var families = cat.ShapeFamilies;
        var pages = Tiles.Visible ? Tiles.Pages : Array.Empty<TilePage>();
        Check(Tiles.Visible && _game.Menu.IsOpen && pages.Count == families.Count && pages.Select(p => p.Name).SequenceEqual(families.Select(f => f.Name)),
            $"the shape key opens the tile table with armour in hand, a page per shape family ({pages.Count} of {families.Count})");
        Check(Tiles.Picked == "cube" && pages[Tiles.Page].Tiles.Any(t => t.Id == "cube"), $"it opens on the page of the shape in hand, lit ({Tiles.Picked}, page {Tiles.Page})");

        // Every shape is a tile: page by page with the page key, each tile is on the table to click.
        var reached = new HashSet<string>();
        var turns = new List<string>();
        var stuck = new List<string>();
        for (int k = 0; k < pages.Count; k++)
        {
            foreach (int x in _drive.Wait(1)) yield return x;
            foreach (Tile t in pages[Tiles.Page].Tiles)
                if (_game.Menu.RectOf($"tile:{t.Id}") != null) reached.Add(t.Id);
            int before = Tiles.Page;
            foreach (int x in _drive.Tap(Key.N)) yield return x;
            foreach (int x in _drive.Wait(1)) yield return x;
            string first = pages[Tiles.Page].Tiles[0].Id, turn = $"{pages[before].Name} to {pages[Tiles.Page].Name}";
            turns.Add(turn);
            if (Tiles.Page != (before + 1) % pages.Count || _game.Menu.RectOf($"tile:{first}") == null || _game.Menu.RectOf($"tile:{pages[before].Tiles[0].Id}") != null) stuck.Add(turn);
        }
        Check(pages.Count > 1 && turns.Count == pages.Count && stuck.Count == 0,
            $"the page key turns to the next family every time, its tiles on the table ({turns.Count} turns: {string.Join(", ", turns)}){(stuck.Count > 0 ? "; not: " + string.Join(", ", stuck) : "")}");
        var listed = families.SelectMany(f => f.Shapes).Select(s => s.Id).ToList();
        Check(listed.Count > 0 && listed.All(reached.Contains),
            $"every listed shape is a tile on the table ({reached.Count} of {listed.Count}){(listed.Any(id => !reached.Contains(id)) ? "; not: " + string.Join(", ", listed.Where(id => !reached.Contains(id))) : "")}");

        var cut = pages.SelectMany(p => p.Tiles).Where(t => TileTable.Label(t.Label).Lines.Any(l => l.EndsWith("..."))).Select(t => t.Label).ToList();
        Check(cut.Count == 0, $"every tile's label fits whole, on one line or two{(cut.Count > 0 ? "; cut: " + string.Join(", ", cut) : "")}");

        // Pick one on another page: it is the shape built in, and the table shuts.
        int slopes = families.ToList().FindIndex(f => f.Shapes.Any(s => s.Id == "slope-2-low"));
        while (Tiles.Page != slopes) foreach (int x in _drive.Tap(Key.N)) yield return x;
        foreach (int x in _drive.ClickWidget("tile:slope-2-low")) yield return x;
        Check(!Tiles.Visible && !_game.Menu.IsOpen && _game.Builder.Shape.Id == "slope-2-low", $"a tile clicked is the shape built in, and the table shuts ({_game.Builder.Shape.Id})");

        // Opened again: the page it was on, the shape lit; the shape key shuts it.
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Tiles.Visible && Tiles.Page == slopes && Tiles.Picked == "slope-2-low", $"opened again, the table is on that page with that shape lit (page {Tiles.Page}, {Tiles.Picked})");
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shot=")) is string shot)
            foreach (string family in new[] { "slopes", "rounds", "connectors" })
            {
                // Turned to the page, then the shot: FILE-family.png.
                int page = families.ToList().FindIndex(f => f.Id == family);
                while (Tiles.Page != page) foreach (int x in _drive.Tap(Key.N)) yield return x;
                foreach (int x in _drive.Wait(10)) yield return x;
                string file = System.IO.Path.ChangeExtension(shot[7..], null) + $"-{family}.png";
                Error err = GetViewport().GetTexture().GetImage().SavePng(file);
                GD.Print(err == Error.Ok ? $"saved {file}" : $"could not save {file}: {err}");
            }
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!Tiles.Visible && !_game.Menu.IsOpen, "the shape key shuts it again");

        // A door: its sizes, one page; the one picked is what goes down.
        foreach (int x in _play.Select(2)) yield return x;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        BlockType doorType = cat.Type("door-plain-1x2x1");
        // Its sizes in A, then in each of its other styles (B, C), keyed as a blueprint names them.
        var sizes = Enumerable.Range(0, doorType.StyleCount)
            .SelectMany(st => cat.VariantsOf(doorType).Select(v => st == 0 ? v.Id : $"{v.Id}/{v.Styles[st].StyleId}")).ToList();
        Check(Tiles.Visible && Tiles.Pages.Count == 1 && Tiles.Pages[0].Tiles.Select(t => t.Id).SequenceEqual(sizes),
            $"a door in hand: the table has its sizes in every style ({string.Join(", ", Tiles.Pages.SelectMany(p => p.Tiles).Select(t => t.Id))})");
        foreach (int x in _drive.ClickWidget("tile:door-plain-2x2x1")) yield return x;
        Check(!Tiles.Visible && _game.Builder.Picked(doorType) == "door-plain-2x2x1", $"and the size clicked is the one that goes down ({_game.Builder.Picked(doorType)})");

        // A device with styles and one size (a healing booth): its styles, A first.
        foreach (int x in _play.Select(3)) yield return x;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Tiles.Visible && Tiles.Pages.Count == 1 && Tiles.Pages[0].Tiles.Select(t => t.Label).SequenceEqual(new[] { "A", "B", "C" }),
            $"a device with styles (a healing booth) has them on its table, A first ({string.Join(", ", Tiles.Pages.SelectMany(p => p.Tiles).Select(t => t.Label))})");
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;

        // A weapon: the weapons' pages, a tile for each weapon; the one clicked is what goes down.
        foreach (int x in _play.Select(4)) yield return x;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        BlockType gatling = cat.Type("gun-gatling");
        var weapons = cat.Types.Skip(1).Where(t => t.Page != null).ToList();
        string Listed() => string.Join("; ", Tiles.Pages.Select(p => $"{p.Name}: {string.Join(" ", p.Tiles.Select(t => t.Id))}"));
        Check(Tiles.Visible && Tiles.Pages.Select(p => p.Name).SequenceEqual(new[] { "FIXED GUNS", "TURRETS", "HEAVY TURRETS" })
              && Tiles.Pages.SelectMany(p => p.Tiles).Select(t => t.Id).OrderBy(i => i).SequenceEqual(weapons.SelectMany(t => t.StyleOrder.Select(k => Catalogue.StyledKey(t, k))).OrderBy(i => i))
              && Tiles.Pages.All(p => p.Tiles.All(t => cat.Type(t.Id.Split('/')[0]).Page == p.Name)),
            $"a weapon in hand: fixed guns, turrets and heavy turrets, a tile for each in each of its styles ({Listed()})");
        Check(_game.Builder.Picked(gatling) == "gun-gatling/bare" && Tiles.Picked == "gun-gatling/bare" && Tiles.Pages[0].Tiles.GroupBy(t => t.Id.Split('/')[0]).All(g => g.First().Id.Split('/').Last() is "bare" or "blades" && g.Any(t => t.Id == g.Key)),
            $"a fixed gun goes down on feet till another is picked, that tile the first of its own and lit ({_game.Builder.Picked(gatling)}, {Tiles.Picked} lit)");
        foreach (int x in _drive.ClickWidget("page:2")) yield return x;
        foreach (int x in _drive.ClickWidget("tile:turret-artillery")) yield return x;
        Check(!Tiles.Visible && _game.Builder.Picked(gatling) == "turret-artillery", $"and the weapon clicked on a page is the one that goes down ({_game.Builder.Picked(gatling)})");
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
