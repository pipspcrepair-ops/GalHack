using System;
using System.Collections.Generic;
using Godot;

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

    /// <summary>Which of its structures a cell's block is of (<see cref="SkyLight"/> numbers them, the biggest first), 0 for none: the ground's, or a place's. An empty metre has one where the ground was cut for a block's edge.</summary>
    public readonly byte[] Owner = new byte[Count];

    /// <summary>
    /// The light in each structure standing in it, on the structure's own grid (<see cref="StructureSky"/>), and the way from this
    /// field's cells into its metres: the smallest last, which is the one asked where one stands inside another.
    /// </summary>
    public readonly List<(Slice.Vessels.Vessel Of, StructureSky Sky, Transform3D To)> Insides = new();

    /// <summary>0 (no sky reaches here) to 255 (open sky), layered by height: the most daylight passing through a cell any way (<see cref="DayFlood.Most"/>).</summary>
    public readonly byte[] Open = new byte[Count];

    /// <summary>What the shaders get, four bytes a cell, layered by height (one layer a texture slice): how lit it is and from which way (<see cref="DayFlood.Shown"/>).</summary>
    public readonly byte[] Shown = new byte[Count * 4];
    /// <summary>And with it, a byte a cell in the same layers: 255 a cell of air, 0 a solid one, which the shaders leave out as they blend.</summary>
    public readonly byte[] Air = new byte[Count];

    /// <summary>1 where the column over a cell is open to the sky.</summary>
    readonly byte[] _sky = new byte[Count];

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
        Array.Clear(Owner);
        Insides.Clear();
    }

    /// <summary>
    /// How lit the sky leaves a surface at <paramref name="p"/> facing <paramref name="n"/>, 0 to 1: the shaders' own sum for a spot well
    /// inside the field (<see cref="SkyLit"/>, sky_open), worked here for whoever has no picture to read it from.
    /// </summary>
    public float Facing(Godot.Vector3 p, Godot.Vector3 n)
    {
        float open = Beside(p, n);
        return open * open;
    }

    /// <summary>By the air on its own side: a metre out, or nearer it as far as that is in a wall (<see cref="SkyLit"/>, sky_beside).</summary>
    float Beside(Godot.Vector3 p, Godot.Vector3 n)
    {
        var (light, air) = Says(p + n, n);
        if (air > 0.98f) return By(light, air);
        var (here, hereAir) = Says(p, n);
        float near = By(here, hereAir);
        if (hereAir < 0.06f)
        {
            var (half, halfAir) = Says(p + n * 0.5f, n);
            float past = Mathf.Lerp(By(light + half + here, air + halfAir + hereAir), By(half, halfAir), Mathf.SmoothStep(0.02f, 0.06f, halfAir));
            near = Mathf.Lerp(past, near, Mathf.SmoothStep(0.02f, 0.06f, hereAir));
        }
        return Mathf.Lerp(near, By(light, air), Mathf.SmoothStep(0.5f, 0.98f, air));
    }

    static float By(float light, float air) => air > 0.02f ? Math.Clamp(light / air, 0f, 1f) : 0f;

    /// <summary>What <see cref="Shown"/> holds where light comes no way more than another, a wall's cell too: 128 of 255. Taken for a half, a wall beside next to no air would shine.</summary>
    const float NoWay = 128f / 255f;

    /// <summary>What its cells of air say at a spot of a surface facing <paramref name="n"/>, and how much of what is blended there is air (sky_says).</summary>
    public (float Light, float Air) Says(Godot.Vector3 at, Godot.Vector3 n)
    {
        Godot.Vector3 q = at - new Godot.Vector3(MinX + 0.5f, MinY + 0.5f, MinZ + 0.5f);
        int x0 = (int)MathF.Floor(q.X), y0 = (int)MathF.Floor(q.Y), z0 = (int)MathF.Floor(q.Z);
        float light = 0f, air = 0f;
        for (int k = 0; k < 8; k++)
        {
            int x = x0 + (k & 1), y = y0 + (k >> 1 & 1), z = z0 + (k >> 2);
            if (x < 0 || y < 0 || z < 0 || x >= SizeX || y >= SizeY || z >= SizeZ) return (1f, 1f);
            float part = (1f - MathF.Abs(q.X - x)) * (1f - MathF.Abs(q.Y - y)) * (1f - MathF.Abs(q.Z - z));
            int c = (y * SizeZ + z) * SizeX + x, b = c * 4;
            if (Solid[c] == 0) air += part;
            light += part * (Shown[b] / 255f + (Shown[b + 1] / 255f - NoWay) * n.X + (Shown[b + 2] / 255f - NoWay) * n.Y + (Shown[b + 3] / 255f - NoWay) * n.Z);
        }
        return (light, air);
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
        day.Run(SizeX, SizeY, SizeZ, 1f, Solid, _sky);
        day.All(Open, Shown);
        for (int c = 0; c < Air.Length; c++) Air[c] = (byte)(Solid[c] == 0 ? 255 : 0); // (here on the worker, not as it is shown)
    }

    /// <summary>Whether a cell's column is open to the sky (after <see cref="Flood"/>).</summary>
    public bool IsSky(int i) => _sky[i] != 0;

    /// <summary>
    /// 0 to 1 at a point in the world: in a structure by its own grid's light, as its blocks are drawn, so a room is as lit whichever way
    /// it stands on the metres; else as <see cref="At"/>. Null outside the grid.
    /// </summary>
    public float? OpenAt(Vector3 p)
    {
        var from = new Vector3(p.X - MinX, p.Y - MinY, p.Z - MinZ);
        for (int i = Insides.Count - 1; i >= 0; i--)
            if (Insides[i].Sky.OpenAt(Insides[i].To * from) is { } open) return open;
        return At(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z));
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

    /// <summary>Whether something that stops light is at a point in the world: the ground or a place, or a block of a structure standing in it, by that one's own grid.</summary>
    public bool Stops(Vector3 p)
    {
        int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y), z = Mathf.FloorToInt(p.Z);
        if (!Holds(x, y, z)) return false;
        int i = Index(x - MinX, y - MinY, z - MinZ);
        if (Solid[i] != 0 && Owner[i] == 0) return true;
        var from = new Vector3(p.X - MinX, p.Y - MinY, p.Z - MinZ);
        foreach (var (_, sky, to) in Insides) if (sky.Stops(to * from)) return true;
        return false;
    }
}
