using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using GalHack.Structures;
using NVec = System.Numerics.Vector3;

namespace GalHack.Structures.Presentation;

/// <summary>
/// The covering on a plated wall (<see cref="Lining"/>), drawn as part of the wall's own mesh: each sheet stands 3 cm out of the face with a cut
/// edge, over a dark ground that shows in the joints. A heavy one has a raised rim and a bolt in each corner. What a side of a sheet does is
/// asked of the cells beside it (<see cref="Side"/>), across chunks too, so a sheet ends where its wall does: at a door, a window, a rib, a
/// corner or a hole. It keeps its face's paint, stencil and scuffs. A floor's steel plates lie nearly flush, and so does carpet, one sheet with no
/// joint however far it goes, its pile drawn by the shader (<see cref="BlockMaterials.Pile"/>).
/// </summary>
public static partial class ChunkMesher
{
    const float BoltIn = 0.07f, BoltRadius = 0.02f, BoltOut = 0.006f;

    /// <summary>
    /// A sheet's build, in cells: how far it stands out, half its joint, how far it ends from a covered wall that meets it, its cut edge, its rim and
    /// the step down inside that, a bolt in each corner or none, and what its field and its rim are to walk on (<see cref="BlockMaterials.Grip"/>).
    /// Carpet's rim is its bound edge: it has none where it runs up to a covered wall.
    /// </summary>
    readonly record struct SheetBuild(float Out, float Gap, float Inner, float Cut, float Rim, float Step, bool Bolts, int Field, int Edge)
    {
        /// <summary>How far in from the border its rim goes, on a side it ends <paramref name="inset"/> inside of.</summary>
        public float RimAt(float inset) => Edge == BlockMaterials.Binding && inset > Gap ? inset + Cut : Rim;
    }
    static readonly SheetBuild SmoothSheet = new(Lining.Out, 0.015f, Lining.Out, 0.012f, 0f, 0f, false, 0, 0), HeavySheet = new(Lining.Out, 0.03f, Lining.Out, 0.01f, 0.14f, 0.014f, true, 0, 0),
        FloorPlate = new(0.004f, 0.01f, Lining.Out + 0.012f, 0.002f, 0.12f, 0f, false, BlockMaterials.Grip, 0),
        Carpet = new(0.004f, 0.002f, Lining.Out + 0.002f, 0.002f, 0.025f, 0f, false, BlockMaterials.Pile, BlockMaterials.Binding);

    static SheetBuild BuildOf(LiningKind kind, Dir d) => kind == LiningKind.Carpet ? Carpet : d == Dir.PosY ? FloorPlate : kind == LiningKind.Heavy ? HeavySheet : SmoothSheet;

    const uint JointColor = 0x16181b;
    const long JointKey = 1L << 62;

    /// <summary>What lies past one side of a covered cell: the same sheet, another sheet's joint or an end, a covered wall that meets it in an inside corner, or the block's own next covered face round an outside one.</summary>
    enum Side : byte { On, End, Inner, Outer }

    struct LinedCell { public Lining Lining; public int Iu, Iv; public long Key; public Side U0, U1, V0, V1; public bool Nicked; }

    [ThreadStatic] static LinedCell[] _linedOf;

    /// <summary>The covering a cell's face shows, or none: a hidden or a dented face shows none.</summary>
    static Lining Shown(Structure s, Int3 p, Dir d)
    {
        Lining l = s.LiningAt(p, d);
        if (l.Kind == LiningKind.None || !s.TryGet(p, out Block b) || Damage.Bucket(b.Hp, s.Catalogue.MaxHp(b)) >= 2 || Shaped(s, b)) return default; // (a post's is drawn with its own body: Covering)
        return s.TryGet(p + d.Vec(), out Block n) && (s.Catalogue.OccludeMask(n) & 1 << ((int)d ^ 1)) != 0 ? default : l;
    }

    static bool Shaped(Structure s, in Block b) => s.Catalogue.Types[b.Type].IsArmor && !s.Catalogue.Shapes[b.Shape].IsCube;

