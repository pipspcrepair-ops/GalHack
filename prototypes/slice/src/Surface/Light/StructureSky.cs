using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Surface;

/// <summary>
/// The same daylight as <see cref="SkyField"/> (<see cref="DayFlood"/>), in a structure's own grid, read by its blocks' shader (<see cref="Light"/>),
/// so a room is lit the same wherever and whichever way its structure stands on the world's metres. Every cell of its box with
/// nothing over it is open sky, and an open door lets that in, till it starts to shut. Moving, it carries its dark inside with it: the
/// box's top and sides are open sky, and nothing comes from under it, as a room whose floor is the ground (walls set straight on the
/// dirt) mustn't fill from below. Standing in the world, the ground and the places in its box stop light too, and what comes in at
/// its edges is the world field's there (<see cref="SkyAround"/>): open sky, a tunnel's dusk or a hillside's nothing.
/// </summary>
public sealed class StructureSky
{
    const int MaxCells = 1 << 23;
    /// <summary>Cells of air kept round the structure: at its edges no cell of the world's, however the two grids lie, is its own wall's.</summary>
    const int Margin = 2;

    SInt3 _min, _size;
    float _cell = 1f;
    /// <summary>1 where one of its own blocks stops light, till its light is worked out.</summary>
    byte[] _solid = Array.Empty<byte>();
    /// <summary>The steps between two of its cells light can't take though neither is solid, for a block in one closes that side (a bit a way, <see cref="DayFlood"/>'s, in both), or null for none; till its light is worked out.</summary>
    byte[] _sides;
    /// <summary>The most daylight through each cell (<see cref="DayFlood.Most"/>), what the shader gets of it (<see cref="DayFlood.Shown"/>, four bytes a cell), and 255 in its air, 0 in what stops light.</summary>
    byte[] _open = Array.Empty<byte>(), _shown = Array.Empty<byte>(), _air = Array.Empty<byte>();
    /// <summary>1 where a cell is rock with air right over it, none where it is one of its own blocks; empty for none. Its middle is in the ground, but the ground may lie lower at a wall's face, which then shows.</summary>
    byte[] _foot = Array.Empty<byte>();
    /// <summary>From a cell to the one over it, by whichever of its own ways is the nearest to up in the world.</summary>
    int _over;
    /// <summary>Under it a layer of open sky for the shader, as nothing stops light there (moving; standing, its margin has what is there).</summary>
    int _under;
    Godot.Collections.Array<Image> _layers, _airLayers;
    ImageTexture3D _field, _airField;

    /// <summary>Which of its cells each of its lamps is seen from (<see cref="LampSight"/>, in a grid of its own from <see cref="_lampMin"/>), or null before it was worked out for any.</summary>
    public LampSight Lamps { get; private set; }
    SInt3 _lampMin;
    bool _lampsNew;

    /// <summary>Worked out from the world round it too: it says all there is to say of how lit its blocks are, the world's field nothing more.</summary>
    public bool Standing { get; private set; }

    int Index(int x, int y, int z) => (y * _size.Z + z) * _size.X + x;

    /// <summary>The cells that stop light: its light-stopping blocks, its open doors on their way shut, and the cells its held fields stand in (they cover like a wall).</summary>
    static IEnumerable<SInt3> Stopping(CellMap s, bool fields = true)
    {
        foreach (var (p, cell) in s.Cells())
            if ((cell & CellMap.StopsLight) != 0) yield return p;
        foreach (var (p, _, anchor) in s.OpenDoors())
            if (s.Shutting.Contains(anchor)) yield return p;
        if (fields) foreach (SInt3 c in s.Held) yield return c;
    }

    /// <summary>The middles of a structure's light-stopping cells, in its own metres.</summary>
    public static N.Vector3[] Stops(CellMap s)
    {
        var list = new List<N.Vector3>(s.Count);
        foreach (SInt3 p in Stopping(s)) list.Add(new N.Vector3(p.X, p.Y, p.Z) * s.CellSize);
        return list.ToArray();
    }

    /// <summary>A structure's box and blocks as they stood when its map was taken, its light still to work out (<see cref="Flood"/>); null for one with none, or too big.</summary>
    public static StructureSky Of(CellMap s, bool standing)
    {
        if (s.Count == 0) return null;
        (SInt3 lo, SInt3 hi) = (s.Min, s.Max);
        int under = standing ? Margin : 0;
        var sky = new StructureSky
        {
            _min = new SInt3(lo.X - Margin, lo.Y - under, lo.Z - Margin),
            _size = new SInt3(hi.X - lo.X + 1 + 2 * Margin, hi.Y - lo.Y + 1 + Margin + under, hi.Z - lo.Z + 1 + 2 * Margin),
            _cell = s.CellSize, _under = standing ? 0 : 1, Standing = standing,
        };
        if ((long)sky._size.X * sky._size.Y * sky._size.Z > MaxCells) return null;
        sky._solid = new byte[sky._size.X * sky._size.Y * sky._size.Z];
        foreach (SInt3 p in Stopping(s)) sky._solid[sky.Index(p.X - sky._min.X, p.Y - sky._min.Y, p.Z - sky._min.Z)] = 1;
        // (A side's bits stand as the ways do. Its box has a margin all round but under a craft on the move: nothing is asked there.)
        Span<int> to = stackalloc int[] { 1, -1, sky._size.X * sky._size.Z, -sky._size.X * sky._size.Z, sky._size.X, -sky._size.X };
        foreach (var (p, shut) in s.ShutSides())
        {
            int i = sky.Index(p.X - sky._min.X, p.Y - sky._min.Y, p.Z - sky._min.Z);
            sky._sides ??= new byte[sky._solid.Length];
            sky._sides[i] |= shut;
            for (int way = 0; way < 6; way++)
                if ((shut >> way & 1) != 0 && i + to[way] is >= 0 and var beside && beside < sky._sides.Length) sky._sides[beside] |= (byte)(1 << (way ^ 1));
        }
        return sky;
    }

