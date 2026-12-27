using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Slice.Surface;

/// <summary>
/// Daylight carried in from the open sky through a grid of cells in the directions it travels, so a surface is lit by the light
/// coming at it, not by how near it is to an opening (owner, 21 Dec: daylight through an opening is cast into the room). The sky
/// over and round an opening shines through it every way at once, so light is followed in 48 directions, each swept once through
/// the cells it can reach: a cell passes on what came to it from the cells before it, and a solid one passes nothing. What comes
/// through a doorway so widens and thins with distance and angle, as from a real one, with soft edges and no beams. Every face it
/// meets casts a share back, twice (<see cref="Bounces"/>). So the floor before an opening is brightest, the wall facing it is
/// lit, the wall the opening is in gets only what comes back off the room, and the corners out of its sight are dark. A sealed
/// room gets none at all. One rule for the world's field (<see cref="SkyField"/>) and a structure's own (<see cref="StructureSky"/>);
/// each lays its cells out the same way, x fastest, then z, then y. Only the cells within <see cref="Reach"/> of an opening are
/// kept (<see cref="_slot"/>), so the work goes with the rooms, not the grid.
/// </summary>
public sealed class DayFlood
{
    /// <summary>How far daylight gets from an opening by the way round the walls, metres: it fades to nothing there, however wide the opening.</summary>
    public const float Reach = 26f;
    /// <summary>How much of what meets a face is cast back off it.</summary>
    public const float Bounce = 0.2f;
    /// <summary>How many times light is cast back off a face.</summary>
    public const int Bounces = 2;
    /// <summary>How bright the lit ground outside is against the sky: what shines up through an opening.</summary>
    public const float Ground = 0.3f;
    /// <summary>
    /// From light to what is shown, as an eye used to the dark sees it: light times <see cref="Gain"/>, to the power
    /// <see cref="Curve"/>, less the faintest <see cref="Black"/>. A doorway's light at its facing wall is a hundredth of the sky's.
    /// </summary>
    public const float Gain = 13f, Curve = 0.55f, Black = 0.07f;

    /// <summary>
    /// What a face takes from each of the four beside it, <see cref="Softenings"/> times over. In whole cells the light straight
    /// ahead of an opening keeps to one row, so a doorway drew a bright stripe down the middle of its floor and ceiling; so
    /// softened, the light falls off to the sides as it does in a real room.
    /// </summary>
    const float Soft = 0.2f;
    const int Softenings = 2;

    /// <summary>The six ways a face can be met: +x, -x, +y, -y, +z, -z.</summary>
    public const int Ways = 6;
    /// <summary>What a cell's neighbour is when it is not a kept cell: solid, open sky, or neither (past the grid or the reach).</summary>
    const int Wall = -1, Sky = -2, Nothing = -3;

    /// <summary>Six directions an eighth of the sphere (the last two lanes idle): each one's share along x, y and z of what it takes from the cell before it that way, and what it gives a face met that way.</summary>
    static readonly Vector256<float>[] From = new Vector256<float>[3], Gives = new Vector256<float>[3];
    /// <summary>For each axis, <see cref="Soft"/> for the four ways across it and none for the two along it.</summary>
    static readonly Vector256<float>[] Beside = new Vector256<float>[3];
    /// <summary>The curve's shown level (0 to 255) by a light's float bits, its power of two and the first six bits after.</summary>
    static readonly byte[] Level = new byte[256 << 6];