    /// <summary>
    /// One face of a covered post, slope or beam: the shape's own smooth body, its joints where the sheets of the walls round it end (<see cref="Parted"/>),
    /// but only where it goes on past them, never along its own edge. It lies in the face itself: a sheet standing out of a post half a metre thick would make another shape of it.
    /// False where the face isn't covered.
    /// </summary>
    static bool Covering(Structure s, in Block b, int c, Vector3 centre, float size, ShapeDef.Turned poly, in FaceLook face, MeshBuffers target)
    {
        Int3 p = Int3.Round(ToN(centre));
        Dir d = poly.Slot;
        Lining l = s.LiningAt(p, d);
        if (l.Kind == LiningKind.None || _damage[c] >= 2) return false;
        SheetBuild build = BuildOf(l.Kind, d);
        var (front, field, _) = Faces(face, build);
        Span<NVec> body = stackalloc NVec[MaxCut], way = stackalloc NVec[MaxCut], inside = stackalloc NVec[MaxCut], insideWay = stackalloc NVec[MaxCut], strip = stackalloc NVec[MaxCut], stripWay = stackalloc NVec[MaxCut];
        int n = poly.Points.Length;
        bool curved = poly.Normals != null;
        poly.Points.AsSpan().CopyTo(body);
        if (curved) poly.Normals.AsSpan().CopyTo(way);
        for (int e = 0; e < 6 && n <= MaxCut - 4; e++)
        {
            if (e >> 1 == (int)d >> 1) continue;
            Int3 q = p + ((Dir)e).Vec();
            Lining beside = s.LiningAt(q, d);
            if (beside.Kind != l.Kind || !s.TryGet(q, out Block next) || !Shaped(s, next) || !Parted(s, p, b, l, q, next, beside, d, (Dir)e)) continue;
            NVec to = ((Dir)e).Normal();
            int cut = Past(body[..n], way, to, 0.5f - build.Gap, 1, curved, strip, stripWay);
            if (cut < 3) continue;
            Draw(strip[..cut], stripWay, new FaceLook(Rgb(JointColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, 0, false, 0, 0, true, default, false)));
            n = Past(body[..n], way, to, 0.5f - build.Gap, -1, curved, inside, insideWay);
            inside[..n].CopyTo(body);
            insideWay[..n].CopyTo(way);
        }
        if (n >= 3) Draw(body[..n], way, d == Dir.PosY ? field : front);
        return true;

        void Draw(ReadOnlySpan<NVec> points, ReadOnlySpan<NVec> normals, in FaceLook look)
        {
            for (int i = 0; i < points.Length; i++) _poly[i] = (centre + ToG(points[i])) * size;
            target.AddPolygon(_poly.AsSpan(0, points.Length), ToG(poly.Normal), d, size, look, curved ? MemoryMarshal.Cast<NVec, Vector3>(normals[..points.Length]) : default);
        }

        // What of a convex face lies past the plane at `at` along `to` (way 1), or short of it (-1): how many corners.
        static int Past(ReadOnlySpan<NVec> of, ReadOnlySpan<NVec> normals, NVec to, float at, int way, bool curved, Span<NVec> kept, Span<NVec> keptWay)
        {
            int n = 0;
            for (int i = 0; i < of.Length; i++)
            {
                int j = (i + 1) % of.Length;
                float a = (NVec.Dot(of[i], to) - at) * way, b = (NVec.Dot(of[j], to) - at) * way;
                if (a >= 0) { if (curved) keptWay[n] = normals[i]; kept[n++] = of[i]; }
                if (a > 0 != b > 0 && a != 0 && b != 0)
                {
                    float t = a / (a - b);
                    if (curved) keptWay[n] = NVec.Normalize(NVec.Lerp(normals[i], normals[j], t));
                    kept[n++] = NVec.Lerp(of[i], of[j], t);
                }
            }
            return n;
        }
    }

    const int MaxCut = 32;

    /// <summary>
    /// Whether a joint lies between two covered shaped blocks. Overhead, a slope goes on with the sheets of the wall it runs up from, a joint
    /// along it wherever the wall has one, and so does the underside of a strip one block wide, where its ends bend down too if its edge is seen;
    /// where no covered wall is, their own kind's on a wall. A slope has none across its lean, and a wider flat is a ceiling, with a ceiling's sheets.
    /// It asks only about cells within two of both, so the two blocks always answer alike, and a change redraws all it can alter (Structure.MarkSheets).
    /// </summary>
    static bool Parted(Structure s, Int3 p, in Block a, in Lining own, Int3 q, in Block b, in Lining other, Dir d, Dir e)
    {
        if (d != Dir.NegY || own.Kind == LiningKind.Carpet) return SheetOf(own, p, d) != SheetOf(other, q, d);
        Dir across = e.Axis() == 0 ? Dir.PosZ : Dir.PosX;
        var (ax, az) = Leans(s, a, d);
        var (bx, bz) = Leans(s, b, d);
        bool over = across == Dir.PosX ? (ax | bx) != 0 : (az | bz) != 0, bends = across == Dir.PosX ? (az | bz) != 0 : (ax | bx) != 0;
        if (!over)
        {
            bool edge = false;
            for (int way = -1; way <= 1; way += 2)
            {
                Dir side = way > 0 ? across : (Dir)((int)across ^ 1);
                if (GoesOn(s, p + side.Vec(), d, across, bends, own.Kind) && GoesOn(s, q + side.Vec(), d, across, bends, own.Kind)) return !bends && SheetOf(own, p, d) != SheetOf(other, q, d);
                edge |= Edge(s, p, side) && Edge(s, q, side);
            }
            if (bends && !edge) return false;
        }
        Lining here = WallOf(s, p, across, across == Dir.PosX ? ax : az), there = WallOf(s, q, across, across == Dir.PosX ? bx : bz);
        if (here.Kind == LiningKind.None) here = there.Kind == LiningKind.None ? own : there;
        if (there.Kind == LiningKind.None) there = here;
        return here.Kind != there.Kind || SheetOf(here, p, across).Item1 != SheetOf(there, q, across).Item1;
    }

