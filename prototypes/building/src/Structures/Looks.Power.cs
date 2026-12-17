using System;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// The sides of the generators, the capacitors and Life Support (F8; look A's as the owner approved them drawn, 16 Dec): each
/// style its own shaping of the same machine parts on the same sides, each tier the same machine at its size, with more of its
/// heads, cells and tanks. Drawn in true metres (<see cref="Sheet.Side"/>): the numbers are the approved drawings', at T2.
/// </summary>
public static partial class Looks
{
    // ==================================================================== a generator: an engine and the alternator it turns
    static void GeneratorSides(Sheet s, char style)
    {
        float W = s.TrueW, H = s.TrueH, D = s.TrueD;
        int tier = Math.Clamp(s.Level, 1, 4);
        // The engine's banks of heads (and the alternators beside them), the heads a bank, and a bank's size beside T2's.
        var (banks, heads, q) = new[] { (1, 3, 0.5f), (1, 4, 1f), (1, 5, 1.35f), (2, 6, 1.1f) }[tier - 1];
        float deep = new[] { 0.5f, 1f, 1.3f, 1.5f }[tier - 1], low = banks > 1 ? 0.3f * q : (H - 2 * q) / 2 + 0.3f * q;
        float back = 0.28f * deep + 0.08f, front = (style == 'C' ? 0.185f : 0.14f) * D, run = (D - back - front) / q; // clear of the back's bell and the front's hollow
        s.Face("+z", style switch { 'A' => "its rotor", 'B' => "its panel", _ => "its glowing rods" });

        var left = s.Face("-x", "engine heads, exhaust pipe");
        var right = s.Face("+x", "the alternator, its terminal box");
        for (int i = 0; i < banks; i++)
        {
            Engine(left.At(back, low + i * 1.6f * q, q), style, run, heads);
            Alternator(right.At(front, low + i * 1.6f * q, q), style, run, tier > 2 ? 9 : 7);
        }
        EndBell(s.Face("-z", "end bell, bearing, cable box"), style, W / 2, H, deep, tier);

        // The top: each bank's exhaust stack near the back, and cooling ribs lengthwise before them.
        float t = new[] { 0.5f, 1f, 1.4f, 1.3f }[tier - 1], w = W / t, d = D / t;
        var top = s.Face("+y", "exhaust stack, ribs lengthwise").At(0, 0, t);
        for (int i = 0; i < banks; i++)
        {
            float u = w / 2 + (i - (banks - 1) / 2f) * 1.3f, v = d - 0.74f;
            if (style == 'B')
            {
                var stack = top.Cut(u - 0.36f, v - 0.36f, u + 0.36f, v + 0.36f, 0.28f);
                foreach (int k in new[] { -1, 1 }) stack.Pad(u + k * 0.235f - 0.045f, v - 0.28f, u + k * 0.235f + 0.045f, v + 0.28f, 0.26f, MID).Pad(u - 0.19f, v + k * 0.235f - 0.045f, u + 0.19f, v + k * 0.235f + 0.045f, 0.26f, MID);
                stack.Pad(u - 0.19f, v - 0.03f, u + 0.19f, v + 0.03f, 0.2f);
            }
            else
            {
                var stack = top.Hole(u, v, 0.38f, 0.28f).Ring(u, v, 0.2f, 0.3f, 0.26f, MID);
                if (style == 'C') stack.Ring(u, v, 0.07f, 0.13f, 0.2f, LT);
            }
        }
        float end = d - 1.2f, span = w - 0.4f;
        var ribs = top.Cut(0.2f, 0.25f, w - 0.2f, end, 0.13f);
        int count = (int)MathF.Round((span - 0.04f) / (style == 'B' ? 0.39f : 0.28f));
        float pitch = (span - 0.04f) / count;
        for (int i = 0; i < count; i++)
        {
            float u = 0.22f + (i + 0.5f) * pitch;
            if (style == 'C') ribs.Rod(false, u, 0.1f, 0.055f, 0.25f, end);
            else if (style == 'B') ribs.Pad(u - pitch * 0.36f, 0.25f, u + pitch * 0.36f, end, 0.035f);
            else ribs.Pad(u - 0.05f, 0.25f, u + 0.05f, end, 0.05f);
        }
        int bars = tier > 2 ? 2 : 1;
        for (int i = 1; i <= bars; i++)
        {
            float v = 0.25f + (end - 0.25f) * i / (bars + 1), half = style == 'B' ? 0.14f : 0.095f;
            ribs.Pad(0.2f, v - half, w - 0.2f, v + half, style == 'A' ? 0.1f : style == 'B' ? 0.077f : 0.115f, style == 'C' ? DK : MID);
            if (style == 'B') for (int k = 0; k < count; k++) ribs.Disc(0.22f + (k + 0.5f) * pitch, v, 0.05f, 0.118f, LT, 6);
        }

        Sump(s.Face("-y", "skid rails, oil sump").At(0, 0, t), style, w, d, tier > 3 ? 2 : 1);
    }

