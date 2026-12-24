using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Vessels;

namespace Slice.Construction;

/// <summary>
/// The stores a blueprint comes with when it is set down stocked (owner, 22 Dec): fuel for its generators, warp cells and fold crystal for its
/// drives, ammunition for its own guns, worked out from its devices at the game's own rates (<see cref="SliceRules.StoreRules"/> says for how
/// long), so there is no list in any file and it holds for any blueprint. All of it takes less than half its hold, and never more than it can
/// lift: where it would, each is cut by the same share.
/// </summary>
public static class Stores
{
    /// <summary>What a structure of this build is stocked with, and the share of ample that is.</summary>
    /// <param name="gravity">The world's it is set down on, m/s² (1 g where there is less: it lands somewhere).</param>
    public static (Bill Items, double Share) For(Structure s, GameData data, float gravity)
    {
        Bill ample = Ample(s, data);
        // Within the room its hold may give up (over the share that stays free), and within what it lifts, by what each thing weighs.
        double room = Math.Max(0, BuildingBridge.StorageCapacity(s) * (1 - data.Rules.Stores.FreeShare) - 0.01), lift = SpareKg(s, data, gravity);
        double share = Math.Min(1, Math.Min(room / Math.Max(1e-9, data.Items.VolumeOf(ample)), lift / Math.Max(1e-9, data.Items.MassOf(ample))));
        if (share >= 1) return (ample, 1);
        var cut = new Bill();
        foreach (var (id, n) in ample) cut.Add(id, (int)Math.Floor(n * share + 1e-9));
        // (What the rounding down left: one more of each thing none came of, where it fits, so no gun or drive is left with nothing.)
        foreach (string id in ample.Ids.Where(id => cut[id] == 0).OrderBy(id => data.Items.Item(id).VolumeSu).ThenBy(id => id, StringComparer.Ordinal).ToList())
            if (data.Items.VolumeOf(cut) + data.Items.Item(id).VolumeSu <= room && data.Items.MassOf(cut) + data.Items.Item(id).MassKg <= lift) cut.Add(id, 1);
        return (cut, share);
    }

    /// <summary>All it would want, its hold aside.</summary>
    public static Bill Ample(Structure s, GameData data)
    {
        SliceRules.StoreRules rules = data.Rules.Stores;
        var bill = new Bill();
        void Want(string item, double units)
        {
            if (units > 0) bill.Add(item, (int)Math.Ceiling(units - 1e-9));
        }

        // The densest fuel, for so long at full output.
        ItemDef fuel = data.Power.Fuels.MaxBy(f => f.FuelUnits / f.VolumeSu);
        Want(fuel.Id, StructureStats.Compute(s).PowerOut * rules.FuelHours * 3600 / (data.Power.FuelUnitMJ * fuel.FuelUnits));

        // A drive's own jumps: so many trips there and back across a wide system, so many folds as far as it goes.
        var types = s.Blocks().Where(b => !b.block.Broken).Select(b => s.TypeOf(b.block)).ToList();
        foreach (var (function, drive) in data.Power.Drives.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            var fitted = types.Where(t => t.Function == function).ToList();
            if (fitted.Count == 0) continue;
            double reach = fitted.Max(t => drive.Reach.GetValueOrDefault(t.Id));
            Want(drive.Item, drive.Per * (reach > 0 ? rules.Folds * reach : rules.WarpTrips * 2 * PlanetSurface.Skies.StarSystem.WidestAcross));
        }

        // Every gun and turret of it firing on for so long.
        var rounds = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (WeaponDef def in types.Select(t => data.Mounts.OfItem(t.Id)).Where(d => d is { Ammo: not "" }))
            rounds[def.Ammo] = rounds.GetValueOrDefault(def.Ammo) + rules.FireMinutes * 60 * def.SteadyRate / RoundsIn(def, data);
        foreach (var (item, n) in rounds) Want(item, n);
        return bill;
    }

    static int RoundsIn(WeaponDef def, GameData data) => def.PerItem > 0 ? def.PerItem : Math.Max(1, data.Items.Item(def.Ammo).Rounds);

    /// <summary>What it lifts beyond its own weight, kg; all there is for a base, which never leaves the ground.</summary>
    static double SpareKg(Structure s, GameData data, float gravity)
    {
        if (s.Mode == CoreMode.Base) return double.PositiveInfinity;
        float g = (float)StructureStats.G;
        double Spare(float at) => HandlingModel.Compute(new StructureVessel(s, data.Handling), new FlightConditions(at, true), data.Handling).SpareLift;
        // One that doesn't lift off this world with nothing aboard is stocked for one that it does.
        double spare = gravity > g && Spare(gravity) is > 0 and double here ? here : Spare(g);
        return Math.Max(0, spare * 1000);
    }
}
