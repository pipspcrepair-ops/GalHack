using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Int3 = PoiGenerator.Gen.Int3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A place seated for a test, set up directly (the place scenes and InsideTest): a fresh world's game with one of a family seated
/// near the start (PoiSiting's forced family, in the state and held by whom the test asks), and the sleeper put at a place's way
/// in until it stands round them (<see cref="Arrive"/>). <see cref="Place"/> is null when it never stood; a failed check says so.
/// </summary>
public sealed class PlaceSeat
{
    public Game.Game Game;
    public Driver Drive;
    public PoiSite Site;
    public Place Place;

    /// <summary>The game on a world, with one of a family (null: none forced) seated near the start in a state, held by an occupancy (null: as rolled); for a typed family, of that type.</summary>
    public static IEnumerable<int> Up(Node host, PlaceSeat s, WorldChoice world, string family = null, PoiState? state = null, OccupancyRoll occ = null, string type = null)
    {
        (PoiSiting.ForceFamily, PoiSiting.ForceState, PoiSiting.ForceOccupancy, PoiSiting.ForceType) = (family, state, occ, type);
        try
        {
            s.Game = new Game.Game { Interactive = false, World = world, SkipIntro = true };
            host.AddChild(s.Game);
            s.Drive = new Driver(s.Game);
            foreach (int x in s.Drive.UntilPlaying()) yield return x;
        }
        finally { (PoiSiting.ForceFamily, PoiSiting.ForceState, PoiSiting.ForceOccupancy, PoiSiting.ForceType) = (null, null, null, null); }
        if (s.Game.Zone.Weather?.Bridge is { } weather) weather.Calm = true; // (a world of thin air has none)
    }

    /// <summary>The forced family's place, seated near the start (a failed check if it couldn't be), and the sleeper at its way in.</summary>
    public IEnumerable<int> AtForced(string family)
    {
        PoiSite site = Game.Zone.Planet.Pois.FirstOrDefault(p => p.Family.Id == family);
        Check(site != null, $"a {family} is seated near the start");
        if (site == null) yield break;
        foreach (int x in Arrive(site)) yield return x;
    }

    /// <summary>A place's cell where the sleeper stands, on the planet's copy nearest them.</summary>
    Vector3 Local(PoiSite site, Int3 c) => Game.Zone.Planet.NearestCopy(new Vector3(site.Origin.X + c.X + 0.5f, site.Origin.Y + c.Y, site.Origin.Z + c.Z + 0.5f), Game.Survivor.WorldFeet);

    /// <summary>
    /// The sleeper put at a place's way in, and it standing round them (and the ground's collision round their feet). Waited
    /// for by the clock, two minutes at most, not by frames: a place is built on a worker, which a loaded machine slows while the
    /// fixed-rate frames run on (a city's lots stand one after another).
    /// </summary>
    public IEnumerable<int> Arrive(PoiSite site)
    {
        Site = site;
        Place = null;
        Vector3 at = Local(site, site.Layout.EntranceCell) + Vector3.Up * 0.2f;
        Game.Survivor.PlaceOutside(at.ToNumerics());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int caught = 0;
        while (clock.Elapsed.TotalSeconds < 120 && (Game.Places.PlaceOf(site) is not { Ready: true } || !Game.Zone.Streamer.ReadyAround(at, 1, needCollision: true)))
        {
            // Set down before the ground's collision there is built, the sleeper falls through the world and on for good (nothing
            // brings a body back up from under the ground): caught a metre down and put back until it is. (Put back every tick,
            // its collision was not built in two minutes.)
            if (Game.Survivor.WorldFeet.Y < at.Y - 1f) { Game.Survivor.PlaceOutside(at.ToNumerics()); caught++; }
            yield return 0;
        }
        if (caught > 0) GD.Print($"  (set-up: caught falling through the ground at the {site.Family.Id}'s way in and put back, {caught} times, until its collision was built)");
        Place place = Game.Places.PlaceOf(site);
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
