using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Items;
using Slice.Construction;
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
        foreach (SurfaceZone zone in AllZones())
        {
            zone.CrashSites?.Written(); // (a wreck let go of a moment ago is the ledger's by now; space has no crash sites)
            foreach (Vessel v in zone.Vessels.Where(v => v.Parting).ToList()) v.Part(int.MaxValue); // (blocks, and what they hold, in no vessel yet)
        }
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
                Bill rest = new(); // what no block's own record says: what its machines' runs had taken
                if (freed) // (their queues go with their world: it is in its storage when it is put back)
                    foreach (var c in v.Machines.Values) Add(rest, c.InWork);
                Bill items = v.Cargo();
                Add(items, rest);
                yield return new Holder(Slice.Game.Seeds.Record(v.Id), "structure", name, null, v.Name, items, v.Structure.Count, v.Structure.Claim, freed && !v.AsPlanned(items) ? PlacingOf(v, zone) : null, rest, v.Build?.Kept());
            }
            foreach (Lootable l in zone.Loot.All)
                yield return new Holder(Slice.Game.Seeds.Record(l.Id), "container", name, null, l.Name, l.Storage.Contents, 0, l.Claim, freed ? PlacingOf(l, zone) : null);
            foreach (Device d in zone.Devices)
            {
                Bill items = d.Storage?.Contents ?? new Bill();
                if (freed && d.Constructor != null) Add(items, d.Constructor.InWork);
                yield return new Holder(Slice.Game.Seeds.Record(d.Id), "device", name, null, d.Label, items, 0, d.Claim, freed ? PlacingOf(d, zone) : null);
            }
            foreach (Slice.Vehicles.HoverBike b in zone.Bikes.All) // holding nothing, theirs who set it down
                yield return new Holder(Slice.Game.Seeds.Record(b.Id), "device", name, null, "Hover bike", new Bill(), 0, GalHack.Claims.Claim.Sleepers, freed ? PlacingOf(b, zone) : null);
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
    internal void Report(SurfaceZone zone) => zone.HolderGone += id =>
    {
        Vessel planned = zone.Vessels.Find(v => v.Id == id && v.FromPlan);
        string record = Slice.Game.Seeds.Record(id);
        Ledger?.Gone(record, planned == null ? null : new Holder(record, "structure", WorldKeyOf(zone), null, planned.Name, new Bill(), 0, planned.Structure.Claim));
    };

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
    /// A system arrived in: what the ledger kept of it put back in each of its zones that is ready (<see cref="Restore(SurfaceZone)"/>). One
    /// ready only later, a world warped to or a moon come near, has its own put back as it is made (<see cref="PutBackIn"/>).
    /// </summary>
    internal void Restore(SystemInPlay a)
    {
        if (a == null) return;
        foreach (SurfaceZone zone in a.Zones.ToList())
            if (zone is OrbitZone o ? o.Ready : zone.Arrived)
                foreach (string _ in Restore(zone)) { }
    }

    /// <summary>
    /// The last of a world's making (a surface's arriving, an orbit's setting up): what the ledger kept of it put back, a thing a step, if its
    /// system is in play. In one being made for a jump still to land it waits for the arrival (<see cref="Restore(SystemInPlay)"/>).
    /// </summary>
    internal IEnumerable<string> PutBackIn(SurfaceZone zone) => SystemOf(zone) is { Arrived: true } ? Restore(zone, steps: true) : Enumerable.Empty<string>();

    /// <summary>
    /// What the ledger kept of a zone put back where it was: each structure (<see cref="SetDown"/>), each container with its contents, each
    /// device or hover bike set down on its own, each with its own ID, a step each. In <paramref name="steps"/> a structure's
    /// blueprint is read on a worker and it is drawn over the frames after, so none shows as a hitch.
    /// </summary>
    IEnumerable<string> Restore(SurfaceZone zone, bool steps = false)
    {
        if (Ledger == null) yield break;
        var bases = new List<Vessel>();
        foreach (var (record, type, claim, kept, items, build) in Ledger.KeptIn(WorldKeyOf(zone)).ToList())
        {
            if (zone.Vessels.Exists(v => v.Id == kept.Id) || zone.Loot.All.Exists(l => l.Id == kept.Id) || zone.Devices.Exists(d => d.Id == kept.Id)
                || zone.Bikes.All.Any(b => b.Id == kept.Id)) continue; // there already
            if (type == "structure" && kept.Grounded && kept.FromPlan && claim == GalHack.Claims.Claim.None) continue; // a crash site's wreck, nobody's: it stands again once somebody is near (Hulks)
            if (type == "structure" && kept.Blueprint != null)
            {
                if (!steps)
                {
                    if (PutBack(zone, record, kept, items, build, clear: false) is { } at && kept.Base && !kept.Grounded) bases.Add(at);
                    continue;
                }
                var reading = zone.Generation.Run(_ => (Craft: Read(zone, record, kept), Build: HalfBuilt.From(build, zone.Data)));
                while (!reading.IsCompleted) yield return "a structure left here read";
                if (reading.Result.Craft is not { } s) continue;
                Vessel w = SetDown(zone, s, kept, items, drawLater: true);
                w.Build = reading.Result.Build;
                yield return "a structure left here set down";
                if (kept.Base && !kept.Grounded) bases.Add(w);
            }
            // A container comes back with its claim and ID; its label (an object reference) is lost until T3.1b names things by ID.
            else if (type == "container" && !items.IsEmpty) zone.Loot.Kept(items, At(zone, kept), claim, null, kept.Id);
            else if (type == "device" && kept.Item == Slice.Vehicles.HoverBike.ItemId) zone.Bikes.PutBack(At(zone, kept), GalHack.Physics.MathX.Heading(TurnOf(zone, kept)), kept.Id, kept.Look);
            else if (type == "device" && kept.Item != null) Device.PutBack(zone, kept.Item, new Transform3D(new Basis(TurnOf(zone, kept).ToGodot()), At(zone, kept)), claim, kept.Id, items, kept.Alight);
            yield return $"a {type} left here";
        }
        // A base's ground meets its blocks and is out of its rooms and from before its doors as it was, a 16 m column of it a step; once everything left here stands again, as what something
        // stands on isn't cleared from before a door. (A hulk lies in ground that was never cut for it.)
        foreach (Vessel w in bases)
            if (!steps) w.ClearGround(rooms: true);
            else foreach (int _ in w.ClearGroundInSteps()) yield return "the ground under a structure left here";
    }

    /// <summary>
    /// A thing <paramref name="zone"/>'s plan makes under <paramref name="id"/> (a wreck adrift, a hulk come down): is it the ledger's to answer for
    /// now, not the plan's? It is once anything on it has changed, wherever it is: there already, put back here as it was left
    /// (<paramref name="back"/>), gone to another world, or destroyed (null). False for one never met or left as it was, which the plan makes, the same.
    /// </summary>
    /// <param name="read">What the ledger says of it, read on a worker before (<see cref="Reads"/>); read here and now if there is none, or its record has changed since.</param>
    internal bool KeptOf(SurfaceZone zone, ulong id, out Vessel back, Remembered read = null)
    {
        back = zone.Vessels.Find(v => v.Id == id);
        if (back != null) return true;
        if (Ledger?.Of(Slice.Game.Seeds.Record(id)) is not { } r) return false;
        if (read == null || !ReferenceEquals(read.Record, r)) read = Reads(zone, id)();
        var kept = read.Kept;
        if (kept.Destroyed || kept.Zone != WorldKeyOf(zone)) return true;
        if (kept.Place?.Blueprint == null) return false;
        if (read.Craft == null) return true; // (its blueprint won't load, said)
        back = SetDown(zone, read.Craft, kept.Place, kept.Items, drawLater: false, read.Ready);
        back.Build = HalfBuilt.From(kept.Build, zone.Data);
        if (kept.Place.Base && !kept.Place.Grounded) back.ClearGround(rooms: true);
        return true;
    }

    /// <summary>What the ledger says of a thing its world's plan makes, its record read whole: the structure it was left as, readied, if the ledger keeps how it stands here.</summary>
    internal sealed record Remembered(GalHack.Persistence.SaveRecord Record, (Slice.Game.WorldKey Zone, ZoneLedger.Placing Place, Bill Items, bool Destroyed, ZoneLedger.Building Build) Kept,
        Structure Craft, Slice.Vessels.Readied Ready);

    /// <summary>The reading of what the ledger says of a thing (<see cref="KeptOf"/>), for a worker: a big wreck's record is some megabytes. Null where it says nothing.</summary>
    internal Func<Remembered> Reads(SurfaceZone zone, ulong id)
    {
        if (Ledger?.Of(Slice.Game.Seeds.Record(id)) is not { } r) return null;
        Slice.Game.WorldKey here = WorldKeyOf(zone);
        return () =>
        {
            var kept = ZoneLedger.Reading(r);
            if (kept.Destroyed || kept.Zone != here || kept.Place?.Blueprint == null || Read(zone, r.Id, kept.Place) is not { } s) return new(r, kept, null, null);
            return new(r, kept, s, Slice.Vessels.Readied.Of(s));
        };
    }

    /// <summary>
    /// A wreck about to be let go of (<see cref="Slice.Places.Hulks"/>), as its record will say it, but for its blueprint, which <see cref="RecordOf"/> writes on a worker
    /// once it is out of play: nothing changes it from then on. One just as its plan made it is recorded so, and its plan makes it again.
    /// </summary>
    internal Holder LeavingOf(Vessel v, SurfaceZone zone)
    {
        Bill items = v.Cargo();
        return new Holder(Slice.Game.Seeds.Record(v.Id), "structure", WorldKeyOf(zone), null, v.Name, items, v.Structure.Count, v.Structure.Claim,
            v.AsPlanned(items) ? null : PlacingOf(v, zone, text: false), new Bill());
    }

    /// <summary>Its whole record (any thread: the structure is out of play).</summary>
    internal static GalHack.Persistence.SaveRecord RecordOf(Holder h, Structure s) => ZoneLedger.Record(h.Place == null ? h : h with { Place = h.Place with { Blueprint = Blueprint.Save(s) } });

    /// <summary>Has the ledger ever had this structure?</summary>
    internal bool Met(ulong id) => Ledger != null && Ledger.Knows(Slice.Game.Seeds.Record(id), out _);

    /// <summary>
    /// A structure the ledger kept, from its blueprint, its core bringing its claim back (any thread). Null, said, if its blueprint won't load.
    /// </summary>
    static Structure Read(SurfaceZone zone, string record, ZoneLedger.Placing kept)
    {
        Structure s = Blueprint.LoadKept(kept.Blueprint, zone.Data.Catalogue, out List<string> errors);
        if (s != null && errors.Count == 0) return s;
        GD.PrintErr($"fold: {record} didn't come back: {string.Join("; ", errors)}");
        return null;
    }

    /// <summary>A structure the ledger kept put back in its zone at once (<see cref="SetDown"/>), or null (<see cref="Read"/>).</summary>
    /// <param name="build">The blueprint it was half built from, or null.</param>
    /// <param name="clear">Whether a base clears its ground now: not where more is still to be put back round it.</param>
    internal static Vessel PutBack(SurfaceZone zone, string record, ZoneLedger.Placing kept, Bill items, ZoneLedger.Building build = null, bool clear = true)
    {
        if (Read(zone, record, kept) is not { } s) return null;
        Vessel w = SetDown(zone, s, kept, items, drawLater: false);
        w.Build = HalfBuilt.From(build, zone.Data);
        if (clear && kept.Base && !kept.Grounded) w.ClearGround(rooms: true);
        return w;
    }

    /// <summary>
    /// A structure the ledger kept set down in its zone at its place and turn, with its rooms' air, under its own ID, each block with its
    /// own record (its cryopods' IDs: <see cref="Slice.Player.PodId"/>; its containers', lockers' and fridges' contents with their ages; its
    /// lockers' owners). <paramref name="items"/>: what it held that none of those says (<see cref="Holder.Rest"/>), for its containers
    /// by the fill order; what they have no room for is set down by it.
    /// </summary>
    static Vessel SetDown(SurfaceZone zone, Structure s, ZoneLedger.Placing kept, Bill items, bool drawLater, Slice.Vessels.Readied ready = null)
    {
        Vessel w = Vessel.PutBack(zone, s, At(zone, kept).ToNumerics(), TurnOf(zone, kept), kept, drawLater, ready);
        w.DressLater(kept.Dressing?.Select(d => d.Piece()), zone.Decor);
        if (w.Storage.AddAll(zone.Data.Items.Still(items)) is { IsEmpty: false } left) w.SetDownAt(w.Machines.Keys.FirstOrDefault(), left); // (its containers, lockers and fridges came back holding their own: this is what its machines' runs had taken)
        w.Restore(kept.Air, zone.Game.Clock);
        w.Power.ChargeMJ = kept.Charge; // its bank as it was
        return w;
    }

    /// <summary>The body of an orbit in whose frame a holder's place was kept: the moon that carried it along, or the orbit's own.</summary>
    static Celestial Beside(OrbitZone o, ZoneLedger.Placing kept) => kept.Beside == 0 ? o.Home : o.Bodies.First(c => c.Body.Anchor.Key == kept.Beside);

    /// <summary>Where a holder was kept, in its zone: its place was kept in the frame of the body that carried it (an orbit's world moves when it is entered again, and its moons go round).</summary>
    static Vector3 At(SurfaceZone zone, ZoneLedger.Placing kept)
    {
        N.Vector3 kat = new(kept.At[0], kept.At[1], kept.At[2]);
        return (zone is OrbitZone o ? Beside(o, kept).ToWorld(kat) : kat).ToGodot();
    }

    /// <summary>How a holder was turned, in its zone.</summary>
    static N.Quaternion TurnOf(SurfaceZone zone, ZoneLedger.Placing kept)
    {
        var turn = new N.Quaternion(kept.Turn[0], kept.Turn[1], kept.Turn[2], kept.Turn[3]);
        return zone is OrbitZone o ? N.Quaternion.Normalize(Beside(o, kept).Turn * turn) : turn;
    }

    /// <summary>
    /// Where a holder in a system out among the stars is, to be put back there: a structure's blueprint and turn, a
    /// container's place, a set-down device's place and turn; in an orbit, in its own body's frame (the zone's fixed frame), or for a structure in a moon's reach in the
    /// moon's, which carries it. (A wreck as its plan made it needs none: <see cref="Vessel.AsPlanned"/>.)
    /// </summary>
    /// <param name="text">With a structure's blueprint, its whole text: not where a worker writes that after (<see cref="RecordOf"/>).</param>
    internal static ZoneLedger.Placing PlacingOf(object thing, SurfaceZone zone, bool text = true)
    {
        OrbitZone o = zone as OrbitZone;
        N.Vector3 Here(N.Vector3 p) => o != null ? o.Home.ToGlobe(p) : p; // (only structures are carried by a moon: a bag or a device hangs where it was let go)
        N.Quaternion Turned(N.Quaternion q) => o != null ? N.Quaternion.Normalize(N.Quaternion.Conjugate(o.Home.Turn) * q) : q;
        return thing switch
        {
            Vessel v when v.Lies() is var (by, at, t) => new ZoneLedger.Placing(v.Id, text ? Blueprint.Save(v.Structure) : null, Floats(at), Turn(t), v.AirRecords(), Base: v.IsBase, Landed: v.Controller is { Frozen: true }, Charge: v.Power.ChargeMJ,
                Beside: by is { IsOrbitBody: false } ? by.Body.Anchor.Key : 0, FromPlan: v.FromPlan, Grounded: v.LiesAsItFell, Dressing: v.KeepDressing()),
            Device d when Turned(d.GlobalBasis.GetRotationQuaternion().ToNumerics()) is var t => new ZoneLedger.Placing(d.Id, null, Floats(Here(d.GlobalPosition.ToNumerics())), Turn(t), Item: d.ItemId, Alight: d.Alight),
            Slice.Vehicles.HoverBike b when Turned(GalHack.Physics.MathX.Yaw(b.Yaw)) is var t => new ZoneLedger.Placing(b.Id, null, Floats(Here(b.Position.ToNumerics())), Turn(t), Item: Slice.Vehicles.HoverBike.ItemId, Look: b.Style),
            Lootable l => new ZoneLedger.Placing(l.Id, null, Floats(Here(l.WorldPosition.ToNumerics())), null),
            _ => null,
        };
    }

    static float[] Floats(N.Vector3 p) => new[] { p.X, p.Y, p.Z };
    static float[] Turn(N.Quaternion q) => new[] { q.X, q.Y, q.Z, q.W };
}
