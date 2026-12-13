using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Placement by purpose, over fresh random worlds every run (nothing pinned):
/// - encounters per place by depth: every place has something by its state, threats build with
///   depth, the way in is quiet and one room in five holds nothing;
/// - no spawn inside a wall, floor, furniture or a brick, and none in view, beside or behind you;
/// - a place the Hollow growth took always has Hollow beasts in it and round it, however it is held;
/// - robots only where the world's old or current era was mid or high tech, never of a low-tech make;
/// - every place holds what its rolled occupant says (the occupant guides);
/// - people in the rooms of their jobs, a guard on the lookout.
///
/// OccupantTest --spawns runs only these.
/// </summary>
public partial class OccupantTest
{
    /// <summary>A fresh world's life and roll (eras forced where given).</summary>
    WorldLife Fresh(out WorldRoll roll, string arch = null, WorldRoll.Given given = null, int? before = null, int? now = null)
    {
        ulong seed = Seed();
        arch ??= Arch;
        roll = Roll(seed, arch, given);
        WorldConditions w = Conditions(roll, seed);
        WildlifePatch.Story(w, roll, WorldProfile.Roll(seed, arch), WorldReading.Of(roll));
        if (before is int b) w.Before = b;
        if (now is int n) w.Now = n;
        return Bestiary.Roll(_data, w);
    }

    PoiInstance Place(FamilyDef f, PoiState state, OccupancyRoll occ = null) =>
        PoiFactory.Spawn(_lib, PoiFactory.BuildLayout(_lib, f, 0, f.Rarity, Seed()), state, Seed(), null, occ);

    static PlaceMemory Memory(PoiInstance inst) => new(new PoiSite { Instance = inst, Family = inst.Family, Name = inst.Family.Id });

    void PlacementChecks()
    {
        Encounters();
        Solids();
        Hollows();
        Robots_();
        Guides();
        People();
    }

    /// <summary>How livable a world is where its places may no longer go silent (PoiFauna.PopulateOne: "only a barren world's places may be silent").</summary>
    const float Lively = 0.35f;