    static DayFlood()
    {
        // The level-symmetric set of 48 directions (S6): near an axis, or halfway between two.
        const float A = 0.2666355f, B = 0.6815076f, C = 0.9261808f;
        float[][] mu = { new[] { C, A, A, A, B, B, 0f, 0f }, new[] { A, C, A, B, A, B, 0f, 0f }, new[] { A, A, C, B, B, A, 0f, 0f } };
        for (int axis = 0; axis < 3; axis++)
        {
            var from = new float[8];
            var gives = new float[8];
            for (int d = 0; d < 6; d++)
                (from[d], gives[d]) = (mu[axis][d] / (mu[0][d] + mu[1][d] + mu[2][d]), mu[axis][d] * 4f / 48f);
            (From[axis], Gives[axis]) = (Vector256.Create(from), Vector256.Create(gives));
            var beside = new float[8];
            for (int k = 0; k < Ways; k++) beside[k] = k / 2 == axis ? 0f : Soft;
            Beside[axis] = Vector256.Create(beside);
        }
        for (int i = 0; i < Level.Length; i++)
        {
            float light = BitConverter.Int32BitsToSingle((i << 17) | (1 << 16));
            float shown = (MathF.Pow(light * Gain, Curve) - Black) / (1f - Black);
            Level[i] = float.IsFinite(shown) && shown > 0f ? (byte)MathF.Round(255f * MathF.Sqrt(Math.Min(1f, shown))) : i >= 128 << 6 ? (byte)255 : (byte)0;
        }
    }

    /// <summary>Each cell's slot in the buffers below, or -1 where no daylight came. Slots go up with their cells.</summary>
    int[] _slot = Array.Empty<int>();
    int[] _cellOf = new int[1024], _found = new int[1024];
    byte[] _steps = new byte[1024];
    int _slots;
    /// <summary>A slot's six neighbours, slots or <see cref="Wall"/>, <see cref="Sky"/> or <see cref="Nothing"/>.</summary>
    int[] _next = new int[1024 * Ways];
    /// <summary>Room past the last slot, for a slot's six are read and written eight at a time.</summary>
    const int Spare = 8 - Ways;
    /// <summary>What meets a face each way in a slot, of the open sky's: all of it, this pass's and the last one's.</summary>
    float[] _light = new float[1024 * Ways + Spare], _hit = new float[1024 * Ways + Spare], _met = new float[1024 * Ways + Spare];
    /// <summary>A slot's levels, <see cref="_light"/> as shown.</summary>
    byte[] _travel = new byte[1024 * Ways];
    Vector256<float>[] _ray = new Vector256<float>[1024];
    float[] _cast = new float[1024];
    /// <summary>The slots by row (one y and z), and where each layer's rows start.</summary>
    int[] _rowAt = Array.Empty<int>();
    readonly List<(int From, int To)> _rows = new();
    int[] _layerRows = Array.Empty<int>();
    (int From, int To)[] _walk = Array.Empty<(int, int)>();
    int _sx, _sy, _sz, _layer, _count;
    byte[] _solid, _open, _shut;
    /// <summary>Whether light can't go from a cell to its neighbour that way, though neither is solid (a bit a way).</summary>
    bool Shut(int c, int way) => _shut != null && (_shut[c] >> way & 1) != 0;

    /// <summary>The light another flood has at a cell: how many steps from the open sky it is there, and what travels each way through it, of the open sky's.</summary>
    public readonly record struct Inlet(int Cell, int Steps, Vector256<float> Light);
    /// <summary>Inlets by their steps, as a run wants them.</summary>
    public static int Order(Inlet a, Inlet b) => a.Steps != b.Steps ? a.Steps.CompareTo(b.Steps) : a.Cell.CompareTo(b.Cell);
    /// <summary>This run's inlets, and each slot's place in them, or -1 (only with any).</summary>
    List<Inlet> _inlets;
    int[] _from = Array.Empty<int>();

    /// <summary>The light in cell <paramref name="c"/> after a run, for another flood to carry on (before it is made what is shown); false where none came, or it is open sky.</summary>
    public bool Lit(int c, out Inlet light)
    {
        int s = _open[c] != 0 ? -1 : _slot[c];
        light = s < 0 ? default : new Inlet(c, _steps[s], Vector256.LoadUnsafe(ref _light[s * Ways]));
        return s >= 0;
    }

    /// <summary>How many cells daylight reached last run, open sky left out.</summary>
    public int Reached => _slots;

