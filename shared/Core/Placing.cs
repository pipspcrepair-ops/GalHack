using System;
using System.Collections.Generic;

namespace GalHack;

/// <summary>
/// A piece as the placing rule knows it: its size in cells with its back to +z, and its sides, a bit each (<see cref="Placing"/>): those that
/// belong against a wall, those of which one against a wall is enough (a bed's), and those it is used from. One whose back is finished lists none.
/// </summary>
public readonly record struct PieceSides(int Width, int Height, int Depth, int Backs, int AnyBack, int Uses);

/// <summary>Where a piece stands: the lowest corner of the cells it fills, and how many quarters it is turned (0: its back to +z, 1: to +x, 2: to −z, 3: to −x).</summary>
public readonly record struct PieceSpot(int X, int Y, int Z, int Turn);

/// <summary>What the placing rule asks of a place, by the cell.</summary>
public interface IPlacingRoom
{
    /// <summary>Nothing is there, and nothing needs it kept clear (a doorway and the cells before it, a ladder's foot).</summary>
    bool Free(int x, int y, int z);
    /// <summary>A wall a back may stand to, on its side toward the piece (the step back to it): whole there, and neither glass nor a door.</summary>
    bool Wall(int x, int y, int z, (int X, int Z) toward);
    /// <summary>Someone can stand there.</summary>
    bool Walk(int x, int y, int z);
    /// <summary>Someone walks there as things are now, before anything makes way for the piece.</summary>
    bool Walked(int x, int y, int z) => Walk(x, y, z);
    /// <summary>Whether whoever walked past these cells still gets from each to every other one, by some way further round, once the piece fills its own (from, to; to not included).</summary>
    bool WayRound(IReadOnlyList<(int X, int Y, int Z)> beside, (int X, int Y, int Z) from, (int X, int Y, int Z) to) => false;
}

/// <summary>
/// The one rule for setting a piece down (owner, 24 Dec: "Having the back facing out is against our design principles"; T7.40): it is turned so its
/// backs meet walls and a side it is used from stays clear; where no turn does that, the nearest other spot that does is taken; and where none
/// does, it isn't set. It never narrows a way to nothing: whoever walked past its spot still gets by.
/// </summary>
public static class Placing
{
    public const int Back = 1, Left = 2, Front = 4, Right = 8; // (the sides at +z, +x, −z and −x, for a turn of 0)

    static readonly (int X, int Z)[] Out = { (0, 1), (1, 0), (0, -1), (-1, 0) };

    /// <summary>The way a side faces once its piece is turned: a step out from it.</summary>
    public static (int X, int Z) Way(int side, int turn) => Out[(side + turn) & 3];

    /// <summary>The spot nearest <paramref name="wanted"/> where the piece stands right, the wanted one first and its own turn before the others; null where there is none.</summary>
    public static PieceSpot? Find(IPlacingRoom room, PieceSides piece, PieceSpot wanted, IEnumerable<(int X, int Y, int Z)> others)
    {
        if (Turned(room, piece, wanted) is { } here) return here;
        PieceSpot? best = null;
        int near = int.MaxValue;
        foreach (var (x, y, z) in others)
        {
            int far = Math.Abs(x - wanted.X) + Math.Abs(z - wanted.Z) + 4 * Math.Abs(y - wanted.Y);
            if (far >= near || Turned(room, piece, new PieceSpot(x, y, z, wanted.Turn)) is not { } spot) continue;
            (best, near) = (spot, far);
        }
        return best;
    }

    static PieceSpot? Turned(IPlacingRoom room, PieceSides piece, PieceSpot at)
    {
        foreach (int t in new[] { 0, 2, 1, 3 })
            if (at with { Turn = (at.Turn + t) & 3 } is var spot && Fits(room, piece, spot)) return spot;
        return null;
    }

