using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

// The fixed minigun again, the same from all four sides and held by feet that stand only where hull is. Pictures only: nothing here is in the game.
public static partial class Looks
{
    /// <summary>When a foot is drawn: hull at this cell along its side (0 back to 3 muzzle), and, for one that reaches past the body, none nearer. Cell -1: at the back.</summary>
    public readonly record struct FootAt(int Cell, bool Reach);
    public static readonly Dictionary<Part, FootAt> FeetAt = new();

    /// <summary>0: on feet; 1: sealed, a plate along the side it stands on; 2: sealed, a plate at its back.</summary>
    static int _sealed;

    public static List<Part> DraftFixed(string name, BlockType t, Dir front)
    {
        var s = new Sheet(t, front, null, "");
        _sealed = name.EndsWith("-back") ? 2 : name.EndsWith("-seal") ? 1 : 0;
        (name[..5] switch { "fix-a" => FixPod, "fix-b" => FixDrum, "fix-c" => (Action<Sheet>)FixProw, _ => throw new ArgumentException(name) })(s);
        return s.Parts.Concat(s.Detail).ToList();
    }

    const float Mid1 = 0.5f;
    /// <summary>A point given out from the bore line, across and along it, on one of the four sides (0 below, then round).</summary>
    static Vector3 Side(int j, float outward, float across, float z) => j switch { 0 => new(Mid1 + across, Mid1 - outward, z), 1 => new(Mid1 + outward, Mid1 + across, z), 2 => new(Mid1 - across, Mid1 + outward, z), _ => new(Mid1 - outward, Mid1 - across, z) };
    static Vector3 Polar(float r, float a, float z) => new(Mid1 + r * MathF.Cos(a), Mid1 + r * MathF.Sin(a), z);

    static int _side;
    static void Foot(Sheet s, int cell, bool reach, Action draw)
    {
        if (_sealed > 0) { if (_sealed == 1 && _side == 0 && !reach && cell >= 0) draw(); return; } // (its plate in place of the pads)
        int p = s.Parts.Count, d = s.Detail.Count;
        draw();
        foreach (Part q in s.Parts.Skip(p).Concat(s.Detail.Skip(d))) FeetAt[q] = new(cell, reach);
    }

    /// <summary>A block tapering from hull (out 0.5) in towards the gun: its half width and its ends along the gun, at each distance out.</summary>
    static void Taper(Sheet s, uint col, int j, params (float Out, float W, float Z0, float Z1)[] rows) =>
        s.Drape(col, rows.Length, 4, (k, i) => { var q = rows[k]; return Side(j, q.Out, i is 0 or 3 ? -q.W : q.W, i < 2 ? q.Z0 : q.Z1); }, wrapI: true, crease: 12);

    /// <summary>The pad every foot ends in, its edge crimped.</summary>
    static void PadOn(Sheet s, int j, float w, float z0, float z1)
    {
        if (_sealed > 0) return;
        s.Flat(MID, Side(j, 1, 0, 0) - Side(j, 0, 0, 0), Side(j, 0.5f, -w, z0), Side(j, 0.5f, w, z0), Side(j, 0.5f, w, z1), Side(j, 0.5f, -w, z1)); // (seen where hull carries half of it)
        Taper(s, MID, j, (0.5f, w, z0, z1), (0.475f, w, z0, z1), (0.45f, w - 0.03f, z0 + 0.03f, z1 - 0.03f));
        s.Flat(MID, Side(j, -1, 0, 0) - Side(j, 0, 0, 0), Side(j, 0.45f, -w + 0.03f, z0 + 0.03f), Side(j, 0.45f, w - 0.03f, z0 + 0.03f), Side(j, 0.45f, w - 0.03f, z1 - 0.03f), Side(j, 0.45f, -w + 0.03f, z1 - 0.03f));
    }

