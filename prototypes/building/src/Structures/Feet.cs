using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace GalHack.Structures;

/// <summary>
/// A place a look may stand a foot (<see cref="Part.Foot"/>): on this side of this one of its cells (the block's own frame), the
/// <paramref name="Nth"/> along that side from its back. A <paramref name="Reach"/> foot is drawn only where no nearer place on its side
/// has hull: it holds what the body doesn't lie over (a gun's barrel).
/// </summary>
public readonly record struct Foot(Dir Side, Int3 Cell, int Nth, bool Reach);

/// <summary>
/// The feet a fixed gun stands on (owner, 29 Dec: the same from every side, a foot only where hull is). One rule for what holds it and what
/// is drawn: a neighbour's face carries a foot where it bears at least <see cref="Least"/> of the pad (<see cref="Carried"/>, once a shape's
/// face; a device's face where it closes its cell's side whole), so a gun on feet is joined through a face exactly where a foot can stand
/// (<see cref="Catalogue.Joins"/>). A foot over the edge of what bears it (a slope's side, a half block) is trimmed to it.
/// </summary>
public static class Feet
{
    /// <summary>Half the side of the square pad a face is asked to bear, at the face's middle, m.</summary>
    public const float Pad = 0.17f;
    /// <summary>The share of the pad a face must bear to hold a foot.</summary>
    public const float Least = 0.4f;

    /// <summary>A leg this far out from the gun's line, or further, moves with its pad when that is trimmed, m.</summary>
    const float LegOut = 0.4f;
    /// <summary>How far in from a trimmed pad's edge its legs stay, m.</summary>
    const float LegIn = 0.02f;

    /// <summary>A pad trimmed narrower than this is set to its cell's middle if it is left wider there, m.</summary>
    const float Slim = 0.1f;

    /// <summary>The share of a pad a shape's own face bears.</summary>
    public static float Carried(ShapeDef shape, Dir local)
    {
        float all = 0f;
        foreach (Polygon p in shape.Polygons)
        {
            if (p.Boundary != local) continue;
            var on = p.Points.Select(x => Flat(x, local.Axis())).ToList();
            foreach (var (n, d) in new[] { (Vector2.UnitX, Pad), (-Vector2.UnitX, Pad), (Vector2.UnitY, Pad), (-Vector2.UnitY, Pad) }) on = Within(on, n, d);
            all += Area(on);
        }
        return all / (4 * Pad * Pad);
    }

