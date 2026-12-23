using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The command chair's three looks (owner, 22 Dec: "Keep all the command chairs and hovercraft as styles, with A of each the default."; the
/// approved drawings, F:\Galhack test\chair-bike-looks\command-chair.png): A the pilot seat, B the captain's chair, C the salvager's seat.
/// All keep one box, pan, armrests 0.60 m apart, bare (owner, 13 Dec: no sticks), and a console with the chair's lit chevron: the sitter
/// is fitted to the solid parts, so the pan's top and the armrests' stand at the same heights on each. Nothing is lit but that screen
/// and the two lamps on the console's top.
/// </summary>
public static partial class Looks
{
    const uint WRAP = 0xba2026, OLIVEDRAB = 0x687054, TAN = 0x7a3e22, STITCH = 0x462214, SEATSHELL = 0xd6cebc, WELD = 0xc48028, CRATE = 0x465450, PADDARK = 0x18191c, SHELLDARK = 0x303640, HOUSING = 0x282b32, WORN = 0x4a382a;

    static readonly PartFinish ChairScreen = new() { Symbol = DeviceSymbol.Chevron };
    static readonly PartFinish ChairLampA = new() { Anim = LightAnim.Strobe, Speed = 0.6f }, ChairLampB = new() { Anim = LightAnim.Strobe, Speed = 0.4f };

    /// <summary>A chair drawn in metres from the middle of its floor: x to its right, y up, -z ahead (its box 1 × 2 × 3).</summary>
    sealed class ChairKit
    {
        public readonly Sheet S;
        public ChairKit(Sheet s) => S = s;

        static Vector3 P(float x, float y, float z) => new(0.5f - x, y, 1.5f - z);
        static Vector3 P(Vector3 p) => P(p.X, p.Y, p.Z);

        public Part Hull(uint col, params Vector3[] points) => S.Hull(col, points.Select(P).ToArray());

        /// <summary>A box with its edges cut <paramref name="cut"/> deep.</summary>
        public Part Box(float x0, float x1, float y0, float y1, float z0, float z1, uint col, float cut = 0f)
        {
            if (x1 < x0) (x0, x1) = (x1, x0);
            if (cut <= 0f) return S.Box(0.5f - x1, y0, 1.5f - z1, 0.5f - x0, y1, 1.5f - z0, col);
            S.Plane(0.5f - x1, y0, 1.5f - z1, 0.5f - x0, y1, 1.5f - z0);
            return Hull(col, (from x in new[] { (x0, cut), (x1, -cut) } from y in new[] { (y0, cut), (y1, -cut) } from z in new[] { (z0, cut), (z1, -cut) }
                from k in Enumerable.Range(0, 3)
                select new Vector3(x.Item1 + (k == 0 ? 0 : x.Item2), y.Item1 + (k == 1 ? 0 : y.Item2), z.Item1 + (k == 2 ? 0 : z.Item2))).ToArray());
        }

