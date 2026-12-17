using System;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// The largest tier of each device that has four, its own machine (owner, 17 Dec: "keep the look between tiers distinct"), in true
/// metres: the generator a reactor, its ring running behind its magnets; the capacitor one great coil between its charge columns; the
/// container a hold with a round hatch.
/// </summary>
public static partial class Looks
{
    /// <summary>A block of a ring in a recess round (u, v): between two angles and two radii, w0 to w1 in from the face.</summary>
    static (float, float, float)[] Wedge(float u, float v, float a0, float a1, float r0, float r1, float w0, float w1) =>
        new[] { a0, a1 }.SelectMany(a => new[] { r0, r1 }.SelectMany(r => new[] { w0, w1 }.Select(w => (u + r * MathF.Cos(a), v + r * MathF.Sin(a), w)))).ToArray();

    /// <summary>A bar out from (u, v) at an angle, from r0 to r1, <paramref name="half"/> wide either side, w0 to w1 in from the face.</summary>
    static (float, float, float)[] Ray(float u, float v, float a, float r0, float r1, float half, float w0, float w1)
    {
        float c = MathF.Cos(a), s = MathF.Sin(a);
        return new[] { r0, r1 }.SelectMany(r => new[] { -half, half }.SelectMany(h => new[] { w0, w1 }.Select(w => (u + r * c - h * s, v + r * s + h * c, w)))).ToArray();
    }

    // ==================================================================== a reactor
    static void GenD(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(4, H); s.Warn(W - 0.15f, H - 0.35f, 0.5f);
        s.Display(0.6f, 0.18f, W - 0.6f, 0.42f).Gauge(Reading.Output, 0.66f, 0.24f, W - 0.66f, 0.36f, AMB);

        // Front: the ring, turning behind the magnets that hold it, round the hub.
        const float u = 2, v = 2;
        const int magnets = 8;
        var bay = s.Face("+z", "its ring, held by eight magnets").Hole(u, v, 1.4f, 0.9f, DP, 40);
        bay.Ring(u, v, 1.2f, 1.3f, 0.5f, MID).Disc(u, v, 0.35f, 0.5f).Disc(u, v, 0.2f, 0.7f, LT).Bolts(u, v, 0.28f, 8, 0.03f, 0.55f);
        for (int i = 0; i < magnets; i++)
        {
            float a = MathF.PI / 2 + i * MathF.Tau / magnets;
            bay.Gem(LT, Ray(u, v, a, 0.43f, 1.16f, 0.07f, 0.14f, 0.28f)).Gem(DK, Ray(u, v, a, 0.43f, 0.51f, 0.07f, 0.28f, 0.9f)).Gem(DK, Ray(u, v, a, 1.08f, 1.16f, 0.07f, 0.28f, 0.9f));
        }
        s.Moving = PartMotion.Spin(s.Point(u, v, D), s.Axis(2), 0.5f);
        for (int i = 0; i < magnets; i++) { float a = i * MathF.Tau / magnets; bay.Gem(0xffc04a, true, Wedge(u, v, a, a + 0.7f, 0.58f, 1f, 0.38f, 0.7f)); }
        s.Moving = null;

        // Back: three insulators up to one bar, over the box its power leaves by.
        var back = s.Face("-z", "its power lines, on three insulators").Cut(0.56f, 0.4f, W - 0.56f, 3.6f, 0.45f);
        back.Pad(0.56f, 0.4f, W - 0.56f, 0.8f, 0.3f, MID).Pad(0.8f, 3f, W - 0.8f, 3.25f, 0.34f, LT);
        foreach (float at in new[] { 1.1f, 2f, 2.9f })
        {
            back.Rod(false, at, 0.27f, 0.2f, 0.8f, 1.1f, DK).Finned(false, at, 0.27f, 0.11f, 0.21f, 1.1f, 2.6f, 8, 0.08f, LT).Rod(false, at, 0.27f, 0.07f, 2.6f, 3f);
            back.Disc(at, 0.6f, 0.13f, 0.36f).Disc(at, 0.6f, 0.06f, 0.4f, AMB);
        }

        // Left: two pumps, each up its pipe to the main over them.
        var left = s.Face("-x", "two coolant pumps, their main").Cut(0.5f, 0.4f, D - 0.5f, 3.6f, 0.45f);
        left.Rod(true, 3f, 0.27f, 0.2f, 0.5f, D - 0.5f, DK);
        foreach (float at in new[] { 1.3f, 3.3f })
        {
            left.Pad(at - 0.5f, 0.4f, at + 0.5f, 0.75f, 0.18f).Rod(false, at + 0.45f, 0.27f, 0.15f, 1.25f, 3f);
            foreach (float k in new[] { 1.95f, 2.55f }) left.Rod(false, at + 0.45f, 0.27f, 0.2f, k, k + 0.1f, LT);
            left.Disc(at, 1.25f, 0.62f, 0.22f, MID, 32).Bolts(at, 1.25f, 0.54f, 10, 0.035f, 0.26f).Ring(at, 1.25f, 0.28f, 0.42f, 0.32f).Disc(at, 1.25f, 0.17f, 0.38f, LT);
        }

        // Right: the turbine, stepping up to its widest, and the alternator it turns.
        const float axis = 1.85f, deep = 1f;
        var right = s.Face("+x", "the turbine, and the alternator it turns").Cut(0.5f, 0.4f, D - 0.5f, 3.6f, 0.45f);
        foreach (float at in new[] { 1f, 2.5f, 3.7f }) right.Pad(at, 0.4f, at + 0.45f, 1.2f, 0.22f);
        right.Turned(true, axis, deep, MID, 48, (0.5f, 0.66f), (0.8f, 0.66f), (0.8f, 0.75f), (1.05f, 0.75f), (1.05f, 0.84f), (1.35f, 0.84f), (1.35f, 0.95f), (1.75f, 0.95f), (1.75f, 0.68f), (2.15f, 0.68f));
        right.Finned(true, axis, deep, 0.83f, 0.95f, 2.15f, 4.2f, 10, 0.1f, DK, steps: 48).Rod(true, axis, deep, 0.68f, 4.2f, D - 0.5f);
        right.Pad(2.6f, 2.8f, 3.8f, 3.3f, 0.3f);
        foreach (float at in new[] { 2.85f, 3.2f, 3.55f }) right.Disc(at, 3.05f, 0.11f, 0.4f, LT);

        // Top: two fans between their radiators.
        var top = s.Face("+y", "two cooling fans, their radiators").Cut(0.4f, 0.5f, W - 0.4f, D - 0.5f, 0.24f);
        foreach (float at in new[] { 1.5f, 3.5f }) top.Ring(2, at, 0.76f, 0.88f, 0.21f, MID).Spokes(2, at, 0.2f, 0.7f, 7, 0.14f, 0.34f, 0.1f, 0.2f, LT).Disc(2, at, 0.22f, 0.17f);
        foreach (float at in new[] { 0.5f, 0.64f, 0.78f, 0.92f }) foreach (float x in new[] { at, W - at - 0.06f }) top.Pad(x, 0.5f, x + 0.06f, D - 0.5f, 0.19f, MID);

        // Bottom: the vessel's foot, bolted down.
        s.Face("-y", "the vessel's foot, bolted down").Hole(2, 2.5f, 1.5f, 0.24f, HB, 40).Ring(2, 2.5f, 1.05f, 1.38f, 0.16f, MID).Bolts(2, 2.5f, 1.22f, 16, 0.06f, 0.21f)
            .Spokes(2, 2.5f, 0.55f, 1.1f, 8, 0.14f, 0.14f, 0.1f).Ring(2, 2.5f, 0.42f, 0.62f, 0.2f).Disc(2, 2.5f, 0.22f, 0.14f, LT, 6);
    }

