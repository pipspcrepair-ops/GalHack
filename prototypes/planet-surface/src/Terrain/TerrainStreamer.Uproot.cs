using System;
using System.Collections.Generic;
using Godot;
using TerrainDigging.Terrain;
using static PlanetSurface.Terrain.TileGrid;

namespace PlanetSurface.Terrain;

/// <summary>
/// What grows where a structure stands (T1.7b). One rule, near and far: a plant or a tuft goes when one of the structure's volumes
/// meets it anywhere from the ground it roots in (its topsoil, as wide as its foot) to its top, whether the volume dug any cell
/// there, only clipped it, or stands just clear of it. One beside a block stays, and so does one shorter than the gap under it.
/// </summary>
public partial class TerrainStreamer
{
    /// <summary>The widest a plant's foot is looked for past the column it roots in, m.</summary>
    const int WidestFoot = 4;

    /// <summary>
    /// Takes the ground cover these volumes meet (frame coordinates) for good, on the felled list as a tree is, and gives
    /// back the plants they meet (their ids and roots, in the frame): the world fells those, as it fells any.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] // (compiled once: again in play, it held an edit 8 ms)
    public List<(long Id, Vector3 Root)> Uproot(IEnumerable<StructureVolume> volumes)
    {
        int w = World.Terrain.Width, h = World.Terrain.Height;
        // The volumes by the columns (canonical) they stand over, so each root is tried against its own column's alone.
        var over = new Dictionary<(int, int), List<StructureVolume>>();
        foreach (StructureVolume v in volumes)
            for (int x = Mathf.FloorToInt(v.Min.X); x <= Mathf.FloorToInt(v.Max.X); x++)
            for (int z = Mathf.FloorToInt(v.Min.Z); z <= Mathf.FloorToInt(v.Max.Z); z++)
            {
                var key = (Mod(x, w), Mod(z, h));
                if (!over.TryGetValue(key, out var list)) over[key] = list = new();
                list.Add(v);
            }

        var plants = new List<(long, Vector3)>();
        var chunks = new HashSet<(int, int)>();
        var cells = new HashSet<(int, int)>();
        foreach (var (x, z) in over.Keys)
        {
            cells.Add((x / CoverBuilder.CellSize, z / CoverBuilder.CellSize));
            for (int k = 0; k < 4; k++) chunks.Add((Mod(x + ((k & 1) == 0 ? -WidestFoot : WidestFoot), w) / FarBuilder.Size, Mod(z + ((k & 2) == 0 ? -WidestFoot : WidestFoot), h) / FarBuilder.Size));
        }
        foreach (var (fx, fz) in chunks)
            foreach (FloraBatch b in FloraOf(fx, fz))
                for (int i = 0; i < b.Count; i++)
                {
                    float lx = b.Buffer[i * 16 + 3], lz = b.Buffer[i * 16 + 11];
                    long id = FarBuilder.ScatterId(fx, fz, (int)(lx / FarBuilder.ScatterCell), (int)(lz / FarBuilder.ScatterCell));
                    GalHack.Plants.Plant plant = b.Plant >= 0 ? World.Flora.Book.Plants[b.Plant] : null;
                    float scale = b.Buffer[i * 16 + 5], foot = MathF.Max(plant?.FootRadius ?? 0f, FarBuilder.FootRadius(b.Kind)) * scale;
                    float tall = (plant?.Height ?? (FarBuilder.KindSize.TryGetValue(b.Kind, out var kind) ? kind.Height : 0f)) * scale;
                    if (Takes(over, fx * (double)FarBuilder.Size + lx, fz * (double)FarBuilder.Size + lz, foot, tall) is { } root && !World.Felled.Contains(id)) plants.Add((id, root));
                }
        if (!World.Flora.Book.Barren)
            foreach (var (cx, cz) in cells)
            {
                void Take(float lx, float lz, float tall)
                {
                    if (Takes(over, cx * (double)CoverBuilder.CellSize + lx, cz * (double)CoverBuilder.CellSize + lz, 0f, tall) != null) World.Felled.Add(CoverBuilder.Id(cx, cz, lx, lz));
                }
                foreach (var (lx, lz) in CoverBuilder.Roots(World.Palette, cx, cz)) Take(lx, lz, 0f);
                // What stands there now, to its top: laid out already, else laid out to be read.
                bool laid = _coverCells.TryGetValue((cx, cz), out CoverCell cell);
                if (!laid) cell = CoverBuilder.Build(cx, cz, World.Source, World.Palette, _dug);
                foreach (var (plant, buffer, count) in cell.Plants)
                    for (int i = 0; i < count; i++) Take(buffer[i * 16 + 3], buffer[i * 16 + 11], World.Flora.Book.Plants[plant].Height * buffer[i * 16 + 5]);
                if (!laid) continue;
                Strip(cell);
                _coverDirty = true;
                _coverLast = 0; // drawn without them on the next frame
            }
        return plants;
    }