        /// <summary>A round bar, or a cone, between two points.</summary>
        public Part Bar(Vector3 a, Vector3 b, float r0, uint col, float? r1 = null, int n = 12)
        {
            Vector3 w = Vector3.Normalize(b - a), u = Vector3.Normalize(Vector3.Cross(w, MathF.Abs(w.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(w, u);
            return Hull(col, Enumerable.Range(0, n).SelectMany(i =>
            {
                Vector3 d = u * MathF.Cos(MathF.Tau * (i + 0.5f) / n) + v * MathF.Sin(MathF.Tau * (i + 0.5f) / n);
                return new[] { a + d * r0, b + d * (r1 ?? r0) };
            }).ToArray());
        }

        /// <summary>A side outline (z, y) carried from x0 to x1.</summary>
        public Part Side(float x0, float x1, uint col, params (float Z, float Y)[] outline) => Hull(col, outline.SelectMany(q => new[] { new Vector3(x0, q.Y, q.Z), new Vector3(x1, q.Y, q.Z) }).ToArray());

        /// <summary>The same points on both sides of the middle, one piece.</summary>
        public Part Both(uint col, params (float X, float Y, float Z)[] points) => Hull(col, points.SelectMany(p => new[] { new Vector3(p.X, p.Y, p.Z), new Vector3(-p.X, p.Y, p.Z) }).ToArray());

        /// <summary>The same points, one piece on one side.</summary>
        public Part One(int side, uint col, params (float X, float Y, float Z)[] points) => Hull(col, points.Select(p => new Vector3(side * p.X, p.Y, p.Z)).ToArray());

        /// <summary>A pipe through points, its corners rounded.</summary>
        public void Pipe(float r, uint col, float bend, params Vector3[] path) => S.Hose(r, col, bend, path.Select(q => { Vector3 p = P(q); return (p.X, p.Y, p.Z); }).ToArray());

        /// <summary>A strip of hazard stripes lying on a level top.</summary>
        public void Hazard(float x0, float x1, float y, float z0, float z1) => Trimmed(() => Box(x0, x1, y - 0.003f, y + 0.002f, z0, z1, DeviceDetail.HazardYellow).Finish = HazardBand);

        /// <summary>Fine detail on what stands under it.</summary>
        public void Trimmed(Action draw) => Trim(S, draw);

        /// <summary>The pan a sitter sits on: the same top, front, back and width on every chair, seams across it.</summary>
        public void Pan(uint col, uint seam, float cut, params float[] seams)
        {
            Painted(S, () => Box(-0.3f, 0.3f, 0.4f, 0.5f, -0.05f, 0.55f, col, cut));
            foreach (float z in seams) S.Rect("+y", cut + 0.003f, z + 0.05f, 0.6f - cut - 0.003f, z + 0.058f, seam);
        }

        /// <summary>The armrests, bare on top, each on a post that leans forward from beside the pan.</summary>
        public void Arms(uint pad, uint post, float z0 = 0.44f, float z1 = 0.52f)
        {
            foreach (int k in new[] { -1, 1 })
            {
                Box(k * 0.3f, k * 0.37f, 0.67f, 0.72f, -0.05f, 0.55f, pad, 0.012f);
                Side(k * 0.3f, k * 0.36f, post, (z0, 0.42f), (z1, 0.42f), (z1, 0.67f), (z0 - 0.1f, 0.67f));
                Box(k * 0.28f, k * 0.36f, 0.405f, 0.445f, z0, z1, post);
            }
        }

        /// <summary>The chair's lit screen, 4 mm proud of a sloped face: its bottom's middle, its width, the way up it, and how deep it is set.</summary>
        public void Screen(Vector3 foot, float wide, Vector3 up, float deep = 0.006f)
        {
            Vector3 right = Vector3.UnitX * wide / 2f, n = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitX));
            if (n.Y < 0) n = -n;
            Hull(LT, new[] { foot - right, foot + right, foot - right + up, foot + right + up }.SelectMany(p => new[] { p - n * deep, p + n * 0.004f }).ToArray());
            Part screen = S.Parts[^1];
            (screen.Style, screen.Finish) = (PartStyle.Glow, ChairScreen);
        }

        /// <summary>A plate lying on a sloped face: its corner, its way across and up, how proud it stands.</summary>
        public void Plate(Vector3 at, Vector3 across, Vector3 up, float proud, uint col) => Plate(at, at + across, at + up, at + across + up, proud, col);

        /// <summary>The same by its corners, so plates on a face that narrows share their edge from end to end.</summary>
        public void Plate(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float proud, uint col)
        {
            Vector3 n = Vector3.Normalize(Vector3.Cross(d - a, b - c));
            if (n.Y < 0) n = -n;
            Trimmed(() => Hull(col, new[] { a, b, c, d }.SelectMany(p => new[] { p - n * 0.004f, p + n * proud }).ToArray()));
        }

        /// <summary>The two lamps on a console's top, its right and its left.</summary>
        public void Lamps(float x, float y, float z0, float z1)
        {
            foreach (int k in new[] { -1, 1 })
                Trimmed(() =>
                {
                    Box(k * x - 0.03f, k * x + 0.03f, y - 0.004f, y + 0.013f, z0, z1, LT);
                    Part lamp = S.Detail[^1];
                    (lamp.Style, lamp.Finish) = (PartStyle.Glow, k > 0 ? ChairLampA : ChairLampB);
                });
        }

        public void Sides(string front, string back, string right, string left, string top, string under)
        {
            foreach (var (face, shows) in new[] { ("+z", front), ("-z", back), ("-x", right), ("+x", left), ("+y", top), ("-y", under) }) S.Face(face, shows);
        }
    }

