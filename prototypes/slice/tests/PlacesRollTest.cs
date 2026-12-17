using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every world's places come from its own layer roll (root-fix task T2.6, slice 1a): the start world, its system's other bodies and
/// plain worlds of the run's kind, each built as the game builds it (<see cref="PlanetWorld.Build"/> with the places' catalogue), and
/// every place on each is one its roll accounts for: a family its roll names (or that family's own age's form), a place a roll fact
/// or region names (a port and its camps, shanties, a wreck field's crashed freighter), a city its roll wants, or one of its roll's
/// share of places that don't belong (Director, 9 Dec). Different rolls give different mixes. Every world's type is the one its kind
/// links to, or, where its body's air rules that one out, one whose air its body has: an airless moon is never a rainforest. And
/// on a world whose old air bars open building (none or foul: DESIGN, ruins fit their world's air), nothing open-air stands: no
/// city street or lot, street house, market, farm or shanty, whichever placer set it down (the plan, the city, the roadside ruins). Every world's air0 is what the one breathing rule says of its air at sea level, on the worlds built and on sought cases
/// (<see cref="AirWords"/>). Each world's places are printed, a line
/// a world ("places |"), for the places-per-kind table. Fresh worlds every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlacesRollTest.tscn
/// </summary>
public partial class PlacesRollTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>The roles a plan gives a place drawn from a family its roll names (hub, need, industry, plant, depot, farm, fill, wild).</summary>
    static readonly HashSet<string> NamedRoles = new() { "hub", "fill", "wild", "industry", "plant", "farm", "need", "depot" };

    public override void _Ready()
    {
        Backstop.Limit(14);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    static string KindOf(PlanetSpec s) =>
        WorldChoice.LayerTypes.FirstOrDefault(t => t.Archetype == s.Archetype && t.Variant == s.Variant).Id ?? s.Archetype.ToString().ToLowerInvariant();

    IEnumerable<int> Scenario()
    {
        PoiCatalog catalog = Slice.Surface.SurfaceZone.PoiCatalog;
        PoiLibrary lib = catalog.Library;
        // The run's start and its system's other worlds (a moon, a planet), as the game makes them; then plain worlds of the run's kind.
        StartPlace place = WorldChoice.Tested.Place();
        var asked = new List<(string Body, PlanetSpec Spec, BuildContext Context)> { ("start", place.Body.Spec, place.Context()) };
        foreach (Orbiter b in place.System.Bodies.Where(b => b != place.Body && b.Spec != null && b.Kind is OrbiterKind.Planet or OrbiterKind.Moon).Take(3))
            asked.Add((b.Kind.ToString().ToLowerInvariant(), b.Spec, new BuildContext { Share = place.Share(b) }));
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Skip(1).Take(2))
            asked.Add(("plain", PlanetSpec.Roll(w.Seed, w.Type.Archetype, w.Type.Variant), new BuildContext()));

        var mixes = new List<(string Roll, string Mix)>();
        int places = 0, judged = 0, wrong = 0, breaksOver = 0, airless = 0, typeWrong = 0, sealedWorlds = 0, sealedPlaces = 0, openOnSealed = 0, airWrong = 0, dead = 0, lifeWrong = 0;
        string firstWrong = null, firstOver = null, firstType = null, firstOpen = null, firstAir = null;
        // A world whose old air bars open building is wanted too: past the run's own worlds, other systems' airless and foul-aired
        // bodies are rolled until one comes up (each judged as the rest, and counted with them).
        var sealedWanted = new Wanted("world whose old air bars open building", tries: 12);
        IEnumerable<(string Body, PlanetSpec Spec, BuildContext Context)> Worlds()
        {
            int own = asked.Count;
            for (int i = 0; i < own; i++) yield return asked[i];
            foreach (WorldChoice other in WorldChoice.Tested.Rerolls().Skip(3).Take(30))
            {
                StartPlace sys = other.Place();
                foreach (Orbiter b in sys.System.Bodies.Where(b => b != sys.Body && b.Spec != null && b.Kind is OrbiterKind.Planet or OrbiterKind.Moon && Ruled(b.Spec) is "none" or "foul"))
                {
                    if (sealedWorlds > 0 || !sealedWanted.Again) yield break;
                    var more = ($"other {b.Kind.ToString().ToLowerInvariant()}", b.Spec, new BuildContext { Share = sys.Share(b) });
                    asked.Add(more);
                    yield return more;
                }
            }
        }
        foreach (var (body, spec, context) in Worlds())
        {
            Task<PlanetWorld> build = Task.Run(() => PlanetWorld.Build(spec, catalog, context));
            while (!build.IsCompleted) yield return 0;
            PlanetWorld w = build.Result;
            WorldRoll roll = w.Layers;
            // Its type: the one its kind links to where that one's air fits its body, else one whose air does.
            string air = Ruled(spec);
            WorldLayer linked = PoiSiting.LinkedType(lib, spec, w.Map.Def.VariantName);
            if (air == "none") airless++;
            // Life as its record has it: none is none, and then no plants, crops or beasts in its places.
            bool lifeless = spec.Life == Life.None;
            if (lifeless) dead++;
            if (lifeless != (roll.Fact("life") == "none") || lifeless && !(roll.Barred.Contains("plants") && roll.Barred.Contains("crops") && roll.Barred.Contains("beasts"))) lifeWrong++;
            if (!AirMatches(spec, roll))
            {
                airWrong++;
                firstAir ??= $"{body} {KindOf(spec)} (seed {spec.Seed}, {spec.Air.Kind} air {spec.Air.Thickness:F2} thick): air0 {roll.Fact("air0")}, the rule says {air}";
            }
            if (!(linked != null && linked.Allowing("air", air) ? roll.Type == linked : roll.Type != null && roll.Type.Allowing("air", air)))
            {
                typeWrong++;
                firstType ??= $"{body} {KindOf(spec)} {w.Map.Def.VariantName} (seed {spec.Seed}, air {air}): type {roll.Type?.Id ?? "none"}, its kind's {linked?.Id ?? "none"}";
            }
            var named = roll.Named.ToHashSet();
            foreach (string n in roll.Named) named.UnionWith(lib.Family(n).Instead);
            int shanties = RegionPlan.ShantiesWanted(roll, w.Profile);
            bool port = w.Profile.PortFamily(lib) != null, city = CityPlan.Wanted(roll, w.Profile, lib), wrecks = roll.Regions.GetValueOrDefault("wreck_field") > 0f;

            // A family asked for, or its age's own form (a plan gets that where the family's tech doesn't fit the world).
            bool Form(string placed, IEnumerable<string> asked) => asked.Any(f => f == placed || lib.Family(f).Instead.Contains(placed));
            var ports = lib.Families.Where(f => f.Tier == PoiTier.Spaceport).Select(f => f.Id).ToList();
            var camps = lib.Families.Where(f => f.Tags.Contains("scrappy") || f.Tags.Contains("evacuation")).Select(f => f.Id).ToList();

            // Why its roll doesn't account for a place, or null where it does.
            string Unaccounted(PoiSite s)
            {
                // A place its world's set asked for before the roll (a want) is accounted for by that want, whatever its family.
                if (s.Want != null) return context.Set.Places.Contains(s.Want) ? null : $"wanting {s.Want}, which its world's set never asked for";
                if (s.Siting == "city") return city ? null : "a city lot where its roll wants no city";
                if (s.Planned is not { } p) return "set down by nothing in its roll's plan";
                if (s.Whole == null && s.Family.Id != p.Family) return $"a {s.Family.Id} where its plan asked for a {p.Family}";
                if (p.Breaks) return null; // its roll's share of places that don't belong: counted below
                return p.Role switch
                {
                    _ when NamedRoles.Contains(p.Role) => named.Contains(p.Family) ? null : $"a {p.Role} its roll names nowhere",
                    "shanty" => shanties > 0 && Form(p.Family, new[] { "survivor_hamlet" }) ? null : "shacks where its roll wants none",
                    "port" => port && Form(p.Family, ports) ? null : "a port on a world with no starport",
                    "camp" => port && Form(p.Family, camps) ? null : "a port's camp with no port",
                    "wreck" => wrecks && Form(p.Family, new[] { "crashed_freighter" }) ? null : "a crash where its roll has no wreck field",
                    _ => $"a place of role '{p.Role}'",
                };
            }

            // Open-air building where the old air bars it: every place and roadside ruin, by its family's own words, and a city's
            // streets (open, built or not).
            if (body.StartsWith("other ") && !roll.Barred.Contains("open")) sealedWanted.Lacked($"{body} {KindOf(spec)} (seed {spec.Seed}, air0 {roll.Fact("air0")})");
            if (roll.Barred.Contains("open"))
            {
                sealedWorlds++;
                var built = w.Pois.Select(s => s.Family).Concat(w.Infra.Ruins.Select(r => r.Family)).ToList();
                sealedPlaces += built.Count;
                string where = $"on the {body} {KindOf(spec)} (seed {spec.Seed}, {roll.Type?.Id}, air0 {roll.Fact("air0")})";
                foreach (FamilyDef f in built.Where(f => f.Is.Contains("open")))
                {
                    openOnSealed++;
                    firstOpen ??= $"{f.Id} {where}";
                }
                if (w.Infra.City is { Streets.Count: > 0 } streets)
                {
                    openOnSealed++;
                    firstOpen ??= $"a city of {streets.Streets.Count} streets, {streets.Sites.Count} buildings {where}";
                }
            }
            var planned = w.Pois.Where(s => s.Planned != null).Select(s => s.Planned).Distinct().ToList();
            judged += planned.Count;
            int breaks = planned.Count(p => p.Breaks), most = RegionPlan.BreaksAllowed(planned.Count, roll.Break);
            if (breaks > most)
            {
                breaksOver++;
                firstOver ??= $"{body} {KindOf(spec)} (seed {spec.Seed}): {breaks} of {planned.Count}, its share {roll.Break:F2}";
            }
            foreach (PoiSite s in w.Pois)
            {
                places++;
                if (Unaccounted(s) is not { } why) continue;
                wrong++;
                firstWrong ??= $"{s.Family.Id} ({why}) on the {body} {KindOf(spec)} (seed {spec.Seed}), roll {roll}";
            }
            // A place a world: the whole, once (a typed place's parts and a city's lots are one place each).
            var wholes = planned.Select(p => p.Family).Concat(w.Pois.Where(s => s.Siting == "city").Select(_ => "city lot")).ToList();
            string mix = string.Join(", ", wholes.GroupBy(f => f).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));
            string roles = string.Join(", ", planned.GroupBy(p => p.Breaks ? "break" : p.Role).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));
            mixes.Add((roll.ToString(), mix));
            GD.Print($"places | {body} | {KindOf(spec)} | seed {spec.Seed} | {(w.Profile.Inhabited ? "lived on" : "wild")} | {wholes.Count} | {roles} | {mix} | {roll}");
        }
        string none = $"SET-UP MISS, no places on any of the {asked.Count} worlds the run built";
        Check(places > 0 && wrong == 0, places == 0 ? none : $"every place on {asked.Count} worlds ({places} places) is one its world's roll accounts for ({wrong} not{(firstWrong != null ? ", first " + firstWrong : "")})");
        Check(judged > 0 && breaksOver == 0, judged == 0 ? none : $"every world's places that don't belong are within its roll's break share ({breaksOver} over{(firstOver != null ? ", first " + firstOver : "")})");
        Check(sealedWorlds > 0 && openOnSealed == 0, sealedWorlds == 0 ? $"SET-UP MISS, no world whose old air bars open building among the {asked.Count} the run built"
            : $"nothing open-air stands where the old air bars it: {sealedWorlds} such worlds, {sealedPlaces} places and roadside ruins, {openOnSealed} open-air or city streets{(firstOpen != null ? ", first " + firstOpen : "")}");
        Check(typeWrong == 0, $"every world's type is the one its kind links to, or one whose air its body has where its air rules that out ({typeWrong} of {asked.Count} not, {airless} airless{(firstType != null ? ", first " + firstType : "")})");
        Check(lifeWrong == 0, $"every world's places know whether anything lives on it, by its own record: {lifeWrong} of {asked.Count} don't ({dead} lifeless)");
        Check(airWrong == 0, $"every world's air0 is what the breathing rule says at its sea level: freely breathable open, short of breath thin, no breath foul or none ({airWrong} of {asked.Count} not{(firstAir != null ? ", first " + firstAir : "")})");
        foreach (int step in AirWords(lib)) yield return step;
        int rolls = mixes.Select(m => m.Roll).Distinct().Count(), mixed = mixes.Select(m => m.Mix).Distinct().Count();
        Check(rolls >= 2 && mixed >= 2, $"different rolls give different mixes: {rolls} rolls, {mixed} mixes of places on {mixes.Count} worlds");
    }
}