    /// <summary>Encounters by depth, the floor by state, the quiet way in and quiet rooms; each world's livability rolled, so some are poor and most aren't.</summary>
    void Encounters()
    {
        GD.Print("-- encounters by depth --");
        var families = Applicable();
        var under = families.Where(f => f.Tags.Contains("underground")).ToList();
        int places = 0, silent = 0, alive = 0, aliveSilent = 0, withSomething = 0, levels = 0, levelsHeld = 0, quietOk = 0, quietOf = 0, gateLoud = 0, clashes = 0, guardedOf = 0, guarded = 0;
        float nearT = 0, nearR = 0, groundT = 0, groundR = 0, deepT = 0, deepR = 0, floor = 0, threats = 0;
        var byState = new Dictionary<string, (int Places, int Threats, int Vermin)>();
        for (int w = 0; w < 10; w++)
        {
            WorldLife life = Fresh(out _, Arch);
            var deep = new PlaceFauna.Deep(life, null, (float)_rng.NextDouble());
            for (int i = 0; i < 14; i++)
            {
                FamilyDef f = i % 2 == 0 && under.Count > 0 ? under[_rng.Next(under.Count)] : families[_rng.Next(families.Count)];
                PoiState state = _rng.Next(3) switch { 0 => PoiState.Ruined, _ => PoiState.Abandoned };
                PoiInstance inst = Place(f, state, i % 3 == 0 ? new OccupancyRoll(Occupant.Empty) : null);
                PlaceMemory m = Memory(inst);
                PlaceFauna fauna = PlaceFauna.Plan(m, deep);
                PoiPopulation pop = fauna.Population;
                PoiPlan plan = fauna.Rooms;
                places++;
                if (deep.Livable >= Lively) { alive++; if (pop.Silent) aliveSilent++; }
                string key = $"{state}{(inst.Occupancy != null ? " (nobody holds it)" : "")}";
                var spawns = pop.Silent ? new List<PoiSpawn>() : pop.Spawns;
                int t = spawns.Count(PoiFauna.Threat), v = spawns.Count(s => !PoiFauna.Threat(s) && !s.Species.Passive);
                var b = byState.GetValueOrDefault(key);
                byState[key] = (b.Places + 1, b.Threats + t, b.Vermin + v);
                if (pop.Silent) { silent++; continue; }
                if (spawns.Count > 0) withSomething++;
                if (pop.Clash != null) clashes++;
                Dictionary<int, int> hops = PoiFauna.Hops(plan);
                var rooms = plan.Rooms.Where(r => inst.Layout.Modules[r.Index].Kind != ModuleKind.Outdoor).ToList();
                int Threats(PoiRoom r) => spawns.Count(s => PoiFauna.Threat(s) && s.Route == null && s.Room == r.Index);
                foreach (PoiRoom r in rooms)
                {
                    int n = Threats(r);
                    int h = hops.GetValueOrDefault(r.Index, 99);
                    if (r.Level >= 1) { deepT += n; deepR++; } // off the way in's storey, down or up (E7)
                    else if (h <= 1) { nearT += n; nearR++; }
                    else { groundT += n; groundR++; }
                    if (r.Kind == RoomKind.Entrance && n > 0 && rooms.Count > 2 && !spawns.Any(s => s.Room == r.Index && (s.Species.Husk || s.Species.Corrupted || s.Nest >= 0))) gateLoud++;
                }
                // Every level below ground has its monster (where a level has a dark room for one).
                foreach (int d in rooms.Where(r => r.Depth >= 1).Select(r => r.Depth).Distinct())
                {
                    levels++;
                    if (rooms.Any(r => r.Depth == d && Threats(r) > 0) || spawns.Any(s => s.Route != null && PoiFauna.Threat(s) && rooms.Find(r => r.Index == s.Room)?.Depth == d)) levelsHeld++;
                }
                if (rooms.Count >= 5)
                {
                    quietOf++;
                    if (rooms.Count(r => Threats(r) == 0) >= rooms.Count * 0.2f) quietOk++;
                }
                // Loot worth having: something on the way to it.
                foreach (LootCache c in inst.Caches.Where(c => !c.PickedOver && (c.Tier >= 2 || c.InVault)))
                {
                    if (inst.Occupancy?.Main == Occupant.Empty) break;
                    guardedOf++;
                    var near = new HashSet<int> { c.Module };
                    foreach (Link l in inst.Layout.Links) { if (l.A == c.Module) near.Add(l.B); if (l.B == c.Module) near.Add(l.A); }
                    if (spawns.Any(s => PoiFauna.Threat(s) && near.Contains(s.Room))) guarded++;
                }
                if (inst.Occupancy == null && state == PoiState.Abandoned && inst.Rarity == PoiGenerator.Gen.Rarity.Common) { threats += t; 
                floor += rooms.Sum(r => inst.Layout.Modules[r.Index].Cells.Count(c => c.Y == inst.Layout.Modules[r.Index].Min.Y)); }
            }
        }
        foreach (var (k, b) in byState.OrderBy(kv => kv.Key)) GD.Print($"    {k}: {b.Places} places, {b.Threats / (float)Math.Max(1, b.Places):F1} threats and {b.Vermin / (float)Math.Max(1, b.Places):F1} vermin a place");
        float near_ = nearT / Math.Max(1f, nearR), ground = groundT / Math.Max(1f, groundR), deep_ = deepT / Math.Max(1f, deepR);
        GD.Print($"    threats a room: by the way in {near_:F2}, further in on its storey {ground:F2}, off its storey (below ground or up) {deep_:F2}; {threats * 100f / Math.Max(1f, floor):F2} a 100 m2 of floor in ordinary abandoned places");
        Check(threats * 100f / Math.Max(1f, floor) is > 0.6f and < 1.5f, $"ordinary places are held at 0.8 to 1.2 threats a 100 m2 of floor (place-patterns E2): {threats * 100f / Math.Max(1f, floor):F2}");
        Check(alive > 0 && aliveSilent == 0, $"aliveness follows the world: no place is silent on a world livable to {Lively} or more ({aliveSilent} of {alive}), {silent - aliveSilent} of {places - alive} on poorer ones");
        Check(withSomething == places - silent, $"every place that isn't silent has something in it: {withSomething} of {places - silent}");
        Check(deep_ >= near_ * 1.5f && deep_ > ground, $"encounters build further in, down or up: {near_:F2} a room by the way in, {ground:F2} further in on its storey, {deep_:F2} off it");
        Check(levels > 20 && levelsHeld >= levels * 0.9f, $"the dark has its monsters: {levelsHeld} of {levels} levels below ground have one");
        Check(gateLoud == 0, $"the way in is quiet: {gateLoud} places have something waiting in it");
        Check(quietOf > 20 && quietOk >= quietOf * 0.9f, $"one room in five is quiet: {quietOk} of {quietOf} places of five rooms or more");
        Check(guardedOf == 0 || guarded >= guardedOf * 0.8f, $"loot worth having is guarded: {guarded} of {guardedOf} good caches have something in or next to their room");
        Check(clashes > 0, $"mixed encounters: an armed group against a nest in {clashes} places");
    }

