using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Wildlife;
using NavGrid = PoiGenerator.Gen.NavGrid;
using PInt3 = PoiGenerator.Gen.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A search over a place's floor asks of a step only where its answer can still change what it finds (T4.10, the city's long wait: a
/// furnished tower's flood took 0.3 to 1.8 s, a body tried past the furniture at every step from both its ends). City buildings of each
/// kind are laid on lots as the city lays them, furnished as in play, and their floors searched as a town does: the cells reached, the
/// tree back from each, the ways between them and whether one is reached at all are what a search that asks of every step finds, cell
/// for cell, and the flood asks of no step that leads back to where it has been.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/TownFloorTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class TownFloorTest : Node
{
    const int WatchdogMinutes = 6;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        WorldChoice run = WorldChoice.Tested;
        GD.Print($"(the run's world: --seed={run.Seed} --type={run.Kind} rolls these places again)");
        Backstop.Limit(WatchdogMinutes);
        try { Floors(); }
        catch (Exception e) { Check(false, $"the test threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    static CityLot Lot(string kind, Random rng) => kind switch
    {
        "tower" => new CityLot(kind, rng.Next(17, 19), 17, rng.Next(8, 31), rng.Next(1 << 12), (float)rng.NextDouble()),
        "midrise" => new CityLot(kind, rng.Next(12, 16), 17, rng.Next(4, 9), rng.Next(1 << 12), (float)rng.NextDouble()),
        "terrace" => new CityLot(kind, new[] { 9, 10, 13, 14, 17 }[rng.Next(5)], 17, rng.Next(2, 4), rng.Next(1 << 12), (float)rng.NextDouble()),
        "house" => new CityLot(kind, rng.Next(10, 13), 17, rng.Next(1, 3), rng.Next(1 << 12), (float)rng.NextDouble()),
        "police" or "fire" => new CityLot(kind, rng.Next(15, 21), 17, 2, rng.Next(1 << 12), (float)rng.NextDouble()),
        "works" => new CityLot(kind, rng.Next(17, 21), 17, 1, rng.Next(1 << 12), (float)rng.NextDouble()),
        _ => new CityLot(kind, 34, 34, 1, rng.Next(1 << 12), (float)rng.NextDouble()),
    };

    void Floors()
    {
        PoiLibrary lib = WorldChoice.Library;
        Decor decor = Decor.Shared;
        Random rng = Rolls.Of("the city's floors");
        string[] kinds = { "tower", "tower", "tower", "tower", "midrise", "midrise", "midrise", "terrace", "house", "works", "police", "civic", "station", "school", "university" };
        int places = 0, towers = 0, cells = 0, ways = 0, none = 0, unlaid = 0;
        double before = 0, after = 0;
        var differ = new List<string>();
        var back = new List<string>();
        var beside = new List<PartSet.Box>();
        foreach (string kind in kinds)
        {
            FamilyDef family = lib.Family("city_" + kind);
            Layout layout = PoiFactory.TryLayout(lib, family, rng.Next(family.Variants.Count), family.Rarity, (ulong)rng.NextInt64(), new LayoutHints((Dir)Dirs.Horizontal[rng.Next(4)], (TechLevel)rng.Next(3), Lot(kind, rng)), out _);
            if (layout == null) { unlaid++; continue; }
            PoiInstance inst = PoiFactory.Spawn(lib, layout, rng.Next(3) == 0 ? PoiState.Ruined : PoiState.Abandoned, (ulong)rng.NextInt64());
            NavGrid now = Grid(decor, inst, out PartSet parts), all = Grid(decor, inst, out _); // (one apiece: a set of parts remembers what it has been asked)
            PInt3? from = inst.Layout.Doorways.SelectMany(d => d.Cells).Append(inst.Layout.EntranceCell).Where(all.Standable).Select(c => (PInt3?)c).FirstOrDefault();
            if (from is not { } start) { unlaid++; continue; }

            beside.AddRange(parts.All);
            int asked = 0, led = 0;
            Func<PInt3, PInt3, bool> passes = now.Passes;
            now.Passes = (a, b) => { asked++; bool ok = passes(a, b); if (ok) led++; return ok; };
            long t0 = Stopwatch.GetTimestamp();
            HashSet<PInt3> reach = now.Reachable(start);
            double took = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            now.Passes = passes;
            t0 = Stopwatch.GetTimestamp();
            var (reached, tree) = Flood(all, start);
            double every = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            places++;
            if (kind == "tower") towers++;
            cells += reached.Count;
            before += every;
            after += took;
            GD.Print($"  ({kind}, {inst.State}: {reached.Count} cells; asked of every step {every:F0} ms, as it is {took:F0} ms, {asked} steps asked of, {led} led on)");
            if (led > Math.Max(0, reach.Count - 1)) back.Add($"{kind}: {led} steps led on, to {reach.Count} cells");

            if (!reach.SetEquals(reached)) differ.Add($"{kind}: {reach.Count} cells reached, not {reached.Count}");
            Dictionary<PInt3, PInt3> root = now.Tree(start);
            if (root.Count != tree.Count || tree.Any(t => !root.TryGetValue(t.Key, out PInt3 p) || p != t.Value)) differ.Add($"{kind}: another tree");
            // Ways between cells of it, and whether a cell is reached at all: some of it, some cut off from it.
            PInt3[] on = reached.OrderBy(c => (c.X, c.Y, c.Z)).ToArray();
            PInt3[] off = Cells(inst.Layout.Occupied).Where(c => !reached.Contains(c) && all.Standable(c)).Take(400).ToArray();
            for (int k = 0; k < 24; k++)
            {
                PInt3 a = on[rng.Next(on.Length)], b = k % 4 == 3 && off.Length > 0 ? off[rng.Next(off.Length)] : on[rng.Next(on.Length)];
                List<PInt3> way = now.FindPath(a, b), old = Path(all, a, b);
                ways++;
                if (old == null) none++;
                if ((way == null) != (old == null) || way != null && !way.SequenceEqual(old)) differ.Add($"{kind}: another way from {a} to {b} ({way?.Count.ToString() ?? "none"} cells, not {old?.Count.ToString() ?? "none"})");
                if (now.Reaches(a, new HashSet<PInt3> { b }) != Flood(all, a).Reached.Contains(b)) differ.Add($"{kind}: {b} reached from {a} by one and not the other");
                if (k >= 8 && reached.Count > 6000) break; // (a great tower's floods, one a way)
            }
        }
        GD.Print($"  ({places} buildings, {unlaid} not laid; {cells} cells of floor: {before:F0} ms asked of every step, {after:F0} ms as it is)");
        if (towers < 2 || places < 8 || ways <= none) Fail($"SET-UP MISS: {places} buildings laid, {towers} of them towers, {ways - none} ways between cells of them");
        Check(places > 0 && differ.Count == 0,
            $"a search over a building's floor finds the same cells by the same ways as one that asks of every step ({places} buildings, {cells} cells, {ways} ways, {none} of them no way{(differ.Count > 0 ? "; " + string.Join("; ", differ.Take(4)) : "")})");
        Check(places > 0 && back.Count == 0, $"and it asks of no step that leads back to where it has been ({back.Count} of {places} buildings' floods did{(back.Count > 0 ? "; " + string.Join("; ", back.Take(3)) : "")})");
        Standing(beside);
    }

    /// <summary>
    /// How far a standing body is from a part, against the nearest of points all along it (each no more than half their spacing from the
    /// truth): the parts of the buildings as they stand, and as many leant over and laid on another side.
    /// </summary>
    void Standing(List<PartSet.Box> parts)
    {
        const int Along = 400;
        Random rng = Rolls.Of("a body beside a part");
        float Off() => rng.NextSingle() * 2f - 1f;
        int upright = 0, leant = 0;
        float worst = 0f;
        string at = "";
        for (int k = 0; k < 3000; k++)
        {
            PartSet.Box box = parts[rng.Next(parts.Count)];
            if (k % 3 == 1) box = Turned(box, new Basis(new Vector3(Off(), Off(), Off()).Normalized(), Off() * Mathf.Pi));
            if (k % 3 == 2) box = Turned(box, new Basis(k % 2 == 0 ? Vector3.Right : Vector3.Back, Mathf.Pi / 2f) * new Basis(Vector3.Up, Off() * Mathf.Pi));
            if (k % 3 == 1) leant++; else upright++;
            float tall = 0.2f + rng.NextSingle() * 1.8f;
            Vector3 feet = box.Centre + new Vector3(Off() * (box.Half.X + 0.8f), Off() * (box.Half.Y + tall), Off() * (box.Half.Z + 0.8f)), head = feet + Vector3.Up * tall;
            float found = box.Distance(feet, head), nearest = float.MaxValue;
            for (int i = 0; i <= Along; i++) nearest = MathF.Min(nearest, box.Distance(feet.Lerp(head, i / (float)Along)));
            // (Never over the nearest of the points, nor further under it than the half step between two of them.)
            float out_ = MathF.Max(found - nearest, nearest - tall / Along * 0.5f - found);
            if (out_ > worst) { worst = out_; at = $", worst {out_ * 1000f:F2} mm out, {tall:F1} m tall beside a part {box.Half * 2f} m"; }
        }
        Check(upright > 1000 && leant > 500 && worst < 0.0006f, $"a standing body is as far from a part as the nearest of all its points ({upright} parts upright, {leant} leant over{at})");
    }

    static PartSet.Box Turned(PartSet.Box b, Basis by) => new(b.Centre, by * b.X, by * b.Y, by * b.Z, b.Half, b.Owner);

    static IEnumerable<PInt3> Cells(CellMask of)
    {
        for (int y = of.Min.Y; y < of.Min.Y + of.Size.Y; y++)
            for (int z = of.Min.Z; z < of.Min.Z + of.Size.Z; z++)
                for (int x = of.Min.X; x < of.Min.X + of.Size.X; x++)
                    if (of[new PInt3(x, y, z)]) yield return new PInt3(x, y, z);
    }

    /// <summary>The floor a building's people walk, furnished as in play (<see cref="Place.FootNavOf"/>).</summary>
    static NavGrid Grid(Decor decor, PoiInstance inst, out PartSet parts)
    {
        var memory = new PlaceMemory(new PoiSite { Instance = inst, Family = inst.Family, Name = inst.Family.Id });
        memory.Rooms = decor.Plan(memory);
        parts = PlaceParts.Fixed(memory);
        return Place.FootNavOf(memory);
    }

    // ---- The searches as they were: every step asked of from both its ends (NavGrid.Neighbours) -----------------------------

    static (HashSet<PInt3> Reached, Dictionary<PInt3, PInt3> Tree) Flood(NavGrid nav, PInt3 start)
    {
        var seen = new HashSet<PInt3> { start };
        var from = new Dictionary<PInt3, PInt3> { [start] = start };
        var queue = new Queue<PInt3>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out PInt3 cur))
            foreach (PInt3 n in nav.Neighbours(cur))
                if (seen.Add(n)) { from[n] = cur; queue.Enqueue(n); }
        return (seen, from);
    }

    static List<PInt3> Path(NavGrid nav, PInt3 start, PInt3 goal)
    {
        var open = new PriorityQueue<PInt3, int>();
        var cost = new Dictionary<PInt3, int> { [start] = 0 };
        var from = new Dictionary<PInt3, PInt3>();
        open.Enqueue(start, start.Manhattan(goal));
        while (open.TryDequeue(out PInt3 cur, out _))
        {
            if (cur == goal)
            {
                var path = new List<PInt3> { cur };
                while (from.TryGetValue(cur, out PInt3 prev)) path.Add(cur = prev);
                path.Reverse();
                return path;
            }
            int c = cost[cur] + 1;
            foreach (PInt3 n in nav.Neighbours(cur))
            {
                if (cost.TryGetValue(n, out int old) && old <= c) continue;
                cost[n] = c;
                from[n] = cur;
                open.Enqueue(n, c + n.Manhattan(goal));
            }
        }
        return null;
    }
}
