using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using Slice.Surface;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The suit's ore scanner (DepositFinder), asked at places all over a fresh world, as a sleeper flying over it asks: it builds none of the
/// ground under deposits nobody has dug; every deposit it shows holds ore of its kind, those beside and under places too; one dug to
/// its last cell of ore is still shown, and dug out it is not.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/OreScanTest.tscn [-Extra '--seed=N','--type=KIND']
/// </summary>
public partial class OreScanTest : FocusScene
{
    const int Reach = 6;
    const float Within = 600f;

    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(Play.Game);
        SurfaceZone zone = Play.Game.Zone;
        foreach (int x in Play.Drive.Wait(120)) yield return x;

        // Asked from places all over the world, in one tick, so nothing else of the game comes between.
        var from = Enumerable.Range(0, 40).Select(_ => zone.Grounds.NaturalAt((float)(Rolled.NextDouble() * zone.Planet.Width), (float)(Rolled.NextDouble() * zone.Planet.Height))).ToList();
        var shown = new Dictionary<(DepositKind Kind, Int3 Cell), Vector3>();
        int chunks = zone.Planet.Terrain.Store.Base.Count, asked = 0;
        double worst = 0;
        foreach (Vector3 p in from)
        {
            long t = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (DepositKind kind in DepositFinder.Kinds)
            {
                asked++;
                if (DepositFinder.Nearest(zone, kind, p, Within) is Vector3 at) shown[(kind, Int3.Floor(at.ToNumerics()))] = at;
            }
            worst = Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        int built = zone.Planet.Terrain.Store.Base.Count - chunks;
        if (shown.Count == 0) { new Wanted("deposit the scanner shows").Lacked(World.ToString()); yield break; }
        Check(built < shown.Count, $"looking for ore over ground nobody has dug builds none of it: {built} chunks built for {shown.Count} deposits, asked {asked} times from {from.Count} places ({worst:F1} ms at worst from one)");

        // No two of the world's deposits lie in one another's ore: the first laid would own it all.
        List<Deposit> all = zone.Planet.Map.Deposits.All().ToList();
        int shared = 0;
        double nearest = double.MaxValue;
        foreach (Deposit a in all)
        foreach (Deposit b in zone.Planet.Map.Deposits.InRect(a.X - 1, a.Y - 1, a.X + 1, a.Y + 1))
        {
            if (a == b) continue;
            double dx = Mathx.WrapDelta(a.X - b.X, zone.Planet.Width), dz = Mathx.WrapDelta(a.Y - b.Y, zone.Planet.Height), gap = Math.Sqrt(dx * dx + dz * dz) - PlanetTerrainSource.OreRadius(a) - PlanetTerrainSource.OreRadius(b);
            nearest = Math.Min(nearest, gap);
            if (gap < 0) shared++;
        }
        Check(shared == 0, $"no deposit lies in another's ore: {shared / 2} pairs of {all.Count} do, the nearest two {nearest:F1} m apart");

        // What it shows is really there: every one of those, and every one it would show beside or under a place, whose rooms are cut into the ground.
        var beside = new Dictionary<(DepositKind Kind, Int3 Cell), Vector3>();
        foreach (Deposit d in zone.Planet.Map.Deposits.InRect(0, 0, zone.Planet.Width, zone.Planet.Height))
        {
            zone.Planet.Source.OreCentre(d, out double ox, out double oy, out double oz);
            var at = new Vector3((float)ox, (float)oy, (float)oz);
            float ground = zone.Grounds.Natural(at.X, at.Z);
            if (ground <= 0.5f || ground - at.Y > DepositFinder.MaxDepth) continue;
            if (zone.Planet.Pois.Any(p => new Vector2(p.Origin.X - at.X, p.Origin.Z - at.Z).Length() < 60f)) beside[(d.Kind, Int3.Floor(at.ToNumerics()))] = at;
        }
        GD.Print($"  ({shown.Count} deposits shown; {beside.Count} within 60 m of a place)");
        var none = new List<string>();
        int fewest = int.MaxValue, looked = 0;
        foreach (var ((kind, cell), at) in shown.Concat(beside).DistinctBy(e => e.Key))
        {
            int n = Ore(zone, kind, at).Count;
            fewest = Math.Min(fewest, n);
            if (n == 0)
            {
                var poi = zone.Planet.Pois.OrderBy(p => new Vector2(p.Origin.X - at.X, p.Origin.Z - at.Z).Length()).First();
                none.Add($"{kind} at {at}, {zone.Grounds.Natural(at.X, at.Z) - at.Y:F1} m down, {new Vector2(poi.Origin.X - at.X, poi.Origin.Z - at.Z).Length():F0} m from {poi.Name}, its middle {zone.Grounds.Material(cell)}");
            }
            if (++looked % 4 == 0) yield return 0;
        }
        foreach (string s in none.Take(12)) GD.Print($"  (no ore: {s})");
        Check(none.Count == 0, $"every deposit the scanner shows, beside a place or not, holds ore of its kind: {looked} looked at, the least {fewest} cells, {none.Count} with none");

        // One dug by hand: set-up, printed. All of its ore but the cell farthest from its middle, then that one.
        var ((mine, _), here) = shown.First(e => Ore(zone, e.Key.Kind, e.Value).Count > 1);
        List<Int3> ore = Ore(zone, mine, here);
        Int3 last = ore.MaxBy(c => (new Vector3(c.X, c.Y, c.Z) - here).LengthSquared());
        bool Shows() => DepositFinder.Nearest(zone, mine, zone.Grounds.NaturalAt(here.X, here.Z), Within) is Vector3 at && zone.Planet.NearestCopy(at, here).DistanceTo(here) < 1f;
        bool before = Shows();
        zone.Edits.DigCells(ore.Where(c => c != last).ToList());
        bool one = Shows();
        zone.Edits.DigCells(new List<Int3> { last });
        bool gone = Shows();
        GD.Print($"  (set-up: the {mine} deposit at {here} dug out, {ore.Count} cells, the last of them {last})");
        Check(before && one, $"a deposit dug to its last cell of ore is still shown (before {before}, with one cell left {one})");
        Check(!gone, $"and dug out, it isn't (shown {gone})");
        Play.Game.QueueFree();
        yield return 0;
    }

    /// <summary>The cells of a deposit's own ore still in the ground round its middle.</summary>
    static List<Int3> Ore(SurfaceZone zone, DepositKind kind, Vector3 at)
    {
        Int3 mid = Int3.Floor(at.ToNumerics());
        var cells = new List<Int3>();
        for (int y = -Reach; y <= Reach; y++)
        for (int z = -Reach; z <= Reach; z++)
        for (int x = -Reach; x <= Reach; x++)
        {
            var cell = new Int3(mid.X + x, mid.Y + y, mid.Z + z);
            if (zone.Grounds.Material(cell) == CellMaterial.Ore && zone.Planet.Source.OreKindAt(cell) == kind) cells.Add(cell);
        }
        return cells;
    }
}
