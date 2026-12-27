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
/// T1.11 and T2.4, the world on the seed's ticks: one world played twice, the second time on the minimum spec's stand-in (4 cores, workers
/// for 4) under a busy load of its own (tools\busy-load.ps1, not Godot), through a walk, a bike ride, a flight and a fly-in that cross many
/// streaming boundaries, must match tick for tick. Each tick's fingerprint holds every live streamed solid (the ground's chunks, the trees
/// and rocks, the roads' ruins, wrecks and bridges, each with its shapes' hash), the sleeper and their vehicle, every other body, the
/// world's clock and weather, every creature of every patch and every person. All of it is judged, every tick to the end: since T2.4
/// what a world's simulation takes from a worker (wildlife's layout swaps, places standing, towns' rolls, routes and plans, cave searches,
/// sky traffic's landing spots, creatures' path searches, trees falling) comes in on its ticks, so nothing parts. A part is told with its
/// first tick and what parted: the first thing of it that differs, by its first field and both values (a structure by its collision pieces,
/// chunks still to build and door pieces switched off). A world whose routes cross too few boundaries is rolled again, and after three such, the run fails.
/// The waits for builds not done by their tick, the lead's latency and the costs of putting solids live and of digs are reported.
///
/// With --undrawn the second run draws another world (the system's orbit), so the world played is simulated only, and the routes are
/// the walk and a stand by a town; with --hostile every place's people are hostile to the sleeper, so they fight and run (rule 12:
/// whether a world is drawn never changes its simulation).
///
/// With --landing the route is the world's ship coming down in a place as the sleeper walks up to it: that place is looked over by its plan and asked what stands in it
/// while it stands up round the sleeper (so seldom built for the search: LandInYardTest has those), and both runs' ships must come down on the same spot on the same tick (a world whose ship comes down in no place is rolled again). Where a run's workers
/// didn't have that place built by its tick, no tick waited for it: its ship came down later, so there the spot alone is judged, and the ticks on another world.
///
/// With --plant=N the second run's sleeper is nudged on tick N, to show a part told by its field.
///
/// Run: .\tools\test.ps1 -Scene res://tests/TickMatchTest.tscn [-Extra '--undrawn','--hostile','--landing','--plant=60']
/// </summary>
public partial class TickMatchTest : Node
{
    const int WatchdogMinutes = 45;
    const int WalkTicks = 30 * 60, BikeTicks = 10 * 60, FlightTicks = 8 * 60, ArriveTicks = 12 * 60, TownTicks = 15 * 60, LandingTicks = 30 * 60;
    /// <summary>Column boundaries each route must cross, at the least.</summary>
    const int LeastCrossings = 10;
    const int MostWorlds = 3;

    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    string _stopFile;
    /// <summary>The modes (see above); and the person-ticks of the town's stand in the run paced normally: fighting (aiming, firing or engaged), and running (fleeing or at a run).</summary>
    bool _undrawn, _hostile, _landing, _inPlace;
    /// <summary>Where the last run's ship comes down, and the ticks its answer came past its own (<see cref="TickJob{T}.There"/>).</summary>
    (SkyTraffic.LandingSpot? Spot, long Late) _down;
    int _fought, _ran;
    /// <summary>
    /// --plant=N, the test's own proof that a part is told by its field: on tick N of each second run the sleeper's body is nudged
    /// sideways by a millimetre a second, so the runs must part there, told as the sleeper's body's velocity x. -1: none.
    /// </summary>
    int _plant = -1;

