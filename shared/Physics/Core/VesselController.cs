using System;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>Where a vessel is flying: the planet's gravity (for lift margin), whether it is in air, and how far over the crossing, m.</summary>
public readonly record struct FlightZone(float PlanetGravity, bool InAtmosphere, float Above = float.PositiveInfinity)
{
    /// <summary>What actually pulls: nothing above the atmosphere ceiling.</summary>
    public float Gravity => InAtmosphere ? PlanetGravity : 0f;
}

/// <summary>The few flight numbers the physics rules need from the handling model; and whether it has any power at all.</summary>
public readonly record struct VesselStats(bool IsHover, bool CanLiftOff, float RideHeight, string LiftWarning, bool Powered);

/// <summary>A vessel's motion going into and coming out of one tick of the flight model.</summary>
public struct FlightMotion
{
    /// <summary>Velocity of the vessel's origin past what holds it, m/s, in the axes it flies in (<see cref="LevelAxes"/>), as its rotation is.</summary>
    public Vector3 Velocity;
    public Quaternion Rotation;

    /// <summary>Ship-local spin, rad/s: x pitch, y yaw, z roll.</summary>
    public Vector3 LocalSpin;

    /// <summary>
    /// Landed and left there, until a pilot lifts off. A parked vessel that something knocks
    /// loose brakes back to a stop instead of the autopilot holding course: it must never sail
    /// away by itself.
    /// </summary>
    public bool Parked;

    /// <summary>Set by the rules: flight assist is off, so the thrusters hold nothing up; the water buoys it as it would anything.</summary>
    public bool Coasting;

    /// <summary>Set by the rules: nothing drives it, and it isn't to keep its way: it slows as anything adrift does (<see cref="PhysicsWorld.Slowed"/>).</summary>
    public bool Adrift;
}

/// <summary>
/// The flight rules, as the physics module sees them: implemented by whoever owns flight (in
/// the sandbox, a bridge to ship-handling's handling model). The rules say what velocity and
/// orientation the pilot's controls ask for this tick; physics turns the difference into a
/// thrust force on the one force path, so wind, gravity and thrust all add up the same way.
/// </summary>
public interface IFlightRules
{
    /// <summary>The numbers for this build here (air or space). Called every tick; cache inside.</summary>
    VesselStats Stats(Body body, FlightZone zone);

    /// <summary>One tick of the flight model: thrust, assist, boost, turning.</summary>
    void Step(Body body, ref FlightMotion motion, FlightZone zone, float dt);

    /// <summary>Someone is at the controls (false: the autopilot holds course).</summary>
    bool Seated { get; }

    /// <summary>The pilot is asking for thrust: wakes a landed vessel.</summary>
    bool AnyThrust { get; }

    /// <summary>The pilot is turning: wakes a vessel come to rest in no gravity (nothing to stand on: it turns where it floats).</summary>
    bool AnyTurn { get; }

    /// <summary>Hover Mode: hop this tick.</summary>
    bool Jump { get; }

    /// <summary>The vessel has landed: drop cruise and boost.</summary>
    void Halt();
}

/// <summary>
/// One vessel's body rules (ported from ship-handling's Vessel): it flies by the flight rules,
/// rides on hover engines, sets down on its gear or its hull, and stops simulating once landed (zero cost) until
/// thrust or a knock wakes it. A vessel with no hull points left loses power and becomes a free
/// wreck the engine tumbles. The world resolves its contacts with the same rules as everything.
/// </summary>
public sealed class VesselController : IBodyController, IContactListener, IForceReactor
{
    /// <summary>A landed vessel wakes when weather pushes it harder than this share of its weight (a tornado, not a breeze).</summary>
    public const float WeatherWakeShare = 0.3f;

    /// <summary>
    /// A vessel the weather pulls with more than this share of its weight is past what its thrusters can
    /// hold (<see cref="Body.Tossed"/>), for <see cref="TossSeconds"/> after the last such pull. A light
    /// craft can be; a hover tank or a capital ship, whose share of a tornado's pull is tiny, never is.
    /// A pilot at the controls takes it back <see cref="RecoverAfter"/> seconds after the last one.
    /// </summary>
    public const float TossShare = 0.5f, TossSeconds = 5f, RecoverAfter = 0.7f;

    /// <summary>
    /// The most angular acceleration a craft's gyros can put against a tumble, rad/s², and its hover
    /// plates' on top within their ride height of the ground (none higher: no ground under them).
    /// Past these the weather's turn wins, and it tips, rolls and flips.
    /// </summary>
    public const float GyroLevel = 1.2f, PlateLevel = 4f;

    /// <summary>The most a craft knocked off its landing falls to ground it sees under its keel, m: a tall tree's crown.</summary>
    public const float DropReach = 60f;

    public IFlightRules Flight { get; }
    public HoverController Hover { get; }
    public LandingGear Gear { get; }

    public VesselStats Stats { get; private set; }
    public FlightZone Zone { get; private set; }

    /// <summary>Ship-local spin, rad/s: x pitch, y yaw, z roll.</summary>
    public Vector3 LocalSpin;

    /// <summary>Landed and settled: not simulated at all until thrust wakes it.</summary>
    public bool Frozen { get; private set; }

    /// <summary>
    /// Held where it stands, keyed into the ground (it is landed and stays so): nothing wakes it, not thrust, an edit or a knock,
    /// so it never simulates until whoever holds it lets go (a lift-off that has cut it free).
    /// </summary>
    public bool Held;

    /// <summary>Landed and not flown off since (see <see cref="FlightMotion.Parked"/>).</summary>
    public bool Parked { get; private set; }
    public bool Settling => _settleLeft > 0f;

    /// <summary>Ticks this vessel actually simulated. Frozen ticks don't count.</summary>
    public long SimulatedTicks { get; private set; }