    /// <summary>
    /// A look on feet as it stands on its structure, anchored at a cell of it (placed there or only held there: the build preview): which of its
    /// parts show, of those that would (<paramref name="shown"/>, a bit each, parts first), and the look itself, or one of it with the feet
    /// trimmed that stand over an edge.
    /// </summary>
    public static (BlockType Look, ulong Shown) Stand(Structure s, in Block b, Int3 anchor, BlockType look, ulong shown)
    {
        Foot[] places = look.Feet;
        Mat3 turn = Orientations.Matrix(b.Rot);
        Span<bool> bears = stackalloc bool[places.Length];
        for (int i = 0; i < places.Length; i++)
        {
            Dir world = Orientations.ToWorld(b.Rot, places[i].Side);
            bears[i] = s.TryGet(anchor + turn.Apply(places[i].Cell) + world.Vec(), out Block n) && (s.Catalogue.CarryMask(n) & 1 << (int)world.Opposite()) != 0;
        }
        StringBuilder cuts = null;
        List<(int Place, Block On)> over = null;
        for (int i = 0; i < places.Length; i++)
        {
            Foot f = places[i];
            bool stands = bears[i];
            if (stands && f.Reach)
                for (int k = 0; k < places.Length; k++) stands &= !(bears[k] && places[k].Side == f.Side && places[k].Nth < f.Nth);
            if (!stands)
            {
                for (int k = 0; k < look.Detail.Count; k++) if (look.Detail[k].Foot == f) shown &= ~(1UL << (look.Parts.Count + k));
                continue;
            }
            Dir world = Orientations.ToWorld(b.Rot, f.Side);
            Block on = s.Get(anchor + turn.Apply(f.Cell) + world.Vec());
            if (!s.Catalogue.Types[on.Type].IsArmor || s.AttachCoverage(on, world.Opposite()) == Coverage.Full) continue;
            (over ??= new()).Add((i, on));
            (cuts ??= new()).Append(i).Append(':').Append(on.Shape).Append(':').Append(Orientations.Find(turn.Transposed().Mul(Orientations.Matrix(on.Rot)))).Append(' ');
        }
        if (cuts == null) return (look, shown);
        string key = cuts.ToString();
        lock (look.Trims)
        {
            if (look.Trims.TryGetValue(key, out BlockType known)) return (known, shown);
            var detail = look.Detail.ToList();
            foreach (var (place, on) in over)
            {
                Foot f = places[place];
                var pad = look.Detail.Where(p => p.Foot == f).SelectMany(p => PadOf(look, p)).ToList();
                if (pad.Count < 3) continue;
                List<(Vector2 N, float D)> Under(Vector2 moved) => Edges(s.Catalogue.Shapes[on.Shape], turn.Transposed().Mul(Orientations.Matrix(on.Rot)), f.Side, pad.ConvertAll(p => p + moved));
                // A pad off its cell's middle, over the part of the cell that holds nothing: the foot is set to the middle, where what holds it bears.
                Vector2 by = Vector2.Zero, middle = (pad.Aggregate(Vector2.Min) + pad.Aggregate(Vector2.Max)) / -2;
                var edges = Under(by);
                if (Narrow(pad, by, edges) is < Slim and var narrow && Under(middle) is var there && Narrow(pad, middle, there) > narrow) (by, edges) = (middle, there);
                if (edges.Count > 0) for (int k = 0; k < detail.Count; k++) if (detail[k].Foot == places[place]) detail[k] = Trim(look, detail[k], edges, by);
            }
            return (look.Trims[key] = look.Trimmed(key, detail), shown);
        }
    }

    // ---- trimming ----------------------------------------------------------------------------------------------------

    /// <summary>A point's two places across an axis (the next two in turn).</summary>
    static Vector2 Flat(Vector3 p, int axis) => new(Geometry.Get(p, (axis + 1) % 3), Geometry.Get(p, (axis + 2) % 3));

