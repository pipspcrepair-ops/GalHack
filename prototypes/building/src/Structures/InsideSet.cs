using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace GalHack.Structures;

/// <summary>
/// What is inside a structure, the one answer for whoever asks: whose child a thing is, its gravity, what a craft may park on, what a
/// wreck drifts with. A cell is inside if the structure has anything under it in its column, up to the structure's top (a cabin, a bay to
/// the end of its floor, an open deck, a ledge), or if air can't reach it along its own level from the structure's edge (a yard walled
/// round bare ground). It goes by the structure as built (owner, 25 Nov): what harm destroyed still counts, so a roof blown off or a
/// hole in a deck changes nothing, and a placed force field counts as a wall whether it is up or not. Air's rooms are their own
/// (<see cref="Rooms"/>).
///
/// Nothing is worked out ahead, however big the structure: a column is read from its chunks, each one's counted once until a cell of it
/// changes (<see cref="Chunk.Counted"/>), and a level's walled yards are found when first asked for and kept until that level changes.
/// </summary>
public sealed class InsideSet
{
    readonly Structure _s;
    /// <summary>What harm destroyed. Not saved yet, so it is lost on a reload, as <c>VesselHits.Fallen</c> is: both go into one record with the compact save (T3.3b).</summary>
    readonly Marks _lost = new();
    readonly Marks _sheets = new();
    readonly List<ForceField> _fields = new();
    readonly Dictionary<int, Level> _levels = new();
    int _version = -1;
    long? _place;
    Int3 _min, _max;

    internal InsideSet(Structure s) => _s = s;

    /// <summary>
    /// What finds a level's yards is compiled with the first set there is, as a world loads, by finding those of one bare row: left to its
    /// first use it took 4 to 5 ms of the tick in which somebody first stepped past a deck's edge.
    /// </summary>
    static InsideSet()
    {
        RuntimeHelpers.PrepareMethod(typeof(Level).GetConstructors()[0].MethodHandle);
        Level.Reach(new ulong[1], 1, 1);
    }

    /// <summary>How many cells harm destroyed that still count as standing.</summary>
    public int Lost => _lost.Chunks.Values.Sum(c => c.Count);

    /// <summary>The smallest and largest cell anything inside can be in: its blocks', what harm destroyed, its fields'.</summary>
    public (Int3 Min, Int3 Max) Box
    {
        get
        {
            Refresh();
            return (_min, _max);
        }
    }

    /// <summary>Is a cell inside? One the structure itself fills is as the cells over it are: inside if there is something of it below.</summary>
    public bool Has(Int3 p)
    {
        if (_s.Count == 0) return false;
        Refresh();
        if (p.X < _min.X || p.Y < _min.Y || p.Z < _min.Z || p.X > _max.X || p.Y > _max.Y || p.Z > _max.Z) return false;
        return Over(p) || LevelAt(p.Y).Holds(p.X, p.Z);
    }

    /// <summary>Is a point (structure frame, metres) inside? In a cell with a block and nothing under it, it is if it is over some of that block: on a deck's edge of half blocks, not under a belly's slope.</summary>
    public bool Has(Vector3 local)
    {
        Vector3 at = local / _s.Grid.CellSize;
        Int3 c = Int3.Round(at);
        if (Has(c)) return true;
        if (!_s.Has(c)) return false;
        for (float y = at.Y; y > c.Y - 0.5f; y -= 0.125f)
            if (_s.SolidAt(at with { Y = y })) return true;
        return false;
    }

    /// <summary>Is a point (structure frame, metres) inside, or within <paramref name="margin"/> metres of what is?</summary>
    public bool Near(Vector3 local, float margin)
    {
        if (Has(local)) return true;
        Vector3 at = local / _s.Grid.CellSize, r = new(margin / _s.Grid.CellSize);
        Int3 lo = Int3.Round(at - r), hi = Int3.Round(at + r);
        for (int y = lo.Y; y <= hi.Y; y++)
            for (int z = lo.Z; z <= hi.Z; z++)
                for (int x = lo.X; x <= hi.X; x++)
                {
                    var c = new Int3(x, y, z);
                    Vector3 off = Vector3.Max(Vector3.Abs(at - c.ToVector3()) - new Vector3(0.5f), Vector3.Zero);
                    if (off.LengthSquared() <= r.X * r.X && Has(c)) return true;
                }
        return false;
    }

