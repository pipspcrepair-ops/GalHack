using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Vessels;

namespace Slice.Surface;

/// <summary>
/// A thing that stands or lies in a world with no core <see cref="Body"/> of its own: a dropped bag, a device set down. It is in two parts, as a body's thing
/// is: its collider, in the physics space of what holds it, and what it draws (<see cref="Drawn"/>), in the drawn world by what holds it.
/// Its owner says where it is; the world puts both parts there (<see cref="SurfaceZone.Put"/>), and nothing else does.
/// </summary>
public interface IPlaced
{
    /// <summary>The structure whose cabin it is in, or null: it is in the world itself.</summary>
    Vessel HeldBy { get; set; }
    /// <summary>Its place in the frame of what holds it: the simulation's own.</summary>
    Transform3D At { get; set; }
    /// <summary>False while nothing meets it (a bag in the air).</summary>
    bool Solid { get; }
    StaticBody3D Collider { get; }
    Drawn Drawn { get; }
}

public partial class SurfaceZone
{
    /// <summary>
    /// A thing's collider and what it draws put where it is now (<see cref="IPlaced.At"/>), by what holds it: a query this tick meets it
    /// there, on its space's layer. It is drawn there at once, or, <paramref name="going"/> there by itself, on its way from its last tick's place.
    /// </summary>
    public void Put(IPlaced thing, bool going = false)
    {
        StaticBody3D body = thing.Collider;
        Node space = thing.HeldBy == null ? this : thing.HeldBy.Cabin;
        if (body.GetParent() == null) space.AddChild(body);
        else if (body.GetParent() != space) body.Reparent(space, false);
        body.Transform = thing.At;
        body.CollisionLayer = !thing.Solid ? 0u : thing.HeldBy == null ? Layers.Props : Layers.Interior;
        body.ForceUpdateTransform(); // it collides where it is at once, not from the scene's next flush
        if (going) thing.Drawn.Place(thing.At);
        else thing.Drawn.Hang(thing.HeldBy == null ? DrawnRoot : thing.HeldBy.Drawn, thing.At);
        thing.Drawn.Holder = thing.HeldBy?.Body;
    }

    /// <summary>A thing handed to a structure's cabin, or (null) to the world itself, at the true place it has.</summary>
    public void Hold(IPlaced thing, Vessel by)
    {
        Transform3D at = TruePlace(thing);
        thing.HeldBy = by;
        thing.At = Frame(by).AffineInverse() * at;
        Put(thing);
    }

    /// <summary>Where a thing is in the world itself, whatever holds it: the simulation's own, never where it is drawn.</summary>
    public static Transform3D TruePlace(IPlaced thing) => Frame(thing.HeldBy) * thing.At;

    /// <summary>A structure's frame in the world (the world's own for none), as its body has it.</summary>
    static Transform3D Frame(Vessel v) => v == null ? Transform3D.Identity : new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot());

    /// <summary>A thing gone from the world: its collider and what it draws, together.</summary>
    public static void TakeAway(IPlaced thing)
    {
        thing.Collider.QueueFree();
        thing.Drawn.Leave();
    }
}
