using System.Collections.Generic;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// What a query meets, by name (ARCHITECTURE.md section 6): each defined once here, so no caller builds a bitmask by hand. Its
/// bits are collision layers and look-target layers (<see cref="Layers"/>; targets are met only by <see cref="WorldQuery.Look"/>).
/// An aimed one (a look, a shot, a line of sight) passes the world's ignored bodies: colliders that only keep bodies apart.
/// </summary>
public readonly struct Mask
{
    public readonly uint Bits;
    public readonly bool Aimed;

    Mask(uint bits, bool aimed)
    {
        Bits = bits;
        Aimed = aimed;
    }

    /// <summary>The collision layers a physics query is given (a look-target layer is no body's).</summary>
    public uint Physics => Bits & ~Layers.Targets;

    /// <summary>This one without another's layers.</summary>
    public Mask Without(Mask other) => new(Bits & ~other.Bits, Aimed);

    /// <summary>This one and another's layers too.</summary>
    public Mask With(Mask other) => new(Bits | other.Bits, Aimed);

    // ---- Aimed ------------------------------------------------------------------------------------

    /// <summary>
    /// What eyes don't see through, for everyone's eyes alike (wildlife, townsfolk, raiders): the ground, hulls, trunks and
    /// boulders. Leaves and crowns are seen through (owner, 2 Dec: "what would play out the most naturally").
    /// </summary>
    public static readonly Mask Sight = new(Layers.World | Layers.Hull | Layers.Flora, true);

    /// <summary>
    /// What stops a shot, so what every firing line must be clear of: the ground, hulls, trunks and boulders, and crowns
    /// (owner, 2 Dec: "They shouldn't shoot through foliage"). Someone who sees you through leaves holds fire.
    /// </summary>
    public static readonly Mask ShotStop = new(Layers.World | Layers.Hull | Layers.Flora | Layers.Canopy, true);

    /// <summary>What keeps the weather off: a roof, a wall, the ground, a hull.</summary>
    public static readonly Mask Cover = new(Layers.World | Layers.Hull, true);

    /// <summary>
    /// E: the nearest usable thing along the look (ground, hulls, devices and bags, and what has no collider to aim at: bodies,
    /// caches, doors). Living things neither take it nor stop it.
    /// </summary>
    public static readonly Mask Use = new(Layers.World | Layers.Hull | Layers.Props | Layers.Usable, true);

    /// <summary>The ground and structures: where a build or a set-down lands, a splash sticks, a camera stands off.</summary>
    public static readonly Mask Solid = new(Layers.World | Layers.Hull, true);

    /// <summary>The Sleeper tool's beam: the ground, structures, devices and loose things, a place's furniture.</summary>
    public static readonly Mask Work = new(Layers.World | Layers.Hull | Layers.Props | Layers.Scenery, true);

    /// <summary>What a sleeper's body is kept out of, as it collides (the ground, structures, devices, trunks and crowns): where one can stand.</summary>
    public static readonly Mask Stand = new(Layers.PlayerMask, false);

    /// <summary>Structures' blocks only.</summary>
    public static readonly Mask Hulls = new(Layers.Hull, true);

    /// <summary>The living, creatures and people: what a shot or a blow meets, through the dead.</summary>
    public static readonly Mask Living = new(Layers.Creatures | Layers.People, true);

    /// <summary>The dead, creatures' and people's bodies: what is taken, past the living.</summary>
    public static readonly Mask Dead = new(Layers.Dead, true);

    /// <summary>Plants the tool cuts.</summary>
    public static readonly Mask Plants = new(Layers.Plants, true);

    /// <summary>In-world screens' glass, and what stands in front of it.</summary>
    public static readonly Mask Screens = new(Layers.Screens | Layers.World | Layers.Hull, true);

    /// <summary>A cabin world's inside: the structure you are in, its cargo and who is aboard, all on its one layer.</summary>
    public static readonly Mask Cabin = new(Layers.Interior, true);

    // ---- Not aimed: what bodies and things meet -----------------------------------------------------

    /// <summary>What stands outside a cabin, as those in it meet it (<see cref="Engine.Twins"/>).</summary>
    public static readonly Mask Twins = new(Layers.Twin, false);

    /// <summary>What a cabin's space has on layers of its own: the structure's still copy, and what stands there for something outside it.</summary>
    public static readonly Mask Held = new(Layers.CabinMask | Layers.Copy, false);

    /// <summary>What is fixed to the space it is in: the ground, trunks and crowns, a place and its furniture.</summary>
    public static readonly Mask Fixed = new(Layers.World | Layers.Flora | Layers.Canopy | Layers.Scenery, false);

    /// <summary>What lies loose, and the bodies of those who aren't walkers of the engine's.</summary>
    public static readonly Mask Loose = new(Layers.Props, false);

    /// <summary>The ground's own collision.</summary>
    public static readonly Mask Ground = new(Layers.World, false);

    /// <summary>What a bag or a chip comes to rest on: the ground, hulls, trees and crowns, a place's furniture.</summary>
    public static readonly Mask Rest = new(Layers.World | Layers.Hull | Layers.Flora | Layers.Canopy | Layers.Scenery, false);

    /// <summary>Trees, crowns and boulders: what a hull set down among them breaks or stands in.</summary>
    public static readonly Mask Trees = new(Layers.Flora | Layers.Canopy, false);

    /// <summary>What a whole blueprint set down clashes with: the ground, hulls, devices and loose things (plants are felled).</summary>
    public static readonly Mask Site = new(Layers.World | Layers.Hull | Layers.Props, false);

    /// <summary>What is built or fixed, no loose thing: hulls, places, a road's works, and the ground unless it is left out.</summary>
    public static readonly Mask Built = new(Layers.World | Layers.Hull, false);

    /// <summary>What a body collides with: its own mask.</summary>
    public static Mask Of(CollisionObject3D body) => new(body.CollisionMask, false);

    /// <summary>One of the body-mask table's (<see cref="Layers"/>): what a body of that kind meets (the engine-free rules ask a ray by these too).</summary>
    public static Mask Rules(uint bodyMask) => new(bodyMask, false);
}

