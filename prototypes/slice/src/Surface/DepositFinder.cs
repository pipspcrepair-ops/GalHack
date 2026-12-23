using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using TerrainDigging.Terrain;

namespace Slice.Surface;

/// <summary>
/// The suit's ore scanner: the nearest deposit of each ore within 600 m (the planet generator
/// promises each common one within about 400 m of any walkable spot, and scatters the uncommon
/// ones so a walk finds them), at its ore body's centre, of
/// those the Sleeper tool can reach (dry, and near the surface). A
/// deposit dug out is no longer shown: its label leaves the compass and the next nearest takes its
/// place. Asked often, recomputed a few times a second.
/// </summary>
public sealed class DepositFinder
{
    public static readonly DepositKind[] Kinds = DepositField.EveryPlanet().ToArray();

    /// <summary>The deepest an ore body's centre may lie under the ground and still be shown, m.</summary>
    public const float MaxDepth = 9f;

    /// <summary>How far round an ore body's centre its cells are looked for, m.</summary>
    const int BodyReach = 6;

    readonly List<(string kind, Vector3 at)> _near = new();
    ulong _lastFrame;

    public IReadOnlyList<(string kind, Vector3 at)> Near(SurfaceZone zone, Vector3 from)
    {
        ulong frame = Engine.GetPhysicsFrames();
        if (zone.Planet == null) _near.Clear(); // in orbit: no ground under you, no deposits
        if (zone.Planet == null || frame - _lastFrame < 20 && _near.Count > 0) return _near;
        _lastFrame = frame;
        _near.Clear();
        foreach (DepositKind kind in Kinds)
            if (Nearest(zone, kind, from, 600f) is Vector3 at) _near.Add((kind == DepositKind.Water ? "ice" : kind.ToString().ToLowerInvariant(), at));
        return _near;
    }

    /// <summary>The nearest deposit of a kind still holding ore (its ore body's centre, frame coordinates), or null.</summary>
    public static Vector3? Nearest(SurfaceZone zone, DepositKind kind, Vector3 from, float within)
    {
        var planet = zone.Planet;
        double x = Mathx.WrapX(from.X, planet.Width), z = Mathx.Wrap(from.Z, planet.Height);
        var candidates = new List<(float dist, Vector3 at, double ox, double oy, double oz)>();
        foreach (Deposit d in planet.Map.Deposits.InRect(x - within, z - within, x + within, z + within))
        {
            if (d.Kind != kind) continue;
            planet.Source.OreCentre(d, out double ox, out double oy, out double oz);
            Vector3 at = planet.NearestCopy(new Vector3((float)ox, (float)oy, (float)oz), from);
            float dist = new Vector2(at.X - from.X, at.Z - from.Z).Length();
            // Only what the Sleeper tool can reach: dry, and its ore body near the surface (it can't cut deep rock).
            float ground = zone.Grounds.Natural(at.X, at.Z);
            if (dist < within && ground > 0.5f && ground - at.Y <= MaxDepth) candidates.Add((dist, at, ox, oy, oz));
        }
        candidates.Sort((a, b) => a.dist.CompareTo(b.dist));
        // The nearest one that still holds ore (only the near ones are ever looked at).
        foreach (var c in candidates)
            if (!Depleted(zone, kind, c.ox, c.oy, c.oz)) return c.at;
        return null;
    }

    /// <summary>
    /// True once a deposit's ore body has been dug out: no ore cell of its kind left round its centre. Nobody has dug in the chunks it
    /// lies in, as at nearly every deposit in the world: it holds what it was made with, and nothing is looked up (one looked up builds
    /// its chunk, and the nearest may be 600 m off). Dug there, the ore is looked for from the middle out till a cell of it is found,
    /// and again only once the ground round it is dug again.
    /// </summary>
    public static bool Depleted(SurfaceZone zone, DepositKind kind, double ox, double oy, double oz)
    {
        var store = zone.Planet.Terrain.Store;
        int cx = (int)System.Math.Floor(ox), cy = (int)System.Math.Floor(oy), cz = (int)System.Math.Floor(oz);
        var key = (cx, cy, cz);
        ulong[][] masks = MasksRound(store, cx, cy, cz);
        if (System.Array.TrueForAll(masks, m => m == null)) return false;
        if (zone.OreLeft.TryGetValue(key, out var seen) && (!seen.Left || Same(seen.Masks, masks))) return !seen.Left;
        bool left = false;
        foreach (Int3 off in Outward)
        {
            var cell = new Int3(cx + off.X, cy + off.Y, cz + off.Z);
            if (left = zone.Grounds.Material(cell) == CellMaterial.Ore && zone.Planet.Source.OreKindAt(cell) == kind) break;
        }
        zone.OreLeft[key] = (masks, left);
        return !left;
    }

    /// <summary>The cells an ore body may fill, from its middle out.</summary>
    static readonly Int3[] Outward = (from y in Enumerable.Range(-BodyReach, 2 * BodyReach + 1)
                                      from z in Enumerable.Range(-BodyReach, 2 * BodyReach + 1)
                                      from x in Enumerable.Range(-BodyReach, 2 * BodyReach + 1)
                                      orderby x * x + y * y + z * z
                                      select new Int3(x, y, z)).ToArray();

    /// <summary>The dug-cell masks of the chunks an ore body lies in: a chunk's mask is a new one whenever a cell in it is dug (copied on write), so the same masks mean the same ore.</summary>
    static ulong[][] MasksRound(ChunkStore store, int cx, int cy, int cz)
    {
        int x0 = (cx - BodyReach) >> ChunkStore.Shift, x1 = (cx + BodyReach) >> ChunkStore.Shift;
        int y0 = (cy - BodyReach) >> ChunkStore.Shift, y1 = (cy + BodyReach) >> ChunkStore.Shift;
        int z0 = (cz - BodyReach) >> ChunkStore.Shift, z1 = (cz + BodyReach) >> ChunkStore.Shift;
        var masks = new ulong[(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1)][];
        int i = 0;
        for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            masks[i++] = store.RemovedMask(new Int3(x, y, z));
        return masks;
    }

    static bool Same(ulong[][] a, ulong[][] b)
    {
        for (int i = 0; i < a.Length; i++)
            if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }
}
