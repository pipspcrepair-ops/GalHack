using Godot;

namespace ShipHandling.Handling;

/// <summary>What the pilot asks for this tick.</summary>
public struct PilotInput
{
    /// <summary>Ship-local thrust request, each -1..1: x right, y up, z back (forward is -1).</summary>
    public Vector3 Move;

    /// <summary>Turn request, each -1..1: x pitch up, y yaw left, z roll left.</summary>
    public Vector3 Turn;

    /// <summary>Held to fire a boost burst when it is ready.</summary>
    public bool Boost;

    /// <summary>Hover vessels: hop. Edge-triggered by whoever builds the input.</summary>
    public bool Jump;

    /// <summary>False when nobody is at the controls: the autopilot holds course.</summary>
    public bool Seated;

    /// <summary>Nobody at the controls and the vessel parked or nearly stopped: the autopilot brings it to rest instead.</summary>
    public bool HoldStation;

    public static PilotInput Hands(Vector3 move, Vector3 turn = default, bool boost = false) =>
        new() { Move = move, Turn = turn, Boost = boost, Seated = true };

    public static readonly PilotInput LetGo = new() { Seated = true };
    public static readonly PilotInput Autopilot = new() { Seated = false };
    public static readonly PilotInput Station = new() { Seated = false, HoldStation = true };

    public bool AnyThrust => Move.LengthSquared() > 1e-4f || Boost || Jump;
}

/// <summary>A vessel's motion between ticks. Plain data, so a trajectory can be replayed exactly.</summary>
public struct FlightState
{
    /// <summary>World velocity, m/s.</summary>
    public Vector3 Velocity;

    /// <summary>Ship-local spin, rad/s: x pitch, y yaw, z roll.</summary>
    public Vector3 AngularVelocity;

    public Basis Orientation;

    /// <summary>
    /// The pilot's seat in the hull: which way its forward, up and right lie in hull axes. All
    /// flight input works in this frame (design: a vessel's heading is set by the seat of whoever
    /// holds the pilot role). Changing it moves nothing: only what counts as forward.
    /// </summary>
    public Basis Seat;

    /// <summary>The control frame in the world: the hull's orientation, then the seat's.</summary>
    public readonly Basis Control => Orientation * Seat;

    public float BoostLeft;
    public float BoostCooldown;
    public bool Cruise;
    public float CruiseSpeed;

    /// <summary>Flight assist switched off by its hotkey: it stays off until switched back on.</summary>
    public bool AssistOff;

    /// <summary>What the thrusters did this tick, as ship-local acceleration (m/s²). Drives the flames.</summary>
    public Vector3 ThrustLocal;

    public readonly bool Boosting => BoostLeft > 0f;
    public readonly bool BoostReady => BoostLeft <= 0f && BoostCooldown <= 0f;

    public static FlightState At(Basis orientation) => new() { Orientation = orientation, Seat = Basis.Identity };
}

/// <summary>
/// The flight rules, one tick at a time. Pure and deterministic: the same state and input
/// always give the same result.
///
/// Per ship axis, the vessel chases a target velocity: the stick times top speed. Pushing the
/// stick accelerates at that direction's thrust / mass; letting go, flight assist brakes with
/// whatever thrusters face the right way (never weaker than the assist floor) and eases out the
/// last few m/s, so every stop is smooth and never overshoots. Because the target never exceeds
/// top speed, nothing (boost included) can push past it, and mass only changes how fast the
/// target is reached.
///
/// With flight assist off (and a pilot seated, in Flight Mode) nothing brakes or holds: an axis
/// pushes only while its key is held, and only toward the stick's speed, never back from it;
/// gravity pulls; spin carries on until the pilot turns against it.
/// </summary>
public static class FlightModel
{
    public static void Step(ref FlightState s, in PilotInput input, HandlingStats stats, FlightConditions where,
        Tunables t, float dt)
    {
        // Boost: a fixed burst once triggered, then a cooldown before the next.
        if (input.Seated && input.Boost && s.BoostReady)
        {
            s.BoostLeft = t.Boost.Duration;
            s.BoostCooldown = t.Boost.Cooldown;
        }
        float boost = s.Boosting ? t.Boost.Multiplier : 1f;

        Turn(ref s, input, stats, t, dt);
        Translate(ref s, input, stats, where, t, dt, boost);

        if (s.BoostLeft > 0f) s.BoostLeft = Mathf.Max(0f, s.BoostLeft - dt);
        else if (s.BoostCooldown > 0f) s.BoostCooldown = Mathf.Max(0f, s.BoostCooldown - dt);
    }

