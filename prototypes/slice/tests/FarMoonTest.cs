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
/// Far moons are warp-only (root-fix task T2.10; owner, 7 Dec; ARCHITECTURE.md decision 10). A moon of the start world too far to
/// stay in its orbit world (the rules' one radius: <see cref="WorldManager.Stays"/>) is an orbit world of its own: the Skiff, flown
/// at it from the start orbit by the game's own controls, is held at the start orbit's edge as the cap holds a climb, then warps
/// to the moon, arrives in the moon's own orbit world, comes down onto it and lands. Nothing in any orbit world stands farther
/// from its frame's centre than the radius, in the start orbit and all the way. Before the climb it crosses the surface's wrap
/// seam, a body waiting on the far side of it (#144: it doesn't move), and after the landing it climbs back off and warps to
/// another world. (The start world's nearest moon, which stays in its orbit world and is flown to, is MoonTest's.)
///
/// With --minspec=1, windowed, it times the worst frame of the surface wrap, the climb's crossing and the warps' arrivals
/// (<see cref="FrameWindow"/>). Setting up is the harness's (the ship set down beside the sleeper, printed), and the Skiff is put
/// at the wrap seam's edge to cross it, a wreck set down on the far side (printed).
///
/// Fresh world every run: a system with no such moon of the start world that the Skiff can lift off is rolled again, each seed
/// printed (<c>--seed N</c> replays one).
///
/// Run: .\tools\test.ps1 -Scene res://tests/FarMoonTest.tscn  (timing: .\tools\godot-q.ps1 -Console -After --minspec=1 --fixed-fps 60 --path prototypes/slice res://tests/FarMoonTest.tscn;
/// --only=wrap stops after the wrap)
/// </summary>
public partial class FarMoonTest : Node
{
    const int WatchdogMinutes = 40;
    /// <summary>How long the Skiff is flown at the moon against the edge, s.</summary>
    const int HeldSeconds = 5;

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

