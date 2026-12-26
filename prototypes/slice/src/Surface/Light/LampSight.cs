using System;
using System.Collections.Generic;
using Godot;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Surface;

/// <summary>A structure's lamp as its light's worker needs it: its cell, where its light leaves it (the structure's metres) and how far it reaches.</summary>
public readonly record struct LampAt(SInt3 Cell, N.Vector3 From, float Reach);

/// <summary>
/// Which of a structure's cells each of its lamps is seen from, so that a lamp's light stops at a wall, a floor or a shut door and passes an open one, a gap
/// or a pane: plain lines through the structure's own grid, worked out on the worker that floods its daylight (<see cref="StructureSky"/>).
/// Each lamp has a number (<see cref="Numbers"/> of them), and each cell of air a bit for every number it sees. The engine tells a shader
/// nothing of which light it is lighting for, so the lamp's own shine carries it (<see cref="Shine"/>). Two lamps share a number only
/// where neither would light a cell that sees the other alone.
/// </summary>
public sealed class LampSight
{
    /// <summary>How many numbers there are; a cell's last bit says it is air.</summary>
    public const int Numbers = 31;
    const uint Air = 1u << 31;
    /// <summary>How many structures' lamps are told apart (<see cref="NumberFor"/>: a prime, so that things made one after another differ).</summary>
    const int Most = 2039;
    /// <summary>A light's shine as the engine has it by default, and the step a number makes in it: all of them together change it by a thirtieth at most.</summary>
    const float Plain = 0.5f, Step = 1f / (1 << 22);

    /// <summary>Where a line to a cell may end, from its middle: a cell half in sight is lit, as the eye expects of a doorway's edge.</summary>
    static readonly N.Vector3[] Ends =
    {
        default, new(0.45f, 0f, 0f), new(-0.45f, 0f, 0f), new(0f, 0.45f, 0f), new(0f, -0.45f, 0f), new(0f, 0f, 0.45f), new(0f, 0f, -0.45f),
    };

    sealed record Seen(LampAt Lamp, int Number, SInt3[] Cells);

    readonly Dictionary<SInt3, Seen> _lamps = new();
    SInt3 _min, _size;
    /// <summary>What each cell sees now, and what it saw before the last change by today's numbers.</summary>
    uint[] _now = Array.Empty<uint>(), _was = Array.Empty<uint>();

    /// <summary>Lamps there was no number left for: they light through walls, as a lamp of no structure does.</summary>
    public int Unnumbered { get; private set; }

    /// <summary>A lamp's number, 1 up; 0 if it has none; null if it wasn't there when this was worked out.</summary>
    public int? NumberOf(SInt3 cell) => _lamps.TryGetValue(cell, out Seen s) ? s.Number : null;

    /// <summary>Is a lamp's light let through to a cell?</summary>
    public bool Sees(SInt3 lamp, SInt3 cell)
    {
        SInt3 p = cell - _min;
        if (!_lamps.TryGetValue(lamp, out Seen s) || (uint)p.X >= (uint)_size.X || (uint)p.Y >= (uint)_size.Y || (uint)p.Z >= (uint)_size.Z) return false;
        return s.Number == 0 || (_now[Index(p.X, p.Y, p.Z)] >> (s.Number - 1) & 1) != 0;
    }

    int Index(int x, int y, int z) => (y * _size.Z + z) * _size.X + x;