    /// <summary>Distance straight down to ground or water from the vessel's origin.</summary>
    public float GroundDistance { get; private set; } = float.PositiveInfinity;

    /// <summary>The last thing the console had to say ("too heavy to take off..."), and how long ago.</summary>
    public string ConsoleMessage { get; private set; }
    public float ConsoleMessageAge { get; private set; } = float.PositiveInfinity;

    float _idle, _settleLeft, _restFor, _tossedFor;

    /// <summary>The axes it flies in this tick.</summary>
    LevelAxes _level = new(Vector3.UnitY);

    // Settling, it still comes down onto the feet that hang (LandingGear.Short), then, settled lower than its legs hold it, up on them (LandingGear.Higher),
    // each until something is in its way: where it began to, this tick's height and how far it is to go of it (up over 0), how fast it goes up now, and
    // whether it has got up already since it came down. In the axes it flies in.
    bool _lowering, _rising, _rose;
    Vector3 _downAt;
    float _shiftFrom, _shiftBy, _riseSpeed;

    /// <summary>A settling craft comes down onto its last feet at most this fast, m/s, slowing as they near the ground; within <see cref="Flush"/>, m, they stand on it.</summary>
    public const float LowerSpeed = 0.8f, Flush = 0.02f;

    /// <summary>One that came to rest squatting on half-folded legs gets up on them at most this fast, m/s, gathering speed by so much, m/s²: what stands on it hardly feels it.</summary>
    public const float RiseSpeed = 0.35f, RiseEase = 0.5f;

    // What it stood on is gone (LoseFooting): until a pilot asks for thrust or it lands
    // again, its lift idles as it did landed, so it comes down onto whatever is left under it instead of hanging there.
    bool _footingGone;

    // It lies between these (Body.Between), or stands on them with a foot if they are loose, none of them need be under its middle: where on each (the world's own: in its parent's space), and where that is from
    // the craft itself since it lies still. One of them changed, broken, gone or moved from under it, it looks again whether they hold it.
    readonly System.Collections.Generic.List<(Body Of, Vector3 On, Vector3 Was)> _between = new();

    // Knocked awake while it stood on its gear: until a pilot asks for thrust or no foot of it touches, its legs hold it (<see cref="OnItsLegs"/>). And how it was turned, in the
    // world, where its feet stood on open ground: it comes to rest so again.
    bool _stood;
    Quaternion? _turned;

    // Where its hull last rested, on a floor or on another structure's (then in that one's own frame, as a deck may be moving):
    // still there, it still rests on it, though the assist holding a craft let go there presses it on nothing any more (no
    // contact is met without a move). As near as a foot of its gear counts as on (LandingGear.Touch): the assist catches it a few
    // centimetres off.
    (Body On, Vector3 At)? _rest;

    /// <summary>The structure its hull rests on, or null for a floor or nothing.</summary>
    public Body RestsOn => _rest?.On;

    // Placed down landed but not yet looked under: the first tick finds what it stands on. Told that what is under it has turned solid since (LookAgain), it looks once more.
    bool _lookForHost, _again;

    // Told that something by it changed (Changed): on its next tick it looks whether its feet still stand.
    bool _changed;

    /// <summary>
    /// It stands on another structure, attached to it by its gear, resting on it on its hull or docked to it, with nobody pushing the controls: it rides that one, out of the wind
    /// (<see cref="PhysicsWorld.IsSheltered"/>). Which one: <see cref="Body.StandsOn"/>.
    /// </summary>
    public bool Clamped { get; private set; }

    // Whose is what lies straight under its middle (GroundDistance).
    Body _below;

    public VesselController(IFlightRules flight, Vector3[] hoverEngines, GearLeg[] gear)
    {
        Flight = flight;
        if (hoverEngines is { Length: > 0 }) Hover = new HoverController(hoverEngines);
        if (gear is { Length: > 0 }) Gear = new LandingGear(gear);
    }

    // ---- Placing ----------------------------------------------------------------------

    /// <summary>Puts the vessel somewhere, at rest, flying. Damage is kept.</summary>
    public void Place(Body body, Vector3 position, float headingRadians)
    {
        body.InParentPosition = position;
        body.InParentRotation = MathX.Yaw(headingRadians);
        body.InParentVelocity = Vector3.Zero;
        body.InParentAngularVelocity = Vector3.Zero;
        (body.Support, body.StandsOn, body.Underfoot, body.OnFloor) = (Support.None, null, null, false); // (what bore it up is where it was)
        LocalSpin = Vector3.Zero;
        Frozen = false;
        body.Asleep = false;
        _settleLeft = 0f;
        _lowering = _rising = false;
        _idle = 0f;
        _lookForHost = _again = _changed = Clamped = false;
        _footingGone = false;
        (_stood, _turned) = (false, null);
        _rest = null;
        Parked = false;
        Hover?.Reset();
        Gear?.Reset(false);
    }

    /// <summary>
    /// Puts the vessel down landed: gear out, settled, not simulating. Put down on another structure's deck, it is that one's from its first tick.
    /// </summary>
    public void PlaceLanded(Body body, Vector3 position, float headingRadians)
    {
        Place(body, position, headingRadians);
        Gear?.Reset(true);
        Frozen = true;
        Parked = true;
        body.Asleep = true;
        _lookForHost = true;
    }

    /// <summary>Into a world out of another, or put back: what held it stayed there. Landed, it looks what is under it here.</summary>
    internal void Arrived() => (Clamped, _lookForHost, _again, _changed) = (false, Frozen, false, false);

    /// <summary>
    /// What is under it, or some of it, has turned solid since it came to rest (its ground streamed in, what it stands on was built): on its
    /// next tick it looks once more at what is under each foot, and its legs reach for that. It isn't woken, and doesn't move.
    /// </summary>
    public void LookAgain()
    {
        if (!Frozen || _lookForHost) return;
        _lookForHost = _again = true;
    }

