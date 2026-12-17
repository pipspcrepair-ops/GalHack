using System;

namespace GalHack.Structures;

/// <summary>
/// The cargo containers (F8b; owner, 17 Dec: "The top of cargo containers need detail too btw"): A a shipping container, B a braced
/// crate, C a strapped pallet load. Each side shows its own thing, drawn at the block's own size, so a bigger tier has more ribs,
/// boards and panels, not stretched ones. Every side's relief is cut in behind a whole rim, the top's too, so one stands flat on another.
/// </summary>
public static partial class Looks
{
    /// <summary>A container's measures: its tier, a piece's size beside T2's, how deep its sides are cut and how far in from its edges, and its front's opening under (T1, beside) the tier bars.</summary>
    readonly record struct Crate(int Tier, float K, float Deep, float In, float U0, float U1, float V1)
    {
        public static Crate Of(Sheet s, float W, float H)
        {
            int tier = Math.Clamp(s.Level, 1, 4);
            float k = new[] { 0.6f, 1f, 1.2f, 1.4f }[tier - 1], deep = 0.1f * k + 0.002f, edge = deep + 0.04f;
            return new(tier, k, deep, edge, tier == 1 ? 0.36f : edge, W - edge, tier == 1 ? H - edge : H - 0.62f);
        }
    }

    /// <summary>How many pieces <paramref name="pitch"/> apart fill a span, at least <paramref name="least"/>.</summary>
    static int Fill(float span, float pitch, int least = 2) => Math.Max(least, (int)MathF.Round(span / pitch));

