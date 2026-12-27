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
///
/// <para>Several in one cabin with nothing near any of them ask once for all (<see cref="Company"/>): a ship under way mostly has nothing beside it.</para>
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

    /// <summary>
    /// The walkers in one cabin this tick, and what the first of them to move learns for all: whether anything at all stands near any of them, asked once in each
    /// space out from the cabin, of a box round everything they could reach. Nothing in the box, nothing for any of them; anything in it, and each asks
    /// for itself. The answer holds all the tick: structures have moved before the first walker does, and between two walkers' turns only other walkers move,
    /// by less than <see cref="Spare"/>.
    /// </summary>
    sealed class Company
    {
        public ulong Tick, Found;
        public int Count;
        public Vector3 Low, High;
        public Mask Meets;
        /// <summary>Whether something is near, by how many spaces out; as many as have been asked.</summary>
        public readonly List<bool> Near = new();
    }

    /// <summary>What the box round a company is grown by beyond their reach, m.</summary>
    const float Spare = 1f;

    readonly Dictionary<Body, Company> _companies = new();
    readonly BoxShape3D _box = new();

    /// <summary>For tests: each walker asks for itself all the same, <see cref="Spared"/> counts the times it needn't have, and <see cref="Missed"/> those when it found something the one search didn't.</summary>
    public bool Prove { get; set; }
    public int Spared { get; private set; }
    public int Missed { get; private set; }

    /// <summary>Those who walk in a cabin this tick; null where asking once saves nothing: somebody alone in it, or something stood near one of them in the last tick.</summary>
    Company With(Body cabin, float dt)
    {
        if (!_companies.TryGetValue(cabin, out Company c)) _companies[cabin] = c = new Company();
        if (c.Tick != _tick)
        {
            (c.Tick, c.Count, c.Low, c.High, c.Meets) = (_tick, 0, Vector3.Inf, -Vector3.Inf, default);
            c.Near.Clear();
            foreach (Body b in _host.World.Bodies)
            {
                if (b.Frame != cabin || _host.BindingOf(b) is not CharacterBinding { Carried: false } walker) continue;
                Vector3 middle = (b.InParentPosition + b.InParentUp * (b.Shape.Height * 0.5f)).ToGodot(), all = Vector3.One * (b.Shape.Height * 0.5f + b.Shape.Radius + Reach(b, dt));
                (c.Low, c.High) = (c.Low.Min(middle - all), c.High.Max(middle + all));
                Mask meets = Mask.Of(walker.Character);
                c.Meets = c.Count++ == 0 ? meets : c.Meets.With(meets);
            }
        }
        return c.Count > 1 && c.Found + 1 < _tick ? c : null;
    }

    /// <summary>How far from its skin a walker could meet something this tick, m: a step up, down or on from its way.</summary>
    float Reach(Body walker, float dt) => _host.World.Rules.Walking.StepHeight + 0.05f + walker.InParentVelocity.Length() * dt;

    /// <summary>Whether anything stands near any of a company, <paramref name="moved"/> m further off for how fast what holds them goes. <paramref name="at"/>: the box's middle and axes in the space asked.</summary>
    bool Anything(Company c, WorldQuery space, Transform3D at, float moved, Mask mask, Rid hull)
    {
        Vector3 size = (c.High - c.Low + Vector3.One * (2f * (moved + Spare))).Ceil(); // (whole metres: they walk, and it needn't change with every step)
        if (_box.Size != size) _box.Size = size;
        return space.Overlaps(_box, at, mask, 1, hull).Count > 0;
    }

    /// <summary>Before a walker in a cabin moves: everything outside that it could meet on its way this tick, in every space out from the cabin.</summary>
    /// <param name="mask">what it meets, wherever it is</param>
    internal void Around(Body walker, Mask mask, float dt)
    {
        if (walker.Frame == null || _host.SpaceOf == null) return;
        Company all = With(walker.Frame, dt);
        N.Vector3 centre = all == null ? default : ((all.Low + all.High) * 0.5f).ToNumerics();
        float reach = Reach(walker, dt), moved = 0f;
        int level = 0;
        OwnWorld cabin = OwnWorld.Of(_host.SpaceOf(walker));
        N.Vector3 middle = walker.InParentPosition + walker.InParentUp * (walker.Shape.Height * 0.5f);
        Transform3D into = Transform3D.Identity; // (from the space asked to the walker's)
        Basis stands = Riding.FromTo(N.Vector3.UnitY, walker.InParentUp).ToBasis();
        bool still = true;
        mask = mask.Without(Mask.Twins);
        foreach (Body h in walker.Holders)
        {
            middle = h.InParentPoint(middle);
            if (all != null) centre = h.InParentPoint(centre);
            into *= GodotMath.TransformOf(h).AffineInverse();
            still &= h.InParentVelocity.LengthSquared() < PhysicsWorld.Still * PhysicsWorld.Still;
            Node space = _host.SpaceOf(h);
            if (_host.BindingOf(h)?.Collider is not { } hull || !space.IsInsideTree()) return;
            moved += h.InParentVelocity.Length() * (1f / 60f);
            WorldQuery query = WorldQuery.Of(space);
            Basis axes = into.Basis.Inverse();
            bool near = true;
            if (all != null)
            {
                if (all.Near.Count == level) all.Near.Add(Anything(all, query, new Transform3D(axes, centre.ToGodot()), moved, (still ? all.Meets : all.Meets.Without(Mask.Fixed)).Without(Mask.Twins), hull.GetRid()));
                near = all.Near[level++];
                if (!near && !Prove) continue;
            }
            bool found = Search(query, cabin.Space, into, new Transform3D(axes * stands, middle.ToGodot()), walker.Shape, reach + moved, still ? mask : mask.Without(Mask.Fixed), hull.GetRid());
            if (found && _companies.TryGetValue(walker.Frame, out Company c)) c.Found = _tick;
            if (near) continue;
            Spared++;
            if (found) Missed++;
        }
    }

    /// <summary>Stands every shape within a walker's reach in one space, each once however many hits it gave; whether there was any.</summary>
    bool Search(WorldQuery space, Rid cabin, Transform3D into, Transform3D at, in StuckShape walker, float reach, Mask mask, Rid hull)
    {
        float radius = walker.Radius + reach, height = walker.Height + 2f * reach;
        if (_near.Radius < radius || _near.Radius > radius + 0.1f || _near.Height < height || _near.Height > height + 0.1f) (_near.Height, _near.Radius) = (height + 0.05f, radius + 0.05f);
        Godot.Collections.Array<Godot.Collections.Dictionary> hits;
        while ((hits = space.Overlaps(_near, at, mask, _most, hull)).Count >= _most) _most *= 2;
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
        return hits.Count > 0;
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
        _companies.Remove(body);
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
