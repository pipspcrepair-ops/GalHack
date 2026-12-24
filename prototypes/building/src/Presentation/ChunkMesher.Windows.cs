using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NVec = System.Numerics.Vector3;
using NVec2 = System.Numerics.Vector2;

namespace GalHack.Structures.Presentation;

/// <summary>
/// Windows (owner, 22 Dec): the glass blocks that stand together are drawn as sheets, with nothing where two of them meet, each sheet set
/// back a little and framed along its outer edge by a frame of real geometry, in the style its blocks carry (<see cref="WindowFrame"/>).
/// A sheet runs on over a fold (flat glass into a slope) and ends where the glass does, at a right angle, and where the style changes.
/// A hole shot in a window has no new edge (<see cref="Structure.ShatteredCells"/>): the frame goes on as if what stood there still did, the lost
/// block's own length gone, and the hole's sides are bare glass.
/// Glass and frame stay inside the glass's own blocks, and a frame's ends are mitred, on the flat and over a fold alike.
/// </summary>
public static partial class ChunkMesher
{
    /// <summary>A point of a frame's section, metres of a 1 m cell: in from the sheet's edge, back from its face; whether the side from it to the next is drawn, and that side's normals at its two ends (in, out).</summary>
    readonly record struct SectionPoint(NVec2 P, bool Drawn, NVec2 N0, NVec2 N1);

    /// <summary>A frame style's look: how far its glass is set back, and its section, from the front round to the back; the side along the edge itself is never drawn.</summary>
    sealed record Section(float Recess, SectionPoint[] Points);

    static Section Straight(float recess, params (float X, float Y)[] p) =>
        new(recess, p.Select((q, i) =>
        {
            var at = new NVec2(q.X, q.Y);
            if (i + 1 == p.Length) return new SectionPoint(at, false, default, default);
            NVec2 step = new NVec2(p[i + 1].X, p[i + 1].Y) - at, n = NVec2.Normalize(new NVec2(step.Y, step.X));
            return new SectionPoint(at, true, n, n);
        }).ToArray());

    static Section Round(float recess, float lip, float radius, float back)
    {
        const int Steps = 6;
        var list = new List<SectionPoint> { new(default, true, NVec2.UnitY, NVec2.UnitY) };
        NVec2 Out(int i) => new(MathF.Sin(i * MathF.PI / (2 * Steps)), MathF.Cos(i * MathF.PI / (2 * Steps)));
        for (int i = 0; i < Steps; i++)
            list.Add(new(new NVec2(lip + radius * Out(i).X, radius - radius * Out(i).Y), true, Out(i), Out(i + 1)));
        list.Add(new(new NVec2(lip + radius, radius), true, NVec2.UnitX, NVec2.UnitX));
        list.Add(new(new NVec2(lip + radius, back), true, -NVec2.UnitY, -NVec2.UnitY));
        list.Add(new(new NVec2(0f, back), false, default, default));
        return new(recess, list.ToArray());
    }

    /// <summary>By <see cref="WindowFrame"/>. (Normals as (in from the edge, out of the face).)</summary>
    static readonly Section[] Sections =
    {
        Round(0.09f, 0.03f, 0.07f, 0.18f),
        Straight(0.02f, (0f, 0f), (0.045f, 0f), (0.045f, 0.13f), (0f, 0.13f)),
        Straight(0.13f, (0f, 0f), (0.03f, 0f), (0.13f, 0.12f), (0.13f, 0.2f), (0f, 0.2f)),
    };

    /// <summary>A frame's own colour, a dark metal, whatever its glass is painted.</summary>
    public const uint WindowFrameColor = 0x33373d;

    /// <summary>One bare face of a glass block, or a piece of one: its corners in the chunk's cells, its glass that far through, the planes of the part it is a face of.</summary>
    sealed class Pane
    {
        public Int3 Cell;
        public NVec[] P, Normals;
        public NVec N;
        public Dir Slot;
        public WindowFrame Frame;
        public float Thick;
        public (NVec N, float D)[] Planes;
        public bool Own;
        /// <summary>A face of glass shot away: it still says where the frame goes, and is not drawn.</summary>
        public bool Gone;
        /// <summary>A side a hole shot beside it laid bare: drawn, with no frame and no say in one.</summary>
        public bool Bare;
        public float Recess => MathF.Min(Sections[(int)Frame].Recess, Thick * 0.4f);
    }

