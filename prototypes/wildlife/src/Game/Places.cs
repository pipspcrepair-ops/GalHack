using System;
using System.Collections.Generic;
using Godot;

namespace Wildlife;

/// <summary>
/// A place built of 1 m blocks for the tests: a grid that starts solid and has its rooms carved
/// out, and the rooms described for the population function.
/// </summary>
public sealed class BlockPlace
{
    public readonly Vector3I Size;
    readonly bool[] _solid;
    public readonly PoiPlan Plan = new();
    public string Name = "";
    BlockSpace _space;

    public BlockPlace(Vector3I size)
    {
        Size = size;
        _solid = new bool[size.X * size.Y * size.Z];
        Array.Fill(_solid, true);
    }

    public bool Solid(int x, int y, int z) =>
        x < 0 || y < 0 || z < 0 || x >= Size.X || y >= Size.Y || z >= Size.Z || _solid[(y * Size.Z + z) * Size.X + x];

    public void Set(int x, int y, int z, bool solid)
    {
        if (x < 0 || y < 0 || z < 0 || x >= Size.X || y >= Size.Y || z >= Size.Z) return;
        _solid[(y * Size.Z + z) * Size.X + x] = solid;
        _space = null;
    }

    /// <summary>Opens a box of cells, min inclusive, max exclusive.</summary>
    public void Carve(Vector3I min, Vector3I max)
    {
        for (int y = min.Y; y < max.Y; y++)
        for (int z = min.Z; z < max.Z; z++)
        for (int x = min.X; x < max.X; x++) Set(x, y, z, false);
    }

    /// <summary>Fills a box of cells (cargo, machinery), min inclusive, max exclusive.</summary>
    public void Fill(Vector3I min, Vector3I max)
    {
        for (int y = min.Y; y < max.Y; y++)
        for (int z = min.Z; z < max.Z; z++)
        for (int x = min.X; x < max.X; x++) Set(x, y, z, true);
    }

    public BlockSpace Space => _space ??= new BlockSpace(Solid, Vector3I.Zero, Size);

    /// <summary>Carves a room and describes it for the population function.</summary>
    public PoiRoom Room(RoomKind kind, Vector3I min, Vector3I max, int depth, bool dark)
    {
        Carve(min, max);
        var room = new PoiRoom { Index = Plan.Rooms.Count, Kind = kind, Min = min, Max = max, Depth = depth, Dark = dark };
        Plan.Rooms.Add(room);
        return room;
    }

    public static void Link(PoiRoom a, PoiRoom b)
    {
        a.Links.Add(b.Index);
        b.Links.Add(a.Index);
    }

    /// <summary>Steps down from one floor to another along +Z (or -Z), each 1 m high and <paramref name="run"/> long.</summary>
    public void Stairs(int x0, int x1, int z0, int fromFloor, int toFloor, int run, int headroom)
    {
        int steps = Math.Abs(fromFloor - toFloor);
        int dir = toFloor < fromFloor ? -1 : 1;
        for (int i = 0; i <= steps; i++)
        {
            int floor = fromFloor + dir * i;
            Carve(new Vector3I(x0, floor, z0 + i * run), new Vector3I(x1, floor + headroom + (dir < 0 ? i : 0), z0 + (i + 1) * run));
        }
    }

    /// <summary>A vent grille: a 1 m opening a hand deep in a wall or ceiling, too small for anyone to follow.</summary>
    public void Vent(PoiRoom room, Vector3I cell, Vector3 normal)
    {
        Set(cell.X, cell.Y, cell.Z, false);
        // The grille is on the room's face of the cell; the creature waits behind it.
        Vector3 mouth = SpaceMath.Center(cell) + normal * 0.5f;
        room.Vents.Add((mouth, normal));
    }

    /// <summary>A doorway (2 wide, 3 high) between two rooms; the door shuts it.</summary>
    public void Door(PoiRoom into, Vector3I min, Vector3I max, Vector3 normal)
    {
        Carve(min, max);
        Vector3 at = new((min.X + max.X) * 0.5f, min.Y, (min.Z + max.Z) * 0.5f);
        into.Doors.Add((at, normal));
    }

    // ---- The tests' places --------------------------------------------------------

