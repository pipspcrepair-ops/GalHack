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

    /// <summary>A structure that may hold it is near, or does: what bears it up is worth asking (<see cref="HullCopies"/> tells).</summary>
    internal bool Near;

    /// <summary>A structure's shapes, on its node; null for whatever isn't one.</summary>
    public virtual StructureShapes Shapes => null;

    /// <summary>
    /// Its body changed hands: a node that waits for it in the space it is in now is taken up there (<see cref="HullCopies"/>), else the one it has goes into that space, where
    /// the body is there. What it draws follows as the tick ends (<see cref="PhysicsHost"/>'s Draw).
    /// </summary>
    /// <param name="was">what held it before</param>
    internal virtual void Cross(Node space, Body was)
    {
        HullCopy ready = null;
        if (Shapes != null)
            foreach (HullCopy c in Shapes.Copies)
                if (c.In == Body.Frame) ready = c;
        if (ready != null)
        {
            Shapes.Take(ready, was);
            Use(ready.Node);
        }
        else if (Node.GetParent() != space) Node.Reparent(space, false);
        Collide();
        Put();
    }

    /// <summary>On the layers of the space its body is in.</summary>
    internal virtual void Collide() { }

    /// <summary>Another node of its kind, holding nothing yet, on no layer: to wait in another space. Null: it never does.</summary>
    internal virtual CollisionObject3D Another() => null;

    /// <summary>From now on this is its node: one that <see cref="Another"/> made.</summary>
    protected virtual void Use(CollisionObject3D node) { }

    /// <summary>What a node that waits meets, by where it does.</summary>
    internal virtual void Wait(HullCopy copy) { }

    /// <summary>What stands in another space, where its structure is in the one this waits in: put there as the tick ends.</summary>
    /// <param name="to">from the axes of the space its body is in to those of the space it waits in</param>
    internal virtual void PutThere(HullCopy copy, Transform3D to, float dt) { }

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
    public CharacterBody3D Hull { get; private set; }
    readonly StructureShapes _shapes;
    readonly List<Contact> _contacts = new();
    readonly HashSet<(ulong, int)> _seen = new();

    /// <param name="shapes">the structure's shapes, on the hull now or about to be moved onto it: a turn goes by them as they stand</param>
    public HullBinding(CharacterBody3D hull, StructureShapes shapes)
    {
        Hull = hull;
        _shapes = shapes;
        Dress(hull);
        hull.CollisionLayer = Layers.Hull;
        hull.CollisionMask = Layers.VesselMask;
    }

    static void Dress(CharacterBody3D hull)
    {
        hull.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
        hull.SafeMargin = 0.02f;
    }

    public override Node3D Node => Hull;
    public override CollisionObject3D Collider => Hull;
    public override StructureShapes Shapes => _shapes;

    internal override void Collide()
    {
        Hull.CollisionLayer = Layers.Hull;
        Hull.CollisionMask = Layers.VesselMask | (Body.Frame != null ? Layers.HeldMask : 0u);
    }

    internal override CollisionObject3D Another()
    {
        var hull = new CharacterBody3D { Name = Hull.Name, CollisionLayer = 0, CollisionMask = 0 };
        Dress(hull);
        return hull;
    }

    protected override void Use(CollisionObject3D node)
    {
        Rid was = Hull.GetRid(), now = node.GetRid();
        PhysicsServer3D.BodySetCollisionLayer(was, 0); // (it waits now, and is told what it meets there as the tick ends)
        PhysicsServer3D.BodySetMode(was, PhysicsServer3D.BodyMode.Static);
        Hull = (CharacterBody3D)node;
        PhysicsServer3D.BodySetMode(now, PhysicsServer3D.BodyMode.Static); // (put where it is at once, not swept there through the step)
        Hull.GlobalTransform = GodotMath.TransformOf(Body);
        PhysicsServer3D.BodySetMode(now, PhysicsServer3D.BodyMode.Kinematic);
    }

    internal override void Wait(HullCopy copy)
    {
        copy.Node.CollisionLayer = copy.As switch { Waits.Inside or Waits.Across => Layers.Copy, Waits.Outside => Layers.Beyond, _ => 0u };
        copy.Node.CollisionMask = copy.Asks;
        PhysicsServer3D.BodySetMode(copy.Node.GetRid(), PhysicsServer3D.BodyMode.Static); // (till it has its place)
    }

    internal override void PutThere(HullCopy copy, Transform3D to, float dt)
    {
        Transform3D at = to * GodotMath.TransformOf(Body);
        if (copy.Was == at) return;
        Rid rid = copy.Node.GetRid();
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.Transform, at); // (the engine's body alone: its node is put when it is taken up)
        // Put there the first time, then moved from tick to tick as a hull is: what rests on it wakes in the step that moves it, and goes with it.
        if (copy.Was == null) PhysicsServer3D.BodySetMode(rid, PhysicsServer3D.BodyMode.Kinematic);
        copy.Was = at;
    }

    /// <summary>How far along gravity a still hull feels for what it rests on, m.</summary>
    const float RestProbe = 0.03f;
    KinematicCollision3D _rest;

    /// <summary>Where in the world it was last checked for the trees it was put into while asleep, and the parts of it still to be checked there (of the shapes it had then).</summary>
    Transform3D _put;
    readonly Stack<int> _among = new();
    int _amongOf;
    readonly HashSet<(Rid Body, int Shape)> _met = new();

    /// <summary>How many of its parts are asked about trees in a tick: a small craft's all at once, a wreck of thousands of shapes in a wood done in under half a second.</summary>
    const int AskedATick = 96;

    /// <summary>Its rotation after the last tick: where a turn this tick starts from.</summary>
    N.Quaternion _turned;
    bool _turnedSet;

    /// <summary>A turn leaving every shape no deeper than this in what it touches is clear, m (resting contact).</summary>
    const float TurnSlop = 0.005f;

    /// <summary>The shares of a refused turn tried, largest first; none clear, it keeps the orientation it had.</summary>
    static readonly float[] TurnShares = { 1f, 0.5f, 0.25f };

    /// <summary>The tick it last moved in.</summary>
    long _went;

    public override void Move(PhysicsHost host, float dt)
    {
        _went = host.World.Tick;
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
            (_stays, _askedDown) = (0, 0f);
            // At rest it isn't swept. What set it where it stands (settling onto its legs, a placement, a toss lying as it
            // landed) put it there without a sweep: the trees it was put into break, as a hull swept onto them breaks them.
            // Nothing else moves it (T1.16): an overlap is prevented, never fixed by moving the hull out of it.
            // One that a structure holds stands among them as soon as what holds it lies still: on a deck's edge, it reaches out over the ground.
            Transform3D stands = GodotMath.WorldTransformOf(b);
            if (stands == _put && _among.Count == 0 || !PhysicsWorld.AtRest(b)) return;
            if (host.World.Flora is { } flora) BreakTrees(host, flora, stands, AskedATick);
            _put = stands;
            return;
        }
        if (_among.Count > 0 && host.World.Flora is { } trees)
        {
            // Off before all it was put into had been looked for: the rest breaks now, and it goes from the next tick, when they are gone, as one that lay there longer does.
            BreakTrees(host, trees, _put, int.MaxValue);
            if (_met.Count > 0) return;
        }

        Vector3 before = b.InParentVelocity.ToGodot(), velocity = before;
        Vector3 motion = before * dt;
        _contacts.Clear();
        _seen.Clear();
        b.OnFloor = false;
        b.Between?.Clear();

        // Always move at least once, even standing still: that is what pushes a hull back out
        // if turning swung it into a rock.
        bool pressed = false;
        for (int i = 0; i < 4; i++)
        {
            Vector3 from = Hull.GlobalPosition, aim = from + motion;
            KinematicCollision3D hit = Hull.MoveAndCollide(motion, false, Hull.SafeMargin);
            // Something in another space may stop it sooner: then it never came to what it met here.
            if ((_shapes.Copies.Count > 0 || Past.Count > 0) && Elsewhere(host, from, i == 0, dt))
            {
                motion = aim - Hull.GlobalPosition;
                foreach (var (there, told) in _there)
                {
                    if (told && _seen.Add((ulong.MaxValue, there.Other?.Id ?? 0))) _contacts.Add(there);
                    Off(there);
                    Vector3 away = there.Normal.ToGodot();
                    if (motion.Dot(away) < 0f) motion = motion.Slide(away);
                }
                if (motion.LengthSquared() < 1e-10f) break;
                continue;
            }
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
                        Off(Add(host, rest, k));
                    }
                break;
            }
            Vector3 n = hit.GetNormal();
            // A node gone: what it hit was freed this very tick (a streamed chunk), nothing to push against.
            if (hit.GetCollider() == null && hit.GetColliderId() != 0) break;
            Off(Add(host, hit, 0));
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
                    Body other = host.Touched(under);
                    _contacts.Add(new Contact(_rest.GetPosition().ToNumerics(), _rest.GetNormal().ToNumerics(), other,
                        other != null ? Surface.Body : GodotQuery.SurfaceOf(under)));
                    if (other is { Motion: Motion.Free }) Off(_contacts[0]); // (as for one the sweep met: the blow between two is reckoned from there. Left in, it was taken off twice, and she read twice the speed)
                }
            }
        }
        for (int k = 0; k < _contacts.Count; k++)
            if (_contacts[k] is { Other: { Motion: Motion.Free, Kind: not (BodyKind.Player or BodyKind.Creature) } loose } on && host.BindingOf(loose) is FreeBinding lies
                && lies.Held(host, Riding.DirectionToLocal(loose.Frame, Riding.DirectionToWorld(b.Frame, -on.Normal)).ToGodot(), Hull.GetRid(), out Body behind)) _contacts[k] = on with { Borne = true, Behind = behind };
        b.InParentPosition = Hull.GlobalPosition.ToNumerics();
        b.InParentVelocity = host.World.ResolveContacts(b, _contacts, before.ToNumerics(), velocity.ToNumerics());
        if (Lies(host, b, before * dt)) (b.OnFloor, b.InParentVelocity) = (true, N.Vector3.Zero);

        // Its way into what it met is taken off, past how that goes itself: of two flying side by side, neither is stopped by touching the other.
        void Off(in Contact met)
        {
            Vector3 along = met.Other != null ? PhysicsWorld.Going(met.Other, b, met.Point).ToGodot() : Vector3.Zero, past = velocity - along, n = met.Normal.ToGodot();
            if (past.Dot(n) < 0f) velocity = along + past.Slide(n);
        }
    }

    // Where it has stayed, for how many ticks, and how far its moves asked it down there in all, m.
    Vector3 _stayed;
    int _stays;
    float _askedDown;

    /// <summary>
    /// Whether it lies there, borne by all it touches between them, whatever the slope of each: its weight has asked it down for some ticks, nobody asks for thrust, and it has gone nowhere (no further than the
    /// margin it is held off by: between two sides it shakes that much). In a cleft no side is a floor; and at a hair over the margin a tick the sweep holds a hull off even flat ground without a word (a ship
    /// that sank at just that lay on the bed for good, at 1.2 m/s). Only on what is the world's own or fixed to it, or loose and lying still itself: what lies on another craft goes by
    /// <see cref="PhysicsWorld.CanHold"/>, and nobody alive bears one.
    /// </summary>
    bool Lies(PhysicsHost host, Body b, Vector3 asked)
    {
        N.Vector3 pull = host.World.GravityAt(b);
        Vector3 at = Hull.GlobalPosition;
        if (pull.LengthSquared() < 0.01f || at.DistanceSquaredTo(_stayed) > Hull.SafeMargin * Hull.SafeMargin)
        {
            (_stayed, _stays, _askedDown) = (at, 0, 0f);
            return false;
        }
        Vector3 down = N.Vector3.Normalize(pull).ToGodot();
        _stays++;
        _askedDown += asked.Dot(down);
        if (b.OnFloor || _stays < 10 || _askedDown < 2f * Hull.SafeMargin || b.Controller is VesselController { Flight: { Seated: true, AnyThrust: true } }) return false;
        // (Said once, then it has to go nowhere for as long again: one of them gone, it falls.)
        (_stayed, _stays, _askedDown) = (at, 0, 0f);
        _rest ??= new KinematicCollision3D();
        if (!Hull.TestMove(Hull.GlobalTransform, down * RestProbe, _rest, Hull.SafeMargin, true, 16)) return false;
        b.Between ??= new();
        for (int k = 0; k < _rest.GetCollisionCount(); k++)
        {
            Vector3 there = _rest.GetPosition(k);
            Body on = host.Touched(_rest.GetCollider(k));
            if (on != null && (on.Motion != Motion.Fixed || on.Frame != null))
            {
                if (on.Kind is BodyKind.Player or BodyKind.Creature || host.World.IsWithin(on, b, b.OutOfParent(there.ToNumerics()))) continue;
                if (on.Motion != Motion.Free || !PhysicsWorld.LiesStill(on, b, there.ToNumerics()))
                {
                    b.Between.Clear();
                    return false;
                }
            }
            b.Between.Add((on, there.ToNumerics()));
        }
        return b.Between.Count > 0;
    }

    readonly PhysicsTestMotionParameters3D _sweep = new() { MaxCollisions = 1 };
    readonly PhysicsTestMotionResult3D _swept = new();
    readonly Godot.Collections.Array<Rid> _holder = new();

    /// <summary>
    /// Whether a move and a turn ask a node of it that waits what stands in their way there: one that something could stop, whole. Out from what holds it only while that lies still: a deck
    /// flown low doesn't have the hills raked through what stands on it. (Nothing else keeps a held craft out of what its carrier flies it past, no more than what is parked on it: the carrier's own hull is swept, not what stands out over its edge.)
    /// </summary>
    bool Asked(HullCopy c) => c.Meets && c.Whole && c.As != Waits.Away
        && (c.As != Waits.Outside || Lies(c));

    /// <summary>Whether all that holds it, out to the space one waits in, goes nowhere.</summary>
    bool Lies(HullCopy c)
    {
        for (Body h = Body.Frame; h != c.In; h = h.Frame)
            if (h.InParentVelocity.LengthSquared() >= PhysicsWorld.Still * PhysicsWorld.Still) return false;
        return true;
    }

    /// <summary>
    /// The copies that move past something as this structure does, besides its own: those in its cabin, of what comes at what it holds, and those of what it holds in the cabin of a structure
    /// beside it (as <see cref="HullCopies"/> last looked).
    /// </summary>
    internal readonly List<(BodyBinding Of, HullCopy Copy)> Past = new();

    /// <summary>What it met in the other spaces it is asked in, in its own space, and whether the rules are told of it: all it ran into, and what it presses on that can give way.</summary>
    readonly List<(Contact At, bool Told)> _there = new();

    /// <summary>
    /// The way it came on its own sweep, swept again by each node of it that waits where something could stop it (<see cref="HullCopies"/>): what another structure holds, in that one's
    /// cabin, or, out from the cabin it is in, what is fixed there (the ground; in another cabin, its walls). Stopped or held off, it is put where that let it come, and what did it is in <see cref="_there"/>. In a cabin it is
    /// swept from where it was past it as the last tick ended, so one whose structure comes at it is met as well as one it flies at. And by each that goes past something because it moves
    /// (<see cref="Past"/>): what stands on a carrier stops the carrier. All of it goes by where the one it comes past will be as the tick ends (<see cref="Ends"/>).
    /// </summary>
    bool Elsewhere(PhysicsHost host, Vector3 from, bool first, float dt)
    {
        _there.Clear();
        bool stopped = false;
        foreach (HullCopy c in _shapes.Copies)
        {
            if (!Asked(c)) continue;
            Transform3D to = c.As == Waits.Inside ? Ends(host, c.In, dt).AffineInverse() : HullCopies.Between(Body, c), back = to.AffineInverse();
            Vector3 start = first && c.As != Waits.Outside && c.Was is { } was ? was.Origin : to * from;
            if (!Comes(host, c, start, to * Hull.GlobalTransform, out Vector3 at)) continue;
            Hull.GlobalPosition = back * at;
            Meets(back, null);
            stopped = true;
        }
        foreach (var (of, c) in Past)
        {
            if (!c.Whole || c.As is not (Waits.Inside or Waits.Across) || !of.Shapes.Copies.Contains(c)) continue; // (gone, or taken up, since the last look)
            // One it holds goes with it, past what the one beside it holds; any other is come at by what it holds itself.
            bool its = of.Body.Frame == Body;
            Transform3D stands = GodotMath.TransformOf(of.Body), beside = its ? Ends(host, c.In, dt) : default;
            if (!its) stands = c.As == Waits.Across ? Ends(host, of.Body.Frame, dt) * stands : Ends(host, of.Body, dt);
            Transform3D By(Transform3D hull) => its ? beside.AffineInverse() * hull * stands : hull.AffineInverse() * stands;
            Transform3D end = By(Hull.GlobalTransform);
            Vector3 start = first && c.Was is { } was ? was.Origin : By(new Transform3D(Hull.GlobalBasis, from)).Origin;
            if (!Comes(host, c, start, end, out Vector3 at)) continue;
            Hull.GlobalPosition += its ? beside.Basis * (at - end.Origin) : Hull.GlobalBasis * (end.Origin - at);
            Meets(its ? beside : Hull.GlobalTransform, its ? null : of.Body);
            stopped = true;
        }
        return stopped;

        // What the last sweep met, out of the space it was made in: by what the one that waits is of (`it`), met from the other side.
        void Meets(Transform3D back, Body it)
        {
            foreach (var (met, told) in _touched)
            {
                N.Vector3 normal = (back.Basis * met.Normal.ToGodot()).Normalized().ToNumerics();
                _there.Add((new Contact((back * met.Point.ToGodot()).ToNumerics(), it != null ? -normal : normal, it ?? met.Other, it != null ? Surface.Body : met.Surface, it != null ? null : met.Part), told));
            }
        }
    }

    /// <summary>
    /// Where a structure beside it is as this tick ends: one whose turn comes after its own goes on as it does. (Two that fly side by side at 18 m/s were 30 cm out of step while the one had moved
    /// and the other not: what stood out of each struck the other's side.)
    /// </summary>
    static Transform3D Ends(PhysicsHost host, Body beside, float dt)
    {
        Transform3D at = GodotMath.TransformOf(beside);
        if (!beside.Asleep && host.BindingOf(beside) is HullBinding still && still._went != host.World.Tick) at.Origin += beside.InParentVelocity.ToGodot() * dt;
        return at;
    }

    /// <summary>What the last sweep of one that waits met, in the space it waits in.</summary>
    readonly List<(Contact At, bool Told)> _touched = new();

    /// <summary>
    /// Whether anything keeps one that waits from a pose it comes to, in the space it waits in; how far it comes, and what does it (<see cref="_touched"/>). Coming on slower than the margin a tick it runs
    /// into nothing: the engine holds it off what it presses on and says no more, and that is asked for here (two carriers closing at 1.2 m/s took what stood in each 35 cm into the other's).
    /// </summary>
    bool Comes(PhysicsHost host, HullCopy c, Vector3 start, Transform3D end, out Vector3 at)
    {
        _touched.Clear();
        Rid node = c.Node.GetRid();
        Vector3 motion = end.Origin - start;
        _sweep.From = new Transform3D(end.Basis, start);
        _sweep.Motion = motion;
        _sweep.Margin = Hull.SafeMargin;
        _sweep.MaxCollisions = 1;
        _sweep.RecoveryAsCollision = false;
        _holder.Clear();
        if (c.Holder.IsValid) _holder.Add(c.Holder);
        _sweep.ExcludeBodies = _holder;
        bool hit = PhysicsServer3D.BodyTestMotion(node, _sweep, _swept);
        Vector3 travel = _swept.GetTravel();
        at = start + travel;
        if (hit)
        {
            if (_swept.GetCollider() == null && _swept.GetColliderId() != 0) return false; // (freed this very tick)
            Touched(0, true);
            return true;
        }
        // (Held off to the side by less than the margin, it goes on the way it was going, as the engine's own move does: what lies still by a thing isn't edged off it.)
        Vector3 way = motion.LengthSquared() > 1e-12f ? motion.Normalized() : Vector3.Zero, on = way * travel.Dot(way);
        if ((travel - on).Length() < Hull.SafeMargin + 0.001f) travel = on;
        if ((travel - motion).LengthSquared() < 1e-8f) return false;
        at = start + travel;
        _sweep.From = new Transform3D(end.Basis, at);
        _sweep.Motion = Vector3.Zero;
        _sweep.MaxCollisions = 4;
        _sweep.RecoveryAsCollision = true;
        if (PhysicsServer3D.BodyTestMotion(node, _sweep, _swept))
            for (int k = 0; k < _swept.GetCollisionCount(); k++)
                if (_swept.GetCollider(k) != null || _swept.GetColliderId(k) == 0) Touched(k, false);
        return true;

        void Touched(int k, bool ranInto)
        {
            GodotObject collider = _swept.GetCollider(k);
            Body other = host.Touched(collider);
            Surface surface = other != null ? Surface.Body : collider != null ? GodotQuery.SurfaceOf(collider) : GodotQuery.SurfaceOf(_swept.GetColliderRid(k));
            object part = collider == null ? GodotQuery.PartOf(surface, _swept.GetColliderRid(k), _swept.GetColliderShape(k)) : null;
            _touched.Add((new Contact(_swept.GetCollisionPoint(k).ToNumerics(), _swept.GetCollisionNormal(k).ToNumerics(), other, surface, part), ranInto || other != null || collider == null));
        }
    }

    /// <summary>One contact per thing met: per node, or per shape of a body made on the physics server alone (the flora's: each a tree's part).</summary>
    Contact Add(PhysicsHost host, KinematicCollision3D hit, int k)
    {
        GodotObject collider = hit.GetCollider(k);
        Body other = host.Touched(collider);
        Surface surface = other != null ? Surface.Body : collider != null ? GodotQuery.SurfaceOf(collider) : GodotQuery.SurfaceOf(hit.GetColliderRid(k));
        var met = new Contact(hit.GetPosition(k).ToNumerics(), hit.GetNormal(k).ToNumerics(), other, surface,
            collider == null ? GodotQuery.PartOf(surface, hit.GetColliderRid(k), hit.GetColliderShapeIndex(k)) : null);
        if (_seen.Add(collider != null ? (collider.GetInstanceId(), -1) : (hit.GetColliderRid(k).Id, hit.GetColliderShapeIndex(k)))) _contacts.Add(met);
        return met;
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
    /// it is left in: the hold that keeps it from being put there is T4.8's. The trees are the world's, whatever holds the craft: they are asked for there.
    /// Only those on solid ground have a body to ask for: what a vessel at rest is in where the ground isn't solid, the slice's Vessel.LiesAmong looks up and fells.
    /// A big hull's parts are gone through over a few ticks (<paramref name="most"/> of them asked about in this one): all in one, a wreck of 40,000 blocks claimed in a wood stopped it 48 ms.
    /// </summary>
    void BreakTrees(PhysicsHost host, IFloraField flora, Transform3D stands, int most)
    {
        if (!Hull.IsInsideTree() || _shapes.ShapeCount == 0)
        {
            _among.Clear();
            _met.Clear();
            return;
        }
        if (_among.Count == 0 || stands != _put || _shapes.Version != _amongOf)
        {
            _among.Clear();
            _among.Push(0);
            _amongOf = _shapes.Version;
        }
        WorldQuery world = WorldQuery.Of(host.SpaceIn?.Invoke(null) ?? Hull);
        Rid self = Hull.GetRid();
        _near ??= new BoxShape3D();
        Vector3 middle = stands * _shapes.Bounds.GetCenter();
        _by.Clear();
        // (Nothing near at all, in the air: its first part is the whole of it, one query and done.)
        _shapes.Near(part =>
        {
            _near.Size = part.Size + Vector3.One * 0.02f;
            return world.Touches(_near, stands * new Transform3D(Basis.Identity, part.GetCenter()), Mask.Trees, self);
        }, _by, _among, most);
        _met.Clear();
        foreach (HullShape s in _by)
        {
            foreach (Godot.Collections.Dictionary hit in world.Overlaps(s.Shape, stands * s.Transform, Mask.Trees, WorldQuery.All, self))
            {
                Rid body = (Rid)hit["rid"];
                int shape = (int)hit["shape"];
                if (!_met.Add((body, shape))) continue; // (another of its shapes was in it)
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
    /// moved out of anything. Held by a structure, it is asked in the space outside that as well, and in the cabin of one beside it, by the node of it that waits there, as the sweep is (<see cref="Asked"/>).
    /// (One in the world meets what a structure beside it holds by its own question: that goes into the cabins.)
    /// </summary>
    internal N.Quaternion SweptTurn(Body b, N.Quaternion from, N.Quaternion to)
    {
        if (!Hull.IsInsideTree() || _shapes.ShapeCount == 0) return to;
        Aabb bounds = _shapes.Bounds;
        Vector3 at = b.InParentPosition.ToGodot();
        Transform3D Pose(N.Quaternion q) => new(new Basis(q.ToGodot()), at);
        // Nothing near the turned hull at all (in the air): one query of its bounds a space, and the turn stands.
        _near ??= new BoxShape3D();
        _near.Size = bounds.Size + Vector3.One * 0.02f;
        Transform3D box = Pose(to) * new Transform3D(Basis.Identity, bounds.GetCenter());
        _spaces.Clear();
        var own = new Space(Hull, Transform3D.Identity);
        if (own.Meets(_near, box)) _spaces.Add(own);
        foreach (HullCopy c in _shapes.Copies)
            if (c.As is Waits.Outside or Waits.Across && Asked(c) && new Space(c.Node, HullCopies.Between(b, c), c) is var outside && outside.Meets(_near, box)) _spaces.Add(outside);
        if (_spaces.Count == 0) return to;
        Dictionary<object, float> was = null;
        foreach (float share in TurnShares)
        {
            N.Quaternion q = share >= 1f ? to : N.Quaternion.Slerp(from, to, share);
            Dictionary<object, float> deep = Depths(Pose(q));
            if (deep.Count > 0) was ??= Depths(Pose(from));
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
    /// A space a turn is asked in, by a node of the hull there and what that meets (trees break when a hull meets them: they never hold a turn). Its own is asked cabins and all; where it only
    /// waits, that space alone, past what holds it.
    /// </summary>
    readonly struct Space
    {
        public readonly WorldQuery World;
        public readonly Mask Solid;
        public readonly Rid Self;
        readonly Transform3D _to;
        readonly HullCopy _waits;

        public Space(CollisionObject3D node, Transform3D to, HullCopy waits = null) =>
            (World, Solid, Self, _to, _waits) = (WorldQuery.Of(node), Mask.Of(node).Without(Mask.Trees), node.GetRid(), to, waits);

        public Godot.Collections.Array<Godot.Collections.Dictionary> Overlaps(Shape3D shape, Transform3D at, int max, List<Rid> without = null) =>
            _waits == null ? World.Overlaps(shape, at, Solid, max, Self, without) : World.OverlapsHere(shape, _to * at, Solid, max, Self, _waits.Holder, without);

        /// <summary>
        /// Whether anything is by a box that stands for the shapes in it. The engine passes a face of the ground whose back is to the middle of what asks: a box with its middle under the ground is
        /// told of none of it, though a shape in it stands half out of there. The ground then runs between that middle and one of the corners: so the box is asked along its four diagonals as well.
        /// </summary>
        public bool Meets(BoxShape3D box, Transform3D at)
        {
            if (Overlaps(box, at, 1).Count > 0) return true;
            Vector3 half = box.Size * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3(half.X, (i & 1) == 0 ? half.Y : -half.Y, (i & 2) == 0 ? half.Z : -half.Z);
                if (_waits == null ? World.Ray(at * corner, at * -corner, Solid, out _, Self) : World.RayHere(_to * (at * corner), _to * (at * -corner), Solid, out _, Self, _waits.Holder)) return true;
            }
            return false;
        }

        public Godot.Collections.Array<Vector3> Collide(Shape3D shape, Transform3D at, int max, List<Rid> without) =>
            _waits == null ? World.Collide(shape, at, Solid, max, Self, without) : World.CollideHere(shape, _to * at, Solid, max, Self, without, _waits.Holder);
    }

    readonly List<Space> _spaces = new();
    readonly List<HullShape> _by = new();

    /// <summary>The shapes of it that anything solid is by, at a pose, in one space: the parts of the hull with nothing by them are asked about whole (<see cref="StructureShapes.Near"/>).</summary>
    List<HullShape> By(Space space, Transform3D pose)
    {
        _by.Clear();
        _shapes.Near(part =>
        {
            _near.Size = part.Size + Vector3.One * 0.02f;
            return space.Meets(_near, pose * new Transform3D(Basis.Identity, part.GetCenter()));
        }, _by);
        return _by;
    }

    /// <summary>
    /// How deep the hull lies, at a pose, in each solid thing it is more than touching (<see cref="TurnSlop"/>), m: its deepest shape in
    /// it. A thing is a body, or what several of them make up (<see cref="IOneSolid"/>).
    /// </summary>
    Dictionary<object, float> Depths(Transform3D pose)
    {
        var deep = new Dictionary<object, float>();
        foreach (Space space in _spaces)
        foreach (HullShape s in By(space, pose))
        {
            Transform3D at = pose * s.Transform;
            float most = Deepest(null);
            if (most <= TurnSlop) continue;
            // Asked of each thing it is in on its own, with the others left out: the contacts don't say whose they are.
            // (Found one at a time, each left out of the next question: asked for all at once, a place's blocks answer once a face.)
            var things = new List<(Rid Rid, object Of)>();
            var found = new List<Rid>();
            while (space.Overlaps(s.Shape, at, 1, found) is { Count: > 0 } hit)
            {
                var rid = (Rid)hit[0]["rid"];
                things.Add((rid, IOneSolid.Of(hit[0]["collider"].AsGodotObject(), rid)));
                found.Add(rid);
            }
            foreach (object of in things.Select(t => t.Of).Distinct().ToList())
            {
                var others = things.Where(t => !t.Of.Equals(of)).Select(t => t.Rid).ToList();
                float into = others.Count == 0 ? most : Deepest(others);
                if (into > TurnSlop) deep[of] = Mathf.Max(into, deep.GetValueOrDefault(of));
            }

            float Deepest(List<Rid> without)
            {
                float far = 0f;
                Godot.Collections.Array<Vector3> points = space.Collide(s.Shape, at, WorldQuery.All, without);
                for (int i = 0; i + 1 < points.Count; i += 2) far = Mathf.Max(far, points[i].DistanceTo(points[i + 1]));
                return far;
            }
        }
        return deep;
    }

    /// <summary>How deep it would lie at a pose in what is deepest round it in the space it is in, m, as a turn asks it (for tests).</summary>
    internal float Deepest(Transform3D pose)
    {
        _near ??= new BoxShape3D();
        _spaces.Clear();
        _spaces.Add(new Space(Hull, Transform3D.Identity));
        return Depths(pose).Values.DefaultIfEmpty().Max();
    }

    /// <summary>What it touched in its last move (for tests): a hull at rest still has what holds it.</summary>
    public int Contacts => _contacts.Count;

    BoxShape3D _near;
}

/// <summary>
/// A base: one static body on the hull layer, holding the structure's per-chunk colliders, that
/// nothing ever moves (<see cref="Motion.Fixed"/>). Vessels land and park on it, players walk on it
/// in the zone's own world, and a hit on it is a hit on something fixed to the planet.
/// </summary>
public sealed class FixedBinding : BodyBinding
{
    public readonly StaticBody3D Static;
    readonly StructureShapes _shapes;

    /// <param name="shapes">the structure's shapes, on this node now or about to be moved onto it</param>
    public FixedBinding(StaticBody3D body, StructureShapes shapes)
    {
        Static = body;
        _shapes = shapes;
        body.CollisionLayer = Layers.Hull | Layers.Fixed;
        body.CollisionMask = 0;
    }

    public override Node3D Node => Static;
    public override CollisionObject3D Collider => Static;
    public override StructureShapes Shapes => _shapes;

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
    public RigidBody3D Rigid { get; private set; }
    readonly StructureShapes _shapes;
    Vector3 _expected;
    bool _hasExpected, _slept;
    readonly List<Contact> _contacts = new();

    /// <summary>Its weight as it stands on the engine's body, N.</summary>
    N.Vector3 _weight;

    /// <summary>The friction against the ground a free body is given: the weather and everything else judge "can this push move it" by it.</summary>
    public const float Friction = 0.8f;

    /// <param name="shapes">a structure's, on the node now or about to be moved onto it; null for whatever isn't one</param>
    public FreeBinding(RigidBody3D rigid, Body body, StructureShapes shapes = null)
    {
        Rigid = rigid;
        Body = body;
        _shapes = shapes;
        Dress(rigid, body);
        if (shapes != null) (_told, rigid.MaxContactsReported) = (false, 0); // (till it first moves, and is measured: Tell)
    }

    /// <summary>How many of its contacts one that is told is told of.</summary>
    const int Told = 4;

    /// <summary>
    /// The engine tells it what it touches, each contact with how hard it pushed. One that is too big for that (<see cref="PhysicsRules.ContactData.ToldUnder"/>) is told only while some part
    /// of it goes faster than the speed that does no harm, or it has been told of a blow in the last tick (a crash takes more than one), and there is more in its way than the bare ground: who was
    /// struck, and how hard, is then the engine's own word. The rest of the time it asks (<see cref="HullTouch"/>): what bears it up, and what a blow the ground alone gave it struck.
    /// </summary>
    bool _told = true;

    /// <summary>Whether it is too big to be told always, and how far its box reaches from its middle, m, as its shapes were at <see cref="_sizeOf"/>.</summary>
    bool _big;
    float _reach;
    int _sizeOf = -1;

    /// <summary>Each tick it is awake, as it goes into the engine's step.</summary>
    void Tell(PhysicsHost host, float dt)
    {
        if (_shapes == null) return;
        Body b = Body;
        PhysicsRules.ContactData rules = host.World.Rules.Contacts;
        if (_shapes.Version != _sizeOf)
        {
            _sizeOf = _shapes.Version;
            Vector3 size = _shapes.Bounds.Size;
            _big = Mathf.Max(size.X * size.Y, Mathf.Max(size.Y * size.Z, size.Z * size.X)) > rules.ToldUnder;
            _reach = _shapes.Bounds.GetCenter().DistanceTo(b.CenterOfMass.ToGodot()) + size.Length() * 0.5f;
        }
        float fastest = b.InParentComing.Length() + b.InParentTurning.Length() * _reach; // (no part of it goes faster)
        bool strikes = fastest > rules.SafeSpeed || _told && b.InParentBlow.Length() > rules.EventSpeed;
        bool told = !_big || strikes && Meets((fastest + Coming(host)) * dt);
        if (told == _told) return;
        _told = told;
        Rigid.MaxContactsReported = told ? Told : 0;
        foreach (HullCopy c in _shapes.Copies) ((RigidBody3D)c.Node).MaxContactsReported = Rigid.MaxContactsReported;
    }

    /// <summary>The fastest anything else goes, as this one's own space sees it, m/s: what is clear of its way now may be in it by the end of the tick (a ship flown under it, somebody falling).</summary>
    float Coming(PhysicsHost host)
    {
        N.Vector3 with = Body.Frame?.WorldVelocity ?? default;
        float most = 0f;
        foreach (Body b in host.World.Bodies) if (b != Body && b != Body.Frame && !b.Asleep) most = Mathf.Max(most, (b.WorldVelocity - with).Length());
        return most;
    }

    /// <summary>Whether anything but the bare ground (<see cref="Layers.World"/>: what stands fixed there is the ground for a blow) is within so far of its box, of all it can touch.</summary>
    bool Meets(float within)
    {
        Transform3D at = GodotMath.TransformOf(Body);
        if (Any(Rigid, default, at)) return true;
        foreach (HullCopy c in _shapes.Copies)
            if (c.As != Waits.Away && HullCopies.Between(Body, c) is var to && Any(c.Node, c.Holder, to * at)) return true;
        return false;

        bool Any(CollisionObject3D node, Rid but, Transform3D stands) => (_touch ??= new HullTouch()).Any(_shapes.Bounds.Grow(within + 0.1f), node, but, stands);
    }

    static void Dress(RigidBody3D rigid, Body body)
    {
        rigid.GravityScale = 0f;
        rigid.LinearDampMode = RigidBody3D.DampMode.Replace;
        rigid.LinearDamp = 0f;
        rigid.AngularDampMode = RigidBody3D.DampMode.Replace;
        rigid.AngularDamp = 0.1f;
        rigid.MaxContactsReported = Told;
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
    public override StructureShapes Shapes => _shapes;

    internal override void Collide()
    {
        if (_shapes == null) return;
        Rigid.CollisionLayer = Layers.Hull;
        Rigid.CollisionMask = Layers.WreckMask | (Body.Frame != null ? Layers.HeldMask : 0u);
    }

    internal override CollisionObject3D Another()
    {
        if (_shapes == null) return null;
        var rigid = new RigidBody3D { Name = Rigid.Name, CollisionLayer = 0, CollisionMask = 0 };
        Dress(rigid, Body);
        rigid.MaxContactsReported = Rigid.MaxContactsReported;
        rigid.CanSleep = false; // (it is put where the wreck is each tick the wreck moves, and lies as still as the wreck does)
        return rigid;
    }

    protected override void Use(CollisionObject3D node)
    {
        Rigid.CollisionLayer = 0;
        Rigid.ConstantForce = Vector3.Zero;
        Rigid.CanSleep = false;
        Rigid = (RigidBody3D)node;
        Rigid.MaxContactsReported = _told ? Told : 0;
        Rigid.CanSleep = true;
        _weight = default;
    }

    internal override void Wait(HullCopy copy)
    {
        var rigid = (RigidBody3D)copy.Node;
        rigid.CollisionLayer = copy.As switch { Waits.Inside or Waits.Across => Layers.Copy, Waits.Outside => Layers.Beyond, _ => 0u };
        rigid.CollisionMask = copy.Asks;
        copy.Sent = null;
    }

    /// <summary>
    /// One that waits goes into the engine's step as the wreck does, as seen from the space it is in: what it meets there pushes it as it would the wreck, and what that changed is
    /// the wreck's as the next tick begins (<see cref="Sync"/>). (The wreck itself has still to move this tick, and what it is seen from has moved: so it starts a tick's way back.)
    /// </summary>
    internal override void PutThere(HullCopy copy, Transform3D to, float dt)
    {
        Body b = Body;
        var rigid = (RigidBody3D)copy.Node;
        N.Vector3 middle = b.InParentCenterOfMass, velocity = b.InParentComing, turning = b.InParentTurning;
        if (copy.As != Waits.Inside) // (out of its holder's cabin, and of whatever holds that one)
            for (Body h = b.Frame, last = copy.As == Waits.Across ? copy.In.Frame : copy.In; h != last; h = h.Frame)
            {
                Pose hold = h.InParent;
                middle = hold.Point(middle);
                velocity = MathX.Rotate(hold.Rotation, velocity) + hold.PointVelocity(middle);
                turning = MathX.Rotate(hold.Rotation, turning) + hold.AngularVelocity;
            }
        if (copy.As != Waits.Outside) // (into that of the one it waits in)
        {
            Pose hold = copy.In.InParent;
            velocity = MathX.Unrotate(hold.Rotation, velocity - hold.PointVelocity(middle));
            turning = MathX.Unrotate(hold.Rotation, turning - hold.AngularVelocity);
        }
        Transform3D at = to * GodotMath.TransformOf(b);
        at.Origin += (to.Basis * b.InParentComing.ToGodot() - velocity.ToGodot()) * dt;
        copy.Was = at;
        Rid rid = rigid.GetRid();
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.Transform, at);
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.LinearVelocity, velocity.ToGodot());
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.AngularVelocity, turning.ToGodot());
        copy.Sent = (velocity.ToGodot(), turning.ToGodot());
    }

    /// <summary>What the engine's last step did to the ones that wait: each blow is the wreck's too.</summary>
    void Pushed(PhysicsHost host)
    {
        Body b = Body;
        foreach (HullCopy c in _shapes.Copies)
        {
            if (c.Sent is not var (velocity, turning) || c.As == Waits.Away) continue;
            c.Sent = null;
            PhysicsDirectBodyState3D state = PhysicsServer3D.BodyGetDirectState(c.Node.GetRid());
            if (state == null) continue;
            Basis back = HullCopies.Between(b, c).Basis.Inverse();
            N.Vector3 push = (back * (state.LinearVelocity - velocity)).ToNumerics();
            if (push.LengthSquared() < 1e-8f) continue;
            host.World.AddImpulse(b, b.Mass * push, ForceKind.Contact);
            b.PendingSpin += (back * (state.AngularVelocity - turning)).ToNumerics();
            b.InParentBlow += push;
        }
    }

    PhysicsTestMotionParameters3D _press;
    PhysicsTestMotionResult3D _pressed;

    /// <summary>
    /// Whether it can give no way to what pushes it <paramref name="way"/> (a unit vector, in the space it is in): right behind it is the ground, a structure that isn't loose, or another loose one that
    /// can't either; <paramref name="holds"/> is what holds them all in the end (null: the ground). What it would only slide along holds nothing.
    /// </summary>
    internal bool Held(PhysicsHost host, Vector3 way, Rid by, out Body holds, int behind = 0)
    {
        holds = null;
        _press ??= new() { Margin = 0.01f, MaxCollisions = 8, RecoveryAsCollision = true };
        _pressed ??= new();
        _press.From = Rigid.GlobalTransform;
        _press.Motion = way * Give;
        _press.ExcludeBodies = new() { by };
        if (!PhysicsServer3D.BodyTestMotion(Rigid.GetRid(), _press, _pressed)) return false;
        for (int k = 0; k < _pressed.GetCollisionCount(); k++)
        {
            GodotObject collider = _pressed.GetCollider(k);
            if (_pressed.GetCollisionNormal(k).Dot(way) > -0.5f || collider == null && _pressed.GetColliderId(k) != 0) continue; // (freed this very tick)
            Body on = host.Touched(collider);
            if (on == null || PhysicsWorld.IsStructure(on) && on.Motion != Motion.Free)
            {
                holds = on;
                return true;
            }
            if (on.Motion == Motion.Free && on.Kind is not (BodyKind.Player or BodyKind.Creature) && behind < 4 && host.BindingOf(on) is FreeBinding next && next.Held(host, way, Rigid.GetRid(), out holds, behind + 1)) return true;
        }
        return false;
    }

    /// <summary>How far a loose thing has to have to go before it gives way, m.</summary>
    const float Give = 0.03f;

    /// <summary>How long nothing has borne it up, s: a bounce doesn't take it from what it lies on.</summary>
    float _clear;

    /// <summary>What it lies on that isn't its yet, and for how long, s: only what it comes to lie on takes it, not everything a piece knocks against as a ship breaks up.</summary>
    Body _next;
    float _lain;

    /// <summary>What it is still over so long after it last lay on it, and how long it lies on something before it is that one's, s.</summary>
    const float Bounce = 0.4f, Lain = 0.25f;

    /// <summary>One that has to ask what it touches (<see cref="HullTouch"/>) asks what bears it up on one tick of so many, and whether a crash of its goes on, on one of so many.</summary>
    const int Bearing = 6, Crash = 3;
    int _awake; // (ticks)
    HullTouch _touch;

    /// <summary>What bears it up (<see cref="Body.Support"/>): what it touches from above, that of what holds it before any other's.</summary>
    void Feel(PhysicsHost host)
    {
        Body b = Body;
        if (b.Asleep) return; // (as it lay down)
        if (!_told && _awake % Bearing != 0) return;
        float since = (_told ? 1 : Bearing) / 60f;
        N.Vector3 g = host.World.GravityAt(b);
        bool any = false;
        Body on = null;
        if (g.LengthSquared() > 1e-6f)
        {
            Vector3 up = -N.Vector3.Normalize(g).ToGodot();
            Transform3D at = GodotMath.TransformOf(b);
            Bears(Rigid, default, at, up);
            foreach (HullCopy c in _shapes.Copies)
                if (c.As != Waits.Away && HullCopies.Between(b, c) is var to) Bears(c.Node, c.Holder, to * at, to.Basis * up);
        }
        _clear = any ? 0f : _clear + since;
        if (!any)
        {
            if (_clear > Bounce) _lain = 0f;
            (b.Support, b.StandsOn) = (b.Frame != null && _clear < Bounce && b.Support != Support.None ? Support.Over : Support.None, null);
            return;
        }
        if (on != _next) (_next, _lain) = (on, 0f);
        _lain += since;
        if (on == b.Frame || _lain > Lain) (b.Support, b.StandsOn) = (Support.On, on);
        else if (b.Support == Support.On) (b.Support, b.StandsOn) = (b.Frame != null ? Support.Over : Support.None, null);

        void Bears(CollisionObject3D node, Rid but, Transform3D at, Vector3 up)
        {
            if (!_told)
            {
                (_touch ??= new HullTouch()).Ask(_shapes, node, but, at, up, 0.6f, blow: false);
                foreach (HullTouch.Face f in _touch.Faces) if (f.Pushes) By(f.Of);
                return;
            }
            PhysicsDirectBodyState3D state = PhysicsServer3D.BodyGetDirectState(node.GetRid());
            int count = state?.GetContactCount() ?? 0;
            for (int i = 0; i < count; i++)
                if (state.GetContactLocalNormal(i).Dot(up) >= 0.6f) By(state.GetContactColliderObject(i));
        }

        void By(GodotObject thing)
        {
            Body of = host.World.HolderFor(host.HolderOf(thing, out _), b);
            if (!any || of == b.Frame) on = of;
            any = true;
        }
    }

    /// <summary>What a node of it touches there, in the space the wreck is in.</summary>
    void Touching(PhysicsHost host, Rid node, Transform3D back)
    {
        PhysicsDirectBodyState3D state = PhysicsServer3D.BodyGetDirectState(node);
        int count = state?.GetContactCount() ?? 0;
        for (int i = 0; i < count; i++)
        {
            GodotObject collider = state.GetContactColliderObject(i);
            Body other = host.Touched(collider);
            _contacts.Add(new Contact((back * state.GetContactLocalPosition(i)).ToNumerics(), (back.Basis * state.GetContactLocalNormal(i)).ToNumerics(),
                other, other != null ? Surface.Body : GodotQuery.SurfaceOf(collider), Push: state.GetContactImpulse(i).Length()));
        }
    }

    /// <summary>
    /// The same of one that has to ask: what it touches where the engine's step has left it, those that push it the way of its blow first (up, where it had none). Where nothing there does
    /// that, what it touched as the step began: it struck that and is past it.
    /// </summary>
    void Ask(PhysicsHost host, bool blow)
    {
        Body b = Body;
        N.Vector3 way = MathX.SafeNormalize(blow ? b.InParentBlow : -host.World.GravityAt(b), N.Vector3.UnitY);
        _touch ??= new HullTouch();
        if (!From(false) && blow) From(true);

        bool From(bool began)
        {
            bool found = Of(Rigid, default, began ? new Transform3D(new Basis(_left.Rotation.ToGodot()), _left.Position.ToGodot()) : GodotMath.TransformOf(b), Transform3D.Identity);
            foreach (HullCopy c in _shapes.Copies)
                if (c.As != Waits.Away && (!began || c.Was != null) && HullCopies.Between(b, c) is var to)
                    found |= Of(c.Node, c.Holder, began ? c.Was.Value : to * GodotMath.TransformOf(b), to.AffineInverse());
            return found;
        }

        bool Of(CollisionObject3D node, Rid but, Transform3D at, Transform3D back)
        {
            _touch.Ask(_shapes, node, but, at, back.Basis.Inverse() * way.ToGodot(), 0.7f, blow);
            bool found = false;
            foreach (HullTouch.Face f in _touch.Faces)
            {
                Body other = host.Touched(f.Of);
                if (!f.Pushes && _touch.Faces.Exists(o => o.Pushes && host.Touched(o.Of) == other)) continue; // (a wall it scrapes as it lands has no part in the floor's blow, and both are the ground)
                _contacts.Add(new Contact((back * f.Point).ToNumerics(), (back.Basis * f.Normal).ToNumerics(), other, other != null ? Surface.Body : GodotQuery.SurfaceOf(f.Of)));
                found |= f.Pushes;
            }
            return found;
        }
    }

    /// <summary>Where it was as the engine's step began.</summary>
    (N.Vector3 Position, N.Quaternion Rotation) _left;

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
        if (_shapes is { Copies.Count: > 0 }) Pushed(host);
    }

    public override void Strike(PhysicsHost host)
    {
        if (_shapes != null && Near) Feel(host);
        if (!_hasExpected) return;
        _hasExpected = false;
        Body b = Body;
        bool blow = b.InParentBlow.Length() > host.World.Rules.Contacts.EventSpeed;
        if (!blow && !host.World.Crashing(b)) return;

        if (!_told && !blow && _awake % Crash != 0) return;

        _contacts.Clear();
        if (!_told) Ask(host, blow);
        else Touching(host, Rigid.GetRid(), Transform3D.Identity);
        if (_told && _shapes != null)
            foreach (HullCopy c in _shapes.Copies)
                if (c.As != Waits.Away) Touching(host, c.Node.GetRid(), HullCopies.Between(b, c).AffineInverse());
        if (blow) host.World.FreeBodyImpact(b, b.InParentBlow, _contacts);
        else foreach (Contact c in _contacts) host.World.StillTouches(b, c.Other);
    }

    public override void Flush(PhysicsHost host, float dt)
    {
        Body b = Body;
        b.InParentComing = b.InParentTurning = N.Vector3.Zero;
        _slept = b.Asleep;
        if (b.Asleep) return; // (what would wake it already has: PhysicsWorld.ApplyForces, AddImpulse)
        _awake++;
        _left = (b.InParentPosition, b.InParentRotation);
        if (Rigid.Sleeping) Rigid.Sleeping = false;
        Vector3 before = Rigid.LinearVelocity; // read first: an impulse may change it at once
        N.Vector3 weight = b.PendingForceFrom(ForceKind.Gravity);
        Vector3 push = (b.PendingTotalForce - weight).ToGodot(), impulse = b.PendingTotalImpulse.ToGodot();
        if (weight == N.Vector3.Zero) weight = b.Mass * host.World.GravityAt(b); // (woken since the forces were summed)
        bool slow = weight != N.Vector3.Zero && before.LengthSquared() < Slow * Slow; // (with nothing pulling on it, it lies on nothing: all of it handed on, the last of its weight's going too)
        if (weight != _weight && !Little(weight - _weight)) Rigid.ConstantForce = (_weight = weight).ToGodot();
        if (Little(push.ToNumerics())) push = Vector3.Zero;
        if (push != Vector3.Zero) Rigid.ApplyCentralForce(push);
        if (impulse != Vector3.Zero) Rigid.ApplyCentralImpulse(impulse);
        if (b.PendingSpin != N.Vector3.Zero) Rigid.AngularVelocity += b.PendingSpin.ToGodot(); // (before the impulse: set after it, it would take the impulse back)
        if (b.PendingSpinImpulse != N.Vector3.Zero) Rigid.ApplyTorqueImpulse(b.PendingSpinImpulse.ToGodot());
        _expected = before + (push + _weight.ToGodot()) / b.Mass * dt + impulse / b.Mass;
        (b.InParentComing, b.InParentTurning) = (_expected.ToNumerics(), Rigid.AngularVelocity.ToNumerics());
        _hasExpected = true;
        Tell(host, dt);

        // Each force given wakes the engine's body. What wouldn't wake one that sleeps (PhysicsWorld.ApplyForces) doesn't keep one awake that hardly moves: a breath of wind, its weight a hair less a little higher up.
        bool Little(N.Vector3 force) => slow && force.LengthSquared() < 1e-4f * b.Mass * b.Mass;
    }

    /// <summary>Slower than this it hardly moves, m/s.</summary>
    const float Slow = 0.5f;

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