    /// <summary>The part of a flat outline where n · p ≤ d.</summary>
    static List<Vector2> Within(List<Vector2> p, Vector2 n, float d)
    {
        var kept = new List<Vector2>();
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Count];
            float u = Vector2.Dot(n, a) - d, v = Vector2.Dot(n, b) - d;
            if (u <= 0) kept.Add(a);
            if (u < 0 != v < 0 && u != v) kept.Add(a + (b - a) * (u / (u - v)));
        }
        return kept;
    }

    static float Area(IReadOnlyList<Vector2> p)
    {
        float twice = 0f;
        for (int i = 0; i < p.Count; i++) { Vector2 a = p[i], b = p[(i + 1) % p.Count]; twice += a.X * b.Y - a.Y * b.X; }
        return MathF.Abs(twice) / 2;
    }

    /// <summary>How wide a pad moved over by this much is left between these edges, the narrower way.</summary>
    static float Narrow(List<Vector2> pad, Vector2 by, List<(Vector2 N, float D)> edges)
    {
        var left = SealGeometry.Hull2(pad.ConvertAll(p => p + by)).ToList();
        foreach (var (n, d) in edges) left = Within(left, n, d);
        if (left.Count < 3) return 0f;
        Vector2 wide = left.Aggregate(Vector2.Max) - left.Aggregate(Vector2.Min);
        return MathF.Min(wide.X, wide.Y);
    }

    /// <summary>What of a foot lies on the hull, its pad's corners across its side from the cell's middle.</summary>
    static IEnumerable<Vector2> PadOf(BlockType t, Part foot)
    {
        Foot f = foot.Foot.Value;
        return foot.Polygons.SelectMany(p => p.Points).Select(x => Footprint.PartPoint(t, x) - f.Cell.ToVector3()).Where(x => Vector3.Dot(x, f.Side.Normal()) > 0.499f).Select(x => Flat(x, f.Side.Axis()));
    }

    /// <summary>
    /// The edges a pad is cut to on what a turned shape lays against a side's cell face, inside that face: n · p ≤ d there, p across the side from
    /// the face's middle. A face with a corner out of it (a stair's side, three quarters of a block) carries the pad on one side of that corner,
    /// the side that leaves the most of it.
    /// </summary>
    static List<(Vector2 N, float D)> Edges(ShapeDef shape, Mat3 turn, Dir side, List<Vector2> pad)
    {
        const float cell = 0.47f, hair = 1e-5f; // (an edge nearer the cell's own than this trims nothing: a foot's pad stays within)
        var on = shape.Polygons.Where(p => p.Boundary is Dir d && turn.Apply(d.Vec()) == side.Opposite().Vec()).Select(p => SealGeometry.Hull2(p.Points.Select(x => Flat(turn.Apply(x), side.Axis())).ToList())).ToList();
        var edges = Lines(SealGeometry.Hull2(on.SelectMany(p => p).ToList())).Where(e => e.D < cell * (MathF.Abs(e.N.X) + MathF.Abs(e.N.Y))).ToList();
        if (on.Count < 2 || pad.Count < 3) return edges;

        var left = SealGeometry.Hull2(pad).ToList();
        foreach (var (n, d) in edges) left = Within(left, n, d);
        // Each line of its pieces, kept to one side or the other, that crosses the pad.
        var lines = on.SelectMany(Lines).SelectMany(e => new[] { e, (N: -e.N, D: -e.D) }).ToList();
        var cuts = new List<(Vector2 N, float D)>();
        foreach (var e in lines)
            if (left.Any(p => Vector2.Dot(e.N, p) > e.D + 1e-4f) && !cuts.Any(c => Vector2.Dot(c.N, e.N) > 0.9999f && MathF.Abs(c.D - e.D) < 1e-4f)) cuts.Add(e);
        List<(Vector2 N, float D)> best = null;
        float most = 0f;
        Try(left, new(), 0);
        if (best != null) edges.AddRange(best);
        return edges;

        void Try(List<Vector2> kept, List<(Vector2 N, float D)> by, int from)
        {
            float area = kept.Count < 3 ? 0f : Area(kept);
            if (area <= most + hair) return;
            float borne = on.Sum(p => { var q = kept; foreach (var (n, d) in Lines(p)) q = Within(q, n, d); return q.Count < 3 ? 0f : Area(q); });
            if (area - borne < hair) { (most, best) = (area, new(by)); return; }
            if (by.Count == 3) return;
            for (int i = from; i < cuts.Count; i++) { by.Add(cuts[i]); Try(Within(kept, cuts[i].N, cuts[i].D), by, i + 1); by.RemoveAt(by.Count - 1); }
        }

        // An outline's sides, run counter-clockwise: n · p ≤ d within.
        static IEnumerable<(Vector2 N, float D)> Lines(IReadOnlyList<Vector2> hull)
        {
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 a = hull[i], along = hull[(i + 1) % hull.Count] - a;
                if (along.LengthSquared() < 1e-8f) continue;
                Vector2 n = Vector2.Normalize(new Vector2(along.Y, -along.X));
                yield return (n, Vector2.Dot(n, a));
            }
        }
    }

    /// <summary>A foot cut off at these edges: its pad (what lies on the hull) cut square, its legs brought in to stand on what is left, both moved <paramref name="by"/> across first.</summary>
    static Part Trim(BlockType t, Part foot, List<(Vector2 N, float D)> edges, Vector2 by)
    {
        Foot f = foot.Foot.Value;
        int axis = f.Side.Axis();
        Vector3 size = t.Size.ToVector3(), cell = f.Cell.ToVector3();
        Vector3 To(Vector3 box) => Footprint.PartPoint(t, box) - cell;
        Vector3 From(Vector3 at) => (at + cell - (size - Vector3.One) * 0.5f) / size;
        float Out(Vector3 at) => Vector3.Dot(at, f.Side.Normal());
        Vector3 Lift(Vector2 n) => Geometry.Set(Geometry.Set(Vector3.Zero, (axis + 1) % 3, n.X), (axis + 2) % 3, n.Y);
        var pieces = new List<Part>();
        foreach (Part piece in foot.Pieces ?? new List<Part> { foot })
        {
            var polys = piece.Polygons;
            if (polys.Any(p => p.Points.Any(x => Out(To(x)) > 0.499f)))
            {
                if (by != Vector2.Zero) polys = polys.ConvertAll(p => Relief.Facet(p.Points.Select(x => From(To(x) + Lift(by))).ToArray(), p.Normal));
                foreach (var (n, d) in edges) polys = Cut(polys, x => Vector2.Dot(n, Flat(To(x), axis)) - d, Lift(n));
            }
            else polys = Lean(polys);
            if (polys.Count == 0) continue;
            pieces.Add(piece.Redrawn(polys, null));
        }
        return pieces.Count == 0 ? foot.Redrawn(new List<Polygon>(), null) : foot.Redrawn(pieces.SelectMany(p => p.Polygons).ToList(), pieces);

        // A leg's end at the pad, moved over onto what is left of it, whole if it all stands in this cell, then each corner still past an edge set on it.
        List<Polygon> Lean(List<Polygon> polys)
        {
            var ends = polys.SelectMany(p => p.Points).Select(To).Where(x => Out(x) >= LegOut).ToList();
            if (ends.Count == 0) return polys;
            bool whole = ends.All(x => MathF.Abs(Flat(x, axis).X) <= 0.5f && MathF.Abs(Flat(x, axis).Y) <= 0.5f);
            Vector2 over = by;
            if (whole)
                for (int pass = 0; pass < 4; pass++)
                    foreach (var (n, d) in edges)
                        if (ends.Max(x => Vector2.Dot(n, Flat(x, axis) + over)) - (d - LegIn) is > 0 and var past) over -= n * past;
            Vector3 Move(Vector3 box)
            {
                Vector3 x = To(box);
                Vector2 at = Flat(x, axis);
                if (Out(x) < LegOut || MathF.Abs(at.X) > 0.5f || MathF.Abs(at.Y) > 0.5f) return box;
                Vector2 to = at + over;
                for (int pass = 0; pass < 4; pass++) foreach (var (n, d) in edges) if (Vector2.Dot(n, to) - (d - LegIn) is > 0 and var past) to -= n * past;
                return to == at ? box : From(x + Lift(to - at));
            }
            var moved = new List<Polygon>();
            foreach (Polygon p in polys)
            {
                Vector3[] q = p.Points.Select(Move).ToArray();
                if (q.SequenceEqual(p.Points)) { moved.Add(p); continue; }
                for (int i = 1; i + 1 < q.Length; i++)
                    if (Vector3.Cross(q[i] - q[0], q[i + 1] - q[0]).LengthSquared() > 1e-12f) moved.Add(Relief.Facet(new[] { q[0], q[i], q[i + 1] }, p.Normal));
            }
            return moved;
        }
    }

    /// <summary>What of a closed convex piece lies where <paramref name="off"/> is below nothing, closed again across the cut, which faces <paramref name="way"/>.</summary>
    static List<Polygon> Cut(List<Polygon> polys, Func<Vector3, float> off, Vector3 way)
    {
        const float hair = 1e-5f;
        if (polys.All(p => p.Points.All(x => off(x) <= hair))) return polys;
        var kept = new List<Polygon>();
        var rim = new List<Vector3>();
        foreach (Polygon p in polys)
        {
            if (p.Points.All(x => off(x) <= hair)) { kept.Add(p); continue; }
            var on = new List<Vector3>();
            for (int i = 0; i < p.Points.Length; i++)
            {
                Vector3 a = p.Points[i], b = p.Points[(i + 1) % p.Points.Length];
                float u = off(a), v = off(b);
                if (u <= 0) on.Add(a);
                if (u < 0 != v < 0 && MathF.Abs(u - v) > 1e-9f) { Vector3 x = a + (b - a) * (u / (u - v)); on.Add(x); rim.Add(x); }
            }
            on = on.Distinct(Geometry.Near).ToList();
            if (on.Count >= 3) kept.Add(Relief.Facet(on.ToArray(), p.Normal));
        }
        rim = rim.Distinct(Geometry.Near).ToList();
        if (rim.Count >= 3) kept.Add(Relief.Facet(Geometry.SortAround(rim, Vector3.Normalize(way)).ToArray(), way));
        return kept;
    }
}