    public override void _Ready()
    {
        _undrawn = OS.GetCmdlineUserArgs().Contains("--undrawn");
        _hostile = OS.GetCmdlineUserArgs().Contains("--hostile");
        _landing = OS.GetCmdlineUserArgs().Contains("--landing");
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--plant=")) is { } plant) _plant = int.Parse(plant["--plant=".Length..]);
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

    /// <summary>
    /// One thing fingerprinted: what it is, its hash, and the values hashed with their fields' names (null for a streamed solid's shapes,
    /// told by their hash alone), so a part is told by its first field that differs and both values.
    /// </summary>
    readonly record struct Entry(string Key, ulong Hash, string[] Fields = null, float[] Values = null)
    {
        public static implicit operator Entry((string Key, ulong Hash) e) => new(e.Key, e.Hash);
    }

    static readonly string[] VitalFields = { "health", "food", "stamina", "oxygen", "body temperature", "breath" },
        MotionFields = { "position x", "position y", "position z", "velocity x", "velocity y", "velocity z" },
        PersonPrintFields = { "x", "y", "z", "dead", "-", "-" }, TimeFields = { "time of day" }, WindFields = { "wind x", "wind y" },
        StructureFields = { "collision pieces", "chunks still to build", "door pieces switched off" };

    static Entry Of(string key, string[] fields, params float[] v) => new(key, Bits(v), fields, v);

    /// <summary>One tick's fingerprint, by what it holds, and the lists it was made from (to tell what parted).</summary>
    sealed class Print
    {
        public string Phase;
        /// <summary>A route's tick (not its set-up), and the first interest point's column then.</summary>
        public bool Route;
        public (int, int) Column;
        public List<Entry> Solids, Rider, World, Bodies, Creatures, People;
        /// <summary>The sleeper as it stands, readable (told where the runs part).</summary>
        public string Sleeper;
        /// <summary>Each person's state, <see cref="PersonFields"/> a person in the order of <see cref="People"/> (told where a person parts).</summary>
        public float[] PeopleState;
    }

    /// <summary>What is kept of each person's sim every tick (never their drawn pose), to tell where one parted first and in what (only their feet and life are judged).</summary>
    static readonly string[] PersonFields = { "x", "y", "z", "yaw", "spin", "spot", "step", "path", "wait", "speed", "now", "saved", "aim", "seated", "raised", "down", "look for", "act", "act amount", "fleeing", "sitting", "asleep", "blocked", "stuck for", "yield", "shoved for", "halt", "facing", "scared for", "avoid for", "refuge", "health" };

    static float[] StateOf(Town.Person q) => new[]
    {
        q.Pos.X, q.Pos.Y, q.Pos.Z, q.Yaw, q.Spin, q.Spot, q.Step, q.Path?.Count ?? -1, q.Wait, q.Speed, q.Now, q.Saved, q.Aim, q.Seated, q.Raised, q.Down, q.LookFor,
        (float)q.Act, q.ActAmount, q.Fleeing ? 1f : 0f, q.Sitting ? 1f : 0f, q.Asleep ? 1f : 0f, q.Blocked, q.StuckFor, q.Yield, q.ShovedFor, q.Halt, q.Facing, q.ScaredFor, q.AvoidFor,
        q.Refuge, q.Health.Current,
    };

    /// <summary>
    /// Where a person who parted first parted, looking back over the ticks of both runs: the first tick any of their state differs, and
    /// in what (normal against under load); null if it isn't a person.
    /// </summary>
    static string FirstOfPerson(List<Print> normal, List<Print> other, string key)
    {
        int n = PersonFields.Length;
        for (int t = 0; t < other.Count && t < normal.Count; t++)
        {
            int i = normal[t].People.FindIndex(e => e.Key == key), j = other[t].People.FindIndex(e => e.Key == key);
            if (i < 0 || j < 0) continue;
            var diffs = Enumerable.Range(0, n).Where(f => normal[t].PeopleState[i * n + f] != other[t].PeopleState[j * n + f])
                .Select(f => $"{PersonFields[f]} {normal[t].PeopleState[i * n + f]} against {other[t].PeopleState[j * n + f]}").ToList();
            if (diffs.Count > 0) return $"{key} first differs at tick {t} ({normal[t].Phase}): {string.Join(", ", diffs)}";
        }
        return null;
    }

    static readonly string[] Parts = { "solids", "sleeper and vehicle", "bodies", "world's clock and weather", "creatures", "people" };
    static List<Entry> Part(Print p, int i) => i switch { 0 => p.Solids, 1 => p.Rider, 2 => p.Bodies, 3 => p.World, 4 => p.Creatures, _ => p.People };

    /// <summary>Ticks the sleeper moved with a column round them not live, each play's, and in all.</summary>
    readonly List<string> _entered = new();
    int _enteredTicks;

    static readonly string[] Routes = { "walk", "bike", "flight", "fly-in" }, Undrawn = { "walk", "town" }, Landing = { "landing" };
    string[] Played => _landing ? Landing : _undrawn ? Undrawn : Routes;
    int Worlds => _landing ? 8 : MostWorlds;

    /// <summary>
    /// Each route judged once: on a world where a route crossed too few boundaries, only the routes not yet judged are played again on a
    /// world rolled afresh; a route judged keeps the world it was judged on. A part on any world fails at once. After
    /// <see cref="MostWorlds"/> worlds with a route still unjudged, it fails.
    /// </summary>
    IEnumerable<int> Scenario()
    {
        var pending = new List<string>(Played);
        var judgedOn = new Dictionary<string, string>();
        var worlds = new List<string>();
        _entered.Clear();
        _enteredTicks = 0;
        // (Each world's start wants a town, wary, whose people the town stand is among: nothing is promised near a start.)
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Select(w => _landing ? w : w with { Places = new[] { new PlanetSurface.Skies.PlaceWant("survivor_town") { Mood = PoiGenerator.Gen.Mood.Wary } } }))
        {
            var normal = new List<Print>();
            (_fought, _ran) = (0, 0);
            GD.Print($"-- {world}: paced normally ({string.Join(", ", pending)}) --");
            _inPlace = false;
            foreach (int x in Play(world, disturbed: false, pending, normal, null)) yield return x;
            if (_landing && !_inPlace && worlds.Count + 1 < Worlds) { worlds.Add($"{world}: its ship came down in no place"); continue; }
            var first = _down;
            var disturbed = new List<Print>();
            string failed = null;
            GD.Print(_undrawn ? $"-- {world}: again with another world drawn, this one simulated only --" : $"-- {world}: again on the minimum spec's stand-in, under a busy load --");
            foreach (int x in Play(world, disturbed: !_undrawn, pending, disturbed, normal, f => failed = f, undrawn: _undrawn)) yield return x;
            if (_landing && first.Late + _down.Late > 0)
            {
                Check(first.Spot == _down.Spot, $"a ship whose place wasn't built by its tick comes down on the same spot ({world}: {first.Late} ticks late and {_down.Late}, at {first.Spot?.At} and {_down.Spot?.At})");
                worlds.Add($"{world}: its place built {first.Late} and {_down.Late} ticks late");
                if (worlds.Count < Worlds) continue;
                break;
            }
            if (failed != null || normal.Count != disturbed.Count)
            {
                Fail($"two runs of one seed match tick for tick ({world}): {failed ?? $"{normal.Count} ticks against {disturbed.Count}"}");
                yield break;
            }
            // The boundaries each route crossed: a route that crossed enough is judged here.
            var crossings = normal.Where(t => t.Route).GroupBy(t => t.Phase)
                .ToDictionary(g => g.Key, g => g.Zip(g.Skip(1), (a, b) => a.Column != b.Column ? 1 : 0).Sum());
            // (The town's stand crosses none: it is judged where its people fought and ran.)
            string Count(string r) => r == "landing" ? _inPlace ? "its ship came down in a place" : "its ship came down in no place" : r == "town" ? $"town {_fought} person-ticks fighting, {_ran} running" : $"{r} {crossings.GetValueOrDefault(r)} boundaries";
            string counts = string.Join(", ", pending.Select(Count));
            worlds.Add($"{world}: {counts}");
            foreach (string r in pending.Where(r => r == "landing" ? _inPlace : r == "town" ? _fought > 0 && _ran > 0 : crossings.GetValueOrDefault(r) >= LeastCrossings).ToList())
            {
                judgedOn[r] = $"{world} ({Count(r)})";
                pending.Remove(r);
            }
            if (pending.Count == 0) break;
            GD.Print($"  routes still to judge after {worlds.Count} of {Worlds} worlds: {string.Join(", ", pending)} (under {LeastCrossings} column boundaries, or nobody fought and ran: {counts}); a world rolled afresh plays them");
            if (worlds.Count < Worlds) continue;
            Fail($"two runs of one seed match tick for tick: after {Worlds} worlds {string.Join(", ", pending)} couldn't be judged ({string.Join(" | ", worlds)})");
            yield break;
        }
        Check(_enteredTicks == 0, $"nothing the sleeper walks, rides or flies enters a column before its collision is live, at any speed: ticks one round them wasn't live as they moved: {string.Join(", ", _entered)}");
        Check(pending.Count == 0,
            $"two runs of one seed match tick for tick (every live terrain, tree, infra and place collider and its shapes' hash, every structure's collision built so far, the sleeper, their vehicle, every body, the clock and weather, every creature (a place's, a cave's and an underground's too) and every person, every tick) through {(_undrawn ? "a walk and a stand by a town" : "a walk, a bike ride, a flight and a fly-in")}{(_hostile ? ", every place hostile" : "")}, one paced normally and one {(_undrawn ? "with another world drawn, this one simulated only" : "on the stand-in under load")} (judged: {string.Join("; ", Played.Select(r => $"{r} on {judgedOn[r]}"))}; {TickJobs.Report})");
    }