    // ==================================================================== a shipping container
    static void CargoA(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        var c = Crate.Of(s, W, H);
        float k = c.K, e = c.Deep, m = c.In;

        // Front: its doors, hung at the sides, two lock rods to a leaf.
        var doors = s.Face("+z", "its doors, their lock rods").Cut(c.U0, m, c.U1, c.V1, e);
        int leaves = c.Tier == 1 ? 1 : 2;
        float leaf = (c.U1 - c.U0) / leaves, hold = m + 0.45f * (c.V1 - m);
        for (int i = 0; i < leaves; i++)
        {
            float a = c.U0 + i * leaf + (i > 0 ? 0.015f * k : 0), b = c.U0 + (i + 1) * leaf - (i < leaves - 1 ? 0.015f * k : 0);
            doors.Pad(a, m, b, c.V1, 0.035f * k, MID);
            foreach (float at in new[] { 0.3f, 0.72f })
            {
                float u = a + at * (b - a), hand = i == 0 ? 1 : -1;
                doors.Rod(false, u, 0.05f * k, 0.024f * k, m, c.V1, LT);
                foreach (float v in new[] { m, hold - 0.2f * k, hold + 0.2f * k, c.V1 - 0.07f * k }) doors.Pad(u - 0.05f * k, v, u + 0.05f * k, v + 0.07f * k, 0.084f * k);
                doors.Pad(MathF.Min(u, u + hand * 0.2f * k), hold + 0.015f * k, MathF.Max(u, u + hand * 0.2f * k), hold + 0.055f * k, 0.082f * k, YEL);
            }
            float hinge = i == 0 ? a : b - 0.06f * k;
            for (int j = 0; j < 3; j++) { float v = m + (0.14f + 0.36f * j) * (c.V1 - m); doors.Pad(hinge, v - 0.05f * k, hinge + 0.06f * k, v + 0.05f * k, 0.06f * k); }
        }
        if (c.Tier > 1) s.Rect("+z", 0.2f + 0.24f * c.Tier, H - 0.42f, W - m, H - 0.28f, YEL);

        // Back: its blind end, ribbed, a vent over the ribs.
        float sill = H * 0.6f;
        var end = s.Face("-z", "its blind end, the vent").Cut(m, m, W - m, H - m, e);
        int slats = Fill(H - m - sill - 0.1f * k, 0.12f * k, 3);
        end.Ribs(false, m, m, W - m, sill, Fill(W - 2 * m, 0.3f * k, 3), e * 0.25f, MID).Pad(m, sill, W - m, sill + 0.1f * k + 0.14f * (H - m - sill - 0.1f * k) / slats, 0.085f * k); // its sill meets the first slat
        end.Pad(m, sill + 0.1f * k, W * 0.24f, H - m, 0.06f * k, MID).Pad(W * 0.76f, sill + 0.1f * k, W - m, H - m, 0.06f * k, MID)
            .Louvre(true, W * 0.24f, sill + 0.1f * k, W * 0.76f, H - m, slats, LT);

        // Left: its long wall, ribbed above and below the yellow band.
        var wall = s.Face("-x", "its ribbed wall");
        int ribs = Fill(D - 2 * m, 0.42f * k);
        foreach (var (v0, v1) in new[] { (m, H * 0.45f), (H * 0.57f, H - m) }) wall.Cut(m, v0, D - m, v1, e).Ribs(false, m, v0, D - m, v1, ribs, e * 0.25f, MID);
        s.Rect("-x", m, H * 0.45f + 0.03f, D - m, H * 0.57f - 0.03f, YEL);

        // Right: a shutter rolls up between two ribbed ends.
        float jamb = D * 0.2f, drum = H - m - 0.2f * k;
        var right = s.Face("+x", "a roll-up shutter");
        foreach (float u in new[] { m, D - jamb + 0.03f }) right.Cut(u, m, u + jamb - 0.03f - m, H - m, e * 0.7f).Ribs(false, u, m, u + jamb - 0.03f - m, H - m, Fill(jamb - m, 0.27f * k, 1), e * 0.2f, MID);
        var roll = right.Cut(jamb + 0.03f, m, D - jamb - 0.03f, H - m, e);
        roll.Ribs(true, jamb + 0.03f, m + 0.1f * k, D - jamb - 0.03f, drum, Fill(drum - m, 0.11f * k, 4), 0.05f * k, LT).Pad(jamb + 0.03f, drum, D - jamb - 0.03f, H - m, 0.085f * k);
        foreach (float u in new[] { jamb + 0.03f, D - jamb - 0.03f - 0.07f * k }) roll.Pad(u, m, u + 0.07f * k, drum, 0.08f * k);
        roll.Pad(jamb + 0.03f, m, D - jamb - 0.03f, m + 0.1f * k, 0.07f * k).Pad(D / 2 - 0.2f * k, m + 0.04f * k, D / 2 + 0.2f * k, m + 0.08f * k, 0.085f * k, YEL);

        // Top: the roof's ribs, a walkway along them to the hatch, and a twist-lock socket in each corner, all under the rim.
        float lane = 0.26f * k, cast = m + lane / 2, hatch = D - m - lane - 0.36f * k, mid = W / 2;
        var roof = s.Face("+y", "its roof, the walkway and hatch").Cut(m, m, W - m, D - m, e);
        roof.Ribs(true, m, m + lane, W - m, D - m - lane, Fill(D - 2 * m - 2 * lane, 0.27f * k), e * 0.4f, MID);
        foreach (float v in new[] { m, D - m - lane }) roof.Pad(m + lane, v, W - m - lane, v + lane, 0.05f * k, MID);
        foreach (float u in new[] { cast, W - cast }) foreach (float v in new[] { cast, D - cast }) roof.Ring(u, v, 0.055f * k, 0.12f * k, 0.088f * k, LT, 8);
        roof.Pad(mid - 0.13f * k, m + lane, mid + 0.13f * k, hatch - 0.36f * k, 0.068f * k);
        int cleats = Fill(hatch - 0.36f * k - m - lane, 0.2f * k);
        for (int i = 0; i < cleats; i++) { float v = m + lane + (i + 0.5f) * (hatch - 0.36f * k - m - lane) / cleats; roof.Pad(mid - 0.1f * k, v - 0.025f * k, mid + 0.1f * k, v + 0.025f * k, 0.08f * k, LT); }
        roof.Pad(mid - 0.36f * k, hatch - 0.36f * k, mid + 0.36f * k, hatch + 0.36f * k, 0.068f * k).Ring(mid, hatch, 0.23f * k, 0.3f * k, 0.088f * k, LT).Disc(mid, hatch, 0.23f * k, 0.078f * k, MID)
            .Spokes(mid, hatch, 0, 0.17f * k, 3, 0.045f * k, 0.045f * k, 0.087f * k, MathF.PI / 6, YEL);

        // Bottom: cross beams, two fork tunnels through them, the same sockets.
        var under = s.Face("-y", "its cross beams, the fork tunnels").Cut(m, m, W - m, D - m, e);
        int beams = Fill(D - 2 * m - 2 * lane, 0.36f * k, 3);
        for (int i = 0; i < beams; i++) { float v = m + lane + (i + 0.5f) * (D - 2 * m - 2 * lane) / beams; under.Pad(m, v - 0.07f * k, W - m, v + 0.07f * k, 0.06f * k, MID); }
        foreach (float v in new[] { D * 0.36f, D * 0.64f })
            under.Pad(m, v - 0.17f * k, W - m, v + 0.17f * k, 0.068f * k, HW).Pad(m, v - 0.17f * k, W - m, v - 0.11f * k, 0.088f * k, LT).Pad(m, v + 0.11f * k, W - m, v + 0.17f * k, 0.088f * k, LT);
        foreach (float u in new[] { cast, W - cast }) foreach (float v in new[] { cast, D - cast }) under.Ring(u, v, 0.055f * k, 0.12f * k, 0.088f * k, LT, 8);
    }

