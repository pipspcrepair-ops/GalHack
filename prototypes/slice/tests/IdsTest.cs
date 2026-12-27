using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using LootCache = PoiGenerator.Gen.LootCache;
using Slice.Game;
using Slice.Orbit;
using Slice.Places;
using Slice.Vessels;
using Slice.Worlds;
using Slice.Arms;
using Slice.Surface;
using WeaponDef = GalHack.Arms.WeaponDef;
using Delivery = GalHack.Arms.Delivery;
using Wildlife;
using static GalHack.Testing.Checks;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using Building = GalHack.Structures.Building;

namespace Slice.Tests;

/// <summary>
/// Opaque IDs (T3.1a's third slice), on a fresh world. Places: every place on the world has an ID of its own, the same when asked
/// again, and a second copy of a place's layout at another cell has another, its caches too. Memory: a place's memory and its
/// standing with you are found by its ID once the place is made again (a new object at its cell; the map is keyed by ID, and root-fix
/// task T3.2 keeps the map itself when a world is freed). Structures: one moved and built onto keeps its ID and its cabin's key; a
/// section cut off it is a structure of its own, with a new ID. Discoveries: a deposit, a landing and a wreck on a second world of
/// the system are discoveries of their own. Creatures: a place's creatures put down twice have the same IDs, and those of a copy of
/// its layout at another cell others; one born in play takes a made ID; one the world keeps is still kept, by its ID, once a patch
/// move has made it again. Sleepers: two are two ledger holders, each found by its ID. Shots: a shot names its shooter by ID, and
/// once the shooter is gone the ID answers "not here".
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/IdsTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class IdsTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Quiet(game);
        Places(game);
        Memory(game);
        foreach (int x in Structures(game)) yield return x;
        SecondWorld(game);
        Creatures(game);
        foreach (int x in KeptById(game)) yield return x;
        foreach (int x in TwoSleepers(game)) yield return x;
        Shooter(game);
        game.QueueFree();
        yield return 0;
    }

    /// <summary>Every place's own ID, asked again; and a copy of one place's layout at another cell, with its caches.</summary>
    void Places(Game.Game game)
    {
        WorldKey world = game.Worlds.WorldKeyOf(game.Zone);
        IReadOnlyList<PoiSite> all = game.Zone.Planet.Pois;
        bool again = all.All(p => p.Id == WorldManager.PlaceId(world, new PoiSite { Origin = p.Origin, Family = p.Family, Name = p.Name }));
        int distinct = all.Select(p => p.Id).Distinct().Count();
        var wanted = new Wanted("place with a cache");
        PoiSite site = Shuffled(game).FirstOrDefault(s => s.Instance is { Caches.Count: > 0 });
        if (site == null) { wanted.Lacked($"{World}, {all.Count} places"); return; }
        var cell = new TerrainDigging.Terrain.Int3(site.Origin.X + 64 + Rolled.Next(512), site.Origin.Y, site.Origin.Z - 64 - Rolled.Next(512));
        var copy = new PoiSite { Origin = cell, Family = site.Family, Name = site.Name, Instance = site.Instance };
        copy.Id = WorldManager.PlaceId(world, copy);
        var caches = site.Instance.Caches;
        int differ = caches.Count(c => PoiPlaces.CacheId(world, site.Id, c) != PoiPlaces.CacheId(world, copy.Id, c));
        int own = caches.Select(c => PoiPlaces.CacheId(world, site.Id, c)).Distinct().Count();
        GD.Print($"  {all.Count} places, {distinct} IDs; the {site.Family?.Id} at {site.Origin} is {Seeds.Record(site.Id)}, its copy at {cell} {Seeds.Record(copy.Id)}; {caches.Count} caches, {own} IDs, {differ} differ in the copy");
        Check(again && distinct == all.Count && site.Id != 0 && copy.Id != site.Id && own == caches.Count && differ == caches.Count,
            $"every place has its own ID, the same asked again ({distinct} of {all.Count}{(again ? "" : ", not the same asked again")}), and a copy of the {site.Family?.Id}'s layout at another cell has another, each of its {caches.Count} caches too ({differ} differ, {own} own)");
    }

    /// <summary>A place's memory and standing, then the place made again at its cell: found by its ID.</summary>
    void Memory(Game.Game game)
    {
        WorldKey world = game.Worlds.WorldKeyOf(game.Zone);
        var wanted = new Wanted("place that can be built");
        PoiSite site = Shuffled(game).FirstOrDefault(s => s.Instance != null);
        if (site == null) { wanted.Lacked($"{World}"); return; }
        PlaceMemory memory = game.Zone.Places.MemoryOf(site);
        memory.Entered = true;
        float standing = 7f + Rolled.Next(50);
        game.SleepersFaction.SetStanding(site.Id, standing);
        var again = new PoiSite { Origin = site.Origin, Family = site.Family, Name = site.Name, Instance = site.Instance }; // the place made again from its world's seed
        again.Id = WorldManager.PlaceId(world, again);
        PlaceMemory found = game.Zone.Places.MemoryOf(again);
        float stands = game.SleepersFaction.StandingWith(again.Id);
        Check(found == memory && found.Entered && stands == standing,
            $"the {site.Family?.Id}'s memory and its standing with you ({standing}) are found by its ID once the place is made again: {(found == memory ? "its memory" : "a new memory")}, standing {stands}");
    }

    /// <summary>A structure set down, moved and built onto, then a block taken out of it that cuts a section off.</summary>
    IEnumerable<int> Structures(Game.Game game)
    {
        WorldManager worlds = game.Worlds;
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Spar" };
        for (int x = 0; x < 5; x++) s.Set(new SInt3(x, 0, 0), Building.Make(s, cat.Type("iron-plated")));
        s.DirtyChunks.Clear();
        Vector3 at = Play.FlatSpot(game.Start, 40f, Rolled.Next(6), span: 8f) + Vector3.Up * 0.5f;
        Vessel v = Vessel.SpawnBase(game.Zone, s, at.ToNumerics(), 0f);
        ulong id = v.Id;
        WorldKey cabin = worlds.CabinKeyOf(v);
        for (int i = 0; i < 5; i++) yield return 0;
        v.Body.InParentPosition += new System.Numerics.Vector3(3f, 0f, 2f);
        v.Binding.Teleport();
        string built = game.Builder.Restore(v, new SInt3(0, 1, 0), Building.Make(s, cat.Type("iron-plated")), 1f);
        for (int i = 0; i < 5; i++) yield return 0;
        Check(built == null && v.Id == id && id != 0 && worlds.CabinKeyOf(v) == cabin && worlds.Holders().Count(h => h.Id == Seeds.Record(id)) == 1,
            $"a structure moved and built onto ({s.Count} blocks{(built == null ? "" : $", the block refused: {built}")}) keeps its ID and its cabin's key ({Seeds.Record(id)}, {cabin}; now {Seeds.Record(v.Id)}, {worlds.CabinKeyOf(v)})");
        var before = game.Zone.Vessels.ToHashSet();
        game.Builder.Remove(v, new SInt3(3, 0, 0));
        for (int i = 0; i < 5; i++) yield return 0;
        List<Vessel> cut = game.Zone.Vessels.Where(w => !before.Contains(w) && w.IsWreck).ToList();
        var ids = worlds.Holders().Where(h => h.Type == "structure").Select(h => h.Id).ToList();
        Check(cut.Count == 1 && cut[0].Id != 0 && cut[0].Id != id && v.Id == id && worlds.CabinKeyOf(cut[0]) != cabin && ids.Distinct().Count() == ids.Count,
            $"a section cut off it is a structure of its own with a new ID: {cut.Count} cut off ({string.Join(", ", cut.Select(c => Seeds.Record(c.Id)))}), the rest {Seeds.Record(v.Id)}, {ids.Count} structures on record, {ids.Distinct().Count()} IDs");
    }

    /// <summary>A place's creatures put down twice, then a copy of its layout at another cell's; and one born in play.</summary>
    void Creatures(Game.Game game)
    {
        WorldKey world = game.Worlds.WorldKeyOf(game.Zone);
        PlaceFauna.Deep deep = game.Zone.Places.Fauna;
        List<ulong> Put(PoiSite site)
        {
            var m = new PlaceMemory(site);
            PlaceFauna fauna = PlaceFauna.Plan(m, deep);
            if (fauna == null || fauna.Silent) return null;
            fauna.Populate(m, deep, deep.Seen, world);
            return fauna.Sim?.Creatures.Select(c => c.Born).ToList();
        }
        PoiSite site = null;
        List<ulong> first = null;
        foreach (PoiSite s in Shuffled(game).Where(s => s.Instance != null).Take(16))
            if (Put(s) is { Count: > 0 } ids) { (site, first) = (s, ids); break; }
        var wanted = new Wanted("place with creatures");
        if (site == null) wanted.Lacked($"{World}");
        else
        {
            List<ulong> again = Put(site);
            var cell = new TerrainDigging.Terrain.Int3(site.Origin.X + 64 + Rolled.Next(512), site.Origin.Y, site.Origin.Z + 64 + Rolled.Next(512));
            var copy = new PoiSite { Origin = cell, Family = site.Family, Name = site.Name, Instance = site.Instance };
            copy.Id = WorldManager.PlaceId(world, copy);
            List<ulong> copied = Put(copy) ?? new();
            int shared = copied.Intersect(first).Count();
            GD.Print($"  the {site.Family?.Id}'s {first.Count} creatures: {string.Join(", ", first.Take(3).Select(Seeds.Record))}…; again {again?.Count}; its copy's {copied.Count}, {shared} shared");
            Check(again != null && again.SequenceEqual(first) && first.Distinct().Count() == first.Count && copied.Count > 0 && shared == 0,
                $"a place's {first.Count} creatures put down twice have the same IDs ({(again != null && again.SequenceEqual(first) ? "the same" : "not the same")}), each its own, and the {copied.Count} of a copy of the {site.Family?.Id}'s layout at another cell others ({shared} shared)");
        }
        WildlifePatch patch = game.Zone.Wildlife;
        Species kind = patch.Fauna?.Species.FirstOrDefault(s => !s.Flies && s.Domestic == DomesticKind.None && s.Figure == null);
        if (kind == null) { new Wanted("wild kind").Lacked($"{World}"); return; }
        Creature born = patch.Sim.Spawn(kind, patch.PatchLocal(game.Start + new Vector3(Rolled.Next(20), 0f, Rolled.Next(20))));
        long made = 0;
        for (long n = 1; n <= 1_000_000 && made == 0; n++) if (GalHack.Hash.Made(Seeds.Base(world), n) == born.Born) made = n;
        patch.Sim.Remove(born);
        Check(made > 0, $"a {kind.CommonName} born in play takes its world's made ID {Seeds.Record(born.Born)} ({(made > 0 ? $"its {made}th" : "none of its first million")})");
    }

    /// <summary>Creatures the world keeps put down round the sleeper, who then moves on till a patch move makes some of them again.</summary>
    IEnumerable<int> KeptById(Game.Game game)
    {
        WildlifePatch patch = game.Zone.Wildlife;
        List<Species> wild = patch.Fauna?.Species.Where(s => !s.Flies && s.Domestic == DomesticKind.None && s.Figure == null).ToList() ?? new();
        if (wild.Count == 0) { new Wanted("wild kind").Lacked($"{World}"); yield break; }
        Vector3 from = game.Survivor.WorldFeet, here = patch.PatchLocal(from);
        float r = patch.Sim.Terrain.HalfSize * 0.45f;
        var group = new List<Creature>();
        for (int i = 0; i < 12; i++)
            group.Add(patch.Sim.Spawn(wild[i % wild.Count], here + new Vector3(Mathf.Cos(i * Mathf.Tau / 12f), 0f, Mathf.Sin(i * Mathf.Tau / 12f)) * r));
        patch.Keep(group);
        GD.Print($"  (set-up: 12 of the world's {wild.Count} wild kinds put down {r:F0} m round the sleeper, kept by the world)");
        HashSet<ulong> ids = group.Select(c => c.Born).ToHashSet();
        List<Creature> Again() => patch.Patches.SelectMany(p => p.Sim.Creatures).Where(c => !c.Removed && ids.Contains(c.Born) && !group.Contains(c)).ToList();
        int swaps = 0;
        void Swapped() => swaps++;
        patch.Swapped += Swapped;
        for (int move = 1; move <= 6 && Again().Count == 0; move++)
        {
            Vector3 to = Play.FlatSpot(from, patch.Sim.Terrain.HalfSize * 0.75f * move, Rolled.Next(6));
            game.Survivor.PlaceOutside((to + Vector3.Up * 0.3f).ToNumerics());
            int swapped = swaps;
            for (int i = 0; i < 900 && swaps == swapped; i++)
            {
                yield return 0;
                patch.FinishFollowing();
            }
        }
        patch.Swapped -= Swapped;
        List<Creature> again = Again();
        Check(again.Count > 0 && again.All(patch.Kept),
            $"a creature the world keeps is still kept once a patch move has made it again, by its ID: {again.Count(patch.Kept)} of {again.Count} made again kept ({swaps} swaps)");
    }

    /// <summary>A second sleeper woken, with something in their pack: each sleeper their own ledger holder.</summary>
    IEnumerable<int> TwoSleepers(Game.Game game)
    {
        Slice.Player.Sleeper b = null;
        foreach (int x in Play.Drive.Harness.AddSleeper(game.Worlds.WorldKeyOf(game.Zone), game.Survivor.WorldFeet + new Vector3(4f, 0f, 3f), s => b = s)) yield return x;
        int n = 2 + Rolled.Next(6);
        b.Pack.Add("biomass", n);
        b.Pack.Grid.Reconcile();
        List<Holder> holders = game.Worlds.Holders().Where(h => h.Type == "sleeper").ToList();
        bool Own(Slice.Player.Sleeper s) => holders.Count(h => h.Id == Seeds.Record(s.Id) && h.Items.Equals(s.Pack.Storage.Contents)) == 1;
        Check(holders.Count == 2 && b.Id != game.Local.Id && Own(game.Local) && Own(b),
            $"two sleepers are two ledger holders, each found by its ID with their own pack ({n} biomass in the second's): {holders.Count} sleeper holders ({string.Join(", ", holders.Select(h => h.Id))}), the first's {Own(game.Local)}, the second's {Own(b)}");
    }

    /// <summary>A creature fires a round: the round names it by ID, until it is gone.</summary>
    void Shooter(Game.Game game)
    {
        WildlifePatch patch = game.Zone.Wildlife;
        Species kind = patch.Fauna?.Species.FirstOrDefault(s => !s.Flies && s.Domestic == DomesticKind.None && s.Figure == null);
        if (kind == null) { new Wanted("wild kind").Lacked($"{World}"); return; }
        Creature c = patch.Sim.Spawn(kind, patch.PatchLocal(game.Survivor.WorldFeet + new Vector3(12f + Rolled.Next(10), 0f, 12f)));
        ArmsHost arms = game.Zone.Arms;
        WeaponDef d = arms.Table.All.First(w => w.Delivery == Delivery.Bolt && w.Item != null);
        arms.FireFrom(d, patch.WorldOf(c) + Vector3.Up * 40f, Vector3.Up, 0f, c);
        int slot = System.Array.FindIndex(arms.Pool.Shots, s => s.Live && s.Source == c.Born);
        object named = slot >= 0 ? game.Zone.Whose(arms.Pool.Shots[slot].Source) : null;
        patch.Sim.Remove(c);
        object gone = slot >= 0 ? game.Zone.Whose(arms.Pool.Shots[slot].Source) : "no round";
        Check(slot >= 0 && named == c && gone == null,
            $"a {kind.CommonName}'s round names it by ID ({(slot >= 0 ? Seeds.Record(arms.Pool.Shots[slot].Source) : "no round")}: {(named == c ? "found" : "not found")}), and once it is gone the ID answers not here ({(gone == null ? "not here" : "a stale one")})");
    }

    /// <summary>A deposit, a landing and a wreck on the world and on another body of its system, each found once.</summary>
    void SecondWorld(Game.Game game)
    {
        WorldKey here = game.Worlds.WorldKeyOf(game.Zone);
        StarSystem system = game.Worlds.SystemOf(game.Zone).System;
        var wanted = new Wanted("second body with ground in the system");
        Orbiter other = system.Bodies.Where(b => b.Anchor != here.Anchor && b.Anchor.Has(Layer.Surface)).OrderBy(_ => Rolled.Next()).FirstOrDefault();
        if (other == null) { wanted.Lacked($"{World}"); return; }
        WorldKey there = WorldKey.At(here.Seed, other.Anchor, Layer.Surface);
        Items.Progress progress = game.Local.Progress;
        bool Each(string first, string second) => progress.Discover(first, 1, "test") && progress.Discover(second, 1, "test") && !progress.Discover(first, 1, "test");
        Vector3 at = game.Start + new Vector3(Rolled.Next(300), 0f, Rolled.Next(300));
        bool deposit = Each(Discoveries.Deposit(here, game.Zone, at), Discoveries.Deposit(there, game.Zone, at));
        bool landing = Each(Discoveries.Landing(here), Discoveries.Landing(there));
        var plan = new DerelictPlan { SiteKey = (ulong)Rolled.NextInt64(), Piece = Rolled.Next(4) };
        var charts = new Charts();
        string WreckRound(Anchor body) => Seeds.Record(Derelicts.IdOf(WorldKey.At(here.Seed, body, Layer.Orbit), plan));
        bool Seen(string key) => charts.SeeWreck(system.Root.Key, key, "Wreck", 0f, 0.5f, 0f, "wreck", null);
        bool wreck = Seen(WreckRound(here.Anchor)) && Seen(WreckRound(other.Anchor)) && !Seen(WreckRound(here.Anchor));
        Check(deposit && landing && wreck,
            $"a deposit, a landing and a wreck round {Charts.Tidy(other.Name)} are discoveries of their own, each found once: deposit {deposit}, landing {landing}, wreck {wreck}");
    }
}
