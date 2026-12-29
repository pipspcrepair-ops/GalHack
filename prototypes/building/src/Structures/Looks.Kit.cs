using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What the ship guns are drawn with, past the sheet's boxes and round pieces: a skin over a grid of points (a leg, a chute, a turned body),
/// outlines with soft corners, and the feet a fixed gun stands on. Metres, on the look's sheet.
/// </summary>
public static partial class Looks
{
    public sealed partial class Sheet
    {
        /// <summary>Pieces made while set are a foot's, there only where hull carries it (<see cref="Structures.Feet"/>).</summary>
        public Foot? Stands;

        /// <summary>The place for a foot on a side (a face's name) of the <paramref name="nth"/> cell from the back; on the back itself, -1.</summary>
        public Foot Place(string face, int nth, bool reach) =>
            new(FaceDir(face), Int3.Round(Footprint.PartPoint(_type, Point(0.5f, 0.5f, Math.Max(nth, 0) + 0.5f))), nth, reach);

        static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-14f ? Vector3.Normalize(v) : Vector3.Zero;

        /// <summary>A skin over a grid of nk by ni points. It faces away from its own middle (or in, for a bowl); edges sharper than <paramref name="crease"/> degrees stay sharp.</summary>
        public Part Drape(uint col, int nk, int ni, Func<int, int, Vector3> at, bool wrapK = false, bool wrapI = false, bool inward = false, bool glow = false, Func<int, int, bool> skip = null, float crease = 38f, PartFinish finish = null, Vector3? about = null, Vector3? way = null)
        {
            var p = new Vector3[nk, ni];
            for (int k = 0; k < nk; k++) for (int i = 0; i < ni; i++) p[k, i] = at(k, i);
            int qk = wrapK ? nk : nk - 1, qi = wrapI ? ni : ni - 1;
            Vector3 P(int k, int i) => p[(k + nk) % nk, (i + ni) % ni];
            var n = new Vector3[qk, qi];
            Vector3 mid = about ?? p.Cast<Vector3>().Aggregate(Vector3.Zero, (a, b) => a + b) / (nk * ni);
            float vote = 0;
            for (int k = 0; k < qk; k++) for (int i = 0; i < qi; i++)
            {
                Vector3 c = Vector3.Cross(P(k + 1, i + 1) - P(k, i), P(k + 1, i) - P(k, i + 1)) / 2;
                n[k, i] = Unit(c);
                Vector3 q = (P(k, i) + P(k + 1, i) + P(k, i + 1) + P(k + 1, i + 1)) / 4;
                vote += Vector3.Dot(c, way ?? q - mid);
            }
            float sign = (vote > 0 ? 1 : -1) * (inward && way == null ? -1 : 1), least = MathF.Cos(crease * MathF.PI / 180);
            Vector3 N(int k, int i, int ck, int ci) // the corner (ck, ci) of quad (k, i): the quads round it that lean near enough alike
            {
                Vector3 own = n[k, i], sum = Vector3.Zero;
                for (int a = ck - 1; a <= ck; a++) for (int b = ci - 1; b <= ci; b++)
                {
                    int u = wrapK ? (a + qk) % qk : a, v = wrapI ? (b + qi) % qi : b;
                    if (u < 0 || v < 0 || u >= qk || v >= qi || Vector3.Dot(n[u, v], own) < least) continue;
                    sum += n[u, v];
                }
                return Unit(sum) * sign;
            }
            var polys = new List<Polygon>();
            // A flat end, its ring drawn in to a point, is one face.
            bool One(int k) => Enumerable.Range(1, ni - 1).All(i => (p[k, i] - p[k, 0]).LengthSquared() < 1e-10f);
            var whole = new HashSet<int>();
            if (wrapI && !wrapK)
                foreach (var (k, ring) in new[] { (0, 1), (qk - 1, qk - 1) })
                {
                    if (!One(ring == 1 && k == 0 ? 0 : nk - 1) || skip != null && Enumerable.Range(0, qi).Any(i => skip(k, i))) continue;
                    Vector3 own = n[k, 0] * sign, tip = p[k == 0 ? 0 : nk - 1, 0];
                    if (Enumerable.Range(0, ni).Any(i => MathF.Abs(Vector3.Dot(p[ring, i] - tip, own)) > 1e-4f)) continue;
                    whole.Add(k);
                    polys.Add(Relief.Flat(Enumerable.Range(0, ni).Select(i => Point(p[ring, i].X, p[ring, i].Y, p[ring, i].Z)), TrueNormal(own)));
                }
            for (int k = 0; k < qk; k++) for (int i = 0; i < qi; i++)
            {
                if (whole.Contains(k) || skip != null && skip(k, i)) continue;
                var c = new List<(Vector3 P, Vector3 N)>();
                foreach (var (a, b) in new[] { (k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1) })
                    if (c.All(x => (x.P - P(a, b)).LengthSquared() > 1e-9f)) c.Add((P(a, b), N(k, i, a, b)));
                if (c.Count < 3) continue;
                Vector3 own = n[k, i] * sign;
                bool flat = c.Count == 3 || MathF.Abs(Vector3.Dot(c[3].P - c[0].P, Unit(Vector3.Cross(c[1].P - c[0].P, c[2].P - c[0].P)))) < 3e-3f;
                foreach (var t in flat ? new[] { c } : new[] { new List<(Vector3, Vector3)> { c[0], c[1], c[2] }, new List<(Vector3, Vector3)> { c[0], c[2], c[3] } })
                {
                    if (Vector3.Cross(t[1].Item1 - t[0].Item1, t[2].Item1 - t[0].Item1).LengthSquared() < 1e-12f && t.Count == 3) continue;
                    polys.Add(Relief.Facet(t.Select(x => Point(x.Item1.X, x.Item1.Y, x.Item1.Z)).ToArray(), TrueNormal(own), t.Select(x => TrueNormal(x.Item2)).ToArray()));
                }
            }
            // Under a quarter of a metre two ways (a round, a cable, a clamp), it is detail: nobody meets it before what it is fixed to.
            Vector3 lo = p.Cast<Vector3>().Aggregate(Vector3.Min), size = p.Cast<Vector3>().Aggregate(Vector3.Max) - lo;
            bool slight = size.X + size.Y + size.Z - MathF.Max(size.X, MathF.Max(size.Y, size.Z)) - MathF.Min(size.X, MathF.Min(size.Y, size.Z)) < 0.25f;
            Part part = Add(polys, col, glow, detail: slight || glow);
            if (finish != null) part.Finish = finish;
            return part;
        }

