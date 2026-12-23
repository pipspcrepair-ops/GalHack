using GalHack.Physics;
using GalHack.Physics.Engine;
using ShipHandling.Handling;
using N = System.Numerics;
using PhysicsFlightZone = GalHack.Physics.FlightZone;

namespace PhysicsSandbox.Bridges;

/// <summary>
/// The bridge between ship-handling's handling model and the shared physics module: the
/// physics world asks for the flight rules' wanted motion each tick, and this runs
/// <see cref="FlightModel.Step"/> on it, unchanged. Boost and cruise live in the handling
/// model's own flight state between ticks; velocity, orientation and spin come from the body.
/// </summary>
public sealed class HandlingFlight : IFlightRules
{
    public readonly Tunables Tunables;
    public readonly IVesselStructure Structure;

    /// <summary>A Base-mode structure flown as a hull: nobody flies a falling base, so unmanned it never holds a course (the slice's rule).</summary>
    public bool Base;

    /// <summary>The pilot's controls, set every tick by whoever flies it.</summary>
    public PilotInput Input = PilotInput.Autopilot;

    /// <summary>The handling model's own state (boost, cruise). Velocity and orientation are copied in each tick.</summary>
    public FlightState State = FlightState.At(Godot.Basis.Identity);

    /// <summary>What the build can do with all the power it asks for: the console's numbers.</summary>
    public HandlingStats Stats { get; private set; }

    /// <summary>
    /// The shares of the power asked for that it gets, set each tick by whoever holds its power (1: all of it): what holds it up,
    /// which is paid first, and what pushes and turns it. Short, each shrinks with its own; with neither the ship is dead: no
    /// thrust, no assist, and it falls.
    /// </summary>
    public float LiftPower = 1f, Power = 1f;

    /// <summary>
    /// Last tick, the share of each direction's thrust asked for (handling's <see cref="Direction"/> order), the part of it that
    /// carries its weight, the share of its hover plates' lift in use, and of the gyros' turn: what they draw power by. What is
    /// asked, never what a ship short of power got: measured off that, its draw would fall as it is starved and climb again as it is fed.
    /// </summary>
    public readonly float[] Throttle = new float[6], Lifting = new float[6];
    public float Hovering { get; private set; }
    public float Turning { get; private set; }

    /// <summary>Its cap where it is now, m/s (<see cref="HandlingStats.TopAt"/>): what the console shows.</summary>
    public float Top { get; private set; }

    /// <summary>What it flies on now: <see cref="Stats"/> at the power it gets.</summary>
    HandlingStats _live;

    int _revision = -1;
    bool _inAir;
    float _carried, _gravity, _livePower = -1f, _liveLift = -1f;

    bool Dead => _livePower <= 0f && _liveLift <= 0f;

    /// <summary>With no power and no pull on it, it keeps its way for good; else it slows gradually to a stop. Set every tick by whoever knows who is aboard.</summary>
    public bool Drifts;

    public HandlingFlight(IVesselStructure structure, Tunables tunables)
    {
        Structure = structure;
        Tunables = tunables;
    }

    public static FlightConditions Conditions(PhysicsFlightZone zone) => new(zone.PlanetGravity, zone.InAtmosphere, zone.Above);

