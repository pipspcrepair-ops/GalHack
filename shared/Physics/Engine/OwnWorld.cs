using System.Collections.Generic;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// A Godot world of its own (ARCHITECTURE.md rule 2): a SubViewport that is never drawn, holding its own World3D, so its own
/// physics space and render scenario. Each world in play holds its scene root in one, and each structure's cabin is one
/// (<see cref="CabinWorld"/>). The view draws a world by taking its World3D, never by moving a node.
///
/// <para><b>Parked</b>, a world is paused whole, and nothing in it is touched: its space stops stepping
/// (<see cref="PhysicsServer3D.SpaceSetActive"/>), so every body keeps its place, velocity and sleep, its layers, masks and
/// disable mode; and nothing in it is processed. That pause is <see cref="Node.ProcessModeEnum.WhenPaused"/>: the only process
/// mode that stops a node's callbacks, timers, tweens, sound and particles without disabling it, which would take every body
/// out of its space (a hull of thousands of shapes cost 10 to 15 ms to take out or put back). Its one premise: the scene tree
/// is paused only to quit (Wildlife.Shutdown, which disables parked worlds first so they don't run then; WorldsTest holds it).</para>
///
/// <para>A world inside another (a cabin in a hull, to any depth) steps only while every world out from it runs: it takes its
/// outer world's pause as it enters the tree, and its nodes pause with it by inheritance. A structure's cabin hangs in its zone's world whatever the structure is in,
/// apart from the structure's body, which is another one in each space it goes into: whoever made it tells what it is inside and which body is its hull now
/// (<see cref="Told"/>).</para>
/// </summary>
public partial class OwnWorld : SubViewport
{
    public OwnWorld()
    {
        OwnWorld3D = true;
        // Its space has room for so many pairs and contacts (project.godot, jolt_physics_3d/limits: max_body_pairs, max_contact_constraints). Past
        // that, contacts are ignored and things pass through each other; the engine warns once a game and is silent after; in tests any such
        // warning fails the run (Testing.Thrown).
        RenderTargetUpdateMode = UpdateMode.Disabled;
        Size = new Vector2I(2, 2);
        Query = new WorldQuery(this);
    }

    /// <summary>Its physics space.</summary>
    public Rid Space => FindWorld3D().Space;

    /// <summary>Every ray and shape query in it (ARCHITECTURE.md section 6).</summary>
    public WorldQuery Query { get; }

    /// <summary>The real lights it lights by, its cabins' included (filed by the slice's SkyLit; sun and moon aren't in it).</summary>
    public readonly System.Collections.Generic.HashSet<Light3D> Lights = new();

    /// <summary>Paused, by <see cref="Park"/>.</summary>
    public bool Parked { get; private set; }

    /// <summary>Its space steps: neither it nor any world out from it is parked.</summary>
    public bool Stepping => !Parked && (_outer == null || _outer.Stepping);

    OwnWorld _outer;
    readonly List<OwnWorld> _inner = new(), _holding = new();

    /// <summary>The world this one is inside (a cabin's: the space its structure stands in), or null.</summary>
    public OwnWorld Outer => _outer;

    /// <summary>The worlds inside this one that have worlds inside them: the cabins, here, of structures that hold structures.</summary>
    public IReadOnlyList<OwnWorld> Holding => _holding;

    /// <summary>A cabin's: its structure's body, in the world outside.</summary>
    public CollisionObject3D Hull => _hull?.Invoke() ?? GetParent<CollisionObject3D>();

    System.Func<OwnWorld> _outside;
    System.Func<CollisionObject3D> _hull;

    /// <summary>A cabin that doesn't hang under its structure's body: what it is inside now, and that body.</summary>
    public void Told(System.Func<OwnWorld> outside, System.Func<CollisionObject3D> hull)
    {
        (_outside, _hull) = (outside, hull);
        Find();
    }

    /// <summary>Its structure changed hands: what it is inside is asked again.</summary>
    public void Find()
    {
        if (!IsInsideTree()) return;
        OwnWorld outer = _outside?.Invoke() ?? Of(GetParent());
        if (outer == _outer) return;
        Leave();
        _outer = outer;
        if (_outer != null)
        {
            _outer._inner.Add(this);
            if (_outer._inner.Count == 1) _outer._outer?._holding.Add(_outer);
            if (_inner.Count > 0) _outer._holding.Add(this); // (gone in with others in it)
        }
        Step();
    }

    void Leave()
    {
        if (_outer == null) return;
        _outer._inner.Remove(this);
        _outer._holding.Remove(this);
        if (_outer._inner.Count == 0) _outer._outer?._holding.Remove(_outer);
        _outer = null;
    }

    /// <summary>A cabin's: where its own axes are in the zone's world. Told by whoever makes it, as only they know the body it goes with.</summary>
    public System.Func<Transform3D> InWorld;

    /// <summary>Its axes in those of a world it is inside, however deep.</summary>
    public Transform3D In(OwnWorld outer) => outer.InWorld == null ? InWorld() : outer.InWorld().AffineInverse() * InWorld();

    /// <summary>Pauses it whole: its space and every inner world's stop stepping, and nothing in it is processed.</summary>
    public void Park()
    {
        if (Parked) return;
        Parked = true;
        ProcessMode = ProcessModeEnum.WhenPaused;
        Step();
    }

    /// <summary>Runs it again, exactly as it was parked.</summary>
    public void Run()
    {
        if (!Parked) return;
        Parked = false;
        ProcessMode = ProcessModeEnum.Inherit;
        Step();
    }

    void Step()
    {
        if (!IsInsideTree()) return;
        PhysicsServer3D.SpaceSetActive(Space, Stepping);
        foreach (OwnWorld w in _inner) w.Step();
    }

    public override void _EnterTree()
    {
        Find();
        Step();
    }

    public override void _ExitTree() => Leave();

    /// <summary>The world a node is held in: the nearest one it is in, or null outside every world (the view).</summary>
    public static OwnWorld Of(Node n)
    {
        for (; n != null; n = n.GetParent())
            if (n is OwnWorld w) return w;
        return null;
    }
}
