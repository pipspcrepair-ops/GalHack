using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// A drawn skin's flat pieces joined where they lie side by side on one plane, so that a plate laid as a grid of small ones is drawn as few big ones
/// (T4.10: a door's model was two thirds such pieces, and an edit beside one waited for all of it). Nothing drawn moves. A corner goes only where every piece
/// that meets there runs straight past it, so none is ever left standing in the middle of another's side, where a line of light could show between them.
/// </summary>
public static class Skin
{
    /// <summary>How near two points are one, and how far a corner may lie off the line it is dropped from, in the pieces' own units.</summary>
    const float Same = 2e-5f;
    /// <summary>How far a point may lie off a line and still be on it, for cutting a skin up: what a coordinate's last digits lose.</summary>
    const float Hair = 1.5e-7f;

    /// <summary>
    /// The pieces of each list joined with those of the same list; a corner any list's pieces turn at stays in all of them. Of a skin that slides
    /// <paramref name="into"/> something (a door's leaf into its jamb), what has gone in is drawn flat against its edge, corner by corner: it is cut up so
    /// that no triangle turns over on the way there, or a patch of it would show where none of it is.
    /// </summary>
    public static void Join(IReadOnlyList<List<Polygon>> lists, Vector3? into = null)
    {
        var points = new Points();
        var regions = new List<Region>();
        var kept = new HashSet<int>();
        for (int l = 0; l < lists.Count; l++)
        {
            var planes = new Dictionary<(int, int, int, int, Dir?), List<Piece>>();
            foreach (Polygon p in lists[l])
            {
                int[] at = p.Points.Select(points.Of).ToArray();
                if (p.Normals != null) { foreach (int i in at) kept.Add(i); regions.Add(new Region(l, new() { new(p, at) })); continue; }
                var key = (R(p.Normal.X * 2000f), R(p.Normal.Y * 2000f), R(p.Normal.Z * 2000f), R(Vector3.Dot(p.Normal, p.Points[0]) * 5000f), p.Boundary);
                if (!planes.TryGetValue(key, out var on)) planes[key] = on = new();
                on.Add(new(p, at));
            }
            foreach (var on in planes.Values) regions.AddRange(Touching(on).Select(r => new Region(l, r)));
        }
        foreach (Region r in regions)
        {
            r.Loops = r.Pieces.Count == 1 ? new() { r.Pieces[0].At.ToList() } : Outline(points, r.Pieces);
            // (An outline that can't be followed: its pieces stay as they are, and so do their corners.)
            if (r.Loops == null) { foreach (Piece p in r.Pieces) kept.UnionWith(p.At); continue; }
            foreach (List<int> loop in r.Loops)
                for (int i = 0; i < loop.Count; i++)
                    if (!points.Straight(loop[(i + loop.Count - 1) % loop.Count], loop[i], loop[(i + 1) % loop.Count])) kept.Add(loop[i]);
        }
        // One that can't be cut up keeps its pieces, and so all their corners, which those beside it then must have too: gone over again till none is new.
        for (bool again = true; again;)
        {
            again = false;
            foreach (Region r in regions)
            {
                if (r.Loops == null || r.Pieces[0].Of.Normals != null) continue;
                Vector3 n = r.Pieces[0].Of.Normal;
                float was = r.Pieces.Sum(p => points.Area(p.At, n));
                var loops = r.Loops.Select(loop => loop.Where(kept.Contains).ToList()).ToList();
                // (Cut up plainly, which comes out in the fewest corners. A skin that would turn over so as it slides is cut with care, whichever way has fewer.)
                r.Made = Fill(points, loops, n, r.Pieces.Count > 1 ? into : null);
                if (r.Made == null && into != null && r.Pieces.Count > 1)
                    r.Made = new[] { Cut.Mended, Cut.Swept }.Select(cut => Fill(points, loops, n, into, cut)).Where(made => made != null).MinBy(made => made.Sum(m => m.Length));
                // (The same area, or it isn't the same skin.)
                if (r.Made != null && MathF.Abs(r.Made.Sum(m => points.Area(m, n)) - was) <= 1e-4f * was + 1e-7f) continue;
                (r.Made, r.Loops, again) = (null, null, true);
                foreach (Piece p in r.Pieces) kept.UnionWith(p.At);
            }
        }
        foreach (List<Polygon> list in lists) list.Clear();
        foreach (Region r in regions)
        {
            if (r.Made == null) lists[r.List].AddRange(r.Pieces.Select(p => p.Of));
            else lists[r.List].AddRange(r.Made.Select(m => Geometry.MakePolygon(m.Select(i => points.At[i]).ToList(), r.Pieces[0].Of.Normal)));
        }
    }