    /// <summary>
    /// Works out the daylight in a grid of <paramref name="sx"/> by <paramref name="sy"/> by <paramref name="sz"/> cells of
    /// <paramref name="cell"/> metres: <paramref name="solid"/> (0 or 1) stops light, <paramref name="open"/> (0 or 1) is open
    /// sky, lit from every way. Light leaving the grid is gone. Read it with <see cref="Most"/> and <see cref="Shown"/>.
    /// <paramref name="inlets"/>: empty cells lit from outside the grid by another flood, which this one carries on
    /// (<see cref="Lit"/>); in <see cref="Order"/>.
    /// </summary>
    public void Run(int sx, int sy, int sz, float cell, byte[] solid, byte[] open, List<Inlet> inlets = null, byte[] shut = null)
    {
        _shut = shut;
        _inlets = inlets is { Count: > 0 } ? inlets : null;
        for (int s = 0; s < _slots; s++) _slot[_cellOf[s]] = -1;
        (_sx, _sy, _sz, _layer, _count, _solid, _open) = (sx, sy, sz, sx * sz, sx * sy * sz, solid, open);
        if (_slot.Length < _count) { _slot = new int[_count]; Array.Fill(_slot, -1); }
        _slots = 0;
        int far = Math.Clamp((int)MathF.Round(Reach / cell), 1, 250);
        Find(far);
        if (_slots > 0) Light(far, cell);
    }

    /// <summary>The light in the cells found.</summary>
    void Light(int far, float cell)
    {
        Order();
        int n = _slots * Ways;
        Array.Clear(_light, 0, n);
        Sweep();
        for (int pass = 1; pass <= Bounces; pass++)
        {
            (_hit, _met) = (_met, _hit);
            if (pass == 1) Buffer.BlockCopy(_light, 0, _hit, 0, n * sizeof(float));
            CastBack();
            for (int i = 0; i < n; i++) _light[i] += _met[i];
        }
        for (int time = 0; time < Softenings; time++) Soften();
        Span<float> fade = stackalloc float[far + 1];
        for (int d = 0; d <= far; d++) { float t = d * cell / Reach; t = Math.Max(0f, 1f - t * t); fade[d] = t * t; }
        for (int s = 0; s < _slots; s++)
        {
            float f = fade[_steps[s]];
            for (int k = s * Ways, end = k + Ways; k < end; k++) _travel[k] = Level[BitConverter.SingleToInt32Bits(_light[k] * f) >> 17];
        }
    }

    /// <summary>The roofed, empty cells within <paramref name="far"/> steps of the open sky, and how many steps each is, in slot order (their cells going up).</summary>
    void Find(int far)
    {
        ReadOnlySpan<byte> solid = _solid.AsSpan(0, _count), open = _open.AsSpan(0, _count);
        int found = 0;
        for (int y = 0, row = 0; y < _sy; y++)
        for (int z = 0; z < _sz; z++, row += _sx)
        for (int x = 0; x < _sx; x++)
        {
            int c = row + x;
            // Eight cells at a time where all of them are rock or sky, as most are.
            if (x + 8 <= _sx && (MemoryMarshal.Read<ulong>(solid[c..]) | MemoryMarshal.Read<ulong>(open[c..])) == 0x0101010101010101ul) { x += 7; continue; }
            if (solid[c] != 0 || open[c] != 0) continue;
            if ((x < _sx - 1 && open[c + 1] != 0 && !Shut(c, 0)) || (x > 0 && open[c - 1] != 0 && !Shut(c, 1)) || (y < _sy - 1 && open[c + _layer] != 0 && !Shut(c, 2)) || (y > 0 && open[c - _layer] != 0 && !Shut(c, 3))
                || (z < _sz - 1 && open[c + _sx] != 0 && !Shut(c, 4)) || (z > 0 && open[c - _sx] != 0 && !Shut(c, 5)))
                Add(c);
        }
        void Add(int c)
        {
            if (found == _found.Length) Array.Resize(ref _found, found * 2);
            _slot[c] = 0;
            _found[found++] = c;
        }
        int rows = _sy * _sz;
        if (_rowAt.Length < rows + 1) _rowAt = new int[rows + 1];
        Array.Clear(_rowAt, 0, rows + 1);
        // Step by step outward: a step's cells lie together in _found, and _slot holds their step till they are ordered.
        int inlet = 0, inlets = _inlets?.Count ?? 0;
        for (int step = 1, from = 0; (from < found || inlet < inlets) && step < far; step++)
        {
            for (; inlet < inlets && _inlets[inlet].Steps <= step; inlet++) if (_slot[_inlets[inlet].Cell] < 0) Add(_inlets[inlet].Cell);
            int to = found;
            for (; from < to; from++)
            {
                int c = _found[from];
                _slot[c] = step;
                for (int k = 0; k < Ways; k++)
                {
                    int m = Next(c, k);
                    if (m >= 0 && _slot[m] < 0 && _solid[m] == 0 && _open[m] == 0 && !Shut(c, k)) Add(m);
                }
            }
        }
        _slots = found;
        if (_cellOf.Length < found)
        {
            int n = _found.Length;
            (_cellOf, _steps, _next, _light, _hit, _met) = (new int[n], new byte[n], new int[n * Ways], new float[n * Ways + Spare], new float[n * Ways + Spare], new float[n * Ways + Spare]);
            (_travel, _ray, _cast) = (new byte[n * Ways], new Vector256<float>[n], new float[n]);
        }
        for (int i = 0; i < found; i++) _rowAt[_found[i] / _sx + 1]++;
        for (int r = 0; r < rows; r++) _rowAt[r + 1] += _rowAt[r];
        for (int i = 0; i < found; i++) _cellOf[_rowAt[_found[i] / _sx]++] = _found[i];
        for (int r = rows; r > 0; r--) _rowAt[r] = _rowAt[r - 1];
        _rowAt[0] = 0;
        // (The last step's cells were never gone out from: they are at the reach itself.)
        for (int i = 0; i < found; i++) if (_slot[_found[i]] == 0) _slot[_found[i]] = far;
    }

