using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// One fixed frame per world (root-fix task T2.2, slice 3; #7). A moon too far from the start world to stay in its orbit world,
/// but whose own world touches it (the rules' one radius: <see cref="WorldManager.Stays"/>, <see cref="WorldManager.Touches"/>), is an
/// orbit world of its own: the Skiff, flown out from the start orbit by the game's own controls, crosses into that world with no
/// jump in where it is or in where the moon stands in its pilot's view, and comes down onto the moon and lands. Nothing in any
/// orbit world stands farther from its frame's centre than the radius, in the start orbit and all the way. Before the climb it
/// crosses the surface's wrap seam, a body waiting on the far side of it (#144: it doesn't move), and after the landing it climbs
/// back off and warps to another world.
///
/// With --minspec=1, windowed, it times the worst frame of the surface wrap, the climb's crossing, the crossing into the moon's
/// world and the warp's arrival (<see cref="FrameWindow"/>). Setting up is the harness's (the ship set down beside the sleeper,
/// printed), and the Skiff is put at the wrap seam's edge to cross it, a wreck set down on the far side (printed).
///
/// Fresh world every run: a system with no such moon of the start world that the Skiff can lift off is rolled again, each seed
/// printed (<c>--seed N</c> replays one).
///
/// Run: .\tools\test.ps1 -Scene res://tests/FarMoonTest.tscn  (timing: .\tools\godot-q.ps1 -Console -After --minspec=1 --fixed-fps 60 --path prototypes/slice res://tests/FarMoonTest.tscn;
/// --only=wrap stops after the wrap, --only=warp goes from the start orbit straight to the warp)
/// </summary>
public partial class FarMoonTest : Node
{
    const int WatchdogMinutes = 40;
    /// <summary>The crossing's tolerances: where the Skiff is in the system's frame before and after it (m), and where the moon stands in the pilot's view (degrees).</summary>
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
    WorldManager Worlds => _game.Worlds;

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

