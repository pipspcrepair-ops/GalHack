using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The ship guns and turrets (owner, 29 Dec, of three families drawn: the bare gun and its drum): each its working parts in the open, its
/// ammunition in a drum behind it, nothing boxed in. A fixed gun is the same from every side and stands on feet wherever hull is beside it, or
/// is sealed on a plate (<see cref="Hold"/>); a turret's gun tips in a fork, its drum behind it. Every one that fires something has a real bore.
/// </summary>
public static partial class Looks
{
    const uint COPPER = 0xb87333;

    // ---- the pieces they share

    /// <summary>A drum's end about an axis: a steel plate, its rim lit (a turret's by whether it holds its fire).</summary>
    static void Hoop(Sheet s, int axis, float c0, float c1, float t0, float t1, float r, int n, bool ready = false, bool lip = false)
    {
        s.Turned(ST, axis, c0, c1, n, new[] { (t0, 0f), (t0, r - 0.04f), (t0 + 0.03f, r), (t1 - 0.03f, r), (t1, r - 0.04f), (t1, 0f) }, skip: (k, _) => k == 2 || lip && k == 3);
        s.Turned(CYN, axis, c0, c1, n, lip ? new[] { (t0 + 0.03f, r), (t1 - 0.03f, r), (t1, r - 0.04f) } : new[] { (t0 + 0.03f, r), (t1 - 0.03f, r) }, glow: true, crease: 24, finish: ready ? ReadyLamp : null);
    }