    /// <summary>
    /// Works it out for a grid from <paramref name="min"/>, <paramref name="size"/> cells (x fastest, then z, then y), of which
    /// <paramref name="solid"/> stop light: a lamp that stays keeps its number if it can.
    /// </summary>
    public static LampSight Of(SInt3 min, SInt3 size, float cell, bool[] solid, IReadOnlyList<LampAt> lamps, LampSight was)
    {
        var sight = new LampSight { _min = min, _size = size };
        var stamp = new int[solid.Length];
        var seen = new SInt3[lamps.Count][];
        for (int i = 0; i < lamps.Count; i++) seen[i] = sight.Look(lamps[i], cell, solid);
        // Two that may not share a number: a cell one is seen from, and the other not, though it reaches there.
        var clash = new List<int>[lamps.Count];
        for (int i = 0; i < clash.Length; i++) clash[i] = new();
        for (int i = 0; i < lamps.Count; i++)
        {
            foreach (SInt3 c in seen[i]) stamp[sight.Index(c.X - min.X, c.Y - min.Y, c.Z - min.Z)] = i + 1;
            for (int j = 0; j < lamps.Count; j++)
            {
                if (j == i || N.Vector3.Distance(lamps[i].From, lamps[j].From) > lamps[i].Reach + lamps[j].Reach + 2f * cell) continue;
                float far = lamps[i].Reach + cell;
                foreach (SInt3 c in seen[j])
                {
                    if (stamp[sight.Index(c.X - min.X, c.Y - min.Y, c.Z - min.Z)] == i + 1 || N.Vector3.DistanceSquared(new N.Vector3(c.X, c.Y, c.Z) * cell, lamps[i].From) > far * far) continue;
                    clash[i].Add(j);
                    clash[j].Add(i);
                    break;
                }
            }
        }
        var numbers = new int[lamps.Count];
        for (int turn = 0; turn < 2; turn++)
            for (int i = 0; i < lamps.Count; i++)
            {
                int old = was?.NumberOf(lamps[i].Cell) ?? 0;
                if (old > 0 != (turn == 0)) continue;
                uint taken = 0;
                foreach (int j in clash[i]) if (numbers[j] > 0) taken |= 1u << (numbers[j] - 1);
                if (old > 0 && (taken >> (old - 1) & 1) == 0) numbers[i] = old;
                else numbers[i] = N.BitOperations.TrailingZeroCount(~taken) is var free && free < Numbers ? free + 1 : 0;
                if (numbers[i] == 0) sight.Unnumbered++;
            }
        sight._now = new uint[solid.Length];
        for (int i = 0; i < solid.Length; i++) if (!solid[i]) sight._now[i] = Air;
        sight._was = (uint[])sight._now.Clone();
        for (int i = 0; i < lamps.Count; i++)
        {
            var mine = new Seen(lamps[i], numbers[i], seen[i]);
            sight._lamps[lamps[i].Cell] = mine;
            if (numbers[i] == 0) continue;
            sight.Mark(sight._now, mine.Cells, numbers[i]);
            sight.Mark(sight._was, was != null && was._lamps.TryGetValue(lamps[i].Cell, out Seen before) ? before.Cells : mine.Cells, numbers[i]);
        }
        return sight;
    }

    void Mark(uint[] to, SInt3[] cells, int number)
    {
        foreach (SInt3 c in cells)
        {
            SInt3 p = c - _min;
            if ((uint)p.X >= (uint)_size.X || (uint)p.Y >= (uint)_size.Y || (uint)p.Z >= (uint)_size.Z) continue;
            to[Index(p.X, p.Y, p.Z)] |= 1u << (number - 1);
        }
    }