    /// <summary>A: a wrapped flight seat on floor rails, its shell round the shoulders; a low raked console on two legs.</summary>
    static void ChairPilot(Sheet s, float W, float H, float D)
    {
        var k = new ChairKit(s);
        k.Sides("raked console on two legs", "shell with its gas strut", "seat side, on rails", "seat side, on rails", "seat, console", "floor plate and rails");
        k.Box(-0.36f, 0.36f, 0, 0.05f, -0.25f, 0.75f, DK);
        k.Hazard(-0.355f, 0.355f, 0.05f, 0.68f, 0.745f);
        k.Hazard(-0.355f, 0.355f, 0.05f, -0.245f, -0.18f);
        foreach (int x in new[] { -1, 1 })
        {
            k.Box(x * 0.17f, x * 0.23f, 0.048f, 0.1f, -0.155f, 0.655f, LT);
            k.Side(x * 0.2f - 0.04f, x * 0.2f + 0.04f, SHELLDARK, (0.02f, 0.098f), (0.5f, 0.098f), (0.4f, 0.402f), (0.1f, 0.402f));
        }
        k.Box(-0.12f, 0.12f, 0.12f, 0.36f, 0.05f, 0.45f, MID);
        k.Box(-0.05f, 0.05f, 0.35f, 0.405f, 0.15f, 0.35f, MID);
        foreach (float y in new[] { 0.16f, 0.29f }) k.Box(-0.17f, 0.17f, y, y + 0.03f, 0.2f, 0.3f, DK); // what holds the box to the seat's legs
        k.Pan(WRAP, PADDARK, 0.03f, 0.12f, 0.32f);
        k.Arms(PADDARK, SHELLDARK);
        k.Both(SHELLDARK, (0.27f, 0.41f, 0.56f), (0.27f, 0.41f, 0.72f), (0.33f, 0.8f, 0.58f), (0.33f, 0.8f, 0.8f), (0.29f, 1.34f, 0.6f), (0.25f, 1.34f, 0.84f), (0.15f, 1.6f, 0.62f), (0.13f, 1.6f, 0.8f));
        k.Box(-0.25f, 0.25f, 0.42f, 0.48f, 0.54f, 0.6f, SHELLDARK);
        foreach (int x in new[] { -1, 1 })
            k.One(x, SHELLDARK, (0.3f, 0.82f, 0.62f), (0.42f, 0.88f, 0.6f), (0.28f, 1.3f, 0.64f), (0.39f, 1.24f, 0.62f), (0.41f, 0.9f, 0.46f), (0.45f, 0.93f, 0.46f), (0.385f, 1.2f, 0.46f), (0.425f, 1.16f, 0.46f), (0.31f, 0.9f, 0.74f), (0.27f, 1.24f, 0.78f));
        Painted(s, () =>
        {
            for (int i = 0; i < 4; i++) { float y = 0.54f + i * 0.185f, w = 0.235f - 0.008f * i; k.Box(-w, w, y, y + 0.16f, 0.525f, 0.61f, WRAP, 0.02f); }
            k.Box(-0.15f, 0.15f, 1.32f, 1.54f, 0.52f, 0.64f, WRAP, 0.03f);
        });
        // The harness over the pads, its buckle, and the strut behind.
        k.Trimmed(() =>
        {
            foreach (int x in new[] { -1, 1 }) k.Box(x * 0.08f, x * 0.12f, 0.545f, 1.26f, 0.5215f, 0.53f, PADDARK);
            k.Box(-0.055f, 0.055f, 0.6f, 0.68f, 0.516f, 0.53f, LT, 0.004f);
            k.Bar(new(0, 0.55f, 0.78f), new(0, 1.15f, 0.86f), 0.045f, LT);
            k.Bar(new(0, 0.5f, 0.773f), new(0, 0.72f, 0.803f), 0.06f, DK);
            k.Box(-0.1f, 0.1f, 1.14f, 1.24f, 0.8f, 0.9f, DK, 0.01f);
        });
        // The console: a wedge on two legs, the knees free between them.
        foreach (int x in new[] { -1, 1 }) k.Side(x * 0.36f - 0.05f, x * 0.36f + 0.05f, SHELLDARK, (-1.48f, 0), (-1.05f, 0), (-1.1f, 0.1f), (-1.22f, 0.52f), (-1.46f, 0.52f));
        k.Side(-0.44f, 0.44f, HOUSING, (-1.48f, 0.5f), (-1.2f, 0.5f), (-0.98f, 0.6f), (-1.36f, 0.84f), (-1.48f, 0.84f));
        Vector3 foot = new(0, 0.6f, -0.98f), up = new(0, 0.24f, -0.38f);
        k.Screen(foot + up * 0.12f, 0.42f, up * 0.76f);
        foreach (int x in new[] { -1, 1 })
            for (int i = 0; i < 3; i++) k.Plate(foot + new Vector3(x * 0.33f - 0.07f, 0, 0) + up * (0.1f + 0.27f * i), Vector3.UnitX * 0.14f, up * 0.17f, 0.012f, i == 1 ? MID : DK);
        Painted(s, () => k.Trimmed(() => k.Box(-0.3f, 0.3f, 0.835f, 0.852f, -1.47f, -1.4f, WRAP)));
        k.Lamps(0.38f, 0.84f, -1.46f, -1.4f);
    }

