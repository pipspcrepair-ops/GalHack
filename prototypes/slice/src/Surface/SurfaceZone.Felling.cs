using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Planets.Look;
using PlanetSurface.Terrain;
using Slice.Player;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// The one way a plant goes for good, whatever takes it (the Sleeper tool, a structure coming down on it, PLACE
/// clearing a site), and the planet's trees as the shared physics sees them, each by its own size: a vessel breaks one it has
/// the mass and speed for (<see cref="PhysicsWorld.ResolveContacts"/>), and it goes as a harvested tree goes.
/// </summary>
public partial class SurfaceZone : IFloraField
{
    /// <summary>How far round a felled plant anything resting on it is woken, and its stand-in looked for, m: a crown's reach.</summary>
    public const float TreeReach = 16f;

    /// <summary>What felled trees leave: stumps, and their trunks and crowns falling.</summary>
    public TreeFx Trees
    {
        get
        {
            if (_trees == null) AddChild(_trees = new TreeFx());
            return _trees;
        }
    }

    TreeFx _trees;

    /// <summary>
    /// A plant gone for good: on the planet's felled list (kept through streaming and saves), its colliders gone this
    /// frame and its far chunk rebuilt without it, and whatever rested on it woken (a craft landed on a crown comes
    /// down). Nothing falls: what PLACE and a test's clearing want. False if it was already gone.
    /// </summary>
    public bool Fell(long id, Vector3 at) => Fell(id, at, broken: false);

    /// <summary>
    /// <paramref name="broken"/>: broken by a vessel in this physics step. A heavy ship can break a dozen trees in one tick, and
    /// each streamer call walks every column (most of a millisecond): they all go in one call at the end of the tick
    /// (<see cref="TakeBroken"/>, after the physics host), before the next step. Until then each is felled to the rules all
    /// the same (<see cref="TreeAt"/>), so nothing is held up by it.
    /// </summary>
    bool Fell(long id, Vector3 at, bool broken)
    {
        if (!Planet.Felled.Add(id)) return false;
        Wildlife.Felled(id);
        _goneIds.Add(id);
        _goneAt.Add(at);
        if (!broken) TakeBroken();
        return true;
    }

    /// <summary>
    /// The plants and rocks in a structure's way where it is set down, whether or not they have streamed in: the one rule for PLACE and for a ship that lands
    /// among trees. Those with any part in the box of its blocks, a metre round it, or in the room over it (<paramref name="over"/>, m). Given its
    /// <paramref name="legs"/>, only those that its own blocks and legs would meet coming straight down there. Each with where it is rooted and how high
    /// it stands over the structure's origin.
    /// </summary>
    public List<(long Plant, N.Vector3 Root, float Top)> InTheWay(GalHack.Structures.Structure s, Transform3D frame, float over, GearLeg[] legs = null) =>
        Scatter.Standing(InTheWayLater(s, frame, over, legs));

    /// <summary>The same worked out by a worker, for a caller that knows ahead: read by <see cref="ScatterSolids.Standing"/>.</summary>
    public Task<List<(long Plant, N.Vector3 Root, float Top)>> InTheWayLater(GalHack.Structures.Structure s, Transform3D frame, float over, GearLeg[] legs = null) =>
        Scatter.InLater(frame, Way(s, over, legs, out Vector3 hi, out var parts), hi, parts);

