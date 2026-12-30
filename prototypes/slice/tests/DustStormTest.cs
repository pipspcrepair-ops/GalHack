using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using Slice.Surface;
using Weather.Model;
using Archetype = Planets.Gen.Archetype;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Dust storms are places, on real rolled worlds (fresh every run, never a pinned seed), the weather
/// model alone. On dry worlds that can make them: they form over dry loose ground and roll on their
/// wind, where the world's seed and the clock put them (read again at the same time, the same storms); outside one the world's own sky, wind and visibility hold, inside it the
/// visibility falls to near nothing; its hazards (gale, solar cut, heat, the depth the fallout reads
/// by, the warning) hold only inside; and none outlives its life, more stand round you than the rules allow
/// on average, or costs an allocation to read. Worlds whose weather has no dust storm never get one.
///
/// Run: --headless --path prototypes/slice res://tests/DustStormTest.tscn
/// </summary>
public partial class DustStormTest : Node
{
    readonly Random _rng = Rolls.From(Slice.Game.WorldChoice.Tested.Seed); // the run's dice, from its world's seed
    WeatherData _data;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    internal sealed record World(PlanetSpec Spec, WorldMap Map, Func<float, float, Ground> Land);

    World Roll(Archetype archetype, int variant) => Roll(_rng, _data, archetype, variant);

    /// <summary>An 8 km world of a kind, its seed rolled from the run's dice, for its weather alone (<see cref="VortexTest"/> uses it too).</summary>
    internal static World Roll(Random rng, WeatherData data, Archetype archetype, int variant)
    {
        var spec = PlanetSpec.Roll((ulong)rng.NextInt64(), archetype, variant, 8);
        GD.Print($"world: seed {spec.Seed}, {spec.Archetype} variant {spec.Variant}");
        WorldMap map = PlanetGenerator.Generate(spec);
        return new World(spec, map, SurfaceWeather.LandOf(map, data.Regions));
    }

    WeatherSim Sim(World w) => Sim(w, (ulong)_rng.NextInt64());

    WeatherSim Sim(World w, ulong seed) => Sim(_data, w, seed);

    internal static WeatherSim Sim(WeatherData data, World w, ulong seed) => new(data, SurfaceWeather.ArchetypeFor(w.Spec), seed, baseC: (float)w.Map.Climate.BaseC)
    {
        Land = w.Land, WorldSize = new Vector2((float)w.Map.WidthMeters, (float)w.Map.HeightMeters),
        GroundHeight = (x, z) => MathF.Max(0f, w.Map.Sample(w.Map.Elevation, Mathx.WrapX(x, w.Map.WidthMeters), Mathx.Wrap(z, w.Map.HeightMeters))),
    };

    float Loose(World w, Vector3 p) => Regions.DustGround(_data.Regions, w.Land(p.X, p.Z));

    /// <summary>A point of dry loose ground, or null if the world has hardly any.</summary>
    Vector3? DryPoint(World w)
    {
        for (int k = 0; k < 4000; k++)
        {
            var p = new Vector3((float)(_rng.NextDouble() * w.Map.WidthMeters), 0f, (float)(_rng.NextDouble() * w.Map.HeightMeters));
            if (Loose(w, p) >= _data.DustStorms.FormGround) return p;
        }
        return null;
    }

