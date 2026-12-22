using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Claims;
using Godot;
using PlanetSurface.Terrain;
using PoiGenerator.Gen;
using Slice.Surface;
using Wildlife;
using PInt3 = PoiGenerator.Gen.Int3;
using TD = TerrainDigging.Terrain;
using WNav = Wildlife.NavGrid;
using WTerrain = Wildlife.Terrain;

namespace Slice.Places;

/// <summary>
/// What lives in a place: wildlife's population function (<see cref="PoiFauna"/>) given the
/// place's rooms, its state, theme and depth: lurkers in dark rooms, prowlers on the corridors,
/// ambushers in the ceilings and behind doors (each with its tell: grit, a shadow, scratching, a
/// rattle), subsisters at moss and scraps with the place's hunters eating them, nests on the
/// deepest levels; and some places empty and silent. They live in the place's own blocks, in a
/// sim anchored at the place (<see cref="DeepSite"/>), so nothing about them is lost when the
/// surface patch moves on, or when you leave and come back.
/// </summary>
public sealed class PlaceFauna
{
    /// <summary>The planet's deep fauna (its POI and cave species), made once from its surface species.</summary>
    public sealed class Deep
    {
        public readonly DeepFauna Fauna;
        public readonly WildlifeData Data;
        public readonly object Lock = new();
        public readonly PlanetSurface.World.PlanetWorld Planet;
        /// <summary>How livable the world is, 0..1.</summary>
        public readonly float Livable;

        /// <summary>The world's life: whoever holds a place is one of its own kinds.</summary>
        public readonly WorldLife Life;

        /// <summary>
        /// Where each sleeper on the world has their eye and which way they look, and where its bases stand (world frame), as last seen
        /// on the main thread (<see cref="See"/>). Work handed to a worker takes the one seen on the tick it is asked for, never this
        /// field when the worker reaches it (T1.11). Null until known (tests); a world's own is seen as it is made (SurfaceZone.PlacesLive).
        /// </summary>
        public Sight Seen { get; private set; }

        public sealed record Viewer(Vector3 At, Vector3 Look);

        /// <summary>Sleepers' eyes and the bases (design 310: nothing put within their clearance) seen on one tick.</summary>
        public sealed record Sight(Viewer[] Eyes, Wildlife.Structure[] Bases);

        /// <summary>The sleepers and bases on its world seen now, on the main thread.</summary>
        public void See(IReadOnlyList<Slice.Player.Sleeper> on, List<Wildlife.Structure> bases) =>
            Seen = new Sight(on.Select(s => new Viewer(s.Body.WorldEye(), s.Body.WorldLook())).ToArray(), bases.ToArray());

        /// <summary>Its world's path searches through caves and places (its zone's own: <see cref="SurfaceZone.Paths"/>).</summary>
        public Wildlife.SpaceNav Paths { get; init; } = new();

        /// <summary>Its world's maker of IDs for creatures born in play (<see cref="WildSim.Made"/>), for every place's and cave's sim; null for a bare test's.</summary>
        public Func<ulong> Made { get; init; }

        public Deep(WorldLife life, PlanetSurface.World.PlanetWorld planet, float livable = 1f)
        {
            Life = life;
            Data = life.Data;
            Planet = planet;
            Livable = livable;
            Fauna = life.Deep();
        }
    }

    public PoiPopulation Population;
    /// <summary>The rooms the population was planned over (tests read depths and hops off it).</summary>
    public PoiPlan Rooms;
    public WildSim Sim;
    public bool Silent => Population == null || Population.Silent || Population.Spawns.Count == 0 && Population.Masses.Count == 0;
    DeepSite _site;

