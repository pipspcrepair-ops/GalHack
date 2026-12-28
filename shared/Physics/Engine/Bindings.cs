using System.Collections.Generic;
using System.Linq;
using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// Ties one registered <see cref="Body"/> to the node that represents it in the engine. The
/// body is the truth for kinematic bodies (the binding writes the node); for free rigid bodies
/// the engine integrates and the binding reads the result back.
/// </summary>
public abstract class BodyBinding
{
    public Body Body { get; internal set; }

    /// <summary>The node whose transform is the body's.</summary>
    public abstract Node3D Node { get; }

    /// <summary>The collision object the engine sees (for ray exclusion and collider lookups).</summary>
    public abstract CollisionObject3D Collider { get; }

    /// <summary>What the body draws, given to its host (<see cref="PhysicsHost.Draws"/>), or null: a body whose look its view places itself.</summary>
    public Drawn Drawn { get; internal set; }

    /// <summary>The host it is bound in, null in none.</summary>
    internal PhysicsHost Host;

    /// <summary>What held its body when the host last put its bodies in the order they move in.</summary>
    internal Body Ordered;

    /// <summary>Kinematic bodies move in this order: hulls first (each after the one it is in), then creatures, then characters (riders need their hull moved first).</summary>
    public virtual int MoveOrder => 0;

    /// <summary>Before forces: read anything the engine changed since the last tick.</summary>
    public virtual void Sync(PhysicsHost host, float dt) { }

    /// <summary>What the engine's step stopped it on is judged, once every body has been read back.</summary>
    public virtual void Strike(PhysicsHost host) { }

    /// <summary>Kinematic bodies: sweep through the world with collisions and report the contacts.</summary>
    public virtual void Move(PhysicsHost host, float dt) { }

    /// <summary>After the tick: free bodies hand their summed force and impulse to the engine.</summary>
    public virtual void Flush(PhysicsHost host, float dt) { }

    /// <summary>The body was moved by the rules (a rescue, a placement): its node is put there, at rest, and what it draws with it, at once.</summary>
    public void Teleport()
    {
        Put();
        Host?.Put(this);
    }

    /// <summary>Puts the node where the body is, at rest.</summary>
    protected abstract void Put();

    /// <summary>Its body changed hands: its node into the space it is in now, where it is there. What it draws follows as the tick ends (<see cref="PhysicsHost"/>'s Draw).</summary>
    internal virtual void Cross(Node space)
    {
        if (Node.GetParent() != space) Node.Reparent(space, false);
        Put();
    }

    /// <summary>
    /// The body was carried this tick (a landed vessel riding its host): put the node there,
    /// smoothly, without resetting its interpolation. Where it already stands it isn't set again: that would wake it in the
    /// engine, and with it all that touches it.
    /// </summary>
    public virtual void Follow()
    {
        Transform3D at = GodotMath.TransformOf(Body);
        if (Node.GlobalTransform != at) Node.GlobalTransform = at;
    }

    /// <summary>Something changed nearby: wake a sleeping engine body.</summary>
    public virtual void Wake() { }
}

/// <summary>
/// A structure's hull flown kinematically (vessels): one CharacterBody3D whose shapes are the
/// structure's per-chunk colliders, swept with MoveAndCollide so it slides and glances off what
/// it meets. Ported from ship-handling's Vessel.Move.
/// </summary>
public sealed class HullBinding : BodyBinding
{
    public readonly CharacterBody3D Hull;
    readonly StructureShapes _shapes;
    readonly List<Contact> _contacts = new();
    readonly HashSet<(ulong, int)> _seen = new();

    /// <param name="shapes">the structure's shapes, on the hull now or about to be moved onto it: a turn goes by them as they stand</param>
    public HullBinding(CharacterBody3D hull, StructureShapes shapes)
    {
        Hull = hull;
        _shapes = shapes;
        hull.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
        hull.CollisionLayer = Layers.Hull;
        hull.CollisionMask = Layers.VesselMask;
        hull.SafeMargin = 0.02f;
    }

    public override Node3D Node => Hull;
    public override CollisionObject3D Collider => Hull;

    /// <summary>How far along gravity a still hull feels for what it rests on, m.</summary>
    const float RestProbe = 0.03f;
    KinematicCollision3D _rest;

    /// <summary>The transform last checked for the trees it was put into while asleep.</summary>
    Transform3D _put;