    /// <summary>A length of a sheet's outer edge: its ends, its pane, and the way in over the pane.</summary>
    sealed record Rim(NVec A, NVec B, Pane Of, NVec In);

    /// <summary>Folds sharper than about 80° end a sheet: a corner of the glass is framed, a slope's fold is not.</summary>
    const float Fold = 0.2f;

    static (int, int, int) Key(NVec p) => ((int)MathF.Round(p.X * 1024f), (int)MathF.Round(p.Y * 1024f), (int)MathF.Round(p.Z * 1024f));

    static bool IsPane(Catalogue cat, in Block b) => !b.IsEmpty && !b.IsFiller && cat.Types[b.Type] is { IsArmor: true, Transparent: true };

    /// <summary>The chunk's window blocks: their glass as sheets, and the frames round them.</summary>
    static void Windows(Structure s, Int3 origin, float size, ChunkMeshData data)
    {
        Catalogue cat = s.Catalogue;
        bool any = false;
        for (int i = 0; i < _glass.Length && !any; i++) any = _glass[i] != 0 && IsPane(cat, _pad[i]);
        if (!any) return;

        // Every bare face in the chunk and one cell round it: all that meets at a corner of the chunk's own glass.
        var panes = new List<Pane>();
        for (int z = -1; z <= S; z++)
            for (int y = -1; y <= S; y++)
                for (int x = -1; x <= S; x++)
                {
                    Block b = _pad[Pad(x, y, z)];
                    if (IsPane(cat, b)) Panes(s, origin, new Int3(x, y, z), b, x >= 0 && y >= 0 && z >= 0 && x < S && y < S && z < S, false, panes);
                    else if (s.ShatteredCells.Count > 0 && b.IsEmpty && s.ShatteredCells.TryGetValue(origin + new Int3(x, y, z), out Shattered was) && was.IsGlass)
                        Panes(s, origin, new Int3(x, y, z), was.Glass, false, true, panes);
                }
        if (!panes.Any(p => p.Own)) return;

        var rims = Rims(panes);
        // By corner and style: where two styles meet, each one's sheet keeps its own depth.
        var corners = new Dictionary<((int, int, int), WindowFrame), List<Pane>>();
        foreach (Pane p in panes)
        {
            if (p.Bare) continue;
            foreach (NVec q in p.P)
            {
                if (!corners.TryGetValue((Key(q), p.Frame), out var at)) corners[(Key(q), p.Frame)] = at = new();
                if (!at.Contains(p)) at.Add(p);
            }
        }
        var set = new Dictionary<((int, int, int), WindowFrame), NVec>();
        Vector3 World(NVec p) => MeshBuffers.ToGodot(origin.ToVector3() + p) * size;

        foreach (Pane p in panes)
        {
            if (!p.Own) continue;
            Block b = _pad[Pad(p.Cell.X, p.Cell.Y, p.Cell.Z)];
            int damage = _damage[Pad(p.Cell.X, p.Cell.Y, p.Cell.Z)];
            FaceLook look = Look(s, b, p.Slot, PartStyle.Body, damage);
            if (damage > 0) look = look with { Base = WithSeed(look.Base, FaceSeed(origin + p.Cell, p.Slot)) };
            var points = new Vector3[p.P.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var corner = (Key(p.P[i]), p.Frame);
                if (!set.TryGetValue(corner, out NVec back)) set[corner] = back = corners.TryGetValue(corner, out var at) ? SetBack(p.P[i], at) : NVec.Zero;
                points[i] = World(p.P[i] + back - (p.Bare ? p.N * 0.004f : NVec.Zero)); // (a bare side just within the end of a frame beside it)
            }
            data.Glass.AddPolygon(points, MeshBuffers.ToGodot(p.N), p.Slot, size, look, p.Normals == null ? default : p.Normals.Select(MeshBuffers.ToGodot).ToArray());
        }

        var ends = new Dictionary<(int, int, int), List<Rim>>();
        foreach (Rim r in rims)
            foreach (NVec q in new[] { r.A, r.B })
            {
                if (!ends.TryGetValue(Key(q), out var at)) ends[Key(q)] = at = new();
                at.Add(r);
            }
        foreach (Rim r in rims)
        {
            if (!r.Of.Own) continue;
            SectionPoint[] section = Fitted(r);
            NVec[] a = End(r, r.A, r.B, section, ends[Key(r.A)], out Pane past), b = End(r, r.B, r.A, section, ends[Key(r.B)], out Pane beyond);
            // The side against the block round the window is out of sight, till that block is shot away.
            bool open = panes.Any(p => p.Bare && p.Cell == r.Of.Cell && NVec.Dot(p.N, r.In) < -0.999f);
            int damage = _damage[Pad(r.Of.Cell.X, r.Of.Cell.Y, r.Of.Cell.Z)];
            var look = new FaceLook(Rgb(WindowFrameColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 1, 0, false, DamageLook.Glass, false));
            for (int k = 0; k < section.Length; k++)
            {
                bool against = !section[k].Drawn;
                if (against && !(open && k == section.Length - 1)) continue;
                int next = (k + 1) % section.Length;
                NVec Way(NVec2 n) => NVec.Normalize(r.In * n.X + r.Of.N * n.Y);
                NVec n0 = against ? -r.In : Way(section[k].N0), n1 = against ? -r.In : Way(section[k].N1), n = NVec.Normalize(n0 + n1);
                NVec[] side = Within(new[] { a[k], b[k], b[next], a[next] }, r.Of, past, beyond);
                if (side == null) continue;
                // Each corner's normal by how far across the side it lies, from the one edge to the other. (The way along is the rim's: a side
                // of its own can come to a point, where the mitres of a thin pane's short edge meet.)
                NVec from = a[k], along = NVec.Normalize(r.B - r.A), over = a[next] - from;
                over -= along * NVec.Dot(over, along);
                float wide = over.LengthSquared();
                Vector3[] sideCorners = side.Select(World).ToArray();
                Vector3[] shade = n0 == n1 || wide < 1e-10f ? null : side.Select(q => MeshBuffers.ToGodot(NVec.Normalize(NVec.Lerp(n0, n1, Math.Clamp(NVec.Dot(q - from, over) / wide, 0f, 1f))))).ToArray();
                data.Opaque.AddPolygon(sideCorners, MeshBuffers.ToGodot(n), SlotOf(n), size, look, shade);
            }
            // Broken off where the next length went with its block: its section shows.
            foreach (var (tip, on, away) in new[] { (a, past, r.A - r.B), (b, beyond, r.B - r.A) })
                if (on is { Gone: true } && tip.Length >= 3 && NVec.Cross(tip[1] - tip[0], tip[^1] - tip[0]) is var flat && flat.LengthSquared() > 1e-10f)
                {
                    NVec n = NVec.Normalize(flat);
                    if (NVec.Dot(n, away) < 0f) n = -n;
                    data.Opaque.AddPolygon(tip.Select(World).ToArray(), MeshBuffers.ToGodot(n), SlotOf(n), size, look);
                }
        }
    }