    /// <summary>The place's rooms as the population function sees them, and who lives there (worker-safe).</summary>
    public static PlaceFauna Plan(PlaceMemory memory, Deep deep)
    {
        PoiInstance inst = memory.Inst;
        Layout layout = inst.Layout;
        CapitalHull.HullPlan hull = CapitalHull.Of(layout);
        bool ship = hull != null || inst.Family.Tags.Contains("ship") || inst.Family.Tags.Contains("wreck") || inst.Family.Tier == PoiTier.Wreck;
        var plan = new PoiPlan
        {
            Seed = inst.SpawnSeed,
            State = (PlaceState)(int)inst.State,
            Theme = ship ? PoiTheme.Derelict : ThemeOf(inst.Kit?.Faction ?? Faction.None, inst.Family),
            Derelict = ship,
            Livable = deep.Livable,
            Danger = (int)inst.Rarity / 4f * 0.6f + inst.State switch { PoiState.Infested => 0.4f, PoiState.Ruined => 0.15f, _ => 0f },
            // A place nobody marked (a roadside house, a farmstead, a shed: the flavour_* families) has its crawlers where the world keeps insects.
            Crawlers = inst.Family.Id.StartsWith("flavour_", StringComparison.Ordinal) && deep.Life.World.Insects,
            Air = deep.Life.World.Rich,
        };
        // The Turned (code HSK) hold it, alone or sharing it with others: a Husk den. Where the Husks'
        // warping (WRP) holds it, a light one: the wrongness, a few of them far in.
        if (inst.Occupancy is { } occ && (Has(occ, Occupant.Turned) || Has(occ, Occupant.Warped)))
        {
            bool turned = Has(occ, Occupant.Turned);
            Occupant who = turned ? Occupant.Turned : Occupant.Warped;
            plan.Husks = true;
            plan.Shared = occ.Main != who || occ.Second != null || occ.How != Sharing.Alone;
            // How far gone it is goes by how they hold it: alone (severe), sharing, second, or only a trace (light).
            plan.Severity = deep.Data.Husks.SeverityOf(occ.Main == who, !plan.Shared, occ.Main != who && occ.Second != who,
                Rng.For(inst.SpawnSeed, "den-severity").Float()) * (turned ? 1f : 0.4f);
        }
        HoldersOf(inst.Occupancy, inst.State, inst.Townsfolk is { People.Count: > 0 }, deep.Life, plan);
        // A working place nobody lives in or holds (no faction's) has no garrison to keep it clear: it holds what any place does.
        if (plan.Holder == PlaceHolder.Wild && inst.State == PoiState.Active && inst.Family.Faction == Faction.None && inst.Townsfolk is not { People.Count: > 0 })
            (plan.Holder, plan.State) = (PlaceHolder.Empty, PlaceState.Abandoned);
        // What the world's dark holds, for the dark rooms; and now and then an armed group.
        plan.Dark.AddRange(deep.Life.Dark);
        plan.Armed = deep.Life.Armed;
        var byIndex = new Dictionary<int, PoiRoom>();
        int entry = layout.EntranceModule >= 0 && layout.EntranceModule < layout.Modules.Count ? layout.Modules[layout.EntranceModule].Storey : 0;
        foreach (PlacedModule m in layout.Modules)
        {
            if (m.Kind == ModuleKind.Outdoor)
            {
                // Open ground: a yard or a camp's pitch, for those that hold the place (the growth's on a camp it took).
                var floor = m.Cells.Where(c => c.Y == m.Min.Y).ToList();
                if (floor.Count < 9) continue;
                plan.Yards.Add(new PoiRoom
                {
                    Index = m.Index, Kind = RoomKind.Room, Yard = true, Purpose = m.Purpose ?? "",
                    Min = new Vector3(floor.Min(c => c.X), m.Min.Y, floor.Min(c => c.Z)),
                    Max = new Vector3(floor.Max(c => c.X) + 1, m.Min.Y + 6, floor.Max(c => c.Z) + 1),
                });
                continue;
            }
            if (RoomDecor.Interior(inst, m) is not { } inside || inside.Height < 2) continue;
            // A working light keeps the room lit (steady and strong enough), whatever the place's state.
            bool lit = inst.Lights.Any(l => l.Module == m.Index && l.Mode is LightMode.Steady or LightMode.Beacon && l.Energy >= 0.9f);
            var caches = inst.Caches.Where(c => c.Module == m.Index && !c.PickedOver).ToList();
            var room = new PoiRoom
            {
                Index = m.Index,
                Kind = KindOf(m.Purpose, m.Kind, ship),
                Min = new Vector3(inside.X0, inside.Y, inside.Z0),
                Max = new Vector3(inside.X1 + 1, inside.Y + inside.Height, inside.Z1 + 1),
                Depth = Math.Max(0, -m.Storey),
                Storey = m.Storey - entry,
                Dark = (inst.State != PoiState.Active || m.Underground) && !lit,
                Lit = lit,
                Purpose = m.Purpose ?? "",
                Loot = caches.Count,
                LootTier = caches.Count == 0 ? 0 : caches.Max(c => c.Tier) + (caches.Any(c => c.InVault) ? 1 : 0),
            };
            byIndex[m.Index] = room;
            plan.Rooms.Add(room);
        }
        foreach (Link l in layout.Links)
            if (byIndex.TryGetValue(l.A, out PoiRoom a) && byIndex.TryGetValue(l.B, out PoiRoom b))
            {
                if (!a.Links.Contains(b.Index)) a.Links.Add(b.Index);
                if (!b.Links.Contains(a.Index)) b.Links.Add(a.Index);
            }
        foreach (Doorway d in layout.Doorways)
        {
            if (d.Cells.Count == 0) continue;
            PInt3 min = d.Cells.Aggregate(PInt3.Min), max = d.Cells.Aggregate(PInt3.Max);
            var mid = new Vector3((min.X + max.X + 1) / 2f, min.Y, (min.Z + max.Z + 1) / 2f);
            PInt3 f = d.Facing.Vec();
            var outOfChild = new Vector3(f.X, 0, f.Z);
            if (byIndex.TryGetValue(d.ModuleA, out PoiRoom pa)) pa.Doors.Add((mid, outOfChild));
            if (byIndex.TryGetValue(d.ModuleB, out PoiRoom pb)) pb.Doors.Add((mid, -outOfChild));
        }
        // A crashed capital hulk's inside is its vessel, lying in the hollow: its holds, engine rooms and decks.
        if (hull != null && HullSpace.Of(inst, memory.Decor) is { } vessel) plan.Rooms.AddRange(vessel.Rooms(layout.Modules.Count));
        plan.Kept = KeptBy(inst, plan.Holder);
        PoiPopulation pop;
        lock (deep.Lock) pop = PoiFauna.Populate(plan, deep.Fauna, deep.Data.Deep);
        return new PlaceFauna { Population = pop, Rooms = plan };
    }

    static bool Has(OccupancyRoll o, Occupant who) => o.Main == who || o.Second == who || o.Trace == who;

    /// <summary>
    /// What those who keep a place clear really hold: the storeys of their spots (people) or posts (machines), and
    /// one either side. Null where nothing says where they are (they hold it all).
    /// </summary>
    static HashSet<int> KeptBy(PoiInstance inst, PlaceHolder holder)
    {
        List<PlacedModule> modules = inst.Layout.Modules;
        IEnumerable<int> at = holder switch
        {
            PlaceHolder.People => inst.Townsfolk?.Spots.Select(s => s.Module) ?? Enumerable.Empty<int>(),
            PlaceHolder.Machines => inst.Enemies.Select(e => e.Module),
            _ => Enumerable.Empty<int>(),
        };
        var storeys = at.Where(i => i >= 0 && i < modules.Count).Select(i => modules[i].Storey).ToHashSet();
        return storeys.Count == 0 ? null : modules.Where(m => storeys.Any(s => Math.Abs(m.Storey - s) <= 1)).Select(m => m.Index).ToHashSet();
    }

