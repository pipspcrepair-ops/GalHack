using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Persistence;
using Slice.Game;

namespace Slice.Orbit;

/// <summary>
/// Something the ledger keeps a record of: a sleeper, a structure, a container on the ground or a device, with its claim (the
/// record's owner: nothing claimed is ever cleaned up). In a zone that is freed when it is left (a star's), where it is too
/// (<see cref="ZoneLedger.Placing"/>), so it can be put back. <paramref name="Items"/> is all it holds; <paramref name="Rest"/>, a
/// structure's, those of them its blocks' own records don't say (its machines' runs), all its record writes beside its blueprint.
/// <paramref name="Build"/>: the blueprint a structure is half built from.
/// </summary>
public readonly record struct Holder(string Id, string Type, WorldKey Zone, string Ship, string Name, Bill Items, int Blocks, Claim Claim, ZoneLedger.Placing Place = null, Bill Rest = null, ZoneLedger.Building Build = null);

/// <summary>
/// Where everything is (ARCHITECTURE.md 4c), kept with saves' persistence core (prototypes/saves, src/Persistence: records, a
/// ledger of item and block totals, shadow-paged commits that land with one atomic rename). One ledger for every crossing, park
/// and free, however many at once:
/// <list type="bullet">
/// <item><b>A move happens at once; saving it is separate.</b> <see cref="Move"/> audits the move for loss or duplication in memory,
/// then detaches the thing, attaches it where it goes (put back if that fails) and marks its record dirty with its new holder. It
/// never waits on the disk.</item>
/// <item><b>One commit queue, for durability only.</b> Dirty records go to the disk as shadow-paged snapshots on one worker, one at a
/// time: whatever is asked for while one is written goes in the next, so a snapshot holds whole moves and a crash leaves a thing on
/// one side or the other, never both and never nowhere. The queue moves on as <see cref="Pump"/> is called (each tick).</item>
/// <item><b>Gone only when destroyed.</b> A record goes only when its holder says it is gone (<see cref="Gone"/>). One no holder in
/// play has (its world parked, freed or loading, or its restore failed) stays as its own unchanged record, counted.</item>
/// </list>
/// </summary>
public sealed class ZoneLedger
{
    /// <summary>
    /// Where a holder in a freed zone was, to be put back with its ID: a structure's blueprint and its turn (x, y, z, w), its place in
    /// its zone's world, and its rooms' air. The ID is kept as a number, field by field like the zone's key: the record's id is only
    /// its string form (<see cref="Seeds.Record"/>), never read back. <paramref name="Base"/>: a structure standing fixed on its ground, <paramref name="Landed"/>
    /// one set down with its engines off, <paramref name="Charge"/> what its bank holds, MJ; <paramref name="Item"/> what a thing set down on its own is, <paramref name="Look"/> which of its looks it wears (null: its first), and <paramref name="Alight"/> the fuel units burning in it.
    /// <paramref name="Beside"/>: the moon whose reach a structure adrift was in, by its anchor's key: its place and turn are in that moon's frame, which carried it; 0 for the orbit's own body.
    /// <paramref name="FromPlan"/>: its world's plan made it (a wreck), <paramref name="Grounded"/> a hulk lying where it came down, <paramref name="Dressing"/> what is left of a wreck's.
    /// </summary>
    public sealed record Placing(ulong Id, string Blueprint, float[] At, float[] Turn, Slice.Vessels.Vessel.AirRecord[] Air = null, bool Base = false, bool Landed = false,
        string Item = null, double Alight = 0, double Charge = 0, ulong Beside = 0, bool FromPlan = false, bool Grounded = false, Slice.Vessels.KeptDressing[] Dressing = null, string Look = null);

    /// <summary>
    /// A blueprint half built, on the craft that grows from it (<see cref="Slice.Construction.HalfBuilt"/>): <paramref name="Stock"/> the game's own blueprint it is built from, by
    /// its file, or <paramref name="Plan"/> a player's whole, as packed blueprint text, neither once its hull has stood whole; <paramref name="Stocked"/> it comes with its cargo; <paramref name="StoodAt"/> where it was last stood as it grew.
    /// </summary>
    public sealed record Building(string Name, int Blocks, string Stock, string Plan, bool Stocked, float[] StoodAt, CargoKept Cargo);

