using System.Collections.Generic;
using System.Linq;
using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// The structures' bodies in other spaces than the one each is in (ARCHITECTURE.md 2, "Cabins nest to any depth"). A structure's child lives in its cabin's space and never in the one
/// outside, so what is in the one can meet what is in the other only by a body of its own there: a second one with the same shapes (<see cref="HullCopy"/>), put where the real
/// one is, that answers for it (<see cref="PhysicsHost.BodyOf"/>).
/// <list type="bullet">
/// <item><b>In the cabin of a structure beside it</b>: it meets what that one holds, and they meet it. Every touch between two structures across that line is had there, and nowhere else.</item>
/// <item><b>In the cabin of a structure beside its holder</b>: what two decks side by side hold is in neither's space outside. What the younger one holds goes into the older one's cabin,
/// and the two meet there, stand the decks still or fly.</item>
/// <item><b>In the space outside its holder's, and in each further out</b>: it meets what nothing moves there (the ground, trees, places, a base; in the cabin of what holds its holder, that one's walls). Only what lies loose there meets it, and rests against it.</item>
/// </list>
/// A hull is swept by it as well as by its own (<see cref="HullBinding"/>); one the engine moves is pushed by what its copy meets (<see cref="FreeBinding"/>). And a structure that moves is
/// swept by those that touch what stands in or on it, or that are of it (<see cref="HullBinding.Past"/>): so a carrier brings what stands out over its edge up against another's, never through.
///
/// <para><b>And it is what goes in.</b> Crossing into a space where one waits, a structure only takes it up: no shape changes space on that tick. So a craft has one as soon as
/// it will reach another structure within <see cref="Ahead"/>, or leave the one that holds it, and one held by a structure as soon as somebody sits at its controls or something lies loose by it. It is made so many shapes a tick (<see cref="StructureShapes.PerTick"/>);
/// thrown in sooner than that, it has the rest made as it crosses, and so has one that something loose would be at sooner. Not needed for <see cref="Kept"/>, it goes.</para>
/// </summary>
public sealed class HullCopies
{
    /// <summary>How far ahead it is looked for what a structure will come to, s.</summary>
    public const float Ahead = 1f;

    /// <summary>One nobody needs is kept so long, s.</summary>
    public const float Kept = 5f;

    /// <summary>Ticks between two looks at who is near whom.</summary>
    const int Every = 6;

    /// <summary>One with no controls and no more shapes than this goes over by its own node, which costs less than having a copy.</summary>
    const int Few = 24;

    /// <summary>One structure, as a look finds it.</summary>
    sealed class Thing
    {
        public Body Body;
        public BodyBinding Binding;
        public Aabb Box;
        public Transform3D At;
        public Vector3 Middle, Velocity;
        public float Radius, Turning;
        public bool Moves, Craft, Seated;
        public readonly List<Thing> Held = new();
    }

    readonly PhysicsHost _host;
    readonly List<Thing> _things = new(), _pool = new(), _outside = new();
    readonly Dictionary<Body, Thing> _thing = new();
    int _wait;

    public HullCopies(PhysicsHost host)
    {
        _host = host;
        host.World.Unregistered += Without;
        host.World.Registered += _ => _wait = 0; // (something let down against a craft is by it at once)
        host.World.Crossed += (b, _) => { if (PhysicsWorld.IsStructure(b) && b.Motion != Motion.Fixed) _wait = 0; }; // (what a structure takes up over the ground has the ground under it in the very step that comes)
    }

    /// <summary>How many wait now, and how many went or were made in the last tick.</summary>
    public int Count { get; private set; }
    public int Made { get; private set; }

    /// <summary>As the tick ends, everything where it is: who needs one, some more of each that isn't whole, and every one put where its structure is.</summary>
    internal void Tick(float dt)
    {
        Count = Made = 0;
        if (--_wait <= 0)
        {
            _wait = Every;
            Look(dt * Every);
        }
        foreach (BodyBinding b in _host.Bindings)
        {
            if (b.Shapes is not { Copies.Count: > 0 } shapes) continue;
            for (int i = shapes.Copies.Count - 1; i >= 0; i--)
            {
                HullCopy c = shapes.Copies[i];
                if (c.Idle > Kept)
                {
                    Drop(b, c);
                    continue;
                }
                Count++;
                shapes.Make(c, StructureShapes.PerTick);
                Tell(b, c);
                if (c.As != Waits.Away && c.Whole) b.PutThere(c, Between(b.Body, c), dt);
            }
        }
    }

    // ---- Where one waits ------------------------------------------------------------------------