    static Vector3 Way(GalHack.Structures.Structure s, float over, GearLeg[] legs, out Vector3 hi, out List<(Vector3 Lo, Vector3 Hi)> parts)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize, round = cell * 0.5f + (legs == null ? 1f : 0.5f);
        Vector3 lo = new Vector3(min.X, min.Y, min.Z) * cell - Vector3.One * round;
        hi = new Vector3(max.X, max.Y, max.Z) * cell + Vector3.One * round + Vector3.Up * over;
        parts = null;
        if (legs == null) return lo;
        parts = new();
        int wide = max.X - min.X + 1;
        int[] under = s.Undersides();
        for (int i = 0; i < under.Length; i++)
            if (under[i] != int.MaxValue)
            {
                Vector3 at = new Vector3(min.X + i % wide, under[i], min.Z + i / wide) * cell;
                parts.Add((at - Vector3.One * round, new Vector3(at.X + round, hi.Y, at.Z + round)));
            }
        foreach (GearLeg leg in legs)
        {
            Vector3 hip = leg.Hip.ToGodot();
            parts.Add((hip - new Vector3(round, leg.Length, round), new Vector3(hip.X + round, hi.Y, hip.Z + round)));
            lo.Y = Mathf.Min(lo.Y, hip.Y - leg.Length);
        }
        return lo;
    }

    public void Uproot(IEnumerable<(long Plant, N.Vector3 Root)> plants)
    {
        foreach (var (id, root) in plants) Fell(id, root.ToGodot(), broken: true);
        TakeBroken(); // in one call
    }

    /// <summary>
    /// A tree broken as a hull breaks one, far over the start and by an ID no plant has, while the game is still loading (<see cref="Vessels.Vessel.WarmUp"/>): the first one's code is
    /// compiled then, not in the tick a hull first breaks a tree. Nothing of it is left: it is on no list after, and it doesn't fall, so nothing of it is ever drawn.
    /// </summary>
    public void WarmUpFelling()
    {
        const long None = long.MinValue;
        var plants = Planet.Flora.Book.Plants;
        int tree = Enumerable.Range(0, plants.Count).FirstOrDefault(i => plants[i].Tree && plants[i].Near != null, -1);
        if (tree < 0 || Planet.Felled.Contains(None) || _toppling.Count > 0) return; // (no tree grows here for a hull to break)
        Flora kind = System.Enum.GetValues<Flora>().First(TreeFx.IsTree);
        Read(ChunkAt(Planet.Canonical(Start)));
        Sighting(None, Start, out _);
        Fell(new TerrainStreamer.PlantSighting(kind, Start + Vector3.Up * 5000f, 1f, None, tree, 0, Basis.Identity), Vector3.Forward, broken: true);
        TakeBroken();
        _toppling.Clear();
        Planet.Felled.Remove(None);
        Streamer.Fell(); // (its own copy of that list)
    }

    /// <summary>A plant's far chunk's trees are read now, as its felling would (<see cref="TakeBroken"/>): whether they weren't yet, which takes several ms in a dense wood.</summary>
    internal bool ReadTrees(Vector3 root) => Read(ChunkAt(Planet.Canonical(root)));

    readonly List<long> _goneIds = new();
    readonly List<Vector3> _goneAt = new();

    /// <summary>The trees felled since the streamer last heard: their colliders and far chunks go in one call, and whatever rested on them wakes.</summary>
    void TakeBroken()
    {
        if (_goneIds.Count == 0) return;
        foreach (Vector3 at in _goneAt) Read(ChunkAt(Planet.Canonical(at))); // known through the rebuild the felling starts
        Streamer.Fell(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_goneIds));
        foreach (Vector3 at in _goneAt) Physics.NotifyChanged(Region.Around(at.ToNumerics(), TreeReach));
        _goneIds.Clear();
        _goneAt.Clear();
    }

    /// <summary>Broken trees still to fall, one a tick (<see cref="Topple"/>): a dozen trunks and leaf bursts made at once overran the frame.</summary>
    public int Toppling => _toppling.Count;

    readonly Queue<(long Tick, System.Action Fall)> _toppling = new();

    /// <summary>
    /// The next broken tree's trunk and crown fall, once a tick of its world, from the tick after the one that broke it (which has the
    /// breaking to do): a falling trunk is a body, so on the world's ticks (T1.11), never its frames.
    /// </summary>
    void Topple()
    {
        if (_toppling.TryPeek(out var next) && next.Tick < Tick) _toppling.Dequeue().Fall();
    }

    /// <summary>
    /// A plant felled where it stands (cut through by the tool, broken by a structure): it goes (<see cref="Fell(long, Vector3)"/>),
    /// and a tree's trunk and crown topple away along <paramref name="away"/> as itself, a stump left. False if already gone.
    /// </summary>
    public bool Fell(in TerrainStreamer.PlantSighting s, Vector3 away) => Fell(s, away, broken: false);

    bool Fell(in TerrainStreamer.PlantSighting s, Vector3 away, bool broken)
    {
        // Its own trunk's size, read while it still stands.
        float size = Mathf.Clamp(s.Scale, 0.5f, 3f), height = 3.2f * size, radius = 0.28f * size;
        long id = s.Id;
        foreach (var (solid, _) in Streamer.SolidsNear(s.Root, 2.5f))
            if (solid.Id == id && solid.Fellable) { height = Mathf.Max(2f, solid.Extents.Y * 2f); radius = solid.Extents.X; }
        if (!Fell(id, s.Root, broken)) return false;
        if (!TreeFx.IsTree(s.Kind)) return true;
        GalHack.Plants.Plant species = SpeciesOf(s.Plant);
        Color leaf = TreeFx.LeafOf(s.Kind, species);
        Color bark = species == null ? new Color(0.36f, 0.25f, 0.16f) : new Color(species.Bark.R, species.Bark.G, species.Bark.B);
        Vector3 root = s.Root;
        Basis turn = s.Turn;
        Color tint = s.OwnTint;
        Mesh mesh = Streamer.MeshOf(s);
        void Fall()
        {
            Trees.Fell(root, away, height, radius, leaf, crown: true, bark, mesh, turn, custom: tint, stilts: species?.Genome.Perched == true);
            Trees.Leaves(root + Vector3.Up * height, leaf, 30, 1.8f);
        }
        if (broken) _toppling.Enqueue((Tick, Fall));
        else Fall();
        return true;
    }

    // ---- Hit points ----------------------------------------------------------------------------------

    /// <summary>Hit points worn off standing plants, and whole, by plant id: the Sleeper tool's blast, weapons, blades and hulls wear the one count.</summary>
    readonly Dictionary<long, (float Worn, float Max)> _plantWorn = new();

    /// <summary>The share of a plant's hit points it has left.</summary>
    float Left(long id) => _plantWorn.TryGetValue(id, out var hp) ? Mathf.Max(0f, 1f - hp.Worn / hp.Max) : 1f;

    public static bool IsBoulder(Flora kind) => kind is Flora.Rock or Flora.LavaRock or Flora.Crystal or Flora.IceShard;

    /// <summary>A plant's hit points whole (data/slice.json plants): by kind and size, a tree's by its species' trunk too.</summary>
    public float PlantMax(in TerrainStreamer.PlantSighting s)
    {
        Slice.Game.SliceRules.PlantRules r = Data.Rules.Plants;
        float size = Mathf.Clamp(s.Scale, 0.5f, 3f);
        float trunk = SpeciesOf(s.Plant) is { TrunkRadius: > 0f } sp ? Mathf.Clamp(sp.TrunkRadius / r.Trunk, 0.5f, 2f) : 1f;
        float hp = IsBoulder(s.Kind) ? r.Boulder * size : TreeFx.IsTree(s.Kind) ? r.Tree * size * trunk : r.Plant * size;
        return Mathf.Max(1f, Mathf.Round(hp)); // (whole, as a block's are)
    }

    /// <summary>A standing plant's hit points left and whole (the reticle's readout).</summary>
    public (float Hp, float Max) PlantHealth(in TerrainStreamer.PlantSighting s)
    {
        float max = PlantMax(s);
        return (Mathf.Max(0f, max - _plantWorn.GetValueOrDefault(s.Id).Worn), max);
    }

    /// <summary>
    /// Wears a standing plant (the tool's blast, a shot, a blast, a hull it stood up to): <paramref name="damage"/> hit points off
    /// it; gives the share of its whole that was (what it yields comes by that share). Spent, it is felled, falling away along
    /// <paramref name="away"/>; <paramref name="batch"/> fells it with the rest of the tick's (a blast takes many at once). One
    /// being shredded goes on down as it is (<see cref="Shred"/>).
    /// </summary>
    public float WearPlant(in TerrainStreamer.PlantSighting s, float damage, Vector3 away, bool batch = false)
    {
        if (_shredding.ContainsKey(s.Id)) return Shred(s, damage, 0f, blades: false);
        if (damage <= 0f || Planet.Felled.Contains(s.Id)) return 0f;
        if (Worn(s, damage, out float share)) Fell(s, away, broken: batch);
        return share;
    }

    /// <summary>Hit points off a plant's count: the share of its whole that was, and whether that was the last of them.</summary>
    bool Worn(in TerrainStreamer.PlantSighting s, float damage, out float share)
    {
        float max = PlantMax(s), done = _plantWorn.GetValueOrDefault(s.Id).Worn;
        share = Mathf.Min(damage, max - done) / max;
        if (done + damage < max)
        {
            _plantWorn[s.Id] = (done + damage, max);
            return false;
        }
        _plantWorn.Remove(s.Id);
        return true;
    }

    // ---- Shredding ----------------------------------------------------------------------------------

    /// <summary>A tree being eaten: as it stood, how it is drawn, and the tick a blade was last in it.</summary>
    sealed record Eaten(TerrainStreamer.PlantSighting Plant, ShreddingTree Look)
    {
        public long Bitten;
    }

    /// <summary>
    /// Trees a harvester is eating where they stand, by id (owner, 12 Dec: "the harvester's consume trees, so they shred rather than
    /// topple"): each drawn as itself going down through the cut until it is eaten, and only then felled. Its crown is stripped at the
    /// first bite; its trunk stands, as solid as any tree's, with the strength and the mass it has left.
    /// </summary>
    readonly Dictionary<long, Eaten> _shredding = new();

    /// <summary>The trees being eaten, still there to bite.</summary>
    public IEnumerable<TerrainStreamer.PlantSighting> Shredding => _shredding.Values.Select(e => e.Plant);

    /// <summary>A plant gone for good: felled, and not still being eaten.</summary>
    public bool Gone(long id) => Planet.Felled.Contains(id) && !_shredding.ContainsKey(id);

    /// <summary>How long what is left of a tree broken off as it was being eaten lies under the blades before it has gone to pieces, s.</summary>
    const float ScrapTime = 1f;

    /// <summary>
    /// Eats a standing plant where it stands, <paramref name="damage"/> hit points of it, a tree from <paramref name="cut"/> m up
    /// its trunk (where the blades meet it) down; gives the share of its whole that was, as <see cref="WearPlant"/> does. Nothing
    /// falls: a tree goes down through the cut and is gone, a low stump left. Smaller plants are worn away as ever.
    /// <paramref name="blades"/>: false for other harm to one already being eaten.
    /// </summary>
    public float Shred(in TerrainStreamer.PlantSighting s, float damage, float cut, bool blades = true)
    {
        if (!TreeFx.IsTree(s.Kind)) return WearPlant(s, damage, Vector3.Zero);
        if (damage <= 0f || Gone(s.Id)) return 0f;
        if (!_shredding.TryGetValue(s.Id, out Eaten eating))
        {
            Mesh mesh = Streamer.MeshOf(s);
            ShreddingTree look = mesh == null ? null : Trees.Shred(s.Root, mesh, s.Turn, TreeFx.LeafOf(s.Kind, SpeciesOf(s.Plant)), s.OwnTint, cut);
            _shredding[s.Id] = eating = new Eaten(s, look);
            Read(ChunkAt(Planet.Canonical(s.Root)));
            Streamer.Cut(s.Id);
            Physics.NotifyChanged(Region.Around(s.Root.ToNumerics(), TreeReach)); // (what rested on its crown)
        }
        if (blades) eating.Bitten = Tick;
        bool spent = Worn(eating.Plant, damage, out float share);
        eating.Look?.Eat(spent ? 1f : 1f - Left(s.Id));
        if (spent)
        {
            _shredding.Remove(s.Id);
            Fell(s.Id, s.Root, broken: true);
        }
        return share;
    }

    /// <summary>What is left of a tree broken off (by a hull too fast for its blades, a storm, PLACE) while it was being eaten: the blades have it a moment longer, then it has gone to pieces.</summary>
    void Scrap()
    {
        if (_shredding.Count == 0) return;
        foreach (var (id, e) in _shredding.ToList())
        {
            if (!Planet.Felled.Contains(id) || (Tick - e.Bitten) < ScrapTime * Godot.Engine.PhysicsTicksPerSecond) continue;
            _shredding.Remove(id);
            _plantWorn.Remove(id);
            e.Look?.QueueFree();
            Trees.Leaves(e.Plant.Root + Vector3.Up, TreeFx.LeafOf(e.Plant.Kind, SpeciesOf(e.Plant.Plant)), 30, 1.8f);
        }
    }

    /// <summary>A standing plant by its id, near a point (its near self over its far stand-in), or one being eaten.</summary>
    public bool Sighting(long id, Vector3 near, out TerrainStreamer.PlantSighting found)
    {
        found = default;
        if (_shredding.TryGetValue(id, out Eaten eating))
        {
            found = eating.Plant;
            return true;
        }
        bool any = false;
        foreach (TerrainStreamer.PlantSighting s in Streamer.FloraNear(near, TreeReach))
        {
            if (s.Id != id) continue;
            found = s;
            any = true;
            if (s.Variant >= 0) break;
        }
        return any;
    }

    /// <summary>The species a plant is, in the world's herbarium, or null for a rock.</summary>
    public GalHack.Plants.Plant SpeciesOf(int index)
    {
        var plants = Planet.Flora.Book.Plants;
        return index >= 0 && index < plants.Count ? plants[index] : null;
    }

    public bool TreeAt(object part, out FloraTree tree)
    {
        tree = default;
        if (Planet == null || part is not (Rid body, int shape)) return false;
        bool standing = Streamer.SolidHit(body, shape, out FloraSolid solid);
        Vector3 at = solid.Extents == Vector3.Zero ? PhysicsServer3D.BodyGetShapeTransform(body, shape).Origin : solid.Center;
        // The first flora met in a chunk (by a foot's ray, mostly, long before the hull is near): all its trees are read
        // then, not in the tick something breaks one.
        Read(ChunkAt(at));
        if (solid.Extents == Vector3.Zero)
        {
            // A crown with nothing else of its tree in its column: its tree by where it stands, whole, if it has a trunk
            // (a crown spilling over from the next column is its tree; a shrub's gives way to any structure).
            if (!CrownAt(at, out long of)) return false;
            tree = Planet.Felled.Contains(of) || !_trunks.TryGetValue(of, out var its) ? new FloraTree(of, 0f, 0f) : Standing(of, its, body);
            return true;
        }
        tree = new FloraTree(solid.Id, 0f, 0f);
        if (!standing) return true; // felled, its collider not yet gone: nothing left to hold
        if (solid.Fellable)
        {
            tree = Standing(solid.Id, (solid.Extents.X, MassOf(solid), solid.Center), body);
            return true;
        }
        if (FarBuilder.Solids?.Of(solid.Kind) is not { Wood: > 0 }) return false; // rock, a crystal's shard: never gives way
        if (!TrunkOf(solid.Id, solid.Center, out var trunk)) return false; // a limb: the tree is its trunk
        tree = Standing(solid.Id, trunk, body);
        return true;
    }

    /// <summary>A tree as it stands now: worn, it has less strength; being eaten, there is less of it.</summary>
    FloraTree Standing(long id, in (float Radius, float Mass, Vector3 Stem) its, Rid body)
    {
        N.Vector3 stem = (PhysicsServer3D.BodyGetState(body, PhysicsServer3D.BodyState.Transform).AsTransform3D() * its.Stem).ToNumerics();
        return _shredding.ContainsKey(id) ? new FloraTree(id, its.Radius, its.Mass * Left(id), 1f, stem) : new FloraTree(id, its.Radius, its.Mass, Left(id), stem);
    }

    /// <summary>
    /// A tree's mass by its own size, its stem's radius and its whole height, crown and all (<see cref="PhysicsRules.FloraData.MassOf"/>), kg.
    /// (The stem's, not its collider's: the lowest piece of that is as wide as the tree's foot.)
    /// </summary>
    float MassOf(in FloraSolid trunk) => SpeciesOf(trunk.Plant) is { } kind
        ? Physics.Rules.Flora.MassOf(kind.TrunkRadius * trunk.Scale, kind.Height * trunk.Scale)
        : Physics.Rules.Flora.MassOf(trunk.Extents.X, trunk.Extents.Y * 2f);

    /// <summary>
    /// The trees' trunks (id: radius, the tree's mass, where it stands) and crown shapes (where each stands: its tree) of every far chunk a lookup has needed,
    /// read from the chunk while it is in. Feet and hulls meet limbs and crowns every tick, and a chunk being rebuilt (a tree
    /// felled in it) lists nothing for a moment: what a tree is never changes, so it is read once and kept.
    /// </summary>
    readonly Dictionary<long, (float Radius, float Mass, Vector3 Stem)> _trunks = new();
    readonly Dictionary<(int, int, int), long> _crowns = new();
    readonly HashSet<(int, int)> _read = new();

    /// <summary>A crown shape's place (planet coordinates, as its column holds it), to the centimetre.</summary>
    static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.X * 100f), Mathf.RoundToInt(p.Y * 100f), Mathf.RoundToInt(p.Z * 100f));

    // A tree's trunk, and the tree a crown shape is, from what is read; not there, the far chunk round the place (planet
    // coordinates) is read again (it may have been read while still coming in). False if still unknown: it holds this tick.
    bool TrunkOf(long tree, Vector3 at, out (float Radius, float Mass, Vector3 Stem) trunk) => _trunks.TryGetValue(tree, out trunk) || Reread(at) && _trunks.TryGetValue(tree, out trunk);

    bool CrownAt(Vector3 at, out long tree) => _crowns.TryGetValue(Key(at), out tree) || Reread(at) && _crowns.TryGetValue(Key(at), out tree);

    static (int, int) ChunkAt(Vector3 at) => (Mathf.FloorToInt(at.X / FarBuilder.Size), Mathf.FloorToInt(at.Z / FarBuilder.Size));

    bool Reread(Vector3 at)
    {
        _read.Remove(ChunkAt(at));
        return Read(ChunkAt(at));
    }

    /// <summary>
    /// Reads a far chunk's trees, with a crown's reach round it (a limb's trunk, a crown's tree, may stand in the next one).
    /// False if it was read already. Done before a chunk is rebuilt for a felling, so its trees are known through the rebuild.
    /// </summary>
    bool Read((int x, int z) chunk)
    {
        if (!_read.Add(chunk)) return false;
        if (_read.Count > 256)
        {
            // A long journey: what is far behind is read again if ever needed.
            _read.Clear();
            _trunks.Clear();
            _crowns.Clear();
            _read.Add(chunk);
        }
        var middle = new Vector3((chunk.x + 0.5f) * FarBuilder.Size, 0f, (chunk.z + 0.5f) * FarBuilder.Size);
        foreach (var (s, _) in Streamer.SolidsNear(Planet.NearestCopy(middle, Focus()), FarBuilder.Size * 0.5f + TreeReach, canopies: true))
            if (s.IsCanopy) _crowns[Key(s.ShapeTransform.Origin)] = s.Id;
            else if (s.Fellable) _trunks[s.Id] = (s.Extents.X, MassOf(s), s.Center);
        return true;
    }

    public void Wear(long tree, float share, N.Vector3 point, N.Vector3 away)
    {
        if (Sighting(tree, point.ToGodot(), out TerrainStreamer.PlantSighting s)) WearPlant(s, share * PlantMax(s), away.ToGodot(), batch: true);
    }

    public void Fell(long tree, N.Vector3 point, N.Vector3 away)
    {
        if (Planet.Felled.Contains(tree)) return; // broken already this step (its trunk and crown both met), or gone
        // (One being eaten doesn't topple: what is left of it is the blades' a moment longer, <see cref="Scrap"/>.)
        if (!_shredding.ContainsKey(tree) && Sighting(tree, point.ToGodot(), out TerrainStreamer.PlantSighting plant)) Fell(plant, away.ToGodot(), broken: true);
        else Fell(tree, point.ToGodot(), broken: true);
    }
}