        /// <summary>A flat piece through a loop of points, facing a way.</summary>
        public Part Flat(uint col, Vector3 way, params Vector3[] loop) => Add(new List<Polygon> { Relief.Flat(loop.Select(q => Point(q.X, q.Y, q.Z)), TrueNormal(way)) }, col, false, detail: true);

        /// <summary>A body turned about a line along an axis (0 x, 1 y, 2 z) through (c0, c1): its radius at each place along it, in n steps. Open where <paramref name="skip"/> says (place, step).</summary>
        public Part Turned(uint col, int axis, float c0, float c1, int n, (float T, float R)[] profile, bool inward = false, Func<int, int, bool> skip = null, float crease = 30f, bool glow = false, PartFinish finish = null, float a0 = 0)
        {
            Vector3 mid = Spot(axis, c0, c1, profile.Average(q => q.T), 0, 0);
            return Drape(col, profile.Length, n, (k, i) => { float a = a0 + MathF.Tau * i / n; return Spot(axis, c0, c1, profile[k].T, profile[k].R * MathF.Cos(a), profile[k].R * MathF.Sin(a)); }, wrapI: true, inward: inward, glow: glow, skip: skip, crease: crease, finish: finish, about: mid);
        }

        public static Vector3 Spot(int axis, float c0, float c1, float t, float a, float b) => axis switch { 0 => new(t, c0 + a, c1 + b), 1 => new(c0 + a, t, c1 + b), _ => new(c0 + a, c1 + b, t) };
    }

    /// <summary>A convex outline with each corner rounded to r (cut to fit) in the same number of steps, so two outlines of as many corners join point to point.</summary>
    static Vector2[] Soft(float r, int steps, params (float X, float Y)[] c)
    {
        var o = new List<Vector2>();
        for (int i = 0; i < c.Length; i++)
        {
            Vector2 p = new(c[i].X, c[i].Y), a = new(c[(i + c.Length - 1) % c.Length].X, c[(i + c.Length - 1) % c.Length].Y), b = new(c[(i + 1) % c.Length].X, c[(i + 1) % c.Length].Y);
            Vector2 u = a - p, v = b - p;
            float lu = MathF.Max(1e-6f, u.Length()), lv = MathF.Max(1e-6f, v.Length()), k = MathF.Min(r, 0.45f * MathF.Min(lu, lv));
            u *= k / lu; v *= k / lv;
            for (int s = 0; s <= steps; s++) { float t = s / (float)steps; o.Add(p + (1 - t) * (1 - t) * u + t * t * v); }
        }
        return o.ToArray();
    }

    /// <summary>A value along a run of (place, value) knots, eased so the outline bends and never kinks.</summary>
    static float Along(float t, params (float T, float V)[] k)
    {
        if (t <= k[0].T) return k[0].V;
        for (int i = 0; i + 1 < k.Length; i++)
            if (t <= k[i + 1].T)
            {
                float h = k[i + 1].T - k[i].T, s = (t - k[i].T) / h;
                float D(int j) => j <= 0 || j >= k.Length - 1 ? (j <= 0 ? (k[1].V - k[0].V) / (k[1].T - k[0].T) : (k[^1].V - k[^2].V) / (k[^1].T - k[^2].T))
                    : Mono((k[j].V - k[j - 1].V) / (k[j].T - k[j - 1].T), (k[j + 1].V - k[j].V) / (k[j + 1].T - k[j].T));
                float m0 = D(i) * h, m1 = D(i + 1) * h, s2 = s * s, s3 = s2 * s;
                return (2 * s3 - 3 * s2 + 1) * k[i].V + (s3 - 2 * s2 + s) * m0 + (-2 * s3 + 3 * s2) * k[i + 1].V + (s3 - s2) * m1;
            }
        return k[^1].V;
    }
    static float Mono(float a, float b) => a * b <= 0 ? 0 : 2 * a * b / (a + b);

