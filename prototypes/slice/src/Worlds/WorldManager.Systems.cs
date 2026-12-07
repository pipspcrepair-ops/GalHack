using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Worlds;

/// <summary>The star systems whose worlds are made: the start's, and out among the stars the one you are in and the one a fold is making.</summary>
public partial class WorldManager
{
    /// <summary>A system out among the stars (not the start's): its star, model, light, sky and the zones made in it.</summary>
    public sealed class Abroad
    {
        public int Star;
        public StarSystem System;
        public SkySystem Light;
        public SystemShare Share;
        public GalaxySky Stars;
        public BodySurfaces Surfaces;
        public readonly List<OrbitZone> Orbits = new();

        /// <summary>Every zone of it: its orbits and the surfaces in them.</summary>
        public IEnumerable<SurfaceZone> Zones => Orbits.SelectMany(o => o.Bodies.Select(c => c.Surface).Where(s => s != null).Prepend<SurfaceZone>(o));
    }

    /// <summary>The system you are in when it isn't the start's, or null at home.</summary>
    public Abroad Away { get; internal set; }

    /// <summary>The system a fold under way is making, till it arrives or is called off.</summary>
    internal Abroad Coming;

    /// <summary>The start's star in the catalogue.</summary>
    public int HomeStar => Game.Place.Star;

    /// <summary>The start system: the one its star's search found, carrying the start's set.</summary>
    public StarSystem HomeSystem => Game.Place.System;

    /// <summary>What every star of the galaxy holds, the start's system among them: the one way any star's system is had.</summary>
    public StarProfile Profile => _profile ??= new StarProfile(Game.Place);
    StarProfile _profile;

    /// <summary>The star whose system you are in.</summary>
    public int StarHere => Away?.Star ?? HomeStar;

    /// <summary>The system you are in.</summary>
    public StarSystem SystemHere => Away?.System ?? HomeSystem;

    /// <summary>What the system you are in gives a body of it made as a world, and the far looks its skies share.</summary>
    SystemShare ShareFor(Orbiter body) => Away != null ? Away.Share with { Body = body } : Game.Place.Share(body);
    BodySurfaces SurfacesHere => Away != null ? Away.Surfaces : Game.Surface.Sky.Surfaces;

    /// <summary>The start system's zones wait parked while you are out among the stars.</summary>
    public bool HomeParked { get; internal set; }

    /// <summary>Whether a zone is one of a system out among the stars (freed when that system is left).</summary>
    public bool IsAbroad(SurfaceZone z) => Away != null && Away.Zones.Contains(z);

    /// <summary>Whether a world is in the system you are in (the start system's, or the star's you folded to).</summary>
    public bool InSystemHere(SurfaceZone world) => IsAbroad(world) == (Away != null);

    /// <summary>A system out among the stars, let go of whole: its zones out of play and freed, its sky's textures and far looks with them.</summary>
    internal void FreeAbroad(Abroad a)
    {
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
        a.Surfaces?.Release();
    }
}
