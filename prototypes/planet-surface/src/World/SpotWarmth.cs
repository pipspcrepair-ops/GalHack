using System;
using System.Collections.Generic;
using PlanetSurface.Skies;
using Starlight = PlanetSurface.Skies.StarSystem.Starlight;

namespace PlanetSurface.World;

/// <summary>
/// A spot's warmth on its world's temperature field, from its light (F11 "A spot cools the longer it is dark"; decisions.md "Night is
/// shadow, and a spot cools the longer it is dark", "Space temperature follows the star and the shade", "Temperature comes from the
/// star's distance, the air and the shade"). No clock hour anywhere: each star's light at the spot, from the one lookup
/// (<see cref="StarSystem.StarlightAt"/>), drives a term of its own, weighted by that star's share of the light there. Lit, the spot
/// warms toward its sunlit goal; in the star's shadow it cools toward its shade goal, the gap shrinking by e every
/// <see cref="SettleDays"/>, so the longer it has been dark the colder it is, and a slow spinner's long night comes nearer its bound than a
/// fast one's. An eclipse is a short night: the spot cools through it. On a binary a spot lit by one star and not the other is part-lit,
/// and cools when either sets.
///
/// Each term reads the spot's lit and dark stretches round the moment (<see cref="Light"/>): the day of its own that ends then, settled as
/// a day that repeats (<see cref="Term"/>), toward goals set by the share lit of the days round it (<see cref="Light.LitShare"/>). Both
/// windows move with the moment, so the warmth never jumps: not at a dawn, an eclipse or the edge of a polar season.
///
/// The bounds (<see cref="Bounds"/>): the 13 Dec vacuum figures, <see cref="SunlitK"/> and <see cref="ShadeK"/> at h = 1, each in kelvin
/// falling with √h, taken toward the field by the air (<see cref="AirShare"/>), so airless ground reaches them, thin air comes near, an
/// Earth-like world swings a few degrees and thick air holds the field.
///
/// The field stays the mean: the two goals are set so the lit share of the sunlit one and the dark share of the shade one balance (the
/// larger pulled in, never past its bound), so through a day like those either side of it the swing averages to zero, and biomes, towns and
/// the look still read the field. A day with an eclipse its neighbours have not is colder than its field, they making it up. A world locked
/// to its star has its faces in its field already: no swing. As the share lit or dark goes under <see cref="PolarShare"/> the goals fade to
/// the bounds, so a polar day or night (<see cref="Starlight.Longer"/>) sits at its bound from a day into it to a day before its end.
///
/// A pure function of place and moment: the same answer whoever asks and in any order. <see cref="At"/> keeps the light it found for a cell
/// of a world's map within a stretch of the clock fixed by the cell alone (<see cref="StretchDays"/>), so callers in one cell share one
/// search; what it gives is the cell's swing at the moment asked, never a held temperature.
/// </summary>
public sealed class SpotWarmth
{
    /// <summary>Sunlit and shaded ground in vacuum at h = 1, K (13 Dec: about 120 °C and −130 °C), each falling with √h.</summary>
    public const double SunlitK = 393.15, ShadeK = 143.15;

    /// <summary>
    /// The air's hold on the swing: the share of the way from the field to the vacuum bounds a spot goes is 1 / (1 + (thickness / AirHalf)
    /// ^ AirPower) (<see cref="AirShare"/>). All of it with no air and very nearly all under 0.2; half at the thinnest air a world has
    /// (0.4, small worlds), near the vacuum figures; a tenth at 0.7; 2.5% at an Earth-like 1, a few degrees each way at Earth's distance;
    /// 1.2% at 1.2, and under 0.2% at 2 and more (the largest worlds' thick air), the field held day and night.
    /// </summary>
    public const double AirHalf = 0.4, AirPower = 4;

    /// <summary>How fast ground settles toward its goal, days on the galaxy clock: the gap shrinks by e each.</summary>
    public const double SettleDays = 0.25;

    /// <summary>The share lit or dark (<see cref="Light.LitShare"/>) under which a spot passes into a polar season, its goals fading to the bounds.</summary>
    public const double PolarShare = 0.1;