    /// <summary>Spawned into a place's own blocks and furniture: nothing inside anything; and with you at the way in, nothing in view, beside or behind you.</summary>
    void Solids()
    {
        GD.Print("-- fair spawning --");
        var families = Applicable().Where(f => f.Tags.Contains("underground") || _rng.Next(3) == 0).ToList();
        Decor decor = Decor.Shared;
        int made = 0, inside = 0, dropped = 0, seen = 0, places = 0, fairMade = 0, waited = 0, left = 0;
        string example = "", seenExample = "";
        for (int w = 0; w < 3; w++)
        {
            WorldLife life = Fresh(out _);
            var deep = new PlaceFauna.Deep(life, null, 1f);
            for (int i = 0; i < 6; i++)
            {
                FamilyDef f = families[_rng.Next(families.Count)];
                PoiInstance inst = Place(f, PoiState.Abandoned);
                PlaceMemory m = Memory(inst);
                m.Rooms = decor?.Plan(m);
                for (int pass = 0; pass < 2; pass++)
                {
                    PoiPopulation pop = PlaceFauna.Plan(m, deep).Population;
                    if (pop.Silent) continue;
                    places++;
                    var terrain = new Wildlife.Terrain((x, z) => -50f, 64f);
                    var sim = new WildSim(_data, terrain, new Wildlife.NavGrid(terrain.HalfSize, 3f)) { Arms = Arming.Bare };
                    BlockSpace space = PlaceFauna.SpaceOf(m);
                    Func<Vector3, bool> fair = null;
                    Vector3 eye = default, look = default;
                    if (pass == 1)
                    {
                        // You at the way in, looking in.
                        PoiGenerator.Gen.Int3 gate = inst.Layout.EntranceCell;
                        eye = new Vector3(gate.X + 0.5f, gate.Y + 1.6f, gate.Z + 0.5f);
                        PlacedModule first = inst.Layout.Modules.FirstOrDefault(mm => mm.Kind != ModuleKind.Outdoor && mm.Kind != ModuleKind.Entrance) ?? inst.Layout.Modules[0];
                        look = new Vector3((first.Min.X + first.Max.X) * 0.5f, eye.Y, (first.Min.Z + first.Max.Z) * 0.5f) - eye;
                        look = look.LengthSquared() > 0.01f ? look.Normalized() : Vector3.Forward;
                        fair = PlaceFauna.Fair(deep, new PlaceFauna.Deep.Sight(new[] { new PlaceFauna.Deep.Viewer(eye, look) }, []), null, Vector3.Zero, space);
                    }
                    int planned = pop.Spawns.Count;
                    List<Creature> cs = PoiFauna.Spawn(sim, pop, space, fair);
                    foreach (Creature c in cs)
                    {
                        if (c.Removed) { dropped++; continue; }
                        made++;
                        if (pass == 1) fairMade++;
                        if (!c.InWalls && Interpenetration.Inside(sim, c) && inside++ == 0) example = $"; e.g. a {c.Species.CommonName} at {c.Position} in {f.Id}";
                        if (pass == 1 && !c.InWalls && !PlaceFauna.Unseen(eye, look, MathF.Cos(Mathf.DegToRad(_data.Spawning.ViewConeDegrees)), _data.Spawning.ViewDistance, _data.Spawning.CaveClearance, space, c.Position) && seen++ == 0)
                            seenExample = $"; e.g. a {c.Species.CommonName} {c.Position.DistanceTo(eye):F1} m off in {f.Id}";
                    }
                    if (pass == 1) { waited += pop.Deferred.Count; PoiFauna.PutDeferred(sim, pop, space, null); left += pop.Deferred.Count; }
                }
            }
        }
        Check(made > 100 && inside == 0, $"nothing starts inside a wall, floor, furniture or brick: {inside} of {made} in {places} places ({dropped} put down nowhere){example}");
        Check(fairMade > 30 && seen == 0 && left == 0, $"with you at the way in, nothing is put down in view, beside or behind you: {seen} of {fairMade}{seenExample}; {waited} waited until out of sight, none lost ({left})");
    }

