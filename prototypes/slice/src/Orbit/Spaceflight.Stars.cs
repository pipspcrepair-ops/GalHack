using GalHack.Stars;
using Godot;
using PlanetSurface.Skies;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>Where the sky's stars stand from where you are: one answer for the map, the visor and the tests.</summary>
public partial class Spaceflight
{
    /// <summary>The direction to look, in the world, to see a direction of the catalogue.</summary>
    public Vector3 LookAlong(N.Vector3 catalogue)
    {
        // Round a body with no ground no surface's sky stands under you: the zone's own frame, turned into the system's.
        if (Game.InOrbit && !Orbit.HasGlobe) return GalaxySky.Basis(N.Quaternion.Conjugate(WorldToSystem(Orbit))) * (Stars.Field.Inverse() * new Vector3(catalogue.X, catalogue.Y, catalogue.Z));
        SkyRig sky = Below.Sky; // the sky of the world you are on, or over
        return (sky.Stars.Field * sky.SkyToStars).Inverse() * new Vector3(catalogue.X, catalogue.Y, catalogue.Z);
    }

    /// <summary>The direction to look, in the world, to see a catalogue star.</summary>
    public Vector3 LookToward(int star) => LookAlong(Stars.View.Direction[star]);

    /// <summary>The direction to look, in the world, to see a body of the system where the sky draws it; null where it draws it not.</summary>
    public Vector3? LookToward(Orbiter body)
    {
        var drawn = Game.Drawn is OrbitZone o && o.Space != null ? o.Space.Drawn : Game.Drawn?.Sky?.Drawn; // the drawn world's sky
        foreach (var (b, direction, _) in drawn ?? System.Linq.Enumerable.Empty<(Orbiter, Vector3, float)>())
            if (b == body) return direction;
        return null;
    }

    /// <summary>Where the jump target (a star or a body: the one target) stands in the sky from here, or null.</summary>
    public Vector3? TargetDirection => Target switch
    {
        null => null,
        { Body: { } body } => LookToward(body),
        _ => Stars?.View == null ? null : LookToward(Target.Star),
    };
}
