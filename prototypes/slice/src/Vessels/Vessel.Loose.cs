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
    public float DepthBelow()
    {
        int none = 0;
        return DepthBelow(float.PositiveInfinity, ref none);
    }

    /// <summary>The same for one that may be far over it yet.</summary>
    /// <param name="within">All of it further over the ground than this, m, it isn't told how far: the lowest number there is.</param>
    /// <param name="ahead">
    /// How many squares of the map nobody has read (<see cref="Ground.Bound"/>) may be read before they are needed, one taken off for each that is. The answer never turns on how many were: near enough
    /// for any of them to matter, all that are missing are read there and then.
    /// </param>
    public float DepthBelow(float within, ref int ahead)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Walked = ""; // SCRATCH
        N.Vector3[] corners = Corners;
        if (corners.Length == 0 || Zone.Grounds.Of(Body.WorldPosition.ToGodot()) is not { } ground) return float.MinValue;
        if (_at.Length < corners.Length) (_at, _in) = (new N.Vector3[corners.Length], new int[corners.Length]);
        N.Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < corners.Length; i++)
        {
            N.Vector3 p = _at[i] = Body.WorldPoint(corners[i]);
            (lo, hi) = (N.Vector3.Min(lo, p), N.Vector3.Max(hi, p));
        }
        Ground.Bound high = _under = ground.Over(lo.X, lo.Z, hi.X, hi.Z, _under);
        // How low it comes over each square.
        Span<float> lowest = high.Squares <= 1024 ? stackalloc float[high.Squares] : new float[high.Squares];
        lowest.Fill(float.PositiveInfinity);
        for (int i = 0; i < corners.Length; i++)
        {
            int square = _in[i] = high.Square(_at[i].X, _at[i].Z);
            lowest[square] = MathF.Min(lowest[square], _at[i].Y);
        }
        int unread = -1;
        for (int i = 0; i < lowest.Length && unread < 0; i++)
            if (lowest[i] < float.PositiveInfinity && !high.Read(i)) unread = i;
        if (unread >= 0 && lo.Y - ground.Rough(lo.X, lo.Z, hi.X, hi.Z) > within)
        {
            for (; unread < lowest.Length && ahead > 0; unread++)
                if (lowest[unread] < float.PositiveInfinity && !high.Read(unread)) (_, ahead) = (high.Most(unread), ahead - 1);
            return float.MinValue;
        }
        double t1 = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; // SCRATCH
        // From here on, how low a corner over each has to be for the land to reach it.
        bool any = false;
        for (int i = 0; i < lowest.Length; i++)
        {
            float reach = lowest[i] < float.PositiveInfinity ? high.Most(i) + within : float.NegativeInfinity;
            any |= lowest[i] <= reach;
            lowest[i] = reach;
        }
        _may.Clear();
        if (any)
            for (int i = 0; i < corners.Length; i++)
                if (_at[i].Y <= lowest[_in[i]] && high.At(_at[i].X, _at[i].Z) - _at[i].Y is var may && may >= -within) _may.Add((may, i));
        double t2 = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; int asked = 0; // SCRATCH
        _may.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));
        float deepest = float.MinValue;
        foreach (var (may, i) in _may)
        {
            if (may <= deepest) break;
            asked++; // SCRATCH
            deepest = MathF.Max(deepest, ground.Top(_at[i].X, _at[i].Z, _at[i].Y) - _at[i].Y);
        }
        Walked = $"{corners.Length} corners, {high.Squares} squares, to the squares {t1:F2}, to the corners {t2:F2}, all {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F2} ms, {_may.Count} may, {asked} asked"; // SCRATCH
        return deepest;
    }

    public static string Walked = ""; // SCRATCH
    /// <summary>The land it falls over or lies on, as far as it has been read: nobody else keeps it far from everybody, and a big hull's takes a tenth of a second to read again.</summary>
    Ground.Bound _under;

    /// <summary>It is where the ground is solid: it asks no more.</summary>
    public void ForgetLand() => _under = default;

    // (The world's own thread's alone: where each corner is, over which square, and how deep it can be at the most.)
    static N.Vector3[] _at = Array.Empty<N.Vector3>();
    static int[] _in = Array.Empty<int>();
    static readonly List<(float Depth, int Corner)> _may = new();
}
