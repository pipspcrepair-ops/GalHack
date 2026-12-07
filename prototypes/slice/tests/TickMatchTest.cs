using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using Slice.Vehicles;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// T1.11, collision on the seed's ticks: one world played twice, the second time on the minimum spec's stand-in (4 cores, workers for 4)
/// under a busy load of its own (tools\busy-load.ps1, not Godot), through a walk, a bike ride, a flight and a fly-in that cross many streaming
/// boundaries, must match tick for tick. Each tick's fingerprint holds every live streamed solid (the ground's chunks, the trees and rocks,
/// the roads' ruins, wrecks and bridges, each with its shapes' hash), the sleeper and their vehicle, every other body, every creature and
/// every person. What T1.11 governs is judged: every live streamed solid must match every tick to the end; the sleeper, their vehicle
/// and every body must match too, until something outside T1.11 (the world's clock, a creature, a person) has parted, which may push them
/// off; once the sleeper is pushed off, what streams round them follows them, so the run is judged to that tick. Each part outside T1.11
/// is told as a finding, with its first tick, what parted and the clock-paced gate it most likely is. A world whose routes cross too few
/// boundaries while they can be judged is rolled again, and after three such, the run fails.
/// The waits for builds not done by their tick, the lead's latency and the costs of putting solids live and of digs are reported.
///
/// Run: .\tools\test.ps1 -Scene res://tests/TickMatchTest.tscn
/// </summary>
public partial class TickMatchTest : Node
{
    const int WatchdogMinutes = 45;
    const int WalkTicks = 30 * 60, BikeTicks = 10 * 60, FlightTicks = 8 * 60, ArriveTicks = 12 * 60;
    /// <summary>Column boundaries each route must cross, at the least.</summary>
    const int LeastCrossings = 10;
    const int MostOtherCauses = 3;

    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    string _stopFile;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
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
        StopLoad();
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>One tick's fingerprint, by what it holds, and the lists it was made from (to tell what parted).</summary>
    sealed class Print
    {
        public string Phase;
        /// <summary>A route's tick (not its set-up), and the first interest point's column then.</summary>
        public bool Route;
        public (int, int) Column;
        public List<(string Key, ulong Hash)> Solids, Rider, World, Bodies, Creatures, People;
        /// <summary>The sleeper as it stands, readable (told where the runs part).</summary>
        public string Sleeper;
    }

    static readonly string[] Parts = { "solids", "sleeper and vehicle", "bodies", "world's clock and weather", "creatures", "people" };
    /// <summary>The parts T1.11 governs: the streamed solids, the sleeper and their vehicle, and the bodies that can touch them.</summary>
    const int Governed = 3;
    static List<(string, ulong)> Part(Print p, int i) => i switch { 0 => p.Solids, 1 => p.Rider, 2 => p.Bodies, 3 => p.World, 4 => p.Creatures, _ => p.People };

    /// <summary>Ticks the sleeper moved with a column round them not live, each play's, and in all.</summary>
    readonly List<string> _entered = new();
    int _enteredTicks;

    static readonly string[] Routes = { "walk", "bike", "flight", "fly-in" };