    /// <summary>Whether a piece may be set down there: its cells free, its backs to walls, a side it is used from clear, and a way past it left as it was.</summary>
    public static bool Fits(IPlacingRoom room, PieceSides piece, PieceSpot at)
    {
        var (w, d) = Size(piece, at.Turn);
        for (int y = 0; y < piece.Height; y++)
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    if (!room.Free(at.X + x, at.Y + y, at.Z + z)) return false;
        return Stands(room, piece, at) && Used(room, piece, at) && LeavesTheWay(room, piece, at);
    }

    /// <summary>Whether its backs stand to walls, the whole of each, and one at least of those of which one is enough.</summary>
    public static bool Stands(IPlacingRoom room, PieceSides piece, PieceSpot at)
    {
        bool any = piece.AnyBack == 0;
        for (int side = 0; side < 4; side++)
        {
            bool must = (piece.Backs >> side & 1) != 0, may = (piece.AnyBack >> side & 1) != 0;
            if (!must && (!may || any)) continue;
            (int X, int Z) way = Way(side, at.Turn), toward = (-way.X, -way.Z);
            bool held = Past(piece, at, side, piece.Height, (x, y, z) => room.Wall(x, y, z, toward));
            if (must && !held) return false;
            any |= may && held;
        }
        return any;
    }

    static bool Used(IPlacingRoom room, PieceSides piece, PieceSpot at)
    {
        if (piece.Uses == 0) return true;
        for (int side = 0; side < 4; side++)
            if ((piece.Uses >> side & 1) != 0 && Past(piece, at, side, 1, room.Walk)) return true;
        return false;
    }

    /// <summary>Whether every cell past a side is as asked, up to a height.</summary>
    static bool Past(PieceSides piece, PieceSpot at, int side, int height, Func<int, int, int, bool> ask)
    {
        var (w, d) = Size(piece, at.Turn);
        var (ox, oz) = Way(side, at.Turn);
        for (int y = 0; y < height; y++)
            for (int i = 0; i < (ox != 0 ? d : w); i++)
                if (!ask(at.X + (ox > 0 ? w : ox < 0 ? -1 : i), at.Y + y, at.Z + (oz > 0 ? d : oz < 0 ? -1 : i))) return false;
        return true;
    }

    /// <summary>Round the piece, the floor one can stand on is one stretch, or the room has another way between its stretches: whoever came by its spot goes round it.</summary>
    public static bool LeavesTheWay(IPlacingRoom room, PieceSides piece, PieceSpot at)
    {
        var (w, d) = Size(piece, at.Turn);
        var ring = new List<(int X, int Z, bool Corner)>();
        for (int x = 0; x < w; x++) ring.Add((x, -1, false));
        ring.Add((w, -1, true));
        for (int z = 0; z < d; z++) ring.Add((w, z, false));
        ring.Add((w, d, true));
        for (int x = w - 1; x >= 0; x--) ring.Add((x, d, false));
        ring.Add((-1, d, true));
        for (int z = d - 1; z >= 0; z--) ring.Add((-1, z, false));
        ring.Add((-1, -1, true));
        var open = ring.ConvertAll(c => room.Walked(at.X + c.X, at.Y, at.Z + c.Z));
        int start = open.IndexOf(false);
        if (start < 0) return true;
        int stretches = 0;
        bool beside = false; // (a corner alone was never walked to from the piece's own cells)
        for (int i = 1; i <= ring.Count; i++)
        {
            int k = (start + i) % ring.Count;
            if (open[k]) beside |= !ring[k].Corner;
            else { if (beside) stretches++; beside = false; }
        }
        if (stretches <= 1) return true;
        var past = new List<(int X, int Y, int Z)>();
        for (int i = 0; i < ring.Count; i++) if (open[i] && !ring[i].Corner) past.Add((at.X + ring[i].X, at.Y, at.Z + ring[i].Z));
        return room.WayRound(past, (at.X, at.Y, at.Z), (at.X + w, at.Y + 1, at.Z + d));
    }

    static (int W, int D) Size(PieceSides p, int turn) => (turn & 1) == 0 ? (p.Width, p.Depth) : (p.Depth, p.Width);
}