    // ---- a fixed gun's feet: the same from every side ---------------------------------------------------------------------

    /// <summary>How a fixed gun is held: on feet, one wherever hull stands beside it; or sealed, by a plate along the side it stands on or across its back.</summary>
    enum Hold { Feet, Plate, Back }

    /// <summary>A fixed gun's bore runs down the middle of its cells.</summary>
    const float Mid1 = 0.5f;

    /// <summary>The four sides round a gun's line, from below, round.</summary>
    static readonly string[] Round4 = { "-y", "+x", "+y", "-x" };

    /// <summary>A point given out from the bore line, across and along it, on one of the four sides (0 below, then round).</summary>
    static Vector3 Side(int j, float outward, float across, float z) => j switch { 0 => new(Mid1 + across, Mid1 - outward, z), 1 => new(Mid1 + outward, Mid1 + across, z), 2 => new(Mid1 - across, Mid1 + outward, z), _ => new(Mid1 - outward, Mid1 - across, z) };
    static Vector3 Polar(float r, float a, float z) => new(Mid1 + r * MathF.Cos(a), Mid1 + r * MathF.Sin(a), z);

    /// <summary>A foot's leg: a block tapering in towards the gun, its half width and its ends along the gun at each distance out. Its ends are out of sight, in the pad and in the gun.</summary>
    static void Leg(Sheet s, int j, params (float Out, float W, float Z0, float Z1)[] rows) =>
        s.Drape(MID, rows.Length, 4, (k, i) => { var q = rows[k]; return Side(j, q.Out, i is 0 or 3 ? -q.W : q.W, i < 2 ? q.Z0 : q.Z1); }, wrapI: true, crease: 12);

    /// <summary>The pad every foot ends in, its edge sloped.</summary>
    static void PadOn(Sheet s, int j, float w, float z0, float z1) =>
        s.Hull(MID, new[] { (0.5f, 0f), (0.45f, 0.03f) }.SelectMany(r => new[] { -1, 1 }.SelectMany(k => new[] { Side(j, r.Item1, k * (w - r.Item2), z0 + r.Item2), Side(j, r.Item1, k * (w - r.Item2), z1 - r.Item2) })).ToArray());

    /// <summary>
    /// A foot of a gun at a cell of a side: a pad from z0 to z1 and its legs. One that <paramref name="reach"/>es is drawn only where nothing nearer
    /// holds that side. Of a gun sealed by the plate it stands on, the legs under it alone, on the plate.
    /// </summary>
    static void FootOn(Sheet s, Hold hold, int j, int cell, bool reach, float w, float z0, float z1, params (float Out, float W, float Z0, float Z1)[][] legs)
    {
        if (hold == Hold.Back || hold == Hold.Plate && (j != 0 || reach)) return;
        if (hold == Hold.Feet) { s.Stands = s.Place(Round4[j], cell, reach); PadOn(s, j, w, z0, z1); }
        foreach (var leg in legs) Leg(s, j, leg);
        s.Stands = null;
    }

    /// <summary>What holds a gun by its back, its breech <paramref name="r"/> round there: a flange on its foot, or on the plate that seals it; and the plate under one that is sealed below. A square body (not <paramref name="round"/>) brings its own feet behind.</summary>
    static void Mounts(Sheet s, Hold hold, float D, float r, bool round = true)
    {
        Vector3 On(int i, float h, float z) => new(Mid1 + (i is 0 or 3 ? -h : h), Mid1 + (i < 2 ? -h : h), z);
        var rim = new[] { (0f, 0.5f), (0.025f, 0.5f), (0.05f, 0.47f) };
        if (hold == Hold.Plate)
            s.Hull(MID, rim.SelectMany(q => new[] { -1, 1 }.SelectMany(k => new[] { Side(0, 0.5f - q.Item1, k * q.Item2, 0.5f - q.Item2), Side(0, 0.5f - q.Item1, k * q.Item2, D - 0.5f + q.Item2) })).ToArray());
        if (hold == Hold.Back)
        {
            s.Hull(MID, rim.SelectMany(q => Enumerable.Range(0, 4).Select(i => On(i, q.Item2, q.Item1))).ToArray());
            if (round) s.Turned(MID, 2, Mid1, Mid1, 16, new[] { (0.045f, r + 0.1f), (0.08f, r + 0.03f), (0.14f, r) });
        }
        if (hold != Hold.Feet || !round) return;
        s.Stands = s.Place("-z", -1, false);
        s.Turned(MID, 2, Mid1, Mid1, 14, new[] { (0f, 0f), (0f, 0.36f), (0.05f, 0.33f), (0.05f, 0f) });
        s.Turned(MID, 2, Mid1, Mid1, 14, new[] { (0.05f, r + 0.03f), (0.14f, r) });
        s.Stands = null;
    }
}
