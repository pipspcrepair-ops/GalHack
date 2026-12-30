using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What a craft does with nobody at its controls (T7.54; owner, 22 Dec: "sleeper ships keep moving with its current thruster mode, while a
/// sleeper is inside it's cabin space"), played on a fresh random world and in its orbit through the game's own keys: its pilot up out of
/// the chair with assist on, off and cruising; out on its hull; stepped off it; killed at full thrust; the cap over the air with its
/// pilot dead; its pilot's chair shot out, and cut away with its piece (F19); and craft whose sleeper is gone far off, where the ground
/// has no collision.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/FlyOnTest.tscn
/// </summary>
public partial class FlyOnTest : Node
{
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    SurfaceZone Zone => _game.Zone;

    public override void _Ready()
    {
        Backstop.Limit(20);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Zone.Weather.Bridge.Calm = true;
        Zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "the subject is the craft, not the body");
        Vector3 site = _play.FlatSpot(_game.Start, 150f, 1.1f, span: 14f, dry: 30f); // (a rover let go of coasts 15 m off it)
        foreach (int x in Stand(site)) yield return x;
        foreach (int x in Modes("over the ground")) yield return x;
        foreach (int x in SteppedOff("over the ground")) yield return x;
        foreach (int x in Dies("over the ground")) yield return x;
        foreach (int x in ChairShot("over the ground")) yield return x;
        foreach (int x in SpareChair()) yield return x;
        foreach (int x in Cut()) yield return x;
        foreach (int x in LeftBehind(site)) yield return x;
        foreach (int x in LeftFlying(site)) yield return x;
        foreach (int x in FlownLow(site)) yield return x;
        foreach (int x in Cap()) yield return x;
        foreach (int x in Stand(_game.Start)) yield return x;
        Vessel ship = null; // SETUP SHORTCUT: sat in the ship that takes them up, not walked to it
        foreach (int x in _drive.Harness.Ship(s => ship = s)) yield return x;
        if (!_game.Survivor.Sit(ship)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't sit in the ship to orbit");
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        foreach (int x in Modes("in space")) yield return x;
        foreach (int x in SteppedOff("in space")) yield return x;
        foreach (int x in OutOfPower()) yield return x;
        foreach (int x in ChairShot("in space")) yield return x;
        foreach (int x in Dies("in space")) yield return x;
    }

    // ---- Set-up ---------------------------------------------------------------------------------------

    /// <summary>How high over the ground a craft is flown, m, and how fast it goes when its pilot lets go of it, m/s.</summary>
    const float High = 60f, Fast = 20f;

    /// <summary>How far round where it starts a craft may get before it is taken away, m (the longest flight, a cruise, goes 130).</summary>
    const float Way = 150f;

    static readonly string[] Pilots = { "assist on", "assist off", "cruise" };

    /// <summary>The sleeper stood on the ground at a spot, its collision round them.</summary>
    IEnumerable<int> Stand(Vector3 at)
    {
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 60 * 30 && _game.Survivor.HeldAt != null; t++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>A stock craft of the sleeper's own, fuelled, its bank full: landed at a spot, or in the air (or space) there.</summary>
    Vessel Craft(string file, Vector3 at, bool landed, Action<Structure> fit = null)
    {
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own($"data/blueprints/{file}.gbp")), Zone.Data.Catalogue, out _));
        fit?.Invoke(plan);
        Vessel v = Vessel.Spawn(Zone, plan, at.ToNumerics() + N.Vector3.UnitY * (landed ? 3f : 0f), 0f, landed);
        if (landed) v.Settle();
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    /// <summary>The highest ground a craft may meet on its way from a spot, m: it cruises level, so it starts over that, not over what is
    /// under it (dune 9047659716671035698: the ground 67 m higher 130 m on).</summary>
    float Highest(Vector3 at)
    {
        const float step = 6f;
        float top = Zone.Grounds.NaturalAt(at.X, at.Z).Y;
        for (float x = -Way; x <= Way; x += step)
            for (float z = -Way; z <= Way; z += step)
                if (x * x + z * z <= Way * Way) top = MathF.Max(top, Zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y);
        return top;
    }

    /// <summary>A stock craft in the air over the sleeper (in space: off their side), the sleeper in its chair.</summary>
    IEnumerable<int> Flown(string file, Action<Vessel> made, Action<Structure> fit = null, Func<Vessel, Int3> chair = null)
    {
        _game.Controls.ReleaseAll();
        Vector3 at = _game.Survivor.WorldFeet;
        at = _game.InOrbit ? at + new Vector3(0f, 80f, 0f) : new Vector3(at.X, Highest(at) + High, at.Z);
        // Trees reach past where it flies (48 m, volcanic 4159202885477736902), and each craft starts where the last one ended.
        if (!_game.InOrbit) GD.Print($"  (set-up: {Playthrough.Clearing(Zone, at, Way)} trees and boulders felled round {at})");
        Vessel v = Craft(file, at, landed: false, fit);
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        if (!_game.Survivor.Sit(v, chair?.Invoke(v))) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in the {v.Structure.Name}");
        foreach (int x in _drive.Wait(20)) yield return x;
        made(v);
    }

    /// <summary>W held till it goes at <see cref="Fast"/>, in one of its pilot's modes, then let go.</summary>
    IEnumerable<int> Go(Vessel v, string mode, bool letGo = true)
    {
        if (mode == "assist off") _game.Press(Key.I);
        _game.Controls.Hold(Key.W);
        for (int t = 0; t < 600 && Flat(v) < Fast; t++) yield return 0;
        if (mode == "cruise") _game.Press(Key.C);
        if (letGo) _game.Controls.ReleaseAll();
        yield return 0;
    }

    static float Flat(Vessel v) => new Vector2(v.Body.InParentVelocity.X, v.Body.InParentVelocity.Z).Length();

    /// <summary>The craft gone, the sleeper back on the ground under it (in space: floating where it was).</summary>
    IEnumerable<int> Done(Vessel v)
    {
        _game.Controls.ReleaseAll();
        Vector3 at = v.Body.InParentPosition.ToGodot();
        _game.Survivor.PlaceOutside((_game.InOrbit ? at : Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 0.3f).ToNumerics());
        Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
        for (int t = 0; t < 60 * 30 && _game.Survivor.HeldAt != null; t++) yield return 0;
    }

    /// <summary>A craft's lowest corner over the ground's own height under it, m (below it: negative), collision or none.</summary>
    float Clear(Vessel v) => -v.DepthBelow();

    string State(Vessel v) =>
        $"{v.Structure.Name} at {v.Body.InParentPosition:F1}, {(_game.InOrbit ? "" : $"{Clear(v):F1} m over the ground, collision under it {Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot())}, ")}velocity {v.Body.InParentVelocity:F2}, "
        + $"{(v.Controller == null ? "no controller: a wreck" : v.Controller.Frozen ? "landed" : "flying")}, powered {v.Powered}, switched on {v.PowerOn}, a sleeper aboard {v.SleeperAboard}, dead {_game.Suit.Dead}, {_game.Survivor.WorldFeet.DistanceTo(v.Body.InParentPosition.ToGodot()):F0} m off";

    // ---- Its pilot up out of the chair ----------------------------------------------------------------

    /// <summary>Its pilot stands up in each mode and stays aboard, then (cruising) out on its hull: it goes on in that mode.</summary>
    IEnumerable<int> Modes(string where)
    {
        GD.Print($"-- {where}: its pilot up out of the chair, aboard --");
        foreach (string mode in Pilots)
        {
            Vessel v = null;
            foreach (int x in Flown("starter", s => v = s)) yield return x;
            foreach (int x in Go(v, mode)) yield return x;
            _game.Press(Key.F);
            yield return 0;
            if (_game.Survivor.Seated != null || !v.SleeperAboard) throw new InvalidOperationException($"SET-UP MISS: {where}, {mode}: its pilot isn't up out of the chair and aboard ({State(v)})");
            N.Vector3 was = v.Body.InParentVelocity, at = v.Body.InParentPosition;
            float pull = _game.InOrbit ? 0f : Zone.Physics.Zone.Strength, burnt = 0f;
            for (int t = 0; t < 90; t++)
            {
                yield return 0;
                burnt = MathF.Max(burnt, v.Flight.State.ThrustLocal.Length());
            }
            N.Vector3 now = v.Body.InParentVelocity;
            if (mode == "assist off")
            {
                N.Vector3 want = was - N.Vector3.UnitY * pull * 1.5f;
                Check(N.Vector3.Distance(now, want) < 0.02f * want.Length() + 0.1f && burnt < 1e-3f,
                    $"{where}, assist off: with its pilot up it drifts on, nothing burnt ({was:F1} to {now:F1} m/s in 1.5 s under {pull:F1} m/s², wanted {want:F1}; most thrust {burnt:F3} m/s²)");
            }
            else if (mode == "cruise")
            {
                foreach (int x in _drive.Wait(150)) yield return x;
                Check(N.Vector3.Distance(v.Body.InParentVelocity, was) < 0.5f, $"{where}, cruise: with its pilot up it keeps its set speed and its way ({was:F1} to {v.Body.InParentVelocity:F1} m/s in 4 s)");
                N.Vector3 top = HullTop(v);
                _game.Survivor.PlaceAboard(v, top);
                foreach (int x in _drive.Wait(120)) yield return x;
                Check(_game.Survivor.Aboard == v && !_game.Survivor.Body.Roofed && N.Vector3.Distance(v.Body.InParentVelocity, was) < 0.5f,
                    $"{where}: its sleeper out on its hull counts as aboard, it cruises on (roofed {_game.Survivor.Body.Roofed}, {N.Vector3.Distance(_game.Survivor.Body.InParentPosition, top):F2} m from where they were set; {State(v)})");
            }
            else
            {
                foreach (int x in _drive.Wait(210)) yield return x;
                N.Vector3 held = v.Body.InParentPosition;
                foreach (int x in _drive.Wait(60)) yield return x;
                Check(v.Body.InParentVelocity.Length() < 0.05f && N.Vector3.Distance(v.Body.InParentPosition, held) < 0.1f && N.Vector3.Distance(held, at) > 5f,
                    $"{where}, assist on: with its pilot up it slows to a stop and holds ({N.Vector3.Distance(held, at):F0} m on from {was.Length():F0} m/s, {N.Vector3.Distance(v.Body.InParentPosition, held):F2} m in the next second)");
            }
            foreach (int x in Done(v)) yield return x;
        }
    }

    /// <summary>A spot to stand on top of a craft's hull, out in the open (its own frame), the nearest its middle.</summary>
    static N.Vector3 HullTop(Vessel v)
    {
        Structure s = v.Structure;
        foreach (Int3 p in s.Blocks().Select(b => b.pos).OrderBy(p => p.X * p.X + p.Z * p.Z).ThenByDescending(p => p.Y))
        {
            if (Enumerable.Range(1, 4).Any(n => s.Has(p + new Int3(0, n, 0)))) continue;
            N.Vector3 feet = PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, p) + N.Vector3.UnitY * (s.Grid.CellSize * 0.5f + 0.05f);
            if (!s.Inside.Roofed(feet + N.Vector3.UnitY * 0.9f)) return feet;
        }
        throw new InvalidOperationException($"SET-UP MISS: nowhere to stand on the {s.Name}'s hull");
    }

    /// <summary>The last sleeper steps off a craft drifting, and one cruising: it stops and holds till its power is gone.</summary>
    IEnumerable<int> SteppedOff(string where)
    {
        GD.Print($"-- {where}: its last sleeper steps off it --");
        foreach (string mode in Pilots.Skip(1))
        {
            Vessel v = null;
            foreach (int x in Flown("starter", s => v = s)) yield return x;
            foreach (int x in Go(v, mode)) yield return x;
            N.Vector3 was = v.Body.InParentVelocity;
            Vector3 off = v.Body.InParentPosition.ToGodot() + new Vector3(20f, 0f, 0f);
            _game.Survivor.PlaceOutside((_game.InOrbit ? off : Zone.Grounds.NaturalAt(off.X, off.Z) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in _drive.Wait(300)) yield return x;
            N.Vector3 held = v.Body.InParentPosition;
            foreach (int x in _drive.Wait(60)) yield return x;
            Check(!v.SleeperAboard && v.Body.InParentVelocity.Length() < 0.05f && N.Vector3.Distance(v.Body.InParentPosition, held) < 0.1f && v.Powered && !v.Controller.Frozen,
                $"{where}, {mode}: with no sleeper aboard it stops from {was.Length():F0} m/s and holds there on its power ({State(v)})");
            Dry(v);
            v.Body.InParentVelocity += N.Vector3.UnitX * 10f; // STAGING: a push, with no power left to brake it
            foreach (int x in _drive.Wait(90)) yield return x;
            float want = _game.InOrbit ? 0f : -Zone.Physics.Zone.Strength * 1.5f, slowed = 10f - v.Body.InParentVelocity.X;
            Check(!v.Powered && MathF.Abs(v.Body.InParentVelocity.Y - want) < 0.1f * MathF.Abs(want) + 0.1f && (_game.InOrbit ? slowed is > 1f and < 6f : slowed < 0.5f),
                $"{where}, {mode}: its power gone it holds no more: it {(_game.InOrbit ? "slows only gradually" : "falls")} ({v.Body.InParentVelocity:F1} m/s 1.5 s after a push of 10 m/s)");
            foreach (int x in Done(v)) yield return x;
        }
    }

    /// <summary>Its power runs out in space with its sleeper aboard, up out of the chair: it drifts on in either mode; its power back, it does what its mode does again.</summary>
    IEnumerable<int> OutOfPower()
    {
        GD.Print("-- in space: its power runs out, its sleeper aboard --");
        foreach (string mode in Pilots.Take(2))
        {
            Vessel v = null;
            foreach (int x in Flown("starter", s => v = s)) yield return x;
            foreach (int x in Go(v, mode)) yield return x;
            _game.Press(Key.F);
            Dry(v);
            foreach (int x in _drive.Wait(5)) yield return x;
            if (v.Powered || _game.Survivor.Seated != null || !v.SleeperAboard) throw new InvalidOperationException($"SET-UP MISS: {mode}: it isn't out of power with its sleeper up out of the chair and aboard ({State(v)})");
            N.Vector3 was = v.Body.InParentVelocity;
            foreach (int x in _drive.Wait(300)) yield return x;
            Check(!v.Powered && was.Length() > 15f && N.Vector3.Distance(v.Body.InParentVelocity, was) < 0.05f,
                $"in space, {mode}: its power gone with its sleeper aboard, it drifts on ({was:F1} to {v.Body.InParentVelocity:F1} m/s in 5 s; {State(v)})");
            v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 40); // STAGING: fuel put in its storage
            int back = 0;
            for (; back < 60 * 60 && !v.Powered; back++) yield return 0;
            float then = N.Vector3.Distance(v.Body.InParentVelocity, was);
            foreach (int x in _drive.Wait(300)) yield return x;
            Check(v.Powered && then < 1f && (mode == "assist off" ? N.Vector3.Distance(v.Body.InParentVelocity, was) < 0.05f : v.Body.InParentVelocity.Length() < 0.05f),
                $"in space, {mode}: it drifts through the brownout, and its power back it {(mode == "assist off" ? "still drifts" : "slows to a stop and holds")} (back after {back / 60f:F1} s, {then:F2} m/s changed by then; {State(v)})");
            foreach (int x in Done(v)) yield return x;
        }
        // The same with nobody left aboard: left drifting, its assist off, its sleeper stepped out beside it.
        Vessel alone = null;
        foreach (int x in Flown("starter", s => alone = s)) yield return x;
        foreach (int x in Go(alone, "assist off")) yield return x;
        Vector3 off = alone.Body.InParentPosition.ToGodot() + new Vector3(0f, 30f, 0f);
        Dry(alone);
        _game.Survivor.StandUp();
        _game.Survivor.PlaceOutside(off.ToNumerics());
        foreach (int x in _drive.Wait(5)) yield return x;
        if (alone.Powered || alone.SleeperAboard) throw new InvalidOperationException($"SET-UP MISS: it isn't out of power with nobody aboard ({State(alone)})");
        float went = alone.Body.InParentVelocity.Length(), brake = alone.Zone.Physics.Rules.Drift.Brake;
        foreach (int x in _drive.Wait(60)) yield return x;
        float after = alone.Body.InParentVelocity.Length();
        foreach (int x in _drive.Wait((int)(after / brake * 60f) + 60)) yield return x;
        Check(went > 15f && after > went * 0.5f && after < went && alone.Body.InParentVelocity.Length() < 0.05f && !alone.Powered,
            $"in space, its power gone with nobody aboard, it slows gradually to a stop ({went:F1} m/s, {after:F1} a second on, {alone.Body.InParentVelocity.Length():F2} after {went / brake + 1f:F0} s; {State(alone)})");
        foreach (int x in Done(alone)) yield return x;
    }

    /// <summary>STAGING: no fuel left and its bank empty.</summary>
    static void Dry(Vessel v)
    {
        foreach (ItemDef f in v.Power.Rules.Fuels) v.Storage.Remove(f.Id, v.Storage.Count(f.Id));
        (v.Power.BurningUnits, v.Power.ChargeMJ) = (0, 0);
    }

    // ---- Its pilot dies -------------------------------------------------------------------------------

    /// <summary>STAGING: the sleeper dies now, whatever they are doing.</summary>
    void Kill()
    {
        Harness.Spare(_game, "the pilot dies", on: false);
        _game.Suit.Vitals.Health = 0;
    }

    /// <summary>The dead sleeper wakes again in their pod.</summary>
    IEnumerable<int> Wake()
    {
        _game.Controls.ReleaseAll();
        for (int t = 0; t < 600 && _game.Suit.Dead; t++)
        {
            if (t % 60 == 0) _game.Press(Key.R);
            yield return 0;
        }
        if (_game.Suit.Dead) throw new InvalidOperationException("SET-UP MISS: the sleeper never woke again");
        Harness.Spare(_game, "the subject is the craft, not the body");
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>Its pilot dies in the chair with W and Space held, and they stay held: it lets go of them at once and comes to a hold.</summary>
    IEnumerable<int> Dies(string where)
    {
        GD.Print($"-- {where}: its pilot dies in the chair at full thrust --");
        Vessel v = null;
        foreach (int x in Flown("starter", s => v = s)) yield return x;
        _game.Controls.Hold(Key.Space);
        foreach (int x in Go(v, "assist on", letGo: false)) yield return x;
        bool seated = _game.Survivor.Seated == v && v.Flight.Input.AnyThrust;
        Kill();
        for (int t = 0; t < 10 && !_game.Suit.Dead; t++) yield return 0;
        yield return 0;
        bool letGo = !v.Flight.Input.AnyThrust;
        float then = v.Body.InParentVelocity.Length(), most = then;
        for (int t = 0; t < 360; t++)
        {
            yield return 0;
            most = MathF.Max(most, v.Body.InParentVelocity.Length());
        }
        Check(seated && _game.Suit.Dead && letGo && most < then + 1f && v.Body.InParentVelocity.Length() < 0.05f && v.Powered,
            $"{where}: its pilot killed in the chair, the keys they held let go at once and it stops and holds (seated, thrusting {seated}; let go {letGo}; {then:F0} m/s then, {most:F0} at most; {State(v)})");
        foreach (int x in Wake()) yield return x;
        v.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>A craft going up at the top of the air as its pilot dies: it never goes over the cap.</summary>
    IEnumerable<int> Cap()
    {
        GD.Print("-- a craft going up at the cap as its pilot dies --");
        Vessel v = null;
        foreach (int x in Flown("starter", s => v = s)) yield return x;
        float cap = Zone.Physics.Zone.Ceiling;
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = cap - 12f }; // STAGING: up there already, going up at its full speed
        v.Body.InParentVelocity = N.Vector3.UnitY * 65f;
        v.Binding.Teleport();
        Kill();
        float highest = 0f;
        for (int t = 0; t < 360; t++)
        {
            yield return 0;
            highest = MathF.Max(highest, v.Body.InParentPosition.Y);
        }
        Check(_game.Suit.Dead && highest > cap - 8f && highest <= cap + 1.5f && v.Body.InParentVelocity.Length() < 0.05f,
            $"with its pilot dead a craft going up at 65 m/s, 12 m under the cap, is held under it (highest {highest:F1} m of {cap:F0}; {State(v)})");
        foreach (int x in Wake()) yield return x;
        v.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    // ---- Its pilot's chair lost -----------------------------------------------------------------------

    void Shoot(Vessel v, Int3 cell) =>
        v.Hits.Shot(cell, v.Body.InParentPoint(PhysicsSandbox.Bridges.StructureBridge.CellCenter(v.Structure, cell)), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);

    /// <summary>Its only chair shot out in flight, its pilot in it, then with nobody in it: its core powers off.</summary>
    IEnumerable<int> ChairShot(string where)
    {
        GD.Print($"-- {where}: its last chair shot out in flight --");
        foreach (bool sat in new[] { true, false })
        {
            Vessel v = null;
            foreach (int x in Flown("starter", s => v = s)) yield return x;
            foreach (int x in Go(v, "cruise")) yield return x;
            if (!sat) _game.Press(Key.F);
            yield return 0;
            Int3 chair = v.Chairs.Single();
            float fall = v.Body.InParentVelocity.Y, was = Flat(v);
            Shoot(v, chair);
            foreach (int x in _drive.Wait(60)) yield return x;
            float after1 = Flat(v), down = fall - v.Body.InParentVelocity.Y, g = _game.InOrbit ? 0f : Zone.Physics.Zone.Strength;
            string who = sat ? "with its pilot in it" : "with nobody in it";
            Check(!v.Chairs.Any() && _game.Survivor.Seated == null && !v.PowerOn && !v.Powered && MathF.Abs(down - g) < 0.15f * g + 0.1f && after1 > was - 5f,
                $"{where}: its last chair shot out {who}, its core powers off (going {was:F0} m/s, {after1:F0} a second on, {down:F1} m/s faster down; {State(v)})");
            if (_game.InOrbit)
            {
                foreach (int x in _drive.Wait(60 * 14)) yield return x;
                Check(v.Body.InParentVelocity.Length() < 0.05f, $"{where}: powered off {who}, it has come gradually to a stop 15 s on from {was:F0} m/s ({State(v)})");
            }
            else
            {
                v.PowerOn = true; // as the core's switch does, by hand
                foreach (int x in _drive.Wait(5)) yield return x;
                Check(v.Powered, $"{where}: its power switched back on by hand at the core ({who}), it has power again ({State(v)})");
            }
            foreach (int x in Done(v)) yield return x;
        }
    }

    /// <summary>
    /// One of its two chairs shot out. Its pilot's, the other empty: its core powers off, and they are left standing where it was, not
    /// moved to the other. Its pilot's, someone in the other: they fly it. One nobody sits in, nobody in the other: it keeps its power.
    /// </summary>
    IEnumerable<int> SpareChair()
    {
        GD.Print("-- its pilot's chair shot out, with another aboard --");
        foreach (string sits in new[] { "its pilot", "its pilot and another", "nobody" })
        {
            Vessel v = null;
            foreach (int x in Flown("shuttle", s => v = s)) yield return x;
            Int3 mine = v.Chair.Value, other = v.Chairs.First(c => c != mine);
            if (sits == "its pilot and another") v.Roles.Sat("mate", other); // STAGING: the game has one player's hands; the roles hold any number
            if (sits == "nobody") _game.Press(Key.F);
            yield return 0;
            bool inIt = _game.Survivor.Seated == v;
            Vector3 was = v.Seat.Value.ToGodot();
            Shoot(v, mine);
            for (int t = 0; t < 30 && v.Structure.Has(mine); t++) yield return 0;
            yield return 0;
            Vector3 feet = v.Body.InParentToLocal(_game.Survivor.WorldFeet.ToNumerics()).ToGodot();
            float off = new Vector2(feet.X - was.X, feet.Z - was.Z).Length();
            foreach (int x in _drive.Wait(30)) yield return x;
            bool stood = _game.Survivor.Seated == null, left = v.Chairs.SequenceEqual(new[] { other });
            if (sits == "nobody")
                Check(!inIt && left && v.SleeperAboard && v.PowerOn && v.Powered, $"a chair nobody sits in shot out, another left: it keeps its power (seated before {inIt}; {State(v)})");
            else if (sits != "its pilot")
                Check(inIt && stood && left && v.PowerOn && v.Powered && v.Roles.Pilot == "mate", $"its pilot's chair shot out with someone in its other chair: it keeps its power and they fly it (pilot {v.Roles.Pilot ?? "none"}; {State(v)})");
            else
                Check(inIt && stood && left && !v.PowerOn && v.Roles.Pilot == null && off < 0.3f,
                    $"its pilot's chair shot out, its other chair empty: its pilot is left standing where it was and its core powers off (seated {!stood}, {off:F2} m from under where they sat; {State(v)})");
            foreach (int x in Done(v)) yield return x;
        }
    }

    /// <summary>Its pilot's chair on a mast, the mast cut: the chair goes with its piece and the core powers off.</summary>
    IEnumerable<int> Cut()
    {
        GD.Print("-- its pilot's chair cut away with its piece --");
        Int3 foot = default, seat = default;
        void Mast(Structure s)
        {
            Block iron = Building.Make(s, s.Catalogue.Type("iron-plated")), chair = Building.Make(s, s.Catalogue.Type("command-chair"));
            foreach (Int3 p in s.Blocks().Select(b => b.pos).OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(p.X) + Math.Abs(p.Z)))
            {
                Int3 Up(int n) => p + new Int3(0, n, 0);
                if (Enumerable.Range(1, 3).Any(n => s.Has(Up(n))) || Building.Check(s, Up(1), iron) != PlaceError.None) continue;
                for (int n = 1; n <= 3; n++) Building.Place(s, Up(n), iron, GalHack.Claims.Claim.None);
                if (Building.Place(s, Up(4), chair, GalHack.Claims.Claim.None) != PlaceError.None) throw new InvalidOperationException("SET-UP MISS: no chair goes on the mast");
                (foot, seat) = (Up(1), Up(4));
                return;
            }
            throw new InvalidOperationException("SET-UP MISS: no mast goes on the craft");
        }
        Vessel v = null;
        foreach (int x in Flown("starter", s => v = s, Mast, _ => seat)) yield return x;
        bool there = v.Roles.PilotSeat == seat;
        int before = Zone.Vessels.Count;
        Shoot(v, foot);
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(there && !v.Structure.Has(seat) && Zone.Vessels.Count > before && v.Chairs.Any() && _game.Survivor.Seated == null && !v.PowerOn,
            $"its pilot's chair cut away with its piece, its core powers off (sat on the mast {there}, {Zone.Vessels.Count - before} piece(s) away, {v.Chairs.Count()} chair(s) left; {State(v)})");
        foreach (int x in Done(v)) yield return x;
    }

    // ---- A craft whose sleeper goes far off -------------------------------------------------------------

    float _deepest;

    /// <summary>The sleeper gone 600 m off, some seconds by, the least any of these craft was over the ground kept.</summary>
    IEnumerable<int> Away(Vector3 from, int seconds, params Vessel[] craft)
    {
        Vector3 away = from + Vector3.Back * 600f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(away.X, away.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in Watch(seconds, craft)) yield return x;
    }

    IEnumerable<int> Watch(int seconds, params Vessel[] craft)
    {
        for (int t = 0; t < 60 * seconds; t++)
        {
            foreach (Vessel v in craft)
            {
                if (t % 120 == 0) GD.Print($"  {t / 60} s: {State(v)}");
                _deepest = MathF.Min(_deepest, Clear(v));
            }
            yield return 0;
        }
    }

    /// <summary>How a craft lies with its sleeper far off.</summary>
    (Vector3 At, bool OffCollision, bool Landed) Lying(Vessel v) =>
        (v.Body.InParentPosition.ToGodot(), !Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot()), v.Controller is { Frozen: true });

    /// <summary>The sleeper comes back to a craft: it lies whole on the ground where it came to rest, its own craft yet.</summary>
    IEnumerable<int> Found(Vessel v, (Vector3 At, bool OffCollision, bool Landed) lay, int blocks, string how)
    {
        foreach (int x in ComeBack(lay.At)) yield return x;
        var (left, offCollision, landed) = lay;
        float moved = new Vector2(v.Body.InParentPosition.X - left.X, v.Body.InParentPosition.Z - left.Z).Length();
        Check(offCollision && landed && v.Controller != null && v.Structure.BlockCount == blocks && _deepest > -0.5f && MathF.Abs(Clear(v)) < 1.5f && moved < 1f,
            $"{how}: found whole on the ground where it came to rest when its sleeper comes back (where nothing collided {offCollision}, landed {landed}; {v.Structure.BlockCount} of {blocks} blocks; {moved:F1} m from where it lay; {_deepest:F1} m at its lowest; {State(v)})");
        foreach (int x in Picture(how, () => Zone.Grounds.NaturalAt(left.X, left.Z), 90)) yield return x;
    }

    IEnumerable<int> ComeBack(Vector3 left)
    {
        Vector3 back = Zone.Grounds.NaturalAt(left.X, left.Z + 14f);
        _game.Survivor.PlaceOutside((back + Vector3.Up * 0.3f).ToNumerics());
        for (int t = 0; t < 60 * 30 && !Zone.Streamer.CollidesAt(left); t++) yield return 0;
        foreach (int x in _drive.Wait(120)) yield return x;
    }

    /// <summary>Set-up: clear weather for the next two minutes at least. A bolt near a craft lying still breaks blocks off it and wakes it, a storm world's most of all.</summary>
    void Fair()
    {
        if (Zone.Weather.Sim is not { IsStill: false } sky) return;
        sky.Snap(Weather.Model.WeatherKind.Clear);
        GD.Print("  (set-up: clear weather, no lightning)");
    }

    /// <summary>A rover left coasting and one left parked.</summary>
    IEnumerable<int> LeftBehind(Vector3 site)
    {
        GD.Print("-- a rover left coasting and one left parked, their sleeper gone far off --");
        Fair();
        foreach (int x in Stand(site + new Vector3(0f, 0f, 12f))) yield return x;
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, site, 60f)} trees and boulders felled round {site})");
        if (_pictures != null) foreach (int x in Harness.Noon(Zone)) yield return x;
        Vector3 beside = site + Vector3.Left * 14f;
        (float Rose, int Landed) near = default, far = default;
        foreach (int x in StandsUp(beside, true, s => near = s)) yield return x;
        Vessel parked = Craft("rover", site + new Vector3(12f, 0f, 4f), landed: true), coasting = Craft("rover", site, landed: true);
        foreach (int x in _drive.Wait(30)) yield return x;
        if (!_game.Survivor.Sit(coasting)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't sit in the rover");
        foreach (int x in _drive.Wait(5)) yield return x;
        // One hovering low on its thrusters beside them, higher than its legs reach: nothing to hold, it stays up on its power.
        Vessel low = Low(beside, 0.5f, pastLegs: true);
        float lowAt = low.Body.InParentPosition.Y;
        int blocks = coasting.Structure.BlockCount;
        _game.Controls.Hold(Key.W);
        foreach (int x in _drive.Wait(45)) yield return x;
        _game.Controls.ReleaseAll();
        _game.Survivor.StandUp();
        _deepest = 0f;
        foreach (int x in Away(site, 12, coasting, parked)) yield return x;
        Check(!Zone.Streamer.CollidesAt(low.Body.InParentPosition.ToGodot()) && low.Powered && !low.Controller.Frozen && !Zone.Held.Contains(low.Body) && MathF.Abs(low.Body.InParentPosition.Y - lowAt) < 0.1f,
            $"a flyer hovering low on its power beside them, nobody aboard: it is not held, it hovers on ({low.Body.InParentPosition.Y - lowAt:+0.00;-0.00} m in 12 s, held {Zone.Held.Contains(low.Body)}; {State(low)})");
        Zone.Remove(low);
        foreach (int x in StandsUp(beside, false, s => far = s)) yield return x;
        Check(near.Landed >= 0 && far.Landed >= 0 && MathF.Abs(near.Rose - far.Rose) < 0.03f && Math.Abs(near.Landed - far.Landed) <= 30,
            $"a flyer left on its power with the ground in its legs' reach stands up on them where nothing is solid as it does beside its sleeper ({Told(far)} far off, {Told(near)} beside them)");
        var (parkedLay, coastingLay) = (Lying(parked), Lying(coasting));
        foreach (int x in Found(parked, parkedLay, blocks, "a rover left parked")) yield return x;
        foreach (int x in Found(coasting, coastingLay, blocks, "a rover left coasting")) yield return x;
        Zone.Remove(parked);
        Zone.Remove(coasting);
    }

    /// <summary>STAGING: a Skiff in the air on its power with nobody aboard, its hull so high over the ground, or that much higher than its legs reach.</summary>
    Vessel Low(Vector3 at, float over, bool pastLegs = false)
    {
        Vessel v = Craft("starter", at with { Y = Zone.Grounds.Top(at.X, at.Z) + 8f }, landed: false);
        if (pastLegs) over += v.Spec.Legs.Max(l => l.Length);
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y - Clear(v) + over };
        v.Binding.Teleport();
        return v;
    }

    /// <summary>A flyer left on its power 0.4 m off the ground, where that is solid (its sleeper beside it) or isn't (them far off): how far it comes up in 8 s, m, and the tick it lands at (-1: never).</summary>
    IEnumerable<int> StandsUp(Vector3 at, bool solid, Action<(float Rose, int Landed)> told)
    {
        Vessel v = Low(at, 0.4f);
        float from = v.Body.InParentPosition.Y;
        int landed = -1;
        for (int t = 0; t < 60 * 8; t++)
        {
            if (Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot()) != solid) throw new InvalidOperationException($"SET-UP MISS: the ground under the low flyer is {(solid ? "not " : "")}solid at tick {t}");
            if (landed < 0 && v.Controller.Frozen) landed = t;
            yield return 0;
        }
        told((v.Body.InParentPosition.Y - from, landed));
        Zone.Remove(v);
    }

    static string Told((float Rose, int Landed) up) => $"{up.Rose:+0.00;-0.00;0.00} m up, {(up.Landed < 0 ? "never landed" : $"landed after {up.Landed / 60f:F1} s")}";

    /// <summary>A flyer left hovering and one left drifting with its assist off: they hold in the air, and come down when their power is gone.</summary>
    IEnumerable<int> LeftFlying(Vector3 site)
    {
        GD.Print("-- a flyer left hovering and one left drifting, their sleeper gone far off, then their power gone --");
        foreach (string mode in Pilots.Take(2))
        {
            Fair();
            foreach (int x in Stand(site)) yield return x;
            Vessel v = null;
            foreach (int x in Flown("starter", s => v = s)) yield return x;
            foreach (int x in Go(v, mode)) yield return x;
            _deepest = 0f;
            foreach (int x in Away(site, 6, v)) yield return x;
            float over = Clear(v);
            Check(v.Body.InParentVelocity.Length() < 0.05f && over > 10f && v.Powered && !v.Controller.Frozen, $"a flyer left with {mode}: it stopped and holds in the air with nobody near ({State(v)})");
            // Its fall there is worth what the same fall is beside its sleeper: the one impact rule, at the speed it fell.
            ImpactInfo hit = null;
            void Struck(ImpactInfo i) { if (i.Body == v.Body && i.Other == null) hit ??= i; }
            Zone.Physics.Impact += Struck;
            float mass = v.Body.Mass, fell = MathF.Sqrt(2f * Zone.Physics.Zone.Strength * over);
            Dry(v);
            foreach (int x in Watch(10, v)) yield return x;
            Zone.Physics.Impact -= Struck;
            float worth = Impacts.Damage(mass, hit?.Speed ?? 0f, Zone.Physics.Rules.Contacts, v.Body.Kind);
            Check(hit != null && MathF.Abs(hit.Speed - fell) < 2f && worth > 0f && MathF.Abs(hit.Damage - worth) < 0.02f * worth,
                $"a flyer left with {mode}, its power gone: it strikes the ground far off as hard as it fell ({hit?.Speed:F1} m/s of {fell:F1} from {over:F0} m up; {hit?.Damage:F1} damage, the one rule's {worth:F1})");
            var (lay, still) = (v.Body.InParentPosition.ToGodot(), v.Controller?.Frozen ?? Zone.Held.Contains(v.Body));
            bool off = !Zone.Streamer.CollidesAt(lay);
            foreach (int x in ComeBack(lay)) yield return x;
            float strayed = new Vector2(v.Body.InParentPosition.X - lay.X, v.Body.InParentPosition.Z - lay.Z).Length();
            Check(off && still && _deepest > -1f && MathF.Abs(Clear(v)) < 1.5f && strayed < 1.5f,
                $"a flyer left with {mode}, its power gone: what is left of it lies on the ground where it struck when its sleeper comes back (where nothing collided {off}, still {still}; {v.Structure.BlockCount} blocks; {strayed:F1} m from where it lay; {_deepest:F1} m at its lowest; {State(v)})");
            foreach (int x in Picture($"a flyer left with {mode}, its power gone", () => Zone.Grounds.NaturalAt(lay.X, lay.Z), 90)) yield return x;
            Zone.Remove(v);
            foreach (Vessel o in Zone.Vessels.ToList())
                if (o.IsWreck && (o.Body.InParentPosition.ToGodot() - lay).Length() < 80f) Zone.Remove(o); // STAGING: what broke off it, or the next one falls on that
        }
    }

    /// <summary>A sleeper cruising low and gently down, up out of the chair, where the ground has no collision yet: their craft flies on.</summary>
    IEnumerable<int> FlownLow(Vector3 site)
    {
        GD.Print("-- a craft flying on low with its sleeper aboard, over ground with no collision yet --");
        foreach (int x in Stand(site)) yield return x;
        Vessel v = null;
        foreach (int x in Flown("starter", s => v = s)) yield return x;
        foreach (int x in Go(v, "cruise")) yield return x;
        _game.Press(Key.F);
        yield return 0;
        Vector3 far = _play.FlatSpot(site + Vector3.Right * 1500f, 300f, 1.1f, span: 14f);
        float speed = Flat(v), slowest = speed, drop = 0f;
        // STAGING: set down 1.5 km off, its lowest corner 1.2 m up, its nose 3 degrees down.
        v.Body.InParentPosition = new N.Vector3(far.X, Zone.Grounds.Top(far.X, far.Z) + 20f, far.Z);
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y - Clear(v) + 1.2f };
        N.Quaternion nose = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitX, -Mathf.DegToRad(3f));
        v.Body.InParentRotation = N.Quaternion.Normalize(v.Body.InParentRotation * nose);
        v.Body.InParentVelocity = N.Vector3.Transform(v.Body.InParentVelocity, nose);
        v.Binding.Teleport();
        Zone.Streamer.CollisionEnabled = false; // STAGING: no collision built (round a sleeper it is, within a tick or two)
        float from = v.Body.InParentPosition.Y, over = from - Zone.Grounds.Top(far.X, far.Z);
        int bare = 0;
        bool held = false, aboard = true;
        for (; bare < 30 && !Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot()); bare++)
        {
            yield return 0;
            (held, aboard) = (held || Zone.Held.Contains(v.Body) || v.Controller.Frozen, aboard && v.SleeperAboard);
            (slowest, drop) = (MathF.Min(slowest, Flat(v)), from - v.Body.InParentPosition.Y);
        }
        Zone.Streamer.CollisionEnabled = true;
        Check(bare == 30 && aboard && !held && slowest > speed - 1f && drop > 0.05f,
            $"a craft cruising low and gently down over ground with no collision, its sleeper aboard on foot: it flies on, not held ({bare} ticks over it from {over:F1} m up, down {drop:F2} m, {slowest:F1} m/s at the slowest of {speed:F1}; held {held}; aboard {aboard}; {State(v)})");
        foreach (int x in Done(v)) yield return x;
    }

    /// <summary>Where a windowed run's pictures go (--pictures=folder), or null for none.</summary>
    readonly string _pictures = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--pictures="))?["--pictures=".Length..];

    IEnumerable<int> Picture(string name, Func<Vector3> at, int ticks)
    {
        if (_pictures == null || DisplayServer.GetName() == "headless") yield break;
        for (int t = 0; t < ticks; t++)
        {
            Vector3 p = at(), eye = p + new Vector3(9f, 6f, 11f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(p - eye, Vector3.Up), eye);
            yield return 0;
        }
        GetViewport().GetTexture().GetImage().SavePng($"{_pictures}/{name.Replace(' ', '-').Replace(",", "")}.png");
        _game.FixedCamera = null;
    }
}
