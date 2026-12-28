#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GalHack;

namespace PoiGenerator.Gen;

/// <summary>
/// Sets a place's own consoles, lockers and beds by the one placing rule (<see cref="Placing"/>): the back to a wall, the front clear, another spot
/// in the room where the plan's won't do, and left out where none will. A console is seated as it is set, before the ways to everything are
/// kept (<see cref="Fixtures.Protect"/>); the furniture once the place stands as it will.
/// </summary>
public sealed class Seats : IPlacingRoom
{
    static readonly PieceSides Desk = new(1, 1, 1, Placing.Back, 0, Placing.Front);
    static readonly PieceSides Bed = new(1, 1, 1, 0, Placing.Back | Placing.Left | Placing.Right, Placing.Left | Placing.Front | Placing.Right);
    static readonly PieceSides LongBed = Bed with { Depth = 2 };

    readonly PoiInstance _inst;
    readonly BlockGrid _g;
    readonly NavGrid _nav;
    readonly HashSet<Int3> _kept = new();

    public Seats(PoiInstance inst)
    {
        (_inst, _g, _nav) = (inst, inst.Blocks, inst.Nav());
        Layout l = inst.Layout;
        void Keep(Int3 c, bool round)
        {
            _kept.Add(c);
            if (round) foreach (Dir d in Dirs.Horizontal) _kept.Add(c + d.Vec());
        }
        Keep(l.EntranceCell, true);
        foreach (Int3 c in l.Doorways.SelectMany(d => d.Cells).Concat(l.ExitCells)) Keep(c, true);
        // A cache or the core is got at from beside it; whatever else the plan has a spot for keeps the spot.
        foreach (Slot s in l.Slots) Keep(s.Cell, s.Kind is SlotKind.Loot or SlotKind.Core);
        if (inst.HasCore) Keep(inst.CoreCell, true);
        foreach (Int3 c in inst.Way) Keep(c, false);
        // Whoever is in the place stands somewhere, and the plan's crops and patrols have their cells: nothing is set down on them.
        foreach (Int3 c in inst.Enemies.Select(e => e.Cell).Concat(inst.Crops.Select(k => k.Cell)).Concat(inst.Markers.Select(m => m.Cell))) Keep(c, false);
    }

    static Int3 At(int x, int y, int z) => new(x, y, z);

    /// <summary>Keeps a cell clear from here on: nothing more is set there.</summary>
    public void Keep(Int3 c) => _kept.Add(c);

    /// <summary>Nothing stands there: open, or no more than the floor's own finish, which stays under what is set on it (<see cref="BlockGrid.SetUnder"/>).</summary>
    public static bool Clear(Block b) => b.IsAir || BlockInfo.IsFinish(b.Type);

    public bool Free(int x, int y, int z) => At(x, y, z) is var c && _g.InBounds(c) && Clear(_g.Get(c)) && !_kept.Contains(c) && !(_inst.Protected?[c] ?? false)
        && _nav.StandsOn(c) && !_nav.LiftAt(c) && !Dirs.Horizontal.Any(d => _nav.LadderAt(c + d.Vec()) || _nav.LiftAt(c + d.Vec()) || _nav.RampAt(c + d.Vec(), out _));

    public bool Wall(int x, int y, int z, (int X, int Z) toward) => Holds(_g, At(x, y, z), Off(toward));

    public bool Walk(int x, int y, int z) => _nav.StandsOn(At(x, y, z));

    /// <summary>
    /// A wall to the eye as well: no pane, no lattice, no door, no post (it is thinner than what would back onto it), and part of the building or the
    /// rock it is cut in, not a crate that may go. Glass is one only where nobody can be behind it: ice with the ground behind.
    /// </summary>
    bool Holds(BlockGrid g, Int3 p, Dir away)
    {
        for (; ; p += away.Vec())
        {
            if (!PieceFacing.Wall(g, _inst.Layout.Occupied, p, _inst.Layout.Extras.InSpace)) return false;
            Block b = g.Get(p);
            if (b.IsAir) return true;
            if (b.Type is BlockType.Pane or BlockType.Lattice or BlockType.SealedDoor or BlockType.Pillar or BlockType.Rib || !BlockInfo.IsStructure(b.Role) && b.Role != Role.Rock) return false;
            if (!BlockInfo.IsTransparent(b.Material)) return true;
        }
    }

    /// <summary>A ward's bed with its sleeper in it: they lie at its head, the way it faces, in a block of their own.</summary>
    public static bool Slept(BlockGrid g, Int3 bed) => g.Get(bed) is { Type: BlockType.Bed } b && b.Facing.IsHorizontal()
        && g.Get(bed + b.Facing.Vec()) is { Type: BlockType.Remains, Role: Role.Story } who && who.Facing == b.Facing;

