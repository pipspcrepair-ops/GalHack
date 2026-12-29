using System.Collections.Generic;
using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// What stands near a walker in another space than its own, as it meets it (ARCHITECTURE.md 2, "Cabins nest to any depth"). A walker lives in one physics
/// space, so what is really in another is met there as its twin: a body of the physics server's own in the walker's space, sharing the real one's shape and
/// put where it is, in that space's axes, just before the walker moves. It answers for the real thing (<see cref="PhysicsHost.BodyOf"/>), and is on a layer of its own
/// (<see cref="Layers.Twin"/>), so only a walker's own sweep and the feel of its feet meet it: a look meets the real thing where it is.
///
/// <para>Every space out from the walker's is asked, so in a craft in a ship's bay the ship's own walls and what stands in its bay are met as well as the world; and, on the way, the cabin of
/// every structure near that holds others, for those: a craft standing half out of a bay is met from the ground beside it. What moves is met
/// always; what is fixed to a space (its ground, trees, a place) only while all between it and the walker is as good as still in it (<see cref="PhysicsWorld.Still"/>): a
/// deck flown low doesn't have the hills raked through it.</para>
///
/// <para>One for each shape near, shared by all who are in that cabin. Out of everyone's reach it is switched off, and gone a second later.</para>
/// </summary>
public sealed class Twins
{
    readonly PhysicsHost _host;
    readonly Dictionary<(Rid Space, Rid Real, int Shape), Twin> _twins = new();
    readonly List<(Rid, Rid, int)> _gone = new();
    readonly CapsuleShape3D _near = new();
    ulong _tick, _asked;

    sealed class Twin
    {
        public Rid Body, Shape, Real;
        public int Index;
        public Transform3D At;
        /// <summary>The tick it was last near anyone, and the search that last stood it.</summary>
        public ulong Seen, Asked;
        public bool On;
    }

    /// <summary>Ticks a twin nobody is near is kept, switched off.</summary>
    const ulong Kept = 60;

    /// <summary>
    /// The hits a search has room for. The engine gives one for each triangle of a mesh, so rough ground could fill it by itself and leave out what stands on it:
    /// a search that comes back full is made again with twice the room, which is kept.
    /// </summary>
    int _most = 64;

    static readonly Variant TheBody = "rid", TheShape = "shape", TheCollider = "collider"; // (made once: each is a string of the engine's)

    public Twins(PhysicsHost host)
    {
        _host = host;
        host.World.Unregistered += Without;
    }

    /// <summary>How many stand now, and how many were put somewhere else in the last tick.</summary>
    public int Count { get; private set; }
    public int Put { get; private set; }

    /// <summary>How many there are in the engine, those switched off too.</summary>
    public int Standing => _twins.Count;

    /// <summary>Before a walker in a cabin moves: everything outside that it could meet on its way this tick, in every space out from the cabin.</summary>
    /// <param name="mask">what it meets, wherever it is</param>
    /// <param name="reach">how far from its skin it could, m</param>
    internal void Around(Body walker, Mask mask, float reach)
    {
        if (_host.SpaceIn == null || OwnWorld.Of(_host.SpaceOf(walker)) is not { } own || walker.Frame == null && own.Holding.Count == 0) return;
        N.Vector3 middle = walker.InParentPosition + walker.InParentUp * (walker.Shape.Height * 0.5f);
        Transform3D into = Transform3D.Identity; // (from the space asked to the walker's)
        Basis stands = Riding.FromTo(N.Vector3.UnitY, walker.InParentUp).ToBasis();
        bool still = true;
        mask = mask.Without(Mask.Twins);
        _reach = walker.Shape.Radius + walker.Shape.Height + reach;
        Held(own, own.Space, into, new Transform3D(stands, middle.ToGodot()), walker.Shape, reach, mask, null);
        OwnWorld from = own;
        foreach (Body h in walker.Holders)
        {
            middle = h.InParentPoint(middle);
            into *= GodotMath.TransformOf(h).AffineInverse();
            still &= h.InParentVelocity.LengthSquared() < PhysicsWorld.Still * PhysicsWorld.Still;
            Node space = _host.SpaceOf(h);
            if (_host.BindingOf(h)?.Collider is not { } hull || !space.IsInsideTree()) return;
            reach += h.InParentVelocity.Length() * (1f / 60f);
            var at = new Transform3D(into.Basis.Inverse() * stands, middle.ToGodot());
            OwnWorld outer = OwnWorld.Of(space);
            Search(outer.Query, own.Space, into, at, walker.Shape, reach, still ? mask : mask.Without(Mask.Fixed), hull.GetRid());
            Held(outer, own.Space, into, at, walker.Shape, reach, mask, from);
            from = outer;
        }
    }

    float _reach;

