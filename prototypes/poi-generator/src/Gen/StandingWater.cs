#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using NV3 = System.Numerics.Vector3;

namespace PoiGenerator.Gen;

/// <summary>
/// The water a place or a run underground holds by design (a settling channel, a filter bed, a puddle): a surface a hand
/// deep over each wet cell's floor, never a block, so nothing collides with it and it hides no face; it is seen from under it
/// too. It lies at its level, and through the one rule against z-fighting (<see cref="Coplanar.Cut"/>) it draws nothing where a
/// face of what stands in it lies in its plane, either way (a block, a piece of a room's dressing): that stands up out of it
/// there (a scrap whose top is as high as the water, a rug lying in it, a rusted barrel's buckled foot).
/// </summary>
public static class StandingWater
{
    /// <summary>How far over a wet cell's floor its water stands: just over a floor's finish.</summary>
    public const float Depth = BlockInfo.FinishTop + 0.03f;

    /// <summary>
    /// A place's wet cells whose water is drawn (<see cref="LayoutExtras.Water"/>): only over a whole block of floor or the
    /// ground (never over a stair, a ramp, a drop or an opening, where the sheet would hang in the air), and not in a block.
    /// </summary>
    public static IEnumerable<Int3> Cells(PoiInstance inst)
    {
        var nav = inst.Nav();
        return inst.Layout.Extras.Water.Where(c => nav.Solid(c + Int3.Down) && inst.Blocks.Get(c + Int3.Down).Type is var under && (under == BlockType.Air || BlockInfo.IsFullCube(under))
                                                  && !BlockInfo.IsFullCube(inst.Blocks.Get(c).Type));
    }

    /// <summary>A place's water, laid among its blocks and whatever else stands in it (<paramref name="also"/>, read only where it holds water): a meshing job, for a worker.</summary>
    public static List<(V3 A, V3 B, V3 C)> Of(PoiInstance inst, IEnumerable<Coplanar.Face>? also = null) =>
        inst.Layout.Extras.Water.Count == 0 ? new() : Triangles(inst.Blocks, inst.Layout.Occupied, Cells(inst), also);

