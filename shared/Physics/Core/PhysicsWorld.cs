using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// The shared physics module's heart: every body registers here once, every force goes
/// through <see cref="AddForce"/>, every contact through the same rules, and the rest of the
/// game hears about physics only through the events below.
///
/// One tick, in a fixed order (the engine host calls these in turn):
/// <list type="number">
/// <item><see cref="BeginTick"/>; free bodies sync from the engine and report their impacts.</item>
/// <item><see cref="ApplyForces"/>: each body's own drive (thrust), then gravity from its zone or
///   ship core, then outside forces (weather), then reactors (legs gripping against the wind).</item>
/// <item><see cref="Integrate"/>: kinematic bodies get velocity += ΣF/m·dt + ΣJ/m.</item>
/// <item>The host moves kinematic bodies with collisions (hulls, then creatures, then
///   characters), reporting contacts to <see cref="ResolveContacts"/>.</item>
/// <item><see cref="EndTick"/>: controllers react, craters are cut, stuck bodies are rescued.</item>
/// <item>The host hands free bodies their summed force and impulse; the engine integrates them
///   in its own step. <see cref="FinishTick"/> clears the sums (forces added between ticks land in the next).</item>
/// </list>
/// Bodies always go in registration order, so the same inputs give the same trajectories.
/// </summary>
public sealed class PhysicsWorld
{
    public PhysicsRules Rules { get; }
    public ZoneGravity Zone { get; } = new();
    public IWorldQuery Query { get; set; } = NoQuery.Instance;

    /// <summary>The terrain's edit API, for craters. Null: impacts make no holes.</summary>
    public ITerrainEditor Terrain { get; set; }

    /// <summary>Where the water is (seas, rivers, lakes): a volume bodies go into. Null: a dry zone.</summary>
    public IWaterField Water { get; set; }

    /// <summary>The land where it isn't solid just now, for the feet of a craft left there. Null: what isn't solid isn't there.</summary>
    public ILand Land { get; set; }

    /// <summary>The planet's trees, which a structure breaks (<see cref="ResolveContacts"/>). Null: flora holds like the ground.</summary>
    public IFloraField Flora { get; set; }

    public List<IForceProvider> ForceProviders { get; } = new();
    public List<IStuckField> StuckFields { get; } = new();
    public StuckGuard Stuck { get; }

    public IReadOnlyList<Body> Bodies => _bodies;
    public long Tick { get; private set; }

    /// <summary>Something collided (ground, another body). Damage already applied.</summary>
    public event Action<ImpactInfo> Impact;

    /// <summary>A vessel settled on the ground and stopped simulating.</summary>
    public event Action<Body> Landed;

    /// <summary>A landed vessel woke up because its pilot applied thrust.</summary>
    public event Action<Body> LiftedOff;

    /// <summary>A ground impact cut a real crater into the terrain.</summary>
    public event Action<CraterInfo> Cratered;

    /// <summary>A stuck body was moved to open space.</summary>
    public event Action<RescueInfo> Rescued;

    /// <summary>A section broke off a structure and became a wreck body.</summary>
    public event Action<SeverInfo> Severed;

    /// <summary>A body changed how it is moved (a vessel out of hull points became a free wreck).</summary>
    public event Action<Body> MotionChanged;

    /// <summary>Terrain, a tree or a structure changed here.</summary>
    public event Action<Region> RegionChanged;

    /// <summary>What changed touches this body: asleep, it must wake (engines don't wake a body by themselves when what is under it goes).</summary>
    public event Action<Body> Stirred;

    public event Action<Body> Registered, Unregistered;

    /// <summary>A body changed hands (<see cref="Riding.Move"/>, wherever it was called from): the body, in its new space, and what held it before.</summary>
    public event Action<Body, Body> Crossed;

    internal void HasCrossed(Body body, Body was) => Crossed?.Invoke(body, was);

    /// <summary>Structures here have cabins to hold others in (<see cref="Engine.PhysicsHost.SpaceIn"/>): without, every structure stays in the zone's own world.</summary>
    public bool Nests { get; set; }

    readonly List<Body> _bodies = new();
    readonly List<(Body cause, Vector3 center, float radius)> _craters = new();
    readonly HashSet<(int, int)> _pairs = new();
    readonly Dictionary<(int, int), Hit> _hits = new();
    readonly List<(int, int)> _over = new();
    int _nextId = 1;

    public PhysicsWorld(PhysicsRules rules)
    {
        Rules = rules;
        Stuck = new StuckGuard(this);
    }

    // ---- Registration -----------------------------------------------------------------

    /// <summary>Registers a body once, with its mass and drag area. From now on it is simulated in id order.</summary>
    public Body Register(BodySpec spec)
    {
        if (!(spec.Mass > 0f)) throw new ArgumentException($"{spec.Label}: a body needs a positive mass");
        var body = new Body(spec.Frame)
        {
            In = this,
            Id = _nextId++,
            Kind = spec.Kind,
            Motion = spec.Motion,
            Label = spec.Label,
            Mass = spec.Mass,
            DragArea = spec.DragArea,
            CenterOfMass = spec.CenterOfMass,
            Inertia = spec.Inertia,
            InParentPosition = spec.Position,
            InParentRotation = spec.Rotation,
            InParentVelocity = spec.Velocity,
            InParentAngularVelocity = spec.AngularVelocity,
            Shape = spec.Shape,
            Tag = spec.Tag,
        };
        body.Integrity = float.IsNaN(spec.Integrity) ? Impacts.Integrity(spec.Kind, spec.Mass, Rules.Integrity) : spec.Integrity;
        body.Density = float.IsNaN(spec.Density) || spec.Density <= 0f ? Rules.Water.DensityOf(spec.Kind) : spec.Density;
        _bodies.Add(body);
        Registered?.Invoke(body);
        return body;
    }

    public void Unregister(Body body)
    {
        if (!_bodies.Remove(body)) return;
        Stuck.Forget(body);
        (body.Controller as VesselController)?.LeaveRest();
        HostGone(body);
        foreach (Body b in _bodies)
        {
            if (b.Frame == body) Riding.Move(b, body.Frame); // (with whatever is in it, into the space the body was in)
            b.Sets.Remove(body);
        }
        body.In = null;
        Unregistered?.Invoke(body);
    }

    /// <summary>A body others may stand on is there for them no more: each lets go of it, and comes down.</summary>
    void HostGone(Body host)
    {
        foreach (Body b in _bodies)
        {
            bool stood = b.Support == Support.On && b.StandsOn == host;
            if (b.Underfoot == host) b.Underfoot = null;
            if (stood) (b.Support, b.StandsOn) = (Support.None, null);
            if (stood && IsStructure(b)) b.Asleep = false; // (its controller, if it has one, keeps its own word on that)
            (b.Controller as VesselController)?.HostGone(b, host, stood);
        }
    }

    /// <summary>
    /// A zone handover, leaving: takes a body out of this world exactly as it is, with everything
    /// riding in its cabin, however deep (riders keep their place aboard; nothing is let go), for another zone's
    /// world to <see cref="Adopt"/> in the same tick.
    /// Returns what left: the body first, then what is in it, each after what holds it.
    /// </summary>
    public List<Body> Release(Body body)
    {
        var leaving = new List<Body>();
        if (!_bodies.Contains(body)) return leaving;
        leaving.Add(body);
        foreach (Body b in _bodies)
            if (b.IsIn(body)) leaving.Add(b);
        // (A stable order: of two as deep, the one registered first.)
        for (int i = 2; i < leaving.Count; i++)
            for (int j = i; j > 1 && leaving[j - 1].Depth > leaving[j].Depth; j--) (leaving[j - 1], leaving[j]) = (leaving[j], leaving[j - 1]);
        foreach (Body b in leaving)
        {
            _bodies.Remove(b);
            b.In = null;
            b.Sets.RemoveAll(s => !leaving.Contains(s));
            if (b.StandsOn != null && !leaving.Contains(b.StandsOn)) (b.Support, b.StandsOn) = (Support.None, null);
            Stuck.Forget(b);
            (b.Controller as VesselController)?.LeaveRest(leaving);
        }
        foreach (Body b in leaving) HostGone(b); // (whoever stood on it and wasn't its yet)
        foreach (Body b in leaving) Unregistered?.Invoke(b);
        return leaving;
    }

