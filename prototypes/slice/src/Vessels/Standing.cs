using System;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// How a structure stands on the ground, landed: the one rule for a craft set down whole (PLACE), a blueprint's ghost and the craft built
/// from it. As low as lets every foot reach the ground under it, each telescoping leg out as far as its own ground is (the gear's rule,
/// <see cref="LandingGear.Short"/>: a flown landing settles the same way), down till its hull is on the ground where that comes first. A foot
/// over ground lower than that hangs. Without legs it rests on its hull.
/// </summary>
public sealed class Standing
{
    /// <summary>The hull is kept this far off the ground, m: its sweep's own margin.</summary>
    const float Clear = 0.02f;

    /// <summary>The underside of the hull at each corner and middle of its columns, lowest first, and its lowest layer's count of them.</summary>
    readonly Vector3[] _under;
    readonly int _lowest;
    readonly GearLeg[] _legs;

    /// <param name="legs">Its landing legs (<see cref="StructureVessel.Legs"/>), none for one that rests on its hull.</param>
    public Standing(Structure s, GearLeg[] legs)
    {
        _legs = legs ?? Array.Empty<GearLeg>();
        _under = Array.Empty<Vector3>();
        if (s.Count == 0) return;
        // On a grid of twice the columns, so a corner two of them share is one point: at the lower of their undersides.
        var (min, max) = s.Bounds();
        int wide = max.X - min.X + 1, deep = max.Z - min.Z + 1, across = 2 * wide + 1;
        int[] floor = s.Undersides(), low = new int[across * (2 * deep + 1)];
        Array.Fill(low, int.MaxValue);
        for (int i = 0; i < floor.Length; i++)
            if (floor[i] is not int.MaxValue and int y)
                for (int k = 0; k < 5; k++)
                {
                    int x = 2 * (i % wide), z = 2 * (i / wide), at = k == 4 ? x + 1 + (z + 1) * across : x + (k & 1) * 2 + (z + (k & 2)) * across;
                    low[at] = Math.Min(low[at], y);
                }
        int[] points = Enumerable.Range(0, low.Length).Where(i => low[i] != int.MaxValue).ToArray(), heights = Array.ConvertAll(points, i => low[i]);
        Array.Sort(heights, points);
        while (_lowest < heights.Length && heights[_lowest] == heights[0]) _lowest++;
        float cell = s.Grid.CellSize;
        _under = Array.ConvertAll(points, i => new Vector3(min.X + (i % across - 1) * 0.5f, low[i] - 0.5f, min.Z + (i / across - 1) * 0.5f) * cell);
    }

    /// <summary>The height its origin stands at over a spot, turned as <paramref name="basis"/> has it; negative infinity with no ground under it.</summary>
    public float Height(Grounds grounds, Basis basis, float x, float z)
    {
        // No lower than this: its pads' faces, with their legs folded away, are out of the ground; without legs, its lowest layer.
        float least = float.NegativeInfinity;
        Span<float> face = stackalloc float[_legs.Length];
        for (int i = 0; i < _legs.Length; i++)
        {
            Vector3 hip = basis * _legs[i].Hip.ToGodot();
            face[i] = grounds.Top(x + hip.X, z + hip.Z) - hip.Y;
            least = MathF.Max(least, face[i]);
        }
        if (_legs.Length == 0 || float.IsNegativeInfinity(least))
            for (int i = 0; i < _lowest; i++) least = MathF.Max(least, Over(grounds, basis * _under[i], x, z));
        if (float.IsNegativeInfinity(least)) return least;
        float y = Reached(face, least);
        // The rest of the hull is asked only whether it is in the ground there: one sample each, and its top only where it is.
        foreach (Vector3 local in _under)
        {
            Vector3 p = basis * local;
            if (!grounds.Solid(new Vector3(x + p.X, y + p.Y - Clear, z + p.Z))) continue;
            y = MathF.Max(y, Over(grounds, p, x, z)); // (its hull stops it there, short of the feet it was coming down onto)
        }
        return y;
    }

    /// <summary>Where an underside point stands on its ground.</summary>
    static float Over(Grounds grounds, Vector3 p, float x, float z) => grounds.Top(x + p.X, z + p.Z) - p.Y + Clear;

    /// <summary>The lowest foot's reach that is still at or over <paramref name="least"/>: every foot that can stand on its ground does.</summary>
    float Reached(ReadOnlySpan<float> face, float least)
    {
        float y = float.PositiveInfinity;
        for (int i = 0; i < face.Length; i++)
            if (face[i] + _legs[i].Length is var full && full >= least) y = MathF.Min(y, full);
        return float.IsPositiveInfinity(y) ? least : y;
    }
}
