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

    /// <summary>Every orbit made, the start world's first.</summary>
    readonly List<OrbitZone> _orbits = new();

    /// <summary>The orbit round the start world.</summary>
    public OrbitZone FirstOrbit => _orbits.Count > 0 ? _orbits[0] : null;

    /// <summary>Every orbit zone made so far, the start world's first.</summary>
    public IEnumerable<OrbitZone> Orbits => _orbits;

    /// <summary>
    /// Every zone in play: the start system's orbits and every surface in them (the start world alone, before its orbit is
    /// made), and out among the stars the zones of the system you are in.
    /// </summary>
    public IEnumerable<SurfaceZone> AllZones()
    {
        if (_orbits.Count == 0) yield return Game.Surface;
        foreach (OrbitZone o in Orbits)
        {
            yield return o;
            foreach (Celestial c in o.Bodies)
                if (c.Surface != null) yield return c.Surface;
        }
        if (Away != null)
            foreach (SurfaceZone z in Away.Zones) yield return z;
    }

    /// <summary>Every surface of the system.</summary>
    public IEnumerable<SurfaceZone> AllSurfaces() => AllZones().Where(z => z is not OrbitZone);

    /// <summary>The orbit a body is in (as its globe or a moon of it), or null if it has none yet: the start system's, or the one you are in.</summary>
    public OrbitZone OrbitOf(Orbiter body) => OrbitsHere.FirstOrDefault(o => o.Bodies.Exists(c => c.Body == body));

    /// <summary>The start system's orbits, and those of the star you folded to.</summary>
    internal IEnumerable<OrbitZone> OrbitsHere => Orbits.Concat(Away?.Orbits ?? Enumerable.Empty<OrbitZone>());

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
        foreach (OrbitZone o in Orbits.ToList())
            if (IsInstanceValid(o) && !o.IsInsideTree()) o.Free();
    }

    // ---- Names and keys -------------------------------------------------------------------------------------------

    /// <summary>
    /// A world's key (ARCHITECTURE.md 4): the game's seed, the star whose system holds it, its body there and its layer. A world with
    /// no body of its own is its system's home world.
    /// </summary>
    public Slice.Game.WorldKey WorldKeyOf(SurfaceZone z)
    {
        Abroad of = new[] { Away, Coming }.FirstOrDefault(a => a != null && a.Zones.Contains(z));
        StarSystem system = of == null ? HomeSystem : of.System;
        Orbiter body = z is OrbitZone o ? o.Home.Body : z.Body ?? system.Home;
        return Slice.Game.WorldKey.At(Game.World.Seed, of == null ? HomeStar : of.Star, IndexOf(system, body), z is OrbitZone ? Slice.Game.Layer.Orbit : Slice.Game.Layer.Surface);
    }

    /// <summary>A body's short name in the records: its place in the system's list; out among the stars, the star's too (a body of the system you are in, or of the one a fold is making).</summary>
    string KeyOf(Orbiter body)
    {
        if (IndexOf(HomeSystem, body) is >= 0 and int i) return "b" + i;
        Abroad of = AbroadOf(body);
        return of == null ? "b-1" : $"s{of.Star}b{IndexOf(of.System, body)}";
    }

    /// <summary>The system out among the stars a body is of: the one you are in, or the one a fold is making.</summary>
    Abroad AbroadOf(Orbiter body) => new[] { Away, Coming }.FirstOrDefault(a => a != null && IndexOf(a.System, body) >= 0);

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
        if (new[] { Away, Coming }.FirstOrDefault(a => a != null && a.Zones.Contains(z)) is { } of)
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