    /// <summary>
    /// The light in a structure on the move as it stood when its map was taken, and which of its cells its lamps are seen from (none asked: the daylight alone);
    /// this one, left as it is (a worker floods while it is read), if nothing of either moved. <paramref name="day"/> off: the lamps alone, its daylight left as it was.
    /// </summary>
    public StructureSky Flood(CellMap s, IReadOnlyList<LampAt> lamps = null, bool day = true)
    {
        StructureSky sky = day && Of(s, standing: false) is { } anew ? anew.Flood(null, new DayFlood(), this) : this;
        if (s.Count == 0) return sky;
        LampSight seen = lamps == null ? null : Sight(s, lamps);
        if (seen?.Same(Lamps) ?? Lamps == null) seen = Lamps;
        if (sky == this && seen == Lamps) return this;
        if (sky == this) sky = (StructureSky)MemberwiseClone();
        (sky.Lamps, sky._lampsNew) = (seen, seen != Lamps || _lampsNew);
        sky._lampMin = LampsFrom(s);
        return sky;
    }

    /// <summary>The low corner of its lamps' grid: a cell of air round it, under it too.</summary>
    static SInt3 LampsFrom(CellMap s) => new(s.Min.X - 1, s.Min.Y - 1, s.Min.Z - 1);

    /// <summary>What its lamps are seen from. A held field stops no lamp's light: it's seen through.</summary>
    LampSight Sight(CellMap s, IReadOnlyList<LampAt> lamps)
    {
        (SInt3 min, SInt3 hi) = (LampsFrom(s), s.Max);
        var size = new SInt3(hi.X - min.X + 2, hi.Y - min.Y + 2, hi.Z - min.Z + 2);
        if ((long)size.X * size.Y * size.Z > MaxCells) return Lamps;
        var solid = new bool[size.X * size.Y * size.Z];
        foreach (SInt3 p in Stopping(s, fields: false)) solid[((p.Y - min.Y) * size.Z + p.Z - min.Z) * size.X + p.X - min.X] = true;
        return LampSight.Of(min, size, s.CellSize, solid, lamps, Lamps);
    }

    /// <summary>Works out its light, with <paramref name="day"/>'s buffers, from what is round it (null: open sky). Gives <paramref name="last"/>, left as it is, if that is the same.</summary>
    public StructureSky Flood(SkyAround round, DayFlood day, StructureSky last)
    {
        int count = _solid.Length;
        byte[] solid = _solid, shut = _sides ?? (round == null ? null : new byte[count]), blocks = round == null ? null : (byte[])solid.Clone();
        round?.Rock.Stop(round, _min, _size, _cell, solid, shut);
        var sky = new byte[count];
        var inlets = round == null ? null : new List<DayFlood.Inlet>();
        SkyAround.Plain w = round == null ? default : new(round.From, _min, _cell);
        // An edge cell: open sky, or whatever light the world has there.
        bool Edge(int x, int y, int z)
        {
            int i = Index(x, y, z);
            if (solid[i] != 0) return false;
            if (sky[i] != 0) return true;
            if (round == null) { sky[i] = 1; return true; }
            float px = w.X(x, y, z), py = w.Y(x, y, z), pz = w.Z(x, y, z);
            int mx = (int)MathF.Floor(px), my = (int)MathF.Floor(py), mz = (int)MathF.Floor(pz);
            if ((uint)mx >= SkyField.SizeX || (uint)my >= SkyField.SizeY || (uint)mz >= SkyField.SizeZ) { if (round.Over(px, py, pz)) sky[i] = 1; }
            else if (SkyField.Index(mx, my, mz) is var m && round.Field.IsSky(m)) sky[i] = 1;
            else if (round.Lit(m, out DayFlood.Inlet light)) inlets.Add(light with { Cell = i });
            return sky[i] != 0;
        }
        for (int z = 0; z < _size.Z; z++)
        for (int x = 0; x < _size.X; x++)
        {
            if (Edge(x, _size.Y - 1, z))
                for (int y = _size.Y - 2; y >= 0 && solid[Index(x, y, z)] == 0 && (shut == null || (shut[Index(x, y, z)] & 4) == 0); y--) sky[Index(x, y, z)] = 1;
            bool side = x == 0 || z == 0 || x == _size.X - 1 || z == _size.Z - 1;
            for (int y = _size.Y - 2; y >= 0; y--)
                if (side || y == 0 && round != null) Edge(x, y, z);
        }
        inlets?.Sort(DayFlood.Order);
        // Lit from the same as last time, to the cell: its light is that too (a sleeper walked on, and the world's field with them).
        Feet(round, solid, blocks);
        var with = new Ground(solid, sky, shut, inlets, _foot, _over);
        if (last != null && _min == last._min && _size == last._size && _cell == last._cell && with.Same(last._with)) return last;
        (_with, _solid, _sides) = (with, Array.Empty<byte>(), null);
        day.Run(_size.X, _size.Y, _size.Z, _cell, solid, sky, inlets, shut);
        (_open, _shown, _air) = (new byte[count], new byte[count * 4], new byte[count]);
        day.All(_open, _shown);
        Evens(sky);
        for (int i = 0; i < count; i++) _air[i] = (byte)(solid[i] - 1); // (0 or 1)
        // As the shader reads it: a layer a level up.
        int layer = _size.X * _size.Z;
        (_layers, _airLayers) = (new(), new());
        var now = new byte[layer * 4];
        var air = new byte[layer];
        for (int y = -_under; y < _size.Y; y++)
        {
            Picture(y, now, air);
            _layers.Add(Image.CreateFromData(_size.X, _size.Z, false, Image.Format.Rgba8, now));
            _airLayers.Add(Image.CreateFromData(_size.X, _size.Z, false, Image.Format.R8, air));
        }
        return this;
    }