    /// <summary>Puts each row's slots in order, and finds every slot's neighbours.</summary>
    void Order()
    {
        _rows.Clear();
        if (_layerRows.Length < _sy + 1) _layerRows = new int[_sy + 1];
        for (int y = 0, r = 0; y < _sy; y++)
        {
            _layerRows[y] = _rows.Count;
            for (int z = 0; z < _sz; z++, r++)
            {
                int from = _rowAt[r], to = _rowAt[r + 1];
                if (from == to) continue;
                if (to - from > 1) _cellOf.AsSpan(from, to - from).Sort();
                _rows.Add((from, to));
            }
        }
        _layerRows[_sy] = _rows.Count;
        for (int s = 0; s < _slots; s++) { int c = _cellOf[s]; _steps[s] = (byte)_slot[c]; _slot[c] = s; }
        if (_inlets != null)
        {
            if (_from.Length < _slots) _from = new int[_slots];
            Array.Fill(_from, -1, 0, _slots);
            for (int i = 0; i < _inlets.Count; i++) if (_slot[_inlets[i].Cell] is var s && s >= 0) _from[s] = i;
        }
        for (int s = 0; s < _slots; s++)
        {
            int c = _cellOf[s];
            for (int k = 0; k < Ways; k++)
            {
                int m = Next(c, k);
                _next[s * Ways + k] = m < 0 ? Nothing : _solid[m] != 0 || Shut(c, k) ? Wall : _open[m] != 0 ? Sky : _slot[m] is var n && n >= 0 ? n : Nothing;
            }
        }
    }

