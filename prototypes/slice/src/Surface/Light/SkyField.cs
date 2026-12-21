using System;

namespace Slice.Surface;

/// <summary>
/// How much open sky reaches each metre of air around the eye, and from which way. Every air cell with nothing above it is
/// fully open; from those daylight is carried in through doors, windows, breaches and cave mouths in the directions it
/// travels, and cast back off what it meets (<see cref="DayFlood"/>), so a surface is lit by what comes at it and a
/// sealed room stays at exactly zero, at any hour.
/// It says nothing about time of day: the sky's own colour and strength are multiplied in later.
/// </summary>
public sealed class SkyField
{
    public const int SizeX = 128, SizeY = 64, SizeZ = 128;
    public const int Count = SizeX * SizeY * SizeZ;

    public int MinX, MinY, MinZ;

    /// <summary>1 where light can't pass.</summary>
    public readonly byte[] Solid = new byte[Count];

    /// <summary>0 (no sky reaches here) to 255 (open sky), layered by height: the most daylight passing through a cell any way (<see cref="DayFlood.Most"/>).</summary>
    public readonly byte[] Open = new byte[Count];

    /// <summary>What the shaders get, four bytes a cell, layered by height (one layer a texture slice): how lit it is and from which way (<see cref="DayFlood.Shown"/>).</summary>
    public readonly byte[] Shown = new byte[Count * 4];

    /// <summary>1 where the column over a cell is open to the sky.</summary>
    readonly byte[] _sky = new byte[Count];
    readonly TempOldFlood _old = new();

    /// <summary>Columns under something taller than the grid reaches: a mountain, a tower's upper floors.</summary>
    public readonly bool[] Roofed = new bool[SizeX * SizeZ];

    public static int Index(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool Holds(int x, int y, int z) =>
        (uint)(x - MinX) < SizeX && (uint)(y - MinY) < SizeY && (uint)(z - MinZ) < SizeZ;

    /// <summary>Starts over for a grid with its low corner here.</summary>
    public void Clear(int minX, int minY, int minZ)
    {
        (MinX, MinY, MinZ) = (minX, minY, minZ);
        Array.Clear(Solid);
        Array.Clear(Roofed);
    }

    /// <summary>Fills <see cref="Open"/> and <see cref="Shown"/> from <see cref="Solid"/> and <see cref="Roofed"/>, with <paramref name="day"/>'s buffers.</summary>
    public void Flood(DayFlood day)
    {
        Array.Clear(_sky);
        for (int z = 0; z < SizeZ; z++)
        for (int x = 0; x < SizeX; x++)
        {
            if (Roofed[z * SizeX + x]) continue;
            for (int y = SizeY - 1; y >= 0; y--)
            {
                int i = Index(x, y, z);
                if (Solid[i] != 0) break;
                _sky[i] = 1;
            }
        }
        // TEMP timing
        double[] ms = new double[4];
        for (int go = 0; go < 2; go++)
        {
            long t = System.Diagnostics.Stopwatch.GetTimestamp(); double Lap() { long n = System.Diagnostics.Stopwatch.GetTimestamp(); double m = (n - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; t = n; return m; }
            _old.Run(SizeX, SizeY, SizeZ, 1f, Solid, _sky); ms[0] = Lap();
            _old.All(Open, Shown); ms[1] = Lap();
            day.Run(SizeX, SizeY, SizeZ, 1f, Solid, _sky); ms[2] = Lap();
            day.All(Open, Shown); ms[3] = Lap();
        }
        Godot.GD.Print($"TEMP flood: old {ms[0]:F1}+{ms[1]:F1} ms {_old.Reached} cells, new {ms[2]:F1}+{ms[3]:F1} ms {day.Reached} cells");
    }

    /// <summary>0 to 1 at a cell, the best of its neighbours if it is itself solid. Null outside the grid.</summary>
    public float? At(int x, int y, int z)
    {
        if (!Holds(x, y, z)) return null;
        int i = Index(x - MinX, y - MinY, z - MinZ);
        if (Solid[i] == 0) return Open[i] / 255f;
        int best = 0;
        for (int d = 0; d < 6; d++)
        {
            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0), nz = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
            if (Holds(nx, ny, nz)) best = Math.Max(best, Open[Index(nx - MinX, ny - MinY, nz - MinZ)]);
        }
        return best / 255f;
    }

    public bool IsSolid(int x, int y, int z) => Holds(x, y, z) && Solid[Index(x - MinX, y - MinY, z - MinZ)] != 0;
}
