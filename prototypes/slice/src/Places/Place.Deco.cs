using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using Godot;
using PoiGenerator.Gen;
using static PoiGenerator.Gen.RoomDecor;
using Slice.Game;
using Layers = GalHack.Physics.Layers;
using NV2 = System.Numerics.Vector2;

namespace Slice.Places;

/// <summary>
/// The decorations library: catalogue, forge, arrangements and the mesh cache. What ships is loaded once for the game (<see cref="Shared"/>);
/// every world dresses from its own (<see cref="Slice.Surface.SurfaceZone.Decor"/>), as the streets have theirs (PlanetSurface.Infra.InfraDeco):
/// its looks are worn its way and in its paint, so they go with it (one for the game grew by every world's, 50 to 100 MB a fold).
/// </summary>
public sealed class Decor
{
    public readonly DecoCatalogue Catalogue;
    public readonly DecoForge Forge;
    public readonly DecoPoi Poi;
    public readonly DecoMeshCache Meshes;

    /// <summary>The library in a folder: one missing or unreadable there throws, naming it.</summary>
    public Decor(string dir)
    {
        Catalogue = DecoCatalogue.LoadDirectory(dir);
        Forge = new DecoForge(Catalogue);
        Poi = new DecoPoi(Forge, DecoArrangements.LoadDirectory(dir, Catalogue));
        Meshes = new DecoMeshCache(Forge);
    }

    /// <summary>A world's own, with no looks made yet: the catalogue and the arrangements are the shipped ones.</summary>
    public Decor(Decor shipped)
    {
        Catalogue = shipped.Catalogue;
        Forge = new DecoForge(Catalogue);
        Poi = new DecoPoi(Forge, shipped.Poi.Arrangements);
        Meshes = new DecoMeshCache(Forge);
    }

    static Decor _shared;

    /// <summary>
    /// The library as shipped. One that can't be read throws (<see cref="Decor(string)"/>), never a null that leaves every room bare. In play
    /// its looks are only those of pieces as made, set by hand or held up to be: one a piece of the catalogue at most.
    /// </summary>
    public static Decor Shared
    {
        get => _shared ??= new Decor(GameData.SharedPath("Items", "data"));
    }

    /// <summary>
    /// Works out how each room of a place is dressed (worker-safe): the room's interior, its doors,
    /// state, age (new, old-world or preserved), exposure and tech go to the library, which arranges
    /// its pieces as the room was used and then left. Pieces that would stand on a cache, a
    /// terminal, a ladder, a stair or in a doorway are left out, and the generator's
    /// generic props are cleared from a dressed room so nothing overlaps.
    /// </summary>
    public Dictionary<int, PlaceRoom> Plan(PlaceMemory memory)
    {
        PoiInstance inst = memory.Inst;
        Layout layout = inst.Layout;
        var rooms = new Dictionary<int, PlaceRoom>();
        RoomConsoles consoles = RoomConsoles.Lift(inst); // (a room is furnished as if it had none, and they are set round its furniture)
        var openings = GalHack.Testing.AllocMeter.Measure("    openings", () => RoomDecor.Openings(inst).ToList());
        var reserved = GalHack.Testing.AllocMeter.Measure("    reserved", () => RoomDecor.Reserved(inst, openings));
        NavGrid nav = GalHack.Testing.AllocMeter.Measure("    nav", () => inst.Nav());
        foreach (PlacedModule m in layout.Modules)
        {
            if (GalHack.Testing.AllocMeter.Measure("    room shape", () => RoomDecor.Room(inst, m, nav, reserved)) is not { } dressable) continue;
            var (_, room, corner, floor, own) = dressable;
            DecoPlan plan = GalHack.Testing.AllocMeter.Measure("    planner", () => Poi.Dress(room, inst.Kit?.Id)); // a planner fault is the place's build's (PoiPlaces reports it)
            var placeRoom = new PlaceRoom { Module = m.Index, Corner = corner, Floor = floor, Room = room, Plan = plan };
            // Pieces on a reserved cell (or standing on one that is), or not standing as they're drawn, are left out.
            // The generator's generic props in this room go: the library's pieces stand there instead, so nothing is drawn one inside another.
            RoomDecor.ClearProps(inst, dressable, memory.Cleared);
            var dropped = GalHack.Testing.AllocMeter.Measure("    consoles", () => consoles.Settle(dressable, plan, Forge, reserved));
            var touched = new Dictionary<int, HashSet<Int3>>();
            for (int i = 0; i < plan.Placements.Count; i++)
            {
                DecoPlacement pl = plan.Placements[i];
                if (pl.Support >= 0 && dropped.Contains(pl.Support)) { dropped.Add(i); continue; }
                foreach (Int3 c in CellsOf(DecoLayout.Footprint(Forge, pl), placeRoom.Corner, 0.05f))
                    if (reserved.Contains(c) || reserved.Contains(c + Int3.Up)) { dropped.Add(i); break; }
                if (dropped.Contains(i)) continue;
                var cells = new HashSet<Int3>();
                if (!Rests(inst, nav, pl, placeRoom, own, cells)) dropped.Add(i);
                else touched[i] = cells;
            }
            var kept = memory.DecoTaken.GetValueOrDefault(m.Index) ?? new HashSet<int>();
            foreach (int i in dropped) kept.Add(i);
            if (kept.Count > 0) memory.DecoTaken[m.Index] = kept;
            for (int i = 0; i < plan.Placements.Count; i++)
            {
                if (kept.Contains(i) || !DecoLayout.Blocks(Forge, plan.Placements[i])) continue;
                var blocking = Blocking(plan.Placements[i], placeRoom);
                // A solid piece whose collision a person would meet in a doorway, an opening or by a cache goes, with what's on it.
                if (blocking.Any(reserved.Contains))
                {
                    foreach (int j in Carried(plan, i)) kept.Add(j);
                    continue;
                }
                placeRoom.Solid.Add(i);
                placeRoom.Blocking[i] = blocking;
            }
            placeRoom.Solid.RemoveWhere(kept.Contains);
            foreach (int i in placeRoom.Solid) placeRoom.Cells.UnionWith(placeRoom.Blocking[i]);
            if (kept.Count > 0) memory.DecoTaken[m.Index] = kept;
            // Its loose litter goes wherever a piece lies.
            foreach (var (i, cells) in touched)
                if (!kept.Contains(i))
                    foreach (Int3 c in cells)
                        if (!inst.Blocks.Get(c).IsAir && Clearable(inst.Blocks.Get(c)))
                        {
                            inst.Blocks.Set(c, Block.Air);
                            memory.Cleared.Add(c);
                        }
            rooms[m.Index] = placeRoom;
        }
        consoles.Rest();
        foreach (var (c, b) in consoles.Changed) memory.Set[c] = b;
        GalHack.Testing.AllocMeter.Measure("    ways kept open", () => KeepWaysOpen(memory, rooms, openings));
        return rooms;
    }

