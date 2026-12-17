using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>The structures the core tests and the core screenshots share: built from blocks in data, never scripted into a mode.</summary>
public static class CoreCraft
{
    /// <summary>A rotation that points a thruster's push straight up.</summary>
    public static int Lifting()
    {
        for (int r = 0; r < 24; r++)
            if (Orientations.ToWorld(r, Dir.NegZ) == Dir.PosY) return r;
        throw new InvalidOperationException("no rotation points a thruster up");
    }

    /// <summary>The Skiff: thrusters, a chair, gyro and legs, no hover plates. Its blueprint is old, so it loads in Flight Mode.</summary>
    public static Structure Skiff(GameData data) => TestRows.Ours(data.Blueprint(data.Rules.Build.StarterBlueprint)); // the sleeper's own, as built

    /// <summary>Fits hover plates under the outermost cells of a craft's belly: four of them, spread out, one block each.</summary>
    public static int FitPlates(Structure s, Catalogue blocks)
    {
        BlockType plate = blocks.Type("hover");
        var (min, max) = s.Bounds();
        var spots = s.Blocks().Select(b => b.pos).Where(p => s.IsSolid(s.Get(p))).ToList();
        int done = 0;
        foreach (var (x, z) in new[] { (min.X, min.Z), (max.X, min.Z), (min.X, max.Z), (max.X, max.Z) })
        {
            // The lowest free cell under the block nearest that corner.
            foreach (Int3 p in spots.OrderBy(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z)).ThenBy(p => p.Y))
            {
                Int3 under = p + new Int3(0, -1, 0);
                Block b = Building.Make(s, plate);
                if (Building.Check(s, under, b) != PlaceError.None) continue;
                Building.Place(s, under, b, Claim.None);
                done++;
                break;
            }
        }
        return done;
    }

    /// <summary>A landed base at <paramref name="at"/> with a working weather forecast block (the weather warnings show only in reach of one), and the block's cell. The caller stands in its area.</summary>
    public static (Vessel vessel, Int3 forecast) ForecastBase(SurfaceZone zone, Vector3 at)
    {
        Structure s = Ship(zone.Data.Catalogue, false, _ => true);
        var cell = new Int3(2, 1, 2);
        foreach (var (at2, id) in new[] { (cell, "weather-forecast"), (new Int3(1, 1, 2), "container-t1") }) // the container: core storage, for its generator's fuel
            if (Building.Place(s, at2, Building.Make(s, zone.Data.Catalogue.Type(id)), Claim.None) is var e && e != PlaceError.None)
                throw new InvalidOperationException($"the forecast base's {id} can't go at {at2}: {e}");
        Vessel v = Vessel.Spawn(zone, s, (at + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Storage.Add("biofuel", 40);
        v.Settle();
        return (v, cell);
    }

    /// <summary>
    /// A small Big Core structure: a steel deck with its core, a generator, a chair, a gyro and
    /// enough thrusters pushing up to lift it, in Base Mode. With no thrusters when asked: it can't fly.
    /// </summary>
    public static Structure Ship(Catalogue blocks, bool thrusters, Func<Structure, bool> enough)
    {
        var s = new Structure(blocks) { Name = "Test ship", Mode = CoreMode.Base, GravityOn = true };
        Building.Place(s, Int3.Zero, Building.Make(s, blocks.CoreType), Claim.Sleepers);
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                if (x != 0 || z != 0) Building.Place(s, new Int3(x, 0, z), Building.Make(s, blocks.Type("steel")), Claim.None);
        Building.Place(s, new Int3(0, 1, 0), Building.Make(s, blocks.Type("chair")), Claim.None);
        Building.Place(s, new Int3(1, 1, 0), Building.Make(s, blocks.Type("generator")), Claim.None);
        Building.Place(s, new Int3(-1, 1, 0), Building.Make(s, blocks.Type("gyro")), Claim.None);
        if (!thrusters) return s;
        int up = Lifting();
        var spots = new List<Int3>();
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                if (z != 0) spots.Add(new Int3(x, 1, z));
        var banks = new[] { -2, -1, 0, 1, 2 }.SelectMany(z => new[] { new Int3(3, 0, z), new Int3(-4, 0, z) }).ToList();
        foreach (Int3 p in spots)
        {
            Bank(s, blocks, banks);
            if (enough(s)) break;
            Building.Place(s, p, Building.Make(s, blocks.Type("thruster"), rot: up), Claim.None);
        }
        Bank(s, blocks, banks);
        return s;
    }

    /// <summary>
    /// Capacitor T1s at the first of <paramref name="spots"/> they go on at (by default on its roof, from its middle out) until its
    /// bank gives its full load (every device draws from the bank, never straight from a generator, and a core's own charge runs
    /// only lights: T4.11).
    /// </summary>
    public static void Bank(Structure s, Catalogue blocks, IEnumerable<Int3> spots = null)
    {
        var (min, max) = s.Bounds();
        spots ??= s.Blocks().Where(b => !b.block.IsFiller).Select(b => b.pos + Int3.UnitY).Where(p => !s.Has(p))
            .OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(2 * p.X - min.X - max.X) + Math.Abs(2 * p.Z - min.Z - max.Z)).ToList();
        foreach (Int3 p in spots)
        {
            StructureStats st = StructureStats.Compute(s);
            if (st.BankMW >= st.AtOnceMW(s.Mode, 2.2 * StructureStats.G)) return; // (on the heaviest world)
            Building.Place(s, p, Building.Make(s, blocks.Type("capacitor-t1")), Claim.None);
        }
    }

    /// <summary>
    /// A large hover structure (a hover tank, a land carrier): a solid steel hull 7 by 11 cells,
    /// deepened a layer at a time until it weighs <paramref name="tonnes"/>, with a chair, a
    /// generator and a gyro on its deck, thrusters pushing forward and back, and hover plates spread
    /// under its belly (its four corners at least) until they lift half again its weight here. Set in Hover Mode.
    /// </summary>
    public static Structure HoverTank(Catalogue blocks, float tonnes, float gravity)
    {
        var s = new Structure(blocks) { Name = "Hover tank", Mode = CoreMode.Hover, GravityOn = true };
        Building.Place(s, Int3.Zero, Building.Make(s, blocks.CoreType), Claim.Sleepers);
        BlockType steel = blocks.Type("steel");
        for (int y = 0; y > -8 && (y == 0 || StructureStats.Compute(s).Mass < tonnes); y--)
        {
            // A block goes on only where it touches one already placed: sweep the layer until it is full.
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int x = -3; x <= 3; x++)
                    for (int z = -5; z <= 5; z++)
                        grew |= !s.Has(new Int3(x, y, z)) && Building.Place(s, new Int3(x, y, z), Building.Make(s, steel), Claim.None) == PlaceError.None;
            }
        }
        var (low, _) = s.Bounds();
        int belly = low.Y - 1;
        Building.Place(s, new Int3(0, 1, 0), Building.Make(s, blocks.Type("chair")), Claim.None);
        Building.Place(s, new Int3(1, 1, 0), Building.Make(s, blocks.Type("generator")), Claim.None);
        Building.Place(s, new Int3(-1, 1, 0), Building.Make(s, blocks.Type("gyro")), Claim.None);
        int back = Facing(Dir.PosZ);
        foreach (int x in new[] { -2, 2 })
        {
            Building.Place(s, new Int3(x, 1, -4), Building.Make(s, blocks.Type("thruster")), Claim.None);
            Building.Place(s, new Int3(x, 1, 4), Building.Make(s, blocks.Type("thruster"), rot: back), Claim.None);
        }
        Plates(s, blocks, gravity, belly);
        Bank(s, blocks, new[] { -3, 3, -2, 2, -1, 1 }.SelectMany(z => new[] { new Int3(-3, 1, z), new Int3(2, 1, z) }));
        return s;
    }

    /// <summary>
    /// Hover plates under a 7 by 11 belly at <paramref name="belly"/>: the corners first, then the middles of the sides, then down the
    /// middle (where a spot is free), the first four always, then until they lift half again its weight here.
    /// </summary>
    public static void Plates(Structure s, Catalogue blocks, float gravity, int belly)
    {
        BlockType plate = blocks.Type("hover");
        var spots = new (int x, int z)[] { (-3, -5), (3, -5), (-3, 5), (3, 5), (-3, 0), (3, 0), (0, -5), (0, 5), (0, 0), (-3, -3), (3, -3), (-3, 3), (3, 3), (0, -3), (0, 3), (-3, 2), (3, 2), (-3, -2), (3, -2) };
        int placed = 0;
        foreach (var (x, z) in spots)
        {
            float lift = s.Blocks().Where(b => s.TypeOf(b.block).Function == "hover").Sum(b => s.TypeOf(b.block).Lift);
            if (placed >= 4 && lift >= 1.5f * StructureStats.Compute(s).Mass * gravity) break;
            if (Building.Place(s, new Int3(x, belly, z), Building.Make(s, plate), Claim.None) == PlaceError.None) placed++;
        }
    }

    /// <summary>A rotation that points a thruster's push along <paramref name="push"/>.</summary>
    static int Facing(Dir push)
    {
        for (int r = 0; r < 24; r++)
            if (Orientations.ToWorld(r, Dir.NegZ) == push && Orientations.ToWorld(r, Dir.PosY) == Dir.PosY) return r;
        throw new InvalidOperationException($"no upright rotation pushes {push}");
    }

    /// <summary>The ground under a point, whatever has been built near it.</summary>
    public static float GroundY(Slice.Surface.SurfaceZone zone, Vector3 at) => zone.Grounds.Natural(at.X, at.Z);

    /// <summary>Every block of a structure, for checking that a switch rebuilt nothing.</summary>
    public static Dictionary<Int3, Block> Blocks(Structure s) => s.Blocks().ToDictionary(b => b.pos, b => b.block);

    public static bool SameBlocks(Structure s, Dictionary<Int3, Block> before) => s.BlockCount == before.Count && Changed(s, before) == 0;

    /// <summary>How many of the blocks before are gone or not as they were (worn, turned).</summary>
    public static int Changed(Structure s, Dictionary<Int3, Block> before) => before.Count(kv => !s.TryGet(kv.Key, out Block b) || !b.SameAs(kv.Value));
}
