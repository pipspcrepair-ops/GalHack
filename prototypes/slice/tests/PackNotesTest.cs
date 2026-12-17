using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using Slice.Surface;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Items;
using Slice.Ui;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// F47: every gain and use of an item in the pack shows in the HUD's notices, one line with its name and count, a burst summed
/// into one. On a fresh world, through the game's own keys: crafting the Sleeper tool, gathering ore, TAKE ALL from a bag on the
/// ground, eating, and firing a gun until it reloads from the pack.
///
/// --shots=FOLDER (run windowed): pack-notes-gather.png, -eat.png and pack-notes.png, the lines on screen.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/PackNotesTest.tscn
/// </summary>
public partial class PackNotesTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    string _shots;
    bool _dying;

    public override void _Ready()
    {
        Backstop.Limit(8);
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (_game?.Suit != null && !_dying) _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    PlayerInventory Pack => _game.Pack;

    /// <summary>The lines up now for an item, gains (+) or uses (-).</summary>
    List<Notices.Notice> Lines(string id, int sign)
    {
        string name = _game.Zone.Data.Items.Item(id).Name;
        return _game.Notices.Shown.Where(n => n.Label == name && n.Value != null && n.Value.StartsWith(sign > 0 ? "+" : "-")).ToList();
    }

    /// <summary>Until the slot is empty: nothing from before is mistaken for the next step's line.</summary>
    IEnumerable<int> Clear() => _play.WaitFor(() => _game.Notices.Shown.Count == 0 && _game.Notices.Waiting == 0, 20);

    /// <summary>After a step: exactly one line for the item, its count the pack's own change since <paramref name="before"/>.</summary>
    IEnumerable<int> Reported(string what, string id, int before)
    {
        int sign = Math.Sign(Pack[id] - before);
        foreach (int x in _play.WaitFor(() => sign != 0 && Lines(id, sign).Count > 0, 6)) yield return x;
        int change = Pack[id] - before;
        var lines = sign == 0 ? new List<Notices.Notice>() : Lines(id, sign);
        string want = change.ToString("+0;-0");
        Check(change != 0 && lines.Count == 1 && lines[0].Value == want,
            $"{what}: one line \"{_game.Zone.Data.Items.Item(id).Name} {want}\" ({change} {id} in the pack; lines up: {string.Join(" | ", _game.Notices.Shown.Select(n => $"{n.Label} {n.Value}"))})");
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        _game.Zone.Wildlife.Frozen = true;
        Harness.TimeOfDay(_game.Zone, 0.4);
        Vector3 site = _play.FlatSpot(_game.Start, 40f, span: 12f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(site.X, site.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;

        // Crafting: the suit fabricator's Sleeper tool.
        foreach (int x in Clear()) yield return x;
        int had = Pack["sleeper-tool"];
        foreach (int x in _play.MakeTool()) yield return x;
        foreach (int x in Reported("crafting the Sleeper tool", "sleeper-tool", had)) yield return x;

        // Gathering: iron ore with the tool.
        foreach (int x in Clear()) yield return x;
        had = Pack["iron-ore"];
        foreach (int x in _play.Gather(DepositKind.Iron, had + 6)) yield return x;
        foreach (int x in Reported("gathering iron ore", "iron-ore", had)) yield return x;
        if (_shots != null) foreach (int x in Shot("pack-notes-gather.png")) yield return x;

        // Picking up: the ore set down in a bag on the ground, E on it and TAKE ALL.
        int slot = Enumerable.Range(0, Pack.Grid.Count).First(i => Pack.Grid[i].Item == "iron-ore");
        _game.Drop(Pack.Grid, slot);
        foreach (int x in Clear()) yield return x;
        Lootable bag = _game.Zone.Loot.All.Where(l => l.Storage.Count("iron-ore") > 0).OrderBy(l => l.Position.DistanceTo(_game.Survivor.WorldFeet)).First();
        had = Pack["iron-ore"];
        foreach (int x in _drive.LookAt(bag.Position + Vector3.Up * 0.2f, 6)) yield return x;
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(_game.Opened?.Loot == bag, "E on the bag on the ground opens it");
        foreach (int x in _drive.ClickWidget("box:take-all")) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        foreach (int x in Reported("TAKE ALL from the bag", "iron-ore", had)) yield return x;

        // Eating: food from toolbar slot 6, hungry.
        string food = _game.Zone.Data.Consumables.First(kv => kv.Value.Food > 0 && _game.Zone.Data.Items.Has(kv.Key)).Key;
        Pack.Add(food, 3);
        for (int i = 0; i < Pack.Grid.Count; i++)
            if (Pack.Grid[i].Item == food) Pack.Grid[i].Clear();
        Pack.Grid[5].Item = food;
        Pack.Grid[5].Count = 3;
        Pack.Grid.Reconcile();
        _game.Suit.Vitals.Food = _game.Suit.Sim.Data.Vitals.Food.Max * 0.2;
        foreach (int x in Clear()) yield return x;
        had = Pack[food];
        foreach (int x in _play.Select(5)) yield return x;
        _game.Controls.PrimaryPressed = true;
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (int x in Reported($"eating {food}", food, had)) yield return x;
        if (_shots != null) foreach (int x in Shot("pack-notes-eat.png")) yield return x;

        // Firing: shots until the gun reloads from the pack (an ammo item holds many rounds): one line for the take, none per shot.
        WeaponDef d = WeaponTest.Arm(_game, "tack-pistol", 30);
        Gun gun = _game.Local.Guns.GunFor(d);
        foreach (int x in Clear()) yield return x;
        had = Pack[d.Ammo];
        Vector3 Ahead()
        {
            Vector3 look = _game.Survivor.WorldLook();
            return _game.Survivor.WorldEye() + new Vector3(look.X, 0f, look.Z).Normalized() * 10f + Vector3.Down * 2f;
        }
        for (int i = 0; i < 120 && Pack[d.Ammo] == had; i++)
            foreach (int x in WeaponTest.Shoot(_drive, d, Ahead())) yield return x;
        foreach (int x in Reported($"firing the {d.Name}", d.Ammo, had)) yield return x;
        if (_shots != null) foreach (int x in Shot("pack-notes.png")) yield return x;

        // Dying: the bag is dropped, and the lines about a pack that's gone go with it (none queued for after respawn).
        foreach (int x in Clear()) yield return x;
        foreach (string id in new[] { "iron-ore", "stone", food, d.Ammo }) Pack.Add(id, 4);
        _dying = true;
        Lootable dropped = null;
        _game.Died += (s, _, b) => { if (s == _game.Local) dropped = b; };
        _game.Suit.Vitals.Health = 0;
        foreach (int x in _play.WaitFor(() => dropped != null, 10)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        var up = _game.Notices.Shown.Where(n => n.Kind is NoticeKind.Gained or NoticeKind.Used).Select(n => $"{n.Label} {n.Value}").ToList();
        Check(_game.Suit.Dead && dropped != null && up.Count == 0 && _game.Notices.Waiting == 0,
            $"dying drops the bag (dead {_game.Suit.Dead}, bag {dropped != null}) and no item line is up or queued (up: {string.Join(" | ", up)}; waiting {_game.Notices.Waiting})");        _game.QueueFree();
        yield return 0;
    }

    IEnumerable<int> Shot(string name)
    {
        foreach (int x in _drive.Wait(4)) yield return x;
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name));
    }
}