    /// <summary>
    /// Who holds a place, from its rolled occupant (who the world's theme and fall put there), and
    /// which of the world's own kinds they are: nesters' nests; twisted beasts (and the fall's own
    /// changed, where it has them) in their den; machines, the old security or cyborgs on their
    /// rounds; people (the town) keeping it clear; the empty and the sleeping holding vermin at
    /// most. A place the growth took (infested) is the Hollows', its beasts through its rooms. Where
    /// two groups share it, the one that isn't people says what lives in it. From the site's own facts (its roll, its state, whether
    /// people settled it), never its built blocks.
    /// </summary>
    public static void HoldersOf(OccupancyRoll occupancy, PoiState state, bool settled, WorldLife life, PoiPlan plan)
    {
        if (occupancy is not { } occ)
        {
            if (state != PoiState.Infested) return;
            plan.Holder = PlaceHolder.Hollows;
            plan.Holders.AddRange(life.Hollows);
            plan.Hollows.AddRange(life.Hollows);
            return;
        }
        // The growth took it, whoever else holds it now: its Hollow beasts are always in it and round it.
        if (state == PoiState.Infested) plan.Hollows.AddRange(life.Hollows);
        Occupant main = Creatures(occ.Main) || occ.Second is not { } second || !Creatures(second) ? occ.Main : second;
        plan.Holder = HolderOf(main);
        switch (main)
        {
            case Occupant.Prowlers:
                // The world's twisted beasts, and its own changed where its fall left them (the Changed, ghouls, thralls).
                plan.Holders.AddRange(life.Twisted);
                plan.Holders.AddRange(life.Signature.Denning);
                break;
            case Occupant.Machines or Occupant.Robots or Occupant.Guardians:
                // The world's own machines of its era where its story left some walking, else the old security's.
                List<Species> own = life.Signature.Machines;
                plan.Holders.AddRange(own.Count > 0 ? own : life.Machines);
                break;
            case Occupant.Cyborgs:
                plan.Holders.AddRange(life.Cyborgs);
                break;
        }
        // Holders with nobody to be, or people who found no room to settle: the place is only what lives in any place.
        if (plan.Holder is PlaceHolder.Beasts or PlaceHolder.Machines && plan.Holders.Count == 0 || plan.Holder == PlaceHolder.People && !settled)
            plan.Holder = PlaceHolder.Empty;
    }

    /// <summary>Occupants that are creatures (beasts, machines, the Husks), not the town's people.</summary>
    static bool Creatures(Occupant o) => o is Occupant.Nesters or Occupant.Prowlers or Occupant.Turned or Occupant.Warped or Occupant.Machines or Occupant.Robots or Occupant.Guardians or Occupant.Cyborgs;

    public static PlaceHolder HolderOf(Occupant o) => o switch
    {
        Occupant.Nesters => PlaceHolder.Nesters,
        Occupant.Prowlers => PlaceHolder.Beasts,
        Occupant.Turned or Occupant.Warped => PlaceHolder.Husks,
        Occupant.Machines or Occupant.Robots or Occupant.Guardians or Occupant.Cyborgs => PlaceHolder.Machines,
        Occupant.Scavengers or Occupant.Squatters or Occupant.Gang or Occupant.Faction or Occupant.Cult or Occupant.Keepers or Occupant.Mimics => PlaceHolder.People,
        _ => PlaceHolder.Empty, // nobody, or the sleepers (still asleep, harming nobody)
    };

    static PoiTheme ThemeOf(Faction f, FamilyDef family) =>
        family.Tags.Contains("mine") || family.Tags.Contains("cave") ? PoiTheme.Natural
        : f is Faction.Meridian or Faction.Exchange or Faction.Reavers or Faction.Freeholders ? PoiTheme.Industrial
        : f is Faction.Vharn or Faction.Kessari or Faction.Hollow ? PoiTheme.Alien
        : (family.Style ?? "").StartsWith("alien_", StringComparison.Ordinal) ? PoiTheme.Alien : PoiTheme.Industrial;

    internal static RoomKind KindOf(string purpose, ModuleKind kind, bool ship)
    {
        if (ship)
        {
            string p = purpose ?? "";
            if (p.Contains("hold") || p.Contains("cargo")) return RoomKind.Hold;
            if (p.Contains("engine") || p.Contains("reactor")) return RoomKind.EngineRoom;
            if (p.Contains("duct") || p.Contains("crawl")) return RoomKind.Duct;
        }
        return kind switch
        {
            ModuleKind.Entrance => RoomKind.Entrance,
            ModuleKind.Corridor => RoomKind.Corridor,
            ModuleKind.Hall => RoomKind.Hall,
            ModuleKind.Vault => RoomKind.Vault,
            ModuleKind.Descent or ModuleKind.Stair or ModuleKind.Lift => RoomKind.Descent,
            ModuleKind.Cave => RoomKind.Cave,
            _ => RoomKind.Room,
        };
    }

    /// <summary>
    /// <see cref="Solid"/> remembered cell by cell. A creature's body reads 27 cells for every density
    /// sample and takes many samples a tick, so a full place re-asked the block grid millions of times
    /// a second. A block that goes tells the place's <see cref="Forget"/>.
    /// </summary>
    sealed class SolidCells
    {
        readonly PoiInstance _inst;
        readonly Func<int, int, int, bool> _solid;
        readonly PInt3 _min, _size;
        readonly byte[] _known; // 0 not read yet, 1 open, 2 solid

