using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.World;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using PInt3 = PoiGenerator.Gen.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What a landing asks of the world's plan, held against what that plan builds (the owner, 24 Dec: a road or a place is ground to land on, but for what stands in the way):
/// everything by the roads and on them keeps inside the box its own plan states; the ground's height on a road is the road's, and a bridge's deck is at its route's; and,
/// in a place, nothing stands on a spot a landing calls open there, once it is built and furnished.
/// </summary>
public partial class RoughGroundSweep
{
    /// <summary>Places built a world for the count of their open ground, and pieces of each kind looked at.</summary>
    const int YardsEach = 5, YardsLooked = 60, PiecesEach = 8;

    readonly List<string> _out = new(), _yards = new();
    readonly SortedDictionary<string, (int Seen, double Worst)> _pieces = new();
    readonly SortedDictionary<string, (double Ms, double Most, int Many)> _measured = new();
    int _decks, _deckFits, _deckIn, _bridged, _bridgedFit, _bridgedIn, _yardSpots, _yardClear, _yardThings, _yardHoled, _yardSpared, _yardTrees, _yardPlaces, _yardOpen, _yardStillOpen, _roadPoints;
    float _roadWorst;
    int _yardBuilt, _roadOff, _roadCrossed;
    readonly SortedDictionary<string, (int Seen, int Open)> _yardFamilies = new();
    int _small, _smallSquare, _smallWorlds, _squareWorlds;
    readonly SortedDictionary<string, int> _deckKinds = new();
    (double Ms, string What) _slowest, _slowFrame;

    /// <summary>Worlds all of whose places are built for what their maps say and come to (every world with --part=maps).</summary>
    const int MapsWorlds = 3;

    readonly List<string> _mapsOff = new(), _hadBuilt = new(), _unmarked = new();
    int _mapped, _maps, _ownAsked, _ownBuilt, _laterAsked, _laterBuilt;
    double _builtWorst;
    readonly SortedDictionary<string, (int Least, int Most, int Seen)> _cells = new();

    /// <summary>The places its searches asked what stands in them, and those of them nobody had built by then: the world's own search for its ship's home as it loaded, and the sweep's after it.</summary>
    void Asked(SkyTraffic sky, WorldChoice world, bool own)
    {
        int asked = sky.PlacesAsked, built = sky.PlacesBuilt.Count;
        if (own) (_ownAsked, _ownBuilt, _before) = (_ownAsked + asked, _ownBuilt + built, (asked, built));
        else (_laterAsked, _laterBuilt) = (_laterAsked + asked - _before.Asked, _laterBuilt + built - _before.Built);
        foreach (var (site, ms, _) in sky.PlacesBuilt.Skip(own ? 0 : _before.Built))
        {
            _hadBuilt.Add($"{site.Family.Name} ({site.Filled} cells) {ms:F0} ms of {(PoiPlaces.LeadOf(site)) * 1000 / Engine.PhysicsTicksPerSecond}{(own ? " as the world loaded" : "")}");
            _builtWorst = Math.Max(_builtWorst, ms);
        }
    }

    (int Asked, int Built) _before;

    /// <summary>The cells every place's plan fills, by its kind.</summary>
    void Cells(SurfaceZone z)
    {
        foreach (PoiSite p in z.Planet.Pois.Where(p => p.Generated && p.Laid))
        {
            string kind = $"{p.Family.Name}{(p.Whole != null ? " (typed)" : "")}";
            var (least, most, seen) = _cells.GetValueOrDefault(kind, (int.MaxValue, 0, 0));
            _cells[kind] = (Math.Min(least, p.Filled), Math.Max(most, p.Filled), seen + 1);
        }
    }

