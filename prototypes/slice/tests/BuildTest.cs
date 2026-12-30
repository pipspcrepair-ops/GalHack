using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using Survivor = Slice.Player.Survivor;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Blocks as items in the slice, and the storage model round them (a systems test: it hands over
/// items and teleports where a playthrough would take minutes, and says so). Pure checks first:
/// the shared grid's filter, sort and speed, the HUD's layout at every size, every device in all
/// 24 orientations. Then in a world: every structure starts with its core and takes only the
/// blocks its class allows; the toolbar you choose is the source you draw from, your bag or the
/// structure's one storage, inside its area only, and the two never merge; nothing is lost on the
/// way back; constructors stay on their own storage; filters, typing and tooltips through the menu.
/// </summary>
public partial class BuildTest : Node
{
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    ItemCatalogue Items => _game?.Zone.Data.Items ?? GameData.Shared.Items;
    Catalogue Blocks => GameData.Shared.Catalogue;
    PlayerInventory Pack => _game.Pack;
    Selection Picks => _game.Menu.Root.Gui.Picks;
    /// <summary>The item a block, by any id it has had, is placed from.</summary>
    string Item(string block) => Items.BlockItem(BuildingBridge.ItemBlockOf(Blocks.Type(block))).Id;

    const int WatchdogMinutes = 20;

    public override void _Ready()
    {
        // Its own time limit: a hung run quits itself.
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        // The game's fonts and shaders come from the pack: mounted before the HUD checks measure text in its faces, which run before
        // any game is made (unmounted, they measured Godot's plain face).
        Slice.Boot.ResourceMount.Mount();
        ProcessPhysicsPriority = 100;
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        if (Checks.Failures > 0) Diagnose();
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Diagnose()
    {
        if (_game?.Survivor == null) return;
        bool seen = _game.Zone.Look(_game.Survivor, 30f, GalHack.Physics.Engine.Mask.Solid, out LookHit look);
        GD.Print($"    (feet {_game.Survivor.WorldFeet}, eye {_game.Survivor.WorldEye()}, frame {_game.Survivor.Body.Frame?.Label}, selected {Pack.Selected} {Pack.InHand} hand {Pack.Hand}; look {(seen ? $"meets {look.Vessel?.Name ?? "ground"} at {look.Distance:F1} m" : "nothing")}; verdict \"{_game.Builder.Verdict}\"; target {_game.Builder.TargetVessel?.Name}, menu {_game.Menu.IsOpen})");
    }


    IEnumerable<int> Scenarios()
    {
        // -- --only=NAME runs one round alone, without the checks that need no world.
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..];
        if (only == null)
        {
            GD.Print("-- the HUD's layout --");
            HudChecks();
            GD.Print("-- filters and sorts on the shared grid --");
            FilterChecks();
            GD.Print("-- a big storage stays fast --");
            SpeedChecks();
            GD.Print("-- devices work whichever way they face --");
            OrientationChecks();
            GD.Print("-- lights: colour, animation and glowing paint --");
            LightChecks();
            GD.Print("-- the starter blueprints, and saving one --");
            BlueprintChecks();
            IconSourceChecks();
        }

        if (only == "icons")
        {
            // -- --only=icons: where the items' pictures come from, alone; no world.
            IconSourceChecks();
            yield break;
        }

        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        _game.Said += (text, _) => _said.Add(text);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        // (An airless world, --type barren, has no weather to calm.)
        if (_game.Zone.Weather.Bridge != null) _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Weather.Sim?.Snap(Weather.Model.WeatherKind.Clear);
        _game.Zone.Wildlife.Frozen = true;
        GD.Print("  (systems test: items are handed over and the sleeper teleported where a playthrough would spend minutes)");
        CompassAtStart();
        CompassFadeSweep();
        Check(Pack.Hand == HandKind.Empty && _game.ToolHint != null && Items.Item("sleeper-tool").Recipe.Inputs.Count == 0, "empty-handed, and the Sleeper tool's recipe is free");
        Check(_game.Controls.Primary == false && Pack.Storage.IsEmpty, "nothing carried at the start");
        foreach (int x in _play.MakeTool()) yield return x;
        Check(Pack.Hand == HandKind.Tool && _game.ToolHint == null, "made in the suit fabricator and put in hand: the hint goes");
        foreach (int x in _drive.Wait(3)) yield return x;
        OneHand("first tool in hand", _game.Hands.Shown); // (before anything else has been held)
        // Lost: the free recipe stays.
        Pack.Remove("sleeper-tool", 1);
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Pack.Hand == HandKind.Empty, "a lost tool leaves your hands empty");
        foreach (int x in _play.MakeTool()) yield return x;
        Check(Pack.Hand == HandKind.Tool, "and the free recipe replaces it");
        if (only == "screens")
        {
            // -- --only=screens: a base's ground founded, and the machine screens' checks.
            foreach (int x in Founding()) yield return x;
            foreach (int x in MachineScreenChecks()) yield return x;
            foreach (int x in DisplayChecks()) yield return x;
            yield break;
        }
        if (only == "ui")
        {
            // -- --only=ui: the UI round's checks alone.
            foreach (int x in UiRound()) yield return x;
            yield break;
        }
        if (only == "hud")
        {
            // -- --only=hud: the visor's layout and corners alone.
            HudBoxChecks();
            foreach (int x in HudCornerChecks()) yield return x;
            foreach (int x in HudBlockHealth()) yield return x;
            yield break;
        }
        if (only == "blueprints")
        {
            // -- --only=blueprints: the library's checks and the BLUEPRINTS tab's scenario alone.
            BlueprintChecks();
            foreach (int x in Blueprints()) yield return x;
            yield break;
        }
        // Each part runs whatever became of the one before it: one that throws fails by its own name, and the rest are still judged.
        IEnumerable<int> Tabs() { TechTabs(); yield break; }
        var parts = new List<(string Name, Func<IEnumerable<int>> Run)>
        {
            ("the base founded", Founding), ("the toolbar's sources", Sources), ("taking down", BackIntoInventories), ("areas", Areas), ("machines", Machines),
            ("the tech tree", Tabs), ("a device's tier", DeviceUnlock), ("the menus", MenuChecks), ("the UI round", UiRound), ("Creative", Creative), ("blueprints", Blueprints),
        };
        if (only == "base") parts.RemoveRange(7, 4); // -- --only=base: what is done at the founded base alone.
        foreach (var (name, run) in parts)
            foreach (int x in Part(name, run())) yield return x;
    }

    /// <summary>One part to its end. One that throws is a failure of its own, by its name, and ends there: what comes after it is still run.</summary>
    IEnumerable<int> Part(string name, IEnumerable<int> part)
    {
        using IEnumerator<int> run = part.GetEnumerator();
        while (true)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception e)
            {
                Fail($"{name} stopped partway, its checks from there not judged: {e}");
                more = false;
            }
            if (!more) yield break;
            yield return run.Current;
        }
    }

    // ---- Pure checks ---------------------------------------------------------------------------

    void HudChecks()
    {
        var sizes = new[] { new Vector2(1280, 720), new Vector2(1600, 900), new Vector2(1920, 1080), new Vector2(2560, 1440), new Vector2(1024, 768), new Vector2(3440, 1440) };
        const string longest = "BASE 1 TOOLBAR · Hardened steel block (large), inverted corner · 1200 in your stack · 34000 in Base 12";
        int checks = 0, was = Checks.Failures;
        foreach (Vector2 size in sizes)
            foreach (float scale in new[] { 0.75f, 1f, 1.25f, 1.5f })
            foreach (bool onCompass in new[] { false, true }) // MARKERS: WORLD, then COMPASS (its label rows under the strip)
            {
                HudLayout l = HudLayout.Compute(size, scale, onCompass);
                string problem = l.Problem(size);
                if (problem != null) Fail($"HUD at {size} scale {scale}: {problem}");
                int font = (int)(16 * l.Scale);
                string fitted = HudLayout.Fit(DiegeticUi.Theme.UiTheme.Label, font, longest, l.ItemLine.Size.X);
                if (DiegeticUi.Theme.Paint.TextWidth(DiegeticUi.Theme.UiTheme.Label, font, fitted) > l.ItemLine.Size.X + 0.5f) Fail($"HUD at {size} scale {scale}: the long line overflows its box");
                checks++;
            }
        Check(Checks.Failures == was, $"gauges, icons, surroundings, toolbar, item line, hints, shapes, lines and the notices never overlap or leave the window ({checks} sizes and scales, in both markers modes), and the longest line fits its box");
    }

    ItemGrid BigGrid(int perItem, out SharedStorage storage)
    {
        storage = SharedStorage.Unbounded(Items, "test");
        foreach (ItemDef i in Items.Items) storage.Add(i.Id, i.StackSize * perItem);
        var grid = new ItemGrid(storage, 8, 6, 0, growable: true);
        grid.Reconcile();
        return grid;
    }

    void FilterChecks()
    {
        ItemGrid grid = BigGrid(1, out SharedStorage storage);
        Bill before = storage.Contents;
        var view = new ItemView();
        bool Shows(Func<ItemDef, bool> test) => view.Visible(grid).Select(i => Items.Item(grid[i].Item)).All(test);
        Check(view.Visible(grid).Count == grid.Count, "unfiltered and as arranged, every slot shows");
        view.Text = "PlAtEd";
        Check(view.Visible(grid).Count > 0 && Shows(i => i.Name.Contains("plated", StringComparison.OrdinalIgnoreCase) || ItemView.CategoryWords(i).Contains("plated")), $"text filter, case-insensitive: \"PlAtEd\" shows {view.Visible(grid).Count} stacks, all plated");
        view.Text = "raw";
        Check(view.Visible(grid).Count > 0 && Shows(i => i.Category == ItemCategory.Raw), "text filter on a category name: \"raw\" shows raw items");
        view.Text = "";
        foreach (ItemGroup g in ItemView.Groups)
        {
            view.Show = g;
            int n = view.Visible(grid).Count;
            Check(Shows(i => ItemView.GroupOf(i) == g) && (n > 0 || g == ItemGroup.Other), $"category {ItemView.GroupName(g)}: {n} stacks, all of it");
        }
        view.Show = ItemGroup.Ores | ItemGroup.Ammo;
        Check(Shows(i => i.Category is ItemCategory.Raw or ItemCategory.Ammo), "two categories together");
        view.Show = ItemGroup.Deco;
        view.Text = "office";
        Check(view.Visible(grid).Count > 0 && Shows(i => i.Family == BlockFamily.Deco), "a category and text together: deco, \"office\"");
        view.Clear();

        var names = new Func<int, ItemDef>(i => Items.Item(grid[i].Item));
        bool Sorted<T>(Func<ItemDef, int, T> key, IComparer<T> cmp)
        {
            var list = view.Visible(grid).ToList();
            for (int k = 1; k < list.Count; k++)
                if (cmp.Compare(key(names(list[k - 1]), grid[list[k - 1]].Count), key(names(list[k]), grid[list[k]].Count)) > 0) return false;
            return list.Count > 0;
        }
        view.Sort = ItemSort.Name;
        Check(Sorted((i, _) => i.Name, StringComparer.OrdinalIgnoreCase), "sort by name");
        view.Sort = ItemSort.Category;
        Check(Sorted((i, _) => (int)i.Category, Comparer<int>.Default), "sort by category");
        view.Sort = ItemSort.Quantity;
        Check(Sorted((_, n) => -n, Comparer<int>.Default), "sort by quantity, most first");
        view.Sort = ItemSort.Mass;
        Check(Sorted((i, n) => -i.MassKg * n, Comparer<double>.Default), "sort by the stack's mass, heaviest first");
        view.Sort = ItemSort.Rarity;
        Check(Sorted((i, _) => -(int)i.Rarity, Comparer<int>.Default), "sort by rarity, rarest first");
        view.Sort = ItemSort.Recent;
        storage.Add("iron-ore", 1);
        grid.Reconcile();
        Check(names(view.Visible(grid)[0]).Id == "iron-ore", "sort by recently added: what just came in is first");
        storage.Remove("iron-ore", 1);
        grid.Reconcile();
        view.NextSort();
        Check(view.Sort == ItemSort.Slot, "one click steps through the sorts, back round to as arranged");
        Check(storage.Contents.Equals(before), "filtering and sorting never change what is stored");

        // Moves under a filter act on what is shown.
        SharedStorage to = SharedStorage.Unbounded(Items, "other");
        var other = new ItemGrid(to, 8, 6, 0, growable: true);
        view.Text = "iron";
        var shown = new HashSet<int>(view.Visible(grid));
        Bill moved = ItemGrid.MoveAll(grid, other, true, shown.Contains);
        Check(!moved.IsEmpty && moved.Ids.All(id => Items.Item(id).Name.Contains("iron", StringComparison.OrdinalIgnoreCase) || ItemView.CategoryWords(Items.Item(id)).Contains("iron")) && to.Contents.Equals(moved),
            $"take-all under a filter takes only what is shown ({shown.Count} stacks)");
        view.Clear();
    }

    void SpeedChecks()
    {
        ItemGrid grid = BigGrid(8, out SharedStorage storage);
        var view = new ItemView { Text = "steel", Sort = ItemSort.Name };
        double Best(Action a)
        {
            double best = double.MaxValue;
            for (int r = 0; r < 5; r++)
            {
                var w = Stopwatch.StartNew();
                a();
                best = Math.Min(best, w.Elapsed.TotalMilliseconds);
            }
            return best;
        }
        double reconcile = Best(() => { storage.Remove("iron-ore", 1); grid.Reconcile(); });
        double filter = Best(() => { storage.Add("iron-ore", 1); view.Visible(grid); });
        double cached = Best(() => view.Visible(grid));
        double typing = Best(() => { view.Text = view.Text == "steel" ? "iron" : "steel"; view.Visible(grid); });
        GD.Print($"  {grid.Used} stacks of {Items.Items.Count} kinds: a change reconciles in {reconcile:F2} ms, filters and sorts in {filter:F2} ms, redraws cached in {cached:F4} ms, retypes in {typing:F2} ms");
        Check(grid.Used > 2000, $"a storage of thousands of stacks ({grid.Used})");
        Check(reconcile < 8 && filter < 12 && typing < 12 && cached < 0.2, "no hitch: every step well inside a frame, and a redraw with nothing changed is nearly free");
    }

    /// <summary>Every device, in all 24 orientations, on a small and a large grid: the same stats; a thruster only changes axis.</summary>
    void OrientationChecks()
    {
        int devices = 0, failed = Checks.Failures;
        foreach (BlockType type in Blocks.Types.Where(t => t != null && !t.IsArmor && !t.IsCore))
        {
            var seen = new HashSet<string>();
            var axes = new HashSet<Dir>();
            int placed = 0;
            for (int rot = 0; rot < Orientations.Count; rot++)
            {
                var s = new Structure(Blocks) { Mode = CoreMode.Flight };
                Building.Place(s, Int3.Zero, Building.Make(s, Blocks.CoreType), Claim.Sleepers);
                Block b = Building.Make(s, type, null, rot);
                Int3? cell = null;
                foreach (Dir d in Dirs.All)
                {
                    Int3 at = Footprint.AnchorFor(type, rot, d.Vec(), d);
                    if (Building.Check(s, at, b) == PlaceError.None) { cell = at; break; }
                }
                if (cell == null) { Fail($"{type.Id} in orientation {rot} attaches to no face of the core"); continue; }
                Building.Place(s, cell.Value, b, Claim.None);
                placed++;
                StructureStats st = StructureStats.Compute(s);
                var spec = new StructureVessel(s, GameData.Shared.Handling);
                double thrust = st.Thrust.Sum();
                seen.Add(string.Join("|", st.PowerOut, st.PowerUse, st.StorageCapacity, st.Mass, thrust,
                    st.Containers, st.Generators, st.Lights, st.LifeSupportAir, BuildingBridge.MachinesOn(Items, s).Count(),
                    spec.Gyros.Sum(g => g.Torque), spec.HoverEngines.Count, spec.LandingGear.Count, s.Blocks().Count(x => s.TypeOf(x.block).IsCommandChair)));
                if (type.IsThruster) axes.Add(Orientations.ToWorld(rot, Dir.NegZ));
            }
            devices++;
            if (placed == Orientations.Count && seen.Count != 1) Fail($"{type.Id}: its stats change with its facing: {string.Join(" / ", seen.Take(3))}");
            if (type.IsThruster && axes.Count != 6) Fail($"a thruster's axis should follow its facing: {axes.Count} axes");
        }
        Check(Checks.Failures == failed, $"{devices} device types in all {Orientations.Count} orientations: the same power, storage, crafting, control and torque; a thruster changes only its axis");
        // A chair gives no air: only a sealed room does.
        var room = new Structure(Blocks) { Mode = CoreMode.Flight };
        Building.Place(room, new Int3(0, -1, 0), Building.Make(room, Blocks.CoreType), Claim.Sleepers);
        // The shell round a 1x2x3 chair: its cells are x 0, y 0..1, z 0..2.
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 2; y++)
                for (int z = -1; z <= 3; z++)
                    if ((x != 0 || z is < 0 or > 2 || y is -1 or 2) && !(x == 0 && y == -1 && z == 0) && !room.Has(new Int3(x, y, z)))
                        Building.Place(room, new Int3(x, y, z), Building.Make(room, Blocks.Type("steel")), Claim.None);
        Int3 chair = new(0, 0, 0);
        Check(Building.Place(room, chair, Building.Make(room, Blocks.Type("command-chair")), Claim.None) == PlaceError.None, "a 1x2x3 command chair fits a 1 m wide, 2 m tall, 3 m deep space");
        Check(Rooms.Detect(room).Sealed.Any(r => r.Cells.Contains(chair)), "a command chair inside a sealed shell sits in a sealed room");
        Building.Remove(room, new Int3(1, 1, 1), null);
        Check(!Rooms.Detect(room).Sealed.Any(r => r.Cells.Contains(chair)), "open a hole and the room leaks: the chair is no help");
        Check(Blocks.TryGetType("cockpit", out BlockType old) && old.Id == "command-chair", "old blueprints' cockpit id reads as the command chair");
    }

    // ---- In the world ----------------------------------------------------------------------------

    void Teleport(Vector3 feet) => _game.Survivor.PlaceOutside(feet.ToNumerics());

    /// <summary>The ground as it stands (the natural height, or lower where the site was levelled).</summary>
    Vector3 Ground(Vector3 at)
    {
        Vector3 natural = _game.Zone.Grounds.NaturalAt(at.X, at.Z);
        var hit = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(natural + Vector3.Up * 1f, natural + Vector3.Down * 30f, GalHack.Physics.Layers.World));
        return (hit.Count > 0 ? (Vector3)hit["position"] : natural) + Vector3.Up * 0.1f;
    }

    /// <summary>Digs the ground down to the site's height, as a builder would cut a pad into a slope.</summary>
    void LevelSite(float radius)
    {
        int y0 = (int)MathF.Floor(_site.Y), r = (int)radius;
        var cells = new List<TerrainDigging.Terrain.Int3>();
        for (int dx = -r; dx <= r; dx++)
        for (int dz = -r; dz <= r; dz++)
        {
            int x = (int)MathF.Floor(_site.X) + dx, z = (int)MathF.Floor(_site.Z) + dz;
            int top = (int)MathF.Ceiling(_game.Zone.Grounds.Natural(x + 0.5f, z + 0.5f));
            for (int y = y0; y <= top; y++) cells.Add(new TerrainDigging.Terrain.Int3(x, y, z));
        }
        _game.Zone.Edits.DigCells(cells);
    }

    IEnumerable<int> StandAt(Vector3 at)
    {
        Teleport(Ground(at));
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>A point by the base in the metres this test was written in, on 2 m cells: the same cells on today's grid.</summary>
    N.Vector3 OnBase(float x, float y, float z) => new N.Vector3(x, y, z) * (_base.Structure.Grid.CellSize / 2f);

    /// <summary>Stands at a point by the base (see <see cref="OnBase"/>), on the ground.</summary>
    IEnumerable<int> StandByBase(float x, float z)
    {
        foreach (int t in StandAt(_base.ToWorld(OnBase(x, 0, z)))) yield return t;
    }

    /// <summary>Gets a stack of an item into the bag and onto a toolbar slot through the menu.</summary>
    IEnumerable<int> Carry(string item, int n, int slot)
    {
        Pack.Add(item, n);
        foreach (int x in _play.ToToolbar(item, slot)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
    }

    Vessel _base, _craft, _hover, _capital;
    Vector3 _site;

    IEnumerable<int> Founding()
    {
        GD.Print("-- every structure starts with its core --");
        // Flat right across the base and the spots to stand at round it: on a slope the ground
        // buries its lowest blocks and stands between you and them. Any slope left is cut away.
        // Ground that won't be dug (a road's bed, a pad) or anything standing there (a ruin's stump, a wreck) spoils the site: then on to another.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            _site = _play.FlatSpot(_game.Start, 70f + attempt * 30f, 0.6f + attempt * 1.7f, 0.4f, span: 14f);
            foreach (int x in StandAt(_site + new Vector3(6, 0, 0))) yield return x;
            LevelSite(14f);
            Playthrough.Clearing(_game.Zone, _site, 16f); // boulders too (a fresh crater throws them round its rim): they stand between you and the blocks
            foreach (int x in _drive.UntilSettled()) yield return x;
            _site = Ground(_site);
            float ridge = 0f;
            bool standing = false;
            for (int k = 0; k < 16; k++)
            {
                var way = new Vector3(MathF.Cos(k * 0.3927f), 0f, MathF.Sin(k * 0.3927f));
                standing |= _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(_site + Vector3.Up * 1.2f, _site + Vector3.Up * 1.2f + way * 12f, GalHack.Physics.Layers.World)).Count > 0;
                for (float r = 2f; r <= 12f; r += 2f)
                    ridge = MathF.Max(ridge, MathF.Abs(Ground(new Vector3(_site.X + way.X * r, 0f, _site.Z + way.Z * r)).Y - _site.Y)); // the ground as dug
            }
            // The look from where the sleeper stands meets the ground at the site, not over a fall in it on ground past a block's reach.
            Vector3 eye = _game.Survivor.WorldEye();
            var look = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, eye + (_site - eye) * 2f, GalHack.Physics.Layers.World));
            float past = look.Count > 0 ? look["position"].AsVector3().DistanceTo(_site) : float.PositiveInfinity;
            if (ridge < 0.6f && !standing && past < 1.5f) break;
            GD.Print($"  (the site at {_site} keeps {ridge:F1} m of ground{(standing ? " and something standing on it" : "")}, a look at it meets the ground {past:F1} m from it: on to another)");
        }
        foreach (int x in StandAt(_site + new Vector3(6, 0, 0))) yield return x;
        string steel = Item("steel");
        foreach (int x in Carry(steel, 12, 2)) yield return x;
        int structures = _game.Zone.Vessels.Count;
        foreach (int x in _play.Select(2)) yield return x;
        foreach (int x in _drive.LookAt(_site, 8)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Zone.Vessels.Count == structures && Pack[steel] == 12 && _game.Builder.Verdict.Contains("CORE FIRST"),
            $"a block can't be placed in the open without a structure: \"{_game.Builder.Verdict}\"");

        foreach (int x in Carry("core", 1, 4)) yield return x;
        // The base this test founds: the world may already hold others (a hulk, a faction's, a claimable one).
        var existing = new HashSet<Vessel>(_game.Zone.Vessels);
        foreach (int x in _play.PlaceOnGround(4, _site)) yield return x;
        _base = _game.Zone.Vessels.FirstOrDefault(v => !existing.Contains(v) && v.IsBase && v != _game.Bunker?.Ruin && !v.IsWreck);
        Check(_base != null && _base.Structure.Mode == CoreMode.Base && Pack["core"] == 0,
            "the core founds a base (anchored), and is used up");
        if (_base == null) yield break;

        // Building onto the founded structure works.
        bool on = false;
        foreach (int x in StandByBase(7, 1)) yield return x;
        foreach (int x in _play.PlaceBlock(2, _base, Int3.Zero, Dir.PosX, p => on = p)) yield return x;
        Check(on && Pack[steel] == 11, "a block goes onto the base's core, one item used");

        // The one core makes every structure: each is in whichever mode its core is set to.
        foreach (var (core, mode, slot, offset) in new[]
                 {
                     ("core", CoreMode.Flight, 5, new Vector3(7, 0, 0)), ("core", CoreMode.Hover, 6, new Vector3(-20, 0, 0)),
                     ("core", CoreMode.Flight, 7, new Vector3(0, 0, 20)),
                 })
        {
            // The first craft right beside the base, inside its area (a flat spot keeps 14 m from every structure), on the ground as
            // the site's levelling left it (the undug ground's height over a cut is air), and on its -X side: the test builds and
            // aims from the other two.
            Vector3 spot = slot == 5 ? Ground(_base.ToWorld(new N.Vector3(-offset.X, 0, 0))) : _play.FlatSpot(_site + offset, 4f, 1.4f, 0.5f);
            foreach (int x in StandAt(slot == 5 ? _base.ToWorld(new N.Vector3(-offset.X - 5f, 0, 0)) : spot + new Vector3(5, 0, 0))) yield return x;
            var before = _game.Zone.Vessels.ToList();
            foreach (int x in Carry(core, 1, slot)) yield return x;
            foreach (int x in _play.PlaceOnGround(slot, spot)) yield return x;
            Vessel v = _game.Zone.Vessels.FirstOrDefault(n => !before.Contains(n) && n.IsPlayers); // (a trader's ship may fly in meanwhile)
            v?.SwitchMode(mode);
            Check(v != null && v.Structure.Mode == mode,
                $"{Items.Item(core).Name} set to {mode} Mode: {v?.Name}");
            if (slot == 5) _craft = v;
            else if (slot == 6) _hover = v;
            else _capital = v;
        }
        Harness.Gathered(_game); // (each made a base and switched)
        if (_craft == null || _capital == null) yield break;

        // No block is limited to a mode: what used to be for one class goes on the other.
        foreach (int x in StandAt(_craft.Body.InParentPosition.ToGodot() + new Vector3(3, 0, 0))) yield return x;
        foreach (int x in Carry(Item("hover"), 1, 8)) yield return x;
        foreach (int x in _play.Select(8)) yield return x;
        foreach (int x in _drive.LookAt(_craft.Body.InParentPosition.ToGodot(), 8)) yield return x;
        Check(_game.Builder.TargetVessel == _craft && !_game.Builder.Verdict.Contains("only"), $"a hover plate goes on a craft in Flight Mode: \"{_game.Builder.Verdict}\"");
    }

    IEnumerable<int> Sources()
    {
        GD.Print("-- you choose the source: your stack, or the structure's storage --");
        string steel = Item("steel");
        // A container, so the base has a storage; its stock is the base's, not yours.
        foreach (int x in StandByBase(0, 8)) yield return x;
        Pack.Remove(steel, Pack[steel]);
        foreach (int x in Carry(Item("container"), 1, 2)) yield return x;
        bool on = false;
        foreach (int x in _play.PlaceBlock(2, _base, Int3.Zero, Dir.PosZ, p => on = p)) yield return x;
        foreach (int x in StandByBase(0, 11)) yield return x;
        Check(on && _base.Storage.CapacitySu > 0, "a container gives the base its one shared storage");
        _base.Storage.Add(steel, 5);
        _base.StorageGrid.Reconcile();

        // Your own toolbar uses your stack, and only that: a block onto the container's far end, wherever its size puts it.
        Int3 end = ContainerEnd();
        foreach (int x in Carry(steel, 2, 2)) yield return x;
        foreach (int x in _play.PlaceBlock(2, _base, end, Dir.PosZ, p => on = p)) yield return x;
        Check(on && Pack[steel] == 1 && _base.Storage.Count(steel) == 5, "placed from your toolbar: one from your stack, the base's storage untouched");
        Pack.Remove(steel, Pack[steel]);
        Pack.Grid.Reconcile();
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Pack.Grid[2].IsEmpty && Pack.Hand == HandKind.Empty, "the stack used up, the slot is empty");
        int count = _base.Structure.Count;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_base.Structure.Count == count && _base.Storage.Count(steel) == 5, "an empty stack can't place, and nothing silently comes from the base's storage");

        // The remote toolbar: set a slot by dragging the stack from the base's storage tab.
        Check(Pack.Linked == _base.Storage && _game.LinkedStructure == _base, "standing in its area, you are linked to the base");
        _game.Open(new OpenContainer { Title = "Base storage", Grid = _base.StorageGrid, Vessel = _base, Where = () => _base.Body.InParentPosition.ToGodot() });
        foreach (int x in _drive.Wait(2)) yield return x;
        int stack = _base.StorageGrid.IndexOf(steel);
        foreach (int x in _drive.DragWidget($"box:{stack}", "rbar:2")) yield return x;
        Check(Pack.Remote[2]?.ItemId == steel && Pack.Remote[2].Source == _base.Storage && _base.Storage.Count(steel) == 5, "dragging a stack onto the remote toolbar puts a reference there: nothing moves out of the storage");
        foreach (int x in _play.CloseMenu()) yield return x;
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        foreach (int x in _drive.Wait(1)) yield return x;
        Check(Pack.OnRemoteBar && Pack.Hand == HandKind.Block && Pack.HandSource == _base.Storage, "Y switches to the remote toolbar: the source is the base's storage");
        foreach (int x in _play.PlaceBlock(2, _base, end + new Int3(0, 0, 1), Dir.PosZ, p => on = p)) yield return x;
        Check(on && _base.Storage.Count(steel) == 4 && Pack[steel] == 0, "placed from the structure toolbar: one from the base's storage, your bag untouched");

        // No merging the other way: bag holds them, the structure toolbar still says none.
        _base.Storage.Remove(steel, 4);
        Pack.Add(steel, 3);
        foreach (int x in StandByBase(0, 14)) yield return x; // (clear of where the next block would go: standing in it is said first)
        foreach (int x in _drive.LookAt(_base.ToWorld(OnBase(0, 0, 7f)), 6)) yield return x;
        Check(_game.Builder.Verdict.Contains("STORAGE"), $"with none in the base's storage the structure toolbar refuses, though the bag holds some: \"{_game.Builder.Verdict}\"");
        count = _base.Structure.Count;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_base.Structure.Count == count && Pack[steel] == 3, "and nothing comes from your bag");
        _base.Storage.Add(steel, 4);
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Pack.Bar == BarSource.Personal, "Y again: back on your own toolbar");
        // A number tapped twice switches too.
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in _drive.Tap(Key.Key3)) yield return x;
        Check(Pack.Bar == BarSource.Personal, "the selected number tapped once stays on your toolbar");
        foreach (int x in _drive.Tap(Key.Key3)) yield return x;
        foreach (int x in _drive.Wait(1)) yield return x;
        Check(Pack.OnRemoteBar, "the selected number tapped twice switches toolbars too");
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        foreach (int x in _drive.Wait(1)) yield return x;

        // A remote core goes down only while its origin is in reach: a slot from a core you are not near is out of range.
        var far = new SharedStorage(Items, "Far core", 200);
        far.Add("core", 1);
        Pack.Bar = BarSource.Remote;
        Pack.SetRemote(6, far, "Far core", "core");
        Check(!Pack.RemoteReady(6), "a slot whose core you are not in the area of is out of range");
        foreach (int x in _drive.Tap(Key.Key7)) yield return x;
        foreach (int x in StandByBase(0, 13)) yield return x;
        foreach (int x in _drive.LookAt(_base.ToWorld(OnBase(4, -1f, 16)), 6)) yield return x;
        int all = _game.Zone.Vessels.Count;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Zone.Vessels.Count == all && far.Count("core") == 1, $"a core from a storage out of reach can't be set down: \"{_game.Builder.Verdict}\"");
        Pack.Bar = BarSource.Personal;
        Pack.ClearRemote(6);
        foreach (int x in RemoteRules()) yield return x;
        foreach (int x in StorageMenu()) yield return x;
        foreach (int x in DecoBlock()) yield return x;
    }


    /// <summary>The remote toolbar's own rules: empty it can't be opened, it closes with its last item, one slot per item and core, live counts, range, ammo order.</summary>
    IEnumerable<int> RemoteRules()
    {
        GD.Print("-- the remote toolbar's rules --");
        string steel = Item("steel"), rounds = "pistol-rounds";
        for (int i = 0; i < PlayerInventory.ToolbarSlots; i++) Pack.ClearRemote(i);
        Pack.Bar = BarSource.Personal;
        string refused = Pack.ToggleBar();
        Check(refused != null && Pack.Bar == BarSource.Personal, $"an empty remote toolbar can't be opened: \"{refused}\"");
        var other = new SharedStorage(Items, "Other core", 400);
        Pack.SetRemote(0, _base.Storage, _base.Name, steel);
        Pack.SetRemote(1, other, "Other core", steel);
        Pack.SetRemote(2, _base.Storage, _base.Name, steel);
        Check(Pack.Remote[0] == null && Pack.Remote[1].Source == other && Pack.Remote[2].Source == _base.Storage, "the same item from two cores takes two slots; from one core only one");
        Check(Pack.ColourOf(_base.Storage) != Pack.ColourOf(other), "each core has its own pip colour");
        int had = Pack.Remote[2].Count;
        _base.Storage.Add(steel, 3);
        Check(Pack.Remote[2].Count == had + 3, "a remote slot shows the storage's live count and refills with it");
        _base.Storage.Remove(steel, Pack.Remote[2].Count);
        Check(Pack.Remote[2].Count == 0 && Pack.Remote[2].ItemId == steel, "and falls to zero without losing its place");
        Check(Pack.ToggleBar() == null && Pack.OnRemoteBar, "with items on it the remote toolbar opens");
        Pack.Selected = 1;
        Pack.InRange = s => s == _base.Storage;
        Check(!Pack.HandUsable && !Pack.RemoteReady(1) && Pack.RemoteReady(2), "a slot whose core is out of the area greys out and can't be used");
        Pack.InRange = s => true;
        Pack.ClearRemote(1);
        Pack.ClearRemote(2);
        Check(Pack.Tick() && Pack.Bar == BarSource.Personal, "the remote toolbar closes by itself when its last item goes");
        // Ammo comes from the player first, then the gun's origin, then the nearest container in range.
        Pack.Remove(rounds, Pack[rounds]);
        Pack.Add(rounds, 2);
        _base.Storage.Remove(rounds, _base.Storage.Count(rounds));
        _base.Storage.Add(rounds, 5);
        other.Add(rounds, 5);
        Pack.SetRemote(3, _base.Storage, _base.Name, "sleeper-tool");
        Pack.Bar = BarSource.Remote;
        Pack.Selected = 3;
        int got = Pack.TakeAmmo(rounds, 6, new[] { other });
        Check(got == 6 && Pack[rounds] == 0 && _base.Storage.Count(rounds) == 1 && other.Count(rounds) == 5, "ammo: the player's two first, then four from the gun's origin");
        got = Pack.TakeAmmo(rounds, 4, new[] { other });
        Check(got == 4 && _base.Storage.Count(rounds) == 0 && other.Count(rounds) == 2, "then the rest from the nearest container in range");
        Pack.ClearRemote(3);
        Pack.Tick();
        Pack.Bar = BarSource.Personal;
        yield return 0;
    }

    /// <summary>The storage menu: a tab per container, drag or hover to send, partial moves say so, selection, double-click, right-drag amounts.</summary>
    IEnumerable<int> StorageMenu()
    {
        GD.Print("-- the storage menu --");
        string steel = Item("steel"), conc = Item("concrete");
        string tab = $"stab:{YouSection.TabKey(_base)}";
        string said = "";
        void Hear(string t, Godot.Color c) => said = t;
        _game.Said += Hear;
        foreach (int x in StandByBase(0, 11)) yield return x;
        Pack.Remove(steel, Pack[steel]);
        Pack.Remove(conc, Pack[conc]);
        _base.Storage.Remove(steel, _base.Storage.Count(steel));
        _base.Storage.Remove(conc, _base.Storage.Count(conc));
        Pack.Add(steel, 20);
        Pack.Add(conc, 6);
        Picks.Clear();
        ItemViews.Get("bag").Clear();
        _game.Menu.Open(MenuTab.You);
        foreach (int x in _drive.ClickWidget("you:fab")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(_game.Menu.RectOf(tab) != null, "the base's storage has a tab in the menu");
        int steelAt = Pack.Grid.IndexOf(steel), concAt = Pack.Grid.IndexOf(conc);

        // Hold something over a tab and it opens; let go on a slot to place it there.
        _base.StorageGrid.Reconcile();
        int free = Enumerable.Range(0, _base.StorageGrid.Count).First(i => _base.StorageGrid[i].IsEmpty);
        foreach (int x in _drive.DragWidgetVia($"bag:{steelAt}", tab, 40, $"box:{free}")) yield return x;
        Check(_game.Menu.Root.You.CurrentTab == YouSection.TabKey(_base), "hovering a held stack over a storage tab opens it");
        Check(_base.Storage.Count(steel) == 20 && Pack[steel] == 0, "and letting go on its slot places the stack in the base's storage");

        // Drop straight on a tab; right-drag takes half, Ctrl one, the wheel changes the amount.
        steelAt = Pack.Grid.IndexOf(steel);
        foreach (int x in _drive.DragWidget($"bag:{concAt}", tab)) yield return x;
        Check(_base.Storage.Count(conc) == 6 && Pack[conc] == 0, "dropping a stack on a tab sends it there");
        _base.Storage.Remove(steel, 20);
        Pack.Add(steel, 20);
        foreach (int x in _drive.Wait(2)) yield return x;
        steelAt = Pack.Grid.IndexOf(steel);
        foreach (int x in _drive.RightDragWidget($"bag:{steelAt}", tab)) yield return x;
        Check(_base.Storage.Count(steel) == 10 && Pack[steel] == 10, "right-drag takes half a stack");
        foreach (int x in _drive.RightDragWidget($"bag:{Pack.Grid.IndexOf(steel)}", tab, ctrl: true)) yield return x;
        Check(_base.Storage.Count(steel) == 11 && Pack[steel] == 9, "Ctrl + right-drag takes one");
        foreach (int x in _drive.RightDragWidget($"bag:{Pack.Grid.IndexOf(steel)}", tab, wheel: -3)) yield return x;
        Check(_base.Storage.Count(steel) == 11 + 2 && Pack[steel] == 7, $"the wheel changes the amount while holding it (half of 9 is 5, wheel -3 leaves 2; base has {_base.Storage.Count(steel)})");

        // A container that fills takes what fits and says so.
        var tinyStorage = new SharedStorage(Items, "Tiny", 2);
        var tiny = new ItemGrid(tinyStorage, 4, 1, 0, growable: false);
        Pack.Add(steel, 30);
        said = "";
        int moved = Slots.SendStacks(_game, Pack.Grid, new[] { Pack.Grid.IndexOf(steel) }, tiny, int.MaxValue);
        Check(moved < 37 && moved == tinyStorage.Count(steel) && Pack[steel] == 37 - moved && said.Contains("FULL"), $"a full container takes what fits, the rest stays, and a message says so: moved {moved}, \"{said}\"");

        // Selection: Ctrl+click adds, Shift+click ranges, Ctrl+A takes all that the filter shows.
        Pack.Add(conc, 4);
        Pack.Add("iron-bar", 5);
        Pack.Add("copper-bar", 5);
        foreach (int x in _drive.Wait(2)) yield return x;
        var order = new[] { steel, conc, "iron-bar", "copper-bar" }.Select(i => Pack.Grid.IndexOf(i)).OrderBy(i => i).ToList();
        foreach (int x in _drive.ClickWidgetWith($"bag:{order[0]}")) yield return x;
        foreach (int x in _drive.ClickWidgetWith($"bag:{order[2]}", ctrl: true)) yield return x;
        Check(Picks.Slots.SetEquals(new[] { order[0], order[2] }), "Ctrl+click adds a stack to the selection");
        foreach (int x in _drive.ClickWidgetWith($"bag:{order[1]}", shift: true)) yield return x;
        Check(Picks.Slots.Contains(order[1]) && Picks.Slots.Contains(order[0]), "Shift+click selects the range from the last click");
        ItemViews.Get("bag").Text = "bar";
        foreach (int x in _drive.Wait(2)) yield return x;
        Picks.Clear();
        Check(Picks.SelectAll() && Picks.Slots.Count == 2 && Picks.Slots.All(i => Pack.Grid[i].Item is "iron-bar" or "copper-bar"), $"Ctrl+A selects everything the text filter shows ({Picks.Slots.Count})");
        foreach (int x in _drive.DragWidget($"bag:{Picks.Slots.Min()}", tab)) yield return x;
        Check(_base.Storage.Count("iron-bar") >= 5 && _base.Storage.Count("copper-bar") >= 5 && Pack["iron-bar"] == 0 && Pack["copper-bar"] == 0, "dragging one selected stack sends them all");
        ItemViews.Get("bag").Clear();

        // Double-click sends a stack across to the open container.
        foreach (int x in _drive.ClickWidget(tab)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        int before = _base.Storage.Count(conc), carried = Pack[conc];
        foreach (int x in _drive.DoubleClickWidget($"bag:{Pack.Grid.IndexOf(conc)}")) yield return x;
        Check(carried > 0 && Pack[conc] == 0 && _base.Storage.Count(conc) == before + carried, $"double-click sends the stack across ({carried} moved, {Pack[conc]} left)");
        _game.Said -= Hear;
        Picks.Clear();
        foreach (int x in _play.CloseMenu()) yield return x;
        _base.Storage.Remove(steel, _base.Storage.Count(steel));
        Pack.Remove(steel, Pack[steel]);
    }

    /// <summary>The universal deco block: one item for every piece, a gallery to pick from, pieces on the grid, flat cost, real lights.</summary>
    IEnumerable<int> DecoBlock()
    {
        GD.Print("-- the universal deco block --");
        ItemDef block = Items.Item(DecoCatalogue.UniversalItem);
        Check(block.IsBlock && block.Family == BlockFamily.Deco && block.Recipe.Tier >= 1, $"one deco block item goes on every class of structure and needs a small constructor or better (tier {block.Recipe.Tier})");
        var survival = new Constructor(Items, Items.Machines.Get("survival"), SharedStorage.Unbounded(Items, "t"), new GameRules());
        var small = new Constructor(Items, Items.Machines.Get("small"), SharedStorage.Unbounded(Items, "t2"), new GameRules());
        Check(!survival.Knows(block) && small.Knows(block), "the survival tier doesn't make the deco block; the small constructor does");
        var pieces = Items.Items.Where(i => i.IsDecoPiece).ToList();
        Check(pieces.Count > 100 && !block.IsDecoPiece && pieces.All(p => p.Group != null), $"individual deco items ({pieces.Count}) are marked as pieces, kept off the constructor lists");
        Check(Items.Has("ceiling-light") && Items.Has("strip-light"), "ceiling lights and strip lights are in the deco catalogue");

        // The gallery.
        _game.Progress.AllOpen = true;
        var tool = _game.Builder;
        int all = tool.DecoChoices().Count;
        tool.DecoTheme = "industrial";
        int industrial = tool.DecoChoices().Count;
        Check(all > industrial && industrial >= 10 && tool.DecoThemes().Count > 5, $"the gallery filters by theme ({all} pieces, {industrial} industrial, {tool.DecoThemes().Count} themes)");
        tool.DecoTheme = null;

        // Pieces go on the grid: floor, wall and ceiling, and nothing overlaps.
        var deco = Decor.Shared.Catalogue;
        float cell = _base.Structure.Grid.CellSize;
        var crate = deco.Piece("cargo-crate");
        var onFloor = tool.PlanDeco(_base, crate, Int3.Zero, new Int3(0, 1, 0), 0);
        Check(onFloor.Why == null && onFloor.Cells.Count == 1 && Math.Abs(onFloor.Local.Origin.Y - cell * 0.5f) < 0.01f, $"a floor piece stands on the top face, one grid cell: {onFloor.Why} (y {onFloor.Local.Origin.Y})");
        var light = deco.Piece("ceiling-light");
        var up = tool.PlanDeco(_base, light, new Int3(0, 3, 0), new Int3(0, 2, 0), 0);
        Check(up.Why == null && Math.Abs(up.Local.Origin.Y - (2 * cell + cell * 0.5f - light.Height)) < 0.01f, $"a ceiling light hangs from the underside of the block above ({up.Why})");
        Check(tool.PlanDeco(_base, light, Int3.Zero, new Int3(0, 1, 0), 0).Why?.Contains("CEILING") == true, "a ceiling piece is refused on a floor face");
        Check(tool.PlanDeco(_base, crate, new Int3(0, 3, 0), new Int3(0, 2, 0), 0).Why?.Contains("FLOOR") == true, "a floor piece is refused under a ceiling");
        var panel = deco.Piece("junction-box");
        var wall = tool.PlanDeco(_base, panel, new Int3(5, 1, 0), new Int3(4, 1, 0), 0);
        Check(wall.Why == null && wall.Cells.Count >= 1, $"a wall piece mounts against a side face ({wall.Why})");

        // Placing through the game: one block each, flat, whatever the piece.
        int zmax = RowEnd().Z;
        foreach (int x in StandByBase(0, 2f * (zmax + 3))) yield return x; // (clear of the row's end, however long its blocks make it)
        Pack.Remove(block.Id, Pack[block.Id]);
        foreach (int x in Carry(block.Id, 2, 5)) yield return x;
        tool.DecoPieceId = "junction-box";
        tool.DecoYaw = 0;
        int decos = _base.Decos.Count;
        foreach (int x in _play.PlaceBlock(5, _base, new Int3(0, 0, zmax), Dir.PosZ)) yield return x;
        Check(_base.Decos.Count == decos + 1 && Pack[block.Id] == 1, $"a click sets the chosen piece on the grid and uses one deco block ({_base.Decos.Count - decos} placed, {Pack[block.Id]} blocks left; \"{tool.Verdict}\")");
        foreach (int x in _play.PlaceBlock(5, _base, new Int3(0, 0, zmax), Dir.PosZ)) yield return x;
        Check(_base.Decos.Count == decos + 1 && Pack[block.Id] == 1, "the same cell can't take a second piece, and no block is spent");
        DecoPlaced placed = _base.Decos.Last();
        _base.RemoveDeco(placed);
        Check(_base.Decos.Count == decos && !_base.DecoAt(placed.Cells[0], out _), "a piece taken down frees its cells");

        // Lights are real, and follow the structure's light switch.
        var lamp = tool.PlanDeco(_base, light, new Int3(0, 3, 0), new Int3(0, 2, 0), 0);
        DecoPlaced lit = _base.AddDeco("ceiling-light", new Int3(0, 2, 0), 0, lamp.Cells, lamp.Local);
        var lights = lit.Node.GetChildren().OfType<Light3D>().ToList();
        Check(lights.Count > 0 && lights.All(l => l.Visible), $"a ceiling light gives real light ({lights.Count} lamp)");
        _base.LightsOn = false;
        Check(lights.All(l => !l.Visible), "and goes dark with the structure's lights");
        _base.LightsOn = true;
        _base.RemoveDeco(lit);
        _game.Progress.AllOpen = false;
        Pack.Remove(block.Id, Pack[block.Id]);
    }
    /// <summary>The base's container's far cell, wherever its size puts it: what is built on along +Z goes onto this.</summary>
    Int3 ContainerEnd()
    {
        Structure bs = _base.Structure;
        return bs.TryGetBlock(new Int3(0, 0, 1), out Int3 box, out Block held) ? bs.CellsOf(box, held).MaxBy(c => c.Z) : new Int3(0, 0, 1);
    }

    /// <summary>The last block of the row built out from the core along +Z, whatever has been put on it or taken off by now.</summary>
    Int3 RowEnd()
    {
        int z = 0;
        while (_base.Structure.Has(new Int3(0, 0, z + 1))) z++;
        return new Int3(0, 0, z);
    }

    IEnumerable<int> BackIntoInventories()
    {
        GD.Print("-- taking down: nothing is lost --");
        string steel = Item("steel");
        // The core stays, however little is left on it.
        var (coreCell, coreBlock) = _base.Structure.Blocks().First(c => _base.Structure.TypeOf(c.block).IsCore);
        int vessels = _game.Zone.Vessels.Count, coreItems = Pack[PlayerInventory.Core];
        _game.Builder.Remove(_base, coreCell);
        Check(_base.Structure.Has(coreCell) && _game.Zone.Vessels.Count == vessels && Pack[PlayerInventory.Core] == coreItems,
            $"deconstruct refuses a core ({_base.Structure.TypeOf(coreBlock).Name}): it can only be destroyed or hijacked");
        // The blocks the sources were tried with, from the far end in, so that nothing is left hanging: the container, and what it holds, stays.
        Int3 end = ContainerEnd(), farther = end + new Int3(0, 0, 2), nearer = end + new Int3(0, 0, 1);
        bool taken = false;
        foreach (int x in StandByBase(6, 2f * farther.Z)) yield return x;

        // To the bag.
        int bag = Pack[steel];
        foreach (int x in _play.TakeDown(_base, farther, Dir.PosX, t => taken = t)) yield return x;
        Check(taken && Pack[steel] == bag + 1, $"deconstruct gives the block's item back to your bag (taken down {taken}, bag {bag} -> {Pack[steel]})");

        // A full bag: to the base's storage.
        Pack.Storage.Add("stone", Pack.Storage.RoomFor("stone"));
        Pack.Grid.Reconcile();
        int stored = _base.Storage.Count(steel), held = Pack[steel];
        foreach (int x in _play.TakeDown(_base, nearer, Dir.PosX, t => taken = t)) yield return x;
        Check(taken && _base.Storage.Count(steel) == stored + 1 && Pack[steel] == held,
            $"with a full bag, it goes to the structure's storage (taken down {taken}, storage {stored} -> {_base.Storage.Count(steel)} steel, bag {held} -> {Pack[steel]})");

        // Both full: a container on the ground.
        double room = _base.Storage.FreeSu;
        _base.Storage.Add("stone", (int)(room / Items.Item("stone").VolumeSu));
        int spills = _game.Zone.Loot.All.Count();
        foreach (int x in StandByBase(6, 2)) yield return x;
        foreach (int x in _play.TakeDown(_base, new Int3(1, 0, 0), Dir.PosX)) yield return x;
        Check(_game.Zone.Loot.All.Count() == spills + 1 && _game.Zone.Loot.All.Any(l => l.Grid.Storage.Count(steel) == 1), "with both full, it goes into a spill container on the ground: nothing lost");
        Pack.Storage.Remove("stone", Pack.Storage.Count("stone"));
        _base.Storage.Remove("stone", _base.Storage.Count("stone"));
        Pack.Grid.Reconcile();
        foreach (int x in _play.Tool(ToolMode.Gather)) yield return x;
    }

    /// <summary>No creature spawns within the clearance of a base, from its footprint's edge; a vessel keeps nothing away.</summary>
    void NoSpawnsByBases()
    {
        if (_base == null || _play.Lifeless("no creature spawns near a base")) return;
        GD.Print("-- no creature spawns near a base --");
        var patch = _game.Zone.Wildlife;
        patch.SyncBases();
        Wildlife.WildSim sim = patch.Sim;
        float clearance = sim.Data.Spawning.BaseClearance;
        Check(clearance > 0 && sim.Structures.Count(s => s.IsBase) == _game.Zone.Vessels.Count(v => v.IsBase && v.Structure.Core != null) && _game.Zone.Vessels.Contains(_game.Bunker.Ruin) && _game.Bunker.Ruin.IsBase,
            $"the wildlife sim knows every base and the start bunker ({sim.Structures.Count}), and keeps {clearance:F0} m clear of each");
        var (min, max) = _base.Structure.Bounds();
        Vector3 Edge(float past) => patch.PatchLocal(_base.ToWorld(StructureBridge.CellCenter(_base.Structure, max) + new N.Vector3(_base.Structure.Grid.CellSize * 0.5f + past, 0, 0)));
        // Judged on this base's own structure: another base, a town or the start bunker may be near too, and keeps its own zone.
        var mine = sim.Structures.Where(s => s.Name == _base.Name).ToList();
        Check(mine.Count > 0 && sim.InBaseZone(patch.PatchLocal(_base.ToWorld(StructureBridge.CellCenter(_base.Structure, min)))) && sim.InBaseZone(Edge(clearance - 2f))
              && Wildlife.BaseZones.Blocks(mine, Edge(clearance - 2f), clearance) && !Wildlife.BaseZones.Blocks(mine, Edge(clearance + 2f), clearance),
            "the zone runs from the footprint's edge, so a bigger base has a bigger zone");
        Wildlife.Species species = patch.Fauna.Species.First(s => s.Domestic == Wildlife.DomesticKind.None);
        int creatures = sim.Creatures.Count;
        var spawned = sim.SpawnGroup(species, Edge(4f), 6, null);
        Check(spawned.Count == 0 && sim.Creatures.Count == creatures, "a group set down by the base doesn't spawn");
        if (_capital != null)
            Check(!sim.Structures.Any(s => s.Name == _capital.Name), "a capital vessel keeps nothing away");
    }

    IEnumerable<int> Areas()
    {
        GD.Print("-- a structure's storage works inside its area --");
        NoSpawnsByBases();
        var rules = _game.Zone.Data.Rules.Build.Area;
        foreach (Vessel v in new[] { _base, _capital, _craft, _hover })
        {
            if (v == null) continue;
            float margin = StructureArea.Margin(v, rules);
            var (min, max) = v.Structure.Bounds();
            N.Vector3 edge = StructureBridge.CellCenter(v.Structure, max) + new N.Vector3(v.Structure.Grid.CellSize * 0.5f, 0, 0);
            Vector3 inside = v.ToWorld(edge + new N.Vector3(margin - 0.25f, 0, 0)), outside = v.ToWorld(edge + new N.Vector3(margin + 0.25f, 0, 0));
            var (lo, hi) = v.Structure.Bounds();
            float half = MathF.Max(hi.X - lo.X, MathF.Max(hi.Y - lo.Y, hi.Z - lo.Z)) * v.Structure.Grid.CellSize * 0.5f + v.Structure.Grid.CellSize * 0.5f;
            Check(_game.Builder.CanDrawFrom(v, inside) && !_game.Builder.CanDrawFrom(v, outside) && MathF.Abs(margin - (rules.Margin + rules.SizeShare * half)) < 1e-3f,
                $"{v.Name} ({v.Structure.Mode}): one rule, {rules.Margin:F0} m + {rules.SizeShare} x {half:F1} m; its storage can be drawn on {margin - 0.25f:F2} m from its blocks, refused at {margin + 0.25f:F2} m");
        }

        // Out of every area: nothing linked, the CORE tab says so.
        if (_base != null)
        {
            Vector3 far = _base.Body.InParentPosition.ToGodot() + new Vector3(StructureArea.Margin(_base, rules) + 80f, 0, 0);
            foreach (int x in StandAt(far)) yield return x;
            var out_ = StructureArea.Around(_game.Zone, _game.Survivor.WorldFeet, rules);
            foreach (int x in _play.OpenMenu(MenuTab.Core)) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
            Check(!_game.Menu.Root.Core.Near().Contains(_base), $"outside its area the CORE tab doesn't list the base ({out_.Count} structures in range)");
            foreach (int x in _play.CloseMenu()) yield return x;
            if (out_.Count == 0) Check(Pack.Linked == null, "outside every area nothing is linked");
        }

        // A vessel parked on a base: the structure you build on wins.
        if (_base != null)
        {
            // The craft's core started 7 m off: inside the base's area (a small base reaches 12 m and a bit).
            // Beside the craft, on the base's side of it.
            Vector3 craftAt = _craft.Body.InParentPosition.ToGodot(), toBase = (_base.Body.InParentPosition.ToGodot() - craftAt) with { Y = 0 };
            Vector3 point = craftAt + toBase.Normalized() * 2f + Vector3.Down;
            Check(StructureArea.Contains(_base, point, rules) && StructureArea.Contains(_craft, point, rules),
                $"beside a vessel parked by a base you are in both their areas ({StructureArea.Distance(_base, point):F1} m from the base's blocks, its area {StructureArea.Margin(_base, rules):F1} m)");
            Check(StructureArea.Linked(_game.Zone, point, rules, _craft) == _craft && StructureArea.Linked(_game.Zone, point, rules, _base) == _base, "the one you are building on is the one you link to");
            foreach (int x in StandAt(point)) yield return x;
            foreach (int x in _play.OpenMenu(MenuTab.Core)) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
            List<object> near = _game.Menu.Root.Core.Near();
            Check(near.Contains(_base) && near.Contains(_craft), "and the CORE tab lets you pick either");
            foreach (int x in _play.CloseMenu()) yield return x;
        }
    }

    IEnumerable<int> Machines()
    {
        GD.Print("-- constructors keep to their own storage --");
        _game.CraftTimeScale = 40f;
        foreach (int x in StandByBase(0, 11)) yield return x;
        // A small constructor and a generator on the base, from its own storage, on the structure toolbar.
        string fab = Item("smallfab"), gen = Item("generator");
        _game.Progress.AllOpen = true;
        _base.Storage.Add(fab, 1);
        _base.Storage.Add(gen, 1);
        _base.Storage.Add("biofuel", 10); // the generator's fuel, in core storage
        Pack.SetRemote(4, _base.Storage, _base.Name, fab);
        Pack.SetRemote(5, _base.Storage, _base.Name, gen);
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        bool on = false;
        foreach (int x in _play.PlaceBlock(4, _base, ContainerEnd(), Dir.PosZ, p => on = p)) yield return x;
        foreach (int x in StandByBase(7, 1)) yield return x;
        foreach (int x in _play.PlaceBlock(5, _base, Int3.Zero, Dir.PosX, p => on &= p)) yield return x;
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x; // a tick of its power: the generator takes up its fuel
        Check(on && _base.Machines.Count == 1 && _base.Powered, $"a constructor and a generator built on the base from its own storage, its fuel in it (placed {on}, {_base.Machines.Count} machines, powered {_base.Powered}; in storage {_base.Storage.Count(fab)} {fab}, {_base.Storage.Count(gen)} {gen}, {_base.Storage.FreeSu:F0} SU free)");
        _game.Progress.AllOpen = false;
        if (_base.Machines.Count == 0) yield break;
        Constructor c = _base.Machines.Values.First();
        // A plated block is its base block (polymer, from stone) and its plates (iron and carbon).
        Bill ores = Bill.Of(("iron-ore", 60), ("carbon-ore", 60), ("stone", 10));
        _base.Storage.TryAdd(ores);
        Pack.Add("iron-ore", 40);
        Pack.Add("biomass", 8); // (a trail ration's)
        Bill bag = Pack.Storage.Contents;
        string steel = Item("steel");
        int before = _base.Storage.Count(steel);
        Check(c.Order(steel, 1).Ok, "the base's constructor takes an order for a steel block");
        foreach (int x in _play.WaitFor(() => !c.Busy, 60)) yield return x;
        Check(_base.Storage.Count(steel) == before + 1, "it lands in the base's one shared storage");
        Check(Pack.Storage.Contents.Equals(bag), "and your bag is untouched: constructors never reach into it");
        Bill baseStock = _base.Storage.Contents;
        Check(_game.Fabricator.Order("trail-ration", 1).Ok, "the suit fabricator takes an order");
        foreach (int x in _play.WaitFor(() => !_game.Fabricator.Busy, 30)) yield return x;
        Check(Pack["trail-ration"] >= 1 && _base.Storage.Contents.Equals(baseStock), "it works from your bag only: the base's storage is untouched");
        // Auto sub-parts in the fabricator: ask for what needs a sub-part, with only raw finds.
        Check(_game.Fabricator.Blockers.Count == 0, "and has nothing blocking it");
        Constructor f = _game.Fabricator;
        f.Lock = i => i.Id == "patch-kit" ? "locked: level 9" : null;
        Pack.Remove("biomass", Pack["biomass"]);
        _game.CraftTimeScale = 1f;
        OrderResult r = f.Order("air-cell", 1);
        Check(r.Ok && f.Blockers.Any(b => b.Contains("Biomass") && b.Contains("not in storage")), $"a missing raw material in the fabricator is reported: {string.Join("; ", f.Blockers)}");
        f.Cancel(r.Job);
        f.Lock = null;
        _game.CraftTimeScale = 40f;
    }

    /// <summary>The tech tree's tabs (structures, tools, weapons, deco, misc), the one Structures tree from the core and its tier chains, on a fresh character.</summary>
    void TechTabs()
    {
        GD.Print("-- the tech tree: one Structures tree from the core, tiers in chains --");
        var data = _game.Zone.Data;
        var fresh = new Progress(data.Progress, data.Items, data.Catalogue, new GameRules());
        Check(Progress.Tabs.SequenceEqual(new[] { "structures", "tools", "weapons", "deco", "misc" }), $"five tabs: {string.Join(", ", Progress.Tabs)}");
        var stray = fresh.Nodes.Where(n => !Progress.Tabs.Contains(n.Tab)).Select(n => $"{n.Id}:{n.Tab}").ToList();
        Check(stray.Count == 0, $"every node sits on one of them{(stray.Count > 0 ? ": " + string.Join(", ", stray) : "")}");
        Check(fresh.Nodes.Select(n => n.Id).Distinct().Count() == fresh.Nodes.Count, "no node is listed twice");
        var orphans = fresh.Nodes.Where(n => n.Unlock.Parent != null && fresh.Node(n.Unlock.Parent) == null).Select(n => n.Id).ToList();
        Check(orphans.Count == 0, $"every parent is a node{(orphans.Count > 0 ? ": not " + string.Join(", ", orphans) : "")}");
        var early = fresh.Nodes.Where(n => fresh.Node(n.Unlock.Parent) is TechNode up && up.Level > n.Level).Select(n => n.Id).ToList();
        Check(early.Count == 0, $"no node opens before its parent{(early.Count > 0 ? ": " + string.Join(", ", early) : "")}");
        // Levels alone pay for the whole tree by the cap, and not a level sooner: each level up is a choice.
        var rules = data.Progress;
        var steps = Enumerable.Range(2, rules.Cap - 1).Select(l => rules.XpFor(l) - rules.XpFor(l - 1)).ToList();
        Check(rules.Cap == 25 && steps.Zip(steps.Skip(1), (x, y) => y > x).All(b => b) && rules.XpFor(rules.Cap + 5) == rules.XpFor(rules.Cap), $"each level costs more than the one before, to a cap of {rules.Cap}: {rules.XpFor(2)}, {rules.XpFor(5)}, {rules.XpFor(10)}, {rules.XpFor(15)}, {rules.XpFor(20)}, {rules.XpFor(rules.Cap)} XP");
        var paced = new Progress(data.Progress, data.Items, data.Catalogue, new GameRules());
        paced.Earn(100, "gain test");
        Check(rules.Xp.Gain == 0.05 && Math.Abs(paced.State.Xp - 5) < 1e-9, $"every gain is {rules.Xp.Gain:P0} of its listed value (100 earns {paced.State.Xp})");
        // DESIGN 7 "Tech tree" (owner, 4 Dec: "Instead of level bands, reward players skill points"): each node has a skill point
        // cost and prerequisite nodes, earlier nodes first, and no node sits behind a level band; the player starts with 3 points
        // (below), and there is more on offer than they can afford at once, so the tree may cost more than levels give.
        bool Reached(TechNode n)
        {
            var seen = new HashSet<string>();
            for (; n != null; n = fresh.Node(n.Unlock.Parent))
                if (!seen.Add(n.Id)) return false;
                else if (n.Unlock.Parent == null) return true;
            return false;
        }
        var stranded = fresh.Nodes.Where(n => !Reached(n)).Select(n => n.Id).ToList();
        Check(stranded.Count == 0, $"every one of {fresh.Nodes.Count} nodes is reached through its prerequisites from a node that needs none{(stranded.Count > 0 ? ": not " + string.Join(", ", stranded.Take(8)) : "")}");
        var banded = fresh.Nodes.Where(n => n.Level > 1).Select(n => $"{n.Id} {n.Level}").ToList();
        Check(banded.Count == 0, $"no node sits behind a level band: {banded.Count} of {fresh.Nodes.Count} wait for a level{(banded.Count > 0 ? " (" + string.Join(", ", banded.Take(8)) + ")" : "")}");
        // Every structure block (not deco, not a weapon, not a part a device brings with it: a field's emitters) is on Structures and grows from the core.
        string Root(TechNode n) { while (n?.Unlock.Parent != null) n = fresh.Node(n.Unlock.Parent); return n?.Id; }
        bool Weapon(GalHack.Items.ItemDef item) => data.Catalogue.TryGetType(item.BlockId, out BlockType t) && t.Function is "weapon" or "turret"; // (a laser has no ammo)
        var offTree = data.Items.Blocks.All.Where(b => b.Family != BlockFamily.Deco && !b.Item.IsPart && !Weapon(b.Item) && !b.Unlock.Found)
            .Where(b => fresh.Node(b.Item.Id) is not TechNode n || n.Tab != "structures" || Root(n) != "core").Select(b => $"{b.Item.Id} ({(fresh.Node(b.Item.Id) is TechNode n ? $"on {n.Tab}, from {Root(n)}" : "no node")})").ToList();
        Check(fresh.Node("core").Tab == "structures" && fresh.Node("core").Unlock.Parent == null && offTree.Count == 0,
            $"the core heads the Structures tab, every structure block on it and reached from the core{(offTree.Count > 0 ? ": not " + string.Join(", ", offTree) : "")}");
        // A tier hangs under the tier below and opens no sooner. Its family is its unlock chain, as the data lays it (the drill T1, then
        // the mining laser T2 and T3), never read from its id.
        static int Tier(TechNode n) => System.Text.RegularExpressions.Regex.Match(n.Id, @"-t(\d+)$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
        var tiers = fresh.Nodes.Where(n => Tier(n) > 1).ToList();
        var unchained = tiers.Where(n => fresh.Node(n.Unlock.Parent) is not TechNode up || Tier(up) != Tier(n) - 1 || up.Level > n.Level).Select(n => n.Id).ToList();
        Check(tiers.Count >= 20 && unchained.Count == 0, $"each of {tiers.Count} tiers hangs under the tier below and opens no sooner{(unchained.Count > 0 ? ": not " + string.Join(", ", unchained) : "")}");
        // Empyrion's ladder: a higher tier (or a plating over another plating) is a later level, never a level-1 starter.
        var rungs = tiers.Concat(fresh.Nodes.Where(n => n.Id.EndsWith("-plated") && n.Unlock.Parent?.EndsWith("-plated") == true)).ToList();
        var flat = rungs.Where(n => n.Level <= 1 || fresh.Node(n.Unlock.Parent).Level >= n.Level).Select(n => $"{n.Id} {n.Level}").ToList();
        Check(flat.Count == 0, $"nothing above tier 1 opens at level 1, and each of {rungs.Count} tiers and platings opens strictly after the one below{(flat.Count > 0 ? ": not " + string.Join(", ", flat) : "")}");
        Check(fresh.Node("thruster-t1").Unlock.Parent == "hover-t1" && fresh.Node("hover-t1").Unlock.Parent == "core", "hover runs beside flight: Thruster T1 hangs under Hover plate T1, on the core");
        Check(fresh.Level == 1 && fresh.Points == 3, $"a new character starts at level 1 with 3 unlock points ({fresh.Points})");
        Check(fresh.IsUnlocked("core") && fresh.IsUnlocked("iron-plated") && fresh.IsUnlocked("generator-t1"), "the core, plated blocks and the first generator are free at level 1");
        Check(fresh.StateOf(fresh.Node("thruster-t1")) == UnlockState.NeedsLevel, "and Thruster T1 waits for its level");
        fresh.Earn(fresh.Rules.XpFor(fresh.Node("thruster-t1").Level), "test", false);
        Check(fresh.StateOf(fresh.Node("thruster-t1")) == UnlockState.NeedsParent && fresh.Unlock("hover-t1"), $"at level {fresh.Level} Thruster T1 waits for Hover plate T1, which unlocks");
        Check(fresh.StateOf(fresh.Node("thruster-t1")) == UnlockState.Affordable && fresh.Unlock("thruster-t1"), "and then Thruster T1 unlocks");
    }

    /// <summary>In Survival: a device behind a tier can be unlocked, crafted in the base's own constructor and placed, and it adds what it does.</summary>
    IEnumerable<int> DeviceUnlock()
    {
        GD.Print("-- a device's tier: unlock, craft, place --");
        Check(_game.Mode == GameMode.Survival && !_game.Progress.Creative && !_game.Progress.AllOpen, "in Survival");
        TechNode node = _game.Progress.NodeOfBlock("container-t3");
        Check(node != null, "Container T3 is a node on the tech tree");
        if (node == null) yield break;
        // Level it up by playing (XP), then buy it and its parents with the points that brings.
        _game.Progress.Earn(1_000_000, "test", false);
        var chain = new List<TechNode>();
        for (TechNode n = node; n != null; n = _game.Progress.Node(n.Unlock.Parent)) chain.Insert(0, n);
        foreach (TechNode n in chain)
            if (!_game.Progress.IsUnlocked(n.Id)) _game.Progress.Unlock(n.Id);
        Check(_game.Progress.IsUnlocked(node.Id), $"unlocked on the tech tree through {string.Join(" > ", chain.Select(n => n.Id))}");
        string box = Item("container-t3");
        ItemDef def = Items.Item(box);
        Constructor c = _base.Machines.Values.First();
        Check(c.Knows(def) && _game.Progress.ItemAllowed(def), $"the base's {c.Def.Name} (tier {c.Def.Tier}) knows the recipe (tier {def.Recipe.Tier}) and it is allowed");
        // Its parts come out of the constructor's own lane; stock them as the earlier steps would have made them.
        foreach (var (id, n) in def.Recipe.Inputs) _base.Storage.Add(id.Id, n);
        int before = _base.Storage.Count(box);
        Check(c.Order(box, 1).Ok, "the constructor takes an order for Container T3");
        foreach (int x in _play.WaitFor(() => !c.Busy, 60)) yield return x;
        Check(_base.Storage.Count(box) == before + 1, "and makes it into the base's storage");
        double room = _base.StructureStats.StorageRaw;
        Pack.SetRemote(6, _base.Storage, _base.Name, box);
        _base.Storage.Add(box, 0);
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        bool on = false;
        foreach (int x in StandByBase(7, 1)) yield return x;
        foreach (int x in _play.PlaceBlock(6, _base, new Int3(1, 0, 0), Dir.PosX, p => on = p)) yield return x;
        foreach (int x in _drive.Tap(Key.Y)) yield return x;
        Check(on && _base.StructureStats.StorageRaw == room + Blocks.Type("container-t3").Storage, $"placed on the base, its {Blocks.Type("container-t3").Storage} SU join the shared storage");
    }

    IEnumerable<int> MenuChecks()
    {
        GD.Print("-- filters, typing and tooltips on the menu --");
        Pack.Remove("biomass", Pack["biomass"]);
        Pack.Add("iron-ore", 20);
        Pack.Add("iron-plate", 3);
        Pack.Add(Item("steel"), 2);
        foreach (int x in _play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(_game.Menu.RectOf("bag:filter") != null && _game.Menu.RectOf("bag:sort") != null && _game.Menu.RectOf("bag:cat:blocks") != null
              && _game.Menu.RectOf("recipes:fab:filter") != null, "the bag and the fabricator's list have a text box, a sort and category toggles");
        foreach (int x in _drive.ClickWidget("bag:filter")) yield return x;
        Check(ItemViews.Focused == "bag", "a click gives the box the keyboard");
        Vector3 feet = _game.Survivor.WorldFeet;
        _game.Controls.Hold(Key.W);
        _game.Controls.Type("iron ore");
        foreach (int x in _drive.Wait(30)) yield return x;
        _game.Controls.Hold(Key.W, false);
        ItemView bag = ItemViews.Get("bag");
        Check(bag.Text == "iron ore", "typing goes to the box");
        Check(_game.Survivor.WorldFeet.DistanceTo(feet) < 0.1f, "and doesn't move you");
        IReadOnlyList<int> shown = bag.Visible(Pack.Grid, PlayerInventory.ToolbarSlots);
        Check(shown.Count > 0 && shown.All(i => Pack.Grid[i].Item == "iron-ore"), "the bag shows only iron ore");
        _game.Controls.Tap(Key.Escape);
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(bag.Text == "" && _game.Menu.IsOpen, "Escape clears the box");
        _game.Controls.Tap(Key.Escape);
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(ItemViews.Focused == null && _game.Menu.IsOpen, "again, it lets go of the keyboard");
        _game.Controls.Tap(Key.Escape);
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!_game.Menu.IsOpen, "again, the menu closes");

        // Tooltips: hover over a stack through the game's mouse.
        foreach (int x in _play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        foreach (int x in _drive.Tap(Key.Slash)) yield return x;
        foreach (int x in _drive.Wait(1)) yield return x;
        Check(ItemViews.Focused == "bag", "the / key gives the page's first filter box the keyboard");
        _game.Controls.Tap(Key.Escape);
        foreach (int x in _drive.Wait(2)) yield return x;
        List<(string Text, Color Colour)> Tip() => _game.Menu.Root.Gui.LastTip;
        string All() => Tip() == null ? "" : string.Join(" / ", Tip().Select(t => t.Text));
        IEnumerable<int> Hover(string itemId)
        {
            int slot = _play.BagSlotOf(itemId);
            Rect2 r = _game.Menu.RectOf($"bag:{slot}") ?? new Rect2();
            _game.Controls.Mouse = r.GetCenter();
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        foreach (int x in Hover(Item("steel"))) yield return x;
        string block = All();
        GD.Print($"  (a block's tooltip: {block})");
        Check(block.Contains("Iron plated block") && block.Contains("4 Iron plate") && block.Contains("1 × 1 × 1 m") && block.Contains("STACK 250") && block.Contains("   ×"),
            "a block's tooltip: name, recipe, stack, its size, the whole stack's mass");
        foreach (int x in Hover("iron-ore")) yield return x;
        string ore = All();
        GD.Print($"  (an ore's tooltip: {ore})");
        Check(ore.Contains("Iron ore") && !ore.Contains("RECIPE") && ore.Contains("SOURCE"), "an ore's tooltip says where it is found, not how it is made");
        foreach (int x in Hover("iron-plate")) yield return x;
        string part = All();
        GD.Print($"  (a part's tooltip: {part})");
        Check(part.Contains("Iron plate") && part.Contains("RECIPE") && part.Contains("constructor") && part.Contains(" s"), "a crafted part's tooltip: its inputs, its constructor and its time");
        ItemDef locked = Items.BlockItem("combat-plated");
        var lines = Tooltips.For(_game, locked, 0);
        Check(lines.Any(l => l.Text.Contains($"LOCKED · LV {_game.Progress.Node("combat-plated").Level}")), "a locked item's tooltip says at which level");
        Rect2 box = Gui.TipBox(new Rect2(0, 0, 1600, 900), new Rect2(1560, 860, 40, 40), lines);
        Check(new Rect2(0, 0, 1600, 900).Encloses(box), "a tooltip at the corner of the screen stays on it");
        _game.Controls.Mouse = Vector2.Zero;
        foreach (int x in _play.CloseMenu()) yield return x;
    }

    IEnumerable<int> Creative()
    {
        GD.Print("-- Creative: free, unlimited, every block; the same rules of structure --");
        _game.Mode = GameMode.Creative;
        Int3 end = RowEnd();
        foreach (int x in StandByBase(0, 2f * (end.Z + 3))) yield return x;
        Pack.Grid.SetBlock(2, Item("steel"));
        Bill bag = Pack.Storage.Contents;
        bool on = false;
        foreach (int x in _play.PlaceBlock(2, _base, end, Dir.PosZ, p => on = p)) yield return x;
        Check(on && Pack.Storage.Contents.Equals(bag), "a block from the palette places free: nothing used");
        _game.Mode = GameMode.Survival;
    }
}