    /// <summary>
    /// One play of a world: set up, then the three routes, a fingerprint every tick. Against <paramref name="against"/> (the run paced
    /// normally), it stops at the first tick that differs and tells it.
    /// </summary>
    IEnumerable<int> Play(WorldChoice world, bool disturbed, ICollection<string> routes, List<Print> into, List<Print> against, Action<string> failed = null, bool undrawn = false)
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
        if (_hostile)
        {
            // SETUP SHORTCUT (printed): every place's people hostile to the sleeper (a start world's are never rolled so near it).
            foreach (PlanetSurface.Poi.PoiSite s in zone.Planet.Pois) if (s.Instance != null) s.Instance.Mood = PoiGenerator.Gen.Mood.Hostile;
            foreach (Town t in _game.Zone.Places.Towns) t.Memory.Mood = PoiGenerator.Gen.Mood.Hostile;
            GD.Print("  (setup: every place's people hostile to the sleeper)");
        }
        if (undrawn)
        {
            _game.Draw(_game.Worlds.SystemOf(zone).Orbits[0]);
            GD.Print($"  (the world drawn: {_game.Drawn.Name}; {zone.Name} simulated only)");
        }
        TerrainStreamer streamer = zone.Streamer;
        streamer.Arrivals.ResetStats();
        long tick0 = streamer.Arrivals.Tick;
        int entered0 = streamer.EnteredUnlive;
        double busy0 = streamer.ColumnBuildMs, wall0 = _clock.Elapsed.TotalMilliseconds;
        int redone0 = streamer.Redone, edits0 = streamer.Edits;
        double editMs0 = streamer.EditTotalMs;
        bool stop = false;
        bool routing = false;
        string phase = "walk";
        var lastColumn = streamer.SolidsFocus;
        var crossed = new Dictionary<string, int>();
        var held = new Dictionary<string, string>();

