using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Int3 = PoiGenerator.Gen.Int3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A place seated for a test, set up directly (the place scenes and InsideTest): a fresh world's game whose start wants one of a
/// family (<see cref="PlaceWant"/>, in the state, held by whom and of the temper the test asks), and the sleeper put at a place's
/// way in until it stands round them (<see cref="Arrive"/>). <see cref="Place"/> is null when it never stood; a failed check says so.
/// </summary>
public sealed class PlaceSeat
{
    public Game.Game Game;
    public Driver Drive;
    public PoiSite Site;
    public Place Place;

    /// <summary>
    /// The game on a world whose start wants one of a family (null: none) in a state, held by an occupancy, of a temper (null: as
    /// rolled); for a typed family, of that type; and one each of <paramref name="more"/> families after it, as it is.
    /// </summary>
    public static IEnumerable<int> Up(Node host, PlaceSeat s, WorldChoice world, string family = null, PoiState? state = null, OccupancyRoll occ = null, string type = null, string[] more = null, Mood? mood = null)
    {
        if (family != null)
            world = world with { Places = (more ?? System.Array.Empty<string>()).Prepend(family).Select((f, i) => new PlaceWant(f) { State = state, Occupancy = occ, Mood = mood, Type = i == 0 ? type : null }).ToArray() };
        s.Game = new Game.Game { Interactive = false, World = world, SkipIntro = true };
        host.AddChild(s.Game);
        s.Drive = new Driver(s.Game);
        foreach (int x in s.Drive.UntilPlaying()) yield return x;
        if (s.Game.Zone.Weather?.Bridge is { } weather) weather.Calm = true; // (a world of thin air has none)
    }

    /// <summary>The place of a family its world's set wanted: one no plan set down (the plan's own of that family can stand too).</summary>
    public static PoiSite Wanted(Game.Game game, string family) => game.Zone.Planet.Pois.FirstOrDefault(p => p.Family.Id == family && p.Planned == null);

    /// <summary>The wanted family's place (a failed check if there is none), and the sleeper at its way in.</summary>
    public IEnumerable<int> AtWanted(string family)
    {
        PoiSite site = Wanted(Game, family);
        Check(site != null, $"a {family} stands where the start wanted it");
        if (site == null) yield break;
        foreach (int x in Arrive(site)) yield return x;
    }

    /// <summary>A place's cell where the sleeper stands, on the planet's copy nearest them.</summary>
    Vector3 Local(PoiSite site, Int3 c) => Game.Zone.Planet.NearestCopy(new Vector3(site.Origin.X + c.X + 0.5f, site.Origin.Y + c.Y, site.Origin.Z + c.Z + 0.5f), Game.Survivor.WorldFeet);

    /// <summary>
    /// The sleeper set down at a place's way in (the game holds them there till the ground's collision is built), and it standing
    /// round them and that collision round their feet. Waited for by the clock, two minutes at most, not by frames: a place is
    /// built on a worker, which a loaded machine slows while the fixed-rate frames run on (a city's lots stand one after another).
    /// The wait is the test's, many minutes of the world's time without a window: it costs the sleeper nothing.
    /// </summary>
    public IEnumerable<int> Arrive(PoiSite site)
    {
        Site = site;
        Place = null;
        Vector3 at = Local(site, site.Layout.EntranceCell) + Vector3.Up * 0.2f;
        Game.Survivor.PlaceOutside(at.ToNumerics());
        var vitals = Game.Suit.Vitals;
        bool spared = vitals.Spared;
        vitals.Spared = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 120 && (Game.Zone.Places.PlaceOf(site) is not { Ready: true } || !Game.Zone.Streamer.ReadyAround(at, 1, needCollision: true))) yield return 0;
        vitals.Spared = spared;
        Place place = Game.Zone.Places.PlaceOf(site);
        Check(place is { Ready: true }, $"the {site.Family.Id} stands as a structure round the sleeper at its way in");
        if (place is { Ready: true }) Place = place;
    }

    /// <summary>The sleeper put on a cell of the place standing round them (set-up, as the check begins there), settled on its floor.</summary>
    public IEnumerable<int> Put(Int3 cell)
    {
        Game.Survivor.PlaceOutside((PlaceWalk.Feet(Place, cell) + Vector3.Up * 0.1f).ToNumerics());
        foreach (int x in Drive.Wait(30)) yield return x;
    }

    /// <summary>The families a place of any test may be forced as: each one seated whole (not a typed place's part, not in space, not unbuilt) in some state.</summary>
    public static List<FamilyDef> Seatable() => WorldChoice.Library.Families
        .Where(f => f.Types.Count == 0 && !f.Space && !WorldProfile.Unbuilt(f) && f.StateWeights.Any(w => w > 0f)).OrderBy(f => f.Id, System.StringComparer.Ordinal).ToList();
}