    /// <summary>
    /// A half-built blueprint's cargo: what is still to be made (<paramref name="Left"/>, never held by anyone yet, so no count of items has it), what it had
    /// in all, what is left over from its own runs in each sleeper's bag, by their ID, and what was left out of it.
    /// </summary>
    public sealed record CargoKept(CargoLeft[] Left, int Total, Dictionary<ulong, Dictionary<string, int>> Over, Dictionary<string, int> LeftOut);

    /// <summary>Units of an item still to be made for the hold anchored at a cell (null: any of its containers).</summary>
    public sealed record CargoLeft(int[] At, string Item, int Count);

    public static readonly string[] Types = { "sleeper", "structure", "container", "device" };

    public readonly SaveStore Store;
    public readonly RecordTable Table = new();

    /// <summary>The last snapshot's numbers (records written, milliseconds).</summary>
    public CommitResult LastCommit { get; private set; }

    /// <summary>Why the last move or snapshot was refused, if it was (said loudly as it happened).</summary>
    public string Trouble { get; private set; }

    /// <summary>Snapshots that have landed.</summary>
    public int Commits { get; private set; }

    /// <summary>Crash points for the snapshots (tests): each snapshot's commit is given these.</summary>
    public FaultInjector Faults;

    /// <summary>Opens a fresh ledger in a folder (anything there from an earlier game is cleared).</summary>
    public ZoneLedger(string folder, bool fresh = true)
    {
        if (fresh && Directory.Exists(folder)) Directory.Delete(folder, true);
        Store = new SaveStore(folder, Schemas());
        if (!Store.Exists) Store.Create();
        else Table = Store.Load().Table;
    }

    public static RecordSchemas Schemas()
    {
        var s = new RecordSchemas();
        foreach (string type in Types) s.Register(type, 1, Count);
        s.Register("structure", StructureVersion, Count).Migration("structure", 1, OnceOnly);
        s.Register("castaway", 1, Count); // the old name of "sleeper", still read from saves written before the rename
        return s;
    }

    /// <summary>A structure's record lists beside its blueprint only what the blueprint's blocks don't hold (from 2; before it, all it held, its lockers' written twice).</summary>
    const int StructureVersion = 2;

    /// <summary>A structure's record from before its containers held their own: what its blueprint's blocks say they hold is taken out of the list, and the rest is laid in its containers as it is put back.</summary>
    static JsonObject OnceOnly(JsonObject payload)
    {
        Payload p = payload.Deserialize<Payload>(Json);
        if (p.Place?.Blueprint != null) p.List(p.Listed().Without(HeldBy(p.Place.Blueprint)));
        return JsonSerializer.SerializeToNode(p, Json).AsObject();
    }

    /// <summary>What a blueprint's blocks say they hold, all together.</summary>
    internal static Bill HeldBy(string blueprint) =>
        GalHack.Structures.Blueprint.Parse(blueprint).Blocks.Where(b => b.Held != null).Aggregate(new Bill(), (sum, b) => sum.Add(new Bill(b.Held)));

    sealed class Payload
    {
        public string Name { get; set; }
        /// <summary>Its zone's key, field by field: the record's zone id is only this key's <see cref="WorldKey.Record"/>.</summary>
        public WorldKey Zone { get; set; }
        public Dictionary<string, int> Items { get; set; } = new();
        /// <summary>The ages of its items that have spent any of their shelf life (F36), by id; null for none, as in records made before ages.</summary>
        public Dictionary<string, double> Spent { get; set; }
        public int Blocks { get; set; }
        public Placing Place { get; set; }
        public Building Build { get; set; }
        /// <summary>Gone for good, a thing its world's plan makes: remembered, so the plan makes no other (<see cref="Gone"/>).</summary>
        public bool Destroyed { get; set; }

        /// <summary>Its items, with their ages.</summary>
        public Bill Listed()
        {
            var bill = new Bill();
            foreach (var (id, n) in Items) bill.Add(id, n, Spent?.GetValueOrDefault(id) ?? 0);
            return bill;
        }

