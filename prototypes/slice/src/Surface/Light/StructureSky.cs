using System;
using System.Collections.Generic;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Surface;

/// <summary>
/// The same flood as <see cref="SkyField"/>, in a structure's own grid, read by its blocks' shader (<see cref="Light"/>): a
/// vessel moves, and carries its dark inside with it, on the ground or in orbit. Light enters from
/// the box round the structure, from the top and the sides, never from under it: a room whose
/// floor is the ground (walls set straight on the dirt) mustn't fill from below. An open door lets it in, till it starts to shut;
/// where the structure stands in the world's own field, that says how dark it is instead (<see cref="SkyLight"/>).
/// </summary>
public sealed class StructureSky
{
    const int MaxCells = 1 << 23;

    SInt3 _min, _size;
    byte[] _open = Array.Empty<byte>();
    float _cell = 1f;
    Godot.Collections.Array<Image> _layers;

    static int Index(int x, int y, int z, SInt3 size) => (y * size.Z + z) * size.X + x;

    /// <summary>The cells that stop light: its light-stopping blocks, its open doors on their way shut, and the cells its held fields stand in (they cover like a wall). The other open doors' middles go to <paramref name="doorways"/>.</summary>
    static IEnumerable<SInt3> Stopping(CellMap s, List<N.Vector3> doorways = null)
    {
        foreach (var (p, cell) in s.Cells())
            if ((cell & CellMap.StopsLight) != 0) yield return p;
        foreach (var (p, _, anchor) in s.OpenDoors())
            if (s.Shutting.Contains(anchor)) yield return p;
            else doorways?.Add(new N.Vector3(p.X, p.Y, p.Z) * s.CellSize);
        foreach (SInt3 c in s.Held) yield return c;
    }

    /// <summary>The middles of a structure's light-stopping cells, in its own metres; those of its open doors go to <paramref name="doorways"/>.</summary>
    public static N.Vector3[] Stops(CellMap s, List<N.Vector3> doorways = null)
    {
        var list = new List<N.Vector3>(s.Count);
        foreach (SInt3 p in Stopping(s, doorways)) list.Add(new N.Vector3(p.X, p.Y, p.Z) * s.CellSize);
        return list.ToArray();
    }

