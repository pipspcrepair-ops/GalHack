using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using Starlight = PlanetSurface.Skies.StarSystem.Starlight;

namespace Slice.Tests;

/// <summary>
/// Night is the world's own shadow (T7.35 slice 1): the one lookup of each star's light at a spot (<see cref="StarSystem.StarlightAt"/>),
/// proved by numbers on fresh worlds of the run's systems, 16, 32 and 64 km, with air and airless, and on staged ones (a slow and a fast
/// spinner, a world locked to its star, a binary). The world is a sphere at its true size seen from the spot's height, so the terminator
/// lies a quarter turn from the point under the star and a peak keeps the sun acos(R / (R + h)) longer than its valley; the share in
/// sight matches rays cast across the disc, at twilight and in eclipses; how long a spot has been dark or lit matches a fine scan of its
/// own sun path. The map-point adapter (<see cref="SurfaceZone.StarlightAt"/>) gives every wrapped copy of a point the same answer.
/// </summary>
public partial class HorizonTest
{
    readonly Random _dice = Rolls.From(WorldChoice.Tested.Seed ^ 0x5AAD0u);
    readonly List<Starlight> _light = new();

    /// <summary>A world to prove on: the system seen from it, and what it is.</summary>
    sealed record Proved(StarSystem Origin, StarSystem View, Orbiter Body)
    {
        public override string ToString() => $"{Body.Spec.Archetype.ToString().ToLowerInvariant()} {Body.Spec.WidthKm} km {(Body.Spec.Airless ? "airless" : "with air")}";
    }

    static double Deg(double r) => r * 180.0 / Math.PI;
    static double Rad(double d) => d * Math.PI / 180.0;

    /// <summary>The star's way from the world's centre, in its globe's frame.</summary>
    static D3 SunFrom(StarSystem v, Orbiter star, double t) => v.Orient(t).ToGlobe((v.Position(star, t) - v.Position(v.Home, t)).Normalized);

    /// <summary>A way from the centre in the globe's frame as a longitude and colatitude (<see cref="StarSystem.FrameAt"/>'s up).</summary>
    static (double Lon, double Colat) Place(D3 way) => (Math.Atan2(way.X, way.Z), Math.Acos(Math.Clamp(way.Y, -1.0, 1.0)));

    /// <summary>A spot over a way from the centre, in the system's frame.</summary>
    static D3 Spot(StarSystem v, D3 way, double h, double t) => v.Position(v.Home, t) + v.Orient(t).ToSystem(way * (v.Home.Radius + Math.Max(h, StarSystem.LeastHeight)));

    List<Starlight> Look(StarSystem v, D3 way, double h, double t)
    {
        var (lon, colat) = Place(way);
        v.StarlightAt(lon, colat, h, t, _light);
        return _light;
    }

    static D3 Perpendicular(D3 s, Random dice)
    {
        var r = new D3(dice.NextDouble() - 0.5, dice.NextDouble() - 0.5, dice.NextDouble() - 0.5);
        return (r - s * r.Dot(s)).Normalized;
    }

    /// <summary>A spot's own day for a star, from the test's side: the star's turn round the axis in the globe's frame.</summary>
    static double DayOf(StarSystem v, Orbiter star, double t)
    {
        double Az(double at) { D3 s = SunFrom(v, star, at); return Math.Atan2(s.X, s.Z); }
        double turned = Az(t + 1e-3) - Az(t);
        turned -= Math.Tau * Math.Round(turned / Math.Tau);
        return Math.Tau / Math.Abs(turned / 1e-3);
    }

    /// <summary>
    /// The share of a star's disc in sight from a point, by rays: <paramref name="n"/> points spread evenly over the disc, each hidden if
    /// its ray meets any body's sphere (the world's own among them) short of the star.
    /// </summary>
    static double Rays(StarSystem v, Orbiter star, double t, D3 at, int n, Random dice)
    {
        D3 toStar = v.Position(star, t) - at;
        double far = toStar.Length, sun = Math.Asin(star.Radius / far);
        D3 s = toStar * (1.0 / far), e1 = Perpendicular(s, dice), e2 = s.Cross(e1);
        var spheres = v.Bodies.Where(b => !ReferenceEquals(b, star) && b.Kind != OrbiterKind.Belt && b.Radius > 0.0).Select(b => (C: v.Position(b, t) - at, b.Radius)).ToList();
        int seen = 0;
        for (int i = 0; i < n; i++)
        {
            double r = sun * Math.Sqrt(dice.NextDouble()), a = dice.NextDouble() * Math.Tau;
            D3 d = s * Math.Cos(r) + (e1 * Math.Cos(a) + e2 * Math.Sin(a)) * Math.Sin(r);
            bool hidden = false;
            foreach (var (c, radius) in spheres)
            {
                double along = c.Dot(d);
                if (along <= 0.0 || along >= far) continue;
                if (c.Dot(c) - along * along <= radius * radius) { hidden = true; break; }
            }
            if (!hidden) seen++;
        }
        return seen / (double)n;
    }

