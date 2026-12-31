using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Tests;

/// <summary>How far two craft are in each other, by the shapes they collide with: a slope beside a slope in one cell is no hit.</summary>
public static class Overlap
{
    static readonly List<HullShape> Near = new();

    /// <summary>The deepest any shape of the one is in the other where the two stand now, m: 0 where they only touch or stand apart. Asked in the space the other is in, whatever holds each.</summary>
    /// <param name="down">with the one this much lower than it stands, m: whether the other is right under it</param>
    public static float Deep(Vessel one, Vessel other, float down = 0f)
    {
        PhysicsDirectSpaceState3D state = other.Binding.Collider.GetWorld3D().DirectSpaceState;
        Transform3D to = (other.Body.Frame is { } held ? GodotMath.WorldTransformOf(held).AffineInverse() : Transform3D.Identity) * Lower(one, down);
        Aabb there = (to.AffineInverse() * GodotMath.TransformOf(other.Body)) * other.HullShapes.Bounds;
        Near.Clear();
        one.HullShapes.Near(part => part.Grow(0.1f).Intersects(there), Near);
        Rid self = other.Binding.Collider.GetRid();
        var not = new Godot.Collections.Array<Rid>();
        float most = 0f;
        foreach (HullShape s in Near)
        {
            using var ask = new PhysicsShapeQueryParameters3D { Shape = s.Shape, Transform = to * s.Transform, CollisionMask = other.Binding.Collider.CollisionLayer, Exclude = not };
            bool meets = false, more = false;
            foreach (Godot.Collections.Dictionary hit in state.IntersectShape(ask, 32))
                if ((Rid)hit["rid"] == self) meets = true;
                else if (!not.Contains((Rid)hit["rid"])) { not.Add((Rid)hit["rid"]); more = true; }
            if (!meets) continue;
            if (more) ask.Exclude = not;
            Godot.Collections.Array<Vector3> pairs = state.CollideShape(ask, 16);
            for (int i = 0; i + 1 < pairs.Count; i += 2) most = Mathf.Max(most, pairs[i].DistanceTo(pairs[i + 1]));
        }
        return most;
    }

    /// <summary>The deepest any shape of a craft is in the ground where it stands now, m, whatever holds it. (The ground's faces stop nothing from behind: a shape whose middle is under them is told by that.)</summary>
    /// <param name="down">with it this much lower than it stands, m: whether the ground is right under it</param>
    public static float InGround(SurfaceZone zone, Vessel one, float down = 0f)
    {
        PhysicsDirectSpaceState3D state = zone.GetWorld3D().DirectSpaceState;
        Transform3D stands = Lower(one, down);
        float most = 0f;
        foreach (HullShape s in one.HullShapes.All)
        {
            if (s.Off) continue;
            Vector3 middle = stands * s.Box.GetCenter();
            if (WorldQuery.Of(zone).Ray(middle + Vector3.Up * 4f, middle, Mask.Ground, out QueryHit over)) most = Mathf.Max(most, over.Point.Y - middle.Y + s.Box.Size.Y * 0.5f);
            using var ask = new PhysicsShapeQueryParameters3D { Shape = s.Shape, Transform = stands * s.Transform, CollisionMask = Layers.World };
            Godot.Collections.Array<Vector3> pairs = state.CollideShape(ask, 16);
            for (int i = 0; i + 1 < pairs.Count; i += 2) most = Mathf.Max(most, pairs[i].DistanceTo(pairs[i + 1]));
        }
        return most;
    }

    static Transform3D Lower(Vessel one, float down)
    {
        Transform3D at = GodotMath.WorldTransformOf(one.Body);
        return at.Translated(Vector3.Down * down);
    }
}
