using System.Collections.Generic;
using Godot;
using PoiGenerator.Gen;
using Slice.Player;
using Exposure = SurvivalVitals.Model.Exposure;
using Pos = SurvivalVitals.Model.Pos;

namespace Slice.Places;

/// <summary>
/// A place's rooms as shelter from the weather's air: a room is closed when its air can't reach
/// past the place's own cells or up into the sky (walls, glass, roof slopes and shut doors stop it;
/// an open or jammed door, a blown wall or a hole in the roof lets it through). A closed room's air
/// is held by the place (its memory, kept while the place is down), keyed by the room, and advanced by
/// the place's tick on the game's one clock (root-fix T2.3): with no life support it is the outside's
/// air, its temperature taken part of the way to comfortable (slice.json placeShelter).
/// </summary>
public partial class Place
{
    /// <summary>The most cells a closed room may have: past it the space is taken as open (a hall that size is all draughts).</summary>
    public const int ClosedRoomCells = 20000;

    /// <summary>What stops air: a full block, glass, a sealed door, the slopes a roof is made of, the shapes a wall is (a half, a thin wall, a chamfer) and a round thing's cut rim.</summary>
    static bool StopsAir(BlockType t) => t is BlockType.Cube or BlockType.Breakable or BlockType.Pane or BlockType.SealedDoor
        or BlockType.Ramp or BlockType.Corner or BlockType.InvCorner or BlockType.Half or BlockType.Partition
        or BlockType.Chamfer or BlockType.ChamferCorner or BlockType.ChamferInvCorner || BlockInfo.IsRoundCut(t);

    /// <summary>The closed rooms found since a door or a block last changed, each one's cells and its name; and every cell found that the air gets out from.</summary>
    readonly List<(HashSet<Int3> Cells, Int3 Key)> _spaces = new();
    readonly HashSet<Int3> _open = new();
    /// <summary>What they were found by: the doors, the blocks and the game clock then.</summary>
    (long Doors, BlockGrid Blocks, int Version, double At) _foundBy;

    /// <summary>When each held room was last asked for (<see cref="AirAt"/>), and how long after it one whose air has settled is let go, s of the clock.</summary>
    readonly Dictionary<Int3, double> _asked = new();
    const double LetGoSeconds = 10;

    /// <summary>Counts of a space taken, by a flood of its air (tests: none while nothing changes).</summary>
    public int Floods { get; private set; }

    /// <summary>
    /// The closed room a cell is in, by name, or null for one the air gets out from: the one answer its rooms' tick, a suit and food lying
    /// there all have. Found once for all the cells of a space, and anew when a door moves, at once, or a block changes, at once too but
    /// not twice in half a second (a wall being shot to pieces).
    /// </summary>
    Int3? RoomOf(Int3 cell)
    {
        BlockGrid blocks = Inst.Blocks;
        long doors = ShutDoors();
        double now = Memory.AirClock, since = now - _foundBy.At;
        if (blocks != _foundBy.Blocks || doors != _foundBy.Doors || blocks.Version != _foundBy.Version && since is < 0 or >= 0.5)
        {
            _foundBy = (doors, blocks, blocks.Version, now);
            _spaces.Clear();
            _open.Clear();
        }
        if (_open.Contains(cell)) return null;
        foreach (var (cells, name) in _spaces)
            if (cells.Contains(cell)) return name;
        if (ClosedRoom(cell, out Int3 key, out HashSet<Int3> seen, _open))
        {
            _spaces.Add((seen, key));
            return key;
        }
        // (From inside a shut door the air goes out both sides: what it reached is no one space.)
        if (_doors.Exists(d => d.IsShut && d.Cells != null && d.Cells.Contains(cell))) _open.Add(cell);
        else _open.UnionWith(seen);
        return null;
    }

    /// <summary>
    /// The air of the closed room a spot (a body's feet) is in, held by this place, or null where it is in no closed room. Made the
    /// first time it is asked for, as the place's tick would have it.
    /// </summary>
    public RoomAir AirAt(Vector3 feet)
    {
        if (RoomOf(CellAt(feet) + Int3.Up) is not Int3 key) return null;
        double now = Memory.AirClock;
        _asked[key] = now;
        if (!Memory.Air.TryGetValue(key, out RoomAir air))
        {
            Memory.Air[key] = air = new RoomAir(0, 0, now);
            Settle(air, key, true, now, settled: true);
        }
        return air;
    }

