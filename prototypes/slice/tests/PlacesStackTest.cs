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
/// round the sleeper there and a town of its own goes about them, a ruin of its own opens its caches as they come near, and on another
/// star's world (which has life) a cave of its own is found round them and lived in; none of it is the start world's. Fresh systems
/// of the run's kind are rolled until the world gone to has what is tested (a lived-in place and a ruin with caches, and life for
/// another star's world), each system's world rolled ahead on a worker as the game builds it; a system without them is printed and
/// the next rolled, a failure once twelve are spent.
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
        var wanted = new Wanted($"{Called(to)} with a lived-in place and a ruin with caches{(to == StartAt.Star ? ", and life" : "")}", tries: 12);
        foreach (WorldChoice world in World.Rerolls())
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

    /// <summary>A place people live in and go about: a settlement or a civilian place, in use.</summary>
    static bool LivedIn(PoiSite s) => s.State == PoiState.Active && (s.Family.Tags.Contains("settlement") || s.Family.Tags.Contains("civilian"));

    /// <summary>What the world gone to lacks of what is tested (null: nothing), from its build as the game makes it (its body's share of its system, the start's set only on the start's star).</summary>
    static string Lacks(WorldChoice world, StartAt to)
    {
        StartPlace place = world.Place();
        WorldKey key = WorldChoice.KeyOf(to, place, world.Seed);
        bool home = key.Star == place.Star;
        StarSystem system = home ? place.System : StarSystem.Of(place.Galaxy, key.Star, Requirements.None);
        Orbiter body = system.Bodies[key.Body];
        var share = new SystemShare(place.Galaxy, key.Star, system, body, home ? place.Set : Requirements.None);
        PlanetWorld w = PlanetWorld.Build(body.Spec, SurfaceZone.PoiCatalog, new BuildContext { Share = share });
        int lived = w.Pois.Count(LivedIn), cached = w.Infra.Ruins.Count(r => r.Spawn(w.Profile).Caches.Count > 0);
        bool life = to != StartAt.Star || body.Spec.Air.Present;
        return lived > 0 && cached > 0 && life ? null : $"{body.Spec}: {lived} lived-in places, {cached} ruins with caches of {w.Infra.Ruins.Count}{(to == StartAt.Star ? $", {(life ? "life" : "no air for life")}" : "")}";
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
        if (Check(w != start && w.Planet != null, $"the harness reached a world of its own: {where}"))
        {
            foreach (int x in People(drive, w, start, where)) yield return x;
            foreach (int x in Ruin(w, start, where)) yield return x;
            if (to == StartAt.Star) foreach (int x in Cave(w, start, where)) yield return x;
        }
        _game.QueueFree();
        yield return 0;
    }

    float Off(SurfaceZone w, double x, double z)
    {
        Vector3 feet = _game.Survivor.WorldFeet, at = w.Planet.NearestCopy(new Vector3((float)x, 0f, (float)z), feet);
        return new Vector2(at.X - feet.X, at.Z - feet.Z).Length();
    }

    /// <summary>The lived-in place nearest the sleeper, the sleeper put at its way in (set-up): it stands in the world's own stack, and its town's people are out in it.</summary>
    IEnumerable<int> People(Driver drive, SurfaceZone w, SurfaceZone start, string where)
    {
        PoiSite site = w.Planet.Pois.Where(LivedIn).MinBy(s => Off(w, s.Center.X, s.Center.Z));
        if (site == null) { Fail($"{where}: no lived-in place, though its build ahead had one"); yield break; }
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

    /// <summary>The ruin with caches nearest the sleeper, the sleeper put 20 m off it (set-up): its caches are opened into the world's own loot as they come near.</summary>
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
