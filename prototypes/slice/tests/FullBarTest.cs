using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using GalHack.Physics.Engine;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;

namespace Slice.Tests;

/// <summary>
/// A craft with more functions than its bar has slots (T7.39; DESIGN.md, the toolbar in a command chair: "Its slots fill from the devices
/// the structure has, and the pilot can arrange them"): every one of them is reached and worked from the pilot's chair by the pilot's own
/// keys. BarTest's rig, with a deck behind it that carries one device of every kind the bar knows and three kinds of turret.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FullBarTest.tscn
/// </summary>
public partial class FullBarTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    static readonly string[] Aboard = { "turret-flak", "turret-pd", "turret-plasma", "shield-t1", "drill-t1", "mining-laser-t2", "harvester-t1" };

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World, FreePower = true };
        AddChild(game);
        var drive = new Driver(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        game.Zone.Wildlife.Frozen = true;
        Harness.Spare(game, "the subject is the bar, not the body");
        Vector3 site = new Playthrough(game).FlatSpot(game.Start, 40f, span: 30f);
        game.Survivor.PlaceOutside((site + new Vector3(8f, 2f, 6f)).ToNumerics()); // (beside it, where the ground is solid)
        Vessel v = BarTest.Rig(game, site, 0f, out _);
        Structure s = v.Structure;
        Catalogue cat = game.Zone.Data.Catalogue;
        for (int x = -3; x <= 3; x++)
            for (int z = 4; z < 7 + 6 * Aboard.Length; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int i = 0; i < Aboard.Length; i++)
        {
            // Whichever way up it mounts on a deck (a drill by its back, a turret by its foot).
            var ways = from rot in Enumerable.Range(0, 24) from y in Enumerable.Range(1, 6) select (Rot: rot, At: new Int3(0, y, 7 + 6 * i));
            if (!ways.Any(w => Building.Place(s, w.At, Building.Make(s, cat.Type(Aboard[i]), rot: w.Rot), GalHack.Claims.Claim.Sleepers) == PlaceError.None))
                throw new InvalidOperationException($"SET-UP MISS: no way to stand a {Aboard[i]} ({cat.Type(Aboard[i]).Size}) on the deck: {string.Join(", ", ways.Select(w => Building.Check(s, w.At, Building.Make(s, cat.Type(Aboard[i]), rot: w.Rot))).Distinct())}");
        }
        if (s.Core is Int3 core) s.SetCore(core, s.Get(core), GalHack.Claims.Claim.Sleepers); // (ours, or its chair is nobody's to take)
        v.ApplyEdits();
        foreach (int x in drive.Wait(30)) yield return x;
        v.TakeChair(BarTest.Chair);
        if (!game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the command chair (ours {v.IsPlayers}, claim {s.Claim}, a wreck {v.IsWreck}, core {s.Core}, {s.BlockCount} blocks, a chair there {s.Has(BarTest.Chair)}, seat {v.Seat}, {v.AboveGround:F1} m up)");
        foreach (int x in drive.Wait(30)) yield return x;
        StructureBar bar = v.Bar;
        var functions = bar.Functions.ToList();
        if (functions.Count <= StructureBar.Slots) throw new InvalidOperationException($"SET-UP MISS: the craft brings only {functions.Count} functions, no more than the bar's {StructureBar.Slots} slots");

        // Every number pressed, and what each did told by what changed: a switch, a pick, a mode, a scan. (Pressed on till it is back as it was.)
        var worked = new Dictionary<string, string>();
        string State(BarSlot f) => f.Act == BarAct.Run ? (game.ScanWait > 0 ? "scanning" : "") : $"{bar.IsOn(f)} {bar.Mode(f)}";
        for (int slot = 0; slot < StructureBar.Slots; slot++)
            for (int press = 0; press < 3; press++)
            {
                var before = functions.ToDictionary(f => f.Key, State);
                foreach (int x in drive.Tap(Key.Key1 + slot)) yield return x;
                foreach (int x in drive.Wait(3)) yield return x;
                foreach (BarSlot f in functions.Where(f => State(f) != before[f.Key])) worked.TryAdd(f.Key, $"{slot + 1}");
            }
        GD.Print($"  (the craft brings {functions.Count} functions to {StructureBar.Slots} slots; worked: {string.Join(", ", worked.Select(w => $"{w.Key} by {w.Value}"))})");
        var lost = functions.Where(f => !worked.ContainsKey(f.Key)).Select(f => f.Key).ToList();
        Check(lost.Count == 0, $"every function of a craft with more than the bar's {StructureBar.Slots} slots is reached and worked from the pilot's chair ({functions.Count} of them; {(lost.Count == 0 ? "all" : $"not {string.Join(", ", lost)}")})");
    }
}
