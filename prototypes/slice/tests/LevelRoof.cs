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
    /// too far for the ground there to be. Where none of the nearest has one, the first of them that stood gets one: a slab laid over the top of it (STAGING, told).
    /// </summary>
    /// <param name="fits">The height of the roof straight under a point where it fits it, or null.</param>
    /// <param name="off">Takes the sleeper so far from a point.</param>
    /// <param name="found">The place, its roof's middle, and what to call the roof.</param>
    public static IEnumerable<int> Find(Game.Game game, Func<Vector3, float?> fits, Func<Vector3, IEnumerable<int>> off, Action<PoiSite, Vector3, string> found)
    {
        SurfaceZone zone = game.Zone;
        var looked = new List<string>();
        PoiSite stood = null;
        foreach (PoiSite site in zone.Planet.Pois.OrderBy(p => Door(zone, p, game.Start).DistanceTo(game.Start)).Take(8))
        {
            foreach (int x in off(Door(zone, site, game.Start))) yield return x;
            for (int t = 0; t < 3600 && zone.Places.PlaceOf(site) is not { Ready: true }; t++) yield return 0;
            if (zone.Places.PlaceOf(site) is not { Ready: true } place) { looked.Add($"{site.Name} never stood"); continue; }
            if (CapitalHull.Of(site.Layout) != null) { looked.Add($"{site.Name}, under its wreck"); continue; }
            if (stood == null && Slab(zone, place) != null) stood = site;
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
                    found(site, top, $"the roof of {site.Name}");
                    yield break;
                }
                yield return 0;
            }
            looked.Add(site.Name);
        }
        string none = $"no level roof on the nearest places ({string.Join(", ", looked)})";
        if (stood == null) throw new InvalidOperationException($"SET-UP MISS: {none}, and none to lay one on");
        foreach (int x in off(Door(zone, stood, game.Start))) yield return x;
        for (int t = 0; t < 3600 && zone.Places.PlaceOf(stood) is not { Ready: true }; t++) yield return 0;
        if (zone.Places.PlaceOf(stood) is not { Ready: true } under || Slab(zone, under) is not { } mid) throw new InvalidOperationException($"SET-UP MISS: {none}, and {stood.Name} doesn't stand again");
        var laid = new List<Int3>();
        for (int x = -Wide; x <= Wide; x++) for (int z = -Wide; z <= Wide; z++) laid.Add(new Int3(mid.X + x, mid.Y, mid.Z + z));
        foreach (Int3 c in laid) stood.Instance.Blocks.Set(c, Laid);
        under.Remesh(laid);
        Vector3 on = under.ToWorld(new Vector3(mid.X + 0.5f, mid.Y + 1f, mid.Z + 0.5f));
        foreach (int x in off(on)) yield return x;
        if (fits(on + Vector3.Up * 3f) is not { } lies || MathF.Abs(lies - on.Y) > 0.05f) throw new InvalidOperationException($"SET-UP MISS: {none}, and nothing fits the slab laid on {stood.Name}");
        found(stood, on, $"a slab laid on {stood.Name} for a roof, {none}");
    }

    /// <summary>Half the slab's width, blocks, its middle one not counted; and what it is of.</summary>
    const int Wide = 6;
    static readonly Block Laid = new(BlockType.Cube, PoiGenerator.Gen.Material.Concrete, new Rgb(0x91, 0x90, 0x8c), Role.Roof);

    /// <summary>Where a slab of its own would lie on the most of a place, clear of all that stands there and 3 m or more over the ground: its middle block, or null.</summary>
    static Int3? Slab(SurfaceZone zone, Place place)
    {
        BlockGrid g = place.Site.Instance.Blocks;
        var tops = new Dictionary<(int, int), int>();
        for (int x = g.Min.X; x <= g.Max.X; x++)
            for (int z = g.Min.Z; z <= g.Max.Z; z++)
            {
                int y = g.Max.Y;
                while (y >= g.Min.Y && g.Get(new Int3(x, y, z)) is var b && (b.Type == BlockType.Air || b.Equals(Laid))) y--; // (one laid before is laid again)
                tops[(x, z)] = y;
            }
        (int Borne, Int3 At) best = default;
        for (int x = g.Min.X + Wide; x <= g.Max.X - Wide; x += 2)
            for (int z = g.Min.Z + Wide; z <= g.Max.Z - Wide; z += 2)
            {
                var under = new List<int>();
                for (int i = -Wide; i <= Wide; i++) for (int k = -Wide; k <= Wide; k++) under.Add(tops[(x + i, z + k)]);
                int y = under.Max() + 1, borne = under.Count(t => t == y - 1);
                Vector3 at = place.ToWorld(new Vector3(x + 0.5f, y + 1f, z + 0.5f));
                if (y <= g.Max.Y && borne > best.Borne && at.Y > zone.Grounds.Face(at.X, at.Z) + 3f) best = (borne, new Int3(x, y, z));
            }
        return best.Borne > 0 ? best.At : null;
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
