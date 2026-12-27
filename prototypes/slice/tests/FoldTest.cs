using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Stars;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The fold drive, through the real game on a fresh world and a fresh stretch of galaxy every run: a Flight structure
/// with a fold drive and fold crystal climbs to orbit, then folds home → A → B → A → home (A and B picked at random among
/// the stars in reach). Each arrival: the right star, its system the catalogue star's own (built again from its seed, the
/// same), at the star's high orbit facing it, the worlds drawn where the model has them, the star left behind a point at its
/// true bearing, fold crystal spent one a light year, the sleeper and the ship's hold come along, nothing of the old system
/// left (light, sky, gravity, weather, sound, the controls), the zone left freed and the counts (nodes, objects, physics
/// bodies, memory, textures) level. Back at A, come from B's side, what was left at A is put back, in a zone with the same
/// frame as before (T2.4: a zone's frame is its world's alone). Back home, all that was left there is as it was, and on to the
/// start world: level with the start. Then a fold to A again, a warp to one of A's own worlds, landed on (its ground, gravity,
/// air and life its own, nothing of home's world showing), lifted off, a warp back to A's star, and a fold home: level again.
///
/// The one shortcut is the setup, printed: the ship is set down whole, crystal in its hold, in Creative's free power.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FoldTest.tscn   (-- --minspec=1: 4 cores, lowest settings)
/// </summary>
public partial class FoldTest : Node
{
    int WatchdogMinutes => Trips > 0 ? 60 : 22;
    Game.Game _game;
    Driver _drive;
    Pilot _pilot;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Random _rng; // the test's own rolls, from the world's seed (Rolls)
    Vessel _ship;
    bool _minSpec;
    readonly Dictionary<string, string> _args = new();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        _minSpec = MinSpec.Apply(_args);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        // Held: something in the run resets the process's cores (read back 0xffff once).
        if (_minSpec) MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print($"frames through each fold{(_minSpec ? " (min-spec stand-in)" : "")}:\n  {string.Join("\n  ", _foldFrames)}");
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    // ---- Frame times through a fold --------------------------------------------------------------

    /// <summary>
    /// Every frame's main thread in its stages, and any over budget written down whole: by stage, pipelines compiled and
    /// stalls. (No system split: its markers hold every zone they mark, and a world let go of stayed in memory.)
    /// </summary>
    FrameSplit _split;

    void StartTiming()
    {
        if (_split == null)
        {
            Rid vp = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(vp, true);
            StallWatch.StallMs = 20;
            _split = new FrameSplit(GetTree().Root, vp) { HitchMs = 20, Doing = Stage };
        }
        _split.Reset();
    }

    /// <summary>The jump's stage, for a frame's note.</summary>
    string Stage()
    {
        Jump j = _game?.Spaceflight?.Jumping;
        return j == null ? "" : j.Running ? $"{j.Now} {(j.Now == Jump.Stage.Spool ? j.Spooled * 100 : j.InTunnel):F1}{(j.Now == Jump.Stage.Spool ? "%" : " s")}" : "after";
    }

    /// <summary>The frames since timing started: worst, 99th, median, how many over budget, and the worst few whole.</summary>
    string FrameReport()
    {
        var frames = _split.Frames.Select(f => f.Total).OrderBy(f => f).ToList();
        if (frames.Count == 0) return "no frames";
        string worst = string.Join("\n      ", _split.Hitches.OrderByDescending(h => double.Parse(h[..h.IndexOf(' ')], System.Globalization.CultureInfo.InvariantCulture)).Take(5));
        return $"{frames.Count} frames, worst {frames[^1]:F1} ms, 99th {frames[(int)(frames.Count * 0.99)]:F1} ms, median {frames[frames.Count / 2]:F1} ms, {frames.Count(f => f > 16.7)} over 16.7 ms, {frames.Count(f => f > 20)} over 20 ms, {frames.Count(f => f > 25)} over 25 ms{(worst.Length > 0 ? ":\n      " + worst : "")}";
    }

    /// <summary>Each fold's frames in a line, printed together at the end.</summary>
    readonly List<string> _foldFrames = new();


    /// <summary>The stars in reach of home, each with those in reach of it and of home: a fold route's first and second legs.</summary>
    static IEnumerable<(int a, List<int> bs)> Legs(Galaxy g, int home, float reach)
    {
        var homeSide = new HashSet<int>(g.Neighbours(home, reach));
        return homeSide.Select(s => (a: s, bs: g.Neighbours(s, reach).Where(o => o != home && homeSide.Contains(o)).ToList())).Where(p => p.bs.Count > 0);
    }

    /// <summary>Whether a start has a fold route out of its star (<see cref="Legs"/>).</summary>
    static bool Route(Galaxy g, int home, float reach) => Legs(g, home, reach).Any();

    Spaceflight Flight => _game.Spaceflight;
    WorldManager Worlds => _game.Worlds;
    Galaxy Catalogue => Flight.Stars.Galaxy;