    static int R(float f) => (int)MathF.Round(f);

    /// <summary>A corner of what is left to cut, in its place between two others.</summary>
    sealed class Corner
    {
        public int P;
        public Corner Last, Next, By;
        public float Plump;
        public bool Gone;
    }

    /// <summary>
    /// How a skin is cut up: plainly; the same, but with the cuts beside a triangle the slide turns over laid by its way, and no two pieces put together that it
    /// would turn over as one; or with every cut laid by its way.
    /// </summary>
    enum Cut { Plain, Mended, Swept }

    readonly record struct Piece(Polygon Of, int[] At);

    sealed class Region
    {
        public readonly int List;
        public readonly List<Piece> Pieces;
        public List<List<int>> Loops;
        /// <summary>What it is drawn as, if not as it was laid.</summary>
        public List<int[]> Made;
        public Region(int list, List<Piece> pieces) => (List, Pieces) = (list, pieces);
    }

    /// <summary>The points told apart: two nearer than <see cref="Same"/> are one.</summary>
    sealed class Points
    {
        const float Cell = 1e-3f;
        public readonly List<Vector3> At = new();
        readonly Dictionary<(int, int, int), List<int>> _in = new();

        public int Of(Vector3 p)
        {
            (int x, int y, int z) = (Low(p.X), Low(p.Y), Low(p.Z));
            for (int i = x; i <= Low(p.X + 2 * Same); i++) for (int j = y; j <= Low(p.Y + 2 * Same); j++) for (int k = z; k <= Low(p.Z + 2 * Same); k++)
                if (_in.TryGetValue((i, j, k), out var near)) foreach (int q in near) if ((At[q] - p).LengthSquared() < Same * Same) return q;
            At.Add(p);
            var key = (Low(p.X + Same), Low(p.Y + Same), Low(p.Z + Same));
            if (!_in.TryGetValue(key, out var home)) _in[key] = home = new();
            home.Add(At.Count - 1);
            return At.Count - 1;
        }

        static int Low(float f) => (int)MathF.Floor(f / Cell);

        /// <summary>Does the way from a to c run straight on past b?</summary>
        public bool Straight(int a, int b, int c)
        {
            Vector3 u = At[b] - At[a], v = At[c] - At[b];
            float long_ = u.Length() * v.Length();
            return Vector3.Dot(u, v) > 0 && Vector3.Cross(u, v).Length() <= Math.Max(Same * (At[c] - At[a]).Length(), 1e-4f * long_);
        }

        public float Area(IReadOnlyList<int> at, Vector3 n)
        {
            Vector3 sum = default;
            for (int i = 1; i + 1 < at.Count; i++) sum += Vector3.Cross(At[at[i]] - At[at[0]], At[at[i + 1]] - At[at[0]]);
            return Vector3.Dot(sum, n) / 2f;
        }
    }

    /// <summary>Pieces of one plane in lots that hang together by whole sides.</summary>
    static IEnumerable<List<Piece>> Touching(List<Piece> on)
    {
        var side = new Dictionary<(int, int), int>();
        for (int i = 0; i < on.Count; i++) foreach (var s in Sides(on[i].At)) side[s] = i;
        var seen = new bool[on.Count];
        for (int i = 0; i < on.Count; i++)
        {
            if (seen[i]) continue;
            var lot = new List<Piece>();
            var next = new Stack<int>();
            next.Push(i);
            seen[i] = true;
            while (next.TryPop(out int k))
            {
                lot.Add(on[k]);
                foreach (var (a, b) in Sides(on[k].At)) if (side.TryGetValue((b, a), out int j) && !seen[j]) { seen[j] = true; next.Push(j); }
            }
            yield return lot;
        }
    }

    static IEnumerable<(int, int)> Sides(int[] at) => at.Select((a, i) => (a, at[(i + 1) % at.Length])).Where(s => s.Item1 != s.Item2);