    /// <summary>A covered side that nothing beside it hides whole (a lamp doesn't, nor a thinner slope): there the sheets on it are seen to end at the underside.</summary>
    static bool Edge(Structure s, Int3 p, Dir side) => s.LiningAt(p, side).Kind != LiningKind.None
        && !(s.TryGet(p + side.Vec(), out Block n) && (s.Catalogue.OccludeMask(n) & 1 << ((int)side ^ 1)) != 0);

    /// <summary>The covering of the wall an underside runs up from: a slope's at its foot, the way it leans; a flat strip's own side, or the wall under it on either hand.</summary>
    static Lining WallOf(Structure s, Int3 p, Dir across, int lean)
    {
        for (int k = 0; k <= 2; k++)
            for (int way = -1; way <= 1; way += 2)
            {
                if (lean != 0 && way != lean) continue;
                Dir faces = way > 0 ? across : (Dir)((int)across ^ 1);
                Int3 at = lean == 0 && k == 0 ? p : p - faces.Vec() * k + Dir.NegY.Vec();
                if (s.LiningAt(at, faces) is { Kind: not LiningKind.None } wall) return wall;
            }
        return default;
    }

    /// <summary>Which way a block's faces on a side look off the vertical, along x and along z: 0 for flat.</summary>
    static (int X, int Z) Leans(Structure s, in Block b, Dir d)
    {
        float x = 0, z = 0;
        foreach (ShapeDef.Turned f in s.Catalogue.Shapes[b.Shape].TurnedTo(b.Rot))
        {
            if (f.Slot != d) continue;
            if (MathF.Abs(f.Normal.X) > MathF.Abs(x)) x = f.Normal.X;
            if (MathF.Abs(f.Normal.Z) > MathF.Abs(z)) z = f.Normal.Z;
        }
        return (MathF.Abs(x) > 0.02f ? MathF.Sign(x) : 0, MathF.Abs(z) > 0.02f ? MathF.Sign(z) : 0);
    }

    /// <summary>Whether the next cell to the side carries the same underside on: covered alike, and not leaning that way.</summary>
    static bool GoesOn(Structure s, Int3 p, Dir d, Dir across, bool bends, LiningKind kind)
    {
        if (s.LiningAt(p, d).Kind != kind || !s.TryGet(p, out Block b) || !Shaped(s, b)) return false;
        var (x, z) = Leans(s, b, d);
        return (across == Dir.PosX ? x : z) == 0 && (bends || (x, z) == (0, 0));
    }

    static int Floor(int a, int n) => (a >= 0 ? a : a - n + 1) / n;

    /// <summary>Which sheet of its wall a cell lies in: across and up, or overhead across and along. Carpet is all one.</summary>
    public static (int, int) SheetOf(in Lining l, Int3 p, Dir d) => l.Kind == LiningKind.Carpet ? (0, 0) : d.Axis() switch
    {
        1 => l.Kind == LiningKind.Cross ? (Floor(p.Z + l.Across, 2), Floor(p.X + l.Up, 4)) : (Floor(p.X + l.Across, 2), Floor(p.Z + l.Up, 4)),
        0 => (l.Kind == LiningKind.Heavy ? Floor(p.Z + l.Across, 2) : p.Z, Floor(p.Y - l.Up, 3)),
        _ => (l.Kind == LiningKind.Heavy ? Floor(p.X + l.Across, 2) : p.X, Floor(p.Y - l.Up, 3)),
    };

    static Side SideOf(Structure s, Int3 p, Dir d, Dir e, in Lining own)
    {
        Side side = Beside(s, p, d, e, own);
        return side == Side.Outer && !Closes(s, p, d, e) ? Side.End : side;
    }

    /// <summary>Do the sheets on two sides of a cell close the outside corner between them? If not, each ends at its own edge.</summary>
    static bool Closes(Structure s, Int3 p, Dir d, Dir e) => (Corners(s, p) >> ((int)d * 6 + (int)e) & 1) != 0;

    [ThreadStatic] static (Structure Of, int Version, Int3 At, long Mask) _corners;