    VesselStats IFlightRules.Stats(Body body, PhysicsFlightZone zone)
    {
        // Craft parked on it count in its mass: its thrust has to cover the total.
        float carried = Units.Tonnes(body.Carried);
        if (Stats == null || _revision != Structure.Revision || _inAir != zone.InAtmosphere || _carried != carried || _gravity != zone.PlanetGravity)
        {
            Stats = HandlingModel.Compute(Structure, Conditions(zone), Tunables, carried);
            _revision = Structure.Revision;
            _inAir = zone.InAtmosphere;
            _carried = carried;
            _gravity = zone.PlanetGravity; // its lift is against this world's pull: a craft taken to a heavier one is weighed again
            _livePower = -1f;
        }
        // Power in steps of a twentieth, so a brownout doesn't recompute the numbers every tick.
        static float Step(float power) => power >= 1f ? 1f : power <= 0f ? 0f : Godot.Mathf.Max(0.05f, Godot.Mathf.Round(power * 20f) / 20f);
        float power = Step(Power), lift = Step(LiftPower);
        if (power != _livePower || lift != _liveLift)
        {
            (_livePower, _liveLift) = (power, lift);
            _live = power >= 1f && lift >= 1f ? Stats : HandlingModel.Compute(Structure, Conditions(zone), Tunables, carried, power, lift);
        }
        Top = _live.TopAt(Conditions(zone));
        // Short of power, the console says so, not that it is too heavy.
        string warning = _live.CanLiftOff ? null : !Stats.CanLiftOff ? Stats.LiftWarning : Dead ? "NO POWER" : "LOW POWER";
        return new VesselStats(_live.IsHover, _live.CanLiftOff, _live.RideHeight, warning);
    }

    /// <summary>
    /// Whether its engines lift it this tick with these hands on the controls: the flight model's own step, from rest, under the
    /// world's gravity and its live power, rises (its upward thrust beats its weight; in Hover, its plates' lift does). A hull held keyed into the ground strains
    /// against it this way, unmoved; nothing here moves it.
    /// </summary>
    public bool Lifts(Body body, PhysicsFlightZone zone, PilotInput input, float dt)
    {
        ((IFlightRules)this).Stats(body, zone);
        if (Dead) return false;
        if (_live.IsHover) return _live.CanLiftOff; // its plates hold it up at their ride height, past its weight
        FlightState s = State;
        s.Velocity = Godot.Vector3.Zero;
        s.AngularVelocity = Godot.Vector3.Zero;
        s.Orientation = body.InParentRotation.ToBasis();
        s.Cruise = false;
        FlightModel.Step(ref s, input, _live, Conditions(zone), Tunables, dt);
        return s.Velocity.Y > 0f;
    }

    /// <summary>Below this speed an unmanned vessel holds station instead of holding course, m/s.</summary>
    public const float ParkingSpeed = 2f;

    public void Step(Body body, ref FlightMotion motion, PhysicsFlightZone zone, float dt)
    {
        State.Velocity = motion.Velocity.ToGodot();
        State.Orientation = motion.Rotation.ToBasis();
        State.AngularVelocity = motion.LocalSpin.ToGodot();

        // The autopilot holds course, which is right for a ship flying on while its pilot walks
        // about. A parked vessel, though, or one nearly stopped, must not drift off: holding
        // "course" would let the wind blow a parked rover away at wind speed, or a rammed ship sail
        // off at the speed it was knocked to. With nobody at the controls it holds station instead,
        // braking like a pilot who has let go of the stick. A base always does: one dropped onto a slope
        // held "course" down it at the speed it landed with, forever.
        PilotInput input = Input;
        if (!input.Seated && (Base || motion.Parked || motion.Velocity.Length() < ParkingSpeed)) input = PilotInput.Station;
        if (Dead)
        {
            // Dead: nothing pushes, brakes, holds or turns. It falls (hover plates let it down themselves), holding its attitude; with
            // no pull on it, it drifts on (Drifts) or slows gradually to a stop, so nothing drifts off for good (owner, 4 Dec).
            Rest();
            State.ThrustLocal = Godot.Vector3.Zero;
            motion.Coasting = true;
            float speed = Drifts ? 0f : motion.Velocity.Length();
            if (zone.Gravity <= 0f && speed > 0f) motion.Velocity *= System.MathF.Max(0f, 1f - Tunables.Assist.DeadBrake * dt / speed);
            else if (!Stats.IsHover) motion.Velocity -= N.Vector3.UnitY * (zone.Gravity * dt);
            motion.LocalSpin = N.Vector3.Zero;
            return;
        }
        FlightState asked = State;
        FlightModel.Step(ref State, input, _live, Conditions(zone), Tunables, dt);
        // What the controls and the assist ask for: this same tick with all the power it wants.
        if (_live == Stats) asked = State;
        else FlightModel.Step(ref asked, input, Stats, Conditions(zone), Tunables, dt);
        bool holds = FlightModel.Holds(State, input, _live);
        motion.Coasting = !holds;
        motion.Velocity = State.Velocity.ToNumerics();
        motion.Rotation = N.Quaternion.Normalize(State.Orientation.ToNumerics());
        motion.LocalSpin = State.AngularVelocity.ToNumerics();
        Measure(zone, holds, asked, input);
    }