    /// <summary>
    /// Docks the vessel to a host (any other structure) where it is now: it stops simulating,
    /// held by the host, riding it and out of the wind, until its pilot applies thrust.
    /// </summary>
    public void Dock(PhysicsWorld world, Body body, Body host)
    {
        if (!world.CanHold(host, body)) return;
        Riding.Move(body, host);
        (body.Support, body.StandsOn, Clamped) = (Support.On, host, true);
        body.InParentVelocity = Vector3.Zero;
        body.InParentAngularVelocity = Vector3.Zero;
        LocalSpin = Vector3.Zero;
        _settleLeft = 0f;
        _lowering = _rising = false;
        _idle = 0f;
        (_stood, _turned) = (false, null);
        Frozen = true;
        Parked = true;
        body.Asleep = true;
        Flight.Halt();
    }

    /// <summary>
    /// Something by it changed: its ground dug or blown out, a tree gone, a structure cut or built. On its feet, it looks at what is under each on its next tick, asleep till then, and is woken only
    /// if one of them stands no more; it comes down then onto what is left, power or no, somebody by or nobody. Lying on its hull it has no feet to ask: what changes round its middle wakes it.
    /// </summary>
    internal void Changed(Body body, Region region)
    {
        if (Held || Frozen && _lookForHost && !_again) return; // (it looks on its next tick anyway)
        if (Gear is { Attached: true }) _changed = true;
        else if ((Frozen || Settling) && region.Grow(ByItsMiddle) is var near && (near.Contains(body.WorldPosition) || near.Contains(body.WorldCenterOfMass) || LiesBy(body, region)))
        {
            bool lay = _rest != null;
            Wake(body);
            _footingGone |= lay;
        }
    }

    /// <summary>Whether it lies between things and touches one of them there.</summary>
    bool LiesBy(Body body, Region region)
    {
        if (_rest == null) return false;
        Region near = region.Grow(LandingGear.Touch);
        foreach (var (of, on, _) in _between)
            if (of?.Touches(near) ?? near.Contains(body.OutOfParent(on))) return true;
        return false;
    }

    /// <summary>Where a point of a thing is from the craft itself.</summary>
    static Vector3 From(Body body, Body of, Vector3 on) => body.FromWorld(of.WorldPoint(on));

    /// <summary>It lies still from now on: notes the loose things under its feet, and where all that is loose is from it.</summary>
    void LiesOn(Body body)
    {
        if (Gear is { Attached: true })
        {
            _between.Clear();
            for (int i = 0; i < Gear.FootBody.Length; i++)
                if (Gear.Touching(i) && Gear.FootBody[i] is { Motion: Motion.Free } on) _between.Add((on, on.FromWorld(body.OutOfParent(Gear.FootGround[i])), default));
        }
        for (int i = 0; i < _between.Count; i++)
            if (_between[i] is { Of: not null } l) _between[i] = l with { Was = From(body, l.Of, l.On) };
    }

    /// <summary>Something loose it lies on went, or broke: it looks at its feet, or, on its hull, comes down onto what is there now.</summary>
    void LooseGone(PhysicsWorld world, Body body)
    {
        if (Gear is { Attached: true }) _changed = true;
        else LoseFooting(world, body);
    }

    /// <summary>How near the middle of a craft lying on its hull a change wakes it, m.</summary>
    const float ByItsMiddle = 2f;

    /// <summary>The legs it stood on are gone (a pad shot off): with none left that stands, it comes down onto its hull.</summary>
    public void LegsLost(PhysicsWorld world, Body body)
    {
        Gear?.Probe(world, body, LandUnder(world), afresh: true);
        if (Gear is not { Attached: true }) LoseFooting(world, body);
    }

    /// <summary>What it stood on is gone: awake, its lift idle, it comes down, wherever anything pulls it down.</summary>
    void LoseFooting(PhysicsWorld world, Body body)
    {
        if (Held) return;
        Wake(body);
        _footingGone = world.GravityAt(body) != Vector3.Zero;
    }

    /// <summary>What its feet feel where the land isn't solid, nobody flying it. (A pilot at the controls has solid ground about them, or is one of the world's own on their way.)</summary>
    ILand LandUnder(PhysicsWorld world) => Flight.Seated && Flight.AnyThrust ? null : world.Land;

    /// <summary>
    /// Knocked loose by something (a ram, a gale): simulate again, without a lift-off.
    /// </summary>
    public void Wake(Body body)
    {
        if (Held) return;
        if ((Frozen || Settling) && Gear is { Attached: true })
        {
            _stood = true;
            if (Frozen) _turned = body.Frame == null && Gear is { OnFeet: true, StandingOn: null } ? body.InParentRotation : null;
        }
        Frozen = false;
        body.Asleep = false;
        _settleLeft = 0f;
        _lowering = _rising = false;
        _idle = 0f;
        _rest = null;
    }

    /// <summary>
    /// A structure it may stand on is there no more (out of the world, or broken up): on its feet, its hull or docked there, it
    /// stands on nothing now and comes down onto whatever is left under it.
    /// </summary>
    internal void HostGone(Body body, Body host, bool stood)
    {
        if (!stood && RestsOn != host && Gear?.StandingOn != host) return;
        Clamped = false;
        Wake(body);
        _rest = null; // (held where it is, it doesn't wake, and still lets go of it)
        _footingGone = !Held;
    }

    /// <summary>It leaves its world: what its hull rested on stays there, unless it goes along.</summary>
    internal void LeaveRest(System.Collections.Generic.List<Body> along = null)
    {
        if (_rest is var (on, _) && (on == null || along?.Contains(on) != true)) _rest = null;
    }

