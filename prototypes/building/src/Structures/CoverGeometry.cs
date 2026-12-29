using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What each face of a block's cells covers, worked out from the block as it is drawn: the one answer to what it hides and what
/// light it stops. A cell's outer face hides what lies behind it where opaque parts lie flush on the whole of it and no recess cut
/// into it there opens over the edge of the block's side: there the neighbour's face is seen past it, so it must be drawn. A recess
/// walled in all round never shows it, whichever of the block's cells it runs across: the face looks into the pocket, and nobody is
/// in there to look back. Light asks less still: a recess has the block's body behind it, a dead end to light as it is to air (<see cref="SealGeometry"/>; owner, 12 Dec: "Yes, dead-ends seal").
/// </summary>
public static class CoverGeometry
{
    /// <summary>A share of a cell's face too small to see (a hair of rounding).</summary>
    const float Hair = 1e-4f;

    /// <summary>Points a cell's face is asked at along each way, where no one polygon covers it: 2 cm on the 1 m grid.</summary>
    const int Raster = 50;

    /// <summary>The outer faces each cell hides its neighbours behind (a bit a <see cref="Dir"/>, by <see cref="Footprint.CellIndex"/>), as the block stands <paramref name="open"/> or shut.</summary>
    public static byte[] Hides(BlockType t, bool open)
    {
        var masks = new byte[t.Cells];
        foreach (Dir d in Dirs.All)
        {
            var (flush, mouths) = On(t, d, open);
            if (flush.Count == 0) continue;
            foreach (Int3 c in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
                if (!Footprint.Contains(t, c + d.Vec()) && Whole(t, d, c, flush) && !mouths.Any(m => Share(t, d, c, m) > Hair))
                    masks[Footprint.CellIndex(t, c)] |= (byte)(1 << (int)d);
        }
        return masks;
    }

    /// <summary>
    /// What light can't pass of each of its cells (by <see cref="Footprint.CellIndex"/>): the outer faces opaque parts close, whatever recesses are cut
    /// into them (a bit a <see cref="Dir"/>: a thruster is closed but at its nozzle, a turret at its foot alone), and <see cref="CellMap.StopsLight"/>
    /// where the cell lets none in at all: in a block closed all round, or with its own faces closed and its middle inside one of the block's parts
    /// (a thruster's body behind the nozzle; not a corner of a booth someone stands in).
    /// </summary>
    public static byte[] Light(BlockType t, bool open)
    {
        var masks = new byte[t.Cells];
        var outer = new byte[t.Cells];
        foreach (Dir d in Dirs.All)
        {
            var (flush, _) = On(t, d, open);
            foreach (Int3 c in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
            {
                if (Footprint.Contains(t, c + d.Vec())) continue;
                int i = Footprint.CellIndex(t, c);
                outer[i] |= (byte)(1 << (int)d);
                if (flush.Count > 0 && Whole(t, d, c, flush)) masks[i] |= (byte)(1 << (int)d);
            }
        }
        bool all = masks.AsSpan().SequenceEqual(outer);
        foreach (Int3 c in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
            if (Footprint.CellIndex(t, c) is var i && (all || outer[i] != 0 && masks[i] == outer[i] && Filled(t, c, open))) masks[i] |= CellMap.StopsLight;
        return masks;
    }

    /// <summary>Whether the middle of a cell is inside one of the block's opaque parts, however the block stands (parts are convex: it is behind each of their faces).</summary>
    static bool Filled(BlockType t, Int3 c, bool open)
    {
        Vector3 at = (c.ToVector3() + new Vector3(0.5f)) / t.Size.ToVector3() - new Vector3(0.5f);
        return t.Parts.Any(p => Still(p, open) && !p.Window && p.Polygons.Count >= 4 && p.Polygons.All(q => Vector3.Dot(at - q.Points[0], q.Normal) <= Hair));
    }

    /// <summary>An opaque part that is there however the block stands: in every mode, and where it is drawn.</summary>
    static bool Still(Part p, bool open) => p.Style != PartStyle.Glass && !(open ? p.ClosedOnly : p.OpenOnly) && !p.MainOnly && !p.AltOnly && !p.OnOnly && !p.OffOnly && p.Motion is null or { Kind: MotionKind.Pulse };

    /// <summary>The opaque faces lying flush on a side of the box however the block stands (still, in every mode), and the mouths of the recesses cut into it that open over its edge.</summary>
    static (List<Polygon> Flush, List<Polygon> Mouths) On(BlockType t, Dir d, bool open)
    {
        var flush = new List<Polygon>();
        var mouths = new List<Polygon>();
        float off = 5e-4f / Geometry.Get(t.Size.ToVector3(), d.Axis()); // half a millimetre
        bool Lies(Polygon q) => q.Boundary == d && q.Points.All(x => MathF.Abs(Vector3.Dot(x, d.Normal()) - 0.5f) < off);
        foreach (Part p in t.Parts.Concat(t.Detail))
        {
            if (p.Style == PartStyle.Glass || p.Foot != null || (open ? p.ClosedOnly : p.OpenOnly)) continue; // (a foot is there only where hull is)
            if (p.Window) mouths.AddRange(p.Polygons.Where(q => Lies(q) && q.Points.Any(x => Dirs.All.Any(e => e.Axis() != d.Axis() && Vector3.Dot(x, e.Normal()) > 0.5f - Hair))));
            else if (Still(p, open)) flush.AddRange(p.Polygons.Where(Lies));
        }
        return (flush, mouths);
    }

    /// <summary>Do the polygons cover the whole of a cell's face between them?</summary>
    static bool Whole(BlockType t, Dir d, Int3 cell, List<Polygon> flush)
    {
        float most = 0, all = 0;
        foreach (Polygon q in flush)
        {
            float share = Share(t, d, cell, q);
            (most, all) = (MathF.Max(most, share), all + share);
        }
        if (most > 1 - Hair) return true;
        if (all < 1 - Hair) return false;
        var pieces = flush.Select(q => Flat(t, d, cell, q)).ToList();
        for (int i = 0; i < Raster; i++)
            for (int j = 0; j < Raster; j++)
                if (!pieces.Any(p => Inside(p, new Vector2((i + 0.5f) / Raster, (j + 0.5f) / Raster)))) return false;
        return true;
    }

    /// <summary>A polygon on a side, seen flat with the cell's face as the unit square.</summary>
    static Vector2[] Flat(BlockType t, Dir d, Int3 cell, Polygon q)
    {
        int axis = d.Axis(), u = (axis + 1) % 3, v = (axis + 2) % 3;
        Vector3 size = t.Size.ToVector3(), at = cell.ToVector3();
        float On(Vector3 p, int a) => (Geometry.Get(p, a) + 0.5f) * Geometry.Get(size, a) - Geometry.Get(at, a);
        return q.Points.Select(p => new Vector2(On(p, u), On(p, v))).ToArray();
    }

    /// <summary>The share of a cell's face a (convex) polygon lies over.</summary>
    static float Share(BlockType t, Dir d, Int3 cell, Polygon q)
    {
        var p = Clip(new List<Vector2>(Flat(t, d, cell, q)), 0, 0, 1, 1);
        float twice = 0;
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Count];
            twice += a.X * b.Y - a.Y * b.X;
        }
        return MathF.Abs(twice) / 2;
    }

    /// <summary>What of a convex outline lies in a rectangle: cut to it, an edge at a time.</summary>
    internal static List<Vector2> Clip(List<Vector2> p, float x0, float y0, float x1, float y1)
    {
        for (int edge = 0; edge < 4 && p.Count > 0; edge++)
        {
            float In(Vector2 x) => edge switch { 0 => x.X - x0, 1 => x1 - x.X, 2 => x.Y - y0, _ => y1 - x.Y };
            var kept = new List<Vector2>();
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Count];
                float ia = In(a), ib = In(b);
                if (ia >= 0) kept.Add(a);
                if (ia >= 0 != ib >= 0) kept.Add(Vector2.Lerp(a, b, ia / (ia - ib)));
            }
            p = kept;
        }
        return p;
    }

    static bool Inside(Vector2[] p, Vector2 at)
    {
        int side = 0;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Length];
            float c = (b.X - a.X) * (at.Y - a.Y) - (b.Y - a.Y) * (at.X - a.X);
            if (MathF.Abs(c) < 1e-6f) continue;
            if (side != 0 && MathF.Sign(c) != side) return false;
            side = MathF.Sign(c);
        }
        return side != 0;
    }
}
