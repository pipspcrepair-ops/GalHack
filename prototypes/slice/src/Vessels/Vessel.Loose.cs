using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>A loose vessel's real shape, as the world sees it: the corners of what collides.</summary>
public sealed partial class Vessel
{
    /// <summary>What its body collides with, chunk by chunk: the very shapes the engine was given, or is about to be (<see cref="Collides"/>).</summary>
    readonly Dictionary<ChunkKey, ChunkColliders> _hull = new();

    /// <summary>Their corners, structure frame, each once; null when a chunk has changed since.</summary>
    N.Vector3[] _corners;

    /// <summary>Some chunks' collision, as made for its body, noted as what it now collides with.</summary>
    List<ChunkColliders> Collides(List<ChunkColliders> chunks)
    {
        foreach (ChunkColliders c in chunks)
            if (c.IsEmpty) _hull.Remove(c.Chunk);
            else _hull[c.Chunk] = c;
        _corners = null;
        return chunks;
    }

    N.Vector3[] Corners => _corners ??= StructureBridge.Corners(_hull.Values).Distinct().ToArray(); // (neighbours share theirs)

    /// <summary>The corners, in the world, of what the body collides with.</summary>
    public IEnumerable<Vector3> ShapeCorners() => Corners.Select(ToWorld);

    /// <summary>Loose, the wind meets the box round all it collides with, as it lies (<see cref="Body.WindArea"/>).</summary>
    void MeetWind() => Body.DragBox = Corners.Length == 0 ? N.Vector3.Zero : Corners.Aggregate(N.Vector3.Max) - Corners.Aggregate(N.Vector3.Min);

    /// <summary>
    /// How far the deepest corner of the shape is below the ground at or under it, m (negative: it is all above). Lets a loose body
    /// be set down on ground that has no collision to land on. The ground is walked only under corners it can reach (<see cref="Ground.Over"/>), the likeliest first, till none left can be deeper:
    /// a big hull has tens of thousands, and all but a few are over others.
    /// </summary>
    /// <param name="within">All of it further over the ground than this, m, it isn't told how far: the lowest number there is.</param>
    public float DepthBelow(float within = float.PositiveInfinity)
    {
        N.Vector3[] corners = Corners;
        if (corners.Length == 0 || Zone.Grounds.Of(Body.WorldPosition.ToGodot()) is not { } ground) return float.MinValue;
        if (_at.Length < corners.Length) _at = new N.Vector3[corners.Length];
        N.Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < corners.Length; i++)
        {
            N.Vector3 p = _at[i] = Body.WorldPoint(corners[i]);
            (lo, hi) = (N.Vector3.Min(lo, p), N.Vector3.Max(hi, p));
        }
        Ground.Bound high = ground.Over(lo.X, lo.Z, hi.X, hi.Z);
        _may.Clear();
        if (lo.Y - high.Most <= within)
            for (int i = 0; i < corners.Length; i++)
                if (_at[i].Y - high.Most <= within && high.At(_at[i].X, _at[i].Z) - _at[i].Y is var may && may >= -within) _may.Add((may, i));
        _may.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));
        float deepest = float.MinValue;
        foreach (var (may, i) in _may)
        {
            if (may <= deepest) break;
            deepest = MathF.Max(deepest, ground.Top(_at[i].X, _at[i].Z, _at[i].Y) - _at[i].Y);
        }
        return deepest;
    }

    // (The world's own thread's alone: where each corner is, and how deep it can be at the most.)
    static N.Vector3[] _at = Array.Empty<N.Vector3>();
    static readonly List<(float Depth, int Corner)> _may = new();
}
