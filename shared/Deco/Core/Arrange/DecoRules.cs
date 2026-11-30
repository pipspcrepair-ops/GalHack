using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GalHack.Items;

namespace GalHack.Deco;

/// <summary>
/// What a furnished room keeps to, from the owner's walk round the first rooms (15 Nov) and planning practice: nothing taller
/// than a sill in front of a window; a fire only at a chimney breast, at the stack's foot, never by a window; what the room is
/// arranged round on a solid wall (under a sill at most); a clear walk a metre wide (0.9 m and more) from the doors to every piece's use side with its
/// drawers and doors open; a room under 2.5 m across lined along one wall; furniture on no more than half the floor. The planner
/// keeps every rule as it sets each piece down; the interiors check counts them.
/// </summary>
public static class DecoRules
{
    /// <summary>The walk's walker, raster cells across (1 m), and how deep a piece's use side is looked for in front of it.</summary>
    public const int Walker = 4;
    const float UseDepth = 0.3f;
    /// <summary>A room narrower than this is lined along one wall.</summary>
    public const float Narrow = 2.5f;
    /// <summary>The most of a room's floor its furniture may stand on.</summary>
    public const float MostFloor = 0.5f;

    /// <summary>What is sat on: pushed in and out as it is used, it never stands in the walk.</summary>
    public static bool Seat(DecoPiece p) => p.Roles.Any(r => r is "chair" or "stool" or "seat" or "sofa" or "bench-seat" or "pew" or "seat-row" or "airline-seat" or "dining-chair");

    /// <summary>What has no side it is used from (a plant, a lamp, a bin, a pillar, a curtain, a rug).</summary>
    static bool Idle(DecoPiece p) => p.WalkOver || p.Roles.Any(r => r is "plant" or "planter" or "lamp" or "bin" or "pillar" or "statue" or "curtain" or "partition" or "rug" or "support" or "flag" or "candles" or "barrier");

    /// <summary>What stands on the floor in the way.</summary>
    static IEnumerable<DecoPlacement> Standing(DecoForge forge, IEnumerable<DecoPlacement> placements) => placements.Where(pl => pl.Support < 0 && DecoLayout.Blocks(forge, pl));

    /// <summary>A placement's footprint as it stands open: its drawers out, its doors wide.</summary>
    public static DecoRect Open(DecoForge forge, DecoPlacement pl)
    {
        var (min, max) = DecoLayout.LocalBounds(forge, forge.Catalogue.Piece(pl.Piece), pl.State, pl.Fall, true);
        return DecoLayout.RectOf(min, max, pl.X, pl.Z, pl.Yaw);
    }

    /// <summary>
    /// The pieces whose use side no one gets to: a walker a metre across, from a doorway (from any open floor where the room has
    /// none), to the strip in front of the piece as it stands open. Every piece stands open at once; seats stand aside.
    /// </summary>
    public static List<DecoPlacement> Unreached(DecoForge forge, DecoRoom room, IEnumerable<DecoPlacement> placements)
    {
        var sides = new DecoUseSides(forge, room);
        sides.Reached(placements as IReadOnlyList<DecoPlacement> ?? placements.ToList(), Array.Empty<DecoPlacement>());
        return sides.Unreached();
    }

    /// <summary>Whether a piece's use side is looked for: it stands in the way and is neither sat on nor without a side it is used from.</summary>
    internal static bool HasUseSide(DecoPiece p) => !Seat(p) && !Idle(p);

