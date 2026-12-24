using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;

namespace BlockBuilding;

/// <summary>
/// Does a block hide a cube's face without really covering it? Asked of the meshes themselves, not
/// the catalogue's masks: a cube is meshed with the block beside it, and if the cube's touching
/// face is gone, the block meshed alone (with the strip the cube draws where the block is crimped) must draw opaque triangles on the face's plane all along the
/// edge of its own side, where one sees past the block, and behind every point inside it (a recess's back). A point
/// left uncovered is a hole you can see through the construct. Shared with the slice's
/// tests, whose catalogue has more blocks in it.
/// </summary>
public static class OcclusionCheck
{
    const int Samples = 9, Edge = 25;

    public sealed class Result
    {
        public int Cases, Culled, Holes;
        public readonly List<string> Worst = new();
        /// <summary>Block ids that hid at least one cube face, having covered it completely.</summary>
        public readonly SortedSet<string> Hiders = new(StringComparer.Ordinal);
    }

    public static IEnumerable<(string name, Block block)> EveryBlock(Catalogue cat)
    {
        var s = new Structure(cat);
        foreach (BlockType t in cat.Types.Skip(1))
        {
            if (t.IsArmor)
                foreach (ShapeDef shape in cat.Shapes) yield return ($"{t.Id}/{shape.Id}", Building.Make(s, t, shape));
            else
                for (int look = 0; look < t.StyleCount * t.FormCount; look++) // every style, and each form it joins in
                {
                    Block b = Building.Make(s, t);
                    b.Shape = (byte)look;
                    string name = $"{t.Id}/{cat.Look(b).StyleId}";
                    yield return (name, b);
                    if (t.IsDoor)
                    {
                        b.Flags |= BlockFlags.Open;
                        yield return ($"{name} (open)", b);
                    }
                }
        }
    }

    /// <summary>Every block in every orientation against a cube on every side, four orientations at a time: it is some 150,000 meshes.</summary>
    public static Result Run(Catalogue cat, string cubeType = "iron-plated")
    {
        var result = new Result();
        BlockType cube = cat.Type(cubeType);
        foreach (var (name, proto) in EveryBlock(cat))
        {
            var turned = new Result[Orientations.Count];
            Parallel.For(0, turned.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, rot =>
            {
                Block b = proto;
                b.Rot = (byte)rot;
                turned[rot] = new Result();
                foreach (Dir d in Dirs.All) One(cat, cube, name, b, d, turned[rot]);
            });
            foreach (Result r in turned)
            {
                (result.Cases, result.Culled, result.Holes) = (result.Cases + r.Cases, result.Culled + r.Culled, result.Holes + r.Holes);
                result.Worst.AddRange(r.Worst.Take(12 - result.Worst.Count));
                result.Hiders.UnionWith(r.Hiders);
            }
        }
        return result;
    }

    /// <summary>Where the cube stands, in the middle of chunk 0.</summary>
    internal static readonly Int3 At = new(8, 8, 8);

    /// <summary>Where a block's anchor goes for it to stand against the cube's side <paramref name="d"/>: grown away from the cube, as the build tool places it, touching and never overlapping.</summary>
    internal static Int3 Beside(Catalogue cat, in Block block, Dir d) => Footprint.AnchorFor(cat.Types[block.Type], block.Rot, At + d.Vec(), d);

    internal static void One(Catalogue cat, BlockType cubeType, string name, Block block, Dir d, Result result)
    {
        var s = new Structure(cat);
        Int3 at = At, beside = Beside(cat, block, d);
        s.Set(at, Building.Make(s, cubeType));
        s.Set(beside, block);
        float size = cat.Grid.CellSize;
        int axis = d.Axis();
        float plane = (at[axis] + d.Sign() * 0.5f) * size;
        Vector3 outward = MeshBuffers.ToGodot(d.Normal());

        ChunkMeshData both = ChunkMesher.Build(s, Int3.Zero, colliders: false);
        result.Cases++;
        var face = Triangles(both.Opaque, axis, plane, outward);
        if (Covered(face, at, axis, d, size) == Samples * Samples) return; // the cube's face is there: nothing to hide it
        result.Culled++;

        var alone = new Structure(cat);
        alone.Set(beside, block);
        // Every chunk the block reaches into: it is drawn whole by the one its anchor stands in, which for a block wider than half a chunk
        // need not be the cube's.
        List<MeshBuffers> solo = alone.Chunks.Keys.ToList().Select(c => ChunkMesher.Build(alone, c, colliders: false).Opaque).ToList();
        int covered = Covered(solo.SelectMany(m => Triangles(m, axis, null, -outward)).ToList(), at, axis, d, size), along = OnEdge(solo.SelectMany(m => Triangles(m, axis, plane, -outward)).Concat(face).ToList(), alone, at, at + d.Vec(), axis, size, cat.Look(block).Crimped ? new[] { 0.001f, Looks.Crimp + 0.001f } : new[] { 0.001f }, out int edge);
        if (covered < Samples * Samples || along < edge)
        {
            result.Holes++;
            if (result.Worst.Count < 12) result.Worst.Add($"{name} rot {block.Rot} on {Dirs.Names[(int)d]}: {covered} of {Samples * Samples} points covered, {along} of {edge} along the edge");
        }
        else result.Hiders.Add(name);
    }

