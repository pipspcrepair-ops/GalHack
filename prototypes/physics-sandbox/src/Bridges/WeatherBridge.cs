using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Weather;
using Weather.Forces;
using Weather.Model;
using GVector3 = Godot.Vector3;
using N = System.Numerics;

namespace PhysicsSandbox.Bridges;

/// <summary>
/// The bridge between the weather prototype and the shared physics module. Each tick it reads
/// the weather at its clock and steps its hazards round the world's interest points, copies its tornadoes into weather's force module (via
/// weather's own Glue), and lets the force module push every tracked body, its pushes landing
/// on the one force path as <see cref="ForceKind.Weather"/>.
///
/// Riders on an outer hull live in their ship's cabin world, and the weather reaches them there:
/// the wind acts against their velocity relative to the hull, not the ship's airspeed (they ride
/// in its frame, so a ship can fly with someone on its roof), and its push is turned into the
/// ship's frame before it joins the one force path. A tornado still lifts them off a parked ship.
/// Above the atmosphere nobody feels any weather. Who is sheltered from it (riders inside an
/// interior, bases, vessels parked on a base or a capital ship) is the shared module's one rule,
/// <see cref="PhysicsWorld.IsSheltered"/>; this bridge asks it, and the world enforces it.
/// </summary>
public sealed class WeatherBridge : IForceProvider
{
    /// <summary>The vessel rules' own limits on what its thrusters hold against the weather (<see cref="VesselController.TossShare"/>).</summary>
    public const float TossShare = VesselController.TossShare, TossSeconds = VesselController.TossSeconds;

    public WeatherSim Sim { get; }
    public ForceModule Forces { get; } = new();

    /// <summary>Where hazards happen: round each of the world's interest points, filled in each step in a fixed order (ARCHITECTURE.md 8).</summary>
    public System.Action<List<(ulong Key, N.Vector3 At)>> Points = static _ => { };

    readonly List<(ulong Key, N.Vector3 At)> _points = new();
    readonly List<HazardPoint> _at = new();

    /// <summary>The clock the weather is read at, s: the galaxy clock in the game (ARCHITECTURE.md 8). Null: the weather's own, a tick on each step.</summary>
    public System.Func<double> Clock;

    /// <summary>Weather off: no wind, no tornadoes (the force module still steps).</summary>
    public bool Calm;

    /// <summary>The game's own shelter (a hole deep enough, a place's roof): no wind or tornado reaches such a body.</summary>
    public System.Func<Body, bool> Shelter;

    readonly Dictionary<Body, Pushed> _tracked = new();
    PhysicsWorld _world;

    public WeatherBridge(WeatherSim sim)
    {
        Sim = sim;
        Forces.Wind = p => Calm ? GVector3.Zero : Sim.WindAt(p);
    }

    public void Track(Body body)
    {
        if (_tracked.ContainsKey(body)) return;
        var pushed = new Pushed(this, body);
        _tracked[body] = pushed;
        Forces.Register(pushed);
    }

    public void Untrack(Body body)
    {
        if (_tracked.Remove(body, out Pushed p)) Forces.Unregister(p);
    }

    /// <summary>Whether the weather pushes a body (tests).</summary>
    public bool Tracks(Body body) => _tracked.ContainsKey(body);

    public void ApplyForces(PhysicsWorld world, float dt)
    {
        _world = world;
        _points.Clear();
        Points(_points);
        _at.Clear();
        foreach (var (key, p) in _points) _at.Add(new HazardPoint(key, new GVector3(p.X, p.Y, p.Z)));
        Sim.Step(dt, Clock?.Invoke() ?? Sim.Time + dt, _at);
        Glue.Sync(Sim, Forces);
        if (Calm) Forces.Vortices.Clear();
        Forces.Step(dt);
    }

    public VortexPhase PhaseOf(Body body) => _tracked.TryGetValue(body, out Pushed p) ? Forces.PhaseOf(p) : VortexPhase.Free;

    /// <summary>A shared body, as weather's force module sees it.</summary>
    sealed class Pushed : IForceBody
    {
        readonly WeatherBridge _bridge;
        readonly Body _body;

        public Pushed(WeatherBridge bridge, Body body)
        {
            _bridge = bridge;
            _body = body;
        }

        public float Mass => _body.Mass;

        /// <summary>
        /// No air reaches a sheltered body (the shared module's one rule: a base, a vessel landed on
        /// another structure, a rider inside an interior), and there is none above the atmosphere.
        /// </summary>
        public float DragArea => Sheltered || InSpace ? 0f : _body.WindArea();

