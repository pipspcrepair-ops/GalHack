using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What the warp and fold drives' other sides show (F8 "A component can be told from any side"): from the owner's approved sheets
/// (F:\Galhack test\f8-device-sides and f8b-drives). Each is drawn 3 m high (the fold drive 6 m), at its own proportions on every tier.
/// </summary>
public static partial class Looks
{
    /// <summary>The middles of <paramref name="n"/> things spread evenly from one end to the other.</summary>
    static float[] Spread(int n, float from, float to) => Enumerable.Range(0, n).Select(i => from + (i + 0.5f) * (to - from) / n).ToArray();

    // ==================================================================== Warp A: coils side by side on one core, across the block
    static void WarpSidesA(Sheet s)
    {
        float q = s.TrueH / 3, w = s.TrueW / q, d = s.TrueD / q, m = d / 2;
        float[] coils = Spread(7, 0.5f, w - 0.5f); // as many as glow in its front
        s.Face("+z", "coils at work");

        var back = s.Face("-z", "the coils, wound on their core").At(0, 0, q).Cut(0.4f, 0.4f, w - 0.4f, 2.6f, 0.6f);
        back.Rod(true, 1.5f, 0.72f, 0.5f, 0.4f, w - 0.4f, DK);
        foreach (float u in coils) back.Rod(true, 1.5f, 0.9f, 0.86f, u - 0.205f, u + 0.205f, LT);
        foreach (float v in new[] { 0.44f, 2.42f }) back.Pad(0.4f, v, w - 0.4f, v + 0.14f, 0.3f, MID);

        var left = s.Face("-x", "the last coil, clamped by four tie rods").At((m - 1.5f) * q, 0, q).Cut(Octagon(0.35f, 0.3f, 2.65f, 2.7f, 0.3f), 0.36f);
        left.Ring(1.5f, 1.5f, 0.58f, 0.98f, 0.18f, LT).Disc(1.5f, 1.5f, 0.36f, 0.12f).Disc(1.5f, 1.5f, 0.2f, 0.2f, MID, 6).Pad(0.99f, 1.41f, 2.01f, 1.59f, 0.09f, MID);
        foreach (float u in new[] { 0.84f, 2.16f })
        {
            left.Pad(u - 0.15f, 0.4f, u + 0.15f, 2.6f, 0.27f, MID);
            foreach (float v in new[] { 0.62f, 2.38f }) left.Disc(u, v, 0.13f, 0.33f, LT, 6);
        }

        var right = s.Face("+x", "power bars into the core").At((m - 1.5f) * q, 0, q).Cut(0.7f, 0.35f, 2.3f, 2.65f, 0.34f);
        foreach (float u in new[] { 0.98f, 1.5f, 2.02f }) right.Pad(u - 0.11f, 1.1f, u + 0.11f, 2.65f, 0.2f, LT);
        foreach (float v in new[] { 1.6f, 2.2f }) right.Pad(0.75f, v, 2.25f, v + 0.14f, 0.29f);
        right.Disc(1.5f, 0.92f, 0.5f, 0.14f).Disc(1.5f, 0.92f, 0.34f, 0.25f, MID).Disc(1.5f, 0.92f, 0.12f, 0.32f, LT, 6);

        var top = s.Face("+y", "coolant pipes, a loop a coil").At(0, (m - 1.5f) * q, q).Cut(0.4f, 0.7f, w - 0.4f, 2.3f, 0.3f);
        foreach (float u in coils) top.Rod(false, u, 0.2f, 0.07f, 1f, 2f, LT).Disc(u, 1.5f, 0.17f, 0.24f, DK);
        foreach (float v in new[] { 0.95f, 2.05f }) top.Rod(true, v, 0.17f, 0.14f, 0.4f, w - 0.4f);

        var under = s.Face("-y", "the coils' undersides between two beams").At(0, (m - 1.5f) * q, q).Cut(0.4f, 0.42f, w - 0.4f, 2.58f, 0.36f);
        foreach (float u in coils) under.Rod(true, 1.5f, 0.95f, 0.8f, u - 0.205f, u + 0.205f, LT);
        foreach (float v in new[] { 0.5f, 2.14f })
        {
            under.Pad(0.4f, v, w - 0.4f, v + 0.36f, 0.28f, MID);
            foreach (float u in Spread(4, 0.4f, w - 0.4f)) under.Disc(u, v + 0.18f, 0.1f, 0.33f, DK, 6);
        }
    }