    /// <summary>The light in a structure as it stood when its map was taken: this one, left as it is (a worker floods while it is read), if nothing of it moved.</summary>
    public StructureSky Flood(CellMap s)
    {
        if (s.Count == 0) return this;
        (SInt3 lo, SInt3 hi) = (s.Min, s.Max);
        var min = new SInt3(lo.X - 1, lo.Y, lo.Z - 1);
        var size = new SInt3(hi.X - lo.X + 3, hi.Y - lo.Y + 2, hi.Z - lo.Z + 3);
        if ((long)size.X * size.Y * size.Z > MaxCells) return this;
        var sky = new StructureSky { _min = min, _size = size, _cell = s.CellSize };
        var open = new byte[size.X * size.Y * size.Z];
        var solid = new bool[open.Length];
        foreach (SInt3 p in Stopping(s)) solid[Index(p.X - min.X, p.Y - min.Y, p.Z - min.Z, size)] = true;
        var queue = new Queue<int>();
        for (int y = 0; y < size.Y; y++)
        for (int z = 0; z < size.Z; z++)
        for (int x = 0; x < size.X; x++)
        {
            if (y != size.Y - 1 && x != 0 && z != 0 && x != size.X - 1 && z != size.Z - 1) continue;
            int i = Index(x, y, z, size);
            open[i] = 255;
            queue.Enqueue(i);
        }
        int step = Math.Max(1, (int)(255f * s.CellSize / SkyField.Reach)), layer = size.X * size.Z;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue(), left = open[i] - step;
            if (left <= 0) continue;
            int x = i % size.X, z = i / size.X % size.Z, y = i / layer;
            if (x > 0) Spread(i - 1, left);
            if (x < size.X - 1) Spread(i + 1, left);
            if (z > 0) Spread(i - size.X, left);
            if (z < size.Z - 1) Spread(i + size.X, left);
            if (y > 0) Spread(i - layer, left);
            if (y < size.Y - 1) Spread(i + layer, left);
        }
        void Spread(int n, int level)
        {
            if (solid[n] || open[n] >= level) return;
            open[n] = (byte)level;
            queue.Enqueue(n);
        }
        if (min == _min && size == _size && open.AsSpan().SequenceEqual(_open)) return this;
        sky._open = open;
        // As the shader reads it: a layer a level up, the first one open (no light is stopped under the structure, so none is missing there).
        // Beside each cell's light, what it was in the one before (past its box, the open sky), to turn from.
        sky._layers = new();
        var level = new byte[layer * 4];
        Array.Fill(level, (byte)255);
        for (int y = -1; y < size.Y; y++)
        {
            for (int i = 0; y >= 0 && i < layer; i++)
            {
                byte now = open[y * layer + i], was = _open.Length == 0 ? now : Was(min.X + i % size.X, min.Y + y, min.Z + i / size.X);
                level[i * 4] = now;
                level[i * 4 + 1] = (byte)(now == 0 ? 0 : 255); // a solid cell says nothing about the air beside it
                level[i * 4 + 2] = was;
                level[i * 4 + 3] = (byte)(was == 0 ? 0 : 255);
            }
            sky._layers.Add(Image.CreateFromData(size.X, size.Z, false, Image.Format.Rgba8, level));
        }
        return sky;
    }

    byte Was(int x, int y, int z)
    {
        (x, y, z) = (x - _min.X, y - _min.Y, z - _min.Z);
        return (uint)x < (uint)_size.X && (uint)y < (uint)_size.Y && (uint)z < (uint)_size.Z ? _open[Index(x, y, z, _size)] : (byte)255;
    }

    /// <summary>The light in it, given to its blocks' material (<see cref="BlockMaterials.OwnOpaque"/>): how dark a face is there is what <see cref="DarkAt"/> says half a cell out from it. False if it had it already.</summary>
    public bool Light(ShaderMaterial blocks)
    {
        if (_layers == null) return false;
        var field = new ImageTexture3D();
        field.Create(Image.Format.Rgba8, _size.X, _size.Z, _size.Y + 1, false, _layers);
        blocks.SetShaderParameter("dark_field", field);
        blocks.SetShaderParameter("dark_min", new Vector3(_min.X, _min.Y - 1, _min.Z));
        blocks.SetShaderParameter("dark_size", new Vector3(_size.X, _size.Y + 1, _size.Z));
        blocks.SetShaderParameter("dark_cell", _cell);
        _layers = null;
        return true;
    }

    /// <summary>How dark a spot in the structure's own metres is, 0 open to 1 cut off.</summary>
    public float DarkAt(Vector3 p)
    {
        if (_open.Length == 0) return 0f;
        Vector3 f = p / _cell;
        int bx = Mathf.FloorToInt(f.X), by = Mathf.FloorToInt(f.Y), bz = Mathf.FloorToInt(f.Z);
        float total = 0f, weight = 0f;
        for (int i = 0; i < 8; i++)
        {
            int cx = bx + (i & 1), cy = by + ((i >> 1) & 1), cz = bz + ((i >> 2) & 1);
            int x = cx - _min.X, y = cy - _min.Y, z = cz - _min.Z;
            float w = (1f - Math.Abs(f.X - cx)) * (1f - Math.Abs(f.Y - cy)) * (1f - Math.Abs(f.Z - cz));
            bool inside = (uint)x < (uint)_size.X && (uint)y < (uint)_size.Y && (uint)z < (uint)_size.Z;
            byte level = inside ? _open[Index(x, y, z, _size)] : (byte)255;
            if (level == 0) continue; // a solid neighbour says nothing about the air here
            total += w * level / 255f;
            weight += w;
        }
        if (weight <= 0f) return 1f;
        float open = total / weight;
        return 1f - open * open;
    }
}