    /// <summary>A cartridge: its case, its nose, seen from any side but its foot.</summary>
    static void Cartridge(Sheet s, Vector3 foot, Vector3 up, float len, float r)
    {
        Vector3 u = Vector3.Normalize(Vector3.Cross(up, MathF.Abs(up.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX)), v = Vector3.Cross(up, u);
        var p = new[] { (0f, r), (0.68f, r), (1f, 0.35f * r), (1f, 0f) };
        s.Drape(COPPER, 4, 6, (k, i) => foot + up * (len * p[k].Item1) + p[k].Item2 * (u * MathF.Cos(MathF.Tau * i / 6) + v * MathF.Sin(MathF.Tau * i / 6)), wrapI: true, crease: 65, about: foot + up * len * 0.4f);
    }

    /// <summary>The cap that closes a fixed gun's drum behind.</summary>
    static void Cap(Sheet s) => s.Turned(DK, 2, Mid1, Mid1, 12, new[] { (0.11f, 0.13f), (0.06f, 0.13f), (0.04f, 0.1f), (0.04f, 0f) });

    /// <summary>The beam of a foot that reaches past a gun's body, from the body to the cell it stands in.</summary>
    static (float, float, float, float)[] Reaching(float from, int cell) =>
        new[] { (0.37f, 0.055f, from, from), (0.37f, 0.055f, from, cell + 0.52f), (0.46f, 0.055f, from, cell + 0.6f), (0.46f, 0.055f, from, from) };

    /// <summary>A block with soft edges along the gun's line at (x, y): half its width and height at each place along it, its ends closed.</summary>
    static void Block(Sheet s, uint col, float x, float y, float round, params (float Z, float W, float H)[] st) =>
        s.Drape(col, st.Length + 2, 12, (k, i) =>
        {
            var q = st[Math.Clamp(k - 1, 0, st.Length - 1)];
            Vector2 v = k == 0 || k == st.Length + 1 ? Vector2.Zero : Soft(round, 2, (-q.W, -q.H), (q.W, -q.H), (q.W, q.H), (-q.W, q.H))[i];
            return new(x + v.X, y + v.Y, q.Z);
        }, wrapI: true);

    /// <summary>A launch tube, open at its mouth, its breech capped.</summary>
    static void LaunchTube(Sheet s, float x, float y, float z0, float z1, float depth)
    {
        s.Frustum(2, x, y, 0.168f, 0.168f, z0, z1, BORE, 12, runsOn: true);
        s.Bore(2, x, y, 0.15f, 0.168f, BORE, z1, depth, 12);
        s.Turned(DK, 2, x, y, 12, new[] { (z0, 0.165f), (z0 - 0.18f, 0.1f), (z0 - 0.18f, 0f) });
    }

    /// <summary>A rocket lying in a drum: its case, its nose through the front plate, its motor through the back one.</summary>
    static void Rocket(Sheet s, float x, float y, float back, float front, float nose, float r)
    {
        s.Turned(COPPER, 2, x, y, 8, new[] { (back, r), (front, r) }, crease: 60);
        s.Turned(COPPER, 2, x, y, 8, new[] { (front + 0.1f, 0.95f * r), (front + 0.4f * (nose - front) + 0.06f, 0.67f * r), (nose, 0f) }, crease: 50);
        s.Turned(DK, 2, x, y, 6, new[] { (back - 0.1f, 0.67f * r), (back - 0.133f, 0.81f * r), (back - 0.133f, 0f) });
    }

    /// <summary>A round bar between two points.</summary>
    static void Stick(Sheet s, uint col, Vector3 a, Vector3 b, float r, int n)
    {
        Vector3 d = Vector3.Normalize(b - a), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(d, u);
        Vector3 On(Vector3 m, float q, int i) => m + q * (u * MathF.Cos(MathF.Tau * i / n) + v * MathF.Sin(MathF.Tau * i / n));
        s.Drape(col, 4, n, (k, i) => On(k < 2 ? a : b, k is 0 or 3 ? 0 : r, i), wrapI: true, about: (a + b) / 2);
    }

    /// <summary>A flexible chute: flat links along a bent path, each lapping the next.</summary>
    static void Chute(Sheet s, Vector3[] bend, float wide, float thick, int links)
    {
        Vector3 P(float t) => MathF.Pow(1 - t, 3) * bend[0] + 3 * t * (1 - t) * (1 - t) * bend[1] + 3 * t * t * (1 - t) * bend[2] + t * t * t * bend[3];
        s.Drape(MID, links * 2 + 1, 4, (k, i) =>
        {
            float t = MathF.Min(1, (k + 1) / 2 / (float)links), more = k % 2 == 1 || k == 0 ? 0 : 0.02f;
            Vector3 d = Vector3.Normalize(P(MathF.Min(1, t + 0.01f)) - P(MathF.Max(0, t - 0.01f))), x = Vector3.Normalize(Vector3.UnitX - d * d.X), u = Vector3.Cross(d, x);
            return P(t) + x * ((i is 0 or 3 ? -1 : 1) * (wide / 2 + more)) + u * ((i < 2 ? -1 : 1) * (thick / 2 + more));
        }, wrapI: true, crease: 20, about: (bend[0] + bend[3]) / 2 - (bend[1] + bend[2] - bend[0] - bend[3]) * 0.2f);
    }

    /// <summary>A bent cable, <paramref name="r"/> thick.</summary>
    static void Cable(Sheet s, uint col, float r, int n, params Vector3[] path) =>
        s.Drape(col, path.Length, n, (k, i) =>
        {
            Vector3 d = Vector3.Normalize(path[Math.Min(k + 1, path.Length - 1)] - path[Math.Max(k - 1, 0)]), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ)), v = Vector3.Cross(d, u);
            return path[k] + r * (u * MathF.Cos(MathF.Tau * i / n) + v * MathF.Sin(MathF.Tau * i / n));
        }, wrapI: true, crease: 65);

    /// <summary>The lit band round a barrel.</summary>
    static void Band(Sheet s, float x, float y, float r, float z, int n) => s.Turned(CYN, 2, x, y, n, new[] { (z, r), (z + 0.03f, r + 0.015f), (z + 0.06f, r) }, glow: true);

    /// <summary>What a fixed gun shows on each side, the same on four of them.</summary>
    static void Shows(Sheet s, Hold hold, string round, string front)
    {
        foreach (var (f, where) in new[] { ("-y", "below"), ("+x", "right"), ("+y", "above"), ("-x", "left") }) s.Face(f, hold == Hold.Plate && f == "-y" ? "its sealing plate" : $"{round}, {where}");
        s.Face("-z", hold == Hold.Back ? "its sealing plate behind" : "its drum's end");
        s.Face("+z", front);
    }

    // ==================================================================== the fixed guns

    /// <summary>The minigun, 1 × 1 × 4: twelve rounds in an open drum, a slim body with four motors round it, six open-bored barrels that spin up while it fires.</summary>
    static void GunGatling(Sheet s, Hold hold)
    {
        Shows(s, hold, "its drum, its motors", "six barrels");
        Hoop(s, 2, Mid1, Mid1, 0.1f, 0.22f, 0.32f, 28);
        Hoop(s, 2, Mid1, Mid1, 0.94f, 1.06f, 0.42f, 28); // (a cone: the rounds lean in towards the back)
        s.Turned(DK, 2, Mid1, Mid1, 16, new[] { (0.21f, 0.17f), (0.95f, 0.26f) });
        for (int i = 0; i < 12; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 12;
            Vector3 b = Polar(0.235f, a, 0.21f), e = Polar(0.33f, a, 0.95f);
            Cartridge(s, b, Vector3.Normalize(e - b), (e - b).Length() - 0.01f, 0.058f);
        }
        Cap(s);
        // A shoulder off the drum, a slim body, four motors round it, a flare to the barrels.
        s.Turned(ST, 2, Mid1, Mid1, 24, new[] { (1.05f, 0.27f), (1.12f, 0.25f), (1.22f, 0.17f), (1.86f, 0.165f), (2.0f, 0.2f), (2.12f, 0.255f), (2.2f, 0.255f), (2.2f, 0f) }, crease: 32);
        for (int j = 0; j < 4; j++)
        {
            Vector3 o = Polar(0.205f, MathF.PI / 4 + j * MathF.PI / 2, 0);
            s.Turned(DK, 2, o.X, o.Y, 10, new[] { (1.27f, 0f), (1.27f, 0.055f), (1.3f, 0.075f), (1.62f, 0.075f), (1.62f, 0.05f), (1.8f, 0.05f), (1.8f, 0f) });
        }
        for (int j = 0; j < 4; j++)
        {
            FootOn(s, hold, j, 0, false, 0.15f, 0.06f, 0.98f, new[] { (0.455f, 0.12f, 0.1f, 0.22f), (0.28f, 0.09f, 0.12f, 0.2f) }, new[] { (0.455f, 0.12f, 0.8f, 0.93f), (0.38f, 0.09f, 0.96f, 1.04f) });
            FootOn(s, hold, j, 1, false, 0.19f, 1.25f, 1.85f, new[] { (0.455f, 0.14f, 1.31f, 1.41f), (0.14f, 0.07f, 1.4f, 1.48f) }, new[] { (0.455f, 0.14f, 1.69f, 1.79f), (0.14f, 0.07f, 1.62f, 1.7f) });
            // Past the body, a beam out from its front beside the barrels, which turn: nothing may hold those.
            foreach (int cell in new[] { 2, 3 }) FootOn(s, hold, j, cell, true, 0.15f, cell + 0.33f, cell + 0.67f, Reaching(1.72f, cell), new[] { (0.375f, 0.045f, 1.76f, 2.08f), (0.16f, 0.045f, 1.8f, 2.0f) });
        }
        Mounts(s, hold, 4, 0.2f);
        s.Moving = PartMotion.Spin(s.Point(Mid1, Mid1, 0), s.Axis(2), 14f);
        s.Frustum(2, Mid1, Mid1, 0.07f, 0.07f, 2.2f, 3.85f, DK, 12);
        for (int i = 0; i < 6; i++)
        {
            Vector3 b = Polar(0.16f, MathF.Tau * i / 6, 0);
            s.Frustum(2, b.X, b.Y, 0.055f, 0.055f, 2.2f, 4, BORE, 10, runsOn: true);
            s.Bore(2, b.X, b.Y, 0.03f, 0.055f, BORE, 4, 0.3f, 10);
        }
        s.Frustum(2, Mid1, Mid1, 0.25f, 0.25f, 2.9f, 2.98f, DP, 20);
        s.Frustum(2, Mid1, Mid1, 0.25f, 0.25f, 3.55f, 3.65f, DP, 20);
        s.Moving = null;
    }

    /// <summary>The cannon, 1 × 1 × 6: eight shells in an open drum, a bare breech, three coils, one long barrel with a two-baffle brake.</summary>
    static void GunCannon(Sheet s, Hold hold)
    {
        const float m = Mid1;
        Shows(s, hold, "its shells, its coils", "one long barrel");
        Hoop(s, 2, m, m, 0.1f, 0.24f, 0.37f, 24);
        Hoop(s, 2, m, m, 1.36f, 1.5f, 0.42f, 24);
        s.Turned(DK, 2, m, m, 12, new[] { (0.23f, 0.14f), (1.37f, 0.2f) });
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 8;
            Vector3 f = Polar(0.25f, a, 0.23f), d = Polar(0.315f, a, 1.37f) - f, up = Vector3.Normalize(d), u = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitX)), v = Vector3.Cross(up, u);
            var p = new[] { (0f, 0.08f), (0.6f, 0.08f), (0.68f, 0.058f), (0.74f, 0.058f), (1f, 0.012f), (1f, 0f) };
            s.Drape(COPPER, p.Length, 6, (k, j) => f + d * p[k].Item1 + p[k].Item2 * (u * MathF.Cos(MathF.Tau * j / 6) + v * MathF.Sin(MathF.Tau * j / 6)), wrapI: true, crease: 65, about: f + d * 0.4f);
        }
        Cap(s);
        // The breech, a heavy collar with its waist; the core; three copper coils, each smaller than the last; the barrel.
        s.Turned(ST, 2, m, m, 20, new[] { (1.49f, 0.24f), (1.58f, 0.24f), (1.66f, 0.3f), (2.0f, 0.3f), (2.14f, 0.16f), (3.32f, 0.16f), (3.42f, 0.115f) }, crease: 28);
        foreach (var (z, r) in new[] { (2.34f, 0.36f), (2.7f, 0.34f), (3.06f, 0.32f) })
            s.Turned(COPPER, 2, m, m, 20, new[] { (z, 0.16f), (z + 0.03f, r), (z + 0.13f, r), (z + 0.16f, 0.16f) });
        // Four recoil cylinders between the sides, from the breech through the coils.
        for (int j = 0; j < 4; j++)
        {
            Vector3 o = Polar(0.235f, MathF.PI / 4 + j * MathF.PI / 2, 0);
            s.Turned(DK, 2, o.X, o.Y, 8, new[] { (1.98f, 0.045f), (3.38f, 0.045f), (3.38f, 0f) });
        }
        s.Frustum(2, m, m, 0.12f, 0.12f, 3.38f, 5.62f, BORE, 16, runsOn: true);
        s.Turned(DP, 2, m, m, 16, new[] { (4.41f, 0.12f), (4.45f, 0.2f), (4.6f, 0.2f), (4.64f, 0.12f) });
        // The brake: two baffles, a gap between, one open bore.
        s.Turned(DP, 2, m, m, 16, new[] { (5.56f, 0.12f), (5.6f, 0.2f), (5.7f, 0.2f), (5.7f, 0.14f), (5.8f, 0.14f), (5.8f, 0.2f), (6f, 0.2f) });
        s.Bore(2, m, m, 0.07f, 0.2f, DP, 6f, 0.5f, 16);
        for (int j = 0; j < 4; j++)
        {
            int side = j;
            void Post(int cell, bool reach, float w, float z0, float z1, float top, params (float A, float B, float C, float D)[] legs) =>
                FootOn(s, hold, side, cell, reach, w, z0, z1, legs.Select(q => new[] { (0.455f, w - 0.05f, q.A, q.B), (top, MathF.Min(w - 0.05f, top < 0.2f ? 0.06f : 0.09f), q.C, q.D) }).ToArray());
            Post(0, false, 0.17f, 0.04f, 0.54f, 0.33f, (0.1f, 0.4f, 0.12f, 0.22f));
            Post(1, false, 0.17f, 1.1f, 1.66f, 0.38f, (1.24f, 1.6f, 1.38f, 1.48f));
            Post(2, false, 0.19f, 2.4f, 2.98f, 0.13f, (2.46f, 2.58f, 2.56f, 2.64f), (2.82f, 2.94f, 2.92f, 3.0f));
            // Only where nothing nearer holds it: at the core's end, at the barrel's collar, and by the brake.
            Post(3, true, 0.17f, 3.1f, 3.6f, 0.13f, (3.2f, 3.46f, 3.24f, 3.33f));
            Post(4, true, 0.17f, 4.28f, 4.78f, 0.17f, (4.36f, 4.7f, 4.47f, 4.58f));
            Post(5, true, 0.17f, 5.1f, 5.6f, 0.1f, (5.2f, 5.5f, 5.3f, 5.42f));
        }
        Mounts(s, hold, 6, 0.2f);
    }

    /// <summary>The rocket launcher, 1 × 1 × 3: six rockets in an open drum, four bare tubes in two cradles before it.</summary>
    static void GunRocket(Sheet s, Hold hold)
    {
        const float m = Mid1;
        Shows(s, hold, "its rockets, its tubes", "four open tubes");
        Hoop(s, 2, m, m, 0.1f, 0.22f, 0.4f, 24);
        Hoop(s, 2, m, m, 0.92f, 1.04f, 0.4f, 24);
        s.Turned(DK, 2, m, m, 12, new[] { (0.21f, 0.15f), (1.5f, 0.15f) });
        for (int i = 0; i < 6; i++) { Vector3 o = Polar(0.265f, MathF.Tau * i / 6, 0); Rocket(s, o.X, o.Y, 0.21f, 0.93f, 1.2f, 0.1f); }
        foreach (int k in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) LaunchTube(s, m + k * 0.185f, m + j * 0.185f, 1.44f, 3f, 1.2f);
        Cradle(s, ST, m, m, 1.5f, 1.78f, 0.38f, 0.38f);
        Cradle(s, DP, m, m, 2.5f, 2.64f, 0.38f, 0.38f);
        for (int j = 0; j < 4; j++)
        {
            FootOn(s, hold, j, 0, false, 0.15f, 0.06f, 0.96f, new[] { (0.455f, 0.12f, 0.1f, 0.22f), (0.36f, 0.09f, 0.12f, 0.2f) }, new[] { (0.455f, 0.12f, 0.8f, 0.93f), (0.36f, 0.09f, 0.94f, 1.02f) });
            FootOn(s, hold, j, 1, false, 0.17f, 1.36f, 1.92f, new[] { (0.455f, 0.13f, 1.46f, 1.82f), (0.35f, 0.1f, 1.54f, 1.74f) });
            FootOn(s, hold, j, 2, true, 0.17f, 2.3f, 2.84f, new[] { (0.455f, 0.13f, 2.4f, 2.74f), (0.35f, 0.1f, 2.53f, 2.61f) });
        }
        Mounts(s, hold, 3, 0.2f);
        Cap(s);
    }

    /// <summary>The laser, 1 × 1 × 4: a ring of eight smooth cells between two lit plates, a short ribbed emitter, its lens closed and lit (no bore: it fires light).</summary>
    static void GunLaser(Sheet s, Hold hold)
    {
        const float m = Mid1;
        Shows(s, hold, "its cells, its ribs", "its lens, lit");
        Hoop(s, 2, m, m, 0.1f, 0.22f, 0.4f, 24);
        Hoop(s, 2, m, m, 1.18f, 1.3f, 0.4f, 24);
        s.Turned(DK, 2, m, m, 12, new[] { (0.21f, 0.17f), (1.19f, 0.17f) });
        for (int i = 0; i < 8; i++)
        {
            Vector3 o = Polar(0.285f, MathF.Tau * (i + 0.5f) / 8, 0);
            s.Turned(LT, 2, o.X, o.Y, 8, new[] { (0.21f, 0.08f), (1.19f, 0.08f) });
            foreach (float z in new[] { 0.34f, 0.98f }) s.Turned(COPPER, 2, o.X, o.Y, 8, new[] { (z, 0.08f), (z + 0.02f, 0.095f), (z + 0.08f, 0.08f) });
        }
        Cap(s);
        s.Turned(ST, 2, m, m, 20, new[] { (1.29f, 0.26f), (1.4f, 0.24f), (1.5f, 0.3f), (1.98f, 0.3f), (2.12f, 0.16f), (3.0f, 0.16f) }, crease: 28);
        foreach (float z in new[] { 2.2f, 2.42f, 2.64f, 2.86f }) s.Turned(COPPER, 2, m, m, 18, new[] { (z, 0.16f), (z + 0.02f, 0.28f), (z + 0.1f, 0.28f), (z + 0.12f, 0.16f) });
        s.Turned(DP, 2, m, m, 18, new[] { (2.99f, 0.16f), (3.06f, 0.21f), (3.7f, 0.21f), (3.76f, 0.17f) }, crease: 28);
        s.Frustum(2, m, m, 0.17f, 0.17f, 3.76f, 4f, DK, 18, glowCap: CYN);
        for (int j = 0; j < 4; j++)
        {
            FootOn(s, hold, j, 0, false, 0.15f, 0.04f, 0.5f, new[] { (0.455f, 0.12f, 0.08f, 0.3f), (0.36f, 0.09f, 0.12f, 0.2f) });
            FootOn(s, hold, j, 1, false, 0.17f, 1.1f, 1.8f, new[] { (0.455f, 0.13f, 1.14f, 1.34f), (0.36f, 0.09f, 1.2f, 1.28f) }, new[] { (0.455f, 0.13f, 1.58f, 1.76f), (0.27f, 0.09f, 1.62f, 1.72f) });
            FootOn(s, hold, j, 2, true, 0.17f, 2.2f, 2.8f, new[] { (0.455f, 0.13f, 2.34f, 2.66f), (0.24f, 0.09f, 2.43f, 2.51f) });
            FootOn(s, hold, j, 3, true, 0.17f, 3.14f, 3.66f, new[] { (0.455f, 0.13f, 3.24f, 3.56f), (0.18f, 0.07f, 3.34f, 3.46f) });
        }
        Mounts(s, hold, 4, 0.2f);
    }

    /// <summary>A cradle round a launcher's tubes: a frame with soft corners, half <paramref name="w"/> by <paramref name="h"/>.</summary>
    static void Cradle(Sheet s, uint col, float x, float y, float z0, float z1, float w, float h)
    {
        Vector2[] o = Soft(0.17f, 2, (-w, -h), (w, -h), (w, h), (-w, h)), i = Soft(0.17f, 2, (-w + 0.03f, -h + 0.03f), (w - 0.03f, -h + 0.03f), (w - 0.03f, h - 0.03f), (-w + 0.03f, h - 0.03f));
        var rows = new[] { (z0, 0), (z0, 1), (z0 + 0.03f, 2), (z1 - 0.03f, 2), (z1, 1), (z1, 0) };
        s.Drape(col, 6, 12, (k, m) => { Vector2 v = rows[k].Item2 == 0 ? Vector2.Zero : rows[k].Item2 == 1 ? i[m] : o[m]; return new(x + v.X, y + v.Y, rows[k].Item1); }, wrapI: true);
    }

    // ==================================================================== the turrets
    // Each on a plate that seals its underside, its works in the plate's foot; on the ring a round table yaws, two legs on it lean in to the
    // bearings the gun tips in, and what it fires stands behind them. The whole of it stays inside its box at every bearing and tilt.

    /// <summary>
    /// A turret's still part, drawn at its own size (the sheet's +z its zero bearing): a plain steel plate filling its footprint (the only side it seals), cyan
    /// marks at its corners, its works underneath, the ring; and, yawing from here on, the table on it. Returns the middle.
    /// </summary>
    static float Stand(Sheet s, float W, float plate, float top, float r, int n, Action<float> works)
    {
        float c = W / 2;
        s.Box(0, 0, 0, W, plate, W, ST);
        foreach (var (u, v) in new[] { (0.1f, 0.1f), (W - 0.3f, 0.1f), (0.1f, W - 0.3f), (W - 0.3f, W - 0.3f) }) s.Rect("+y", u, v, u + 0.2f, v + 0.2f, CYN, true);
        works(c);
        s.Frustum(1, c, c, r, r, plate, top - 0.08f, DK, n);
        s.Moving = PartMotion.Yaw(s.Point(c, 0, c), s.Axis(1));
        s.Turned(ST, 1, c, c, n, new[] { (top - 0.08f, r - 0.06f), (top - 0.04f, r - 0.06f), (top, r - 0.12f), (top, 0f) });
        return c;
    }

    /// <summary>
    /// The fork: two legs from the table up to the pivot, their inner and outer sides and their back and front off the middle at the foot, a little over it and
    /// at the top, and the bearings the gun's shaft turns in, <paramref name="r"/> round, from <paramref name="b0"/> to <paramref name="b1"/> off the middle.
    /// </summary>
    static void Fork(Sheet s, float c, float foot, float pv, float[] at, (float A, float B, float C) inner, (float A, float B, float C) outer, (float A, float B, float C) back, (float A, float B, float C) front, float b0, float b1, float r, int n = 14)
    {
        static float On(float t, (float A, float B, float C) k) => Along(t, (0, k.A), (0.12f, k.B), (1, k.C));
        foreach (int k in new[] { -1, 1 })
        {
            s.Drape(ST, at.Length, 8, (j, i) =>
            {
                float t = at[j], x0 = On(t, inner), x1 = On(t, outer), z0 = On(t, back), z1 = On(t, front);
                Vector2 q = Soft(0.05f, 1, (x0, z0), (x1, z0), (x1, z1), (x0, z1))[i];
                return new(c + k * q.X, foot + (pv - foot) * t, c + q.Y);
            }, wrapI: true);
            s.Turned(ST, 0, pv, c, n, new[] { (c + k * b0, 0f), (c + k * b0, r), (c + k * b1, r), (c + k * (b1 + 0.24f * r), 0.68f * r), (c + k * (b1 + 0.24f * r), 0f) });
        }
    }

    /// <summary>
    /// From here on its pieces pitch about the pivot at <paramref name="pv"/> on the yaw's axis, least to most (degrees), and yaw with the
    /// table: first the shaft, <paramref name="r"/> round, its ends turning in the bearings <paramref name="sw"/> off the middle (0: the gun has its own).
    /// </summary>
    static void Pitch(Sheet s, float c, float pv, float least, float most, float sw, float r)
    {
        s.Moving = PartMotion.Pitch(s.Point(c, pv, c), -s.Axis(0), least * MathF.PI / 180f, most * MathF.PI / 180f);
        if (r > 0) s.Frustum(0, pv, c, r, r, c - sw, c + sw, DP, 20);
    }

    /// <summary>A turret's name for each of its sides.</summary>
    static void Named(Sheet s, string under, string front, string back, string left, string right, string top)
    {
        foreach (var (f, shows) in new[] { ("-y", under), ("+z", front), ("-z", back), ("-x", left), ("+x", right), ("+y", top) }) s.Face(f, shows);
    }

    /// <summary>Point defence, 2 × 2 × 3: one short barrel, a small drum of rounds slung under it, a radar dome behind.</summary>
    static void TurDefence(Sheet s, float W, float H, float D)
    {
        const float pv = 0.8f, dy = pv - 0.2f, dz = -0.02f;
        Named(s, "traverse ring, slip rings", "one short barrel, its drum under", "its radar dome", "a leg, the drum", "a leg, the drum", "its radar dome, the barrel");
        float c = Stand(s, W, 0.15f, 0.36f, 0.8f, 24, c =>
        {
            var b = s.On("-y").Hole(c, c, 0.8f, 0.1f, n: 24);
            b.Ring(c, c, 0.66f, 0.76f, 0.045f, MID, 18).Bolts(c, c, 0.71f, 12, 0.03f, 0.07f);
            foreach (float r in new[] { 0.14f, 0.29f, 0.44f }) b.Ring(c, c, r, r + 0.07f, 0.06f, COPPER, 14);
            b.Bar(c + 0.1f, c, c + 0.6f, c, 0.09f, 0.09f, 0.085f, LT);
        });
        Fork(s, c, 0.36f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.29f, 0.27f, 0.2f), (0.54f, 0.47f, 0.36f), (-0.26f, -0.22f, -0.12f), (0.4f, 0.33f, 0.13f), 0.18f, 0.35f, 0.15f, 14);
        // The radar on its mast, clear of the gun's back however high it points: a dome over a lit band.
        s.Drape(ST, 4, 8, (k, i) =>
        {
            var q = new[] { (0.35f, 0.2f, 0.11f), (0.46f, 0.12f, 0.08f), (0.9f, 0.08f, 0.06f), (1.07f, 0.1f, 0.1f) }[k];
            Vector2 v = Soft(0.03f, 1, (-q.Item2, -q.Item3), (q.Item2, -q.Item3), (q.Item2, q.Item3), (-q.Item2, q.Item3))[i];
            return new(c + v.X, q.Item1, c - 0.52f + v.Y);
        }, wrapI: true);
        s.Turned(DK, 1, c, c - 0.46f, 20, new[] { (1.03f, 0f), (1.03f, 0.16f), (1.1f, 0.27f), (1.14f, 0.27f) });
        s.Turned(CYN, 1, c, c - 0.46f, 20, new[] { (1.14f, 0.27f), (1.18f, 0.27f) }, glow: true, finish: ReadyLamp);
        s.Turned(LT, 1, c, c - 0.46f, 20, new[] { (1.178f, 0.2f), (1.178f, 0.285f), (1.26f, 0.275f), (1.34f, 0.235f), (1.41f, 0.165f), (1.455f, 0.08f), (1.465f, 0f) }, crease: 45);

        Pitch(s, c, pv, -5, 55, 0.18f, 0.07f);
        Block(s, ST, c, pv, 0.06f, (c - 0.26f, 0.07f, 0.08f), (c - 0.19f, 0.13f, 0.12f), (c + 0.18f, 0.14f, 0.12f), (c + 0.27f, 0.1f, 0.1f));
        // The drum: rounds between two lit plates, turning over with the gun; the front one lit round its lip too, seen under the barrel when it aims level.
        foreach (var (z0, z1) in new[] { (-0.2f, -0.12f), (0.08f, 0.16f) }) Hoop(s, 2, c, dy, c + z0, c + z1, 0.16f, 16, true, lip: z0 > 0);
        for (int i = 0; i < 8; i++) { float a = MathF.Tau * (i + 0.5f) / 8; s.Turned(COPPER, 2, c + 0.108f * MathF.Cos(a), dy + 0.108f * MathF.Sin(a), 6, new[] { (c - 0.13f, 0.034f), (c + 0.09f, 0.034f) }, crease: 65); }
        s.Turned(DK, 2, c, dy, 8, new[] { (c - 0.13f, 0.08f), (c + 0.09f, 0.08f) });
        // Its barrel, short, a sleeve over its root and a brake at its mouth.
        s.Turned(DP, 2, c, pv, 14, new[] { (c + 0.25f, 0.09f), (c + 0.44f, 0.09f), (c + 0.48f, 0.065f) });
        s.Frustum(2, c, pv, 0.065f, 0.065f, c + 0.46f, c + 0.8f, BORE, 12, runsOn: true);
        Band(s, c, pv, 0.065f, c + 0.6f, 12);
        s.Turned(DP, 2, c, pv, 14, new[] { (c + 0.74f, 0.065f), (c + 0.77f, 0.1f), (c + 0.82f, 0.1f), (c + 0.82f, 0.075f), (c + 0.86f, 0.075f), (c + 0.86f, 0.1f), (c + 0.93f, 0.1f) });
        s.Bore(2, c, pv, 0.045f, 0.1f, DP, c + 0.93f, 0.3f, 14);
        s.Moving = null;
    }

    /// <summary>The minigun turret, 3 × 3 × 3: its rounds in a wide drum across the back, over a chute into the bearing, six barrels that spin up while it fires.</summary>
    static void TurMinigun(Sheet s, float W, float H, float D)
    {
        const float pv = 1.05f, dy = 1.03f, dz = -0.89f;
        Named(s, "toothed ring, belt's way up", "six barrels, its motor under", "its drum, across", "a leg, rounds in the drum's end", "a leg, the chute going in", "the chute over the drum");
        float c = Stand(s, W, 0.2f, 0.5f, 1.2f, 28, c =>
        {
            const float R0 = 1.25f;
            var b = s.On("-y").Hole(c, c, R0, 0.15f, n: 24);
            b.Ring(c, c, R0 - 0.14f, R0 - 0.04f, 0.1f, MID, 18).Spokes(c, c, R0 - 0.24f, R0 - 0.12f, 10, 0.09f, 0.1f, 0.08f);
            b.Pad(c - 0.62f, c - 0.36f, c + 0.62f, c + 0.36f, 0.03f);
            for (int i = 0; i < 6; i++) b.Turned(false, c - 0.45f + i * 0.18f, 0.08f, COPPER, 6, (c - 0.3f, 0.055f), (c + 0.3f, 0.03f));
        });
        Fork(s, c, 0.5f, pv, new[] { 0, 0.12f, 0.45f, 0.75f, 1f }, (0.52f, 0.5f, 0.34f), (0.92f, 0.8f, 0.6f), (-0.46f, -0.4f, -0.22f), (0.66f, 0.56f, 0.22f), 0.3f, 0.6f, 0.25f);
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
        Chute(s, new[] { new Vector3(c + 0.2f, 1.36f, c - 0.62f), new(c + 0.24f, 1.66f, c - 0.3f), new(c + 0.47f, 1.68f, c + 0.02f), new(c + 0.47f, 1.26f, c) }, 0.2f, 0.085f, 9);

        // The gun itself, bare: a slim body on its shaft, its motor slung under it.
        Pitch(s, c, pv, -10, 80, 0.3f, 0.1f);
        Block(s, ST, c, pv, 0.14f, (c - 0.31f, 0.1f, 0.11f), (c - 0.22f, 0.2f, 0.19f), (c, 0.25f, 0.23f), (c + 0.3f, 0.23f, 0.21f), (c + 0.48f, 0.165f, 0.165f));
        s.Turned(DK, 2, c, pv - 0.3f, 8, new[] { (-0.1f, 0f), (-0.1f, 0.09f), (0.2f, 0.09f), (0.2f, 0.11f), (0.3f, 0.11f), (0.3f, 0f) }.Select(q => (q.Item1 + c, q.Item2)).ToArray());
        s.Hull(DP, new[] { (-0.1f, 0.33f), (0.1f, 0.33f), (0.14f, 0.05f), (-0.14f, 0.05f) }.SelectMany(q => new[] { new Vector3(c + q.Item1, pv - q.Item2, c + 0.28f), new Vector3(c + q.Item1, pv - q.Item2, c + 0.4f) }).ToArray());
        s.Moving = PartMotion.Spin(s.Point(c, pv, 0), s.Axis(2), 14f) with { Rides = MotionKind.Pitch };
        s.Frustum(2, c, pv, 0.06f, 0.06f, c + 0.48f, c + 1.36f, DK, 6);
        for (int i = 0; i < 6; i++)
        {
            float bx = c + 0.1f * MathF.Cos(MathF.Tau * i / 6), by = pv + 0.1f * MathF.Sin(MathF.Tau * i / 6);
            s.Frustum(2, bx, by, 0.035f, 0.035f, c + 0.48f, c + 1.45f, BORE, 8, runsOn: true);
            s.Bore(2, bx, by, 0.018f, 0.035f, BORE, c + 1.45f, 0.15f, 8);
        }
        s.Frustum(2, c, pv, 0.133f, 0.133f, c + 0.86f, c + 0.92f, CYN, 12, caps: false);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 1.2f, c + 1.28f, DP, 12);
        s.Moving = null;
    }

    /// <summary>The flak turret, 3 × 3 × 3: ten shells round a wide flat drum behind, four thin barrels in a square, each with its brake.</summary>
    static void TurFlak(Sheet s, float W, float H, float D)
    {
        const float pv = 1.15f, dz = -0.86f;
        Named(s, "ring, shell hoist's wheel", "four barrels, a brake on each", "a flat drum, shells round it", "a leg, the drum's shells", "a leg, the chute going in", "the drum's cover, the chute");
        float c = Stand(s, W, 0.2f, 0.5f, 1.2f, 22, c =>
        {
            const float R0 = 1.25f;
            var b = s.On("-y").Hole(c, c, R0, 0.15f, n: 24);
            b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.1f, MID, 14).Disc(c, c, 0.8f, 0.04f, DK, 18).Disc(c, c, 0.14f, 0.11f, MID, 8);
            for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6; b.Disc(c + 0.55f * MathF.Cos(a), c + 0.55f * MathF.Sin(a), 0.16f, 0.085f, COPPER, 8); }
        });
        Fork(s, c, 0.5f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.56f, 0.52f, 0.38f), (0.95f, 0.84f, 0.64f), (-0.34f, -0.3f, -0.2f), (0.66f, 0.56f, 0.22f), 0.34f, 0.64f, 0.25f);
        // The drum, flat on a stem: shells noses out between a lit plate and its cover.
        s.Turned(DK, 1, c, c + dz, 12, new[] { (0.49f, 0.22f), (0.61f, 0.22f) });
        Hoop(s, 1, c, c + dz, 0.6f, 0.72f, 0.55f, 24, true);
        s.Turned(DK, 1, c, c + dz, 12, new[] { (0.71f, 0.2f), (0.89f, 0.2f) });
        for (int i = 0; i < 10; i++) { float a = MathF.Tau * (i + 0.5f) / 10; Vector3 o = new(MathF.Cos(a), 0, MathF.Sin(a)); Cartridge(s, new Vector3(c, 0.8f, c + dz) + 0.19f * o, o, 0.34f, 0.068f); }
        s.Turned(ST, 1, c, c + dz, 20, new[] { (0.88f, 0f), (0.88f, 0.42f), (0.93f, 0.42f), (0.96f, 0.38f), (0.96f, 0.16f), (1.04f, 0.13f), (1.04f, 0f) });
        Chute(s, new[] { new Vector3(c + 0.06f, 1.0f, c + dz), new(c + 0.1f, 1.62f, c - 0.92f), new(c + 0.51f, 1.92f, c - 0.1f), new(c + 0.51f, 1.36f, c) }, 0.2f, 0.12f, 7);

        Pitch(s, c, pv, -10, 80, 0.34f, 0.11f);
        Block(s, ST, c, pv, 0.1f, (c - 0.3f, 0.14f, 0.13f), (c - 0.22f, 0.24f, 0.22f), (c + 0.3f, 0.26f, 0.24f), (c + 0.44f, 0.21f, 0.21f));
        Block(s, DP, c, pv, 0.06f, (c + 0.76f, 0.19f, 0.19f), (c + 0.84f, 0.19f, 0.19f)); // (what holds the four apart)
        foreach (float x in new[] { -0.12f, 0.12f })
            foreach (float y in new[] { -0.12f, 0.12f })
            {
                s.Frustum(2, c + x, pv + y, 0.048f, 0.048f, c + 0.43f, c + 1.12f, BORE, 8, runsOn: true);
                Band(s, c + x, pv + y, 0.048f, c + 0.62f, 8);
                s.Turned(DP, 2, c + x, pv + y, 8, new[] { (c + 1.08f, 0.048f), (c + 1.11f, 0.08f), (c + 1.18f, 0.08f), (c + 1.18f, 0.056f), (c + 1.23f, 0.056f), (c + 1.23f, 0.08f), (c + 1.32f, 0.08f) });
                s.Bore(2, c + x, pv + y, 0.03f, 0.08f, DP, c + 1.32f, 0.3f, 8);
            }
        s.Moving = null;
    }

    /// <summary>The rocket turret, 3 × 3 × 3: eight rockets in an open drum behind, four bare tubes in the fork.</summary>
    static void TurRocket(Sheet s, float W, float H, float D)
    {
        const float pv = 1.15f;
        Named(s, "roller ring, four hoist tubes", "four open tubes", "eight rockets' motors", "a leg, its tilting motor", "a leg, the firing cables", "the tubes, the rockets behind");
        float c = Stand(s, W, 0.2f, 0.5f, 1.2f, 24, c =>
        {
            const float R0 = 1.25f;
            var b = s.On("-y").Hole(c, c, R0, 0.15f, n: 24);
            b.Ring(c, c, R0 - 0.07f, R0 - 0.03f, 0.1f, MID, 12);
            for (int i = 0; i < 8; i++) { float a = MathF.Tau * i / 8; b.Disc(c + (R0 - 0.2f) * MathF.Cos(a), c + (R0 - 0.2f) * MathF.Sin(a), 0.09f, 0.11f, LT, 6); }
            foreach (float u in new[] { -0.29f, 0.29f }) foreach (float v in new[] { -0.29f, 0.29f }) b.Disc(c + u, c + v, 0.24f, 0.09f, MID, 8).Disc(c + u, c + v, 0.15f, 0.125f, COPPER, 6);
        });
        Fork(s, c, 0.5f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.56f, 0.54f, 0.49f), (0.92f, 0.84f, 0.71f), (-0.44f, -0.38f, -0.2f), (0.62f, 0.52f, 0.2f), 0.46f, 0.71f, 0.25f);
        // The tilting motor low on one leg, its rod up to the bearing; the firing cables down the other.
        s.Turned(DK, 0, 0.72f, c + 0.1f, 10, new[] { (c - 0.7f, 0f), (c - 0.7f, 0.1f), (c - 0.98f, 0.1f), (c - 1.01f, 0.07f), (c - 1.01f, 0f) });
        Stick(s, MID, new(c - 0.8f, 0.76f, c + 0.1f), new(c - 0.74f, pv, c + 0.02f), 0.035f, 8);
        foreach (float z in new[] { -0.07f, 0.07f }) Cable(s, DK, 0.026f, 6, new(c + 0.74f, pv - 0.02f, c + z), new(c + 0.83f, pv - 0.18f, c + z), new(c + 0.93f, 0.46f, c + z * 1.6f));
        // The drum, on the line of the level tubes: eight rockets through its two lit plates, noses to the tubes.
        foreach (var (z0, z1) in new[] { (-0.7f, -0.58f), (-1.3f, -1.18f) }) Hoop(s, 2, c, pv, c + z0, c + z1, 0.47f, 20, true);
        s.Turned(DK, 2, c, pv, 12, new[] { (c - 1.19f, 0.19f), (c - 0.69f, 0.19f) });
        s.Turned(DK, 2, c, pv, 12, new[] { (c - 1.29f, 0.16f), (c - 1.37f, 0.12f), (c - 1.37f, 0f) });
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 8, x = c + 0.325f * MathF.Cos(a), y = pv + 0.325f * MathF.Sin(a);
            s.Turned(COPPER, 2, x, y, 8, new[] { (c - 1.19f, 0.105f), (c - 0.69f, 0.105f) }, skip: (_, q) => (q - i + 16) % 8 is 3 or 4, crease: 60); // (the side to the hub is never seen)
            s.Turned(COPPER, 2, x, y, 8, new[] { (c - 0.59f, 0.1f), (c - 0.525f, 0.07f), (c - 0.47f, 0f) }, crease: 50);
            s.Turned(DK, 2, x, y, 6, new[] { (c - 1.29f, 0.07f), (c - 1.335f, 0.085f), (c - 1.335f, 0f) });
        }
        foreach (var (a0, a1, b0, b1) in new[] { (-0.73f, -0.55f, -0.685f, -0.595f), (-1.02f, -0.88f, -1.285f, -1.195f) }) Saddle(s, c, 0.49f, 0.84f, 0.26f, 0.32f, a0, a1, b0, b1);

        // The four tubes, bare, each pair on a rib, held in a cradle on two stub shafts.
        Pitch(s, c, pv, -10, 60, 0, 0);
        foreach (int k in new[] { -1, 1 })
        {
            foreach (int j in new[] { -1, 1 }) LaunchTube(s, c + k * 0.23f, pv + j * 0.17f, c - 0.14f, c + 1.08f, 0.9f);
            s.Box(c + k * 0.23f - 0.065f, pv - 0.018f, c - 0.1f, c + k * 0.23f + 0.065f, pv + 0.018f, c + 1.075f, DK);
            s.Turned(DP, 0, pv, c, 12, new[] { (c + k * 0.42f, 0.15f), (c + k * 0.46f, 0.15f) });
        }
        Cradle(s, ST, c, pv, c - 0.16f, c + 0.16f, 0.435f, 0.375f);
        Cradle(s, DP, c, pv, c + 0.62f, c + 0.76f, 0.435f, 0.375f);
        s.Moving = null;
    }

    /// <summary>What a drum lying along the bearing stands on: a block from the table up into it, half its width and its ends (off the middle) at its foot and its top.</summary>
    static void Saddle(Sheet s, float c, float y0, float y1, float w0, float w1, float a0, float a1, float b0, float b1) =>
        s.Hull(DK, new[] { -1, 1 }.SelectMany(k => new[] { new Vector3(c + k * w0, y0, c + a0), new(c + k * w0, y0, c + a1), new(c + k * w1, y1, c + b0), new(c + k * w1, y1, c + b1) }).ToArray());

    /// <summary>The mining and salvage turret, 3 × 3 × 3: a ring of eight power cells behind, the salvage laser's emitter and blades in the fork (no bore: it is a beam).</summary>
    static void TurSalvage(Sheet s, float W, float H, float D)
    {
        const float pv = 1.05f;
        Named(s, "ring, scrap chute's grate", "two blades, the emitter between", "the cells' end plate", "a leg, the cells", "a leg, its mode lights", "the blades, the cells behind");
        float c = Stand(s, W, 0.2f, 0.5f, 1.2f, 24, c =>
        {
            const float R0 = 1.25f;
            var b = s.On("-y").Hole(c, c, R0, 0.15f, n: 24);
            b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.1f, MID, 14).Bolts(c, c, R0 - 0.1f, 6, 0.05f, 0.125f);
            foreach (float k in new[] { -0.75f, 0.67f }) b.Pad(c + k, c - 0.67f, c + k + 0.08f, c + 0.67f, 0.12f, MID).Pad(c - 0.67f, c + k, c + 0.67f, c + k + 0.08f, 0.12f, MID);
            for (int i = 0; i < 5; i++) b.Pad(c - 0.54f + i * 0.24f, c - 0.67f, c - 0.42f + i * 0.24f, c + 0.67f, 0.06f);
        });
        Fork(s, c, 0.5f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.52f, 0.5f, 0.34f), (0.92f, 0.8f, 0.6f), (-0.44f, -0.38f, -0.2f), (0.66f, 0.56f, 0.22f), 0.3f, 0.6f, 0.25f);
        foreach (var (z0, z1) in new[] { (-0.66f, -0.54f), (-1.3f, -1.18f) }) Hoop(s, 2, c, pv, c + z0, c + z1, 0.44f, 24, true);
        s.Turned(DK, 2, c, pv, 12, new[] { (c - 1.19f, 0.18f), (c - 0.65f, 0.18f) });
        s.Turned(DK, 2, c, pv, 12, new[] { (c - 1.29f, 0.16f), (c - 1.37f, 0.12f), (c - 1.37f, 0f) });
        s.Turned(DK, 2, c, pv, 12, new[] { (c - 0.55f, 0.16f), (c - 0.48f, 0.1f), (c - 0.48f, 0f) });
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 8, x = c + 0.31f * MathF.Cos(a), y = pv + 0.31f * MathF.Sin(a);
            s.Turned(LT, 2, x, y, 10, new[] { (c - 1.19f, 0.09f), (c - 0.65f, 0.09f) });
            s.Turned(COPPER, 2, x, y, 10, new[] { (c - 0.97f, 0.09f), (c - 0.96f, 0.105f), (c - 0.88f, 0.105f), (c - 0.87f, 0.09f) });
        }
        foreach (var (a0, a1, b0, b1) in new[] { (-0.69f, -0.51f, -0.645f, -0.555f), (-1.02f, -0.88f, -1.285f, -1.195f) }) Saddle(s, c, 0.49f, 0.76f, 0.24f, 0.3f, a0, a1, b0, b1);
        // Its mode lights, on a box beside the cells.
        s.Box(c + 0.47f, 0.48f, c - 0.89f, c + 0.6f, 0.78f, c - 0.45f, DK);
        ModeLights(s, "+x", 0.02f, 0.09f);

        Pitch(s, c, pv, -10, 80, 0.3f, 0.1f);
        Block(s, ST, c, pv, 0.12f, (c - 0.29f, 0.1f, 0.11f), (c - 0.2f, 0.2f, 0.2f), (c + 0.1f, 0.25f, 0.27f), (c + 0.32f, 0.23f, 0.27f), (c + 0.38f, 0.19f, 0.23f));
        Emitter(s, c, pv, 0.09f, c + 0.37f, c + 0.82f, 3, c + 1.43f);
        s.Lens = null; // (a turret's beam leaves by its aim, not by a fixed laser's lens)
        foreach (int side in new[] { 1, -1 })
        {
            Section root = new(0.19f, 0.12f, 0.26f), tip = new(0.06f, 0.08f, 0.135f);
            Taper(s, c, pv, side, c + 0.36f, root, c + 1.32f, root.To(tip, 0.9f), DP);
            foreach (float t in new[] { 0.12f, 0.24f, 0.36f }) Taper(s, c, pv, side, c + 0.36f + 1.07f * t, root.To(tip, t, 0.014f), c + 0.36f + 1.07f * t + 0.05f, root.To(tip, t + 0.045f, 0.014f), COPPER);
            Taper(s, c, pv, side, c + 1.29f, root.To(tip, 0.87f, 0.015f), c + 1.43f, root.To(tip, 1f, 0.015f), LT);
        }
        s.Moving = null;
    }

    /// <summary>The plasma turret, 4 × 4 × 4: three big charge flasks behind, one fat barrel ringed with lit coils, its charge glowing at the bottom of its bore.</summary>
    static void TurPlasma(Sheet s, float W, float H, float D)
    {
        const float pv = 1.35f;
        Named(s, "ring, coolant unions, feed", "one fat barrel, its charge lit", "three charge flasks", "a leg, a flask and its hose", "a leg, the other hose", "three flasks' caps, the coils");
        float c = Stand(s, W, 0.25f, 0.6f, 1.7f, 24, c =>
        {
            const float R0 = 1.65f;
            var b = s.On("-y").Hole(c, c, R0, 0.2f, n: 24);
            b.Ring(c, c, R0 - 0.2f, R0 - 0.05f, 0.12f, MID, 16).Disc(c, c, 0.5f, 0.06f, DK, 14).Ring(c, c, 0.3f, 0.42f, 0.13f, COPPER, 12).Disc(c, c, 0.2f, 0.16f, COPPER, 10);
            for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6, x = MathF.Cos(a), y = MathF.Sin(a); b.Bar(c + 0.5f * x, c + 0.5f * y, c + 0.9f * x, c + 0.9f * y, 0.1f, 0.1f, 0.09f, LT).Disc(c + 1.03f * x, c + 1.03f * y, 0.2f, 0.1f, MID, 6); }
        });
        Fork(s, c, 0.6f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.84f, 0.8f, 0.6f), (1.4f, 1.24f, 0.96f), (-0.6f, -0.52f, -0.32f), (0.95f, 0.82f, 0.34f), 0.55f, 0.96f, 0.36f, 14);
        foreach (var (x, z) in new[] { (0f, -1.24f), (-0.78f, -0.98f), (0.78f, -0.98f) })
        {
            float u = c + x, w = c + z;
            s.Turned(ST, 1, u, w, 12, new[] { (0.59f, 0.3f), (0.76f, 0.3f), (0.82f, 0.25f), (0.82f, 0f) });
            s.Turned(CYN, 1, u, w, 12, new[] { (0.81f, 0.19f), (1.51f, 0.19f) }, glow: true);
            for (int i = 0; i < 3; i++) { float a = -MathF.PI / 2 + MathF.Tau / 3 * i; s.Turned(DK, 1, u + 0.245f * MathF.Cos(a), w + 0.245f * MathF.Sin(a), 6, new[] { (0.75f, 0.035f), (1.55f, 0.035f) }); }
            Hoop(s, 1, u, w, 1.5f, 1.68f, 0.3f, 12, true);
            s.Turned(MID, 1, u, w, 8, new[] { (1.67f, 0.17f), (1.76f, 0.15f), (1.82f, 0.08f), (1.82f, 0f) });
        }
        // Two hoses from the outer flasks over to the bearings.
        foreach (int k in new[] { -1, 1 }) Cable(s, DK, 0.07f, 6, new(c + k * 0.78f, 1.76f, c - 0.98f), new(c + k * 0.79f, 1.92f, c - 0.86f), new(c + k * 0.8f, 1.97f, c - 0.6f), new(c + k * 0.8f, 1.88f, c - 0.3f), new(c + k * 0.8f, 1.6f, c - 0.08f));

        Pitch(s, c, pv, -10, 80, 0.55f, 0.18f);
        Block(s, ST, c, pv, 0.2f, (c - 0.55f, 0.2f, 0.18f), (c - 0.42f, 0.4f, 0.34f), (c + 0.24f, 0.46f, 0.4f), (c + 0.5f, 0.3f, 0.3f));
        s.Frustum(2, c, pv, 0.2f, 0.2f, c + 0.48f, c + 1.72f, BORE, 14, runsOn: true);
        foreach (float t in new[] { 0.66f, 0.96f, 1.26f })
        {
            s.Turned(DP, 2, c, pv, 14, new[] { (c + t - 0.04f, 0.2f), (c + t - 0.04f, 0.27f), (c + t + 0.16f, 0.27f), (c + t + 0.16f, 0.2f) });
            s.Turned(CYN, 2, c, pv, 14, new[] { (c + t, 0.27f), (c + t + 0.02f, 0.31f), (c + t + 0.1f, 0.31f), (c + t + 0.12f, 0.27f) }, glow: true);
        }
        s.Turned(DP, 2, c, pv, 14, new[] { (c + 1.6f, 0.2f), (c + 1.66f, 0.27f), (c + 1.93f, 0.27f) });
        s.Bore(2, c, pv, 0.12f, 0.27f, DP, c + 1.93f, 0.45f, 14, glow: CYN);
        s.Moving = null;
    }

    /// <summary>The artillery turret, 5 × 5 × 5: five shells upright in a ring behind, one huge barrel in a thick sleeve with a two-baffle brake.</summary>
    static void TurArtillery(Sheet s, float W, float H, float D)
    {
        const float pv = 1.5f, dz = -1.3f;
        Named(s, "ring, two drive wheels, hoist", "one huge barrel", "five shells upright", "a leg, the shells behind", "a leg, its recoil cylinders", "the shells' noses, the sleeve");
        float c = Stand(s, W, 0.3f, 0.7f, 2.1f, 28, c =>
        {
            const float R0 = 2.1f;
            var b = s.On("-y").Hole(c, c, R0, 0.25f, n: 28);
            b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.14f, MID, 18).Ring(c, c, 0.56f, 0.7f, 0.18f, MID, 14).Disc(c, c, 0.48f, 0.1f, COPPER, 14).Disc(c, c, 0.12f, 0.15f, LT, 8);
            foreach (int k in new[] { -1, 1 }) b.Disc(c + k * 1.36f, c, 0.46f, 0.16f, MID, 12).Disc(c + k * 1.36f, c, 0.16f, 0.21f, LT, 6);
            foreach (int k in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) b.Disc(c + k * 0.8f, c + j * 1.2f, 0.26f, 0.08f, DK, 8).Disc(c + k * 0.8f, c + j * 1.2f, 0.15f, 0.2f, LT, 6);
        });
        Fork(s, c, 0.7f, pv, new[] { 0, 0.12f, 0.55f, 1f }, (0.98f, 0.92f, 0.68f), (1.7f, 1.5f, 1.12f), (-0.66f, -0.58f, -0.4f), (1.2f, 1.05f, 0.42f), 0.62f, 1.12f, 0.44f, 14);
        // The shells, noses up, between a lit foot and a collar, round a post.
        Hoop(s, 1, c, c + dz, 0.69f, 0.86f, 0.62f, 20, true);
        s.Turned(DP, 1, c, c + dz, 16, new[] { (1.24f, 0f), (1.24f, 0.54f), (1.27f, 0.57f), (1.33f, 0.57f), (1.36f, 0.54f), (1.36f, 0f) });
        s.Turned(DK, 1, c, c + dz, 10, new[] { (0.85f, 0.13f), (1.66f, 0.13f), (1.72f, 0.08f), (1.72f, 0f) });
        for (int i = 0; i < 5; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 5, x = c + 0.375f * MathF.Cos(a), z = c + dz + 0.375f * MathF.Sin(a);
            s.Turned(COPPER, 1, x, z, 8, new[] { (0.85f, 0.17f), (1.46f, 0.17f), (1.52f, 0.145f) }, crease: 40);
            s.Turned(LT, 1, x, z, 8, new[] { (1.52f, 0.145f), (1.7f, 0.115f), (1.88f, 0f) }, crease: 60);
        }

        Pitch(s, c, pv, -5, 75, 0.62f, 0.24f);
        Block(s, ST, c, pv, 0.18f, (c - 0.6f, 0.24f, 0.22f), (c - 0.48f, 0.5f, 0.34f), (c + 0.4f, 0.55f, 0.4f), (c + 0.62f, 0.38f, 0.36f));
        s.Turned(ST, 2, c, pv, 16, new[] { (c + 0.6f, 0.31f), (c + 1.36f, 0.31f), (c + 1.42f, 0.27f), (c + 1.56f, 0.19f) }, crease: 28);
        s.Turned(CYN, 2, c, pv, 16, new[] { (c + 1.1f, 0.31f), (c + 1.11f, 0.325f), (c + 1.18f, 0.325f), (c + 1.19f, 0.31f) }, glow: true);
        s.Turned(DP, 2, c, pv, 16, new[] { (c + 0.7f, 0.31f), (c + 0.72f, 0.37f), (c + 0.9f, 0.37f), (c + 0.92f, 0.31f) });
        foreach (int k in new[] { -1, 1 }) s.Turned(DK, 2, c + k * 0.17f, pv + 0.37f, 8, new[] { (c + 0.2f, 0.08f), (c + 1.0f, 0.08f), (c + 1.0f, 0.05f), (c + 1.3f, 0.05f), (c + 1.3f, 0f) });
        s.Frustum(2, c, pv, 0.19f, 0.19f, c + 1.5f, c + 2.2f, BORE, 16, runsOn: true);
        s.Turned(DP, 2, c, pv, 16, new[] { (c + 1.94f, 0.19f), (c + 1.98f, 0.28f), (c + 2.1f, 0.28f), (c + 2.1f, 0.21f), (c + 2.2f, 0.21f), (c + 2.2f, 0.28f), (c + 2.42f, 0.28f) });
        s.Bore(2, c, pv, 0.1f, 0.28f, DP, c + 2.42f, 0.7f, 16);
        s.Moving = null;
    }
}