    /// <summary>
    /// Whether a piece stands as it is drawn: whatever it lays on the floor (its feet, a broken one's
    /// fragments, a burnt one's ash) lies on floor at the room's own height, never over a hole, a step,
    /// a stair or a ledge; none of it is drawn inside a block; and one up a wall or under a ceiling has
    /// that wall or ceiling still there. It stands on its own room's floor (<paramref name="own"/>), not on
    /// another's that its box takes in. <paramref name="cells"/> gets the cells it is drawn in.
    /// </summary>
    bool Rests(PoiInstance inst, NavGrid nav, DecoPlacement pl, PlaceRoom room, HashSet<Int3> own, HashSet<Int3> cells)
    {
        DecoPiece piece = Forge.Catalogue.Piece(pl.Piece);
        // The mesh is worked out here, off the main thread (the forge keeps it).
        DecoMeshData mesh = Forge.Mesh(pl.Look);
        System.Numerics.Matrix4x4 at = pl.Transform;
        bool onFloor = pl.Support < 0 && piece.Mount is DecoMount.Floor or DecoMount.Top;
        // The middle of what is drawn (a fallen piece lies off where it stood).
        System.Numerics.Vector3 mid = System.Numerics.Vector3.Transform((mesh.Min + mesh.Max) / 2, at);
        var centre = new NV2(mid.X, mid.Z);
        var floors = new HashSet<Int3>();
        // Most pieces stand clear of everything: if every cell of the box round all of it is clear (and floor at
        // the room's height under it), that is enough, and the vertices needn't be walked one by one.
        if (pl.Support < 0 && onFloor && ClearBox(inst, nav, mesh, at, room, own, cells)) return true;
        cells.Clear();
        foreach (DecoSurfaceData s in mesh.Surfaces)
            foreach (System.Numerics.Vector3 v0 in s.Positions)
            {
                System.Numerics.Vector3 v = System.Numerics.Vector3.Transform(v0, at);
                Int3 c = CellOf(room, centre, v);
                cells.Add(c);
                if (onFloor && v.Y < 0.03f) floors.Add(c with { Y = room.Corner.Y });
            }
        foreach (Int3 c in cells)
        {
            Block b = inst.Blocks.Get(c);
            if (Clearable(b) || b.Type is BlockType.Sign or BlockType.Cable or BlockType.Vine) continue;
            if (c.Y == room.Corner.Y && b.Type == BlockType.Plate && b.Role == Role.Floor) continue;
            return false;
        }
        foreach (Int3 c in floors)
            if (!own.Contains(c) || FloorAt(inst, nav, c) is not float f || MathF.Abs(f - room.Floor) > 0.01f) return false;
        if (pl.Support >= 0 || onFloor) return true;
        if (piece.Mount == DecoMount.Ceiling)
        {
            // Under a ceiling: the ceiling over all of it, a slab of full blocks (a pipe, a rail or a lamp overhead is
            // no ceiling: a courtyard's ceiling piece hung in the air under one).
            foreach (Int3 c in CellsOf(DecoLayout.Footprint(Forge, pl), room.Corner, 0.05f))
            {
                Int3 over = c with { Y = room.Corner.Y + (int)MathF.Floor(room.Floor + pl.Y + piece.Height + 0.05f) };
                if (!(inst.Blocks.Get(over) is var b && (b.IsAir ? nav.IsRock(over) : BlockInfo.IsFullCube(b.Type)))) return false;
            }
            return true;
        }
        // Up a wall: the wall behind it, all along its back and from its foot to its top (an opening into
        // the next room is no wall to hang a rack on).
        NV2 back = DecoGeo.Yaw(new NV2(0, 1), pl.Yaw), side = new(-back.Y, back.X);
        // The wall's face toward the piece must be whole: a coved or panelled wall (Shaping) is set back there.
        Dir face = MathF.Abs(back.X) > MathF.Abs(back.Y) ? (back.X > 0 ? Dir.West : Dir.East) : (back.Y > 0 ? Dir.North : Dir.South);
        foreach (float a in new[] { -0.4f, 0f, 0.4f })
            foreach (float h in new[] { pl.Y + 0.1f, pl.Y + piece.Height - 0.1f })
            {
                NV2 behind = new NV2(pl.X, pl.Z) + back * (piece.Depth / 2f + 0.1f) + side * (a * piece.Width);
                var c = new Int3(room.Corner.X + (int)MathF.Floor(behind.X), room.Corner.Y + (int)MathF.Floor(room.Floor + h), room.Corner.Z + (int)MathF.Floor(behind.Y));
                if (!nav.Solid(c) || inst.Blocks.Get(c) is var wb && (BlockInfo.IsShaped(wb.Type) || wb.Type == BlockType.Ramp) && !Shapes.FlatToward(wb, face)) return false;
            }
        return true;
    }

