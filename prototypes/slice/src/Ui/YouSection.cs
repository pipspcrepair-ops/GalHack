using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Theme;
using GalHack.Items;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Vessels;
using SurvivalVitals.Model;
using Progress = Slice.Items.Progress;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>
/// YOU: your bag (8 x 6) and toolbar (1 to 9), with a filter bar (text, categories, sort); the
/// linked structure's toolbar under yours when you are in a structure's area; equipment round a
/// paperdoll of you with your vitals, armour and level beside it; and on the right either the
/// container you opened (E) with take-all and store-all, a replicator's foods (Shift+E), or the suit fabricator and the blocks list.
/// </summary>
public sealed class YouSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    readonly ConstructorSection _fabricator;
    readonly ReplicatorSection _foods;
    public bool ShowBlocks;
    int _bagScroll, _containerScroll, _paletteScroll;
    Paperdoll _doll;

    public YouSection(Game.Game game)
    {
        _game = game;
        _fabricator = new ConstructorSection(game, () => game.Fabricator, "SUIT FABRICATOR", "fab");
        _foods = new ReplicatorSection(game);
    }

    public Vector2 PreferredSize => new(1560, 790);

    /// <summary>The left column (you, your gear and vitals).</summary>
    const float LeftW = 300;

    public void Build(Gui g, Rect2 area)
    {
        Vector2 o = area.Position;
        float sx = area.Size.X / PreferredSize.X;
        PlayerInventory pack = _game.Pack;
        OpenContainer open = _game.Opened;
        List<StorageTab> tabs = StorageTabs();
        SyncTab(tabs, open);
        StorageTab active = tabs.FirstOrDefault(t => t.Key == _tab);
        if (!g.Drawing) pack.Dragging = g.DragPayload is SlotRef dragged && dragged.Grid != pack.Grid && CoreOf(dragged.Grid) != null;
        ItemGrid other = active?.Grid;

        // ---- Paperdoll, equipment, vitals and level: a narrow column at the left -------------------
        var doll = new Rect2(o + new Vector2(62, 30), new Vector2(170, 280));
        g.Caption("YOU", o, LeftW);
        g.Fill(doll, g.Back(new Color(C.Panel, 0.6f)));
        if (g.Drawing)
        {
            _doll ??= _game.GetNodeOrNull<Paperdoll>("Paperdoll");
            Texture2D tex = _doll?.Texture;
            if (tex != null) g.Canvas.DrawTextureRect(tex, doll, false);
        }
        Loadout gear = _game.Suit.Sim.Player.Gear;
        string inHand = pack.HandItem is string hid && _game.Zone.Data.Items.TryGet(hid, out ItemDef hi) ? hi.ShortName : "";
        var equipment = new (string label, string value)[]
        {
            ("HELMET", gear.HelmetOn ? "SEALED" : "OPEN"),
            ("ARMOUR", gear.Suit?.Kind?.ToUpperInvariant() ?? "NONE"),
            ("BOOST 1", gear.Boosters.Count > 0 ? gear.Boosters[0].ToUpperInvariant() : ""),
            ("BOOST 2", gear.Boosters.Count > 1 ? gear.Boosters[1].ToUpperInvariant() : ""),
            ("IN HAND", inHand),
        };
        for (int i = 0; i < equipment.Length; i++)
        {
            float x = i < 2 ? 0 : 242, y = 50 + (i < 2 ? i : i - 2) * 86;
            var r = new Rect2(o + new Vector2(x, y), new Vector2(56, 56));
            g.Fill(r, g.Back(new Color(C.Glass, 0.9f)));
            g.Outline(r, string.IsNullOrEmpty(equipment[i].value) ? new Color(C.Rule, 0.6f) : C.Accent2, 1.5f);
            g.TextIn(equipment[i].label, new Rect2(r.Position + new Vector2(-4, -17), new Vector2(64, 15)), C.Dim, 11, HorizontalAlignment.Center);
            g.TextIn(equipment[i].value, r.Grow(-3), C.Text, 11, HorizontalAlignment.Center);
        }
        VitalsBlock(g, new Rect2(o + new Vector2(0, 330), new Vector2(LeftW, 440)));

        // ---- Bag (with its filter) and toolbars: every slot in view, no scrolling ---------------
        Vector2 b = o + new Vector2(LeftW + 20, 0);
        const float Cell = 50, Step = Cell + 6, BagW = PlayerInventory.Columns * Step - 6; // the grid's own gap is 6
        g.Caption("BAG", b, BagW);
        ItemView bagView = FilterBar.Build(g, "bag", new Rect2(b + new Vector2(0, 30), new Vector2(BagW, FilterBar.Height)));
        var bagArea = new Rect2(b + new Vector2(0, 96), new Vector2(BagW, PlayerInventory.Rows * Step - 6));
        int shownStacks = Slots.Grid(g, _game, "bag", pack.Grid, PlayerInventory.ToolbarSlots, PlayerInventory.Columns * PlayerInventory.Rows, PlayerInventory.Columns,
            bagArea, Cell, other ?? pack.Grid, _bagScroll, bagView);
        if (bagView.Filtering || bagView.Sort != ItemSort.Slot)
            g.TextIn($"{shownStacks} SHOWN", new Rect2(b.X + BagW - 160, b.Y, 160, 22), C.Dim, 13, HorizontalAlignment.Right);
        double used = pack.Grid.UsedSu, cap = pack.Storage.CapacitySu;
        float statsY = bagArea.End.Y + 6;
        g.Text($"{pack.Grid.MassKg:F1} kg   {used:F1} / {cap:F0} SU   {pack.Grid.Used - pack.Grid.Slots.Take(9).Count(s => !s.IsEmpty)}/{pack.Grid.BagSlots}",
            new Vector2(b.X, statsY), C.Text, 14, UiTheme.Mono);
        g.Bar(new Rect2(b.X, statsY + 20, BagW, 8), used, cap, used > cap * 0.9 ? C.Warn : C.Good, 24);
        bool mine = pack.Bar == BarSource.Personal;
        float barY = statsY + 36;
        g.Caption($"BAG [1-9]{(mine ? " · IN USE" : "")}", new Vector2(b.X, barY), BagW, mine ? C.Accent : C.Dim);
        for (int i = 0; i < PlayerInventory.ToolbarSlots; i++)
        {
            var r = new Rect2(new Vector2(b.X + i * Step, barY + 28), new Vector2(Cell, Cell));
            Slots.Slot(g, _game, $"bar:{i}", pack.Grid, i, r, other ?? pack.Grid, selected: mine && i == pack.Selected);
        }
        RemoteBar(g, new Rect2(new Vector2(b.X, barY + 86), new Vector2(BagW, 86)));
        var dropZone = new Rect2(new Vector2(b.X, barY + 178), new Vector2(BagW, 30));
        g.Fill(dropZone, new Color(C.Panel, 0.5f));
        g.TextIn("SET DOWN", dropZone, C.Dim, 13, HorizontalAlignment.Center);
        if (g.DropTarget("drop-ground", dropZone, out object d) && d is SlotRef sr) _game.Drop(sr.Grid, sr.Index);
        _bagScroll = 0; // the whole bag is in view

        // ---- The right panel: the fabricator, the blocks, and one tab for every storage in reach --------
        Vector2 c = new(b.X + BagW + 20, o.Y);
        var right = new Rect2(c, new Vector2(area.End.X - c.X, area.Size.Y));
        if (_tab is "fab" or "blocks") _tab = ShowBlocks ? "blocks" : "fab";
        int count = 2 + tabs.Count;
        float tabW = Math.Min(250, (right.Size.X - 6 * (count - 1)) / count);
        if (g.Tab("you:fab", new Rect2(c, new Vector2(tabW, 36)), "FABRICATOR", _tab == "fab", C.Accent)) { ShowBlocks = false; _tab = "fab"; }
        if (g.Tab("you:blocks", new Rect2(c + new Vector2(tabW + 6, 0), new Vector2(tabW, 36)), _game.Mode == GameMode.Creative ? "PALETTE" : "BLOCKS", _tab == "blocks", C.Accent2)) { ShowBlocks = true; _tab = "blocks"; }
        for (int i = 0; i < tabs.Count; i++)
        {
            StorageTab t = tabs[i];
            var rect = new Rect2(c + new Vector2((i + 2) * (tabW + 6), 0), new Vector2(tabW, 36));
            if (g.Tab($"stab:{t.Key}", rect, HudLayout.Fit(UiTheme.Label, 18, t.Title, rect.Size.X - 14), _tab == t.Key, C.Holo)) _tab = t.Key;
            // Drop on a tab to send items to that container; hover over it with something held to open it.
            if (g.DropTarget($"stab:{t.Key}", rect, out object onTab) && onTab is SlotRef carried) Slots.Drop(g, _game, carried, t.Grid, -1);
            if (g.Drawing) { }
            else if (g.DragOver(rect) && _tab != t.Key)
            {
                if (_hoverTab != t.Key) { _hoverTab = t.Key; _hoverSince = _game.Stats.Seconds; }
                else if (_game.Stats.Seconds - _hoverSince >= HoverOpen) { _tab = t.Key; _hoverTab = null; }
            }
            else if (_hoverTab == t.Key) _hoverTab = null;
            if (g.Over(rect)) g.SetTip(rect, () => new List<(string, Color)> { (t.Core?.Name ?? t.Title, C.Holo) });
        }
        var inner = new Rect2(c + new Vector2(0, 50), new Vector2(right.Size.X, right.Size.Y - 50));
        if (_tab == "blocks") Palette(g, inner);
        else if (active?.Open.Foods != null) _foods.Build(g, inner);
        else if (active != null) Container(g, inner, active, bagView);
        else _fabricator.Build(g, inner);
        // Released outside every panel: set down too.
        var panels = new Rect2(b, new Vector2(BagW, dropZone.End.Y - b.Y)).Merge(right);
        if (g.DroppedOutside(panels, out object outside) && outside is SlotRef s2) _game.Drop(s2.Grid, s2.Index);
    }

    // ---- Storage tabs -------------------------------------------------------------------------------

    /// <summary>One container the right panel can show: a core's storage in reach, or the container you opened.</summary>
    sealed record StorageTab(string Key, string Title, ItemGrid Grid, OpenContainer Open, Vessel Core);

    string _tab = "fab", _hoverTab;
    double _hoverSince;
    OpenContainer _seenOpen;

    /// <summary>How long something held over a tab takes to open it, seconds.</summary>
    public const double HoverOpen = 0.45;

    /// <summary>
    /// The storage tabs now: every core in reach (up to four), each with its cold store's beside it if it has a fridge, each survival kit device of ours in reach (its fuel slot: DESIGN 1130,
    /// "drag items onto a tab to send them there"), then the opened container if it is not one of them.
    /// </summary>
    List<StorageTab> StorageTabs()
    {
        var tabs = new List<StorageTab>();
        foreach (Vessel v in _game.CoresInReach.Take(4))
        {
            Vessel core = v;
            tabs.Add(new StorageTab($"core:{v.Name}", v.Name.ToUpperInvariant(), v.StorageGrid,
                new OpenContainer { Title = $"{v.Name} storage", Grid = v.StorageGrid, Vessel = v, Where = () => core.ToWorld(System.Numerics.Vector3.Zero) }, v));
            if (v.ColdStore.Parts.Count > 0)
                tabs.Add(new StorageTab(ColdKey(v), $"COLD · {v.Name.ToUpperInvariant()}", v.ColdGrid,
                    new OpenContainer { Title = $"{v.Name} cold store", Grid = v.ColdGrid, Vessel = v, Where = () => core.ToWorld(System.Numerics.Vector3.Zero) }, null));
        }
        Vector3 feet = _game.Local.Body.WorldFeet;
        foreach (Device d in _game.Local.Body.Zone.Devices.Where(d => d.Kit != DeviceKit.None && d.Claim.Ours && d.GlobalPosition.DistanceTo(feet) <= CoreSection.DeviceReach)
                     .OrderBy(d => d.GlobalPosition.DistanceTo(feet)).Take(2))
        {
            Device kit = d;
            tabs.Add(new StorageTab(TabKey(d), d.Label.ToUpperInvariant(), d.Grid,
                new OpenContainer { Title = d.Label, Grid = d.Grid, Device = d, Where = () => kit.GlobalPosition }, null));
        }
        OpenContainer open = _game.Opened;
        if (open?.Foods != null) tabs.Add(new StorageTab("foods", "REPLICATOR", open.Grid, open, null)); // its own tab: the grid is its structure's storage, whose tab may be there too
        else if (open != null && tabs.All(t => t.Grid != open.Grid))
            tabs.Add(new StorageTab("open", open.Title.ToUpperInvariant(), open.Grid, open, null));
        return tabs;
    }

    /// <summary>A newly opened container takes the panel; a tab that went away (out of reach) falls back to the fabricator.</summary>
    void SyncTab(List<StorageTab> tabs, OpenContainer open)
    {
        if (open != _seenOpen)
        {
            _seenOpen = open;
            StorageTab t = open == null ? null : tabs.FirstOrDefault(x => x.Open == open) ?? tabs.FirstOrDefault(x => x.Grid == open.Grid);
            if (t != null) _tab = t.Key;
        }
        if (_tab is not ("fab" or "blocks") && tabs.All(t => t.Key != _tab)) _tab = ShowBlocks ? "blocks" : "fab";
    }

    /// <summary>The core whose storage a grid is, if it is one in reach.</summary>
    Vessel CoreOf(ItemGrid grid) => grid == null ? null : _game.CoresInReach.FirstOrDefault(v => v.StorageGrid == grid);

    /// <summary>The storage tab showing a core's storage (tests): its key.</summary>
    public static string TabKey(Vessel core) => $"core:{core.Name}";

    /// <summary>The storage tab showing a core's cold store: its key.</summary>
    public static string ColdKey(Vessel core) => $"cold:{core.Name}";

    /// <summary>The storage tab showing a kit device's fuel slot: its key.</summary>
    public static string TabKey(Device kit) => $"kit:{kit.GetInstanceId()}";

    /// <summary>The tab now open (tests).</summary>
    public string CurrentTab => _tab;

    // ---- The remote toolbar ---------------------------------------------------------------------------

    /// <summary>A core's colour on its slots' pips.</summary>
    public static readonly Color[] Pips =
    {
        new("ff6b6b"), new("ffd23f"), new("3ddc97"), new("4cc9f0"), new("c77dff"), new("ff9f1c"),
    };

    public static Color PipOf(int index) => Pips[index % Pips.Length];

    /// <summary>
    /// The remote toolbar: nine references to items left in cores' storage, each with a pip in its
    /// core's colour (the core's name on hover and while selected), the storage's live count, greyed
    /// when its core is out of reach. Drag an item here from a storage tab (this bar then shows in
    /// place of your own on the HUD); right-click empties a slot.
    /// </summary>
    void RemoteBar(Gui g, Rect2 r)
    {
        PlayerInventory pack = _game.Pack;
        bool inUse = pack.OnRemoteBar, drag = pack.Dragging;
        ItemCatalogue items = _game.Zone.Data.Items;
        g.Caption(inUse ? "REMOTE TOOLBAR [Y] · IN USE" : "REMOTE TOOLBAR [Y]", r.Position, 300, inUse || drag ? C.Holo : C.Dim);
        if (pack.Remote[pack.Selected] is RemoteSlot chosen && inUse)
            g.TextIn(chosen.Origin.ToUpperInvariant(), new Rect2(r.Position.X + 300, r.Position.Y, r.Size.X - 300, 22), PipOf(pack.ColourOf(chosen.Source)), 15, HorizontalAlignment.Right);
        for (int i = 0; i < PlayerInventory.ToolbarSlots; i++)
        {
            var s = new Rect2(r.Position + new Vector2(i * 56, 30), new Vector2(52, 52));
            RemoteSlot rs = pack.Remote[i];
            ItemDef item = rs != null && items.TryGet(rs.ItemId, out ItemDef it) ? it : null;
            int n = rs?.Count ?? 0;
            bool ready = pack.RemoteReady(i);
            bool sel = inUse && i == pack.Selected;
            if (g.Drawing)
            {
                g.Fill(s, new Color(drag ? C.Holo : C.Glass, drag ? 0.28f : 0.9f));
                g.Outline(s, sel ? C.Accent : new Color(C.Holo, drag ? 1f : 0.8f), sel || drag ? 3 : 1.5f);
                if (item != null)
                {
                    Slots.DrawStack(g, s, item, C.Holo, item.ShortName, $"{n}", ready && n > 0 ? 1f : 0.4f, Slots.Freshness(item, rs.Source));
                    var pip = new Rect2(s.Position + new Vector2(5, s.Size.Y - 14), new Vector2(9, 9));
                    g.Fill(pip, PipOf(pack.ColourOf(rs.Source)));
                    if (!ready) g.TextIn("OUT", new Rect2(s.Position + new Vector2(0, 22), new Vector2(s.Size.X, 14)), C.Danger, 10, HorizontalAlignment.Center);
                }
                g.Text($"{i + 1}", s.Position + new Vector2(3, 0), C.Dim, 10, UiTheme.Mono);
            }
            if (item != null)
                g.SetTip(s, () =>
                {
                    List<(string Text, Color Colour)> tip = Tooltips.For(_game, item, n);
                    tip.Insert(1, ($"REMOTE · {n} · {rs.Origin}{(ready ? "" : " · OUT OF RANGE")}", ready ? PipOf(pack.ColourOf(rs.Source)) : C.Danger));
                    return tip;
                });
            if (g.RightClicked(s) && rs != null)
            {
                pack.ClearRemote(i);
                g.Sound = "drop";
            }
            if (g.DropTarget($"rbar:{i}", s, out object dropped))
            {
                switch (dropped)
                {
                    case SlotRef sr when sr.Grid[sr.Index].Item is string sid:
                        Vessel core = CoreOf(sr.Grid);
                        if (core == null) _game.Say("CORE STORAGE ONLY", Tones.Caution);
                        else
                        {
                            pack.SetRemote(i, core.Storage, core.Name, sid);
                            // the slot shows it, in its core's colour
                        }
                        break;
                    case BlockRef br when pack.Linked != null:
                        pack.SetRemote(i, pack.Linked, pack.LinkedName, br.BlockId);
                        break;
                }
            }
        }
    }

    void VitalsBlock(Gui g, Rect2 r)
    {
        Slice.Player.Suit suit = _game.Suit;
        Vitals v = suit.Vitals;
        VitalsRules rules = suit.Sim.Data.Vitals;
        Modifiers mods = suit.Sim.Mods;
        var rows = new (string, string, double, Color)[]
        {
            ("HEALTH", $"{v.Health:F0}", v.Health / rules.Health.Max, C.Good),
            ("FOOD", $"{suit.FoodShare * 100:F0}%", suit.FoodShare, C.Accent2),
            ("AIR", $"{suit.OxygenShare * 100:F0}%", suit.OxygenShare, C.Holo),
            ("STAMINA", $"{v.Stamina:F0}", v.Stamina / rules.Stamina.Max, C.Accent),
            ("BODY TEMP", $"{v.BodyTemperature:F1}°C", 1 - Math.Abs(v.BodyTemperature - rules.Temperature.Normal) / 4.0, C.Good),
            ("RADIATION", $"{v.Radiation:F1}", 1 - v.Radiation / (rules.Radiation.DamageAbove * 1.5), C.Warn),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (label, value, share, colour) = rows[i];
            float y = r.Position.Y + i * 28;
            g.Text(label, new Vector2(r.Position.X, y), C.Dim, 14);
            g.Text(value, new Vector2(r.Position.X + 104, y), C.Text, 15, UiTheme.Mono);
            g.Bar(new Rect2(r.Position.X + 190, y + 4, r.Size.X - 190, 11), Math.Clamp(share, 0, 1), 1, colour, 8);
        }
        float yy = r.Position.Y + rows.Length * 28 + 6;
        g.Text($"ARM {mods.Armor:F0}  COLD {mods.ColdProtection:F0}  HEAT {mods.HeatProtection:F0}  RAD {mods.RadiationShielding:F0}", new Vector2(r.Position.X, yy), C.Text, 13, UiTheme.Mono);
        Progress p = _game.Progress;
        var (into, span) = p.ToNext;
        g.Text($"LEVEL {p.Level}", new Vector2(r.Position.X, yy + 28), C.Accent2, 17, UiTheme.Display);
        g.TextIn($"{p.Xp} XP  {p.Points} PTS", new Rect2(r.Position.X + 120, yy + 28, r.Size.X - 120, 22), C.Accent2, 14, HorizontalAlignment.Right, UiTheme.Mono);
        g.Bar(new Rect2(r.Position.X, yy + 56, r.Size.X, 10), into, span, C.Accent2, 20);
        g.Text(p.Level >= p.Rules.Cap ? $"+1 PT / {p.Rules.PastCap} XP" : $"{span - into} XP TO LV {p.Level + 1}", new Vector2(r.Position.X, yy + 72), C.Dim, 13);
    }

    void Container(Gui g, Rect2 r, StorageTab tab, ItemView bagView)
    {
        OpenContainer open = tab.Open;
        g.Caption(open.Title.ToUpperInvariant(), r.Position, r.Size.X, tab.Core != null ? C.Holo : C.Accent);
        ItemGrid grid = open.Grid;
        grid.Reconcile();
        ItemView view = FilterBar.Build(g, "box", new Rect2(r.Position + new Vector2(0, 30), new Vector2(r.Size.X, FilterBar.Height)));
        // As wide and as tall as the panel allows.
        float cell = 54;
        int columns = Math.Max(1, (int)((r.Size.X + 6) / (cell + 6)));
        int visible = Math.Max(3, (int)((r.Size.Y - 98 - 150) / (cell + 6)));
        IReadOnlyList<int> shown = view.Visible(grid);
        int rows = Math.Max(1, (shown.Count + columns - 1) / columns);
        _containerScroll = Math.Clamp(_containerScroll, 0, Math.Max(0, rows - visible));
        Slots.Grid(g, _game, "box", grid, 0, grid.Count, columns, new Rect2(r.Position + new Vector2(0, 98), new Vector2(columns * (cell + 6), visible * (cell + 6))), cell, _game.Pack.Grid, _containerScroll, view);
        float y = r.Position.Y + 98 + visible * (cell + 6) + 8;
        if (rows > visible)
        {
            if (g.Button("box:up", new Rect2(r.Position.X, y, 60, 30), "UP", C.Accent2)) _containerScroll--;
            if (g.Button("box:down", new Rect2(r.Position.X + 70, y, 60, 30), "DOWN", C.Accent2)) _containerScroll++;
        }
        g.Text($"{grid.MassKg:F1} kg   {grid.UsedSu:F1}{(double.IsInfinity(grid.Storage.CapacitySu) ? "" : $" / {grid.Storage.CapacitySu:F0}")} SU", new Vector2(r.Position.X + 150, y + 4), C.Text, 15, UiTheme.Mono);
        y += 44;
        if (g.Button("box:take-all", new Rect2(r.Position.X, y, 220, 44), view.Filtering ? "TAKE SHOWN" : "TAKE ALL", C.Good))
        {
            var only = view.Filtering ? new HashSet<int>(shown) : null;
            Bill moved = ItemGrid.MoveAll(grid, _game.Pack.Grid, true, only == null ? null : only.Contains);
            if (moved.IsEmpty && !grid.Storage.IsEmpty && !(view.Filtering && shown.Count == 0)) _game.Say("BAG FULL", Tones.Caution);
        }
        if (g.Button("box:store-all", new Rect2(r.Position.X + 240, y, 220, 44), bagView.Filtering ? "STORE SHOWN" : "STORE ALL", C.Accent2))
        {
            IReadOnlyList<int> bagShown = bagView.Visible(_game.Pack.Grid, PlayerInventory.ToolbarSlots);
            var only = bagView.Filtering ? new HashSet<int>(bagShown) : null;
            Bill moved = ItemGrid.MoveAll(_game.Pack.Grid, grid, false, only == null ? null : only.Contains);
            if (moved.IsEmpty) _game.Say("NOTHING STORED", Tones.Caution);
        }
        if (g.Button("box:close", new Rect2(r.Position.X, y + 56, 120, 34), "CLOSE", C.Danger))
        {
            if (_game.Opened is { Foods: null } up && up.Grid == open.Grid) _game.CloseContainer();
            _tab = ShowBlocks ? "blocks" : "fab";
        }
    }

    /// <summary>
    /// The block families. In Creative, the build palette: drag one onto your toolbar for a free,
    /// unlimited shortcut. In Survival, a list of what each block is made of and where, how many
    /// you carry and how many the linked structure holds; drag one onto the structure toolbar to
    /// build from that structure's storage. Blocks are crafted in constructors, never conjured here.
    /// </summary>
    void Palette(Gui g, Rect2 r)
    {
        bool creative = _game.Mode == GameMode.Creative;
        Progress p = _game.Progress;
        ItemCatalogue items = _game.Zone.Data.Items;
        PlayerInventory pack = _game.Pack;
        ItemView view = FilterBar.Build(g, "palette", new Rect2(r.Position, new Vector2(r.Size.X, FilterBar.Height)));
        // Creative has every block, the cores too; Survival's cores are items you craft and carry.
        IEnumerable<ItemDef> families = creative
            ? items.Items.Where(i => (i.IsBlock && i.IsListed) || i.Id == PlayerInventory.Core)
            : items.BlockItems.Where(i => i.IsListed && i.Id != PlayerInventory.Core && (i.Unlock is not { Found: true } || p.ItemAllowed(i))); // (a find shows once found)
        var entries = view.Apply(families, i => pack[i.Id])
            .OrderBy(i => view.Sort == ItemSort.Slot ? (p.ItemAllowed(i) ? 0 : 1) : 0).ToList();
        int perPage = 13;
        _paletteScroll = Math.Clamp(_paletteScroll, 0, Math.Max(0, (entries.Count - 1) / perPage));
        float top = r.Position.Y + FilterBar.Height + 24;
        // A row: the block's icon and name, its lock, what one is made of (icons and counts, in columns), how many you and the linked structure hold.
        const float RowH = 34, NameW = 250, LockW = 64, CountW = 110;
        float slot = Ingredients.Slot(RowH, entries.Select(i => i.Ordered?.Inputs));
        for (int i = 0; i < perPage; i++)
        {
            int k = _paletteScroll * perPage + i;
            if (k >= entries.Count) break;
            ItemDef item = entries[k];
            bool allowed = p.ItemAllowed(item);
            var row = new Rect2(r.Position.X, top + i * 40, r.Size.X, RowH);
            g.Fill(row, new Color(allowed ? C.Glass : C.Panel, 0.85f));
            g.Fill(new Rect2(row.Position, new Vector2(5, row.Size.Y)), allowed ? C.Accent : C.Dim);
            float side = Ingredients.Side(RowH);
            if (ItemIcons.Shared.Get(item) is Texture2D icon)
                g.Image(icon, new Rect2(row.Position + new Vector2(10, 2), new Vector2(side, side)), new Color(1, 1, 1, allowed || creative ? 1f : 0.45f));
            float x = row.Position.X + 10 + side + 8;
            g.TextIn(HudLayout.Fit(UiTheme.Label, 14, item.Name, NameW), new Rect2(x, row.Position.Y, NameW, RowH), allowed || creative ? C.Text : C.Dim, 14);
            x += NameW + 8;
            if (!allowed && p.Node(item.Id) is TechNode node)
                g.TextIn(p.StateOf(node) == UnlockState.NeedsLevel ? $"LV {node.Level}" : "LOCKED", new Rect2(x, row.Position.Y, LockW, RowH), C.Warn, 12);
            x += LockW;
            var made = new Rect2(x, row.Position.Y, row.End.X - CountW - 8 - x, RowH);
            g.SetTip(row, () => Tooltips.For(_game, item, 0)); // first: an input's own tooltip, over its icon, wins
            if (creative) g.TextIn("FREE", made, C.Dim, 12);
            else Ingredients.Draw(g, _game, made, item.Recipe?.Inputs, slot, input => pack[input.Id] + (pack.Linked?.Count(input.Id) ?? 0), alpha: allowed ? 1f : 0.55f);
            if (!creative)
                g.TextIn($"{pack[item.Id]}{(pack.Linked != null ? $" + {pack.Linked.Count(item.Id)}" : "")}", new Rect2(row.End.X - CountW, row.Position.Y + 6, CountW - 6, 22), C.Accent2, 14, HorizontalAlignment.Right, UiTheme.Mono);
            if (creative || pack.Linked != null)
                g.Draggable($"palette:{item.Id}", row, new BlockRef(item.Id), item.ShortName, C.Accent);
        }
        float y = top + perPage * 40 + 4;
        if (g.Button("palette:up", new Rect2(r.Position.X, y, 80, 30), "UP", C.Accent2, _paletteScroll > 0)) _paletteScroll--;
        if (g.Button("palette:down", new Rect2(r.Position.X + 90, y, 80, 30), "DOWN", C.Accent2, (_paletteScroll + 1) * perPage < entries.Count)) _paletteScroll++;
    }
}
