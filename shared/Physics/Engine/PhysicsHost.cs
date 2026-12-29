using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// Steps the shared <see cref="PhysicsWorld"/> inside Godot's physics tick. It runs at physics
/// priority -10, before anything reads a transform (cameras, art, passengers), and does one
/// tick in the world's fixed order: sync free bodies, forces, integrate, move kinematic bodies
/// (hulls, each after the one it is in, then creatures, then characters), resolve, then hand free bodies their forces for
/// the engine's own step, which follows, and put what each draws where it stands (<see cref="Drawn"/>).
///
/// Add it to the scene, give it a world, and bind each body's node once.
/// </summary>
public partial class PhysicsHost : Node
{
    public PhysicsWorld World { get; private set; }
    public GodotQuery Query { get; private set; }

    /// <summary>Step every physics tick by itself. Tests may turn this off and call <see cref="Step"/>.</summary>
    public bool AutoStep = true;

    /// <summary>Wall-clock cost of the last <see cref="Step"/> (the shared module's own work), ms.</summary>
    public double LastStepMs { get; private set; }

    /// <summary>The one root of the drawn world: what the bodies here draw hangs under it, a structure's by it and what lies in one by that one's (<see cref="Drawn"/>). Null where bodies draw on their own nodes.</summary>
    public Node3D DrawnRoot { get; init; }

    /// <summary>The node the space in a structure is in (its cabin), or the zone's own for none: where the nodes of what it holds go. Null where nothing is ever held.</summary>
    public System.Func<Body, Node> SpaceIn
    {
        get => _spaceIn;
        init
        {
            _spaceIn = value;
            World.Nests = value != null;
        }
    }
    readonly System.Func<Body, Node> _spaceIn;

    /// <summary>The node the space a body is in is in.</summary>
    public Node SpaceOf(Body body) => SpaceIn(body.Frame);

    /// <summary>A structure's own cabin; null for whatever has none (a sleeper, a crate).</summary>
    internal OwnWorld CabinOf(Body body) => SpaceIn != null && body != null && PhysicsWorld.IsStructure(body) ? OwnWorld.Of(SpaceIn(body)) : null;

    /// <summary>What the bodies here draw in the last <see cref="Step"/>: how many were written a new place, and how many handed to another holder.</summary>
    public int DrawnWrites { get; private set; }
    public int DrawnHanded { get; private set; }

    /// <summary>What stands in other spaces near whoever walks.</summary>
    public Twins Twins { get; private set; }

    /// <summary>The structures' bodies in other spaces than their own.</summary>
    public HullCopies Copies { get; private set; }

    readonly List<BodyBinding> _bindings = new();
    readonly List<BodyBinding> _moveOrder = new();
    readonly Dictionary<ulong, BodyBinding> _byCollider = new();
    readonly Dictionary<Body, BodyBinding> _byBody = new();
    readonly List<BodyBinding> _drawn = new();
    readonly List<(BodyBinding Of, Node3D To, Transform3D Was)> _handed = new();
    readonly Stopwatch _watch = new();
    bool _orderDirty;

    public PhysicsHost() { }

    public PhysicsHost(PhysicsWorld world)
    {
        Name = "PhysicsHost";
        Attach(world);
    }

    void Attach(PhysicsWorld world)
    {
        World = world;
        Query = new GodotQuery(this);
        world.Query = Query;
        Twins = new Twins(this);
        Copies = new HullCopies(this); // (told that a body left before its binding goes)
        world.Rescued += r => BindingOf(r.Body)?.Teleport();
        world.RegionChanged += WakeIn;
        world.Unregistered += b => Unbind(b);
        world.Crossed += (b, was) =>
        {
            if (SpaceIn == null) return;
            BindingOf(b)?.Cross(SpaceOf(b), was);
            CabinOf(b)?.Find(); // (its own cabin is inside another space now, with all that is in it)
        };
    }

    public override void _Ready() => ProcessPhysicsPriority = -10;

    /// <summary>The twins go first: they are the server's own bodies, no node's, so none would go with the tree, and one left in a space that has gone breaks the engine as its shape goes.</summary>
    public override void _ExitTree() => Twins?.All();

    public override void _PhysicsProcess(double delta)
    {
        if (AutoStep) Step((float)delta);
    }

    // ---- Binding ------------------------------------------------------------------------

