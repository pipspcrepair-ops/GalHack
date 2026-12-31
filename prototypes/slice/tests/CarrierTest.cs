using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using ShipHandling.Handling;
using Slice.Orbit;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft in an open bay is its carrier's, whether anything holds it up there or not (T2.7 slice 2, piece 3; ARCHITECTURE.md section 2), on a
/// fresh random world, or in space (<c>--start=orbit</c>). A carrier as big as a frigate, its bay's mouth open or spanned by a force field:
/// - three scouts stand in it, one full of ore, one with a sleeper at its controls: theirs throughout, landed, lifting off, flying and turning hard, the field up and down;
/// - a fourth flies in, hangs ten seconds in the mouth, meets a wall and a parked one, is taken along as the carrier moves off, sets down, and flies out: in once, out once;
/// - a loose piece drifts in, a beam tips off a craft that stands in there, and one of the three is cut in half where it stands;
/// - one goes right through another craft's bay at speed, its own velocity untouched;
/// - and two carriers fly alongside, a craft standing out of each.
///
/// <c>--part=bay,through,alongside</c>: only those.
///
/// Run: tools\test.ps1 -Scene res://tests/CarrierTest.tscn (-Extra '--start=moon' or '--start=orbit'; -Window saves a picture from outside its mouth.)
/// </summary>
public partial class CarrierTest : BayTest
{
    protected override double WatchdogMinutes => 25;

    /// <summary>What it plays: <c>--part=bay,through</c>; <see cref="LeaveTest"/>, what leaves her.</summary>
    protected virtual string Parts => "bay,through,alongside";

    Vessel _carrier;
    Room _room;
    /// <summary>The middles of its bay's lanes and rows, m, and how high in it a craft flies.</summary>
    float _lane, _row, _high;
    readonly List<Stands> _stands = new();

    /// <summary>One that stands in the bay, and what was seen of it since it was last looked at.</summary>
    sealed class Stands
    {
        public Vessel V;
        public N.Vector3 At;
        public float Moved;
        public int Lost;
    }

    readonly List<(Body Body, Body From, Body Into)> _crossed = new();
    readonly List<ImpactInfo> _hits = new();

