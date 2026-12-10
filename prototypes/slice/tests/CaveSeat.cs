using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;

namespace Slice.Tests;

/// <summary>
/// A cave of the world's own, for a test (CreatureShotTest, PlacesStackTest): the planet's own chambers nearest a point, from its
/// ground's density, the sleeper set down in each in turn (eight at most) until something lives in a cave round them.
/// </summary>
public static class CaveSeat
{
    /// <summary>What lives in the caves of the sleeper's world within 40 m of them.</summary>
    public static int Living(Game.Game game) => game.Zone.Wildlife.Sites
        .Where(s => s.GetParent() == game.Zone.Caves && s.GlobalPosition.DistanceTo(game.Survivor.WorldFeet) < 40f).Sum(s => s.Sim.Creatures.Count);

    /// <summary>The chambers round a point tried in turn (each set down in, added to <paramref name="tried"/>) till something lives in a cave round the sleeper.</summary>
    public static IEnumerable<int> Into(Game.Game game, Vector3 from, List<Vector3> tried)
    {
        var zone = game.Zone;
        var source = zone.Planet.Source;
        // Something living in a cave round you (a cave's spawns are never in your sight: one can be filled with nothing, so the next).
        for (float r = 20f; r < 900f && Living(game) == 0 && tried.Count < 8; r += 12f)
            for (int a = 0; a < 24 && Living(game) == 0 && tried.Count < 8; a++)
            {
                float px = from.X + MathF.Cos(a * MathF.Tau / 24f) * r, pz = from.Z + MathF.Sin(a * MathF.Tau / 24f) * r, h = zone.Grounds.Natural(px, pz);
                int x = (int)MathF.Floor((float)Planets.Gen.Mathx.WrapX(px, zone.Planet.Width)), z = (int)MathF.Floor((float)Planets.Gen.Mathx.Wrap(pz, zone.Planet.Height));
                for (float d = 6f; d < 34f; d += 1f)
                {
                    int y = (int)MathF.Floor(h - d);
                    // A floor with head room and room about it (a chamber, not a crack: the finder fills the roomiest round you).
                    if (!(source.CellDensity(x, y - 1, z) > 0f && Enumerable.Range(0, 4).All(k => source.CellDensity(x, y + k, z) < 0f)
                          && new[] { (2, 0), (-2, 0), (0, 2), (0, -2) }.All(o => source.CellDensity(x + o.Item1, y + 1, z + o.Item2) < 0f))) continue;
                    // A chamber under a place or too shallow to count as underground: the next one out, as a player would try.
                    if (tried.Any(t => t.DistanceTo(new Vector3(px, y, pz)) < 50f)) break;
                    tried.Add(new Vector3(px, y, pz));
                    game.Survivor.PlaceOutside(new Vector3(px, y + 0.4f, pz).ToNumerics());
                    int found = zone.Caves.Found;
                    for (int i = 0; i < 600 && zone.Caves.Found == found; i++) yield return 0;
                    // (Its creatures are put down on a worker once it is found: by the clock.)
                    for (var sw = System.Diagnostics.Stopwatch.StartNew(); zone.Caves.Found > found && sw.Elapsed.TotalSeconds < 10 && Living(game) == 0;) yield return 0;
                    break;
                }
            }
    }
}
