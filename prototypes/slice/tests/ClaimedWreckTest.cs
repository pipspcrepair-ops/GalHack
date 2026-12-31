using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using PlanetSurface.Poi;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using PhysicsSandbox.Bridges;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Wrecks adrift are found as they were left (T4.3; DESIGN.md, "Find things as you left them": "freeing a world and making it again
/// undoes nothing"): in another star's orbit one wreck is claimed with a core, a few blocks taken out of it and one added; another is cut
/// and not claimed; a third is emptied, a piece of its dressing taken off and one painted; the rest are let be.
/// The sleeper folds home, that system is put away, and folds back: each is there once as it was left, and only
/// what was changed is kept by a record, whole on the disk. A crashed hulk on the ground there the same, one piece claimed and one cut
/// (<c>--part=ground</c> alone); wrecks changed by one touch each, there and back three times, one of them destroyed (<c>--part=touch</c> alone); a second hulk destroyed before
/// there was any record of it, with the first; and a claimed wreck flown off isn't made again where it was found (<c>--part=flown</c> alone).
///
/// The shortcuts, printed: the ship set down whole (Harness); the core set by the claim's own rule, with no hand on it; the blocks taken
/// out and added by the structure's, the cargo and the dressing by the wreck's; the hulk set down where it is by its world's own rule.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ClaimedWreckTest.tscn   (-Window -Extra '--shots=dir': pictures before and after)
/// </summary>
public partial class ClaimedWreckTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game _game;
    Driver _drive;
    Spaceflight Flight => _game.Spaceflight;

    /// <summary>A wreck as it stands: whose, its blocks, its dressing and where it is.</summary>
    sealed record Left(ulong Id, string Name, bool Ours, bool Core, Dictionary<Int3, string> Blocks, List<string> Dressing, GalHack.Items.Bill Cargo, N.Vector3 At, N.Quaternion Turn, Func<Vector3, Vector3, Vector3> Copy);

    /// <summary>How far a wreck lies from where another look at it had it, m, and how far turned, degrees, each in the frame of the body it goes along with. A place on a world
    /// and the same place a lap round it are one.</summary>
    static (float Off, float Turned) Apart(Left a, Left b) => (a.Copy(b.At.ToGodot(), a.At.ToGodot()).DistanceTo(a.At.ToGodot()), Mathf.RadToDeg(a.Turn.ToGodot().Normalized().AngleTo(b.Turn.ToGodot().Normalized())));

    /// <summary>What comes back lies within this of where it was left, m and degrees.</summary>
    const float Off = 0.05f, Askew = 0.1f;

    /// <summary>A block as a wreck is compared by: what it is, and whether it is broken.</summary>
    static string Said(Structure s, in Block b) => s.TypeOf(b).Id + (b.Broken ? " broken" : "");

    static Left Of(Vessel v) => new(v.Id, v.Name, v.IsPlayers, v.Structure.Core != null, v.Structure.Blocks().ToDictionary(b => b.pos, b => Said(v.Structure, b.block)),
        v.Decos.Select(d => $"{d.Piece} at {d.Anchor}, {string.Join(" ", d.Coats.Select(c => c?.Base.ToString("x6") ?? "-"))}").OrderBy(x => x, StringComparer.Ordinal).ToList(), v.Cargo(),
        v.Lies().At, v.Lies().Turn, v.Zone.NearestCopy);

    protected override IEnumerable<int> Scenario()
    {
        string part = Arg("part");
        if (World.WithNeighbour().FirstOrDefault() is not { } world) { Fail("no start with a star in the fold drive's reach"); yield break; }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = part is null or "ground" ? world with { Places = new[] { HulkTest.Want(Arg("variant") is string pose ? int.Parse(pose) : null) } } : world, LedgerFolder = Path.Combine(OS.GetUserDataDir(), "claimed-wreck-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the wrecks, not the body");
        int home = Flight.StarHere;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        int star = Flight.Stars.Galaxy.Neighbours(home, (float)ship.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next()).First();
        if (Arg("part") == "ours") Overfill();
        GetTree().PhysicsFrame += Watch;
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        // (Where the wrecks are cut, one with a shut door is left out: it is let be but for that door.)
        bool doors = part is null or "orbit";
        Vessel Doored() => _game.Orbit.Wrecks.Where(w => ShutDoor(w) != null).OrderBy(w => w.Structure.Count).ThenBy(w => w.Id).FirstOrDefault();
        List<Vessel> Wrecks() => _game.Orbit.Wrecks.Where(w => w.Structure.Count > 30 && !(doors && w == Doored())).OrderBy(w => w.Id).ToList();
        PlanetSurface.Skies.Orbiter round = null;
        PoiSite hulk = part is null or "ground" ? _game.Surface.Planet.Pois.FirstOrDefault(p => p.Layout != null && PoiGenerator.Gen.CapitalHull.Of(p.Layout) != null) : null;
        GD.Print($"  at {Flight.Stars.Galaxy.Name(star)}: {_game.Orbit.Name} holds {_game.Orbit.Wrecks.Count()} wrecks");
        // Four, for one of them to be let be beside the three that are changed; where no orbit here has as many, the one with the most.
        int want = part is null or "orbit" ? 4 : part == "touch" ? 3 : 2, most = Wrecks().Count;
        PlanetSurface.Skies.Orbiter best = null;
        for (int i = 0; (Wrecks().Count < want || doors && Doored() == null || part == "ours" && round == null) && i < Flight.SystemHere.Bodies.Count; i++)
        {
            if (Flight.SystemHere.Bodies[i].Spec is not { HighGravity: false }) continue; // (the test's ship is loaded for flights, not to climb off a heavy world)
            round = Flight.SystemHere.Bodies[i];
            foreach (int x in _drive.Harness.Arrive(round)) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
            GD.Print($"  round {round.Name}: {_game.Orbit.Name} holds {_game.Orbit.Wrecks.Count()} wrecks");
            if (Wrecks().Count > most && (!doors || Doored() != null)) (most, best) = (Wrecks().Count, round);
        }
        if ((Wrecks().Count < want || doors && Doored() == null) && best != null && best != round)
        {
            round = best;
            foreach (int x in _drive.Harness.Arrive(round)) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        }
        Vessel forced = doors ? Doored() : null; // (chosen once, before any is cut)
        var found = Wrecks();
        if (found.Count < Math.Min(want, 3)) throw new InvalidOperationException($"SET-UP MISS: no orbit round {Flight.Stars.Galaxy.Name(star)} holds {Math.Min(want, 3)} wrecks worth cutting");
        if (Arg("part") == "ours")
        {
            foreach (int x in Ours(home, star, round)) yield return x;
            yield break;
        }

        Vessel mine = found[0], cut = found[1];
        if (part == "flown") { foreach (int x in FlownOff(mine, home, star, round)) yield return x; yield break; }
        var left = new List<(Left Was, string What, bool Changed)>();
        if (part is null or "orbit")
        {
            // The one emptied and undressed: of those left, the one with the most dressing on it, so there is a piece to take and one to paint.
            // (One is always let be: with three here none is emptied.)
            Vessel emptied = found.Count < 4 ? null : found.Skip(2).OrderByDescending(v => (v.Decos.Count > 1, !v.Cargo().IsEmpty)).ThenBy(v => v.Id).First();
            Claim(mine);
            int out_ = TakeOut(mine, 3), added = Add(mine), lost = TakeOut(cut, 5);
            GD.Print($"  (set-up: {mine.Name} claimed, {out_} blocks taken out of it and {added} added; {lost} taken out of {cut.Name}, unclaimed)");
            if (emptied != null)
            {
                int held = emptied.Cargo().Total, pieces = emptied.Decos.Count;
                foreach (var (id, n) in emptied.Storage.Contents.ToList()) emptied.Storage.TryTake(GalHack.Items.Bill.Of((id, n)));
                if (pieces > 0) emptied.RemoveDeco(emptied.Decos[0]);
                if (pieces > 1) emptied.PaintDeco(emptied.Decos[0], Dir.PosY, Paint.Solid(0xd8452e));
                GD.Print($"  (set-up: {emptied.Name} emptied of {held - emptied.Cargo().Total} of {held} items, a piece of its {pieces} taken off and one painted)");
            }
            // And one let be but for a door of it, forced by hand (E's own way).
            if (forced == null) throw new InvalidOperationException($"SET-UP MISS: no wreck round {_game.Orbit.Name} has a shut door");
            if (!forced.AsPlanned(forced.Cargo())) throw new InvalidOperationException($"SET-UP MISS: {forced.Name}, let be for its door, isn't as its plan made it ({forced.SincePlanned()})");
            Int3 door = ShutDoor(forced).Value;
            _forced = (forced.Id, door);
            if (!forced.Zone.Doors.Use(forced, door) || !BlockDoors.IsOpen(forced, door)) throw new InvalidOperationException($"SET-UP MISS: the door of {forced.Name} at {door} didn't open");
            foreach (int x in _drive.Wait(120)) yield return x;
            Check(!forced.AsPlanned(forced.Cargo()), $"a wreck's door forced open is a change to it ({forced.Name}, the door at {door}: {forced.SincePlanned()})");
            foreach (var (v, name) in new[] { (mine, "claimed"), (cut, "cut") }) foreach (int x in Shoot(v, $"{name}-1-left")) yield return x;
            left.Add((Of(mine), "the wreck claimed and changed", true));
            left.Add((Of(cut), "the wreck cut and not claimed", true));
            if (emptied != null) left.Add((Of(emptied), "the wreck emptied and undressed", true));
            left.Add((Of(forced), "the wreck whose door was forced", true));
            foreach (Vessel v in _game.Orbit.Wrecks.Where(v => v != cut && v != emptied && v != forced)) {
                left.Add((Of(v), $"{v.Name}, let be", false));
                GD.Print($"  ({v.Name}, let be, since its plan made it: {v.SincePlanned()})");
            }
        }
        if (part == "touch")
        {
            foreach (int x in Touched(ship, found, left)) yield return x;
        }
        var gone = new List<ulong>();
        var ground = new Dictionary<ulong, (float[] Tops, HashSet<Int3> Clear)>();
        Int3 root = default;
        HashSet<Int3> keptOff = new();
        if (hulk != null)
        {
            hulk = Seated(hulk);
            gone = DestroyUnmet(hulk);
            foreach (int x in SetDown(hulk)) yield return x;
            List<Vessel> lying = Ground.Hulks.Down[hulk];
            GD.Print($"  (set-up: {hulk.Family.Name} set down on {Ground.Name}: {string.Join(", ", lying.Select(v => $"{v.Name}, {v.Structure.Count} blocks, {v.Decos.Count} pieces"))}; the first claimed and cut, the others cut)");
            Claim(lying[0]);
            foreach (Vessel v in lying) TakeOut(v, 4);
            // A base of ours beside it, its core gone: it stands where it stood, nobody's.
            Vessel stood = Base(lying[0]);
            stood.ClearGround(); // (as the building tool sets a base down)
            Int3 rooted = Root(lying[0]);
            foreach (int x in _drive.Wait(30)) yield return x;
            Int3 heart = stood.Structure.Core.Value;
            // (Taken out as a shot leaves it: the ground isn't run while the sleeper is up in its orbit, and a hit waits for its world's tick.)
            stood.Structure.Clear(heart);
            stood.ApplyEdits();
            foreach (int x in _drive.Wait(30)) yield return x;
            if (stood.Structure.Core != null || !stood.IsBase || stood.Structure.Count == 0) throw new InvalidOperationException($"SET-UP MISS: the base's core still stands, or the base doesn't ({stood.Structure.Count} blocks, {stood.Body.Kind})");
            left.Add((Of(stood), "a base of ours with its core shot out", true));
            foreach (Vessel v in lying) left.Add((Of(v), v == lying[0] ? "the hulk on the ground claimed" : "the hulk on the ground cut and not claimed", true));
            foreach (Vessel v in lying.Append(stood)) ground.Add(v.Id, GroundOf(v));
            GD.Print($"  (set-up: {lying[0].Structure.Count} blocks, {lying[0].Structure.Blocks().Count(b => InGround(lying[0], b.pos))} of them in the ground)");
            GD.Print($"  (set-up: a block put on the hulk at {rooted}, under the ground, the ground cleared for it as the tool does)");
            if (Bare(lying[0], rooted)) throw new InvalidOperationException($"SET-UP MISS: the block put on the hulk stands in no ground, or its cell isn't clear ({Lies(lying[0], rooted)})");
            root = rooted;
            keptOff = KeptOff(lying[0]);
            if (!keptOff.Contains(root) || keptOff.Count > 2) throw new InvalidOperationException($"SET-UP MISS: the ground is kept off {keptOff.Count} cells of the hulk, not its core and the block put on it");
        }
        SurfaceZone was = _game.Orbit;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        _game.Worlds.Keep();
        double kept = clock.Elapsed.TotalMilliseconds;
        foreach (int x in _drive.Harness.FoldTo(home)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (IsInstanceValid(was)) throw new InvalidOperationException("SET-UP MISS: home again, the other star's system wasn't put away");
        foreach (int x in OnDisk(left, kept, gone)) yield return x;
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        if (round != null)
        {
            foreach (int x in _drive.Harness.Arrive(Flight.SystemHere.Bodies.First(b => b.Anchor == round.Anchor))) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        }
        if (hulk != null) foreach (int x in HulkAgain()) yield return x;
        foreach (int x in _drive.Wait(600)) yield return x; // (their dressing set down again, a few pieces a tick)
        foreach (var (w, what, _) in left) foreach (int x in Compare(w, what)) yield return x;
        if (doors) Check(All(_forced.Id) is [var opened] && BlockDoors.IsOpen(opened, _forced.Door), $"the door forced open on a wreck is open still when its system is entered again (at {_forced.Door} of {(All(_forced.Id) is [var o] ? o.Name : "a wreck that isn't there")})");
        if (part == "touch") foreach (int x in Again(home, star, round, left)) yield return x;
        foreach (var (w, name) in new[] { (mine.Id, "claimed"), (cut.Id, "cut") })
            if (_game.Orbit.Vessels.FirstOrDefault(v => v.Id == w) is { } v) foreach (int x in Shoot(v, $"{name}-2-back")) yield return x;

        // The hulk on the ground, set down again: gone if it was destroyed, else in its ground as it was left.
        IEnumerable<int> HulkAgain()
        {
            foreach (int x in SetDown(hulk)) yield return x;
            StaysGone(hulk, gone);
            foreach (var (id, before) in ground)
            {
                Vessel v = Ground.Vessels.Find(w => w.Id == id);
                var now = v == null ? default : GroundOf(v);
                int dug = v == null ? 0 : now.Clear.Count(c => !before.Clear.Contains(c)), filled = v == null ? 0 : before.Clear.Count(c => !now.Clear.Contains(c));
                float worst = v == null ? 0f : now.Tops.Zip(before.Tops, (a, b) => Math.Abs(a - b)).Max();
                string what = left.Find(l => l.Was.Id == id).What;
                Check(v != null && dug == 0 && filled == 0 && worst < 0.01f,
                    $"the ground round and inside {what} is as it was left ({v?.Structure.Count} blocks: {dug} of their cells cut out of it since and {filled} filled in, of {before.Clear.Count} clear; {before.Tops.Length} heights round it, the worst {worst:F2} m off)");
            }
            Vessel hull = Ground.Vessels.Find(w => w.Id == ground.Keys.First());
            HashSet<Int3> keeps = hull == null ? new() : KeptOff(hull);
            Check(hull != null && !Bare(hull, root) && keeps.Contains(root) && keeps.IsSubsetOf(keptOff),
                $"the block of ours put on the hulk under the ground is one the ground there keeps off still, and nothing of the hulk's own is ({keeps.Count} cells, {keptOff.Count} as it was left)");
        }
    }

    /// <summary>A second crash of the same hulk, laid 600 m from it.</summary>
    PoiSite Second(PoiSite hulk) => At(hulk, hulk.Id + 1, hulk.Origin.X + 600, hulk.Origin.Z);

    /// <summary>From a hulk's origin to the middle of its footprint, m.</summary>
    static (int X, int Z) Middle(PoiSite hulk) => ((hulk.Footprint.Min.X + hulk.Footprint.Max.X) / 2 - hulk.Origin.X, (hulk.Footprint.Min.Z + hulk.Footprint.Max.Z) / 2 - hulk.Origin.Z);

    /// <summary>A hulk's place on the ground here at a spot, its middle at the ground's height.</summary>
    PoiSite At(PoiSite hulk, ulong id, int x, int z)
    {
        var (dx, dz) = Middle(hulk);
        TerrainDigging.Terrain.Int3 by = new(x - hulk.Origin.X, 0, z - hulk.Origin.Z);
        return new() { Id = id, Name = hulk.Name, Family = hulk.Family, State = hulk.State, Layout = hulk.Layout, Footprint = new(hulk.Footprint.Min + by, hulk.Footprint.Max + by), Origin = new(x, Mathf.RoundToInt(Ground.Grounds.Natural(x + dx, z + dz)), z) };
    }

    /// <summary>
    /// The start world's hulk given a place on the ground it is set down on here: across a slope, where the ground stands high up one side of it
    /// (or, with --flat=1, where it lies the flattest, as a world seats its own). At its old height it would hang in the air here, or lie inside a hill.
    /// </summary>
    PoiSite Seated(PoiSite hulk)
    {
        // (Anywhere on this world's own map, all of it clear of the edges: a moon is smaller than the world it was rolled on, and ground past an edge is only a copy.)
        const int Far = 40, Edge = 300;
        (int X, int Z, float Rise) Spot()
        {
            int x = Rolled.Next(Edge, (int)Ground.Planet.Width - Edge), z = Rolled.Next(Edge, (int)Ground.Planet.Height - Edge);
            var (dx, dz) = Middle(hulk);
            var (mx, mz) = (x + dx, z + dz);
            float[] h = { Ground.Grounds.Natural(mx, mz), Ground.Grounds.Natural(mx - Far, mz), Ground.Grounds.Natural(mx + Far, mz), Ground.Grounds.Natural(mx, mz - Far), Ground.Grounds.Natural(mx, mz + Far) };
            return (x, z, h.Max() - h.Min());
        }
        float wanted = Arg("flat") != null ? 0f : 12f;
        var (atX, atZ, rise) = Enumerable.Range(0, 300).Select(_ => Spot()).MinBy(p => Math.Abs(p.Rise - wanted));
        PoiSite seated = At(hulk, hulk.Id, atX, atZ);
        GD.Print($"  (set-up: the hulk's place moved to {seated.Origin} on {Ground.Name}, where the ground rises {rise:F0} m across {2 * Far} m)");
        return seated;
    }

    /// <summary>
    /// A second hulk set down on the ground here and destroyed at once, before the ledger was ever brought up to date with it there: its wrecks. (All
    /// of them: they are built of the very blocks the hulk's own then are.)
    /// </summary>
    List<ulong> DestroyUnmet(PoiSite hulk)
    {
        List<Vessel> lying = Ground.Hulks.SetDown(Second(hulk)).ToList();
        Ground.Hulks.DressAll();
        if (lying.Count == 0) throw new InvalidOperationException($"SET-UP MISS: no second {hulk.Name} was set down on {Ground.Name}");
        if (lying.Find(v => _game.Worlds.Met(v.Id)) is { } met) throw new InvalidOperationException($"SET-UP MISS: {met.Name} has a record the moment it is set down");
        GD.Print($"  (set-up: a second {hulk.Name} set down on {Ground.Name}, and its {lying.Count} wrecks destroyed with no record of them yet)");
        foreach (Vessel v in lying) v.Zone.Remove(v);
        return lying.Select(v => v.Id).ToList();
    }

    /// <summary>How many of them the records on the disk, opened afresh, know as destroyed.</summary>
    int _goneRead;

    /// <summary>A wreck destroyed before the ledger ever had it is not made again with its hulk, and its record on the disk says it is gone.</summary>
    void StaysGone(PoiSite hulk, List<ulong> gone)
    {
        int back = Ground.Hulks.SetDown(Second(hulk)).Count, there = gone.Sum(id => All(id).Count);
        Check(gone.Count > 0 && back == 0 && there == 0 && _goneRead == gone.Count, $"a wreck destroyed before there was a record of it stays gone when its system is entered again, and on the disk ({there} of a hulk's {gone.Count} there, {_goneRead} read back as destroyed)");
    }

    /// <summary>
    /// Twice more there and back: what rounds on the way out or in would creep a wreck along a little further each time. Before the last, one is
    /// destroyed (one let be if there is any), and it stays gone.
    /// </summary>
    IEnumerable<int> Again(int home, int star, PlanetSurface.Skies.Orbiter round, List<(Left Was, string What, bool Changed)> left)
    {
        var (lost, what, _) = left.OrderBy(l => l.Changed).First();
        for (int trip = 2; trip <= 3; trip++)
        {
            if (trip == 3)
            {
                Vessel gone = All(lost.Id).Single();
                gone.Zone.Remove(gone);
                GD.Print($"  (set-up: {what}, destroyed)");
            }
            foreach (int x in _drive.Harness.FoldTo(home)) yield return x;
            foreach (int x in _drive.Wait(120)) yield return x;
            foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
            if (round != null)
            {
                foreach (int x in _drive.Harness.Arrive(Flight.SystemHere.Bodies.First(b => b.Anchor == round.Anchor))) yield return x;
                foreach (int x in _drive.Harness.ToOrbit()) yield return x;
            }
            foreach (int x in _drive.Wait(120)) yield return x;
        }
        var crept = left.Where(l => l.Was.Id != lost.Id).Select(l => (l.What, Now: All(l.Was.Id) is [var v] ? Apart(Of(v), l.Was) : (float.MaxValue, 0f))).ToList();
        Check(crept.All(c => c.Now is { Item1: < Off, Item2: < Askew }), $"three times there and back, none of {crept.Count} wrecks has crept or turned from where it was left ({string.Join("; ", crept.Select(c => $"{c.What}: {c.Now.Item1:F4} m, {c.Now.Item2:F3}°"))})");
        Check(!All(lost.Id).Any(), $"the wreck destroyed is gone for good ({what}: {All(lost.Id).Count} of it)");
    }

    /// <summary>The wreck whose door was forced, and the door.</summary>
    (ulong Id, Int3 Door) _forced;

    static Int3? ShutDoor(Vessel v) => v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).IsDoor && !b.block.Open).Select(b => (Int3?)b.pos).FirstOrDefault();

    /// <summary>
    /// Time alone is no change to a wreck: three minutes beside every wreck here, hours of the galaxy's clock and the light going round them,
    /// and each is as its plan made it. Food that rots is a change (PLANNING, 23 Dec: "rotted rations are a change and stay changed"): the
    /// clock run on past its life, each wreck whose food turned is changed, and so kept, and no other is. Then a device of one is mended and
    /// shot broken again, and one item is taken from another: both are changed, and so kept.
    /// </summary>
    IEnumerable<int> Touched(Vessel ship, List<Vessel> found, List<(Left Was, string What, bool Changed)> left)
    {
        var all = _game.Orbit.Wrecks.ToList();
        double from = _game.Clock, scale = _game.ClockScale;
        ItemCatalogue items = _game.Surface.Data.Items;
        List<ItemDef> Food(Vessel v) => v.Cargo().Select(c => items.Item(c.Key)).Where(i => i.Spoils).Distinct().ToList();
        var food = all.ToDictionary(v => v, Food);
        // (hours enough for the light to go round, and short of the shortest life of any food here)
        double life = food.Values.SelectMany(f => f).Select(f => f.ShelfSeconds).DefaultIfEmpty(12 * 3600).Min();
        var sun = all.ToDictionary(v => v, v => (Low: double.MaxValue, High: double.MinValue));
        _game.ClockScale = 0.6 * life / 180;
        for (int i = 0; i < 180 * 60; i++)
        {
            yield return 0;
            foreach (Vessel v in all)
            {
                double up = Math.Clamp(SunOver(v), 0f, 1f); // (the star's height over its world there: a wreck's own panels are broken, and read none)
                sun[v] = (Math.Min(sun[v].Low, up), Math.Max(sun[v].High, up));
            }
        }
        _game.ClockScale = scale;
        foreach (Vessel v in all)
        {
            var power = v.Structure.Devices().Where(d => v.Structure.TypeOf(d.Item2) is { } t && (t.Charge > 0 || t.Function == "solar")).ToList();
            GD.Print($"  ({v.Name}: {power.Count} panels and capacitors, {power.Count(d => !d.Item2.Broken)} of them working, {sun[v].Low:F2} to {sun[v].High:F2} of full sun; food aboard: {(food[v].Count == 0 ? "none" : string.Join(", ", food[v].Select(f => f.Id)))}; since its plan made it: {v.SincePlanned()})");
        }
        if (!sun.Values.Any(l => l.High - l.Low > 0.1)) Fail($"SET-UP MISS: the light on none of the {all.Count} wrecks changed in {(_game.Clock - from) / 3600:F1} h");
        var not = all.Where(v => !v.AsPlanned(v.Cargo())).ToList();
        Check(not.Count == 0, $"three minutes beside {all.Count} wrecks, {(_game.Clock - from) / 3600:F1} h of the galaxy's clock and a change of light, change nothing on them ({string.Join("; ", not.Select(v => $"{v.Name}: {v.SincePlanned()}"))})");
        // Shoved off its place, as by a craft flown into it, it is changed; and set back to the hair, it isn't.
        Vessel nudged = all.OrderBy(v => v.Structure.Count).First();
        N.Vector3 lay = nudged.Body.InParentPosition;
        nudged.Body.InParentPosition = lay + new N.Vector3(0f, 4f, 0f);
        nudged.Binding.Teleport();
        foreach (int x in _drive.Wait(30)) yield return x;
        bool moved = !nudged.AsPlanned(nudged.Cargo());
        nudged.Body.InParentPosition = lay;
        nudged.Binding.Teleport();
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(moved && nudged.AsPlanned(nudged.Cargo()), $"a wreck shoved 4 m off its place is changed, and set back it isn't ({nudged.Name}: shoved changed {moved}; back {nudged.SincePlanned()})");
        // One still as its plan made it is rammed, before its food rots too.
        Vessel shot = found.Concat(all).FirstOrDefault(v => Bank(v, out _)) ?? throw new InvalidOperationException("SET-UP MISS: no wreck here has a device that breaks");
        Vessel taken = found.Concat(all).FirstOrDefault(v => v != shot && !v.Storage.Contents.IsEmpty) ?? throw new InvalidOperationException("SET-UP MISS: no other wreck here holds anything");
        Vessel rammed = all.Where(v => v != shot && v != taken && v.AsPlanned(v.Cargo())).OrderBy(v => v.Body.Mass).FirstOrDefault() ?? throw new InvalidOperationException($"SET-UP MISS: no third wreck here, as its plan made it, to ram ({all.Count} wrecks)");
        foreach (int x in Rammed(ship, rammed)) yield return x;
        double longest = food.Values.SelectMany(f => f).Select(f => f.ShelfSeconds).DefaultIfEmpty(0).Max();
        // (Food keeps in the cold, owner, 21 Dec, and most wrecks are cold: the food of one lies warm for its life, as beside a hot star, so one's always turns.)
        int Eaten(Vessel v) => v.Cargo().Where(c => items.Item(c.Key).Spoils).Sum(c => c.Value);
        var aboard = all.ToDictionary(v => v, Eaten);
        Vessel warm = all.FirstOrDefault(v => v != rammed && v != shot && v != taken && v.Storage.Spoils) ?? all.FirstOrDefault(v => v != rammed && v.Storage.Spoils);
        if (warm != null)
        {
            foreach (StoragePart c in warm.Storage.Parts) c.Rate = 1;
            warm.Storage.Age(longest + 1);
        }
        _game.ClockScale = longest / 60;
        foreach (int x in _drive.Wait(60 * 60)) yield return x;
        _game.ClockScale = scale;
        var rotted = all.Where(v => !v.AsPlanned(v.Cargo())).ToHashSet();
        var turned = all.Where(v => Eaten(v) < aboard[v]).ToHashSet();
        if (warm != null && !turned.Contains(warm)) Fail($"SET-UP MISS: the food of {warm.Name}, kept warm past its life, hasn't turned");
        Check(all.Where(v => v != rammed).All(v => rotted.Contains(v) == turned.Contains(v)), $"food rotted is a change, and nothing else is: {(_game.Clock - from) / 3600:F1} h on, {turned.Count} of the {food.Values.Count(f => f.Count > 0)} wrecks with food aboard have had it turn, the others' kept by the cold, and {rotted.Count} of {all.Count} are changed, the one rammed among them ({string.Join("; ", all.Where(v => v != rammed && rotted.Contains(v) != turned.Contains(v)).Select(v => $"{v.Name}: {v.SincePlanned()}"))})");
        static bool Bank(Vessel v, out Int3 at)
        {
            // (A capacitor, whose charge would show on it, or where it has none any device that breaks.)
            var bank = v.Structure.Devices().Where(d => v.Structure.TypeOf(d.Item2).Breaks).OrderByDescending(d => v.Structure.TypeOf(d.Item2).Charge > 0).Select(d => (Int3?)d.Item1).FirstOrDefault();
            at = bank ?? default;
            return bank != null;
        }
        Bank(shot, out Int3 cell);
        shot.Structure.TryGet(cell, out Block was);
        shot.Structure.SetHp(cell, shot.Structure.MaxHp(was));
        shot.ApplyEdits();
        foreach (int x in _drive.Wait(30)) yield return x;
        shot.Structure.TryGet(cell, out Block mended);
        shot.Structure.SetHp(cell, 1f);
        shot.ApplyEdits();
        shot.Structure.TryGet(cell, out Block broken);
        var (item, _) = taken.Storage.Contents.First();
        taken.Body.InParentPosition += new N.Vector3(0f, 4f, 0f); // (and shoved: it is to be where it was shoved to)
        taken.Binding.Teleport();
        int took = taken.Storage.TryTake(GalHack.Items.Bill.Of((item, 1))) ? 1 : 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        GD.Print($"  (set-up: {shot.Name}'s {shot.Structure.TypeOf(was).Id} at {cell} mended ({!mended.Broken}) and broken again ({broken.Broken}); {took} {item} taken from {taken.Name})");
        Check(!shot.AsPlanned(shot.Cargo()) && !taken.AsPlanned(taken.Cargo()), $"a device broken on one wreck and one item taken from another are each a change ({shot.Name}: {shot.SincePlanned()}; {taken.Name}: {taken.SincePlanned()})");
        left.Add((Of(shot), "the wreck whose device was broken", true));
        left.Add((Of(taken), "the wreck one item was taken from", true));
        left.Add((Of(rammed), $"the wreck rammed ({rammed.Name})", true));
        foreach (Vessel v in all.Where(v => v != shot && v != taken && v != rammed)) left.Add((Of(v), rotted.Contains(v) ? $"{v.Name}, its food rotted" : $"{v.Name}, let be", rotted.Contains(v)));
    }

    /// <summary>
    /// A wreck let be is rammed by the sleeper's own ship, off its middle, so it is shoved and turned: it is changed, and left where it stops.
    /// STAGING, printed: the ship is put a few metres off it, its nose to it, and held to its speed till they meet.
    /// </summary>
    IEnumerable<int> Rammed(Vessel ship, Vessel w)
    {
        if (ship.Zone != _game.Orbit || _game.Survivor.Seated != ship && !_game.Survivor.Sit(ship)) throw new InvalidOperationException($"SET-UP MISS: the ship isn't here to ram the {w.Name} with, or no sitting in it");
        static (Vector3 Mid, float Half) Size(Vessel v)
        {
            var (lo, hi) = v.Structure.Bounds();
            float cell = v.Structure.Grid.CellSize;
            return (v.ToWorld((lo.ToVector3() + hi.ToVector3()) * 0.5f * cell), (hi.ToVector3() - lo.ToVector3()).Length() * 0.5f * cell);
        }
        var (mid, half) = Size(w);
        var (_, ours) = Size(ship);
        Vector3 on = -w.Node.GlobalBasis.X.Normalized(), up = w.Node.GlobalBasis.Y.Normalized(), aside = on.Cross(up);
        Left before = Of(w);
        float whole = w.Body.Damage;
        ship.Body.InParentRotation = Basis.LookingAt(on, up).GetRotationQuaternion().ToNumerics();
        ship.Body.InParentPosition = (mid - on * (half + ours + 10f) + aside * MathF.Min(half * 0.25f, 3f)).ToNumerics();
        ship.Binding.Teleport();
        const float Speed = 12f;
        ImpactInfo met = null;
        void Met(ImpactInfo i) { if (i.Body == ship.Body && i.Other == w.Body || i.Body == w.Body && i.Other == ship.Body) met ??= i; }
        _game.Orbit.Physics.Impact += Met;
        for (int t = 0; t < 60 * 20 && met == null; t++)
        {
            ship.Body.InParentVelocity = (on * Speed).ToNumerics();
            yield return 0;
        }
        _game.Orbit.Physics.Impact -= Met;
        if (met == null) throw new InvalidOperationException($"SET-UP MISS: the ship never met the {w.Name}");
        ship.Body.InParentVelocity = N.Vector3.Zero;
        ship.Body.InParentPosition -= (on * 60f).ToNumerics(); // (out of its way, to be told from a push that goes on)
        ship.Binding.Teleport();
        int still = 0, ticks = 0;
        for (N.Vector3 at = w.Body.InParentPosition; ticks < 60 * 180 && still < 60; ticks++)
        {
            yield return 0;
            still = N.Vector3.Distance(at, w.Body.InParentPosition) < 0.0005f && w.Body.InParentAngularVelocity.Length() < 0.0005f ? still + 1 : 0;
            at = w.Body.InParentPosition;
        }
        Left now = Of(w);
        var (off, turned) = Apart(now, before);
        GD.Print($"  (set-up: the {ship.Name}, {ship.Body.Mass / 1000f:F0} t, flown into the {w.Name}, {w.Body.Mass / 1000f:F1} t, at {met.Speed:F1} m/s: shoved {off:F2} m and turned {turned:F1}°, {(still >= 60 ? $"still after {ticks / 60f:F0} s" : $"still going at {w.Body.InParentVelocity.Length():F2} m/s")}, damage {w.Body.Damage - whole:F2}, {before.Blocks.Count - now.Blocks.Count} blocks gone, {w.Body.Motion})");
        Check(off > Off && !w.AsPlanned(w.Cargo()), $"a wreck rammed by a ship at {met.Speed:F0} m/s is shoved, and changed by it (the {w.Name}, {off:F2} m off and turned {turned:F1}°: {w.SincePlanned()})");
    }

    /// <summary>How high the star stands over a wreck in orbit, seen from the ground right under it: 1 overhead, under 0 the world's night side.</summary>
    static float SunOver(Vessel v)
    {
        Celestial home = ((OrbitZone)v.Zone).Home;
        double days = v.Zone.Days;
        PlanetSurface.Skies.D3 toStar = home.Orient(days).ToGlobe(home.Seen.Position(home.Body, days) * -1);
        return N.Vector3.Dot(N.Vector3.Normalize(home.ToGlobe(v.Body.InParentPosition)), N.Vector3.Normalize(new N.Vector3((float)toStar.X, (float)toStar.Y, (float)toStar.Z)));
    }

    readonly Dictionary<ulong, N.Vector3> _lay = new();
    readonly HashSet<OrbitZone> _heard = new();

    /// <summary>Says what moves a wreck adrift, the tick it does: nothing here but the test's own hand should.</summary>
    void Watch()
    {
        if (_game.Zone is not OrbitZone o || !o.IsNodeReady()) return;
        if (_heard.Add(o))
        {
            _lay.Clear();
            o.Physics.Impact += i => { if (i.Speed > 0f && (i.Body.Kind == BodyKind.Wreck || i.Other?.Kind == BodyKind.Wreck)) GD.Print($"  (watch: {i.Body.Label} met {i.Other?.Label} at {i.Speed:F2} m/s)"); };
            o.Physics.Rescued += r => GD.Print($"  (watch: {r.Body.Label} moved out of {r.Inside}, {N.Vector3.Distance(r.From, r.To):F2} m)");
        }
        foreach (Vessel v in o.Wrecks)
        {
            if (_lay.TryGetValue(v.Id, out N.Vector3 was) && N.Vector3.Distance(was, v.Body.InParentPosition) is > 0.001f and var by)
                GD.Print($"  (watch: {v.Name} went {by:F4} m, moving {v.Body.InParentVelocity.Length():F3} m/s, {v.Body.Motion}, {v.Body.InParentPosition.Length() / 1000:F1} km out, day {o.Days:F7}, with {o.OwnerOf(v.Body.InParentPosition.ToGodot()).Name}, whose centre moved {(o.OwnerOf(v.Body.InParentPosition.ToGodot()) is var by2 ? N.Vector3.Distance(by2.Shift, by2.ShiftWas) : 0f):F4} m, nearest {o.Vessels.Where(w => w != v).OrderBy(w => N.Vector3.Distance(w.Body.InParentPosition, v.Body.InParentPosition)).Select(w => $"{w.Name} {N.Vector3.Distance(w.Body.InParentPosition, v.Body.InParentPosition):F0} m off").FirstOrDefault()})");
            else if (_lay.ContainsKey(v.Id)) continue;
            _lay[v.Id] = v.Body.InParentPosition;
        }
    }

    /// <summary>The ground of the world the orbit here is round.</summary>
    SurfaceZone Ground => _game.Orbit.Home.Surface ?? throw new InvalidOperationException($"SET-UP MISS: {_game.Orbit.Name} has no ground under it");

    List<Vessel> All(ulong id) => _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()).SelectMany(z => z.Vessels).Where(v => v.Id == id).ToList();

    /// <summary>A hulk's pieces set down on the ground here by the world's own rule, and dressed.</summary>
    IEnumerable<int> SetDown(PoiSite hulk)
    {
        Ground.Hulks.SetDown(hulk);
        yield return 0;
        Ground.Hulks.DressAll();
        // (A wreck kept from before gets its dressing back on its world's tick, a few pieces each, and this ground isn't run while the sleeper is up in its orbit: its step is run here.)
        for (int i = 0; i < 3600 && Ground.Vessels.Any(v => v.PendingDecos > 0); i++)
        {
            Ground.BuildShapes();
            yield return 0;
        }
    }

    /// <summary>The ground round and inside a structure: its height at every second metre round it, and which of the structure's own cells stand clear of it.</summary>
    (float[] Tops, HashSet<Int3> Clear) GroundOf(Vessel v)
    {
        var tops = new List<float>();
        N.Vector3 mid = v.Body.InParentPosition;
        float r = v.Body.Shape.Radius + 6f;
        for (float x = -r; x <= r; x += 2f) for (float z = -r; z <= r; z += 2f) tops.Add(Ground.Grounds.Top(mid.X + x, mid.Z + z));
        return (tops.ToArray(), v.Structure.Cells().Select(c => c.pos).Where(c => !InGround(v, c)).ToHashSet());
    }

    /// <summary>The cells of a structure the ground is cut out for and kept off.</summary>
    HashSet<Int3> KeptOff(Vessel v) => Ground.Planet.Terrain.Store.Volumes.Keys.Where(k => k.Owner == v.Body.Id && k.Copy == 0).Select(k => new Int3(k.X, k.Y, k.Z)).ToHashSet();

    /// <summary>Is the middle of a structure's cell in solid ground?</summary>
    bool InGround(Vessel v, Int3 c)
    {
        Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, c));
        return Ground.Planet.Terrain.Store.IsSolid(new TerrainDigging.Terrain.Int3((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z)));
    }

    /// <summary>Does a structure's cell hold the middle of the ground's own cell there? (Only such a cell of the ground is dug out for a block: a hulk lies turned to them.)</summary>
    static bool Whole(Vessel v, Int3 c)
    {
        Vector3 mid = StructureBridge.CellCenter(v.Structure, c).ToGodot(), at = v.ToWorld(StructureBridge.CellCenter(v.Structure, c));
        N.Vector3 off = v.Body.InParentToLocal(new N.Vector3(MathF.Floor(at.X) + 0.5f, MathF.Floor(at.Y) + 0.5f, MathF.Floor(at.Z) + 0.5f)) - mid.ToNumerics();
        return Math.Max(MathF.Abs(off.X), Math.Max(MathF.Abs(off.Y), MathF.Abs(off.Z))) < 0.45f;
    }

    /// <summary>A cell of a structure in the ground, or one that stands over it: not one the ground was cleared for.</summary>
    bool Bare(Vessel v, Int3 c)
    {
        Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, c));
        return !v.Structure.Has(c) || InGround(v, c) || at.Y > Ground.Grounds.Natural(at.X, at.Z) - 1f;
    }

    string Lies(Vessel v, Int3 c)
    {
        Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, c));
        var cell = new TerrainDigging.Terrain.Int3((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z));
        TerrainDigging.Terrain.ChunkStore store = Ground.Planet.Terrain.Store;
        return $"there {v.Structure.Has(c)}, {at.Y - Ground.Grounds.Natural(at.X, at.Z):F1} m over the ground, its ground {store.MaterialAt(cell)}, dug {store.IsRemoved(Ground.Planet.Terrain.Canonical(cell))}, its volume {store.Volumes.ContainsKey(v.GroundKey(c))}, whole {Whole(v, c)}, a base {v.IsBase}";
    }

    /// <summary>A block of ours put on a hulk in the ground it lies in, by the building tool's own steps: placed, and the ground cleared for it.</summary>
    Int3 Root(Vessel v)
    {
        Structure s = v.Structure;
        Block plate = Building.Make(s, Ground.Data.Catalogue.Type("iron-plated"));
        float Deep(Int3 p) => v.ToWorld(StructureBridge.CellCenter(s, p)) is var at ? Ground.Grounds.Natural(at.X, at.Z) - at.Y : 0f;
        foreach (Int3 p in s.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !s.Has(p)).Distinct().Where(p => InGround(v, p) && Whole(v, p)
            && Deep(p) > 1.5f).OrderBy(Deep).ToList()) // (the shallowest: a great hulk's foot lies in bedrock, which nothing digs)
        {
            if (Building.Place(s, p, plate, GalHack.Claims.Claim.Sleepers) != PlaceError.None) continue;
            v.ClearGround(p);
            v.ApplyEdits();
            return p;
        }
        throw new InvalidOperationException($"SET-UP MISS: no block fits on {v.Name} under the ground");
    }

    /// <summary>A small base on the open ground by a hulk, its floor in it.</summary>
    Vessel Base(Vessel by)
    {
        Catalogue cat = Ground.Data.Catalogue;
        var s = new Structure(cat) { Name = "Left base", Mode = CoreMode.Base };
        for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(2, 1, 2), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        N.Vector3 at = by.Body.InParentPosition + new N.Vector3(by.Body.Shape.Radius + 30f, 0f, 0f);
        float highest = Enumerable.Range(0, 36).Max(i => Ground.Grounds.Natural(at.X + i % 6, at.Z + i / 6));
        return Vessel.SpawnBase(Ground, s, new N.Vector3(at.X, highest - 0.3f, at.Z), 0f);
    }

    /// <summary>A core set in a wreck by the claim's own rule, in the first cell on its hull that takes one.</summary>
    static void Claim(Vessel v)
    {
        string why = "no free cell";
        foreach (Int3 cell in v.Structure.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !v.Structure.Has(p)).Distinct().Take(400).ToList())
            if ((why = v.ClaimWith(cell)) == null) return;
        throw new InvalidOperationException($"SET-UP MISS: no core seats in {v.Name}: {why}");
    }

    /// <summary>
    /// The records as the disk has them, the ledger's folder opened afresh (a copy: the game's own stays its own): each wreck changed is kept whole,
    /// and one let be has no blueprint of its own (what keeps a fold fast).
    /// </summary>
    IEnumerable<int> OnDisk(List<(Left Was, string What, bool Changed)> left, double ms, List<ulong> gone)
    {
        ZoneLedger ledger = _game.Worlds.Ledger;
        _game.Worlds.Keep();
        // Until nothing is being written or waits to be: a snapshot already on its way when this one was asked for lands first, and the
        // next one takes files away as they are copied.
        // Waited for by itself, never by a count of ticks: a run without a screen plays those faster than the disk writes.
        var writing = System.Diagnostics.Stopwatch.StartNew();
        bool landed = ledger.Drain();
        GD.Print($"  (the ledger's snapshots landed {writing.Elapsed.TotalSeconds:F1} s after they were asked for)");
        if (!landed) throw new InvalidOperationException($"SET-UP MISS: the ledger could not write: {ledger.Trouble}");
        yield return 0;
        string copy = Path.Combine(OS.GetUserDataDir(), "claimed-wreck-read");
        if (Directory.Exists(copy)) Directory.Delete(copy, true);
        foreach (string f in Directory.GetFiles(ledger.Store.Folder, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(copy, Path.GetRelativePath(ledger.Store.Folder, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(f, to);
        }
        var read = new ZoneLedger(copy, fresh: false);
        _goneRead = gone.Count(id => read.Knows(Seeds.Record(id), out var g) && g.Destroyed);
        foreach (var (was, what, _) in left.Where(l => l.Changed))
        {
            if (read.Table.TryGet(Seeds.Record(was.Id), out var disk))
            {
                using var json = System.Text.Json.JsonDocument.Parse(disk.Payload);
                string Part(string name) => json.RootElement.TryGetProperty("place", out var place) && place.TryGetProperty(name, out var it) ? it.GetRawText() : "";
                GD.Print($"  ({what}: {was.Blocks.Count} blocks, its record {GalHack.Persistence.RecordFile.Encode(disk).Length} bytes on the disk; of its text's {System.Text.Encoding.UTF8.GetByteCount(disk.Payload)}, its {was.Dressing.Count} pieces of dressing {System.Text.Encoding.UTF8.GetByteCount(Part("dressing"))}, its blueprint {System.Text.Encoding.UTF8.GetByteCount(Part("blueprint"))})");
            }
            Structure s = read.Knows(Seeds.Record(was.Id), out var kept) && kept.Place?.Blueprint is { } text ? Blueprint.LoadKept(text, _game.Orbit.Data.Catalogue, out _) : null;
            if (s != null)
            {
                var read1 = s.Blocks().ToDictionary(b => b.pos, b => Said(s, b.block));
                string Named(IEnumerable<KeyValuePair<Int3, string>> of) => string.Join(", ", of.GroupBy(b => b.Value).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Count()} {g.Key} (at {g.First().Key})"));
                GD.Print($"  ({what}: {read1.Count} blocks walked, {s.BlockCount} counted; on the disk and not in the wreck left: {Named(read1.Where(b => !was.Blocks.ContainsKey(b.Key)))}; in the wreck left and not on the disk: {Named(was.Blocks.Where(b => !read1.ContainsKey(b.Key)))}; of another type: {Named(read1.Where(b => was.Blocks.TryGetValue(b.Key, out string t) && t != b.Value))})");
            }
            // Its containers and lockers hold their own, on their blocks' records; the record's list is what none of those says.
            Bill held = kept.Items ?? new Bill();
            if (s != null) held.Add(ZoneLedger.HeldBy(kept.Place.Blueprint));
            Check(s != null && s.BlockCount == was.Blocks.Count && s.Blocks().All(b => was.Blocks.TryGetValue(b.pos, out string t) && t == Said(s, b.block)) && (s.Core != null) == was.Core && held.Equals(was.Cargo),
                $"{what}: its record is on the disk and reads back whole ({s?.BlockCount ?? 0} of {was.Blocks.Count} blocks, {held.Total} of {was.Cargo.Total} items, a core {s?.Core != null}, {kept.Place?.Dressing?.Length ?? 0} pieces of dressing)");
        }
        var let = left.Where(l => !l.Changed).ToList();
        int needless = let.Count(l => !ledger.Knows(Seeds.Record(l.Was.Id), out var kept) || kept.Place != null);
        Check(needless == 0, $"the {let.Count} wrecks let be are kept by no blueprint of their own ({needless} are); what was kept took {ms:F0} ms");
    }

    /// <summary>
    /// A wreck claimed, fitted to fly and folded home in: it is home, theirs, and once; its old orbit doesn't make it again; and left out
    /// there a second time it is there as they left it.
    /// </summary>
    IEnumerable<int> FlownOff(Vessel mine, int home, int star, PlanetSurface.Skies.Orbiter round)
    {
        Structure s = mine.Structure;
        // STAGING, printed: what makes it fly fitted on its hull all at once, the first free place each goes in.
        string Fit(string type)
        {
            Block b = Building.Make(s, mine.Zone.Data.Catalogue.Type(type));
            foreach (Int3 p in s.Blocks().Select(q => q.pos).SelectMany(q => Dirs.All.SelectMany(d => new[] { q + d.Vec(), q + d.Vec() + d.Vec() })).Where(q => !s.Has(q)).Distinct().ToList())
                if (Building.Check(s, p, b) == PlaceError.None && Building.Place(s, p, b, GalHack.Claims.Claim.Sleepers) == PlaceError.None) return $"{type} at {p}";
            throw new InvalidOperationException($"SET-UP MISS: no {type} fits on {mine.Name}");
        }
        Claim(mine);
        GD.Print($"  (set-up: {mine.Name} claimed and fitted: {string.Join(", ", new[] { "command-chair", "generator-t1", "container-t1", "fold-drive-t1", "warp-drive-t1", "capacitor-t2", "capacitor-t2", "gyro-t1" }.Select(Fit))})");
        mine.ApplyEdits();
        foreach (int x in _drive.Wait(30)) yield return x;
        // (A wreck may hold more already than one container takes: as many as its fuel needs.)
        var fuel = new Bill().Add(mine.Power.Rules.Fuels[^1].Id, 100).Add("fold-crystal", 300).Add("warp-cell", 60);
        double held = mine.Storage.UsedSu, room = mine.Storage.FreeSu;
        int more = 0;
        for (; !mine.Storage.Fits(fuel) && more < 12; more++)
        {
            Fit("container-t1");
            mine.ApplyEdits();
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        int short_ = mine.Storage.AddAll(fuel).Total;
        GD.Print($"  (set-up: its hold had {held:F0} SU in it and {room:F0} free with one container; {more} more fitted, {short_} of its fuel left out)");
        if (short_ > 0) throw new InvalidOperationException($"SET-UP MISS: {short_} of its fuel doesn't fit in {mine.Name}");
        if (!_game.Survivor.Sit(mine)) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in {mine.Name}");
        foreach (int x in _drive.Wait(30)) yield return x;
        ulong id = mine.Id;
        int blocks = s.Count;
        IEnumerable<int> Jump(Func<string> go, string what)
        {
            mine.Power.ShieldsOn = false;
            Harness.Charge(mine);
            if (go() is string no) throw new InvalidOperationException($"SET-UP MISS: {what} won't spool: {no}");
            foreach (int x in _drive.Harness.UntilJumped()) yield return x;
            if (Flight.Jumping.Now != Slice.Orbit.Jump.Stage.Done) throw new InvalidOperationException($"SET-UP MISS: {what} ended {Flight.Jumping.Now}: {Flight.Jumping.Trouble}");
        }
        List<Vessel> All() => this.All(id);

        foreach (int x in Jump(() => Flight.FoldTo(home, mine), "the fold home in it")) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(All().Count == 1 && All()[0].IsPlayers && All()[0].Structure.Count == blocks, $"a claimed wreck folded home in: it is there, theirs, once ({All().Count} of it, {(All().Count > 0 ? All()[0].Structure.Count : 0)} of {blocks} blocks)");
        foreach (int x in Jump(() => Flight.FoldTo(star, mine), "the fold back in it")) yield return x;
        if (round != null)
        {
            var body = Flight.SystemHere.Bodies.First(b => b.Anchor == round.Anchor);
            foreach (int x in _drive.Harness.WarpSpeed(mine, body)) yield return x;
            mine.Power.ShieldsOn = false;
            Harness.Charge(mine);
            string no = Flight.Warp(body);
            if (no == null) foreach (int x in _drive.Harness.UntilJumped()) yield return x;
            if (!Check(no == null && Flight.Jumping.Now == Slice.Orbit.Jump.Stage.Done, $"a claimed wreck can be flown back into the orbit it was found in ({no ?? $"{Flight.Jumping.Now} {Flight.Jumping.Trouble}"}; {_game.Worlds.Ledger.Trouble ?? "the ledger let it"})")) yield break;
        }
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(All().Count == 1, $"and back in the orbit it was found in: that orbit doesn't make it a second time ({All().Count} of it: {string.Join(", ", All().Select(v => $"{v.Name}, {(v.IsPlayers ? "theirs" : "nobody's")}, {v.Structure.Count} blocks, in {v.Zone.Name}"))})");
    }

    /// <summary>A wreck come back to, against how it was left.</summary>
    IEnumerable<int> Compare(Left was, string what)
    {
        var there = All(was.Id);
        if (!Check(there.Count == 1, $"{what}, its system put away and entered again: it is there once ({there.Count} of it)")) yield break;
        for (int i = 0; i < 1200 && there[0].PendingDecos > 0; i++) yield return 0;
        Left now = Of(there[0]);
        Check(now.Ours == was.Ours && now.Core == was.Core && Apart(now, was) is { Off: < Off, Turned: < Askew },
            $"{what}: {(was.Ours ? "still the sleepers', its core in it" : "still nobody's")}, where it was (theirs {now.Ours}, a core {now.Core}, {Apart(now, was).Off:F4} m off and turned {Apart(now, was).Turned:F3}°)");
        int missing = was.Blocks.Count(b => !now.Blocks.TryGetValue(b.Key, out string t) || t != b.Value), back = now.Blocks.Keys.Count(k => !was.Blocks.ContainsKey(k));
        Check(missing == 0 && back == 0, $"{what}: every block as it was left ({was.Blocks.Count} then, {now.Blocks.Count} now: {missing} missing or changed, {back} that were gone back again)");
        Check(now.Dressing.SequenceEqual(was.Dressing), $"{what}: its dressing as it was, paint and all ({was.Dressing.Count} pieces then, {now.Dressing.Count} now, {was.Dressing.Except(now.Dressing).Count()} not the same, {there[0].PendingDecos} still to come)");
        Check(now.Cargo.Equals(was.Cargo), $"{what}: what it holds as it was ({was.Cargo.Total} items then, {now.Cargo.Total} now)");
    }

    /// <summary>Blocks taken out of a wreck's inside, none that parts it.</summary>
    static int TakeOut(Vessel v, int n)
    {
        Structure s = v.Structure;
        int out_ = 0;
        foreach (Int3 p in s.Blocks().Where(b => s.TypeOf(b.block).Id != "core" && s.TypeOf(b.block).Size.Equals(new Int3(1, 1, 1)) && Dirs.All.Count(d => s.Has(b.pos + d.Vec())) >= 4).Select(b => b.pos).ToList())
        {
            if (out_ == n) break;
            if (Dirs.All.Count(d => s.Has(p + d.Vec())) < 4) continue; // (a neighbour of one already out)
            s.Clear(p);
            out_++;
        }
        v.ApplyEdits();
        return out_;
    }

    static int Add(Vessel v)
    {
        Structure s = v.Structure;
        Block plate = Building.Make(s, v.Zone.Data.Catalogue.Type("iron-plated"));
        foreach (Int3 p in s.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !s.Has(p)).Distinct().ToList())
        {
            if (Building.Place(s, p, plate, GalHack.Claims.Claim.Sleepers) != PlaceError.None) continue;
            v.ApplyEdits();
            return 1;
        }
        return 0;
    }

    /// <summary>A picture of a wreck from ahead and above it, near enough to see its core and what is gone (windowed runs with <c>--shots</c>).</summary>
    IEnumerable<int> Shoot(Vessel v, string name)
    {
        if (DisplayServer.GetName() == "headless" || Arg("shots") is not { } dir) yield break;
        // From the same spot of the wreck's own each time, however it has turned: on its core, from the first way out that nothing of it stands in.
        Structure s = v.Structure;
        var (lo, hi) = s.Bounds();
        float cell = s.Grid.CellSize, size = (hi.ToVector3() - lo.ToVector3()).Length() * cell;
        N.Vector3 mid = (lo.ToVector3() + hi.ToVector3()) * 0.5f, on = s.Core is { } core ? core.ToVector3() : mid;
        N.Vector3 way = N.Vector3.Normalize(new(0.5f, 0.6f, 0.7f));
        if (s.Core is { } c)
            foreach (N.Vector3 w in from x in new[] { -1, 0, 1 } from y in new[] { 1, 0, -1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select N.Vector3.Normalize(new(x + 0.3f, y + 0.2f, z + 0.25f)))
                if (!Enumerable.Range(3, 60).Any(k => new Int3((int)MathF.Round(on.X + w.X * k / 2f), (int)MathF.Round(on.Y + w.Y * k / 2f), (int)MathF.Round(on.Z + w.Z * k / 2f)) is var at && at != c && s.Has(at))) { way = w; break; }
        Vector3 look = v.ToWorld(on * cell), eye = v.ToWorld(on * cell + way * (s.Core != null ? MathF.Min(size * 0.8f + 4f, 14f) : size * 0.8f + 6f));
        Vector3 up = v.ToWorld(on * cell + N.Vector3.UnitY) - look;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, up), eye);
        foreach (int x in _drive.Wait(40)) yield return x;
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name + ".png");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
    }
}
