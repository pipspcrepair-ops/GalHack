using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Places;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Places nobody marked (roadside houses, farmsteads, sheds, shops, fuel stops) on fresh worlds of every type: a few harmless
/// crawlers on their walls and ceilings where the world keeps insects, more in a ruin than in the same place lived in, none where
/// it doesn't (no air, frozen, sterile). They sit on a face, never in it or hanging in the air.
/// </summary>
public partial class OccupantTest
{
    void RoadsideCrawlers()
    {
        GD.Print("-- crawlers in places nobody marked --");
        var flavour = _lib.Families.Where(f => f.Id.StartsWith("flavour_", StringComparison.Ordinal)).ToList();
        var marked = _lib.Laid.Except(flavour).ToList();
        int places = 0, keptPlaces = 0, keptWith = 0, crawlers = 0, forbidden = 0, forbiddenWorlds = 0, harmful = 0, floating = 0, settled = 0;
        int asRuins = 0, asLived = 0, ruinMore = 0, ruinFewer = 0;
        string fewerExample = "";
        var crawl = new CrawlWatch(_data);
        var perWorld = new List<string>();
        var none = new List<string>();
        int small = 0, poorBig = 0, richBig = 0, richBugs = 0, denseBugs = 0, markedForbidden = 0, markedPlaces = 0, caves = 0, caveLife = 0;
        foreach (Archetype a in Enum.GetValues<Archetype>())
            for (int k = 0; k < 2; k++)
            {
                ulong seed = Seed();
                // Any size, and the second roll of each type a large one, so dense air (size 2 and up) is always among them.
                int[] widths = PlanetSpec.Widths;
                int variant = _rng.Next(0, Planets.Gen.Archetypes.Variants(a));
                bool cratered = k == 1 && _rng.Next(2) == 0;
                var spec = PlanetSpec.Roll(seed, a, variant, widths[k == 1 ? _rng.Next(2, widths.Length) : _rng.Next(widths.Length)], cratered && PlanetSpec.Craters(a))
                    with { Modifiers = cratered ? Modifier.Cratered : Modifier.None };
                WorldRoll roll = Roll(seed, a.ToString());
                WorldConditions w = WorldConditions.Of(spec);
                w.Oxygen = (float)new PlanetSurface.World.WorldRules(spec, Slice.Game.GameData.Shared.Rules.Climate).Oxygen; // its oxygen as its world gives it
                WorldReading reading = WorldReading.Of(roll);
                w.Density = reading.Density;
                Slice.Surface.WildlifePatch.Story(w, roll, WorldProfile.Roll(seed, a.ToString()), reading);
                // As the game: an airless world has no creatures at all.
                PlaceFauna.Deep deep = w.Vacuum ? null : new PlaceFauna.Deep(Bestiary.Roll(_data, w), null, 1f);
                int here = 0, n = 0;
                var lengths = new List<float>();
                foreach (FamilyDef f in flavour.OrderBy(_ => _rng.Next()).Take(4))
                    foreach (PoiState state in new[] { PoiState.Ruined, PoiState.Active })
                    {
                        Layout layout = PoiFactory.BuildLayout(_lib, f, 0, f.Rarity, Seed());
                        PoiInstance inst = PoiFactory.Spawn(_lib, layout, state, Seed(), null);
                        var site = new PoiSite { Instance = inst, Family = f, Name = f.Id };
                        PlaceFauna planned = deep == null ? null : PlaceFauna.Plan(new PlaceMemory(site), deep);
                        PoiPopulation pop = planned?.Population;
                        List<PoiSpawn> bugs = pop?.Spawns.Where(s => s.Role == DeepRole.Crawler && s.Species.Passive).ToList() ?? new();
                        harmful += pop?.Spawns.Count(s => s.Role == DeepRole.Crawler && !s.Species.Passive) ?? 0;
                        places++;
                        n++;
                        here += bugs.Count;
                        if (!w.Insects) { forbidden += bugs.Count; continue; }
                        // A swarm world's insects defend themselves (none are harmless), and a warning post has no inside.
                        if (deep.Fauna.InsectsDefend || planned.Rooms.Rooms.Count == 0) continue;
                        keptPlaces++;
                        crawlers += bugs.Count;
                        // The same place (its rooms, its seed) set as a ruin and as lived in, nothing else different.
                        int ruin = CrawlersAs(planned.Rooms, PlaceState.Ruined, deep), lived = CrawlersAs(planned.Rooms, PlaceState.Active, deep);
                        (asRuins, asLived) = (asRuins + ruin, asLived + lived);
                        if (ruin > lived) ruinMore++;
                        if (ruin < lived && ruinFewer++ == 0) fewerExample = $"; e.g. {f.Id} spawned {inst.SpawnSeed}: {ruin} as a ruin, {lived} lived in";
                        lengths.AddRange(bugs.Select(s => s.Species.Body.Size));
                        if (bugs.Count > 0) keptWith++;
                        else none.Add($"{f.Id} ({planned.Rooms.Rooms.Count} rooms)");
                        if (bugs.Count > 0 && crawl.Places < 6) crawl.Run(inst, pop);
                        if (bugs.Count > 0 && settled < 40) floating += Floating(inst, planned, ref settled);
                    }
                if (!w.Insects && deep != null)
                {
                    forbiddenWorlds++;
                    // Marked places and caves keep to the same rule: no insect of any role.
                    foreach (FamilyDef f in marked.OrderBy(_ => _rng.Next()).Take(4))
                    {
                        Layout layout = PoiFactory.BuildLayout(_lib, f, 0, f.Rarity, Seed());
                        PoiInstance inst = PoiFactory.Spawn(_lib, layout, PoiState.Ruined, Seed(), null);
                        PoiPopulation pop = PlaceFauna.Plan(new PlaceMemory(new PoiSite { Instance = inst, Family = f, Name = f.Id }), deep).Population;
                        markedPlaces++;
                        markedForbidden += pop?.Spawns.Count(s => DeepFauna.Insect(s.Species.Form) && !deep.Fauna.InsectsDefend) ?? 0;
                        // And a cave's own fill, in the place's rooms as rock.
                        if (layout.Modules.Count == 0) continue;
                        var terrain = new Wildlife.Terrain((x, z) => 0f, 64f);
                        var sim = new WildSim(_data, terrain, new Wildlife.NavGrid(terrain.HalfSize, 3f)) { Arms = Arming.Bare };
                        BlockSpace space = PlaceFauna.SpaceOf(new PlaceMemory(new PoiSite { Instance = inst, Family = f, Name = "" }));
                        Int3 m = layout.Modules[_rng.Next(layout.Modules.Count)].Min;
                        var at = new Vector3(m.X + 1.5f, m.Y + 1.5f, m.Z + 1.5f);
                        caves++;
                        List<Creature> cave = CaveFauna.Populate(sim, space, deep.Fauna, at, 20f, Seed(), dark: deep.Life.Dark);
                        caveLife += cave.Count;
                        markedForbidden += cave.Count(c => DeepFauna.Insect(c.Species.Form) && !deep.Fauna.InsectsDefend);
                    }
                }
                if (w.Thickness > 1f && w.Insects) denseBugs += lengths.Count;
                int big = lengths.Count(l => l > 0.151f);
                small += lengths.Count - big;
                if (w.Rich < 0.6f) poorBig += big;
                if (w.Rich >= 1.1f) { richBig += big; richBugs += lengths.Count; }
                string sizes = lengths.Count == 0 ? "" : $"; air {w.Thickness:F2} thick, {w.Oxygen:F0}% oxygen (rich {w.Rich:F2}): {lengths.Count - big} small, {big} big, {lengths.Min() * 100f:F0} cm to {lengths.Max() * 100f:F0} cm";
                perWorld.Add($"{a}{(w.Vacuum ? " airless" : "")}{(deep?.Fauna.InsectsDefend == true ? " swarm" : "")} {w.Climate} density {w.Density:F2}: {here} in {n} ({(w.Insects ? "insects" : "none allowed")}){sizes}");
            }
        foreach (string s in perWorld) GD.Print("    " + s);
        GD.Print($"    {crawlers} crawlers in {keptPlaces} places where insects live");
        Check(forbidden == 0 && markedForbidden == 0, $"no insects where the world's climate forbids them: {forbidden} in unmarked places, {markedForbidden} in {markedPlaces} marked places and {caves} cave fills ({caveLife} other creatures), on {forbiddenWorlds} such worlds");
        Check(denseBugs > 0, $"dense-air worlds tested: {denseBugs} crawlers on worlds of air thicker than a start world's");
        if (none.Count > 0) GD.Print($"    none in: {string.Join(", ", none.Distinct())}");
        Check(keptPlaces > 0 && keptWith >= keptPlaces * 0.9f && crawlers <= keptPlaces * 6, $"places nobody marked have a few crawlers where insects live: {keptWith} of {keptPlaces} places, {crawlers} in all");
        // A place's crawlers are its rooms' area over 30 m2, plus one, times a roll and its state (a ruin 1.3, lived in 0.35), one to six of
        // them, set down in the same order from the place's own seed: lived in, a place's crawlers are the first of those it has as a
        // ruin, so never more; and a ruin has more but where its rooms are so small both round to the one, or both reach the six.
        Check(ruinFewer == 0 && asRuins > asLived, $"a ruin has more crawlers than the same place lived in, never fewer: more in {ruinMore} of {keptPlaces}, {asRuins} against {asLived} in all{fewerExample}");
        Check(harmful == 0, $"every crawler is harmless ({harmful} that hunt)");
        Check(crawl.Insects > 10 && crawl.Inside == 0, $"crawlers crawl on their faces, never in them: {crawl.Insects} in {crawl.Places} places, {crawl.Inside} points inside a block (worst {crawl.Worst:F2} m){crawl.Example}");
        Check(small >= crawlers * 0.6f && poorBig == 0 && (richBugs < 15 || richBig > 0), $"sizes follow the air: {small} of {crawlers} small (7 to 15 cm), {poorBig} big in poor air, {richBig} big of {richBugs} in rich air");
        Check(settled > 10 && floating == 0, $"nothing hangs in the air: {floating} of {settled} crawlers off any face");
    }

