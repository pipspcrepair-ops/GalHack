using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ShipHandling.Handling;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace ShipHandling;

/// <summary>
/// Headless tests of the handling model. Run with:
///   .\tools\test.ps1 -Project prototypes/ship-handling -Scene res://tests/HandlingTest.tscn
/// The pure rules, with no engine involved. Exits 0 if every check passes, 1 if any fails.
/// </summary>
public partial class HandlingTest : Node
{
    const float Dt = 1f / 60f;

    Tunables _t;

    public override void _Ready()
    {
        _t = Tunables.FromJson(FileAccess.GetFileAsString("res://data/handling.json"));
        GD.Print("-- handling model --");
        PureChecks();
        GD.Print(Checks.Failures == 0 ? "ALL PASSED" : $"{Checks.Failures} CHECK(S) FAILED");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    // ==== The pure handling model ==========================================================

    void PureChecks()
    {
        var air = new FlightConditions(9.8f, true);
        var space = new FlightConditions(9.8f, false);
        VesselLoadout fighter = VesselDesigns.Fighter(_t), rover = VesselDesigns.Rover(_t), capital = VesselDesigns.Capital(_t);
        HandlingStats f = HandlingModel.Compute(fighter, air, _t);

        // Acceleration is thrust / mass per direction; double the mass and it halves; top speed stays.
        bool perAxis = true;
        foreach (var v in new[] { fighter, rover, capital })
        {
            HandlingStats s = HandlingModel.Compute(v, air, _t);
            for (int d = 0; d < 6; d++)
            {
                float thrust = v.Thrusters.Where(x => x.Facing.Dot(HandlingModel.Directions[d]) > 0.99f).Sum(x => x.Thrust);
                perAxis &= Mathf.IsEqualApprox(s.Accel((Direction)d), thrust / s.Mass);
            }
        }
        Check(perAxis, $"acceleration is thrust / mass on all six axes for all three vessels (fighter fwd {f.Accel(Direction.Forward):F2} m/s² = {f.Thrust[0]:F0} kN / {f.Mass:F1} t)");

        VesselLoadout heavy = fighter.Clone();
        heavy.AddCargo(f.Mass);
        HandlingStats h = HandlingModel.Compute(heavy, air, _t);
        bool halved = Enumerable.Range(0, 6).All(d => Mathf.IsEqualApprox(h.Accel((Direction)d), f.Accel((Direction)d) / 2f));
        Check(halved && h.TopSpeed == f.TopSpeed,
            $"doubling the mass ({f.Mass:F1} -> {h.Mass:F1} t) halves every acceleration (fwd {f.Accel(Direction.Forward):F2} -> {h.Accel(Direction.Forward):F2}) and leaves top speed at {h.TopSpeed:F0} m/s");

        float simulated = SimulateAccel(fighter, air, Vector3.Forward, boost: false);
        Check(Mathf.Abs(simulated - f.Accel(Direction.Forward)) < 0.01f * f.Accel(Direction.Forward),
            $"in flight the fighter really accelerates at its number ({simulated:F2} m/s² from rest)");

        // Turning: gyro torque / mass, with a floor for the heavy.
        Check(Mathf.IsEqualApprox(f.TurnRate, f.GyroTorque / f.Mass) && !f.TurnAtFloor,
            $"turn rate is gyro torque / mass ({f.GyroTorque:F0} / {f.Mass:F1} = {f.TurnRate:F1}°/s)");
        HandlingStats c = HandlingModel.Compute(capital, air, _t);
        Check(c.RawTurnRate < _t.Turning.Floor && Mathf.IsEqualApprox(c.TurnRate, _t.Turning.Floor) && c.TurnAtFloor,
            $"the {c.Mass:F0} t capital ship gets the floor: {c.TurnRate:F0}°/s instead of {c.RawTurnRate:F1}°/s");
        float spin = SimulateTurn(capital, air);
        Check(Mathf.Abs(spin - c.TurnRate) < 0.01f, $"and really yaws at {spin:F2}°/s with the stick held over");

        // Lopsided: identical numbers, zero spin.
        VesselLoadout lopsided = fighter.Clone();
        lopsided.MakeLopsided();
        HandlingStats l = HandlingModel.Compute(lopsided, air, _t);
        bool same = Enumerable.Range(0, 6).All(d => l.Thrust[d] == f.Thrust[d]) && l.TurnRate == f.TurnRate && l.LiftMargin == f.LiftMargin;
        var state = FlightState.At(Basis.Identity);
        for (int i = 0; i < 180; i++)
            FlightModel.Step(ref state, PilotInput.Hands(new Vector3(1f, 1f, -1f), boost: i == 0), l, air, _t, Dt);
        Check(same && state.AngularVelocity == Vector3.Zero && state.Orientation.IsEqualApprox(Basis.Identity),
            "a lopsided build (every thruster on the left flank) has the same numbers and 3 s of full thrust adds zero spin");

        // Top speeds: one Flight pair whatever the mass, Hover Mode its own.
        Tunables.SpeedData fl = _t.Speeds.Flight;
        VesselLoadout Hull(float tonnes, params float[] gyros)
        {
            var v = new VesselLoadout { HullMass = tonnes };
            foreach (float torque in gyros) v.GyroList.Add(new GyroSpec("test", Vector3.Zero, torque, 0f));
            return v;
        }
        float[] masses = { 10f, 60f, 500f, 3800f };
        bool speeds = masses.All(m => HandlingModel.Compute(Hull(m), air, _t).TopSpeed == fl.TopSpeedAir && HandlingModel.Compute(Hull(m), space, _t).TopSpeed == fl.TopSpeedSpace);
        var hoverHeavy = new VesselLoadout { HullMass = 500f, HoverMode = true };
        Check(speeds && HandlingModel.Compute(hoverHeavy, air, _t).TopSpeed == _t.Speeds.Hover.TopSpeedAir && HandlingModel.Compute(hoverHeavy, space, _t).TopSpeed == _t.Speeds.Hover.TopSpeedSpace,
            $"top speed {fl.TopSpeedAir:F0}/{fl.TopSpeedSpace:F0} m/s at every mass; Hover Mode {_t.Speeds.Hover.TopSpeedAir:F0}/{_t.Speeds.Hover.TopSpeedSpace:F0} m/s");

        // Turning (owner, 23 Dec): the gyros set the rate whatever a ship weighs, up to one top rate; its weight shows in how it gathers.
        foreach (float m in masses)
        {
            float forty = SimulateTurn(Hull(m, 40f * m), air), over = SimulateTurn(Hull(m, 300f * m), air);
            Check(Mathf.Abs(forty - 40f) < 0.01f && Mathf.Abs(over - 90f) < 0.01f, $"a ship turns as fast as its gyros give for its mass, up to one top rate: {m:F0} t yaws at {forty:F1} and {over:F1}°/s (40 and 90 asked for)");
        }
        HandlingStats one = HandlingModel.Compute(Hull(3800f, 200_000f), air, _t), two = HandlingModel.Compute(Hull(3800f, 200_000f, 200_000f), air, _t);
        Check(two.TurnRate > one.TurnRate + 20f && Mathf.Abs(one.TurnRate + one.NextGyro - two.TurnRate) < 0.01f && two.TurnAtTop && two.NextGyro == 0f && !one.TurnAtTop,
            $"a second gyro turns a heavy ship faster, by what its console said it would: \"{one.TurnText}\", then \"{two.TurnText}\"");

        var turns = masses.Select(m => (Mass: m, Turn: TimeTurn(Hull(m, 300f * m), air))).ToList();
        string gathers = string.Join(", ", turns.Select(x => $"{x.Mass:F0} t {x.Turn.Gather:F2} s in, {x.Turn.Stop:F2} s and {x.Turn.On:F0}° out"));
        Check(turns.Zip(turns.Skip(1)).All(x => x.Second.Turn.Gather > x.First.Turn.Gather + 0.03f) && Mathf.Abs(turns[0].Turn.Gather - 0.25f) < 0.04f && Mathf.Abs(turns[^1].Turn.Gather - 1.44f) < 0.04f,
            $"a heavier ship takes longer to gather into a turn: {gathers}");
        Check(turns.All(x => Mathf.Abs(x.Turn.Stop - x.Turn.Gather) < 0.04f), $"and as long to come out of it: {gathers}");
        foreach (float m in masses)
        {
            var (past, took) = HalfTurn(Hull(m, 300f * m), air);
            Check(past < 1f && took < 8f, $"an autopilot's half turn ends on its heading and doesn't swing past it: {m:F0} t, {past:F2}° past, within a degree after {took:F1} s");
        }

        // What it carries (owner, 23 Dec: "a feeling of heft by accelerating into turns based on weight"): in its hold or parked on it, its load
        // never slows its turn; it gathers into it longer by the share the load adds to its weight, 4 s at most, and comes out of it as it does empty.
        foreach (float m in masses)
        {
            VesselLoadout Loaded(float share)
            {
                VesselLoadout v = Hull(m, 60f * m);
                v.AddCargo(share * m);
                return v;
            }
            var (empty, rest, on) = TimeTurn(Loaded(0f), air);
            foreach (float share in new[] { 0.25f, 1.3f, 9f })
            {
                float spun = SimulateTurn(Loaded(share), air, 6f);
                Check(Mathf.Abs(spun - 60f) < 0.01f, $"what a ship carries never slows its turn: {m:F0} t with {share * m:F0} t in its hold yaws at {spun:F1}°/s, as empty");
                var (gather, stop, swing) = TimeTurn(Loaded(share), air);
                Check(Mathf.Abs(gather - Mathf.Min(4f, empty * (1f + share))) < 0.12f && gather > empty + 0.03f,
                    $"it takes longer to gather by the weight its load adds, 4 s at most: {m:F0} t, {empty:F2} s empty, {gather:F2} s with {share:P0} more");
                Check(Mathf.Abs(stop - rest) < 0.04f && Mathf.Abs(swing - on) < 1f, $"its load never keeps it from coming out of a turn: {m:F0} t let go turns on {on:F1}° in {rest:F2} s empty, {swing:F1}° in {stop:F2} s with {share:P0} more");
                var (back, round) = TurnBack(Loaded(share), air);
                Check(Mathf.Abs(back - stop) < 0.04f && Mathf.Abs(round - gather) < 0.05f,
                    $"turned hard the other way it stops as it does let go, then gathers by its load: {m:F0} t with {share:P0} more, {back:F2} s to rest and {round:F2} s round");
                var (past, took) = HalfTurn(Loaded(share), air);
                Check(past < 1f && took < 14f, $"a loaded ship's half turn on the autopilot ends on its heading too: {m:F0} t with {share:P0} more, {past:F2}° past, within a degree after {took:F1} s");
            }
            HandlingStats parked = HandlingModel.Compute(Loaded(0f), air, _t, 0.25f * m), stowed = HandlingModel.Compute(Loaded(0.25f), air, _t);
            Check(Mathf.Abs(parked.TurnRate - stowed.TurnRate) < 0.01f && Mathf.Abs(parked.GatherTime - stowed.GatherTime) < 0.001f && Mathf.Abs(parked.Mass - stowed.Mass) < 0.01f * m,
                $"craft parked on a ship count as its cargo does: {m:F0} t, \"{parked.TurnText}\" with them and \"{stowed.TurnText}\" with as much in its hold");
        }
        float airTop = HandlingModel.Compute(fighter, air, _t).TopSpeed, spaceTop = HandlingModel.Compute(fighter, space, _t).TopSpeed;
        var (airMax, _) = SimulateTopSpeed(fighter, air, boost: true);
        var (spaceMax, lightTime) = SimulateTopSpeed(fighter, space, boost: true);
        Check(airMax <= airTop + 1e-3f && airMax > airTop - 0.1f && spaceMax <= spaceTop + 1e-3f && spaceMax > spaceTop - 0.1f,
            $"full throttle and boost reach but never pass top speed ({airMax:F2} m/s in air, {spaceMax:F2} in space)");
        var (heavyMax, heavyTime) = SimulateTopSpeed(heavy, space, boost: true);
        Check(spaceTop == fl.TopSpeedSpace && heavyMax > HandlingModel.Compute(heavy, space, _t).TopSpeed - 0.1f && heavyTime > lightTime,
            $"in space the {f.Mass:F0} t fighter reaches {spaceMax:F0} m/s in {lightTime:F1} s, and at {h.Mass:F0} t it gets to {heavyMax:F0} m/s too, in {heavyTime:F1} s");
        CheckDive(fighter);

        float turning = 0f;
        foreach (var where in new[] { air, space })
        {
            HandlingStats st = HandlingModel.Compute(fighter, where, _t);
            var carve = FlightState.At(Basis.Identity);
            carve.Velocity = new Vector3(0f, 0f, -st.TopSpeed);
            for (int i = 0; i < 600; i++)
            {
                FlightModel.Step(ref carve, PilotInput.Hands(new Vector3(0.4f, 0f, -1f), new Vector3(0.5f, 1f, 0.3f), boost: true), st, where, _t, Dt);
                turning = Mathf.Max(turning, carve.Velocity.Length() - st.TopSpeed);
            }
        }
        Check(turning <= 1e-3f, $"carving hard turns at full throttle and boost for 10 s never passes top speed either (worst {turning:+0.000;-0.000} m/s over)");

        // Flight assist: let go and it stops in the expected time, with no overshoot.
        foreach (var v in new[] { fighter, rover, capital })
            CheckStop(v, air);

        // Boost.
        float boosted = SimulateAccel(fighter, air, Vector3.Forward, boost: true);
        Check(Mathf.Abs(boosted / simulated - _t.Boost.Multiplier) < 0.01f,
            $"boost multiplies acceleration by {boosted / simulated:F3} ({simulated:F2} -> {boosted:F2} m/s²)");
        CheckBoostCooldown(f, air);

        // Lift margin per gravity.
        bool margins = true;
        foreach (float g in new[] { 0f, 3.7f, 9.8f, 24f })
        {
            HandlingStats s = HandlingModel.Compute(fighter, new FlightConditions(g, true), _t);
            margins &= Mathf.IsEqualApprox(s.LiftMargin, s.Thrust[(int)Direction.Up] - s.Mass * g);
        }
        HandlingStats r = HandlingModel.Compute(rover, air, _t);
        margins &= Mathf.IsEqualApprox(r.LiftMargin, rover.HoverEngines.Sum(e => e.Lift) - r.Mass * 9.8f);
        Check(margins, $"lift margin is upward thrust - weight at 0, 3.7, 9.8 and 24 m/s² (fighter +{f.LiftMargin:F0} kN here, rover +{r.LiftMargin:F0} kN of hover lift)");

        VesselLoadout loaded = fighter.Clone();
        loaded.AddCargo(50f);
        HandlingStats heavyHere = HandlingModel.Compute(loaded, air, _t);
        HandlingStats heavyMoon = HandlingModel.Compute(loaded, new FlightConditions(3.7f, true), _t);
        Check(!heavyHere.CanLiftOff && heavyHere.LiftWarning?.Contains("TOO HEAVY") == true && heavyMoon.CanLiftOff,
            $"with 50 t of cargo the console warns before anyone tries: \"{heavyHere.LiftWarning}\" (on a 3.7 g world it could still lift off)");

        // Too heavy in the air: it sinks at the deficit, it can't hold altitude.
        var sink = FlightState.At(Basis.Identity);
        for (int i = 0; i < 60; i++) FlightModel.Step(ref sink, PilotInput.Hands(Vector3.Up), heavyHere, air, _t, Dt);
        float expectedSink = -heavyHere.LiftMargin / heavyHere.Mass;
        Check(Mathf.Abs(-sink.Velocity.Y - expectedSink) < 0.05f,
            $"an overloaded ship can't climb: full up for 1 s and it sinks at {-sink.Velocity.Y:F2} m/s (deficit {expectedSink:F2} m/s²)");

        // Autopilot and cruise.
        var hold = FlightState.At(Basis.Identity);
        hold.Velocity = new Vector3(3f, 0f, -40f);
        for (int i = 0; i < 180; i++) FlightModel.Step(ref hold, PilotInput.Autopilot, f, air, _t, Dt);
        var cruise = FlightState.At(Basis.Identity);
        cruise.Velocity = new Vector3(0f, 0f, -45f);
        FlightModel.ToggleCruise(ref cruise);
        for (int i = 0; i < 180; i++) FlightModel.Step(ref cruise, PilotInput.LetGo, f, air, _t, Dt);
        Check(hold.Velocity.IsEqualApprox(new Vector3(3f, 0f, -40f)) && Mathf.Abs(cruise.Velocity.Z + 45f) < 1e-3f,
            "with the pilot out of the seat the autopilot holds course; cruise holds 45 m/s hands off");

        // A flying vessel never orients itself: bank it or pitch it, let go of the stick, and it
        // stays exactly as it was left, in air and in space, seated or on the autopilot.
        float drift = 0f;
        string worstCase = "";
        var attitudes = new (string name, Basis basis)[]
        {
            ("40° of bank", new Basis(Vector3.Back, Mathf.DegToRad(40f))),
            ("30° nose up", new Basis(Vector3.Right, Mathf.DegToRad(30f))),
            ("25° nose down and 60° of bank", new Basis(Vector3.Right, Mathf.DegToRad(-25f)) * new Basis(Vector3.Back, Mathf.DegToRad(60f))),
        };
        foreach (var (name, basis) in attitudes)
        foreach (FlightConditions where in new[] { air, space })
        foreach (PilotInput hands in new[] { PilotInput.LetGo, PilotInput.Autopilot })
        {
            var left = FlightState.At(basis);
            left.Velocity = basis * new Vector3(0f, 0f, -30f); // flying on at 30 m/s
            for (int i = 0; i < 600; i++) FlightModel.Step(ref left, hands, f, where, _t, Dt);
            // The angle from the sine of the half angle: an arccosine can't resolve hundredths of a degree.
            Quaternion d = (left.Orientation.GetRotationQuaternion() * basis.GetRotationQuaternion().Inverse()).Normalized();
            float off = Mathf.RadToDeg(2f * Mathf.Asin(Mathf.Min(1f, new Vector3(d.X, d.Y, d.Z).Length())));
            if (off >= drift)
            {
                drift = off;
                worstCase = $"{name}, {(where.InAtmosphere ? "air" : "space")}, {(hands.Seated ? "hands off" : "autopilot")}";
            }
        }
        Check(drift < 0.01f,
            $"no auto-orientation: a fighter left banked or pitched (40° of bank, 30° nose up, 25° down and 60° banked) stays at that attitude for 10 s " +
            $"in air and in space, hands off or on the autopilot: worst drift {drift:F4}° ({worstCase})");

        CheckJink(fighter, f, air);
        CheckAssistOff(fighter, air, space);
    }

    /// <summary>
    /// Flight assist off: a push in space carries on with no thrust between inputs; on a planet it falls; a spin
    /// carries on; cruise and the autopilot still hold; top speed still caps; on again, it eases to a hold.
    /// </summary>
    /// <summary>
    /// Diving from 1,500 m at the space speed, nose down and the stick held forward with boost: slowed to the air speed by the
    /// 1,060 m crossing, no tick taking off more than 5 m/s, and never back over the air speed under it.
    /// </summary>
    void CheckDive(VesselLoadout fighter)
    {
        const float From = 1500f, Crossing = 1060f;
        var state = FlightState.At(new Basis(Vector3.Right, -Mathf.Pi / 2f)); // nose straight down
        HandlingStats st = HandlingModel.Compute(fighter, new FlightConditions(9.8f, false), _t), air = HandlingModel.Compute(fighter, new FlightConditions(9.8f, true), _t);
        state.Velocity = Vector3.Down * st.TopSpeedSpace;
        float y = From, worstDrop = 0f, atCrossing = float.NaN, under = 0f;
        while (y > Crossing - 300f)
        {
            bool inAir = y < Crossing;
            float was = state.Velocity.Length();
            FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward, boost: true), inAir ? air : st, new FlightConditions(9.8f, inAir, y + state.Velocity.Y * Dt - Crossing), _t, Dt);
            worstDrop = Mathf.Max(worstDrop, was - state.Velocity.Length());
            y += state.Velocity.Y * Dt;
            if (inAir && float.IsNaN(atCrossing)) atCrossing = was;
            if (inAir) under = Mathf.Max(under, state.Velocity.Length());
        }
        Check(atCrossing <= air.TopSpeedAir + 0.01f && worstDrop <= 5f && under <= air.TopSpeedAir + 0.01f,
            $"a dive from {From:F0} m at {st.TopSpeedSpace:F0} m/s, nose down at full thrust and boost, is at {atCrossing:F1} m/s by the {Crossing:F0} m crossing (air {air.TopSpeedAir:F0}), " +
            $"at most {worstDrop:F2} m/s off in a tick, {under:F1} at most under it");
    }

    void CheckAssistOff(VesselLoadout fighter, FlightConditions air, FlightConditions space)
    {
        HandlingStats sp = HandlingModel.Compute(fighter, space, _t), a = HandlingModel.Compute(fighter, air, _t);
        var coast = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref coast);
        for (int i = 0; i < 30; i++) FlightModel.Step(ref coast, PilotInput.Hands(new Vector3(0.3f, 0f, -1f)), sp, space, _t, Dt);
        Vector3 pushed = coast.Velocity;
        float burnt = 0f;
        for (int i = 0; i < 600; i++)
        {
            FlightModel.Step(ref coast, PilotInput.LetGo, sp, space, _t, Dt);
            burnt = Mathf.Max(burnt, coast.ThrustLocal.Length());
        }
        Check(pushed.Length() > 5f && coast.Velocity.IsEqualApprox(pushed) && burnt == 0f,
            $"assist off in space: pushed to {pushed.Length():F1} m/s, let go for 10 s it still flies at {coast.Velocity.Length():F1} m/s, no thrust between inputs (most {burnt:F3} m/s²)");

        var fall = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref fall);
        for (int i = 0; i < 60; i++) FlightModel.Step(ref fall, PilotInput.LetGo, a, air, _t, Dt);
        var climb = fall;
        for (int i = 0; i < 60; i++) FlightModel.Step(ref climb, PilotInput.Hands(Vector3.Up), a, air, _t, Dt);
        float upAccel = (climb.Velocity.Y - fall.Velocity.Y) / 1f, net = a.Accel(Direction.Up) - air.Gravity;
        Check(Mathf.Abs(fall.Velocity.Y + air.Gravity) < 0.01f && fall.ThrustLocal == Vector3.Zero && Mathf.Abs(upAccel - net) < 0.05f,
            $"assist off on a planet: let go it falls ({fall.Velocity.Y:F2} m/s after 1 s at {air.Gravity} m/s²); full up climbs at thrust less weight ({upAccel:F2} m/s², expected {net:F2})");
        var drop = fall;
        for (int i = 0; i < 60 * 120; i++) FlightModel.Step(ref drop, PilotInput.LetGo, a, air, _t, Dt);
        var top = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref top);
        float fastest = 0f;
        for (int i = 0; i < 60 * 60; i++)
        {
            FlightModel.Step(ref top, PilotInput.Hands(Vector3.Forward, boost: true), sp, space, _t, Dt);
            fastest = Mathf.Max(fastest, top.Velocity.Length());
        }
        Check(drop.Velocity.Length() <= a.TopSpeed + 1e-3f && fastest <= sp.TopSpeed + 1e-3f && fastest > sp.TopSpeed - 0.1f,
            $"assist off, top speed still caps: a 2 min fall ends at {drop.Velocity.Length():F1} m/s (top {a.TopSpeed:F0}), full throttle and boost in space at {fastest:F1} (top {sp.TopSpeed:F0})");

        var spin = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref spin);
        for (int i = 0; i < 20; i++) FlightModel.Step(ref spin, PilotInput.Hands(Vector3.Zero, new Vector3(0f, 1f, 0.5f)), sp, space, _t, Dt);
        Vector3 rate = spin.AngularVelocity;
        Basis was = spin.Orientation;
        for (int i = 0; i < 180; i++) FlightModel.Step(ref spin, PilotInput.LetGo, sp, space, _t, Dt);
        var bank = FlightState.At(new Basis(Vector3.Back, Mathf.DegToRad(40f)));
        FlightModel.ToggleAssist(ref bank);
        for (int i = 0; i < 600; i++) FlightModel.Step(ref bank, PilotInput.LetGo, sp, space, _t, Dt);
        Check(rate.Y > 0.1f && spin.AngularVelocity == rate && !spin.Orientation.IsEqualApprox(was) && bank.Orientation.IsEqualApprox(new Basis(Vector3.Back, Mathf.DegToRad(40f))),
            $"assist off, attitude: a yaw and roll left spinning spins on at {Mathf.RadToDeg(rate.Y):F1}°/s for 3 s; a 40° bank left alone stays there");

        // On again: it eases to a hold, from a coast and a spin at once.
        var back = spin;
        back.Velocity = pushed;
        FlightModel.ToggleAssist(ref back);
        float time = 0f, last = back.Velocity.Length();
        bool monotonic = true;
        while ((back.Velocity.Length() > 1e-5f || back.AngularVelocity != Vector3.Zero) && time < 30f) // turned, the frame leaves roundoff
        {
            FlightModel.Step(ref back, PilotInput.LetGo, sp, space, _t, Dt);
            time += Dt;
            monotonic &= back.Velocity.Length() <= last + 1e-5f;
            last = back.Velocity.Length();
        }
        var held = fall;
        FlightModel.ToggleAssist(ref held);
        for (int i = 0; i < 600; i++) FlightModel.Step(ref held, PilotInput.LetGo, a, air, _t, Dt);
        Check(!back.AssistOff && back.AngularVelocity == Vector3.Zero && monotonic && time < 10f && held.Velocity.Length() < 1e-5f,
            $"assist on again: the coast and the spin ease to a hold in {time:F2} s, never speeding up; a falling ship stops and holds");

        // Cruise still holds its speed, the autopilot its course, and hover plates hold a hover vessel, assist off or not.
        var cruise = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref cruise);
        cruise.Velocity = new Vector3(0f, 0f, -45f);
        FlightModel.ToggleCruise(ref cruise);
        for (int i = 0; i < 30; i++) FlightModel.Step(ref cruise, PilotInput.Hands(Vector3.Back), sp, space, _t, Dt);
        for (int i = 0; i < 300; i++) FlightModel.Step(ref cruise, PilotInput.LetGo, sp, space, _t, Dt);
        var auto = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref auto);
        auto.Velocity = new Vector3(3f, 0f, -40f);
        for (int i = 0; i < 180; i++) FlightModel.Step(ref auto, PilotInput.Autopilot, a, air, _t, Dt);
        HandlingStats rover = HandlingModel.Compute(VesselDesigns.Rover(_t), air, _t);
        var ride = FlightState.At(Basis.Identity);
        FlightModel.ToggleAssist(ref ride);
        ride.Velocity = new Vector3(0f, 0f, -10f);
        for (int i = 0; i < 600; i++) FlightModel.Step(ref ride, PilotInput.LetGo, rover, air, _t, Dt);
        Check(cruise.CruiseSpeed < 45f && Mathf.Abs(cruise.Velocity.Z + cruise.CruiseSpeed) < 1e-3f && auto.Velocity.IsEqualApprox(new Vector3(3f, 0f, -40f)) && ride.Velocity == Vector3.Zero,
            $"assist off: cruise trims and holds ({-cruise.Velocity.Z:F1} m/s after half a second of S), the autopilot holds course on a planet, a hover vessel still brakes on its plates");
    }

    /// <summary>Average acceleration over the first 0.25 s from rest along one direction.</summary>
    float SimulateAccel(IVesselStructure v, FlightConditions where, Vector3 dir, bool boost)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        for (int i = 0; i < 15; i++) FlightModel.Step(ref state, PilotInput.Hands(dir, boost: boost), s, where, _t, Dt);
        return state.Velocity.Length() / (15 * Dt);
    }

    float SimulateTurn(IVesselStructure v, FlightConditions where, float seconds = 2f)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        for (int i = 0; i < seconds * 60f; i++) FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, new Vector3(0f, 1f, 0f)), s, where, _t, Dt);
        return Mathf.RadToDeg(state.AngularVelocity.Y);
    }

    /// <summary>How long it takes from rest to its full turn rate, seconds, then to rest again once the stick is let go, and how far it turns in that, degrees.</summary>
    (float Gather, float Stop, float On) TimeTurn(IVesselStructure v, FlightConditions where)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        float full = Mathf.DegToRad(s.TurnRate), on = 0f;
        int gather = 0, stop = 0;
        while (gather < 600 && state.AngularVelocity.Y < full - 1e-4f) { FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, new Vector3(0f, 1f, 0f)), s, where, _t, Dt); gather++; }
        while (stop < 600 && state.AngularVelocity.Y > 1e-4f) { FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, Vector3.Zero), s, where, _t, Dt); on += state.AngularVelocity.Y * Dt; stop++; }
        return (gather * Dt, stop * Dt, Mathf.RadToDeg(on));
    }

    /// <summary>At its full turn rate, the stick thrown hard over the other way: the seconds to rest, then those to the full rate that way.</summary>
    (float Stopped, float Round) TurnBack(IVesselStructure v, FlightConditions where)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        float full = Mathf.DegToRad(s.TurnRate);
        state.AngularVelocity = new Vector3(0f, full, 0f);
        int rest = 0, round = 0;
        while (rest < 600 && state.AngularVelocity.Y > 1e-4f) { FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, new Vector3(0f, -1f, 0f)), s, where, _t, Dt); rest++; }
        while (round < 600 && state.AngularVelocity.Y > -full + 1e-4f) { FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, new Vector3(0f, -1f, 0f)), s, where, _t, Dt); round++; }
        return (rest * Dt, round * Dt);
    }

    /// <summary>Half a turn steered as an autopilot does (<see cref="HandlingStats.Toward"/>): how far past the heading it swings, degrees, and when it is within a degree of it for good, seconds.</summary>
    (float Past, float Took) HalfTurn(IVesselStructure v, FlightConditions where)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        float left = Mathf.Pi, past = 0f, took = 0f, full = Mathf.DegToRad(s.TurnRate);
        for (int i = 1; i <= 900; i++)
        {
            FlightModel.Step(ref state, PilotInput.Hands(Vector3.Zero, new Vector3(0f, Mathf.Clamp(s.Toward(left, 1.6f) / full, -1f, 1f), 0f)), s, where, _t, Dt);
            left -= state.AngularVelocity.Y * Dt;
            past = Mathf.Max(past, -left);
            if (Mathf.Abs(left) > Mathf.DegToRad(1f)) took = i * Dt;
        }
        return (Mathf.RadToDeg(past), took);
    }

    /// <summary>The fastest it gets from rest at full throttle in two minutes, and how long it takes to come within 1 % of its top speed, s.</summary>
    (float Max, float Seconds) SimulateTopSpeed(IVesselStructure v, FlightConditions where, bool boost)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        var state = FlightState.At(Basis.Identity);
        float max = 0f, seconds = float.PositiveInfinity;
        for (int i = 0; i < 60 * 120; i++)
        {
            FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward, boost: boost), s, where, _t, Dt);
            max = Mathf.Max(max, state.Velocity.Length());
            if (float.IsInfinity(seconds) && max >= s.TopSpeed * 0.99f) seconds = (i + 1) * Dt;
        }
        return (max, seconds);
    }

    /// <summary>
    /// From top speed, let go. Assist brakes at max(reverse thrust / mass, floor) and eases out
    /// the last part, so the expected time is the linear part plus the exponential tail.
    /// </summary>
    void CheckStop(VesselLoadout v, FlightConditions where)
    {
        HandlingStats s = HandlingModel.Compute(v, where, _t);
        float v0 = s.TopSpeed;
        float brake = Mathf.Max(s.Accel(Direction.Back), _t.Assist.MinBrake);
        float knee = brake / _t.Assist.EaseRate;
        float expected = (v0 - knee) / brake + Mathf.Log(knee / _t.Assist.StopBelow) / _t.Assist.EaseRate;

        var state = FlightState.At(Basis.Identity);
        state.Velocity = new Vector3(0f, 0f, -v0);
        float time = 0f, last = v0;
        bool overshoot = false, monotonic = true;
        while (state.Velocity.Z != 0f && time < 60f)
        {
            FlightModel.Step(ref state, PilotInput.LetGo, s, where, _t, Dt);
            time += Dt;
            float forward = -state.Velocity.Z;
            overshoot |= forward < 0f;
            monotonic &= forward <= last + 1e-5f;
            last = forward;
        }
        Check(time <= expected + 2f * Dt && !overshoot && monotonic,
            $"{v.Name}: let go at {v0:F0} m/s and assist stops it in {time:F2} s (expected {expected:F2} s at {brake:F1} m/s²), no overshoot");
    }

    void CheckBoostCooldown(HandlingStats s, FlightConditions where)
    {
        var state = FlightState.At(Basis.Identity);
        float max = 0f;
        int boostedTicks = 0, ticks = (int)((_t.Boost.Duration + 0.5f) / Dt);
        for (int i = 0; i < ticks; i++)
        {
            FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward, boost: true), s, where, _t, Dt);
            if (state.Boosting) boostedTicks++;
            max = Mathf.Max(max, state.Velocity.Length());
        }
        bool burstEnded = !state.Boosting && boostedTicks <= (int)(_t.Boost.Duration / Dt) + 1;
        FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward, boost: true), s, where, _t, Dt);
        bool refused = !state.Boosting; // held through the cooldown: nothing
        for (int i = 0; i < (int)(_t.Boost.Cooldown / Dt) + 2; i++)
            FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward), s, where, _t, Dt);
        FlightModel.Step(ref state, PilotInput.Hands(Vector3.Forward, boost: true), s, where, _t, Dt);
        Check(burstEnded && refused && state.Boosting && max <= s.TopSpeed + 1e-3f,
            $"boost lasts {_t.Boost.Duration} s, is refused during its {_t.Boost.Cooldown} s cooldown, fires again after it, and never passes top speed");
    }

    /// <summary>
    /// Combat is dodging: a small vessel must strafe more than its own length in the time a
    /// capital gun's 300 m/s shot takes to cross 1000 m. Checked from 70 m/s forward flight.
    /// </summary>
    void CheckJink(VesselLoadout v, HandlingStats s, FlightConditions where)
    {
        float length = v.Blocks.Max(b => b.Center.Z + b.Size.Z / 2f) - v.Blocks.Min(b => b.Center.Z - b.Size.Z / 2f);
        float Dodge(float seconds, bool boost)
        {
            var state = FlightState.At(Basis.Identity);
            state.Velocity = new Vector3(0f, 0f, -s.TopSpeed);
            float x = 0f;
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
            {
                FlightModel.Step(ref state, PilotInput.Hands(Vector3.Right, boost: boost), s, where, _t, Dt);
                x += state.Velocity.X * Dt;
            }
            return x;
        }
        float flight = 1000f / 300f, worst = 800f / 350f;
        float plain = Dodge(flight, false), boosted = Dodge(flight, true), tight = Dodge(worst, false);
        Check(plain > length && tight > length,
            $"jink: strafing, the {length:F1} m fighter moves {plain:F0} m sideways ({boosted:F0} m with boost) while a 300 m/s shot crosses 1000 m ({flight:F2} s); {tight:F0} m against 350 m/s at 800 m ({worst:F2} s)");
    }
}
