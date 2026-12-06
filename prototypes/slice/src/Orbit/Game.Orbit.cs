using GalHack.Physics.Engine;
using Godot;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Game;

/// <summary>The game across zones: the planet's surface and its orbit, one of them the zone you are in.</summary>
public partial class Game
{
    /// <summary>The planet's surface zone. It stays in memory, as you left it, while you are in orbit.</summary>
    public SurfaceZone Surface { get; private set; }

    /// <summary>The orbit round the planet, once a climb out has started it; it stays in memory while you are below.</summary>
    public OrbitZone Orbit => Spaceflight?.Orbit;

    /// <summary>In orbit (not on the planet's surface).</summary>
    public bool InOrbit => Zone is OrbitZone;

    /// <summary>Out in space: a world's orbit, or round a star.</summary>
    public bool InSpace => Zone is OrbitZone;

    /// <summary>Climbing out, coming down, and everything that differs in space.</summary>
    public Spaceflight Spaceflight { get; private set; }

    /// <summary>Starts the game's zones: the surface it begins in, and the spaceflight that crosses to orbit and back.</summary>
    void StartZones()
    {
        Surface = Zone;
        Spaceflight = new Spaceflight { Name = "Spaceflight", Game = this };
        AddChild(Spaceflight);
        AddChild(new JumpView { Name = "Jump", Flight = Spaceflight }); // in from the start: its shader is ready before any spool
        Zone.Built += Spaceflight.PlanetBuilt;
    }

    /// <summary>Sets the chair within reach as the one to sit in.</summary>
    static bool TakeNearestChair(Vessel vessel, Vector3 eye)
    {
        vessel.NearestChair(eye, out GalHack.Structures.Int3 chair);
        vessel.TakeChair(chair);
        return true;
    }

    /// <summary>
    /// The last step of a zone handover: the zone you are in is now <paramref name="zone"/>, and the view draws it. The
    /// cockpit console and the shots' effects go with you; everything the menu, the visor and the tools ask about
    /// (structures, containers, devices) is that zone's.
    /// </summary>
    internal void EnterZone(SurfaceZone zone)
    {
        // The shots go with you; the console follows only if it isn't riding a hull with you.
        foreach (Node n in new Node[] { Console, Shots })
            if (n != null && n.GetParent() is SurfaceZone && n.GetParent() != zone) n.Reparent(zone, false);
        zone.Camera = Camera;
        zone.Focus = Focus;
        zone.Interests = Interests;
        Zone = zone;
        Draw(zone);
        // The view goes with the sleeper at once, in the frame of the world entered: nothing later in this tick reads the camera
        // where the world left had it (the frames differ since T2.2: a crossing carries the sleeper through the map's frame).
        if (Survivor != null) Camera.GlobalTransform = FixedCamera ?? View(0f);
        if (zone.Planet != null) zone.Planet.Context.Load.End(); // played there now: its load is over
        CloseContainer();
    }

    // ---- Worlds of their own, and the one drawn ---------------------------------------------

    /// <summary>
    /// A zone into play in a Godot world of its own (ARCHITECTURE.md rule 2): its own World3D, physics space and scene root,
    /// under the game beside the view, parked till it is entered unless it is the one the game starts in.
    /// </summary>
    internal void AddWorld(SurfaceZone zone, bool parked = true)
    {
        var world = new OwnWorld { Name = "World" + zone.Name };
        if (parked) world.Park();
        AddChild(world);
        world.AddChild(zone);
    }

    /// <summary>
    /// The world this machine draws (ARCHITECTURE.md rule 12): the sleeper's, from the moment they enter it. The view takes its
    /// World3D: nothing in any world moves. The camera, the figure, the hands and torch, the jump's tunnel and the globes are the
    /// view's, outside every world, so they are drawn in whichever is.
    /// </summary>
    public SurfaceZone Drawn { get; private set; }

    /// <summary>The World3D this game has the view draw (its <see cref="Drawn"/> world's).</summary>
    World3D _drawing;

    /// <summary>The meta the view keeps its own World3D under, from before any game's worlds took it.</summary>
    static readonly StringName ViewsOwn = "views_own_world";

    internal void Draw(SurfaceZone zone)
    {
        if (zone == Drawn) return;
        Viewport view = GetViewport();
        if (!view.HasMeta(ViewsOwn)) view.SetMeta(ViewsOwn, view.World3D);
        view.World3D = _drawing = OwnWorld.Of(zone).FindWorld3D();
        Drawn = zone;
    }

    /// <summary>The view given its own World3D back as the game goes, unless another game draws in it by then (a new game is made before the last is freed).</summary>
    public override void _ExitTree()
    {
        Viewport view = GetViewport();
        if (_drawing != null && view.World3D == _drawing) view.World3D = view.GetMeta(ViewsOwn).As<World3D>();
    }
}
