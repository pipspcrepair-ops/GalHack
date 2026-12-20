using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface;
using Slice.Places;
using Slice.Surface;

namespace Slice.Tests;

/// <summary>
/// --only=worlds: the memory check (T1.8, from T0.4's multi-world route). Several real worlds at once, made by the game's own
/// generator: the start world with its sleeper walking, then a second planet with its places, the start system's moon and a third
/// planet (--worlds=N, 1 to 4), each in its own never-drawn World3D, each round a stand-in sleeper (a sleeper of the game's, its one point) walking a slow circle
/// with its life live. Memory is read loaded, frozen (OwnWorld.Park) and freed, everything unreachable collected first: private, managed
/// and video. Over 16 GB private at the peak fails; over 10 GB is reported against the aim (ARCHITECTURE.md 2b).
/// --census=1: by holder too (the managed bytes each keeps reachable, its engine things), and what still holds a freed world.
/// </summary>
public partial class PopRoute
{
    sealed class World
    {
        public string Key;
        public SurfaceZone Zone;
        /// <summary>The planet's own world, made by the route (the moon's is the game's).</summary>
        public OwnWorld Holder;
        public Vector3 Home;
        public float Angle;
        public bool Running;
        /// <summary>The stand-in sleeper: a sleeper of the game's set on the world, its one interest point (its life, weather and ground stand round them).</summary>
        public Slice.Player.Sleeper Sleeper;
    }

    const long Gb = 1L << 30;

    /// <summary>The whole process at the stated peak: never over the most, about the aim (owner, 29 Nov).</summary>
    const long MostBytes = 16 * Gb, AimBytes = 10 * Gb;

    readonly List<World> _worlds = new();
    float _along;
    MemoryCensus.Sample _was;

    /// <summary>The process before the game was made (the engine, the runtime, the driver and the test scene).</summary>
    MemoryCensus.Sample _bare;