    /// <summary>B: a broad padded chair on a round pedestal, its console in five facets round the sleeper on one trunk.</summary>
    static void ChairCaptain(Sheet s, float W, float H, float D)
    {
        var k = new ChairKit(s);
        k.Sides("curved console on its trunk", "broad cream back", "padded side, pedestal", "padded side, pedestal", "seat, curved console", "round feet");
        Vector3 At(float y, float z = 0.25f) => new(0, y, z);
        k.Bar(At(0), At(0.05f), 0.36f, DK, n: 24);
        k.Bar(At(0.048f), At(0.075f), 0.31f, DeviceDetail.HazardYellow, n: 24).Finish = HazardBand;
        k.Bar(At(0.048f), At(0.09f), 0.27f, DK, n: 24);
        k.Bar(At(0.04f), At(0.33f), 0.1f, LT, 0.075f, 16);
        k.Bar(At(0.3f), At(0.375f), 0.1f, DK, 0.25f, 16);
        k.Side(-0.32f, 0.32f, SEATSHELL, (-0.1f, 0.36f), (-0.047f, 0.42f), (0.6f, 0.42f), (0.6f, 0.36f));
        k.Pan(TAN, STITCH, 0.03f, 0.12f, 0.32f);
        k.Arms(TAN, SEATSHELL, 0.42f, 0.53f);
        k.Both(SEATSHELL, (0.3f, 0.41f, 0.6f), (0.33f, 0.6f, 0.6f), (0.37f, 0.95f, 0.66f), (0.35f, 1.36f, 0.72f), (0.24f, 1.62f, 0.76f), (0.27f, 0.41f, 0.7f), (0.33f, 0.95f, 0.8f), (0.3f, 1.36f, 0.86f), (0.2f, 1.6f, 0.86f));
        Painted(s, () =>
        {
            k.Both(TAN, (0.25f, 0.52f, 0.553f), (0.27f, 0.95f, 0.57f), (0.24f, 1.22f, 0.61f), (0.25f, 0.52f, 0.64f), (0.27f, 0.95f, 0.7f), (0.24f, 1.22f, 0.74f));
            k.Both(TAN, (0.22f, 1.27f, 0.6f), (0.24f, 1.4f, 0.62f), (0.16f, 1.54f, 0.66f), (0.22f, 1.27f, 0.74f), (0.24f, 1.4f, 0.76f), (0.16f, 1.54f, 0.78f));
        });
        k.Trimmed(() =>
        {
            foreach (float y in new[] { 0.68f, 0.86f, 1.04f }) { float z = y < 0.95f ? 0.553f + (y - 0.52f) * 0.0395f : 0.57f + (y - 0.95f) * 0.148f; k.Box(-0.23f, 0.23f, y, y + 0.012f, z - 0.0025f, z + 0.02f, STITCH); }
            foreach (int x in new[] { -1, 1 }) k.Box(x * 0.335f, x * 0.362f, 1.02f, 1.32f, 0.71f, 0.76f, LT);
        });
        // The console: five facets round the sleeper, each rising to a flat top at the back.
        k.Bar(At(0, -1.22f), At(0.05f, -1.22f), 0.26f, DK, n: 24);
        k.Both(SEATSHELL, (0.16f, 0.045f, -1.38f), (0.16f, 0.045f, -1.1f), (0.34f, 0.585f, -1.44f), (0.3f, 0.585f, -1.12f));
        (float X, float Z)[] near = { (-0.48f, -1.0f), (-0.3f, -1.17f), (-0.12f, -1.24f), (0.12f, -1.24f), (0.3f, -1.17f), (0.48f, -1.0f) };
        (float X, float Z)[] far = { (-0.49f, -1.2f), (-0.36f, -1.4f), (-0.14f, -1.49f), (0.14f, -1.49f), (0.36f, -1.4f), (0.49f, -1.2f) };
        const float low = 0.66f, high = 0.8f, ridge = 0.5f; // how far back the slope stops: where the cockpit's screen stands
        for (int i = 0; i < 5; i++)
        {
            int f = i;
            Vector3 On(float u, float v)
            {
                Vector2 a = Vector2.Lerp(new(near[f].X, near[f].Z), new(near[f + 1].X, near[f + 1].Z), u), b = Vector2.Lerp(new(far[f].X, far[f].Z), new(far[f + 1].X, far[f + 1].Z), u), p = Vector2.Lerp(a, b, v);
                return new Vector3(p.X, low + (high - low) * MathF.Min(1f, v / ridge), p.Y);
            }
            Vector3 Down(Vector3 p) => p with { Y = 0.58f };
            k.Hull(HOUSING, new[] { On(0, 0), On(1, 0), On(0, ridge), On(1, ridge), On(0, 1), On(1, 1), Down(On(0, 0)), Down(On(1, 0)), Down(On(0, 1)), Down(On(1, 1)) });
            if (i == 2) k.Screen((On(0, 0.05f) + On(1, 0.05f)) / 2f, 0.2f, (On(0, 0.45f) + On(1, 0.45f) - On(0, 0.05f) - On(1, 0.05f)) / 2f);
            else foreach (float v in new[] { 0.06f, 0.2f, 0.34f }) k.Plate(On(0.16f, v), On(0.84f, v), On(0.16f, v + 0.14f), On(0.84f, v + 0.14f), v == 0.2f ? 0.006f : 0.01f, v == 0.2f ? MID : LT); // (they meet, the middle one lower)
        }
        k.Pipe(0.018f, LT, 0.03f, near.Select(p => new Vector3(p.X * 0.96f, 0.61f, p.Z + 0.014f)).ToArray());
        k.Lamps(0.1f, high, -1.475f, -1.425f);
    }

