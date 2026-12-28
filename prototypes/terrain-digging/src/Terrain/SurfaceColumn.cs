using System;
using System.Numerics;

namespace TerrainDigging.Terrain;

/// <summary>
/// The height of the ground's faces over one column, from its cells alone: the same triangles <see cref="SurfaceNetsMesher"/> draws there and its collision is made of (their corners and the
/// way each quad is split are the mesher's own), whether or not the chunk is meshed. The density's zero, asked at the column itself, lies up to 15 cm off them on steep broken ground.
/// </summary>
public static class SurfaceColumn
{
    // Four cells by four round the column: a face over it is made of cubes no further off than the ones beside its own.
    const int Wide = 4, Layer = Wide * Wide;

    /// <summary>
    /// The highest face over a column, looked for down from a height to another; from inside the ground, or beside a wall of it, from over that, up to <paramref name="climb"/> m higher. Null with none.
    /// Main thread only, as the store is.
    /// </summary>
    public static float? Highest(ChunkStore store, float x, float z, float from, int floor, int climb)
    {
        int x0 = (int)MathF.Floor(x - 0.5f) - 1, z0 = (int)MathF.Floor(z - 0.5f) - 1, y = (int)MathF.Floor(from - 0.5f);
        var cells = new Cells(store, x0, z0);
        // Three layers of cells at a time: the level looked at, the one under it and the one over it.
        Span<float> d = stackalloc float[3 * Layer];
        Span<float> under = d[..Layer], here = d.Slice(Layer, Layer), over = d[(2 * Layer)..];
        int solidOver = cells.Read(y + 1, over);
        for (int up = 0; solidOver > 0 && up < climb; up++) solidOver = cells.Read(++y + 1, over);
        int solidHere = cells.Read(y, here);
        // In the samples' own frame: the column's cube is (1, 1).
        float u = x - 0.5f - x0, w = z - 0.5f - z0;
        float? top = null;
        // (A level's faces reach up to the next one.)
        for (; top is { } found ? found < y + 1 : y > floor; y--)
        {
            int solidUnder = cells.Read(y - 1, under);
            if (solidHere + solidOver is > 0 and < 2 * Layer)
            {
                // The edges up from this level at the column's cube's four corners, and those along x and z on its sides: every quad that can lie over the column.
                float? level = null;
                for (int c = 0; c < 4; c++)
                {
                    int cx = 1 + (c & 1), cz = 1 + (c >> 1);
                    if (Solid(d, cx, 1, cz) != Solid(d, cx, 2, cz)) Quad(d, u, w, ref level, (cx - 1, 1, cz - 1), (cx - 1, 1, cz), (cx, 1, cz), (cx, 1, cz - 1));
                    if (c >= 2) continue;
                    int side = 1 + c;
                    if (Solid(d, 1, 1, side) != Solid(d, 2, 1, side)) Quad(d, u, w, ref level, (1, 0, side - 1), (1, 1, side - 1), (1, 1, side), (1, 0, side));
                    if (Solid(d, side, 1, 1) != Solid(d, side, 1, 2)) Quad(d, u, w, ref level, (side - 1, 0, 1), (side, 0, 1), (side, 1, 1), (side - 1, 1, 1));
                }
                if (level + (y - 1) is { } face && !(top >= face)) top = face;
            }
            here.CopyTo(over);
            under.CopyTo(here);
            (solidOver, solidHere) = (solidHere, solidUnder);
        }
        return top + 0.5f;
    }

    static bool Solid(ReadOnlySpan<float> d, int x, int y, int z) => d[x + Wide * (z + Wide * y)] > 0f;

    static Vector3 Corner(ReadOnlySpan<float> d, (int X, int Y, int Z) cube)
    {
        Span<float> of = stackalloc float[8];
        int at = cube.X + Wide * (cube.Z + Wide * cube.Y);
        for (int c = 0; c < 8; c++) of[c] = d[at + (c & 1) + (c >> 1 & 1) * Layer + (c >> 2) * Wide];
        return new Vector3(cube.X, cube.Y, cube.Z) + SurfaceNetsMesher.Crossing(of);
    }

    static void Quad(ReadOnlySpan<float> d, float x, float z, ref float? top, (int, int, int) a, (int, int, int) b, (int, int, int) c, (int, int, int) e)
    {
        Vector3 v00 = Corner(d, a), v10 = Corner(d, b), v11 = Corner(d, c), v01 = Corner(d, e);
        if (SurfaceNetsMesher.SplitsAcross(v00, v10, v11, v01))
        {
            Face(v00, v10, v11, x, z, ref top);
            Face(v00, v11, v01, x, z, ref top);
        }
        else
        {
            Face(v00, v10, v01, x, z, ref top);
            Face(v10, v11, v01, x, z, ref top);
        }
    }

    static void Face(Vector3 a, Vector3 b, Vector3 c, float x, float z, ref float? top)
    {
        float by = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
        if (MathF.Abs(by) < 1e-9f) return; // on edge: no height of its own
        float s = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / by, t = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / by;
        const float Edge = -1e-4f; // (a column on two faces' shared edge is on one of them)
        if (s < Edge || t < Edge || s + t > 1f - Edge) return;
        float y = s * a.Y + t * b.Y + (1f - s - t) * c.Y;
        if (!(top >= y)) top = y;
    }

    /// <summary>The cells round a column, a level at a time, as they are drawn: the chunks they lie in, four at most to a level, are looked up once for all of its levels in them.</summary>
    ref struct Cells(ChunkStore store, int x0, int z0)
    {
        Quarter _a, _b, _c, _e;
        int _level = int.MinValue;

        struct Quarter
        {
            public BaseChunk Chunk;
            public ulong[] Dug;
        }

        /// <summary>One level's densities, x first; returns how many of them are in the ground.</summary>
        public int Read(int y, scoped Span<float> into)
        {
            if (y >> ChunkStore.Shift != _level)
            {
                _level = y >> ChunkStore.Shift;
                int cx = x0 >> ChunkStore.Shift, cz = z0 >> ChunkStore.Shift;
                bool wide = (x0 + Wide - 1) >> ChunkStore.Shift != cx, deep = (z0 + Wide - 1) >> ChunkStore.Shift != cz;
                _a = At(cx, cz);
                if (wide) _b = At(cx + 1, cz);
                if (deep) _c = At(cx, cz + 1);
                if (wide && deep) _e = At(cx + 1, cz + 1);
            }
            int solid = 0;
            for (int i = 0; i < Layer; i++)
            {
                var cell = new Int3(x0 + (i & (Wide - 1)), y, z0 + i / Wide);
                bool east = cell.X >> ChunkStore.Shift != x0 >> ChunkStore.Shift, south = cell.Z >> ChunkStore.Shift != z0 >> ChunkStore.Shift;
                ref readonly Quarter q = ref east ? ref south ? ref _e : ref _b : ref south ? ref _c : ref _a;
                int at = ChunkStore.LocalIndex(cell);
                float density = q.Dug != null && (q.Dug[at >> 6] & (1ul << (at & 63))) != 0 && !store.DrawnAsIs(cell) ? -ChunkStore.DensityLimit : q.Chunk.DensityAt(at);
                into[i] = density;
                if (density > 0f) solid++;
            }
            return solid;
        }

        Quarter At(int cx, int cz)
        {
            var chunk = new Int3(cx, _level, cz);
            return new Quarter { Chunk = store.Base.Get(chunk), Dug = store.RemovedMask(chunk) };
        }
    }
}