    /// <summary>The stretch of the clock a cell's light is found for at once (<see cref="At"/>), days: a sixteenth of the home world's day.</summary>
    public const double StretchDays = 1.0 / 16.0;

    /// <summary>The share of the way from the field to the vacuum bounds a world's air lets its ground go (<see cref="AirHalf"/>).</summary>
    public static double AirShare(double thickness) => 1.0 / (1.0 + Math.Pow(Math.Max(thickness, 0.0) / AirHalf, AirPower));

    /// <summary>
    /// A spot's sunlit and shade bounds, K: the vacuum figures at its distance (<paramref name="habitable"/>, h), taken toward its field
    /// (<paramref name="fieldK"/>) by its air; never on the far side of the field.
    /// </summary>
    public static (double Sunlit, double Shade) Bounds(double fieldK, double habitable, double thickness)
    {
        double share = AirShare(thickness), root = Math.Sqrt(habitable);
        return (fieldK + share * Math.Max(0.0, SunlitK / root - fieldK), fieldK - share * Math.Max(0.0, fieldK - ShadeK / root));
    }

    /// <summary>A lit or dark stretch of a star's light at a spot, days on the galaxy clock.</summary>
    public readonly record struct Stretch(double From, double To, bool Lit);

    /// <summary>
    /// One star's light at a spot: its lit and dark stretches, newest first, through at least the spot's day (for that star) either side of
    /// any moment it was found for; the star's share of the light there. <see cref="Locked"/>: a world locked to the star, its faces in the
    /// field.
    /// </summary>
    public sealed record Light(double Day, bool Locked, Stretch[] Stretches, double Weight)
    {
        /// <summary>
        /// The share lit of the days round a moment, each time weighted from all at the moment to nothing a day before and after it: the
        /// same through days that repeat, moving with the seasons with no lag, and easing through an eclipse's coming and going.
        /// </summary>
        public double LitShare(double days)
        {
            // The weight up to a time, in days of its own from the moment (-1 to 1).
            static double UpTo(double y) => y <= 0.0 ? 0.5 * (1.0 + y) * (1.0 + y) : 1.0 - 0.5 * (1.0 - y) * (1.0 - y);
            double lit = 0.0;
            foreach (Stretch s in Stretches)
                if (s.Lit) lit += UpTo(Math.Clamp((s.To - days) / Day, -1.0, 1.0)) - UpTo(Math.Clamp((s.From - days) / Day, -1.0, 1.0));
            return Math.Clamp(lit, 0.0, 1.0);
        }
    }

    readonly StarSystem _seen;
    readonly double _habitable, _thickness;
    readonly List<Starlight> _now = new(), _then = new();
    readonly Dictionary<long, (long Stretch, Light[] Light)> _cells = new();
    readonly List<Stretch> _stretches = new();

    /// <summary>A world's spots: its system seen from it, its habitable distance (its stars' light summed) and its air's thickness (0: none).</summary>
    public SpotWarmth(StarSystem seen, double habitable, double thickness)
    {
        _seen = seen;
        _habitable = habitable;
        _thickness = thickness;
    }

    /// <summary>Times a cell's light was found, and times asked, since the world was made (measured, never a limit).</summary>
    public long Found { get; private set; }
    public long Asked { get; private set; }

    /// <summary>The swing on the field at a spot, K, at a moment (days on the galaxy clock), found afresh (<see cref="LightAt"/>).</summary>
    public double Swing(double longitude, double colatitude, double altitude, double days, double fieldK) =>
        SwingOf(LightAt(longitude, colatitude, altitude, days), days, fieldK);

    /// <summary>
    /// The same for a cell of a world's map (<paramref name="cell"/> its key; the spot its middle): the light found once for the whole
    /// stretch the moment is in, a stretch of <see cref="StretchDays"/> placed by the cell's key alone, so the answer depends only on the
    /// cell and the moment.
    /// </summary>
    public double At(long cell, double longitude, double colatitude, double altitude, double days, double fieldK)
    {
        Asked++;
        double offset = unchecked((ulong)cell * 0x9E3779B97F4A7C15UL) / 18446744073709551616.0 * StretchDays;
        long stretch = (long)Math.Floor((days + offset) / StretchDays);
        if (!_cells.TryGetValue(cell, out var held) || held.Stretch != stretch)
        {
            if (_cells.Count >= 4096) _cells.Clear();
            Found++;
            _cells[cell] = held = (stretch, LightAt(longitude, colatitude, altitude, stretch * StretchDays - offset, StretchDays));
        }
        return SwingOf(held.Light, days, fieldK);
    }

