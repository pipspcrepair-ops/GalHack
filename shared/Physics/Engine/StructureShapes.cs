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
///
/// <para>A structure that may go into another space has its body there already, waiting (<see cref="HullCopy"/>), so that going in is no more than taking it up. Every
/// body that holds the shapes is on one list here, and an edit, a door and the weight go through it (<see cref="Apply"/>, <see cref="Swing"/>, <see cref="Weigh"/>): none can be forgotten.
/// They share the shapes themselves; each has its own nodes for them.</para>
/// </summary>
public sealed class StructureShapes
{
    /// <summary>One of its shapes, as a node on each body that holds them, by the body's slot (null where that one hasn't got it yet).</summary>
    sealed class Stood
    {
        readonly List<CollisionShape3D> _on = new(1);

        public CollisionShape3D On(int slot) => slot < _on.Count ? _on[slot] : null;

        public void Set(int slot, CollisionShape3D node)
        {
            while (_on.Count <= slot) _on.Add(null);
            _on[slot] = node;
        }

        public IEnumerable<CollisionShape3D> Nodes => _on;

        public bool Off
        {
            set
            {
                foreach (CollisionShape3D n in _on)
                    if (n != null && n.Disabled != value) n.Disabled = value; // (set again, the body's every shape is linked again)
            }
        }
    }

    HullCopy _own;
    readonly List<HullCopy> _copies = new();
    CollisionObject3D _owner => _own.Node;
    readonly Dictionary<ChunkKey, (ulong hash, Dictionary<Solid, Stood> shapes)> _chunks = new();

    /// <summary>What a shape is made of: a box's middle and size, or a hull's points as a hash and its first and last. Two alike in one chunk are told apart by their count.</summary>
    readonly record struct Solid(System.Numerics.Vector3 A, System.Numerics.Vector3 B, int Points, int Nth);

    /// <summary>Each chunk's doors, by cell: what stands while the door is shut, and while it is open.</summary>
    readonly Dictionary<ChunkKey, Dictionary<(int, int, int), (Stood Shut, List<Stood> Open)>> _doors = new();
    /// <summary>Doors swung before their chunk's shapes were in (a structure set down whole), and how each stands now.</summary>
    readonly Dictionary<(int, int, int), bool> _early = new();

    public StructureShapes(CollisionObject3D owner) => _own = new HullCopy(owner, null, 0);

    /// <summary>A door opened or shut: its own shapes are switched, nothing is swapped.</summary>
    public void Swing(ChunkKey chunk, (int, int, int) cell, bool open)
    {
        if (!_doors.TryGetValue(chunk, out var doors) || !doors.TryGetValue(cell, out var d)) { _early[cell] = open; return; }
        d.Shut.Off = open;
        foreach (Stood s in d.Open) s.Off = !open;
    }

    /// <summary>What it weighs now, and where its middle is: told to every body the engine moves.</summary>
    public void Weigh(float mass, Vector3 middle)
    {
        Weigh(_owner);
        foreach (HullCopy c in _copies) Weigh(c.Node);

        void Weigh(CollisionObject3D body)
        {
            if (body is not RigidBody3D rigid) return;
            rigid.Mass = mass;
            rigid.CenterOfMass = middle;
        }
    }

    // ---- The bodies that wait -----------------------------------------------------------------------

    /// <summary>Its bodies in other spaces than the one it is in, waiting to be taken up.</summary>
    public IReadOnlyList<HullCopy> Copies => _copies;

    /// <summary>
    /// A body to wait for it in another space, in the tree there already and holding nothing yet: out of that space till its shapes are all in it (<see cref="Make"/>), so
    /// that its compound is built once.
    /// </summary>
    internal HullCopy Copy(CollisionObject3D node, Body into)
    {
        int slot = 0;
        while (slot == _own.Slot || _copies.Exists(c => c.Slot == slot)) slot++;
        var copy = new HullCopy(node, into, slot) { Space = PhysicsServer3D.BodyGetSpace(node.GetRid()) };
        PhysicsServer3D.BodySetSpace(node.GetRid(), new Rid());
        foreach (ChunkKey key in _chunks.Keys) copy.Left.Enqueue(key);
        _copies.Add(copy);
        if (copy.Left.Count == 0) copy.Stand();
        return copy;
    }

    /// <summary>The next so many chunks of its shapes, put on a waiting body; with the last of them it is in its space.</summary>
    internal void Make(HullCopy copy, int chunks = int.MaxValue)
    {
        if (copy.Whole) return;
        for (int made = 0; made < chunks && copy.Left.TryDequeue(out ChunkKey key);)
        {
            if (!_chunks.TryGetValue(key, out var chunk)) continue;
            foreach (Stood s in chunk.shapes.Values) Also(s, copy);
            made++;
        }
        if (copy.Left.Count == 0) copy.Stand();
    }

