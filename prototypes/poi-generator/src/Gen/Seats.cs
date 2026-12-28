#nullable enable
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
    public static readonly PieceSides Console = new(1, 1, 1, Placing.Back, 0, Placing.Front);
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
    }

    static Int3 At(int x, int y, int z) => new(x, y, z);

    public bool Free(int x, int y, int z) => At(x, y, z) is var c && _g.InBounds(c) && _g.Get(c).IsAir && !_kept.Contains(c) && !(_inst.Protected?[c] ?? false)
        && _nav.StandsOn(c) && !_nav.LiftAt(c) && !Dirs.Horizontal.Any(d => _nav.LadderAt(c + d.Vec()) || _nav.LiftAt(c + d.Vec()) || _nav.RampAt(c + d.Vec(), out _));

    public bool Wall(int x, int y, int z, (int X, int Z) toward) => Holds(_g, At(x, y, z));

    public bool Walk(int x, int y, int z) => _nav.StandsOn(At(x, y, z));

    /// <summary>A wall to the eye as well: no pane, no lattice, no door, no post (it is thinner than what would back onto it), nothing of glass, and part of the building, not a crate that may go.</summary>
    bool Holds(BlockGrid g, Int3 p) => PieceFacing.Wall(g, _inst.Layout.Occupied, p, _inst.Layout.Extras.InSpace)
        && g.Get(p) is var b && b.Type is not (BlockType.Pane or BlockType.Lattice or BlockType.SealedDoor or BlockType.Pillar or BlockType.Rib) && (b.IsAir || BlockInfo.IsStructure(b.Role) && !BlockInfo.IsTransparent(b.Material));

    static int Turn(Dir back) => back switch { Dir.South => 0, Dir.East => 1, Dir.North => 2, _ => 3 };
    static Dir Way(int turn) => turn switch { 0 => Dir.South, 1 => Dir.East, 2 => Dir.North, _ => Dir.West };

    /// <summary>The floor of the room a spot is in: a spot of its own level first, the nearest first (<see cref="Placing.Find"/>).</summary>
    IEnumerable<(int, int, int)> Room(int module, Int3 by) => module < 0 || module >= _inst.Layout.Modules.Count ? []
        : _inst.Layout.Modules[module].Cells.Where(c => c.Y == by.Y).Select(c => (c.X, c.Y, c.Z));

    /// <summary>Where a console planned at a slot stands, and the way it looks; null where the room has no wall for it.</summary>
    public (Int3 Cell, Dir Facing)? ForConsole(Slot slot, Dir facing)
    {
        // (the plan's own spot is the console's to take, whatever is kept round it)
        foreach (Dir f in new[] { facing }.Concat(Dirs.Horizontal))
            if (Holds(_g, slot.Cell - f.Vec()) && _nav.StandsOn(slot.Cell + f.Vec())) return (slot.Cell, f);
        return Placing.Find(this, Console, new PieceSpot(slot.Cell.X, slot.Cell.Y, slot.Cell.Z, Turn(facing.Opposite())), Room(slot.Module, slot.Cell)) is { } s
            ? (new Int3(s.X, s.Y, s.Z), Way(s.Turn).Opposite()) : null;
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
            // (a locker looks out from its back, a bed's head is where it faces; the foot half of a long bed goes with its head)
            bool bed = b.Type == BlockType.Bed;
            Dir back = bed ? b.Facing : b.Facing.Opposite();
            if (g.Get(p).Type != b.Type || bed && g.Get(p + back.Vec()).Type == BlockType.Bed) continue;
            bool lying = bed && g.Get(p - back.Vec()) is { Type: BlockType.Bed } f && f.Facing == b.Facing;
            Int3 foot = lying ? p - back.Vec() : p;
            PieceSides piece = !bed ? Console : lying ? LongBed : Bed;
            seats ??= new Seats(inst);
            PieceSpot at = Spot(p, foot, Turn(back));
            if (Placing.Stands(seats, piece, at) || Placing.Stands(new Before(seats), piece, at)) continue;
            Block footBlock = g.Get(foot);
            g.Set(p, Block.Air);
            g.Set(foot, Block.Air);
            int module = inst.Layout.Modules.FindIndex(m => p.X >= m.Min.X && p.X <= m.Max.X && p.Y >= m.Min.Y && p.Y <= m.Max.Y && p.Z >= m.Min.Z && p.Z <= m.Max.Z);
            if (Placing.Find(seats, piece, at, seats.Room(module, p)) is not { } to) continue;
            Dir head = Way(to.Turn);
            Int3 low = new(to.X, to.Y, to.Z), top = lying && head is Dir.South or Dir.East ? low + (lying ? head.Vec() : default) : low;
            Dir facing = bed ? head : head.Opposite();
            g.Set(top, b with { Facing = facing });
            if (lying) g.Set(top - head.Vec(), footBlock with { Facing = facing });
        }
    }

    static PieceSpot Spot(Int3 a, Int3 b, int turn) => Int3.Min(a, b) is var low ? new PieceSpot(low.X, low.Y, low.Z, turn) : default;

    /// <summary>The place as it was built, for what stood to a wall then.</summary>
    sealed class Before(Seats now) : IPlacingRoom
    {
        public bool Free(int x, int y, int z) => now.Free(x, y, z);
        public bool Wall(int x, int y, int z, (int X, int Z) toward) => now.Holds(now._inst.Layout.Blocks, At(x, y, z));
        public bool Walk(int x, int y, int z) => now.Walk(x, y, z);
    }
}