    /// <summary>The loops round a lot, the skin to their left: the sides no two of its pieces share. Null where they can't be followed.</summary>
    static List<List<int>> Outline(Points points, List<Piece> lot)
    {
        var sides = new HashSet<(int, int)>();
        foreach (Piece p in lot) foreach (var s in Sides(p.At)) if (!sides.Remove((s.Item2, s.Item1)) && !sides.Add(s)) return null;
        var from = sides.GroupBy(s => s.Item1).ToDictionary(g => g.Key, g => g.Select(s => s.Item2).ToList());
        Vector3 n = lot[0].Of.Normal;
        var loops = new List<List<int>>();
        while (sides.Count > 0)
        {
            var loop = new List<int>();
            var (at, to) = sides.First();
            int start = at, first = to;
            do
            {
                if (!sides.Remove((at, to))) return null;
                loop.Add(at);
                if (!from.TryGetValue(to, out var ways)) return null;
                // (Where two loops touch at a corner, on round the same piece of skin: the first way out turning from the way back.)
                Vector3 back = points.At[at] - points.At[to];
                float Round(int w)
                {
                    Vector3 on = points.At[w] - points.At[to];
                    float turn = MathF.Atan2(-Vector3.Dot(Vector3.Cross(back, on), n), Vector3.Dot(back, on));
                    return turn <= 0 ? turn + MathF.Tau : turn;
                }
                int was = to, next = ways.Count == 1 ? ways[0] : ways.MinBy(Round);
                (at, to) = (was, next);
            } while (at != start || to != first);
            loops.Add(loop);
        }
        return loops;
    }

