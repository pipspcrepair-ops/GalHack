using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every world's places stack is its own (root-fix task T2.6, slice 1b): on the start system's moon (the plain pass) and on another
/// star's world (<c>--to=star</c>), reached by the game's own travel (<see cref="Harness.Travel"/>), that world's own places stand
/// round the sleeper there, a town of its own goes about one, and a ruined place of its own stands; on another star's world (an
/// inhabited one with life) a small ruin of its own opens its caches as they come near and a cave of its own is found round them
/// and lived in. None of it is the start world's. A moon has no small ruins (none on 60 moons rolled: they lie by roads)
/// and no life. Fresh systems of the run's kind are rolled until the world gone to has what is tested, each system's world built
/// ahead on a worker as the game builds it; a system without it is printed and the next rolled, a failure once thirty are spent.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlacesStackTest.tscn [-Extra '--to=star']
/// </summary>
public partial class PlacesStackTest : FocusScene
{
    protected override double WatchdogMinutes => 40;

    Game.Game _game;

    protected override IEnumerable<int> Scenario()
    {
        string arg = Arg("to");
        StartAt to = arg == null ? StartAt.Moon : Enum.Parse<StartAt>(arg, true);
        if (to is not (StartAt.Moon or StartAt.Star)) throw new ArgumentException($"--to={arg}: moon or star");
        var wanted = new Wanted($"{Called(to)} with a place people live in and a ruined place{(to == StartAt.Star ? ", a small ruin with caches and life" : "")}", tries: 30);
        foreach (WorldChoice world in to == StartAt.Moon ? World.WithMoon() : World.WithNeighbour())
        {
            if (!wanted.Again) yield break;
            Task<string> rolled = Task.Run(() => Lacks(world, to));
            while (!rolled.IsCompleted) yield return 0;
            if (rolled.Result is { } lack) { wanted.Lacked($"{world}: {lack}"); continue; }
            wanted.Have();
            foreach (int x in Gone(world, to)) yield return x;
        }
    }

    static string Called(StartAt to) => to == StartAt.Moon ? "the start system's moon" : "another star's world";

    /// <summary>A settlement or a civilian place in use: its townsfolk's own.</summary>
    static bool LivedIn(PoiSite s) => s.State == PoiState.Active && (s.Family.Tags.Contains("settlement") || s.Family.Tags.Contains("civilian"));

    /// <summary>
    /// The first place of a world, in one fixed order (those in use by townsfolk, then those someone moved into), with a town in it: people at two
    /// spots or more (<see cref="Town.For"/>'s rule), each looked at built on the calling thread. Null if none.
    /// </summary>
    static PoiSite Peopled(PlanetWorld w) => w.Pois.Where(s => LivedIn(s) || s.Occupancy != null).OrderBy(s => LivedIn(s) ? 0 : 1)
        .FirstOrDefault(s => s.Build().Townsfolk is { People.Count: > 0, Spots.Count: >= 2 });

    /// <summary>A world's first ruined place, or null.</summary>
    static PoiSite Ruined(PlanetWorld w) => w.Pois.FirstOrDefault(s => s.State == PoiState.Ruined);

    /// <summary>The world a word of <c>--start</c> names from a world choice's start, built as the game builds it (its body's share of its system, the start's set only on the start's star).</summary>
    internal static (Orbiter Body, PlanetWorld World) BuiltAhead(WorldChoice world, StartAt to)
    {
        StartPlace place = world.Place();
        WorldKey key = WorldChoice.KeyOf(to, place, world.Seed);
        bool home = key.Anchor.System == place.System.Root.Key;
        int star = home ? place.Star : Harness.StarOf(place.Galaxy, key);
        StarSystem system = home ? place.System : StarSystem.Of(place.Galaxy, star, Requirements.None);
        Orbiter body = system.Bodies.First(b => b.Anchor == key.Anchor);
        SystemShare share = home ? place.Share(body) : new SystemShare(place.Galaxy, star, system, body, Requirements.None, null);
        return (body, PlanetWorld.Build(body.Spec, SurfaceZone.PoiCatalog, new BuildContext { Share = share }));
    }

