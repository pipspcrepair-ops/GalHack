using System;
using System.Runtime.CompilerServices;
using Godot;
using GalHack.Structures;
using NVec = System.Numerics.Vector3;

namespace GalHack.Structures.Presentation;

/// <summary>
/// What shows in the grooves between crimped devices (<see cref="Looks.Crimp"/>). A crimped device hides its neighbour's face but for
/// a rim along its cut edges, so there the neighbour draws a strip as wide as the cut, never its whole face; and where the cells round
/// an edge close the groove in, a dark plug just behind its open end ends the view, so a wall of devices is whole to the eye as it is
/// in fact. All of it comes from one question asked at an edge of the grid: each of the four cells round it fills its corner there
/// (<see cref="Solid"/>), fills it but for a crimp (<see cref="Cut"/>), or leaves it <see cref="Open"/>.
/// </summary>
public static partial class ChunkMesher
{
    const int Solid = 0, Cut = 1, Open = 2;

    /// <summary>The cells round one, each by the sum of the steps to it (<see cref="Steps"/>): what each fills and where it is crimped.</summary>
    interface ICells { (byte Fill, byte Rim) At(int off); }

    /// <summary>Round a cell of the chunk, from its arrays (held, since each thread has its own and finding them costs more than reading them).</summary>
    readonly struct PadCells : ICells
    {
        readonly byte[] _fills, _rims;
        readonly int _c;
        public PadCells(int c) => (_fills, _rims, _c) = (_fill, _rim, c);
        public (byte Fill, byte Rim) At(int o) => (_fills[_c + o], _rims[_c + o]);
    }

    /// <summary>Round a cell past the chunk, where a device's far cells can lie: from the structure.</summary>
    readonly struct FarCells : ICells
    {
        readonly Structure _s;
        readonly Int3 _at;
        public FarCells(Structure s, Int3 at) => (_s, _at) = (s, at);
        public (byte Fill, byte Rim) At(int o)
        {
            o += 1 + StrideY + StrideZ; // (each axis 0 to 2)
            Int3 p = _at + new Int3(o % P - 1, o / P % P - 1, o / StrideZ - 1);
            return _s.TryGet(p, out Block b) ? (_s.Catalogue.FillMask(b), _s.Catalogue.RimMask(b)) : ((byte)0, (byte)0);
        }
    }

    /// <summary>From a cell to the one past each of its faces, in the chunk's arrays.</summary>
    static readonly int[] Steps = { 1, -1, StrideY, -StrideY, StrideZ, -StrideZ };

    /// <summary>What a cell leaves at its corner between two of its faces.</summary>
    static int Corner((byte Fill, byte Rim) cell, int d, int e)
    {
        int both = 1 << d | 1 << e;
        return (cell.Fill & both) != both ? Open : (cell.Rim & both) == both ? Cut : Solid;
    }

    /// <summary>The four cells round the edge between faces d and e of the middle cell: it, the one past d, the one past both, the one past e.</summary>
    static (int Own, int PastD, int Across, int PastE) Round<T>(in T cells, Dir d, Dir e) where T : struct, ICells
    {
        int a = (int)d, b = (int)e, pastD = Steps[a], pastE = Steps[b];
        return (Corner(cells.At(0), a, b), Corner(cells.At(pastD), a ^ 1, b), Corner(cells.At(pastD + pastE), a ^ 1, b ^ 1), Corner(cells.At(pastE), a, b ^ 1));
    }

    /// <summary>Whether the groove in a cut corner (the first) opens on a cell that leaves its own open, straight on or through the cuts of the cells between; the rest in order round the edge.</summary>
    static bool SeesOut(int next, int across, int last) =>
        next == Open || last == Open || across == Open && (next == Cut || last == Cut);

