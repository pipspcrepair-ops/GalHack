using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GalHack.Stars;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The system tree of anchors and the keys made from it (T3.1a), on the run's world. The tree: every body of the start system and
/// of the systems round it has an anchor of its own, under its system's root and its parent's, with the layers its kind has. The
/// keys: the start system's bodies' list reordered, and a companion star and a gap site added to its tree, every world in play keeps
/// its key, its rolls and its chart key. A structure's cabin: the Skiff's cabin keeps its key as it climbs off the ground and into
/// orbit, and on disk the sleeper is in it and the Skiff in orbit, each under its world's key.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/AnchorTest.tscn [-Extra '--seed=N','--type=kind']
/// </summary>
public partial class AnchorTest : FocusScene
{
    /// <summary>Systems round the start whose trees are looked at, beside its own.</summary>
    const int Around = 30;
    protected override double WatchdogMinutes => 10;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Tree(game);
        Unmoved(game);
        foreach (int x in Cabin(game)) yield return x;
        game.QueueFree();
        yield return 0;
    }

    /// <summary>Every body's anchor: its own, in its system, under its parent's, with the layers its kind has.</summary>
    void Tree(Game.Game game)
    {
        Galaxy galaxy = game.Place.Galaxy;
        var systems = new List<StarSystem> { game.Place.System };
        systems.AddRange(galaxy.Neighbours(game.Place.Star, Galaxy.JumpT1 * 3).Take(Around).Select(i => StarSystem.Of(galaxy, i, Requirements.None)));
        int bodies = 0;
        var shared = new List<string>();
        var misplaced = new List<string>();
        foreach (StarSystem s in systems)
        {
            var seen = new Dictionary<ulong, Orbiter>();
            foreach (Orbiter b in s.Bodies)
            {
                bodies++;
                if (!seen.TryAdd(b.Anchor.Key, b)) shared.Add($"{Charts.Tidy(b.Name)} and {Charts.Tidy(seen[b.Anchor.Key].Name)}");
                AnchorKind parent = b.Parent?.Anchor.Kind ?? AnchorKind.System;
                if (b.Anchor.System != s.Root.Key || b.Anchor.Round != parent || b.Anchor.Has(Layer.Surface) != (b.Spec != null) || !b.Anchor.Has(Layer.Orbit))
                    misplaced.Add($"{Charts.Tidy(b.Name)} ({b.Anchor}, round a {b.Anchor.Round} where its parent is a {parent})");
            }
        }
        Check(shared.Count == 0, $"every body of {systems.Count} systems has an anchor of its own: {bodies} bodies ({string.Join("; ", shared.Take(4))})");
        Check(misplaced.Count == 0 && bodies > 0, $"each in its system's tree, under its parent, with a surface exactly when it has ground ({string.Join("; ", misplaced.Take(4))})");
    }

    /// <summary>
    /// The start system's bodies' list reversed, then a companion star put second in it and a gap site anchored under its star: every
    /// world in play keeps its key and its rolls, every body its anchor and its key on the system map.
    /// </summary>
    void Unmoved(Game.Game game)
    {
        WorldManager worlds = game.Worlds;
        StarSystem system = worlds.HomeSystem;
        List<SurfaceZone> zones = worlds.AllZones().ToList();
        var list = (List<Orbiter>)typeof(StarSystem).GetField("_bodies", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(system);
        List<Orbiter> made = list.ToList();
        string Keys()
        {
            IEnumerable<string> keys = zones.Select(worlds.WorldKeyOf).Select(k => $"{k.Record}:{Seeds.Seed(k, 0, Roll.Traffic):x}");
            Dictionary<Orbiter, string> charted = Charts.Keys(system);
            return string.Join(" ", keys.Concat(made.Select(b => $"{b.Anchor.Key:x}:{charted[b]}")));
        }
        string before = Keys();

        list.Reverse();
        string reordered = Keys();
        list.Clear();
        list.AddRange(made);
        var companion = new Orbiter { Name = "the companion", Kind = OrbiterKind.Star, Anchor = system.Root.Child(AnchorKind.Star, Slot.Star, 1) };
        Anchor gap = system.Star.Anchor.Child(AnchorKind.Gap, Slot.Gap);
        list.Insert(1, companion);
        string added = Keys();
        list.Clear();
        list.AddRange(made);

        bool fresh = made.All(b => b.Anchor.Key != companion.Anchor.Key && b.Anchor.Key != gap.Key) && companion.Anchor.Key != gap.Key;
        Check(reordered == before, $"the start system's bodies' list reversed, its {zones.Count} worlds in play keep their keys and rolls and its {made.Count} bodies their anchors and map keys");
        Check(added == before && fresh, $"a companion star added second in the list and a gap site under its star (keys of their own: {fresh}), nothing else's key moves");
    }

    /// <summary>The Skiff's cabin's key on the ground, as it climbs, and in orbit; and the sleeper's record in the ledger under it.</summary>
    IEnumerable<int> Cabin(Game.Game game)
    {
        WorldManager worlds = game.Worlds;
        Harness harness = Play.Drive.Harness;
        Vessel ship = null;
        foreach (int x in harness.Ship(v => ship = v)) yield return x;
        WorldKey grounded = worlds.CabinKeyOf(ship);
        WorldKey? climbing = null;
        foreach (int x in harness.ToOrbit())
        {
            if (climbing == null && !game.InOrbit && ship.AboveGround > 30f) climbing = worlds.CabinKeyOf(ship);
            yield return x;
        }
        WorldKey up = worlds.CabinKeyOf(ship);
        GD.Print($"  the Skiff's cabin: {grounded} on the ground, {climbing?.ToString() ?? "not seen"} 30 m up, {up} in orbit");
        Check(climbing == grounded && up == grounded && grounded.Kind == WorldKind.Cabin,
            "the Skiff's cabin keeps its key as the Skiff moves: off the ground, over its world and into orbit");
        WorldKey? sleeper = worlds.Ledger.ZoneOf(Seeds.Record(game.Local.Id)), skiff = worlds.Ledger.ZoneOf(Seeds.Record(ship.Id));
        Check(sleeper == grounded && skiff == worlds.WorldKeyOf(game.Orbit),
            $"and on disk, the crossing committed before anything moved, the sleeper is in that cabin and the Skiff in orbit ({sleeper}; {skiff}; {worlds.Ledger.LastCommit?.Written} record written)");
    }
}
