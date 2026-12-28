using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using static GalHack.Testing.Checks;
using V = System.Numerics.Vector3;

namespace BlockBuilding;

/// <summary>The shape library as data: every listed shape checked against its own geometry.</summary>
public partial class BuildTest
{
    /// <summary>
    /// A hull from an outline that bends inwards, or with points set down inside its faces, has whole faces: each takes the area its corners
    /// span, none folded in to a point that lies inside it (a sofa's arm had a notch in its side one saw the wall through).
    /// </summary>
    void TestHulls()
    {
        Random rng = GalHack.Testing.Rolls.Of("hulls");
        float Between(float low, float high) => low + (high - low) * rng.NextSingle();
        const int Of = 200;
        int faces = 0, notched = 0;
        float worst = 0f;
        for (int i = 0; i < Of; i++)
        {
            float w = Between(0.3f, 1f), h = Between(0.3f, 1f), d = Between(0.1f, 1f);
            var outline = new List<(float Y, float Z)> { (0, 0), (h, 0), (h, w), (0, w) };
            for (int n = rng.Next(1, 4); n > 0; n--) outline.Add((Between(0.05f, 0.95f) * h, Between(0.05f, 0.95f) * w)); // inside the two ends
            var hull = Geometry.ConvexHull(outline.SelectMany(p => new[] { new V(0, p.Y, p.Z), new V(d, p.Y, p.Z) }).ToList());
            foreach (Polygon q in hull)
            {
                faces++;
                V sum = V.Zero;
                for (int k = 1; k + 1 < q.Points.Length; k++) sum += V.Cross(q.Points[k] - q.Points[0], q.Points[k + 1] - q.Points[0]);
                float area = V.Dot(sum, q.Normal) / 2f, whole = MathF.Abs(q.Normal.X) > 0.9f ? w * h : MathF.Abs(q.Normal.Y) > 0.9f ? w * d : h * d;
                if (whole - area < 1e-4f) continue;
                notched++;
                worst = MathF.Max(worst, whole - area);
            }
        }
        Check(faces == 6 * Of && notched == 0, $"a hull with points inside its faces has whole faces ({faces} of {Of} boxes, {notched} notched, the worst by {worst * 1e4f:F0} cm2)");
    }

