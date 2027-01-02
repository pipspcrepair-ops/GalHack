using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The landing gear, one look at its own three sizes (owner, 31 Dec: "1", the closed one with plated arms): a housing under a plate that fills the block's
/// top (mount) face, and in it a leg folded (<see cref="LandingLeg"/>), drawn as it lies there and moved by its block's state (<see cref="MotionKind.Leg"/>).
/// Hazard colours stand only where something moves or pinches: the housing's lower rims, and the pins' caps.
/// </summary>
public static partial class Looks
{
    static void Gear(Sheet s, float W, float H, float D) => new GearDrawing(s, LandingLeg.Of(W, D)).Draw();

    /// <summary>What only the drawing of a size needs, m: how deep its thigh and shin are, its pins' radii, the thigh's beams and the shin from the middle, the fork at the shin's end, where the plated shin, its neck and its calf plate end along it, half its shoe, and where its floor begins, behind the shoe and all its thigh comes to, and before it, past all its knee comes to.</summary>
    readonly record struct GearShape(float Thigh, float Shin, float HipPin, float KneePin, float AnklePin, (float In, float Out) Beam, float ShinOut, (float In, float Out) Fork, float Eye, float Plated, float Neck, float Calf, float Shoe, float Floor, float Front);

    sealed class GearDrawing
    {
        readonly Sheet _s;
        readonly LandingLeg _l;
        readonly GearShape _g;
        readonly float W, D, w, a;
        readonly bool _wide;
        readonly Vector2 A, K, E;

        public GearDrawing(Sheet s, LandingLeg leg)
        {
            (_s, _l, W, D) = (s, leg, leg.Width, leg.Length);
            (w, _wide, A, K, E) = (W / 2, W > 1.5f, leg.Hip, leg.Knee, leg.AnklePin);
            a = w - 0.085f; // the housing's inside
            _g = leg == LandingLeg.Standard ? new(0.25f, 0.19f, 0.085f, 0.10f, 0.055f, (0.183f, 0.29f), 0.15f, (0.085f, 0.15f), 0.085f, 0.60f, 0.66f, 0.30f, 0.75f, 0.78f, 0.79f)
                : leg == LandingLeg.Heavy ? new(0.35f, 0.29f, 0.13f, 0.17f, 0.08f, (0.50f, 0.80f), 0.46f, (0.18f, 0.36f), 0.10f, 0.40f, 0.64f, 0.24f, 0.78f, 0.81f, 0.83f)
                : new(0.38f, 0.33f, 0.15f, 0.19f, 0.08f, (0.52f, 0.80f), 0.48f, (0.19f, 0.38f), 0.105f, 0.55f, 0.80f, 0.36f, 1.78f, 1.81f, 1.84f);
        }

        public void Draw()
        {
            _s.Fine = true;
            Housing();
            On(Limb.Thigh, Thigh);
            On(Limb.Shin, Shin);
            Rams();
            On(Limb.Hub, Hub);
            On(Limb.Shoe, Shoe);
            _s.Fine = false;
            foreach (var (face, shows) in new[] { ("+y", "the mount plate"), ("-y", "the shoe, its cleats"), ("+x", "the cheek, its hip pin's cap"), ("-x", "the other cheek"), ("+z", "the knee's end"), ("-z", "the hip's end") }) _s.On(face, shows);
        }

        /// <summary>Draws a limb: it moves as the leg does.</summary>
        void On(Limb limb, Action draw)
        {
            var (pivot, arm) = _l.Hangs(limb);
            _s.Moving = PartMotion.Leg(limb, Box(pivot), Box(arm) - Box(Vector3.Zero));
            draw();
            _s.Moving = null;
        }

        // ---- the machine ----------------------------------------------------------------------------------------------

