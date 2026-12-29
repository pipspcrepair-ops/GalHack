using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

// The drafts' own pieces: a skin over a grid of points (a shell, a turned body, a chute), a bay let into it. Metres, on the look's sheet.
public static partial class Looks
{
    public sealed partial class Sheet
    {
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
            Part part = Add(polys, col, glow);
            if (finish != null) part.Finish = finish;
            return part;
        }

        /// <summary>A flat piece through a loop of points, facing a way.</summary>
        public Part Flat(uint col, Vector3 way, params Vector3[] loop) => Add(new List<Polygon> { Relief.Flat(loop.Select(q => Point(q.X, q.Y, q.Z)), TrueNormal(way)) }, col, false, detail: true);

        /// <summary>The bay behind a gap in a skin: walls from its rim <paramref name="push"/> in, and a floor.</summary>
        public void Bay(Vector3[] rim, Vector3 push, uint wall = HW, uint floor = HB)
        {
            int m = rim.Length;
            Vector3 mid = rim.Aggregate(Vector3.Zero, (a, b) => a + b) / m;
            // The floor is flat, whatever the skin's bow: the rim's own points set down on one plane across the push.
            Vector3 d = Unit(push);
            float deep = rim.Max(q => Vector3.Dot(q - mid, d)) + push.Length();
            Vector3[] foot = rim.Select(q => q + d * (deep - Vector3.Dot(q - mid, d))).ToArray();
            var polys = new List<Polygon>();
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                Vector3 towards = mid - (rim[i] + rim[j]) / 2;
                polys.Add(Relief.Facet(new[] { rim[i], rim[j], foot[j], foot[i] }.Select(q => Point(q.X, q.Y, q.Z)).ToArray(), TrueNormal(towards - d * Vector3.Dot(towards, d))));
            }
            Add(polys, wall, false, detail: true);
            Add(new List<Polygon> { Relief.Flat(foot.Select(q => Point(q.X, q.Y, q.Z)), TrueNormal(-d)) }, floor, false, detail: true);
        }

        /// <summary>A body turned about a line along an axis (0 x, 1 y, 2 z) through (c0, c1): its radius at each place along it, in n steps. Open where <paramref name="skip"/> says (place, step).</summary>
        public Part Turned(uint col, int axis, float c0, float c1, int n, (float T, float R)[] profile, bool inward = false, Func<int, int, bool> skip = null, float crease = 30f, bool glow = false, PartFinish finish = null, float a0 = 0)
        {
            Vector3 mid = Spot(axis, c0, c1, profile.Average(q => q.T), 0, 0);
            return Drape(col, profile.Length, n, (k, i) => { float a = a0 + MathF.Tau * i / n; return Spot(axis, c0, c1, profile[k].T, profile[k].R * MathF.Cos(a), profile[k].R * MathF.Sin(a)); }, wrapI: true, inward: inward, glow: glow, skip: skip, crease: crease, finish: finish, about: mid);
        }

        public static Vector3 Spot(int axis, float c0, float c1, float t, float a, float b) => axis switch { 0 => new(t, c0 + a, c1 + b), 1 => new(c0 + a, t, c1 + b), _ => new(c0 + a, c1 + b, t) };

        public static float Cyl(float x) => MathF.Sqrt(MathF.Max(0, x));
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
}