    /// <summary>When a spot last changed, by a fine scan of its sun path back from <paramref name="t"/>: days since, or NaN past the reach.</summary>
    static double Scanned(StarSystem v, Orbiter star, D3 way, double h, double t, double step, double reach)
    {
        bool lit = v.Shine(star, t, Spot(v, way, h, t)) > 0.0;
        for (double back = step; back <= reach; back += step)
            if (v.Shine(star, t - back, Spot(v, way, h, t - back)) > 0.0 != lit) return back - 0.5 * step;
        return double.NaN;
    }

    /// <summary>Fresh worlds of the run's own systems: up to two each of 16, 32 and 64 km, with air and airless.</summary>
    List<Proved> Worlds()
    {
        var found = new List<Proved>();
        var groups = new Dictionary<(int, bool), int>();
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(300))
        {
            StarSystem s = Starts.SystemOf(w);
            foreach (Orbiter b in s.Bodies.Where(b => b.Spec is { WidthKm: 16 or 32 or 64 }))
            {
                var key = (b.Spec.WidthKm, b.Spec.Airless);
                if (groups.GetValueOrDefault(key) >= 2) continue;
                groups[key] = groups.GetValueOrDefault(key) + 1;
                found.Add(new Proved(s, s.SeenFrom(b), b));
            }
            if (groups.Count >= 5 && groups.Values.All(c => c >= 2)) break;
        }
        return found;
    }

    void Shadows()
    {
        GD.Print("-- night is the world's own shadow (T7.35) --");
        List<Proved> worlds = Worlds();
        GD.Print($"  (worlds: {string.Join("; ", worlds)})");
        Check(worlds.Any(p => p.Body.Spec.Airless) && worlds.Any(p => !p.Body.Spec.Airless) && new[] { 16, 32, 64 }.All(w => worlds.Any(p => p.Body.Spec.WidthKm == w)),
            $"shadow: fresh worlds of every size, with air and airless, to prove on ({worlds.Count}: {string.Join(", ", worlds.GroupBy(p => (p.Body.Spec.WidthKm, p.Body.Spec.Airless)).Select(g => $"{g.Key.WidthKm} km {(g.Key.Airless ? "airless" : "air")} x{g.Count()}"))})");
        Terminator(worlds);
        Eclipses(worlds);
        Nights(worlds);
        Spinners(worlds);
        PolarNights();
        Locked();
        Binary();
        Cost(worlds);
        Cooling(worlds);
    }

    // ---- The world's sphere at its true size ---------------------------------------------------------------------------

    /// <summary>
    /// Along a great circle from the point under the star at a moment: where the share is half (the terminator) and where it reaches 0
    /// (the last light) at 0, 100 and 1,060 m; the last light's lead over the valley's against acos(R / (R + h)); a valley dark under a
    /// peak still lit; and at twilight the share against rays.
    /// </summary>
    void Terminator(List<Proved> worlds)
    {
        double worstTerminator = 0, worstDip = 0, worstRays = 0, worstDisc = 0;
        int valleys = 0, wrongValleys = 0, twilights = 0, clear = 0;
        var lines = new List<string>();
        foreach (Proved p in worlds)
        {
            StarSystem v = p.View;
            double R = v.Home.Radius;
            for (int roll = 0; roll < 20; roll++)
            {
                double t = 50.0 + _dice.NextDouble() * 400.0;
                D3 s = SunFrom(v, v.Star, t), e = Perpendicular(s, _dice);
                D3 Way(double theta) => s * Math.Cos(theta) + e * Math.Sin(theta);
                // Nothing else in the way along the band: the world's own shadow alone.
                if (Enumerable.Range(0, 13).Any(i => v.EclipseAt(t, Spot(v, Way(Rad(75 + 5 * i)), 1060, t), v.Home).Covered > 0.0)) continue;
                clear++;
                double Share(double theta, double h) => v.Shine(v.Star, t, Spot(v, Way(theta), h, t));
                double Edge(double h, double target)
                {
                    double lo = Rad(30), hi = Rad(179);
                    for (int i = 0; i < 60; i++) { double mid = 0.5 * (lo + hi); if (Share(mid, h) > target) lo = mid; else hi = mid; }
                    return 0.5 * (lo + hi);
                }
                double disc = Math.Asin(v.Star.Radius / (v.Position(v.Star, t) - v.Position(v.Home, t)).Length);
                double Dip(double h) => Math.Acos(R / (R + Math.Max(h, StarSystem.LeastHeight)));
                double half = Edge(0, 0.5), last = Edge(0, 0.0);
                worstTerminator = Math.Max(worstTerminator, Math.Abs(half - Math.PI / 2) - Dip(0) - disc);
                string line = $"{p}: the terminator {Deg(half):F2}° from the point under the star (disc {Deg(disc):F2}°)";
                foreach (double h in new[] { 100.0, 1060.0 })
                {
                    double lead = Edge(h, 0.0) - last, want = Dip(h) - Dip(0);
                    worstDip = Math.Max(worstDip, Math.Abs(lead - want));
                    line += $", {h:F0} m keeps it {Deg(lead):F1}° longer (acos {Deg(Math.Acos(R / (R + h))):F1}°)";
                }
                lines.Add(line);
                // A valley just dark under a peak still lit, the same moment and place.
                D3 between = Way(last + 0.5 * (Edge(1060, 0.0) - last));
                bool valleyDark = Look(v, between, 0, t)[0].InShadow, peakLit = !Look(v, between, 1060, t)[0].InShadow;
                valleys++;
                if (!valleyDark || !peakLit) wrongValleys++;
                // Twilight against rays.
                for (int i = 0; i < 3; i++)
                {
                    D3 way = Way(half + (2.0 * _dice.NextDouble() - 1.0) * disc);
                    D3 at = Spot(v, way, 0, t);
                    double off = Math.Abs(Look(v, way, 0, t)[0].Share - Rays(v, v.Star, t, at, 20000, _dice));
                    if (off > worstRays) (worstRays, worstDisc) = (off, disc);
                    twilights++;
                }
                break;
            }
        }
        foreach (string l in lines) GD.Print($"  ({l})");
        Check(clear == worlds.Count && worstTerminator <= Rad(0.02),
            $"shadow: on all {clear} of {worlds.Count} worlds at their true size the terminator lies a quarter turn from the point under the star, give or take the disc and the height (worst {Deg(worstTerminator):F3}° past that)");
        Check(clear == worlds.Count && worstDip <= Rad(0.01),
            $"shadow: a peak keeps the sun acos(R / (R + h)) of its travel after its valley, at 100 m and 1,060 m on every world (worst {Deg(worstDip):F4}° off)");
        Check(valleys == worlds.Count && wrongValleys == 0, $"shadow: a valley goes dark under a peak still lit, the same moment and place ({wrongValleys} of {valleys} not)");
        // Measured, not judged here: the overlap (StarSystem.Covered) is the small-angle one, so a big disc's twilight share is off.
        GD.Print($"  (twilight against rays at {twilights} spots: worst {worstRays:F4} off, with a disc {Deg(worstDisc):F2}° in radius)");
    }

    // ---- Eclipses ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Under the star (the world hiding none of it), the share is EclipseAt's with the world excepted: at fresh moments and in eclipses
    /// found on the systems' own clocks, where it dims by the covered share, which rays cast across the disc confirm.
    /// </summary>
    void Eclipses(List<Proved> worlds)
    {
        double worstSame = 0, worstRays = 0;
        int same = 0;
        foreach (Proved p in worlds)
            for (int i = 0; i < 40; i++)
            {
                StarSystem v = p.View;
                double t = _dice.NextDouble() * 400.0;
                D3 s = SunFrom(v, v.Star, t), way = (s * Math.Cos(Rad(80) * _dice.NextDouble()) + Perpendicular(s, _dice) * Math.Sin(Rad(80) * _dice.NextDouble())).Normalized;
                double h = _dice.NextDouble() * 1060.0;
                worstSame = Math.Max(worstSame, Math.Abs(Look(v, way, h, t)[0].Share - (1.0 - v.EclipseAt(t, Spot(v, way, h, t), v.Home).Covered)));
                same++;
            }
        // Eclipses: the systems' worlds most likely to see one first (a giant's moons), scanned under the star.
        var found = new List<(Proved P, double T, double Covered)>();
        var candidates = worlds.Concat(WorldChoice.Tested.Rerolls().Take(60).Select(Starts.SystemOf)
            .SelectMany(s => s.Bodies.Where(b => b.Spec != null).Select(b => new Proved(s, s.SeenFrom(b), b))))
            .OrderBy(p => p.Body.Parent.Kind == OrbiterKind.GasGiant ? 0 : 1);
        foreach (Proved p in candidates)
        {
            if (found.Count >= 4) break;
            StarSystem v = p.View;
            double start = _dice.NextDouble() * 400.0;
            for (double t = start; t < start + 40.0; t += 0.002)
            {
                D3 way = SunFrom(v, v.Star, t);
                double covered = v.EclipseAt(t, Spot(v, way, 0, t), v.Home).Covered;
                if (covered < 0.05) continue;
                found.Add((p, t, covered));
                break;
            }
        }
        var lines = new List<string>();
        double worstDim = 0;
        foreach (var (p, t, covered) in found)
        {
            StarSystem v = p.View;
            D3 way = SunFrom(v, v.Star, t);
            Starlight l = Look(v, way, 0, t)[0];
            worstDim = Math.Max(worstDim, Math.Abs(l.Share - (1.0 - covered)));
            double rays = Rays(v, v.Star, t, Spot(v, way, 0, t), 20000, _dice);
            worstRays = Math.Max(worstRays, Math.Abs(l.Share - rays));
            lines.Add($"{p}, day {t:F3}: {covered:P1} covered by {v.EclipseAt(t, Spot(v, way, 0, t), v.Home).By?.Name}, the share {l.Share:F4}, rays {rays:F4}");
        }
        foreach (string l in lines) GD.Print($"  (eclipse: {l})");
        Check(same > 0 && worstSame <= 1e-12 && found.Count >= 2 && worstDim <= 1e-12,
            $"shadow: where the world doesn't hide the star the share is EclipseAt's, at {same} fresh spots and in {found.Count} eclipses, dimmed by the covered share (worst {Math.Max(worstSame, worstDim):E1} off)");
        GD.Print($"  (eclipses against rays: worst {worstRays:F4} off)");
    }

    // ---- Time in shadow ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Through a night and the day after, at two spots on each world: how long the spot has been dark grows with the clock, resets at
    /// dawn and gives way to how long it has been lit; every answer matches a fine scan of the spot's own sun path.
    /// </summary>
    void Nights(List<Proved> worlds)
    {
        int samples = 0, slopeOff = 0, notReset = 0, scanOff = 0, nights = 0;
        double worstScan = 0;
        var lines = new List<string>();
        foreach (Proved p in worlds)
            for (int spot = 0; spot < 2; spot++)
            {
                StarSystem v = p.View;
                double t = 50.0 + _dice.NextDouble() * 400.0, day = DayOf(v, v.Star, t);
                D3 way = FrameUp(_dice.NextDouble() * Math.Tau, Rad(50 + 80 * _dice.NextDouble()));
                double h = _dice.NextDouble() < 0.5 ? 0.0 : _dice.NextDouble() * 1060.0;
                // Into the night.
                int k = 0;
                for (; k < 400 && !Look(v, way, h, t)[0].InShadow; k++) t += day / 100.0;
                if (k == 400) { slopeOff++; continue; }
                nights++;
                double step = day / 40.0, since = double.NaN, darkest = 0;
                bool wasDark = true;
                for (int i = 0; i < 48; i++, t += step)
                {
                    Starlight l = Look(v, way, h, t)[0];
                    samples++;
                    // A day shorter than a step resets it between two moments, where the fine scan finds it too.
                    if (l.InShadow && wasDark && !double.IsNaN(since) && Math.Abs(l.Dark - since - step) > 1e-4 * day)
                    {
                        double scan = Scanned(v, v.Star, way, h, t, day / 2000.0, 2.0 * day);
                        GD.Print($"  ({p} at {h:F0} m: dark {since:F5} days, then {l.Dark:F5} a step of {step:F5} on; the scan {scan:F5})");
                        if (!(l.Dark < step && Math.Abs(scan - l.Dark) <= day / 1000.0)) slopeOff++;
                    }
                    if (!l.InShadow && wasDark && l.Lit > step + 1e-6) notReset++;
                    if (l.InShadow) darkest = Math.Max(darkest, l.Dark);
                    since = l.InShadow ? l.Dark : l.Lit;
                    wasDark = l.InShadow;
                    if (i % 6 != 3) continue;
                    double scanned = Scanned(v, v.Star, way, h, t, day / 2000.0, 2.0 * day);
                    double err = double.IsNaN(scanned) ? (l.Longer ? 0 : day) : Math.Abs(scanned - l.Held);
                    worstScan = Math.Max(worstScan, err);
                    if (err > day / 1000.0) scanOff++;
                }
                lines.Add($"{p} at {h:F0} m: a {day:F3} day day, dark up to {darkest:F3} days");
            }
        foreach (string l in lines.Take(6)) GD.Print($"  ({l})");
        Check(nights == worlds.Count * 2 && slopeOff == 0 && notReset == 0,
            $"shadow: through {nights} nights the time in the shadow grows with the clock and resets at dawn ({samples} moments; {slopeOff} off the clock, {notReset} not reset)");
        Check(nights > 0 && scanOff == 0, $"shadow: how long a spot has been dark or lit matches a fine scan of its own sun path (worst {worstScan:E2} days off, {scanOff} over a thousandth of its day)");
    }

    static D3 FrameUp(double lon, double colat) => StarSystem.FrameAt(lon, colat).Up;

    /// <summary>The system with one body swapped for another, seen from the new one.</summary>
    static StarSystem Swapped(StarSystem origin, Orbiter was, Orbiter now) => origin.Staged(origin.Bodies.Select(b => ReferenceEquals(b, was) ? now : b)).SeenFrom(now);

    /// <summary>The same world staged slow and fast: at the same place relative to the star, local midnight, the slow one has been dark longer.</summary>
    void Spinners(List<Proved> worlds)
    {
        int tried = 0, wrong = 0;
        var lines = new List<string>();
        foreach (Proved p in worlds.Where(p => p.Body.Parent.Kind == OrbiterKind.Star))
        {
            double length = p.Body.DayLength;
            StarSystem fast = Swapped(p.Origin, p.Body, p.Body with { DayLength = length * 0.5 }), slow = Swapped(p.Origin, p.Body, p.Body with { DayLength = length * 3.0 });
            double t = 50.0 + _dice.NextDouble() * 400.0;
            Starlight f = Look(fast, SunFrom(fast, fast.Star, t) * -1.0, 0, t)[0], s = Look(slow, SunFrom(slow, slow.Star, t) * -1.0, 0, t)[0];
            tried++;
            if (!f.InShadow || !s.InShadow || f.Longer || s.Longer || s.Dark <= 1.5 * f.Dark) wrong++;
            lines.Add($"{p}: at midnight dark {f.Dark:F3} days spinning in {length * 0.5:F2}, {s.Dark:F3} in {length * 3:F2}");
        }
        foreach (string l in lines.Take(4)) GD.Print($"  ({l})");
        Check(tried >= 2 && wrong == 0, $"shadow: at local midnight a slow spinner has been dark longer than a fast one at the same place ({wrong} of {tried} not)");
    }

    /// <summary>On tilted worlds at the solstice: the summer pole lit through whole days, the winter pole dark through them.</summary>
    void PolarNights()
    {
        int tried = 0, wrong = 0;
        var lines = new List<string>();
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(80).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star && s.Tilt >= Rad(12)))
        {
            if (tried >= 3) break;
            double year = s.Home.Period, start = _dice.NextDouble() * 400.0, solstice = start, most = 0;
            for (double t = start; t < start + year; t += year / 720.0)
                if (Math.Abs(SunFrom(s, s.Star, t).Y) is var y && y > most) (most, solstice) = (y, t);
            bool north = SunFrom(s, s.Star, solstice).Y > 0;
            double day = DayOf(s, s.Star, solstice);
            Starlight summer = Look(s, FrameUp(0, north ? Rad(0.5) : Rad(179.5)), 0, solstice)[0];
            Starlight winter = Look(s, FrameUp(0, north ? Rad(179.5) : Rad(0.5)), 0, solstice)[0];
            tried++;
            if (summer.InShadow || !(summer.Longer || summer.Lit > day) || !winter.InShadow || !(winter.Longer || winter.Dark > day)) wrong++;
            lines.Add($"tilt {Deg(s.Tilt):F0}°, a {year:F1} day year: the summer pole lit {summer.Lit:F2} days{(summer.Longer ? " or more" : "")}, the winter pole dark {winter.Dark:F2}{(winter.Longer ? " or more" : "")} (a {day:F2} day day)");
        }
        foreach (string l in lines) GD.Print($"  (polar: {l})");
        Check(tried == 3 && wrong == 0, $"shadow: on {tried} tilted worlds at the solstice one pole has polar day and the other polar night, each through a whole day or more ({wrong} not)");
    }

    /// <summary>A world staged locked to its star: its night face has never been lit, its day face never dark.</summary>
    void Locked()
    {
        int tried = 0, wrong = 0;
        double worstDrift = 0;
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(40).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star))
        {
            if (tried >= 2) break;
            Orbiter home = s.Home, locked = home with { DayLength = -home.Period, Axis = new D3(0, 1, 0) }; // its orbit runs the other way to the spin (Turned)
            StarSystem v = Swapped(s, home, locked);
            double t = _dice.NextDouble() * 400.0;
            D3 noon = SunFrom(v, v.Star, t);
            worstDrift = Math.Max(worstDrift, Math.Acos(Math.Clamp(noon.Dot(SunFrom(v, v.Star, t + home.Period / 4)), -1.0, 1.0)));
            // Past the terminator by the disc, the dip and 2° more: the whole disc always under the horizon there.
            double past = Math.PI / 2 + Math.Asin(v.Star.Radius / (v.Position(v.Star, t) - v.Position(v.Home, t)).Length) + Math.Acos(home.Radius / (home.Radius + StarSystem.LeastHeight)) + Rad(2);
            Starlight night = Look(v, noon * -1.0, 0, t)[0], edge = Look(v, (noon * Math.Cos(past) + Perpendicular(noon, _dice) * Math.Sin(past)).Normalized, 0, t)[0], day = Look(v, noon, 0, t)[0];
            tried++;
            if (!night.InShadow || !night.Never || !edge.InShadow || !edge.Never || day.InShadow) wrong++;
            GD.Print($"  (locked: the night face dark {night.Dark}, {Deg(past):F1}° out dark {edge.Dark}, under the star lit {day.Lit}; the sun drifts {Deg(worstDrift):F3}° in a quarter year)");
        }
        Check(tried == 2 && wrong == 0 && worstDrift < Rad(0.5), $"shadow: a world locked to its star: its night face has never been lit, the whole disc past the terminator too, and under the star it is lit ({wrong} of {tried} not; the sun stood within {Deg(worstDrift):F3}°)");
    }

    /// <summary>A binary staged with a companion star: a spot lit by one and in the other's shadow, each star's time its own.</summary>
    void Binary()
    {
        int tried = 0, wrong = 0;
        double worstScan = 0;
        foreach (StarSystem s in WorldChoice.Tested.Rerolls().Take(40).Select(Starts.SystemOf).Where(s => s.Home.Parent == s.Star))
        {
            if (tried >= 4) break;
            var companion = new Orbiter
            {
                Name = "a staged companion", Kind = OrbiterKind.Star, Parent = s.Star, Radius = s.Star.Radius * 0.6, Orbit = s.Home.Orbit * 4.0,
                Period = s.Home.Period * 8.0, Phase0 = _dice.NextDouble(), Color = s.Star.Color,
            };
            StarSystem v = s.Staged(s.Bodies.Append(companion));
            double t = _dice.NextDouble() * 400.0;
            // The stars well apart, and well short of opposite: there one rises as the other sets, and the two times are one.
            bool apart() => SunFrom(v, v.Star, t).Dot(SunFrom(v, companion, t)) is var c && c < Math.Cos(Rad(110)) && c > Math.Cos(Rad(160));
            for (int i = 0; i < 4000 && !apart(); i++) t += s.Home.Period / 200.0;
            double day = DayOf(v, v.Star, t);
            foreach (Orbiter under in new[] { v.Star, companion })
            {
                Orbiter other = under == v.Star ? companion : v.Star;
                D3 way = SunFrom(v, under, t);
                List<Starlight> l = Look(v, way, 0, t);
                tried++;
                Starlight lit = l.Single(x => ReferenceEquals(x.Star, under)), dark = l.Single(x => ReferenceEquals(x.Star, other));
                double scanLit = Scanned(v, under, way, 0, t, day / 2000.0, 2.0 * day), scanDark = Scanned(v, other, way, 0, t, day / 2000.0, 2.0 * day);
                worstScan = Math.Max(worstScan, Math.Max(Math.Abs(scanLit - lit.Held), Math.Abs(scanDark - dark.Held)));
                if (l.Count != 2 || lit.InShadow || !dark.InShadow || !(Math.Abs(scanLit - lit.Held) < day / 1000.0) || !(Math.Abs(scanDark - dark.Held) < day / 1000.0)
                    || Math.Abs(lit.Held - dark.Held) < day / 100.0) wrong++;
                GD.Print($"  (binary: under {under.Name}: it lit {lit.Lit:F3} days (scan {scanLit:F3}), {other.Name} dark {dark.Dark:F3} (scan {scanDark:F3}))");
            }
        }
        Check(tried == 4 && wrong == 0, $"shadow: on a binary a spot is lit by one star and in the other's shadow, each star's time its own and as a fine scan finds it ({wrong} of {tried} not; worst {worstScan:E2} days off)");
    }

    /// <summary>What a call costs: fresh spots, heights and moments on every world, one star each (a reader asks per frame).</summary>
    void Cost(List<Proved> worlds)
    {
        var times = new List<double>();
        var clock = new Stopwatch();
        foreach (Proved p in worlds)
            for (int i = 0; i < 300; i++)
            {
                D3 way = FrameUp(_dice.NextDouble() * Math.Tau, Math.Acos(2.0 * _dice.NextDouble() - 1.0));
                double h = _dice.NextDouble() * 1060.0, t = _dice.NextDouble() * 400.0;
                clock.Restart();
                Look(p.View, way, h, t);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
        times.Sort();
        double mean = times.Average(), p99 = times[(int)(times.Count * 0.99)], worst = times[^1];
        Check(times.Count > 0 && mean <= 0.25 && p99 <= 2.0,
            $"shadow: a call costs {mean * 1000:F0} µs on average, {p99 * 1000:F0} µs at the 99th percentile, {worst * 1000:F0} µs at worst ({times.Count} calls; within a 16.7 ms frame)");
    }

    // ---- The map-point adapter --------------------------------------------------------------------------------------

    /// <summary>Every wrapped copy of a map point, east-west and across the poles' seam, gets the same answer from the adapter.</summary>
    void Wrapped(SurfaceZone zone)
    {
        double width = zone.Planet.Width, height = zone.Planet.Height, days = zone.Days;
        int points = 0, differ = 0;
        var here = new List<Starlight>();
        var there = new List<Starlight>();
        for (int i = 0; i < 40; i++)
        {
            double Quarter(double v) => Math.Round(v * 4.0) / 4.0;
            double x = Quarter(i % 4 == 0 ? 0.25 : _dice.NextDouble() * width), z = Quarter(i % 5 == 0 ? 0.25 : i % 5 == 1 ? height - 0.25 : _dice.NextDouble() * height);
            var p = new Vector3((float)x, (float)Quarter(_dice.NextDouble() * 1060.0), (float)z);
            zone.StarlightAt(p, days, here);
            for (int kx = -1; kx <= 2; kx++)
            for (int kz = -1; kz <= 2; kz++)
            {
                if (kx == 0 && kz == 0) continue;
                zone.StarlightAt(p + new Vector3((float)(kx * width), 0f, (float)(kz * height)), days, there);
                points++;
                if (there.Count != here.Count || here.Zip(there).Any(a => a.First.Share != a.Second.Share || a.First.Held != a.Second.Held)) differ++;
            }
        }
        Check(points > 0 && differ == 0, $"shadow: every wrapped copy of a map point, east-west and across the poles' seam, gets the same light and time ({differ} of {points} copies differed)");
    }
}
