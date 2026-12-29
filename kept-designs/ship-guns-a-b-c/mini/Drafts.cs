using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

// The options for the ship guns' big shapes. Pictures only: nothing here is in the game.
public static partial class Looks
{
    public static List<Part> Draft(string name, BlockType t, Dir front)
    {
        var s = new Sheet(t, front, null, "");
        Action<Sheet> fn = name switch { "tur-a" => TurBall, "tur-b" => TurFork, "tur-c" => TurShell, "gun-a" => GunPod, "gun-b" => GunFrame, "gun-c" => GunProw, _ => throw new ArgumentException(name) };
        fn(s);
        return s.Parts.Concat(s.Detail).ToList();
    }

    // ---- what every turret option keeps: the plate and its marks, the works under it, the ring, the six barrels

    static float Plate(Sheet s)
    {
        s.Box(0, 0, 0, 3, 0.2f, 3, ST);
        foreach (var (u, v) in new[] { (0.1f, 0.1f), (2.7f, 0.1f), (0.1f, 2.7f), (2.7f, 2.7f) }) s.Rect("+y", u, v, u + 0.2f, v + 0.2f, CYN, true);
        Works(s);
        return 1.5f;
    }

    /// <summary>The works under the plate, as today's (the toothed ring, the belt's way up), in fewer flats.</summary>
    static void Works(Sheet s)
    {
        const float c = 1.5f, R0 = 1.25f;
        var b = s.On("-y", "toothed ring, belt's way up").Hole(c, c, R0, 0.15f, n: 24);
        b.Ring(c, c, R0 - 0.14f, R0 - 0.04f, 0.1f, MID, 18).Spokes(c, c, R0 - 0.24f, R0 - 0.12f, 10, 0.09f, 0.1f, 0.08f);
        b.Pad(c - 0.62f, c - 0.36f, c + 0.62f, c + 0.36f, 0.03f);
        for (int i = 0; i < 6; i++) b.Turned(false, c - 0.45f + i * 0.18f, 0.08f, COPPER, 6, (c - 0.3f, 0.055f), (c + 0.3f, 0.03f));
    }

    static void Yawing(Sheet s, float c) => s.Moving = PartMotion.Yaw(s.Point(c, 0, c), s.Axis(1));