    /// <summary>Ties a registered body to its node. Do this once, right after registering.</summary>
    public T Bind<T>(Body body, T binding) where T : BodyBinding
    {
        binding.Body = body;
        body.Tag = binding;
        _bindings.Add(binding);
        _byBody[body] = binding;
        if (binding.Collider != null) _byCollider[binding.Collider.GetInstanceId()] = binding;
        _orderDirty = true;
        binding.Host = this;
        binding.Collide(); // (one that takes the place of another may be in a cabin)
        if (binding.Drawn != null) Draws(body, binding.Drawn); // (come from another world, or its node swapped)
        return binding;
    }

    /// <summary>Swaps the node a body is represented by (a vessel turned into a free wreck). What it draws isn't touched.</summary>
    public T Rebind<T>(Body body, T binding) where T : BodyBinding
    {
        binding.Drawn = BindingOf(body)?.Drawn;
        Unbind(body);
        return Bind(body, binding);
    }

    public void Unbind(Body body)
    {
        if (!_byBody.Remove(body, out BodyBinding binding)) return;
        _bindings.Remove(binding);
        _drawn.Remove(binding);
        binding.Host = null;
        if (binding.Collider != null) _byCollider.Remove(binding.Collider.GetInstanceId());
        if (binding.Shapes != null)
            foreach (HullCopy c in binding.Shapes.Copies) Answers(c.Node, null);
        _orderDirty = true;
    }

    public BodyBinding BindingOf(Body body) => body != null && _byBody.TryGetValue(body, out BodyBinding b) ? b : null;

    /// <summary>The registered body a collider belongs to, or null for terrain and anything unregistered.</summary>
    public Body BodyOf(GodotObject collider) =>
        collider != null && _byCollider.TryGetValue(collider.GetInstanceId(), out BodyBinding b) ? b.Body : null;

    /// <summary>What a structure touched: a registered body, the structure whose cabin's walls they are, or null.</summary>
    internal Body Touched(GodotObject collider) => BodyOf(collider) ?? (collider is StaticBody3D n && n.GetParent() is CabinWorld cabin && n == cabin.Cabin ? BodyOf(cabin.Hull) : null);

    /// <summary>A node that waits for a structure in another space answers for it from now on, or no more (null).</summary>
    internal void Answers(CollisionObject3D node, BodyBinding of)
    {
        if (of != null) _byCollider[node.GetInstanceId()] = of;
        else if (GodotObject.IsInstanceValid(node)) _byCollider.Remove(node.GetInstanceId());
    }

    /// <summary>
    /// The structure that holds up what stands on a thing that was met: itself, or the one in whose cabin it stands. Null: the world's own (its ground, a tree, a place).
    /// <paramref name="loose"/>: cargo, a bag, a creature, which holds up nothing of its own: whatever it stands on does.
    /// </summary>
    public Body HolderOf(GodotObject met, out bool loose)
    {
        loose = false;
        if (BodyOf(met) is Body b)
        {
            if (PhysicsWorld.IsStructure(b)) return b;
            loose = true;
            return b.Frame;
        }
        if (met is not Node n) return null;
        CabinWorld cabin = OwnWorld.Of(n) as CabinWorld;
        loose = cabin != null ? n != cabin.Cabin : n is CollisionObject3D o && (o.CollisionLayer & Layers.Props) != 0;
        return cabin == null ? null : BodyOf(cabin.Hull);
    }

    public IReadOnlyList<BodyBinding> Bindings => _bindings;

    // ---- What the bodies draw -------------------------------------------------------------

    /// <summary>From now on this is what a bound body draws: hung in the drawn world, where the body stands.</summary>
    public void Draws(Body body, Drawn drawn)
    {
        BodyBinding of = BindingOf(body);
        of.Drawn = drawn;
        _drawn.Add(of);
        if (drawn.GetParent() != HolderOf(body)) Hang(of);
        drawn.Holder = By(body);
    }

    /// <summary>
    /// The body whose Drawn what a body draws hangs by, null for the world's root. A structure's hangs by the root whatever holds it: it is hundreds of nodes
    /// (a wide Frigate's 548), and hung by its holder's each of them left the tree and came back as it changed hands, 6 ms on that one tick.
    /// </summary>
    static Body By(Body body) => PhysicsWorld.IsStructure(body) ? null : body.Frame;

    /// <summary>Its place in the axes of what it hangs by.</summary>
    static Transform3D PlaceOf(Body body) => PhysicsWorld.IsStructure(body) ? GodotMath.WorldTransformOf(body) : GodotMath.TransformOf(body);