    // ==================================================================== a braced crate
    static void CargoB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        var c = Crate.Of(s, W, H);
        float k = c.K, e = c.Deep, m = c.In, f = 0.12f * k, half = f / 2; // f: a frame's bar
        foreach (string face in new[] { "+z", "-z", "+x", "-x" })
        {
            float w = face[1] == 'z' ? W : D;
            s.Rect(face, 0, 0, w, 0.08f * k, DP); s.Rect(face, 0, H - 0.08f * k, w, H, DP);
        }
        // A frame round an opening, its bars bolted at the corners.
        void Framed(Sheet.Rec at, float u0, float v0, float u1, float v1)
        {
            at.Pad(u0, v0, u1, v0 + f, 0.085f * k).Pad(u0, v1 - f, u1, v1, 0.085f * k).Pad(u0, v0 + f, u0 + f, v1 - f, 0.085f * k).Pad(u1 - f, v0 + f, u1, v1 - f, 0.085f * k);
            foreach (float u in new[] { u0 + half, u1 - half }) foreach (float v in new[] { v0 + half, v1 - half }) at.Disc(u, v, 0.03f * k, 0.092f * k, LT, 6);
        }

        // Front: one brace across its lid, the catches and the yellow plate either side of it.
        var lid = s.Face("+z", "its lid, braced, two catches").Cut(c.U0, m, c.U1, c.V1, e);
        lid.Pad(c.U0 + f, m + f, c.U1 - f, c.V1 - f, 0.03f * k, MID).Bar(c.U0 + half, m + half, c.U1 - half, c.V1 - half, 0.1f * k, 0.1f * k, 0.07f * k);
        Framed(lid, c.U0, m, c.U1, c.V1);
        float lw = c.U1 - c.U0, lh = c.V1 - m;
        lid.Pad(c.U0 + lw * 0.62f, m + f + 0.04f * k, c.U1 - f - 0.04f * k, m + lh * 0.36f, 0.05f * k, YEL);
        foreach (float v in new[] { 0.56f, 0.74f })
            lid.Pad(c.U0 + f, m + lh * v - 0.05f * k, c.U0 + f + 0.16f * k, m + lh * v + 0.05f * k, 0.06f * k, LT);

        // Back: two braces crossing, plated where they meet.
        var back = s.Face("-z", "a cross of braces").Cut(m, m, W - m, H - m, e);
        back.Bar(m + half, m + half, W - m - half, H - m - half, 0.1f * k, 0.1f * k, 0.065f * k, MID).Bar(m + half, H - m - half, W - m - half, m + half, 0.1f * k, 0.1f * k, 0.07f * k);
        Framed(back, m, m, W - m, H - m);
        back.Disc(W / 2, H / 2, 0.2f * k, 0.08f * k, MID, 8).Bolts(W / 2, H / 2, 0.13f * k, 4, 0.03f * k, 0.091f * k, MathF.PI / 4);