    // ==================================================================== one great coil
    static void CapD(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(4, H); s.Warn(W - 0.15f, H - 0.38f, 0.55f);
        for (int i = 0; i < 4; i++) { float u = new[] { 0.2f, 0.69f, 2.95f, 3.44f }[i]; Cell(s, u, 0.4f, u + 0.36f, 4.15f, 0.08f, true); }

        // Front: the coil's rings round its lit core, between two stays.
        const float v0 = 0.4f, v1 = 4.15f;
        var coil = s.Face("+z", "its coil, between its charge columns").Cut(1.25f, v0, W - 1.25f, v1, 0.9f, DP);
        coil.Gem(AMB, true, Enumerable.Range(0, 12).SelectMany(i => new[] { v0, v1 }.Select(v => (2 + 0.34f * MathF.Cos(MathF.Tau * i / 12), v, 0.55f + 0.34f * MathF.Sin(MathF.Tau * i / 12)))).ToArray());
        for (int i = 0; i < 9; i++)
        {
            float a = v0 + 0.07f + i * 0.41f;
            coil.Turned(false, 2, 0.62f, i % 4 == 0 ? LT : DK, 36, (a, 0.48f), (a + 0.05f, 0.56f), (a + 0.28f, 0.56f), (a + 0.33f, 0.48f));
        }
        foreach (float u in new[] { 1.36f, W - 1.36f }) coil.Rod(false, u, 0.2f, 0.05f, v0, v1, LT);

        // Back: four coils end on, each pair linked.
        var back = s.Face("-z", "four coils end on, linked in pairs").Cut(0.5f, 0.4f, W - 0.5f, H - 0.4f, 0.45f);
        foreach (float v in new[] { 1.45f, 3.55f })
        {
            back.Pad(1.27f, v - 0.09f, W - 1.27f, v + 0.09f, 0.25f, LT);
            foreach (float u in new[] { 1.27f, W - 1.27f })
                back.Ring(u, v, 0.42f, 0.66f, 0.4f).Spokes(u, v, 0.2f, 0.45f, 6, 0.09f, 0.09f, 0.16f, MathF.PI / 6, MID).Ring(u, v, 0.17f, 0.27f, 0.32f, MID).Disc(u, v, 0.11f, 0.4f, AMB);
        }

        // Left: three windings lying one over another, clamped.
        var left = s.Face("-x", "three windings, clamped").Cut(0.55f, 0.4f, D - 1f, H - 0.4f, 0.42f);
        foreach (float v in new[] { 1.1f, 2.5f, 3.9f }) left.Finned(true, v, 0.64f, 0.46f, 0.58f, 0.55f, D - 1f, 14, 0.13f, steps: 32);
        foreach (float u in new[] { 1.3f, 3f }) { left.Pad(u - 0.1f, 0.4f, u + 0.1f, H - 0.4f, 0.4f, LT); foreach (float v in new[] { 0.48f, 1.8f, 3.2f, H - 0.48f }) left.Disc(u, v, 0.05f, 0.407f, DK, 6); }

        // Right: three tall insulators from the foot up to the bar its power leaves by.
        var right = s.Face("+x", "three tall insulators, their bar").Cut(1f, 0.4f, D - 0.55f, H - 0.4f, 0.45f);
        right.Pad(1f, 0.4f, D - 0.55f, 0.75f, 0.3f, MID).Pad(1.2f, 3.8f, D - 0.75f, 4.1f, 0.36f, LT);
        foreach (float u in new[] { 1.65f, 2.725f, 3.8f })
            right.Rod(false, u, 0.36f, 0.3f, 0.75f, 1.05f, DK).Finned(false, u, 0.36f, 0.15f, 0.32f, 1.05f, 3.6f, 10, 0.12f, LT).Rod(false, u, 0.36f, 0.12f, 3.6f, 3.8f).Disc(u, 3.95f, 0.09f, 0.4f, DK, 6);

        // Top: the coil's head, two bars away to the back.
        var top = s.Face("+y", "the coil's head, two bus bars").Cut(0.5f, 0.5f, W - 0.5f, D - 0.6f, 0.24f);
        top.Ring(2, 1.95f, 0.95f, 1.25f, 0.2f).Spokes(2, 1.95f, 0.4f, 1f, 8, 0.12f, 0.12f, 0.12f, MathF.PI / 8, MID).Ring(2, 1.95f, 0.32f, 0.52f, 0.17f, MID).Disc(2, 1.95f, 0.2f, 0.21f, AMB);
        foreach (float u in new[] { 1.15f, W - 1.15f }) top.Pad(u - 0.14f, 2.75f, u + 0.14f, D - 0.6f, 0.22f, LT);

        // Bottom: four insulated feet, on two beams.
        var under = s.Face("-y", "four insulated feet, on two beams").Cut(0.5f, 0.6f, W - 0.5f, D - 1.05f, 0.24f);
        foreach (float u in new[] { 1.1f, W - 1.1f })
        {
            under.Pad(u - 0.2f, 0.6f, u + 0.2f, D - 1.05f, 0.12f, MID);
            foreach (float v in new[] { 1.2f, 3.3f }) under.Disc(u, v, 0.42f, 0.16f).Ring(u, v, 0.24f, 0.34f, 0.2f, LT).Disc(u, v, 0.1f, 0.21f, LT, 6);
        }
    }

