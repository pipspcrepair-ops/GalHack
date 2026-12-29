using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// What a structure collides with, as a test asks it: the one way. Its shapes are no nodes under its body (<see cref="StructureShapes"/>), so whoever looks for those finds none, and
/// a check that goes through them passes blind.
/// </summary>
public static class HullSolids
{
    /// <summary>
    /// Every shape standing on a structure's body, none switched off, where it stands in the space the body is in. What the engine has on that body must be the very list, or
    /// it throws; and so it does where there is none at all, as then nothing that is asked of them is answered.
    /// </summary>
    public static List<(Shape3D Shape, Transform3D At)> Standing(StructureShapes shapes)
    {
        if (Amiss(shapes, shapes.Owner) is { Length: > 0 } wrong) throw new InvalidOperationException($"{shapes.Owner.Name}'s shapes as the engine has them: {wrong}");
        if (shapes.ShapeCount == 0) throw new InvalidOperationException($"SET-UP MISS: {shapes.Owner.Name} has no shapes yet");
        Transform3D stands = shapes.Owner.GlobalTransform;
        return shapes.All.Where(s => !s.Off).Select(s => (s.Shape, stands * s.Transform)).ToList();
    }

    /// <summary>What the engine has on a body otherwise than its structure's list: nothing, if every shape is there, in its place and where it stands, and no more.</summary>
    public static string Amiss(StructureShapes shapes, CollisionObject3D body)
    {
        Rid on = body.GetRid();
        int count = PhysicsServer3D.BodyGetShapeCount(on);
        if (count != shapes.ShapeCount) return $"{count} shapes of {shapes.ShapeCount}";
        int off = shapes.All.Count(s => PhysicsServer3D.BodyGetShape(on, s.Index) != s.Shape.GetRid() || !PhysicsServer3D.BodyGetShapeTransform(on, s.Index).IsEqualApprox(s.Transform));
        int lost = Enumerable.Range(0, count).Count(i => shapes.All[i].Index != i);
        return off + lost == 0 ? "" : $"{off} of {count} shapes other than the list's, {lost} out of their place on it";
    }
}
