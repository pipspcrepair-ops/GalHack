using System;
using System.Collections.Generic;

namespace Slice.Surface;

/// <summary>
/// Daylight carried in from the open sky through a grid of cells in the directions it travels, so a surface is lit by the light
/// coming at it, not by how near it is to an opening (owner, 21 Dec: daylight through an opening is cast into the room). Light
/// keeps the heading it came in on: it goes on straight losing a little a cell, and spreads aside losing more, so what comes in
/// through a doorway or a window fans out into the room, but it never turns back against its heading. What meets a solid face
/// is cast back off it, twice (<see cref="Bounces"/>), weaker each time, with the way it was cast as its new heading. So the
/// floor before an opening and the wall facing it are brightest, the wall the opening is in gets only what comes back off the
/// room, and the corners out of the opening's sight are dark. A sealed room gets none at all. One rule for the world's field
/// (<see cref="SkyField"/>) and a structure's own (<see cref="StructureSky"/>); each lays its cells out the same way, x fastest,
/// then z, then y. Only the cells daylight reaches are kept (<see cref="_slot"/>), so the work goes with the rooms, not the grid.
/// </summary>
public sealed class TempOldFlood
{
    /// <summary>How far light travelling straight on gets, metres.</summary>
    public const float Reach = 18f;
    /// <summary>What spreading aside costs, of 255.</summary>
    public const int Turn = 40;
    /// <summary>How much of what meets a face is cast back off it, and of that how much goes aside rather than straight back.</summary>
    public const float Bounce = 0.5f, Aside = 0.6f;
    /// <summary>How many times light is cast back off a face.</summary>
    public const int Bounces = 2;