    static Waits Is(Body body, HullCopy copy) =>
        copy.In != null && copy.In.Frame == body.Frame ? Waits.Inside
        : body.Frame == null ? Waits.Away
        : copy.In == null || body.Frame.IsIn(copy.In) ? Waits.Outside
        : copy.In != body.Frame && copy.In.Frame == body.Frame.Frame ? Waits.Across : Waits.Away;

    /// <summary>From the axes of the space a structure is in to those of the one its copy waits in.</summary>
    internal static Transform3D Between(Body body, HullCopy copy) => copy.As switch
    {
        Waits.Inside => GodotMath.TransformOf(copy.In).AffineInverse(),
        Waits.Outside => Out(body.Frame, copy.In),
        Waits.Across => GodotMath.TransformOf(copy.In).AffineInverse() * GodotMath.TransformOf(body.Frame),
        _ => Transform3D.Identity,
    };

    /// <summary>From a structure's own axes to those of a space it is in, however far out.</summary>
    static Transform3D Out(Body from, Body to)
    {
        Transform3D at = GodotMath.TransformOf(from);
        for (Body h = from.Frame; h != to; h = h.Frame) at = GodotMath.TransformOf(h) * at;
        return at;
    }

    /// <summary>What of all that holds a body stands in the space this one waits in, outside: the two never meet there.</summary>
    static Body Holding(Body body, HullCopy copy)
    {
        Body h = body.Frame;
        while (h.Frame != copy.In) h = h.Frame;
        return h;
    }

    /// <summary>It is told what it meets there, as that changes: its structure crossed, or what holds it has another body.</summary>
    void Tell(BodyBinding b, HullCopy c)
    {
        Waits now = Is(b.Body, c);
        if (now != c.As || !c.Told)
        {
            (c.As, c.Told, c.Was) = (now, true, null);
            c.Node.ForceUpdateTransform(); // (the tree tells the engine where a node is as the frame ends, one just made or moved: told now, or it would undo what is put after)
            b.Wait(c);
        }
        c.Pass(now == Waits.Outside && _host.BindingOf(Holding(b.Body, c))?.Collider is { } o ? o.GetRid() : default);
    }

    // ---- Who needs one ----------------------------------------------------------------------------

    void Look(float since)
    {
        Gather();
        foreach (Thing t in _things)
        {
            (t.Binding as HullBinding)?.Past.Clear();
            foreach (HullCopy c in t.Binding.Shapes.Copies)
            {
                c.Idle += since;
                c.Meets = false;
            }
        }
        foreach (Thing holder in _things)
        {
            List<Thing> beside = holder.Body.Frame == null ? _outside : _thing.TryGetValue(holder.Body.Frame, out Thing outer) ? outer.Held : null;
            if (beside == null) continue;
            foreach (Thing t in beside)
            {
                if (t != holder && t.Body.Motion != Motion.Fixed) Beside(t, holder);
                if (t.Body.Id > holder.Body.Id && t.Held.Count > 0 && holder.Held.Count > 0) Across(t, holder);
            }
            foreach (Thing t in holder.Held)
                if (t.Body.Motion != Motion.Fixed) Leaving(t, holder);
        }
        foreach (Thing t in _things)
        {
            if (t.Body.Motion != Motion.Kinematic) continue; // (what the engine moves is pushed)
            foreach (HullCopy c in t.Binding.Shapes.Copies)
            {
                Waits waits = Is(t.Body, c);
                if (!c.Meets || waits is not (Waits.Inside or Waits.Across)) continue;
                Passes(c.In);
                if (waits == Waits.Across) Passes(t.Body.Frame);

                void Passes(Body body)
                {
                    if (_thing.TryGetValue(body, out Thing by) && by.Binding is HullBinding hull) hull.Past.Add((t.Binding, c));
                }
            }
        }
    }

    /// <summary>
    /// One in the same space as a structure that can hold others: whether it will be in there, or meet what is. By one that may take it up it asks what bears it up (<see cref="BodyBinding.Near"/>),
    /// however few its shapes are: what lies on a wreck is that one's, and a small piece told of nothing lay on it as nobody's.
    /// </summary>
    void Beside(Thing t, Thing holder)
    {
        bool held = (t.Moves || holder.Moves) && _host.World.CanHold(holder.Body, t.Body), goes = held && (t.Craft || t.Binding.Shapes.ShapeCount > Few);
        if (!goes && holder.Held.Count == 0 && (!held || t.Binding.Near)) return;
        Vector3 past = t.Velocity - holder.Velocity;
        float far = t.Radius + holder.Radius + past.Length() * Ahead + _host.World.Rules.Riding.Edge;
        if (t.Middle.DistanceSquaredTo(holder.Middle) > far * far) return;
        Transform3D into = holder.At.AffineInverse();
        Aabb box = into * t.At * t.Box;
        Vector3 way = into.Basis * past * Ahead;
        bool meets = false;
        foreach (Thing c in holder.Held)
            meets |= (t.Moves || holder.Moves || c.Moves) && Swept(box, way - c.Velocity * Ahead).Intersects((c.At * c.Box).Grow(0.5f));
        held = held && Swept(box, way).Intersects(holder.Box.Grow(_host.World.Rules.Riding.Edge));
        t.Binding.Near |= held;
        goes &= held;
        if (goes || meets) Want(t, holder.Body, meets, now: meets && box.Intersects(holder.Box));
    }