    /// <summary>The feet that hold a gun by its barrels' end or its back, the same for all three: a beam out from the body's front, and a flange.</summary>
    static void Common(Sheet s, float bodyAt2, float backR)
    {
        for (int j = 0; j < 4; j++)
        {
            int side = _side = j;
            foreach (int cell in new[] { 2, 3 })
                Foot(s, cell, true, () =>
                {
                    float z = cell + 0.5f;
                    PadOn(s, side, 0.15f, z - 0.17f, z + 0.17f);
                    Taper(s, MID, side, (0.46f, 0.055f, 1.72f, z + 0.1f), (0.37f, 0.055f, 1.72f, z + 0.02f));
                    s.Flat(MID, Side(side, -1, 0, 0) - Side(side, 0, 0, 0), Side(side, 0.37f, -0.055f, 1.72f), Side(side, 0.37f, 0.055f, 1.72f), Side(side, 0.37f, 0.055f, z + 0.02f), Side(side, 0.37f, -0.055f, z + 0.02f));
                    Taper(s, MID, side, (0.375f, 0.045f, 1.76f, 2.08f), (bodyAt2 - 0.05f, 0.045f, 1.8f, 2.0f));
                });
        }
        if (_sealed == 1)
        {
            Taper(s, MID, 0, (0.5f, 0.5f, 0, 4), (0.475f, 0.5f, 0, 4), (0.45f, 0.47f, 0.03f, 3.97f));
            foreach (var (o, w, a, b, way) in new[] { (0.45f, 0.47f, 0.03f, 3.97f, -1f), (0.5f, 0.5f, 0f, 4f, 1f) }) s.Flat(MID, new(0, -way, 0), Side(0, o, -w, a), Side(0, o, w, a), Side(0, o, w, b), Side(0, o, -w, b));
        }
        if (_sealed == 2)
        {
            Vector3 C(int i, float h, float z) => new(Mid1 + (i is 0 or 3 ? -h : h), Mid1 + (i < 2 ? -h : h), z);
            var rows = new[] { (0f, 0.5f), (0.025f, 0.5f), (0.05f, 0.47f) };
            s.Drape(MID, 3, 4, (k, i) => C(i, rows[k].Item2, rows[k].Item1), wrapI: true, crease: 12);
            s.Flat(MID, Vector3.UnitZ, C(0, 0.47f, 0.05f), C(1, 0.47f, 0.05f), C(2, 0.47f, 0.05f), C(3, 0.47f, 0.05f)); s.Flat(MID, -Vector3.UnitZ, C(0, 0.5f, 0), C(1, 0.5f, 0), C(2, 0.5f, 0), C(3, 0.5f, 0));
            s.Turned(MID, 2, Mid1, Mid1, 16, new[] { (0.045f, backR + 0.1f), (0.08f, backR + 0.03f), (0.14f, backR) });
        }
        Foot(s, -1, false, () => s.Turned(MID, 2, Mid1, Mid1, 16, new[] { (0f, 0.36f), (0.025f, 0.36f), (0.05f, 0.33f), (0.05f, backR + 0.03f), (0.14f, backR) }));
    }

    /// <summary>A window between two rows of a turned skin, and its rounds lying across it, on each of the four corners between the sides.</summary>
    static void Windows(Sheet s, Func<int, int, Vector3> at, int k0, int k1, int n, int half, float z0, float z1, int rounds, float r, float deep, float at0)
    {
        for (int j = 0; j < 4; j++)
        {
            int mid = n / 8 + j * n / 4; float a = MathF.PI / 4 + j * MathF.PI / 2;
            Vector3 o = new(MathF.Cos(a), MathF.Sin(a), 0), across = new(-o.Y, o.X, 0);
            s.Bay(Rim(at, k0, k1, mid - half, mid + half), -deep * o);
            for (int i = 0; i < rounds; i++)
                Round(s, new Vector3(Mid1, Mid1, z0 + (z1 - z0) * (i + 0.5f) / rounds) + at0 * o - 0.115f * across, across, 0.23f, r);
        }
    }