    static int Turn(Dir back) => back switch { Dir.South => 0, Dir.East => 1, Dir.North => 2, _ => 3 };
    static Dir Off((int X, int Z) toward) => toward switch { (0, 1) => Dir.North, (0, -1) => Dir.South, (1, 0) => Dir.West, _ => Dir.East };
    static Dir Way(int turn) => turn switch { 0 => Dir.South, 1 => Dir.East, 2 => Dir.North, _ => Dir.West };

    /// <summary>The floor of the room a spot is in: a spot of its own level first, the nearest first (<see cref="Placing.Find"/>).</summary>
    IEnumerable<(int, int, int)> Room(int module, Int3 by) => module < 0 || module >= _inst.Layout.Modules.Count ? []
        : _inst.Layout.Modules[module].Cells.Where(c => c.Y == by.Y).Select(c => (c.X, c.Y, c.Z));

    /// <summary>Where a console planned at a slot stands, at the slot itself if it may (<paramref name="own"/>), and the way it looks; null where the room has no wall for it.</summary>
    public (Int3 Cell, Dir Facing)? ForConsole(Slot slot, Dir facing, bool own = true)
    {
        // (the plan's own spot is the console's to take, whatever is kept round it)
        foreach (Dir f in own ? new[] { facing }.Concat(Dirs.Horizontal) : [])
            if (Holds(_g, slot.Cell - f.Vec(), f.Opposite()) && _nav.StandsOn(slot.Cell + f.Vec())) return (slot.Cell, f);
        return Placing.Find(this, Desk, new PieceSpot(slot.Cell.X, slot.Cell.Y, slot.Cell.Z, Turn(facing.Opposite())), Room(slot.Module, slot.Cell)) is { } s
            ? (new Int3(s.X, s.Y, s.Z), Way(s.Turn).Opposite()) : null;
    }

    /// <summary>
    /// Whether a console may stand in a furnished room where the plan has it, whatever is kept round it: its cell and the one before it open, and
    /// everyone still gets by (<paramref name="walked"/>: past what stands there now).
    /// </summary>
    public bool Holds(Int3 cell, Dir facing, IEnumerable<Int3> floor, Func<Int3, bool> open, Func<Int3, bool> walk, Func<Int3, bool> walked) =>
        open(cell) && walk(cell + facing.Vec()) && Placing.LeavesTheWay(new Furnished(this, floor.ToHashSet(), open, walk, walked), Desk, new PieceSpot(cell.X, cell.Y, cell.Z, Turn(facing.Opposite())));

    /// <summary>
    /// The nearest other spot for a console in a furnished room, and the way it looks: what stands in the room says which cells are open to it
    /// and where someone can stand before it. Null where the room has none.
    /// </summary>
    public (Int3 Cell, Dir Facing)? Console(Int3 wanted, Dir facing, IEnumerable<Int3> floor, Func<Int3, bool> open, Func<Int3, bool> walk, Func<Int3, bool> walked) =>
        Placing.Find(new Furnished(this, floor.ToHashSet(), open, walk, walked), Desk, new PieceSpot(wanted.X, wanted.Y, wanted.Z, Turn(facing.Opposite())), floor.Select(c => (c.X, c.Y, c.Z))) is { } s
            ? (new Int3(s.X, s.Y, s.Z), Way(s.Turn).Opposite()) : null;

    /// <summary>The room with its furniture in it.</summary>
    sealed class Furnished(Seats seats, HashSet<Int3> floor, Func<Int3, bool> open, Func<Int3, bool> walk, Func<Int3, bool> walked) : IPlacingRoom
    {
        public bool Free(int x, int y, int z) => seats.Free(x, y, z) && open(At(x, y, z));
        public bool Wall(int x, int y, int z, (int X, int Z) toward) => seats.Wall(x, y, z, toward);
        public bool Walk(int x, int y, int z) => seats.Walk(x, y, z) && walk(At(x, y, z));

        public bool Walked(int x, int y, int z) => seats.Walk(x, y, z) && walked(At(x, y, z));

        readonly Dictionary<Int3, bool> _goes = new();