    /// <summary>Every place of a world built, on a worker: what its map says against its blocks, what all the maps come to, and the spots a landing has by its plans that what it is built with takes.</summary>
    IEnumerable<int> Maps(Game.Game game, WorldChoice world, Structure craft)
    {
        SurfaceZone z = game.Zone;
        long bytes = 0, blocks = 0;
        int maps = 0, most = 0, stood = 0, off = 0;
        string biggest = "";
        PoiSite reading = null;
        Func<PoiSite, bool> keeps = z.Pois.Keeps;
        z.Pois.Keeps = p => p == reading || keeps(p); // SET-UP: the far drawing lets a place's blocks go once it has drawn it, or the city tile it is in: not while they are read here on a worker
        var clock = Stopwatch.StartNew();
        foreach (PoiSite p in z.Planet.Pois.Where(p => p.Generated && p.Laid && !z.Places.Changed(p)).ToList())
        {
            reading = p;
            // (One that has stood here was furnished, its generator's props gone for the library's: its blocks are no longer those it is built with.)
            var read = System.Threading.Tasks.Task.Run(() => p.Grid().Print() == p.GridPrint ? (LandInYardTest.Unlike(p), Unmarked(z, p)) : ((0, 0, 0), (new(), 0)));
            while (!read.IsCompleted) yield return 0;
            var ((all, _, wrong), (bare, outside)) = read.Result;
            off += outside;
            if (all == 0) stood++;
            else if (bare.Count > 0) _unmarked.Add($"{world}, {(p.Whole != null ? p.Stamp.Name : p.Name)}, {p.State}: {bare.Count} columns ({string.Join("; ", bare.Take(12))}{(bare.Count > 12 ? "; and more" : "")})");
            if (wrong > 0) _mapsOff.Add($"{world}, {p.Name}: {wrong} of {all} columns");
            if (!z.Places.Keeps(p)) p.DropGrid();
            (maps, bytes, blocks) = (maps + 1, bytes + p.Over.Bytes, blocks + p.Filled);
            if (p.Over.Bytes > most) (most, biggest) = (p.Over.Bytes, p.Name);
        }
        z.Pois.Keeps = keeps;
        if (craft != null)
            foreach (var kind in z.Planet.Pois.Where(p => p.Generated && p.Laid && p.Stamp != null && !z.Places.Changed(p)).GroupBy(p => (object)p.Whole ?? p).GroupBy(g => g.First().Whole != null).ToList())
            {
                (int roomy, int plan, int built) = (0, 0, 0);
                var none = new List<string>();
                foreach (PoiSite p in kind.Select(g => g.First()))
                {
                    yield return 0;
                    if (Yard.Of(z.Planet, p, Reach(craft)) is not { } yard) continue;
                    var open = yard.Spots(new N.Vector3((float)p.Center.X, 0f, (float)p.Center.Z)).Select(s => (X: Mathx.WrapX(s.X, z.Planet.Width), Z: Mathx.Wrap(s.Z, z.Planet.Height))).Where(s => yard.Open(s.X, s.Z)).ToList();
                    if (open.Count == 0) continue;
                    yard.AsBuilt();
                    int still = open.Count(s => yard.Open(s.X, s.Z));
                    (roomy, plan, built) = (roomy + 1, plan + open.Count, built + still);
                    if (still == 0) none.Add($"{p.Name}, {p.State}, of {open.Count}");
                }
                GD.Print($"sweep |   spots of {world}'s {(kind.Key ? "typed" : "other")} places: {roomy} with room by their plan, {plan} spots, {built} still open as they are built; {none.Count} left with none{(none.Count > 0 ? $" ({string.Join("; ", none)})" : "")}");
            }
        (_mapped, _maps) = (_mapped + 1, _maps + maps - stood);
        GD.Print($"sweep |   maps: {maps} of {world}'s {z.Planet.Pois.Count} places, {blocks} cells, {bytes / 1024.0:F1} KB of maps in all, the biggest {most} bytes ({biggest}); {stood} have stood and aren't as built; {off} solid columns of typed places off their ground; built in {clock.Elapsed.TotalSeconds:F0} s");
    }

