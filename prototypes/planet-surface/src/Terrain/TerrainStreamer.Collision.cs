using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using PlanetSurface.World;
using TerrainDigging.Terrain;
using Layers = GalHack.Physics.Layers;

namespace PlanetSurface.Terrain;

/// <summary>
/// The ground's collision, on the world's ticks (T1.11): what the simulation touches comes in on ticks; only what is drawn comes in on
/// the clock. Each tick, round every interest point's simulation position, the 16 m columns in its reach are asked for; each is built on
/// a worker (its chunks' triangles, from what stood on the tick it was asked for) and goes live on its tick in <see cref="Arrivals"/>, its
/// trees and rocks with it (<see cref="PlantColumn"/>). Columns out of reach go on the tick they leave it. An edit to live collision (a
/// dig) is no arrival: the chunks edits touched (<see cref="MarkDirty"/>) are built again before anything moves again, every edit's since
/// the last tick's together, each chunk once (<see cref="Redo"/>).
/// </summary>
public partial class TerrainStreamer
{
    /// <summary>
    /// A point collision streams round, how many columns each way must stand round it, how it moves across the ground (m/s), and whether
    /// it is held still (asleep in the cryopod before play, held at a set-down till the ground round them is in): nothing moves there;
    /// and whose it is (its key: the same sleeper's point keeps it, so what is kept round a point stays theirs as others come and go).
    /// </summary>
    public readonly record struct Interest(Vector3 At, int Radius, Vector3 Moving = default, bool Still = false, ulong Key = 0)
    {
        /// <summary>The columns each way round a point that stand live: the simulation's reach, the same for every point and host (never a display setting).</summary>
        public const int Columns = 2;

        /// <summary>How far ahead it is streamed, s: two columns' leads, so a backlog as long as the lead itself still has it in time.</summary>
        public static float LookAhead => 2f * SolidQueue.Lead / Engine.PhysicsTicksPerSecond;

        /// <summary>Where it will be a <see cref="LookAhead"/> on at this speed: its columns are asked for round here too.</summary>
        public Vector3 Ahead => At + new Vector3(Moving.X, 0f, Moving.Z) * LookAhead;

        /// <summary>The square of ground it keeps (x and z, m): its own column, and so many each way.</summary>
        public (Vector2 Min, Vector2 Max) Kept
        {
            get
            {
                var (cx, cz) = ColumnOf(At);
                return (new Vector2(cx - Radius, cz - Radius) * S, new Vector2(cx + Radius + 1, cz + Radius + 1) * S);
            }
        }

        /// <summary>How far apart points a column each way may stand and leave no ground between them out: each keeps a whole column past its own, wherever in it it stands.</summary>
        public const float Apart = 2f * S;

        /// <summary>How far <see cref="Ahead"/> is from it, m.</summary>
        public float AheadBy => new Vector2(Moving.X, Moving.Z).Length() * LookAhead;
    }

    /// <summary>Where collision streams round, read on each of the world's ticks from simulation positions (ARCHITECTURE.md 2: every interest point). Set by whoever owns the world.</summary>
    public Func<IReadOnlyList<Interest>> Interests;

    /// <summary>The world's streamed solids, on its ticks.</summary>
    public readonly SolidQueue Arrivals = new();

    /// <summary>Others' streamed solids (the roads' ruins, wrecks and bridges): asked for on each tick after the ground's, in the order added.</summary>
    readonly List<Action<IReadOnlyList<Interest>>> _sources = new();

    public void AddSolidSource(Action<IReadOnlyList<Interest>> want) => _sources.Add(want);

    /// <summary>A live column: one static body holding a shape a chunk, in the frame its chunks were built in; and its trees and rocks.</summary>
    sealed class LiveColumn
    {
        public int Cx, Cz, BuiltX, BuiltZ;
        public StaticBody3D Ground;
        public readonly Dictionary<int, (CollisionShape3D Shape, ulong Hash)> Chunks = new();
        /// <summary>Its trunks and boulders (each the shape of its index there), and its crowns.</summary>
        public Rid Body, Crowns;
        public readonly List<FloraSolid> Solids = new(), CrownSolids = new();
    }

