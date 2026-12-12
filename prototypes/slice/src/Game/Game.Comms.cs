using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Slice.Construction;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using PlanetSurface.World;

namespace Slice.Game;

/// <summary>
/// How far a structure reaches: its panels (storage, core settings, the fabrication queue) open from inside its own area, and, with a
/// working comms block, from anywhere within that block's reach (slice.json comms): a few km, its world and that world's orbit, or its
/// star system. Its auto-transmit reaches Home as far.
/// </summary>
public partial class Game
{
    /// <summary>Whether a place (a zone, a point in it) is in a structure's reach: in its area, or, one of yours, within its comms.</summary>
    public bool InReach(Vessel v, SurfaceZone zone, Vector3 at) =>
        v.Zone == zone && StructureArea.Contains(v, at, Zone.Data.Rules.Build.Area) || v.IsPlayers && InComms(v, zone, at);

    /// <summary>Whether a place is within a structure's working comms.</summary>
    public bool InComms(Vessel v, SurfaceZone zone, Vector3 at) => v.Comms switch
    {
        null => false,
        { Rank: 0 } c => v.Zone == zone && zone.NearestCopy(v.Body.WorldPosition.ToGodot(), at).DistanceTo(at) <= c.Metres, // round the wrapped map
        { Rank: 1 } => WorldOf(v.Zone) is { } w && w == WorldOf(zone),
        _ => Worlds?.SystemOf(v.Zone) is { } s && s == Worlds.SystemOf(zone),
    };

    /// <summary>The world a zone is on or over (an orbit's, the world below it).</summary>
    static PlanetWorld WorldOf(SurfaceZone z) => z is OrbitZone o ? o.Below : z.Planet;

    /// <summary>Every structure with a core whose panels the local sleeper reaches, in every zone in play.</summary>
    public IEnumerable<Vessel> Reachable() =>
        (Worlds?.AllZones() ?? new[] { Zone }).SelectMany(z => z.Vessels).Where(v => !v.IsWreck && v.Structure.Core != null && InReach(v, Local.Body.Zone, Local.Body.WorldFeet));
}
