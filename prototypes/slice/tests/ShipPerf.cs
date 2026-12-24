using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// What a big ship's lights cost to draw, on one branch: run it on two with the same --seed and --type to set them side by side (it asks
/// nothing of the game that older ones hadn't). Windowed, on a quiet machine:
///   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ShipPerf.tscn -Window -Extra --ship=FRIGATE.gbp,--seed=N,--type=KIND
/// Timed, each by day and by night: a small craft with one lamp; the blueprint --ship from the end of its bay (--eye=x,y,z>x,y,z in its cells), at a run down it, and
/// from off its bow, all of it and its spotlights in view; the same with its hall's lamps at the brightest step the build has; and a base of 126 rooms with a lamp in each; all the same ways. --settings=PATH
/// plays by the owner's settings, --minspec=1 on the 4-core stand-in (<see cref="MinSpec"/>), --shots=DIR keeps a picture of each. A view
/// whose graphics card's worst frame, or whose middle frame, goes over --limit=MS (one frame at 60 a second) is timed again with each kind of its lights off in turn. It
/// judges nothing: numbers to compare. A whole frame over the limit says what held it. --only="a base" --view="inside day" --frames=3000 times one view for longer.
/// </summary>
public partial class ShipPerf : Node
{
    const int Warm = 60;
    /// <summary>Frames timed of a view with some of its lights off.</summary>
    const int Few = 100;
    int Frames => int.Parse(_args.GetValueOrDefault("frames", "300"));
    double Limit => double.Parse(_args.GetValueOrDefault("limit", "16.7"), System.Globalization.CultureInfo.InvariantCulture);
    int _frames;

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<double> _times = new(), _cpu = new(), _gpu = new();
    bool _timing, _warm;
    long _last;
    /// <summary>What each frame over the limit was doing: its number and time, and in it the collector's stops, the main thread's own time and the ticks that waited for a worker.</summary>
    readonly List<string> _slow = new();
    ulong _cycles;
    double _stopped;
    int _whole;
    Vessel _lit;
    /// <summary>Where the viewer goes over the frames timed, from 0 to 1 of them.</summary>
    Action<float> _along;