    /// <summary>The columns of a place with anything solid it is built or furnished with, that a landing's map of it as it is built (a typed place's: all its parts') doesn't take; and those of a typed place off its ground, which its map has no word for. Worker-safe.</summary>
    static (List<string> Bare, int Off) Unmarked(SurfaceZone z, PoiSite p)
    {
        var solid = new Dictionary<(int X, int Z), string>();
        foreach (var (cell, block) in p.Grid().Blocks())
            if (cell.Y >= 0 && BlockInfo.Collides(block.Type)) solid.TryAdd((cell.X, cell.Z), $"{block.Type} {cell.Y} m up");
        foreach (var room in z.Decor.Plan(new PlaceMemory(p, z.Decor)).Values)
            foreach (PInt3 c in room.Cells)
                if (c.Y >= 0) solid.TryAdd((c.X, c.Z), "furniture");
        Yard typed = p.Whole == null ? null : Yard.Of(z.Planet, p, 0f);
        typed?.AsBuilt();
        PInt3 e = p.Layout.EntranceCell;
        var bare = new List<string>();
        int off = 0;
        foreach (var (c, it) in solid)
        {
            bool? taken = p.Whole == null ? p.Over.At(c.X, c.Z) : typed?.Taken(p.Origin.X + c.X + 0.5, p.Origin.Z + c.Z + 0.5);
            if (taken == null) off++;
            else if (taken == false) bare.Add($"{it}, {c.X - e.X} and {c.Z - e.Z} m from its way in");
        }
        return (bare, off);
    }

    /// <summary>Every kind of the roads' pieces, some of each at random: nothing drawn or solid of one stands over the ground out of the boxes it states (by a hand).</summary>
    IEnumerable<int> Pieces(Game.Game game, WorldChoice world)
    {
        SurfaceZone z = game.Zone;
        PlanetWorld planet = z.Planet;
        foreach (var kind in z.Infra.Planning.Result.Values.SelectMany(l => l).GroupBy(p => p.GetType().Name).OrderBy(g => g.Key))
        {
            foreach (InfraLayer.Piece p in kind.OrderBy(_ => Rolled.Next()).Take(int.Parse(Arg("each") ?? $"{PiecesEach}")).ToList())
            {
                var clock = Stopwatch.StartNew();
                var stands = p.Stands(planet);
                double took = clock.Elapsed.TotalMilliseconds;
                var (ms, each, many) = _measured.GetValueOrDefault(kind.Key);
                _measured[kind.Key] = (ms + took, Math.Max(each, took), many + 1);
                foreach (var s in stands)
                    if (Math.Sqrt(Math.Pow(Mathx.WrapDelta(s.X - p.X, planet.Width), 2) + Math.Pow(Mathx.WrapDelta(s.Z - p.Z, planet.Height), 2)) + Math.Sqrt(s.Along * s.Along + s.Across * s.Across) is var far && far > p.Far(planet))
                        _out.Add($"{world}, a {kind.Key} at {p.X:F0}, {p.Z:F0}: {far:F0} m from its point, {p.Far(planet):F0} m the most it says");
                var b = new TileBuilder(planet, Math.Floor(p.X / InfraLayer.TileSize) * InfraLayer.TileSize, Math.Floor(p.Z / InfraLayer.TileSize) * InfraLayer.TileSize);
                p.Emit(b);
                double worst = 0;
                Vector3 at = default;
                foreach (Vector3 v in new[] { b, b.Breakables }.Where(t => t != null).SelectMany(Points))
                {
                    double x = Mathx.WrapX(b.OriginX + v.X, planet.Width), y = Mathx.Wrap(b.OriginZ + v.Z, planet.Height);
                    if (v.Y < planet.Terrain.Natural(x, y) + 0.3f) continue;
                    double off = stands.Count == 0 ? 99 : stands.Min(s => s.Gap(x, y, planet.Width, planet.Height));
                    if (kind.Key == "UnderPiece") off = planet.Undergrounds.Any(u => u.Opens(x, y, 1.5, planet.Width, planet.Height)) ? 0 : off;
                    if (kind.Key is "BridgeStretch" or "Abutment") off = Math.Min(off, OffDeck(planet, x, y, v.Y));
                    if (off <= worst) continue;
                    (worst, at) = (off, v);
                }
                var (seen, most) = _pieces.GetValueOrDefault(kind.Key);
                _pieces[kind.Key] = (seen + 1, Math.Max(most, worst));
                if (worst > 0.05) _out.Add($"{world}, a {kind.Key}{(p.GetType().GetField("Item")?.GetValue(p) is DressItem it ? $" ({it.Model} {it.Style}, {it.Site}, {it.Length:F1} m long, {it.Part.Reach:F1} m its reach)" : "")} at {p.X:F0}, {p.Z:F0}: {worst:F2} m out of its box, {at.Y - planet.Terrain.Natural(b.OriginX + at.X, b.OriginZ + at.Z):F1} m up");
                yield return 0;
            }
        }

        static IEnumerable<Vector3> Points(TileBuilder b) => b.Collision.Concat(b.PartFaces.Values.SelectMany(l => l))
            .Concat(b.Mesh.Surfaces.SelectMany(s => s.Positions).Select(v => new Vector3(v.X, v.Y, v.Z)))
            .Concat(b.BlockSolids.SelectMany(s => Enumerable.Range(0, s.Chunk.Collision.Count / 3).Select(i => s.At + new Vector3(s.Chunk.Collision[i * 3], s.Chunk.Collision[i * 3 + 1], s.Chunk.Collision[i * 3 + 2]))))
            .Concat(b.Wrecks.SelectMany(w => w.Mesh.Surfaces.SelectMany(s => s.Positions).Select(v => w.At * new Vector3(v.X, v.Y, v.Z))));
    }

