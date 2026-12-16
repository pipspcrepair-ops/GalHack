using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// A structure's collision shapes on its one body, kept per chunk (see
/// <see cref="StructureCollision"/>). Applying new chunk colliders swaps only the chunks whose
/// hash changed; every other chunk keeps its shape nodes, so the engine keeps their cooked
/// shapes and only re-links the body's compound.
///
/// A door's shapes are its own (<see cref="DoorCollider"/>), all there from the start: a swing switches them (<see cref="Swing"/>)
/// and swaps nothing.
///
/// The same per-chunk colliders also furnish a cabin world's motionless copy of the interior.
/// </summary>
public sealed class StructureShapes
{
    CollisionObject3D _owner;
    readonly Dictionary<ChunkKey, (ulong hash, List<CollisionShape3D> shapes)> _chunks = new();

    /// <summary>Each chunk's doors, by cell: what stands while the door is shut, and while it is open.</summary>
    readonly Dictionary<ChunkKey, Dictionary<(int, int, int), (CollisionShape3D Shut, List<CollisionShape3D> Open)>> _doors = new();
    /// <summary>Doors swung before their chunk's shapes were in (a structure set down whole), and how each stands now.</summary>
    readonly Dictionary<(int, int, int), bool> _early = new();

    public StructureShapes(CollisionObject3D owner) => _owner = owner;

    /// <summary>A door opened or shut: its own shapes are switched, nothing is swapped.</summary>
    public void Swing(ChunkKey chunk, (int, int, int) cell, bool open)
    {
        if (!_doors.TryGetValue(chunk, out var doors) || !doors.TryGetValue(cell, out var d)) { _early[cell] = open; return; }
        d.Shut.Disabled = open;
        foreach (CollisionShape3D s in d.Open) s.Disabled = !open;
    }

    public CollisionObject3D Owner => _owner;
    public int ShapeCount { get; private set; }

    /// <summary>Chunks whose shapes were swapped by the last <see cref="Apply"/>.</summary>
    public int LastRebuilt { get; private set; }

    /// <summary>
    /// Brings the shapes in line with these chunks' colliders. Chunks not listed are kept,
    /// except those in <paramref name="removed"/>, which lose their shapes.
    /// </summary>
    public void Apply(IEnumerable<ChunkColliders> chunks, IEnumerable<ChunkKey> removed = null)
    {
        // A still body (a base, a wreck, a cabin world) is out of its space while its shapes change: in it, Jolt rebuilt the body's
        // whole compound for every shape added, so a crashed freighter's chunk of 300 shapes on a body of thousands took 60 to 100 ms
        // a tick for a thousand ticks. Out of it, the compound is built once as it goes back. (A moving body keeps its space: it has
        // a velocity and contacts to keep.)
        Rid space = default;
        bool still = !_held && _owner is StaticBody3D && _owner.IsInsideTree();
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
                    Free(old.shapes);
                    _doors.Remove(key);
                    LastRebuilt++;
                }

        foreach (ChunkColliders c in chunks)
        {
            if (_chunks.TryGetValue(c.Chunk, out var had))
            {
                if (had.hash == c.Hash)
                {
                    foreach (DoorCollider d in c.Doors) Swing(c.Chunk, d.Cell, d.IsOpen); // (another door set where one stood may stand otherwise)
                    continue;
                }
                Free(had.shapes);
                _doors.Remove(c.Chunk);
            }
            if (c.IsEmpty)
            {
                _chunks.Remove(c.Chunk);
                LastRebuilt++;
                continue;
            }
            var shapes = new List<CollisionShape3D>(c.Boxes.Count + c.Hulls.Count + c.Doors.Count);
            static CollisionShape3D Boxed(BoxCollider box, bool off = false) => new() { Shape = new BoxShape3D { Size = box.Size.ToGodot() }, Position = box.Center.ToGodot(), Disabled = off };
            foreach (BoxCollider box in c.Boxes) shapes.Add(Boxed(box));
            foreach (DoorCollider d in c.Doors)
            {
                bool open = _early.Remove(d.Cell, out bool now) ? now : d.IsOpen;
                var door = (Shut: Boxed(d.Shut, open), Open: d.Open.Select(b => Boxed(b, !open)).ToList());
                if (!_doors.TryGetValue(c.Chunk, out var doors)) _doors[c.Chunk] = doors = new();
                doors[d.Cell] = door;
                shapes.Add(door.Shut);
                shapes.AddRange(door.Open);
            }
            foreach (HullCollider hull in c.Hulls)
                shapes.Add(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = hull.Points.Select(p => p.ToGodot()).ToArray() } });
            // A shape never processes: set apart from its body's mode, a zone parked or woken (ProcessMode) doesn't visit
            // every one of a big hull's thousands of them, which cost a crossing 15 ms a hull each way.
            foreach (CollisionShape3D s in shapes)
            {
                s.ProcessMode = Node.ProcessModeEnum.Disabled;
                _owner.AddChild(s);
            }
            ShapeCount += shapes.Count;
            _chunks[c.Chunk] = (c.Hash, shapes);
            LastRebuilt++;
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
            foreach (CollisionShape3D s in shapes)
                s.Reparent(owner, false);
        _owner = owner;
    }

    void Free(List<CollisionShape3D> shapes)
    {
        foreach (CollisionShape3D s in shapes)
        {
            _owner.RemoveChild(s);
            s.QueueFree();
        }
        ShapeCount -= shapes.Count;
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

    /// <summary>The cabin's own gravity for engine bodies in it (loose cargo); characters get theirs from the core.</summary>
    public void SetGravity(CoreGravity core)
    {
        if (World3D == null) return;
        Rid space = World3D.Space;
        PhysicsServer3D.AreaSetParam(space, PhysicsServer3D.AreaParameter.Gravity, core.On ? core.Strength : 0f);
        PhysicsServer3D.AreaSetParam(space, PhysicsServer3D.AreaParameter.GravityVector, Vector3.Down);
    }
}