    /// <summary>
    /// The cell a corner of a piece is drawn in (<paramref name="v"/>: in room metres, as placed), a hair (a centimetre at
    /// most) in toward the middle of what is drawn (<paramref name="centre"/>): a face flush with a wall isn't in it. The box
    /// round all of a piece (<see cref="ClearBox"/>) takes in every such cell of its corners.
    /// </summary>
    public static Int3 CellOf(PlaceRoom room, NV2 centre, System.Numerics.Vector3 v)
    {
        var flat = new NV2(v.X, v.Z);
        NV2 inward = centre - flat;
        flat += new NV2(MathF.Sign(inward.X) * MathF.Min(0.01f, MathF.Abs(inward.X)), MathF.Sign(inward.Y) * MathF.Min(0.01f, MathF.Abs(inward.Y)));
        return new Int3(room.Corner.X + (int)MathF.Floor(flat.X), room.Corner.Y + (int)MathF.Floor(room.Floor + MathF.Max(v.Y, 0f) + 0.005f), room.Corner.Z + (int)MathF.Floor(flat.Y));
    }

    /// <summary>Whether every cell of the box round a floor piece's mesh is clear and floored at the room's height (the cells go in <paramref name="cells"/>).</summary>
    static bool ClearBox(PoiInstance inst, NavGrid nav, DecoMeshData mesh, System.Numerics.Matrix4x4 at, PlaceRoom room, HashSet<Int3> own, HashSet<Int3> cells)
    {
        // The box of the drawn vertices themselves (a fallen piece's stored bounds can be its standing ones).
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, top = 0f;
        foreach (DecoSurfaceData s in mesh.Surfaces)
            foreach (System.Numerics.Vector3 p in s.Positions)
            {
                var v = System.Numerics.Vector3.Transform(p, at);
                x0 = MathF.Min(x0, v.X); x1 = MathF.Max(x1, v.X); z0 = MathF.Min(z0, v.Z); z1 = MathF.Max(z1, v.Z); top = MathF.Max(top, v.Y);
            }
        if (x0 > x1) return false;
        int cx0 = room.Corner.X + (int)MathF.Floor(x0 + 0.01f), cx1 = room.Corner.X + (int)MathF.Floor(x1 - 0.01f);
        int cz0 = room.Corner.Z + (int)MathF.Floor(z0 + 0.01f), cz1 = room.Corner.Z + (int)MathF.Floor(z1 - 0.01f);
        int cy1 = room.Corner.Y + (int)MathF.Floor(room.Floor + top + 0.005f);
        for (int z = cz0; z <= cz1; z++)
            for (int x = cx0; x <= cx1; x++)
            {
                var floor = new Int3(x, room.Corner.Y, z);
                if (!own.Contains(floor) || FloorAt(inst, nav, floor) is not float f || MathF.Abs(f - room.Floor) > 0.01f) return false;
                for (int y = room.Corner.Y; y <= cy1; y++)
                {
                    var c = new Int3(x, y, z);
                    Block b = inst.Blocks.Get(c);
                    if (!Clearable(b) && !(y == room.Corner.Y && b.Type == BlockType.Plate && b.Role == Role.Floor) && b.Type is not (BlockType.Sign or BlockType.Cable or BlockType.Vine)) return false;
                    cells.Add(c);
                }
            }
        return true;
    }