    /// <summary>It changed hands (<see cref="Riding.Move"/>): it turns on as it did in the world, by <paramref name="spin"/> more past what holds it now than past what held it, in its own frame.</summary>
    internal void Crossed(Vector3 spin)
    {
        LocalSpin += spin;
        _lowering = _rising = false;
    }

    public void Say(string message)
    {
        ConsoleMessage = message;
        ConsoleMessageAge = 0f;
    }

    // ---- Each tick --------------------------------------------------------------------

    public void Drive(PhysicsWorld world, Body body, float dt)
    {
        _level = new LevelAxes(world.UpOf(body));
        Zone = Where(world, body, dt);
        Stats = Flight.Stats(body, Zone);
        ConsoleMessageAge += dt;
        if (Frozen && _between.Count > 0 && _between.Exists(l => l.Of != null && (l.Of.In != world || Vector3.DistanceSquared(From(body, l.Of, l.On), l.Was) > LandingGear.Touch * LandingGear.Touch))) LooseGone(world, body);
        if (_changed)
        {
            _changed = false;
            if (Gear is { Attached: true } && !Gear.StillStands(world, body, LandUnder(world))) LoseFooting(world, body);
            else if (Frozen && Gear is { Attached: true }) LiesOn(body); // (what is loose under it may have moved, and may yet)
        }

        if ((Frozen || Settling) && !TryWake(world, body))
        {
            if (Settling) Settle(world, body, dt);
            if (_lookForHost)
            {
                Gear?.Probe(world, body, LandUnder(world), keep: _again, afresh: !_again);
                if (!_again || !Clamped) // (on a structure already, it stays there)
                {
                    Sound(world, body);
                    Feel(world, body, down: true);
                    world.Landing(body);
                }
                _lookForHost = _again = false;
            }
            body.Asleep = !_lowering && !_rising;
            return; // landed: no physics at all
        }
        body.Asleep = false;

        if (body.Broken)
        {
            world.MakeWreck(body); // no hull points left: no power, no assist, no autopilot
            return;
        }

        SimulatedTicks++;
        Sound(world, body);

        if (body.Tossed > 0f && Tossed(world, body, dt)) return;

        Vector3 v0 = _level.In(body.InParentVelocity);
        Quaternion before = _level.In(body.InParentRotation);
        var motion = new FlightMotion { Velocity = v0, Rotation = before, LocalSpin = LocalSpin, Parked = Parked };
        Flight.Step(body, ref motion, Zone, dt);
        LocalSpin = motion.LocalSpin;
        Vector3 v = motion.Adrift ? _level.In(world.Slowed(body, _level.Out(motion.Velocity), dt)) : motion.Velocity;
        Quaternion rotation = motion.Rotation;

        if (Hover != null)
        {
            bool canHover = Stats.CanLiftOff || Zone.Gravity <= 0f;
            Hover.Step(world, body, _level, ref v, ref rotation, Stats.RideHeight, canHover, Zone.Gravity, Flight.Seated && Flight.Jump, dt);
        }
        else if (Stats.IsHover) v.Y -= Zone.Gravity * dt; // Hover Mode with no plates fitted: nothing holds it up
        body.InParentRotation = _level.Out(rotation);
        body.InParentAngularVelocity = _level.Out(AngularVelocity(before, rotation, dt));
        Gear?.Step(world, body, dt, LandUnder(world));

        // The flight rules said what velocity they want; the engines make the force for it. The
        // world adds gravity, water and weather on top, so the thrust here cancels the weight it
        // holds up. In water a vessel that can hold itself up holds only what the water doesn't
        // (its buoyancy carries the rest), so it flies underwater as in air, slowed by the drag; one
        // that can't (no power, too heavy) has its engines flat out already, and sinks or floats by
        // its density.
        // Knocked off its footing with nobody asking for thrust: no lift, and no assist braking its fall, till it stands again.
        // Only onto ground it can see under it: none there (its collision not streamed, or being rebuilt) holds it as it is.
        if (Flight.Seated && Flight.AnyThrust) _footingGone = false;
        bool dropping = _footingGone && Hover == null && Gear is not { Attached: true } && !body.OnFloor
                        && GroundDistance < body.Shape.FeetBelowOrigin + DropReach;
        if (dropping) v.Y = v0.Y;
        Vector3 gravity = world.GravityAt(body);
        // Knocked where it stands, its legs answer: they carry it and grip what they stand on, its engines are not asked.
        if (Flight.Seated && Flight.AnyThrust || dropping || Zone.Gravity <= 0f || Gear is not { Attached: true }) (_stood, _turned) = (false, null);
        bool onLegs = _stood;
        if (onLegs) v = OnItsLegs(world, body, v0, v, dt);
        bool holding = onLegs || !dropping && !motion.Coasting && (Stats.CanLiftOff || Zone.Gravity <= 0f);
        Vector3 buoyed = holding ? world.BuoyancyOn(body) : Vector3.Zero;
        world.AddForce(body, body.Mass * (_level.Out((v - v0) / dt) - (dropping ? Vector3.Zero : gravity)) - buoyed, ForceKind.Thrust);
    }

    /// <summary>
    /// How far it is straight down to ground, a deck or water, and whose that is. Where the land isn't solid its own data is asked, for a craft with nothing holding it up (landed, thrown or coming
    /// down): one that flies there keeps to its way without.
    /// </summary>
    void Sound(PhysicsWorld world, Body body)
    {
        Vector3 at = body.InParentPosition, down = at - _level.Up * 5000f;
        bool met = world.Query.Ray(at, down, Layers.ProbeMask, body, out RayHit ground);
        GroundDistance = met ? Vector3.Dot(at - ground.Point, _level.Up) : float.PositiveInfinity;
        _below = ground.Body;
        if (!(Frozen || _footingGone || body.Tossed > 0f) || LandUnder(world) is not { } land || land.Solid(body.WorldPosition) || !land.Meets(body.WorldPosition, body.OutOfParent(down), out Vector3 lies)) return;
        float under = Vector3.Dot(at - body.IntoParent(lies), _level.Up);
        if (under < GroundDistance) (GroundDistance, _below) = (under, null);
    }

