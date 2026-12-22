using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;

namespace Slice.Worlds;

/// <summary>
/// Where everything is, on disk (saves' persistence core, ARCHITECTURE.md 4c): every holder's record, committed before each
/// crossing, and what was left in a system out among the stars put back when it is come back to.
/// </summary>
public partial class WorldManager
{
    /// <summary>Where everything is, on disk (saves' persistence core), committed before each crossing; made with the start world's orbit.</summary>
    public ZoneLedger Ledger { get; private set; }

    readonly Dictionary<Slice.Game.WorldKey, long> _made = new();

    /// <summary>
    /// The ID of a thing made in play in a world (a structure built, a bag dropped, a device set down): its world's next count,
    /// through the seed helper. The count is kept by world key, so a world freed and made again goes on from where it was
    /// (root-fix task T3.2 keeps it in the world's change record on disk).
    /// </summary>
    public ulong Made(SurfaceZone zone) => Made(WorldKeyOf(zone));

    /// <summary>A world's maker of IDs for its wildlife sims (<see cref="Wildlife.WildSim.Made"/>), its key taken now, on the main thread.</summary>
    public Func<ulong> MadeIn(SurfaceZone zone)
    {
        Slice.Game.WorldKey world = WorldKeyOf(zone);
        return () => Made(world);
    }

    /// <inheritdoc cref="Made(SurfaceZone)"/>
    public ulong Made(Slice.Game.WorldKey world)
    {
        long n;
        lock (_made) _made[world] = n = _made.GetValueOrDefault(world) + 1; // (a creature born in a sim stepped or filled off the main thread asks too)
        return GalHack.Hash.Made(Slice.Game.Seeds.Base(world), n);
    }

    /// <summary>
    /// Gives a world's generated places and ruins their IDs as it arrives (its plan is made on a worker before it is in play): each
    /// from its cell under the world's key, so a place asked again, or its world made again from its seed, has the same one, and
    /// two copies of one layout never share one.
    /// </summary>
    internal void Identify(SurfaceZone zone)
    {
        Slice.Game.WorldKey world = WorldKeyOf(zone);
        foreach (PlanetSurface.Poi.PoiSite p in zone.Planet.Pois) p.Id = PlaceId(world, p);
        foreach (PlanetSurface.Infra.FlavourRuin r in zone.Planet.Infra.Ruins) r.Id = Slice.Game.Seeds.Seed(world, 0, Slice.Game.Roll.Ruin, r.OriginX, r.OriginY, r.OriginZ);
    }

    /// <summary>A deposit's ID: from its cell (to the metre, across the world's wrap) under its world's key, so one on another world is another.</summary>
    public static ulong DepositId(Slice.Game.WorldKey world, SurfaceZone zone, Vector3 at) => Slice.Game.Seeds.Seed(world, 0, Slice.Game.Roll.Deposit,
        Mathf.RoundToInt((float)Planets.Gen.Mathx.WrapX(at.X, zone.Planet.Width)), Mathf.RoundToInt((float)Planets.Gen.Mathx.Wrap(at.Z, zone.Planet.Height)));

    /// <summary>A place's ID: from its cell under its world's key.</summary>
    public static ulong PlaceId(Slice.Game.WorldKey world, PlanetSurface.Poi.PoiSite p) => Slice.Game.Seeds.Seed(world, 0, Slice.Game.Roll.Place, p.Origin.X, p.Origin.Y, p.Origin.Z);