    /// <summary>How far a point of a bridge is out of what a landing keeps off: under its deck or in its rails' strip none; else its height over the deck.</summary>
    static double OffDeck(PlanetWorld planet, double x, double z, float y)
    {
        double off = 99;
        foreach (InfraStructure s in planet.Infra.Structures.Where(s => s.Kind == RoadSpan.Bridge && !s.Route.Maglev))
            for (int k = s.First; k < s.Last; k++)
            {
                InfraRoute r = s.Route;
                if (Math.Abs(Mathx.WrapDelta(r.X[k] - x, planet.Width)) > 12 || Math.Abs(Mathx.WrapDelta(r.Z[k] - z, planet.Height)) > 12) continue;
                var on = InfraLayer.Stand.Between(r.X[k], r.Z[k], r.X[k + 1], r.Z[k + 1], r.HalfWidth + 0.3, 1.7);
                double gap = on.Gap(x, z, planet.Width, planet.Height), dx = Mathx.WrapDelta(x - on.X, planet.Width), dz = Mathx.WrapDelta(z - on.Z, planet.Height);
                double top = Math.Max(r.Y[k], r.Y[k + 1]) + (Math.Abs(dz * on.DirX - dx * on.DirZ) > on.Across - InfraLayer.RailIn - 0.15 ? InfraLayer.RailTop : 0);
                // (An abutment stands half a metre wider than its deck, level with it.)
                off = Math.Min(off, Math.Max(Math.Max(0, gap - 0.5), y - top - 0.15));
            }
        return off;
    }

