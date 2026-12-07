using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Worlds;

/// <summary>
/// The world manager (ARCHITECTURE.md 2): it makes, parks, frees and restores the game's worlds and keeps their records (the
/// ledger, ARCHITECTURE.md 4c). Travel (a vessel's climb, warp or fold, and the seam the local sleeper sees) is <see cref="Spaceflight"/>'s;
/// it asks here for the worlds it goes to. Made with the game, before its start is found, so it is there from the moment the game
/// enters the tree.
/// </summary>
public partial class WorldManager : Node
{
    public Game.Game Game;
    public readonly OrbitRules Rules = OrbitRules.Shared;

    /// <summary>The system's clock as the worlds read it, in days (the view's body below, until the galaxy clock: root-fix task T2.4 slice 1c).</summary>
    internal Func<double> Days = () => 0.0;

    /// <summary>A world made for a body other than the start world, its surface set to wait parked (the seam lays it out from there).</summary>
    public event Action<SurfaceZone> BodyAdded;

    /// <summary>An orbit made to be arrived in over the band (a warp's or a fold's): its wrecks are laid out as they are.</summary>
    public event Action<OrbitZone> ArrivedOverBand;

    /// <summary>A world about to be freed: whatever is kept for it elsewhere is let go of.</summary>
    public event Action<SurfaceZone> Freeing;

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) FreeLoose();
    }

    /// <summary>
    /// A zone into play in a Godot world of its own (ARCHITECTURE.md rule 2): its own World3D, physics space and scene root,
    /// under the game beside the view, parked till it is entered unless it is the one the game starts in.
    /// </summary>
    internal void AddWorld(SurfaceZone zone, bool parked = true)
    {
        var world = new OwnWorld { Name = "World" + zone.Name };
        if (parked) world.Park();
        Game.AddChild(world);
        world.AddChild(zone);
    }

    // ---- The worlds in play ----------------------------------------------------------------------------------------

    /// <summary>The start world: its system's first world, the start of the list (made once its start is found).</summary>
    internal void AddStart(SurfaceZone start)
    {
        _systems.Add(new SystemInPlay { Star = HomeStar, System = HomeSystem, Share = Game.Place.Share(HomeSystem.Home), First = start, Arrived = true });
        AddWorld(start, parked: false);
    }

    /// <summary>The orbit round the start world.</summary>
    public OrbitZone FirstOrbit => Home.Orbits.Count > 0 ? Home.Orbits[0] : null;

    /// <summary>Every orbit zone of the start system made so far, the start world's first.</summary>
    public IEnumerable<OrbitZone> Orbits => Home.Orbits;

    /// <summary>Every zone in play: every zone of each system whose things are in play (not one a fold is still making), the start's first.</summary>
    public IEnumerable<SurfaceZone> AllZones() => _systems.Where(s => s.Arrived).SelectMany(s => s.Zones);

    /// <summary>Every surface in play.</summary>
    public IEnumerable<SurfaceZone> AllSurfaces() => AllZones().Where(z => z is not OrbitZone);

    /// <summary>The orbit a body is in (as its globe or a moon of it), or null if it has none yet.</summary>
    public OrbitZone OrbitOf(Orbiter body) => SystemOf(body)?.Orbits.Find(o => o.Bodies.Exists(c => c.Body == body));

    /// <summary>The body in an orbit zone, or null.</summary>
    public static Celestial CelestialOf(OrbitZone o, Orbiter body) => o?.Bodies.Find(c => c.Body == body);

    /// <summary>Lets go of a zone: what is kept for it elsewhere, then its world with it.</summary>
    public void Free(SurfaceZone z)
    {
        Freeing?.Invoke(z);
        if (!IsInstanceValid(z)) return;
        Node gone = OwnWorld.Of(z) is { } world ? world : z; // its world goes with it (one made for a jump and never entered has none)
        if (gone.IsInsideTree()) gone.QueueFree();
        else gone.Free();
        Game.Gc.WorldFreed(); // its memory goes back to the system
    }

    /// <summary>The game goes: an orbit made that never entered the scene goes with it.</summary>
    void FreeLoose()
    {
        foreach (OrbitZone o in _systems.SelectMany(s => s.Orbits).ToList())
            if (IsInstanceValid(o) && !o.IsInsideTree()) o.Free();
    }

    // ---- Names and keys -------------------------------------------------------------------------------------------

    /// <summary>
    /// A world's key (ARCHITECTURE.md 4): the game's seed, the star whose system holds it, its body there and its layer. A world with
    /// no body of its own is its system's home world.
    /// </summary>
    public Slice.Game.WorldKey WorldKeyOf(SurfaceZone z)
    {
        SystemInPlay of = SystemOf(z) ?? Home;
        Orbiter body = z is OrbitZone o ? o.Home.Body : z.Body ?? of.System.Home;
        return Slice.Game.WorldKey.At(Game.World.Seed, of.Star, IndexOf(of.System, body), z is OrbitZone ? Slice.Game.Layer.Orbit : Slice.Game.Layer.Surface);
    }

    /// <summary>A body's short name in the records: its place in the system's list; out among the stars, the star's too.</summary>
    string KeyOf(Orbiter body)
    {
        if (IndexOf(HomeSystem, body) is >= 0 and int i) return "b" + i;
        SystemInPlay of = SystemOf(body);
        return of == null ? "b-1" : $"s{of.Star}b{IndexOf(of.System, body)}";
    }

    static int IndexOf(StarSystem model, Orbiter body)
    {
        for (int i = 0; i < (model?.Bodies.Count ?? 0); i++)
            if (model.Bodies[i] == body) return i;
        return -1;
    }

    /// <summary>
    /// Each zone's name in the records: the start world's orbit, surface and moons as they always were, any other
    /// world's orbit and surface by the body's key.
    /// </summary>
    public string NameOf(SurfaceZone z)
    {
        // Out among the stars: by the star, then the body's key in its system.
        if (SystemOf(z) is { } of && of != Home)
            return AbroadPrefix(of.Star) + (z is OrbitZone a ? ZoneLedger.Orbit + "/" + KeyOf(a.Home.Body) : ZoneLedger.Surface + "/" + KeyOf(z.Body));
        OrbitZone start = FirstOrbit;
        if (z is OrbitZone o) return o == start ? ZoneLedger.Orbit : ZoneLedger.Orbit + "/" + KeyOf(o.Home.Body);
        if (z == Game.Surface) return ZoneLedger.Surface;
        int moon = start?.Bodies.FindIndex(c => c.Surface == z) ?? -1;
        return moon > 0 ? ZoneLedger.Moon + moon : ZoneLedger.Surface + "/" + KeyOf(z.Body);
    }

    /// <summary>A wreck's record id carries its world's key past the start world's orbit (every orbit's sites are numbered alike).</summary>
    string WreckPrefix(Vessel v) => v.Zone is OrbitZone o && o != FirstOrbit ? KeyOf(o.Home.Body) + "-" : "";
}