    /// <summary>
    /// What bears it up now that it has moved (<see cref="Body.Support"/>), for the one test of whose it is: what its gear is attached to, or its hull rests on; for a craft on its
    /// hover plates, what lies under its middle, whatever its hull touches. Off the deck of what holds it, it is over it for a hop yet.
    /// </summary>
    /// <param name="down">put down landed: what is right under it bears it, gear or no</param>
    void Feel(PhysicsWorld world, Body body, bool down = false)
    {
        float over = GroundDistance - body.Shape.FeetBelowOrigin;
        bool stands = Gear is { Attached: true } || _rest != null || body.Underfoot != null || body.OnFloor || down && over < LandingGear.Touch;
        Body on = Gear is { Attached: true } ? Gear.On(body.Frame) : _rest is var (r, _) ? r : body.Underfoot ?? (down ? _below : null);
        // (Its plates or its engines hold it up: what its hull touches bears it only where that is under its middle. A nose that brushed another craft's made it that one's, swung about by its every tilt.)
        bool flown = !down && Gear is not { Attached: true } && (Flight.Seated && Flight.AnyThrust || Hover != null && (Stats.CanLiftOff || Zone.Gravity <= 0f));
        if (stands && flown && world.HolderFor(on, body) != world.HolderFor(_below, body)) stands = false;
        if (!stands && Hover is { Grounded: true }) (stands, on) = (true, _below);
        Body holder = stands ? world.HolderFor(on, body) : null;
        Clamped = holder != null && (Gear is { Attached: true } || Hover is not { Grounded: true }) && !(Flight.Seated && Flight.AnyThrust);
        bool hop = !stands && body.Frame != null && over < world.Rules.Riding.Hop && world.HolderFor(_below, body) == body.Frame;
        (body.Support, body.StandsOn) = (stands ? Support.On : hop ? Support.Over : Support.None, holder);
    }

    /// <summary>
    /// Where it flies: what pulls on it, and whether anything does (in the air of a world, or under a core's own gravity: it falls and weighs there the same). Its height over the
    /// crossing is the world's, where this tick ends: a dive's cap is the crossing's by the time it gets there.
    /// </summary>
    static FlightZone Where(PhysicsWorld world, Body body, float dt)
    {
        Vector3 at = body.WorldPosition;
        float above = world.Zone.AboveCrossing(at + body.WorldVelocity * dt);
        if (body.Frame == null && body.Inside.Count == 0) return new FlightZone(world.Zone.Strength, world.Zone.InAtmosphere(at), above);
        float pull = world.GravityAt(body).Length();
        return new FlightZone(pull > 0f ? pull : world.Zone.Strength, pull > 0f, above);
    }

    /// <summary>
    /// The velocity its legs leave a craft that was landed and has been knocked awake (<paramref name="v0"/> with the knock in it, <paramref name="v"/>
    /// what its engines alone would make of it). It goes no lower than it stands: what presses it down goes into what is under it. Along the
    /// ground its feet grip by the load on them, its own weight and whatever presses on it, so a small knock ends at once and a hard one still
    /// shoves it, for as far as the grip takes to stop it. Pushed up, it rises as it would have. All against what it stands on, which may be moving, and in the axes it flies in.
    /// </summary>
    Vector3 OnItsLegs(PhysicsWorld world, Body body, Vector3 v0, Vector3 v, float dt)
    {
        Vector3 under = _level.In(PhysicsWorld.Going(Gear.StandingOn, body, body.InParentPosition));
        Vector3 off = v0 - under;
        float load = Zone.Gravity + MathF.Max(-off.Y, 0f) / dt;
        var along = new Vector3(off.X, 0f, off.Z);
        float speed = along.Length(), kept = MathF.Max(speed - world.Rules.Gear.Grip * load * dt, 0f);
        Vector3 left = under + (speed > 1e-6f ? along * (kept / speed) : Vector3.Zero);
        return new Vector3(left.X, off.Y > 0f ? v.Y : under.Y, left.Z);
    }

    public void AfterMove(PhysicsWorld world, Body body, float dt)
    {
        if (body.Asleep || body.Motion != Motion.Kinematic) return;
        // Coming down onto its last feet, or getting up on them, it went less than half as far as it was let, or was turned aside (a steep slope
        // under its hull is no floor, and holds it as well as one; a rock over it holds it down): there it stands.
        if (Settling)
        {
            Vector3 at = _level.In(body.InParentPosition);
            bool went = (at.Y - _shiftFrom) * MathF.Sign(_shiftBy) > 0.5f * MathF.Abs(_shiftBy) && MathF.Max(MathF.Abs(at.X - _downAt.X), MathF.Abs(at.Z - _downAt.Z)) < 0.02f;
            _lowering &= went;
            _rising &= went;
        }
        else CheckLanding(world, body, dt);
        Feel(world, body);
    }

    /// <summary>The registered body the vessel rests on: under its feet, or under its hull.</summary>
    Body RestingOn(Body body) => Gear?.StandingOn ?? body.Underfoot ?? RestsOn;