    /// <summary>
    /// The dressing never closes a way the architect checked: every doorway, stair, cache
    /// and hidden wall reachable on the bare blocks stays reachable round the solid pieces. A piece
    /// standing on the bare route to one that was cut off goes (and what stood on it).
    /// </summary>
    void KeepWaysOpen(PlaceMemory memory, Dictionary<int, PlaceRoom> rooms, List<(Int3 A, Int3 B)> openings)
    {
        PoiInstance inst = memory.Inst;
        var bare = inst.Nav();
        Int3 entry = inst.Layout.EntranceCell;
        var tree = bare.Tree(entry);
        var open = new HashSet<Int3>(tree.Keys);
        var need = new HashSet<Int3>();
        void Need(Int3 c) { if (open.Contains(c)) need.Add(c); }
        foreach (Doorway d in inst.Layout.Doorways)
            foreach (Int3 c in d.Cells)
                foreach (Dir h in Dirs.Horizontal) Need(c + h.Vec());
        foreach (var (a, b) in openings)
        {
            Need(a);
            Need(b);
        }
        foreach (var (p, b) in inst.Blocks.Blocks())
            if (b.Type is BlockType.Stair or BlockType.Ladder) Need(p);
        foreach (LootCache c in inst.Caches)
            if (bare.AccessCell(c.Cell, open) is Int3 a) Need(a);
        foreach (SecretRoom s in inst.Extras.Secrets)
            foreach (Int3 c in s.WallCells)
            {
                Need(c + s.Facing.Vec());
                Need(c - s.Facing.Vec());
            }
        // The solid pieces standing in the way on each cell (a hall has a thousand and more): a cut way's are looked up by its cells.
        var standing = new Dictionary<Int3, List<(int, int)>>();
        foreach (PlaceRoom r in rooms.Values)
            foreach (var (i, cells) in r.Blocking)
                foreach (Int3 c in cells)
                {
                    if (!standing.TryGetValue(c, out var there)) standing[c] = there = new List<(int, int)>();
                    there.Add((r.Module, i));
                }
        for (int round = 0; round < 40 && need.Count > 0; round++)
        {
            var reach = Place.NavOf(memory, rooms).Reachable(entry);
            var lost = need.Where(c => !reach.Contains(c)).ToList();
            if (lost.Count == 0) return;
            bool freed = false;
            foreach (Int3 cut in lost)
            {
                List<Int3> way = NavGrid.PathInTree(tree, cut);
                if (way == null) { need.Remove(cut); continue; }
                var on = new HashSet<(int, int)>();
                foreach (Int3 c in way)
                    if (standing.TryGetValue(c, out var there)) on.UnionWith(there);
                if (on.Count == 0) continue;
                foreach (PlaceRoom r in rooms.Values)
                    foreach (int i in r.Solid.ToList())
                        if (on.Contains((r.Module, i)))
                        {
                            Drop(memory, r, i);
                            freed = true;
                        }
            }
            if (!freed) return; // nothing of ours stands in the way of what's left
        }
    }

    /// <summary>A piece left out of a room, with whatever stood on it.</summary>
    void Drop(PlaceMemory memory, PlaceRoom r, int index)
    {
        if (!memory.DecoTaken.TryGetValue(r.Module, out HashSet<int> taken)) memory.DecoTaken[r.Module] = taken = new HashSet<int>();
        var gone = new List<int> { index };
        for (int k = 0; k < gone.Count; k++)
            for (int i = 0; i < r.Plan.Placements.Count; i++)
                if (r.Plan.Placements[i].Support == gone[k] && !gone.Contains(i)) gone.Add(i);
        foreach (int i in gone)
        {
            taken.Add(i);
            r.Solid.Remove(i);
        }
        r.Cells.Clear();
        foreach (int i in r.Solid) r.Cells.UnionWith(r.Blocking[i]);
    }

    /// <summary>A piece and everything standing on it (and on that).</summary>
    static List<int> Carried(DecoPlan plan, int index)
    {
        var all = new List<int> { index };
        for (int k = 0; k < all.Count; k++)
            for (int i = 0; i < plan.Placements.Count; i++)
                if (plan.Placements[i].Support == all[k] && !all.Contains(i)) all.Add(i);
        return all;
    }

    /// <summary>
    /// The walk-level cells a solid piece takes from a walker: those it stands in, and those whose middle
    /// lies within a person's radius of its collision (its boxes between a step's height and a head's,
    /// seen from above). A route through cell middles never brushes it.
    /// </summary>
    HashSet<Int3> Blocking(DecoPlacement pl, PlaceRoom room)
    {
        var cells = new HashSet<Int3>(Standing(DecoLayout.Footprint(Forge, pl), room.Corner));
        float reach = Slice.Player.Survivor.Radius;
        foreach (DecoBox box in Forge.Mesh(pl.Look).Boxes)
        {
            var corners = box.Corners().Select(c => System.Numerics.Vector3.Transform(c, pl.Transform)).ToList();
            if (corners.Max(c => c.Y) < 0.35f || corners.Min(c => c.Y) > Slice.Player.Survivor.Height) continue;
            NV2[] hull = Hull(corners.Select(c => new NV2(c.X, c.Z)).ToList());
            int x0 = (int)MathF.Floor(hull.Min(h => h.X) - reach), x1 = (int)MathF.Floor(hull.Max(h => h.X) + reach);
            int z0 = (int)MathF.Floor(hull.Min(h => h.Y) - reach), z1 = (int)MathF.Floor(hull.Max(h => h.Y) + reach);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (Outside(hull, new NV2(x + 0.5f, z + 0.5f)) < reach) cells.Add(new Int3(room.Corner.X + x, room.Corner.Y, room.Corner.Z + z));
        }
        return cells;
    }

    /// <summary>The convex hull of a few points, counter-clockwise (a box's corners seen from above).</summary>
    static NV2[] Hull(List<NV2> pts)
    {
        var hull = new List<NV2>();
        NV2 start = pts.OrderBy(p => p.X).ThenBy(p => p.Y).First(), at = start;
        do
        {
            hull.Add(at);
            NV2 next = pts[0] == at ? pts[1] : pts[0];
            foreach (NV2 q in pts)
            {
                float cross = (next.X - at.X) * (q.Y - at.Y) - (next.Y - at.Y) * (q.X - at.X);
                if (cross < 0 || cross == 0 && NV2.DistanceSquared(at, q) > NV2.DistanceSquared(at, next)) next = q;
            }
            at = next;
        } while (at != start && hull.Count <= pts.Count);
        return hull.ToArray();
    }