    /// <summary>Its rotation after the last tick: where a turn this tick starts from.</summary>
    N.Quaternion _turned;
    bool _turnedSet;

    /// <summary>A turn leaving every shape no deeper than this in what it touches is clear, m (resting contact).</summary>
    const float TurnSlop = 0.005f;

    /// <summary>The shares of a refused turn tried, largest first; none clear, it keeps the orientation it had.</summary>
    static readonly float[] TurnShares = { 1f, 0.5f, 0.25f };

    public override void Move(PhysicsHost host, float dt)
    {
        Body b = Body;
        // A turn the rules made this tick (the flight model's, a hover's tilt, a hit's or a crash's kick, settling level after
        // a landing) is swept: it never takes the hull into a solid (T1.16). A placement isn't a turn (Teleport: T4.8's).
        if (_turnedSet && b.InParentRotation != _turned) b.InParentRotation = SweptTurn(b, _turned, b.InParentRotation);
        _turned = b.InParentRotation;
        _turnedSet = true;
        // Turning, gear lifts and settling happened in the rules. Where it already stands it isn't set again: every shape and
        // mesh a hull holds is told of a move, and a still wreck of two thousand of them was told every tick.
        Transform3D at = GodotMath.TransformOf(b);
        if (Hull.GlobalTransform != at) Hull.GlobalTransform = at;
        if (b.Asleep)
        {
            // At rest it isn't swept. What set it where it stands (settling onto its legs, a placement, a toss lying as it
            // landed) put it there without a sweep: the trees it was put into break, as a hull swept onto them breaks them.
            // Nothing else moves it (T1.16): an overlap is prevented, never fixed by moving the hull out of it.
            if (Hull.GlobalTransform != _put && host.World.Flora is { } flora) BreakTrees(flora);
            _put = Hull.GlobalTransform;
            return;
        }

        Vector3 before = b.InParentVelocity.ToGodot(), velocity = before;
        Vector3 motion = before * dt;
        _contacts.Clear();
        _seen.Clear();
        b.OnFloor = false;

        // Always move at least once, even standing still: that is what pushes a hull back out
        // if turning swung it into a rock.
        bool pressed = false;
        for (int i = 0; i < 4; i++)
        {
            Vector3 from = Hull.GlobalPosition;
            KinematicCollision3D hit = Hull.MoveAndCollide(motion, false, Hull.SafeMargin);
            if (hit == null)
            {
                // Pushed back out of the safe margin and moved on, with nothing reported: pressing on something slower than
                // the margin a tick, or a move that ends just touching it. Trees it presses on are met all the same (the rules may
                // break them), never hung on unseen, and stop its way into them as one the sweep meets does (left with it, it hit
                // them again the next tick).
                pressed = (Hull.GlobalPosition - from - motion).LengthSquared() > 1e-8f;
                if (pressed && Hull.MoveAndCollide(Vector3.Zero, true, Hull.SafeMargin, true, 4) is { } rest)
                    for (int k = 0; k < rest.GetCollisionCount(); k++)
                    {
                        if (rest.GetCollider(k) != null || rest.GetColliderId(k) != 0) continue;
                        Add(host, rest, k);
                        Vector3 against = rest.GetNormal(k);
                        if (velocity.Dot(against) < 0f) velocity = velocity.Slide(against);
                    }
                break;
            }
            Vector3 n = hit.GetNormal();
            // A node gone: what it hit was freed this very tick (a streamed chunk), nothing to push against.
            if (hit.GetCollider() == null && hit.GetColliderId() != 0) break;
            Add(host, hit, 0);
            if (velocity.Dot(n) < 0f) velocity = velocity.Slide(n);
            motion = hit.GetRemainder().Slide(n);
            if (motion.LengthSquared() < 1e-10f) break;
        }
        // At rest on something the sweep (of no motion) never meets it: feel a hair along gravity for what holds it, so a
        // hull lying still after a crash knows it is down and comes to rest. So does one still coming down onto it, slower than
        // the margin a tick: held there and told of nothing, a ship on its hull never knew it was down. (Never one going faster: a hover rover brushing a
        // crater's wall on its way out was kicked by it, and refused the slope.)
        if (_contacts.Count == 0 && before.LengthSquared() * dt * dt < (pressed ? Hull.SafeMargin * Hull.SafeMargin : 1e-4f))
        {
            N.Vector3 g = host.World.GravityAt(b);
            if (g.LengthSquared() > 1e-6f)
            {
                _rest ??= new KinematicCollision3D();
                if (Hull.TestMove(Hull.GlobalTransform, N.Vector3.Normalize(g).ToGodot() * RestProbe, _rest, Hull.SafeMargin) && _rest.GetCollider() is GodotObject under)
                {
                    Body other = host.BodyOf(under);
                    _contacts.Add(new Contact(_rest.GetPosition().ToNumerics(), _rest.GetNormal().ToNumerics(), other,
                        other != null ? Surface.Body : GodotQuery.SurfaceOf(under)));
                }
            }
        }
        b.InParentPosition = Hull.GlobalPosition.ToNumerics();
        b.InParentVelocity = host.World.ResolveContacts(b, _contacts, before.ToNumerics(), velocity.ToNumerics());
    }