    static Dir SlotOf(NVec n)
    {
        NVec a = NVec.Abs(n);
        int axis = a.X >= a.Y && a.X >= a.Z ? 0 : a.Y >= a.Z ? 1 : 2;
        return Dirs.All.First(d => d.Axis() == axis && d.Sign() > 0 == Geometry.Get(n, axis) > 0);
    }

    /// <summary>
    /// A glass block's faces that something can be seen through: not those against a block that hides them, and of one against other glass
    /// only what that glass's own face leaves bare, whichever glass block it is.
    /// </summary>
    static void Panes(Structure s, Int3 origin, Int3 cell, in Block b, bool own, bool gone, List<Pane> to)
    {
        Catalogue cat = s.Catalogue;
        ShapeDef shape = cat.Shapes[b.Shape];
        Mat3 turn = Orientations.Matrix(b.Rot);
        NVec at = cell.ToVector3();
        foreach (ShapeDef.Turned q in shape.TurnedTo(b.Rot))
        {
            var pieces = new List<NVec[]> { q.Points };
            var bare = new List<NVec[]>();
            if (q.Boundary is Dir e && s.ShatteredCells.Count > 0 && s.ShatteredCells.TryGetValue(origin + cell + e.Vec(), out Shattered lost))
            {
                // What the lost block hid of this face is the hole's side: bare. The rest is as it was.
                if (!lost.IsGlass) { if ((lost.Hid & 1 << (int)e.Opposite()) != 0) (bare, pieces) = (pieces, bare); }
                else
                {
                    NVec shift = e.Vec().ToVector3();
                    foreach (ShapeDef.Turned o in cat.Shapes[lost.Glass.Shape].TurnedTo(lost.Glass.Rot))
                        if (o.Boundary == e.Opposite()) pieces = pieces.SelectMany(p => Less(p, q.Normal, o.Points.Select(x => x + shift).ToArray())).ToList();
                    bare.Add(q.Points);
                    foreach (NVec[] left in pieces) bare = bare.SelectMany(p => Less(p, q.Normal, left)).ToList();
                }
            }
            else if (q.Boundary is Dir d && s.TryGet(origin + cell + d.Vec(), out Block by))
            {
                if (IsPane(cat, by))
                {
                    NVec shift = d.Vec().ToVector3();
                    foreach (ShapeDef.Turned o in cat.Shapes[by.Shape].TurnedTo(by.Rot))
                        if (o.Boundary == d.Opposite()) pieces = pieces.SelectMany(p => Less(p, q.Normal, o.Points.Select(x => x + shift).ToArray())).ToList();
                }
                else if ((cat.OccludeMask(by) & 1 << (int)d.Opposite()) != 0 && (cat.RimMask(by) == 0 || !GrooveShows(new FarCells(s, origin + cell), d))) continue;
            }
            if (gone) bare.Clear();
            if (pieces.Count == 0 && bare.Count == 0) continue;
            // How far through the glass goes behind this face, and what bounds it there: the part of the shape it is a face of.
            NVec mid = q.Points.Aggregate(NVec.Zero, (sum, p) => sum + p) / q.Points.Length - q.Normal * 1e-3f;
            var planes = Array.Empty<(NVec N, float D)>();
            float thick = 1f, best = float.MaxValue;
            for (int k = 0; k < shape.Parts.Count; k++)
            {
                var turned = shape.Parts[k].Planes.Select(p => (N: turn.Apply(p.N), p.D)).ToArray();
                float outside = turned.Max(p => NVec.Dot(p.N, mid) - p.D);
                if (outside >= best) continue;
                best = outside;
                planes = turned;
                float front = NVec.Dot(q.Normal, q.Points[0]);
                thick = shape.PartsTurnedTo(b.Rot)[k].Max(p => front - NVec.Dot(q.Normal, p));
            }
            foreach (NVec[] piece in pieces.Concat(bare))
                to.Add(new Pane
                {
                    Cell = cell, P = piece.Select(p => p + at).ToArray(), N = q.Normal, Normals = ReferenceEquals(piece, q.Points) ? q.Normals : null,
                    Slot = q.Slot, Frame = b.Frame, Thick = thick, Planes = planes, Own = own, Gone = gone, Bare = bare.Contains(piece),
                });
        }
    }

