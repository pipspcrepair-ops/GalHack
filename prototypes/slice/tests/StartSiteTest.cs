using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every world has a start site (T1.13, T2.6): on the run's world and more of every kind rolled from it, the start's want (the
/// sleeper_bunker family, siting buried) is sited by its rule, last, within a second: its way out on dry land off the caps, nothing laid
/// on the world meeting its block (<see cref="Meeting"/>), and its floor above all water its block meets (<see cref="Water"/>); its block
/// stands in the built ground: the ground level with the top tread at the way out, and the cover over its rooms' roofs. The first
/// worlds (--compare=N) are built again without it, and are the same everywhere off its block (<see cref="Off"/>). The game sets the
/// bunker down there, the Sleepers' base with its core live and its life support on, by the landing site, its search gone out from there
/// (F66). Each world is built at a size of its own, the sizes in turn from the largest (64 x 32 km). The slowest siting is printed. Each sized world is
/// made as a new game makes it, timed by phase and part from the new game to its sleeper able to move, the worst of each printed; on
/// the 4-core stand-in (--minspec=1) the whole of it is done within 60 s. No walk: each game is freed once its sleeper wakes.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartSiteTest.tscn
/// (-- --seeds=N: that many worlds, the sweep; --siting: the sized builds alone; --compare=N: the first N also built without their bunker; --digest: the sized builds' digests alone; --minspec=1: on the 4-core stand-in; --km=N: every world that wide, 0 as its start has it; --seed=N --type=K: replay a run)
/// </summary>
public partial class StartSiteTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How far a bunker may stand from the spot its search took, m: its rooms and stairwell.</summary>
    const double NearLanding = 40;

    /// <summary>Worlds in a plain run: the run's own, then one each of the next kinds.</summary>
    const int WorldsPerRun = 5;

    int _count = WorldsPerRun, _compare = 1;
    bool _sitingOnly, _digest;

    /// <summary>Every world at this width, km (--km=N: a size's replay), 0: as its start has it; -1: the sizes in turn.</summary>
    int _km = -1;

    /// <summary>
    /// A built world's digest (--digest: the same seed's world compared across a change): its heights at sampled points, its places
    /// (where, how big, how turned, in what state, laid out how, the ground each opens and holds back), its roads' courses, its roadside
    /// ruins and what runs under its towns, its dressing, and its bunker's site, each hashed.
    /// </summary>
    static string Digest(PlanetSurface.World.PlanetWorld w)
    {
        static ulong H(ulong h, double v) => (h ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211UL;
        static ulong F(ulong h, float v) => (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
        static ulong S(ulong h, string v) { foreach (char c in v ?? "") h = (h ^ c) * 1099511628211UL; return h; }
        const ulong O = 14695981039346656037UL;
        ulong heights = O, places = O, layouts = O, roads = O, ruins = O, carves = O, dress = O;
        for (int j = 0; j < 64; j++)
        for (int i = 0; i < 128; i++)
            heights = F(heights, w.Source.SurfaceHeight((i + 0.37) / 128 * w.Width, (j + 0.61) / 64 * w.Height));
        foreach (PoiSite p in w.Pois)
        {
            places = S(places, $"{p.Name}|{p.Origin}|{p.Footprint}|{p.Rotation}|{p.State}|{p.Siting}|{p.CutFill}");
            if (p.Stamp is { } st)
            {
                foreach (bool b in st.Walls ?? Array.Empty<bool>()) carves = H(carves, b ? 1 : 0);
                for (int y = p.Footprint.Min.Y; y <= p.Origin.Y + 4; y++)
                for (int z = p.Footprint.Min.Z; z < p.Footprint.Max.Z; z++)
                for (int x = p.Footprint.Min.X; x < p.Footprint.Max.X; x++)
                    if (st.IsCarved(x, y, z)) carves = H(H(H(carves, x), y), z);
            }
            if (p.Layout is { } l)
            {
                layouts = S(layouts, $"{l.Name}|{l.Seed}|{l.Slots.Count}|{l.Doorways.Count}");
                foreach (var m in l.Modules) layouts = S(layouts, $"{m.Template.Id}|{m.Offset}|{m.Rotation}");
            }
        }
        foreach (var r in w.Infra.Routes)
        {
            roads = S(roads, $"{r.Kind}|{r.X.Length}");
            for (int k = 0; k < r.X.Length; k++) roads = F(H(H(roads, r.X[k]), r.Z[k]), r.Y[k]);
        }
        foreach (var r in w.Infra.Ruins) ruins = S(ruins, $"{r.Family.Id}|{r.OriginX},{r.OriginY},{r.OriginZ}|{r.SpawnSeed}|{r.Layout?.Seed}");
        ruins = S(ruins, $"under {w.Undergrounds.Count}");
        var dressed = PlanetSurface.Infra.WorldDress.Plan(w);
        foreach (var d in dressed.Items) dress = H(H(F(F(S(dress, $"{d.Model}|{d.Style}|{d.Site}|{d.Era}|{d.Lit}|{d.Seed}"), d.Yaw), d.Wear), d.X), d.Z);
        // Its bunker: its structure as it loads (its canonical text, however its blueprint was written), every cell it opens, and the ground it lays round it.
        string bunker = "none";
        if (w.Pois.FirstOrDefault(p => p.Buried != null) is { } b0)
        {
            var built = GalHack.Structures.Blueprint.Load(b0.Buried.Blueprint, GameData.Shared.Catalogue, out var errors);
            ulong structure = S(O, built == null ? string.Join(";", errors) : GalHack.Structures.Blueprint.Save(built)), opens = O, mound = O;
            var (lo, hi) = (b0.Footprint.Min, b0.Footprint.Max);
            for (int y = lo.Y; y < hi.Y; y++)
            for (int z = lo.Z; z < hi.Z; z++)
            for (int x = lo.X; x < hi.X; x++)
                if (b0.Stamp.IsCarved(x, y, z)) opens = H(H(H(opens, x), y), z);
            foreach (var r in PoiSiting.RisesOf(b0.Buried)) mound = S(mound, r.ToString());
            bunker = $"{b0.Buried.Origin} turned {b0.Buried.Heading}, structure {structure:x16}, opens {opens:x16}, mound {mound:x16}, {b0.Stamp.Clear:F0} m clear";
        }
        return $"heights {heights:x16}, places {w.Pois.Count} {places:x16}, layouts {layouts:x16}, roads {w.Infra.Routes.Count} {roads:x16}, ruins {w.Infra.Ruins.Count} {ruins:x16}, carves {carves:x16}, dress {dressed.Items.Count} {dress:x16}, bunker {bunker}";
    }

    /// <summary>The longest a whole start build may take on the 4-core stand-in, s (owner, 13 Dec: "Yes, 60 s", at every size), and the longest it is waited for.</summary>
    const double WholeBuild = 60, MostWhole = 300;

    /// <summary>The slowest whole build so far, s, and its world; and each phase's and part's worst, ms, and its world.</summary>
    double _slowestWhole;
    string _slowestWholeWorld = "";
    readonly Dictionary<string, (double Ms, string World)> _worst = new();

    /// <summary>A build's times summed by phase (the part's name before its colon), in order, s.</summary>
    static string Phases(Planets.Gen.BuildTimes times) =>
        string.Join(", ", times.Parts.GroupBy(p => p.Part.Split(':')[0]).Select(g => $"{g.Key} {g.Sum(p => p.Ms) / 1000:F1}"));

    /// <summary>A whole build's times printed and kept for the worsts.</summary>
    void Whole(string world, double whole, Planets.Gen.BuildTimes times)
    {
        GD.Print($"  whole build {whole:F1} s, {world}: {times}");
        if (whole > _slowestWhole) (_slowestWhole, _slowestWholeWorld) = (whole, world);
        if (times == null) return;
        var parts = times.Parts.Concat(times.Parts.GroupBy(p => p.Part.Split(':')[0]).Select(g => (Part: g.Key, Ms: g.Sum(p => p.Ms))));
        foreach (var (part, ms) in parts)
            if (!_worst.TryGetValue(part, out var w) || ms > w.Ms) _worst[part] = (ms, world);
    }

    /// <summary>The slowest siting so far, ms, and its world.</summary>
    double _slowest;
    string _slowestWorld = "";

    public override void _Ready()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seeds=")) int.TryParse(a["--seeds=".Length..], out _count);
            if (a.StartsWith("--compare=")) int.TryParse(a["--compare=".Length..], out _compare);
            if (a == "--siting") _sitingOnly = true;
            if (a == "--digest") _sitingOnly = _digest = true;
            if (a.StartsWith("--km=")) int.TryParse(a["--km=".Length..], out _km);
        }
        Backstop.Limit(Math.Max(25, _count * (_sitingOnly ? 3 : 8)));
        MinSpec.Apply(new Dictionary<string, string> { ["screen"] = "0" }); // its cores only: nothing is drawn, so no screen is asked
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (MinSpec.On) MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// How a bunker's block stands in a built world's ground (its heights, stamps and all): the most the ground over its way out's
    /// levelled ground (the stairwell's width, 4 m on from the top step) lies off the way out's level, and the least ground over the
    /// roofs of its rooms, m.
    /// </summary>
    static (float Off, float Over) Block(PlanetSurface.World.PlanetWorld world, BuriedPlan plan)
    {
        float H(float x, float z)
        {
            System.Numerics.Vector3 p = plan.At(new System.Numerics.Vector3(x, 0f, z));
            return world.Source.SurfaceHeight(Planets.Gen.Mathx.WrapX(p.X, world.Width), Planets.Gen.Mathx.Wrap(p.Z, world.Height));
        }
        float off = 0f, over = float.MaxValue, front = BuriedPlan.StepZ(plan.Steps) - BuriedPlan.Floor;
        for (float x = BuriedPlan.WellMid - BuriedPlan.WellOuter; x <= BuriedPlan.WellMid + BuriedPlan.WellOuter + 0.01f; x += 0.5f)
        for (float z = front - 0.25f; z >= front - 4f; z -= 0.5f)
            off = MathF.Max(off, MathF.Abs(H(x, z) - plan.Level));
        float roof = plan.Origin.Y + BuriedPlan.RoomTop * BuriedPlan.Cell + BuriedPlan.Floor;
        foreach (BuriedPlan.Box room in BuriedPlan.Rooms.Select(r => r.Walls))
        for (float x = room.X0; x <= room.X1 + 0.01f; x += 0.5f)
        for (float z = room.Z0; z <= room.Z1 + 0.01f; z += 0.5f)
            over = MathF.Min(over, H(x, z) - roof);
        return (off, over);
    }

    /// <summary>A world's ground with a bunker's own stamp left out of it: what its block was laid on.</summary>
    static GalHack.Terrain.PlanetTerrainSource Without(PlanetSurface.World.PlanetWorld w, PoiSite site) => new(w.Map, w.Source.Stamps.Where(s => s != site.Stamp).ToList());

    /// <summary>
    /// Where a bunker's block is, every 2 m: the ground it changes (the built ground against the ground without it), and all within a
    /// river's drawn reach of its floors (<see cref="GalHack.Terrain.PlanetTerrainSource.FloodReach"/>), its way out's ground among it.
    /// </summary>
    static List<(double X, double Z)> BlockOf(PlanetSurface.World.PlanetWorld w, PoiSite site, GalHack.Terrain.PlanetTerrainSource without)
    {
        System.Numerics.Vector3 c = site.Buried.At(System.Numerics.Vector3.Zero);
        var found = new List<(double, double)>();
        for (float dz = -70f; dz <= 70f; dz += 2f)
        for (float dx = -70f; dx <= 70f; dx += 2f)
        {
            double x = Planets.Gen.Mathx.WrapX(c.X + dx, w.Width), z = Planets.Gen.Mathx.Wrap(c.Z + dz, w.Height);
            if (site.Buried.Over(new System.Numerics.Vector3(c.X + dx, 0f, c.Z + dz), GalHack.Terrain.PlanetTerrainSource.FloodReach)
                || Math.Abs(w.Source.SurfaceHeight(x, z) - without.SurfaceHeight(x, z)) > 0.01f) found.Add((x, z));
        }
        return found;
    }

    /// <summary>
    /// What laid on a world meets a bunker's block (<see cref="BlockOf"/>), each thing's own body read from the world's lists: a pad with its
    /// apron, a road's, street's or railway's deck (a bridge's too), a crater, what runs under a town, a pole, a wire over it, a wreck, a landing spot.
    /// </summary>
    static IEnumerable<string> Meeting(PlanetSurface.World.PlanetWorld w, PoiSite site, List<(double X, double Z)> block)
    {
        double Off(double ax, double az, double bx, double bz) => Math.Sqrt(Math.Pow(Planets.Gen.Mathx.WrapDelta(ax - bx, w.Width), 2) + Math.Pow(Planets.Gen.Mathx.WrapDelta(az - bz, w.Height), 2));
        System.Numerics.Vector3 c = site.Buried.At(System.Numerics.Vector3.Zero);
        bool On(double x, double z, double within) => Off(x, z, c.X, c.Z) < 110 + within && block.Any(p => Off(x, z, p.X, p.Z) < within);
        foreach (var (x, z) in block)
            foreach (int i in w.Source.StampsAt(x, z))
            {
                GalHack.Terrain.TerrainStamp s = w.Source.Stamps[i];
                if (s != site.Stamp && s.Shape switch
                    {
                        GalHack.Terrain.StampShape.Road => s.NearestOnPath(x, z, out float d, out _, out _) && d <= s.HalfWidth,
                        GalHack.Terrain.StampShape.Pad => s.Weight(x, z) >= 1f,
                        GalHack.Terrain.StampShape.Bowl => Off(x, z, s.CenterX, s.CenterZ) < s.Radius * 1.5,
                        GalHack.Terrain.StampShape.Buried => s.Weight(x, z) > 0f,
                        _ => s.OnFootprint(x, z),
                    }) yield return s.Name;
            }
        var net = w.Infra;
        foreach (var r in net.Routes)
            for (int k = 0; k < r.Count; k++)
                if (On(r.X[k], r.Z[k], r.HalfWidth + 1)) { yield return $"{r.Kind} {r.Id}"; break; }
        foreach (var p in net.Power.Poles)
            if (On(p.X, p.Z, p.Role == PlanetSurface.Infra.PowerRole.Substation ? 12 : p.Pylon ? 8 : 1.5)) yield return $"{p.Role}";
        foreach (var l in net.Power.Wires.Where(l => l.Spanned))
        {
            var (a, b) = (net.Power.Poles[l.A], net.Power.Poles[l.B]);
            double dx = Planets.Gen.Mathx.WrapDelta(b.X - a.X, w.Width), dz = Planets.Gen.Mathx.WrapDelta(b.Z - a.Z, w.Height), len = Math.Sqrt(dx * dx + dz * dz);
            for (double t = 0; t <= len; t += 2)
                if (On(a.X + dx * t / len, a.Z + dz * t / len, 1.5)) { yield return "wire"; break; }
        }
        foreach (var k in net.Wrecks)
            for (float u = 0f; u <= 1f; u += 0.25f)
            for (float v = 0f; v <= 1f; v += 0.1f)
                if (k.World(u * k.Width, v * k.Length) is var (x, z) && On(x, z, 1.5)) yield return k.Site;
        foreach (var l in net.LandingSpots)
            if (On(l.X, l.Z, l.Radius)) yield return "landing spot";
    }

    /// <summary>
    /// The highest water a bunker's block meets (<see cref="BlockOf"/>), m, as it is drawn: the sea where its sheet lies, under the shore too
    /// (<see cref="Planets.Gen.WorldMap.IsSea"/>), and a river's in its channel; minus infinity where it meets none.
    /// </summary>
    static float Water(PlanetSurface.World.PlanetWorld w, List<(double X, double Z)> block) => block.Select(p =>
    {
        Planets.Gen.GroundSample g = w.Source.Sampler.Sample(p.X, p.Z, 1);
        return MathF.Max(w.Map.IsSea(p.X, p.Z) ? w.Source.WaterLevel : float.NegativeInfinity, g.InWater ? g.Level - Planets.Gen.SurfaceSampler.RiverDrop : float.NegativeInfinity);
    }).Max();

    /// <summary>The checks on a built world's bunker: sited within a second, on dry land with nothing laid meeting its block, its floor above the water, and its block standing in the built ground.</summary>
    void Sited(string world, PlanetSurface.World.PlanetWorld built, PoiSite site)
    {
        double ms = site?.Buried.SitingMs ?? double.NaN;
        Check(site != null && ms < 1000, $"{world}: the start's want is sited by its rule, within a second ({ms:F0} ms)");
        if (site == null) return;
        BuriedPlan plan = site.Buried;
        var without = Without(built, site);
        var block = BlockOf(built, site, without);
        double ex = Planets.Gen.Mathx.WrapX(plan.Exit.X, built.Width), ez = Planets.Gen.Mathx.Wrap(plan.Exit.Z, built.Height);
        bool dry = !without.Wet(without.Ground(ex, ez, 1), 0f), cap = built.Map.Spec.Polar(Planets.Gen.Mathx.Wrap(plan.Origin.Z, built.Height));
        var met = Meeting(built, site, block).Distinct().ToList();
        Check(dry && !cap && met.Count == 0, $"{world}: its bunker's way out is on dry land off the caps ({(dry ? "dry" : "WET")}{(cap ? ", IN A CAP" : "")}), and nothing laid on the world meets its block ({(met.Count == 0 ? "none" : string.Join(", ", met))})");
        float water = Water(built, block), floor = plan.At(new System.Numerics.Vector3(0f, BuriedPlan.Floor, 0f)).Y;
        Check(floor > water, $"{world}: its bunker's floor, {floor:F2} m, stands above all water its block meets ({(float.IsNegativeInfinity(water) ? "none" : $"{water:F2} m")})");
        var (off, over) = Block(built, plan);
        Check(off <= 0.05f && over >= PoiSiting.Cover - 0.01f,
            $"{world}: its bunker's block stands in the built ground: level with the top tread over its way out ({off:F2} m off at most), {over:F2} m of ground over its rooms' roofs at the least ({PoiSiting.Cover} m its cover)");
        // (A blueprint line's across is a cell, or a run of them: "a..b".)
        static int Cells(string across) => across.Split("..") is { Length: 2 } run ? int.Parse(run[1]) - int.Parse(run[0]) + 1 : 1;
        var lit = (site?.Buried.Blueprint ?? "").Split('\n').Where(l => l.Contains(" light="))
            .SelectMany(l => Enumerable.Repeat(l.Split(" light=")[1].Split(':')[0], Cells(l.Split(' ')[1]))).OrderBy(c => c).ToList();
        Check(lit.SequenceEqual(new[] { "ffb066", "ffb066", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0" }), $"{world}: its bunker has its eight lights, a pair orange on the stairs and a pair warm in each room ({string.Join(", ", lit)})");
        var land = block.Select(p => without.SurfaceHeight(p.X, p.Z) - plan.Level).ToList();
        GD.Print($"  planet {built.Spec.Seed}, {built.Spec.Archetype}, {built.Spec.WidthKm} km; the land under its block {land.Min():F1} to {land.Max():F1} m off its way out; {plan.FromLanding:F0} m from the landing site, {plan.Ways.Count} ways to walk out; {(built.Infra.City != null ? $"a city of {built.Infra.City.Sites.Count} buildings, " : "")}{built.Map.SeaDepth.Count(d => d > Planets.Gen.WorldMap.SeaFrom) * 100 / built.Map.Count}% sea; {string.Join(", ", built.Context.Times.Parts.Where(t => t.Part.Contains("siting") || t.Part.StartsWith("finishing")).Select(t => $"{t.Part} {t.Ms:F0} ms"))}");
        if (ms > _slowest) (_slowest, _slowestWorld) = (ms, world);
    }

    /// <summary>
    /// All that is made on a world off a bunker's block (its own ground, where <paramref name="with"/>, the build that has it, lays it), each
    /// with its kind, in the world's own order: the ground's heights over the whole world and every 5 m round the block, the places, every
    /// stamp, the ways' courses, the ruins, what runs under the towns, the poles and wires, the wrecks, the blasts and the dressing.
    /// </summary>
    static List<(string Kind, string What)> Off(PlanetSurface.World.PlanetWorld w, PlanetSurface.World.PlanetWorld with, PoiSite site)
    {
        System.Numerics.Vector3 c = site.Buried.At(System.Numerics.Vector3.Zero);
        double cx = c.X, cz = c.Z;
        bool On(double x, double z, float reach) => site.Buried.OnMound(new System.Numerics.Vector3((float)(cx + Planets.Gen.Mathx.WrapDelta(x - cx, w.Width)), 0f, (float)(cz + Planets.Gen.Mathx.WrapDelta(z - cz, w.Height))), reach);
        var all = new List<(string, string)>();
        void Height(double x, double z)
        {
            (x, z) = (Planets.Gen.Mathx.WrapX(x, w.Width), Planets.Gen.Mathx.Wrap(z, w.Height));
            if (!On(x, z, 0f)) all.Add(("ground", $"{x:F1}, {z:F1}: {w.Source.SurfaceHeight(x, z):R}"));
        }
        for (int j = 0; j < 128; j++)
        for (int i = 0; i < 256; i++)
            Height((i + 0.37) / 256 * w.Width, (j + 0.61) / 128 * w.Height);
        for (int dz = -200; dz <= 200; dz += 5)
        for (int dx = -200; dx <= 200; dx += 5)
            Height(cx + dx, cz + dz);
        foreach (PoiSite p in w.Pois.Where(p => p.Buried == null)) all.Add(("place", $"{p.Name}|{p.Origin}|{p.Footprint}|{p.Rotation}|{p.State}|{p.Layout?.Seed}"));
        var own = w.Pois.FirstOrDefault(p => p.Buried != null)?.Stamp;
        foreach (var s in w.Source.Stamps.Where(s => s != own)) all.Add(("stamp", $"{s.Name}|{s.Shape}|{s.MinX},{s.MinZ},{s.MaxX},{s.MaxZ}|{s.PadY}"));
        foreach (var r in w.Infra.Routes) all.Add(("way", $"{r.Kind} {r.Id}|{string.Join(";", Enumerable.Range(0, r.Count).Select(k => $"{r.X[k]:F2},{r.Y[k]:F2},{r.Z[k]:F2},{(k < r.Span.Length ? r.Span[k] : null)}"))}"));
        foreach (var r in w.Infra.Ruins) all.Add(("ruin", $"{r.Family.Id}|{r.OriginX},{r.OriginY},{r.OriginZ}|{r.SpawnSeed}"));
        foreach (var p in w.Infra.Power.Poles) all.Add(("pole", $"{p.Role}|{p.X:F2},{p.Ground:F2},{p.Z:F2}|{p.Fallen}"));
        foreach (var l in w.Infra.Power.Wires) all.Add(("wire", $"{l.A}-{l.B} {l.K} {l.Spanned}"));
        foreach (var k in w.Infra.Wrecks) all.Add(("wreck", $"{k.Site}|{k.X:F2},{k.Y:F2},{k.Z:F2}|{k.Seed}"));
        foreach (var b in w.Blasts) all.Add(("blast", $"{b.X:F1},{b.Z:F1}|{b.Crater:F1}|{b.Dead:F1}"));
        foreach (var d in w.Dress.Items)
            if (!On(d.X, d.Z, d.Part.Reach + 5f) && !with.Source.Reserved(d.X, d.Z, d.Part.Reach)) all.Add(("dressing", $"{d.Model}|{d.Style}|{d.X:F2},{d.Z:F2}|{d.Yaw:F3}|{d.Seed}"));
        return all;
    }

    /// <summary>The world built again as the same start whose set wants no bunker: everywhere off its block, what both make is the same.</summary>
    void Compared(string world, PlanetSurface.World.PlanetWorld with, PoiSite site)
    {
        if (with == null || site == null) { Fail($"set-up: {world}: no bunker to build the world without"); return; }
        var share = with.Context.Share;
        var plain = PlanetSurface.World.PlanetWorld.Build(with.Spec, Surface.SurfaceZone.PoiCatalog,
            new PlanetSurface.World.BuildContext { Share = share with { Set = share.Set with { Places = share.Set.Places.Where(p => p != site.Want).ToArray() } }, Force = with.Context.Force });
        var (a, b) = (Off(with, with, site), Off(plain, with, site));
        var differ = new List<string>();
        foreach (string kind in a.Concat(b).Select(t => t.Kind).Distinct())
        {
            var (ka, kb) = (a.Where(t => t.Kind == kind).Select(t => t.What).ToList(), b.Where(t => t.Kind == kind).Select(t => t.What).ToList());
            if (ka.SequenceEqual(kb)) continue;
            int at = Enumerable.Range(0, Math.Max(ka.Count, kb.Count)).First(k => k >= ka.Count || k >= kb.Count || ka[k] != kb[k]);
            static string Short(List<string> l, int at) => at < l.Count ? l[at][..Math.Min(90, l[at].Length)] : "none";
            differ.Add($"{kind} ({ka.Count} with, {kb.Count} without; the first {Short(ka, at)} against {Short(kb, at)})");
        }
        Check(differ.Count == 0 && plain.Pois.All(p => p.Buried == null), $"{world}: built with and without its bunker it is the same everywhere off its block ({a.Count} things made, {string.Join(", ", a.GroupBy(t => t.Kind).Select(g => $"{g.Count()} {g.Key}"))}){(differ.Count == 0 ? "" : ": differs in " + string.Join("; ", differ))}");
    }

    IEnumerable<int> Scenario()
    {
        var worlds = WorldChoice.Tested.EveryKind().Where(w => w.Kind != WorldChoice.Tested.Kind).Take(_count - 1).Prepend(WorldChoice.Tested);
        int[] widths = Planets.Gen.PlanetSpec.Widths;
        int n = 0;
        foreach (WorldChoice rolled in worlds)
        {
            // The world built again at a size of its own, the sizes in turn from the largest: its bunker sited, by lookups, within a second.
            // (A galaxy with no start of that size takes the next size: the start search's, not the siting's.)
            WorldChoice sized = null;
            PlanetSurface.World.StartPlace sizedPlace = null;
            for (int k = 0; k < widths.Length && sizedPlace == null; k++)
            {
                sized = rolled with { WidthKm = _km == 0 ? null : _km > 0 ? _km : widths[(n + k + widths.Length - 1) % widths.Length] };
                try { sizedPlace = sized.Place(); }
                catch (InvalidOperationException e) { GD.PrintErr($"  {sized}: {e.Message}"); }
            }
            n++;
            if (sizedPlace == null) { Fail($"{rolled}: no start at any size"); continue; }
            if (_sitingOnly)
            {
                PlanetSurface.World.PlanetWorld sizedWorld = null;
                try { sizedWorld = PlanetSurface.World.PlanetWorld.Build(sizedPlace.Body.Spec, Surface.SurfaceZone.PoiCatalog, sizedPlace.Context(sized.Force)); }
                catch (PoiSiting.PlaceWantUnmet e) { GD.PrintErr($"  {sized}: {e.Message}"); }
                if (_digest && sizedWorld != null) GD.Print($"DIGEST {sized}: {Digest(sizedWorld)}");
                else
                {
                    PoiSite at = sizedWorld?.Pois.FirstOrDefault(p => p.Buried != null);
                    Sited(sized.ToString(), sizedWorld, at);
                    if (n <= _compare) Compared(sized.ToString(), sizedWorld, at);
                }
                yield return 0;
                continue;
            }

            // The world at that size made as a new game makes it, timed from the new game to its sleeper able to move; its bunker set down at its site.
            WorldChoice world = sized;
            var game = new Game.Game { Interactive = false, World = world };
            AddChild(game);
            var watch = Stopwatch.StartNew();
            while (game.Phase != Phase.Playing && game.Fault == null && watch.Elapsed.TotalSeconds < MostWhole) yield return 0;
            double whole = watch.Elapsed.TotalSeconds;
            for (int k = 0; k < 10 && game.Fault == null; k++) yield return 0; // (its power read)
            if (game.Fault is { } f) GD.PrintErr($"  {world}: {f.Message}");
            Planets.Gen.BuildTimes times = game.Zone?.Context.Times;
            Whole(world.ToString(), whole, times);
            // The 60 s is judged on the 4-core stand-in alone (--minspec=1, a run of its own); anywhere else (the gate's runs, four at once)
            // the times are only printed (Whole, above) and the build is held to the longest it is waited for.
            double most = MinSpec.On ? WholeBuild : MostWhole;
            Check(game.Phase == Phase.Playing && whole < most,
                $"{world}: a whole start build, from the new game to its sleeper able to move, is done within {most:F0} s on {(MinSpec.On ? "the 4-core stand-in" : "this machine, its times printed")} ({whole:F1} s; {(times == null ? game.Making : Phases(times))})");
            PoiSite site = game.Zone?.Planet?.Pois.FirstOrDefault(p => p.Buried != null);
            Sited(world.ToString(), game.Zone?.Planet, site);
            if (n <= _compare) Compared(world.ToString(), game.Zone?.Planet, site);
            Check(site != null && game.Bunker?.Site == site, $"{world}: the game sets its bunker down at that site");
            // F66: the bunker's search goes out from the landing site, so it stands by it: as far from it as the search went, a room's length aside.
            double off = -1;
            if (site != null)
            {
                var planet = game.Zone.Planet;
                double dx = Planets.Gen.Mathx.WrapDelta(site.Buried.Origin.X - planet.Landing.X, planet.Map.WidthMeters), dz = Planets.Gen.Mathx.WrapDelta(site.Buried.Origin.Z - planet.Landing.Y, planet.Map.HeightMeters);
                off = Math.Sqrt(dx * dx + dz * dz);
            }
            Check(site != null && off <= site.Buried.FromLanding + NearLanding,
                $"{world}: the bunker stands by the landing site, {off:F0} m off, its search {site?.Buried.FromLanding ?? -1:F0} m out from it");
            Vessels.Vessel ruin = game.Bunker?.Ruin;
            Check(ruin != null && ruin.IsPlayers && ruin.IsBase && ruin.LifeSupport,
                $"{world}: the bunker is the Sleepers' base, its core live and its life support on (ours {ruin?.IsPlayers}, base {ruin?.IsBase}, powered {ruin?.Powered}, life support {ruin?.LifeSupport})");
            // T2.13: the world builds the same whoever builds it. Built as a tool builds one (the start's place, its context, no zone: the body of
            // planet-surface's Main.StartOf, which this project doesn't compile), it sets the bunker where the game's build does, and the breathing
            // ceiling the build reads (from the vitals rules, no zone's) is where the game's own air stops being free.
            PlanetSurface.World.StartPlace place = world.Place();
            PlanetSurface.World.PlanetWorld tool = PlanetSurface.World.PlanetWorld.Build(place.Body.Spec, Surface.SurfaceZone.PoiCatalog, place.Context(world.Force));
            PoiSite toolSite = tool.Pois.FirstOrDefault(p => p.Buried != null);
            Check(tool.Spec == game.Zone?.Spec && toolSite != null && toolSite.Buried.Origin == site?.Buried.Origin,
                $"{world}: a tool's build of its start sets the bunker where the game's build does (game {site?.Buried.Origin}, tool {toolSite?.Buried.Origin})");
            // Thick air, as a world of the biggest size class has it, is made as any world is (parked, its air read at once): the fade under the ceiling reaches where its air stops being free.
            var thickSpec = place.Body.Spec with { Air = new Planets.Gen.Air(Planets.Gen.AirKind.Breathable, 1.2f + 1.2f * Rolls.Of(nameof(Scenario)).NextSingle()) };
            var thick = new Surface.SurfaceZone { Name = "Thick", Settings = game.Settings, Game = game, Data = game.Zone.Data, Spec = thickSpec, MakeLater = true, Visible = false };
            AddChild(thick);
            foreach (Surface.SurfaceZone zone in new[] { game.Zone, thick })
            {
                float free = PlanetSurface.World.BreathingRule.Shared.FreeAir(zone.Spec), sea = zone.Spec.Sea.Level, play = float.NegativeInfinity;
                bool Free(float y) => zone.AirAt(new Godot.Vector3(0f, y, 0f)) is var (oxygen, toxic) && zone.Data.Breathing.Oxygen.FreelyBreathable(oxygen, toxic, hardAir: 0);
                float lo = sea + PoiSiting.LowestEye, hi = zone.Physics.Zone.Ceiling;
                if (Free(lo)) for (play = lo; ;) { float mid = play + (hi - play) * 0.5f; if (mid <= play || mid >= hi) break; if (Free(mid)) play = mid; else hi = mid; }
                Check(play == free && zone.Physics.Zone.Ceiling == PlanetSurface.World.BreathingRule.Shared.Climate.AirCeiling,
                    $"{world}: the breathing ceiling a build reads is where the zone's own air stops being free, under its own crossing ({zone.Name}, {zone.Spec.Air.Thickness:F2} thick: build {free:F2} m, play {play:F2} m, crossing {zone.Physics.Zone.Ceiling:F0} m)");
            }
            thick.QueueFree();
            game.QueueFree();
            for (int k = 0; k < 5; k++) yield return 0;
        }
        GD.Print($"slowest siting: {_slowest:F0} ms ({_slowestWorld}){(MinSpec.On ? $"; {MinSpec.Report}" : "")}");
        if (_slowestWhole > 0) GD.Print($"slowest whole build: {_slowestWhole:F1} s ({_slowestWholeWorld}); each phase's and part's worst: {string.Join("; ", _worst.Select(w => $"{w.Key} {w.Value.Ms / 1000:F2} s ({w.Value.World})"))}");
    }
}