    /// <summary>One level of its box as its blocks' shader reads it: the light of each cell (<see cref="DayFlood.Shown"/>'s four bytes) and whether it is air, by <see cref="Shows"/>.</summary>
    public void Picture(int y, byte[] light, byte[] air)
    {
        int layer = _size.X * _size.Z;
        if (y < 0)
        {
            Array.Fill(air, (byte)255);
            for (int i = 0; i < layer; i++) (light[i * 4], light[i * 4 + 1], light[i * 4 + 2], light[i * 4 + 3]) = (255, 128, 128, 128);
            return;
        }
        Buffer.BlockCopy(_shown, y * layer * 4, light, 0, layer * 4);
        Buffer.BlockCopy(_air, y * layer, air, 0, layer);
        if (_foot.Length == 0) return;
        for (int i = 0, at = y * layer; i < layer; i++, at++)
            if (_foot[at] != 0) { Buffer.BlockCopy(_shown, Shows(at) * 4, light, i * 4, 4); air[i] = 255; }
    }

    /// <summary>Finds which of its cells of rock have air right over them (<see cref="_foot"/>).</summary>
    void Feet(SkyAround round, byte[] solid, byte[] blocks)
    {
        if (round == null) return;
        Vector3 up = round.From.Basis.Row1; // (which way of the world's up each of its own goes)
        float x = MathF.Abs(up.X), y = MathF.Abs(up.Y), z = MathF.Abs(up.Z);
        _over = y >= x && y >= z ? Math.Sign(up.Y) * _size.X * _size.Z : x >= z ? Math.Sign(up.X) : Math.Sign(up.Z) * _size.X;
        // (Its margin's outermost cells are before no face of its own.)
        for (int cy = 1; cy < _size.Y - 1; cy++)
        for (int cz = 1; cz < _size.Z - 1; cz++)
        {
            int i = Index(1, cy, cz);
            for (int cx = 1; cx < _size.X - 1; cx++, i++)
            {
                if (solid[i] == 0 || blocks[i] != 0 || solid[i + _over] != 0) continue;
                if (_foot.Length == 0) _foot = new byte[solid.Length];
                _foot[i] = 1;
            }
        }
    }

    /// <summary>The cell whose light its blocks are shown in a cell: its own, or over the ground at a wall's foot the open one's above; -1 for none.</summary>
    int Shows(int at) => _air[at] != 0 ? at : _foot.Length > 0 && _foot[at] != 0 ? at + _over : -1;

    /// <summary>All its light was worked out from: what stops light in its cells, those open to the sky, the steps light can't take, and what comes in at its edges; and where the ground's foot is lit from above.</summary>
    sealed record Ground(byte[] Solid, byte[] Sky, byte[] Shut, List<DayFlood.Inlet> Inlets, byte[] Foot, int Over)
    {
        public bool Same(Ground o) => o != null && Solid.AsSpan().SequenceEqual(o.Solid) && Sky.AsSpan().SequenceEqual(o.Sky) && Shut.AsSpan().SequenceEqual(o.Shut) && Over == o.Over && Foot.AsSpan().SequenceEqual(o.Foot)
            && (Inlets == null ? o.Inlets == null : o.Inlets != null && CollectionsMarshal.AsSpan(Inlets).SequenceEqual(CollectionsMarshal.AsSpan(o.Inlets)));
    }

    Ground _with;

    /// <summary>A cell's middle, in the structure's metres.</summary>
    Vector3 Middle(int x, int y, int z) => new Vector3(x + _min.X, y + _min.Y, z + _min.Z) * _cell;

    /// <summary>
    /// The light in it, given to its blocks' material (<see cref="BlockMaterials.OwnOpaque"/>), with what it was before to turn from: how
    /// dark a face is there is what <see cref="DarkAt"/> says half a cell out from it. False if there is none.
    /// </summary>
    public bool Light(ShaderMaterial blocks, StructureSky was = null)
    {
        if (!Drawn()) return false;
        if (was == null || !was.Drawn()) was = this;
        void Give(string field, string air, string min, string size, StructureSky of)
        {
            blocks.SetShaderParameter(field, of._field);
            blocks.SetShaderParameter(air, of._airField);
            blocks.SetShaderParameter(min, new Vector3(of._min.X, of._min.Y - of._under, of._min.Z));
            blocks.SetShaderParameter(size, new Vector3(of._size.X, of._size.Y + of._under, of._size.Z));
        }
        Give("dark_field", "dark_air", "dark_min", "dark_size", this);
        Give("dark_was", "dark_was_air", "dark_was_min", "dark_was_size", was);
        blocks.SetShaderParameter("dark_alone", new Vector2(was.Standing ? 1f : 0f, Standing ? 1f : 0f));
        blocks.SetShaderParameter("dark_on", 1f);
        blocks.SetShaderParameter("dark_cell", _cell);
        return true;
    }

    /// <summary>Which cells its lamps are seen from, given to its blocks' material. False if it had it already.</summary>
    public bool Shine(ShaderMaterial blocks)
    {
        if (!_lampsNew) return false;
        _lampsNew = false;
        if (Lamps == null) return false;
        Lamps.Light(blocks);
        blocks.SetShaderParameter("lamp_min", new Vector3(_lampMin.X, _lampMin.Y, _lampMin.Z));
        return true;
    }

