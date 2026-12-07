using System.Linq;
using PlanetSurface.Skies;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The frames the crossing carries a crosser through (each orbit zone's fixed frame and the system's, on the one clock), and what
/// the seam keeps for each world it lays out, let go of as the world manager frees the world (<see cref="Worlds.WorldManager.Freeing"/>).
/// </summary>
public partial class Spaceflight
{
    /// <summary>What the flight keeps of a zone let go of, dropped.</summary>
    void Forget(SurfaceZone z)
    {
        _surfaceShownOf.Remove(z);
        _groundShownOf.Remove(z);
        _hiddenKidsOf.Remove(z);
        _sunOf.Remove(z);
        _highest.Remove(z);
        foreach (Vessel w in _wreckFadeOf.Keys.Where(w => w.Zone == z).ToList()) _wreckFadeOf.Remove(w);
        if (z is not OrbitZone o) return;
        _laidOut.Remove(o);
        foreach (Celestial c in o.Bodies) _leftAt.Remove(c); // where a world of it was left from holds it
    }

    // ---- The system's frame and a zone's -------------------------------------------------------------------------

    /// <summary>A point of a zone's world in the system's frame (m), on the one clock: from its own body, its frame.</summary>
    public static D3 ToSystem(OrbitZone o, N.Vector3 world)
    {
        Celestial a = o.Home;
        double days = o.Days();
        N.Vector3 g = a.ToGlobe(world);
        return o.Home.Seen.Position(a.Body, days) + a.Orient(days).ToSystem(new D3(g.X, g.Y, g.Z));
    }

    /// <summary>A point of the system's frame in a zone's world.</summary>
    public static N.Vector3 FromSystem(OrbitZone o, D3 p)
    {
        Celestial a = o.Home;
        double days = o.Days();
        D3 g = a.Orient(days).ToGlobe(p - o.Home.Seen.Position(a.Body, days));
        return a.ToWorld(new N.Vector3((float)g.X, (float)g.Y, (float)g.Z));
    }

    /// <summary>The turn taking a zone's world directions to the system's.</summary>
    public static N.Quaternion WorldToSystem(OrbitZone o)
    {
        Celestial a = o.Home;
        StarSystem.Orientation oa = a.Orient(o.Days());
        N.Vector3 F(D3 d) => new((float)d.X, (float)d.Y, (float)d.Z);
        return N.Quaternion.Normalize(OrbitZone.FromAxes(F(oa.X), F(oa.Y), F(oa.Z)) * N.Quaternion.Conjugate(a.Turn));
    }
}