    /// <summary>
    /// A cell's outside corners that its sheets close, a bit for each pair of sides: where both are built alike, whatever joint or wall either
    /// ends at along it (<see cref="Mitres"/>). One that stays open ends its sheets there, which may open the next, where three sides meet: gone round till nothing changes.
    /// </summary>
    static long Corners(Structure s, Int3 p)
    {
        if (_corners.Of == s && _corners.Version == s.Version && _corners.At == p) return _corners.Mask;
        Span<Lining> shown = stackalloc Lining[6];
        Span<Side> sides = stackalloc Side[36];
        for (int d = 0; d < 6; d++) shown[d] = Shown(s, p, (Dir)d);
        for (int d = 0; d < 6; d++)
            for (int e = 0; e < 6; e++)
                sides[d * 6 + e] = shown[d].Kind == LiningKind.None || d >> 1 == e >> 1 ? Side.End : Beside(s, p, (Dir)d, (Dir)e, shown[d]);
        long mask = 0;
        for (int d = 0; d < 6; d++)
            for (int e = d + 1; e < 6; e++)
                if (sides[d * 6 + e] == Side.Outer && sides[e * 6 + d] == Side.Outer && BuildOf(shown[d].Kind, (Dir)d) == BuildOf(shown[e].Kind, (Dir)e)) mask |= 1L << d * 6 + e | 1L << e * 6 + d;
        for (bool again = mask != 0; again;)
        {
            again = false;
            for (int d = 0; d < 6; d++)
                for (int e = d + 1; e < 6; e++)
                {
                    if ((mask >> d * 6 + e & 1) == 0) continue;
                    int f = 2 * (3 - (d >> 1) - (e >> 1));
                    if (Round(sides, mask, d, f) == Round(sides, mask, e, f) && Round(sides, mask, d, f + 1) == Round(sides, mask, e, f + 1)) continue;
                    mask &= ~(1L << d * 6 + e | 1L << e * 6 + d);
                    again = true;
                }
        }
        _corners = (s, s.Version, p, mask);
        return mask;

        // (Where three sides meet, one can't go round the third alone.)
        static bool Round(Span<Side> sides, long mask, int d, int f) => sides[d * 6 + f] == Side.Outer && (mask >> d * 6 + f & 1) != 0;
    }

    static Side Beside(Structure s, Int3 p, Dir d, Dir e, in Lining own)
    {
        Int3 q = p + e.Vec();
        Lining beside = Shown(s, q, d);
        if (beside.Kind == own.Kind) return SheetOf(own, p, d) == SheetOf(beside, q, d) ? Side.On : Side.End;
        if (beside.Kind != LiningKind.None) return Side.End;
        if (Shown(s, q + d.Vec(), (Dir)((int)e ^ 1)).Kind != LiningKind.None) return Side.Inner;
        return d != Dir.PosY && e != Dir.PosY && Shown(s, p, e).Kind != LiningKind.None ? Side.Outer : Side.End; // (a floor ends at its edge: it is thinner than a wall's sheet)
    }

    /// <summary>Takes note of a covered face in this layer; its sheet is drawn once the layer is read (<see cref="Sheets"/>).</summary>
    static void Line(Structure s, Int3 p, Dir d, int u, int v, int at, long key, in Lining l)
    {
        _linedOf ??= new LinedCell[S * S];
        var (iu, iv) = SheetOf(l, p, d);
        _linedOf[at] = new LinedCell
        {
            Lining = l, Iu = iu, Iv = iv, Key = key,
            U0 = SideOf(s, p, d, (Dir)(2 * u + 1), l), U1 = SideOf(s, p, d, (Dir)(2 * u), l),
            V0 = SideOf(s, p, d, (Dir)(2 * v + 1), l), V1 = SideOf(s, p, d, (Dir)(2 * v), l),
        };
        ref LinedCell c = ref _linedOf[at];
        for (int n = 0; n < 4 && !c.Nicked; n++) c.Nicked = (n % 2 == 0 ? c.U0 : c.U1) == Side.On && (n < 2 ? c.V0 : c.V1) == Side.On && Nick(s, p, d, u, v, n, l) != (0, 0);
    }

    /// <summary>
    /// What is cut out of a sheet at a corner of this cell where it turns round something (a door's head, a window's foot): both cells beside
    /// it are the sheet's and the one across the corner isn't. Its size along u and v; nothing where there's no such turn.
    /// </summary>
    static (float U, float V) Nick(Structure s, Int3 p, Dir d, int u, int v, int corner, in Lining l)
    {
        Dir eu = (Dir)(2 * u + (corner % 2 == 0 ? 1 : 0)), ev = (Dir)(2 * v + (corner < 2 ? 1 : 0));
        float nu = Inset(SideOf(s, p + ev.Vec(), d, eu, l), BuildOf(l.Kind, d)), nv = Inset(SideOf(s, p + eu.Vec(), d, ev, l), BuildOf(l.Kind, d));
        return nu > 0 && nv > 0 ? (nu, nv) : (0, 0);
    }

    /// <summary>How far inside its cells' border a sheet ends on such a side.</summary>
    static float Inset(Side side, in SheetBuild b) => side switch { Side.On => 0, Side.Outer => -b.Out, Side.Inner => b.Inner, _ => b.Gap };

