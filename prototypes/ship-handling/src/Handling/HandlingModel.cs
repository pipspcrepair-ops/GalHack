using Godot;

namespace ShipHandling.Handling;

/// <summary>The six ship-local directions a vessel can thrust in.</summary>
public enum Direction { Forward, Back, Up, Down, Left, Right }

/// <summary>
/// Where a vessel is flying. <see cref="PlanetGravity"/> is always the planet's, because the
/// lift margin is about taking off from it; <see cref="Gravity"/> is what actually pulls.
/// <see cref="Above"/>: how far over the crossing of the body whose reach it is in, m.
/// </summary>
public readonly record struct FlightConditions(float PlanetGravity, bool InAtmosphere, float Above = float.PositiveInfinity)
{
    public float Gravity => InAtmosphere ? PlanetGravity : 0f;
}

/// <summary>
/// The four numbers every ship shows on its console and in build mode, plus what they are made
/// of. Mass is tonnes and thrust kN, so thrust / mass reads straight as m/s².
/// </summary>
public sealed class HandlingStats
{
    /// <summary>In Hover Mode: lifted by its hover plates, at hover's top speeds.</summary>
    public bool IsHover { get; init; }
    public float Mass { get; init; }

    /// <summary>Total thrust per direction, kN.</summary>
    public float[] Thrust { get; init; } = new float[6];

    public float GyroTorque { get; init; }

    /// <summary>Gyro torque / its own mass, with nothing in its hold or parked on it, in °/s, before the floor and the top.</summary>
    public float RawTurnRate { get; init; }

    /// <summary>Number two: turn rate in °/s (pitch and yaw; roll is faster by the roll factor).</summary>
    public float TurnRate { get; init; }
    public bool TurnAtFloor => RawTurnRate < TurnRate;
    /// <summary>It turns at the top rate: more gyros add nothing.</summary>
    public bool TurnAtTop { get; init; }
    public float RollFactor { get; init; }

    /// <summary>How long it takes to gather into its full turn rate from rest, seconds: its weight and its load's, felt (owner, 23 Dec).</summary>
    public float GatherTime { get; init; }

    /// <summary>How long it takes from its full turn rate to rest, let go or turned the other way, seconds: its own weight's, whatever it carries.</summary>
    public float SettleTime { get; init; }

    /// <summary>What one more gyro like its strongest would add to its turn rate, °/s (0 without a gyro, or at the top).</summary>
    public float NextGyro { get; init; }

    /// <summary>Its turn as the consoles and the blueprint page say it: the rate, how long it takes to gather, and what a further gyro adds.</summary>
    public string TurnText => $"{TurnRate:F0} °/s IN {GatherTime:F1} s · " + (TurnAtTop ? "TOP" : GyroTorque > 0f ? $"+{NextGyro:F0} A GYRO" : "NO GYRO");

    /// <summary>
    /// The rate to turn at with this much of the turn left, both signed and in radians, so that it ends there: <paramref name="gain"/> (1/s)
    /// times what is left when near, and further off no more than its gyros can still stop in what is left. Every autopilot steers by it.
    /// </summary>
    public float Toward(float left, float gain)
    {
        float slowing = StopShare * Mathf.DegToRad(TurnRate) / Mathf.Max(SettleTime, 1e-3f), off = Mathf.Abs(left), near = slowing / (gain * gain);
        return Mathf.Sign(left) * (off <= near ? gain * off : Mathf.Sqrt(2f * slowing * (off - 0.5f * near)));
    }

    /// <summary>The share of what its gyros can do that a planned stop counts on.</summary>
    const float StopShare = 0.8f;

    /// <summary>Number three: top speed here, m/s: the mass band's (or Hover Mode's), not the thrust's.</summary>
    public float TopSpeed { get; init; }
    public float TopSpeedAir { get; init; }
    public float TopSpeedSpace { get; init; }

    /// <summary>How hard speed over the cap is taken off, m/s², and how the cap over a crossing rises from the air's to space's with height.</summary>
    public float Brake { get; init; }

    /// <summary>
    /// The cap here, m/s: the air's under the crossing (whatever the air); over it, what braking at <see cref="Brake"/>
    /// brings down to the air's by the crossing, up to space's. One rule for every craft over every body.
    /// </summary>
    public float TopAt(FlightConditions where) => where.InAtmosphere ? TopSpeedAir
        : Mathf.Min(TopSpeedSpace, Mathf.Sqrt(TopSpeedAir * TopSpeedAir + 2f * Brake * Mathf.Max(0f, where.Above)));

    /// <summary>What holds it up, kN: hover lift on a hover vessel, upward thrust on anything else.</summary>
    public float UpwardThrust { get; init; }

    /// <summary>Weight on the planet, kN.</summary>
    public float Weight { get; init; }
    public float PlanetGravity { get; init; }

    /// <summary>Hover vessels only: the ride height their engines hold, m.</summary>
    public float RideHeight { get; init; }

    /// <summary>Number one: acceleration in a direction, m/s². Thrust / mass, nothing else.</summary>
    public float Accel(Direction direction) => Thrust[(int)direction] / Mass;

    /// <summary>Number four: upward thrust minus weight, kN. Negative means it can't take off.</summary>
    public float LiftMargin => UpwardThrust - Weight;
    public bool CanLiftOff => LiftMargin >= 0f;