    /// <summary>C: hold the current forward speed, or let go of cruise.</summary>
    public static void ToggleCruise(ref FlightState s)
    {
        s.Cruise = !s.Cruise;
        if (s.Cruise) s.CruiseSpeed = Mathf.Max(0f, -(Frame(s.Control, false).Inverse() * s.Velocity).Z);
    }

    /// <summary>The assist hotkey: off, nothing brakes or holds; on again, the ship eases to a hold as when let go.</summary>
    public static void ToggleAssist(ref FlightState s) => s.AssistOff = !s.AssistOff;

    /// <summary>
    /// Whether the assist holds the ship this tick: always, but for a seated pilot who switched it off in
    /// Flight Mode. Hover plates hold a hover vessel whatever the switch; the autopilot holds course.
    /// </summary>
    public static bool Holds(in FlightState s, in PilotInput input, HandlingStats stats) =>
        !s.AssistOff || stats.IsHover || !input.Seated;

    /// <summary>
    /// The frame velocity is controlled in. Hover vessels steer in a level, yaw-only frame: their
    /// tilt follows the ground and must not turn "forward" into "down a hill".
    /// </summary>
    public static Basis Frame(Basis orientation, bool hover)
    {
        if (!hover) return orientation;
        Vector3 forward = -orientation.Z;
        forward.Y = 0f;
        if (forward.LengthSquared() < 1e-6f) forward = Vector3.Forward;
        return Basis.LookingAt(forward.Normalized(), Vector3.Up);
    }

    /// <summary>
    /// Gyros alone turn the ship. Thrusters add no torque, so nothing about the build can make it
    /// spin by itself. Hover vessels only yaw; their tilt belongs to the hover controller.
    ///
    /// A flying vessel never orients itself: in air and in space alike it keeps whatever attitude
    /// the pilot leaves it in. Letting go of the stick only stops the turn (the gyros spin down to
    /// zero); nothing eases the wings or the nose back to level.
    /// </summary>
    static void Turn(ref FlightState s, in PilotInput input, HandlingStats stats, Tunables t, float dt)
    {
        float rate = Mathf.DegToRad(stats.TurnRate);
        var limit = new Vector3(rate, rate, rate * stats.RollFactor);
        Vector3 target = input.Seated ? input.Turn.Clamp(-Vector3.One, Vector3.One) * limit : Vector3.Zero;

        if (stats.IsHover)
        {
            target.X = 0f;
            target.Z = 0f;
            Vector3 yaw = s.Seat.Inverse() * s.AngularVelocity;
            s.AngularVelocity = s.Seat * new Vector3(0f, yaw.Y, 0f);
        }

        // Pitch, yaw and roll are the seat's; the spin itself is kept in hull axes.
        target = s.Seat * target;
        limit = (s.Seat * limit).Abs();
        Vector3 spinUp = limit / Mathf.Max(stats.GatherTime, 1e-3f), slow = limit / Mathf.Max(stats.SettleTime, 1e-3f);
        bool holds = Holds(s, input, stats);
        for (int axis = 0; axis < 3; axis++)
        {
            float now = s.AngularVelocity[axis], want = target[axis];
            // Assist off: the gyros fire only while asked, toward the asked rate, never back from it.
            if (!holds && (Mathf.Abs(want) < 1e-6f || (Mathf.Sign(want) == Mathf.Sign(now) && Mathf.Abs(now) >= Mathf.Abs(want)))) continue;
            // Out of the spin it has at the rate it settles by, and into the one asked for at the rate it gathers by; turned the other way, both in one tick.
            float left = dt;
            if (now * want < 0f)
            {
                float still = Mathf.Abs(now) / Mathf.Max(slow[axis], 1e-6f);
                if (still >= dt) want = 0f;
                else (now, left) = (0f, dt - still);
            }
            s.AngularVelocity[axis] = Mathf.MoveToward(now, want, (Mathf.Abs(now) > Mathf.Abs(want) ? slow : spinUp)[axis] * left);
        }

        float spin = s.AngularVelocity.Length();
        if (spin > 1e-7f)
            s.Orientation = (s.Orientation * new Basis(s.AngularVelocity / spin, spin * dt)).Orthonormalized();
    }