    /// <summary>What the world gone to lacks of what is tested (null: nothing), from its build as the game makes it (<see cref="BuiltAhead"/>).</summary>
    static string Lacks(WorldChoice world, StartAt to)
    {
        var (body, w) = BuiltAhead(world, to);
        PoiSite peopled = Peopled(w), ruined = Ruined(w);
        if (to == StartAt.Moon) return peopled != null && ruined != null ? null : $"{body.Spec}: {(peopled == null ? "nobody lives in any of its places" : "people")}, {(ruined == null ? "no ruined place" : "a ruined place")}";
        int cached = w.Infra.Ruins.Count(r => r.Spawn(w.Profile).Caches.Count > 0);
        bool life = body.Spec.Air.Present;
        return peopled != null && ruined != null && cached > 0 && life ? null
            : $"{body.Spec}: {(peopled == null ? "nobody lives in any of its places" : "people")}, {(ruined == null ? "no ruined place" : "a ruined place")}, {cached} small ruins with caches of {w.Infra.Ruins.Count}, {(life ? "life" : "no air for life")}";
    }

    IEnumerable<int> Gone(WorldChoice world, StartAt to)
    {
        GD.Print($"-- {world}, then to {Called(to)} --");
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        foreach (int x in drive.Harness.Travel(to)) yield return x;
        SurfaceZone w = _game.Zone, start = _game.Surface;
        string where = $"{Called(to)} ({w.Name}, {w.Spec}, seed {w.Spec.Seed})";
        Check(w != start && w.Planet != null, $"the harness reached a world of its own: {where}");
        foreach (int x in People(drive, w, start, where)) yield return x;
        foreach (int x in Ruined(drive, w, start, where)) yield return x;
        if (to == StartAt.Star)
        {
            foreach (int x in Ruin(w, start, where)) yield return x;
            foreach (int x in Cave(w, start, where)) yield return x;
        }
        _game.QueueFree();
        yield return 0;
    }

    float Off(SurfaceZone w, double x, double z)
    {
        Vector3 feet = _game.Survivor.WorldFeet, at = w.Planet.NearestCopy(new Vector3((float)x, 0f, (float)z), feet);
        return new Vector2(at.X - feet.X, at.Z - feet.Z).Length();
    }