    IEnumerable<int> Worlds(Vector3 start, Vector3 way)
    {
        int count = Math.Clamp(int.Parse(_args.GetValueOrDefault("worlds", "4")), 1, 4);
        GD.Print($"WORLDS {count} worlds, live, renderer {RenderingServer.GetCurrentRenderingMethod()}, {System.Environment.ProcessorCount} logical CPUs; GC server {System.Runtime.GCSettings.IsServerGC}, latency {System.Runtime.GCSettings.LatencyMode}");
        var w0 = new World { Key = "W0", Zone = _game.Zone, Running = true };
        _worlds.Add(w0);
        _hold = null;
        GD.Print($"WORLDS before the game was made: {_bare}");
        foreach (int x in Timed("1 world", start, way)) yield return x;
        foreach (int x in Read("1 world", start, way, w0)) yield return x;
        if (_args.ContainsKey("census"))
        {
            GD.Print($"WORLDS 1 world, the Windows heaps: {MemoryCensus.HeapBlocks()}; {MemoryCensus.Pipelines()}");
            // What a physics space costs (each cabin is one): 8 made as a cabin's are, each with one box, stepped, then freed.
            var spaces = Enumerable.Range(0, 8).Select(i => CabinWorld.Create($"Probe space {i}")).ToList();
            foreach (CabinWorld v in spaces)
            {
                _game.AddChild(v);
                v.Cabin.AddChild(new CollisionShape3D { Shape = new BoxShape3D() });
            }
            foreach (int x in Step("8 physics spaces made (a box each)", start, way)) yield return x;
            GD.Print($"WORLDS 8 physics spaces, the Windows heaps: {MemoryCensus.HeapBlocks()}");
            foreach (CabinWorld v in spaces) v.QueueFree();
            foreach (int x in Step("8 physics spaces freed", start, way)) yield return x;
            _allocs = new AllocCensus { On = true };
            _allocatedAt = GC.GetTotalAllocatedBytes(false);
        }
        MemoryCensus.Sample one = _was;
        string[] kinds = { "planet", "moon", "planet" };
        for (int k = 1; k < count; k++)
            foreach (int x in Add(k, kinds[k - 1], start, way)) yield return x;
        MemoryCensus.Sample peak = _was;
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"WORLDS one world {one.Private / (double)Gb:F2} GB private (minimum spec 8 GB); {count} worlds {peak.Private / (double)Gb:F2} GB, each world after the first {(peak.Private - one.Private) / (double)Gb / Math.Max(1, count - 1):F2} GB private, {(peak.Video - one.Video) / 1048576.0 / Math.Max(1, count - 1):F0} MB video"));
        Checks.Check(peak.Private <= MostBytes, string.Create(CultureInfo.InvariantCulture, $"{count} worlds loaded hold {peak.Private / (double)Gb:F2} GB private (at most {MostBytes / Gb} GB)"));
        if (peak.Private > AimBytes) GD.Print(string.Create(CultureInfo.InvariantCulture, $"WORLDS over the aim: {peak.Private / (double)Gb:F2} GB private against about {AimBytes / Gb} GB"));
        if (count == 1) yield break;
        var extra = _worlds.Skip(1).ToList();
        foreach (int x in Timed($"{count} worlds running", start, way)) yield return x;
        double running = _mainMs;
        foreach (World w in extra)
        {
            OwnWorld.Of(w.Zone).Park();
            w.Running = false;
        }
        foreach (int x in Timed($"{count} worlds, {extra.Count} frozen", start, way)) yield return x;
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"WORLDS each undrawn world running: {(running - _mainMs) / extra.Count:F2} ms a frame of main-thread CPU ({running:F2} with all running, {_mainMs:F2} with them frozen; its share is 1.5 ms)"));
        foreach (int x in Read($"{count} worlds, {extra.Count} frozen", start, way)) yield return x;
        // Freed: the planets this route made (the moon stays: the start orbit holds it, as ParkHome does), by the game's own path.
        var gone = new List<(string Key, WeakReference Planet, WeakReference Places)>();
        foreach (World w in extra.Where(w => w.Holder != null))
        {
            gone.Add((w.Key, new WeakReference(w.Zone.Planet), new WeakReference(w.Zone.Places)));
            _drive.Harness.MoveSleeper(w.Sleeper, _game.Zone, start); // a world is freed once no sleeper is on it: its stand-in goes first, back to the start world
            w.Sleeper.Connected = false;
            _game.Worlds.Free(w.Zone); // its world with it
            _worlds.Remove(w);
        }
        extra.Clear();
        foreach (int x in Walking(120, start, way)) yield return x;
        GD.Print($"WORLDS {gone.Count} planets freed, before a full collection: {MemoryCensus.Now()}");
        foreach (int x in Read($"{gone.Count} planets freed", start, way)) yield return x;
        foreach (int x in Walking(600, start, way)) yield return x;
        foreach (int x in Read($"{gone.Count} planets freed, 10 s later", start, way)) yield return x;
        // The floor: an aggressive collection gives back every free piece of the managed heap at once.
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        foreach (int x in Walking(5, start, way)) yield return x;
        GD.Print($"WORLDS {gone.Count} planets freed, after an aggressive collection: {MemoryCensus.Now()}");
        // Every freed planet goes: its managed side collected (a place still building on its builder's thread may hold it a while).
        for (int i = 0; i < 30 && gone.Any(g => g.Planet.IsAlive || g.Places.IsAlive); i++)
        {
            foreach (int x in Walking(60, start, way)) yield return x;
            MemoryCensus.Collect();
        }
        foreach (var (key, planet, places) in gone)
        {
            Checks.Check(!planet.IsAlive && !places.IsAlive, $"{key} freed: its planet {(planet.IsAlive ? "still held" : "gone")}, its places {(places.IsAlive ? "still held" : "gone")}");
            MemoryCensus.PrintHolders(new[] { ($"WORLDS {key}'s planet", planet), ($"WORLDS {key}'s places", places) }, GetTree().Root);
        }
    }

    /// <summary>One more world: made on the workers, arrived a piece a frame, set going round its stand-in sleeper; memory after each step.</summary>
    IEnumerable<int> Add(int k, string kind, Vector3 start, Vector3 way)
    {
        string key = "W" + k;
        MemoryCensus.Sample before = _was;
        SurfaceZone zone = kind == "moon" ? _game.Spaceflight.MoonSurface : null;
        if (kind == "moon" && zone == null) { GD.Print("WORLDS no moon on this world: a planet instead"); kind = "planet"; }
        var w = new World { Key = key };
        if (kind == "moon") zone.Make();
        else
        {
            var choice = Game.WorldChoice.Tested.Rerolls().ElementAt(k); // another world of the run's kind
            var place = choice.Place();
            zone = new SurfaceZone { Name = $"Planet{k}", Settings = _game.Settings, Game = _game, Data = _game.Zone.Data, Spec = place.Body.Spec, Context = place.Context(), Visible = false };
            _game.Worlds.AddWorld(zone); // its _Ready starts the generator on a worker
            w.Holder = OwnWorld.Of(zone);
            // The stand-in sleeper's eye: what its world draws for itself faces it (GalHack.View.Viewer).
            w.Holder.AddChild(new Camera3D { Name = "Eye", Current = true, Near = 0.05f, Far = 4000f });
            zone.Camera = w.Holder.GetCamera3D();
            GD.Print($"WORLDS {key}: a planet, {choice}");
        }
        w.Zone = zone;
        while (zone.Made == null) { Walk(start, way); yield return 0; }
        foreach (int x in Step($"{key} made (its terrain, map, flora and sites)", start, way)) yield return x;
        zone.Wildlife.RollAhead(zone.Made);
        while (!zone.Wildlife.LifeReady) { Walk(start, way); yield return 0; }
        foreach (int x in Step($"{key}'s life rolled", start, way)) yield return x;
        while (!zone.TryArrive()) { Walk(start, way); yield return 0; }
        foreach (int x in Step($"{key} arrived", start, way)) yield return x;
        // The stand-in walks round the place nearest the world's start (the heavier case: a sleeper among places), or the start.
        w.Home = zone.Planet.Pois.Select(s => new Vector3((float)s.Center.X, 0f, (float)s.Center.Z)).OrderBy(c => new Vector2(c.X - zone.Start.X, c.Z - zone.Start.Z).Length())
            .Cast<Vector3?>().FirstOrDefault() ?? zone.Start;
        zone.Streamer.FocusOf = () => StandIn(w); // (not a sleeper of the game's: its drawing staged round it)
        w.Sleeper = _game.AddSleeper();
        _drive.Harness.MoveSleeper(w.Sleeper, zone, StandIn(w));
        foreach (WorldEnvironment e in zone.Sky.GetChildren().OfType<WorldEnvironment>()) e.Environment = null; // as a parked body's: it draws and lights nothing
        zone.Light.Active = false;
        OwnWorld.Of(zone).Run();
        w.Running = true;
        _worlds.Add(w);
        for (int i = 0; i < 1200 && !zone.Streamer.Settled || i < 600; i++) { Walk(start, way); yield return 0; }
        foreach (int x in Step($"{key} running and settled ({zone.Places.Standing.Count} places standing)", start, way)) yield return x;
        GD.Print($"WORLDS {key} ({kind}) in all: {_was.Less(before)}");
        foreach (int x in Read($"{k + 1} worlds", start, way, w)) yield return x;
    }

    /// <summary>Where a world's stand-in sleeper is: walking a 60 m circle round where the world starts, at a walk.</summary>
    Vector3 StandIn(World w)
    {
        Vector3 p = w.Home + new Vector3(MathF.Cos(w.Angle), 0f, MathF.Sin(w.Angle)) * 60f;
        return w.Zone.IsBuilt ? w.Zone.Grounds.NaturalAt(p.X, p.Z) : p;
    }

    /// <summary>A tick: the drawn sleeper walks back and forth along the way, each stand-in round its circle.</summary>
    void Walk(Vector3 start, Vector3 way)
    {
        _along += 6f / Engine.PhysicsTicksPerSecond;
        float s = _along % 240f, at = s < 120f ? s : 240f - s;
        _game.Survivor.PlaceOutside(Lift(start + way * at, 0.3f).ToNumerics(), glide: true);
        _drive.Face(Lift(start + way * (s < 120f ? 300f : -300f), 1.8f));
        int running = _worlds.Count(w => w.Running);
        foreach (World w in _worlds)
        {
            if (w.Key == "W0" || !w.Running) continue;
            w.Angle += 1.5f / 60f / Engine.PhysicsTicksPerSecond;
            Vector3 p = StandIn(w);
            w.Sleeper.Body.PlaceOutside(p.ToNumerics());
            w.Zone.Streamer.UploadBudgetMs = _game.Pacer.Room / running; // the frame's room shared by every running world
            if (w.Zone.Camera is { } eye) eye.GlobalTransform = new Transform3D(Basis.Identity, p + Vector3.Up * 1.7f).LookingAt(p + Vector3.Up * 1.7f + new Vector3(-MathF.Sin(w.Angle), 0f, MathF.Cos(w.Angle)), Vector3.Up);
        }
    }

    IEnumerable<int> Walking(int ticks, Vector3 start, Vector3 way)
    {
        for (int i = 0; i < ticks; i++) { Walk(start, way); yield return 0; }
    }

    FrameProbe _probe;

    /// <summary>The main thread's mean CPU a frame over the last timed walk, ms.</summary>
    double _mainMs;

    /// <summary>A timed walk of 10 s: the main thread's CPU a frame (mean, 95th, worst) and the process's use of the cores.</summary>
    IEnumerable<int> Timed(string label, Vector3 start, Vector3 way)
    {
        _probe ??= new FrameProbe(this);
        var cpu = new List<double>();
        var cores = new CoreUse();
        for (int i = 0; i < 600; i++) { Walk(start, way); yield return 0; cpu.Add(_probe.LastCpuMs); }
        cpu.Sort();
        _mainMs = cpu.Average();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"WORLDS {label}, timed over 600 ticks: main thread {_mainMs:F2} ms a frame (95th {cpu[(int)(cpu.Count * 0.95)]:F2}, worst {cpu[^1]:F2}); {cores}"));
    }

    /// <summary>Everything unreachable collected, a few frames for the engine to free what the finalizers let go of, then the process read.</summary>
    IEnumerable<int> Settled(Vector3 start, Vector3 way)
    {
        MemoryCensus.Collect();
        foreach (int x in Walking(10, start, way)) yield return x;
        MemoryCensus.Collect();
        foreach (int x in Walking(5, start, way)) yield return x;
    }

    /// <summary>A step of a world's arrival: memory settled, and what the step added.</summary>
    IEnumerable<int> Step(string what, Vector3 start, Vector3 way)
    {
        long allocated = GC.GetTotalAllocatedBytes(false) - _allocatedAt;
        foreach (int x in Settled(start, way)) yield return x;
        MemoryCensus.Sample now = MemoryCensus.Now();
        GD.Print($"WORLDS {what}: {now.Less(_was)}");
        if (_allocs != null) GD.Print($"WORLDS {what}: allocated {allocated / 1048576} MB on every thread since the last step: {_allocs.Take(10)}; then {MemoryCensus.Generations()}");
        _was = now;
        _allocatedAt = GC.GetTotalAllocatedBytes(false);
    }

    /// <summary>--census=1: what is allocated while a world is made, by type (the large-object heap's marked).</summary>
    AllocCensus _allocs;
    long _allocatedAt;

    /// <summary>The process read settled, against the last read; with --census=1 the given world by holder too.</summary>
    IEnumerable<int> Read(string label, Vector3 start, Vector3 way, World by = null)
    {
        foreach (int x in Settled(start, way)) yield return x;
        MemoryCensus.Sample now = MemoryCensus.Now();
        GD.Print($"WORLDS {label}: {now}");
        if (_args.ContainsKey("census")) GD.Print($"WORLDS {label}, the managed heap: {MemoryCensus.Generations()}; {MemoryCensus.Pipelines()}");
        GD.Print($"WORLDS {label}, against the last read: {now.Less(_was)}");
        _was = now;
        Bodies(label);
        if (by == null || !_args.ContainsKey("census")) yield break;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int spaces = GetTree().Root.FindChildren("*", "SubViewport", true, false).OfType<SubViewport>().Count(v => v.OwnWorld3D); // the view's is the drawn world's
        GD.Print($"WORLDS {label}: {spaces} physics spaces (World3Ds); the Windows heaps: {MemoryCensus.HeapBlocks()}");
        foreach (MemoryCensus.Share s in MemoryCensus.Shares(Holders(by))) GD.Print($"WORLDS {by.Key} holds: {s}");
        GD.Print($"WORLDS {by.Key}'s census took {watch.Elapsed.TotalSeconds:F1} s");
        // The census's own sets let go before the next read.
        foreach (int x in Settled(start, way)) yield return x;
        _was = MemoryCensus.Now();
    }

    /// <summary>
    /// The physics bodies in each engine space (a world's, a cabin's): every collision object's node in it and the streamer's flora
    /// columns (the busiest held 182 to 1123 at 4 worlds, a cabin 1). Jolt sizes every space by one set of limits, so the busiest space must
    /// stay well under it: past 75 % fails.
    /// </summary>
    void Bodies(string label)
    {
        int limit = (int)ProjectSettings.GetSetting("physics/jolt_physics_3d/limits/max_bodies");
        var count = new Dictionary<Rid, (int Bodies, bool Cabin)>();
        var stack = new Stack<Node>();
        stack.Push(GetTree().Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            int bodies = n switch { CollisionObject3D => 1, PlanetSurface.Terrain.TerrainStreamer s => s.SolidBodies, _ => 0 };
            if (bodies > 0 && n is Node3D at && at.GetWorld3D() is { } w)
            {
                var (b, _) = count.GetValueOrDefault(w.Space);
                count[w.Space] = (b + bodies, at.GetViewport() is CabinWorld);
            }
            foreach (Node k in n.GetChildren()) stack.Push(k);
        }
        int world = count.Values.Where(c => !c.Cabin).Select(c => c.Bodies).DefaultIfEmpty().Max(), cabin = count.Values.Where(c => c.Cabin).Select(c => c.Bodies).DefaultIfEmpty().Max();
        GD.Print($"WORLDS {label}: physics bodies in the busiest world space {world}, the busiest cabin space {cabin} ({count.Count} spaces with bodies; the limit a space {limit})");
        Checks.Check(Math.Max(world, cabin) <= limit * 3 / 4, $"{label}: the busiest physics space holds {Math.Max(world, cabin)} bodies (at most 75% of the limit, {limit * 3 / 4})");
    }

    /// <summary>A world's holders, in the order the census walks them (what two share goes to the first).</summary>
    IEnumerable<(string, object)> Holders(World w)
    {
        SurfaceZone z = w.Zone;
        var p = z.Planet;
        yield return ("galaxy", p.Catalogue);
        yield return ("system (sky)", p.Sky);
        yield return ("world map", p.Map);
        yield return ("terrain heights and source", p.Source);
        yield return ("ground palette", p.Palette);
        yield return ("flora (planet)", p.Flora);
        yield return ("terrain voxels (GalHack.Terrain.Ground)", p.Terrain);
        // Before the infra plan (which reaches the sites): the places' plans, then what is built of them (each its own copy of the grid).
        yield return ($"place layouts ({p.Pois.Count(s => !s.Pending)} of {p.Pois.Count} laid out)", p.Pois.Where(s => !s.Pending).Select(s => s.Layout).ToList());
        yield return ($"places built ({p.Pois.Count(s => s.Built != null)})", p.Pois.Select(s => s.Built).Where(b => b != null).ToList());
        yield return ("infra plan", p.Infra);
        yield return ("world roll, layers and library", (p.Layers, p.Library, p.Reading, p.Blasts));
        yield return ("place sites and layouts", p.Pois);
        yield return ("planet (the rest)", p);
        yield return ("terrain streamer (chunks, far chunks, flora, cover)", z.Streamer);
        yield return ("edits, ground, water", (z.Edits, z.Stuck, z.Water));
        yield return ("places standing", z.Places);
        yield return ("hulks", z.Hulks);
        yield return ("POI layer", z.Pois);
        yield return ("infra layer", z.Infra);
        yield return ("wildlife", z.Wildlife);
        yield return ("physics (our own) and host", (z.Physics, z.Host));
        yield return ("sky and light", (z.Sky, z.Light));
        yield return ("weather", z.Weather);
        yield return ("zone (the rest)", z);
        if (w.Key != "W0") yield break;
        yield return ("spaceflight and orbits", _game.Spaceflight);
        yield return ("game (the rest)", _game);
    }
}