        public void List(Bill items)
        {
            (Items, Spent) = (new(), null);
            foreach (var (id, n) in items)
            {
                if (n <= 0) continue;
                Items[id] = n;
                if (items.SpentOf(id) is > 0 and double spent) (Spent ??= new())[id] = spent;
            }
        }
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    static (int Items, int Blocks) Count(string payload)
    {
        Payload p = JsonSerializer.Deserialize<Payload>(payload, Json);
        return (p.Items.Values.Sum() + (p.Place?.Blueprint is { } blueprint ? HeldBy(blueprint).Total : 0), p.Blocks);
    }

    static Payload Read(SaveRecord r) => JsonSerializer.Deserialize<Payload>(r.Payload, Json);

    /// <summary>A record's zone, read from its fields.</summary>
    static WorldKey ZoneOf(SaveRecord r) => Read(r).Zone;

    /// <summary>A record moved to another zone, not aboard anything: its key and the zone id made from it, together.</summary>
    static SaveRecord Placed(SaveRecord r, WorldKey zone)
    {
        Payload p = Read(r);
        p.Zone = zone;
        return r with { ZoneId = zone.Record, ShipId = null, Payload = JsonSerializer.Serialize(p, Json) };
    }

    /// <summary>
    /// What a holder's payload was last written from: its blueprint, and all the rest of it. The same again, and the payload is the one written
    /// then: a big wreck's is some megabytes, and nothing on most of what lies about a system changes between two jumps.
    /// </summary>
    readonly Dictionary<string, (string Beside, string Blueprint, string Payload)> _written = new(StringComparer.Ordinal);

    string Written(string id, Payload p)
    {
        if (p.Place?.Blueprint is not string blueprint) return JsonSerializer.Serialize(p, Json);
        Placing place = p.Place;
        p.Place = place with { Blueprint = null };
        string rest = JsonSerializer.Serialize(p, Json);
        p.Place = place;
        if (_written.TryGetValue(id, out var last) && last.Beside == rest && last.Blueprint == blueprint) return last.Payload;
        string payload = JsonSerializer.Serialize(p, Json);
        _written[id] = (rest, blueprint, payload);
        return payload;
    }

    SaveRecord Make(Holder h) => Made(h, p => Written(h.Id, p));

    static SaveRecord Made(Holder h, Func<Payload, string> written)
    {
        var p = new Payload { Name = h.Name, Zone = h.Zone, Blocks = h.Blocks, Place = h.Place, Build = h.Build };
        p.List(h.Place?.Blueprint != null && h.Rest != null ? h.Rest : h.Items); // (nothing twice: its blueprint says what its blocks hold)
        return new SaveRecord
        {
            Id = h.Id, Type = h.Type, Version = h.Type == "structure" ? StructureVersion : 1, ZoneId = h.Zone.Record, ShipId = h.Ship, Owner = h.Claim.Key,
            Items = h.Items.Total, Blocks = h.Blocks, Payload = written(p),
        };
    }

    // ---- Records up to date -------------------------------------------------------------------------------------------

    /// <summary>
    /// Brings every record of a holder in play up to date: what play has changed since (things dug, made, eaten, salvaged) is
    /// declared, so the ledger's totals are the game's. A record no holder in play has is left exactly as it is, and still counted
    /// (ARCHITECTURE.md 4c: a holder that is merely missing is never gone). A second holder under one ID is said, and not counted.
    /// </summary>
    void Refresh(IEnumerable<Holder> holders)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int items = 0, blocks = 0;
        foreach (Holder h in holders)
        {
            SaveRecord r = Make(h);
            if (!seen.Add(r.Id))
            {
                Say($"two holders in play under {r.Id} ({h.Name}): the second isn't recorded");
                continue;
            }
            items += r.Items;
            blocks += r.Blocks;
            if (Table.TryGet(r.Id, out SaveRecord old) && old == r) continue;
            Table.Put(r);
        }
        foreach (string id in _written.Keys.Where(id => !seen.Contains(id)).ToList()) _written.Remove(id); // (out of play: its record is the table's alone)
        foreach (SaveRecord r in Table.All)
            if (!seen.Contains(r.Id)) (items, blocks) = (items + r.Items, blocks + r.Blocks);
        var (expectItems, expectBlocks) = Table.ExpectedTotals;
        Table.Declare(items - expectItems, blocks - expectBlocks);
    }