    /// <summary>
    /// The start world's moon past what stays in its orbit world, its ground past the start orbit's edge (so a flight at it meets the
    /// edge first), that the Skiff can lift off again (the nearest such), or null.
    /// </summary>
    static Orbiter FarMoon(StarSystem model) => model.Bodies
        .Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home && b.Spec is { HighGravity: false } && !Stays(model.Home, b) && b.Orbit - b.Radius > ZoneRadius)
        .OrderBy(b => b.Orbit).FirstOrDefault();

    /// <summary>The run's world, or the first of its kind's rolls from it with such a moon (each roll printed); null when 80 have none.</summary>
    static WorldChoice Rolled()
    {
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(80))
        {
            StarSystem model = w.Place().System;
            Orbiter far = FarMoon(model);
            string moons = string.Join(", ", model.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b.Parent == model.Home).Select(b => $"{b.Orbit / 1000:F1} km{(b.Spec?.HighGravity == true ? " (heavy)" : "")}"));
            GD.Print($"  seed {w.Seed}: the start world's moons at {(moons == "" ? "none" : moons)}{(far != null ? $": {Charts.Tidy(far.Name)} at {far.Orbit / 1000:F1} km, warped to" : ": none past what stays in its world, rolled again")}");
            if (far != null) return w;
        }
        return null;
    }

    IEnumerable<int> Scenario()
    {
        string only = _args.GetValueOrDefault("only"); // --only=wrap: that timing alone, on any world
        WorldChoice world = only != null ? WorldChoice.Tested : Rolled();
        if (world == null)
        {
            Fail($"SET-UP MISS, no start world of the run's kind with a moon past its orbit world's {ZoneRadius / 1000:F0} km edge in 80 rolls");
            yield break;
        }
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "far-moon-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        _model = _game.Surface.Planet.StarSystem;
        _moon = FarMoon(_model);
        if (_moon != null) GD.Print($"  the far moon: {Charts.Tidy(_moon.Name)}, {_moon.Orbit / 1000:F1} km from the start world's centre, {_moon.Radius / 1000:F1} km in radius, {_moon.Spec}");
        _frames = new FrameWindow(this);
        foreach (int x in _drive.Harness.Aboard()) yield return x;
        _skiff = _game.Survivor.Seated;
        if (!Check(_skiff != null, "the sleeper is at the Skiff's controls")) yield break;
        foreach (int x in AcrossTheWrap()) yield return x;
        if (only == "wrap") yield break;
        foreach (int x in Climb()) yield return x;
        if (!_game.InOrbit) yield break;
        Zones("in the start orbit");
        foreach (int x in AtTheEdge()) yield return x;
        foreach (int x in WarpToTheMoon()) yield return x;
        if (_game.Zone is not OrbitZone { Home.Body: var arrived } || arrived != _moon) yield break;
        foreach (int x in DownOntoIt()) yield return x;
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
        Vector3 at = _skiff.Body.InParentPosition.ToGodot();
        var start = new Vector3(w - 2f, 0f, at.Z);
        start.Y = MathF.Max(s.Grounds.Natural(start.X, start.Z), 0f) + 150f;
        GD.Print($"  (setup: the Skiff put {start.Y:F0} m up at {start}, 2 m west of the map's east edge at {w:F0} m)");
        Put(start);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !s.Streamer.ReadyAround(start, 1, needCollision: false)) yield return Held(start);
        Structure hull = Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), s.Data.Catalogue, out _);
        var across = new Vector3(3f, 0f, start.Z + 30f);
        across.Y = s.Grounds.Natural(across.X, across.Z) + 1f;
        // (A wreck on a planet is one where it came down, fixed as a base is: an orbit's derelict here is held by nothing, and with no
        // collision under it across the seam it sank till the crossing brought collision and the stuck-safety lifted it out.)
        Vessel other = Vessel.SpawnGroundWreck(s, hull, across.ToNumerics(), N.Quaternion.Identity);
        GD.Print($"  (setup: a wreck of the Skiff's blueprint set down at {across}, 3 m east of the map's west edge: across the seam from the Skiff)");
        for (int i = 0; i < 60 * 3; i++) yield return Held(start);
        int wraps = WrapsOn(s);
        N.Vector3 otherAt = other.Body.InParentPosition;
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
                otherMoved = N.Vector3.Distance(other.Body.InParentPosition, otherAt);
            }
            yield return 0;
        }
        Check(marked, $"the Skiff crossed the map's east edge and went round it ({WrapsOn(s) - wraps} went round, the Skiff at {_skiff.Body.InParentPosition.ToGodot()})");
        Check(marked && otherMoved < 1f, $"the wreck across the seam didn't go round with the Skiff: {otherMoved:F2} m (the map is {w:F0} m across), at {other.Body.InParentPosition.ToGodot()}");
        for (int i = 0; i <= FrameWindow.Frames + 2; i++) yield return 0;
    }

    /// <summary>The Skiff put at a point, still.</summary>
    void Put(Vector3 at)
    {
        _skiff.Body.InParentPosition = at.ToNumerics();
        _skiff.Body.InParentVelocity = N.Vector3.Zero;
        _skiff.Body.InParentAngularVelocity = N.Vector3.Zero;
        _skiff.Binding.Teleport();
    }

    /// <summary>Held at a point while the ground streams in under it.</summary>
    int Held(Vector3 at)
    {
        if (_skiff.Body.InParentPosition.ToGodot().DistanceTo(at) > 1f) Put(at);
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

    // ---- Out to the moon -------------------------------------------------------------------------------------------------------

    /// <summary>The moon's centre in the world the Skiff is in, where the system has it now.</summary>
    Vector3 MoonAt() => Spaceflight.FromSystem(_game.Orbit, _model.Position(_moon, _game.Orbit.Days)).ToGodot();

    /// <summary>
    /// Flown at the moon from inside the start orbit, at full thrust: the start orbit's edge holds the Skiff as the cap holds a climb,
    /// its way out taken off, for <see cref="HeldSeconds"/> against it. No crossing: the moon is reached by warp. SETUP SHORTCUT
    /// (printed): the Skiff put still 4 km inside the edge on the line from the start world to the moon (the cruise out is MoonTest's).
    /// </summary>
    IEnumerable<int> AtTheEdge()
    {
        GD.Print($"-- flown at {Charts.Tidy(_moon.Name)}, out to the start orbit's edge --");
        Vessel v = _skiff;
        OrbitZone start = _game.Orbit;
        float farthest = 0f, edge = ZoneRadius;
        Vector3 inside = (MoonAt() - start.Home.Centre).Normalized() * (edge - 4000f); // the zone's fixed centre is its frame's origin
        GD.Print($"  (setup: the Skiff put still at {inside}, 4 km inside the start orbit's edge towards the moon)");
        Put(inside);
        int crossings = Flight.Crossings.Count, ticks = 0, held = 0;
        foreach (int x in _drive.Pilot.FlyTo(v, MoonAt, 300f, 900f))
        {
            Zones("flown at the moon");
            float d = v.Body.InParentPosition.Length(); // the zone's fixed centre is its frame's origin
            farthest = MathF.Max(farthest, d);
            if (d >= edge - 1f) held++;
            if (++ticks % 1200 == 0)
                GD.Print($"  ({ticks / 60} s: {(edge - d) / 1000:F1} km to the edge at {v.Body.InParentVelocity.Length():F0} m/s, {MoonAt().DistanceTo(v.Body.InParentPosition.ToGodot()) / 1000:F1} km from the moon's centre)");
            if (held >= 60 * HeldSeconds) break;
            yield return x;
        }
        _game.Controls.ReleaseAll();
        GD.Print($"  (flown at the moon {ticks / 60} s, against the edge {held / 60f:F1} s, {MoonAt().DistanceTo(v.Body.InParentPosition.ToGodot()) / 1000:F1} km from its centre)");
        Check(held >= 60 * HeldSeconds && farthest <= edge + 0.01f && _game.Zone == start && Flight.Crossings.Count == crossings,
            $"flown at {Charts.Tidy(_moon.Name)}, the Skiff held at its orbit world's edge: {farthest:F1} m from its centre at most against the {edge:F0} m edge, {held / 60f:F1} s against it, no crossing, in {_game.Zone.Name}");
        Check(_unseen == null, $"the moon was drawn every frame of the way ({_unseen ?? "never lost"})");
    }

    /// <summary>From the edge, nose turned back in (the edge takes off any way out) and up to a short warp's speed: the warp to the moon, into its own orbit world.</summary>
    IEnumerable<int> WarpToTheMoon()
    {
        Vessel v = _skiff;
        foreach (int x in _drive.Pilot.Stop()) yield return x;
        Vector3 inward = -v.Body.InParentPosition.ToGodot().Normalized();
        foreach (int x in _drive.Pilot.TurnTo(v, inward, inward.Cross(Vector3.Right).Length() > 0.1f ? inward.Cross(Vector3.Right).Normalized() : Vector3.Up)) yield return x;
        foreach (int x in _drive.Harness.WarpSpeed(v, _moon)) yield return x;
        string no = Flight.Warp(_moon);
        Slice.Orbit.Jump j = no == null ? Flight.Jumping : null;
        SurfaceZone was = _game.Zone;
        for (int i = 0; i < 60 * 240 && j?.Running == true; i++)
        {
            if (_game.Zone != was)
            {
                _frames.Mark("the warp's arrival at the moon");
                was = _game.Zone;
            }
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        Check(j?.Now == Slice.Orbit.Jump.Stage.Done && _game.Zone is OrbitZone { Home.Body: var b } && b == _moon && v.Zone == _game.Zone,
            $"warped to {Charts.Tidy(_moon.Name)}: arrived in its own orbit world ({no ?? j.Now.ToString()}, in {_game.Zone.Name}; the arrival's own ticks at most {Flight.WorstArrivalMs:F1} ms)");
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
        _unseen = $"in {o.Name} {_skiff.Body.InParentPosition.ToGodot().DistanceTo(MoonAt()) / 1000:F1} km from it: no globe of it shown, its far look at {fade:P0}";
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
        foreach (int x in _drive.Harness.Land(v, _drive.Harness.Pad(v.Body.InParentPosition.ToGodot(), 40f))) yield return x;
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
        foreach (int x in Harness.Jumping(j))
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

    // ---- 64 km -----------------------------------------------------------------------------------------------------------------

    float _farthest;
    string _farthestWhat = "nothing measured";

    /// <summary>The farthest anything in any orbit world stands from its frame's centre (every body, loose thing and moon in it), kept over the run.</summary>
    void Zones(string when)
    {
        foreach (OrbitZone o in Worlds.Orbits)
        {
            if (!o.IsNodeReady() || !o.Ready) continue; // (a giant's or the star's own body stands out of its zone: it is only the frame's reference)
            foreach (Body b in o.Physics.Bodies)
                if (b.Frame == null) Note(b.InParentPosition.Length(), $"{when}: a body in {o.Name}");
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

    /// <summary>Things on a surface gone round its map so far.</summary>
    static int WrapsOn(SurfaceZone s) => s.Wraps;
}