        void Housing()
        {
            // It draws in under the plate, then a cove opens to the block's whole footprint against the hull.
            Vector3[] Ring(float u, float v, float y, float c)
            {
                float x = w - u, z = D / 2 - v;
                return new Vector3[] { new(x - c, y, z), new(x, y, z - c), new(x, y, -z + c), new(x - c, y, -z), new(-x + c, y, -z), new(-x, y, -z + c), new(-x, y, z - c), new(-x + c, y, z) };
            }
            Vector3[] low = Ring(0.025f, 0.02f, 0.82f, 0.02f), waist = Ring(0.085f, 0.085f, 0.86f, 0.03f), neck = Ring(0.085f, 0.085f, 0.915f, 0.03f), top = Ring(0, 0, 1, 0);
            Loft(low, waist, DK, false);
            Loft(waist, neck, DP, false);
            Solid(DP, new[] { low }, Vector3.UnitY); // (seen from under, round the leg)
            Body(() => Loft(neck, top, DP));
            foreach (int q in new[] { -1, 1 })
            {
                Body(() => Prism(Z((D / 2 - 0.02f, 0.83f), (D / 2 - 0.02f, 0.17f), (D / 2 - 0.17f, 0), (-D / 2 + 0.12f, 0), (-D / 2 + 0.02f, 0.1f), (-D / 2 + 0.02f, 0.83f)), Side(q, w - 0.085f, w - 0.025f), DK, 0.018f));
                Stripes(q, w - 0.025f, -D / 2 + 0.17f, _g.Shoe, 0.025f, 0.095f);
                float z0 = -D / 2 + 0.14f, z1 = A.X - _g.HipPin - 0.13f; // a raised plate, bolted
                Prism(Z((z0, 0.17f), (z1 - 0.12f, 0.17f), (z1, 0.29f), (z1, 0.78f), (z0, 0.78f)), Side(q, w - 0.03f, w - 0.008f), MID, 0.01f, laidOn: -q);
                int n = D < 3 ? 3 : 4;
                for (int k = 0; k < n; k++)
                    foreach (float y in new[] { 0.23f, 0.72f })
                    {
                        float z = z0 + 0.07f + (z1 - 0.12f - z0 - 0.14f) * k / (n - 1);
                        Round(new(q * (w - 0.01f), y, z), new(q * w, y, z), 0.022f, HB, 6, false);
                    }
                Round(new(q * (w - 0.03f), A.Y, A.X), new(q * (w - 0.006f), A.Y, A.X), _g.HipPin + 0.075f, MID, 12, false); // the hip pin's cap
                Round(new(q * (w - 0.01f), A.Y, A.X), new(q * w, A.Y, A.X), _g.HipPin + 0.01f, ORN, 12, false);
            }
            Body(() => Plank(-a, 0.17f, D / 2 - 0.08f, a, 0.83f, D / 2 - 0.03f, DK));
            Body(() => Plank(-a, 0.1f, -D / 2 + 0.03f, a, 0.83f, -D / 2 + 0.075f, DK));
            // Its floor before and behind the shoe, which shuts what is left. (No Body: the block weighs at its middle.)
            foreach (var (q, f, rise, high) in new[] { (1, _g.Floor, 0.13f, 0.16f), (-1, _g.Front, 0.075f, 0.12f) })
                Prism(Z((q * f, 0), (q * (D / 2 - rise - 0.04f), 0), (q * (D / 2 - 0.04f), high), (q * f, 0.05f)), (-a, a), DK, 0.01f);
            for (int k = 0; k < 3; k++) // ribs across both ends, sloped into them
                foreach (int q in new[] { 1, -1 })
                {
                    float y = 0.32f + 0.16f * k;
                    Prism(Z((q * (D / 2 - 0.031f), y - 0.015f), (q * (D / 2 - 0.031f), y + 0.065f), (q * (D / 2 - 0.004f), y + 0.04f), (q * (D / 2 - 0.004f), y + 0.01f)), (-a + 0.05f, a - 0.05f), MID, 0, buried: 0);
                }
            Pin(A, -w + 0.03f, w - 0.03f, _g.HipPin, HB, 12, ends: false);
        }

        /// <summary>A place along the thigh (0 the hip, 1 the knee), so far off it to the side that is up when it is folded.</summary>
        Vector2 P(float t, float off = 0) => Vector2.Lerp(A, K, t) + new Vector2(K.Y - A.Y, -(K.X - A.X)) / Vector2.Distance(A, K) * off;
        /// <summary>The same along the shin (0 the knee, 1 the ankle), off to the side that is down when it is folded.</summary>
        Vector2 S(float t, float off = 0) => Vector2.Lerp(K, E, t) + new Vector2(E.Y - K.Y, -(E.X - K.X)) / Vector2.Distance(K, E) * off;