/// <summary>A query's hit: where, the face's normal, how far from the start, and what (a collider, or a look target's thing).</summary>
public readonly struct QueryHit
{
    public readonly Vector3 Point, Normal;
    public readonly float Distance;
    /// <summary>The cabin it was met in (a look from aboard one, or into one), or null: met in the world asked.</summary>
    public readonly OwnWorld Cabin;
    /// <summary>A look target's thing, or null for a collider.</summary>
    public readonly object Thing;
    /// <summary>The collider met (null for a body made on the physics server alone, and for a look target).</summary>
    public readonly GodotObject Collider;
    /// <summary>The body met, as the physics server knows it, where it has no collider (a body made on the server alone, the flora's); and the shape of it met (-1 for a look target).</summary>
    public readonly Rid Rid;
    public readonly int Shape;

    public QueryHit(Vector3 point, Vector3 normal, float distance, OwnWorld cabin, object thing, GodotObject collider = null, Rid rid = default, int shape = -1)
    {
        (Point, Normal, Distance, Cabin, Thing, Collider, Rid, Shape) = (point, normal, distance, cabin, thing, collider, rid, shape);
    }
}

/// <summary>A look target met: how far along the look, its face, and what it is.</summary>
public readonly record struct LookTarget(float Distance, Vector3 Normal, object Thing);

/// <summary>
/// Things met along a look that are no collider (the creatures' hit spheres, a bag's ball, a door's box, a plant's column), each
/// answered by the world's own system, on its look-target layers (<see cref="Layers.Targets"/>). Only its world's
/// <see cref="WorldQuery.Look"/> asks.
/// </summary>
public interface ILookTargets
{
    /// <summary>The nearest of its things on <paramref name="layers"/> a line from a point along a unit direction meets within reach.</summary>
    bool Along(uint layers, Vector3 from, Vector3 dir, float reach, out LookTarget hit);
}


