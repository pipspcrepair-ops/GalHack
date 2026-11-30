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
/// go) and their nodes move under the new zone (a vessel's cabin, and anyone in it, inside its hull), so nothing is ever in
/// both zones' worlds or in neither: there is no tick between leaving one and arriving in the other. The crosser's record is
/// marked dirty by the caller (<see cref="ZoneLedger.Moved"/>). (Root-fix task T3.3a audits the move for loss or duplication
/// first, before anything leaves.)
/// </summary>
public static class Handover
{
    /// <summary>What moved: the bodies, in the order they left.</summary>
    public static List<Body> Move(SurfaceZone from, SurfaceZone to, Survivor survivor, Vessel vessel,
        N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Body carried = vessel?.Body ?? survivor.Body;
        bool riding = vessel != null && survivor.Body.Frame == vessel.Body;
        bool sleeper = vessel == null || riding; // the sleeper goes with what is carried

        // Out of the old world: each thing by its handle, then the bodies as they are (its host lets go of each binding).
        vessel?.Attached.Detach();
        if (sleeper) survivor.Attached.Detach();
        List<Body> moving = from.Physics.Release(carried);
        foreach (Body b in moving) from.Host.Query.Forget(b);

        // The new place. Riders keep their place aboard (their positions are the cabin's).
        N.Quaternion turn = N.Quaternion.Normalize(rotation * N.Quaternion.Conjugate(carried.Rotation));
        carried.AngularVelocity = N.Vector3.Transform(carried.AngularVelocity, turn);
        if (vessel == null)
        {
            carried.Up = N.Vector3.Transform(carried.Up, turn);
            survivor.ViewFrame = N.Quaternion.Normalize(turn * survivor.ViewFrame);
        }
        carried.Position = position;
        carried.Rotation = rotation;
        carried.Velocity = velocity;

        // Into the new world: the bodies and their bindings, then each thing by its Attach.
        to.Physics.Adopt(moving);
        if (vessel != null)
        {
            to.Host.Bind(vessel.Body, vessel.Binding);
            vessel.Attach(to);
            vessel.Node.Reparent(to, false);
            vessel.Binding.Teleport();
            vessel.Node.ResetPhysicsInterpolation();
        }
        if (sleeper)
        {
            to.Host.Bind(survivor.Body, survivor.Binding);
            survivor.Attach(to);
            if (!riding)
            {
                survivor.Node.Reparent(to, false);
                survivor.Binding.Teleport();
            }
            survivor.Node.ResetPhysicsInterpolation();
        }
        return moving;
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