    /// <summary>What a convex polygon leaves of another in its plane, as convex pieces.</summary>
    static IEnumerable<NVec[]> Less(NVec[] of, NVec normal, NVec[] cut)
    {
        NVec middle = cut.Aggregate(NVec.Zero, (sum, p) => sum + p) / cut.Length;
        var pieces = new List<NVec[]>();
        NVec[] left = of;
        for (int i = 0; i < cut.Length && left != null; i++)
        {
            NVec a = cut[i], n = NVec.Cross(cut[(i + 1) % cut.Length] - a, normal);
            if (n.LengthSquared() < 1e-10f) continue;
            n = NVec.Normalize(n);
            if (NVec.Dot(middle - a, n) > 0f) n = -n; // (outward of the cut)
            if (Half(left, a, n) is { } past) pieces.Add(past);
            left = Half(left, a, -n);
        }
        return pieces; // (what is still left lies in the cut)
    }

    /// <summary>The part of a convex polygon on a line's far side (its normal's), or null when that is nothing.</summary>
    static NVec[] Half(NVec[] p, NVec a, NVec n)
    {
        const float Eps = 1e-4f;
        var kept = new List<NVec>();
        for (int i = 0; i < p.Length; i++)
        {
            NVec q = p[i], r = p[(i + 1) % p.Length];
            float dq = NVec.Dot(q - a, n), dr = NVec.Dot(r - a, n);
            if (dq >= -Eps) kept.Add(q);
            if (dq > Eps && dr < -Eps || dq < -Eps && dr > Eps) kept.Add(q + (r - q) * (dq / (dq - dr)));
        }
        if (kept.Count < 3) return null;
        NVec area = NVec.Zero;
        for (int i = 1; i + 1 < kept.Count; i++) area += NVec.Cross(kept[i] - kept[0], kept[i + 1] - kept[0]);
        return area.Length() < 1e-4f ? null : kept.ToArray();
    }