    /// <summary>The six ways light travels: +x, -x, +y, -y, +z, -z.</summary>
    public const int Ways = 6;
    /// <summary>A lane: a heading and the way the light now goes, the heading itself or one of the four across it; five a heading.</summary>
    const int Lanes = Ways * 5;
    static readonly int[][] Across = { new[] { 2, 3, 4, 5 }, new[] { 2, 3, 4, 5 }, new[] { 0, 1, 4, 5 }, new[] { 0, 1, 4, 5 }, new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 } };
    static readonly int[] WayOf = new int[Lanes], HeadingOf = new int[Lanes];
    /// <summary>The five lanes going each way.</summary>
    static readonly int[][] Going = new int[Ways][];
    /// <summary>The lanes a lane may spread into: those of its heading going across the way it goes now, never back against its heading.</summary>
    static readonly int[][] Spread = new int[Lanes][];

    static TempOldFlood()
    {
        for (int h = 0; h < Ways; h++)
            for (int j = 0; j < 5; j++)
                (WayOf[h * 5 + j], HeadingOf[h * 5 + j]) = (j == 0 ? h : Across[h][j - 1], h);
        for (int l = 0; l < Lanes; l++)
        {
            var to = new List<int>();
            int h = HeadingOf[l], back = h ^ 1;
            // Daylight comes down from the sky: it rises only once cast back off something (a heading up), never by spreading.
            foreach (int k in Across[WayOf[l]])
                if (k != back && (k != 2 || h == 2)) to.Add(h * 5 + (k == h ? 0 : Array.IndexOf(Across[h], k) + 1));
            Spread[l] = to.ToArray();
        }
        for (int k = 0; k < Ways; k++)
        {
            var lanes = new List<int>();
            for (int l = 0; l < Lanes; l++) if (WayOf[l] == k) lanes.Add(l);
            Going[k] = lanes.ToArray();
        }
    }

    /// <summary>Each cell's slot in the buffers below, or -1 where no daylight came.</summary>
    int[] _slot = Array.Empty<int>();
    int[] _cellOf = new int[1024];
    int _slots;
    /// <summary>A slot's six levels, the passes summed: light travelling each way, 0 to 255.</summary>
    byte[] _travel = new byte[1024 * Ways];
    /// <summary>This pass's levels a lane, and what met a face each way.</summary>
    byte[] _pass = new byte[1024 * Lanes], _hit = new byte[1024 * Ways];
    readonly List<int> _hits = new();
    readonly List<int>[] _levels = new List<int>[256];
    int _sx, _sz, _layer, _count, _step;
    byte[] _solid, _open;

    public TempOldFlood() { for (int i = 0; i < _levels.Length; i++) _levels[i] = new List<int>(); }

    /// <summary>How many cells daylight reached last run, open sky left out.</summary>
    public int Reached => _slots;

    /// <summary>
    /// Works out the daylight in a grid of <paramref name="sx"/> by <paramref name="sy"/> by <paramref name="sz"/> cells of
    /// <paramref name="cell"/> metres: <paramref name="solid"/> (non-zero) stops light, <paramref name="open"/> (non-zero) is open
    /// sky, lit from every way. Light leaving the grid is gone. Read it with <see cref="Most"/> and <see cref="Shown"/>.
    /// </summary>
    public void Run(int sx, int sy, int sz, float cell, byte[] solid, byte[] open)
    {
        (_sx, _sz, _layer, _count, _solid, _open) = (sx, sz, sx * sz, sx * sy * sz, solid, open);
        _step = Math.Max(1, (int)MathF.Round(255f * cell / Reach));
        for (int s = 0; s < _slots; s++) _slot[_cellOf[s]] = -1;
        if (_slot.Length != _count) { _slot = new int[_count]; Array.Fill(_slot, -1); }
        _slots = 0;
        for (int pass = 0; pass <= Bounces; pass++)
        {
            if (pass == 0)
            {
                // Out of every open-sky cell into each roofed, empty one beside it (walked by row, so a neighbour is a sum).
                for (int y = 0, c = 0; y < sy; y++)
                for (int z = 0; z < sz; z++)
                for (int x = 0; x < sx; x++, c++)
                {
                    if (open[c] == 0) continue;
                    if (x < sx - 1 && Dark(c + 1)) Go(c, 0, 255);
                    if (x > 0 && Dark(c - 1)) Go(c, 5, 255);
                    if (y < sy - 1 && Dark(c + _layer)) Go(c, 10, 255);
                    if (y > 0 && Dark(c - _layer)) Go(c, 15, 255);
                    if (z < sz - 1 && Dark(c + sx)) Go(c, 20, 255);
                    if (z > 0 && Dark(c - sx)) Go(c, 25, 255);
                }
            }
            else
            {
                if (_hits.Count == 0) break;
                foreach (int code in _hits)
                {
                    int s = code / Ways, k = code % Ways, level = _hit[code], h = k ^ 1;
                    _hit[code] = 0;
                    Set(_cellOf[s], h * 5, (int)(level * Bounce));
                    for (int j = 1; j <= 4; j++) Set(_cellOf[s], h * 5 + j, (int)(level * Bounce * Aside));
                }
                _hits.Clear();
            }
            for (int level = 255; level > 0; level--)
            {
                List<int> at = _levels[level];
                for (int j = 0; j < at.Count; j++)
                {
                    int code = at[j];
                    if (_pass[code] == level) Go(_cellOf[code / Lanes], code % Lanes, level);
                }
                at.Clear();
            }
            // This pass's light each way: the most of any heading going that way, added to the passes before.
            for (int s = 0; s < _slots; s++)
            {
                int lanes = s * Lanes;
                for (int k = 0; k < Ways; k++)
                {
                    int most = 0;
                    foreach (int l in Going[k]) most = Math.Max(most, _pass[lanes + l]);
                    if (most > 0) _travel[s * Ways + k] = (byte)Math.Min(255, _travel[s * Ways + k] + most);
                }
                Array.Clear(_pass, s * Lanes, Lanes);
            }
        }
        foreach (int code in _hits) _hit[code] = 0;
        _hits.Clear();
    }

    /// <summary>The cell beside <paramref name="c"/> the way <paramref name="k"/> goes, or -1 past the grid.</summary>
    bool Dark(int m) => _solid[m] == 0 && _open[m] == 0;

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

    /// <summary>Light at <paramref name="level"/> in cell <paramref name="c"/> in lane <paramref name="lane"/> moves on a cell: straight on, and spread aside.</summary>
    void Go(int c, int lane, int level)
    {
        int k = WayOf[lane], m = Next(c, k);
        if (m < 0 || _open[m] != 0) return;
        if (_solid[m] != 0)
        {
            if (_open[c] != 0) return;
            int code = Slot(c) * Ways + k;
            if (level > _hit[code])
            {
                if (_hit[code] == 0) _hits.Add(code);
                _hit[code] = (byte)level;
            }
            return;
        }
        Set(m, lane, level - _step);
        int aside = level - _step - Turn;
        if (aside > 0) foreach (int to in Spread[lane]) Set(m, to, aside);
    }

    void Set(int c, int lane, int level)
    {
        if (level <= 0) return;
        int code = Slot(c) * Lanes + lane;
        if (_pass[code] >= level) return;
        _pass[code] = (byte)level;
        _levels[level].Add(code);
    }

    /// <summary>A cell's slot, given one the first time daylight comes to it.</summary>
    int Slot(int c)
    {
        int s = _slot[c];
        if (s >= 0) return s;
        if (_slots == _cellOf.Length)
        {
            int n = _slots * 2;
            Array.Resize(ref _cellOf, n);
            Array.Resize(ref _travel, n * Ways);
            Array.Resize(ref _pass, n * Lanes);
            Array.Resize(ref _hit, n * Ways);
        }
        s = _slots++;
        (_slot[c], _cellOf[s]) = (s, c);
        Array.Clear(_travel, s * Ways, Ways);
        return s;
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
    /// bytes a cell): the open sky and the cells no light reached written straight out, the rest from their lanes.
    /// </summary>
    public void All(byte[] most, byte[] shown)
    {
        for (int c = 0; c < _count; c++)
        {
            int at = c * 4;
            if (_open[c] != 0) (most[c], shown[at], shown[at + 1], shown[at + 2], shown[at + 3]) = (255, 255, 128, 128, 128);
            else if (_slot[c] < 0) (most[c], shown[at], shown[at + 1], shown[at + 2], shown[at + 3]) = (0, 0, 128, 128, 128);
            else { most[c] = Most(c); Shown(c, shown, at); }
        }
    }

    /// <summary>The most light passing through cell <paramref name="c"/> any way, 0 to 255: how lit the spot is, for senses and tests.</summary>
    public byte Most(int c)
    {
        int most = 0;
        for (int k = 0; k < Ways; k++) most = Math.Max(most, Travel(c, k));
        return (byte)most;
    }
}