        public SolidCells(PoiInstance inst, Cells cells)
        {
            _inst = inst;
            _solid = cells.Solid;
            _min = new PInt3(cells.Min.X, cells.Min.Y, cells.Min.Z);
            _size = new PInt3(cells.Max.X - cells.Min.X, cells.Max.Y - cells.Min.Y, cells.Max.Z - cells.Min.Z);
            _known = new byte[_size.X * _size.Y * _size.Z];
            _slope = new byte[_size.X * _size.Y * _size.Z];
        }

        int Index(int x, int y, int z) => ((z - _min.Z) * _size.Y + y - _min.Y) * _size.X + x - _min.X;

        /// <summary>Only for cells in the place's grid (the block space's bounds see to that).</summary>
        public bool Get(int x, int y, int z)
        {
            int i = Index(x, y, z);
            byte k = _known[i];
            if (k != 0) return k == 2;
            BlockGrid before = _inst.Blocks;
            bool solid = _solid(x, y, z);
            // Kept only when read off the place's own blocks, standing throughout: read while it is down (it is shut for now only,
            // see Solid) or while it was stood again, it is read afresh next time.
            if (before != null && _inst.Blocks == before) _known[i] = solid ? (byte)2 : (byte)1;
            return solid;
        }

        public void Forget(PInt3 c)
        {
            if (_inst.Blocks is { } g && !g.InBounds(c) || c.X < _min.X || c.Y < _min.Y || c.Z < _min.Z || c.X >= _min.X + _size.X || c.Y >= _min.Y + _size.Y || c.Z >= _min.Z + _size.Z) return;
            _known[Index(c.X, c.Y, c.Z)] = 0;
            _slope[Index(c.X, c.Y, c.Z)] = 0;
        }

        readonly byte[] _slope; // 0 not read yet, 1 a whole block or air, 2.. a ramp rising (see Slopes) + 2

        /// <summary>A stair or a ramp: the way it rises as the creatures' space numbers it, or -1 (only in the grid's bounds).</summary>
        public int Slope(int x, int y, int z)
        {
            if (x < _min.X || y < _min.Y || z < _min.Z || x >= _min.X + _size.X || y >= _min.Y + _size.Y || z >= _min.Z + _size.Z) return -1;
            int i = Index(x, y, z);
            byte k = _slope[i];
            if (k == 0)
            {
                if (_inst.Blocks is not { } g) return -1; // the place is down (see Solid); read again once it stands
                Block b = g.InBounds(new PInt3(x, y, z)) ? g.Get(new PInt3(x, y, z)) : default;
                PInt3 v = b.Facing.Vec();
                int slope = b.Type is BlockType.Stair or BlockType.Ramp && Get(x, y, z) ? Wildlife.Slopes.Of(v.X, v.Z) : -1;
                _slope[i] = k = (byte)(slope + 2);
            }
            return k - 2;
        }
    }

    SolidCells _cells;

    /// <summary>Blocks of the place changed: its creatures read them afresh.</summary>
    public void Forget(IEnumerable<PInt3> cells)
    {
        if (_cells == null) return;
        foreach (PInt3 c in cells) _cells.Forget(c);
    }

    /// <summary>
    /// Solid to a creature: the place's walls, floors and roofs, its glass and its whole-cell fittings; not air, doors,
    /// rails or lattices, nor the furniture and clutter that fill only part of a cell (those are its
    /// <see cref="PlaceParts"/>, gone round or under as they really stand). Below ground, rock outside the rooms.
    /// </summary>
    public static bool Solid(PoiInstance inst, int x, int y, int z)
    {
        // While the place is down its blocks are let go (PoiSiting.DropGrid) and made again if it stands again; whatever still reads
        // it then (a creature's search asked as it stood and run on a worker since, its sim, which outlives the stand) finds it shut.
        if (inst.Blocks is not { } g) return true;
        var c = new PInt3(x, y, z);
        Block b = g.Get(c);
        if (b.IsAir) return y <= Assembler.GroundY && !inst.Layout.Occupied[c];
        return PlaceParts.Legacy ? Built(b) : Built(b) && !BlockInfo.IsPart(b.Type);
    }

    /// <summary>A place's cells as its creatures meet them, and their bounds (max exclusive): its blocks, and a crashed hulk's vessel where it lies (out past the place's grid, the ground).</summary>
    public readonly record struct Cells(Func<int, int, int, bool> Solid, Vector3I Min, Vector3I Max);

    public static Cells CellsOf(PoiInstance inst, Decor decor)
    {
        BlockGrid g = inst.Blocks;
        var min = new Vector3I(g.Min.X, g.Min.Y, g.Min.Z);
        var max = new Vector3I(g.Min.X + g.Size.X, g.Min.Y + g.Size.Y, g.Min.Z + g.Size.Z);
        if (HullSpace.Of(inst, decor) is not { } hull) return new Cells((x, y, z) => Solid(inst, x, y, z), min, max);
        // (the grid's bounds by value: the cells never hold the grid itself, which goes while the place is down)
        bool InGrid(int x, int y, int z) => x >= min.X && y >= min.Y && z >= min.Z && x < max.X && y < max.Y && z < max.Z;
        return new Cells((x, y, z) => hull.Cell(x, y, z) ?? (InGrid(x, y, z) ? Solid(inst, x, y, z) : y <= Assembler.GroundY),
            new Vector3I(Math.Min(min.X, hull.Min.X), Math.Min(min.Y, hull.Min.Y), Math.Min(min.Z, hull.Min.Z)),
            new Vector3I(Math.Max(max.X, hull.Max.X), Math.Max(max.Y, hull.Max.Y), Math.Max(max.Z, hull.Max.Z)));
    }