        // Each tick: the fingerprint taken, the boundaries counted, and set against the normal run's. A route's set-up runs to its end;
        // the route itself for its ticks.
        IEnumerable<int> Recorded(string name, IEnumerable<int> setUp, IEnumerable<int> route, int ticks)
        {
            if (stop || !routes.Contains(name)) yield break; // parted already, or judged on a world before: not played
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
            if (against != null && tick == _plant)
            {
                _game.Survivor.Body.Velocity.X += 0.001f;
                GD.Print($"  (planted: the sleeper's body nudged sideways on tick {tick}, this run only)");
            }
            Print p = Fingerprint(zone, phase);
            (p.Route, p.Column) = (routing, streamer.SolidsFocus);
            into.Add(p);
            if (routing && phase == "town" && against == null)
                foreach (Town t in _game.Zone.Places.Towns)
                    foreach (Town.Person q in t.People)
                    {
                        if (q.Aim >= 0f || q.Pending > 0 || q.Engaged) _fought++;
                        if (q.Fleeing || q.Now > 2.5f) _ran++;
                    }
            if (streamer.SolidsFocus != lastColumn) crossed[phase] = crossed.GetValueOrDefault(phase) + 1;
            lastColumn = streamer.SolidsFocus;
            if (against == null || stop) return;
            if (tick >= against.Count) { failed?.Invoke("the normal run had ended"); stop = true; return; }
            if (Differs(against[tick], p) is not { } line) return;
            // (A person first: where any of their state parted, looking back.)
            string person = p.People.Zip(against[tick].People).Where(e => e.First.Key != e.Second.Key || e.First.Hash != e.Second.Hash).Select(e => FirstOfPerson(against, into, e.First.Key)).FirstOrDefault(s => s != null);
            failed?.Invoke($"parted at tick {tick}: {line}{(person != null ? $"; {person}" : "")}");
            stop = true;
        }