    /// <summary>One contact per thing met: per node, or per shape of a body made on the physics server alone (the flora's: each a tree's part).</summary>
    void Add(PhysicsHost host, KinematicCollision3D hit, int k)
    {
        GodotObject collider = hit.GetCollider(k);
        if (!_seen.Add(collider != null ? (collider.GetInstanceId(), -1) : (hit.GetColliderRid(k).Id, hit.GetColliderShapeIndex(k)))) return;
        Body other = host.BodyOf(collider);
        Surface surface = other != null ? Surface.Body : collider != null ? GodotQuery.SurfaceOf(collider) : GodotQuery.SurfaceOf(hit.GetColliderRid(k));
        _contacts.Add(new Contact(hit.GetPosition(k).ToNumerics(), hit.GetNormal(k).ToNumerics(), other, surface,
            collider == null ? GodotQuery.PartOf(surface, hit.GetColliderRid(k), hit.GetColliderShapeIndex(k)) : null));
    }

    protected override void Put()
    {
        _turned = Body.InParentRotation; // set, not turned: nothing to sweep
        Hull.GlobalTransform = GodotMath.TransformOf(Body);
        Hull.ResetPhysicsInterpolation();
    }

    /// <summary>
    /// Breaks the trees a hull at rest was put into (set down landed, settled or turned without a sweep): a structure coming
    /// down into a tree breaks it, as the shared rules break one it is swept onto. Rock and everything else it was put into
    /// it is left in: the hold that keeps it from being put there is T4.8's.
    /// </summary>
    void BreakTrees(IFloraField flora)
    {
        if (!Hull.IsInsideTree() || !Bounds()) return;
        WorldQuery world = WorldQuery.Of(Hull);
        Rid self = Hull.GetRid();
        // Nothing near at all (in the air): one query of its bounds, and done.
        _near ??= new BoxShape3D();
        _near.Size = _local.Size + Vector3.One * 0.02f;
        if (!world.Touches(_near, Hull.GlobalTransform * new Transform3D(Basis.Identity, _local.GetCenter()), Mask.Trees, self)) return;
        Vector3 middle = Hull.GlobalTransform * _local.GetCenter();
        foreach (CollisionShape3D cs in _shapes.All)
        {
            if (cs.Disabled) continue;
            foreach (Godot.Collections.Dictionary hit in world.Overlaps(cs.Shape, cs.GlobalTransform, Mask.Trees, 32, self))
            {
                Rid body = (Rid)hit["rid"];
                int shape = (int)hit["shape"];
                if (!flora.TreeAt(GodotQuery.PartOf(Surface.Flora, body, shape), out FloraTree tree)) continue;
                Vector3 at = PhysicsServer3D.BodyGetShapeTransform(body, shape).Origin;
                flora.Fell(tree.Id, at.ToNumerics(), (at - middle).ToNumerics());
            }
        }
    }

