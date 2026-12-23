using System;
using System.Collections.Generic;
using DiegeticUi.Theme;
using Godot;
using Coverage = GalHack.Structures.Coverage;
using Dir = GalHack.Structures.Dir;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>
/// One tile: what it picks, its label, its icon's model and how much of each face (by <see cref="Dir"/>) seals (null: it is no block, or says
/// nothing of sealing); whether it is picked beside the table's own pick (a window's frame beside its shape); and what draws its icon where that is no
/// model (a paint).
/// </summary>
public sealed record Tile(string Id, string Label, IconModel Icon, IReadOnlyList<Coverage> Seal, bool Also = false, Action<Gui, Rect2> Draw = null);

/// <summary>A page of tiles: one family (a shape family, a door's sizes).</summary>
public sealed record TilePage(string Name, IReadOnlyList<Tile> Tiles);

/// <summary>
/// The tile table: what the block in hand can be, as tiles of icons and labels, one page per family (armour's
/// shape families, a door's sizes and styles). The shape key opens and shuts it, the page key turns the page,
/// a click on a tile picks it and shuts the table. Each table opens again on the page it was last on.
/// </summary>
public partial class TileTable : MenuPanel
{
    static Palette C => UiTheme.Colors;
    public override Vector2 DesignSize => new(Gui.Width, Gui.Height);

    /// <summary>A tile's side and the gap between tiles; the page tabs' row and where the tiles start (design units).</summary>
    /// <summary>How big a tile's icon is drawn, above its label's two lines.</summary>
    public const float Icon = 96;

    /// <summary>A tile's label whole: on one line or two, and a size smaller if it must be.</summary>
    public static (string[] Lines, int Size) Label(string label)
    {
        string text = label.ToUpperInvariant();
        foreach (int size in new[] { 13, 11 })
            if (HudLayout.Wrap(UiTheme.Label, size, text, Side - 12, 2) is string[] lines) return (lines, size);
        return (new[] { HudLayout.Fit(UiTheme.Label, 11, text, Side - 12) }, 11);
    }

    public const float Side = 148, Gap = 10, TabsY = 16, TabH = 44, TilesY = 92, TabFont = 15;

    /// <summary>A seal pictogram's square and where each face sits in its net (column, row): top over the front (-z), the flanks either side, the back beyond, the bottom under.</summary>
    const float Net = 10;
    static readonly (Dir Face, int Col, int Row)[] NetAt =
        { (Dir.PosY, 1, 0), (Dir.NegX, 0, 1), (Dir.NegZ, 1, 1), (Dir.PosX, 2, 1), (Dir.PosZ, 3, 1), (Dir.NegY, 1, 2) };

    /// <summary>The seal pictogram: the block's six faces unfolded, each filled where it seals, half where some of it does, an outline where it doesn't.</summary>
    static void SealPictogram(Gui g, Vector2 at, IReadOnlyList<Coverage> seal, Color ink)
    {
        foreach (var (face, col, row) in NetAt)
        {
            var box = new Rect2(at + new Vector2(col, row) * Net, new Vector2(Net - 2, Net - 2));
            Coverage c = seal[(int)face];
            if (c == Coverage.Full) g.Fill(box, ink);
            else if (c == Coverage.Partial) g.Fill(new Rect2(box.Position + new Vector2(0, box.Size.Y / 2f), new Vector2(box.Size.X, box.Size.Y / 2f)), ink);
            g.Outline(box, ink, 1f);
        }
    }

    IReadOnlyList<TilePage> _pages = Array.Empty<TilePage>();
    string _table, _picked;
    /// <summary>How many times a table has been shown: the same one shown again may have other tiles lit.</summary>
    int _shown;
    Action<string> _pick;
    readonly Dictionary<string, int> _lastPage = new();

    public int Page { get; private set; }
    public IReadOnlyList<TilePage> Pages => _pages;
    public string Picked => _picked;

