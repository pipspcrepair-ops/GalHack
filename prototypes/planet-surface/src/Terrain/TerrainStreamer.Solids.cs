using System;
using System.Linq;
using GalHack.Plants;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Planets.Gen;
using Planets.Look;
using Godot;
using PlanetSurface.World;
using GalHack.Physics.Engine;
using Layers = GalHack.Physics.Layers;

namespace PlanetSurface.Terrain;

/// <summary>
/// Solid flora: tree trunks, boulders and crowns get colliders in the near rings only, exactly where the
/// ground has collision (<see cref="CollisionRadius"/> columns round the player). The level-0 far
/// chunks list their solid instances on the workers (<see cref="FarJob.Solids"/>); here each near
/// 16 m column gets one static physics body holding a cylinder or a box per trunk and boulder (the
/// flora layer), and one holding its crowns' hulls (the canopy layer, seen through: owner, 2 Dec),
/// added and dropped with the column. Shapes are shared between instances of one size. Felled trees lose
/// their collider in the frame they are felled, and stay gone (<see cref="PlanetWorld.Felled"/>).
/// </summary>
public partial class TerrainStreamer
{
    sealed class SolidColumn
    {
        public int Cx, Cz;
        /// <summary>Its trunks and boulders (each the shape of its index there), and its crowns.</summary>
        public Rid Body, Crowns;
        public readonly List<FloraSolid> Solids = new(), CrownSolids = new();
    }

    readonly Dictionary<(int, int), SolidColumn> _solidColumns = new();
    /// <summary>The shapes the near columns' solids share, by size, with how many solids use each: one goes with its last user.</summary>
    readonly Dictionary<(bool, int, int, int), (Rid Shape, int Users)> _solidShapes = new();
    HashSet<long> _felledSnapshot = new();

    /// <summary>Solid colliders (trunks and boulders) in the near columns right now.</summary>
    public int SolidColliders { get; private set; }

    /// <summary>Main-thread time spent on the solid flora's bodies since the game began, ms (tests read the difference over a stretch of frames).</summary>
    public double SolidsTotalMs { get; private set; }

    /// <summary>Near columns with a solid-flora body, and the farthest of them from the focus (columns).</summary>
    public int SolidBodies { get; private set; }
    public int SolidReach { get; private set; }

    /// <summary>Every column within collision reach of the focus has its solid flora in (bodies built, or none to build).</summary>
    public bool SolidsReady { get; private set; }

    /// <summary>The focus column (frame coordinates) <see cref="SolidsReady"/> was last worked out for.</summary>
    public (int x, int z) SolidsFocus { get; private set; }

    void UpdateSolids(int fcx, int fcz, long frameStart)
    {
        // Out of reach: dropped, with a column of slack as the ground's collision has.
        List<(int, int)> gone = null;
        foreach (var (key, c) in _solidColumns)
            if (!CollisionEnabled || Mathf.Max(Mathf.Abs(c.Cx - fcx), Mathf.Abs(c.Cz - fcz)) > CollisionRadius + 1)
                (gone ??= new List<(int, int)>()).Add(key);
        if (gone != null)
            foreach (var key in gone)
            {
                FreeSolids(_solidColumns[key]);
                _solidColumns.Remove(key);
            }
        if (!CollisionEnabled)
        {
            SolidsReady = false;
            return;
        }

        // In reach: built from the level-0 far chunk's list once it is in, a few per frame within budget.
        bool ready = true;
        for (int dz = -CollisionRadius; dz <= CollisionRadius; dz++)
        for (int dx = -CollisionRadius; dx <= CollisionRadius; dx++)
        {
            var key = (fcx + dx, fcz + dz);
            if (_solidColumns.ContainsKey(key)) continue;
            ready = false;
            if (Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds > UploadBudgetMs * 1.5) continue;
            if (!SolidsOfColumn(key.Item1, key.Item2, out List<FloraSolid> list)) continue;
            var column = new SolidColumn { Cx = key.Item1, Cz = key.Item2 };
            Build(column, list);
            _solidColumns[key] = column;
        }

        int colliders = 0, bodies = 0, reach = 0;
        foreach (SolidColumn c in _solidColumns.Values)
        {
            if (!c.Body.IsValid && !c.Crowns.IsValid) continue;
            bodies++;
            colliders += c.Solids.Count + c.CrownSolids.Count;
            reach = Mathf.Max(reach, Mathf.Max(Mathf.Abs(c.Cx - fcx), Mathf.Abs(c.Cz - fcz)));
        }
        SolidColliders = colliders;
        SolidBodies = bodies;
        SolidReach = reach;
        SolidsReady = ready;
        SolidsFocus = (fcx, fcz);
    }

