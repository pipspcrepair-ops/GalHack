using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Places;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A town you come up to has its people asked for as its blocks are in, not once it has stood up (T4.10: asked for then, half a second
/// ahead, the tick that took them waited up to 1.7 s for their worker on a flight past). On a fresh world a survivor town near the start
/// stands once, is taken down by moving the build focus off, has its people put back as nobody has rolled them, and the focus is walked in
/// again: it stands up as any place you walk to does.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/TownLeadTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class TownLeadTest : FocusScene
{
    /// <summary>How fast the focus is moved in, m/s, and the least ticks a town's people are to have on a worker.</summary>
    const float Pace = 15f;
    const int Least = 150;
    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        const string Family = "survivor_town";
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, World, Family, PoiState.Active)) yield return x;
        Game.Game game = seat.Game;
        PoiPlaces places = game.Zone.Places;
        PoiSite site = PlaceSeat.Wanted(game, Family);
        if (site == null) { Fail($"SET-UP MISS: no {Family} stands where the start wanted it"); yield break; }

        // The focus moved by hand from here on (the sleeper stays by the bunker): in until the town stands with its people (the load may have
        // stood it once already, and asked for them then), out until it is taken down, and in again.
        Vector3 home = game.Survivor.WorldFeet, centre = game.Zone.Planet.NearestCopy(new Vector3(site.Origin.X, site.Origin.Y, site.Origin.Z), home);
        Vector3 away = (home - centre) with { Y = 0f };
        away = away.LengthSquared() > 1f ? away.Normalized() : Vector3.Back;
        float near = places.BuildRadius * 0.5f, d = near;
        float gone = MathF.Max(places.DropRadius, places.BuildRadius + 140f) * PlanetSurface.Terrain.DetailReach.StandScale + 30f;
        var focus = new PlanetSurface.Terrain.TerrainStreamer.Interest[1];
        places.Points = () => { focus[0] = new(centre + away * d, PlanetSurface.Terrain.TerrainStreamer.Interest.Columns); return focus; };
        Town town = null;
        bool Peopled() => places.PlaceOf(site) is { Ready: true } p && (town = p.Memory.Town) != null && town.PeopleDue < 0 && town.People.Count > 0 && town.People[0].Looks != null;
        for (int i = 0; i < 60 * 60 && !Peopled(); i++) yield return 0;
        if (!Peopled()) { Fail($"SET-UP MISS: the {Family} never stood with its people"); yield break; }
        while (places.DistanceTo(site, centre + away * d) < gone) d += 10f;
        for (int i = 0; i < 60 * 30 && places.PlaceOf(site) != null; i++) yield return 0;
        if (places.PlaceOf(site) != null) { Fail($"SET-UP MISS: the {Family} still stands with the focus {places.DistanceTo(site, centre + away * d):F0} m off"); yield break; }
        foreach (Town.Person p in town.People) p.Looks = null;
        GD.Print($"  (set-up: the {Family} stood once and was taken down, its {town.People.Count} people put back as nobody has rolled them; the build focus in again by hand from {places.DistanceTo(site, centre + away * d):F0} m at {Pace} m/s)");

        long blocks = -1, due = -1, stood = -1, taken = -1;
        for (int i = 0; i < 60 * 150 && taken < 0; i++)
        {
            d = MathF.Max(near, d - Pace / 60f);
            yield return 0;
            if (places.PlaceOf(site) is not Place p) continue;
            if (blocks < 0) (blocks, due) = (game.Zone.Tick, town.PeopleDue);
            if (p.Ready && stood < 0) stood = game.Zone.Tick;
            if (Peopled()) taken = game.Zone.Tick;
        }
        if (taken < 0) { Fail($"the {Family} stands up and has its people (blocks in on tick {blocks}, stood on {stood}, its people never)"); yield break; }
        Check(due - blocks >= Least,
            $"a town's people are asked for as its blocks are in, {Least} ticks ahead at least ({(due < 0 ? "not asked for yet then" : $"{due - blocks} ticks ahead")}; {town.People.Count} people; it stood {stood - blocks} ticks after its blocks, and they were there {taken - blocks} after)");
    }
}
