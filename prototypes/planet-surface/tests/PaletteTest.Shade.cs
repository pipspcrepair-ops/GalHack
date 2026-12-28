using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Skies;
using static GalHack.Testing.Checks;

namespace PlanetSurface.Tests;

public partial class PaletteTest
{
    static Vector3 V(Color c) => new(c.R, c.G, c.B);

    /// <summary>The plain rule, as every world's shade was lit before strongly coloured skies were softened (main 7908eb547), written out here on its own.</summary>
    static (Color Own, float Sky) Plain(SkySystem s, float day)
    {
        Rgb own = s.Shade * (0.06f + 0.94f * day);
        return (new Color(own.R, own.G, own.B), !s.Air.Present ? 0.5f : s.Palette.Today ? 1f : 0.5f);
    }

    /// <summary>A grey plate's colour in shade under a light, its brightest channel at 1: the sky's radiance as its zenith's and horizon's together.</summary>
    static Oklab Plate(SkySystem s, (Color Own, float Sky) light)
    {
        Vector3 sky = (V(new Color(s.Zenith.R, s.Zenith.G, s.Zenith.B).SrgbToLinear()) + V(new Color(s.Horizon.R, s.Horizon.G, s.Horizon.B).SrgbToLinear())) * 0.5f;
        Vector3 lit = V(light.Own.SrgbToLinear()).Lerp(sky, light.Sky);
        lit /= MathF.Max(1e-5f, MathF.Max(lit.X, MathF.Max(lit.Y, lit.Z)));
        return Oklab.FromLinear(lit.X, lit.Y, lit.Z);
    }