    /// <summary>
    /// Each route judged once: on a world where something outside T1.11 pushed the sleeper off before a route crossed its boundaries, only
    /// the routes not yet judged are played again on a world rolled afresh; a route judged keeps its verdict and the world it was judged on.
    /// T1.11 parting on any world fails at once. After <see cref="MostOtherCauses"/> worlds with a route still unjudged, it fails.
    /// </summary>
    IEnumerable<int> Scenario()
    {
        var pending = new List<string>(Routes);
        var judgedOn = new Dictionary<string, string>();
        var worlds = new List<string>();
        int found = 0;
        _entered.Clear();
        _enteredTicks = 0;
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls())
        {
            var normal = new List<Print>();
            GD.Print($"-- {world}: paced normally ({string.Join(", ", pending)}) --");
            foreach (int x in Play(world, disturbed: false, pending, normal, null)) yield return x;
            var disturbed = new List<Print>();
            string failed = null;
            var parts = new List<string>();
            int judged = int.MaxValue;
            GD.Print($"-- {world}: again on the minimum spec's stand-in, under a busy load --");
            foreach (int x in Play(world, disturbed: true, pending, disturbed, normal, f => failed = f, parts.Add, t => judged = t)) yield return x;
            foreach (string f in parts) GD.Print($"  OUTSIDE T1.11: {f}");
            found += parts.Count;
            bool whole = judged < normal.Count || normal.Count == disturbed.Count;
            if (failed != null || !whole)
            {
                Fail($"two runs of one seed match tick for tick in what T1.11 governs ({world}): {failed ?? $"{normal.Count} ticks against {disturbed.Count}"}");
                yield break;
            }
            // The boundaries each route crossed while it could be judged (once the sleeper is pushed off by something outside T1.11, what
            // streams round them follows them, and can't be): a route that crossed enough is judged here.
            var crossings = normal.Take(Math.Min(judged, normal.Count)).Where(t => t.Route).GroupBy(t => t.Phase)
                .ToDictionary(g => g.Key, g => g.Zip(g.Skip(1), (a, b) => a.Column != b.Column ? 1 : 0).Sum());
            string counts = string.Join(", ", pending.Select(r => $"{r} {crossings.GetValueOrDefault(r)}")) + (judged < normal.Count ? $" (judged to tick {judged})" : "");
            worlds.Add($"{world}: {counts}");
            foreach (string r in pending.Where(r => crossings.GetValueOrDefault(r) >= LeastCrossings).ToList())
            {
                judgedOn[r] = $"{world} ({crossings[r]} boundaries)";
                pending.Remove(r);
            }
            if (pending.Count == 0) break;
            GD.Print($"  routes still to judge after {worlds.Count} of {MostOtherCauses} worlds: {string.Join(", ", pending)} (under {LeastCrossings} column boundaries before something outside T1.11 parted: {counts}); a world rolled afresh plays them");
            if (worlds.Count < MostOtherCauses) continue;
            Fail($"two runs of one seed match tick for tick: after {MostOtherCauses} worlds {string.Join(", ", pending)} couldn't be judged ({string.Join(" | ", worlds)})");
            yield break;
        }
        Check(_enteredTicks == 0, $"nothing the sleeper walks, rides or flies enters a column before its collision is live, at any speed: ticks one round them wasn't live as they moved: {string.Join(", ", _entered)}");
        Check(pending.Count == 0,
            $"two runs of one seed match tick for tick in what T1.11 governs (every live terrain, tree and infra collider and its shapes' hash every tick; the sleeper, their vehicle and every body until something outside it parts) through a walk, a bike ride, a flight and a fly-in, one paced normally and one on the stand-in under load (judged: {string.Join("; ", Routes.Select(r => $"{r} on {judgedOn[r]}"))}; parts outside it: {found})");
    }

    /// <summary>
    /// One play of a world: set up, then the three routes, a fingerprint every tick. Against <paramref name="against"/> (the run paced
    /// normally), it stops at the first tick that differs and tells it.
    /// </summary>
    IEnumerable<int> Play(WorldChoice world, bool disturbed, ICollection<string> routes, List<Print> into, List<Print> against, Action<string> failed = null, Action<string> found = null, Action<int> judged = null)
    {
        var me = Process.GetCurrentProcess();
        me.ProcessorAffinity = disturbed ? (IntPtr)0x55 : (IntPtr)((1L << System.Environment.ProcessorCount) - 1);
        TerrainStreamer.Cores = disturbed ? 4 : System.Environment.ProcessorCount;
        if (disturbed) StartLoad();
        _game = new Game.Game { Interactive = false, World = world, SkipIntro = true };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying(disturbed ? 360 : 120)) yield return x; // (a world takes two or three times as long to make on the stand-in under load)
        SurfaceZone zone = _game.Zone;
        TerrainStreamer streamer = zone.Streamer;
        streamer.Arrivals.ResetStats();
        long tick0 = streamer.Arrivals.Tick;
        int entered0 = streamer.EnteredUnlive;
        double busy0 = streamer.ColumnBuildMs, wall0 = _clock.Elapsed.TotalMilliseconds;
        int redone0 = streamer.Redone, edits0 = streamer.Edits;
        double editMs0 = streamer.EditTotalMs;
        bool stop = false;
        int followed = Parts.Length;
        bool routing = false;
        string phase = "walk";
        var lastColumn = streamer.SolidsFocus;
        var crossed = new Dictionary<string, int>();
        var held = new Dictionary<string, string>();

        // Each tick: the fingerprint taken, the boundaries counted, and set against the normal run's. A route's set-up runs to its end;
        // the route itself for its ticks.
        IEnumerable<int> Recorded(string name, IEnumerable<int> setUp, IEnumerable<int> route, int ticks)
        {
            if (stop || !routes.Contains(name)) yield break; // judged to an earlier tick, or judged on a world before: not played
            phase = name;
            foreach (int _ in setUp)
            {
                if (stop) yield break;
                yield return 0;
                Take(into.Count);
            }
            phase = name;
            crossed[name] = 0;
            int waits0 = streamer.Arrivals.Waits, hurried0 = streamer.Arrivals.Hurried, entered1 = streamer.EnteredUnlive;
            routing = true;
            using IEnumerator<int> e = route.GetEnumerator();
            for (int t = 0; t < ticks && !stop; t++)
            {
                if (!e.MoveNext()) _game.Controls.ReleaseAll();
                yield return 0;
                Take(into.Count);
            }
            _game.Controls.ReleaseAll();
            routing = false;
            held[name] = $"{name} {streamer.Arrivals.Waits - waits0} waits, {streamer.Arrivals.Hurried - hurried0} put live ahead of their tick, {streamer.EnteredUnlive - entered1} ticks moving by a column not live";
        }

        void Take(int tick)
        {
            Print p = Fingerprint(zone, phase);
            (p.Route, p.Column) = (routing, streamer.SolidsFocus);
            into.Add(p);
            if (streamer.SolidsFocus != lastColumn) crossed[phase] = crossed.GetValueOrDefault(phase) + 1;
            lastColumn = streamer.SolidsFocus;
            if (against == null || stop) return;
            if (tick >= against.Count) { failed?.Invoke("the normal run had ended"); stop = true; return; }
            // The streamed solids part: T1.11 fails. The sleeper, their vehicle or a body parting with nothing outside T1.11 parted before
            // fails too. Past a part outside it, what it governs is still followed; past a body pushed off by that, the solids and the
            // sleeper; past the sleeper pushed off, nothing (what streams round them follows them: it is judged to there).
            if (Differs(against[tick], p, followed) is not { } d) return;
            if (d.Part == 0 || followed == Parts.Length && d.Part < Governed)
            {
                failed?.Invoke($"parted at tick {tick}{(followed < Parts.Length ? " (after a part outside T1.11)" : "")}: {d.Line}");
                stop = true;
                return;
            }
            found?.Invoke($"parted at tick {tick}: {d.Line}");
            if (d.Part == 1)
            {
                // The sleeper pushed off by something outside T1.11: what streams round them follows them, so it is judged to here.
                judged?.Invoke(tick);
                stop = true;
                return;
            }
            followed = d.Part == 2 ? 2 : Governed; // (a body pushed off: the solids and the sleeper still followed)
        }

        Vector3 start = _game.Survivor.WorldFeet;
        // The walk: out of the bunker, then east, digging and hopping through what stands in the way.
        IEnumerable<int> Out()
        {
            if (_game.Bunker is { } b && b.Inside(_game.Survivor.WorldFeet, zone)) foreach (int x in _drive.ClimbOut(b)) yield return x;
            // Five of the Sleeper tool's digs into the ground ahead (its collision built again on the tick of each).
            for (int k = 0; k < 5; k++)
            {
                Vector3 at = _game.Survivor.WorldFeet + new Vector3(3f + k, 0f, 0f);
                at.Y = zone.Grounds.Natural(at.X, at.Z) - 0.6f;
                zone.Edits.Dig(new TerrainDigging.Terrain.Int3((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z)), 1.5f);
                foreach (int x in _drive.Wait(20)) yield return x;
            }
        }
        foreach (int x in Recorded("walk", Out(), _drive.WalkTo(start + new Vector3(600f, 0f, 0f), 3f, WalkTicks / 60f), WalkTicks)) yield return x;

        // The bike: set down, got on, and ridden flat out south.
        Vector3 way = Vector3.Back;
        IEnumerable<int> GetOn()
        {
            // SETUP SHORTCUT (printed): a hover bike set down on flat ground near the sleeper, and got on.
            // (Dry ground: a bike set down in a lake or a lava field throws its rider.)
            // (Where one can't be got on, as on a lava world's crust, the next flat spot out.)
            var play = new Playthrough(_game);
            Vector3 home = _game.Survivor.WorldFeet;
            for (int tried = 0, k = 0; _game.Survivor.OnBike == null; tried++)
            {
                if (tried == 4) throw new InvalidOperationException("no bike set down near the start can be got on (4 spots tried)");
                Vector3 pad = play.FlatSpot(home, 12f + 8f * k, startAngle: k * 0.9f, span: 6f);
                for (k++; k < 12 && zone.Planet.WaterSurfaceAt(pad) != null; k++) pad = play.FlatSpot(home, 12f + 8f * k, startAngle: k * 0.9f, span: 6f);
                _game.Survivor.PlaceOutside((pad + Vector3.Up * 0.5f + Vector3.Right * 3f).ToNumerics());
                foreach (int x in _drive.Wait(30)) yield return x;
                HoverBike bike = _game.Bikes.Place(pad + new Vector3(0f, 0.6f, 0f), MathF.Atan2(-way.X, -way.Z));
                foreach (int x in _drive.Wait(10)) yield return x;
                _game.Survivor.Mount(bike);
                foreach (int x in _drive.Wait(30)) yield return x;
                GD.Print($"  (setup: a hover bike set down at {pad}{(_game.Survivor.OnBike == bike ? " and got on" : ": it can't be got on")})");
            }
        }
        IEnumerable<int> Ride()
        {
            _game.Survivor.Yaw = MathF.Atan2(-way.X, -way.Z);
            _game.Controls.Hold(Key.W);
            // Held up (a trunk, a bank) for a second: a quarter turn, and on.
            for (int slow = 0; ; slow = _game.Survivor.OnBike is { } b && b.Speed < 3f ? slow + 1 : 0)
            {
                if (slow >= 60) { _game.Survivor.Yaw += MathF.PI / 2f; slow = 0; }
                yield return 0;
            }
        }
        foreach (int x in Recorded("bike", GetOn(), Ride(), BikeTicks)) yield return x;

        // The flight: off the bike, the harness's Skiff boarded, then flown low north-west through every column on the way.
        Vessel ship = null;
        IEnumerable<int> Board()
        {
            if (_game.Survivor.OnBike != null) foreach (int x in _drive.Tap(Key.F)) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            // Staged clear of the places (their blocks stand on the clock, outside T1.11, and a sleeper boarding among them is pushed
            // off by them, so the flight can't be judged): set down first at a flat spot 120 m from any, as a player walks clear.
            bool NearPlace(Vector3 p) => zone.Planet.Pois.Any(site => site.Instance != null && _game.Places.DistanceTo(site, p) < 120f);
            if (NearPlace(_game.Survivor.WorldFeet))
            {
                var play = new Playthrough(_game);
                Vector3 from = _game.Survivor.WorldFeet, clear = from;
                for (int k = 0; k < 12 && NearPlace(clear); k++) clear = play.FlatSpot(from, 150f + 60f * k, startAngle: k * 0.9f, span: 8f);
                _game.Survivor.PlaceOutside((clear + Vector3.Up * 0.3f).ToNumerics());
                GD.Print($"  (setup: set down clear of the places at {clear}, to board)");
                foreach (int x in _drive.Wait(60)) yield return x;
            }
            foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
            if (ship == null) throw new InvalidOperationException("the harness's Skiff wasn't set down");
            foreach (int x in _drive.Harness.Board(ship)) yield return x;
            // SETUP SHORTCUT (printed): sat in its seat where walking up to it didn't take it (ice, a slope).
            if (_game.Survivor.Seated != ship && _game.Survivor.Sit(ship)) GD.Print("  (setup: sat in the Skiff's seat; walking up to it didn't take it)");
            if (_game.Survivor.Seated != ship) throw new InvalidOperationException("the harness's Skiff can't be sat in");
            // Off its gear, as a pilot lifts off (a landed vessel is frozen till it is), and up clear of the ground.
            for (int i = 0; i < 180 && ship.Controller is { Frozen: true }; i++) { _game.Controls.Hold(Key.Space); yield return 0; }
            for (int i = 0; i < 90; i++) { _game.Controls.Hold(Key.Space); yield return 0; }
            _game.Controls.Hold(Key.Space, false);
        }
        IEnumerable<int> Fly()
        {
            Vector3 far = ship.Body.Position.ToGodot() + new Vector3(-4000f, 0f, -4000f);
            foreach (int x in _drive.Pilot.FlyTo(ship, () => far with { Y = MathF.Max(zone.Grounds.Natural(far.X, far.Z), zone.Grounds.Natural(ship.Body.Position.X, ship.Body.Position.Z)) + 45f }, 20f, FlightTicks / 60f, through: true)) yield return x;
        }
        foreach (int x in Recorded("flight", Board(), Fly(), FlightTicks)) yield return x;

        // The fly-in: the Skiff set down landed on ground nothing has been near, left to settle as any set-down is, then flown off it
        // flat out and low through a ruin (its ground, trees and the roads' ruins all come in ahead of it on the way).
        Vector3 ruinAt = Vector3.Zero;
        IEnumerable<int> SetDownFar()
        {
            // SETUP SHORTCUT (printed): the Skiff set down landed 400 m short of a flavour ruin 1.5 to 4 km off (2 km on where none is).
            // (Broken to a wreck in the flight, as on a lava world's ground: the harness's next Skiff, boarded.)
            if (ship?.Controller == null) foreach (int x in Board()) yield return x; // (or the flight was judged on a world before)
            Vector3 from = ship.Body.Position.ToGodot();
            float Away(Vector3 c) => new Vector2(c.X - from.X, c.Z - from.Z).Length();
            var ruins = (zone.Planet.Infra?.Ruins ?? new()).Select(r => zone.Planet.NearestCopy(new Vector3((float)r.Center.X, 0f, (float)r.Center.Z), from))
                .Where(c => Away(c) > 1500f && Away(c) < 4000f).OrderBy(c => MathF.Abs(Away(c) - 2000f)).ToList();
            ruinAt = ruins.Count > 0 ? ruins[0] : from + new Vector3(-1414f, 0f, -1414f);
            Vector3 way = new Vector3(ruinAt.X - from.X, 0f, ruinAt.Z - from.Z).Normalized();
            Vector3 pad = ruinAt - way * 400f;
            ship.Controller.PlaceLanded(ship.Body, new System.Numerics.Vector3(pad.X, zone.Grounds.Natural(pad.X, pad.Z) + ship.Body.Shape.FeetBelowOrigin + 0.02f, pad.Z), MathF.Atan2(-way.X, -way.Z));
            ship.Binding.Teleport();
            GD.Print($"  (setup: the Skiff set down landed at {pad}, 400 m short of {(ruins.Count > 0 ? "a ruin" : "a point")} at {ruinAt}, and left to settle)");
            // Settled as a set-down is: held (landed, frozen) till the ground, trees and ruins round it are in.
            for (int i = 0; i < 600 && !(streamer.CollisionAround(ship.Body.Position.ToGodot(), 2) && streamer.Arrivals.Pending == 0); i++) yield return 0;
        }
        IEnumerable<int> FlyIn()
        {
            // Off its gear (a landed vessel is frozen till it lifts), then flat out 30 m up through the ruin and on.
            for (int i = 0; i < 180 && ship.Controller is { Frozen: true }; i++) { _game.Controls.Hold(Key.Space); yield return 0; }
            for (int i = 0; i < 40; i++) { _game.Controls.Hold(Key.Space); yield return 0; }
            _game.Controls.Hold(Key.Space, false);
            Vector3 beyond = ruinAt + new Vector3(ruinAt.X - ship.Body.Position.X, 0f, ruinAt.Z - ship.Body.Position.Z).Normalized() * 1500f;
            foreach (int x in _drive.Pilot.FlyTo(ship, () => beyond with { Y = MathF.Max(zone.Grounds.Natural(beyond.X, beyond.Z), zone.Grounds.Natural(ship.Body.Position.X, ship.Body.Position.Z)) + 30f }, 20f, ArriveTicks / 60f, through: true)) yield return x;
        }
        foreach (int x in Recorded("fly-in", SetDownFar(), FlyIn(), ArriveTicks)) yield return x;

        SolidQueue q = streamer.Arrivals;
        string Latencies() => string.Join(", ", q.Latency.Select(k =>
        {
            var lat = k.Value.OrderBy(l => l).ToList();
            int P(double f) => lat[Math.Min(lat.Count - 1, (int)(f * lat.Count))];
            return $"{k.Key} p50 {P(0.5)}, p99 {P(0.99)}, p99.9 {P(0.999)}, most {lat[^1]} of {lat.Count}";
        }));
        GD.Print($"  {(disturbed ? "stand-in under load" : "paced normally")}: {into.Count} ticks; waits {q.Waits} (worst {q.WaitWorstMs:F1} ms, mean {(q.Waits == 0 ? 0 : q.WaitTotalMs / q.Waits):F1} ms); "
            + $"build latency in ticks: {Latencies()} (leads: {SolidQueue.Lead}, an infra tile's 180); most put back by the cap {q.WorstLate} ticks; "
            + $"put live: {string.Join(", ", q.Applied.Select(a => $"{a.Key} {a.Value.Count} (worst {a.Value.Worst:F2} ms, mean {a.Value.Total / Math.Max(1, a.Value.Count):F2} ms)"))}; "
            + $"edits on their tick {streamer.Edits - edits0} (worst {streamer.EditWorstMs:F2} ms, mean {(streamer.EditTotalMs - editMs0) / Math.Max(1, streamer.Edits - edits0):F2} ms), {streamer.Redone - redone0} chunks rebuilt (worst {streamer.RedoWorstMs:F2} ms a chunk); waited worst for {q.WorstWaitFor} (the routes began on the world's tick {tick0}); the builder thread busy {(streamer.ColumnBuildMs - busy0) / Math.Max(1, _clock.Elapsed.TotalMilliseconds - wall0):P1} of the run; crossings {string.Join(", ", crossed.Select(c => $"{c.Key} {c.Value}"))}; by route: {string.Join("; ", held.Values)}");
        _entered.Add($"{(disturbed ? "under load" : "paced normally")} {streamer.EnteredUnlive - entered0} (put live ahead of their tick as it came near: {q.Hurried})");
        _enteredTicks += streamer.EnteredUnlive - entered0;
        if (disturbed) StopLoad();
        // (Its orbit's painters on the workers done before it goes: one still painting as the engine quits crashes it, T2.4.)
        for (int i = 0; i < 60 * 120 && !_game.Spaceflight.LoadOrbit(); i++) yield return 0;
        _game.QueueFree();
        _game = null;
        yield return 0;
    }

    Print Fingerprint(SurfaceZone zone, string phase)
    {
        var p = new Print { Phase = phase, Solids = new(), Rider = new(), World = new(), Bodies = new(), Creatures = new(), People = new() };
        SurvivalVitals.Model.Vitals vitals = _game.Suit.Vitals;
        p.Rider.Add(("the sleeper's vitals", Bits((float)vitals.Health, (float)vitals.Food, (float)vitals.Stamina, (float)vitals.Oxygen, (float)vitals.BodyTemperature, (float)vitals.Breath)));
        p.World.Add(("the time of day", Bits((float)zone.Sky.TimeOfDay)));
        p.World.Add(("the wind", Bits(zone.Weather.Wind2D.X, zone.Weather.Wind2D.Y)));
        p.Sleeper = $"feet {_game.Survivor.Body.Position}, moving {_game.Survivor.Body.Velocity}, health {vitals.Health:F3}, food {vitals.Food:F3}, stamina {vitals.Stamina:F3}, body {vitals.BodyTemperature:F3} °C, time of day {zone.Sky.TimeOfDay:F5}, wind {zone.Weather.Wind2D}";
        foreach (var s in zone.Streamer.LiveSolids()) p.Solids.Add(s);
        foreach (var s in zone.Infra.LiveSolids()) p.Solids.Add(s);
        var rider = new HashSet<Body> { _game.Survivor.Body };
        if (_game.Survivor.OnBike is { } bike) p.Rider.Add(("the bike", Bits(bike.Position.X, bike.Position.Y, bike.Position.Z, bike.Velocity.X, bike.Velocity.Y, bike.Velocity.Z)));
        if (_game.Survivor.Seated is Vessel v) rider.Add(v.Body);
        foreach (Body b in zone.Physics.Bodies.OrderBy(b => b.Id))
            (rider.Contains(b) ? p.Rider : p.Bodies).Add(($"body {b.Id} {b.Kind}", Bits(b.Position.X, b.Position.Y, b.Position.Z, b.Velocity.X, b.Velocity.Y, b.Velocity.Z)));
        WildlifePatch patch = zone.Wildlife;
        foreach (Creature c in patch.Sim.Creatures.OrderBy(c => c.Id))
            p.Creatures.Add(($"creature {c.Id} {c.Species.CommonName}", Bits(c.Position.X, c.Position.Y, c.Position.Z, c.Velocity.X, c.Velocity.Y, c.Velocity.Z)));
        if (_game.Places != null)
            foreach (Town town in _game.Places.Towns.OrderBy(t => t.Memory.Site.Name, StringComparer.Ordinal))
                for (int i = 0; i < town.People.Count; i++)
                {
                    Town.Person who = town.People[i];
                    p.People.Add(($"person {i} of {town.Memory.Site.Name}", Bits(who.Pos.X, who.Pos.Y, who.Pos.Z, who.Dead ? 1f : 0f, 0f, 0f)));
                }
        return p;
    }

    static ulong Bits(params float[] v)
    {
        ulong h = 1469598103934665603UL;
        foreach (float f in v) h = (h ^ BitConverter.SingleToUInt32Bits(f)) * 1099511628211UL;
        return h;
    }

    /// <summary>The first thing that differs between two ticks' fingerprints, the streamed solids first; and whether it is a streamed solid's (or the sleeper's, whose ground they are) or starts outside them.</summary>
    static (string Line, int Part)? Differs(Print a, Print b, int parts)
    {
        for (int i = 0; i < parts; i++)
        {
            List<(string Key, ulong Hash)> x = Part(a, i), y = Part(b, i);
            if (x.SequenceEqual(y)) continue;
            var xs = x.ToDictionary(e => e.Key, e => e.Hash);
            var ys = y.ToDictionary(e => e.Key, e => e.Hash);
            string first = x.Concat(y).Select(e => e.Key).Distinct().First(k => !xs.TryGetValue(k, out ulong h) || !ys.TryGetValue(k, out ulong g) || h != g);
            string what = !xs.ContainsKey(first) ? "only in the run under load" : !ys.ContainsKey(first) ? "only in the run paced normally" : "differs";
            string line = $"{Parts[i]} first, in the {b.Phase}: {first} {what} ({x.Count} against {y.Count}); {Gate(i, xs.ContainsKey(first) && ys.ContainsKey(first))}";
            return (line, i);
        }
        return null;
    }

    /// <summary>The clock-paced gate a part outside the streamed solids most likely comes from (file:line, test-build 1743a5c1).</summary>
    static string Gate(int part, bool both) => (part, both) switch
    {
        (0, _) => "a streamed solid (T1.11)",
        (1, _) => "the sleeper or their vehicle: a place's blocks standing on the clock, if no solid parted (PoiPlaces.cs:294-300, T4.8)",
        (3, _) => "the world's clock or its weather: the time of day stepped anywhere but on the tick (SurfaceZone.AdvanceSky), or the weather it drives",
        (2, _) => "another body: a sky ship's landing spot searched within a wall-clock budget (SkyTraffic.cs:273-276), or a place's blocks or its things standing on the clock (PoiPlaces.cs:294-300)",
        (4, false) => "creatures arriving on different ticks: the patch baked on a worker, taken when done (WildlifePatch.cs:602 _baking.IsCompleted; :170 LifeReady)",
        (4, true) => "a creature going its own way: its path search under a wall-clock budget a step (WildSim.cs:947 _pathMs, spent by PathTook at :139)",
        (5, false) => "people arriving on different ticks: places standing within a wall-clock budget (PoiPlaces.cs:294-300) or a town's roll (Town.cs:1432)",
        _ => "a person going their own way: a town's path search taken when done (Town.cs:365 search.IsCompleted; PlaceFauna.cs:631)",
    };

    void StartLoad()
    {
        string script = ProjectSettings.GlobalizePath("res://").TrimEnd('/', '\\');
        script = Path.GetFullPath(Path.Combine(script, "..", "..", "tools", "busy-load.ps1"));
        _stopFile = Path.Combine(Path.GetTempPath(), $"tickmatch-stop-{OS.GetProcessId()}");
        File.Delete(_stopFile);
        int pid = OS.CreateProcess("powershell.exe", new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Seconds", "900", "-Threads", "4", "-Affinity", "85", "-Parent", OS.GetProcessId().ToString(), "-StopFile", _stopFile });
        GD.Print($"  (the busy load: {script}, process {pid}, 4 threads on the stand-in's cores, stopping itself at the end of the run)");
    }

    void StopLoad()
    {
        if (_stopFile == null) return;
        File.WriteAllText(_stopFile, "stop");
        _stopFile = null;
    }
}