/// <summary>
/// Every ray and shape query of one world, on its own physics space (ARCHITECTURE.md rule 2 and section 6): one per world, held
/// by its <see cref="OwnWorld"/>. The look, the cabin and the ignore list are handled here once:
/// <list type="bullet">
/// <item><b>The look</b> (<see cref="Look"/>): the nearest thing along a line, a collider or a look target, whatever it is.</item>
/// <item><b>The cabin</b>: a look from aboard a structure reads that structure's cabin world for it (structure-local), and the
/// world beyond it, never the structure's own hull there; that world may be a cabin too, to any depth, and the cabins of the structures a
/// look passes, where they hold others, are read for those. What a structure holds is in its cabin's space and not in the one it stands in, so every ray, shape and point asked of a
/// world is asked of those too; only what moves bodies in one space asks that space alone (<c>...Here</c>).</item>
/// <item><b>The ignore list</b>: bodies that only keep bodies apart (the creatures' and people's blockers); an aimed query passes them.</item>
/// </list>
/// Its rays are cast by two ray nodes of its own (aimed and not, each keeping its exceptions), set and cast in place: a ray here
/// allocates nothing, where a ray through the space's own query makes a dictionary for its answer. Shape and point queries reuse
/// their parameters, so they allocate nothing beyond what Godot's own query does.
/// </summary>
public partial class WorldQuery : RefCounted
{
    Viewport _world;

    public WorldQuery() { }

    public WorldQuery(Viewport world) => _world = world;

    /// <summary>The meta a viewport that is no world of its own (a prototype's root) keeps its query under.</summary>
    static readonly StringName Held = "world_query";

    /// <summary>The query of the world a node is in: its <see cref="OwnWorld"/>'s, or, outside every one, its viewport's.</summary>
    public static WorldQuery Of(Node n)
    {
        if (OwnWorld.Of(n) is { } own) return own.Query;
        Viewport v = n.GetViewport();
        if (v.HasMeta(Held)) return v.GetMeta(Held).As<WorldQuery>();
        var q = new WorldQuery(v);
        v.SetMeta(Held, q);
        return q;
    }

    /// <summary>A structure somewhere in it holds another: a look may have more than this world's own space to ask.</summary>
    internal bool Nested => _world is OwnWorld { Holding.Count: > 0 };

    PhysicsDirectSpaceState3D Space => _world.FindWorld3D()?.DirectSpaceState;

    readonly PhysicsShapeQueryParameters3D _shape = new() { Margin = 0f, CollisionMask = 0 };
    readonly PhysicsPointQueryParameters3D _point = new() { CollisionMask = 0 };
    /// <summary>What each parameters object was last given (reading it back from Godot costs a call as setting it does).</summary>
    uint _shapeMask, _pointMask;
    readonly Godot.Collections.Array<Rid> _ignored = new(), _none = new();
    readonly Dictionary<(bool, Rid, Rid), Godot.Collections.Array<Rid>> _excludes = new();
    readonly List<ILookTargets> _targets = new();
    int _version;
    (Godot.Collections.Array<Rid> List, int Version) _shapeExcluding, _pointExcluding;

    /// <summary>A ray node of this world's, and what it was last given.</summary>
    sealed class Cast
    {
        public RayCast3D Node;
        public uint Mask;
        public bool BackFaces = true;
        public int Version = -1;
    }

    readonly Cast _aimed = new(), _plain = new();

    // ---- The ignore list and the look targets --------------------------------------------------------

    /// <summary>A body an aimed query passes: one that only keeps bodies apart (what is aimed at is its own target).</summary>
    public void Ignore(Rid body)
    {
        _ignored.Add(body);
        Changed();
    }

    public void Unignore(Rid body)
    {
        _ignored.Remove(body);
        Changed();
    }

    void Changed()
    {
        _version++;
        _excludes.Clear();
    }