    /// <summary>The panes' sides with no pane going on from them in the same style, over no more than a <see cref="Fold"/>: whole, or what a shorter neighbour leaves of them.</summary>
    static List<Rim> Rims(List<Pane> panes)
    {
        var whole = new Dictionary<((int, int, int), (int, int, int)), List<Pane>>();
        static ((int, int, int), (int, int, int)) Side(NVec a, NVec b) { var (p, q) = (Key(a), Key(b)); return p.CompareTo(q) < 0 ? (p, q) : (q, p); }
        foreach (Pane p in panes)
            for (int i = 0; i < p.P.Length && !p.Bare; i++)
            {
                var side = Side(p.P[i], p.P[(i + 1) % p.P.Length]);
                if (!whole.TryGetValue(side, out var on)) whole[side] = on = new();
                on.Add(p);
            }
        static bool GoesOn(Pane p, Pane o) => o != p && o.Frame == p.Frame && NVec.Dot(o.N, p.N) >= Fold;
        ILookup<Int3, Pane> by = null;
        var rims = new List<Rim>();
        foreach (Pane p in panes)
        {
            if (p.Bare) continue;
            NVec middle = p.P.Aggregate(NVec.Zero, (sum, q) => sum + q) / p.P.Length;
            for (int i = 0; i < p.P.Length; i++)
            {
                NVec a = p.P[i], b = p.P[(i + 1) % p.P.Length], along = b - a;
                float length = along.Length();
                if (length < 2e-3f) continue;
                if (whole[Side(a, b)].Any(o => GoesOn(p, o))) continue;
                along /= length;
                // Shorter or longer sides along it, of the panes about it: what they cover of it.
                var bare = new List<(float From, float To)> { (0f, length) };
                by ??= panes.ToLookup(q => q.Cell);
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                            foreach (Pane o in by[p.Cell + new Int3(x, y, z)])
                            {
                                if (o.Bare || !GoesOn(p, o)) continue;
                                for (int j = 0; j < o.P.Length; j++)
                                {
                                    NVec c = o.P[j] - a, e = o.P[(j + 1) % o.P.Length] - a;
                                    float tc = NVec.Dot(c, along), te = NVec.Dot(e, along);
                                    if ((c - along * tc).LengthSquared() > 1e-6f || (e - along * te).LengthSquared() > 1e-6f) continue;
                                    float lo = MathF.Min(tc, te), hi = MathF.Max(tc, te);
                                    bare = bare.SelectMany(r => new[] { (r.From, MathF.Min(r.To, lo)), (MathF.Max(r.From, hi), r.To) }).Where(r => r.Item2 - r.Item1 > 2e-3f).ToList();
                                }
                            }
                if (bare.Count == 0) continue;
                NVec into = NVec.Normalize(NVec.Cross(p.N, along));
                if (NVec.Dot(into, middle - a) < 0f) into = -into;
                foreach (var (from, to) in bare) rims.Add(new Rim(a + along * from, a + along * to, p, into));
            }
        }
        return rims;
    }

    /// <summary>How far a corner of the glass is set back: off every sheet that meets there by that sheet's own recess, so a fold stays shut.</summary>
    static NVec SetBack(NVec corner, List<Pane> at)
    {
        var planes = new List<(NVec N, float R)>();
        foreach (Pane p in at)
        {
            int k = planes.FindIndex(q => NVec.Dot(q.N, p.N) > 0.999f);
            if (k >= 0) planes[k] = (planes[k].N, MathF.Min(planes[k].R, p.Recess));
            else if (!planes.Any(q => NVec.Dot(q.N, p.N) < -0.999f)) planes.Add((p.N, p.Recess));
        }
        if (planes.Count == 1) return -planes[0].N * planes[0].R;
        // Onto each plane in turn, to where they all meet; where the glass is too thin there for them all, set back by less, down to none.
        for (float share = 1f; share > 0.05f; share *= 0.5f)
        {
            NVec x = NVec.Zero;
            for (int i = 0; i < 60; i++)
                foreach (var (n, r) in planes) x -= n * (NVec.Dot(x, n) + r * share);
            if (x.Length() < 0.35f && planes.All(q => MathF.Abs(NVec.Dot(x, q.N) + q.R * share) < 1e-3f) && at.Any(p => Inside(corner + x, p))) return x;
        }
        return NVec.Zero;
    }

