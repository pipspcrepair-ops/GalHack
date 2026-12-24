using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The spotlights, a style to each way one aims from the face it is fixed on (owner, 18 Dec: "different stylings for angled lights"),
/// and the lamps. Each stands on its back (the sheet's bottom), its tilt towards the sheet's +z; every turn of the block is open, so a
/// style aims its way off any side of a hull.
/// </summary>
public static partial class Looks
{
    /// <summary>
    /// A lamp that shines a beam, in its type's frame: its lens's middle, the way it faces, and the edge of its mouth, in order round it.
    /// The light leaves the lens and the beam seen in the air starts on that edge, so neither ever stands off its lamp.
    /// </summary>
    public sealed record LampBeam(Vector3 Lens, Vector3 Aim, Vector3[] Rim);

    public sealed partial class Sheet
    {
        /// <summary>The look's lamp, if it shines a beam (<see cref="LampBeam"/>).</summary>
        public LampBeam Beam;

        /// <summary>Its lamp's middle, the way it faces and the edge its light comes out of, in order round it.</summary>
        void Shine(Vector3 lens, Vector3 aim, IEnumerable<Vector3> rim) =>
            Beam = new LampBeam(Point(lens.X, lens.Y, lens.Z), Vector3.Normalize(Vector(aim.X, aim.Y, aim.Z)), rim.Select(p => Point(p.X, p.Y, p.Z)).ToArray());