        // Left: a truss, its braces leaning in turn.
        var truss = s.Face("-x", "a truss").Cut(m, m, D - m, H - m, e);
        const int bays = 3;
        float bay = (D - 2 * m) / bays;
        for (int i = 0; i < bays; i++)
        {
            float a = m + i * bay, b = a + bay;
            truss.Bar(a + half, i % 2 == 0 ? m + half : H - m - half, b - half, i % 2 == 0 ? H - m - half : m + half, 0.09f * k, 0.09f * k, 0.07f * k, MID);
            if (i > 0) truss.Pad(a - half, m + f, a + half, H - m - f, 0.085f * k);
        }
        Framed(truss, m, m, D - m, H - m);

        // Right: pressed panels above and below, a yellow rail to lift by along the middle.
        var pressed = s.Face("+x", "pressed panels, its lifting rail").Cut(m, m, D - m, H - m, e);
        int panels = Fill(D - 2 * m, 0.62f * k, 3);
        float one = (D - 2 * m) / panels, belt = 0.13f * k, gap = MathF.Max(0.03f * k, 0.024f);
        for (int i = 0; i < panels; i++)
            foreach (var (v0, v1) in new[] { (m, H / 2 - belt), (H / 2 + belt, H - m) })
            {
                float a = m + i * one + gap, b = m + (i + 1) * one - gap;
                pressed.Pad(a, v0 + gap, b, v1 - gap, 0.05f * k, MID).Pad(a + 0.09f * k, v0 + 0.12f * k, b - 0.09f * k, v1 - 0.12f * k, 0.08f * k, LT);
            }
        pressed.Rod(true, H / 2, 0.037f * k, 0.026f * k, m, D - m, YEL);
        for (int i = 0; i <= panels; i++) { float u = Math.Clamp(m + i * one, m + 0.05f * k, D - m - 0.05f * k); pressed.Pad(u - 0.05f * k, H / 2 - 0.06f * k, u + 0.05f * k, H / 2 + 0.06f * k, 0.09f * k); }

        // Top: the lifting beam down its middle and across, and an eye sunk in each quarter, all under the rim.
        var top = s.Face("+y", "its lifting beams, four sunk eyes").Cut(m, m, W - m, D - m, e);
        float uc = W / 2, vc = D / 2;
        top.Pad(m + f, m + f, W - m - f, D - m - f, 0.025f * k, MID);
        top.Pad(uc - 0.09f * k, m + f, uc + 0.09f * k, D - m - f, 0.075f * k).Pad(m + f, vc - 0.09f * k, uc - 0.09f * k, vc + 0.09f * k, 0.075f * k).Pad(uc + 0.09f * k, vc - 0.09f * k, W - m - f, vc + 0.09f * k, 0.075f * k);
        Framed(top, m, m, W - m, D - m);
        top.Disc(uc, vc, 0.16f * k, 0.084f * k, MID, 8).Ring(uc, vc, 0.06f * k, 0.11f * k, 0.092f * k, LT);
        foreach (float u in new[] { (m + f + uc - 0.09f * k) / 2, W - (m + f + uc - 0.09f * k) / 2 })
            foreach (float v in new[] { (m + f + vc - 0.09f * k) / 2, D - (m + f + vc - 0.09f * k) / 2 })
                top.Ring(u, v, 0.07f * k, 0.105f * k, 0.06f * k, LT).Pad(u - 0.085f * k, v - 0.02f * k, u + 0.085f * k, v + 0.02f * k, 0.08f * k, YEL);

