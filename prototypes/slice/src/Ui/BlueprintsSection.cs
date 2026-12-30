using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiegeticUi.Theme;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Vessels;
using Palette = DiegeticUi.Theme.Palette;
using Structure = GalHack.Structures.Structure;

namespace Slice.Ui;

/// <summary>
/// BLUEPRINTS: the library (the starter set under Large and Small, the player's own under Yours),
/// the selected blueprint on a turntable, its numbers, what it takes and which of its devices are
/// still locked, PLACE and SAVE. Blueprints live here and nowhere else: never on the toolbar.
///
/// PLACE in Creative sets the whole structure down at once on the nearest clear ground ahead (or
/// says why it can't); in Survival it starts the projector, which builds it block by block from
/// your bag, and only once its devices are unlocked. SAVE keeps the structure you sit in or look
/// at (one of yours) as a new blueprint under a name. One with cargo has a toggle, STOCKED or EMPTY: stocked, the bill has two parts,
/// the hull's and the cargo's.
///
/// BUILDING, over the library, has a row for each craft half built in the world you are in, whoever began it: what it still takes, GO ON, its own
/// STOCKED or EMPTY, and END. The library's rows always start another.
/// </summary>
public sealed class BlueprintsSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    BlueprintLibrary _library;
    /// <summary>The library being read, on a worker from the moment the menu is made, while the world loads.</summary>
    readonly Task<BlueprintLibrary> _reading;
    BlueprintPreview _preview;
    string _selected;
    /// <summary>The half-built craft picked in the list, by its ID, or 0 for a blueprint of the library's.</summary>
    ulong _craft;
    int _scroll;
    string _why;
    Vector2 _dragFrom;

    /// <summary>Why the last PLACE set nothing down, or null.</summary>
    public string Why => _why;

    /// <summary>The save dialog is up.</summary>
    public bool Saving { get; private set; }
    string _saveProblem;

    /// <summary>The half-built craft whose blueprint END asks about, or null: only while it is the one picked, with something of it still to build.</summary>
    public Vessel Ending => Picked is { Build.Done: false } v && v.Id == _ending ? v : null;
    ulong _ending;

    public const string NameBox = "blueprint-name";
    const float RowH = 38f;
    /// <summary>The bottom of the library's column, left clear for the alerts' row (the toolbar's line at the far left).</summary>
    const float AlertsRoom = 140f;

    public BlueprintsSection(Game.Game game)
    {
        _game = game;
        GameData data = GameData.Shared;
        _reading = Task.Run(() => new BlueprintLibrary(data, Units.StandardGravity));
    }

    public Vector2 PreferredSize => new(1560, 790);

    /// <summary>It is read: opening the tab waits for nothing.</summary>
    public bool Read => _reading.IsCompleted;

    /// <summary>The library, its numbers on the zone's gravity (asked for before the worker has read it, it waits for the rest).</summary>
    public BlueprintLibrary Library
    {
        get
        {
            _library ??= _reading.GetAwaiter().GetResult();
            _library.On(_game.Zone.Physics.Zone.Strength);
            return _library;
        }
    }

    public LibraryEntry Selected
    {
        get
        {
            var all = Library.All.ToList();
            return all.FirstOrDefault(e => e.File == _selected) ?? all.FirstOrDefault();
        }
    }

    public void Select(LibraryEntry e)
    {
        (_selected, _craft, _why) = (e?.File, 0, null);
    }

    /// <summary>The craft half built in the world you are in (and one finished with something left out, till that is cleared), nearest first.</summary>
    public List<Vessel> Builds
    {
        get
        {
            return _game.Survivor.Zone.Vessels.Where(v => v.Build != null).OrderBy(Away).ThenBy(v => v.Id).ToList();
        }
    }

    float Away(Vessel v) => v.Body.WorldPosition.ToGodot().DistanceTo(_game.Survivor.WorldFeet);

    /// <summary>The half-built craft picked in the list, or null.</summary>
    public Vessel Picked => _craft == 0 ? null : Builds.Find(v => v.Id == _craft);

    public void Select(Vessel v) => (_craft, _why) = (v.Id, null);

    /// <summary>What the tab shows changes with these.</summary>
    public string Signature => $"{_selected}|{Saving}|{Ending?.Id}|{_why}|{_saveProblem}|{_library?.Version}|{_library?.Gravity}|{Busy}|{Creative}|{_game.Settings.Stocked}|{_game.Settings.StockedSurvival}|{_craft}|{string.Join(",", Builds.Select(v => $"{v.Id} {Progress(v)}"))}|{(_preview?.Dragging == true ? Time.GetTicksMsec() / 33 : 0)}";

    /// <summary>The structure SAVE would keep: the one you sit in, else the one you look at, else the one you stand in; yours only.</summary>
    public Vessel SaveTarget()
    {
        Survivor s = _game.Survivor;
        if (Owned(s.Seated)) return s.Seated;
        if (s.Zone.Look(s, 40f, Mask.Solid, out LookHit hit) && Owned(hit.Vessel)) return hit.Vessel;
        return Owned(s.Aboard) ? s.Aboard : null;
    }

    static bool Owned(Vessel v) => v?.IsPlayers == true;

    Vessel _target;

    public void Build(Gui g, Rect2 area)
    {
        if (!g.Drawing) _target = Saving ? _target : SaveTarget();
        LibraryEntry e = Selected;
        // Under the save dialog or a question nothing else is lit or clickable.
        Vector2 mouse = g.Mouse;
        if (Saving || Ending != null) g.Mouse = new Vector2(-1e5f, -1e5f);
        List(g, new Rect2(area.Position, new Vector2(360, area.Size.Y)));
        var middle = new Rect2(area.Position + new Vector2(380, 0), new Vector2(760, area.Size.Y));
        var right = new Rect2(area.Position + new Vector2(1160, 0), new Vector2(area.Size.X - 1160, area.Size.Y));
        if (Picked is { } craft)
        {
            Preview(g, middle, craft.Name, craft.Build.Plan ?? craft.Structure, live: craft.Build.Plan == null);
            Facts(g, right, craft);
        }
        else if (e != null)
        {
            Preview(g, middle, e.Name, e.Plan);
            Facts(g, right, e);
        }
        g.Mouse = mouse;
        if (Saving) SaveDialog(g, area);
        else if (Ending is { } ending) EndQuestion(g, area, ending);
    }

    // ---- The library ---------------------------------------------------------------------------

    void List(Gui g, Rect2 r)
    {
        var list = new Rect2(r.Position, new Vector2(r.Size.X, r.Size.Y - 128 - AlertsRoom));
        var rows = new List<(string caption, LibraryEntry entry, Vessel craft)>();
        void Group(string caption, IEnumerable<LibraryEntry> entries)
        {
            var some = entries.ToList();
            if (some.Count == 0) return;
            rows.Add((caption, null, null));
            foreach (LibraryEntry x in some) rows.Add((null, x, null));
        }
        if (Builds is { Count: > 0 } builds)
        {
            rows.Add(("BUILDING", null, null));
            foreach (Vessel v in builds) rows.Add((null, null, v));
        }
        Group("STARTERS", Library.Starters);
        Group("YOURS", Library.Yours);

        int fits = (int)(list.Size.Y / RowH);
        if (!g.Drawing && g.Wheel != 0 && g.Over(list)) _scroll -= g.Wheel;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows.Count - fits));
        var all = Library.All.ToList();
        Vessel picked = Picked;
        LibraryEntry selected = picked == null ? Selected : null;
        float y = list.Position.Y;
        for (int i = _scroll; i < rows.Count && i < _scroll + fits; i++, y += RowH)
        {
            var (caption, entry, craft) = rows[i];
            if (caption != null)
            {
                g.Caption(caption, new Vector2(list.Position.X, y + 8), list.Size.X);
                continue;
            }
            var row = new Rect2(list.Position.X, y + 2, list.Size.X, RowH - 4);
            if (craft != null)
            {
                bool lit = craft == picked;
                if (g.Button($"bp:build:{craft.Id}", row, "", C.Accent2, lit: lit)) Select(craft);
                g.TextIn(craft.Name.ToUpperInvariant(), new Rect2(row.Position.X + 14, row.Position.Y + 1, row.Size.X - 24, 18), lit ? C.Glass : C.Text, 15);
                g.TextIn($"{Progress(craft)} · {Away(craft):N0} m", new Rect2(row.Position.X + 14, row.Position.Y + 18, row.Size.X - 24, 15), lit ? C.Glass : C.Dim, 12, font: UiTheme.Mono);
                continue;
            }
            int index = all.IndexOf(entry);
            if (g.Button($"bp:entry:{index}", row, "", C.Accent2, lit: entry == selected)) Select(entry);
            Color ink = entry == selected ? C.Glass : C.Text;
            float x = row.Position.X + 14;
            g.TextIn(entry.Name.ToUpperInvariant(), new Rect2(x, row.Position.Y, row.End.X - x - 120, row.Size.Y), ink, 16);
            g.TextIn(SizeText(entry), new Rect2(row.End.X - 128, row.Position.Y, 118, row.Size.Y), entry == selected ? C.Glass : C.Dim, 13, HorizontalAlignment.Right, UiTheme.Mono);
        }
        if (rows.Count > fits) g.TextIn($"{_scroll + 1}-{Math.Min(rows.Count, _scroll + fits)} / {rows.Count}", new Rect2(list.Position.X, list.End.Y - 2, list.Size.X, 18), C.Dim, 12, HorizontalAlignment.Right, UiTheme.Mono);

        // SAVE: what it would keep, and the button, above the alerts' row at the bottom left.
        float top = r.End.Y - 110 - AlertsRoom;
        g.Caption("SAVE", new Vector2(r.Position.X, top), r.Size.X);
        Vessel t = _target;
        g.Text("TARGET", new Vector2(r.Position.X, top + 36), C.Dim, 14);
        g.TextIn(t == null ? "-" : $"{t.Name.ToUpperInvariant()} · {ModeLabel(t.Structure.Mode)}",
            new Rect2(r.Position.X + 80, top + 30, r.Size.X - 80, 26), t == null ? C.Dim : C.Text, 15, HorizontalAlignment.Right, UiTheme.Mono);
        if (g.Button("bp:save", new Rect2(r.Position.X, top + 60, r.Size.X, 48), "SAVE", C.Accent, enabled: t != null, size: 20)) OpenSave();
    }

    /// <summary>How far a half-built craft has come: its blocks, then its cargo.</summary>
    static string Progress(Vessel v) => v.Build is not { } b ? "" : b.Done ? $"LEFT OUT {b.Loading.LeftOut.Total}"
        : b.Whole ? $"CARGO {b.Loading.Total - b.Loading.Left}/{b.Loading.Total}" : $"{b.Blocks - b.Missing(v.Structure).Count}/{b.Blocks}";

    static string SizeText(LibraryEntry e) => $"{e.Size.X:0.#}x{e.Size.Y:0.#}x{e.Size.Z:0.#} m";

    // ---- The turntable ---------------------------------------------------------------------------

    void Preview(Gui g, Rect2 r, string name, Structure plan, bool live = false)
    {
        string mode = ModeLabel(plan.Mode);
        float w = DiegeticUi.Theme.Paint.TextWidth(UiTheme.Label, 15, mode) + 26;
        float x = r.End.X - w;
        var chip = new Rect2(x, r.Position.Y + 6, w, 30);
        g.Fill(chip, C.Accent2);
        g.TextIn(mode, chip, C.Glass, 15, HorizontalAlignment.Center);
        x -= 8;
        g.TextIn(HudLayout.Fit(UiTheme.Display, 28, name.ToUpperInvariant(), x - r.Position.X - 12), new Rect2(r.Position.X, r.Position.Y, x - r.Position.X - 12, 40), C.Accent, 28, HorizontalAlignment.Left, UiTheme.Display);
        var view = new Rect2(r.Position.X, r.Position.Y + 48, r.Size.X, r.Size.Y - 48);
        g.Fill(view, g.Back(new Color(C.Panel, 0.55f)));
        g.Outline(view, new Color(C.Rule, 0.7f), 1.5f);
        if (!g.Drawing) Turn(g, view);
        else if (Picture(plan, view, live) is Texture2D tex) g.Canvas.DrawTextureRect(tex, view, false);
        else g.TextIn("[ ]", view, C.Dim, 40, HorizontalAlignment.Center, UiTheme.Mono);
    }

    /// <summary>Dragging turns it, the wheel brings it nearer.</summary>
    void Turn(Gui g, Rect2 view)
    {
        _preview ??= NewPreview();
        if (_preview == null) return;
        if (g.Pressed && g.Over(view) && g.DragId == null)
        {
            _preview.Dragging = true;
            _dragFrom = g.Mouse;
        }
        if (_preview.Dragging)
        {
            if (!g.Held) _preview.Dragging = false;
            else
            {
                Vector2 d = g.Mouse - _dragFrom;
                _dragFrom = g.Mouse;
                _preview.Yaw -= d.X * 0.012f;
                _preview.Pitch += d.Y * 0.008f;
            }
        }
        if (g.Wheel != 0 && g.Over(view)) _preview.Zoom *= g.Wheel > 0 ? 0.88f : 1.14f;
    }

    BlueprintPreview NewPreview()
    {
        if (!BlueprintPreview.CanRender || _game.Menu == null) return null;
        var p = new BlueprintPreview { Name = "BlueprintPreview" };
        _game.Menu.AddChild(p);
        return p;
    }

    Texture2D Picture(Structure plan, Rect2 view, bool live)
    {
        _preview ??= NewPreview();
        if (_preview == null) return null;
        float scale = _game.Menu.Root.Fit.Scale.X;
        return _preview.Picture(plan, new Vector2I((int)(view.Size.X * scale), (int)(view.Size.Y * scale)), live);
    }

    // ---- Numbers, what it takes, PLACE -----------------------------------------------------------

    /// <summary>Base, Hover or Flight (the old Capital and Vessel modes are both Flight).</summary>
    public static string ModeLabel(LibraryEntry e) => ModeLabel(e.Plan.Mode);

    public static string ModeLabel(CoreMode mode) => mode switch
    {
        CoreMode.Base => "BASE",
        CoreMode.Hover => "HOVER",
        _ => "FLIGHT",
    };

    bool Creative => _game.Mode == GameMode.Creative;

    /// <summary>A whole placement is under way.</summary>
    bool Busy => _game.Builder.Placing is WholePlacement p && !p.Done;

    /// <summary>Its devices the tech tree hasn't opened yet (none in Creative).</summary>
    public List<string> Locked(LibraryEntry e)
    {
        return e.Families.Where(f => !(e.Plan.Catalogue.TryGetType(f.BlockId, out GalHack.Structures.BlockType t) && t.IsArmor) && !_game.Progress.BlockAllowed(f.BlockId))
            .Select(f => f.BlockId).ToList();
    }

    /// <summary>Rows of a label and a value, from the top of the panel down.</summary>
    static float Numbers(Gui g, Rect2 r, string caption, IEnumerable<(string Label, string Value, Color Colour)> rows)
    {
        g.Caption(caption, r.Position, r.Size.X);
        float y = r.Position.Y + 34;
        foreach (var (label, value, colour) in rows)
        {
            g.Text(label, new Vector2(r.Position.X, y + 2), C.Dim, 14);
            float from = DiegeticUi.Theme.Paint.TextWidth(UiTheme.Label, 14, label) + 12; // (the value may use all its label leaves: TURN's is long)
            g.TextIn(value, new Rect2(r.Position.X + from, y - 2, r.Size.X - from, 24), colour, 16, HorizontalAlignment.Right, UiTheme.Mono);
            y += 26;
        }
        return y + 10;
    }

    void Facts(Gui g, Rect2 r, LibraryEntry e)
    {
        var numbers = new List<(string, string, Color)> { ("SIZE", SizeText(e), C.Text), ("BLOCKS", $"{e.Blocks:N0}", C.Text), ("MASS", e.MassT >= 100 ? $"{e.MassT:N0} t" : $"{e.MassT:F2} t", C.Text) };
        if (e.Handling is { } h)
            numbers.AddRange(new[] { ("ACCELERATION", $"{h.Accel(Direction.Forward):F1} m/s²", C.Text), ("TURN", h.TurnText, C.Text), ("TOP SPEED", $"{h.TopSpeed:F0} m/s", C.Text),
                ("LIFT MARGIN", $"{h.LiftMargin:+0;-0} kN", h.CanLiftOff ? C.Good : C.Danger) });
        float y = Numbers(g, r, "NUMBERS", numbers);

        // What it takes: each block item, how many, what you carry, and its lock; and apart from it, for one that comes with its cargo, what that takes.
        Bill cost = e.Cost;
        List<string> locked = Creative ? new List<string>() : Locked(e);
        BillRow Family((string BlockId, int Count) f)
        {
            ItemDef item = _game.Zone.Data.Items.BlockItem(f.BlockId) ?? (_game.Zone.Data.Items.TryGet(f.BlockId, out ItemDef part) ? part : null); // (a force field's component is no block)
            return new BillRow(item, item?.Name ?? e.Plan.Catalogue.Type(f.BlockId).Name, f.Count, item == null ? 0 : _game.Pack[item.Id], Locked: locked.Contains(f.BlockId));
        }
        Bills(g, r, y, e.Families.Select(Family).ToList(), $"{cost.Sum(kv => kv.Value):N0} ITEMS", Stocked(e) ? CargoRows(e, cost) : new(), $"{Cargo.All(e.Cargo).Total:N0} ITEMS");

        // How it comes, if it has cargo to come with, then PLACE.
        if (e.Cargo.Count > 0) Toggle(g, r, Stocked(e), stocked => Comes(e, stocked));
        if (_why != null) g.TextIn(_why, new Rect2(r.Position.X, r.End.Y - 126, r.Size.X, 24), C.Warn, 14, HorizontalAlignment.Right);
        if (g.Button("bp:place", new Rect2(r.Position.X, r.End.Y - 60, r.Size.X, 58), Busy ? "PLACING" : "PLACE", C.Good, enabled: locked.Count == 0 && !Busy, size: 22)) Place(e);
    }

    /// <summary>A half-built craft: how far it has come, what it still takes, and GO ON and END; one that is finished, what was left out of it, till that is cleared.</summary>
    void Facts(Gui g, Rect2 r, Vessel v)
    {
        HalfBuilt b = v.Build;
        var numbers = new List<(string, string, Color)> { ("BLOCKS", $"{b.Blocks - b.Missing(v.Structure).Count:N0}/{b.Blocks:N0}", C.Text) };
        if (b.Loading != null) numbers.Add(("CARGO", $"{b.Loading.Total - b.Loading.Left - b.Loading.LeftOut.Total:N0}/{b.Loading.Total:N0}", C.Text));
        numbers.Add(("DISTANCE", $"{Away(v):N0} m", C.Text));
        float y = Numbers(g, r, b.Done ? "BUILT" : "BUILDING", numbers);
        var (hull, cargo) = Owed(v);
        Bills(g, r, y, hull, $"{hull.Sum(row => row.Count):N0} ITEMS LEFT", cargo, b.Done ? "" : $"{b.Loading?.Left ?? 0:N0} ITEMS LEFT");
        if (b is { Done: false, Loading.Done: false }) Toggle(g, r, b.Stocked, stocked => _game.Builder.ComeEmpty(v, !stocked));
        float end = b.Done ? r.Size.X : 110;
        if (!b.Done && g.Button("bp:goon", new Rect2(r.Position.X, r.End.Y - 60, r.Size.X - end - 6, 58), "GO ON", C.Good, size: 22)) GoOn(v);
        if (g.Button("bp:end", new Rect2(r.End.X - end, r.End.Y - 60, end, 58), b.Done ? "CLEAR" : "END", C.Accent, size: b.Done ? 22 : 18))
        {
            if (b.Done) _game.Builder.End(v);
            else _ending = v.Id;
        }
    }

    /// <summary>END BLUEPRINT? It can't be gone on with after, so it is asked once: END ends it, KEEP leaves it as it was.</summary>
    void EndQuestion(Gui g, Rect2 area, Vessel v)
    {
        g.Fill(area, new Color(C.Glass, 0.6f));
        var box = new Rect2(area.GetCenter() - new Vector2(340, 110), new Vector2(680, 220));
        g.Fill(box, new Color(C.Glass, 0.97f));
        g.Outline(box, C.Warn, 2f);
        g.Fill(new Rect2(box.Position, new Vector2(box.Size.X, 6)), C.Warn);
        var inner = box.Grow(-28);
        g.Text("END BLUEPRINT?", inner.Position + new Vector2(0, 4), C.Warn, 24, UiTheme.Display);
        g.Text("BUILDING", inner.Position + new Vector2(0, 56), C.Dim, 14);
        g.TextIn($"{v.Name.ToUpperInvariant()} · {Progress(v)}", new Rect2(inner.Position.X + 130, inner.Position.Y + 50, inner.Size.X - 130, 26), C.Text, 15, HorizontalAlignment.Right, UiTheme.Mono);
        var buttons = new Rect2(inner.Position.X, inner.End.Y - 52, inner.Size.X, 52);
        if (g.Button("bp:end-yes", new Rect2(buttons.Position, new Vector2(280, 52)), "END", C.Accent, size: 20))
        {
            _ending = 0;
            _game.Builder.End(v);
        }
        if (g.Button("bp:end-no", new Rect2(buttons.End.X - 280, buttons.Position.Y, 280, 52), "KEEP", C.Accent2, size: 20)) _ending = 0;
    }

    void GoOn(Vessel v)
    {
        _game.Builder.GoOn(v);
        _game.Menu.Close();
    }

    /// <summary>What a half-built craft still takes of you: its hull's blocks, then its cargo's materials with what is locked or left out first.</summary>
    public (List<BillRow> Hull, List<BillRow> Cargo) Owed(Vessel v)
    {
        ItemCatalogue items = _game.Zone.Data.Items;
        SharedStorage bag = _game.Pack.Storage;
        Bill hull = v.Build.Owed(items, v);
        var blocks = hull.Select(kv => (Item: items.Item(kv.Key), kv.Value)).Select(b => new BillRow(b.Item, b.Item.Name, b.Value, bag.Count(b.Item.Id), Locked: !Creative && bag.Count(b.Item.Id) < b.Value && !_game.Progress.ItemAllowed(b.Item)))
            .OrderByDescending(row => row.Count).ToList();
        if (v.Build.Loading is not { } loading) return (blocks, new());
        var cargo = loading.LeftOut.Select(kv => new BillRow(items.Item(kv.Key), items.Item(kv.Key).Name, kv.Value, 0, Found: true)).ToList();
        if (v.Build is { Stocked: true, Done: false }) cargo.AddRange(CargoRows(loading.Owed, hull, loading.Credit(_game.Local.Id, bag)));
        return (blocks, cargo);
    }

    void Toggle(Gui g, Rect2 r, bool stocked, Action<bool> comes)
    {
        float half = (r.Size.X - 6) / 2;
        if (g.Tab("bp:stocked", new Rect2(r.Position.X, r.End.Y - 98, half, 30), "STOCKED", stocked, C.Accent2)) comes(true);
        if (g.Tab("bp:empty", new Rect2(r.Position.X + half + 6, r.End.Y - 98, half, 30), BuildTool.EmptyLabel, !stocked, C.Accent2)) comes(false);
    }

    /// <summary>
    /// A line of a bill: a thing, how many, and how many of them the bag has. Short of it, one that can only be <paramref name="Found"/> is left out;
    /// one <paramref name="Locked"/> waits for the unlock, or for a sleeper who has it.
    /// </summary>
    public readonly record struct BillRow(ItemDef Item, string Name, int Count, int Have, bool Found = false, bool Locked = false);

    /// <summary>The hull's bill and the cargo's under it, each as many of its rows as there is room for.</summary>
    void Bills(Gui g, Rect2 r, float y, List<BillRow> hull, string blocks, List<BillRow> cargo, string things)
    {
        const float Head = 34f, RowStep = 23f, Between = 14f;
        float bottom = r.End.Y - 134;
        int hullFit = (int)((bottom - y - Head) / RowStep), cargoFit = hullFit;
        if (cargo.Count > 0 && hull.Count > 0)
        {
            int both = (int)((bottom - y - 2 * Head - Between) / RowStep);
            cargoFit = Math.Min(cargo.Count, Math.Max(both / 2, both - hull.Count));
            hullFit = both - cargoFit;
        }
        void Part(string caption, string sum, List<BillRow> rows, int fit)
        {
            g.Caption(caption, new Vector2(r.Position.X, y), r.Size.X);
            g.TextIn(Creative ? "FREE" : sum, new Rect2(r.Position.X, y - 4, r.Size.X, 22), Creative ? C.Good : C.Dim, 13, HorizontalAlignment.Right, UiTheme.Mono);
            y += Head;
            for (int i = 0; i < rows.Count; i++, y += RowStep)
            {
                if (i == fit - 1 && rows.Count > fit)
                {
                    g.Text($"+{rows.Count - i} MORE", new Vector2(r.Position.X + 30, y + 2), C.Dim, 13);
                    y += RowStep;
                    return;
                }
                BillRow row = rows[i];
                if (row.Item != null && ItemIcons.Shared.Get(row.Item) is Texture2D icon) g.Image(icon, new Rect2(r.Position.X, y + 1, 20, 20), Colors.White);
                if (row.Item != null) g.SetTip(new Rect2(r.Position.X, y, r.Size.X, 22), () => Tooltips.For(_game, row.Item, row.Count));
                bool shortOf = !Creative && row.Have < row.Count, never = row.Locked || shortOf && row.Found;
                g.TextIn(row.Name.ToUpperInvariant(), new Rect2(r.Position.X + 28, y, r.Size.X - 150, 22), never ? C.Danger : C.Text, 13);
                g.TextIn(row.Locked ? "LOCKED" : Creative && !row.Found ? $"{row.Count}" : row.Found && row.Have < row.Count ? $"LEFT OUT {row.Count - row.Have}" : $"{Math.Min(row.Have, row.Count)}/{row.Count}",
                    new Rect2(r.End.X - 120, y, 120, 22), never ? C.Danger : shortOf ? C.Warn : C.Text, 13, HorizontalAlignment.Right, UiTheme.Mono);
            }
        }
        if (hull.Count > 0) Part(cargo.Count > 0 ? "HULL" : "COST", blocks, hull, hullFit);
        if (cargo.Count == 0) return;
        if (hull.Count > 0) y += Between;
        Part("CARGO", things, cargo, cargoFit);
    }

    /// <summary>The next one comes with its cargo aboard: the mode's last choice.</summary>
    public bool Stocked(LibraryEntry e) => e.Cargo.Count > 0 && (Creative ? _game.Settings.Stocked : _game.Settings.StockedSurvival);

    /// <summary>With its cargo aboard or empty, kept for the next one in this mode; and for this one's ghost, if it is in hand to be set down.</summary>
    void Comes(LibraryEntry e, bool stocked)
    {
        if (_game.Builder is { Projecting: true } tool && tool.Plan == e.Plan) tool.ComeEmpty(null, !stocked);
        ref bool last = ref Creative ? ref _game.Settings.Stocked : ref _game.Settings.StockedSurvival;
        if (last == stocked) return;
        last = stocked;
        _game.SaveSettings();
    }

    /// <summary>What a blueprint's cargo takes and how much of it the bag has once the hull is paid for, what would be left out or is locked first; in Creative, what it is.</summary>
    public List<BillRow> CargoRows(LibraryEntry e, Bill hull) => CargoRows(Cargo.All(e.Cargo), hull);

    /// <param name="credit">What its runs before left over in the bag (<see cref="CargoLoading.Credit"/>), or null.</param>
    List<BillRow> CargoRows(Bill all, Bill hull, Bill credit = null)
    {
        ItemCatalogue items = _game.Zone.Data.Items;
        BillRow Of(string id, int count, int have, bool found)
        {
            ItemDef item = items.Item(id);
            bool locked = found && have < count && _game.Builder.OthersMake(item);
            return new BillRow(item, item.Name, count, have, found && !locked, locked);
        }
        if (Creative) return all.Select(kv => Of(kv.Key, kv.Value, kv.Value, false)).OrderByDescending(row => row.Count).ToList();
        Bill bag = _game.Pack.Storage.Contents.Minus(hull);
        var (materials, found) = Cargo.Price(items, all, _game.Progress.ItemAllowed, credit);
        Bill rest = bag.Minus(materials);
        return found.Select(kv => Of(kv.Key, kv.Value, Math.Min(kv.Value, rest[kv.Key]), true)).OrderBy(row => row.Have >= row.Count)
            .Concat(materials.Select(kv => Of(kv.Key, kv.Value, bag[kv.Key], false)).OrderByDescending(row => row.Count)).ToList();
    }

    /// <summary>Creative: the whole of it, set down over the next few ticks (the menu closes once it stands). Survival: the projector, block by block from your bag.</summary>
    public void Place(LibraryEntry e)
    {
        _why = null;
        if (Creative)
        {
            if (Busy) return;
            WholePlacement job = _game.Builder.PlaceWhole(e.Plan, Stocked(e) ? e.Cargo : null);
            job.Finished += j =>
            {
                if (j.Vessel != null) _game.Menu.Close();
                else _why = j.Why;
            };
            return;
        }
        if (Locked(e).Count > 0) return;
        _game.Builder.Project(e.Plan, e.Cargo, Stocked(e), e.Source == BlueprintSource.Starter ? e.File : null, e.Text);
        _game.Menu.Close();
    }

    // ---- SAVE --------------------------------------------------------------------------------------

    void OpenSave()
    {
        if (_target == null) return;
        Saving = true;
        _saveProblem = null;
        ItemViews.Get(NameBox).Text = _target.Name;
        ItemViews.Focused = NameBox;
    }

    public void CloseSave()
    {
        Saving = false;
        if (ItemViews.Focused == NameBox) ItemViews.Focused = null;
    }

    /// <summary>The menu shut: no dialog, no question, and the structure it would save let go (found afresh when next shown).</summary>
    public void Shut()
    {
        CloseSave();
        _ending = 0;
        _target = null;
    }

    /// <summary>The menu opened: the build in hand is the one picked, for its toggle is the way to finish one that waits for its cargo.</summary>
    public void Opened()
    {
        if (_game.Builder?.Underway is { } building) Select(building);
    }

    /// <summary>Saves the target under the name typed. True if it was saved.</summary>
    public bool ConfirmSave()
    {
        if (_target == null) { _saveProblem = "NO STRUCTURE"; return false; }
        LibraryEntry saved = Library.Save(_target.Structure, ItemViews.Get(NameBox).Text, out string why);
        if (saved == null)
        {
            _saveProblem = why;
            return false;
        }
        CloseSave();
        Select(saved);
        _game.Notices.Post(NoticeKind.Saved, "SAVED", saved.Name);
        return true;
    }

    void SaveDialog(Gui g, Rect2 area)
    {
        g.Fill(area, new Color(C.Glass, 0.6f));
        var box = new Rect2(area.GetCenter() - new Vector2(340, 150), new Vector2(680, 300));
        g.Fill(box, new Color(C.Glass, 0.97f));
        g.Outline(box, C.Accent, 2f);
        g.Fill(new Rect2(box.Position, new Vector2(box.Size.X, 6)), C.Accent);
        var inner = box.Grow(-28);
        g.Text("SAVE AS BLUEPRINT", inner.Position + new Vector2(0, 4), C.Accent, 24, UiTheme.Display);
        Vessel t = _target;
        if (t != null)
        {
            g.Text("STRUCTURE", inner.Position + new Vector2(0, 56), C.Dim, 14);
            g.TextIn($"{t.Name.ToUpperInvariant()} · {ModeLabel(t.Structure.Mode)} · {t.Structure.BlockCount:N0} BLOCKS",
                new Rect2(inner.Position.X + 130, inner.Position.Y + 50, inner.Size.X - 130, 26), C.Text, 15, HorizontalAlignment.Right, UiTheme.Mono);
        }
        g.Text("NAME", inner.Position + new Vector2(0, 104), C.Dim, 14);
        var field = new Rect2(inner.Position.X + 130, inner.Position.Y + 96, inner.Size.X - 130, 36);
        if (g.TextBox("bp:name", field, ItemViews.Get(NameBox).Text, "", ItemViews.Focused == NameBox)) ItemViews.Focused = NameBox;
        if (_saveProblem != null) g.TextIn(_saveProblem, new Rect2(field.Position.X, field.End.Y + 6, field.Size.X, 22), C.Warn, 14, HorizontalAlignment.Right);
        var buttons = new Rect2(inner.Position.X, inner.End.Y - 52, inner.Size.X, 52);
        if (g.Button("bp:save-confirm", new Rect2(buttons.Position, new Vector2(280, 52)), "SAVE", C.Good, size: 20)) ConfirmSave();
        if (g.Button("bp:save-cancel", new Rect2(buttons.End.X - 280, buttons.Position.Y, 280, 52), "CANCEL", C.Accent2, size: 20)) CloseSave();
    }
}