    /// <summary>
    /// Whether the groove that ends at a corner of the middle cell (its faces d, e and f) is seen into there: from the cut cell
    /// <paramref name="from"/> of the eight round it (past d 1, e 2, f 4), on through each cut cell it meets face to face, to one that leaves its corner open.
    /// </summary>
    static bool CornerOpen<T>(in T cells, Dir d, Dir e, Dir f, int from) where T : struct, ICells
    {
        int met = 1 << from, asked = 0;
        while (met != asked)
        {
            int k = System.Numerics.BitOperations.TrailingZeroCount(met & ~asked), x = k & 1, y = k >> 1 & 1, z = k >> 2;
            asked |= 1 << k;
            int sides = 1 << ((int)d ^ x) | 1 << ((int)e ^ y) | 1 << ((int)f ^ z);
            var (fill, rim) = cells.At(Steps[(int)d] * x + Steps[(int)e] * y + Steps[(int)f] * z);
            if ((fill & sides) != sides) return true;
            if (System.Numerics.BitOperations.PopCount((uint)(rim & sides)) >= 2) met |= 1 << (k ^ 1) | 1 << (k ^ 2) | 1 << (k ^ 4); // an edge of it here is cut
        }
        return false;
    }

    /// <summary>
    /// What the neighbour's grooves show of a cell's face it hides: a bit for each edge of the face a strip along it shows (low and high
    /// along the first cross axis, then the second), then for each corner only its patch shows (low low, high low, low high, high high).
    /// </summary>
    static int Grooves<T>(in T cells, Dir d) where T : struct, ICells
    {
        int a = d.Axis(), shown = 0, cut = 0, own = 0;
        for (int k = 0; k < 4; k++)
        {
            Dir e = Along((a + 1 + (k >> 1)) % 3, k & 1);
            var at = Round(cells, d, e);
            if (at.Own == Cut) own |= 1 << k; // its own cut meets the groove: no face of it is there
            else if (at.PastD == Cut)
            {
                cut |= 1 << k;
                if (SeesOut(at.Own, at.PastE, at.Across)) shown |= 1 << k;
            }
        }
        if (cut == 0) return 0;
        for (int k = 0; k < 4; k++)
        {
            int ends = 1 << (k & 1) | 4 << (k >> 1);
            if ((shown & ends) == 0 && (own & ends) == 0 && (cut & ends) != 0 && CornerOpen(cells, d, Along((a + 1) % 3, k & 1), Along((a + 2) % 3, k >> 1), from: 1)) shown |= 16 << k;
        }
        return shown;
    }

    static Dir Along(int axis, int high) => (Dir)(axis * 2 + 1 - high);

    /// <summary>The rectangles (low u, low v, high u, high v, the face 0 to 1 each way) of what shows (<see cref="Grooves"/>), none over another, and how many.</summary>
    static int Strips(int shown, Span<Vector4> into)
    {
        const float C = Looks.Crimp;
        int n = 0;
        if (shown == 0) return 0;
        float u0 = (shown & 1) != 0 ? C : 0, u1 = (shown & 2) != 0 ? 1 - C : 1;
        if ((shown & 1) != 0) into[n++] = new Vector4(0, 0, C, 1);
        if ((shown & 2) != 0) into[n++] = new Vector4(1 - C, 0, 1, 1);
        if ((shown & 4) != 0) into[n++] = new Vector4(u0, 0, u1, C);
        if ((shown & 8) != 0) into[n++] = new Vector4(u0, 1 - C, u1, 1);
        for (int k = 0; k < 4; k++)
            if ((shown & 16 << k) != 0)
            {
                float u = (k & 1) * (1 - C), v = (k >> 1) * (1 - C);
                into[n++] = new Vector4(u, v, u + C, v + C);
            }
        return n;
    }

    /// <summary>The strips of a cube's hidden face that the groove beside it shows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void CubeStrips(Structure s, ChunkMeshData data, Int3 origin, int c, Dir d, int a, int u, int v, int i, int j, int k, float size, Vector3 normal)
    {
        Span<Vector4> strips = stackalloc Vector4[4];
        int n = Strips(Grooves(new PadCells(c), d), strips);
        if (n == 0) return;
        FaceLook look = Look(s, _pad[c], d, PartStyle.Body, _damage[c]);
        if (_damage[c] > 0) look = look with { Base = WithSeed(look.Base, FaceSeed(origin + Int3.Zero.With(a, k).With(u, i).With(v, j), d)) };
        var f = new FaceFrame(a, u, v, origin[a] + k + d.Sign() * 0.5f, origin[u] + i - 0.5f, origin[v] + j - 0.5f, d.Sign(), size);
        Span<Vector3> quad = stackalloc Vector3[4];
        for (int q = 0; q < n; q++)
        {
            Vector4 r = strips[q];
            (quad[0], quad[1], quad[2], quad[3]) = (f.At(r.X, r.Y, 0), f.At(r.Z, r.Y, 0), f.At(r.Z, r.W, 0), f.At(r.X, r.W, 0));
            (_glass[c] != 0 ? data.Glass : data.Opaque).AddPolygon(quad, normal, d, size, look);
        }
    }

