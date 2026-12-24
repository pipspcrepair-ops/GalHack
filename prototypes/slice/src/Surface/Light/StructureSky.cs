using System;
using System.Collections.Generic;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Surface;

/// <summary>
/// The same daylight as <see cref="SkyField"/> (<see cref="DayFlood"/>), in a structure's own grid, read by its blocks' shader (<see cref="Light"/>): a
/// vessel moves, and carries its dark inside with it, on the ground or in orbit. Light enters from
/// the box round the structure, from the top and the sides, never from under it: a room whose
/// floor is the ground (walls set straight on the dirt) mustn't fill from below. An open door lets it in, till it starts to shut;
/// where the structure stands in the world's own field, that says how dark it is instead (<see cref="SkyLight"/>).
/// </summary>
public sealed class StructureSky
{
    const int MaxCells = 1 << 23;

    SInt3 _min, _size;
    /// <summary>The most daylight through each cell (<see cref="DayFlood.Most"/>), what the shader gets of it (<see cref="DayFlood.Shown"/>, four bytes a cell), and 255 in its air, 0 in what stops light.</summary>
    byte[] _open = Array.Empty<byte>(), _shown = Array.Empty<byte>(), _air = Array.Empty<byte>();
    float _cell = 1f;
    Godot.Collections.Array<Image> _now, _was, _airs;
    /// <summary>Which of its cells each of its lamps is seen from, or null before it was worked out for any.</summary>
    public LampSight Lamps { get; private set; }
    bool _lampsNew;

    static int Index(int x, int y, int z, SInt3 size) => (y * size.Z + z) * size.X + x;

    /// <summary>The cells that stop light: its light-stopping blocks, its open doors on their way shut, and the cells its held fields stand in (they cover like a wall). The other open doors' middles go to <paramref name="doorways"/>.</summary>
    static IEnumerable<SInt3> Stopping(CellMap s, List<N.Vector3> doorways = null, bool fields = true)
    {
        foreach (var (p, cell) in s.Cells())
            if ((cell & CellMap.StopsLight) != 0) yield return p;
        foreach (var (p, _, anchor) in s.OpenDoors())
            if (s.Shutting.Contains(anchor)) yield return p;
            else doorways?.Add(new N.Vector3(p.X, p.Y, p.Z) * s.CellSize);
        if (fields) foreach (SInt3 c in s.Held) yield return c;
    }

    /// <summary>The middles of a structure's light-stopping cells, in its own metres; those of its open doors go to <paramref name="doorways"/>.</summary>
    public static N.Vector3[] Stops(CellMap s, List<N.Vector3> doorways = null)
    {
        var list = new List<N.Vector3>(s.Count);
        foreach (SInt3 p in Stopping(s, doorways)) list.Add(new N.Vector3(p.X, p.Y, p.Z) * s.CellSize);
        return list.ToArray();
    }

    /// <summary>The light in a structure as it stood when its map was taken: this one, left as it is (a worker floods while it is read), if nothing of it moved.</summary>
    public StructureSky Flood(CellMap s, IReadOnlyList<LampAt> lamps = null)
    {
        if (s.Count == 0) return this;
        (SInt3 lo, SInt3 hi) = (s.Min, s.Max);
        var min = new SInt3(lo.X - 1, lo.Y, lo.Z - 1);
        var size = new SInt3(hi.X - lo.X + 3, hi.Y - lo.Y + 2, hi.Z - lo.Z + 3);
        if ((long)size.X * size.Y * size.Z > MaxCells) return this;
        var sky = new StructureSky { _min = min, _size = size, _cell = s.CellSize };
        int count = size.X * size.Y * size.Z, layer = size.X * size.Z;
        var solid = new byte[count];
        var sky0 = new byte[count];
        foreach (SInt3 p in Stopping(s)) solid[Index(p.X - min.X, p.Y - min.Y, p.Z - min.Z, size)] = 1;
        for (int y = 0; y < size.Y; y++)
        for (int z = 0; z < size.Z; z++)
        for (int x = 0; x < size.X; x++)
            if (y == size.Y - 1 || x == 0 || z == 0 || x == size.X - 1 || z == size.Z - 1) sky0[Index(x, y, z, size)] = 1;
        var day = new DayFlood();
        day.Run(size.X, size.Y, size.Z, s.CellSize, solid, sky0);
        var open = new byte[count];
        var shown = new byte[count * 4];
        var air = new byte[count];
        for (int i = 0; i < count; i++)
        {
            open[i] = day.Most(i);
            day.Shown(i, shown, i * 4);
            air[i] = (byte)(solid[i] != 0 ? 0 : 255);
        }
        LampSight seen = lamps == null ? null : Sight(s, lamps, min, size); // (null: the daylight alone)
        bool same = seen?.Same(Lamps) ?? Lamps == null;
        if (same && min == _min && size == _size && shown.AsSpan().SequenceEqual(_shown) && air.AsSpan().SequenceEqual(_air)) return this;
        (sky._open, sky._shown, sky._air) = (open, shown, air);
        (sky.Lamps, sky._lampsNew) = (seen, seen != null);
        // As the shader reads it: a layer a level up, the first one open (no light is stopped under the structure, so none is
        // missing there). Beside it what it was before (past its box, the open sky), to turn from, and the air now and then.
        (sky._now, sky._was, sky._airs) = (new(), new(), new());
        var now = new byte[layer * 4];
        var was = new byte[layer * 4];
        var airs = new byte[layer * 2];
        for (int y = -1; y < size.Y; y++)
        {
            for (int i = 0; i < layer; i++)
            {
                int cell = y * layer + i;
                if (y < 0) { Open(now, i); Open(was, i); airs[i * 2] = airs[i * 2 + 1] = 255; continue; }
                Buffer.BlockCopy(shown, cell * 4, now, i * 4, 4);
                airs[i * 2] = air[cell];
                if (_shown.Length == 0) { Buffer.BlockCopy(shown, cell * 4, was, i * 4, 4); airs[i * 2 + 1] = air[cell]; }
                else airs[i * 2 + 1] = Was(min.X + i % size.X, min.Y + y, min.Z + i / size.X, was, i * 4);
            }
            sky._now.Add(Image.CreateFromData(size.X, size.Z, false, Image.Format.Rgba8, now));
            sky._was.Add(Image.CreateFromData(size.X, size.Z, false, Image.Format.Rgba8, was));
            sky._airs.Add(Image.CreateFromData(size.X, size.Z, false, Image.Format.Rg8, airs));
        }
        return sky;
    }