    /// <summary>
    /// The turn from <paramref name="from"/> to <paramref name="to"/> where the hull stands, swept: taken whole if it leaves
    /// every shape clear (resting contact) or no deeper into any one solid thing than it already was in that thing (so what it is
    /// stuck in lets it into nothing else, and it can still turn its way out), else the largest share of it that does (half, a
    /// quarter), else none. A turn cut short stops its spin there: what stopped it holds it, as the sweep holds a move. Nothing is
    /// moved out of anything.
    /// </summary>
    N.Quaternion SweptTurn(Body b, N.Quaternion from, N.Quaternion to)
    {
        if (!Hull.IsInsideTree() || !Bounds()) return to;
        WorldQuery world = WorldQuery.Of(Hull);
        Rid self = Hull.GetRid();
        Mask solid = Mask.Of(Hull).Without(Mask.Trees); // trees break when a hull meets them: they never hold a turn
        Vector3 at = b.InParentPosition.ToGodot();
        Transform3D Pose(N.Quaternion q) => new(new Basis(q.ToGodot()), at);
        // Nothing near the turned hull at all (in the air): one query of its bounds, and the turn stands.
        _near ??= new BoxShape3D();
        _near.Size = _local.Size + Vector3.One * 0.02f;
        if (!world.Touches(_near, Pose(to) * new Transform3D(Basis.Identity, _local.GetCenter()), solid, self)) return to;
        Dictionary<object, float> was = null;
        foreach (float share in TurnShares)
        {
            N.Quaternion q = share >= 1f ? to : N.Quaternion.Slerp(from, to, share);
            Dictionary<object, float> deep = Depths(world, Pose(q), solid, self);
            if (deep.Count > 0) was ??= Depths(world, Pose(from), solid, self);
            if (deep.All(d => d.Value <= was.GetValueOrDefault(d.Key))) return Stop(q, share); // no deeper than it was: never a little more each tick
        }
        return Stop(from, 0f);

        N.Quaternion Stop(N.Quaternion q, float share)
        {
            if (share < 1f)
            {
                b.InParentAngularVelocity = N.Vector3.Zero;
                if (b.Controller is VesselController vessel) vessel.LocalSpin = N.Vector3.Zero;
            }
            return q;
        }
    }

    /// <summary>
    /// How deep the hull lies, at a pose, in each solid thing it is more than touching (<see cref="TurnSlop"/>), m: its deepest shape in
    /// it. A thing is a body, or what several of them make up (<see cref="IOneSolid"/>).
    /// </summary>
    Dictionary<object, float> Depths(WorldQuery world, Transform3D pose, Mask mask, Rid self)
    {
        var deep = new Dictionary<object, float>();
        foreach (CollisionShape3D cs in _shapes.All)
        {
            if (cs.Disabled) continue;
            Transform3D at = pose * cs.Transform;
            float most = Deepest(null);
            if (most <= TurnSlop) continue;
            // Asked of each thing it is in on its own, with the others left out: the contacts don't say whose they are.
            var things = world.Overlaps(cs.Shape, at, mask, 32, self).Select(h => (Rid: (Rid)h["rid"], Of: IOneSolid.Of(h["collider"].AsGodotObject(), (Rid)h["rid"]))).Distinct().ToList();
            foreach (object of in things.Select(t => t.Of).Distinct().ToList())
            {
                var others = things.Where(t => !t.Of.Equals(of)).Select(t => t.Rid).ToList();
                float into = others.Count == 0 ? most : Deepest(others);
                if (into > TurnSlop) deep[of] = Mathf.Max(into, deep.GetValueOrDefault(of));
            }

            float Deepest(List<Rid> without)
            {
                float far = 0f;
                Godot.Collections.Array<Vector3> points = world.Collide(cs.Shape, at, mask, 8, self, without);
                for (int i = 0; i + 1 < points.Count; i += 2) far = Mathf.Max(far, points[i].DistanceTo(points[i + 1]));
                return far;
            }
        }
        return deep;
    }

    /// <summary>The bounds of its shapes in its frame, taken again only when they change (an edit swaps chunks). False if it has none.</summary>
    bool Bounds()
    {
        if (_shapes.Version != _boundsOf)
        {
            _boundsOf = _shapes.Version;
            bool first = true;
            foreach (CollisionShape3D cs in _shapes.All)
            {
                Aabb box = cs.Transform * BoundsOf(cs.Shape);
                _local = first ? box : _local.Merge(box);
                first = false;
            }
        }
        return _shapes.ShapeCount > 0;
    }

    /// <summary>What it touched in its last move (for tests): a hull at rest still has what holds it.</summary>
    public int Contacts => _contacts.Count;

    BoxShape3D _near;
    int _boundsOf = -1;
    Aabb _local;
    readonly Dictionary<Shape3D, Aabb> _bounds = new();