    /// <summary>Whether another has the very same daylight, whatever its lamps.</summary>
    public bool SameDay(StructureSky o) => _shown == o._shown;

    /// <summary>Its textures, made the first time they are asked for.</summary>
    bool Drawn()
    {
        if (_layers == null) return _field != null;
        (_field, _airField) = (new ImageTexture3D(), new ImageTexture3D());
        _field.Create(Image.Format.Rgba8, _size.X, _size.Z, _size.Y + _under, false, _layers);
        _airField.Create(Image.Format.R8, _size.X, _size.Z, _size.Y + _under, false, _airLayers);
        (_layers, _airLayers) = (null, null);
        return true;
    }

    /// <summary>How dark a spot in the structure's own metres is, 0 open to 1 cut off; past its box, open.</summary>
    public float DarkAt(Vector3 p) => _open.Length == 0 ? 0f : Mean(p / _cell, out _, out _) is var open ? 1f - open * open : 0f;

    /// <summary>
    /// How open a spot in the structure's own metres is, 0 to 1, or null where it has no say: past what it answers for (its box less the outermost cells),
    /// and where it has no air. By a wall's foot the ground can lie lower than the middles of its cells there: the air in those is as open as right over them (<see cref="Shows"/>).
    /// </summary>
    public float? OpenAt(Vector3 p)
    {
        Vector3 f = p / _cell;
        if (!Holds(f.X, f.Y, f.Z, out _, out _, out _)) return null;
        return Knows(f.X, f.Y, f.Z) ? Mean(f, out _, out _) : AtFoot(f);
    }

    /// <summary>How open the ground's foot is about a spot (in its cells) with none of its air: by the open cells right over those of rock, or null for none.</summary>
    float? AtFoot(Vector3 f)
    {
        Vector3 low = f.Floor();
        float total = 0f, weight = 0f;
        for (int i = 0; i < 8; i++)
        {
            float cx = low.X + (i & 1), cy = low.Y + ((i >> 1) & 1), cz = low.Z + ((i >> 2) & 1), w = (1f - Math.Abs(f.X - cx)) * (1f - Math.Abs(f.Y - cy)) * (1f - Math.Abs(f.Z - cz));
            int at = Shows(Index((int)cx - _min.X, (int)cy - _min.Y, (int)cz - _min.Z));
            if (at < 0) continue;
            total += w * _open[at] / 255f;
            weight += w;
        }
        return weight > 1e-4f ? total / weight : null;
    }

    /// <summary>
    /// How lit its daylight leaves one of its own faces at a spot in its metres, facing <paramref name="n"/>, 0 to 1: the shaders' own sum (BlockMaterials,
    /// day_at), worked here for whoever has no picture to read it from.
    /// </summary>
    public float Facing(Vector3 p, Vector3 n)
    {
        var (there, a) = Says(p + n * (0.5f * _cell), n);
        float lit = a > 0.002f ? Math.Clamp(there / a, 0f, 1f) : 0f;
        if (a < 0.5f)
        {
            var (here, b) = Says(p, n);
            float own = Mathf.Lerp(a + b > 0.02f ? Math.Clamp((there + here) / (a + b), 0f, 1f) : lit, b > 0.02f ? Math.Clamp(here / b, 0f, 1f) : 0f, Mathf.SmoothStep(0.02f, 0.06f, b));
            lit = Mathf.Lerp(own, lit, Mathf.SmoothStep(0.02f, 0.5f, a));
        }
        return lit * lit;
    }

    /// <summary>The light its field shows its blocks at a spot in its metres for a surface facing <paramref name="n"/>, not shared out over the air there yet, and how much of what is blended there is air.</summary>
    public (float Light, float Air) Says(Vector3 p, Vector3 n)
    {
        Vector3 f = p / _cell, low = f.Floor();
        float light = 0f, air = 0f;
        for (int i = 0; i < 8; i++)
        {
            float cx = low.X + (i & 1), cy = low.Y + ((i >> 1) & 1), cz = low.Z + ((i >> 2) & 1), w = (1f - Math.Abs(f.X - cx)) * (1f - Math.Abs(f.Y - cy)) * (1f - Math.Abs(f.Z - cz));
            int x = Math.Clamp((int)cx - _min.X, 0, _size.X - 1), y = Math.Clamp((int)cy - _min.Y, 0, _size.Y - 1), z = Math.Clamp((int)cz - _min.Z, 0, _size.Z - 1), at = Shows(Index(x, y, z));
            if (at < 0) continue;
            air += w;
            light += w * (_shown[at * 4] + (_shown[at * 4 + 1] - 128f) * n.X + (_shown[at * 4 + 2] - 128f) * n.Y + (_shown[at * 4 + 3] - 128f) * n.Z) / 255f;
        }
        return (light, air);
    }

    /// <summary>Whether something that stops light is at a spot in the structure's own metres.</summary>
    public bool Stops(Vector3 p) => Holds(p.X / _cell, p.Y / _cell, p.Z / _cell, out int x, out int y, out int z) && _air[Index(x, y, z)] == 0;

    /// <summary>The cell of its box a spot (in its cells) is in, if it is one it answers for. On the line between two cells, always the same one, whatever the sums' last digits.</summary>
    bool Holds(float fx, float fy, float fz, out int x, out int y, out int z)
    {
        (x, y, z) = ((int)MathF.Floor(fx + 0.5f + Lean) - _min.X, (int)MathF.Floor(fy + 0.5f + Lean) - _min.Y, (int)MathF.Floor(fz + 0.5f + Lean) - _min.Z);
        return x > 0 && y > 0 && z > 0 && x < _size.X - 1 && y < _size.Y - 1 && z < _size.Z - 1;
    }

