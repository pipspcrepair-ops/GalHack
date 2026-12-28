using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// A structure's collision shapes on its one body, kept per chunk (see
/// <see cref="StructureCollision"/>). Applying new chunk colliders touches only the chunks whose
/// hash changed, and in those only the shapes that are not the same: every other keeps its node, so
/// the engine keeps its cooked shape and only re-links the body's compound.
///
/// A door's shapes are its own (<see cref="DoorCollider"/>), all there from the start: a swing switches them (<see cref="Swing"/>)
/// and swaps nothing.
///
/// The same per-chunk colliders also furnish a cabin world's motionless copy of the interior.
/// </summary>
public sealed class StructureShapes
{
    CollisionObject3D _owner;
    readonly Dictionary<ChunkKey, (ulong hash, Dictionary<Solid, CollisionShape3D> shapes)> _chunks = new();

    /// <summary>What a shape is made of: a box's middle and size, or a hull's points as a hash and its first and last. Two alike in one chunk are told apart by their count.</summary>
    readonly record struct Solid(System.Numerics.Vector3 A, System.Numerics.Vector3 B, int Points, int Nth);

    /// <summary>Each chunk's doors, by cell: what stands while the door is shut, and while it is open.</summary>
    readonly Dictionary<ChunkKey, Dictionary<(int, int, int), (CollisionShape3D Shut, List<CollisionShape3D> Open)>> _doors = new();
    /// <summary>Doors swung before their chunk's shapes were in (a structure set down whole), and how each stands now.</summary>
    readonly Dictionary<(int, int, int), bool> _early = new();

    public StructureShapes(CollisionObject3D owner) => _owner = owner;

    /// <summary>A door opened or shut: its own shapes are switched, nothing is swapped.</summary>
    public void Swing(ChunkKey chunk, (int, int, int) cell, bool open)
    {
        if (!_doors.TryGetValue(chunk, out var doors) || !doors.TryGetValue(cell, out var d)) { _early[cell] = open; return; }
        if (d.Shut.Disabled != open) d.Shut.Disabled = open; // (set again, the body's every shape is linked again)
        foreach (CollisionShape3D s in d.Open) if (s.Disabled == open) s.Disabled = !open;
    }

    public CollisionObject3D Owner => _owner;
    public int ShapeCount { get; private set; }

    /// <summary>Its doors' shapes switched off now: how its doors stand as it collides (two runs of one seed are told apart by it).</summary>
    public int DoorShapesOff => _doors.Values.Sum(c => c.Values.Sum(d => (d.Shut.Disabled ? 1 : 0) + d.Open.Count(s => s.Disabled)));

    /// <summary>Every shape standing now (a door's switched off ones too).</summary>
    public IEnumerable<CollisionShape3D> All => _chunks.Values.SelectMany(c => c.shapes.Values);

    /// <summary>Goes up as any of its shapes is swapped, added or freed: whoever keeps something made from them makes it again by this, never by how many there are.</summary>
    public int Version { get; private set; }

    /// <summary>Chunks whose shapes were swapped by the last <see cref="Apply"/>.</summary>
    public int LastRebuilt { get; private set; }

    /// <summary>
    /// Brings the shapes in line with these chunks' colliders. Chunks not listed are kept,
    /// except those in <paramref name="removed"/>, which lose their shapes.
    /// </summary>
    public void Apply(IEnumerable<ChunkColliders> chunks, IEnumerable<ChunkKey> removed = null)
    {
        // A body the engine doesn't move (a base, a cabin world, a vessel: swept by its controller) is out of its space while its shapes
        // change: in it, Jolt rebuilt the body's whole compound for every shape added, so a crashed freighter's chunk of 300 shapes on a
        // body of thousands took 60 to 100 ms a tick for a thousand ticks. Out of it, the compound is built once as it goes back. (A body
        // the engine moves keeps its space: it has a velocity and contacts to keep.)
        Rid space = default;
        bool still = !_held && _owner is (StaticBody3D or CharacterBody3D) && _owner.IsInsideTree();
        if (still)
        {
            space = PhysicsServer3D.BodyGetSpace(_owner.GetRid());
            PhysicsServer3D.BodySetSpace(_owner.GetRid(), new Rid());
        }
        try { Swap(chunks, removed); }
        finally { if (still) PhysicsServer3D.BodySetSpace(_owner.GetRid(), space); }
    }

    void Swap(IEnumerable<ChunkColliders> chunks, IEnumerable<ChunkKey> removed)
    {
        LastRebuilt = 0;
        if (removed != null)
            foreach (ChunkKey key in removed)
                if (_chunks.Remove(key, out var old))
                {
                    Free(old.shapes.Values);
                    _doors.Remove(key);
                    LastRebuilt++;
                    Version++;
                }

        foreach (ChunkColliders c in chunks)
        {
            _chunks.TryGetValue(c.Chunk, out var had);
            if (had.shapes != null && had.hash == c.Hash)
            {
                foreach (DoorCollider d in c.Doors) Swing(c.Chunk, d.Cell, d.IsOpen); // (another door set where one stood may stand otherwise)
                continue;
            }
            var shapes = new Dictionary<Solid, CollisionShape3D>(c.Boxes.Count + c.Hulls.Count + c.Doors.Count);
            foreach (BoxCollider box in c.Boxes) Boxed(box);
            _doors.Remove(c.Chunk);
            foreach (DoorCollider d in c.Doors)
            {
                bool open = _early.Remove(d.Cell, out bool now) ? now : d.IsOpen;
                if (!_doors.TryGetValue(c.Chunk, out var doors)) _doors[c.Chunk] = doors = new();
                doors[d.Cell] = (Boxed(d.Shut, door: true), d.Open.Select(b => Boxed(b, door: true)).ToList());
                Swing(c.Chunk, d.Cell, open);
            }
            foreach (HullCollider hull in c.Hulls)
            {
                var points = new System.HashCode();
                foreach (System.Numerics.Vector3 p in hull.Points) points.Add(p);
                Stand(new Solid(hull.Points[0], hull.Points[^1], points.ToHashCode() | 1, 0), () => new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = hull.Points.Select(p => p.ToGodot()).ToArray() } });
            }
            if (had.shapes != null) Free(had.shapes.Values);
            if (shapes.Count > 0) _chunks[c.Chunk] = (c.Hash, shapes);
            else _chunks.Remove(c.Chunk);
            LastRebuilt++;
            Version++;