    /// <summary>A hull shape's own bounds (boxes and convex hulls: what a structure's colliders are).</summary>
    Aabb BoundsOf(Shape3D shape)
    {
        if (_bounds.TryGetValue(shape, out Aabb a)) return a;
        if (shape is BoxShape3D box) a = new Aabb(-box.Size * 0.5f, box.Size);
        else if (shape is ConvexPolygonShape3D hull && hull.Points.Length > 0)
        {
            a = new Aabb(hull.Points[0], Vector3.Zero);
            foreach (Vector3 p in hull.Points) a = a.Expand(p);
        }
        else a = shape.GetDebugMesh().GetAabb();
        if (_bounds.Count > 4096) _bounds.Clear(); // shapes swapped by edits: never grows without end
        _bounds[shape] = a;
        return a;
    }
}

/// <summary>
/// A base: one static body on the hull layer, holding the structure's per-chunk colliders, that
/// nothing ever moves (<see cref="Motion.Fixed"/>). Vessels land and park on it, players walk on it
/// in the zone's own world, and a hit on it is a hit on something fixed to the planet.
/// </summary>
public sealed class FixedBinding : BodyBinding
{
    public readonly StaticBody3D Static;

    public FixedBinding(StaticBody3D body)
    {
        Static = body;
        body.CollisionLayer = Layers.Hull;
        body.CollisionMask = 0;
    }

    public override Node3D Node => Static;
    public override CollisionObject3D Collider => Static;

    protected override void Put()
    {
        Static.GlobalTransform = GodotMath.TransformOf(Body);
        Static.ResetPhysicsInterpolation();
    }
}

/// <summary>
/// A free rigid body (crates, wrecks). The engine's own gravity and damping are off: the core
/// hands it the summed force of the one force path each tick, so its acceleration is exactly
/// force / mass. Impacts are found as velocity changes the forces don't explain, along the
/// contact normal, and go through the same damage rules as everything else.
///
/// <para>The engine alone judges it at rest: bodies that touch settle, sleep and wake as one (its islands), under their full
/// weight. So its weight stands on the engine's body as a constant force, given again only when it changes: any force handed over
/// starts the engine's count to sleep again. (Handed over each tick, with each still body put to sleep here by itself, a body
/// something awake touched woke in the same step without its weight, and was squeezed against what it stood on: things that
/// touched crept and never slept.)</para>
/// </summary>
public sealed class FreeBinding : BodyBinding
{
    public readonly RigidBody3D Rigid;
    Vector3 _expected;
    bool _hasExpected, _slept;
    readonly List<Contact> _contacts = new();

    /// <summary>Its weight as it stands on the engine's body, N.</summary>
    N.Vector3 _weight;

    /// <summary>The friction against the ground a free body is given: the weather and everything else judge "can this push move it" by it.</summary>
    public const float Friction = 0.8f;

    public FreeBinding(RigidBody3D rigid, Body body)
    {
        Rigid = rigid;
        Body = body;
        rigid.GravityScale = 0f;
        rigid.LinearDampMode = RigidBody3D.DampMode.Replace;
        rigid.LinearDamp = 0f;
        rigid.AngularDampMode = RigidBody3D.DampMode.Replace;
        rigid.AngularDamp = 0.1f;
        rigid.ContactMonitor = true;
        rigid.MaxContactsReported = 4;
        rigid.CanSleep = true;
        // A crate thrown at the ground at 40 m/s moves most of its own size in one tick: sweep it,
        // so it can never tunnel through the terrain's thin shell.
        rigid.ContinuousCd = true;
        rigid.Mass = body.Mass;
        rigid.CenterOfMassMode = RigidBody3D.CenterOfMassModeEnum.Custom;
        rigid.CenterOfMass = body.CenterOfMass.ToGodot();
        // Free bodies don't bounce, so a velocity change along the normal is the full closing speed.
        rigid.PhysicsMaterialOverride ??= new PhysicsMaterial { Bounce = 0f, Friction = Friction };
    }

    public override Node3D Node => Rigid;
    public override CollisionObject3D Collider => Rigid;

    /// <summary>Velocity of the centre of mass, which is what the engine keeps.</summary>
    N.Vector3 ComVelocity(Body b) => b.InParentPointVelocity(b.InParentCenterOfMass);

