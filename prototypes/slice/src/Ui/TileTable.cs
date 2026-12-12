using System;
using System.Collections.Generic;
using DiegeticUi.Theme;
using Godot;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>One tile: what it picks, its label and its icon's key (see <see cref="ItemIcons.GetModel"/>).</summary>
public sealed record Tile(string Id, string Label, string Icon);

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
    public const float Side = 148, Gap = 10, TabsY = 16, TabH = 44, TilesY = 92, TabFont = 15;

    IReadOnlyList<TilePage> _pages = Array.Empty<TilePage>();
    string _table, _picked;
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

    protected override string Signature() => $"{Page}|{_picked}|{_table}|{ItemIcons.Shared?.Count}";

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
            bool lit = t.Id == _picked;
            if (g.Button($"tile:{t.Id}", r, "", C.Accent2, lit: lit))
            {
                _picked = t.Id;
                _lastPage[_table] = Page;
                _pick?.Invoke(t.Id);
                Visible = false;
            }
            g.Image(ItemIcons.Shared?.GetModel(t.Icon), new Rect2(r.Position + new Vector2((Side - 104) / 2f, 6), new Vector2(104, 104)), Colors.White);
            g.TextIn(HudLayout.Fit(UiTheme.Label, 13, t.Label.ToUpperInvariant(), Side - 12), new Rect2(r.Position + new Vector2(6, Side - 26), new Vector2(Side - 12, 20)),
                lit ? C.Glass : C.Text, 13, HorizontalAlignment.Center);
        }
    }
}
