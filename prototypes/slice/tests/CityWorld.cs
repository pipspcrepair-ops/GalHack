using System.Linq;
using Godot;
using GalHack.Testing;
using PlanetSurface.Infra;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;

namespace Slice.Tests;

/// <summary>
/// How a test gets a city (F66): from the roll, never by a switch. A world is asked for crowded before its roll, as a requirement like
/// any other (<see cref="Crowded"/>: what <see cref="CityPlan.Wanted"/> reads), and the one generator plans its city or doesn't.
/// </summary>
public static class CityWorld
{
    /// <summary>How many fresh worlds of the run's kind a test rolls before it calls the miss.</summary>
    public const int Tries = 6;

    /// <summary>The world asked crowded before its roll (a million lived there before the fall) unless it already forces a population; a fall or an era it forces stays.</summary>
    public static WorldChoice Crowded(this WorldChoice world) =>
        world.Force?.Population != null ? world : world with { Force = (world.Force ?? new WorldForce()) with { Population = CityPlan.CrowdedFrom } };

    /// <summary>
    /// The world rolled crowded (<see cref="Crowded"/>), then fresh seeds of its kind (the run's own first), until the generator has planned a city on
    /// one, built as the game builds it. Null, after the failure it prints, when none of <see cref="Tries"/> did: a set-up miss, never a city made to be.
    /// </summary>
    public static WorldChoice Of(WorldChoice world, string who)
    {
        foreach (WorldChoice w in world.Crowded().Rerolls().Take(Tries))
        {
            StartPlace place = w.Place();
            PlanetWorld built = PlanetWorld.Build(place.Body.Spec, Surface.SurfaceZone.PoiCatalog, place.Context(w.Force));
            if (built.Infra?.City is { Sites.Count: > 0 }) { GD.Print($"{who}: {w} plans a city"); return w; }
        }
        Checks.Fail($"{who}: SET-UP MISS, no city in {Tries} fresh {world.Kind} worlds");
        return null;
    }
}