    /// <summary>
    /// What the thrusters, hover plates and gyros are asked for this tick, as shares of all they can do: the change of velocity
    /// the flight model asks for, plus holding the ship's weight up while the assist holds it in gravity (with the assist off,
    /// gravity pulls and nothing pays for it), per hull direction; the turn its stick asks for, or the spin there is to stop.
    /// </summary>
    void Measure(PhysicsFlightZone zone, bool holds, in FlightState asked, in PilotInput input)
    {
        Rest();
        Godot.Vector3 weight = holds && !Stats.IsHover && zone.Gravity > 0f ? State.Orientation.Inverse() * (Godot.Vector3.Up * zone.Gravity) : Godot.Vector3.Zero;
        Godot.Vector3 a = asked.ThrustLocal + weight;
        for (int axis = 0; axis < 3; axis++)
        {
            float c = a[axis];
            if (Godot.Mathf.Abs(c) < 1e-4f) continue;
            Direction d = axis switch
            {
                0 => c > 0f ? Direction.Right : Direction.Left,
                1 => c > 0f ? Direction.Up : Direction.Down,
                _ => c > 0f ? Direction.Back : Direction.Forward,
            };
            float thrust = Stats.Thrust[(int)d];
            if (thrust <= 0f) continue;
            Throttle[(int)d] = Godot.Mathf.Min(1f, Godot.Mathf.Abs(c) * Stats.Mass / thrust);
            if (weight[axis] * c > 0f) Lifting[(int)d] = Godot.Mathf.Min(Throttle[(int)d], Godot.Mathf.Abs(weight[axis]) * Stats.Mass / thrust);
        }
        if (Stats.IsHover && zone.Gravity > 0f && Stats.UpwardThrust > 0f) Hovering = Godot.Mathf.Min(1f, Stats.Weight / Stats.UpwardThrust);
        float rate = Godot.Mathf.DegToRad(Stats.TurnRate), stick = !input.Seated ? 0f : Stats.IsHover ? Godot.Mathf.Abs(input.Turn.Y) : input.Turn.Length();
        Turning = rate > 0f ? Godot.Mathf.Min(1f, Godot.Mathf.Max(stick, asked.AngularVelocity.Length() / rate)) : 0f;
    }

    /// <summary>Nothing pushes, lifts or turns.</summary>
    void Rest()
    {
        System.Array.Clear(Throttle);
        System.Array.Clear(Lifting);
        Hovering = Turning = 0f;
    }

    public bool Seated => Input.Seated;
    public bool AnyThrust => Input.AnyThrust;
    public bool AnyTurn => Input.Seated && Input.Turn.LengthSquared() > 1e-4f;
    public bool Jump => Input.Jump;

    public void Halt()
    {
        State.Cruise = false;
        State.BoostLeft = 0f;
        Rest(); // landed
    }

    public void ToggleCruise() => FlightModel.ToggleCruise(ref State);

    public void ToggleAssist() => FlightModel.ToggleAssist(ref State);

    /// <summary>Flight assist holds it (the HUD's passive thrusters); false: they fire only when told (active).</summary>
    public bool Assisted => !State.AssistOff || Stats?.IsHover == true;
}