    /// <summary>One of the shapes as its own body has it, on a waiting one too.</summary>
    void Also(Stood s, HullCopy copy)
    {
        if (s.On(copy.Slot) != null) return; // (an edit put it there first)
        CollisionShape3D of = s.On(_own.Slot);
        var node = new CollisionShape3D { Shape = of.Shape, Transform = of.Transform, Disabled = of.Disabled, ProcessMode = Node.ProcessModeEnum.Disabled };
        copy.Node.AddChild(node);
        s.Set(copy.Slot, node);
    }

    /// <summary>It goes into the space one waits in: that one is its body from now on, whole, and the one it had waits where it was (<paramref name="left"/>: whose space that is).</summary>
    internal void Take(HullCopy copy, Body left)
    {
        Make(copy);
        Return();
        _copies.Remove(copy);
        _copies.Add(_own = new HullCopy(_own.Node, left, _own.Slot) { Space = PhysicsServer3D.BodyGetSpace(_own.Node.GetRid()) });
        _own.Stand();
        _own = copy;
    }

    /// <summary>One that waits goes: nobody needs it there.</summary>
    internal void Drop(HullCopy copy)
    {
        if (!_copies.Remove(copy)) return;
        foreach (var (_, shapes) in _chunks.Values)
            foreach (Stood s in shapes.Values) if (s.On(copy.Slot) != null) s.Set(copy.Slot, null);
        if (!GodotObject.IsInstanceValid(copy.Node)) return;
        copy.Node.GetParent()?.RemoveChild(copy.Node); // (out of its space now, not as the frame ends)
        copy.Node.QueueFree();
    }

    public CollisionObject3D Owner => _owner;
    public int ShapeCount { get; private set; }

    /// <summary>Its doors' shapes switched off now: how its doors stand as it collides (two runs of one seed are told apart by it).</summary>
    public int DoorShapesOff => _doors.Values.Sum(c => c.Values.Sum(d => (d.Shut.On(_own.Slot).Disabled ? 1 : 0) + d.Open.Count(s => s.On(_own.Slot).Disabled)));

    /// <summary>Every shape standing now on its own body (a door's switched off ones too).</summary>
    public IEnumerable<CollisionShape3D> All => _chunks.Values.SelectMany(c => c.shapes.Values).Select(s => s.On(_own.Slot));

    /// <summary>The same on one that waits, as far as it is made.</summary>
    public IEnumerable<CollisionShape3D> AllOf(HullCopy copy) => _chunks.Values.SelectMany(c => c.shapes.Values).Select(s => s.On(copy.Slot)).Where(n => n != null);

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
        foreach (HullCopy c in _copies) c.Out();
        try { Swap(chunks, removed); }
        finally
        {
            if (still) PhysicsServer3D.BodySetSpace(_owner.GetRid(), space);
            foreach (HullCopy c in _copies) if (c.Whole) c.Stand();
        }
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
            var shapes = new Dictionary<Solid, Stood>(c.Boxes.Count + c.Hulls.Count + c.Doors.Count);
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
            Stood Boxed(BoxCollider box, bool door = false) =>
                Stand(new Solid(box.Center, box.Size, door ? 2 : 0, 0), () => new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size.ToGodot() }, Position = box.Center.ToGodot() });

            // The one that stood here already, or a new one.
            Stood Stand(Solid what, System.Func<CollisionShape3D> make)
            {
                while (shapes.ContainsKey(what)) what = what with { Nth = what.Nth + 1 };
                if (had.shapes == null || !had.shapes.Remove(what, out Stood s))
                {
                    // A shape never processes: set apart from its body's mode, a zone parked or woken (ProcessMode) doesn't visit
                    // every one of a big hull's thousands of them, which cost a crossing 15 ms a hull each way.
                    s = new Stood();
                    CollisionShape3D node = make();
                    node.ProcessMode = Node.ProcessModeEnum.Disabled;
                    _owner.AddChild(node);
                    s.Set(_own.Slot, node);
                    ShapeCount++;
                }
                foreach (HullCopy copy in _copies) Also(s, copy); // (whole there from now, however far that one's making had come)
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

    /// <summary>Moves every shape to another body (a vessel becoming a free wreck keeps its exact shapes). What waited for the old one, of its kind, goes.</summary>
    public void MoveTo(CollisionObject3D owner)
    {
        Return();
        while (_copies.Count > 0) Drop(_copies[^1]);
        foreach (var (_, shapes) in _chunks.Values)
            foreach (Stood s in shapes.Values)
                s.On(_own.Slot).Reparent(owner, false);
        _own = new HullCopy(owner, null, _own.Slot);
    }

    void Free(IEnumerable<Stood> shapes)
    {
        foreach (Stood s in shapes)
        {
            foreach (CollisionShape3D node in s.Nodes)
            {
                if (node == null) continue;
                node.GetParent().RemoveChild(node);
                node.QueueFree();
            }
            ShapeCount--;
        }
    }

    // ---- Its bounds ---------------------------------------------------------------------------------

    int _boundsOf = -1;
    Aabb _bounds;
    readonly Dictionary<Shape3D, Aabb> _boundsBy = new();

    /// <summary>The bounds of its shapes in its own frame, taken again only when they change (an edit swaps chunks). Nothing where it has none.</summary>
    public Aabb Bounds
    {
        get
        {
            if (Version == _boundsOf) return _bounds;
            _boundsOf = Version;
            _bounds = default;
            bool first = true;
            foreach (CollisionShape3D cs in All)
            {
                Aabb box = cs.Transform * BoundsOf(cs.Shape);
                _bounds = first ? box : _bounds.Merge(box);
                first = false;
            }
            return _bounds;
        }
    }

    /// <summary>A hull shape's own bounds (boxes and convex hulls: what a structure's colliders are).</summary>
    Aabb BoundsOf(Shape3D shape)
    {
        if (_boundsBy.TryGetValue(shape, out Aabb a)) return a;
        if (shape is BoxShape3D box) a = new Aabb(-box.Size * 0.5f, box.Size);
        else if (shape is ConvexPolygonShape3D hull && hull.Points.Length > 0)
        {
            a = new Aabb(hull.Points[0], Vector3.Zero);
            foreach (Vector3 p in hull.Points) a = a.Expand(p);
        }
        else a = shape.GetDebugMesh().GetAabb();
        if (_boundsBy.Count > 4096) _boundsBy.Clear(); // shapes swapped by edits: never grows without end
        _boundsBy[shape] = a;
        return a;
    }
}