    /// <summary>
    /// A holder is gone for good (ARCHITECTURE.md 4c): a structure's last block gone, a container emptied and taken away, a body
    /// gone (what was left on it in a bag of its own), a device taken down. Its record goes with what it still held, declared.
    /// The only way a record leaves the ledger. One its world's plan makes (<paramref name="planned"/>, a wreck) leaves an empty record
    /// that says so, whether it had one yet or not (it was made since the last were brought up to date): the plan would make it again otherwise.
    /// </summary>
    public void Gone(string id, Holder? planned = null)
    {
        bool known = Table.TryGet(id, out SaveRecord r);
        if (known) Table.Declare(-r.Items, -r.Blocks);
        if (planned is { } h)
        {
            r = known ? r : Make(h); // (one never recorded was never counted: nothing to declare)
            Table.Put(r with { Items = 0, Blocks = 0, ShipId = null, Payload = JsonSerializer.Serialize(new Payload { Name = h.Name, Zone = h.Zone, Destroyed = true }, Json) });
            return;
        }
        if (!known) return;
        Table.Put(r with { Items = 0, Blocks = 0, Payload = JsonSerializer.Serialize(new Payload { Name = "gone" }, Json) });
        Table.Remove(id);
    }

    /// <summary>
    /// The record of one holder that goes out of play alone while its world stays in it (a wreck nobody is near: <see cref="Slice.Places.Hulks"/>), written on any
    /// thread: a big wreck's is some megabytes. <see cref="Keep"/> puts it in.
    /// </summary>
    public static SaveRecord Record(Holder h) => Made(h, p => JsonSerializer.Serialize(p, Json));

    /// <summary>
    /// Such a holder's record in the ledger, what play had changed on it since its last one declared, as <see cref="Refresh"/> declares every holder's. From here on
    /// it waits as it is, like that of any holder no world in play has.
    /// </summary>
    public void Keep(SaveRecord r)
    {
        var (items, blocks) = Table.TryGet(r.Id, out SaveRecord was) ? (was.Items, was.Blocks) : (0, 0);
        Table.Declare(r.Items - items, r.Blocks - blocks);
        Table.Put(r);
        _written.Remove(r.Id);
    }

    /// <summary>A thing's record as it is now, or null: never changed once made, so any thread may read it (<see cref="Reading"/>).</summary>
    public SaveRecord Of(string id) => Table.TryGet(id, out SaveRecord r) ? r : null;

    /// <summary>What a record says (<see cref="Knows"/>), read on any thread.</summary>
    public static (WorldKey Zone, Placing Place, Bill Items, bool Destroyed, Building Build) Reading(SaveRecord r)
    {
        Payload p = Read(r);
        return (p.Zone, p.Place, p.Listed(), p.Destroyed, p.Build);
    }

    /// <summary>Every record brought up to date, and a snapshot asked for (a park, a free, a quit). Nothing waits on the disk.</summary>
    public void Snapshot(IEnumerable<Holder> holders)
    {
        Refresh(holders);
        Want();
    }

    // ---- Moves --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A move (ARCHITECTURE.md 4c), at once and in memory: the record <paramref name="id"/>'s holder becomes <paramref name="to"/>.
    /// <list type="number">
    /// <item>Every record is brought up to date, and the move is audited (<see cref="AuditMove"/>): one that would lose or duplicate
    /// anything is refused here, before anything changes, and said.</item>
    /// <item><paramref name="detach"/> takes the thing out of where it is;</item>
    /// <item><paramref name="attach"/> puts it where it goes; if that fails, <paramref name="putBack"/> puts it back where it was and
    /// the failure is said;</item>
    /// <item>its record takes its new holder, dirty: the commit queue saves it with the next snapshot.</item>
    /// </list>
    /// <paramref name="holders"/>: everything held, as it is before the move. <paramref name="arriving"/>: what the attach will hold
    /// where it goes, when it isn't what leaves (a test's forced loss). False if refused or put back.
    /// </summary>
    public bool Move(IReadOnlyList<Holder> holders, string id, WorldKey to, Action detach = null, Action attach = null, Action putBack = null, Holder? arriving = null)
    {
        Refresh(holders);
        string refused = AuditMove(holders, id, to, arriving);
        if (refused != null)
        {
            Say($"move refused: {refused}");
            return false;
        }
        detach?.Invoke();
        try { attach?.Invoke(); }
        catch (Exception e) when (e is not SimulatedCrash)
        {
            putBack?.Invoke();
            Say($"move of {id} to {to} failed as it arrived, and was put back where it was: {e}");
            return false;
        }
        Table.Put(Placed(Table.Get(id), to));
        Trouble = null;
        Want();
        return true;
    }