        // Bottom: its skids, tied across.
        var under = s.Face("-y", "its skids").Cut(m, m, W - m, D - m, e);
        int skids = c.Tier > 2 ? 4 : 3, ties = Fill(D - 2 * m, 0.7f * k);
        for (int i = 0; i < ties; i++) { float v = m + (i + 0.5f) * (D - 2 * m) / ties; under.Pad(m, v - 0.08f * k, W - m, v + 0.08f * k, 0.05f * k, MID); }
        for (int i = 0; i < skids; i++)
        {
            float u = m + 0.12f * k + i * (W - 2 * m - 0.24f * k) / (skids - 1);
            under.Pad(u - 0.08f * k, m + 0.05f * k, u + 0.08f * k, D - m - 0.05f * k, 0.083f * k);
            for (int j = 0; j < ties; j++) under.Disc(u, m + (j + 0.5f) * (D - 2 * m) / ties, 0.035f * k, 0.092f * k, LT, 6);
        }
    }

    // ==================================================================== a strapped load
    static void CargoC(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        var c = Crate.Of(s, W, H);
        float k = c.K, e = c.Deep, m = c.In, half = 0.07f * k, q = MathF.Max(0.02f * k, 0.022f); // q: a piece's gap to its neighbour's edge
        // The straps, right round it; between them, and past the end ones, its panels.
        int straps = c.Tier > 2 ? 4 : 3;
        var at = new float[straps];
        for (int i = 0; i < straps; i++)
        {
            at[i] = D * (i + 0.5f) / straps;
            foreach (string face in new[] { "+x", "-x" }) s.Rect(face, at[i] - half, 0, at[i] + half, H, YEL);
            foreach (string face in new[] { "+y", "-y" }) s.Rect(face, 0, at[i] - half, W, at[i] + half, YEL);
        }
        var between = new (float A, float B)[straps + 1];
        for (int i = 0; i <= straps; i++) between[i] = (i == 0 ? m : at[i - 1] + half + 0.03f, i == straps ? D - m : at[i] - half - 0.03f);

        // Front: its hatch, dogged down round the rim, a yellow bar to pull it by.
        var front = s.Face("+z", "its hatch, dogged down").Cut(c.U0, m, c.U1, c.V1, e);
        float hu = (c.U0 + c.U1) / 2, hv = (m + c.V1) / 2, lw = c.U1 - c.U0, lh = c.V1 - m, g = 0.08f * k;
        front.Pad(c.U0 + g, m + g, c.U1 - g, c.V1 - g, 0.04f * k, MID).Pad(c.U0 + 2.2f * g, m + 2.2f * g, c.U1 - 2.2f * g, c.V1 - 2.2f * g, 0.055f * k);
        foreach (float p in new[] { 0.25f, 0.75f })
        {
            foreach (float u in new[] { c.U0, c.U1 - 1.6f * g }) front.Pad(u, m + lh * p - 0.05f * k, u + 1.6f * g, m + lh * p + 0.05f * k, 0.08f * k, LT);
            foreach (float v in new[] { m, c.V1 - 1.6f * g }) front.Pad(c.U0 + lw * p - 0.05f * k, v, c.U0 + lw * p + 0.05f * k, v + 1.6f * g, 0.08f * k, LT);
            front.Pad(c.U0 + lw * p - 0.04f * k, hv - 0.05f * k, c.U0 + lw * p + 0.04f * k, hv + 0.05f * k, 0.08f * k, LT);
        }
        front.Pad(c.U0 + lw * 0.25f, hv - 0.03f * k, c.U0 + lw * 0.75f, hv + 0.03f * k, 0.09f * k, YEL);

        // Back: boxes under a cargo net hooked to its rim.
        var net = s.Face("-z", "boxes under a net").Cut(m, m, W - m, H - m, e);
        int rows = Fill(H - 2 * m, 0.5f * k), cols = Fill(W - 2 * m, 0.6f * k), knots = cols * 2, lines = rows * 2; // two cords a box, so none runs along its edge
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                float u = m + i * (W - 2 * m) / cols, v = m + j * (H - 2 * m) / rows;
                net.Pad(u + q, v + q, u + (W - 2 * m) / cols - q, v + (H - 2 * m) / rows - q, (i + j) % 2 == 0 ? 0.05f * k : 0.03f * k, (i + j) % 2 == 0 ? MID : DK);
            }
        for (int i = 0; i < knots; i++) { float u = m + (i + 0.5f) * (W - 2 * m) / knots; net.Pad(u - 0.014f * k, m, u + 0.014f * k, H - m, 0.07f * k, LT); }
        for (int j = 0; j < lines; j++)
        {
            float v = m + (j + 0.5f) * (H - 2 * m) / lines;
            net.Pad(m, v - 0.014f * k, W - m, v + 0.014f * k, 0.075f * k, LT);
            foreach (float u in new[] { m, W - m - 0.07f * k }) net.Pad(u, v - 0.03f * k, u + 0.07f * k, v + 0.03f * k, 0.085f * k, YEL);
        }

        // Left, right, top and bottom: what lies between the straps.
        Sheet.Side left = s.Face("-x", "padded panels, buttoned"), right = s.Face("+x", "tie-down rails"), top = s.Face("+y", "its lid, tie-down rings, ratchets"), under = s.Face("-y", "a pallet's boards and bearers");
        foreach (var (a, b) in between)
        {
            var pad = left.Cut(a, m, b, H - m, e);
            int tall = Fill(H - 2 * m, 0.42f * k), wide = Fill(b - a, 0.5f * k, 1);
            for (int j = 0; j < tall; j++)
                for (int i = 0; i < wide; i++)
                {
                    float u0 = a + i * (b - a) / wide, u1 = u0 + (b - a) / wide, v0 = m + j * (H - 2 * m) / tall, v1 = v0 + (H - 2 * m) / tall, r = MathF.Min(0.06f * k, (u1 - u0) * 0.3f);
                    pad.Pad(u0 + q, v0 + q, u1 - q, v1 - q, 0.055f * k, MID).Pad(u0 + 2.5f * q, v0 + 2.5f * q, u1 - 2.5f * q, v1 - 2.5f * q, 0.075f * k).Disc((u0 + u1) / 2, (v0 + v1) / 2, r * 0.6f, 0.09f * k, LT);
                }

            var rail = right.Cut(a, m, b, H - m, e);
            int rails = Fill(H - 2 * m, 0.5f * k), holes = Fill(b - a, 0.16f * k, 1);
            for (int j = 0; j < rails; j++)
            {
                float v = m + (j + 0.5f) * (H - 2 * m) / rails;
                rail.Pad(a, v - 0.09f * k, b, v + 0.09f * k, 0.05f * k, MID).Pad(a, v - 0.09f * k, b, v - 0.055f * k, 0.075f * k, LT).Pad(a, v + 0.055f * k, b, v + 0.09f * k, 0.075f * k, LT);
                for (int i = 0; i < holes; i++) { float u = a + (i + 0.5f) * (b - a) / holes; rail.Disc(u, v, 0.035f * k, 0.062f * k, HB, 8); }
            }

            var lid = top.Cut(m, D - b, W - m, D - a, e);
            float v2 = D - (a + b) / 2, span = (b - a) / 2, ring = MathF.Min(0.12f * k, span * 0.8f);
            lid.Pad(m + 0.36f * k, D - b, W - m - 0.36f * k, D - a, 0.04f * k, MID);
            foreach (float u in new[] { m + 0.18f * k, W - m - 0.18f * k }) lid.Ring(u, v2, ring * 0.6f, ring, 0.06f * k, LT).Pad(u - ring * 0.8f, v2 - 0.022f * k, u + ring * 0.8f, v2 + 0.022f * k, 0.085f * k);
            int slats = Fill(W - 2 * m - 0.72f * k, 0.3f * k, 1);
            for (int i = 0; i < slats; i++) { float u = m + 0.36f * k + (i + 0.5f) * (W - 2 * m - 0.72f * k) / slats; lid.Pad(u - 0.07f * k, D - b, u + 0.07f * k, D - a, 0.07f * k); }

            var board = under.Cut(m, a, W - m, b, e);
            int boards = Fill(b - a, 0.3f * k, 1), bearers = c.Tier > 2 ? 4 : 3;
            for (int i = 0; i < boards; i++) { float v = a + i * (b - a) / boards; board.Pad(m, v + q, W - m, v + (b - a) / boards - q, 0.025f * k, MID); } // set well up, the bearers standing down from them
            for (int i = 0; i < bearers; i++) { float u = m + 0.1f * k + i * (W - 2 * m - 0.2f * k) / (bearers - 1); board.Pad(u - 0.1f * k, a, u + 0.1f * k, b, 0.085f * k); }
        }
        // A ratchet let into each strap on the lid.
        foreach (float z in at)
            top.Cut(W / 2 - 0.13f * k, D - z - 0.05f * k, W / 2 + 0.13f * k, D - z + 0.05f * k, 0.06f * k).Pad(W / 2 - 0.13f * k, D - z - 0.05f * k, W / 2 - 0.02f * k, D - z + 0.05f * k, 0.035f * k).Rod(false, W / 2 + 0.06f * k, 0.035f * k, 0.022f * k, D - z - 0.05f * k, D - z + 0.05f * k, LT);
    }
}
