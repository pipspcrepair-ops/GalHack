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
using PInt3 = PoiGenerator.Gen.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// People walk where there is floor, and use the rooms. Over fresh worlds every run (nothing
/// pinned), lived-in places (a coal power station's hall among them, held by squatters,
/// scavengers, cultists or keepers, and settlements as they stand) are dressed as in play and
/// their people walked through a day, a night and a morning: every person's feet stay within
/// 0.3 m of a floor, a stair or a ramp; no route crosses a piece of furniture or dressing, and no one's body is ever in one (its real shape); going
/// from one part of a place to another is done through a doorway; people go into rooms and come
/// out again, sleep in beds, sit on seats and stand at benches; and nobody is stuck on their way
/// for over 5 s. Then the place walked with the most doors that move has them moved 400 times
/// (<see cref="Churn"/>): its parts keep no more slots than they held parts, and answer as ever.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/TownWalkTest.tscn
/// </summary>
public partial class TownWalkTest : Node
{
    const int WatchdogMinutes = 9;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    /// <summary>The run's dice, from its world's seed: --seed=N --type=K rolls a failing run's worlds and places again. Told at the start.</summary>
    static readonly int RunSeed = (int)(Slice.Game.WorldChoice.Tested.Seed % int.MaxValue);
    readonly System.Random _rng = new(RunSeed);
    PoiLibrary _lib;
    WildlifeData _data;