    /// <summary>Draws the sheets of one layer, joined cells of a sheet with the same look as one piece.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Sheets(Structure s, ChunkMeshData data, Int3 origin, Dir d, int a, int u, int v, int k, float size)
    {
        LinedCell[] cells = _linedOf;
        int c0 = Pad(0, 0, 0) + k * Stride[a];
        for (int j = 0; j < S; j++)
            for (int i = 0; i < S; i++)
            {
                LinedCell c = cells[i + j * S];
                if (c.Key == 0) continue;
                bool Same(in LinedCell o) => !c.Nicked && !o.Nicked && o.Key == c.Key && o.Lining == c.Lining && o.Iu == c.Iu && o.Iv == c.Iv;
                int w = 1, h = 1;
                while (i + w < S && cells[i + w - 1 + j * S].U1 == Side.On && cells[i + w + j * S] is var n && Same(n) && n.U0 == Side.On && n.V0 == c.V0 && n.V1 == c.V1) w++;
                Side right = cells[i + w - 1 + j * S].U1, top = c.V1;
                while (top == Side.On && j + h < S)
                {
                    LinedCell first = cells[i + (j + h) * S];
                    bool ok = Same(first) && first.U0 == c.U0 && cells[i + w - 1 + (j + h) * S].U1 == right;
                    for (int x = 0; x < w && ok; x++) { ref LinedCell o = ref cells[i + x + (j + h) * S]; ok = Same(o) && o.V0 == Side.On && o.V1 == first.V1 && (x == 0 || o.U0 == Side.On); }
                    if (!ok) break;
                    top = first.V1;
                    h++;
                }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cells[i + x + (j + y) * S].Key = 0;
                SheetBuild build = BuildOf(c.Lining.Kind, d);
                int cell = c0 + i * Stride[u] + j * Stride[v];
                float u0 = origin[u] + i - 0.5f, v0 = origin[v] + j - 0.5f;
                FaceLook look = Look(s, _pad[cell], d, PartStyle.Body, _damage[cell]);
                // Where it runs on beside a cell that ends further in, at a wall that stops here or past a corner it goes round, the step between their ends is closed.
                {
                    Int3 first = origin + Int3.Zero.With(a, k).With(u, i).With(v, j), last = first.With(u, first[u] + w - 1).With(v, first[v] + h - 1);
                    var on = new Plate(a, u, v, d, origin[a] + k + d.Sign() * 0.5f, size);
                    for (int n = 0; n < 4; n++)
                    {
                        bool high = n % 2 == 1, far = n >= 2;
                        float here = Inset(high ? right : c.U0, build), next = (far ? top : c.V0) == Side.On ? NextInset(s, high ? last : first, far ? last : first, d, u, v, high, far) : -1f;
                        if ((high ? right : c.U0) != Side.On && next > here)
                            Step(data.Opaque, on, build, false, high ? u0 + w : u0, high ? -1 : 1, here, next, far ? v0 + h : v0, far ? 1 : -1, look);
                        here = Inset(high ? top : c.V0, build);
                        next = (far ? right : c.U0) == Side.On ? NextInset(s, high ? last : first, far ? last : first, d, v, u, high, far) : -1f;
                        if ((high ? top : c.V0) != Side.On && next > here)
                            Step(data.Opaque, on, build, true, high ? v0 + h : v0, high ? -1 : 1, here, next, far ? u0 + w : u0, far ? 1 : -1, look);
                    }
                    if (c.U0 == Side.Outer || right == Side.Outer || c.V0 == Side.Outer || top == Side.Outer)
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                                if (x == 0 || x == w - 1 || y == 0 || y == h - 1) Mitres(s, data.Opaque, on, build, first.With(u, first[u] + x).With(v, first[v] + y), look);
                }
                if (c.Nicked)
                {
                    // In quarters, each with its own corner.
                    Int3 p = origin + Int3.Zero.With(a, k).With(u, i).With(v, j);
                    var plate = new Plate(a, u, v, d, origin[a] + k + d.Sign() * 0.5f, size);
                    for (int n = 0; n < 4; n++)
                    {
                        bool left = n % 2 == 0, low = n < 2;
                        Side x = left ? c.U0 : c.U1, y = low ? c.V0 : c.V1;
                        var cut = x == Side.On && y == Side.On ? Nick(s, p, d, u, v, n, c.Lining) : default;
                        if (cut != default) Turn(data.Opaque, plate, build, left ? u0 : u0 + 1, low ? v0 : v0 + 1, left ? 1 : -1, low ? 1 : -1, cut.U, cut.V, look);
                        else Sheet(data.Opaque, plate, build, left ? u0 : u0 + 0.5f, left ? u0 + 0.5f : u0 + 1, low ? v0 : v0 + 0.5f, low ? v0 + 0.5f : v0 + 1,
                            left ? x : Side.On, left ? Side.On : x, low ? y : Side.On, low ? Side.On : y, look);
                    }
                    continue;
                }
                Sheet(data.Opaque, new Plate(a, u, v, d, origin[a] + k + d.Sign() * 0.5f, size), build, u0, u0 + w, v0, v0 + h, c.U0, right, c.V0, top, look);
            }
    }