    /// <summary>And what the structures in one space hold, near enough: in their cabins, never the walls of those, which are met as their hulls.</summary>
    void Held(OwnWorld space, Rid into, Transform3D to, Transform3D at, in StuckShape walker, float reach, Mask mask, OwnWorld but)
    {
        foreach (OwnWorld w in space.Holding)
        {
            if (w == but || _host.BodyOf(w.Hull) is not Body holder || _host.BindingOf(holder)?.Shapes is not { } shapes) continue;
            Transform3D its = GodotMath.TransformOf(holder);
            float far = _reach + reach + shapes.Bounds.Size.Length();
            if ((its * shapes.Bounds.GetCenter()).DistanceSquaredTo(at.Origin) > far * far) continue;
            Transform3D there = its.AffineInverse() * at;
            Search(w.Query, into, to * its, there, walker, reach + holder.InParentVelocity.Length() * (1f / 60f), mask.Without(Mask.Held), default);
            Held(w, into, to * its, there, walker, reach, mask, null);
        }
    }

    /// <summary>Stands every shape within a walker's reach in one space, each once however many hits it gave.</summary>
    void Search(WorldQuery space, Rid cabin, Transform3D into, Transform3D at, in StuckShape walker, float reach, Mask mask, Rid hull)
    {
        float radius = walker.Radius + reach, height = walker.Height + 2f * reach;
        if (_near.Radius < radius || _near.Radius > radius + 0.1f || _near.Height < height || _near.Height > height + 0.1f) (_near.Height, _near.Radius) = (height + 0.05f, radius + 0.05f);
        Godot.Collections.Array<Godot.Collections.Dictionary> hits;
        while ((hits = space.OverlapsHere(_near, at, mask, _most, hull)).Count >= _most) _most *= 2;
        _asked++;
        (Rid Real, int Index) last = default;
        foreach (Godot.Collections.Dictionary hit in hits)
        {
            (Rid Real, int Index) shape = ((Rid)hit[TheBody], (int)hit[TheShape]);
            if (shape == last) continue; // (a mesh's come one after another)
            last = shape;
            if (_twins.TryGetValue((cabin, shape.Real, shape.Index), out Twin t) && t.Asked == _asked) continue;
            Stand(cabin, into, shape.Real, hit[TheCollider].AsGodotObject(), shape.Index);
        }
    }

    void Stand(Rid space, Transform3D into, Rid real, GodotObject collider, int index)
    {
        Rid shape = PhysicsServer3D.BodyGetShape(real, index);
        if (!_twins.TryGetValue((space, real, index), out Twin t))
        {
            t = new Twin { Body = PhysicsServer3D.BodyCreate(), Real = real, Index = index, At = new Transform3D(Basis.Identity, Vector3.Inf) };
            PhysicsServer3D.BodySetMode(t.Body, PhysicsServer3D.BodyMode.Static);
            PhysicsServer3D.BodySetCollisionLayer(t.Body, 0);
            PhysicsServer3D.BodySetCollisionMask(t.Body, 0);
            if (collider != null) PhysicsServer3D.BodyAttachObjectInstanceId(t.Body, collider.GetInstanceId());
            _twins[(space, real, index)] = t;
        }
        bool first = !t.Shape.IsValid;
        if (t.Shape != shape)
        {
            if (!first) PhysicsServer3D.BodyClearShapes(t.Body);
            PhysicsServer3D.BodyAddShape(t.Body, shape);
            t.Shape = shape;
        }
        // A registered body is where the tick has it now, which the engine is told as it steps; anything else, where the engine has it.
        Transform3D at = into * (_host.BodyOf(collider) is Body b ? GodotMath.TransformOf(b) : collider is Node3D n ? n.GlobalTransform : (Transform3D)PhysicsServer3D.BodyGetState(real, PhysicsServer3D.BodyState.Transform))
            * PhysicsServer3D.BodyGetShapeTransform(real, index);
        if (at != t.At)
        {
            PhysicsServer3D.BodySetState(t.Body, PhysicsServer3D.BodyState.Transform, t.At = at);
            Put++;
        }
        if (first) PhysicsServer3D.BodySetSpace(t.Body, space); // (whole, where it stands)
        if (!t.On) PhysicsServer3D.BodySetCollisionLayer(t.Body, Layers.Twin);
        t.On = true;
        t.Seen = _tick;
        t.Asked = _asked;
    }

    /// <summary>A tick begins: what nobody was near in the last one is switched off, and what nobody has been for a second goes.</summary>
    internal void Tick()
    {
        _tick++;
        Count = Put = 0;
        if (_twins.Count == 0) return;
        _gone.Clear();
        foreach (var (key, t) in _twins)
        {
            if (t.Seen + 1 >= _tick) { Count++; continue; }
            if (t.On) PhysicsServer3D.BodySetCollisionLayer(t.Body, 0);
            t.On = false;
            if (t.Seen + Kept < _tick) _gone.Add(key);
        }
        foreach (var key in _gone) Free(key);
    }

    /// <summary>A structure left this world: its cabin goes with it, and no twin of this world's is left in there.</summary>
    void Without(Body body)
    {
        if (_twins.Count == 0 || body.Kind is BodyKind.Player or BodyKind.Creature or BodyKind.Crate) return;
        All();
    }

    /// <summary>Every one goes (the next tick stands again what is near).</summary>
    internal void All()
    {
        foreach (Twin t in _twins.Values) PhysicsServer3D.FreeRid(t.Body);
        _twins.Clear();
    }

    void Free((Rid, Rid, int) key)
    {
        if (!_twins.Remove(key, out Twin t)) return;
        PhysicsServer3D.FreeRid(t.Body);
    }
}