    /// <summary>A column asked for: its chunks' triangles, built on a worker.</summary>
    sealed class ColumnArrival : SolidQueue.Item
    {
        public TerrainStreamer Streamer;
        /// <summary>Where it stands (its copy a whole map over once re-keyed, on the main thread), and the frame it is built in, fixed when asked: the worker reads only that.</summary>
        public int Cx, Cz, BuiltX, BuiltZ;
        public (int Y, Vector3[] Faces, ulong Hash)[] Chunks;
        /// <summary>Its build's time on the builder thread, ms (measurements).</summary>
        public double BuildMs;
        /// <summary>Its chunks edited after it was asked for: built again as it goes live.</summary>
        public readonly HashSet<int> Redo = new();
        public override bool Apply() { Streamer.Arrive(this); return true; }
        public override void Failed() => Streamer.Lost(this);
        protected internal override void CallOff() => Work?.CallOff();
        public override Rect2? Ground => SquareOf(Cx, Cz);
        public override string ToString() => $"column {BuiltX},{BuiltZ}";
    }

    readonly Dictionary<(int, int), LiveColumn> _live = new();
    readonly Dictionary<(int, int), ColumnArrival> _coming = new();
    readonly Dictionary<int, (int dx, int dz)[]> _rings = new();
    static readonly IReadOnlyList<Interest> NoInterests = Array.Empty<Interest>();

    /// <summary>The interest points of this tick (none while collision is off).</summary>
    IReadOnlyList<Interest> _points = NoInterests;

    /// <summary>Columns live now (tests: each is one body in the space).</summary>
    public int LiveColumnCount => _live.Count;

    /// <summary>Ground shapes live now.</summary>
    public int CollisionBodies { get; private set; }

    /// <summary>The builder thread's time on this world's columns since it began, ms (measurements read its share of a stretch).</summary>
    public double ColumnBuildMs { get; private set; }

    /// <summary>The live chunks edits have touched since they were last built again (<see cref="Redo"/>), in the order touched.</summary>
    readonly List<(LiveColumn Column, int Y)> _redo = new();

    /// <summary>On-tick rebuilds of edited chunks (digs): how many chunks, and a tick's worst and the total time, ms.</summary>
    public int Redone { get; private set; }
    public double RedoWorstMs { get; private set; }
    public double RedoTotalMs { get; private set; }

    /// <summary>Edits (a dig, a base's blocks set into the ground): how many, and their whole on-tick cost, the worst and the total, ms.</summary>
    public int Edits { get; private set; }
    public double EditWorstMs { get; private set; }
    public double EditTotalMs { get; private set; }

    /// <summary>Each of the world's ticks begins with its solids (before the physics host, -10, moves anything).</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (World == null || OwnWorld.Of(this) is { Stepping: false }) return; // a parked world streamed for the view only: it has no ticks
        long start = Stopwatch.GetTimestamp();
        Arrivals.Step();
        _points = CollisionEnabled ? Interests() : NoInterests;
        WantKnown(_points);
        WantColumns(_points);
        UnderFoot(_points);
        Redo();
        foreach (var want in _sources) want(_points);
        CountSolids();
        EvictLod0();
        SolidsTotalMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>The column offsets of a reach, nearest first, then by row and column: one fixed order.</summary>
    (int dx, int dz)[] Ring(int radius)
    {
        if (_rings.TryGetValue(radius, out var ring)) return ring;
        var list = new List<(int, int)>();
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
            list.Add((dx, dz));
        list.Sort(static (a, b) => (a.Item1 * a.Item1 + a.Item2 * a.Item2, a.Item2, a.Item1).CompareTo((b.Item1 * b.Item1 + b.Item2 * b.Item2, b.Item2, b.Item1)));
        return _rings[radius] = list.ToArray();
    }

    /// <summary>A column's square of the map (x and z, m).</summary>
    static Rect2 SquareOf(int cx, int cz) => new(cx * S, cz * S, S, S);

    static (int, int) ColumnOf(Vector3 p) => ((int)MathF.Floor(p.X / S), (int)MathF.Floor(p.Z / S));

    /// <summary>Whether a column is within some point's reach (round it, or round where it will be: <see cref="Interest.Ahead"/>), and so many more columns.</summary>
    static bool InReach(int cx, int cz, IReadOnlyList<Interest> points, int slack)
    {
        foreach (Interest p in points)
            if (Within(cx, cz, p.At, p.Radius + slack) || Within(cx, cz, p.Ahead, p.Radius + slack)) return true;
        return false;
    }