    /// <summary>A bank of engine heads, 1.5 high and <paramref name="run"/> long, their risers into one exhaust pipe over them.</summary>
    static void Engine(Sheet.Side at, char style, float run, int heads)
    {
        var e = at.Cut(0, 0, run, 1.5f, 0.28f);
        float pitch = (run - 0.085f) / heads, wide = MathF.Min(pitch - 0.085f, 0.62f);
        for (int i = 0; i < heads; i++)
        {
            float m = 0.0425f + (i + 0.5f) * pitch, u0 = m - wide / 2, u1 = m + wide / 2;
            if (style == 'B')
            {
                e.Stand(Octagon(u0, 0.06f, u1, 0.76f, 0.07f), DK, false, 0.13f).Pad(m - wide * 0.24f, 0.24f, m + wide * 0.24f, 0.58f, 0.2f, MID);
                foreach (float u in new[] { u0 + 0.07f, u1 - 0.07f }) foreach (float v in new[] { 0.15f, 0.67f }) e.Disc(u, v, 0.035f, 0.175f, LT, 6);
                e.Pad(m - 0.07f, 0.76f, m + 0.07f, 1.02f, 0.17f, MID);
            }
            else if (style == 'C')
            {
                float r = MathF.Min(0.2f, wide / 2);
                e.Finned(false, m, 0.225f, r * 0.72f, r, 0.08f, 0.74f, 5, 0.06f, DK, steps: 12).Rod(false, m, 0.225f, r * 0.45f, 0f, 0.08f, LT).Rod(false, m, 0.16f, 0.06f, 0.74f, 1.12f);
            }
            else
                e.Pad(u0, 0.06f, u1, 0.76f, 0.14f).Pad(u0 + 0.07f, 0.14f, u1 - 0.07f, 0.68f, 0.2f, MID).Disc(m, 0.41f, MathF.Min(0.07f, wide * 0.155f), 0.25f, LT).Rod(false, m, 0.16f, 0.07f, 0.73f, 1.12f);
        }
        float[] collars = { 0.14f, run / 2, run - 0.22f };
        if (style == 'B')
        {
            e.Pad(0, 1.02f, run, 1.34f, 0.21f, MID);
            foreach (float u in collars) e.Pad(u - 0.04f, 0.98f, u + 0.06f, 1.38f, 0.25f);
        }
        else if (style == 'C') e.Finned(true, 1.18f, 0.18f, 0.11f, 0.16f, 0, run, heads + 2, 0.08f, steps: 12);
        else
        {
            e.Rod(true, 1.18f, 0.19f, 0.12f, 0, run);
            foreach (float u in collars) e.Rod(true, 1.18f, 0.2f, 0.16f, u, u + 0.08f, DK);
        }
    }

