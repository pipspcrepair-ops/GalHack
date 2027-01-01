using System;
using System.Linq;
using GalHack.Plants;
using GalHack.Terrain;
using System.Collections.Generic;
using System.Threading.Tasks;
using Planets.Gen;
using Planets.Look;
using Godot;
using PlanetSurface.World;
using GalHack.Physics.Engine;
using Layers = GalHack.Physics.Layers;
using static PlanetSurface.Terrain.TileGrid;

namespace PlanetSurface.Terrain;

/// <summary>
/// Solid flora: tree trunks, boulders and crowns, on the world's ticks with the ground they stand on (T1.11). A far chunk's finest level
/// (<see cref="Lod0Of"/>) is one build that both the drawing and the simulation read, so every tree stands exactly on its collider. On the
/// ticks, the far chunks round each interest point are asked for and become known (<see cref="SolidsNear"/>); a live column
/// (<see cref="LiveColumn"/>) gets one static physics body holding a cylinder or a box per trunk and boulder standing in it (the flora layer),
/// and one holding its crowns' hulls (the canopy layer, seen through: owner, 2 Dec). Shapes are shared between instances of one size.
/// Felled trees, and trees whose ground is dug away, lose their colliders on the tick it happens, and stay gone.
/// </summary>
public partial class TerrainStreamer
{
    /// <summary>A far chunk's finest level, built once on a worker for whoever asks first: the drawing, the simulation's ticks or a lookup.</summary>
    sealed class Lod0
    {
        public FarJob Job;
        public Task Task;
        public SolidQueue.Work Work;
    }

    readonly Dictionary<(int, int), Lod0> _lod0 = new();

    /// <summary>Far chunks (canonical) whose solids the simulation knows: live on a tick. And those asked for.</summary>
    readonly Dictionary<(int, int), FarJob> _known = new();
    readonly Dictionary<(int, int), KnownArrival> _knowing = new();

    sealed class KnownArrival : SolidQueue.Item
    {
        public TerrainStreamer Streamer;
        public (int, int) Key;
        public FarJob Job;
        public override bool Apply() { Streamer.Know(this); return true; }
        public override void Failed() => Streamer.Unknown(this);
        protected internal override Exception BuildError => Job.Error;
        public override string ToString() => $"far chunk {Key}";
    }

    /// <summary>How far a plant's parts reach from where it roots, at most, m: a column's solids are read from every far chunk this near it.</summary>
    const float TreeMargin = FarBuilder.Size / 2;

    /// <summary>The shapes the live columns' solids share, by size, with how many solids use each: one goes with its last user.</summary>
    readonly Dictionary<(bool, int, int, int), (Rid Shape, int Users)> _solidShapes = new();
    HashSet<long> _felledSnapshot = new();

    /// <summary>Trees being eaten where they stand (<see cref="Cut"/>), and the set as the builds under way read it.</summary>
    readonly HashSet<long> _cut = new();
    HashSet<long> _cutSnapshot = new();

    /// <summary>Solid colliders (trunks, boulders, crowns) in the live columns right now, the columns holding any, and the farthest of them from the first point (columns).</summary>
    public int SolidColliders { get; private set; }
    public int SolidBodies { get; private set; }
    public int SolidReach { get; private set; }

    /// <summary>Main-thread time spent on the solids' ticks since the game began, ms (tests read the difference over a stretch).</summary>
    public double SolidsTotalMs { get; private set; }

    /// <summary>Every column within reach of every interest point is live (its ground, trees and rocks in).</summary>
    public bool SolidsReady { get; private set; }

    /// <summary>The first interest point's column (frame coordinates) <see cref="SolidsReady"/> was last worked out for.</summary>
    public (int x, int z) SolidsFocus { get; private set; }

