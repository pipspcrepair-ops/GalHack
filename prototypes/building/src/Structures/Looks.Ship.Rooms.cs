using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The ship's furniture, second part (T7.40): what a lounge, a washroom and a hall hold. Each stands on the same body as the tables, desks, chairs and beds
/// (<see cref="Stand"/>), upright or a keel, so the whole set changes its feet in one place.
/// </summary>
public static partial class Looks
{
    const uint STEELY = 0x9aa1a6;

    /// <summary>
    /// A closed body from the floor up to <paramref name="y1"/> on a dark foot set back under it, never out past it, or with no foot (<paramref name="bare"/>). A keel's front (and its back, where it stands free) is drawn in towards the
    /// floor by <paramref name="draw"/>, and so are its ends; an end that joins its neighbour's runs on straight.
    /// </summary>
    static void Stand(Sheet s, bool keel, float x0, float x1, float z0, float z1, float y1, float draw = 0.14f, bool minus = false, bool plus = false, bool free = false, uint col = MOULD, float ends = 0.09f, bool bare = false)
    {
        float foot = bare ? 0 : keel ? 0.045f : 0.06f, fz = keel ? draw : 0, fx = keel ? ends : 0, k = keel ? 0.03f : 0.04f;
        float a = x0 + (minus ? 0 : fx), b = x1 - (plus ? 0 : fx), c = z0 + (free ? fz : 0), d = z1 - fz;
        if (!bare) s.Box(minus ? a : a + k, 0, free ? c + k : c, plus ? b : b - k, foot, d - k, KICK);
        Vector3[] Ring(float l, float n, float r, float f, float y) => new[] { (l, n, 1, 1, !minus && free), (r, n, -1, 1, !plus && free), (r, f, -1, -1, !plus), (l, f, 1, -1, !minus) }
            .SelectMany(p => p.Item5 ? new[] { new Vector3(p.Item1 + p.Item3 * 0.025f, y, p.Item2), new Vector3(p.Item1, y, p.Item2 + p.Item4 * 0.025f) } : new[] { new Vector3(p.Item1, y, p.Item2) }).ToArray();
        Painted(s, () => s.Hull(col, Ring(a, c, b, d, foot).Concat(Ring(x0, z0, x1, z1, y1)).ToArray()));
    }