    /// <summary>
    /// Whether a creature stands where an open cell reaches it, as a test; set down anywhere else it is taken out (<see cref="CullUnreached"/>): a pocket under a plate laid on the ground, a sealed tank, a void between
    /// a floor and the earth, a solid cell (open air flooded from the sky, the way in and every room, six ways). Whoever
    /// lives in a place can come out of it where you can see them.
    /// </summary>
    public static Func<Creature, bool> Reach(PoiInstance inst, PoiPlan plan, Decor decor)
    {
        Cells cells = CellsOf(inst, decor);
        PInt3 min = new(cells.Min.X, cells.Min.Y, cells.Min.Z), size = new(cells.Max.X - min.X, cells.Max.Y - min.Y, cells.Max.Z - min.Z);
        // The test holds only the cells reached: the flood's stack and the place's cells go once it is done (a test kept them,
        // up to 256 MB a world's places, T1.8).
        bool[] reached = Flood(cells, min, size, inst.Layout.EntranceCell, plan);
        return c =>
        {
            Vector3 mid = c.Species.Climbs ? Crawl.Center(c) : c.Position + Vector3.Up * 0.5f;
            int x = (int)MathF.Floor(mid.X), y = (int)MathF.Floor(mid.Y), z = (int)MathF.Floor(mid.Z);
            return !Within(min, size, x, y, z) || reached[CellIndex(min, size, x, y, z)]; // out beyond the place's blocks is the open ground
        };
    }

    static bool Within(PInt3 min, PInt3 size, int x, int y, int z) => x >= min.X && y >= min.Y && z >= min.Z && x < min.X + size.X && y < min.Y + size.Y && z < min.Z + size.Z;

    static int CellIndex(PInt3 min, PInt3 size, int x, int y, int z) => ((z - min.Z) * size.Y + y - min.Y) * size.X + x - min.X;

    /// <summary>The open cells reached from the sky, the way in and every room, six ways.</summary>
    static bool[] Flood(Cells cells, PInt3 min, PInt3 size, PInt3 gate, PoiPlan plan)
    {
        var reached = new bool[size.X * size.Y * size.Z];
        var stack = new Stack<(int, int, int)>();
        void Seed(int x, int y, int z)
        {
            if (Within(min, size, x, y, z)) stack.Push((x, y, z));
        }
        Seed(gate.X, gate.Y, gate.Z);
        foreach (PoiRoom r in plan.Rooms.Concat(plan.Yards)) Seed((int)r.Center.X, (int)MathF.Floor(r.Min.Y), (int)r.Center.Z);
        int top = min.Y + size.Y - 1;
        for (int x = min.X; x < min.X + size.X; x++)
            for (int z = min.Z; z < min.Z + size.Z; z++) Seed(x, top, z);
        while (stack.Count > 0)
        {
            var (x, y, z) = stack.Pop();
            if (!Within(min, size, x, y, z) || reached[CellIndex(min, size, x, y, z)] || cells.Solid(x, y, z)) continue;
            reached[CellIndex(min, size, x, y, z)] = true;
            stack.Push((x + 1, y, z)); stack.Push((x - 1, y, z)); stack.Push((x, y + 1, z));
            stack.Push((x, y - 1, z)); stack.Push((x, y, z + 1)); stack.Push((x, y, z - 1));
        }
        return reached;
    }

    /// <summary>Takes out of a sim the creatures <paramref name="reaches"/> says are where nothing reaches. The number taken out.</summary>
    public static int CullUnreached(WildSim sim, Func<Creature, bool> reaches)
    {
        int gone = 0;
        foreach (Creature c in sim.Creatures.ToArray())
        {
            if (c.Removed || c.InWalls || reaches(c)) continue;
            sim.Remove(c);
            gone++;
        }
        return gone;
    }

    /// <summary>A place's space as its creatures live in it: its cells, its stairs as slopes and its parts (tests make their own this way).</summary>
    public static BlockSpace SpaceOf(PlaceMemory m)
    {
        PoiInstance inst = m.Inst;
        BlockGrid g = inst.Blocks;
        Cells cells = CellsOf(inst, m.Decor);
        return new BlockSpace(cells.Solid, cells.Min, cells.Max)
        {
            Slope = (x, y, z) =>
            {
                Block b = g.InBounds(new PInt3(x, y, z)) ? g.Get(new PInt3(x, y, z)) : default;
                PInt3 v = b.Facing.Vec();
                return b.Type is BlockType.Stair or BlockType.Ramp ? Wildlife.Slopes.Of(v.X, v.Z) : -1;
            },
            Parts = PlaceParts.Of(m),
        };
    }

    /// <summary>Solid to a creature out on the surface: only what was built (walls, floors, roofs, heavy fittings), not the ground round it.</summary>
    public static bool BuiltSolid(PoiInstance inst, PInt3 c)
    {
        Block b = inst.Blocks.Get(c);
        return !b.IsAir && Built(b);
    }

    // Glass is as solid as the pane the player meets (a window's whole cell): a creature never walks through it or is
    // set down in it, half in the wall (places agent). Doors are their leaves (DoorWays); the rest are parts.
    static bool Built(Block b) => BlockInfo.Collides(b.Type) && b.Type is not (BlockType.Door or BlockType.Table or BlockType.Rail or BlockType.Lattice);