    /// <summary>A rim's frame section as it fits its glass: cut to the part it frames, and to half its depth, where the frame on the other face takes over. A side the cut makes is never drawn.</summary>
    static SectionPoint[] Fitted(Rim r)
    {
        SectionPoint[] section = Sections[(int)r.Of.Frame].Points;
        NVec at = (r.A + r.B) * 0.5f - r.Of.Cell.ToVector3(), n = r.Of.N;
        foreach (var (pn, pd) in r.Of.Planes)
        {
            float a = NVec.Dot(pn, r.In), b = -NVec.Dot(pn, n), c = pd - NVec.Dot(pn, at);
            if (b > 0.999f) c *= 0.5f;
            if (section.All(q => a * q.P.X + b * q.P.Y <= c + 1e-4f)) continue;
            var cut = new List<SectionPoint>();
            for (int i = 0; i < section.Length; i++)
            {
                SectionPoint p = section[i], q = section[(i + 1) % section.Length];
                float dp = c - a * p.P.X - b * p.P.Y, dq = c - a * q.P.X - b * q.P.Y;
                if (dp >= -1e-5f && dq >= -1e-5f) { cut.Add(p); continue; }
                if (dp < -1e-5f && dq < -1e-5f) continue;
                float t = dp / (dp - dq);
                var on = new SectionPoint(NVec2.Lerp(p.P, q.P, t), p.Drawn, NVec2.Lerp(p.N0, p.N1, t), p.N1);
                if (dp >= -1e-5f) { cut.Add(p with { N1 = on.N0 }); cut.Add(new(on.P, false, default, default)); }
                else cut.Add(on);
            }
            section = cut.ToArray();
            if (section.Length < 3) return Array.Empty<SectionPoint>();
        }
        return section;
    }

    /// <summary>Whether a point lies in the glass a pane is a face of.</summary>
    static bool Inside(NVec p, Pane of) => of != null && of.Planes.All(q => NVec.Dot(q.N, p - of.Cell.ToVector3()) <= q.D + 1e-4f);

    /// <summary>
    /// A side of a frame cut to the glass it frames, so none of it stands out of its block where the glass thins (a slope's toe); but it
    /// runs on into the glass its rim goes on to. Null when nothing of it is left.
    /// </summary>
    static NVec[] Within(NVec[] side, Pane own, Pane past, Pane beyond)
    {
        const float Eps = 1e-4f;
        NVec at = own.Cell.ToVector3();
        foreach (var (n, d) in own.Planes)
        {
            if (side.All(p => NVec.Dot(n, p - at) <= d + Eps || Inside(p, past) || Inside(p, beyond))) continue;
            side = Half(side, at + n * d, -n);
            if (side == null) return null;
        }
        return side;
    }

    /// <summary>A frame's section at one end of its rim, mitred to the rim that goes on from there: on the same face if one does, else over the fold.</summary>
    static NVec[] End(Rim r, NVec at, NVec other, SectionPoint[] section, List<Rim> here, out Pane on)
    {
        float length = (other - at).Length();
        NVec t = (other - at) / length, m = t;
        Rim next = null;
        foreach (Rim o in here)
            if (o != r && o.Of.Frame == r.Of.Frame && (next == null || Better(o, next))) next = o;
        bool Better(Rim o, Rim p) => NVec.Dot(o.Of.N, r.Of.N) is var a && NVec.Dot(p.Of.N, r.Of.N) is var b && (a > b + 1e-3f || a > b - 1e-3f && o.Of == r.Of && p.Of != r.Of);
        if (next != null && !(NVec.Dot(next.Of.N, r.Of.N) > 0.999f && NVec.Dot(next.In, r.In) > 0.999f))
        {
            NVec way = NVec.Normalize((Key(next.A) == Key(at) ? next.B : next.A) - at);
            if ((t - way).LengthSquared() > 1e-4f) m = NVec.Normalize(t - way);
        }
        on = next?.Of;
        float mt = NVec.Dot(m, t);
        return section.Select(q =>
        {
            NVec o = r.In * q.P.X - r.Of.N * q.P.Y;
            float along = MathF.Abs(mt) < 1e-3f ? 0f : -NVec.Dot(m, o) / mt;
            return at + o + t * Math.Clamp(along, -0.35f, length * 0.5f);
        }).ToArray();
    }
}
