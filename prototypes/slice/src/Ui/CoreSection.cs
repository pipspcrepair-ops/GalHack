using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Theme;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Items;
using Slice.Vessels;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>
/// CORE: the systems of the core nearby, the structure you are in or next to (a base, a vessel,
/// the pod) or a device you stand by: its manufacturing (every constructor on it, with ammo
/// restock), its storage, its settings (core mode, gravity, its cryopods as Home, auto-transmit, power, lights)
/// and its numbers (power, CPU, mass; for a vessel the four handling numbers and lift margin).
/// With several near, the one you are in or the nearest is picked; the row of buttons switches.
/// </summary>
public sealed class CoreSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    // Remembered for the next time the tab is open, not held: a structure kept here held its whole world once that was freed.
    readonly WeakReference _pick = new(null);
    object _picked { get => _pick.Target; set => _pick.Target = value; }
    int _machine;
    readonly ConstructorSection _constructor;
    int _storageScroll;
    readonly StructureSection _structure;

    /// <summary>How near a device must be to show here, m. A structure shows anywhere inside its own area (<see cref="Slice.Construction.StructureArea"/>), however large.</summary>
    public const float DeviceReach = 6f;

    /// <summary>The chooser's buttons a row, and rows.</summary>
    const int PerRow = 6, MaxRows = 3;

    public CoreSection(Game.Game game)
    {
        _game = game;
        _constructor = new ConstructorSection(game, () => CurrentMachine, "MANUFACTURING", "core");
        _structure = new StructureSection(game, () => _picked as Vessel);
    }

    public Vector2 PreferredSize => new(1560, 790);

    /// <summary>The cores in reach: what you are in first, then nearest first, then those reached by their comms elsewhere.</summary>
    public List<object> Near()
    {
        var near = new List<(object thing, float d)>();
        Vector3 feet = _game.Survivor.WorldFeet;
        // A structure's panels work inside its area (bases, capital, small and hover vessels alike), and as far as its comms reach.
        foreach (Vessel v in _game.Zone.Vessels.Where(v => !v.IsWreck && v.Structure.Core != null && (_game.Survivor.Aboard == v || _game.Survivor.Seated == v)).Concat(_game.Reachable()).Distinct())
        {
            bool aboard = _game.Survivor.Aboard == v || _game.Survivor.Seated == v;
            near.Add((v, aboard ? -1f : v.Zone == _game.Zone ? Slice.Construction.StructureArea.Distance(v, feet) : float.MaxValue));
        }
        foreach (Device dev in _game.Zone.Devices)
        {
            if (dev.Constructor == null) continue; // a climate node has a hopper, not a panel
            float d = dev.GlobalPosition.DistanceTo(feet);
            if (d <= DeviceReach) near.Add((dev, d));
        }
        return near.OrderBy(n => n.d).Select(n => n.thing).ToList();
    }

    /// <summary>The structure's settings and numbers column.</summary>
    public StructureSection Structure => _structure;

    /// <summary>The structure or device the panel is on.</summary>
    public object Picked => _picked;

    public void Pick(object thing, int index = 0)
    {
        _picked = thing;
        _machine = index;
    }

    /// <summary>The menu shut: the teleporters listed, each with its structure, are let go (listed afresh when next shown).</summary>
    public void Shut() => (_pads, _padsAt) = (new(), 0);

    Constructor CurrentMachine => _picked switch
    {
        Device d => d.Constructor,
        Vessel v when v.Machines.Count > 0 => v.Machines.Values.ElementAt(Math.Clamp(_machine, 0, v.Machines.Count - 1)),
        _ => null,
    };

    public void Build(Gui g, Rect2 area)
    {
        List<object> near = Near();
        if (_picked == null || !near.Contains(_picked)) _picked = near.FirstOrDefault();
        Vector2 o = area.Position;
        if (_picked == null)
        {
            g.Caption("NO CORE IN RANGE", o, area.Size.X, C.Warn);
            return;
        }
        // The chooser.
        // Every core whose area you are in: pick which one to manage.
        int shown = Math.Min(near.Count, PerRow * MaxRows), rows = (shown + PerRow - 1) / PerRow;
        for (int i = 0; i < shown; i++)
        {
            string name = near[i] switch { Vessel v => v.Name, Device d => d.Label, _ => "?" };
            if (g.Tab($"core:pick:{i}", new Rect2(o + new Vector2(i % PerRow * 210, i / PerRow * 40), new Vector2(200, 36)), HudLayout.Fit(UiTheme.Label, 18, name.ToUpperInvariant(), 186), near[i] == _picked, C.Accent)) Pick(near[i]);
        }
        float top = 50 + (rows - 1) * 40;
        var body = new Rect2(o + new Vector2(0, top), new Vector2(area.Size.X, area.Size.Y - top));
        if (_picked is Device device)
        {
            _constructor.Build(g, new Rect2(body.Position, new Vector2(700, body.Size.Y)));
            DeviceStorage(g, new Rect2(body.Position + new Vector2(730, 0), new Vector2(area.End.X - body.Position.X - 730, body.Size.Y)), device);
            return;
        }
        var v2 = (Vessel)_picked;
        // Side by side: the structure's settings and numbers, its constructor and queue, its storage.
        _structure.Build(g, new Rect2(body.Position, new Vector2(400, body.Size.Y)));
        float barH = BarStrip(g, v2, body.Position + new Vector2(420, 0), 620);
        var machines = new Rect2(body.Position + new Vector2(420, barH), new Vector2(620, body.Size.Y - barH));
        bool sends = v2.SendMW > 0;
        if (sends && g.Tab("core:teleport", new Rect2(machines.Position + new Vector2(v2.Machines.Count * 140, 0), new Vector2(130, 30)), "TELEPORT", _machine == v2.Machines.Count, C.Accent2))
            _machine = v2.Machines.Count;
        if (sends && _machine == v2.Machines.Count) Teleports(g, new Rect2(machines.Position + new Vector2(0, 40), new Vector2(machines.Size.X, machines.Size.Y - 40)), v2);
        else if (v2.Machines.Count == 0)
        {
            g.Caption("MANUFACTURING", machines.Position, machines.Size.X);
            g.Text("NONE", machines.Position + new Vector2(0, 40), C.Dim, 15);
        }
        else
        {
            for (int i = 0; i < v2.Machines.Count; i++)
            {
                Constructor c = v2.Machines.Values.ElementAt(i);
                if (g.Tab($"core:machine:{i}", new Rect2(machines.Position + new Vector2(i * 140, 0), new Vector2(130, 30)), c.Def.Tag, i == _machine, C.Accent2)) _machine = i;
            }
            bool broken = _machine < v2.Machines.Count && v2.Structure.Get(v2.Machines.Keys.ElementAt(Math.Max(0, _machine))).Broken;
            if (broken || !v2.Powered) g.Text(broken ? "BROKEN" : v2.PowerOn ? "NO POWER" : "POWER OFF", machines.Position + new Vector2(300, 6), C.Danger, 15);
            _constructor.Build(g, new Rect2(machines.Position + new Vector2(0, 40), new Vector2(machines.Size.X, machines.Size.Y - 40)));
        }
        var column = new Rect2(body.Position + new Vector2(1060, 0), new Vector2(area.End.X - body.Position.X - 1060, body.Size.Y));
        StorageColumn(g, column, v2.StorageGrid, v2.Name, () => _game.Open(new OpenContainer
        {
            Title = $"{v2.Name} storage", Grid = v2.StorageGrid, Vessel = v2, Where = () => v2.Body.Position.ToGodot(),
        }));
    }

    List<Slice.Orbit.TeleportPad> _pads = new();
    ulong _padsAt;

    /// <summary>
    /// The teleport page: every teleporter the sleepers have built, a row each (structure, world, how far), and the send's state: CAP
    /// while the bank can't pay a send. A row sends you, standing on one of this structure's pads.
    /// </summary>
    void Teleports(Gui g, Rect2 r, Vessel v)
    {
        Slice.Orbit.Spaceflight flight = _game.Spaceflight;
        if (Time.GetTicksMsec() - _padsAt > 1000 || _padsAt == 0)
        {
            _pads = flight.Pads();
            _padsAt = Time.GetTicksMsec();
        }
        var here = flight.PadUnder(_game.Local.Body);
        string state = flight.Jumping?.Running == true ? "SENDING" : !v.PowerOn ? "POWER OFF" : !v.CanSend ? "CAP" : here?.Vessel != v ? "OFF PAD" : "READY";
        g.Text($"{state}   {v.SendMW * v.Power.Rules.SendSeconds:F2} MJ", r.Position, state is "READY" or "SENDING" ? C.Accent2 : C.Danger, 15);
        float y = r.Position.Y + 30, rowH = 36;
        for (int i = 0; i < _pads.Count && y + rowH <= r.End.Y; i++, y += rowH + 4)
        {
            Slice.Orbit.TeleportPad pad = _pads[i];
            bool self = pad.Vessel != null && here is var (hv, hc) && hv == pad.Vessel && hc == pad.Cell;
            var row = new Rect2(r.Position.X, y, r.Size.X, rowH);
            if (g.Button($"core:teleport:{i}", row, "", C.Accent2, enabled: !self && state == "READY"))
                flight.Teleport(pad);
            Color text = self ? C.Dim : C.Text;
            g.TextIn(HudLayout.Fit(UiTheme.Label, 16, pad.Name.ToUpperInvariant(), 220), new Rect2(row.Position + new Vector2(14, 6), new Vector2(220, 24)), text, 16);
            g.TextIn(HudLayout.Fit(UiTheme.Label, 16, pad.World, 180), new Rect2(row.Position + new Vector2(244, 6), new Vector2(180, 24)), text, 16);
            g.TextIn(flight.Away(pad), new Rect2(row.Position + new Vector2(430, 6), new Vector2(row.Size.X - 440, 24)), text, 16, HorizontalAlignment.Right);
        }
    }

    /// <summary>A function of the structure's bar picked up, in the strip or the list under it: the slot it is on.</summary>
    sealed record BarDrag(Vessel Vessel, int Slot);

    /// <summary>
    /// The structure's toolbar as the pilot arranges it: a page of nine slots, each function's label and state; drag one onto
    /// another and they swap, the arrangement kept with the structure. With more functions than a page holds, a button for
    /// each page and, under the slots, every function with the page and number it is on, to drag onto any slot. Returns its
    /// height (0 with nothing on the bar).
    /// </summary>
    float BarStrip(Gui g, Vessel v, Vector2 at, float width)
    {
        StructureBar bar = v.Bar;
        if (bar.Functions.Count == 0) return 0;
        g.Caption("BAR", at, width);
        for (int p = 0; bar.Pages > 1 && p < bar.Pages; p++)
            if (g.Button($"core:bar:page:{p}", new Rect2(at + new Vector2(width - (bar.Pages - p) * 40 + 4, -4), new Vector2(36, 24)), $"{p + 1}", C.Accent2, lit: p == bar.Page, size: 14)) bar.Show(p);
        BarSlot[] slots = bar.Arranged();
        int first = bar.Page * StructureBar.Slots;
        float cell = (width - (StructureBar.Slots - 1) * 6) / StructureBar.Slots;
        for (int i = 0; i < StructureBar.Slots; i++)
        {
            var r = new Rect2(at + new Vector2(i * (cell + 6), 34), new Vector2(cell, 50));
            BarSlot f = slots[first + i];
            bool on = f != null && bar.IsOn(f);
            Color tone = Tone(f);
            g.Draggable($"core:bar:{first + i}", r, f == null ? null : new BarDrag(v, first + i), f?.Label ?? "", tone);
            if (g.DropTarget($"core:bar:{first + i}", r, out object dropped) && dropped is BarDrag d && d.Vessel == v) bar.Move(d.Slot, first + i);
            g.Fill(r, new Color(on ? tone : C.Glass, on ? 0.85f : 0.55f));
            g.Outline(r, new Color(tone, f == null ? 0.3f : 0.8f), 1.5f);
            g.Text($"{i + 1}", r.Position + new Vector2(4, 2), on ? C.Glass : C.Dim, 12, UiTheme.Mono);
            if (f != null) g.TextIn(HudLayout.Fit(UiTheme.Label, 13, f.Label, cell - 6), new Rect2(r.Position + new Vector2(2, 22), new Vector2(cell - 4, 22)), on ? C.Glass : C.Text, 13, HorizontalAlignment.Center);
        }
        if (bar.Pages == 1) return 96;
        const int Across = 5;
        const float High = 26;
        float wide = (width - (Across - 1) * 6) / Across;
        for (int k = 0; k < bar.Functions.Count; k++)
        {
            BarSlot f = bar.Functions[k];
            int slot = Array.IndexOf(slots, f);
            var r = new Rect2(at + new Vector2(k % Across * (wide + 6), 94 + k / Across * (High + 4)), new Vector2(wide, High));
            bool here = slot / StructureBar.Slots == bar.Page;
            g.Draggable($"core:function:{f.Key}", r, new BarDrag(v, slot), f.Label, Tone(f));
            g.Fill(r, new Color(C.Glass, 0.55f));
            g.Outline(r, new Color(Tone(f), here ? 0.8f : 0.35f), 1.5f);
            g.TextIn(HudLayout.Fit(UiTheme.Label, 12, f.Label, wide - 34), new Rect2(r.Position + new Vector2(6, 4), new Vector2(wide - 34, 18)), C.Text, 12);
            g.TextIn($"{slot / StructureBar.Slots + 1}·{slot % StructureBar.Slots + 1}", new Rect2(r.Position + new Vector2(0, 4), new Vector2(wide - 6, 18)), here ? C.Text : C.Dim, 12, HorizontalAlignment.Right, UiTheme.Mono);
        }
        return 104 + (bar.Functions.Count + Across - 1) / Across * (High + 4);
    }

    /// <summary>A bar slot's colour, by what its number does.</summary>
    static Color Tone(BarSlot f) => f == null ? C.Dim : f.Act switch { BarAct.Select => C.Accent, BarAct.Run => C.Holo, _ => C.Good };

    void DeviceStorage(Gui g, Rect2 r, Device d) =>
        StorageColumn(g, r, d.Grid, $"{d.Label} hopper", () => _game.Open(new OpenContainer { Title = $"{d.Label} hopper", Grid = d.Grid, Device = d, Where = () => d.GlobalPosition }));

    /// <summary>
    /// A storage's stacks through the shared filter bar (text, categories, sort), each draggable
    /// onto your bag or the structure toolbar, with quick moves to and from your bag (acting on
    /// what is shown while a filter is on) and a button to open it beside your bag.
    /// </summary>
    void StorageColumn(Gui g, Rect2 r, ItemGrid grid, string name, Action open)
    {
        g.Caption("STORAGE", r.Position, r.Size.X);
        grid.Reconcile();
        SharedStorage s = grid.Storage;
        g.Text($"{s.UsedSu:F0} / {s.CapacitySu:F0} SU · {s.MassKg:F0} kg", r.Position + new Vector2(0, 30), C.Text, 13, UiTheme.Mono);
        g.Bar(new Rect2(r.Position + new Vector2(0, 50), new Vector2(r.Size.X, 8)), s.UsedSu, Math.Max(1, s.CapacitySu), C.Accent2, 16);
        ItemView view = FilterBar.Build(g, "storage", new Rect2(r.Position + new Vector2(0, 64), new Vector2(r.Size.X, FilterBar.Height)));
        int columns = Math.Max(1, (int)((r.Size.X + 6) / 56));
        // As many rows as the column has room for, above its buttons (and the blueprint button under them).
        float cellsTop = r.Position.Y + 66 + FilterBar.Height;
        int visRows = Math.Max(4, (int)((r.End.Y - 44 - 26 - 120 - cellsTop) / 56));
        var cells = new Rect2(new Vector2(r.Position.X, cellsTop), new Vector2(r.Size.X, visRows * 56 - 6));
        IReadOnlyList<int> shownSlots = view.Visible(grid);
        int rows = Math.Max(1, (shownSlots.Count + columns - 1) / columns);
        _storageScroll = Math.Clamp(_storageScroll, 0, Math.Max(0, rows - visRows));
        Slots.Grid(g, _game, "store", grid, 0, grid.Count, columns, cells, 50, _game.Pack.Grid, _storageScroll, view);
        float y = cells.End.Y + 6;
        g.Text($"{s.Stacks.Count()} KINDS{(view.Filtering ? $" · {shownSlots.Count} SHOWN" : "")}", new Vector2(r.Position.X, y), C.Dim, 13);
        if (rows > visRows)
        {
            if (g.Button("store:up", new Rect2(r.End.X - 146, y - 2, 70, 24), "UP", C.Accent2, _storageScroll > 0, size: 12)) _storageScroll--;
            if (g.Button("store:down", new Rect2(r.End.X - 72, y - 2, 70, 24), "DOWN", C.Accent2, _storageScroll + visRows < rows, size: 12)) _storageScroll++;
        }
        y += 26;
        var only = view.Filtering ? new HashSet<int>(shownSlots) : null;
        float half = (r.Size.X - 8) / 2;
        if (g.Button("storage:store-all", new Rect2(r.Position.X + half + 8, y, half, 34), "STORE BAG", C.Accent2, size: 14))
        {
            Bill moved = ItemGrid.MoveAll(_game.Pack.Grid, grid, false);
            if (moved.IsEmpty) _game.Say("NOTHING STORED", Tones.Caution);
        }
        if (g.Button("storage:store-raw", new Rect2(r.Position.X, y, half, 34), "STORE ORE + MATS", C.Accent2, size: 14))
        {
            var moved = new Bill();
            PlayerInventory pack = _game.Pack;
            for (int i = pack.Grid.Toolbar; i < pack.Grid.Count; i++)
            {
                Slot slot = pack.Grid[i];
                if (slot.Item == null) continue;
                ItemDef item = s.Catalogue.Item(slot.Item);
                if (item.Category is not (ItemCategory.Raw or ItemCategory.Refined or ItemCategory.Part)) continue;
                string id = slot.Item;
                int n = ItemGrid.QuickMove(pack.Grid, i, grid);
                if (n > 0) moved.Add(id, n);
            }
            if (moved.IsEmpty) _game.Say("NOTHING STORED", Tones.Caution);
        }
        if (g.Button($"storage:take-made", new Rect2(r.Position.X, y + 42, r.Size.X, 34), "TAKE MADE ITEMS", C.Good, size: 14))
        {
            var moved = new Bill();
            for (int i = 0; i < grid.Count; i++)
            {
                Slot slot = grid[i];
                if (slot.Item == null || (only != null && !only.Contains(i))) continue;
                ItemDef item = s.Catalogue.Item(slot.Item);
                if (item.Category is ItemCategory.Raw or ItemCategory.Refined or ItemCategory.Part) continue;
                string id = slot.Item;
                int n = ItemGrid.QuickMove(grid, i, _game.Pack.Grid);
                if (n > 0) moved.Add(id, n);
            }
            if (moved.IsEmpty) _game.Say("NOTHING TAKEN", Tones.Caution);
        }
        if (g.Button($"storage:open", new Rect2(r.Position.X, y + 84, r.Size.X, 34), "OPEN BY BAG", C.Accent)) open();
    }
}