    /// <summary>An alternator lying on its feet, 1.5 high and <paramref name="run"/> long: its ribbed casing between two end flanges, its terminal box, and the cable away to the back.</summary>
    static void Alternator(Sheet.Side at, char style, float run, int fins)
    {
        const float mid = 0.7f, axis = 0.616f; // its middle, and its axis in from the face
        var a = at.Cut(0, 0, run, 1.5f, 0.28f);
        float u0 = 0.24f, u1 = run - 0.24f, box = run * 0.42f, half = MathF.Min(0.34f, (run - 0.9f) * 0.3f);
        foreach (float u in new[] { u0 + 0.16f, u1 - 0.44f }) a.Pad(u, 0.04f, u + 0.28f, 0.4f, 0.08f, MID).Disc(u + 0.14f, 0.13f, 0.05f, 0.125f, LT, 6); // its feet
        if (style == 'B')
        {
            // A square frame, louvred along its length, between square end plates.
            a.Pad(u0 + 0.12f, 0.26f, u1 - 0.12f, 1.14f, 0.1f);
            for (int i = 0; i < fins - 2; i++) { float v = 0.32f + i * 0.76f / (fins - 2); a.Pad(u0 + 0.2f, v + 0.02f, u1 - 0.2f, v + 0.76f / (fins - 2) - 0.03f, 0.19f, MID); }
            foreach (float u in new[] { u0, u1 - 0.12f }) a.Pad(u, 0.18f, u + 0.12f, 1.22f, 0.25f, MID);
            foreach (float u in new[] { 0f, u1 }) a.Pad(u, 0.52f, u + 0.24f, 0.88f, 0.14f);
        }
        else
        {
            a.Turned(true, mid, axis, MID, 32, (0, 0.36f), (0.1f, 0.4f), (u0 - 0.04f, 0.48f), (u0, 0.5f), (u0, 0.6f), (u0 + 0.12f, 0.6f), (u0 + 0.12f, 0.49f),
                (u1 - 0.12f, 0.49f), (u1 - 0.12f, 0.6f), (u1, 0.6f), (u1, 0.5f), (u1 + 0.04f, 0.48f), (run - 0.1f, 0.4f), (run, 0.36f));
            if (style == 'C')
            {
                int rings = (int)MathF.Round((u1 - u0 - 0.24f) / 0.21f);
                a.Finned(true, mid, axis, 0.5f, 0.56f, u0 + 0.12f, u1 - 0.12f, rings, 0.1f, DK);
            }
            else
                for (int i = 0; i < fins; i++)
                {
                    float x = (i - (fins - 1) / 2f) * 0.72f / fins;
                    a.Pad(u0 + 0.17f, mid + x - 0.022f, u1 - 0.17f, mid + x + 0.022f, 0.28f - axis + MathF.Sqrt(0.49f * 0.49f - x * x) + 0.05f);
                }
        }
        if (style == 'C')
            a.Disc(box, 1.2f, 0.2f, 0.2f).Disc(box, 1.2f, 0.13f, 0.25f, LT).Rod(true, 1.28f, 0.16f, 0.055f, box + 0.19f, run);
        else
        {
            a.Pad(box - half, 1.04f, box + half, 1.42f, 0.2f).Pad(box - half + 0.07f, 1.11f, box + half - 0.07f, 1.35f, 0.25f, style == 'B' ? LT : MID);
            if (style == 'B') a.Pad(box + half, 1.22f, run, 1.36f, 0.14f, MID).Pad(box + half, 1.18f, box + half + 0.1f, 1.4f, 0.185f);
            else a.Rod(true, 1.28f, 0.16f, 0.055f, box + half, run, LT).Rod(true, 1.28f, 0.16f, 0.09f, box + half, box + half + 0.1f);
        }
    }

    /// <summary>The generator's back: the end bell round the shaft's bearing, and under it the box its cables leave by.</summary>
    static void EndBell(Sheet.Side back, char style, float q, float h, float deep, int tier)
    {
        var at = back.At(0, 0, q, deep);
        float v = h * 0.575f / q;
        int n = 4 + tier * 2, glands = tier + 1;
        if (style == 'B')
        {
            var b = at.Cut(Octagon(0.28f, v - 0.72f, 1.72f, v + 0.72f, 0.42f), 0.28f);
            b.Stand(Octagon(0.4f, v - 0.6f, 1.6f, v + 0.6f, 0.35f), DK, false, 0.08f);
            b.Spokes(1, v, 0.26f, 0.6f, 4, 0.2f, 0.2f, 0.14f, MathF.PI / 4, MID).Pad(0.72f, v - 0.28f, 1.28f, v + 0.28f, 0.2f, MID).Stand(Octagon(0.84f, v - 0.16f, 1.16f, v + 0.16f, 0.07f), LT, false, 0.26f);
            b.Bolts(1, v, 0.5f, 4 * ((tier + 1) / 2), 0.045f, 0.185f, tier > 2 ? MathF.PI / 8 : 0);
        }
        else
        {
            var b = at.Hole(1, v, 0.72f, 0.28f, n: 32);
            if (style == 'C')
            {
                // Rings one inside another, held by round stays.
                foreach (var (r0, r1) in new[] { (0.56f, 0.68f), (0.37f, 0.47f) }) b.Ring(1, v, r0, r1, r0 > 0.5f ? 0.12f : 0.17f, MID);
                b.Spokes(1, v, 0.16f, 0.6f, n / 2 + 1, 0.06f, 0.06f, 0.22f, MathF.PI / 2).Disc(1, v, 0.2f, 0.17f).Disc(1, v, 0.13f, 0.26f, LT);
            }
            else
                b.Ring(1, v, 0.54f, 0.67f, 0.12f, MID).Spokes(1, v, 0.2f, 0.55f, n, 0.8f / n, 0.56f / n, 0.17f, 0.2f).Disc(1, v, 0.22f, 0.22f, MID).Disc(1, v, 0.1f, 0.262f, LT)
                    .Bolts(1, v, 0.605f, n, 0.035f, 0.165f, 0.2f + MathF.PI / n);
        }
        var box = at.Cut(0.5f, 0.08f, 1.5f, 0.37f, 0.14f);
        if (style != 'C') box.Pad(0.56f, 0.135f, 1.44f, 0.315f, 0.05f, MID);
        for (int i = 0; i < glands; i++)
        {
            float u = 1 + (i - (glands - 1) / 2f) * 0.9f / glands, r = MathF.Min(0.06f, 0.3f / glands), rim = MathF.Min(0.114f, 0.38f / glands);
            if (style == 'B') box.Pad(u - r, 0.225f - r, u + r, 0.225f + r, 0.12f, LT);
            else if (style == 'C') box.Ring(u, 0.225f, rim * 0.6f, rim, 0.07f, MID).Disc(u, 0.225f, rim * 0.5f, 0.12f, LT);
            else box.Disc(u, 0.225f, r, 0.12f, LT);
        }
    }