    /// <summary>The light straight from the sky, into <see cref="_light"/>: an eighth of the sphere at a time, its six directions together, each cell after the three before it.</summary>
    void Sweep()
    {
        Vector256<float>[] ray = _ray;
        int[] inlets = _inlets != null ? _from : null;
        for (int eighth = 0; eighth < 8; eighth++)
        {
            // Which way this eighth goes along each axis, and which neighbour its light comes from.
            int kx = eighth & 1, ky = 2 + ((eighth >> 1) & 1), kz = 4 + (eighth >> 2), bx = kx ^ 1, by = ky ^ 1, bz = kz ^ 1;
            Vector256<float> sky = Vector256.Create(ky == 2 ? Ground : 1f), none = Vector256<float>.Zero;
            Vector256<float> fx = From[0], fy = From[1], fz = From[2], gx = Gives[0], gy = Gives[1], gz = Gives[2];
            foreach ((int from, int to) in Rows(ky == 2, kz == 4))
            {
                int step = kx == 0 ? 1 : -1;
                for (int s = kx == 0 ? from : to - 1, left = to - from; left > 0; left--, s += step)
                {
                    int at = s * Ways, x = _next[at + bx], y = _next[at + by], z = _next[at + bz];
                    Vector256<float> r = (x >= 0 ? ray[x] : x == Sky ? sky : none) * fx + (y >= 0 ? ray[y] : y == Sky ? sky : none) * fy
                        + (z >= 0 ? ray[z] : z == Sky ? sky : none) * fz;
                    if (inlets != null && inlets[s] is var i && i >= 0) // lit from outside: what travels each way there, by each direction's share of it
                    {
                        Vector256<float> l = _inlets[i].Light;
                        r = Vector256.Create(l[kx]) * fx + Vector256.Create(l[ky]) * fy + Vector256.Create(l[kz]) * fz;
                    }
                    ray[s] = r;
                    _light[at + kx] += Vector256.Dot(r, gx);
                    _light[at + ky] += Vector256.Dot(r, gy);
                    _light[at + kz] += Vector256.Dot(r, gz);
                }
            }
        }
    }

    /// <summary>What <see cref="_hit"/> casts back off the faces it met, into <see cref="_met"/>: one direction an eighth is enough, for a lit wall is no small opening.</summary>
    void CastBack()
    {
        const float Give = 0.57735027f * 4f / 8f;
        Array.Clear(_met, 0, _slots * Ways);
        float[] cast = _cast;
        for (int eighth = 0; eighth < 8; eighth++)
        {
            int kx = eighth & 1, ky = 2 + ((eighth >> 1) & 1), kz = 4 + (eighth >> 2), bx = kx ^ 1, by = ky ^ 1, bz = kz ^ 1;
            foreach ((int from, int to) in Rows(ky == 2, kz == 4))
            {
                int step = kx == 0 ? 1 : -1;
                for (int s = kx == 0 ? from : to - 1, left = to - from; left > 0; left--, s += step)
                {
                    int at = s * Ways, x = _next[at + bx], y = _next[at + by], z = _next[at + bz];
                    // Off the wall behind: light that met it going the other way.
                    float r = ((x >= 0 ? cast[x] : x == Wall ? _hit[at + bx] * Bounce : 0f) + (y >= 0 ? cast[y] : y == Wall ? _hit[at + by] * Bounce : 0f)
                        + (z >= 0 ? cast[z] : z == Wall ? _hit[at + bz] * Bounce : 0f)) * (1f / 3f);
                    cast[s] = r;
                    r *= Give;
                    _met[at + kx] += r;
                    _met[at + ky] += r;
                    _met[at + kz] += r;
                }
            }
        }
    }

    /// <summary>Evens each face's light with the faces beside it that look the same way, in open cells only: nothing goes through a wall.</summary>
    void Soften()
    {
        ref float light = ref MemoryMarshal.GetArrayDataReference(_light), soft = ref MemoryMarshal.GetArrayDataReference(_met);
        for (int s = 0; s < _slots; s++)
        {
            int at = s * Ways;
            Vector256<float> here = Vector256.LoadUnsafe(ref light, (nuint)at), sum = here;
            for (int axis = 0; axis < 3; axis++)
            {
                int a = _next[at + axis * 2], b = _next[at + axis * 2 + 1];
                Vector256<float> more = (a >= 0 ? Vector256.LoadUnsafe(ref light, (nuint)(a * Ways)) : here) + (b >= 0 ? Vector256.LoadUnsafe(ref light, (nuint)(b * Ways)) : here);
                sum += (more - here - here) * Beside[axis];
            }
            sum.StoreUnsafe(ref soft, (nuint)at); // (the two past its six are the next slot's, written after)
        }
        (_light, _met) = (_met, _light);
    }

