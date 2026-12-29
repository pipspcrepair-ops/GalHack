using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

public enum Coverage : byte { None, Partial, Full }

/// <summary>How a shape, as it stands unturned, is walked up: not at all, as 0.5 m steps, or as a slope of 45° or less.</summary>
public enum ShapeWay : byte { None, Step, Slope }

/// <summary>A flat face of a shape, in cell coordinates from -0.5 to 0.5, wound counter-clockwise seen from outside.</summary>
public sealed class Polygon
{
    public Vector3[] Points;
    public Vector3 Normal;

    /// <summary>The cell face this polygon lies on, or null if it is inside the cell (a slope's ramp).</summary>
    public Dir? Boundary;

    /// <summary>Where the polygon is a facet of a curved surface, that surface's normal at each point, for smooth shading; null where it is flat.</summary>
    public Vector3[] Normals;

    public float Area()
    {
        Vector3 sum = Vector3.Zero;
        for (int i = 1; i + 1 < Points.Length; i++)
            sum += Vector3.Cross(Points[i] - Points[0], Points[i + 1] - Points[0]);
        return sum.Length() * 0.5f;
    }
}

/// <summary>A point a shape is built from, with the normal of the curved surface it lies on (an arc's, a sphere's), if any.</summary>
public readonly record struct ShapePoint(Vector3 P, Vector3? N = null);

/// <summary>One convex piece of a shape: the points it is the hull of and the planes bounding it (outward normal, offset). It collides as one hull.</summary>
public sealed class ShapePart
{
    public ShapePoint[] Source;
    public Vector3[] Points;
    public (Vector3 N, float D)[] Planes;

    /// <summary>How far a point is outside the part (negative inside): the most it lies beyond any of its planes.</summary>
    public float Outside(Vector3 q)
    {
        float worst = float.MinValue;
        foreach (var (n, d) in Planes) worst = MathF.Max(worst, Vector3.Dot(n, q) - d);
        return worst;
    }
}

/// <summary>
/// A block shape: a union of convex parts (shapes.json). Everything gameplay needs is worked out from them: the drawn
/// surface (their union, faces lying on one another cut), volume, which cell faces are full (to attach and to seal
/// air), collision (a hull per part), smooth shading and the mirror symmetry. A shape no reflection maps onto itself
/// has a generated twin, its mirror image, which mirroring swaps it for.
/// </summary>
public sealed class ShapeDef
{
    public string Id, Name, Family;
    public int Index;
    public ShapeWay Way;
    public IReadOnlyList<Polygon> Polygons;
    public IReadOnlyList<ShapePart> Parts;

    /// <summary>Every corner of every part.</summary>
    public Vector3[] Points;
    public float Volume;
    public readonly Coverage[] Faces = new Coverage[6];

    /// <summary>A reflection that maps the shape onto itself (see <see cref="Orientations.Mirror"/>); x for one with a <see cref="Twin"/>.</summary>
    public Mat3 MirrorSymmetry = Mat3.Mirror(0);

    /// <summary>The mirror image of a shape no reflection maps onto itself (null when one does); each is the other's.</summary>
    public ShapeDef Twin;

    /// <summary>A generated mirror image, not one of the listed shapes (never in the picker).</summary>
    public bool IsTwin;

    public bool IsCube => Volume > 0.999f;

    /// <summary>A stair (the stairs family): a way up people take, kept clear and never lain on.</summary>
    public bool IsStairs => Family == "stairs";

    public Coverage Face(Dir local) => Faces[(int)local];

    /// <summary>A polygon turned to an orientation: its points and normals turned, the face slot it is drawn in, the cell face it lies on.</summary>
    public sealed record Turned(Vector3[] Points, Vector3 Normal, Vector3[] Normals, Dir Slot, Dir? Boundary);

    readonly Turned[][] _turned = new Turned[Orientations.Count][];
    readonly Vector3[][][] _turnedParts = new Vector3[Orientations.Count][][];

    /// <summary>Each part's corners turned to an orientation, worked out once a turn: a shaped block's collision hulls.</summary>
    public Vector3[][] PartsTurnedTo(int rot)
    {
        Mat3 m = Orientations.Matrix(rot);
        return _turnedParts[rot] ??= Parts.Select(p => p.Points.Select(m.Apply).ToArray()).ToArray();
    }