    /// <summary>The cells of the strip just in front of a piece as it stands open (its front faces local -z), out past its open drawers.</summary>
    internal static int[] UseStrip(DecoForge forge, DecoRaster r, DecoPlacement pl)
    {
        DecoRect o = Open(forge, pl);
        Vector2 front = -Vector2.Normalize(o.V);
        var strip = new DecoRect(o.Centre + front * (o.V.Length() + UseDepth / 2), o.U, front * (UseDepth / 2));
        var (lo, hi) = strip.Bounds();
        var cells = new List<int>();
        for (int j = Math.Max(0, (int)(lo.Y / r.Cell)); j <= Math.Min(r.Nz - 1, (int)(hi.Y / r.Cell)); j++)
            for (int i = Math.Max(0, (int)(lo.X / r.Cell)); i <= Math.Min(r.Nx - 1, (int)(hi.X / r.Cell)); i++)
                if (strip.Contains(new Vector2((i + 0.5f) * r.Cell, (j + 0.5f) * r.Cell))) cells.Add(j * r.Nx + i);
        return cells.ToArray();
    }

    /// <summary>A footprint's along-wall span and its distance from a wall (offsets as a door's: x along north and south, z along west and east).</summary>
    static (float Lo, float Hi, float Off) Span(DecoRoom room, DecoRect r, DecoWall wall)
    {
        var (min, max) = r.Bounds();
        return wall switch
        {
            DecoWall.North => (min.X, max.X, min.Y),
            DecoWall.South => (min.X, max.X, room.Depth - max.Y),
            DecoWall.West => (min.Y, max.Y, min.X),
            _ => (min.Y, max.Y, room.Width - max.X),
        };
    }

    /// <summary>How far a footprint stands off a wall.</summary>
    public static float Off(DecoRoom room, DecoRect r, DecoWall wall) => Span(room, r, wall).Off;

    static readonly DecoWall[] Walls = { DecoWall.North, DecoWall.South, DecoWall.West, DecoWall.East };

    /// <summary>The wall a footprint stands against (within <paramref name="within"/> of it), the nearest first; null for one out in the room.</summary>
    public static DecoWall? Against(DecoRoom room, DecoRect r, float within = 0.15f) =>
        Walls.Select(w => (w, Span(room, r, w).Off)).Where(t => t.Off <= within).OrderBy(t => t.Off).Select(t => (DecoWall?)t.w).FirstOrDefault();

    static bool Overlaps(float lo, float hi, DecoDoor span, float margin) => lo < span.Offset + span.Width / 2 + margin && hi > span.Offset - span.Width / 2 - margin;

    /// <summary>
    /// Stands in front of a window, taller than its sill (within 0.6 m of its wall, across its width; a fire not even beside one).
    /// Low pieces (a sofa, a table, a desk) sit under a window; a shelf, a wardrobe, a cabinet, a fireplace never stands before one.
    /// </summary>
    public static bool BeforeWindow(DecoForge forge, DecoRoom room, DecoPlacement pl)
    {
        if (pl.Support >= 0 || forge.Catalogue.Piece(pl.Piece) is not { } p || p.WalkOver || p.Mount == DecoMount.Ceiling) return false;
        DecoRect r = DecoLayout.Footprint(forge, pl);
        float top = DecoLayout.Heights(forge, pl).Hi, beside = p.Has("hearth") ? 0.5f : 0f;
        return room.Windows.Any(w => Span(room, r, w.At.Wall) is var s && s.Off <= 0.6f && Overlaps(s.Lo, s.Hi, w.At, beside) && top > w.Sill + 0.05f);
    }

    /// <summary>A fire lit anywhere but at a chimney breast: against the breast's wall, within the stack's width (a hand's play), so the flue goes up over it.</summary>
    public static bool OffFlue(DecoForge forge, DecoRoom room, DecoPlacement pl)
    {
        if (pl.Support >= 0 || !forge.Catalogue.Piece(pl.Piece).Has("hearth")) return false;
        DecoRect r = DecoLayout.Footprint(forge, pl);
        return !room.Flues.Any(f => Span(room, r, f.Wall) is var s && s.Off <= 0.3f && s.Lo >= f.Offset - f.Width / 2 - 0.1f && s.Hi <= f.Offset + f.Width / 2 + 0.1f);
    }

