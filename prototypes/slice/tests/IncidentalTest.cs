using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Terrain;
using Godot;
using PlanetSurface.Infra;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Wildlife;
using PInt3 = PoiGenerator.Gen.Int3;
using WNav = Wildlife.NavGrid;
using WTerrain = Wildlife.Terrain;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The places nobody marked: over fresh worlds and a moon (reached by the game's own travel), what lives in the sewers
/// and drains under each world's towns (people first, threats, then a few vermin: counted by role and by kind), that none of it
/// is in a sealed pocket and every cell keeps its budget; that the sections are shaped (no square step left in an arched bore,
/// every slope held by a wall, every face coloured); what lives about the world's ruins and wrecks; and what all of it costs.
/// Each world's own underworld serves its own undergrounds, and its caves take their life from its own roster: on the airless
/// moon its searches run and nothing that breathes is put in them, on a world with life they fill. A stampless moon, built as
/// the game builds it, has its cave mouths in the first chunk columns read. Every street grid a once-inhabited world's towns laid
/// has its underground, on the start worlds, a moon and another star's world (built ahead as the game builds them, fresh rolls of
/// the run's kind till one has a town); a world never inhabited has none. On each world played, a sleeper set down on the surface
/// at its first underground's way in walks down into it; the moon gone to is the first rolled whose underground is reached. An
/// underground is surveyed once a sleeper comes within the spawn distance of it, and not before.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/IncidentalTest.tscn  (-- --seeds N; -- --city: a crowded world alone, its city walked into, IncidentalTest.passes)
/// </summary>
public partial class IncidentalTest : Node
{
    const int WatchdogMinutes = 45;
    const int WorldsPerRun = 3;
    IEnumerator<int> _run;
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    const int TownTries = 6, StarTries = 4;
    int _withTown, _people, _threats, _ambient, _cells, _pockets, _ruinsFilled, _wrecksFilled, _moons, _moonsWithUnder;
    /// <summary>The run's towns and hamlets: planned, their hubs seated, their grids laid (the start town's aside).</summary>
    int _towns, _hubs, _gridded;
    /// <summary>Undergrounds within the spawn distance of a sleeper (a few looks after arriving, or walked into), and over twice it from every one on arriving; how many of each were surveyed.</summary>
    int _nearUnders, _nearSurveyed, _farUnders, _farSurveyed;
    /// <summary>Every laid grid's underground, world by world: what was seen, and what was wrong; the moons and start worlds rolled for one with a town.</summary>
    readonly List<string> _laid = new(), _laidWrong = new(), _moonsRolled = new(), _startsRolled = new();
    readonly Dictionary<string, int> _kinds = new();
    /// <summary>Each world's own underworld serving its own list, and each world's caves by its air: what was seen, and what was wrong.</summary>
    readonly List<string> _own = new(), _notOwn = new(), _airless = new(), _airlessWrong = new(), _living = new(), _livingWrong = new(), _airlessUnder = new(), _airlessUnderWrong = new();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e) { Check(false, $"scenario threw: {e}"); more = false; }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        int random = WorldsPerRun;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--seeds") int.TryParse(args[i + 1], out random);
        // The --city pass: a crowded world of the run's kind alone, played as any world is, its city's underground walked into as a town's is.
        if (args.Contains("--city"))
        {
            Task<WorldChoice> city = Task.Run(() => CityWorld.Of(WorldChoice.Tested, "INCIDENTAL"));
            while (!city.IsCompleted) yield return 0;
            if (city.Result != null) foreach (int x in OneWorld(city.Result, toMoon: false, _ => { })) yield return x;
            yield break;
        }
        List<WorldChoice> worlds = WorldChoice.Tested.Rerolls().Take(random).ToList(); // the run's world and more of its kind
        // What the proofs need, asked of fresh rolls of the run's kind as the game builds them (a start's roll is any world's, and some never
        // settle): the moon gone to, the first whose start system's moon has a town (a start with no moon in its orbit world is no roll for it: its set-up miss if none has); and a start world with a town among those played.
        WorldChoice toMoon = null, town = null;
        foreach (int x in WithTown(WorldChoice.Tested.WithMoon().Take(TownTries), MoonOf, _moonsRolled, w => toMoon = w)) yield return x;
        foreach (int x in WithTown(WorldChoice.Tested.Rerolls().Take(TownTries), StartOf, _startsRolled, w => town = w)) yield return x;
        if (toMoon != null && !worlds.Contains(toMoon)) worlds[^1] = toMoon;
        if (town != null && !worlds.Contains(town)) worlds.Add(town);
        bool startTown = false;
        foreach (WorldChoice w in worlds)
            foreach (int x in OneWorld(w, toMoon: w == toMoon, laid => startTown |= laid)) yield return x;
        if (!startTown) Fail($"SET-UP MISS, no town on a start world in {_startsRolled.Count} fresh rolls ({string.Join("; ", _startsRolled)})");
        foreach (int x in StarWorld()) yield return x;
        Check(_laid.Count > 0 && _laidWrong.Count == 0, $"every laid grid on a once-inhabited world has an underground, its own, in grid order; a world never inhabited has none: {string.Join("; ", _laidWrong.Concat(_laid))}");
        GD.Print($"  (towns and hamlets planned {_towns}, their hubs seated {_hubs}, grids laid {_gridded}: {_hubs - _gridded} seated hubs laid no grid)");
        Check(_nearUnders > 0 && _nearSurveyed == _nearUnders && _farSurveyed == 0,
            $"an underground is surveyed once a sleeper comes within the spawn distance of it, and not before: {_nearSurveyed} of {_nearUnders} within it surveyed, {_farSurveyed} of {_farUnders} over twice it");
        Check(_withTown > 0, $"some world had a town with an underground to look at ({_withTown} of {worlds.Count}: {string.Join("; ", worlds)})");
        Check(_cells > 0 && _people + _threats + _ambient > 0, $"people {_people}, threats {_threats}, vermin {_ambient} in {_cells} cells of the network; {_pockets} sealed pockets left empty");
        GD.Print($"  by kind: {string.Join(", ", _kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}"))}");
        Check(_ruinsFilled + _wrecksFilled > 0, $"ruins picked over {_ruinsFilled}, wrecks picked over {_wrecksFilled} (creatures found within reach of one, over the worlds {string.Join("; ", worlds)})");
        Check(_own.Count > 0 && _notOwn.Count == 0, $"a moon's Underworld is its own and serves its own list, the start world's its own: {_own.Count} moons ({string.Join("; ", _own.Concat(_notOwn))})");
        if (_moonsWithUnder == 0) Fail($"SET-UP MISS, no underground on a moon ({_moons} moons reached, {_moonsRolled.Count} rolled: {string.Join("; ", _moonsRolled)})");
        // One path: an airless world's caves and a living one's take their life from the world's roster alike.
        bool airless = _airless.Count + _airlessWrong.Count > 0, living = _living.Count + _livingWrong.Count > 0;
        Check(_airless.Count > 0 && _airlessWrong.Count == 0 && _living.Count > 0 && _livingWrong.Count == 0, !airless || !living
            ? $"caves take their life from the world's roster: SET-UP MISS, {(airless ? "" : "no airless world reached")}{(airless || living ? "" : ", ")}{(living ? "" : "no world with life reached")}"
            : $"caves take their life from the world's roster: on an airless world the searches run and nothing that breathes is put in them ({string.Join("; ", _airless.Concat(_airlessWrong))}); the same path fills a world with life's ({string.Join("; ", _living.Concat(_livingWrong))})");
        Check(_airlessUnder.Count > 0 && _airlessUnderWrong.Count == 0, _airlessUnder.Count + _airlessUnderWrong.Count == 0
            ? "under an airless world nothing breathes but what its surface keeps: SET-UP MISS, no airless world reached"
            : $"under an airless world nothing breathes but what its surface keeps (people in vacuum dress, sealed bodies, machines): {string.Join("; ", _airlessUnder.Concat(_airlessUnderWrong))}");
        foreach (int x in BareMoon()) yield return x;
    }

    /// <summary>What breathes, by the surface's own rule for a world with no air (Bestiary.FitToWorld, PeopleGenerator's vacuum dress): an animal that is neither sealed nor a machine.</summary>
    static bool Breathes(Species s) => s.Figure == null && !s.Hardened && !s.Mechanical;

    /// <summary>
    /// The rule on a built world: every street grid its towns laid has an underground, its own, in the world's list in grid order;
    /// a world never inhabited has none. What was seen is listed; true if the world laid a grid to judge it by.
    /// </summary>
    bool Laid(PlanetWorld w, string tag)
    {
        List<StreetGrid> grids = w.Infra.Grids;
        RegionPlan plan = w.Infra.RegionPlan;
        bool Townish(PlannedPlace p) => p.Role == "hub" && p.Region >= 0 && plan.Regions[p.Region].Kind is RegionKind.Town or RegionKind.Hamlet;
        int towns = plan?.Regions.Count(r => r.Kind is RegionKind.Town or RegionKind.Hamlet) ?? 0, hubs = plan?.Places.Count(p => Townish(p) && p.Seated != null) ?? 0;
        (_towns, _hubs, _gridded) = (_towns + towns, _hubs + hubs, _gridded + grids.Count);
        string seen = $"{tag}: {(w.Profile.Inhabited ? "" : "never inhabited, ")}{grids.Count} grids laid ({string.Join(", ", grids.Select(g => $"{g.Streets.Count} streets"))}; {towns} towns and hamlets, {hubs} hubs seated), {w.Undergrounds.Count} undergrounds";
        bool ok = w.Profile.Inhabited
            ? grids.Select(g => g.Under).SequenceEqual(w.Undergrounds) && w.Undergrounds.All(u => u?.Built != null) && w.Undergrounds.Distinct().Count() == grids.Count
            : w.Undergrounds.Count == 0 && grids.All(g => g.Under == null);
        (ok ? _laid : _laidWrong).Add(seen);
        GD.Print($"  ({seen})");
        return w.Profile.Inhabited && grids.Count > 0;
    }

    /// <summary>A roll's start system's moon, built ahead as the game builds it.</summary>
    static (string Tag, PlanetWorld World) MoonOf(WorldChoice world)
    {
        var (body, w) = PlacesStackTest.BuiltAhead(world, StartAt.Moon);
        return ($"the moon {body.Spec} of {world}", w);
    }

    /// <summary>A roll's start world, built as the game builds it.</summary>
    static (string Tag, PlanetWorld World) StartOf(WorldChoice world)
    {
        StartPlace place = world.Place();
        return ($"the start world {world}", PlanetWorld.Build(place.Body.Spec, SurfaceZone.PoiCatalog, place.Context(world.Force)));
    }

    /// <summary>
    /// The first of these <paramref name="rolls"/> whose world, built by <paramref name="build"/>, laid a town, the rule
    /// read on each; each roll noted in <paramref name="rolled"/>; none found if none has.
    /// </summary>
    IEnumerable<int> WithTown(IEnumerable<WorldChoice> rolls, Func<WorldChoice, (string Tag, PlanetWorld World)> build, List<string> rolled, Action<WorldChoice> found)
    {
        foreach (WorldChoice world in rolls)
        {
            Task<(string Tag, PlanetWorld World)> built = Task.Run(() => build(world));
            while (!built.IsCompleted) yield return 0;
            if (built.IsFaulted) { rolled.Add($"{world}: {built.Exception?.InnerException?.Message}"); continue; }
            var (tag, w) = built.Result;
            bool town = Laid(w, tag);
            rolled.Add($"{tag}, {w.Undergrounds.Count} undergrounds");
            if (!town) continue;
            found(world);
            yield break;
        }
    }

    /// <summary>Another star's world with a town, built ahead as the game builds it, rolled fresh till one has: the rule on each.</summary>
    IEnumerable<int> StarWorld()
    {
        var lacked = new List<string>();
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(StarTries))
        {
            Task<(PlanetSurface.Skies.Orbiter Body, PlanetWorld World)> built = Task.Run(() => PlacesStackTest.BuiltAhead(world, StartAt.Star));
            while (!built.IsCompleted) yield return 0;
            if (built.IsFaulted) { lacked.Add($"{world}: {built.Exception?.InnerException?.Message}"); continue; }
            var (body, w) = built.Result;
            if (Laid(w, $"another star's world {body.Spec} of {world}")) yield break;
            lacked.Add($"{world}: {body.Spec}, {w.Infra.Grids.Count} grids");
        }
        Fail($"SET-UP MISS, no town on another star's world in {lacked.Count} fresh rolls ({string.Join("; ", lacked)})");
    }

    /// <summary>A world's undergrounds, ruins, wrecks and caves; then, for the one picked, its moon's.</summary>
    IEnumerable<int> OneWorld(WorldChoice pinned, bool toMoon, Action<bool> laid)
    {
        var game = new Game.Game { Interactive = false, World = pinned, SkipIntro = true };
        AddChild(game);
        yield return 0;
        WorldChoice world = game.World;
        GD.Print($"-- {world} --");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ((game.Zone == null || !game.Zone.IsBuilt) && watch.Elapsed.TotalSeconds < 180) yield return 0; // (no world till the start is found, on a worker)
        string tag = $"{world.Name}, seed {world.Seed}";
        if (game.Zone == null || !game.Zone.IsBuilt) { Check(false, $"{tag}: the world never built"); game.QueueFree(); yield return 0; yield break; }
        game.Zone.Wildlife.Frozen = false;
        var drive = new Driver(game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        Vector3 home = game.Survivor.WorldFeet; // where the trip to the moon leaves from, as a sleeper's first does
        laid(Laid(game.Zone.Planet, $"the start world {tag}"));
        int under = 0;
        foreach (int x in Undergrounds(drive, tag, n => under = n)) yield return x;
        if (under > 0) _withTown++;
        else GD.Print($"  (no underground on {tag})");
        foreach (int x in Outdoors(game, tag)) yield return x;
        foreach (int x in CaveLife(game, tag)) yield return x;
        if (toMoon) foreach (int x in Moon(drive, home, tag)) yield return x;
        game.QueueFree();
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>The start world's moon, by the game's own travel: its own underworld, serving its own undergrounds, and its own caves.</summary>
    IEnumerable<int> Moon(Driver drive, Vector3 home, string tag)
    {
        Game.Game game = drive.Game;
        SurfaceZone start = game.Surface;
        game.Survivor.PlaceOutside(new System.Numerics.Vector3(home.X, home.Y + 0.2f, home.Z));
        for (int i = 0; i < 10; i++) yield return 0;
        foreach (int x in drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = game.Zone;
        string at = $"the moon {moon.Spec} of {tag}";
        _moons++;
        (moon != start && moon.Underworld.Zone == moon && moon.Underworld.Undergrounds == moon.Planet.Undergrounds && start.Underworld.Undergrounds == start.Planet.Undergrounds ? _own : _notOwn)
            .Add($"{at}: {(moon == start ? "never reached" : $"its underworld's world {moon.Underworld.Zone.Name}, serving {moon.Underworld.Undergrounds.Count} undergrounds of its {moon.Planet.Undergrounds.Count}, the start world's {start.Underworld.Undergrounds.Count} of its {start.Planet.Undergrounds.Count}")}");
        int under = 0;
        foreach (int x in Undergrounds(drive, at, n => under = n)) yield return x;
        if (under > 0) _moonsWithUnder++;
        foreach (int x in CaveLife(game, at)) yield return x;
    }

    /// <summary>Every underground of the world the sleeper is on, as its underworld serves them: filled, looked at, and walked into at the first's way in.</summary>
    IEnumerable<int> Undergrounds(Driver drive, string tag, Action<int> count)
    {
        Game.Game game = drive.Game;
        IReadOnlyList<UnderTown> list = game.Zone.Underworld.Undergrounds;
        count(list.Count);
        // A few looks on, those near the sleeper just arrived are surveyed and none far from them is.
        for (int i = 0; i < 200; i++) yield return 0;
        Vector3 feet = game.Survivor.WorldFeet;
        float stand = game.Zone.Settings.SpawnDistance;
        foreach (UnderTown u in list)
        {
            PInt3 lo = u.Built.Min, hi = u.Built.Max;
            var mid = new Vector3((lo.X + hi.X + 1) * 0.5f, (lo.Y + hi.Y + 1) * 0.5f, (lo.Z + hi.Z + 1) * 0.5f);
            float gap = game.Zone.Planet.NearestCopy(mid, feet).DistanceTo(feet) - new Vector3(hi.X - lo.X + 1, hi.Y - lo.Y + 1, hi.Z - lo.Z + 1).Length() * 0.5f;
            bool surveyed = game.Zone.Underworld.Surveyed(u.Built);
            if (gap < stand) { _nearUnders++; if (surveyed) _nearSurveyed++; }
            else if (gap > stand * 2) { _farUnders++; if (surveyed) _farSurveyed++; }
        }
        // One not surveyed yet is once the sleeper comes to it: set down on the ground over its middle (a world's towns lie anywhere on it).
        if (list.FirstOrDefault(u => !game.Zone.Underworld.Surveyed(u.Built)) is { } unseen)
        {
            PInt3 lo = unseen.Built.Min, hi = unseen.Built.Max;
            Vector3 over = game.Zone.Planet.NearestCopy(new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f), feet);
            over.Y = game.Zone.Planet.Terrain.Natural(over.X, over.Z) + 0.5f;
            game.Survivor.PlaceOutside(new System.Numerics.Vector3(over.X, over.Y, over.Z));
            for (int i = 0; i < 200; i++) yield return 0;
            _nearUnders++;
            if (game.Zone.Underworld.Surveyed(unseen.Built)) _nearSurveyed++;
        }
        foreach (UnderTown under in list)
        {
            foreach (int x in Sewers(game, under.Built, tag)) yield return x;
            foreach (int x in Looks(under.Built, tag)) yield return x;
        }
        // Walked into by the first way a sleeper can walk down (no ladder under the ground is climbed yet: a manhole's is not a way in).
        if (list.FirstOrDefault(u => WayIn(u.Scheme) != null) is { } walked) foreach (int x in Standing(drive, walked, tag)) yield return x;
        else if (list.Count > 0) GD.Print($"  (no way in on {tag} a sleeper can walk down: manholes only)");
        // A city's too, by its first way down.
        if (game.Zone.Planet.Infra?.City?.Grid?.Under is { } cityUnder && cityUnder != list.FirstOrDefault(u => WayIn(u.Scheme) != null))
            if (WayIn(cityUnder.Scheme) != null) foreach (int x in Standing(drive, cityUnder, $"{tag}, its city")) yield return x;
            else Check(false, $"{tag}, its city: no way in a sleeper can walk down");
    }

    /// <summary>
    /// The world's caves, the sleeper set down in its own chambers nearest them in turn (set-up, <see cref="CaveSeat"/>): its deep fauna
    /// is its roster's; on a world with no air the searches run and nothing that breathes is put in its caves, on one with life a cave
    /// fills. The sleeper is put back where they stood after.
    /// </summary>
    IEnumerable<int> CaveLife(Game.Game game, string tag)
    {
        SurfaceZone w = game.Zone;
        int searched = w.Caves.Searched, found = w.Caves.Found;
        var tried = new List<Vector3>();
        Vector3 back = game.Survivor.WorldFeet;
        double max = game.Suit.Sim.Data.Vitals.Health.Max;
        GD.Print($"  (setup: the sleeper set down in {tag}'s own chambers nearest them in turn, kept alive; {(game.Suit.Dead ? "dead" : "alive")}, {(game.Survivor.Seated != null ? "seated" : "on foot")}, {(game.Survivor.Body.Frame != null ? "aboard" : "on the ground")})");
        foreach (int x in CaveSeat.Into(game, back, tried)) { game.Suit.Vitals.Health = max; yield return x; }
        bool roster = w.Places.Fauna?.Life == w.Wildlife.Life;
        List<Wildlife.Creature> lives = w.Wildlife.Sites.Where(s => s.GetParent() == w.Caves).SelectMany(s => s.Sim.Creatures).Where(c => !c.Removed).ToList();
        int breathing = lives.Count(c => Breathes(c.Species));
        string seen = $"{tag}: {(roster ? "its roster's" : "NOT its roster's")} deep fauna, {w.Caves.Searched - searched} searches from {tried.Count} chambers ({w.Caves.Searched} on the world), {w.Caves.Found - found} caves filled ({w.Caves.Found} on the world), {lives.Count} living in them, {breathing} breathing";
        if (!w.HasAir)
        {
            (roster && w.Caves.Searched > 0 && breathing == 0 ? _airless : _airlessWrong).Add(seen); // (searched now or as the sleeper came by before)
            (breathing == 0 ? _airlessUnder : _airlessUnderWrong).Add($"{tag}: {lives.Count} in its caves, {breathing} breathing");
        }
        else (roster && w.Caves.Found > 0 && lives.Count > 0 ? _living : _livingWrong).Add(seen); // (filled now or as the sleeper came by before)
        GD.Print($"  ({seen})");
        game.Survivor.PlaceOutside(new System.Numerics.Vector3(back.X, back.Y + 0.2f, back.Z));
        for (int i = 0; i < 30; i++) yield return 0;
    }

    /// <summary>
    /// A start system's moon with no stamps (no place, road or ruin on it), built as the game builds it, rolled fresh till one is found:
    /// its cave mouths are in the first chunk columns read round its landing, as a fresh source of its ground has them.
    /// </summary>
    IEnumerable<int> BareMoon()
    {
        var wanted = new Wanted("start system's moon with no stamps", tries: 40);
        foreach (WorldChoice world in WorldChoice.Tested.WithMoon())
        {
            if (!wanted.Again) yield break;
            Task<PlanetWorld> built = Task.Run(() => PlacesStackTest.BuiltAhead(world, StartAt.Moon).World);
            while (!built.IsCompleted) yield return 0;
            PlanetWorld w = built.Result;
            if (w.Source.Stamps.Count > 0) { wanted.Lacked($"{world}: {w.Spec}, {w.Source.Stamps.Count} stamps"); continue; }
            wanted.Have();
            Task<string> read = Task.Run(() => FirstColumns(w));
            while (!read.IsCompleted) yield return 0;
            Check(read.Result == null, $"a stampless moon's cave mouths are in the first chunk columns read, as a fresh source has them: {read.Result ?? "so"} ({world}: {w.Spec})");
        }
    }

    /// <summary>What differs between a world's ground read first round its landing and a fresh source of the same ground (null: nothing), with the mouths on it.</summary>
    static string FirstColumns(PlanetWorld w)
    {
        PlanetTerrainSource source = w.Source, fresh = new(w.Map, source.Stamps);
        const int Reach = 8, S = TerrainDigging.Terrain.ChunkStore.Size; // (the streamer's first reach round the landing)
        int lx = (int)Math.Floor(w.Landing.X / S), lz = (int)Math.Floor(w.Landing.Y / S);
        int differ = 0;
        for (int z = lz - Reach; z <= lz + Reach; z++)
        for (int x = lx - Reach; x <= lx + Reach; x++)
            if (source.MeshRange(x, z) != fresh.MeshRange(x, z)) differ++;
        var mouths = source.CaveMouths(0, 0, source.Width, source.Height).Select(m => (m.X, m.Z)).ToHashSet();
        var freshMouths = fresh.CaveMouths(0, 0, fresh.Width, fresh.Height).Select(m => (m.X, m.Z)).ToHashSet();
        string what = $"{mouths.Count} mouths on it, {freshMouths.Count} on a fresh source, {differ} of the first {(2 * Reach + 1) * (2 * Reach + 1)} columns' depths differ";
        return mouths.Count > 0 && mouths.SetEquals(freshMouths) && differ == 0 ? null : what;
    }

    /// <summary>Every cell of the network filled: roles, kinds, budget, and nothing in a sealed pocket.</summary>
    IEnumerable<int> Sewers(Game.Game game, UnderBuilt built, string tag)
    {
        var deep = game.Zone.Places.Fauna;
        HashSet<PInt3> air = IncidentalFauna.OpenAir(built);
        int pocket = built.Open.Count(c => !air.Contains(c));
        _pockets += pocket;
        var all = new List<IncidentalFauna.Made>();
        bool budget = true;
        foreach (var cell in IncidentalFauna.Cells(built, air).ToList())
        {
            var anchor = new Vector3I(cell.X * IncidentalFauna.Cell + IncidentalFauna.Cell / 2, (built.Min.Y + built.Max.Y) / 2, cell.Z * IncidentalFauna.Cell + IncidentalFauna.Cell / 2);
            var space = IncidentalFauna.Space(built, anchor);
            var terrain = new WTerrain((x, z) => 40f, 40f);
            var sim = new WildSim(deep.Data, terrain, new WNav(terrain.HalfSize, 3f)) { Arms = Arming.Bare };
            List<IncidentalFauna.Made> made;
            lock (deep.Lock) made = IncidentalFauna.Fill(sim, built, air, space, anchor, cell, deep, planet(game).Spec.Seed ^ 0x5E3E, _ => true);
            _cells++;
            budget &= made.Count <= IncidentalFauna.Budget
                && made.Count(m => m.Role == IncidentalFauna.Role.People) <= IncidentalFauna.PeopleMax
                && made.Count(m => m.Role == IncidentalFauna.Role.Threat) <= IncidentalFauna.ThreatMax
                && made.Count(m => m.Role == IncidentalFauna.Role.Ambient) <= IncidentalFauna.AmbientMax;
            all.AddRange(made);
            yield return 0;
        }
        _people += all.Count(m => m.Role == IncidentalFauna.Role.People);
        _threats += all.Count(m => m.Role == IncidentalFauna.Role.Threat);
        _ambient += all.Count(m => m.Role == IncidentalFauna.Role.Ambient);
        foreach (var m in all) _kinds[$"{m.Role}/{m.Net}/{m.Creature.Species.Name}"] = _kinds.GetValueOrDefault($"{m.Role}/{m.Net}/{m.Creature.Species.Name}") + 1;
        Check(budget, $"{tag}: every cell keeps its budget ({IncidentalFauna.Budget}: people {IncidentalFauna.PeopleMax}, threats {IncidentalFauna.ThreatMax}, vermin {IncidentalFauna.AmbientMax})");
        int inPocket = all.Count(m => !air.Contains(m.Cell) || !built.Open.Contains(m.Cell));
        Check(inPocket == 0, $"{tag}: nobody in a sealed pocket or in rock ({all.Count} creatures, {pocket} sealed open cells)");
        // Vermin where the world's roster has any (a world with no air has none: they breathe).
        bool vermin;
        lock (deep.Lock) vermin = deep.Fauna.For(DeepRole.Subsister, PoiTheme.Industrial, 1) != null;
        int ambient = all.Count(m => m.Role == IncidentalFauna.Role.Ambient);
        Check(air.Count > 0 && all.Count > 0 && ambient > 0 == vermin, $"{tag}: something lives in the drains ({air.Count} open cells) ({all.Count} in {_cells} cells so far: {string.Join(", ", all.GroupBy(m => m.Net).Select(g => $"{g.Key} {g.Count()}"))}; {ambient} vermin, {(vermin ? "its roster has some" : "its roster has none")})");
        if (!game.Zone.HasAir)
        {
            int breathing = all.Count(m => Breathes(m.Creature.Species));
            (breathing == 0 ? _airlessUnder : _airlessUnderWrong).Add($"{tag}: {all.Count} in its underworld's cells, {breathing} breathing{(breathing > 0 ? $" (e.g. {all.First(m => Breathes(m.Creature.Species)).Creature.Species.CommonName})" : "")}");
        }
    }

    static PlanetSurface.World.PlanetWorld planet(Game.Game g) => g.Zone.Planet;

    /// <summary>The sections: no square step in an arched bore's roof, every slope held by a wall, every block coloured.</summary>
    IEnumerable<int> Looks(UnderBuilt built, string tag)
    {
        int steps = 0, slopes = 0, loose = 0, bare = 0;
        foreach (UnderRun r in built.Plan.Runs.Where(r => r.Arched))
        {
            var (lx, lz) = (Math.Abs(r.DirZ), Math.Abs(r.DirX));
            for (int i = 0; i < r.Length; i++)
            {
                var (x, z) = r.Column(i);
                foreach (int side in new[] { -1, 1 })
                {
                    PInt3 c = new(x + lx * side * r.HalfWidth, r.Floors[i] + r.Height - 1, z + lz * side * r.HalfWidth);
                    if (built.Open.Contains(c) || !built.Blocks.TryGetValue(c, out Block b)) continue;
                    PInt3 wall = c + new PInt3(lx * side, 0, lz * side);
                    if (b.Type == BlockType.Cube && !built.Open.Contains(wall) && built.Blocks.TryGetValue(wall, out Block back) && back.Type == BlockType.Cube) steps++;
                }
            }
        }
        foreach (var (c, b) in built.Blocks)
        {
            if (b.Type == BlockType.Chamfer)
            {
                slopes++;
                if (!built.Blocks.TryGetValue(c + b.Facing.Vec(), out Block back) || back.Type != BlockType.Cube) loose++;
            }
            if (b.Type != BlockType.Air && b.Color == default) bare++;
        }
        Check(slopes > 0 && steps == 0, $"{tag}: arched bores hold no square step ({steps} left, {slopes} slopes)");
        Check(loose == 0, $"{tag}: every slope is held by a wall behind it ({loose} floating of {slopes})");
        Check(bare == 0, $"{tag}: every block of the network has a colour ({bare} bare)");
        yield return 0;
    }

    /// <summary>
    /// The way in a sleeper walks down: a station's stairs where there are any, else the culvert (none, with only manholes); where to stand
    /// on the surface outside it, and a spot down inside it to walk to.
    /// </summary>
    static (string Way, PInt3 Outside, PInt3 Inside)? WayIn(UnderPlan plan)
    {
        if (plan.Stairs.FirstOrDefault() is { } s)
        {
            PInt3 d = s.Down.Vec();
            int n = s.TopY - s.FootY + 2;
            return ("the station's stairs", new PInt3(s.X - d.X * 2, s.TopY, s.Z - d.Z * 2), new PInt3(s.X + d.X * n, s.FootY, s.Z + d.Z * n));
        }
        if (plan.Outfalls.FirstOrDefault() is { } o)
            return ("the culvert", new PInt3(o.X + o.DirX * (UnderOutfall.Blend - 1), o.Y, o.Z + o.DirZ * (UnderOutfall.Blend - 1)), new PInt3(o.X - o.DirX * 10, o.Y, o.Z - o.DirZ * 10));
        return null;
    }

    /// <summary>
    /// A sleeper set down on the surface at a way in walks down into the network by the harness's own walk (never put inside, no digging);
    /// then the cells near them stand, are drawn and cost little on the main thread.
    /// </summary>
    IEnumerable<int> Standing(Driver drive, UnderTown under, string tag)
    {
        Game.Game game = drive.Game;
        UnderBuilt built = under.Built;
        var (way, outside, inside) = WayIn(under.Scheme).Value;
        var feet = game.Zone.Planet.NearestCopy(new Vector3(outside.X + 0.5f, outside.Y + 0.2f, outside.Z + 0.5f), game.Survivor.WorldFeet);
        game.Survivor.PlaceOutside(new System.Numerics.Vector3(feet.X, feet.Y, feet.Z));
        for (int i = 0; i < 30; i++) yield return 0;
        // (the copy of the way in nearest where the sleeper now stands: the world reads their feet on its own wrap)
        var spot = new Vector3(inside.X + 0.5f, inside.Y, inside.Z + 0.5f);
        Vector3 target = game.Zone.Planet.NearestCopy(spot, game.Survivor.WorldFeet);
        var walk = System.Diagnostics.Stopwatch.StartNew();
        foreach (int x in drive.WalkTo(target, 1.2f, seconds: 60f, dig: false)) yield return x;
        Vector3 at = game.Zone.Planet.NearestCopy(game.Survivor.WorldFeet, spot);
        PInt3 cell = new((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y + 0.3f), (int)MathF.Floor(at.Z));
        bool down = built.Open.Contains(cell) && !built.Daylight.Contains(cell) && drive.Below() > 1.5f;
        // Walked into, it is near them: surveyed.
        _nearUnders++;
        if (game.Zone.Underworld.Surveyed(built)) _nearSurveyed++;
        Check(down, $"{tag}: a sleeper set down on the surface at {way} walked down into the network ({(at - spot).Length():F1} m from the spot inside, {drive.Below():F1} m under the ground, {(built.Open.Contains(cell) ? "in" : "not in")} its tunnels, in {walk.Elapsed.TotalSeconds:F0} s)");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 1800 && game.Zone.Underworld.Standing == 0; i++) yield return 0;
        int made = game.Zone.Underworld.All.Count();
        Check(game.Zone.Underworld.Standing > 0, $"{tag}: a sim stands near the way in ({game.Zone.Underworld.Standing} standing, {made} filled in {watch.Elapsed.TotalSeconds:F1} s)");
        for (int i = 0; i < 300; i++) yield return 0;
        Check(game.Zone.Underworld.WorstMs < 8.0, $"{tag}: the main thread's look over the network took {game.Zone.Underworld.WorstMs:F2} ms at worst ({game.Zone.Underworld.WorstSplit})");
        Check(game.Zone.Underworld.Standing <= 3, $"{tag}: at most three cells stand at once ({game.Zone.Underworld.Standing})");
    }

    /// <summary>A wreck and a ruin, the survivor beside each: the creatures that come to pick it over.</summary>
    IEnumerable<int> Outdoors(Game.Game game, string tag)
    {
        var net = game.Surface.Planet.Infra;
        var patch = game.Zone.Wildlife;
        var sites = new List<(string Kind, double X, double Z, float R)>();
        if (net.Wrecks.Count > 0) { var w = net.Wrecks[0]; var (wx, wz) = w.World(w.Width * 0.5f, w.Length * 0.5f); sites.Add(("wreck", wx, wz, MathF.Sqrt(w.Width * w.Width + w.Length * w.Length) * 0.5f)); }
        var ruin = net.Ruins.FirstOrDefault(r => r.Stamp != null);
        if (ruin != null) { var (rx, rz) = ruin.Center; sites.Add(("ruin", rx, rz, 10f)); }
        foreach (var (kind, x, z, r) in sites)
        {
            var at = game.Surface.Planet.NearestCopy(new Vector3((float)x, 0f, (float)z), game.Survivor.WorldFeet);
            at.Y = game.Surface.Planet.Terrain.Natural(at.X, at.Z) + 0.5f;
            var stand = at + new Vector3(60f, 0f, 0f);
            stand.Y = game.Surface.Planet.Terrain.Natural(stand.X, stand.Z) + 0.5f;
            game.Survivor.PlaceOutside(new System.Numerics.Vector3(stand.X, stand.Y, stand.Z));
            int found = 0;
            for (int i = 0; i < 900 && found == 0; i++)
            {
                yield return 0;
                if (i % 30 != 0) continue;
                Vector3 origin = patch.Origin;
                found = patch.Sim.Creatures.Count(c => !c.Removed && !c.Dead && WildSim.Flat(c.Position + origin - at).Length() < r + 30f);
            }
            if (kind == "wreck") _wrecksFilled += found;
            GD.Print($"  ({tag}: {kind} at {x:F0},{z:F0}: {found} creatures within {r + 30f:F0} m; ruins picked so far {patch.RuinsPicked}, ruin cast {patch.Life.RuinCast.Count}, {patch.AnchorCounts})");
        }
        _ruinsFilled += patch.RuinsPicked;
        yield return 0;
    }
}