    /// <summary>The undug ground on a road's middle against its route's height; and every bridge of the world, at how many places along its deck this world's craft can stand.</summary>
    IEnumerable<int> Roads(Game.Game game, WorldChoice world, Structure s)
    {
        SurfaceZone z = game.Zone;
        PlanetWorld planet = z.Planet;
        float worst = 0f;
        foreach (InfraRoute r in planet.Infra.Routes.Where(r => !r.Maglev))
            for (int k = 2; k + 2 < r.Count; k += 7)
            {
                if (Enumerable.Range(k - 2, 4).Any(j => r.Span[j] != RoadSpan.Ground)) continue;
                float off = MathF.Abs(planet.Terrain.Natural(r.X[k], r.Z[k]) - r.Y[k]);
                _roadPoints++;
                if (off > 0.15f)
                {
                    _roadOff++;
                    // (Where another road, a place's pad or a crater is laid over it, the ground is that one's.)
                    double x = Mathx.WrapX(r.X[k], planet.Width), y = Mathx.Wrap(r.Z[k], planet.Height);
                    if (planet.Source.StampsAt(x, y).Count(i => planet.Source.Stamps[i].Weight(x, y) > 0f) > 1) _roadCrossed++;
                }
                worst = MathF.Max(worst, off);
            }
        _roadWorst = MathF.Max(_roadWorst, worst);
        yield return 0;
        // Every place 12 m apart along its bridges: where a craft can stand, and where it could if its whole hull had to be between the rails.
        int tried = planet.Infra.Structures.Where(b => b.Kind == RoadSpan.Bridge && !b.Route.Maglev).Sum(b => (b.Last - b.First + 2) / 3);
        var fit = OnBridgeTest.DeckSpots(z, s);
        yield return 0;
        int fits = fit.Count, within = OnBridgeTest.DeckSpots(z, s, inside: true).Count;
        foreach (var k in fit.GroupBy(d => d.Kind.ToString())) _deckKinds[k.Key] = _deckKinds.GetValueOrDefault(k.Key) + k.Count();
        if (tried > 0) (_bridged, _bridgedFit, _bridgedIn) = (_bridged + 1, _bridgedFit + (fits > 0 ? 1 : 0), _bridgedIn + (within > 0 ? 1 : 0));
        (_decks, _deckFits, _deckIn) = (_decks + tried, _deckFits + fits, _deckIn + within);
        // (And the starter's own craft: the way the bridge runs, and by a quarter turn, as PLACE turns one where it can.)
        Structure skiff = game.StarterPlan;
        int along = OnBridgeTest.DeckSpots(z, skiff).Count, quarters = OnBridgeTest.DeckSpots(z, skiff, quarter: true).Count;
        yield return 0;
        (_small, _smallSquare, _smallWorlds, _squareWorlds) = (_small + along, _smallSquare + quarters, _smallWorlds + (along > 0 ? 1 : 0), _squareWorlds + (quarters > 0 ? 1 : 0));
        yield return 0;
        var (lo, hi) = s.Bounds();
        GD.Print($"sweep |   its roads' ground at most {worst:F2} m off their routes' height; on its bridges a craft {(hi.X - lo.X + 1) * s.Grid.CellSize:F1} by {(hi.Z - lo.Z + 1) * s.Grid.CellSize:F1} m stands at {fits} of about {tried} places ({within} with all of it between the rails), the {skiff.Name} at {along} turned the way they run and {quarters} by a quarter turn, {string.Join(", ", fit.GroupBy(d => d.Kind).Select(k => $"{k.Count()} {k.Key}"))}");
    }

    internal static float Reach(Structure s)
    {
        var (lo, hi) = s.Bounds();
        return 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * s.Grid.CellSize + 1.5f;
    }