    IEnumerable<int> Scenario()
    {
        // A start with a route: two stars in the first fold drive's reach of the start's and of each other (no start is made to have one).
        if (WorldChoice.Tested.Having("two stars in the fold drive's first reach of the start's and of each other", p => Route(p.Galaxy, p.Star, Galaxy.JumpT1)).FirstOrDefault() is not { } world) yield break;
        // The min-spec stand-in plays at the stand-in's own settings (tests/minspec.cfg: the lowest, 1080p, vsync), as PopRoute's.
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, SettingsPath = _args.GetValueOrDefault("settings"), LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "fold-test-zones") };
        _rng = Rolls.From(_game.World.Seed);
        AddChild(_game);
        _drive = new Driver(_game);
        _pilot = _drive.Pilot;
        foreach (int x in _drive.UntilPlaying()) yield return x;
        SurfaceZone zone = _game.Zone;
        GD.Print($"world: {_game.World}{(_minSpec ? $"; min-spec stand-in: {MinSpec.Report}, lowest settings" : "")}");
        if (_minSpec)
        {
            Check((long)Process.GetCurrentProcess().ProcessorAffinity == 0x55, "the stand-in holds 4 cores (affinity read back)");
        }
        if (Trips > 0)
        {
            foreach (int x in LevelScenario()) yield return x;
            yield break;
        }
        _game.Mode = GameMode.Creative; // free power: the generators run on nothing, the drive still burns its crystal
        Harness.Spare(_game, "FoldTest's subject is the folds and what they leave, never the body on whatever world they reach (a lava world's air is 262 °C)");
        foreach (int x in _drive.Harness.Ship(v => _ship = v)) yield return x;
        foreach (int x in ClimbOut()) yield return x;
        if (!_game.InOrbit) yield break;

        // What is left at home: the bunker, the ground's bags and boxes, a bag of our own by the bunker, the wrecks in orbit.
        _game.Local.ChosenStar = -1;
        var homeLeft = Left();
        int home = Worlds.HomeStar;
        Check(Flight.FrameSeed(home) == Catalogue.SystemSeed(home), $"the start star's galaxy frame is its system's seed, as every star's is ({Flight.FrameSeed(home)}, its system's {Catalogue.SystemSeed(home)})");
        StartTiming(); // its markers in the scene before the counts are first taken
        foreach (int x in Settle()) yield return x;
        Levels baseline = Measure("in the start world's orbit, before any fold");
        // What the start world's orbit costs a frame by itself, held still: what a fold out of it starts from.
        StartTiming();
        foreach (int x in _drive.Wait(60 * 8)) yield return x;
        string still = FrameReport();
        GD.Print($"  frames in the start world's orbit, no fold: {still}");
        _foldFrames.Add($"start world's orbit, no fold: {still.Split(':')[0]}");

        float reach = (float)_ship.Power.JumpReach(Spaceflight.FoldDrive);
        List<int> nearHome = Catalogue.Neighbours(home, reach);
        // A and B at random, so that each leg is one jump: home to A, A to B, B back home.
        var legs = Legs(Catalogue, home, reach).OrderBy(_ => _rng.Next()).FirstOrDefault();
        if (!Check(legs.bs != null, $"two stars in reach of home and of each other ({nearHome.Count} in reach of home)")) yield break;
        int a = legs.a, b = legs.bs[_rng.Next(legs.bs.Count)];
        GD.Print($"route: home {Catalogue.Name(home)} ({home}) → A {Catalogue.Name(a)} ({a}) → B {Catalogue.Name(b)} ({b}) → home → A");
        // A targeted on the galaxy map, J, and J again while it spools: called off, nothing burnt.
        _ship.Power.ShieldsOn = false;
        foreach (int x in PickOnMap(a)) yield return x;
        if (Shooting) Shot("fold-1-map-route"); // the panel: route, LY, crystal, IN REACH and [J] FOLD
        int before = _ship.Storage.Count("fold-crystal");
        var said = new List<string>();
        void Hear(string text, Color _) => said.Add(text);
        _game.Said += Hear;
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        _game.Said -= Hear;
        Check(said.Count == 1 && said[0].StartsWith("SPOOLING ") && Flight.Jumping is { Now: Jump.Stage.Spool, Drive: Spaceflight.FoldDrive },
            $"J on a fitted ship: the readout shows the fold spooling ({(said.Count == 0 ? "nothing said" : string.Join(" | ", said))})");
        foreach (int x in _drive.Wait(90)) yield return x;
        bool spooled = Flight.Jumping is { Now: Jump.Stage.Spool, Drive: Spaceflight.FoldDrive };
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(spooled && Flight.Jumping.Now == Jump.Stage.Cancelled && !_ship.Power.Engaged(Spaceflight.FoldDrive) && _ship.Storage.Count("fold-crystal") == before,
            $"J spools the fold to the star targeted, and J again calls it off: {Flight.Jumping.Now}, {before - _ship.Storage.Count("fold-crystal")} crystal burnt");
        _game.Menu.Close();
        foreach (int x in _drive.Wait(10)) yield return x;

        foreach (int x in FoldTo(a)) yield return x;
        if (Flight.StarHere != a) yield break;
        if (Shooting)
        {
            // Nose to the star: its disc fills the middle of the view.
            foreach (int x in Face(N.Vector3.Normalize((_game.Orbit.Home.Centre - _ship.Body.InParentPosition.ToGodot()).ToNumerics()), 30)) yield return x;
            Image frame = GetViewport().GetTexture().GetImage();
            Color middle = frame.GetPixel(frame.GetWidth() / 2, frame.GetHeight() / 3);
            Check(middle.Luminance > 0.6f, $"the star fills the view ahead: {middle.Luminance:F2} bright above the console");
            Shot("fold-3-arrival-star");
            // The biggest of its worlds in the sky from here, where it is; then the star come from, picked, at its bearing.
            var biggest = _game.Orbit.Space.Drawn.OrderByDescending(d => d.Angular).First();
            GD.Print($"  (the worlds shot faces {biggest.Body.Name}, {2 * biggest.Angular * 180 / MathF.PI:F2}° across)");
            foreach (int x in Face(biggest.Direction.ToNumerics(), 30)) yield return x;
            Shot("fold-3-arrival-worlds");
            _game.Local.ChosenStar = home;
            foreach (int x in Face(Flight.LookToward(home).ToNumerics(), 30)) yield return x;
            Shot("fold-4-home-bearing");
            _game.Local.ChosenStar = -1;
        }
        // Something left at A: a crate set adrift beside the ship.
        Vector3 crateAt = _ship.Body.InParentPosition.ToGodot() + new Vector3(40f, 6f, 0f);
        _game.Orbit.Loot.Spill(Bill.Of(("iron-ore", 7), ("stone", 3)), crateAt, Claim.Sleepers, _game.Local);
        N.Vector3 crateOnStar = _game.Orbit.Home.ToGlobe(crateAt.ToNumerics()); // where it is in the star's own frame
        N.Vector3 starInZone = _game.Orbit.Home.Shift; // where the star stands in its zone's frame: the frame is the world's alone (T2.4)
        foreach (int x in Settle()) yield return x;
        Levels atA = Measure($"at {Catalogue.Name(a)}");
        // And a stranger's craft adrift there, claimed by the Freeholders (set down directly, after A's levels: it goes with A's zone).
        Structure drifter = _game.Zone.Data.Blueprint(_game.Zone.Data.Rules.Build.StarterBlueprint);
        drifter.Name = "Freeholder drifter";
        drifter.SetCore(drifter.Core.Value, drifter.Get(drifter.Core.Value), Claim.Of(Faction.Freeholders));
        Vessel.Spawn(_game.Orbit, drifter, (_ship.Body.InParentPosition.ToGodot() + new Vector3(-60f, 6f, 0f)).ToNumerics(), 0f, landed: false);
        GD.Print("  (set-up: a Freeholders' craft set adrift 60 m off the ship at A)");

        foreach (int x in FoldTo(b)) yield return x;
        if (Flight.StarHere != b) yield break;
        foreach (int x in Settle()) yield return x;
        Levels atB = Measure($"at {Catalogue.Name(b)}");
        Harness.Gathered(_game); // (up through its crossing and folded twice, at its controls)
        Level(atA, atB, "A to B");
        var crateRecord = Worlds.Ledger.Table.All.FirstOrDefault(r => r.Type == "container" && Worlds.Ledger.ZoneOf(r.Id)?.Anchor.System == Worlds.Profile.System(a).Root.Key);
        Check(crateRecord != null && crateRecord.Items == 10, $"what was left at A waits in the ledger, in A's zone, with its place ({crateRecord?.Id ?? "no record"} in {crateRecord?.ZoneId})");

        // Back to A from B: from another side than the first time, into the same frame.
        foreach (int x in FoldTo(a)) yield return x;
        if (Flight.StarHere != a) yield break;
        Lootable crate = _game.Orbit.Loot.All.FirstOrDefault(l => l.Storage.Contents["iron-ore"] == 7);
        float off = crate == null ? float.MaxValue : N.Vector3.Distance(_game.Orbit.Home.ToGlobe(crate.Position.ToNumerics()), crateOnStar);
        Check(crate != null && off < 0.5f && crate.Storage.Contents["stone"] == 3,
            $"back at A, the crate left there is put back where it was with what it held ({(crate == null ? "missing" : $"{off:F2} m off")})");
        float moved = N.Vector3.Distance(_game.Orbit.Home.Shift, starInZone), inZone = crate == null ? float.MaxValue : crate.Position.DistanceTo(crateAt);
        Check(crate != null && moved < 1f && inZone < 0.5f,
            $"back at A from B's side, its zone kept its frame: the star {moved:F0} m from where it stood in it, the crate {(crate == null ? "missing" : $"{inZone:F2} m")} from where it was left in it");
        Vessel theirs = _game.Orbit.Vessels.FirstOrDefault(v => v.Name == "Freeholder drifter");
        bool marked = theirs != null && _game.Visor.Markers().Any(m => m.Kind is "base" or "vessel" && m.Tag == theirs.Name.ToUpperInvariant());
        Check(theirs != null && !marked,
            $"back at A, the Freeholders' craft left there is put back still theirs: the visor doesn't mark it as yours ({(theirs == null ? "missing" : $"claim {theirs.Structure.Claim}")})");

        foreach (int x in FoldTo(home)) yield return x;
        if (Flight.StarHere != home) yield break;
        foreach (int x in Settle()) yield return x;
        Levels atHome = Measure($"round home's star, {Catalogue.Name(home)}");
        Level(atB, atHome, "B, A again, then home's star");
        bool same = SameAsLeft(homeLeft, out string changed);
        Check(same, $"home waited as it was left: {homeLeft.Count} holders, the same items and blocks in the same zones{changed}");

        // The warp on to the start world: its high orbit, its zones waking as they were.
        foreach (int x in Warp(_game.Place.Body)) yield return x;
        foreach (int x in Settle()) yield return x;
        Check(_game.Orbit == Worlds.FirstOrbit && _ship.Zone == _game.Orbit && _game.Survivor.Seated == _ship, "back in the start world's orbit, at the ship's controls");
        Check(OnlySky(_game.Orbit) && _game.Orbit.Space.Sun.Visible, "the orbit's own sky and sun are the ones shown again");
        foreach (int x in NoGlare("in the start world's orbit, warped to from home's star")) yield return x;
        Check(SameAsLeft(homeLeft, out changed), $"and everything left at home is there{changed}");
        Levels back = Measure("back in the start world's orbit");
        Level(baseline, back, "home, A, B, A again and home");

        // Down onto one of A's own worlds and back up, back to A's star, and home: nothing of A comes along. (Since T2.4 slice 1a it
        // comes after home and the start world, two folds and a warp later than it was, so the suit is topped up for it.)
        TopUpAir("for A's world, now after home and the start world");
        foreach (int x in FoldTo(a)) yield return x;
        if (Flight.StarHere != a) yield break;
        foreach (int x in AbroadWorld()) yield return x;
        if (Flight.StarHere != a || _game.Orbit.Home.Body != Flight.SystemHere.Star) yield break;
        foreach (int x in FoldTo(home)) yield return x;
        if (Flight.StarHere != home) yield break;
        foreach (int x in Settle()) yield return x;
        Level(atHome, Measure($"round home's star again, {Catalogue.Name(home)}"), "A's world, then home's star again");

        // A second sleeper left at A as the local sleeper folds home: A stays in play (checked as the fold arrives). What follows
        // runs at home as it always has.
        TopUpAir("for the two folds more");
        foreach (int x in FoldTo(a)) yield return x;
        if (Flight.StarHere != a) yield break;
        foreach (int x in _drive.Harness.AddSleeper(Worlds.WorldKeyOf(_game.Orbit), _ship.Body.InParentPosition.ToGodot() + new Vector3(0f, 20f, 40f), _ => { })) yield return x;
        foreach (int x in FoldTo(home)) yield return x;
        if (Flight.StarHere != home) yield break;

        // The fold drive taken out, a star targeted, J: the readout says NOT FITTED.
        Int3 drive = _ship.Structure.Cells().First(c => _ship.Structure.TypeOf(c.block).Id == "fold-drive-t1").pos;
        _game.Builder.Remove(_ship, drive);
        foreach (int x in _drive.Wait(5)) yield return x;
        var heard = new List<string>();
        void Heard(string text, Color _) => heard.Add(text);
        _game.Said += Heard;
        foreach (int x in PickOnMap(a)) yield return x;
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        _game.Said -= Heard;
        _game.Menu.Close();
        Check(_ship.Power.Range(Spaceflight.FoldDrive) == null && heard.LastOrDefault() == "NOT FITTED" && Flight.Jumping?.Running != true,
            $"J with the fold drive taken out: the readout says NOT FITTED ({(heard.Count == 0 ? $"nothing said; seated {_game.Survivor.Seated == _ship}, dead {_game.Suit.Dead}, pilot {_ship.Roles.Pilot ?? "none"}, flight {_ship.Flight != null}" : string.Join(" | ", heard))})");
    }

    /// <summary>A printed set-up: the suit's air full again, so a leg added to the trip doesn't run it out.</summary>
    void TopUpAir(string why)
    {
        _game.Suit.Vitals.Oxygen = _game.Suit.Sim.OxygenCapacity;
        GD.Print($"  (set-up: the suit's air topped up {why})");
    }

    // ---- A world out among the stars -------------------------------------------------------------

    /// <summary>
    /// A warp from the star here to the nearest of its worlds the Skiff can lift off, down through its crossing onto its
    /// ground and back up, and a warp back to the star: the world is the system's own, made from its seed and the rules.
    /// </summary>
    IEnumerable<int> AbroadWorld()
    {
        StarSystem system = Flight.SystemHere;
        WorldManager.SystemInPlay away = Flight.YourSystem;
        string star = Catalogue.Name(Flight.StarHere);
        // Light enough to lift off with the Skiff's jets, and near: a rocky world first, a moon if there is none.
        bool Light(Orbiter o) => o.Spec is { HighGravity: false } && o.Spec.GravityScale <= _game.Surface.Spec.GravityScale * 1.05f;
        Orbiter world = system.Bodies.Where(o => o.Kind == OrbiterKind.Planet && Light(o)).OrderBy(o => Flight.Route(o).Au).FirstOrDefault()
            ?? system.Bodies.Where(o => o.Kind == OrbiterKind.Moon && Light(o)).OrderBy(o => Flight.Route(o).Au).FirstOrDefault();
        if (!Check(world != null, $"{star} has a world the Skiff can land on and lift off ({system.Bodies.Count(o => o.Spec != null)} with ground)")) yield break;
        string name = Charts.Tidy(world.Name);
        GD.Print($"-- warp to {name}, a world of {star}: {world.Kind}, {world.Spec.Archetype}, {world.Spec.WidthMeters / 1000:F0} km, {world.Spec.GravityScale:F2} g, {(world.Spec.Airless ? "airless" : "air")} --");
        foreach (int x in Warp(world)) yield return x;
        OrbitZone orbit = _game.Orbit;
        Celestial c = WorldManager.CelestialOf(orbit, world);
        if (!Check(orbit == Worlds.OrbitOf(world) && c != null && away.Orbits.Contains(orbit) && Flight.YourSystem == away,
                $"arrived in {name}'s orbit, a zone of {star}'s system ({orbit.Name})")) yield break;
        foreach (int x in NoGlare($"in {name}'s orbit, warped to from {star}'s high orbit")) yield return x;
        foreach (int x in _drive.Harness.UntilUp(orbit, c)) yield return x;
        if (!Check(_game.Spaceflight.Here == c && c.Ready && c.Surface.Arrived, $"{name}'s globe and ground are up")) yield break;

        // Down: upright over it, sinking at a pace it can stop from, till the crossing hands it to the ground.
        foreach (int x in _drive.Harness.Descend(c, _ship)) yield return x;
        SurfaceZone surface = c.Surface;
        if (!Check(_game.Zone == surface && _ship.Zone == surface && _game.Survivor.Seated == _ship && Flight.Crossings[^1].Audit.Count == 0,
                $"down through its crossing onto {name}'s ground, seated, nothing lost ({_game.Zone.Name})")) yield break;
        // On dry land, flat: the nearest such ground to where it came down, however much of the world is sea.
        Vector3 under = _ship.Body.InParentPosition.ToGodot(), pad = under;
        int rings = (int)(surface.Planet.Width / 2 / 300);
        if (!Check(Enumerable.Range(0, rings + 1).Any(k => OrbitTest.Flat(surface, under, k == 0 ? 40f : 300f * k, out pad)), $"{name} has dry, level ground to land on")) yield break;
        GD.Print($"  (the landing spot: {pad}, {pad.DistanceTo(under with { Y = pad.Y }):F0} m from where it came down)");
        foreach (int x in _drive.Harness.Land(_ship, pad)) yield return x;
        Check(_ship.Controller?.Frozen == true && !_game.Suit.Dead, $"landed on {name} on its gear, the sleeper alive ({_ship.AboveGround:F1} m up, {((_ship.Body.InParentPosition.ToGodot() - pad) with { Y = 0f }).Length():F0} m from the spot, the suit's air {_game.Suit.OxygenShare:P0})");

        // The world is the one in A's system, by its own rules; nothing of home's world shows.
        PlanetSurface.World.PlanetWorld start = _game.Surface.Planet, here = surface.Planet;
        Check(surface.Body == world && surface.Spec == world.Spec && here != start && away.Zones.Contains(surface),
            $"its ground is {star}'s {name}, made from its own seed: {surface.Spec.Archetype} {surface.Spec.Seed:x}, {here.Width / 1000:F0} km (the start world {start.Spec.Archetype} {start.Spec.Seed:x})");
        float g = surface.Physics.Zone.Strength, wantG = _game.Surface.Physics.Zone.Strength * surface.Spec.GravityScale / _game.Surface.Spec.GravityScale;
        Check(MathF.Abs(g - wantG) < 0.02f, $"its gravity from its own size: {g:F2} m/s² ({surface.Spec.GravityScale:F2} g; the start world {_game.Surface.Physics.Zone.Strength:F2})");
        bool airless = here.Sky.Density < SurfaceWeather.NoAir;
        SurvivalVitals.Model.Pos suitAt = _game.Suit.Sim.Player.Position;
        double feltO2 = _game.Suit.World(suitAt, _game.Suit.Sim.Time).OxygenPercent, ownO2 = surface.Outside(suitAt, _game.Suit.Sim.Time, out _).OxygenPercent;
        Check(airless == world.Spec.Airless && feltO2 == ownO2 && (!airless || feltO2 <= 0),
            $"its air its own: {(airless ? "none, the suit sealed against space" : $"density {here.Sky.Density:F2}")}, the suit feeling its {feltO2:F1}% oxygen (the world's {ownO2:F1}%)");
        int creatures = surface.Wildlife?.Sim?.Creatures.Count ?? 0;
        bool barren = here.Flora?.Book?.Barren ?? true;
        Check(here.Flora != start.Flora && (!airless || barren && creatures == 0),
            $"{(barren ? "barren" : "alive")} by its own rules: {creatures} creatures{(airless ? ", none on a world with no air" : "")}");
        Check(!_game.Surface.Visible && Driver.Parked(_game.Surface) && Worlds.HomeParked, "the start world waits parked: out of processing, hidden");
        string rolled = WorldsTest.RollRead(surface, out bool own, out string key), home = WorldsTest.RollRead(_game.Surface, out _, out string homeKey);
        Check(own && key != homeKey, $"its flora and fauna from its own roll (T2.4), read apart from the start world's: {rolled}; {home}");
        OnlyHere(surface, $"on {name}");
        if (Shooting) Shot("fold-5-foreign-landed");
        foreach (int x in HandsAbroad(name)) yield return x;

        // Back up, and back to the star.
        foreach (int x in Climb()) yield return x;
        if (!Check(_game.Orbit == orbit && Flight.Band >= 1f, $"up off {name} into its orbit, clear of the band")) yield break;
        foreach (int x in Warp(system.Star)) yield return x;
        Check(_game.Orbit.Home.Body == system.Star && Flight.YourSystem == away && away.Orbits.Contains(_game.Orbit), $"back round {star}'s star, in its own zone ({_game.Orbit.Name})");
    }

    /// <summary>Out of the seat onto a world at another star: the suit feels its air, a pistol and the tool work on a hull and the tool on its ground, a raider fires into its own shots, it is built on; and back in.</summary>
    IEnumerable<int> HandsAbroad(string name)
    {
        string on = $"on {name}, at another star";
        GD.Print($"-- hands {on} --");
        foreach (int x in _drive.Harness.StepOut(_ship, 9f)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
        if (!Check(_game.Survivor.Seated == null && _game.Survivor.Zone == _game.Zone, $"{on}: out of the seat onto its ground")) yield break;
        OffWorld.SuitReadsHere(_game, on);
        foreach (int x in OffWorld.OnHull(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.Gathers(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.RaiderFires(_game, _drive, _rng, _game.Survivor.WorldFeet - _ship.Body.InParentPosition.ToGodot(), on)) yield return x;
        foreach (int x in OffWorld.Builds(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.ViewReadsHere(_game, _drive, on)) yield return x;
        foreach (int x in _pilot.Board(_ship)) yield return x;
        Check(_game.Survivor.Seated == _ship, $"{on}: back in the ship's seat");
    }

    /// <summary>
    /// A star's glare stays at its high orbit (owner: "it's a problem if it follows us when we leave"): from a world's orbit
    /// the sky's sun is as big as the star stands from here, and space across the view, side-on to the sun, is dark.
    /// </summary>
    IEnumerable<int> NoGlare(string where)
    {
        OrbitZone here = _game.Orbit;
        double days = here.Days;
        D3 eyeGlobe = D(here.Home.ToGlobe(_game.Camera.GlobalPosition.ToNumerics()));
        Sighting star = here.Home.Seen.See(here.Home.Seen.Star, days, eyeGlobe, here.Home.Orient(days));
        float radius = (float)((ShaderMaterial)here.Space.Environment.Sky.SkyMaterial).GetShaderParameter("sun_radius");
        double rule = PlanetSurface.SunRule.Angle(here.Home.Seen, star.Distance);
        Check(MathF.Abs(radius / star.Angular - 1f) < 0.02f && Math.Abs(radius / rule - 1.0) < 0.02, $"{where}: the sky's sun {2 * radius * 180 / MathF.PI:F2}° across, as the star stands from here and as big as the rule gives a {here.Home.Seen.Kind} from {star.Distance / 1000:F0} km ({2 * rule * 180 / Math.PI:F2}°)");
        if (!Shooting) yield break;
        Vector3 sun = (here.Home.Turn.ToBasis() * here.Space.ToSun).Normalized(), toWorld = (here.Home.Centre - _ship.Body.InParentPosition.ToGodot()).Normalized();
        Vector3 side = sun.Cross(toWorld).LengthSquared() > 1e-4f ? sun.Cross(toWorld).Normalized() : sun.Cross(Vector3.Up).Normalized();
        foreach (int x in Face(side.ToNumerics(), 30)) yield return x;
        Image frame = GetViewport().GetTexture().GetImage();
        float lit = Enumerable.Range(1, 5).Average(k => frame.GetPixel(frame.GetWidth() * k / 6, frame.GetHeight() / 4).Luminance);
        Check(lit < 0.3f, $"{where}: space side-on to the sun is dark, no glare carried over ({lit:F2} bright across the view)");
        Shot($"fold-6-no-glare-{(here == Worlds.FirstOrbit ? "home" : "abroad")}");
    }

    /// <summary>The ship's fuel as the console has it: generator fuel, the capacitor, the jump fuels.</summary>
    string Fuel() => $"generator fuel {_ship.Power.FuelUnits:F0} units, capacitor {_ship.Power.ChargeMJ:F1} of {_ship.Power.CapacityMJ:F0} MJ, supply {_ship.Power.Supply:P0}, "
        + $"{_ship.Storage.Count("warp-cell")} warp cells, {_ship.Storage.Count("fold-crystal")} fold crystal";

    /// <summary>
    /// The galaxy map opened and a star clicked on it, through the game's own mouse: the one jump target (section 8 item
    /// 16). Where another star stands under the cursor too, in closer and again.
    /// </summary>
    IEnumerable<int> PickOnMap(int star)
    {
        _game.Menu.OpenMap(Slice.Ui.MapLevel.Galaxy);
        foreach (int x in _drive.Wait(20)) yield return x;
        Controls c = _game.Controls;
        Slice.Ui.MapLevels levels = _game.Menu.Root.Map.Levels;
        for (int tries = 0; tries < 5 && Flight.Target?.Star != star && levels.ScreenOf(star) is Vector2 at; tries++)
        {
            if (tries > 0)
            {
                c.Mouse = at;
                c.Wheel = -1;
                foreach (int x in _drive.Wait(10)) yield return x;
                if (levels.ScreenOf(star) is not Vector2 closer) break;
                at = closer;
            }
            c.Mouse = at;
            yield return 0;
            c.PrimaryPressed = c.Primary = true;
            yield return 0;
            c.Primary = false;
            c.PrimaryReleased = true;
            foreach (int x in _drive.Wait(6)) yield return x;
        }
        Check(Flight.Target?.Star == star && Flight.Target.Body == null, $"on the galaxy map, {Catalogue.Name(star)} clicked is the one jump target ({(Flight.Target?.Star is int t and >= 0 ? Catalogue.Name(t) : "none")})");
    }

    /// <summary>A warp in the system here, spooled and waited through.</summary>
    IEnumerable<int> Warp(Orbiter to)
    {
        GD.Print($"-- the warp to {Charts.Tidy(to.Name)} ({Flight.Route(to).Cells} cells; {Fuel()}) --");
        foreach (int x in _drive.Harness.WarpSpeed(_ship, to)) yield return x;
        string refused = Flight.Warp(to);
        if (!Check(refused == null, $"the warp to {Charts.Tidy(to.Name)} spools ({refused ?? $"{Flight.Jumping.Distance:F2} AU"})")) yield break;
        foreach (int x in _drive.Harness.UntilJumped()) yield return x;
        Check(Flight.Jumping.Now == Jump.Stage.Done && Flight.Jumping.Audit.Count == 0, $"the warp arrived ({Flight.Jumping.Now}{(Flight.Jumping.Trouble != null ? ", " + Flight.Jumping.Trouble : "")}; the ledger {(Flight.Jumping.Audit.Count == 0 ? "clean" : string.Join("; ", Flight.Jumping.Audit))})");
    }

    // ---- Up to orbit -----------------------------------------------------------------------------

    IEnumerable<int> ClimbOut()
    {
        GD.Print("-- up to orbit --");
        foreach (int x in _drive.Harness.Board(_ship)) yield return x;
        if (!Check(_game.Survivor.Seated == _ship, "at the ship's controls")) yield break;
        if (!Check(_ship.Stats?.LiftMargin > 0f, $"it can lift off this world: {_ship.Stats?.LiftMargin:F0} kN to spare")) yield break;
        foreach (int x in Climb()) yield return x;
    }

    /// <summary>Straight up off the ground into orbit, on clear of the band, and stopped there.</summary>
    IEnumerable<int> Climb()
    {
        string from = _game.Zone.Name;
        if (!Check(_ship.Powered && (_ship.Power.FuelUnits > 0 || _ship.Power.ChargeMJ > 0), $"fuelled to climb off {from}: {Fuel()}")) yield break;
        int ticks = 0;
        foreach (int x in _drive.Harness.Climb(() => { if (!_game.InOrbit) ticks++; })) yield return x;
        Check(_game.InOrbit, _game.InOrbit ? $"the climb off {from} crossed into orbit after {ticks / 60f:F0} s (lift margin {_ship.Stats?.LiftMargin:F0} kN; {Fuel()})"
            : $"NO CLIMB: off {from} the Skiff didn't reach orbit in {ticks / 60f:F0} s, {_ship.Body.InParentPosition.ToGodot().Y:F0} m up ({(_ship.Powered ? "powered" : "no power")}; {Fuel()})");
    }

    // ---- A fold ----------------------------------------------------------------------------------

    IEnumerable<int> FoldTo(int star)
    {
        int from = Flight.StarHere;
        SurfaceZone left = _game.Zone;
        bool leftAbroad = Flight.YourSystem != Worlds.Home;
        var leftZones = leftAbroad ? Flight.YourSystem.Zones.ToList() : new List<SurfaceZone>();
        // Another connected sleeper's world among them, found before the fold (freed, it couldn't be asked after).
        SurfaceZone held = _game.Sleepers.Where(s => s != _game.Local && s.Connected).Select(s => s.Body.Zone).FirstOrDefault(leftZones.Contains);
        string heldName = held == null ? "" : held.Name;
        float ly = Flight.LightYearsTo(star);
        int crystal = _ship.Storage.Count("fold-crystal");
        Bill hold = _ship.Storage.Contents.Clone();
        GD.Print($"-- fold: {Catalogue.Name(from)} → {Catalogue.Name(star)}, {ly:F1} LY --");
        _ship.Power.ShieldsOn = false;
        Harness.Charge(_ship);
        // The owner's flow: the galaxy map open, the star clicked, J.
        foreach (int x in PickOnMap(star)) yield return x;
        string fault = Flight.FoldFault(_ship, star);
        if (!Check(fault == null, $"the fold drive can make it: {fault ?? "IN REACH"} ({Flight.CrystalTo(star)} fold crystal for {ly:F1} LY, {_ship.Power.Range(Spaceflight.FoldDrive)?.Reach:F0} LY on the gauge; {Fuel()})")) yield break;
        int folds = Flight.Folds.Count();
        StartTiming();
        foreach (int x in _drive.Tap(Key.J)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        _game.Menu.Close();
        if (!Check(Flight.Jumping is { Running: true, Drive: Spaceflight.FoldDrive }, $"J: the fold drive spools ({_ship.Power.SpoolLeft:F0} s)")) yield break;
        int ticks = 0, unpowered = 0;
        bool tunnelShot = false;
        double leastSupply = 1;
        foreach (int x in Harness.Jumping(Flight.Jumping))
        {
            ticks++;
            if (Shooting && !tunnelShot && Flight.Jumping.Holding && Flight.Jumping.InTunnel > 1.0)
            {
                tunnelShot = true;
                Shot("fold-2-tunnel");
            }
            leastSupply = Math.Min(leastSupply, _ship.Power.Supply);
            if (!_ship.Powered) unpowered++;
            yield return x;
        }
        GD.Print($"    (the Skiff's power through it: least supply {leastSupply:P0}, {unpowered} ticks unpowered; {Fuel()})");
        for (int i = 0; i < 120; i++) yield return 0; // a couple of seconds after, the arrival's settling in
        string frames = FrameReport();
        if (!Check(Flight.Folds.Count() > folds, $"the fold arrived after {ticks / 60f:F1} s ({Flight.Jumping.Now}{(Flight.Jumping.Trouble != null ? ", " + Flight.Jumping.Trouble : "")})")) yield break;
        Jump made = Flight.Folds.Last();
        GD.Print($"  frames through the fold: {frames}\n    {made.InTunnel:F1} s in the tunnel, longest setting-up tick {made.LongestStepMs:F1} ms ({made.LongestStep}), worst arrival tick {Flight.WorstArrivalMs:F1} ms");
        _foldFrames.Add($"{Catalogue.Name(from)} → {Catalogue.Name(star)}: {frames.Split(':')[0]}");
        OrbitZone here = _game.Orbit;
        StarSystem system = Flight.SystemHere;

        // The right star, and its own system.
        Check(Flight.StarHere == star && Flight.Stars.Here == star && here.Home.Body == system.Star && !here.HasGlobe && _game.SleepersFaction.Charts.Visited.Contains(system.Root.Key),
            $"arrived round {Catalogue.Name(star)}: the space round its star, its sky and the charts agree");
        StarSystem catalogue = StarSystem.Of(Catalogue, star, Worlds.Profile.Carried(star));
        Check(system.StarKey == Catalogue.SystemSeed(star) && Same(system, catalogue), $"its system is the catalogue star's own, built again from its seed the same: {Describe(system)}");
        Check(system.Bodies.Count(o => o.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant or OrbiterKind.Moon) >= 8
              && system.Bodies.Any(o => o.Spec is { HighGravity: true } && Planets.Gen.DepositField.DriveKinds(o.Spec).Contains(Planets.Gen.DepositKind.Crystal)),
            "with at least 8 worlds and a high-gravity world holding fold fuel");

        // Where it arrives: the star's high orbit, facing it, its worlds where the model has them.
        Vector3 ship = _ship.Body.InParentPosition.ToGodot(), toStar = here.Home.Centre - ship;
        float high = Flight.HighOrbit(here, here.Home);
        float forward = MathX.Rotate(_ship.Body.InParentRotation, -N.Vector3.UnitZ).ToGodot().Dot(toStar.Normalized());
        Check(Math.Abs(toStar.Length() / high - 1f) < 0.02f && high > system.Star.Radius * 1.2 && forward > 0.99f,
            $"clear of the star at its high orbit, {toStar.Length() / 1000f:F0} km from its centre ({toStar.Length() / system.Star.Radius:F1} of its radii), nose to it ({forward:F3})");
        double worst = 0;
        string worstBody = "";
        double days = here.Days;
        D3 eyeGlobe = D(here.Home.ToGlobe(_game.Camera.GlobalPosition.ToNumerics()));
        foreach (var (body, direction, _) in here.Space.Drawn)
        {
            D3 d = here.Home.Seen.See(body, days, eyeGlobe, here.Home.Orient(days)).Direction;
            double angle = Angle(direction.ToNumerics(), N.Vector3.Transform(new N.Vector3((float)d.X, (float)d.Y, (float)d.Z), here.Home.Turn));
            if (angle > worst) (worst, worstBody) = (angle, body.Name);
        }
        Check(here.Space.Drawn.Any() && worst < 0.5, $"every world is drawn where the model has it this moment: {here.Space.Drawn.Count()} bodies, worst {worst:F3}° ({worstBody})");
        // The star itself: the sky's sun where the star is from the eye, its disc as big as it stands there (a compact star's
        // no smaller than the least size every view draws a body at, StarSystem.LeastAngular).
        Vector3 eye = _game.Camera.GlobalPosition, sun = here.Home.Turn.ToBasis() * here.Space.ToSun;
        double sunOff = Angle(sun.ToNumerics(), (here.Home.Centre - eye).Normalized().ToNumerics());
        float radius = (float)((ShaderMaterial)here.Space.Environment.Sky.SkyMaterial).GetShaderParameter("sun_radius");
        float wantRadius = MathF.Max(MathF.Asin((float)system.Star.Radius / here.Home.Centre.DistanceTo(eye)), StarSystem.LeastAngular);
        Check(sunOff < 0.5 && MathF.Abs(radius / wantRadius - 1f) < 0.01f, $"the sky's sun stands where the star is ({sunOff:F3}° off), its disc {2 * radius * 180 / MathF.PI:F2}° across as the {system.Kind} is from here ({2 * wantRadius * 180 / MathF.PI:F2}°)");

        // The star left behind, a point in this sky at its true bearing: in the catalogue as baked from here, and as the sky's own uniforms draw it.
        N.Vector3 truth = N.Vector3.Normalize(Catalogue.Stars[from].Position - Catalogue.Stars[star].Position);
        double bearing = Angle(Flight.Stars.View.Direction[from], truth);
        var material = (ShaderMaterial)here.Space.Environment.Sky.SkyMaterial;
        Basis turn = (Basis)material.GetShaderParameter("star_turn"), sky = Basis.FromEuler(here.Space.Environment.SkyRotation);
        Vector3 drawn = sky * (turn.Inverse() * new Vector3(truth.X, truth.Y, truth.Z));
        double inWorld = Angle(Flight.LookToward(from).ToNumerics(), drawn.ToNumerics());
        Check(bearing < 0.01 && inWorld < 0.05 && Flight.Stars.View.Shown[from] > 0f,
            $"{Catalogue.Name(from)} is a point in this sky at its true bearing ({bearing:F4}° in the sky baked here, the map's look {inWorld:F3}° off the sky's own, brightness {Flight.Stars.View.Shown[from]:F3})");

        // Fold crystal, one a light year; the sleeper and the hold came too.
        int burnt = crystal - _ship.Storage.Count("fold-crystal");
        Check(burnt == (int)Math.Ceiling(ly - 1e-9) && made.Burnt == burnt, $"fold crystal spent one a light year: {burnt} for {ly:F1} LY");
        hold = hold.Minus(Bill.Of(("fold-crystal", burnt)));
        Check(_game.Survivor.Seated == _ship && _game.Survivor.Zone == here && _ship.Zone == here && Handover.WorldsHolding(_game.Survivor.Body, Zones().ToArray()) == 1
              && _ship.Storage.Contents.All(kv => hold[kv.Key] == kv.Value) && hold.All(kv => _ship.Storage.Count(kv.Key) == kv.Value),
            "the sleeper came along in the seat, in the one zone's world, and everything in the hold with them");
        Check(made.Audit.Count == 0, $"the ledger's audit of the fold is clean{(made.Audit.Count > 0 ? ": " + string.Join("; ", made.Audit) : "")}");

        // Nothing of the old system carries over.
        if (held != null)
        {
            int kept = leftZones.Count(z => IsInstanceValid(z) && z.IsInsideTree());
            bool running = IsInstanceValid(held) && Worlds.Systems.Any(s => s.Zones.Contains(held)) && !Driver.Parked(held);
            Check(kept == leftZones.Count && running,
                $"a sleeper left at the star folded from keeps its system in play: {kept} of its {leftZones.Count} zones kept, their world {heldName} {(running ? "running" : "not running")}");
        }
        else if (leftAbroad) Check(leftZones.All(z => !IsInstanceValid(z) || !z.IsInsideTree()), $"the system left is freed: its {leftZones.Count} zones out of the scene");
        else Check(Driver.Parked(left) && !left.Visible && Worlds.HomeParked == (star != Worlds.HomeStar), "the start system waits parked: out of processing, hidden");
        OnlyHere(here, $"round {Catalogue.Name(star)}");
        Check(here.Physics.Zone.Strength == 0f && (Vector4)RenderingServer.GlobalShaderParameterGet("weather_wind") == Vector4.Zero, "no gravity and no wind out here");
        string readout = Flight.FlightLine(_ship);
        Check(!readout.Contains("THIS WORLD") && !readout.Contains("YOUR WORLD"), $"the flight readout names what is near by this system's names: {readout}");
        N.Vector3 v0 = _ship.Body.InParentVelocity;
        _game.Controls.Hold(Key.W);
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Controls.ReleaseAll();
        float pushed = N.Vector3.Dot(_ship.Body.InParentVelocity - v0, N.Vector3.Normalize((here.Home.Centre - _ship.Body.InParentPosition.ToGodot()).ToNumerics()));
        Check(pushed > 1f, $"the controls fly the ship here: a second of thrust, {pushed:F1} m/s toward the star");
        foreach (int x in _pilot.Stop()) yield return x;
    }

    static D3 D(N.Vector3 v) => new(v.X, v.Y, v.Z);

    // ---- Shots, when there is a window ---------------------------------------------------------

    static bool Shooting => DisplayServer.GetName() != "headless";

    /// <summary>The last frame drawn, to the worktree's scratchpad (looked at before they are sent).</summary>
    void Shot(string name)
    {
        string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "scratchpad", "fold", "shots"));
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, $"{name}{(_minSpec ? "-minspec" : "")}.png");
        Error err = GetViewport().GetTexture().GetImage().SavePng(file);
        if (_split != null) _split.Skip = true; // the frame that read the picture back and wrote it out is the test's, not the game's
        GD.Print(err == Error.Ok ? $"  shot {file}" : $"  could not save {file}: {err}");
    }

    /// <summary>The ship turned and held still, its nose along a direction (for a shot), for a few ticks to settle.</summary>
    IEnumerable<int> Face(N.Vector3 forward, int ticks)
    {
        Vector3 up = MathF.Abs(forward.Y) > 0.95f ? Vector3.Back : Vector3.Up;
        Quaternion q = Basis.LookingAt(forward.ToGodot(), up).GetRotationQuaternion();
        for (int i = 0; i < ticks; i++)
        {
            _ship.Body.InParentRotation = new N.Quaternion(q.X, q.Y, q.Z, q.W);
            _ship.Body.InParentVelocity = N.Vector3.Zero;
            _ship.Body.InParentAngularVelocity = N.Vector3.Zero;
            _ship.Binding.Teleport();
            yield return 0;
        }
    }
    // ---- What was left -----------------------------------------------------------------------

    /// <summary>Everything held at home but the sleeper and the ship (and what rides it): id, zone, items, blocks.</summary>
    Dictionary<string, (WorldKey Zone, int Items, int Blocks)> Left()
    {
        // A bag of our own by the bunker's way out.
        _game.Surface.Loot.Spill(Bill.Of(("stone", 5)), _game.Start + new Vector3(3f, 1f, 3f), Claim.Sleepers, _game.Local);
        return Home();
    }

    Dictionary<string, (WorldKey Zone, int Items, int Blocks)> Home() => Worlds.Holders()
        .Where(h => h.Type != "sleeper" && h.Ship == null && h.Zone.Kind == WorldKind.Anchored && h.Zone.Anchor.System == Worlds.HomeSystem.Root.Key && h.Id != IdOfShip())
        .ToDictionary(h => h.Id, h => (h.Zone, h.Items.Total, h.Blocks));

    string IdOfShip() => Worlds.Holders().FirstOrDefault(h => h.Type == "structure" && h.Name == _ship.Name && h.Blocks == _ship.Structure.Count).Id;

    bool SameAsLeft(Dictionary<string, (WorldKey Zone, int Items, int Blocks)> left, out string changed)
    {
        var now = Home();
        var diff = left.Where(kv => !now.TryGetValue(kv.Key, out var n) || n != kv.Value).Select(kv => $"{kv.Key} {kv.Value} now {(now.TryGetValue(kv.Key, out var n) ? n.ToString() : "gone")}")
            .Concat(now.Keys.Except(left.Keys).Select(k => $"{k} new")).ToList();
        changed = diff.Count == 0 ? "" : ": " + string.Join(", ", diff.Take(5));
        return diff.Count == 0;
    }

    // ---- Levels ------------------------------------------------------------------------------

    sealed record Levels(string Where, int Nodes, int StarNodes, int HeldNodes, int Objects, int Bodies, long Managed, long Static, long Textures, long Video);

    IEnumerable<int> Settle()
    {
        // A near moon's world still building on a worker would be missing from this reading and in the next: 127 MB that nothing left behind.
        for (int i = 0; i < 60 * 180 && Zones().Any(z => z.Making && z.Made == null && z.BuildFault == null); i++) yield return 0;
        for (int i = 0; i < 30; i++) yield return 0;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        // What the finalizers let go of (a mesh's, a texture's data) the engine frees on the main thread over the next frames:
        // static memory is read after them, as WarpTest's (read at once, it counted all of it); twice, for what the first let go of.
        for (int i = 0; i < 10; i++) yield return 0;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        for (int i = 0; i < 20; i++) yield return 0;
    }

    Levels Measure(string where)
    {
        // The space round a star (any body with no ground): its own nodes go with its system's bodies, counted apart.
        int star = Zones().OfType<OrbitZone>().Where(o => !o.HasGlobe).Sum(o => o.FindChildren("*", "", true, false).Count + 1);
        // The view's held models, each made the first time its item is in hand and kept (Hands.Held): the sleeper's, not a world's.
        int held = _game.Hands?.FindChildren("*", "", true, false).Count ?? 0; // (none on a start screen)
        // And the sleepers': one woken on the way stays in the game, asleep where they were left, and is no world's.
        int sleepers = Zones().Sum(z => z.Physics?.Bodies.Count(b => b.Kind == BodyKind.Player) ?? 0);
        // And the ground's spare mesh nodes, empty, kept by each world for its next chunks (as many as it ever drew at once, at most).
        int spare = Zones().Sum(z => z.Streamer?.SpareMeshes ?? 0);
        var l = new Levels(where, (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount) - spare, star, held, (int)Performance.GetMonitor(Performance.Monitor.ObjectCount),
            Zones().Sum(z => z.Physics?.Bodies.Count(b => b.Kind != BodyKind.Player) ?? 0), GC.GetTotalMemory(false), (long)Performance.GetMonitor(Performance.Monitor.MemoryStatic),
            (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed), (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed));
        GD.Print($"  levels {where}: {l.Nodes} nodes ({l.StarNodes} the star's zone, {l.HeldNodes} the view's hands) and {spare} spare for the ground's chunks, {l.Objects} objects, {l.Bodies} physics bodies and {sleepers} sleepers', {l.Managed >> 20} MB managed, {l.Static >> 20} MB static, {l.Textures >> 20} MB textures, {l.Video >> 20} MB video");
        return l;
    }

    /// <summary>
    /// A swap leaves things level: what isn't the star zone's own or the view's held models counts the same; memory and textures
    /// grow by no more than a little (back home from out among the stars they drop by that system's own sky and far looks: 30 MB of
    /// textures).
    /// </summary>
    void Level(Levels was, Levels now, string swap)
    {
        int nodes = (now.Nodes - now.StarNodes - now.HeldNodes) - (was.Nodes - was.StarNodes - was.HeldNodes);
        long managed = now.Managed - was.Managed, statics = now.Static - was.Static, textures = now.Textures - was.Textures;
        Check(Math.Abs(nodes) <= 40 && now.Bodies == was.Bodies && managed < 96L << 20 && statics < 96L << 20 && textures < 24L << 20,
            $"{swap}: level after the swap: {nodes:+0;-0;0} nodes outside the star's zone, bodies {was.Bodies} → {now.Bodies}, managed {managed / 1048576.0:+0.0;-0.0} MB, static {statics / 1048576.0:+0.0;-0.0} MB, textures {textures / 1048576.0:+0.0;-0.0} MB");
    }

    IEnumerable<SurfaceZone> Zones() => _drive.Zones.Where(z => IsInstanceValid(z) && z.IsInsideTree());

    /// <summary>One environment is shown, and it is this zone's own.</summary>
    bool OnlySky(Node zone)
    {
        var shown = _game.FindChildren("*", "WorldEnvironment", true, false).OfType<WorldEnvironment>().Where(w => Driver.InDrawnWorld(w) && w.Environment != null).ToList();
        return shown.Count == 1 && zone.IsAncestorOf(shown[0]);
    }

    /// <summary>Nothing of another zone shows or plays here: one sky, this zone's own; no other light; no other sound.</summary>
    void OnlyHere(SurfaceZone here, string where)
    {
        Check(OnlySky(here), $"{where}: one sky, this zone's own, every other environment off");
        var lights = Lit().Where(l => !here.IsAncestorOf(l)).Select(l => l.GetPath().ToString()).ToList();
        Check(lights.Count == 0, $"{where}: no light of another zone shines here{(lights.Count > 0 ? ": " + string.Join(", ", lights.Take(4)) : "")}");
        Node tunnel = _game.GetNodeOrNull("Jump"); // the jump's own tunnel sound, fading out
        var sounds = Playing().Where(n => !here.IsAncestorOf(n) && !_game.Audio.IsAncestorOf(n) && !_ship.Drawn.IsAncestorOf(n) && tunnel?.IsAncestorOf(n) != true).Select(n => n.GetPath().ToString()).ToList();
        Check(sounds.Count == 0, $"{where}: no sound of another zone plays on{(sounds.Count > 0 ? ": " + string.Join(", ", sounds.Take(4)) : "")}");
    }

    IEnumerable<DirectionalLight3D> Lit() => _game.FindChildren("*", "DirectionalLight3D", true, false).OfType<DirectionalLight3D>()
        .Where(l => Driver.InDrawnWorld(l) && l.IsVisibleInTree() && l.LightEnergy > 0f && l.SkyMode != DirectionalLight3D.SkyModeEnum.SkyOnly);

    IEnumerable<Node> Playing() => _game.FindChildren("*", "", true, false).Where(n => n is AudioStreamPlayer { Playing: true } or AudioStreamPlayer2D { Playing: true } or AudioStreamPlayer3D { Playing: true });

    // ---- The model ---------------------------------------------------------------------------

    /// <summary>Two builds of a system are the same: every body, its kind, orbit, size and world.</summary>
    static bool Same(StarSystem x, StarSystem y)
    {
        if (x.Bodies.Count != y.Bodies.Count || x.Luminosity != y.Luminosity) return false;
        for (int i = 0; i < x.Bodies.Count; i++)
        {
            Orbiter p = x.Bodies[i], q = y.Bodies[i];
            if (p.Kind != q.Kind || p.Orbit != q.Orbit || p.Radius != q.Radius || p.Anchor != q.Anchor || p.Spec?.Archetype != q.Spec?.Archetype || p.Spec?.WidthKm != q.Spec?.WidthKm) return false;
        }
        return true;
    }

    static string Describe(StarSystem s) =>
        $"L {s.Luminosity:0.###}, {s.Bodies.Count(b => b.Kind == OrbiterKind.Planet)} rocky, {s.Bodies.Count(b => b.Kind == OrbiterKind.GasGiant)} giants, {s.Bodies.Count(b => b.Kind == OrbiterKind.Moon)} moons, {s.Bodies.Count(b => b.Kind == OrbiterKind.Belt)} belts";

    static double Angle(N.Vector3 a, N.Vector3 b) => Math.Atan2(N.Vector3.Cross(a, b).Length(), N.Vector3.Dot(a, b)) * 180.0 / Math.PI;
}
