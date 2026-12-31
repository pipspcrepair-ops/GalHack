using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>One of the shapes a structure collides with, in the structure's own axes: what it is, where it stands, and whether it is switched off (a door's).</summary>
public sealed class HullShape
{
    public readonly Shape3D Shape;
    public readonly Transform3D Transform;

    /// <summary>The box round it, in the structure's axes.</summary>
    public readonly Aabb Box;

    public bool Off { get; internal set; }

    /// <summary>Its place on the list: on every body that holds it, the engine knows it by that.</summary>
    public int Index { get; internal set; }

    internal readonly Rid Rid;

    internal HullShape(Shape3D shape, Transform3D at, Aabb box) => (Shape, Transform, Box, Rid) = (shape, at, box, shape.GetRid());
}

/// <summary>
/// What a structure collides with: one list of shapes (<see cref="HullShape"/>), put straight on its body in the physics engine, with no node each. A body moved, or changed for
/// another, is told as one: a wreck of 42,000 blocks (3,000 shapes) switched to Flight had them moved node by node in 3 s, and is handed the list in 5 ms (T2.7).
///
/// <para>Kept per chunk (see <see cref="StructureCollision"/>). Applying new chunk colliders touches only the chunks whose hash changed, and in those only the shapes that are not the
/// same: the engine keeps every other as it cooked it, and only links the body's compound again. A door's shapes are its own (<see cref="DoorCollider"/>), all there from the start: a
/// swing switches them (<see cref="Swing"/>) and swaps nothing. The same per-chunk colliders also furnish a cabin world's motionless copy of the interior.</para>
///
/// <para>A structure that may go into another space has its body there already, waiting (<see cref="HullCopy"/>), so that going in is no more than taking it up. Every
/// body that holds the shapes is on one list here, and an edit, a door and the weight go through it (<see cref="Apply"/>, <see cref="Swing"/>, <see cref="Weigh"/>): none can be forgotten.
/// They share the shapes themselves, and hold them in the list's order: one still being made has its first so many.</para>
///
/// <para>Nothing else may put a shape on such a body, as a node or otherwise: the engine knows them by their place. Whoever wants to know what a structure collides with asks here
/// (<see cref="All"/>, <see cref="Near"/>); there is no node to find.</para>
/// </summary>
public sealed class StructureShapes
{
    HullCopy _own;
    readonly List<HullCopy> _copies = new();
    CollisionObject3D _owner => _own.Node;

    /// <summary>Every shape it has, each at its own <see cref="HullShape.Index"/>.</summary>
    readonly List<HullShape> _list = new();
    readonly Dictionary<ChunkKey, (ulong hash, Dictionary<Solid, HullShape> shapes)> _chunks = new();

    /// <summary>What a shape is made of: a box's middle and size, or a hull's points as a hash and its first and last. Two alike in one chunk are told apart by their count.</summary>
    readonly record struct Solid(System.Numerics.Vector3 A, System.Numerics.Vector3 B, int Points, int Nth);

    /// <summary>Its boxes, by size: any number of its shapes are the same one, each where it stands.</summary>
    readonly Dictionary<Vector3, BoxShape3D> _boxes = new();

    /// <summary>Each chunk's doors, by cell: what stands while the door is shut, and while it is open.</summary>
    readonly Dictionary<ChunkKey, Dictionary<(int, int, int), (HullShape Shut, List<HullShape> Open)>> _doors = new();
    /// <summary>Doors swung before their chunk's shapes were in (a structure set down whole), and how each stands now.</summary>
    readonly Dictionary<(int, int, int), bool> _early = new();

    public StructureShapes(CollisionObject3D owner) => _own = new HullCopy(owner, null);

    /// <summary>What every structure's shapes together have cost so far, ms (a measure, never a limit): put on, taken off, handed on, and their bodies' compounds built again.</summary>
    public static double SpentMs { get; private set; }

