using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A spot cools the longer it is dark (F11; <see cref="SpotWarmth"/>), proved by numbers on the same fresh worlds as the shadow (16, 32
/// and 64 km, with air and airless), each read at its own air and at none, thin (0.4), Earth-like (1) and thick (2), and on staged ones
/// (a slow and a fast spinner, a world locked to its star, a binary): through a night and a day, thin air is colder by dawn than thick,
/// a slow spinner colder than a fast one, airless ground stays within the 13 Dec figures, an Earth-like world swings a few degrees, a
/// day's mean is its field's, a locked world has no swing, and a binary spot cools when either star sets. The swing a cell of a world's
/// map is read by is the same in any order of asking, and its cost at the game's own call rate is measured on the run's world.
/// --charts=DIR saves each world's day as a chart (a panel per air: own, none, thin, Earth-like, thick; shadow shaded, the field a grey
/// line, a grid line every <see cref="GridK"/>).
/// </summary>
public partial class HorizonTest
{
    static readonly double[] Airs = { 0.0, 0.4, 1.0, 2.0 };
    static readonly string[] AirNames = { "none", "thin", "earthlike", "thick" };

    static PlanetSpec Thick(PlanetSpec spec, double air) =>
        spec with { Air = air <= 0.0 ? Planets.Gen.Air.None : new Planets.Gen.Air(spec.Air.Present ? spec.Air.Kind : AirKind.Breathable, (float)air) };

    /// <summary>A world's field at a colatitude, K, at an air's thickness: its sea level's (the swing reads the field it is on).</summary>
    static double FieldK(PlanetSpec spec, double colatitude) =>
        ClimateField.Of(spec).SeaLevelC(spec.WidthMeters * 0.5, colatitude / Math.PI * spec.HeightMeters) + 273.15;

    /// <summary>One world's spot read at one air: its warmth, its field, its bounds.</summary>
    sealed record Read(string Name, SpotWarmth Warmth, double FieldK, double SunlitK, double ShadeK)
    {
        public double At(double lon, double colat, double t) => FieldK + Warmth.Swing(lon, colat, 0.0, t, FieldK);
    }

    static Read ReadAt(StarSystem v, PlanetSpec spec, double air, double colat, string name)
    {
        PlanetSpec s = Thick(spec, air);
        double field = FieldK(s, colat);
        var (sunlit, shade) = SpotWarmth.Bounds(field, s.Sunlight.Habitable, air);
        return new Read(name, new SpotWarmth(v, s.Sunlight.Habitable, air), field, sunlit, shade);
    }

    /// <summary>An ordinary day of one star at a spot round a moment: cycling, lit and dark each a tenth of it at least, neither past it.</summary>
    static bool Ordinary(Cycle c) => c.Ordinary;

    /// <summary>
    /// A spot's first whole day for its first star after a moment: from the end of one night (<see cref="Dawn"/>; an eclipse is a short
    /// dark spell, not a night) to the end of the next (<see cref="NightEnd"/>), lit and dark, its dark spells; ordinary if neither lit nor
    /// dark is under a tenth of it (a polar season) and it is like the days either side of it: their lit shares the same within 0.3%.
    /// </summary>
    readonly record struct Cycle(double Dawn, double Lit, double Dark, double Day, bool Ordinary, int Spells, double NightEnd);

    static Cycle CycleOf(SpotWarmth warmth, double lon, double colat, double t)
    {
        SpotWarmth.Light l = warmth.LightAt(lon, colat, 0.0, t)[0];
        if (l.Locked) return default;
        double day = l.Day, last = t + 2.4 * day;
        l = warmth.LightAt(lon, colat, 0.0, t, 2.4 * day)[0];
        var dark = l.Stretches.Where(x => !x.Lit && x.To > t && x.To < last).OrderBy(x => x.To).ToList();
        if (dark.Count == 0) return default;
        double night = dark.Max(x => x.To - x.From);
        var nights = dark.Where(x => x.To - x.From >= 0.9 * night).Select(x => x.To).ToList();
        double dawn = nights[0], next = nights.OrderBy(x => Math.Abs(x - dawn - day)).First();
        if (dawn > t + 1.2 * day || Math.Abs(next - dawn - day) > 0.05 * day) return default;
        double Lit(double a, double b) => l.Stretches.Where(x => x.Lit).Sum(x => Math.Max(0.0, Math.Min(x.To, b) - Math.Max(x.From, a))) / (b - a);
        double before = Lit(dawn - day, dawn), share = Lit(dawn, next), after = Lit(next, next + day), length = next - dawn;
        bool ordinary = share > 0.1 && share < 0.9 && Math.Abs(before - share) < 0.003 && Math.Abs(after - share) < 0.003;
        return new Cycle(dawn, share * length, (1.0 - share) * length, day, ordinary, dark.Count(x => x.To > dawn && x.To <= next), next);
    }

    /// <summary>Through one day, out of the shadow to out of it again: its mean swing, its coldest and warmest, and the dawn's (the end of its night), K.</summary>
    static (double Mean, double Min, double Max, double Dawn) Through(Read r, double lon, double colat, Cycle c)
    {
        const int n = 240;
        double length = c.Lit + c.Dark, sum = 0, min = double.MaxValue, max = double.MinValue;
        for (int i = 0; i < n; i++)
        {
            double k = r.At(lon, colat, c.Dawn + (i + 0.5) / n * length);
            sum += k;
            min = Math.Min(min, k);
            max = Math.Max(max, k);
        }
        return (sum / n - r.FieldK, min, max, r.At(lon, colat, c.NightEnd - 1e-4 * c.Day));
    }

    void Cooling(List<Proved> worlds)
    {
        GD.Print("-- a spot cools the longer it is dark (F11) --");
        string charts = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--charts="))?[9..];
        if (charts != null) Directory.CreateDirectory(charts);
        int tried = 0, unrolled = 0, thinWarmer = 0, offMean = 0, outside = 0, wide = 0;
        double worstMean = 0, worstEarth = 0, nearestSun = double.MaxValue, nearestShade = double.MaxValue, leastEarth = double.MaxValue;
        var lines = new List<string>();
        foreach (Proved p in worlds)
        {
            StarSystem v = p.View;
            PlanetSpec spec = p.Body.Spec;
            double own = spec.Air.Thickness;
            // An ordinary spot and day, rolled (a polar day or night, or one long past the spot's day, has no daily mean to judge).
            double lon = 0, colat = 0, t = 0;
            Cycle c = default;
            bool found = false;
            for (int roll = 0; roll < 200 && !found; roll++)
            {
                (lon, colat, t) = (_dice.NextDouble() * Math.Tau, Rad(50 + 80 * _dice.NextDouble()), 50.0 + _dice.NextDouble() * 400.0);
                c = CycleOf(new SpotWarmth(v, spec.Sunlight.Habitable, own), lon, colat, t);
                found = Ordinary(c);
            }
            tried++;
            if (!found) { unrolled++; continue; }
            var reads = new List<Read> { ReadAt(v, spec, own, colat, $"own {own:F2}") };
            for (int i = 0; i < Airs.Length; i++) reads.Add(ReadAt(v, spec, Airs[i], colat, AirNames[i]));
            var days = reads.Select(r => Through(r, lon, colat, c)).ToList();
            // By dawn: none colder than thin, thin than Earth-like, Earth-like than thick (the same distance and spot).
            for (int i = 1; i < Airs.Length; i++)
                if (!(days[i].Dawn < days[i + 1].Dawn)) thinWarmer++;
            foreach (var d in days)
            {
                worstMean = Math.Max(worstMean, Math.Abs(d.Mean));
                if (Math.Abs(d.Mean) > 1.0) offMean++;
            }
            // Airless: within the 13 Dec figures at its distance, and how near it comes.
            var none = days[1];
            double sunlit = SpotWarmth.SunlitK / Math.Sqrt(spec.Sunlight.Habitable), shade = SpotWarmth.ShadeK / Math.Sqrt(spec.Sunlight.Habitable);
            if (none.Max > sunlit + 1e-9 || none.Min < shade - 1e-9) outside++;
            (nearestSun, nearestShade) = (Math.Min(nearestSun, sunlit - none.Max), Math.Min(nearestShade, none.Min - shade));
            // Earth-like: Earth's air at Earth's distance swings a few degrees.
            PlanetSpec earthly = spec with { Sunlight = spec.Sunlight with { Habitable = 1.0 } };
            var home = Through(ReadAt(v, earthly, 1.0, colat, "earth"), lon, colat, c);
            double earth = home.Max - home.Min;
            (worstEarth, leastEarth) = (Math.Max(worstEarth, earth), Math.Min(leastEarth, earth));
            if (earth > 8.0 || earth < 0.5) wide++;
            lines.Add($"{p} at {Deg(Math.PI / 2 - colat):F0}°, h {spec.Sunlight.Habitable:F2}, a {c.Day:F2} day day lit {c.Lit / (c.Lit + c.Dark):P0} with {c.Spells} dark spells; Earth's air at h 1 swings {earth:F1} K; by dawn "
                + string.Join(", ", reads.Zip(days).Select(z => $"{z.First.Name} {z.Second.Dawn - 273.15:F1} °C (field {z.First.FieldK - 273.15:F1}, swing {z.Second.Max - z.Second.Min:F1}, mean off {z.Second.Mean:F2})")));
            if (charts != null) Chart(Path.Combine(charts, $"{p.ToString().Replace(' ', '-')}-{Deg(Math.PI / 2 - colat):F0}deg.png"), reads.Select(r => (r, c, v)).ToList(), lon, colat);
        }
        foreach (string l in lines) GD.Print($"  ({l})");
        Check(tried == worlds.Count && unrolled == 0 && thinWarmer == 0,
            $"cooling: on all {tried} worlds thin air is colder by dawn than thick at the same distance and spot, none colder than thin, Earth-like between ({thinWarmer} out of order, {unrolled} with no ordinary day in 200 rolls)");
        Check(tried > 0 && offMean == 0, $"cooling: a spot's mean through a day like those either side of it, a dawn to the next, is its field's within a degree at every air on every world (worst {worstMean:F3} K off)");
        Check(tried > 0 && outside == 0, $"cooling: airless ground stays within the 13 Dec figures at its distance (nearest {nearestSun:F1} K under the sunlit one, {nearestShade:F1} K over the shade one)");
        Check(tried > 0 && wide == 0, $"cooling: an Earth-like world, Earth's air at Earth's distance, swings only a few degrees through its day ({leastEarth:F1} to {worstEarth:F1} K)");
        Spinning(worlds, charts);
        LockedCalm();
        BinaryCools(charts);
        var systems = Eclipsing(worlds);
        Onward(systems);
        Held(systems);
        Pure(worlds);
    }

    /// <summary>The same world staged slow and fast: at the same spot, the slow one is colder by its dawn.</summary>
    void Spinning(List<Proved> worlds, string charts)
    {
        int tried = 0, wrong = 0, unrolled = 0;
        var lines = new List<string>();
        foreach (Proved p in worlds.Where(p => p.Body.Parent.Kind == OrbiterKind.Star))
        {
            double length = p.Body.DayLength, air = p.Body.Spec.Air.Thickness;
            StarSystem fast = Swapped(p.Origin, p.Body, p.Body with { DayLength = length * 0.5 }), slow = Swapped(p.Origin, p.Body, p.Body with { DayLength = length * 3.0 });
            bool found = false;
            for (int roll = 0; roll < 200 && !found; roll++)
            {
                double lon = _dice.NextDouble() * Math.Tau, colat = Rad(60 + 60 * _dice.NextDouble()), t = 50.0 + _dice.NextDouble() * 400.0;
                Read f = ReadAt(fast, p.Body.Spec, air, colat, "fast"), s = ReadAt(slow, p.Body.Spec, air, colat, "slow");
                Cycle cf = CycleOf(f.Warmth, lon, colat, t), cs = CycleOf(s.Warmth, lon, colat, t);
                if (!Ordinary(cf) || !Ordinary(cs)) continue;
                found = true;
                double df = Through(f, lon, colat, cf).Dawn, ds = Through(s, lon, colat, cs).Dawn;
                if (!(ds < df)) wrong++;
                lines.Add($"{p}: by dawn {df - 273.15:F2} °C spinning in {length * 0.5:F2} days, {ds - 273.15:F2} °C in {length * 3:F2} (field {f.FieldK - 273.15:F1})");
                if (charts != null && tried < 2) Chart(Path.Combine(charts, $"spin-{tried}-{p.ToString().Replace(' ', '-')}.png"), new() { (f, cf, fast), (s, cs, slow) }, lon, colat);
            }
            tried++;
            if (!found) unrolled++;
        }
        foreach (string l in lines.Take(6)) GD.Print($"  ({l})");
        Check(tried - unrolled >= 2 && wrong == 0, $"cooling: a slow spinner is colder by dawn than a fast one at the same spot ({wrong} of {tried - unrolled} not; {unrolled} more with no ordinary day at both spins in 200 rolls)");
    }

    /// <summary>A world staged locked to its star: no swing on its day face, its night face or between.</summary>
    void LockedCalm()
    {
        int tried = 0, wrong = 0;
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(40).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star))
        {
            if (tried >= 2) break;
            Orbiter home = s.Home, locked = home with { DayLength = -home.Period, Axis = new D3(0, 1, 0) };
            StarSystem v = Swapped(s, home, locked);
            var warmth = new SpotWarmth(v, home.Spec.Sunlight.Habitable, 0.0);
            double t = _dice.NextDouble() * 400.0, most = 0;
            D3 noon = SunFrom(v, v.Star, t);
            foreach (double angle in new[] { 0.0, 60.0, 89.0, 91.0, 120.0, 180.0 })
            {
                var (lon, colat) = Place((noon * Math.Cos(Rad(angle)) + Perpendicular(noon, _dice) * Math.Sin(Rad(angle))).Normalized);
                foreach (double later in new[] { 0.0, home.Period * 0.25 })
                    most = Math.Max(most, Math.Abs(warmth.Swing(lon, colat, 0.0, t + later, 250.0)));
            }
            tried++;
            if (most != 0.0) wrong++;
            GD.Print($"  (locked: the most swing on its faces and between, now and a quarter year on: {most} K)");
        }
        Check(tried == 2 && wrong == 0, $"cooling: a world locked to its star has no swing, day face, night face or between ({wrong} of {tried} not)");
    }

    /// <summary>
    /// A binary staged with a companion star (as the shadow's): at a spot where one star sets, the other already down and both staying down
    /// for the tenth of a day after, the spot cools, and so does the setting star's own term.
    /// </summary>
    void BinaryCools(string charts)
    {
        int tried = 0, wrong = 0;
        var lines = new List<string>();
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(40).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star))
        {
            if (tried >= 8) break;
            var companion = new Orbiter
            {
                Name = "a staged companion", Kind = OrbiterKind.Star, Parent = s.Star, Radius = s.Star.Radius, Orbit = s.Home.Orbit * 2.5,
                Period = s.Home.Period * 4.0, Phase0 = _dice.NextDouble(), Color = s.Star.Color,
            };
            StarSystem v = s.Staged(s.Bodies.Append(companion));
            // A turning world: one whose day is as long as its year is locked, no swing (LockedCalm).
            v.StarlightAt(0.0, Math.PI / 2, 0.0, 100.0, _light);
            if (_light.Any(l => l.Day >= v.HomeYear)) continue;
            var warmth = new SpotWarmth(v, s.Home.Spec.Sunlight.Habitable, 0.0);
            foreach (int setting in new[] { 0, 1 })
            {
                tried++;
                bool found = false;
                for (int roll = 0; roll < 30 && !found; roll++)
                {
                    double lon = _dice.NextDouble() * Math.Tau, colat = Rad(60 + 60 * _dice.NextDouble()), t = 50.0 + _dice.NextDouble() * 400.0;
                    D3 way = FrameUp(lon, colat);
                    double day = DayOf(v, v.Star, t);
                    // Forward to the moment this star sets.
                    int k = 0;
                    for (; k < 600 && Look(v, way, 0, t)[setting].InShadow; k++) t += day / 100.0;
                    for (; k < 1200 && !Look(v, way, 0, t)[setting].InShadow; k++) t += day / 400.0;
                    if (k >= 1200) continue;
                    // The other star already down, and staying down through the window.
                    var other = Look(v, way, 0, t)[1 - setting];
                    if (!other.InShadow || !Look(v, way, 0, t + 0.1 * day)[1 - setting].InShadow) continue;
                    // A set, not one star passing behind the other: it stays down through the window too.
                    if (Enumerable.Range(1, 20).Any(i => !Look(v, way, 0, t + 0.005 * i * day)[setting].InShadow)) continue;
                    found = true;
                    double field = FieldK(Thick(s.Home.Spec, 0.0), colat), before = field + warmth.Swing(lon, colat, 0.0, t - 0.01 * day, field), after = field + warmth.Swing(lon, colat, 0.0, t + 0.1 * day, field);
                    SpotWarmth.Light[] cycles = warmth.LightAt(lon, colat, 0.0, t);
                    // Its own term falls too, not only the other's night going on.
                    var (sunlit, shade) = SpotWarmth.Bounds(field, s.Home.Spec.Sunlight.Habitable, 0.0);
                    double Own(double at)
                    {
                        SpotWarmth.Light l = warmth.LightAt(lon, colat, 0.0, at)[setting];
                        return l.Weight * SpotWarmth.Term(l, at, sunlit - field, field - shade);
                    }
                    double ownBefore = Own(t - 0.01 * day), ownAfter = Own(t + 0.1 * day);
                    if (!(after < before) || !(ownAfter < ownBefore))
                    {
                        wrong++;
                        SpotWarmth.Light l = warmth.LightAt(lon, colat, 0.0, t, 0.1 * day)[setting];
                        lines.Add($"not cooling: its day {l.Day:F3}, lit {l.LitShare(t):P0}: " + string.Join(" ", l.Stretches.Select(z => $"{(z.Lit ? "lit" : "dark")} {z.From - t:F4}..{z.To - t:F4}")));
                    }
                    if (charts != null && tried <= 2) BinaryChart(Path.Combine(charts, $"binary-{(setting == 0 ? "star" : "companion")}-sets.png"), v, warmth, lon, colat, t - 0.6 * day, t + 0.8 * day, field);
                    lines.Add($"{(setting == 0 ? "the star" : "the companion")} sets (its share of the light {cycles[setting].Weight:P0}), the other {(other.InShadow ? "dark" : "lit")} {other.Held:F2} days: {before - 273.15:F1} °C to {after - 273.15:F1} °C, its own term {ownBefore:F1} K to {ownAfter:F1} K");
                }
                if (!found) wrong++;
            }
        }
        foreach (string l in lines) GD.Print($"  (binary: {l})");
        Check(tried == 8 && wrong == 0, $"cooling: on a staged binary a spot cools when either star sets ({wrong} of {tried} not)");
    }

    /// <summary>The proved worlds, and two staged binaries whose stars pass behind each other: spots with eclipses and polar seasons.</summary>
    List<(StarSystem View, double Habitable, int Asks)> Eclipsing(List<Proved> worlds)
    {
        var systems = worlds.Select(p => (p.View, p.Body.Spec.Sunlight.Habitable, Asks: 300)).ToList();
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(40).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star).Take(2))
            systems.Add((s.Staged(s.Bodies.Append(new Orbiter
            {
                Name = "a staged companion", Kind = OrbiterKind.Star, Parent = s.Star, Radius = s.Star.Radius, Orbit = s.Home.Orbit * 2.5,
                Period = s.Home.Period * 4.0, Phase0 = _dice.NextDouble(), Color = s.Star.Color,
            })), s.Home.Spec.Sunlight.Habitable, 1000));
        return systems;
    }

    /// <summary>
    /// Each star's term falls through every night of a spot and rises through every day, outside the polar seasons: each stretch a tenth of
    /// the spot's day or longer, after one as long. And it never jumps, polar seasons and eclipses among them: across every crossing of the
    /// day before, and a day on from each, it moves less than a hundredth of its bounds in a five-thousandth of a day. Within a long stretch
    /// a spot that has settled follows its goal, which moves with the season: that drift is measured and printed, not judged.
    /// </summary>
    void Onward(List<(StarSystem View, double Habitable, int Asks)> systems)
    {
        int nights = 0, litDays = 0, notCooled = 0, notWarmed = 0;
        double least = double.MaxValue;
        int asked = 0, uneven = 0, polar = 0, polarWrong = 0, wrong = 0, crossed = 0, jumps = 0;
        double worst = 0, polarWorst = 0, most = 0;
        string at = "";
        foreach (var (view, habitable, asks) in systems)
        {
            var warmth = new SpotWarmth(view, habitable, 0.0);
            for (int i = 0; i < asks; i++)
            {
                double lon = _dice.NextDouble() * Math.Tau, colat = Math.Acos(2.0 * _dice.NextDouble() - 1.0), t = 50.0 + _dice.NextDouble() * 400.0;
                SpotWarmth.Light[] now = warmth.LightAt(lon, colat, 0.0, t);
                for (int star = 0; star < now.Length; star++)
                {
                    SpotWarmth.Light l = now[star];
                    if (l.Locked) continue;
                    double Own(double moment) => SpotWarmth.Term(warmth.LightAt(lon, colat, 0.0, moment)[star], moment, 100.0, 100.0);
                    double share = l.LitShare(t), near = 1e-4 * Math.Min(l.Day, 1.0), later = t + 0.02 * l.Day;
                    if (l.Stretches.Count(z => !z.Lit && z.To > t - l.Day && z.From < t) > 2) uneven++;
                    foreach (SpotWarmth.Stretch z in l.Stretches.Where(z => z.From > t - l.Day && z.From < t))
                        foreach (double edge in new[] { z.From, z.From + l.Day })
                        {
                            double step = Math.Abs(Own(edge + near) - Own(edge - near));
                            crossed++;
                            if (step > 1.0) jumps++;
                            most = Math.Max(most, step);
                        }
                    int k = Array.FindIndex(l.Stretches, z => z.From <= t && z.To > t);
                    if (k >= 0 && k + 1 < l.Stretches.Length)
                    {
                        SpotWarmth.Stretch whole = l.Stretches[k], prior = l.Stretches[k + 1];
                        SpotWarmth.Light first = warmth.LightAt(lon, colat, 0.0, whole.From)[star], last = warmth.LightAt(lon, colat, 0.0, whole.To)[star];
                        double a = first.LitShare(whole.From), b = last.LitShare(whole.To);
                        if (k > 0 && Math.Min(whole.To - whole.From, prior.To - prior.From) >= 0.1 * l.Day && Math.Min(a, b) > SpotWarmth.PolarShare && Math.Max(a, b) < 1.0 - SpotWarmth.PolarShare)
                        {
                            double moved = SpotWarmth.Term(last, whole.To, 100.0, 100.0) - SpotWarmth.Term(first, whole.From, 100.0, 100.0);
                            if (whole.Lit) litDays++;
                            else nights++;
                            if (whole.Lit && !(moved > 0.0)) notWarmed++;
                            if (!whole.Lit && !(moved < 0.0)) notCooled++;
                            least = Math.Min(least, whole.Lit ? moved : -moved);
                        }
                    }
                    SpotWarmth.Light then = warmth.LightAt(lon, colat, 0.0, later)[star];
                    SpotWarmth.Stretch held = then.Stretches.First(z => z.From <= later && z.To > later);
                    if (held.From > t) continue; // the light changes between the two
                    bool lit = held.Lit;
                    double change = SpotWarmth.Term(then, later, 100.0, 100.0) - SpotWarmth.Term(l, t, 100.0, 100.0), back = lit ? -change : change;
                    // A polar season coming or going: its goals ease between the bounds and the balance, so the spot may ease back while lit
                    // or dark. Counted apart, never judged here.
                    double end = then.LitShare(later);
                    if (Math.Min(Math.Min(share, end), 1.0 - Math.Max(share, end)) < SpotWarmth.PolarShare)
                    {
                        polar++;
                        if (back > 1.0) polarWrong++;
                        polarWorst = Math.Max(polarWorst, back);
                        continue;
                    }
                    asked++;
                    if (back > 1.0) wrong++; // a hundredth of the bound
                    if (back > worst) (worst, at) = (back, $"; the worst {(lit ? "lit" : "dark")} since {t - held.From:F3} days of {l.Day:F3}, {share:P1} then {then.LitShare(later):P1} lit round it");
                }
            }
        }
        GD.Print($"  (in a polar season, its goals easing to or from the bounds: {polarWrong} of {polar} the other way by over a hundredth of the bound in a fiftieth of a day, the most {polarWorst:F2} K of 100)");
        GD.Print($"  (within a stretch, outside the polar seasons: {wrong} of {asked} the other way by over a hundredth of the bound in a fiftieth of a day, {uneven} with an eclipse in the day; the most {worst:F3} K of 100{at})");
        Check(nights > 500 && litDays > 500 && notCooled == 0 && notWarmed == 0, $"cooling: a spot ends every night colder than it began it and every day warmer, on every world and two binaries ({notCooled} of {nights} nights not, {notWarmed} of {litDays} days not; the least change {least:F1} K of 100)");
        Check(crossed > 1000 && jumps == 0, $"cooling: a spot's warmth never jumps, at a dawn, a set, an eclipse or the edge of a polar season ({jumps} of {crossed} crossings over a hundredth of the bound in a five-thousandth of a day; the most {most:F3} K of 100)");
    }

    /// <summary>
    /// How well the field stays the mean as days differ, measured and printed, not judged: airless spots outside the polar seasons through
    /// twenty of their days in a row, eclipses among them, and the single days of those. A day with an eclipse its neighbours have not is
    /// colder on its own; a moon turning so slowly that its seasons move within a few of its days is off by a degree or two over them.
    /// </summary>
    void Held(List<(StarSystem View, double Habitable, int Asks)> systems)
    {
        int tried = 0, off = 0, days = 0, daysOff = 0;
        double worst = 0, worstDay = 0;
        foreach (var (view, habitable, _) in systems)
        {
            var warmth = new SpotWarmth(view, habitable, 0.0);
            for (int i = 0; i < 40; i++)
            {
                double lon = _dice.NextDouble() * Math.Tau, colat = Math.Acos(2.0 * _dice.NextDouble() - 1.0), t = 50.0 + _dice.NextDouble() * 400.0;
                double up = 20.0 + 100.0 * _dice.NextDouble(), down = 20.0 + 100.0 * _dice.NextDouble();
                int stars = warmth.LightAt(lon, colat, 0.0, t).Length;
                for (int star = 0; star < stars; star++)
                {
                    double day = warmth.LightAt(lon, colat, 0.0, t)[star].Day;
                    if (warmth.LightAt(lon, colat, 0.0, t)[star].Locked) continue;
                    SpotWarmth.Light l = warmth.LightAt(lon, colat, 0.0, t, 20.0 * day)[star];
                    const int n = 200;
                    if (Enumerable.Range(0, 20 * 4 + 1).Select(k => l.LitShare(t + k * day / 4)).Any(f => f < 0.12 || f > 0.88)) continue;
                    double sum = 0;
                    for (int d = 0; d < 20; d++)
                    {
                        double through = Enumerable.Range(0, n).Average(k => SpotWarmth.Term(l, t + (d + (k + 0.5) / n) * day, up, down));
                        sum += through / 20.0;
                        days++;
                        if (Math.Abs(through) > 1.0) daysOff++;
                        worstDay = Math.Max(worstDay, Math.Abs(through));
                    }
                    tried++;
                    if (Math.Abs(sum) > 1.0) off++;
                    worst = Math.Max(worst, Math.Abs(sum));
                }
            }
        }
        GD.Print($"  (a single airless day of those twenty: {daysOff} of {days} over a degree off the field, the most {worstDay:F1} K, with bounds 20 to 120 K off it)");
        GD.Print($"  (through twenty days in a row, eclipses among them, airless: {off} of {tried} spots average over a degree off the field, the most {worst:F2} K)");
    }

    /// <summary>
    /// A cell of a world's map is read the same in any order of asking (its cycles kept for a stretch fixed by its key alone), and
    /// as a fresh search gives at the moment.
    /// </summary>
    void Pure(List<Proved> worlds)
    {
        int asked = 0, differ = 0;
        double worstOff = 0;
        foreach (Proved p in worlds.Take(4))
        {
            PlanetSpec spec = p.Body.Spec;
            var keys = Enumerable.Range(0, 24).Select(_ => ((long)_dice.Next(), _dice.NextDouble() * Math.Tau, Rad(40 + 100 * _dice.NextDouble()), 50.0 + _dice.NextDouble() * 400.0)).ToList();
            var first = new SpotWarmth(p.View, spec.Sunlight.Habitable, spec.Air.Thickness);
            var again = new SpotWarmth(p.View, spec.Sunlight.Habitable, spec.Air.Thickness);
            var answers = keys.Select(k => first.At(k.Item1, k.Item2, k.Item3, 0.0, k.Item4, 260.0)).ToList();
            foreach (int i in Enumerable.Range(0, keys.Count).OrderBy(_ => _dice.Next()))
            {
                var k = keys[i];
                again.At(k.Item1, k.Item2, k.Item3, 0.0, k.Item4 + 0.1, 260.0); // a later stretch asked first
                double now = again.At(k.Item1, k.Item2, k.Item3, 0.0, k.Item4, 260.0);
                asked++;
                if (now != answers[i]) differ++;
                worstOff = Math.Max(worstOff, Math.Abs(now - first.Swing(k.Item2, k.Item3, 0.0, k.Item4, 260.0)));
            }
        }
        Check(asked > 0 && differ == 0 && worstOff < 0.1, $"cooling: a cell's swing is the same whatever was asked before and in any order, and a fresh search's at the moment ({differ} of {asked} differed; within {worstOff:F3} K of the fresh one)");
    }

    /// <summary>
    /// What the swing costs at the game's own rate, on the run's world: how many times a tick it is read (the suit, structures' rooms,
    /// places' rooms) over 10 s of play, and what a read costs when its cell's cycles are held and when they are found; then a heavy rate,
    /// a hundred cells read every tick through a whole day of the clock, its mean and worst tick.
    /// </summary>
    IEnumerable<int> WarmthCost(SurfaceZone zone)
    {
        SpotWarmth w = zone.Warmth;
        long asked = w.Asked, found = w.Found, mostFound = 0;
        const int ticks = 600;
        for (int i = 0; i < ticks; i++)
        {
            long before = w.Found;
            yield return 0;
            mostFound = Math.Max(mostFound, w.Found - before);
        }
        // Finds a tick: as measured, or at least each cell read once a stretch (10 s of play can fall inside one).
        double perTick = (w.Asked - asked) / (double)ticks, tick = 1.0 / (zone.Seen.DayMinutes * 60.0 * 60.0);
        double foundPerTick = Math.Max((w.Found - found) / (double)ticks, perTick * tick / SpotWarmth.StretchDays);
        // A read's cost held and found, on fresh cells of this world.
        var fresh = new SpotWarmth(zone.Seen, zone.Planet.Spec.Sunlight.Habitable, zone.Planet.Spec.Air.Thickness);
        var twice = new SpotWarmth(zone.Seen, zone.Planet.Spec.Sunlight.Habitable, zone.Planet.Spec.Air.Thickness);
        var clock = new Stopwatch();
        var finds = new List<double>();
        var holds = new List<double>();
        double days = zone.Days;
        (double Ms, double Lon, double Colat) slowest = default;
        for (int i = 0; i < 200; i++)
        {
            double lon = _dice.NextDouble() * Math.Tau, colat = Math.Acos(2.0 * _dice.NextDouble() - 1.0);
            // The find's own cost: the less of two at the same spot, so the machine's other work (other runs) is not counted as its.
            clock.Restart();
            fresh.At(i, lon, colat, 0.0, days, 260.0);
            double once = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            twice.LightAt(lon, colat, 0.0, days);
            finds.Add(Math.Min(once, clock.Elapsed.TotalMilliseconds));
            if (finds[^1] > slowest.Ms) slowest = (finds[^1], lon, colat);
            clock.Restart();
            fresh.At(i, lon, colat, 0.0, days + 1e-6, 260.0);
            holds.Add(clock.Elapsed.TotalMilliseconds);
        }
        finds.Sort();
        clock.Restart();
        new SpotWarmth(zone.Seen, zone.Planet.Spec.Sunlight.Habitable, zone.Planet.Spec.Air.Thickness).LightAt(slowest.Lon, slowest.Colat, 0.0, days);
        GD.Print($"  (the slowest find, at {90 - Deg(slowest.Colat):F0}°: {slowest.Ms:F2} ms, again {clock.Elapsed.TotalMilliseconds:F2} ms; the median {finds[finds.Count / 2] * 1000:F0} µs, the 99th in a hundred {finds[(int)(finds.Count * 0.99)] * 1000:F0} µs)");
        double find = finds.Average(), hold = holds.Average(), mean = perTick * hold + foundPerTick * find, worst = Math.Max(mostFound, 1) * finds[(int)(finds.Count * 0.99)] + perTick * hold;
        // The heavy rate: a hundred cells a tick (a crowd of places' rooms and structures), every tick of a day at 60 a second.
        var heavy = new SpotWarmth(zone.Seen, zone.Planet.Spec.Sunlight.Habitable, zone.Planet.Spec.Air.Thickness);
        var cells = Enumerable.Range(0, 100).Select(i => (Key: 1000L + i, Lon: _dice.NextDouble() * Math.Tau, Colat: Rad(30 + 120 * _dice.NextDouble()))).ToList();
        double step = 1.0 / (zone.Seen.DayMinutes * 60.0 * 60.0), heavyWorst = 0, heavySum = 0;
        int heavyTicks = (int)Math.Round(1.0 / step);
        double coldStart = 0;
        long worstFinds = 0, mostFinds = 0;
        var spent = new List<double>(heavyTicks);
        bool whole = true;
        for (int k = 0; k < heavyTicks; k++)
        {
            long before = heavy.Found, start = Stopwatch.GetTimestamp();
            foreach (var cell in cells) heavy.At(cell.Key, cell.Lon, cell.Colat, 0.0, days + k * step, 260.0);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (k == 0) { coldStart = ms; continue; } // every cell new at once: a world arriving, measured on its own
            if (heavySum > 20000.0) { whole = false; break; } // past 20 s: too dear, and the run must end
            heavySum += ms;
            spent.Add(ms);
            if (ms > heavyWorst) (heavyWorst, worstFinds) = (ms, heavy.Found - before);
            mostFinds = Math.Max(mostFinds, heavy.Found - before);
        }
        string machine = MinSpec.On ? "min-spec stand-in, " + MinSpec.Report : "this machine";
        GD.Print($"  (warmth on {_game.World}: read {perTick:F1} times a tick, its cycles found {foundPerTick:F3} times a tick, at most {mostFound} in one; a read {hold * 1000:F1} µs held, {find * 1000:F0} µs found (worst {finds[^1] * 1000:F0}); {machine})");
        Check(perTick > 0 && mean <= 0.5 && worst <= 4.0,
            $"cooling: at the game's own rate the swing costs {mean * 1000:F1} µs a tick on average and {worst:F2} ms in a tick finding a cell's light at the 99th find in a hundred ({perTick:F1} reads a tick, {foundPerTick:F3} finds; {machine}), within a 16.7 ms frame");
        spent.Sort();
        double rare = spent[(int)(spent.Count * 0.999)], finding = mostFinds * finds[(int)(finds.Count * 0.99)] + cells.Count * hold;
        Check(whole && rare <= 4.0 && finding <= 4.0 && heavySum / spent.Count <= 0.5,
            $"cooling: at a heavy rate, 100 cells every tick through a whole day ({spent.Count} ticks{(whole ? "" : ", cut at 20 s")}), it costs {heavySum / spent.Count * 1000:F0} µs a tick on average, {rare:F2} ms in the worst thousandth, and a tick finding the most ({mostFinds}) at the 99th find in a hundred {finding:F2} ms, within a quarter of a 16.7 ms frame ({machine})");
        GD.Print($"  (the heavy rate's first tick, all 100 cells new at once: {coldStart:F1} ms; the worst tick after it {heavyWorst:F2} ms, finding {worstFinds} cells' light; at most {mostFinds} found in a tick)");
    }

    // ---- Charts ------------------------------------------------------------------------------------------------------

    /// <summary>A binary's spot as a chart: lit by both plain, by one a blue shade, by neither deep blue; the field a grey line.</summary>
    void BinaryChart(string path, StarSystem v, SpotWarmth warmth, double lon, double colat, double from, double to, double field)
    {
        const int w = 720, h = 200;
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgb8);
        image.Fill(new Color(0.08f, 0.08f, 0.09f));
        D3 way = FrameUp(lon, colat);
        var series = Enumerable.Range(0, w).Select(x => field + warmth.Swing(lon, colat, 0.0, from + (to - from) * x / (w - 1), field)).ToList();
        double lo = Math.Min(series.Min(), field) - 0.5, hi = Math.Max(series.Max(), field) + 0.5, grid = GridK(hi - lo);
        int Y(double k) => h - 6 - (int)Math.Round((k - lo) / (hi - lo) * (h - 12));
        for (int x = 0; x < w; x++)
        {
            int dark = Look(v, way, 0, from + (to - from) * x / (w - 1)).Count(l => l.InShadow);
            if (dark > 0)
                for (int y = 0; y < h; y++) image.SetPixel(x, y, dark == 1 ? new Color(0.13f, 0.16f, 0.26f) : new Color(0.08f, 0.1f, 0.3f));
        }
        for (double g = Math.Ceiling(lo / grid) * grid; g <= hi; g += grid)
            for (int x = 0; x < w; x += 3) image.SetPixel(x, Math.Clamp(Y(g), 0, h - 1), new Color(0.3f, 0.3f, 0.3f));
        for (int x = 0; x < w; x++) image.SetPixel(x, Math.Clamp(Y(field), 0, h - 1), new Color(0.6f, 0.6f, 0.6f));
        int last = Y(series[0]);
        for (int x = 0; x < w; x++)
        {
            int y = Y(series[x]);
            for (int yy = Math.Min(last, y); yy <= Math.Max(last, y); yy++) image.SetPixel(x, Math.Clamp(yy, 0, h - 1), new Color(1f, 1f, 1f));
            last = y;
        }
        GD.Print($"    (chart {Path.GetFileName(path)}: {lo - 273.15:F1} to {hi - 273.15:F1} °C, grid every {grid} K, field {field - 273.15:F1} °C)");
        image.SavePng(path);
    }

    /// <summary>The grid's step for a panel's range, K: 1, 2, 5, 10, 20 or 50.</summary>
    static double GridK(double range) => new[] { 1.0, 2.0, 5.0, 10.0, 20.0, 50.0 }.FirstOrDefault(s => range / s <= 8.0, 100.0);

    /// <summary>
    /// A day as a chart: one panel per air, from late in a day through its night and the next day, the shadow's moments shaded, the field a
    /// grey line, grid lines every <see cref="GridK"/> of the panel's range; each panel scaled to its own swing.
    /// </summary>
    void Chart(string path, List<(Read Read, Cycle Cycle, StarSystem View)> panels, double lon, double colat)
    {
        const int w = 720, panel = 150, n = 360;
        var image = Image.CreateEmpty(w, panel * panels.Count, false, Image.Format.Rgb8);
        image.Fill(new Color(0.08f, 0.08f, 0.09f));
        for (int r = 0; r < panels.Count; r++)
        {
            var (read, c, v) = panels[r];
            double length = c.Day, from = c.Dawn + 0.4 * length, to = c.Dawn + 1.8 * length;
            var series = Enumerable.Range(0, n).Select(i => read.At(lon, colat, from + (to - from) * i / (n - 1))).ToList();
            double lo = Math.Min(series.Min(), read.FieldK) - 0.5, hi = Math.Max(series.Max(), read.FieldK) + 0.5, grid = GridK(hi - lo);
            int top = r * panel;
            int Y(double k) => top + panel - 6 - (int)Math.Round((k - lo) / (hi - lo) * (panel - 12));
            for (int x = 0; x < w; x++)
            {
                double t = from + (to - from) * x / (w - 1);
                if (Look(v, FrameUp(lon, colat), 0, t)[0].InShadow)
                    for (int y = top; y < top + panel; y++) image.SetPixel(x, y, new Color(0.13f, 0.14f, 0.2f));
            }
            for (double g = Math.Ceiling(lo / grid) * grid; g <= hi; g += grid)
                for (int x = 0; x < w; x += 3) image.SetPixel(x, Math.Clamp(Y(g), top, top + panel - 1), new Color(0.3f, 0.3f, 0.3f));
            for (int x = 0; x < w; x++) image.SetPixel(x, Math.Clamp(Y(read.FieldK), top, top + panel - 1), new Color(0.6f, 0.6f, 0.6f));
            Color line = r switch { 0 => new Color(1f, 1f, 1f), 1 => new Color(1f, 0.35f, 0.25f), 2 => new Color(1f, 0.7f, 0.2f), 3 => new Color(0.4f, 0.9f, 0.4f), _ => new Color(0.4f, 0.6f, 1f) };
            int last = Y(series[0]);
            for (int x = 0; x < w; x++)
            {
                int y = Y(series[x * (n - 1) / (w - 1)]);
                for (int yy = Math.Min(last, y); yy <= Math.Max(last, y); yy++) image.SetPixel(x, Math.Clamp(yy, top, top + panel - 1), line);
                last = y;
            }
            for (int x = 0; x < w; x++) image.SetPixel(x, top, new Color(0.5f, 0.5f, 0.5f));
            GD.Print($"    (chart {Path.GetFileName(path)} panel {r + 1}, {read.Name}: {lo - 273.15:F1} to {hi - 273.15:F1} °C, grid every {grid} K, field {read.FieldK - 273.15:F1} °C)");
        }
        image.SavePng(path);
    }
}