    /// <summary>A place the growth took always has its Hollow beasts, in it and round it, however it is held and whatever it is (a camp too).</summary>
    void Hollows()
    {
        GD.Print("-- the growth's places --");
        var families = _lib.Families.Where(f => !WorldProfile.Unbuilt(f)).ToList();
        var camps = families.Where(f => f.Id.Contains("camp") || f.Tags.Contains("camp")).ToList();
        int places = 0, inside = 0, round = 0;
        string miss = "";
        for (int w = 0; w < 8; w++)
        {
            var given = new WorldRoll.Given();
            if (w % 2 == 0) given.Set(LayerKind.Flora, "hollow_overrun");
            WorldLife life = Fresh(out _, Arch, given);
            var deep = new PlaceFauna.Deep(life, null, (float)_rng.NextDouble());
            for (int i = 0; i < 10; i++)
            {
                FamilyDef f = i < 2 && camps.Count > 0 ? camps[_rng.Next(camps.Count)] : families[_rng.Next(families.Count)];
                // Held by nobody, or forced held by another as well: the growth's are always there.
                OccupancyRoll occ = i % 3 == 1 ? new OccupancyRoll(Occupant.Scavengers) : i % 3 == 2 ? new OccupancyRoll(Occupant.Nesters) : null;
                PoiInstance inst = Place(f, PoiState.Infested, occ);
                PlaceMemory m = Memory(inst);
                var plan = new PoiPlan();
                PlaceFauna.HoldersOf(inst.Occupancy, inst.State, inst.Townsfolk is { People.Count: > 0 }, life, plan);
                PoiPopulation pop = PlaceFauna.Plan(m, deep).Population;
                places++;
                int hollows = pop.Silent ? 0 : pop.Spawns.Count(s => s.Species.Corrupted && plan.Hollows.Any(h => s.Species.Id.StartsWith(h.Id, StringComparison.Ordinal)));
                if (hollows >= 2) inside++;
                else if (miss == "") miss = $"; e.g. {f.Id} held by {occ?.Main.ToString() ?? "the growth"}: {hollows} Hollows of {plan.Hollows.Count} kinds, {pop.Spawns.Count} spawns";
                var site = new PoiSite { Instance = inst, Family = f, Name = f.Id, State = inst.State, Occupancy = occ, Footprint = new TerrainDigging.Terrain.CellBox(new TerrainDigging.Terrain.Int3(-10, 0, -10), new TerrainDigging.Terrain.Int3(10, 0, 10)) };
                if (WildlifePatch.HauntsOf(new[] { site }, life).Any(h => h.Kinds.Count > 0 && h.Kinds.All(k => k.Corrupted) && h.Want >= 3)) round++;
            }
        }
        Check(inside == places, $"every place the growth took has Hollow beasts in it: {inside} of {places} (camps, and places others hold too){miss}");
        Check(round == places, $"and on the ground round it: {round} of {places} have a Hollows haunt");
    }