        void Thigh()
        {
            float d = _g.Thigh, i = _g.Beam.In, o = _g.Beam.Out;
            foreach (int q in new[] { -1, 1 })
            {
                Arm(A, K, d, d * 0.88f, Side(q, i, o), ST, 0.02f, 4);
                Arm(P(0.22f), P(0.76f), d * 0.56f, d * 0.46f, Side(q, o, o + 0.012f), MID, 0.005f, 3, laidOn: -q);
                foreach (float t in new[] { 0.24f, 0.74f }) { Vector2 c = P(t); Round(new(q * (o + 0.012f), c.Y, c.X), new(q * (o + 0.024f), c.Y, c.X), 0.026f, HB, 6, false); }
            }
            Arm(P(0.10f), P(0.30f), d * 0.55f, d * 0.5f, (-i, i), MID, 0.015f, 3);
            Prism(new[] { P(0.48f, d * 0.34f), P(0.88f, d * 0.34f), P(0.88f, d * 0.45f), P(0.48f, d * 0.47f) }, (-i - 0.02f, i + 0.02f), ST, 0.01f); // the cover between its beams, with a slope where it meets each
            foreach (int q in new[] { -1, 1 }) Gusset(q * i, q * (i - (_wide ? 0.06f : 0.05f)), t => (P(t, d * 0.345f), P(t, d * 0.345f - 0.06f)), 0.48f, 0.80f, ST);
            foreach (int q in new[] { -1, 1 }) Round(new(q * i, K.Y, K.X), new(q * (o + 0.035f), K.Y, K.X), _g.KneePin, HB, 12, false);
            Pin(K, -i, i, _g.KneePin, HB, 12, ends: false);
            foreach (int q in new[] { -1, 1 }) Round(new(q * (o + 0.03f), K.Y, K.X), new(q * (o + 0.05f), K.Y, K.X), _g.KneePin * 0.72f, ORN, 12, false);
            Vector2 at = _l.RamPin;
            Pin(at, -i, i, _wide ? 0.045f : 0.03f, HB, 10, ends: false);
            foreach (float c in RamsAt) Pin(at, c - RamR - 0.04f, c + RamR + 0.04f, RamR * 0.75f, HB, 12);
        }

        void Shin()
        {
            float d = _g.Shin, o = _g.ShinOut, te = _g.Plated, eye = _g.Eye, f0 = _g.Fork.In, f1 = _g.Fork.Out;
            Arm(K, S(te), d, d, (-o, o), ST, 0.025f, 4);
            foreach (int q in new[] { -1, 1 })
            {
                Arm(S(0.2f), S(te - 0.02f), d * 0.6f, d * 0.6f, Side(q, o, o + 0.012f), MID, 0.005f, 3, laidOn: -q);
                Arm(S(te - 0.14f), E, d * 0.82f, eye * 2, Side(q, f0, f1), ST, 0.015f, 3); // the fork that holds the ankle
            }
            Vector3[] Across(float x, float t, float half) => new[] { (-x, -half), (x, -half), (x, half), (-x, half) }.Select(c => { Vector2 p = S(t, c.Item2); return new Vector3(c.Item1, p.Y, p.X); }).ToArray();
            Loft(Across(o, te - 0.03f, d * 0.44f), Across(f1, _g.Neck, eye + 0.02f), ST); // it draws in to that
            if (_wide) Prism(new[] { S(0.2f, -d * 0.5f - 0.012f), S(te, -d * 0.5f - 0.012f), S(te, -d * 0.4f), S(0.2f, -d * 0.4f) }, (-0.3f, 0.3f), MID, 0.005f, buried: 2);
            // The calf plate: folded, it shuts the housing's front end under the shin.
            float calf = _g.Calf, i = _g.Beam.In;
            Prism(new[] { S(0.04f, d * 0.5f - 0.02f), S(calf, d * 0.5f - 0.01f), S(calf - 0.04f, d * 0.5f + 0.03f), S(0.08f, d * 0.5f + 0.03f) }, (-a + 0.03f, a - 0.03f), DP, 0.015f);
            foreach (int q in new[] { -1, 1 }) Gusset(q * o, q * (o + MathF.Min(i - o - 0.008f, 0.05f)), t => (S(t, d * 0.5f - 0.015f), S(t, d * 0.5f - 0.05f)), 0.08f, calf - 0.02f, DP);
        }