    /// <summary>The rows of slots, layer by layer going up or down, and in each layer z going up or down.</summary>
    ReadOnlySpan<(int From, int To)> Rows(bool up, bool along)
    {
        if (_walk.Length < _rows.Count) _walk = new (int, int)[_rows.Count];
        int n = 0;
        for (int i = 0; i < _sy; i++)
        {
            int y = up ? i : _sy - 1 - i, from = _layerRows[y], to = _layerRows[y + 1];
            for (int j = from; j < to; j++) _walk[n++] = _rows[along ? j : from + to - 1 - j];
        }
        return _walk.AsSpan(0, n);
    }

    /// <summary>The cell beside <paramref name="c"/> the way <paramref name="k"/> goes, or -1 past the grid.</summary>
    int Next(int c, int k)
    {
        switch (k)
        {
            case 0: return c % _sx == _sx - 1 ? -1 : c + 1;
            case 1: return c % _sx == 0 ? -1 : c - 1;
            case 2: return c + _layer >= _count ? -1 : c + _layer;
            case 3: return c - _layer < 0 ? -1 : c - _layer;
            case 4: return c / _sx % _sz == _sz - 1 ? -1 : c + _sx;
            default: return c / _sx % _sz == 0 ? -1 : c - _sx;
        }
    }

    /// <summary>The light travelling way <paramref name="k"/> in cell <paramref name="c"/>, 0 to 255.</summary>
    int Travel(int c, int k) => _open[c] != 0 ? 255 : _slot[c] is var s && s >= 0 ? _travel[s * Ways + k] : 0;

    /// <summary>
    /// What the shaders get for cell <paramref name="c"/>, four bytes from <paramref name="at"/>: how lit it is on average, and
    /// which way the light comes from (each axis half the difference between the faces turned that way and the other, 128 for
    /// none). A surface facing n is lit about average + dot(that, n), so the face turned to an opening is brightest and the
    /// one turned away dark.
    /// </summary>
    public void Shown(int c, byte[] to, int at)
    {
        // A face turned +x is lit by light travelling -x, and so on.
        int px = Travel(c, 1), mx = Travel(c, 0), py = Travel(c, 3), my = Travel(c, 2), pz = Travel(c, 5), mz = Travel(c, 4);
        to[at] = (byte)((px + mx + py + my + pz + mz + 3) / 6);
        to[at + 1] = (byte)Math.Clamp((int)MathF.Round((px - mx) * 0.5f + 127.5f), 0, 255);
        to[at + 2] = (byte)Math.Clamp((int)MathF.Round((py - my) * 0.5f + 127.5f), 0, 255);
        to[at + 3] = (byte)Math.Clamp((int)MathF.Round((pz - mz) * 0.5f + 127.5f), 0, 255);
    }

    /// <summary>
    /// Every cell's <see cref="Most"/> into <paramref name="most"/> and its <see cref="Shown"/> into <paramref name="shown"/> (four
    /// bytes a cell): the open sky and the cells no light reached written straight out, the rest from their light. A wall's own cell
    /// holds none, so nothing shows through a wall; whoever blends cells leaves the solid ones out (<see cref="SkyLit"/>, sky_facing), or a room's last
    /// cell and its wall would make a black edge between them.
    /// </summary>
    public void All(byte[] most, byte[] shown)
    {
        Span<uint> all = MemoryMarshal.Cast<byte, uint>(shown.AsSpan(0, _count * 4));
        for (int c = 0; c < all.Length; c++)
        {
            byte full = (byte)-_open[c];
            (most[c], all[c]) = (full, 0x80808000u | full);
        }
        for (int s = 0; s < _slots; s++) { int c = _cellOf[s]; most[c] = Most(c); Shown(c, shown, c * 4); }
    }

    /// <summary>The most light passing through cell <paramref name="c"/> any way, 0 to 255: how lit the spot is, for senses and tests.</summary>
    public byte Most(int c)
    {
        int most = 0;
        for (int k = 0; k < Ways; k++) most = Math.Max(most, Travel(c, k));
        return (byte)most;
    }
}
