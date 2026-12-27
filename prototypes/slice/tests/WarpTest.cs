using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface;
using PlanetSurface.Skies;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// In-system warp, round trips, headless, by the game's own controls: the Skiff is built, a warp drive fitted (and lift
/// for its weight), flown up to orbit and given warp cells; then, on a fresh system: warp to another
/// world, down through its crossing and set down on it (a world no zone was made for before), back up, warp to a moon (a
/// short-range warp if it is that world's own), down and set down, up, a warp to a gas giant stopping at its high orbit, one to
/// the star stopping at its high orbit, and a warp home, down and set down. Each set-down is the harness's (<see
/// cref="Harness.SetDown"/>): the landing itself is LandingTest's. Every arrival is checked at the right body and orbit edge, clear of every body and wreck, facing it, at
/// rest, fuel spent as routed, the sleeper aboard; nothing of the zone left (its light, sky, sound, gravity, globes, input)
/// shows after; nothing lost in the ledger. Frame times through every warp are printed and held to the budget. That is one
/// round trip, WarpTest.tscn. The level scenes fly several round trips of some of the legs (<see cref="Legs"/>): after the last
/// the nodes, objects, physics bodies, drawn instances and memory are back at the one before's level. WarpLevelTest.tscn flies
/// three to another world and home; WarpLevelFarTest.tscn two to the moon, the giant, the star and home.
///
/// Setting up is the one shortcut, printed when it happens: the Skiff's parts and its drive are handed over, the tech tree
/// opened, the warp cells given. Fresh system every run (WarpTest.tscn rolls its kind again till the system has a far moon: before the
/// trip, two askers for that moon's world while it is being made get the one making, T2.4).
///
/// Windowed, at 60 fps, the first warp is also watched from the pilot's seat, the hull pointed where it goes as every warp winds
/// up: the streaks must pour out of the point ahead of the nose, looking ahead and looking aside (<see cref="SeatStreaks"/>).
///
/// A warp winds up pointed at where it goes, a T1 held still and a T2 in half the time flown on; lose either and it stops, nothing
/// burnt (owner, 21 Dec; <see cref="WindUp"/>). The warp drive has no reach of its own: the cells alone limit a jump.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/WarpTest.tscn
/// Windowed with shots: godot-q.ps1 ... res://tests/WarpTest.tscn -- --shots=&lt;folder&gt; [--minspec=1] [--loops=N]
/// --split=1: every stage of every warp split by engine stage and by system (<see cref="FrameSplit"/>, <see cref="SystemSplit"/>).
/// </summary>
public partial class WarpTest : Node
{
    /// <summary>Round trips flown (WarpTest.tscn: one; the level scenes: several, the levels held from one to the next); --loops=N
    /// for any other number.</summary>
    [Export] public int Loops = 1;

    /// <summary>
    /// The steps of the trip, in order, set in each scene: "refusals", "calloff" and "made" once before the round trips, then each round
    /// trip's legs: "world" (another world, landed), "moon" (landed), "giant" (its high orbit), "star" (its high orbit) and
    /// "home" (landed, always last). WarpTest.tscn flies them all; WarpLevelTest.tscn world and home; WarpLevelFarTest.tscn
    /// the moon, giant, star and home.
    /// </summary>
    [Export] public string[] Legs = { "refusals", "calloff", "table", "windup", "world", "moon", "giant", "star", "home", "made" };