    /// <summary>Robots only where the world's old or current era was mid or high tech, and never of a low-tech make.</summary>
    void Robots_()
    {
        GD.Print("-- robots and the tech era --");
        int lowWorlds = 0, lowClean = 0, techWorlds = 0, clockwork = 0, techMachines = 0;
        var families = Applicable();
        string bad = "";
        for (int w = 0; w < 16; w++)
        {
            bool low = w % 2 == 0;
            var given = new WorldRoll.Given();
            if (w % 4 < 2) given.Set(LayerKind.Fall, "machine_uprising");
            WorldLife life = Fresh(out _, Arch, given, low ? 0 : _rng.Next(0, 3), low ? 0 : 2);
            var deep = new PlaceFauna.Deep(life, null, 1f);
            var all = new List<Species>(life.Fauna.Species);
            all.AddRange(life.Machines);
            all.AddRange(life.Cyborgs);
            all.AddRange(life.Dark);
            all.AddRange(life.Signature.Machines);
            all.AddRange(life.Signature.Kinds.Select(k => k.Species));
            foreach (Occupant o in new[] { Occupant.Machines, Occupant.Robots, Occupant.Guardians, Occupant.Cyborgs })
            {
                PoiPopulation pop = PlaceFauna.Plan(Memory(Place(families[_rng.Next(families.Count)], PoiState.Abandoned, new OccupancyRoll(o))), deep).Population;
                if (!pop.Silent) all.AddRange(pop.Spawns.Select(s => s.Species));
            }
            int machines = all.Count(s => s.Mechanical);
            if (low)
            {
                lowWorlds++;
                if (machines == 0) lowClean++;
                else if (bad == "") bad = $"; e.g. {string.Join(", ", all.Where(s => s.Mechanical).Select(s => s.CommonName).Distinct())}";
            }
            else
            {
                techWorlds++;
                techMachines += machines;
                clockwork += all.Count(s => s.Mechanical && (s.CommonName ?? "").Contains("clockwork"));
            }
        }
        Check(lowClean == lowWorlds, $"low-tech worlds (old and current era low) have no robots anywhere, nor machine-held places: {lowClean} of {lowWorlds}{bad}");
        Check(techMachines > 0 && clockwork == 0, $"mid and high-tech worlds have their machines ({techMachines} across {techWorlds} worlds), none of a clockwork make ({clockwork})");
    }

