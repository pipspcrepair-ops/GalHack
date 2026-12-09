using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using Weather.Model;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Large-scale weather on the galaxy clock (root-fix task T2.4 slice 3c; ARCHITECTURE.md 8: "Fronts and storm cells are a pure
/// function of seed and galaxy clock, like the timetable, so a viewer in orbit and a world's catch-up read the same storms. Only
/// hazards near an interest point are simulated"). Fresh systems are rolled until the start world has air and a moon with air (printed), a
/// second sleeper is left on the start world to keep it running, and the ship is taken to the moon (a short warp) and set
/// down, the sleeper out beside it. Its weather read from orbit on the way down, the moon's on its ground, and the start
/// world's (run the whole way, then parked a while and come back to) each equal a twin of that world's weather made from its seed
/// alone and read at the same clock, with a storm in the start world's sky. A storm forced on the moon (printed) strikes there,
/// round its sleeper and the ship, by the moon's own hazards, and its storms stand where seed and clock put them.
///
/// Run: .\tools\test.ps1 -Scene res://tests/StormyMoonTest.tscn
/// </summary>
public partial class StormyMoonTest : Node
{
    const int WatchdogMinutes = 30;
    /// <summary>The clock run fast while a storm is waited for in the start world's sky: a game hour in 6 s.</summary>
    const double FastClock = 600;

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Orbiter _moonBody;
    SurfaceZone _moon;
    WeatherSim _moonTwin;
    int _fromOrbit, _fromOrbitOff;
    string _fromOrbitWhy;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        ProcessPriority = 2_000_000; // after the globe's weather has read its world this frame
        _run = Scenario().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (_game?.Phase == Phase.Playing) FromOrbit();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// A moon of the system with air enough for weather, that the ship can lift off again, the nearest first: the start world's own
    /// (in its orbit world, or a far one in an orbit world of its own, T2.10), else another world's; every one is warped to. Null for none.
    /// (On a volcanic start no moon of the start world has air in 2000 rolls: another world's moon is the only one there is.)
    /// </summary>
    static Orbiter StormyMoon(StarSystem model) => model.Bodies
        .Where(b => b.Kind == OrbiterKind.Moon && b.Spec is { HighGravity: false } spec && spec.Air.Present && SkySystem.For(spec).Density >= SurfaceWeather.NoAir)
        .OrderBy(b => WorldManager.Circling(b) != WorldManager.Circling(model.Home)).ThenBy(b => Math.Abs(WorldManager.Circling(b).Orbit - model.Home.Orbit)).ThenBy(b => b.Orbit)
        .FirstOrDefault();

    /// <summary>The run's world, or the first of its kind's rolls from it with air and a moon with air (printed, with the rolls it took); null when 2000 have none.</summary>
    static WorldChoice Rolled()
    {
        int rolls = 0;
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(2000))
        {
            rolls++;
            StarSystem system = w.Place().System;
            if (system.Home.Spec is not { Air.Present: true } || StormyMoon(system) is not { } moon) continue;
            GD.Print($"  seed {w.Seed}, roll {rolls}: the start world has air, and {Charts.Tidy(moon.Name)} is a moon with air ({moon.Spec}), {moon.Orbit / 1000:F1} km out, warped to");
            return w;
        }
        return null;
    }

    IEnumerable<int> Scenario()
    {
        WorldChoice world = Rolled();
        if (world == null)
        {
            Fail("SET-UP MISS, no start world with air and a moon with air in 2000 rolls of the run's kind");
            yield break;
        }
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "stormy-moon-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World}");
        SurfaceZone start = _game.Surface;
        _moonBody = StormyMoon(start.Planet.StarSystem);
        GD.Print($"  the moon warped to: {Charts.Tidy(_moonBody.Name)}, {_moonBody.Spec}");
        WeatherSim startTwin = SurfaceWeather.Make(start.Data.Weather, start.Planet);
        // A second sleeper beside the local one: the point that keeps the start world running while the local one is away.
        Slice.Player.Sleeper second = null;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), _game.Survivor.WorldFeet + new Vector3(6f, 0f, 0f), s => second = s)) yield return x;

        foreach (int x in _drive.Harness.Arrive(_moonBody)) yield return x;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        _moon ??= _game.Zone;
        WeatherSim sky = _moon.Weather.Sim;
        Vector3 Me() => _game.Survivor.WorldFeet;
        if (!Check(_game.Zone == _moon && ship.Zone == _moon && !sky.IsStill && Me().DistanceTo(ship.Body.Position.ToGodot()) < 30f,
                $"stormy moon: the ship set down on {Charts.Tidy(_moonBody.Name)}, a moon with air, and the sleeper out beside it ({_game.Zone.Name}, the ship in {ship.Zone.Name}, {Me().DistanceTo(ship.Body.Position.ToGodot()):F0} m off it; its weather {(sky.IsStill ? "still" : "alive")})")) yield break;

        // Read from orbit on the way down: the moon's world parked, its weather read by its globe alone.
        if (_fromOrbit == 0) Fail("SET-UP MISS, the moon's globe never read its weather while it lay parked under the ship");
        else Check(_fromOrbitOff == 0, $"a function of seed and clock: the moon's weather read from orbit by its globe, its world parked, is its twin's at the same clock ({_fromOrbit - _fromOrbitOff} of {_fromOrbit} reads{(_fromOrbitWhy == null ? "" : ": " + _fromOrbitWhy)})");
        _moonTwin.At(sky.Time);
        string moonOff = Differs(sky, _moonTwin);
        Check(moonOff == null, $"a function of seed and clock: the moon's weather, its world come to and running, is its twin's at the same clock ({moonOff ?? $"the same at {sky.Time:F0} s"})");

        // The start world ran the whole way under the second sleeper: the clock run fast till a storm stands in its sky.
        WeatherSim home = start.Weather.Sim;
        _game.ClockScale = FastClock;
        int waited = 0;
        for (; waited < 60 * 120 && !Stormy(home); waited++) yield return 0;
        _game.ClockScale = 1;
        yield return 0;
        if (!Stormy(home))
        {
            Fail($"SET-UP MISS, no storm in the start world's sky in {waited / 60 * FastClock / 3600:F1} game hours ({Describe(home)})");
            yield break;
        }
        bool ranAll = !Driver.Parked(start);
        startTwin.At(home.Time);
        string ranOff = Differs(home, startTwin);
        Check(ranAll && ranOff == null,
            $"a function of seed and clock: the start world that ran the whole way has its twin's storms at the same clock ({(ranAll ? "running" : "parked")}; {Describe(home)}; {ranOff ?? "the same"})");

        // Parked a while (the second sleeper logged off) and come back to: read at the new clock, never stepped through the gap.
        second.Connected = false;
        yield return 0;
        double left = home.Time;
        int steps = home.Steps;
        _game.ClockScale = FastClock;
        for (int i = 0; i < 120; i++) yield return 0;
        bool parked = Driver.Parked(start) && home.Steps == steps;
        _game.ClockScale = 1;
        second.Connected = true;
        for (int i = 0; i < 3; i++) yield return 0;
        double gap = home.Time - left;
        startTwin.At(home.Time);
        string backOff = Differs(home, startTwin);
        Check(parked && gap > 60 && home.Steps - steps <= 4 && backOff == null,
            $"a function of seed and clock: the start world parked {gap:F0} s of the clock ({(parked ? "not stepped meanwhile" : "stepped while parked")}) and come back to reads its twin's storms at the new clock, {home.Steps - steps} steps since ({Describe(home)}; {backOff ?? "the same"})");

        // SETUP SHORTCUT: a lightning storm forced on the moon, as the debug key forces one, round its first point (the sleeper).
        double forced = sky.Time;
        sky.Snap(WeatherKind.Thunderstorm);
        Vector3 anchor = sky.SegmentAt(forced).Anchor ?? Vector3.Zero;
        GD.Print($"  (setup: a lightning storm forced on {_moon.Name} at {forced:F0} s round {anchor}: the debug key's jump)");
        _moonTwin.Step(0f, forced, new[] { new HazardPoint(0, anchor) });
        _moonTwin.Snap(WeatherKind.Thunderstorm);
        float reach = sky.Data.Lightning.StrikeOffset + sky.Data.Lightning.Radius;
        int bolts = 0, nearMe = 0, nearShip = 0, stepsBefore = sky.Steps;
        void Struck(WeatherEvent e)
        {
            if (e.Kind != WeatherEventKind.LightningStrike) return;
            bolts++;
            if (Flat(_moon.Planet.NearestCopy(e.Position, Me()), Me()) <= reach) nearMe++;
            Vector3 hull = ship.Body.Position.ToGodot();
            if (Flat(_moon.Planet.NearestCopy(e.Position, hull), hull) <= reach) nearShip++;
        }
        _moon.Weather.Happened += Struck;
        for (int i = 0; i < 60 * 90 && (nearMe == 0 || nearShip == 0); i++) yield return 0;
        _moon.Weather.Happened -= Struck;
        Check(nearMe > 0 && nearShip > 0 && sky.Steps > stepsBefore,
            $"stormy moon: struck there, by the moon's own hazards round its sleeper: {nearMe} bolts within {reach:F0} m of the sleeper, {nearShip} of the ship, of {bolts} ({sky.Steps - stepsBefore} steps of its weather)");
        _moonTwin.At(sky.Time);
        string stormOff = Differs(sky, _moonTwin);
        Check(Stormy(sky) && stormOff == null,
            $"stormy moon: its storms stand where seed and clock put them, its twin's at the same clock with the same storm forced ({Describe(sky)}; {stormOff ?? "the same"})");
    }

    /// <summary>On the way down, each second: the moon's world parked under the ship and its weather read by its globe at the clock, against its twin read then.</summary>
    void FromOrbit()
    {
        if (_moonBody == null || !_game.InOrbit || Engine.GetProcessFrames() % 60 != 0) return;
        _moon ??= WorldManager.CelestialOf(_game.Orbit, _moonBody)?.Surface;
        if (_moon == null || !_moon.Arrived || !Driver.Parked(_moon) || _moon.Weather.Sim.IsStill) return;
        WeatherSim sim = _moon.Weather.Sim;
        if (sim.Time != _game.Clock) return; // not read by the globe this frame
        _moonTwin ??= SurfaceWeather.Make(_moon.Data.Weather, _moon.Planet);
        _moonTwin.At(sim.Time);
        _fromOrbit++;
        if (Differs(sim, _moonTwin) is { } why)
        {
            _fromOrbitOff++;
            _fromOrbitWhy ??= why;
        }
    }

    /// <summary>A storm in a world's sky: its front, a storm cell or a dust storm, grown past a trace.</summary>
    static bool Stormy(WeatherSim s) => s.Front is { Strength: > 0.05f } || s.Cells.Any(c => c.Strength > 0.05f) || s.DustStorms.Any(d => d.Strength > 0.05f);

    static string Describe(WeatherSim s) =>
        $"{s.Dominant} at {s.Time:F0} s, {(s.Front is { } f ? $"a front at {f.Strength:P0}" : "no front")}, {s.Cells.Count(c => c.Strength > 0.05f)} cells, {s.DustStorms.Count(d => d.Strength > 0.05f)} dust storms";

    /// <summary>How two weathers read at a time differ (the air, the ground, the front, every cell and dust storm), or null for none.</summary>
    static string Differs(WeatherSim a, WeatherSim b)
    {
        if (a.Time != b.Time) return $"read at {a.Time:F2} and {b.Time:F2} s";
        for (int p = 0; p < Conditions.Count; p++)
            if (MathF.Abs(a.Current[p] - b.Current[p]) > 1e-4f) return $"the air's {(Param)p} {a.Current[p]:F3} and {b.Current[p]:F3}";
        GroundCover ga = a.Ground, gb = b.Ground;
        if (MathF.Abs(ga.Wetness - gb.Wetness) > 1e-4f || MathF.Abs(ga.Snow - gb.Snow) > 1e-4f) return $"the ground wet {ga.Wetness:F3}/{gb.Wetness:F3}, snowy {ga.Snow:F3}/{gb.Snow:F3}";
        Front fa = a.Front, fb = b.Front;
        if ((fa == null) != (fb == null)) return $"a front in one sky only ({(fa == null ? "the twin's" : "the world's")})";
        Vector2 size = a.WorldSize;
        if (fa != null && (fa.Id != fb.Id || DustStorm.Apart(fa.Centre, fb.Centre, size).Length() > 0.01f || MathF.Abs(fa.Strength - fb.Strength) > 1e-4f))
            return $"the front {fa.Id} at {fa.Centre:F1} ({fa.Strength:P0}) and {fb.Id} at {fb.Centre:F1} ({fb.Strength:P0})";
        if (a.Cells.Count != b.Cells.Count) return $"{a.Cells.Count} and {b.Cells.Count} storm cells";
        foreach (StormCell c in a.Cells)
            if (!b.Cells.Any(d => d.Id == c.Id && DustStorm.Apart(c.Position, d.Position, size).Length() < 0.01f && MathF.Abs(c.Strength - d.Strength) < 1e-4f && c.Radius == d.Radius))
                return $"cell {c.Id} at {c.Position:F1} ({c.Strength:P0}) not the twin's";
        if (a.DustStorms.Count != b.DustStorms.Count) return $"{a.DustStorms.Count} and {b.DustStorms.Count} dust storms";
        foreach (DustStorm d in a.DustStorms)
            if (!b.DustStorms.Any(e => e.Id == d.Id && DustStorm.Apart(d.Position, e.Position, size).Length() < 0.01f && MathF.Abs(d.Strength - e.Strength) < 1e-4f))
                return $"dust storm {d.Id} at {d.Position:F1} ({d.Strength:P0}) not the twin's";
        return null;
    }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