    /// <summary>Whether any of its faces takes the paint of this side, turned so.</summary>
    public bool HasSide(int rot, Dir side)
    {
        foreach (Turned p in TurnedTo(rot)) if (p.Slot == side) return true;
        return false;
    }

    /// <summary>The polygons turned to an orientation, worked out once a turn: what the mesher draws a shaped block from.</summary>
    public Turned[] TurnedTo(int rot)
    {
        if (_turned[rot] is Turned[] known) return known;
        Mat3 m = Orientations.Matrix(rot);
        return _turned[rot] = Polygons.Select(p =>
        {
            Vector3 n = m.Apply(p.Normal);
            return new Turned(p.Points.Select(m.Apply).ToArray(), n, p.Normals?.Select(x => Vector3.Normalize(m.Apply(x))).ToArray(),
                p.Boundary is Dir local ? Orientations.ToWorld(rot, local) : Dirs.Closest(n), p.Boundary is Dir l ? Orientations.ToWorld(rot, l) : null);
        }).ToArray();
    }

    /// <summary>
    /// Whether a point (cell frame) is inside the shape: inside a part, or on a face two parts share. A point on the
    /// shape's surface is outside.
    /// </summary>
    public bool Contains(Vector3 q, float eps = 1e-3f)
    {
        int touching = 0;
        foreach (ShapePart p in Parts)
        {
            float o = p.Outside(q);
            if (o < -eps || o < eps && ++touching == 2) return true;
        }
        return false;
    }

    public static ShapeDef FromParts(string id, string name, IEnumerable<ShapePoint[]> parts)
    {
        ShapeDef shape = Build(id, name, parts);
        if (Geometry.FindMirrorSymmetry(shape) is Mat3 m) shape.MirrorSymmetry = m;
        else
        {
            // Mirrored across x, a twin; a block mirrored by an axis M at turn R is then the twin at turn M·R·x (Orientations.Mirror).
            Mat3 x = Mat3.Mirror(0);
            shape.Twin = Build(id + "-mirrored", name, shape.Parts.Select(p => p.Source.Select(s => new ShapePoint(x.Apply(s.P), s.N is Vector3 n ? x.Apply(n) : null)).ToArray()));
            shape.Twin.IsTwin = true;
            shape.Twin.Twin = shape;
        }
        return shape;
    }

    static ShapeDef Build(string id, string name, IEnumerable<ShapePoint[]> parts)
    {
        var built = new List<(ShapePart Part, List<Polygon> Polygons)>();
        foreach (ShapePoint[] source in parts)
        {
            List<Polygon> polygons = Geometry.ConvexHull(source.Select(s => s.P).ToList());
            if (polygons.Count < 4) throw new InvalidOperationException("a part has no volume");
            Geometry.Smooth(polygons, source);
            built.Add((new ShapePart
            {
                Source = source,
                Points = polygons.SelectMany(p => p.Points).Distinct(Geometry.Near).ToArray(),
                Planes = polygons.Select(p => (p.Normal, Vector3.Dot(p.Normal, p.Points[0]))).ToArray(),
            }, polygons));
        }
        var shape = new ShapeDef { Id = id, Name = name, Parts = built.Select(b => b.Part).ToList() };
        shape.Polygons = Geometry.Union(built);
        Geometry.SmoothCreases(shape.Polygons);
        shape.Points = shape.Parts.SelectMany(p => p.Points).Distinct(Geometry.Near).ToArray();
        shape.Volume = Geometry.Volume(shape.Polygons);
        foreach (Dir d in Dirs.All)
        {
            float area = shape.Polygons.Where(p => p.Boundary == d).Sum(p => p.Area());
            shape.Faces[(int)d] = area > 0.999f ? Coverage.Full : area > 1e-4f ? Coverage.Partial : Coverage.None;
        }
        return shape;
    }
}

/// <summary>Small geometry helpers for shapes and component parts. All in cell units.</summary>
public static class Geometry
{
    const float Eps = 1e-4f;