        float[] RamsAt => _wide ? new[] { -0.32f, 0.32f } : new[] { 0f };
        float RamR => _wide ? 0.075f : 0.055f;

        void Rams()
        {
            Vector2 top = _l.RamTop, pin = _l.RamPin;
            float d = Vector2.Distance(top, pin), barrel = d - 0.09f;
            Vector3 At(float x, float q) { Vector2 p = Vector2.Lerp(top, pin, q / d); return new(x, p.Y, p.X); }
            On(Limb.Barrel, () => { foreach (float c in RamsAt) { Round(At(c, 0), At(c, barrel), RamR, DK, 12, far: false); Round(At(c, barrel - 0.05f), At(c, barrel + 0.02f), RamR + 0.015f, MID, 12); } });
            // (The rod runs up its barrel, near its whole length: out as far as the leg goes, its end is still in it.)
            On(Limb.Rod, () => { foreach (float c in RamsAt) Round(At(c, 0.06f), At(c, d), RamR * 0.62f, LT, 10, false); });
        }

        void Hub()
        {
            Pin(E, -_g.Fork.Out - 0.018f, _g.Fork.Out + 0.018f, _g.AnklePin, HB, 12);
            Pin(E, -_g.Fork.In, _g.Fork.In, _g.Eye * 0.86f, MID, 12, ends: false); // (from the one side of the fork to the other)
        }

        void Shoe()
        {
            float half = _g.Shoe, fw = a - 0.03f;
            const float h = 0.105f;
            Prism(Z((-half, 0.07f), (-half + 0.09f, 0.03f), (half - 0.09f, 0.03f), (half, 0.07f), (half, h), (-half, h)), (-fw, fw), DP, 0.02f);
            int n = D < 3 ? 6 : 11;
            for (int k = 0; k < n; k++) { float z = -half + 0.14f + (2 * half - 0.28f) * k / (n - 1); Prism(Z((z - 0.05f, 0), (z + 0.05f, 0), (z + 0.075f, 0.035f), (z - 0.075f, 0.035f)), (-fw + 0.05f, fw - 0.05f), MID, 0, buried: 2); } // cleats
            foreach (float z in new[] { -half + 0.13f, half - 0.13f }) Prism(Z((z - 0.055f, h - 0.005f), (z + 0.055f, h - 0.005f), (z + 0.025f, h + 0.025f), (z - 0.025f, h + 0.025f)), (-fw + 0.08f, fw - 0.08f), MID, 0, buried: 0);
            // Two lugs hold the ankle's second pin, their feet spread, a slope before and behind.
            float pin = _g.AnklePin * 0.9f, thick = _wide ? 0.11f : 0.055f, lx = _g.Fork.In - (_wide ? 0.05f : 0.03f), from = _g.Eye * 0.86f + 0.018f, y = E.Y;
            foreach (int q in new[] { -1, 1 })
            {
                Vector3[] Lug(float z) => new Vector3[] { new(-lx * 1.35f, h - 0.01f, z), new(-lx, h + 0.05f, z), new(-lx, y, z), new(-lx * 0.55f, y + pin + 0.03f, z), new(lx * 0.55f, y + pin + 0.03f, z), new(lx, y, z), new(lx, h + 0.05f, z), new(lx * 1.35f, h - 0.01f, z) };
                Loft(Lug(q * from), Lug(q * (from + thick)), ST);
                Vector3[] Slope(float x) => new Vector3[] { new(x, h - 0.005f, q * (from + thick)), new(x, h - 0.005f, q * (from + thick + 0.07f)), new(x, h + 0.07f, q * (from + thick)) };
                Loft(Slope(-lx * 1.2f), Slope(lx * 1.2f), ST);
            }
            Round(new(0, y, -from - thick - 0.015f), new(0, y, from + thick + 0.015f), pin, HB, 12);
        }

        // ---- its pieces: every one convex, x across, y up from the block's underside, z along, -z its front -------------------