    /// <summary>
    /// What a move would lose or duplicate, worked out before anything changes (null: nothing): a record to move that isn't there,
    /// a thing held by nothing in play or by two holders, one already where it goes, or what arrives not what left.
    /// </summary>
    string AuditMove(IReadOnlyList<Holder> holders, string id, WorldKey to, Holder? arriving)
    {
        if (!Table.TryGet(id, out SaveRecord record)) return $"{id} has no record: it would be lost";
        Holder? leaving = null;
        int held = 0;
        foreach (Holder h in holders)
            if (h.Id == id) (leaving, held) = (h, held + 1);
        if (held == 0) return $"{id} is held by nothing in play: its record would go to {to} with nothing there";
        if (held > 1) return $"{id} is held {held} times over: it would be duplicated";
        if (ZoneOf(record) == to) return $"{id} is in {to} already";
        Holder from = leaving.Value, after = arriving ?? from;
        if (after.Id != id) return $"{after.Id} would arrive for {id}";
        if (!after.Items.Equals(from.Items) || after.Blocks != from.Blocks)
            return $"{id} would arrive with {after.Items.Total} items and {after.Blocks} blocks of the {from.Items.Total} and {from.Blocks} it holds: lost or doubled";
        return null;
    }

    // ---- The commit queue ---------------------------------------------------------------------------------------------

    Task<CommitResult> _flight;
    CommitPlan _flying;
    bool _wanted;

    /// <summary>A snapshot is being written now.</summary>
    public bool Committing => _flight != null;

    /// <summary>A snapshot is asked for (one is written now, or the next one waits for it).</summary>
    public bool Busy => _flight != null || _wanted;

    /// <summary>A snapshot of every dirty record is wanted: started now if none is being written, else written next.</summary>
    void Want()
    {
        _wanted = true;
        Pump();
    }

    /// <summary>
    /// The queue moves on (each tick, and as a snapshot is asked for): a snapshot that has landed is done with (its records clean,
    /// unless they changed again since), and the next one wanted starts on the worker. Never waits.
    /// </summary>
    public void Pump()
    {
        if (_flight != null)
        {
            if (!_flight.IsCompleted) return;
            Land();
        }
        if (_wanted) Start();
    }

    void Start()
    {
        _wanted = false;
        CommitPlan plan;
        try { plan = Table.PrepareCommit(); }
        catch (SaveRefusedException e)
        {
            Say($"snapshot: {e.Message}");
            return;
        }
        if (plan.Changed.Count == 0 && plan.Removed.Count == 0) return; // nothing dirty
        FaultInjector faults = Faults;
        _flying = plan;
        _flight = Task.Run(() => Store.Commit(plan, faults));
    }

    void Land()
    {
        Task<CommitResult> t = _flight;
        CommitPlan plan = _flying;
        (_flight, _flying) = (null, null);
        if (t.IsCompletedSuccessfully)
        {
            LastCommit = t.Result;
            Table.CompleteCommit(plan);
            Commits++;
            return;
        }
        Exception e = t.Exception?.InnerException ?? t.Exception;
        if (e is SimulatedCrash crash) throw crash; // a crash is a crash: nothing catches it
        Say($"snapshot: {e?.Message}"); // its records stay dirty: the next snapshot writes them
    }

    /// <summary>Waits until every snapshot asked for has landed (a test's, the game's last as it quits). True if the last landed.</summary>
    public bool Drain()
    {
        while (Busy)
        {
            try { _flight?.Wait(); }
            catch (AggregateException) { } // Land says it
            Pump();
            if (!Busy) break;
        }
        return Trouble == null;
    }