    /// <summary>
    /// A zone handover, arriving: takes in bodies another world released, as they are (riders stay
    /// aboard). Each gets this world's next id, so the world still steps in id order.
    /// </summary>
    public void Adopt(IEnumerable<Body> bodies)
    {
        foreach (Body b in bodies)
        {
            if (_bodies.Contains(b)) continue;
            b.In = this;
            b.Id = _nextId++;
            b.Underfoot = null;
            b.Water = WaterState.Dry;
            if (b.Frame == null) (b.Controller as VesselController)?.Arrived();
            _bodies.Add(b);
            Registered?.Invoke(b);
        }
    }

    public Body Find(int id)
    {
        foreach (Body b in _bodies) if (b.Id == id) return b;
        return null;
    }

    // ---- The one force path ---------------------------------------------------------

    /// <summary>
    /// Adds a force for this tick, N. The only way anything pushes a body. Weather never reaches a
    /// sheltered body (<see cref="IsSheltered"/>), whichever provider sends it.
    /// </summary>
    public void AddForce(Body body, Vector3 force, ForceKind kind)
    {
        if (kind == ForceKind.Weather && IsSheltered(body)) return;
        body.Accumulate(force, kind);
    }

    /// <summary>Adds an instant change of momentum for this tick, N·s. Weather's never reaches a sheltered body.</summary>
    public void AddImpulse(Body body, Vector3 impulse, ForceKind kind)
    {
        if (kind == ForceKind.Weather && IsSheltered(body)) return;
        body.PendingImpulse += impulse;
        if (body.Asleep && body.Motion == Motion.Free) body.Asleep = false;
    }

    /// <summary>
    /// An impulse at a point (a gun's recoil, a hit, a blast, an explosion pushing a severed section away): it pushes, and off
    /// the centre of mass it turns, a free body and a flown vessel alike (the vessel through its controller, which holds it by
    /// its own thrusters and gyros: <see cref="VesselController.Take"/>). A base takes none. Given in the world, whatever holds the body.
    /// </summary>
    public void AddImpulseAt(Body body, Vector3 impulse, Vector3 point, ForceKind kind)
    {
        if (kind == ForceKind.Weather && IsSheltered(body)) return;
        if (body.Frame != null) (impulse, point) = (Riding.DirectionToLocal(body.Frame, impulse), body.Frame.FromWorld(point));
        AddImpulse(body, impulse, kind);
        body.PendingAngularImpulse += Vector3.Cross(point - body.InParentCenterOfMass, impulse);
    }

    /// <summary>Whether a zero-g volume holds the body (a powered grav lift): no gravity at all there, wherever it is. Null: none.</summary>
    public System.Func<Body, bool> Weightless;

    /// <summary>
    /// The acceleration gravity gives this body, in the axes of what holds it. Held in a zero-g volume (<see cref="Weightless"/>), none; out on a hull
    /// in mag boots, toward the face underfoot. Otherwise the core's of the innermost structure that holds it or has its middle inside
    /// (<see cref="Body.Inside"/>) and whose core is on: its down is that structure's. With none, the zone's (none in space).
    /// </summary>
    public Vector3 GravityAt(Body body)
    {
        if (Weightless?.Invoke(body) == true) return Vector3.Zero;
        // Out on a hull in mag boots, down is the face under the feet, whatever the core does.
        if (Rules.Riding.MagBoots && body.Kind == BodyKind.Player && body.Frame != null && !body.Roofed) return -body.InParentUp * Rules.Riding.MagBootGravity;
        Body by = null;
        foreach (Body h in body.Holders)
            if (h.Core is { On: true }) { by = h; break; }
        foreach (Body s in body.Sets)
            if (s.Core is { On: true })
            {
                if (by == null || Inner(s, by)) by = s;
                break;
            }
        if (by != null) return by == body.Frame ? by.Core.Local : Riding.DirectionToLocal(body.Frame, Riding.DirectionToWorld(by, by.Core.Local));
        return body.Frame == null ? Zone.At(body.InParentPosition) : Riding.DirectionToLocal(body.Frame, Zone.At(body.WorldPosition));
    }

    /// <summary>Up for a body, in the axes of what holds it: against what pulls on it. With nothing pulling, its holder's own up, or the world's.</summary>
    public Vector3 UpOf(Body body)
    {
        Vector3 g = GravityAt(body);
        return g.LengthSquared() > 1e-6f ? -Vector3.Normalize(g) : Vector3.UnitY;
    }

    // ---- Water ------------------------------------------------------------------------

    /// <summary>
    /// How a body sits in water right now, from its pose: the share of its height (feet to top,
    /// upright) under the surface over it. Under a structure's roof (<see cref="Body.Roofed"/>) it is dry, out on its deck it isn't;
    /// and a base is fixed whatever laps at it.
    /// </summary>
    public WaterState WaterStateOf(Body b)
    {
        if (Water == null || b.Roofed || b.Motion == Motion.Fixed) return WaterState.Dry;
        Vector3 p = b.WorldCenterOfMass;
        if (!Water.SurfaceAt(p, out float surface)) return WaterState.Dry;
        float feet = b.WorldPosition.Y - b.Shape.FeetBelowOrigin;
        return new WaterState(surface, WaterForces.SubmergedFraction(feet, b.WaterHeight ?? b.Shape.Height, surface));
    }

    /// <summary>
    /// The water's buoyancy on a body right now, N. A vessel holding itself up counts it into the
    /// load its engines hold, so it flies underwater as in air (only slower, through the drag).
    /// </summary>
    public Vector3 BuoyancyOn(Body b)
    {
        WaterState w = WaterStateOf(b);
        return WaterForces.Buoyancy(b.Mass, b.Density, w.Fraction, GravityAt(b), Rules.Water);
    }

    /// <summary>Everything the water does to a body this tick: buoyancy and drag (still water), N.</summary>
    Vector3 WaterForce(Body b, float dt)
    {
        float fraction = b.Water.Fraction;
        Vector3 v = b.Motion == Motion.Free ? b.WorldPointVelocity(b.WorldCenterOfMass) : b.WorldVelocity;
        if (b.Frame != null) v = Riding.DirectionToLocal(b.Frame, v);
        return WaterForces.Buoyancy(b.Mass, b.Density, fraction, GravityAt(b), Rules.Water)
               + WaterForces.Drag(b.Mass, b.DragArea, v, fraction, Rules.Water, dt);
    }

    // ---- Shelter ----------------------------------------------------------------------

    /// <summary>
    /// Whether weather reaches a body at all: the one shelter rule, which every weather provider
    /// goes through (<see cref="AddForce"/> drops weather pushes on a sheltered body, and providers
    /// may ask first to skip the work). Sheltered are:
    /// - a structure nothing ever moves (one in base mode);
    /// - a vessel that stands on another structure (attached by its gear, resting on it, docked to it): it
    ///   rides what holds it and feels no wind of its own (<see cref="VesselController.Clamped"/>);
    /// - whatever has a structure's roof over it (<see cref="Body.Roofed"/>).
    /// Everything else is pushed by its own mass and drag: players, creatures, crates, wrecks and
    /// hover, small and capital vessels, a capital ship included.
    /// </summary>
    public bool IsSheltered(Body body) =>
        body.Motion == Motion.Fixed || body.Roofed || body.Controller is VesselController { Clamped: true };

    // ---- Whose child a body is --------------------------------------------------------