        static Vector2[] Z(params (float Z, float Y)[] p) => p.Select(q => new Vector2(q.Z, q.Y)).ToArray();
        static (float, float) Side(int q, float x0, float x1) => q > 0 ? (x0, x1) : (-x1, -x0);

        /// <summary>A point in the look's box.</summary>
        Vector3 Box(Vector3 p) => _s.Point(w - p.X, p.Y, D / 2 - p.Z);

        /// <summary>A piece the block is solid by, and is met and sealed by: the housing's walls.</summary>
        void Body(Action draw) { _s.Fine = false; draw(); _s.Fine = true; }

        void Solid(uint col, IReadOnlyList<Vector3[]> faces, Vector3? middle = null) => _s.Faces(col, faces.Select(f => f.Select(Box).ToArray()).ToList(), middle is { } m ? Box(m) : null);

        /// <summary>An outline (z, y) drawn out across x, its rims crimped by <paramref name="b"/>.</summary>
        /// <param name="buried">The side of it, from this point of the outline to the next, that is in another piece: not drawn.</param>
        /// <param name="laidOn">Laid on another piece to its -x (-1) or +x (1): nothing of it is drawn there.</param>
        void Prism(Vector2[] o, (float From, float To) x, uint col, float b, int buried = -1, int laidOn = 0)
        {
            int n = o.Length;
            float twice = 0;
            for (int k = 0; k < n; k++) twice += o[k].X * o[(k + 1) % n].Y - o[(k + 1) % n].X * o[k].Y;
            if (twice < 0) (o, buried) = (o.Reverse().ToArray(), buried < 0 ? -1 : (2 * n - 2 - buried) % n);
            var way = new Vector2[n];
            for (int k = 0; k < n; k++) { Vector2 e = Vector2.Normalize(o[(k + 1) % n] - o[k]); way[k] = new(e.Y, -e.X); }
            var inner = new Vector2[n];
            for (int k = 0; k < n; k++) { Vector2 p = way[(k + n - 1) % n], q = way[k]; inner[k] = o[k] - (p + q) / (1 + Vector2.Dot(p, q)) * b; }
            Vector3 At(float x, Vector2 p) => new(x, p.Y, p.X);
            var faces = new List<Vector3[]>();
            if (laidOn != 1) faces.Add(inner.Select(p => At(x.To, p)).ToArray());
            if (laidOn != -1) faces.Add(inner.Select(p => At(x.From, p)).ToArray());
            float from = laidOn == -1 ? x.From : x.From + b, to = laidOn == 1 ? x.To : x.To - b;
            for (int k = 0; k < n; k++)
            {
                int j = (k + 1) % n;
                if (k != buried) faces.Add(new[] { At(from, o[k]), At(to, o[k]), At(to, o[j]), At(from, o[j]) });
                if (b == 0 || k == buried) continue;
                if (laidOn != 1) faces.Add(new[] { At(to, o[k]), At(x.To, inner[k]), At(x.To, inner[j]), At(to, o[j]) });
                if (laidOn != -1) faces.Add(new[] { At(from, o[k]), At(x.From, inner[k]), At(x.From, inner[j]), At(from, o[j]) });
            }
            Vector2 mid = o.Aggregate((p, q) => p + q) / n;
            Solid(col, faces, At((x.From + x.To) / 2, mid));
        }

        void Plank(float x0, float y0, float z0, float x1, float y1, float z1, uint col) => Prism(Z((z0, y0), (z1, y0), (z1, y1), (z0, y1)), (x0, x1), col, 0.02f);

        /// <summary>A flat arm from one pin to another, so deep at its rounded ends.</summary>
        void Arm(Vector2 p, Vector2 q, float deep0, float deep1, (float, float) x, uint col, float b, int flats, int laidOn = 0)
        {
            float t = MathF.Atan2(q.Y - p.Y, q.X - p.X);
            var o = new List<Vector2>();
            foreach (var (at, deep, from) in new[] { (q, deep1, -MathF.PI / 2), (p, deep0, MathF.PI / 2) })
                for (int k = 0; k <= flats; k++) { float r = t + from + MathF.PI * k / flats; o.Add(at + new Vector2(MathF.Cos(r), MathF.Sin(r)) * deep / 2); }
            Prism(o.ToArray(), x, col, b, laidOn: laidOn);
        }