    /// <summary>
    /// Every shape: its volume is what sampling its parts finds, its cell faces are full, partial or open as sampled,
    /// its plates and hit points follow its volume, it meshes and collides (a hull a part, inside its own cell, so it
    /// never overlaps a neighbour), no two of its faces lie on one another (no z-fighting), and a shape marked a way up
    /// is one by its geometry: a slope's every upward face 45 degrees or flatter, a step's treads level and no riser
    /// over 0.5 m.
    /// </summary>
    void TestShapeData()
    {
        var listed = _cat.ShapeFamilies.SelectMany(f => f.Shapes).ToList();
        Check(listed.Count > 1 && listed.Select(x => x.Id).Distinct().Count() == listed.Count && listed.All(x => !x.IsTwin),
            $"the families list each of the data's {listed.Count} shapes once ({_cat.ShapeFamilies.Count} families)");
        Check(_cat.Shapes.Where(x => !x.IsTwin).All(listed.Contains) && _cat.Shapes.Where(x => x.IsTwin).All(x => x.Twin?.Twin == x && listed.Contains(x.Twin)),
            $"every other shape is a listed one's mirror twin ({_cat.Shapes.Count(x => x.IsTwin)} twins)");

        var bad = new Dictionary<string, List<string>>();
        void Bad(string what, ShapeDef sh, string detail)
        {
            if (!bad.TryGetValue(what, out var list)) bad[what] = list = new List<string>();
            list.Add($"{sh.Id} {detail}");
        }
        var s = new Structure(_cat);
        int full = _steel.Plates;
        foreach (ShapeDef sh in _cat.Shapes)
        {
            // Volume: the share of a 40^3 lattice inside (offset unevenly, so no row of points lies along a 45 degree face).
            const int n = 40;
            int inside = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    for (int k = 0; k < n; k++)
                        if (sh.Contains(new V((i + 0.37f) / n - 0.5f, (j + 0.61f) / n - 0.5f, (k + 0.29f) / n - 0.5f), 0f)) inside++;
            float sampled = inside / (float)(n * n * n);
            if (MathF.Abs(sampled - sh.Volume) > 0.02f) Bad("volume", sh, $"{sh.Volume:F3} vs sampled {sampled:F3}");

            // Faces: a 32^2 grid a hair inside each cell face (a curve only touching it shows on no row).
            foreach (Dir d in Dirs.All)
            {
                V normal = d.Vec().ToVector3(), u = Math.Abs(normal.X) > 0.5f ? V.UnitY : V.UnitX, w = V.Cross(normal, u);
                int hit = 0;
                for (int i = 0; i < 32; i++)
                    for (int j = 0; j < 32; j++)
                        if (sh.Contains(normal * 0.4999f + u * ((i + 0.5f) / 32 - 0.5f) + w * ((j + 0.5f) / 32 - 0.5f), 0f)) hit++;
                Coverage seen = hit == 1024 ? Coverage.Full : hit == 0 ? Coverage.None : Coverage.Partial;
                if (seen != sh.Face(d)) Bad("faces", sh, $"{d} is {sh.Face(d)}, sampled {seen} ({hit}/1024)");
            }

            // Plates and hit points by volume.
            Block b = Building.Make(s, _steel, sh, 0);
            int plates = Math.Max(1, (int)MathF.Round(full * sh.Volume, MidpointRounding.AwayFromZero));
            if (_cat.PlatesOf(b) != plates || MathF.Abs(_cat.MaxHp(b) - _steel.Hp * sh.Volume) > 1e-3f) Bad("cost", sh, $"{_cat.PlatesOf(b)} plates, {_cat.MaxHp(b):F1} hp");

            // Meshed and collided between six neighbours: drawn, a hull a part, every hull point inside its own cell.
            var m = new Structure(_cat);
            m.Set(Int3.Zero, b);
            foreach (Dir d in Dirs.All) m.Set(d.Vec(), Building.Make(m, _steel));
            ChunkMeshData data = ChunkMesher.Build(m, Int3.Zero);
            int hulls = data.Hulls.Count; // (the cube neighbours collide as boxes)
            bool within = data.Hulls.All(h => h.All(p => MathF.Max(MathF.Abs(p.X), MathF.Max(MathF.Abs(p.Y), MathF.Abs(p.Z))) <= 0.5f * _cat.Grid.CellSize + 1e-4f));
            if (data.Opaque.VertexCount == 0 || !sh.IsCube && hulls != sh.Parts.Count || !within) Bad("mesh", sh, $"{data.Opaque.VertexCount} vertices, {hulls} hulls of {sh.Parts.Count} parts{(within ? "" : ", a hull out of its cell")}");

            // Drawn alone, a closed surface facing out: the volume its triangles enclose is the same seen from any point, and
            // is the shape's (a face wound the wrong way, culled from outside, would show a hole).
            var alone = new Structure(_cat);
            alone.Set(Int3.Zero, b);
            MeshBuffers drawn = ChunkMesher.Build(alone, Int3.Zero).Opaque;
            float Enclosed(Godot.Vector3 o)
            {
                float v = 0;
                for (int i = 0; i < drawn.Indices.Count; i += 3)
                    v -= (drawn.Vertices[drawn.Indices[i]] - o).Dot((drawn.Vertices[drawn.Indices[i + 1]] - o).Cross(drawn.Vertices[drawn.Indices[i + 2]] - o)) / 6;
                return v / MathF.Pow(_cat.Grid.CellSize, 3);
            }
            float seen0 = Enclosed(Godot.Vector3.Zero), seen1 = Enclosed(new Godot.Vector3(3, -2, 5));
            if (MathF.Abs(seen0 - seen1) > 1e-3f || MathF.Abs(seen0 - sh.Volume) > 0.01f) Bad("drawn", sh, $"its triangles enclose {seen0:F3} (or {seen1:F3}), not {sh.Volume:F3}");

            // No two faces on one another.
            if (Coplanar(sh) is string clash) Bad("z-fighting", sh, clash);

            // A way up by its geometry. A slope: every face looking up 45 degrees or flatter (a loft's facets, twisted
            // between its ends, a fraction of a degree past). A step: level treads no more than 0.5 m over one another or
            // the floor, nothing standing above the top one (a rounded or chamfered nosing is part of its riser).
            var ups = sh.Polygons.Where(p => p.Normal.Y > 0.01f).ToList();
            if (sh.Way == ShapeWay.Slope && ups.Max(p => MathF.Acos(MathF.Min(1f, p.Normal.Y)) * 180 / MathF.PI) is var steepest && steepest > 45.5f)
                Bad("ways", sh, $"is marked a slope but has a face at {steepest:F1} degrees");
            if (sh.Way == ShapeWay.Step)
            {
                var treads = ups.Where(p => p.Normal.Y > 0.999f).Select(p => MathF.Round(p.Points[0].Y, 3)).Append(-0.5f).Distinct().OrderBy(y => y).ToList();
                float riser = treads.Zip(treads.Skip(1), (a, c) => c - a).Max(), top = sh.Points.Max(q => q.Y);
                if (riser > 0.501f || top > treads[^1] + 1e-3f) Bad("ways", sh, $"is marked a step but has a {riser:F2} m riser, its top {top:F2} over its highest tread {treads[^1]:F2}");
            }
        }
        string Of(string what) => bad.TryGetValue(what, out var l) ? $"; not: {string.Join(", ", l.Take(8))}{(l.Count > 8 ? $" and {l.Count - 8} more" : "")}" : "";
        int count = _cat.Shapes.Count;
        Check(!bad.ContainsKey("volume"), $"every shape's volume ({count}) is what sampling its parts finds, within 0.02{Of("volume")}");
        Check(!bad.ContainsKey("faces"), $"every shape's six cell faces (attach, seal, occlusion) are full, partial or open as sampled{Of("faces")}");
        Check(!bad.ContainsKey("cost"), $"every shape's plates ({full} a cube, rounded, at least one) and hit points follow its volume{Of("cost")}");
        Check(!bad.ContainsKey("mesh"), $"every shape meshes and collides as a hull a part, each inside its own cell (no overlap with a neighbour){Of("mesh")}");
        Check(!bad.ContainsKey("drawn"), $"every shape drawn alone is a closed surface facing out, enclosing its volume{Of("drawn")}");
        Check(!bad.ContainsKey("z-fighting"), $"no shape has two faces on one another{Of("z-fighting")}");
        Check(!bad.ContainsKey("ways"), $"every shape marked a way up is one: slopes 45 degrees or flatter, steps level treads with risers of 0.5 m at most ({_cat.Shapes.Count(x => x.Way != ShapeWay.None)} marked){Of("ways")}");
    }