    const int WatchdogMinutes = 14;
    Game.Game _game;
    Driver _drive;
    Pilot _pilot;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Vessel _ship;
    string _shots;
    readonly Dictionary<string, string> _args = new();
    readonly List<double> _cpu = new(), _wall = new();
    readonly Dictionary<string, List<double>> _byStage = new();
    readonly Dictionary<Orbiter, Vector2> _sites = new(); // each world's landing site, map metres
    double _worstCpu;
    string _worstAt = "";

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            string[] kv = a.TrimStart('-').Split('=', 2);
            _args[kv[0]] = kv.Length > 1 ? kv[1] : "1";
        }
        _shots = _args.GetValueOrDefault("shots") ?? GalHack.Testing.Checks.FailShots; // (a window run's pictures go with its failures' when no --shots is given)
        if (_args.TryGetValue("legs", out string legs)) Legs = legs.Split(','); // --legs=refusals,table: those steps alone
        MinSpec.Apply(_args);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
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
        if (!_timed) FrameTimes(); // a run cut short still says what its frames took
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    Spaceflight Flight => _game.Spaceflight;
    WorldManager Worlds => _game.Worlds;
    StarSystem Model => _game.Surface.Planet.StarSystem;

    IEnumerable<int> Scenario()
    {
        // The legs need a far moon (made) and a gas giant of their system; no start is made to have them, so the run asks for a start that does.
        WorldChoice world = Legs.Contains("made") || Legs.Contains("giant") ? Rolled(Legs.Contains("made"), Legs.Contains("giant")) : WorldChoice.Tested;
        if (world == null) yield break; // (the set-up miss, failed by name)
        _game = new Game.Game
        {
            Interactive = false, SkipIntro = true, World = world,
            SettingsPath = _args.ContainsKey("minspec") ? "res://tests/minspec.cfg" : null,
            LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "warp-test-zones"),
        };
        AddChild(_game);
        _drive = new Driver(_game);
        _pilot = _drive.Pilot;
        foreach (int x in _drive.UntilPlaying()) yield return x;
        if (Windowed) Engine.MaxFps = 60; // the owner's 60 Hz screen: every frame kept is one he sees
        GD.Print($"world: {_game.World}");

        Fuel();
        var (planet, moon, giant) = Targets();
        if (planet == null) yield break;
        foreach (int x in _pilot.BuildSkiff(s => _ship = s)) yield return x;
        AirCells.Give(_game, 16);
        if (_ship == null) { Fail("the Skiff was not built"); yield break; }
        FitDrive(_ship, Lift(Model.Home, planet, moon));
        // Fuelled for the whole trip: generator fuel for hours of full thrust, the capacitor full, warp cells for every warp.
        var fuel = _ship.Power.Rules.Fuels[^1];
        _ship.Storage.Add(fuel.Id, 200);
        _ship.Power.ChargeMJ = _ship.Power.CapacityMJ;
        _ship.Storage.Add("warp-cell", 60);
        GD.Print($"  (setup: in the Skiff's hold 200 {fuel.Id} and 60 warp cells, its capacitor full: {Fuelled()})");
        foreach (int x in _drive.Harness.Board(_ship)) yield return x;
        if (_game.Survivor.Seated != _ship) { Fail("not at the Skiff's controls"); yield break; }
        foreach (int x in TakeOff("the start world")) yield return x;
        if (!_game.InOrbit) yield break;
        if (Windowed) foreach (int x in SkyAway("home-orbit-fresh-facing-away", v => _freshSky = v)) yield return x;
        // The same flight with no warp, as a baseline: a few seconds in orbit.
        var idle = new FrameProbe(this);
        for (int i = 0; i < 300; i++) { yield return 0; Frame(idle, "in orbit, no warp, Baseline"); }
        idle.Remove();
        _cpu.Clear();
        _wall.Clear();
        if (Legs.Contains("refusals")) Refusals();
        if (Legs.Contains("calloff"))
            foreach (int x in CallOff(planet, moon, giant)) yield return x;
        if (Legs.Contains("table") && _ok)
            foreach (int x in Table(planet)) yield return x;
        if (Legs.Contains("windup") && _ok)
            foreach (int x in WindUp()) yield return x;

        var levels = new List<(string When, Level At)>();
        int loops = _args.TryGetValue("loops", out string given) ? int.Parse(given) : Loops;
        if (!Legs.Any(l => l is "world" or "moon" or "giant" or "star" or "home")) loops = 0; // no trip asked for
        for (int loop = 1; loop <= loops; loop++)
        {
            _loop = loop;
            GD.Print($"== round trip {loop} ==");
            foreach (string leg in Legs)
            {
                (Orbiter body, bool land, string what) = leg switch
                {
                    "world" => (planet, true, "another world"),
                    "moon" => (moon, true, "a moon"),
                    "giant" => (giant, false, "a gas giant"),
                    "star" => (Model.Star, false, "the star"),
                    "home" => (Model.Home, true, "home"),
                    _ => (null, false, null),
                };
                if (what == null) continue; // (a step before the round trips)
                if (body == null) { if (loop == 1) new Wanted($"{what} in the system to warp to").Lacked(_game.World.ToString()); continue; }
                foreach (int x in Leg(body, land, $"{loop}: {what}")) yield return x;
                if (!_ok) yield break;
            }
            foreach (int x in _drive.Wait(300)) yield return x;
            foreach (int x in Settle()) yield return x;
            levels.Add(($"landed home after round trip {loop}", Measure()));
            GD.Print($"  level {loop}: {levels[^1].At}");
            Holdings(loop);
            static double Mb(Performance.Monitor m) => Performance.GetMonitor(m) / 1048576.0;
            GD.Print($"  (memory {loop}: static {Mb(Performance.Monitor.MemoryStatic):F0} MB ({_staticAtOnce:F0} the moment the collection ended); video {Mb(Performance.Monitor.RenderVideoMemUsed):F0} MB, textures {Mb(Performance.Monitor.RenderTextureMemUsed):F0} MB, buffers {Mb(Performance.Monitor.RenderBufferMemUsed):F0} MB, {Performance.GetMonitor(Performance.Monitor.ObjectResourceCount)} resources; the physics server: {Performance.GetMonitor(Performance.Monitor.Physics3DActiveObjects)} active bodies, {Performance.GetMonitor(Performance.Monitor.Physics3DCollisionPairs)} pairs, {Performance.GetMonitor(Performance.Monitor.Physics3DIslandCount)} islands)");
            if (loop < loops)
            {
                foreach (int x in TakeOff("home")) yield return x;
                if (!_game.InOrbit) yield break;
            }
        }
        if (levels.Count >= 2) Steady(levels[^2].At, levels[^1].At);
        if (Legs.Contains("made") && _ok)
        {
            foreach (int x in TakeOff("home")) yield return x;
            if (_game.InOrbit) foreach (int x in MadeOnce()) yield return x;
        }
        FrameTimes();
    }

    /// <summary>Steady from the second loop on: the first makes every zone.</summary>
    void Steady(Level a, Level b)
    {
        Check(Within(b.Nodes, a.Nodes, 0.02, 40) && Within(b.Objects, a.Objects, 0.02, 200) && Within(b.Resources, a.Resources, 0.03, 60),
            $"nodes, objects and resources hold their level from one loop to the next: {b.Nodes} nodes (was {a.Nodes}), {b.Objects} objects ({a.Objects}), {b.Resources} resources ({a.Resources})");
        Check(Within(b.Bodies, a.Bodies, 0.0, 2) && Within(b.Colliders, a.Colliders, 0.02, 20), $"physics back at level: {b.Bodies} bodies in the zones' worlds (was {a.Bodies}), {b.Colliders} colliders in the tree ({a.Colliders})");
        Check(Within(b.Drawn, a.Drawn, 0.05, 60), $"drawn instances back at level: {b.Drawn} (was {a.Drawn})");
        Check(b.ManagedMb < a.ManagedMb * 1.15 + 40 && b.StaticMb < a.StaticMb * 1.10 + 64,
            $"memory back at level: managed {b.ManagedMb:F0} MB (was {a.ManagedMb:F0}), engine {b.StaticMb:F0} MB (was {a.StaticMb:F0})");
        Check(b.Zones == a.Zones, $"no zone made twice: {b.Zones} zones after both loops");
        long ShapesAfter(int back) => _held.Count >= back ? _held[^back].GetValueOrDefault("TerrainStreamer._solidShapes") : -1;
        Check(_held.Count >= 2 && Within(ShapesAfter(1), ShapesAfter(2), 0.02, 4), $"the ground's shared physics shapes hold their level: {ShapesAfter(1)} shapes held by every world's near columns (was {ShapesAfter(2)})");
        Check(Flight.Jumps.TrueForAll(x => x.Running || x.From == null && x.Arrived?.Zone == null && x.To.Zone == null),
            $"no finished jump holds a zone, only their names ({Flight.Jumps.Count} jumps; the last from {Flight.Jumps[^1].FromName} to {Flight.Jumps[^1].ArrivedIn})");
    }

    bool _ok = true;
    double _freshSky = -1;
    int _loop;

    /// <summary>No growth from one loop to the next (streaming makes what is loaded come and go, so less is fine).</summary>
    static bool Within(double now, double was, double share, double slack) => now - was <= Math.Max(was * share, slack);

    // ---- The system and the drive ---------------------------------------------------------------------------------

    /// <summary>Warp fuel comes from pentaxite, refined in a constructor; the drive burns a cell an AU.</summary>
    void Fuel()
    {
        var items = _game.Zone.Data.Items;
        var cell = items.Item("warp-cell");
        var ore = items.Item("pentaxite");
        Check(cell.Recipe != null && cell.Recipe.Inputs.Any(i => i.Item == ore) && cell.Recipe.Tier <= 1 && ore.DepositKind == "WarpFuel",
            $"warp cells are made from pentaxite in a constructor ({cell.Recipe?.Count} from {string.Join(", ", cell.Recipe?.Inputs.Select(i => $"{i.Count} {i.Item.Id}") ?? Array.Empty<string>())}, tier {cell.Recipe?.Tier}), and pentaxite is mined from warp fuel deposits");
        var drive = _game.Zone.Data.Power.Drives[Spaceflight.WarpDrive];
        Check(drive.Item == cell.Id && Math.Abs(drive.Per - 1) < 1e-9 && Math.Abs(drive.Spool - 10) < 1e-9, $"the warp drive burns {drive.Per} {drive.Item} a {drive.Unit} after a {drive.Spool:F0} s spool");
    }

    /// <summary>Another world with ground (light enough for the Skiff), a moon to go on to, and a gas giant, from the system's model.</summary>
    (Orbiter Planet, Orbiter Moon, Orbiter Giant) Targets()
    {
        StarSystem m = Model;
        double days = _game.Surface.Sky.Days;
        bool Light(Orbiter b) => b.Spec != null && !b.Spec.HighGravity && b.Spec.GravityScale <= 1.01;
        bool Start(Orbiter b) => b == m.Home || b.Parent == m.Home || m.Neighbour != null && (b == m.Neighbour || b.Parent == m.Neighbour);
        double Far(Orbiter b) => (m.Position(b, days) - m.Position(m.Home, days)).Length;
        Orbiter planet = m.Bodies.Where(b => b.Kind == OrbiterKind.Planet && !Start(b) && Light(b)).OrderBy(Far).FirstOrDefault()
            ?? m.Bodies.Where(b => b.Kind == OrbiterKind.Moon && !Start(b) && Light(b)).OrderBy(Far).FirstOrDefault();
        if (planet == null)
        {
            GD.Print("  (this system has no other world light enough for the Skiff to land on and lift off: nothing to warp to; rerun for another)");
            Fail("no other world to land on in this system");
            return (null, null, null);
        }
        Orbiter moon = m.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b.Parent == planet && Light(b)).OrderBy(b => b.Orbit).FirstOrDefault()
            ?? m.Bodies.Where(b => b.Kind == OrbiterKind.Moon && !Start(b) && b != planet && Light(b)).OrderBy(Far).FirstOrDefault();
        Orbiter giant = m.Bodies.Where(b => b.Kind == OrbiterKind.GasGiant && b != m.Neighbour).OrderBy(Far).FirstOrDefault() ?? m.Neighbour;
        string Say(Orbiter b) => b == null ? "none" : $"{Charts.Tidy(b.Name)} ({b.Kind}{(b.Spec != null ? $", {b.Spec.WidthMeters / 1000:F0} km, {(b.Spec.Airless ? "airless" : "air")}, {b.Spec.GravityScale:F1} g" : "")}, {Far(b) / StarSystem.AuMetres:F2} AU out{(b.Parent != m.Star ? $", round {Charts.Tidy(b.Parent.Name)}" : "")})";
        GD.Print($"  the trip: {Say(planet)}, then {Say(moon)}, then {Say(giant)}, then home");
        return (planet, moon, giant);
    }

    static float Lift(params Orbiter[] bodies) => 9.81f * (float)bodies.Where(b => b?.Spec != null).Select(b => (double)b.Spec.GravityScale).DefaultIfEmpty(1.0).Max();

    /// <summary>The setup shortcut: a warp drive on the Skiff's back, and lift jets beside it till it climbs off the heaviest world of the trip.</summary>
    /// <summary>
    /// A holo-table set on the Skiff's back, in orbit: it shows the sky's system; a world picked on it is the map's target, marked on
    /// the visor; its jump key (what E on its pedestal does, LivingTest walks it) won't start a warp with the hull turned away, spools
    /// the Skiff's drive once it is pointed and calls it off, then warps it, never turning it as it winds up; and warps it home again.
    /// </summary>
    IEnumerable<int> Table(Orbiter target)
    {
        GD.Print("-- the holo-table, in orbit --");
        Structure s = _ship.Structure;
        var (lo, hi) = Bounds(s);
        Block made = Building.Make(s, _game.Zone.Data.Catalogue.Type("holo-table"));
        Int3? at = null;
        for (int y = hi.Y + 1; y >= lo.Y && at == null; y--)
            for (int z = lo.Z - 1; z <= hi.Z && at == null; z++)
                for (int x = lo.X - 1; x <= hi.X && at == null; x++)
                    if (Building.Place(s, new Int3(x, y, z), made, Claim.None) == PlaceError.None) at = new Int3(x, y, z);
        _ship.ApplyEdits();
        foreach (int x in _drive.Wait(10)) yield return x;
        var table = _game.HoloTables.FirstOrDefault(t => t.Carrier == _ship).Table;
        Check(at != null && table != null, $"setup: a holo-table on the Skiff at {at}, its light up");
        if (table == null) { _ok = false; yield break; }
        HoloTableChecks.MatchesSky(_game, table, "in orbit");
        var drawn = HoloTableChecks.Drawn(_game, table);
        if (drawn == null) Fail("in orbit: the sky draws no world of the system to pick");
        else
        {
            table.Map.Select(drawn); // what E on a world of the projection does
            HoloTableChecks.Picked(_game, drawn, "in orbit");
        }
        var world = table.Map.Bodies.First(b => b.Key == target);
        table.Map.Select(world);

        // The hull turned away, the table's jump key won't start it: a warp winds up pointed at where it goes (owner, 21 Dec).
        foreach (int x in TurnAway(target)) yield return x;
        _game.Controls.ReleaseAll();
        float away = Mathf.RadToDeg(Forward(_ship).AngleTo(Toward(target)));
        int cells = _ship.Storage.Count("warp-cell");
        string said = null;
        void Heard(string text, Color _) => said = text;
        _game.Said += Heard;
        _game.SayJump(_ship);
        _game.Said -= Heard;
        Check(away > 90f && said == "NOT POINTED" && !Flight.Spooling && _ship.Storage.Count("warp-cell") == cells,
            $"the table's jump key with the hull {away:0}° off its target won't start the warp: {said ?? "nothing said"}, nothing burnt");
        // Pointed, started at the table and called off there: nothing burnt.
        foreach (int x in _drive.Harness.WarpSpeed(_ship, target)) yield return x;
        _game.Controls.ReleaseAll();
        Vector3 nose = Forward(_ship);
        _game.SayJump(_ship);
        Check(Flight.Spooling && Flight.Jumping?.Carrier == _ship, $"the table's jump key spools the drive of the structure it stands in ({Flight.Jumping?.Carrier?.Structure.Name ?? Flight.Route(target, _ship).Refusal})");
        for (int i = 0; i < 60; i++) yield return 0;
        _game.SayJump(_ship);
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(!Flight.Spooling && Flight.Jumping?.Running != true && _ship.Storage.Count("warp-cell") == cells, $"and called off at the table, nothing burnt ({cells} cells kept)");

        // A warp from the table, pointed: the table never turns the hull, it stays as the pilot left it.
        WarpRoute route = Flight.Route(target, _ship);
        int riders = _ship.Zone.Physics.Bodies.Count(b => b.Frame == _ship.Body);
        _game.SayJump(_ship);
        Jump j = Flight.Jumping;
        if (j == null || !Flight.Spooling) { Fail($"the table's warp to {route.Name} didn't spool: {route.Refusal}"); _ok = false; yield break; }
        float turned = 0;
        while (j.Now == Jump.Stage.Spool) { yield return 0; turned = MathF.Max(turned, Mathf.RadToDeg(Forward(_ship).AngleTo(nose))); }
        Check(turned < 1f, $"warped from the table, the hull held on its target by no one as it spooled, never turned ({turned:0.0}° at most)");
        foreach (int x in Harness.Jumping(j)) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x; // settled in, as every warp of the trip
        foreach (int x in UntilParked()) yield return x;
        if (j.Now != Jump.Stage.Done) { Fail($"the table's warp to {route.Name} ended {j.Now}: {j.Trouble}"); _ok = false; yield break; }
        Arrived(j, route, cells, riders);
        if (_shots != null) Shot("table-arrived");

        // Home again from the table, for the trips after.
        table.Map.Select(table.Map.Bodies.First(b => b.Key == Model.Home));
        cells = _ship.Storage.Count("warp-cell");
        foreach (int x in _drive.Harness.WarpSpeed(_ship, Model.Home)) yield return x;
        route = Flight.Route(Model.Home, _ship);
        _game.SayJump(_ship);
        Jump back = Flight.Jumping == j ? null : Flight.Jumping;
        for (int i = 0; i < 60 * 240 && back?.Running == true; i++) yield return 0;
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (int x in UntilParked()) yield return x;
        Check(back?.Now == Jump.Stage.Done, $"and home again from the table ({back?.Now.ToString() ?? route.Refusal})");
        if (back?.Now == Jump.Stage.Done) Arrived(back, route, cells, riders);
        else _ok = false;
    }

    Int3? _driveAt; // (where the Skiff's warp drive is fitted)

    void FitDrive(Vessel v, float g)
    {
        Structure s = v.Structure;
        var cat = _game.Zone.Data.Catalogue;
        (Int3 lo, Int3 hi) = Bounds(s);
        // On its back if it fits, as near its middle as it goes.
        int mid = (lo.X + hi.X) / 2 - 1;
        var spots = from y in Enumerable.Range(1, hi.Y + 1) from z in Enumerable.Range(lo.Z, hi.Z - lo.Z + 1) from x in Enumerable.Range(lo.X - 1, hi.X - lo.X + 2)
                    orderby -y, Math.Abs(x - mid), z select new Int3(x, y, z);
        Int3? Fitted(string id)
        {
            foreach (Int3 p in spots.ToList())
                if (!s.Has(p) && s.Has(p + new Int3(0, -1, 0)) && Building.Place(s, p, Building.Make(s, cat.Type(id)), Claim.None) == PlaceError.None) return p;
            return null;
        }
        Int3? at = Fitted("warp-drive-t1"), bank = Fitted("capacitor-t2"); // the one whose charge starts it
        _driveAt = at;
        v.ApplyEdits();
        Check(at != null && bank != null && v.Power.Range(Spaceflight.WarpDrive) != null && v.Power.CapacityMJ >= v.Power.SpoolMJ(Spaceflight.WarpDrive),
            $"setup: a warp drive fitted on the Skiff's back at {at}, and at {bank} the Capacitor T2 that starts it ({v.Power.CapacityMJ:F0} MJ for a spool of {v.Power.SpoolMJ(Spaceflight.WarpDrive):F0})");
        // Lift jets down both sides of the drive till it climbs off the heaviest world of the trip.
        if (at is Int3 d) Harness.Lift(v, d, g);
        var st = StructureStats.Compute(s);
        double lifts = st.Thrust[(int)GalHack.Structures.Dir.PosY] / (st.Mass * g);
        Check(lifts > 1.25, $"the Skiff with its drive can lift off the trip's heaviest world ({lifts:F2} times its weight there)");
    }

    static (Int3, Int3) Bounds(Structure s)
    {
        var cells = s.Blocks().Select(b => b.Item1).ToList();
        return (new Int3(cells.Min(c => c.X), cells.Min(c => c.Y), cells.Min(c => c.Z)), new Int3(cells.Max(c => c.X), cells.Max(c => c.Y), cells.Max(c => c.Z)));
    }

    /// <summary>What stops a warp, as the console says it.</summary>
    void Refusals()
    {
        Orbiter home = Model.Home;
        float off = _ship.Body.InParentPosition.ToGodot().DistanceTo(_game.Orbit.Home.Centre), edge = Flight.HighOrbit(_game.Orbit, _game.Orbit.Home);
        string here = Flight.Route(home).Refusal;
        Check(off < edge + 500f ? here == "HERE" : here == null, $"a warp to the world you are over says HERE inside its highest orbit, and nothing past it ({off:F0} m out, the edge {edge:F0} m: {here ?? "clear"})");
        _ship.Power.ShieldsOn = true;
        string saved = Flight.Route(Model.Star).Refusal;
        Check(saved is null or "SHIELDS UP", $"with no shield on the Skiff, the shield switch can't stop it ({saved ?? "clear"})");
        int cells = _ship.Storage.Count("warp-cell");
        double reach = _ship.Power.JumpReach(Spaceflight.WarpDrive);
        // The farthest world one jump of the drive reaches, and the farthest of all (past its reach, in a wide system).
        var round = Model.Bodies.Where(b => b.Parent == Model.Star && b.Kind != OrbiterKind.Belt).OrderByDescending(b => b.Orbit).ToList();
        Orbiter far = round.FirstOrDefault(b => Flight.Route(b).Au <= reach) ?? round.Last(), farthest = round[0];
        WarpRoute past = Flight.Route(farthest);
        Check(double.IsPositiveInfinity(reach) && past.Refusal == null,
            $"the warp drive has no reach of its own, so no world is out of it: {Charts.Tidy(farthest.Name)}, the farthest round the star at {past.Au:0.0} AU, says {past.Refusal ?? "clear"}");
        _ship.Storage.Remove("warp-cell", cells);
        Check(Flight.Route(far).Refusal == "NO FUEL", $"with no warp cells the drive won't spool ({Flight.Route(far).Refusal}, {Flight.Route(far).Cells} cells to {Charts.Tidy(far.Name)})");
        _ship.Storage.Add("warp-cell", cells);
        WarpRoute r = Flight.Route(far);
        Check(r.Refusal == null && r.Cells == (int)Math.Ceiling(r.Au - 1e-9) && Math.Abs(r.TripSeconds - Math.Max(2, r.Au * 6)) < 0.01, $"the route to {r.Name}: {r.Au:F2} AU, {r.Cells} cells, {r.SpoolSeconds:F0} + {r.TripSeconds:F0} s");
        double gauge = _ship.Power.Range(Spaceflight.WarpDrive)?.Reach ?? -1;
        Check(_game.Visor != null && gauge == cells, $"the WARP gauge's reach is the cells' alone, the drive having none: the reach warp itself allows ({gauge:0.#} AU; {cells} cells)");
    }

    /// <summary>
    /// J again while the drive spools calls the warp off, nothing burnt; the zones made for it (a world nobody has gone to)
    /// are freed, and nothing holds on to them: not the jump's record, not its destination, not the flight.
    /// </summary>
    IEnumerable<int> CallOff(params Orbiter[] trip)
    {
        static Orbiter Root(Orbiter b)
        {
            while (b.Parent != null && b.Parent.Kind != OrbiterKind.Star) b = b.Parent;
            return b;
        }
        var taken = trip.Where(b => b != null).Select(Root).Append(Model.Home).ToHashSet();
        Orbiter fresh = Model.Bodies.FirstOrDefault(b => b.Parent == Model.Star && b.Spec != null && !taken.Contains(b) && Worlds.OrbitOf(b) == null);
        if (fresh == null) { new Wanted("world left out of the trip to call a warp off on").Lacked(_game.World.ToString()); yield break; }
        List<ulong> before = _drive.Zones.Select(z => z.GetInstanceId()).ToList();
        int cells = _ship.Storage.Count("warp-cell");
        foreach (int x in _drive.Harness.WarpSpeed(_ship, fresh)) yield return x; // (pointed at it, and still, as a warp winds up)
        Flight.Target = JumpTarget.To(fresh);
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        Jump j = Flight.Jumping;
        for (int i = 0; i < 120 && j?.Now == Jump.Stage.Spool; i++) yield return 0; // its world starts being made
        List<WeakReference> made = MadeSince(before, j);
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        Check(j?.Now == Jump.Stage.Cancelled && _ship.Storage.Count("warp-cell") == cells,
            $"J again while it spools calls the warp to {Charts.Tidy(fresh.Name)} off, nothing burnt ({j?.Now}, {j?.Trouble}, {_ship.Storage.Count("warp-cell")} cells of {cells})");
        // Freed once the workers making it have stopped: 20 s by the clock (headless, 20 s of ticks were up in about 4 while they still ran).
        var waited = Stopwatch.StartNew();
        for (double next = 0.5; waited.Elapsed.TotalSeconds < 20 && made.Exists(w => w.IsAlive);)
        {
            yield return 0;
            if (waited.Elapsed.TotalSeconds < next) continue;
            MemoryCensus.Collect();
            next = waited.Elapsed.TotalSeconds + 0.5;
        }
        Check(made.Count > 0 && !made.Exists(w => w.IsAlive),
            $"the {made.Count} zones made for the warp called off are freed and nothing holds them ({made.Count(w => w.IsAlive)} still reachable after {waited.Elapsed.TotalSeconds:F1} s)");
        MemoryCensus.PrintHolders(made.Select(w => ("a zone made for it", w)), GetTree().Root);
        Flight.Target = null;
    }

    /// <summary>The zones made since (weakly held: an iterator's locals would hold them).</summary>
    List<WeakReference> MadeSince(List<ulong> before, Jump j)
    {
        var made = _drive.Zones.Where(z => !before.Contains(z.GetInstanceId())).Select(z => new WeakReference(z)).ToList();
        if (j?.To.Zone is { } orbit && !before.Contains(orbit.GetInstanceId()) && !made.Exists(w => w.Target == orbit)) made.Add(new WeakReference(orbit));
        return made;
    }

    // ---- One making a world (T2.4) ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A moon of the start world too far from it to stay in its orbit world: an orbit world of its own, reached by warp. The trip's
    /// legs never go to one, so its world is made only by this check, and no leg after it sees its globe.
    /// </summary>
    static bool FarMoon(StarSystem s, Orbiter b) => b.Kind == OrbiterKind.Moon && b.Spec != null && b.Parent == s.Home && !WorldManager.Stays(OrbitRules.Shared, s.Home, b);

    /// <summary>The run's world, or the first fresh start of its kind with what the legs go to, a far moon of the start world and a gas giant in its system; null, failed by name, when 40 have none.</summary>
    static WorldChoice Rolled(bool farMoon, bool giant) => WorldChoice.Tested.Having(
        $"{(farMoon ? "far moon of the start world" : "")}{(farMoon && giant ? " and " : "")}{(giant ? "gas giant" : "")} in the start's system",
        place => place.System is var s && (!farMoon || s.Bodies.Any(b => FarMoon(s, b))) && (!giant || s.Bodies.Any(b => b.Kind == OrbiterKind.GasGiant)), 40).FirstOrDefault();

    /// <summary>Every zone in the game made for a body: its surfaces, and the orbit worlds round it as their own body.</summary>
    List<SurfaceZone> WorldsOf(Orbiter b) => _drive.Zones.Where(z => z is OrbitZone o ? o.Home.Body == b : z.Body == b).ToList();

    /// <summary>
    /// Two askers for one far moon's world while it is being made get the one making (root-fix task T2.4, "One path makes a world"):
    /// the test asks the world manager for it, and while that making is under way a warp to the moon asks too. The warp waits on
    /// that making and arrives in its world, the one orbit world and the one surface of the moon. Last of the trip, from the start
    /// world's orbit, so no leg sees its world.
    /// </summary>
    IEnumerable<int> MadeOnce()
    {
        Orbiter far = Model.Bodies.FirstOrDefault(b => FarMoon(Model, b) && Worlds.OrbitOf(b) == null);
        if (far == null) { new Wanted("far moon whose world isn't made yet").Lacked(_game.World.ToString()); yield break; }
        string name = Charts.Tidy(far.Name);
        GD.Print($"-- two askers for {name}'s world while it is being made --");
        Making asked = Worlds.Make(far, out bool started);
        GD.Print($"  ({name}'s world asked for: {(started ? "its making started" : "its making already under way")})");
        foreach (int x in _drive.Harness.WarpSpeed(_ship, far)) yield return x;
        string no = Flight.Warp(far);
        Jump j = Flight.Jumping;
        bool same = false;
        if (no == null) foreach (int x in Harness.Jumping(j))
        {
            if (asked?.Orbit != null && j.To.Zone != null) same = j.To.Zone == asked.Orbit;
            yield return x;
        }
        _game.Controls.ReleaseAll();
        List<SurfaceZone> worlds = WorldsOf(far);
        int orbits = worlds.Count(z => z is OrbitZone), surfaces = worlds.Count - orbits;
        Check(no == null && j.Now == Jump.Stage.Done && asked != null && same && _game.Zone == asked.Orbit && orbits == 1 && surfaces == 1,
            $"two askers for {name}'s world while it is made get the one making: the warp waits on the world asked for first and arrives in it, {orbits} orbit worlds and {surfaces} surfaces of it ({no ?? j.Now.ToString()}, in {_game.Zone.Name})");
    }

    // ---- A leg: warp, then down and back up --------------------------------------------------------------------------

    IEnumerable<int> Leg(Orbiter target, bool land, string what)
    {
        GD.Print($"-- {what}: warp to {Charts.Tidy(target.Name)} --");
        foreach (int x in WarpTo(target)) yield return x;
        if (_ok && Windowed && target == Model.Star)
            foreach (int x in SkyAway("star-high-orbit-facing-away", v => GD.Print($"  (at the star's high orbit the sky facing away from it: its floor of brightness {v:F3})"))) yield return x;
        if (_ok && Windowed && target == Model.Home && _freshSky >= 0)
            foreach (int x in SkyAway("after-the-star-home-facing-away", v => Check(v <= Math.Max(_freshSky * 1.5, _freshSky + 0.03),
                $"no glare follows from the star: home's sky facing away from the sun is back at its fresh level (its floor of brightness {v:F3}, {_freshSky:F3} before the star)"))) yield return x;
        if (!_ok || !land || _args.ContainsKey("noland")) yield break; // --noland=1: warps alone (shots of the trip)
        foreach (int x in StaticAt($"warp to {Charts.Tidy(target.Name)}")) yield return x;
        foreach (int x in Down(target)) yield return x;
        if (!_ok) yield break;
        foreach (int x in StaticAt($"set-down on {Charts.Tidy(target.Name)}")) yield return x;
        if (target != Model.Home) foreach (int x in TakeOff(Charts.Tidy(target.Name))) yield return x;
        if (target != Model.Home) foreach (int x in StaticAt($"take-off from {Charts.Tidy(target.Name)}")) yield return x;
        if (_loop == 1 && target != Model.Home && _game.InOrbit) foreach (int x in AmongWrecks(target)) yield return x;
    }

    /// <summary>The wrecks round the orbit warped to are charted as the ship comes among them, in any orbit, not the first's alone.</summary>
    IEnumerable<int> AmongWrecks(Orbiter target)
    {
        OrbitZone o = Flight.Orbit;
        Vessel wreck = o.Wrecks.FirstOrDefault();
        Check(wreck != null, $"SET-UP MISS, no wreck in the orbit round {Charts.Tidy(target.Name)} to be among");
        if (wreck == null) yield break;
        _ship.Body.InParentPosition = wreck.Body.InParentPosition + new System.Numerics.Vector3(0f, 0f, 150f);
        _ship.Body.InParentVelocity = System.Numerics.Vector3.Zero;
        _ship.Binding.Teleport();
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(_game.SleepersFaction.Charts.WrecksAt(Flight.SystemHere.Root.Key).Any(e => e.Key == Charts.WreckKey(wreck)),
            $"the wreck {wreck.Derelict.Name} the ship is among in the orbit round {Charts.Tidy(target.Name)} is charted: {_game.SleepersFaction.Charts.WrecksAt(Flight.SystemHere.Root.Key).Count} charted at this star");
    }

    double _staticWas, _staticAtOnce;

    /// <summary>--phases=1: the engine's static memory after a step, everything unreachable collected first (what a step adds).</summary>
    IEnumerable<int> StaticAt(string after)
    {
        if (!_args.ContainsKey("phases")) yield break;
        foreach (int x in Settle()) yield return x;
        double now = OS.GetStaticMemoryUsage() / 1048576.0;
        GD.Print($"  (static {now:F0} MB after the {after}: {now - _staticWas:+0;-0} MB; {Performance.GetMonitor(Performance.Monitor.ObjectCount)} objects, {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)} nodes)");
        _staticWas = now;
    }

    /// <summary>
    /// Everything unreachable collected, then a few frames: what the finalizers let go of (a mesh's or texture's data) the engine
    /// frees on the main thread over the next frames, so static memory read the moment a collection ends still counts it, and the
    /// more there was to collect the more it counts (160 to 400 MB more a round trip: it looked like a leak).
    /// </summary>
    IEnumerable<int> Settle()
    {
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        _staticAtOnce = OS.GetStaticMemoryUsage() / 1048576.0;
        for (int i = 0; i < 3; i++) yield return 0;
    }

    /// <summary>
    /// The owner's flow (solar-systems.md section 8 item 16): open the map, click the body on the system map (the one target,
    /// its route and cost on the panel, the button showing J), press J with the map still open, close the map.
    /// </summary>
    IEnumerable<int> PickAndJump(Orbiter target)
    {
        string key = Charts.KeyOf(Model, target), name = Charts.Tidy(target.Name);
        foreach (int x in _drive.Tap(Key.Tab)) yield return x;
        _game.Menu.OpenMap(Slice.Ui.MapLevel.System);
        var levels = _game.Menu.Root.Map.Levels;
        for (int i = 0; i < 60 && !levels.SystemPlaces.ContainsKey(key); i++) yield return 0;
        if (levels.SystemPlaces.TryGetValue(key, out Vector2 at)) foreach (int x in _drive.ClickAt(at)) yield return x;
        for (int i = 0; i < 20; i++) yield return 0;
        Check(Flight.Target?.Body == target, $"clicking {name} on the system map makes it the one jump target ({(Flight.Target?.Body is { } b ? Charts.Tidy(b.Name) : Flight.Target?.Star >= 0 ? $"star {Flight.Target.Star}" : "none")}; its place on the map {(levels.SystemPlaces.ContainsKey(key) ? at.ToString() : "not drawn")})");
        if (_shots != null && _shot < 40) Shot($"map-target-{name}");
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        foreach (int x in _drive.Tap(Key.Tab)) yield return x;
        for (int i = 0; i < 4; i++) yield return 0;
    }

    IEnumerable<int> WarpTo(Orbiter target)
    {
        // The seat's proof wants a tunnel of a few seconds: the first warp that long, else the loop's last (home).
        bool watch = Windowed && !_watched && !Flight.Route(target).Short && (Flight.Route(target).TripSeconds >= 4.5 || target == Model.Home);
        WarpRoute route = Flight.Route(target);
        // A short-range warp from 30 m/s: away from what is near, nose first, held there till it spools.
        foreach (int x in _drive.Harness.WarpSpeed(_ship, target)) yield return x;
        route = Flight.Route(target);
        int before = _ship.Storage.Count("warp-cell");
        int riders = _ship.Zone.Physics.Bodies.Count(b => b.Frame == _ship.Body);
        int jumps = Flight.Jumps.Count;
        foreach (int x in PickAndJump(target)) yield return x;
        _game.Controls.ReleaseAll();
        string no = Flight.Jumps.Count > jumps && Flight.Jumping.To.Name == route.Name ? null : $"J didn't spool for it: {Flight.Route(target).Refusal ?? "no jump"}";
        Check(no == null, $"J spools the drive for {route.Name}: {(route.Short ? "short-range, " : "")}{route.Au:F3} AU, {route.Cells} cells, {route.SpoolSeconds:F0} s spool and {route.TripSeconds:F1} s trip ({no ?? "spooling"}; {Fuelled()})");
        if (no != null) { _ok = false; yield break; }
        Jump j = Flight.Jumping;
        float awayDeg = watch ? Mathf.RadToDeg(Forward(_ship).AngleTo(Toward(target))) : 0f;
        var probe = new FrameProbe(this);
        var clock = Stopwatch.StartNew();
        double spooled = -1, shotSpool = -1;
        bool tunnelShot = false;
        IEnumerator<int> seat = null;
        var views = new List<SeatView>();
        Jump.Stage stage = j.Now;
        SplitStart();
        foreach (int x in Harness.Jumping(j))
        {
            yield return x;
            bool kept = _keep != null; // the frame keeping for the seat's proof slows its frames: not counted
            if (!kept) Frame(probe, $"warp to {route.Name}, {j.Now}");
            if (j.Now != stage) { SplitReport($"{route.Name}, {stage}"); stage = j.Now; }
            if (j.Now != Jump.Stage.Spool && spooled < 0) spooled = clock.Elapsed.TotalSeconds;
            if (_shots != null && j.Now == Jump.Stage.Spool && j.Spooled > 0.6 && shotSpool < 0) { shotSpool = 1; Shot($"spool-{Charts.Tidy(target.Name)}"); }
            if (watch && seat == null && j.Now == Jump.Stage.Tunnel && j.InTunnel > 0.8) seat = SeatStreaks(j, views).GetEnumerator();
            if (seat != null && !seat.MoveNext()) { seat = null; watch = false; }
            if (_shots != null && j.Now == Jump.Stage.Tunnel && j.InTunnel > 1.2 && !tunnelShot && seat == null) { tunnelShot = true; Shot($"tunnel-{Charts.Tidy(target.Name)}"); }
        }
        seat?.Dispose(); // a tunnel that ended mid-watch: the seat looks ahead again
        views.RemoveAll(v => v.Frames.Count < 20);
        _watched = views.Count == 2; // else the next long warp watches again
        SplitReport($"{route.Name}, {stage}");
        for (int i = 0; i < 90; i++)
        {
            yield return 0;
            Frame(probe, $"arrived at {route.Name}");
        }
        foreach (int x in UntilParked()) yield return x;
        probe.Remove();
        SplitReport($"{route.Name}, after arrival");
        foreach (SeatView v in views) Judge(v, route, awayDeg);
        if (j.Now != Jump.Stage.Done) { Fail($"the warp to {route.Name} ended {j.Now}: {j.Trouble}"); _ok = false; yield break; }
        GD.Print($"  (spool {spooled:F1} s, tunnel {j.InTunnel:F1} s (trip {j.TripSeconds:F1}); setting the destination up took {j.LongestStepMs:F1} ms of a tick at most, the arrival {Flight.WorstArrivalMs:F1})");
        Arrived(j, route, before, riders);
        if (_shots != null) Shot($"arrived-{Charts.Tidy(target.Name)}");
    }

    void Frame(FrameProbe probe, string where)
    {
        _cpu.Add(probe.LastCpuMs);
        _wall.Add(probe.LastMs);
        string stage = $"loop {_loop}, " + (where.Contains(", ") ? where[(where.LastIndexOf(", ") + 2)..] : "after arrival");
        if (!_byStage.TryGetValue(stage, out List<double> ms)) _byStage[stage] = ms = new List<double>();
        ms.Add(probe.LastCpuMs);
        if (probe.LastCpuMs > _worstCpu) (_worstCpu, _worstAt) = (probe.LastCpuMs, where);
    }

    /// <summary>At rest in the target's highest orbit, clear, facing it, fuel spent as routed, everyone aboard, nothing of the zone left.</summary>
    void Arrived(Jump j, WarpRoute route, int before, int riders)
    {
        Orbiter target = route.Body;
        var o = _game.Zone as OrbitZone;
        Check(o != null && Worlds.OrbitOf(target) == o || o?.Home.Body == target, $"it arrived in the orbit {Charts.Tidy(target.Name)} is in ({_game.Zone.Name})");
        if (o == null) { _ok = false; return; }
        Celestial c = WorldManager.CelestialOf(o, target);
        N.Vector3 p = _ship.Body.InParentPosition;
        N.Vector3 centre = c.Centre.ToNumerics();
        float edge = Flight.HighOrbit(o, c), off = N.Vector3.Distance(p, centre);
        Check(MathF.Abs(off - edge) < 25f, $"at its highest orbit's edge: {off:F0} m from its centre, the edge {edge:F0} m ({(o.HasGlobe || !c.IsOrbitBody ? $"{(off - c.GlobeRadius) / 1000:F1} km over its ground, inside where it takes over within {c.GlobeRadius + c.Ceiling + o.Rules.Crossing.Band + o.Rules.Space.ReachPast:F0} m" : $"{off / (float)target.Radius:F2} radii out, {2 * Mathf.RadToDeg(MathF.Asin(MathF.Min(1f, (float)target.Radius / off))):F0}° across")})");
        if (!o.HasGlobe && c.IsOrbitBody && target.Radius > 0)
        {
            float across = 2f * Mathf.RadToDeg(MathF.Asin(MathF.Min(1f, (float)target.Radius / off)));
            Check(across is >= 40f and <= 50f && off > target.Radius * (target.Ring?.Outer ?? 1.0), $"{Charts.Tidy(target.Name)} fills the view on arrival: {across:F0}° across, {off / (float)target.Radius:F2} radii out{(target.Ring != null ? ", past its rings" : "")}");
        }
        Check(_ship.Body.InParentVelocity.Length() < 0.5f && j.ArrivedIn == o.Name, $"at rest in its frame ({_ship.Body.InParentVelocity.Length():F2} m/s, in {j.ArrivedIn})");
        float facing = Forward(_ship).Dot(N.Vector3.Normalize(centre - p).ToGodot());
        Check(facing > 0.99f, $"the pilot facing it ({MathF.Acos(Math.Clamp(facing, -1f, 1f)) * 180f / MathF.PI:F1}° off)");
        string inside = null;
        foreach (Celestial b in o.Bodies)
            if (N.Vector3.Distance(p, b.Centre.ToNumerics()) < b.GlobeRadius + (b == c ? 0f : b.Ceiling)) inside = b.Name;
        foreach (var (body, shell) in o.OtherSolids)
            if (N.Vector3.Distance(p, shell.Position.ToNumerics()) < body.Radius + 500) inside = Charts.Tidy(body.Name);
        float wreck = !o.Wrecks.Any() ? float.PositiveInfinity : o.Wrecks.Min(w => N.Vector3.Distance(p, w.Body.InParentPosition));
        Check(inside == null && wreck >= Flight.Warping.WreckClearance - 1f, $"clear of every body and wreck: {(inside != null ? $"inside {inside}" : "outside all")}, the nearest wreck {wreck:F0} m off");
        int burnt = before - _ship.Storage.Count("warp-cell");
        Check(burnt == route.Cells && j.Burnt == route.Cells, $"{burnt} warp cells burnt, as routed ({route.Cells}{(route.Short ? ", a short-range warp is free" : "")})");
        var s = _game.Survivor;
        int ridersNow = o.Physics.Bodies.Count(b => b.Frame == _ship.Body);
        Check(s.Seated == _ship && s.Zone == o && _ship.Zone == o && ridersNow == riders && Handover.WorldsHolding(_ship.Body, Worlds.AllZones().ToArray()) == 1,
            $"the sleeper and everyone aboard came along: seated, {ridersNow} riding the hull (was {riders}), the hull in one zone's world");
        Check(j.Audit.Count == 0, $"the ledger: nothing lost, doubled or misplaced ({string.Join("; ", j.Audit)})");
        Leftovers($"after the warp to {route.Name}");
    }

    /// <summary>The zone left parks (its world paused whole by one call: OwnWorld.Park).</summary>
    IEnumerable<int> UntilParked()
    {
        for (int i = 0; i < 600 && Worlds.AllZones().Any(z => z != _game.Zone && z.IsInsideTree() && !Driver.Parked(z)); i++) yield return 0;
    }

    /// <summary>Nothing of a zone you are not in shows: its sky, its light, its sound, its globes; gravity and the camera are the zone's own.</summary>
    void Leftovers(string when)
    {
        SurfaceZone here = _game.Zone;
        var problems = new List<string>();
        SurfaceZone ZoneOf(Node n)
        {
            for (Node at = n; at != null; at = at.GetParent())
                if (at is SurfaceZone z) return z;
            return null;
        }
        var skies = new List<string>();
        foreach (Node n in Every(_game))
        {
            SurfaceZone z = ZoneOf(n);
            switch (n)
            {
                case WorldEnvironment w when w.Environment != null && Driver.InDrawnWorld(w): // an icon's or preview's own little world isn't the sky, nor a world not drawn
                    skies.Add($"{z?.Name}/{w.Name}");
                    if (z != here) problems.Add($"{z?.Name}'s sky ({w.Name}) is still the environment");
                    break;
                case DirectionalLight3D l when Driver.InDrawnWorld(l) && l.IsVisibleInTree() && l.LightEnergy > 0.01f && z != null && z != here:
                    problems.Add($"{z.Name}'s light {l.Name} still shines ({l.LightEnergy:F2})");
                    break;
                case AudioStreamPlayer a when a.Playing && a.CanProcess() && z != null && z != here:
                    problems.Add($"{z.Name}'s sound {a.Name} still plays");
                    break;
                case AudioStreamPlayer3D a when a.Playing && a.CanProcess() && z != null && z != here:
                    problems.Add($"{z.Name}'s sound {a.Name} still plays");
                    break;
            }
        }
        // Each orbit's globes hang in the view, outside every world: drawn in whichever is.
        foreach (OrbitZone oz in Worlds.Systems.SelectMany(s => s.Orbits))
            foreach (Celestial c in oz.Bodies)
                if (c.Globe is { } g && IsInstanceValid(g) && g.IsVisibleInTree() && (here is OrbitZone ? oz != here : oz.Bodies.All(b => b.Surface != here)))
                    problems.Add($"{oz.Name}'s globe {g.Name} still shows");
        if (skies.Count != 1) problems.Add($"{skies.Count} skies set: {string.Join(", ", skies)}");
        foreach (SurfaceZone z in Worlds.AllZones())
            if (z != here && z.IsInsideTree() && !Driver.Parked(z)) problems.Add($"{z.Name} still runs");
        float g0 = here is OrbitZone ? 0f : here.Spec.GravityScale * _game.Surface.Physics.Zone.Strength / _game.Surface.Spec.GravityScale;
        if (MathF.Abs(here.Physics.Zone.Strength - g0) > 0.01f) problems.Add($"gravity {here.Physics.Zone.Strength:F2} m/s² where it should be {g0:F2}");
        if (_game.Camera.GetParent() != _game) problems.Add($"the camera is in {_game.Camera.GetParent()?.Name}, not the view");
        if (_game.Drawn != here) problems.Add($"{_game.Drawn?.Name} is drawn");
        if (here.Camera != _game.Camera) problems.Add("the zone doesn't draw with the game's camera");
        Check(problems.Count == 0, $"nothing of another zone carried over {when}: one sky ({string.Join(", ", skies)}), its light, sound, globes, gravity {here.Physics.Zone.Strength:F2} m/s² and camera ({string.Join("; ", problems)})");
        // The sun's shadow map (T2.7): the drawn world's lights alone, one a star. A world left behind with its sun still set to cast
        // took a share of the one atlas (the dark disc round the ship after a return from another world).
        var (casting, outside, doubled) = Driver.Casting(_game);
        Check(outside == 0 && doubled == 0, $"only the drawn world's lights cast shadows {when}, one a star: {casting} in the picture drawn, {outside} set to cast outside it, {doubled} stars casting twice");
    }

    static IEnumerable<Node> Every(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            yield return n;
            foreach (Node k in n.GetChildren()) stack.Push(k);
        }
    }

    // ---- Down onto a world, and back up -----------------------------------------------------------------------------

    /// <summary>Down through its crossing onto a world, and set down on its ground there (the landing is LandingTest's: <see cref="Harness.SetDown"/>).</summary>
    IEnumerable<int> Down(Orbiter target)
    {
        OrbitZone o = _game.Orbit;
        Celestial c = WorldManager.CelestialOf(o, target);
        string name = Charts.Tidy(target.Name);
        foreach (int x in _drive.Harness.UntilUp(o, c)) yield return x;
        Check(_game.Spaceflight.Here == c && c.Ready && c.Surface.Arrived, $"{name} is the body below, its globe painted from its own surface, made from its seed ({c.Surface.Made?.Spec})");
        if (_game.Spaceflight.Here != c) { _ok = false; yield break; }
        GD.Print($"-- down onto {name} --");
        int down = 0;
        foreach (int x in _drive.Harness.Descend(c, _ship, () =>
                 {
                     if (++down % 1200 == 0)
                         GD.Print($"  ({down / 60} s down: {c.Height(_ship.Body.InParentPosition.ToGodot()):F0} m over {name}, sinking {-_ship.Body.InParentVelocity.ToGodot().Dot((_ship.Body.InParentPosition.ToGodot() - c.Centre).Normalized()):F1} m/s, {Attitude(c)}, in {_game.Zone.Name}, frame {_game.Spaceflight.Here.Name}, band {Flight.Band:F2}, streaming {Flight.StreamingAhead}, its surface arrived {c.Surface.Arrived}, ground ready {c.Surface.Streamer.ReadyAround(_ship.Body.InParentPosition.ToGodot(), 1, needCollision: false)}, ceiling {c.Surface.Physics.Zone.Ceiling:F0})");
                 })) yield return x;
        SurfaceZone surface = c.Surface;
        Check(_game.Zone == surface && _ship.Zone == surface && _game.Survivor.Seated == _ship && Flight.Crossings[^1].Audit.Count == 0,
            $"down through its crossing onto {name}'s own surface, seated, nothing lost ({_game.Zone.Name}{(_game.Zone == surface ? "" : $"; {Attitude(c)}")})");
        if (_game.Zone != surface) { _ok = false; yield break; }
        Vector3 at = _ship.Body.InParentPosition.ToGodot();
        Check(at.Y > surface.Grounds.Natural(at.X, at.Z) + 1f, $"it came in over the ground, not under it ({at.Y - surface.Grounds.Natural(at.X, at.Z):F0} m up)");
        // The same site on each world every loop: what streams round where it is set down is then the same, so the levels
        // compare loop to loop. The first loop picks it; later loops are set down there again from wherever they came down.
        float width = (float)surface.Planet.Width, height = (float)surface.Planet.Height;
        static float Near(float v, float to, float period) => to + Mathf.PosMod(v - to + period / 2f, period) - period / 2f;
        Vector3 pad = _sites.TryGetValue(target, out Vector2 site) ? surface.Grounds.NaturalAt(Near(site.X, at.X, width), Near(site.Y, at.Z, height)) : _drive.Harness.Pad(at, 40f);
        _sites[target] = new Vector2(Mathf.PosMod(pad.X, width), Mathf.PosMod(pad.Z, height));
        foreach (int x in _drive.Harness.SetDown(_ship, pad)) yield return x;
        Check(!_game.Suit.Dead, $"down on {name}, the sleeper alive (the suit's air {_game.Suit.OxygenShare:P0})");
        float g = surface.Physics.Zone.Strength;
        Check(MathF.Abs(g - 9.81f * (float)surface.Spec.GravityScale / (float)_game.Surface.Spec.GravityScale * _game.Surface.Physics.Zone.Strength / 9.81f) < 0.02f,
            $"its gravity from its size: {g:F1} m/s² on a {surface.Planet.Width / 1000:F0} km world");
        if (surface.Spec.Airless)
        {
            int ore = surface.Planet.Map.Deposits.All().Count(d => d.Kind == Planets.Gen.DepositKind.WarpFuel);
            Check(ore > 0, $"{name} is airless and holds pentaxite: {ore} warp fuel deposits");
        }
        if (_shots != null) Shot($"landed-{name}");
        foreach (int x in UntilParked()) yield return x;
        Leftovers($"landed on {name}");
    }

    /// <summary>The Skiff's fuel as the console has it: generator fuel, the capacitor, warp cells.</summary>
    string Fuelled() => $"generator fuel {_ship.Power.FuelUnits:F0} units, capacitor {_ship.Power.ChargeMJ:F1} of {_ship.Power.CapacityMJ:F0} MJ, supply {_ship.Power.Supply:P0}, {_ship.Storage.Count("warp-cell")} warp cells";

    IEnumerable<int> TakeOff(string from)
    {
        GD.Print($"-- up off {from} ({Fuelled()}) --");
        if (!_ship.Powered || _ship.Power.FuelUnits <= 0 && _ship.Power.ChargeMJ <= 0)
        {
            Fail($"NO CLIMB: off {from} the Skiff has nothing to climb on ({(_ship.Powered ? "powered" : "no power")}; {Fuelled()})");
            _ok = false;
            yield break;
        }
        int climbed = 0;
        foreach (int x in _drive.Harness.Climb(() => { if (!_game.InOrbit) climbed++; })) yield return x;
        if (!_game.InOrbit)
        {
            Fail($"NO CLIMB: off {from} the Skiff didn't reach orbit in {climbed / 60} s, {_ship.AboveGround:F0} m up ({(_ship.Powered ? "powered" : "no power")}, lift margin {_ship.Stats?.LiftMargin:F0} kN; {Fuelled()})");
            _ok = false;
            yield break;
        }
        Vector3 upNow = N.Vector3.Transform(N.Vector3.UnitY, _ship.Body.InParentRotation).ToGodot();
        Check(_game.InOrbit && Flight.Band >= 1f, $"up off {from} into orbit and over its band ({_game.Zone.Name}; the Skiff at {_ship.Body.InParentPosition.ToGodot()}, moving {_ship.Body.InParentVelocity.ToGodot()}, its top {upNow}, power {_ship.Powered}, mode {_ship.Structure.Mode}, seated {_game.Survivor.Seated == _ship})");
        _ok = _game.InOrbit;
    }

    // ---- Levels and frame times --------------------------------------------------------------------------------------

    readonly record struct Level(int Nodes, int Objects, int Resources, int Bodies, int Colliders, int Drawn, double ManagedMb, double StaticMb, int Zones, int Streamed)
    {
        public override string ToString() => $"{Nodes} nodes, {Objects} objects, {Resources} resources, {Bodies} physics bodies, {Colliders} colliders, {Drawn} drawn, managed {ManagedMb:F0} MB, engine {StaticMb:F0} MB, {Zones} zones, {Streamed} nodes streamed round where you are (ground, places, roads, life) apart";
    }

    Level Measure()
    {
        // Everything unreachable gone, the large objects' heap compacted: what is left is what is held.
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        int colliders = 0, drawn = 0, streamed = 0, marks = 0;
        static int All(Node n) => 1 + n.GetChildren().Sum(All);
        void Walk(Node n)
        {
            if (SystemSplit.IsMark(n)) { marks++; return; } // --split's own markers aren't the game's
            // What streams round where you are (the ground, its places, roads and life) comes and goes with where that is,
            // and each world's landing spot differs from loop to loop: counted apart, whole.
            if (n is PlanetSurface.Terrain.TerrainStreamer or Slice.Places.PoiPlaces or PlanetSurface.Poi.PoiLayer or PlanetSurface.Infra.InfraLayer or WildlifePatch)
            {
                streamed += All(n);
                return;
            }
            if (n is CollisionObject3D) colliders++;
            if (n is GeometryInstance3D gi && gi.IsVisibleInTree()) drawn++;
            foreach (Node k in n.GetChildren()) Walk(k);
        }
        Walk(_game);
        var zones = Worlds.AllZones().ToList();
        return new Level((int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount) - marks - streamed, (int)Performance.GetMonitor(Performance.Monitor.ObjectCount) - marks - streamed,
            (int)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount), zones.Sum(z => z.Physics?.Bodies.Count ?? 0), colliders, drawn,
            GC.GetTotalMemory(false) / 1048576.0, OS.GetStaticMemoryUsage() / 1048576.0, zones.Count, streamed);
    }

    bool _timed;

    void FrameTimes()
    {
        _timed = true;
        static (double P95, double Worst) Spread(List<double> ms)
        {
            var sorted = ms.OrderBy(x => x).ToList();
            return sorted.Count == 0 ? (0, 0) : (sorted[(int)(sorted.Count * 0.95)], sorted[^1]);
        }
        var (p95, worst) = Spread(_cpu);
        var (wallP95, wallWorst) = Spread(_wall);
        foreach (var (stage, ms) in _byStage) { var (s95, sWorst) = Spread(ms); GD.Print($"  ({stage}: CPU 95th {s95:F1} ms, worst {sWorst:F1} ms over {ms.Count} frames)"); }
        GD.Print($"  frame times through every warp, CPU: 95th {p95:F1} ms, worst {worst:F1} ms ({_worstAt}); wall: 95th {wallP95:F1} ms, worst {wallWorst:F1} ms; {_cpu.Count} frames, {(_args.ContainsKey("minspec") ? "min spec stand-in" : "this machine")}, {(_shots != null ? "windowed" : "headless")}");
        // Not a check: the owner waived the frame budget for warps (23 Nov: "Warp and folds are fine as long as there are no memory leaks"); the min spec is for later.
    }

    int _shot;

    void Shot(string name)
    {
        if (DisplayServer.GetName() == "headless" || _shots == null) return;
        System.IO.Directory.CreateDirectory(_shots);
        string file = System.IO.Path.Combine(_shots, $"{++_shot:00}-{name.Replace(' ', '-').ToLowerInvariant()}.png");
        Error err = GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print(err == Error.Ok ? $"  (shot: {file})" : $"  (shot failed: {err})");
    }
}