    /// <summary>The node it hangs by.</summary>
    Node3D HolderOf(Body body) => By(body) == null ? DrawnRoot
        : BindingOf(body.Frame)?.Drawn ?? throw new System.InvalidOperationException($"{body.Label} is held by {body.Frame.Label}, which draws nothing here for it to hang by");

    /// <summary>A body put somewhere by the rules: what it draws is there at once, and what every structure in it draws.</summary>
    internal void Put(BodyBinding of)
    {
        if (of.Drawn == null) return;
        Hang(of);
        if (!PhysicsWorld.IsStructure(of.Body)) return;
        foreach (BodyBinding b in _drawn)
            if (b != of && PhysicsWorld.IsStructure(b.Body) && b.Body.IsIn(of.Body)) Hang(b);
    }

    void Hang(BodyBinding of)
    {
        of.Drawn.Hang(HolderOf(of.Body), PlaceOf(of.Body));
        of.Drawn.Holder = By(of.Body);
    }

    /// <summary>
    /// The one place what the bodies draw is written, as the tick ends: each where its body stands, a structure in the world and what lies in one in its axes.
    /// A small thing that changed hands since the last tick is handed over from where it was drawn then, so all of those are read before any is written.
    /// </summary>
    void Draw()
    {
        _handed.Clear();
        foreach (BodyBinding b in _drawn)
        {
            if (b.Drawn.Holder == By(b.Body)) continue;
            Node3D to = HolderOf(b.Body);
            _handed.Add((b, to, to.GlobalTransform.AffineInverse() * b.Drawn.GlobalTransform));
        }
        foreach (var (b, to, was) in _handed) b.Drawn.Cross(to, By(b.Body), was, PlaceOf(b.Body));
        DrawnHanded = _handed.Count;
        DrawnWrites = 0;
        foreach (BodyBinding b in _drawn)
            if (b.Drawn.Place(PlaceOf(b.Body))) DrawnWrites++;
    }

    // ---- One tick -------------------------------------------------------------------------

    public void Step(float dt)
    {
        _watch.Restart();
        foreach (BodyBinding b in _bindings) _orderDirty |= b.Ordered != b.Body.Frame;
        if (_orderDirty) SortMoveOrder();
        // The world this host's bodies live in, asked through its own queries.
        Query.World = IsInsideTree() ? WorldQuery.Of(this) : null;

        World.BeginTick();
        for (int i = 0; i < _bindings.Count; i++) _bindings[i].Sync(this, dt);
        for (int i = 0; i < _bindings.Count; i++) _bindings[i].Strike(this); // (with every body's speed read: a crash of two is judged by both)
        World.ApplyForces(dt);
        World.Integrate(dt);
        Twins.Tick();
        int next = 0;
        for (; next < _moveOrder.Count && _moveOrder[next].MoveOrder == 0; next++)
            if (_moveOrder[next].Body.Motion == Motion.Kinematic) _moveOrder[next].Move(this, dt);
        for (; next < _moveOrder.Count; next++)
            if (_moveOrder[next].Body.Motion == Motion.Kinematic) _moveOrder[next].Move(this, dt);
        World.EndTick(dt);
        for (int i = 0; i < _bindings.Count; i++) _bindings[i].Flush(this, dt);
        if (SpaceIn != null) Copies.Tick(dt);
        World.FinishTick();
        Draw();
        LastStepMs = _watch.Elapsed.TotalMilliseconds;
    }

    void SortMoveOrder()
    {
        _bindings.Sort((a, b) => a.Body.Id.CompareTo(b.Body.Id));
        _moveOrder.Clear();
        _moveOrder.AddRange(_bindings);
        _moveOrder.Sort((a, b) => a.MoveOrder != b.MoveOrder ? a.MoveOrder.CompareTo(b.MoveOrder)
            : a.MoveOrder == 0 && a.Body.Depth != b.Body.Depth ? a.Body.Depth.CompareTo(b.Body.Depth) : a.Body.Id.CompareTo(b.Body.Id));
        foreach (BodyBinding b in _bindings) b.Ordered = b.Body.Frame;
        _orderDirty = false;
    }

    /// <summary>Engines don't wake a resting body when the ground under it changes, so do it here.</summary>
    void WakeIn(Region region)
    {
        foreach (BodyBinding b in _bindings)
            if (region.Contains(b.Body.WorldPosition) || region.Contains(b.Body.WorldCenterOfMass))
                b.Wake();
    }
}
