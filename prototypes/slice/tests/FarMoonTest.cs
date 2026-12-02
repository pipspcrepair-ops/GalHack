using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// One fixed frame per world (root-fix task T2.2, slice 3; #7). A moon 26 to 58 km from the start world is an orbit world of its
/// own (ARCHITECTURE.md decision 10): the Skiff, flown out from the start orbit by the game's own controls, crosses into that world
/// with no jump in where it is or in where the moon stands in its pilot's view, and comes down onto the moon and lands. Nothing in
/// any orbit world stands more than 32 km from its frame's centre, in the start orbit and all the way. Before the climb it flies
/// across the surface's wrap seam, and after the landing it climbs back off and warps to another world.
///
/// With --minspec=1, windowed, it times the worst frame of the surface wrap, the climb's crossing, the crossing into the moon's
/// world and the warp's arrival (<see cref="FrameWindow"/>). Setting up is the harness's (the ship set down beside the sleeper,
/// printed), and the Skiff is put at the wrap seam's edge to fly across it (printed).
///
/// Fresh world every run: a system with no moon of the start world 26 to 58 km out that the Skiff can lift off is rolled again,
/// each seed printed (<c>--seed N</c> replays one).
///
/// Run: .\tools\test.ps1 -Scene res://tests/FarMoonTest.tscn  (timing: .\tools\godot-q.ps1 -Console -After --minspec=1 --fixed-fps 60 --path prototypes/slice res://tests/FarMoonTest.tscn)
/// </summary>
public partial class FarMoonTest : Node
{
    const int WatchdogMinutes = 40;
    /// <summary>An orbit world's radius, the most a moon in its world stands off, and the most two touching worlds' bodies stand apart, m (ARCHITECTURE.md decision 10).</summary>
    const float ZoneRadius = 32000f, NearWithin = 26000f, TouchWithin = 58000f;
    /// <summary>The crossing's tolerances: where the Skiff is against the moon (beyond a tick's own motion, m), and where the moon stands in the pilot's view (beyond a tick's own turn, degrees).</summary>
    const float PlaceJump = 0.5f, ViewJump = 0.05f;

    Game.Game _game;
    Driver _drive;
    FrameWindow _frames;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Orbiter _moon;
    StarSystem _model;
    Vessel _skiff;
    bool Windowed => DisplayServer.GetName() != "headless";
    Spaceflight Flight => _game.Spaceflight;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        if (Windowed) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
        ProcessPriority = 2_000_000; // after the probe's last edge: the frame's callbacks are in
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        _frames?.Frame();
        if (_args.ContainsKey("minspec") && Engine.GetProcessFrames() % 30 == 0) MinSpec.Hold();
        if (_game?.Phase == Phase.Playing && _moon != null) Seen();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        foreach (var (name, worst) in _frames?.Worst ?? new())
            GD.Print($"FRAMECOST {name}: {worst} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>The start world's moon 26 to 58 km out that the Skiff can lift off again (the nearest such), or null.</summary>
    static Orbiter FarMoon(StarSystem model) => model.Bodies
        .Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home && b.Spec is { HighGravity: false } && b.Orbit > NearWithin && b.Orbit <= TouchWithin)
        .OrderBy(b => b.Orbit).FirstOrDefault();

