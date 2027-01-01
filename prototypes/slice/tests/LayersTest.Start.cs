using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class LayersTest
{
    /// <summary>
    /// F66: the start leaves the roll. A start world is only where a game starts, so its profile, facts and layers are the
    /// roll's of any world with its spec, and a start can roll what any world can: a rough layer, a faction on its ground, hostile
    /// settlements by its bunker (counted, not required: a harsh kind has few settlements there to be hostile). Fresh starts of the run's kind, each rolled under its set and under none.
    /// </summary>
    void StartRolls()
    {
        GD.Print("-- a start world's roll is any world's --");
        const int Starts = 24;
        PoiCatalog catalog = SurfaceZone.PoiCatalog;
        int compared = 0, differ = 0, places = 0, rough = 0, faction = 0, hostile = 0, radiation = 0, settledNear = 0;
        string first = null;
        foreach (WorldChoice world in Run.Rerolls().Take(Starts))
        {
            StartPlace place = world.Place();
            PlanetSpec spec = place.Body.Spec;
            BuildContext start = place.Context(), plain = new() { Share = place.Share(place.Body) with { Set = Requirements.None } };
            WorldMap map = PlanetGenerator.Generate(spec);
            float depth = place.Share(place.Body).Depth;
            WorldProfile startProfile = PlanetWorld.ProfileOf(spec, start), plainProfile = PlanetWorld.ProfileOf(spec, plain);
            WorldRoll startRoll = PoiSiting.LayersOf(_lib, map.Spec, startProfile, start, depth), plainRoll = PoiSiting.LayersOf(_lib, map.Spec, plainProfile, plain, depth);
            string Print(WorldProfile p, WorldRoll r) => $"{p} | {r} | {string.Join(", ", r.Facts.OrderBy(f => f.Key).Select(f => $"{f.Key}={f.Value}"))}";
            compared++;
            if (Print(startProfile, startRoll) != Print(plainProfile, plainRoll))
            {
                differ++;
                first ??= $"seed {spec.Seed}: start {Print(startProfile, startRoll)}; plain {Print(plainProfile, plainRoll)}";
            }
            if (startRoll.Rolled.Any(l => l.Kind != LayerKind.Zone && l.Is.Contains("rough"))) rough++;
            // What is sited round its bunker, from the same roll.
            LandingSite landing = Landing.Find(map, map.WidthMeters * 0.5, map.HeightMeters * 0.5);
            List<PoiSite> sites = PoiSiting.Place(catalog, map, new PlanetTerrainSource(map, bare: true), landing, start, startProfile.With(startRoll), startRoll);
            // (The bunker itself is sited last of all, on the finished ground: PoiSiting.PlaceBuried. It goes nearest the landing site its rule allows, so that is what these are measured from.)
            places += sites.Count;
            double Away(PoiSite s) => Math.Sqrt(Math.Pow(Mathx.WrapDelta(s.Center.X - landing.X, map.WidthMeters), 2) + Math.Pow(Mathx.WrapDelta(s.Center.Z - landing.Y, map.HeightMeters), 2));
            if (sites.Any(s => s.FactionHeld)) faction++;
            if (sites.Any(s => s.Family.Tags.Contains("radiation") && Away(s) < 3000)) radiation++;
            var near = sites.Where(s => s.Family.Tags.Contains("settlement") && Away(s) < 4000).ToList();
            settledNear += near.Count;
            if (near.Any(s => s.Instance.Mood == Mood.Hostile)) hostile++;
        }
        string kind = WorldChoice.TestedType.Archetype.ToString();
        GD.Print($"  ({kind}: {places} places on {compared} starts, {faction} with a faction holding a place, {radiation} with radiation within 3 km, {hostile} with a hostile settlement within 4 km of the bunker (of {settledNear} settlements there); {rough} of {compared} rolled a rough layer)");
        Check(differ == 0 && compared == Starts, $"a start world's roll is its world's: the same profile, facts and layers under the start's set and under none, on {compared} fresh {kind} starts ({differ} differ{(first != null ? ", first " + first : "")})");
        Check(rough > 0 && faction > 0, $"a start can roll what any world can: of {Starts} fresh {kind} starts, {rough} rolled a rough layer and {faction} had a faction holding a place");
    }

    /// <summary>
    /// F66: a start world's towns are its roll's. A start built under the start's set and the same world built wanting only the bunker
    /// make the same regions, street grids and undergrounds; and the bunker keeps off every grid as it keeps off places, so no street
    /// moves for it. Fresh starts of the run's kind, each built twice, until one has a town (else its set-up miss).
    /// </summary>
    void RolledTowns()
    {
        GD.Print("-- a start world's towns are its roll's --");
        const int Starts = 3, Tries = 10;
        PoiCatalog catalog = SurfaceZone.PoiCatalog;
        int compared = 0, differ = 0, gridded = 0, grids = 0, crossed = 0;
        string first = null, firstCrossed = null;
        var rolled = new List<string>();
        static string Towns(PlanetWorld w) =>
            string.Join("; ", (w.Infra.RegionPlan?.Regions ?? new List<Region>()).Select(r => $"{r.Kind} {r.X:F0},{r.Z:F0}")) + " | "
            + string.Join("; ", w.Infra.Grids.Select(g => $"grid {g.X:F1},{g.Z:F1} {g.AlongX},{g.AlongZ}: {string.Join(",", g.Streets.OrderBy(t => t.A).ThenBy(t => t.B).ThenBy(t => t.Along).Select(t => $"{t.A}/{t.B}{(t.Along ? "a" : "u")}"))}")) + " | "
            + string.Join("; ", w.Undergrounds.Select(u => $"under {u.Scheme.Runs.Count} runs, {u.Scheme.Rooms.Count} rooms, {u.Built?.Open.Count} open"));
        foreach (WorldChoice world in Run.Rerolls().Take(Tries))
        {
            if (compared >= Starts && gridded > 0) break;
            StartPlace place = world.Place();
            PlanetSpec spec = place.Body.Spec;
            BuildContext start = place.Context(), bunker = new() { Share = place.Share(place.Body) with { Set = Requirements.None with { Places = new[] { Requirements.Bunker } } } };
            PlanetWorld a, b;
            try { (a, b) = (PlanetWorld.Build(spec, catalog, start), PlanetWorld.Build(spec, catalog, bunker)); }
            catch (PoiSiting.PlaceWantUnmet e) { rolled.Add($"{spec.Seed} no bunker ({e.Want})"); continue; }
            compared++;
            rolled.Add($"{spec.Seed} {a.Infra.Grids.Count} grids");
            string ta = Towns(a), tb = Towns(b);
            if (ta != tb) { differ++; first ??= $"seed {spec.Seed}: start {ta}; wanting only the bunker {tb}"; }
            if (a.Infra.Grids.Count == 0) continue;
            gridded++;
            // The bunker's clear circle and a street's half-width off the box of each grid's streets (and the drive to its hub).
            PoiSite site = a.Pois.First(p => p.Want == Requirements.Bunker);
            var (cx, cz) = site.Center;
            foreach (StreetGrid g in a.Infra.Grids)
            {
                grids++;
                double dx = Mathx.WrapDelta(cx - g.X, a.Width), dz = Mathx.WrapDelta(cz - g.Z, a.Height);
                // (A town's drive leaves its main street on the side away from its side streets: past the box's far edge across.)
                var (a0, a1, u0, u1) = g.Box;
                double along = dx * g.AlongX + dz * g.AlongZ, across = -dx * g.AlongZ + dz * g.AlongX;
                double outAlong = Math.Max(Math.Max(a0 - along, along - a1), 0), outAcross = Math.Max(Math.Max(u0 - across, across - u1 - TownGridSize.Off), 0);
                double d = Math.Sqrt(outAlong * outAlong + outAcross * outAcross);
                if (d >= site.Stamp.Clear + 4) continue;
                crossed++;
                firstCrossed ??= $"seed {spec.Seed}: the bunker {d:F0} m off a grid at {g.X:F0},{g.Z:F0} (its clear circle {site.Stamp.Clear:F0} m)";
            }
        }
        string kind = WorldChoice.TestedType.Archetype.ToString();
        if (gridded == 0) Fail($"SET-UP MISS, no {kind} start with a town in {rolled.Count} fresh starts ({string.Join("; ", rolled)})");
        Check(differ == 0 && compared >= Starts, $"a start world's towns are its roll's: the same regions, grids and undergrounds built under the start's set and wanting only the bunker, on {compared} fresh {kind} starts ({differ} differ{(first != null ? ", first " + first : "")})");
        Check(gridded > 0 && crossed == 0, $"the bunker keeps off every town's streets: {grids} grids on {gridded} {kind} starts with a town, {crossed} within its clear circle{(firstCrossed != null ? ", first " + firstCrossed : "")}");
    }
}
