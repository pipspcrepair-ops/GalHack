using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace GalHack.Structures;

/// <summary>A page of the tile table: a family of shapes, listed in data order.</summary>
public sealed record ShapeFamily(string Id, string Name, IReadOnlyList<ShapeDef> Shapes);

/// <summary>
/// shapes.json read into shapes. A shape is a list of convex parts, each from one of five generators, so a family is
/// data, never a function: a box; a prism (a 2D profile along an axis, lofted to a second profile in slices, a concave
/// profile cut into convex pieces); a hull (points, arcs, ellipsoid patches); a sweep (a circle swept round a bend); and
/// "beyond" (a box less an ellipsoid, as the pieces beyond its tangent planes). Any part can repeat round an axis.
/// </summary>
public sealed partial class Catalogue
{
    readonly List<ShapeFamily> _families = new();

    /// <summary>The picker's pages: every listed shape, by family (twins are left out: mirroring makes them).</summary>
    public IReadOnlyList<ShapeFamily> ShapeFamilies => _families;

    void LoadShapes(JsonElement root)
    {
        foreach (JsonElement f in root.GetProperty("families").EnumerateArray())
        {
            var members = new List<ShapeDef>();
            foreach (JsonElement s in f.GetProperty("shapes").EnumerateArray())
            {
                string id = Str(s, "id");
                ShapeDef shape;
                try { shape = ShapeDef.FromParts(id, Str(s, "name", id), s.GetProperty("parts").EnumerateArray().SelectMany(ShapeParts)); }
                catch (Exception e) when (e is not InvalidDataException) { throw new InvalidDataException($"shape '{id}': {e.Message}", e); }
                shape.Family = Str(f, "id");
                shape.Way = Enum.Parse<ShapeWay>(Str(s, "way", "none"), ignoreCase: true);
                if (shape.Twin != null) (shape.Twin.Family, shape.Twin.Way) = (shape.Family, shape.Way);
                AddShape(shape, id);
                if (shape.Twin != null) AddShape(shape.Twin, shape.Twin.Id);
                if (s.TryGetProperty("was", out JsonElement was))
                    foreach (JsonElement old in was.EnumerateArray()) AddShape(shape, old.GetString());
                members.Add(shape);
            }
            _families.Add(new ShapeFamily(Str(f, "id"), Str(f, "name"), members));
        }
        if (_shapes.Count == 0 || !_shapes[0].IsCube) throw new InvalidDataException("the first shape must be the cube");
        if (_shapes.Count > 256) throw new InvalidDataException("more than 256 shapes (a block's shape is a byte)");
    }

    /// <summary>A shape under an id: its own, or an old one it replaced (saves name it so).</summary>
    void AddShape(ShapeDef shape, string id)
    {
        if (!_shapeById.TryAdd(id, shape)) throw new InvalidDataException($"duplicate shape id '{id}'");
        if (id != shape.Id) return;
        shape.Index = _shapes.Count;
        _shapes.Add(shape);
    }

    // ---- Generators ---------------------------------------------------------------------------

    static IEnumerable<ShapePoint[]> ShapeParts(JsonElement part)
    {
        IEnumerable<ShapePoint[]> parts;
        if (part.TryGetProperty("box", out JsonElement box))
        {
            var (min, max) = Box(box);
            parts = new[] { Geometry.BoxPoints(min, max).Select(p => new ShapePoint(p)).ToArray() };
        }
        else if (part.TryGetProperty("prism", out JsonElement prism)) parts = Prism(prism);
        else if (part.TryGetProperty("hull", out JsonElement hull)) parts = new[] { Hull(hull) };
        else if (part.TryGetProperty("sweep", out JsonElement sweep)) parts = Sweep(sweep);
        else if (part.TryGetProperty("beyond", out JsonElement beyond)) parts = Beyond(beyond);
        else throw new InvalidDataException("a part is a box, prism, hull, sweep or beyond");
        if (!part.TryGetProperty("repeat", out JsonElement repeat)) return parts;
        // Copies turned round an axis through the cell's middle (a tube's sectors).
        int axis = AxisIndex(Str(repeat, "axis")), count = Int(repeat, "count", 1);
        var list = parts.ToList();
        return Enumerable.Range(0, count).SelectMany(k => list.Select(p => p.Select(s => new ShapePoint(Turn(s.P, axis, MathF.Tau * k / count),
            s.N is Vector3 n ? Turn(n, axis, MathF.Tau * k / count) : null)).ToArray()));
    }