    /// <summary>
    /// Its sim, made once (worker-safe): the place's ground round it for anything that wanders
    /// out, and its creatures put in its blocks, each in its den, ambush, nest or beat.
    /// </summary>
    public void Populate(PlaceMemory memory, Deep deep, Deep.Sight seen, Slice.Game.WorldKey world)
    {
        if (Silent || Sim != null) return;
        PoiInstance inst = memory.Inst;
        BlockGrid g = inst.Blocks;
        float half = MathF.Max(MathF.Max(-g.Min.X, g.Max.X + 1), MathF.Max(-g.Min.Z, g.Max.Z + 1)) + 8f;
        var o = new Vector3(memory.Site.Origin.X, memory.Site.Origin.Y, memory.Site.Origin.Z);
        PlanetSurface.World.PlanetWorld planet = deep.Planet;
        var terrain = new WTerrain((x, z) => planet.Terrain.Natural(o.X + x, o.Z + z) - o.Y, half);
        var sim = new WildSim(deep.Data, terrain, new WNav(terrain.HalfSize, 3f)) { SpaceNav = deep.Paths, Made = deep.Made };
        Cells cells = CellsOf(inst, memory.Decor);
        _cells = new SolidCells(inst, cells);
        var space = new BlockSpace(_cells.Get, cells.Min, cells.Max) { Slope = _cells.Slope, Parts = PlaceParts.Of(memory) };
        // Each one's ID from its place's and its slot in the place's population.
        ulong site = memory.Site.Id;
        lock (deep.Lock) sim.Generate(n => Slice.Game.Seeds.Seed(world, site, Slice.Game.Roll.Creature, n), () => PoiFauna.Spawn(sim, Population, space, Fair(deep, seen, planet, o, space)));
        _reaches = Reach(inst, Rooms, memory.Decor);
        CullUnreached(sim, _reaches);
        Sim = sim;
        // Those that would have appeared in your sight wait, and are put down once they can be unseen.
        _space = space;
        _origin = o;
        if (Population.Deferred.Count > 0) lock (Pending) Pending.Add(this);
        // Its creatures are bodies no door shuts on.
        memory.Bodies.Add(() => CreatureBodies(sim));
    }

    /// <summary>
    /// Fair spawning, in a place's frame: never within the clearance of any sleeper on the world, never behind or beside one
    /// close by, and never where one can see it from where they stand (in their view cone, with a clear line); nor within a base's
    /// clearance (design 310), as on the surface, by what was <paramref name="seen"/>. Null (anything goes) while nobody and no base is about.
    /// </summary>
    public static Func<Vector3, bool> Fair(Deep deep, Deep.Sight seen, PlanetSurface.World.PlanetWorld planet, Vector3 origin, ISolidSpace space)
    {
        Deep.Viewer[] eyes = seen?.Eyes ?? [];
        Wildlife.Structure[] bases = seen?.Bases ?? [];
        if (eyes.Length == 0 && bases.Length == 0) return null;
        Vector3 Here(Vector3 world) => (planet != null ? planet.NearestCopy(world, origin) : world) - origin;
        var looks = new (Vector3 Eye, Vector3 Look)[eyes.Length];
        for (int i = 0; i < eyes.Length; i++) looks[i] = (Here(eyes[i].At), Flat(eyes[i].Look));
        var near = Array.ConvertAll(bases, b => new Wildlife.Structure { Name = b.Name, Mode = b.Mode, Center = Here(b.Center), HalfExtents = b.HalfExtents, Yaw = b.Yaw });
        SpawnRules rules = deep.Data.Spawning;
        float cone = MathF.Cos(Mathf.DegToRad(rules.ViewConeDegrees));
        return p =>
        {
            if (BaseZones.Blocks(near, p, rules.BaseClearance)) return false;
            foreach (var (eye, look) in looks)
                if (!Unseen(eye, look, cone, rules.ViewDistance, rules.CaveClearance, space, p)) return false;
            return true;
        };
    }

    /// <summary>A look along the ground, of unit length (forward when straight up or down).</summary>
    public static Vector3 Flat(Vector3 look)
    {
        look.Y = 0f;
        return look.LengthSquared() > 1e-4f ? look.Normalized() : Vector3.Forward;
    }

    /// <summary>A world spot (a cave's or a cell's anchor) at its copy nearest any sleeper on the world, and how far that is (infinite with nobody there).</summary>
    public static (Vector3 At, float D) Nearest(PlanetSurface.World.PlanetWorld planet, Vector3 anchor, IReadOnlyList<Slice.Player.Sleeper> on)
    {
        (Vector3 At, float D) best = (anchor, float.PositiveInfinity);
        foreach (Slice.Player.Sleeper s in on)
        {
            Vector3 feet = s.Body.WorldFeet, at = planet.NearestCopy(anchor, feet);
            if (at.DistanceTo(feet) < best.D) best = (at, at.DistanceTo(feet));
        }
        return best;
    }

    /// <summary>Whether a spot is fair to put something down at, seen from an eye looking one way (tests too).</summary>
    public static bool Unseen(Vector3 eye, Vector3 look, float cone, float viewDistance, float clearance, ISolidSpace space, Vector3 p)
    {
        Vector3 body = p + Vector3.Up * 0.6f, to = body - eye;
        float d = to.Length();
        if (d < clearance) return false;
        // Behind or beside you, close: never (you'd turn round into it).
        if (d < 30f && look.Dot(new Vector3(to.X, 0f, to.Z).Normalized()) < 0.3f) return false;
        if (d > viewDistance) return true;
        return !(look.Dot(to / d) > cone && SpaceMath.Clear(space, eye, body, 0f));
    }

    ISolidSpace _space;
    Vector3 _origin;
    Func<Creature, bool> _reaches;
    /// <summary>Places with spawns still waiting to be put down out of sight.</summary>
    static readonly List<PlaceFauna> Pending = new();

    /// <summary>On the main thread now and then: the waiting spawns of every place put down where you can't see them appear.</summary>
    public static void PutWaiting(Deep deep)
    {
        PlaceFauna[] all;
        lock (Pending) all = Pending.ToArray();
        foreach (PlaceFauna f in all)
        {
            if (f.Sim == null || f.Site == null) continue; // (a place taken down has let its blocks go: its spawns wait for it to stand again)
            lock (deep.Lock) PoiFauna.PutDeferred(f.Sim, f.Population, f._space, Fair(deep, deep.Seen, deep.Planet, f._origin, f._space), 2);
            CullUnreached(f.Sim, f._reaches);
            if (f.Population.Deferred.Count == 0) lock (Pending) Pending.Remove(f);
        }
    }