    // ================================================================ A: the pod
    static void FixPod(Sheet s)
    {
        const int n = 32;
        var p = new[] { (0.1f, 0f), (0.1f, 0.17f), (0.17f, 0.25f), (0.32f, 0.32f), (0.55f, 0.37f), (0.88f, 0.39f), (1.2f, 0.372f), (1.42f, 0.345f), (1.5f, 0.332f), (1.85f, 0.275f), (2.14f, 0.245f), (2.2f, 0.232f), (2.2f, 0f) };
        Vector3 At(int k, int i) => Polar(p[k].Item2, MathF.Tau * i / n, p[k].Item1);
        bool Lit(int k, int i) => k == 7;
        bool Open(int k, int i) => k is 4 or 5 && i % 8 is >= 2 and <= 5;
        s.Turned(ST, 2, Mid1, Mid1, n, p, skip: (k, i) => Lit(k, i) || Open(k, i), crease: 24);
        s.Turned(CYN, 2, Mid1, Mid1, n, p, skip: (k, i) => !Lit(k, i), crease: 24, glow: true);
        Windows(s, At, 4, 6, n, 2, 0.55f, 1.2f, 4, 0.06f, 0.13f, 0.3f);
        s.Turned(DK, 2, Mid1, Mid1, 12, new[] { (0.11f, 0.12f), (0.06f, 0.12f), (0.04f, 0.09f), (0.04f, 0f) });
        for (int j = 0; j < 4; j++)
        {
            int side = _side = j;
            Foot(s, 0, false, () => { PadOn(s, side, 0.17f, 0.28f, 0.82f); Taper(s, MID, side, (0.455f, 0.1f, 0.33f, 0.77f), (0.34f, 0.055f, 0.4f, 0.7f)); });
            Foot(s, 1, false, () => { PadOn(s, side, 0.17f, 1.18f, 1.72f); Taper(s, MID, side, (0.455f, 0.1f, 1.23f, 1.67f), (0.38f, 0.065f, 1.27f, 1.6f), (0.27f, 0.055f, 1.3f, 1.55f)); });
        }
        Common(s, 0.265f, 0.17f);
        Rotary(s, Mid1, Mid1, 2.2f, 2.9f);
    }

    // ================================================================ B: the bare gun and its drum
    static void FixDrum(Sheet s)
    {
        void Hoop(float z0, float z1, float r)
        {
            s.Turned(ST, 2, Mid1, Mid1, 28, new[] { (z0, 0f), (z0, r - 0.04f), (z0 + 0.03f, r), (z1 - 0.03f, r), (z1, r - 0.04f), (z1, 0f) }, skip: (k, _) => k == 2);
            s.Turned(CYN, 2, Mid1, Mid1, 28, new[] { (z0 + 0.03f, r), (z1 - 0.03f, r) }, glow: true, crease: 24);
        }
        Hoop(0.1f, 0.22f, 0.32f); Hoop(0.94f, 1.06f, 0.42f); // (a cone: the rounds lean in towards the back)
        s.Turned(DK, 2, Mid1, Mid1, 16, new[] { (0.21f, 0.17f), (0.95f, 0.26f) });
        for (int i = 0; i < 12; i++) { float a = MathF.Tau * (i + 0.5f) / 12; Vector3 b = Polar(0.235f, a, 0.21f), e = Polar(0.33f, a, 0.95f); Round(s, b, Vector3.Normalize(e - b), (e - b).Length() - 0.01f, 0.058f); }
        s.Turned(DK, 2, Mid1, Mid1, 12, new[] { (0.11f, 0.13f), (0.06f, 0.13f), (0.04f, 0.1f), (0.04f, 0f) });
        // The gun: a shoulder off the drum, a slim body, four motors round it, a flare to the barrels.
        s.Turned(ST, 2, Mid1, Mid1, 24, new[] { (1.05f, 0.27f), (1.12f, 0.25f), (1.22f, 0.17f), (1.86f, 0.165f), (2.0f, 0.2f), (2.12f, 0.255f), (2.2f, 0.255f), (2.2f, 0f) }, crease: 32);
        for (int j = 0; j < 4; j++)
        {
            Vector3 o = Polar(0.205f, MathF.PI / 4 + j * MathF.PI / 2, 0);
            s.Turned(DK, 2, o.X, o.Y, 10, new[] { (1.27f, 0f), (1.27f, 0.055f), (1.3f, 0.075f), (1.62f, 0.075f), (1.62f, 0.05f), (1.8f, 0.05f), (1.8f, 0f) });
        }
        for (int j = 0; j < 4; j++)
        {
            int side = _side = j;
            Foot(s, 0, false, () =>
            {
                PadOn(s, side, 0.15f, 0.06f, 0.98f);
                foreach (var (a, b, c, d) in new[] { (0.1f, 0.22f, 0.12f, 0.2f), (0.8f, 0.93f, 0.96f, 1.04f) }) Taper(s, MID, side, (0.455f, 0.12f, a, b), (a < 0.5f ? 0.28f : 0.38f, 0.09f, c, d));
            });
            Foot(s, 1, false, () =>
            {
                PadOn(s, side, 0.19f, 1.25f, 1.85f);
                foreach (var (a, b, c, d) in new[] { (1.31f, 1.41f, 1.4f, 1.48f), (1.69f, 1.79f, 1.62f, 1.7f) }) Taper(s, MID, side, (0.455f, 0.14f, a, b), (0.14f, 0.07f, c, d));
            });
        }
        Common(s, 0.21f, 0.2f);
        Rotary(s, Mid1, Mid1, 2.2f, 2.9f);
    }