    /// <summary>The triangles facing a way: on a plane, or at any depth.</summary>
    static List<(Vector3 a, Vector3 b, Vector3 c)> Triangles(MeshBuffers m, int axis, float? plane, Vector3 facing)
    {
        var found = new List<(Vector3, Vector3, Vector3)>();
        for (int i = 0; i + 2 < m.Indices.Count; i += 3)
        {
            Vector3 a = m.Vertices[m.Indices[i]], b = m.Vertices[m.Indices[i + 1]], c = m.Vertices[m.Indices[i + 2]];
            if (plane is float on && (MathF.Abs(a[axis] - on) > 1e-3f || MathF.Abs(b[axis] - on) > 1e-3f || MathF.Abs(c[axis] - on) > 1e-3f)) continue;
            if (m.Normals[m.Indices[i]].Dot(facing) < 0.5f) continue;
            found.Add((a, b, c));
        }
        return found;
    }

    /// <summary>How many of the sample points across the cell's face some triangle covers.</summary>
    static int Covered(List<(Vector3 a, Vector3 b, Vector3 c)> triangles, Int3 cell, int axis, Dir d, float size)
    {
        int u = (axis + 1) % 3, v = (axis + 2) % 3, covered = 0;
        for (int i = 0; i < Samples; i++)
            for (int j = 0; j < Samples; j++)
            {
                float pu = (cell[u] - 0.5f + (i + 0.5f) / Samples) * size, pv = (cell[v] - 0.5f + (j + 0.5f) / Samples) * size;
                foreach (var (a, b, c) in triangles)
                    if (Inside(pu, pv, a, b, c, u, v))
                    {
                        covered++;
                        break;
                    }
            }
        return covered;
    }

    /// <summary>How many of the points along the cell's face's edges, each of <paramref name="ins"/> in (a millimetre; on a crimped device just past its cut too), some triangle covers: <paramref name="asked"/> of them, along the edges where the block beside it (its cell there <paramref name="beside"/>) ends.</summary>
    static int OnEdge(List<(Vector3 a, Vector3 b, Vector3 c)> triangles, Structure block, Int3 cell, Int3 beside, int axis, float size, float[] ins, out int asked)
    {
        int u = (axis + 1) % 3, v = (axis + 2) % 3, covered = 0;
        asked = 0;
        for (int side = 0; side < 4; side++)
            for (int i = 0; i < Edge; i++)
            {
                if (!block.Get(beside + Dirs.All.First(e => e.Axis() == (side < 2 ? v : u) && e.Sign() > 0 == (side % 2 == 1)).Vec()).IsEmpty) break; // the block goes on there
                float along = (i + 0.5f) / Edge;
                foreach (float into in ins)
                {
                    float off = side % 2 == 0 ? into : 1 - into;
                    float pu = (cell[u] - 0.5f + (side < 2 ? along : off)) * size, pv = (cell[v] - 0.5f + (side < 2 ? off : along)) * size;
                    asked++;
                    if (triangles.Any(t => Inside(pu, pv, t.a, t.b, t.c, u, v))) covered++;
                }
            }
        return covered;
    }

    /// <summary>Is a point in a triangle, to a tenth of a millimetre (a point on the edge two of them share is in both)?</summary>
    static bool Inside(float px, float py, Vector3 a, Vector3 b, Vector3 c, int u, int v)
    {
        const float Hair = 1e-4f;
        float Off(Vector3 p, Vector3 q) => ((q[u] - p[u]) * (py - p[v]) - (q[v] - p[v]) * (px - p[u])) / MathF.Max(1e-6f, MathF.Sqrt((q[u] - p[u]) * (q[u] - p[u]) + (q[v] - p[v]) * (q[v] - p[v])));
        float e0 = Off(a, b), e1 = Off(b, c), e2 = Off(c, a);
        return (e0 >= -Hair && e1 >= -Hair && e2 >= -Hair) || (e0 <= Hair && e1 <= Hair && e2 <= Hair);
    }
}