    /// <summary>
    /// Thrown by the weather: no thrust, no assist, no hover cushion holding it. It flies and turns as it
    /// was thrown (<see cref="React"/> spins it), falls under gravity and the wind, and its landings hurt
    /// by the closing speed like any other hit (face-on hard, glancing little). Where it comes to rest it
    /// lies as it landed, on its side or its roof if so, until a pilot lifts it off. A pilot at the
    /// controls takes it back once out of the strongest pull, if there is room. Returns false once back
    /// under its own power.
    /// </summary>
    bool Tossed(PhysicsWorld world, Body body, float dt)
    {
        _tossedFor += dt;
        (_stood, _turned) = (false, null);
        if (Flight.Seated && Flight.AnyThrust && body.Tossed <= TossSeconds - RecoverAfter && GroundDistance > 3f)
        {
            body.Tossed = 0f;
            _tossedFor = _restFor = 0f;
            return false; // the pilot has it again: the flight model rights and flies it from here
        }
        StrikeUnstreamedGround(world, body, dt);
        bool resting = body.InParentVelocity.Length() < 1.5f && (body.OnFloor || GroundDistance < body.Shape.FeetBelowOrigin + 1.5f);
        _restFor = resting ? _restFor + dt : 0f;
        if (_restFor > 0.6f || _tossedFor > 40f)
        {
            // Come to rest: it lies where and as it landed. Its engines stay off until a pilot asks.
            body.Tossed = 0f;
            _tossedFor = _restFor = 0f;
            Rest(world, body);
            return true;
        }
        body.Tossed = MathF.Max(body.Tossed - dt, resting ? 0f : 0.5f); // airborne or rolling, it stays the weather's
        Quaternion spun = Quaternion.Normalize(body.InParentRotation * MathX.AxisAngle(Vector3.UnitY, LocalSpin.Y * dt)
            * MathX.AxisAngle(Vector3.UnitX, LocalSpin.X * dt) * MathX.AxisAngle(Vector3.UnitZ, LocalSpin.Z * dt));
        body.InParentAngularVelocity = AngularVelocity(body.InParentRotation, spun, dt);
        body.InParentRotation = spun;
        Flight.Halt();
        return true;
    }

    /// <summary>
    /// What turns a tossed craft: the weather's push acts above its middle (the wind is stronger higher up,
    /// and lifts it unevenly), so it tips it; a vortex holding it turns it round with it. Against that its
    /// gyros, and its hover plates when the ground is within their reach, right it, each up to its limit.
    /// </summary>
    void Tumble(Body body, float dt)
    {
        Vector3 push = _level.In(body.PendingForceFrom(ForceKind.Weather));
        Quaternion stands = _level.In(body.InParentRotation);
        float h = MathF.Max(body.Shape.Height, 0.5f), r = MathF.Max(body.Shape.Radius, 0.5f);
        float inertia = 0.3f * body.Mass * (r * r + 0.25f * h * h);
        var flat = new Vector3(push.X, 0f, push.Z);
        // Shear tips it (the push acts above its middle); uneven lift across its width turns it end over end
        // about its own beam, whichever way the flow round it pushes; the vortex turns it round with it.
        Vector3 torque = Vector3.Cross(Vector3.UnitY * (0.35f * h), push) + MathX.Rotate(stands, Vector3.UnitX) * (push.Length() * r * 0.2f)
            + Vector3.UnitY * (flat.Length() * r * 0.3f);
        Vector3 spin = MathX.Rotate(stands, LocalSpin);
        Vector3 up = MathX.Up(stands);
        Vector3 axis = Vector3.Cross(up, Vector3.UnitY);
        float tilt = MathF.Atan2(axis.Length(), Vector3.Dot(up, Vector3.UnitY));
        axis = axis.LengthSquared() > 1e-8f ? Vector3.Normalize(axis) : Vector3.Zero;
        bool plates = Hover != null && GroundDistance < MathF.Max(Stats.RideHeight, 1f) * 1.5f;
        Vector3 level = MathX.LimitLength(axis * (3f * tilt) - spin * 1.5f, GyroLevel + (plates ? PlateLevel : 0f));
        // On the ground its turning stops against it: it rolls to rest rather than spinning in place.
        float drag = body.OnFloor || GroundDistance < body.Shape.FeetBelowOrigin + 0.5f ? 6f : 0.2f;
        spin = MathX.LimitLength((spin + (torque / inertia + level) * dt) * MathF.Exp(-drag * dt), 5f);
        LocalSpin = MathX.Unrotate(stands, spin);
    }

    /// <summary>
    /// A tossed hull far from anyone falls toward ground whose collision isn't streamed there (it is
    /// only round the player): where its keel would go into solid ground this tick, it strikes the
    /// ground there instead, by the one impact rule, and comes to rest on it.
    /// </summary>
    static void StrikeUnstreamedGround(PhysicsWorld world, Body body, float dt)
    {
        Vector3 v = body.InParentVelocity;
        if (v.Y >= 0f || body.Frame != null) return; // (what holds it has its walls there)
        float below = body.Shape.FeetBelowOrigin;
        Vector3 com = body.InParentCenterOfMass;
        Vector3 keel = new Vector3(com.X, body.InParentPosition.Y - below, com.Z) + v * dt; // under its middle, at its lowest
        float top = float.NegativeInfinity;
        foreach (IStuckField f in world.StuckFields)
            if (f.Applies(body)) top = MathF.Max(top, f.TopAt(body, keel.X, keel.Z));
        if (!float.IsFinite(top) || keel.Y > top) return;
        if (world.Query.Ray(body.InParentPosition, keel - Vector3.UnitY, Layers.ProbeMask, body, out _)) return; // streamed: the hull's own sweep meets it
        Strike(world, body, new Vector3(keel.X, top, keel.Z), new Vector3(body.InParentPosition.X + v.X * dt, top + below, body.InParentPosition.Z + v.Z * dt));
    }

    /// <summary>It comes down on ground whose collision isn't streamed: hit at a point by the one impact rule at the speed it falls, and stopped at a place there, most of its way along lost.</summary>
    public static void Strike(PhysicsWorld world, Body body, Vector3 point, Vector3 at)
    {
        Vector3 v = body.InParentVelocity;
        world.ResolveImpact(body, null, point, Vector3.UnitY, -v.Y, Surface.Ground);
        body.InParentPosition = at;
        body.InParentVelocity = new Vector3(v.X * 0.3f, 0f, v.Z * 0.3f);
    }

