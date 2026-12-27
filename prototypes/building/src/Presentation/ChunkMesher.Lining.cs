using System;
using System.Runtime.CompilerServices;
using Godot;
using GalHack.Structures;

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
        if (l.Kind == LiningKind.None || !s.TryGet(p, out Block b) || Damage.Bucket(b.Hp, s.Catalogue.MaxHp(b)) >= 2) return default;
        return s.TryGet(p + d.Vec(), out Block n) && (s.Catalogue.OccludeMask(n) & 1 << ((int)d ^ 1)) != 0 ? default : l;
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
        if (side == Side.Outer) return Closes(s, p, d, e) ? side : Side.End;
        if (side != Side.On) return side;
        // A sheet that goes round a corner beside one cell and ends there beside the next has a joint between the two.
        Int3 q = p + e.Vec();
        Lining next = Shown(s, q, d);
        int along = 3 - d.Axis() - e.Axis();
        for (int n = 0; n < 2; n++)
        {
            Dir f = (Dir)(2 * along + n);
            Side a = Beside(s, p, d, f, own), b = Beside(s, q, d, f, next);
            if (a == Side.Outer && !Closes(s, p, d, f)) a = Side.End;
            if (b == Side.Outer && !Closes(s, q, d, f)) b = Side.End;
            if (a == Side.Outer && b is Side.End or Side.Inner || b == Side.Outer && a is Side.End or Side.Inner) return Side.End;
        }
        return side;
    }

    /// <summary>Do the sheets on two sides of a cell close the outside corner between them? If not, each ends at its own edge.</summary>
    static bool Closes(Structure s, Int3 p, Dir d, Dir e) => (Corners(s, p) >> ((int)d * 6 + (int)e) & 1) != 0;

    [ThreadStatic] static (Structure Of, int Version, Int3 At, long Mask) _corners;

    /// <summary>
    /// A cell's outside corners that its sheets close, a bit for each pair of sides: where both are built alike and end alike along the corner.
    /// One that stays open ends its sheets there, which may open the next, where three sides meet: gone round till nothing changes.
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
                    if (Ends(sides, mask, d, f) == Ends(sides, mask, e, f) && Ends(sides, mask, d, f + 1) == Ends(sides, mask, e, f + 1)) continue;
                    mask &= ~(1L << d * 6 + e | 1L << e * 6 + d);
                    again = true;
                }
        }
        _corners = (s, s.Version, p, mask);
        return mask;

        static int Ends(Span<Side> sides, long mask, int d, int f) => sides[d * 6 + f] switch { Side.End => 1, Side.Outer => (mask >> d * 6 + f & 1) != 0 ? 2 : 1, _ => 0 };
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
                if (build.Inner > build.Gap)
                {
                    // Where it runs on beside a cell that ends further in, at a wall that stops here, the step between their ends is closed.
                    Int3 first = origin + Int3.Zero.With(a, k).With(u, i).With(v, j), last = first.With(u, first[u] + w - 1).With(v, first[v] + h - 1);
                    var on = new Plate(a, u, v, d, origin[a] + k + d.Sign() * 0.5f, size);
                    for (int n = 0; n < 4; n++)
                    {
                        bool high = n % 2 == 1, far = n >= 2;
                        if ((high ? right : c.U0) == Side.End && (far ? top : c.V0) == Side.On && Narrows(s, high ? last : first, far ? last : first, d, u, v, high, far))
                            Step(data.Opaque, on, build, false, high ? u0 + w : u0, high ? -1 : 1, far ? v0 + h : v0, far ? 1 : -1, look);
                        if ((high ? top : c.V0) == Side.End && (far ? right : c.U0) == Side.On && Narrows(s, high ? last : first, far ? last : first, d, v, u, high, far))
                            Step(data.Opaque, on, build, true, high ? v0 + h : v0, high ? -1 : 1, far ? u0 + w : u0, far ? 1 : -1, look);
                    }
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
    /// Does the sheet, going on past its end along <paramref name="t"/>, end further in along <paramref name="u"/> there than it does here: at a
    /// covered wall that meets it? (The cell asked is <paramref name="across"/>'s along u and <paramref name="along"/>'s next one along t.)
    /// </summary>
    static bool Narrows(Structure s, Int3 across, Int3 along, Dir d, int u, int t, bool high, bool far)
    {
        Int3 q = across.With(t, along[t] + (far ? 1 : -1));
        return SideOf(s, q, d, (Dir)(2 * u + (high ? 0 : 1)), Shown(s, q, d)) == Side.Inner;
    }

    /// <summary>The small face that closes a sheet's end between its own joint and where it goes on further in, from the wall to its front.</summary>
    static void Step(MeshBuffers m, in Plate p, in SheetBuild b, bool turned, float edge, float inward, float at, float way, in FaceLook face)
    {
        Plate q = p;
        FaceLook side = Faces(face, b).Side;
        float g0 = edge + inward * b.Gap, g1 = edge + inward * b.Inner, cut = inward * b.Cut, mid = b.Out - b.Cut;
        Vector3 P(float s, float o) => turned ? q.At(at, s, o) : q.At(s, at, o);
        Vector3 facing = turned ? q.Way(way, 0, 0) : q.Way(0, way, 0);
        Span<Vector3> to = stackalloc Vector3[] { P(g0, 0), P(g1, 0), P(g1, mid), P(g0, mid) };
        m.AddPolygon(to, facing, q.D, q.Size, side);
        (to[0], to[1], to[2], to[3]) = (P(g0, mid), P(g1, mid), P(g1 + cut, b.Out), P(g0 + cut, b.Out));
        m.AddPolygon(to, facing, q.D, q.Size, side);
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
