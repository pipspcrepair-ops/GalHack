using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Physics;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using Slice.Construction;
using Slice.Game;
using Slice.Vehicles;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Vehicles never sink into what they hit, and stay operable after any knock (the owner's bug: a vehicle that
/// partly phased into the ground could no longer be operated). On a fresh random world, in Survival and then in
/// Creative, for each vehicle kind: a crash into the ground at speed, a steep-angle hit, a drop off a height and a
/// placement that overlaps the ground, against the terrain and against a place's blocks. During and after each its
/// deepest overlap with anything solid stays under a stated tolerance, and with the rider kept in the seat it
/// takes input and moves away under its own control. The hover bike also hops, standing and at full boost, and
/// stays level in the air and lands rideable; thrown onto its roof it rights itself and drives on without a
/// remount. After those (as test-build ran them): ridden at a trunk and a crown it stops short of each, and in Survival it comes
/// from the pack and goes back by the game's own keys (VehicleGroundTest.Controls). Heavy ships break trees, light ones land on or
/// clear a crown (VehicleGroundTest.Woods; --woods-only for those alone, --no-woods for all but those and the rams); trees stop and hurt what flies into them (VehicleGroundTest.Rams). Run with:
///   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/VehicleGroundTest.tscn
/// </summary>
public partial class VehicleGroundTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Dictionary<string, string> _args = new();

    /// <summary>The deepest a hover bike's hull may go into anything solid, m.</summary>
    const float BikeTolerance = 0.05f;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100; // checks after the game has stepped
        ProcessPriority = 1000; // and each drawn frame after it has posed the figure
        GalHack.Testing.Backstop.Limit(20);
        if (MinSpec.Apply(_args)) // (--minspec=1, with --wood-frames: as PopRoute sets its picture up)
        {
            DisplayServer.WindowSetCurrentScreen(int.Parse(_args["screen"]));
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
        }
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (MinSpec.On) MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    IEnumerable<int> Scenarios()
    {
        string[] args = OS.GetCmdlineUserArgs();
        // TEST SHORTCUT: generators burn no fuel; this tests flight and handling, not fuel (PowerTest does).
        _game = new Game.Game { FreePower = true, Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        // The weather stays live (a bike's own drag through the air is part of what tipped it); the creatures keep still.
        _game.Zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "VehicleGroundTest's subject is the vehicles, never the rider's body");
        GD.Print($"-- world {_game.World} --");
        foreach (GameMode mode in args.Contains("--woods-only") || args.Contains("--rams-only") ? Array.Empty<GameMode>() : new[] { GameMode.Survival, GameMode.Creative })
        {
            _game.Mode = mode;
            GD.Print($"== {mode} ==");
            foreach (int x in ToPlace()) yield return x;
            if (!args.Contains("--vessels-only")) foreach (int x in Bike(mode.ToString())) yield return x;
            if (!args.Contains("--bike-only")) foreach (int x in Vessels(mode.ToString())) yield return x;
        }
        _game.Mode = GameMode.Creative;
        if (args.Contains("--bike-only") || args.Contains("--no-woods")) yield break;
        bool woods = args.Contains("--woods-only"), rams = args.Contains("--rams-only"); // (both: both)
        if (woods || !rams) foreach (int x in Woods()) yield return x;
        if (rams || !woods) foreach (int x in TreeRams()) yield return x;
    }

    // ---- Where ----------------------------------------------------------------------------------

    /// <summary>A heading with nothing in the way for a good run.</summary>
    Vector3 ClearWay(Vector3 at)
    {
        for (int k = 0; k < 16; k++)
        {
            Vector3 way = new Vector3(0f, 0f, -1f).Rotated(Vector3.Up, k * Mathf.Tau / 16f);
            if (Open(at, way, 60f, 45f)) return way;
        }
        return new Vector3(0f, 0f, -1f);
    }

    /// <summary>
    /// Nothing in the way along a heading for this far, for the bike's whole width, low and high, as its own rays see it (a trunk
    /// beside its line stops it), over ground a rider would take this far: no bank steeper than one in two, no water.
    /// </summary>
    bool Open(Vector3 at, Vector3 way, float clear, float ridden)
    {
        Vector3 side = Vector3.Up.Cross(way).Normalized() * 0.7f;
        bool blocked = _game.Bikes.Blocked(at + Vector3.Up * 1.4f, way, clear);
        foreach (float s in new[] { -1f, 0f, 1f })
            blocked = blocked || _game.Bikes.Blocked(at + Vector3.Up * 0.3f + side * s, way, clear) || _game.Bikes.Blocked(at + Vector3.Up * 0.8f + side * s, way, clear);
        if (blocked) return false;
        float last = _game.Bikes.SolidAt(at.X, at.Z, at.Y + 1.5f);
        for (float d = 1.5f; d <= ridden; d += 1.5f)
        {
            Vector3 p = at + way * d;
            float h = _game.Bikes.SurfaceAt(p.X, p.Z, last + 2f, out bool wet);
            if (h - last >= 0.7f || wet) return false; // a step down (a roof's edge) is ridden off
            last = h;
        }
        return true;
    }

    static float YawOf(Vector3 way) => MathF.Atan2(-way.X, -way.Z);

    // ---- The hover bike -------------------------------------------------------------------------
    /// <summary>
    /// How deep the bike's hull is in anything solid, m, measured apart from the bike's own rule (<see cref="Into"/>): the hull's box
    /// against the collision shapes of the layers asked for (the ground's, a place's blocks and hulls; or the flora's).
    /// </summary>
    float Sunk(HoverBike bike, uint mask = GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull)
    {
        Basis b = bike.Attitude;
        return Into(new[] { ((Shape3D)_bikeHull, new Transform3D(b, bike.Position + b * ((HoverBike.HullMin + HoverBike.HullMax) * 0.5f))) }, null, mask);
    }

    readonly BoxShape3D _bikeHull = new() { Size = HoverBike.HullMax - HoverBike.HullMin };

    /// <summary>How far round a forced upset's spot nothing but the ground may be solid, m: the bike rights itself and rides a second off (up to 20 m).</summary>
    const float OpenClearance = 20f;

    /// <summary>
    /// Open ground for a forced upset near the bike: a flat, dry spot where nothing but the ground is solid (no place's blocks, no structure
    /// or hull) within <see cref="OpenClearance"/> each way from the ground to 4 m over it. Each spot is measured only on live collision:
    /// the bike is held still over it, as a sleeper's set-down is (T1.9's rule: the ground's columns round it live), and the places in
    /// reach stood, before it counts; the nearest clear one found, and whether its collision was live.
    /// </summary>
    IEnumerable<int> OpenGround(HoverBike bike, Action<Vector3, float, bool> found)
    {
        var play = new Playthrough(_game);
        Vector3 from = bike.Position, best = from;
        float clear = -1f;
        bool live = false;
        for (int k = -1; k < 16 && clear < OpenClearance; k++)
        {
            Vector3 spot = k < 0 ? from : play.FlatSpot(from, 25f + 20f * k, startAngle: k * 0.9f, span: 6f);
            if (k >= 0 && _game.Zone.Planet.WaterSurfaceAt(spot) != null) continue;
            bool ready = false;
            foreach (int x in HoldBike(bike, spot, r => ready = r)) yield return x;
            float c = ready ? Clearance(spot) : -1f;
            if (c > clear) (best, clear, live) = (spot, c, ready);
        }
        if (bike.Position.DistanceTo(best + Vector3.Up * 0.6f) > 0.5f)
            foreach (int x in HoldBike(bike, best, r => live = r)) yield return x;
        found(best, MathF.Max(clear, 0f), live);
    }

    /// <summary>
    /// The bike held still over a spot (its rider on it) till the spot's collision is live: the ground's columns round it, by the same
    /// query a sleeper's set-down is held on (T1.9), and the places in reach stood. At most 10 s; whether it got there.
    /// </summary>
    IEnumerable<int> HoldBike(HoverBike bike, Vector3 spot, Action<bool> ready)
    {
        Vector3 over = spot + Vector3.Up * 0.6f;
        bool Live() => _game.Zone.Streamer.ReadyAround(spot, 1, needCollision: true) && _game.Zone.Pois.Built;
        for (int t = 0; t < 600 && !Live(); t++)
        {
            bike.Position = over;
            bike.Velocity = Vector3.Zero;
            yield return 0;
        }
        bike.Position = over;
        bike.Velocity = Vector3.Zero;
        ready(Live());
    }

    /// <summary>How far each way round a spot nothing but the ground is solid, m (in 4 m steps, to <see cref="OpenClearance"/>).</summary>
    float Clearance(Vector3 spot)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        Node ground = _game.Zone.Streamer;
        float ok = 0f;
        for (float r = 4f; r <= OpenClearance; r += 4f)
        {
            var q = new PhysicsShapeQueryParameters3D { Shape = new BoxShape3D { Size = new Vector3(2f * r, 3.6f, 2f * r) }, Transform = new Transform3D(Basis.Identity, spot + Vector3.Up * 2.2f), CollisionMask = GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull, Margin = 0f };
            bool other = space.IntersectShape(q, 32).Any(d => d["collider"].AsGodotObject() is not Node n || n.GetParent() != ground);
            if (other) break;
            ok = r;
        }
        return ok;
    }

    /// <summary>A ridden bike's case: the rider stays seated throughout; afterwards it takes the throttle and rides off.</summary>
    sealed class Watch
    {
        public float Sunk, AirTilt, Tilt, AirPitch, AirRoll, Takeoff, AirGain;
        public bool WasGrounded = true;
        public bool Toppled, Flew;
    }

    IEnumerable<int> Observe(HoverBike bike, Watch w, int ticks, Func<bool> done = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return 0;
            w.Sunk = MathF.Max(w.Sunk, Sunk(bike));
            float tilt = Mathf.RadToDeg(bike.Attitude.Y.AngleTo(Vector3.Up));
            w.Tilt = MathF.Max(w.Tilt, tilt);
            if (!bike.Grounded)
            {
                if (w.WasGrounded) w.Takeoff = tilt; // the lean to the slope it left from
                w.AirGain = MathF.Max(w.AirGain, tilt - w.Takeoff);
                Basis b = bike.Attitude;
                w.AirTilt = MathF.Max(w.AirTilt, tilt);
                w.AirPitch = MathF.Max(w.AirPitch, MathF.Abs(Mathf.RadToDeg(MathF.Asin(Math.Clamp(-b.Z.Dot(Vector3.Up), -1f, 1f)))));
                w.AirRoll = MathF.Max(w.AirRoll, MathF.Abs(Mathf.RadToDeg(MathF.Asin(Math.Clamp(b.X.Dot(Vector3.Up), -1f, 1f)))));
                w.Flew = true;
            }
            w.WasGrounded = bike.Grounded;
            w.Toppled |= bike.Toppled;
            Face(bike);
            if (done != null && i > 2 && done()) yield break;
        }
    }

    /// <summary>Back on its cushion, upright and still enough to judge.</summary>
    static bool Steady(HoverBike bike) => !bike.Toppled && bike.Grounded && bike.Tilt < 0.15f && MathF.Abs(bike.Velocity.Y) < 0.5f;

    /// <summary>With the rider still on: full throttle for a second, and it goes.</summary>
    IEnumerable<int> RidesOff(HoverBike bike, string mode, string what, Watch w)
    {
        for (int i = 0; i < 300 && !Steady(bike); i++) yield return 0;
        // The rider looks along a clear way, as a rider picks a line, and the bike comes round to it.
        _game.Survivor.Yaw = YawOf(ClearWay(bike.Position));
        for (int i = 0; i < 90 && MathF.Abs(Mathf.Wrap(bike.Yaw - _game.Survivor.Yaw, -MathF.PI, MathF.PI)) > 0.05f; i++) yield return 0;
        bool seated = _game.Survivor.OnBike == bike;
        Vector3 from = bike.Position;
        _game.Controls.Hold(Key.W);
        string was = _segment;
        _segment = $"riding off {what}";
        _judgeTravel = false;
        int took = -1;
        for (int i = 0; i < 60; i++)
        {
            _straight = i > 30 && Aligned(bike);
            foreach (int x in Observe(bike, w, 1)) yield return x;
            if (took < 0 && new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length() > 1f) took = i;
        }
        _straight = false;
        _judgeTravel = true;
        _segment = was;
        float throttle = bike.Throttle;
        _game.Controls.Hold(Key.W, false);
        float ran = new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length();
        string way = "";
        if (ran <= 3f && _game.Survivor.OnBike == bike)
        {
            // Nose against something on its line (a trunk, a wall, a bank): the rider backs off it, as anyone would.
            from = bike.Position;
            _game.Controls.Hold(Key.S);
            for (int i = 0; i < 60; i++)
            {
                foreach (int x in Observe(bike, w, 1)) yield return x;
                if (took < 0 && new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length() > 1f) took = i;
            }
            _game.Controls.Hold(Key.S, false);
            ran = new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length();
            way = " in reverse";
        }
        if (ran <= 3f)
            GD.Print($"  (stuck: throttle {throttle}, ridden {bike.Ridden}, grounded {bike.Grounded}, toppled {bike.Toppled}, water {bike.OnWater}, speed {bike.Speed:F1}, at {bike.Position}, "
                + $"blocked ahead {_game.Bikes.Blocked(bike.Position + Vector3.Up * 0.5f, bike.Forward, 2f)}, ground here {_game.Bikes.SolidAt(bike.Position.X, bike.Position.Z, bike.Position.Y + 1.5f):F2}, "
                + $"ahead {_game.Bikes.SolidAt(bike.Position.X + bike.Forward.X * 2f, bike.Position.Z + bike.Forward.Z * 2f, bike.Position.Y + 1.5f):F2}, dead {_game.Suit.Dead}, menu {_game.Menu.IsOpen}, push-out {_game.Bikes.PushOut(bike.Attitude, bike.Position)})");
        if (ran <= 3f)
            foreach (float h in new[] { 0.3f, 0.8f })
                foreach (float s in new[] { -0.6f, 0f, 0.6f })
                {
                    Vector3 o = bike.Position + Vector3.Up * h + bike.Forward.Cross(Vector3.Up).Normalized() * -s;
                    var hit = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(o, o + bike.Forward * 1.6f, GalHack.Physics.Layers.PlayerMask));
                    if (hit.Count > 0) GD.Print($"    ray {h} {s}: {(hit["collider"].AsGodotObject() as Node)?.Name ?? "a body with no node"} at {((Vector3)hit["position"]).DistanceTo(o):F2} m, normal {hit["normal"]}");
                }
        Check(seated && _game.Survivor.OnBike == bike && (ran > 3f || way != "" && ran > 2f) && w.Sunk < BikeTolerance,
            $"{mode}, hover bike, {what}: deepest {w.Sunk * 100f:F1} cm into anything solid (tolerance {BikeTolerance * 100f:F0} cm), tilted at most {w.Tilt:F0}°{(w.Toppled ? ", toppled and righted itself" : "")}; the rider still seated, it rides {ran:F1} m off{way} in a second under its own throttle, moving a metre {(took >= 0 ? $"{took / 60f:F2} s" : "never")} after it");
        // Brought to a stop again for the next case.
        _game.Controls.Hold(Key.S);
        for (int i = 0; i < 90 && bike.Speed > 0.5f; i++) yield return 0;
        _game.Controls.Hold(Key.S, false);
    }

    IEnumerable<int> Bike(string mode)
    {
        GD.Print($"-- {mode}: the hover bike --");
        Vector3 spot = _openGround = new Playthrough(_game).FlatSpot(_game.Survivor.WorldFeet, 14f, span: 14f); // (dry and level, and clear of every place and road's works: by the land alone it was once a cutting under a road)
        foreach (int x in Afoot(spot)) yield return x;
        Vector3 way = ClearWay(spot);
        bool survival = mode == nameof(GameMode.Survival);
        HoverBike bike = _game.Bikes.Place(spot + way * 3f, YawOf(way));
        GD.Print($"  (tested at {bike.Position.X:F1}, {bike.Position.Z:F1}, heading {Mathf.RadToDeg(bike.Yaw):F0}°)"); // (what it meets is the spot's: two runs are alike only on one)
        Check(_game.Survivor.Mount(bike), $"{mode}: on the hover bike");
        _game.Survivor.Yaw = bike.Yaw;
        _game.ThirdPerson = true; // the rider's figure is drawn and posed on the bike
        foreach (int x in _drive.Wait(20)) yield return x;

        // The owner's case first: ridden flat out into a steep bank and into a wall, the rider seated.
        foreach (int x in RamInto(bike, mode, "ridden into a steep bank", Bank)) yield return x;
        foreach (int x in RamInto(bike, mode, "ridden into a wall", Wall)) yield return x;

        // First, turning under throttle (where the owner saw the model pivot away from forward).
        _face = new Facing();
        foreach (int x in Turns(bike, mode)) yield return x;
        ReportFacing(mode, "through steady turns under throttle (A, D and the mouse, both ways, at low and full speed and on boost) and as each straightens out");
        _face = new Facing();

        // Back on the open ground it started on for the rest (the turns roam), stopped: still coasting, it would lean to one slope after another.
        bike.Position = _openGround + Vector3.Up * HoverBike.Hover;
        bike.Velocity = Vector3.Zero;
        bike.Settle();
        foreach (int x in _drive.Wait(30)) yield return x;

        // Its cushion, the hover vessels' own spring: dropped from 1.5× its ride height and knocked up as off a bump, it
        // gives, bobs once or twice and settles, and never pitches or rolls for it. In still air: a wind leans it up to 3.4° each way.
        bool still = _game.Zone.Weather.Bridge.Calm;
        _game.Zone.Weather.Bridge.Calm = true;
        foreach (var (what, knock) in new[] { ("dropped from 1.5× ride height", 0f), ("knocked up 2.5 m/s as off a bump", 2.5f) })
        {
            _segment = $"cushion, {what}";
            bike.Settle();
            foreach (int x in _drive.Wait(60)) yield return x;
            if (knock > 0f) bike.Throw(Vector3.Up * knock, Vector3.Zero);
            else bike.Position += Vector3.Up * HoverBike.Hover * 0.5f;
            float overshoot = 0f, dev = 0f, rest = Mathf.RadToDeg(bike.Attitude.Y.AngleTo(Vector3.Up)), worstTilt = rest;
            int bobs = 0, side = 0, last = 0;
            for (int i = 0; i < 240; i++)
            {
                yield return 0;
                dev = bike.Position.Y - _game.Bikes.SurfaceAt(bike.Position.X, bike.Position.Z, bike.Position.Y + 1.5f, out _) - HoverBike.Hover;
                if (dev < 0f) overshoot = MathF.Max(overshoot, -dev);
                int s = dev > 0.03f ? 1 : dev < -0.03f ? -1 : 0;
                if (s != 0) last = i;
                if (s != 0 && s != side) { bobs++; side = s; }
                worstTilt = MathF.Max(worstTilt, Mathf.RadToDeg(bike.Attitude.Y.AngleTo(Vector3.Up)));
            }
            float settle = (last + 1) / 60f;
            GD.Print($"INFO  {mode}, hover bike cushion, {what}: overshoot {overshoot:F2} m, {bobs} bobs over 3 cm, settled within 3 cm in {settle:F2} s, off {dev * 100f:F1} cm at the end, tilted {worstTilt:F1}° at most ({rest:F1}° at rest)");
            Check(overshoot > 0.02f && bobs <= 3 && settle < 3f && MathF.Abs(dev) < 0.02f && worstTilt - rest < 2f,
                $"{mode}, hover bike rides the cushion ({what}): gives {overshoot:F2} m past its ride height, bobs {bobs} times, settles in {settle:F2} s within {MathF.Abs(dev) * 100f:F1} cm, never tilted more than {worstTilt - rest:F1}° past its rest by it");
        }

        _game.Zone.Weather.Bridge.Calm = still;

        // Hops standing: straight up and down, level all the way, never a flip.
        _segment = "hopping standing";
        var w = new Watch();
        for (int h = 0; h < 6; h++)
        {
            _game.Controls.Hold(Key.Space);
            foreach (int x in Observe(bike, w, 3)) yield return x;
            _game.Controls.Hold(Key.Space, false);
            foreach (int x in Observe(bike, w, 150, () => Steady(bike))) yield return x;
        }
        Check(w.Flew && w.AirGain < 4f && !w.Toppled, $"{mode}, hover bike: six hops standing, each straight up and level in the air (at most {w.AirPitch:F1}° pitch, {w.AirRoll:F1}° roll; never more than {w.AirGain:F1}° past its lean to the ground it left), no flip");
        foreach (int x in RidesOff(bike, mode, "after the standing hops", w)) yield return x;

        // Hops at full boost: its own speed's drag once tipped it back past its gyro and flipped it.
        _segment = "hopping at full boost";
        w = new Watch();
        _game.Survivor.Yaw = bike.Yaw = YawOf(ClearWay(bike.Position));
        _game.Controls.Hold(Key.W);
        _game.Controls.Hold(Key.Shift);
        foreach (int x in Observe(bike, w, 90)) yield return x;
        float top = bike.Speed;
        for (int h = 0; h < 5; h++)
        {
            _game.Controls.Hold(Key.Space);
            foreach (int x in Observe(bike, w, 3)) yield return x;
            _game.Controls.Hold(Key.Space, false);
            foreach (int x in Observe(bike, w, 150, () => bike.Grounded && !bike.Toppled)) yield return x;
            foreach (int x in Observe(bike, w, 10)) yield return x;
        }
        _game.Controls.Hold(Key.W, false);
        _game.Controls.Hold(Key.Shift, false);
        Check(w.Flew && w.AirGain < 4f && !w.Toppled, $"{mode}, hover bike: five hops at {top:F0} m/s, each level in the air (at most {w.AirPitch:F1}° pitch, {w.AirRoll:F1}° roll; never more than {w.AirGain:F1}° past its lean to the ground it left), no flip");
        foreach (int x in RidesOff(bike, mode, "after the hops at speed", w)) yield return x;

        // Thrown onto its roof (a tornado's fling, a cliff): the rider stays on; it rights itself and drives.
        _segment = "thrown onto its roof and righting itself";
        w = new Watch();
        bike.Throw(Vector3.Up * 9f, bike.Forward * 9f);
        foreach (int x in Observe(bike, w, 600, () => w.Toppled && Steady(bike))) yield return x;
        Check(w.Tilt > 120f, $"{mode}, hover bike: thrown over ({w.Tilt:F0}° from upright at worst)");
        foreach (int x in RidesOff(bike, mode, "thrown onto its roof", w)) yield return x;

        // Forced upsets, the rider seated throughout: laid upside down, on its side, and on its side half buried in the ground.
        foreach (var (what, roll, sink) in new[] { ("laid upside down", MathF.PI, 0f), ("laid on its side", MathF.PI / 2f, 0f), ("laid on its side half buried", MathF.PI / 2f, 0.7f) })
        {
            _segment = what;
            // Each upset sets up its own ground: open and flat, clear of any place's blocks or structure, never where the last case's
            // ride-off left the bike (a set-down at the terrain's height inside a place's blocks was found 1 m into them).
            Vector3 open = Vector3.Zero;
            float clear = 0f;
            bool live = false;
            foreach (int x in OpenGround(bike, (a, c, l) => (open, clear, live) = (a, c, l))) yield return x;
            Check(clear >= OpenClearance && live, $"{mode}, hover bike, {what}: set down on open ground, nothing but the ground solid within {OpenClearance:F0} m (at {open}; clear {clear:F0} m; its collision live {live})");
            foreach (int x in Observe(bike, new Watch(), 30, () => Steady(bike))) yield return x;
            w = new Watch();
            bike.Lay(new Basis(bike.Forward, roll));
            float ground = _game.Zone.Grounds.Natural(bike.Position.X, bike.Position.Z);
            bike.Position = new Vector3(bike.Position.X, ground + 0.3f - sink, bike.Position.Z);
            int t = 0;
            bool seatedAll = true;
            for (; t < 600 && !(Steady(bike) && Sunk(bike) < BikeTolerance); t++)
            {
                foreach (int x in Observe(bike, w, 1)) yield return x;
                seatedAll &= _game.Survivor.OnBike == bike;
            }
            float yaw = bike.Yaw;
            _game.Controls.Hold(Key.W);
            _game.Controls.Hold(Key.D);
            foreach (int x in Observe(bike, w, 40)) yield return x;
            _game.Controls.Hold(Key.D, false);
            _game.Controls.Hold(Key.W, false);
            float steered = Mathf.RadToDeg(MathF.Abs(Mathf.Wrap(bike.Yaw - yaw, -MathF.PI, MathF.PI)));
            Check(t < 600 && seatedAll && steered > 10f,
                $"{mode}, hover bike, {what}: it rights itself and comes clear in {t / 60f:F2} s, the rider seated throughout; then throttle and steering turn it {steered:F0}° as it goes");
            foreach (int x in RidesOff(bike, mode, what, w)) yield return x;
        }

        // A drop off a height.
        _segment = "dropped, crashed and set into the ground";
        w = new Watch();
        bike.Position += Vector3.Up * 25f;
        foreach (int x in Observe(bike, w, 300, () => Steady(bike))) yield return x;
        foreach (int x in RidesOff(bike, mode, "dropped 25 m", w)) yield return x;

        // Into the ground at speed, nose first at a steep angle.
        w = new Watch();
        bike.Position += Vector3.Up * 8f;
        bike.Throw(bike.Forward * 20f + Vector3.Down * 25f, bike.Right * -2.5f);
        foreach (int x in Observe(bike, w, 400, () => Steady(bike))) yield return x;
        foreach (int x in RidesOff(bike, mode, "a steep hit at speed (nose down, 32 m/s)", w)) yield return x;

        // A sideways crash at speed, rolled.
        w = new Watch();
        bike.Position += Vector3.Up * 5f;
        bike.Throw(bike.Right * 25f + Vector3.Down * 15f, bike.Forward * 4f);
        foreach (int x in Observe(bike, w, 400, () => Steady(bike))) yield return x;
        foreach (int x in RidesOff(bike, mode, "a crash rolling sideways at 29 m/s", w)) yield return x;

        // Placed half in the ground: pushed straight out, the first tick on.
        w = new Watch();
        bike.Position = new Vector3(bike.Position.X, _game.Zone.Grounds.Natural(bike.Position.X, bike.Position.Z) - 0.6f, bike.Position.Z);
        foreach (int x in Observe(bike, w, 300, () => Steady(bike))) yield return x;
        foreach (int x in RidesOff(bike, mode, "set down 0.6 m into the ground", w)) yield return x;

        // Against a place's blocks: dropped onto its top, and set down partly into it.
        if (_placeTop is Vector3 roof)
        {
            w = new Watch();
            // (Held over it till the place stands: it goes when nobody is near, and the cases before went where they went.)
            for (int t = 0; t < 1800 && _game.Zone.Places.PlaceOf(_placeSite) is not { Ready: true }; t++)
            {
                (bike.Position, bike.Velocity) = (roof + Vector3.Up * 10f, Vector3.Zero);
                yield return 0;
            }
            bike.Position = roof + Vector3.Up * 10f;
            foreach (int x in Observe(bike, w, 300, () => Steady(bike))) yield return x;
            foreach (int x in RidesOff(bike, mode, "dropped 10 m onto a place's blocks", w)) yield return x;
            w = new Watch();
            bike.Position = roof - Vector3.Up * 0.4f;
            foreach (int x in Observe(bike, w, 300, () => Steady(bike))) yield return x;
            foreach (int x in RidesOff(bike, mode, "set down 0.4 m into a place's blocks", w)) yield return x;
        }

        // A long straight ride in a crosswind with gusts (short of a tornado's grip).
        foreach (int x in Crosswind(bike, mode)) yield return x;
        // And a tornado's pick-up: the rider is torn off and thrown on their own; the bike tumbles, lands and rights itself.
        foreach (int x in Tornado(bike, mode)) yield return x;
        ReportFacing(mode, "through the hops, the flip and its recovery, the drops and crashes, a crosswind with gusts and a tornado");

        _game.Survivor.Dismount();
        _game.Bikes.Remove(bike);
        if (survival) foreach (int x in AcrossWater()) yield return x;

        // Added since test-build, so after every case that was there, which each start as they did: ridden at a trunk and a crown,
        // on a bike placed as before; in Survival, the bike by the game's own keys (VehicleGroundTest.Controls).
        foreach (int x in Afoot(spot)) yield return x;
        bike = _game.Bikes.Place(spot + way * 3f, YawOf(way));
        Check(_game.Survivor.Mount(bike), $"{mode}: on a hover bike again, for the trees");
        foreach (int x in IntoTrees(bike, mode)) yield return x;
        _game.Survivor.Dismount();
        _game.Bikes.Remove(bike);
        if (!survival) yield break;
        foreach (int x in Afoot(spot)) yield return x;
        foreach (int x in ByTheKeys(way)) yield return x;
    }

    /// <summary>The sleeper off any bike and on their feet on a spot, settled.</summary>
    IEnumerable<int> Afoot(Vector3 spot)
    {
        _game.Survivor.Dismount();
        _game.Survivor.PlaceOutside((spot + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// The hover bike rides water as ground: flat out off the land, across a lake or the sea and out onto the far shore,
    /// at the same ride height over the water as over the ground (5 cm), with no dip at either shoreline and no slowing.
    /// </summary>
    IEnumerable<int> AcrossWater()
    {
        var source = _game.Zone.Planet.Source;
        bool Wet(float x, float z) => source.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(x, _game.Zone.Planet.Width), Planets.Gen.Mathx.Wrap(z, _game.Zone.Planet.Height), out _);
        float Top(float x, float z) => Wet(x, z) ? MathF.Max(source.WaterLevel, source.SurfaceHeight(x, z)) : source.SurfaceHeight(x, z);
        // A straight line from the start's ring outward: 70 m of gentle dry land to get up to speed, at least 40 m of
        // water, then 20 m of land beyond, from the terrain's own fields.
        const float Step = 2.5f;
        Vector3 from = default, way = default;
        int shore = 0, back = 0;
        Vector3 feet = _game.Survivor.WorldFeet;
        for (int ring = 1; ring <= 30 && shore == 0; ring++)
            for (int k = 0; k < 24 && shore == 0; k++)
                for (int d = 0; d < 8 && shore == 0; d++)
                {
                    var p = feet + new Vector3(MathF.Cos(k * MathF.Tau / 24f), 0f, MathF.Sin(k * MathF.Tau / 24f)) * (ring * 25f);
                    var dir = new Vector3(MathF.Cos(d * MathF.Tau / 8f), 0f, MathF.Sin(d * MathF.Tau / 8f));
                    int i = 0, wetFrom = -1, wetTo = -1;
                    bool gentle = true;
                    float last = Top(p.X, p.Z);
                    for (; i < 72 && gentle; i++)
                    {
                        Vector3 q = p + dir * (i * Step);
                        bool wet = Wet(q.X, q.Z);
                        float h = Top(q.X, q.Z);
                        gentle = MathF.Abs(h - last) < 0.5f;
                        last = h;
                        if (wet && wetFrom < 0) { if (i < 28) break; wetFrom = i; }
                        if (!wet && wetFrom >= 0 && wetTo < 0) wetTo = i;
                        if (wetTo >= 0 && (wet || i >= wetTo + 8)) break;
                    }
                    if (gentle && wetFrom >= 28 && wetTo - wetFrom >= 16 && i >= wetTo + 8 && !Wet(p.X + dir.X * i * Step, p.Z + dir.Z * i * Step))
                        (from, way, shore, back) = (p, dir, wetFrom, wetTo);
                }
        if (shore == 0) { new Wanted("gentle land-water-land crossing within 750 m of the start").Lacked(_game.World.ToString()); yield break; }

        HoverBike bike = _game.Bikes.Place(new Vector3(from.X, source.SurfaceHeight(from.X, from.Z), from.Z), YawOf(way));
        bike.Ridden = true;
        foreach (int x in _drive.Wait(30)) yield return x;
        bike.Throttle = 1f;
        float land = 0f, water = 0f, landV = 0f, waterV = 0f, nearDip = 0f, farDip = 0f, worst = 0f;
        int landN = 0, waterN = 0;
        float Along() => (bike.Position - from).Dot(way) / Step;
        for (int t = 0; t < 600 && Along() < back + 8; t++)
        {
            yield return 0;
            float along = Along(), dev = bike.Position.Y - _game.Bikes.SurfaceAt(bike.Position.X, bike.Position.Z, bike.Position.Y + 1.5f, out _) - HoverBike.Hover;
            if (along > shore - 4 && along < shore + 4) nearDip = MathF.Max(nearDip, -dev);
            else if (along > back - 4 && along < back + 4) farDip = MathF.Max(farDip, -dev);
            else if (along > shore - 12 && along < shore - 4) { land += dev; landV += bike.Speed; landN++; }
            else if (along > shore + 4 && along < back - 4) { water += dev; waterV += bike.Speed; waterN++; worst = MathF.Max(worst, MathF.Abs(dev)); }
        }
        bool across = Along() >= back + 8 && bike.OnWater == false;
        float dip = MathF.Max(nearDip, farDip);
        land /= Math.Max(1, landN); water /= Math.Max(1, waterN); landV /= Math.Max(1, landN); waterV /= Math.Max(1, waterN);
        GD.Print($"INFO  hover bike across water ({(back - shore) * Step:F0} m of it): {land * 100f:+0.0;-0.0} cm off ride height on land, {water * 100f:+0.0;-0.0} cm on water (worst {worst * 100f:F1}), shore dip {nearDip:F2} m onto the water, {farDip:F2} m off it, {landV:F1} m/s on land, {waterV:F1} m/s on water");
        Check(across && landN > 5 && waterN > 10 && MathF.Abs(water - land) < 0.05f && dip < 0.25f && waterV > 0.97f * landV,
            $"the hover bike rides water as ground: flat out off the land, {(back - shore) * Step:F0} m across the water and out on the far shore, riding within {MathF.Abs(water - land) * 100f:F1} cm of its height over the ground, " +
            $"no dip at either shore ({dip:F2} m at worst, under 0.25), {waterV:F1} m/s on the water against {landV:F1} on land");
        _game.Bikes.Remove(bike);
    }
}

/// <summary>A place's blocks to come down on: the flat top of a standing place's blocks near the start.</summary>
public partial class VehicleGroundTest
{
    /// <summary>A flat top of a place's blocks (a roof or a floor open to the sky), clear for a few metres round: the bike's. Or null.</summary>
    Vector3? _placeTop;
    PoiSite _placeSite;

    /// <summary>The same for each small vessel, level under all of it, with nothing over that up to well over it where it is let go, nor, for one that drives off, in its way for its own length: and its heading.</summary>
    readonly Dictionary<LibraryEntry, (PoiSite Site, Vector3 Top, float Heading)> _placeFor = new();

    IEnumerable<int> ToPlace()
    {
        _placeTop = null;
        _placeSite = null;
        _placeFor.Clear();
        List<LibraryEntry> small = Kinds().Where(e => e != _bigFlyer).ToList();
        Vector3 feet = _game.Survivor.WorldFeet;
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        var sites = _game.Zone.Planet.Pois.Where(s => s.Instance != null && s.Instance.Blocks != null).OrderBy(s => _game.Zone.Places.DistanceTo(s, feet)).Take(8).ToList();
        foreach (var site in sites)
        {
            var box = site.Footprint;
            Vector3 mid = _game.Zone.Planet.NearestCopy(new Vector3((box.Min.X + box.Max.X) * 0.5f, site.Origin.Y, (box.Min.Z + box.Max.Z) * 0.5f), feet);
            Vector3 stand = mid + new Vector3((box.Max.X - box.Min.X) * 0.5f + 12f, 0f, 0f);
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
            for (int t = 0; t < 1800 && _game.Zone.Places.PlaceOf(site) is not { Ready: true }; t++) yield return 0;
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            foreach (int x in _drive.Wait(20)) yield return x;
            if (_game.Zone.Places.PlaceOf(site) is not { Ready: true }) continue;
            Vector3 lo = _game.Zone.Planet.NearestCopy(new Vector3(box.Min.X, 0f, box.Min.Z), feet);
            float top = site.Origin.Y + 80f;
            Vector3? Hit(float x, float z)
            {
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(x, top, z), new Vector3(x, site.Origin.Y - 30f, z), GalHack.Physics.Layers.World));
                if (hit.Count == 0 || _game.Zone.Places.PlaceOf((GodotObject)hit["collider"]) == null || ((Vector3)hit["normal"]).Y < 0.95f) return null;
                // (The ground collides only near a player: further off the ray goes through it, and finds a cellar's floor with the land over it.)
                var met = (Vector3)hit["position"];
                return _game.Zone.Grounds.Top(x, z) > met.Y + 0.5f ? null : met;
            }
            // Each metre's top asked once, and then every metre of them as each craft's middle.
            var tops = new Vector3?[box.Max.X - box.Min.X, box.Max.Z - box.Min.Z];
            for (int i = 0; i < tops.GetLength(0) && _placeFor.Count < small.Count; i++)
            {
                yield return 0;
                for (int k = 0; k < tops.GetLength(1); k++) tops[i, k] = Hit(lo.X + i + 0.5f, lo.Z + k + 0.5f);
            }
            for (int i = 0; i < tops.GetLength(0) && _placeFor.Count < small.Count; i++)
            {
                yield return 0;
                for (int k = 0; k < tops.GetLength(1); k++)
                    if (tops[i, k] is Vector3 p)
                        foreach (LibraryEntry e in small)
                            for (int turn = 0; turn < 4 && !_placeFor.ContainsKey(e); turn++)
                                if (Wide(e, p, turn)) _placeFor[e] = (site, p, turn * Mathf.Pi / 2f);
            }
            bool Wide(LibraryEntry e, Vector3 p, int turn)
            {
                var turned = new Basis(Vector3.Up, turn * Mathf.Pi / 2f);
                var (min, max) = e.Plan.Bounds();
                float cell = e.Plan.Grid.CellSize;
                Vector3 from = (new Vector3(min.X, min.Y, min.Z) - Vector3.One * 0.5f) * cell, to = (new Vector3(max.X, max.Y, max.Z) + Vector3.One * 0.5f) * cell;
                Vector3 a = turned * from, b = turned * to, low = a.Min(b), high = a.Max(b);
                for (int i = Mathf.FloorToInt(p.X + low.X - lo.X + 0.01f); i < p.X + high.X - lo.X - 0.01f; i++)
                    for (int k = Mathf.FloorToInt(p.Z + low.Z - lo.Z + 0.01f); k < p.Z + high.Z - lo.Z - 0.01f; k++)
                        if (i < 0 || k < 0 || i >= tops.GetLength(0) || k >= tops.GetLength(1) || tops[i, k] is not Vector3 there || MathF.Abs(there.Y - p.Y) > 0.05f) return false;
                // From just over the floor to over its top where it is let go (3 m up, on legs that hold it no more than 3 m up), half a metre round it, and as far again before one that drives off (forward is -z): a flyer goes up.
                float tall = 3f + 3f + to.Y - from.Y, on = e.Plan.Mode == CoreMode.Hover ? to.Z - from.Z : 0f;
                Vector3 size = new(to.X - from.X + 1f, tall, to.Z - from.Z + on + 1f), mid = new((from.X + to.X) * 0.5f, 0.15f + tall * 0.5f, (from.Z + to.Z - on) * 0.5f);
                return space.IntersectShape(new PhysicsShapeQueryParameters3D { Shape = new BoxShape3D { Size = size }, Transform = new Transform3D(turned, p + turned * mid), CollisionMask = GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull }, 1).Count == 0;
            }
            for (int i = 2; i < box.Max.X - box.Min.X - 2 && _placeTop == null; i += 2)
                for (int k = 2; k < box.Max.Z - box.Min.Z - 2 && _placeTop == null; k += 2)
                {
                    float x = lo.X + i + 0.5f, z = lo.Z + k + 0.5f;
                    if (Hit(x, z) is not Vector3 p) continue;
                    bool flat = true;
                    for (int d = 0; d < 8 && flat; d++)
                        flat = Hit(x + MathF.Cos(d * 0.785f) * 2.5f, z + MathF.Sin(d * 0.785f) * 2.5f) is Vector3 q && MathF.Abs(q.Y - p.Y) < 0.05f;
                    // And a way off it for a vehicle set down there: some heading with no wall in it for 10 m.
                    bool off = false;
                    for (int d = 0; d < 8 && flat && !off; d++)
                    {
                        var dir = new Vector3(MathF.Cos(d * 0.785f), 0f, MathF.Sin(d * 0.785f));
                        off = !_game.Bikes.Blocked(p + Vector3.Up * 1.2f, dir, 10f) && !_game.Bikes.Blocked(p + Vector3.Up * 2f, dir, 10f);
                        // and nothing it would take for a bank (a pit's side, a step up) along it
                        float last = p.Y;
                        for (float s = 1.5f; s <= 10f && off; s += 1.5f)
                        {
                            Vector3 o = p + dir * s;
                            float h = _game.Bikes.SolidAt(o.X, o.Z, p.Y + 2f);
                            off = h - last < 0.6f;
                            last = h;
                        }
                    }
                    if (flat && off) _placeTop = p;
                }
            if (_placeTop is Vector3 found && _placeSite == null)
            {
                _placeSite = site;
                GD.Print($"  (a place's blocks to come down on: {site.Name}, its top at {found})");
            }
            if (_placeTop != null && _placeFor.Count == small.Count) break;
        }
        if (_placeTop == null) GD.Print("  (no flat top of a place's blocks near the start on this world)");
        static string Span(LibraryEntry e) => $"{e.Size.X:F0} by {e.Size.Z:F0} m";
        foreach (LibraryEntry e in small)
            GD.Print(_placeFor.TryGetValue(e, out var spot) ? $"  (a place's blocks as wide as the {e.Name}, {Span(e)}: {spot.Site.Name}, its top at {spot.Top}, heading {Mathf.RadToDeg(spot.Heading):F0}°)"
                : $"NOT LOOKED AT ON THIS WORLD: the {e.Name} on a place's blocks ({Span(e)}; none of the {sites.Count} nearest places has a level top as wide, with nothing over it{(e.Plan.Mode == CoreMode.Hover ? " or in its way off" : "")})");
    }
}
