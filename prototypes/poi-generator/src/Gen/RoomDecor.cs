#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using NV2 = System.Numerics.Vector2;

namespace PoiGenerator.Gen;

/// <summary>
/// What the decorations library is asked to furnish in a place: each room's open interior, its doors, the
/// patches of its floor nothing may stand on, the place's state, age, exposure and tech. One source for the
/// game (the slice seats the plan as pieces), the viewer (shows the same rooms) and the tests (audit them),
/// so all three dress a room the same way from the same seed.
/// </summary>
public static class RoomDecor
{
    /// <summary>A room the library dresses: its <see cref="DecoRoom"/>, its floor corner (walk level), the floor's height in that cell and its own floor cells.</summary>
    public sealed record Dressable(PlacedModule Module, DecoRoom Room, Int3 Corner, float Floor, HashSet<Int3> Own);

    /// <summary>The top of a floor plate: a room laid with them stands its pieces on them.</summary>
    public const float PlateTop = Shapes.PlateTop;

    /// <summary>Every room of a place the library dresses, in module order (a hidden room, an odd shape or a cupboard keeps the generator's own props).</summary>
    public static List<Dressable> Rooms(PoiInstance inst)
    {
        var reserved = Reserved(inst, Openings(inst).ToList());
        NavGrid nav = inst.Nav();
        var rooms = new List<Dressable>();
        foreach (PlacedModule m in inst.Layout.Modules)
            if (Room(inst, m, nav, reserved) is { } r) rooms.Add(r);
        return rooms;
    }

    /// <summary>Whether a module is a room to the library, its roof on or gone: what may be furnished. Never a yard, a road or a corridor.</summary>
    public static bool Dresses(ModuleKind kind) => kind is ModuleKind.Room or ModuleKind.Hall or ModuleKind.Vault;

