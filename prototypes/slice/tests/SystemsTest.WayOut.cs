using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every system can build its way out (owner, 9 Dec: "it should be possible to be able to develop and build flying structures, warp
/// capability and fold capability, from any system in the game"): over systems across the run's galaxy, rim to core and every star
/// kind, each holds by mining every material on <see cref="DepositField.WayOut"/>; where its worlds rolled none of a kind, the one
/// generator added it to a world (a warp kind on the lightest, fold crystal on the heaviest), and a few of those worlds, built, lay it.
/// </summary>
public partial class SystemsTest
{
    // ---- 13. Every system can build its way out ----------------------------------------------------------------------

    void WayOut()
    {
        const int PerKind = 300, Built = 3;
        Galaxy g = Galaxy.Make(WorldChoice.Tested.Seed);
        var ids = new List<int>();
        foreach (StarKind k in Enum.GetValues<StarKind>())
        {
            int[] all = g.Stars.Where(s => s.Kind == k).Select(s => s.Id).ToArray();
            int n = Math.Min(PerKind, all.Length);
            for (int i = 0; i < n; i++) ids.Add(all[(int)((long)i * all.Length / n)]);
        }
        var systems = new StarSystem[ids.Count];
        System.Threading.Tasks.Parallel.For(0, ids.Count, i => systems[i] = StarSystem.Of(g, ids[i], Requirements.None));
        int noGround = 0, shortOf = 0, misplaced = 0;
        var added = new List<(Orbiter Body, DepositKind Kind)>();
        var byStar = new SortedDictionary<StarKind, int>();
        var byRegion = new SortedDictionary<GalHack.Stars.Region, int>();
        for (int i = 0; i < systems.Length; i++)
        {
            StarSystem s = systems[i];
            var ground = s.Bodies.Where(b => b.Spec != null).ToList();
            if (ground.Count == 0) { noGround++; continue; }
            var held = ground.SelectMany(b => DepositField.Holds(b.Spec)).ToHashSet();
            if (!DepositField.WayOut.All(held.Contains)) shortOf++;
            float light = ground.Min(b => b.Spec.GravityScale), heavy = ground.Max(b => b.Spec.GravityScale);
            int before = added.Count;
            foreach (Orbiter b in ground)
                foreach (DepositKind k in DepositField.WayOut.Where(k => (b.Spec.Added & DepositField.Bit(k)) != 0))
                {
                    added.Add((b, k));
                    float want = DepositField.WarpKinds.Contains(k) ? light : k == DepositKind.Crystal ? heavy : ground[0].Spec.GravityScale;
                    if (b.Spec.GravityScale != want) misplaced++;
                }
            if (added.Count == before) continue;
            byStar[s.Kind] = byStar.GetValueOrDefault(s.Kind) + 1;
            byRegion[g.Stars[ids[i]].Region] = byRegion.GetValueOrDefault(g.Stars[ids[i]].Region) + 1;
        }
        int systemsAdded = byStar.Values.Sum();
        GD.Print($"way out: {systemsAdded} of {systems.Length} systems had a deposit added ({string.Join(", ", added.GroupBy(a => a.Kind).Select(k => $"{k.Count()} {k.Key}"))}); by star {string.Join(", ", byStar.Select(p => $"{p.Key} {p.Value}"))}; by region {string.Join(", ", byRegion.Select(p => $"{p.Key} {p.Value}"))}");
        foreach (var (b, k) in added.Take(6)) GD.Print($"   added {k} on {b.Name}: {b.Spec.Archetype} {b.Spec.Variant}, {b.Spec.WidthKm} km, {(b.Spec.Airless ? "airless" : "with air")}");
        Check(noGround == 0 && shortOf == 0 && misplaced == 0,
            $"way out: every system holds every material on the list by mining, in all {systems.Length} systems across the galaxy, every star kind ({shortOf} short, {noGround} with no ground; {added.Count} deposits added in {systemsAdded} systems, {misplaced} on the wrong world)");

        // Built: each added kind lies in the world's own deposits.
        var proof = added.GroupBy(a => a.Body).Take(Built).ToList();
        int unlaid = 0;
        foreach (var body in proof)
        {
            WorldMap map = PlanetGenerator.Generate(body.Key.Spec);
            foreach (var (_, k) in body)
            {
                int n = map.Deposits.All().Count(d => d.Kind == k);
                GD.Print($"   built {body.Key.Spec.Archetype} {body.Key.Spec.WidthKm} km ({body.Key.Name}): {n} {k} deposits");
                if (n == 0) unlaid++;
            }
        }
        Check(proof.Count == Math.Min(Built, added.Select(a => a.Body).Distinct().Count()) && unlaid == 0,
            $"way out: {proof.Count} worlds a deposit was added to, built, lay it in their own deposits ({unlaid} kinds not laid)");
    }
}