    public override void _Ready()
    {
        Backstop.Limit(25);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        if (_args.ContainsKey("settings")) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested, SettingsPath = _args.GetValueOrDefault("settings") };
        AddChild(_game);
        _drive = new Driver(_game);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        MinSpec.Hold();
        if (_lit != null) _lit.Power.ChargeMJ = _lit.Power.CapacityMJ; // STAGING: kept charged, so its lights stay on
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL TIMED in {_clock.Elapsed.TotalSeconds:F0} s" : $"{Failures} CHECK(S) FAILED");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        long now = _clock.ElapsedTicks;
        double ms = (now - _last) * 1000.0 / Stopwatch.Frequency;
        _last = now;
        ulong cycles = PlanetSurface.FrameProbe.Cycles();
        double own = PlanetSurface.FrameProbe.CyclesPerMs > 0 ? (cycles - _cycles) / PlanetSurface.FrameProbe.CyclesPerMs : 0, stopped = GC.GetTotalPauseDuration().TotalMilliseconds;
        int whole = GC.CollectionCount(2);
        if (_timing && !_warm && ms > Limit)
            _slow.Add($"frame {_times.Count + 1} took {ms:F1} ms: the collector stopped it for {stopped - _stopped:F1} ms ({whole - _whole} whole collections), the main thread ran for {own:F1} ms, {TickJobs.Report}");
        (_cycles, _stopped, _whole) = (cycles, stopped, whole);
        TickJobs.Reset(); // (a frame's own waits)
        if (!_timing) return;
        _times.Add(ms);
        _along?.Invoke(_warm ? 0f : Math.Min(1f, _times.Count / (float)_frames));
        Rid vp = GetViewport().GetViewportRid();
        _cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp) + RenderingServer.GetFrameSetupTimeCpu());
        _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
    }

    static double At(List<double> l, double q) => l.Count == 0 ? 0 : l.OrderBy(t => t).ElementAt(Math.Min(l.Count - 1, (int)(q * l.Count)));

    /// <summary>The lit lights of the structure timed.</summary>
    List<Light3D> Lit() => _lit.View.FindChildren("*", "Light3D", true, false).OfType<Light3D>().Where(l => l.LightEnergy > 0f && l.IsVisibleInTree()).ToList();

    IEnumerable<int> Frame(string what, int frames)
    {
        _frames = frames;
        // (Settings played by may hold frames to the screen's own rate: that would hide what one costs.)
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        _timing = _warm = true;
        _times.Clear();
        while (_times.Count < Warm) yield return 0;
        _warm = false;
        _times.Clear(); _cpu.Clear(); _gpu.Clear(); _slow.Clear();
        while (_times.Count < frames) yield return 0;
        _timing = false;
        foreach (string s in _slow) GD.Print($"SHIPPERF slow | {what} | {s}");
        List<Light3D> lit = Lit();
        int spots = lit.Count(l => l is SpotLight3D), lamps = lit.Count - spots, shadows = lit.Count(l => l.ShadowEnabled);
        // (And every other light lit in the world drawn: the sun, the moon, a torch.)
        var others = GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>().Where(l => l.LightEnergy > 0f && l.IsVisibleInTree() && l.ShadowEnabled).Except(lit).Select(l => l.Name.ToString()).ToList();
        GD.Print($"SHIPPERF frame | {what} | {lamps} lamps, {spots} spotlights lit, {shadows} of them cast shadows, others that do: {(others.Count == 0 ? "none" : string.Join(" ", others))} | frame p50 {At(_times, 0.5):F2} p95 {At(_times, 0.95):F2} p99 {At(_times, 0.99):F2} worst {_times.Max():F2} | GPU p50 {At(_gpu, 0.5):F2} p95 {At(_gpu, 0.95):F2} p99 {At(_gpu, 0.99):F2} worst {_gpu.Max():F2} | renderer CPU p50 {At(_cpu, 0.5):F2} p95 {At(_cpu, 0.95):F2} p99 {At(_cpu, 0.99):F2} ms");
    }

    static int Hung => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY && Orientations.ToWorld(o, Dir.PosY) == Dir.PosZ);
    static int Across => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosX && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY);

    /// <summary>Three decks of 42 rooms in 63 m by 61 m, a doorway between each and the next and out through its sides, a lamp in each, and doors in one side's and in a wall across the middle.</summary>
    static Structure Base(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Rooms", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        for (int x = 0; x <= 62; x++) for (int y = 0; y <= 18; y++) for (int z = 0; z <= 60; z++)
        {
            bool deck = y % 6 == 0, across = x % 9 == 0 && x < 60 || x == 62, along = z % 10 == 0;
            if (!deck && !across && !along) continue;
            if (!deck && y % 6 is 1 or 2 && across != along && (across ? z % 10 == 5 : x % 9 == 4)) continue;
            s.Set(new Int3(x - 31, y, z - 30), wall);
        }
        foreach (int x in new[] { 0, 27 }) for (int y = 1; y < 18; y += 6) for (int z = 5; z < 60; z += 10) s.Set(new Int3(x - 31, y, z - 30), Building.Make(s, cat.Type("door-plain-1x2x1"), rot: Across));
        int hung = Hung;
        for (int x = 4; x < 62; x += 9) for (int y = 5; y < 18; y += 6) for (int z = 5; z < 60; z += 10) s.Set(new Int3(x - 31, y, z - 30), Building.Make(s, cat.Type("light"), rot: hung));
        s.SetCore(new Int3(-30, 1, -29), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>A cabin 5 m by 9 m with a doorway in its side and one lamp: a small craft's hull.</summary>
    static Structure Small(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Small craft", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        for (int x = -3; x <= 3; x++) for (int y = 0; y <= 4; y++) for (int z = -5; z <= 5; z++)
            if ((Math.Abs(x) == 3 || y is 0 or 4 || Math.Abs(z) == 5) && !(x == 3 && z == 0 && y is 1 or 2)) s.Set(new Int3(x, y, z), wall);
        s.Set(new Int3(0, 3, 0), Building.Make(s, cat.Type("light"), rot: Hung));
        s.SetCore(new Int3(0, 1, -4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    static Vector3 Point(string t) { float[] v = t.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new(v[0], v[1], v[2]); }

    IEnumerable<int> Scenario()
    {
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        SurfaceZone zone = _game.Zone;
        if (DisplayServer.GetName() == "headless") Fail("set-up: headless, there is no frame to time");
        zone.Weather.Bridge.Calm = true;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        zone.Game.ClockScale = 0;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        Vector3 ground = play.FlatSpot(_game.Start, 90f, span: 64f);
        GD.Print($"SHIPPERF world {_game.World}, window {DisplayServer.WindowGetSize()}, {_args.GetValueOrDefault("settings", "default settings")}, {(_args.ContainsKey("minspec") ? "minimum spec's stand-in" : "whole machine")}, {RenderingServer.GetVideoAdapterName()}");
        // The sleeper stands in the middle of what is timed.
        void Stand(float up) => _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z) + Vector3.Up * up).ToNumerics());
        Stand(0.2f);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        // (Looked for from where they stand: noon is another hour a kilometre off.)
        double noon = Staging.HighSun(_game), midnight = Staging.HighSun(_game, highest: false);
        double Height(double hour) => Mathf.RadToDeg(Math.Asin(Math.Clamp(zone.Sky.SunAt(hour).Y, -1f, 1f)));
        GD.Print($"SHIPPERF day at {noon:F3}, the sun {Height(noon):F0} degrees up; night at {midnight:F3}, the sun {Height(midnight):F0}; {_game.Start.DistanceTo(ground):F0} m from the start");

        Structure ship = null;
        if (_args.TryGetValue("ship", out string file))
        {
            ship = Blueprint.Load(System.IO.File.ReadAllText(file), cat, out var errors);
            if (errors.Count > 0) Fail($"set-up: {file} has {errors.Count} errors: {errors[0]}");
        }
        else Fail("set-up: no --ship=FILE.gbp to time");
        string[] eye = _args.GetValueOrDefault("eye", "-20,3,-15.5>19,3.5,-15.5").Split('>');
        foreach (var (name, s) in new[] { ("a small craft with one lamp", Small(cat)), ("the ship", ship), ("the ship with its hall at its brightest", ship == null ? null : Blueprint.Load(System.IO.File.ReadAllText(file), cat, out _)), ("a base of 126 lit rooms", Base(cat)) })
        {
            if (s == null || !name.StartsWith(_args.GetValueOrDefault("only", ""))) continue;
            var (lo, hi) = s.Bounds();
            Vessel v = _lit = Vessel.SpawnBase(zone, s, (ground + Vector3.Up * (0.6f - lo.Y)).ToNumerics(), 0.6f);
            // (A tall hall's lamps: eight metres clear under them.)
            var tall = s.Devices().Where(d => s.TypeOf(d.block).IsLight && Enumerable.Range(1, 8).All(k => !s.Has(d.pos - new Int3(0, k, 0)))).Select(d => d.pos).ToList();
            var hall = tall.Select(p => new Vector3(p.X, p.Y, p.Z) * s.Grid.CellSize).ToList();
            if (name.EndsWith("brightest"))
            {
                // Its tall hall's lamps at the last step this build has.
                foreach (Int3 p in tall) v.StyleLights(p, l => l.WithStep(LightSettings.Levels.Length));
                GD.Print($"SHIPPERF {tall.Count} lamps of its hall at {(tall.Count == 0 ? 0f : s.LightAt(tall[0]).Level)} times a new one's light");
                if (tall.Count == 0) Fail("set-up: no lamp over a tall hall");
            }
            foreach (int x in _drive.UntilSettled(60)) yield return x;
            foreach (int x in _drive.Wait(60)) yield return x;
            Harness.TimeOfDay(zone, noon);
            float wide = Math.Max(hi.X - lo.X, hi.Z - lo.Z);
            var mid = new Vector3((lo.X + hi.X) * 0.5f, (lo.Y + hi.Y) * 0.5f, (lo.Z + hi.Z) * 0.5f);
            (Vector3 From, Vector3 To) inside = name.StartsWith("the ship") ? (Point(eye[0]), Point(eye[1])) : name.StartsWith("a small") ? (new Vector3(0f, 2f, -3f), new Vector3(0f, 1.8f, 4f)) : (new Vector3(-26.5f, 2.2f, -29f), new Vector3(-26.5f, 2f, 28f));
            foreach (bool day in new[] { true, false })
                foreach (var (where, from, to, run) in new[] { ("inside", inside.From, inside.To, 0f), ("at a run through it", inside.From, inside.To, 0.9f), ("from off its bow, all of it in view", mid + new Vector3(wide * 0.55f, wide * 0.3f, -wide * 1.1f), mid, 0f) })
                {
                    if (_args.TryGetValue("view", out string one) && one != $"{where} {(day ? "day" : "night")}") continue;
                    Harness.TimeOfDay(zone, day ? noon : midnight);
                    Vector3 at = v.ToWorld(from.ToNumerics()), look = v.ToWorld(to.ToNumerics());
                    Basis way = Basis.LookingAt((look - at).Normalized(), Vector3.Up);
                    _game.FixedCamera = new Transform3D(way, at);
                    // (So far of the way at so many frames, the same spots on both sides however fast each draws.)
                    _along = run == 0f ? null : f => _game.FixedCamera = new Transform3D(way, at.Lerp(look, run * f));
                    string view = $"{name}, {where}, {(day ? "day" : "night")}";
                    foreach (int x in Frame(view, Frames)) yield return x;
                    double all = At(_gpu, 0.5), worst = _gpu.Max(), middle = At(_times, 0.5);
                    if (worst > Limit || middle > Limit)
                    {
                        GD.Print($"SHIPPERF over | {view} | the graphics card's worst {worst:F2}, the middle frame {middle:F2}, over {Limit} ms");
                        foreach (var (kind, of) in new (string, Func<Light3D, bool>)[] { ("its spotlights", l => l is SpotLight3D), ("its hall's lamps", l => l is not SpotLight3D && hall.Any(p => p.DistanceTo(l.Position) < 1f)), ("its other lamps", l => l is not SpotLight3D && !hall.Any(p => p.DistanceTo(l.Position) < 1f)) })
                        {
                            List<Light3D> off = Lit().Where(of).ToList();
                            if (off.Count == 0) continue;
                            foreach (Light3D l in off) l.Visible = false;
                            foreach (int x in Frame($"{view}, {kind} off", Few)) yield return x;
                            GD.Print($"SHIPPERF cost | {view} | {kind} ({off.Count}, {off.Count(l => IsInstanceValid(l) && l.Visible)} lit again by themselves) | the graphics card's middle frame {all - At(_gpu, 0.5):F2} ms less without, its worst {worst - _gpu.Max():F2} less");
                            foreach (Light3D l in off) if (IsInstanceValid(l)) l.Visible = true;
                        }
                    }
                    _along = null;
                    if (_args.TryGetValue("shots", out string dir))
                    {
                        System.IO.Directory.CreateDirectory(dir);
                        GetViewport().GetTexture().GetImage().SavePng(dir + "/" + $"{name}-{where}-{(day ? "day" : "night")}.png".Replace(",", "").Replace(' ', '-'));
                    }
                }
            _game.FixedCamera = null;
            _lit = null;
            zone.Remove(v);
            Stand(0.2f);
            foreach (int x in _drive.Wait(60)) yield return x;
        }
    }
}
