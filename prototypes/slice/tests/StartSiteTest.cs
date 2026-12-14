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
/// with the top tread at the way out, and the cover over the chamber's roof. The slowest siting is printed. No walk: each game is freed
/// once its sleeper wakes.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartSiteTest.tscn
/// (-- --seeds=N: that many worlds, the sweep; --siting: the sized builds alone; --minspec=1: on the 4-core stand-in; --seed=N --type=K: replay a run)
/// </summary>
public partial class StartSiteTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How far a bunker's chamber may stand from the spot its search took, m: its room and stairwell.</summary>
    const double NearLanding = 40;

    /// <summary>Worlds in a plain run: the run's own, then one each of the next kinds.</summary>
    const int WorldsPerRun = 5;

    int _count = WorldsPerRun;
    bool _sitingOnly;

    /// <summary>The slowest siting so far, ms, and its world.</summary>
    double _slowest;
    string _slowestWorld = "";

    public override void _Ready()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--seeds=")) int.TryParse(a["--seeds=".Length..], out _count);
            if (a == "--siting") _sitingOnly = true;
        }
        Backstop.Limit(Math.Max(25, _count * 3));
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
    /// chamber's roof, m.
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
        float roof = plan.Origin.Y + BuriedPlan.RoomTop * BuriedPlan.Cell + BuriedPlan.Floor, rx = BuriedPlan.RoomX * BuriedPlan.Cell + BuriedPlan.Floor, rz = BuriedPlan.RoomZ * BuriedPlan.Cell + BuriedPlan.Floor;
        for (float x = -rx; x <= rx + 0.01f; x += 0.5f)
        for (float z = -rz; z <= rz + 0.01f; z += 0.5f)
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
            $"{world}: its bunker's block stands in the built ground: level with the top tread over its way out ({off:F2} m off at most), {over:F2} m of ground over the chamber's roof at the least ({PoiSiting.Cover} m its cover)");
        if (ms > _slowest) (_slowest, _slowestWorld) = (ms, world);
    }

    IEnumerable<int> Scenario()
    {
        var worlds = WorldChoice.Tested.EveryKind().Where(w => w.Kind != WorldChoice.Tested.Kind).Take(_count - 1).Prepend(WorldChoice.Tested);
        int[] widths = Planets.Gen.PlanetSpec.Widths;
        int n = 0;
        foreach (WorldChoice world in worlds)
        {
            // The world built again at a size of its own, the sizes in turn from the largest: its bunker sited, by lookups, within a second.
            // (A galaxy with no start of that size takes the next size: the start search's, not the siting's.)
            WorldChoice sized = null;
            PlanetSurface.World.StartPlace sizedPlace = null;
            for (int k = 0; k < widths.Length && sizedPlace == null; k++)
            {
                sized = world with { WidthKm = widths[(n + k + widths.Length - 1) % widths.Length] };
                try { sizedPlace = sized.Place(); }
                catch (InvalidOperationException e) { GD.PrintErr($"  {sized}: {e.Message}"); }
            }
            n++;
            if (sizedPlace == null) { Fail($"{world}: no start at any size"); continue; }
            PlanetSurface.World.PlanetWorld sizedWorld = null;
            string unmet = null;
            try { sizedWorld = PlanetSurface.World.PlanetWorld.Build(sizedPlace.Body.Spec, Surface.SurfaceZone.PoiCatalog, sizedPlace.Context(sized.Force)); }
            catch (PoiSiting.PlaceWantUnmet e) { unmet = e.Message; }
            if (unmet != null) GD.PrintErr($"  {sized}: {unmet}");
            Sited(sized.ToString(), sizedWorld, sizedWorld?.Pois.FirstOrDefault(p => p.Buried != null));
            yield return 0;
            if (_sitingOnly) continue;

            // The world built with its start's want, the game's sleeper woken in the bunker set down at its site.
            var game = new Game.Game { Interactive = false, World = world };
            AddChild(game);
            var watch = Stopwatch.StartNew();
            while (game.Local == null && game.Fault == null && watch.Elapsed.TotalSeconds < 120) yield return 0;
            for (int k = 0; k < 10 && game.Fault == null; k++) yield return 0; // (its power read)
            if (game.Fault is { } f) GD.PrintErr($"  {world}: {f.Message}");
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
    }
}