    // ==================================================================== SITTING
    /// <summary>A hall's bench: a padded seat 0.45 up on its body, no back, where the first style's seat is; like neighbours run on as one.</summary>
    static void ShipBench(Sheet s, bool keel)
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.04f, x1 = plus ? 1 : 0.96f;
        Stand(s, keel, x0, x1, 0.5f, 1.0f, 0.385f, 0.11f, minus, plus, free: true);
        s.Hull(PAD, Cut(minus ? 0 : 0.06f, 0.385f, 0.52f, plus ? 1 : 0.94f, 0.45f, 0.98f, 0.014f, false));
    }

    /// <summary>
    /// A sofa: a seat a sleeper sinks back into, its back against its cells' back, an arm at each end of a run. Each metre has its own two cushions, so a run
    /// shows its places.
    /// </summary>
    static void ShipSofa(Sheet s, bool keel)
    {
        var (minus, plus) = Run(s);
        Stand(s, keel, 0, 1, 0, 0.92f, 0.30f, 0.16f, true, true); // (its ends straight down, so a table let in among its places joins it)
        float x0 = minus ? 0 : 0.15f, x1 = plus ? 1 : 0.85f;
        Painted(s, () =>
        {
            s.Prism(new[] { (0.30f, 0f), (0.88f, 0f), (0.88f, 0.10f), (0.865f, 0.125f), (0.30f, 0.23f) }, x0, x1, MOULD);
            foreach (var (end, x) in new[] { (!minus, 0f), (!plus, 0.85f) })
                if (end) s.Prism(new[] { (0.30f, 0f), (0.88f, 0f), (0.88f, 0.10f), (0.60f, 0.24f), (0.60f, 0.90f), (0.58f, 0.92f), (0.30f, 0.92f) }, x, x + 0.15f, MOULD);
        });
        foreach (var (end, x) in new[] { (!minus, 0f), (!plus, 0.85f) })
            if (end) s.Box(x + 0.02f, 0.60f, 0.27f, x + 0.13f, 0.615f, 0.88f, PADL); // a pad along each arm
        s.Hull(PAD, Cut(x0, 0.30f, 0.235f, x1, 0.45f, 0.95f, 0.022f, false)); // (right up to an arm, or its neighbour's, so nothing pale shows in the joint)
        // the cushion one leans on, standing on the seat and lying against the back
        Vector3 At(float x, float y, float off) => new(x, y, 0.23f - (y - 0.30f) * (0.105f / 0.565f) + off);
        const float c = 0.02f;
        s.Hull(PADL, new[] { x0, x1 }.SelectMany((x, i) => new[] { At(x, 0.45f, 0), At(x, 0.82f, 0), At(x, 0.45f, 0.10f), At(x, 0.80f, 0.075f), At(x + (i == 0 ? c : -c), 0.45f, 0.125f), At(x + (i == 0 ? c : -c), 0.78f, 0.095f) }).ToArray());
    }

    /// <summary>The table built in among a sofa's places: as deep as the sofa, level with its arms, a tray let into its top and a drawer under it.</summary>
    static void SofaTable(Sheet s, bool keel)
    {
        Stand(s, keel, 0, 1, 0, 0.92f, 0.30f, 0.16f, true, true); // (the sofa's own body below, and straight up as its arms are above)
        Painted(s, () => s.Box(0, 0.30f, 0, 1, 0.56f, 0.88f, MOULD));
        Front(s, (0, 0.30f, 0, 1, 0.56f, 0.88f), 0.012f, 0.02f, 0.988f, 0.175f, (0.33f, 0.19f, 0.67f, 0.232f)); // the drawer under its top, its grip above it
        Painted(s, () => s.Box(0, 0.56f, 0, 1, 0.60f, 0.92f, MOULD));
        Painted(s, () => s.Recess(new Sheet.Hollow("+y", R(0.10f, 0.10f, 0.90f, 0.60f), 0.012f, KICK, INLAY)));
        s.Plane(0, 0.56f, 0, 1, 0.60f, 0.92f);
        s.Rect("+z", 0, 0.012f, 1, 0.022f, GROOVE);
        s.Fine = true;
        s.Frustum(1, 0.30f, 0.52f, 0.035f, 0.04f, 0.588f, 0.675f, CERAMIC, 14);
        s.Fine = false;
    }

    /// <summary>A low table, 0.42 high and 0.6 wide, nearer the side it is placed from: a metre is left to walk between it and a sofa.</summary>
    static void LowTable(Sheet s, float W, float D, bool keel)
    {
        float z1 = D - 0.05f, z0 = z1 - 0.6f;
        Painted(s, () => Mould(s, 0.05f, 0.36f, z0, W - 0.05f, 0.42f, z1, 0.014f, MOULD, low: true));
        s.Plane(0.05f, 0.36f, z0, W - 0.05f, 0.42f, z1);
        Painted(s, () => s.Rect("+y", 0.04f, 0.04f, W - 0.14f, 0.56f, INLAY));
        foreach (float u in Enumerable.Range(1, Math.Max(0, (int)MathF.Round(W) - 1))) s.Rect("+y", u - 0.054f, 0.04f, u - 0.046f, 0.56f, KICK);
        s.Box(0.16f, 0.33f, z0 + 0.08f, W - 0.16f, 0.36f, z1 - 0.08f, KICK);
        Stand(s, keel, 0.20f, W - 0.20f, z0 + 0.11f, z1 - 0.11f, 0.33f, 0.07f, free: true, ends: 0.16f);
    }

    // ==================================================================== KEEPING THINGS
    /// <summary>A front let into the last body's face with a dark grip to pull it by.</summary>
    static void Front(Sheet s, (float X0, float Y0, float Z0, float X1, float Y1, float Z1) body, float u0, float v0, float u1, float v1, (float U0, float V0, float U1, float V1) grip)
    {
        void Body() => s.Plane(body.X0, body.Y0, body.Z0, body.X1, body.Y1, body.Z1);
        Body();
        LetIn(s, "+z", u0, v0, u1, v1, MOULD, GROOVE, 0.006f);
        Body();
        s.Recess(new Sheet.Hollow("+z", R(grip.U0, grip.V0, grip.U1, grip.V1), 0.022f, KICK, KICK));
        Body();
    }

    /// <summary>A low cabinet, 0.6 high, its width its cell's so a row of them is one: two doors under a dark top.</summary>
    static void ShipCabinet(Sheet s, bool keel)
    {
        Stand(s, keel, 0, 1, 0, 0.44f, 0.14f, 0.08f, true, true);
        Painted(s, () => s.Box(0, 0.14f, 0, 1, 0.56f, 0.44f, MOULD));
        foreach (var (u0, u1) in new[] { (0.012f, 0.494f), (0.506f, 0.988f) }) Front(s, (0, 0.14f, 0, 1, 0.56f, 0.44f), u0, 0.03f, u1, 0.33f, (u0 + 0.15f, 0.345f, u1 - 0.15f, 0.385f));
        Painted(s, () => s.Box(0, 0.56f, 0, 1, 0.60f, 0.455f, INLAY));
    }

    /// <summary>A locker: one tall door on a closed body 0.53 deep, vents at its head, a long grip at hand height and a thin light over it. No marks (owner, 25 Dec).</summary>
    static void ShipLocker(Sheet s, bool keel)
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.03f, x1 = plus ? 1 : 0.97f;
        Stand(s, keel, x0, x1, 0, LockerFace, 0.16f, 0.09f, minus, plus);
        Painted(s, () => s.Box(x0, 0.16f, 0, x1, 1.9f, LockerFace, MOULD));
        var body = (x0, 0.16f, 0f, x1, 1.9f, LockerFace);
        void Face() => s.Plane(body.x0, body.Item2, body.Item3, body.x1, body.Item5, body.LockerFace);
        Face();
        foreach (var (u0, v0, u1, v1) in new[] { (0.07f, 0.05f, 0.93f, 0.056f), (0.07f, 1.684f, 0.93f, 1.69f), (0.07f, 0.056f, 0.076f, 1.684f), (0.924f, 0.056f, 0.93f, 1.684f) }) s.Rect("+z", u0 - x0, v0, u1 - x0, v1, KICK); // the door's joint
        s.Recess(new Sheet.Hollow("+z", R(0.771f - x0, 0.70f, 0.839f - x0, 1.10f), 0.03f, KICK, KICK)).Stand(R(0.795f - x0, 0.74f, 0.815f - x0, 1.06f), STEELY); // a bar standing in its cup
        for (int k = 0; k < 4; k++) { Face(); s.Recess(new Sheet.Hollow("+z", R(0.30f - x0, 1.44f + k * 0.05f, 0.70f - x0, 1.46f + k * 0.05f), 0.015f, KICK, KICK)); }
        s.Plane(x0, 0.16f, 0, x1, 1.9f, LockerFace);
        s.Rect("+z", 0.785f - x0, 1.13f, 0.825f - x0, 1.145f, CYN, true);
    }

    /// <summary>A chest: a moulded case with its lid's joint all round, two catches and a hold let into each end.</summary>
    static void ShipChest(Sheet s, bool keel)
    {
        Stand(s, keel, 0.09f, 0.91f, 0, 0.44f, 0.30f, 0.06f, ends: 0.05f, bare: true); // (small, and picked up and put down: it stands on its own floor)
        s.Box(0.10f, 0.30f, 0, 0.90f, 0.322f, 0.418f, KICK);
        Painted(s, () => Mould(s, 0.09f, 0.322f, 0, 0.91f, 0.46f, 0.44f, 0.022f, MOULD));
        s.Plane(0.09f, 0.322f, 0, 0.91f, 0.46f, 0.44f);
        s.Rect("+y", 0.06f, 0.06f, 0.76f, 0.38f, INLAY);
        Trim(s, () => { foreach (float x in new[] { 0.24f, 0.68f }) { s.Box(x, 0.27f, 0.44f, x + 0.08f, 0.36f, 0.455f, KICK); s.Box(x + 0.02f, 0.285f, 0.455f, x + 0.06f, 0.32f, 0.465f, STEELY); } });
    }

    // ==================================================================== SCREENS
    /// <summary>
    /// A wall screen set in a moulded frame, a run of them one long screen: it shows <paramref name="shows"/>, or is dark glass, as it has nothing of its
    /// structure's to show yet.
    /// </summary>
    static void ShipScreen(Sheet s, float W, float H, Display shows = null)
    {
        var (minus, plus) = Run(s);
        float y0 = H < 2 ? 0.10f : 0.96f, y1 = H < 2 ? 0.90f : 1.84f, x0 = minus ? 0 : 0.05f, x1 = plus ? W : W - 0.05f;
        Painted(s, () => s.Box(minus ? 0 : 0.01f, y0 - 0.04f, 0, plus ? W : W - 0.01f, y1 + 0.04f, 0.055f, MOULD));
        Part glass = s.Box(x0, y0, 0.055f, x1, y1, 0.067f, PANE);
        if (shows != null) s.Live(glass, "+z", 0, 0, x1 - x0, y1 - y0, shows);
    }

    // ==================================================================== WORKING
    /// <summary>
    /// A console to stand at: a closed body, a sloped top with one dark glass across a run of them, a row of large keys and levers along its near edge and a
    /// rail to hold in front. A plate closes it where the run ends, so two side by side are one desk.
    /// </summary>
    static void ShipConsole(Sheet s, bool keel)
    {
        var (minus, plus) = Run(s);
        const float Low = 0.82f, High = 0.975f, Near = 0.70f, Far = 0.20f, Plate = 0.045f, Side = 0.03f, Top = 0.024f; // the top over 2 cm through its slope, so its glass and the body under it are never a slit
        float x0 = minus ? 0 : Side, x1 = plus ? 1 : 1 - Side, a = minus ? 0 : Side + Plate, b = plus ? 1 : 1 - Side - Plate;
        Stand(s, keel, x0, x1, 0, 0.56f, 0.22f, 0.13f, minus, plus);
        Painted(s, () => s.Box(x0, 0.22f, 0, x1, 0.68f, 0.56f, MOULD));
        // (It holds nothing, so its front is a machine's: a wide vent to each metre, no door and no grip.)
        float v0 = 0.10f - (minus ? 0 : Side), v1 = 0.90f - (minus ? 0 : Side);
        s.Recess(new Sheet.Hollow("+z", R(v0, 0.09f, v1, 0.37f), 0.04f, HW, DP)).Louvre(true, v0, 0.11f, v1, 0.35f, 5, DARK);
        Painted(s, () => s.Prism(new[] { (0.68f, 0f), (0.68f, 0.56f), (Low - 0.055f, Near), (Low - Top, Near), (High - Top, Far), (High - Top, 0f) }, x0, x1, MOULD)); // the body under the top, leaning out over one's feet
        s.Prism(new[] { (Low - Top, Near), (Low, Near), (High, Far), (High - Top, Far) }, a, b, KICK); // the working top
        s.Box(a, High - Top, 0, b, High, Far, HW);                                                      // the shelf behind it
        // Up the slope: t 0 at the near edge, 1 at the shelf; up: out of its face.
        Vector2 n = Vector2.Normalize(new Vector2(Near - Far, High - Low));
        (float Y, float Z) P(float t, float up) => (Low + (High - Low) * t + n.X * up, Near - (Near - Far) * t + n.Y * up);
        void On(float u0, float u1, float t0, float t1, float high, uint col, float from = 0) => s.Prism(new[] { P(t0, from), P(t1, from), P(t1, high), P(t0, high) }, u0, u1, col);
        On(a + (minus ? 0 : 0.03f), b - (plus ? 0 : 0.03f), 0.40f, 0.94f, 0.012f, PANE);
        // The controls: keys, a bank of switches and two levers at a run's first metre; at the next ones the levers come first, so a run doesn't say the same thing twice.
        void Set(float u0, float u1, float t0, float t1, float high, uint col) { if (minus) On(1 - u1, 1 - u0, t0, t1, high, col); else On(u0, u1, t0, t1, high, col); }
        Trim(s, () =>
        {
            for (int i = 0; i < (minus ? 2 : 3); i++) Set(0.14f + i * 0.09f, 0.205f + i * 0.09f, 0.10f, 0.29f, 0.016f, i == 0 && !minus ? 0xc9853au : 0xb9b8b0u);
            Set(0.46f, 0.60f, 0.10f, 0.29f, 0.008f, STEELY);
            for (int i = 0; i < 3; i++) Set(0.475f + i * 0.04f, 0.505f + i * 0.04f, 0.14f, 0.25f, 0.018f, 0xb9b8b0);
            foreach (var (x, t) in new[] { (0.69f, 0.13f), (0.80f, 0.20f) })
            {
                Set(x, x + 0.05f, 0.08f, 0.31f, 0.006f, STEELY);
                Set(x + 0.005f, x + 0.045f, t, t + 0.06f, 0.045f, KICK);
            }
        });
        if (!minus) Cheek(x0); if (!plus) Cheek(x1 - Plate);
        void Cheek(float x) => Painted(s, () => s.Prism(new[] { (Low - Top, Near), (Low + 0.02f, Near), (High + 0.02f, Far), (High + 0.02f, 0f), (High - Top, 0f), (High - Top, Far) }, x, x + Plate, MOULD));
        // The rail stands clear of the near edge, on two arms.
        foreach (float x in new[] { 0.16f, 0.80f }) s.Box(x, Low - 0.055f, Near, x + 0.04f, Low - Top - 0.002f, Near + 0.09f, KICK);
        s.Box(minus ? 0 : 0.08f, Low - 0.06f, Near + 0.09f, plus ? 1 : 0.92f, Low - 0.017f, Near + 0.13f, HW);
    }

    // ==================================================================== WASHING
    /// <summary>A mirror's glass on its wall, from its cell's back corner, m: how far out it stands, its foot and head, and its frame at a run's end.</summary>
    public const float MirrorFace = 0.05f, MirrorLow = 0.06f, MirrorHigh = 0.94f, MirrorEdge = 0.05f;

    /// <summary>
    /// A mirror to stand at, over a basin or by itself, a run of them one glass: silver with a sheen across it, in a thin moulded frame. Near by, the room is drawn
    /// in it (the slice's MirrorView).
    /// </summary>
    static void Mirror(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : MirrorEdge, x1 = plus ? 1 : 1 - MirrorEdge;
        Painted(s, () => s.Box(minus ? 0 : MirrorEdge - 0.02f, MirrorLow - 0.02f, 0, plus ? 1 : 1.02f - MirrorEdge, MirrorHigh + 0.02f, 0.042f, MOULD)); // (a wall's panels stand 0.03 out: it stands clear of them)
        s.Box(x0, MirrorLow, 0.042f, x1, MirrorHigh, MirrorFace, 0xb9c6cb);
        s.Plane(x0, MirrorLow, 0, x1, MirrorHigh, MirrorFace);
        foreach (var (u, w) in new[] { (0.18f, 0.10f), (0.33f, 0.03f) }) // the sheen: light lying across it, leaning
            s.Decal("+z", new[] { (u, 0.05f), (u + w, 0.05f), (u + w + 0.35f, 0.83f), (u + 0.35f, 0.83f) }, 0xd3dde0);
    }

    /// <summary>A toilet: its tank and pipes inside a moulded panel against the wall, its bowl drawn in towards the floor, a lid folded up.</summary>
    static void ShipToilet(Sheet s, bool keel)
    {
        static (float X, float Z)[] Round(float rx, float back, float front)
        {
            float mid = front - rx * 1.2f;
            return new[] { (0.5f + rx, back), (0.5f - rx, back) }.Concat(Enumerable.Range(0, 13).Select(i => (0.5f - rx * MathF.Cos(MathF.PI * i / 12), mid + (front - mid) * MathF.Sin(MathF.PI * i / 12)))).ToArray();
        }
        static Vector3[] Between((float X, float Z)[] low, float y0, (float X, float Z)[] high, float y1) =>
            low.Select(p => new Vector3(p.X, y0, p.Z)).Concat(high.Select(p => new Vector3(p.X, y1, p.Z))).ToArray();
        s.Box(0.20f, 0, 0, 0.80f, 0.06f, 0.13f, KICK);
        Painted(s, () =>
        {
            Mould(s, 0.16f, 0.06f, 0, 0.84f, 0.96f, 0.17f, 0.02f, CERAMIC);
            s.Hull(CERAMIC, Between(Round(keel ? 0.115f : 0.16f, 0.17f, keel ? 0.50f : 0.60f), 0, Round(0.19f, 0.17f, 0.70f), 0.37f));
        });
        s.Plane(0.16f, 0.06f, 0, 0.84f, 0.96f, 0.17f);
        s.Rect("+z", 0.24f, 0.76f, 0.44f, 0.84f, STEELY); s.Rect("+z", 0.338f, 0.77f, 0.342f, 0.83f, KICK); // the plate one presses, in two halves
        s.Plane(0.31f, 0.2f, 0.17f, 0.69f, 0.37f, 0.72f);
        (float U, float V)[] Up((float X, float Z)[] at) => at.Select(p => (p.X - 0.31f, 0.72f - p.Z)).ToArray();
        s.Rim("+y", Up(Round(0.13f, 0.27f, 0.63f)), Up(Round(0.195f, 0.21f, 0.71f)), 0.028f, STEELY);
        s.Recess(new Sheet.Hollow("+y", Up(Round(0.13f, 0.27f, 0.63f)), 0.12f, CERAMIC, WATER));
        s.Hull(STEELY, new[] { 0.17f, 0.19f }.SelectMany(z => Round(0.19f, 0.40f, 0.75f).Select(p => new Vector3(p.X, p.Z, z))).ToArray()); // the lid, up
    }

    /// <summary>A basin let into a closed stand, a shelf's edge round it; like neighbours run on as one long stand, a bowl and a tap to each.</summary>
    static void ShipBasin(Sheet s, bool keel)
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.10f, x1 = plus ? 1 : 0.90f;
        Stand(s, keel, x0, x1, 0, 0.44f, 0.74f, 0.17f, minus, plus);
        Painted(s, () => s.Box(minus ? 0 : 0.08f, 0.74f, 0, plus ? 1 : 0.92f, 0.85f, 0.48f, CERAMIC));
        float w = minus ? 0 : 0.08f;
        (float U, float V)[] Bowl(float rx, float rz) => Enumerable.Range(0, 24).Select(i => MathF.Tau * i / 24).Select(a => (0.5f - w + rx * MathF.Cos(a), 0.20f + rz * MathF.Sin(a))).ToArray();
        s.Recess(new Sheet.Hollow("+y", Bowl(0.26f, 0.145f), 0.085f, CERAMIC, 0xdad8cf));
        s.Plane(minus ? 0 : 0.08f, 0.74f, 0, plus ? 1 : 0.92f, 0.85f, 0.48f);
        Trim(s, () => Pipe(s, 1, 0.5f, 0.28f, 0.02f, 0.765f, 0.77f, CHROME, 12));
        Tap(s, 0.5f, 0.85f, 0.07f, 0.17f);
    }

    /// <summary>A shower like the first in its size and clear glass, its walls of smooth moulded sheet, not tiles, a shelf let into the back one and a light along its head.</summary>
    static void ShipShower(Sheet s)
    {
        Painted(s, () => s.Box(0, 0, 0, 2, ShowerTray, 2, CERAMIC));
        s.Recess(new Sheet.Hollow("+y", R(0.55f, 1.62f, 1.45f, 1.68f), 0.03f, CHROME, BOREHOLE)); // one long drain along the back
        Painted(s, () => s.Box(0, 0.06f, 0, 2, 2.3f, 0.12f, MOULD));
        s.Recess(new Sheet.Hollow("+z", R(1.38f, 0.98f, 1.80f, 1.26f), 0.085f, KICK, INLAY));
        s.Plane(0, 0.06f, 0, 2, 2.3f, 0.12f);
        foreach (float u in new[] { 0.667f, 1.333f }) s.Rect("+z", u - 0.004f, 0, u + 0.004f, 2.24f, GROOVE);
        s.Rect("+z", 0.08f, 2.17f, 1.92f, 2.19f, WARM, true);
        Painted(s, () => s.Box(0, 0.06f, 0.12f, 0.04f, 2.3f, 1.995f, MOULD));
        s.Plane(0, 0.06f, 0.12f, 0.04f, 2.3f, 1.995f);
        foreach (float u in new[] { 0.62f, 1.25f }) s.Rect("+x", u - 0.004f, 0, u + 0.004f, 2.24f, GROOVE);
        s.Box(0.04f, 2.24f, 1.955f, 1.955f, 2.3f, 1.995f, MOULD); s.Box(1.955f, 2.24f, 0.12f, 1.995f, 2.3f, 1.955f, MOULD);
        s.Box(1.955f, 0.06f, 1.955f, 1.995f, 2.3f, 1.995f, MOULD);
        s.Box(1.955f, 0.06f, 0.12f, 1.995f, 0.1f, 1.955f, MOULD);
        s.Box(1.975f, 0.1f, 0.12f, 1.995f, 2.2f, 1.955f, LidGlass);
        s.Box(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f, MOULD);
        s.Box(0.04f, 0.1f, 1.975f, 0.99f, 2.2f, 1.995f, LidGlass);
        s.Plane(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f);
        s.Rect("+z", 0.97f, 0.04f, 1.915f, 2.14f, LidGlass);
        s.Rect("+z", 0.95f, 0.04f, 0.97f, 2.14f, STEELY);
        s.Box(0.86f, 1.02f, 0.12f, 1.14f, 1.09f, 0.16f, STEELY);
        s.Box(0.98f, 2.2f, 0.12f, 1.02f, 2.23f, 0.5f, CHROME);
        s.Frustum(1, ShowerRoseX, ShowerRoseZ, 0.1f, 0.06f, ShowerRoseY + 0.005f, 2.2f, CHROME, 12);
        Trim(s, () =>
        {
            foreach (float x in new[] { 0.90f, 1.06f }) s.Box(x, 1.035f, 0.16f, x + 0.04f, 1.075f, 0.175f, KICK);
            Pipe(s, 1, ShowerRoseX, ShowerRoseZ, ShowerRoseWide, ShowerRoseY, ShowerRoseY + 0.005f, RUBBER, 12);
        });
    }

    // ==================================================================== THE GALLEY
    /// <summary>A ship's counter: a wall unit, an island of two back to back, or the corner unit, each the first style's in its sizes.</summary>
    static void ShipCounter(Sheet s, float W, float H, float D)
    {
        if (D > 1)
        {
            foreach (var (turn, x) in new[] { (1, 0.4f), (3, 1.0f) }) { s.Frame(turn, D, 0.6f, x, 0); GalleyUnit(s, D, 0.6f); }
            s.Frame();
            return;
        }
        if (s.Form >= 4) { s.Frame(mirror: s.Form == 5); ShipCounterCorner(s); s.Frame(); return; }
        Wall(s, 0.4f, () => GalleyUnit(s, W, 1));
    }

    /// <summary>
    /// A galley unit made with the ship: one body on a foot drawn in for one's toes, a dark line under its top, and a metre at a time three wide
    /// drawers or two doors, with the dark slots of the set's cabinets to pull by. A sink's bowl is let into the top.
    /// Counters and sinks in a line run on as one. No range: a high-tech galley cooks with a replicator (owner, 13 Dec).
    /// </summary>
    static void GalleyUnit(Sheet s, float W, float D, bool sink = false)
    {
        const float y0 = 0.14f, y1 = 0.83f;
        float z0 = D - 0.6f, zf = D - 0.03f, bowl = sink ? 0.70f : y1;
        var (minus, plus) = Run(s);
        Stand(s, true, 0, W, z0, zf, y0, 0.08f, minus, plus);
        Painted(s, () => s.Box(0, y0, z0, W, bowl, zf, MOULD));
        var body = (0f, y0, z0, W, bowl, zf);
        for (int i = 0; i < (int)W; i++)
            if (sink || i % 2 == 1)
                foreach (var (u0, u1) in new[] { (i + 0.012f, i + 0.494f), (i + 0.506f, i + 0.988f) }) Front(s, body, u0, 0.02f, u1, bowl - y0 - 0.075f, (u0 + 0.13f, bowl - y0 - 0.06f, u1 - 0.13f, bowl - y0 - 0.02f));
            else
                foreach (float v in new[] { 0.02f, 0.25f, 0.48f }) Front(s, body, i + 0.012f, v, i + 0.988f, v + 0.155f, (i + 0.33f, v + 0.165f, i + 0.67f, v + 0.2f));
        if (!sink)
        {
            s.Box(0, y1, z0, W, 0.86f, zf - 0.02f, KICK);
            Painted(s, () => s.Box(0, 0.86f, z0, W, 0.90f, D, SLATE));
        }
        else
        {
            const float a = 0.16f, b = 0.84f, t = 0.025f;
            float back = D - 0.5f, front = D - 0.1f;
            foreach (var (l, h, end, col) in new[] { (bowl, y1, zf, MOULD), (y1, 0.86f, zf - 0.02f, KICK), (0.86f, 0.90f, D, SLATE) })
            {
                s.Coat = col != KICK;
                s.Box(0, l, z0, W, h, back, col); s.Box(0, l, back, a, h, front, col); s.Box(b, l, back, W, h, front, col); s.Box(0, l, front, W, h, end, col);
                s.Coat = false;
            }
            s.Box(a, bowl, back, b, bowl + t, front, CHROME);
            s.Box(a, bowl + t, back, b, 0.9f, back + t, CHROME); s.Box(a, bowl + t, front - t, b, 0.9f, front, CHROME);
            s.Box(a, bowl + t, back + t, a + t, 0.9f, front - t, CHROME); s.Box(b - t, bowl + t, back + t, b, 0.9f, front - t, CHROME);
            Trim(s, () => Pipe(s, 1, 0.5f, D - 0.3f, 0.035f, bowl + t, bowl + t + 0.006f, DARK, 12));
            Tap(s, 0.5f, 0.9f, D - 0.55f, 0.17f);
        }
    }

    /// <summary>The corner of a ship's counter, as <see cref="CounterCorner"/>: the foot, the body and the top turn along the back and the +x walls, a door on each of its two fronts.</summary>
    static void ShipCounterCorner(Sheet s)
    {
        const float d = 0.57f, x0 = 0.43f, k = 0.08f, foot = 0.045f, y0 = 0.14f, y1 = 0.83f;
        s.Box(0, 0, 0, 1, foot, d - k - 0.03f, KICK); s.Box(x0 + k + 0.03f, 0, d - k - 0.03f, 1, foot, 1, KICK);
        static Vector3[] Ring(float l, float n, float r, float f, float y) => new[] { new Vector3(l, y, n), new Vector3(r, y, n), new Vector3(r, y, f), new Vector3(l, y, f) };
        Painted(s, () =>
        {
            s.Hull(MOULD, Ring(0, 0, 1, d - k, foot).Concat(Ring(0, 0, 1, d, y0)).ToArray());
            s.Hull(MOULD, Ring(x0 + k, d - k, 1, 1, foot).Concat(Ring(x0, d, 1, 1, y0)).ToArray()); // (its end lies on the other's slant)
            s.Box(0, y0, 0, 1, y1, d, MOULD); s.Box(x0, y0, d, 1, y1, 1, MOULD);
        });
        const float top = y1 - y0 - 0.075f;
        Front(s, (0, y0, 0, 1, y1, d), 0.012f, 0.02f, x0 - 0.03f, top, (0.1f, top + 0.015f, x0 - 0.12f, top + 0.055f));
        s.Plane(x0, y0, d, 1, y1, 1);
        LetIn(s, "-x", 0.03f, 0.02f, 0.418f, top, MOULD, GROOVE, 0.006f);
        s.Plane(x0, y0, d, 1, y1, 1);
        s.Recess(new Sheet.Hollow("-x", R(0.12f, top + 0.015f, 0.33f, top + 0.055f), 0.022f, KICK, KICK));
        s.Box(0, y1, 0, 1, 0.86f, d - 0.02f, KICK); s.Box(x0 + 0.02f, y1, d - 0.02f, 1, 0.86f, 1, KICK);
        Painted(s, () => { s.Box(0, 0.86f, 0, 1, 0.90f, 0.6f, SLATE); s.Box(0.4f, 0.86f, 0.6f, 1, 0.90f, 1, SLATE); });
    }
}