    /// <summary>
    /// The one test of what a body is a child of (ARCHITECTURE.md 2, "Who is a child"), as each tick ends. <b>What it stands on decides</b>: the structure
    /// that is or holds that, or the world for the world's own ground, wherever that lies. In the air a hop over what holds it changes nothing.
    /// <b>Only what nothing holds up goes by where it is</b>: the innermost structure its middle is in, once inside until it is
    /// <see cref="PhysicsRules.RidingData.Edge"/> past the edge; else it is the world's. What is held still (in a seat or a pod, landed, or waiting
    /// for its ground) stays where it was put, and a structure nothing ever moves is asked nothing. Nothing else decides it, and only a change of it moves the body
    /// (<see cref="Riding.Move"/>).
    /// </summary>
    void Belongs(Body body)
    {
        if (IsStructure(body))
        {
            // (Landed, it lies as it lay: only what is over it is looked at again, now and then.)
            if (!Nests || body.Motion == Motion.Fixed || body.Asleep && (Tick + body.Id) % 30 != 0) return;
        }
        else if (body.Kind != BodyKind.Player && body.Frame == null)
        {
            // (Creatures, bags and cargo follow in their own pieces: T2.7.)
            body.Sets.Clear();
            body.Roofed = false;
            return;
        }
        Enclose(body);
        if (!body.Asleep && (IsStructure(body) || body.Kind == BodyKind.Player)) Rehold(body);
    }

    /// <summary>Whoever holds the body by what bears it up and what it is in now, has it.</summary>
    void Rehold(Body body)
    {
        Body holder = null;
        if (body.Support == Support.On) holder = HolderFor(body.StandsOn, body);
        else if (body.Support == Support.Over) holder = body.Frame;
        else
            foreach (Body s in body.Sets)
                if (CanHold(s, body) && !Among(s, body)) { holder = s; break; }
        if (holder != body.Frame) Riding.Move(body, holder);
    }

    /// <summary>
    /// A loose piece that nothing bears up, inside a wreck the engine tumbles, is among that one's blocks and no more: it goes its own way whatever the wreck strikes, and is stopped by the wreck
    /// itself where they meet. (What flies has its air and all in it with it; this has not.)
    /// </summary>
    static bool Among(Body wreck, Body body) => wreck.Motion == Motion.Free && body.Motion == Motion.Free && IsStructure(body);

    /// <summary>A structure was put down landed: whose it is, is found at once, as nothing moves it any more.</summary>
    internal void Landing(Body body)
    {
        if (!Nests) return;
        FindHolders();
        Enclose(body);
        Rehold(body);
    }

    public static bool IsStructure(Body b) => b.Kind is BodyKind.Vessel or BodyKind.Wreck;

    /// <summary>
    /// Whether a structure may hold a body: any may hold anything, but never what it is in itself, and one the engine tumbles holds no structure as heavy as itself
    /// (it doesn't bear that one, the two lie together on what bears them both).
    /// </summary>
    public bool CanHold(Body host, Body body) =>
        host != null && host != body && IsStructure(host) && !host.IsIn(body) && (host.Motion != Motion.Free || !IsStructure(body) || host.Mass > body.Mass);

    /// <summary>The structure that holds up what stands on something met: that itself, or whatever holds it. Null: the world's own.</summary>
    public Body HolderFor(Body met, Body body)
    {
        for (; met != null; met = met.Frame)
            if (CanHold(met, body)) return met;
        return null;
    }