/// <summary>
/// A body that holds a structure's shapes (<see cref="StructureShapes"/>): its own, in the space it is in, or one waiting in another space it may go into or touch something in
/// (<see cref="HullCopies"/>). It answers for the structure (<see cref="PhysicsHost.BodyOf"/>).
/// </summary>
public sealed class HullCopy
{
    public readonly CollisionObject3D Node;

    /// <summary>Whose cabin it waits in; null: the zone's own world.</summary>
    public readonly Body In;

    internal readonly int Slot;
    internal readonly Queue<ChunkKey> Left = new();
    internal Rid Space;

    /// <summary>It holds every shape, and is in its space.</summary>
    public bool Whole { get; private set; }

    /// <summary>How long nothing has needed it, s.</summary>
    internal float Idle;

    /// <summary>Something it could touch in that space is near it: it is swept there as well.</summary>
    internal bool Meets;

    /// <summary>What it collides with where it waits: in a cabin beside it, what that holds; out from what holds it, what nothing moves there, a cabin's own walls among it.</summary>
    internal uint Asks => As switch { Waits.Inside => Layers.Hull, Waits.Outside => Layers.OutsideMask | (In != null ? Layers.Interior : 0u), _ => 0u };

    /// <summary>What it is to its structure now (see <see cref="HullCopies"/>), and where it was as the last tick ended, in its own space.</summary>
    internal Waits As;
    internal bool Told;
    internal Transform3D? Was;

    /// <summary>What holds its structure, as the engine knows it: never met by one that waits outside.</summary>
    internal Rid Holder;

    /// <summary>One the engine moves: how it was sent into the step, its middle's velocity and its spin.</summary>
    internal (Vector3 Velocity, Vector3 Turning)? Sent;

    internal HullCopy(CollisionObject3D node, Body into, int slot) => (Node, In, Slot) = (node, into, slot);

    /// <summary>Into its space, its compound built once.</summary>
    internal void Stand()
    {
        Whole = true;
        PhysicsServer3D.BodySetSpace(Node.GetRid(), Space);
    }

    /// <summary>Out of it while its shapes change.</summary>
    internal void Out()
    {
        if (Whole) PhysicsServer3D.BodySetSpace(Node.GetRid(), new Rid());
    }
}

/// <summary>Where a waiting body's space lies from the one its structure is in.</summary>
enum Waits
{
    /// <summary>Neither next in nor next out: it meets nothing.</summary>
    Away,

    /// <summary>The cabin of a structure in the same space: it meets what that one holds, and they it.</summary>
    Inside,

    /// <summary>The space its holder is in: it meets what is fixed there, its holder never.</summary>
    Outside,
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
