using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace GalHack.Structures;

/// <summary>
/// Which blocks hold together. Two blocks are joined when both touch their shared face. A
/// section that loses its path to the core breaks away as an unowned wreck: a new structure that
/// takes the blocks (with their damage and paint) and its share of the cargo. Nothing vanishes.
/// There is deliberately no stress or load simulation.
/// </summary>
public static class Connectivity
{
    public static HashSet<Int3> Reachable(Structure s, Int3 start, Int3? without = null) =>
        Reachable(s, start, without is Int3 w && s.TryGetBlock(w, out Int3 anchor, out Block b) ? new HashSet<Int3>(s.CellsOf(anchor, b)) : null);

    /// <summary>The cells joined to <paramref name="start"/>, as if the cells in <paramref name="without"/> were empty.</summary>
    public static HashSet<Int3> Reachable(Structure s, Int3 start, HashSet<Int3> without)
    {
        var seen = new HashSet<Int3>();
        if (!s.Has(start) || without != null && without.Contains(start)) return seen;
        var queue = new Queue<Int3>();
        seen.Add(start);
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            Int3 p = queue.Dequeue();
            foreach (Dir d in Dirs.All)
            {
                Int3 n = p + d.Vec();
                if (without != null && without.Contains(n) || seen.Contains(n) || !s.Joined(p, d)) continue;
                seen.Add(n);
                queue.Enqueue(n);
            }
        }
        return seen;
    }

    /// <summary>How many blocks would lose their core if the block at <paramref name="removed"/> went.</summary>
    public static int CutOffWithout(Structure s, Int3 removed)
    {
        if (!s.TryGetBlock(removed, out Int3 anchor, out Block block)) return 0;
        if (s.Core is not Int3 core || core == anchor) return s.BlockCount - 1;

        // A one-cell block joined to one neighbour or none is a leaf: removing it cuts nothing off.
        if (!s.TypeOf(block).Multi && Dirs.All.Count(d => s.Joined(anchor, d)) <= 1) return 0;
        HashSet<Int3> kept = Reachable(s, core, removed);
        return s.BlockCount - 1 - (s.MultiCellBlocks == 0 ? kept.Count : kept.Count(c => !s.Get(c).IsFiller));
    }

    /// <summary>
    /// What holds together within one chunk, and through which of its faces with the next. Kept by the chunk till a cell of it changes (<see cref="Chunk.Counted"/>), so what a
    /// hit cuts loose is asked of the chunks it hit and of how the rest hang together, never cell by cell through the whole hull: of 46,000 blocks struck at both ends that was 18 ms.
    /// </summary>
    sealed class Groups
    {
        /// <summary>The group each cell is in, by its index, numbered from 1 in the order of their first cells; 0 where it is empty.</summary>
        public readonly ushort[] Of = new ushort[Chunk.Volume];

        /// <summary>How many cells each has, and its first, by its number less one.</summary>
        public int[] Cells;
        public ushort[] First;

        /// <summary>The chunk next to it along +x, +y and +z as it was when it was last asked, and the groups of the two that are joined there.</summary>
        public readonly (Groups Next, (ushort Mine, ushort Its)[] Joined)[] Over = new (Groups, (ushort, ushort)[])[3];
    }

    static int Root(int[] into, int i)
    {
        while (into[i] != i) i = into[i] = into[into[i]];
        return i;
    }

    /// <summary>Every cell of a chunk with the one before it along each axis: two that are joined are in one group, the lower of theirs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (compiled once: again in play, a walk here held an edit 11 ms)
    static Groups Grouped(Chunk chunk, Structure s)
    {
        var g = new Groups();
        ushort[] filled = chunk.Filled;
        var into = new int[filled.Length + 1];
        int made = 0;
        foreach (ushort i in filled)
        {
            ref readonly Block here = ref chunk.Cells[i];
            int mine = 0;
            for (int axis = 0, step = 1; axis < 3; axis++, step <<= Chunk.Bits)
            {
                if ((i >> (axis * Chunk.Bits) & Chunk.Mask) == 0 || g.Of[i - step] == 0 || !s.Joined(chunk.Cells[i - step], here, Dirs.FromAxis(axis, 1))) continue;
                int its = Root(into, g.Of[i - step]);
                if (mine == 0) mine = its;
                else if (its != mine)
                {
                    int low = Math.Min(its, mine);
                    into[Math.Max(its, mine)] = low;
                    mine = low;
                }
            }
            if (mine == 0)
            {
                mine = ++made;
                into[mine] = mine;
            }
            g.Of[i] = (ushort)mine;
        }
        // Numbered anew without those that met another: each one's first cell comes before any other of it.
        var number = new ushort[made + 1];
        var cells = new List<int>();
        var first = new List<ushort>();
        foreach (ushort i in filled)
        {
            int root = Root(into, g.Of[i]);
            if (number[root] == 0)
            {
                number[root] = (ushort)(cells.Count + 1);
                cells.Add(0);
                first.Add(i);
            }
            cells[number[root] - 1]++;
            g.Of[i] = number[root];
        }
        (g.Cells, g.First) = (cells.ToArray(), first.ToArray());
        return g;
    }

    /// <summary>The groups of a chunk and of the next along an axis that are joined through the face between them, each pair once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static (ushort Mine, ushort Its)[] Across(Structure s, Chunk chunk, Groups mine, Chunk next, Groups its, int axis)
    {
        if (mine.Over[axis] is { Joined: { } known } over && over.Next == its) return known;
        var joined = new List<(ushort, ushort)>();
        int step = 1 << (axis * Chunk.Bits), u = 1 << ((axis + 1) % 3 * Chunk.Bits), v = 1 << ((axis + 2) % 3 * Chunk.Bits);
        for (int a = 0; a < Chunk.Size; a++) for (int b = 0; b < Chunk.Size; b++)
        {
            int to = a * u + b * v, from = to + Chunk.Mask * step;
            if (mine.Of[from] == 0 || its.Of[to] == 0) continue;
            (ushort, ushort) pair = (mine.Of[from], its.Of[to]);
            if (!joined.Contains(pair) && s.Joined(chunk.Cells[from], next.Cells[to], Dirs.FromAxis(axis, 1))) joined.Add(pair);
        }
        (ushort, ushort)[] all = joined.ToArray();
        mine.Over[axis] = (its, all);
        return all;
    }

    /// <summary>One piece of a structure: its groups in each chunk it is in, how many cells it has, and the first of them.</summary>
    sealed class Piece
    {
        public readonly List<(Int3 Key, Chunk Chunk, Groups Groups, int Group)> In = new();
        public int Count;
        public Int3 First;

        public bool Has(Int3 cell)
        {
            Int3 key = Structure.ChunkOf(cell);
            int i = Chunk.Index(cell.X, cell.Y, cell.Z);
            return In.Exists(p => p.Key == key && p.Groups.Of[i] == p.Group);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (compiled once: again in play, it held a strike's tick for 8 ms)
        public List<Int3> Cells()
        {
            var cells = new List<Int3>(Count);
            for (int from = 0, to; from < In.Count; from = to) // (a chunk's groups stand one after another)
            {
                var (key, chunk, groups, _) = In[from];
                var mine = new bool[groups.Cells.Length + 1];
                for (to = from; to < In.Count && In[to].Key == key; to++) mine[In[to].Group] = true;
                Int3 origin = Structure.ChunkOrigin(key);
                foreach (ushort i in chunk.Filled)
                    if (mine[groups.Of[i]]) cells.Add(origin + Chunk.At(i));
            }
            return cells;
        }
    }

    /// <summary>The pieces a structure is in, largest first, those of a size by their first cells (so one structure's are the same in every game).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static List<Piece> Parted(Structure s)
    {
        var chunks = new List<(Int3 Key, Chunk Chunk, Groups Groups, int From)>();
        var at = new Dictionary<Int3, int>();
        int groups = 0;
        foreach (var (key, chunk) in s.Chunks)
        {
            if (chunk.Count == 0) continue;
            Groups own = chunk.Counted(s, Grouped);
            at[key] = chunks.Count;
            chunks.Add((key, chunk, own, groups));
            groups += own.Cells.Length;
        }
        var into = new int[groups];
        for (int i = 0; i < groups; i++) into[i] = i;
        foreach (var (key, chunk, own, from) in chunks)
            for (int axis = 0; axis < 3; axis++)
            {
                if (!at.TryGetValue(key + Dirs.FromAxis(axis, 1).Vec(), out int next)) continue;
                var (_, there, its, to) = chunks[next];
                foreach (var (a, b) in Across(s, chunk, own, there, its, axis)) into[Root(into, from + a - 1)] = Root(into, to + b - 1);
            }
        var pieces = new Dictionary<int, Piece>();
        foreach (var (key, chunk, own, from) in chunks)
            for (int g = 0; g < own.Cells.Length; g++)
            {
                Int3 first = Structure.ChunkOrigin(key) + Chunk.At(own.First[g]);
                int root = Root(into, from + g);
                if (!pieces.TryGetValue(root, out Piece p)) pieces[root] = p = new Piece { First = first };
                p.In.Add((key, chunk, own, g + 1));
                p.Count += own.Cells[g];
                if (Before(first, p.First)) p.First = first;
            }
        var all = pieces.Values.ToList();
        all.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : a.First == b.First ? 0 : Before(a.First, b.First) ? -1 : 1);
        return all;
    }

    static bool Before(Int3 a, Int3 b) => (a.Z, a.Y, a.X).CompareTo((b.Z, b.Y, b.X)) < 0;

    /// <summary>The structure's separate pieces, largest first.</summary>
    public static List<List<Int3>> Pieces(Structure s) => Parted(s).Select(p => p.Cells()).ToList();

    /// <summary>Has every chunk of it asked what holds together in it, ahead of play (a worker's), so that the first block it loses is asked round the hole alone.</summary>
    public static void Know(Structure s) => Parted(s);

    /// <summary>
    /// Moves every section that is not attached to the core into a wreck of its own and returns
    /// the wrecks, largest first. Without a core (it was destroyed) the largest piece stays as this structure.
    /// </summary>
    public static List<Structure> SplitOff(Structure s)
    {
        var wrecks = new List<Structure>();
        List<Piece> pieces = Parted(s);
        if (pieces.Count <= 1) return wrecks;
        Piece stays = s.Core is Int3 core ? pieces.Find(p => p.Has(core)) ?? pieces[0] : pieces[0];

        double cargo = s.CargoMass;
        double capacityBefore = cargo > 0 ? RawStorage(s, s.Blocks().Select(x => x.pos)) : 0;
        int n = 1;
        foreach (List<Int3> piece in pieces.Where(p => p != stays).Select(p => p.Cells()).ToList()) // (all before the first goes: their groups are of the chunks as they are)
        {
            double share = capacityBefore > 0 ? cargo * RawStorage(s, piece) / capacityBefore : 0;
            Structure wreck = Extract(s, piece, $"{s.Name} wreck {n++}");
            wreck.CargoMass = share;
            s.CargoMass -= share;
            wrecks.Add(wreck);
        }
        return wrecks;
    }

    /// <summary>Moves blocks into a new structure (no core, so no claim) at the same grid coordinates, keeping damage, state, paint and each one's own record (<see cref="BlockRecord"/>: a cryopod cut away keeps its ID, a locker its owner and what it holds, a light its settings).</summary>
    public static Structure Extract(Structure s, IEnumerable<Int3> cells, string name)
    {
        var wreck = new Structure(s.Catalogue) { Name = name, Mode = s.Mode, GravityOn = s.GravityOn };
        foreach (Int3 p in cells)
        {
            // A block spanning several cells moves whole with its anchor: its fillers are written with it.
            if (!s.TryGet(p, out Block b) || b.IsFiller) continue;
            foreach (Dir d in Dirs.All)
            {
                ushort slot = b.Paint[d];
                if (slot != 0) b.Paint[d] = wreck.Palette.Intern(s.Palette[slot], s.Palette.NameOf(slot));
            }
            wreck.Set(p, b);
            wreck.SetRecord(p, s.RecordAt(p));
            s.SetRecord(p, default); // moved, not lost: what it holds goes with it, never let go here
            s.Clear(p);
        }
        // The holes shot in what glass went, or was beside it, go with it; those of what stays, stay.
        foreach (var (p, was) in s.ShatteredCells) wreck.Remember(p, was);
        wreck.ForgetLone();
        s.ForgetLone();
        s.Inside.Cut(wreck);
        // A force field goes with the piece that has all four of its corners. Its corners on two pieces, each has it, short of a corner:
        // it ends on both, its emitters with it, as it does where a corner is destroyed (the game's to run).
        foreach (ForceField f in s.Fields.ToArray())
        {
            int went = 0;
            for (int i = 0; i < 4; i++) if (wreck.Has(f.Corner(i))) went++;
            if (went == 4) s.Fields.Remove(f);
            if (went > 0) wreck.Fields.Add(went == 4 ? f : new ForceField(f.Min, f.Max, f.Axis, f.Tier));
        }
        return wreck;
    }

    static double RawStorage(Structure s, IEnumerable<Int3> cells)
    {
        double total = 0;
        foreach (Int3 p in cells)
            if (s.TryGet(p, out Block b) && !b.IsFiller && s.TypeOf(b).IsContainer)
                total += s.TypeOf(b).Storage;
        return total;
    }
}