    /// <summary>The world's first place people live in (<see cref="Peopled"/>), the sleeper put at its way in (set-up): it stands in the world's own stack, and its town's people are out in it.</summary>
    IEnumerable<int> People(Driver drive, SurfaceZone w, SurfaceZone start, string where)
    {
        Task<PoiSite> find = Task.Run(() => Peopled(w.Planet));
        while (!find.IsCompleted) yield return 0;
        PoiSite site = find.Result;
        if (site == null) { Fail($"{where}: nobody lives in any of its places, though its build ahead had some"); yield break; }
        GD.Print($"  (setup: the sleeper put at the way in of the {site.Family.Id} {Off(w, site.Center.X, site.Center.Z):F0} m off)");
        var seat = new PlaceSeat { Game = _game, Drive = drive };
        foreach (int x in seat.Arrive(site)) yield return x;
        if (seat.Place != null)
        {
            seat.Place.Memory.Mood = Mood.Peaceful;
            GD.Print("  (setup: the place made peaceful, so nobody there fires on the sleeper)");
        }
        Town town = null;
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 60 && (town = w.Places.Met.FirstOrDefault(t => t.Memory.Site == site)) == null;) yield return 0;
        int out_ = town?.People.Count(p => !p.Dead && !p.Gone) ?? 0;
        Check(seat.Place != null && w.IsAncestorOf(seat.Place) && start.Places.PlaceOf(site) == null && town != null && out_ > 0 && !start.Places.Met.Contains(town),
            $"{where}: its {site.Family.Id} stands in its own places stack ({(seat.Place == null ? "it never stood" : w.IsAncestorOf(seat.Place) ? "under it" : "under another world")}) and a town of its own goes about it: {out_} people, {w.Places.Met.Count} towns met on it, {start.Places.Met.Count} on the start world");
    }

    /// <summary>The world's first ruined place, the sleeper put at its way in (set-up): it stands in the world's own stack, never the start world's.</summary>
    IEnumerable<int> Ruined(Driver drive, SurfaceZone w, SurfaceZone start, string where)
    {
        PoiSite site = Ruined(w.Planet);
        if (site == null) { Fail($"{where}: no ruined place, though its build ahead had one"); yield break; }
        GD.Print($"  (setup: the sleeper put at the way in of the ruined {site.Family.Id} {Off(w, site.Center.X, site.Center.Z):F0} m off)");
        var seat = new PlaceSeat { Game = _game, Drive = drive };
        foreach (int x in seat.Arrive(site)) yield return x;
        Check(seat.Place != null && w.IsAncestorOf(seat.Place) && w.Places.PlaceOf(site) == seat.Place && start.Places.PlaceOf(site) == null,
            $"{where}: its ruined {site.Family.Id} stands in its own places stack ({(seat.Place == null ? "it never stood" : w.IsAncestorOf(seat.Place) ? "under it" : "under another world")}), {w.Places.Standing.Count} standing on it, {start.Places.Standing.Count} on the start world");
    }

    /// <summary>The small ruin with caches nearest the sleeper, the sleeper put 20 m off it (set-up): its caches are opened into the world's own loot as they come near.</summary>
    IEnumerable<int> Ruin(SurfaceZone w, SurfaceZone start, string where)
    {
        WorldProfile profile = w.Planet.Profile;
        List<FlavourRuin> near = w.Planet.Infra.Ruins.OrderBy(r => Off(w, r.Center.X, r.Center.Z)).ToList();
        Task<FlavourRuin> pick = Task.Run(() => near.FirstOrDefault(r => r.Spawn(profile).Caches.Count > 0));
        while (!pick.IsCompleted) yield return 0;
        FlavourRuin ruin = pick.Result;
        int made = w.RuinLoot.Made, startMade = start.RuinLoot.Made, caches = w.Loot.All.Count(l => l.Kind == LootKind.Cache);
        GD.Print($"  (setup: the sleeper put 20 m from the ruined {ruin?.Family.Id}, {(ruin == null ? 0 : Off(w, ruin.Center.X, ruin.Center.Z)):F0} m off)");
        if (ruin != null)
        {
            _game.Survivor.PlaceOutside((w.Grounds.NaturalAt((float)ruin.Center.X + 20f, (float)ruin.Center.Z) + Vector3.Up * 0.5f).ToNumerics());
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 60 && w.RuinLoot.Made == made;) yield return 0;
        }
        int opened = w.Loot.All.Count(l => l.Kind == LootKind.Cache) - caches;
        Check(ruin != null && w.RuinLoot.Made > made && opened > 0 && start.RuinLoot.Made == startMade,
            $"{where}: a ruin of its own ({ruin?.Family.Id ?? "none with caches"}) opens its caches as the sleeper comes near: {w.RuinLoot.Made - made} made, {opened} in its own loot, {start.RuinLoot.Made - startMade} on the start world");
    }

    /// <summary>The world's own chambers nearest the sleeper tried in turn (set-up, <see cref="CaveSeat"/>): a cave of its own is found round them and lived in.</summary>
    IEnumerable<int> Cave(SurfaceZone w, SurfaceZone start, string where)
    {
        int found = start.Caves.Found;
        var tried = new List<Vector3>();
        foreach (int x in CaveSeat.Into(_game, _game.Survivor.WorldFeet, tried)) yield return x;
        Check(w.Caves.Found > 0 && CaveSeat.Living(_game) > 0 && start.Caves.Found == found,
            $"{where}: set down in a chamber of its own ({tried.Count} tried), its own caves find it round the sleeper and something lives in it: {CaveSeat.Living(_game)} creatures, {w.Caves.Found} caves found on it, {start.Caves.Found - found} on the start world");
    }
}