    /// <summary>
    /// How far inside its cells' border the sheet ends along <paramref name="u"/> in its next cell along <paramref name="t"/>; -1 where it goes on there.
    /// (The cell asked is <paramref name="across"/>'s along u and <paramref name="along"/>'s next one along t.)
    /// </summary>
    static float NextInset(Structure s, Int3 across, Int3 along, Dir d, int u, int t, bool high, bool far)
    {
        Int3 q = across.With(t, along[t] + (far ? 1 : -1));
        Lining l = Shown(s, q, d);
        return SideOf(s, q, d, (Dir)(2 * u + (high ? 0 : 1)), l) is var side && side == Side.On ? -1f : Inset(side, BuildOf(l.Kind, d));
    }

    /// <summary>The small face that closes a sheet's end between where it ends here and where it goes on further in, from the wall to its front. Round a corner it starts on the mitre.</summary>
    static void Step(MeshBuffers m, in Plate p, in SheetBuild b, bool turned, float edge, float inward, float here, float next, float at, float way, in FaceLook face)
    {
        Plate q = p;
        FaceLook side = Faces(face, b).Side;
        float mid = b.Out - b.Cut;
        Vector3 P(float inset, float o) => turned ? q.At(at, edge + inward * inset, o) : q.At(edge + inward * inset, at, o);
        (float foot, float knee, float head) = here < 0 ? (0f, -mid, -b.Out) : (here, here, here + b.Cut);
        Vector3 facing = turned ? q.Way(way, 0, 0) : q.Way(0, way, 0);
        Span<Vector3> to = stackalloc Vector3[] { P(foot, 0), P(next, 0), P(next, mid), P(knee, mid) };
        m.AddPolygon(to, facing, q.D, q.Size, side);
        (to[0], to[1], to[2], to[3]) = (P(knee, mid), P(next, mid), P(next + b.Cut, b.Out), P(head, b.Out));
        m.AddPolygon(to, facing, q.D, q.Size, side);
    }

    /// <summary>
    /// Round a closed corner a cell's sheet leans on the other's along the mitre between them. Where the other one ends before this one does, at a
    /// joint or a wall of its own, the mitre is seen: this sheet's side of it is drawn there.
    /// </summary>
    static void Mitres(Structure s, MeshBuffers m, in Plate p, in SheetBuild b, Int3 cell, in FaceLook face)
    {
        Plate q = p;
        FaceLook side = Faces(face, b).Side;
        Lining own = Shown(s, cell, q.D);
        Span<Vector3> to = stackalloc Vector3[4];
        float mid = b.Out - b.Cut;
        for (int n = 0; n < 4; n++)
        {
            int across = n < 2 ? q.U : q.V, along = n < 2 ? q.V : q.U;
            Dir e = (Dir)(2 * across + n % 2);
            if (SideOf(s, cell, q.D, e, own) != Side.Outer) continue;
            Lining other = Shown(s, cell, e);
            for (int k = 0; k < 2; k++)
            {
                Dir f = (Dir)(2 * along + k);
                Side mine = SideOf(s, cell, q.D, f, own);
                float here = Inset(mine, b), there = Inset(SideOf(s, cell, e, f, other), b), cut = mine == Side.On ? 0 : b.Cut;
                if (there <= here) continue;
                Vector3 P(float o, float inset)
                {
                    float x = cell[across] + e.Sign() * (0.5f + o), y = cell[along] + f.Sign() * (0.5f - inset);
                    return across == q.U ? q.At(x, y, o) : q.At(y, x, o);
                }
                Vector3 facing = across == q.U ? q.Way(e.Sign(), 0, -1) : q.Way(0, e.Sign(), -1);
                (to[0], to[1], to[2], to[3]) = (P(0, here), P(mid, here), P(mid, there), P(0, there));
                m.AddPolygon(to, facing, q.D, q.Size, side);
                (to[0], to[1], to[2], to[3]) = (P(mid, here), P(b.Out, here + cut), P(b.Out, there + b.Cut), P(mid, there));
                m.AddPolygon(to, facing, q.D, q.Size, side);
            }
        }
    }

    /// <summary>The plane a sheet lies on, and the way out of it.</summary>
    readonly record struct Plate(int A, int U, int V, Dir D, float Plane, float Size)
    {
        public Vector3 At(float s, float t, float o) => Corner(A, U, V, Plane + D.Sign() * o, s, t) * Size;
        public Vector3 Way(float s, float t, float o) => Corner(A, U, V, D.Sign() * o, s, t).Normalized();
    }

    /// <summary>A sheet's front, with its wall's paint and marks on a smooth surface; the field inside its rim, a floor's with its grip or its pile; and its cut edges, with the paint alone.</summary>
    static (FaceLook Front, FaceLook Field, FaceLook Side) Faces(in FaceLook face, in SheetBuild b)
    {
        const int Marks = 7 << BlockMaterials.PatternShift | 15 << BlockMaterials.StencilShift | 7 << LightSettings.AnimShift, Surface = 3 << BlockMaterials.TextureShift | 3 << BlockMaterials.MetalShift;
        FaceLook front = face with { Flags = face.Flags & ~Surface | (int)FaceTexture.Smooth << BlockMaterials.TextureShift | b.Edge };
        FaceLook field = front with { Flags = front.Flags & ~b.Edge | b.Field };
        return (front, field, front with { Flags = front.Flags & ~Marks, Accent = Paint.DefaultAccent });
    }

