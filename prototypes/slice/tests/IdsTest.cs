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
/// the system are discoveries of their own.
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
        v.Body.Position += new System.Numerics.Vector3(3f, 0f, 2f);
        v.Binding.Teleport();
        string built = game.Builder.Restore(v, new SInt3(0, 1, 0), Building.Make(s, cat.Type("iron-plated")), 1f);
        for (int i = 0; i < 5; i++) yield return 0;
        Check(built == null && v.Id == id && id != 0 && worlds.CabinKeyOf(v) == cabin && worlds.Holders().Count(h => h.Id == Seeds.Record(id)) == 1,
            $"a structure moved and built onto ({s.Count} blocks{(built == null ? "" : $", the block refused: {built}")}) keeps its ID and its cabin's key ({Seeds.Record(id)}, {cabin}; now {Seeds.Record(v.Id)}, {worlds.CabinKeyOf(v)})");
        var before = game.Zone.Vessels.ToHashSet();
        game.Builder.Remove(v, new SInt3(3, 0, 0));
        for (int i = 0; i < 5; i++) yield return 0;
        List<Vessel> cut = game.Zone.Vessels.Where(w => !before.Contains(w)).ToList();
        var ids = worlds.Holders().Where(h => h.Type == "structure").Select(h => h.Id).ToList();
        Check(cut.Count == 1 && cut[0].Id != 0 && cut[0].Id != id && v.Id == id && worlds.CabinKeyOf(cut[0]) != cabin && ids.Distinct().Count() == ids.Count,
            $"a section cut off it is a structure of its own with a new ID: {cut.Count} cut off ({string.Join(", ", cut.Select(c => Seeds.Record(c.Id)))}), the rest {Seeds.Record(v.Id)}, {ids.Count} structures on record, {ids.Distinct().Count()} IDs");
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
