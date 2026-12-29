using System;
using System.Collections.Generic;
using System.Linq;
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
/// the hull's and the cargo's. On the blueprint you are building the toggle is that build's: EMPTY while it waits for its cargo finishes it.
/// </summary>
public sealed class BlueprintsSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    BlueprintLibrary _library;
    BlueprintPreview _preview;
    string _selected;
    int _scroll;
    string _why;
    Vector2 _dragFrom;

    /// <summary>Why the last PLACE set nothing down, or null.</summary>
    public string Why => _why;

    /// <summary>The save dialog is up.</summary>
    public bool Saving { get; private set; }
    string _saveProblem;

    public const string NameBox = "blueprint-name";
    const float RowH = 38f;
    /// <summary>The bottom of the library's column, left clear for the alerts' row (the toolbar's line at the far left).</summary>
    const float AlertsRoom = 140f;

    public BlueprintsSection(Game.Game game) => _game = game;
    public Vector2 PreferredSize => new(1560, 790);

    /// <summary>
    /// The library, read when first wanted and again when the zone's gravity changes, since its numbers are on that
    /// gravity (tests point its saved folder elsewhere, and keep it).
    /// </summary>
    public BlueprintLibrary Library
    {
        get
        {
            float g = _game.Zone.Physics.Zone.Strength;
            if (_library == null || _library.Gravity != g) _library = new BlueprintLibrary(_game.Zone.Data, g, _library?.Folder);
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
        _selected = e?.File;
        _why = null;
    }

    /// <summary>What the tab shows changes with these.</summary>
    public string Signature => $"{_selected}|{Saving}|{_why}|{_saveProblem}|{_library?.Version}|{_library?.Gravity}|{Busy}|{Creative}|{_game.Settings.Stocked}|{_game.Settings.StockedSurvival}|{_game.Builder.Loading?.Left}|{_game.Builder.Stocked}|{(_preview?.Dragging == true ? Time.GetTicksMsec() / 33 : 0)}";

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
        // Under the save dialog nothing else is lit or clickable.
        Vector2 mouse = g.Mouse;
        if (Saving) g.Mouse = new Vector2(-1e5f, -1e5f);
        List(g, new Rect2(area.Position, new Vector2(360, area.Size.Y)));
        if (e != null)
        {
            Preview(g, new Rect2(area.Position + new Vector2(380, 0), new Vector2(760, area.Size.Y)), e);
            Facts(g, new Rect2(area.Position + new Vector2(1160, 0), new Vector2(area.Size.X - 1160, area.Size.Y)), e);
        }
        g.Mouse = mouse;
        if (Saving) SaveDialog(g, area);
    }

    // ---- The library ---------------------------------------------------------------------------

    void List(Gui g, Rect2 r)
    {
        var list = new Rect2(r.Position, new Vector2(r.Size.X, r.Size.Y - 128 - AlertsRoom));
        var rows = new List<(string caption, LibraryEntry entry)>();
        void Group(string caption, IEnumerable<LibraryEntry> entries)
        {
            var some = entries.ToList();
            if (some.Count == 0) return;
            rows.Add((caption, null));
            foreach (LibraryEntry x in some) rows.Add((null, x));
        }
        Group("STARTERS", Library.Starters);
        Group("YOURS", Library.Yours);

        int fits = (int)(list.Size.Y / RowH);
        if (!g.Drawing && g.Wheel != 0 && g.Over(list)) _scroll -= g.Wheel;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows.Count - fits));
        var all = Library.All.ToList();
        LibraryEntry selected = Selected;
        float y = list.Position.Y;
        for (int i = _scroll; i < rows.Count && i < _scroll + fits; i++, y += RowH)
        {
            var (caption, entry) = rows[i];
            if (caption != null)
            {
                g.Caption(caption, new Vector2(list.Position.X, y + 8), list.Size.X);
                continue;
            }
            var row = new Rect2(list.Position.X, y + 2, list.Size.X, RowH - 4);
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

    static string SizeText(LibraryEntry e) => $"{e.Size.X:0.#}x{e.Size.Y:0.#}x{e.Size.Z:0.#} m";

    // ---- The turntable ---------------------------------------------------------------------------

    void Preview(Gui g, Rect2 r, LibraryEntry e)
    {
        string mode = ModeLabel(e);
        float w = DiegeticUi.Theme.Paint.TextWidth(UiTheme.Label, 15, mode) + 26;
        float x = r.End.X - w;
        var chip = new Rect2(x, r.Position.Y + 6, w, 30);
        g.Fill(chip, C.Accent2);
        g.TextIn(mode, chip, C.Glass, 15, HorizontalAlignment.Center);
        x -= 8;
        g.TextIn(HudLayout.Fit(UiTheme.Display, 28, e.Name.ToUpperInvariant(), x - r.Position.X - 12), new Rect2(r.Position.X, r.Position.Y, x - r.Position.X - 12, 40), C.Accent, 28, HorizontalAlignment.Left, UiTheme.Display);
        var view = new Rect2(r.Position.X, r.Position.Y + 48, r.Size.X, r.Size.Y - 48);
        g.Fill(view, g.Back(new Color(C.Panel, 0.55f)));
        g.Outline(view, new Color(C.Rule, 0.7f), 1.5f);
        if (!g.Drawing) Turn(g, view);
        else if (Picture(e, view) is Texture2D tex) g.Canvas.DrawTextureRect(tex, view, false);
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

    Texture2D Picture(LibraryEntry e, Rect2 view)
    {
        _preview ??= NewPreview();
        if (_preview == null) return null;
        float scale = _game.Menu.Root.Fit.Scale.X;
        return _preview.Picture(e.Plan, new Vector2I((int)(view.Size.X * scale), (int)(view.Size.Y * scale)));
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

    void Facts(Gui g, Rect2 r, LibraryEntry e)
    {
        g.Caption("NUMBERS", r.Position, r.Size.X);
        float y = r.Position.Y + 34;
        void Row(string label, string value, Color colour)
        {
            g.Text(label, new Vector2(r.Position.X, y + 2), C.Dim, 14);
            float from = DiegeticUi.Theme.Paint.TextWidth(UiTheme.Label, 14, label) + 12; // (the value may use all its label leaves: TURN's is long)
            g.TextIn(value, new Rect2(r.Position.X + from, y - 2, r.Size.X - from, 24), colour, 16, HorizontalAlignment.Right, UiTheme.Mono);
            y += 26;
        }
        Row("SIZE", SizeText(e), C.Text);
        Row("BLOCKS", $"{e.Blocks:N0}", C.Text);
        Row("MASS", e.MassT >= 100 ? $"{e.MassT:N0} t" : $"{e.MassT:F2} t", C.Text);
        HandlingStats h = e.Handling;
        if (h != null)
        {
            Row("ACCELERATION", $"{h.Accel(Direction.Forward):F1} m/s²", C.Text);
            Row("TURN", h.TurnText, C.Text);
            Row("TOP SPEED", $"{h.TopSpeed:F0} m/s", C.Text);
            Row("LIFT MARGIN", $"{h.LiftMargin:+0;-0} kN", h.CanLiftOff ? C.Good : C.Danger);
        }

        // What it takes: each block item, how many, what you carry, and its lock; and apart from it, for one that comes with its cargo, what that takes.
        y += 10;
        Bill cost = BlueprintLibrary.Cost(_game.Zone.Data.Items, e.Plan);
        List<CargoRow> cargo = Stocked(e) ? CargoRows(e, cost) : new();
        const float Head = 34f, RowStep = 23f, Between = 14f;
        float bottom = r.End.Y - 134;
        int rowsFit = (int)((bottom - y - Head) / RowStep), cargoFit = 0;
        if (cargo.Count > 0)
        {
            int both = (int)((bottom - y - 2 * Head - Between) / RowStep);
            cargoFit = Math.Min(cargo.Count, Math.Max(both / 2, both - e.Families.Count));
            rowsFit = both - cargoFit;
        }
        void Caption(string caption, string sum)
        {
            g.Caption(caption, new Vector2(r.Position.X, y), r.Size.X);
            g.TextIn(Creative ? "FREE" : sum, new Rect2(r.Position.X, y - 4, r.Size.X, 22), Creative ? C.Good : C.Dim, 13, HorizontalAlignment.Right, UiTheme.Mono);
            y += Head;
        }
        void More(int rest)
        {
            g.Text($"+{rest} MORE", new Vector2(r.Position.X + 30, y + 2), C.Dim, 13);
            y += RowStep;
        }
        Caption(cargo.Count > 0 ? "HULL" : "COST", $"{cost.Sum(kv => kv.Value):N0} BLOCKS");
        List<string> locked = Creative ? new List<string>() : Locked(e);
        int shown = 0;
        foreach (var (blockId, count) in e.Families)
        {
            if (shown == rowsFit - 1 && e.Families.Count > rowsFit)
            {
                More(e.Families.Count - shown);
                break;
            }
            ItemDef item = _game.Zone.Data.Items.BlockItem(blockId) ?? (_game.Zone.Data.Items.TryGet(blockId, out ItemDef part) ? part : null); // (a force field's component is no block)
            string name = item?.Name ?? e.Plan.Catalogue.Type(blockId).Name;
            bool isLocked = locked.Contains(blockId);
            if (item != null && ItemIcons.Shared.Get(item) is Texture2D icon) g.Image(icon, new Rect2(r.Position.X, y + 1, 20, 20), Colors.White);
            if (item != null) g.SetTip(new Rect2(r.Position.X, y, r.Size.X, 22), () => Tooltips.For(_game, item, count));
            g.TextIn(name.ToUpperInvariant(), new Rect2(r.Position.X + 28, y, r.Size.X - 150, 22), isLocked ? C.Danger : C.Text, 13);
            int have = item == null ? 0 : _game.Pack[item.Id];
            string amount = Creative ? $"{count}" : $"{Math.Min(have, count)}/{count}";
            g.TextIn(isLocked ? "LOCKED" : amount, new Rect2(r.End.X - 120, y, 120, 22), isLocked ? C.Danger : Creative || have >= count ? C.Text : C.Warn, 13, HorizontalAlignment.Right, UiTheme.Mono);
            y += 23;
            shown++;
        }

        if (cargo.Count > 0)
        {
            y += Between;
            Caption("CARGO", $"{Cargo.All(e.Cargo).Total:N0} ITEMS");
            for (int i = 0; i < cargoFit; i++)
            {
                if (i == cargoFit - 1 && cargo.Count > cargoFit)
                {
                    More(cargo.Count - i);
                    break;
                }
                CargoRow row = cargo[i];
                if (ItemIcons.Shared.Get(row.Item) is Texture2D icon) g.Image(icon, new Rect2(r.Position.X, y + 1, 20, 20), Colors.White);
                g.SetTip(new Rect2(r.Position.X, y, r.Size.X, 22), () => Tooltips.For(_game, row.Item, row.Count));
                bool shortOf = !Creative && row.Have < row.Count;
                g.TextIn(row.Item.Name.ToUpperInvariant(), new Rect2(r.Position.X + 28, y, r.Size.X - 150, 22), shortOf && row.Found ? C.Danger : C.Text, 13);
                g.TextIn(Creative ? $"{row.Count}" : shortOf && row.Found ? $"LEFT OUT {row.Count - row.Have}" : $"{Math.Min(row.Have, row.Count)}/{row.Count}",
                    new Rect2(r.End.X - 120, y, 120, 22), !shortOf ? C.Text : row.Found ? C.Danger : C.Warn, 13, HorizontalAlignment.Right, UiTheme.Mono);
                y += RowStep;
            }
        }

        // How it comes, if it has cargo to come with, then PLACE.
        if (e.Cargo.Count > 0)
        {
            float half = (r.Size.X - 6) / 2;
            bool stocked = Stocked(e);
            if (g.Tab("bp:stocked", new Rect2(r.Position.X, r.End.Y - 98, half, 30), "STOCKED", stocked, C.Accent2)) Comes(e, true);
            if (g.Tab("bp:empty", new Rect2(r.Position.X + half + 6, r.End.Y - 98, half, 30), BuildTool.EmptyLabel, !stocked, C.Accent2)) Comes(e, false);
        }
        if (_why != null) g.TextIn(_why, new Rect2(r.Position.X, r.End.Y - 126, r.Size.X, 24), C.Warn, 14, HorizontalAlignment.Right);
        if (g.Button("bp:place", new Rect2(r.Position.X, r.End.Y - 60, r.Size.X, 58), Busy ? "PLACING" : "PLACE", C.Good, enabled: locked.Count == 0 && !Busy, size: 22)) Place(e);
    }

    /// <summary>It is the blueprint in hand or being built now, with cargo of its own it can come with.</summary>
    bool Building(LibraryEntry e) => _game.Builder is { Projecting: true, Loading: not null } tool && tool.File == e.File;

    /// <summary>It comes with its cargo aboard: the build's own choice for the one being built, else the mode's last.</summary>
    public bool Stocked(LibraryEntry e) =>
        e.Cargo.Count > 0 && (Building(e) ? _game.Builder.Stocked : Creative ? _game.Settings.Stocked : _game.Settings.StockedSurvival);

    /// <summary>With its cargo aboard or empty, kept for the next one in this mode; and for the one being built, from now on.</summary>
    void Comes(LibraryEntry e, bool stocked)
    {
        if (Building(e)) _game.Builder.ComeEmpty(!stocked);
        ref bool last = ref Creative ? ref _game.Settings.Stocked : ref _game.Settings.StockedSurvival;
        if (last == stocked) return;
        last = stocked;
        _game.SaveSettings();
    }

    /// <summary>A line of the cargo's bill: a material it is made of, or a thing that can only be <paramref name="Found"/>, in the bag or left out.</summary>
    public readonly record struct CargoRow(ItemDef Item, int Count, int Have, bool Found);

    /// <summary>What a blueprint's cargo takes and how much of it the bag has once the hull is paid for, what would be left out first; in Creative, what it is.</summary>
    public List<CargoRow> CargoRows(LibraryEntry e, Bill hull)
    {
        ItemCatalogue items = _game.Zone.Data.Items;
        Bill all = Cargo.All(e.Cargo);
        if (Creative) return all.Select(kv => new CargoRow(items.Item(kv.Key), kv.Value, kv.Value, false)).OrderByDescending(row => row.Count).ToList();
        Bill bag = _game.Pack.Storage.Contents.Minus(hull);
        var (materials, found) = Cargo.Price(items, all, _game.Progress.ItemAllowed);
        Bill rest = bag.Minus(materials);
        return found.Select(kv => new CargoRow(items.Item(kv.Key), kv.Value, Math.Min(kv.Value, rest[kv.Key]), true)).OrderBy(row => row.Have >= row.Count)
            .Concat(materials.Select(kv => new CargoRow(items.Item(kv.Key), kv.Value, bag[kv.Key], false)).OrderByDescending(row => row.Count)).ToList();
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
        _game.Builder.Project(e.Plan, e.Cargo, e.File, Stocked(e));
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

    /// <summary>The menu shut: no dialog, and the structure it would save let go (found afresh when next shown).</summary>
    public void Shut()
    {
        CloseSave();
        _target = null;
        if (_game.Builder?.Loading != null) _selected = _game.Builder.File; // (its toggle is the way to finish a build that waits for its cargo: it is there when the tab is next opened)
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
            g.TextIn($"{t.Name.ToUpperInvariant()} · {ModeLabel(t.Structure.Mode)} · {t.Structure.Count:N0} BLOCKS",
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