    public override void Sync(PhysicsHost host, float dt)
    {
        Body b = Body;
        Transform3D t = Rigid.GlobalTransform;
        b.InParentPosition = t.Origin.ToNumerics();
        b.InParentRotation = t.Basis.ToNumerics();
        b.InParentAngularVelocity = Rigid.AngularVelocity.ToNumerics();
        Vector3 vcom = Rigid.LinearVelocity;
        b.InParentVelocity = vcom.ToNumerics() - N.Vector3.Cross(b.InParentAngularVelocity, b.InParentCenterOfMass - b.InParentPosition);
        b.Asleep = Rigid.Sleeping;
        b.OnFloor = false;

        b.InParentBlow = (_hasExpected ? vcom - _expected : _slept ? vcom : Vector3.Zero).ToNumerics(); // (one that lay asleep was to stay where it was)
        _slept = false;
    }

    public override void Strike(PhysicsHost host)
    {
        if (!_hasExpected) return;
        _hasExpected = false;
        Body b = Body;
        bool blow = b.InParentBlow.Length() > host.World.Rules.Contacts.EventSpeed;
        if (!blow && !host.World.Crashing(b)) return;

        _contacts.Clear();
        PhysicsDirectBodyState3D state = PhysicsServer3D.BodyGetDirectState(Rigid.GetRid());
        int count = state?.GetContactCount() ?? 0;
        for (int i = 0; i < count; i++)
        {
            GodotObject collider = state.GetContactColliderObject(i);
            Body other = host.BodyOf(collider);
            _contacts.Add(new Contact(state.GetContactLocalPosition(i).ToNumerics(), state.GetContactLocalNormal(i).ToNumerics(),
                other, other != null ? Surface.Body : GodotQuery.SurfaceOf(collider), Push: state.GetContactImpulse(i).Length()));
        }
        if (blow) host.World.FreeBodyImpact(b, b.InParentBlow, _contacts);
        else foreach (Contact c in _contacts) host.World.StillTouches(b, c.Other);
    }

    public override void Flush(PhysicsHost host, float dt)
    {
        Body b = Body;
        b.InParentComing = b.InParentTurning = N.Vector3.Zero;
        _slept = b.Asleep;
        if (b.Asleep) return; // (what would wake it already has: PhysicsWorld.ApplyForces, AddImpulse)
        if (Rigid.Sleeping) Rigid.Sleeping = false;
        Vector3 before = Rigid.LinearVelocity; // read first: an impulse may change it at once
        N.Vector3 weight = b.PendingForceFrom(ForceKind.Gravity);
        Vector3 push = (b.PendingTotalForce - weight).ToGodot(), impulse = b.PendingTotalImpulse.ToGodot();
        if (weight == N.Vector3.Zero) weight = b.Mass * host.World.GravityAt(b); // (woken since the forces were summed)
        if (weight != _weight) Rigid.ConstantForce = (_weight = weight).ToGodot();
        if (push != Vector3.Zero) Rigid.ApplyCentralForce(push);
        if (impulse != Vector3.Zero) Rigid.ApplyCentralImpulse(impulse);
        if (b.PendingSpin != N.Vector3.Zero) Rigid.AngularVelocity += b.PendingSpin.ToGodot(); // (before the impulse: set after it, it would take the impulse back)
        if (b.PendingSpinImpulse != N.Vector3.Zero) Rigid.ApplyTorqueImpulse(b.PendingSpinImpulse.ToGodot());
        _expected = before + (push + weight.ToGodot()) / b.Mass * dt + impulse / b.Mass;
        (b.InParentComing, b.InParentTurning) = (_expected.ToNumerics(), Rigid.AngularVelocity.ToNumerics());
        _hasExpected = true;
    }

    protected override void Put()
    {
        Body b = Body;
        Rigid.GlobalTransform = GodotMath.TransformOf(b);
        Rigid.LinearVelocity = ComVelocity(b).ToGodot();
        Rigid.AngularVelocity = b.InParentAngularVelocity.ToGodot();
        Rigid.Sleeping = false;
        Rigid.ResetPhysicsInterpolation();
        _hasExpected = false;
    }

    /// <summary>Starts the engine body off with the core body's motion (spawning a wreck mid-flight).</summary>
    public void Launch()
    {
        Teleport();
    }

    public override void Wake()
    {
        if (Rigid.Sleeping) Rigid.Sleeping = false;
        Body.Asleep = false;
    }
}