    /// <summary>
    /// Shade under a strongly coloured sky is softer (owner, 28 Dec: "Go with B"), over fresh worlds of every type, rolled until
    /// <paramref name="strong"/> skies as strong as the magenta worlds he saw have come up:
    /// - an ordinary sky (earthy, today's look, none, or a mild trace gas's) gives exactly the plain rule's light at every daylight, and so does every sky at night;
    /// - a strong one's grey plate loses at least 30% of its colour by day (the magenta worlds he chose it on lose 42% to 52%);
    /// - made-up skies of every hue that can be so strong, at one strength, soften by one and the same amount;
    /// - as a sky's colour grows, and as the day comes, shade changes by small steps only.
    /// </summary>
    void Shade(int least, int strong)
    {
        Archetype[] types = Enum.GetValues<Archetype>();
        var skies = new List<SkySystem>();
        int ordinary = 0, changed = 0, nights = 0, weak = 0, worlds = 0;
        float leastLost = 1f, mostOrdinary = 0f;
        for (; worlds < least || skies.Count < strong && worlds < 6000; worlds++)
        {
            PlanetSpec spec = PlanetSpec.Roll(Fresh(), types[(int)(Fresh() % (ulong)types.Length)], (int)(Fresh() % 2), PlanetSpec.RollWidthKm(_seeds));
            SkySystem s = SkySystem.For(spec);
            if (SkyRig.ShadeOf(s, 0f) != Plain(s, 0f)) nights++;
            float was = Plate(s, Plain(s, 1f)).Chroma;
            if (spec.Airless || !s.Palette.VividParts.HasFlag(Parts.Sky) || was < 0.2f)
            {
                ordinary++;
                if (!spec.Airless && !s.Palette.VividParts.HasFlag(Parts.Sky)) mostOrdinary = MathF.Max(mostOrdinary, was);
                if (!new[] { 0.07f, 0.31f, 0.5f, 0.86f, 1f }.All(day => SkyRig.ShadeOf(s, day) == Plain(s, day))) changed++;
            }
            else if (was >= 0.25f)
            {
                skies.Add(s);
                float lost = 1f - Plate(s, SkyRig.ShadeOf(s, 1f)).Chroma / was;
                leastLost = MathF.Min(leastLost, lost);
                if (lost < 0.3f) weak++;
            }
        }
        Check(ordinary >= least / 4 && changed == 0 && nights == 0,
            $"an ordinary sky's shade is as it was, to the last digit: {changed} of {ordinary} worlds changed by day, {nights} of {worlds} by night (the strongest with no vivid sky {mostOrdinary:F3})");
        Check(skies.Count >= strong && weak == 0,
            $"a strongly coloured sky's shade is softer by day: {weak} of {skies.Count} in {worlds} worlds lose under 30% of a grey plate's colour (the least {leastLost:P0})");

        // Skies of one colour all over, from white to the strongest their hue can be: whatever stands for the hue, only the strength may count.
        SkySystem air = skies.FirstOrDefault() ?? SkySystem.For(PlanetSpec.Roll(Fresh(), types[0], 0, 16));
        SkySystem Sky(float hue, float t)
        {
            Rgb c = Rgb.Lerp(new Rgb(1f, 1f, 1f), Oklab.Lch(0.65f, 0.4f, hue).ToRgb(), t);
            return air with { Shade = c, Zenith = c, Horizon = c };
        }
        static float Of(SkySystem s) => Plate(s, Plain(s, 1f)).Chroma;
        // How far the light's own colour is from its grey, against how far the plain rule's is: 1 as it was.
        static float Kept(SkySystem s)
        {
            static float Spread(Color c) => V(c.SrgbToLinear()) is var v ? new Vector3(v.X - v.Y, v.Y - v.Z, v.Z - v.X).Length() : 0f;
            return Spread(SkyRig.ShadeOf(s, 1f).Own) / Spread(Plain(s, 1f).Own);
        }
        float worst = 0f;
        int hues = 72;
        foreach (float strength in new[] { 0.22f, 0.23f, 0.24f })
        {
            var kept = new List<(float Own, float Sky)>();
            for (int h = 0; h < 72; h++)
            {
                float hue = h * MathF.Tau / 72f, lo = 0f, hi = 1f;
                if (Of(Sky(hue, 1f)) <= strength) continue; // the screen has no colour of this hue so strong (it has 23 of the 72 at 0.24)
                for (int i = 0; i < 30; i++) { float t = (lo + hi) * 0.5f; if (Of(Sky(hue, t)) < strength) lo = t; else hi = t; }
                SkySystem s = Sky(hue, hi);
                kept.Add((Kept(s), SkyRig.ShadeOf(s, 1f).Sky));
            }
            hues = Math.Min(hues, kept.Count);
            if (kept.Count == 0) continue;
            worst = MathF.Max(worst, MathF.Max(kept.Max(k => k.Own) - kept.Min(k => k.Own), kept.Max(k => k.Sky) - kept.Min(k => k.Sky)));
            GD.Print($"SHADE at strength {strength:F2}: {kept.Count} of 72 hues, own colour kept {kept.Average(k => k.Own):P1}, the sky's share {kept.Average(k => k.Sky):F3}");
        }
        Check(hues >= 20 && worst < 0.005f, $"skies equally strong are softened alike, whatever the hue: {hues} hues at the fewest, {worst:F4} apart at the most");

        // A thousand steps from white to the strongest of each hue, and from night to day: the most any step moves the light's own colour or the sky's share.
        const int Steps = 1000;
        static float Moved((Color Own, float Sky) a, (Color Own, float Sky) b) => MathF.Max((V(a.Own.SrgbToLinear()) - V(b.Own.SrgbToLinear())).Length(), MathF.Abs(a.Sky - b.Sky));
        float jump = 0f, dusk = 0f;
        for (int h = 0; h < 72; h += 6)
            for (int i = 0; i < Steps; i++) jump = MathF.Max(jump, Moved(SkyRig.ShadeOf(Sky(h * MathF.Tau / 72f, i / (float)Steps), 1f), SkyRig.ShadeOf(Sky(h * MathF.Tau / 72f, (i + 1) / (float)Steps), 1f)));
        foreach (SkySystem s in skies.Take(12))
            for (int i = 0; i < Steps; i++) dusk = MathF.Max(dusk, Moved(SkyRig.ShadeOf(s, i / (float)Steps), SkyRig.ShadeOf(s, (i + 1) / (float)Steps)));
        Check(jump < 0.03f && dusk < 0.01f, $"no sky's shade steps as its colour grows or the day goes: at most {jump:F4} and {dusk:F4} in a thousandth of the way");
    }
}