    // ==================================================================== Warp B: five square windings round the block, front to back
    static void WarpSidesB(Sheet s)
    {
        float q = s.TrueH / 3, w = s.TrueW / q, d = s.TrueD / q;
        float[] coils = Spread(5, 0.45f, d - 0.45f);
        const uint wire = 0x5d6a86;
        s.Face("+z", "its spool-up bar");

        // Each winding: five turns side by side.
        var turns = Enumerable.Range(-2, 5).Select(k => (At: k * 0.155f, Col: k % 2 == 0 ? LT : wire)).ToArray();
        var left = s.Face("-x", "its five windings, strapped down").At(0, 0, q).Cut(0.45f, 0.35f, d - 0.45f, 2.65f, 0.34f);
        foreach (float u in coils) foreach (var (k, col) in turns) left.Rod(false, u + k, 0.17f, 0.085f, 0.35f, 2.65f, col);
        foreach (float v in new[] { 0.8f, 2f })
        {
            left.Pad(0.45f, v, d - 0.45f, v + 0.2f, 0.28f, MID);
            for (int i = 1; i < coils.Length; i++) left.Disc((coils[i - 1] + coils[i]) / 2, v + 0.1f, 0.07f, 0.32f, LT, 6);
        }

        var right = s.Face("+x", "a feed to each winding").At(0, 0, q).Cut(0.45f, 0.35f, d - 0.45f, 2.65f, 0.34f);
        right.Rod(true, 0.72f, 0.2f, 0.17f, 0.45f, d - 0.45f);
        foreach (float u in coils)
        {
            right.Rod(false, u, 0.16f, 0.08f, 0.72f, 1.6f, LT).Ring(u, 0.72f, 0.06f, 0.14f, 0.325f, DK)
                .Pad(u - 0.27f, 1.5f, u + 0.27f, 2.45f, 0.2f, MID);
            foreach (float v in new[] { 1.75f, 2.2f }) right.Disc(u, v, 0.14f, 0.26f, DK).Disc(u, v, 0.06f, 0.32f, LT, 6);
        }

        // Top: one cooling pipe, back and forth over them all.
        var top = s.Face("+y", "the cooling pipe, back and forth over them").At(0, 0, q).Cut(0.35f, 0.45f, w - 0.35f, d - 0.45f, 0.28f);
        float[] runs = Spread(10, 0.5f, d - 0.5f);
        var path = runs.SelectMany((v, i) => new[] { (i % 2 == 0 ? 0.6f : w - 0.6f, v, 0.15f), (i % 2 == 0 ? w - 0.6f : 0.6f, v, 0.15f) }).ToArray();
        path[0].Item1 = 0.35f; path[^1].Item1 = 0.35f;
        top.Hose(0.1f, LT, 0.15f, path);
        foreach (float u in new[] { w / 2 - 0.5f * (w / 3), w / 2 + 0.5f * (w / 3) }) top.Pad(u - 0.08f, 0.45f, u + 0.08f, d - 0.45f, 0.1f);

        // Back: the plug its power comes in by.
        var back = s.Face("-z", "the power coupling").At((w / 2 - 1.5f) * q, 0, q).Hole(1.5f, 1.5f, 1.1f, 0.38f, HB, 32);
        back.Ring(1.5f, 1.5f, 0.82f, 1.02f, 0.2f, MID).Bolts(1.5f, 1.5f, 0.92f, 9, 0.06f, 0.26f, 0.35f).Disc(1.5f, 1.5f, 0.72f, 0.12f);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + i * MathF.Tau / 3, u = 1.5f + 0.38f * MathF.Cos(a), v = 1.5f + 0.38f * MathF.Sin(a);
            back.Ring(u, v, 0.14f, 0.25f, 0.32f, LT).Disc(u, v, 0.08f, 0.28f, AMB);
        }

