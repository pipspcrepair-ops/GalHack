using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// Everything a thing draws, under one node: its look, its effects, its lights and marks. It stands apart from what collides. A body's own
/// node holds its shapes, in the physics space of whatever holds it, and draws nothing; this hangs in the drawn world.
///
/// <para>A small thing's (a sleeper's, a crate's, a bag's, a device's) hangs under its holder's own Drawn, or under the world's one root
/// (<see cref="PhysicsHost.DrawnRoot"/>) when nothing holds it. Its transform is its place in its holder's frame, so what lies still aboard is
/// never written, and a holder takes all of that along by one write of its own.</para>
///
/// <para>A structure's hangs under the root whatever holds it, and its transform is its place in the world, so nothing leaves the tree as it
/// changes hands. It is written on the same ticks as its holder's, and stands with it exactly on every tick; between two of a turning
/// holder's the one goes straight and the other round, which parts them by a hair: 0.09 mm a metre out from the holder's origin at 90 degrees a second.</para>
///
/// <para>One owner writes it: a <see cref="Body"/>'s is its world's <see cref="PhysicsHost"/>, as each tick ends and as the body is put
/// somewhere. The engine blends each level between its last two ticks and composes them down the tree, so a thing is drawn where it is at any
/// depth. Nothing in the simulation reads it.</para>
///
/// <para>It takes the name of what it draws, so its parts read the same in a log wherever it hangs.</para>
/// </summary>
public partial class Drawn : Node3D
{
    /// <summary>The body whose Drawn it hangs by now, null for the world's root.</summary>
    internal Body Holder;

    // Its place at the last tick it was written (_tick), and the one before that.
    Transform3D _at = Transform3D.Identity, _was = Transform3D.Identity;
    ulong _tick;

    /// <summary>Its place a tick ago, which this tick's frames are drawn from.</summary>
    Transform3D Before => _tick == Godot.Engine.GetPhysicsFrames() ? _was : _at;

    /// <summary>Its place this tick, drawn on its way there from the last. A place it has already isn't written: says whether it was.</summary>
    public bool Place(Transform3D at)
    {
        if (at == _at) return false;
        (_was, _tick) = (Before, Godot.Engine.GetPhysicsFrames());
        Transform = _at = at;
        return true;
    }

    /// <summary>Put somewhere: drawn there at once, and on no way to it.</summary>
    public void Set(Transform3D at)
    {
        Transform = _at = _was = at;
        ResetPhysicsInterpolation();
    }

    /// <summary>Hung by a holder (its Drawn, or a world's root) and put at a place in its frame.</summary>
    public void Hang(Node3D holder, Transform3D at)
    {
        if (GetParent() == null) holder.AddChild(this);
        else if (GetParent() != holder) Reparent(holder, false);
        Set(at);
    }

    /// <summary>
    /// Handed to another holder on its way: hung there where it was drawn at the last tick, and drawn on from that to its place now, so it
    /// neither stops, jumps nor trails as it changes hands. Both places are in the new holder's frame.
    /// </summary>
    internal void Cross(Node3D holder, Body by, Transform3D was, Transform3D at)
    {
        Reparent(holder, false);
        (Holder, _was, _at, _tick) = (by, was, at, Godot.Engine.GetPhysicsFrames());
        Redraw();
    }

    /// <summary>Drawn on from its last tick's place to this one's, and each thing it holds the same, whatever the engine had of them.</summary>
    void Redraw()
    {
        Transform = Before;
        ResetPhysicsInterpolation(); // (its place a tick ago; and it drops the reset the engine keeps for whatever enters the tree, which would hold it still till the next tick)
        Transform = _at;
        foreach (Node n in GetChildren())
            if (n is Drawn held) held.Redraw();
    }

    /// <summary>The one way it goes: whatever else hangs by it is handed up to its own holder, as it is drawn, then it is freed with all that is its own.</summary>
    public void Leave()
    {
        foreach (Node n in GetChildren())
            if (n is Drawn held) held.Cross(GetParentNode3D(), Holder, Before * held.Before, _at * held._at);
        QueueFree();
    }
}
