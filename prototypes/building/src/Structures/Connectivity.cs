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

    /// <summary>The structure's separate pieces, largest first.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static List<List<Int3>> Pieces(Structure s)
    {
        Dictionary<Int3, bool[]> seen = s.Chunks.ToDictionary(c => c.Key, _ => new bool[Chunk.Volume]);
        var pieces = new List<List<Int3>>();
        foreach (var (from, _) in s.Cells())
        {
            bool[] there = seen[Structure.ChunkOf(from)];
            int first = Chunk.Index(from.X, from.Y, from.Z);
            if (there[first]) continue;
            there[first] = true;
            var piece = new List<Int3> { from };
            for (int k = 0; k < piece.Count; k++)
            {
                Int3 p = piece[k], key = Structure.ChunkOf(p);
                Chunk chunk = s.Chunks[key];
                bool[] known = seen[key];
                ref readonly Block here = ref chunk.Cells[Chunk.Index(p.X, p.Y, p.Z)];
                foreach (Dir d in Dirs.All)
                {
                    Int3 n = p + d.Vec(), to = Structure.ChunkOf(n);
                    (Chunk c, bool[] been) = (chunk, known);
                    if (to != key && !(s.Chunks.TryGetValue(to, out c) && seen.TryGetValue(to, out been))) continue;
                    int i = Chunk.Index(n.X, n.Y, n.Z);
                    if (been[i] || c.Cells[i].IsEmpty || !s.Joined(here, c.Cells[i], d)) continue;
                    been[i] = true;
                    piece.Add(n);
                }
            }
            pieces.Add(piece);
        }
        pieces.Sort((a, b) => b.Count.CompareTo(a.Count));
        return pieces;
    }

    /// <summary>
    /// Moves every section that is not attached to the core into a wreck of its own and returns
    /// the wrecks. Without a core (it was destroyed) the largest piece stays as this structure.
    /// What has not changed since the last look still holds together, so only round what has is looked at (<see cref="Loose"/>).
    /// </summary>
    public static List<Structure> SplitOff(Structure s)
    {
        var wrecks = new List<Structure>();
        List<CellChange> changes = s.Changes.Since(ref s.Whole);
        if (s.Count == 0) return wrecks;
        List<List<Int3>> detached = Loose(s, changes);
        if (detached.Count == 0) return wrecks;

        double capacityBefore = RawStorage(s, s.Blocks().Select(x => x.pos));
        double cargo = s.CargoMass;
        int n = 1;
        foreach (List<Int3> piece in detached)
        {
            double share = capacityBefore > 0 ? cargo * RawStorage(s, piece) / capacityBefore : 0;
            Structure wreck = Extract(s, piece, $"{s.Name} wreck {n++}");
            wreck.CargoMass = share;
            s.CargoMass -= share;
            wrecks.Add(wreck);
        }
        s.Changes.Since(ref s.Whole); // (what it just lost was whole pieces: the rest holds together as it was)
        return wrecks;
    }

    /// <summary>One way out from a change: the cells it has reached, and those it has still to go on from.</summary>
    sealed class Walk
    {
        public List<Int3> Cells = new();
        public Queue<Int3> Edge = new();
        public Walk Into;
        public int Order;
        public Walk Whole { get { Walk w = this; while (w.Into != null) w = w.Into; return w; } }
    }

    /// <summary>
    /// The pieces not attached to the core (with no core, to the largest piece), largest first, in a structure that held together before
    /// these <paramref name="changes"/> (null: nothing is known of it, and it is all walked). Walked outward from each cell left standing
    /// at a change, all the walks a cell each in turn: two that meet are one piece, one that runs out is a whole piece, and when a
    /// single walk is left going it is the piece that stays (every piece stands at a change, and no other is still unfinished), so
    /// nothing more of it is walked. A block out of a solid wall costs the few cells round the hole; a piece cut loose, twice its own cells;
    /// the worst, a ring cut open, one walk of the ring.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] // (compiled once: again in play, it held an edit 11 ms)
    static List<List<Int3>> Loose(Structure s, List<CellChange> changes)
    {
        var none = new List<List<Int3>>();
        var of = new Dictionary<Int3, Walk>();
        var walks = new List<Walk>();
        void Begin(Int3 p)
        {
            if (of.ContainsKey(p) || !s.Has(p)) return;
            var w = new Walk { Order = walks.Count };
            w.Cells.Add(p);
            w.Edge.Enqueue(p);
            of[p] = w;
            walks.Add(w);
        }
        if (changes == null)
            foreach (List<Int3> piece in Pieces(s))
            {
                var w = new Walk { Order = walks.Count, Cells = piece };
                foreach (Int3 p in piece) of[p] = w;
                walks.Add(w);
            }
        else
            foreach (CellChange c in changes)
            {
                Begin(c.Cell);
                if (!c.Was.IsEmpty) foreach (Dir d in Dirs.All) Begin(c.Cell + d.Vec());
            }

        while (true)
        {
            List<Walk> whole = walks.FindAll(w => w.Into == null), going = whole.FindAll(w => w.Edge.Count > 0);
            if (whole.Count <= 1) return none;
            if (going.Count <= 1)
            {
                Walk core = s.Core is Int3 at ? of.GetValueOrDefault(at)?.Whole : null;
                int known = whole.Sum(w => w.Cells.Count);
                // What stays: the core's piece, or the largest. The one still going is the core's if none that ran out has it; with no
                // core it is the size of all that no other holds.
                Walk last = going.FirstOrDefault();
                int SizeOf(Walk w) => w == last ? s.Count - (known - w.Cells.Count) : w.Cells.Count;
                Walk stays = s.Core != null ? core ?? last : whole.OrderByDescending(SizeOf).ThenBy(w => w.Order).First();
                if (last == null || last == stays)
                    return whole.Where(w => w != stays).OrderByDescending(w => w.Cells.Count).ThenBy(w => w.Order).Select(w => w.Cells).ToList();
            }
            foreach (Walk w in going)
            {
                if (w.Into != null || w.Edge.Count == 0) continue; // (met another this turn)
                Int3 p = w.Edge.Dequeue();
                Walk here = w;
                foreach (Dir d in Dirs.All)
                {
                    Int3 n = p + d.Vec();
                    if (!s.Joined(p, d)) continue;
                    if (!of.TryGetValue(n, out Walk met))
                    {
                        of[n] = here;
                        here.Cells.Add(n);
                        here.Edge.Enqueue(n);
                        continue;
                    }
                    met = met.Whole;
                    if (met == here) continue;
                    // The smaller joins the larger.
                    (Walk small, Walk big) = met.Cells.Count < here.Cells.Count ? (met, here) : (here, met);
                    small.Into = big;
                    big.Order = System.Math.Min(big.Order, small.Order);
                    big.Cells.AddRange(small.Cells);
                    foreach (Int3 e in small.Edge) big.Edge.Enqueue(e);
                    (small.Cells, small.Edge) = (null, null);
                    here = big;
                }
            }
        }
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
