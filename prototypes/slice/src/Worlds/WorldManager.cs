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
public partial class WorldManager : Node, Wildlife.Shutdown.IWorkers
{
    public Game.Game Game;
    public readonly OrbitRules Rules = OrbitRules.Shared;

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
    /// under the game beside the view, parked till a point is on it (<see cref="Settle"/>), the game's hooks on it joined
    /// (<see cref="Slice.Game.Game.Join"/>).
    /// </summary>
    internal void AddWorld(SurfaceZone zone)
    {
        var world = new OwnWorld { Name = "World" + zone.Name };
        world.Park();
        Game.AddChild(world);
        world.AddChild(zone);
        Game.Join(zone);
    }

    // ---- The worlds in play ----------------------------------------------------------------------------------------

    /// <summary>The start world: its system's first world, the start of the list (made once its start is found).</summary>
    internal void AddStart(SurfaceZone start)
    {
        _systems.Add(new SystemInPlay { Star = HomeStar, System = HomeSystem, Share = Game.Place.Share(Game.Place.Body), First = start, Arrived = true });
        AddWorld(start);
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

    /// <summary>
    /// Lets go of a zone: what is kept for it elsewhere, then its world with it, once the worker jobs it started are over (they are
    /// cancelled now; till then it waits parked, out of play).
    /// </summary>
    public void Free(SurfaceZone z)
    {
        Freeing?.Invoke(z);
        _pointsOn.Remove(z);
        _sleepersOn.Remove(z);
        if (!IsInstanceValid(z)) return;
        if (OwnWorld.Of(z) is { } world) world.Park(); // out of play: nothing in it waits on a job again
        z.Generation.Stop();
        _going.Add(z);
        FreeGone();
    }

    /// <summary>Zones let go of whose worker jobs aren't all over yet.</summary>
    readonly List<SurfaceZone> _going = new();

    /// <summary>Each zone let go of whose jobs are over, freed with its world.</summary>
    void FreeGone()
    {
        for (int i = _going.Count - 1; i >= 0; i--)
        {
            SurfaceZone z = _going[i];
            if (!z.Generation.Idle) continue;
            _going.RemoveAt(i);
            Node gone = OwnWorld.Of(z) is { } world ? world : z; // its world goes with it (one made for a jump and never entered has none)
            if (gone.IsInsideTree()) gone.QueueFree();
            else gone.Free();
            Game.Gc.WorldFreed(); // its memory goes back to the system
        }
    }

    /// <summary>The game goes: an orbit made that never entered the scene goes with it.</summary>
    void FreeLoose()
    {
        foreach (OrbitZone o in _systems.SelectMany(s => s.Orbits).ToList())
            if (IsInstanceValid(o) && !o.IsInsideTree()) o.Free();
    }

    /// <summary>
    /// The game quits: the points settle no more, every world is parked (so nothing in one starts a job or waits on one again),
    /// and every world's worker jobs, and each system's far looks' painter, are cancelled.
    /// </summary>
    public void StopWork()
    {
        _stopped = true;
        foreach (SurfaceZone z in Working())
        {
            z.Prepared = false;
            if (OwnWorld.Of(z) is { } world) world.Park();
            z.Generation.Stop();
        }
        foreach (SystemInPlay s in _systems)
            if (s.Surfaces != null) s.Surfaces.Release();
    }

    /// <summary>No worker job of any world is still running.</summary>
    public bool WorkDone => Working().All(z => z.Generation.Idle) && _systems.All(s => s.Surfaces == null || s.Surfaces.Idle);

    /// <summary>Every zone that can have worker jobs: those in play (the start world from the moment it is made), those being made, those let go of.</summary>
    IEnumerable<SurfaceZone> Working() => _systems.SelectMany(s => s.Zones).Concat(_making.Values.SelectMany(m => new SurfaceZone[] { m.Orbit, m.Surface }))
        .Concat(_going).Where(z => z != null && IsInstanceValid(z));

    // ---- Names and keys -------------------------------------------------------------------------------------------

    /// <summary>
    /// A world's key (ARCHITECTURE.md 4): the game's seed, the star whose system holds it, its body there and its layer. A world with
    /// no body of its own is its system's first world (the start world, in the start system).
    /// </summary>
    public Slice.Game.WorldKey WorldKeyOf(SurfaceZone z)
    {
        SystemInPlay of = SystemOf(z) ?? Home;
        Orbiter body = z is OrbitZone o ? o.Home.Body : z.Body ?? of.Share.Body;
        return Slice.Game.WorldKey.At(Game.World.Seed, of.Star, IndexOf(of.System, body), z is OrbitZone ? Slice.Game.Layer.Orbit : Slice.Game.Layer.Surface);
    }

    /// <summary>A body's short name in the records: its star and its place in the system's list.</summary>
    string KeyOf(Orbiter body)
    {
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
    /// Each zone's name in the records: its star's zone, then its orbit or surface by its body's key. One rule for every system,
    /// the start's too.
    /// </summary>
    public string NameOf(SurfaceZone z)
    {
        SystemInPlay of = SystemOf(z) ?? Home;
        return AbroadPrefix(of.Star) + (z is OrbitZone o ? ZoneLedger.Orbit + "/" + KeyOf(o.Home.Body) : ZoneLedger.Surface + "/" + KeyOf(z.Body ?? of.Share.Body));
    }

    /// <summary>A zone's name in the records read back (<see cref="NameOf"/>): its star, whether it is a surface, and its body's place in the system's list; null if it names none.</summary>
    public static (int Star, bool Surface, int Body)? Parse(string zone)
    {
        var m = System.Text.RegularExpressions.Regex.Match(zone ?? "", $@"^{ZoneLedger.Star}(\d+)/({ZoneLedger.Orbit}|{ZoneLedger.Surface})/s\d+b(\d+)$");
        return m.Success ? (int.Parse(m.Groups[1].Value), m.Groups[2].Value == ZoneLedger.Surface, int.Parse(m.Groups[3].Value)) : null;
    }

    /// <summary>A world's body: an orbit's own, a surface's, the start's for the start world.</summary>
    public Orbiter BodyOf(SurfaceZone z) => z is OrbitZone o ? o.Home.Body : z.Body ?? (SystemOf(z) ?? Home).Share.Body;

    /// <summary>A wreck's record id carries its orbit's body key (every orbit's sites are numbered alike).</summary>
    string WreckPrefix(Vessel v) => v.Zone is OrbitZone o ? KeyOf(o.Home.Body) + "-" : "";
}