    /// <summary>
    /// Its triangles over these cells, facing up and wound for the engine (none where there is none), among the blocks there and
    /// whatever else stands in it as it is drawn (<paramref name="also"/>: faces in the grid's frame, a place's dressing): a meshing job, for a worker.
    /// </summary>
    public static List<(V3 A, V3 B, V3 C)> Triangles(IBlockStructure grid, CellMask occupied, IEnumerable<Int3> cells, IEnumerable<Coplanar.Face>? also = null)
    {
        var wet = new HashSet<Int3>(cells);
        var tris = new List<(V3, V3, V3)>();
        if (wet.Count == 0) return tris;
        var faces = new List<Coplanar.Face>();
        var part = new List<int>();
        var drawn = new List<int>();
        var flush = new List<bool>();
        // The water's triangles, each drawn from both sides (it is seen from under it too): what lies on either side is cut out of it.
        var water = new List<int>();
        foreach (Int3 c in wet)
        {
            // A whole cell where it joins another (a channel, a basin), a puddle's patch where it lies alone.
            float x0 = c.X, z0 = c.Z, x1 = c.X + 1, z1 = c.Z + 1, y = c.Y + Depth;
            if (!Dirs.Horizontal.Any(d => wet.Contains(c + d.Vec())))
            {
                uint h = (uint)Hash.Of(57, c.X, c.Y, c.Z);
                x0 += 0.05f + h % 97 / 97f * 0.2f; z0 += 0.05f + h / 97 % 89 / 89f * 0.2f;
                x1 -= 0.05f + h / 8633 % 83 / 83f * 0.2f; z1 -= 0.05f + h / 688_939 % 79 / 79f * 0.2f;
            }
            NV3 a = new(x0, y, z0), b = new(x1, y, z0), d = new(x1, y, z1), e = new(x0, y, z1);
            foreach (var (p, q, r) in new[] { (a, b, d), (a, d, e) })
            {
                int at = faces.Count;
                water.Add(at);
                foreach (NV3 side in new[] { NV3.UnitY, -NV3.UnitY })
                {
                    faces.Add(new Coplanar.Face(p, q, r, side, 0, 0));
                    part.Add(at);
                    drawn.Add(at);
                    flush.Add(false);
                }
            }
        }
        // What stands in it, as it is drawn, where a face of it comes to a wet cell's water: each such face one the water may lie
        // flush on. First the blocks in the wet cells and round them (a full cube's faces lie in its cell's planes, never at a
        // hand over a floor), then whatever else stands there.
        void Stand(Coplanar.Face f)
        {
            if (!AtWater(f)) return;
            part.Add(faces.Count);
            drawn.Add(faces.Count);
            flush.Add(true);
            faces.Add(f with { Look = 1, Source = 1 });
        }
        Int3 lo = wet.Aggregate(Int3.Min) - new Int3(1, 0, 1), hi = wet.Aggregate(Int3.Max) + new Int3(1, 0, 1);
        var round = new HashSet<Int3>(wet);
        foreach (Int3 c in wet)
            foreach (Dir d in Dirs.Horizontal) round.Add(c + d.Vec());
        MeshOptions o = MeshOptions.OnPlanet(lo);
        o.Collision = false;
        o.Cut = false;
        o.Only = p => round.Contains(p) && !BlockInfo.IsFullCube(grid.Get(p).Type);
        List<ChunkMesh> standing = Mesher.Build(new ChunkWindow(grid, lo, hi - lo + new Int3(1, 1, 1)), occupied, o);
        foreach (ChunkMesh m in standing)
            for (int s = 0; s < m.Surfaces.Length; s++)
            {
                if ((Surface)s == Surface.Glass) continue; // glass blends: it never fights
                MeshBuffer buf = m.Surfaces[s];
                NV3 P(int i) => new(buf.Positions[i * 3], buf.Positions[i * 3 + 1], buf.Positions[i * 3 + 2]);
                NV3 F(int i) => new(buf.Normals[i * 3], buf.Normals[i * 3 + 1], buf.Normals[i * 3 + 2]);
                for (int t = 0; t + 2 < buf.Indices.Count; t += 3)
                {
                    int i0 = buf.Indices[t], i1 = buf.Indices[t + 1], i2 = buf.Indices[t + 2];
                    Stand(new Coplanar.Face(P(i0), P(i1), P(i2), F(i0) + F(i1) + F(i2), 1, 1));
                }
            }
        ChunkMesh.Return(standing);
        if (also != null)
            foreach (Coplanar.Face f in also) Stand(f);
        Dictionary<int, List<Coplanar.Piece>> cuts = Coplanar.Cut(faces, part, drawn: drawn, flush: flush);
        foreach (int i in water)
        {
            Coplanar.Face f = faces[i];
            V3 A = new(f.A.X, f.A.Y, f.A.Z), B = new(f.B.X, f.B.Y, f.B.Z), C = new(f.C.X, f.C.Y, f.C.Z);
            if (!cuts.TryGetValue(i, out List<Coplanar.Piece>? pieces)) { tris.Add((A, B, C)); continue; }
            V3 W(NV3 w) => A * w.X + B * w.Y + C * w.Z;
            foreach (Coplanar.Piece p in pieces) tris.Add((W(p.A), W(p.B), W(p.C)));
        }
        return tris;

        bool AtWater(Coplanar.Face f)
        {
            NV3 a = NV3.Min(f.A, NV3.Min(f.B, f.C)), b = NV3.Max(f.A, NV3.Max(f.B, f.C));
            for (int y = (int)MathF.Ceiling(a.Y - Depth - Coplanar.Laid); y <= (int)MathF.Floor(b.Y - Depth + Coplanar.Laid); y++)
                for (int x = (int)MathF.Floor(a.X); x <= (int)MathF.Floor(b.X); x++)
                    for (int z = (int)MathF.Floor(a.Z); z <= (int)MathF.Floor(b.Z); z++)
                        if (wet.Contains(new Int3(x, y, z))) return true;
            return false;
        }
    }
}