        var under = s.Face("-y", "the windings on their two skids").At(0, 0, q).Cut(0.35f, 0.45f, w - 0.35f, d - 0.45f, 0.28f);
        foreach (float v in coils) foreach (var (k, col) in turns) under.Rod(true, v + k, 0.2f, 0.085f, 0.35f, w - 0.35f, col);
        foreach (float u in new[] { 0.75f, w - 0.75f })
        {
            under.Pad(u - 0.2f, 0.45f, u + 0.2f, d - 0.45f, 0.21f, MID);
            for (int i = 1; i < coils.Length; i++) under.Disc(u, (coils[i - 1] + coils[i]) / 2, 0.09f, 0.26f, DK, 6);
        }
    }

    // ==================================================================== Warp C: two coil tubes side by side, front to back
    static void WarpSidesC(Sheet s)
    {
        float q = s.TrueH / 3, w = s.TrueW / q, d = s.TrueD / q, mouth = s.TrueD * 0.28f / q; // how far back the front's bores go
        float[] tubes = { w * 0.8f / 3, w * 2.2f / 3 };
        float end = d - mouth - 0.12f; // the flanks' recesses stop short of the bores
        s.Face("+z", "two bores, a core in each");

        var left = s.Face("-x", "a coil tube in its hexagon collars").At(0, 0, q).Cut(0.5f, 0.4f, end, 2.6f, 0.5f);
        left.Rod(true, 1.5f, 0.95f, 0.66f, 0.5f, end, 0xa3aec4);
        foreach (float u in Spread(4, 0.6f, end - 0.1f)) left.Turned(true, 1.5f, 1.0f, DK, 6, (u - 0.2f, 0.84f), (u + 0.2f, 0.84f));
        foreach (float u in Spread(4, 0.6f, end - 0.1f)) left.Turned(true, 1.5f, 1.0f, MID, 6, (u - 0.07f, 0.96f), (u + 0.07f, 0.96f));

        var right = s.Face("+x", "two pumps and the pipe between them").At((d - end) * q, 0, q).Cut(0, 0.4f, end - 0.5f, 2.6f, 0.34f);
        right.Rod(true, 2.2f, 0.17f, 0.13f, 0, end - 0.5f, LT);
        foreach (float u in Spread(2, 0, end - 0.5f))
            right.Rod(false, u + 0.36f, 0.18f, 0.11f, 1.1f, 2.2f, LT).Disc(u, 1.1f, 0.56f, 0.2f, MID, 32).Disc(u, 1.1f, 0.3f, 0.27f).Disc(u, 1.1f, 0.12f, 0.32f, LT, 6).Bolts(u, 1.1f, 0.45f, 8, 0.04f, 0.24f);

        // Beside the bores the hull is thin: a shallow vent on the tube's side, two bolted straps on the pumps'.
        s.Face("-x", "a coil tube in its hexagon collars").At(0, 0, q).Cut(end + 0.2f, 0.6f, d - 0.4f, 2.4f, 0.08f).Louvre(true, end + 0.2f, 0.6f, d - 0.4f, 2.4f, 8, DK, 0.012f);
        var straps = s.Face("+x", "two pumps and the pipe between them").At(0, 0, q).Cut(0.4f, 0.6f, d - end - 0.2f, 2.4f, 0.08f);
        foreach (float v in new[] { 1.05f, 1.95f })
        {
            straps.Pad(0.4f, v - 0.15f, d - end - 0.2f, v + 0.15f, 0.04f, MID);
            foreach (float u in new[] { 0.58f, d - end - 0.38f }) straps.Disc(u, v, 0.07f, 0.06f, LT, 6);
        }

        var back = s.Face("-z", "the tubes' end caps, tied together").At(0, 0, q).Cut(0.15f, 0.4f, w - 0.15f, 2.6f, 0.38f);
        back.Pad(tubes[0], 1.36f, tubes[1], 1.64f, 0.16f, MID);
        foreach (float u in tubes)
            back.Disc(u, 1.5f, 0.6f, 0.2f, DK, 6).Ring(u, 1.5f, 0.3f, 0.46f, 0.28f, 0xa3aec4).Disc(u, 1.5f, 0.18f, 0.35f, LT, 6);

        // Top and bottom: both tubes along the block, under a spine on top, on cradles below.
        var top = s.Face("+y", "both tubes, a spine between them").At(0, 0, q).Cut(0.15f, 0.45f, w - 0.15f, d - 0.5f, 0.3f);
        var under = s.Face("-y", "both tubes in their cradles").At(0, 0, q).Cut(0.15f, 0.5f, w - 0.15f, d - 0.45f, 0.3f);
        foreach (float u in tubes)
        {
            top.Rod(false, u, 0.6f, 0.54f, 0.45f, d - 0.5f, 0xa3aec4);
            foreach (float v in Spread(6, 0.55f, d - 0.6f)) top.Rod(false, u, 0.6f, 0.575f, v - 0.14f, v + 0.14f, DK);
            under.Rod(false, u, 0.66f, 0.56f, 0.5f, d - 0.45f, 0xa3aec4);
        }
        top.Pad(w / 2 - 0.1f, 0.45f, w / 2 + 0.1f, d - 0.5f, 0.24f, MID);
        foreach (float v in Spread(3, 0.5f, d - 0.45f))
        {
            under.Pad(0.15f, v - 0.24f, w - 0.15f, v + 0.24f, 0.24f, MID);
            foreach (float u in new[] { 0.3f, w / 2, w - 0.3f }) under.Disc(u, v, 0.09f, 0.275f, DK, 6);
        }
    }

    // ==================================================================== Fold C: closed all round, three crystals in its front
    static void FoldSidesC(Sheet s)
    {
        float q = s.TrueH / 6;
        var front = s.Face("+z", "three crystals in their sockets").At(0, 0, q);
        for (int i = 0; i < 3; i++)
        {
            const float u = 3;
            float v = 1.3f + i * 1.64f;
            (float, float)[] Cut(float k) => new[] { (u, v - 0.72f * k), (u + 0.95f * k, v), (u, v + 0.72f * k), (u - 0.95f * k, v) };
            front.Cut(Cut(1), 0.45f, DP).Gem(0x8fb0ff, true, Cut(0.8f).Select(p => (p.Item1, p.Item2, 0.4f)).Append((u, v, 0.05f)).ToArray());
        }

        var back = s.Face("-z", "the breech the crystals are loaded by").At(0, 0, q).Cut(Octagon(0.9f, 0.7f, 5.1f, 5.3f, 0.8f), 0.7f);
        foreach (int k in new[] { -1, 1 }) // two leaves, hinged at the sides, meeting down the middle
        {
            back.Stand(new[] { (3 + k * 0.05f, 0.95f), (3 + k * 1.75f, 3f), (3 + k * 0.05f, 5.05f) }, MID, false, 0.34f);
            foreach (float v in new[] { 2.2f, 3.4f })
                back.Pad(3 + MathF.Min(k * 1.1f, k * 2.1f), v, 3 + MathF.Max(k * 1.1f, k * 2.1f), v + 0.4f, 0.46f).Rod(false, 3 + k * 1.86f, 0.24f, 0.13f, v - 0.12f, v + 0.52f, LT);
        }
        back.Ring(3, 3, 0.62f, 0.8f, 0.64f, LT).Spokes(3, 3, 0.2f, 0.66f, 3, 0.16f, 0.16f, 0.6f, MathF.PI / 2, LT).Disc(3, 3, 0.25f, 0.67f, DK, 6);

        var left = s.Face("-x", "field shutters round the crystals, shut").At(0.75f * q, 0, q).Cut(Octagon(0.9f, 0.8f, 3.6f, 5.2f, 0.5f), 0.6f);
        for (int i = 0; i < 4; i++)
        {
            float k0 = 1 - i * 0.24f, k1 = k0 - 0.17f;
            (float, float) P(int c, float k) => (2.25f + (c == 1 ? 1.2f : c == 3 ? -1.2f : 0) * k, 3 + (c == 0 ? 2 : c == 2 ? -2 : 0) * k);
            for (int c = 0; c < 4; c++) left.Stand(new[] { P(c, k0), P((c + 1) % 4, k0), P((c + 1) % 4, k1), P(c, k1) }, i % 2 == 0 ? LT : MID, false, 0.5f - 0.12f * i);
        }

        var right = s.Face("+x", "the screw that clamps them").At(-0.775f * q, 0, q).Cut(2.45f, 0.75f, 5.1f, 5.25f, 0.6f);
        right.Rod(false, 3.775f, 0.5f, 0.3f, 0.75f, 5.25f, LT);
        for (int i = 0; i < 6; i++) foreach (float v in new[] { 0.95f, 3.95f }) right.Rod(false, 3.775f, 0.5f, 0.38f, v + i * 0.2f, v + 0.1f + i * 0.2f, DK);
        right.Disc(3.775f, 3, 0.75f, 0.35f, MID, 6).Disc(3.775f, 3, 0.5f, 0.565f, DK, 6).Pad(2.45f, 2.75f, 3.2f, 3.25f, 0.25f, MID).Pad(4.35f, 2.75f, 5.1f, 3.25f, 0.25f, MID);

        FoldClamps(s, 0.45f);
    }

    /// <summary>A fold drive's top and bottom: the heads of the clamps that hold its crystal, each cut <paramref name="depth"/> in (of 6); B's top is open.</summary>
    static void FoldClamps(Sheet s, float depth, bool top = true)
    {
        float q = s.TrueH / 6, deep = q * depth / 0.45f;
        if (top) s.Face("+y", "the upper clamp's head and tie bars").At(0, 0, q, deep).Hole(3, 3, 2.1f, 0.45f, HB, 6).Spokes(3, 3, 0.7f, 1.8f, 6, 0.4f, 0.28f, 0.2f, 0, MID)
            .Disc(3, 3, 1.1f, 0.14f, DK, 6).Disc(3, 3, 0.72f, 0.3f, LT, 6).Disc(3, 3, 0.34f, 0.42f, DK, 6);

        var under = s.Face("-y", "the lower clamp's socket, four feet").At(0, 0, q, deep).Cut(Octagon(0.9f, 0.9f, 5.1f, 5.1f, 0.8f), 0.45f);
        under.Ring(3, 3, 0.9f, 1.25f, 0.3f, LT, 6).Disc(3, 3, 0.5f, 0.12f, DK, 6);
        foreach (float u in new[] { 1.75f, 4.25f }) foreach (float v in new[] { 1.75f, 4.25f }) under.Disc(u, v, 0.45f, 0.24f, MID).Disc(u, v, 0.28f, 0.43f);
    }
}