    double SwingOf(Light[] light, double days, double fieldK)
    {
        var (sunlit, shade) = Bounds(fieldK, _habitable, _thickness);
        double swing = 0.0;
        foreach (Light l in light) swing += l.Weight * Term(l, days, sunlit - fieldK, fieldK - shade);
        return swing;
    }

    /// <summary>
    /// One star's term at a moment, K: the day ending then as a day that repeats, each lit stretch settling toward the sunlit goal and
    /// each dark one toward the shade goal; each goal <paramref name="up"/> over and <paramref name="down"/> under the field at most,
    /// balanced by the share lit round it so such a day averages to zero, fading to the bounds where nearly all of it is lit or dark.
    /// </summary>
    public static double Term(Light light, double days, double up, double down)
    {
        if (light.Locked) return 0.0;
        double f = light.LitShare(days), warm = f * up, cool = (1.0 - f) * down;
        double toward = warm > cool ? cool / f : up, away = warm > cool ? down : f >= 1.0 ? 0.0 : warm / (1.0 - f);
        double k = Math.Min(1.0, Math.Min(f, 1.0 - f) / PolarShare);
        toward = k * toward + (1.0 - k) * up;
        away = k * away + (1.0 - k) * down;
        double start = days - light.Day, sum = 0.0;
        foreach (Stretch s in light.Stretches)
        {
            double a = Math.Max(s.From, start), b = Math.Min(s.To, days);
            if (b > a) sum += (s.Lit ? toward : -away) * (Math.Exp((b - days) / SettleDays) - Math.Exp((a - days) / SettleDays));
        }
        return sum / (1.0 - Math.Exp(-light.Day / SettleDays));
    }

    /// <summary>
    /// Every star's light at a spot for the moments from <paramref name="days"/> to <paramref name="ahead"/> days after it, from the lookup
    /// alone: the light a day after the last of them, then just before each crossing, back to a day before the first.
    /// </summary>
    public Light[] LightAt(double longitude, double colatitude, double altitude, double days, double ahead = 0.0)
    {
        _seen.StarlightAt(longitude, colatitude, altitude, days, _now);
        var light = new Light[_now.Count];
        double total = 0.0, year = _seen.HomeYear;
        for (int i = 0; i < _now.Count; i++)
        {
            Starlight state = _now[i];
            double distance = (_seen.Position(state.Star, days) - _seen.Position(_seen.Home, days)).Length, weight = state.Star.Radius * state.Star.Radius / (distance * distance);
            total += weight;
            double day = state.Day;
            if (state.Never || day >= year)
            {
                light[i] = new Light(day, true, Array.Empty<Stretch>(), weight);
                continue;
            }
            double limit = days - 1.01 * day, eps = day * 1e-4, end = days + ahead + 1.01 * day, at = end;
            _seen.StarlightAt(longitude, colatitude, altitude, at, _then);
            state = _then[i];
            _stretches.Clear();
            while (true)
            {
                double start = Math.Max(at - state.Held, limit);
                // A state held past the search's reach goes on in the next: one stretch.
                if (_stretches.Count > 0 && _stretches[^1].Lit == !state.InShadow) _stretches[^1] = _stretches[^1] with { From = start };
                else _stretches.Add(new Stretch(start, end, !state.InShadow));
                if (start <= limit) break;
                (end, at) = (start, start - eps);
                _seen.StarlightAt(longitude, colatitude, altitude, at, _then);
                state = _then[i];
            }
            light[i] = new Light(day, false, _stretches.ToArray(), weight);
        }
        for (int i = 0; i < light.Length; i++) light[i] = light[i] with { Weight = light[i].Weight / total };
        return light;
    }
}