    /// <summary>The ray node for a mask, in this world's tree (an internal child of its holder: no one else sees it), its exceptions the ignore list's if aimed.</summary>
    Cast CastFor(Mask mask)
    {
        Cast c = mask.Aimed ? _aimed : _plain;
        if (c.Node == null)
        {
            if (!_world.IsInsideTree()) return null;
            var node = new RayCast3D { Name = mask.Aimed ? "WorldQueryAimed" : "WorldQuery", Enabled = false, ExcludeParent = false, CollisionMask = 0, HitFromInside = false, HitBackFaces = true };
            c.Node = node;
            c.Mask = 0;
            c.BackFaces = true;
            c.Version = -1;
            _world.AddChild(node, false, Node.InternalMode.Back);
            Drop(c, node);
        }
        if (mask.Aimed && c.Version != _version)
        {
            c.Node.ClearExceptions();
            foreach (Rid r in _ignored) c.Node.AddExceptionRid(r);
            c.Version = _version;
        }
        if (c.Mask != mask.Physics) c.Node.CollisionMask = c.Mask = mask.Physics;
        return c;
    }

    /// <summary>
    /// Its world out of the tree, a ray node goes, and a new one is made on the next ray. (Apart from <see cref="CastFor"/>: a
    /// lambda there would capture its locals, and the closure be made on every ray.)
    /// </summary>
    static void Drop(Cast c, RayCast3D node) => node.TreeExiting += () =>
    {
        if (c.Node == node) c.Node = null;
        node.QueueFree();
    };

    /// <summary>A system of this world whose things a look meets with no collider.</summary>
    public void Add(ILookTargets targets)
    {
        if (!_targets.Contains(targets)) _targets.Add(targets);
    }

    public void Remove(ILookTargets targets) => _targets.Remove(targets);

    /// <summary>What a query on a mask passes: the ignored bodies if it is aimed, and up to two of its own.</summary>
    Godot.Collections.Array<Rid> Excluding(bool aimed, Rid a, Rid b)
    {
        if (!a.IsValid && !b.IsValid) return aimed ? _ignored : _none;
        if (_excludes.TryGetValue((aimed, a, b), out var list)) return list;
        if (_excludes.Count > 256) _excludes.Clear(); // (bodies come and go: the old ones are forgotten now and then)
        list = aimed ? new Godot.Collections.Array<Rid>(_ignored) : new Godot.Collections.Array<Rid>();
        if (a.IsValid) list.Add(a);
        if (b.IsValid) list.Add(b);
        _excludes[(aimed, a, b)] = list;
        return list;
    }

    /// <summary>Hands a parameters object its exclusions only when they changed (Godot copies them each time they're set).</summary>
    bool Stale(ref (Godot.Collections.Array<Rid> List, int Version) held, Godot.Collections.Array<Rid> list)
    {
        if (held.List == list && held.Version == _version) return false;
        held = (list, _version);
        return true;
    }

    // ---- Rays -------------------------------------------------------------------------------------

    /// <summary>The first thing between two points on a mask (<paramref name="backFaces"/>: false passes faces seen from behind).</summary>
    public bool Ray(Vector3 from, Vector3 to, Mask mask, out QueryHit hit, Rid skip = default, bool backFaces = true)
    {
        bool found = Ray(from, to, mask, out hit, skip, default, backFaces);
        if (!Nested) return found;
        Transform3D stands = ((OwnWorld)_world).InWorld?.Invoke() ?? Transform3D.Identity;
        Vector3 eye = stands * from, way = stands * to - eye;
        float best = found ? hit.Distance : way.Length();
        if (best < 1e-6f) return found;
        if (!Within((OwnWorld)_world, eye, way.Normalized(), mask.Without(Mask.Held), null, skip, ref best, ref hit)) return found;
        Transform3D back = stands.AffineInverse();
        hit = new QueryHit(back * hit.Point, (back.Basis * hit.Normal).Normalized(), hit.Distance, hit.Cabin, null, hit.Collider, hit.Rid, hit.Shape);
        return true;
    }

