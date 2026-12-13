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
/// sleeper_bunker family, siting buried) is sited by its rule as the world is built, within its candidate budget; the site, read
/// from the build, keeps every site rule; and the game sets the bunker down there, the Sleepers' base with its core live and its
/// life support on; the bunker stands by the landing site, its search gone out from there (F66). The worst count is printed. No walk: each game is freed once its sleeper wakes.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartSiteTest.tscn
/// (-- --seeds=N: that many worlds, the sweep; --minspec=1: on the 4-core stand-in; --seed=N --type=K: replay a run)
/// </summary>
public partial class StartSiteTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How far a bunker's chamber may stand from the spot its search took, m: its room and stairwell.</summary>
    const double NearLanding = 40;

    /// <summary>Worlds in a plain run: the run's own, then one each of the next kinds.</summary>
    const int WorldsPerRun = 5;

    public override void _Ready()
    {
        Backstop.Limit(25);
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

    /// <summary>A world's air thinned till it breathes freely only to 5 m over the lowest a way out's standing eye can be (<see cref="PoiSiting.LowestEye"/>): the highest it breathes freely, m.</summary>
    static float ThinAir(Planets.Gen.PlanetSpec spec, out Planets.Gen.PlanetSpec thin)
    {
        float most = spec.Sea.Level + PoiSiting.LowestEye + 5f;
        Planets.Gen.PlanetSpec With(double t) => spec with { Air = new Planets.Gen.Air(Planets.Gen.AirKind.Breathable, (float)t) };
        double lo = 0, hi = 2;
        for (int i = 0; i < 40; i++)
        {
            double mid = (lo + hi) * 0.5;
            if (PlanetSurface.World.BreathingRule.Shared.FreeAir(With(mid)) > most) hi = mid;
            else lo = mid;
        }
        thin = With(lo);
        return PlanetSurface.World.BreathingRule.Shared.FreeAir(thin);
    }

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        int count = WorldsPerRun;
        foreach (string a in args) if (a.StartsWith("--seeds=")) int.TryParse(a["--seeds=".Length..], out count);
        var worlds = WorldChoice.Tested.EveryKind().Where(w => w.Kind != WorldChoice.Tested.Kind).Take(count - 1).Prepend(WorldChoice.Tested);
        int mostTried = 0;
        string worstTried = "";
        foreach (WorldChoice world in worlds)
        {
            // The world built with its start's want, the game's sleeper woken in the bunker set down at its site.
            var game = new Game.Game { Interactive = false, World = world };
            AddChild(game);
            var watch = Stopwatch.StartNew();
            while (game.Local == null && game.Fault == null && watch.Elapsed.TotalSeconds < 120) yield return 0;
            for (int k = 0; k < 10 && game.Fault == null; k++) yield return 0; // (its power read)
            PoiSite site = game.Zone?.Planet?.Pois.FirstOrDefault(p => p.Buried != null);
            int tried = site?.Buried.Tried ?? -1;
            Check(site != null && tried <= PoiSiting.Budget,
                $"{world}: the start's want is sited by its rule within its budget ({tried} of {PoiSiting.Budget} candidates){(game.Fault is { } f ? $": {f.Message}" : "")}");
            var rules = site != null ? PoiSiting.BuriedRules(game.Zone.Planet, site).ToList() : new();
            foreach (var (rule, kept) in rules) GD.Print($"  {(kept ? "kept" : "BROKEN")}  {rule}");
            Check(site != null && rules.All(r => r.Kept), $"{world}: its site keeps every site rule ({rules.Count(r => r.Kept)} of {rules.Count})");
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
            // T1.13: on thin air the free-air pass follows the search in any air, rung by rung, back over the same spots and headings
            // (rainforest 8472518470724184250 breathed freely to 8 m: 568,712 candidates, 176 s). Each is fitted to its ground once.
            float thinFree = ThinAir(place.Body.Spec, out Planets.Gen.PlanetSpec thinSpec);
            BuriedPlan thinSite = PlanetSurface.World.PlanetWorld.Build(thinSpec, Surface.SurfaceZone.PoiCatalog, place.Context(world.Force)).Pois.FirstOrDefault(p => p.Buried != null)?.Buried;
            Check(thinSite is { Refits: 0 },
                $"{world}: a search on thin air (free to {thinFree:F1} m, the sea at {thinSpec.Sea.Level:F1} m) fits each spot and heading once ({thinSite?.Refits} refits in {thinSite?.Tried} candidates)");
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
            if (tried > mostTried) (mostTried, worstTried) = (tried, world.ToString());
            game.QueueFree();
            for (int k = 0; k < 5; k++) yield return 0;
        }
        GD.Print($"most tried: {mostTried} of {PoiSiting.Budget} ({worstTried}){(MinSpec.On ? $"; {MinSpec.Report}" : "")}");
    }
}