    /// <summary>How much more cargo it could lift, tonnes.</summary>
    public float SpareLift => PlanetGravity > 0f ? LiftMargin / PlanetGravity : float.PositiveInfinity;

    /// <summary>The console's warning, shown before anyone tries to take off. Null when all is well.</summary>
    public string LiftWarning => CanLiftOff ? null : IsHover
        ? UpwardThrust <= 0f ? "NO HOVER LIFT · HOVER PLATES · 0" : $"TOO HEAVY TO HOVER · {LiftMargin:+0;-0} kN · -{-SpareLift:F1} t"
        : $"TOO HEAVY TO TAKE OFF · {LiftMargin:+0;-0} kN · -{-SpareLift:F1} t";
}

/// <summary>
/// Turns a vessel's component data into its four numbers. Pure arithmetic, so build mode can
/// show exactly what flight will do.
/// </summary>
public static class HandlingModel
{
    /// <summary>Unit vectors for each direction, ship-local (forward is -Z).</summary>
    public static readonly Vector3[] Directions =
    {
        Vector3.Forward, Vector3.Back, Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right,
    };

    public static float Mass(IVesselStructure s)
    {
        float mass = s.HullMass + s.CargoMass;
        foreach (var t in s.Thrusters) mass += t.Mass;
        foreach (var g in s.Gyros) mass += g.Mass;
        foreach (var h in s.HoverEngines) mass += h.Mass;
        foreach (var g in s.LandingGear) mass += g.Mass;
        return mass;
    }

    /// <param name="carried">Tonnes parked on it (other craft riding it): its thrust has to move them too.</param>
    /// <param name="power">The share of their power what pushes and turns it gets (1: all they ask for): thrusters and gyros give that share of what they can.</param>
    /// <param name="lift">The share of its power what holds it up gets: its hover plates, or of its upward thrust the part its weight takes, which is paid first.</param>
    public static HandlingStats Compute(IVesselStructure s, FlightConditions where, Tunables t, float carried = 0f, float power = 1f, float lift = 1f)
    {
        float mass = Mass(s) + carried, own = Mass(s) - s.CargoMass;

        // Each thruster pushes along its facing, so it counts towards the direction it faces.
        // Its position is never read: placement adds no torque, and a lopsided build flies true.
        var thrust = new float[6];
        foreach (var thruster in s.Thrusters)
            for (int d = 0; d < 6; d++)
                thrust[d] += thruster.Thrust * Mathf.Max(0f, thruster.Facing.Normalized().Dot(Directions[d]));

        // Its weight's worth of the upward thrust is lift, on its own share; all the rest is push.
        float holding = s.HoverMode ? 0f : Mathf.Min(thrust[(int)Direction.Up], mass * where.Gravity);
        for (int d = 0; d < 6; d++) thrust[d] = d == (int)Direction.Up ? lift * holding + power * (thrust[d] - holding) : power * thrust[d];

        float torque = 0f;
        GyroSpec strongest = default;
        foreach (var gyro in s.Gyros)
        {
            torque += power * gyro.Torque;
            if (gyro.Torque > strongest.Torque) strongest = gyro;
        }
        float rawTurn = own > 0f ? torque / own : 0f;
        // The gyros set the rate for the ship herself, between the floor and the one top. What she carries never slows her turn, nor
        // keeps her from coming out of it: it shows in how long she takes to gather into it.
        float Turns(float raw) => Mathf.Max(Mathf.Min(raw, t.Turning.Top), t.Turning.Floor * power);
        float turn = Turns(rawTurn);

        float hoverLift = 0f, ride = 0f;
        foreach (var engine in s.HoverEngines)
        {
            hoverLift += lift * engine.Lift;
            ride += engine.RideHeight;
        }
        if (s.HoverEngines.Count > 0) ride /= s.HoverEngines.Count;

        // Top speeds by mode (Flight or Hover), never by size or mass.
        Tunables.SpeedData speeds = s.HoverMode ? t.Speeds.Hover : t.Speeds.Flight;
        return new HandlingStats
        {
            IsHover = s.HoverMode,
            Mass = mass,
            Thrust = thrust,
            GyroTorque = torque,
            RawTurnRate = rawTurn,
            TurnRate = turn,
            TurnAtTop = rawTurn >= t.Turning.Top,
            RollFactor = t.Turning.RollFactor,
            GatherTime = t.Turning.Gather(own, mass),
            SettleTime = t.Turning.Settle(own),
            NextGyro = strongest.Torque > 0f ? Mathf.Max(0f, Turns((torque + power * strongest.Torque) / (own + Mathf.Max(strongest.Mass, strongest.Weighs))) - turn) : 0f,
            TopSpeedAir = speeds.TopSpeedAir,
            TopSpeedSpace = speeds.TopSpeedSpace,
            TopSpeed = where.InAtmosphere ? speeds.TopSpeedAir : speeds.TopSpeedSpace,
            Brake = t.Speeds.Brake,
            // One mode lifts on plates, the other on thrusters: in Hover Mode thrusters only push the craft along.
            UpwardThrust = s.HoverMode ? hoverLift : thrust[(int)Direction.Up],
            Weight = mass * where.PlanetGravity,
            PlanetGravity = where.PlanetGravity,
            RideHeight = ride,
        };
    }
}