    /// <summary>Anything but the fire standing before a chimney breast (within 0.6 m of it, across its width): the breast is kept for the hearth.</summary>
    public static bool BeforeBreast(DecoForge forge, DecoRoom room, DecoPlacement pl)
    {
        if (pl.Support >= 0 || forge.Catalogue.Piece(pl.Piece) is not { } p || p.Has("hearth") || !DecoLayout.Blocks(forge, pl) || p.Mount == DecoMount.Ceiling) return false;
        DecoRect r = DecoLayout.Footprint(forge, pl);
        return room.Flues.Any(f => Span(room, r, f.Wall) is var s && s.Off <= 0.6f && Overlaps(s.Lo, s.Hi, f, 0f));
    }

    /// <summary>
    /// Stands against a wall with a doorway in its width, or a window it rises above the sill of (<paramref name="top"/>: its
    /// height; a bed's head or a sofa's back may sit under a sill where a small room has no solid wall for it).
    /// </summary>
    public static bool OpeningBehind(DecoRoom room, DecoRect r, float top = float.MaxValue) =>
        Against(room, r, 0.3f) is DecoWall w && Span(room, r, w) is var s
        && room.Windows.Where(x => top > x.Sill + 0.05f).Select(x => x.At).Concat(room.Doors).Any(o => o.Wall == w && Overlaps(s.Lo, s.Hi, o, 0f));

    /// <summary>The share of a room's open floor its standing furniture covers.</summary>
    public static float Share(DecoForge forge, DecoRoom room, IEnumerable<DecoPlacement> placements)
    {
        // Summed in a double as Enumerable.Sum does, and with no enumerator over a list (the planner asks this of every try).
        double sum = 0;
        if (placements is IReadOnlyList<DecoPlacement> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].Support < 0 && DecoLayout.Blocks(forge, list[i])) sum += Area(forge, list[i]);
        }
        else foreach (DecoPlacement pl in Standing(forge, placements)) sum += Area(forge, pl);
        return (float)sum / MathF.Max(1f, room.Width * room.Depth - room.Blocked.Count);
    }

    static float Area(DecoForge forge, DecoPlacement pl) => DecoLayout.Footprint(forge, pl) is var r ? 4 * r.U.Length() * r.V.Length() : 0;

    /// <summary>The long wall a narrow room is lined along: the one with fewer doorways in it (null: the room is wide enough).</summary>
    public static DecoWall? Lining(DecoRoom room)
    {
        if (MathF.Min(room.Width, room.Depth) >= Narrow) return null;
        var (a, b) = room.Width >= room.Depth ? (DecoWall.North, DecoWall.South) : (DecoWall.West, DecoWall.East);
        return room.Doors.Count(d => d.Wall == b) < room.Doors.Count(d => d.Wall == a) ? b : a;
    }

    /// <summary>A narrow room with something standing off its one lined wall (down its middle or along the other).</summary>
    public static bool OffLining(DecoForge forge, DecoRoom room, IEnumerable<DecoPlacement> placements) =>
        Lining(room) is DecoWall w && Standing(forge, placements).Any(pl => Off(room, DecoLayout.Footprint(forge, pl), w) > 0.15f);
}

/// <summary>
/// The rule that a walker a metre across gets from a doorway to every piece's use side (<see cref="DecoRules.Unreached"/>), kept
/// as a room is furnished a try at a time: the walk (<see cref="DecoWalk"/>) over the floor as its pieces stand open, and the use
/// strips of those that have one. A try asks <see cref="Reached"/>, then is kept (<see cref="Keep"/>) or taken up (<see cref="Undo"/>).
/// </summary>
public sealed class DecoUseSides
{
    readonly DecoForge _forge;
    readonly DecoWalk _walk;
    /// <summary>The pieces set down that have a use side, with its strip's cells; and this try's.</summary>
    readonly List<(DecoPlacement Piece, int[] Strip)> _kept = new(), _tried = new();
    /// <summary>How many of the planner's placements are taken in, and how many this try adds.</summary>
    int _taken, _trying;
    /// <summary>A piece set down has its use side cut off: for good, as pieces only ever take floor away.</summary>
    bool _cut;
    readonly int[] _bareAt;
    int _stamp;

