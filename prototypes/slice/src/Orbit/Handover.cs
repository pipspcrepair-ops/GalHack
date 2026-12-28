using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// A crossing's move into the next zone (ARCHITECTURE.md 4c), at once, in memory, on the main thread: a vessel with all that
/// is in its cabin, to any depth (every sleeper in a seat or aboard, every craft in it and whoever is in that), or the sleeper alone. Each
/// thing that goes leaves the old world by its handle, the innermost first, and joins the new one by its <c>Attach</c>, the outermost
/// first, so no list of steps is kept here. The bodies keep their identity
/// (shared physics' <see cref="PhysicsWorld.Release"/> and <see cref="PhysicsWorld.Adopt"/>: riders stay aboard, nothing lets
/// go) and their nodes move under the new zone (a vessel's, and its cabin with all in it; what each draws is hung there as its
/// body is bound), so nothing is ever in
/// both zones' worlds or in neither: there is no tick between leaving one and arriving in the other. The ledger's
/// <see cref="ZoneLedger.Move"/> runs the two halves (<see cref="Leave"/>, then <see cref="Join"/>) after auditing the move, and
/// marks the crosser's record dirty after them; a join that fails is joined back where it left.
/// </summary>
public static class Handover
{
    /// <summary>
    /// What is leaving a world: the thing carried (a vessel, or, null, the sleeper alone), every vessel and every sleeper that goes, each
    /// after what holds it, and the bodies in the order they left.
    /// </summary>
    public sealed record Leaving(Vessel Vessel, List<Vessel> Vessels, List<Survivor> Sleepers, Body Carried, List<Body> Bodies,
        N.Vector3 Position, N.Quaternion Rotation, N.Vector3 Velocity);

    /// <summary>The whole move: out of one world and into the other, as one step.</summary>
    public static List<Body> Move(SurfaceZone from, SurfaceZone to, Survivor survivor, Vessel vessel,
        N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Leaving l = Leave(from, survivor, vessel);
        Join(l, to, position, rotation, velocity);
        return l.Bodies;
    }

    /// <summary>
    /// Out of the old world: each thing by its handle, then the bodies as they are (its host lets go of each binding). What is carried
    /// leaves whatever it is itself in, which stays.
    /// </summary>
    public static Leaving Leave(SurfaceZone from, Survivor survivor, Vessel vessel)
    {
        if (vessel == null) survivor.LeaveAll();
        else vessel.LeaveAll();
        Body carried = vessel?.Body ?? survivor.Body;
        bool Goes(Body b) => b == carried || b.IsIn(carried);
        List<Vessel> vessels = from.Vessels.Where(v => Goes(v.Body)).OrderBy(v => v.Body.Depth).ToList();
        List<Survivor> sleepers = from.Sleepers.Select(s => s.Body).Where(s => Goes(s.Body)).OrderBy(s => s.Body.Depth).ToList();
        for (int i = sleepers.Count - 1; i >= 0; i--) sleepers[i].Attached.Detach();
        for (int i = vessels.Count - 1; i >= 0; i--) vessels[i].Attached.Detach();
        return new Leaving(vessel, vessels, sleepers, carried, from.Physics.Release(carried), carried.InParentPosition, carried.InParentRotation, carried.InParentVelocity);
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
            foreach (Survivor alone in l.Sleepers) alone.ViewFrame = N.Quaternion.Normalize(turn * alone.ViewFrame);
        }
        carried.InParentPosition = position;
        carried.InParentRotation = rotation;
        carried.InParentVelocity = velocity;

        to.Physics.Adopt(l.Bodies);
        foreach (Vessel v in l.Vessels)
        {
            to.Host.Bind(v.Body, v.Binding);
            v.Attach(to);
            Arrive(v.Body, v.Node, v.Binding);
            v.Cabin.Reparent(to, false); // (with all that is in it, and before what is in it is told anything)
            v.Cabin.Find();
        }
        foreach (Survivor s in l.Sleepers)
        {
            to.Host.Bind(s.Body, s.Binding);
            s.Attach(to);
            Arrive(s.Body, s.Node, s.Binding);
            s.Node.ResetPhysicsInterpolation();
        }

        // What is carried goes under the new world; what is in a cabin hangs in it, and goes with it.
        void Arrive(Body body, Node node, BodyBinding binding)
        {
            if (body != carried) return;
            node.Reparent(to, false);
            binding.Teleport();
        }
    }

    /// <summary>
    /// A join that failed, undone: the bodies out of whatever world took them and every handle it made let go of, then joined back
    /// where they left, as they were.
    /// </summary>
    public static void Back(Leaving l, SurfaceZone to, SurfaceZone from)
    {
        foreach (Survivor s in l.Sleepers)
            if (s.Attached.Joined) s.Attached.Detach();
        foreach (Vessel v in Enumerable.Reverse(l.Vessels))
            if (v.Attached.Joined) v.Attached.Detach();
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
