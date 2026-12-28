using System.Collections.Generic;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// Backs go to a wall (owner, 24 Dec: "Having the back facing out is against our design principles"): the sides a piece's data says
/// stand to one (<see cref="BlockType.BackFaces"/>, the data's "backs") never face out into a room. A wall is a building block whose
/// whole face stands there, never glass, never a door, shut or open, and no other device or piece; but pieces standing back to back
/// hold each other. A bed stands right with its head or either long side to a wall, that side's whole length (PLANNING, 27 Dec; "backsAny",
/// <see cref="BlockType.BackAnyFaces"/>): of those sides one is enough, and only a wall holds it. Read from the structure as it stands, for whoever sets a piece down and for the check.
/// </summary>
public static class Backs
{
    /// <summary>A side that stands to no wall: whose, the side in the type's frame and in the structure, how many cells lie past it, those of them that hold it not (the lowest first) and what stands in the first; <paramref name="Any"/>: one of its sides would do and none is held, this one the nearest to it.</summary>
    public readonly record struct Out(BlockType Type, Int3 At, Dir Side, Dir World, int Cells, IReadOnlyList<Int3> Open, string Behind, bool Any = false)
    {
        public override string ToString() => $"{Type.Id} at {At}, {(Any ? "neither its head nor a long side to a wall, at best " : "")}its {Side.Name()} side to {World.Name()}: {Behind} behind {Open.Count} of {Cells}";
    }

    /// <summary>Every side of the structure's pieces that should stand to a wall and doesn't.</summary>
    public static IEnumerable<Out> Of(Structure s) => s.Devices().SelectMany(b => Of(s, b.pos, b.block));

    /// <summary>The sides of one block (its anchor's) that should stand to a wall and don't.</summary>
    public static IEnumerable<Out> Of(Structure s, Int3 anchor, Block b)
    {
        BlockType t = s.TypeOf(b);
        if (!t.StandsToWall) yield break;
        var cells = s.CellsOf(anchor, b).ToHashSet();
        var low = new Int3(cells.Min(c => c.X), cells.Min(c => c.Y), cells.Min(c => c.Z));
        Out? Unheld(Dir side, bool any)
        {
            Dir world = Orientations.ToWorld(b.Rot, side);
            var past = cells.Select(c => c + world.Vec()).Where(c => !cells.Contains(c)).ToList();
            var open = past.Where(c => !Wall(s, c, world.Opposite()) && (any || !Backed(s, c, world.Opposite()))).OrderBy(c => c.Y).ToList();
            return open.Count == 0 ? null : new Out(t, low, side, world, past.Count, open,
                s.TryGetBlock(open[0], out _, out Block other) ? s.TypeOf(other).IsArmor ? $"{s.TypeOf(other).Id} {s.ShapeOf(other).Id}" : s.TypeOf(other).Id : "nothing", any);
        }
        foreach (Dir side in Sides(t.BackFaces))
            if (Unheld(side, false) is { } o) yield return o;
        if (t.BackAnyFaces == 0) yield break;
        var none = Sides(t.BackAnyFaces).Select(d => Unheld(d, true)).ToList();
        if (none.All(o => o != null)) yield return none.Select(o => o.Value).MinBy(o => o.Open.Count / (float)o.Cells);
    }

    /// <summary>The sides in a set of them, the back (+z) first.</summary>
    public static IEnumerable<Dir> Sides(int faces) => Dirs.All.Where(d => BlockType.Has(faces, d)).OrderByDescending(d => d == Dir.PosZ);

    /// <summary>Whether a wall fills the cell's face toward <paramref name="toward"/>.</summary>
    public static bool Wall(Structure s, Int3 cell, Dir toward) =>
        s.TryGet(cell, out Block b) && s.TypeOf(b).IsArmor && s.Occludes(b, toward);

    /// <summary>
    /// Sets a piece down by the one placing rule (<see cref="Placing"/>): its lowest corner at <paramref name="low"/> and its front to <paramref name="front"/>
    /// where that stands right, else turned, else at the nearest of <paramref name="others"/>; not set at all, and null, where nothing does.
    /// </summary>
    public static Int3? Put(Structure s, BlockType t, Int3 low, Dir front, int style = 0, IEnumerable<Int3> others = null)
    {
        if (Placing.Find(new Room(s), SidesOf(t), new PieceSpot(low.X, low.Y, low.Z, TurnOf(front)), (others ?? []).Select(c => (c.X, c.Y, c.Z))) is not { } at) return null;
        Dir to = Dirs.All.First(d => d.Vec().Y == 0 && TurnOf(d) == at.Turn);
        int rot = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.NegZ) == to && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY);
        Int3 anchor = new Int3(at.X, at.Y, at.Z) - Footprint.Box(t, rot).min;
        s.Set(anchor, Building.Make(s, t, rot: rot, style: style));
        return anchor;
    }

    /// <summary>A piece's sides as the placing rule knows them, standing on its own floor.</summary>
    public static PieceSides SidesOf(BlockType t) => new(t.Size.X, t.Size.Y, t.Size.Z, Four(t.BackFaces), Four(t.BackAnyFaces), Four(t.UseFaces));

    static int Four(int faces) => (BlockType.Has(faces, Dir.PosZ) ? Placing.Back : 0) | (BlockType.Has(faces, Dir.PosX) ? Placing.Left : 0)
        | (BlockType.Has(faces, Dir.NegZ) ? Placing.Front : 0) | (BlockType.Has(faces, Dir.NegX) ? Placing.Right : 0);

    /// <summary>The turn that has a piece's front face that way.</summary>
    static int TurnOf(Dir front) => Enumerable.Range(0, 4).First(k => front.Vec() is var v && Placing.Way(2, k) == (v.X, v.Z));

    /// <summary>A structure as the placing rule asks of it: its floors are its blocks' tops, and a door and the cells before it stay clear.</summary>
    sealed class Room(Structure s) : IPlacingRoom
    {
        static readonly Dir[] Round = { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ };
        bool Door(Int3 c) => s.TryGetBlock(c, out _, out Block b) && s.TypeOf(b).IsDoor;
        public bool Free(int x, int y, int z) => new Int3(x, y, z) is var c && !s.Has(c) && !Round.Any(d => Door(c + d.Vec()));
        public bool Wall(int x, int y, int z, (int X, int Z) toward) => Backs.Wall(s, new Int3(x, y, z), Round.First(d => d.Vec() is var v && (v.X, v.Z) == toward));
        public bool Walk(int x, int y, int z) => new Int3(x, y, z) is var c && !s.Has(c) && !s.Has(c + Dir.PosY.Vec()) && s.TryGet(c + Dir.NegY.Vec(), out Block f) && s.Occludes(f, Dir.PosY);
    }

    /// <summary>Whether a piece stands there with a back of its own toward <paramref name="toward"/>: back to back, neither is seen.</summary>
    static bool Backed(Structure s, Int3 cell, Dir toward) =>
        s.TryGetBlock(cell, out _, out Block b) && BlockType.Has(s.TypeOf(b).BackFaces, Orientations.ToLocal(b.Rot, toward));
}