    /// <summary>More than a place on the map is ever out by, in cells.</summary>
    public const float Lean = 0.02f;

    /// <summary>The light round a spot (in its cells) by how near each of the eight cells about it is, as the shader has it: what stops light says nothing. With how lit it is on average and from which way, in its own frame.</summary>
    float Mean(Vector3 f, out float lit, out Vector3 way)
    {
        float open = Mean(f.X, f.Y, f.Z, out lit, out float wx, out float wy, out float wz);
        way = new Vector3(wx, wy, wz);
        return open;
    }

    float Mean(float fx, float fy, float fz, out float lit, out float wx, out float wy, out float wz)
    {
        int bx = (int)MathF.Floor(fx), by = (int)MathF.Floor(fy), bz = (int)MathF.Floor(fz);
        float total = 0f, weight = 0f;
        (lit, wx, wy, wz) = (0f, 0f, 0f, 0f);
        for (int i = 0; i < 8; i++)
        {
            int cx = bx + (i & 1), cy = by + ((i >> 1) & 1), cz = bz + ((i >> 2) & 1);
            int x = cx - _min.X, y = cy - _min.Y, z = cz - _min.Z;
            float w = (1f - Math.Abs(fx - cx)) * (1f - Math.Abs(fy - cy)) * (1f - Math.Abs(fz - cz));
            if ((uint)x >= (uint)_size.X || (uint)y >= (uint)_size.Y || (uint)z >= (uint)_size.Z) { total += w; lit += w * 255f; weight += w; continue; }
            int at = Index(x, y, z);
            if (_air[at] == 0) continue;
            total += w * _open[at] / 255f;
            weight += w;
            lit += w * _shown[at * 4];
            wx += w * (_shown[at * 4 + 1] - 128f);
            wy += w * (_shown[at * 4 + 2] - 128f);
            wz += w * (_shown[at * 4 + 3] - 128f);
        }
        if (weight <= 1e-4f) return 0f;
        (lit, wx, wy, wz) = (lit / weight, wx / weight, wy / weight, wz / weight);
        return total / weight;
    }

    // ---- In the world's field -------------------------------------------------------------------

    // (Cell by cell in plain numbers: the engine's own vectors are a call for every sum in the build it is played in, four times the work here.)

    /// <summary>What is done at each cell <see cref="Walk"/> comes to: the metre, its middle in the structure's cells, and which of its box's that is.</summary>
    interface IVisit { void At(int i, float qx, float qy, float qz, int at); }

    /// <summary>The metres its box reaches over, standing so.</summary>
    (SInt3 Low, SInt3 High) Reach(in Transform3D from)
    {
        Vector3 lo = Vector3.Inf, hi = -Vector3.Inf;
        for (int i = 0; i < 8; i++)
        {
            Vector3 q = from * Middle((i & 1) * (_size.X - 1), ((i >> 1) & 1) * (_size.Y - 1), (i >> 2) * (_size.Z - 1));
            (lo, hi) = (lo.Min(q), hi.Max(q));
        }
        return (new SInt3(Mathf.FloorToInt(lo.X), Mathf.FloorToInt(lo.Y), Mathf.FloorToInt(lo.Z)), new SInt3(Mathf.FloorToInt(hi.X), Mathf.FloorToInt(hi.Y), Mathf.FloorToInt(hi.Z)));
    }

    /// <summary>
    /// Every metre from <paramref name="low"/> to <paramref name="high"/> whose middle is in its box: which of its cells that is. <paramref name="from"/>: from its
    /// metres to those. They are numbered from <paramref name="start"/> on, <paramref name="row"/> to the next z and <paramref name="layer"/> to the next y.
    /// </summary>
    void Walk<T>(in Transform3D from, SInt3 low, SInt3 high, int start, int row, int layer, T visit) where T : struct, IVisit
    {
        Transform3D to = from.AffineInverse();
        int x0 = low.X, x1 = high.X;
        // A row at a time, each a straight line through the box: only as far as it is in it, a cell over at either end.
        Vector3 step = to.Basis.X / _cell, least = new(_min.X - 1f, _min.Y - 1f, _min.Z - 1f), most = least + new Vector3(_size.X + 1f, _size.Y + 1f, _size.Z + 1f);
        Vector3 middle = to * new Vector3(0.5f, 0.5f, 0.5f) / _cell, ups = to.Basis.Y / _cell, ons = to.Basis.Z / _cell;
        float ox = middle.X, oy = middle.Y, oz = middle.Z, sx = step.X, sy = step.Y, sz = step.Z, bx = ups.X, by = ups.Y, bz = ups.Z, cx0 = ons.X, cy0 = ons.Y, cz0 = ons.Z;
        static void Clip(float at, float step, float least, float most, ref float a, ref float b)
        {
            if (MathF.Abs(step) < 1e-6f) { if (at < least || at > most) b = -1f; return; }
            float u = (least - at) / step, v = (most - at) / step;
            (a, b) = (MathF.Max(a, MathF.Min(u, v)), MathF.Min(b, MathF.Max(u, v)));
        }
        Span<int> at = stackalloc int[8];
        Span<float> px = stackalloc float[8], py = stackalloc float[8], pz = stackalloc float[8];
        Vector256<float> half = Vector256.Create(0.5f + Lean);
        Vector256<int> minX = Vector256.Create(_min.X), minY = Vector256.Create(_min.Y), minZ = Vector256.Create(_min.Z), wideX = Vector256.Create(_size.X), wideZ = Vector256.Create(_size.Z);
        Vector256<int> topX = Vector256.Create(_size.X - 1), topY = Vector256.Create(_size.Y - 1), topZ = Vector256.Create(_size.Z - 1);
        for (int y = low.Y; y <= high.Y; y++)
        for (int z = low.Z; z <= high.Z; z++)
        {
            float rx = ox + bx * y + cx0 * z, ry = oy + by * y + cy0 * z, rz = oz + bz * y + cz0 * z, a = x0, b = x1;
            Clip(rx, sx, least.X, most.X, ref a, ref b);
            Clip(ry, sy, least.Y, most.Y, ref a, ref b);
            Clip(rz, sz, least.Z, most.Z, ref a, ref b);
            int end = Math.Min(x1, (int)MathF.Ceiling(b)), first = start + y * layer + z * row;
            for (int x = (int)MathF.Floor(a); x <= end; x += 8)
            {
                // Eight metres at a time: which of its cells each one's middle is in (Holds).
                Vector256<float> along = Vector256.Create((float)x) + Vector256.Create(0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f);
                Vector256<float> vx = Vector256.Create(rx) + Vector256.Create(sx) * along, vy = Vector256.Create(ry) + Vector256.Create(sy) * along, vz = Vector256.Create(rz) + Vector256.Create(sz) * along;
                Vector256<int> cx = Vector256.ConvertToInt32(Vector256.Floor(vx + half)) - minX, cy = Vector256.ConvertToInt32(Vector256.Floor(vy + half)) - minY, cz = Vector256.ConvertToInt32(Vector256.Floor(vz + half)) - minZ;
                Vector256<int> held = Vector256.GreaterThan(cx, Vector256<int>.Zero) & Vector256.LessThan(cx, topX) & Vector256.GreaterThan(cy, Vector256<int>.Zero) & Vector256.LessThan(cy, topY)
                    & Vector256.GreaterThan(cz, Vector256<int>.Zero) & Vector256.LessThan(cz, topZ);
                uint lanes = held.ExtractMostSignificantBits();
                if (end - x < 7) lanes &= (2u << (end - x)) - 1;
                if (lanes == 0) continue;
                ((cy * wideZ + cz) * wideX + cx).CopyTo(at);
                vx.CopyTo(px); vy.CopyTo(py); vz.CopyTo(pz);
                for (; lanes != 0; lanes &= lanes - 1)
                {
                    int k = N.BitOperations.TrailingZeroCount(lanes);
                    visit.At(first + x + k, px[k], py[k], pz[k], at[k]);
                }
            }
        }
    }

