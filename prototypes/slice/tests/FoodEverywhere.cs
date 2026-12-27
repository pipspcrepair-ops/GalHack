using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Tests;

/// <summary>
/// STAGING: food in every store there is, for what its ageing costs: 5 meat in each sleeper's pack, each cache, corpse and bag, each
/// device with a store of its own and each structure's shared storage, cold store and lockers, on every world in play. A store that
/// comes in later (a place stood up on the way) has its food within a second. Asked for with --food=1 (<see cref="Asked"/>): by the
/// frame run (<see cref="PopRoute"/>) and by any test that adds one.
/// </summary>
public partial class FoodEverywhere : Node
{
    const string Food = "meat";
    const int Each = 5, EveryTicks = 60;

    readonly Game.Game _game;
    int _in, _told = -1;

    public FoodEverywhere(Game.Game game) => (_game, Name) = (game, "FoodEverywhere");

    /// <summary>Whether the run asks for it.</summary>
    public static bool Asked => OS.GetCmdlineUserArgs().Contains("--food=1");

    /// <summary>The stores with food in them after the last look, and those it does not fit in.</summary>
    public int Fed { get; private set; }
    public int Full { get; private set; }

    public override void _PhysicsProcess(double delta)
    {
        if (_game.Phase != Phase.Playing || --_in > 0) return;
        _in = EveryTicks;
        Fill();
    }

    /// <summary>Food put in every store that has none.</summary>
    public void Fill()
    {
        long from = Stopwatch.GetTimestamp();
        (Fed, Full) = (0, 0);
        foreach (SharedStorage s in Stores())
        {
            if (s.Count(Food) == 0) s.Add(Food, Each);
            if (s.Count(Food) > 0) Fed++; else Full++;
        }
        if (Fed == _told) return;
        _told = Fed;
        GD.Print($"FOOD in {Fed} stores, {Full} with no room for it ({Stopwatch.GetElapsedTime(from).TotalMilliseconds:F2} ms to look)");
    }

    IEnumerable<SharedStorage> Stores()
    {
        foreach (Sleeper s in _game.Sleepers) yield return s.Pack.Storage;
        foreach (SurfaceZone zone in _game.Worlds.AllZones())
        {
            if (zone == null || !zone.IsNodeReady()) continue;
            foreach (Lootable l in zone.Loot.All) yield return l.Storage;
            foreach (Device d in zone.Devices)
                if (d.Storage != null) yield return d.Storage;
            foreach (Vessel v in zone.Vessels)
            {
                yield return v.Storage;
                if (v.ColdStore.Parts.Count > 0) yield return v.ColdStore;
                foreach (var (cell, b) in v.Structure.Devices().ToList())
                    if (v.Structure.TypeOf(b).HoldsOwn && v.Hold(cell) is { } hold) yield return hold.Storage;
            }
        }
    }
}