    /// <summary>A far chunk's finest level: the one already built or building, else begun now.</summary>
    Lod0 Lod0Of(int fx, int fz)
    {
        if (_lod0.TryGetValue((fx, fz), out Lod0 held)) return held;
        PlanetTerrainSource source = World.Source;
        GroundPalette palette = World.Palette;
        IReadOnlySet<long> dug = _dug, felled = _felledSnapshot, cut = _cutSnapshot;
        var job = new FarJob { Fx = fx, Fz = fz, Lod = 0, SpanX = (int)FarTiles.SpanX(fx), SpanZ = (int)FarTiles.SpanZ(fz), Of = _world.Now };
        var work = new SolidQueue.Work(() => GalHack.Testing.AllocMeter.Measure("far chunks", () => FarBuilder.Build(job, source, palette, dug, felled, cut)));
        Task.Run(() => work.Run());
        var lod0 = new Lod0 { Job = job, Task = work.Task, Work = work };
        return _lod0[(fx, fz)] = lod0;
    }

    /// <summary>A far chunk's finest level not wanted by the drawing or the simulation any more is let go.</summary>
    void EvictLod0()
    {
        List<(int, int)> gone = null;
        foreach (var key in _lod0.Keys)
            if (!_known.ContainsKey(key) && !_knowing.ContainsKey(key) && !(_far.TryGetValue(key, out FarChunk f) && (f.Lod == 0 || f.WantedLod == 0)))
                (gone ??= new()).Add(key);
        if (gone != null) foreach (var key in gone) _lod0.Remove(key);
    }

    /// <summary>The far chunks (canonical) a point's collision reads, and those it lets go of: every one within its columns' reach and a plant's, a far chunk each way at least.</summary>
    void FarRange(Interest p, float slack, Action<(int, int)> each)
    {
        double x = Mod(p.At.X, World.Terrain.Width), z = Mod(p.At.Z, World.Terrain.Height);
        float half = MathF.Max(FarBuilder.Size, (p.Radius + 1) * S + TreeMargin + p.AheadBy) + slack;
        for (int fz = (int)Math.Floor((z - half) / FarBuilder.Size); fz <= (int)Math.Floor((z + half) / FarBuilder.Size); fz++)
        for (int fx = (int)Math.Floor((x - half) / FarBuilder.Size); fx <= (int)Math.Floor((x + half) / FarBuilder.Size); fx++)
            each(FarTiles.Canonical(fx, fz));
    }

    readonly HashSet<(int, int)> _keepKnown = new();

    /// <summary>Far chunks out of every point's range (a far chunk of slack) are forgotten; those in range and not yet known are asked for, before any column that reads them.</summary>
    void WantKnown(IReadOnlyList<Interest> points)
    {
        _keepKnown.Clear();
        foreach (Interest p in points) FarRange(p, FarBuilder.Size, k => _keepKnown.Add(k));
        List<(int, int)> gone = null;
        foreach (var key in _known.Keys) if (!_keepKnown.Contains(key)) (gone ??= new()).Add(key);
        foreach (var key in _knowing.Keys) if (!_keepKnown.Contains(key)) (gone ??= new()).Add(key);
        if (gone != null)
            foreach (var key in gone)
            {
                _known.Remove(key);
                if (_knowing.Remove(key, out KnownArrival a)) Arrivals.Drop(a);
            }
        foreach (Interest p in points)
            FarRange(p, 0f, key =>
            {
                if (_known.ContainsKey(key) || _knowing.ContainsKey(key)) return;
                Lod0 lod0 = Lod0Of(key.Item1, key.Item2);
                var a = new KnownArrival { Streamer = this, Key = key, Job = lod0.Job, Building = lod0.Task, Work = lod0.Work, Of = lod0.Job.Of };
                _knowing[key] = a;
                Arrivals.Request(a);
            });
    }

    void Know(KnownArrival a)
    {
        Forget(a);
        _known[a.Key] = a.Job;
    }

    /// <summary>A far chunk passed over on its tick (its world gone, or its build faulted: reported, and its build let go so it is made again): forgotten, so it is asked for again.</summary>
    void Unknown(KnownArrival a)
    {
        Forget(a);
        if (a.Error == null || !a.Of.Current) return;
        Fault($"the solids of far chunk {a.Key}", a.Error);
        if (_lod0.TryGetValue(a.Key, out Lod0 held) && held.Job == a.Job) _lod0.Remove(a.Key);
    }

    void Forget(KnownArrival a)
    {
        if (_knowing.TryGetValue(a.Key, out KnownArrival held) && held == a) _knowing.Remove(a.Key);
    }