    /// <summary>What two structures side by side hold: where one of the first's and one of the second's come to each other, the first's goes into the second's cabin too.</summary>
    void Across(Thing from, Thing into)
    {
        float far = Reach(from) + Reach(into) + (from.Velocity - into.Velocity).Length() * Ahead;
        if (from.Middle.DistanceSquaredTo(into.Middle) > far * far) return;
        foreach (Thing a in from.Held)
        {
            if (a.Body.Motion == Motion.Fixed) continue;
            Aabb box = from.At * a.At * a.Box;
            bool meets = false, now = false;
            foreach (Thing b in into.Held)
            {
                if (!(a.Moves || b.Moves || from.Moves || into.Moves)) continue;
                Aabb other = (into.At * b.At * b.Box).Grow(0.5f);
                meets |= Swept(box, (Going(a, from) - Going(b, into)) * Ahead).Intersects(other);
                now |= box.Intersects(other);
            }
            if (meets) Want(a, into.Body, true, now);
        }

        // How far off its middle what it holds may come to touch something within the while looked ahead.
        float Reach(Thing holder)
        {
            float most = holder.Radius;
            foreach (Thing t in holder.Held) most = Mathf.Max(most, (holder.At * t.Middle).DistanceTo(holder.Middle) + t.Radius + t.Velocity.Length() * Ahead);
            return most;
        }

        // How fast a held one goes, in the space its holder is in.
        Vector3 Going(Thing t, Thing holder) =>
            holder.At.Basis * t.Velocity + (holder.Moves ? holder.Body.InParentPointVelocity((holder.At * t.Middle).ToNumerics()).ToGodot() : Vector3.Zero);
    }

    /// <summary>
    /// One held by a structure: whether it will come out of it, or stands out of it already. The same of whatever holds that one, as far out as anything does: a piece that lies across another, which
    /// lies on a third, has its end on the ground all the same.
    /// </summary>
    void Leaving(Thing t, Thing holder)
    {
        t.Binding.Near = true;
        Transform3D at = t.At;
        Vector3 goes = t.Velocity;
        float turning = t.Turning;
        for (Thing of = holder; of != null; of = of.Body.Frame is { } next ? _thing.GetValueOrDefault(next) : null)
        {
            Aabb box = at * t.Box, way = Swept(box, goes * Ahead).Grow(turning * t.Radius * Ahead); // (a long nose turned is out over the edge before its middle goes anywhere)
            bool leaves = !of.Box.Encloses(way), now = !of.Box.Encloses(box);
            // (Its holder's bounds are no wall: the ground comes up between a base's wings, under its panel and over its buried roof.)
            if (!leaves && t.Moves) (leaves, now) = (Stands(way.Grow(0.5f), of), Stands(box.Grow(0.5f), of));
            if (!t.Moves) leaves = t.Body.Motion == Motion.Free && t.Binding.Shapes.Copies.Any(c => c.In == of.Body.Frame); // (what the engine moves lies on it, asleep)
            at = of.At * at;
            float soon = LooseBy(t, at, of);
            if (leaves || t.Seated || soon < float.PositiveInfinity) Want(t, of.Body.Frame, leaves, now: leaves && now, soon);
            // As the next one out sees it.
            goes = of.At.Basis * goes + (of.Moves ? of.Body.InParentPointVelocity((at * t.Box.GetCenter()).ToNumerics()).ToGodot() : Vector3.Zero);
            turning += of.Turning;
        }
    }

    /// <summary>Whether anything nothing moves stands in a box of a structure's cabin, in the space outside it.</summary>
    bool Stands(Aabb box, Thing holder)
    {
        if (_host.SpaceIn(holder.Body.Frame) is not { } space || !space.IsInsideTree()) return false;
        _by.Size = box.Size;
        return WorldQuery.Of(space).OverlapsHere(_by, holder.At * new Transform3D(Basis.Identity, box.GetCenter()), Mask.Rules(Layers.OutsideMask | (holder.Body.Frame != null ? Layers.Interior : 0u)), 1,
            holder.Binding.Collider.GetRid()).Count > 0;
    }

    /// <summary>How near what lies loose in the space outside is by a held structure, m.</summary>
    const float By = 4f;
    readonly BoxShape3D _by = new();