    /// <summary>What lies inside the loops, as few pieces with no hollow corner, every corner of the loops a corner of theirs. Null where it can't be cut so.</summary>
    static List<int[]> Fill(Points points, List<List<int>> loops, Vector3 n, Vector3? into = null, Cut cut = Cut.Plain)
    {
        if (loops.Any(l => l.Count < 3)) return null;
        Vector3 x = Vector3.Normalize(MathF.Abs(n.X) > 0.7f ? Vector3.Cross(n, Vector3.UnitY) : Vector3.Cross(n, Vector3.UnitX)), y = Vector3.Cross(n, x);
        var flat = new Dictionary<int, Vector2>();
        foreach (int i in loops.SelectMany(l => l)) flat[i] = new(Vector3.Dot(points.At[i], x), Vector3.Dot(points.At[i], y));
        float Turn(int a, int b, int c) { Vector2 u = flat[b] - flat[a], v = flat[c] - flat[a]; return u.X * v.Y - u.Y * v.X; }
        float Round(List<int> l) { float s = 0; for (int i = 1; i + 1 < l.Count; i++) s += Turn(l[0], l[i], l[i + 1]); return s; }
        // Left of the line from a to c by more than a hair, however long it is.
        bool Left(int a, int c, int p) => Turn(a, c, p) > Hair * (flat[c] - flat[a]).Length();
        bool Right(int a, int c, int p) => Turn(a, c, p) < -Hair * (flat[c] - flat[a]).Length();
        List<int> outer = loops.MaxBy(Round), ring = outer.ToList();
        if (Round(ring) <= 0) return null;
        // Each hole tied to the ring by its nearest corner that sees one, there and back.
        var holes = loops.Where(l => l != outer).ToList();
        while (holes.Count > 0)
        {
            var best = (Far: float.MaxValue, Hole: -1, H: 0, R: 0);
            for (int h = 0; h < holes.Count; h++)
                for (int i = 0; i < holes[h].Count; i++)
                    for (int r = 0; r < ring.Count; r++)
                        if ((flat[holes[h][i]] - flat[ring[r]]).LengthSquared() is var far && far < best.Far && Inside(ring, r, holes[h][i]) && Inside(holes[h], i, ring[r]) && Clear(holes[h][i], ring[r])) best = (far, h, i, r);
            if (best.Hole < 0) return null;
            List<int> hole = holes[best.Hole];
            holes.RemoveAt(best.Hole);
            ring.InsertRange(best.R + 1, hole.Skip(best.H).Concat(hole.Take(best.H + 1)).Append(ring[best.R]));
        }
        // Does nothing of the ring or a hole stand on the way between two corners?
        bool Clear(int a, int b)
        {
            bool Meets(List<int> l)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    int p = l[i], q = l[(i + 1) % l.Count];
                    if (p != a && p != b && !Left(a, b, p) && !Right(a, b, p) && Vector2.Dot(flat[p] - flat[a], flat[b] - flat[a]) > 0 && Vector2.Dot(flat[p] - flat[b], flat[a] - flat[b]) > 0) return true;
                    if (p != a && p != b && q != a && q != b && (Left(a, b, p) && Right(a, b, q) || Right(a, b, p) && Left(a, b, q)) && (Left(p, q, a) && Right(p, q, b) || Right(p, q, a) && Left(p, q, b))) return true;
                }
                return false;
            }
            return !Meets(ring) && !holes.Any(Meets);
        }
        // Between the ring's two sides at a corner, a way out into what it encloses?
        bool Inside(List<int> l, int at, int to)
        {
            int a = l[(at + l.Count - 1) % l.Count], b = l[at], c = l[(at + 1) % l.Count];
            return Turn(a, b, c) > 0 ? Left(a, b, to) && Left(b, c, to) : Left(a, b, to) || Left(b, c, to);
        }

        // Drawn flat against a line across its way, anywhere along it, does a triangle turn over? Its first corner is the last to go in: it does if the other two
        // then stand the wrong way round, which they do with the line at the second as at any place before it.
        Vector2 way = into is Vector3 to ? new(Vector3.Dot(to, x), Vector3.Dot(to, y)) : default;
        bool slides = way.Length() > 1e-3f;
        if (slides) way = Vector2.Normalize(way);
        bool Turns(int a, int b, int c)
        {
            if (!slides) return false;
            float u = Vector2.Dot(flat[a], way), v = Vector2.Dot(flat[b], way), w = Vector2.Dot(flat[c], way);
            float line = MathF.Max(MathF.Min(u, v), MathF.Min(MathF.Max(u, v), w));
            // (Each corner as it then stands, along the way and across it; two as good as level along it are level.)
            Vector2 At(int i, float on) => new(on > line - Same ? line : on, way.X * flat[i].Y - way.Y * flat[i].X);
            Vector2 p = At(b, v) - At(a, u), q = At(c, w) - At(a, u);
            return p.X * q.Y - p.Y * q.X < -Hair * MathF.Max(p.Length(), q.Length());
        }

        // Cut in triangles, an ear at a time: the plumpest there is, so none is left over flat.
        var tris = new List<int[]>();
        var node = ring.Select(p => new Corner { P = p }).ToList();
        for (int i = 0; i < node.Count; i++) (node[i].Next, node[(i + 1) % node.Count].Last) = (node[(i + 1) % node.Count], node[i]);
        float Plump(Corner c)
        {
            (int a, int b, int d) = (c.Last.P, c.P, c.Next.P);
            if (a == d || !Left(a, b, d)) return 0f;
            return Turn(a, b, d) / MathF.Max((flat[b] - flat[a]).LengthSquared(), MathF.Max((flat[d] - flat[b]).LengthSquared(), (flat[a] - flat[d]).LengthSquared()));
        }
        bool In(Corner c, int p) => p != c.Last.P && p != c.P && p != c.Next.P && !Right(c.Last.P, c.P, p) && !Right(c.P, c.Next.P, p) && !Right(c.Next.P, c.Last.P, p);
        foreach (Corner c in node) c.Plump = Plump(c);
        while (node.Count > 3)
        {
            Corner ear = null;
            foreach (Corner c in node)
            {
                if (c.Plump <= (ear?.Plump ?? 0f)) continue;
                // (What stood in it the last time still does, mostly: one look instead of all.)
                if (c.By is { Gone: false } by && In(c, by.P)) continue;
                c.By = node.Find(o => In(c, o.P));
                if (c.By == null) ear = c;
            }
            if (ear == null) return null;
            tris.Add(new[] { ear.Last.P, ear.P, ear.Next.P });
            (ear.Last.Next, ear.Next.Last, ear.Gone) = (ear.Next, ear.Last, true);
            node.Remove(ear);
            foreach (Corner c in new[] { ear.Last, ear.Next }) (c.Plump, c.By) = (Plump(c), null);
        }
        ring = new() { node[0].P, node[0].Next.P, node[0].Next.Next.P };
        if (!Left(ring[0], ring[1], ring[2])) return null;
        tris.Add(ring.ToArray());

        // Of a skin that slides, no cut across the four corners of two neighbours stands on the one that goes in last, where the other cut can be made: what a
        // sweep from the far end lays, each corner joined to those already in, which stand in one row on the line. So none turns over.
        if (slides && cut != Cut.Plain)
        {
            (float, float) Late(int i) => (MathF.Round(Vector2.Dot(flat[i], way) / Same), way.X * flat[i].Y - way.Y * flat[i].X);
            var beside = new Dictionary<(int, int), int>();
            var look = new Stack<(int, int)>();
            void Has(int k) { foreach (var s in Sides(tris[k])) { beside[s] = k; look.Push(s); } }
            for (int k = 0; k < tris.Count; k++) Has(k);
            for (int left = tris.Count * tris.Count + 100; look.TryPop(out var side);)
            {
                (int a, int b) = side;
                if (!beside.TryGetValue((a, b), out int i) || !beside.TryGetValue((b, a), out int j)) continue;
                int c = tris[i].First(q => q != a && q != b), d = tris[j].First(q => q != a && q != b);
                if (c == d || !Left(c, a, d) || !Left(d, b, c)) continue;
                var last = Late(a).CompareTo(Late(b)) < 0 ? Late(a) : Late(b);
                if (last.CompareTo(Late(c)) > 0 || last.CompareTo(Late(d)) > 0) continue;
                if (cut == Cut.Mended && !Turns(tris[i][0], tris[i][1], tris[i][2]) && !Turns(tris[j][0], tris[j][1], tris[j][2])) continue;
                if (left-- == 0) return null;
                beside.Remove((a, b));
                beside.Remove((b, a));
                (tris[i], tris[j]) = (new[] { c, a, d }, new[] { d, b, c });
                Has(i);
                Has(j);
            }
        }
        if (cut != Cut.Plain && tris.Any(t => Turns(t[0], t[1], t[2]))) return null;

        // Then put together again over every cut whose two ends stay full corners.
        var parts = tris.Select(t => t.ToList()).ToList();
        var owner = new Dictionary<(int, int), int>();
        for (int k = 0; k < parts.Count; k++) foreach (var s in Sides(parts[k].ToArray())) owner[s] = k;
        foreach (var (a, b) in owner.Keys.Where(s => s.Item1 < s.Item2).OrderByDescending(s => (flat[s.Item1] - flat[s.Item2]).LengthSquared()).ToList())
        {
            if (!owner.TryGetValue((a, b), out int i) || !owner.TryGetValue((b, a), out int j) || i == j) continue;
            List<int> p = parts[i], q = parts[j];
            int pa = p.IndexOf(a), qb = q.IndexOf(b);
            // (From b round p to a, then from past a round q to b again: b once, a once.)
            var one = Enumerable.Range(0, p.Count).Select(k => p[(pa + 1 + k) % p.Count]).Concat(Enumerable.Range(0, q.Count - 2).Select(k => q[(qb + 2 + k) % q.Count])).ToList();
            bool full = true;
            for (int k = 0; k < one.Count && full; k++) full = Left(one[(k + one.Count - 1) % one.Count], one[k], one[(k + 1) % one.Count]);
            if (!full || one.Distinct().Count() != one.Count) continue;
            if (cut != Cut.Plain && !Steady(one)) continue;
            parts[i] = one;
            parts[j] = null;
            foreach (var s in Sides(one.ToArray())) owner[s] = i;
            owner.Remove((a, b));
            owner.Remove((b, a));
        }
        parts.RemoveAll(p => p == null);
        return slides && !parts.All(Steady) ? null : parts.Select(p => p.ToArray()).ToList();

        // A piece is drawn as triangles round its first corner: the first from which none turns over is put there, if there is one.
        bool Steady(List<int> piece)
        {
            int first = 0;
            if (slides) while (first < piece.Count && Enumerable.Range(1, piece.Count - 2).Any(k => Turns(piece[first], piece[(first + k) % piece.Count], piece[(first + k + 1) % piece.Count]))) first++;
            if (first == piece.Count) return false;
            piece.AddRange(piece.Take(first).ToList());
            piece.RemoveRange(0, first);
            return true;
        }
    }
}