    /// <summary>The generator's underside, <paramref name="w"/> by <paramref name="d"/>: two skid rails tied across, the engine's oil sump between them with its baffle slots and drain plug.</summary>
    static void Sump(Sheet.Side under, char style, float w, float d, int sumps)
    {
        float end = d - 0.2f;
        var b = under.Cut(0.12f, 0.2f, w - 0.12f, end, 0.19f);
        // A rail at each side, and between two sumps.
        float bay = (w - 0.6f) / sumps;
        for (int r = 0; r <= sumps; r++)
        {
            float u = 0.3f + r * bay;
            if (style == 'C') b.Rod(false, u, 0.115f, 0.1f, 0.2f, end);
            else b.Pad(u - 0.1f, 0.2f, u + 0.1f, end, style == 'B' ? 0.135f : 0.175f, MID);
            if (style == 'B') for (float v = 0.45f; v < end - 0.1f; v += 0.6f) b.Disc(u, v, 0.05f, 0.177f, LT, 6);
        }
        for (int i = 0; i < sumps; i++)
        {
            float v0 = 0.2f, v1 = end, m = 0.3f + (i + 0.5f) * bay, half = bay / 2 - 0.28f;
            foreach (float v in new[] { v0 + 0.12f, v1 - 0.26f }) b.Pad(m - bay / 2 + 0.1f, v, m + bay / 2 - 0.1f, v + 0.14f, 0.1f);
            float s0 = v0 + 0.42f, s1 = v1 - 0.42f, drain = s1 - 0.36f;
            if (style == 'C')
            {
                float r = MathF.Min(half, 0.36f);
                b.Tank(false, m, r + 0.055f, r, s0, s1, DK);
                foreach (float k in new[] { 0.28f, 0.72f }) b.Rod(false, m, r + 0.055f, r + 0.041f, s0 + (s1 - s0) * k - 0.05f, s0 + (s1 - s0) * k + 0.05f, LT);
                continue;
            }
            if (style == 'B') b.Pad(m - half, s0, m + half, s1, 0.06f).Pad(m - half + 0.13f, s0 + 0.13f, m + half - 0.13f, s1 - 0.13f, 0.12f, MID);
            else b.Stand(Octagon(m - half, s0, m + half, s1, 0.15f), DK, false, 0.08f);
            if (style == 'B')
                foreach (float u in new[] { m - half + 0.065f, m + half - 0.065f }) foreach (float v in new[] { s0 + 0.065f, (s0 + s1) / 2, s1 - 0.065f }) b.Disc(u, v, 0.04f, 0.11f, LT, 6);
            float slot = half - 0.14f - (style == 'B' ? 0.06f : 0);
            for (int k = 0; k < 3; k++) { float v = s0 + 0.2f + k * 0.23f * (drain - s0 - 0.3f) / 0.84f; b.Pad(m - slot, v, m + slot, v + 0.07f, style == 'B' ? 0.16f : 0.125f); }
            if (style == 'B') b.Pad(m - 0.13f, drain - 0.13f, m + 0.13f, drain + 0.13f, 0.175f, LT);
            else b.Disc(m, drain, 0.14f, 0.13f, MID).Disc(m, drain, 0.07f, 0.175f, LT, 6);
        }
    }