    /// <summary>Everything that holds items or blocks, in every zone, with where it is (the ledger's view).</summary>
    public IEnumerable<Holder> Holders()
    {
        foreach (Slice.Player.Sleeper sleeper in Game.Sleepers) // each its own holder, by its ID
        {
            Survivor s = sleeper.Body;
            Vessel aboard = s.Seated ?? (s.Body.Frame != null ? s.Aboard : null);
            Slice.Game.WorldKey sleeperZone = aboard != null ? CabinKeyOf(aboard) : WorldKeyOf(s.Zone);
            yield return new Holder(Slice.Game.Seeds.Record(sleeper.Id), "sleeper", sleeperZone, aboard != null ? Slice.Game.Seeds.Record(aboard.Id) : null, "Sleeper", sleeper.Pack.Storage.Contents, 0, GalHack.Claims.Claim.Sleepers);
        }
        foreach (SurfaceZone zone in AllZones())
        {
            if (zone == null || !zone.IsNodeReady()) continue; // not set up yet: nothing in it
            Slice.Game.WorldKey name = WorldKeyOf(zone);
            bool freed = SystemOf(zone) != Home; // freed when its system is left: where each thing is goes in its record, to be put back
            foreach (Vessel v in zone.Vessels)
            {
                Bill items = v.Storage.Contents;
                foreach (var c in v.Machines.Values) Add(items, c.Tray);
                Add(items, v.InLockers()); // its lockers' own, kept on their blocks' records
                yield return new Holder(Slice.Game.Seeds.Record(v.Id), "structure", name, null, v.Name, items, v.Structure.Count, v.Structure.Claim, freed ? PlacingOf(v, zone) : null);
            }
            foreach (Lootable l in zone.Loot.All)
                yield return new Holder(Slice.Game.Seeds.Record(l.Id), "container", name, null, l.Name, l.Storage.Contents, 0, l.Claim, freed ? PlacingOf(l, zone) : null);
            foreach (Device d in zone.Devices)
            {
                Bill items = d.Storage?.Contents ?? new Bill();
                if (d.Constructor != null) Add(items, d.Constructor.Tray);
                yield return new Holder(Slice.Game.Seeds.Record(d.Id), "device", name, null, d.Label, items, 0, d.Claim);
            }
        }
    }

    static void Add(Bill to, Bill from) => to.Add(from); // with their ages

    /// <summary>A structure's cabin's key: the structure's ID alone, so it stays with the structure wherever it goes.</summary>
    public Slice.Game.WorldKey CabinKeyOf(Vessel v) => Slice.Game.WorldKey.CabinOf(v.Id);

    /// <summary>The structure in play under a record id, or null.</summary>
    public Vessel Find(string id) => AllZones().SelectMany(z => z.Vessels).FirstOrDefault(v => Slice.Game.Seeds.Record(v.Id) == id);

    /// <summary>
    /// A world's holders that go for good report it to the ledger, the only way a record leaves it (ARCHITECTURE.md 4c: gone only
    /// when destroyed): a structure taken out of the world, a container emptied and taken away or a body gone, a device taken down.
    /// A world parked, freed or loading reports nothing: its records wait as they are.
    /// </summary>
    internal void Report(SurfaceZone zone) => zone.HolderGone += id => Ledger?.Gone(Slice.Game.Seeds.Record(id));

    /// <summary>Every record brought up to date and a snapshot asked for, before a world goes (a park, a free): nothing waits on the disk.</summary>
    internal void Keep()
    {
        if (Ledger != null && Game.Local != null) Ledger.Snapshot(Holders().ToList());
    }

    // ---- What was left out among the stars --------------------------------------------------------

    /// <summary>The totals of what is held: in play now, and kept in the ledger for what no holder in play has (worlds out of play).</summary>
    internal (int Items, int Blocks) TotalsKept()
    {
        List<Holder> held = Holders().ToList();
        var (items, blocks) = ZoneLedger.Totals(held);
        var (keptItems, keptBlocks) = Ledger.UnheldTotals(held);
        return (items + keptItems, blocks + keptBlocks);
    }

