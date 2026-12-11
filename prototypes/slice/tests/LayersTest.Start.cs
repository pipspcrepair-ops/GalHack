using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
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
        int compared = 0, differ = 0, sited = 0, rough = 0, faction = 0, hostile = 0, radiation = 0, settledNear = 0;
        string first = null;
        foreach (WorldChoice world in Run.Rerolls().Take(Starts))
        {
            StartPlace place = world.Place();
            PlanetSpec spec = place.Body.Spec;
            BuildContext start = place.Context(), plain = new() { Share = place.Share(place.Body) with { Set = Requirements.None } };
            WorldMap map = PlanetGenerator.Generate(spec);
            float depth = place.Share(place.Body).Depth;
            WorldProfile startProfile = PlanetWorld.ProfileOf(spec, start), plainProfile = PlanetWorld.ProfileOf(spec, plain);
            WorldRoll startRoll = PoiSiting.LayersOf(_lib, map, startProfile, start, depth), plainRoll = PoiSiting.LayersOf(_lib, map, plainProfile, plain, depth);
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
            List<PoiSite> sites = PoiSiting.Place(catalog, map, new PlanetTerrainSource(map, bare: true), landing, start, startProfile, depth);
            PoiSite bunker = sites.FirstOrDefault(s => s.Want != null);
            if (bunker == null) continue;
            sited++;
            double Away(PoiSite s) => Math.Sqrt(Math.Pow(Mathx.WrapDelta(s.Center.X - bunker.Center.X, map.WidthMeters), 2) + Math.Pow(Mathx.WrapDelta(s.Center.Z - bunker.Center.Z, map.HeightMeters), 2));
            if (sites.Any(s => s != bunker && s.FactionHeld)) faction++;
            if (sites.Any(s => s != bunker && s.Family.Tags.Contains("radiation") && Away(s) < 3000)) radiation++;
            var near = sites.Where(s => s != bunker && s.Family.Tags.Contains("settlement") && Away(s) < 4000).ToList();
            settledNear += near.Count;
            if (near.Any(s => s.Instance.Mood == Mood.Hostile)) hostile++;
        }
        string kind = Run.Archetype.ToString();
        GD.Print($"  ({kind}: of {sited} sited starts, {faction} with a faction holding a place, {radiation} with radiation within 3 km, {hostile} with a hostile settlement within 4 km of the bunker (of {settledNear} settlements there); {rough} of {compared} rolled a rough layer)");
        Check(differ == 0 && compared == Starts, $"a start world's roll is its world's: the same profile, facts and layers under the start's set and under none, on {compared} fresh {kind} starts ({differ} differ{(first != null ? ", first " + first : "")})");
        Check(rough > 0 && faction > 0, $"a start can roll what any world can: of {Starts} fresh {kind} starts, {rough} rolled a rough layer and {faction} had a faction holding a place");
    }
}
