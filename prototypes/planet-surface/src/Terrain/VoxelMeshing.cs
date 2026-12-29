using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using TerrainDigging.Terrain;
using NVector3 = System.Numerics.Vector3;

namespace PlanetSurface.Terrain;

/// <summary>One voxel chunk's mesh, built off the main thread from an immutable snapshot.</summary>
public sealed class VoxelJob
{
    public Int3 Key;            // the chunk, in the frame it was captured in
    public int Version;         // bumped by every edit: a stale result is still shown, then replaced
    public PlanetSurface.World.Generation.Stamp Of; // the streamer's world when it began: dropped if that was cleared meanwhile
    public ChunkNeighborhood Hood;
    public Vector3[] Positions, Normals;
    public Color[] Colors;
    public Vector2[] Flags;

    /// <summary>How far the ground rises above each vertex and falls below it nearby (UV2: a cliff's top and foot, for its rock).</summary>
    public Vector2[] Relief;
    public int[] Indices;
    public ulong Hash;
    public double Milliseconds;
    public Exception Error;

    public bool IsEmpty => Positions == null;
}

/// <summary>
/// Builds voxel chunk meshes on worker threads: terrain-digging's Surface Nets (crack-free seams,
/// soft chamfered holes), coloured by the ground palette at canonical map coordinates; and the ground's collision
/// (<see cref="GroundFaces"/>) from the same mesher. Pure functions of the snapshot, so a chunk always builds the same.
/// </summary>
public static class VoxelMeshing
{
    static readonly ThreadLocal<SurfaceNetsMesher> Meshers = new(() => new SurfaceNetsMesher());
    static readonly ulong[][] NoEdits = new ulong[27][];

    /// <summary>A chunk's neighbourhood with nothing dug or built in it, from the kept base chunks (worker-safe: only the generated ground is read).</summary>
    public static ChunkNeighborhood UndugHood(BaseCache ground, Int3 chunk) => new(chunk, ground, NoEdits);

    /// <summary>
    /// One chunk of the ground as the streamer draws it before anything is dug there (what is set on the ground is cut against it), from only
    /// the cells its mesh reads (<see cref="ChunkNeighborhood.Undug"/>): nothing is kept for chunks that may never be streamed.
    /// </summary>
    public static ChunkMesh Undug(ITerrainSource ground, Int3 chunk) => Meshers.Value.Build(ChunkNeighborhood.Undug(chunk, ground));

    /// <summary>A chunk's collision: the triangles its mesh is drawn with (null for an empty chunk), and the mesh's hash.</summary>
    public static Vector3[] GroundFaces(ChunkNeighborhood hood, out ulong hash)
    {
        ChunkMesh mesh = Meshers.Value.Build(hood);
        hash = mesh.ComputeHash();
        return mesh.IsEmpty ? null : Faces(Unsafe.As<Vector3[]>(mesh.Positions), mesh.Indices);
    }

    /// <summary>The colour the undug surface is drawn at a height in a column (<paramref name="fx"/> and <paramref name="fz"/> from its corner), its soil, rock and made ground run together; false below it, where a cell's own material shows.</summary>
    public static bool Undug(PlanetTerrainSource source, GroundPalette palette, PlanetTerrainSource.Column column, float fx, float fz, double x, double z, float y, out Color drawn, out Vector2 flags)
    {
        (drawn, flags) = (default, default);
        if (y <= source.ColumnHeight(column, fx, fz, out _) - 1.2f) return false;
        drawn = palette.Natural(x, z, y, source.SoilCover(x, z, PlanetTerrainSource.BroadSlope2(column, fx, fz)), out flags);
        StampSurface made = source.MadeGround(x, z, out float madeWeight, out float wear, roads: false);
        if (madeWeight > 0f) drawn = palette.Made(drawn, made, madeWeight, wear, x, z);
        return true;
    }