    /// <summary>
    /// What the ledger kept of a system's zones put back where it was, in each zone made so far: each structure (<see cref="PutBack"/>),
    /// each container with its contents, each with its own ID.
    /// </summary>
    internal void Restore(SystemInPlay a)
    {
        if (a == null) return;
        foreach (SurfaceZone zone in a.Zones.ToList())
        foreach (var (record, type, claim, kept, items) in Ledger.KeptIn(WorldKeyOf(zone)).ToList())
        {
            if (zone.Vessels.Exists(v => v.Id == kept.Id) || zone.Loot.All.Exists(l => l.Id == kept.Id)) continue; // there already
            if (type == "structure" && kept.Blueprint != null) PutBack(zone, record, kept, items);
            // A container comes back with its claim and ID; its label (an object reference) is lost until T3.1b names things by ID.
            else if (type == "container" && !items.IsEmpty) zone.Loot.Kept(items, At(zone, kept), claim, null, kept.Id);
        }
    }

    /// <summary>
    /// A structure the ledger kept put back in its zone: from its blueprint at its place and turn, with what it held and its rooms' air,
    /// under its own ID, each block with its own record (its cryopods' IDs: <see cref="Slice.Player.PodId"/>; its lockers' owners and contents). Null, said, if its blueprint won't load.
    /// </summary>
    internal Vessel PutBack(SurfaceZone zone, string record, ZoneLedger.Placing kept, Bill items)
    {
        Structure s = Blueprint.Load(kept.Blueprint, zone.Data.Catalogue, out List<string> errors); // its core brings its claim back
        if (s == null || errors.Count > 0) { GD.PrintErr($"fold: {record} didn't come back: {string.Join("; ", errors)}"); return null; }
        Vessel w = Vessel.Spawn(zone, s, At(zone, kept).ToNumerics(), 0f, landed: false, id: kept.Id);
        var kturn = new N.Quaternion(kept.Turn[0], kept.Turn[1], kept.Turn[2], kept.Turn[3]);
        w.Body.Rotation = zone is OrbitZone ot ? N.Quaternion.Normalize(ot.Home.Turn * kturn) : kturn;
        w.Binding.Teleport();
        w.Storage.AddAll(zone.Data.Items.Still(items.Without(w.InLockers()))); // its lockers and fridges came back holding their own (their records'), with their ages; the rest is its shared storage's
        w.Restore(kept.Air, Game.Clock);
        return w;
    }

    /// <summary>Where a holder was kept, in its zone: its place was kept in its zone's frame body's own (an orbit's world moves when it is entered again).</summary>
    static Vector3 At(SurfaceZone zone, ZoneLedger.Placing kept)
    {
        N.Vector3 kat = new(kept.At[0], kept.At[1], kept.At[2]);
        return (zone is OrbitZone o ? o.Home.ToWorld(kat) : kat).ToGodot();
    }

    /// <summary>
    /// Where a holder in a system out among the stars is, to be put back there: a structure's blueprint and turn, a
    /// container's place; in an orbit, in its own body's frame (the zone's fixed frame). A
    /// wreck of the orbit's own comes back from its plan, under the same id: none (its blueprint, saved at every commit
    /// out there, was 140 ms a fold).
    /// </summary>
    internal static ZoneLedger.Placing PlacingOf(object thing, SurfaceZone zone)
    {
        OrbitZone o = zone as OrbitZone;
        N.Vector3 Here(N.Vector3 p) => o != null ? o.Home.ToGlobe(p) : p;
        N.Quaternion Turned(N.Quaternion q) => o != null ? N.Quaternion.Normalize(N.Quaternion.Conjugate(o.Home.Turn) * q) : q;
        return thing switch
        {
            Vessel { Derelict: not null } => null,
            Vessel v when Turned(v.Body.Rotation) is var t => new ZoneLedger.Placing(v.Id, Blueprint.Save(v.Structure), Floats(Here(v.Body.Position)), new[] { t.X, t.Y, t.Z, t.W }, v.AirRecords()),
            Lootable l => new ZoneLedger.Placing(l.Id, null, Floats(Here(l.Position.ToNumerics())), null),
            _ => null,
        };
    }

    static float[] Floats(N.Vector3 p) => new[] { p.X, p.Y, p.Z };
}
