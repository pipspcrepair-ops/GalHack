using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// F58 slices 1 and 2 (owner, 2 Dec and 13 Dec): vessel weapons that aim, fire and kick, on a fresh random world. Every case is a
/// gun deck (an iron deck 7 by 9 with its core, chair, power and bank) flown or set down in the world, the pilot seated.
/// - Aim: landed facing a wall, the visor's cursor (<see cref="StructureBar.AimPoint"/>) lies on the wall in first person and in the
///   chase camera alike (one point, from the guns), and the picked cannons' shots, fired from the bar, hit it in both views.
/// - Up in the air, with a post a few metres before one of the two cannons, the cursor lies on the wall where the other's shot lands, never in
///   the air between; with one before each, on the posts.
/// - Recoil is a real push at the gun (its round's momentum times mounted.json's recoilScale), held by the ship's own thrusters and
///   gyros (owner, 13 Dec: "against the force of thrusters"): one shot of a cannon on the roof of a one-gyro deck pitches it up 2 to
///   5° and pushes it back, and its gyros stop the turn; a volley spread above and below its centre pushes it back with near no
///   turn. With thrust and gyros to spare a volley drifts it under 1°; at its margin a burst turns it far more.
/// - A flak turret's fire input driven directly (<see cref="StructureBar.Shoot"/>) pushes its deck back along its barrel and
///   pitches it.
/// - The same turret deck on hover plates in Hover Mode, the turret aimed to the side: pushed flat along the ground away from the
///   shot, and never turned. Switched to Base Mode and anchored, it doesn't move at all.
/// - A rocket turret's blast against one end of a flown deck turns it as well as pushing it.
/// - The camera shake of whoever is aboard is a gun's kick over its structure's mass: one cannon shakes a light deck's pilot harder
///   than a heavy deck's, in the ratio of their masses; a base's crew feel it by the same rule.
///
/// Run: G:\GalHack-wt\blocks\tools\test.ps1 -Project prototypes/slice -Scene res://tests/RecoilTest.tscn
/// (windowed with -After '--shots=DIR' it saves the cursor on the wall in both views, the roof-cannon deck pitched up mid-volley,
/// and the hover deck before and after its side shots.)
/// </summary>
public partial class RecoilTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    string _shots;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        if (_shots != null) System.IO.Directory.CreateDirectory(_shots);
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

    static Int3 P(int x, int y, int z) => new(x, y, z);

    /// <summary>The deck's chair, and its turret's anchor corner.</summary>
    static readonly Int3 Chair = P(0, 1, 2), TurretAt = P(-2, 1, -4);

    /// <summary>How a deck is fitted: its thrusters' tier and how many each way, its gyros, its lift over its weight, on plates or jets.</summary>
    sealed record Fit(string Thruster, int Each, int Gyros, float Lift, bool Hover = false);

    static readonly Fit Spare = new("thruster-t2", 3, 4, 1.3f), Margin = new("thruster-t1", 1, 0, 1.05f), Plain = new("thruster-t1", 1, 1, 1.5f);

    float Gravity => _game.Zone.Physics.Zone.Strength;

    /// <summary>
    /// The gun deck: an iron deck 7 by 9 (y 0) with its core, chair, generator, locker and capacitors on it, mains at the stern, retros
    /// at the bow and a side jet each way, gyros, and lift under its keel (jets, or hover plates in Hover Mode) until it holds its
    /// fit's share of its weight; its guns put by <paramref name="arm"/>.
    /// </summary>
    Structure Deck(string name, Fit fit, Action<Designer> arm)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var d = new Designer(cat, name, fit.Hover ? CoreMode.Hover : CoreMode.Flight);
        d.Fill(P(-3, 0, -4), P(3, 0, 4), "iron-plated");
        d.Put("core", P(2, 1, 4));
        d.Put("command-chair", Chair);
        d.Put("generator-t1", P(-2, 1, 3));
        d.Put("container-t1", P(-3, 1, 3));
        for (int k = 0; k < fit.Gyros; k++) d.Put("gyro-t1", P(2, 1, 3 - k));
        // Each thruster's front face on the deck's edge: its corner steps out by its length on the bow and port sides.
        Int3 size = cat.Type(fit.Thruster).Size;
        for (int k = 0; k < fit.Each; k++)
        {
            int along = -3 + k * (size.X + 1);
            d.Thruster(fit.Thruster, P(along, 0, 5), Dir.NegZ);
            d.Thruster(fit.Thruster, P(along, 0, -4 - size.Z), Dir.PosZ);
            d.Thruster(fit.Thruster, P(4, 0, along), Dir.NegX);
            d.Thruster(fit.Thruster, P(-3 - size.Z, 0, along), Dir.PosX);
        }
        arm(d);
        Structure s = d.S;
        CoreCraft.Bank(s, cat, Designer.Cells(P(-3, 1, -1), P(3, 1, 1)).Concat(Designer.Cells(P(-1, 1, 3), P(1, 1, 4))));
        var keel = new[] { -3, 3, -1, 1 }.SelectMany(x => new[] { -4, 4, 0, -2, 2 }.Select(z => (x, z)));
        foreach (var (x, z) in keel)
        {
            HandlingStats h = Stats(s);
            if (h.UpwardThrust >= fit.Lift * h.Weight) break;
            if (fit.Hover) d.Put("hover-t1", P(x, -1, z));
            else d.Thruster("thruster-t1", P(x, -2, z), Dir.PosY);
        }
        s.DirtyChunks.Clear();
        return TestRows.Ours(s);
    }

    HandlingStats Stats(Structure s) => HandlingModel.Compute(new StructureVessel(s, _game.Zone.Data.Handling), new FlightConditions(Gravity, true), _game.Zone.Data.Handling);

    /// <summary>Two cannons on a two-block mast each, on the deck's roof, firing forward.</summary>
    static void Roof(Designer d)
    {
        foreach (int x in new[] { -1, 1 })
        {
            d.Fill(P(x, 1, -2), P(x, 2, -2), "iron-plated");
            d.Put("gun-cannon", P(x, 3, -4));
        }
    }

    /// <summary>The same two cannons spread round its centre: one on the roof, one hung upside down under the keel.</summary>
    static void Spread(Designer d)
    {
        d.Fill(P(-1, 1, -2), P(-1, 2, -2), "iron-plated");
        d.Put("gun-cannon", P(-1, 3, -4));
        d.Fill(P(1, -2, -2), P(1, -1, -2), "iron-plated");
        d.Put("gun-cannon", P(1, -3, -4), Designer.Rot(Dir.NegY, Dir.NegZ)); // upside down: it mounts by its foot, onto the mast above
    }

    /// <summary>A flak turret on the deck's roof.</summary>
    static void Turret(Designer d) => d.Put("turret-flak", TurretAt);

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"-- {_game.World} --");
        if (_shots != null)
        {
            _game.ClockScale = 0; // pictures in daylight
            foreach (int x in Harness.Noon(_game.Zone)) yield return x;
        }
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true; // (nobody more comes)
        Alone();
        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 34f);
        float heading = BarTest.Clearest(_game, site, 24f);
        _game.Survivor.PlaceOutside((site + new Vector3(12f, 2f, 12f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;

        foreach (int x in Aim(site, heading)) yield return x;
        foreach (int x in AimBlocked(site + Vector3.Up * 60f, heading)) yield return x;
        Vector3 sky = site + Vector3.Up * 40f;

        // ---- Fixed cannons on the roof: one shot, then a volley spread round the centre ---------------------
        // (A flown vessel never levels itself, FlightModel.Turn: its gyros stop the turn and it keeps its new attitude.)
        Kick roof = default, spread = default, spare = default, margin = default;
        foreach (int x in OneShot(Deck("Roof guns", Plain, Roof), sky, k => roof = k, "roof-cannons-pitched.png")) yield return x;
        Check(roof.Shots == 1 && roof.Peak >= 2f && roof.Peak <= 5f && roof.Spin < 0.5f && roof.Back > 0.05f,
            $"one shot of a cannon on its roof pitches the one-gyro deck up {roof.Peak:F1}°, its gyros stop the turn ({roof.Spin:F2}°/s left) and it is pushed {roof.Back:F2} m back ({roof})");
        foreach (int x in Flown(Deck("Spread guns", Plain, Spread), sky, Volley, k => spread = k)) yield return x;
        Check(spread.Shots == 2 && MathF.Abs(spread.Peak) < 0.2f * roof.Peak && spread.Back > 0.05f,
            $"a volley of the same cannons spread round its centre: pushed {spread.Back:F2} m back, near no turn ({spread.Peak:F2}°) ({spread})");

        // ---- The same roof cannons, thrust and gyros to spare or at the margin -------------------------------
        foreach (int x in Flown(Deck("Spare deck", Spare, Roof), sky, Volley, k => spare = k)) yield return x;
        // (Over 100 t its gyros hold at most 30°/s, handling.json's mass bands, however many it carries: about 1.7° is the least
        // this deck can drift, its T2 retros and side jets fixed on its edges (they floated a cell or two off before, 14 Dec).)
        Check(spare.Shots == 2 && MathF.Abs(spare.Peak) < 2f && spare.Spin < 0.5f,
            $"with thrust and gyros to spare a volley drifts it only {spare.Peak:F2}° and {spare.Back:F2} m ({spare})");
        foreach (int x in Flown(Deck("Margin deck", Margin, Roof), sky, Burst, k => margin = k)) yield return x;
        Check(MathF.Abs(margin.Peak) > 3f * roof.Peak && margin.Moved > spare.Moved,
            $"at its margin a burst turns it {margin.Peak:F1}° and drives it {margin.Moved:F2} m ({margin})");

        // ---- A turret's fire input, driven directly ------------------------------------------------------
        Vessel v = Spawn(Deck("Turret deck", Margin, Turret), sky);
        foreach (int x in Seat(v)) yield return x;
        Int3 turret = TurretAnchor(v);
        Check(v.Structure.Aim(turret, 0f, 0f), "the turret aims forward, level");
        Kick driven = default;
        foreach (int x in Measure(v, Turret(v, turret, 2), k => driven = k)) yield return x;
        Check(driven.Shots > 0 && driven.Back > 0.1f && driven.Pitch > 0.1f,
            $"its turret's fire input driven: {driven.Shots} shots push it {driven.Back:F2} m back along the barrel and pitch it up {driven.Pitch:F2}° ({driven})");
        Leave(v);

        // ---- Hover: pushed flat along the ground; base: still ---------------------------------------------
        foreach (int x in Hover(site, heading)) yield return x;

        // ---- A blast at one end of a flown deck ----------------------------------------------------------
        v = Spawn(Deck("Blast deck", Margin, _ => { }), sky);
        foreach (int x in Seat(v)) yield return x;
        Kick blast = default;
        foreach (int x in Measure(v, Blast(v), k => blast = k)) yield return x;
        Check(blast.Moved > 0.02f && MathF.Abs(blast.Yaw) > 0.05f,
            $"a rocket turret's blast against its bow's starboard side pushes it {blast.Moved:F3} m and turns it {blast.Yaw:F3}° ({blast})");
        Leave(v);

        foreach (int x in Shakes(site)) yield return x;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// Everybody out of every patch: a deck's turret fires by itself at a hostile band's people, and its shots would push the deck beside the
    /// ones measured.
    /// </summary>
    void Alone()
    {
        var patch = _game.Zone.Wildlife;
        for (int i = 0; i < patch.SimCount; i++)
            foreach (var c in patch.SimAt(i, out _).Creatures.ToList()) patch.SimAt(i, out _).Remove(c);
    }

    // ---- Aim ------------------------------------------------------------------------------------------------

    /// <summary>
    /// In the pilot's own view and in the chase camera (owner, 13 Dec): one cursor, where the guns' shots land, never the view's
    /// centre. Each view gets a fresh deck and wall (a volley's kick drives a landed deck back), its cursor is found on the wall and on
    /// screen, and a volley fired at it hits it. That it is the same point in both is asked of one deck, before it fires, by changing the
    /// view: two decks set down in turn needn't come to rest at one height.
    /// </summary>
    IEnumerable<int> Aim(Vector3 site, float heading)
    {
        foreach (bool third in new[] { false, true })
        {
            string view = third ? "the chase camera" : "first person";
            Vessel v = Spawn(Deck("Gun deck", Plain, Roof), site + Vector3.Up * 3f, heading, landed: true);
            Vessel wall = BarTest.Wall(_game, site, heading, 24f, rise: 10f);
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in Seat(v)) yield return x;
            _game.ThirdPerson = third;
            Check(v.Bar.AimPoint(_game.Arms) == null, $"in {view}, with no gun picked there is no aim cursor");
            foreach (int x in Pick(v, "gun-cannon")) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            _game.ThirdPerson = !third;
            foreach (int x in _drive.Wait(30)) yield return x;
            Vector3? other = v.Bar.AimPoint(_game.Arms);
            _game.ThirdPerson = third;
            foreach (int x in _drive.Wait(30)) yield return x;
            Vector3? aim = v.Bar.AimPoint(_game.Arms);
            Camera3D cam = _game.Camera;
            Vector2 screen = aim is Vector3 p && !cam.IsPositionBehind(p) ? cam.UnprojectPosition(p) : new Vector2(-1, -1);
            Rect2 rect = GetViewport().GetVisibleRect();
            float off = aim is Vector3 a ? wall.DistanceFromHull(wall.Body.InParentToLocal(a.ToNumerics()), 2f) : float.NaN;
            float apart = aim is Vector3 b && other is Vector3 o ? b.DistanceTo(o) : float.NaN;
            Check(off < 0.3f && rect.HasPoint(screen) && apart < 0.3f,
                $"in {view} the picked cannons' aim cursor lies on the wall 24 m ahead ({off:F2} m off its face, {apart:F2} m from where it lies in the other view), drawn at {screen.X:F0}, {screen.Y:F0} on a {rect.Size.X:F0} x {rect.Size.Y:F0} view from {cam.GlobalPosition.DistanceTo(v.Body.InParentPosition.ToGodot()):F1} m; the cursor {(aim is Vector3 c ? $"{c.DistanceTo(v.Body.InParentPosition.ToGodot()):F1} m from the deck's middle, {c.Y - v.Body.InParentPosition.ToGodot().Y:+0.0;-0.0} m over it" : "none")}");
            int hits = 0, others = 0;
            void Dealt(HitKind kind, object thing, float amount)
            {
                if (kind != HitKind.Block) return;
                if (thing == wall) hits++;
                else others++;
            }
            _game.Arms.Dealt += Dealt;
            int fired = _game.Arms.MountedFired, held = 0;
            foreach (int x in Hold(Volley))
            {
                if (++held == 2) Shot(third ? "aim-cursor-third-person.png" : "aim-cursor.png");
                yield return x;
            }
            foreach (int x in _drive.Wait(40)) yield return x;
            _game.Arms.Dealt -= Dealt;
            int shots = _game.Arms.MountedFired - fired;
            // (Both cannons' rounds arrive on one tick at one point: the first can hole the wall for the second.)
            Check(shots == 2 && hits > 0 && others == 0, $"in {view}, a volley fired from the bar: {shots} shots, the wall under the cursor hit {hits} times, nothing else {others}");
            _game.ThirdPerson = false;
            Leave(v);
            _game.Zone.Remove(wall);
        }
    }

    /// <summary>
    /// T7.55, up in the air, where nothing else stands in a gun's way. A post before one cannon, then one before each: the cursor where the gun with
    /// a clear line lands, and on the posts with none clear (it hung in the air between the post and the wall, where neither shot goes). Then a ship that
    /// drifts on the edge of the rule, and one longer than the most the rule reaches.
    /// </summary>
    IEnumerable<int> AimBlocked(Vector3 sky, float heading)
    {
        const float Post = 7f, Wall = 19f; // metres ahead of the muzzles
        Vector3 ahead = BarTest.Ahead(heading);
        foreach (int posts in new[] { 1, 2 })
        {
            Vessel v = Spawn(Deck("Gun deck", Plain, Roof), sky, heading);
            foreach (int x in Armed(v)) yield return x;
            List<Vector3> mouths = v.Bar.Muzzles().ToList();
            var stand = new List<Vessel> { Plate(Middle(mouths) + ahead * Wall, heading, 5) };
            foreach (Vector3 mouth in mouths.Take(posts)) stand.Add(Plate(mouth + ahead * Post, heading, 0));
            foreach (int x in _drive.Wait(30)) yield return x;
            Shot(posts == 1 ? "aim-one-blocked.png" : "aim-both-blocked.png");
            float at = Cursor(v, mouths[0], ahead);
            if (posts == 1) Check(mouths.Count == 2 && MathF.Abs(at - Wall) < 0.5f, $"with a post before one of its two cannons, the cursor lies on the wall where the other's shot lands ({at:F1} m ahead; the post {Post:F1}, the wall {Wall:F1})");
            else Check(mouths.Count == 2 && MathF.Abs(at - Post) < 0.5f, $"with a post before each cannon, the cursor lies on the posts ({at:F1} m ahead; the posts {Post:F1}, the wall {Wall:F1})");
            foreach (int x in _drive.Wait(3)) yield return x;
            Leave(v);
            foreach (Vessel p in stand) _game.Zone.Remove(p);
        }

        // Drifting to and fro where a post starts to count as near: half as far off as the wall, or as far as the ship is long with the wall farther.
        foreach (float wall in new[] { 19f, 50f })
        {
            const float Sway = 0.5f, Jump = 2f; // metres
            Vessel v = Spawn(Deck("Gun deck", Plain, Roof), sky, heading);
            foreach (int x in Armed(v)) yield return x;
            List<Vector3> mouths = v.Bar.Muzzles().ToList();
            float length = Length(v), limit = MathF.Min(MathF.Min(length, 20f), wall * 0.5f);
            Vessel[] stand = { Plate(Middle(mouths) + ahead * wall, heading, 5), Plate(mouths[0] + ahead * limit, heading, 0) };
            foreach (int x in _drive.Wait(30)) yield return x;
            N.Vector3 stood = v.Body.InParentPosition;
            int jumps = 0;
            float was = Cursor(v, mouths[0], ahead), least = was, most = was;
            for (int t = 1; t <= 120; t++)
            {
                v.Body.InParentPosition = stood + (ahead * (Sway * MathF.Sin(t * MathF.Tau / 30f))).ToNumerics();
                v.Binding.Teleport();
                yield return 0;
                float now = Cursor(v, mouths[0], ahead);
                if (MathF.Abs(now - was) > Jump) jumps++;
                (was, least, most) = (now, MathF.Min(least, now), MathF.Max(most, now));
            }
            Check(jumps <= 1 && MathF.Abs(most - wall) < 1f, $"a ship that drifts to and fro where a post starts to count as near has its cursor jump once at most ({jumps} time(s) in four sways of {Sway} m; the post {limit:F1} m ahead, the ship {length:F0} m long, the wall {wall:F0} m; the cursor {least:F1} to {most:F1} m ahead)");
            Leave(v);
            foreach (Vessel p in stand) _game.Zone.Remove(p);
        }

        // A long ship (its mast) whose one gun hits something 21 m ahead, the other's shot going on: that far off it is no obstacle beside it.
        {
            const float Hit = 21f, Far = 50f;
            Vessel v = Spawn(Deck("Gun deck", Plain, d => { Roof(d); d.Fill(P(3, 1, -4), P(3, 28, -4), "iron-plated"); }), sky, heading);
            foreach (int x in Armed(v)) yield return x;
            List<Vector3> mouths = v.Bar.Muzzles().ToList();
            Vessel[] stand = { Plate(Middle(mouths) + ahead * Far, heading, 5), Plate(mouths[0] + ahead * Hit, heading, 0) };
            foreach (int x in _drive.Wait(30)) yield return x;
            float at = Cursor(v, mouths[0], ahead), middle = (Hit + Far) * 0.5f;
            Check(Length(v) > Hit && MathF.Abs(at - middle) < 1f, $"a long ship counts what one of its guns hits farther off than what stands beside it (the cursor {at:F1} m ahead, the middle of what they hit {middle:F1}; one hits at {Hit:F0} m, the other at {Far:F0}, the ship {Length(v):F0} m long)");
            Leave(v);
            foreach (Vessel p in stand) _game.Zone.Remove(p);
        }
    }

    /// <summary>Its pilot seated and its cannons picked.</summary>
    IEnumerable<int> Armed(Vessel v)
    {
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in Seat(v)) yield return x;
        foreach (int x in Pick(v, "gun-cannon")) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>How far ahead of a point its aim cursor is, m.</summary>
    float Cursor(Vessel v, Vector3 from, Vector3 ahead) => v.Bar.AimPoint(_game.Arms) is Vector3 a ? (a - from).Dot(ahead) : float.NaN;

    static Vector3 Middle(List<Vector3> of) => of.Aggregate(Vector3.Zero, (a, b) => a + b) / of.Count;

    static float Length(Vessel v)
    {
        var (low, high) = v.Structure.Bounds();
        return (Math.Max(high.X - low.X, Math.Max(high.Y - low.Y, high.Z - low.Z)) + 1) * v.Structure.Grid.CellSize;
    }

    /// <summary>A square of iron held in the air, the middle of its near face at a point: one block, or that many more on each side; its core behind it.</summary>
    Vessel Plate(Vector3 face, float heading, int half)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = half == 0 ? "Post" : "Wall" };
        for (int x = -half; x <= half; x++)
            for (int y = -half; y <= half; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("iron-plated")));
        s.Set(new Int3(0, 0, -1), Building.Make(s, cat.CoreType));
        s.DirtyChunks.Clear();
        return Vessel.SpawnBase(_game.Zone, s, (face + BarTest.Ahead(heading) * (cat.Grid.CellSize * 0.5f)).ToNumerics(), heading);
    }

    // ---- Flying -------------------------------------------------------------------------------------------------

    /// <summary>How a vessel moved over a burst: shots, metres back along its guns' line (and in all), and its pitch, yaw and roll, degrees.</summary>
    readonly record struct Kick(int Shots, float Back, float Across, float Moved, float Pitch, float Yaw, float Roll, float Heading, float Peak, float Spin, float Tonnes, float TurnRate)
    {
        public float Turn => MathF.Sqrt(Pitch * Pitch + Yaw * Yaw + Roll * Roll);
        public override string ToString() => $"{Tonnes:F1} t, gyros {TurnRate:F0}°/s; turned {Pitch:F3}/{Yaw:F3}/{Roll:F3}° (heading {Heading:F3}°, pitch at most {Peak:F2}°, {Spin:F2}°/s left), moved {Moved:F3} m";
    }

    Vessel Spawn(Structure s, Vector3 at, float heading = 0f, bool landed = false)
    {
        Vessel v = Vessel.Spawn(_game.Zone, s, at.ToNumerics(), heading, landed);
        v.Storage.Add("biofuel", 40);
        foreach (string ammo in _game.Zone.Data.Mounts.All.Select(d => d.Ammo).Where(a => a != "").Distinct()) v.Storage.Add(ammo, 20);
        return v;
    }

    IEnumerable<int> Seat(Vessel v)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        v.TakeChair(Chair);
        Check(_game.Survivor.Sit(v) && _game.Survivor.Seated == v, $"{v.Structure.Name}: seated in its chair");
        foreach (int x in _drive.Wait(90)) yield return x; // (it settles in the air, holding still)
    }

    void Leave(Vessel v)
    {
        _game.Survivor.StandUp();
        _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 30f));
        _game.Zone.Remove(v);
    }

    IEnumerable<int> Pick(Vessel v, string gun)
    {
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        foreach (int x in _drive.Tap(Key.Key1 + Array.IndexOf(keys, $"guns.{gun}"))) yield return x;
    }

    /// <summary>The pilot's trigger held so many ticks.</summary>
    IEnumerable<int> Hold(int ticks)
    {
        _game.Controls.PrimaryPressed = true;
        for (int t = 0; t < ticks; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
        }
        _game.Controls.Primary = false;
    }

    /// <summary>The trigger held long enough for one volley of the cannons (a shot each), or for a burst of three.</summary>
    const int Volley = 20, Burst = 200;

    /// <summary>A deck flown in the sky, its cannons fired from the bar with the trigger held so many ticks.</summary>
    IEnumerable<int> Flown(Structure s, Vector3 at, int ticks, Action<Kick> result, string shot = null)
    {
        Vessel v = Spawn(s, at);
        foreach (int x in Seat(v)) yield return x;
        foreach (int x in Pick(v, "gun-cannon")) yield return x;
        foreach (int x in Measure(v, Hold(ticks), result, shot, 12)) yield return x;
        Leave(v);
    }

    /// <summary>A deck flown in the sky, one of its roof cannons fired once, straight into the one shot path.</summary>
    IEnumerable<int> OneShot(Structure s, Vector3 at, Action<Kick> result, string shot)
    {
        Vessel v = Spawn(s, at);
        foreach (int x in Seat(v)) yield return x;
        Int3 gun = v.Structure.Blocks().First(b => v.Structure.TypeOf(b.block).Id == "gun-cannon").pos;
        IEnumerable<int> Once()
        {
            for (int t = 0; t < 20; t++)
            {
                v.Bar.Shoot(gun, _game.Local, _game.Arms, 1f / 60f, t == 0, t == 0);
                yield return 0;
            }
        }
        foreach (int x in Measure(v, Once(), result, shot, 12)) yield return x;
        Leave(v);
    }

    /// <summary>A turret's fire input held so many shots' worth, straight into the one shot path; or the same time let pass with no shot asked of it.</summary>
    IEnumerable<int> Turret(Vessel v, Int3 at, int shots, bool fire = true)
    {
        WeaponDef def = _game.Zone.Data.Mounts.OfItem(v.Structure.TypeOf(v.Structure.Get(at)).Id);
        int ticks = (int)(60f * def.SecondsPerShot * (shots - 1)) + 30;
        for (int t = 0; t < ticks; t++)
        {
            if (fire) v.Bar.Shoot(at, _game.Local, _game.Arms, 1f / 60f, true, t == 0);
            yield return 0;
        }
    }

    static Int3 TurretAnchor(Vessel v) => v.Structure.Blocks().First(b => v.Structure.TypeOf(b.block).Id == "turret-flak").pos;

    /// <summary>
    /// Runs a burst, lets it settle a second and a half, and says how the vessel moved: along the line back from its first shot, its
    /// highest pitch on the way, and the turn left in it at the end. <paramref name="shot"/> is saved <paramref name="after"/> ticks
    /// after the first shot.
    /// </summary>
    IEnumerable<int> Measure(Vessel v, IEnumerable<int> burst, Action<Kick> result, string shot = null, int after = 40)
    {
        N.Vector3 at = v.Body.InParentPosition;
        N.Quaternion was = v.Body.InParentRotation;
        float peak = 0f;
        float Pitch()
        {
            N.Quaternion q = N.Quaternion.Normalize(N.Quaternion.Conjugate(was) * v.Body.InParentRotation);
            return (q.W < 0f ? -q.X : q.X) * 2f * 180f / MathF.PI;
        }
        int fired = _game.Arms.MountedFired, live = 0;
        Vector3 line = default;
        foreach (int x in burst)
        {
            if (line == default && _game.Arms.MountedFired > fired)
                foreach (ref readonly Shot s in _game.Arms.Pool.Shots.AsSpan())
                    if (s.Live) line = s.Vel.ToGodot().Normalized();
            if (shot != null && _game.Arms.MountedFired > fired && ++live == after) Frame(v, shot);
            if (MathF.Abs(Pitch()) > MathF.Abs(peak)) peak = Pitch();
            yield return x;
        }
        for (int t = 0; t < 90; t++)
        {
            if (MathF.Abs(Pitch()) > MathF.Abs(peak)) peak = Pitch();
            yield return 0;
        }
        _game.FixedCamera = null;
        N.Vector3 moved = v.Body.InParentPosition - at;
        N.Quaternion d = N.Quaternion.Normalize(N.Quaternion.Conjugate(was) * v.Body.InParentRotation);
        if (d.W < 0f) d = -d;
        float deg = 2f * 180f / MathF.PI;
        N.Vector3 back = -line.ToNumerics(), flat = moved - back * N.Vector3.Dot(moved, back);
        result(new Kick(_game.Arms.MountedFired - fired, N.Vector3.Dot(moved, back), new N.Vector2(flat.X, flat.Z).Length(), moved.Length(), d.X * deg, d.Y * deg, d.Z * deg, HeadingOf(v.Body.InParentRotation) - HeadingOf(was),
            peak, ((v.Controller as VesselController)?.LocalSpin.Length() ?? 0f) * 180f / MathF.PI, v.Body.Mass / 1000f, v.Stats?.TurnRate ?? 0f));
    }

    /// <summary>Which way a rotation's nose points over the ground, degrees.</summary>
    static float HeadingOf(N.Quaternion q)
    {
        N.Vector3 f = MathX.Rotate(q, -N.Vector3.UnitZ);
        return MathF.Atan2(f.X, -f.Z) * 180f / MathF.PI;
    }

    /// <summary>A rocket turret's blast just off the starboard side of the deck's bow, at deck height.</summary>
    IEnumerable<int> Blast(Vessel v)
    {
        WeaponDef rocket = _game.Zone.Data.Mounts.Get("turret-rocket");
        float cell = v.Structure.Grid.CellSize;
        N.Vector3 side = MathX.Rotate(v.Body.InParentRotation, N.Vector3.UnitX);
        N.Vector3 at = v.Body.InParentPoint(new N.Vector3(3.5f, 0.5f, -3.5f) * cell) + side * 0.8f;
        var s = new Shot { Live = true, Def = rocket, Source = _game.Local.Id, Pos = at, Vel = -side, Damage = rocket.Damage, State = ShotState.Flying };
        _game.Arms.Blast(ref s, at, side, rocket.Blast);
        yield return 0;
    }

    // ---- Hover and base -----------------------------------------------------------------------------------------

    IEnumerable<int> Hover(Vector3 site, float heading)
    {
        Fit fit = Margin with { Lift = 1.5f, Hover = true };
        Vessel v = Spawn(Deck("Hover deck", fit, Turret), site + Vector3.Up * 4f);
        foreach (int x in Seat(v)) yield return x;
        Int3 turret = TurretAnchor(v);
        Check(v.Structure.Aim(turret, MathF.PI / 2f, 0f), "the hover deck's turret aims out to its side");
        Transform3D eye = Frame(v, "hover-before.png", astern: true);
        foreach (int x in _drive.Wait(2)) yield return x;
        Kick still = default, hover = default;
        foreach (int x in Measure(v, Turret(v, turret, 2, fire: false), k => still = k)) yield return x;
        Check(still.Shots == 0 && still.Moved < 0.05f,
            $"in Hover Mode, with no shot asked of its turret, it stays where it is: {still.Moved:F3} m in the time its shots are given, {still.Shots} fired by itself ({still})");
        foreach (int x in Measure(v, Turret(v, turret, 2), k => hover = k)) yield return x;
        if (_shots != null)
        {
            Frame(v, "hover-after.png", from: eye);
            foreach (int x in _drive.Wait(2)) yield return x;
            _game.FixedCamera = null;
        }
        // (Its plates tilt it with the ground it slides over; the shots never turn its heading over the ground.)
        Check(hover.Shots > 0 && hover.Back > 0.1f && hover.Across < 0.2f * hover.Back && MathF.Abs(hover.Heading) < 0.05f,
            $"in Hover Mode its side turret's {hover.Shots} shots push it {hover.Back:F2} m flat along the ground away from them ({hover.Across:F2} m across it), its heading turned {hover.Heading:F3}° ({hover})");

        // Switched to Base Mode: it comes down and anchors, and its gun moves it not at all.
        v.SwitchMode(CoreMode.Base);
        for (int t = 0; t < 600 && !v.IsBase; t++) yield return 0;
        Check(v.IsBase, "switched to Base Mode, it comes to rest and anchors");
        Kick fixedKick = default;
        _game.Hands.ResetPeaks();
        foreach (int x in Measure(v, Turret(v, turret, 2), k => fixedKick = k)) yield return x;
        WeaponDef flak = _game.Zone.Data.Mounts.Get("turret-flak");
        float shake = _game.Hands.PeakShake, rule = Slice.Player.Hands.KickShake(flak.Recoil, v.Body.Mass);
        Check(shake > 0f && MathF.Abs(shake - rule) < 1e-3f, $"its crew still feel its shots: a shake of {shake:F2}, its kick over its {v.Body.Mass / 1000f:F1} t ({rule:F2})");
        Check(fixedKick.Shots > 0 && fixedKick.Moved < 1e-4f && fixedKick.Turn < 1e-3f, $"as a base its turret's {fixedKick.Shots} shots move it not at all ({fixedKick.Moved:F6} m, {fixedKick.Turn:F5}°)");
        Leave(v);
    }

    // ---- Shake ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// The same cannon fired from a light deck and a heavy one (owner, 13 Dec: the shake is "proportionate the kick of the weapon and the
    /// mass of the structure"): their pilots' shakes stand in the ratio of the decks' masses, the light one's the harder.
    /// </summary>
    IEnumerable<int> Shakes(Vector3 site)
    {
        WeaponDef cannon = _game.Zone.Data.Mounts.Get("mount-cannon");
        var felt = new List<(float Tonnes, float Peak)>();
        foreach (var (name, fit) in new[] { ("Light deck", Margin), ("Heavy deck", Spare) })
        {
            Vessel v = Spawn(Deck(name, fit, _ => { }), site + Vector3.Up * 3f, landed: true);
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in Seat(v)) yield return x;
            _game.Hands.ResetPeaks();
            Vector3 muzzle = v.ToWorld(new N.Vector3(0f, 3f, -4f) * v.Structure.Grid.CellSize);
            _game.Arms.FireMounted(cannon, muzzle, Vector3.Up, Vector3.Zero, v, _game.Local);
            foreach (int x in _drive.Wait(5)) yield return x;
            felt.Add((v.Body.Mass / 1000f, _game.Hands.PeakShake));
            Leave(v);
        }
        var (light, heavy) = (felt[0], felt[1]);
        float ratio = heavy.Peak > 0f ? light.Peak / heavy.Peak : float.NaN, masses = heavy.Tonnes / light.Tonnes;
        Check(light.Peak > heavy.Peak && MathF.Abs(ratio / masses - 1f) < 0.02f,
            $"one cannon's shot shakes the pilot of a {light.Tonnes:F1} t deck {light.Peak:F2} and of a {heavy.Tonnes:F1} t deck {heavy.Peak:F2}: {ratio:F2} times as hard, the masses' ratio {masses:F2}");
    }

    // ---- Shots ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The camera set on a vessel from its starboard beam (or from astern, high), or held where <paramref name="from"/> put it, and the
    /// view saved once drawn; it says where the camera stood.
    /// </summary>
    Transform3D Frame(Vessel v, string name, bool astern = false, Transform3D? from = null)
    {
        Vector3 c = v.Body.InParentCenterOfMass.ToGodot();
        Vector3 right = MathX.Rotate(v.Body.InParentRotation, N.Vector3.UnitX).ToGodot(), ahead = MathX.Rotate(v.Body.InParentRotation, -N.Vector3.UnitZ).ToGodot();
        Vector3 eye = astern ? c - ahead * 26f + right * 4f + Vector3.Up * 9f : c + right * 13f + ahead * 1f + Vector3.Up * 2f;
        Transform3D at = from ?? new Transform3D(Basis.LookingAt(c - eye, Vector3.Up), eye);
        if (_shots == null) return at;
        _game.FixedCamera = at;
        Shot(name);
        return at;
    }

    /// <summary>The view saved once this frame is drawn.</summary>
    void Shot(string name)
    {
        if (_shots == null) return;
        string file = System.IO.Path.Combine(_shots, name);
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        }
    }
}