    /// <summary>A sim's creatures as the doors see them (local feet, radius, height; a climber as the ball it rides in).</summary>
    public static IEnumerable<(Vector3 Feet, float Radius, float Height)> CreatureBodies(WildSim sim)
    {
        foreach (Creature c in sim.Creatures.ToArray())
        {
            if (c.Dead || c.Removed || c.InWalls || c.Space == null) continue;
            if (c.Species.Climbs) { float r = c.Clearance; yield return (Crawl.Center(c) - Vector3.Up * r, r, 2f * r); }
            else yield return (c.Position, SpaceNav.PartRadius(c.Species), SpaceNav.PartHeight(c.Species));
        }
    }

    /// <summary>The place stands: its creatures are drawn, heard and step again, as they were left.</summary>
    public void Stand(Place place, PoiPlaces places)
    {
        if (Silent || Sim == null) return;
        _site = DeepSite.Create(places.Zone.Wildlife, Sim, "Creatures");
        _site.Town = place.Memory.Town;
        place.AddChild(_site);
    }

    /// <summary>The place is taken down: its creatures wait, as they were, for you to come back.</summary>
    public void Sit(Place place)
    {
        Site?.Release(free: false); // out of the world now; its node is freed with the place, a piece a frame; the sim is kept
        _site = null;
    }

    public DeepSite Site => _site != null && GodotObject.IsInstanceValid(_site) ? _site : null;

    /// <summary>Its blocks as its creatures live in them (null until populated).</summary>
    public ISolidSpace Space => _space;
}

/// <summary>
/// A world's caves: as each sleeper on it walks, on the surface or underground, the roomiest chamber ahead of them is filled once
/// with crawlers on its walls and ceiling and grazers at its moss (wildlife's <see cref="CaveFauna"/>), living in the planet's own
/// rock, so a cave is lived in before you get there and nothing turns up behind anyone. Each cave keeps its creatures for the game;
/// its sim stands only while a sleeper is near it.
/// </summary>
public partial class Caves : Node3D
{
    public SurfaceZone Zone;
    PlaceFauna.Deep Deep => Zone.Places.Fauna;

    /// <summary>The longest search for a chamber so far, on its worker, ms (tests).</summary>
    public double WorstMs { get; private set; }

    sealed class Cave
    {
        public Vector3 Anchor;      // canonical, whole metres: the sim's origin
        public WildSim Sim;
        public DeepSite Site;
    }

    readonly Dictionary<(int, int, int), Cave> _caves = new();
    double _timer;
    /// <summary>Where each sleeper last had a search made from.</summary>
    readonly Dictionary<Slice.Player.Sleeper, Vector3> _searchedFrom = new();

    /// <summary>How far ahead of you the search looks, and how far you walk between searches, m.</summary>
    const float Ahead = 14f, SearchEvery = 12f;
    /// <summary>At most this many filled caves stand within this far of you: walking a long tunnel doesn't fill it again and again.</summary>
    const int MostNear = 3;
    const float NearCaves = 60f;

    /// <summary>Caves found and filled so far (tests).</summary>
    public int Found => _caves.Count;

    /// <summary>Searches for a chamber made so far, whether or not one was found and filled (tests).</summary>
    public int Searched { get; private set; }