    /// <summary>
    /// The convex hull of a handful of points, as polygons. Brute force (every triple of points
    /// proposes a plane) is plenty for shapes with at most a few dozen points, built once at load.
    /// </summary>
    public static List<Polygon> ConvexHull(List<Vector3> input)
    {
        var points = new List<Vector3>();
        foreach (Vector3 p in input)
            if (!points.Any(q => Vector3.DistanceSquared(p, q) < 1e-8f)) points.Add(p);

        var planes = new List<(Vector3 n, float d)>();
        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                for (int k = j + 1; k < points.Count; k++)
                {
                    Vector3 n = Vector3.Cross(points[j] - points[i], points[k] - points[i]);
                    if (n.LengthSquared() < 1e-10f) continue;
                    n = Vector3.Normalize(n);
                    float d = Vector3.Dot(n, points[i]);
                    // Already found (either way round): no need to test it again.
                    if (planes.Any(pl => MathF.Abs(Vector3.Dot(pl.n, n)) > 1 - 1e-5f && MathF.Abs(Vector3.Dot(pl.n, n) * pl.d - d) < Eps)) continue;
                    bool allBelow = true, allAbove = true;
                    foreach (Vector3 p in points)
                    {
                        float s = Vector3.Dot(n, p) - d;
                        if (s > Eps) allBelow = false;
                        if (s < -Eps) allAbove = false;
                        if (!allBelow && !allAbove) break;
                    }
                    if (!allBelow && !allAbove) continue;
                    if (!allBelow) { n = -n; d = -d; }
                    planes.Add((n, d));
                }

        var polygons = new List<Polygon>();
        foreach (var (n, d) in planes)
        {
            List<Vector3> onPlane = points.Where(p => MathF.Abs(Vector3.Dot(n, p) - d) < Eps).ToList();
            if (onPlane.Count < 3) continue;
            polygons.Add(MakePolygon(Outline(SortAround(onPlane, n), n), n));
        }
        return polygons;
    }

    /// <summary>A hull's face by its corners alone: a point that lies inside it (its outline gave one, bent inwards) would be taken into its edge and leave a notch in it to see through.</summary>
    static List<Vector3> Outline(List<Vector3> sorted, Vector3 n)
    {
        // Round and round till a whole turn takes nothing out: one gone may bare the one before it.
        for (int i = 0, kept = 0; kept < sorted.Count && sorted.Count > 3;)
        {
            i %= sorted.Count;
            Vector3 a = sorted[(i + sorted.Count - 1) % sorted.Count], b = sorted[(i + 1) % sorted.Count], along = b - a;
            if (Vector3.Dot(Vector3.Cross(along, sorted[i] - a), n) <= Eps * along.Length()) { i++; kept++; continue; } // (a corner, or on the line)
            sorted.RemoveAt(i);
            kept = 0;
        }
        return sorted;
    }

    /// <summary>Orders coplanar points counter-clockwise around the plane normal.</summary>
    internal static List<Vector3> SortAround(List<Vector3> points, Vector3 n)
    {
        Vector3 c = Vector3.Zero;
        foreach (Vector3 p in points) c += p;
        c /= points.Count;
        Vector3 u = Vector3.Normalize(MathF.Abs(n.X) < 0.9f ? Vector3.Cross(n, Vector3.UnitX) : Vector3.Cross(n, Vector3.UnitY));
        Vector3 v = Vector3.Cross(n, u);
        return points.OrderBy(p => MathF.Atan2(Vector3.Dot(p - c, v), Vector3.Dot(p - c, u))).ToList();
    }

    internal static Polygon MakePolygon(List<Vector3> points, Vector3 n, Vector3[] normals = null)
    {
        var polygon = new Polygon { Points = points.ToArray(), Normal = n, Normals = normals };
        Dir slot = Dirs.Closest(n);
        Vector3 axis = slot.Normal();
        if (Vector3.Dot(axis, n) > 1 - 1e-4f && points.All(p => MathF.Abs(Vector3.Dot(p, axis) - 0.5f) < 0.02f))
            polygon.Boundary = slot;
        return polygon;
    }