/// <summary>
/// A structure's settings and numbers, on two pages so the column fits whatever it carries: SETTINGS (core
/// mode, the pilot, gravity, power, lights, its cryopods as Home, auto-transmit) and NUMBERS (mass, its live power: capacitor,
/// generators against draw, fuel time; storage, its drives' reach on the jump fuel in its storage, and a
/// vessel's four numbers and lift margin). The mode switch is here on the Tab menu's CORE
/// tab and nowhere else, in its warning stripes: it works at any time, even in flight, and nothing
/// refuses it. It warns about missing parts and leaves the choice to the player.
/// </summary>
public sealed class StructureSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    readonly Func<Vessel> _vessel;
    /// <summary>The NUMBERS page is showing (else SETTINGS).</summary>
    public bool ShowNumbers;

    public StructureSection(Game.Game game, Func<Vessel> vessel)
    {
        _game = game;
        _vessel = vessel;
    }

    public Vector2 PreferredSize => new(500, 900);

    /// <summary>The switch, in its stripes: one button a mode, the one it is in lit, and what each mode still lacks. Returns the y below it.</summary>
    float ModeSwitch(Gui g, Vessel v, Vector2 at, float width)
    {
        const float Band = 14, Rows = 122;
        Structure s = v.Structure;
        var panel = new Rect2(at, new Vector2(width, Rows));
        g.Stripes(panel, Band, C.Warn);
        Rect2 inner = panel.Grow(-Band);
        g.Fill(inner, new Color(C.Glass, 0.92f));
        CoreMode[] modes = ModeFit.Modes;
        float each = (inner.Size.X - 6 * (modes.Length + 1)) / modes.Length;
        int size = 16; // (or as large as lets the longest name stand whole on its button)
        while (size > 10 && modes.Any(m => DiegeticUi.Theme.Paint.TextWidth(UiTheme.Label, size, ModeFit.Name(m)) > each - 16)) size--;
        for (int i = 0; i < modes.Length; i++)
        {
            CoreMode m = modes[i];
            var r = new Rect2(inner.Position.X + 6 + i * (each + 6), inner.Position.Y + 6, each, 32);
            if (g.Button($"core:mode:{m.ToString().ToLowerInvariant()}", r, ModeFit.Name(m), C.Warn, lit: s.Mode == m, size: size) && s.Mode != m) Switch(v, m);
        }
        float y = inner.Position.Y + 44;
        foreach (CoreMode m in modes)
        {
            string warning = ModeFit.Warning(m, v.MissingFor(m));
            string line = warning ?? $"{ModeFit.Name(m)}: READY";
            g.TextIn(HudLayout.Fit(UiTheme.Label, 12, line, inner.Size.X - 16), new Rect2(inner.Position.X + 8, y, inner.Size.X - 16, 16), warning == null ? C.Good : C.Warn, 12);
            y += 16;
        }
        return panel.End.Y + 8;
    }

    /// <summary>Whatever the structure is doing, it switches. The console says what that will mean.</summary>
    void Switch(Vessel v, CoreMode mode)
    {
        v.SwitchMode(mode);
        string warning = v.ModeWarning;
        // The panel shows the mode; only a problem with it is said.
        if (warning != null) _game.Say(warning, Tones.Caution);
    }

    /// <summary>Colour, mode, speed and brightness for the structure's lights: the one picked with Shift+E, else all of them. Quiet: four short rows.</summary>
    float LightStyle(Gui g, Vessel v, Vector2 at, float width)
    {
        bool any = v.Structure.Blocks().Any(b => v.Structure.TypeOf(b.block).IsLight);
        if (!any) return at.Y;
        Int3? one = _game.LightEdit is Int3 c && v.Structure.TryGet(c, out Block lb) && v.Structure.TypeOf(lb).IsLight ? c : null;
        LightSettings cur = one is Int3 cell ? v.Structure.LightAt(cell) : v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).IsLight).Select(b => v.Structure.LightAt(b.pos)).First();
        float y = at.Y;
        if (g.Button("light:target", new Rect2(at.X, y, width, 24), one != null ? "ONE LIGHT" : "ALL LIGHTS", C.Dim, size: 12) && one != null) _game.LightEdit = null;
        y += 28;
        uint[] pal = LightSettings.Palette;
        float sw = (width - (pal.Length - 1) * 4) / pal.Length;
        for (int i = 0; i < pal.Length; i++)
            if (g.Button($"light:col:{i}", new Rect2(at.X + i * (sw + 4), y, sw, 26), "", ChunkMesher.Rgb(pal[i]), lit: cur.Color == pal[i], size: 12))
                v.StyleLights(one, s => s.WithColor(pal[i]));
        y += 32;
        LightAnim[] modes = Enum.GetValues<LightAnim>();
        float mw = (width - (modes.Length - 1) * 4) / modes.Length;
        for (int i = 0; i < modes.Length; i++)
        {
            LightAnim m = modes[i];
            if (g.Button($"light:mode:{i}", new Rect2(at.X + i * (mw + 4), y, mw, 28), m.ToString().ToUpperInvariant(), C.Accent2, lit: cur.Anim == m, size: 12))
                v.StyleLights(one, s => (m == LightAnim.Fade && s.With(m).Color2 == LightSettings.Steady(s.Color).Color2 ? s.With(m).WithColor2(pal[(Array.IndexOf(pal, s.Color) + 5) % pal.Length]) : s.With(m)).WithSeed(one is Int3 p ? (p.X * 7 + p.Y * 13 + p.Z * 29) : 0));
        }
        y += 34;
        for (int i = 0; i < LightSettings.Speeds.Length; i++)
        {
            float sp = LightSettings.Speeds[i];
            float spw = (width - 8) / 3;
            if (g.Button($"light:speed:{i}", new Rect2(at.X + i * (spw + 4), y, spw, 26), LightSettings.SpeedNames[i], C.Accent2, lit: MathF.Abs(cur.Speed - sp) < 0.01f, size: 12))
                v.StyleLights(one, s => s.WithSpeed(sp));
        }
        y += 32;
        // How bright: steps either side of today's (NORMAL, a new light's).
        string[] levels = LightSettings.LevelNames;
        float lw = (width - (levels.Length - 1) * 4) / levels.Length;
        for (int i = 0; i < levels.Length; i++)
        {
            int step = i - LightSettings.Middle;
            if (g.Button($"light:level:{i}", new Rect2(at.X + i * (lw + 4), y, lw, 26), levels[i], C.Accent2, lit: cur.Step == step, size: 12))
                v.StyleLights(one, s => s.WithStep(step));
        }
        return y + 36;
    }

    public void Build(Gui g, Rect2 area)
    {
        Vessel v = _vessel();
        Vector2 o = area.Position;
        if (v == null) return;
        Structure s = v.Structure;
        g.Caption($"{v.Name.ToUpperInvariant()} · {BlueprintsSection.ModeLabel(s.Mode)}", o, area.Size.X);
        float y = o.Y + 36;
        // Two pages, so the column fits above the alerts' corner whatever the structure carries.
        float half = (area.Size.X - 6) / 2;
        if (g.Tab("core:page:settings", new Rect2(o.X, y, half, 30), "SETTINGS", !ShowNumbers, C.Accent2)) ShowNumbers = false;
        if (g.Tab("core:page:numbers", new Rect2(o.X + half + 6, y, half, 30), "NUMBERS", ShowNumbers, C.Accent2)) ShowNumbers = true;
        y += 40;
        if (ShowNumbers)
        {
            Numbers(g, v, o.X, y, area.Size.X);
            return;
        }
        // ---- Settings ---------------------------------------------------------------------------
        bool Toggle(string id, string label, bool on, bool enabled = true)
        {
            bool clicked = g.Button(id, new Rect2(o.X, y, area.Size.X, 32), $"{label}: {(on ? "ON" : "OFF")}", on ? C.Good : C.Accent2, enabled, lit: on, size: 15);
            y += 38;
            return clicked;
        }
        y = ModeSwitch(g, v, new Vector2(o.X, y), area.Size.X);
        // The pilot role: whoever holds it flies, and their seat is forward. It can go to anyone in a seat.
        if (v.Flight != null && v.Roles.Seated.Count > 0)
        {
            var seated = v.Roles.Seated.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            string next = seated[(seated.IndexOf(v.Roles.Pilot ?? seated[0]) + 1) % seated.Count];
            if (g.Button("core:pilot", new Rect2(o.X, y, area.Size.X, 32), $"PILOT: {(v.Roles.Pilot ?? "nobody").ToUpperInvariant()}{(seated.Count > 1 ? " (HAND OVER)" : "")}", C.Accent2, enabled: seated.Count > 1, size: 15)) v.Roles.Assign(next);
            y += 38;
        }
        if (Toggle("core:gravity", "CORE GRAVITY", s.GravityOn)) v.SetGravity(!s.GravityOn);
        if (Toggle("core:power", "POWER", v.PowerOn)) v.PowerOn = !v.PowerOn;
        if (Toggle("core:lights", "LIGHTS", v.LightsOn)) v.LightsOn = !v.LightsOn;
        y = LightStyle(g, v, new Vector2(o.X, y), area.Size.X);
        // Home is a cryopod of yours (owner, 4 Dec: "One Home flag"): each pod on it, flagged as yours or not; a dead one can't be.
        int n = 0;
        foreach (Slice.Start.CryoPod pod in v.Pods.Values)
        {
            bool home = _game.Local.Respawn.Home == pod.Id;
            if (Toggle($"core:home:{n++}", $"CRYOPOD {n} · HOME", home, pod.Alive && v.IsPlayers)) _game.SetHome(_game.Local, home ? null : pod);
        }
        if (Toggle("core:transmit", "AUTO-TRANSMIT TO HOME", v.AutoTransmit)) v.AutoTransmit = !v.AutoTransmit;
        // Each shield generator's bubble: a sphere, or an oval along one of the structure's axes (owner, 21 Dec); a click sets the next.
        int k = 0;
        foreach (var (cell, _) in s.Devices().Where(d => s.TypeOf(d.block).Function == "shield").OrderBy(d => d.pos.Z).ThenBy(d => d.pos.Y).ThenBy(d => d.pos.X).ToList())
        {
            ShieldShape now = v.Power.ShapeAt(cell);
            if (g.Button($"core:shield:{k++}", new Rect2(o.X, y, area.Size.X, 32), $"SHIELD {k} · {ShieldShapes.Name(now)}", C.Accent2, size: 15))
                if (v.Power.SetShape(cell, ShieldShapes.All[(Array.IndexOf(ShieldShapes.All, now) + 1) % ShieldShapes.All.Length])) v.ApplyEdits();
            y += 38;
        }
    }

    /// <summary>The NUMBERS page: mass, power and storage, and a vessel's four handling numbers and lift margin.</summary>
    void Numbers(Gui g, Vessel v, float x, float y, float width)
    {
        StructureStats st = v.StructureStats;
        void Row(string label, string value, Color colour)
        {
            g.Text(label, new Vector2(x, y), C.Dim, 14);
            g.TextIn(HudLayout.Fit(UiTheme.Mono, 15, value, width - 150), new Rect2(x + 150, y - 1, width - 150, 20), colour, 15, HorizontalAlignment.Left, UiTheme.Mono);
            y += 26;
        }
        Row("MASS", $"{st.Mass:F2} t · {st.Blocks} BLOCKS", C.Text);
        // The live power: the capacitor's charge (and a bar), the generators' output against the draw, the fuel's time at that draw.
        StructurePower p = v.Power;
        bool shortOf = v.PowerOn && p.Short;
        Row("CAPACITOR", $"{p.ChargeMJ:F1} / {p.CapacityMJ:F0} MJ", p.Low ? C.Danger : C.Text);
        g.Bar(new Rect2(x, y - 6, width, 6), p.ChargeMJ, Math.Max(1e-6, p.CapacityMJ), shortOf || p.Low ? C.Danger : C.Good, 20, p.Low ? new Color(C.Danger, 0.35f) : null); // (nearly empty, its bar is red all along)
        y += 6;
        Row("POWER", !v.PowerOn ? "OFF" : p.GeneratorMW <= 0 ? "NO GENERATOR" : $"{p.OutputMW:F3} / {p.GeneratorMW:F2} MW · DRAW {p.DrawMW:F3}", shortOf ? C.Danger : C.Good);
        double left = p.SecondsLeft;
        string time = p.FuelUnits <= 0 ? "NO FUEL" : double.IsInfinity(left) ? "IDLE"
            : left >= 3600 ? $"{(int)(left / 3600)} h {(int)(left % 3600 / 60):D2} min" : $"{(int)(left / 60)} min {(int)(left % 60):D2} s";
        string burning = p.Burning is string id && v.Storage.Catalogue.TryGet(id, out ItemDef fuel) ? $" · {(fuel.Short ?? fuel.Name).ToUpperInvariant()}" : "";
        Row("AIR", $"{v.AirLevel * 100:F0}%", v.AirLevel >= 1 ? C.Good : v.AirLevel > 0 ? C.Warn : C.Danger);
        Row("FUEL", $"{p.FuelUnits:F0} U · {time}{burning}", p.FuelUnits <= 0 ? C.Danger : left < 300 ? C.Warn : C.Text);
        // The drives' reach on the jump fuel in storage (the drives themselves come in phase 2).
        foreach (var (function, label) in new[] { ("warp-drive", "WARP"), ("fold-drive", "FOLD DRIVE") })
            if (p.Range(function) is { } r) Row(label, $"{r.Reach:F0} {r.Unit}", r.Reach >= 1 ? C.Text : C.Danger);
            else if (p.Missing(function) is "BROKEN" and var broken) Row(label, broken, C.Danger);
        Row("STORAGE", $"{v.Storage.UsedSu:F0} / {st.StorageCapacity:F0} SU", C.Text);
        if (v.Stats is HandlingStats h && !v.IsBase)
        {
            Row("ACCEL F / B", $"{h.Accel(Direction.Forward):F1} / {h.Accel(Direction.Back):F1} m/s²", C.Text);
            Row("ACCEL UP / SIDE", $"{h.Accel(Direction.Up):F1} / {h.Accel(Direction.Right):F1} m/s²", C.Text);
            Row("TURN", h.TurnCapped ? $"{h.TurnRate:F0} °/s · CAPPED" : $"{h.TurnRate:F0} °/s", C.Text);
            Row("TOP SPEED", $"{h.TopSpeed:F0} m/s", C.Text);
            // Too heavy says so in the row itself: a line of its own ran the page onto the alerts' row.
            Row("LIFT MARGIN", h.CanLiftOff ? $"{h.LiftMargin:+0;-0} kN · {h.SpareLift:F1} t SPARE" : $"{h.LiftMargin:+0;-0} kN · TOO HEAVY", h.CanLiftOff ? C.Good : C.Danger);
        }
    }
}