    // ==================================================================== a hold with a round hatch
    static void CargoD(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(4, H); s.Rect("+z", 1.25f, H - 0.42f, W - 0.2f, H - 0.28f, YEL);

        // Front: its hatch, its bars drawn in and out by the wheel.
        const float u = 2, v = 1.75f;
        s.Face("+z", "its round hatch, on a wheel").Hole(u, v, 1.42f, 0.24f, HB, 40).Disc(u, v, 1.36f, 0.1f, MID, 40).Ring(u, v, 1.02f, 1.22f, 0.15f, DK, 40).Bolts(u, v, 1.12f, 16, 0.05f, 0.18f)
            .Spokes(u, v, 0.5f, 1.3f, 8, 0.13f, 0.13f, 0.2f, MathF.PI / 8, LT).Disc(u, v, 0.56f, 0.17f).Ring(u, v, 0.36f, 0.46f, 0.226f, YEL).Spokes(u, v, 0.05f, 0.38f, 3, 0.07f, 0.07f, 0.215f, MathF.PI / 2, YEL).Disc(u, v, 0.11f, 0.222f, LT);

        // Back: a shutter over the rollers a load runs in on.
        var back = s.Face("-z", "a shutter, its loading rollers").Cut(0.4f, 0.35f, W - 0.4f, H - 0.35f, 0.24f);
        for (int i = 0; i < 4; i++) back.Rod(true, 0.5f + i * 0.28f, 0.14f, 0.115f, 0.62f, W - 0.62f, LT);
        foreach (float x in new[] { 0.4f, W - 0.62f }) back.Pad(x, 0.35f, x + 0.22f, H - 0.35f, 0.22f);
        back.Pad(0.62f, 1.52f, W - 0.62f, 1.72f, 0.2f).Ribs(true, 0.62f, 1.72f, W - 0.62f, 3.3f, 12, 0.07f, MID).Pad(0.62f, 3.3f, W - 0.62f, H - 0.35f, 0.21f).Pad(1.6f, 1.58f, 2.4f, 1.66f, 0.222f, YEL);

        // Left: armour, plate by plate between its beams.
        var left = s.Face("-x", "armour plates between beams").Cut(0.35f, 0.35f, D - 0.35f, H - 0.35f, 0.2f);
        float bay = (D - 0.7f) / 3;
        for (int i = 0; i < 3; i++)
        {
            float a = 0.35f + i * bay + 0.13f, b = 0.35f + (i + 1) * bay - 0.13f;
            foreach (var (low, high) in new[] { (0.43f, 1.93f), (2.07f, H - 0.43f) })
            {
                left.Stand(Octagon(a, low, b, high, 0.2f), MID, false, 0.1f).Stand(Octagon(a + 0.2f, low + 0.2f, b - 0.2f, high - 0.2f, 0.15f), DK, false, 0.14f);
                foreach (float x in new[] { a + 0.1f, b - 0.1f }) left.Disc(x, (low + high) / 2, 0.045f, 0.14f, LT, 6);
            }
            if (i > 0) left.Pad(a - 0.2f, 0.35f, a - 0.06f, H - 0.35f, 0.18f, LT);
        }

        // Right: lockers, three rows of four, each its own hatch with a handle.
        var right = s.Face("+x", "rows of stowage lockers").Cut(0.35f, 0.35f, D - 0.35f, H - 0.35f, 0.2f);
        float wide = (D - 0.7f) / 4, tall = (H - 0.7f) / 3;
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 4; i++)
            {
                float a = 0.35f + i * wide, low = 0.35f + j * tall;
                right.Pad(a + 0.05f, low + 0.05f, a + wide - 0.05f, low + tall - 0.05f, 0.1f, MID).Pad(a + 0.14f, low + 0.14f, a + wide - 0.14f, low + tall - 0.14f, 0.14f)
                    .Pad(a + wide / 2 - 0.2f, low + tall - 0.34f, a + wide / 2 + 0.2f, low + tall - 0.26f, 0.18f, YEL);
                foreach (float at in new[] { low + 0.22f, low + tall - 0.3f }) right.Pad(a + 0.03f, at, a + 0.16f, at + 0.12f, 0.13f, LT); // its hinges
            }

