using System;
using System.Collections.Generic;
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
        // Twice the column's place, so a corner two columns share is one point: at the lower of their undersides.
        var low = new Dictionary<(int, int), int>();
        foreach (var (p, _) in s.Cells())
            for (int k = 0; k < 5; k++)
            {
                var at = k == 4 ? (2 * p.X, 2 * p.Z) : (2 * p.X + (k & 1) * 2 - 1, 2 * p.Z + (k & 2) - 1);
                if (!low.TryGetValue(at, out int y) || p.Y < y) low[at] = p.Y;
            }
        float cell = s.Grid.CellSize;
        _under = new Vector3[low.Count];
        int n = 0;
        foreach (var ((x, z), y) in low) _under[n++] = new Vector3(x * 0.5f, y - 0.5f, z * 0.5f) * cell;
        Array.Sort(_under, (a, b) => a.Y.CompareTo(b.Y));
        while (_lowest < n && _under[_lowest].Y < _under[0].Y + 0.01f) _lowest++;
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