    /// <summary>
    /// The solids standing in a column (frame key), if its level-0 far chunk is in: from that chunk and its neighbours,
    /// since a tree's limb can reach over the edge of the chunk that rolled the tree (its middle in the next one).
    /// </summary>
    bool SolidsOfColumn(int cx, int cz, out List<FloraSolid> list)
    {
        list = null;
        int ccx = Mod(cx, World.Terrain.ChunksX), ccz = Mod(cz, World.Terrain.ChunksZ);
        int per = FarBuilder.Size / S;
        int fx = ccx / per, fz = ccz / per; // the far grid tiles the planet, a chunk cut short before a seam included
        if (!_far.TryGetValue((fx, fz), out FarChunk home) || home.Lod != 0 || home.Solids == null) return false;
        list = new List<FloraSolid>();
        float x0 = ccx * S, z0 = ccz * S;
        int farX = (World.Terrain.ChunksX + per - 1) / per, farZ = (World.Terrain.ChunksZ + per - 1) / per;
        var seen = new HashSet<(int, int)>();
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var key = (Mod(fx + dx, farX), Mod(fz + dz, farZ));
                if (!seen.Add(key) || !_far.TryGetValue(key, out FarChunk f) || f.Lod != 0 || f.Solids == null) continue;
                foreach (FloraSolid s in f.Solids)
                    if (s.Center.X >= x0 && s.Center.X < x0 + S && s.Center.Z >= z0 && s.Center.Z < z0 + S && !World.Felled.Contains(s.Id))
                        list.Add(s);
            }
        return true;
    }

    /// <summary>A column's static bodies, placed at its copy in the frame: one for its trunks and boulders, one for its crowns.</summary>
    void Build(SolidColumn c, List<FloraSolid> solids)
    {
        c.Solids.Clear();
        c.CrownSolids.Clear();
        foreach (FloraSolid s in solids) (s.IsCanopy ? c.CrownSolids : c.Solids).Add(s);
        c.Body = Body(c, c.Solids, Layers.Flora);
        c.Crowns = Body(c, c.CrownSolids, Layers.Canopy);
    }

    Rid Body(SolidColumn c, List<FloraSolid> solids, uint layer)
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
    Vector3 ColumnOffset(SolidColumn c) => new(
        (c.Cx - Mod(c.Cx, World.Terrain.ChunksX)) * S, 0f, (c.Cz - Mod(c.Cz, World.Terrain.ChunksZ)) * S);

    readonly Dictionary<(int, int, int), Rid> _canopyShapes = new();

    /// <summary>A canopy part's convex shape at scale 1 (an instance's transform scales it).</summary>
    public static Rid MakeCanopyShape(Plant plant, int variant, int part)
    {
        var shape = PhysicsServer3D.ConvexPolygonShapeCreate();
        PhysicsServer3D.ShapeSetData(shape, plant.Canopy[variant][part].Select(p => new Vector3(p.X, p.Y, p.Z)).ToArray());
        return shape;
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
    /// A column's body goes, and with it its hold on the shared shapes: one no column uses any more is freed (kept, every
    /// size met over the ground flown or walked stayed for good: 56, 497, 542 shapes over a warp test's three loops).
    /// </summary>
    void FreeSolids(SolidColumn c)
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

    /// <summary>A level-0 far chunk's flora was rebuilt (dug ground, a felled tree): its near columns, and its neighbours', take the new list at once.</summary>
    void SolidsChanged(int fx, int fz)
    {
        int per = FarBuilder.Size / S;
        int farX = (World.Terrain.ChunksX + per - 1) / per, farZ = (World.Terrain.ChunksZ + per - 1) / per;
        foreach (SolidColumn c in _solidColumns.Values)
        {
            // Its own columns, and its neighbours' (its trees' limbs can reach into them).
            int ox = Mod(Mod(c.Cx, World.Terrain.ChunksX) / per - fx + 1, farX), oz = Mod(Mod(c.Cz, World.Terrain.ChunksZ) / per - fz + 1, farZ);
            if (ox > 2 || oz > 2) continue;
            FreeSolids(c);
            if (SolidsOfColumn(c.Cx, c.Cz, out List<FloraSolid> list)) Build(c, list);
        }
    }

    void ShiftSolids(int dcx, int dcz)
    {
        var columns = new List<SolidColumn>(_solidColumns.Values);
        _solidColumns.Clear();
        foreach (SolidColumn c in columns)
        {
            c.Cx += dcx;
            c.Cz += dcz;
            _solidColumns[(c.Cx, c.Cz)] = c;
            var at = new Transform3D(Basis.Identity, ColumnOffset(c));
            if (c.Body.IsValid) PhysicsServer3D.BodySetState(c.Body, PhysicsServer3D.BodyState.Transform, at);
            if (c.Crowns.IsValid) PhysicsServer3D.BodySetState(c.Crowns, PhysicsServer3D.BodyState.Transform, at);
        }
    }

    void ClearSolids()
    {
        foreach (SolidColumn c in _solidColumns.Values) FreeSolids(c);
        _solidColumns.Clear();
        _felledSnapshot = new HashSet<long>();
        foreach (Rid shape in _canopyShapes.Values) PhysicsServer3D.FreeRid(shape);
        _canopyShapes.Clear();
        SolidColliders = SolidBodies = SolidReach = 0;
        SolidsReady = false;
    }

    public override void _ExitTree()
    {
        if (World != null) ClearSolids();
        foreach (var (shape, _) in _solidShapes.Values) PhysicsServer3D.FreeRid(shape);
        _solidShapes.Clear();
        foreach (Rid shape in _canopyShapes.Values) PhysicsServer3D.FreeRid(shape);
        _canopyShapes.Clear();
    }

    // ---- Felling, hits and queries ----------------------------------------------------------

    /// <summary>
    /// Trees were felled (their ids are already in <see cref="PlanetWorld.Felled"/>): their colliders go
    /// this frame, and their far chunks are rebuilt without them (the mesh, at every level of detail).
    /// Many at once in one call: the columns are walked and the felled set copied once, however many.
    /// </summary>
    public void Fell(params ReadOnlySpan<long> ids)
    {
        foreach (SolidColumn c in _solidColumns.Values)
        {
            for (int i = 0; i < c.Solids.Count; i++)
                if (ids.Contains(c.Solids[i].Id)) PhysicsServer3D.BodySetShapeDisabled(c.Body, i, true);
            for (int i = 0; i < c.CrownSolids.Count; i++)
                if (ids.Contains(c.CrownSolids[i].Id)) PhysicsServer3D.BodySetShapeDisabled(c.Crowns, i, true);
        }
        _felledSnapshot = new HashSet<long>(World.Felled);
        foreach (long id in ids)
        {
            var (fx, fz) = FarBuilder.ChunkOfScatter(id);
            if (_far.TryGetValue((fx, fz), out FarChunk f))
            {
                f.Solids?.RemoveAll(s => s.Id == id);
                f.Lod = -1;
                f.Version++;
            }
        }
    }

    /// <summary>Everything felled changed at once (a load): every far chunk's flora is rebuilt.</summary>
    public void RefreshFelled()
    {
        _felledSnapshot = new HashSet<long>(World.Felled);
        foreach (FarChunk f in _far.Values)
        {
            f.Lod = -1;
            f.Version++;
            f.Solids?.RemoveAll(s => World.Felled.Contains(s.Id));
        }
        foreach (SolidColumn c in _solidColumns.Values) FreeSolids(c);
        _solidColumns.Clear();
        // Every column builds again: not ready until a pass has built them, so nobody reads the
        // last pass's "ready" for columns that are gone.
        SolidsReady = false;
    }

    /// <summary>The solid a ray hit (by the body and shape index the physics server reports), if it is one.</summary>
    public bool SolidHit(Rid body, int shape, out FloraSolid solid)
    {
        solid = default;
        foreach (SolidColumn c in _solidColumns.Values)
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
    /// The trunks, boulders and other solids the scatter puts in one far chunk (canonical chunk coordinates), worked out on a
    /// worker exactly as the chunk's finest level builds them, felled trees and dug ground left out, without streaming it
    /// in: for anything that must know what stands on ground nobody is near. Their centres are canonical.
    /// </summary>
    public Task<List<FloraSolid>> SolidsOfChunk(int fx, int fz)
    {
        var source = World.Source;
        GroundPalette palette = World.Palette;
        HashSet<long> dug = _dugSnapshot, felled = _felledSnapshot;
        var job = new FarJob { Fx = fx, Fz = fz, Lod = 0, SpanX = FarBuilder.Span(fx, World.Terrain.Width), SpanZ = FarBuilder.Span(fz, World.Terrain.Height) };
        return Task.Run(() =>
        {
            FarBuilder.Build(job, source, palette, dug, felled);
            if (job.Error != null) throw job.Error;
            return job.Solids ?? new List<FloraSolid>();
        });
    }

    /// <summary>The loaded solids near a point (frame coordinates, returned in the frame), for tests and stuck-safety.</summary>
    public IEnumerable<(FloraSolid solid, Vector3 offset)> SolidsNear(Vector3 p, float radius, bool canopies = false)
    {
        double w = World.Terrain.Width, h = World.Terrain.Height;
        foreach (FarChunk f in _far.Values)
        {
            if (f.Lod != 0 || f.Solids == null) continue;
            var offset = new Vector3(
                (float)(NearestCopy(f.Fx * FarBuilder.Size, FarBuilder.Size, p.X, w) - f.Fx * FarBuilder.Size), 0f,
                (float)(NearestCopy(f.Fz * FarBuilder.Size, FarBuilder.Size, p.Z, h) - f.Fz * FarBuilder.Size));
            // A chunk wholly out of reach is passed over without reading its solids (their centres lie inside it).
            float x0 = f.Fx * FarBuilder.Size + offset.X, z0 = f.Fz * FarBuilder.Size + offset.Z;
            if (p.X + radius < x0 || p.X - radius > x0 + FarBuilder.Size || p.Z + radius < z0 || p.Z - radius > z0 + FarBuilder.Size) continue;
            foreach (FloraSolid s in f.Solids)
            {
                Vector3 c = s.Center + offset;
                if (s.IsCanopy && !canopies || Mathf.Abs(c.X - p.X) > radius || Mathf.Abs(c.Z - p.Z) > radius || World.Felled.Contains(s.Id)) continue;
                yield return (s, offset);
            }
        }
    }

    /// <summary>
    /// Whether a trunk or a boulder stands within <paramref name="clearance"/> of a point (frame
    /// coordinates): what a navigation grid marks blocked, so walkers path round them. Answers from
    /// the finest far rings' data, so it reaches beyond the colliders.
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
        if (feet.Y < World.GroundHeight(Mathx.WrapX(feet.X, World.Width), Mathx.Wrap(feet.Z, World.Height)) - 2.5f) return null;
        foreach (var (s, offset) in SolidsNear(feet, 8f))
        {
            for (int k = 0; k <= 2; k++)
            {
                Vector3 p = feet + Vector3.Up * Mathf.Lerp(radius, Mathf.Max(radius, height - radius), k / 2f) - offset;
                if (!s.Contains(p) || !FloraAt(p + offset)) continue;
                Vector3 beside = s.Beside(p, radius + 0.05f) + offset;
                float ground = World.GroundHeight(Mathx.WrapX(beside.X, World.Width), Mathx.Wrap(beside.Z, World.Height));
                return new Vector3(beside.X, Mathf.Max(feet.Y, ground + 0.05f), beside.Z);
            }
        }
        return null;
    }

    /// <summary>A flora collider holds this point (frame coordinates).</summary>
    bool FloraAt(Vector3 p) => IsInsideTree() && WorldQuery.Of(this).Holds(p, Mask.Trees);
}
