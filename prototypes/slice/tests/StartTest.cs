using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using Godot;
using GalHack.Physics.Engine;
using Slice.Game;
using Slice.Start;
using Slice.Ui;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The start, on many worlds: on every one (the run's world and two more of its kind rolled from it,
/// or -- --seeds N of them, the soak; each seed printed) the start site is
/// found and the sleeper, with the game's own inputs only, wakes in the cryopod, opens it, takes
/// the locker's kit, climbs the stairwell to the surface, walks 50 m away, comes back down into
/// the bunker and out again. No teleports: the sleeper never moves more than a stride in a tick,
/// and is never rescued from inside anything.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartTest.tscn
/// (-- --seeds N: that many worlds, the soak; -- --seed=N --type=K: replay a run)
/// </summary>
public partial class StartTest : Node
{
    const int WatchdogMinutes = 25;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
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
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>The fewest stairs blocks side by side on any step of the bunker's stairwell (its steps rise a cell per cell from z -4).</summary>
    static int WellWidth(Bunker b)
    {
        GalHack.Structures.Structure s = b.Ruin.Structure;
        int narrowest = int.MaxValue;
        for (int k = 1; k <= b.Steps; k++)
            narrowest = Math.Min(narrowest, Enumerable.Range(-8, 17).Count(x =>
                s.TryGet(new GalHack.Structures.Int3(x, k, -(4 + k)), out GalHack.Structures.Block c) && s.TypeOf(c).Id == "stairs"));
        return narrowest;
    }

    /// <summary>Worlds in a plain run: the run's own (a new seed on the next kind) and more of its kind rolled from it.</summary>
    const int WorldsPerRun = 3;

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        int random = WorldsPerRun;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--seeds") int.TryParse(args[i + 1], out random);
        _exitOnly = args.Contains("--exit-only");
        // --no-site-roads: the places without their planned roads, to time a world's load against.
        PoiGenerator.Gen.SiteRoads.Enabled = !args.Contains("--no-site-roads");
        // --place=FAMILY: each world's start also wants one of these (an airfield, to time a world's load with one).
        var seeds = new List<ulong>();
        if (args.Contains("--crowd"))
        {
            foreach (int x in Crowd(random)) yield return x;
            yield break;
        }

        // A player's new game rolls a new world: WAKE UP on the start screen (its pickers as they stand), twice, the player's own
        // path to a game (a test's games play the run's world instead).
        var newGames = new List<ulong>();
        for (int i = 0; i < 2; i++)
        {
            var screen = new StartScreen { Name = "Start" };
            screen.Chosen += (world, _) => newGames.Add(world.Seed);
            AddChild(screen);
            yield return 0;
            screen.Start();
            yield return 0;
        }
        Check(newGames.Count == 2 && newGames[0] != newGames[1], $"two new games from the start screen roll two different worlds (seeds {string.Join(", ", newGames)})");

        // A game nothing pinned plays the run's world: its trees' distance.
        {
            var game = new Game.Game { Interactive = false };
            AddChild(game);
            do yield return 0; while (game.Zone == null); // its world made once the start is found (on a worker)
            foreach (int x in TreeDistance(game)) yield return x;
            game.QueueFree();
            yield return 0;
        }

        // A world whose build throws ends the wait on it by name, not by the clock (a want with no ground: a band a metre wide).
        {
            GalHack.Testing.Checks.Plant("and none stands"); // (its fault is the one asked for: heard, not failed)
            var game = new Game.Game { Interactive = false, World = WorldChoice.Tested with { Places = new[] { new PlanetSurface.Skies.PlaceWant("survivor_town") { To = 1f } } } };
            AddChild(game);
            var watch = Stopwatch.StartNew();
            string said = null;
            while (said == null && watch.Elapsed.TotalSeconds < 120)
            {
                try { if (game.Playing) break; }
                catch (InvalidOperationException e) { said = e.Message; }
                yield return 0;
            }
            Check(said?.Contains("and none stands") == true && GalHack.Testing.Checks.Planted.Count == 1, $"a world whose build throws ends the wait on it by name in {watch.Elapsed.TotalSeconds:F0} s, named once ({said ?? $"still {game.Phase}"}; {GalHack.Testing.Checks.Planted.Count} heard)");
            GalHack.Testing.Checks.Plant(null);
            game.QueueFree();
            yield return 0;
        }

        // The worlds: the run's, then more of its kind rolled from it.
        List<WorldChoice> worlds = WorldChoice.Tested.Rerolls().Take(random).ToList();
        // --compare-place (with --place=FAMILY): each world loaded twice, without the wanted place and then with it.
        bool withAndWithout = args.Contains("--compare-place");
        foreach (WorldChoice rolled in worlds)
        {
            foreach (int x in OneWorld(withAndWithout ? rolled with { Places = null } : rolled, seeds)) yield return x;
            if (!withAndWithout) continue;
            foreach (int x in OneWorld(_lastWorld with { Places = rolled.Places }, seeds)) yield return x;
        }
        int failedWorlds = _failedWorlds.Count;
        GD.Print($"worlds: {seeds.Count - failedWorlds} of {seeds.Count} passed{(failedWorlds > 0 ? $" (failed: {string.Join(", ", _failedWorlds)})" : "")}");
    }

    readonly List<string> _failedWorlds = new();

    /// <summary>
    /// -- --crowd --seeds N: no walk, no physics. On N fresh worlds the start site is found without keeping clear of the
    /// planet's things, and what each kind of them would have crowded is counted (what the guard is for).
    /// </summary>
    IEnumerable<int> Crowd(int worlds)
    {
        var counts = new SortedDictionary<string, int>();
        int crowded = 0, found = 0;
        Bunker.KeepsClear = false;
        foreach (WorldChoice rolled in WorldChoice.Tested.Rerolls().Take(worlds))
        {
            var game = new Game.Game { Interactive = false, World = rolled };
            AddChild(game);
            var watch = Stopwatch.StartNew();
            while (game.Bunker == null && watch.Elapsed.TotalSeconds < 120) yield return 0;
            if (game.Bunker != null)
            {
                found++;
                List<string> kinds = game.Bunker.Crowding(game.Zone).Distinct().ToList();
                if (kinds.Count > 0) crowded++;
                foreach (string k in kinds) counts[k] = counts.GetValueOrDefault(k) + 1;
                GD.Print($"  {game.World}: {(kinds.Count == 0 ? "clear" : string.Join(", ", kinds))}");
            }
            game.QueueFree();
            for (int k = 0; k < 5; k++) yield return 0;
        }
        Bunker.KeepsClear = true;
        GD.Print($"crowded: {crowded} of {found} sites; by kind: {string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}"))}");
        Checks.Passes++;
    }

    /// <summary>-- --exit-only: just the way-out check on each world (cheap, for many worlds).</summary>
    bool _exitOnly;

    /// <summary>
    /// What stands over the way out, or null: the sky above the open steps, the top step and the ground beyond it,
    /// 1.5 m wide, 40 m up, asked of every solid there is (terrain, structures, wrecks, hulks) and of the
    /// physics server (places, rocks, trunks), the bunker's own blocks aside.
    /// </summary>
    static string Covered(Game.Game game)
    {
        Bunker b = game.Bunker;
        var crowding = b.Crowding(game.Zone).Distinct().ToList();
        if (crowding.Count > 0) return $"the planet's {string.Join(", ", crowding)} stand on it or by it";
        Vector3 across = (b.At(new Vector3(1f, 0f, 0f)) - b.At(Vector3.Zero)).Normalized();
        var space = game.Zone.GetWorld3D().DirectSpaceState;
        var spots = new List<Vector3>();
        for (int i = 0; i <= 8; i++) spots.Add(b.StairTop.Lerp(b.Outside, i / 8f));
        foreach (Vector3 w in b.WayOut(game.PodOf(game.Local))) if (w.Y > game.Zone.Grounds.Natural(w.X, w.Z) - 0.5f) spots.Add(w);
        int inWell = spots.Count;
        // And the open ground beyond the way out, a few metres either side: whatever stands on it or over it.
        for (int i = 9; i <= 20; i++) spots.Add(b.StairTop.Lerp(b.Outside, i / 8f));
        for (int k = 0; k < spots.Count; k++)
            foreach (float side in k < inWell ? new[] { -0.8f, 0f, 0.8f } : new[] { -2.5f, -1.2f, 0f, 1.2f, 2.5f })
            {
                Vector3 p = spots[k] + across * side;
                if (k >= inWell) p.Y = MathF.Max(p.Y, game.Zone.Grounds.Natural(p.X, p.Z)); // standing on the ground there
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 0.4f, p + Vector3.Up * 40f));
                if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node n && n != b.Ruin.Node && !b.Ruin.Node.IsAncestorOf(n)) return $"{n.GetPath()} ({n.GetType().Name}) {((Vector3)hit["position"]).Y - p.Y:F1} m over {p}";
                for (float up = 0.4f; up <= 40f; up += 0.5f)
                {
                    var at = (p + Vector3.Up * up).ToNumerics();
                    foreach (var f in game.Zone.Physics.StuckFields)
                        if (f.Owner != b.Ruin.Body && f.IsSolid(game.Survivor.Body, at)) return $"{f.Name} {up:F1} m over {p}";
                }
            }
        return null;
    }

    /// <summary>Whether the finest far chunks (which carry the rivers' sheets) are in over every cell of the bunker's floor.</summary>
    public static bool FarDrawnOver(Game.Game game)
    {
        var finest = game.Zone.Streamer.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("Far ") && n.Name.ToString().EndsWith("lod0")).ToList();
        const int size = PlanetSurface.Terrain.FarBuilder.Size;
        return game.Bunker.Floors().All(f => finest.Any(n => f.X >= n.Position.X && f.X < n.Position.X + size && f.Z >= n.Position.Z && f.Z < n.Position.Z + size));
    }

    /// <summary>
    /// Every water surface standing over the bunker's floor (issue 657), each with the floor point under it and how far over it:
    /// the rivers' sheets as the streamer drew them, the sea's sheet where the map draws it, and the water bodies swim in.
    /// Each floor cell is asked at its middle and four points round it.
    /// </summary>
    public static List<(Vector3 Floor, float Over, string Water)> WaterOver(Game.Game game)
    {
        Bunker b = game.Bunker;
        PlanetSurface.World.PlanetWorld planet = game.Zone.Planet;
        Vector3 across = b.At(Vector3.Right) - b.At(Vector3.Zero), along = b.At(Vector3.Back) - b.At(Vector3.Zero);
        var points = new List<Vector3>();
        foreach (Vector3 f in b.Floors())
            foreach (var (u, v) in new[] { (0f, 0f), (0.45f, 0.45f), (-0.45f, 0.45f), (0.45f, -0.45f), (-0.45f, -0.45f) })
                points.Add(f + across * u + along * v);
        var found = new List<(Vector3, float, string)>();
        void Note(Vector3 p, float surface, string water)
        {
            if (surface > p.Y) found.Add((p, surface - p.Y, water));
        }
        float x0 = points.Min(p => p.X), x1 = points.Max(p => p.X), z0 = points.Min(p => p.Z), z1 = points.Max(p => p.Z);
        foreach (Node n in game.Zone.Streamer.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            if (n is not MeshInstance3D { Mesh: not null } mi || !mi.IsVisibleInTree() || mi.MaterialOverride is not ShaderMaterial { Shader: { } shader } || !shader.ResourcePath.EndsWith("water.gdshader")) continue;
            var arrays = mi.Mesh.SurfaceGetArrays(0);
            Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int t = 0; t + 2 < index.Length; t += 3)
            {
                Vector3 a = mi.GlobalTransform * verts[index[t]], c = mi.GlobalTransform * verts[index[t + 1]], d = mi.GlobalTransform * verts[index[t + 2]];
                if (MathF.Max(a.X, MathF.Max(c.X, d.X)) < x0 || MathF.Min(a.X, MathF.Min(c.X, d.X)) > x1 || MathF.Max(a.Z, MathF.Max(c.Z, d.Z)) < z0 || MathF.Min(a.Z, MathF.Min(c.Z, d.Z)) > z1) continue;
                float den = (c.Z - d.Z) * (a.X - d.X) + (d.X - c.X) * (a.Z - d.Z);
                if (MathF.Abs(den) < 1e-6f) continue;
                foreach (Vector3 p in points)
                {
                    // The sheet's height over the point, if the triangle covers it.
                    float wa = ((c.Z - d.Z) * (p.X - d.X) + (d.X - c.X) * (p.Z - d.Z)) / den, wc = ((d.Z - a.Z) * (p.X - d.X) + (a.X - d.X) * (p.Z - d.Z)) / den, wd = 1f - wa - wc;
                    if (wa >= 0f && wc >= 0f && wd >= 0f) Note(p, wa * a.Y + wc * c.Y + wd * d.Y, "a river's sheet");
                }
            }
        }
        foreach (Vector3 p in points)
        {
            if (planet.Map.IsSea(Planets.Gen.Mathx.WrapX(p.X, planet.Width), Planets.Gen.Mathx.Wrap(p.Z, planet.Height))) Note(p, planet.Source.WaterLevel, "the sea's sheet");
            if (game.Zone.Water.LiquidAt(p.X, p.Z, out float surface)) Note(p, surface, "the water");
        }
        return found;
    }

    WorldChoice _lastWorld;

    /// <summary>How long after standing the frames are watched at least, s (the builder's window, either way of loading).</summary>
    const double BuildWatchSeconds = 20;

    /// <summary>Frame times after standing, and for the worst of them what else happened that frame: garbage collections, their pause, the frame's own process and physics time, a place finished.</summary>
    sealed class FrameWatch
    {
        ulong _was = Time.GetTicksUsec();
        int _g0 = GC.CollectionCount(0), _g1 = GC.CollectionCount(1), _g2 = GC.CollectionCount(2), _built = -1;
        TimeSpan _pause = GC.GetTotalPauseDuration();
        int _frames, _over, _gcs;
        double _worstPause;
        readonly List<(double Ms, string Why)> _worst = new();

        public void Tick(int built)
        {
            ulong now = Time.GetTicksUsec();
            double ms = (now - _was) / 1000.0;
            _was = now;
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            TimeSpan pause = GC.GetTotalPauseDuration();
            string why = $"gc {g0 - _g0}/{g1 - _g1}/{g2 - _g2} paused {(pause - _pause).TotalMilliseconds:F1} ms, process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:F1}, physics {Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000:F1}{(_built >= 0 && built > _built ? $", {built - _built} built" : "")}";
            if (g0 > _g0)
            {
                _gcs += g0 - _g0;
                _worstPause = Math.Max(_worstPause, (pause - _pause).TotalMilliseconds);
            }
            (_g0, _g1, _g2, _pause, _built) = (g0, g1, g2, pause, built);
            _frames++;
            if (ms > 16.7) _over++;
            _worst.Add((ms, why));
            _worst.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            if (_worst.Count > 4) _worst.RemoveAt(4);
        }

        public double Worst => _worst.Count > 0 ? _worst[0].Ms : 0;

        public override string ToString() => $"{_frames}, {_over} over 16.7 ms, {_gcs} collections (longest pause {_worstPause:F1} ms), worst {string.Join("; ", _worst.Select(w => $"{w.Ms:F1} ms ({w.Why})"))}";
    }

    IEnumerable<int> OneWorld(WorldChoice rolled, List<ulong> seeds)
    {
        var game = new Game.Game { Interactive = false, World = rolled };
        // The start is found on a worker (T2.4; T2.9 slice 3's line: a worker for anything above 50 ms): adding the game holds the main
        // thread under 50 ms (the search itself takes 50 to 650 ms; the game prints how long, its "found in" line), and the game goes on
        // ticking while it is found, its world made the tick it lands. (Making the world there is the world's own cost: the longest
        // tick till then is printed.)
        var adding = Stopwatch.StartNew();
        AddChild(game);
        double addMs = adding.Elapsed.TotalMilliseconds, worstTickMs = 0;
        int finding = 0;
        var tick = new Stopwatch();
        do
        {
            tick.Restart();
            yield return 0;
            worstTickMs = Math.Max(worstTickMs, tick.Elapsed.TotalMilliseconds);
            if (game.Zone == null) finding++;
        } while (game.Zone == null && adding.Elapsed.TotalSeconds < 60);
        Check(addMs < 50 && finding > 0, $"{game.World}: the start is found off the main thread: adding the game took {addMs:F0} ms (under 50), and the game ticked {finding} times while it was found (the longest tick till its world was made {worstTickMs:F0} ms)");
        WorldChoice world = game.World;
        _lastWorld = world;
        int failuresBefore = Checks.Failures;

        seeds.Add(world.Seed);
        GD.Print($"-- {world} --");
        var watch = Stopwatch.StartNew();
        while (!game.Playing && watch.Elapsed.TotalSeconds < 120)
        {
            if (game.Zone != null && game.Zone.IsBuilt && game.Bunker == null) break; // no start site: Woke never comes (and no world at all till the start is found, on a worker)
            yield return 0;
        }
        if (game.Bunker == null || game.Phase != Phase.Playing)
        {
            Fail($"{world}: no start site found, or the sleeper never woke");
            _failedWorlds.Add($"{world.Key} {world.Seed}");
            game.QueueFree();
            yield return 0;
            yield break;
        }
        GD.Print($"  load: {watch.Elapsed.TotalSeconds:F1} s to the sleeper standing; {PlanetSurface.Poi.PoiSiting.LastPlanned} places laid out in {PlanetSurface.Poi.PoiSiting.LastLayoutMs:F0} ms (side by side), set down in {PlanetSurface.Poi.PoiSiting.LastSetDownMs:F0} ms (seated in {PlanetSurface.Poi.PoiSiting.LastSeatMs:F0}); {game.Zone.Planet.Pois.Count(p => p.Built != null)} of {game.Zone.Planet.Pois.Count} built by then; {PlanetSurface.Poi.PoiSiting.LastTyped} typed places sited from their sketches in {PlanetSurface.Poi.PoiSiting.LastTypedMs:F0} ms ({game.Zone.Planet.Pois.Count(p => p.Whole != null)} parts), {game.Zone.Planet.Pois.Count(p => p.LaidUnasked)} of them laid out before their build; waited on places {game.WaitedPlaces:F1} s, roads {game.WaitedInfra:F1} s, orbit {game.WaitedOrbit:F1} s");
        PlanetSurface.Poi.PlaceLoad load = game.Zone.Planet.Context.Load;
        int laidUnasked = game.Zone.Planet.Pois.Count(p => p.LaidUnasked);
        Check(laidUnasked == 0, $"{world}: no typed place's part laid out before its build, by a read ({laidUnasked})");
        Check(load.UnaskedBuilds == 0, $"{world}: nothing in the load built a place by reading it unasked ({load.UnaskedBuilds}{(load.FirstUnasked is { } first ? $"; the first from {first}" : "")})");
        // The rest of the places are built after, nearest first, off the main thread: how long until every place in range stands, and the worst frame meanwhile.
        // Watched for at least BuildWatchSeconds.
        if (game.Zone.Pois.Builds is { } builds)
        {
            var since = Stopwatch.StartNew();
            var frames = new FrameWatch();
            double allIn = -1, shown = -1;
            int plainAtStanding = game.Zone.Pois.Unshown(builds.Range);
            while ((allIn < 0 || shown < 0 || since.Elapsed.TotalSeconds < BuildWatchSeconds) && since.Elapsed.TotalSeconds < 120)
            {
                yield return 0;
                frames.Tick(builds.Built);
                if (allIn < 0 && builds.AllInRangeMs >= 0) allIn = since.Elapsed.TotalSeconds;
                if (shown < 0 && game.Zone.Pois.Unshown(builds.Range) == 0) shown = since.Elapsed.TotalSeconds;
            }
            GD.Print($"  every place within {builds.Range:F0} m built {(allIn < 0 ? "never" : $"{allIn:F1} s")} and drawn as itself {(shown < 0 ? "never" : $"{shown:F1} s")} after standing ({plainAtStanding} plain blocks or unbuilt city tiles in view at standing; {game.Zone.Planet.Pois.Count(p => p.Built != null)} of {game.Zone.Planet.Pois.Count} places built, {builds.Built} by the builder); frames over {since.Elapsed.TotalSeconds:F0} s: {frames}");
        }
        Check(game.WorldStanding, $"{world}: at waking everything round the start stands: {game.Zone.Infra.TileCount} tiles of ruins, wrecks and bridges, {game.Zone.Planet.Pois.Count} places");
        // The wrecks round the start are the tool's to strip: worked through, one comes apart, and stays gone.
        if (game.Zone.Planet.Infra.Wrecks.Count > 0 && game.Zone.Places.SalvageSites.FirstOrDefault() is Slice.Places.SalvageSite wreck)
        {
            int count = game.Zone.Places.SalvageSites.Count();
            Godot.CollisionObject3D body = wreck.Body;
            for (int k = 0; k < 40 && !wreck.Empty; k++) game.Zone.Places.Work(wreck, wreck.HitPoints);
            yield return 0;
            Check(wreck.Empty && game.Zone.Places.SalvageSites.Count() == count - 1 && !Godot.GodotObject.IsInstanceValid(body), $"{world}: a wreck comes apart under the tool ({count} to salvage round the start) and is gone");
        }
        if (game.Zone.Weather.Bridge != null) game.Zone.Weather.Bridge.Calm = true; // an airless start has no weather
        game.Zone.Wildlife.Frozen = true;
        var drive = new Driver(game);
        var play = new Playthrough(game);
        int rescues = 0;
        game.Zone.Physics.Rescued += r =>
        {
            if (r.Body != game.Survivor.Body) return;
            rescues++;
            GD.Print($"  (rescued the sleeper from {r.Inside}: {r.From} -> {r.To})");
        };
        // A teleport watch: the sleeper's feet never jump further than a stride in one tick.
        float worstStep = 0f;
        Vector3 last = game.Survivor.WorldFeet;
        IEnumerable<int> Watched(IEnumerable<int> steps)
        {
            foreach (int x in steps)
            {
                Vector3 now = game.Survivor.WorldFeet;
                worstStep = MathF.Max(worstStep, now.DistanceTo(last));
                last = now;
                yield return x;
            }
        }
        // The cold of the world stays outside the chamber: the bunker is heated and has its own air.
        foreach (int x in drive.Wait(2)) yield return x;
        var at = new SurvivalVitals.Model.Pos(game.Bunker.Outside.X, game.Bunker.Outside.Y, game.Bunker.Outside.Z);
        var chamber = game.Suit.Exposure(at, game.Suit.Sim.Time);
        bool sealedIn = game.Suit.InSealedRoom;
        game.Suit.InSealedRoom = false;
        var outside = game.Suit.Exposure(at, game.Suit.Sim.Time);
        game.Suit.InSealedRoom = sealedIn;
        var climate = game.Zone.Data.Rules.Climate;
        double roomC = climate.SealedRoomC;
        Check(sealedIn && chamber.Temperature == roomC && chamber.OxygenPercent == climate.SealedRoomOxygen && (world.Archetype != Planets.Gen.Archetype.Ice || outside.Temperature < roomC),
            $"{world.Name}, seed {world.Seed}: the world's {outside.Temperature:F0} °C and {outside.OxygenPercent:F0}% oxygen outside don't reach the chamber: {chamber.Temperature:F0} °C, {chamber.OxygenPercent:F0}%");
        // Nothing solid (ground, a place, a hulk, a wreck, a ruin, a rock, a tree) stands over the way out's open sky.
        // The ground streamed in round the way out (terrain, then the colliders of its flora and the dressing), then a while more.
        for (int k = 0; k < 1200 && !game.Zone.Streamer.ReadyAround(game.Bunker.Outside, 1, true); k++) yield return 0;
        foreach (int x in drive.Wait(300)) yield return x;
        string covered = Covered(game);
        Check(covered == null, $"{world.Name}, seed {world.Seed}: the way out is open to the sky{(covered == null ? "" : $": {covered}")}");
        Check(WellWidth(game.Bunker) == 2, $"{world.Name}, seed {world.Seed}: the stairwell is 2 m clear, two stairs blocks side by side on every step ({WellWidth(game.Bunker)})");
        // No water stands over the bunker's room or stairwell, as drawn or as bodies swim in it (issue 657): once the finest far chunks, which carry the rivers' sheets, are in over it.
        int waited = 0;
        while (waited < 1200 && !FarDrawnOver(game)) { waited++; yield return 0; }
        var wet = WaterOver(game);
        var worst = wet.OrderByDescending(w => w.Over).FirstOrDefault();
        Check(wet.Count == 0 && waited < 1200, $"{world.Name}, seed {world.Seed}: no water over the bunker's room or stairwell{(waited >= 1200 ? " (its far chunks never came in)" : "")}{(wet.Count == 0 ? "" : $": {worst.Water} {worst.Over:F2} m over the floor at {worst.Floor} ({wet.Count} points)")}");
        if (_exitOnly)
        {
            game.QueueFree();
            for (int i = 0; i < 10; i++) yield return 0;
            yield break;
        }
        foreach (int x in Watched(play.WakeAndLeave((ok, what) => Check(ok, what), $"{world.Name}, seed {world.Seed}: "))) yield return x;
        Check(rescues == 0 && worstStep < 1.5f, $"{world.Name}, seed {world.Seed}: no teleports (largest move in a tick {worstStep:F2} m), never rescued");
        Bunker b = game.Bunker;
        // The search's own preference: a site facing a place in view wherever it found one, else one facing none (a world may have
        // no place, or none any site sees).
        Check(b.Landmark == null || b.Poi != null && b.SeesPoi(game.Zone) && b.Landmark is Vector3 seen && new Vector2(seen.X - b.Outside.X, seen.Z - b.Outside.Z).Length() is >= 300f and <= 1200f
              && b.Poi.Instance?.State != PoiGenerator.Gen.PoiState.Active,
            b.Landmark == null ? $"{world.Name}, seed {world.Seed}: no site on the ladder saw a place ({game.Zone.Planet.Pois.Count} on the world), and the way out faces none"
                : $"{world.Name}, seed {world.Seed}: from the way out, {b.Poi?.Name} ({b.Poi?.Instance?.State}) in clear view {(b.Landmark is Vector3 lm ? new Vector2(lm.X - b.Outside.X, lm.Z - b.Outside.Z).Length() : 0):F0} m off");
        GD.Print($"  ({b.Steps} steps; {game.Stats.Seconds:F0} s of play)");
        if (Checks.Failures > failuresBefore) _failedWorlds.Add($"{world.Key} {world.Seed}");
        game.QueueFree();
        for (int i = 0; i < 10; i++) yield return 0;
    }
}