    /// <summary>What its lamps are seen from, in the grid the shader reads: a layer under the structure too. A held field stops no lamp's light: it's seen through.</summary>
    LampSight Sight(CellMap s, IReadOnlyList<LampAt> lamps, SInt3 min, SInt3 size)
    {
        (min, size) = (new SInt3(min.X, min.Y - 1, min.Z), new SInt3(size.X, size.Y + 1, size.Z));
        var solid = new bool[size.X * size.Y * size.Z];
        foreach (SInt3 p in Stopping(s, fields: false)) solid[Index(p.X - min.X, p.Y - min.Y, p.Z - min.Z, size)] = true;
        return LampSight.Of(min, size, s.CellSize, solid, lamps, Lamps);
    }

    /// <summary>Open sky, as the shader reads it: lit full from every way.</summary>
    static void Open(byte[] to, int at) => (to[at], to[at + 1], to[at + 2], to[at + 3]) = (255, 128, 128, 128);

    /// <summary>What this one showed at a cell (open sky past its box) into <paramref name="to"/>, and whether it was air there.</summary>
    byte Was(int x, int y, int z, byte[] to, int at)
    {
        (x, y, z) = (x - _min.X, y - _min.Y, z - _min.Z);
        if ((uint)x >= (uint)_size.X || (uint)y >= (uint)_size.Y || (uint)z >= (uint)_size.Z) { Open(to, at); return 255; }
        int i = Index(x, y, z, _size);
        Buffer.BlockCopy(_shown, i * 4, to, at, 4);
        return _air[i];
    }

    /// <summary>The light in it, given to its blocks' material (<see cref="BlockMaterials.OwnOpaque"/>): how dark a face is there is what <see cref="DarkAt"/> says half a cell out from it. False if it had it already.</summary>
    public bool Light(ShaderMaterial blocks)
    {
        if (_now == null) return false;
        var field = new ImageTexture3D();
        field.Create(Image.Format.Rgba8, _size.X, _size.Z, _size.Y + 1, false, _now);
        var was = new ImageTexture3D();
        was.Create(Image.Format.Rgba8, _size.X, _size.Z, _size.Y + 1, false, _was);
        var air = new ImageTexture3D();
        air.Create(Image.Format.Rg8, _size.X, _size.Z, _size.Y + 1, false, _airs);
        blocks.SetShaderParameter("dark_field", field);
        blocks.SetShaderParameter("dark_was", was);
        blocks.SetShaderParameter("dark_air", air);
        blocks.SetShaderParameter("dark_on", 1f);
        blocks.SetShaderParameter("dark_min", new Vector3(_min.X, _min.Y - 1, _min.Z));
        blocks.SetShaderParameter("dark_size", new Vector3(_size.X, _size.Y + 1, _size.Z));
        blocks.SetShaderParameter("dark_cell", _cell);
        if (_lampsNew) Lamps.Light(blocks);
        _lampsNew = false;
        (_now, _was, _airs) = (null, null, null);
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