    /// <summary>A far chunk's plants as its finest level lays them out: known to the ticks already, else built now.</summary>
    List<FloraBatch> FloraOf(int fx, int fz)
    {
        if (_known.TryGetValue((fx, fz), out FarJob known)) return known.Flora;
        Lod0 lod0 = Lod0Of(fx, fz);
        if (!lod0.Task.IsCompleted && !lod0.Work.Run()) lod0.Task.Wait();
        return lod0.Job.Flora;
    }

    /// <summary>Where a plant rooted at a column's point (canonical), its foot this wide and this tall, stands in the frame if one of the volumes over it meets it or the ground it roots in; null if none does.</summary>
    Vector3? Takes(Dictionary<(int, int), List<StructureVolume>> over, double x, double z, float foot, float tall)
    {
        int w = World.Terrain.Width, h = World.Terrain.Height;
        float ground = float.NaN;
        for (int cx = (int)Math.Floor(x - foot); cx <= (int)Math.Floor(x + foot); cx++)
        for (int cz = (int)Math.Floor(z - foot); cz <= (int)Math.Floor(z + foot); cz++)
        {
            if (!over.TryGetValue((Mod(cx, w), Mod(cz, h)), out var volumes)) continue;
            if (float.IsNaN(ground)) ground = World.Source.SurfaceHeight(x, z);
            foreach (StructureVolume v in volumes)
            {
                // Its copy of the point: the one nearest the volume, across a seam or not.
                var at = new System.Numerics.Vector3((float)NearestCopy(x, 0, v.Center.X, w), ground, (float)NearestCopy(z, 0, v.Center.Z, h));
                if (Takes(v, at, foot, tall)) return new Vector3(at.X, at.Y, at.Z);
            }
        }
        return null;
    }

    /// <summary>Whether a volume meets the line from the topsoil under a point of the ground's surface up to this far over it, within a foot's width of it.</summary>
    static bool Takes(in StructureVolume v, System.Numerics.Vector3 surface, float foot, float tall)
    {
        System.Numerics.Vector3 from = v.Local(surface), down = -new System.Numerics.Vector3(v.AxisX.Y, v.AxisY.Y, v.AxisZ.Y), half = v.Half + new System.Numerics.Vector3(foot, 0f, foot);
        float t0 = -tall, t1 = Topsoil;
        for (int k = 0; k < 3; k++)
        {
            if (MathF.Abs(down[k]) < 1e-6f)
            {
                if (MathF.Abs(from[k]) > half[k]) return false;
                continue;
            }
            float a = (-half[k] - from[k]) / down[k], b = (half[k] - from[k]) / down[k];
            t0 = MathF.Max(t0, MathF.Min(a, b));
            t1 = MathF.Min(t1, MathF.Max(a, b));
        }
        if (t1 - t0 <= 0.001f) return false; // clear of it, or only touching it
        System.Numerics.Vector3 p = from + down * ((t0 + t1) * 0.5f);
        float dx = MathF.Max(0f, MathF.Abs(p.X) - v.Half.X), dz = MathF.Max(0f, MathF.Abs(p.Z) - v.Half.Z);
        return dx * dx + dz * dz <= foot * foot;
    }
}