    /// <summary>Whether every far chunk a column's trees are read from is known.</summary>
    bool FarChunksKnown(int cx, int cz)
    {
        foreach (var key in FarChunksOf(cx, cz)) if (!_known.ContainsKey(key)) return false;
        return true;
    }

    /// <summary>A solid that stands: not felled, its plant's ground not dug from under it, and no crown of a tree being eaten.</summary>
    bool Stands(in FloraSolid s) => !World.Felled.Contains(s.Id) && !(s.IsCanopy && _cut.Contains(s.Id)) && !FarBuilder.Dug(_dug, s.RootX, s.RootZ);

    /// <summary>
    /// The solids standing in a column (frame key), from the known far chunks it lies in and near (a plant's limb can reach over the edge of
    /// the chunk that rolled it). They are always known by its tick: a far chunk is asked for before any column that reads it.
    /// </summary>
    List<FloraSolid> SolidsInColumn(int cx, int cz)
    {
        float x0 = Mod(cx, World.Terrain.ChunksX) * S, z0 = Mod(cz, World.Terrain.ChunksZ) * S;
        var list = new List<FloraSolid>();
        foreach (var key in FarChunksOf(cx, cz))
        {
            if (!_known.TryGetValue(key, out FarJob f)) throw new InvalidOperationException($"column {cx},{cz} went live before far chunk {key} was known");
            foreach (FloraSolid s in f.Solids)
                if (s.Center.X >= x0 && s.Center.X < x0 + S && s.Center.Z >= z0 && s.Center.Z < z0 + S && Stands(s))
                    list.Add(s);
        }
        return list;
    }

    /// <summary>The far chunks (canonical) a column's solids are read from: the ones it lies in and near, a plant's reach each way.</summary>
    HashSet<(int, int)> FarChunksOf(int cx, int cz)
    {
        float x0 = Mod(cx, World.Terrain.ChunksX) * S, z0 = Mod(cz, World.Terrain.ChunksZ) * S;
        var keys = new HashSet<(int, int)>();
        for (int fz = (int)MathF.Floor((z0 - TreeMargin) / FarBuilder.Size); fz <= (int)MathF.Floor((z0 + S + TreeMargin) / FarBuilder.Size); fz++)
        for (int fx = (int)MathF.Floor((x0 - TreeMargin) / FarBuilder.Size); fx <= (int)MathF.Floor((x0 + S + TreeMargin) / FarBuilder.Size); fx++)
            keys.Add(FarTiles.Canonical(fx, fz));
        return keys;
    }

    /// <summary>A column's far chunks known now, ahead of their tick (a column put live now needs its trees): one still coming is put live now.</summary>
    void KnowNow(int cx, int cz)
    {
        foreach (var key in FarChunksOf(cx, cz))
        {
            if (_known.ContainsKey(key)) continue;
            if (!_knowing.TryGetValue(key, out KnownArrival a))
            {
                Lod0 lod0 = Lod0Of(key.Item1, key.Item2);
                _knowing[key] = a = new KnownArrival { Streamer = this, Key = key, Job = lod0.Job, Building = lod0.Task, Work = lod0.Work, Of = lod0.Job.Of };
            }
            Arrivals.Now(a);
        }
    }

    /// <summary>A live column's trees and rocks, as they stand now.</summary>
    void PlantColumn(LiveColumn c)
    {
        FreeSolids(c);
        foreach (FloraSolid s in SolidsInColumn(c.Cx, c.Cz)) (s.IsCanopy ? c.CrownSolids : c.Solids).Add(s);
        c.Body = Body(c, c.Solids, Layers.Flora);
        c.Crowns = Body(c, c.CrownSolids, Layers.Canopy);
    }

    Rid Body(LiveColumn c, List<FloraSolid> solids, uint layer)
    {
        if (solids.Count == 0) return default;
        Rid body = PhysicsServer3D.BodyCreate();
        PhysicsServer3D.BodySetMode(body, PhysicsServer3D.BodyMode.Static);
        PhysicsServer3D.BodySetCollisionLayer(body, layer);
        PhysicsServer3D.BodySetCollisionMask(body, 0);
        foreach (FloraSolid s in solids) PhysicsServer3D.BodyAddShape(body, ShapeOf(s), s.ShapeTransform);
        PhysicsServer3D.BodySetState(body, PhysicsServer3D.BodyState.Transform, new Transform3D(Basis.Identity, ColumnOffset(c)));
        PhysicsServer3D.BodySetSpace(body, GetWorld3D().Space);
        return body;
    }