    /// <summary>How far a point lies outside a convex polygon (0 inside).</summary>
    static float Outside(NV2[] poly, NV2 p)
    {
        if (poly.Length < 3) return poly.Min(q => NV2.Distance(q, p));
        bool inside = true;
        float best = float.MaxValue;
        for (int i = 0; i < poly.Length; i++)
        {
            NV2 a = poly[i], e = poly[(i + 1) % poly.Length] - a;
            if (e.X * (p.Y - a.Y) - e.Y * (p.X - a.X) < 0) inside = false;
            float t = Math.Clamp(NV2.Dot(p - a, e) / MathF.Max(e.LengthSquared(), 1e-9f), 0f, 1f);
            best = MathF.Min(best, NV2.Distance(a + e * t, p));
        }
        return inside ? 0f : best;
    }

    /// <summary>The floor cells a solid piece stands in: a body as wide as a person can't use them, even where the piece misses the cell's middle.</summary>
    static IEnumerable<Int3> Standing(DecoRect rect, Int3 corner) => CellsOf(rect, corner, 0.05f);

    /// <summary>
    /// The floor cells a body can't stand in the middle of for a footprint: what a walking route (which runs
    /// through cell middles) must go round. The footprint is grown by the body's radius, so a piece reaching
    /// nearly to a cell's middle takes that cell too, and one narrowing a corridor below a body's width closes it.
    /// </summary>
    public static IEnumerable<Int3> CentresOf(DecoRect rect, Int3 corner)
    {
        DecoRect grown = rect.Shrink(-(Slice.Player.Survivor.Radius + 0.02f));
        foreach (Int3 c in CellsOf(grown, corner, 0f))
        {
            var p = new NV2(c.X - corner.X + 0.5f, c.Z - corner.Z + 0.5f) - grown.Centre;
            float u = grown.U.LengthSquared(), v = grown.V.LengthSquared();
            if (u > 0f && v > 0f && MathF.Abs(NV2.Dot(p, grown.U)) <= u && MathF.Abs(NV2.Dot(p, grown.V)) <= v) yield return c;
        }
    }

}

/// <summary>A deco piece a ray met: its room, its placement and the piece.</summary>
public sealed record DecoHit(PlaceRoom Room, int Index, DecoPiece Piece, DecoNode Node);

public partial class Place
{
    sealed class Dressed
    {
        public Node3D Node;
        public readonly List<DecoNode> Pieces = new();
        /// <summary>The room's collision: one static body for each layer its pieces sit on, every piece's boxes on it at the piece's own transform (a piece is a shape owner, so a ray's shape says which).</summary>
        public readonly Dictionary<uint, StaticBody3D> Bodies = new();
        /// <summary>How far the room's pieces have dissolved in (0..1), and which way they are going (+1 in, -1 out, 0 still).</summary>
        public float Blend;
        public int Way;
        /// <summary>What it draws, gathered once it is dressed: its dissolve is set on these, not by a walk through every node every frame.</summary>
        public List<GeometryInstance3D> Drawn;
        /// <summary>Of <see cref="Drawn"/>, how many have their own materials back since the dissolve in ended (a share a frame).</summary>
        public int Cleared;
    }

    /// <summary>The most of a room's drawn pieces given their own materials back in a frame, once it has dissolved in.</summary>
    const int ClearedAFrame = 40;

    readonly Dictionary<int, Dressed> _dressed = new();

    /// <summary>Rooms whose pieces are dissolving in or out (out: already let go of, freed once gone).</summary>
    readonly List<Dressed> _dressFading = new();

    /// <summary>How long a room's pieces take to dissolve in or out, s.</summary>
    const float DressBlendSeconds = 0.5f;

    void StepDressFades(float dt)
    {
        if (_dressFading.Count == 0) return;
        foreach (Dressed d in _dressFading)
        {
            d.Drawn ??= d.Node.FindChildren("*", "GeometryInstance3D", true, false).Cast<GeometryInstance3D>().ToList();
            if (d.Way > 0 && d.Blend >= 1f)
            {
                // Dissolved in: its own materials back, a share a frame (all at once held a frame for 9 ms).
                for (int k = 0; k < ClearedAFrame && d.Cleared < d.Drawn.Count; k++, d.Cleared++)
                    if (IsInstanceValid(d.Drawn[d.Cleared])) PlanetSurface.Fx.Fade.ClearGeometry(d.Drawn[d.Cleared]);
                if (d.Cleared >= d.Drawn.Count) { d.Way = 0; d.Drawn = null; d.Cleared = 0; }
                continue;
            }
            d.Blend = Mathf.Clamp(d.Blend + d.Way * dt / DressBlendSeconds, 0f, 1f);
            if (d.Way < 0 && d.Blend <= 0f)
            {
                foreach (GeometryInstance3D g in d.Drawn) if (IsInstanceValid(g)) PlanetSurface.Fx.Fade.ForgetGeometry(g);
                d.Node.QueueFree();
                d.Way = 0;
                d.Drawn = null;
            }
            else foreach (GeometryInstance3D g in d.Drawn) if (IsInstanceValid(g)) PlanetSurface.Fx.Fade.SetGeometry(g, 0f, d.Blend);
        }
        _dressFading.RemoveAll(d => d.Way == 0);
    }
    readonly Dictionary<ulong, (PlaceRoom Room, int Index)> _pieceOf = new();

