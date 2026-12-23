using System;
using GalHack.Stars;
using PlanetSurface.Skies;

namespace PlanetSurface;

/// <summary>
/// How big a star looks, worked out from docs/solar-systems.md section 6 ("Stars") and not from the game's own radius: at h = 1 its
/// disc's radius is 0.0095 rad × R / √L (its star's radius and brightness, suns) times the one sun scale the owner set (orbit.json's
/// starSkyScale, 8 Nov: "Simply make it bigger"), falling as 1 / chart distance from there, and never under the least any body is
/// drawn (<see cref="StarSystem.LeastAngular"/>: a compact star's point). SkyTest holds every world's sun to it, FoldTest the sky's.
/// </summary>
public static class SunRule
{
    /// <summary>The disc's radius, radians, for this system's star seen from so far, m.</summary>
    public static double Angle(StarSystem system, double distance)
    {
        StarModel star = StarModel.Of(system.Kind);
        double atH1 = 0.0095 * StarSystem.StarSkyScale * star.Radius / Math.Sqrt(star.Brightness);
        return Math.Max(Math.Asin(Math.Min(1.0, atH1 * system.Spread * StarSystem.AuMetres / distance)), StarSystem.LeastAngular);
    }
}