    /// <summary>Shows a table's pages on the page it was last on (at first, the one holding the tile picked now).</summary>
    public void Show(string table, IReadOnlyList<TilePage> pages, string picked, Action<string> pick)
    {
        _table = table;
        _pages = pages;
        _picked = picked;
        _pick = pick;
        _shown++;
        int holding = 0;
        for (int i = 0; i < pages.Count; i++)
            foreach (Tile t in pages[i].Tiles)
                if (t.Id == picked) holding = i;
        Page = _lastPage.TryGetValue(table, out int last) && last < pages.Count ? last : holding;
        Visible = true;
    }

    /// <summary>The page key: the next page (round to the first).</summary>
    public void TurnPage(int by = 1)
    {
        if (_pages.Count == 0) return;
        Page = ((Page + by) % _pages.Count + _pages.Count) % _pages.Count;
        _lastPage[_table] = Page;
    }

    protected override string Signature() => $"{Page}|{_picked}|{_table}|{_shown}";

    static float TabWidth(string name) => Paint.TextWidth(UiTheme.Label, (int)TabFont, name) + 24;

    protected override void Build(Gui g, Rect2 area)
    {
        if (_pages.Count == 0) return;
        g.Backing = MenuRoot.Backing;
        g.Fill(area, new Color(C.Glass, MenuRoot.Glass));
        g.Fill(new Rect2(area.Position, new Vector2(area.Size.X, 74)), C.Accent);
        // The pages' tabs across the header, squeezed to fit short of the notices' corner (HudLayout.MenuNotices).
        float room = HudLayout.MenuNotices.Position.X - 36, total = 0;
        foreach (TilePage p in _pages) total += TabWidth(p.Name.ToUpperInvariant()) + 8;
        float squeeze = MathF.Min(1f, room / total), x = area.Position.X + 24;
        for (int i = 0; i < _pages.Count; i++)
        {
            string name = _pages[i].Name.ToUpperInvariant();
            float w = (TabWidth(name) + 8) * squeeze - 8;
            if (g.Button($"page:{i}", new Rect2(x, area.Position.Y + TabsY, w, TabH), HudLayout.Fit(UiTheme.Label, (int)TabFont, name, w - 8), C.Accent2, lit: Page == i, size: (int)TabFont))
            {
                g.Sound = "tab";
                Page = i;
                _lastPage[_table] = i;
            }
            x += w + 8;
        }
        // The page's tiles, row by row.
        IReadOnlyList<Tile> tiles = _pages[Page].Tiles;
        int cols = Math.Max(1, (int)((area.Size.X - 48 + Gap) / (Side + Gap)));
        float left = area.Position.X + (area.Size.X - (cols * (Side + Gap) - Gap)) / 2f;
        for (int i = 0; i < tiles.Count; i++)
        {
            Tile t = tiles[i];
            var r = new Rect2(left + i % cols * (Side + Gap), area.Position.Y + TilesY + i / cols * (Side + Gap), Side, Side);
            bool lit = t.Id == _picked || t.Also;
            if (g.Button($"tile:{t.Id}", r, "", C.Accent2, lit: lit))
            {
                _picked = t.Id;
                _lastPage[_table] = Page;
                Visible = false;
                _pick?.Invoke(t.Id); // (it may show the table again, for the next pick)
            }
            var icon = new Rect2(r.Position + new Vector2((Side - Icon) / 2f, 4), new Vector2(Icon, Icon));
            if (t.Draw != null) t.Draw(g, icon);
            else g.Image(ItemIcons.Shared.GetModel(t.Icon), icon, Colors.White);
            if (t.Seal != null) SealPictogram(g, r.Position + new Vector2(Side - 4 * Net - 6, 6), t.Seal, lit ? C.Glass : C.Text);
            var (lines, size) = Label(t.Label);
            for (int k = 0; k < lines.Length; k++)
                g.TextIn(lines[k], new Rect2(r.Position + new Vector2(6, Side - 24 - (lines.Length - 1 - k) * 18), new Vector2(Side - 12, 20)),
                    lit ? C.Glass : C.Text, size, HorizontalAlignment.Center);
        }
    }
}
