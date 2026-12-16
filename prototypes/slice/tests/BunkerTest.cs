using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The sleepers' bunker as a structure like any other: every part of it one a player builds, its Life Support run by its own
/// generator off the fuel in its storage, from the first tick till the fuel and the charge are gone.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BunkerTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class BunkerTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game Game => Play.Game;
    Vessel Ruin => Game.Bunker.Ruin;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Waking()) yield return x;
        foreach (int x in RunsOut()) yield return x;
    }

    /// <summary>From the structure's first power tick, well before the sleeper wakes, to a full bank.</summary>
    IEnumerable<int> Waking()
    {
        int ticked = 0, dark = 0;
        foreach (int x in Begin())
        {
            if (Play?.Game.Bunker?.Ruin is { Power.DrawMW: > 0 } v)
            {
                ticked++;
                if (!v.LifeSupport) dark++;
            }
            yield return x;
        }
        Quiet(Game);
        var items = Game.Zone.Data.Items;
        Structure s = Ruin.Structure;
        var parts = s.Blocks().GroupBy(b => s.TypeOf(b.block).Id).ToDictionary(g => g.Key, g => g.First().block);
        var unbuildable = parts.Where(p => BuildingBridge.ItemOf(items, s, p.Value) == null || BuildingBridge.BillOf(items, s, p.Value).IsEmpty).Select(p => p.Key).ToList();
        Check(unbuildable.Count == 0 && parts.Count > 1, $"every part of the bunker is a block or device a player builds, with its item and its bill ({string.Join(", ", parts.Keys)}{(unbuildable.Count == 0 ? "" : $"; not buildable: {string.Join(", ", unbuildable)}")})");
        Check(ticked > 0 && dark == 0, $"its Life Support runs from its first tick, nothing charged by hand ({dark} of {ticked} ticks without it by the time the sleeper stands)");

        StructurePower p = Ruin.Power;
        double had = Game.Zone.Data.Rules.Materials.StartFuel.Sum(f => f.Value * (double)items.Item(f.Key).FuelUnits);
        for (int i = 0; i < 60 * 30 && !p.GeneratorsPaused; i++) yield return 0;
        double burnt = (had - p.FuelUnits) * p.Rules.FuelUnitMJ, own = s.Catalogue.CoreType.Charge;
        Check(p.CapacityMJ > own && p.ChargeMJ > p.CapacityMJ * 0.99 && burnt >= p.ChargeMJ,
            $"its generator burns its fuel and charges its capacitor: {p.ChargeMJ:F1} of {p.CapacityMJ:F1} MJ (its core's own {own:F1}) off {burnt:F1} MJ of fuel");
        GD.Print($"  (its draw {p.DrawMW * 1000:F1} kW; {p.FuelUnits:F0} units of fuel left; {p.SecondsLeft / 3600:F1} hours by its devices' draw, {(p.FuelUnits * p.Rules.FuelUnitMJ + p.ChargeMJ) / (p.DrawMW * 3600 + p.CapacityMJ * p.Rules.LeakPerHour):F1} with its bank's leak)");
    }

    /// <summary>Its fuel gone, the bank carries its Life Support; the bank empty, it stops.</summary>
    IEnumerable<int> RunsOut()
    {
        StructurePower p = Ruin.Power;
        GalHack.Items.Bill fuel = Unfuelled();
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        bool carried = Ruin.LifeSupport;
        p.ChargeMJ = 0.1; // STAGING: the last of the bank, hours on
        int lasted = 0;
        while (lasted < 60 * 60 && Ruin.LifeSupport) { lasted++; yield return 0; }
        Check(carried && lasted > 60 && !Ruin.LifeSupport && p.ChargeMJ < 1e-6,
            $"its fuel gone, its bank carries its Life Support; the bank run down, it stops ({lasted / 60f:F0} s off the last 0.1 MJ, {p.ChargeMJ:F3} MJ left, running {Ruin.LifeSupport})");
        Ruin.Storage.AddAll(fuel);
    }

    /// <summary>SET-UP: the fuel taken out of its storage, and out of its generator.</summary>
    GalHack.Items.Bill Unfuelled()
    {
        var out_ = new GalHack.Items.Bill();
        foreach (var f in Ruin.Power.Rules.Fuels)
            if (Ruin.Storage.Count(f.Id) is > 0 and int n) out_.Add(f.Id, Ruin.Storage.Remove(f.Id, n));
        Ruin.Power.BurningUnits = 0;
        return out_;
    }
}