    /// <summary>Solids are kept in planet coordinates; a column's copy in the frame is whole planets away.</summary>
    Vector3 ColumnOffset(LiveColumn c) => new(
        (c.Cx - Mod(c.Cx, World.Terrain.ChunksX)) * S, 0f, (c.Cz - Mod(c.Cz, World.Terrain.ChunksZ)) * S);

    void PlaceSolids(LiveColumn c)
    {
        var at = new Transform3D(Basis.Identity, ColumnOffset(c));
        if (c.Body.IsValid) PhysicsServer3D.BodySetState(c.Body, PhysicsServer3D.BodyState.Transform, at);
        if (c.Crowns.IsValid) PhysicsServer3D.BodySetState(c.Crowns, PhysicsServer3D.BodyState.Transform, at);
    }

    readonly Dictionary<(int, int, int), Rid> _canopyShapes = new();

    /// <summary>A canopy part's convex shape at scale 1 (an instance's transform scales it).</summary>
    public static Rid MakeCanopyShape(Plant plant, int variant, int part)
    {
        var shape = PhysicsServer3D.ConvexPolygonShapeCreate();
        PhysicsServer3D.ShapeSetData(shape, plant.Canopy[variant][part].Select(p => new Vector3(p.X, p.Y, p.Z)).ToArray());
        return shape;
    }

    /// <summary>
    /// Every crown's convex shape of the world's species, made with the world (a bounded set): a hull is worked out from its points as it
    /// is made, so made as a column goes live it cost a tick up to 7.5 ms in a rainforest.
    /// </summary>
    void MakeCanopyShapes()
    {
        foreach (Plant plant in World.Flora.Book.Plants)
        {
            if (plant.Canopy == null) continue;
            for (int v = 0; v < plant.Canopy.Length; v++)
                for (int part = 0; part < (plant.Canopy[v]?.Length ?? 0); part++)
                    _canopyShapes[(plant.Index, v, part)] = MakeCanopyShape(plant, v, part);
        }
    }

    /// <summary>Shared by every tree of the species and mesh.</summary>
    Rid CanopyShape(FloraSolid s)
    {
        var key = (s.Plant, s.Variant, s.Part);
        if (!_canopyShapes.TryGetValue(key, out Rid shape)) _canopyShapes[key] = shape = MakeCanopyShape(World.Flora.Book.Plants[s.Plant], s.Variant, s.Part);
        return shape;
    }

    /// <summary>
    /// A shape shared by every solid of about one size: widths to 4 cm, heights to 20 cm, so a
    /// planet's trees need a few dozen shapes, not one each.
    /// </summary>
    Rid ShapeOf(FloraSolid s)
    {
        if (s.IsCanopy) return CanopyShape(s);
        var key = SizeOf(s);
        if (_solidShapes.TryGetValue(key, out var held))
        {
            _solidShapes[key] = (held.Shape, held.Users + 1);
            return held.Shape;
        }
        var e = new Vector3(key.Item2 / 25f, key.Item3 / 5f, key.Item4 / 25f);
        Rid shape;
        if (s.IsTrunk)
        {
            shape = PhysicsServer3D.CylinderShapeCreate();
            PhysicsServer3D.ShapeSetData(shape, new Godot.Collections.Dictionary { ["radius"] = e.X, ["height"] = e.Y * 2f });
        }
        else
        {
            shape = PhysicsServer3D.BoxShapeCreate();
            PhysicsServer3D.ShapeSetData(shape, e);
        }
        _solidShapes[key] = (shape, 1);
        return shape;
    }

    static (bool, int, int, int) SizeOf(FloraSolid s) =>
        (s.IsTrunk, Mathf.RoundToInt(s.Extents.X * 25f), Mathf.RoundToInt(s.Extents.Y * 5f), Mathf.RoundToInt(s.Extents.Z * 25f));