    /// <summary>
    /// An abandoned Freeholder outpost dug into a hillside, three levels deep: an entrance hall,
    /// a long corridor (a creeper on its ceiling, a vent in its wall,
    /// a side store behind a door), a dark room with moss on the floor and something waiting in
    /// the far corner, stairs down to a lower hall, and a deep, fungus-choked room with a nest.
    /// </summary>
    public static BlockPlace Outpost(ulong seed = 41)
    {
        var p = new BlockPlace(new Vector3I(42, 14, 36)) { Name = "Abandoned outpost" };
        p.Plan.Seed = seed;
        p.Plan.Theme = PoiTheme.Industrial;
        p.Plan.State = PlaceState.Abandoned;
        PoiRoom hall = p.Room(RoomKind.Entrance, new Vector3I(2, 9, 2), new Vector3I(10, 13, 10), 0, false);
        PoiRoom corridor = p.Room(RoomKind.Corridor, new Vector3I(10, 9, 5), new Vector3I(28, 12, 7), 0, true);
        PoiRoom dark = p.Room(RoomKind.Room, new Vector3I(28, 9, 2), new Vector3I(37, 13, 12), 0, true);
        PoiRoom store = p.Room(RoomKind.Room, new Vector3I(20, 9, 8), new Vector3I(25, 12, 12), 0, true);
        Link(hall, corridor);
        Link(corridor, dark);
        Link(corridor, store);
        p.Door(store, new Vector3I(21, 9, 7), new Vector3I(23, 12, 8), Vector3.Back);
        p.Vent(corridor, new Vector3I(16, 11, 4), Vector3.Back);
        p.Vent(dark, new Vector3I(37, 11, 7), Vector3.Left);
        // Down to the lower hall: stairs from the dark room's back wall.
        p.Stairs(31, 34, 12, 9, 5, 2, 3);
        PoiRoom lower = p.Room(RoomKind.Hall, new Vector3I(24, 5, 22), new Vector3I(38, 9, 32), 1, true);
        Link(dark, lower);
        // Deeper: stairs west from the lower hall into the nest room.
        PoiRoom passage = p.Room(RoomKind.Corridor, new Vector3I(16, 5, 26), new Vector3I(24, 8, 28), 1, true);
        Link(lower, passage);
        p.StairsX(16, 12, 26, 28, 5, 2);
        PoiRoom nest = p.Room(RoomKind.Vault, new Vector3I(2, 1, 18), new Vector3I(12, 7, 34), 2, true);
        Link(passage, nest);
        p.Vent(nest, new Vector3I(8, 6, 34), Vector3.Forward);
        // Crates and machinery in the hall and the store; a dead console in the dark room.
        p.Fill(new Vector3I(3, 9, 7), new Vector3I(5, 10, 9));
        p.Fill(new Vector3I(23, 9, 10), new Vector3I(25, 11, 12));
        p.Fill(new Vector3I(35, 9, 2), new Vector3I(37, 10, 4));
        p.Fill(new Vector3I(26, 5, 30), new Vector3I(28, 7, 32));
        return p;
    }

    /// <summary>Steps along X from x0 down to x1 (each 1 m lower) between z0 and z1.</summary>
    void StairsX(int x0, int x1, int z0, int z1, int fromFloor, int headroom)
    {
        int steps = Math.Abs(x0 - x1);
        for (int i = 0; i < steps; i++)
        {
            int floor = fromFloor - i;
            int x = x0 - i;
            Carve(new Vector3I(x - 1, floor, z0), new Vector3I(x, floor + headroom + i, z1));
        }
    }

    /// <summary>
    /// A crashed freighter's hold, level on the ground: ribs down the walls, cargo pods, a duct
    /// under the ceiling, and the engine room through a bulkhead at the back. Wreck nesters have
    /// built in the hold and the engine room.
    /// </summary>
    public static BlockPlace Hold(ulong seed = 7)
    {
        var p = new BlockPlace(new Vector3I(36, 12, 18)) { Name = "Derelict freighter" };
        p.Plan.Seed = seed;
        p.Plan.Theme = PoiTheme.Derelict;
        p.Plan.State = PlaceState.Abandoned;
        p.Plan.Derelict = true;
        PoiRoom airlock = p.Room(RoomKind.Entrance, new Vector3I(1, 2, 6), new Vector3I(5, 6, 12), 0, false);
        PoiRoom hold = p.Room(RoomKind.Hold, new Vector3I(5, 2, 2), new Vector3I(24, 9, 16), 1, true);
        PoiRoom engine = p.Room(RoomKind.EngineRoom, new Vector3I(26, 2, 4), new Vector3I(34, 8, 14), 1, true);
        p.Carve(new Vector3I(24, 2, 8), new Vector3I(26, 5, 10)); // the bulkhead hatch
        PoiRoom duct = p.Room(RoomKind.Duct, new Vector3I(7, 9, 8), new Vector3I(32, 10, 9), 1, true);
        Link(airlock, hold);
        Link(hold, engine);
        Link(hold, duct);
        // Ribs down both walls of the hold: pillars every 3 m.
        for (int x = 6; x < 24; x += 3)
        {
            p.Fill(new Vector3I(x, 2, 2), new Vector3I(x + 1, 9, 3));
            p.Fill(new Vector3I(x, 2, 15), new Vector3I(x + 1, 9, 16));
        }
        // Cargo pods, some burst.
        p.Fill(new Vector3I(8, 2, 4), new Vector3I(11, 4, 6));
        p.Fill(new Vector3I(14, 2, 11), new Vector3I(17, 5, 14));
        p.Fill(new Vector3I(19, 2, 4), new Vector3I(21, 3, 6));
        p.Fill(new Vector3I(28, 2, 5), new Vector3I(32, 5, 7)); // engine block
        p.Fill(new Vector3I(28, 2, 11), new Vector3I(32, 5, 13));
        // The duct opens into the hold and the engine room through grilles in its floor.
        p.Vent(hold, new Vector3I(12, 9, 8), Vector3.Down);
        p.Vent(engine, new Vector3I(30, 8, 8), Vector3.Down);
        return p;
    }
}
