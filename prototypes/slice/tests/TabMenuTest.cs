using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Screens;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The Tab menu, by its own mouse, each part with its own bag, machine or level given (printed). On a fresh world, the sleeper
/// stood on flat ground: Tab opens the menu on YOU (the bag, the toolbar, the paperdoll and the suit fabricator), and every tab
/// opens by its own button. With a survival constructor's ore in the bag, the suit fabricator makes one; set down from the
/// toolbar, E on it opens the CORE tab on it, STORE ALL loads the bag's ore into it, the Big Core is ordered with a click on
/// its own screen at eye height, and it plans the sub-parts and makes the core. With the level for it, a node is unlocked on
/// the TECH tab by clicking it. The Skiff set down whole (printed), picked on the CORE tab: its NUMBERS page shows its four numbers and lift margin.
/// Crafting runs faster (printed); weather calm and creatures held still (printed).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/TabMenuTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class TabMenuTest : FocusScene
{
    const double CraftScale = 40;
    protected override double WatchdogMinutes => 8;

    Game.Game _game;
    Driver Drive => Play.Drive;
    Device _fab;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin(CraftScale)) yield return x;
        _game = Play.Game;
        Quiet(_game);
        foreach (int x in StandAt(_game, Play.FlatSpot(_game.Start, 40f, Rolled.Next(6), span: 10f))) yield return x;
        foreach (int x in Tabs()) yield return x;
        foreach (int x in Fabricator()) yield return x;
        if (_fab != null) foreach (int x in CorePanel()) yield return x;
        foreach (int x in Tech()) yield return x;
        foreach (int x in VesselNumbers()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>What a bill of items is made from, all the way down, given into the bag (set-up, printed).</summary>
    void Give(string item, int n)
    {
        Bill raw = _game.Zone.Data.Items.Graph.Expand(Bill.Of((item, n))).Leaves;
        foreach (var (id, count) in raw) _game.Pack.Add(id, count);
        GD.Print($"  (set-up: what {n} {item} is made of, into the bag: {_game.Zone.Data.Items.Describe(raw, 8)})");
    }

    /// <summary>Tab opens on YOU; every tab opens by its own button.</summary>
    IEnumerable<int> Tabs()
    {
        foreach (int x in Drive.Tap(Key.Tab)) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
        TabMenu menu = _game.Menu;
        bool doll = _game.GetNodeOrNull<Paperdoll>("Paperdoll")?.Texture != null;
        Check(menu.IsOpen && menu.Tab == MenuTab.You && menu.RectOf($"bag:{Slice.Items.PlayerInventory.ToolbarSlots}") != null && menu.RectOf("bar:0") != null && doll && menu.RectOf("you:fab") != null,
            $"Tab opens the menu on YOU: the bag, the toolbar, the paperdoll{(doll ? "" : " (none)")} and the suit fabricator");
        foreach (MenuTab tab in Enum.GetValues<MenuTab>().Reverse())
        {
            foreach (int x in Play.OpenMenu(tab)) yield return x;
            Check(menu.IsOpen && menu.Tab == tab, $"the {tab.ToString().ToUpperInvariant()} tab opens by its own button");
        }
        foreach (int x in Play.CloseMenu()) yield return x;
    }

    /// <summary>The suit fabricator makes a survival constructor from the ore in the bag; set down on open ground from the toolbar.</summary>
    IEnumerable<int> Fabricator()
    {
        Give("survival-constructor", 1);
        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Play.Order("fab", "survival-constructor", 1)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        foreach (int x in Play.WaitFor(() => _game.Pack["survival-constructor"] > 0, 60)) yield return x;
        Check(_game.Pack["survival-constructor"] == 1, "the suit fabricator makes a survival constructor from the ore in the bag");
        if (_game.Pack["survival-constructor"] == 0) yield break;
        int slot = -1;
        foreach (int x in CoreScanStage.Hold(Play, "survival-constructor", s => slot = s)) yield return x;
        Vector3 look = _game.Survivor.WorldLook() with { Y = 0f };
        Vector3 spot = _game.Zone.Grounds.NaturalAt(_game.Survivor.WorldFeet.X + look.Normalized().X * 4f, _game.Survivor.WorldFeet.Z + look.Normalized().Z * 4f);
        var before = _game.Zone.Devices.ToList();
        foreach (int x in Play.PlaceOnGround(slot, spot)) yield return x;
        _fab = _game.Zone.Devices.FirstOrDefault(d => !before.Contains(d));
        Check(_fab != null && _game.Pack["survival-constructor"] == 0, $"on the toolbar, a click sets it down on open ground ('{_game.Builder.Verdict}')");
    }

    bool FabPanelOpen => _game.Menu.IsOpen && _game.Menu.Tab == MenuTab.Core && _game.Menu.Root.Core.Picked == _fab;

    /// <summary>E at the constructor's front (round another side if the ground stands in the way of the look, as a player would).</summary>
    IEnumerable<int> OpenFab()
    {
        foreach (var (x0, z0) in new[] { (0f, -1.4f), (1.6f, 0f), (-1.6f, 0f), (0f, 1.4f) })
        {
            Vector3 stand = _fab.GlobalTransform * new Vector3(x0, 0f, z0);
            foreach (int x in Play.WalkAround(_fab.GlobalPosition, stand, 2.6f)) yield return x;
            foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 5)) yield return x;
            foreach (Vector3 aim in new[] { _fab.Front, _fab.GlobalTransform * new Vector3(0f, 1.1f, 0f) })
            {
                foreach (int x in Drive.LookAt(aim, 6)) yield return x;
                foreach (int x in Drive.Tap(Key.E)) yield return x;
                foreach (int x in Drive.Wait(2)) yield return x;
                if (FabPanelOpen) yield break;
            }
        }
    }

    /// <summary>The constructor's CORE panel by E, STORE ALL, the Big Core ordered on its own screen, made from its sub-parts.</summary>
    IEnumerable<int> CorePanel()
    {
        Give("core", 1);
        foreach (int x in OpenFab()) yield return x;
        if (!Check(FabPanelOpen, $"E on it opens the Tab menu's CORE panel on it ('{_game.UsePrompt()}')")) yield break;
        Bill bag = _game.Pack.Storage.Contents;
        foreach (int x in Drive.ClickWidget("storage:store-all")) yield return x;
        var stored = bag.Where(kv => kv.Key != "sleeper-tool" && _game.Pack[kv.Key] == 0 && _fab.Storage.Count(kv.Key) >= kv.Value).Select(kv => kv.Key).ToList();
        Check(bag.Count(kv => kv.Key != "sleeper-tool") > 0 && stored.Count == bag.Count(kv => kv.Key != "sleeper-tool"), $"STORE ALL loads the bag's ore into it: {string.Join(", ", stored)} ({_fab.Storage.UsedSu:F0} SU)");
        foreach (int x in Play.CloseMenu()) yield return x;
        // Its own screen, at eye height on its mast: step up to it, look at the Big Core's +1, click.
        foreach (int x in Drive.WalkTo(_fab.GlobalTransform * new Vector3(0f, 0f, -1.4f), 0.4f, 15f)) yield return x;
        _game.MachineScreens.Sync();
        MachineScreens.Mounted screen = _game.MachineScreens.Screens.TryGetValue((_fab, Int3.Zero), out var m) ? m : null;
        if (screen != null) foreach (int x in Play.ScreenClick(screen, "order:screen:core:1", "screen:down")) yield return x;
        Check(screen != null && _fab.Constructor.Orders.Any(j => j.Item.Id == "core") && ScreenMount.AtEyeHeight(screen.Screen, _fab.GlobalPosition.Y, 0.15f, 15f),
            "its own screen, at eye height: +1 on the Big Core clicked there orders it");
        int parts = _fab.Constructor.SubParts.Count;
        foreach (int x in Play.WaitFor(() => _fab.Storage.Count("core") > 0, 120)) yield return x;
        Check(parts > 0 && _fab.Storage.Count("core") == 1, $"it plans the Big Core's {parts} lines of sub-parts by itself, and the core comes out");
    }

    /// <summary>The Skiff set down whole beside the sleeper (set-up, printed): picked on the CORE tab, its NUMBERS page shows its four numbers and its lift margin.</summary>
    IEnumerable<int> VesselNumbers()
    {
        Vector3 pad = Play.FlatSpot(_game.Survivor.WorldFeet, 20f, Rolled.Next(6), span: 10f);
        Playthrough.Clearing(_game.Zone, pad, 12f);
        GalHack.Structures.Structure plan = _game.Zone.Data.Blueprint(_game.Zone.Data.Rules.Build.StarterBlueprint);
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(plan), (pad + Vector3.Up * 2.5f).ToNumerics(), 0f, landed: true);
        GD.Print($"  (set-up: the {v.Name} set down whole at {pad})");
        foreach (int x in StandAt(_game, pad + new Vector3(7f, 0f, 0f))) yield return x;
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(v)) yield return x;
        foreach (int x in Drive.ClickWidget("core:page:numbers")) yield return x;
        Gui.Measure = true; // (the menu keeps what it wrote only while measured)
        foreach (int x in Drive.Wait(3)) yield return x;
        var shown = _game.Menu.Root.Gui.Texts.Select(t => t.Text).ToHashSet();
        Gui.Measure = false;
        string[] rows = { "ACCEL F / B", "ACCEL UP / SIDE", "TURN", "TOP SPEED", "LIFT MARGIN" };
        Check(_game.Menu.Root.Core.Picked == v && rows.All(shown.Contains), $"the CORE tab's NUMBERS page on the {v.Name} shows its four numbers and its lift margin ({string.Join(", ", rows.Where(shown.Contains))})");
        foreach (int x in Play.CloseMenu()) yield return x;
    }

    /// <summary>With the level a node opens at reached (set-up, printed), it is unlocked on the TECH tab by a click on it.</summary>
    IEnumerable<int> Tech()
    {
        const string node = "fabricator-t1";
        int level = _game.Progress.Node(node).Level;
        _game.Progress.Earn(_game.Progress.Rules.XpFor(level) - _game.Progress.State.Xp + 1, "set-up", scaled: false);
        GD.Print($"  (set-up: experience to level {_game.Progress.Level}, {_game.Progress.Points} points)");
        bool was = _game.Progress.IsUnlocked(node);
        foreach (int x in Play.Unlock(node)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Check(!was && _game.Progress.IsUnlocked(node), $"at level {level}, a click on {_game.Progress.Node(node).Name} on the TECH tab unlocks it ({_game.Progress.Points} points left)");
    }
}