    public override void _Ready()
    {
        GD.Print($"(run seed {RunSeed}, from the run's world: --seed={Slice.Game.WorldChoice.Tested.Seed} --type={Slice.Game.WorldChoice.Tested.Kind} rolls these worlds again)");
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        try
        {
            _lib = WorldChoice.Library;
            _data = DataFiles.LoadWildlife();
            Walks();
            Churn();
        }
        catch (Exception e) { Check(false, $"the test threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    ulong Seed() => (ulong)_rng.NextInt64();

    WorldRoll Roll(ulong seed, string arch)
    {
        WorldProfile profile = WorldProfile.Roll(seed, arch);
        if (!profile.Inhabited) profile = WorldProfile.Roll(seed ^ 0x5EED, arch, forcePopulation: 4);
        return WorldRoll.Roll(_lib, seed, arch, profile, null, (float)_rng.NextDouble());
    }

    static WorldConditions Conditions(WorldRoll roll, ulong seed)
    {
        WorldReading r = WorldReading.Of(roll);
        return new WorldConditions { Seed = seed, Alienness = 0.25f, Coreward = Math.Max(0f, roll.Depth), Bloom = r.HollowWorld, Stock = r.Stock, Working = r.Working, Ferals = r.Ferals, Predators = r.Predators, Density = r.Density, Mutagen = r.Mutagen };
    }

    static readonly Occupant[] Dwellers = { Occupant.Squatters, Occupant.Scavengers, Occupant.Cult, Occupant.Keepers };

    void Walks()
    {
        GD.Print("-- people in lived-in places --");
        Decor decor = Decor.Shared;
        Check(decor != null, "the dressing library loads");
        var held = _lib.Families.Where(f => OccupancyLayer.Applies(f, PoiState.Abandoned)).ToList();
        var settled = _lib.Families.Where(f => f.Tags.Contains("settlement")).ToList();
        int places = 0, people = 0, samples = 0, sunk = 0, routes = 0, crossing = 0, changes = 0, doorless = 0, ins = 0, outs = 0, slept = 0, sat = 0, worked = 0, stuck = 0, beds = 0, seats = 0;
        float worst = 0f, longest = 0f, deepest = 0f;
        int inParts = 0, walkParts = 0, walkSlots = 0;
        var inAt = new List<string>();
        var sunkAt = new List<string>();
        var crossAt = new List<string>();
        var doorAt = new List<string>();
        var stuckAt = new List<string>();
        for (int w = 0; w < 5 && _clock.Elapsed.TotalMinutes < 6; w++)
        {
            ulong seed = Seed();
            WorldRoll roll = Roll(seed, "Temperate");
            WorldLife life = Bestiary.Roll(_data, Conditions(roll, seed));
            var families = held.Where(f => f.Id == "coal_plant").Concat(held.OrderBy(_ => _rng.Next()).Take(5)).Select(f => (f, false))
                .Concat(settled.OrderBy(_ => _rng.Next()).Take(2).Select(f => (f, true))).ToList();
            foreach (var (f, settlement) in families)
            {
                PoiInstance inst;
                try
                {
                    Layout layout = PoiFactory.BuildLayout(_lib, f, 0, f.Rarity, Seed());
                    inst = settlement ? PoiFactory.Spawn(_lib, layout, PoiState.Active, Seed(), null, null)
                        : PoiFactory.Spawn(_lib, layout, PoiState.Abandoned, Seed(), null, new OccupancyRoll(Dwellers[_rng.Next(Dwellers.Length)]));
                }
                catch (Exception) { continue; }
                var memory = new PlaceMemory(new PoiSite { Instance = inst, Family = inst.Family, Name = inst.Family.Id });
                memory.Rooms = decor.Plan(memory);
                Town town = Town.For(memory, new Slice.Player.FactionRecord(), Slice.Game.Seeds.Seed(default, memory.Inst.SpawnSeed, Slice.Game.Roll.Town));
                if (town == null) continue;
                places++;
                beds += town.Spots.Count(s => s.Tag == "bed");
                seats += town.Spots.Count(s => s.Tag == "sit");
                // Which part of the place each cell is, and the doorways between them.
                var moduleOf = new Dictionary<PInt3, int>();
                var partsOf = new Dictionary<PInt3, HashSet<int>>();
                foreach (PlacedModule m in inst.Layout.Modules)
                    foreach (PInt3 c in m.Cells)
                    {
                        moduleOf.TryAdd(c, m.Index);
                        (partsOf.TryGetValue(c, out var s) ? s : partsOf[c] = new HashSet<int>()).Add(m.Index);
                    }
                var doors = new HashSet<PInt3>(inst.Layout.Doorways.SelectMany(d => d.Cells).Concat(inst.Layout.ExitCells));
                foreach (var (a, b) in RoomDecor.Openings(inst)) { doors.Add(a); doors.Add(b); }
                var rooms = new HashSet<int>(inst.Layout.Modules.Where(m => m.Kind == ModuleKind.Room).Select(m => m.Index));
                var last = new Dictionary<Town.Person, (int Module, float Since, Vector3 At, float Still, bool InRoom, bool WasIn)>();
                var used = new HashSet<Town.Person>();
                var roles = Rng.For(inst.SpawnSeed, "walk-test");
                town.Rehearse(300f, 0.1f, t => t >= 110f && t < 220f,
                    (p, i) =>
                    {
                        PersonRole job = PeopleGenerator.RoleFor(p.Role, f.Tags.Contains("farm"), roles);
                        return (life.People.Person(Hash.Of(inst.SpawnSeed, (ulong)i + 1), job, Occupancy.Friendly), job);
                    },
                    (p, t) =>
                    {
                        if (p.Asleep)
                        {
                            if (p.Asleep && used.Add(p)) slept++;
                            return;
                        }
                        samples++;
                        // Never in the furniture or the clutter (its real shape), but the seat or bed in use.
                        float into = town.InParts(p);
                        if (into > 0.01f) { inParts++; deepest = MathF.Max(deepest, into); if (inAt.Count < 3) inAt.Add($"{f.Id}: {p.Role} {into:F2} m in at {p.Pos.X:F2},{p.Pos.Y:F2},{p.Pos.Z:F2}, spot {p.Spot} {town.Spots[p.Spot].Tag}, left {p.Left}, step {p.Step}/{p.Path?.Count ?? -1}, seat {p.Seat}, {Town.HeightOf(p):F2} m tall, r {Town.RadiusOf(p):F2}"); }
                        float? g = town.Ground(p.Pos);
                        float off = g is float h ? MathF.Abs(h - p.Pos.Y) : 9f;
                        if (!p.Sitting && !(p.Slept > 0f) && !town.IntoSeat(p))
                        {
                            worst = MathF.Max(worst, MathF.Min(off, 9f));
                            if (off > 0.3f && sunk++ < 1000 && sunkAt.Count < 3)
                            {
                                var nav = Place.FootNavOf(memory);
                                int x = (int)MathF.Floor(p.Pos.X), z = (int)MathF.Floor(p.Pos.Z);
                                string col = string.Join(" ", Enumerable.Range(-2, 5).Select(dy => { var c = new PInt3(x, (int)MathF.Floor(p.Pos.Y) + dy, z); return $"{c.Y}:{inst.Blocks.Get(c).Type}{(nav.Standable(c) ? "*" : "")}{(memory.Rooms.Values.Any(r => r.Cells.Contains(c)) ? "D" : "")}"; }));
                                string to = p.Path != null && p.Step < p.Path.Count ? $"{p.Path[p.Step].X:F1},{p.Path[p.Step].Y:F1},{p.Path[p.Step].Z:F1} step {p.Step}/{p.Path.Count}" : "none";
                                sunkAt.Add($"{f.Id}: {p.Role} at {p.Pos.X:F1},{p.Pos.Y:F2},{p.Pos.Z:F1}, ground {(g is float gg ? gg.ToString("F2") : "none")} [{col}] heading {to}, spot {p.Spot} {town.Spots[p.Spot].Tag} {town.Spots[p.Spot].Cell}{(nav.Standable(town.Spots[p.Spot].Cell) ? " standable" : " not standable")}{(p.Spot < town.Data.Spots.Count ? " (place's own)" : " (furniture)")}, left {p.Left}{(p.Left >= 0 && p.Left < town.Spots.Count ? $" {town.Spots[p.Left].Tag} {town.Spots[p.Left].Cell}" : "")}, seat {p.Seat}, at {t:F1} s, {(p.Path is { Count: > 0 } path ? $"path from {path[0].X:F1},{path[0].Y:F1},{path[0].Z:F1}" : "no path")}");
                            }
                        }
                        PInt3 cell = new((int)MathF.Floor(p.Pos.X), (int)MathF.Floor(p.Pos.Y + 0.05f), (int)MathF.Floor(p.Pos.Z));
                        int module = moduleOf.TryGetValue(cell, out int mi) ? mi : moduleOf.TryGetValue(cell + PInt3.Up, out mi) ? mi : -1;
                        bool walking = p.Path != null && p.Step < p.Path.Count;
                        if (!last.TryGetValue(p, out var was)) was = (module, t, p.Pos, 0f, rooms.Contains(module), false);
                        bool inRoom = rooms.Contains(module);
                        bool wasIn = was.WasIn;
                        if (inRoom && !was.InRoom && module >= 0) { ins++; wasIn = true; }
                        if (!inRoom && was.InRoom && module >= 0 && wasIn) outs++;
                        float still = walking && (p.Pos - was.At).Length() < 0.02f ? was.Still + 0.1f : 0f;
                        if (still > 5f && was.Still <= 5f) { stuck++; if (stuckAt.Count < 3) stuckAt.Add($"{f.Id}: {p.Role} at {p.Pos.X:F2},{p.Pos.Y:F2},{p.Pos.Z:F2} heading {(p.Step < p.Path.Count ? p.Path[p.Step].ToString() : "-")} step {p.Step}/{p.Path.Count}, spot {p.Spot} {town.Spots[p.Spot].Tag}, left {p.Left}, seat {p.Seat}, up {p.GettingUp}, gap {(town.Parts != null ? town.Parts.Gap(p.Pos, Town.RadiusOf(p), Town.HeightOf(p)) : 9f):F2}, next gap {(town.Parts != null && p.Step < p.Path.Count ? town.Parts.Gap(p.Path[p.Step], Town.RadiusOf(p), Town.HeightOf(p)) : 9f):F2}, path {string.Join(" ", p.Path.Take(4).Select(q => $"{q.X:F2},{q.Z:F2}"))}{(p.Step < p.Path.Count && DoorWays.At(memory, new PInt3((int)MathF.Floor(p.Path[p.Step].X), (int)MathF.Floor(p.Path[p.Step].Y + 0.05f), (int)MathF.Floor(p.Path[p.Step].Z))) is { } dw ? $", door {dw.Index} open {dw.Open:F2} target {dw.Target:F2} jammed {dw.Jammed} lift {dw.Lift} gap {dw.Gap:F2}" : "")}"); }
                        longest = MathF.Max(longest, still);
                        last[p] = (module >= 0 ? module : was.Module, t, p.Pos, still, module >= 0 ? inRoom : was.InRoom, wasIn);
                        if (!walking && p.Spot < town.Spots.Count)
                        {
                            string tag = town.Spots[p.Spot].Tag;
                            if (p.Sitting && p.Spot >= town.Data.Spots.Count) sat++;
                            if (tag is "work" or "stall" && p.Spot >= town.Data.Spots.Count) worked++;
                        }
                    });
                people += town.People.Count;
                // (Its parts as the day left them, its doors moved as its people went through them; the place with the most doors that move is kept for Churn.)
                if (memory.Parts != null)
                {
                    walkParts += memory.Parts.Count;
                    walkSlots += memory.Parts.Slots;
                    int movable = DoorWays.Of(memory).Count(d => !d.Lift && !d.Jammed);
                    if (movable > _churnDoors) (_churn, _churnDoors, _churnName) = (memory, movable, f.Id);
                }
                foreach (var (a, b, path) in town.Routes)
                {
                    routes++;
                    var bad = town.Blocked(path, b, a).ToList();
                    // From one part of the place to another on the level: by a doorway, or where the two lie open to each other.
                    for (int k = 1; k < path.Count; k++)
                    {
                        PInt3 c0 = new((int)MathF.Floor(path[k - 1].X), (int)MathF.Floor(path[k - 1].Y + 0.05f), (int)MathF.Floor(path[k - 1].Z));
                        PInt3 c1 = new((int)MathF.Floor(path[k].X), (int)MathF.Floor(path[k].Y + 0.05f), (int)MathF.Floor(path[k].Z));
                        if (c0.Y != c1.Y || !partsOf.TryGetValue(c0, out var m0) || !partsOf.TryGetValue(c1, out var m1) || m0.Overlaps(m1)) continue;
                        changes++;
                        if (doors.Contains(c0) || doors.Contains(c1)) continue;
                        doorless++;
                        if (doorAt.Count < 3) doorAt.Add($"{f.Id}: spot {a} to {b}, from module {string.Join("/", m0)} at {c0} to {string.Join("/", m1)} at {c1}, {inst.Blocks.Get(c0).Type}/{inst.Blocks.Get(c1).Type}");
                    }
                    if (bad.Count > 0 && crossing++ < 1000 && crossAt.Count < 3) crossAt.Add($"{f.Id}: spot {a} ({town.Spots[a].Tag}) to {b} ({town.Spots[b].Tag}) through {bad[0]} ({(memory.Rooms.Values.Any(r => r.Cells.Contains(bad[0])) ? "a piece" : inst.Blocks.Get(bad[0]).Type.ToString())}, point {path.FindIndex(q => new PInt3((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y + 0.05f), (int)MathF.Floor(q.Z)) == bad[0])} of {path.Count})");
                }
            }
        }
        GD.Print($"  (their part sets as their days left them: {walkParts} parts held in {walkSlots} slots)");
        Check(places >= 8 && people > 0, $"{places} lived-in places walked, {people} people, {samples} steps watched ({beds} beds and {seats} seats furnished as spots)");
        Check(sunk == 0, $"every person's feet stay within 0.3 m of a floor, a stair or a ramp (worst {worst:F2} m; {sunk} steps off){(sunkAt.Count > 0 ? "; e.g. " + string.Join("; ", sunkAt) : "")}");
        Check(crossing == 0, $"no route crosses a piece of furniture or dressing ({routes} routes){(crossAt.Count > 0 ? "; e.g. " + string.Join("; ", crossAt) : "")}");
        Check(inParts == 0, $"no one's body is ever in a piece of furniture or clutter as it really stands ({inParts} steps in one, deepest {deepest:F2} m){(inAt.Count > 0 ? "; e.g. " + string.Join("; ", inAt) : "")}");
        Check(changes > 0 && doorless == 0, $"from one part of a place to another through a doorway ({changes} crossings, {doorless} not by a door){(doorAt.Count > 0 ? "; e.g. " + string.Join("; ", doorAt) : "")}");
        Check(ins > 0 && outs > 0, $"people go into rooms and come out again ({ins} in, {outs} out)");
        Check(slept > 0 && sat + worked > 0, $"and use them: {slept} slept in beds, {sat} steps sat on seats, {worked} steps at benches and counters");
        Check(stuck == 0, $"nobody is stuck on their way for over 5 s (longest {longest:F1} s){(stuckAt.Count > 0 ? "; e.g. " + string.Join("; ", stuckAt) : "")}");
    }

    /// <summary>The place walked with the most doors that move, its family, and how many (<see cref="Churn"/>).</summary>
    PlaceMemory _churn;
    string _churnName;
    int _churnDoors;

    /// <summary>
    /// A place's parts over many door moves (T4.10): the place walked with the most doors that move has each moved open and shut in
    /// turn, 400 moves in all, a frozen copy taken every 20 as a search on a worker asks for one; then three of its furniture blocks
    /// are made again and a dressed piece taken (every remover). The slots its set holds stay within the most parts it held at once,
    /// and a copy of it takes no more than one of the same parts built fresh; the set, its slots freed and taken again, answers as one built fresh from the same parts round
    /// every change; and a copy taken before more removals and reuse answers as it did when it was taken.
    /// </summary>
    void Churn()
    {
        GD.Print("-- a place's parts over many door moves --");
        if (_churn == null) { Fail("a walked place with a door that moves, to move its doors many times: SET-UP MISS, none of the places walked has one"); return; }
        PlaceMemory m = _churn;
        PartSet parts = m.Parts;
        List<DoorWay> doors = DoorWays.Of(m).Where(d => !d.Lift && !d.Jammed).ToList();
        var was = doors.ToDictionary(d => d, d => d.InParts);
        int slots0 = parts.Slots, most = parts.Count;
        GD.Print($"  {_churnName}: {doors.Count} doors that move; {parts.Count} parts held in {slots0} slots");
        (long Bytes, double Ms) Copy()
        {
            (long b, double ms) = (PartSet.CopiesBytes, PartSet.CopiesMs);
            parts.Frozen();
            return (PartSet.CopiesBytes - b, PartSet.CopiesMs - ms);
        }
        void Move(int k)
        {
            DoorWay d = doors[k % doors.Count];
            DoorWays.Put(parts, d, d.InParts > 0.5f ? 0f : 1f);
            most = Math.Max(most, parts.Count);
        }
        const int Moves = 400;
        var copies = new List<(long Bytes, double Ms)>();
        for (int k = 1; k <= Moves; k++)
        {
            Move(k);
            if (k % 20 == 0) copies.Add(Copy());
            if (k % 100 == 0) GD.Print($"  {k} door moves: {parts.Count} parts held in {parts.Slots} slots; a frozen copy {copies[^1].Bytes / 1024.0:F1} KiB, {copies[^1].Ms:F3} ms");
        }
        foreach (DoorWay d in doors) DoorWays.Put(parts, d, was[d]);
        most = Math.Max(most, parts.Count);
        // (A copy's bytes step with its map of cells' size, which grows by primes: it is weighed against a copy of the same parts in a set built fresh.)
        (long Bytes, double Ms) end = Copy(), built;
        {
            PartSet made = Fresh(parts);
            (long b, double ms) = (PartSet.CopiesBytes, PartSet.CopiesMs);
            made.Frozen();
            built = (PartSet.CopiesBytes - b, PartSet.CopiesMs - ms);
        }
        Check(parts.Slots <= Math.Max(slots0, most) && end.Bytes <= built.Bytes * 1.05,
            $"a place's part set frees the slots its doors' moves leave: {Moves} door moves in {_churnName} ({doors.Count} doors), {parts.Count} parts held in {parts.Slots} slots (from {slots0}, at most {most} parts held at once); a frozen copy {copies[0].Bytes / 1024.0:F1} KiB after 20 moves, {end.Bytes / 1024.0:F1} KiB after {Moves} and its doors put back, {built.Bytes / 1024.0:F1} KiB of the same parts built fresh");

        // Every remover: furniture blocks made again, a dressed piece taken. The cells round every change are asked.
        var near = new HashSet<PInt3>();
        void Round(Vector3 lo, Vector3 hi)
        {
            for (int x = (int)MathF.Floor(lo.X) - 2; x <= (int)MathF.Floor(hi.X) + 2; x++)
                for (int z = (int)MathF.Floor(lo.Z) - 2; z <= (int)MathF.Floor(hi.Z) + 2; z++)
                    near.Add(new PInt3(x, (int)MathF.Floor(lo.Y + 0.05f), z));
        }
        foreach (DoorWay d in doors)
            foreach (float open in new[] { 0f, 1f })
                foreach (var (lo, hi) in d.Leaves(open)) Round(lo, hi);
        List<PInt3> blocks = m.Inst.Blocks.Blocks().Where(t => BlockInfo.IsPart(t.Item2.Type)).Select(t => t.Item1).Take(3).ToList();
        foreach (PInt3 c in blocks) Round(new Vector3(c.X, c.Y, c.Z), new Vector3(c.X + 1, c.Y + 1, c.Z + 1));
        long piece = parts.All.Select(b => b.Owner).FirstOrDefault(o => (o >> 62 & 1) == 1);
        foreach (PartSet.Box b in parts.All.Where(b => b.Owner == piece && piece != 0)) Round(b.Lo, b.Hi);
        PlaceParts.Refresh(m, blocks);
        if (piece != 0) PlaceParts.Taken(m, (int)((piece & ~(1L << 62)) >> 24), (int)(piece & 0xFFFFFF));
        List<PInt3> cells = near.OrderBy(c => c.Y).ThenBy(c => c.Z).ThenBy(c => c.X).ToList();
        var (live, fresh) = (Answers(parts, cells), Answers(Fresh(parts), cells));
        int differ = Enumerable.Range(0, cells.Count).Count(i => live[i] != fresh[i]);
        int first = Enumerable.Range(0, cells.Count).FirstOrDefault(i => live[i] != fresh[i], -1);
        Check(cells.Count > 0 && differ == 0,
            $"a part set whose slots were freed and taken again answers as one built fresh from the same parts: {cells.Count} cells round {doors.Count} doors, {blocks.Count} furniture blocks made again and {(piece != 0 ? "a dressed piece" : "no dressed piece")} taken, {differ} answer otherwise{(first >= 0 ? $" (at {cells[first]}: {live[first]} against {fresh[first]})" : "")}; {parts.Count} parts held in {parts.Slots} slots");

        // A copy taken now, then more removals and reuse: the doors moved again 40 times and the blocks made again.
        PartSet still = parts.Frozen();
        Answer[] then = Answers(still, cells);
        for (int k = 1; k <= 40; k++) Move(k);
        PlaceParts.Refresh(m, blocks);
        foreach (DoorWay d in doors) DoorWays.Put(parts, d, was[d]);
        Answer[] now = Answers(still, cells);
        int moved = Enumerable.Range(0, cells.Count).Count(i => then[i] != now[i]);
        int at = Enumerable.Range(0, cells.Count).FirstOrDefault(i => then[i] != now[i], -1);
        Check(cells.Count > 0 && moved == 0,
            $"a frozen copy answers as the parts stood when it was taken, after removals and reuse: {cells.Count} cells asked before and after 40 door moves and {blocks.Count} blocks made again, {moved} answer otherwise{(at >= 0 ? $" (at {cells[at]}: {then[at]} then, {now[at]} now)" : "")}");
    }

    /// <summary>What a set says of a cell: whether a part is near and how far, at the cell's middle and the cells under and over it; a person's gap at its floor's middle; where a person and a small animal stand in it; and whether a person gets on to the next cell either way along the floor, and by how many turns.</summary>
    readonly record struct Answer(bool Under, bool Any, bool Over, float Below, float Distance, float Above, float Gap, Vector3? Spot, Vector3? Small, bool StepX, int ViasX, bool StepZ, int ViasZ);

    static Answer[] Answers(PartSet s, List<PInt3> cells)
    {
        const float R = PlaceParts.PersonRadius, H = PlaceParts.PersonHeight;
        var all = new Answer[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            PInt3 c = cells[i];
            var mid = new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);
            var feet = new Vector3(c.X + 0.5f, c.Y, c.Z + 0.5f);
            Vector3 from = s.Spot(c.X, c.Y, c.Z, c.Y, R, H) ?? feet;
            (bool, int) Step(int dx, int dz)
            {
                var to = s.Spot(c.X + dx, c.Y, c.Z + dz, c.Y, R, H) ?? new Vector3(c.X + dx + 0.5f, c.Y, c.Z + dz + 0.5f);
                bool ok = s.Link(new Vector3I(c.X, c.Y, c.Z), from, new Vector3I(c.X + dx, c.Y, c.Z + dz), to, R, H, null, 0f, out Vector3[] vias);
                return (ok, vias.Length);
            }
            var (sx, vx) = Step(1, 0);
            var (sz, vz) = Step(0, 1);
            all[i] = new Answer(s.Any(mid + Vector3.Down), s.Any(mid), s.Any(mid + Vector3.Up), s.Distance(mid + Vector3.Down), s.Distance(mid), s.Distance(mid + Vector3.Up),
                s.Gap(feet, R, H), s.Spot(c.X, c.Y, c.Z, c.Y, R, H), s.Spot(c.X, c.Y, c.Z, c.Y, 0.15f, 0.4f), sx, vx, sz, vz);
        }
        return all;
    }

    /// <summary>A set built fresh from another's parts, in the order of its slots.</summary>
    static PartSet Fresh(PartSet s)
    {
        var fresh = new PartSet();
        foreach (PartSet.Box b in s.All) fresh.Add(b.Centre, b.X, b.Y, b.Z, b.Half, b.Owner);
        return fresh;
    }
}