    static void Six(Sheet s, float c, float pv, float z0)
    {
        s.Moving = PartMotion.Spin(s.Point(c, pv, 0), s.Axis(2), 14f) with { Rides = MotionKind.Pitch };
        s.Frustum(2, c, pv, 0.06f, 0.06f, c + z0, c + 1.36f, DK, 6);
        for (int i = 0; i < 6; i++)
        {
            float bx = c + 0.1f * MathF.Cos(MathF.Tau * i / 6), by = pv + 0.1f * MathF.Sin(MathF.Tau * i / 6);
            s.Frustum(2, bx, by, 0.035f, 0.035f, c + z0, c + 1.45f, BORE, 8, runsOn: true);
            s.Bore(2, bx, by, 0.018f, 0.035f, BORE, c + 1.45f, 0.15f, 8);
        }
        if (z0 < 0.4f) s.Frustum(2, c, pv, 0.15f, 0.15f, c + 0.32f, c + 0.46f, DP, 16);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 0.86f, c + 0.92f, CYN, 12, caps: false);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 1.2f, c + 1.28f, DP, 12);
        s.Moving = null;
    }

    /// <summary>A round: its case, its nose, seen from any side but its foot.</summary>
    static void Round(Sheet s, Vector3 foot, Vector3 up, float len, float r)
    {
        Vector3 u = Vector3.Normalize(Vector3.Cross(up, MathF.Abs(up.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX)), v = Vector3.Cross(up, u);
        var p = new[] { (0f, r), (0.68f, r), (1f, 0.35f * r), (1f, 0f) };
        s.Drape(COPPER, 4, 6, (k, i) => foot + up * (len * p[k].Item1) + p[k].Item2 * (u * MathF.Cos(MathF.Tau * i / 6) + v * MathF.Sin(MathF.Tau * i / 6)), wrapI: true, crease: 65, about: foot + up * len * 0.4f);
    }

    static Vector3[] Rim(Func<int, int, Vector3> at, int k0, int k1, int i0, int i1)
    {
        var r = new List<Vector3>();
        for (int i = i0; i < i1; i++) r.Add(at(k0, i));
        for (int k = k0; k < k1; k++) r.Add(at(k, i1));
        for (int i = i1; i > i0; i--) r.Add(at(k1, i));
        for (int k = k1; k > k0; k--) r.Add(at(k, i0));
        return r.ToArray();
    }

    // ================================================================ A: the ball
    static void TurBall(Sheet s)
    {
        const float pv = 1.05f, bowl = 0.765f;
        float c = Plate(s);
        s.Turned(DK, 1, c, c, 24, new[] { (0.2f, 1.2f), (0.42f, 1.2f), (0.42f, 1.1f) });
        s.Turned(DP, 1, c, c, 12, new[] { (0.4f, 0.82f), (0.4f, 0.42f) });
        Yawing(s, c);
        // The cup: low in front, so the barrels dip, and rising at the sides to the bearings the ball tips in.
        const int N = 24, M = 9;
        float High(float deg) => Along(deg, (0, 0.6f), (28, 0.62f), (68, 0.81f), (100, 0.835f), (145, 0.95f), (180, 0.96f));
        Vector3 Cup(int j, int m)
        {
            float a = MathF.Tau * j / N, deg = MathF.Abs(a > MathF.PI ? a - MathF.Tau : a) * 180 / MathF.PI, h = High(deg);
            float rim = MathF.Sqrt(bowl * bowl - (h - pv) * (h - pv)), o = rim + 0.1f, r, y;
            if (m == 0) (r, y) = (1.14f, 0.42f);
            else if (m == 1) (r, y) = (1.14f, 0.48f);
            else if (m <= 6) { float q = new[] { 0.02f, 0.3f, 0.45f, 0.72f, 1f }[m - 2]; (r, y) = (o + (1.09f - o) * MathF.Pow(1 - q, 1.7f), 0.51f + (h - 0.04f - 0.51f) * q); }
            else if (m == 7) (r, y) = (rim + 0.02f, h);
            else (r, y) = (rim, 0.45f);
            return new(c + r * MathF.Sin(a), y, c + r * MathF.Cos(a));
        }
        bool Band(int j, int m) { float d = MathF.Abs((j + 0.5f) * 360 / N - 180); return m == 3 && d is > 35 and < 135; }
        Vector3 middle = new(c, 0.6f, c);
        s.Drape(ST, N, M, Cup, wrapK: true, about: middle, skip: Band);
        s.Drape(CYN, N, M, Cup, wrapK: true, about: middle, skip: (j, m) => !Band(j, m), finish: ReadyLamp, glow: true);
        foreach (int k in new[] { -1, 1 }) // the bearings, the rounds coming in through one and the drive on the other
            s.Turned(ST, 0, pv, c, 16, new[] { (c + k * 0.6f, 0.38f), (c + k * 0.78f, 0.34f), (c + k * 0.92f, 0.23f), (c + k * 0.92f, 0f) });
        s.Plane(c - 0.92f, pv - 0.33f, c - 0.33f, c + 0.92f, pv + 0.33f, c + 0.33f);
        var r1 = s.On("+x").Hole(0.33f, 0.33f, 0.2f, 0.16f, n: 16);
        for (int i = 0; i < 5; i++) { float a = MathF.Tau * i / 5; r1.Disc(0.33f + 0.14f * MathF.Cos(a), 0.33f + 0.14f * MathF.Sin(a), 0.044f, 0.12f, COPPER, 6); }
        r1.Disc(0.33f, 0.33f, 0.07f, 0.1f, MID, 10);
        s.On("-x").Hole(0.33f, 0.33f, 0.2f, 0.16f, n: 16).Gear(0.33f, 0.33f, 0.13f, 0.05f, 8, 0.1f).Disc(0.33f, 0.33f, 0.06f, 0.14f, LT, 8);

        Pitch(s, c, pv, -10, 80, 0, 0);
        // The ball, a raised band round its middle, a hatch in its back over the breech.
        const float R = 0.705f, B = 0.735f, w = 0.26f;
        float Rr(float x) => MathF.Sqrt(R * R - x * x);
        var prof = new[] { (-0.6f, Rr(0.6f)), (-0.46f, Rr(0.46f)), (-0.28f, Rr(0.28f)), (-w, MathF.Sqrt(B * B - w * w)), (0, B), (w, MathF.Sqrt(B * B - w * w)), (0.28f, Rr(0.28f)), (0.46f, Rr(0.46f)), (0.6f, Rr(0.6f)) }.Select(q => (q.Item1 + c, q.Item2)).ToArray();
        const int n = 24; float a0 = 0;
        bool Hatch(int k, int i) => k is 3 or 4 && i is >= 17 and < 19; // round the back (three quarters of a turn from the top)
        s.Turned(ST, 0, pv, c, n, prof, skip: Hatch, a0: a0, crease: 24);
        Vector3 At(int k, int i) => Sheet.Spot(0, pv, c, prof[k].Item1, prof[k].Item2 * MathF.Cos(MathF.Tau * i / n), prof[k].Item2 * MathF.Sin(MathF.Tau * i / n));
        s.Bay(Rim(At, 3, 5, 17, 19), new(0, 0, 0.16f));
        for (int i = 0; i < 5; i++) { float a = MathF.Tau * (i + 0.5f) / 5; s.Frustum(2, c + 0.14f * MathF.Cos(a), pv + 0.14f * MathF.Sin(a), 0.05f, 0.05f, c - 0.48f, c - 0.57f, COPPER, 6); }
        s.Frustum(2, c, pv, 0.06f, 0.06f, c - 0.48f, c - 0.59f, LT, 8);
        s.Turned(DP, 2, c, pv, 16, new[] { (c + 0.6f, 0.34f), (c + 0.7f, 0.33f), (c + 0.84f, 0.19f), (c + 0.84f, 0.12f) });
        Six(s, c, pv, 0.8f);
    }

    // ================================================================ B: the fork and the drum
    /// <summary>A round bar between two points.</summary>
    static Part Stick(Sheet s, uint col, Vector3 a, Vector3 b, float r, int n, float? r1 = null, bool caps = true)
    {
        Vector3 d = Vector3.Normalize(b - a), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(d, u);
        Vector3 On(Vector3 m, float q, int i) => m + q * (u * MathF.Cos(MathF.Tau * i / n) + v * MathF.Sin(MathF.Tau * i / n));
        float e = r1 ?? r;
        return s.Drape(col, caps ? 4 : 2, n, (k, i) => caps ? On(k < 2 ? a : b, k is 0 or 3 ? 0 : k == 1 ? r : e, i) : On(k == 0 ? a : b, k == 0 ? r : e, i), wrapI: true, about: (a + b) / 2);
    }

    /// <summary>A flexible chute: flat links along a bent path, a rib at every other.</summary>
    static void Chute(Sheet s, uint col, Vector3[] bend, float wide, float thick, int links, Vector3 across)
    {
        Vector3 P(float t) => MathF.Pow(1 - t, 3) * bend[0] + 3 * t * (1 - t) * (1 - t) * bend[1] + 3 * t * t * (1 - t) * bend[2] + t * t * t * bend[3];
        int K = links * 2 + 1;
        s.Drape(col, K, 4, (k, i) =>
        {
            float t = MathF.Min(1, (k + 1) / 2 / (float)links), more = k % 2 == 1 || k == 0 ? 0 : 0.02f; // (scales, each lapping the next)
            Vector3 d = Vector3.Normalize(P(MathF.Min(1, t + 0.01f)) - P(MathF.Max(0, t - 0.01f))), x = Vector3.Normalize(across - d * Vector3.Dot(across, d)), u = Vector3.Cross(d, x);
            return P(t) + x * ((i is 0 or 3 ? -1 : 1) * (wide / 2 + more)) + u * ((i < 2 ? -1 : 1) * (thick / 2 + more));
        }, wrapI: true, crease: 20, about: (bend[0] + bend[3]) / 2 - (bend[1] + bend[2] - bend[0] - bend[3]) * 0.2f);
    }

    static void TurFork(Sheet s)
    {
        const float pv = 1.05f, dy = 1.03f, dz = -0.89f;
        Plate(s);
        float c = 1.5f;
        s.Frustum(1, c, c, 1.2f, 1.2f, 0.2f, 0.42f, DK, 28);
        Yawing(s, c);
        s.Turned(ST, 1, c, c, 28, new[] { (0.42f, 1.14f), (0.46f, 1.14f), (0.5f, 1.08f), (0.5f, 0f) });
        // Two legs lean in to the bearings the gun tips in.
        foreach (int k in new[] { -1, 1 })
        {
            Vector3 Leg(int j, int i)
            {
                float t = new[] { 0, 0.12f, 0.45f, 0.75f, 1f }[j], y = 0.5f + (pv - 0.5f) * t;
                float x0 = Along(t, (0, 0.52f), (0.12f, 0.5f), (1, 0.34f)), x1 = Along(t, (0, 0.92f), (0.12f, 0.8f), (1, 0.6f)), z0 = Along(t, (0, -0.46f), (0.12f, -0.4f), (1, -0.22f)), z1 = Along(t, (0, 0.66f), (0.12f, 0.56f), (1, 0.22f));
                Vector2 q = Soft(0.05f, 1, (x0, z0), (x1, z0), (x1, z1), (x0, z1))[i];
                return new(c + k * q.X, y, c + q.Y);
            }
            s.Drape(ST, 5, 8, Leg, wrapI: true);
            s.Turned(ST, 0, pv, c, 14, new[] { (c + k * 0.3f, 0f), (c + k * 0.3f, 0.25f), (c + k * 0.6f, 0.25f), (c + k * 0.66f, 0.17f), (c + k * 0.66f, 0f) });
        }
        // The drum the rounds lie in, across the back, on two cradles; a lit hoop near each end.
        foreach (int k in new[] { -1, 1 })
        {
            float x = c + k * 0.3f, h = 0.045f;
            s.Hull(DK, new[] { (0.5f, -0.5f), (0.5f, -1.0f), (0.74f, -1.27f), (0.74f, -0.5f) }.SelectMany(q => new[] { new Vector3(x - h, q.Item1, c + q.Item2), new Vector3(x + h, q.Item1, c + q.Item2) }).ToArray());
            s.Turned(CYN, 0, dy, c + dz, 24, new[] { (c + k * 0.12f, 0.455f), (c + k * 0.12f, 0.48f), (c + k * 0.19f, 0.455f) }, finish: ReadyLamp, glow: true);
        }
        s.Turned(ST, 0, dy, c + dz, 24, new[] { (-0.54f, 0f), (-0.54f, 0.24f), (-0.42f, 0.37f), (-0.22f, 0.462f), (0.22f, 0.462f), (0.42f, 0.37f), (0.54f, 0.24f), (0.54f, 0f) }.Select(q => (q.Item1 + c, q.Item2)).ToArray());
        s.Plane(c - 0.54f, dy - 0.3f, c + dz - 0.3f, c + 0.54f, dy + 0.3f, c + dz + 0.3f);
        foreach (string f in new[] { "+x", "-x" })
        {
            var e = s.On(f).Hole(0.3f, 0.3f, 0.2f, 0.12f, n: 16);
            for (int i = 0; i < 5; i++) { float a = MathF.Tau * i / 5; e.Disc(0.3f + 0.135f * MathF.Cos(a), 0.3f + 0.135f * MathF.Sin(a), 0.045f, 0.09f, COPPER, 6); }
            e.Disc(0.3f, 0.3f, 0.06f, 0.09f, LT, 8);
        }
        // The rounds go over in a chute and in through the right bearing, on the line the gun tips about.
        Chute(s, MID, new[] { new Vector3(c + 0.2f, 1.36f, c - 0.62f), new(c + 0.24f, 1.66f, c - 0.3f), new(c + 0.47f, 1.68f, c + 0.02f), new(c + 0.47f, 1.26f, c) }, 0.2f, 0.085f, 9, Vector3.UnitX);

        // The gun itself, bare: a slim body on its shaft, its motor slung under it.
        Pitch(s, c, pv, -10, 80, 0.3f, 0.1f);
        var st = new (float Z, float W, float H)[] { (-0.31f, 0.1f, 0.11f), (-0.22f, 0.2f, 0.19f), (0f, 0.25f, 0.23f), (0.3f, 0.23f, 0.21f), (0.48f, 0.165f, 0.165f) };
        s.Drape(ST, st.Length + 2, 12, (k, i) => { var q = st[Math.Clamp(k - 1, 0, st.Length - 1)]; Vector2 v = k == 0 || k == st.Length + 1 ? Vector2.Zero : Soft(0.14f, 2, (-q.W, -q.H), (q.W, -q.H), (q.W, q.H), (-q.W, q.H))[i]; return new(c + v.X, pv + v.Y, c + q.Z); }, wrapI: true);
        s.Turned(DK, 2, c, pv - 0.3f, 8, new[] { (-0.1f, 0f), (-0.1f, 0.09f), (0.2f, 0.09f), (0.2f, 0.11f), (0.3f, 0.11f), (0.3f, 0f) }.Select(q => (q.Item1 + c, q.Item2)).ToArray());
        s.Hull(DP, new[] { (-0.1f, 0.33f), (0.1f, 0.33f), (0.14f, 0.05f), (-0.14f, 0.05f) }.SelectMany(q => new[] { new Vector3(c + q.Item1, pv - q.Item2, c + 0.31f), new Vector3(c + q.Item1, pv - q.Item2, c + 0.4f) }).ToArray());
        Six(s, c, pv, 0.47f);
    }

    // ================================================================ C: the shell
    static void TurShell(Sheet s)
    {
        const float pv = 1.05f, floor = 0.7f, slot = 0.24f, back = -0.36f, nose = 1.02f, tail = -1.34f;
        Plate(s);
        float c = 1.5f;
        s.Frustum(1, c, c, 1.2f, 1.2f, 0.2f, 0.42f, DK, 28);
        Yawing(s, c);
        s.Frustum(1, c, c, 1.14f, 1.14f, 0.42f, 0.5f, ST, 36);
        float Wide(float z) => Along(z, (tail, 0.26f), (-1.05f, 0.62f), (-0.6f, 1.0f), (-0.25f, 1.12f), (0.2f, 0.98f), (0.65f, 0.62f), (nose, 0.32f));
        float Roof(float z) => Along(z, (tail, 0.72f), (-1.0f, 1.08f), (-0.6f, 1.42f), (-0.3f, 1.52f), (0.1f, 1.34f), (0.6f, 0.98f), (nose, 0.715f));
        Vector2 Half(float z, int i) // one side of it, from the ring up over the belt line to the slot's lip
        {
            float w = Wide(z), y = Roof(z), lip = MathF.Min(slot, w * 0.6f), a = w - 0.02f, b = lip + 0.12f * (w - lip) + 0.03f;
            float lift = 0.12f * Math.Clamp((-0.95f - z) / 0.35f, 0, 1);
            return i switch
            {
                0 => new(MathF.Max(w - 0.16f, lip), 0.5f + lift), 1 => new(w - 0.02f, 0.63f + lift * 0.45f), 2 => new(w, 0.68f + lift * 0.2f), 3 => new(w - 0.03f, 0.74f),
                4 => new(a + (b - a) * 0.4f, 0.74f + (y - 0.74f) * 0.52f), 5 => new(b + 0.03f, y - 0.09f * (y - 0.6f)), 6 => new(b - 0.02f, y - 0.01f), _ => new(lip, y),
            };
        }
        const int H = 8;
        bool Lamp(float z, int i) => i == 1 && z is > -0.62f and < 0.5f;
        float[] rear = { tail, -1.22f, -1.02f, -0.8f, -0.58f, back }, fore = { back, -0.1f, 0.15f, 0.4f, 0.62f, 0.84f, nose };
        Vector3 Whole(int k, int i) { bool cap = k == 0; float z = rear[Math.Max(0, k - 1)]; Vector2 q = i < H ? Half(z, i) : Half(z, 2 * H - 1 - i); if (cap) q = new(0, 0.7f); return new(c + (i < H ? q.X : -q.X), q.Y, c + z); }
        Vector3 inside = new(c, 0.75f, c - 0.3f);
        bool RearLamp(int k, int i) => k >= 1 && Lamp((rear[k - 1] + rear[Math.Min(k, rear.Length - 1)]) / 2, i < H - 1 ? i : 2 * H - 2 - i);
        s.Drape(ST, rear.Length + 1, 2 * H, Whole, skip: RearLamp, about: inside, crease: 58);
        s.Drape(CYN, rear.Length + 1, 2 * H, Whole, skip: (k, i) => !RearLamp(k, i), about: inside, finish: ReadyLamp, glow: true);
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 One(int k, int i) { float z = fore[Math.Min(k, fore.Length - 1)]; Vector2 q = i < H ? Half(z, i) : new(slot - 0.0f, floor); if (i >= H && q.X > Half(z, H - 1).X) q.X = Half(z, H - 1).X; if (k == fore.Length) q = new((Half(z, 2).X + slot) / 2, 0.6f); return new(c + side * q.X, q.Y, c + z); }
            bool L(int k, int i) => k + 1 < fore.Length && Lamp((fore[k] + fore[k + 1]) / 2, i);
            bool Bayed(int k, int i) => k is 0 or 1 && i == 3;
            Vector3 about = new(c + side * 0.5f, 0.8f, c + 0.1f);
            s.Drape(ST, fore.Length + 1, H + 1, One, wrapI: true, skip: (k, i) => L(k, i) || Bayed(k, i), about: about, crease: 58);
            s.Drape(CYN, fore.Length + 1, H + 1, One, skip: (k, i) => !L(k, i), about: about, finish: ReadyLamp, glow: true);
            Vector3[] rim = Rim(One, 0, 2, 3, 4);
            Vector3 up = Vector3.Normalize(One(1, 4) - One(1, 3)), o = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitZ)) * side; if (o.Y < 0) o = -o;
            s.Bay(rim, -0.13f * o);
            Vector3 foot = One(1, 3) - 0.07f * o; float run = (One(1, 4) - One(1, 3)).Length();
            if (side > 0) for (int i = 0; i < 5; i++) { Vector3 a = foot + up * 0.03f + Vector3.UnitZ * (-0.19f + i * 0.097f); Round(s, a, up, run - 0.08f, 0.04f); }
            else { Vector3 a = foot + up * run * 0.5f; Stick(s, MID, a - Vector3.UnitZ * 0.2f, a + Vector3.UnitZ * 0.08f, 0.055f, 12); Stick(s, LT, a + Vector3.UnitZ * 0.08f, a + Vector3.UnitZ * 0.2f, 0.03f, 8); }
        }
        s.Flat(DP, Vector3.UnitY, new(c - slot, floor, c + back), new(c + slot, floor, c + back), new(c + slot, floor, c + nose), new(c - slot, floor, c + nose));
        s.Flat(DP, Vector3.UnitZ, new(c - slot, floor, c + back), new(c + slot, floor, c + back), new(c + slot, Roof(back), c + back), new(c - slot, Roof(back), c + back));
        Flatten(s, c, nose, slot, floor);

        Pitch(s, c, pv, -10, 80, 0, 0);
        s.Turned(DK, 0, pv, c, 24, new[] { (c - 0.225f, 0f), (c - 0.225f, 0.3f), (c + 0.225f, 0.3f), (c + 0.225f, 0f) });
        s.Turned(DP, 2, c, pv, 20, new[] { (c + 0.2f, 0.2f), (c + 0.36f, 0.2f), (c + 0.46f, 0.15f), (c + 0.46f, 0.1f) });
        Six(s, c, pv, 0.42f);
    }

    /// <summary>The slot's sill across the nose, under the barrels.</summary>
    static void Flatten(Sheet s, float c, float nose, float slot, float floor) =>
        s.Hull(ST, new[] { -1, 1 }.SelectMany(k => new[] { new Vector3(c + k * slot, floor - 0.001f, c + nose), new Vector3(c + k * slot, floor - 0.001f, c + nose - 0.2f), new Vector3(c + k * slot, 0.5f, c + nose), new Vector3(c + k * slot, 0.5f, c + nose - 0.2f) }).ToArray());

    // ================================================================ the fixed gun
    /// <summary>The fixed gun's mount: its underside the whole face it seals, its upper edges sloped off, its top as high and as wide as each option needs along it.</summary>
    static void Keel(Sheet s, float[] at, Func<float, (float X, float Y)> top)
    {
        s.Drape(DP, at.Length + 2, 8, (k, i) =>
        {
            float z = at[Math.Clamp(k - 1, 0, at.Length - 1)];
            if (k == 0 || k == at.Length + 1) return new(0.5f, 0.05f, z);
            var (x, y) = top(z);
            return i switch { 0 => new(0, 0, z), 1 => new(0, 0.04f, z), 2 => new(0.1f, 0.1f, z), 3 => new(0.5f - x, y, z), 4 => new(0.5f + x, y, z), 5 => new(0.9f, 0.1f, z), 6 => new(1, 0.04f, z), _ => new(1, 0, z) };
        }, wrapI: true, crease: 20, about: new(0.5f, 0.05f, 2));
        s.Plane(0, 0, 0, 1, Rail, 4);
        var b = s.On("-y", "spent cases' chute").Cut(0.14f, 0.25f, 0.86f, 2.2f, 0.078f);
        for (int i = 0; i < 12; i++) b.Turned(true, 0.35f + i * 0.158f, 0.056f, i % 2 == 0 ? COPPER : MID, 6, (0.22f, 0.042f), (0.78f, 0.042f));
        var g = s.On("-y").Cut(0.3f, 2.5f, 0.7f, 3.7f, 0.078f);
        foreach (float v in new[] { 2.62f, 2.98f, 3.34f }) g.Pad(0.36f, v, 0.64f, v + 0.24f, 0.05f);
    }

    static void Rotary(Sheet s, float x, float y, float z0, float mid)
    {
        s.Moving = PartMotion.Spin(s.Point(x, y, 0), s.Axis(2), 14f);
        s.Frustum(2, x, y, 0.07f, 0.07f, z0, 3.85f, DK, 12);
        for (int i = 0; i < 6; i++)
        {
            float bx = x + 0.16f * MathF.Cos(MathF.Tau * i / 6), by = y + 0.16f * MathF.Sin(MathF.Tau * i / 6);
            s.Frustum(2, bx, by, 0.055f, 0.055f, z0, 4, BORE, 10, runsOn: true);
            s.Bore(2, bx, by, 0.03f, 0.055f, BORE, 4, 0.3f, 10);
        }
        s.Frustum(2, x, y, 0.25f, 0.25f, mid, mid + 0.08f, DP, 20);
        s.Frustum(2, x, y, 0.25f, 0.25f, 3.55f, 3.65f, DP, 20);
        s.Moving = null;
    }

    static void GunPod(Sheet s)
    {
        const float x = 0.5f, y = 0.51f;
        Keel(s, new[] { 0f, 0.4f, 0.6f, 1.4f, 1.65f, 4f }, z => (z is < 0.5f or > 1.6f ? 0.3f : 0.29f, z is < 0.5f or > 1.6f ? 0.1f : 0.225f));
        var p = new[] { (0.16f, 0f), (0.16f, 0.17f), (0.03f, 0.17f), (0f, 0.195f), (0.14f, 0.265f), (0.35f, 0.35f), (0.65f, 0.402f), (0.95f, 0.41f), (1.3f, 0.39f), (1.62f, 0.34f), (1.9f, 0.28f), (2.12f, 0.25f), (2.2f, 0.24f), (2.2f, 0f) };
        const int n = 26;
        bool Lit(int k, int i) => k is >= 5 and <= 9 && i is 3 or 9;
        bool Feed(int k, int i) => k is 6 or 7 && (i <= 1 || i >= n - 2);
        bool Drive(int k, int i) => k is 6 or 7 && i is >= 11 and <= 14;
        s.Turned(ST, 2, x, y, n, p, skip: (k, i) => Lit(k, i) || Feed(k, i) || Drive(k, i), crease: 24);
        s.Turned(CYN, 2, x, y, n, p, skip: (k, i) => !Lit(k, i), crease: 24, glow: true);
        Vector3 At(int k, int i) => Sheet.Spot(2, x, y, p[k].Item1, p[k].Item2 * MathF.Cos(MathF.Tau * i / n), p[k].Item2 * MathF.Sin(MathF.Tau * i / n));
        s.Bay(Rim(At, 6, 8, -2, 2), new(-0.12f, 0, 0));
        s.Bay(Rim(At, 6, 8, 11, 15), new(0.12f, 0, 0));
        for (int i = 0; i < 6; i++) Round(s, new(x + 0.315f, y - 0.16f, 0.665f + i * 0.112f), Vector3.UnitY, 0.33f, 0.046f);
        s.Turned(MID, 2, x - 0.31f, y, 12, new[] { (0.62f, 0f), (0.66f, 0.075f), (1.0f, 0.075f), (1.02f, 0.045f), (1.1f, 0.045f), (1.1f, 0.08f), (1.2f, 0.08f), (1.2f, 0f) });
        s.Moving = PartMotion.Spin(s.Point(x, y, 0), s.Axis(2), 14f);
        s.Frustum(2, x, y, 0.15f, 0.15f, 0.16f, 0.11f, DK, 18);
        for (int i = 0; i < 6; i++) s.Frustum(2, x + 0.1f * MathF.Cos(MathF.Tau * i / 6), y + 0.1f * MathF.Sin(MathF.Tau * i / 6), 0.04f, 0.04f, 0.11f, 0.05f, MID, 10);
        s.Moving = null;
        // The steady: a hoop the barrels turn in, on its own foot.
        s.Turned(DK, 2, x, y, 22, new[] { (3.17f, 0.262f), (3.17f, 0.31f), (3.33f, 0.31f), (3.33f, 0.262f) });
        s.Hull(DK, new[] { (0.12f, 0.1f, 3.0f), (0.12f, 0.1f, 3.5f), (0.07f, 0.24f, 3.19f), (0.07f, 0.24f, 3.31f) }.SelectMany(q => new[] { new Vector3(x - q.Item1, q.Item2, q.Item3), new Vector3(x + q.Item1, q.Item2, q.Item3) }).ToArray());
        Rotary(s, x, y, 2.2f, 3.21f);
    }

    static void GunFrame(Sheet s)
    {
        const float x = 0.5f, y = 0.51f, dy = 0.53f, dz = 0.45f;
        Keel(s, new[] { 0f, 4f }, _ => (0.38f, 0.1f));
        foreach (float r in new[] { 0.2f, 0.72f }) s.Box(r, 0.1f, 0.06f, r + 0.08f, 0.145f, 3.94f, LT); // the slide it kicks back along
        // The drum, across the back.
        s.Turned(ST, 0, dy, dz, 24, new[] { (-0.42f, 0f), (-0.42f, 0.155f), (-0.37f, 0.23f), (-0.27f, 0.31f), (-0.15f, 0.362f), (0f, 0.38f), (0.15f, 0.362f), (0.27f, 0.31f), (0.37f, 0.23f), (0.42f, 0.155f), (0.42f, 0f) }.Select(q => (q.Item1 + x, q.Item2)).ToArray());
        foreach (int k in new[] { -1, 1 }) s.Turned(CYN, 0, dy, dz, 24, new[] { (x + k * 0.12f, 0.355f), (x + k * 0.12f, 0.384f), (x + k * 0.18f, 0.34f) }, glow: true);
        s.Plane(x - 0.42f, dy - 0.25f, dz - 0.25f, x + 0.42f, dy + 0.25f, dz + 0.25f);
        foreach (string f in new[] { "+x", "-x" })
        {
            var e = s.On(f).Hole(0.25f, 0.25f, 0.13f, 0.1f, n: 16);
            for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6; e.Disc(0.25f + 0.085f * MathF.Cos(a), 0.25f + 0.085f * MathF.Sin(a), 0.032f, 0.08f, COPPER, 6); }
            e.Disc(0.25f, 0.25f, 0.038f, 0.08f, LT, 8);
        }
        foreach (int k in new[] { -1, 1 }) // its two cradles, on the slide
            s.Hull(DK, new[] { (0.145f, 0.12f), (0.145f, 0.82f), (0.3f, 0.86f), (0.3f, 0.06f) }.SelectMany(q => new[] { new Vector3(x + k * 0.225f, q.Item1, q.Item2), new Vector3(x + k * 0.295f, q.Item1, q.Item2) }).ToArray());
        Chute(s, MID, new[] { new Vector3(x + 0.05f, 0.8f, 0.68f), new(x + 0.05f, 0.95f, 1.0f), new(x + 0.05f, 0.86f, 1.32f), new(x + 0.02f, 0.62f, 1.4f) }, 0.22f, 0.07f, 9, Vector3.UnitX);
        // The bare gun: a slim body, its motor beside it, carried in two hoops.
        var st = new (float Z, float W, float H)[] { (1.0f, 0.1f, 0.1f), (1.06f, 0.15f, 0.15f), (1.25f, 0.18f, 0.18f), (1.7f, 0.18f, 0.18f), (1.95f, 0.22f, 0.22f), (2.2f, 0.25f, 0.25f) };
        s.Drape(ST, st.Length + 2, 16, (k, i) => { var q = st[Math.Clamp(k - 1, 0, st.Length - 1)]; Vector2 v = k == 0 || k == st.Length + 1 ? Vector2.Zero : Soft(0.14f, 3, (-q.W, -q.H), (q.W, -q.H), (q.W, q.H), (-q.W, q.H))[i]; return new(x + v.X, y + v.Y, q.Z); }, wrapI: true);
        s.Turned(DK, 2, x - 0.28f, y, 12, new[] { (1.2f, 0f), (1.2f, 0.07f), (1.24f, 0.09f), (1.62f, 0.09f), (1.62f, 0.115f), (1.76f, 0.115f), (1.76f, 0f) });
        foreach (float z in new[] { 1.14f, 2.02f })
            foreach (int k in new[] { -1, 1 })
                s.Hull(DP, new[] { (0.18f, 0.145f, -0.09f), (0.32f, 0.145f, -0.09f), (0.12f, 0.46f, -0.04f), (0.21f, 0.46f, -0.04f) }.SelectMany(q => new[] { new Vector3(x + k * q.Item1, q.Item2, z + q.Item3), new Vector3(x + k * q.Item1, q.Item2, z - q.Item3) }).ToArray());
        Rotary(s, x, y, 2.2f, 2.9f);
    }

    static void GunProw(Sheet s)
    {
        const float x = 0.5f, y = 0.51f;
        Keel(s, new[] { 0f, 4f }, _ => (0.38f, 0.1f));
        float[] at = { 0.02f, 0.18f, 0.4f, 0.7f, 1.1f, 1.5f, 1.85f, 2.1f, 2.3f };
        float Wide(float z) => Along(z, (0.02f, 0.16f), (0.35f, 0.38f), (0.7f, 0.48f), (1.1f, 0.47f), (1.7f, 0.38f), (2.3f, 0.28f));
        float Roof(float z) => Along(z, (0.02f, 0.4f), (0.35f, 0.74f), (0.7f, 0.92f), (1.0f, 0.92f), (1.6f, 0.83f), (2.3f, 0.75f));
        float Crown(float z) => Along(z, (0.02f, 0.08f), (0.5f, 0.13f), (1.6f, 0.13f), (2.3f, 0.12f));
        const int P = 18;
        Vector3 Hullp(int k, int i)
        {
            float z = at[Math.Clamp(k - 1, 0, at.Length - 1)], w = Wide(z);
            if (k == 0 || k == at.Length + 1) return new(x, 0.3f, z);
            Vector2 q = Soft(0.07f, 2, (w - 0.1f, 0.1f), (w, 0.34f), (Crown(z), Roof(z)), (-Crown(z), Roof(z)), (-w, 0.34f), (-w + 0.1f, 0.1f))[i];
            return new(x + q.X, q.Y, z);
        }
        bool Lit(int k, int i) => k is >= 3 and <= 7 && i is 6 or 10;
        bool Bayed(int k, int i) => k is 4 or 5 && i is 5 or 11 && k is 4 or 5;
        s.Drape(ST, at.Length + 2, P, Hullp, wrapI: true, skip: (k, i) => Lit(k, i) || k is 4 or 5 && i is 5 or 11, about: new(x, 0.45f, 1.2f), crease: 24);
        s.Drape(CYN, at.Length + 2, P, Hullp, wrapI: true, skip: (k, i) => !Lit(k, i), about: new(x, 0.45f, 1.2f), glow: true);
        foreach (int i in new[] { 5, 11 })
        {
            Vector3[] rim = Rim(Hullp, 4, 6, i, i + 1);
            int side = i == 5 ? 1 : -1;
            Vector3 lo = side > 0 ? Hullp(5, 5) : Hullp(5, 12), up = (side > 0 ? Hullp(5, 6) : Hullp(5, 11)) - lo; float run = up.Length(); up /= run;
            Vector3 o = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitZ)); if (o.Y < 0) o = -o;
            s.Bay(rim, -0.12f * o);
            Vector3 foot = lo - 0.07f * o;
            if (side > 0) for (int j = 0; j < 7; j++) Round(s, foot + up * 0.03f + Vector3.UnitZ * (-0.36f + j * 0.115f), up, run - 0.09f, 0.048f);
            else { Vector3 a = foot + up * run * 0.5f; Stick(s, MID, a - Vector3.UnitZ * 0.38f, a + Vector3.UnitZ * 0.08f, 0.06f, 12); Stick(s, LT, a + Vector3.UnitZ * 0.08f, a + Vector3.UnitZ * 0.36f, 0.035f, 8); }
        }
        // The shell's chin runs on under the barrels and ends in a point.
        float[] chin = { 2.3f, 2.7f, 3.1f, 3.5f, 3.8f };
        s.Drape(ST, chin.Length + 2, 7, (k, i) =>
        {
            float z = chin[Math.Clamp(k - 1, 0, chin.Length - 1)], w = Along(z, (2.3f, 0.285f), (2.7f, 0.3f), (3.1f, 0.265f), (3.5f, 0.17f), (3.8f, 0.05f)), t = Along(z, (2.3f, 0.36f), (2.7f, 0.33f), (3.1f, 0.26f), (3.5f, 0.17f), (3.8f, 0.12f)), m = MathF.Min(t - 0.005f, 0.2f);
            if (k == 0 || k == chin.Length + 1) return new(x, 0.14f, z);
            return i switch { 0 => new(x - w * 0.8f, 0.1f, z), 1 => new(x - w, t * 0.7f + 0.03f, z), 2 => new(x - w + 0.02f, t, z), 3 => new(x, m, z), 4 => new(x + w - 0.02f, t, z), 5 => new(x + w, t * 0.7f + 0.03f, z), _ => new(x + w * 0.8f, 0.1f, z) };
        }, wrapI: true, crease: 30, about: new(x, 0.12f, 2.9f));
        s.Frustum(2, x, y, 0.27f, 0.25f, 2.28f, 2.36f, DP, 20);
        s.Plane(x - 0.24f, 0.2f, 0.02f, x + 0.24f, 0.6f, 2.3f);
        Rotary(s, x, y, 2.3f, 2.9f);
    }
}