    static void Spent(long since) => SpentMs += (Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency;

    /// <summary>A door opened or shut: its own shapes are switched, nothing is swapped.</summary>
    public void Swing(ChunkKey chunk, (int, int, int) cell, bool open)
    {
        if (!_doors.TryGetValue(chunk, out var doors) || !doors.TryGetValue(cell, out var d)) { _early[cell] = open; return; }
        Switch(d.Shut, open);
        foreach (HullShape s in d.Open) Switch(s, !open);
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

    // ---- The list, on every body that holds it ------------------------------------------------------

    /// <summary>One more, at the list's end: on every body that has all before it (one still being made comes to it in its turn).</summary>
    void Add(HullShape s)
    {
        s.Index = _list.Count;
        _list.Add(s);
        Put(_own, s);
        foreach (HullCopy c in _copies) Put(c, s);
    }

    static void Put(HullCopy on, HullShape s)
    {
        if (on.Made != s.Index) return;
        PhysicsServer3D.BodyAddShape(on.Rid, s.Rid, s.Transform, s.Off);
        on.Made++;
    }

    /// <summary>Some of them gone, from the last on, so that every place still to go stays what it was; what came after them moves up, on the list as on the bodies.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (compiled once, while loading: a loop first run long in play is compiled again there, in the tick that waits for it)
    void Remove(IEnumerable<HullShape> gone)
    {
        int first = _list.Count;
        foreach (HullShape s in gone.OrderByDescending(s => s.Index))
        {
            first = s.Index;
            _list.RemoveAt(first);
            Off(_own, first);
            foreach (HullCopy c in _copies) Off(c, first);
        }
        for (int i = first; i < _list.Count; i++) _list[i].Index = i;

        static void Off(HullCopy on, int index)
        {
            if (index >= on.Made) return;
            PhysicsServer3D.BodyRemoveShape(on.Rid, index);
            on.Made--;
        }
    }

    void Switch(HullShape s, bool off)
    {
        if (s.Off == off) return; // (set again, the body's every shape is linked again)
        s.Off = off;
        Set(_own);
        foreach (HullCopy c in _copies) Set(c);

        void Set(HullCopy on)
        {
            if (s.Index < on.Made) PhysicsServer3D.BodySetShapeDisabled(on.Rid, s.Index, off);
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
        var copy = new HullCopy(node, into);
        copy.Space = PhysicsServer3D.BodyGetSpace(copy.Rid);
        PhysicsServer3D.BodySetSpace(copy.Rid, new Rid());
        _copies.Add(copy);
        Make(copy, 0);
        return copy;
    }

    /// <summary>Shapes put on a waiting body a tick: a count, never a time, so it is whole on the same tick on any machine. (256 are a third of a millisecond.)</summary>
    internal const int PerTick = 256;

    /// <summary>Ticks till one that waits is whole.</summary>
    internal int Left(HullCopy copy) => copy.Whole ? 0 : (_list.Count - copy.Made + PerTick - 1) / PerTick;

    /// <summary>The next so many of its shapes, put on a waiting body; with the last of them it is in its space.</summary>
    internal void Make(HullCopy copy, int shapes = int.MaxValue)
    {
        if (copy.Whole) return;
        long began = Stopwatch.GetTimestamp();
        for (; shapes > 0 && copy.Made < _list.Count; shapes--) Put(copy, _list[copy.Made]);
        if (copy.Made == _list.Count) copy.Stand();
        Spent(began);
    }

    /// <summary>It goes into the space one waits in: that one is its body from now on, whole, and the one it had waits where it was (<paramref name="left"/>: whose space that is).</summary>
    internal void Take(HullCopy copy, Body left)
    {
        Make(copy);
        copy.Pass(default);
        Return();
        _copies.Remove(copy);
        _copies.Add(_own = new HullCopy(_own.Node, left) { Made = _own.Made, Space = PhysicsServer3D.BodyGetSpace(_own.Rid) });
        _own.Stand();
        _own = copy;
    }

    /// <summary>One that waits goes: nobody needs it there.</summary>
    internal void Drop(HullCopy copy)
    {
        if (!_copies.Remove(copy) || !GodotObject.IsInstanceValid(copy.Node)) return;
        copy.Node.GetParent()?.RemoveChild(copy.Node); // (out of its space now, not as the frame ends)
        copy.Node.QueueFree(); // (what it holds goes with it: the shapes themselves are the list's)
    }

    public CollisionObject3D Owner => _owner;
    public int ShapeCount => _list.Count;

    /// <summary>Its doors' shapes switched off now: how its doors stand as it collides (two runs of one seed are told apart by it).</summary>
    public int DoorShapesOff => _doors.Values.Sum(c => c.Values.Sum(d => (d.Shut.Off ? 1 : 0) + d.Open.Count(s => s.Off)));

    /// <summary>Every shape it has now, a door's switched off ones too: what it collides with, on its own body and on every whole one that waits.</summary>
    public IReadOnlyList<HullShape> All => _list;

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
        // The body is out of its space while its shapes change: in it, Jolt rebuilt the body's whole compound for every shape added, so a crashed
        // freighter's chunk of 300 shapes on a body of thousands took 60 to 100 ms a tick for a thousand ticks. Out of it, the compound is built
        // once as it goes back. One the engine moves keeps its velocity and its spin through that; whether it is awake it is told again, by what
        // it was as the last step ended (just back, it reads as asleep: taken out twice in a tick, it would hang where it was).
        long began = Stopwatch.GetTimestamp();
        Rid space = default;
        bool stands = !_held && _owner is PhysicsBody3D && _owner.IsInsideTree();
        if (stands)
        {
            space = PhysicsServer3D.BodyGetSpace(_own.Rid);
            PhysicsServer3D.BodySetSpace(_own.Rid, new Rid());
        }
        foreach (HullCopy c in _copies) c.Out();
        try { Swap(chunks, removed); }
        finally
        {
            if (stands) PhysicsServer3D.BodySetSpace(_own.Rid, space);
            if (stands && _owner is RigidBody3D { Sleeping: false } loose) loose.Sleeping = false;
            foreach (HullCopy c in _copies) if (c.Whole) c.Stand();
            Spent(began);
        }
    }

    void Swap(IEnumerable<ChunkColliders> chunks, IEnumerable<ChunkKey> removed)
    {
        LastRebuilt = 0;
        if (removed != null)
            foreach (ChunkKey key in removed)
                if (_chunks.Remove(key, out var old))
                {
                    Remove(old.shapes.Values);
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
            var shapes = new Dictionary<Solid, HullShape>(c.Boxes.Count + c.Hulls.Count + c.Doors.Count);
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
                Stand(new Solid(hull.Points[0], hull.Points[^1], points.ToHashCode() | 1, 0), () =>
                {
                    Vector3[] at = hull.Points.Select(p => p.ToGodot()).ToArray();
                    var round = new Aabb(at[0], Vector3.Zero);
                    foreach (Vector3 p in at) round = round.Expand(p);
                    return new HullShape(new ConvexPolygonShape3D { Points = at }, Transform3D.Identity, round);
                });
            }
            if (had.shapes is { Count: > 0 }) Remove(had.shapes.Values);
            if (shapes.Count > 0) _chunks[c.Chunk] = (c.Hash, shapes);
            else _chunks.Remove(c.Chunk);
            LastRebuilt++;
            Version++;

            // (A door's are told apart from a wall's: they may be switched off.)
            HullShape Boxed(BoxCollider box, bool door = false) => Stand(new Solid(box.Center, box.Size, door ? 2 : 0, 0), () =>
            {
                Vector3 size = box.Size.ToGodot(), middle = box.Center.ToGodot();
                if (!_boxes.TryGetValue(size, out BoxShape3D shape)) _boxes[size] = shape = new BoxShape3D { Size = size };
                return new HullShape(shape, new Transform3D(Basis.Identity, middle), new Aabb(middle - size * 0.5f, size));
            });

            // The one that stood here already, or a new one.
            HullShape Stand(Solid what, System.Func<HullShape> make)
            {
                while (shapes.ContainsKey(what)) what = what with { Nth = what.Nth + 1 };
                if (had.shapes == null || !had.shapes.Remove(what, out HullShape s)) Add(s = make());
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
        _heldSpace = PhysicsServer3D.BodyGetSpace(_own.Rid);
        PhysicsServer3D.BodySetSpace(_own.Rid, new Rid());
        _held = true;
    }

    /// <summary>Back into its space after <see cref="Hold"/>, its compound built once.</summary>
    public void Return()
    {
        if (!_held) return;
        _held = false;
        if (GodotObject.IsInstanceValid(_owner)) PhysicsServer3D.BodySetSpace(_own.Rid, _heldSpace);
    }

    /// <summary>
    /// The whole list handed to another body, new and holding nothing (a wreck claimed and flown, a craft anchored as a base, a vessel becoming a free wreck: it keeps its exact
    /// shapes). It is out of its space meanwhile, so its compound is built once. The old one is left with none; what waited for it, of its kind, goes.
    /// </summary>
    public void MoveTo(CollisionObject3D owner)
    {
        long began = Stopwatch.GetTimestamp();
        Return();
        while (_copies.Count > 0) Drop(_copies[^1]);
        HullCopy from = _own, onto = new(owner, null);
        Rid space = PhysicsServer3D.BodyGetSpace(onto.Rid), left = PhysicsServer3D.BodyGetSpace(from.Rid);
        PhysicsServer3D.BodySetSpace(from.Rid, new Rid());
        PhysicsServer3D.BodyClearShapes(from.Rid);
        PhysicsServer3D.BodySetSpace(from.Rid, left);
        PhysicsServer3D.BodySetSpace(onto.Rid, new Rid());
        foreach (HullShape s in _list) Put(onto, s);
        PhysicsServer3D.BodySetSpace(onto.Rid, space);
        _own = onto;
        Spent(began);
    }

    /// <summary>
    /// Its structure is gone for good and its bodies go now: every shape goes with them, and nothing waits for whoever still knows the structure to forget it. Off the bodies first, out of
    /// their spaces, so that none is built again for a shape less.
    /// </summary>
    public void Free()
    {
        long began = Stopwatch.GetTimestamp();
        while (_copies.Count > 0) Drop(_copies[^1]);
        if (GodotObject.IsInstanceValid(_owner))
        {
            PhysicsServer3D.BodySetSpace(_own.Rid, new Rid());
            PhysicsServer3D.BodyClearShapes(_own.Rid);
        }
        (_own.Made, _held) = (0, false);
        foreach (Shape3D s in _list.Select(s => s.Shape).Concat(_boxes.Values).Distinct().ToList()) s.Dispose();
        _list.Clear();
        _chunks.Clear();
        _boxes.Clear();
        _doors.Clear();
        _early.Clear();
        _parts.Clear();
        _sorted = null;
        Version++;
        Spent(began);
    }

    // ---- Where they are -----------------------------------------------------------------------------

    int _boundsOf = -1;
    Aabb _bounds;

    /// <summary>The bounds of its shapes in its own frame, taken again only when they change (an edit swaps chunks). Nothing where it has none.</summary>
    public Aabb Bounds
    {
        get
        {
            if (Version == _boundsOf) return _bounds;
            long began = Stopwatch.GetTimestamp();
            _boundsOf = Version;
            _bounds = _list.Count == 0 ? default : _list[0].Box;
            foreach (HullShape s in _list) _bounds = _bounds.Merge(s.Box);
            Spent(began);
            return _bounds;
        }
    }

    /// <summary>A part of the hull: the box round its shapes, which of them (in <see cref="_sorted"/>), and its first half's place in <see cref="_parts"/> (its second is next; 0: not halved yet).</summary>
    readonly record struct Part(Aabb Box, int First, int Count, int Halves);

    readonly List<Part> _parts = new();
    HullShape[] _sorted;
    int _partsOf = -1;

    /// <summary>As few shapes as a part is halved to: asked of each on its own from there.</summary>
    const int Few = 4;

    /// <summary>
    /// The shapes standing (none switched off) in those parts of the hull that something is by: a part is asked about by its box, in the structure's axes, and halved only where the answer
    /// is yes. A hull of thousands of shapes with its side at a wall asks about that side, never of each shape.
    /// </summary>
    public void Near(System.Func<Aabb, bool> by, List<HullShape> into)
    {
        _all.Clear();
        _all.Push(0);
        Near(by, into, _all);
    }

    readonly Stack<int> _all = new();

    /// <summary>
    /// The same a piece at a time: the parts still to ask about are in <paramref name="left"/> (the whole hull is part 0) and are left there after <paramref name="most"/> asks. They are
    /// those of this <see cref="Version"/>: its shapes changed, it is begun again. Those furthest <paramref name="first"/>'s way (in the structure's axes) are asked about first.
    /// </summary>
    public void Near(System.Func<Aabb, bool> by, List<HullShape> into, Stack<int> left, int most = int.MaxValue, Vector3 first = default)
    {
        if (_list.Count == 0)
        {
            left.Clear();
            return;
        }
        if (_partsOf != Version)
        {
            _partsOf = Version;
            _parts.Clear();
            _sorted = _list.ToArray();
            _parts.Add(new Part(Bounds, 0, _sorted.Length, 0));
        }
        for (; most > 0 && left.TryPop(out int at); most--)
        {
            Part p = _parts[at];
            if (!by(p.Box)) continue;
            if (p.Count > Few)
            {
                int halves = p.Halves > 0 ? p.Halves : Halve(at);
                int then = first != default && Far(_parts[halves + 1].Box) > Far(_parts[halves].Box) ? 0 : 1;
                left.Push(halves + then);
                left.Push(halves + 1 - then);
                continue;
            }
            for (int i = p.First; i < p.First + p.Count; i++)
                if (!_sorted[i].Off) into.Add(_sorted[i]);
        }

        float Far(Aabb box) => box.GetCenter().Dot(first) + 0.5f * box.Size.Dot(first.Abs());
    }

    /// <summary>Halves a part at the middle of its longest side, the shapes put on the side their own middle is (all on one side: by count), the first time something is by it: gives its first half's place.</summary>
    int Halve(int at)
    {
        var (box, first, count, _) = _parts[at];
        int axis = (int)box.GetLongestAxisIndex(), split = first, last = first + count - 1;
        float middle = box.GetCenter()[axis];
        while (split <= last)
        {
            if (_sorted[split].Box.GetCenter()[axis] < middle) split++;
            else (_sorted[split], _sorted[last]) = (_sorted[last--], _sorted[split]);
        }
        int half = split - first;
        if (half == 0 || half == count) half = count / 2;
        int halves = _parts.Count;
        _parts.Add(PartOf(first, half));
        _parts.Add(PartOf(first + half, count - half));
        _parts[at] = new Part(box, first, count, halves);
        return halves;
    }

    Part PartOf(int first, int count)
    {
        Aabb box = _sorted[first].Box;
        for (int i = first + 1; i < first + count; i++) box = box.Merge(_sorted[i].Box);
        return new Part(box, first, count, 0);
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

    /// <summary>The body as the engine knows it.</summary>
    internal readonly Rid Rid;

    /// <summary>How many of the list's shapes it holds: its first ones.</summary>
    internal int Made;
    internal Rid Space;

    /// <summary>It holds every shape, and is in its space.</summary>
    public bool Whole { get; private set; }

    /// <summary>How long nothing has needed it, s.</summary>
    internal float Idle;

    /// <summary>Something it could touch in that space is near it: it is swept there as well.</summary>
    internal bool Meets;

    /// <summary>What it collides with where it waits: in a cabin beside it, what that holds; out from what holds it, what nothing moves there, a cabin's own walls among it.</summary>
    internal uint Asks => As switch { Waits.Inside or Waits.Across => Layers.Hull, Waits.Outside => Layers.OutsideMask | (In != null ? Layers.Interior : 0u), _ => 0u };

    /// <summary>What it is to its structure now (see <see cref="HullCopies"/>), and where it was as the last tick ended, in its own space.</summary>
    internal Waits As;
    internal bool Told;
    internal Transform3D? Was;

    /// <summary>
    /// What holds its structure, as the engine knows it: never met by one that waits outside, which stands in that one's own deck. Only while it waits: taken up, it is out, and
    /// meets what held it as anything else does (<see cref="StructureShapes.Take"/>).
    /// </summary>
    internal Rid Holder { get; private set; }

    /// <summary>From now on it goes through this one, and no other.</summary>
    internal void Pass(Rid holder)
    {
        if (holder == Holder) return;
        if (Holder.IsValid) PhysicsServer3D.BodyRemoveCollisionException(Rid, Holder);
        if (holder.IsValid) PhysicsServer3D.BodyAddCollisionException(Rid, holder);
        Holder = holder;
    }

    /// <summary>One the engine moves: how it was sent into the step, its middle's velocity and its spin.</summary>
    internal (Vector3 Velocity, Vector3 Turning)? Sent;

    internal HullCopy(CollisionObject3D node, Body into) => (Node, In, Rid) = (node, into, node.GetRid());

    /// <summary>Into its space, its compound built once.</summary>
    internal void Stand()
    {
        Whole = true;
        PhysicsServer3D.BodySetSpace(Rid, Space);
    }

    /// <summary>Out of it while its shapes change.</summary>
    internal void Out()
    {
        if (Whole) PhysicsServer3D.BodySetSpace(Rid, new Rid());
    }
}

/// <summary>Where a waiting body's space lies from the one its structure is in.</summary>
enum Waits
{
    /// <summary>Neither next in nor further out: it meets nothing.</summary>
    Away,

    /// <summary>The cabin of a structure in the same space: it meets what that one holds, and they it.</summary>
    Inside,

    /// <summary>The space its holder is in, or one further out: it meets what is fixed there, never what holds it.</summary>
    Outside,

    /// <summary>The cabin of a structure beside its holder: it meets what that one holds, and they it.</summary>
    Across,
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
