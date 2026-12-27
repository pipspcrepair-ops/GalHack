using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// A crossing's move into the next zone (ARCHITECTURE.md 4c), at once, in memory, on the main thread: a vessel with whoever
/// rides in its cabin (the sleeper in its seat or aboard), or the sleeper alone. Each thing that goes leaves the old world by
/// its handle and joins the new one by its <c>Attach</c>, so no list of steps is kept here. The bodies keep their identity
/// (shared physics' <see cref="PhysicsWorld.Release"/> and <see cref="PhysicsWorld.Adopt"/>: riders stay aboard, nothing lets
/// go) and their nodes move under the new zone (a vessel's cabin, and anyone in it, inside its hull; what it draws is hung there as its
/// body is bound), so nothing is ever in
/// both zones' worlds or in neither: there is no tick between leaving one and arriving in the other. The ledger's
/// <see cref="ZoneLedger.Move"/> runs the two halves (<see cref="Leave"/>, then <see cref="Join"/>) after auditing the move, and
/// marks the crosser's record dirty after them; a join that fails is joined back where it left.
/// </summary>
public static class Handover
{
    /// <summary>What is leaving a world: the thing carried (a vessel, or the sleeper alone), whether the sleeper goes with it, and the bodies in the order they left.</summary>
    public sealed record Leaving(Survivor Survivor, Vessel Vessel, bool Sleeper, bool Riding, Body Carried, List<Body> Bodies,
        N.Vector3 Position, N.Quaternion Rotation, N.Vector3 Velocity);

    /// <summary>The whole move: out of one world and into the other, as one step.</summary>
    public static List<Body> Move(SurfaceZone from, SurfaceZone to, Survivor survivor, Vessel vessel,
        N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Leaving l = Leave(from, survivor, vessel);
        Join(l, to, position, rotation, velocity);
        return l.Bodies;
    }

    /// <summary>Out of the old world: each thing by its handle, then the bodies as they are (its host lets go of each binding).</summary>
    public static Leaving Leave(SurfaceZone from, Survivor survivor, Vessel vessel)
    {
        Body carried = vessel?.Body ?? survivor.Body;
        bool riding = vessel != null && survivor.Body.Frame == vessel.Body;
        bool sleeper = vessel == null || riding; // the sleeper goes with what is carried
        vessel?.Attached.Detach();
        if (sleeper) survivor.Attached.Detach();
        List<Body> moving = from.Physics.Release(carried);
        return new Leaving(survivor, vessel, sleeper, riding, carried, moving, carried.InParentPosition, carried.InParentRotation, carried.InParentVelocity);
    }

    /// <summary>
    /// Into a world (the one gone to, or, put back, the one left): the carried body at its new place, turn and velocity (riders keep
    /// their place aboard: their positions are the cabin's), the bodies and their bindings, then each thing by its Attach.
    /// </summary>
    public static void Join(Leaving l, SurfaceZone to, N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Body carried = l.Carried;
        N.Quaternion turn = N.Quaternion.Normalize(rotation * N.Quaternion.Conjugate(carried.InParentRotation));
        carried.InParentAngularVelocity = N.Vector3.Transform(carried.InParentAngularVelocity, turn);
        if (l.Vessel == null)
        {
            carried.InParentUp = N.Vector3.Transform(carried.InParentUp, turn);
            l.Survivor.ViewFrame = N.Quaternion.Normalize(turn * l.Survivor.ViewFrame);
        }
        carried.InParentPosition = position;
        carried.InParentRotation = rotation;
        carried.InParentVelocity = velocity;

        to.Physics.Adopt(l.Bodies);
        Vessel vessel = l.Vessel;
        Survivor survivor = l.Survivor;
        if (vessel != null)
        {
            to.Host.Bind(vessel.Body, vessel.Binding);
            vessel.Attach(to);
            vessel.Node.Reparent(to, false);
            vessel.Binding.Teleport();
        }
        if (l.Sleeper)
        {
            to.Host.Bind(survivor.Body, survivor.Binding);
            survivor.Attach(to);
            if (!l.Riding)
            {
                survivor.Node.Reparent(to, false);
                survivor.Binding.Teleport();
            }
            survivor.Node.ResetPhysicsInterpolation();
        }
    }

    /// <summary>
    /// A join that failed, undone: the bodies out of whatever world took them and every handle it made let go of, then joined back
    /// where they left, as they were.
    /// </summary>
    public static void Back(Leaving l, SurfaceZone to, SurfaceZone from)
    {
        if (l.Vessel?.Attached.Joined == true) l.Vessel.Attached.Detach();
        if (l.Sleeper && l.Survivor.Attached.Joined) l.Survivor.Attached.Detach();
        if (WorldsHolding(l.Carried, to) > 0) to.Physics.Release(l.Carried);
        Join(l, from, l.Position, l.Rotation, l.Velocity);
    }

    /// <summary>Which zones' worlds a body is registered in (the atomic check: exactly one).</summary>
    public static int WorldsHolding(Body body, params SurfaceZone[] zones)
    {
        int n = 0;
        foreach (SurfaceZone z in zones)
            if (z != null && z.IsNodeReady() && Contains(z.Physics.Bodies, body)) n++;
        return n;
    }

    static bool Contains(IReadOnlyList<Body> bodies, Body b)
    {
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i] == b) return true;
        return false;
    }
}