    /// <summary>The first thing between two points in this one's own space, whatever the structures in it hold.</summary>
    internal bool RayHere(Vector3 from, Vector3 to, Mask mask, out QueryHit hit, Rid skip = default, Rid also = default) => Ray(from, to, mask, out hit, skip, also, true);

    /// <summary>Nothing on a mask between two points.</summary>
    public bool Clear(Vector3 from, Vector3 to, Mask mask, Rid skip = default) => !Ray(from, to, mask, out _, skip);

    bool Ray(Vector3 from, Vector3 to, Mask mask, out QueryHit hit, Rid skip, Rid also, bool backFaces)
    {
        hit = default;
        Cast c;
        if (mask.Physics == 0 || (c = CastFor(mask)) == null) return false;
        RayCast3D ray = c.Node;
        if (c.BackFaces != backFaces) ray.HitBackFaces = c.BackFaces = backFaces;
        ray.Position = from;
        ray.TargetPosition = to - from;
        if (skip.IsValid) ray.AddExceptionRid(skip);
        if (also.IsValid) ray.AddExceptionRid(also);
        ray.ForceRaycastUpdate();
        if (skip.IsValid) ray.RemoveExceptionRid(skip);
        if (also.IsValid) ray.RemoveExceptionRid(also);
        if (!ray.IsColliding()) return false;
        Vector3 point = ray.GetCollisionPoint();
        GodotObject collider = ray.GetCollider();
        // (A body made on the physics server alone, the flora's, is known only by its body: read then, as rays are many.)
        hit = new QueryHit(point, ray.GetCollisionNormal(), from.DistanceTo(point), null, null, collider, collider == null ? ray.GetColliderRid() : default, ray.GetColliderShape());
        return true;
    }

    /// <summary>
    /// The look: the nearest thing along a line from <paramref name="eye"/> (unit <paramref name="dir"/>) within reach, on a mask,
    /// a collider or a look target. From aboard a structure (<paramref name="aboard"/>: its cabin), its cabin answers for it (structure-local),
    /// and the space it stands in is asked past the structure's own hull, out through every cabin to this world;
    /// <paramref name="skip"/> is passed too (the camera's own craft), and so is a structure that looks out itself, hull and cabin (<paramref name="own"/>: its cabin).
    /// </summary>
    public bool Look(Vector3 eye, Vector3 dir, float reach, Mask mask, out QueryHit hit, OwnWorld aboard = null, Rid skip = default, OwnWorld own = null)
    {
        hit = default;
        float best = reach;
        bool found = false;
        if (mask.Physics != 0)
        {
            // Out from where the look starts: each cabin it is in, itself on the cabin's one layer and whatever stands in it on the look's own.
            OwnWorld from = own;
            for (OwnWorld w = aboard; w != null && w.Query != this; w = w.Outer)
            {
                found |= Nearest(w, eye, dir, mask.With(Mask.Cabin), from, skip, ref best, ref hit);
                from = w;
            }
            // Then this world, never the structure the look starts in (its cabin answered for it).
            if (Ray(eye, eye + dir * best, mask, out QueryHit m, from?.Hull.GetRid() ?? default, skip, true) && m.Distance <= best)
            {
                best = m.Distance;
                hit = m;
                found = true;
            }
            if (_world is OwnWorld world) found |= Within(world, eye, dir, mask, from, skip, ref best, ref hit);
        }
        foreach (ILookTargets t in _targets)
        {
            if (!t.Along(mask.Bits, eye, dir, best, out LookTarget m) || m.Distance >= best) continue;
            best = m.Distance;
            hit = new QueryHit(eye + dir * m.Distance, m.Normal, m.Distance, null, m.Thing);
            found = true;
        }
        return found;
    }

