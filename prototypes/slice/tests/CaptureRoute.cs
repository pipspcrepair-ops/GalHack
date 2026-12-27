using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Frame captures of the two flights where detail loads in (root-fix task T7.17, #814: "polygons flash across the screen for one
/// frame"), for a vision check to read, and a sweep of framed shots. The run's world (<see cref="WorldChoice.Tested"/>: a new seed on
/// the next kind; <c>--seed=N --type=K</c> replays one). Run windowed at the owner's settings through tools/capture.ps1, which records
/// every frame with Godot's Movie Maker.
///   --route=place   in the Skiff low over the ground, a few km from the world's largest place, flown towards it and over it: its far
///                   drawing hands over to the built place, and the ground's far chunks swap to near ones on the way
///   --route=world   in the start orbit, 8 km above a moon in its orbit world (the run's kind rolled again till one has it, 40 rolls at
///                   most, then the route fails), flown towards it and down to the crossing at its cap: the far look hands over to its globe
///   --route=shots   --out=dir: three framed shots of the seed as <c>seed-foot.png</c>, <c>seed-bike.png</c> and <c>seed-orbit.png</c>
/// A flight is the Skiff set down in the harness and then moved to its start (a printed setup shortcut); everything after is the
/// pilot's controls. Movie Maker records from the first frame, so the scene prints the frames the flight spans (CAPTURE lines).
/// </summary>
public partial class CaptureRoute : Node
{
    /// <summary>A flight's game time at most, s: the longest a flight is kept to (frames are big), whatever the frame rate it is recorded at.</summary>
    const double MaxSeconds = 65.0;
    const float PlaceFrom = 3300f, WorldFrom = 8000f, Clearance = 45f;

    readonly Dictionary<string, string> _args = new();
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    string _route;
    int _frames;
    /// <summary>Game time recorded so far, s, and when the next progress line is due.</summary>
    double _seconds, _noteAt = 10.0;
    long _first, _last;
    bool _recording;
    Vessel _skiff;

    Controls C => _game.Controls;

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        Backstop.Limit(double.Parse(_args.GetValueOrDefault("limit", "60"), CultureInfo.InvariantCulture)); // minutes: the scene ends itself
        _route = _args.GetValueOrDefault("route", "place");
        // The owner's settings, as Pacing and quietpop load them; the window's size is the command line's (--resolution), the game sets none in a test.
        string settings = _args.GetValueOrDefault("settings", ProjectSettings.GlobalizePath("res://../../tools/owner-settings.cfg"));
        ProcessPhysicsPriority = 100;
        Cover();
        _run = Scenario(settings).GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (!_recording) return;
        _frames++;
        _seconds += delta;
        _last = (long)Engine.GetFramesDrawn();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        int code = 0;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            GD.PrintErr($"FAIL capture: {e}");
            more = false;
            code = 1;
        }
        if (more) return;
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, code);
    }

    IEnumerable<int> Scenario(string settings)
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = settings, World = _route == "world" ? RollMoon() : WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying(300)) yield return x;
        GD.Print($"CAPTURE route {_route}, {_game.World}, window {DisplayServer.WindowGetSize()}, root viewport {GetViewport().GetVisibleRect().Size} drawn {GetViewport().GetTexture().GetSize()}, content scale {GetWindow().ContentScaleMode} {GetWindow().ContentScaleSize}, screens {FramePacing.Screens()}, renderer {RenderingServer.GetCurrentRenderingMethod()}");
        IEnumerable<int> run = _route switch { "place" => PlaceRoute(), "world" => WorldRoute(), "shots" => Shots(), _ => throw new ArgumentException($"--route={_route}") };
        foreach (int x in run) yield return x;
    }

    // ---- Recording --------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Movie Maker saves a PNG of every frame from the first, the setup's too (about 0.25 s each, those are thrown away): a black
    /// sheet over the setup makes them cheap, and it comes off as a flight starts. The drawing under it goes on.
    /// </summary>
    CanvasLayer _sheet;

    void Cover()
    {
        if (!OS.HasFeature("movie")) return;
        _sheet = new CanvasLayer { Layer = 128 };
        var black = new ColorRect { Color = Colors.Black };
        _sheet.AddChild(black);
        AddChild(_sheet);
        black.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>The setup's cover off, a moment for it to go, then the recording starts.</summary>
    IEnumerable<int> Record(string what)
    {
        _sheet?.QueueFree();
        for (int i = 0; i < 3; i++) yield return 0;
        _recording = true;
        _first = (long)Engine.GetFramesDrawn();
        GD.Print($"CAPTURE start frame {_first} seed {_game.World.Seed}, {_game.World.Kind}: {what}, window {DisplayServer.WindowGetSize()}");
    }

    void Stop(string what)
    {
        _recording = false;
        GD.Print($"CAPTURE end frames {_frames} first {_first} last {_last}: {what}");
    }

    /// <summary>A flight's steps, cut short at <see cref="MaxSeconds"/> of game time.</summary>
    IEnumerable<int> Limited(IEnumerable<int> steps)
    {
        foreach (int x in steps)
        {
            if (_seconds >= MaxSeconds) { GD.Print($"CAPTURE cut at {MaxSeconds} s ({_frames} frames)"); yield break; }
            if (_seconds >= _noteAt)
            {
                _noteAt += 10.0;
                GD.Print($"  ({_seconds:F0} s: the Skiff at {_skiff.Body.InParentVelocity.Length():F0} m/s, {_skiff.AboveGround:F0} m over the ground, in {_game.Zone.Name}, frozen {_skiff.Controller?.Frozen}, W {C.IsHeld(Key.W)})");
            }
            yield return x;
        }
    }

    // ---- The place --------------------------------------------------------------------------------------------------------------

    /// <summary>The world's largest town or city, else its largest place of any kind: its middle, its radius and what it is.</summary>
    (Vector3 Mid, float Radius, string What) APlace() =>
        PopRoute.Biggest(_game) ?? _game.Zone.Planet.Pois.OrderByDescending(p => (p.Stamp.MaxX - p.Stamp.MinX) * (p.Stamp.MaxZ - p.Stamp.MinZ))
            .Select(p => (new Vector3((float)p.Center.Item1, 0f, (float)p.Center.Item2), (float)Math.Max(p.Stamp.MaxX - p.Stamp.MinX, p.Stamp.MaxZ - p.Stamp.MinZ) * 0.5f, $"{p.Name} ({p.Family.Id}, {p.Tier})"))
            .Cast<(Vector3, float, string)?>().FirstOrDefault() ?? throw new InvalidOperationException("this world has no place");

    /// <summary>
    /// Low flight keeps its height over the ground ahead: Space and Ctrl hold the climb rate the height asks for, on top of the pilot's
    /// own steps. Each key goes on once the climb rate is <see cref="HeightBand"/> off and stays on until it is back, so the thrust
    /// never flips frame by frame (that drew the exhaust and the panel's readings as one-frame flashes on every other frame).
    /// </summary>
    IEnumerable<int> AtHeight(IEnumerable<int> steps, Func<float> wanted)
    {
        bool up = false, down = false;
        foreach (int x in steps)
        {
            float vy = _skiff.Body.InParentVelocity.Y, want = Mathf.Clamp((wanted() - _skiff.Body.InParentPosition.Y) * 0.5f, -12f, 12f);
            up = up ? vy < want : vy < want - HeightBand;
            down = down ? vy > want : vy > want + HeightBand;
            C.Hold(Key.Space, up);
            C.Hold(Key.Ctrl, down);
            yield return x;
        }
    }

    /// <summary>How far the climb rate drifts from the wanted one before Space or Ctrl comes on, m/s.</summary>
    const float HeightBand = 1.5f;

    IEnumerable<int> PlaceRoute()
    {
        SurfaceZone zone = _game.Zone;
        var (mid, radius, what) = APlace();
        float w = (float)zone.Planet.Width, h = (float)zone.Planet.Height, from = float.Parse(_args.GetValueOrDefault("from", PlaceFrom.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        // A way in over land, the whole run inside the map (a flight over its edge goes round it: a different test).
        Vector3 away = Vector3.Zero, start = default;
        float turn = Rolls.Of(nameof(PlaceRoute)).NextSingle() * MathF.Tau;
        for (int k = 0; k < 24 && away == Vector3.Zero; k++)
        {
            var d = new Vector3(MathF.Cos(turn + k * MathF.Tau / 24), 0f, MathF.Sin(turn + k * MathF.Tau / 24));
            Vector3 s = mid + d * from;
            if (s.X > 300f && s.X < w - 300f && s.Z > 300f && s.Z < h - 300f && zone.Grounds.Natural(s.X, s.Z) > 1f) (away, start) = (d, s);
        }
        if (away == Vector3.Zero) throw new InvalidOperationException($"no way in over land to {what} at {mid}");
        GD.Print($"CAPTURE place: {what}, radius {radius:F0} m, at {mid}");
        foreach (int x in _drive.Harness.Aboard()) yield return x;
        _skiff = _game.Survivor.Seated;
        float Ground(Vector3 p) => zone.Grounds.Natural(p.X, p.Z);
        float Ahead() { Vector3 p = _skiff.Body.InParentPosition.ToGodot(), to = (mid - p) with { Y = 0f }; return MathF.Max(Ground(p), Ground(p + to.Normalized() * MathF.Min(300f, to.Length()))) + Clearance; }
        var at = start with { Y = Ground(start) + Clearance };
        GD.Print($"CAPTURE setup shortcut: the Skiff put at {at}, {from:F0} m from the place, held till the ground round it has streamed in");
        // Held there (the ground's collision is what keeps it up) till the ground is in, the place round it standing, then turned towards the place.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 600 || !zone.Streamer.ReadyAround(at, 1, needCollision: true) && clock.Elapsed.TotalSeconds < 300; i++) { Put(at); yield return 0; }
        for (int i = 0; i < 180 && _skiff.Controller is { Frozen: true }; i++) // off its gear, as a pilot lifts off (a landed vessel is frozen till it is)
        {
            C.Hold(Key.Space);
            yield return 0;
        }
        C.Hold(Key.Space, false);
        foreach (int x in AtHeight(_drive.Pilot.TurnTo(_skiff, mid - at with { Y = 0f }, Vector3.Up, 3f, 20f), () => at.Y)) yield return x;
        foreach (int x in Record($"place flight to {what}")) yield return x;
        Vector3 begin = _skiff.Body.InParentPosition.ToGodot();
        Vector3 Target() => mid with { Y = Ground(mid) + Clearance };
        foreach (int x in Limited(AtHeight(_drive.Pilot.FlyTo(_skiff, Target, 80f, 80f, through: true), Ahead))) yield return x;
        Stop($"place flight: {begin.DistanceTo(_skiff.Body.InParentPosition.ToGodot()):F0} m flown, now {_skiff.Body.InParentPosition.ToGodot().DistanceTo(Target()):F0} m from the place's middle, at {_skiff.Body.InParentVelocity.Length():F0} m/s");
        C.ReleaseAll();
    }

    /// <summary>A top for a nose along a direction: as near the world's up as it can be.</summary>
    static Vector3 UpFor(Vector3 forward) => forward.Cross(Vector3.Up).LengthSquared() > 1e-4f ? forward.Cross(Vector3.Up).Cross(forward).Normalized() : Vector3.Right;

    /// <summary>The Skiff put at a point, still.</summary>
    void Put(Vector3 at)
    {
        _skiff.Body.InParentPosition = at.ToNumerics();
        _skiff.Body.InParentVelocity = N.Vector3.Zero;
        _skiff.Body.InParentAngularVelocity = N.Vector3.Zero;
        _skiff.Binding.Teleport();
    }

    // ---- The world --------------------------------------------------------------------------------------------------------------

    /// <summary>The moon of the start world that stays in its orbit world (the nearest with ground), or null.</summary>
    static Orbiter MoonOf(StarSystem m) => WorldManager.MoonsIn(OrbitRules.Shared, m, m.Home).FirstOrDefault(WorldChoice.Light);

    /// <summary>The run's world, or the first of its kind's rolls from it with such a moon (each roll printed); none in 40 fails the route.</summary>
    static WorldChoice RollMoon()
    {
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(40))
        {
            Orbiter moon = MoonOf(w.Place().System);
            GD.Print($"  seed {w.Seed}: {(moon != null ? $"a moon at {moon.Orbit / 1000:F1} km" : "no moon in its orbit world")}");
            if (moon != null) return w;
        }
        throw new InvalidOperationException($"no {WorldChoice.Tested.Kind} world in 40 rolls from seed {WorldChoice.Tested.Seed} has a moon in its orbit world");
    }

    IEnumerable<int> WorldRoute()
    {
        var model = _game.Surface.Planet.StarSystem;
        Orbiter body = MoonOf(model);
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        _skiff = _game.Survivor.Seated;
        Celestial c = WorldManager.CelestialOf(_game.Orbit, body) ?? throw new InvalidOperationException($"{body.Name} is not a body of {_game.Zone.Name}");
        Celestial home = _game.Orbit.Home;
        // On the side of the body away from the world's centre, this far out of its sky.
        float cap = (float)body.Radius;
        Vector3 outward = (c.Centre - home.Centre).LengthSquared() > 1f ? (c.Centre - home.Centre).Normalized() : Vector3.Right;
        Vector3 at = c.Centre + outward * (cap + float.Parse(_args.GetValueOrDefault("from", WorldFrom.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture));
        GD.Print($"CAPTURE world: flown to {Charts.Tidy(body.Name)}, {body.Radius / 1000:F1} km in radius, the Skiff put {at.DistanceTo(c.Centre) / 1000:F1} km from its centre, flown at it, {at.Length() / 1000:F1} km from the frame's");
        Put(at);
        foreach (int x in _drive.Pilot.TurnTo(_skiff, c.Centre - at, UpFor(c.Centre - at), 3f, 20f)) yield return x;
        for (int i = 0; i < 180; i++) yield return 0; // its globe and the sky settled
        foreach (int x in Record($"world flight to {Charts.Tidy(body.Name)}")) yield return x;
        Vector3 begin = _skiff.Body.InParentPosition.ToGodot();
        // Nose on the body's middle at the Skiff's top speed, down to the crossing at its cap (the flight ends a moment after it).
        // (A moon's own orbit world takes the Skiff over part way: the body is looked up again in whichever it is in.)
        foreach (int x in Limited(_drive.Pilot.FlyTo(_skiff, () => (_game.InOrbit ? WorldManager.CelestialOf(_game.Orbit, body) ?? c : c).Centre, 100f, 120f, through: true)))
        {
            if (!_game.InOrbit) break;
            yield return x;
        }
        for (int i = 0; i < 120 && _seconds < MaxSeconds; i++) yield return 0;
        Stop($"world flight: {begin.DistanceTo(_skiff.Body.InParentPosition.ToGodot()) / 1000:F1} km flown, now in {_game.Zone.Name}");
        C.ReleaseAll();
    }

    // ---- The sweep --------------------------------------------------------------------------------------------------------------

    void Shot(string what)
    {
        string dir = _args.GetValueOrDefault("out", "G:/GalHack-wt/captures/sweep-1");
        Directory.CreateDirectory(dir);
        string path = $"{dir}/{_game.World.Seed}-{what}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"CAPTURE shot {path}");
    }

    /// <summary>Waits for the ground round a point to stream in and the places round it to stand up.</summary>
    IEnumerable<int> Standing(Vector3 at)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!_game.Zone.Streamer.ReadyAround(at, 1, needCollision: true) && clock.Elapsed.TotalSeconds < 120) yield return 0;
        foreach (int x in _drive.Wait(300)) yield return x;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    IEnumerable<int> Shots()
    {
        SurfaceZone zone = _game.Zone;
        var (mid, radius, what) = APlace();
        GD.Print($"CAPTURE shots: {what}, radius {radius:F0} m, at {mid}");
        Vector3 Eye(Vector3 p) => p with { Y = zone.Grounds.Natural(p.X, p.Z) + 1.6f };
        zone.Game.ClockScale = 0; // noon, held: shots of a place in the dark show nothing
        Harness.TimeOfDay(zone, 0.5);
        // On foot just outside the place's edge, looking at its middle.
        Vector3 street = mid - Vector3.Right * (radius + 60f);
        _game.Survivor.PlaceOutside((street with { Y = zone.Grounds.Natural(street.X, street.Z) + 0.5f }).ToNumerics());
        foreach (int x in Standing(street)) yield return x;
        foreach (int x in _drive.LookAt(Eye(mid), 10)) yield return x;
        _drive.Controls.Look = Vector2.Zero;
        foreach (int x in _drive.Wait(30)) yield return x;
        Shot("foot");
        // On the hover bike over open ground 300 m beyond its edge, facing it.
        var play = new Playthrough(_game);
        Vector3 pad = play.FlatSpot(mid - Vector3.Right * (radius + 300f), 20f, span: 10f), face = (mid - pad) with { Y = 0f };
        _game.Survivor.PlaceOutside((pad + Vector3.Up * 0.5f + Vector3.Right * 3f).ToNumerics());
        foreach (int x in Standing(pad)) yield return x;
        var bike = _game.Bikes.Place(pad + new Vector3(0f, 0.6f, 0f), MathF.Atan2(-face.X, -face.Z));
        foreach (int x in _drive.Wait(10)) yield return x;
        _game.Survivor.Mount(bike);
        _game.Survivor.Yaw = bike.Yaw;
        foreach (int x in _drive.Wait(30)) yield return x;
        if (_game.Survivor.OnBike != bike) throw new InvalidOperationException("not on the bike");
        Shot("bike");
        _game.Survivor.Dismount();
        // From orbit, the Skiff turned to look down on the world.
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        _skiff = _game.Survivor.Seated;
        Vector3 down = _game.Orbit.Home.Centre - _skiff.Body.InParentPosition.ToGodot();
        foreach (int x in _drive.Pilot.TurnTo(_skiff, down, UpFor(down), 3f, 30f)) yield return x;
        foreach (int x in _drive.Wait(180)) yield return x;
        Shot("orbit");
    }
}