    /// <summary>The structures a body's middle is in now (<see cref="Body.Inside"/>), and whether any has something over it.</summary>
    void Enclose(Body body)
    {
        body.Roofed = false;
        Vector3 middle = Middle(body);
        bool structure = IsStructure(body);
        foreach (ref readonly var h in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_holders))
        {
            Body s = h.Owner;
            float far = Vector3.DistanceSquared(middle, h.At);
            // (Nearly all of them are told by the distance alone.)
            if (far > h.Near2 && !body.Sets.Contains(s) || s == body || s.IsIn(body)) continue;
            IStuckField field = h.Field;
            int at = body.Sets.IndexOf(s);
            // Standing on something that isn't its (the ground at its side), it is out a step past the edge.
            float edge = at < 0 && !body.IsIn(s) ? 0f : body.Support == Support.On && !body.IsIn(s) ? Rules.Riding.Step : Rules.Riding.Edge, reach = field.Reach + edge;
            bool holds = far <= reach * reach && field.Holds(middle, edge);
            // Two structures whose middles lie in each other (a craft fills the hold of its carrier): the smaller is the one inside.
            if (holds && structure && !body.IsIn(s) && Room(body) >= Room(s) && FieldOf(body)?.Holds(s.WorldCenterOfMass) == true) holds = false;
            if (holds) body.Roofed |= field.Roofed(middle);
            if (holds == at >= 0) continue;
            if (!holds) { body.Sets.RemoveAt(at); continue; }
            for (at = 0; at < body.Sets.Count && !Inner(s, body.Sets[at]); at++) { }
            body.Sets.Insert(at, s);
        }
    }

    /// <summary>
    /// A body was put somewhere by the game, in the space <see cref="Riding.Move"/> put it in: what bore it up where it was is behind it, and what it is in is
    /// found here at once, for the tick that comes. That space is only where it starts: from its next move the one test says.
    /// </summary>
    public void Placed(Body body)
    {
        (body.Support, body.StandsOn, body.OnFloor) = (Support.None, null, false);
        body.Sets.Clear();
        FindHolders();
        Enclose(body);
    }

    /// <summary>A body's middle in the world: a walker's place is its feet.</summary>
    static Vector3 Middle(Body body) => body.Kind is BodyKind.Player or BodyKind.Creature ? body.WorldPosition + body.WorldUp * (body.Shape.Height * 0.5f) : body.WorldCenterOfMass;

    /// <summary>Of two structures a thing is in, whether the first is the inner one: it is in the other, or, both in one space, the smaller.</summary>
    static bool Inner(Body a, Body b) => a.IsIn(b) || !b.IsIn(a) && Room(a) < Room(b);

    /// <summary>
    /// Whether what stands in the world outside can come against a body: it is in no structure, or out in the open on one, or what holds it all is as good as still
    /// (landed, fixed, hovering), its ground at the door.
    /// </summary>
    public static bool Outdoors(Body body) => body.Frame == null || !body.Roofed || AtRest(body);

    /// <summary>What holds a body, all the way out, is as good as still: landed, fixed or hovering (<see cref="Still"/>). True in the world itself.</summary>
    public static bool AtRest(Body body)
    {
        foreach (Body h in body.Holders)
            if (h.InParentVelocity.LengthSquared() >= Still * Still) return false;
        return true;
    }

    /// <summary>Slower than this past the world, m/s, a structure's cabin has the world's ground in it.</summary>
    public const float Still = 2f;

    /// <summary>
    /// Whether a thing met is inside a body or carried by it, however long the chain (a craft in a craft in a craft, a crate,
    /// a sleeper), before the one test has said so (<see cref="Belongs"/>): a craft never rests on such a thing, whatever touches it from below (its ceiling knocked from inside faces
    /// up, as if it stood there). Inside is where the thing is, landed or hovering: its middle is in the structure
    /// (<see cref="IStuckField.Holds"/>), or, half out of a mouth, the part of a smaller one that <paramref name="touched"/> is. Of two whose
    /// middles lie in each other (a craft fills the hold of its carrier) the smaller is the one inside. Asked only of two that touch.
    /// </summary>
    public bool IsWithin(Body thing, Body body, Vector3? touched = null)
    {
        for (Body t = thing; t != null; t = t.Frame)
        {
            if (t == body) return true;
            if (body.IsIn(t)) return false;
            if (FieldOf(body) is not { } field) continue;
            bool smaller = Room(t) < Room(body);
            Vector3 middle = t.WorldCenterOfMass;
            if (field.Holds(middle) && (smaller || FieldOf(t)?.Holds(body.WorldCenterOfMass) != true)) return true;
            // (A hair into the thing from where they touch: on the face itself, which side it is on is the rounding's.)
            if (smaller && t == thing && touched is { } at && field.Holds(at + MathX.LimitLength(middle - at, 0.25f))) return true;
        }
        return false;
    }

    /// <summary>How big a body is, m3 (its upright cylinder).</summary>
    static float Room(Body b) => b.Shape.Height * b.Shape.Radius * b.Shape.Radius;

    IStuckField FieldOf(Body body)
    {
        foreach (IStuckField f in StuckFields) if (f.Owner == body) return f;
        return null;
    }

    // ---- Stepping ---------------------------------------------------------------------

    public void BeginTick()
    {
        Tick++;
        _pairs.Clear();
        // What each structure carries, chains included: its thrust has to move that too.
        foreach (Body b in _bodies) b.Carried = 0f;
        foreach (Body b in _bodies)
            if (b.Frame != null && IsStructure(b))
                foreach (Body h in b.Holders) h.Carried += b.Mass;
    }

    /// <summary>
    /// After the engine has been handed this tick's sums: start the next tick's accumulators. Forces
    /// added between ticks (a blast's push from game code) land in the next tick, never lost.
    /// </summary>
    public void FinishTick()
    {
        foreach (Body b in _bodies) b.ClearForces();
    }

    public void ApplyForces(float dt)
    {
        // Bodies' own drives first: a landed vessel decides here whether it wakes.
        foreach (Body b in _bodies) b.Controller?.Drive(this, b, dt);

        // Nothing pulls on a base: nothing could move it. Water buoys and slows everything in it.
        foreach (Body b in _bodies)
        {
            b.Water = WaterStateOf(b);
            if (b.Asleep || b.Motion == Motion.Fixed) continue;
            AddForce(b, b.Mass * GravityAt(b), ForceKind.Gravity);
            if (b.Water.InWater) AddForce(b, WaterForce(b, dt), ForceKind.Water);
            if (b.Kind == BodyKind.Wreck) Slow(b, dt);
        }

        foreach (IForceProvider p in ForceProviders) p.ApplyForces(this, dt);

        // A sleeping rigid body that something now pushes (a gust, a tornado) wakes, and from
        // then on carries its own weight (and its buoyancy) like everything else.
        foreach (Body b in _bodies)
        {
            if (!b.Asleep || b.Motion != Motion.Free) continue;
            if (b.PendingForce.LengthSquared() < 1e-4f * b.Mass * b.Mass && b.PendingImpulse == Vector3.Zero) continue;
            b.Asleep = false;
            AddForce(b, b.Mass * GravityAt(b), ForceKind.Gravity);
            if (b.Water.InWater) AddForce(b, WaterForce(b, dt), ForceKind.Water);
        }

        // Controllers that react to what is already pushing (legs gripping against the wind).
        foreach (Body b in _bodies) (b.Controller as IForceReactor)?.React(this, b, dt);
    }


    // ---- Adrift ---------------------------------------------------------------------------

    /// <summary>
    /// The one rule for what is adrift, a wreck, a piece broken off or a ship with no power: with nothing pulling on it where it is, it
    /// slows gradually to a stop (<see cref="PhysicsRules.DriftData.Brake"/>), so nothing drifts off for good (owner, 4 Dec). It comes to
    /// rest by what holds it (loose in the bay of a ship that flies on, it goes with the ship), else in the zone, where what is in a
    /// moon's reach goes with the moon. Gives the velocity it has left of <paramref name="velocity"/>, its centre of mass's past what holds it, after this tick.
    /// </summary>
    public Vector3 Slowed(Body body, Vector3 velocity, float dt) => IsAdrift(body) ? velocity - MathX.LimitLength(velocity, Rules.Drift.Brake * dt) : velocity;

    /// <summary>Where nothing pulls on it: not weightless in a grav lift, whose world still does.</summary>
    bool IsAdrift(Body b) => b.Motion != Motion.Fixed && GravityAt(b) == Vector3.Zero && Weightless?.Invoke(b) != true;

    void Slow(Body b, float dt)
    {
        if (!IsAdrift(b)) return;
        Vector3 velocity = b.InParentPointVelocity(b.InParentCenterOfMass);
        AddForce(b, (Slowed(b, velocity, dt) - velocity) * (b.Mass / dt), ForceKind.Other);
        // Its outermost point loses as much of its turning as the whole does of its way.
        float reach = MathF.Max(0.5f, MathF.Sqrt(b.Shape.Radius * b.Shape.Radius + b.Shape.Height * b.Shape.Height * 0.25f));
        b.PendingSpin = -MathX.LimitLength(b.InParentAngularVelocity, Rules.Drift.Brake / reach * dt);
    }

    /// <summary>
    /// Every structure with where it is and how far from there it can hold anything, squared (<see cref="IStuckField.Reach"/>): a hundred
    /// wrecks each ask after every structure every tick, and nearly all of them are told by the distance alone.
    /// </summary>
    readonly List<(Vector3 At, float Near2, Body Owner, IStuckField Field)> _holders = new();

    void FindHolders()
    {
        _holders.Clear();
        foreach (IStuckField f in StuckFields)
            if (f.Owner is { } o && f.Reach + Rules.Riding.Edge is var near) _holders.Add((o.WorldPosition, near * near, o, f));
    }

    /// <summary>
    /// Kinematic bodies: velocity += ΣF/m·dt + ΣJ/m, a flown vessel's impulses taken by its controller first (its mode's rule, and
    /// the turn). Free bodies are integrated by the engine from the same sums.
    /// </summary>
    public void Integrate(float dt)
    {
        foreach (Body b in _bodies)
        {
            if (b.Motion != Motion.Kinematic || b.Asleep) continue;
            Vector3 impulse = b.PendingImpulse;
            (b.Controller as VesselController)?.Take(b, ref impulse, b.PendingAngularImpulse);
            b.InParentVelocity += b.PendingForce / b.Mass * dt + impulse / b.Mass;
            b.InParentAngularVelocity += b.PendingSpin;
        }
    }

    /// <summary>After every body has moved: controllers react, craters are cut, stuck bodies are rescued.</summary>
    public void EndTick(float dt)
    {
        for (int i = 0; i < _bodies.Count; i++) _bodies[i].Controller?.AfterMove(this, _bodies[i], dt);
        EndHits(dt);
        FindHolders();
        for (int i = 0; i < _bodies.Count; i++) Belongs(_bodies[i]);

        // Craters are cut after everything has moved, in the order they happened, so a hole
        // never opens under a body halfway through the tick.
        for (int i = 0; i < _craters.Count; i++)
        {
            var (cause, center, radius) = _craters[i];
            if (Terrain == null) break;
            CraterResult result = Terrain.Crater(center, radius);
            Cratered?.Invoke(new CraterInfo(cause, center, radius, result.CellsRemoved, result.CellsRefused));
            if (result.CellsRemoved > 0) NotifyChanged(result.Changed);
        }
        _craters.Clear();

        Stuck.CheckAll();
        foreach (Body b in _bodies) b.Publish();
    }

    /// <summary>
    /// Terrain, a tree or a structure changed in this region, or a zone was loaded into it: wake
    /// what it touches, and check it for being stuck now rather than next tick. A landed craft looks at its
    /// feet first (<see cref="VesselController.Changed"/>): it is woken only if one of them has lost what it stood on.
    /// </summary>
    public void NotifyChanged(Region region)
    {
        Region near = region.Grow(Beside);
        foreach (Body b in _bodies)
        {
            if (b.Frame != null && !IsStructure(b) || !b.Touches(near) && !(b.Controller is VesselController { Gear: { } gear } && gear.StandsIn(near, b))) continue;
            if (b.Controller is VesselController v) v.Changed(b, region);
            else b.Asleep = false;
            Stuck.Check(b);
            Stirred?.Invoke(b);
        }
        RegionChanged?.Invoke(region);
    }

    /// <summary>What changes this near a body, m, may have borne it up: a foot counts as on what is within <see cref="LandingGear.Touch"/> of it.</summary>
    const float Beside = 0.25f;

    /// <summary>A whole zone was (re)loaded: check every body at once.</summary>
    public void NotifyZoneLoaded()
    {
        foreach (Body b in _bodies)
        {
            b.Asleep = false;
            Stuck.Check(b);
        }
    }

    // ---- Contacts -----------------------------------------------------------------------

    /// <summary>
    /// A kinematic body's contacts from one move, each resolved once with the velocity from
    /// before the move, so the impact speed is the real closing speed. Returns the velocity
    /// after: slid, glanced, rammed.
    /// </summary>
    /// <param name="velocity">what the move left of it: its way into each thing it met taken off, past how that goes itself</param>
    public Vector3 ResolveContacts(Body body, IReadOnlyList<Contact> contacts, Vector3 before, Vector3 velocity)
    {
        // Fixed things (terrain is many collision blocks) count as one impact per move: the
        // hardest one. Touching two terrain blocks at once is still one crash, not two.
        int hardest = -1;
        float most = 0f;
        body.Underfoot = null;
        // Trees first: what gives way is gone before the rest is met; what holds is met like the ground.
        Vector3 held = Trees(body, contacts, ref before, ref velocity), up = UpOf(body);
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (c.Other != null && c.Other != body)
            {
                if (Vector3.Dot(c.Normal, up) > 0.6f && !IsWithin(c.Other, body, c.Point))
                {
                    body.Underfoot = c.Other; // resting on it (a vessel on a deck)
                    if (c.Borne && LiesStill(c.Other, body, c.Point)) // loose, and as good as what it lies on
                    {
                        body.OnFloor = true;
                        (body.Between ??= new()).Add((c.Other, c.Point));
                    }
                }
                velocity = Ram(body, c.Other, c, before, velocity);
                continue;
            }
            if (_gave.Contains(i)) continue;
            if (Vector3.Dot(c.Normal, up) > 0.6f) body.OnFloor = true;
            float closing = -Vector3.Dot(before, c.Normal);
            if (closing > most)
            {
                most = closing;
                hardest = i;
            }
        }
        // Wedged in a tree's fork, no one limb is under it but together they hold it up: it rests there.
        if (held.LengthSquared() > 1e-6f && Vector3.Dot(Vector3.Normalize(held), up) > 0.6f) body.OnFloor = true;
        if (hardest >= 0) velocity = HitFixed(body, contacts[hardest], before, velocity);
        return velocity;
    }

    /// <summary>
    /// Whether something loose lies still where a craft touches it, so that it bears it: slower than 0.3 m/s there, and in its middle too. (The end of a post that goes over stands still for a moment while the
    /// rest of it goes on: a ship landed on one that whirled under it.)
    /// </summary>
    internal static bool LiesStill(Body loose, Body body, Vector3 at) =>
        Going(loose, body, at).LengthSquared() < 0.3f * 0.3f && Going(loose, body, body.IntoParent(loose.WorldCenterOfMass)).LengthSquared() < 0.3f * 0.3f;

    readonly HashSet<int> _gave = new();
    readonly List<(int Contact, FloraTree Tree)> _trees = new();
    readonly HashSet<long> _broken = new();

    /// <summary>
    /// A vessel's contacts with trees this move (<see cref="IFloraField"/>), nearest first, each tree once. One that what is
    /// left of the craft's way, or the weight resting on it, breaks (<see cref="Breaks"/>) is felled for good at once: it takes
    /// its share of that way, and the hull takes the damage two masses meeting do it, as from a craft it rams
    /// (<see cref="Impacts"/>: the one formula, the one safe speed). One that stands is met like the ground, and keeps what the
    /// hit wore off it, by the speed it was touched at. And a craft is held up only where it can land: trees bearing it up (together: it can be wedged in a fork)
    /// that none of its feet stands on give way too once it has come to rest on them, as its gear can't stand there, and so do
    /// any under a hover craft without gear (its plates see only the ground, and it never sets down on its hull). One with
    /// neither rests on its hull, and lands there. Only vessels break trees; creatures and sleepers are held by them, and rock
    /// never gives way. <paramref name="before"/> comes out as the way it has left for what it meets past them. Returns the sum
    /// of the normals of the trees that hold it.
    /// </summary>
    Vector3 Trees(Body body, IReadOnlyList<Contact> contacts, ref Vector3 before, ref Vector3 velocity)
    {
        _gave.Clear();
        _trees.Clear();
        _broken.Clear();
        Vector3 held = Vector3.Zero, met = before;
        if (Flora == null || body.Kind != BodyKind.Vessel) return held;
        float mass = body.Mass + body.Carried;
        Vector3 up = UpOf(body);
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (c.Surface != Surface.Flora || !Flora.TreeAt(c.Part, out FloraTree tree)) continue;
            if (_broken.Contains(tree.Id)) { _gave.Add(i); continue; }
            Vector3 blow = Blow(body, tree, c.Point, c.Normal, met, up);
            var (point, normal) = InWorld(body, c.Point, c.Normal);
            float into = MathF.Max(0f, -Vector3.Dot(met, blow));
            bool known = _trees.Exists(t => t.Tree.Id == tree.Id);
            if (!known && Breaks(body, tree, c.Point, blow, met, out float after))
            {
                Give(i, tree.Id);
                if (tree.Mass <= 0f) continue; // felled already, or a shrub: nothing to meet
                met += blow * (into - after);
                float damage = Impacts.Damage(Impacts.ReducedMass(body.Mass, tree.Mass), into, Rules.Contacts, body.Kind);
                Hurt(body, damage, point, normal);
                if (into > Rules.Contacts.EventSpeed) Impact?.Invoke(new ImpactInfo(body, null, point, normal, into, damage, c.Surface, 0f));
                continue;
            }
            // It stands, and is met like the ground: worn by the speed it was touched at, the one the hull's harm goes by. (Not by the craft's way at its stem: a hull sliding along a trunk barely touches it.)
            float touched = -Vector3.Dot(met, c.Normal);
            if (!known && touched > Rules.Contacts.EventSpeed) Flora.Wear(tree.Id, Rules.Flora.Spent(mass, tree, touched), point, Away(i));
            _trees.Add((i, tree));
            held += c.Normal;
        }
        if (held.LengthSquared() > 1e-6f && Vector3.Dot(Vector3.Normalize(held), up) > 0.3f && -Vector3.Dot(met, Vector3.Normalize(held)) <= Rules.Contacts.EventSpeed
            && body.Controller is VesselController { Gear: var gear, Hover: var hover } && (gear != null || hover != null))
        {
            bool stands = false;
            foreach (var (_, tree) in _trees) stands |= gear?.Stands(tree.Id) == true;
            if (!stands)
            {
                foreach (var (i, tree) in _trees) Give(i, tree.Id);
                held = Vector3.Zero;
            }
        }
        // What gave way stops nothing: the way it has left is slid along the rest, as the sweep would have had those not been there.
        // (Putting the sweep's slides back one by one sped a craft up where two trees met it at an angle to each other.)
        if (_gave.Count > 0)
        {
            velocity = met;
            for (int i = 0; i < contacts.Count; i++)
                if (!_gave.Contains(i)) velocity -= contacts[i].Normal * MathF.Min(0f, Vector3.Dot(velocity, contacts[i].Normal));
        }
        before = met;
        return held;

        // It falls away from the craft's middle, the way the craft was going. (Trees stand in the world, whatever the craft is in: they are told of it there.)
        Vector3 Away(int i) => Riding.DirectionToWorld(body.Frame, contacts[i].Point - body.InParentCenterOfMass + met);

        void Give(int i, long tree)
        {
            _gave.Add(i);
            if (_broken.Add(tree)) Flora.Fell(tree, InWorld(body, contacts[i].Point, contacts[i].Normal).Point, Away(i));
        }
    }

    /// <summary>
    /// The way a craft's blow on a tree is met, out of the tree: where it was touched, or level from its stem, whichever it closes on
    /// faster. (A crown hands the blow to the stem it hangs on: a leaf's slant doesn't turn it aside.)
    /// </summary>
    static Vector3 Blow(Body body, in FloraTree tree, Vector3 point, Vector3 normal, Vector3 velocity, Vector3 up)
    {
        if (tree.Stem is not { } stem) return normal;
        Vector3 from = MathX.Slide(point - (body.Frame == null ? stem : body.Frame.FromWorld(stem)), up);
        if (from.LengthSquared() < 1e-4f) return normal;
        from = Vector3.Normalize(from);
        return Vector3.Dot(velocity, from) < Vector3.Dot(velocity, normal) ? from : normal;
    }

    /// <summary>
    /// Whether a tree gives way to a craft (it and all it carries) meeting it with a velocity, by the one rule of hull and gear
    /// alike: it has the energy to break the tree's mass off and take it along (<see cref="PhysicsRules.FloraData.Through"/>, by
    /// how fast the place that strikes it goes, so a hull swung into it counts, and by how hard it pushes), or more weight rests
    /// on it than its trunk takes. <paramref name="after"/>: how fast it goes on into it, m/s; weight alone never slows a craft
    /// let down gently.
    /// </summary>
    bool Breaks(Body body, in FloraTree tree, Vector3 point, Vector3 normal, Vector3 velocity, out float after)
    {
        PhysicsRules.FloraData rules = Rules.Flora;
        float mass = body.Mass + body.Carried, into = MathF.Max(0f, -Vector3.Dot(velocity, normal));
        after = into;
        if (tree.Mass <= 0f) return true;
        float swung = MathF.Max(into, -Vector3.Dot(velocity + Vector3.Cross(body.InParentAngularVelocity, point - body.InParentPosition), normal));
        // Pushing is level: what bears down on it is its weight's.
        float push = MathF.Max(0f, -Vector3.Dot(MathX.Slide(body.PendingTotalForce, UpOf(body)), normal));
        if (rules.Through(mass, tree, swung, into <= Rules.Contacts.EventSpeed ? push : 0f) is { } through)
        {
            after = MathF.Min(into, through);
            return true;
        }
        after = MathF.Min(into, Rules.Contacts.EventSpeed);
        return WeightOf(body) * MathF.Max(0f, Vector3.Dot(normal, UpOf(body))) > rules.Takes(tree.Trunk) * tree.Left;
    }

    /// <summary>
    /// The first thing under a structure's foot it can stand on (<see cref="Layers.GearMask"/>): the ground, a deck, rock,
    /// or a tree that takes its weight and the blow it is coming down with (<paramref name="tree"/>: which, or 0), by the
    /// hull's own rule (<see cref="Breaks"/>). A tree that can't is looked through: coming down on it, the hull breaks it,
    /// so the gear never stands on what won't hold the craft. So is anything in the craft (<see cref="IsWithin"/>).
    /// </summary>
    public bool Footing(Body body, Vector3 from, Vector3 to, out RayHit hit, out long tree)
    {
        Vector3 along = Vector3.Normalize(to - from), down = along * MathF.Max(0f, Vector3.Dot(body.InParentVelocity, along));
        tree = 0;
        for (int i = 0; i < 8; i++)
        {
            if (!Query.Ray(from, to, Layers.GearMask, body, out hit)) return false;
            if (hit.Body == null || !IsWithin(hit.Body, body, hit.Point))
            {
                if (hit.Surface != Surface.Flora || Flora == null || !Flora.TreeAt(hit.Part, out FloraTree met)) return true;
                if (!Breaks(body, met, hit.Point, -along, down, out _))
                {
                    tree = met.Id;
                    return true;
                }
            }
            from = hit.Point + along * 0.05f; // (a ray from inside a crown passes out of it)
        }
        hit = default;
        return false;
    }

    /// <summary>The weight a body puts on what holds it up, N: its own and that of every structure it holds.</summary>
    public float WeightOf(Body body) => (body.Mass + body.Carried) * GravityAt(body).Length();

    /// <summary>Something fixed: bounce a little, scrape only if it was a real impact.</summary>
    Vector3 HitFixed(Body body, in Contact c, Vector3 before, Vector3 velocity)
    {
        float closing = -Vector3.Dot(before, c.Normal);
        if (closing <= 0f) return velocity;

        PhysicsRules.ContactData rules = Rules.Contacts;
        if (closing > 0.5f) velocity += c.Normal * closing * rules.Restitution; // glance off
        if (Impacts.Damage(body.Mass, closing, rules, body.Kind) > 0f)
            velocity -= MathX.Slide(velocity, c.Normal) * rules.Scrape;
        (body.Controller as IContactListener)?.OnContact(this, body, c, closing);
        ResolveImpact(body, null, c.Point, c.Normal, closing, c.Surface);
        return velocity;
    }

    /// <summary>
    /// Another body: both take the same damage (from the reduced mass, so ramming always hurts
    /// the rammer too) and trade momentum along the contact normal.
    /// </summary>
    Vector3 Ram(Body body, Body other, in Contact c, Vector3 before, Vector3 velocity)
    {
        float closing = -Vector3.Dot(before - Going(other, body, c.Point), c.Normal);
        if (closing <= 0f) return velocity;
        if (!_pairs.Add(Pair(body, other))) return velocity; // already resolved from the other side this tick

        // Resting on what holds it, or let down on it, it leans on it, and its weight is in that one's already (Body.Carried): only a real hit is one.
        bool aboard = other == body.Frame, leans = aboard && closing <= Rules.Contacts.EventSpeed;
        float m = body.Mass, mo = leans ? float.PositiveInfinity : MassOf(other);
        float mu = Impacts.ReducedMass(m, mo);
        float impulse = (1f + Rules.Contacts.Restitution) * mu * closing;
        float damage = Impacts.Damage(mu, closing, Rules.Contacts, body.Kind), hurts = Impacts.Damage(mu, closing, Rules.Contacts, other.Kind);

        // The slide already took out how fast this body closed on the other; put back the exchange instead. (Aboard, how it goes is told past the other, which goes too.)
        float back = impulse / m - closing + (aboard ? impulse / mo : 0f);
        if (c.Borne)
        {
            // Something loose that can give no way: it comes down on what is behind that, as on the ground, once. (Left the share of its speed such a light thing couldn't take from it, a ship lying still on a
            // piece of its own read as falling for good.) It goes down with the piece where that gives way all the same; where the piece springs up at it, only what the piece itself weighs pushes it up. (Taken
            // for the floor's, the speed of a half-tonne post that sprang off the ground threw a ship of 67 t up at 7 m/s.) The piece takes the blow one of its own weight takes.
            float came = Vector3.Dot(before, c.Normal), goes = came + closing;
            float floor = MathF.Min(goes, Vector3.Dot(Going(c.Behind, body, c.Point), c.Normal)), into = MathF.Max(0f, floor - came), own = goes - came - into;
            back = (into > 0.5f ? into * Rules.Contacts.Restitution : 0f) + own * (impulse / m / closing - 1f);
            damage = MathF.Max(damage, Impacts.Damage(m, into, Rules.Contacts, body.Kind));
            leans = closing <= Rules.Contacts.EventSpeed;
        }
        velocity += c.Normal * back;
        if (leans) return velocity;
        Shove(body, other, -c.Normal * impulse);

        var (point, normal) = InWorld(body, c.Point, c.Normal);
        Hurt(body, damage, point, normal);
        Hurt(other, hurts, point, -normal);
        (body.Controller as IContactListener)?.OnContact(this, body, c, closing);
        if (closing > Rules.Contacts.EventSpeed)
            Impact?.Invoke(new ImpactInfo(body, other, point, normal, closing, damage, Surface.Body, 0f));
        return velocity;
    }

    /// <summary>A body gives another a blow, N·s, in its own space's axes, wherever the other is: what stands still or sleeps wakes.</summary>
    void Shove(Body body, Body other, Vector3 blow)
    {
        other = Bearer(other);
        if (other.Frame != body.Frame) blow = Riding.DirectionToLocal(other.Frame, Riding.DirectionToWorld(body.Frame, blow));
        if (other.Motion == Motion.Kinematic) other.InParentVelocity += blow / other.Mass;
        else if (other.Motion == Motion.Free) AddImpulse(other, blow, ForceKind.Contact);
        if (other.Controller is VesselController v && (v.Frozen || v.Settling)) v.Wake(other);
        other.Asleep = false;
    }

    /// <summary>
    /// How fast the thing a body touches goes where they touch, in the space the touch is in, the body's own: what holds the body is still in its own
    /// cabin, one in the same space goes as it does there, and one in another (met as its twin, <see cref="Engine.Twins"/>; null: the world's own ground)
    /// as it goes past what holds the body.
    /// </summary>
    public static Vector3 Going(Body other, Body body, Vector3 at)
    {
        if (other == body.Frame) return Vector3.Zero;
        if (other != null && other.Frame == body.Frame) return other.InParentPointVelocity(at);
        if (body.Frame == null) return other?.WorldPointVelocity(at) ?? Vector3.Zero;
        Vector3 there = body.Frame.WorldPoint(at);
        return Riding.DirectionToLocal(body.Frame, (other?.WorldPointVelocity(there) ?? Vector3.Zero) - body.Frame.WorldPointVelocity(there));
    }

    /// <summary>A touch as whoever is told of it is told: its place and its normal in the world, from the space of the body that felt it.</summary>
    static (Vector3 Point, Vector3 Normal) InWorld(Body body, Vector3 point, Vector3 normal) =>
        body.Frame == null ? (point, normal) : (body.Frame.WorldPoint(point), Riding.DirectionToWorld(body.Frame, normal));

    /// <summary>
    /// A hit on something fixed (the ground, a rock, a landing foot slamming down): damage
    /// from the body's own mass, and a fast hit on the ground queues a real, capped crater. The point and the normal are in the space the
    /// body is in.
    /// </summary>
    public void ResolveImpact(Body body, Body other, Vector3 point, Vector3 normal, float closing, Surface surface) =>
        Judge(body, other, point, normal, closing, 0f, surface, other == null ? Crater(body, point, normal, closing, surface) : 0f);

    /// <summary>
    /// What a hit at <paramref name="closing"/> does beyond what the same hit did at <paramref name="judged"/>, the speed it was last judged at
    /// (0 for a new one). The body itself takes <paramref name="own"/> of its side of it.
    /// </summary>
    void Judge(Body body, Body other, Vector3 point, Vector3 normal, float closing, float judged, Surface surface, float crater, float own = 1f)
    {
        if (other != null && !_pairs.Add(Pair(body, other))) return;
        float mass = other != null ? Impacts.ReducedMass(body.Mass, MassOf(other)) : body.Mass;
        float More(BodyKind kind) => Impacts.Damage(mass, closing, Rules.Contacts, kind) - Impacts.Damage(mass, judged, Rules.Contacts, kind);
        float damage = own * More(body.Kind);
        (point, normal) = InWorld(body, point, normal);
        Hurt(body, damage, point, normal);
        if (other != null) Hurt(other, More(other.Kind), point, -normal);
        if (closing > Rules.Contacts.EventSpeed)
            Impact?.Invoke(new ImpactInfo(body, other, point, normal, closing, damage, other != null ? Surface.Body : surface, crater));
    }

    /// <summary>Queues the crater a hit on the ground cuts, and says how big it is (0: none).</summary>
    float Crater(Body body, Vector3 point, Vector3 normal, float closing, Surface surface)
    {
        if (surface != Surface.Ground || Terrain == null) return 0f;
        (point, normal) = InWorld(body, point, normal);
        if (normal.Y <= 0.5f) return 0f;
        float crater = Impacts.CraterRadius(body.Mass, closing, Rules.Craters);
        if (crater > 0f) _craters.Add((body, point + normal * crater * Rules.Craters.Lift, crater));
        return crater;
    }

    /// <summary>One crash of a loose body into one thing: however many ticks the engine takes over it, and whichever of its faces meet.</summary>
    sealed class Hit
    {
        public Body Body;

        /// <summary>Where the hardest blow struck, the way it pushed, and on what.</summary>
        public Vector3 Point, Normal;
        public Surface Surface;

        /// <summary>All the speed it has lost in it, m/s, a slide's friction too, and the fastest it came at the thing.</summary>
        public Vector3 Lost, Came;

        /// <summary>The way it was stopped: what the faces it met pushed back, friction left out, m/s.</summary>
        public Vector3 Stopped;

        /// <summary>The hardest single blow, and the speed it has been judged at so far, m/s.</summary>
        public float Hardest, Judged;

        /// <summary>How long it has been clear of the thing, and how long the crash has lasted, s.</summary>
        public float Clear, Age;

        /// <summary>How fast it still came on when it last touched the thing, m/s: a wreck whose corner crumples touches nothing for a while, and has not been stopped.</summary>
        public float On;

        /// <summary>
        /// The speed of the crash one way: that whose energy it took from the body, of what it came with. One that all but stops it is worth
        /// all it came with, whether the last of it goes in one more blow or in a second's rocking; what it loses beyond that, its own spin gave back to it.
        /// </summary>
        public float Along(Vector3 way)
        {
            float came = MathF.Max(Hardest, -Vector3.Dot(Came, way)), lost = Math.Clamp(Vector3.Dot(Lost, way), 0f, came);
            return MathF.Sqrt(lost * (2f * came - lost)); // (came² less the square of what is left)
        }
    }

    /// <summary>The hits that are over: each cuts its one crater, sized by the whole of it.</summary>
    void EndHits(float dt)
    {
        foreach (var (key, hit) in _hits)
        {
            hit.Age += dt;
            bool coming = hit.On > Rules.Contacts.EventSpeed;
            if ((hit.Clear += dt) > (coming ? Rules.Contacts.HitLongest : Rules.Contacts.HitSeconds) || !coming && hit.Age > Rules.Contacts.HitLongest) _over.Add(key);
        }
        foreach (var key in _over) End(key);
        _over.Clear();
    }

    void End((int, int) key)
    {
        if (_hits.Remove(key, out Hit hit)) Crater(hit.Body, hit.Point, hit.Normal, hit.Along(hit.Normal), hit.Surface);
    }

    /// <summary>Whether a loose body is in the middle of a crash: only then is what it touches asked each tick (<see cref="StillTouches"/>).</summary>
    public bool Crashing(Body body)
    {
        foreach (Hit hit in _hits.Values) if (hit.Body == body) return true;
        return false;
    }

    /// <summary>It has not left what it struck (null: the ground, or anything else fixed): the crash goes on, as when a wreck comes down on one end and the other follows.</summary>
    public void StillTouches(Body body, Body other)
    {
        if (!_hits.TryGetValue(other != null ? Pair(body, other) : (0, body.Id), out Hit hit) || hit.Body != body) return;
        hit.Clear = 0f;
        hit.On = MathF.Min(hit.On, -Vector3.Dot(body.InParentVelocity - (other == null || other == body.Frame ? Vector3.Zero : other.InParentVelocity), MathX.SafeNormalize(hit.Stopped, hit.Normal)));
    }

    /// <summary>The velocity the other thing meets a body with: a loose one's from before the engine's step, which its hit has already changed.</summary>
    static Vector3 Meets(Body other, Body body, Vector3 at) => other.Motion == Motion.Free && other != body.Frame ? other.InParentComing : Going(other, body, at);

    /// <summary>How fast a loose body's own point was going before the engine's step, its spin and all.</summary>
    static Vector3 ComingAt(Body b, Vector3 at) => b.InParentComing + Vector3.Cross(b.InParentTurning, at - b.InParentCenterOfMass);

    /// <summary>A face drags by friction less than it pushes back, so what it does to a body's speed lies within this of its own way: the cosine of 45 degrees.</summary>
    const float Explained = 0.7f;

    /// <summary>
    /// A free body's velocity changed by more than its forces explain: something stopped it (free bodies don't bounce).
    /// How much is known to the digit; which faces did it is not, since the engine names four of a wreck's many contacts. So all it loses to
    /// one thing is one crash, over however many ticks and faces, till it has been stopped and has left it (or has gone on too long to be one), judged along the way it was stopped (a slide's friction costs nothing) and
    /// at no more than the speed it came in at. Each tick deals what the crash has now come to beyond what it dealt before: judged each for
    /// itself, every tick would take the safe speed off again. Hits between two registered bodies count once.
    /// Two loose ones did to each other all that the speed between them changed by. What the other did not take up by moving went through it into
    /// what it lies on, so a wreck that comes down on a block it has just lost has struck the ground, as hard as with no block there.
    /// </summary>
    public void FreeBodyImpact(Body body, Vector3 unexplained, IReadOnlyList<Contact> contacts)
    {
        float change = unexplained.Length();
        if (contacts.Count == 0 || change <= Rules.Contacts.EventSpeed) return;
        // What stopped it faces the way it was stopped: a wreck's own broken piece touches its side as it lands, and stops nothing. Of those, what
        // pushed back hardest, as near as the engine says (nothing at all on the tick after a wreck's shape has changed), and a body before the ground.
        Contact main = contacts[0];
        (bool Faces, float Push, bool Body, float Own) most = (false, -1f, false, 0f);
        foreach (Contact c in contacts)
        {
            float push = 0f;
            foreach (Contact o in contacts) if (o.Other == c.Other) push += o.Push;
            var its = (Vector3.Dot(c.Normal, unexplained) >= Explained * change, push, c.Other != null, c.Push);
            if (its.CompareTo(most) > 0) (main, most) = (c, its);
        }
        Vector3 n = Vector3.Zero;
        foreach (Contact c in contacts) if (c.Other == main.Other) n += c.Normal;
        n = MathX.SafeNormalize(n, main.Normal);
        float closing = Vector3.Dot(unexplained, n);
        if (closing < Explained * change) (n, closing) = (unexplained / change, change); // no face named could have done that: one that wasn't did, the way it went
        if (main.Other is not { Motion: Motion.Free } loose || loose == body.Frame)
        {
            Crash(body, main, n, closing, unexplained);
            return;
        }
        float given = -Vector3.Dot(loose.InParentBlow, n), through = Math.Clamp(closing - given * loose.Mass / body.Mass, 0f, closing);
        float met = Vector3.Dot(ComingAt(loose, main.Point) - ComingAt(body, main.Point), n); // (two that fall together and touch have not struck each other, whatever stops one of them)
        Crash(body, main, n, MathF.Min(closing + given, met), unexplained - loose.InParentBlow, 1f - through / closing);
        Contact under = main with { Other = null, Surface = Surface.Ground }; // (where the engine names nothing else it touches that could have held the two)
        foreach (Contact c in contacts) if (c.Other is not { Motion: Motion.Free } && Vector3.Dot(c.Normal, n) >= Explained) under = c;
        Crash(body, under, n, through, unexplained * (through / closing));
    }

    /// <summary>One tick of a loose body's crash into one thing: <paramref name="closing"/> of <paramref name="lost"/> went along the face <paramref name="n"/>.</summary>
    void Crash(Body body, in Contact main, Vector3 n, float closing, Vector3 lost, float own = 1f)
    {
        if (closing <= Rules.Contacts.EventSpeed) return;
        if (main.Other == null && main.Surface == Surface.Ground && Vector3.Dot(n, UpOf(body)) > 0.6f) body.OnFloor = true;

        (int, int) key = main.Other != null ? Pair(body, main.Other) : (0, body.Id);
        if (main.Other != null && _pairs.Contains(key)) return; // already resolved from the other side this tick
        if (_hits.TryGetValue(key, out Hit hit) && hit.Clear > Rules.Contacts.HitSeconds && Vector3.Dot(n, MathX.SafeNormalize(hit.Stopped, n)) < Explained)
        {
            End(key); // clear of it, and then struck from another side: past a cliff's edge it clipped, and onto the ground below
            hit = null;
        }
        if (hit == null) _hits[key] = hit = new Hit { Body = body };
        else if (hit.Body != body) return; // the other side of a crash that is judged by the first
        Vector3 came = body.InParentComing - (main.Other != null ? Meets(main.Other, body, main.Point) : Vector3.Zero);
        if (came.LengthSquared() > hit.Came.LengthSquared()) hit.Came = came;
        hit.Lost += lost;
        hit.Stopped += closing * n;
        hit.Clear = 0f;
        if (closing > hit.Hardest) (hit.Hardest, hit.Point, hit.Normal, hit.Surface) = (closing, main.Point, n, main.Surface);
        Vector3 way = MathX.SafeNormalize(hit.Stopped, n);
        hit.On = -Vector3.Dot(came + lost, way);
        float speed = hit.Along(way);
        // What holds it takes the blow as well: a crate thrown at a bulkhead pushes the ship.
        if (main.Other != null && main.Other == body.Frame) Shove(body, main.Other, -n * (closing * Impacts.ReducedMass(body.Mass, MassOf(main.Other))));
        if (speed <= hit.Judged) return;
        Judge(body, main.Other, main.Point, n, speed, hit.Judged, main.Surface, 0f, own);
        hit.Judged = speed;
    }

    /// <summary>Applies damage in full: to the body's own count, or through its sink (a player's health).</summary>
    public float Hurt(Body body, float raw)
    {
        if (raw <= 0f) return 0f;
        float dealt = body.DamageSink?.Take(body, raw) ?? raw;
        body.Damage += dealt;
        return dealt;
    }

    /// <summary>The same, knowing where it struck: <paramref name="into"/> is the way into the body from the point (a contact's normal, for the body it points at).</summary>
    public float Hurt(Body body, float raw, Vector3 point, Vector3 into)
    {
        if (raw <= 0f) return 0f;
        float dealt = body.DamageSink is ILocatedDamageSink located ? located.TakeAt(body, raw, point, into) : body.DamageSink?.Take(body, raw) ?? raw;
        body.Damage += dealt;
        return dealt;
    }

    static (int, int) Pair(Body a, Body b) => a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);

    /// <summary>The mass a contact meets: a base is fixed to the planet, so hitting one is like hitting the ground; one fixed in another structure is that one's.</summary>
    static float MassOf(Body b) => Bearer(b) is var takes && takes.Motion == Motion.Fixed ? float.PositiveInfinity : takes.Mass;

    /// <summary>What takes a blow to a body: itself, or, nothing ever moving it in what holds it, that.</summary>
    static Body Bearer(Body b)
    {
        while (b.Motion == Motion.Fixed && b.Frame != null) b = b.Frame;
        return b;
    }

    // ---- Structures -------------------------------------------------------------------

    /// <summary>
    /// A section has broken off a structure. The wreck is the same rigid motion as the
    /// structure it came from (same origin, same velocity and spin), so every block keeps the
    /// velocity it had: total mass and momentum are unchanged at the moment of severing. It is in the space the structure is in.
    /// </summary>
    public Body Sever(Body parent, float parentMass, Vector3 parentCenterOfMass, BodySpec wreck)
    {
        wreck.Kind = BodyKind.Wreck;
        wreck.Motion = Motion.Free;
        wreck.Position = parent.InParentPosition;
        wreck.Rotation = parent.InParentRotation;
        wreck.Velocity = parent.InParentVelocity;
        wreck.AngularVelocity = parent.InParentAngularVelocity;
        wreck.Frame = parent.Frame;
        Body body = Register(wreck);
        parent.Mass = parentMass;
        parent.CenterOfMass = parentCenterOfMass;
        Severed?.Invoke(new SeverInfo(parent, body));
        return body;
    }

    /// <summary>A vessel with no hull points left loses power: from now on it is a free wreck the engine tumbles.</summary>
    public void MakeWreck(Body body)
    {
        if (body.Motion == Motion.Free) return;
        body.Kind = BodyKind.Wreck;
        body.Motion = Motion.Free;
        body.Controller = null;
        body.Asleep = false;
        // What stands on it is knocked awake, and stands on by its own legs if it can; what it can't hold any more is let go of.
        foreach (Body b in _bodies)
        {
            if (b.StandsOn != body || b.Kind == BodyKind.Player) continue;
            if (CanHold(body, b)) (b.Controller as VesselController)?.Wake(b);
            else
            {
                (b.Support, b.StandsOn) = (Support.None, null);
                (b.Controller as VesselController)?.HostGone(b, body, true);
            }
        }
        MotionChanged?.Invoke(body);
    }

    // ---- Events the controllers raise -------------------------------------------------

    internal void RaiseLanded(Body b) => Landed?.Invoke(b);
    internal void RaiseLiftedOff(Body b) => LiftedOff?.Invoke(b);
    internal void RaiseRescued(RescueInfo r) => Rescued?.Invoke(r);
}

/// <summary>A query that finds nothing: for pure tests with no ground.</summary>
public sealed class NoQuery : IWorldQuery
{
    public static readonly NoQuery Instance = new();

    public bool Ray(Vector3 from, Vector3 to, uint mask, Body exclude, out RayHit hit)
    {
        hit = default;
        return false;
    }
}