    /// <summary>What a look meets in a cabin nearer than the best so far, and in the cabins of the structures in it; never the hull of the one it comes out of.</summary>
    static bool Nearest(OwnWorld cabin, Vector3 eye, Vector3 dir, Mask mask, OwnWorld from, Rid skip, ref float best, ref QueryHit hit)
    {
        bool found = false;
        Transform3D frame = cabin.InWorld(), toLocal = frame.AffineInverse();
        if (cabin.Query.Ray(toLocal * eye, toLocal * (eye + dir * best), mask, out QueryHit c, from?.Hull.GetRid() ?? default, skip, true) && c.Distance <= best)
        {
            best = c.Distance;
            hit = new QueryHit(frame * c.Point, (frame.Basis * c.Normal).Normalized(), c.Distance, cabin, null, c.Collider, c.Rid, c.Shape);
            found = true;
        }
        return found | Within(cabin, eye, dir, mask.Without(Mask.Cabin), from, skip, ref best, ref hit);
    }

    /// <summary>The same in the cabins of the structures standing in a world, those that hold structures of their own: a structure's own walls are met as its hull, out here.</summary>
    static bool Within(OwnWorld world, Vector3 eye, Vector3 dir, Mask mask, OwnWorld but, Rid skip, ref float best, ref QueryHit hit)
    {
        bool found = false;
        foreach (OwnWorld w in world.Holding)
            if (w != but) found |= Nearest(w, eye, dir, mask, null, skip, ref best, ref hit);
        return found;
    }

    // ---- Shapes and points ------------------------------------------------------------------------

    void Shape(Shape3D shape, Transform3D at, Mask mask, Rid skip, Rid also = default)
    {
        _shape.Shape = shape;
        _shape.Transform = at;
        if (_shapeMask != mask.Physics) _shape.CollisionMask = _shapeMask = mask.Physics;
        Godot.Collections.Array<Rid> excluding = Excluding(mask.Aimed, skip, also);
        if (Stale(ref _shapeExcluding, excluding)) _shape.Exclude = excluding;
    }

    /// <summary>
    /// As the most a question with a shape may answer: everything there is. The engine stops at the number asked for, with no word that there was more and in no order, so who needs the deepest or
    /// every thing met asks for all, and only who needs to know whether there is any gives a number.
    /// </summary>
    public const int All = int.MaxValue;

    /// <summary>The first room asked for of <see cref="All"/> (a full answer is asked for again with four times it), and the most: past that it is cut short, and says so in the log.</summary>
    const int FirstRoom = 32, MostRoom = FirstRoom << 10;

    /// <summary>Whether an answer is to be left as it is, though it filled the room it was given.</summary>
    static bool Enough(int max, int room)
    {
        if (max != All) return true;
        if (room < MostRoom) return false;
        GD.PushWarning($"a shape asked about meets {room} things or more: what is past them was not heard of");
        return true;
    }

    /// <summary>
    /// Up to <paramref name="max"/> bodies a shape placed so overlaps in each space (each: "rid", "collider", "shape"), or <see cref="All"/> of them. A body whose shape is made of faces counts
    /// once for each face met, so what the asker would pass over (the ground under a wide box) can be all it hears of: that goes in <paramref name="without"/>.
    /// </summary>
    public Godot.Collections.Array<Godot.Collections.Dictionary> Overlaps(Shape3D shape, Transform3D at, Mask mask, int max, Rid skip = default, IReadOnlyCollection<Rid> without = null)
    {
        var found = OverlapsHere(shape, at, mask, max, skip, without: without);
        if (Nested)
            foreach (OwnWorld w in ((OwnWorld)_world).Holding)
                found.AddRange(w.Query.Overlaps(shape, w.In((OwnWorld)_world).AffineInverse() * at, mask.Without(Mask.Held), max, skip, without));
        return found;
    }

    /// <summary>The same in this one's own space, whatever the structures in it hold.</summary>
    internal Godot.Collections.Array<Godot.Collections.Dictionary> OverlapsHere(Shape3D shape, Transform3D at, Mask mask, int max, Rid skip = default, Rid also = default, IReadOnlyCollection<Rid> without = null)
    {
        PhysicsDirectSpaceState3D space = Space;
        if (space == null) return new Godot.Collections.Array<Godot.Collections.Dictionary>();
        Shape(shape, at, mask, skip, also);
        LeaveOut(without);
        for (int room = max == All ? FirstRoom : max; ; room *= 4)
        {
            var found = space.IntersectShape(_shape, room);
            if (found.Count < room || Enough(max, room)) return found;
        }
    }