    /// <summary>
    /// One tick of its held rooms' air at <paramref name="clock"/> (the game's), whoever is in them: a closed room's eases part of the
    /// way from the outside's temperature to comfortable, its oxygen and toxicity the outside's; one let open is the outside's at once.
    /// One nobody has asked for in a while is let go once its air has settled: made again it would be the same.
    /// </summary>
    public void TickAir(double clock)
    {
        Memory.AirClock = clock;
        foreach (var (key, air) in Memory.Air)
        {
            double off = Settle(air, key, RoomOf(key) != null, clock);
            if (off > 0.05 || clock - _asked.GetValueOrDefault(key, double.NegativeInfinity) <= LetGoSeconds) continue;
            Memory.Air.Remove(key);
            _asked.Remove(key);
        }
    }

    /// <summary>
    /// A room's air brought to the clock: the outside's at its least cell, its temperature eased part way while it is closed (or
    /// <paramref name="settled"/> there already, a room's air first made). How far it still is from settled, °C.
    /// </summary>
    double Settle(RoomAir air, Int3 key, bool closed, double clock, bool settled = false)
    {
        Vector3 at = WorldOf(key, 0f);
        var climate = Places.Zone.Data.Rules.Climate;
        Exposure outside = Places.Zone.Outside(new Pos(at.X, at.Y, at.Z), clock, out double raw);
        double target = closed ? raw + (climate.SealedRoomC - raw) * climate.PlaceShelter : raw;
        air.Toward(clock, target, closed && !settled ? climate.PlaceEaseSeconds : 0, outside.OxygenPercent, outside.Toxic);
        return System.Math.Abs(target - air.Temperature);
    }

    /// <summary>Which doors are shut, as a hash (a door opening or shutting changes it).</summary>
    long ShutDoors()
    {
        long h = _doors.Count;
        for (int i = 0; i < _doors.Count; i++)
            if (_doors[i].IsShut) h = h * 31 + i + 1;
        return h;
    }

    /// <summary>A flood of the air from a cell: closed when it stays inside the place's own cells.</summary>
    public bool ClosedRoom(Int3 start) => ClosedRoom(start, out _, out _);

    /// <summary>The same, with the room's name among the place's: its least cell (the same from any cell in it), and the cells the air reached; out as soon as it comes to one <paramref name="known"/> to let out.</summary>
    bool ClosedRoom(Int3 start, out Int3 key, out HashSet<Int3> seen, HashSet<Int3> known = null)
    {
        Floods++;
        key = start;
        seen = new HashSet<Int3> { start };
        CellMask inside = Inst.Layout.Occupied;
        if (!inside[start] || StopsAir(Inst.Blocks.Get(start).Type)) return false;
        var shut = new HashSet<Int3>();
        foreach (Door d in _doors)
            if (d.IsShut && d.Cells != null)
                foreach (Int3 c in d.Cells) shut.Add(c);
        var open = new Queue<Int3>();
        open.Enqueue(start);
        while (open.Count > 0)
        {
            Int3 c = open.Dequeue();
            if (!inside[c]) return false; // out past the place's walls, or up into the sky
            if (c.Y < key.Y || c.Y == key.Y && (c.Z < key.Z || c.Z == key.Z && c.X < key.X)) key = c;
            foreach (Int3 step in Steps)
            {
                Int3 n = c + step;
                if (shut.Contains(n) || StopsAir(Inst.Blocks.Get(n).Type) || !seen.Add(n)) continue;
                if (seen.Count > ClosedRoomCells || known != null && known.Contains(n)) return false;
                open.Enqueue(n);
            }
        }
        return true;
    }

    static readonly Int3[] Steps = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };

    /// <summary>The two cells a door stands between, at its foot (tests: a room behind a door).</summary>
    public (Int3 A, Int3 B) DoorSides(Door d)
    {
        Int3 low = d.Cells[0];
        foreach (Int3 c in d.Cells)
            if (c.Y < low.Y) low = c;
        Int3 across = Mathf.Abs(d.Along.X) > 0.5f ? new Int3(0, 0, 1) : new Int3(1, 0, 0);
        return (low + across, low - across);
    }
}