    /// <summary>The quarter of a cell where a sheet turns round a corner: <paramref name="nu"/> by <paramref name="nv"/> is cut out at the corner (cu, cv), and its edge, its cut and a heavy one's rim go round it.</summary>
    static void Turn(MeshBuffers m, Plate p, in SheetBuild b, float cu, float cv, int du, int dv, float nu, float nv, in FaceLook face)
    {
        (FaceLook front, FaceLook field, FaceLook side) = Faces(face, b);
        float SheetOut = b.Out, RimStep = b.Step, cut = b.Cut, fu = nu + cut, fv = nv + cut;
        Vector3 At(float s, float t, float o) => p.At(cu + du * s, cv + dv * t, o);
        Vector3 ahead = p.Way(0, 0, 1);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 way, in FaceLook look) { Span<Vector3> to = stackalloc Vector3[] { a, b, c, e }; m.AddPolygon(to, way, p.D, p.Size, look); }
        void Flat(float s0, float s1, float t0, float t1, float o, in FaceLook look) => Quad(At(s0, t0, o), At(s1, t0, o), At(s1, t1, o), At(s0, t1, o), ahead, look);
        Quad(At(nu, 0, 0), At(nu, nv, 0), At(nu, nv, SheetOut - cut), At(nu, 0, SheetOut - cut), p.Way(-du, 0, 0), side);
        Quad(At(nu, 0, SheetOut - cut), At(nu, nv, SheetOut - cut), At(fu, fv, SheetOut), At(fu, 0, SheetOut), p.Way(-du, 0, 1), side);
        Quad(At(0, nv, 0), At(nu, nv, 0), At(nu, nv, SheetOut - cut), At(0, nv, SheetOut - cut), p.Way(0, -dv, 0), side);
        Quad(At(0, nv, SheetOut - cut), At(nu, nv, SheetOut - cut), At(fu, fv, SheetOut), At(0, fv, SheetOut), p.Way(0, -dv, 1), side);
        float ru = b.Rim > 0f ? b.RimAt(nu) : 0.5f, rv = b.Rim > 0f ? b.RimAt(nv) : 0.5f;
        if (ru > fu) Flat(fu, ru, 0, rv, SheetOut, front);
        if (rv > fv) Flat(0, fu, fv, rv, SheetOut, front);
        if (b.Rim <= 0f) return;
        float iu = ru + RimStep, iv = rv + RimStep, low = SheetOut - RimStep;
        if (b.Step > 0f) Quad(At(ru, 0, SheetOut), At(ru, rv, SheetOut), At(iu, iv, low), At(iu, 0, low), p.Way(du, 0, 1), side);
        if (b.Step > 0f) Quad(At(0, rv, SheetOut), At(ru, rv, SheetOut), At(iu, iv, low), At(0, iv, low), p.Way(0, dv, 1), side);
        Flat(iu, 0.5f, 0, 0.5f, low, field);
        Flat(0, iu, iv, 0.5f, low, field);
    }

    static void Sheet(MeshBuffers m, in Plate p, in SheetBuild b, float u0, float u1, float v0, float v1, Side su0, Side su1, Side sv0, Side sv1, in FaceLook face)
    {
        float SheetOut = b.Out, RimStep = b.Step, cut = b.Cut;
        SheetBuild of = b;
        float In(Side x) => Inset(x, of);
        float Bevel(Side x) => x is Side.On or Side.Outer ? 0 : cut;
        float a0 = u0 + In(su0), a1 = u1 - In(su1), b0 = v0 + In(sv0), b1 = v1 - In(sv1);                                                          // its outline
        float f0 = a0 + Bevel(su0), f1 = a1 - Bevel(su1), g0 = b0 + Bevel(sv0), g1 = b1 - Bevel(sv1);                                             // its front
        (FaceLook front, FaceLook field, FaceLook side) = Faces(face, b);
        Plate q = p;
        Span<Vector3> quad = stackalloc Vector3[4];
        void Quad(Span<Vector3> to, Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 way, in FaceLook look) { (to[0], to[1], to[2], to[3]) = (a, b, c, e); m.AddPolygon(to, way, q.D, q.Size, look); }
        Vector3 ahead = q.Way(0, 0, 1);
        // A side: the edge standing on the wall, then the cut leaning back to the front. Round an outside corner it runs into the other sheet's on a mitre.
        void Edge(Span<Vector3> to, bool across, Side x, float at, float front, Side x0, float e0, float o0, float f0, Side x1, float e1, float o1, float f1, float out_, in FaceLook look)
        {
            if (x is Side.On or Side.Outer) return;
            float mid = SheetOut - cut, l0 = o0, l1 = o1, m0 = o0, m1 = o1;
            if (x0 == Side.Outer) (l0, m0) = (e0, e0 - mid);
            if (x1 == Side.Outer) (l1, m1) = (e1, e1 + mid);
            Vector3 P(float along, float s, float o) => across ? q.At(s, along, o) : q.At(along, s, o);
            Quad(to, P(l0, at, 0), P(l1, at, 0), P(m1, at, mid), P(m0, at, mid), across ? q.Way(out_, 0, 0) : q.Way(0, out_, 0), look);
            Quad(to, P(m0, at, mid), P(m1, at, mid), P(f1, front, SheetOut), P(f0, front, SheetOut), across ? q.Way(out_, 0, 1) : q.Way(0, out_, 1), look);
        }
        Edge(quad, true, su0, a0, f0, sv0, v0, b0, g0, sv1, v1, b1, g1, -1, side);
        Edge(quad, true, su1, a1, f1, sv0, v0, b0, g0, sv1, v1, b1, g1, 1, side);
        Edge(quad, false, sv0, b0, g0, su0, u0, a0, f0, su1, u1, a1, f1, -1, side);
        Edge(quad, false, sv1, b1, g1, su0, u0, a0, f0, su1, u1, a1, f1, 1, side);
        void Flat(Span<Vector3> to, float s0, float s1, float t0, float t1, float o, in FaceLook look)
        {
            if (s1 - s0 > 1e-4f && t1 - t0 > 1e-4f) Quad(to, q.At(s0, t0, o), q.At(s1, t0, o), q.At(s1, t1, o), q.At(s0, t1, o), ahead, look);
        }
        if (b.Rim <= 0f) { Flat(quad, f0, f1, g0, g1, SheetOut, front); return; }

        float R(Side x) => x == Side.On ? 0 : of.RimAt(Inset(x, of));
        float r0 = u0 + R(su0), r1 = u1 - R(su1), h0 = v0 + R(sv0), h1 = v1 - R(sv1);
        Flat(quad, f0, r0, g0, g1, SheetOut, front);
        Flat(quad, r1, f1, g0, g1, SheetOut, front);
        Flat(quad, r0, r1, g0, h0, SheetOut, front);
        Flat(quad, r0, r1, h1, g1, SheetOut, front);
        float D(Side x) => x == Side.On ? 0 : of.Step;
        float i0 = r0 + D(su0), i1 = r1 - D(su1), k0 = h0 + D(sv0), k1 = h1 - D(sv1), low = SheetOut - RimStep;
        if (b.Step > 0f && su0 != Side.On) Quad(quad, q.At(r0, h0, SheetOut), q.At(r0, h1, SheetOut), q.At(i0, k1, low), q.At(i0, k0, low), q.Way(1, 0, 1), side);
        if (b.Step > 0f && su1 != Side.On) Quad(quad, q.At(r1, h0, SheetOut), q.At(r1, h1, SheetOut), q.At(i1, k1, low), q.At(i1, k0, low), q.Way(-1, 0, 1), side);
        if (b.Step > 0f && sv0 != Side.On) Quad(quad, q.At(r0, h0, SheetOut), q.At(r1, h0, SheetOut), q.At(i1, k0, low), q.At(i0, k0, low), q.Way(0, 1, 1), side);
        if (b.Step > 0f && sv1 != Side.On) Quad(quad, q.At(r0, h1, SheetOut), q.At(r1, h1, SheetOut), q.At(i1, k1, low), q.At(i0, k1, low), q.Way(0, -1, 1), side);
        Flat(quad, i0, i1, k0, k1, low, field);
        if (!b.Bolts) return;

        // A bolt where two ends meet.
        FaceLook bolt = side with { Base = new Color(side.Base.R * 0.62f, side.Base.G * 0.62f, side.Base.B * 0.62f, side.Base.A), Flags = side.Flags | 1 << BlockMaterials.MetalShift };
        Span<Vector3> crown = stackalloc Vector3[8];
        foreach (var (x, s) in new[] { (su0, u0 + BoltIn), (su1, u1 - BoltIn) })
            foreach (var (y, t) in new[] { (sv0, v0 + BoltIn), (sv1, v1 - BoltIn) })
            {
                if (x == Side.On || y == Side.On) continue;
                for (int n = 0; n < 8; n++)
                {
                    float n0 = MathF.PI / 4 * n, n1 = MathF.PI / 4 * (n + 1);
                    (float c0, float s0, float c1, float s1) = (MathF.Cos(n0), MathF.Sin(n0), MathF.Cos(n1), MathF.Sin(n1));
                    const float top = BoltRadius * 0.8f;
                    crown[n] = q.At(s + c0 * top, t + s0 * top, SheetOut + BoltOut);
                    Quad(quad, q.At(s + c0 * BoltRadius, t + s0 * BoltRadius, SheetOut), q.At(s + c1 * BoltRadius, t + s1 * BoltRadius, SheetOut), q.At(s + c1 * top, t + s1 * top, SheetOut + BoltOut), crown[n], q.Way(c0 + c1, s0 + s1, 1), bolt);
                }
                m.AddPolygon(crown, ahead, q.D, q.Size, bolt);
            }
    }
}
