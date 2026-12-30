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
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What is adrift in space comes to a stop (T4.3; owner, 4 Dec: "otherwise we'll have a ship drifting off into deep space, forever"): a
/// whole wreck knocked on its way and turning, both halves of one cut in two, one by a moon, which rests by the moon and goes round with
/// it, and a piece loose aboard a ship that flies on, which goes with the ship, slows once it is out of it, and goes with it again once
/// it is back. Each slows at the one rate (physics.json, drift), so the time it takes is its speed's.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/DriftTest.tscn
/// </summary>
public partial class DriftTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    SurfaceZone Zone => _game.Zone;
    Catalogue Cat => Zone.Data.Catalogue;
    float Rate => Zone.Physics.Rules.Drift.Brake;

    public override void _Ready()
    {
        Backstop.Limit(14);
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
        if (WorldChoice.Tested.WithMoon().FirstOrDefault() is not { } world) yield break; // (no moon: the set-up miss, failed by name)
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Zone.Weather.Bridge.Calm = true;
        Zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "the subject is what drifts, not the body");
        Vessel ship = null; // SETUP SHORTCUT: sat in the ship that takes them up, not walked to it
        foreach (int x in _drive.Harness.Ship(s => ship = s)) yield return x;
        if (!_game.Survivor.Sit(ship)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't sit in the ship to orbit");
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        foreach (int x in Whole()) yield return x;
        foreach (int x in CutInTwo()) yield return x;
        foreach (int x in ByAMoon()) yield return x;
        foreach (int x in Aboard()) yield return x;
    }

    // ---- Set-up ---------------------------------------------------------------------------------------

    /// <summary>How fast each is sent off, m/s and rad/s, and what counts as stopped.</summary>
    const float Fast = 12f, Turning = 0.6f, Still = 0.02f;

    /// <summary>A row of plated blocks adrift, sent off and turning.</summary>
    Vessel Row(int blocks, N.Vector3 at, N.Vector3 velocity, N.Vector3 spin)
    {
        var s = new Structure(Cat) { Name = $"Row of {blocks}" };
        for (int x = 0; x < blocks; x++) s.Set(new Int3(x, 0, 0), Building.Make(s, Cat.Type("iron-plated")));
        Vessel v = Vessel.SpawnDerelict(Zone, s, at, N.Quaternion.Identity);
        (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (velocity, spin);
        return v;
    }

    /// <summary>A place in space clear of the sleeper's ship.</summary>
    N.Vector3 Off(float up) => _game.Survivor.WorldFeet.ToNumerics() + N.Vector3.UnitY * up;

    static float Speed(Vessel v) => v.Body.InParentPointVelocity(v.Body.InParentCenterOfMass).Length();

    static string State(Vessel v) => $"{Speed(v):F2} m/s, {v.Body.InParentAngularVelocity.Length():F3} rad/s, {v.Body.Motion}";

    // ---- What drifts ----------------------------------------------------------------------------------

    IEnumerable<int> Whole()
    {
        GD.Print("-- a whole wreck, sent off and turning --");
        Vessel v = Row(5, Off(80f), new N.Vector3(Fast, 0f, 0f), new N.Vector3(0f, Turning, 0f));
        foreach (int x in _drive.Wait(60)) yield return x;
        float after = Speed(v);
        foreach (int x in _drive.Wait((int)(after / Rate * 60f) + 30)) yield return x;
        N.Vector3 at = v.Body.InParentPosition;
        string slowed = State(v);
        foreach (int x in _drive.Wait(300)) yield return x;
        Check(MathF.Abs(after - (Fast - Rate)) < 0.1f && Speed(v) < Still && v.Body.InParentAngularVelocity.Length() < Still && N.Vector3.Distance(v.Body.InParentPosition, at) < 0.05f,
            $"a wreck adrift at {Fast} m/s slows gradually to a stop, its turning with it, and stays there ({after:F2} m/s a second on, then {slowed}; {N.Vector3.Distance(v.Body.InParentPosition, at):F3} m in the 5 s after, {State(v)})");
        Zone.Remove(v);
    }

    IEnumerable<int> CutInTwo()
    {
        GD.Print("-- one cut in two as it goes --");
        Vessel v = Row(9, Off(80f), new N.Vector3(0f, 0f, Fast), new N.Vector3(0f, Turning, 0f)); // (turning, so both halves come away turning)
        foreach (int x in _drive.Wait(5)) yield return x;
        int before = Zone.Vessels.Count;
        var middle = new Int3(4, 0, 0);
        v.Hits.Shot(middle, v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, middle)), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(10)) yield return x;
        Vessel piece = Zone.Vessels.Count > before ? Zone.Vessels[^1] : null;
        if (piece == null || piece == v) throw new InvalidOperationException($"SET-UP MISS: the wreck shot through isn't in two ({Zone.Vessels.Count - before} more)");
        float tumbles = piece.Body.InParentAngularVelocity.Length();
        if (tumbles < Turning * 0.3f) throw new InvalidOperationException($"SET-UP MISS: the piece came away without turning ({State(piece)})");
        float most = MathF.Max(Speed(v), Speed(piece));
        string went = $"{State(v)} and {State(piece)}";
        foreach (int x in _drive.Wait((int)(most / Rate * 60f) + 30)) yield return x;
        Check(most > Fast * 0.5f && Speed(v) < Still && Speed(piece) < Still && piece.Body.Motion == Motion.Free,
            $"both halves of a wreck cut in two slow to a stop at the same rate ({went}; {most / Rate:F1} s on, {State(v)} and {State(piece)})");
        // Tumbling, its outermost point loses what its middle does: seconds, never for good.
        for (int t = 0; t < 60 * 5 && piece.Body.InParentAngularVelocity.Length() >= Still; t++) yield return 0;
        Check(piece.Body.InParentAngularVelocity.Length() < Still, $"the piece's tumbling dies away too ({tumbles:F3} rad/s as it came away; {State(piece)})");
        Zone.Remove(piece);
        Zone.Remove(v);
    }

    IEnumerable<int> ByAMoon()
    {
        GD.Print("-- by a moon --");
        OrbitZone orbit = _game.Orbit;
        Celestial moon = orbit.Moons.First();
        // (Between the two, well inside its reach and well off its ground.)
        N.Vector3 Middle() => moon.Shift;
        N.Vector3 out1 = N.Vector3.Normalize(-Middle());
        Vessel v = Row(3, Middle() + out1 * (moon.GlobeRadius + moon.Reach) * 0.5f, new N.Vector3(0f, Fast, 0f), default);
        N.Vector3 Hangs() => N.Vector3.Transform(v.Body.InParentPosition - Middle(), N.Quaternion.Conjugate(moon.Turn));
        foreach (int x in _drive.Wait((int)(Fast / Rate * 60f) + 30)) yield return x;
        N.Vector3 at = Hangs(), was = v.Body.InParentPosition;
        foreach (int x in _drive.Wait(600)) yield return x;
        float off = N.Vector3.Distance(Hangs(), at), gone = N.Vector3.Distance(v.Body.InParentPosition, was);
        Check(Speed(v) < Still && off < 0.2f && gone > off,
            $"a wreck by a moon comes to rest by it and goes round with it ({State(v)}; in 10 s {off:F3} m over its ground, {gone:F1} m with it, {N.Vector3.Distance(v.Body.InParentPosition, Middle()):F0} m from its middle, reach {moon.Reach:F0})");
        Zone.Remove(v);
    }

    IEnumerable<int> Aboard()
    {
        GD.Print("-- loose aboard a ship that flies on --");
        // A mast on the stock craft makes what is over its deck, lower than the mast's top, aboard it.
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Cat, out _));
        Block iron = Building.Make(plan, Cat.Type("iron-plated"));
        Int3 Up(Int3 p, int n) => p + new Int3(0, n, 0);
        bool Clear(Int3 p, int n) => Enumerable.Range(1, n).All(i => !plan.Has(Up(p, i)));
        List<Int3> tops = plan.Blocks().Select(b => b.pos).Where(p => Clear(p, 60)).ToList();
        Int3 mast = tops.Where(p => Building.Check(plan, Up(p, 1), iron) == PlaceError.None).OrderByDescending(p => p.Y).First();
        for (int n = 1; n <= 5; n++) Building.Place(plan, Up(mast, n), iron, GalHack.Claims.Claim.None);
        Int3 deck = tops.Where(p => Math.Abs(p.X - mast.X) + Math.Abs(p.Z - mast.Z) >= 2 && p.Y <= mast.Y).OrderByDescending(p => p.Y).First();
        Vessel ship = Vessel.Spawn(Zone, plan, Off(120f), 0f, false);
        ship.Storage.Add(ship.Power.Rules.Fuels[^1].Id, 40);
        ship.Power.ChargeMJ = ship.Power.CapacityMJ;
        for (int t = 0; t < 600 && ship.PendingShapes > 0; t++) yield return 0;
        if (!_game.Survivor.Sit(ship)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't sit in the ship");
        foreach (int x in _drive.Wait(20)) yield return x;
        _game.Controls.Hold(Key.W);
        for (int t = 0; t < 600 && Speed(ship) < Fast; t++) yield return 0;
        _game.Press(Key.C);
        _game.Controls.ReleaseAll();
        ship.SetGravity(false); // (on, it pulls the piece down on its deck, where it lies: only what nothing pulls on is adrift)
        foreach (int x in _drive.Wait(60)) yield return x;
        Vessel loose = Row(1, ship.Body.InParentPoint(StructureBridge.CellCenter(plan, Up(deck, 3))), ship.Body.InParentVelocity, default);
        loose.Body.InParentRotation = ship.Body.InParentRotation;
        // (Read in the world and turned into the ship's own axes: once it is loose aboard, the ship holds it, and its own place is told in the ship.)
        N.Vector3 InShip() => ship.Body.FromWorld(loose.Body.WorldPosition);
        N.Vector3 at = InShip(), from = ship.Body.WorldPosition;
        foreach (int x in _drive.Wait(300)) yield return x;
        float slid = N.Vector3.Distance(InShip(), at), flew = N.Vector3.Distance(ship.Body.WorldPosition, from);
        if (flew < Fast * 3f) throw new InvalidOperationException($"SET-UP MISS: the ship didn't fly on ({flew:F1} m in 5 s, {State(ship)})");
        Check(slid < 0.1f, $"a piece loose aboard a ship that flies on goes with it, never left behind to its back wall ({slid:F3} m in 5 s, the ship {flew:F0} m; {State(loose)})");

        // Out of it and into it again as it flies on: what it slows against changes with where it is, within a tenth of a second.
        const int Soon = 6; // ticks
        float brakes = Rate * Soon / 60f;
        void Set(N.Vector3 local, N.Vector3 way) // SETUP SHORTCUT: set there, not carried
        {
            GalHack.Physics.Riding.Move(loose.Body, null); // (whose it is there, it finds itself)
            loose.Body.InParentPosition = ship.Body.WorldPoint(local);
            loose.Body.InParentVelocity = ship.Body.WorldVelocity + way;
        }
        N.Vector3 ahead = N.Vector3.Normalize(ship.Body.WorldVelocity);
        Set(at + new N.Vector3(60f, 0f, 0f), default);
        float with = loose.Body.WorldVelocity.Length();
        foreach (int x in _drive.Wait(Soon)) yield return x;
        float lost = with - loose.Body.WorldVelocity.Length();
        Set(at, ahead * -0.5f); // (slower than the ship: against open space it would lose more yet)
        yield return 0; // (the tick in which the ship finds it aboard)
        foreach (int x in _drive.Wait(Soon)) yield return x;
        float behind = N.Vector3.Dot(ship.Body.WorldVelocity - loose.Body.WorldVelocity, ahead);
        Check(lost > brakes * 0.7f && behind < 0.5f - brakes * 0.7f,
            $"out of the ship it slows against open space, and in it again against the ship, each within a tenth of a second ({lost:F2} m/s lost out there; 0.50 m/s behind the ship as it came in, {behind:F2} after; {brakes:F2} is the most it can)");
        Zone.Remove(loose);
    }
}
