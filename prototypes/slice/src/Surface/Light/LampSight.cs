using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    /// <summary>A lamp, its number, the cells of air it is seen from, and of those the ones that show its light, from the box's corner (<see cref="SeenFrom"/>).</summary>
    sealed record Seen(LampAt Lamp, int Number, SInt3[] Cells, SInt3[] Shown);

    readonly Dictionary<SInt3, Seen> _lamps = new();
    SInt3 _min, _size;
    /// <summary>What each cell sees now, and what it saw before the last change by today's numbers.</summary>
    uint[] _now = Array.Empty<uint>(), _was = Array.Empty<uint>();
    /// <summary>What stops light, by the same cells.</summary>
    bool[] _solid = Array.Empty<bool>();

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
        var sight = new LampSight { _min = min, _size = size, _solid = solid };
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
            var mine = new Seen(lamps[i], numbers[i], seen[i], sight.Shown(seen[i], solid));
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (hundreds of thousands of steps at its first use: the quick first compile makes that ten times as long)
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

    /// <summary>From where it is asked what is in sight (<see cref="SeenFrom"/>): the viewer's own spot, and those a step from it they may be at by the time it is answered, cells.</summary>
    static readonly N.Vector3[] About =
    {
        default, new(1f, 0f, 0f), new(-1f, 0f, 0f), new(0f, 0f, 1f), new(0f, 0f, -1f), new(0f, 1f, 0f), new(0f, -1f, 0f),
    };

    /// <summary>How far a spot is from its box, cells; 0 in it.</summary>
    public float Off(N.Vector3 eye)
    {
        var lo = new N.Vector3(_min.X, _min.Y, _min.Z);
        return N.Vector3.Distance(eye, N.Vector3.Clamp(eye, lo, lo + new N.Vector3(_size.X - 1, _size.Y - 1, _size.Z - 1)));
    }

    /// <summary>
    /// The lamps whose light may be seen from a spot (in cells) or a step about it: each with a surface it lights at the end of a straight line
    /// from there that nothing stops. Null where the viewer is in what stops light, a camera pressed into a wall.
    /// </summary>
    public HashSet<SInt3> SeenFrom(N.Vector3 eye)
    {
        eye -= new N.Vector3(_min.X, _min.Y, _min.Z);
        if (Solid((int)MathF.Round(eye.X), (int)MathF.Round(eye.Y), (int)MathF.Round(eye.Z))) return null;
        var seen = new HashSet<SInt3>();
        bool[] near = System.Buffers.ArrayPool<bool>.Shared.Rent(_solid.Length);
        var rows = new bool[_size.Y * _size.Z];
        try
        {
            foreach (N.Vector3 d in About)
            {
                if (d != default && (Solid((int)MathF.Round(eye.X + d.X), (int)MathF.Round(eye.Y + d.Y), (int)MathF.Round(eye.Z + d.Z)) || !Open(eye, eye + d))) continue;
                Reached(eye + d, near, rows);
                foreach (var (cell, lamp) in _lamps)
                    if (!seen.Contains(cell) && Shows(lamp, eye + d, near, rows)) seen.Add(cell);
            }
        }
        finally { System.Buffers.ArrayPool<bool>.Shared.Return(near); }
        return seen;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    bool Shows(Seen lamp, N.Vector3 eye, bool[] near, bool[] rows)
    {
        foreach (SInt3 c in lamp.Shown)
            if (rows[c.Y * _size.Z + c.Z] && near[Index(c.X, c.Y, c.Z)] && Open(eye, new N.Vector3(c.X, c.Y, c.Z))) return true;
        return false;
    }

    /// <summary>
    /// The cells a line from a spot may come to (<paramref name="near"/>, to be read only in a row of them that <paramref name="rows"/> says has
    /// any): every one it does, and some that it doesn't. A line comes into a cell from one beside it that is nearer the spot, so one with
    /// none of those reached isn't either: one pass out from the spot, and no line need be walked to the lamps behind walls, most of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Reached(N.Vector3 from, bool[] near, bool[] rows)
    {
        int ax = (int)MathF.Round(from.X), ay = (int)MathF.Round(from.Y), az = (int)MathF.Round(from.Z);
        bool[] solid = _solid;
        for (int j = 0; j < _size.Y; j++)
        {
            (int y, int ty, bool sy) = Out(ay, _size.Y, j);
            for (int k = 0; k < _size.Z; k++)
            {
                (int z, int tz, bool sz) = Out(az, _size.Z, k);
                int row = y * _size.Z + z, first = row * _size.X, up = ty * _size.Z * _size.X, along = tz * _size.X;
                bool any = false, all = sy || sz, own = ty == 0 && tz == 0, over = ty != 0 && rows[row + ty * _size.Z], beside = tz != 0 && rows[row + tz];
                rows[row] = false;
                // (Nothing comes to this row from the rows nearer the spot, and it isn't the spot's own nor one a line comes into the box by.)
                if (!all && !own && !over && !beside && ax >= 0 && ax < _size.X) continue;
                for (int i = 0; i < _size.X; i++)
                {
                    (int x, int tx, bool sx) = Out(ax, _size.X, i);
                    int c = first + x;
                    any |= near[c] = !solid[c] && (all || sx || own && tx == 0 || tx != 0 && near[c + tx] || over && near[c + up] || beside && near[c + along]);
                }
                rows[row] = any;
            }
        }
    }

    /// <summary>The cells along one side of the box, each after the one that is nearer a spot at <paramref name="at"/>: the cell, the step back toward the spot (0: level with it), and whether a line from a spot past the box comes in by it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (int Cell, int Toward, bool Enters) Out(int at, int size, int i)
    {
        if (at < 0) return (i, i == 0 ? 0 : -1, i == 0);
        if (at >= size) return (size - 1 - i, i == 0 ? 0 : 1, i == 0);
        return at + i < size ? (at + i, i == 0 ? 0 : -1, false) : (size - 1 - i, 1, false);
    }

    bool Solid(int x, int y, int z) => (uint)x < (uint)_size.X && (uint)y < (uint)_size.Y && (uint)z < (uint)_size.Z && _solid[Index(x, y, z)];

    /// <summary>Does nothing stop light between two spots, in cells from the box's corner? A line that starts past the box is followed from where it comes into it.</summary>
    bool Open(N.Vector3 from, N.Vector3 to)
    {
        N.Vector3 way = to - from;
        float enter = 0f;
        for (int a = 0; a < 3; a++)
        {
            float past = from[a] < -1f ? -1f - from[a] : from[a] > SizeOf(a) ? SizeOf(a) - from[a] : 0f; // (to the box's near side)
            if (past == 0f) continue;
            if (past / way[a] is not (> 0f and < 1f)) return true; // it never comes to the box
            enter = MathF.Max(enter, past / way[a]);
        }
        return Clear(enter > 0f ? from + way * enter : from, to, _solid);
    }

    int SizeOf(int axis) => axis == 0 ? _size.X : axis == 1 ? _size.Y : _size.Z;

    /// <summary>Those of a lamp's cells where there is something for its light to fall on: beside what stops it, or at the box's edge, past which the ground may lie.</summary>
    SInt3[] Shown(SInt3[] cells, bool[] solid)
    {
        var list = new List<SInt3>();
        foreach (SInt3 c in cells)
        {
            int x = c.X - _min.X, y = c.Y - _min.Y, z = c.Z - _min.Z;
            if (x == 0 || y == 0 || z == 0 || x == _size.X - 1 || y == _size.Y - 1 || z == _size.Z - 1
                || solid[Index(x - 1, y, z)] || solid[Index(x + 1, y, z)] || solid[Index(x, y - 1, z)] || solid[Index(x, y + 1, z)] || solid[Index(x, y, z - 1)] || solid[Index(x, y, z + 1)])
                list.Add(new SInt3(x, y, z));
        }
        return list.ToArray();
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
