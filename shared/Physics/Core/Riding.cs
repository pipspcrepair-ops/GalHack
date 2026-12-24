using System;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// Riding structures, one mechanism: <b>a rider of a structure lives in that structure's cabin
/// world</b>, inside its interior or out on its hull alike. The cabin world (walkable-ship's
/// proven approach) is a never-drawn physics space holding a motionless copy of the structure's
/// colliders, outer hull and interior both, at structure-local coordinates. A rider's position,
/// velocity and orientation are structure-local; its world pose is always structure × local.
/// However the ship flies, rolls or orbits, the character controller only ever sees a still ship.
/// A structure may itself be in another's cabin world, to any depth (<see cref="Body.Holders"/>).
///
/// - <b>Joining</b>: a body in the zone's world that lands on (or, in the air, touches) a hull
///   joins that structure's cabin world, keeping its world position, velocity and orientation.
/// - <b>Inside</b>, down is the core's gravity (the zone's when the core is off). Walking out of an
///   airlock onto the hull never leaves the cabin world.
/// - <b>On the outer hull</b>, down is the hull face under the rider's feet when mag boots are on
///   (otherwise the same as inside), and weather reaches the rider. It lets go of the ship when it
///   jumps, or once it has been out of contact for a moment or drifted away from the hull; then it
///   goes into the space the ship is in, one level out, with its velocity there (ship plus its own) and, in space,
///   drifts off with that inertia.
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
        body.OnOuterHull = false;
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
    /// Whether an outer-hull rider lets go of its ship this tick. A jump lets go at once; otherwise
    /// only after it has been out of contact for <see cref="PhysicsRules.RidingData.LetGoAfter"/> while more than
    /// <see cref="PhysicsRules.RidingData.LetGoNear"/> off the hull,
    /// or has drifted more than <see cref="PhysicsRules.RidingData.LetGoDistance"/> from the hull,
    /// so walking over a bump or an edge never drops anyone. Inside the interior nothing lets go.
    /// </summary>
    public static bool LetGo(PhysicsRules.RidingData rules, Body rider, bool jumped, bool touching, float distanceFromHull, float dt)
    {
        if (rider.Frame == null) return false;
        if (!rider.OnOuterHull)
        {
            rider.LostContactFor = 0f;
            return false;
        }
        if (jumped) return true;
        rider.LostContactFor = touching ? 0f : rider.LostContactFor + dt;
        return rider.LostContactFor > rules.LetGoAfter && distanceFromHull > rules.LetGoNear || distanceFromHull > rules.LetGoDistance;
    }

    /// <summary>
    /// Stepping off a structure onto the ground (walkable-ship's StepOff): a rider out of the
    /// interior whose feet have left the hull's floor, with solid ground of the zone's own world
    /// within <paramref name="reach"/> under them, hands over to the zone's world at once. That is
    /// a rider walking out of a landed ship's door: its cabin world has no ground in it, so
    /// waiting for the let-go timer would drop it through where the ground is. Probed along the
    /// rider's world down; the structure it rides is never the ground it steps onto.
    /// </summary>
    public static bool StepsOntoGround(Body rider, bool onHullFloor, IWorldQuery zone, float reach, out Vector3 ground)
    {
        ground = default;
        if (rider.Frame == null || !rider.OnOuterHull || onHullFloor || zone == null) return false;
        Vector3 up = rider.WorldUp, feet = rider.WorldPosition;
        // From a step above the feet, so ground the feet have already sunk to (a tick of falling) still counts.
        if (!zone.Ray(feet + up * reach, feet - up * reach, Layers.Solid, rider.Frame, out RayHit hit)) return false;
        ground = hit.Point;
        return true;
    }

    /// <summary>How long the rider has been out of contact with the hull it rides, s.</summary>
    public static float OutOfContactFor(Body rider) => rider.LostContactFor;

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

    /// <summary>A direction in the world, in a structure's frame.</summary>
    public static Vector3 DirectionToLocal(Body structure, Vector3 worldDirection) => MathX.Unrotate(structure.WorldRotation, worldDirection);

    /// <summary>A structure-frame direction in the world.</summary>
    public static Vector3 DirectionToWorld(Body structure, Vector3 localDirection) => MathX.Rotate(structure.WorldRotation, localDirection);
}
