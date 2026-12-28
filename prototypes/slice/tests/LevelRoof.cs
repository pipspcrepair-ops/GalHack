using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Places;
using Slice.Surface;

namespace Slice.Tests;

/// <summary>A place's level roof to set something down on, and what is level straight under a point.</summary>
static class LevelRoof
{
    /// <summary>
    /// The nearest place to the start with a roof something fits, 3 m or more over the ground: the sleeper goes to stand so far from each door in turn, near enough for the place to stand and be solid,
    /// too far for the ground there to be.
    /// </summary>
    /// <param name="fits">The height of the roof straight under a point where it fits it, or null.</param>
    /// <param name="off">Takes the sleeper so far from a point.</param>
    public static IEnumerable<int> Find(Game.Game game, Func<Vector3, float?> fits, Func<Vector3, IEnumerable<int>> off, Action<PoiSite, Vector3> found)
    {
        SurfaceZone zone = game.Zone;
        var looked = new List<string>();
        foreach (PoiSite site in zone.Planet.Pois.OrderBy(p => Door(zone, p, game.Start).DistanceTo(game.Start)).Take(20))
        {
            foreach (int x in off(Door(zone, site, game.Start))) yield return x;
            for (int t = 0; t < 3600 && zone.Places.PlaceOf(site) is not { Ready: true }; t++) yield return 0;
            if (zone.Places.PlaceOf(site) is not { Ready: true } place) { looked.Add($"{site.Name} never stood"); continue; }
            BlockGrid g = site.Instance.Blocks; // (kept while it stands)
            for (int cx = g.Min.X; cx <= g.Max.X; cx += 2)
            {
                for (int cz = g.Min.Z; cz <= g.Max.Z; cz += 2)
                {
                    Vector3 over = place.ToWorld(new Vector3(cx, g.Max.Y + 3f, cz));
                    if (Under(zone, over, 0.5f, 0.05f, Layers.World) is not { } top || top.Y < zone.Grounds.Face(over.X, over.Z) + 3f || fits(over) is not { } y || MathF.Abs(y - top.Y) > 0.05f) continue;
                    foreach (int x in off(top)) yield return x;
                    if (fits(over) is not { } still || MathF.Abs(still - top.Y) > 0.05f)
                        throw new InvalidOperationException($"SET-UP MISS: the roof of {site.Name} isn't solid with nobody near");
                    found(site, top);
                    yield break;
                }
                yield return 0;
            }
            looked.Add(site.Name);
        }
        throw new InvalidOperationException($"SET-UP MISS: no roof it fits on the nearest places ({string.Join(", ", looked)})");
    }

    static Vector3 Door(SurfaceZone zone, PoiSite site, Vector3 by) => zone.Planet.NearestCopy(new Vector3(site.Entrance.X + 0.5f, site.Entrance.Y, site.Entrance.Z + 0.5f), by);

    /// <summary>What is solid straight under a point, where it is level as far as this round it, asked a point a metre; or null.</summary>
    /// <param name="of">Which of it: a hull, or a building's blocks.</param>
    public static Vector3? Under(SurfaceZone zone, Vector3 over, float round, float within, uint of)
    {
        PhysicsDirectSpaceState3D space = zone.GetWorld3D().DirectSpaceState;
        float low = float.MaxValue, high = float.MinValue;
        int n = Mathf.CeilToInt(round);
        for (int x = -n; x <= n; x++)
            for (int z = -n; z <= n; z++)
            {
                Vector3 from = over + new Vector3(x * round / n, 0f, z * round / n);
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * 80f, of));
                if (hit.Count == 0) return null;
                float y = hit["position"].AsVector3().Y;
                (low, high) = (MathF.Min(low, y), MathF.Max(high, y));
                if (high - low > within) return null;
            }
        return over with { Y = high };
    }
}