    /// <summary>How big a loose thing is taken to be, from its middle, m, and how much faster than it goes it may soon come, m/s (let fall by it).</summary>
    const float Big = 1f, Sooner = 5f;

    /// <summary>The soonest that something the engine moves, and no structure can hold yet (T2.7: loose things follow in their own piece), could be at it from the space outside, s; never, with none near it.</summary>
    float LooseBy(Thing t, Transform3D at, Thing holder)
    {
        float soonest = float.PositiveInfinity;
        if (_host.SpaceIn(holder.Body.Frame) is not { } space || !space.IsInsideTree()) return soonest;
        Transform3D back = at.AffineInverse();
        _by.Size = t.Box.Size + Vector3.One * (2f * By);
        foreach (Godot.Collections.Dictionary hit in WorldQuery.Of(space).OverlapsHere(_by, at * new Transform3D(Basis.Identity, t.Box.GetCenter()), Mask.Loose, 32))
        {
            if (hit["collider"].AsGodotObject() is not RigidBody3D r) continue;
            Vector3 middle = back * r.GlobalPosition;
            float off = middle.DistanceTo(middle.Clamp(t.Box.Position, t.Box.End)) - Big;
            soonest = Mathf.Min(soonest, Mathf.Max(0f, off) / ((r.LinearVelocity - holder.Velocity).Length() + Sooner));
        }
        return soonest;
    }

    static Aabb Swept(Aabb box, Vector3 way) => box.Merge(new Aabb(box.Position + way, box.Size));

    void Want(Thing t, Body into, bool meets, bool now, float soon = float.PositiveInfinity)
    {
        StructureShapes shapes = t.Binding.Shapes;
        HullCopy copy = null;
        foreach (HullCopy c in shapes.Copies)
            if (c.In == into) copy = c;
        if (copy == null)
        {
            if (t.Binding.Another() is not { } node) return;
            _host.SpaceIn(into).AddChild(node);
            copy = shapes.Copy(node, into);
            _host.Answers(node, t.Binding);
            Made++;
        }
        copy.Idle = 0f;
        copy.Meets = meets;
        if (now || soon * Godot.Engine.PhysicsTicksPerSecond < shapes.Left(copy) + Every) shapes.Make(copy);
    }

    // ---- What there is ------------------------------------------------------------------------------

    void Gather()
    {
        foreach (Thing t in _things)
        {
            t.Held.Clear();
            (t.Body, t.Binding) = (null, null); // (one left over holds nobody: a wreck let go of stayed in memory by it, with all its blocks)
            _pool.Add(t);
        }
        _things.Clear();
        _outside.Clear();
        _thing.Clear();
        foreach (BodyBinding b in _host.Bindings)
        {
            b.Near = false;
            if (b.Shapes is not { ShapeCount: > 0 }) continue;
            Thing t;
            if (_pool.Count == 0) t = new Thing();
            else
            {
                t = _pool[^1];
                _pool.RemoveAt(_pool.Count - 1);
            }
            Body body = b.Body;
            (t.Body, t.Binding, t.Box, t.At) = (body, b, b.Shapes.Bounds, GodotMath.TransformOf(body));
            t.Middle = t.At * t.Box.GetCenter();
            t.Radius = t.Box.Size.Length() * 0.5f;
            t.Moves = body.Motion != Motion.Fixed && !body.Asleep;
            t.Velocity = t.Moves ? body.InParentPointVelocity(t.Middle.ToNumerics()).ToGodot() : Vector3.Zero;
            t.Turning = t.Moves ? body.InParentAngularVelocity.Length() : 0f;
            t.Craft = body.Controller is VesselController;
            t.Seated = body.Controller is VesselController { Flight.Seated: true };
            _things.Add(t);
            _thing[body] = t;
        }
        foreach (Thing t in _things)
            if (t.Body.Frame == null) _outside.Add(t);
            else if (_thing.TryGetValue(t.Body.Frame, out Thing holder)) holder.Held.Add(t);
    }

    // ---- Gone -------------------------------------------------------------------------------------

    void Drop(BodyBinding b, HullCopy copy)
    {
        _host.Answers(copy.Node, null);
        b.Shapes.Drop(copy);
    }

    /// <summary>A body left this world: with it go those that waited for it, and those that waited in its cabin.</summary>
    void Without(Body gone)
    {
        foreach (BodyBinding b in _host.Bindings)
        {
            if (b.Shapes is not { Copies.Count: > 0 } shapes) continue;
            for (int i = shapes.Copies.Count - 1; i >= 0; i--)
                if (b.Body == gone || shapes.Copies[i].In == gone) Drop(b, shapes.Copies[i]);
        }
        _wait = 0;
    }
}