    /// <summary>Is a cell inside with something of the structure over it? By what stands now: rain falls through a hole in the roof, whatever <see cref="Has(Int3)"/> says.</summary>
    public bool Roofed(Int3 p)
    {
        if (!Has(p)) return false;
        Int3 at = Structure.ChunkOf(p);
        for (int top = Structure.ChunkOf(_max).Y; at.Y <= top; at += Int3.UnitY)
            if (_s.Chunks.TryGetValue(at, out Chunk c) && Taken(c).High[Column(p)] > (at.Y == p.Y >> Chunk.Bits ? p.Y & Chunk.Mask : -1)) return true;
        return false;
    }

    /// <summary>Is a point (structure frame, metres) inside with something of the structure over it?</summary>
    public bool Roofed(Vector3 local) => _s.Count > 0 && Roofed(Int3.Round(local / _s.Grid.CellSize));

    // ---- Told by the structure ------------------------------------------------------------------------------------------------------

    /// <summary>Harm destroyed what stood in a cell: it still counts.</summary>
    internal void Lose(Int3 p) => _lost.Add(p);

    /// <summary>Something stands in a cell again: from now it counts for itself.</summary>
    internal void Fill(Int3 p) => _lost.Remove(p);

    /// <summary>
    /// A part of it went to a structure of its own. What harm destroyed goes with the one whose blocks are nearer, a chunk at a time; it
    /// stays with both where both are as near (the wound between them): a bow shot away leaves no ghost of itself inside the stern.
    /// </summary>
    internal void Cut(Structure went)
    {
        foreach (Int3 at in _lost.Chunks.Keys.ToList())
        {
            int its = Away(went, at);
            if (its > 0 && _s.Chunks.ContainsKey(at)) continue;
            int mine = Away(_s, at);
            if (its <= mine) went.Inside._lost.Chunks[at] = _lost.Chunks[at].Copy();
            if (its >= mine) continue;
            _lost.Chunks.Remove(at);
            Forget(at.Y << Chunk.Bits, (at.Y << Chunk.Bits) + Chunk.Mask);
            _version = -1; // (its bounds)
        }
    }

    /// <summary>How many chunks off a structure's nearest one is.</summary>
    static int Away(Structure s, Int3 at)
    {
        if (s.Chunks.ContainsKey(at)) return 0;
        int near = int.MaxValue;
        foreach (Int3 k in s.Chunks.Keys) near = Math.Min(near, Math.Max(Math.Abs(k.X - at.X), Math.Max(Math.Abs(k.Y - at.Y), Math.Abs(k.Z - at.Z))));
        return near;
    }

    // ---- What counts as standing ----------------------------------------------------------------------------------------------------

    /// <summary>Brings what is kept up to date with the structure's edits: only the levels they touched are forgotten.</summary>
    void Refresh()
    {
        if (_version == _s.Version) return;
        _version = _s.Version;
        if (_levels.Count > 0)
        {
            if (_s.Changes.Since(ref _place) is not { } changes) _levels.Clear();
            else
                foreach (CellChange c in changes)
                    if (c.Was.IsEmpty != c.Now.IsEmpty && !_lost.Has(c.Cell)) _levels.Remove(c.Cell.Y);
        }
        if (!_fields.SequenceEqual(_s.Fields)) Fields();
        (_min, _max) = _s.Bounds();
        _lost.Widen(ref _min, ref _max);
        _sheets.Widen(ref _min, ref _max);
    }

    /// <summary>The placed fields changed. One gone because harm took an emitter still counts, like the emitter.</summary>
    void Fields()
    {
        foreach (ForceField f in _fields.Except(_s.Fields))
        {
            if (Enumerable.Range(0, 4).Any(i => _lost.Has(f.Corner(i)))) foreach (Int3 c in f.Cells()) { if (!_s.Has(c)) _lost.Add(c); }
            else Forget(f.Min.Y, f.Max.Y);
        }
        foreach (ForceField f in _s.Fields.Except(_fields)) Forget(f.Min.Y, f.Max.Y);
        _fields.Clear();
        _fields.AddRange(_s.Fields);
        _sheets.Chunks.Clear();
        foreach (ForceField f in _fields) foreach (Int3 c in f.Cells()) _sheets.Add(c);
    }

    void Forget(int from, int to)
    {
        if (_levels.Count > 0) for (int y = from; y <= to; y++) _levels.Remove(y);
    }

    /// <summary>Is there anything of it under a cell, in its column?</summary>
    bool Over(Int3 p)
    {
        Int3 at = Structure.ChunkOf(p);
        int column = Column(p), under = p.Y & Chunk.Mask;
        for (int last = _min.Y >> Chunk.Bits; at.Y >= last; at -= Int3.UnitY, under = Chunk.Size)
        {
            if (_s.Chunks.TryGetValue(at, out Chunk c) && Taken(c).Low[column] < under) return true;
            if (_lost.Chunks.TryGetValue(at, out Cells lost) && lost.Low[column] < under) return true;
            if (_sheets.Chunks.TryGetValue(at, out Cells sheet) && sheet.Low[column] < under) return true;
        }
        return false;
    }

