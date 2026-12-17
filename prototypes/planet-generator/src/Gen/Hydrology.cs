using System;
using System.Collections.Generic;

namespace Planets.Gen;

/// <summary>
/// Rivers from high ground to the sea.
///
/// Priority-flood (Barnes et al. 2014) grows inward from the coast in order of height, filling
/// every pit to its spill point plus a tiny gradient, so each land cell has a strictly lower
/// neighbour and water can always reach the sea. Flow then follows the steepest descent on that
/// filled surface; catchments accumulate downstream, and cells draining enough area become rivers.
/// River surfaces never climb downstream: where a river crosses a pit's rim it cuts a gorge.
/// Neighbours wrap on both axes (the map is a torus), so rivers flow across either seam.
/// </summary>
static class Hydrology
{
    const float PitDepth = 0.1f; // filled deeper than this a cell lies in a pit
    const int Shared = 3;        // cells a side river runs on in the bed of the one it has joined, so it slants in rather than butting on to it
    static readonly int[] DI = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] DJ = { 0, 0, 1, -1, 1, -1, 1, -1 };
    static readonly float[] Step = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

    /// <summary>What the rivers' making knows of every cell, rivers or not, for its wetness (<see cref="Wetness"/>).</summary>
    /// <param name="Catchment">the land draining through it, km² by its rain</param>
    /// <param name="Waterline">the level of the first water down its stream, m over the sea</param>
    /// <param name="Hollow">how deep it lies under the rim its water must rise to, m: a pit the land drains into (none where a river runs through the pit, which its gorge drains)</param>
    public readonly record struct Drainage(float[] Catchment, float[] Waterline, float[] Hollow);

    /// <param name="rough">the small rises and dips of its ground that a cell is too broad to show, m: what water finds its way by where the land lies near flat</param>
    public static Drainage Run(WorldMap map, float[] rain, float[] rough, float[] riverArea = null)
    {
        int w = map.Width, h = map.Height, n = map.Count;
        float[] elevation = map.Elevation;

        // Priority-flood from every sea cell that touches land.
        var filled = new float[n];
        var queued = new bool[n];
        var order = new int[n];   // land cells in the order they were reached: always downstream first
        var rank = new int[n];    // and each one's place in it, 0 for the sea
        int reached = 0;
        var queue = new PriorityQueue<int, (float Level, float Rough)>();
        for (int k = 0; k < n; k++)
        {
            map.Downstream[k] = -1;
            if (!map.Has(k, CellFlags.Water)) continue;
            filled[k] = elevation[k];
            queued[k] = true;
            if (TouchesLand(map, k)) queue.Enqueue(k, (elevation[k], 0f));
        }
        while (queue.TryDequeue(out int c, out var at))
        {
            if (!map.Has(c, CellFlags.Water)) { order[reached++] = c; rank[c] = reached; }
            int ci = c % w, cj = c / w;
            for (int d = 0; d < 8; d++)
            {
                int nb = map.Index(ci + DI[d], cj + DJ[d]);
                if (queued[nb]) continue;
                queued[nb] = true;
                filled[nb] = Math.Max(elevation[nb], at.Level);
                queue.Enqueue(nb, (filled[nb], rough[nb]));
            }
        }

        // Each cell runs to the steepest way down its filled surface, its small dips counted, of those the sea reached before it: never
        // uphill, never round in a ring. Over a flat or a pit, where the surface says nothing, the dips alone lead, so water wanders as
        // it does on real ground; by the surface alone it ran ruler-straight along the map's axes (owner, 15 and 18 Dec). Two streams
        // never cross: a step on the diagonal isn't taken over another. Then catchment area summed downstream.
        float cellKm2 = map.CellSize * map.CellSize * 1e-6f;
        var catchment = new float[n];
        for (int r = 0; r < reached; r++)
        {
            int c = order[r];
            int ci = c % w, cj = c / w;
            float best = float.NegativeInfinity;
            for (int d = 0; d < 8; d++)
            {
                int nb = map.Index(ci + DI[d], cj + DJ[d]);
                if (!queued[nb] || rank[nb] >= rank[c]) continue;
                if (d >= 4)
                {
                    int a = map.Index(ci + DI[d], cj), b = map.Index(ci, cj + DJ[d]);
                    if (map.Downstream[a] == b || map.Downstream[b] == a) continue;
                }
                float drop = (filled[c] - filled[nb] + rough[c] - rough[nb]) / Step[d];
                if (drop > best)
                {
                    best = drop;
                    map.Downstream[c] = nb;
                }
            }
            catchment[c] = rain[c] * cellKm2;
        }
        for (int r = reached - 1; r >= 0; r--)
        {
            int c = order[r], down = map.Downstream[c];
            if (down >= 0) catchment[down] += catchment[c];
        }

        // River cells and their surface levels, which only ever fall downstream.
        for (int r = 0; r < reached; r++)
        {
            int c = order[r];
            if (catchment[c] < (riverArea != null ? riverArea[c] : Liquids.RiverArea)) continue;
            map.RiverFlow[c] = catchment[c];
            map.RiverLevel[c] = Math.Max(0.3f, elevation[c]);
            map.Flags[c] |= CellFlags.River;
        }
        for (int r = reached - 1; r >= 0; r--)
        {
            int c = order[r], down = map.Downstream[c];
            if (down >= 0 && map.Has(c, CellFlags.River) && map.Has(down, CellFlags.River))
                map.RiverLevel[down] = Math.Min(map.RiverLevel[down], map.RiverLevel[c]);
        }
        // The first water down each cell's stream (downstream cells come first), and the pits, as the land lies before the channels are cut.
        float[] waterline = new float[n], hollow = new float[n];
        var drained = new bool[n];
        for (int r = 0; r < reached; r++)
        {
            int c = order[r], down = map.Downstream[c];
            waterline[c] = map.Has(c, CellFlags.River) ? map.RiverLevel[c] : down >= 0 ? waterline[down] : elevation[c];
            hollow[c] = filled[c] - elevation[c];
            drained[c] = hollow[c] > PitDepth && (map.Has(c, CellFlags.River) || down >= 0 && drained[down]);
        }
        for (int k = 0; k < n; k++) if (drained[k]) hollow[k] = 0f;
        for (int k = 0; k < n; k++)
        {
            map.SeaDepth[k] = -elevation[k];
            if (map.Has(k, CellFlags.River)) elevation[k] = Math.Min(elevation[k], map.RiverLevel[k] - 1f);
        }

        MarkBanks(map);
        TraceRivers(map);
        return new(catchment, waterline, hollow);
    }

    public static float RiverWidth(WorldMap map, float flow) =>
        Math.Clamp(3f + 4.5f * MathF.Sqrt(flow / Liquids.RiverArea), 4f, 40f);

    static bool TouchesLand(WorldMap map, int k)
    {
        int i = k % map.Width, j = k / map.Width;
        for (int d = 0; d < 8; d++)
            if (!map.Has(map.Index(i + DI[d], j + DJ[d]), CellFlags.Water)) return true;
        return false;
    }

    /// <summary>A body of water under this is a lake, km², the same on every world size: about a kilometre across, too short a reach of open water for the waves that make a beach.</summary>
    const float LakeKm2 = 1f;

    /// <summary>Tells the lakes from the sea: each body of water joined across its cells' sides (both axes wrap), by its area.</summary>
    static void MarkLakes(WorldMap map)
    {
        int w = map.Width, most = (int)(LakeKm2 * 1e6f / (map.CellSize * map.CellSize));
        var seen = new bool[map.Count];
        var body = new List<int>();
        for (int k = 0; k < map.Count; k++)
        {
            if (seen[k] || !map.Has(k, CellFlags.Water)) continue;
            body.Clear();
            body.Add(k);
            seen[k] = true;
            for (int at = 0; at < body.Count; at++)
                for (int d = 0; d < 4; d++)
                {
                    int nb = map.Index(body[at] % w + DI[d], body[at] / w + DJ[d]);
                    if (seen[nb] || !map.Has(nb, CellFlags.Water)) continue;
                    seen[nb] = true;
                    body.Add(nb);
                }
            if (body.Count < most)
                foreach (int c in body) map.Flags[c] |= CellFlags.Lake;
        }
    }

    /// <summary>Riparian land along every river (wider rivers get wider banks) and round every lake, and the sea's coastline.</summary>
    static void MarkBanks(WorldMap map)
    {
        MarkLakes(map);
        int w = map.Width, h = map.Height;
        for (int k = 0; k < map.Count; k++)
        {
            int i = k % w, j = k / w;
            if (map.Has(k, CellFlags.River))
            {
                int reach = RiverWidth(map, map.RiverFlow[k]) > 16f ? 2 : 1;
                for (int dj = -reach; dj <= reach; dj++)
                for (int di = -reach; di <= reach; di++)
                {
                    int nb = map.Index(i + di, j + dj);
                    if (map.Flags[nb] == 0) map.Flags[nb] = CellFlags.Riparian;
                }
            }
            else if (map.Flags[k] == 0)
            {
                for (int d = 0; d < 4; d++)
                {
                    int nb = map.Index(i + DI[d], j + DJ[d]);
                    if (map.Has(nb, CellFlags.Water))
                    {
                        map.Flags[k] |= map.Has(nb, CellFlags.Lake) ? CellFlags.Riparian : CellFlags.Coast;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Turns river cells into polylines: one per source, running until it reaches the sea or
    /// has joined a river already traced and run on in its bed a little. Two rounds of Chaikin smoothing take the grid's stair steps out.
    /// </summary>
    static void TraceRivers(WorldMap map)
    {
        int w = map.Width, n = map.Count;
        var fed = new bool[n];
        for (int k = 0; k < n; k++)
        {
            int down = map.Downstream[k];
            if (map.Has(k, CellFlags.River) && down >= 0) fed[down] = true;
        }

        var visited = new bool[n];
        for (int source = 0; source < n; source++)
        {
            if (!map.Has(source, CellFlags.River) || fed[source]) continue;
            var river = new River();
            int c = source;
            double x = map.CellX(c % w), y = map.CellY(c / w);
            visited[c] = true;
            Add(map, river, c, x, y);
            int shared = 0;
            while (shared < Shared)
            {
                int down = map.Downstream[c];
                if (down < 0) break;
                // Step in unwrapped coordinates, so a river crossing a seam stays one line.
                x += Wrapped(down % w - c % w, w) * map.CellSize;
                y += Wrapped(down / w - c / w, map.Height) * map.CellSize;
                if (map.Has(down, CellFlags.Water))
                {
                    river.X.Add((float)x);
                    river.Y.Add((float)y);
                    river.Level.Add(0f);
                    river.Width.Add(RiverWidth(map, map.RiverFlow[c]) * 1.3f);
                    break;
                }
                Add(map, river, down, x, y);
                if (visited[down]) shared++;
                visited[down] = true;
                c = down;
            }
            if (river.Count >= 2) map.Rivers.Add(Smooth(Smooth(river)));
        }
    }

    /// <summary>A step of one cell either way across a seam, as -1, 0 or 1.</summary>
    static int Wrapped(int d, int span) => d > span / 2 ? d - span : d < -span / 2 ? d + span : d;

    static void Add(WorldMap map, River river, int cell, double x, double y)
    {
        river.X.Add((float)x);
        river.Y.Add((float)y);
        river.Level.Add(map.RiverLevel[cell]);
        river.Width.Add(RiverWidth(map, map.RiverFlow[cell]));
    }

    static River Smooth(River r)
    {
        var s = new River();
        void Put(int a, int b, float t)
        {
            s.X.Add(Mathx.Lerp(r.X[a], r.X[b], t));
            s.Y.Add(Mathx.Lerp(r.Y[a], r.Y[b], t));
            s.Level.Add(Mathx.Lerp(r.Level[a], r.Level[b], t));
            s.Width.Add(Mathx.Lerp(r.Width[a], r.Width[b], t));
        }
        Put(0, 0, 0f);
        for (int k = 0; k + 1 < r.Count; k++)
        {
            Put(k, k + 1, 0.25f);
            Put(k, k + 1, 0.75f);
        }
        Put(r.Count - 1, r.Count - 1, 0f);
        return s;
    }
}
