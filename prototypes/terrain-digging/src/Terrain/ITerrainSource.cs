using System;
using System.Collections.Generic;

namespace TerrainDigging.Terrain;

/// <summary>
/// The seed-generated base terrain that player edits sit on top of. Everything here must be a
/// pure function of the seed: edits are stored as differences against it, so a source that
/// generated different cells on another machine (or after an update) would put holes in the
/// wrong places. The planet-generator prototype will plug in behind this interface.
/// </summary>
public interface ITerrainSource
{
    int Seed { get; }

    /// <summary>
    /// Names the generator and its version. Saves record it and refuse to load against a
    /// different one, because their edit lists only make sense on the terrain they were dug from.
    /// </summary>
    string GeneratorId { get; }

    /// <summary>Height of the static water plane. Only columns whose natural surface is lower hold water.</summary>
    float WaterLevel { get; }

    /// <summary>Height of the natural (undug) surface at a point.</summary>
    float SurfaceHeight(float x, float z);

    /// <summary>
    /// Fills a chunk's base cells, those <paramref name="cells"/> picks (all of them, or the few a neighbour's mesh reads), each at its
    /// <see cref="ChunkCells.Index"/>. A cell is the same whichever others are generated with it. Density is in ±ChunkStore.DensityLimit,
    /// roughly the distance to the surface in metres, positive inside solid ground, and must be
    /// positive exactly where the material is solid.
    /// The smooth mesh passes through density zero, so density shapes the surface between cells.
    /// </summary>
    void GenerateChunk(Int3 chunk, ChunkCells cells, Span<float> density, Span<CellMaterial> material);

    /// <summary>Generated points of interest. The ground under and around them is anchored.</summary>
    IReadOnlyList<PoiSite> PointsOfInterest { get; }
}

/// <summary>
/// Which of a chunk's cells to generate, local, <see cref="From"/> to <see cref="To"/> (exclusive), and where each goes: cell (x, y, z)
/// at <see cref="Index"/>, Origin + x + RowZ·z + RowY·y.
/// </summary>
public readonly record struct ChunkCells(Int3 From, Int3 To, int Origin, int RowZ, int RowY)
{
    /// <summary>The whole chunk, indexed x + Size·(z + Size·y).</summary>
    public static readonly ChunkCells All = new(new Int3(0, 0, 0), new Int3(ChunkStore.Size, ChunkStore.Size, ChunkStore.Size), 0, ChunkStore.Size, ChunkStore.Size * ChunkStore.Size);

    public int Index(int x, int y, int z) => Origin + x + RowZ * z + RowY * y;
}

/// <summary>A generated point of interest (ruin, wreck, beacon). Footprint covers the structure itself.</summary>
public sealed record PoiSite(string Name, CellBox Footprint);