    /// <summary>The harmless crawlers a place's rooms are set with in a state (its rooms and seed as they are).</summary>
    static int CrawlersAs(PoiPlan plan, PlaceState state, PlaceFauna.Deep deep)
    {
        PlaceState was = plan.State;
        plan.State = state;
        try
        {
            lock (deep.Lock) return PoiFauna.Populate(plan, deep.Fauna, deep.Data.Deep).Spawns.Count(s => s.Role == DeepRole.Crawler && s.Species.Passive);
        }
        finally { plan.State = was; }
    }

    /// <summary>A place's crawlers put down in its blocks (and its furniture) on level ground, as the game does, and let settle: how many are off any face.</summary>
    int Floating(PoiInstance inst, PlaceFauna planned, ref int settled)
    {
        PoiPopulation pop = planned.Population;
        var terrain = new Wildlife.Terrain((x, z) => 0f, 64f);
        var sim = new WildSim(_data, terrain, new Wildlife.NavGrid(terrain.HalfSize, 3f)) { Arms = Arming.Bare };
        BlockSpace space = PlaceFauna.SpaceOf(new PlaceMemory(new PoiSite { Instance = inst, Family = inst.Family, Name = "" }));
        List<Creature> made = PoiFauna.Spawn(sim, pop, space).Where(c => c.Species.Passive && c.Species.Role == DeepRole.Crawler).ToList();
        PlaceFauna.CullUnreached(sim, PlaceFauna.Reach(inst, planned.Rooms, Decor.Shared));
        for (int i = 0; i < 60; i++) sim.Step(0.05f);
        int off = 0;
        foreach (Creature c in made)
        {
            if (c.Removed || c.Dead || c.InWalls) continue;
            settled++;
            if (c.Falling || space.Density(Crawl.Center(c)) < -(c.Clearance + 0.1f)) off++;
        }
        return off;
    }
}
