using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Layers = GalHack.Physics.Layers;
using Interest = PlanetSurface.Terrain.TerrainStreamer.Interest;

namespace Slice.Places;

/// <summary>
/// The planet's places as part of the surface world you walk in. planet-surface's POI layer
/// draws every place on the planet (solid, on the world layer, so a vessel lands on a roof and
/// nothing flies through a wall); a place within <see cref="BuildRadius"/> of the focus is stood
/// up here as a real structure (<see cref="Place"/>): doors, caches, hidden rooms,
/// ladders, lifts, its rooms dressed, its creatures and people. The build runs on a worker and
/// then a few milliseconds a frame, so it never hitches, and finishes long before you are close
/// enough to see in; only then does the far drawing's block mesh give way to it, in the same
/// frame, and the two are the same blocks. There is no scene of its own and no swap at a door:
/// inside a place you are on the planet, under its sky, among its creatures, and digging in
/// through the ground or a wall reaches the same rooms.
/// </summary>
public partial class PoiPlaces : Node3D
{
    public SurfaceZone Zone;
    /// <summary>The points places stand round (passed in when made, checked as it enters its world): its world's interest points, <see cref="Slice.Worlds.WorldManager.PointsOn"/>.</summary>
    public Func<IReadOnlyList<Interest>> Points;
    /// <summary>The Sleepers' record, where each town's standing with them is held (passed in when made).</summary>
    public FactionRecord Sleepers;

    /// <summary>Places within this of a point (to the nearest edge of their footprint) stand as structures.</summary>
    public float BuildRadius = 320f;

    /// <summary>Beyond this they go back to the far drawing (or, changed, stay as drawn blocks only).</summary>
    public float DropRadius = 460f;

    /// <summary>Main-thread time a frame may spend meshing a standing place's cubes (Place's drawing, on the clock).</summary>
    public double BudgetMs = 2.5;

    /// <summary>
    /// Pieces of a place's stand-up done a tick (each a millisecond or two): a count on its world's tick, never a time (T1.11), so the
    /// tick a place's blocks collide is the seed's.
    /// </summary>
    const int StepsPerTick = 2;

    /// <summary>
    /// Ticks from a place's blocks and collision mesh asked for on a worker to the tick they are taken (and it starts standing), by the
    /// cells its plan fills (<see cref="LeadOf"/>): a shed's, the most any has, and the cells a tick more is given for.
    /// </summary>
    internal const int LeastLead = 60, MostLead = 300, CellsATick = 300;

    /// <summary>Ticks between looks round for places to stand and to drop.</summary>
    const int ScanTicks = 30;

    /// <summary>A place stands this many seconds of a point's travel before <see cref="BuildRadius"/>, and the way it is going comes first.</summary>
    public float AheadSeconds = 6f;

    /// <summary>The most that reach comes to, m: past it a place is only its far drawing, and flying over it needs no more.</summary>
    const float MostReach = 760f;

    /// <summary>The longest single build step and the most build work in one frame so far, ms (tests).</summary>
    public double WorstStepMs { get; private set; }
    public double WorstFrameMs { get; private set; }

    /// <summary>The longest step of each build stage (blocks, fixtures, caches, dressing, creatures, people), ms.</summary>
    public readonly Dictionary<string, double> StageWorst = new();

    /// <summary>Steps over 3 ms (tests: where a hitch would come from).</summary>
    public readonly List<(string Place, string Stage, double Ms, bool Collected)> SlowSteps = new();

    /// <summary>Places built so far and the seconds each took from start to standing (tests).</summary>
    public readonly List<(string Name, double Seconds, int Chunks)> BuildLog = new();

    public readonly List<Place> Standing = new();

    /// <summary>Counts of a space taken in all its places (<see cref="Place.Floods"/>).</summary>
    public int Floods { get; internal set; }
    /// <summary>What each place remembers, by its ID: the same place's, however often it is asked for or its world made again.</summary>
    readonly Dictionary<ulong, PlaceMemory> _memory = new();
    readonly Dictionary<PoiSite, Place> _placeOf = new();
    readonly Dictionary<ulong, Place> _byBody = new();
    int _scanIn;

    public PlaceMemory MemoryOf(PoiSite site)
    {
        if (!_memory.TryGetValue(site.Id, out PlaceMemory m)) _memory[site.Id] = m = new PlaceMemory(site, Zone.Decor);
        return m;
    }

    public Place PlaceOf(PoiSite site) => _placeOf.TryGetValue(site, out Place p) ? p : null;

    /// <summary>The standing place a collider belongs to (its blocks, a door leaf, a lift car, a deco piece), or null.</summary>
    public Place PlaceOf(GodotObject collider)
    {
        if (collider is not Node n) return null;
        for (Node at = n; at != null && at != this; at = at.GetParent())
            if (at is Place p) return p.Ready ? p : null;
        return null;
    }

    /// <summary>Where the drawing is seen from (tests can say; otherwise the camera).</summary>
    public Func<Vector3> Eye;
    internal Vector3 EyeAt() => Eye?.Invoke() ?? Zone.Camera?.GlobalPosition ?? NearestPoint(Vector3.Zero);

