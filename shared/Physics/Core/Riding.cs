using System;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// Riding structures, one mechanism: <b>what a structure holds lives in that structure's cabin
/// world</b>, inside it or out on its deck alike, ships and bases alike. The cabin world (walkable-ship's
/// proven approach) is a never-drawn physics space holding a motionless copy of the structure's
/// colliders, outer hull and interior both, at structure-local coordinates, and the twins of what stands near it
/// outside (<see cref="Engine.Twins"/>). A rider's position,
/// velocity and orientation are structure-local; its world pose is always structure × local.
/// However the ship flies, rolls or orbits, the character controller only ever sees a still ship.
/// A structure may itself be in another's cabin world, to any depth (<see cref="Body.Holders"/>).
///
/// Whose child a body is, is one test's to say (<see cref="PhysicsWorld.Belongs"/>), what pulls on it one rule's
/// (<see cref="PhysicsWorld.GravityAt"/>), and whether the weather reaches it another's (<see cref="PhysicsWorld.IsSheltered"/>). Changing hands
/// is one move (<see cref="Move"/>): it goes with its velocity there (the ship's plus its own) and, in space, drifts off with that.
/// </summary>
public static class Riding
{
    /// <summary>
    /// The one way a body changes hands (<see cref="Body.Frame"/>): from the space it is in to a structure's cabin world, or to the zone's
    /// own (null), however many levels apart. Its place, its velocity (what it leaves goes at that point, and its own on top), its
    /// orientation and its up are kept as they are in the world. It goes out only as far as both are in and in from there, so a step
    /// between two craft in one bay loses nothing to how far off the map's corner the carrier is. The world it is registered in is told
    /// (<see cref="PhysicsWorld.Crossed"/>), and its node goes with it.
    /// </summary>
    public static void Move(Body body, Body holder)
    {
        Body was = body.Frame;
        if (holder == was) return;
        if (holder != null && (holder == body || holder.IsIn(body))) throw new System.ArgumentException($"{body} can't be held by {holder}, which it holds");
        Pose at = body.InParent;
        Vector3 up = body.InParentUp;
        Body common = was;
        for (; common != null && common != holder && holder?.IsIn(common) != true; common = common.Frame)
            (at, up) = (at.OutOf(common.InParent), MathX.Rotate(common.InParentRotation, up));
        In(holder, common, ref at, ref up);
        body.Into(holder, at, up);
        body.In?.HasCrossed(body, was);
    }

    /// <summary>A pose and an up given in <paramref name="from"/>'s frame, in the frame of a structure somewhere inside it.</summary>
    static void In(Body to, Body from, ref Pose at, ref Vector3 up)
    {
        if (to == from) return;
        In(to.Frame, from, ref at, ref up);
        (at, up) = (at.Into(to.InParent), MathX.Unrotate(to.InParentRotation, up));
    }

    /// <summary>
    /// Turns a walking body's frame so its up is <paramref name="up"/>, by the smallest rotation,
    /// so its heading carries across (walking forward over an edge stays forward).
    /// </summary>
    public static void SetUp(Body body, Vector3 up)
    {
        up = Vector3.Normalize(up);
        Quaternion turn = FromTo(body.InParentUp, up);
        body.InParentUp = up;
        body.InParentRotation = MathX.TiltToward(Quaternion.Normalize(turn * body.InParentRotation), up, 1f);
    }

    /// <summary>The smallest rotation taking direction <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        from = Vector3.Normalize(from);
        to = Vector3.Normalize(to);
        float d = Vector3.Dot(from, to);
        if (d > 0.99999f) return Quaternion.Identity;
        if (d < -0.99999f)
        {
            Vector3 axis = MathF.Abs(from.X) < 0.9f ? Vector3.Cross(from, Vector3.UnitX) : Vector3.Cross(from, Vector3.UnitZ);
            return MathX.AxisAngle(Vector3.Normalize(axis), MathF.PI);
        }
        return MathX.AxisAngle(Vector3.Normalize(Vector3.Cross(from, to)), MathF.Acos(Math.Clamp(d, -1f, 1f)));
    }

    /// <summary>How a body goes past the air it is in, in the world's axes: past what carries it (<see cref="PhysicsWorld.Carried"/>), whose way it doesn't feel.</summary>
    public static Vector3 PastTheAir(Body body)
    {
        Vector3 at = body.InParentPosition, goes = body.InParentVelocity;
        Body holder = body.Frame;
        for (Body b = body; holder != null && !PhysicsWorld.Carried(b); (b, holder) = (holder, holder.Frame))
        {
            Pose hold = holder.InParent;
            at = hold.Point(at);
            goes = hold.PointVelocity(at) + MathX.Rotate(hold.Rotation, goes);
        }
        return DirectionToWorld(holder, goes);
    }

    /// <summary>A direction in the world, in a structure's frame (null: the world's own).</summary>
    public static Vector3 DirectionToLocal(Body structure, Vector3 worldDirection) => structure == null ? worldDirection : MathX.Unrotate(structure.WorldRotation, worldDirection);

    /// <summary>A structure-frame direction in the world.</summary>
    public static Vector3 DirectionToWorld(Body structure, Vector3 localDirection) => structure == null ? localDirection : MathX.Rotate(structure.WorldRotation, localDirection);
}
