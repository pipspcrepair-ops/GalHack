using GalHack.Physics.Engine;
using Godot;
using Slice.Orbit;
using Slice.Surface;

namespace Slice.Game;

/// <summary>The game across zones: the planet's surface and its orbit, one of them the zone you are in.</summary>
public partial class Game
{
    /// <summary>
    /// The start world: the world manager's (its first world) and the tests' to read, nobody else's (ARCHITECTURE.md 10: a system
    /// reads the world of the thing it acts for).
    /// </summary>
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
        AddChild(Lightning = new PlanetSurface.WeatherView.LightningFx { Name = "Lightning" });
        if (Drawn != null) ShowWeatherOf(Drawn); // (the start world is drawn before this)
        Zone.Built += Worlds.PlanetBuilt;
    }

    /// <summary>
    /// The last step of a zone handover: the zone you are in is now <paramref name="zone"/>, and the view draws it. The
    /// cockpit console goes with you (each world has its own shots and their effects); everything the menu, the visor and the
    /// tools ask about (structures, containers, devices) is that zone's.
    /// </summary>
    internal void EnterZone(SurfaceZone zone)
    {
        // The console follows only if it isn't riding a hull with you.
        if (Console != null && Console.GetParent() is not GalHack.Physics.Engine.Drawn) Console.Hang(zone.DrawnRoot, Transform3D.Identity);
        zone.Camera = Camera;
        Zone = zone;
        Draw(zone);
        // The view goes with the sleeper at once, in the frame of the world entered: nothing later in this tick reads the camera
        // where the world left had it (the frames differ since T2.2: a crossing carries the sleeper through the map's frame).
        if (Local != null) Camera.GlobalTransform = FixedCamera ?? View(0f);
        if (zone.Planet != null) zone.Planet.Context.Load.End(); // played there now: its load is over
        CloseContainer();
    }

    // ---- The world drawn ---------------------------------------------------------------------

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
        if (Drawn != null) Drawn.Sfx.SetLevels(0f, 0f); // the world left is no longer heard: its weather's loops stop (one still running would play on)
        Viewport view = GetViewport();
        if (!view.HasMeta(ViewsOwn)) view.SetMeta(ViewsOwn, view.World3D);
        view.World3D = _drawing = OwnWorld.Of(zone).FindWorld3D();
        Drawn = zone;
        ShowWeatherOf(zone);
        // The engine-wide state is the drawn world's from this frame (T2.7): its shader globals, and whose lights cast shadows.
        GalHack.View.Render.Drawn(_drawing);
        PlanetSurface.Skies.SunShadows.Resolve();
    }

    /// <summary>
    /// The view's one lightning (T2.7): drawn in the world drawn, by its weather's strikes alone, never a world's own. A world simulating
    /// undrawn strikes all the same (its hazards, its thunder's damage) and shows none of it.
    /// </summary>
    public PlanetSurface.WeatherView.LightningFx Lightning { get; private set; }

    /// <summary>
    /// The lightning shows the drawn world's weather: under its cloud base, as much of it as reaches the eye there; nothing of the last
    /// world's, and none while space is drawn (no sky, no cloud base).
    /// </summary>
    void ShowWeatherOf(SurfaceZone zone)
    {
        if (Lightning == null) return;
        SurfaceWeather w = zone is OrbitZone ? null : zone.Weather;
        Lightning.Fx = w;
        Lightning.LightShare = w != null ? () => w.SkyAtEye : () => 0f;
        Lightning.Clear();
    }

    /// <summary>The view given its own World3D back as the game goes, unless another game draws in it by then (a new game is made before the last is freed).</summary>
    public override void _ExitTree()
    {
        Viewport view = GetViewport();
        if (_drawing != null && view.World3D == _drawing)
        {
            view.World3D = view.GetMeta(ViewsOwn).As<World3D>();
            GalHack.View.Render.Drawn(view.World3D);
        }
    }
}
