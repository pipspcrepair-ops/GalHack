using System.Collections.Generic;
using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// What stands near a cabin outside it, as whoever is in the cabin meets it (ARCHITECTURE.md 2, "Cabins nest to any depth"). A walker lives in one physics
/// space, so what is really in another is met there as its twin: a body of the physics server's own in the cabin's space, sharing the real one's shape and
/// put where it is, in the cabin's axes, just before the walker moves. It answers for the real thing (<see cref="PhysicsHost.BodyOf"/>), and is on a layer of its own
/// (<see cref="Layers.Twin"/>), so only a walker's own sweep and the feel of its feet meet it: a look meets the real thing where it is.
///
/// <para>Every space out from the cabin is asked, so in a craft in a ship's bay the ship's own walls and what stands in its bay are met as well as the world. What moves is met
/// always; what is fixed to a space (its ground, trees, a place) only while all between it and the walker is as good as still in it (<see cref="PhysicsWorld.Still"/>): a
/// deck flown low doesn't have the hills raked through it.</para>
///
/// <para>One for each shape near, shared by all who are in that cabin. Out of everyone's reach it is switched off, and gone a second later.</para>
/// </summary>
public sealed class Twins
{
    readonly PhysicsHost _host;
    readonly Dictionary<(Rid Space, Rid Real, int Shape), Twin> _twins = new();
    readonly Dictionary<Rid, Twin> _byBody = new();
    readonly List<(Rid, Rid, int)> _gone = new();
    readonly SphereShape3D _near = new();
    ulong _tick;

    sealed class Twin
    {
        public Rid Body, Shape, Real;
        public int Index;
        public Transform3D At;
        public ulong Seen;
        public bool On;
    }

    /// <summary>Ticks a twin nobody is near is kept, switched off.</summary>
    const ulong Kept = 60;

    /// <summary>The most shapes round one walker in one space.</summary>
    const int Most = 64;

    public Twins(PhysicsHost host)
    {
        _host = host;
        host.World.Unregistered += Without;
    }

    /// <summary>How many stand now, and how many were put somewhere else in the last tick.</summary>
    public int Count { get; private set; }
    public int Put { get; private set; }

    /// <summary>What a server body is the twin of: the real one, and which shape of it. False: it is no twin.</summary>
    public bool RealOf(Rid body, out Rid real, out int shape)
    {
        bool twin = _byBody.TryGetValue(body, out Twin t);
        (real, shape) = twin ? (t.Real, t.Index) : (default, -1);
        return twin;
    }

    /// <summary>Before a walker in a cabin moves: everything outside that it could meet on its way this tick, in every space out from the cabin.</summary>
    /// <param name="mask">what it meets in the world</param>
    /// <param name="reach">how far from its middle it could, m</param>
    internal void Around(Body walker, uint mask, float reach)
    {
        if (walker.Frame == null || _host.SpaceOf == null) return;
        OwnWorld cabin = OwnWorld.Of(_host.SpaceOf(walker));
        N.Vector3 middle = walker.InParentPosition + walker.InParentUp * (walker.Shape.Height * 0.5f);
        Transform3D into = Transform3D.Identity; // (from the space asked to the walker's)
        bool still = true;
        foreach (Body h in walker.Holders)
        {
            middle = h.InParentPoint(middle);
            into *= GodotMath.TransformOf(h).AffineInverse();
            still &= h.InParentVelocity.LengthSquared() < PhysicsWorld.Still * PhysicsWorld.Still;
            Node space = _host.SpaceOf(h);
            if (_host.BindingOf(h)?.Collider is not { } hull || !space.IsInsideTree()) return;
            // A bay's own walls and what is set down in it are on its one layer.
            uint meets = h.Frame == null ? mask : mask | Layers.Interior;
            if (!still) meets &= ~Fixed;
            _near.Radius = reach + (h.InParentVelocity.Length() * (1f / 60f));
            foreach (Godot.Collections.Dictionary hit in WorldQuery.Of(space).Overlaps(_near, new Transform3D(Basis.Identity, middle.ToGodot()), Mask.Rules(meets), Most, hull.GetRid()))
                Stand(cabin.Space, into, (Rid)hit["rid"], hit["collider"].AsGodotObject(), (int)hit["shape"]);
        }
    }

    /// <summary>What is fixed to the space it is in.</summary>
    const uint Fixed = Layers.World | Layers.Flora | Layers.Canopy | Layers.Scenery;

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
            _twins[(space, real, index)] = _byBody[t.Body] = t;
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
        _byBody.Clear();
    }

    void Free((Rid, Rid, int) key)
    {
        if (!_twins.Remove(key, out Twin t)) return;
        _byBody.Remove(t.Body);
        PhysicsServer3D.FreeRid(t.Body);
    }
}
