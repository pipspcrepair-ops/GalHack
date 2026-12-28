#nullable enable
using System.Collections.Generic;
using System.Linq;
using GalHack;
using GalHack.Deco;
using NV2 = System.Numerics.Vector2;

namespace PoiGenerator.Gen;

/// <summary>
/// Sets a place's consoles once its rooms are furnished: they are lifted out first, each room is furnished as if it had none, and then its
/// consoles are set round what stands there: where they were planned if that is clear, else at the nearest free spot by a wall, else in the
/// place of a lesser piece (something that stores, or fills a corner). Never in the place of what the room is arranged round, nor of
/// anything people sit, work or sleep at; a room with no such spot goes without.
/// </summary>
public sealed class RoomConsoles
{
    /// <summary>The roles of a piece that may make room for a console.</summary>
    static readonly string[] Lesser = ["shelf", "cabinet", "locker", "crate", "bin", "plant", "cooler", "coat-stand"];

    /// <summary>Half of someone's width, in metres.</summary>
    const float Person = 0.34f;

    readonly PoiInstance _inst;
    readonly List<(TerminalLog Log, Block Block)> _up = new();
    Seats? _seats;

    /// <summary>The cells whose blocks this changed, as they are now: a place whose blocks are made again from its plan has them set again.</summary>
    public readonly Dictionary<Int3, Block> Changed = new();
    /// <summary>The consoles no spot was found for, by the room they were planned in.</summary>
    public readonly List<PlacedModule> Without = new();

    RoomConsoles(PoiInstance inst) => _inst = inst;

    /// <summary>Lifts every console out of a place, before its rooms are measured and furnished.</summary>
    public static RoomConsoles Lift(PoiInstance inst)
    {
        var all = new RoomConsoles(inst);
        foreach (TerminalLog t in inst.Terminals)
        {
            if (inst.Blocks.Get(t.Cell) is not { Type: BlockType.Terminal } b) continue;
            all._up.Add((t, b));
            inst.Blocks.Set(t.Cell, Block.Air);
        }
        return all;
    }

    /// <summary>
    /// Sets the consoles of a furnished room, its generic props gone (<see cref="RoomDecor.ClearProps"/>), and gives the plan's pieces that made
    /// room for one, by index. None is set on a cell of <paramref name="reserved"/> (what nothing may stand on).
    /// </summary>
    public HashSet<int> Settle(RoomDecor.Dressable room, DecoPlan plan, DecoForge forge, HashSet<Int3> reserved)
    {
        var gone = new HashSet<int>();
        var here = _up.Where(u => room.Own.Contains(u.Log.Cell)).ToList();
        if (here.Count == 0) return gone;
        _up.RemoveAll(here.Contains);
        // What is drawn over each cell of its floor, and how near someone gets to what stops them walking.
        var over = new Dictionary<Int3, List<int>>();
        var solid = new List<(int Piece, DecoRect Near)>();
        for (int i = 0; i < plan.Placements.Count; i++)
        {
            DecoPlacement pl = plan.Placements[i];
            if (pl.Support >= 0) continue; // (it goes or stays with what it stands on)
            DecoRect on = DecoLayout.Footprint(forge, pl);
            if (DecoLayout.Blocks(forge, pl)) solid.Add((i, on.Shrink(-Person)));
            foreach (Int3 c in RoomDecor.CellsOf(on, room.Corner, 0.05f))
            {
                if (!over.TryGetValue(c, out var at)) over[c] = at = new List<int>();
                at.Add(i);
            }
        }
        bool IsLesser(int i) => (plan.FocalGroup < 0 || plan.Placements[i].Group != plan.FocalGroup) && forge.Catalogue.Piece(plan.Placements[i].Piece) is { } p && Lesser.Any(p.Has);
        IEnumerable<int> At(Int3 c) => over.TryGetValue(c, out var at) ? at.Where(i => !gone.Contains(i)) : [];
        // (whoever stands before a console stands in the middle of its cell)
        IEnumerable<int> Round(Int3 c) => solid.Where(s => !gone.Contains(s.Piece) && s.Near.Contains(new NV2(c.X - room.Corner.X + 0.5f, c.Z - room.Corner.Z + 0.5f))).Select(s => s.Piece);
        _seats ??= new Seats(_inst);
        foreach (var (log, block) in here)
        {
            var spot = Spot(false, true) ?? Spot(true, true) ?? Spot(false, false) ?? Spot(true, false);
            if (spot is not var (cell, facing))
            {
                _inst.Terminals.Remove(log);
                Changed[log.Cell] = _inst.Blocks.Get(log.Cell);
                Without.Add(room.Module);
                continue;
            }
            foreach (int i in At(cell).Concat(Round(cell + facing.Vec())).ToList()) gone.Add(i);
            if (cell != log.Cell) Changed[log.Cell] = _inst.Blocks.Get(log.Cell);
            _inst.Blocks.Set(cell, block with { Facing = facing });
            Changed[cell] = _inst.Blocks.Get(cell);
            log.Cell = cell;
            _seats.Keep(cell);
            _seats.Keep(cell + facing.Vec());

            // The spot it was planned at as it stood there (own), or the nearest other one; with only lesser pieces in its way (lesser), or nothing.
            (Int3 Cell, Dir Facing)? Spot(bool lesser, bool own)
            {
                bool Open(Int3 c) => !reserved.Contains(c) && !_up.Any(u => u.Log.Cell == c) && At(c).All(i => lesser && IsLesser(i));
                bool Walk(Int3 c) => Round(c).All(i => lesser && IsLesser(i));
                bool Walked(Int3 c) => !Round(c).Any();
                if (own) return _seats!.Holds(log.Cell, block.Facing, room.Own, Open, Walk, Walked) ? (log.Cell, block.Facing) : null;
                return _seats!.Console(log.Cell, block.Facing, room.Own, Open, Walk, Walked);
            }
        }
        // (and whatever stood on what went)
        for (bool more = gone.Count > 0; more;)
        {
            more = false;
            for (int i = 0; i < plan.Placements.Count; i++) more |= gone.Contains(plan.Placements[i].Support) && gone.Add(i);
        }
        return gone;
    }

    /// <summary>Puts the consoles of every room that wasn't furnished back where they stood.</summary>
    public void Rest()
    {
        foreach (var (log, block) in _up) _inst.Blocks.Set(log.Cell, block);
        _up.Clear();
    }
}