    // ================================================================ C: the prow
    static void FixProw(Sheet s)
    {
        const int n = 32;
        // How far out its ridges stand (they face the four sides), and how full the flats between them are: a kite at the back, round at the barrels.
        var rows = new (float Z, float R, float P)[] { (0.1f, 0.2f, 1.5f), (0.2f, 0.31f, 1.3f), (0.4f, 0.4f, 1.2f), (0.62f, 0.43f, 1.17f), (0.92f, 0.43f, 1.17f), (1.22f, 0.415f, 1.18f), (1.44f, 0.395f, 1.21f), (1.52f, 0.388f, 1.23f), (1.85f, 0.35f, 1.37f), (2.2f, 0.305f, 1.65f) };
        Vector3 At(int k, int i)
        {
            var q = rows[Math.Clamp(k - 1, 0, rows.Length - 1)];
            if (k == 0 || k == rows.Length + 1) return new(Mid1, Mid1, q.Z);
            float a = MathF.Tau * i / n, c = MathF.Abs(MathF.Cos(a)), d = MathF.Abs(MathF.Sin(a));
            return Polar(q.R / MathF.Pow(MathF.Pow(c, q.P) + MathF.Pow(d, q.P), 1 / q.P), a, q.Z);
        }
        bool Lit(int k, int i) => k == 7;
        bool Open(int k, int i) => k is 4 or 5 && i % 8 is >= 2 and <= 5;
        s.Drape(ST, rows.Length + 2, n, At, wrapI: true, skip: (k, i) => Lit(k, i) || Open(k, i), crease: 26);
        s.Drape(CYN, rows.Length + 2, n, At, wrapI: true, skip: (k, i) => !Lit(k, i), crease: 26, glow: true, about: new(Mid1, Mid1, 1.48f));
        Windows(s, At, 4, 6, n, 2, 0.62f, 1.22f, 4, 0.055f, 0.1f, 0.255f);
        s.Turned(DK, 2, Mid1, Mid1, 12, new[] { (0.11f, 0.13f), (0.06f, 0.13f), (0.04f, 0.1f), (0.04f, 0f) });
        // Its four ridges run on past it, each to a point beside the barrels.
        for (int j = 0; j < 4; j++)
        {
            float turn = j * MathF.PI / 2; var z = new[] { 2.17f, 2.42f, 2.66f, 2.85f }; var o = new[] { 0.301f, 0.296f, 0.286f, 0.268f }; var half = new[] { 36f, 26f, 13f, 2.5f };
            s.Drape(ST, 4, 7, (k, i) =>
            {
                float d = (i < 5 ? i - 2 : i == 5 ? 2 : -2) / 2f * half[k] * MathF.PI / 180, c = MathF.Abs(MathF.Cos(d)), e = MathF.Abs(MathF.Sin(d)), full = 1.65f;
                return Polar(i < 5 ? o[k] / MathF.Pow(MathF.Pow(c, full) + MathF.Pow(e, full), 1 / full) : 0.238f, turn + d, z[k]);
            }, wrapI: true, crease: 40);
        }
        for (int j = 0; j < 4; j++)
        {
            int side = _side = j;
            Foot(s, 0, false, () => { PadOn(s, side, 0.16f, 0.34f, 0.92f); Taper(s, MID, side, (0.455f, 0.12f, 0.38f, 0.88f), (0.37f, 0.09f, 0.45f, 0.81f)); });
            Foot(s, 1, false, () => { PadOn(s, side, 0.16f, 1.14f, 1.72f); Taper(s, MID, side, (0.455f, 0.12f, 1.18f, 1.68f), (0.33f, 0.09f, 1.25f, 1.61f)); });
        }
        Common(s, 0.33f, 0.2f);
        Rotary(s, Mid1, Mid1, 2.2f, 2.9f);
    }
}