    static bool Within(int cx, int cz, Vector3 at, int columns)
    {
        var (pcx, pcz) = ColumnOf(at);
        return Math.Max(Math.Abs(cx - pcx), Math.Abs(cz - pcz)) <= columns;
    }

    /// <summary>
    /// Columns out of every reach (with a column of slack, so hovering on a border never thrashes) go; those in reach and not yet live are
    /// asked for. One whose copy a whole map over is in reach (a point gone round the map's edge) moves there instead, nothing rebuilt.
    /// </summary>
    void WantColumns(IReadOnlyList<Interest> points)
    {
        List<(int, int)> gone = null;
        foreach (var (key, c) in _live)
            if (!InReach(c.Cx, c.Cz, points, 1)) (gone ??= new()).Add(key);
        foreach (var (key, a) in _coming)
            if (!InReach(a.Cx, a.Cz, points, 1)) (gone ??= new()).Add(key);
        if (gone != null)
            foreach (var key in gone)
            {
                (int, int)? copy = CopyInReach(key, points);
                if (_live.Remove(key, out LiveColumn c))
                {
                    if (copy != null) Move(c, copy.Value);
                    else FreeColumn(c);
                }
                if (_coming.Remove(key, out ColumnArrival a))
                {
                    if (copy == null) Arrivals.Drop(a);
                    else
                    {
                        (a.Cx, a.Cz) = copy.Value;
                        _coming[copy.Value] = a;
                    }
                }
            }
        foreach (Interest p in points)
        for (int ahead = 0; ahead < 2; ahead++)
        {
            var (pcx, pcz) = ColumnOf(ahead == 0 ? p.At : p.Ahead);
            foreach (var (dx, dz) in Ring(p.Radius))
            {
                var key = (pcx + dx, pcz + dz);
                if (!_live.ContainsKey(key) && !_coming.ContainsKey(key)) RequestColumn(key.Item1, key.Item2);
            }
        }
    }

    /// <summary>
    /// Nothing enters a column before its collision is live, at any speed: the columns round each moving point's own (one each way, more
    /// than any body crosses in a tick) are live before anything moves on this tick (a point held still waits for them on their tick).
    /// One still coming is put live now (<see cref="SolidQueue.Now"/>); one not yet asked for is asked for and put live now. Its reach
    /// ahead (<see cref="Interest.Ahead"/>) keeps this to a jump's, a backlog's or a hold-up's rare case.
    /// </summary>
    void UnderFoot(IReadOnlyList<Interest> points)
    {
        foreach (Interest p in points)
        {
            if (p.Still) continue;
            var (pcx, pcz) = ColumnOf(p.At);
            foreach (var (dx, dz) in Ring(1))
            {
                var key = (pcx + dx, pcz + dz);
                if (_live.ContainsKey(key)) continue;
                KnowNow(key.Item1, key.Item2);
                if (!_coming.TryGetValue(key, out ColumnArrival a))
                {
                    RequestColumn(key.Item1, key.Item2);
                    a = _coming[key];
                }
                Arrivals.Now(a);
            }
        }
        foreach (Interest p in points)
            if (!p.Still && !CollisionAround(p.At, 1)) { EnteredUnlive++; break; }
    }

    /// <summary>Ticks something was let move with a column round it not live (a column that faulted: asked for again; tests hold it at none).</summary>
    public int EnteredUnlive { get; private set; }

    /// <summary>
    /// A column asked for on this tick: the chunks edits have touched are captured now, as they stand; the rest are the generated ground,
    /// read on the worker. Which chunks it holds (its heights' range and the touched ones) is worked out there too.
    /// </summary>
    void RequestColumn(int cx, int cz)
    {
        var a = new ColumnArrival { Streamer = this, Cx = cx, Cz = cz, BuiltX = cx, BuiltZ = cz, Of = _world.Now };
        ChunkStore store = World.Terrain.Store;
        SortedSet<int> touched = World.Terrain.TouchedYs(cx, cz);
        var captured = new Dictionary<int, ChunkNeighborhood>();
        if (touched != null) foreach (int y in touched) captured[y] = store.CaptureNeighborhood(new Int3(cx, y, cz));
        PlanetTerrainSource source = World.Source;
        BaseCache ground = store.Base;
        a.Work = SolidQueue.Build(() => BuildColumn(a, source, ground, captured));
        a.Building = a.Work.Task;
        _coming[(cx, cz)] = a;
        Arrivals.Request(a);
    }

