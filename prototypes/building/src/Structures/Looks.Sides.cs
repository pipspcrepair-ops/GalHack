using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The one way a look gives its device its sides (F8; owner, 16 Dec: "we SHOULD be able tell what sort of component block it is,
/// regardless of which side we see", "Don't just mirror sides, either"): a look names what each side shows (<see cref="Sheet.Face"/>)
/// and draws it as recesses in that side with the machine's parts standing in them (<see cref="Rec"/>), over <see cref="Relief"/>.
/// </summary>
public static partial class Looks
{
    public sealed partial class Sheet
    {
        /// <summary>What each side of the block shows, as its look names it.</summary>
        public readonly Dictionary<Dir, string> Shows = new();

        /// <summary>The block's true size (metres) along the sheet's axes.</summary>
        public float TrueW => _true.X;
        public float TrueH => _true.Y;
        public float TrueD => _true.Z;

        /// <summary>The type's tier, 1 up (2, the size most looks are drawn at, for a type that names none).</summary>
        public int Level => _tier > 0 ? _tier : 2;

        /// <summary>A side of the block ("+z" the front) and what it shows, to draw on in true metres.</summary>
        public Side Face(string face, string shows)
        {
            Shows[FaceDir(face)] = shows;
            return new Side(this, face, 0, 0, 1, 1);
        }

        /// <summary>The same side where the last box drawn makes it (a body that stands in from its block's own faces): its (u, v) from that box's lower left; named if <paramref name="shows"/> is given.</summary>
        public Side On(string face, string shows = null)
        {
            if (shows != null) Shows[FaceDir(face)] = shows;
            return new Side(this, face, 0, 0, 1, 1, _on);
        }

        /// <summary>A face's own axes as seen (u to its right, v up, out towards the viewer), along the sheet's.</summary>
        static (Vector3 U, Vector3 V, Vector3 Out) FaceAxes(string face) => face switch
        {
            "+z" => (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ), "-z" => (-Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ),
            "+x" => (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX), "-x" => (Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX),
            "+y" => (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY), _ => (Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY),
        };

        /// <summary>
        /// A side of the block, (u, v) from its lower left as seen, in units of <c>q</c> true metres from an origin (<see cref="At"/>): a
        /// machine part drawn once stands at any place and size on it, at its own proportions whatever the block's.
        /// </summary>
        public sealed class Side
        {
            readonly Sheet _s;
            readonly string _face;
            readonly float _u, _v, _q, _deep;
            readonly Slab? _on;

            internal Side(Sheet s, string face, float u, float v, float q, float deep, Slab? on = null) => (_s, _face, _u, _v, _q, _deep, _on) = (s, face, u, v, q, deep, on);

            /// <summary>The same side from an origin (u, v), in units of <paramref name="q"/>; its depths in units of <paramref name="deep"/> (unset, the same).</summary>
            public Side At(float u, float v, float q, float? deep = null) => new(_s, _face, _u + u * _q, _v + v * _q, _q * q, _deep * (deep ?? q), _on);

            public Rec Cut(float u0, float v0, float u1, float v1, float depth, uint back = HB) => Cut(R(u0, v0, u1, v1), depth, back);
            public Rec Hole(float u, float v, float r, float depth, uint back = HB, int n = 28) => Cut(Circle(u, v, r, n), depth, back);

            /// <summary>A recess in the side: its mouth a convex outline.</summary>
            public Rec Cut((float U, float V)[] mouth, float depth, uint back = HB)
            {
                var keep = _s._on;
                _s._on = _on ?? new Slab(0, 0, 0, _s.W, _s.H, _s.D);
                var (u, v, w) = FaceAxes(_face);
                float Per(Vector3 axis) => 1 / Vector3.Dot(Vector3.Abs(axis), _s._k);
                var rec = new Rec(_s, new Hollow(_face, mouth, depth, HW, back), new Units(_u * Per(u), _v * Per(v), _q * Per(u), _q * Per(v), _deep * Per(w)));
                _s._on = keep;
                return rec;
            }
        }

        /// <summary>Where a recess's units lie on its face, in sheet metres: their origin, and the length of one along u, along v and inward. Default: sheet metres from the face's corner.</summary>
        internal readonly record struct Units(float U, float V, float Ku, float Kv, float Kw);

        static (float U, float V)[] Circle(float u, float v, float r, int n, float ru = 1, float rv = 1) =>
            Enumerable.Range(0, n).Select(i => (u + r * ru * MathF.Cos(MathF.Tau * i / n), v + r * rv * MathF.Sin(MathF.Tau * i / n))).ToArray();

        /// <summary>
        /// A recess (<see cref="Relief"/>, the one path) and what stands in it: its mouth a window cut in the face, its walls facing in and
        /// its back facing out, all of it on the face. The box stays whole behind it, so its seal is unchanged. It is hidden with its face
        /// where that face is the block's own side (a neighbour covering it); a face inside the block (a pod's flank, its roof's
        /// underside) is never hidden by a neighbour, as a decal on it isn't. Its pieces are drawn in its own (u, v), h high off its back,
        /// none past its face, and each is one part however many it is made of.
        /// </summary>
        public sealed partial class Rec
        {
            readonly Sheet _s;
            readonly string _face;
            readonly Slab _box;
            readonly Units _f;
            readonly Dir _d;
            readonly Dir? _mount;
            readonly float _ru, _rv, _unit, _inward; // a round's radius along u and v (round on the true size); one unit in true metres, across and inward
            readonly Vector3 _eu, _ev, _ew;
            public readonly float Depth;

            internal Rec(Sheet s, Hollow h, Units f)
            {
                (_s, _face, _box, Depth, _d) = (s, h.Face, s._on, h.Depth, s.FaceDir(h.Face));
                _f = f == default ? new Units(0, 0, 1, 1, 1) : f;
                _mount = s.OnBoundary(h.Face) ? _d : null;
                (_eu, _ev, _ew) = FaceAxes(h.Face);
                float ku = _f.Ku * Vector3.Dot(Vector3.Abs(_eu), s._k), kv = _f.Kv * Vector3.Dot(Vector3.Abs(_ev), s._k);
                _unit = MathF.Min(ku, kv);
                (_ru, _rv, _inward) = (_unit / ku, _unit / kv, _f.Kw * Vector3.Dot(Vector3.Abs(_ew), s._k));
                Vector3[] mouth = On(h.Outline, 0);
                var (window, walls, floor) = Relief.Cut(mouth, On(h.Outline, Depth), _d.Normal());
                Add(new List<Polygon> { window }, HW).Window = true;
                Add(walls, h.Wall).Mouth = h.Bore ? mouth.Aggregate(Vector3.Zero, (a, b) => a + b) / mouth.Length : null;
                Add(new List<Polygon> { floor }, h.Back);
            }

            /// <summary>A point of the recess, w in from its face, in box units.</summary>
            Vector3 On(float u, float v, float w) => _s.OnFace(_box, _face, _f.U + u * _f.Ku, _f.V + v * _f.Kv, w * _f.Kw);
            Vector3[] On((float U, float V)[] outline, float w) => outline.Select(p => On(p.U, p.V, w)).ToArray();

            /// <summary>A direction in true metres, along u, along v and out of the face, as a normal in the box.</summary>
            Vector3 Way(float u, float v, float w) => _s.TrueNormal(_s.FramedVector(_eu * u + _ev * v + _ew * w));

            Part Add(List<Polygon> polygons, uint col, bool glow = false) => _s.Add(polygons, col, glow, mount: _mount, detail: true);

            /// <summary>The least a piece stays in from the face: <see cref="StandOff"/>, or 6 mm as built where that is less.</summary>
            float Least => MathF.Min(StandOff, 0.006f / _inward) - 1e-5f;

            /// <summary>How far in from the face the top of a piece <paramref name="h"/> high lies.</summary>
            float Top(float h) => Depth - h >= Least ? Depth - h : throw new ArgumentException($"a piece {h} high stands past its recess's face ({Depth} deep)");

            /// <summary>Steps round a circle of radius <paramref name="r"/>: as many as its true size needs to look round.</summary>
            int Steps(float r) => (r * _unit) switch { < 0.045f => 8, < 0.1f => 12, < 0.3f => 18, < 0.7f => 24, _ => 32 };

            // ---- pieces standing on its back

            /// <summary>An inlay on its back, in the mouth's (u, v): exactly on the back, cut into it.</summary>
            public Rec Inlay((float U, float V)[] outline, uint col, bool glow = false)
            {
                Add(new List<Polygon> { Relief.Flat(On(outline, Depth), _d.Normal()) }, col, glow);
                return this;
            }

            /// <summary>
            /// A bar on a display's pane, lit as far as a reading goes: filling to the right, or <paramref name="up"/>; one of several that
            /// share the reading out shows it <paramref name="from"/> one share <paramref name="to"/> another.
            /// </summary>
            public Rec Gauge(Reading shows, float u0, float v0, float u1, float v1, uint col, bool up = false, float from = 0, float to = 1)
            {
                Part bar = Add(new List<Polygon> { Relief.Flat(On(R(u0, v0, u1, v1), Depth), _d.Normal()) }, col, true);
                bar.Finish = new PartFinish
                {
                    Color = col, Texture = FaceTexture.Smooth, Gauge = Structures.Gauge.Between(shows, On(u0, v0, Depth), up ? On(u0, v1, Depth) : On(u1, v0, Depth), from, to),
                };
                return this;
            }

            /// <summary>A sign of the set painted on its back (<see cref="Sheet.Sign"/>): its middle in the mouth's (u, v), its width in true metres, <paramref name="on"/> the back's colour.</summary>
            public Rec Sign(string name, float u, float v, float size, uint on)
            {
                _s.Signed(name, On(u, v, Depth), _ev, _d, size, on, _mount);
                return this;
            }

            /// <summary>A piece standing <paramref name="height"/> (unset, to <see cref="StandOff"/> short of the face) off its back, its outline convex: a rim, rib, fin or lens.</summary>
            public Rec Stand((float U, float V)[] outline, uint col, bool glow = false, float? height = null)
            {
                Add(Relief.Stand(On(outline, Depth), On(outline, Top(height ?? Depth - StandOff)), _d.Normal()), col, glow);
                return this;
            }

            public Rec Pad(float u0, float v0, float u1, float v1, float h, uint col = DK) => Stand(R(u0, v0, u1, v1), col, false, h);
            public Rec Disc(float u, float v, float r, float h, uint col = DK, int n = 0) => Stand(Circle(u, v, r, n > 0 ? n : Steps(r), _ru, _rv), col, false, h);

            /// <summary>A ring, n-sided (6: a hexagon's).</summary>
            public Rec Ring(float u, float v, float r0, float r1, float h, uint col = DK, int n = 0)
            {
                n = n > 0 ? n : Steps(r1);
                (Vector3[], Vector3[]) At(float r) { var c = Circle(u, v, r, n, _ru, _rv); return (On(c, Depth), On(c, Top(h))); }
                Add(Relief.Ring(At(r0), At(r1), _d.Normal()), col);
                return this;
            }

            /// <summary>n hexagon bolt heads round a circle of radius <paramref name="round"/>.</summary>
            public Rec Bolts(float u, float v, float round, int n, float r, float h, float a0 = 0, uint col = LT)
            {
                foreach (var (x, y) in Circle(0, 0, round, n)) Disc(u + x * MathF.Cos(a0) - y * MathF.Sin(a0), v + x * MathF.Sin(a0) + y * MathF.Cos(a0), r, h, col, 6);
                return this;
            }

            /// <summary>A bar from one point to another, wa wide at the first and wb at the second.</summary>
            public Rec Bar(float ua, float va, float ub, float vb, float wa, float wb, float h, uint col = DK)
            {
                Vector2 d = Vector2.Normalize(new Vector2(ub - ua, vb - va)), n = new Vector2(-d.Y, d.X) / 2;
                return Stand(new[] { (ua - n.X * wa, va - n.Y * wa), (ub - n.X * wb, vb - n.Y * wb), (ub + n.X * wb, vb + n.Y * wb), (ua + n.X * wa, va + n.Y * wa) }, col, false, h);
            }

            /// <summary>n bars out from a hub, from r0 to r1, w0 wide at the hub and w1 at their ends.</summary>
            public Rec Spokes(float u, float v, float r0, float r1, int n, float w0, float w1, float h, float a0 = 0, uint col = DK)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = a0 + MathF.Tau * i / n, c = MathF.Cos(a), q = MathF.Sin(a);
                    Bar(u + r0 * c, v + r0 * q, u + r1 * c, v + r1 * q, w0, w1, h, col);
                }
                return this;
            }

            /// <summary>A toothed wheel: its disc, and its teeth round it a little lower.</summary>
            public Rec Gear(float u, float v, float r, float tooth, int n, float h, float a0 = 0, uint col = MID)
            {
                float w = MathF.Tau * r / n * 0.5f;
                return Spokes(u, v, r * 0.9f, r + tooth, n, w, w * 0.6f, h - 0.005f, a0, col).Disc(u, v, r, h, col);
            }

            /// <summary>A belt or chain round its wheels (u, v, r): a band between two outlines of their hull, r0 and r1 out from the wheels.</summary>
            public Rec Belt(float r0, float r1, float h, uint col, params (float U, float V, float R)[] wheels)
            {
                const int n = 48;
                (float, float)[] Round(float o) => Enumerable.Range(0, n).Select(i =>
                {
                    float a = MathF.Tau * (i + 0.37f) / n, c = MathF.Cos(a), q = MathF.Sin(a);
                    var w = wheels.MaxBy(x => x.U * c + x.V * q + x.R);
                    return (w.U + c * (w.R + o), w.V + q * (w.R + o));
                }).ToArray();
                (Vector3[], Vector3[]) At(float o) { var c = Round(o); return (On(c, Depth), On(c, Top(h))); }
                Add(Relief.Ring(At(r0), At(r1), _d.Normal()), col);
                return this;
            }

            // ---- pieces lying in it

            /// <summary>A hose or pipe through points (u, v, w in from the face), its corners rounded to <paramref name="bend"/>, its ends open against what they meet; its radius and bend in the recess's units, as a rod's.</summary>
            public Rec Hose(float r, uint col, float bend, params (float U, float V, float W)[] path)
            {
                if (path.Min(p => p.W) - r * _unit / _inward < Least) throw new ArgumentException($"a hose {path.Min(p => p.W) - r * _unit / _inward} in from its face, past it");
                foreach (List<Polygon> run in _s.Swept(path.Select(p => _s.ToTrue(On(p.U, p.V, p.W))).ToArray(), r * _unit, bend * _unit)) Add(run, col);
                return this;
            }

            /// <summary>A cut piece lying in the recess: the hull of points (u, v, w in from the face).</summary>
            public Rec Gem(uint col, params (float U, float V, float W)[] points) => Gem(col, false, points);
            public Rec Gem(uint col, bool glow, params (float U, float V, float W)[] points)
            {
                if (points.Min(p => p.W) < Least) throw new ArgumentException($"a cut piece {points.Min(p => p.W)} in from its face, past it");
                Add(Geometry.ConvexHull(points.Select(p => On(p.U, p.V, p.W)).ToList()), col, glow);
                return this;
            }

            /// <summary>
            /// A turned piece lying in the recess along u or v, its axis <paramref name="c"/> across and <paramref name="w"/> in from the face:
            /// its radius at each place along it, in order (two at one place: a step). Round and smooth, and cut off where it meets the back, so
            /// nothing of it lies in the solid behind (where it could come out in another side's recess).
            /// </summary>
            public Rec Turned(bool alongU, float c, float w, uint col, int n, params (float T, float R)[] profile)
            {
                float most = profile.Max(p => p.R);
                if (w - most * _unit / _inward < Least) throw new ArgumentException($"a turned piece {w - most} in from its face, past it");
                n = n > 0 ? n : Steps(most);
                // At quarter turns a step's middle faces out, so its widest lies across the recess as drawn.
                (float C, float S)[] round = Enumerable.Range(0, n).Select(i => (MathF.Cos(MathF.Tau * i / n), MathF.Sin(MathF.Tau * i / n))).ToArray();
                float across = alongU ? _rv : _ru, inward = _unit / _inward;
                (float T, float X, float W, Vector3 N) At(float t, (float C, float S) a, float r, Vector3 normal) => (t, c + r * a.C * across, w - r * a.S * inward, normal);
                Vector3 Out((float C, float S) a, float along) => alongU ? Way(along, a.C, a.S) : Way(a.C, along, a.S);
                var all = new List<Polygon>();
                void Face(Vector3 towards, bool smooth, params (float T, float X, float W, Vector3 N)[] round)
                {
                    var kept = new List<(float T, float X, float W, Vector3 N)>();
                    for (int i = 0; i < round.Length; i++)
                    {
                        var p = round[i]; var q = round[(i + 1) % round.Length];
                        if (p.W <= Depth) kept.Add(p);
                        if (p.W <= Depth == q.W <= Depth) continue;
                        float k = (Depth - p.W) / (q.W - p.W);
                        kept.Add((p.T + (q.T - p.T) * k, p.X + (q.X - p.X) * k, Depth, Vector3.Normalize(Vector3.Lerp(p.N, q.N, k))));
                    }
                    kept = kept.Where((p, i) => { var q = kept[(i + 1) % kept.Count]; return MathF.Abs(p.T - q.T) + MathF.Abs(p.X - q.X) + MathF.Abs(p.W - q.W) > 1e-4f; }).ToList();
                    if (kept.Count < 3 || kept.Max(p => p.T) - kept.Min(p => p.T) + kept.Max(p => p.X) - kept.Min(p => p.X) < 1e-4f) return;
                    Vector3[] points = kept.Select(p => alongU ? On(p.T, p.X, p.W) : On(p.X, p.T, p.W)).ToArray();
                    all.Add(smooth ? Relief.Facet(points, towards, kept.Select(p => p.N).ToArray()) : Relief.Flat(points, towards));
                }
                for (int k = 0; k + 1 < profile.Length; k++)
                {
                    var (t0, r0) = profile[k]; var (t1, r1) = profile[k + 1];
                    bool step = t1 - t0 < 1e-5f;
                    if (step && MathF.Abs(r1 - r0) < 1e-5f) continue;
                    float slope = step ? 0 : (r0 - r1) / (t1 - t0);
                    Vector3 end = alongU ? Way(r0 - r1, 0, 0) : Way(0, r0 - r1, 0);
                    for (int i = 0; i < n; i++)
                    {
                        var a = round[i]; var b = round[(i + 1) % n];
                        Vector3 na = Out(a, slope), nb = Out(b, slope);
                        Face(step ? end : na + nb, !step, At(t0, a, r0, na), At(t0, b, r0, nb), At(t1, b, r1, nb), At(t1, a, r1, na));
                    }
                }
                foreach (var (end, way) in new[] { (profile[0], -1f), (profile[^1], 1f) })
                    if (end.R > 1e-3f) Face(alongU ? Way(way, 0, 0) : Way(0, way, 0), false, round.Select(a => At(end.T, a, end.R, Vector3.UnitX)).ToArray());
                Add(all, col);
                return this;
            }

            /// <summary>A round bar, its radius r at t0 to <paramref name="r1"/> at t1.</summary>
            public Rec Rod(bool alongU, float c, float w, float r, float t0, float t1, uint col = MID, float? r1 = null, int n = 0) => Turned(alongU, c, w, col, n, (t0, r), (t1, r1 ?? r));

            /// <summary>A round bar with n rings round it, each <paramref name="wide"/> along it, spaced evenly from end to end: fins, sheds, collars.</summary>
            public Rec Finned(bool alongU, float c, float w, float r, float big, float t0, float t1, int n, float wide, uint col = MID, float? foot = null, int steps = 0)
            {
                var p = new List<(float, float)> { (t0, r) };
                float pitch = (t1 - t0) / n;
                for (int i = 0; i < n; i++)
                {
                    float a = t0 + (i + 0.5f) * pitch - wide / 2;
                    p.AddRange(new[] { (a, r), (a, big), (a + wide, foot ?? big), (a + wide, r) });
                }
                p.Add((t1, r));
                return Turned(alongU, c, w, col, steps, p.ToArray());
            }

            /// <summary>A tank: a round bar with domed ends.</summary>
            public Rec Tank(bool alongU, float c, float w, float r, float t0, float t1, uint col = MID)
            {
                float e = r * 0.55f;
                var dome = new[] { 1f, 0.88f, 0.65f, 0.35f, 0f }.Select(k => (At: e * (1 - k), R: r * MathF.Sqrt(MathF.Max(0.04f, 1 - k * k)))).ToArray();
                return Turned(alongU, c, w, col, 0, dome.Select(d => (t0 + d.At, d.R)).Concat(dome.Reverse().Select(d => (t1 - d.At, d.R))).ToArray());
            }

            /// <summary>Slats across the recess, each leaning out from its foot's far edge to its lip: a louvre.</summary>
            public Rec Louvre(bool acrossU, float u0, float v0, float u1, float v1, int n, uint col = DK, float lip = 0.016f) => Slats(acrossU, u0, v0, u1, v1, n, col, lip, 0.1f, 0.1f, 0.26f, 0.76f);

            /// <summary>Ribs pressed across the recess, sloping both ways, their tops <paramref name="lip"/> in from its face: corrugated sheet, a shutter's slats.</summary>
            public Rec Ribs(bool acrossU, float u0, float v0, float u1, float v1, int n, float lip, uint col = MID) => Slats(acrossU, u0, v0, u1, v1, n, col, lip, 0.14f, 0.3f, 0.7f, 0.86f);

            /// <summary>n slats over a span, each from <paramref name="from"/> to <paramref name="to"/> of its pitch at its foot and <paramref name="a1"/> to <paramref name="b1"/> at its lip.</summary>
            Rec Slats(bool acrossU, float u0, float v0, float u1, float v1, int n, uint col, float lip, float from, float a1, float b1, float to)
            {
                float a0 = acrossU ? v0 : u0, p = ((acrossU ? v1 : u1) - a0) / n;
                for (int i = 0; i < n; i++)
                {
                    float foot = a0 + i * p;
                    var cut = new[] { (T: foot + p * a1, W: lip), (T: foot + p * b1, W: lip), (T: foot + p * to, W: Depth), (T: foot + p * from, W: Depth) };
                    Vector3 At((float T, float W) q, bool far) => acrossU ? On(far ? u1 : u0, q.T, q.W) : On(q.T, far ? v1 : v0, q.W);
                    Vector3 In(float t, float w) => acrossU ? Way(0, t, w) : Way(t, 0, w);
                    var slat = new List<Polygon>
                    {
                        Relief.Facet(new[] { At(cut[3], false), At(cut[0], false), At(cut[0], true), At(cut[3], true) }, In(-1, a1 > from ? 1 : 0)),
                        Relief.Facet(new[] { At(cut[0], false), At(cut[1], false), At(cut[1], true), At(cut[0], true) }, In(0, 1)),
                        Relief.Facet(new[] { At(cut[1], false), At(cut[2], false), At(cut[2], true), At(cut[1], true) }, In(1, 1)),
                        Relief.Facet(cut.Select(q => At(q, false)).ToArray(), acrossU ? Way(-1, 0, 0) : Way(0, -1, 0)),
                        Relief.Facet(cut.Select(q => At(q, true)).ToArray(), acrossU ? Way(1, 0, 0) : Way(0, 1, 0)),
                    };
                    Add(slat, col);
                }
                return this;
            }
        }
    }
}