    public DecoUseSides(DecoForge forge, DecoRoom room)
    {
        _forge = forge;
        var floor = new DecoRaster(room.Width, room.Depth, DecoPlanner.Cell);
        foreach (DecoRect b in room.Blocked) floor.Add(b, 1);
        List<int> starts = null;
        if (room.Doors.Count > 0)
        {
            starts = new List<int>();
            foreach (DecoDoor d in room.Doors) floor.DoorStarts(room, d, DecoRules.Walker, starts);
        }
        _walk = new DecoWalk(floor, DecoRules.Walker, starts, over: true);
        _bareAt = new int[floor.Nx * floor.Nz];
    }

    /// <summary>
    /// Whether every piece's use side is still reached with <paramref name="added"/> set down among <paramref name="placed"/> (those
    /// of the planner's set down without a try, a mine's supports or a ceiling's fitting, are taken in as they stand).
    /// </summary>
    public bool Reached(IReadOnlyList<DecoPlacement> placed, IReadOnlyList<DecoPlacement> added)
    {
        if (_taken < placed.Count)
        {
            for (; _taken < placed.Count; _taken++) Take(placed[_taken]);
            _walk.Settle();
            _cut |= Cut();
            Kept();
        }
        if (_cut) return false;
        foreach (DecoPlacement pl in added) Take(pl);
        _trying = added.Count;
        _walk.Settle();
        return !Cut();
    }

    /// <summary>The try stands: its pieces are set down.</summary>
    public void Keep()
    {
        Kept();
        _taken += _trying;
        _trying = 0;
    }

    /// <summary>The try is taken up again.</summary>
    public void Undo()
    {
        _walk.Undo();
        _tried.Clear();
        _trying = 0;
    }

    /// <summary>The pieces set down whose use side no one gets to, in the order they were set down.</summary>
    public List<DecoPlacement> Unreached() => _kept.Where(k => !Used(k.Strip)).Select(k => k.Piece).ToList();

    void Kept()
    {
        _walk.Keep();
        _kept.AddRange(_tried);
        _tried.Clear();
    }

    /// <summary>A piece standing in the way stands open on the floor (but a seat, pushed aside), and has its use strip looked for if it has one.</summary>
    void Take(DecoPlacement pl)
    {
        if (pl.Support >= 0 || !DecoLayout.Blocks(_forge, pl)) return;
        DecoPiece p = _forge.Catalogue.Piece(pl.Piece);
        if (DecoRules.Seat(p)) return;
        _walk.Lay(DecoRules.Open(_forge, pl));
        if (DecoRules.HasUseSide(p)) _tried.Add((pl, DecoRules.UseStrip(_forge, _walk.Floor, pl)));
    }

    /// <summary>Some use side is out of reach after the try: one of its own, or one set down before whose strip the try left bare.</summary>
    bool Cut()
    {
        foreach (var (_, strip) in _tried)
            if (!Used(strip)) return true;
        if (!_walk.Whole && _walk.Bare.Count == 0) return false;
        int bare = ++_stamp;
        foreach (int c in _walk.Bare) _bareAt[c] = bare;
        foreach (var (_, strip) in _kept)
            if ((_walk.Whole || Touches(strip, bare)) && !Used(strip)) return true;
        return false;
    }

    bool Touches(int[] strip, int bare)
    {
        foreach (int c in strip)
            if (_bareAt[c] == bare) return true;
        return false;
    }

    /// <summary>Someone reaches the strip just in front of it.</summary>
    bool Used(int[] strip)
    {
        foreach (int c in strip)
            if (_walk.Walked(c)) return true;
        return false;
    }
}