    // ==================================================================== a capacitor: a bank of cells
    static void CapacitorSides(Sheet s, char style)
    {
        float W = s.TrueW, H = s.TrueH, D = s.TrueD;
        int tier = Math.Clamp(s.Level, 1, 4);
        float p = new[] { 0.6f, 1f, 1.1f, 1.2f }[tier - 1]; // a piece's size beside T2's
        int cells = new[] { 4, 5, 6, 7 }[tier - 1], rows = tier > 2 ? 2 : 1;
        s.Face("+z", "its cells, their charge");

        // Back: the cells' own cans, strapped by two bus bars a row (C's lie across, its bars upright).
        float can = (W - 0.4f * p) / cells, deep = can * 0.42f + 0.055f * p, r = can * 0.42f;
        var back = s.Face("-z", "the cells' cans, bus bars").Cut(0.15f * p, 0.15f * p, W - 0.15f * p, H - 0.15f * p, deep);
        if (style == 'C')
        {
            int lying = (int)MathF.Round((H - 0.4f * p) / can);
            float high = (H - 0.4f * p) / lying, fin = (W - 0.5f * p) / (cells + 2);
            for (int i = 0; i < lying; i++) back.Finned(true, 0.2f * p + (i + 0.5f) * high, deep, MathF.Min(r, high * 0.42f) * 0.78f, MathF.Min(r, high * 0.42f), 0.25f * p, W - 0.25f * p, cells + 2, fin * 0.55f, DK, steps: 12);
            // Each bar on a fin, so none leaves a slit beside it.
            foreach (int k in new[] { 1, cells }) back.Pad(0.25f * p + (k + 0.5f) * fin - 0.09f * p, 0.2f * p, 0.25f * p + (k + 0.5f) * fin + 0.09f * p, H - 0.2f * p, deep - 0.016f, LT);
        }
        else
            for (int j = 0; j < rows; j++)
            {
                float v0 = 0.15f * p + j * (H - 0.3f * p) / rows, tall = (H - 0.3f * p) / rows;
                for (int i = 0; i < cells; i++)
                {
                    float u = 0.2f * p + (i + 0.5f) * can;
                    if (style == 'A') back.Rod(false, u, deep, r, v0 + 0.1f * p, v0 + tall - 0.1f * p);
                    else back.Pad(u - r, v0 + 0.1f * p, u + r, v0 + tall - 0.1f * p, deep * 0.55f, MID).Pad(u - r * 0.6f, v0 + 0.2f * p, u + r * 0.6f, v0 + tall - 0.2f * p, deep * 0.74f);
                }
                foreach (float k in new[] { 0.24f, 0.74f }) back.Pad(0.22f * p, v0 + tall * k - 0.07f * p, W - 0.22f * p, v0 + tall * k + 0.08f * p, deep - 0.016f, LT);
            }

        // Left: what is in a cell, its plates clamped together; a bigger bank shows more stacks side by side.
        float from = deep + 0.06f, to = D - (style == 'A' ? 0.06f : 0.05f) * D - 0.1f * p, across = to - from;
        int stacks = new[] { 1, 1, 2, 3 }[tier - 1];
        var left = s.Face("-x", "a cell's plates, clamped").Cut(from, 0.25f * p, to, H - 0.25f * p, 0.26f * p);
        for (int k = 0; k < stacks; k++)
        {
            float one = across / stacks, u0 = from + k * one + 0.08f * p, u1 = from + (k + 1) * one - 0.08f * p, v0 = 0.25f * p, v1 = H - 0.25f * p;
            if (style == 'C')
            {
                int n = Math.Max(4, (int)MathF.Round((u1 - u0) / (0.155f * p)));
                for (int i = 0; i < n; i++) { float u = u0 + (i + 0.5f) * (u1 - u0) / n; left.Pad(u - 0.04f * p, v0 + 0.15f * p, u + 0.04f * p, v1 - 0.15f * p, 0.15f * p, MID); }
                int clamps = tier > 2 ? 4 : 3;
                for (int i = 0; i < clamps; i++)
                {
                    float v = v0 + (i + 0.5f) * (v1 - v0) / clamps;
                    left.Rod(true, v, 0.13f * p, 0.085f * p, u0 - 0.08f * p, u1 + 0.08f * p, DK);
                }
                continue;
            }
            float step = (style == 'B' ? 0.29f : 0.155f) * p;
            int plates = (int)((v1 - v0 - 0.3f * p) / step);
            for (int i = 0; i < plates; i++)
            {
                float v = (v0 + v1) / 2 + (i - (plates - 1) / 2f) * step, half = (style == 'B' ? 0.1f : 0.04f) * p;
                left.Pad(u0, v - half, u1, v + half, 0.15f * p, MID);
            }
            foreach (float u in new[] { u0 + (u1 - u0) * 0.22f, u0 + (u1 - u0) * 0.78f })
            {
                float half = (style == 'B' ? 0.11f : 0.09f) * p;
                left.Pad(u - half, v0, u + half, v1, 0.2f * p);
                foreach (float v in new[] { v0 + 0.1f * p, v1 - 0.1f * p })
                    if (style == 'B') left.Pad(u - 0.055f * p, v - 0.055f * p, u + 0.055f * p, v + 0.055f * p, 0.243f * p, LT); else left.Disc(u, v, 0.055f * p, 0.243f * p, LT, 6);
            }
        }

        // Right: the insulators its charge comes in and out by, under the cables' bar.
        int posts = new[] { 2, 2, 4, 5 }[tier - 1], sheds = new[] { 5, 7, 9, 11 }[tier - 1];
        float rf = D - to, rb = D - from, gap = (rb - rf) / posts, b = MathF.Min(0.27f * p, gap * 0.4f), bar = H * 0.65f, foot = 0.25f * p, f = b / 0.27f, dr = 0.3f * f + 0.005f;
        var right = s.Face("+x", "insulators, the cables' bar").Cut(rf, foot, rb, H - 0.25f * p, dr);
        for (int i = 0; i < posts; i++)
        {
            float u = rf + (i + 0.5f) * gap, v0 = foot + 0.07f * f, v1 = foot + 0.2f * f;
            if (style == 'B')
            {
                right.Pad(u - b, v0, u + b, v1, 0.16f * f).Pad(u - 0.11f * f, v1, u + 0.11f * f, bar, 0.12f * f, MID);
                for (int k = 0; k < sheds - 1; k++) { float v = v1 + (k + 0.5f) * (bar - v1) / (sheds - 1); right.Pad(u - 0.22f * f, v - 0.28f * (bar - v1) / (sheds - 1), u + 0.22f * f, v + 0.28f * (bar - v1) / (sheds - 1), 0.23f * f, LT); }
            }
            else right.Rod(false, u, dr, b, v0, v1, DK).Rod(false, u, dr, 0.11f * f, v1, bar).Finned(false, u, dr, 0.12f * f, 0.23f * f, v1, bar, style == 'C' ? (sheds + 1) / 2 : sheds, (style == 'C' ? 0.75f : 0.45f) * (bar - v1) / (style == 'C' ? (sheds + 1) / 2 : sheds), LT, (style == 'C' ? 0.13f : 0.16f) * f);
        }
        right.Pad(rf + gap * 0.5f - b * 0.8f, bar, rb - gap * 0.5f + b * 0.8f, bar + 0.22f * p, 0.235f * f, LT);
        for (int i = 0; i < Math.Max(1, posts / 2); i++) { float u = rf + (rb - rf) * (i + 0.5f) / Math.Max(1, posts / 2); right.Pad(u - 0.1f * f, bar + 0.22f * p, u + 0.1f * f, H - 0.25f * p, 0.19f * f, LT); }
        for (int i = 0; i < posts; i++) { float u = rf + (i + 0.5f) * gap; if (style == 'B') right.Pad(u - 0.06f * f, bar + 0.05f * p, u + 0.06f * f, bar + 0.17f * p, 0.287f * f, DK); else right.Disc(u, bar + 0.11f * p, 0.06f * f, 0.287f * f, DK, 6); }

        // Top: the cells' terminals, linked in series.
        int lines = new[] { 2, 2, 6, 6 }[tier - 1];
        float tv = D - deep - 0.06f, su = (W - 0.7f * p) / cells, sv = (tv - 0.18f * p) / lines, post = MathF.Min(su, sv) * 0.42f;
        var top = s.Face("+y", "the cells' terminals, linked").Cut(0.35f * p, 0.18f * p, W - 0.35f * p, tv, 0.165f * p);
        for (int i = 0; i < cells; i++)
            for (int j = 0; j < lines; j++)
            {
                float u = 0.35f * p + (i + 0.5f) * su, v = 0.18f * p + (j + 0.5f) * sv, k = post * 0.34f, link = 0.05f * p;
                if (style == 'B') top.Pad(u - post, v - post, u + post, v + post, 0.06f * p).Pad(u - k, v - k, u + k, v + k, 0.15f * p, LT);
                else if (style == 'C') top.Ring(u, v, post * 0.62f, post, 0.08f * p).Disc(u, v, k * 1.2f, 0.15f * p, LT);
                else top.Disc(u, v, post, 0.06f * p).Disc(u, v, k, 0.15f * p, LT);
                if (i < cells - 1 && i % 2 == j % 2) top.Pad(u, v - link, u + su, v + link, 0.11f * p, LT);
            }

        // Bottom: the cells' feet, standing on two rails a row.
        float bv = deep + 0.04f, depth = D - 0.1f * D - bv, sb = depth / rows, fu = (W - 0.7f * p) / cells;
        var under = s.Face("-y", "the cells' feet on their rails").Cut(0.35f * p, bv, W - 0.35f * p, bv + depth, 0.155f * p);
        for (int j = 0; j < rows; j++)
        {
            float v0 = bv + j * sb, half = fu * 0.38f;
            for (int i = 0; i < cells; i++)
            {
                float u = 0.35f * p + (i + 0.5f) * fu, m = v0 + sb / 2;
                if (style == 'C')
                {
                    // A round foot at each end of the cell, half as wide again as its rail on either side of it, the two tied by a bar.
                    under.Pad(u - 0.05f * p, v0 + sb * 0.22f, u + 0.05f * p, v0 + sb * 0.78f, 0.035f * p, MID);
                    foreach (float v in new[] { v0 + sb * 0.22f, v0 + sb * 0.78f }) under.Disc(u, v, MathF.Min(fu * 0.44f, sb * 0.185f), 0.075f * p);
                }
                else if (style == 'B') under.Pad(u - half, v0 + 0.06f * p, u + half, v0 + sb - 0.06f * p, 0.05f * p);
                else under.Stand(Octagon(u - half, v0 + 0.06f * p, u + half, v0 + sb - 0.06f * p, half * 0.45f), DK, false, 0.05f * p);
                if (style == 'B') under.Pad(u - 0.08f * p, m - 0.08f * p, u + 0.08f * p, m + 0.08f * p, 0.095f * p, LT); else under.Disc(u, m, 0.09f * p, 0.095f * p, LT);
            }
            foreach (float k in new[] { 0.22f, 0.78f })
                if (style == 'C') under.Rod(true, v0 + sb * k, 0.1f * p, 0.045f * p, 0.35f * p, W - 0.35f * p);
                else under.Pad(0.35f * p, v0 + sb * k - 0.08f * p, W - 0.35f * p, v0 + sb * k + 0.08f * p, 0.138f * p, MID);
        }
    }