    /// <summary>
    /// Dresses the place, a few pieces a step (the meshes were worked out on the worker). Pieces that
    /// block walking collide on the world layer; the rest (litter, things on tables, ceiling lamps)
    /// are scenery on an aim-only layer, there to look at and salvage. Salvaged pieces stay gone.
    /// A small place is dressed whole; a large one room by room as you near each room (<see cref="TickDress"/>).
    /// </summary>
    internal IEnumerable<int> Dress()
    {
        if (Memory.Rooms == null) yield break;
        PlaceRules rules = Places.Rules;
        _dressByRoom = Memory.Rooms.Values.Sum(r => r.Plan.Placements.Count) > rules.DressAllUnder;
        Vector3 at = FromWorld(Places.NearestPoint(GlobalPosition));
        foreach (PlaceRoom room in Memory.Rooms.Values)
        {
            if (_dressByRoom && Away(room, at) > rules.DressRadius) continue;
            foreach (int x in DressRoom(room)) yield return x;
        }
    }

    bool _dressByRoom;
    /// <summary>What the dressing's last step did (the checks' longest-step note).</summary>
    string _dressStage;
    IEnumerator<int> _dressing;
    int _dressTimer;

    /// <summary>How far a point is from a room (a storey counts for its height).</summary>
    internal static float Away(PlaceRoom r, Vector3 local)
    {
        float dx = MathF.Max(0f, MathF.Max(r.Corner.X - local.X, local.X - (r.Corner.X + r.Room.Width)));
        float dz = MathF.Max(0f, MathF.Max(r.Corner.Z - local.Z, local.Z - (r.Corner.Z + r.Room.Depth)));
        float dy = MathF.Max(0f, MathF.Abs(local.Y - r.Corner.Y) - r.Room.Height);
        return MathF.Sqrt(dx * dx + dz * dz + dy * dy);
    }

    /// <summary>Pieces of a room dressed a step, and steps a tick of a large place's room by room (the room's collision and wires a step of their own).</summary>
    const int PiecesPerStep = 3, DressStepsPerTick = 1;

    /// <summary>
    /// A large place's rooms furnished as a sleeper comes near them and cleared behind, on the world's tick a few steps a tick (their
    /// collision is the sim's: never the clock's, ARCHITECTURE.md rule 12).
    /// </summary>
    void TickDress()
    {
        if (!_dressByRoom) return;
        if (_dressing != null)
        {
            for (int i = 0; i < DressStepsPerTick; i++)
            {
                var step = StepClock.Start();
                bool more = _dressing.MoveNext();
                step.End(3, _dressStage);
                if (!more) { _dressing = null; break; }
            }
            return;
        }
        if (--_dressTimer > 0) return;
        _dressTimer = 10;
        PlaceRules rules = Places.Rules;
        Vector3 at = FromWorld(Places.NearestPoint(GlobalPosition));
        foreach (int module in _dressed.Keys.ToList())
            if (Away(Memory.Rooms[module], at) > rules.UndressRadius) Undress(module);
        PlaceRoom next = null;
        float best = rules.DressRadius;
        foreach (PlaceRoom room in Memory.Rooms.Values)
        {
            if (_dressed.ContainsKey(room.Module)) continue;
            float d = Away(room, at);
            if (d < best) { best = d; next = room; }
        }
        if (next != null) _dressing = DressRoom(next).GetEnumerator();
    }

    void Undress(int module)
    {
        Dressed d = _dressed[module];
        PlanetSurface.Fx.PopLog.Note("props", "room undressed", Away(Memory.Rooms[module], FromWorld(Places.EyeAt())), 1.2f, 1f / (60f * DressBlendSeconds));
        foreach (DecoNode n in d.Pieces)
            if (n != null) _pieceOf.Remove(n.GetInstanceId());
        foreach (StaticBody3D body in d.Bodies.Values) body.ProcessMode = ProcessModeEnum.Disabled; // nothing to aim at or bump while it goes
        d.Way = -1;
        if (!_dressFading.Contains(d)) _dressFading.Add(d);
        _dressed.Remove(module);
    }

    /// <summary>
    /// The faces of a place's dressing as its rooms draw it (every planned piece not taken, set down as <see cref="DressRoom"/>
    /// sets it), in the place's frame: what stands in its water (<see cref="StandingWater"/>), read only where it holds water, on
    /// the place's worker.
    /// </summary>
    internal static IEnumerable<GalHack.Geometry.Coplanar.Face> DressingFaces(IEnumerable<PlaceRoom> rooms, IReadOnlyDictionary<int, HashSet<int>> taken, DecoForge forge)
    {
        foreach (PlaceRoom room in rooms)
        {
            HashSet<int> gone = taken.GetValueOrDefault(room.Module);
            var floor = System.Numerics.Matrix4x4.CreateTranslation(room.Corner.X, room.Corner.Y + room.Floor + DecoPlanView.Lift, room.Corner.Z);
            for (int i = 0; i < room.Plan.Placements.Count; i++)
            {
                if (gone != null && gone.Contains(i)) continue;
                DecoPlacement pl = room.Plan.Placements[i];
                System.Numerics.Matrix4x4 at = pl.Transform * floor;
                DecoMeshData mesh = forge.Mesh(pl.Look);
                for (int s = 0; s < mesh.Surfaces.Length; s++)
                {
                    if ((DecoSurface)s == DecoSurface.Glass) continue; // glass blends: it never fights
                    DecoSurfaceData d = mesh.Surfaces[s];
                    for (int t = 0; t + 2 < d.Positions.Count; t += 3)
                    {
                        yield return new GalHack.Geometry.Coplanar.Face(System.Numerics.Vector3.Transform(d.Positions[t], at), System.Numerics.Vector3.Transform(d.Positions[t + 1], at),
                            System.Numerics.Vector3.Transform(d.Positions[t + 2], at), System.Numerics.Vector3.TransformNormal(d.Normals[t] + d.Normals[t + 1] + d.Normals[t + 2], at), 0, 0);
                    }
                }
            }
        }
    }