        bool Sheltered => (_bridge._world?.IsSheltered(_body) ?? false) || InShelter;
        bool InShelter => _bridge.Shelter?.Invoke(_body) ?? false;
        bool InSpace => _bridge._world != null && !_bridge._world.Zone.InAtmosphere(_body.WorldPosition);

        public GVector3 Position
        {
            get
            {
                // The force module wants the middle of the body: players register at their feet, a piece of a wreck where the middle of its ship was.
                N.Vector3 p = _body.WorldCenterOfMass + _body.WorldUp * (_body.Kind == BodyKind.Player ? 0.9f : 0f);
                return new GVector3(p.X, p.Y, p.Z);
            }
        }

        /// <summary>
        /// The velocity the air acts against. Riders on a hull: relative to the hull. Flown
        /// vessels: none, unless a tornado has hold of them. Their handling model's top speed
        /// already is their air resistance, so still air must not slow them (the four numbers stay
        /// true); they feel the wind's own push, ½ρ·CdA·|w|·w, and a tornado's full grip. It is its middle's: where a spinning piece of a wreck
        /// has its origin, tens of metres off, goes round it faster than anything flies.
        /// </summary>
        public GVector3 Velocity
        {
            get
            {
                if (_body.Kind == BodyKind.Vessel && _body.Motion == GalHack.Physics.Motion.Kinematic
                    && _bridge.Forces.PhaseOf(this) != VortexPhase.Caught && _body.Tossed <= 0f)
                    return GVector3.Zero;
                return Riding.DirectionToWorld(_body.Frame, Middle).ToGodot();
            }
        }

        /// <summary>How its middle goes, in the space it is in.</summary>
        N.Vector3 Middle => _body.InParentPointVelocity(_body.InParentCenterOfMass);

        // The world itself drops weather on sheltered bodies, tornado pulls and flings included.
        public void ApplyForce(GVector3 force)
        {
            if (InShelter || _bridge._world == null) return;
            if (HeldByFriction(force)) return;
            // A vessel the weather (a tornado's grip, a hurricane's gust) pulls harder than its thrusters can hold is at its mercy until it has come down.
            if (_body.Kind == BodyKind.Vessel && !_bridge._world.IsSheltered(_body)
                && force.Length() > TossShare * _body.Mass * _bridge._world.Zone.Strength)
                _body.Tossed = TossSeconds;
            _bridge._world.AddForce(_body, IntoFrame(force), ForceKind.Weather);
        }

        /// <summary>
        /// A free body lying still on the ground is moved by wind only if the push beats the friction holding it: μ·m·g
        /// (its mass and the ground's grip against its drag area and the wind). Below that the gust does nothing at all, and
        /// does not wake it. In water, in a tornado's grip or once moving it is pushed in full.
        /// </summary>
        bool HeldByFriction(GVector3 force)
        {
            if (_body.Motion != GalHack.Physics.Motion.Free || _body.Water.InWater) return false;
            if (_bridge.Forces.PhaseOf(this) == VortexPhase.Caught) return false;
            bool still = _body.Asleep || (Middle.Length() < 0.1f && _body.InParentAngularVelocity.Length() < 0.2f);
            if (!still) return false;
            float weight = _body.Mass * _bridge._world.GravityAt(_body).Length();
            return force.Length() < FreeBinding.Friction * weight;
        }

        public void ApplyImpulse(GVector3 impulse)
        {
            if (InShelter || _bridge._world == null) return;
            if (_body.Kind == BodyKind.Vessel && _body.Tossed > 0f) _body.Tossed = TossSeconds; // flung: the fall that follows is the tornado's too
            _bridge._world.AddImpulse(_body, IntoFrame(impulse), ForceKind.Weather);
        }

        /// <summary>A world push in the axes the body integrates in (its ship's, out on a hull).</summary>
        N.Vector3 IntoFrame(GVector3 v) => _body.Frame == null ? v.ToNumerics() : Riding.DirectionToLocal(_body.Frame, v.ToNumerics());
    }
}

/// <summary>
/// A player's health as the physics module's damage sink: every impact hits it in full
/// (weather's <see cref="Health.Hit"/>), a tornado's fling or not. Nothing ever lowers damage.
/// </summary>
public sealed class HealthSink : IDamageSink
{
    public readonly Health Health;

    public HealthSink(Health health) => Health = health;

    public float Take(Body body, float raw) => Health.Hit(raw);
}