    static Vector3 Turn(Vector3 v, int axis, float angle) => Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Geometry.Set(Vector3.Zero, axis, 1f), angle));

    /// <summary>A profile's 2D coordinates, (u, v), are (z, y) along x, (x, z) along y and (x, y) along z.</summary>
    static Vector3 FromProfile(int along, float at, Vector2 uv) => along switch
    {
        0 => new Vector3(at, uv.Y, uv.X),
        1 => new Vector3(uv.X, at, uv.Y),
        _ => new Vector3(uv.X, uv.Y, at),
    };

    /// <summary>A prism along an axis, from one profile to another (the same one if no "end") in slices; a concave profile is cut into convex pieces.</summary>
    static IEnumerable<ShapePoint[]> Prism(JsonElement e)
    {
        int along = AxisIndex(Str(e, "along", "x")), slices = Int(e, "slices", 1);
        float from = Num(e, "from", -0.5f), to = Num(e, "to", 0.5f);
        List<(Vector2 P, Vector2? N)> start = Profile(e.GetProperty("profile")),
            end = e.TryGetProperty("end", out JsonElement last) ? Profile(last) : start;
        if (end.Count != start.Count) throw new InvalidDataException("a loft's two profiles need as many points");
        foreach (int[] piece in Profiles.Convex(start.Select(p => p.P).ToList()))
            for (int k = 0; k < slices; k++)
            {
                var points = new List<ShapePoint>();
                foreach (float t in new[] { (float)k / slices, (float)(k + 1) / slices })
                    foreach (int i in piece)
                    {
                        var (a, an) = start[i];
                        var (b, bn) = end[i];
                        Vector2? n = an is Vector2 x && bn is Vector2 y ? Vector2.Normalize(Vector2.Lerp(x, y, t)) : null;
                        points.Add(new ShapePoint(FromProfile(along, from + (to - from) * t, Vector2.Lerp(a, b, t)), n is Vector2 m ? FromProfile(along, 0f, m) : null));
                    }
                yield return points.ToArray();
            }
    }

    /// <summary>
    /// A profile: points [u, v], and runs of them, each with its surface normal: "arc" [cu, cv, ru, rv, from°, to°, segments],
    /// "line" [u0, v0, u1, v1, segments], and "rect" [u0, v0, u1, v1, n] (the rectangle where n rays from its middle meet it).
    /// </summary>
    static List<(Vector2 P, Vector2? N)> Profile(JsonElement e)
    {
        var list = new List<(Vector2 P, Vector2? N)>();
        bool lastPoint = false;
        foreach (JsonElement x in e.EnumerateArray())
        {
            var run = new List<(Vector2 P, Vector2? N)>();
            bool point = x.ValueKind == JsonValueKind.Array;
            if (point) run.Add((new Vector2(x[0].GetSingle(), x[1].GetSingle()), null));
            else
            {
                JsonProperty element = x.EnumerateObject().Single();
                float[] f = Floats(element.Value);
                switch (element.Name)
                {
                    case "arc":
                        for (int i = 0; i <= (int)f[6]; i++)
                        {
                            float t = (f[4] + (f[5] - f[4]) * i / f[6]) * MathF.PI / 180f, c = MathF.Cos(t), s = MathF.Sin(t);
                            // The ellipse's normal; a radius-0 arc (a corner a loft closes to) keeps its direction.
                            Vector2 n = f[2] + f[3] > 0 ? new(c * f[3], s * f[2]) : new(c, s);
                            run.Add((new Vector2(f[0] + f[2] * c, f[1] + f[3] * s), Vector2.Normalize(n)));
                        }
                        break;
                    case "line":
                        Vector2 a = new(f[0], f[1]), b = new(f[2], f[3]), d = Vector2.Normalize(b - a);
                        for (int i = 0; i <= (int)f[4]; i++) run.Add((Vector2.Lerp(a, b, i / f[4]), new Vector2(d.Y, -d.X)));
                        break;
                    case "rect":
                        Vector2 lo = new(f[0], f[1]), hi = new(f[2], f[3]), mid = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f;
                        for (int i = 0; i < (int)f[4]; i++)
                        {
                            float t = MathF.Tau * i / f[4], c = MathF.Cos(t), s = MathF.Sin(t);
                            float reach = MathF.Min(MathF.Abs(c) > 1e-6f ? half.X / MathF.Abs(c) : float.MaxValue, MathF.Abs(s) > 1e-6f ? half.Y / MathF.Abs(s) : float.MaxValue);
                            Vector2 p = new(c * reach, s * reach);
                            bool sideX = MathF.Abs(MathF.Abs(p.X) - half.X) < 1e-5f, sideY = MathF.Abs(MathF.Abs(p.Y) - half.Y) < 1e-5f;
                            run.Add((mid + p, sideX == sideY ? null : sideX ? new Vector2(MathF.Sign(p.X), 0f) : new Vector2(0f, MathF.Sign(p.Y))));
                        }
                        break;
                    default: throw new InvalidDataException($"a profile element is [u, v], an arc, a line or a rect, not '{element.Name}'");
                }
            }
            // A run starting where the last one ended shares that point (a run's own points may meet, as may two points given
            // one after the other: a loft closing to a corner keeps as many points as its other profile).
            if (list.Count > 0 && !(point && lastPoint) && Vector2.DistanceSquared(list[^1].P, run[0].P) < 1e-10f) run.RemoveAt(0);
            list.AddRange(run);
            lastPoint = point;
        }
        if (list.Count > 1 && Vector2.DistanceSquared(list[0].P, list[^1].P) < 1e-10f) list.RemoveAt(list.Count - 1);
        return list;
    }

    /// <summary>The hull of points, 3D arcs (c + u cos t + v sin t) and ellipsoid patches, with the arcs' and ellipsoids' normals (an arc marked flat has none).</summary>
    static ShapePoint[] Hull(JsonElement e)
    {
        var points = new List<ShapePoint>();
        if (e.TryGetProperty("points", out JsonElement pts))
            points.AddRange(pts.EnumerateArray().Select(p => new ShapePoint(Vec(p))));
        if (e.TryGetProperty("arcs", out JsonElement arcs))
            foreach (JsonElement a in arcs.EnumerateArray())
            {
                Vector3 c = Vec(a.GetProperty("c")), u = Vec(a.GetProperty("u")), v = Vec(a.GetProperty("v"));
                float[] deg = Floats(a.GetProperty("deg"));
                int n = Int(a, "n", 8);
                bool flat = Bool(a, "flat", false);
                for (int i = 0; i <= n; i++)
                {
                    float t = (deg[0] + (deg[1] - deg[0]) * i / n) * MathF.PI / 180f;
                    Vector3 normal = Vector3.Normalize(u / u.LengthSquared() * MathF.Cos(t) + v / v.LengthSquared() * MathF.Sin(t));
                    points.Add(new ShapePoint(c + u * MathF.Cos(t) + v * MathF.Sin(t), flat ? null : normal));
                }
            }
        if (e.TryGetProperty("ellipsoids", out JsonElement ells))
            foreach (JsonElement el in ells.EnumerateArray())
                points.AddRange(Ellipsoid(el).Select(x => new ShapePoint(x.P, x.N)));
        return points.ToArray();
    }

    /// <summary>Points on an ellipsoid patch (c, radii r, latitude and longitude ranges in degrees, n steps of each) with its normals.</summary>
    static IEnumerable<(Vector3 P, Vector3 N)> Ellipsoid(JsonElement e)
    {
        Vector3 c = Vec(e.GetProperty("c")), r = Vec(e.GetProperty("r"));
        float[] lat = Floats(e.GetProperty("lat")), lon = Floats(e.GetProperty("lon")), n = Floats(e.GetProperty("n"));
        for (int i = 0; i <= (int)n[0]; i++)
            for (int j = 0; j <= (int)n[1]; j++)
            {
                float a = (lat[0] + (lat[1] - lat[0]) * i / n[0]) * MathF.PI / 180f, o = (lon[0] + (lon[1] - lon[0]) * j / n[1]) * MathF.PI / 180f;
                var dir = new Vector3(MathF.Cos(a) * MathF.Cos(o), MathF.Sin(a), MathF.Cos(a) * MathF.Sin(o));
                yield return (c + r * dir, Vector3.Normalize(new Vector3(r.X > 0 ? dir.X / r.X : 0f, r.Y > 0 ? dir.Y / r.Y : 0f, r.Z > 0 ? dir.Z / r.Z : 0f)));
            }
    }

    /// <summary>A circle (radius r, n points) swept round a bend: centre c, axis, from the direction "start", radius R, in steps; one part a step.</summary>
    static IEnumerable<ShapePoint[]> Sweep(JsonElement e)
    {
        Vector3 c = Vec(e.GetProperty("c")), axis = Geometry.Set(Vector3.Zero, AxisIndex(Str(e, "axis")), 1f), start = Vec(e.GetProperty("start"));
        float bend = Num(e, "R"), r = Num(e, "r");
        float[] deg = Floats(e.GetProperty("deg"));
        int steps = Int(e, "steps", 6), n = Int(e, "n", 16);
        ShapePoint[] Ring(int k)
        {
            float t = (deg[0] + (deg[1] - deg[0]) * k / steps) * MathF.PI / 180f;
            Vector3 out_ = start * MathF.Cos(t) + Vector3.Cross(axis, start) * MathF.Sin(t);
            return Enumerable.Range(0, n).Select(i =>
            {
                float a = MathF.Tau * i / n;
                Vector3 d = out_ * MathF.Cos(a) + axis * MathF.Sin(a);
                return new ShapePoint(c + out_ * bend + d * r, d);
            }).ToArray();
        }
        for (int k = 0; k < steps; k++) yield return Ring(k).Concat(Ring(k + 1)).ToArray();
    }

    /// <summary>
    /// A box less an ellipsoid (a hollow corner), sampled at an ellipsoid patch's points: the box beyond their tangent planes,
    /// cut into one piece per plane, where that plane is the one furthest behind (a point goes to the plane it is most beyond,
    /// so the pieces meet face to face and never overlap: overlapping pieces joined into slivers along every crossing, busy
    /// lines on the icon and a broken shadow along a knife edge). Points on a piece's tangent plane carry the hollow's normal.
    /// </summary>
    static IEnumerable<ShapePoint[]> Beyond(JsonElement e)
    {
        var (min, max) = Box(e.GetProperty("box"));
        Vector3 c = Vec(e.GetProperty("c")), r = Vec(e.GetProperty("r"));
        var planes = new List<(Vector3 N, float D)>();
        foreach (var (p, n) in Ellipsoid(e))
            if (!planes.Any(q => Vector3.Dot(q.N, n) > 1 - 1e-5f)) planes.Add((n, Vector3.Dot(n, p)));
        // Half-spaces N.x >= D: the box's six faces.
        var box = new List<(Vector3 N, float D)>();
        for (int axis = 0; axis < 3; axis++)
        {
            Vector3 u = Geometry.Set(Vector3.Zero, axis, 1f);
            box.Add((u, Geometry.Get(min, axis)));
            box.Add((-u, -Geometry.Get(max, axis)));
        }
        foreach (var (n, d) in planes)
        {
            var cut = box.Append((N: n, D: d)).Concat(planes.Where(q => q.N != n).Select(q => (N: n - q.N, D: d - q.D))).ToList();
            var points = new List<ShapePoint>();
            for (int i = 0; i < cut.Count; i++)
                for (int j = i + 1; j < cut.Count; j++)
                    for (int k = j + 1; k < cut.Count; k++)
                    {
                        if (Meet(cut[i], cut[j], cut[k]) is not Vector3 q || cut.Any(h => Vector3.Dot(h.N, q) < h.D - 1e-5f)) continue;
                        if (points.Any(x => Vector3.DistanceSquared(x.P, q) < 1e-10f)) continue;
                        points.Add(new ShapePoint(q, MathF.Abs(Vector3.Dot(n, q) - d) < 1e-5f ? -Vector3.Normalize((q - c) / (r * r)) : null));
                    }
            List<Polygon> piece = points.Count >= 4 ? Geometry.ConvexHull(points.Select(x => x.P).ToList()) : null;
            if (piece?.Count >= 4 && Geometry.Volume(piece) > 1e-4f) yield return points.ToArray();
        }
    }

    /// <summary>Where three planes (N.x = D) meet; null where two are near parallel.</summary>
    static Vector3? Meet((Vector3 N, float D) a, (Vector3 N, float D) b, (Vector3 N, float D) c)
    {
        Vector3 bc = Vector3.Cross(b.N, c.N);
        float det = Vector3.Dot(a.N, bc);
        if (MathF.Abs(det) < 1e-6f) return null;
        return (a.D * bc + b.D * Vector3.Cross(c.N, a.N) + c.D * Vector3.Cross(a.N, b.N)) / det;
    }

    static float[] Floats(JsonElement e) => e.EnumerateArray().Select(x => x.GetSingle()).ToArray();
}