    /// <summary>A fresh world with such a moon (each seed rolled printed), or the one <c>--seed</c> pins.</summary>
    WorldChoice Rolled()
    {
        WorldChoice pinned = WorldChoice.FromArgs(OS.GetCmdlineUserArgs());
        for (int roll = 0; roll < 80; roll++)
        {
            WorldChoice w = pinned ?? WorldChoice.Fresh();
            StarSystem model = w.Place().System;
            Orbiter far = FarMoon(model);
            string moons = string.Join(", ", model.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home).Select(b => $"{b.Orbit / 1000:F1} km{(b.Spec?.HighGravity == true ? " (heavy)" : "")}"));
            GD.Print($"  seed {w.Seed}: the start world's moons at {(moons == "" ? "none" : moons)}{(far != null ? $": {Charts.Tidy(far.Name)} at {far.Orbit / 1000:F1} km, flown to" : ": none 26 to 58 km out to fly to, rolled again")}");
            if (far != null || pinned != null) return w;
        }
        return null;
    }

    IEnumerable<int> Scenario()
    {
        WorldChoice world = Rolled();
        if (!Check(world != null && FarMoon(world.Place().System) != null, "a world with a moon 26 to 58 km out was rolled")) yield break;
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world };
        AddChild(_game);
        Flight.LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "far-moon-test-zones");
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        _model = _game.Surface.Planet.StarSystem;
        _moon = FarMoon(_model);
        GD.Print($"  the moon flown to: {Charts.Tidy(_moon.Name)}, {_moon.Orbit / 1000:F1} km from the start world's centre, {_moon.Radius / 1000:F1} km in radius, {_moon.Spec}");
        _frames = new FrameWindow(this);
        foreach (int x in _drive.Harness.Aboard()) yield return x;
        _skiff = _game.Survivor.Seated;
        if (!Check(_skiff != null, "the sleeper is at the Skiff's controls")) yield break;
        foreach (int x in AcrossTheWrap()) yield return x;
        foreach (int x in Climb()) yield return x;
        if (!_game.InOrbit) yield break;
        Zones("in the start orbit");
        foreach (int x in ToTheMoon()) yield return x;
        foreach (int x in DownOntoIt()) yield return x;
        foreach (int x in WarpOn()) yield return x;
        Check(_farthest <= ZoneRadius, $"nothing in any orbit world stood more than {ZoneRadius / 1000:F0} km from its frame's centre, in the start orbit and all the way ({_farthest / 1000:F2} km at most: {_farthestWhat})");
        _frames.Remove();
    }

    // ---- The surface's wrap seam ---------------------------------------------------------------------------------------------

    /// <summary>
    /// SETUP SHORTCUT (printed): the Skiff lifted to 150 m over the surface just west of its east edge, then flown east across it
    /// at a pilot's pace; the frame the map wraps in is timed.
    /// </summary>
    IEnumerable<int> AcrossTheWrap()
    {
        SurfaceZone s = _game.Zone;
        float w = (float)s.Planet.Width;
        Vector3 at = _skiff.Body.Position.ToGodot();
        var start = new Vector3(w - 400f, 0f, at.Z);
        start.Y = MathF.Max(s.GroundAt(start.X, start.Z).Y, 0f) + 150f;
        GD.Print($"  (setup: the Skiff put {start.Y:F0} m up at {start}, 400 m west of the map's east edge at {w:F0} m)");
        _skiff.Body.Position = start.ToNumerics();
        _skiff.Body.Velocity = N.Vector3.Zero;
        _skiff.Body.AngularVelocity = N.Vector3.Zero;
        _skiff.Binding.Teleport();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !s.Streamer.ReadyAround(start, 1, needCollision: false))
        {
            Hover();
            yield return 0;
        }
        for (int i = 0; i < 60 * 3; i++) { Hover(); yield return 0; }
        int shifts = s.FrameShifts;
        var over = new Vector3(w + 300f, start.Y, start.Z);
        bool marked = false;
        foreach (int x in _drive.Pilot.FlyTo(_skiff, () => s.NearestCopy(over, _skiff.Body.Position.ToGodot()), 60f, 90f, through: true))
        {
            Hover();
            if (!marked && s.FrameShifts != shifts)
            {
                _frames.Mark("the surface's wrap");
                marked = true;
            }
            yield return x;
        }
        _game.Controls.ReleaseAll();
        Check(marked, $"the Skiff flew across the map's east edge and the map wrapped ({s.FrameShifts - shifts} wrap)");
        for (int i = 0; i <= FrameWindow.Frames + 2; i++) yield return 0;
    }

    /// <summary>Holds the Skiff's height with its lift jets while it flies level.</summary>
    void Hover() => _game.Controls.Hold(Key.Space, _skiff.Body.Velocity.Y < 0f);

    // ---- Up into the start orbit -----------------------------------------------------------------------------------------------

    IEnumerable<int> Climb()
    {
        int crossings = Flight.Crossings.Count;
        bool marked = false;
        foreach (int x in _drive.Harness.Climb(() =>
                 {
                     if (marked || Flight.Crossings.Count == crossings) return;
                     _frames.Mark("the climb's crossing");
                     marked = true;
                 })) yield return x;
        Check(_game.InOrbit && _skiff.Zone == _game.Orbit, $"the Skiff climbed out into the start orbit ({Flight.Crossings.Count - crossings} crossing)");
    }

    // ---- Out to the moon -------------------------------------------------------------------------------------------------------

    /// <summary>The moon's centre in the world the Skiff is in, where the system has it now.</summary>
    Vector3 MoonAt() => Spaceflight.FromSystem(_game.Orbit, _model.Position(_moon, _game.Orbit.Days())).ToGodot();

    /// <summary>Over the moon on the Skiff's side, clear of its band: where the flight out stops.</summary>
    Vector3 OverTheMoon()
    {
        Vector3 c = MoonAt(), up = (_skiff.Body.Position.ToGodot() - c).Normalized();
        return c + up * (float)(_moon.Radius + 1060f + 1000f + 1500f);
    }

    /// <summary>
    /// Flown from the start orbit to over the moon: on the way it crosses into the moon's own world, and the tick it does is
    /// checked against the ticks before it, the Skiff's place against the moon and the moon's place in the pilot's view.
    /// </summary>
    IEnumerable<int> ToTheMoon()
    {
        GD.Print($"-- out to {Charts.Tidy(_moon.Name)} --");
        Vessel v = _skiff;
        OrbitZone start = _game.Orbit;
        Celestial home = start.Home;
        Vector3 from = v.Body.Position.ToGodot(), side = home.Centre + (MoonAt() - home.Centre).Normalized() * (home.ShellRadius + 2500f);
        foreach (Vector3 way in OrbitTest.RoundTheGlobe(home, from, side))
            foreach (int x in _drive.Pilot.FlyTo(v, () => way, 300f, 120f, through: true)) { Zones("on the way out"); yield return x; }
        SurfaceZone was = _game.Zone;
        D3 place = default, placeWas = default;
        Vector3 view = default, viewWas = default;
        int ticks = 0;
        float placeStep = 0f, viewStep = 0f, placeJump = -1f, viewJump = -1f;
        var watch = Stopwatch.StartNew();
        foreach (int x in _drive.Pilot.FlyTo(v, OverTheMoon, 300f, 900f))
        {
            Zones("on the way to the moon");
            // Where the Skiff is against the moon (the system's frame), and where the moon stands in the pilot's view (the hull's own frame).
            D3 p = Spaceflight.ToSystem(_game.Orbit, v.Body.Position) - _model.Position(_moon, _game.Orbit.Days());
            Vector3 d = N.Vector3.Transform((MoonAt() - v.Body.Position.ToGodot()).Normalized().ToNumerics(), N.Quaternion.Conjugate(v.Body.Rotation)).ToGodot();
            if (ticks >= 2)
            {
                // Against the tick before, carried on as it was going: what a tick's own motion leaves.
                D3 aheadP = place + (place - placeWas);
                float off = (float)(p - aheadP).Length, turn = Mathf.RadToDeg(d.AngleTo((view + (view - viewWas)).Normalized()));
                if (_game.Zone != was && _game.Zone is OrbitZone into && into.Home.Body == _moon)
                {
                    (placeJump, viewJump) = (off, turn);
                    _frames.Mark("the crossing into the moon's world");
                    GD.Print($"  (crossed into {into.Name} {MoonAt().Length() / 1000:F1} km from the moon's centre, {(p.Length / 1000):F1} km in the system's frame, {watch.Elapsed.TotalSeconds:F0} s out)");
                }
                else if (_game.Zone == was) (placeStep, viewStep) = (MathF.Max(placeStep, off), MathF.Max(viewStep, turn));
            }
            (placeWas, place, viewWas, view, was) = (place, p, view, d, _game.Zone);
            ticks++;
            yield return x;
        }
        _game.Controls.ReleaseAll();
        bool crossed = placeJump >= 0f;
        Check(crossed, $"flown out from the start orbit, the Skiff crossed into {Charts.Tidy(_moon.Name)}'s own orbit world ({(_game.Zone is OrbitZone o ? $"in {o.Name}, round {o.Home.Name}" : _game.Zone.Name)})");
        Check(crossed && placeJump <= PlaceJump + placeStep, $"its place against the moon didn't jump as it crossed: {placeJump:F3} m off where the tick before carried it (a tick's own wobble at most {placeStep:F3} m; tolerance {PlaceJump} m more)");
        Check(crossed && viewJump <= ViewJump + viewStep, $"the moon's place in the pilot's view didn't jump: {viewJump:F4} degrees off (a tick's own at most {viewStep:F4}; tolerance {ViewJump} degrees more)");
        Check(_unseen == null, $"the moon was drawn every frame of the way ({_unseen ?? "never lost"})");
        Check(v.Body.Position.ToGodot().DistanceTo(OverTheMoon()) < 300f, $"the Skiff stopped over the moon, {v.Body.Position.ToGodot().DistanceTo(OverTheMoon()):F0} m off the point");
    }

    /// <summary>The moon drawn this frame: by its own globe, or by the sky's far look of it. The first frame it wasn't, why.</summary>
    string _unseen;

    void Seen()
    {
        if (_unseen != null || !_game.InOrbit || Flight.Band < 1f) return;
        OrbitZone o = _game.Orbit;
        bool globe = o.Bodies.Any(c => c.Body == _moon && c.Globe is { Visible: true, Hidden: false });
        float fade = o.Space.FadeOf(_moon);
        if (globe || o.Space.BodiesShown && fade > 0.002f) return;
        _unseen = $"in {o.Name} {_skiff.Body.Position.ToGodot().DistanceTo(MoonAt()) / 1000:F1} km from it: no globe of it shown, its far look at {fade:P0}";
    }

    // ---- Down onto it ----------------------------------------------------------------------------------------------------------

    IEnumerable<int> DownOntoIt()
    {
        Vessel v = _skiff;
        Celestial c = Spaceflight.CelestialOf(_game.Orbit, _moon);
        if (!Check(c != null, $"the moon is a body of the world the Skiff is in ({_game.Zone.Name})")) yield break;
        foreach (int x in _drive.Harness.UntilUp(_game.Orbit, c)) yield return x;
        if (!Check(Flight.Here == c && c.Ready && c.Surface.Arrived, $"the moon is the body below, its globe painted and its ground arrived ({Flight.Here?.Name})")) yield break;
        foreach (int x in _drive.Harness.Descend(c, v, () => Zones("coming down onto the moon"))) yield return x;
        if (!Check(_game.Zone == c.Surface && v.Zone == c.Surface, $"down through the moon's cap onto its own surface ({_game.Zone.Name})")) yield break;
        foreach (int x in _drive.Harness.Land(v, _drive.Harness.Pad(v.Body.Position.ToGodot(), 40f))) yield return x;
        Check(v.Controller?.Frozen == true && v.Zone == c.Surface, $"landed on the moon on its gear ({v.AboveGround:F1} m over the ground)");
    }

    // ---- Back up and on by warp ------------------------------------------------------------------------------------------------

    IEnumerable<int> WarpOn()
    {
        if (_skiff.Zone is OrbitZone) yield break;
        foreach (int x in _drive.Harness.Climb()) yield return x;
        if (!Check(_game.InOrbit, "back up off the moon into its orbit")) yield break;
        Orbiter to = _model.Bodies.Where(b => b.Kind == OrbiterKind.Planet && b != _model.Home && b.Spec is { HighGravity: false }).OrderBy(b => Math.Abs(b.Orbit - _model.Home.Orbit)).FirstOrDefault();
        if (!Check(to != null, "a world to warp to")) yield break;
        foreach (int x in _drive.Harness.WarpSpeed(_skiff, to)) yield return x;
        string no = Flight.Warp(to);
        if (!Check(no == null, $"the warp to {Charts.Tidy(to.Name)} spools ({no})")) yield break;
        SurfaceZone was = _game.Zone;
        Slice.Orbit.Jump j = Flight.Jumping;
        for (int i = 0; i < 60 * 240 && j.Running; i++)
        {
            if (_game.Zone != was)
            {
                _frames.Mark("the warp's arrival");
                was = _game.Zone;
            }
            yield return 0;
        }
        if (_game.Zone != was) _frames.Mark("the warp's arrival");
        _game.Controls.ReleaseAll();
        for (int i = 0; i < 60 * 3; i++) { Zones("after the warp"); yield return 0; }
        Check(j.Now == Slice.Orbit.Jump.Stage.Done && _game.Orbit?.Home.Body == to, $"the warp arrived in {Charts.Tidy(to.Name)}'s orbit ({j.Now}, in {_game.Zone.Name}; the arrival's own ticks at most {Flight.WorstArrivalMs:F1} ms)");
    }

    // ---- 32 km -----------------------------------------------------------------------------------------------------------------

    float _farthest;
    string _farthestWhat = "nothing measured";

    /// <summary>The farthest anything in any orbit world stands from its frame's centre (every body, loose thing and moon in it), kept over the run.</summary>
    void Zones(string when)
    {
        foreach (OrbitZone o in Flight.Orbits)
        {
            if (!o.IsNodeReady() || !o.Ready) continue;
            foreach (Body b in o.Physics.Bodies)
                if (b.Frame == null) Note(b.Position.Length(), $"{when}: a body in {o.Name}");
            foreach (Lootable l in o.Loot.All) Note(l.Position.Length(), $"{when}: a loose thing in {o.Name}");
            foreach (Celestial c in o.Bodies) Note(c.Centre.Length(), $"{when}: {c.Name} in {o.Name}");
        }
        void Note(float far, string what)
        {
            if (far > _farthest) (_farthest, _farthestWhat) = (far, what);
        }
    }
}