    /// <summary>
    /// This tick's impulse, N·s, and its turn about the centre of mass, N·m·s (world): the one way a recoil, a hit or a blast reaches
    /// a flown vessel (owner, 2 Dec). It is real, never cancelled or damped: the velocity and spin it leaves are what the flight
    /// model's thrusters and gyros work off by their own limits from the next tick, as against anything, so a ship with thrust and
    /// gyros to spare holds its line and heading and one at its margin is driven back and turned. Flight: pushed, and turned by
    /// how its mass is spread (<see cref="Body.Inertia"/>). Hover: its plates hold it level, so the push lies flat along the ground
    /// and nothing turns it. A base is fixed and never gets here.
    /// </summary>
    public void Take(Body body, ref Vector3 impulse, Vector3 turn)
    {
        if (Stats.IsHover)
        {
            impulse -= _level.Up * Vector3.Dot(impulse, _level.Up);
            return;
        }
        Vector3 local = MathX.Unrotate(body.InParentRotation, turn), inertia = body.Inertia;
        LocalSpin += new Vector3(inertia.X > 0f ? local.X / inertia.X : 0f, inertia.Y > 0f ? local.Y / inertia.Y : 0f, inertia.Z > 0f ? local.Z / inertia.Z : 0f);
    }

    /// <summary>Nothing is silently immune to weather: a landed ship a tornado pulls hard enough is knocked loose.</summary>
    public void React(PhysicsWorld world, Body body, float dt)
    {
        if (body.Tossed > 0f && !Frozen) Tumble(body, dt);
        if (!Frozen && !Settling) return;
        float weight = body.Mass * Zone.PlanetGravity;
        if (body.PendingForceFrom(ForceKind.Weather).Length() > WeatherWakeShare * weight) Wake(body);
    }

    public void OnContact(PhysicsWorld world, Body body, in Contact contact, float closingSpeed)
    {
        if (Hover != null && contact.Other == null && closingSpeed > 0f)
            body.InParentRotation = _level.Out(HoverController.Kick(_level.In(body.InParentRotation), _level.In(contact.Normal), closingSpeed));
    }