    /// <summary>The point nearest a zone spot, at its copy nearest the spot (the spot itself with no point on the world).</summary>
    public Vector3 NearestPoint(Vector3 zone)
    {
        Vector3 best = zone;
        float nearest = float.MaxValue;
        foreach (Interest p in Points())
        {
            Vector3 at = Zone.Planet.NearestCopy(p.At, zone);
            float d = new Vector2(at.X - zone.X, at.Z - zone.Z).LengthSquared();
            if (d < nearest) (nearest, best) = (d, at);
        }
        return best;
    }

    /// <summary>The world's points this pass, copied once (the world's list is filled again on every read).</summary>
    readonly List<Interest> _points = new();

    List<Interest> PointsNow()
    {
        _points.Clear();
        _points.AddRange(Points());
        return _points;
    }

    // ---- Standing places up, and taking them down -----------------------------------------------

    /// <summary>What a place's stand-up works out on a worker: its collision mesh, and its water laid among its blocks and its dressing.</summary>
    readonly record struct Worked(List<ChunkMesh> Solid, List<(V3 A, V3 B, V3 C)> Water);

    sealed class Job
    {
        public PoiSite Site;
        public PlaceMemory Memory;
        /// <summary>Its place, made on the tick its meshing is taken (it reads its blocks, built on the worker).</summary>
        public Place Place;
        public TickJob<Worked> Meshing;
        public IEnumerator<int> Steps;
        public string Stage = "meshing";
        public Stopwatch Clock;
        /// <summary>Stood at once (loading, tests): its meshing taken there and then.</summary>
        public bool Now;
    }

    Job _job;

    /// <summary>The place being stood up just now, if any (measurements).</summary>
    public string Building => _job?.Site.Name;

    /// <summary>Nothing being stood up and nothing in reach waiting to be (measurements).</summary>
    public bool Idle => _job == null && Next(PointsNow()) == null;

    /// <summary>Starts the worst-frame figures over (measurements).</summary>
    public void ResetWorst() => WorstStepMs = WorstFrameMs = 0;

    /// <summary>Looks a room's dressing found not yet warm (<see cref="WarmAhead"/> had not reached them) and finished on the tick, and the most one took, ms (checks read and clear them).</summary>
    public int ColdLooks;
    public double ColdWorstMs;

    /// <summary>The distance from a point to a site's footprint, on the planet (nearest copy).</summary>
    public float DistanceTo(PoiSite site, Vector3 p)
    {
        var lo = site.Footprint.Min;
        var hi = site.Footprint.Max;
        var c = Zone.Planet.NearestCopy(new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f), p);
        float hx = (hi.X - lo.X + 1) * 0.5f, hz = (hi.Z - lo.Z + 1) * 0.5f;
        float dx = MathF.Max(0f, MathF.Abs(p.X - c.X) - hx), dz = MathF.Max(0f, MathF.Abs(p.Z - c.Z) - hz);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public override void _Ready()
    {
        ProcessPhysicsPriority = 60; // after the zone's wrap round the map (50)
        if (Zone == null || Points == null) throw new InvalidOperationException($"{Name} was made without its world or its points");
    }

    /// <summary>A place is being stood up, or one's blocks are on the worker for it: whatever nobody is waiting for gives way.</summary>
    internal bool Working => _job != null || _ahead != null;

    /// <summary>Whether play has changed a place's blocks since they were made. One that has stands on for the whole game (<see cref="Scan"/>).</summary>
    public bool Changed(PoiSite site) => PlaceOf(site)?.Memory.Modified == true;

    /// <summary>Whether a place changed by play has anything solid over the ground within reach of a spot, asked of its blocks as they stand.</summary>
    public bool Obstructs(System.Numerics.Vector3 at, float r)
    {
        foreach (Place p in Standing)
        {
            if (!p.Memory.Modified) continue;
            BlockGrid blocks = p.Memory.Inst.Blocks;
            float cx = (float)Planets.Gen.Mathx.WrapDelta(at.X - p.Site.Origin.X, Zone.Planet.Width), cz = (float)Planets.Gen.Mathx.WrapDelta(at.Z - p.Site.Origin.Z, Zone.Planet.Height);
            if (cx < blocks.Min.X - r || cx > blocks.Max.X + 1 + r || cz < blocks.Min.Z - r || cz > blocks.Max.Z + 1 + r) continue;
            for (float x = -r; x <= r; x++)
                for (float z = -r; z <= r; z++)
                    if (x * x + z * z <= r * r)
                        for (int y = Math.Max(0, blocks.Min.Y); y <= blocks.Max.Y; y++)
                            if (BlockInfo.Collides(blocks.Get(new PoiGenerator.Gen.Int3((int)MathF.Floor(cx + x), y, (int)MathF.Floor(cz + z))).Type)) return true;
        }
        return false;
    }

    /// <summary>A place's blocks are kept while it stands or is being stood up; the far drawing lets the rest go (T1.8).</summary>
    public bool Keeps(PoiSite site) => _placeOf.ContainsKey(site) || _job?.Site == site || _ahead?.Site == site;

