using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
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
    /// How far the deepest corner of the shape is below the ground under it, m (negative: it is all above). Lets a loose body
    /// be set down on ground that has no collision to land on.
    /// </summary>
    public float DepthBelow(Func<float, float, float> groundY)
    {
        float deepest = float.MinValue;
        foreach (Vector3 w in ShapeCorners()) deepest = MathF.Max(deepest, groundY(w.X, w.Z) - w.Y);
        return deepest;
    }
}
