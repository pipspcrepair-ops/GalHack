using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// Soil digs fast, ore slower by its hardness (T7.55; owner, 23 Dec: "Soil should be fast to mine for a sleepe tool, but not so much for
/// ore, depending on the hardness of ore."). On a fresh random world, one cell of every kind of ground and ore it has, laid bare at the
/// foot of a shaft (set-up, printed), is dug by the Sleeper tool, by each hand drill (five times as fast, owner, 29 Dec) and by a ship's drill turned down to the Sleeper tool's pace, each timed: soil soonest, the ores in the order of
/// their hardness (shared/Items/data/deposits.json), each in its own time.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/OreHardnessTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class OreHardnessTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    OreTimes _ore;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _ore = new OreTimes(Play);
        Quiet(_game);
        Harness.Spare(_game, "the subject is the digging, not the body");
        foreach (int x in ToolInHand(Play, false)) yield return x;
        if (Arg("part") == "rate") // what each tool takes from a deposit in ten seconds: figures only, to hold against another build's on the same seed
        {
            foreach (int x in Rates()) yield return x;
            yield break;
        }
        // ---- The three hand tools -------------------------------------------------------------------------------------------------
        foreach (int x in _ore.Hand()) yield return x;
        var cells = _ore.Cells;
        float pulse = _game.Zone.Data.Rules.Tool.DigInterval, rate = _game.Zone.Data.Rules.Tool.GatherRate;

        // ---- A ship's drill, its bit at the foot of a cutting ---------------------------------------------------------------------
        var drill = new List<(string Kind, float Took)>();
        // (Turned down to the Sleeper tool's own pace: at its full rate it takes the softest ore and the hardest within a pulse of each other.)
        var bitOf = _game.Zone.Data.Rules.Working["drill-t1"];
        float full = bitOf.Rate, power = rate;
        bitOf.Rate = 1f;
        GD.Print($"  (set-up: the drill turned down from {full:F2} times the Sleeper tool's pace to its own)");
        foreach (var (kind, was, ore) in cells)
        {
            // (another of its kind, or the same place's next cell: the first is dug)
            if (_ore.Near(was, kind) is not { } cell || _ore.Deep(cell) > 8f) { GD.Print($"  (no second {kind} cell within 8 m of the top for the drill)"); continue; }
            _ore.Cutting(cell);
            Vector3 mid = OreTimes.Mid(cell), up = mid + Vector3.Up * 60f;
            Vessel v = ToolHarmTest.Rig(_game, "drill-t1", up, 0f, out string key);
            var (at, b) = v.Structure.Devices().First(d => v.Structure.TypeOf(d.block).Id == "drill-t1");
            Vector3 bit = v.ToWorld(v.Structure.PointOf(at, b, new N.Vector3(0f, 0f, -0.5f)) * v.Structure.Grid.CellSize);
            _game.Zone.Remove(v);
            v = ToolHarmTest.Rig(_game, "drill-t1", up + (mid + new Vector3(0f, 0f, 1.5f) - bit), 0f, out key);
            v.Bar.Picked.Add(key);
            _game.Survivor.PlaceOutside((mid + new Vector3(3f, _ore.Deep(cell) + 2f, 12f)).ToNumerics());
            int t = 0;
            float worn = 0f;
            for (; t < 60 * 12 && !_ore.Bare(cell); t++)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                v.Bar.Fire(null, _game.Arms, 1f / 60f, true, false);
                worn += (v.Structure.SpoolAt(at) is Spooling sp ? sp.Speed : 1f) / 60f; // (seconds of work at its full turn)
                yield return 0;
            }
            drill.Add((kind, _ore.Bare(cell) ? worn : float.PositiveInfinity));
            _game.Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        bitOf.Rate = full;
        _ore.Judge("a ship's T1 drill", drill, power, pulse);
        _game.QueueFree();
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// Every tool that digs held for ten seconds on an iron deposit of its own (the nearest bodies in their order, a shaft or a cutting to each):
    /// the cells of ore and all cells it took.
    /// </summary>
    IEnumerable<int> Rates()
    {
        const int Held = 600;
        float world = (float)Math.Max(_game.Zone.Planet.Width, _game.Zone.Planet.Height);
        var bodies = Play.Deposits(DepositKind.Iron, world).DistinctBy(a => ((int)a.X / 12, (int)a.Z / 12)).Select(a => Play.NearestOre(a, a + Vector3.Up * 20f, DepositKind.Iron) is { } top ? _ore.Around(top, "iron-ore") : null)
            .OfType<TInt3>().Where(c => _ore.Deep(c) < 8f).Take(6).ToList();
        var store = _game.Zone.Planet.Terrain.Store;
        int n = 0;
        foreach (string tool in new[] { "sleeper-tool", "mining-drill", "plasma-drill", "drill-t1", "mining-laser-t2", "mining-laser-t3" })
        {
            if (n >= bodies.Count) { GD.Print($"  RATE {tool}: no iron deposit left for it"); continue; }
            TInt3 cell = bodies[n++];
            Vector3 mid = OreTimes.Mid(cell);
            bool hand = _game.Zone.Data.Rules.Tool.Tiers.ContainsKey(tool);
            int removed, ore;
            if (hand)
            {
                _ore.Shaft(cell, 1, 1);
                if (tool != "sleeper-tool")
                {
                    _game.Pack.Add(tool, 1);
                    int slot = Enumerable.Range(0, Slice.Items.PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].IsEmpty);
                    foreach (int x in Play.ToToolbar(tool, slot)) yield return x;
                    foreach (int x in Play.CloseMenu()) yield return x;
                    foreach (int x in Play.Select(slot)) yield return x;
                }
                _game.Survivor.PlaceOutside((mid + new Vector3(tool == ToolDrawings.MiningDrill ? 0.6f : 0.9f, 0.6f, 0f)).ToNumerics());
                foreach (int x in Play.Drive.Wait(30)) yield return x;
                (removed, ore) = (store.RemovedCount, _game.Tool.OreCells);
                foreach (int x in Play.Drive.HoldPrimary(mid + Vector3.Down, Held)) yield return x;
                _game.Controls.ReleaseAll();
                GD.Print($"  RATE {tool}: {_game.Tool.OreCells - ore} ore cells, {store.RemovedCount - removed} cells in all, in 10 s");
                foreach (int x in Play.Drive.Wait(20)) yield return x;
                continue;
            }
            _ore.Cutting(cell);
            Vector3 up = mid + Vector3.Up * 60f;
            Vessel v = ToolHarmTest.Rig(_game, tool, up, 0f, out string key);
            var (at, b) = v.Structure.Devices().First(d => v.Structure.TypeOf(d.block).Id == tool);
            Vector3 bit = v.ToWorld(v.Structure.PointOf(at, b, new N.Vector3(0f, 0f, -0.5f)) * v.Structure.Grid.CellSize);
            _game.Zone.Remove(v);
            v = ToolHarmTest.Rig(_game, tool, up + (mid + new Vector3(0f, 0f, 1.5f) - bit), 0f, out key);
            v.Bar.Picked.Add(key);
            _game.Survivor.PlaceOutside((mid + new Vector3(3f, _ore.Deep(cell) + 2f, 12f)).ToNumerics());
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            (removed, ore) = (store.RemovedCount, v.Storage.Count("iron-ore"));
            for (int t = 0; t < Held; t++)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                v.Bar.Fire(null, _game.Arms, 1f / 60f, true, false);
                yield return 0;
            }
            GD.Print($"  RATE {tool}: {v.Storage.Count("iron-ore") - ore} iron ore, {store.RemovedCount - removed} cells in all, in 10 s");
            _game.Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (n == 0) Fail("no tool reached an iron deposit to time"); // (figures to read, judged by nobody here)
    }
}