    static int Column(Int3 p) => (p.X & Chunk.Mask) | (p.Z & Chunk.Mask) << Chunk.Bits;

    static Cells Taken(Chunk c) => c.Counted(0, static (chunk, _) => new Cells(chunk.Filled));

    // ---- Walled yards ---------------------------------------------------------------------------------------------------------------

    Level LevelAt(int y)
    {
        if (_levels.TryGetValue(y, out Level level)) return level;
        if (_levels.Count == 0) _s.Changes.Since(ref _place); // (from here on: what changed before is in it)
        return _levels[y] = new Level(this, y);
    }

    /// <summary>
    /// The cells of one level that air can't reach from its edge, moving along it. A row of cells is a run of bits, so a level costs its
    /// rows, not its cells.
    /// </summary>
    sealed class Level
    {
        readonly int _x, _z, _words, _rows;
        readonly ulong[] _held; // null: none

        public bool Holds(int x, int z)
        {
            if (_held == null || (x -= _x) < 0 || (z -= _z) < 0 || x >= _words * 64 || z >= _rows) return false;
            return (_held[z * _words + (x >> 6)] >> (x & 63) & 1) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (compiled once, not again in play)
        public Level(InsideSet set, int y)
        {
            Int3 lo = Structure.ChunkOf(set._min), hi = Structure.ChunkOf(set._max);
            (_x, _z) = (lo.X << Chunk.Bits, lo.Z << Chunk.Bits);
            _words = (hi.X - lo.X >> 2) + 1;
            _rows = hi.Z - lo.Z + 1 << Chunk.Bits;
            var air = new ulong[_words * _rows];
            Array.Fill(air, ulong.MaxValue);
            for (int cz = lo.Z; cz <= hi.Z; cz++)
                for (int cx = lo.X; cx <= hi.X; cx++)
                {
                    var at = new Int3(cx, y >> Chunk.Bits, cz);
                    if (set._s.Chunks.TryGetValue(at, out Chunk c)) Wall(Taken(c));
                    if (set._lost.Chunks.TryGetValue(at, out Cells lost)) Wall(lost);
                    if (set._sheets.Chunks.TryGetValue(at, out Cells sheet)) Wall(sheet);

                    void Wall(Cells cells)
                    {
                        int word = (cz - lo.Z << Chunk.Bits) * _words + (cx - lo.X >> 2), shift = (cx - lo.X & 3) << Chunk.Bits;
                        for (int z = 0; z < Chunk.Size; z++) air[word + z * _words] &= ~((ulong)cells.Row(y & Chunk.Mask, z) << shift);
                    }
                }
            if (Reach(air, _words, _rows)) _held = air;
        }

        /// <summary>Takes from the level's air what its edge reaches; false if none is left.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal static bool Reach(ulong[] air, int words, int rows)
        {
            var open = new ulong[air.Length];
            var next = new Queue<int>(Enumerable.Range(0, rows));
            var queued = new bool[rows];
            Array.Fill(queued, true);
            while (next.TryDequeue(out int z))
            {
                queued[z] = false;
                bool more = false, edge = z == 0 || z == rows - 1;
                int row = z * words;
                // Along the row both ways, a word at a time, from what is open in it, beside it and at its ends.
                ulong from = 1; // (the edge)
                for (int w = 0; w < words; w++)
                {
                    ulong was = open[row + w], a = air[row + w], o = was | from;
                    if (edge) o = a;
                    else o |= open[row + w - words] | open[row + w + words];
                    o &= a;
                    for (int k = 1; k < 64; k <<= 1) { o |= a & o << k; a &= a << k; }
                    from = o >> 63;
                    if (o != was) (open[row + w], more) = (o, true);
                }
                from = 1ul << 63;
                for (int w = words - 1; w >= 0; w--)
                {
                    ulong was = open[row + w], a = air[row + w], o = (was | from) & a;
                    for (int k = 1; k < 64; k <<= 1) { o |= a & o >> k; a &= a >> k; }
                    from = o << 63;
                    if (o != was) (open[row + w], more) = (o, true);
                }
                if (!more) continue;
                if (z > 0 && !queued[z - 1]) { queued[z - 1] = true; next.Enqueue(z - 1); }
                if (z < rows - 1 && !queued[z + 1]) { queued[z + 1] = true; next.Enqueue(z + 1); }
            }
            bool left = false;
            for (int i = 0; i < air.Length; i++) left |= (air[i] &= ~open[i]) != 0;
            return left;
        }
    }