    /// <summary>The spin that turns one orientation into the next over a tick, in the axes they are in.</summary>
    static Vector3 AngularVelocity(Quaternion from, Quaternion to, float dt)
    {
        Quaternion delta = Quaternion.Normalize(to * Quaternion.Conjugate(from));
        if (delta.W < 0f) delta = -delta;
        float sinHalf = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z);
        if (sinHalf < 1e-8f) return Vector3.Zero;
        float angle = 2f * MathF.Atan2(sinHalf, delta.W);
        return new Vector3(delta.X, delta.Y, delta.Z) / sinHalf * (angle / dt);
    }

    // ---- Landing ----------------------------------------------------------------------

    /// <summary>Lies landed where and as it is now, not simulated, until a pilot lifts it off or something knocks it loose.</summary>
    public void Rest(PhysicsWorld world, Body body)
    {
        body.InParentVelocity = Vector3.Zero;
        body.InParentAngularVelocity = Vector3.Zero;
        LocalSpin = Vector3.Zero;
        _settleLeft = _idle = 0f;
        _footingGone = false;
        Frozen = true;
        Parked = true;
        body.Asleep = true;
        Flight.Halt();
        world.RaiseLanded(body);
    }

    void CheckLanding(PhysicsWorld world, Body body, float dt)
    {
        if (body.Tossed > 0f) return; // it comes to rest as it lies (Tossed), not settled level on its gear
        PhysicsRules.GearData t = world.Rules.Gear;
        bool idle = !Flight.Seated || !Flight.AnyThrust;
        _idle = idle ? _idle + dt : 0f;

        bool tooHeavy = !Stats.CanLiftOff && Zone.Gravity > 0f;
        // Attached by its gear, or resting on its hull: nothing floats. A craft riding working hover
        // plates never sets down on its hull: they hold it off whatever it touches.
        Body deckUnder = world.CanHold(body.Underfoot, body) ? body.Underfoot : null;
        if (body.OnFloor || deckUnder != null)
        {
            _rest = (deckUnder, deckUnder?.FromWorld(body.WorldPosition) ?? body.WorldPosition);
            _between.Clear();
            body.Between?.ForEach(l => _between.Add((l.Of, l.Of?.FromWorld(body.OutOfParent(l.At)) ?? l.At, default)));
        }
        else if (_rest is var (on, at) && Vector3.DistanceSquared(on?.WorldPoint(at) ?? at, body.WorldPosition) > LandingGear.Touch * LandingGear.Touch) _rest = null;
        bool onGround = Gear is { Attached: true } || _rest != null && (Hover == null || tooHeavy);
        // Slow against whatever it is standing on: a deck can be moving.
        Vector3 under = PhysicsWorld.Going(RestingOn(body), body, body.InParentPosition);
        bool slow = (body.InParentVelocity - under).Length() < t.LandSpeed;
        if (onGround && slow && (tooHeavy || _idle >= t.IdleBeforeLanding))
        {
            _settleLeft = t.SettleTime;
            _lowering = Gear is { Attached: true, StandingOn: null }; // (a deck is level, and may be moving)
            _rose = false;
            _downAt = _level.In(body.InParentPosition);
            Flight.Halt();
        }
    }

    /// <summary>
    /// How it is turned where it comes to rest: level, its legs taking up the ground under it. Or, knocked awake where it stood on its feet on the ground, as it stood there, set down turned to
    /// a slope its legs can't take up level.
    /// </summary>
    Quaternion RestsAt(Body body) => Turned(body) ?? _level.Out(MathX.Level(_level.In(body.InParentRotation)));

    /// <summary>How its feet stood on open ground, in the world, when it was knocked awake; null: it comes to rest level.</summary>
    public Quaternion? Turned(Body body) => body.Frame == null ? _turned : null;

    /// <summary>It takes over from another set of legs in mid-move, or awake where it stood.</summary>
    public void CarryOn(VesselController from) => (LocalSpin, _stood, _turned) = (from.LocalSpin, from._stood, from._turned);

    /// <summary>
    /// Comes to rest where it is, then stops simulating. It rights itself (<see cref="RestsAt"/>) as it settles, on its
    /// gear or its hull, and comes down till every foot that can stands on its own ground (<see cref="LandingGear.Short"/>): a craft that came down nose first stands on its feet again, so its lift
    /// thrust points up when its pilot next takes off, not into the ground ahead (it never gets
    /// stuck there). Each telescoping leg reaches its own ground, so it needs no tilt to stand on
    /// uneven ground. Turned unswept, it is pushed clear of the ground as it lies (the binding's
    /// clear-out). A craft the weather threw lies as it landed instead (<see cref="Tossed"/>).
    ///
    /// <para>One that came down hard squats on its hull, its legs folded under it, or not all the way out yet: they come out, and once it has
    /// settled they lift it as far as they reach, slowly (<see cref="GetsUp"/>).</para>
    /// </summary>
    void Settle(PhysicsWorld world, Body body, float dt)
    {
        body.InParentVelocity = Vector3.Zero;
        body.InParentAngularVelocity = Vector3.Zero;
        LocalSpin = Vector3.Zero;
        body.InParentRotation = Quaternion.Normalize(Quaternion.Slerp(body.InParentRotation, RestsAt(body), 1f - MathF.Exp(-10f * dt)));
        if (Gear is { Moving: true })
        {
            Gear.Step(world, body, dt, LandUnder(world)); // (it came down before its legs were all the way out)
            if (!Gear.Moving) _lowering = Gear is { Attached: true, StandingOn: null };
        }
        if (_lowering)
        {
            Gear.Probe(world, body, LandUnder(world));
            float left = Gear.Short;
            _lowering = left > Flush;
            if (_lowering) Shift(world, body, -MathF.Min(MathF.Min(LowerSpeed, MathF.Max(4f * left, 0.05f)), left / dt), dt);
        }
        else if (_rising) GetUp(world, body, dt);
        _settleLeft = MathF.Max(_settleLeft - dt, _lowering || _rising || Gear is { Moving: true } ? dt : 0f); // (still settling while it comes down or gets up)
        if (_settleLeft > 0f) return;
        if (GetsUp(world, body))
        {
            (_rose, _riseSpeed) = (true, 0f);
            _downAt = _level.In(body.InParentPosition);
            _settleLeft = dt;
            GetUp(world, body, dt);
            return;
        }
        _footingGone = false;
        (_stood, _turned) = (false, null);
        Frozen = true;
        Parked = true;
        LiesOn(body);
        world.RaiseLanded(body);
    }

    /// <summary>Moves it straight up or down at this speed for a tick, m/s: what the world adds on top (gravity, buoyancy) is held.</summary>
    void Shift(PhysicsWorld world, Body body, float speed, float dt)
    {
        (_shiftFrom, _shiftBy) = (_level.In(body.InParentPosition).Y, speed * dt);
        world.AddForce(body, body.Mass * (_level.Up * (speed / dt) - world.GravityAt(body)) - world.BuoyancyOn(body), ForceKind.Thrust);
    }

    /// <summary>A tick of getting up on its legs, till the least folded of them is out: gathering speed, and easing off as they near it.</summary>
    void GetUp(PhysicsWorld world, Body body, float dt)
    {
        Gear.Probe(world, body, LandUnder(world));
        float left = Gear.Higher;
        _rising = left > Flush && Stats.Powered;
        _riseSpeed = MathF.Max(MathF.Min(MathF.Min(_riseSpeed + RiseEase * dt, RiseSpeed), 2f * left), 0.05f);
        if (_rising) Shift(world, body, MathF.Min(_riseSpeed, left / dt), dt);
    }

    /// <summary>
    /// Settled, it squats: its legs, every foot of them that can on its own ground, reach further than they stand. Its gear lifts it then, once
    /// each time it comes down: with power, and nothing holding it down. What is in its way stops it (<see cref="AfterMove"/>). Not one on a deck
    /// that may be moving: it goes as the deck does.
    /// </summary>
    bool GetsUp(PhysicsWorld world, Body body)
    {
        if (Gear == null) return false;
        Gear.Probe(world, body, LandUnder(world)); // where it settled, whether or not it gets up: its legs are out as far as its ground
        return !_rose && !Held && Stats.Powered && Gear.Attached && Gear.StandingOn is null or { Motion: Motion.Fixed } && Gear.Higher > Flush;
    }

    /// <summary>
    /// A landed vessel wakes when its pilot applies thrust, unless it is too heavy to fly: then
    /// the console says why and it stays put.
    /// </summary>
    bool TryWake(PhysicsWorld world, Body body)
    {
        if (Held) return false;
        // In no gravity a turn wakes it too: a Skiff come to rest at a warp's arrival could not turn till it thrust.
        if (!Flight.Seated || !(Flight.AnyThrust || Flight.AnyTurn && Zone.Gravity <= 0f)) return false;
        if (!Stats.CanLiftOff && Zone.Gravity > 0f)
        {
            if (ConsoleMessageAge > 2f) Say(Stats.LiftWarning);
            return false;
        }
        bool wasLanded = Frozen;
        Wake(body);
        Parked = Clamped = false; // lifting off what it stands on: from here on the wind reaches it
        if (wasLanded) world.RaiseLiftedOff(body);
        return true;
    }
}
