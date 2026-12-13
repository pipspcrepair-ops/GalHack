using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Worlds;

/// <summary>
/// The star systems in play, one list (the start's first): each with its worlds, its light, sky and far looks. A system a fold is
/// making is in the list from its first world, and arrives (its things put back from the ledger) as the fold does.
/// </summary>
public partial class WorldManager
{
    /// <summary>A star system with worlds made: its star, model, light, sky, far looks and the zones made in it.</summary>
    public sealed class SystemInPlay
    {
        public int Star { get; init; }
        public StarSystem System { get; init; }
        public SystemShare Share { get; init; }
        public SkySystem Light;
        public GalaxySky Stars;
        public BodySurfaces Surfaces;
        public readonly List<OrbitZone> Orbits = new();

        /// <summary>Its first world, made before any orbit holds it (the start world), or null.</summary>
        public SurfaceZone First;

        /// <summary>Its things are in play (put back from the ledger): false while a fold is still making it.</summary>
        public bool Arrived;

        /// <summary>Every zone of it: its orbits and the surfaces in them (its first world alone before it has an orbit).</summary>
        public IEnumerable<SurfaceZone> Zones
        {
            get
            {
                if (Orbits.Count == 0 && First != null) yield return First;
                foreach (OrbitZone o in Orbits)
                {
                    yield return o;
                    foreach (Celestial c in o.Bodies)
                        if (c.Surface != null) yield return c.Surface;
                }
            }
        }

        /// <summary>What it gives a body of it made as a world.</summary>
        public SystemShare ShareFor(Orbiter body) => Share with { Body = body };
    }

    readonly List<SystemInPlay> _systems = new();

    /// <summary>Every star system in play, the start's first.</summary>
    public IReadOnlyList<SystemInPlay> Systems => _systems;

    /// <summary>The start system: parked when left, never freed (until root-fix task T3.4 frees it like any other).</summary>
    public SystemInPlay Home => _systems[0];

    /// <summary>The start's star in the catalogue.</summary>
    public int HomeStar => Game.Place.Star;

    /// <summary>The start system: the one its star's search found, carrying the start's set.</summary>
    public StarSystem HomeSystem => Game.Place.System;

    /// <summary>What every star of the galaxy holds, the start's system among them: the one way any star's system is had.</summary>
    public StarProfile Profile => _profile ??= new StarProfile(Game.Place);
    StarProfile _profile;

    /// <summary>The system in play a zone is of, or null.</summary>
    public SystemInPlay SystemOf(SurfaceZone z) => _systems.Find(s => s.Zones.Contains(z));

    /// <summary>The system in play a body is of, or null.</summary>
    public SystemInPlay SystemOf(Orbiter body) => body == null ? null : _systems.Find(s => s.System.Root.Key == body.Anchor.System);

    /// <summary>The system in play round a star of the catalogue, or null.</summary>
    public SystemInPlay SystemAt(int star) => _systems.Find(s => s.Star == star);

    /// <summary>A system into play, from its first world (a fold makes one as it spools).</summary>
    internal void Add(SystemInPlay system) => _systems.Add(system);

    /// <summary>The start system's zones wait parked while you are out among the stars.</summary>
    public bool HomeParked { get; internal set; }

    /// <summary>
    /// Every system out among the stars that no point holds (no sleeper on any of its worlds, no crossing bound for one), freed
    /// whole; one still being made is a fold's, and stays. Until root-fix task T3.4 the start system is only ever parked.
    /// </summary>
    internal void FreeUnheld()
    {
        Settle(); // the points as they are now
        for (int i = _systems.Count - 1; i > 0; i--)
            if (_systems[i].Arrived && !_systems[i].Zones.Any(Held)) FreeSystem(_systems[i]);
    }

    /// <summary>A system let go of whole: its zones out of play and freed, its sky's textures and far looks with them.</summary>
    internal void FreeSystem(SystemInPlay a)
    {
        foreach (Making m in _making.Values.Where(m => m.Root.Anchor.System == a.System.Root.Key).ToList())
            if (m.Ready) _making.Remove(m.Root); // made: its world goes with the rest below
            else Unmake(m); // still being made: it goes, made so far
        foreach (SurfaceZone z in a.Zones.ToList())
        {
            if (z is OrbitZone o && o.Space != null)
            {
                o.Space.Show(false, 0f);
                o.Space.Release();
            }
            foreach (object dead in _ids.Keys.Where(k => k is Vessel w && w.Zone == z || k is Slice.Items.Lootable l && z.IsNodeReady() && z.Loot.All.Contains(l)).ToList()) _ids.Remove(dead);
            Free(z);
        }
        a.Orbits.Clear();
        a.Stars.Release();
        if (a.Surfaces != null) a.Surfaces.Release(); // none yet when a fold is called off before its far looks' array is made (made a tick after the system joins, so no one tick pays for both)
        _systems.Remove(a);
    }
}