    // ---- Cells by chunk -------------------------------------------------------------------------------------------------------------

    /// <summary>Which cells of a chunk are taken: a number for each row along X, and each column's lowest (16: none) and highest (-1).</summary>
    sealed class Cells
    {
        const int Columns = Chunk.Size * Chunk.Size;
        readonly ushort[] _rows = new ushort[Columns];
        public readonly byte[] Low = new byte[Columns];
        public readonly sbyte[] High = new sbyte[Columns];
        public int Count;
        (Int3 Min, Int3 Max)? _box;

        public Cells()
        {
            Array.Fill(Low, (byte)Chunk.Size);
            Array.Fill(High, (sbyte)-1);
        }

        /// <summary>From a chunk's cells, which come lowest first in each column (<see cref="Chunk.Filled"/>).</summary>
        public Cells(ushort[] filled) : this()
        {
            foreach (ushort i in filled)
            {
                int x = i & Chunk.Mask, y = i >> Chunk.Bits & Chunk.Mask, row = i >> 2 * Chunk.Bits << Chunk.Bits;
                _rows[row | y] |= (ushort)(1 << x);
                if (Low[row | x] == Chunk.Size) Low[row | x] = (byte)y;
                High[row | x] = (sbyte)y;
            }
            Count = filled.Length;
        }

        public Cells Copy()
        {
            var copy = new Cells { Count = Count };
            _rows.CopyTo(copy._rows, 0);
            Low.CopyTo(copy.Low, 0);
            High.CopyTo(copy.High, 0);
            return copy;
        }

        /// <summary>Its smallest and largest cell, from the chunk's first.</summary>
        public (Int3 Min, Int3 Max) Box => _box ??= Bounds();

        (Int3, Int3) Bounds()
        {
            Int3 min = new(Chunk.Size, Chunk.Size, Chunk.Size), max = new(-1, -1, -1);
            for (int i = 0; i < Columns; i++)
                if (High[i] >= 0)
                    (min, max) = (Int3.Min(min, new Int3(i & Chunk.Mask, Low[i], i >> Chunk.Bits)), Int3.Max(max, new Int3(i & Chunk.Mask, High[i], i >> Chunk.Bits)));
            return (min, max);
        }

        static int RowOf(Int3 p) => (p.Y & Chunk.Mask) | (p.Z & Chunk.Mask) << Chunk.Bits;

        public ushort Row(int y, int z) => _rows[y | z << Chunk.Bits];

        public bool Has(Int3 p) => (_rows[RowOf(p)] >> (p.X & Chunk.Mask) & 1) != 0;

        public void Add(Int3 p)
        {
            if (Has(p)) return;
            int y = p.Y & Chunk.Mask, column = Column(p);
            _rows[RowOf(p)] |= (ushort)(1 << (p.X & Chunk.Mask));
            Low[column] = Math.Min(Low[column], (byte)y);
            High[column] = Math.Max(High[column], (sbyte)y);
            Count++;
            _box = null;
        }

        public void Remove(Int3 p)
        {
            if (!Has(p)) return;
            _rows[RowOf(p)] &= (ushort)~(1 << (p.X & Chunk.Mask));
            Count--;
            _box = null;
            int column = Column(p);
            (Low[column], High[column]) = (Chunk.Size, -1);
            for (int y = Chunk.Mask; y >= 0; y--)
                if (Has(p.With(1, y))) (Low[column], High[column]) = ((byte)y, Math.Max(High[column], (sbyte)y));
        }
    }

    /// <summary>Cells that count though no block stands in them.</summary>
    sealed class Marks
    {
        public readonly Dictionary<Int3, Cells> Chunks = new();

        public bool Has(Int3 p) => Chunks.TryGetValue(Structure.ChunkOf(p), out Cells c) && c.Has(p);

        public void Add(Int3 p)
        {
            Int3 at = Structure.ChunkOf(p);
            if (!Chunks.TryGetValue(at, out Cells c)) Chunks[at] = c = new Cells();
            c.Add(p);
        }

        public void Remove(Int3 p)
        {
            Int3 at = Structure.ChunkOf(p);
            if (!Chunks.TryGetValue(at, out Cells c)) return;
            c.Remove(p);
            if (c.Count == 0) Chunks.Remove(at);
        }

        /// <summary>Grows a box to hold them all.</summary>
        public void Widen(ref Int3 min, ref Int3 max)
        {
            foreach (var (at, cells) in Chunks)
                (min, max) = (Int3.Min(min, Structure.ChunkOrigin(at) + cells.Box.Min), Int3.Max(max, Structure.ChunkOrigin(at) + cells.Box.Max));
        }
    }
}