    /// <summary>The start world's moon past what stays in its orbit world, whose own world touches it, that the Skiff can lift off again (the nearest such), or null.</summary>
    static Orbiter FarMoon(StarSystem model) => model.Bodies
        .Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home && b.Spec is { HighGravity: false } && !Stays(model.Home, b) && Touches(model.Home, b))
        .OrderBy(b => b.Orbit).FirstOrDefault();

    /// <summary>The run's world, or the first of its kind's rolls from it with such a moon (each roll printed); null when 80 have none.</summary>
    static WorldChoice Rolled()
    {
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(80))
        {
            StarSystem model = w.Place().System;
            Orbiter far = FarMoon(model);
            string moons = string.Join(", ", model.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home).Select(b => $"{b.Orbit / 1000:F1} km{(b.Spec?.HighGravity == true ? " (heavy)" : "")}"));
            GD.Print($"  seed {w.Seed}: the start world's moons at {(moons == "" ? "none" : moons)}{(far != null ? $": {Charts.Tidy(far.Name)} at {far.Orbit / 1000:F1} km, flown to" : ": none past what stays in its world and within a flight, rolled again")}");
            if (far != null) return w;
        }
        return null;
    }

    IEnumerable<int> Scenario()
    {
        string only = _args.GetValueOrDefault("only"); // --only=wrap or --only=warp: that timing alone, on any world
        WorldChoice world = only != null ? WorldChoice.Tested : Rolled();
        if (!Check(world != null && (only != null || FarMoon(world.Place().System) != null), $"a world with a moon too far to stay in its orbit world and near enough to fly to was rolled ({ZoneRadius / 1000:F0} km zones)")) yield break;
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "far-moon-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        _model = _game.Surface.Planet.StarSystem;
        _moon = FarMoon(_model);
        if (_moon != null) GD.Print($"  the moon flown to: {Charts.Tidy(_moon.Name)}, {_moon.Orbit / 1000:F1} km from the start world's centre, {_moon.Radius / 1000:F1} km in radius, {_moon.Spec}");
        _frames = new FrameWindow(this);
        foreach (int x in _drive.Harness.Aboard()) yield return x;
        _skiff = _game.Survivor.Seated;
        if (!Check(_skiff != null, "the sleeper is at the Skiff's controls")) yield break;
        foreach (int x in AcrossTheWrap()) yield return x;
        if (only == "wrap") yield break;
        foreach (int x in Climb()) yield return x;
        if (!_game.InOrbit) yield break;
        Zones("in the start orbit");
        if (only != "warp")
        {
            foreach (int x in MadeOnce()) yield return x;
            foreach (int x in ToTheMoon()) yield return x;
            foreach (int x in DownOntoIt()) yield return x;
        }
        foreach (int x in WarpOn()) yield return x;
        Check(_farthest <= ZoneRadius + 0.01f, $"nothing in any orbit world stood more than {ZoneRadius / 1000:F0} km from its frame's centre, in the start orbit and all the way ({_farthest / 1000:F2} km at most: {_farthestWhat})");
        _frames.Remove();
    }

    // ---- The surface's wrap seam ---------------------------------------------------------------------------------------------

    /// <summary>
    /// SETUP SHORTCUT (printed): the Skiff put 150 m over the surface two metres west of its east edge, held there till the
    /// ground round it has streamed in, and a wreck set down on the ground a few metres east of the edge; then the Skiff moved on
    /// 11 m east, past the edge and its slack, as a flight across would carry it. It goes round the map alone: the wreck on the
    /// other side doesn't move (#144). The frame it goes round in is timed.
    /// </summary>
    IEnumerable<int> AcrossTheWrap()
    {
        SurfaceZone s = _game.Zone;
        float w = (float)s.Planet.Width;
        Vector3 at = _skiff.Body.Position.ToGodot();
        var start = new Vector3(w - 2f, 0f, at.Z);
        start.Y = MathF.Max(s.Grounds.Natural(start.X, start.Z), 0f) + 150f;
        GD.Print($"  (setup: the Skiff put {start.Y:F0} m up at {start}, 2 m west of the map's east edge at {w:F0} m)");
        Put(start);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !s.Streamer.ReadyAround(start, 1, needCollision: false)) yield return Held(start);
        Structure hull = Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), s.Data.Catalogue, out _);
        var across = new Vector3(3f, 0f, start.Z + 30f);
        across.Y = s.Grounds.Natural(across.X, across.Z) + 1f;
        Vessel other = Vessel.SpawnDerelict(s, hull, across.ToNumerics(), N.Quaternion.Identity);
        GD.Print($"  (setup: a wreck of the Skiff's blueprint set down at {across}, 3 m east of the map's west edge: across the seam from the Skiff)");
        for (int i = 0; i < 60 * 3; i++) yield return Held(start);
        int wraps = WrapsOn(s);
        N.Vector3 otherAt = other.Body.Position;
        var past = start with { X = w + 9f };
        GD.Print($"  (setup: the Skiff moved on to {past}, over the edge)");
        Put(past);
        bool marked = false;
        float otherMoved = 0f;
        for (int i = 0; i < 30 && !marked; i++)
        {
            if (WrapsOn(s) != wraps)
            {
                _frames.Mark("the surface's wrap");
                marked = true;
                otherMoved = N.Vector3.Distance(other.Body.Position, otherAt);
            }
            yield return 0;
        }
        Check(marked, $"the Skiff crossed the map's east edge and went round it ({WrapsOn(s) - wraps} went round, the Skiff at {_skiff.Body.Position.ToGodot()})");
        Check(marked && otherMoved < 1f, $"the wreck across the seam didn't go round with the Skiff: {otherMoved:F2} m (the ground streamed in under it settles it; the map is {w:F0} m across), at {other.Body.Position.ToGodot()}");
        for (int i = 0; i <= FrameWindow.Frames + 2; i++) yield return 0;
    }

    /// <summary>The Skiff put at a point, still.</summary>
    void Put(Vector3 at)
    {
        _skiff.Body.Position = at.ToNumerics();
        _skiff.Body.Velocity = N.Vector3.Zero;
        _skiff.Body.AngularVelocity = N.Vector3.Zero;
        _skiff.Binding.Teleport();
    }

    /// <summary>Held at a point while the ground streams in under it.</summary>
    int Held(Vector3 at)
    {
        if (_skiff.Body.Position.ToGodot().DistanceTo(at) > 1f) Put(at);
        return 0;
    }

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

    // ---- One making per world (T2.4) -------------------------------------------------------------------------------------------

    /// <summary>A warp under way (<see cref="MadeOnce"/>'s): the moon isn't watched through its tunnel.</summary>
    bool _warping;

    /// <summary>Every zone in the game made for a body: its surfaces, and the orbit worlds round it as their own body.</summary>
    List<SurfaceZone> WorldsOf(Orbiter b) => _game.GetChildren().OfType<OwnWorld>().SelectMany(w => w.GetChildren().OfType<SurfaceZone>())
        .Where(z => z is OrbitZone o ? o.Home.Body == b : z.Body == b).ToList();

    /// <summary>
    /// Flown out toward the moon till its world starts being made ahead (its surface in the game, no orbit world of it yet), a warp
    /// to the moon is spooled at once: it arrives in the one world made for it, never a second (root-fix task T2.4, "One path makes a
    /// world"). Then a warp back to the start world's high orbit, where the flight out to the moon begins.
    /// </summary>
    IEnumerable<int> MadeOnce()
    {
        GD.Print($"-- a warp to {Charts.Tidy(_moon.Name)} while its world is being made ahead --");
        Vessel v = _skiff;
        double air = _game.Suit.Vitals.Oxygen; // put back once this phase is done, so the rest of the run breathes as it did without it
        Celestial home = _game.Orbit.Home;
        bool BeingMade() => WorldsOf(_moon).Count > 0 && Worlds.OrbitOf(_moon) == null;
        Vector3 side = home.Centre + (MoonAt() - home.Centre).Normalized() * (home.ShellRadius + 2500f);
        bool making = BeingMade();
        foreach (Vector3 way in OrbitTest.RoundTheGlobe(home, v.Body.Position.ToGodot(), side))
        {
            if (making) break;
            foreach (int x in _drive.Pilot.FlyTo(v, () => way, 300f, 120f, through: true))
            {
                if (making = BeingMade()) break;
                yield return x;
            }
        }
        if (!making)
            foreach (int x in _drive.Pilot.FlyTo(v, OverTheMoon, 300f, 400f)) // its world is made ahead well before the seam: 80 km at the speed cap
            {
                if (making = BeingMade()) break;
                yield return x;
            }
        _game.Controls.ReleaseAll();
        if (!Check(making, $"flown out toward {Charts.Tidy(_moon.Name)}, its world started being made ahead ({WorldsOf(_moon).Count} zones of it, {v.Body.Position.ToGodot().DistanceTo(MoonAt()) / 1000:F1} km from its centre)")) yield break;
        _warping = true;
        string no = Flight.Warp(_moon);
        if (!Check(no == null, $"a warp to {Charts.Tidy(_moon.Name)} spools while its world is being made ({no})")) yield break;
        Slice.Orbit.Jump j = Flight.Jumping;
        foreach (int x in _drive.Harness.UntilJumped()) yield return x;
        List<SurfaceZone> worlds = WorldsOf(_moon);
        int orbits = worlds.Count(z => z is OrbitZone), surfaces = worlds.Count - orbits;
        Check(j.Now == Slice.Orbit.Jump.Stage.Done && _game.Zone is OrbitZone into && into.Home.Body == _moon && orbits == 1 && surfaces == 1,
            $"the warp spooled while {Charts.Tidy(_moon.Name)}'s world was being made ahead arrived in that one world: {orbits} orbit worlds and {surfaces} surfaces of it ({j.Now}, in {_game.Zone.Name})");
        foreach (int x in _drive.Harness.WarpSpeed(v, _model.Home)) yield return x;
        no = Flight.Warp(_model.Home);
        if (!Check(no == null, $"the warp back to the start world spools ({no})")) yield break;
        foreach (int x in _drive.Harness.UntilJumped()) yield return x;
        _game.Controls.ReleaseAll();
        _warping = false;
        _game.Suit.Vitals.Oxygen = air;
        GD.Print($"  (setup: the suit's air put back to {air:F0}, as it was before this warp out and back: the flight out to the moon starts as it did without it)");
        Check(_game.Orbit.Home.Body == _model.Home, $"warped back into the start world's orbit ({_game.Zone.Name})");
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
    /// Flown from the start orbit to over the moon: on the way it crosses into the moon's own world. The crossing's own record
    /// gives where the Skiff was and is (each in its world's frame, read on the tick it crossed, the one clock's same moment): its
    /// place in the system's frame, and the moon's direction from the pilot's seat, may not jump.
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
        OrbitZone was = _game.Orbit;
        float placeJump = -1f, viewJump = -1f;
        int ticks = 0;
        foreach (int x in _drive.Pilot.FlyTo(v, OverTheMoon, 300f, 900f))
        {
            Zones("on the way to the moon");
            if (_game.Zone != was && _game.Zone is OrbitZone into && into.Home.Body == _moon && Flight.Crossings.Count > 0)
            {
                Crossing c = Flight.Crossings[^1];
                D3 moon = _model.Position(_moon, into.Days());
                placeJump = (float)(Spaceflight.ToSystem(was, c.PositionBefore) - Spaceflight.ToSystem(into, c.PositionAfter)).Length;
                N.Vector3 Seat(OrbitZone o, N.Vector3 at, N.Quaternion turn) => N.Vector3.Transform(N.Vector3.Normalize(Spaceflight.FromSystem(o, moon) - at), N.Quaternion.Conjugate(turn));
                viewJump = Mathf.RadToDeg(Seat(was, c.PositionBefore, c.RotationBefore).ToGodot().AngleTo(Seat(into, c.PositionAfter, c.RotationAfter).ToGodot()));
                _frames.Mark("the crossing into the moon's world");
                GD.Print($"  (crossed into {into.Name} {v.Body.Position.ToGodot().DistanceTo(MoonAt()) / 1000:F1} km from the moon's centre, {ticks / 60} s out)");
            }
            if (_game.Zone is OrbitZone now) was = now;
            if (++ticks % 1200 == 0)
                GD.Print($"  ({ticks / 60} s: {v.Body.Position.ToGodot().DistanceTo(OverTheMoon()) / 1000:F1} km to go at {v.Body.Velocity.Length():F0} m/s, in {_game.Zone.Name} over {Flight.Here?.Name}, {MoonAt().DistanceTo(v.Body.Position.ToGodot()) / 1000:F1} km from the moon's centre)");
            yield return x;
        }
        _game.Controls.ReleaseAll();
        bool crossed = placeJump >= 0f;
        Check(crossed, $"flown out from the start orbit, the Skiff crossed into {Charts.Tidy(_moon.Name)}'s own orbit world ({(_game.Zone is OrbitZone o ? $"in {o.Name}, round {o.Home.Name}" : _game.Zone.Name)})");
        Check(crossed && placeJump <= PlaceJump, $"its place didn't jump as it crossed: {placeJump:F4} m apart in the system's frame, before and after (tolerance {PlaceJump} m)");
        Check(crossed && viewJump <= ViewJump, $"the moon's place in the pilot's view didn't jump: {viewJump:F5} degrees apart, before and after (tolerance {ViewJump} degrees)");
        Check(_unseen == null, $"the moon was drawn every frame of the way ({_unseen ?? "never lost"})");
        Check(v.Body.Position.ToGodot().DistanceTo(OverTheMoon()) < 300f, $"the Skiff stopped over the moon, {v.Body.Position.ToGodot().DistanceTo(OverTheMoon()):F0} m off the point");
    }

    /// <summary>The moon drawn this frame: by its own globe, or by the sky's far look of it. The first frame it wasn't, why.</summary>
    string _unseen;

    void Seen()
    {
        if (_unseen != null || _warping || !_game.InOrbit || Flight.Band < 1f) return;
        OrbitZone o = _game.Orbit;
        bool globe = o.Bodies.Concat(o.Neighbours).Any(c => c.Body == _moon && c.Globe is { Visible: true, Hidden: false });
        float fade = o.Space.FadeOf(_moon);
        if (globe || o.Space.BodiesShown && fade > 0.002f) return;
        _unseen = $"in {o.Name} {_skiff.Body.Position.ToGodot().DistanceTo(MoonAt()) / 1000:F1} km from it: no globe of it shown, its far look at {fade:P0}";
    }

    // ---- Down onto it ----------------------------------------------------------------------------------------------------------

    IEnumerable<int> DownOntoIt()
    {
        Vessel v = _skiff;
        Celestial c = WorldManager.CelestialOf(_game.Orbit, _moon);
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
        if (!_game.InOrbit)
        {
            foreach (int x in _drive.Harness.Climb()) yield return x;
            if (!Check(_game.InOrbit, "back up off the moon into its orbit")) yield break;
        }
        // Another world with ground out of the start world's family (a planet, or a moon of another): a warp's arrival in a world made for it.
        static Orbiter Top(Orbiter b) => b.Parent is { Kind: not OrbiterKind.Star } p ? Top(p) : b;
        Orbiter to = _model.Bodies.Where(b => b.Spec is { HighGravity: false } && Top(b) != Top(_model.Home)).OrderBy(b => b.Kind != OrbiterKind.Planet).ThenBy(b => Math.Abs(Top(b).Orbit - _model.Home.Orbit)).FirstOrDefault();
        if (to == null)
        {
            GD.Print("  (no other world with ground the Skiff can lift off in this system: no warp to time)");
            yield break;
        }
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
        Check(j.Now == Slice.Orbit.Jump.Stage.Done && WorldManager.CelestialOf(_game.Orbit, to) != null, $"the warp arrived in the orbit world {Charts.Tidy(to.Name)} is in ({j.Now}, in {_game.Zone.Name}; the arrival's own ticks at most {Flight.WorstArrivalMs:F1} ms)");
    }

    // ---- 32 km -----------------------------------------------------------------------------------------------------------------

    float _farthest;
    string _farthestWhat = "nothing measured";

    /// <summary>The farthest anything in any orbit world stands from its frame's centre (every body, loose thing and moon in it), kept over the run.</summary>
    void Zones(string when)
    {
        foreach (OrbitZone o in Worlds.Orbits)
        {
            if (!o.IsNodeReady() || !o.Ready) continue; // (a giant's or the star's own body stands out of its zone: it is only the frame's reference)
            foreach (Body b in o.Physics.Bodies)
                if (b.Frame == null) Note(b.Position.Length(), $"{when}: a body in {o.Name}");
            foreach (Lootable l in o.Loot.All) Note(l.Position.Length(), $"{when}: a loose thing in {o.Name}");
            foreach (Celestial c in o.Bodies)
                if (c != o.Home || o.HasGlobe) Note(c.Centre.Length(), $"{when}: {c.Name} in {o.Name}");
        }
        void Note(float far, string what)
        {
            if (far > _farthest) (_farthest, _farthestWhat) = (far, what);
        }
    }

    // ---- The rules this checks against (one radius, ARCHITECTURE.md decision 10) --------------------------------------------------

    static float ZoneRadius => OrbitRules.Shared.Space.ZoneRadius;

    static bool Stays(Orbiter world, Orbiter b) => WorldManager.Stays(OrbitRules.Shared, world, b);

    static bool Touches(Orbiter a, Orbiter b) => WorldManager.Touches(OrbitRules.Shared, a, b);

    /// <summary>Things on a surface gone round its map so far.</summary>
    static int WrapsOn(SurfaceZone s) => s.Wraps;
}
