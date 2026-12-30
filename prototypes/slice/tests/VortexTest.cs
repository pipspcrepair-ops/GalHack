using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Surface;
using Weather.Model;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Dust devils and tornadoes stand on open, fairly flat, low ground only (slope at most StandSlope, no more than MaxPerch
/// metres above the land PerchRadius round it), and ground rising sharply ahead turns one aside or breaks it up. The weather
/// model alone, on real rolled worlds: with dust-devil weather, tornado weather and a dust storm's, and a moving observer, every
/// natural vortex is followed for its whole life, first with the thresholds off (how it was), then on. Counts: vortices born,
/// born on ground above the thresholds, and vortex-seconds touched down on such ground (a grace of 1 s to be broken up).
/// The run's own kind of world first, then others, till <see cref="Enough"/> vortices are born with the thresholds off: many a
/// world raises none, its ground too wet or too cold for dust devils and its air too cold for tornadoes.
/// Run: --headless --path prototypes/slice res://tests/VortexTest.tscn
/// </summary>
public partial class VortexTest : Node
{
    /// <summary>Vortices born with the thresholds off that are enough to judge by, and the worlds looked over for them.</summary>
    const int Enough = 40, Worlds = 30;

    readonly Random _rng = Rolls.From(WorldChoice.Tested.Seed);

    public override void _Ready()
    {
        Backstop.Limit(10);
        try { Run(); }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    record struct Tally(int Born, int BornHigh, float SecondsHigh, int StayedHigh);

    static Tally Sum(Tally a, Tally b) => new(a.Born + b.Born, a.BornHigh + b.BornHigh, a.SecondsHigh + b.SecondsHigh, a.StayedHigh + b.StayedHigh);

    void Run()
    {
        WeatherData data = WeatherData.Parse(System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://") + "../weather/data/weather.json"));
        RegionRules r = data.Regions;
        var (slope, perch, rise) = (r.StandSlope, r.MaxPerch, r.AheadRise);
        var real = new RegionRules { StandSlope = slope, MaxPerch = perch, PerchRadius = r.PerchRadius };
        r.Dust.DevilsPerMinute = 60f;
        GD.Print($"thresholds: slope {slope:F2}, perch {perch:F0} m over the mean of the land {r.PerchRadius:F0} m round, ahead {r.AheadRise:F2} over {r.AheadRun:F0} m");

        var kinds = RegionTest.KindsWhere(data, s => !s.IsStill);
        var (before, after) = (default(Tally), default(Tally));
        int seen = 0;
        for (; seen < Worlds && before.Born < Enough; seen++)
        {
            var (archetype, variant) = WorldChoice.TestedType;
            if (seen > 0 || !kinds.Any(k => k.Archetype == archetype && k.Variant == variant)) (_, archetype, variant) = kinds[_rng.Next(kinds.Count)];
            DustStormTest.World world = DustStormTest.Roll(_rng, data, archetype, variant);
            var (seed, walk) = ((ulong)_rng.NextInt64(), _rng.Next());
            (r.StandSlope, r.MaxPerch, r.AheadRise) = (1e9f, 1e9f, 1e9f);
            Tally off = Follow(data, world, real, seed, walk);
            (r.StandSlope, r.MaxPerch, r.AheadRise) = (slope, perch, rise);
            Tally on = Follow(data, world, real, seed, walk);
            GD.Print($"  {off.Born} vortices born with the thresholds off, {off.BornHigh} on ground above them; {on.Born} with them on");
            (before, after) = (Sum(before, off), Sum(after, on));
        }
        GD.Print($"BEFORE: {before.Born} vortices born, {before.BornHigh} on ground above the thresholds, {before.StayedHigh} stayed on such ground over 1 s, {before.SecondsHigh:F0} vortex-seconds there");
        GD.Print($"AFTER:  {after.Born} vortices born, {after.BornHigh} on ground above the thresholds, {after.StayedHigh} stayed on such ground over 1 s, {after.SecondsHigh:F0} vortex-seconds there");
        Check(before.Born >= Enough && before.BornHigh > 0, $"enough vortices to judge, some of them on ground above the thresholds while those are off ({before.Born} born on {seen} worlds, {before.BornHigh} there)");
        // The rules must thin vortices out over hills and mesas, not abolish them: flat ground still gets its share.
        Check(after.Born >= 0.25f * before.Born, $"enough vortices still stand on the allowed ground: {after.Born} of the {before.Born} born with the rules off (at least 25%)");
        Check(after.BornHigh == 0 && after.StayedHigh == 0, "none spawned on, or stayed on, ground above the thresholds");
    }

    /// <summary>Fifteen minutes of each weather that raises vortices, four steps a second, the observer somewhere new on the world every ten seconds.</summary>
    static Tally Follow(WeatherData data, DustStormTest.World world, RegionRules real, ulong seed, int walk)
    {
        WeatherSim sim = DustStormTest.Sim(data, world, seed);
        sim.FrontsOff = true;
        sim.OpenWater = (x, z) => world.Map.Has(world.Map.CellAt(Mathx.WrapX(x, world.Map.WidthMeters), Mathx.Wrap(z, world.Map.HeightMeters)), CellFlags.Water);
        var rng = new Random(walk);
        Tally t = default;
        var high = new Dictionary<int, float>();
        var born = new HashSet<int>();
        Vector3 observer = default;
        foreach (WeatherKind kind in new[] { WeatherKind.Clear, WeatherKind.Tornado, WeatherKind.DustStorm })
        {
            sim.ClearTornadoes();
            sim.ClearCells();
            sim.Snap(kind);
            for (int step = 0; step < 4 * 60 * 15; step++)
            {
                if (step % 40 == 0) observer = new Vector3((float)(rng.NextDouble() * world.Map.WidthMeters), 0f, (float)(rng.NextDouble() * world.Map.HeightMeters));
                sim.Step(0.25f, observer);
                foreach (Tornado v in sim.Tornadoes)
                {
                    if (v.Kind is not (TornadoKind.Tornado or TornadoKind.DustDevil)) continue;
                    bool bad = !Regions.Stands(real, sim.Land, v.Position);
                    if (born.Add(v.Id)) { t.Born++; if (bad) t.BornHigh++; }
                    if (!v.Touchdown || v.Dissipating || !bad) { high[v.Id] = 0f; continue; }
                    high[v.Id] = high.GetValueOrDefault(v.Id) + 0.25f;
                    if (high[v.Id] > 1f) t.SecondsHigh += 0.25f;
                    if (high[v.Id] == 1.25f) t.StayedHigh++;
                }
            }
        }
        return t;
    }
}