    static void Translate(ref FlightState s, in PilotInput input, HandlingStats stats, FlightConditions where,
        Tunables t, float dt, float boost)
    {
        bool hover = stats.IsHover;
        Basis frame = Frame(s.Control, hover);
        Vector3 local = frame.Inverse() * s.Velocity;
        float top = stats.TopAt(where);
        Vector3 move = input.Move.Clamp(-Vector3.One, Vector3.One).LimitLength(1f);

        bool holds = Holds(s, input, stats);
        Vector3 desired;
        if (!input.Seated)
        {
            desired = input.HoldStation ? Vector3.Zero : local.LimitLength(top); // the autopilot holds course
            move = Vector3.Zero;
        }
        else if (s.Cruise)
        {
            // W and S trim the cruise speed instead of pushing directly.
            s.CruiseSpeed = Mathf.Clamp(s.CruiseSpeed - move.Z * t.Assist.CruiseRate * dt, 0f, top);
            desired = new Vector3(move.X * top, move.Y * top, -s.CruiseSpeed).LimitLength(top);
            move.Z = -1f; // cruise drives forward with the main engines, it doesn't brake
        }
        else desired = move * top;

        bool weighed = !hover && where.Gravity > 0f;
        bool sinking = weighed && !stats.CanLiftOff;
        if (hover) desired.Y = local.Y; // ride height is the hover controller's job

        Vector3 before = local;
        for (int axis = 0; axis < 3; axis++)
        {
            float dv = desired[axis] - local[axis];
            if (Mathf.Abs(dv) < 1e-7f) continue;

            Direction dir = DirectionOf(axis, dv);
            Direction hull = InHull(s.Seat, dir); // thrusters push along their own facing, whatever the seat
            float a = stats.Accel(hull) * boost;
            bool driving = Mathf.Abs(move[axis]) > 0.01f && Mathf.Sign(move[axis]) == Mathf.Sign(dv);
            if (!holds && !(s.Cruise && axis == 2)) // cruise still holds its set speed
            {
                // Assist off: thrust only where the pilot pushes; gravity is added below, not paid for here.
                if (driving) local[axis] = Mathf.MoveToward(local[axis], desired[axis], a * dt);
                continue;
            }
            if (sinking && dir == Direction.Up) continue; // the lift thrusters are already flat out losing
            if (weighed && dir == Direction.Up)
                a = Mathf.Max(0f, (stats.Thrust[(int)hull] * boost - stats.Weight) / stats.Mass); // climbing pays for weight

            if (!driving)
            {
                a = Mathf.Max(a, t.Assist.MinBrake * boost); // flight assist: the floor keeps every ship stoppable
                if (Mathf.Abs(dv) <= t.Assist.StopBelow)
                {
                    local[axis] = desired[axis];
                    continue;
                }
            }

            a = Mathf.Min(a, Mathf.Abs(dv) * t.Assist.EaseRate); // ease out: no overshoot, no jolt
            local[axis] += Mathf.Clamp(dv, -a * dt, a * dt);
        }

        // Each axis stays within top speed on its own, but mid-turn the old sideways drift and the
        // new forward push could add up past it. Thrust may never raise total speed above top
        // speed; over it (diving through a crossing, the cap falling) it is taken off at the brake,
        // like strong drag, never all at once. Hover vessels count horizontal speed only; climbing
        // a hill is the hover controller's business.
        var moving = new Vector3(local.X, hover ? 0f : local.Y, local.Z);
        var was = new Vector3(before.X, hover ? 0f : before.Y, before.Z);
        float cap = Mathf.Max(top, was.Length() - stats.Brake * dt);
        if (moving.Length() > cap)
        {
            moving = moving.Normalized() * cap;
            local = new Vector3(moving.X, hover ? local.Y : moving.Y, moving.Z);
        }
        s.ThrustLocal = s.Seat * ((local - before) / dt);

        s.Velocity = frame * local;
        if (!holds)
        {
            // Nothing holds it up: it falls, though never past top speed (nor faster than it already was).
            Vector3 fell = s.Velocity + Vector3.Down * where.Gravity * dt;
            s.Velocity = fell.LimitLength(Mathf.Max(top, s.Velocity.Length()));
        }
        // Too heavy: the thrusters are flat out and still losing to gravity.
        else if (sinking) s.Velocity += Vector3.Down * (-stats.LiftMargin / stats.Mass) * dt;
    }

    /// <summary>The hull direction a direction of the seat's lies along (chairs stand on the grid's axes).</summary>
    static Direction InHull(in Basis seat, Direction direction)
    {
        if (seat == Basis.Identity) return direction;
        Vector3 along = seat * HandlingModel.Directions[(int)direction];
        int best = 0;
        float most = float.MinValue;
        for (int d = 0; d < HandlingModel.Directions.Length; d++)
        {
            float dot = along.Dot(HandlingModel.Directions[d]);
            if (dot > most)
            {
                most = dot;
                best = d;
            }
        }
        return (Direction)best;
    }

    static Direction DirectionOf(int axis, float sign) => axis switch
    {
        0 => sign > 0f ? Direction.Right : Direction.Left,
        1 => sign > 0f ? Direction.Up : Direction.Down,
        _ => sign > 0f ? Direction.Back : Direction.Forward,
    };
}
