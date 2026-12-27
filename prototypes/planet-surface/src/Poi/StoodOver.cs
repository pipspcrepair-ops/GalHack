using System;
using System.Collections.Generic;
using System.Linq;
using PoiGenerator.Gen;

namespace PlanetSurface.Poi;

/// <summary>
/// Which columns of a place have anything solid over its ground (a wall, a roof, a crate: whatever collides from the ground up), a bit each, by the cells of its own grid. A place keeps its own from
/// its first build (<see cref="PoiSite.Over"/>), so it can be asked what stands in it after its blocks have gone. A room's floor counts, its roof on or gone: it is furnished as somebody comes near, and
/// its furniture is no block of the place's (<see cref="RoomDecor.Dresses"/>). It is of the place as its seed makes it: it says nothing of what play has changed there.
/// </summary>
public sealed class StoodOver
{
    readonly int _x0, _z0, _wide, _deep;
    readonly ulong[] _bits;

    /// <summary>The bytes it holds.</summary>
    public int Bytes => _bits.Length * sizeof(ulong);

    public StoodOver(BlockGrid blocks, Layout layout)
    {
        // (A crashed ship is a wreck of its own, set down in its hollow as somebody comes near: its plan has where it lies.)
        List<(int X, int Z)> lies = CapitalHull.Of(layout)?.Lies().Select(p => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z))).Distinct().ToList() ?? new();
        lies.AddRange(layout.Modules.Where(m => RoomDecor.Dresses(m.Kind)).SelectMany(m => m.Cells).Where(c => c.Y >= 0).Select(c => (c.X, c.Z)).Distinct());
        (_x0, _z0) = (lies.Select(p => p.X).Append(blocks.Min.X).Min(), lies.Select(p => p.Z).Append(blocks.Min.Z).Min());
        (_wide, _deep) = (lies.Select(p => p.X).Append(blocks.Max.X).Max() + 1 - _x0, lies.Select(p => p.Z).Append(blocks.Max.Z).Max() + 1 - _z0);
        _bits = new ulong[(_wide * _deep + 63) / 64];
        foreach (var (cell, b) in blocks.Blocks())
            if (cell.Y >= 0 && BlockInfo.Collides(b.Type)) Mark(cell.X, cell.Z);
        foreach (var (x, z) in lies) Mark(x, z);

        void Mark(int x, int z)
        {
            int i = (z - _z0) * _wide + x - _x0;
            _bits[i >> 6] |= 1UL << (i & 63);
        }
    }

    /// <summary>The columns of it anything solid stands over.</summary>
    public IEnumerable<(int X, int Z)> Columns()
    {
        for (int i = 0; i < _wide * _deep; i++)
            if ((_bits[i >> 6] >> (i & 63) & 1) != 0) yield return (_x0 + i % _wide, _z0 + i / _wide);
    }

    /// <summary>Whether anything solid stands over a column of it.</summary>
    public bool At(int x, int z)
    {
        if ((uint)(x - _x0) >= (uint)_wide || (uint)(z - _z0) >= (uint)_deep) return false;
        int i = (z - _z0) * _wide + x - _x0;
        return (_bits[i >> 6] >> (i & 63) & 1) != 0;
    }
}