        void Pin(Vector2 at, float x0, float x1, float r, uint col, int n, bool ends = true) => Round(new(x0, at.Y, at.X), new(x1, at.Y, at.X), r, col, n, ends, ends);

        /// <summary>A round bar from one point to another, with or without the end it starts and the end it stops at.</summary>
        void Round(Vector3 p, Vector3 q, float r, uint col, int n, bool near = true, bool far = true)
        {
            Vector3 d = Vector3.Normalize(q - p), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)), v = Vector3.Cross(d, u);
            Vector3[] End(Vector3 at) => Enumerable.Range(0, n).Select(k => at + (u * MathF.Cos(MathF.Tau * k / n) + v * MathF.Sin(MathF.Tau * k / n)) * r).ToArray();
            Vector3[] at0 = End(p), at1 = End(q);
            var faces = Enumerable.Range(0, n).Select(k => new[] { at0[k], at0[(k + 1) % n], at1[(k + 1) % n], at1[k] }).ToList();
            if (near) faces.Add(at0);
            if (far) faces.Add(at1);
            Solid(col, faces, (p + q) / 2);
        }

        /// <summary>Flat faces between two loops of as many points; shut at both.</summary>
        void Loft(Vector3[] a, Vector3[] b, uint col, bool ends = true)
        {
            int n = a.Length;
            var faces = Enumerable.Range(0, n).Select(k => new[] { a[k], a[(k + 1) % n], b[(k + 1) % n], b[k] }).ToList();
            if (ends) { faces.Add(a); faces.Add(b); }
            Solid(col, faces, a.Concat(b).Aggregate((p, q) => p + q) / (2 * n));
        }

        /// <summary>A sloping strip in an inner corner, from an upright face at <paramref name="x"/> out to <paramref name="to"/>, from one place along an arm to another: each its corner and the point up that face.</summary>
        void Gusset(float x, float to, Func<float, (Vector2 In, Vector2 Up)> at, float t0, float t1, uint col)
        {
            Vector3[] End(float t) { var (p, q) = at(t); return new Vector3[] { new(x, p.Y, p.X), new(x, q.Y, q.X), new(to, p.Y, p.X) }; }
            Loft(End(t0), End(t1), col);
        }

        /// <summary>Yellow and black, slanted, along a cheek's lower rim, where the shoe goes past. Side by side: none lies on another.</summary>
        void Stripes(int q, float x, float z0, float z1, float y0, float y1)
        {
            const float step = 0.11f;
            float high = y1 - y0, last = z0, lastTop = z0;
            void Lay(float a0, float b0, float a1, float b1, uint col) => Solid(col, new[] { new Vector3[] { new(q * x, y0, a0), new(q * x, y0, b0), new(q * x, y1, b1), new(q * x, y1, a1) } }, new(0, y0, z0));
            for (float z = z0 + 0.02f; z + step / 2 + high <= z1; z += step)
            {
                Lay(last, z, lastTop, z + high, YEL);
                Lay(z, last = z + step / 2, z + high, lastTop = z + step / 2 + high, HB);
            }
            Lay(last, z1, lastTop, z1, YEL);
        }
    }

    public sealed partial class Sheet
    {
        /// <summary>
        /// A piece by its own flat faces, in the look's box, each looking away from <paramref name="middle"/> (unset, the middle of its points): a crimped or lofted one,
        /// whose faces are given, not found. A face with corners in one place is drawn without them. A moving piece's lie on no side of the block, however it stands folded.
        /// </summary>
        public Part Faces(uint col, List<Vector3[]> faces, Vector3? middle = null)
        {
            var all = faces.SelectMany(f => f).ToList();
            Vector3 mid = middle ?? all.Aggregate((a, b) => a + b) / all.Count;
            var polygons = new List<Polygon>();
            foreach (Vector3[] f in faces)
            {
                var corners = f.Where((p, i) => Vector3.DistanceSquared(p, f[(i + 1) % f.Length]) > 1e-10f).ToArray();
                if (corners.Length < 3) continue;
                Polygon p = Relief.Facet(corners, corners.Aggregate((a, b) => a + b) / corners.Length - mid);
                if (Moving != null) p.Boundary = null;
                polygons.Add(p);
            }
            return Add(polygons, col, false);
        }
    }
}