            // (A door's are told apart from a wall's: they may be switched off.)
            CollisionShape3D Boxed(BoxCollider box, bool door = false) =>
                Stand(new Solid(box.Center, box.Size, door ? 2 : 0, 0), () => new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size.ToGodot() }, Position = box.Center.ToGodot() });

            // The one that stood here already, or a new one.
            CollisionShape3D Stand(Solid what, System.Func<CollisionShape3D> make)
            {
                while (shapes.ContainsKey(what)) what = what with { Nth = what.Nth + 1 };
                if (had.shapes == null || !had.shapes.Remove(what, out CollisionShape3D s))
                {
                    // A shape never processes: set apart from its body's mode, a zone parked or woken (ProcessMode) doesn't visit
                    // every one of a big hull's thousands of them, which cost a crossing 15 ms a hull each way.
                    s = make();
                    s.ProcessMode = Node.ProcessModeEnum.Disabled;
                    _owner.AddChild(s);
                    ShapeCount++;
                }
                return shapes[what] = s;
            }
        }
    }

    Rid _heldSpace;
    bool _held;

    /// <summary>
    /// A body held out of its space while many chunks go in over several ticks (a wreck made in play, nothing near it yet):
    /// in its space, or taken out and put back for each, it had its whole compound rebuilt every chunk (a drifting wreck's
    /// for every shape), so a big hull's last chunks cost tens of ms each. Held, each chunk costs its own shapes, and the
    /// compound is built once, as it goes back (<see cref="Return"/>).
    /// </summary>
    public void Hold()
    {
        // A moving body in a running zone keeps its space (it is swept every tick); parked, or still, it can be held.
        if (_held || _owner is not PhysicsBody3D || !_owner.IsInsideTree() || _owner is not StaticBody3D && _owner.CanProcess()) return;
        _heldSpace = PhysicsServer3D.BodyGetSpace(_owner.GetRid());
        PhysicsServer3D.BodySetSpace(_owner.GetRid(), new Rid());
        _held = true;
    }

    /// <summary>Back into its space after <see cref="Hold"/>, its compound built once.</summary>
    public void Return()
    {
        if (!_held) return;
        _held = false;
        if (GodotObject.IsInstanceValid(_owner)) PhysicsServer3D.BodySetSpace(_owner.GetRid(), _heldSpace);
    }

    /// <summary>Moves every shape to another body (a vessel becoming a free wreck keeps its exact shapes).</summary>
    public void MoveTo(CollisionObject3D owner)
    {
        Return();
        foreach (var (_, shapes) in _chunks.Values)
            foreach (CollisionShape3D s in shapes.Values)
                s.Reparent(owner, false);
        _owner = owner;
    }

    void Free(IEnumerable<CollisionShape3D> shapes)
    {
        foreach (CollisionShape3D s in shapes)
        {
            _owner.RemoveChild(s);
            s.QueueFree();
            ShapeCount--;
        }
    }
}

/// <summary>
/// A structure's cabin world (walkable-ship's proven approach): a world of its own (<see cref="OwnWorld"/>,
/// paused with the world it is in), holding a motionless copy of the structure's colliders at structure-local
/// coordinates. Anyone aboard walks here, so however the ship flies, the character controller
/// only ever sees a still room with the core's gravity pointing at the floor.
/// </summary>
public partial class CabinWorld : OwnWorld
{
    public StaticBody3D Cabin { get; private set; }
    public StructureShapes Shapes { get; private set; }

    public CabinWorld() { }

    public static CabinWorld Create(string name)
    {
        var world = new CabinWorld { Name = name };
        world.Cabin = new StaticBody3D { Name = "Cabin", CollisionLayer = Layers.Interior, CollisionMask = 0 };
        world.AddChild(world.Cabin);
        world.Shapes = new StructureShapes(world.Cabin);
        return world;
    }

    CoreGravity _core;

    /// <summary>
    /// The core whose gravity the engine's own bodies in here fall by (a body thrown apart; ours go by the rules' <see cref="PhysicsWorld.GravityAt"/>): told as it is switched or
    /// its strength changes, and as the cabin comes into the tree.
    /// </summary>
    public void SetGravity(CoreGravity core)
    {
        _core = core;
        if (core == null || !IsInsideTree()) return;
        PhysicsServer3D.AreaSetParam(Space, PhysicsServer3D.AreaParameter.Gravity, core.On ? core.Strength : 0f);
        PhysicsServer3D.AreaSetParam(Space, PhysicsServer3D.AreaParameter.GravityVector, Vector3.Down);
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        SetGravity(_core);
    }
}