        /// <summary>A hoop round an axis any way it lies: from <paramref name="back"/> to <paramref name="front"/> along it from a point, between two radii; a piece to each step round, as what stands on its inside touches one of them.</summary>
        void Hoop(Vector3 at, Vector3 aim, float r0, float r1, float back, float front, uint col, int n = 24)
        {
            Vector3 u = Vector3.Normalize(Vector3.Cross(aim, MathF.Abs(aim.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(aim, u);
            Vector3 Out(int i) => u * MathF.Cos(MathF.Tau * i / n) + v * MathF.Sin(MathF.Tau * i / n);
            Vector3 P(int i, float r, float t) { Vector3 p = at + aim * t + Out(i) * r; return Point(p.X, p.Y, p.Z); }
            Vector3 V(Vector3 d) => Vector(d.X, d.Y, d.Z);
            for (int i = 0; i < n; i++)
            {
                Vector3 o = V(Out(i) + Out(i + 1)), a = V(aim);
                Add(new List<Polygon>
                {
                    Relief.Facet(new[] { P(i, r1, back), P(i + 1, r1, back), P(i + 1, r1, front), P(i, r1, front) }, o),
                    Relief.Facet(new[] { P(i, r0, back), P(i + 1, r0, back), P(i + 1, r0, front), P(i, r0, front) }, -o),
                    Relief.Facet(new[] { P(i, r0, front), P(i + 1, r0, front), P(i + 1, r1, front), P(i, r1, front) }, a),
                    Relief.Facet(new[] { P(i, r0, back), P(i + 1, r0, back), P(i + 1, r1, back), P(i, r1, back) }, -a),
                }, col, false, detail: true);
            }
        }

        /// <summary>What every lamp shows on its back, let into its foot round a point: its socket, and four screw holes <paramref name="screws"/> off it each way.</summary>
        void Socket(float x, float z, float r, float screws, float deep)
        {
            _on = new Slab(0, 0, 0, 1, 1, 1);
            Side back = On("-y", "lamp socket, four screw holes");
            back.Hole(x, z, r, deep).Ring(x, z, r * 0.6f, r * 0.82f, deep * 0.6f, MID).Disc(x, z, r * 0.2f, deep * 0.75f, LT);
            foreach (float a in new[] { -screws, screws }) foreach (float b in new[] { -screws, screws }) back.Hole(x + a, z + b, 0.025f, deep, DP, 12);
        }

        /// <summary>What its other five sides show.</summary>
        void Tells(string top, string front, string behind, string right, string left)
        {
            foreach (var (face, shows) in new[] { ("+y", top), ("+z", front), ("-z", behind), ("+x", right), ("-x", left) }) Shows[FaceDir(face)] = shows;
        }

        /// <summary>A round lamp's face: its bezel standing <paramref name="deep"/> out round a lens, the glass a shallow dome well under two guard bars across.</summary>
        void Lamp(Vector3 at, Vector3 aim, float lens, float rim, float deep, uint bezel)
        {
            Hoop(at, aim, lens, rim, 0f, deep, bezel);
            Vector3 u = Vector3.Normalize(Vector3.Cross(aim, MathF.Abs(aim.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(aim, u);
            Shine(at + aim * deep * 0.35f, aim, Enumerable.Range(0, 32).Select(i => at + aim * deep + (u * MathF.Cos(MathF.Tau * i / 32) + v * MathF.Sin(MathF.Tau * i / 32)) * lens));
            Hull(LAMP, true, Enumerable.Range(0, 24).SelectMany(i => new[] { (lens, 0f), (lens * 0.75f, deep * 0.35f) }.Select(k =>
                at + aim * k.Item2 + (u * MathF.Cos(MathF.Tau * i / 24) + v * MathF.Sin(MathF.Tau * i / 24)) * k.Item1)).ToArray());
            Finely(() =>
            {
                foreach (float k in new[] { -0.4f, 0.4f }) Link3(at + aim * deep * 0.8f + u * lens * k - v * lens * 0.95f, at + aim * deep * 0.8f + u * lens * k + v * lens * 0.95f, aim, 0.012f, 0.012f, 0.02f, DK);
            });
        }

        // ---- the four spotlights
        /// <summary>A, straight out: a finned drum on a bolted foot.</summary>
        public void SpotDrum()
        {
            Vector3 m = new(0.5f, 0, 0.5f), up = Vector3.UnitY;
            Strut(m, m + up * 0.07f, 0.36f, 0.36f, DK, 8);
            Strut(m + up * 0.07f, m + up * 0.2f, 0.15f, 0.2f, MID, 20);
            Strut(m + up * 0.2f, m + up * 0.6f, 0.28f, 0.3f, HOUSE, 24);
            // Its ballast on one side, its cable's riser on the next, the cable's own box low on the one across: no side is another's copy.
            Box(0.76f, 0.16f, 0.36f, 0.93f, 0.52f, 0.64f, MID);
            Box(0.42f, 0.05f, 0.77f, 0.58f, 0.58f, 0.87f, MID);
            Box(0.08f, 0.02f, 0.34f, 0.24f, 0.2f, 0.66f, DK);
            Socket(0.5f, 0.5f, 0.15f, 0.2f, 0.045f);
            Tells("a round lamp in its bezel", "a finned drum, its cable riser up it", "a finned drum on its foot", "a finned drum, its ballast box on it", "a finned drum, its cable box at its foot");
            foreach (float t in new[] { 0.26f, 0.34f, 0.42f }) Hoop(m, up, 0.28f, 0.35f, t, t + 0.03f, DK);
            Lamp(m + up * 0.6f, up, 0.27f, 0.36f, 0.12f, LT);
            Finely(() => { foreach (var (x, z) in new[] { (0.23f, 0.5f), (0.77f, 0.5f), (0.5f, 0.23f), (0.5f, 0.77f) }) Strut(new Vector3(x, 0.07f, z), new Vector3(x, 0.095f, z), 0.028f, 0.028f, LT, 6); });
        }

        /// <summary>B, halfway over: a searchlight slung in a yoke on a turntable.</summary>
        public void SpotYoke()
        {
            Vector3 n = Vector3.Normalize(new Vector3(0, 1, 1)), c = new(0.5f, 0.5f, 0.46f);
            Strut(new Vector3(0.5f, 0, 0.47f), new Vector3(0.5f, 0.06f, 0.47f), 0.3f, 0.3f, DK, 20);
            Strut(new Vector3(0.5f, 0.06f, 0.47f), new Vector3(0.5f, 0.1f, 0.47f), 0.2f, 0.2f, MID, 20);
            Box(0.085f, 0.1f, 0.39f, 0.915f, 0.15f, 0.55f, MID);
            foreach (float x in new[] { 0.13f, 0.87f })
            {
                Link3(new Vector3(x, 0.19f, 0.47f), c with { X = x, Z = 0.47f }, Vector3.UnitX, 0.08f, 0.08f, 0.06f, MID);
                float into = x < 0.5f ? 1f : -1f;
                Strut(new Vector3(x - into * 0.05f, 0.5f, 0.47f), new Vector3(x + into * 0.16f, 0.5f, 0.47f), 0.045f, 0.045f, LT, 12); // (the pins it hangs on)
            }
            // The wheel that locks its tilt on one arm, the motor that turns it on the other.
            Strut(new Vector3(0.89f, 0.5f, 0.47f), new Vector3(0.96f, 0.5f, 0.47f), 0.14f, 0.13f, DK, 20);
            Box(0.03f, 0.17f, 0.37f, 0.11f, 0.42f, 0.57f, DK);
            Socket(0.5f, 0.47f, 0.13f, 0.18f, 0.04f);
            Tells("a searchlight tipped halfway over in its yoke", "a searchlight's face in its yoke", "a searchlight's back in its yoke", "its yoke's arm and the wheel that locks it", "its yoke's arm and the motor that turns it");
            Strut(c - n * 0.3f, c - n * 0.2f, 0.1f, 0.2f, DK, 24);
            Strut(c - n * 0.2f, c + n * 0.17f, 0.2f, 0.27f, HOUSE, 24);
            Hoop(c, n, 0.2f, 0.285f, -0.06f, -0.02f, DK);
            Lamp(c + n * 0.17f, n, 0.25f, 0.31f, 0.11f, LT);
        }

        /// <summary>C, along the face it is fixed on: a low fairing with the lamp at its mouth, under a brow.</summary>
        public void SpotPod()
        {
            Vector3 n = Vector3.UnitZ;
            Box(0.2f, 0, 0.1f, 0.8f, 0.04f, 0.8f, DK);
            // Its ballast box against one flank, its cable's conduit along the other.
            Box(0.72f, 0, 0.3f, 0.88f, 0.22f, 0.6f, MID);
            Strut(new Vector3(0.19f, 0.07f, 0.16f), new Vector3(0.19f, 0.07f, 0.66f), 0.05f, 0.05f, MID, 12);
            Socket(0.5f, 0.45f, 0.13f, 0.2f, 0.03f);
            Tells("a low fairing under its brow", "a round lamp at a fairing's mouth", "a fairing's tail", "a fairing, its ballast box against it", "a fairing, a conduit along it");
            Vector3[] Arch(float z, float half, float high) => Enumerable.Range(0, 13).Select(i =>
                new Vector3(0.5f - half * MathF.Cos(MathF.PI * i / 12), 0.04f + (high - 0.04f) * MathF.Sin(MathF.PI * i / 12), z)).ToArray();
            Hull(HOUSE, Arch(0.05f, 0.1f, 0.12f).Concat(Arch(0.4f, 0.26f, 0.4f)).Concat(Arch(0.8f, 0.27f, 0.5f)).ToArray());
            Hull(DK, Arch(0.8f, 0.24f, 0.46f).Concat(Arch(0.84f, 0.24f, 0.46f)).ToArray());
            Lamp(new Vector3(0.5f, 0.245f, 0.84f), n, 0.15f, 0.19f, 0.08f, LT);
            // The brow, over the mouth and on past it.
            Hull(HOUSE, Arch(0.8f, 0.27f, 0.5f).Where(p => p.Y > 0.4f).SelectMany(p => new[] { p, p with { Y = p.Y - 0.04f }, p with { Z = 0.97f, Y = p.Y - 0.02f }, p with { Z = 0.97f, Y = p.Y - 0.05f } }).ToArray());
            Finely(() => { for (int i = 0; i < 3; i++) Box(0.4f, 0.28f, 0.28f + i * 0.09f, 0.6f, 0.365f + i * 0.026f, 0.31f + i * 0.09f, DK); });
        }

        /// <summary>D, cornerwise along the face and a little off it: a flat floodlight of six lamps, fins at its back.</summary>
        public void SpotFlood()
        {
            Vector3 n = Vector3.Normalize(new Vector3(1, 0.5f, 1)), u = Vector3.Normalize(new Vector3(1, 0, -1)), v = Vector3.Cross(u, n);
            if (v.Y < 0) v = -v;
            Vector3 c = new(0.565f, 0.4f, 0.565f);
            Vector3 P(float a, float b, float t) => c + u * a + v * b + n * t;
            Vector3[] Slab(float a0, float b0, float a1, float b1, float t0, float t1) => new[] { t0, t1 }.SelectMany(t => new[] { P(a0, b0, t), P(a1, b0, t), P(a1, b1, t), P(a0, b1, t) }).ToArray();
            Shine(P(0, 0, 0.02f), n, new[] { P(-0.35f, -0.21f, 0.05f), P(0.35f, -0.21f, 0.05f), P(0.35f, 0.21f, 0.05f), P(-0.35f, 0.21f, 0.05f) });
            Hull(DK, new[] { 0f, 0.05f }.SelectMany(y => new[] { new Vector3(0.1f, y, 0.1f), new Vector3(0.62f, y, 0.1f), new Vector3(0.62f, y, 0.3f), new Vector3(0.3f, y, 0.62f), new Vector3(0.1f, y, 0.62f) }).ToArray());
            Box(0.6f, 0, 0.08f, 0.78f, 0.36f, 0.24f, MID); // its ballast, to one side of it
            Socket(0.28f, 0.28f, 0.1f, 0.15f, 0.035f);
            Tells("a tilted floodlight's edge and fins", "a floodlight of six lamps", "a floodlight's fins and its ballast box", "a floodlight of six lamps past its ballast box", "a floodlight's fins on its post");
            Strut(new Vector3(0.36f, 0.09f, 0.36f), P(0, -0.06f, -0.14f), 0.1f, 0.08f, MID, 12);
            Hull(HOUSE, Slab(-0.38f, -0.25f, 0.38f, 0.25f, -0.06f, 0f).Concat(Slab(-0.3f, -0.17f, 0.3f, 0.17f, -0.16f, -0.16f)).ToArray());
            for (int i = 0; i < 6; i++) { float a = -0.25f + i * 0.1f; Finely(() => Hull(DK, Slab(a - 0.012f, -0.15f, a + 0.012f, 0.15f, -0.24f, -0.1f))); }
            // The frame round the lamps, and between them.
            foreach (var (a0, b0, a1, b1) in new[] { (-0.38f, 0.21f, 0.38f, 0.25f), (-0.38f, -0.25f, 0.38f, -0.21f), (-0.38f, -0.21f, -0.35f, 0.21f), (0.35f, -0.21f, 0.38f, 0.21f),
                         (-0.35f, -0.015f, 0.35f, 0.015f), (-0.135f, -0.21f, -0.105f, 0.21f), (0.105f, -0.21f, 0.135f, 0.21f) })
                Finely(() => Hull(LT, Slab(a0, b0, a1, b1, -0.005f, 0.05f)));
            foreach (var (a0, a1) in new[] { (-0.35f, -0.135f), (-0.105f, 0.105f), (0.135f, 0.35f) }) foreach (var (b0, b1) in new[] { (-0.21f, -0.015f), (0.015f, 0.21f) })
                Hull(LAMP, true, Slab(a0, b0, a1, b1, -0.005f, 0.02f)); // (each fills its frame)
        }

        // ---- the lamps
        /// <summary>A lamp for a ceiling: a deep frame round a ribbed diffuser, two tubes bright in it.</summary>
        public void LampPanel()
        {
            Box(0.12f, 0, 0.12f, 0.88f, 0.06f, 0.88f, HOUSE);
            var back = On("-y", "lamp socket, cable way, four screw holes");
            back.Hole(0.38f, 0.38f, 0.2f, 0.045f).Ring(0.38f, 0.38f, 0.12f, 0.165f, 0.03f, MID).Disc(0.38f, 0.38f, 0.04f, 0.035f, LT);
            back.Cut(0.34f, 0.61f, 0.42f, 0.71f, 0.045f, DP);
            foreach (float a in new[] { 0.09f, 0.67f }) foreach (float b in new[] { 0.09f, 0.67f }) back.Hole(a, b, 0.035f, 0.045f, DP, 12);
            Tells("a framed lamp, two tubes behind its ribs", "edge on", "edge on", "edge on", "edge on");
            foreach (var (x0, z0, x1, z1) in new[] { (0.12f, 0.12f, 0.88f, 0.2f), (0.12f, 0.8f, 0.88f, 0.88f), (0.12f, 0.2f, 0.2f, 0.8f), (0.8f, 0.2f, 0.88f, 0.8f) })
                Hull(LT, new Vector3(x0, 0.06f, z0), new Vector3(x1, 0.06f, z0), new Vector3(x0, 0.06f, z1), new Vector3(x1, 0.06f, z1),
                    new Vector3(x0 + 0.02f, 0.13f, z0 + 0.02f), new Vector3(x1 - 0.02f, 0.13f, z0 + 0.02f), new Vector3(x0 + 0.02f, 0.13f, z1 - 0.02f), new Vector3(x1 - 0.02f, 0.13f, z1 - 0.02f));
            Box(0.2f, 0.06f, 0.2f, 0.8f, 0.075f, 0.8f, 0xb9a878, true);
            foreach (float z in new[] { 0.36f, 0.64f }) Frustum(0, 0.085f, z, 0.03f, 0.03f, 0.22f, 0.78f, LAMP, 12, glow: true);
            Finely(() => { for (int i = 0; i < 5; i++) Box(0.28f + i * 0.11f - 0.008f, 0.06f, 0.2f, 0.28f + i * 0.11f + 0.008f, 0.125f, 0.8f, DK); });
        }

        /// <summary>A lamp set into a ceiling: a closed housing that fills its metre, and in its face, well under its frame, a glass in four strips between ribs.</summary>
        public void LampSetIn()
        {
            Box(0, 0, 0, 1, 1, 1, MID);
            const float edge = 0.11f, deep = 0.06f, glass = 0.04f, rim = 0.045f, rib = 0.024f;
            Rec face = Face("+y", "a wide lamp set in, four strips of glass between ribs").Cut(edge, edge, 1 - edge, 1 - edge, deep, DK);
            float from = edge + rim, strip = (1 - 2 * from - 3 * rib) / 4;
            for (int i = 0; i < 4; i++)
            {
                float u = from + i * (strip + rib);
                face.Stand(R(u, from, u + strip, 1 - from), LAMP, true, glass);
                if (i < 3) face.Stand(R(u + strip, from, u + strip + rib, 1 - from), LT, false, glass + 0.008f);
            }
            Side front = On("+y");
            foreach (float a in new[] { edge / 2, 1 - edge / 2 }) foreach (float b in new[] { edge / 2, 1 - edge / 2 }) front.Hole(a, b, 0.018f, 0.012f, DP, 12);
            Side back = Face("-y", "lamp socket, cable way, four screw holes");
            back.Hole(0.5f, 0.5f, 0.2f, 0.045f).Ring(0.5f, 0.5f, 0.12f, 0.165f, 0.03f, MID).Disc(0.5f, 0.5f, 0.04f, 0.035f, LT);
            back.Cut(0.46f, 0.76f, 0.54f, 0.88f, 0.045f, DP);
            foreach (float a in new[] { 0.12f, 0.88f }) foreach (float b in new[] { 0.12f, 0.88f }) back.Hole(a, b, 0.035f, 0.045f, DP, 12);
            // Its four sides, which a ceiling hides: the cable's gland, the ballast's lid, the vents and the maker's plate.
            Face("+x", "its cable's way, a gland at its middle").Cut(0.08f, 0.38f, 0.92f, 0.62f, 0.05f, DP).Ring(0.5f, 0.5f, 0.06f, 0.1f, 0.04f, LT);
            Rec lid = Face("-x", "its ballast's lid, four bolts").Cut(0.2f, 0.25f, 0.8f, 0.75f, 0.05f, HB);
            foreach (float a in new[] { 0.26f, 0.74f }) foreach (float b in new[] { 0.31f, 0.69f }) lid.Disc(a, b, 0.022f, 0.012f, LT);
            Side vents = Face("+z", "its vents");
            for (int i = 0; i < 4; i++) vents.Cut(0.25f, 0.29f + i * 0.12f, 0.75f, 0.35f + i * 0.12f, 0.05f, DP);
            Face("-z", "its maker's plate, low on it").Cut(0.18f, 0.1f, 0.82f, 0.36f, 0.045f, LT);
        }

        /// <summary>A strip along a wall or overhead where there is no room for a lamp that stands out: a slim bar as long as its block, so that several end to end make one line, its glass 6 cm out: 3 over a heavy wall panel, whose raised edge it passes.</summary>
        public void LampStrip()
        {
            Box(0, 0, 0.44f, 1, 0.04f, 0.56f, DK);
            Side back = On("-y", "a slim bar: its cable's way, two screw holes");
            back.Cut(0.42f, 0.03f, 0.58f, 0.09f, 0.015f, DP);
            foreach (float a in new[] { 0.1f, 0.9f }) back.Hole(a, 0.06f, 0.018f, 0.015f, DP, 12);
            Tells("a strip of glass between two caps", "edge on", "edge on", "edge on", "edge on");
            Box(0.03f, 0.04f, 0.465f, 0.97f, 0.06f, 0.535f, LAMP, true);
            foreach (float x in new[] { 0f, 0.97f }) Box(x, 0.04f, 0.455f, x + 0.03f, 0.06f, 0.545f, LT);
        }

        /// <summary>A lamp for a bulkhead: a glass dome in a cage, on a round foot.</summary>
        public void LampCage()
        {
            Vector3 m = new(0.5f, 0, 0.5f), up = Vector3.UnitY;
            Strut(m, m + up * 0.06f, 0.26f, 0.26f, DK, 24);
            Socket(0.5f, 0.5f, 0.1f, 0.15f, 0.04f);
            Tells("a glass dome in its cage", "edge on", "edge on", "edge on", "edge on");
            Strut(m + up * 0.06f, m + up * 0.11f, 0.22f, 0.2f, LT, 24);
            Hull(LAMP, true, new[] { (0.11f, 0.15f), (0.26f, 0.15f), (0.33f, 0.12f), (0.37f, 0.05f) }.SelectMany(k => Enumerable.Range(0, 20).Select(i =>
                m + up * k.Item1 + new Vector3(MathF.Cos(MathF.Tau * i / 20), 0, MathF.Sin(MathF.Tau * i / 20)) * k.Item2)).ToArray());
            Hoop(m, up, 0.172f, 0.2f, 0.22f, 0.245f, DK);
            Finely(() =>
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 o = new(MathF.Cos(MathF.PI / 2 * i + MathF.PI / 4), 0, MathF.Sin(MathF.PI / 2 * i + MathF.PI / 4)), h = new(-o.Z, 0, o.X);
                    Link3(m + o * 0.19f + up * 0.09f, m + o * 0.185f + up * 0.29f, h, 0.013f, 0.013f, 0.026f, DK);
                    Link3(m + o * 0.185f + up * 0.29f, m + o * 0.07f + up * 0.41f, h, 0.013f, 0.013f, 0.026f, DK);
                }
                Strut(m + up * 0.365f, m + up * 0.425f, 0.08f, 0.08f, DK, 16);
            });
        }
    }
}