    /// <summary>The room the library dresses for a module, or null where the generator's props stay.</summary>
    public static Dressable? Room(PoiInstance inst, PlacedModule m, NavGrid nav, HashSet<Int3> reserved)
    {
        Layout layout = inst.Layout;
        if (!Dresses(m.Kind)) return null;
        if (inst.Extras.Secrets.Any(s => s.Module == m.Index)) return null; // a hidden room keeps what the generator left
        if (Interior(inst, m) is not { } room0) return null;
        var (y, x0, x1, z0, z1, height, open, floor) = room0;
        int w = x1 - x0 + 1, d = z1 - z0 + 1;
        // Far from a rectangle (what isn't its floor is kept clear below), or no more than a cupboard: the generator's props stay.
        // A big room of an odd shape is still dressed where it has floor (an L of a day room, a hall round a stair).
        if (open < MinCells || open < w * d * (open >= 60 ? 0.35f : 0.5f) || height < 2) return null;
        bool alien = (inst.Family.Style ?? "").StartsWith("alien_", StringComparison.Ordinal);
        var room = new DecoRoom
        {
            Width = w, Depth = d, Height = height, RoomId = m.Purpose, Tags = inst.Family.Tags.ToList(), State = inst.State.ToString().ToLowerInvariant(),
            Age = inst.AgeOf(m.Index) switch { Age.New => DecoAge.Fresh, Age.Preserved => DecoAge.Preserved, _ => DecoAge.OldWorld },
            Exposed = inst.ExposureOf(m.Index) != Exposure.Indoors,
            Tech = TechOf(inst),
            Set = alien ? "alien" : null,
            Seed = Hash.Of(inst.SpawnSeed, (ulong)m.Index + 1),
            // Its pieces' trim in the world's own paint, as worn as the place.
            KitTrim = inst.Paint is { } paint && !alien ? DecoRgb.Hex(paint.Weather(paint.Accent).ToString()) : null,
        };
        // Every way in is a door to keep clear, recorded or not (a house's inner doors are gaps in its walls).
        foreach (var (cells, _) in Ways(inst, m, y))
            if (Door(cells, x0, x1, z0, z1) is { } door) room.Doors.Add(door);
        Openings(inst, room, y, x0, x1, z0, z1, floor);
        // What the room's floor can't take, the library keeps clear from the start (the game's checks after are the last word):
        // another room's floor inside its box among it.
        var own = new HashSet<Int3>(m.Cells.Where(c => c.Y == y));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var c = new Int3(x, y, z);
                bool floored = own.Contains(c) && FloorAt(inst, nav, c) is float f && MathF.Abs(f - floor) < 0.01f
                    && (Clearable(inst.Blocks.Get(c + Int3.Up)) || inst.Blocks.Get(c + Int3.Up).Type is BlockType.Sign or BlockType.Cable or BlockType.Vine);
                var cell = new DecoRect(new NV2(x - x0 + 0.5f, z - z0 + 0.5f), new NV2(0.5f, 0), new NV2(0, 0.5f));
                // (Floor a way through keeps clear is walked on; what isn't floor is walked round.)
                if (!floored) room.Blocked.Add(cell);
                else if (reserved.Contains(c) || reserved.Contains(c + Int3.Up)) room.Kept.Add(cell);
            }
        return new Dressable(m, room, new Int3(x0, y, z0), floor, own);
    }

    /// <summary>
    /// A room's windows and chimney breasts, wall by wall along its box: a window's sill is the lowest glass (or empty frame)
    /// in the wall over the floor; a breast is the place's chimney stack (<see cref="LayoutExtras.Lasting"/>) standing in the wall.
    /// </summary>
    static void Openings(PoiInstance inst, DecoRoom room, int y, int x0, int x1, int z0, int z1, float floor)
    {
        BlockGrid g = inst.Blocks;
        foreach (DecoWall wall in new[] { DecoWall.North, DecoWall.South, DecoWall.West, DecoWall.East })
        {
            bool ns = wall is DecoWall.North or DecoWall.South;
            int a0 = ns ? x0 : z0, a1 = ns ? x1 : z1;
            Int3 At(int a) => wall switch { DecoWall.North => new Int3(a, y, z0 - 1), DecoWall.South => new Int3(a, y, z1 + 1), DecoWall.West => new Int3(x0 - 1, y, a), _ => new Int3(x1 + 1, y, a) };
            // (Glass, or an empty frame: a hole in the wall over a sill of wall, its pane gone in a ruin.)
            bool Glazed(int a, int k) => g.Get(At(a) + Int3.Up * k) is var b && (b.Role == Role.Window || k > 0 && b.IsAir && g.Get(At(a) + Int3.Up * (k - 1)) is { IsAir: false, Role: Role.Wall });
            float? Sill(int a) => Enumerable.Range(0, 4).Where(k => Glazed(a, k)).Select(k => (float?)MathF.Max(0f, k - floor)).FirstOrDefault();
            bool Flue(int a) => inst.Layout.Extras.Lasting.Contains(At(a) + Int3.Up) && g.Get(At(a) + Int3.Up).Role == Role.Decor;
            // Each run of window columns as one window, at its lowest sill; each run of stack columns as one breast.
            for (int a = a0; a <= a1; a++)
                if (Sill(a) is float sill)
                {
                    int b = a;
                    while (b + 1 <= a1 && Sill(b + 1) is float next) { sill = MathF.Min(sill, next); b++; }
                    room.Windows.Add((new DecoDoor(wall, a - a0 + (b - a + 1) / 2f, b - a + 1), sill));
                    a = b;
                }
            for (int a = a0; a <= a1; a++)
                if (Flue(a))
                {
                    int b = a;
                    while (b + 1 <= a1 && Flue(b + 1)) b++;
                    room.Flues.Add(new DecoDoor(wall, a - a0 + (b - a + 1) / 2f, b - a + 1));
                    a = b;
                }
        }
    }

    /// <summary>An opening's cells at a room's floor as the library's door on the wall of the room's box (x0..x1, z0..z1) it stands in (null if none).</summary>
    public static DecoDoor? Door(List<Int3> at, int x0, int x1, int z0, int z1)
    {
        if (at.Count == 0) return null;
        Int3 c = at.Aggregate(Int3.Min);
        float width = at.Count;
        if (c.Z < z0) return new DecoDoor(DecoWall.North, c.X - x0 + width / 2, width);
        if (c.Z > z1) return new DecoDoor(DecoWall.South, c.X - x0 + width / 2, width);
        if (c.X < x0) return new DecoDoor(DecoWall.West, c.Z - z0 + width / 2, width);
        if (c.X > x1) return new DecoDoor(DecoWall.East, c.Z - z0 + width / 2, width);
        return null;
    }

    /// <summary>
    /// Every way into a room at its floor (level <paramref name="y"/>): the doorways the plan recorded and the way in,
    /// and any opening in a wall between its floor and another room's (a house's inner doors are gaps in its walls).
    /// Each is its cells in the wall, side by side, and the module beyond (-1: outside).
    /// </summary>
    public static List<(List<Int3> Cells, int From)> Ways(PoiInstance inst, PlacedModule m, int y, Dictionary<Int3, int>? of = null)
    {
        Layout layout = inst.Layout;
        var ways = new List<(List<Int3> Cells, int From)>();
        foreach (Doorway dw in layout.Doorways.Where(dw => dw.ModuleA == m.Index || dw.ModuleB == m.Index))
            if (dw.Cells.Where(c => c.Y == y).ToList() is { Count: > 0 } at) ways.Add((at, dw.ModuleA == m.Index ? dw.ModuleB : dw.ModuleA));
        if (m.Index == layout.EntranceModule && layout.ExitCells.Where(c => c.Y == y).ToList() is { Count: > 0 } exit) ways.Add((exit, -1));
        of ??= ModuleOf(layout);
        var taken = new HashSet<Int3>(ways.SelectMany(w => w.Cells));
        var gaps = new Dictionary<Int3, int>();
        foreach (Int3 c in m.Cells.Where(c => c.Y == y))
            foreach (Dir h in Dirs.Horizontal)
            {
                Int3 gap = c + h.Vec();
                if (taken.Contains(gap) || of.ContainsKey(gap) || !Passable(inst.Blocks.Get(gap)) || !Passable(inst.Blocks.Get(gap + Int3.Up))) continue;
                if (of.TryGetValue(gap + h.Vec(), out int from) && from != m.Index) gaps.TryAdd(gap, from);
            }
        // An opening is its cells side by side along the wall.
        while (gaps.Count > 0)
        {
            var (seed, from) = gaps.First();
            var cells = new List<Int3> { seed };
            gaps.Remove(seed);
            for (int k = 0; k < cells.Count; k++)
                foreach (Dir h in Dirs.Horizontal)
                    if (gaps.TryGetValue(cells[k] + h.Vec(), out int f) && f == from) { cells.Add(cells[k] + h.Vec()); gaps.Remove(cells[k] + h.Vec()); }
            ways.Add((cells, from));
        }
        return ways;
    }

    /// <summary>An opening's cell: open, a door in it, or the floor's finish run through it.</summary>
    static bool Passable(Block b) => b.IsAir || b.Type == BlockType.Door || b.Type == BlockType.Plate && b.Role == Role.Floor;

    /// <summary>Which module each cell belongs to (the first that claims it).</summary>
    public static Dictionary<Int3, int> ModuleOf(Layout layout)
    {
        var of = new Dictionary<Int3, int>();
        foreach (PlacedModule m in layout.Modules)
            foreach (Int3 c in m.Cells) of.TryAdd(c, m.Index);
        return of;
    }

    /// <summary>The generator's generic props in a dressed room go (and a barricade it stacked): the library's pieces stand there instead, so nothing is drawn one inside another. The cells go in <paramref name="cleared"/>.</summary>
    public static void ClearProps(PoiInstance inst, Dressable room, ICollection<Int3>? cleared = null)
    {
        int y = room.Corner.Y, x0 = room.Corner.X, z0 = room.Corner.Z, x1 = x0 + (int)room.Room.Width - 1, z1 = z0 + (int)room.Room.Depth - 1;
        foreach (Int3 c in room.Module.Cells)
        {
            if (c.Y != y && c.Y != y + 1) continue;
            if (c.X < x0 || c.X > x1 || c.Z < z0 || c.Z > z1) continue;
            Block b = inst.Blocks.Get(c);
            if (!(b.Role == Role.Prop || b.Role == Role.Story && b.Type == BlockType.Barricade)) continue;
            inst.Blocks.Set(c, Block.Air);
            cleared?.Add(c);
        }
    }

    /// <summary>The fewest open floor cells a room needs to be furnished by the library: a washroom of 2 by 2 m is a room, a cupboard is not.</summary>
    public const int MinCells = 4;

    /// <summary>
    /// A module's open interior: the level you walk on (the lowest with floor: the architect's modules
    /// start at it, a kit's a layer of floor below), the floor's height in it (bare, or laid with plates:
    /// as most of its cells are), its box and clear height, and its cells with that floor.
    /// </summary>
    public static (int Y, int X0, int X1, int Z0, int Z1, float Height, int Cells, float Floor)? Interior(PoiInstance inst, PlacedModule m)
    {
        NavGrid nav = inst.Nav();
        foreach (int y in new[] { m.Min.Y, m.Min.Y + 1 })
        {
            var floors = m.Cells.Where(c => c.Y == y).Select(c => (Cell: c, Floor: FloorAt(inst, nav, c))).Where(t => t.Floor != null).ToList();
            if (floors.Count == 0) continue;
            float floor = floors.GroupBy(t => t.Floor!.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            var inside = floors.Where(t => t.Floor == floor).Select(t => t.Cell).ToList();
            int x0 = inside.Min(c => c.X), x1 = inside.Max(c => c.X), z0 = inside.Min(c => c.Z), z1 = inside.Max(c => c.Z);
            int height = 0;
            // (Measured over the floor nearest its middle: an L's middle may be no floor of it.)
            Int3 mid = inside.MinBy(c => Math.Abs(2 * c.X - x0 - x1) + Math.Abs(2 * c.Z - z0 - z1));
            for (int h = 0; h < 12; h++, height++)
            {
                Block b = inst.Blocks.Get(mid + Int3.Up * h);
                if (!Open(b) && !(h == 0 && b.Type == BlockType.Plate)) break;
            }
            // (A dropped ceiling's panel is the upper half of its cell: half a metre more.)
            float clear = height + (inst.Blocks.Get(mid + Int3.Up * height) is { Type: BlockType.Half, Facing: Dir.Up } ? 0.5f : 0f);
            return (y, x0, x1, z0, z1, clear, inside.Count, floor);
        }
        return null;
    }

    /// <summary>A cell a room's interior may have: air, or something the generator set down in it.</summary>
    static bool Open(Block b) => b.IsAir || b.Role is Role.Prop or Role.Loot or Role.Terminal or Role.Story or Role.Debris or Role.Growth or Role.Core or Role.Traverse or Role.Hazard
        || b.Role == Role.Decor && b.Type is BlockType.Beam or BlockType.Pipe; // (joists and a pipe run under a ceiling leave the room its height)

    /// <summary>
    /// The floor in a walk-level cell, as a height above the cell's bottom, or null where there's nothing a
    /// piece could stand on: it's bare over a full block or the ground (0), or laid with a floor plate on
    /// one (<see cref="PlateTop"/>). A stair, a hole, a ledge or a prop under it is no floor.
    /// </summary>
    public static float? FloorAt(PoiInstance inst, NavGrid nav, Int3 c)
    {
        Block b = inst.Blocks.Get(c), under = inst.Blocks.Get(c + Int3.Down);
        bool firm = under.IsAir ? nav.IsRock(c + Int3.Down) : BlockInfo.IsFullCube(under.Type) || under.Type == BlockType.Lattice;
        if (!firm) return null;
        if (b.Type == BlockType.Plate && b.Role == Role.Floor) return PlateTop;
        return Clearable(b) ? 0f : null;
    }

    /// <summary>What a piece may be drawn in: air, the generator's props (they go from a dressed room) and its loose litter (cleared where a piece lies).</summary>
    public static bool Clearable(Block b) => b.IsAir || b.Role == Role.Prop || b.Role == Role.Story && b.Type == BlockType.Barricade
        || b.Role == Role.Debris && b.Type is BlockType.Ash or BlockType.Scatter or BlockType.Rubble or BlockType.Plant or BlockType.Puddle or BlockType.Crate or BlockType.Scorch;

    /// <summary>The place's tech level for the library (the settlement's or layout's own until the world's profile gives one), or any.</summary>
    public static DecoTech? TechOf(PoiInstance inst) => (inst.Layout.Variant?.Tech ?? "") switch
    {
        "low" => DecoTech.Low,
        "mid" => DecoTech.Mid,
        "high" => DecoTech.High,
        // Otherwise the world's own era for it (the old world's for a ruin, the living's for a lived-in place).
        _ => inst.Tech switch
        {
            TechLevel.Low => DecoTech.Low,
            TechLevel.Mid => DecoTech.Mid,
            TechLevel.High => DecoTech.High,
            _ => inst.Family.Tags.Contains("settlement") ? DecoTech.Low : null,
        },
    };

    /// <summary>Cells the dressing must leave clear: fixtures, ways up and down, doorways and a step inside them.</summary>
    public static HashSet<Int3> Reserved(PoiInstance inst, List<(Int3 A, Int3 B)> openings)
    {
        var r = new HashSet<Int3>();
        foreach (LootCache c in inst.Caches) r.Add(c.Cell);
        foreach (TerminalLog t in inst.Terminals) r.Add(t.Cell);
        if (inst.HasCore) r.Add(inst.CoreCell);
        foreach (var (p, b) in inst.Blocks.Blocks())
        {
            if (b.Type is BlockType.Ladder or BlockType.Stair or BlockType.Ramp or BlockType.Door or BlockType.Breakable or BlockType.Remains)
                r.Add(p);
            // A ladder's ends: the floor beside its foot you step on from, and the landing a level over its top you step off onto, with headroom.
            if (b.Type != BlockType.Ladder) continue;
            bool foot = inst.Blocks.Get(p + Int3.Down).Type != BlockType.Ladder, top = inst.Blocks.Get(p + Int3.Up).Type != BlockType.Ladder;
            foreach (Dir h in Dirs.Horizontal)
            {
                if (foot) { r.Add(p + h.Vec()); r.Add(p + h.Vec() + Int3.Up); }
                if (top) { r.Add(p + Int3.Up + h.Vec()); r.Add(p + Int3.Up * 2 + h.Vec()); }
            }
        }
        foreach (Doorway d in inst.Layout.Doorways)
            foreach (Int3 c in d.Cells)
                foreach (Dir h in Dirs.Horizontal) r.Add(c + h.Vec());
        // Where two modules' floors meet with no doorway (a mine's drifts run into each other, a hall opens
        // on a passage), the way through stays clear as a doorway's does: nothing is stood across it.
        foreach (var (a, b) in openings)
        {
            r.Add(a);
            r.Add(b);
        }
        foreach (Int3 c in inst.Layout.ExitCells)
            foreach (Dir h in Dirs.Horizontal) r.Add(c + h.Vec());
        foreach (LiftShaft s in inst.Extras.Lifts)
            foreach (Int3 f in s.Footprint)
                foreach (int y in s.StopWalkY)
                    foreach (Dir h in Dirs.Horizontal) { r.Add(f with { Y = y }); r.Add((f + h.Vec()) with { Y = y }); }
        foreach (SecretRoom s in inst.Extras.Secrets)
        {
            Int3 front = s.WallCells.Count > 0 ? FoundFrom(inst, s) : default;
            foreach (Int3 c in s.WallCells)
            {
                r.Add(c);
                r.Add(c + front); // the panel stays in view: nothing stands in front of it
                r.Add(c + front * 2);
            }
            foreach (Int3 c in s.TellCells) r.Add(c);
        }
        return r;
    }

    /// <summary>The way out of a hidden room's breakable wall toward the room it is found from (a unit step).</summary>
    public static Int3 FoundFrom(PoiInstance inst, SecretRoom s)
    {
        Int3 f = s.Facing.Vec(), wall = s.WallCells[0];
        PlacedModule hidden = inst.Layout.Modules[s.Module];
        Int3 a = wall + f;
        bool intoHidden = a.X >= hidden.Min.X && a.X <= hidden.Max.X && a.Z >= hidden.Min.Z && a.Z <= hidden.Max.Z;
        return intoHidden ? f * -1 : f;
    }

    /// <summary>
    /// The places two modules open into each other with no doorway: a walkable cell of one beside a walkable
    /// cell of the other (a mine's drifts and stopes, a hangar floor and its passage). Each pair once.
    /// </summary>
    public static IEnumerable<(Int3 A, Int3 B)> Openings(PoiInstance inst)
    {
        var nav = inst.Nav();
        var of = ModuleOf(inst.Layout);
        // Walkable as the place will stand: the generator's props and litter go from a dressed room.
        bool Walk(Int3 c) => nav.Standable(c) || FloorAt(inst, nav, c) != null && Clearable(inst.Blocks.Get(c + Int3.Up));
        foreach (var (c, mi) in of)
            foreach (Dir h in new[] { Dir.East, Dir.South })
            {
                Int3 n = c + h.Vec();
                if (of.TryGetValue(n, out int ni) && ni != mi && Walk(c) && Walk(n)) yield return (c, n);
            }
    }

    /// <summary>The floor cells a footprint covers (room metres from a corner cell), shrunk by a margin.</summary>
    public static IEnumerable<Int3> CellsOf(DecoRect rect, Int3 corner, float margin)
    {
        DecoRect r = rect.Shrink(margin);
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (NV2 c in r.Corners())
        {
            minX = MathF.Min(minX, c.X); maxX = MathF.Max(maxX, c.X);
            minZ = MathF.Min(minZ, c.Y); maxZ = MathF.Max(maxZ, c.Y);
        }
        for (int z = (int)MathF.Floor(minZ); z <= (int)MathF.Floor(maxZ); z++)
            for (int x = (int)MathF.Floor(minX); x <= (int)MathF.Floor(maxX); x++)
                yield return new Int3(corner.X + x, corner.Y, corner.Z + z);
    }
}