    /// <summary>
    /// Its blocks into the world's field, before that is flooded: the cells whose middle is in one. A wall a block thick, at any slant,
    /// so still parts one side's cells from the other's, and a doorway a block wide stays open for what light goes on through it.
    /// </summary>
    public void Put(SkyField f, in Transform3D from, byte own)
    {
        (SInt3 lo, SInt3 hi) = Reach(from);
        Walk(from, Most(lo, default), Least(hi, Last), 0, SkyField.SizeX, SkyField.SizeX * SkyField.SizeZ, new Putting(this, f, own));
    }

    static readonly SInt3 Last = new(SkyField.SizeX - 1, SkyField.SizeY - 1, SkyField.SizeZ - 1);
    static SInt3 Most(SInt3 a, SInt3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    static SInt3 Least(SInt3 a, SInt3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

    /// <summary>Whether a spot in its air is within <see cref="Lean"/> of the cell of one of its blocks below it: the ground is cut to the block's face, so nothing may be in the metre it is the middle of.</summary>
    bool Cut(float qx, float qy, float qz, int at)
    {
        // (Nearly all are not: the spot is well inside its cell.)
        float rx = qx + 0.5f + Lean, ry = qy + 0.5f + Lean, rz = qz + 0.5f + Lean;
        if (rx - MathF.Floor(rx) >= 2f * Lean && ry - MathF.Floor(ry) >= 2f * Lean && rz - MathF.Floor(rz) >= 2f * Lean) return false;
        int x = (int)MathF.Floor(qx + 0.5f - Lean) - _min.X, y = (int)MathF.Floor(qy + 0.5f - Lean) - _min.Y, z = (int)MathF.Floor(qz + 0.5f - Lean) - _min.Z;
        int by = at - Index(x, y, z);
        if (by == 0) return false; // (nearly all)
        int up = _size.X * _size.Z, dy = by / up, dz = (by - dy * up) / _size.X, dx = by - dy * up - dz * _size.X;
        for (int n = 1; n < 8; n++)
            if (_solid[at - (n & 1) * dx - ((n >> 1) & 1) * dy * up - (n >> 2) * dz * _size.X] != 0) return true;
        return false;
    }

    /// <summary>Whether a spot is in one of its blocks by more than <see cref="Lean"/> of the cell's low faces too.</summary>
    bool Deep(float qx, float qy, float qz)
    {
        int x = (int)MathF.Floor(qx + 0.5f - Lean) - _min.X, y = (int)MathF.Floor(qy + 0.5f - Lean) - _min.Y, z = (int)MathF.Floor(qz + 0.5f - Lean) - _min.Z;
        return _solid[Index(x, y, z)] != 0;
    }

    readonly struct Putting(StructureSky of, SkyField f, byte own) : IVisit
    {
        public void At(int i, float qx, float qy, float qz, int at)
        {
            if (of._solid[at] != 0)
            {
                // (Rock whose middle is at a block's very face was left there by what cut the ground: it is still rock.)
                if (f.Solid[i] == 0 || of.Deep(qx, qy, qz)) (f.Solid[i], f.Owner[i]) = (1, own);
            }
            else if ((f.Solid[i] | f.Owner[i]) == 0 && of.Cut(qx, qy, qz, at)) f.Owner[i] = own;
        }
    }

    /// <summary>
    /// Its light into the world's field, for what is in it and isn't its own blocks (sleepers, items, the dirt of its floor): each cell of air
    /// whose middle is in its box shows its answer there, if it has one (<see cref="Knows"/>). One in a wall, its own or not, goes on holding none, as the field's own do.
    /// </summary>
    public void Into(SkyField f, Transform3D from)
    {
        // Worked out by the metres it stands on, whichever of the field's those are, and kept: a sleeper walked on, it is only copied.
        var on = new SInt3(Mathf.FloorToInt(from.Origin.X), Mathf.FloorToInt(from.Origin.Y), Mathf.FloorToInt(from.Origin.Z));
        from.Origin -= new Vector3(on.X, on.Y, on.Z);
        (SInt3 lo, SInt3 hi) = Reach(from);
        (lo, hi) = (Most(lo, default(SInt3) - on), Least(hi, Last - on));
        if (lo.X > hi.X || lo.Y > hi.Y || lo.Z > hi.Z) return;
        if (_cast == null || _cast.From != from || Most(lo, _cast.Low) != lo || Least(hi, _cast.High) != hi)
        {
            SInt3 size = hi - lo + new SInt3(1, 1, 1);
            _cast = new Cast(from, lo, hi, new byte[size.X * size.Y * size.Z], new uint[size.X * size.Y * size.Z]);
            Walk(from, lo, hi, -(lo.Y * size.Z + lo.Z) * size.X - lo.X, size.X, size.X * size.Z, new Lighting(this, _cast, from.Basis.Orthonormalized()));
        }
        int row = _cast.High.X - _cast.Low.X + 1, layer = row * (_cast.High.Z - _cast.Low.Z + 1);
        Span<uint> shown = MemoryMarshal.Cast<byte, uint>(f.Shown.AsSpan());
        for (int y = lo.Y; y <= hi.Y; y++)
        for (int z = lo.Z; z <= hi.Z; z++)
        {
            int at = SkyField.Index(lo.X + on.X, y + on.Y, z + on.Z), i = (y - _cast.Low.Y) * layer + (z - _cast.Low.Z) * row + lo.X - _cast.Low.X;
            for (int n = hi.X - lo.X; n >= 0; n--, at++, i++)
                if (_cast.Shown[i] != 0 && f.Solid[at] == 0) (f.Open[at], shown[at]) = (_cast.Open[i], _cast.Shown[i]);
        }
    }

    /// <summary>Its light on the world's metres as it last stood on them: what the field gets in each from <paramref name="Low"/> to <paramref name="High"/>, 0 where it has no say: out of its box, or where none of its air is (<see cref="Knows"/>).</summary>
    sealed record Cast(Transform3D From, SInt3 Low, SInt3 High, byte[] Open, uint[] Shown);

    Cast _cast;

    readonly struct Lighting(StructureSky of, Cast cast, Basis turn) : IVisit
    {
        public void At(int i, float qx, float qy, float qz, int at)
        {
            if (of.Even(qx, qy, qz, out byte all)) // most are: out in the open, or in the dark
            {
                if (all == 0 && !of.Knows(qx, qy, qz)) return;
                (cast.Open[i], cast.Shown[i]) = (all, 0x80808000u | all);
                return;
            }
            byte open = of.Blend(qx, qy, qz, out float lit, out float wx, out float wy, out float wz);
            if (open == 0 && lit == 0f && !of.Knows(qx, qy, qz)) return;
            cast.Open[i] = open;
            cast.Shown[i] = (uint)MathF.Round(lit) | (uint)Way(turn.Row0.X * wx + turn.Row0.Y * wy + turn.Row0.Z * wz) << 8
                | (uint)Way(turn.Row1.X * wx + turn.Row1.Y * wy + turn.Row1.Z * wz) << 16 | (uint)Way(turn.Row2.X * wx + turn.Row2.Y * wy + turn.Row2.Z * wz) << 24;
            static byte Way(float along) => (byte)Math.Clamp((int)MathF.Round(along + 128f), 0, 255);
        }
    }

    /// <summary><see cref="Mean(float, float, float, out float, out float, out float, out float)"/> at a spot it answers for, whose eight cells are all in its box, four numbers at a time.</summary>
    byte Blend(float fx, float fy, float fz, out float lit, out float wx, out float wy, out float wz)
    {
        float bx = MathF.Floor(fx), by = MathF.Floor(fy), bz = MathF.Floor(fz);
        float x1 = fx - bx, y1 = fy - by, z1 = fz - bz, total = 0f, weight = 0f;
        int low = Index((int)bx - _min.X, (int)by - _min.Y, (int)bz - _min.Z), up = _size.X * _size.Z;
        Vector128<float> sum = Vector128<float>.Zero;
        ReadOnlySpan<uint> shown = MemoryMarshal.Cast<byte, uint>(_shown.AsSpan());
        for (int n = 0; n < 8; n++)
        {
            int at = low + (n & 1) + (n >> 1 & 1) * up + (n >> 2) * _size.X;
            if (_air[at] == 0) continue;
            float w = ((n & 1) != 0 ? x1 : 1f - x1) * ((n & 2) != 0 ? y1 : 1f - y1) * ((n & 4) != 0 ? z1 : 1f - z1);
            total += w * _open[at];
            weight += w;
            sum += Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(shown[at]).AsByte())).AsInt32()) * w;
        }
        if (weight <= 1e-4f) { lit = wx = wy = wz = 0f; return 0; }
        sum /= weight;
        (lit, wx, wy, wz) = (sum[0], sum[1] - 128f, sum[2] - 128f, sum[3] - 128f);
        return (byte)MathF.Round(total / weight);
    }

    /// <summary>Whether all eight cells about a spot it answers for are open sky, or all dark (or walls, of which <see cref="Mean"/> takes no note): it is then the same between them.</summary>
    bool Even(float fx, float fy, float fz, out byte all)
    {
        byte even = _even[Index((int)MathF.Floor(fx) - _min.X, (int)MathF.Floor(fy) - _min.Y, (int)MathF.Floor(fz) - _min.Z)];
        all = even == 0xff ? (byte)255 : (byte)0;
        return even != 0;
    }

    /// <summary>
    /// Whether any of its air is about a spot it answers for. Where there is none (a corner of the world's air between a wall's face and the ground, whose
    /// middle is in its cell of rock) it knows nothing of the light there, and what the world's field has stands: that saw its blocks too.
    /// </summary>
    bool Knows(float fx, float fy, float fz)
    {
        float bx = MathF.Floor(fx), by = MathF.Floor(fy), bz = MathF.Floor(fz), x1 = fx - bx, y1 = fy - by, z1 = fz - bz, weight = 0f;
        int low = Index((int)bx - _min.X, (int)by - _min.Y, (int)bz - _min.Z), up = _size.X * _size.Z;
        for (int n = 0; n < 8 && weight <= 1e-4f; n++)
            if (_air[low + (n & 1) + (n >> 1 & 1) * up + (n >> 2) * _size.X] != 0)
                weight += ((n & 1) != 0 ? x1 : 1f - x1) * ((n & 2) != 0 ? y1 : 1f - y1) * ((n & 4) != 0 ? z1 : 1f - z1);
        return weight > 1e-4f;
    }

    /// <summary>For each cell as the low one of eight: 0x0f all dark, 0xff all open sky, 0 neither.</summary>
    byte[] _even = Array.Empty<byte>();

    void Evens(byte[] sky)
    {
        int count = sky.Length, w = N.Vector<byte>.Count, up = _size.X * _size.Z;
        var (some, every) = (new byte[count], new byte[count]);
        _even = new byte[count];
        // Whether any of a cell and those after it is lit, and whether all are sky: along x, then z, then y.
        Fold(_open, some, 1, true); Fold(some, some, _size.X, true); Fold(some, some, up, true);
        Fold(sky, every, 1, false); Fold(every, every, _size.X, false); Fold(every, every, up, false);
        for (int i = 0; i < count; i++) _even[i] = some[i] == 0 ? (byte)0x0f : every[i] != 0 ? (byte)0xff : (byte)0;
        // (From a cell up: what is past the last one is never asked for.)
        void Fold(byte[] from, byte[] to, int step, bool or)
        {
            int i = 0;
            for (; i + step + w <= count; i += w) { var (a, b) = (new N.Vector<byte>(from, i), new N.Vector<byte>(from, i + step)); (or ? a | b : a & b).CopyTo(to, i); }
            for (; i + step < count; i++) to[i] = (byte)(or ? from[i] | from[i + step] : from[i] & from[i + step]);
            for (; i < count; i++) to[i] = from[i];
        }
    }
}