    /// <summary>Somewhere that isn't a cave: a place's rooms.</summary>
    bool Indoors(Vector3 feet) => Zone.Places.PlaceAt(feet) != null;

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn) return;
        _timer -= delta;
        if (_timer > 0) return;
        _timer = 2.0;
        PlaceFauna.Deep deep = Deep;
        PlaceFauna.PutWaiting(deep);
        IReadOnlyList<Slice.Player.Sleeper> on = Zone.Game.Worlds.SleepersOn(Zone);
        var planet = Zone.Planet;
        foreach (Cave c in _caves.Values)
        {
            var (at, d) = PlaceFauna.Nearest(planet, c.Anchor, on);
            if (c.Site != null && d > 160f) { c.Site.Release(); c.Site = null; }
            else if (c.Site == null && d < 100f) Stand(c, at);
            else if (c.Site != null) c.Site.Position = at;
        }
        if (_search != null)
        {
            if (!_search.Taken(Zone.Tick)) return;
            Task<(Cave Cave, (int, int, int) Key)> done = _search.Task;
            _search = null;
            if (done.IsFaulted) return; // (a search that threw: the next one will do)
            var (found, key) = done.Result;
            if (found != null && !_caves.ContainsKey(key))
            {
                _caves[key] = found;
                Stand(found, PlaceFauna.Nearest(planet, found.Anchor, on).At);
            }
            return;
        }
        // One search at a time, from the first sleeper in the game's order out on foot in the open who has walked on since theirs.
        foreach (Slice.Player.Sleeper s in on)
        {
            Slice.Player.Survivor b = s.Body;
            Vector3 feet = b.WorldFeet;
            if (b.Seated != null || b.Body.Frame != null || s.Suit.Dead || Indoors(feet)) continue;
            if (_searchedFrom.TryGetValue(s, out Vector3 from) && from.DistanceTo(feet) < SearchEvery) continue;
            // Repeat spawns capped: while enough caves stand round them, no more are filled.
            int near = 0;
            foreach (Cave c in _caves.Values) if (c.Site != null && planet.NearestCopy(c.Anchor, feet).DistanceTo(feet) < NearCaves) near++;
            if (near >= MostNear) continue;
            _searchedFrom[s] = feet;
            float surface = Zone.Grounds.Natural(feet.X, feet.Z);
            var anchor = new Vector3(MathF.Round(feet.X), MathF.Round(feet.Y), MathF.Round(feet.Z));
            var space = new TickVoxels(planet, new Vector3I((int)anchor.X, (int)anchor.Y, (int)anchor.Z));
            float time = Zone.Wildlife.Time;
            Vector3 look = PlaceFauna.Flat(b.WorldLook());
            Func<Vector3, bool> unseen = PlaceFauna.Fair(deep, deep.Seen, planet, anchor, space); // never beside or behind anyone on the world, never in their sight, never by a base
            _search = Zone.Later(_ => Search(planet, deep, space, anchor, look, surface, time, unseen), SearchLead, "a cave search"); // taken at the next look
            Searched++;
            return;
        }
    }

    /// <summary>Looks for the roomiest chamber round a point and fills it, off the main thread (a private sim, its rock only read).</summary>
    (Cave, (int, int, int)) Search(PlanetSurface.World.PlanetWorld planet, PlaceFauna.Deep deep, TickVoxels space, Vector3 anchor, Vector3 look, float surface, float time, Func<Vector3, bool> unseen)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        float Height(float x, float z) => planet.Terrain.Natural(anchor.X + x, anchor.Z + z) - anchor.Y;
        bool found = CaveFauna.FindChamber(space, look * Ahead, 16f, out Vector3 floor, Height);
        WorstMs = Math.Max(WorstMs, clock.Elapsed.TotalMilliseconds);
        if (!found) return (null, default);
        Vector3 chamber = planet.Canonical(anchor + floor);
        var key = ((int)MathF.Floor(chamber.X / 24f), (int)MathF.Floor(chamber.Y / 24f), (int)MathF.Floor(chamber.Z / 24f));
        if (_caves.ContainsKey(key)) return (null, default);
        var cave = new Cave { Anchor = planet.Canonical(anchor) };
        var terrain = new WTerrain(Height, 40f);
        cave.Sim = new WildSim(deep.Data, terrain, new WNav(terrain.HalfSize, 3f)) { Time = time, SpaceNav = deep.Paths, Made = deep.Made };
        ulong seed = Hash.Of(planet.Spec.Seed, key.Item1, key.Item2, key.Item3);
        int depth = Math.Max(1, (int)((surface - (anchor.Y + floor.Y)) / 12f) + 1);
        List<Creature> put;
        lock (deep.Lock) put = CaveFauna.Populate(cave.Sim, space, deep.Fauna, floor + Vector3.Up, 16f, seed, depth, crawlers: 1, subsisters: (int)MathF.Round(3f * deep.Livable), allow: unseen, dark: deep.Life.Dark);
        if (put.Count == 0) return (null, default); // nowhere out of anyone's sight: the next search may do better
        return (cave, key);
    }

    /// <summary>A search is taken at the next look, 2 s of ticks on (T1.11: on a tick, never when its worker is done).</summary>
    TickJob<(Cave Cave, (int, int, int) Key)> _search;
    const int SearchLead = 120;
    void Stand(Cave c, Vector3 at)
    {
        c.Site = DeepSite.Create(Zone.Wildlife, c.Sim, "Cave");
        AddChild(c.Site);
        c.Site.GlobalPosition = at;
    }

    /// <summary>
    /// The cave creatures' rock: the planet's voxels as they were on the tick the search was asked for, the same on every run of a seed
    /// (T1.11): what was dug round the anchor then, and the ground as generated everywhere (read on the search's worker, never on the
    /// main thread, and never "as far as the streamer has got").
    /// </summary>
    sealed class TickVoxels : ISolidSpace
    {
        readonly TD.ChunkStore _store;
        readonly GalHack.Terrain.PlanetTerrainSource _source;
        readonly Dictionary<TD.Int3, ulong[]> _dug;
        readonly Vector3I _offset;

        /// <summary>Chunks out from the anchor whose digging is read, across and up or down: past every ray and chamber a search casts.</summary>
        const int Across = 8, Up = 4;

        public TickVoxels(PlanetSurface.World.PlanetWorld planet, Vector3I offset)
        {
            _store = planet.Terrain.Store;
            _source = planet.Source;
            _offset = offset;
            TD.Int3 at = TD.ChunkStore.ChunkOf(new TD.Int3(offset.X, offset.Y, offset.Z));
            var round = new List<TD.Int3>();
            for (int y = -Up; y <= Up; y++)
            for (int z = -Across; z <= Across; z++)
            for (int x = -Across; x <= Across; x++)
                round.Add(new TD.Int3(at.X + x, at.Y + y, at.Z + z));
            _dug = _store.RemovedNow(round);
        }

        // Rock to them: what a place, a sewer, a station or a buried bunker digs out below the ground (its walls and floors
        // are blocks the voxels don't hold, and its own creatures live there): no cave is ever found in it, and nothing of a
        // cave walks, lies or strikes through it.
        bool Kept(float x, float y, float z) =>
            _source.Dug((int)MathF.Floor(x) + _offset.X, (int)MathF.Floor(y) + _offset.Y, (int)MathF.Floor(z) + _offset.Z);

        public float Density(Vector3 p) =>
            Kept(p.X, p.Y, p.Z) ? 1f : _store.SampleDensity(new System.Numerics.Vector3(p.X + _offset.X, p.Y + _offset.Y, p.Z + _offset.Z), _dug);

        public bool SolidCell(int x, int y, int z) =>
            Kept(x + 0.5f, y + 0.5f, z + 0.5f) || _store.IsSolid(new TD.Int3(x + _offset.X, y + _offset.Y, z + _offset.Z), _dug);
    }
}
