using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using Slice.Surface;
using Slice.Vessels;
using Direction = ShipHandling.Handling.Direction;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Why a climb off a surface stopped (T7.24): watched from the ground up by whoever flies it (<see cref="Harness.Climb"/>, and the
/// scenes that climb in their own way), a tick at a time. Ten seconds with no metre gained is a stall: it prints what was true as
/// the craft stopped rising and what is true now, with every reason it can name, and in a run with a window saves the view
/// (climb-N-stall.png, beside the failures' pictures). A climb that ends short of orbit prints the same once more, and is seen from
/// outside too (climb-N-outside.png). It prints and pictures only: the caller's own check or throw is the failure, and nothing here
/// waits longer, tries again or changes the climb.
/// </summary>
public sealed class ClimbStall
{
    /// <summary>A climb rises: less than this gained, m, over <see cref="Stalled"/> ticks is a stall; the state is read at <see cref="Stopped"/>, as it stops.</summary>
    const float Rise = 1f;
    const int Stopped = 60, Stalled = 600;

    /// <summary>The stalls told in full, and the changes on the way up told (the latest).</summary>
    const int MostStalls = 3, MostChanges = 16;

    /// <summary>How far over the craft the way up is felt for what blocks it, m.</summary>
    const float Over = 0.5f;

    /// <summary>What must hold for a craft to climb, or stops it, a flag each: when one changed on the way up is told with the stall.</summary>
    [Flags]
    enum Fact
    {
        None = 0, SleeperAlive = 1, Seated = 2, Pilot = 4, SpaceHeld = 8, FlightMode = 16, Powered = 32, BrownedOut = 64, KeyedIn = 128, Landed = 256, Tossed = 512,
    }

    static int _climbs;

    readonly Game.Game _game;
    readonly Vessel _ship;
    readonly string _name = $"climb-{++_climbs}";
    readonly List<string> _changes = new();
    readonly float _from;
    int _ticks, _changed, _still, _stalls;
    float _best;
    Fact _was;
    string _asItStopped;

    /// <summary>From where it stands, by the craft the sleeper sits in now (<paramref name="ship"/>: the one meant to climb, if it isn't sure they do).</summary>
    public ClimbStall(Game.Game game, Vessel ship = null)
    {
        _game = game;
        _ship = ship ?? game.Survivor?.Seated;
        if (_ship == null) return;
        _from = _best = _ship.Body.InParentPosition.Y;
        _was = Facts();
    }

    Body Body => _ship.Body;
    SurfaceZone World => _ship.Zone;
    float Cap => World.Physics.Zone.Ceiling;

    /// <summary>A tick of the climb, still under the cap.</summary>
    public void Tick()
    {
        if (_ship == null || _game.InOrbit) return;
        _ticks++;
        Fact now = Facts();
        if (now != _was)
        {
            _changed++;
            _changes.Add($"{When} {string.Join(", ", Names(now & ~_was).Select(f => $"+{f}").Concat(Names(_was & ~now).Select(f => $"-{f}")))}");
            if (_changes.Count > MostChanges) _changes.RemoveAt(0);
            _was = now;
        }
        if (Body.InParentPosition.Y >= _best + Rise)
        {
            _best = Body.InParentPosition.Y;
            _still = 0;
            _asItStopped = null;
            return;
        }
        _still++;
        if (_still == Stopped) _asItStopped = $"{When}, as it stopped rising: {State()}";
        if (_still != Stalled || ++_stalls > MostStalls) return;
        Tell($"stalled, not a metre gained in {Stalled / 60} s");
        Checks.Shot($"{_name}-stall{(_stalls > 1 ? _stalls.ToString() : "")}");
    }

    /// <summary>The climb given up: short of orbit, its state then, and in a run with a window a look at the craft from outside.</summary>
    public IEnumerable<int> End()
    {
        if (_game.InOrbit) yield break;
        if (_ship == null)
        {
            GD.Print($"  ({_name}: no climb: the sleeper is in no craft's seat{(_game.Suit?.Dead == true ? $", dead ({_game.Suit.Vitals.LastDamage})" : "")}, in {_game.Zone.Name})");
            yield break;
        }
        Tell("ended short of orbit");
        if (Checks.FailShots == null) yield break;
        Checks.Shot($"{_name}-end");
        // From outside, over its shoulder, near enough to see what it touches; the view given back after.
        Transform3D? view = _game.FixedCamera;
        Vector3 at = Body.InParentPosition.ToGodot(), eye = at + new Vector3(9f, 7f, 11f);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
        for (int i = 0; i < 20; i++) yield return 0;
        Checks.Shot($"{_name}-outside");
        _game.FixedCamera = view;
    }

    string When => $"{_ticks / 60f:F1} s, {Body.InParentPosition.Y:F1} m up";

    static IEnumerable<Fact> Names(Fact of) => Enum.GetValues<Fact>().Where(f => f != Fact.None && of.HasFlag(f));

    Fact Facts()
    {
        Fact f = Fact.None;
        void Is(bool so, Fact fact) { if (so) f |= fact; }
        Is(!_game.Suit.Dead, Fact.SleeperAlive);
        Is(_game.Survivor.Seated == _ship, Fact.Seated);
        Is(_ship.Roles.Pilot == Vessel.Player, Fact.Pilot);
        Is(_game.Controls.IsHeld(Key.Space), Fact.SpaceHeld);
        Is(_ship.Structure.Mode == CoreMode.Flight, Fact.FlightMode);
        Is(_ship.Powered, Fact.Powered);
        Is(_ship.Power.Brownout, Fact.BrownedOut);
        Is(_ship.Held, Fact.KeyedIn);
        Is(_ship.Controller?.Frozen == true, Fact.Landed);
        Is(Body.Tossed > 0f, Fact.Tossed);
        return f;
    }

    void Tell(string what)
    {
        GD.Print($"  ({_name}: the {_ship.Name} {what}, off {World.Name}: {string.Join("; ", Reasons())})");
        if (_asItStopped != null) GD.Print($"  ({_name}, {_asItStopped})");
        _asItStopped = null; // told once
        GD.Print($"  ({_name}, {When}, now: {State()})");
        GD.Print($"  ({_name}, what changed on the way up, from {_from:F1} m{(_changed > _changes.Count ? $" (the last {_changes.Count} of {_changed})" : "")}: {(_changes.Count == 0 ? "nothing" : string.Join("; ", _changes))}; true now: {string.Join(", ", Names(_was))})");
    }

    // ---- The reasons ------------------------------------------------------------------------------

    /// <summary>Every reason it isn't climbing that its state shows; one is seldom alone.</summary>
    List<string> Reasons()
    {
        var why = new List<string>();
        Slice.Player.Suit suit = _game.Suit;
        if (suit.Dead) why.Add($"the sleeper is DEAD ({suit.Vitals.LastDamage}): nobody flies it, and no crossing into orbit is looked for");
        else if (_game.Survivor.Seated != _ship) why.Add($"the sleeper is NOT SEATED in it ({_game.Survivor.Seated?.Name ?? "in no seat"})");
        else if (_ship.Roles.Pilot != Vessel.Player) why.Add($"the sleeper doesn't hold the pilot role ({_ship.Roles.Pilot ?? "nobody"} does)");
        else if (!_game.Controls.IsHeld(Key.Space)) why.Add("Space isn't held");
        if (_ship.Structure.Mode != CoreMode.Flight) why.Add($"it is in {_ship.Structure.Mode} Mode");
        if (Body.InParentPosition.Y >= Cap - 0.5f)
        {
            if (_game.Orbit?.Ready != true) why.Add($"it is at the cap and the ORBIT ISN'T READY ({(_game.Orbit == null ? "not begun" : "being made")})");
            else if (!suit.Dead) why.Add($"it is at the cap, the orbit ready, and NO CROSSING is made ({_game.Worlds.Ledger.Trouble ?? "the ledger names no trouble"})");
        }
        StructurePowerFacts(why);
        if (_ship.Held) why.Add($"it is KEYED INTO THE GROUND ({(_ship.Lifting == null ? "held, nothing cut free yet" : $"lift-off {_ship.Lifting.Phase}, {_ship.Lifting.Climbed:F1} m climbed")})");
        if (Tilt > 45f) why.Add($"it is TILTED {Tilt:F0}°, so Space pushes it sideways");
        if (Body.Tossed > 0f) why.Add($"the WEATHER has it ({Body.Tossed:F1} s more)");
        if (Body.Broken) why.Add("its hull is broken");
        List<string> over = Met(Vector3.Up * Over, blocking: true);
        if (over.Count > 0) why.Add($"SOMETHING IS IN ITS WAY UP: {string.Join(", ", over)}");
        if (why.Count == 0) why.Add("no reason its state shows");
        return why;
    }

    void StructurePowerFacts(List<string> why)
    {
        var p = _ship.Power;
        if (!_ship.PowerOn) why.Add("its power is switched off");
        else if (p.Brownout) why.Add($"it is BROWNED OUT: its bank ran to nothing and holds {p.ChargeMJ:F1} of the {p.CapacityMJ * p.Rules.BrownoutEnds:F1} MJ that ends it, making {p.OutputMW:F2} MW");
        else if (!_ship.Powered) why.Add("it has NO POWER: no charge, and nothing making any");
        if (_ship.Controller is { Stats.CanLiftOff: false } c) why.Add($"it CAN'T LIFT: {c.Stats.LiftWarning}");
    }

    float Tilt => Mathf.RadToDeg(N.Vector3.Transform(N.Vector3.UnitY, Body.InParentRotation).ToGodot().AngleTo(Vector3.Up));

    // ---- The state ------------------------------------------------------------------------------------

    string State()
    {
        VesselController c = _ship.Controller;
        var p = _ship.Power;
        var suit = _game.Suit;
        var stats = _ship.Stats;
        Vector3 at = Body.InParentPosition.ToGodot(), v = Body.InParentVelocity.ToGodot();
        float g = World.Physics.Zone.Strength, weight = Body.Mass * g;
        string Of(ForceKind k) => (Body.LastForce(k) / MathF.Max(weight, 1f)).ToGodot().ToString("F2");
        var jets = _ship.Structure.Devices().Where(d => _ship.Structure.TypeOf(d.block).IsThruster && Vessel.PushOf(d.block) == Direction.Up).ToList();
        bool chair = _ship.Chair is Int3 at0 && _ship.Structure.TryGetBlock(at0, out _, out Block b) && !b.Broken && !b.Off;
        return string.Join(" | ", new[]
        {
            $"where: {at.Y - World.Grounds.Natural(at.X, at.Z):F1} m over the ground, {Cap - at.Y:F1} m under the cap ({Cap:F0} m) at {at.ToString("F1")}, orbit {(_game.Orbit == null ? "not begun" : _game.Orbit.Ready ? "ready" : "being made")}, {_game.Spaceflight.TicksHeldAtCap} ticks held at the cap",
            $"moving {v.ToString("F2")} m/s, tilted {Tilt:F0}°, forces in its weights: thrust {Of(ForceKind.Thrust)}, weather {Of(ForceKind.Weather)}, contact {Of(ForceKind.Contact)}, water {Of(ForceKind.Water)}",
            $"core {(_ship.Structure.Core == null ? "NONE" : $"in {_ship.Structure.Mode} Mode")}, {Body.Motion}, {(_ship.Held ? "keyed in" : "not keyed in")}{(_ship.Lifting != null ? $" (lift-off {_ship.Lifting.Phase})" : "")}, landed {c?.Frozen}, settling {c?.Settling}, gear attached {c?.Gear?.Attached}, on floor {Body.OnFloor}, parked on {Body.ParkedOn?.Label ?? "nothing"}",
            $"power {(_ship.Powered ? "on" : p.Brownout ? "BROWNED OUT" : "NONE")}: bank {p.ChargeMJ:F1} of {p.CapacityMJ:F0} MJ giving {p.BankMW:F2} MW at most, asked {p.DrawMW:F2} MW, made {p.OutputMW:F2} of {p.GeneratorMW:F2} MW{(p.GeneratorsPaused ? " (paused)" : "")}, fuel {p.FuelUnits:F0} units, lift gets {p.Held:P0} and the rest {p.Supply:P0}, the clock at {_game.ClockScale:F1}x",
            $"seat {(chair ? "working" : "BROKEN OR OFF")}, {jets.Count(j => !j.block.Broken && !j.block.Off)} of {jets.Count} lift thrusters working",
            $"lift {stats?.UpwardThrust:F0} kN against {stats?.Weight:F0} kN of weight ({Body.Mass / 1000f:F1} t at {g:F1} m/s²), at the power it gets can lift {c?.Stats.CanLiftOff}, the console says {c?.ConsoleMessage ?? "nothing"}{(c?.ConsoleMessage != null ? $" ({c.ConsoleMessageAge:F0} s ago)" : "")}, {_ship.ModeWarning ?? "its mode lacks nothing"}",
            $"touches {Listed(Met(Vector3.Zero, blocking: false))}; over it within {Over:F1} m {Listed(Met(Vector3.Up * Over, blocking: true))}",
            $"the sleeper {(suit.Dead ? $"DEAD ({suit.Vitals.LastDamage})" : $"alive ({suit.Vitals.Health:F0} health, body {suit.Vitals.BodyTemperature:F1} °C, air {suit.OxygenShare:P0}{(suit.Vitals.Spared ? ", god mode" : "")})")}, {(_game.Survivor.Seated == _ship ? "seated" : "NOT SEATED")}, pilot {_ship.Roles.Pilot ?? "nobody"}, Space {(_game.Controls.IsHeld(Key.Space) ? "held" : "not held")}",
        });
    }

    static string Listed(List<string> met) => met.Count == 0 ? "nothing" : string.Join(", ", met);

    // ---- What it touches -------------------------------------------------------------------------------

    /// <summary>
    /// What the hull meets on a move from where it stands (none: what it touches), each named once with whose it is: asked of the
    /// engine as the hull's own sweep asks (<see cref="HullBinding"/>), without moving it. <paramref name="blocking"/>: only what faces down
    /// onto it, so not the ground it stands on.
    /// </summary>
    List<string> Met(Vector3 move, bool blocking)
    {
        var met = new List<string>();
        if (_ship.Binding is not HullBinding { Hull: { } hull } || !hull.IsInsideTree()) return met;
        KinematicCollision3D hit = hull.MoveAndCollide(move, true, hull.SafeMargin, true, 16);
        for (int k = 0; k < (hit?.GetCollisionCount() ?? 0); k++)
        {
            Vector3 n = hit.GetNormal(k), off = hit.GetPosition(k) - Body.InParentPosition.ToGodot();
            if (blocking && n.Y > -0.1f) continue;
            string what = NameOf(hit, k);
            if (!met.Exists(m => m.StartsWith(what, StringComparison.Ordinal))) met.Add($"{what} at {off.ToString("F1")} from it, facing {n.ToString("F1")}, {hit.GetDepth() * 100f:F1} cm deep");
        }
        return met;
    }

    string NameOf(KinematicCollision3D hit, int k)
    {
        GodotObject o = hit.GetCollider(k);
        if (World.Host.BodyOf(o) is { } body) return $"{body.Kind} '{body.Label}'";
        if (o is Node n) return $"{GodotQuery.SurfaceOf(o)} {(World.IsAncestorOf(n) ? World.GetPathTo(n) : n.GetPath())}";
        if (hit.GetColliderId(k) != 0) return "a node freed this tick";
        // Made on the physics server alone: the flora's, a shape a trunk, a boulder or a crown.
        Rid rid = hit.GetColliderRid(k);
        int shape = hit.GetColliderShapeIndex(k);
        FloraSolid solid = default;
        bool standing = World.Streamer?.SolidHit(rid, shape, out solid) == true;
        if (solid.Extents == Vector3.Zero) return $"{GodotQuery.SurfaceOf(rid)} with no node (body {rid.Id}, shape {shape})";
        bool gives = World.TreeAt(GodotQuery.PartOf(GalHack.Physics.Surface.Flora, rid, shape), out _);
        return $"{solid.Kind} {solid.Id} ({(solid.IsTrunk ? "trunk" : solid.IsCanopy ? "crown" : "rock or limb")}, half {solid.Extents.ToString("F1")} m{(standing ? "" : ", FELLED")}, {(gives ? "breaks" : "never breaks")})";
    }
}