    IEnumerable<int> DressRoom(PlaceRoom room)
    {
        Decor decor = Memory.Decor;
        if (_dressed.ContainsKey(room.Module)) yield break;
        // A hair off the floor: nothing the dressing lays flat is ever coplanar with the blocks.
        var d = new Dressed { Node = new Node3D { Name = $"Deco {room.Module}", Position = new Vector3(room.Corner.X, room.Corner.Y + room.Floor + GalHack.Deco.Engine.DecoPlanView.Lift, room.Corner.Z) } };
        AddChild(d.Node);
        _dressed[room.Module] = d;
        HashSet<int> taken = Memory.DecoTaken.GetValueOrDefault(room.Module);
        int made = 0;
        for (int i = 0; i < room.Plan.Placements.Count; i++)
        {
            if (taken != null && taken.Contains(i)) { d.Pieces.Add(null); continue; }
            DecoPlacement pl = room.Plan.Placements[i];
            // A look new to the game is handed to the engine a surface a frame ahead (PoiPlaces.WarmAhead); one not warm yet is
            // finished here. The steps are counted in pieces, never by the clock or how warm the engine is: the room's collision
            // comes in on the same tick on any machine (ARCHITECTURE.md rule 12).
            if (!decor.Meshes.Warm(pl.Look))
            {
                long cold = System.Diagnostics.Stopwatch.GetTimestamp();
                while (!decor.Meshes.Warm(pl.Look)) { }
                Places.ColdLooks++;
                Places.ColdWorstMs = Math.Max(Places.ColdWorstMs, (System.Diagnostics.Stopwatch.GetTimestamp() - cold) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var at = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(pl.Yaw)), new Vector3(pl.X, pl.Y, pl.Z));
            DecoNode.CollisionLayer = room.Solid.Contains(i) ? Layers.World : Layers.Scenery;
            DecoNode n;
            try { n = DecoNode.Create(decor.Meshes, pl.Look, at, collide: false, lights: false); }
            catch (Exception e)
            {
                Places.Zone.Fault($"dressing {Site.Name}'s {room.Room.RoomId} with {pl.Piece}", e);
                d.Pieces.Add(null);
                continue;
            }
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            d.Node.AddChild(n);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            PlanetSurface.Fx.Fade.Set(n, 0f, 0f); // the room's pieces dissolve in together once all are in
            long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
            d.Pieces.Add(n);
            _pieceOf[n.GetInstanceId()] = (room, i);
            if (!d.Bodies.TryGetValue(DecoNode.CollisionLayer, out StaticBody3D body))
            {
                d.Bodies[DecoNode.CollisionLayer] = body = new StaticBody3D { Name = "Body", CollisionLayer = DecoNode.CollisionLayer, CollisionMask = 0 };
                d.Node.AddChild(body);
                // Out of the physics space while its pieces' shapes go in (the room shows nothing until all of it dissolves in
                // together): in it, Jolt rebuilt the body's whole compound for every shape, a step of 7 to 13 ms by a room's end.
                PhysicsServer3D.BodySetSpace(body.GetRid(), new Rid());
            }
            foreach (var (shape, xf) in decor.Meshes.Shapes(pl.Look))
            {
                uint owner = body.CreateShapeOwner(n);
                body.ShapeOwnerAddShape(owner, shape);
                body.ShapeOwnerSetTransform(owner, at * xf);
            }
            // A step a few pieces. The longest part of the piece names the step (the checks' longest-step note).
            long t4 = System.Diagnostics.Stopwatch.GetTimestamp();
            long most = Math.Max(Math.Max(t1 - t0, t2 - t1), Math.Max(t3 - t2, t4 - t3));
            string part = most == t1 - t0 ? "made" : most == t2 - t1 ? "added" : most == t3 - t2 ? "dissolve set" : "shapes";
            if (++made % PiecesPerStep == 0)
            {
                _dressStage = $"{pl.Piece} ({part} {most * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F1})";
                yield return 0;
            }
        }
        DecoNode.CollisionLayer = Layers.World;
        if (made % PiecesPerStep != 0) yield return 0; // (the last pieces' step apart from the collision's and the wires')
        // Its collision into the world in one go, as it starts to dissolve in.
        foreach (StaticBody3D body in d.Bodies.Values)
            if (IsInstanceValid(body) && body.IsInsideTree() && body.ProcessMode != ProcessModeEnum.Disabled) PhysicsServer3D.BodySetSpace(body.GetRid(), body.GetWorld3D().Space);
        if (room.Plan.Cables.Count > 0)
        {
            // The wires strung between pieces: made on the place's worker, made again here only when a piece they hang from was taken.
            bool cut = taken != null && room.Plan.Cables.Any(c => taken.Contains(c.From) || taken.Contains(c.To));
            DecoMeshData mesh = cut || room.Wires == null ? WiresOf(room, taken) : room.Wires;
            d.Node.AddChild(new MeshInstance3D { Name = "Wires", Mesh = DecoGodot.ToMesh(mesh, decor.Meshes.Materials) });
        }
        _dressStage = "the room's wires and dissolve";
        PlanetSurface.Fx.PopLog.Note("props", "room dressed", Away(room, FromWorld(Places.EyeAt())), 1.2f, 1f / (60f * DressBlendSeconds));
        d.Blend = 0f;
        d.Way = 1;
        PlanetSurface.Fx.Fade.Set(d.Node, 0f, 0f);
        _dressFading.Add(d);
        yield return 0;
    }

