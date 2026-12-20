using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Persistence;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Orbit;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The zone ledger on its own, no engine in play (ARCHITECTURE.md 4c; T3.3a's proof, at the ledger):
/// <list type="bullet">
/// <item>a crossing's snapshot crashed at every one of its commit's points (saves' fault injector), the save reloaded each time:
/// the crosser is in exactly one zone on disk, the totals intact, whoever rides it still in its cabin;</item>
/// <item>many at once: two crossings moved while another world's snapshot is being written, both landing in the next with every
/// count matching; a crossing that commits while another world parks and frees; a sleeper through a hatch with no wait behind
/// another world's write;</item>
/// <item>the refusals: a move that would lose or duplicate anything is refused inside <see cref="ZoneLedger.Move"/> and the holder
/// never changes; one whose attach fails is put back; a failed restore stays its own unchanged record while the queue commits.</item>
/// </list>
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ZoneTest.tscn
/// </summary>
public partial class ZoneTest : Node
{
    string _root;

    /// <summary>A world's ground and its orbit, of a planet of the system the run's seed makes, another planet's ground, and the Skiff's cabin.</summary>
    static readonly ulong Seed = WorldChoice.Tested.Seed;
    static readonly Anchor Star = Anchor.Root(Seed).Child(AnchorKind.Star, Slot.Star);
    static readonly Anchor Planet = Star.Child(AnchorKind.Planet, Slot.Inner, 1), Neighbour = Star.Child(AnchorKind.Planet, Slot.Outer, 2);
    static readonly WorldKey Surface = WorldKey.At(Seed, Planet, Layer.Surface), Orbit = WorldKey.At(Seed, Planet, Layer.Orbit),
        Other = WorldKey.At(Seed, Neighbour, Layer.Surface), Skiff = WorldKey.CabinOf(1);

    public override void _Ready()
    {
        var clock = Stopwatch.StartNew();
        _root = Path.Combine(OS.GetUserDataDir(), "zone-test");
        GD.Print($"zones: {Surface}, its orbit, and {Other}");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        try
        {
            CrashAtEveryPoint();
            ManyAtOnce();
            ParkAndFree();
            Refused();
            FailedRestore();
            Audit();
        }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        GalHack.Testing.Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>Two sleepers, each a holder by its ID: one in the Skiff's cabin, one at the bunker on the ground.</summary>
    static List<Holder> World(WorldKey shipZone, WorldKey secondSleeper = default) => new()
    {
        new Holder("sleeper", "sleeper", Skiff, "skiff", "Sleeper", Bill.Of(("air-cell", 2), ("hull-plate", 7)), 0, Claim.Sleepers),
        new Holder("sleeper-two", "sleeper", secondSleeper == default ? Surface : secondSleeper, null, "Second sleeper", Bill.Of(("trail-ration", 1)), 0, Claim.Sleepers),
        new Holder("skiff", "structure", shipZone, null, "Skiff", Bill.Of(("iron-bar", 3)), 174, Claim.Sleepers),
        new Holder("bunker", "structure", Surface, null, "Cryo Bunker", Bill.Of(("trail-ration", 4)), 400, Claim.Sleepers),
        new Holder("wreck-one", "structure", Orbit, null, "Derelict", Bill.Of(("circuit-board", 5)), 377, Claim.None),
    };

    /// <summary>Another world's things: a planet's outpost and a container on its ground.</summary>
    static List<Holder> Neighbours(int rations = 6) => new()
    {
        new Holder("outpost", "structure", Other, null, "Outpost", Bill.Of(("iron-bar", 9)), 220, Claim.Sleepers),
        new Holder("crate", "container", Other, null, "Crate", Bill.Of(("trail-ration", rations)), 0, Claim.Sleepers),
    };

    static List<Holder> Both(List<Holder> a, List<Holder> b) => a.Concat(b).ToList();

    static ZoneLedger Open(string folder) => new(folder, fresh: false);

    string Fresh(string name, List<Holder> world = null)
    {
        string folder = Path.Combine(_root, name);
        var ledger = new ZoneLedger(folder);
        ledger.Snapshot(world ?? World(Surface));
        Check(ledger.Drain() && ledger.Commits == 1, $"a fresh ledger commits ({name})");
        return folder;
    }

    LoadResult Load(string folder, string when)
    {
        LoadResult load = new SaveStore(folder, ZoneLedger.Schemas()).Load();
        if (!load.Ok) Check(false, $"the save loads {when}: {string.Join("; ", load.Problems)}");
        return load;
    }

    static WorldKey? OnDisk(string folder, string id) => Open(folder).ZoneOf(id);

    /// <summary>A snapshot held mid-write on its worker until let go (or two seconds pass: nothing here may wait on it).</summary>
    sealed class Hold : IDisposable
    {
        readonly ManualResetEventSlim _writing = new(), _go = new();
        public readonly FaultInjector Faults;
        public Hold() => Faults = new FaultInjector { OnPoint = _ => { _writing.Set(); _go.Wait(2000); } };
        public bool Writing => _writing.Wait(2000);
        public void Go() => _go.Set();
        public void Dispose() => _go.Set();
    }

    // ---- A crash anywhere in a crossing's snapshot --------------------------------------------------------------------

    /// <summary>The trace of one crossing's snapshot: every point a crash could land on.</summary>
    List<string> TraceOf()
    {
        ZoneLedger ledger = Open(Fresh("trace"));
        ledger.Faults = new FaultInjector { Trace = new List<string>() };
        ledger.Move(World(Surface), "skiff", Orbit);
        ledger.Drain();
        return ledger.Faults.Trace.ToList();
    }

    void CrashAtEveryPoint()
    {
        List<string> trace = TraceOf();
        int commitAt = trace.FindIndex(t => t.Contains("committed"));
        Check(trace.Count > 4 && commitAt >= 0, $"a crossing's snapshot has {trace.Count} points a crash can land on, its commit point the rename: {(commitAt >= 0 ? trace[commitAt] : "none")}");
        int rightZone = 0, oneZone = 0, totals = 0, riders = 0, crashes = 0;
        for (int i = 0; i < trace.Count; i++)
        {
            string folder = Fresh($"crash{i}");
            ZoneLedger ledger = Open(folder);
            ledger.Faults = new FaultInjector { CrashAt = i };
            bool moved = ledger.Move(World(Surface), "skiff", Orbit);
            try { ledger.Drain(); }
            catch (SimulatedCrash) { crashes++; }
            if (!moved) Check(false, $"the crossing moved before its crash at '{trace[i]}': {ledger.Trouble}");
            LoadResult load = Load(folder, $"after a crash at '{trace[i]}'");
            if (!load.Ok) continue;
            // Read back from the disk by its fields: its zone's key, and the zone id made from that key alone.
            WorldKey? ship = OnDisk(folder, "skiff");
            if ((ship == Surface || ship == Orbit) && load.Table.Get("skiff").ZoneId == ship?.Record) oneZone++;
            if (ship == (i >= commitAt ? Orbit : Surface)) rightZone++;
            var (items, blocks) = ZoneLedger.Totals(World(Surface));
            AuditCounts counts = AuditCounts.Of(load.Table.All);
            if (counts.Items == items && counts.Blocks == blocks) totals++;
            if (load.Table.Get("sleeper").ZoneId == Skiff.Record) riders++;
        }
        int n = trace.Count;
        Check(crashes == n, $"the crossing's snapshot crashed at each of its points ({crashes} of {n})");
        Check(oneZone == n, $"crashed at each of {n} points, the crosser is in exactly one zone on disk ({oneZone} of {n})");
        Check(rightZone == n, $"the old zone before the commit point, the new one from it on ({rightZone} of {n})");
        Check(totals == n, $"nothing lost or doubled at any of them ({totals} of {n})");
        Check(riders == n, $"its rider stays in its cabin, unwritten ({riders} of {n})");
    }

    // ---- Many at once -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Another world's snapshot held mid-write on the worker; meanwhile a sleeper steps through a hatch and the Skiff climbs to
    /// orbit, two moves. Neither waits on the write; both land together in the next snapshot, every count matching.
    /// </summary>
    void ManyAtOnce()
    {
        string folder = Fresh("many", Both(World(Surface), Neighbours()));
        ZoneLedger ledger = Open(folder);
        using var hold = new Hold();
        ledger.Faults = hold.Faults;
        ledger.Snapshot(Both(World(Surface), Neighbours(rations: 5))); // the other world parks, a ration eaten there
        bool writing = hold.Writing && ledger.Committing;
        ledger.Faults = null;

        // The second sleeper steps through the bunker's hatch into the Skiff's cabin, while the other world's write is held.
        var clock = Stopwatch.StartNew();
        bool stepped = ledger.Move(Both(World(Surface), Neighbours(rations: 5)), "sleeper-two", Skiff);
        double hatchMs = clock.Elapsed.TotalMilliseconds;
        Check(writing && stepped && ledger.Committing && hatchMs < 50,
            $"a sleeper steps through a hatch with no wait while another world's snapshot is being written: {hatchMs:F1} ms, that write still going {ledger.Committing}, the move made {stepped}");
        bool climbed = ledger.Move(Both(World(Surface, Skiff), Neighbours(rations: 5)), "skiff", Orbit);
        Check(stepped && climbed && ledger.ZoneOf("sleeper-two") == Skiff && ledger.ZoneOf("skiff") == Orbit,
            $"two moves made at once while it is written, each at once in memory: the second sleeper in the cabin, the Skiff in orbit ({ledger.Trouble})");
        Check(OnDisk(folder, "skiff") == Surface, "neither is on disk yet: the Skiff still on the ground there");

        hold.Go();
        bool landed = ledger.Drain();
        LoadResult load = Load(folder, "after the moves landed");
        List<Holder> now = Both(World(Orbit, Skiff), Neighbours(rations: 5));
        var (items, blocks) = ZoneLedger.Totals(now);
        AuditCounts counts = load.Ok ? AuditCounts.Of(load.Table.All) : default;
        Check(landed && ledger.Commits == 2 && load.Ok && OnDisk(folder, "skiff") == Orbit && OnDisk(folder, "sleeper-two") == Skiff
              && counts.Items == items && counts.Blocks == blocks && ledger.Recorded == (items, blocks) && ledger.Audit(now, (items, blocks)).Count == 0,
            $"both moves land in the one snapshot after it, every count matching: {ledger.Commits} snapshots, {counts.Items} items and {counts.Blocks} blocks on disk of {items} and {blocks}");
    }

    /// <summary>The Skiff climbs, and its snapshot is written while the other world parks and then is freed: nothing of either is lost.</summary>
    void ParkAndFree()
    {
        string folder = Fresh("park", Both(World(Surface), Neighbours()));
        ZoneLedger ledger = Open(folder);
        using var hold = new Hold();
        ledger.Faults = hold.Faults;
        bool climbed = ledger.Move(Both(World(Surface), Neighbours()), "skiff", Orbit);
        bool writing = hold.Writing;
        ledger.Faults = null;
        ledger.Snapshot(Both(World(Orbit), Neighbours(rations: 4))); // the other world parks, two rations eaten there, while the climb is written
        ledger.Snapshot(World(Orbit));                                 // and is freed: its things are in play no more
        hold.Go();
        bool landed = ledger.Drain();
        LoadResult load = Load(folder, "after the park and the free");
        List<Holder> all = Both(World(Orbit), Neighbours(rations: 4));
        var (items, blocks) = ZoneLedger.Totals(all);
        AuditCounts counts = load.Ok ? AuditCounts.Of(load.Table.All) : default;
        Check(climbed && writing && landed && load.Ok && OnDisk(folder, "skiff") == Orbit && OnDisk(folder, "outpost") == Other && OnDisk(folder, "crate") == Other
              && counts.Items == items && counts.Blocks == blocks && ledger.UnheldTotals(World(Orbit)) == ZoneLedger.Totals(Neighbours(rations: 4)),
            $"a crossing commits while another world parks and frees: the Skiff in orbit, the freed world's outpost and crate kept as they parked, {counts.Items} items and {counts.Blocks} blocks on disk of {items} and {blocks}");
    }

    // ---- Refused ------------------------------------------------------------------------------------------------------

    void Refused()
    {
        string folder = Fresh("refused");
        ZoneLedger ledger = Open(folder);
        int detached = 0, attached = 0, putBack = 0;
        Holder skiff = World(Surface).Single(h => h.Id == "skiff");

        bool lost = ledger.Move(World(Surface), "skiff", Orbit, () => detached++, () => attached++, () => putBack++,
            arriving: skiff with { Items = Bill.Of(("iron-bar", 2)) });
        Check(!lost && detached == 0 && attached == 0 && ledger.ZoneOf("skiff") == Surface && ledger.Trouble?.Contains("lost or doubled") == true,
            $"a forced loss is refused inside Move, before anything changes: the Skiff's holder never changes ({ledger.Trouble})");

        List<Holder> twice = World(Surface);
        twice.Add(skiff);
        bool doubled = ledger.Move(twice, "skiff", Orbit, () => detached++, () => attached++);
        Check(!doubled && detached == 0 && ledger.ZoneOf("skiff") == Surface, $"and one that would duplicate: the same Skiff held twice ({ledger.Trouble})");

        bool nowhere = ledger.Move(World(Surface).Where(h => h.Id != "skiff").ToList(), "skiff", Orbit, () => detached++);
        Check(!nowhere && detached == 0 && ledger.ZoneOf("skiff") == Surface, $"and one of a thing held by nothing in play ({ledger.Trouble})");

        bool failed = ledger.Move(World(Surface), "skiff", Orbit, () => detached++, () => throw new InvalidOperationException("planted: no room at the seam"), () => putBack++);
        Check(!failed && detached == 1 && putBack == 1 && ledger.ZoneOf("skiff") == Surface,
            $"an attach that fails puts the thing back where it was, its record unchanged ({ledger.Trouble})");

        bool clean = ledger.Move(World(Surface), "skiff", Orbit, () => detached++, () => attached++);
        ledger.Drain();
        Check(clean && attached == 1 && OnDisk(folder, "skiff") == Orbit, "and a clean move after them goes through, to the disk");
    }

    /// <summary>
    /// A structure whose restore fails in a world in play (Spaceflight.Fold): no holder has it, though its zone is in play. Its record
    /// stays as it was, counted, and every snapshot after it still commits.
    /// </summary>
    void FailedRestore()
    {
        string folder = Fresh("restore");
        string before = Load(folder, "before the restore").Table.Get("wreck-one").Payload;
        ZoneLedger ledger = Open(folder);
        // Its zone, the orbit, is in play, the Skiff and the ground's things with it; a ration is eaten in the bunker.
        List<Holder> withoutWreck = World(Surface).Where(h => h.Id != "wreck-one")
            .Select(h => h.Id == "bunker" ? h with { Items = Bill.Of(("trail-ration", 3)) } : h).ToList();
        ledger.Snapshot(withoutWreck);
        bool first = ledger.Drain();
        bool moved = ledger.Move(withoutWreck, "skiff", Orbit);
        bool second = ledger.Drain();
        LoadResult load = Load(folder, "after the failed restore");
        var (items, blocks) = ZoneLedger.Totals(World(Orbit));
        items--; // the ration
        AuditCounts counts = load.Ok ? AuditCounts.Of(load.Table.All) : default;
        Check(first && moved && second && ledger.Commits == 2 && load.Ok && load.Table.TryGet("wreck-one", out SaveRecord kept) && kept.Payload == before
              && counts.Items == items && counts.Blocks == blocks,
            $"a forced failed restore stays its own unchanged record in the snapshot while the queue keeps committing: {ledger.Commits} snapshots after it, {counts.Items} items of {items} on disk");
    }

    void Audit()
    {
        var ledger = new ZoneLedger(Path.Combine(_root, "audit"));
        List<Holder> world = World(Surface);
        ledger.Snapshot(world);
        ledger.Drain();
        var totals = ZoneLedger.Totals(world);
        Check(ledger.Audit(world, totals).Count == 0, "the audit passes a clean move");
        List<Holder> lost = World(Surface);
        lost[2] = lost[2] with { Items = Bill.Of(("iron-bar", 2)) };
        Check(ledger.Audit(lost, totals).Any(p => p.Contains("items")), "it catches an item lost");
        List<Holder> doubled = World(Surface);
        doubled[4] = doubled[4] with { Blocks = 378 };
        Check(ledger.Audit(doubled, totals).Any(p => p.Contains("blocks")), "and a block from nowhere");
        List<Holder> wrong = World(Orbit);
        Check(ledger.Audit(wrong, totals).Any(p => p.Contains("record says")), "and something in a zone its record doesn't say");
    }
}