    /// <summary>
    /// A column's bodies go, and with them their hold on the shared shapes: one no column uses any more is freed (kept, every
    /// size met over the ground flown or walked stayed for good: 56, 497, 542 shapes over a warp test's three loops).
    /// </summary>
    void FreeSolids(LiveColumn c)
    {
        if (c.Crowns.IsValid) PhysicsServer3D.FreeRid(c.Crowns);
        if (c.Body.IsValid)
        {
            PhysicsServer3D.FreeRid(c.Body);
            foreach (FloraSolid s in c.Solids)
            {
                if (!_solidShapes.TryGetValue(SizeOf(s), out var held)) continue;
                if (held.Users > 1) _solidShapes[SizeOf(s)] = (held.Shape, held.Users - 1);
                else
                {
                    PhysicsServer3D.FreeRid(held.Shape);
                    _solidShapes.Remove(SizeOf(s));
                }
            }
        }
        c.Body = c.Crowns = default;
        c.Solids.Clear();
        c.CrownSolids.Clear();
    }

    void ClearSolids()
    {
        _known.Clear();
        _knowing.Clear();
        _lod0.Clear();
        _cut.Clear();
        _cutSnapshot = new HashSet<long>();
        _felledSnapshot = new HashSet<long>();
        foreach (Rid shape in _canopyShapes.Values) PhysicsServer3D.FreeRid(shape);
        _canopyShapes.Clear();
        SolidColliders = SolidBodies = SolidReach = 0;
        SolidsReady = false;
    }

    /// <summary>The server-side bodies and shapes go with it (its nodes go as its children).</summary>
    public override void _ExitTree()
    {
        foreach (LiveColumn c in _live.Values) FreeSolids(c);
        _live.Clear();
        ClearSolids();
        foreach (var (shape, _) in _solidShapes.Values) PhysicsServer3D.FreeRid(shape);
        _solidShapes.Clear();
    }

    // ---- Felling, digging, hits and queries -------------------------------------------------

    /// <summary>
    /// Trees were felled (their ids are already in <see cref="PlanetWorld.Felled"/>): their colliders go on this tick, and their
    /// far chunks are drawn again without them. Many at once in one call: the columns are walked and the felled set copied once.
    /// </summary>
    public void Fell(params ReadOnlySpan<long> ids)
    {
        Lose(ids, trunks: true);
        _felledSnapshot = new HashSet<long>(World.Felled);
        Redraw(ids, drawn: id => !_cut.Remove(id)); // (one being eaten had gone from the drawing already)
    }

    /// <summary>
    /// A blade is in a tree: it is drawn by whoever eats it from now on, so it goes from the scatter, and its crown holds nothing more;
    /// its trunk and limbs stand, as solid as ever, till it is eaten and felled (<see cref="Fell"/>).
    /// </summary>
    public void Cut(long id)
    {
        if (!_cut.Add(id)) return;
        _cutSnapshot = new HashSet<long>(_cut);
        Lose([id], trunks: false);
        Redraw([id], drawn: _ => true);
    }

    /// <summary>Plants' colliders in the live columns go: their crowns, and their trunks too.</summary>
    void Lose(ReadOnlySpan<long> ids, bool trunks)
    {
        foreach (LiveColumn c in _live.Values)
        {
            for (int i = 0; trunks && i < c.Solids.Count; i++)
                if (ids.Contains(c.Solids[i].Id)) PhysicsServer3D.BodySetShapeDisabled(c.Body, i, true);
            for (int i = 0; i < c.CrownSolids.Count; i++)
                if (ids.Contains(c.CrownSolids[i].Id)) PhysicsServer3D.BodySetShapeDisabled(c.Crowns, i, true);
        }
    }

    /// <summary>The far chunks of plants that were <paramref name="drawn"/> in them are drawn again.</summary>
    void Redraw(ReadOnlySpan<long> ids, Func<long, bool> drawn)
    {
        foreach (long id in ids)
        {
            if (!drawn(id)) continue;
            var key = FarBuilder.ChunkOfScatter(id);
            _lod0.Remove(key);
            if (_far.TryGetValue(key, out FarChunk f))
            {
                f.Lod = -1;
                f.Version++;
            }
        }
    }