    void Run()
    {
        _data = WeatherData.Parse(System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://") + "../weather/data/weather.json"));
        DustStormRules r = _data.DustStorms;
        WeatherState storm = _data.State(WeatherKind.DustStorm);
        // The kinds whose weather has dust storms, and those whose never does (every kind a test plays, read from the weather data:
        // none named), each world rolled from one of them.
        var dusty = RegionTest.KindsWhere(_data, s => s.Share(WeatherKind.DustStorm) > 0f);
        var still = RegionTest.KindsWhere(_data, s => s.Share(WeatherKind.DustStorm) <= 0f);
        World RollOf(List<(string Id, Archetype Archetype, int Variant)> kinds)
        {
            var t = kinds[_rng.Next(kinds.Count)];
            return Roll(t.Archetype, t.Variant);
        }
        GD.Print($"  (dusty kinds: {string.Join(", ", dusty.Select(t => t.Id))}; the rest: {string.Join(", ", still.Select(t => t.Id))})");

        // ---- Worlds that make dust storms ----
        int dry = 0, born = 0, bornOff = 0, reread = 0, rereadOff = 0, probed = 0, maxNear = 0, offPace = 0;
        double nearSum = 0;
        int nearSamples = 0;
        int badInside = 0, badOutside = 0, warnedInside = 0, warnedBeside = 0, readsAllocated = 0;
        float oldest = 0f;
        var notes = new List<string>();
        for (int tries = 0; (dry < 3 || probed < 3) && tries < 12; tries++) // (a world may have no grown storm in fair weather in all its six hours: then another is looked over)
        {
            World w = RollOf(dusty);
            WeatherSim sim = Sim(w);
            if (w.Spec.Airless || sim.Share(WeatherKind.DustStorm) <= 0f || DryPoint(w) is not Vector3 observer)
            {
                GD.Print("  (no dust storms or no dry loose ground on this one: another)");
                continue;
            }
            dry++;
            WeatherSim twin = Sim(w, sim.Seed); // the same world read only now and then: a parked one, or one seen from orbit
            var birth = new Dictionary<int, Vector3>();
            var done = new HashSet<int>();
            int probedBefore = probed;
            for (int i = 0; i < 2 * 3600 || probed == probedBefore && i < 6 * 3600; i++) // two hours, and on to six till one is probed
            {
                sim.Step(1f, observer);
                int near = sim.DustStorms.Count(d => DustStorm.Apart(d.Position, observer, sim.WorldSize).Length() <= r.Range);
                maxNear = Math.Max(maxNear, near);
                if (sim.SegmentAt(sim.Time).Kind == WeatherKind.DustStorm) { nearSum += near; nearSamples++; }
                if (i % 300 == 299)
                {
                    twin.At(sim.Time);
                    reread++;
                    bool same = twin.DustStorms.Count == sim.DustStorms.Count && sim.DustStorms.All(d => twin.DustStorms.Any(e =>
                        e.Id == d.Id && DustStorm.Apart(e.Position, d.Position, sim.WorldSize).Length() < 0.01f && MathF.Abs(e.Strength - d.Strength) < 1e-4f));
                    if (!same) rereadOff++;
                }
                Segment s = sim.SegmentAt(sim.Time);
                bool calm = Calm(s.Kind) && Calm(s.FromKind) && sim.Front == null; // the world's own weather gives no gale, murk or cut of its own
                foreach (DustStorm d in sim.DustStorms)
                {
                    oldest = MathF.Max(oldest, d.Age);
                    if (!birth.TryGetValue(d.Id, out Vector3 was))
                    {
                        birth[d.Id] = d.Position;
                        born++;
                        if (Loose(w, d.Position - d.Velocity * d.Age) < r.FormGround) bornOff++; // where it was born, not where it has rolled since
                        continue;
                    }
                    birth[d.Id] = d.Position;
                    Vector2 went = DustStorm.Apart(d.Position, was, sim.WorldSize); // over the last second, the way it heads
                    if ((went - d.Heading * d.Speed).Length() > 0.01f * d.Speed + 0.01f) offPace++;
                    if (!calm || d.Strength < 0.99f || !done.Add(d.Id)) continue;

                    probed++;
                    Vector3 inside = d.Position;
                    Vector3 outside = d.Position + new Vector3(d.Heading.X, 0f, d.Heading.Y) * (d.HalfLength + 600f);
                    Vector3 beside = d.Position + new Vector3(-d.Heading.Y, 0f, d.Heading.X) * (d.HalfWidth + 400f);
                    if (sim.DustDepth(outside) > 0f || sim.DustDepth(beside) > 0f) { probed--; done.Remove(d.Id); continue; } // another storm there
                    Conditions a = sim.LocalAt(inside), o = sim.LocalAt(outside);
                    Conditions pa = SurfaceWeather.AirAt(sim, inside), po = SurfaceWeather.AirAt(sim, outside); // what solar panels read
                    float windIn = sim.MeanWindAt(inside).Length(), windOut = sim.MeanWindAt(outside).Length();
                    bool inOk = sim.DustDepth(inside) > 0.99f && a.Visibility < 60f && a.Dust > 0.8f && windIn > 0.6f * storm.WindSpeed
                        && pa.Solar <= storm.Solar + 0.02f && a.Exposure > 0.8f * storm.Exposure;
                    bool outOk = o.Visibility > 5000f && o.Dust < 0.05f && windOut < 0.5f * storm.WindSpeed && po.Solar >= 0.6f && o.Exposure < 0.05f;
                    if (!inOk) { badInside++; notes.Add($"inside: vis {a.Visibility:F0} m, dust {a.Dust:F2}, wind {windIn:F1}, solar {pa.Solar:F2}, exposure {a.Exposure:F2}"); }
                    if (!outOk) { badOutside++; notes.Add($"outside: vis {o.Visibility:F0} m, dust {o.Dust:F2}, wind {windOut:F1}, solar {po.Solar:F2}, exposure {o.Exposure:F2}"); }
                    var warnings = new List<WarningEntry>();
                    sim.GetWarnings(warnings, inside);
                    if (warnings.Any(e => e.Sign == "dust_storm")) warnedInside++;
                    sim.GetWarnings(warnings, beside);
                    if (warnings.Any(e => e.Sign == "dust_storm" && (e.From - d.Position)?.Length() < 1f)) warnedBeside++;
                    // Reading the weather where a storm stands costs no allocation: the bridge and the panels read it every tick.
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int k = 0; k < 200; k++) { sim.LocalAt(inside); sim.WindAt(outside); sim.DustDepth(beside); }
                    if (GC.GetAllocatedBytesForCurrentThread() != before) readsAllocated++;
                }
            }
        }
        Check(dry >= 3, $"three dry worlds that make dust storms rolled ({dry})");
        Check(born >= dry, $"dust storms formed on them over two hours each ({born})");
        Check(bornOff == 0, $"every one formed over dry loose ground ({bornOff} off it)");
        Check(reread > 0 && rereadOff == 0, $"the same world read only at those times has the same storms, where and as strong ({rereadOff} of {reread} reads differed)");
        Check(offPace == 0, $"each rolls on at its own speed the way its wind blows, no drift ({offPace} samples off pace)");
        Check(probed >= 3, $"three grown storms or more probed in and out while the world's own weather was fair ({probed} on {dry} worlds)");
        Check(badInside == 0, $"inside one: depth 1, visibility under 60 m, dust, its gale, solar cut to its own, heat ({badInside} not){Note(notes, "inside")}");
        Check(badOutside == 0, $"600 m outside it the world's own: visibility over 5 km, no dust, no gale, solar panels at 60% or more, no heat ({badOutside} not){Note(notes, "outside")}");
        Check(warnedInside == probed, $"the visor's dust storm sign inside every one ({warnedInside} of {probed})");
        Check(warnedBeside == 0, $"and none for a storm 400 m to one side, out of its path ({warnedBeside})");
        Check(readsAllocated == 0, $"reading the weather by a storm allocates nothing ({readsAllocated} probes did)");
        if (nearSamples == 0) Check(false, "SET-UP MISS, no dust storm weather in the runs to count storms in");
        else Check(nearSum / nearSamples <= r.MaxStorms, $"no more than {r.MaxStorms} stand within {r.Range / 1000f:F0} km of you on average while it is the weather ({nearSum / nearSamples:F2}, {maxNear} at most)");
        Check(oldest <= r.LifeMax + r.FadeSeconds + 1f, $"none outlives its life and its fading ({oldest:F0} s oldest, at most {r.LifeMax + r.FadeSeconds:F0})");

        // A jump straight into a dust storm over dry ground stands one over the observer; a jump out of it leaves none.
        {
            World w = RollOf(dusty);
            WeatherSim sim = Sim(w);
            if (DryPoint(w) is Vector3 p)
            {
                sim.Step(1f, p);
                sim.Snap(WeatherKind.DustStorm);
                float depth = sim.DustDepth(p), visIn = sim.LocalAt(p).Visibility;
                sim.Snap(WeatherKind.Clear);
                float visOut = sim.LocalAt(p).Visibility;
                Check(depth > 0.99f && visIn < 60f && sim.DustStorms.Count == 0 && visOut > 5000f,
                    $"a jump into a dust storm stands one over you (depth {depth:F2}, visibility {visIn:F0} m); a jump out of it leaves none ({sim.DustStorms.Count}, visibility {visOut:F0} m)");
            }
        }

        // ---- Worlds with no air: the game makes no weather on them (SurfaceWeather.SetWorld), so never a storm ----
        {
            int airless = 0, aired = 0;
            for (int k = 0; k < 4000 && airless < 3; k++)
            {
                var spec = PlanetSpec.Roll((ulong)_rng.NextInt64(), (Archetype)_rng.Next(Enum.GetValues<Archetype>().Length), 0, PlanetSpec.Widths[_rng.Next(PlanetSpec.Widths.Length)]);
                if (!spec.Airless) continue;
                airless++;
                if (PlanetSurface.Skies.SkySystem.For(spec).Density >= SurfaceWeather.NoAir) aired++;
            }
            Check(airless > 0 && aired == 0, $"worlds with no air have too little for any weather, so no dust storm ({airless} rolled, {aired} with air enough)");
        }

        // ---- Worlds whose weather never has a dust storm ----
        int forbidden = 0, wrongly = 0;
        foreach (var kind in still)
        {
            World w = Roll(kind.Archetype, kind.Variant);
            WeatherSim sim = Sim(w);
            if (sim.Share(WeatherKind.DustStorm) > 0f) continue;
            forbidden++;
            var at = new Vector3((float)(_rng.NextDouble() * w.Map.WidthMeters), 0f, (float)(_rng.NextDouble() * w.Map.HeightMeters));
            for (int i = 0; i < 3600; i++)
            {
                sim.Step(2f, at);
                if (sim.DustStorms.Count > 0 || sim.LocalAt(at).Dust > 0.3f) { wrongly++; break; }
            }
        }
        Check(forbidden >= 2 && wrongly == 0, $"worlds whose weather has no dust storm never get one over two hours ({forbidden} such worlds, {wrongly} did)");
    }

    static bool Calm(WeatherKind k) => k is WeatherKind.Clear or WeatherKind.Clouds or WeatherKind.DustStorm;

    static string Note(List<string> notes, string which)
    {
        string first = notes.FirstOrDefault(n => n.StartsWith(which));
        return first == null ? "" : $"; e.g. {first}";
    }
}