        // Top: two leaves sliding apart on their rails.
        var roof = s.Face("+y", "two sliding leaves, on rails").Cut(0.35f, 0.35f, W - 0.35f, D - 0.35f, 0.2f);
        foreach (float x in new[] { 0.45f, W - 0.6f }) roof.Pad(x, 0.35f, x + 0.15f, D - 0.35f, 0.17f, LT);
        foreach (var (a, b) in new[] { (0.43f, 2.46f), (2.54f, D - 0.43f) })
        {
            roof.Pad(0.7f, a, W - 0.7f, b, 0.08f, MID);
            for (int i = 0; i < 4; i++) { float y = a + (i + 0.5f) * (b - a) / 4; roof.Pad(0.8f, y - 0.08f, W - 0.8f, y + 0.08f, 0.13f); }
            float edge = a < 2 ? b - 0.12f : a + 0.04f;
            roof.Pad(1.4f, edge, W - 1.4f, edge + 0.08f, 0.17f, YEL);
        }

        // Bottom: a jacking foot at each corner, tied by crossing beams.
        var under = s.Face("-y", "four jacking feet, crossing beams").Cut(0.35f, 0.35f, W - 0.35f, D - 0.35f, 0.2f);
        under.Bar(0.85f, 0.85f, W - 0.85f, D - 0.85f, 0.22f, 0.22f, 0.1f, MID).Bar(0.85f, D - 0.85f, W - 0.85f, 0.85f, 0.22f, 0.22f, 0.12f, MID).Disc(2, D / 2, 0.35f, 0.15f, DK, 8);
        foreach (float x in new[] { 0.85f, W - 0.85f }) foreach (float y in new[] { 0.85f, D - 0.85f }) under.Disc(x, y, 0.4f, 0.14f).Ring(x, y, 0.22f, 0.32f, 0.18f, LT).Disc(x, y, 0.1f, 0.185f, YEL, 6);
    }
}