    /// <summary>Every place holds what its rolled occupant says, over places rolled from fresh worlds' own mixes.</summary>
    void Guides()
    {
        GD.Print("-- the occupant guides --");
        var families = Applicable();
        var fails = new Dictionary<string, int>();
        var counts = new Dictionary<string, int>();
        string example = "";
        for (int w = 0; w < 12; w++)
        {
            WorldLife life = Fresh(out WorldRoll roll, Arch);
            if (roll.Occupancy.Count == 0) continue;
            var deep = new PlaceFauna.Deep(life, null, (float)_rng.NextDouble());
            for (int i = 0; i < 20; i++)
            {
                FamilyDef f = families[_rng.Next(families.Count)];
                OccupancyRoll occ = OccupancyLayer.Roll(roll.Occupancy, f, Seed());
                PoiInstance inst = Place(f, PoiState.Abandoned, occ);
                PlaceFauna fauna = PlaceFauna.Plan(Memory(inst), deep);
                PoiPopulation pop = fauna.Population;
                PoiPlan plan = fauna.Rooms;
                var spawns = pop.Silent ? new List<PoiSpawn>() : pop.Spawns;
                bool Under(PoiSpawn s) => inst.Layout.Modules.FirstOrDefault(m => m.Index == s.Room) is { Storey: < 0 };
                // Off the way in's storey the dark has its own; those who keep a place clear keep the storeys they are on.
                bool FarIn(PoiSpawn s) => plan.Rooms.Find(r => r.Index == s.Room) is { Level: >= 1 };
                bool Theirs(PoiSpawn s) => plan.Kept?.Contains(s.Room) ?? true;
                int people = inst.Townsfolk?.People.Count ?? 0;
                string why = plan.Holder switch
                {
                    PlaceHolder.Empty => spawns.Any(s => PoiFauna.Threat(s) && !FarIn(s) && !s.Species.Husk) || pop.Nests.Count > 0 ? "more than vermin on the way in's storey" : null,
                    PlaceHolder.Nesters => spawns.Count(s => s.Role is DeepRole.Nester or DeepRole.DerelictNester) < 1 ? "no nesters" : null,
                    PlaceHolder.Beasts => spawns.Count(s => plan.Holders.Any(h => s.Species.Id.StartsWith(h.Id, StringComparison.Ordinal))) < 1 ? "none of its beasts" : null,
                    PlaceHolder.Machines => spawns.Count(s => s.Species.Mechanical) < 1 ? "no machines" : spawns.Any(s => PoiFauna.Threat(s) && !s.Species.Mechanical && Theirs(s)) ? "wild hunters among the machines" : null,
                    PlaceHolder.Husks => spawns.Count(s => s.Species.Husk) + pop.Masses.Count < 1 ? "no Husks" : null,
                    PlaceHolder.People => people < 1 && inst.Townsfolk != null ? "no people" : spawns.Any(s => PoiFauna.Threat(s) && !Under(s) && !s.Species.Husk && Theirs(s)) ? "wild hunters among the people" : null,
                    _ => null,
                };
                string code = occ.Main.ToString();
                counts[code] = counts.GetValueOrDefault(code) + 1;
                if (why != null)
                {
                    fails[code] = fails.GetValueOrDefault(code) + 1;
                    if (example == "") example = $"; e.g. {f.Id} held by {occ}: {why}";
                }
            }
        }
        int total = counts.Values.Sum(), bad = fails.Values.Sum();
        GD.Print($"    {string.Join(", ", counts.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value - fails.GetValueOrDefault(kv.Key)}/{kv.Value}"))}");
        Check(total > 150 && bad == 0, $"every place holds what its occupant says: {total - bad} of {total} places rolled from the worlds' own mixes{example}");
    }

    /// <summary>The most --people takes (its 18 places, three of them Markets): past it, the run ends naming the place and the step it was at.</summary>
    const double PeopleMinutes = 3;

    /// <summary>People in the rooms of their jobs where the place has them, and a guard up on the lookout.</summary>
    void People()
    {
        GD.Print("-- people where they'd be --");
        var settled = _lib.Families.Where(f => f.Tags.Contains("settlement") || f.Tags.Contains("civilian")).ToList();
        Decor decor = Decor.Shared;
        int towns = 0, eligible = 0, atWork = 0, lookouts = 0, twoGuards = 0;
        for (int w = 0; w < 3; w++)
        {
            WorldLife life = Fresh(out _);
            foreach (FamilyDef f in settled.OrderBy(_ => _rng.Next()).Take(6))
            {
                Backstop.Stage($"people where they'd be: world {w + 1}, {f.Id} laid out");
                PoiInstance inst = Place(f, PoiState.Active);
                PlaceMemory m = Memory(inst);
                string at = $"people where they'd be: world {w + 1}, {inst.Layout.Name} spawned {inst.SpawnSeed}";
                Backstop.Stage($"{at}: dressed (Decor.Plan)");
                m.Rooms = decor.Plan(m);
                Backstop.Stage($"{at}: its town (Town.For)");
                Town town = Town.For(m, new Slice.Player.FactionRecord(), Slice.Game.Seeds.Seed(default, m.Inst.SpawnSeed, Slice.Game.Roll.Town));
                if (town == null) continue;
                towns++;
                var roll = Rng.For(Seed(), "test");
                Backstop.Stage($"{at}: its people (Rehearse)");
                town.Rehearse(0f, 0.1f, _ => false, (p, i) =>
                {
                    PersonRole job = PeopleGenerator.RoleFor(p.Role, f.Tags.Contains("farm"), roll);
                    return (life.People.Person(Seed(), job, Occupancy.Friendly), job);
                }, (_, _) => { });
                Backstop.Stage($"{at}: its stations (Stations)");
                town.Stations();
                foreach (Town.Person p in town.People)
                    if (p.Job is not (PersonRole.Guard or PersonRole.Child) && Enumerable.Range(0, town.Spots.Count).Any(i => town.ForJob(p, i)))
                    {
                        eligible++;
                        if (town.ForJob(p, p.Spot)) atWork++;
                    }
                if (town.People.Count(p => p.Job == PersonRole.Guard || p.Role == "guard") >= 2) twoGuards++;
                lookouts += town.Lookouts;
            }
        }
        GD.Print($"    {towns} towns, {twoGuards} with two guards or more, {lookouts} lookouts posted");
        Check(towns >= 6 && (eligible == 0 || atWork >= eligible * 0.8f), $"people start in the rooms of their jobs where the place has them: {atWork} of {eligible}");
    }
}
