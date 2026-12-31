using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;

using PlanetSurface;
using Slice.Game;
using Slice.Items;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Every list of items opens with its pictures there (root-fix-tasks.md, T4.10; owner, 16 Dec: "you can actually see it loading each item
/// individually in storage or in fab lists"): the bag and toolbars, the fabricator, the blocks, a full storage, the longest fabricator
/// list, a container, tech, blueprints, the shape and device tables and the deco gallery, each opened, scrolled and filtered, has every
/// picture it asks for the first time it draws.
/// -- --shots=DIR (windowed) saves the first frame a full storage, the blocks and the shapes draw.
/// -- --times=1 prints the longest tick of each list's first opening (T4.10, "A list's page opens without a hitch"), its thread's own time;
/// --library=DIR with that folder's blueprints as the saved ones.
/// </summary>
public partial class ItemListTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver Drive => Play.Drive;

    readonly HashSet<string> _opened = new();
    readonly List<string> _late = new();

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        // (Their textures are made on the main thread, all 900 in about 80 ms: a frozen frame, had the world's loading not made them a few a frame.)
        Check(ItemIcons.Shared.LeftWhenAsked == 0, $"the pictures' textures are made a few a frame while the world loads, none left to make in one frame when play begins ({ItemIcons.Shared.LeftWhenAsked} left)");
        OwnPictures();
        Quiet(_game);
        foreach (int x in StandAt(_game, Play.FlatSpot(_game.Start, 40f, Rolled.Next(6), span: 10f))) yield return x;
        Vessel v = SetUp();
        if (Arg("library") is string library)
        {
            var kept = _game.Menu.Root.Blueprints.Library;
            kept.UseFolder(library);
            GD.Print($"TIMES the library: {kept.Starters.Count} starters and {kept.Yours.Count} saved, {kept.All.Sum(e => e.Blocks)} blocks in all, the biggest {kept.All.Max(e => e.Blocks)}");
        }
        while (Arg("times") != null && !AheadOfTime.Done) yield return 0;
        foreach (int x in Drive.Wait(60)) yield return x;
        foreach (int x in Tour(v)) yield return x;
        Check(_opened.Count >= 12 && _late.Count == 0, $"every list opens, scrolls and filters with every picture there the first time it draws ({_opened.Count} lists{(_late.Count == 0 ? "" : "; not: " + string.Join("; ", _late))})");
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>What an item's picture is drawn from, for each of them: none is the crystal that once stood in for whatever had no picture of its own; a decoration's is its piece's.</summary>
    void OwnPictures()
    {
        const string StandIn = "723EAEAA71735526"; // that crystal's shape, as the pictures' prints have it
        var prints = Tools.PictureStudio.Prints();
        List<ItemDef> all = _game.Zone.Data.Items.Items.ToList();
        string Name(ItemDef i) { var (folder, id) = ItemIcons.FileOf(i); return $"{folder}/{id}"; }
        var bare = all.Where(i => !prints.TryGetValue(Name(i), out Tools.PicturePrint p) || p.Exact == StandIn).Select(i => i.Id).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var read = ItemIcons.Read();
        double reading = clock.Elapsed.TotalMilliseconds;
        new ItemIcons(read).Make(double.MaxValue);
        GD.Print($"  ({read.Count} pictures: read in {reading:F0} ms, their textures made in {clock.Elapsed.TotalMilliseconds - reading:F0} ms; {all.Count(i => i.IsDecoPiece)} of {all.Count} items are decorations)");
        Check(bare.Count == 0 && all.Where(i => i.IsDecoPiece).All(i => Name(i) == $"pieces/{i.BlockId}"),
            $"every item has a picture of its own, a decoration its piece's ({all.Count} items; {bare.Count} without: {string.Join(", ", bare.Take(6))})");
    }

    /// <summary>A base with the best fabricator and a storage of one of everything, the bag as full as it goes, what each table opens on on the toolbar (set-up, printed).</summary>
    Vessel SetUp()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Store" };
        for (int x = -6; x <= 6; x++) for (int z = -3; z <= 3; z++) s.Set(new Int3(x, -1, z), Building.Make(s, cat.Type("steel")));
        s.Set(Int3.Zero, Building.Make(s, cat.CoreType));
        s.SetCore(Int3.Zero, s.Get(Int3.Zero), Claim.Sleepers);
        Building.Place(s, new Int3(-6, 0, -2), Building.Make(s, cat.Type("container-t4")), Claim.None);
        Building.Place(s, new Int3(3, 0, -2), Building.Make(s, cat.Type("fabricator-t3")), Claim.None);
        s.DirtyChunks.Clear();
        Vector3 feet = _game.Survivor.WorldFeet;
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (feet + new Vector3(0f, 0.5f, 7f)).ToNumerics(), 0f);
        List<ItemDef> all = _game.Zone.Data.Items.Items.ToList();
        foreach (string id in new[] { Play.BlockItem("iron-plated"), Play.BlockItem("door-plain-1x2x1"), Play.BlockItem("healing-booth"), Play.BlockItem("gun-gatling"), DecoCatalogue.UniversalItem })
        {
            _game.Pack.Add(id, 2);
            _game.Pack.Grid.Reconcile();
            ItemGrid.Move(_game.Pack.Grid, Play.BagSlotOf(id), _game.Pack.Grid, Enumerable.Range(0, PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].IsEmpty), 2);
        }
        foreach (ItemDef i in all) _game.Pack.Add(i.Id, 1);
        int bag = all.Count(i => _game.Pack.Has(i.Id)), stored = all.Count(i => v.Storage.Add(i.Id, 1) > 0);
        _game.Pack.Grid.Reconcile();
        if (v.Machines.Count != 1 || stored < all.Count) Fail($"set-up: a base with a fabricator and room for one of everything ({v.Machines.Count} fabricators, {stored} of {all.Count} kinds stored)");
        GD.Print($"  (set-up: a base with a fabricator holds {stored} kinds of item, the bag {bag})");
        return v;
    }

    /// <summary>Every list once.</summary>
    IEnumerable<int> Tour(Vessel v)
    {
        Ui.TabMenu menu = _game.Menu;
        IEnumerable<int> Click(string id) => Drive.ClickWidget(id);
        IEnumerable<int> Do(Action act) { act(); yield return 0; }

        foreach (int x in Judged("bag and fabricator", Play.OpenMenu(MenuTab.You))) yield return x;
        foreach (int x in Judged("fabricator scrolled", Click("fab:down"))) yield return x;
        foreach (int x in Judged("blocks", Click("you:blocks"), "blocks")) yield return x;
        foreach (int x in Judged("blocks scrolled", Click("palette:down"))) yield return x;
        foreach (int x in Click("you:fab")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;

        foreach (int x in Judged("full storage and longest fabricator list", Do(() => menu.OpenCore(v)), "storage")) yield return x;
        for (int i = 0; i < 3; i++) foreach (int x in Judged("storage scrolled", Click("store:down"))) yield return x;
        for (int i = 0; i < 3; i++) foreach (int x in Judged("fabricator list scrolled", Click("core:down"))) yield return x;
        foreach (ItemGroup group in ItemView.Groups)
        {
            string cat = group.ToString().ToLowerInvariant();
            foreach (string list in new[] { "storage", "recipes:core" })
            {
                foreach (int x in Judged($"{list} filtered", Click($"{list}:cat:{cat}"))) yield return x;
                foreach (int x in Click($"{list}:cat:all")) yield return x;
            }
        }
        foreach (int x in Judged("container beside the bag", Click("storage:open"))) yield return x;
        foreach (int x in Click("box:close")) yield return x;

        foreach (int x in Judged("tech", Play.OpenMenu(MenuTab.Tech))) yield return x;
        foreach (string tab in menu.Root.WidgetIds.Where(w => w.StartsWith("tech:tab:")).ToList()) foreach (int x in Judged("tech's tabs", Click(tab), tab.Replace(':', '-'))) yield return x;
        foreach (int x in Judged("blueprints", Play.OpenMenu(MenuTab.Blueprints))) yield return x;
        foreach (int x in Judged("a blueprint's bill", Click("bp:entry:1"))) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;

        foreach (var (name, item) in new[] { ("shapes", "iron-plated"), ("a door's sizes", "door-plain-1x2x1"), ("a healing booth's styles", "healing-booth"), ("weapons", "gun-gatling") })
        {
            string id = Play.BlockItem(item);
            foreach (int x in Play.Select(Enumerable.Range(0, PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].Item == id))) yield return x;
            foreach (int x in Judged(name, Drive.Tap(Key.B), name)) yield return x;
            for (int p = 1; p < menu.Tiles.Pages.Count; p++) foreach (int x in Judged($"{name}, page turned", Drive.Tap(Key.N))) yield return x;
            foreach (int x in Drive.Tap(Key.B)) yield return x;
        }
        foreach (int x in Judged("deco gallery", Play.Select(Enumerable.Range(0, PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].Item == DecoCatalogue.UniversalItem)))) yield return x;
        for (int i = 0; i < 6; i++) foreach (int x in Judged("deco gallery scrolled", Do(() => _game.Builder.NextPiece(9)))) yield return x;
        foreach (int x in Play.Select(8)) yield return x;
    }

    /// <summary>A list opened (or scrolled, or filtered): what it asked for and had no picture of.</summary>
    IEnumerable<int> Judged(string list, IEnumerable<int> open, string shot = null)
    {
        int missed = ItemIcons.Shared.Missed;
        bool timed = Arg("times") != null && !_opened.Contains(list);
        ulong c = PlanetSurface.FrameProbe.Cycles();
        TimeSpan jit = System.Runtime.JitInfo.GetCompilationTime(true), gc = GC.GetTotalPauseDuration();
        (double Ms, double Jit, double Gc) worst = default;
        void Tick()
        {
            (ulong c2, TimeSpan jit2, TimeSpan gc2) = (PlanetSurface.FrameProbe.Cycles(), System.Runtime.JitInfo.GetCompilationTime(true), GC.GetTotalPauseDuration());
            double ms = (c2 - c) / PlanetSurface.FrameProbe.CyclesPerMs;
            if (ms > worst.Ms) worst = (ms, (jit2 - jit).TotalMilliseconds, (gc2 - gc).TotalMilliseconds);
            (c, jit, gc) = (c2, jit2, gc2);
        }
        foreach (int x in open) { yield return x; Tick(); }
        yield return 0; // (drawn)
        Tick();
        for (int i = 0; timed && i < 10; i++) { yield return 0; Tick(); }
        if (timed) GD.Print($"TIMES {list,-42} {worst.Ms,6:F1} ms ({worst.Jit:F1} of it compiling, {worst.Gc:F1} the collector){(worst.Ms > 1000.0 / 60 ? "  OVER" : "")}");
        if (Arg("shots") is string dir && shot != null) GetViewport().GetTexture().GetImage().SavePng($"{dir}/{shot}.png");
        foreach (int x in Drive.Wait(5)) yield return x;
        _opened.Add(list);
        if (ItemIcons.Shared.Missed > missed) _late.Add($"{list}, {ItemIcons.Shared.Missed - missed} with none");
    }
}
