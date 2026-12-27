using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Int3 = PoiGenerator.Gen.Int3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What a place gives up, each check set up where it begins. On a fresh world, its places as rolled (none whose people would
/// shoot): at a cache with something in it, E opens it beside the bag and TAKE ALL takes all of it into the bag, and the
/// emptied cache stays. In front of a hidden room's cracked panel, the crosshair names it, the Sleeper tool breaks it, and the
/// stash behind is gone to and looted. Salvage: the tool takes a piece of a room's dressing (the bag, or the fractions the tool owes
/// toward the next item, gain by it) and a block of a wall; and a wreck the flavour layer registers gives up its bill a share at a time.
/// Creatures held still (printed).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceLootTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class PlaceLootTest : FocusScene
{
    /// <summary>Places looked at for a cache or a hidden room.</summary>
    const int Scanned = 16;
    protected override double WatchdogMinutes => 10;

    protected override IEnumerable<int> Scenario()
    {
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, World)) yield return x;
        Game.Game game = seat.Game;
        var play = new Playthrough(game);
        GD.Print("  (TEST: creatures held still)");
        game.Zone.Wildlife.Frozen = true;
        foreach (int x in ToolInHand(play)) yield return x;
        List<PoiSite> places = Shuffled(game);

        PoiSite stocked = places.Where(s => s.Instance.Mood != Mood.Hostile).Take(Scanned).FirstOrDefault(s => Stocked(game, s) != null);
        if (stocked == null) new Wanted("cache with something in it").Lacked($"{World}, {Scanned} places");
        else foreach (int x in Cache(seat, play, stocked)) yield return x;

        // A hidden room is in a few of a world's places: every layout is looked at for one (their places are made only for those that have one).
        PoiSite hidden = places.Where(s => s.Layout.Extras.Secrets.Count > 0).FirstOrDefault(s => s.Instance.Mood != Mood.Hostile && Hidden(s) != null);
        if (hidden == null) new Wanted("hidden room with a stash").Lacked($"{World}, {places.Count} places");
        else foreach (int x in Panel(seat, play, hidden)) yield return x;

        if (seat.Place != null) foreach (int x in Salvage(seat)) yield return x;
        foreach (int x in Wreck(seat, play)) yield return x;
        game.QueueFree();
        yield return 0;
    }

    /// <summary>A place's cache that isn't hidden, has something in it, and has a cell to stand at it from.</summary>
    static LootCache Stocked(Game.Game game, PoiSite site)
    {
        var nav = Place.NavOf(game.Zone.Places.MemoryOf(site));
        return site.Instance.Caches.FirstOrDefault(c => !c.Secret && c.Items.Count > 0 && nav.AccessCell(c.Cell) is Int3);
    }

    /// <summary>A place's hidden room with a stash behind its panel.</summary>
    static SecretRoom Hidden(PoiSite site) =>
        site.Instance.Extras.Secrets.FirstOrDefault(s => site.Instance.Caches.Any(c => c.Secret && c.Module == s.Module));

    /// <summary>E on a container in reach and TAKE ALL: whether it opened, and how much was in it. The menu is shut after.</summary>
    static IEnumerable<int> Take(Driver drive, Playthrough play, Vector3 at, Slice.Items.Lootable loot, Action<bool, int, string> done)
    {
        foreach (int x in drive.LookAt(at, 8)) yield return x;
        string prompt = drive.Game.UsePrompt();
        if (prompt == "")
        {
            // (For a failure's line: what the look met instead.)
            Game.Game g = drive.Game;
            prompt = g.Zone.Look(g.Survivor, Game.Game.UseReach, GalHack.Physics.Engine.Mask.Use, out Slice.Game.LookHit met)
                ? $"(no prompt: the look met {(met.Thing is Wildlife.Creature c ? $"{c.Species.CommonName} ({(c.Dead ? "dead" : "alive")}, {g.Zone.Wildlife.WorldOf(c)})" : met.Thing?.GetType().Name ?? (met.Collider as Node)?.Name ?? "a body")} at {met.Distance:F2} m, {at.DistanceTo(g.Survivor.WorldEye()):F2} m to the aim; the eye at {g.Survivor.WorldEye()})"
                : $"(no prompt: the look met nothing, {at.DistanceTo(g.Survivor.WorldEye()):F2} m to the aim)";
        }
        int had = loot.Storage.Contents.Total;
        foreach (int x in drive.Tap(Key.E)) yield return x;
        foreach (int x in drive.Wait(2)) yield return x;
        bool opened = drive.Game.Opened?.Loot == loot && drive.Game.Menu.IsOpen;
        if (opened) foreach (int x in drive.ClickWidget("box:take-all")) yield return x;
        done(opened, had, prompt);
        foreach (int x in play.CloseMenu()) yield return x;
    }

    /// <summary>At a cache with something in it (the sleeper put at it): E opens it beside the bag, TAKE ALL empties it into the bag, and it stays.</summary>
    IEnumerable<int> Cache(PlaceSeat seat, Playthrough play, PoiSite site)
    {
        foreach (int x in seat.Arrive(site)) yield return x;
        if (seat.Place is not { } place) yield break;
        LootCache cache = Stocked(seat.Game, site);
        foreach (int x in seat.Put(place.Nav().AccessCell(cache.Cell).Value)) yield return x;
        Game.Game game = seat.Game;
        Slice.Items.Lootable loot = place.Memory.Caches[cache.Cell];
        int before = game.Pack.Storage.Contents.Total;
        (bool opened, int had, string prompt) = (false, 0, "");
        foreach (int x in Take(seat.Drive, play, place.WorldOf(cache.Cell, 0.4f), loot, (o, h, p) => (opened, had, prompt) = (o, h, p))) yield return x;
        Check(opened && had > 0 && loot.Storage.IsEmpty && game.Pack.Storage.Contents.Total >= before + had,
            $"'{prompt}': at a cache in the {site.Family.Id}, E opens it beside the bag; TAKE ALL takes its {had} items into the bag (now {game.Pack.Storage.Contents.Total - before} more, {loot.Storage.Contents.Total} left in it)");
        Check(game.Zone.Loot.All.Contains(loot), "the emptied cache stays where it stands (a place's containers never go)");
    }

    /// <summary>
    /// In front of a hidden room's cracked panel (the sleeper put on the nearest floor to it; the Bloom grown over the last of the
    /// way is cut, as a player would): its draft and the crosshair give it away, the Sleeper tool breaks it, and the stash behind
    /// is gone to and looted.
    /// </summary>
    IEnumerable<int> Panel(PlaceSeat seat, Playthrough play, PoiSite site)
    {
        foreach (int x in seat.Arrive(site)) yield return x;
        if (seat.Place is not { } place) yield break;
        (Game.Game game, Driver drive) = (seat.Game, seat.Drive);
        PoiInstance inst = place.Inst;
        SecretRoom secret = Hidden(site);
        Int3 out1 = place.FoundFrom(secret);
        // The panel's lowest cells: the one with open floor in front of it, if any.
        Int3 low = secret.WallCells.Where(c => c.Y == secret.WallCells.Min(w => w.Y)).OrderBy(c => inst.Blocks.Get(c + out1) is { IsAir: true } or { Type: BlockType.Scatter } ? 0 : 1).First();
        Int3 front = low + out1;
        var nav = place.Nav();
        var near = Enumerable.Range(0, 7 * 7 * 3).Select(i => front + new Int3(i % 7 - 3, i / 49 - 1, i / 7 % 7 - 3)).Where(nav.Standable).OrderBy(c => c.Manhattan(front)).ToList();
        if (near.Count == 0) { Fail($"a floor to stand on within 3 cells of the {site.Family.Id}'s hidden panel at {low}"); yield break; }
        foreach (int x in seat.Put(near[0])) yield return x;
        var walk = new PlaceWalk(game, drive);
        bool ok = near[0] == front;
        if (!ok) foreach (int x in walk.CutWay(place, front, v => ok = v)) yield return x;
        Vector3 wallMiddle = place.ToWorld(new Vector3(low.X + 0.5f, low.Y + 1.2f, low.Z + 0.5f));
        foreach (int x in drive.LookAt(wallMiddle, 8)) yield return x;
        string label = game.Tool.TargetLabel;
        // Furniture can stand before the panel: a player takes it away first.
        for (int i = 0; i < 4 && label != "CRACKED PANEL" && label != ""; i++)
        {
            string piece = label;
            foreach (int x in drive.HoldPrimary(wallMiddle, 300, () => game.Tool.TargetLabel != piece)) yield return x;
            foreach (int x in drive.Wait(2)) yield return x;
            label = game.Tool.TargetLabel;
        }
        foreach (int x in drive.HoldPrimary(wallMiddle, 90, () => place.Memory.Broken.Contains(secret))) yield return x;
        bool broken = place.Memory.Broken.Contains(secret) && secret.WallCells.All(c => inst.Blocks.Get(c).IsAir);
        Check(ok && label == "CRACKED PANEL" && broken, $"the {site.Family.Id}'s hidden room: its cracked panel ('{label}' by the crosshair, a draft through it) broken with the Sleeper tool{(ok ? "" : $" (the way to it stopped: {string.Join("; ", walk.Notes)})")}");
        if (!broken) yield break;
        // In through the hole to the stash, and looted.
        LootCache stash = inst.Caches.First(c => c.Secret && c.Module == secret.Module);
        Slice.Items.Lootable loot = place.Memory.Caches[stash.Cell];
        bool there = place.Nav().AccessCell(stash.Cell) is Int3;
        if (there) foreach (int x in walk.CutWay(place, place.Nav().AccessCell(stash.Cell).Value, v => there = v)) yield return x;
        (bool opened, int had, string said) = (false, 0, "");
        if (there) foreach (int x in Take(drive, play, place.WorldOf(stash.Cell, 0.4f), loot, (o, h, p) => (opened, had, said) = (o, h, p))) yield return x;
        Check(there && opened && had > 0 && loot.Storage.IsEmpty, $"into the hidden room, and its stash looted ({had} items{(there ? $"; '{said}', opened {opened}, {loot.Storage.Contents.Total} left" : $"; the way in stopped: {string.Join("; ", walk.Notes.TakeLast(2))}")})");
    }

    /// <summary>
    /// The Sleeper tool takes a place apart for materials (the sleeper put beside each): a piece of a room's dressing, gone from the
    /// room for items in the bag or fractions the tool owes toward the next; then a block of a wall, gone for good.
    /// </summary>
    IEnumerable<int> Salvage(PlaceSeat seat)
    {
        (Game.Game game, Driver drive, Place place) = (seat.Game, seat.Drive, seat.Place);
        var nav = place.Nav();
        var open = nav.Reachable(new PlaceWalk(game, drive).Here(place, nav));
        Int3? Beside(Int3 at) => open.Where(c => c.Y == at.Y && c.Manhattan(at) is >= 1 and <= 3).OrderBy(c => c.Manhattan(at)).Cast<Int3?>().FirstOrDefault();
        // A piece the crosshair meets from beside it (a furnished room can stand another piece in front of the nearest): of the
        // slightest the place has, the nearest (the tool wears dressing at its blast's rate, 5 hit points a second).
        DecoHit piece = null;
        Vector3 mid = default;
        foreach (DecoHit h in place.Pieces().Where(h => h.Room.Solid.Contains(h.Index)).OrderBy(h => PoiPlaces.HpOf(h.Piece)).ThenBy(h => h.Node.GlobalPosition.DistanceTo(game.Survivor.WorldFeet)).Take(8).ToList())
        {
            if (Beside(place.CellAt(h.Node.GlobalPosition)) is not Int3 stand) continue;
            foreach (int x in seat.Put(stand)) yield return x;
            mid = h.Node.GlobalPosition + Vector3.Up * MathF.Min(0.6f, h.Piece.Height * 0.5f);
            foreach (int x in drive.LookAt(mid, 10)) yield return x;
            if (game.Tool.PlaceHit?.Piece is DecoHit seen && seen.Room == h.Room && seen.Index == h.Index) { piece = h; break; }
            GD.Print($"  (the {h.Piece.Name} is behind something from beside it: '{game.Tool.TargetLabel}' by the crosshair; the next)");
        }
        if (piece == null) Fail($"a piece of the {seat.Site.Family.Id}'s dressing the crosshair meets from beside it");
        else
        {
            int bag = game.Pack.Storage.Contents.Total;
            double Carried() => game.Tool.Owed; // a small piece pays in fractions, owed by the tool until they make a whole item
            double carried = Carried();
            string label = "";
            int held = 0;
            foreach (int x in drive.HoldPrimary(mid, 3600, () => { held++; label = game.Tool.TargetLabel.Length > 0 ? game.Tool.TargetLabel : label; return !piece.Node.Visible; })) yield return x;
            Check(!piece.Node.Visible && game.Pack.Storage.Contents.Total + Carried() > bag + carried, $"the Sleeper tool salvages a {piece.Piece.Name} of {PoiPlaces.HpOf(piece.Piece):F0} hit points ('{label}' by the crosshair): {(piece.Node.Visible ? "still in the room" : "gone from the room")} after {held / 60f:F1} s of work, {game.Pack.Storage.Contents.Total - bag} items in the bag, {Carried() - carried:+0.##;-0.##;0} owed toward the next whole item");
        }
        // A block of a built wall at chest height beside a floor you can get to, that the crosshair meets from there (dressing can stand before the nearest).
        PoiInstance inst = place.Inst;
        var walls = open.OrderBy(c => c.Manhattan(place.CellAt(game.Survivor.WorldFeet))).SelectMany(c => Dirs.Horizontal.Select(d => (Stand: c, Wall: c + d.Vec() + Int3.Up)))
            .Where(w => inst.Blocks.Get(w.Wall) is { Type: BlockType.Cube } b && game.Zone.Places.Yield(b) != null).Take(8).ToList();
        Int3? wallCell = null;
        foreach (var (at, cell) in walls)
        {
            foreach (int x in seat.Put(at)) yield return x;
            foreach (int x in drive.LookAt(place.WorldOf(cell), 10)) yield return x;
            if (game.Tool.PlaceHit is { Piece: null } hit && hit.Cell == cell) { wallCell = cell; break; }
            GD.Print($"  (the wall block at {cell} is behind something from beside it: '{game.Tool.TargetLabel}' by the crosshair; the next)");
        }
        if (wallCell is not Int3 wall) { Fail($"a built wall beside a floor of the {seat.Site.Family.Id} the crosshair meets ({walls.Count} looked at; {inst.Layout.Family.Id} may be cut from the rock)"); yield break; }
        Block was = inst.Blocks.Get(wall);
        int had = game.Pack.Storage.Contents.Total;
        // Slowly, as any block that isn't ours (owner, 23 Dec: "we can slowly consume them"), whoever lives here: a peaceful place's first pulse is
        // taken as an attack. Then the rest of it but the last few pulses' worth, as set-up.
        foreach (int x in drive.HoldPrimary(place.WorldOf(wall), 30)) yield return x;
        float before = place.Memory.BlockDamage.GetValueOrDefault(wall);
        foreach (int x in drive.HoldPrimary(place.WorldOf(wall), 240, () => inst.Blocks.Get(wall).IsAir)) yield return x;
        float worn = place.Memory.BlockDamage.GetValueOrDefault(wall) - before;
        Check(!inst.Blocks.Get(wall).IsAir && worn is >= 17f and <= 23f, $"held 4 s on a wall of the {seat.Site.Family.Id} the Sleeper tool wears it about 5 hit points a second ({worn:F1} of {BlockInfo.HitPoints(was):F0}, {place.Memory.Town?.People.Count ?? 0} people there, core {place.Claim})");
        GD.Print("  (set-up: the rest of it worked off, all but two pulses)");
        place.Memory.BlockDamage[wall] = BlockInfo.HitPoints(was) - 1.5f;
        foreach (int x in drive.HoldPrimary(place.WorldOf(wall), 120, () => inst.Blocks.Get(wall).IsAir)) yield return x;
        Check(inst.Blocks.Get(wall).IsAir && place.Memory.Modified, $"and a {was.Material.ToString().ToLowerInvariant()} block of the wall comes away, finite: {BlockInfo.HitPoints(was)} hit points worked through ({game.Pack.Storage.Contents.Total - had} items, {game.Zone.Places.Salvaged} pieces salvaged)");
    }

    /// <summary>A wreck the POI agent's flavour layer registers (set down for the test outside the bunker, printed): finite, taken a share at a time.</summary>
    IEnumerable<int> Wreck(PlaceSeat seat, Playthrough play)
    {
        (Game.Game game, Driver drive) = (seat.Game, seat.Drive);
        game.Survivor.PlaceOutside((game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in drive.UntilSettled()) yield return x;
        GD.Print("  (set-up: a registered wreck's hull set down in front of the sleeper, each share of it a second and a half's work)");
        var hull = new StaticBody3D { Name = "Hull", CollisionLayer = Layers.World, CollisionMask = 0 };
        hull.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2f, 2f, 2f) } });
        hull.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2f, 2f, 2f) } });
        game.Zone.AddChild(hull);
        Vector3 hullAt = game.Survivor.WorldEye() + game.Survivor.WorldLook() with { Y = 0f } * 3.5f;
        hull.GlobalPosition = hullAt;
        bool emptied = false;
        var wreck = new SalvageSite { Name = "Hauler", Body = hull, Left = new GalHack.Items.Bill().Add("iron-bar", 12).Add("copper-wire", 6), Shares = 3, HitPoints = game.Zone.Data.Rules.Tool.Lightning.BlockPerSecond * 1.5f, Emptied = _ => emptied = true };
        game.Zone.Places.AddSalvage(wreck);
        foreach (int x in drive.Wait(5)) yield return x;
        int had = game.Pack.Storage.Contents.Total, bars = game.Pack["iron-bar"], wire = game.Pack["copper-wire"];
        foreach (int x in play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        foreach (int x in drive.HoldPrimary(hullAt, 300, () => emptied)) yield return x;
        Check(emptied && game.Pack["iron-bar"] - bars >= 12 && game.Pack["copper-wire"] - wire >= 6, $"the salvage hook: a registered wreck gives up its bill a share at a time, and is empty after ({game.Pack.Storage.Contents.Total - had} items)");
    }
}