    /// <summary>Everything felled changed at once (a load): every far chunk is drawn again, and every live column's trees stand as the record has them, on this tick.</summary>
    public void RefreshFelled()
    {
        // A far chunk made while a plant was gone has no solid of it: where one stands again, they are all made again.
        bool back = _felledSnapshot.Any(id => !World.Felled.Contains(id));
        _felledSnapshot = new HashSet<long>(World.Felled);
        _lod0.Clear();
        if (back)
        {
            foreach (KnownArrival a in _knowing.Values) Arrivals.Drop(a);
            _knowing.Clear();
            _known.Clear();
            foreach (LiveColumn c in _live.Values) foreach (var (fx, fz) in FarChunksOf(c.Cx, c.Cz)) Lod0Of(fx, fz); // (all begun at once, each on a worker)
            foreach (LiveColumn c in _live.Values) KnowNow(c.Cx, c.Cz);
        }
        foreach (FarChunk f in _far.Values)
        {
            f.Lod = -1;
            f.Version++;
        }
        foreach (LiveColumn c in _live.Values) PlantColumn(c);
        _coverCells.Clear(); // (laid out again, less what the record says is uprooted)
        _coverDirty = true;
    }

    /// <summary>Ground was dug from under plants (canonical cells, in <see cref="_dug"/> already): the live columns round it stand again without them, on this tick.</summary>
    void DugSolids(HashSet<(int, int)> farChunks, List<(int, int)> cells)
    {
        foreach (var key in farChunks) _lod0.Remove(key);
        int nx = World.Terrain.ChunksX, nz = World.Terrain.ChunksZ, reach = (int)(TreeMargin / S);
        foreach (LiveColumn c in _live.Values)
            foreach (var (x, z) in cells)
            {
                // (Columns apart, the short way round the map.)
                int dx = Mod(x / S - c.Cx, nx), dz = Mod(z / S - c.Cz, nz);
                if (Math.Min(dx, nx - dx) > reach || Math.Min(dz, nz - dz) > reach) continue;
                PlantColumn(c);
                break;
            }
    }

    /// <summary>The solid a ray hit (by the body and shape index the physics server reports), if it is one.</summary>
    public bool SolidHit(Rid body, int shape, out FloraSolid solid)
    {
        solid = default;
        foreach (LiveColumn c in _live.Values)
        {
            List<FloraSolid> list = body == c.Body ? c.Solids : body == c.Crowns ? c.CrownSolids : null;
            if (list == null || shape < 0 || shape >= list.Count) continue;
            FloraSolid hit = list[shape];
            long id = hit.Id;
            // A canopy is its tree: what you hit through it is the trunk, so the tool still aims at (and fells) the tree.
            solid = hit.IsCanopy ? c.Solids.Find(s => s.Id == id) : hit;
            return !World.Felled.Contains(solid.Id);
        }
        return false;
    }

    /// <summary>
    /// The trunks, boulders and other solids the scatter puts in one far chunk (canonical chunk coordinates), as its finest level builds
    /// them (the same build), without streaming it in: for anything that must know what stands on ground nobody is near. Their centres
    /// are canonical; felled and dug ones are left out as of when it was begun.
    /// </summary>
    public Task<List<FloraSolid>> SolidsOfChunk(int fx, int fz)
    {
        Lod0 lod0 = Lod0Of(fx, fz);
        FarJob job = lod0.Job;
        return lod0.Task.ContinueWith(_ => job.Error != null ? throw job.Error : job.Solids ?? new List<FloraSolid>());
    }

    /// <summary>The known solids near a point (frame coordinates, returned in the frame), for tests and stuck-safety: what the ticks have made known, standing.</summary>
    public IEnumerable<(FloraSolid solid, Vector3 offset)> SolidsNear(Vector3 p, float radius, bool canopies = false)
    {
        foreach (var ((fx, fz), f) in _known)
        {
            Vector3 offset = FarTiles.Copy(fx, fz, p) - new Vector3(fx * FarBuilder.Size, 0f, fz * FarBuilder.Size);
            // A chunk wholly out of reach is passed over without reading its solids (their centres lie within a plant's reach of it).
            float x0 = fx * FarBuilder.Size + offset.X, z0 = fz * FarBuilder.Size + offset.Z;
            if (p.X + radius < x0 - TreeMargin || p.X - radius > x0 + FarBuilder.Size + TreeMargin || p.Z + radius < z0 - TreeMargin || p.Z - radius > z0 + FarBuilder.Size + TreeMargin) continue;
            foreach (FloraSolid s in f.Solids)
            {
                Vector3 c = s.Center + offset;
                if (s.IsCanopy && !canopies || Mathf.Abs(c.X - p.X) > radius || Mathf.Abs(c.Z - p.Z) > radius || !Stands(s)) continue;
                yield return (s, offset);
            }
        }
    }