    /// <summary>
    /// Its world's tick: places looked for and stood up round the points, a few pieces a tick (T1.11: what the simulation touches comes in
    /// on ticks), kept on the planet's copy nearest them, their rooms' air, and their fuses.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn) return;
        Fauna.See(Zone.Game.Worlds.SleepersOn(Zone), Zone.Wildlife.Bases(c => c)); // where everyone on the world looks and the bases stand, for what is filled on workers
        if (--_scanIn <= 0)
        {
            _scanIn = ScanTicks;
            Scan(PointsNow());
        }
        if (_job != null) Work();
        foreach (Place p in Standing) Keep(p);
        if (_job?.Place != null) Keep(_job.Place);
        foreach (Place p in Standing) p.TickAir(Zone.Game.Clock); // closed rooms' air, on its world's tick, whoever is in them
        BurnFuses(delta);
    }

    /// <summary>
    /// A place on the copy of the planet nearest its nearest point. Written only when that changes: setting a
    /// position tells every collider and mesh under the node it moved, even to the same spot.
    /// </summary>
    void Keep(Place p) => p.MoveTo(Zone.Planet.NearestCopy(p.Origin, NearestPoint(p.Origin)));

    /// <summary>
    /// Places taken down, freed a piece a frame within the frame's loading allowance (nothing of them collides by then); and the looks
    /// of the place standing up and those standing handed to the engine ahead of their dressing, in what is left of it.
    /// </summary>
    public override void _Process(double delta)
    {
        TakeDown();
        WarmAhead();
    }

    /// <summary>The rooms whose every look is warm.</summary>
    readonly HashSet<PlaceRoom> _warm = new();

    /// <summary>The room being warmed, and the next of its pieces to warm.</summary>
    (PlaceRoom Room, int Next) _warming;

    /// <summary>
    /// The looks not yet in the engine handed to it within what is left of the frame's loading allowance (a surface at least), a
    /// surface at a time: the place standing up's first (once its worker has planned its rooms; it is the next approached), then
    /// the standing places' rooms nearest a sleeper, as their dressing comes to them. The dressing on the ticks then finds them
    /// warm (it catches up any that aren't).
    /// </summary>
    void WarmAhead()
    {
        long from = Stopwatch.GetTimestamp();
        double budget = Math.Max(PlanetSurface.Fx.LoadBudget.Left(1.0), 0.001);
        var meshes = Zone.Decor.Meshes;
        while (Stopwatch.GetElapsedTime(from).TotalMilliseconds < budget)
        {
            if (_warming.Room == null || _warm.Contains(_warming.Room)) _warming = (NextCold(), 0);
            if (_warming.Room is not { } room) break;
            var pieces = room.Plan.Placements;
            while (_warming.Next < pieces.Count && meshes.Warm(pieces[_warming.Next].Look)) _warming.Next++;
            if (_warming.Next >= pieces.Count) _warm.Add(room);
        }
        PlanetSurface.Fx.LoadBudget.Spend(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
    }

    /// <summary>The room to warm next: the place standing up's first, then the standing room nearest a sleeper (null: all warm).</summary>
    PlaceRoom NextCold()
    {
        if (_job is { } j && j.Meshing.Task.IsCompleted && j.Memory.Rooms is { } rooms)
            foreach (PlaceRoom r in rooms.Values)
                if (!_warm.Contains(r)) return r;
        PlaceRoom next = null;
        float best = float.MaxValue;
        foreach (Place p in Standing)
        {
            if (p.Memory.Rooms == null) continue;
            Vector3 at = p.FromWorld(NearestPoint(p.GlobalPosition));
            foreach (PlaceRoom r in p.Memory.Rooms.Values)
                if (!_warm.Contains(r) && Place.Away(r, at) is var d && d < best) (best, next) = (d, r);
        }
        return next;
    }

    /// <summary>
    /// The ticks a place is given on a worker: by the cells its plan fills (<see cref="PoiSite.Filled"/>), so it is known before anything of the
    /// place is made and comes out the same on every machine. One figure for all (a second) left the tick waiting up to two for a great tower.
    /// </summary>
    internal static int LeadOf(PoiSite site) => LeadOf(site.Filled);

    /// <summary>The ticks a place of so many cells is given.</summary>
    internal static int LeadOf(int cells) => Math.Min(LeastLead + cells / CellsATick, MostLead);

    /// <summary>How much further off than a shed a place is asked for, m, at a speed: what is travelled in the ticks it is given past a shed's.</summary>
    static float Sooner(PoiSite site, float speed) => speed * (LeadOf(site) - LeastLead) / Engine.PhysicsTicksPerSecond;

    /// <summary>How far off a place is started at the speed a point is going.</summary>
    float Reach(Interest p, PoiSite site)
    {
        float speed = p.Moving.Length();
        return MathF.Min(BuildRadius * Stand + speed * AheadSeconds, MostReach * Stand) + Sooner(site, speed);
    }

    /// <summary>How far places stand as structures, as a multiple of their own radii: the detail distance takes them further (DetailReach).</summary>
    static float Stand => PlanetSurface.Terrain.DetailReach.StandScale;

    /// <summary>How much a site is worth starting now, by the point it is most worth to: the lower the sooner. Null: not now (out of every point's reach, or behind each and receding).</summary>
    float? Urgency(PoiSite site, List<Interest> points)
    {
        float? most = null;
        foreach (Interest p in points)
            if (Urgency(site, p) is float u && (most == null || u < most)) most = u;
        return most;
    }

    float? Urgency(PoiSite site, Interest p)
    {
        float d = DistanceTo(site, p.At);
        if (d >= Reach(p, site)) return null;
        Vector3 heading = p.Moving;
        float speed = heading.Length();
        if (speed < 3f) return d;
        var lo = site.Footprint.Min;
        var hi = site.Footprint.Max;
        Vector3 to = Zone.Planet.NearestCopy(new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f), p.At) - p.At;
        float along = (to.X * heading.X + to.Z * heading.Z) / speed;
        if (along < 0f && d > BuildRadius * Stand * 0.5f) return null;
        return d - along * 0.5f - Sooner(site, speed);
    }

    /// <summary>The site to start next, leaving out one (the place the worker is ahead on).</summary>
    PoiSite Next(List<Interest> points, PoiSite besides = null)
    {
        PoiSite next = null;
        float best = float.MaxValue;
        foreach (PoiSite site in Zone.Planet.Pois)
        {
            if (!site.Laid || site == besides || _placeOf.ContainsKey(site) || _job?.Site == site) continue;
            if (Urgency(site, points) is not float u || u >= best) continue;
            (best, next) = (u, site);
        }
        return next;
    }

    /// <summary>
    /// Starts the most urgent place within a point's reach that isn't standing; drops the ones out of every point's reach. A place's blocks
    /// (built there if the builder hasn't yet) and collision mesh come from a worker on their tick (<see cref="LeadOf"/>), so which
    /// place stands next and when is the seed's, never how far a worker has got.
    /// </summary>
    void Scan(List<Interest> points, bool now = false)
    {
        foreach (Place p in Standing.ToList())
        {
            // (A place stood up while the planet was still loading: its far drawing arrived after it.)
            if (!p.FarHidden) p.FarHidden = ShowFar(p.Site, false);
            if (InReach(p.Site, points)) { p.SetDormant(false); continue; }
            if (p.Memory.Modified) { p.SetDormant(true); continue; }
            Drop(p);
        }
        // While a place stands up a frame at a time, the place builder keeps quiet (its allocations would pause the frames).
        if (Zone.Pois.Builds is { Hold: null } builds) builds.Hold = () => _job != null;
        if (_job != null)
        {
            // The worker gets on with the place after this one, once this one's is taken, so it starts with its slow half done.
            if (_ahead == null && Zone.Tick >= _job.Meshing.Due && Next(points, _job.Site) is PoiSite after)
                _ahead = (after, Meshing(MemoryOf(after)));
            return;
        }
        // One worker's job at a time: what they read of the catalogues is made once, and not for two at once.
        if (_ahead != null && !now && Zone.Tick < _ahead.Value.Meshing.Due) return;
        PoiSite next = Next(points);
        if (next != null) Begin(next);
        else _ahead = null;
    }

    /// <summary>Whether a standing place is within some point's keeping distance.</summary>
    bool InReach(PoiSite site, List<Interest> points)
    {
        foreach (Interest p in points)
            if (DistanceTo(site, p.At) <= MathF.Max(DropRadius * Stand, Reach(p, site) + 140f)) return true;
        return false;
    }

    /// <summary>The place after the one standing up, its blocks and mesh on the worker meanwhile.</summary>
    (PoiSite Site, TickJob<Worked> Meshing)? _ahead;

    TickJob<Worked> Meshing(PlaceMemory memory)
    {
        Decor decor = memory.Decor;
        PlaceFauna.Deep deep = Fauna;
        PlaceFauna.Deep.Sight seen = deep?.Seen; // as seen on this tick, never as the worker finds it
        PlanetSurface.World.PlanetWorld planet = Zone.Planet;
        FactionRecord sleepers = Sleepers;
        WildlifePatch wild = Zone.Wildlife;
        WorldKey world = Zone.Game.Worlds.WorldKeyOf(Zone);
        return Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("place build", () =>
        {
            GalHack.Testing.AllocMeter.Measure("  its instance", () => memory.Site.Build()); // (its blocks built here if the builder hasn't yet)
            GalHack.Testing.AllocMeter.Measure("  its world's life", () => wild.Life); // (an airless world rolls it here, on first need, not on arrival)
            Prepare(memory, decor, deep, seen, planet, sleepers, world);
            BlockGrid g = memory.Inst.Blocks;
            return new Worked(GalHack.Testing.AllocMeter.Measure("  its collision mesh", () => Mesher.Build(g, memory.Inst.Layout.Occupied, Place.Solid(g.Min))),
                GalHack.Testing.AllocMeter.Measure("  its water", () => StandingWater.Of(memory.Inst, Place.DressingFaces(memory.Rooms.Values, memory.DecoTaken, decor.Forge))));
        }), LeadOf(memory.Site), "a place's blocks and collision mesh");
    }

    void Begin(PoiSite site)
    {
        PlaceMemory memory = MemoryOf(site);
        _job = new Job { Site = site, Memory = memory, Clock = Stopwatch.StartNew(), Meshing = _ahead?.Site == site ? _ahead.Value.Meshing : Meshing(memory) };
        _ahead = null;
    }

    /// <summary>What a place needs worked out once, off the main thread: its rooms' dressing (clearing the generic props there) and its creatures.</summary>
    internal static void Prepare(PlaceMemory memory, Decor decor, PlaceFauna.Deep deep, PlaceFauna.Deep.Sight seen, PlanetSurface.World.PlanetWorld planet, FactionRecord sleepers, WorldKey world)
    {
        if (memory.Prepared)
        {
            // Its blocks may have been let go and made again from its plan, as generated: what its dressing cleared is cleared again.
            foreach (PoiGenerator.Gen.Int3 c in memory.Cleared) memory.Inst.Blocks.Set(c, PoiGenerator.Gen.Block.Air);
            foreach (var (c, b) in memory.Set) memory.Inst.Blocks.Set(c, b);
            return;
        }
        memory.Rooms = GalHack.Testing.AllocMeter.Measure("  its rooms' plans", () => decor.Plan(memory));
        // Every look its rooms are dressed with, as far as a worker can take it: on the main thread a piece is only handed over.
        foreach (PlaceRoom room in memory.Rooms.Values)
            GalHack.Testing.AllocMeter.Measure("  its dressing's meshes", () =>
            {
                foreach (GalHack.Deco.DecoPlacement pl in room.Plan.Placements) decor.Meshes.Prepare(pl.Look);
                room.Wires = Place.WiresOf(room, null);
            });
        GalHack.Testing.AllocMeter.Measure("  its creatures", () =>
        {
            if (deep != null) memory.Fauna = PlaceFauna.Plan(memory, deep);
            memory.Fauna?.Populate(memory, deep, seen, world);
        });
        memory.Town = GalHack.Testing.AllocMeter.Measure("  its town", () => Town.For(memory, sleepers, Seeds.Seed(world, memory.Site.Id, Roll.Town), planet, world));
        memory.Prepared = true;
    }

    /// <summary>One tick's share of the build: <see cref="StepsPerTick"/> pieces (its time measured, never its limit).</summary>
    void Work()
    {
        var tick = Stopwatch.StartNew();
        Job j = _job;
        double gc = 0;
        for (int i = 0; i < StepsPerTick; i++)
        {
            var step = Stopwatch.StartNew();
            int collections = GC.CollectionCount(0);
            bool more = Step(j);
            double ms = step.Elapsed.TotalMilliseconds;
            // Named by where the step ended: a stage's first piece runs in the step that leaves the one before.
            string stage = j.Stage;
            bool collected = GC.CollectionCount(0) > collections;
            if (ms > 3.0) SlowSteps.Add((j.Site.Name, stage, ms, collected));
            // A garbage collection landing in a step is the runtime's, not the build's: counted apart.
            if (collected) gc += ms;
            else
            {
                WorstStepMs = Math.Max(WorstStepMs, ms);
                StageWorst[stage] = Math.Max(StageWorst.GetValueOrDefault(stage), ms);
            }
            if (!more || _job != j) break;
        }
        WorstFrameMs = Math.Max(WorstFrameMs, tick.Elapsed.TotalMilliseconds - gc);
    }

    /// <summary>One piece of main-thread work; false once nothing more can be done this tick.</summary>
    bool Step(Job j)
    {
        if (j.Steps == null)
        {
            if (!j.Meshing.Taken(j.Now ? j.Meshing.Due : Zone.Tick)) return false;
            if (j.Meshing.Task.IsFaulted)
            {
                // Kept as it was: its far drawing stands, and it is not tried again.
                Zone.Fault($"standing {j.Site.Name} up at {j.Site.Origin}", j.Meshing.Task.Exception);
                _job = null;
                return false;
            }
            Place place = j.Place = Place.Create(this, j.Memory);
            AddChild(place);
            Keep(place);
            _placeOf[j.Site] = place;
            j.Memory.Town?.Roll(this, j.Now);
            j.Steps = Build(j, j.Meshing.Task.Result).GetEnumerator();
        }
        if (j.Steps.MoveNext()) return true;
        Finish(j);
        return false;
    }

    /// <summary>The main thread's work to stand a place up, in small steps (each a millisecond or two).</summary>
    IEnumerable<int> Build(Job j, Worked worked)
    {
        Place p = j.Place;
        j.Stage = "blocks";
        int side = Place.GroupSize / Place.ChunkSize;
        Int3 Of(Int3 c) => new(c.X >= 0 ? c.X / side : (c.X - side + 1) / side, c.Y >= 0 ? c.Y / side : (c.Y - side + 1) / side, c.Z >= 0 ? c.Z / side : (c.Z - side + 1) / side);
        foreach (var group in worked.Solid.GroupBy(c => Of(c.Chunk)))
        {
            foreach (int x in p.SetGroupShapes(group)) yield return x;
            yield return 0;
        }
        var (corner, across) = (p.Inst.Blocks.Min, p.Inst.Blocks.Size);
        Zone.TurnedSolid(new Rect2(p.Origin.X + corner.X, p.Origin.Z + corner.Z, across.X, across.Z)); // (its floors and yards: what landed on them before it stood)
        j.Stage = "fixtures";
        foreach (int x in p.BuildFixtures(worked.Water)) yield return x;
        j.Stage = "caches";
        foreach (int x in MakeCaches(p)) yield return x;
        j.Stage = "dressing";
        foreach (int x in p.Dress()) yield return x;
        j.Stage = "creatures";
        p.Memory.Fauna?.Stand(p, this);
        yield return 0;
        j.Stage = "people";
        p.Memory.Town?.Stand(p, this);
        yield return 0;
    }
    void Finish(Job j)
    {
        Place p = j.Place;
        p.Ready = true;
        Standing.Add(p);
        p.FarHidden = ShowFar(p.Site, false);
        BuildLog.Add((p.Site.Name, j.Clock.Elapsed.TotalSeconds, p.ChunkCount));
        _job = null;
        _scanIn = 0; // the next one starts on the next tick, not at the next look round
        Stood?.Invoke(p);
        if (p.Memory.Town is Town t && Met.Add(t)) TownMet?.Invoke(t);
    }

    /// <summary>A place finished standing up (tests, the game's messages).</summary>
    public event Action<Place> Stood;

    /// <summary>Every town of the world's that has stood so far (standing now or not): who hears, sees and remembers.</summary>
    public readonly HashSet<Town> Met = new();

    /// <summary>A town stood for the first time.</summary>
    public event Action<Town> TownMet;

    void Drop(Place p)
    {
        p.Memory.Fauna?.Sit(p);
        p.Memory.Town?.Sit(p);
        Standing.Remove(p);
        _placeOf.Remove(p.Site);
        p.GiveBack();
        // Taken down a piece a frame (TakeDown): freed whole, a city block's thousands of nodes were one frame's 100 ms and more.
        // Its cubes go from sight now (the far drawing's are back), and nothing of it collides or runs from here.
        p.Ready = false;
        p.HideCubes();
        p.ProcessMode = ProcessModeEnum.Disabled;
        _goingDown.Add((p, 0, 0, 0));
    }

    readonly List<(Place Place, double Ms, int Pieces, double Worst)> _goingDown = new();
    /// <summary>Places taken down: their main-thread ms in all, the pieces, the longest piece (checks read and clear it).</summary>
    public static readonly List<(string Name, double Ms, int Pieces, double Worst)> TakenDown = new();

    /// <summary>
    /// Frees dropped places within the frame's loading allowance, a node at a time from the last child down (one holding many
    /// is opened up first), so no frame frees more than a small subtree. A place's far dressing shows again once it is gone.
    /// </summary>
    void TakeDown()
    {
        if (_goingDown.Count == 0) return;
        var clock = Stopwatch.StartNew();
        double budget = Math.Max(PlanetSurface.Fx.LoadBudget.Left(1.0), 0.001);
        while (_goingDown.Count > 0 && clock.Elapsed.TotalMilliseconds < budget)
        {
            var (p, ms, pieces, worst) = _goingDown[0];
            double began = clock.Elapsed.TotalMilliseconds;
            Node n = p;
            while (n.GetChildCount() > 0 && n.GetChild(n.GetChildCount() - 1) is Node last && last.GetChildCount() > 16) n = last;
            bool done = n == p && p.GetChildCount() == 0;
            Node next = done ? p : n.GetChild(n.GetChildCount() - 1);
            // A body holding a room's worth of shapes (as shape owners, not nodes) gives them up 16 at a time first.
            var owners = next is CollisionObject3D body ? body.GetShapeOwners() : null;
            if (owners is { Length: > 16 })
            {
                done = false;
                for (int i = 0; i < 16; i++) ((CollisionObject3D)next).RemoveShapeOwner((uint)owners[owners.Length - 1 - i]);
            }
            else next.Free();
            double step = clock.Elapsed.TotalMilliseconds - began;
            (ms, pieces, worst) = (ms + step, pieces + 1, Math.Max(worst, step));
            if (!done) { _goingDown[0] = (p, ms, pieces, worst); continue; }
            _goingDown.RemoveAt(0);
            TakenDown.Add((p.Site.Name, ms, pieces, worst));
            if (!_placeOf.ContainsKey(p.Site))
            {
                ShowFar(p.Site, true);
                if (_ahead?.Site != p.Site && _job?.Site != p.Site) p.Site.DropGrid(); // taken down: its blocks go, made again from its plan if it stands again
            }
        }
        PlanetSurface.Fx.LoadBudget.Spend(clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>The far drawing's own dressing shown or hidden (its blocks give way cube by cube; its lamps, glows and smoke always stay).</summary>
    bool ShowFar(PoiSite site, bool show)
    {
        Node3D far = Zone.Pois.NodeOf(site);
        if (far == null) return false;
        foreach (Node n in far.GetChildren())
        {
            if (n is Node3D n3 && n.Name.ToString() == "Deco") n3.Visible = show;
        }
        return true;
    }

    /// <summary>
    /// Stands the nearest place once, all at once, while the game is still loading (the sleeper
    /// asleep): the first time anything is built costs the most (the runtime compiles its code then),
    /// so that is paid here and never in play. A place out of reach is taken down again at once.
    /// </summary>
    public void WarmUp()
    {
        Vector3 from = NearestPoint(Vector3.Zero);
        // The dissolves' copies of the dressing's, the blocks' and the creatures' materials, made while loading, and each put on a speck
        // in its vertex format so its pipelines are compiled now (the first cube of a kind to dissolve in took 250 ms in play).
        PlanetSurface.Fx.Fade.Warm(Zone.Decor.Meshes.Materials.BySurface, Zone, Speck(true));
        // (A surface's faces carry their finish codes, or none: two formats.)
        foreach (bool coded in new[] { true, false }) PlanetSurface.Fx.Fade.Warm(new PoiGenerator.BlockMaterials().BySurface, Zone, Speck(false, coded));
        PlanetSurface.Fx.Fade.CopyOf(Wildlife.CreatureMaterials.Clothed);
        PoiSite nearest = Zone.Planet.Pois.Where(s => s.Layout != null).OrderBy(s => DistanceTo(s, from)).FirstOrDefault();
        if (nearest == null) return;
        var clock = Stopwatch.StartNew();
        Begin(nearest);
        _job.Now = true;
        while (_job != null && Step(_job)) { }
        if (PlaceOf(nearest) is Place p)
        {
            // The first full-detail cube costs the same one-off, so it is paid here too.
            p.MeshNearNow(p.Inst.Layout.EntranceCell.Y < 0 ? new Int3(0, -1, 0) : new Int3(0, 0, 0));
            if (DistanceTo(nearest, from) > DropRadius * Stand) Drop(p);
        }
        WarmUpMs = clock.Elapsed.TotalMilliseconds;
        WorstStepMs = WorstFrameMs = 0;
        StageWorst.Clear();
        SlowSteps.Clear();
        BuildLog.Clear();
    }

    /// <summary>A triangle's arrays in the format a place's blocks are drawn in (with each face's code, or none), or the dressing's (with each face's extent too).</summary>
    static Godot.Collections.Array Speck(bool deco, bool coded = true)
    {
        var a = new Godot.Collections.Array();
        a.Resize((int)Mesh.ArrayType.Max);
        a[(int)Mesh.ArrayType.Vertex] = new Vector3[3];
        a[(int)Mesh.ArrayType.Normal] = new[] { Vector3.Up, Vector3.Up, Vector3.Up };
        a[(int)Mesh.ArrayType.Color] = new[] { Colors.White, Colors.White, Colors.White };
        if (coded) a[(int)Mesh.ArrayType.TexUV] = new Vector2[3];
        if (deco) a[(int)Mesh.ArrayType.TexUV2] = new Vector2[3];
        else a[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2 };
        return a;
    }

    /// <summary>What the warm-up took, ms (tests).</summary>
    public double WarmUpMs { get; private set; }

    /// <summary>Every place within reach stands right now (tests and screenshots that place the camera by hand).</summary>
    public void StandAll(double timeoutSeconds = 60)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < timeoutSeconds)
        {
            if (_job == null) Scan(PointsNow(), now: true);
            if (_job == null) return;
            _job.Now = true;
            while (_job != null && Step(_job)) { }
        }
    }

    // ---- Caches ---------------------------------------------------------------------------------

    /// <summary>Each cache as a container in the zone, holding what the generator rolled for it (made once; kept for the game).</summary>
    IEnumerable<int> MakeCaches(Place p)
    {
        PlaceMemory m = p.Memory;
        WorldKey world = Zone.Game.Worlds.WorldKeyOf(Zone);
        int[] size = Zone.Data.Rules.Containers.Corpse;
        foreach (LootCache c in m.Inst.Caches)
        {
            if (m.Caches.ContainsKey(c.Cell)) continue;
            Bill bill = CacheBill(world, m.Site.Id, m.Inst, c, Zone.Data.Items, Zone.Data.Arms);
            string name = c.Secret ? "Hidden stash" : c.InVault ? "Vault cache" : "Cache";
            Lootable loot = Zone.Loot.Create(LootKind.Cache, name, p.WorldOf(c.Cell, 0.05f), Math.Max(4, size[0]), Math.Max(3, size[1]), Claim.None, bill, CacheId(world, m.Site.Id, c));
            loot.Radius = 0.55f;
            m.Caches[c.Cell] = loot;
            yield return 0;
        }
    }

    /// <summary>A cache's ID, its container's too: from its place's (a place's or a ruin's) and its cell, under its world's key.</summary>
    internal static ulong CacheId(WorldKey world, ulong site, LootCache c) => Seeds.Seed(world, site, Roll.Cache, c.Cell.X, c.Cell.Y, c.Cell.Z);

    /// <summary>
    /// What one cache holds: the generator's items counted out, and weapons by place and rarity, rolled from the world and this copy of
    /// the layout (<paramref name="site"/>: the place's ID), so two copies of one layout hold different loot.
    /// </summary>
    internal static Bill CacheBill(WorldKey world, ulong site, PoiInstance inst, LootCache c, ItemCatalogue items, GalHack.Arms.Armoury arms)
    {
        var bill = new Bill();
        var rng = new Rng(Seeds.Seed(world, site, Roll.Loot, c.Cell.X, c.Cell.Y, c.Cell.Z));
        foreach (LootItem li in c.Items)
            if (items.TryGet(li.Id, out ItemDef def)) bill.Add(def.Id, CountOf(def, c.Tier, rng));
        Slice.Arms.ArmsLoot.Add(bill, inst.Family.Tags, c.Tier, c.InVault || c.Secret, (int)inst.Tech, rng, arms, items);
        return bill;
    }

    /// <summary>How many of an item one roll gives: a handful of materials, a few parts, one tool or weapon.</summary>
    static int CountOf(ItemDef def, int tier, Rng rng)
    {
        int roll = rng.Below(1000);
        return def.Category switch
        {
            ItemCategory.Raw or ItemCategory.Refined => Math.Min(def.StackSize, 4 + roll % 9 + tier * 2),
            ItemCategory.Part => Math.Min(def.StackSize, 2 + roll % 4 + tier),
            ItemCategory.Component => 1 + roll % 3,
            ItemCategory.Consumable or ItemCategory.Ammo => 1 + roll % 3,
            _ => 1,
        };
    }

    // ---- What a ray met ---------------------------------------------------------------------------

    /// <summary>What a look ray's hit is, in a place: the place, the cell just inside the face, and a door or deco piece if it was one.</summary>
    public readonly record struct Hit(Place Place, Int3 Cell, Place.Door Door, DecoHit Piece);

    public bool Resolve(GodotObject collider, Vector3 point, Vector3 normal, out Hit hit, int shape = -1)
    {
        hit = default;
        Place p = PlaceOf(collider);
        if (p == null) return false;
        Place.Door door = p.DoorOf(collider);
        DecoHit piece = p.PieceOf(collider, shape);
        Int3 cell = p.CellAt(point - normal * 0.05f);
        hit = new Hit(p, cell, door, piece);
        return true;
    }

    // ---- Climbing ---------------------------------------------------------------------------------

    /// <summary>
    /// What holds a body up, by its feet and its height: a ladder it reaches in its column (<see cref="LadderHold.Reach"/>), or a
    /// lift shaft; the place and lift, and on a ladder, the ladder as the climber holds it (in the world).
    /// </summary>
    public ClimbMode ClimbAt(Vector3 feet, float height, out Place place, out int lift, out LadderHold ladder)
    {
        place = null;
        lift = -1;
        ladder = default;
        foreach (Place p in Standing)
        {
            if (p.Dormant) continue;
            Vector3 local = p.FromWorld(feet);
            Int3 column = new(Mathf.FloorToInt(local.X), 0, Mathf.FloorToInt(local.Z));
            if (!p.Inst.Blocks.InBounds(column with { Y = Mathf.FloorToInt(local.Y - 0.45f) }) && !p.Inst.Blocks.InBounds(column with { Y = Mathf.FloorToInt(local.Y + height) })) continue;
            int shaft = p.ShaftAt(local);
            if (shaft >= 0)
            {
                place = p;
                lift = shaft;
                return ClimbMode.Shaft;
            }
            if (!LadderHold.Reach(local.Y, height, Mathf.FloorToInt, y => p.Inst.Blocks.Get(column with { Y = y }).Type == BlockType.Ladder, out int held, out bool below, out bool top))
                continue;
            place = p;
            Int3 cell = column with { Y = held };
            Int3 o = p.Inst.Blocks.Get(cell).Facing.Vec();
            Block back = p.Inst.Blocks.Get(cell - o);
            Vector3 mid = p.WorldOf(cell, 0f);
            ladder = new LadderHold
            {
                Out = new System.Numerics.Vector3(o.X, 0f, o.Z),
                Centre = new System.Numerics.Vector3(mid.X, mid.Y, mid.Z),
                Backed = back.IsAir ? !p.Inst.Extras.InSpace && (cell - o).Y <= Assembler.GroundY && !p.Inst.Layout.Occupied[cell - o] : BlockInfo.Collides(back.Type) && back.Type != BlockType.Door,
                Below = below,
                Top = top,
            };
            return ClimbMode.Ladder;
        }
        return ClimbMode.None;
    }

    /// <summary>Whether a world point is inside a standing place's built blocks (for creatures out on the surface: they walk round places, never through them).</summary>
    public bool SolidAt(Vector3 world)
    {
        foreach (Place p in Standing)
        {
            Int3 c = p.CellAt(world);
            if (p.Inst.Blocks.InBounds(c) && PlaceFauna.BuiltSolid(p.Inst, c)) return true;
        }
        return false;
    }

    /// <summary>The standing place whose grid holds a world point, if any.</summary>
    public Place PlaceAt(Vector3 world)
    {
        foreach (Place p in Standing)
            if (p.Inst.Blocks.InBounds(p.CellAt(world))) return p;
        return null;
    }

    // ---- The creatures' side ------------------------------------------------------------------------

    /// <summary>The deep fauna of this planet (POI and cave creatures), made once with the planet's own species.</summary>
    public PlaceFauna.Deep Fauna;
}
