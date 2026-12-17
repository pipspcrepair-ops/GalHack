using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>
/// The owner's rule (F8, 16 Dec: "we SHOULD be able tell what sort of component block it is, regardless of which side we see", "Don't
/// just mirror sides, either"), on every device's every look at every tier.
/// </summary>
public partial class BuildTest
{
    /// <summary>Looks F8b has still to draw sides for, by look (a device without a drawn look, by its id): each leaves as it is drawn, until none is left.</summary>
    static readonly string[] SidesWaiting =
    {
        "drill-a", "drill-b", "drill-c",
        "mining-laser", "mining-laser-b", "harvester-a", "harvester-b", "harvester-c",
        "gun-gatling", "gun-cannon", "gun-rocket", "gun-laser", "gun-salvage", "turret-minigun", "turret-flak", "turret-pd", "turret-rocket", "turret-salvage", "turret-plasma", "turret-artillery",
        "weather-forecast", "grav-lift", "factory", "spotlight",
    };

    /// <summary>What keeps the sides it has: the kept parts (core, command chair, thruster, force field emitter) and landing gear; a door, whose two faces are alike and its two jambs; and a home's fittings, which are no device.</summary>
    static bool SidesKept(BlockType t) => t.IsCore || t.IsDoor || t.Living != null || t.Function is "chair" or "thruster" or "field-emitter" or "gear";

    /// <summary>A unit whose body stands in from its box's faces, seen round and past: it is no wall, and seals only where its shape does.</summary>
    static bool StandsClear(BlockType t) => t.IsHealingBooth || t.Function is "constructor" or "shield" or "solar" or "hover" or "light" or "ladder" or "cryopod";

    /// <summary>Open on more than one side to the same works, seen from all round (the fold drive's crystal, owner, 16 Dec; an aerial on its mast, as on the approved comms sheet): its open sides are alike, and only its closed ones seal.</summary>
    static bool OpenRound(BlockType t) => t.Look is "fold-a" or "fold-b" or "teleporter-b" or "teleporter-c" || t.Function is "scanner" or "comms";

    /// <summary>
    /// A side that shows only its edge (a panel, a flat lamp, a ladder's rail), under a quarter of its face: what it is shows on its others, and
    /// its edges are alike, as on the approved sheets. A cryopod's two flanks are alike too, as built: both wear its signs.
    /// </summary>
    static bool EdgeOn(BlockType t, Dir d, float[,] deep) => t.Function == "cryopod" && d.Axis() == 0 || deep.Cast<float>().Count(q => !float.IsInfinity(q)) < deep.Length / 4;

    void TestDeviceSides()
    {
        var looks = Looks(AllDevices.Where(t => !SidesKept(t))).ToList();
        static string Wears(BlockType t) => t.Look ?? t.Id;
        var bare = looks.Where(t => t.Sides.Count < 6 && (t.Sides.Count > 0 || !SidesWaiting.Contains(Wears(t)))).Select(Named).ToList();
        var done = SidesWaiting.Where(w => !looks.Any(t => Wears(t) == w && t.Sides.Count == 0)).ToList();

        // What each side shows, read back from what is drawn.
        const int grid = 32;
        const float least = 0.1f, solid = 0.1f;
        var drawn = looks.Where(t => t.Sides.Count > 0).ToList();
        var wrong = new List<string>();
        int cuts = 0;
        float alike = 1;
        foreach (BlockType t in drawn)
        {
            var faults = new List<string>();
            var recesses = SideReading.Recesses(t, faults);
            cuts += recesses.Count;
            N.Vector3 size = t.Size.ToVector3();
            foreach (var r in recesses)
            {
                int a = r.On.Axis();
                float behind = r.On.Sign() > 0 ? Geometry.Get(r.Min, a) : Geometry.Get(size, a) - Geometry.Get(r.Max, a);
                if (behind < solid || N.Vector3.Min(r.Min, size - r.Max) is var edge && MathF.Min(edge.X, MathF.Min(edge.Y, edge.Z)) < -1e-4f) faults.Add($"{r.On} past its block or {behind:F2} m from its far side");
            }
            for (int i = 0; i < recesses.Count; i++)
                for (int j = 0; j < i; j++)
                    if (N.Vector3.Max(recesses[i].Min - recesses[j].Max, recesses[j].Min - recesses[i].Max) is var gap && MathF.Max(gap.X, MathF.Max(gap.Y, gap.Z)) <= 0.02f)
                        faults.Add($"{recesses[i].On} and {recesses[j].On} cut into each other");
            faults.AddRange(SideReading.Strays(t, recesses).Select(d => $"{d} draws outside its recesses"));
            var deep = Dirs.All.ToDictionary(d => d, d => SideReading.Depths(t, d, grid));
            foreach (Dir a in Dirs.All)
                foreach (Dir b in Dirs.All.Where(b => b < a && !(OpenRound(t) && t.SealOn(a) != Coverage.Full && t.SealOn(b) != Coverage.Full) && !(EdgeOn(t, a, deep[a]) && EdgeOn(t, b, deep[b]))))
                {
                    float apart = SideReading.Unlike(deep[a], deep[b]);
                    alike = MathF.Min(alike, apart);
                    if (apart < least) faults.Add($"{a} a copy of {b}, {apart:P0} of it apart");
                }
            // Its seal as the data says: the whole of it, as each side's hull stands behind its recesses; a unit that stands clear of its box's faces, what its own shape does.
            byte[] shape = SealGeometry.Derive(t);
            int said = Dirs.All.Count(d => t.SealOn(d) == Coverage.Full), made = Dirs.All.Count(d => shape.Aggregate(0, (m, c) => m | c) is int m && BlockType.Has(m, d));
            bool own = t.AirtightCells is byte[] cells ? cells.SequenceEqual(shape) : shape.All(m => m == t.AirtightFaces);
            if (!own || said != 6 && !StandsClear(t) && !OpenRound(t) || SealFaults(t).Any()) faults.Add($"seals {made} sides of the {said} its data says");
            if (faults.Count > 0) wrong.Add($"{Named(t)}: {string.Join(", ", faults.Take(4))}");
        }
        Check(drawn.Count > 0 && bare.Count == 0 && done.Count == 0 && wrong.Count == 0,
            $"a device is told from any side: {drawn.Count} looks name all six, no two alike (the closest {alike:P0} apart), {cuts} recesses each closed, clear of every other, with hull behind, each sealed as its data says; "
            + $"{SidesWaiting.Length} looks wait for F8b (unnamed: {string.Join(", ", bare)}; listed but done: {string.Join(", ", done)}; {string.Join("; ", wrong.Take(8))})");
    }
}