    /// <summary>
    /// Whether a trunk or a boulder stands within <paramref name="clearance"/> of a point (frame
    /// coordinates): what a navigation grid marks blocked, so walkers path round them. Answers from
    /// the known far chunks, so it reaches beyond the colliders.
    /// </summary>
    public bool BlockedAt(Vector3 p, float clearance)
    {
        foreach (var (s, offset) in SolidsNear(p, 8f))
        {
            Vector3 l = s.Basis.Transposed() * (p - offset - s.Center);
            float dx = s.IsTrunk ? Mathf.Max(0f, new Vector2(l.X, l.Z).Length() - s.Extents.X) : Mathf.Max(0f, Mathf.Abs(l.X) - s.Extents.X);
            float dz = s.IsTrunk ? 0f : Mathf.Max(0f, Mathf.Abs(l.Z) - s.Extents.Z);
            if (dx * dx + dz * dz <= clearance * clearance) return true;
        }
        return false;
    }

    /// <summary>Scatter instances of one kind near a point, as drawn at the finest level (frame coordinates), for tests.</summary>
    public IEnumerable<Transform3D> FloraNear(Flora kind, Vector3 p, float radius)
    {
        foreach (FarChunk f in _far.Values)
        {
            if (f.Lod != 0 || f.Node == null || f.Flora == null) continue;
            foreach (FloraBatch b in f.Flora)
            {
                if (b.Kind != kind) continue;
                float[] m = b.Buffer;
                for (int i = 0; i < b.Count; i++)
                {
                    int o = i * 16;
                    var t = new Transform3D(new Basis(new Vector3(m[o], m[o + 4], m[o + 8]), new Vector3(m[o + 1], m[o + 5], m[o + 9]), new Vector3(m[o + 2], m[o + 6], m[o + 10])), new Vector3(m[o + 3], m[o + 7], m[o + 11]) + f.Node.Position);
                    if (Mathf.Abs(t.Origin.X - p.X) <= radius && Mathf.Abs(t.Origin.Z - p.Z) <= radius) yield return t;
                }
            }
        }
    }

    /// <summary>
    /// Stuck-safety for solid flora: if a body's core (its axis, from <paramref name="radius"/> above its
    /// feet to <paramref name="radius"/> below its top) is inside a trunk or a boulder, where its feet
    /// should go instead: beside it, clear by its radius. Null when it isn't inside one. Only a solid whose
    /// collider stands there counts (the engine is asked): one still waiting for its collider can't have
    /// trapped anyone.
    /// </summary>
    public Vector3? OutOfSolids(Vector3 feet, float height, float radius)
    {
        if (World == null) return null;
        // Trunks and boulders stand on the ground: a room dug under one is no reason to be thrown out onto it.
        if (feet.Y < World.Terrain.Natural(feet.X, feet.Z) - 2.5f) return null;
        foreach (var (s, offset) in SolidsNear(feet, 8f))
        {
            for (int k = 0; k <= 2; k++)
            {
                Vector3 p = feet + Vector3.Up * Mathf.Lerp(radius, Mathf.Max(radius, height - radius), k / 2f) - offset;
                if (!s.Contains(p) || !FloraAt(p + offset)) continue;
                Vector3 beside = s.Beside(p, radius + 0.05f) + offset;
                float ground = World.Terrain.Natural(beside.X, beside.Z);
                return new Vector3(beside.X, Mathf.Max(feet.Y, ground + 0.05f), beside.Z);
            }
        }
        return null;
    }

    /// <summary>A flora collider holds this point (frame coordinates).</summary>
    bool FloraAt(Vector3 p) => IsInsideTree() && WorldQuery.Of(this).Holds(p, Mask.Trees);
}