    /// <summary>All that the craft flown in and out draws, by its nodes, those of them that have left the tree since, and the longest tick of the shared module in which it changed hands, ms (what it draws is written, and handed over, at that step's end).</summary>
    readonly HashSet<ulong> _draws = new();
    readonly HashSet<Node> _left = new();
    double _crossing;
    int _changes;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(Play.Game);
        if (Zone.Weather.Sim is { } sim) sim.FrontsOff = true;
        Harness.Spare(Play.Game, "craft are the subject, not the body");
        Play.Game.FreePower = true;
        GD.Print("  (setup: free power for the sleepers' craft, as in Creative, and their banks kept full)");
        bool space = Zone is OrbitZone;
        if (space) _site = Play.Game.Survivor.WorldFeet + new Vector3(0f, 80f, 160f);
        else
        {
            _site = Play.FlatSpot(Play.Game.Survivor.WorldFeet, 70f, span: 24f);
            GD.Print($"  (set-up: {Playthrough.Clearing(Zone, _site, 45f)} trees and boulders felled round {_site})");
            GD.Print($"  (set-up: the site {_site}; gravity {Gravity:F1} m/s2)");
            foreach (int x in StandAt(Play.Game, _site + new Vector3(34f, 0f, 0f))) yield return x;
            if (FailShots != null) foreach (int x in Harness.Noon(Zone)) yield return x;
        }
        void Went(Body b, Body from) => _crossed.Add((b, from, b.Frame));
        void Met(ImpactInfo i) => _hits.Add(i);
        void Left(Node n)
        {
            if (_draws.Contains(n.GetInstanceId())) _left.Add(n);
        }
        GetTree().NodeRemoved += Left;
        Zone.Physics.Crossed += Went;
        Zone.Physics.Impact += Met;
        string[] parts = (Arg("part") ?? Parts).Split(',');
        if (parts.Contains("bay")) foreach (int x in Bay(space)) yield return x;
        if (parts.Contains("through")) foreach (int x in Through()) yield return x;
        if (parts.Contains("leaves") && !space) foreach (int x in Leaves()) yield return x;
        if (parts.Contains("alongside")) foreach (int x in Alongside()) yield return x;
        Zone.Physics.Crossed -= Went;
        Zone.Physics.Impact -= Met;
        GetTree().NodeRemoved -= Left;
    }

    // ---- Hands ---------------------------------------------------------------------------------

    /// <summary>A while of play, what stands in the bay watched.</summary>
    IEnumerable<int> Watch(float seconds, Action each = null, Func<bool> until = null)
    {
        for (int i = 0; i < Ticks(seconds) && until?.Invoke() != true; i++)
        {
            each?.Invoke();
            int changes = _crossed.Count;
            yield return 0;
            if (_draws.Count > 0 && _crossed.Skip(changes).Any(c => c.Body.Tag is BodyBinding { Drawn: { } d } && _draws.Contains(d.GetInstanceId()))) (_crossing, _changes) = (Math.Max(_crossing, Zone.Host.LastStepMs), _changes + 1);
            foreach (Vessel v in Zone.Vessels) if (v.Structure.Core != null) v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (Stands s in _stands)
            {
                if (s.V.Body.Frame != _carrier.Body || s.V.Body.DockedTo != _carrier.Body) s.Lost++;
                s.Moved = MathF.Max(s.Moved, N.Vector3.Distance(s.V.Body.InParentPosition, s.At));
            }
        }
    }

    void Again()
    {
        _hits.Clear();
        foreach (Stands s in _stands) (s.At, s.Moved, s.Lost) = (s.V.Body.InParentPosition, 0f, 0);
    }

    /// <summary>Whether all that stand in the bay have been the carrier's on every tick, held where they stand, with their weight in its.</summary>
    /// <param name="beside">what else is in it: its weight counts</param>
    void Theirs(string how, params Vessel[] beside)
    {
        float mass = _stands.Select(s => s.V).Concat(beside).Sum(v => v.Body.Mass + v.Body.Carried), carried = _carrier.Body.Carried;
        int lost = _stands.Max(s => s.Lost);
        float moved = _stands.Max(s => s.Moved);
        var hurt = _hits.Where(i => i.Damage > 0f && _stands.Any(s => s.V.Body == i.Body || s.V.Body == i.Other)).ToList();
        Check(lost == 0 && moved < 0.02f && MathF.Abs(carried - mass) < 1f && hurt.Count == 0,
            $"the craft in its bay are the carrier's all the while, {how} ({_stands.Count} of them{(beside.Length > 0 ? $" and {beside.Length} more in it" : "")}; {lost} ticks not its, {moved * 1000f:F0} mm moved at most; {carried / 1000f:F1} t in it of theirs {mass / 1000f:F1} t; {hurt.Count} hit hard{string.Concat(hurt.Take(3).Select(i => $", {i.Body.Label} on {i.Other?.Label ?? "no body"} at {i.Speed:F1} m/s for {i.Damage:F1}"))})");
        Again();
    }

    /// <summary>Flown by the stick to a place in the carrier's axes, its middle there, no faster past the carrier than this.</summary>
    void Steer(Vessel v, N.Vector3 to, float speed)
    {
        N.Vector3 want = MathX.LimitLength(to - Middle(v), speed);
        want = v.Body.Frame == _carrier.Body ? MathX.Unrotate(v.Body.InParentRotation, want)
            : MathX.Unrotate(v.Body.WorldRotation, _carrier.Body.WorldPointVelocity(v.Body.WorldCenterOfMass) + Riding.DirectionToWorld(_carrier.Body, want));
        float top = v.Stats.TopAt(new FlightConditions(Gravity, Zone.Physics.Zone.InAtmosphere(v.Body.WorldPosition) || v.Body.Frame != null));
        v.Flight.Input = PilotInput.Hands((want / MathF.Max(top, 1f)).ToGodot());
    }

    /// <summary>Its middle, in the carrier's axes.</summary>
    N.Vector3 Middle(Vessel v) => _carrier.Body.FromWorld(v.Body.WorldCenterOfMass);

    IEnumerable<int> FlyTo(Vessel v, N.Vector3 to, float speed, float seconds, Action each = null) =>
        Watch(seconds, () => { Steer(v, to, speed); each?.Invoke(); }, () => N.Vector3.Distance(Middle(v), to) < 0.15f);

    /// <summary>The carrier keeps the speed it has, or doesn't: with nobody at the controls it slows to a stop (its flight assist).</summary>
    void Cruise(bool on)
    {
        if (_carrier.Flight.State.Cruise != on) _carrier.Flight.ToggleCruise();
    }

    List<Body> Gone(Vessel v) => _crossed.Where(c => c.Body == v.Body).Select(c => c.Into).ToList();
    static string Said(List<Body> into) => into.Count == 0 ? "nowhere" : string.Join(", then ", into.Select(b => b?.Label ?? "the world"));

    /// <summary>Where its centre of mass is over the fourth place, facing in: its length, not its mass, in the middle of that place, clear of the one behind.</summary>
    N.Vector3 Slot(Vessel v)
    {
        var (min, max) = v.Structure.Bounds();
        N.Vector3 off = (min.ToVector3() + max.ToVector3()) * 0.5f - v.Body.CenterOfMass;
        return new N.Vector3(_lane * 0.5f + off.X, _high, -_row * 0.5f + off.Z);
    }

    // ---- The carrier -----------------------------------------------------------------------------

    IEnumerable<int> Bay(bool space)
    {
        GD.Print("-- the carrier's bay --");
        var craft = new List<Vessel>();
        for (int i = 0; i < 4; i++) craft.Add(Vessel.Spawn(Zone, TestRows.Scout(Play.Game, Units.StandardGravity), (_site + new Vector3(40f * i - 60f, 120f, 0f)).ToNumerics(), 0f, landed: true));
        craft[1].Storage.Add("iron-ore", int.MaxValue / 4);
        int ore = (int)craft[1].Storage["iron-ore"];
        for (int i = 0; i < 5; i++) yield return 0;
        var (min, max) = craft[0].Structure.Bounds();
        int wide = max.X - min.X + 1, high = max.Y - min.Y + 1, along = max.Z - min.Z + 1;
        (_lane, _row) = (wide + 2, along + 3);
        _room = new Room((int)_lane + 1, high + 8, (int)_row + 1);
        Structure plan = Bay("Carrier", _room, through: false, legs: true, craft.Sum(v => v.Body.Mass) / 1000f, gyros: 12);
        var field = new ForceField(new Int3(-_room.Wide, 1, -_room.Long), new Int3(_room.Wide, _room.High, -_room.Long), 2, "force-field-t1") { Strength = ForceField.Full };
        BlockType emitter = ForceFields.Emitter(Cat);
        for (int i = 0; i < 4; i++) Building.Place(plan, field.Corner(i), Building.Make(plan, emitter, null, field.CornerRot(i)), Claim.None);
        plan.Fields.Add(field);
        plan.DirtyChunks.Clear();
        _carrier = Set(plan, _site + Vector3.Up * 6f, landed: !space);
        // Two at the back, a full one and one with a sleeper in it, and one at the front; the fourth's lane is the front's other half.
        var slots = new (Vessel V, float X, float Z)[] { (craft[0], -0.5f, -0.5f), (craft[1], -0.5f, 0.5f), (craft[2], 0.5f, 0.5f) };
        foreach (var (v, x, z) in slots) PutIn(v, _carrier, x * _lane, z * _row);
        Vessel fourth = craft[3];
        bool sat = Play.Game.Survivor.Sit(craft[2]);
        foreach (int x in Watch(2f)) yield return x;
        foreach (var (v, _, _) in slots) _stands.Add(new Stands { V = v });
        Again();
        GD.Print($"  {_carrier.Name}: {_carrier.Structure.Count} blocks, {_carrier.Body.Mass / 1000f:F0} t, its bay {2 * _room.Wide + 1} x {_room.High} x {2 * _room.Long + 1} m, three {craft[0].Name} in it ({string.Join(", ", slots.Select(s => $"{s.V.Body.Mass / 1000f:F0} t"))}), the field {(field.Holding ? "up" : "down")}, can lift {_carrier.Stats.CanLiftOff}");
        if (!sat || !field.Holding || !_carrier.Stats.CanLiftOff || slots.Any(s => !s.V.Controller.Frozen) || !space && !_carrier.Controller.Frozen)
        {
            Fail($"set-up: three craft landed in the bay of a carrier that can fly, a sleeper at the controls of one (seated {sat}, landed {string.Join(", ", slots.Select(s => s.V.Controller.Frozen))}, the carrier {_carrier.Controller.Frozen}, the field {field.Holding})");
            yield break;
        }

        foreach (int x in Watch(1f)) yield return x;
        Theirs($"{(space ? "adrift" : "landed")}, its field up");
        void Down(bool down)
        {
            if (down) field.Take(1e9f, 1e6f);
            else (field.Strength, field.Wait) = (ForceField.Full, 0f);
        }
        Down(true);
        foreach (int x in Watch(1f)) yield return x;
        Theirs($"{(space ? "adrift" : "landed")}, its field down ({(field.Holding ? "UP" : "down")})");
        foreach (int x in Watch(space ? 6f : 15f, () => _carrier.Flight.Input = PilotInput.Hands(Vector3.Up * 0.3f), () => !space && _carrier.Body.WorldPosition.Y > _site.Y + 110f)) yield return x;
        _carrier.Flight.Input = PilotInput.Station;
        foreach (int x in Watch(4f)) yield return x;
        Theirs($"lifting off ({_carrier.Body.WorldPosition.Y - _site.Y:F0} m up), its field down");
        Down(false);
        foreach (int x in Watch(1f)) yield return x;

        foreach (int x in Fourth(fourth, craft[0])) yield return x;
        if (Failures > 0) foreach (int x in Look(_carrier, _room, "carrier")) yield return x;

        // Turning hard, all four in it: round, and over on its side and back.
        float spin = 0f, leaned = 0f;
        void Lean() => leaned = MathF.Max(leaned, Mathf.RadToDeg(N.Vector3.Transform(N.Vector3.UnitY, _carrier.Body.WorldRotation).ToGodot().AngleTo(Vector3.Up)));
        foreach (int x in Watch(5f, () => { _carrier.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.3f, new Vector3(0f, 1f, 0f)); spin = MathF.Max(spin, _carrier.Body.WorldAngularVelocity.Length()); })) yield return x;
        foreach (int x in Watch(2f, () => { _carrier.Flight.Input = PilotInput.Hands(default, new Vector3(0f, 0f, 1f)); Lean(); })) yield return x;
        foreach (int x in Watch(2f, () => _carrier.Flight.Input = PilotInput.Hands(default, new Vector3(0f, 0f, -1f)))) yield return x;
        Cruise(false);
        _carrier.Flight.Input = PilotInput.Station;
        foreach (int x in Watch(4f)) yield return x;
        Theirs($"flying and turning hard ({Mathf.RadToDeg(spin):F0} degrees a second, leaned over {leaned:F0} at most)");
        Check((int)craft[1].Storage["iron-ore"] == ore && ore > 0 && Play.Game.Survivor.Seated == craft[2] && craft[2].Body.IsIn(_carrier.Body),
            $"what is in them is still in them (ore {craft[1].Storage["iron-ore"]:F0} of {ore}; the sleeper {(Play.Game.Survivor.Seated == craft[2] ? "at the controls" : "OUT OF THE CHAIR")})");

        foreach (int x in Out(fourth)) yield return x;
        foreach (int x in Drifts()) yield return x;
        foreach (int x in TipsOff()) yield return x;
        foreach (int x in Halved(craft[0])) yield return x;

        Play.Game.Survivor.StandUp();
        Play.Game.Survivor.PlaceOutside((_site + new Vector3(34f, 0.5f, 0f)).ToNumerics());
        _stands.Clear();
        foreach (Vessel v in Zone.Vessels.Where(v => v == _carrier || v.Body.IsIn(_carrier.Body) || craft.Contains(v)).OrderByDescending(v => v.Body.Depth).ToList()) Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>The fourth craft: in by the mouth, where it hangs; into a wall and into a parked one; taken along as the carrier moves off; and down.</summary>
    IEnumerable<int> Fourth(Vessel v, Vessel parked)
    {
        var (min, max) = v.Structure.Bounds();
        float along = max.Z - min.Z + 1, lane = _lane * 0.5f;
        _high = 0.5f + Feet(v) + 2.5f + v.Body.CenterOfMass.Y;
        N.Vector3 outside = new(lane, _high, -_room.Long - along - 8f), mouth = new(lane, _high, -_room.Long - 0.5f), slot = Slot(v);
        v.Controller.Place(v.Body, _carrier.Body.WorldPoint(outside), MathX.Heading(_carrier.Body.WorldRotation) + MathF.PI);
        v.Binding.Teleport();
        foreach (int x in Watch(0.5f, () => Steer(v, outside, 2f))) yield return x;
        _crossed.Clear();
        Again();
        foreach (Node n in v.Drawn.FindChildren("*", "", true, false).Prepend(v.Drawn)) _draws.Add(n.GetInstanceId());
        int hits = _hits.Count;
        foreach (int x in FlyTo(v, mouth, 4f, 15f)) yield return x;
        if (_hits.Skip(hits).Where(h => h.Body == v.Body || h.Other == v.Body).ToList() is { Count: > 0 } struck)
            GD.Print($"  (on its way to the mouth it met {string.Join("; ", struck.Take(4).Select(h => $"{(h.Body == v.Body ? h.Other : h.Body)?.Label ?? "nobody's"} ({h.Surface}) at {h.Speed:F1} m/s, {h.Point - _site.ToNumerics():F1} from the site's middle"))})");
        float off = 0f;
        foreach (int x in Watch(10f, () => { Steer(v, mouth, 4f); off = MathF.Max(off, N.Vector3.Distance(Middle(v), mouth)); })) yield return x;
        List<Body> went = Gone(v);
        Check(off < 0.5f && went.Count <= 1 && went.All(b => b == _carrier.Body), $"a craft hanging ten seconds in the bay's mouth, its middle on the line, changes hands once at most ({Said(went)}; {off:F2} m off the place it holds at most)");
        foreach (int x in FlyTo(v, slot, 4f, 15f)) yield return x;
        went = Gone(v);
        Check(went.Count == 1 && went[0] == _carrier.Body && v.Body.DockedTo == null, $"flown in and hanging in the bay on its own lift, it is the carrier's, and changed hands once ({Said(went)})");
        if (FailShots != null) foreach (int x in Look(_carrier, _room, "hanging")) yield return x;

        // Into the wall, and into the one parked beside.
        foreach (var (what, other, side) in new[] { ("a wall of the bay", _carrier, 1f), ("a craft parked in it", parked, -1f) })
        {
            _hits.Clear();
            ImpactInfo Hit() => _hits.FirstOrDefault(i => i.Body == v.Body && i.Other == other.Body || i.Other == v.Body && i.Body == other.Body);
            N.Vector3 bigs = _carrier.Body.WorldVelocity;
            foreach (int x in Watch(6f, () => Steer(v, slot + N.Vector3.UnitX * side * 20f, 4f), () => Hit() != null)) yield return x;
            float shoved = N.Vector3.Distance(_carrier.Body.WorldVelocity, bigs), room = v.Body.Mass / _carrier.Body.Mass * 8f;
            bool still = v.Body.Frame == _carrier.Body && (other == _carrier || other.Body.IsIn(_carrier.Body));
            Check(Hit() is { } h && h.Speed is > 2f and < 6f && h.Damage == 0f && shoved < room && still,
                $"flown gently into {what}, it meets it once and both are where they were, the carrier's ({(Hit() is { } i ? $"{i.Speed:F1} m/s, {i.Damage:F0} damage" : "IT MET NOTHING")}; the carrier shoved by {shoved:F2} m/s)");
            foreach (int x in FlyTo(v, slot, 4f, 8f)) yield return x;
            foreach (int x in Watch(3f, () => Steer(v, slot, 4f))) yield return x;
        }
        Again();

        // The carrier moves off with it hanging there.
        _hits.Clear();
        N.Vector3 from = _carrier.Body.WorldPosition;
        float drift = 0f;
        foreach (int x in Watch(20f, () => { _carrier.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.4f); v.Flight.Input = PilotInput.LetGo; drift = MathF.Max(drift, N.Vector3.Distance(Middle(v), slot)); },
                     () => _carrier.Body.WorldVelocity.Length() > 6f)) yield return x;
        Cruise(true);
        float speed = _carrier.Body.WorldVelocity.Length();
        int met = _hits.Count(i => i.Body == v.Body || i.Other == v.Body);
        Check(speed > 4f && drift < 0.5f && met == 0 && Gone(v).Count == 1, $"the carrier moves off and it hangs where it hung, its pilot's hands off the stick ({N.Vector3.Distance(from, _carrier.Body.WorldPosition):F0} m on, at {speed:F0} m/s; {drift:F2} m moved in the bay, {met} knocks)");

        foreach (int x in Watch(12f, () => v.Flight.Input = PilotInput.Hands(Vector3.Down * 0.05f), () => v.Controller.Gear.Attached || v.Body.OnFloor)) yield return x;
        foreach (int x in Watch(3f, () => v.Flight.Input = PilotInput.LetGo)) yield return x;
        v.Flight.Input = PilotInput.Station;
        foreach (int x in Watch(1f)) yield return x;
        Check(v.Controller.Frozen && v.Body.DockedTo == _carrier.Body && Gone(v).Count == 1, $"let down in the bay of the flying carrier it lands there, still the carrier's (landed {v.Controller.Frozen}, on {v.Body.DockedTo?.Label ?? "nothing"}, the carrier at {_carrier.Body.WorldVelocity.Length():F0} m/s)");
        Theirs("a fourth flying in beside them, the carrier under way", v);
        Harness.Gathered(Play.Game); // (four of them held)
        _stands.Add(new Stands { V = v });
        Again();
    }

    /// <summary>And out again, the carrier flying on.</summary>
    IEnumerable<int> Out(Vessel v)
    {
        _stands.RemoveAll(s => s.V == v);
        foreach (int x in Watch(20f, () => _carrier.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.4f), () => _carrier.Body.WorldVelocity.Length() > 4f)) yield return x;
        Cruise(true);
        float under = _carrier.Body.WorldVelocity.Length();
        _crossed.Clear();
        Again();
        var (min, max) = v.Structure.Bounds();
        N.Vector3 slot = Slot(v), outside = slot with { Z = -_room.Long - (max.Z - min.Z + 1) - 14f };
        foreach (int x in FlyTo(v, slot, 3f, 8f)) yield return x;
        foreach (int x in FlyTo(v, outside, 5f, 15f)) yield return x;
        List<Body> went = Gone(v);
        under = MathF.Min(under, _carrier.Body.WorldVelocity.Length());
        Check(went.Count == 1 && went[0] == null && v.Body.Frame == null && under > 3f, $"it lifts off and flies out of the mouth of the carrier under way ({under:F0} m/s): nobody's again, and changed hands once ({Said(went)})");
        Theirs("one flying out from among them");
        int back = _left.Count(n => IsInstanceValid(n) && n.IsInsideTree());
        Check(_draws.Count > 30 && _changes >= 2 && back == 0 && v.Drawn.IsInsideTree(),
            $"as it goes in and out nothing it draws leaves the drawn world ({back} of its {_draws.Count} nodes were taken out and put back; {_changes} ticks in which it changed hands, the module's whole step {_crossing:F2} ms at most, its drawing in it)");
        _draws.Clear();
        Cruise(false);
        _carrier.Flight.Input = PilotInput.Station;
        v.Flight.Input = PilotInput.Station;
        Zone.Remove(v);
        foreach (int x in Watch(4f)) yield return x;
        Again();
    }

    /// <summary>A lump with no core, thrown in at the mouth: the carrier's once its middle is in, and it lies on the floor.</summary>
    IEnumerable<int> Drifts()
    {
        var lump = new Structure(Cat) { Name = "Lump" };
        for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++) lump.Set(new Int3(x, y, z), Building.Make(lump, Cat.Type("iron-plated")));
        lump.DirtyChunks.Clear();
        var at = new N.Vector3(_lane * 0.5f, _room.High * 0.6f, -_room.Long - 3.5f);
        Vessel piece = Vessel.PutBack(Zone, lump, _carrier.Body.WorldPoint(at), _carrier.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        var node = (RigidBody3D)piece.Node;
        node.LinearVelocity = (_carrier.Body.WorldVelocity + Riding.DirectionToWorld(_carrier.Body, new N.Vector3(0f, 1f, 7f))).ToGodot();
        _crossed.Clear();
        _hits.Clear();
        foreach (int x in Watch(5f)) yield return x;
        N.Vector3 lies = Middle(piece);
        List<Body> went = Gone(piece);
        float still = piece.Body.InParentVelocity.Length();
        Check(went.Count == 1 && piece.Body.Frame == _carrier.Body && MathF.Abs(lies.X) < _room.Wide + 0.5f && MathF.Abs(lies.Z) < _room.Long + 0.5f && lies.Y is > 0f and < 3f && still < 0.3f,
            $"a loose piece that drifts in is the carrier's and comes to lie on the bay's floor, handed over once ({Said(went)}; at {lies}, {still:F2} m/s, {_hits.Count(i => i.Body == piece.Body || i.Other == piece.Body)} knocks told)");
        _hits.RemoveAll(i => i.Body == piece.Body || i.Other == piece.Body); // (thrown in, it may fall on one of them at 10 m/s: that blow is the throw's, and none of the bay's)
        Theirs("a loose piece among them", piece);
        Zone.Remove(piece);
        foreach (int x in Watch(0.5f)) yield return x;
        Again();
    }

    /// <summary>A beam that tips over the edge of a small craft's top, still that one's: its far end comes down on the bay's floor, not through it.</summary>
    IEnumerable<int> TipsOff()
    {
        var box = new Structure(Cat) { Name = "Box", Mode = CoreMode.Flight };
        for (int x = -1; x <= 1; x++) for (int y = 0; y < 3; y++) for (int z = -1; z <= 1; z++) if ((x, y, z) != (0, 1, 0)) box.Set(new Int3(x, y, z), Building.Make(box, Cat.Type("iron-plated")));
        box.SetCore(new Int3(0, 1, 0), Building.Make(box, Cat.CoreType), Claim.Sleepers);
        var beam = new Structure(Cat) { Name = "Beam" };
        for (int x = 0; x < 5; x++) beam.Set(new Int3(x, 0, 0), Building.Make(beam, Cat.Type("iron-plated")));
        box.DirtyChunks.Clear();
        beam.DirtyChunks.Clear();
        Vessel craft = Vessel.Spawn(Zone, box, (_site + Vector3.Up * 120f).ToNumerics(), 0f, landed: true);
        Riding.Move(craft.Body, _carrier.Body); // (put in in the carrier's own axes: it has leaned over)
        craft.Controller.PlaceLanded(craft.Body, new N.Vector3(_lane * 0.5f, 0.5f + Feet(craft) + 0.02f, -_row * 0.5f), 0f);
        craft.Binding.Teleport();
        foreach (int x in Watch(1f)) yield return x;
        bool stood = craft.Body.DockedTo == _carrier.Body;
        Vessel piece = Vessel.PutBack(Zone, beam, craft.Body.WorldPoint(new N.Vector3(-0.1f, 3.02f, 0f)), craft.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        Riding.Move(piece.Body, craft.Body);
        ((RigidBody3D)piece.Node).LinearVelocity = Vector3.Zero;
        _crossed.Clear();
        // The bay's floor is half a metre over its middle's cell.
        float Low() => new[] { -0.5f, 4.5f }.SelectMany(x => new[] { -0.5f, 0.5f }.SelectMany(y => new[] { -0.5f, 0.5f }.Select(z => new N.Vector3(x, y, z)))).Min(c => _carrier.Body.FromWorld(piece.Body.WorldPoint(c)).Y) - 0.5f;
        int rests = 0, took = 0;
        float deepest = 0f; // (while it is still the small craft's, too; the tick it lands on it may be that tick's fall into it)
        foreach (int x in Watch(12f, () => (rests, took, deepest) = (piece.Body.InParentVelocity.Length() < 0.2f && took > 60 ? rests + 1 : 0, took + 1, MathF.Min(deepest, Low())), () => rests > 30)) yield return x;
        float low = Low(), still = piece.Body.InParentVelocity.Length();
        Check(stood && piece.Body.IsIn(_carrier.Body) && low < 0.3f && deepest > -0.3f && still < 0.3f,
            $"a beam that tips off a craft standing in the bay comes down on the bay's floor and never goes through it ({(stood ? "" : "THE CRAFT ISN'T IN THE BAY; ")}its lowest corner {low:F2} m over it, {deepest:F2} at the lowest, {still:F2} m/s after {took / 60f:F1} s; it is in {piece.Body.Frame?.Label ?? "the world"}, and went to {Said(Gone(piece))})");
        Zone.Remove(piece);
        Zone.Remove(craft);
        foreach (int x in Watch(0.5f)) yield return x;
        Again();
    }

    /// <summary>One that stands in the bay cut through the middle: both halves are the carrier's from that tick and do no more than fall. One lies on the
    /// floor or on the other (and is that one's), or tips over the sill where the bay is open (28 Dec: a tail of 6 t, 9 m high, went out of it so).</summary>
    IEnumerable<int> Halved(Vessel v)
    {
        _stands.RemoveAll(s => s.V == v);
        Structure s = v.Structure;
        var (min, max) = s.Bounds();
        Int3 core = s.Core.Value;
        int cut = Enumerable.Range(min.Z + 2, Math.Max(1, max.Z - min.Z - 3)).Where(z => Math.Abs(z - core.Z) > 1).OrderBy(z => Math.Abs(2 * z - min.Z - max.Z)).First();
        float mass = v.Body.Mass, reach = MathF.Max(_room.Wide, _room.Long) + 1f;
        _crossed.Clear();
        _hits.Clear();
        var pieces = new List<Vessel>();
        float gone = 0f;
        foreach (Int3 p in s.Blocks().Where(b => b.pos.Z == cut).Select(b => b.pos).ToList())
        {
            if (!s.Has(p) || p == core) continue;
            RemoveResult r = Building.Remove(s, p, null);
            if (r.Status == RemoveStatus.Removed) foreach (Structure w in r.Wrecks) pieces.Add(v.Sever(w));
        }
        v.ApplyEdits();
        var stood = pieces.Append(v).ToDictionary(w => w, Middle);
        var was = new Dictionary<Vessel, N.Vector3>(stood);
        // How much faster a half goes in the bay than a fall from where it stood makes it: its middle by its places, whatever holds it, and the
        // pull it feels there (a ship under power has its own in it, in orbit too).
        float thrown = 0f;
        void Falls()
        {
            foreach (var (w, at) in stood)
            {
                if (!Zone.Vessels.Contains(w)) continue;
                N.Vector3 now = Middle(w);
                float fallen = MathF.Sqrt(2f * Zone.Physics.GravityAt(w.Body).Length() * MathF.Max(at.Y - now.Y, 0f));
                thrown = MathF.Max(thrown, N.Vector3.Distance(now, was[w]) * Engine.PhysicsTicksPerSecond - fallen);
                was[w] = now;
            }
        }
        yield return 0;
        Falls();
        gone = mass - v.Body.Mass - pieces.Sum(w => w.Body.Mass);
        bool atOnce = pieces.All(w => w.Body.Frame == _carrier.Body) && v.Body.Frame == _carrier.Body;
        foreach (int x in Watch(4f, Falls)) yield return x;
        var all = pieces.Append(v).Where(w => Zone.Vessels.Contains(w)).ToList();
        bool Tipped(Vessel w) => Middle(w).Z < -_room.Long - 0.5f; // (its middle past the sill of the mouth)
        bool OnTheOther(Body frame) => all.Any(w => w.Body == frame);
        bool inside = all.All(w => Tipped(w) || (w.Body.Frame == _carrier.Body || OnTheOther(w.Body.Frame)) && Middle(w) is var m && MathF.Abs(m.X) < reach && MathF.Abs(m.Z) < reach && m.Y > 0f);
        Check(pieces.Count > 0 && atOnce && inside && thrown < 1f && _crossed.All(c => all.All(w => w.Body != c.Body || Tipped(w)) || OnTheOther(c.Into) || c.Into == _carrier.Body),
            $"a craft cut in half where it stands in the bay: both halves are the carrier's from that tick and nothing throws them: they fall to its floor or on one another, or tip over its sill ({pieces.Count} piece(s) off it, {pieces.Sum(w => w.Body.Mass) / 1000f:F1} of {mass / 1000f:F1} t, {gone / 1000f:F1} t cut out; {thrown:F2} m/s more than a fall gives; {string.Join(", ", all.Select(w => $"{N.Vector3.Distance(Middle(w), stood[w]):F1} m on{(Tipped(w) ? ", out over the sill" : "")}"))}; {(atOnce ? "at once" : "NOT AT ONCE")}, {string.Join(", ", _crossed.Where(c => all.Any(w => w.Body == c.Body)).Select(c => $"{c.Body.Label} went to {c.Into?.Label ?? "the world"}"))})");
        Theirs("one of them cut in half", all.Where(w => w.Body.Frame == _carrier.Body).ToArray());
    }

    // ---- Right through ---------------------------------------------------------------------------

    /// <summary>A craft on its autopilot goes through another's bay, open at both ends, at speed: in once, out once, its velocity its own.</summary>
    IEnumerable<int> Through()
    {
        GD.Print("-- through a bay at speed --");
        Structure scout = TestRows.Scout(Play.Game, Units.StandardGravity);
        _room = Round(scout, 2, 4, 6);
        _carrier = Set(Bay("Tender", _room, through: true, legs: false, 0), _site + Vector3.Up * 40f, landed: false);
        Vessel v = Vessel.Spawn(Zone, scout, (_site + Vector3.Up * 90f).ToNumerics(), 0f, landed: false);
        foreach (int x in Watch(1f)) yield return x;
        var (min, max) = scout.Bounds();
        N.Vector3 middle = new((min.X + max.X) * 0.5f, 0f, 0f);
        var going = new N.Vector3(0f, 0f, -30f);
        float away = _room.Long + 25f, high = _room.High * 0.5f + 0.5f - (min.Y + max.Y) * 0.5f;
        v.Controller.Place(v.Body, _carrier.Body.WorldPoint(new N.Vector3(-middle.X, high, away)), MathX.Heading(_carrier.Body.WorldRotation));
        v.Binding.Teleport();
        N.Vector3 was = v.Body.InParentVelocity = Riding.DirectionToWorld(_carrier.Body, going);
        _crossed.Clear();
        _hits.Clear();
        float off = 0f, worst = 0f;
        N.Vector3 last = was;
        foreach (int x in Watch(5f, () => v.Flight.Input = PilotInput.Autopilot, () => Middle(v).Z < -away))
        {
            yield return x;
            N.Vector3 now = v.Body.WorldVelocity;
            (off, worst) = (MathF.Max(off, N.Vector3.Distance(now, was)), MathF.Max(worst, N.Vector3.Distance(now, last)));
            last = now;
        }
        List<Body> went = Gone(v);
        int knocks = _hits.Count(i => i.Body == v.Body || i.Other == v.Body);
        Check(went.Count == 2 && went[0] == _carrier.Body && went[1] == null && off < 0.1f && knocks == 0 && Middle(v).Z < -away,
            $"a craft that flies right through a bay at {going.Length():F0} m/s is its for as long as it is in it, and its velocity is untouched ({Said(went)}; {off:F3} m/s off at most, {worst:F3} on one tick; {knocks} knocks)");
        Zone.Remove(v);
        Zone.Remove(_carrier);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }
}
