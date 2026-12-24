using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What a place costs to stand up (a .quiet scene: its frame times are judged only in a quiet window). On a fresh world a place
/// of a random family, held by creatures (nesters or prowlers, from the run's seed), is seated near the start and the sleeper put
/// on the ground beyond its build radius: from there it is only a drawing. The build focus is then walked in at a walking pace
/// (moved by hand, printed; the costs measured from here): it stands up as a structure within the build radius, over frames with
/// no hitch, and its creatures and lair marks go in a few a frame. Up close the cubes near the eye are drawn in full and the rest
/// stay merged, and a merged cube splits back to a mesh a chunk when a block of it goes. And creature bodies stay in budget with the
/// world's biggest walker standing by the sleeper in its capsules.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceBuildCostTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class PlaceBuildCostTest : FocusScene
{
    /// <summary>Who holds it: creatures, the costly part of a place going in.</summary>
    static readonly Occupant[] Holders = { Occupant.Nesters, Occupant.Prowlers };
    /// <summary>The worst a frame may spend standing a place up as you walk to it, ms; how fast the focus walks in, m/s.</summary>
    const double Hitch = 8.0;
    const float Pace = 4f;
    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        var families = PlaceSeat.Seatable().Where(f => OccupancyLayer.Applies(f, PoiState.Abandoned) && f.StateWeights[(int)PoiState.Abandoned] > 0f).ToList();
        string family = Arg("family") ?? Pick(families).Id;
        Occupant occ = Pick(Holders);
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, World, family, PoiState.Abandoned, new OccupancyRoll(occ))) yield return x;
        (Game.Game game, Driver drive) = (seat.Game, seat.Drive);
        PoiPlaces places = game.Zone.Places;
        GD.Print($"-- a {family} held by {occ} --");
        PoiSite site = PlaceSeat.Wanted(game, family);
        Check(site != null, $"the {family} its start wanted stands");
        if (site == null) yield break;

        // Creature bodies in budget: the world's biggest walker set down 8 m from the sleeper by the bunker, where the wild already
        // is (printed), standing in its capsules a while.
        game.Survivor.PlaceOutside((game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in drive.UntilSettled()) yield return x;
        WildlifePatch w = game.Zone.Wildlife;
        w.Frozen = true;
        Wildlife.Species big = CreatureShotTest.Biggest(CreatureShotTest.FaunaOf(game));
        Vector3 ahead = game.Bunker.Ahead(8f);
        GD.Print($"  (set-up: a {big.CommonName} set down 8 m from the sleeper, held still)");
        Wildlife.Creature giant = w.Sim.Spawn(big, w.PatchLocal(game.Zone.Grounds.NaturalAt(ahead.X, ahead.Z)));
        foreach (int x in drive.Wait(10)) yield return x;
        game.Zone.Wildlife.Bodies.ResetWorst(); // (measured with it there: the world's loading before is not theirs)
        foreach (int x in drive.Wait(110)) yield return x;
        Check(game.Zone.Wildlife.Bodies.InUse > 0 && game.Zone.Wildlife.Bodies.WorstMs < 3.0, $"creature bodies stay in budget: worst tick {game.Zone.Wildlife.Bodies.WorstMs:F2} ms (under 3), {game.Zone.Wildlife.Bodies.MostParts} capsules at most, {game.Zone.Wildlife.Bodies.InUse} in use");
        w.Sim.Remove(giant);

        // On the ground beyond the reach places stand at (the build radius, as far as the detail setting takes it), toward where
        // the sleeper woke: from there it is a drawing only.
        float reach = places.BuildRadius * PlanetSurface.Terrain.DetailReach.StandScale;
        Vector3 centre = game.Zone.Planet.NearestCopy(new Vector3(site.Origin.X, site.Origin.Y, site.Origin.Z), game.Survivor.WorldFeet);
        Vector3 away = (game.Survivor.WorldFeet - centre) with { Y = 0f };
        away = away.LengthSquared() > 1f ? away.Normalized() : Vector3.Back;
        float from = reach + 40f;
        while (places.DistanceTo(site, centre + away * from) < reach + 40f) from += 10f;
        Vector3 stand = centre + away * from;
        game.Survivor.PlaceOutside((stand with { Y = game.Zone.Grounds.Natural(stand.X, stand.Z) + 0.3f }).ToNumerics());
        foreach (int x in drive.UntilSettled()) yield return x;
        // Stood already (seated within reach of the start), a place stays up out to where it is dropped: out past that first.
        if (places.PlaceOf(site) != null)
        {
            float drop = System.MathF.Max(places.DropRadius * PlanetSurface.Terrain.DetailReach.StandScale, reach + 140f) + 30f, gone = from;
            while (places.DistanceTo(site, centre + away * gone) < drop) gone += 10f;
            GD.Print($"  (TEST: the {family} stood already; out to {gone:F0} m until it is taken down, and back)");
            Vector3 beyond = centre + away * gone;
            game.Survivor.PlaceOutside((beyond with { Y = game.Zone.Grounds.Natural(beyond.X, beyond.Z) + 0.3f }).ToNumerics());
            for (int i = 0; i < 600 && places.PlaceOf(site) != null; i++) yield return 0;
            game.Survivor.PlaceOutside((stand with { Y = game.Zone.Grounds.Natural(stand.X, stand.Z) + 0.3f }).ToNumerics());
            foreach (int x in drive.UntilSettled()) yield return x;
        }
        Node3D far = null;
        for (int i = 0; i < 600 && (far = game.Zone.Pois.NodeOf(site)) == null; i++) yield return 0;
        Check(far != null && !far.GetChildren().OfType<CollisionObject3D>().Any() && places.PlaceOf(site) == null, $"the far drawing of the {family} {places.DistanceTo(site, game.Survivor.WorldFeet):F0} m off is only a drawing ({(far == null ? "none drawn" : $"{far.GetChildren().OfType<CollisionObject3D>().Count()} bodies on it")})");

        // The focus walked in at a walking pace (moved by hand: the costs are the place's, not the walker's).
        GD.Print($"  (TEST: the build focus walked in by hand at {Pace} m/s from {places.DistanceTo(site, stand):F0} m; the costs measured from here)");
        places.ResetWorst();
        TickJobs.Reset();
        places.StageWorst.Clear();
        var watch = Stopwatch.StartNew();
        int frames = 0;
        float d = from;
        var walker = new PlanetSurface.Terrain.TerrainStreamer.Interest[1];
        places.Points = () => { walker[0] = new(centre + away * d, PlanetSurface.Terrain.TerrainStreamer.Interest.Columns); return walker; };
        while (places.PlaceOf(site) is not { Ready: true } && frames < 60 * 90)
        {
            d = System.MathF.Max(places.BuildRadius * 0.5f, d - Pace / 60f);
            frames++;
            yield return 0;
        }
        Place p = places.PlaceOf(site);
        Check(p is { Ready: true }, $"it stands up as a structure as you walk within {reach:F0} m ({frames / 60f:F1} s of walking, {watch.Elapsed.TotalSeconds:F1} s; it stood {places.DistanceTo(site, centre + away * d):F0} m off)");
        if (p == null) yield break;
        Check(places.WorstFrameMs < Hitch, $"built over frames with no hitch: worst frame {places.WorstFrameMs:F1} ms of building (under {Hitch}), worst single step {places.WorstStepMs:F1} ms ({string.Join(", ", places.StageWorst.Select(kv => $"{kv.Key} {kv.Value:F1}"))}; budget {places.BudgetMs} ms a frame)");
        for (int i = 0; i < 240; i++) yield return 0; // the creatures and lair marks go in over these frames
        DeepSite deep = p.Memory.Fauna?.Site;
        Check(deep != null && deep.Sim.Creatures.Count > 0 && deep.WorstViewMs < Hitch, $"its {deep?.Sim.Creatures.Count} creatures and lair marks go in a few a frame: worst {deep?.WorstViewMs:F1} ms a frame ({deep?.WorstViewNote ?? "no creature site stood"})");
        GD.Print($"  (slow steps: {string.Join("; ", places.SlowSteps.Select(s => $"{s.Stage} {s.Ms:F1}{(s.Collected ? " (a garbage collection)" : "")}"))}; a step can hold a wait for its worker: {TickJobs.Waits} ticks waited, the longest {TickJobs.WorstMs:F1} ms for {TickJobs.WorstFor})");

        // Up close the place is drawn in full, and the merged cubes give way to it there and nowhere else: the eye at its way in.
        Vector3 eye = p.WorldOf(p.Inst.Layout.EntranceCell, 1.6f);
        places.Eye = () => eye;
        for (int i = 0; i < 180 && p.NearGroups == 0; i++) yield return 0;
        Check(p.NearGroups > 0 && (p.NearGroups < p.Groups || p.Groups <= 8), $"the cubes near the eye are drawn in full ({p.NearGroups} of {p.Groups}), the rest stay merged (a place of 8 cubes or fewer may be all near)");
        foreach (int x in drive.Wait(90)) yield return x; // the near cubes' dissolve over the merged drawing (0.45 s)
        // A cube drawn as one mesh (Place.MergeCubes) splits back to a mesh a chunk when a block of it goes: the block is gone from the drawing, the rest drawn as it was.
        if (!Place.MergeCubes) Fail("cubes are drawn merged (Place.MergeCubes is off)");
        else if (p.MergedCubeWithBlock() is not var (key, cell)) Fail($"a merged near cube of the {family} with a floor of its own to break ({p.MergedGroups} merged of {p.NearGroups} near)");
        else
        {
            var (_, _, before) = p.CubeDrawing(key);
            p.Inst.Blocks.Set(cell, Block.Air);
            p.Remesh(new[] { cell });
            var (merged, chunks, after) = p.CubeDrawing(key);
            Check(!merged && chunks > 0 && after > 0 && after != before && System.Math.Abs(after - before) < 64, $"a merged cube splits back to a mesh a chunk when a block of it goes ({chunks} chunk meshes; {before} triangles before, {after} after)");
        }
        places.Eye = null;

        game.QueueFree();
        yield return 0;
    }
}
