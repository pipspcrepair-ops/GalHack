using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Int3 = PoiGenerator.Gen.Int3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Walking into places, with the game's own inputs (PlaceWalk: the look and W, E at a shut door, into a ladder's rungs). On a
/// fresh world with a place of a random one of the families whose places have ladders (ClimbTest's) seated near the start: the
/// sleeper put at its way in walks to one of its ladders, up it and over its top, and on to a cache. Then four places nobody lives
/// in (people and their gates are PlacePeopleTest's): six families staged empty beside it, and the world's own, from each way in to a cache: of
/// those within <see cref="MaxSteps"/> cells, the one whose way goes through the most kinds of shut door and stair the picks still
/// lack. Then out of the last one's way in onto open ground. Creatures are held still (printed). On every walk no teleport and
/// no rescue, and nothing alive of the places is inside a wall or a floor. First, a door block on a base
/// (its wall set down whole by the bunker, printed) opens as you walk up, lets you through, shuts behind you, and E works it.
/// -- --typed=airport (or airstrip, spaceport...): a typed place's own route walked instead (PlaceWalkInTest.Typed.cs).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceWalkInTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class PlaceWalkInTest : FocusScene
{
    /// <summary>Places walked (the ladders' place and four more); the most cells a way in may be; places looked at for them.</summary>
    const int Places = 5, MaxSteps = 90, Scanned = 60;
    protected override double WatchdogMinutes => 12;

    /// <summary>A place's way to a cache from its way in, and what is on it.</summary>
    sealed record Route(PoiSite Site, Int3 From, Int3 To, List<Int3> Path, int Doors, int Stairs)
    {
        public int Kinds => (Doors > 0 ? 1 : 0) + (Stairs > 0 ? 2 : 0);
    }

    protected override IEnumerable<int> Scenario()
    {
        if (Arg("typed") is { } typed)
        {
            foreach (int x in TypedWalk(typed)) yield return x;
            yield break;
        }
        var seat = new PlaceSeat();
        string climbs = Arg("family") ?? Pick(ClimbTest.LadderFamilies);
        // Set-up: places nobody lives in with caches to walk to, staged on its world beside the ladders' place: six more families'
        // (none a settlement, picked from the run's seed), every forced place left empty. The walks take the world's own places too.
        string[] more = PlaceSeat.Seatable().Where(f => f.Id != climbs && !f.Tags.Contains("settlement")).OrderBy(_ => Rolled.Next()).Take(6).Select(f => f.Id).ToArray();
        foreach (int x in PlaceSeat.Up(this, seat, World, climbs, PoiState.Abandoned, new OccupancyRoll(Occupant.Empty), more: more)) yield return x;
        Game.Game game = seat.Game;
        GD.Print($"  (set-up: a {climbs} seated near the start, its places have ladders, and a {string.Join(", ", more)} beside it, all empty; creatures held still on every walk)");
        game.Zone.Wildlife.Frozen = true;
        Harness.Spare(game, "it is about the walks, on worlds that freeze or choke a sleeper before the last");
        foreach (int x in BuiltDoor(game, seat.Drive)) yield return x;

        // Rescues on the walks (not while the sleeper is put at a way in): each printed.
        int rescues = 0;
        bool walking = false;
        game.Zone.Physics.Rescued += r =>
        {
            if (r.Body != game.Survivor.Body || !walking) return;
            rescues++;
            GD.Print($"  (rescued from {r.Inside}: {r.From} -> {r.To})");
        };
        float worst = 0f;
        var walk = new PlaceWalk(game, seat.Drive);
        int walked = 0, creatures = 0;
        var stuck = new List<Wildlife.Creature>();
        // One walk: from where the sleeper stands, its legs walked with the game's own inputs, one check, and the place's creatures read while it stands.
        IEnumerable<int> Walked(Place place, string what, Int3 to, Func<Action<bool>, IEnumerable<int>> legs)
        {
            walked++;
            int doors = walk.DoorsOpened, stairs = walk.StairCells, ladders = walk.LadderCells;
            walk.Notes.Clear();
            bool ok = false;
            Vector3 last = game.Survivor.WorldFeet;
            walking = true;
            foreach (int x in legs(v => ok = v))
            {
                worst = MathF.Max(worst, game.Survivor.WorldFeet.DistanceTo(last));
                last = game.Survivor.WorldFeet;
                yield return x;
            }
            walking = false;
            bool there = walk.Here(place, place.Nav()).Manhattan(to) <= 1;
            Check(ok && there, $"{place.Site.Name} [{place.Site.Family.Id}]: {what}, {walk.DoorsOpened - doors} shut doors opened with E, {walk.StairCells - stairs} stair and {walk.LadderCells - ladders} ladder cells on the way"
                + (ok && there ? "" : $" (stopped: {string.Join("; ", walk.Notes.TakeLast(2))})"));
            // Nothing alive inside a wall, a floor or a stair of it (read while it stands: a place left behind is taken down).
            if (game.Zone.Wildlife.Sites.FirstOrDefault(s => s.Sim == place.Memory.Fauna?.Sim) is { } site)
            {
                creatures += site.Sim.Creatures.Count;
                stuck.AddRange(Wildlife.Interpenetration.Scan(site.Sim));
            }
        }

        // The ladders' place: from its way in to a ladder's foot, up its rungs and over its top, and on to a cache.
        PoiSite climbing = PlaceSeat.Wanted(game, climbs);
        if (climbing == null) Fail($"the {climbs} its start wanted stands");
        else
        {
            foreach (int x in seat.Arrive(climbing)) yield return x;
            if (seat.Place is { } place)
            {
                if (ThroughLadder(place, walk.Here(place, place.Nav())) is not { } way) Fail($"a ladder of the {climbs} with a floor at its foot and its top ({ClimbTest.Runs(place).Count} ladders)");
                else
                {
                    if (way.ToFoot == null)
                    {
                        GD.Print($"  (TEST: no ladder's foot is on foot from the {climbs}'s way in: set down at one's foot)");
                        foreach (int x in seat.Put(way.Run.Foot.Value)) yield return x;
                    }
                    IEnumerable<int> Legs(Action<bool> done)
                    {
                        bool ok = true;
                        if (way.ToFoot != null) foreach (int x in walk.Follow(place, way.ToFoot, r => ok = r)) yield return x;
                        // At its foot, still (as ClimbTest stands one there), before the rungs.
                        if (ok) foreach (int x in walk.Step(PlaceWalk.Feet(place, way.Run.Foot.Value), 0.15f, 3f, _ => { })) yield return x;
                        game.Controls.Hold(Key.W, false);
                        foreach (int x in seat.Drive.Wait(20)) yield return x;
                        string note = null;
                        if (ok) foreach (int x in ClimbTest.ClimbUp(game, seat.Drive, place, way.Run, r => note = r)) yield return x;
                        if (note != null) walk.Notes.Add($"the ladder {way.Run.Low}..{way.Run.High}: {note}");
                        else if (ok) walk.LadderCells += way.Run.High.Y - way.Run.Low.Y + 1;
                        ok &= note == null;
                        if (ok && way.On != null) foreach (int x in walk.Follow(place, way.On, r => ok = r)) yield return x;
                        done(ok);
                    }
                    foreach (int x in Walked(place, $"{(way.ToFoot == null ? "from a ladder's foot" : "from its way in")} up the ladder and over its top{(way.On != null ? $", and on to a cache {way.On.Count} cells on" : "")}", way.On?[^1] ?? way.Run.Top.Value, Legs)) yield return x;
                }
            }
        }
        // And the rest, the world's own, to a cache each.
        List<Route> routes = Pick(game, climbs);
        if (routes.Count < Places - 1) new GalHack.Testing.Wanted($"{Places - 1} places nobody lives in with a cache on foot from the way in").Lacked($"{World} ({routes.Count})");
        foreach (Route r in routes)
        {
            foreach (int x in seat.Arrive(r.Site)) yield return x;
            if (seat.Place is not { } place) continue;
            foreach (int x in seat.Put(r.From)) yield return x; // (on the way in's floor the way was worked out from)
            foreach (int x in Walked(place, $"in from the way in to a cache {r.Path.Count} cells in", r.To, done => walk.Follow(place, r.Path, done))) yield return x;
        }
        Check(walk.DoorsOpened > 0 && walk.StairCells > 0 && walk.LadderCells > 0, $"the walks in went through shut doors, stairs and ladders: {walk.DoorsOpened} doors opened with E, {walk.StairCells} stair and {walk.LadderCells} ladder cells");

        // And out of the last one the way it was come into, onto the open ground round it.
        if (routes.LastOrDefault() is { } last && seat.Place is { } out0 && out0.Site == last.Site)
        {
            Layout layout = out0.Inst.Layout;
            Int3 entry = layout.EntranceCell;
            bool ok = false;
            walk.Notes.Clear();
            walking = true;
            foreach (int x in walk.Follow(out0, Enumerable.Reverse(last.Path).ToList(), v => ok = v)) yield return x;
            Vector3 outward = out0.ToWorld(new Vector3(entry.X + 0.5f, entry.Y, entry.Z + 0.5f) + new Vector3(layout.EntranceFacing.Vec().X, 0, layout.EntranceFacing.Vec().Z) * 12f);
            foreach (int x in seat.Drive.WalkTo(outward, 1.5f, 30f, sprint: false, dig: false, hop: false)) yield return x;
            walking = false;
            Vector3 f = game.Survivor.WorldFeet;
            float over = f.Y - game.Zone.Grounds.Natural(f.X, f.Z);
            bool inside = layout.Occupied[out0.CellAt(f)];
            Check(ok && !inside && MathF.Abs(over) < 1.5f, $"and out of {seat.Site.Name}'s way in onto the open ground again ({f.DistanceTo(outward):F1} m short, {(inside ? "inside its footprint" : "outside it")}, {over:F1} m over the ground{(ok ? "" : $"; the walk to the way in stopped: {string.Join("; ", walk.Notes.TakeLast(2))}")})");
        }
        else Fail($"walked out of the last place again: {(routes.Count == 0 ? "no place was walked into" : $"the sleeper is not in {routes[^1].Site.Name}, the last walked into")}");
        Check(rescues == 0 && worst < 1.5f, $"no teleports on any walk (the largest move in a tick {worst:F2} m), never rescued ({rescues})");

        stuck.AddRange(Wildlife.Interpenetration.Scan(game.Zone.Wildlife.Sim));
        Check(stuck.Count == 0, $"no creature of the {walked} places walked, or of the ground round the last, is inside a wall or a floor ({creatures} in them{(stuck.Count > 0 ? $"; e.g. {string.Join(", ", stuck.Take(3).Select(c => $"{c.Species.CommonName} at {Wildlife.Interpenetration.Middle(c)}"))}" : "")})");
        game.QueueFree();
        yield return 0;
    }

    /// <summary>
    /// The other places to walk, in the run's rolled order (the ladders' family left to its own walk), one of a family before any
    /// family's second (a city's lots are many), none with people in it (PlacePeopleTest's, whose gates can be barred), each with its best way to a cache:
    /// those that bring a kind of shut door, stair or ladder the picks still lack first.
    /// </summary>
    List<Route> Pick(Game.Game game, string ladders)
    {
        var all = new List<Route>();
        int have = 0, looked = 0;
        // (A family's second place only once every family has had its turn: a small world may have few.)
        foreach (PoiSite site in Shuffled(game).Where(s => s.Family.Id != ladders).GroupBy(s => s.Family).SelectMany(g => g.Select((s, i) => (s, i))).OrderBy(t => t.i).Select(t => t.s))
        {
            if (all.Count >= Places - 1 && (have & 3) == 3 || looked == Scanned) break;
            if (site.Instance.Townsfolk != null) continue;
            looked++;
            Route best = Best(site);
            GD.Print($"  ({site.Name} [{site.Family.Id}]: {(best == null ? $"no cache on foot within {MaxSteps} cells" : $"a cache {best.Path.Count} cells in, {best.Doors} shut doors and {best.Stairs} stair cells on the way")})");
            if (best == null) continue;
            all.Add(best);
            have |= best.Kinds;
        }
        // The ones that bring a kind first, then the rest as rolled.
        var picks = new List<Route>();
        int got = 0;
        foreach (Route r in all.OrderByDescending(r => Pop(r.Kinds)).ToList())
        {
            if ((r.Kinds & ~got) == 0) continue;
            picks.Add(r);
            got |= r.Kinds;
        }
        picks.AddRange(all.Except(picks));
        return picks.Take(Places - 1).ToList();
    }

    /// <summary>
    /// A place's best way to a cache from its way in (of its 24 nearest caches), on its routes as they will be once it stands (its
    /// rooms dressed, read from a memory of its own as the game will plan it): within <see cref="MaxSteps"/> cells, by its floors and
    /// stairs (no lift, ladder or drop), the most kinds on it, then the most of them, then the shortest.
    /// </summary>
    static Route Best(PoiSite site)
    {
        PoiInstance inst = site.Instance;
        var dressed = new PlaceMemory(site);
        dressed.Rooms = Decor.Shared?.Plan(dressed);
        PoiGenerator.Gen.NavGrid nav = Place.NavOf(dressed);
        Int3 entry = inst.Layout.EntranceCell, from = entry;
        for (int k = 0; k < 27 && !nav.Standable(from); k++) from = entry + new Int3(k % 3 - 1, k / 9 - 1, k / 3 % 3 - 1);
        Route best = null;
        foreach (LootCache c in inst.Caches.Where(c => !c.Secret).OrderBy(c => c.Cell.Manhattan(entry)).Take(24))
        {
            if (nav.AccessCell(c.Cell) is not Int3 to || nav.FindPath(from, to, 200_000) is not { Count: <= MaxSteps } path || !Afoot(inst, path)) continue;
            int doors = inst.Layout.Doorways.Count(d => d.Cells.Any(q => inst.Blocks.Get(q) is { Type: BlockType.Door } b && b.Variant is not (DoorState.Open or DoorState.Jammed) && path.Any(p => p == q || p + Int3.Up == q)));
            var r = new Route(site, from, to, path, doors, path.Count(q => inst.Blocks.Get(q).Type == BlockType.Stair));
            if (best == null || (Pop(r.Kinds), r.Doors + r.Stairs, -r.Path.Count).CompareTo((Pop(best.Kinds), best.Doors + best.Stairs, -best.Path.Count)) > 0) best = r;
        }
        return best;
    }

    /// <summary>A way by floors and stairs only: no lift's stops, ladder (the ladders' place climbs one, ClimbTest's way), jammed door's squeeze or drop down a hole; a storey at a step.</summary>
    static bool Afoot(PoiInstance inst, List<Int3> path) =>
        !path.Any(q => inst.Blocks.Get(q).Type == BlockType.Ladder || inst.Blocks.Get(q) is { Type: BlockType.Door, Variant: DoorState.Jammed } || inst.Blocks.Get(q + Int3.Up) is { Type: BlockType.Door, Variant: DoorState.Jammed })
        && !Enumerable.Range(1, path.Count - 1).Any(i => Math.Abs(path[i].Y - path[i - 1].Y) > 1 || path[i].X == path[i - 1].X && path[i].Z == path[i - 1].Z && path[i].Y != path[i - 1].Y);

    /// <summary>A ladder (ClimbTest's run) and the ways on foot to its foot (null: none, the sleeper is put there) and from its top on to a cache (null: none, its top is the end).</summary>
    sealed record LadderWay(ClimbTest.Run Run, List<Int3> ToFoot, List<Int3> On);

    /// <summary>
    /// A way to a cache through one of the place's ladders with a floor at both ends: on foot from where the sleeper stands to its
    /// foot, up it, and on foot to the cache nearest from its top, the shortest such; else the first whose top has a cache on foot
    /// from it, from its foot. Null if the place has no such ladder.
    /// </summary>
    static LadderWay ThroughLadder(Place place, Int3 from)
    {
        var nav = place.Nav();
        List<Int3> OnFoot(Int3 a, Int3 b) => nav.FindPath(a, b, 200_000) is { } p && Afoot(place.Inst, p) ? p : null;
        var ways = ClimbTest.Runs(place).Where(r => r.Foot != null && r.Top != null).Select(r => new LadderWay(r, OnFoot(from, r.Foot.Value),
            place.Inst.Caches.Where(c => !c.Secret).Select(c => nav.AccessCell(c.Cell)).OfType<Int3>().OrderBy(a => a.Manhattan(r.Top.Value)).Take(8)
                .Select(a => OnFoot(r.Top.Value, a)).Where(p => p != null).OrderBy(p => p.Count).FirstOrDefault())).ToList();
        return ways.Where(w => w.ToFoot != null && w.On != null).OrderBy(w => w.ToFoot.Count + w.On.Count).FirstOrDefault()
            ?? ways.OrderBy(w => w.On == null ? 1 : 0).FirstOrDefault();
    }

    static int Pop(int kinds) => System.Numerics.BitOperations.PopCount((uint)kinds);

    /// <summary>A door block on a base (set down whole beside the bunker for the test, printed): it opens as you come up, lets you through, shuts behind you; E works it too.</summary>
    IEnumerable<int> BuiltDoor(Game.Game game, Driver drive)
    {
        game.Survivor.PlaceOutside((game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in drive.UntilSettled()) yield return x;
        GD.Print("-- a door on a base (set-up: its wall set down whole by the bunker, not built by hand) --");
        // Out along a way the bunker's site walks 60 m from its way out (the one nearest straight ahead that has a spot), off the ground its block
        // brings (it reaches under 40 m from the way out every way, the same for every site), on level ground along the way through:
        // where it rises past the gate, your head meets the lintel in the doorway.
        Vector3 start = game.Survivor.WorldFeet with { Y = 0f }, ahead = Vector3.Zero, straight = (game.Bunker.Ahead(14f) with { Y = 0f } - start).Normalized();
        Vector3 through = Vector3.Zero;
        float rise = float.MaxValue;
        foreach (Vector3 way in game.Bunker.Ways.OrderByDescending(w => w.Dot(straight)))
        {
            through = (way with { Y = 0f }).Normalized();
            Level();
            if (rise < float.MaxValue) break;
        }
        void Level()
        {
            for (float d = 10f; d <= PoiSiting.WalkOut - 10f; d += 2f)
            {
                Vector3 p = start + through * d;
                if (game.Bunker.OnMound(p, 8f) || Playthrough.WorksPlanned(game.Zone, p, 8f)) continue; // (its wall's ends and the walk through, 8 m either way, off it and clear of roadside works)
                float low = float.MaxValue, high = float.MinValue;
                for (float k = -7f; k <= 8f; k += 1f)
                {
                    float g = game.Zone.Grounds.Natural(p.X + through.X * k, p.Z + through.Z * k);
                    low = MathF.Min(low, g);
                    high = MathF.Max(high, g);
                }
                if (high - low < rise) { rise = high - low; ahead = p; }
            }
        }
        if (rise == float.MaxValue) throw new InvalidOperationException("SET-UP MISS: no spot for the gate on any way out, off the bunker's ground and clear of the world's roadside works");
        float gateHeading = MathF.Atan2(-through.X, -through.Z);
        GD.Print($"  (the gate stands {(ahead - start).Length():F0} m out, where the ground rises {rise:F2} m along the way through)");
        ahead.Y = game.Zone.Grounds.Natural(ahead.X, ahead.Z) + 0.5f; // its lowest cells' feet on the ground
        string plan = "schema galhack.blueprint\nversion 1\nname \"Gate\"\ngrid 1m\nmode base\ngravity off\nblock -3..-1 0..1 0 iron-plated\nblock 1..3 0..1 0 iron-plated\nblock -3..3 2 0 iron-plated\nblock 0 0 0 door-plain-1x2x1\nblock 4 0 0 core\n";
        var s = GalHack.Structures.Blueprint.Load(plan, game.Zone.Data.Catalogue, out List<string> errors);
        Check(s != null && errors.Count == 0, $"the gate's blueprint loads {string.Join("; ", errors)}");
        if (s == null) yield break;
        s.DirtyChunks.Clear();
        foreach (int x in Playthrough.ClearPad(game.Zone, ahead, s)) yield return x; // (in a wood its walk through ends at a trunk)
        var gate = Slice.Vessels.Vessel.SpawnBase(game.Zone, TestRows.Ours(s), ahead.ToNumerics(), gateHeading);
        foreach (int x in drive.Wait(60)) yield return x; // (a second, the doors' own updates run: shut it stays)
        var cell = new GalHack.Structures.Int3(0, 0, 0);
        Vector3 door = gate.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, cell));
        Check(!Slice.Vessels.BlockDoors.IsOpen(gate, cell), "the built door stands shut with nobody near");
        Vector3 along = (gate.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, new GalHack.Structures.Int3(0, 0, 1))) - door) with { Y = 0f };
        along = along.Normalized();
        if (along.Dot(door - game.Survivor.WorldFeet) < 0f) along = -along;
        Vector3 before = door - along * 6f, past = door + along * 7f;
        foreach (int x in drive.WalkTo(before, 1f, 20f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in drive.WalkTo(door + along * 1.8f, 0.6f, 12f, sprint: false, dig: false, hop: false)) yield return x;
        Vector3 f = game.Survivor.WorldFeet;
        Check((f - door).Dot(along) > 0.5f && game.Doors.Opened >= 1, $"it opens as you walk up (your own structure), and you walk through ({(f - door).Dot(along):F1} m past it)");
        Check(game.Doors.AnyOpen(gate), "an open door is there to read (its force field's hook)");
        foreach (int x in drive.WalkTo(past, 1f, 12f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in drive.Wait(90)) yield return x;
        Vector3 walked = game.Survivor.WorldFeet;
        Check(!Slice.Vessels.BlockDoors.IsOpen(gate, cell), $"and it shuts behind you, solid again ({(walked + Vector3.Up * 0.9f).DistanceTo(door):F1} m off it, {game.Doors.Opened} opened, {game.Doors.Shut} shut)");
        var ray = PhysicsRayQueryParameters3D.Create(door - along * 1.5f, door + along * 1.5f, Layers.Hull);
        Check(game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(ray).Count > 0, "the shut leaf collides");
        // E works it too, from reach: walk up, it opens; E shuts it; it stays shut while you stand there.
        foreach (int x in drive.WalkTo(door + along * 2.2f, 0.5f, 12f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in drive.LookAt(door, 8)) yield return x;
        string prompt = game.UsePrompt();
        foreach (int x in drive.Tap(Key.E)) yield return x;
        foreach (int x in drive.Wait(60)) yield return x;
        Check(prompt == "E  Shut the door" && !Slice.Vessels.BlockDoors.IsOpen(gate, cell), $"'{prompt}': E shuts it, with the same sliding leaves, and it stays shut beside you");
        // Back to 3 m off, past where it opens by itself and short of where it shuts: only E opens it there.
        foreach (int x in drive.WalkTo(door + along * 3f, 0.25f, 8f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in drive.LookAt(door, 8)) yield return x;
        foreach (int x in drive.Tap(Key.E)) yield return x;
        foreach (int x in drive.Wait(30)) yield return x;
        Check(Slice.Vessels.BlockDoors.IsOpen(gate, cell), $"E opens it again from {(game.Survivor.WorldFeet + Vector3.Up * 0.9f).DistanceTo(door):F1} m off, where it would not open by itself");
    }
}