    void Say(string trouble)
    {
        Trouble = trouble;
        Godot.GD.PrintErr($"ledger: {trouble}");
    }

    // ---- Reading it ---------------------------------------------------------------------------------------------------

    /// <summary>The totals the records add up to (items, blocks).</summary>
    public (int Items, int Blocks) Recorded => Table.ExpectedTotals;

    /// <summary>Where the ledger says a record is.</summary>
    public WorldKey? ZoneOf(string id) => Table.TryGet(id, out SaveRecord r) ? ZoneOf(r) : null;

    /// <summary>The totals of what is held (items, blocks).</summary>
    public static (int Items, int Blocks) Totals(IEnumerable<Holder> holders)
    {
        int items = 0, blocks = 0;
        foreach (Holder h in holders)
        {
            items += h.Items.Total;
            blocks += h.Blocks;
        }
        return (items, blocks);
    }

    /// <summary>The totals of what no holder in play has (its world out of play, or its restore failed), by their records.</summary>
    public (int Items, int Blocks) UnheldTotals(IEnumerable<Holder> holders)
    {
        var held = new HashSet<string>(holders.Select(h => h.Id), StringComparer.Ordinal);
        int items = 0, blocks = 0;
        foreach (SaveRecord r in Table.All)
            if (!held.Contains(r.Id)) (items, blocks) = (items + r.Items, blocks + r.Blocks);
        return (items, blocks);
    }

    /// <summary>Every zone the ledger has a record in.</summary>
    public IEnumerable<WorldKey> Zones() => Table.All.Select(ZoneOf).Distinct();

    /// <summary>What the ledger knows of one thing: whether it has a record, the zone it is in, its place if that is kept, what it holds, and whether it is gone for good.</summary>
    public bool Knows(string id, out (WorldKey Zone, Placing Place, Bill Items, bool Destroyed, Building Build) kept)
    {
        kept = default;
        if (!Table.TryGet(id, out SaveRecord r)) return false;
        kept = Reading(r);
        return true;
    }

    /// <summary>What the ledger holds in a zone with its place: each record's id, type, claim, place and the items it lists (a structure's, those its blueprint's blocks don't hold), to be put back there.</summary>
    public IEnumerable<(string Id, string Type, Claim Claim, Placing Place, Bill Items, Building Build)> KeptIn(WorldKey zone)
    {
        foreach (SaveRecord r in Table.InZone(zone.Record))
        {
            Payload p = Read(r);
            if (p.Place == null) continue;
            if (!Claim.TryParse(r.Owner, out Claim claim)) throw new InvalidDataException($"{r.Id}: its owner '{r.Owner}' names no faction");
            yield return (r.Id, r.Type, claim, p.Place, p.Listed(), p.Build);
        }
    }

    /// <summary>
    /// The game's own counts and zones right after a move, against the counts just before it and the records: every difference is
    /// something the move lost, doubled or put in the wrong zone. Empty when all is well. The move itself was audited before it
    /// happened (<see cref="Move"/>); this is its crossing's report. <paramref name="now"/>: the totals now, when they count more
    /// than the holders in play (what waits in the ledger for a zone out of play).
    /// </summary>
    public List<string> Audit(IEnumerable<Holder> holders, (int Items, int Blocks) before, (int Items, int Blocks)? now = null)
    {
        var problems = new List<string>();
        var list = holders.ToList();
        foreach (Holder h in list)
        {
            if (!Table.TryGet(h.Id, out SaveRecord r)) problems.Add($"{h.Id} has no record");
            else if (ZoneOf(r) is var at && at != h.Zone && !(h.Zone.Kind == WorldKind.Cabin && at.Kind == WorldKind.Cabin))
                problems.Add($"{h.Id} is in {h.Zone} but its record says {at}");
        }
        var (items, blocks) = now ?? Totals(list);
        if (items != before.Items) problems.Add($"{items} items where there were {before.Items}");
        if (blocks != before.Blocks) problems.Add($"{blocks} blocks where there were {before.Blocks}");
        return problems;
    }
}
