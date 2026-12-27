using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Planets.Gen;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vehicles;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using PInt3 = PoiGenerator.Gen.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A visiting ship puts down in a place's open ground (the owner, 24 Dec), and its asking what stands there is one building of the place with whoever walks up to it: a place asked for by a ship's
/// search and by a sleeper is made once, whichever asks first, and stands for the sleeper as many ticks after it is asked for as where no ship is looking (the same world played without the search).
/// What it asks is the map a place's build leaves, whoever built it: on every kind of place the map says of each column what the blocks do, and a search has the same spot on the same tick whether it
/// had to have the place built itself or somebody had before it, a typed place (an airfield) as any other. No tick waits for the build: with it held back on its worker a ship on its way in holds
/// over its spot and comes down where it does with the place long built. And a place play has changed is asked as it stands: a ship keeps clear of a container and of a constructor put down where it would
/// have landed, and lands in a gap shot in what stood in its way.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/LandInYardTest.tscn [-Extra '--seed=N','--type=K','--part=meet|map|first|typed|held|changed|gap','--shots=folder'] [-Window]
/// </summary>
public partial class LandInYardTest : FocusScene
{
    protected override double WatchdogMinutes => 40;

    /// <summary>The place that is walked up to is this far from where the sleeper stands before, m, or further: nothing of it is made till it is asked for.</summary>
    const float Far = 1500f;

    /// <summary>Blocks cut to open a gap, at most.</summary>
    const int MostCut = 300;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    /// <summary>How long a place took from when its world's tick asked for it to standing, and what the tick waited for a worker.</summary>
    readonly record struct Stood(string Name, long Asked, long Ticks, int Made, string Waits, bool During = false);