    // ==================================================================== Life Support A: blower, filters, air tanks
    /// <summary>Life Support's sides: its front named, its own cut <paramref name="front"/> sheet metres deep, which the sides' stop short of.</summary>
    static void LifeSupportSides(Sheet s, string shows, float front)
    {
        float W = s.TrueW, H = s.TrueH, D = s.TrueD;
        int tier = Math.Clamp(s.Level, 1, 3), tanks = tier > 2 ? 3 : 2;
        float p = new[] { 0.5f, 1f, 1.3f }[tier - 1], h = H / p, d = (D - front * D / s.D) / p + 0.1f;
        s.Face("+z", shows);

        // Back: the air tanks, joined at their necks by one valve.
        float pitch = (W / p - 0.4f) / tanks, r = pitch * 0.425f, deep = r + 0.06f;
        bool tubes = tier > 2; // the biggest has its tanks in front
        var back = s.Face("-z", tubes ? "a heat exchanger's tubes" : "the air tanks, joined by a valve").At(0, 0, p).Cut(0.18f, 0.3f, W / p - 0.18f, h - 0.4f, deep);
        float neck = h - 0.64f, tall = neck - 0.26f;
        if (tubes)
        {
            float wide = W / p, hi = h - 0.4f;
            for (int i = 0; i < 9; i++) back.Rod(false, 0.3f + (i + 0.5f) * (wide - 0.6f) / 9, deep - 0.06f, 0.065f, 0.55f, hi - 0.25f, LT);
            foreach (float v in new[] { 0.3f, hi - 0.25f }) back.Pad(0.18f, v, wide - 0.18f, v + 0.25f, deep - 0.05f, MID);
            foreach (float k in new[] { 0.33f, 0.66f }) back.Pad(0.18f, 0.55f + (hi - 0.8f) * k - 0.04f, wide - 0.18f, 0.55f + (hi - 0.8f) * k + 0.04f, 0.15f);
            foreach (var (u, v) in new[] { (0.5f, hi - 0.125f), (wide - 0.5f, 0.425f) }) back.Ring(u, v, 0.05f, 0.1f, deep - 0.016f, LT);
        }
        for (int i = 0; i < (tubes ? 0 : tanks); i++)
        {
            float u = 0.2f + (i + 0.5f) * pitch;
            back.Tank(false, u, deep, r, 0.42f, tall).Rod(false, u, deep * 0.7f, 0.06f, tall - 0.3f, neck, LT);
            foreach (float k in new[] { 0.25f, 0.75f }) { float v = 0.42f + (tall - 0.42f) * k; back.Pad(u - r - 0.014f, v - 0.045f, u + r + 0.014f, v + 0.045f, deep - 0.016f); }
        }
        if (!tubes) back.Rod(true, neck, deep * 0.7f, 0.06f, 0.2f + pitch * 0.5f - 0.06f, 0.2f + pitch * (tanks - 0.5f) + 0.06f, LT);
        for (int i = 1; i < (tubes ? 0 : tanks); i++) back.Disc(0.2f + i * pitch, neck, 0.14f, deep * 0.3f + 0.12f).Disc(0.2f + i * pitch, neck, 0.06f, deep * 0.3f + 0.17f, LT);

        // Left: the clean air's way out, and the tray that catches what it drips.
        float u0 = deep + 0.1f, u1 = d - 0.18f;
        var left = s.Face("-x", "the air outlet, its drip tray").At(0, 0, p);
        left.Cut(u0, 1f, u1, h - 0.45f, 0.2f).Louvre(true, u0, 1.04f, u1, h - 0.49f, (int)MathF.Round((h - 1.53f) / 0.184f));
        left.Cut(u0, 0.35f, u1, 0.8f, 0.1f).Pad(u0 + 0.06f, 0.41f, u1 - 0.06f, 0.74f, 0.042f, MID).Pad((u0 + u1) / 2 - 0.2f, 0.54f, (u0 + u1) / 2 + 0.2f, 0.61f, 0.086f, LT);

        // Right: the blower and its duct up; the biggest has two.
        int blowers = tier > 2 ? 2 : 1;
        float from = D / p - d + 0.2f, across = D / p - deep - 0.12f - from, b = MathF.Min(across / blowers / 1.3f, 1.05f);
        var rec = s.Face("+x", "the blower and its duct").At(0, 0, p).Cut(from, 0.35f, from + across, h - 0.4f, 0.24f);
        for (int i = 0; i < blowers; i++)
        {
            float u = from + (i + 0.5f) * across / blowers - 0.03f * b, v = 0.35f + 0.61f * b, o = h - 0.4f;
            rec.Disc(u, v, 0.5f * b, 0.13f, MID, 32).Pad(u + 0.08f * b, v, u + 0.5f * b, o, 0.13f, MID);
            foreach (float k in new[] { 0.48f, 0.82f }) rec.Pad(u + 0.03f * b, v + (o - v) * k - 0.05f, u + 0.55f * b, v + (o - v) * k + 0.05f, 0.175f);
            rec.Disc(u, v, 0.26f * b, 0.175f).Disc(u, v, 0.1f * b, 0.22f, LT).Bolts(u, v, 0.4f * b, 6, 0.032f, 0.172f, 0.75f);
        }

        // Top: the intake behind its guard.
        float q = W / 2;
        int rings = tier > 2 ? 5 : 4;
        var top = s.Face("+y", "the intake, behind its guard").At(0, 0, q, p).Hole(1, 1, 0.72f, 0.28f, DP, 32);
        top.Spokes(1, 1, 0.1f, 0.65f, 4, 0.07f, 0.07f, 0.18f, MathF.PI / 4);
        for (int i = 0; i < rings; i++) { float at = 0.2f + i * 0.56f / rings; top.Ring(1, 1, at, at + 0.2f / rings, 0.224f, LT); }
        top.Disc(1, 1, 0.12f, 0.267f, MID);

        // Bottom: the pan under it all that gathers the water, and its drain.
        s.Face("-y", "condensate pan, drain").At(0, 0, q, p).Cut(Octagon(0.45f, 0.5f, 1.55f, 1.7f, 0.2f), 0.2f).Stand(Octagon(0.53f, 0.58f, 1.47f, 1.62f, 0.17f), MID, false, 0.05f).Pad(0.95f, 0.62f, 1.05f, 1.115f, 0.1f)
            .Rod(true, 1.25f, 0.12f, 0.06f, 0.62f, 1f, LT).Disc(1, 1.25f, 0.15f, 0.13f).Disc(1, 1.25f, 0.07f, 0.18f, LT, 6);
    }
}
