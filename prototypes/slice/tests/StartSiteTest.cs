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
/// sleeper_bunker family, siting buried) is sited by its rule as the world is built, within a second; the site, read from the build,
/// keeps every site rule; and the game sets the bunker down there, the Sleepers' base with its core live and its life support on; the
/// bunker stands by the landing site, its search gone out from there (F66). Each world is built again at a size of its own, the sizes in
/// turn from the largest (64 x 32 km), its bunker sited within a second, and its block standing in the built ground: the ground level
/// with the top tread at the way out, and the cover over its rooms' roofs. The slowest siting is printed. Each sized world is then
/// made as a new game makes it, timed by phase and part from the new game to its sleeper able to move, the worst of each printed; on
/// the 4-core stand-in (--minspec=1) the whole of it is done within 60 s. No walk: each game is freed once its sleeper wakes.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartSiteTest.tscn
/// (-- --seeds=N: that many worlds, the sweep; --siting: the sized builds alone; --digest: the sized builds' digests alone; --minspec=1: on the 4-core stand-in; --km=N: every world that wide; --seed=N --type=K: replay a run)
/// </summary>
public partial class StartSiteTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How far a bunker may stand from the spot its search took, m: its rooms and stairwell.</summary>
    const double NearLanding = 40;

    /// <summary>Worlds in a plain run: the run's own, then one each of the next kinds.</summary>
    const int WorldsPerRun = 5;

    int _count = WorldsPerRun;
    bool _sitingOnly, _digest;

    /// <summary>Every world at this width, km (--km=N: a size's replay), or 0: the sizes in turn.</summary>
    int _km;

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

    /// <summary>The checks on a built world's bunker: sited within a second, keeping every site rule, and its block standing in the built ground.</summary>
    void Sited(string world, PlanetSurface.World.PlanetWorld built, PoiSite site)
    {
        var rules = site != null ? PoiSiting.BuriedRules(built, site).ToList() : new();
        foreach (var (rule, kept) in rules) GD.Print($"  {(kept ? "kept" : "BROKEN")}  {rule}");
        double ms = site?.Buried.SitingMs ?? double.NaN;
        Check(site != null && ms < 1000 && rules.All(r => r.Kept),
            $"{world}: the start's want is sited by its rule within a second ({ms:F0} ms), keeping every site rule ({rules.Count(r => r.Kept)} of {rules.Count})");
        var (off, over) = site != null ? Block(built, site.Buried) : (float.NaN, float.NaN);
        Check(off <= 0.05f && over >= PoiSiting.Cover - 0.01f,
            $"{world}: its bunker's block stands in the built ground: level with the top tread over its way out ({off:F2} m off at most), {over:F2} m of ground over its rooms' roofs at the least ({PoiSiting.Cover} m its cover)");
        var lit = (site?.Buried.Blueprint ?? "").Split('\n').Where(l => l.Contains(" light=")).Select(l => l.Split(" light=")[1].Split(':')[0]).OrderBy(c => c).ToList();
        Check(lit.SequenceEqual(new[] { "ffb066", "ffb066", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0", "ffe3b0" }), $"{world}: its bunker has its eight lights, a pair orange on the stairs and a pair warm in each room ({string.Join(", ", lit)})");
        if (ms > _slowest) (_slowest, _slowestWorld) = (ms, world);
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
                sized = rolled with { WidthKm = _km > 0 ? _km : widths[(n + k + widths.Length - 1) % widths.Length] };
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
                else Sited(sized.ToString(), sizedWorld, sizedWorld?.Pois.FirstOrDefault(p => p.Buried != null));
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
            var thickSpec = place.Body.Spec with { Air = new Planets.Gen.Air(Planets.Gen.AirKind.Breathable, 1.2f + 1.2f * System.Random.Shared.NextSingle()) };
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
