using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What a blast is by the time it reaches a point (T4.1 "A blast is stopped by what stands between"): filled outward from its centre over
/// 1 m cells square to the world, one of them round the centre itself, so it lies the same whatever face it went off against. In the open
/// it falls evenly with distance: to a quarter at its radius for blocks (and to nothing past it), to nothing there for whoever and whatever
/// else it meets. A cell is reached by the strongest any neighbour face to face and nearer the centre passes
/// on; what fills it takes off that what it can stand (hit points, 0 for nothing there), and the share left goes on, so everything behind
/// gets that much less at any distance. So earth, a wall or a roof keeps from what is behind it what it takes itself, a hole lets the
/// blast through, and whatever a blast may harm asks the one field what reaches it.
/// </summary>
public sealed class BlastField
{
    public Vector3 Centre { get; }
    public float Radius { get; }

    /// <summary>The blast at its centre, in hit points of a block.</summary>
    public float Amount { get; }

    readonly int _reach, _wide;
    readonly float[] _comes, _goes; // the share of the open blast that comes to each cell, and that goes on past what fills it
    readonly Func<Vector3, float> _shield;

    BlastField(Vector3 centre, float radius, float amount, Func<Vector3, float> shield)
    {
        (Centre, Radius, Amount, _shield) = (centre, radius, amount, shield);
        _reach = Math.Max(0, (int)MathF.Ceiling(radius));
        _wide = 2 * _reach + 1;
        _comes = new float[_wide * _wide * _wide];
        _goes = new float[_comes.Length];
    }

    int Cell(int x, int y, int z) => ((y + _reach) * _wide + z + _reach) * _wide + x + _reach;

    /// <summary>What is left of a blast for a block at its radius.</summary>
    const float AtEdge = 0.25f;

    /// <summary>The blast on a block at a point with nothing between it and the centre but a shield, in hit points.</summary>
    public float Falls(Vector3 point) => Open(point - Centre, AtEdge);

    float Open(Vector3 off, float atEdge)
    {
        float distance = off.Length();
        return distance < Radius ? Amount * (1f - (1f - atEdge) * distance / Radius) * (_shield?.Invoke(Centre + off) ?? 1f) : 0f;
    }

    /// <param name="takes">What stands at a point can take off the blast there, in hit points: 0 for nothing, infinity for what lets none by.</param>
    /// <param name="shield">What a shield lets through at a point, 0 to 1 (null: none stands over any of it).</param>
    public static BlastField Fill(Vector3 centre, float radius, float amount, Func<Vector3, float> takes, Func<Vector3, float> shield = null)
    {
        var f = new BlastField(centre, radius, amount, shield);
        if (amount <= 0f || radius <= 0f) return f;
        f._comes[f.Cell(0, 0, 0)] = 1f;
        // Outward by how many faces a cell is from the centre's: whoever passes to it, one face nearer, is done before it.
        for (int ring = 0; ring <= 3 * f._reach; ring++)
            for (int y = -Math.Min(ring, f._reach); y <= Math.Min(ring, f._reach); y++)
            {
                int left = ring - Math.Abs(y);
                for (int z = -Math.Min(left, f._reach); z <= Math.Min(left, f._reach); z++)
                {
                    int x = left - Math.Abs(z);
                    if (x > f._reach) continue;
                    f.Pass(x, y, z, takes);
                    if (x != 0) f.Pass(-x, y, z, takes);
                }
            }
        return f;
    }

    /// <summary>A cell, reached: the share left past whatever fills it goes to the neighbours further out.</summary>
    void Pass(int x, int y, int z, Func<Vector3, float> takes)
    {
        int cell = Cell(x, y, z);
        float share = _comes[cell];
        if (share <= 0f) return;
        var off = new Vector3(x, y, z);
        float here = Falls(Centre + off) * share; // (what stands in its way is blocks and earth)
        if (here <= 0f) return; // past its reach, or a shield's inside
        float took = takes(Centre + off);
        if (took > 0f) share *= MathF.Max(0f, 1f - took / here);
        _goes[cell] = share;
        if (share <= 0f) return;
        if (x >= 0) Give(x + 1, y, z, share);
        if (x <= 0) Give(x - 1, y, z, share);
        if (y >= 0) Give(x, y + 1, z, share);
        if (y <= 0) Give(x, y - 1, z, share);
        if (z >= 0) Give(x, y, z + 1, share);
        if (z <= 0) Give(x, y, z - 1, share);
    }

    void Give(int x, int y, int z, float share)
    {
        if (Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) > _reach) return;
        ref float cell = ref _comes[Cell(x, y, z)];
        cell = MathF.Max(cell, share);
    }

    /// <summary>
    /// What reaches a point that isn't a block's, in hit points of a block. Whoever stands close behind a wall shares a cell with it: past the middle of a cell
    /// that something fills, a point gets what goes on past that.
    /// </summary>
    public float At(Vector3 point)
    {
        Vector3 off = point - Centre;
        int x = (int)MathF.Round(off.X), y = (int)MathF.Round(off.Y), z = (int)MathF.Round(off.Z);
        if (Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) > _reach) return 0f;
        int cell = Cell(x, y, z);
        float share = off.LengthSquared() > x * x + y * y + z * z ? _goes[cell] : _comes[cell];
        return share > 0f ? share * Open(off, 0f) : 0f;
    }

    /// <summary>What reaches a point as a share of the whole blast, for what isn't made of blocks.</summary>
    public float Share(Vector3 point) => Amount > 0f ? At(point) / Amount : 0f;

    /// <summary>
    /// Every cell some of it comes to: its middle, and the share of the open blast that does. Its cells lie as its centre does, so a block in
    /// one takes that share of the blast at the block's own middle (<see cref="Falls"/>): what a wall takes goes by how far off it is, not by
    /// where the cells happen to fall.
    /// </summary>
    public IEnumerable<(Vector3 At, float Share)> Reached()
    {
        for (int y = -_reach; y <= _reach; y++)
            for (int z = -_reach; z <= _reach; z++)
                for (int x = -_reach; x <= _reach; x++)
                    if (_comes[Cell(x, y, z)] is > 0f and var share)
                        yield return (Centre + new Vector3(x, y, z), share);
    }
}