    /// <summary>A shape placed so overlaps anything on a mask.</summary>
    public bool Touches(Shape3D shape, Transform3D at, Mask mask, Rid skip = default) => Overlaps(shape, at, mask, 1, skip).Count > 0;

    /// <summary>Up to <paramref name="max"/> contact pairs (a point on the shape, a point on what it is in) of a shape placed so, or <see cref="All"/> of them.</summary>
    public Godot.Collections.Array<Vector3> Collide(Shape3D shape, Transform3D at, Mask mask, int max, Rid skip = default, IReadOnlyCollection<Rid> without = null)
    {
        PhysicsDirectSpaceState3D space = Space;
        if (space == null) return new Godot.Collections.Array<Vector3>();
        if (Nested)
        {
            Godot.Collections.Array<Vector3> all = CollideHere(space, shape, at, mask, max, skip, without);
            foreach (OwnWorld w in ((OwnWorld)_world).Holding)
            {
                Transform3D its = w.In((OwnWorld)_world);
                foreach (Vector3 p in w.Query.Collide(shape, its.AffineInverse() * at, mask.Without(Mask.Held), max, skip, without)) all.Add(its * p);
            }
            return all;
        }
        return CollideHere(space, shape, at, mask, max, skip, without);
    }

    /// <summary>The same in this one's own space, whatever the structures in it hold.</summary>
    internal Godot.Collections.Array<Vector3> CollideHere(Shape3D shape, Transform3D at, Mask mask, int max, Rid skip, IReadOnlyCollection<Rid> without, Rid also = default) =>
        Space is { } space ? CollideHere(space, shape, at, mask, max, skip, without, also) : new Godot.Collections.Array<Vector3>();

    Godot.Collections.Array<Vector3> CollideHere(PhysicsDirectSpaceState3D space, Shape3D shape, Transform3D at, Mask mask, int max, Rid skip, IReadOnlyCollection<Rid> without, Rid also = default)
    {
        Shape(shape, at, mask, skip, also);
        LeaveOut(without);
        for (int room = max == All ? FirstRoom : max; ; room *= 4)
        {
            Godot.Collections.Array<Vector3> points = space.CollideShape(_shape, room);
            if (points.Count < room * 2 || Enough(max, room)) return points;
        }
    }

    /// <summary>
    /// What touches a body's shapes, asked shape by shape where a node of it stands (<see cref="HullTouch"/>): what it may meet, what is left out and how near is near are set once for the hundreds of
    /// questions of a tick. By the node's own space, not the world the node is in: a copy put by may stand in none.
    /// </summary>
    internal sealed class Touching
    {
        readonly PhysicsShapeQueryParameters3D _ask;
        readonly Godot.Collections.Array<Rid> _without = new();
        PhysicsDirectSpaceState3D _space;

        /// <param name="skin">how near counts as touching, m</param>
        public Touching(float skin) => _ask = new() { Margin = skin };

        /// <summary>Questions put since <see cref="Of"/>.</summary>
        public int Asked { get; private set; }

        /// <summary>To be asked where this node stands: all it collides with but itself and that one, and whoever walks. False where it stands nowhere.</summary>
        public bool Of(CollisionObject3D node, Rid but)
        {
            Asked = 0;
            _space = PhysicsServer3D.BodyGetSpace(node.GetRid()) is { IsValid: true } space ? PhysicsServer3D.SpaceGetDirectState(space) : null;
            if (_space == null) return false;
            _without.Clear();
            _without.Add(node.GetRid());
            if (but.IsValid) _without.Add(but);
            _ask.Exclude = _without;
            _ask.CollisionMask = node.CollisionMask | Layers.Player;
            return true;
        }