    public static void Build(VoxelJob job, PlanetTerrainSource source, GroundPalette palette, double width, double height)
    {
        try
        {
            long start = Stopwatch.GetTimestamp();
            ChunkMesh mesh = Meshers.Value.Build(job.Hood);
            job.Hash = mesh.ComputeHash();
            if (!mesh.IsEmpty)
            {
                // The mesher's arrays are handed over as they are: System.Numerics and Godot vectors
                // are both three packed floats, so no copy is needed (streaming allocates enough).
                job.Positions = Unsafe.As<Vector3[]>(mesh.Positions);
                job.Normals = Unsafe.As<Vector3[]>(mesh.Normals);
                job.Indices = mesh.Indices;
                job.Colors = new Color[job.Positions.Length];
                job.Flags = new Vector2[job.Positions.Length];
                job.Relief = new Vector2[job.Positions.Length];
                List<Deposit> deposits = null;
                PlanetTerrainSource.Column column = source.ColumnAt(job.Key.X, job.Key.Z);
                float cornerX = job.Key.X * ChunkStore.Size, cornerZ = job.Key.Z * ChunkStore.Size;
                for (int i = 0; i < job.Positions.Length; i++)
                {
                    Vector3 p = job.Positions[i];
                    double x = Wrap(p.X, width), z = Wrap(p.Z, height);
                    var (rise, fall) = PlanetTerrainSource.Relief(column, p.X - cornerX, p.Z - cornerZ, p.Y);
                    job.Relief[i] = new Vector2(rise, fall);
                    CellMaterial m = mesh.Materials[i];
                    if (m is CellMaterial.Soil or CellMaterial.Rock)
                    {
                        // On the undug surface the soil/rock split is a per-cell switch, which would
                        // show as stair-stepped patches along the grid: colour it from the same rule,
                        // continuous. Below the surface (a dug wall or floor) the cell's own material shows.
                        float fx = p.X - cornerX, fz = p.Z - cornerZ;
                        if (Undug(source, palette, column, fx, fz, x, z, p.Y, out job.Colors[i], out job.Flags[i])) continue;
                    }
                    DepositKind ore = DepositKind.Iron;
                    if (m == CellMaterial.Ore) ore = NearestDeposit(palette.Map, x, z, ref deposits);
                    job.Colors[i] = palette.Vertex(m, x, z, p.Y, out job.Flags[i], ore);
                }
            }
            job.Milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        catch (Exception e)
        {
            job.Error = e;
        }
    }

    /// <summary>The squared cross product under which a triangle counts as having no area (a little over Jolt's own limit, 1e-12).</summary>
    const float MinFaceArea = 4e-12f;

    /// <summary>
    /// The triangle soup a collision shape takes, without the slivers of no area surface nets leaves
    /// on a nearly flat cut: Jolt throws those out, and a shape of nothing else fails to build.
    /// </summary>
    public static Vector3[] Faces(Vector3[] positions, int[] indices)
    {
        var faces = new Vector3[indices.Length];
        int kept = 0;
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
            if ((b - a).Cross(c - a).LengthSquared() < MinFaceArea) continue;
            faces[kept++] = a;
            faces[kept++] = b;
            faces[kept++] = c;
        }
        if (kept < faces.Length) Array.Resize(ref faces, kept);
        return faces;
    }

    /// <summary>The deposit an ore vertex belongs to: the nearest one on the map.</summary>
    static DepositKind NearestDeposit(WorldMap map, double x, double z, ref List<Deposit> cache)
    {
        if (cache == null)
        {
            cache = new List<Deposit>();
            foreach (Deposit d in map.Deposits.InRect(x - 24, z - 24, x + 24, z + 24)) cache.Add(d);
        }
        DepositKind kind = DepositKind.Iron;
        double best = double.MaxValue;
        foreach (Deposit d in cache)
        {
            double dx = Mathx.WrapDelta(d.X - x, map.WidthMeters), dz = Mathx.WrapDelta(d.Y - z, map.HeightMeters);
            double d2 = dx * dx + dz * dz;
            if (d2 < best) { best = d2; kind = d.Kind; }
        }
        return kind;
    }

    static double Wrap(double v, double span)
    {
        v %= span;
        return v < 0 ? v + span : v;
    }
}
