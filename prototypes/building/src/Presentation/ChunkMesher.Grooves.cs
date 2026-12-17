using System;
using System.Runtime.CompilerServices;
using Godot;
using GalHack.Structures;
using NVec = System.Numerics.Vector3;

namespace GalHack.Structures.Presentation;

/// <summary>
/// What shows in the grooves between crimped devices (<see cref="Looks.Crimp"/>). A crimped device hides its neighbour's face but for
/// a rim along its cut edges, so a face a groove shows any of is drawn (<see cref="GrooveShows"/>); and where the cells round an edge
/// close the groove in, a dark plug just behind its open end ends the view, so a wall of devices is whole to the eye as it is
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

    /// <summary>Whether a groove shows any of a cell's face its neighbour hides: along an edge, or at a corner of it only.</summary>
    static bool GrooveShows<T>(in T cells, Dir d) where T : struct, ICells
    {
        int a = d.Axis(), cut = 0, own = 0;
        for (int k = 0; k < 4; k++)
        {
            var at = Round(cells, d, Along((a + 1 + (k >> 1)) % 3, k & 1));
            if (at.Own == Cut) own |= 1 << k; // its own cut meets the groove: no face of it is there
            else if (at.PastD == Cut)
            {
                if (SeesOut(at.Own, at.PastE, at.Across)) return true;
                cut |= 1 << k;
            }
        }
        for (int k = 0; k < 4 && cut != 0; k++)
        {
            int ends = 1 << (k & 1) | 4 << (k >> 1);
            if ((own & ends) == 0 && (cut & ends) != 0 && CornerOpen(cells, d, Along((a + 1) % 3, k & 1), Along((a + 2) % 3, k >> 1), from: 1)) return true;
        }
        return false;
    }

    static Dir Along(int axis, int high) => (Dir)(axis * 2 + 1 - high);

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