    /// <summary>
    /// Some of a world's places: each spot of their ground a landing would look at that is open by the place's plan, whether it is once the place is asked as it is built
    /// (<see cref="Yard"/>), against what stands there, worked out here from its blocks and its rooms' furnishing.
    /// </summary>
    IEnumerable<int> Yards(Game.Game game, WorldChoice world, Structure s)
    {
        SurfaceZone z = game.Zone;
        PlanetWorld planet = z.Planet;
        float reach = Reach(s);
        int made = 0;
        foreach (var parts in planet.Pois.Where(p => p.Generated && p.Laid && p.Stamp != null).GroupBy(p => (object)p.Whole ?? p).OrderBy(_ => Rolled.Next()).Take(YardsLooked).ToList())
        {
            PoiSite first = parts.First();
            Yard yard = Yard.Of(planet, first, reach);
            (double X, double Z) World(N.Vector3 p) => (Mathx.WrapX(p.X, planet.Width), Mathx.Wrap(p.Z, planet.Height));
            var c = new N.Vector3((float)first.Center.X, 0f, (float)first.Center.Z);
            List<(double X, double Z)> open = yard?.Spots(c).Select(World).Where(p => yard.Open(p.X, p.Z)).ToList() ?? new();
            yield return 0;
            _yardPlaces++;
            string family = $"{first.Family.Name}{(first.Whole != null ? " (typed)" : "")}";
            var (n, some) = _yardFamilies.GetValueOrDefault(family);
            _yardFamilies[family] = (n + 1, some + (open.Count > 0 ? 1 : 0));
            if (open.Count == 0) continue; // (its plan has no room: it is never built to ask)
            _yardOpen++;
            if (made++ >= YardsEach) continue;
            _yardBuilt++;
            var solids = new List<(PoiSite Site, BlockGrid Blocks, HashSet<PInt3> Pieces)>();
            foreach (PoiSite p in parts)
            {
                var memory = new PlaceMemory(p, z.Decor);
                var rooms = z.Decor.Plan(memory);
                solids.Add((p, memory.Inst.Blocks, rooms.Values.SelectMany(r => r.Cells).ToHashSet()));
                yield return 0;
            }
            yard.AsBuilt();
            var disc = new List<(double X, double Z)>();
            for (int dx = -(int)reach; dx <= reach; dx++)
                for (int dz = -(int)reach; dz <= reach; dz++)
                    if (dx * dx + dz * dz <= reach * reach) disc.Add((dx, dz));
            int taken = 0, free = 0, trees = 0, wrong = 0, spared = 0, holed = 0;
            var what = new SortedDictionary<string, int>();
            foreach (var (x, y) in open)
            {
                var here = new HashSet<string>();
                foreach (var (site, blocks, pieces) in solids)
                    foreach (var d in disc)
                    {
                        int cx = (int)Math.Floor(Mathx.WrapDelta(x + d.X - site.Origin.X, planet.Width)), cz = (int)Math.Floor(Mathx.WrapDelta(y + d.Z - site.Origin.Z, planet.Height));
                        for (int h = Math.Max(0, blocks.Min.Y); h <= blocks.Max.Y; h++)
                            if (blocks.Get(new PInt3(cx, h, cz)) is var b && BlockInfo.Collides(b.Type)) here.Add(b.Type.ToString());
                        if (pieces.Contains(new PInt3(cx, 0, cz))) here.Add("furnishing");
                    }
                bool taking = yard.Open(x, y);
                if (disc.Any(d => planet.Terrain.Hole(x + d.X, y + d.Z))) holed++;
                if (here.Count == 0) free++;
                else taken++;
                if (here.Count > 0 && taking) wrong++;
                if (here.Count == 0 && !taking) spared++;
                if (here.Count == 0 && planet.Palette.Planted.Values.Any(t => Math.Pow(Mathx.WrapDelta(t.X - x, planet.Width), 2) + Math.Pow(Mathx.WrapDelta(t.Z - y, planet.Height), 2) < Math.Pow(reach + 1, 2))) trees++;
                foreach (string h in here) what[h] = what.GetValueOrDefault(h) + 1;
            }
            (_yardSpots, _yardClear, _yardThings, _yardTrees, _yardHoled, _yardSpared) = (_yardSpots + open.Count, _yardClear + free, _yardThings + taken, _yardTrees + trees, _yardHoled + holed, _yardSpared + spared);
            if (free > 0) _yardStillOpen++;
            string line = $"{family}, {first.State}: {open.Count} open by its plan, {holed} of them over a way down; built, {taken} with something to stand in{(what.Count > 0 ? $" ({string.Join(", ", what.Select(k => $"{k.Value} {k.Key}"))})" : "")}, {wrong} of those not seen, {spared} left for nothing, {trees} among its trees";
            GD.Print($"sweep |   yard: {line}");
            if (wrong > 0) _yards.Add($"{world}, {line}");
            yield return 0;
        }
    }