/// <summary>2D profiles cut into convex pieces: ear clipping, then neighbouring pieces merged while the merge stays convex.</summary>
public static class Profiles
{
    /// <summary>The convex pieces of a simple polygon, as indices into it (the whole polygon when it is convex).</summary>
    public static List<int[]> Convex(List<Vector2> poly)
    {
        var order = Enumerable.Range(0, poly.Count).ToList();
        if (Area(order.Select(i => poly[i]).ToList()) < 0) order.Reverse();
        if (IsConvex(order, poly)) return new List<int[]> { order.ToArray() };
        // Ear clipping, skipping points on a straight run (they cut no ear).
        var left = order.Where((i, k) => MathF.Abs(Cross(poly[order[(k + order.Count - 1) % order.Count]], poly[i], poly[order[(k + 1) % order.Count]])) > 1e-7f).ToList();
        var pieces = new List<List<int>>();
        while (left.Count > 3)
        {
            bool cut = false;
            for (int k = 0; k < left.Count && !cut; k++)
            {
                int a = left[(k + left.Count - 1) % left.Count], b = left[k], c = left[(k + 1) % left.Count];
                if (Cross(poly[a], poly[b], poly[c]) <= 1e-9f) continue;
                if (left.Any(i => i != a && i != b && i != c && InTriangle(poly[i], poly[a], poly[b], poly[c]))) continue;
                pieces.Add(new List<int> { a, b, c });
                left.RemoveAt(k);
                cut = true;
            }
            if (!cut) throw new InvalidDataException("a profile crosses itself");
        }
        pieces.Add(left);
        // Merge two pieces across an edge they share while the result is convex.
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int i = 0; i < pieces.Count && !merged; i++)
                for (int j = i + 1; j < pieces.Count && !merged; j++)
                    if (Join(pieces[i], pieces[j]) is List<int> m && IsConvex(m, poly))
                    {
                        pieces[i] = m;
                        pieces.RemoveAt(j);
                        merged = true;
                    }
        }
        return pieces.Select(p => p.ToArray()).ToList();
    }

    /// <summary>Two counter-clockwise pieces sharing an edge (a→b in one, b→a in the other) as one, or null.</summary>
    static List<int> Join(List<int> p, List<int> q)
    {
        for (int i = 0; i < p.Count; i++)
        {
            int a = p[i], b = p[(i + 1) % p.Count];
            int j = q.IndexOf(b);
            if (j < 0 || q[(j + 1) % q.Count] != a) continue;
            var m = new List<int>();
            for (int k = 0; k < p.Count; k++) m.Add(p[(i + 1 + k) % p.Count]); // b ... a
            for (int k = 2; k < q.Count; k++) m.Add(q[(j + k) % q.Count]);   // q's points after a, before b
            return m;
        }
        return null;
    }

    static bool IsConvex(List<int> idx, List<Vector2> poly)
    {
        for (int k = 0; k < idx.Count; k++)
            if (Cross(poly[idx[(k + idx.Count - 1) % idx.Count]], poly[idx[k]], poly[idx[(k + 1) % idx.Count]]) < -1e-7f) return false;
        return true;
    }

    static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);

    static float Area(List<Vector2> p)
    {
        float s = 0f;
        for (int i = 0; i < p.Count; i++) s += p[i].X * p[(i + 1) % p.Count].Y - p[(i + 1) % p.Count].X * p[i].Y;
        return s * 0.5f;
    }

    static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
        Cross(a, b, p) > 1e-9f && Cross(b, c, p) > 1e-9f && Cross(c, a, p) > 1e-9f;
}