        /// <summary>Asked no more of that one, or of anything on that layer.</summary>
        public void Leave(Rid body)
        {
            _without.Add(body);
            _ask.Exclude = _without;
        }

        public void Leave(uint layer) => _ask.CollisionMask &= ~layer;

        /// <summary>Whether a shape placed so touches anything.</summary>
        public bool Any(Shape3D shape, Transform3D at)
        {
            Place(shape, at);
            return _space.IntersectShape(_ask, 1).Count > 0;
        }

        /// <summary>The one contact a shape placed so is deepest in ("point", "normal", "rid", "collider_id"), or nothing.</summary>
        public Godot.Collections.Dictionary Deepest(Shape3D shape, Transform3D at)
        {
            Place(shape, at);
            return _space.GetRestInfo(_ask);
        }

        void Place(Shape3D shape, Transform3D at)
        {
            Asked++;
            _ask.Shape = shape;
            _ask.Transform = at;
        }
    }

    /// <summary>These left out as well of the next question asked with the shape.</summary>
    void LeaveOut(IReadOnlyCollection<Rid> without)
    {
        if (without is not { Count: > 0 }) return;
        var excluding = new Godot.Collections.Array<Rid>(_shapeExcluding.List);
        foreach (Rid r in without) excluding.Add(r);
        _shape.Exclude = excluding;
        _shapeExcluding = default; // (set again for the next question)
    }

    /// <summary>The nearest contact of a shape placed so: the point on what it touches, and that face's normal.</summary>
    public bool Rest(Shape3D shape, Transform3D at, Mask mask, out Vector3 point, out Vector3 normal, Rid skip = default)
    {
        if (RestHere(shape, at, mask, out point, out normal, skip)) return true;
        if (!Nested) return false;
        foreach (OwnWorld w in ((OwnWorld)_world).Holding)
        {
            Transform3D its = w.In((OwnWorld)_world);
            if (!w.Query.Rest(shape, its.AffineInverse() * at, mask.Without(Mask.Held), out point, out normal, skip)) continue;
            (point, normal) = (its * point, (its.Basis * normal).Normalized());
            return true;
        }
        return false;
    }

    bool RestHere(Shape3D shape, Transform3D at, Mask mask, out Vector3 point, out Vector3 normal, Rid skip)
    {
        point = normal = default;
        PhysicsDirectSpaceState3D space = Space;
        if (space == null) return false;
        Shape(shape, at, mask, skip);
        Godot.Collections.Dictionary r = space.GetRestInfo(_shape);
        if (r.Count == 0) return false;
        point = r["point"].AsVector3();
        normal = r["normal"].AsVector3();
        return true;
    }

    /// <summary>A body on a mask holds this point.</summary>
    public bool Holds(Vector3 at, Mask mask, Rid skip = default)
    {
        PhysicsDirectSpaceState3D space = Space;
        if (space == null) return false;
        _point.Position = at;
        if (_pointMask != mask.Physics) _point.CollisionMask = _pointMask = mask.Physics;
        Godot.Collections.Array<Rid> excluding = Excluding(mask.Aimed, skip, default);
        if (Stale(ref _pointExcluding, excluding)) _point.Exclude = excluding;
        if (space.IntersectPoint(_point, 1).Count > 0) return true;
        if (!Nested) return false;
        foreach (OwnWorld w in ((OwnWorld)_world).Holding)
            if (w.Query.Holds(w.In((OwnWorld)_world).AffineInverse() * at, mask.Without(Mask.Held), skip)) return true;
        return false;
    }
}

/// <summary>A node whose static bodies are one solid thing cut up for streaming: the ground's columns, a place's blocks. Every other body is a thing of its own.</summary>
public interface IOneSolid
{
    /// <summary>The thing a body belongs to: the node whose bodies are one, or the body itself (by its rid).</summary>
    static object Of(GodotObject collider, Rid body)
    {
        for (Node n = collider as Node; n != null; n = n.GetParent())
            if (n is IOneSolid) return n;
        return body;
    }
}