        // The routes go straight on whatever lies ahead (a lava world's walk east ended in the lava, and nobody was left to get on a bike).
        Harness.Spare(_game, "a walk, a ride and a flight gone blind, twice over: whether the two match, not whether a body lives");
        Vector3 start = _game.Survivor.WorldFeet;
        if (_landing)
        {
            // SETUP SHORTCUT (printed): the sleeper set down just outside the place the world's ship is coming in to, which stands up round them as its search asks for it.
            SkyTraffic sky = zone.Traffic;
            for (int i = 0; i < 600 && sky.Home == null && !sky.Rolled; i++) yield return 0;
            if (sky.Home is { } home)
            {
                Vector3 by = zone.Planet.NearestCopy(new Vector3((float)home.Center.X + (home.Stamp.MaxX - home.Stamp.MinX) * 0.5f + 25f, 0f, (float)home.Center.Z), start);
                _game.Survivor.PlaceOutside(zone.Grounds.NaturalAt(by.X, by.Z).ToNumerics() + System.Numerics.Vector3.UnitY * 0.2f);
                GD.Print($"  (setup: the sleeper set down by {home.Name}, 25 m off its ground, on the world's tick {zone.Tick})");
            }
            // (Not judged tick by tick until it is nearly down: the first tick judged has it, and the world's clock, where that way in took them.)
            for (int i = 0; i < 60 * 60 * 8 && (sky.Ship == null ? !sky.Rolled : sky.Ship.Phase is not (SkyPhase.Descending or SkyPhase.Landed)); i++) yield return 0;
            _inPlace = sky.Ship is { Down.InPlace: true };
            _down = (sky.Ship?.Down, sky.PlacesBuilt.Sum(p => Math.Max(0, p.Late)));
            GD.Print($"  (its searches asked {sky.PlacesAsked} place(s) what stands in them, {sky.PlacesBuilt.Count} of them not built yet{string.Concat(sky.PlacesBuilt.Select(p => $"; {p.Site.Name}, {(p.Site.Whole?.Parts.Sum(o => o.Filled) ?? p.Site.Filled)} cells, {p.Ms:F0} ms on its worker of the at least {PoiPlaces.LeadOf(p.Site.Whole?.Parts.Sum(o => o.Filled) ?? p.Site.Filled) * 1000 / 60} ms it is given, its answer {p.Late} ticks late"))})");
            GD.Print($"  (its ship {(sky.Ship is { } s ? $"comes down {(s.Down.InPlace ? $"in {s.Bound?.Name}" : $"by {s.Bound?.Name}, in no place")} at {s.Spot}, {s.Phase} on the world's tick {zone.Tick}" : $": none, {sky.Missing ?? "by its roll"}")})");
        }
        IEnumerable<int> Down()
        {
            for (int i = 0; i < LandingTicks; i++) yield return 0;
        }
        foreach (int x in Recorded("landing", Array.Empty<int>(), Down(), LandingTicks)) yield return x;

        // The walk: out of the bunker, then east, digging and hopping through what stands in the way.
        IEnumerable<int> Out()
        {
            if (_game.Bunker is { } b && b.Below(_game.Survivor.WorldFeet, zone)) foreach (int x in _drive.ClimbOut(b)) yield return x;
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

        // The town (--undrawn): the sleeper among the people of the nearest place with townsfolk who carry weapons, stood there while
        // they deal with them.
        double health = _game.Suit.Sim.Data.Vitals.Health.Max;
        IEnumerable<int> ByTown()
        {
            // SETUP SHORTCUT (printed): the sleeper set down at the first of a place's activity spots, among its people, the nearest
            // four with townsfolk tried in turn till one has both a grown-up with a weapon (who stands and fights) and someone without
            // (who runs); the place told where the sleeper stands, as a shot fired there would (behind a wall or a shut gate, nobody
            // saw them, nobody fought and nobody ran); kept alive from here to the end of the stand (a sleeper killed isn't a sample).
            Vector3 feet = _game.Survivor.WorldFeet;
            foreach (PlanetSurface.Poi.PoiSite site in zone.Planet.Pois.Where(s => s.Layout != null && s.Instance?.Townsfolk?.Spots.Count > 0).OrderBy(s => _game.Zone.Places.DistanceTo(s, feet)).Take(4))
            {
                var cell = site.Instance.Townsfolk.Spots[0].Cell;
                Vector3 at = zone.Planet.NearestCopy(new Vector3(site.Origin.X + cell.X + 0.5f, site.Origin.Y + cell.Y, site.Origin.Z + cell.Z + 0.5f), feet);
                _game.Survivor.PlaceOutside((at + Vector3.Up * 0.2f).ToNumerics());
                for (int i = 0; i < 60 * 30 && _game.Zone.Places.PlaceOf(site)?.Memory.Town is not { People: [{ Looks: not null }, ..] }; i++)
                {
                    _game.Suit.Vitals.Health = health;
                    yield return 0;
                }
                Town town = _game.Zone.Places.PlaceOf(site)?.Memory.Town;
                var people = town?.People.Where(q => !q.Dead && q.Looks != null).ToList() ?? new List<Town.Person>();
                int armed = people.Count(q => q.Figure.Stage == LifeStage.Adult && Weapons.Armed(q.Figure.Prop)), others = people.Count - armed;
                bool fit = armed > 0 && others > 0;
                GD.Print($"  (setup: the sleeper set down among {site.Name}'s people, {site.Instance.Mood}, {armed} grown-ups armed and {others} not{(fit ? ", told where the sleeper stands, and the sleeper kept alive" : ": the next place")})");
                if (!fit) continue;
                town.Provoked(_game.Survivor.WorldFeet);
                yield break;
            }
            if (against == null) Fail($"SET-UP MISS, none of the nearest four places with townsfolk on {zone.Name} has both a grown-up with a weapon and someone without: no town fight to judge");
        }
        IEnumerable<int> Stand()
        {
            for (int i = 0; i < TownTicks; i++)
            {
                _game.Suit.Vitals.Health = health;
                yield return 0;
            }
        }
        foreach (int x in Recorded("town", ByTown(), Stand(), TownTicks)) yield return x;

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
            // Staged clear of the places, as a player walks clear to take off: set down first at a flat spot 120 m from any.
            bool NearPlace(Vector3 p) => zone.Planet.Pois.Any(site => site.Instance != null && _game.Zone.Places.DistanceTo(site, p) < 120f);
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
        GD.Print($"  structures' collision built: {zone.ShapesWorstTickMs:F2} ms a tick at most ({zone.ShapesWorstChunksMs:F2} ms without a compound put in, {SurfaceZone.ShapesPerTick} chunks a tick); the sleeper's light late for creatures {zone.Light.Late} times, the most {zone.Light.WorstLate} ticks behind (a late one is seen by later than in the other run)");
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
        double health = vitals.WouldBeHealth, food = vitals.Food - vitals.SparedFood; // (spared, their own figures stand still: what it would have come to is matched)
        p.Rider.Add(Of("the sleeper's vitals", VitalFields, (float)health, (float)food, (float)vitals.Stamina, (float)vitals.Oxygen, (float)vitals.BodyTemperature, (float)vitals.Breath));
        p.World.Add(Of("the time of day", TimeFields, (float)zone.Sky.TimeOfDay));
        p.World.Add(Of("the wind", WindFields, zone.Weather.Wind2D.X, zone.Weather.Wind2D.Y));
        p.Sleeper = $"feet {_game.Survivor.Body.Position}, moving {_game.Survivor.Body.Velocity}, health {health:F3}, food {food:F3}, stamina {vitals.Stamina:F3}, body {vitals.BodyTemperature:F3} °C, time of day {zone.Sky.TimeOfDay:F5}, wind {zone.Weather.Wind2D}";
        foreach (var s in zone.Streamer.LiveSolids()) p.Solids.Add(s);
        foreach (var s in zone.Infra.LiveSolids()) p.Solids.Add(s);
        foreach (PlanetSurface.Poi.PoiSite site in zone.Planet.Pois)
            if (zone.Places.PlaceOf(site) is { } place) foreach (var s in place.LiveSolids()) p.Solids.Add(s);
        foreach (Vessel s in zone.Vessels.OrderBy(x => x.Body.Id))
            p.Solids.Add(Of($"structure {s.Body.Id} {s.Structure.Name}", StructureFields, s.HullShapes?.ShapeCount ?? -1, s.PendingShapes, s.HullShapes?.DoorShapesOff ?? -1));
        var rider = new HashSet<Body> { _game.Survivor.Body };
        if (_game.Survivor.OnBike is { } bike) p.Rider.Add(Of("the bike", MotionFields, bike.Position.X, bike.Position.Y, bike.Position.Z, bike.Velocity.X, bike.Velocity.Y, bike.Velocity.Z));
        if (_game.Survivor.Seated is Vessel v) rider.Add(v.Body);
        foreach (Body b in zone.Physics.Bodies.OrderBy(b => b.Id))
            (rider.Contains(b) ? p.Rider : p.Bodies).Add(Of($"body {b.Id} {b.Kind}", MotionFields, b.Position.X, b.Position.Y, b.Position.Z, b.Velocity.X, b.Velocity.Y, b.Velocity.Z));
        foreach (LifePatch patch in zone.Wildlife.Patches)
            foreach (Creature c in patch.Sim.Creatures.OrderBy(c => c.Id))
                p.Creatures.Add(Of($"creature {c.Id} {c.Species.CommonName} of the patch at {patch.Origin}", MotionFields, c.Position.X, c.Position.Y, c.Position.Z, c.Velocity.X, c.Velocity.Y, c.Velocity.Z));
        // (A place's, a cave's and an underground's own sims: each site by what holds it and where it stands, never its node's name, which the engine numbers.)
        foreach (var (site, at) in zone.Wildlife.Sites.Select(s => (s, $"{s.GetParent()?.GetType().Name ?? "lone"} site at {s.GlobalPosition}")).OrderBy(s => s.Item2, StringComparer.Ordinal))
            foreach (Creature c in site.Sim.Creatures.OrderBy(c => c.Id))
                p.Creatures.Add(Of($"creature {c.Id} {c.Species.CommonName} of the {at}", MotionFields, c.Position.X, c.Position.Y, c.Position.Z, c.Velocity.X, c.Velocity.Y, c.Velocity.Z));
        var state = new List<float>();
        foreach (Town town in zone.Places.Towns.OrderBy(t => t.Memory.Site.Name, StringComparer.Ordinal))
            for (int i = 0; i < town.People.Count; i++)
            {
                Town.Person who = town.People[i];
                p.People.Add(Of($"person {i} of {town.Memory.Site.Name}", PersonPrintFields, who.Pos.X, who.Pos.Y, who.Pos.Z, who.Dead ? 1f : 0f, 0f, 0f));
                state.AddRange(StateOf(who));
            }
        p.PeopleState = state.ToArray();
        return p;
    }

    static ulong Bits(params float[] v)
    {
        ulong h = 1469598103934665603UL;
        foreach (float f in v) h = (h ^ BitConverter.SingleToUInt32Bits(f)) * 1099511628211UL;
        return h;
    }

    /// <summary>The first thing that differs between two ticks' fingerprints, the streamed solids first, told with what owns it.</summary>
    static string Differs(Print a, Print b)
    {
        string told = null;
        var also = new List<string>();
        for (int i = 0; i < Parts.Length; i++)
        {
            List<Entry> x = Part(a, i), y = Part(b, i);
            if (x.Select(e => (e.Key, e.Hash)).SequenceEqual(y.Select(e => (e.Key, e.Hash)))) continue;
            var xs = x.ToDictionary(e => e.Key);
            var ys = y.ToDictionary(e => e.Key);
            var keys = x.Concat(y).Select(e => e.Key).Distinct().Where(k => !xs.TryGetValue(k, out Entry h) || !ys.TryGetValue(k, out Entry g) || h.Hash != g.Hash).ToList();
            string What(string k) => !xs.ContainsKey(k) ? $"{k} only in the run under load" : !ys.ContainsKey(k) ? $"{k} only in the run paced normally" : $"{k} differs{Fields(xs[k], ys[k])}";
            string counts = x.Count == y.Count ? "" : $" ({x.Count} of them paced normally against {y.Count} under load)";
            if (told != null) { also.Add($"{Parts[i]}: {string.Join(", ", keys.Take(6).Select(What))}{counts}"); continue; }
            told = $"{Parts[i]} first, in the {b.Phase}: {What(keys[0])}{counts}{(keys.Count > 1 ? $" (and {string.Join(", ", keys.Skip(1).Take(6).Select(What))})" : "")}";
        }
        return told == null ? null : $"{told}{(also.Count > 0 ? $"; on the same tick also {string.Join("; ", also)}" : "")}; the sleeper then: {b.Sleeper}";
    }

    /// <summary>
    /// The fields of one thing that differ, the first first, each paced normally against under load to the last bit (a float written
    /// round-trip); empty where only its hash was kept.
    /// </summary>
    static string Fields(Entry normal, Entry load)
    {
        if (normal.Values == null || load.Values == null || normal.Values.Length != load.Values.Length) return "";
        var diffs = Enumerable.Range(0, normal.Values.Length).Where(f => BitConverter.SingleToUInt32Bits(normal.Values[f]) != BitConverter.SingleToUInt32Bits(load.Values[f]))
            .Select(f => $"{normal.Fields[f]} {normal.Values[f]:R} against {load.Values[f]:R}").ToList();
        return diffs.Count == 0 ? "" : $": its {diffs[0]}{(diffs.Count > 1 ? $" (then {string.Join(", ", diffs.Skip(1))})" : "")}";
    }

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