        // Over the room's own floor, between its furniture.
        public bool WayRound(IReadOnlyList<(int X, int Y, int Z)> beside, (int X, int Y, int Z) from, (int X, int Y, int Z) to)
        {
            bool Goes(Int3 c)
            {
                if (c.X >= from.X && c.X < to.X && c.Y >= from.Y && c.Y < to.Y && c.Z >= from.Z && c.Z < to.Z) return false;
                if (!_goes.TryGetValue(c, out bool can)) _goes[c] = can = floor.Contains(c) && Walked(c.X, c.Y, c.Z);
                return can;
            }
            var left = beside.Select(b => At(b.X, b.Y, b.Z)).ToHashSet();
            Int3 first = left.First();
            if (!Goes(first)) return false;
            var seen = new HashSet<Int3> { first };
            var next = new Queue<Int3>(seen);
            while (next.TryDequeue(out Int3 c))
            {
                if (left.Remove(c) && left.Count == 0) return true;
                foreach (Dir d in Dirs.Horizontal)
                    if (c + d.Vec() is var n && !seen.Contains(n) && Goes(n)) { seen.Add(n); next.Enqueue(n); }
            }
            return false;
        }
    }

    /// <summary>
    /// The lockers and the beds that stand to no wall, moved to one or taken out. One whose wall fell with the years stays where it was put:
    /// the wall was there when somebody put it (<see cref="Layout.Blocks"/>).
    /// </summary>
    public static void Furniture(PoiInstance inst)
    {
        Seats? seats = null;
        BlockGrid g = inst.Blocks;
        foreach (var (p, b) in g.Blocks().Where(x => x.Block.Type is BlockType.Locker or BlockType.Bed && x.Block.Facing.IsHorizontal()).ToList())
        {
            // (a locker looks out from its back, a bed's head is where it faces; the foot half of a long bed goes with its head, and whoever sleeps in a ward's bed with it)
            bool bed = b.Type == BlockType.Bed;
            Dir back = bed ? b.Facing : b.Facing.Opposite();
            if (g.Get(p).Type != b.Type || bed && g.Get(p + back.Vec()).Type == BlockType.Bed) continue;
            // (two rows across a floor stand back to back, or heads together)
            if (!bed && g.Get(p + back.Vec()) is { Type: BlockType.Locker } like && like.Facing == back) continue;
            bool lying = bed && g.Get(p - back.Vec()) is { Type: BlockType.Bed } f && f.Facing == b.Facing;
            bool slept = bed && !lying && Slept(g, p);
            bool two = lying || slept;
            Int3 top = slept ? p + back.Vec() : p;
            if (slept && g.Get(top + back.Vec()) is { Type: BlockType.Remains, Role: Role.Story } mate && mate.Facing == back.Opposite()) continue;
            Int3 foot = lying ? p - back.Vec() : p;
            PieceSides piece = !bed ? Desk : two ? LongBed : Bed;
            seats ??= new Seats(inst);
            PieceSpot at = Spot(top, foot, Turn(back));
            if (Placing.Stands(seats, piece, at) || Placing.Stands(new Before(seats), piece, at)) continue;
            Block topBlock = g.Get(top), footBlock = g.Get(foot);
            g.Set(top, Block.Air);
            g.Set(foot, Block.Air);
            // (its own room: two rooms' bounds may cross)
            int module = inst.Layout.Modules.FindIndex(m => m.Cells.Contains(p));
            if (module < 0) module = inst.Layout.Modules.FindIndex(m => p.X >= m.Min.X && p.X <= m.Max.X && p.Y >= m.Min.Y && p.Y <= m.Max.Y && p.Z >= m.Min.Z && p.Z <= m.Max.Z);
            if (Placing.Find(seats, piece, at, seats.Room(module, p)) is not { } to) continue;
            Dir head = Way(to.Turn);
            Int3 low = new(to.X, to.Y, to.Z), set = two && head is Dir.South or Dir.East ? low + (two ? head.Vec() : default) : low;
            Dir facing = bed ? head : head.Opposite();
            g.Set(set, topBlock with { Facing = facing });
            if (two) g.Set(set - head.Vec(), footBlock with { Facing = facing });
        }
    }

    static PieceSpot Spot(Int3 a, Int3 b, int turn) => Int3.Min(a, b) is var low ? new PieceSpot(low.X, low.Y, low.Z, turn) : default;

    /// <summary>The place as it was built, for what stood to a wall then.</summary>
    sealed class Before(Seats now) : IPlacingRoom
    {
        public bool Free(int x, int y, int z) => now.Free(x, y, z);
        public bool Wall(int x, int y, int z, (int X, int Z) toward) => now.Holds(now._inst.Layout.Blocks, At(x, y, z), Off(toward));
        public bool Walk(int x, int y, int z) => now.Walk(x, y, z);
    }
}