    protected override IEnumerable<int> Scenario()
    {
        var met = new Wanted("ship of its own, and two places with room for it that nobody has come near", tries: 10);
        var boxed = new Wanted("place a ship lands in", tries: 10);
        var gap = new Wanted("yard with something in it to cut that a ship would land where it stands", tries: 10);
        var first = new Wanted("place nobody has built that a ship lands in", tries: 10);
        var typed = new Wanted("typed place nobody has built that a ship lands in", tries: 10);
        var held = new Wanted("place nobody has built with two spots a ship lands on", tries: 10);
        // (Few worlds have a typed place nobody has built when the sleeper wakes, with a spot clear of trees: asked for by name it is looked for till found, else looked at where there is one.)
        bool maps = Part("map"), chance = Arg("part") == null;
        if (chance) typed.Have();
        foreach (var (want, part) in new[] { (met, "meet"), (boxed, "changed"), (gap, "gap"), (first, "first"), (typed, "typed"), (held, "held") }) if (!Part(part)) want.Have();
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!met.Again && !boxed.Again && !gap.Again && !first.Again && !typed.Again && !held.Again && !maps) yield break;
            World = world;
            var (alone, both) = (new List<Stood>(), new List<Stood>());
            PoiSite last = null;
            if (met.Again)
            {
                foreach (int x in Arrive()) yield return x;
                foreach (int x in WalkUp(false, alone, _ => { })) yield return x;
                foreach (int x in Leave()) yield return x;
                if (alone.Count < 2) { met.Lacked($"{world}"); continue; }
            }
            foreach (int x in Arrive()) yield return x;
            if (met.Again)
            {
                foreach (int x in WalkUp(true, both, p => last = p)) yield return x;
                if (both.Count == 2 && both[0].During) met.Have();
                else met.Lacked($"{world}: {(both.Count == 2 ? $"the search had {both[0].Name} made before the sleeper came" : "the ship's search built none of them")}");
                for (int i = 0; i < both.Count; i++)
                    Check(both[i].Made == 1 && both[i].Ticks <= alone[i].Ticks && both[i].Asked <= alone[i].Asked,
                        $"a place a ship's search asks what stands in and a sleeper walks up to is made once, and stands as soon as with no ship looking: {both[i].Name}, asked for by {(i == 0 ? "the search first" : "the sleeper first")}, its blocks made {both[i].Made} time(s), standing {both[i].Ticks} ticks after it was asked for, {alone[i].Ticks} with no ship looking ({both[i].Waits}; {alone[i].Waits})");
            }
            if (first.Again) foreach (int x in Alike(first, typed: false)) yield return x;
            if (typed.Again || chance) foreach (int x in Alike(typed, typed: true)) yield return x;
            if (held.Again) foreach (int x in Held(held)) yield return x;
            if (maps) foreach (int x in Maps()) yield return x;
            maps = false;
            if (Zone.Traffic.Ship is { } ship && (last ??= Roomy(ship.Vessel.Structure).FirstOrDefault()) != null)
            {
                if (boxed.Again) foreach (int x in Boxed(ship, last, boxed)) yield return x;
                if (gap.Again) foreach (int x in Cut(ship, last, gap)) yield return x;
            }
            else if (boxed.Again || gap.Again) foreach (Wanted want in new[] { boxed, gap }.Where(w => w.Again)) want.Lacked($"{world}: no ship, or no place with room");
            foreach (int x in Leave()) yield return x;
        }
    }

    bool Part(string name) => Arg("part") is not { } only || only.Split('+').Contains(name);

    /// <summary>A place nobody has built searched twice, from the same tick on: the search has it built the first time, and the second time it has been, its blocks gone again as the far drawing leaves them.</summary>
    IEnumerable<int> Alike(Wanted first, bool typed)
    {
        if (Zone.Traffic.Ship is not { } ship) { first.Lacked($"{World}: no ship"); yield break; }
        foreach (PoiSite p in Roomy(ship.Vessel.Structure, typed).Where(p => Parts(p).Any(o => o.Over == null)).Take(4).ToList())
        {
            var found = new List<(SkyTraffic.LandingSpot? Spot, long Ticks)>();
            int built = Zone.Traffic.PlacesBuilt.Count, asked = Zone.Traffic.PlacesAsked;
            for (int i = 0; i < 2; i++)
            {
                for (int t = 0; t < 3600 && !Zone.Places.Idle; t++) yield return 0;
                if (i == 1)
                {
                    for (int t = 0; t < 300; t++) yield return 0; // (the far drawing makes its mesh of it, and lets its blocks go)
                    foreach (PoiSite o in Parts(p)) o.DropGrid();
                }
                long from = Zone.Tick;
                foreach (int x in Search(ship.Vessel, p)) yield return x;
                found.Add((_found, Zone.Tick - from));
            }
            int here = Zone.Traffic.PlacesBuilt.Count - built;
            if (found[0].Spot is not { InPlace: true }) { GD.Print($"  ({p.Name}: its trees or rocks)"); continue; }
            first.Have();
            // (A worker too busy to have it built by its tick holds the answer up, never a tick: the same spot, as many ticks later.)
            long late = here > 0 ? Zone.Traffic.PlacesBuilt[built].Late : 0;
            bool made = Parts(p).Any(o => o.Built.Blocks != null);
            Check(here == 1 && Zone.Traffic.PlacesAsked - asked == 2 && Same(found[0].Spot, found[1].Spot) && found[0].Ticks - late == found[1].Ticks && !made,
                $"a ship's search has the same spot in {(typed ? "a typed place" : "a place")}, on the same tick but for what its build came late, whether it had the place built itself or somebody had: {p.Name}, {Parts(p).Count} part(s), {Parts(p).Sum(o => o.Filled)} cells, built for the first search in {(here > 0 ? Zone.Traffic.PlacesBuilt[built].Ms : 0):F0} ms, {found[0].Ticks} ticks ({late} of them late) and {found[1].Ticks}, the spots {(found[0].Spot is { } a && found[1].Spot is { } b ? $"{(a.At - InCopy(b.At, a.At)).Length():F2} m apart" : "not both found")}; its blocks {(made ? "made" : "not made")} again to ask");
            yield break;
        }
        first.Lacked($"{World}: no {(typed ? "typed " : "")}place nobody had built with a spot clear of trees; of {Zone.Planet.Pois.Count(p => p.Generated)}, {Zone.Planet.Pois.Count(p => p.Generated && p.Over == null)} nobody had, {Roomy(ship.Vessel.Structure, typed).Count(p => Parts(p).Any(o => o.Over == null))} of them with room");
    }

    /// <summary>A point in the copy of the round world another is in: a search tells its spot in the copy its ship is nearer to, and one half a world off changes sides as it flies.</summary>
    N.Vector3 InCopy(N.Vector3 at, N.Vector3 near) => Zone.Planet.NearestCopy(at.ToGodot(), near.ToGodot()).ToNumerics();

    /// <summary>Two searches' answers are one spot, to the hair a position loses once round the world.</summary>
    bool Same(SkyTraffic.LandingSpot? one, SkyTraffic.LandingSpot? other) => one is { } a && other is { } b
        && (a.At - InCopy(b.At, a.At)).Length() < 0.01f && MathF.Abs(a.Heading - b.Heading) < 0.001f && MathF.Abs(a.Gap - b.Gap) < 0.01f
        && (a.Wooded, a.InPlace, a.Deck != null) == (b.Wooded, b.InPlace, b.Deck != null);

    /// <summary>A place's build held back on its worker (planted): ten seconds at the least, then till the test lets it go.</summary>
    sealed class Plant
    {
        public volatile bool Holds;
        public readonly System.Threading.ManualResetEventSlim Go = new();
        public void Hold()
        {
            if (Go.IsSet) return;
            Holds = true;
            System.Threading.Thread.Sleep(10_000);
            Go.Wait(20_000);
            Holds = false;
        }
    }

    /// <summary>The longest there may be between two ticks while the build is held back, ms: ten seconds and more if one waited for it.</summary>
    const double Frozen = 2000;

    /// <summary>
    /// A ship on its way in to a spot in a place nobody has built, taken when it gets there: it holds over it and looks for another, and the build that look asks for is held back on its worker.
    /// No tick waits for it, and the ship comes down on the spot it takes when the same is played again with the place long built.
    /// </summary>
    IEnumerable<int> Held(Wanted held)
    {
        if (Zone.Traffic.Ship is not { } ship) { held.Lacked($"{World}: no ship"); yield break; }
        Structure s = ship.Vessel.Structure;
        float reach = RoughGroundSweep.Reach(s);
        var stands = new Standing(s, new StructureVessel(s, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        foreach (PoiSite p in Roomy(s).Where(p => p.Over == null).Take(4).ToList())
        {
            Yard yard = Yard.Of(Zone.Planet, p, reach);
            LandingGround land = Land(s, p, yard, 60f + reach);
            SkyTraffic.LandingSpot to = yard.Spots(new N.Vector3((float)p.Center.X, 0f, (float)p.Center.Z)).Where(at => !land.Taken(at, reach)).Select(at => (At: at, On: stands.On(land.FloorAt(at, reach), Basis.Identity, at.X, at.Z)))
                .Where(o => o.On is (_, 0f)).Select(o => new SkyTraffic.LandingSpot(o.At with { Y = o.On.Value.Y }, 0f, InPlace: true)).First();
            Device taken = Device.Place(Zone, Zone.Data.Items.Machines.Get("survival"), "survival-constructor", Zone.Grounds.NaturalAt(to.At.X, to.At.Z), 0f, GalHack.Claims.Claim.Sleepers); // STAGING: what it finds on its spot
            var plant = new Plant();
            Action<PoiInstance> hold = _ => plant.Hold();
            p.Fit.Add(hold);
            var down = new List<SkyTraffic.LandingSpot>();
            (int ticks, double worst, int built) = (0, 0, Zone.Traffic.PlacesBuilt.Count);
            string waits = "";
            for (int i = 0; i < 2; i++)
            {
                int away = ship.TurnedAway;
                ship.Bring(p, to);
                TickJobs.Reset();
                long since = 0, last = System.Diagnostics.Stopwatch.GetTimestamp();
                bool was = false;
                for (int t = 0; t < 60 * 60 * 10 && !(ship.TurnedAway > away && ship.Phase == SkyPhase.Landed); t++)
                {
                    yield return 0;
                    bool now = plant.Holds;
                    if (now && since == 0) since = Zone.Tick;
                    if (now || was) (ticks, worst) = (ticks + 1, Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(last).TotalMilliseconds));
                    if (since > 0 && Zone.Tick - since > 2 * PoiPlaces.MostLead + 60) plant.Go.Set(); // (past the latest tick its answer could be due on)
                    (was, last) = (now, System.Diagnostics.Stopwatch.GetTimestamp());
                }
                if (i == 0) waits = TickJobs.ByName;
                plant.Go.Set();
                if (ship.Phase != SkyPhase.Landed || ship.Bound != p) break;
                down.Add(ship.Down);
                ship.Stay(3600f);
                foreach (int x in Play.Drive.Wait(30)) yield return x;
            }
            p.Fit.Remove(hold);
            Zone.TakeDown(taken);
            yield return 0;
            long late = Zone.Traffic.PlacesBuilt.Count > built ? Zone.Traffic.PlacesBuilt[built].Late : 0;
            if (worst <= Frozen && (ticks == 0 || late <= 0 || down.Count < 2 || !down[0].InPlace)) { GD.Print($"  ({p.Name}: held back over {ticks} ticks, {late} late, down {down.Count} time(s){(down.Count > 0 && !down[0].InPlace ? ", out of the place" : "")})"); continue; }
            held.Have();
            float apart = down.Count == 2 ? new Vector2((float)Mathx.WrapDelta(down[0].At.X - down[1].At.X, Zone.Planet.Width), (float)Mathx.WrapDelta(down[0].At.Z - down[1].At.Z, Zone.Planet.Height)).Length() : float.NaN;
            Check(worst <= Frozen && late > 0 && apart < 0.01f && down[0].Heading == down[1].Heading,
                $"no tick waits for a place's build that a ship on its way in asks for, and it comes down on the same spot as with the place long built: {p.Name}, its build held back over {ticks} ticks, the longest {worst:F0} ms, the answer {late} ticks past its own; {(down.Count == 2 ? $"down {apart:F2} m from where it comes down with the place built" : $"down {down.Count} time(s)")} ({waits})");
            yield break;
        }
        held.Lacked($"{World}: no place nobody had built with a second spot a ship came down on");
    }

    /// <summary>A place's own parts: every one of a typed place, or itself.</summary>
    static List<PoiSite> Parts(PoiSite p) => p.Whole?.Parts ?? new() { p };

    /// <summary>One of every kind of place in the world, built on a worker: what its map says of each column against its blocks as they were built, asked one by one.</summary>
    IEnumerable<int> Maps()
    {
        var off = new List<string>();
        (int kinds, long columns, long over, int most) = (0, 0, 0, 0);
        foreach (PoiSite p in Zone.Planet.Pois.Where(p => p.Generated && p.Laid && !Zone.Places.Keeps(p)).GroupBy(p => p.Family.Id).OrderBy(g => g.Key).Select(g => g.First()).ToList())
        {
            var read = System.Threading.Tasks.Task.Run(() => Unlike(p));
            while (!read.IsCompleted) yield return 0;
            var (all, solid, wrong) = read.Result;
            if (!Zone.Places.Keeps(p)) p.DropGrid();
            (kinds, columns, over, most) = (kinds + 1, columns + all, over + solid, Math.Max(most, p.Over.Bytes));
            if (wrong > 0) off.Add($"{p.Name}, {wrong} of {all} columns");
        }
        Check(kinds > 0 && over > 0 && off.Count == 0,
            $"what a place's kept map says stands over its ground is what its blocks have there, column by column, on every kind of place in the world: {kinds} kinds, {columns} columns, {over} of them built over, {most} bytes the biggest map{(off.Count > 0 ? $"; unlike: {string.Join("; ", off.Take(5))}" : "")}");
    }

    /// <summary>A place's columns, a pace round it with them, those its blocks, a wreck lying there or a room's floor take, and those its map says otherwise of. Worker-safe.</summary>
    internal static (int All, int Solid, int Wrong) Unlike(PoiSite p)
    {
        BlockGrid blocks = p.Grid();
        HashSet<(int, int)> lies = CapitalHull.Of(p.Layout)?.Lies().Select(v => ((int)MathF.Floor(v.X), (int)MathF.Floor(v.Z))).ToHashSet() ?? new();
        foreach (PlacedModule m in p.Layout.Modules.Where(m => m.Kind is ModuleKind.Room or ModuleKind.Hall or ModuleKind.Vault)) // (furnished as somebody comes near)
            foreach (PInt3 c in m.Cells)
                if (c.Y >= 0) lies.Add((c.X, c.Z));
        (int all, int over, int wrong) = (0, 0, 0);
        for (int x = blocks.Min.X - 2; x <= blocks.Max.X + 2; x++)
            for (int z = blocks.Min.Z - 2; z <= blocks.Max.Z + 2; z++)
            {
                bool solid = lies.Contains((x, z));
                for (int y = Math.Max(0, blocks.Min.Y); y <= blocks.Max.Y && !solid; y++) solid = BlockInfo.Collides(blocks.Get(new PInt3(x, y, z)).Type);
                all++;
                if (solid) over++;
                if (p.Over.At(x, z) != solid) wrong++;
            }
        return (all, over, wrong);
    }

    IEnumerable<int> Arrive()
    {
        // SET-UP: the far drawing's own building stopped, on its thread, at the first place it makes away from the sleeper's start, so what makes one further off is the search or the sleeper. (It begins as the
        // world is made, before any tick of this, and has every place of a world with few of them built by the time the world is up.)
        using var held = new System.Threading.ManualResetEventSlim();
        void Stop(PoiSite made)
        {
            if (System.Threading.Thread.CurrentThread.Name != "Place builds" || Play.Game.Zone.Planet is not { } planet) return;
            // (Nearest first: every one nearer than this is built.)
            Vector3 start = new((float)planet.Landing.X, 0f, (float)planet.Landing.Y);
            if ((planet.NearestCopy(new Vector3((float)made.Center.X, 0f, (float)made.Center.Z), start) - start).Length() > Far) held.Wait();
        }
        PoiSite.Made += Stop;
        foreach (int x in Begin()) yield return x;
        PoiSite.Made -= Stop;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the ship and the place, never the sleeper's body");
        _game.Mode = GalHack.Items.GameMode.Creative;
        Zone.Pois.Builds.Hold = () => true;
        held.Set();
        for (int i = 0; i < 7200 && !Zone.Traffic.Rolled; i++) yield return 0;
    }

    IEnumerable<int> Leave()
    {
        _game.QueueFree();
        yield return 0;
        yield return 0;
    }

    static float Half(PoiSite p) => MathF.Max(p.Stamp.MaxX - p.Stamp.MinX, p.Stamp.MaxZ - p.Stamp.MinZ) * 0.5f;

    Vector3 Middle(PoiSite p) => Zone.Planet.NearestCopy(new Vector3((float)p.Center.X, p.Origin.Y, (float)p.Center.Z), _game.Survivor.WorldFeet);

    float Off(PoiSite p) => new Vector2(Middle(p).X - _game.Survivor.WorldFeet.X, Middle(p).Z - _game.Survivor.WorldFeet.Z).Length();

    LandingGround Land(Structure s, PoiSite site, Yard yard, float round = 60f) => new(Zone.Planet, Zone.Infra, new(), new N.Vector3((float)site.Center.X, 0f, (float)site.Center.Z), Half(site) + round, s.Grid.CellSize * 0.5f, yard);

    /// <summary>The generator's places whose blocks nobody has made, or that were let go, with a spot in their open ground, by their plan, a craft fits on; the slowest to make first. Or its typed places, each by its first part, whatever of them is built.</summary>
    IEnumerable<PoiSite> Roomy(Structure s, bool typed = false)
    {
        var stands = new Standing(s, new StructureVessel(s, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        float reach = RoughGroundSweep.Reach(s);
        foreach (PoiSite p in Zone.Planet.Pois.Where(p => p.Generated && p.Stamp != null && (typed ? p.Whole != null && p.Whole.Parts[0] == p : p.Laid && p.Whole == null && p.Layout != null && p.Built?.Blocks == null)
            && p != Zone.Traffic.Ship?.Bound && Off(p) > Far).OrderByDescending(p => p.Filled))
        {
            if (Yard.Of(Zone.Planet, p, reach) is not { } yard) continue;
            // (A typed place's middle part is one of many: its ground is looked at as far round it as a search does.)
            float round = typed ? SkyTraffic.RoundIt : 60f;
            LandingGround land = Land(s, p, yard, round + reach);
            var c = new N.Vector3((float)p.Center.X, 0f, (float)p.Center.Z);
            if (yard.Spots(c).Where(at => !typed || (at - c).Length() < Half(p) + round).Take(typed ? SkyTraffic.YardLooks : 60).Any(at => !land.Taken(at, reach) && stands.On(land.FloorAt(at, reach), Basis.Identity, at.X, at.Z) is (_, 0f))) yield return p;
        }
    }

    /// <summary>
    /// Two places walked up to, one after the other, each from nothing of it made: the sleeper set down by it on a set tick. <paramref name="search"/>: a ship's search bound for the first has begun
    /// to have it built just before; for the second, the search comes to it while it is being stood up round the sleeper.
    /// </summary>
    IEnumerable<int> WalkUp(bool search, List<Stood> stood, Action<PoiSite> last)
    {
        if (Zone.Traffic.Ship is not { } ship) yield break;
        SkyTraffic sky = Zone.Traffic;
        Structure s = ship.Vessel.Structure;
        var two = new List<PoiSite>();
        foreach (PoiSite p in Roomy(s))
        {
            if (two.All(o => (Middle(o) - Middle(p)).Length() > Far)) two.Add(p);
            yield return 0;
            if (two.Count == 2) break;
        }
        if (two.Count < 2) { GD.Print($"  ({two.Count} of two places with room, of {Zone.Planet.Pois.Count(p => p.Generated && p.Laid && p.Whole == null && p.Built?.Blocks == null)} whose blocks nobody has made or that were let go)"); yield break; }
        for (int i = 0; i < 2; i++)
        {
            PoiSite p = two[i];
            var made = new HashSet<BlockGrid>(ReferenceEqualityComparer.Instance);
            for (int t = 0; t < 3600 && !Zone.Places.Idle; t++) yield return 0;
            long due = (Zone.Tick / 30 + 20) * 30; // (the places' own look round comes every 30 ticks)
            SkyTraffic.SpotSearch q = null;
            // By the search first: its worker has begun on the place two ticks before the sleeper comes. By the sleeper first: its plan is read as the place is being stood up.
            long begins = due - (i == 0 ? SkyTraffic.GroundLead + 2 : 60);
            bool down = false, building = false, during = false, had = false;
            int letGo = 0;
            long asked = 0;
            TickJobs.Reset();
            for (int t = 0; t < 6000 && (stood.Count <= i || q is { Done: false }); t++)
            {
                if (search && q == null && Zone.Tick >= begins) q = sky.FindSpot(p, ship.Vessel);
                if (q is { Done: false }) sky.Advance(q);
                if (p.Built?.Blocks is { } blocks) (_, had) = (made.Add(blocks), true);
                else if (had) (letGo, had) = (letGo + 1, false); // (the far drawing lets a place's blocks go once it has drawn it and nobody has asked for it: made again then, as on any world)
                // By the search first: the sleeper comes as it is being made, on the next of the places' own looks.
                if (search && i == 0 && !down && !building && q?.Yard?.Builds.Contains(p) == true) (building, due) = (true, (Zone.Tick / 30 + 1) * 30);
                if (!down && Zone.Tick >= due)
                {
                    down = true;
                    during = p.Built == null;
                    Vector3 by = Middle(p) + Vector3.Right * (Half(p) + 25f);
                    _game.Survivor.PlaceOutside(Zone.Grounds.NaturalAt(by.X, by.Z).ToNumerics() + N.Vector3.UnitY * 0.2f); // STAGING: come to it from nowhere near
                }
                if (down && asked == 0 && Zone.Places.Building == p.Name) asked = Zone.Tick;
                if (asked > 0 && Zone.Places.PlaceOf(p) is { Ready: true } && stood.Count == i) stood.Add(new(p.Name, asked - due, Zone.Tick - asked, 0, ""));
                yield return 0;
            }
            if (stood.Count <= i) { Fail($"SET-UP MISS: {p.Name} never stood round the sleeper"); break; }
            if (search && (q.Yard?.Builds.Contains(p) != true || i == 0 && !building)) { GD.Print($"  (the search never came to build {p.Name}: {(q.Yard == null ? "no room in it" : "not in time")})"); stood.RemoveAt(i); break; }
            stood[i] = stood[i] with { Made = made.Count - letGo, During = during, Waits = TickJobs.ByName };
            GD.Print($"  ({p.Name}, {p.Filled} cells: asked for {stood[i].Asked} ticks after the sleeper came, stood {stood[i].Ticks} later; its blocks made {made.Count} time(s), let go {letGo}{(during ? ", being made as the sleeper came" : "")}; {TickJobs.ByName}{(q?.Spot is { } spot ? $"; the search's spot {(spot.InPlace ? "in it" : "out of it")}" : "")})");
            last(p);
        }
    }

    /// <summary>The place stood up round the sleeper, just outside it.</summary>
    IEnumerable<int> Beside(PoiSite site)
    {
        Vector3 by = Middle(site) + Vector3.Right * (Half(site) + 25f);
        _game.Survivor.PlaceOutside(Zone.Grounds.NaturalAt(by.X, by.Z).ToNumerics() + N.Vector3.UnitY * 0.2f); // STAGING
        for (int t = 0; t < 6000 && Zone.Places.PlaceOf(site) is not { Ready: true }; t++) yield return 0;
        if (Zone.Places.PlaceOf(site) is not { Ready: true }) throw new InvalidOperationException($"SET-UP MISS: {site.Name} never stood round the sleeper");
    }

    /// <summary>What a ship's search bound for it finds.</summary>
    IEnumerable<int> Search(Vessel v, PoiSite site, IEnumerable<N.Vector3> but = null)
    {
        var q = Zone.Traffic.FindSpot(site, v, but);
        while (!Zone.Traffic.Advance(q)) yield return 0;
        _found = q.Spot;
    }

    SkyTraffic.LandingSpot? _found;

    /// <summary>A constructor set down where the ship would have landed, then a core founded and a container put on it by hand where it would have then: it lands clear of them.</summary>
    IEnumerable<int> Boxed(Skyship ship, PoiSite site, Wanted boxed)
    {
        Vessel v = ship.Vessel;
        float reach = RoughGroundSweep.Reach(v.Structure);
        foreach (int x in Beside(site)) yield return x;
        foreach (int x in Search(v, site)) yield return x;
        if (_found is not { InPlace: true } first) { boxed.Lacked($"{World}: {site.Name}'s trees or rocks"); yield break; }
        boxed.Have();
        Vector3 spot = Zone.Planet.NearestCopy(first.At.ToGodot(), _game.Survivor.WorldFeet);
        spot.Y = Zone.Grounds.Top(spot.X, spot.Z);
        // Once in the ship's own copy of the round world and once in the next: who comes over its seam stands in another than what is there.
        foreach (float copy in new[] { 0f, Zone.Planet.Width })
        {
            Device device = Device.Place(Zone, Zone.Data.Items.Machines.Get("survival"), "survival-constructor", first.At.ToGodot() + Vector3.Right * copy, 0f, GalHack.Claims.Claim.Sleepers); // STAGING: as setting one down by hand leaves it
            foreach (int x in Search(v, site)) yield return x;
            float by = _found is { } past ? GalHack.Physics.MathX.Flat((Zone.Planet.NearestCopy(past.At.ToGodot(), device.At.Origin) - device.At.Origin).ToNumerics()).Length() : 0f;
            Check(by > reach, $"a ship's search keeps clear of a constructor set down in {site.Name} where it would have landed: {(_found is { } where ? $"its next spot is {by:F0} m off, {(where.InPlace ? "in the place" : "by it")}" : "it finds none")}, {reach:F0} m its reach, {(copy == 0f ? "both in one copy of the world" : "the one a copy of the world on from the other")}");
            Zone.TakeDown(device);
            yield return 0;
        }
        HoverBike bike = Zone.Bikes.Place(spot, 0f); // STAGING: as setting one down by hand leaves it
        foreach (int x in Search(v, site)) yield return x;
        float off = _found is { } other ? GalHack.Physics.MathX.Flat((Zone.Planet.NearestCopy(other.At.ToGodot(), bike.Position) - bike.Position).ToNumerics()).Length() : 0f;
        Check(off > reach, $"a ship's search keeps clear of a hover bike parked in {site.Name} where it would have landed: {(_found is null ? "it finds none" : $"its next spot is {off:F0} m off")}, {reach:F0} m its reach");
        Zone.Bikes.Remove(bike);
        yield return 0;
        _game.Survivor.PlaceOutside((spot + new Vector3(4.5f, 0.2f, 0f)).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(40)) yield return x;
        _game.Pack.Add("core", 1);
        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (int x in Play.BlockToToolbar("container", 4)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vessel box = null;
        void Down(Vessel made) => box = made;
        _game.Builder.Started += Down;
        foreach (int x in Play.PlaceOnGround(3, spot)) yield return x;
        _game.Builder.Started -= Down;
        if (box == null) { Fail($"SET-UP MISS: no core went down in {site.Name}'s yard ({_game.Builder.Verdict})"); yield break; }
        bool on = false;
        var (cell, face) = Play.RoomFor(box, "container");
        foreach (int x in Play.PlaceBlock(4, box, cell, face, ok => on = ok)) yield return x;
        if (!on) { Fail($"SET-UP MISS: no container went on it ({_game.Builder.Verdict})"); yield break; }
        foreach (int x in Search(v, site)) yield return x;
        if (_found is not { } clear) { Fail($"a ship still finds somewhere to land by {site.Name} with a container in its yard"); yield break; }
        foreach (int x in Beside(site)) yield return x;
        int inside = 0;
        foreach (int x in Landed(ship, site, clear, (i, _) => inside = i)) yield return x;
        float least = box.Structure.Cells().Min(c => (box.ToWorld(StructureBridge.CellCenter(box.Structure, c.pos)) - v.Body.WorldPosition.ToGodot()) is var d ? new Vector2(d.X, d.Z).Length() : 0f);
        foreach (int x in Snap("container", box.Body.WorldPosition.ToGodot(), v.Body.WorldPosition.ToGodot(), reach)) yield return x;
        Check(ship.Phase == SkyPhase.Landed && inside == 0 && least > reach, $"a ship lands clear of a container put down in {site.Name} where it would have landed: {(clear.InPlace ? "in the place" : "by it")}, the container {least:F0} m from its middle, {reach:F0} m its reach, {inside} of the place's blocks in its hull");
        Zone.Remove(box);
        yield return 0;
    }

    /// <summary>
    /// The spot of a yard with the least of the place's blocks in its way, those cut with a weapon's hits till they are gone; then a ship sent there that has been turned away from the open spots its
    /// search would come to first: it lands in the gap.
    /// </summary>
    IEnumerable<int> Cut(Skyship ship, PoiSite site, Wanted gap)
    {
        Vessel v = ship.Vessel;
        float reach = RoughGroundSweep.Reach(v.Structure);
        foreach (int x in Beside(site)) yield return x;
        foreach (int x in Search(v, site)) yield return x;
        if (_found is not { InPlace: true }) { gap.Lacked($"{World}: {site.Name}'s trees or rocks"); yield break; }
        int inside = 0;
        var stands = new Standing(v.Structure, new StructureVessel(v.Structure, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        Place place = Zone.Places.PlaceOf(site);
        BlockGrid blocks = place.Inst.Blocks;
        N.Vector3 c = new((float)site.Center.X, 0f, (float)site.Center.Z);
        (double X, double Z) At(N.Vector3 p) => (Mathx.WrapX(p.X, Zone.Planet.Width), Mathx.Wrap(p.Z, Zone.Planet.Height));
        float Apart(N.Vector3 a, N.Vector3 b) => new Vector2((float)Mathx.WrapDelta(a.X - b.X, Zone.Planet.Width), (float)Mathx.WrapDelta(a.Z - b.Z, Zone.Planet.Height)).Length();
        var solid = blocks.Blocks().Where(b => b.Cell.Y >= 0 && BlockInfo.Collides(b.Block.Type)).Select(b => (b.Cell, At: new N.Vector3(site.Origin.X + b.Cell.X + 0.5f, 0f, site.Origin.Z + b.Cell.Z + 0.5f))).ToList();
        List<PInt3> InWay(N.Vector3 p) => solid.Where(b => Apart(p, b.At) < reach + 2.5f).Select(b => b.Cell).ToList();
        Yard Read()
        {
            Yard yard = Yard.Of(Zone.Planet, site, reach, planned: false);
            for (int row = 0; row < yard.Rows; row++) yard.Read(site, blocks, row);
            return yard;
        }
        Yard now = Read();
        List<N.Vector3> looked = now.Spots(c).Take(SkyTraffic.YardLooks).ToList(), open = looked.Where(p => now.Open(At(p).X, At(p).Z)).ToList();
        var shut = new List<(N.Vector3 At, List<PInt3> Way)>();
        foreach (N.Vector3 p in looked.Except(open).Where(p => Apart(p, v.Body.WorldPosition) > reach * 2f))
        {
            var way = InWay(p);
            yield return 0;
            if (way.Count is > 0 and <= MostCut && !way.Any(b => blocks.Get(b) is var k && (k.Role is Role.Loot or Role.Terminal or Role.Core or Role.Secret || k.Type is PoiGenerator.Gen.BlockType.Door or PoiGenerator.Gen.BlockType.Core or PoiGenerator.Gen.BlockType.SealedDoor))) shut.Add((p, way));
        }
        foreach (var (p, way) in shut.OrderBy(s => s.Way.Count).Take(40))
        {
            // (It would stand there with them gone: asked with them out, then put back.)
            var had = way.Select(b => blocks.Get(b)).ToList();
            foreach (PInt3 b in way) blocks.Set(b, PoiGenerator.Gen.Block.Air);
            Yard then = Read();
            LandingGround land = Land(v.Structure, site, then);
            bool fits = !land.Taken(p, reach) && stands.On(land.FloorAt(p, reach), Basis.Identity, p.X, p.Z) is (_, 0f);
            for (int i = 0; i < way.Count; i++) blocks.Set(way[i], had[i]);
            yield return 0;
            // (And nothing grows by it, or its search would pass it over for one clear of trees.)
            if (!fits || TickJobs.Now(Zone.Scatter.Later(p, reach + 12f), "a look for a clear gap").Any(g => !Zone.Planet.Felled.Contains(g.Id)
                && Apart(p, new N.Vector3(g.Center.X, 0f, g.Center.Z)) < reach + 1.6f + ScatterSolids.Reach(g))) continue;
            Vector3 seen = Zone.Grounds.NaturalAt(p.X, p.Z) + Vector3.Up; // (from one place each time: the blocks in the way, the gap, the ship in it)
            foreach (int x in Snap("gap-before", seen, Middle(site), reach)) yield return x;
            foreach (PInt3 b in way) Zone.Places.Struck(new PoiPlaces.Hit(place, b, null, null), 1e6f);
            for (int i = 0; i < 120; i++) yield return 0;
            // (Turned away from each open spot before it, from its far side: a ship keeps its own width off where it has been turned away.)
            IEnumerable<N.Vector3> But() => open.Where(o => looked.IndexOf(o) < looked.IndexOf(p)).Select(o => o + N.Vector3.Normalize(o - p) * MathF.Max(0f, reach * 2f - Apart(o, p) + 0.5f));
            foreach (int x in Search(v, site, But())) yield return x;
            gap.Have();
            if (_found is not { } there) { Fail($"a ship finds somewhere to land by {site.Name} with a gap cut in it"); yield break; }
            foreach (int x in Snap("gap-cut", seen, Middle(site), reach)) yield return x;
            foreach (int x in Landed(ship, site, there, (i, _) => inside = i)) yield return x;
            foreach (int x in Snap("gap", seen, Middle(site), reach)) yield return x;
            Check(ship.Phase == SkyPhase.Landed && inside == 0 && Apart(v.Body.WorldPosition, p) < 1f, $"a ship lands in a gap cut in what stood in its way: {way.Count} blocks cut in {site.Name}, and it came down {Apart(v.Body.WorldPosition, p):F1} m from the middle of the gap, {inside} of the place's blocks in its hull");
            yield break;
        }
        gap.Lacked($"{World}: {site.Name}, {shut.Count} spots with something in the way that can be cut, none it would stand on with that cut");
    }

    IEnumerable<int> Landed(Skyship ship, PoiSite site, SkyTraffic.LandingSpot spot, Action<int, Vessel> told)
    {
        ship.Bring(site, spot);
        for (int t = 0; t < 60 * 60 * 10 && ship.Phase != SkyPhase.Landed; t++) yield return 0;
        ship.Stay(3600f);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        told(Within(Zone, ship.Vessel, site), ship.Vessel);
    }

    /// <summary>A place's colliding blocks in a craft's own cells.</summary>
    internal static int Within(SurfaceZone zone, Vessel v, PoiSite p)
    {
        int inside = 0;
        float cell = v.Structure.Grid.CellSize, size = RoughGroundSweep.Reach(v.Structure) + (v.Structure.Bounds().max.Y - v.Structure.Bounds().min.Y) * cell;
        Vector3 at = v.Body.WorldPosition.ToGodot();
        foreach (var (c, b) in p.Grid().Blocks())
        {
            if (!BlockInfo.Collides(b.Type)) continue;
            N.Vector3 l = v.Body.FromWorld(zone.Planet.NearestCopy(new Vector3(p.Origin.X + c.X + 0.5f, p.Origin.Y + c.Y + 0.5f, p.Origin.Z + c.Z + 0.5f), at).ToNumerics()) / cell;
            if (l.Length() * cell < size && v.Structure.Has(new Int3((int)MathF.Round(l.X), (int)MathF.Round(l.Y), (int)MathF.Round(l.Z)))) inside++;
        }
        return inside;
    }

    /// <summary>With --shots=folder: a picture of a spot from beyond it as seen from another, from over the roofs.</summary>
    IEnumerable<int> Snap(string name, Vector3 at, Vector3 to, float reach)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        foreach (int x in Harness.Noon(Zone)) yield return x;
        Vector3 off = ((at - to) with { Y = 0f }).Normalized(), eye = at + (off.LengthSquared() < 0.1f ? Vector3.Right : off) * 22f + Vector3.Up * 14f;
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at.Lerp(to, name.StartsWith("gap") ? 0f : 0.4f) - eye, Vector3.Up), eye);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        string file = $"{dir}/{World.Kind}-{name}.png";
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