    static void BuildColumn(ColumnArrival a, PlanetTerrainSource source, BaseCache ground, Dictionary<int, ChunkNeighborhood> captured)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            var (lo, hi) = source.MeshRange(a.BuiltX, a.BuiltZ);
            foreach (int y in captured.Keys)
            {
                lo = Math.Min(lo, y);
                hi = Math.Max(hi, y);
            }
            var chunks = new List<(int, Vector3[], ulong)>();
            for (int y = lo; y <= hi; y++)
            {
                var key = new Int3(a.BuiltX, y, a.BuiltZ);
                Vector3[] faces = VoxelMeshing.GroundFaces(captured.TryGetValue(y, out ChunkNeighborhood hood) ? hood : VoxelMeshing.UndugHood(ground, key), out ulong hash);
                if (faces is { Length: > 0 }) chunks.Add((y, faces, hash));
            }
            a.Chunks = chunks.ToArray();
        }
        finally
        {
            a.BuildMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds; // (a fault is told on its tick: SolidQueue.Put)
        }
    }

    /// <summary>A column goes live on its tick: its ground's shapes, the chunks edited since it was asked for built again, and its trees.</summary>
    void Arrive(ColumnArrival a)
    {
        Forget(a);
        ColumnBuildMs += a.BuildMs;
        // Its trees are read from the far chunks round it: known by its tick (asked for first), else put live now; one that can't be (its
        // build faulted) holds the column back whole, asked for again on a later tick, so nothing of it is ever half live.
        KnowNow(a.Cx, a.Cz);
        if (!FarChunksKnown(a.Cx, a.Cz)) return;
        var c = new LiveColumn { Cx = a.Cx, Cz = a.Cz, BuiltX = a.BuiltX, BuiltZ = a.BuiltZ };
        c.Ground = new StaticBody3D { Name = $"Ground {a.BuiltX} {a.BuiltZ}", CollisionLayer = Layers.World, CollisionMask = 0 };
        foreach (var (y, faces, hash) in a.Chunks) SetChunk(c, y, faces, hash);
        PlaceColumn(c);
        AddChild(c.Ground); // whole, into the space at once (a shape added to a body already in it rebuilds the body's shape each time)
        _live[(c.Cx, c.Cz)] = c;
        foreach (int y in a.Redo) _redo.Add((c, y));
        PlantColumn(c);
    }

    /// <summary>A column passed over on its tick (its world gone, or its build faulted: reported): forgotten, so it is asked for again.</summary>
    void Lost(ColumnArrival a)
    {
        Forget(a);
        if (a.Error != null && a.Of.Current) Fault($"the collision of column {a.Cx},{a.Cz}", a.Error);
    }

    void Forget(ColumnArrival a)
    {
        if (_coming.TryGetValue((a.Cx, a.Cz), out ColumnArrival held) && held == a) _coming.Remove((a.Cx, a.Cz));
    }

    void SetChunk(LiveColumn c, int y, Vector3[] faces, ulong hash)
    {
        if (faces is not { Length: > 0 })
        {
            if (c.Chunks.Remove(y, out var gone)) { c.Ground.RemoveChild(gone.Shape); gone.Shape.QueueFree(); }
            return;
        }
        if (c.Chunks.TryGetValue(y, out var held))
        {
            ((ConcavePolygonShape3D)held.Shape.Shape).Data = faces;
            c.Chunks[y] = (held.Shape, hash);
            return;
        }
        var shape = new CollisionShape3D { Name = $"y{y}", Shape = new ConcavePolygonShape3D { Data = faces } };
        c.Ground.AddChild(shape);
        c.Chunks[y] = (shape, hash);
    }

    /// <summary>The ground's own bodies, a column's each, in a round of the map (m): for a question that isn't about the ground.</summary>
    public List<Rid> GroundBodies(Vector3 at, float round)
    {
        var bodies = new List<Rid>();
        foreach (LiveColumn c in _live.Values)
            if (MathF.Abs((c.Cx + 0.5f) * S - at.X) < round + S && MathF.Abs((c.Cz + 0.5f) * S - at.Z) < round + S) bodies.Add(c.Ground.GetRid());
        return bodies;
    }

    /// <summary>Its body at its copy in the frame: whole planets from the frame its shapes were built in.</summary>
    void PlaceColumn(LiveColumn c) => c.Ground.Position = new Vector3((c.Cx - c.BuiltX) * S, 0, (c.Cz - c.BuiltZ) * S);

    /// <summary>
    /// Taken out of the space at once (a node only queued to be freed would stay solid through the rest of the frame's ticks).
    /// </summary>
    void FreeColumn(LiveColumn c)
    {
        RemoveChild(c.Ground);
        c.Ground.QueueFree();
        FreeSolids(c);
    }

    /// <summary>
    /// Edits changed these chunks (frame keys, copies included). The drawing remeshes them on the clock; their collision is built again
    /// before anything moves again (<see cref="Redo"/>), that of a column still to arrive as it arrives.
    /// </summary>
    public void MarkDirty(IEnumerable<Int3> chunks)
    {
        long start = Stopwatch.GetTimestamp();
        foreach (Int3 key in chunks)
        {
            if (_live.TryGetValue((key.X, key.Z), out LiveColumn live)) _redo.Add((live, key.Y));
            else if (_coming.TryGetValue((key.X, key.Z), out ColumnArrival coming)) coming.Redo.Add(key.Y);
            RemeshDrawn(key);
        }
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Edits++;
        EditTotalMs += ms;
        EditWorstMs = Math.Max(EditWorstMs, ms);
    }

    /// <summary>The live chunks edits touched, each built again once from the store as it stands (in the frame its column was built in): their triangles on as many cores as there are (<see cref="Crew"/>), the shapes here.</summary>
    void Redo()
    {
        if (_redo.Count == 0) return;
        long start = Stopwatch.GetTimestamp();
        var chunks = _redo.Distinct().Where(r => _live.TryGetValue((r.Column.Cx, r.Column.Cz), out LiveColumn live) && live == r.Column).ToArray();
        _redo.Clear();
        var hoods = Array.ConvertAll(chunks, r => World.Terrain.Store.CaptureNeighborhood(new Int3(r.Column.BuiltX, r.Y, r.Column.BuiltZ)));
        var built = new (Vector3[] Faces, ulong Hash)[chunks.Length];
        Crew.Run(chunks.Length, i => built[i].Faces = VoxelMeshing.GroundFaces(hoods[i], out built[i].Hash));
        for (int i = 0; i < chunks.Length; i++) SetChunk(chunks[i].Column, chunks[i].Y, built[i].Faces, built[i].Hash);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Redone += chunks.Length;
        RedoTotalMs += ms;
        RedoWorstMs = Math.Max(RedoWorstMs, ms);
        EditTotalMs += ms;
        EditWorstMs = Math.Max(EditWorstMs, ms);
    }

    /// <summary>A column's copy a whole map over that some point's reach wants and that isn't live or coming already, if any.</summary>
    (int, int)? CopyInReach((int, int) key, IReadOnlyList<Interest> points)
    {
        int nx = World.Terrain.ChunksX, nz = World.Terrain.ChunksZ;
        for (int jz = -1; jz <= 1; jz++)
        for (int jx = -1; jx <= 1; jx++)
        {
            var copy = (key.Item1 + jx * nx, key.Item2 + jz * nz);
            if ((jx, jz) != (0, 0) && InReach(copy.Item1, copy.Item2, points, 0) && !_live.ContainsKey(copy) && !_coming.ContainsKey(copy)) return copy;
        }
        return null;
    }

    /// <summary>A live column moved to its copy a whole map over: its ground and trees there, the same shapes.</summary>
    void Move(LiveColumn c, (int, int) to)
    {
        (c.Cx, c.Cz) = to;
        _live[to] = c;
        PlaceColumn(c);
        c.Ground.ForceUpdateTransform(); // it collides there at once, not from the scene's next flush: what moves on this tick has it underfoot
        PlaceSolids(c);
        Arrivals.Moved(SquareOf(c.Cx, c.Cz));
    }

    void ClearColumns()
    {
        foreach (LiveColumn c in _live.Values) FreeColumn(c);
        _live.Clear();
        _redo.Clear();
        _coming.Clear();
        Arrivals.Clear();
        _points = NoInterests;
    }

    void CountSolids()
    {
        int shapes = 0, colliders = 0, bodies = 0, reach = 0;
        var (fcx, fcz) = _points.Count > 0 ? ColumnOf(_points[0].At) : (0, 0);
        foreach (LiveColumn c in _live.Values)
        {
            shapes += c.Chunks.Count;
            if (!c.Body.IsValid && !c.Crowns.IsValid) continue;
            bodies++;
            colliders += c.Solids.Count + c.CrownSolids.Count;
            reach = Math.Max(reach, Math.Max(Math.Abs(c.Cx - fcx), Math.Abs(c.Cz - fcz)));
        }
        CollisionBodies = shapes;
        SolidColliders = colliders;
        SolidBodies = bodies;
        SolidReach = reach;
        SolidsFocus = (fcx, fcz);
        bool ready = _points.Count > 0;
        foreach (Interest p in _points)
        {
            var (pcx, pcz) = ColumnOf(p.At);
            foreach (var (dx, dz) in Ring(p.Radius)) ready &= _live.ContainsKey((pcx + dx, pcz + dz));
        }
        SolidsReady = ready;
    }

    // ---- Questions the simulation asks (tick-side: what is live) ------------------------------------

    /// <summary>Whether every column within <paramref name="columns"/> of a point has its collision live (none has while collision is off: it goes on the next tick).</summary>
    public bool CollisionAround(Vector3 p, int columns)
    {
        if (!CollisionEnabled) return false;
        var (cx, cz) = ColumnOf(p);
        for (int dz = -columns; dz <= columns; dz++)
        for (int dx = -columns; dx <= columns; dx++)
            if (!_live.ContainsKey((cx + dx, cz + dz))) return false;
        return true;
    }

    /// <summary>
    /// Whether the ground at a point has collision to land on: its column is live. Beyond the collision's reach it hasn't, and a loose
    /// body there would fall through the world.
    /// </summary>
    public bool CollidesAt(Vector3 p) => CollisionEnabled && _live.ContainsKey(ColumnOf(p));

    /// <summary>Whether all the ground under a box has: every column it is over or under.</summary>
    public bool CollidesUnder(Vector3 min, Vector3 max)
    {
        if (!CollisionEnabled) return false;
        var (x0, z0) = ColumnOf(min);
        var (x1, z1) = ColumnOf(max);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            if (!_live.ContainsKey((cx, cz))) return false;
        return true;
    }

    /// <summary>Whether a collider is the ground's own, not something standing on it.</summary>
    public bool IsGround(GodotObject collider) => collider is StaticBody3D body && body.GetParent() == this;

    /// <summary>Which ground under a box and a plant's reach round it has now, to be asked later as it is on this tick (<see cref="CollidesAt"/>).</summary>
    public Func<Vector3, bool> Collided(Vector3 min, Vector3 max)
    {
        var live = new HashSet<(int, int)>();
        var (x0, z0) = ColumnOf(min - Vector3.One * TreeMargin);
        var (x1, z1) = ColumnOf(max + Vector3.One * TreeMargin);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            if (CollisionEnabled && _live.ContainsKey((cx, cz))) live.Add((cx, cz));
        return p => live.Contains(ColumnOf(p));
    }

    /// <summary>Whether a chunk has live collision (tests).</summary>
    public bool Collides(Int3 key) => _live.TryGetValue((key.X, key.Z), out LiveColumn c) && c.Chunks.ContainsKey(key.Y);

    /// <summary>
    /// Every live solid of the ground, in a fixed order, each with a hash of its shapes: its chunks, and each column's trees and rocks (a
    /// test's fingerprint of what collides; the other sources tell their own).
    /// </summary>
    public IEnumerable<(string What, ulong Hash)> LiveSolids()
    {
        var keys = new List<(int, int)>(_live.Keys);
        keys.Sort();
        foreach (var key in keys)
        {
            LiveColumn c = _live[key];
            var ys = new List<int>(c.Chunks.Keys);
            ys.Sort();
            foreach (int y in ys) yield return ($"ground {c.Cx},{y},{c.Cz}", c.Chunks[y].Hash);
            ulong trees = 1469598103934665603UL;
            foreach (FloraSolid s in c.Solids) trees = (trees ^ (ulong)s.Id) * 1099511628211UL;
            foreach (FloraSolid s in c.CrownSolids) trees = (trees ^ (ulong)s.Id ^ (ulong)s.Part) * 1099511628211UL;
            yield return ($"trees {c.Cx},{c.Cz} ({c.Solids.Count}+{c.CrownSolids.Count})", trees);
        }
    }
}
