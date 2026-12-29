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

    /// <summary>The share of a pad a shape's own face bears.</summary>
    public static float Carried(ShapeDef shape, Dir local)
    {
        float all = 0f;
        foreach (Polygon p in shape.Polygons)
        {
            if (p.Boundary != local) continue;
            var on = p.Points.Select(x => Flat(x, local.Axis())).ToList();
            foreach (var (n, d) in new[] { (Vector2.UnitX, Pad), (-Vector2.UnitX, Pad), (Vector2.UnitY, Pad), (-Vector2.UnitY, Pad) }) on = Within(on, n, d);
            float twice = 0f;
            for (int i = 0; i < on.Count; i++) { Vector2 a = on[i], b = on[(i + 1) % on.Count]; twice += a.X * b.Y - a.Y * b.X; }
            all += MathF.Abs(twice) / 2;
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
                var edges = Edges(s.Catalogue.Shapes[on.Shape], turn.Transposed().Mul(Orientations.Matrix(on.Rot)), places[place].Side);
                if (edges.Count > 0) for (int k = 0; k < detail.Count; k++) if (detail[k].Foot == places[place]) detail[k] = Trim(look, detail[k], edges);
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

    /// <summary>The edges of what a turned shape lays against a side's cell face, inside that face: n · p ≤ d there, p across the side from the face's middle.</summary>
    static List<(Vector2 N, float D)> Edges(ShapeDef shape, Mat3 turn, Dir side)
    {
        const float cell = 0.47f; // (an edge nearer the cell's own than this trims nothing: a foot's pad stays within)
        var on = shape.Polygons.Where(p => p.Boundary is Dir d && turn.Apply(d.Vec()) == side.Opposite().Vec()).SelectMany(p => p.Points).Select(p => Flat(turn.Apply(p), side.Axis())).ToList();
        var hull = SealGeometry.Hull2(on);
        var edges = new List<(Vector2, float)>();
        for (int i = 0; i < hull.Length; i++)
        {
            Vector2 a = hull[i], along = hull[(i + 1) % hull.Length] - a;
            if (along.LengthSquared() < 1e-8f) continue;
            Vector2 n = Vector2.Normalize(new Vector2(along.Y, -along.X)); // (the outline runs counter-clockwise)
            float d = Vector2.Dot(n, a);
            if (d < cell * (MathF.Abs(n.X) + MathF.Abs(n.Y))) edges.Add((n, d));
        }
        return edges;
    }

    /// <summary>A foot cut off at these edges: its pad (what lies on the hull) cut square, its legs brought in to stand on what is left.</summary>
    static Part Trim(BlockType t, Part foot, List<(Vector2 N, float D)> edges)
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
                foreach (var (n, d) in edges) polys = Cut(polys, x => Vector2.Dot(n, Flat(To(x), axis)) - d, Lift(n));
            else polys = Lean(polys);
            if (polys.Count == 0) continue;
            pieces.Add(piece.Redrawn(polys, null));
        }
        return pieces.Count == 0 ? foot.Redrawn(new List<Polygon>(), null) : foot.Redrawn(pieces.SelectMany(p => p.Polygons).ToList(), pieces);

        // A leg's end at the pad, moved over onto what is left of it, whole if it all stands in this cell, then each corner still past an edge set on it.
        List<Polygon> Lean(List<Polygon> polys)
        {
            var ends = polys.SelectMany(p => p.Points).Select(To).Where(x => Out(x) >= LegOut).ToList();
            bool whole = ends.All(x => MathF.Abs(Flat(x, axis).X) <= 0.5f && MathF.Abs(Flat(x, axis).Y) <= 0.5f);
            Vector2 over = Vector2.Zero;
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
