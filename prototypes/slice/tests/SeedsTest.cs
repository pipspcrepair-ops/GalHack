using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The persistent rolls of the one seed helper (T3.1a), on a fresh world. Loot: two copies of one layout (a place's stocked caches as
/// laid out, rolled for its own spawn seed and for the next place's) hold different loot, and one copy asked again holds the same.
/// Drops: a creature's drops asked twice are the same, and the same once the wildlife patches move and carry it into a new patch.
/// Creatures held still (printed).
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/SeedsTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class SeedsTest : FocusScene
{
    /// <summary>Places built for their caches.</summary>
    const int Stocked = 6;
    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Quiet(game);
        Loot(game);
        foreach (int x in Drops(game)) yield return x;
        game.QueueFree();
        yield return 0;
    }

    /// <summary>Each stocked place's caches rolled for its own spawn seed, again, and for the next place's: a second copy of its layout.</summary>
    void Loot(Game.Game game)
    {
        WorldKey world = game.Worlds.WorldKeyOf(game.Zone);
        List<PoiInstance> places = Shuffled(game).Select(s => s.Instance).Where(i => i != null && i.Caches.Any(c => c.Items.Count > 0)).Take(Stocked).ToList();
        if (places.Count < 2) { new Wanted("two places with a stocked cache").Lacked($"{World}, {places.Count} found"); return; }
        int caches = 0, differ = 0;
        bool again = true;
        string shown = "";
        for (int k = 0; k < places.Count; k++)
        {
            PoiInstance inst = places[k];
            ulong copy = places[(k + 1) % places.Count].SpawnSeed;
            foreach (LootCache c in inst.Caches.Where(c => c.Items.Count > 0))
            {
                Bill Roll(ulong site) => PoiPlaces.CacheBill(world, site, inst, c, game.Zone.Data.Items, game.Zone.Data.Arms);
                Bill mine = Roll(inst.SpawnSeed), other = Roll(copy);
                again &= mine.Equals(Roll(inst.SpawnSeed));
                caches++;
                if (mine.Equals(other)) continue;
                differ++;
                if (shown == "") shown = $"the {inst.Family.Id}'s cache at {c.Cell}: {mine} against {other}";
            }
        }
        Check(again, $"{caches} caches of {places.Count} places, each asked again, hold the same loot");
        Check(differ > 0, $"two copies of one layout hold different loot: {differ} of {caches} caches differ ({(shown == "" ? "none" : shown)})");
    }

    /// <summary>The wildlife's creatures and their drops (asked twice), the patches moved, and each one carried across found by its kind and place.</summary>
    IEnumerable<int> Drops(Game.Game game)
    {
        WildlifePatch patch = game.Zone.Wildlife;
        Bill DropsOf(Creature c) => game.BodyDrops(game.Zone, c.Species, c.Born);
        IEnumerable<Creature> Standing() => patch.Patches.SelectMany(p => p.Sim.Creatures).Where(c => !c.Dead && !c.Removed && c.Species.Domestic == DomesticKind.None);
        var before = new List<(Creature C, Vector3 At, Bill Drops)>();
        bool twice = true;
        int asked = 0, carried = 0, kept = 0, swaps = 0;
        string lost = "";
        void Snapshot()
        {
            before.Clear();
            foreach (Creature c in Standing())
            {
                Bill drops = DropsOf(c);
                twice &= drops.Equals(DropsOf(c));
                asked++;
                before.Add((c, patch.WorldOf(c), drops));
            }
        }
        void Swapped()
        {
            swaps++;
            var now = Standing().ToList();
            var still = new HashSet<Creature>(now);
            foreach (var (was, at, drops) in before)
            {
                if (still.Contains(was)) continue;
                Creature next = now.FirstOrDefault(n => n.Species == was.Species && WildSim.Flat(patch.WorldOf(n) - at).Length() < 0.05f);
                if (next == null) continue;
                carried++;
                if (DropsOf(next).Equals(drops)) kept++;
                else if (lost == "") lost = $"; a {was.Species.CommonName} had {drops}, now {DropsOf(next)}";
            }
        }
        // A world with few creatures gets a ring of its own wild kinds round the sleeper, so some stand where the next patches reach.
        Vector3 from = game.Survivor.WorldFeet;
        List<Species> wild = patch.Fauna?.Species.Where(s => !s.Flies && s.Domestic == DomesticKind.None && s.Figure == null).ToList() ?? new();
        if (Standing().Count() < 12 && wild.Count > 0)
        {
            Vector3 here = patch.PatchLocal(from);
            float r = patch.Sim.Terrain.HalfSize * 0.45f;
            for (int i = 0; i < 12; i++)
                patch.Sim.Spawn(wild[i % wild.Count], here + new Vector3(Mathf.Cos(i * Mathf.Tau / 12f), 0f, Mathf.Sin(i * Mathf.Tau / 12f)) * r);
            GD.Print($"  (set-up: 12 of the world's {wild.Count} wild kinds put down {r:F0} m round the sleeper)");
        }
        patch.Swapped += Swapped;
        // The sleeper moved on, half a patch at a time, till creatures have come across.
        for (int move = 1; move <= 6 && carried < 3; move++)
        {
            Snapshot();
            Vector3 to = Play.FlatSpot(from, patch.Sim.Terrain.HalfSize * 0.75f * move, Rolled.Next(6));
            game.Survivor.PlaceOutside((to + Vector3.Up * 0.3f).ToNumerics());
            int swapped = swaps;
            for (int i = 0; i < 900 && swaps == swapped; i++)
            {
                yield return 0;
                patch.FinishFollowing();
            }
        }
        patch.Swapped -= Swapped;
        if (asked == 0) { new Wanted("creature in the wild").Lacked($"{World}"); yield break; }
        Check(twice, $"{asked} creatures' drops, each asked twice, are the same");
        Check(carried >= 1 && kept == carried, $"a creature's drops are the same once carried across a patch move: {kept} of {carried} carried kept them ({swaps} swaps{lost})");
    }
}