    /// <summary>What of a shaped block's side (its points round the block's middle) lies in a strip of its cell's face.</summary>
    static void ClippedTo(Vector4 strip, ReadOnlySpan<Vector3> points, Dir side, Vector3 centre, float size, in FaceLook look, MeshBuffers target)
    {
        int a = side.Axis(), u = (a + 1) % 3, v = (a + 2) % 3;
        var flat = new System.Collections.Generic.List<System.Numerics.Vector2>(points.Length);
        foreach (Vector3 p in points) flat.Add(new(p[u] + 0.5f, p[v] + 0.5f));
        flat = CoverGeometry.Clip(flat, strip.X, strip.Y, strip.Z, strip.W);
        if (flat.Count < 3) return;
        for (int i = 0; i < flat.Count; i++) _poly[i] = (centre + Corner(a, u, v, side.Sign() * 0.5f, flat[i].X - 0.5f, flat[i].Y - 0.5f)) * size;
        target.AddPolygon(_poly.AsSpan(0, flat.Count), ToG(side.Normal()), side, size, look);
    }

    /// <summary>
    /// The plugs: where a crimped cell's groove is closed in all along an edge, a dark face across its own share of it, as far in from an
    /// open end as the cut is deep. Four cuts round an edge make a whole diamond and two side by side half of one, each drawn once, by the cell
    /// whose faces there point up the grid; otherwise a device's share stands alone.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Plugs(Structure s, Int3 origin, float size, ChunkMeshData data)
    {
        const float C = Looks.Crimp;
        Span<Vector3> plug = stackalloc Vector3[4];
        for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int c = Pad(x, y, z);
                    var cells = new PadCells(c);
                    var (fill, rim) = cells.At(0);
                    int cut = fill & rim;
                    if (cut == 0) continue;
                    FaceLook dark = Look(s, _pad[c], Dir.PosX, PartStyle.Dark, 0);
                    Vector3 centre = MeshBuffers.ToGodot((origin + new Int3(x, y, z)).ToVector3());
                    for (int d = 0; d < 4; d++)
                        for (int e = (d | 1) + 1; e < 6; e++)
                        {
                            if ((cut & 1 << d) == 0 || (cut & 1 << e) == 0) continue;
                            // (Asked one at a time: most grooves open straight on one of the first two, and have no plug.)
                            int besideD = Corner(cells.At(Steps[d]), d ^ 1, e), besideE = besideD == Open ? Open : Corner(cells.At(Steps[e]), d, e ^ 1);
                            if (besideE == Open) continue;
                            int across = Corner(cells.At(Steps[d] + Steps[e]), d ^ 1, e ^ 1);
                            if (SeesOut(besideD, across, besideE)) continue;
                            bool pastD = besideD == Cut, pastE = besideE == Cut, whole = pastD && pastE && across == Cut;
                            if (!whole && (across == Cut || pastD && pastE)) pastD = pastE = false; // (three cuts, or two across from each other: each its own)
                            if (pastD && (d & 1) != 0 || pastE && (e & 1) != 0) continue;
                            Vector3 nd = ToG(((Dir)d).Normal()), ne = ToG(((Dir)e).Normal());
                            for (int high = 0; high < 2; high++)
                            {
                                Dir end = Along(3 - (d >> 1) - (e >> 1), high);
                                if (!CornerOpen(cells, (Dir)d, (Dir)e, end, from: 0)) continue;
                                Vector3 n = ToG(end.Normal()), tip = centre + (nd + ne) * 0.5f + n * (0.5f - C);
                                // Round it: in from the edge along one face, out past it if that share is drawn too, and the same along the other.
                                int m = 0;
                                plug[m++] = (tip - nd * C) * size;
                                if (pastE) plug[m++] = (tip + ne * C) * size;
                                if (pastD) plug[m++] = (tip + nd * C) * size;
                                if (!pastD && !pastE) plug[m++] = tip * size;
                                plug[m++] = (tip - ne * C) * size;
                                data.Opaque.AddPolygon(plug[..m], n, end, size, dark);
                            }
                        }
                }
    }
}