    /// <summary>The cells of air a lamp is seen from, within its reach.</summary>
    SInt3[] Look(LampAt lamp, float cell, bool[] solid)
    {
        N.Vector3 from = lamp.From / cell - new N.Vector3(_min.X, _min.Y, _min.Z);
        float reach = lamp.Reach / cell + 1f;
        var list = new List<SInt3>();
        (int x0, int x1) = Span(from.X, reach, _size.X);
        (int y0, int y1) = Span(from.Y, reach, _size.Y);
        (int z0, int z1) = Span(from.Z, reach, _size.Z);
        for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            var at = new N.Vector3(x, y, z);
            if (solid[Index(x, y, z)] || N.Vector3.DistanceSquared(at, from) > reach * reach) continue;
            foreach (N.Vector3 end in Ends)
                if (Clear(from, at + end, solid))
                {
                    list.Add(new SInt3(x + _min.X, y + _min.Y, z + _min.Z));
                    break;
                }
        }
        return list.ToArray();
    }

    static (int From, int To) Span(float at, float reach, int size) => (Math.Max(0, (int)MathF.Floor(at - reach)), Math.Min(size - 1, (int)MathF.Ceiling(at + reach)));

    /// <summary>Does nothing stop light between two spots, in cells (a cell's middle on the whole number)? The cell the first is in doesn't count: a lamp's own.</summary>
    bool Clear(N.Vector3 from, N.Vector3 to, bool[] solid)
    {
        N.Vector3 way = to - from;
        int x = (int)MathF.Round(from.X), y = (int)MathF.Round(from.Y), z = (int)MathF.Round(from.Z);
        int ex = (int)MathF.Round(to.X), ey = (int)MathF.Round(to.Y), ez = (int)MathF.Round(to.Z);
        int sx = Math.Sign(way.X), sy = Math.Sign(way.Y), sz = Math.Sign(way.Z);
        float dx = sx == 0 ? float.PositiveInfinity : 1f / MathF.Abs(way.X), dy = sy == 0 ? float.PositiveInfinity : 1f / MathF.Abs(way.Y), dz = sz == 0 ? float.PositiveInfinity : 1f / MathF.Abs(way.Z);
        float tx = sx == 0 ? dx : (0.5f + (x - from.X) * sx) * dx, ty = sy == 0 ? dy : (0.5f + (y - from.Y) * sy) * dy, tz = sz == 0 ? dz : (0.5f + (z - from.Z) * sz) * dz;
        for (int left = Math.Abs(ex - x) + Math.Abs(ey - y) + Math.Abs(ez - z); left > 0; left--)
        {
            if (tx <= ty && tx <= tz) { x += sx; tx += dx; }
            else if (ty <= tz) { y += sy; ty += dy; }
            else { z += sz; tz += dz; }
            if ((uint)x < (uint)_size.X && (uint)y < (uint)_size.Y && (uint)z < (uint)_size.Z && solid[Index(x, y, z)]) return false;
        }
        return true;
    }

    /// <summary>The same to look at as another: nothing for the shader to take again.</summary>
    public bool Same(LampSight o) =>
        o != null && _min == o._min && _size == o._size && _lamps.Count == o._lamps.Count && _now.AsSpan().SequenceEqual(o._now)
        && System.Linq.Enumerable.All(_lamps, l => o._lamps.TryGetValue(l.Key, out Seen s) && s.Number == l.Value.Number && s.Lamp == l.Value.Lamp);

    /// <summary>Gives it to a structure's blocks' material (<c>own_lamp</c>), whose grid is the daylight's.</summary>
    public void Light(ShaderMaterial blocks)
    {
        blocks.SetShaderParameter("lamp_sees", Field(_now));
        blocks.SetShaderParameter("lamp_saw", Field(_was));
    }

    ImageTexture3D Field(uint[] of)
    {
        int layer = _size.X * _size.Z;
        var images = new Godot.Collections.Array<Image>();
        for (int y = 0; y < _size.Y; y++)
            images.Add(Image.CreateFromData(_size.X, _size.Z, false, Image.Format.Rgba8, System.Runtime.InteropServices.MemoryMarshal.AsBytes(of.AsSpan(y * layer, layer)).ToArray()));
        var field = new ImageTexture3D();
        field.Create(Image.Format.Rgba8, _size.X, _size.Z, _size.Y, false, images);
        return field;
    }

    /// <summary>What a lamp's shine is set to, so its structure's blocks know it: its structure's own number (<see cref="NumberFor"/>) and its own. The plain shine if it has none of either.</summary>
    public static float Shine(int structure, int number) => structure == 0 || number == 0 ? Plain : Plain + (structure * (Numbers + 1) + number) * Step;

    /// <summary>A structure's own number while it is drawn, by what draws it.</summary>
    public static int NumberFor(GodotObject drawing) => 1 + (int)(drawing.GetInstanceId() % Most);
}