    /// <summary>Two faces of a shape on one plane, facing one way, that overlap: the first such pair, or null.</summary>
    static string Coplanar(ShapeDef sh)
    {
        var polys = sh.Polygons;
        for (int i = 0; i < polys.Count; i++)
            for (int j = 0; j < polys.Count; j++)
            {
                if (i == j) continue;
                Polygon a = polys[i], c = polys[j];
                if (V.Dot(a.Normal, c.Normal) < 0.9999f || MathF.Abs(V.Dot(a.Normal, a.Points[0] - c.Points[0])) > 1e-4f) continue;
                V mid = c.Points.Aggregate(V.Zero, (x, y) => x + y) / c.Points.Length;
                foreach (V q in c.Points.Select(p => V.Lerp(mid, p, 0.8f)).Append(mid))
                    if (Within(a, q)) return $"faces {i} and {j} share a plane at {q}";
            }
        return null;
    }

    /// <summary>A point strictly inside a convex polygon it lies in the plane of.</summary>
    static bool Within(Polygon p, V q)
    {
        for (int i = 0; i < p.Points.Length; i++)
        {
            V e = p.Points[(i + 1) % p.Points.Length] - p.Points[i];
            if (V.Dot(V.Cross(e, q - p.Points[i]), p.Normal) < 1e-4f * e.Length()) return false;
        }
        return true;
    }
}