    /// <summary>A room's wires strung between its pieces, hung by the library's cable helper (anchored at both ends), but those to a taken piece; null with no cables.</summary>
    internal static DecoMeshData WiresOf(PlaceRoom room, HashSet<int> taken)
    {
        if (room.Plan.Cables.Count == 0) return null;
        var mesh = new DecoMeshData();
        foreach (DecoPlanCable c in room.Plan.Cables)
        {
            if (taken != null && (taken.Contains(c.From) || taken.Contains(c.To))) continue;
            DecoCable cable = c.AsCable();
            foreach (DecoPart part in DecoCables.Tubes(DecoCables.Path(cable), cable.Radius, cable.Slot))
                DecoEmit.Part(mesh, part, (_, _, _) => DecoRgb.Hex("1e2024"), _ => DecoSurface.Matte);
        }
        return mesh;
    }

    /// <summary>Whether a room is being dressed, or is dissolving in or out (tests wait for it).</summary>
    public bool Dressing => _dressing != null || _dressFading.Count > 0;

    /// <summary>Rooms dressed now, and pieces standing in them (tests).</summary>
    public int DecoRooms => _dressed.Count;
    public int DecoPieces => _dressed.Values.Sum(d => d.Pieces.Count(n => n != null && n.Visible));

    /// <summary>Every dressed piece standing (of the rooms <paramref name="where"/> takes), with its room and placement (tests, screenshots).</summary>
    public IEnumerable<DecoHit> Pieces(Func<PlaceRoom, bool> where = null)
    {
        foreach (PlaceRoom room in Memory.Rooms?.Values ?? Enumerable.Empty<PlaceRoom>())
        {
            if (where != null && !where(room) || !_dressed.TryGetValue(room.Module, out Dressed d)) continue;
            for (int i = 0; i < d.Pieces.Count; i++)
                if (d.Pieces[i] is DecoNode n && n.Visible) yield return new DecoHit(room, i, Decor.Shared.Catalogue.Piece(n.Look.Piece), n);
        }
    }

    /// <summary>The pieces of the rooms within <paramref name="reach"/> of a point (local): a blast's or a gap's, without walking the whole place's.</summary>
    public IEnumerable<DecoHit> PiecesNear(Vector3 local, float reach) => Pieces(room =>
    {
        if (room.Room is not { } r) return true;
        float span = MathF.Max(r.Width, r.Depth) + 1f; // (either way round, and a piece hangs a little past its walls)
        Vector3 lo = new(room.Corner.X - 1f, room.Corner.Y - 1f, room.Corner.Z - 1f), hi = new(room.Corner.X + span, room.Corner.Y + r.Height + 1f, room.Corner.Z + span);
        return local.Clamp(lo, hi).DistanceTo(local) <= reach;
    });

    /// <summary>The piece a ray met: the body it hit and the shape of that body (-1: none known).</summary>
    public DecoHit PieceOf(GodotObject collider, int shape)
    {
        if (collider is not CollisionObject3D body || shape < 0) return null;
        if (body.ShapeOwnerGetOwner(body.ShapeFindOwner(shape)) is not DecoNode hit || !_pieceOf.TryGetValue(hit.GetInstanceId(), out var at)) return null;
        if (!_dressed.TryGetValue(at.Room.Module, out Dressed d) || d.Pieces[at.Index] is not DecoNode node) return null;
        DecoPiece piece = Decor.Shared.Catalogue.Piece(node.Look.Piece);
        return new DecoHit(at.Room, at.Index, piece, node);
    }
    /// <summary>A piece salvaged: gone from the room for good, and whatever stood on it with it.</summary>
    public void TakePiece(DecoHit hit)
    {
        if (!Memory.DecoTaken.TryGetValue(hit.Room.Module, out HashSet<int> taken)) Memory.DecoTaken[hit.Room.Module] = taken = new HashSet<int>();
        Dressed view = _dressed.GetValueOrDefault(hit.Room.Module);
        var gone = new List<int> { hit.Index };
        for (int k = 0; k < gone.Count; k++)
            for (int i = 0; i < hit.Room.Plan.Placements.Count; i++)
                if (hit.Room.Plan.Placements[i].Support == gone[k] && !gone.Contains(i)) gone.Add(i);
        foreach (int i in gone)
        {
            taken.Add(i);
            hit.Room.Solid.Remove(i);
            PlaceParts.Taken(Memory, hit.Room.Module, i);
            if (view == null || view.Pieces[i] is not DecoNode n) continue;
            _pieceOf.Remove(n.GetInstanceId());
            foreach (StaticBody3D body in view.Bodies.Values)
                foreach (uint owner in body.GetShapeOwners().ToList())
                    if (body.ShapeOwnerGetOwner(owner) == n) body.RemoveShapeOwner(owner);
            n.Visible = false;
            n.ProcessMode = ProcessModeEnum.Disabled;
        }
        Memory.Modified = true;
        // Whoever sat or lay on it, or stood on it, comes down (Town.Falls).
        var reach = new Vector3(1.5f, 1f, 1.5f);
        Memory.Town?.Unfloored(hit.Node.GlobalPosition - reach, hit.Node.GlobalPosition + reach);
    }
}
