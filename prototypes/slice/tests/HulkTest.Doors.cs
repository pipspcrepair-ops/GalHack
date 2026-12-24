using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Int3 = GalHack.Structures.Int3;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class HulkTest
{
    /// <summary>
    /// The hull door of every role of ship at every size, built whole and as the wreck it came to: the narrowest and the widest of a dozen plans
    /// each, as what lies behind the door goes by the hull's breadth. Whoever opens it steps onto the ship's floor.
    /// </summary>
    IEnumerable<int> HullDoors()
    {
        GD.Print("-- the hull door of every role and size, whole and as a wreck --");
        PoiLibrary lib = WorldChoice.Library;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var site = lib.Sites.Values.First(s => s.Parts.Count > 0 && s.Parts[0].Arg("what") == "capital");
        TechLevel tech = WorldProfile.Parse(site.Parts[0].Arg("tech", "mid"));
        Random rng = Rolls.Of(nameof(HullDoors));
        var shut = new List<string>();
        int doors = 0, least = int.MaxValue;
        var sizes = new SortedDictionary<string, int>();
        foreach (string role in new[] { "freighter", "warship", "liner", "miner", "carrier" })
            foreach (string size in new[] { "medium", "large", "huge" })
            {
                var plans = Enumerable.Range(0, 12).Select(_ => (ulong)rng.NextInt64())
                    .Select(seed => (Seed: seed, Plan: CapitalHull.Plan(lib.Kits[site.Style], tech, new CapitalHull.Spec(role, size, "long"), seed))).OrderBy(p => p.Plan.Half).ToList();
                foreach (var (seed, plan) in new[] { plans[0], plans[^1] })
                {
                    var whole = plan.Pieces.Select((p, k) => HullVessel.Build(plan, p, cat, PoiState.Abandoned, seed + (ulong)k * 7919UL, intact: true));
                    foreach (var (r, how) in whole.Select(r => (r, "whole")).Concat(Hulks.Build(plan, cat, PoiState.Abandoned, seed, Decor.Shared).Select(r => (r, "a wreck"))))
                    {
                        if (r.Door is not Int3 door) continue;
                        yield return 0;
                        doors++;
                        sizes[size] = sizes.GetValueOrDefault(size) + 1;
                        var (on, floor) = Behind(r.Structure, door);
                        least = Math.Min(least, floor);
                        if (!on || floor < 60) shut.Add($"{role} {size} {how} ({seed}, {2 * plan.Half + 1} m wide), the door at {door}: {(on ? $"only {floor} m² of floor" : "a wall")}");
                    }
                }
            }
        foreach (string s in shut.Take(12)) GD.PrintErr("      " + s);
        Check(sizes.Count == 3 && doors >= 30 && shut.Count == 0,
            $"a hull door opens onto the ship's floor ({doors} doors: {string.Join(", ", sizes.Select(kv => $"{kv.Value} {kv.Key}"))}; {shut.Count} not; the least floor walked to from one {least} m²)");
    }

    /// <summary>Does floor lie behind a hull door's whole width, headroom over it; and how much floor an upright body walks to from there, through the ship's own doors and without the hull door.</summary>
    static (bool On, int Floor) Behind(Structure s, Int3 door)
    {
        bool Open(Int3 c) => !s.TryGetBlock(c, out Int3 at, out Block b) || at != door && s.TypeOf(b).IsDoor;
        bool Stands(Int3 c) => Open(c) && Open(c + Int3.UnitY) && s.Has(c - Int3.UnitY);
        var first = new[] { new Int3(door.X - 1, door.Y, door.Z), new Int3(door.X - 1, door.Y, door.Z + 1) };
        if (!first.All(Stands)) return (false, 0);
        var seen = new HashSet<Int3>(first);
        var queue = new Queue<Int3>(first);
        while (queue.Count > 0)
        {
            Int3 c = queue.Dequeue();
            foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (int up = -1; up <= 1; up++)
                {
                    var to = new Int3(c.X + x, c.Y + up, c.Z + z);
                    if (!seen.Contains(to) && Stands(to)) { seen.Add(to); queue.Enqueue(to); }
                }
        }
        return (true, seen.Count);
    }
}