    /// <summary>
    /// Smooth shading: a polygon's point that lies on a curved surface (a source point with a normal) takes that
    /// normal where it is within 30° of the polygon's own (either way round: a cove's hollow is the arc seen from
    /// outside); a cap across a cylinder's end stays flat. Polygons with no such point keep no normals.
    /// </summary>
    public static void Smooth(List<Polygon> polygons, IReadOnlyList<ShapePoint> source)
    {
        const float Within = 0.866f;
        foreach (Polygon poly in polygons)
        {
            Vector3[] normals = null;
            for (int i = 0; i < poly.Points.Length; i++)
            {
                Vector3? n = null;
                foreach (ShapePoint s in source)
                    if (s.N is Vector3 sn && Vector3.DistanceSquared(s.P, poly.Points[i]) < 1e-8f) { n = sn; break; }
                if (n is not Vector3 m) continue;
                float dot = Vector3.Dot(m, poly.Normal);
                if (MathF.Abs(dot) < Within || MathF.Abs(dot) > 0.99999f) continue;
                normals ??= Enumerable.Repeat(poly.Normal, poly.Points.Length).ToArray();
                normals[i] = dot > 0 ? m : -m;
            }
            poly.Normals = normals;
        }
    }

    /// <summary>
    /// Smooth shading over shallow creases: where flat facets inside the cell (no curved surface's, none on a cell face) meet
    /// at a point less than 30° apart (as <see cref="Smooth"/> allows), as a twisted loft's strips and their halves do (a strip's
    /// two halves turn about 20° apart however many strips there are: the twist runs across it), each takes the mean of those
    /// facets' normals there (weighted by their corner angles), so the face shades as one surface and no strip lights on its own.
    /// Anything sharper stays a crease; a cell face stays flat, to shade as its neighbour's does.
    /// </summary>
    public static void SmoothCreases(IReadOnlyList<Polygon> polygons)
    {
        const float Within = 0.866f; // cos 30°
        var flat = polygons.Where(p => p.Normals == null && p.Boundary == null).ToList();
        var at = new Dictionary<Vector3, List<(Polygon P, float Angle)>>(Near);
        foreach (Polygon p in flat)
            for (int i = 0, n = p.Points.Length; i < n; i++)
            {
                Vector3 a = Vector3.Normalize(p.Points[(i + n - 1) % n] - p.Points[i]), b = Vector3.Normalize(p.Points[(i + 1) % n] - p.Points[i]);
                if (!at.TryGetValue(p.Points[i], out var meeting)) at[p.Points[i]] = meeting = new();
                meeting.Add((p, MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1f, 1f))));
            }
        foreach (Polygon p in flat)
        {
            Vector3[] normals = null;
            for (int i = 0; i < p.Points.Length; i++)
            {
                Vector3 sum = Vector3.Zero;
                foreach (var (q, angle) in at[p.Points[i]])
                    if (Vector3.Dot(q.Normal, p.Normal) >= Within) sum += q.Normal * angle;
                Vector3 m = Vector3.Normalize(sum);
                if (Vector3.Dot(m, p.Normal) > 0.99999f) continue;
                normals ??= Enumerable.Repeat(p.Normal, p.Points.Length).ToArray();
                normals[i] = m;
            }
            p.Normals = normals;
        }
    }

    /// <summary>
    /// The surface of a union of convex parts: each part's polygons less what lies inside another part. Where two
    /// parts lay a face on one plane facing the same way, the first keeps it; faces laid against each other are inside.
    /// </summary>
    public static List<Polygon> Union(List<(ShapePart Part, List<Polygon> Polygons)> parts)
    {
        var result = new List<Polygon>();
        for (int i = 0; i < parts.Count; i++)
            foreach (Polygon polygon in parts[i].Polygons)
            {
                var pieces = new List<Polygon> { polygon };
                for (int j = 0; j < parts.Count && pieces.Count > 0; j++)
                {
                    if (j == i) continue;
                    var outside = new List<Polygon>();
                    foreach (Polygon p in pieces) Outside(p, parts[j].Part, keepOnFace: i < j, outside);
                    pieces = outside;
                }
                foreach (Polygon p in pieces.Count > 1 ? Join(pieces) : pieces)
                    if (p.Area() > 1e-6f) result.Add(p == polygon ? p : MakePolygon(p.Points.ToList(), p.Normal, p.Normals));
            }
        return result;
    }

    /// <summary>
    /// A polygon cut round another part comes out in strips, one a plane: the strips are joined again wherever two share
    /// a whole edge and make one convex polygon, so the surface is drawn in as few pieces as it can be.
    /// </summary>
    static List<Polygon> Join(List<Polygon> pieces)
    {
        for (bool joined = true; joined;)
        {
            joined = false;
            for (int a = 0; a < pieces.Count && !joined; a++)
                for (int b = a + 1; b < pieces.Count && !joined; b++)
                    if (Join(pieces[a], pieces[b]) is Polygon both)
                    {
                        pieces[a] = both;
                        pieces.RemoveAt(b);
                        joined = true;
                    }
        }
        return pieces;
    }

    /// <summary>Two convex polygons of one plane sharing an edge as one, or null when they share none or would not be convex.</summary>
    static Polygon Join(Polygon p, Polygon q)
    {
        int np = p.Points.Length, nq = q.Points.Length;
        for (int i = 0; i < np; i++)
            for (int k = 0; k < nq; k++)
            {
                if (!Near.Equals(p.Points[i], q.Points[(k + 1) % nq]) || !Near.Equals(p.Points[(i + 1) % np], q.Points[k])) continue;
                // Round p from the edge's far end back to its near end, then on round q past the edge.
                var points = new List<Vector3>();
                var normals = p.Normals != null && q.Normals != null ? new List<Vector3>() : null;
                for (int j = 1; j <= np; j++)
                {
                    points.Add(p.Points[(i + j) % np]);
                    normals?.Add(p.Normals[(i + j) % np]);
                }
                for (int j = 2; j < nq; j++)
                {
                    points.Add(q.Points[(k + j) % nq]);
                    normals?.Add(q.Normals[(k + j) % nq]);
                }
                // Points left in line drop out; any turn the wrong way and it is no convex polygon.
                for (int j = 0; j < points.Count && points.Count > 3;)
                {
                    Vector3 prev = points[(j + points.Count - 1) % points.Count], next = points[(j + 1) % points.Count];
                    float turn = Vector3.Dot(Vector3.Cross(points[j] - prev, next - points[j]), p.Normal);
                    if (turn < -1e-6f) return null;
                    if (turn < 1e-6f)
                    {
                        points.RemoveAt(j);
                        normals?.RemoveAt(j);
                    }
                    else j++;
                }
                return new Polygon { Points = points.ToArray(), Normal = p.Normal, Normals = normals?.ToArray() };
            }
        return null;
    }

    /// <summary>Adds the pieces of a convex polygon that lie outside a convex part (the whole of it, uncut, when they don't meet).</summary>
    static void Outside(Polygon polygon, ShapePart part, bool keepOnFace, List<Polygon> into)
    {
        if (Apart(polygon, part)) { into.Add(polygon); return; }
        Polygon rest = polygon;
        foreach (var (n, d) in part.Planes)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (Vector3 p in rest.Points)
            {
                float s = Vector3.Dot(n, p) - d;
                lo = MathF.Min(lo, s);
                hi = MathF.Max(hi, s);
            }
            if (lo > -Eps && hi < Eps)
            {
                // On this face's plane: the same way round, one of the two keeps it; against it, it is inside.
                if (keepOnFace && Vector3.Dot(rest.Normal, n) > 0) { into.Add(rest); return; }
                continue;
            }
            if (lo > -Eps) { into.Add(rest); return; }
            if (hi < Eps) continue;
            var (front, back) = Split(rest, n, d);
            into.Add(front);
            rest = back;
        }
    }

    /// <summary>A polygon and a part that don't meet: one of the part's planes has the polygon wholly beyond it, or the polygon's plane the part.</summary>
    static bool Apart(Polygon polygon, ShapePart part)
    {
        foreach (var (n, d) in part.Planes)
            if (polygon.Points.All(p => Vector3.Dot(n, p) - d > Eps)) return true;
        float own = Vector3.Dot(polygon.Normal, polygon.Points[0]);
        return part.Points.All(q => Vector3.Dot(polygon.Normal, q) - own > Eps) || part.Points.All(q => Vector3.Dot(polygon.Normal, q) - own < -Eps);
    }

    /// <summary>A convex polygon cut by a plane: the piece in front of it and the piece behind.</summary>
    static (Polygon Front, Polygon Back) Split(Polygon p, Vector3 n, float d)
    {
        var front = new List<Vector3>();
        var back = new List<Vector3>();
        List<Vector3> frontN = p.Normals != null ? new() : null, backN = p.Normals != null ? new() : null;
        int count = p.Points.Length;
        for (int i = 0; i < count; i++)
        {
            Vector3 a = p.Points[i], b = p.Points[(i + 1) % count];
            float sa = Vector3.Dot(n, a) - d, sb = Vector3.Dot(n, b) - d;
            if (sa >= -Eps) { front.Add(a); frontN?.Add(p.Normals[i]); }
            if (sa <= Eps) { back.Add(a); backN?.Add(p.Normals[i]); }
            if (sa > Eps && sb < -Eps || sa < -Eps && sb > Eps)
            {
                float t = sa / (sa - sb);
                Vector3 c = Vector3.Lerp(a, b, t);
                front.Add(c);
                back.Add(c);
                if (p.Normals != null)
                {
                    Vector3 cn = Vector3.Normalize(Vector3.Lerp(p.Normals[i], p.Normals[(i + 1) % count], t));
                    frontN.Add(cn);
                    backN.Add(cn);
                }
            }
        }
        return (new Polygon { Points = front.ToArray(), Normal = p.Normal, Normals = frontN?.ToArray() },
                new Polygon { Points = back.ToArray(), Normal = p.Normal, Normals = backN?.ToArray() });
    }

    /// <summary>Volume by the divergence theorem over fan triangles.</summary>
    public static float Volume(IEnumerable<Polygon> polygons)
    {
        float v = 0;
        foreach (Polygon p in polygons)
            for (int i = 1; i + 1 < p.Points.Length; i++)
                v += Vector3.Dot(p.Points[0], Vector3.Cross(p.Points[i], p.Points[i + 1]));
        return MathF.Abs(v / 6f);
    }

    /// <summary>A reflection of the cell mapping the shape onto itself, tried on a lattice of points through the cell, or null.</summary>
    public static Mat3? FindMirrorSymmetry(ShapeDef shape)
    {
        const int N = 10;
        var probes = new List<(Vector3 P, bool In)>();
        for (int i = 0; i < N * N * N; i++)
        {
            var p = new Vector3((i % N + 0.37f) / N - 0.5f, (i / N % N + 0.61f) / N - 0.5f, (i / (N * N) + 0.29f) / N - 0.5f);
            probes.Add((p, shape.Contains(p)));
        }
        foreach (Mat3 m in Mat3.AllSignedPermutations())
            if (m.Det == -1 && probes.All(x => shape.Contains(m.Apply(x.P)) == x.In))
                return m;
        return null;
    }

    public static readonly IEqualityComparer<Vector3> Near = new NearVector();

    sealed class NearVector : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.DistanceSquared(a, b) < 1e-8f;
        public int GetHashCode(Vector3 v) => HashCode.Combine(MathF.Round(v.X * 1000), MathF.Round(v.Y * 1000), MathF.Round(v.Z * 1000));
    }

    public static IEnumerable<Vector3> BoxPoints(Vector3 min, Vector3 max)
    {
        for (int i = 0; i < 8; i++)
            yield return new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
    }

    /// <summary>A cylinder's polygons along an axis, filling the box across the other two, its sides smooth-shaded.</summary>
    public static List<Polygon> Cylinder(int axis, Vector3 min, Vector3 max, int segments)
    {
        int a = (axis + 1) % 3, b = (axis + 2) % 3;
        Vector3 c = (min + max) * 0.5f;
        float ra = (Get(max, a) - Get(min, a)) * 0.5f, rb = (Get(max, b) - Get(min, b)) * 0.5f;
        var points = new List<ShapePoint>();
        for (int i = 0; i < segments; i++)
        {
            float t = MathF.Tau * i / segments;
            Vector3 radial = Set(Set(Vector3.Zero, a, MathF.Cos(t) * rb), b, MathF.Sin(t) * ra);
            foreach (float end in new[] { Get(min, axis), Get(max, axis) })
                points.Add(new ShapePoint(Set(Set(Set(c, axis, end), a, Get(c, a) + MathF.Cos(t) * ra), b, Get(c, b) + MathF.Sin(t) * rb), Vector3.Normalize(radial)));
        }
        List<Polygon> polygons = ConvexHull(points.Select(p => p.P).ToList());
        Smooth(polygons, points);
        return polygons;
    }

    public static float Get(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    public static Vector3 Set(Vector3 v, int axis, float value)
    {
        if (axis == 0) v.X = value;
        else if (axis == 1) v.Y = value;
        else v.Z = value;
        return v;
    }
}