    /// <summary>C: a welded tube frame with strapped canvas pads; a crate on splayed legs for a console, its screen in a round bezel.</summary>
    static void ChairSalvage(Sheet s, float W, float H, float D)
    {
        var k = new ChairKit(s);
        k.Sides("crate console on splayed legs", "tube frame, strapped pads", "tube frame, spring", "tube frame, spring", "canvas seat, crate", "tube runners");
        const float t = 0.024f;
        foreach (int x in new[] { -1, 1 })
        {
            float a = x * 0.27f, c = x * 0.15f;
            k.Pipe(t, WELD, 0.05f, new(a, 0.025f, -0.12f), new(a, 0.025f, 0.74f), new(a, 0.36f, 0.62f), new(a, 1.28f, 0.73f), new(x * 0.16f, 1.52f, 0.75f), new(0, 1.52f, 0.75f));
            k.Pipe(t, WELD, 0.05f, new(a, 0.03f, -0.1f), new(a, 0.374f, -0.02f), new(a, 0.374f, 0.6f));
            k.Trimmed(() =>
            {
                k.Bar(new(a, 0.05f, 0.68f), new(a, 0.36f, 0.02f), 0.016f, WELD, n: 8);
                k.Bar(new(c, 0.06f, 0.12f), new(c, 0.405f, 0.12f), 0.035f, PADDARK);
                for (int i = 0; i < 5; i++) k.Bar(new(c, 0.09f + i * 0.05f, 0.12f), new(c, 0.11f + i * 0.05f, 0.12f), 0.058f, LT, n: 12);
                k.Bar(new(x * 0.338f, 0.38f, 0.48f), new(x * 0.338f, 0.67f, 0.5f), 0.017f, WELD, n: 8);
                k.Bar(new(a, 0.4f, 0.48f), new(x * 0.35f, 0.4f, 0.48f), 0.017f, WELD, n: 8);
            });
            k.Box(x * 0.3f, x * 0.37f, 0.66f, 0.72f, -0.05f, 0.55f, WORN, 0.015f);
            k.Trimmed(() => { foreach (float z in new[] { 0.02f, 0.24f, 0.46f }) k.Box(x * 0.2985f, x * 0.3715f, 0.6585f, 0.7215f, z, z + 0.03f, PADDARK); });
        }
        k.Trimmed(() =>
        {
            foreach (var (y, z) in new[] { (0.03f, -0.1f), (0.03f, 0.7f), (0.7f, 0.665f), (1.1f, 0.71f) }) k.Bar(new(-0.27f, y, z), new(0.27f, y, z), 0.02f, WELD, n: 10);
            foreach (float z in new[] { 0.12f }) k.Bar(new(-0.27f, 0.06f, z), new(0.27f, 0.06f, z), 0.018f, WELD, n: 10);
        });
        foreach (int x in new[] { -1, 1 }) k.Box(x * 0.27f - 0.035f, x * 0.27f + 0.035f, 0, 0.075f, 0.085f, 0.155f, DK, 0.01f); // the feet its runners are clamped in
        k.Pan(OLIVEDRAB, PADDARK, 0.035f);
        foreach (int x in new[] { -1, 1 }) s.Rect("+y", 0.3f + x * 0.16f - 0.022f, 0.037f, 0.3f + x * 0.16f + 0.022f, 0.563f, PADDARK);
        Painted(s, () =>
        {
            k.Both(OLIVEDRAB, (0.255f, 0.52f, 0.56f), (0.255f, 0.88f, 0.58f), (0.255f, 0.88f, 0.68f), (0.255f, 0.52f, 0.65f));
            k.Both(OLIVEDRAB, (0.255f, 0.92f, 0.58f), (0.255f, 1.26f, 0.62f), (0.255f, 1.26f, 0.72f), (0.255f, 0.92f, 0.69f));
        });
        k.Box(-0.14f, 0.14f, 1.32f, 1.49f, 0.62f, 0.735f, WORN, 0.02f);
        k.Box(-0.05f, 0.05f, 1.45f, 1.53f, 0.68f, 0.745f, WORN);
        k.Trimmed(() =>
        {
            foreach (int x in new[] { -1, 1 })
            {
                float a = x * 0.16f - 0.022f, b = x * 0.16f + 0.022f;
                k.Hull(PADDARK, new[] { a, b }.SelectMany(q => new Vector3[] { new(q, 0.53f, 0.556f), new(q, 0.875f, 0.5755f), new(q, 0.53f, 0.57f), new(q, 0.875f, 0.59f) }).ToArray());
                k.Hull(PADDARK, new[] { a, b }.SelectMany(q => new Vector3[] { new(q, 0.93f, 0.577f), new(q, 1.25f, 0.6145f), new(q, 0.93f, 0.59f), new(q, 1.25f, 0.63f) }).ToArray());
                k.Box(x * 0.16f - 0.03f, x * 0.16f + 0.03f, 0.74f, 0.78f, 0.5605f, 0.58f, LT);
            }
        });
        k.Box(-0.268f, 0.268f, 0.03f, 0.055f, 0.69f, 0.76f, DK);
        k.Hazard(-0.24f, 0.24f, 0.055f, 0.695f, 0.755f);
        // The console: a welded crate, its corner bolts, and a knob each side of the scope.
        foreach (int x in new[] { -1, 1 })
        {
            foreach (var (z0, z1) in new[] { (-1.44f, -1.4f), (-1.0f, -1.08f) }) { k.Bar(new(x * 0.42f, 0.008f, z0), new(x * 0.36f, 0.44f, z1), t, WELD); k.Box(x * 0.42f - 0.035f, x * 0.42f + 0.035f, 0, 0.015f, z0 - 0.035f, z0 + 0.035f, DK); }
            k.Trimmed(() => k.Bar(new(x * 0.4f, 0.14f, -1.43f), new(x * 0.4f, 0.14f, -1.03f), 0.016f, WELD, n: 8));
        }
        k.Side(-0.4f, 0.4f, CRATE, (-1.46f, 0.42f), (-1.02f, 0.42f), (-1.0f, 0.54f), (-1.2f, 0.84f), (-1.46f, 0.84f));
        Vector3 up = new(0, 0.3f, -0.2f), n = Vector3.Normalize(new Vector3(0, 0.2f, 0.3f)), mid = new Vector3(0, 0.54f, -1.0f) + up * 0.5f, along = Vector3.Normalize(up);
        k.Trimmed(() => k.Bar(mid - n * 0.004f, mid + n * 0.02f, 0.15f, LT, 0.14f, 24));
        k.Bar(mid - n * 0.004f, mid + n * 0.024f, 0.122f, HOUSING, n: 24);
        k.Screen(mid - along * 0.075f + n * 0.024f, 0.15f, along * 0.15f, 0.03f); // (through the scope, into the crate)
        k.Trimmed(() =>
        {
            foreach (int x in new[] { -1, 1 })
            {
                foreach (int j in new[] { -1, 1 })
                {
                    Vector3 q = mid + new Vector3(x * 0.27f, 0, 0) + along * (0.075f * j);
                    k.Bar(q - n * 0.004f, q + n * 0.012f, 0.055f, PADDARK, n: 16);
                    k.Bar(q - n * 0.004f, q + n * 0.034f, 0.03f, LT, 0.026f, 8);
                }
                foreach (float z in new[] { -1.43f, -1.24f }) k.Box(x * 0.36f, x * 0.38f, 0.836f, 0.85f, z, z + 0.02f, LT);
            }
        });
        k.Lamps(0.29f, 0.84f, -1.39f, -1.33f);
    }
}