/// <summary>What stands round a structure in the world, and the light there, for <see cref="StructureSky.Flood"/>: the world's field, flooded with the structure's own blocks in it.</summary>
/// <param name="From">From the structure's metres to the field's cells.</param>
/// <param name="Own">Its number in <see cref="SkyField.Owner"/>: its own blocks there say nothing here, its own grid having them exactly.</param>
/// <param name="Land">The land's height at a place in the world, past the field.</param>
/// <param name="Rock">Finds where the world stops light in its cells.</param>
public sealed record SkyAround(SkyField Field, DayFlood Day, Transform3D From, byte Own, Func<double, double, float> Land, Nearby Rock)
{
    /// <summary>The structure's cells' middles in the field's, in plain numbers.</summary>
    public readonly struct Plain
    {
        readonly float _ax, _ay, _az, _bx, _by, _bz, _cx, _cy, _cz, _ox, _oy, _oz;
        public Plain(Transform3D from, SInt3 min, float cell)
        {
            Vector3 a = from.Basis.X * cell, b = from.Basis.Y * cell, c = from.Basis.Z * cell, o = from.Origin + a * min.X + b * min.Y + c * min.Z + Vector3.One * StructureSky.Lean;
            (_ax, _ay, _az, _bx, _by, _bz, _cx, _cy, _cz, _ox, _oy, _oz) = (a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z, o.X, o.Y, o.Z);
        }
        public float X(int x, int y, int z) => _ox + _ax * x + _bx * y + _cx * z;
        public float Y(int x, int y, int z) => _oy + _ay * x + _by * y + _cy * z;
        public float Z(int x, int y, int z) => _oz + _az * x + _bz * y + _cz * z;
    }

    /// <summary>Whether a spot past the field is over the land, as <see cref="SkyLight.Openness"/> has it.</summary>
    public bool Over(float x, float y, float z) => y + Field.MinY >= Land(x + Field.MinX, z + Field.MinZ) - 4f;

    /// <summary>The light in a metre under a roof, turned into the structure's frame; false where there is none.</summary>
    public bool Lit(int i, out DayFlood.Inlet light)
    {
        light = default;
        if (!Day.Lit(i, out light)) return false;
        // What travels each way along the structure's axes: by the share of it along each of the world's.
        Span<float> l = stackalloc float[8], own = stackalloc float[8];
        light.Light.CopyTo(l);
        own.Clear();
        for (int k = 0; k < DayFlood.Ways; k++)
        {
            Vector3 way = From.Basis[k / 2] * (k % 2 == 0 ? 1f : -1f);
            for (int a = 0; a < 3; a++) own[k] += way[a] * way[a] * l[a * 2 + (way[a] >= 0f ? 0 : 1)];
        }
        light = light with { Light = Vector256.Create<float>(own) };
        return true;
    }
}