    /// <summary>
    /// What a landing's one building of a place costs with nothing else going on: the places its plan says are the most, each made on a worker as a landing has it made, and what the
    /// main thread's frames were meanwhile, beside as many frames before it. What a collection stopped them for is the runtime's own count.
    /// </summary>
    IEnumerable<int> Costs(Game.Game game, WorldChoice world)
    {
        SurfaceZone z = game.Zone;
        z.Pois.Builds.Hold = () => true; // MEASUREMENT: the far drawing's own building held off meanwhile
        for (int i = 0; i < 300; i++) yield return 0;
        // The biggest, and the first of them again last: what the first one built in a process pays for besides itself (code compiled, tables made) shows. One that has been built has its blocks
        // let go and made again: the same work, but for its plan.
        List<PoiSite> all = z.Planet.Pois.Where(p => p.Generated && p.Whole == null && p.Layout != null && !z.Places.Keeps(p)).OrderByDescending(p => p.Filled).ToList(), some = all.Take(CostsEach).ToList();
        GD.Print($"sweep | {world} | {z.Planet.Pois.Count} places, {all.Count} with a plan of their own that don't stand, {all.Count(p => p.Built != null)} of those built already");
        foreach (PoiSite p in some.Append(some.FirstOrDefault()).Where(p => p != null))
        {
            bool again = p.Built != null;
            if (again) p.DropGrid();
            for (int i = 0; i < 1800 && !z.Places.Idle; i++) yield return 0;
            long held = GC.GetTotalMemory(true);
            List<(double Clock, double Own, double Stopped)> still = new(), meanwhile = new();
            long at = Stopwatch.GetTimestamp();
            ulong cycles = FrameProbe.Cycles();
            TimeSpan stops = GC.GetTotalPauseDuration();
            // A frame from here to here: by the clock, the main thread's own work in it (the engine's too), and how long the collector had every thread stopped.
            void Frame(List<(double, double, double)> into)
            {
                (long now, ulong ran, TimeSpan all) = (Stopwatch.GetTimestamp(), FrameProbe.Cycles(), GC.GetTotalPauseDuration());
                into.Add((Stopwatch.GetElapsedTime(at, now).TotalMilliseconds, (ran - cycles) / Math.Max(1.0, FrameProbe.CyclesPerMs), (all - stops).TotalMilliseconds));
                (at, cycles, stops) = (now, ran, all);
            }
            for (int i = 0; i < 40; i++)
            {
                yield return 0;
                Frame(still);
            }
            still.RemoveAt(0); // (the first holds the collection asked for above)
            TimeSpan paused = GC.GetTotalPauseDuration();
            (int young, int old) = (GC.CollectionCount(0), GC.CollectionCount(2));
            var made = System.Threading.Tasks.Task.Run(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                var clock = Stopwatch.StartNew();
                p.Build();
                return (clock.Elapsed.TotalMilliseconds, (GC.GetAllocatedBytesForCurrentThread() - before) / 1048576.0);
            });
            while (!made.IsCompleted)
            {
                yield return 0;
                Frame(meanwhile);
            }
            for (int i = 0; i < 5; i++) // (and what it left the collector to do)
            {
                yield return 0;
                Frame(meanwhile);
            }
            var (ms, mb) = made.Result;
            string Worst(List<(double Clock, double Own, double Stopped)> frames)
            {
                var slow = frames.MaxBy(f => f.Clock);
                return $"by the clock {slow.Clock:F1} ms ({slow.Stopped:F1} of it the collector's stop), by the main thread's own work {frames.Max(f => f.Own):F1}, the longest stop in one {frames.Max(f => f.Stopped):F1}";
            }
            double stopped = (GC.GetTotalPauseDuration() - paused).TotalMilliseconds;
            (young, old) = (GC.CollectionCount(0) - young, GC.CollectionCount(2) - old);
            double grid = (GC.GetTotalMemory(true) - held) / 1048576.0;
            WeakReference blocks = Blocks(p);
            p.DropGrid();
            double left = (GC.GetTotalMemory(true) - held) / 1048576.0;
            // (Whoever else has them in hand, a worker drawing the place far off say: how long till they are really gone.)
            int kept = 0;
            for (; kept < 20 && blocks.IsAlive; kept++)
            {
                for (int i = 0; i < 60; i++) yield return 0;
                GC.Collect();
            }
            double after = (GC.GetTotalMemory(true) - held) / 1048576.0;
            string what = $"{p.Family.Name}, {p.State} ({p.Filled} cells) on {world}: {ms:F0} ms on a worker of the {PoiPlaces.LeadOf(p) * 1000 / Engine.PhysicsTicksPerSecond} ms it is given, {(again ? "made again after its blocks were let go" : "built for the first time")}, {mb:F0} MB asked for, {grid:F1} MB held, {left:F1} MB once let go, {(blocks.IsAlive ? "its blocks still held by something 20 s on" : $"its blocks gone after {kept} s")} and {after:F1} MB held then; {young} collections ({old} full) stopped every thread {stopped:F1} ms in all; the worst of {meanwhile.Count} frames meanwhile {Worst(meanwhile)}; of {still.Count} before it {Worst(still)}";
            GD.Print($"sweep |   cost: {what}");
            if (ms > _slowest.Ms) _slowest = (ms, what);
            yield return 0;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference Blocks(PoiSite p) => new(p.Built.Blocks);

    /// <summary>Places a world built for what one costs.</summary>
    const int CostsEach = 6;

    void Told()
    {
        GD.Print($"sweep | the roads' pieces, looked at and the furthest one stood out of its box: {string.Join(", ", _pieces.Select(p => $"{p.Key} {p.Value.Seen} {p.Value.Worst:F2}"))}");
        GD.Print($"sweep | measuring a piece, ms on average and at most: {string.Join(", ", _measured.Select(m => $"{m.Key} {m.Value.Ms / m.Value.Many:F2} {m.Value.Most:F1}"))}");
        GD.Print($"sweep | roads' ground at {_roadPoints} points at most {_roadWorst:F2} m off their routes' height, {_roadOff} of them over 0.15 m, {_roadCrossed} of those with something else laid over the road there");
        GD.Print($"sweep | bridges: {_deckFits} of about {_decks} places on their decks take their world's craft ({string.Join(", ", _deckKinds.Select(k => $"{k.Value} {k.Key}"))}), {_deckIn} with its whole hull between the rails; worlds with a bridge {_bridged}, with one that takes it {_bridgedFit}, by the whole hull {_bridgedIn}; the starter's craft stands at {_small} places on {_smallWorlds} worlds turned the way they run, by a quarter turn at {_smallSquare} on {_squareWorlds}");
        GD.Print($"sweep | places: {_yardPlaces} looked at, {_yardOpen} with room for a craft by their plan; {_yardBuilt} of those built, {_yardStillOpen} with some still open; of {_yardSpots} spots open by plan {_yardClear} are clear ({_yardTrees} of them among trees), {_yardThings} have something a leg or the hull would stand in, {_yardHoled} are over a way down; {_yardSpared} clear ones refused");
        GD.Print($"sweep | places with room by their plan, of those looked at: {string.Join(", ", _yardFamilies.Where(f => f.Value.Open > 0).Select(f => $"{f.Key} {f.Value.Open}/{f.Value.Seen}"))}");
        GD.Print($"sweep | the longest to build: {_slowest.What}");
        GD.Print($"sweep | places searches asked what stands in them: {_ownAsked} as their worlds loaded, {_ownBuilt} of those not built by anybody yet; {_laterAsked} after, {_laterBuilt} of those; the longest one was waited for on the worker {_builtWorst:F0} ms{All(_hadBuilt)}");
        GD.Print($"sweep | the slowest frame of a search: {_slowFrame.What}");
        GD.Print($"sweep | cells each kind of place fills: {string.Join(", ", _cells.OrderByDescending(c => c.Value.Most).Select(c => $"{c.Key} {(c.Value.Least == c.Value.Most ? "" : $"{c.Value.Least} to ")}{c.Value.Most} ({c.Value.Seen})"))}");
    }
}
