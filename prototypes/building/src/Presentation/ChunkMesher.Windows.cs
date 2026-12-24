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
        /// <summary>How far through the glass goes under the middle of the face: a wedge's thin end has next to nothing under it, however deep its far side is.</summary>
        public float Under;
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

    /// <summary>
    /// Glass thinner than this holds no frame, whether it is so under a face's middle or the face itself is no wider: a cove's glass runs out to a sliver
    /// where it meets what it stands on, and a frame squeezed into that lay all but flat on the floor and flickered with it.
    /// </summary>
    const float Holds = 0.02f;

    /// <summary>How wide a pane is where it is narrowest: over all its sides, the least its furthest corner stands off one.</summary>
    static float Narrow(Pane p)
    {
        float least = float.MaxValue;
        for (int i = 0; i < p.P.Length; i++)
        {
            NVec a = p.P[i], along = p.P[(i + 1) % p.P.Length] - a;
            float length = along.Length(), far = 0f;
            if (length < 2e-3f) continue;
            foreach (NVec q in p.P) far = MathF.Max(far, NVec.Cross(q - a, along).Length() / length);
            least = MathF.Min(least, far);
        }
        return least;
    }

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
        var behind = new Dictionary<(ShapeDef, int), Depth[]>();
        for (int z = -1; z <= S; z++)
            for (int y = -1; y <= S; y++)
                for (int x = -1; x <= S; x++)
                {
                    Block b = _pad[Pad(x, y, z)];
                    if (IsPane(cat, b)) Panes(s, origin, new Int3(x, y, z), b, x >= 0 && y >= 0 && z >= 0 && x < S && y < S && z < S, false, behind, panes);
                    else if (s.ShatteredCells.Count > 0 && b.IsEmpty && s.ShatteredCells.TryGetValue(origin + new Int3(x, y, z), out Shattered was) && was.IsGlass)
                        Panes(s, origin, new Int3(x, y, z), was.Glass, false, true, behind, panes);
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

        // Whether a frame's side along the glass's edge lies against a block that hides it. (Its own block's glass, another's or the open: it shows.)
        bool Walled(Rim r)
        {
            NVec on = (r.A + r.B) * 0.5f - r.In * 0.01f - r.Of.N * 0.01f;
            Int3 off = new Int3((int)MathF.Round(on.X), (int)MathF.Round(on.Y), (int)MathF.Round(on.Z)) - r.Of.Cell;
            foreach (Dir d in Dirs.All)
                if (d.Vec() == off)
                {
                    Block by = _pad[Pad(r.Of.Cell.X + off.X, r.Of.Cell.Y + off.Y, r.Of.Cell.Z + off.Z)];
                    return !by.IsEmpty && !IsPane(cat, by) && (cat.OccludeMask(by) & 1 << (int)d.Opposite()) != 0;
                }
            return false;
        }

        var ends = new Dictionary<(int, int, int), List<Rim>>();
        foreach (Rim r in rims)
            foreach (NVec q in new[] { r.A, r.B })
            {
                if (!ends.TryGetValue(Key(q), out var at)) ends[Key(q)] = at = new();
                at.Add(r);
            }
        ILookup<Int3, Rim> about = rims.ToLookup(r => r.Of.Cell);
        ILookup<((int, int, int), Int3), Pane> faces = panes.Where(p => !p.Gone && !p.Bare).ToLookup(p => (Key(p.N), p.Cell));
        var overs = new Dictionary<Rim, List<Rim>>(ReferenceEqualityComparer.Instance);
        // The rims of other faces along the same edge: what this one's frame meets there.
        List<Rim> Over(Rim r)
        {
            if (overs.TryGetValue(r, out List<Rim> found)) return found;
            overs[r] = found = new();
            for (int end = 0; end < 2; end++)
                foreach (Rim o in ends[Key(end == 0 ? r.A : r.B)])
                    if (NVec.Dot(o.Of.N, r.Of.N) < 0.999f && Beside(r, o, NVec.Zero)) found.Add(o);
            return found;
        }
        // The glass across an inner corner, where a sheet's edge turns back round a hole or a notch: the two lengths' mitres meet over it.
        Pane Across(Rim r, NVec at, Pane to)
        {
            if (to == null || to.Cell == r.Of.Cell) return null;
            NVec from = at + r.In * 0.01f + NVec.Normalize(at - (r.A + r.B) * 0.5f) * 0.01f - r.Of.N * 0.001f;
            // (only the cells it can lie in, in the panes' own order)
            const float Near = 0.52f;
            var way = Key(r.Of.N);
            for (int z = (int)MathF.Ceiling(from.Z - Near); z <= from.Z + Near; z++)
                for (int y = (int)MathF.Ceiling(from.Y - Near); y <= from.Y + Near; y++)
                    for (int x = (int)MathF.Ceiling(from.X - Near); x <= from.X + Near; x++)
                    {
                        var cell = new Int3(x, y, z);
                        if (cell == r.Of.Cell || cell == to.Cell) continue;
                        foreach (Pane p in faces[(way, cell)]) if (p.Frame == r.Of.Frame && Inside(from, p)) return p;
                    }
            return null;
        }
        // The face round the edge a rim runs along, where that is framed too.
        NVec? Round(Rim r) => Over(r) is { Count: > 0 } over ? over[0].Of.N : null;
        // Each length of a frame is a solid, closed all round, so none can be seen into. What two of them meet in exactly is drawn by neither.
        var lengths = new List<(Rim R, SectionPoint[] Section, NVec[] A, NVec[] B, bool Open, List<FrameSide> Sides, (int, int, int, int)[] Outlines)>();
        var meets = new Dictionary<(int, int, int, int), List<NVec>>();
        // The way a side faces, out of its own frame.
        static NVec Facing(FrameSide side) { NVec n = Area(side.P); return n.LengthSquared() < 1e-14f ? side.Out : NVec.Normalize(NVec.Dot(n, side.Out) < 0f ? -n : n); }
        foreach (Rim r in rims)
        {
            // (one of the next chunk's too, where this chunk's meets it)
            if (r.Of.Gone || !r.Of.Own && !ends[Key(r.A)].Concat(ends[Key(r.B)]).Any(o => o.Of.Own)) continue;
            List<Rim> over = Over(r);
            SectionPoint[] section = Fitted(r, about[r.Of.Cell], over, faces[(Key(-r.Of.N), r.Of.Cell)]);
            if (section.Length < 3) continue;
            var (a, b) = Ends(r, section, ends, Round, out Pane past, out Pane beyond);
            bool open = r.Of.Own && !Walled(r);
            var hosts = new List<Pane>(4);
            void Host(Pane p) { if (p != null && p != r.Of && !hosts.Contains(p)) hosts.Add(p); }
            Host(past);
            Host(beyond);
            Host(Across(r, r.A, past));
            Host(Across(r, r.B, beyond));
            List<FrameSide> sides = Within(Stick(r, section, a, b), r.Of, hosts);
            var outlines = new (int, int, int, int)[sides.Count];
            lengths.Add((r, section, a, b, open, sides, outlines));
            for (int i = 0; i < sides.Count; i++)
                if (sides[i].Meets)
                {
                    if (!meets.TryGetValue(outlines[i] = Outline(sides[i].P), out var all)) meets[outlines[i]] = all = new();
                    all.Add(Facing(sides[i]));
                }
        }
        // Another length's side against this one.
        bool Met(FrameSide side, (int, int, int, int) outline)
        {
            NVec facing = Facing(side);
            foreach (NVec o in meets[outline]) if (NVec.Dot(o, facing) < -0.9f) return true;
            return false;
        }
        foreach (var (r, section, a, b, open, sides, outlines) in lengths)
        {
            if (!r.Of.Own) continue;
            int damage = _damage[Pad(r.Of.Cell.X, r.Of.Cell.Y, r.Of.Cell.Z)];
            var look = new FaceLook(Rgb(WindowFrameColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 1, 0, false, DamageLook.Glass, false));
            for (int at = 0; at < sides.Count; at++)
            {
                FrameSide side = sides[at];
                if (side.Outer && !open || side.Meets && Met(side, outlines[at])) continue;
                if (side.K >= 0 && section[side.K].Drawn)
                {
                    int k = side.K, next = (k + 1) % section.Length;
                    NVec Way(NVec2 n) => NVec.Normalize(r.In * n.X + r.Of.N * n.Y);
                    NVec n0 = Way(section[k].N0), n1 = Way(section[k].N1), n = NVec.Normalize(n0 + n1);
                    // Each corner's normal by how far across the side it lies, from the one edge to the other. (The way along is the rim's: a side
                    // of its own can come to a point, where the mitres of a thin pane's short edge meet.)
                    NVec from = a[k], along = NVec.Normalize(r.B - r.A), across = a[next] - from;
                    across -= along * NVec.Dot(across, along);
                    float wide = across.LengthSquared();
                    Vector3[] shade = n0 == n1 || wide < 1e-10f ? null : side.P.Select(q => MeshBuffers.ToGodot(NVec.Normalize(NVec.Lerp(n0, n1, Math.Clamp(NVec.Dot(q - from, across) / wide, 0f, 1f))))).ToArray();
                    data.Opaque.AddPolygon(side.P.Select(World).ToArray(), MeshBuffers.ToGodot(n), SlotOf(n), size, look, shade);
                    continue;
                }
                NVec whole = Area(side.P);
                if (whole.LengthSquared() < 1e-12f) continue;
                whole = NVec.Normalize(whole);
                if (side.P.All(q => MathF.Abs(NVec.Dot(q - side.P[0], whole)) < 1e-4f))
                {
                    NVec n = NVec.Dot(whole, side.Out) < 0f ? -whole : whole;
                    data.Opaque.AddPolygon(side.P.Select(World).ToArray(), MeshBuffers.ToGodot(n), SlotOf(n), size, look);
                    continue;
                }
                for (int i = 1; i + 1 < side.P.Length; i++)
                {
                    NVec[] tri = { side.P[0], side.P[i], side.P[i + 1] };
                    NVec n = Area(tri);
                    if (n.LengthSquared() < 1e-14f) continue;
                    n = NVec.Normalize(n);
                    if (NVec.Dot(n, side.Out) < 0f) n = -n;
                    data.Opaque.AddPolygon(tri.Select(World).ToArray(), MeshBuffers.ToGodot(n), SlotOf(n), size, look);
                }
            }
        }
    }

    /// <summary>
    /// One side of a length of frame: the section's side <paramref name="K"/> it is (-1: an end, or where the glass cuts it off) and which way is out of the
    /// frame there. <paramref name="Meets"/>: another length may meet it in the same side; <paramref name="Outer"/>: it lies along the glass's edge.
    /// </summary>
    sealed record FrameSide(NVec[] P, int K, NVec Out, bool Meets, bool Outer);

    static NVec Area(NVec[] p)
    {
        NVec area = NVec.Zero;
        for (int i = 1; i + 1 < p.Length; i++) area += NVec.Cross(p[i] - p[0], p[i + 1] - p[0]);
        return area;
    }

    /// <summary>What two sides that are one have the same: their corners, in any order.</summary>
    static (int, int, int, int) Outline(NVec[] p)
    {
        int x = 0, y = 0, z = 0, count = 0;
        for (int i = 0; i < p.Length; i++)
        {
            var (kx, ky, kz) = Key(p[i]);
            bool again = false;
            for (int j = 0; j < i && !again; j++) again = Key(p[j]) == (kx, ky, kz);
            if (again) continue;
            (x, y, z) = (x + kx * (ky + 977), y + ky * (kz + 1009), z + kz * (kx + 1013) + kx);
            count++;
        }
        return (x, y, z, count);
    }

    /// <summary>A length of frame from one end's section to the other's, closed.</summary>
    static List<FrameSide> Stick(Rim r, SectionPoint[] section, NVec[] a, NVec[] b)
    {
        var sides = new List<FrameSide>();
        NVec t = NVec.Normalize(r.B - r.A);
        NVec2 middle = section.Aggregate(NVec2.Zero, (sum, q) => sum + q.P) / section.Length;
        for (int k = 0; k < section.Length; k++)
        {
            int next = (k + 1) % section.Length;
            NVec2 p = section[k].P, q = section[next].P, off = (p + q) * 0.5f - middle, along = q - p;
            if (along.LengthSquared() < 1e-10f) continue;
            NVec2 n = new(along.Y, -along.X);
            if (NVec2.Dot(n, off) < 0f) n = -n;
            sides.Add(new(new[] { a[k], b[k], b[next], a[next] }, k, r.In * n.X - r.Of.N * n.Y, !section[k].Drawn, !section[k].Drawn && MathF.Abs(p.X) < 1e-4f && MathF.Abs(q.X) < 1e-4f));
        }
        sides.Add(new(a, -1, -t, true, false));
        sides.Add(new(b, -1, t, true, false));
        return sides;
    }

    static Dir SlotOf(NVec n)
    {
        NVec a = NVec.Abs(n);
        int axis = a.X >= a.Y && a.X >= a.Z ? 0 : a.Y >= a.Z ? 1 : 2;
        return Dirs.All.First(d => d.Axis() == axis && d.Sign() > 0 == Geometry.Get(n, axis) > 0);
    }

    /// <summary>What a face of a glass shape has behind it: how far through it goes, how far under the face's middle, and what bounds it there.</summary>
    readonly record struct Depth(float Thick, float Under, (NVec N, float D)[] Planes);

    /// <summary>How far through the glass goes behind a face, and what bounds it there: the part of the shape it is a face of.</summary>
    static Depth Behind(ShapeDef shape, int rot, ShapeDef.Turned q)
    {
        Mat3 turn = Orientations.Matrix(rot);
        NVec mid = q.Points.Aggregate(NVec.Zero, (sum, p) => sum + p) / q.Points.Length - q.Normal * 1e-3f;
        var planes = Array.Empty<(NVec N, float D)>();
        float thick = 1f, under = 1f, best = float.MaxValue;
        for (int k = 0; k < shape.Parts.Count; k++)
        {
            var turned = shape.Parts[k].Planes.Select(p => (N: turn.Apply(p.N), p.D)).ToArray();
            float outside = turned.Max(p => NVec.Dot(p.N, mid) - p.D);
            if (outside >= best) continue;
            best = outside;
            planes = turned;
            float front = NVec.Dot(q.Normal, q.Points[0]);
            thick = shape.PartsTurnedTo(rot)[k].Max(p => front - NVec.Dot(q.Normal, p));
            under = turned.Where(p => NVec.Dot(p.N, q.Normal) < -1e-3f).Select(p => (NVec.Dot(p.N, mid) - p.D) / NVec.Dot(p.N, q.Normal)).DefaultIfEmpty(1f).Min();
        }
        return new(thick, under, planes);
    }

    /// <summary>
    /// A glass block's faces that something can be seen through: not those against a block that hides them, and of one against other glass
    /// only what that glass's own face leaves bare, whichever glass block it is.
    /// </summary>
    static void Panes(Structure s, Int3 origin, Int3 cell, in Block b, bool own, bool gone, Dictionary<(ShapeDef, int), Depth[]> behind, List<Pane> to)
    {
        Catalogue cat = s.Catalogue;
        ShapeDef shape = cat.Shapes[b.Shape];
        int rot = b.Rot;
        NVec at = cell.ToVector3();
        var turnedTo = shape.TurnedTo(rot);
        if (!behind.TryGetValue((shape, rot), out Depth[] depths)) behind[(shape, rot)] = depths = turnedTo.Select(q => Behind(shape, rot, q)).ToArray();
        int face = -1;
        foreach (ShapeDef.Turned q in turnedTo)
        {
            face++;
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
            foreach (NVec[] piece in pieces.Concat(bare))
                to.Add(new Pane
                {
                    Cell = cell, P = piece.Select(p => p + at).ToArray(), N = q.Normal, Normals = ReferenceEquals(piece, q.Points) ? q.Normals : null,
                    Slot = q.Slot, Frame = b.Frame, Thick = depths[face].Thick, Under = depths[face].Under, Planes = depths[face].Planes, Own = own, Gone = gone, Bare = bare.Contains(piece),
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
            if (p.Bare || p.Under < Holds || Narrow(p) < Holds) continue;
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

    /// <summary>Whether a rim runs along where another lies, moved so far across the block.</summary>
    static bool Beside(Rim r, Rim o, NVec by)
    {
        NVec along = NVec.Normalize(r.B - r.A), off = o.A - r.A - by, to = o.B - r.A - by;
        float from = NVec.Dot(off, along), till = NVec.Dot(to, along);
        return (off - along * from).LengthSquared() < 1e-6f && (to - along * till).LengthSquared() < 1e-6f
            && MathF.Min(MathF.Max(from, till), (r.B - r.A).Length()) - MathF.Max(MathF.Min(from, till), 0f) > 1e-3f;
    }

    /// <summary>
    /// A rim's frame section as it fits its glass (<paramref name="about"/>: the rims of its block; <paramref name="over"/>: those of other faces
    /// along its own edge). Where another frame comes from the other way the two meet halfway: the one round the edge on the plane between the two
    /// faces, the one on the far side of a thin pane at half its depth, the one along the other side of a narrow face at half its width; a side
    /// such a cut makes is never drawn. Where the glass ends with no frame there, the frame is cut off at it, and that side shows; and where that end is
    /// more of the sheet (<paramref name="behind"/>: the faces looking the other way), it stops at the glass there, set back as that is, not out on its face.
    /// </summary>
    static SectionPoint[] Fitted(Rim r, IEnumerable<Rim> about, List<Rim> over, IEnumerable<Pane> behind)
    {
        SectionPoint[] section = Sections[(int)r.Of.Frame].Points;
        NVec at = (r.A + r.B) * 0.5f - r.Of.Cell.ToVector3(), n = r.Of.N;
        // The planes its frame stays behind, as how far in (A) and back (B) along them comes to at most C; whether the side one makes shows.
        var limits = new List<(float A, float B, float C, bool Shows)>();
        foreach (Rim o in over)
        {
            float x = NVec.Dot(o.In, r.In), y = -NVec.Dot(o.In, n);
            if (y < 1e-3f) continue;
            float half = MathF.Atan2(y, x) * 0.5f;
            limits.Add((-MathF.Sin(half), MathF.Cos(half), 0f, false));
        }
        foreach (var (pn, pd) in r.Of.Planes)
        {
            float a = NVec.Dot(pn, r.In), b = -NVec.Dot(pn, n), c = pd - NVec.Dot(pn, at);
            bool met = b > 0.999f && about.Any(o => NVec.Dot(o.Of.N, n) < -0.999f && Beside(r, o, c * -n))
                || a > 0.999f && about.Any(o => NVec.Dot(o.In, r.In) < -0.999f && NVec.Dot(o.Of.N, n) > 0.999f && Beside(r, o, c * r.In));
            if (!met && b > 0.999f && behind.FirstOrDefault(p => p.Cell == r.Of.Cell && Covers(p, r.Of.Cell.ToVector3() + at + r.In * 0.01f - n * c)) is { } far) c -= far.Recess;
            limits.Add((a, b, met ? c * 0.5f : c, !met));
        }
        foreach (var (a, b, c, shows) in limits)
        {
            if (section.All(q => a * q.P.X + b * q.P.Y <= c + 1e-4f)) continue;
            NVec2 off = shows && a * a + b * b > 1e-4f ? NVec2.Normalize(new NVec2(a, -b)) : default;
            var cut = new List<SectionPoint>();
            for (int i = 0; i < section.Length; i++)
            {
                SectionPoint p = section[i], q = section[(i + 1) % section.Length];
                float dp = c - a * p.P.X - b * p.P.Y, dq = c - a * q.P.X - b * q.P.Y;
                if (dp >= -1e-5f && dq >= -1e-5f) { cut.Add(p); continue; }
                if (dp < -1e-5f && dq < -1e-5f) continue;
                float t = dp / (dp - dq);
                var on = new SectionPoint(NVec2.Lerp(p.P, q.P, t), p.Drawn, NVec2.Lerp(p.N0, p.N1, t), p.N1);
                if (dp >= -1e-5f) { cut.Add(p with { N1 = on.N0 }); cut.Add(new(on.P, shows, off, off)); }
                else cut.Add(on);
            }
            section = cut.ToArray();
            if (section.Length < 3) return Array.Empty<SectionPoint>();
        }
        return section;
    }

    /// <summary>Whether a point lies on a pane's face.</summary>
    static bool Covers(Pane p, NVec at)
    {
        if (MathF.Abs(NVec.Dot(p.N, at - p.P[0])) > 1e-3f) return false;
        NVec middle = p.P.Aggregate(NVec.Zero, (sum, q) => sum + q) / p.P.Length;
        for (int i = 0; i < p.P.Length; i++)
        {
            NVec q = p.P[i], off = NVec.Cross(p.P[(i + 1) % p.P.Length] - q, p.N);
            if (NVec.Dot(at - q, off) * NVec.Dot(middle - q, off) < -1e-7f) return false;
        }
        return true;
    }

    /// <summary>Whether a point lies in the glass a pane is a face of.</summary>
    static bool Inside(NVec p, Pane of)
    {
        if (of == null) return false;
        p -= of.Cell.ToVector3();
        foreach (var (n, d) in of.Planes) if (!(NVec.Dot(n, p) <= d + 1e-4f)) return false;
        return true;
    }

    /// <summary>
    /// A length of frame cut to the glass it frames, so none of it stands out of its block where the glass thins (a slope's toe); but it
    /// runs on into the glass it goes on to at its ends (<paramref name="hosts"/>), as far as that glass goes. What is left is closed again where it was cut.
    /// </summary>
    static List<FrameSide> Within(List<FrameSide> solid, Pane own, List<Pane> hosts)
    {
        const float Eps = 1e-4f;
        NVec at = own.Cell.ToVector3();
        var on = new List<FrameSide>();
        foreach (var (n, d) in own.Planes)
        {
            if (!Out(solid, at, n, d + Eps, hosts)) continue;
            foreach (Pane host in hosts)
            {
                if (host.Cell == own.Cell && ReferenceEquals(host.Planes, own.Planes)) continue;
                List<FrameSide> over = Sliced(solid, at + n * d, -n);
                foreach (var (m, e) in host.Planes) over = Sliced(over, host.Cell.ToVector3() + m * e, m);
                on.AddRange(over);
            }
            solid = Sliced(solid, at + n * d, n);
        }
        solid.AddRange(on);
        return solid;
    }

    /// <summary>Is a point of it past a plane, and in none of these panes' glass?</summary>
    static bool Out(List<FrameSide> solid, NVec at, NVec n, float d, List<Pane> hosts)
    {
        foreach (FrameSide s in solid)
            foreach (NVec p in s.P)
            {
                if (NVec.Dot(n, p - at) <= d) continue;
                bool held = false;
                foreach (Pane h in hosts) if (held = Inside(p, h)) break;
                if (!held) return true;
            }
        return false;
    }

    /// <summary>A solid's part behind a plane, closed where the plane cuts it.</summary>
    static List<FrameSide> Sliced(List<FrameSide> solid, NVec on, NVec n)
    {
        const float Eps = 1e-4f;
        if (!Out(solid, on, n, Eps, new())) return solid;
        var left = new List<FrameSide>(solid.Count + 1);
        // All that lies in the plane, sorted along it, then across.
        NVec u = NVec.Normalize(NVec.Cross(n, MathF.Abs(n.Y) < 0.9f ? NVec.UnitY : NVec.UnitX)), v = NVec.Cross(n, u);
        var flat = new List<NVec>();
        bool behind = false;
        var kept = new List<NVec>(8);
        foreach (FrameSide s in solid)
        {
            kept.Clear();
            for (int i = 0; i < s.P.Length; i++)
            {
                NVec q = s.P[i], r = s.P[(i + 1) % s.P.Length];
                float dq = NVec.Dot(q - on, n), dr = NVec.Dot(r - on, n);
                if (dq <= Eps) kept.Add(q);
                if (dq > Eps && dr < -Eps || dq < -Eps && dr > Eps) kept.Add(q + (r - q) * (dq / (dq - dr)));
            }
            if (kept.Count == 0) continue;
            NVec[] part = kept.ToArray();
            bool whole = part.Length >= 3 && Area(part).LengthSquared() > 1e-12f;
            foreach (NVec p in part)
                if (!(MathF.Abs(NVec.Dot(p - on, n)) <= Eps)) behind |= whole;
                else
                {
                    float x = NVec.Dot(p, u), y = NVec.Dot(p, v);
                    int to = flat.Count;
                    while (to > 0 && NVec.Dot(flat[to - 1], u) is var before && (before > x || before == x && NVec.Dot(flat[to - 1], v) > y)) to--;
                    flat.Insert(to, p);
                }
            if (whole) left.Add(s with { P = part });
        }
        if (!behind) return new();
        // Their outline, in order round it.
        float Turn(NVec o, NVec p, NVec q) => NVec.Dot(p - o, u) * NVec.Dot(q - o, v) - NVec.Dot(p - o, v) * NVec.Dot(q - o, u);
        var round = new List<NVec>();
        foreach (bool back in new[] { false, true })
        {
            int first = round.Count;
            for (int i = 0; i < flat.Count; i++)
            {
                NVec p = flat[back ? flat.Count - 1 - i : i];
                while (round.Count >= first + 2 && Turn(round[^2], round[^1], p) <= 1e-9f) round.RemoveAt(round.Count - 1);
                round.Add(p);
            }
            if (round.Count > 0) round.RemoveAt(round.Count - 1);
        }
        NVec[] closed = round.ToArray();
        if (closed.Length >= 3 && Area(closed).LengthSquared() > 1e-12f) left.Add(new(closed, -1, n, true, false));
        return left;
    }

    /// <summary>
    /// A frame's section at both ends of its rim, each mitred to the rim that goes on from there. Where the two mitres of a short rim meet before
    /// its frame is as wide as it goes, the rest of it comes to a line there, and the frames either side of it meet each other.
    /// </summary>
    static (NVec[] A, NVec[] B) Ends(Rim r, SectionPoint[] section, Dictionary<(int, int, int), List<Rim>> ends, Func<Rim, NVec?> round, out Pane past, out Pane beyond)
    {
        NVec t = r.B - r.A;
        float length = t.Length();
        t /= length;
        NVec2 a = Mitre(r, r.A, t, ends[Key(r.A)], round, out past), b = Mitre(r, r.B, -t, ends[Key(r.B)], round, out beyond);
        var from = new NVec[section.Length];
        var to = new NVec[section.Length];
        for (int k = 0; k < section.Length; k++)
        {
            NVec2 q = section[k].P;
            float i = MathF.Max(NVec2.Dot(a, q), -0.35f), j = MathF.Max(NVec2.Dot(b, q), -0.35f);
            if (i + j > length) (i, j) = i > 0f && j > 0f ? (length * i / (i + j), length * j / (i + j)) : i > 0f ? (length - j, j) : (i, length - i);
            NVec o = r.In * q.X - r.Of.N * q.Y;
            (from[k], to[k]) = (r.A + o + t * i, r.B + o - t * j);
        }
        return (from, to);
    }

    /// <summary>How much further along its rim a frame's end lies for each metre in and back, mitred to the rim that goes on from there: on the same face if one does, else over the fold.</summary>
    static NVec2 Mitre(Rim r, NVec at, NVec t, List<Rim> here, Func<Rim, NVec?> round, out Pane on)
    {
        NVec m = t;
        Rim next = null;
        foreach (Rim o in here)
            if (o != r && o.Of.Frame == r.Of.Frame && (next == null || Better(o, next))) next = o;
        bool Better(Rim o, Rim p) => NVec.Dot(o.Of.N, r.Of.N) is var a && NVec.Dot(p.Of.N, r.Of.N) is var b && (a > b + 1e-3f || a > b - 1e-3f && o.Of == r.Of && p.Of != r.Of);
        if (next != null && !(NVec.Dot(next.Of.N, r.Of.N) > 0.999f && NVec.Dot(next.In, r.In) > 0.999f))
        {
            NVec way = NVec.Normalize((Key(next.A) == Key(at) ? next.B : next.A) - at);
            if ((t - way).LengthSquared() > 1e-4f) m = NVec.Normalize(t - way);
            // Where three faces meet, the joint goes in along the line as far from each of the three: there it meets the joints of the other two.
            if (NVec.Dot(next.Of.N, r.Of.N) > 0.999f && round(r) is NVec g && round(next) is NVec h)
            {
                NVec f = r.Of.N, middle = t + way, inward = NVec.Cross(g, h) + NVec.Cross(h, f) + NVec.Cross(f, g);
                NVec joint = NVec.Cross(middle, inward);
                if (MathF.Abs(NVec.Dot(f, NVec.Cross(g, h))) > 0.02f && joint.LengthSquared() > 1e-4f)
                {
                    joint = NVec.Normalize(joint);
                    if (MathF.Abs(NVec.Dot(joint, t)) > 0.1f) m = joint;
                }
            }
        }
        on = next?.Of;
        float mt = NVec.Dot(m, t);
        return MathF.Abs(mt) < 1e-3f ? NVec2.Zero : new NVec2(-NVec.Dot(m, r.In), NVec.Dot(m, r.Of.N)) / mt;
    }
}
