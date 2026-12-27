using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Theme;
using Godot;
using Slice.Items;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>
/// A tab's nodes linked to their parents and children; on Structures, laid out in lanes, one per
/// device family. In a lane a node's next tier (else its child with the longest line) shares its row
/// one column right, so tiers read left to right; its other children start lower rows one column
/// right of it, on the first row with room and an empty column either side, so a wire only runs
/// down the gap beside its parent and no tile looks chained to a neighbour it isn't. A node whose
/// parent is in another lane heads its own line; loose ones take the first free spots below the lane's first line.
/// </summary>
public sealed class TechLayout
{
    public sealed class Cell
    {
        public TechNode Node;
        public Cell Parent;
        public readonly List<Cell> Kids = new();
        /// <summary>Structures: its lane, and its column and row within the lane.</summary>
        public string Lane;
        public int Col, Row;
    }

    /// <summary>
    /// The Structures lanes, top to bottom, and the nodes heading each (an id, or a family of tiers
    /// by its prefix): a node is in the lane of the nearest head up its line, so a new device lands
    /// with its parent's family; the hull (the core, the base block and its plating) has the rest.
    /// </summary>
    public static readonly (string Name, string[] Heads)[] StructureLanes =
    {
        ("HULL", Array.Empty<string>()),
        ("INTERIOR", new[] { "command-chair", "door", "light", "ladder", "shelf", "chest", "cabinet", "counter", "sink", "bin", "hob" }),
        ("POWER", new[] { "generator" }),
        ("STORAGE", new[] { "container" }),
        ("PRODUCTION", new[] { "portable-fabricator", "fabricator" }),
        ("HOVER", new[] { "hover" }),
        ("FLIGHT", new[] { "thruster" }),
        ("WARP", new[] { "warp-drive" }),
    };

    /// <summary>
    /// How the Structures lanes stand on the page, in the lanes' own order: shelves from the top down, each of one or two stacks
    /// side by side, so a lane of few tiers fills the room beside a tall one. A lane named on none stands on a shelf of its own.
    /// </summary>
    static readonly string[][][] StructureShelves =
    {
        new[] { new[] { "HULL" }, new[] { "INTERIOR" } },
        new[] { new[] { "POWER" }, new[] { "STORAGE", "PRODUCTION", "HOVER" } },
        new[] { new[] { "FLIGHT" }, new[] { "WARP" } },
    };

    /// <summary>The lanes this page has, by shelf and stack.</summary>
    public List<List<List<(string Name, List<Cell> Cells, int Rows)>>> Shelves()
    {
        var shelves = StructureShelves.Select(shelf => shelf.Select(stack => Lanes.Where(l => stack.Contains(l.Name)).ToList()).Where(stack => stack.Count > 0).ToList())
            .Where(shelf => shelf.Count > 0).ToList();
        foreach (var lane in Lanes.Where(l => !StructureShelves.Any(shelf => shelf.Any(stack => stack.Contains(l.Name))))) shelves.Add(new() { new() { lane } });
        return shelves;
    }

    public readonly List<Cell> Cells = new();
    public readonly Dictionary<string, Cell> ById = new();
    /// <summary>Structures: the lanes in order, each with its cells and rows.</summary>
    public readonly List<(string Name, List<Cell> Cells, int Rows)> Lanes = new();

    public TechLayout(IEnumerable<TechNode> nodes, bool lanes = false)
    {
        foreach (TechNode n in nodes)
        {
            var c = new Cell { Node = n };
            Cells.Add(c);
            ById[n.Id] = c;
        }
        foreach (Cell c in Cells)
        {
            string parent = c.Node.Unlock.Parent;
            if (parent == null || !ById.TryGetValue(parent, out Cell pc) || pc == c) continue;
            bool loop = false;
            for (Cell x = pc; x != null; x = x.Parent) if (x == c) loop = true;
            if (loop) continue;
            c.Parent = pc;
            pc.Kids.Add(c);
        }
        if (lanes) LayLanes();
    }

    /// <summary>A tier's family: its id without the "-t2" ("generator-t2" is a generator).</summary>
    static string Family(string id)
    {
        int t = id.LastIndexOf("-t", StringComparison.Ordinal);
        return t > 0 && t + 2 < id.Length && id[(t + 2)..].All(char.IsDigit) ? id[..t] : id;
    }

    static int Line(Cell c) => c.Kids.Count == 0 ? 0 : 1 + c.Kids.Sum(Line);

    public static string LaneOf(Cell c)
    {
        for (Cell x = c; x != null; x = x.Parent)
            foreach (var (name, heads) in StructureLanes)
                if (heads.Any(h => x.Node.Id == h || x.Node.Id.StartsWith(h + "-", StringComparison.Ordinal))) return name;
        return StructureLanes[0].Name;
    }

    /// <summary>A cell's children in its own lane: its next tier first, then the longest line.</summary>
    static IEnumerable<Cell> Next(Cell c) => c.Kids.Where(k => k.Lane == c.Lane)
        .OrderBy(k => Family(k.Node.Id) == Family(c.Node.Id) ? 0 : 1).ThenByDescending(Line)
        .ThenBy(k => k.Node.Level).ThenBy(k => k.Node.Name, StringComparer.Ordinal);

    void LayLanes()
    {
        foreach (Cell c in Cells) c.Lane = LaneOf(c);
        foreach (var (name, _) in StructureLanes)
        {
            var cells = Cells.Where(c => c.Lane == name).ToList();
            if (cells.Count == 0) continue;
            var taken = new HashSet<(int Row, int Col)>();
            var heads = cells.Where(c => c.Parent?.Lane != name).OrderBy(c => c.Node.Level).ThenBy(c => c.Node.Name, StringComparer.Ordinal).ToList();
            foreach (Cell h in heads.Where(h => Next(h).Any())) Place(h, 0, 0, taken);
            // Loose heads pack into rows as wide as the lane's trees, below the lane's first line of tiers,
            // so none reads as that line's next tier: beside one another they may stand, beside a tree's tile never.
            var loose = heads.Where(h => !Next(h).Any()).ToList();
            int width = taken.Count == 0 ? 1 : taken.Max(t => t.Col) + 1;
            int first = taken.Count == 0 ? 0 : width;
            var trees = taken.ToHashSet();
            foreach (Cell h in loose)
            {
                int spot = first;
                while (taken.Contains((spot / width, spot % width)) || !Free(trees, spot / width, spot % width, 1)) spot++;
                Take(h, spot / width, spot % width, taken);
            }
            Lanes.Add((name, cells, cells.Max(c => c.Row) + 1));
        }
    }

    /// <summary>Room for <paramref name="len"/> tiles from a column, with the columns either side empty.</summary>
    static bool Free(HashSet<(int, int)> taken, int row, int col, int len) => !Enumerable.Range(col - 1, len + 2).Any(k => taken.Contains((row, k)));

    static void Take(Cell c, int row, int col, HashSet<(int, int)> taken)
    {
        c.Row = row;
        c.Col = col;
        taken.Add((row, col));
    }

    /// <summary>A cell and its line of next tiers from a column, on the first row from <paramref name="row"/> with room; then each other child one column right of its parent, on a lower row.</summary>
    static void Place(Cell c, int col, int row, HashSet<(int, int)> taken)
    {
        var line = new List<Cell>();
        for (Cell x = c; x != null; x = Next(x).FirstOrDefault()) line.Add(x);
        while (!Free(taken, row, col, line.Count)) row++;
        for (int i = 0; i < line.Count; i++) Take(line[i], row, col + i, taken);
        foreach (Cell x in line)
            foreach (Cell k in Next(x).Skip(1)) Place(k, x.Col + 1, x.Row + 1, taken);
    }
}

/// <summary>
/// TECH: the tech tree on one screen, one tab per kind of thing (structures, tools, weapons, deco,
/// misc), built from the unlock on every item and block. Each tab is a compact grid: a column per
/// level, a tile per node with its item's icon, name, cost and state. Structures is one tree from
/// the core, shown as lanes per device family (<see cref="TechLayout"/>) with each family's tiers
/// left to right and wires to what a node opens; hover and flight are lanes side by side. Deco
/// shows one set at a time: pick a set, its pieces show. Pointing at
/// a tile marks it and its tip says what it needs and what it opens; one you can afford unlocks on a
/// click. Nothing scrolls: the tiles shrink to fit the screen.
/// </summary>
public sealed class TechSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;
    public string Tab = "structures";
    /// <summary>The deco set shown on the deco tab.</summary>
    public string Group;
    /// <summary>Kept for scripts that scrolled the old tree; nothing scrolls now.</summary>
    public int ColOff, RowOff;

    /// <summary>Tile sizes: the largest a tile grows to, the smallest it may shrink to, the gaps, and the lane label's width.</summary>
    public const float MaxTileW = 230, MaxTileH = 46, MinTileH = 26, Gap = 4, LaneW = 100;
    /// <summary>The size a tile's name is written at.</summary>
    public const int NameSize = 13;
    /// <summary>The size every family's name is written at on the Structures tab.</summary>
    public const int FamilySize = 12;

    string _layoutKey;
    TechLayout _layout;

    /// <summary>Every tile laid out in the last input pass, by node (tests measure them).</summary>
    public readonly Dictionary<string, Rect2> Placed = new();
    /// <summary>The grid's area in the last input pass (tests).</summary>
    public Rect2 GridArea;

    public TechSection(Game.Game game) => _game = game;
    public Vector2 PreferredSize => new(1560, 790);

    /// <summary>What the section's picture depends on besides the pointer.</summary>
    public string Signature => $"{Tab}|{Group}";

    TechLayout LayoutFor(string tab)
    {
        if (_layout == null || _layoutKey != tab)
        {
            _layout = new TechLayout(_game.Progress.Nodes.Where(n => n.Tab == tab), lanes: tab == "structures");
            _layoutKey = tab;
        }
        return _layout;
    }

    /// <summary>Shows a node's tab (and set), so a script can click it.</summary>
    public void Reveal(string id)
    {
        TechNode n = _game.Progress.Node(id);
        if (n == null) return;
        Tab = n.Tab;
        if (n.Group != null) Group = n.Group;
    }

    /// <summary>A lane's colour bar and name down the left edge.</summary>
    static void LaneLabel(Gui g, string name, float x, float y, float h, Color? holo = null, float wide = LaneW)
    {
        Color tone = holo ?? name switch { "HOVER" or "DECO" => C.Holo, "FLIGHT" => C.Accent, _ => C.Accent2 };
        g.Fill(new Rect2(x, y, 4, h), tone);
        var (text, size) = Paint.Fit(UiTheme.Display, FamilySize, 8, name, wide - 12);
        g.TextIn(text, new Rect2(x + 8, y, wide - 12, Math.Min(h, 22)), tone, size, HorizontalAlignment.Left, UiTheme.Display);
    }

    // Structures: the tiles' height, and each lane's corner and its columns' widths; kept until the grid's area or its nodes change.
    (TechLayout Of, Rect2 Area, float TileH, Dictionary<string, (Vector2 At, float Label, float[] Wide)> Lanes) _shelves;
    const float ColGap = 12, LaneGap = 8, StackGap = 18;

    /// <summary>
    /// Lays the lanes on their shelves: every row one height, the tallest at which all of them fit the page, and each column as wide as its
    /// longest name, what is left over shared among the shelf's columns. A shelf beside the visor's alerts' row (bottom left, over every
    /// menu) starts right of it; only the last may, as it is the narrowest.
    /// </summary>
    void Shelve(TechLayout lay)
    {
        if (_shelves.Of == lay && _shelves.Area == GridArea) return;
        Rect2 alerts = HudLayout.Compute(new Vector2(Gui.Width, Gui.Height), 1f).MenuAlerts.Grow(4);
        var shelves = lay.Shelves();
        static int Rows(List<(string Name, List<TechLayout.Cell> Cells, int Rows)> stack) => stack.Sum(l => l.Rows);
        // A shelf's height is its tallest stack's, whose lanes stand a gap apart.
        float Fit(int count, float bottom, float tileH)
        {
            float High(float h) => shelves.Take(count).Sum(f => f.Max(k => Rows(k) * (h + Gap) - Gap + LaneGap * (k.Count - 1))) + LaneGap * (count - 1);
            while (tileH > 1f && GridArea.Position.Y + High(tileH) > bottom) tileH -= 0.25f;
            return tileH;
        }
        float tileH = Fit(shelves.Count, GridArea.End.Y, MaxTileH);
        if (shelves.Count > 1) tileH = Fit(shelves.Count - 1, alerts.Position.Y, tileH);
        var lanes = new Dictionary<string, (Vector2, float, float[])>();
        float y = GridArea.Position.Y;
        foreach (var shelf in shelves)
        {
            float StackH(List<(string Name, List<TechLayout.Cell> Cells, int Rows)> k) => Rows(k) * (tileH + Gap) - Gap + LaneGap * (k.Count - 1);
            float high = shelf.Max(StackH);
            float left = new Rect2(GridArea.Position.X, y, GridArea.Size.X, high).Intersects(alerts) ? alerts.End.X : GridArea.Position.X;
            var wide = shelf.Select(k => Enumerable.Range(0, k.Max(l => l.Cells.Max(c => c.Col)) + 1)
                .Select(col => k.SelectMany(l => l.Cells).Where(c => c.Col == col).Select(c => Paint.TextWidth(UiTheme.Label, NameSize, c.Node.Name) + 15f).DefaultIfEmpty(0f).Max()).ToArray()).ToList();
            // (Every family's name is written at one size: a stack's label is as wide as its longest.)
            var label = shelf.Select(k => k.Max(l => Paint.TextWidth(UiTheme.Display, FamilySize, l.Name)) + 20f).ToList();
            float spare = GridArea.End.X - left - StackGap * (shelf.Count - 1) - label.Sum() - wide.Sum(w => w.Sum() + ColGap * (w.Length - 1));
            float more = spare / wide.Sum(w => w.Length);
            for (int i = 0; i < shelf.Count; i++)
            {
                float[] cols = wide[i].Select(w => Math.Min(MaxTileW, w + more)).ToArray();
                float at = y;
                foreach (var lane in shelf[i])
                {
                    lanes[lane.Name] = (new Vector2(left, at), label[i], cols);
                    at += lane.Rows * (tileH + Gap) - Gap + LaneGap;
                }
                left += label[i] + cols.Sum() + ColGap * (cols.Length - 1) + StackGap;
            }
            y += high + LaneGap;
        }
        _shelves = (lay, GridArea, tileH, lanes);
    }

    /// <summary>Structures: a lane per device family on its shelf, the tiers left to right, a wire from each node to what it opens in its lane.</summary>
    void LaneGrid(Gui g, Progress p, TechLayout lay, Dictionary<TechLayout.Cell, Rect2> at)
    {
        Shelve(lay);
        float tileH = _shelves.TileH;
        foreach (var (name, cells, rows) in lay.Lanes)
        {
            var (corner, label, wide) = _shelves.Lanes[name];
            LaneLabel(g, name, corner.X, corner.Y, rows * (tileH + Gap) - Gap, wide: label);
            foreach (TechLayout.Cell c in cells)
                at[c] = new Rect2(corner.X + label + wide.Take(c.Col).Sum() + ColGap * c.Col, corner.Y + c.Row * (tileH + Gap), wide[c.Col], tileH);
        }
        if (!g.Drawing) return;
        // Out of the parent's right edge, down the gap beside it, into the child's left edge.
        foreach (var (c, r) in at)
            if (c.Parent != null && c.Parent.Lane == c.Lane && at.TryGetValue(c.Parent, out Rect2 up))
            {
                float x = up.End.X + ColGap / 2, from = up.GetCenter().Y, to = r.GetCenter().Y;
                g.Canvas.DrawPolyline(new[] { new Vector2(up.End.X, from), new Vector2(x, from), new Vector2(x, to), new Vector2(r.Position.X, to) },
                    p.IsUnlocked(c.Node.Id) ? C.Good : C.Rule, 2f);
            }
    }

    /// <summary>The other tabs: a column per level (a crowded level spreads over several), the tab's own nodes in one lane and the chosen deco set's in another.</summary>
    void LevelGrid(Gui g, Progress p, TechLayout lay, string group, Dictionary<TechLayout.Cell, Rect2> at)
    {
        var lanes = new List<(string Name, List<TechLayout.Cell> Cells)>();
        var own = lay.Cells.Where(c => c.Node.Group == null).ToList();
        if (own.Count > 0) lanes.Add((Progress.TabName(Tab), own));
        if (group != null) lanes.Add((group.ToUpperInvariant(), lay.Cells.Where(c => c.Node.Group == group).ToList()));
        var shown = lanes.SelectMany(l => l.Cells).ToList();
        // The split that gives the most readable tiles wins (tall enough for two lines, wide enough for a name).
        var levels = shown.Select(c => c.Node.Level).Distinct().OrderBy(x => x).ToList();
        int Count(int lane, int level) => lanes[lane].Cells.Count(c => c.Node.Level == level);
        float headH = 22, laneGap = 10, top = GridArea.Position.Y, left = GridArea.Position.X;
        float rowsH = GridArea.Size.Y - headH - laneGap * (lanes.Count - 1);
        int most = Enumerable.Range(0, lanes.Count).SelectMany(li => levels.Select(l => Count(li, l))).Max();
        Dictionary<int, int> span = null;
        List<int> laneRows = null;
        float tileW = 0, tileH = 0, best = -1;
        for (int rows = 1; rows <= most; rows++)
        {
            var k = levels.ToDictionary(l => l, l => Enumerable.Range(0, lanes.Count).Max(li => (Count(li, l) + rows - 1) / rows));
            var lr = Enumerable.Range(0, lanes.Count).Select(li => Math.Max(1, levels.Max(l => (Count(li, l) + k[l] - 1) / k[l]))).ToList();
            float w = Math.Min(MaxTileW, (GridArea.Size.X - LaneW) / k.Values.Sum() - Gap), h = Math.Min(MaxTileH, rowsH / lr.Sum() - Gap);
            float score = Math.Min(h / 44f, w / 150f);
            if (score > best) { best = score; span = k; laneRows = lr; tileW = w; tileH = h; }
        }
        var colOf = new Dictionary<int, int>();
        int next = 0;
        foreach (int l in levels) { colOf[l] = next; next += span[l]; }
        float ColX(int col) => left + LaneW + col * (tileW + Gap);

        // The level headers, over each level's first column.
        foreach (int level in levels)
            g.TextIn($"LV {level}", new Rect2(ColX(colOf[level]), top, tileW, headH - 4), p.Level >= level ? C.Good : C.Dim, 13, HorizontalAlignment.Left, UiTheme.Mono);

        float y = top + headH;
        for (int li = 0; li < lanes.Count; li++)
        {
            var (name, cells) = lanes[li];
            float laneH = laneRows[li] * (tileH + Gap) - Gap;
            LaneLabel(g, name, left, y, laneH, li > 0 || own.Count == 0 ? C.Holo : null);
            foreach (var byLevel in cells.GroupBy(c => c.Node.Level))
            {
                int k = 0, rowsHere = laneRows[li];
                foreach (TechLayout.Cell c in byLevel.OrderBy(c => c.Node.Name, StringComparer.Ordinal))
                {
                    at[c] = new Rect2(ColX(colOf[c.Node.Level] + k / rowsHere), y + k % rowsHere * (tileH + Gap), tileW, tileH);
                    k++;
                }
            }
            y += laneH + laneGap;
        }
    }

    public void Build(Gui g, Rect2 area)
    {
        Progress p = _game.Progress;
        Vector2 o = area.Position;
        float tabW = Math.Min(262, (area.Size.X + 8) / Progress.Tabs.Length - 8);
        for (int i = 0; i < Progress.Tabs.Length; i++)
        {
            string t = Progress.Tabs[i];
            if (g.Tab($"tech:tab:{t}", new Rect2(o + new Vector2(i * (tabW + 8), 0), new Vector2(tabW, 36)), Progress.TabName(t), Tab == t, C.Accent2)) Tab = t;
        }
        g.Text($"LEVEL {p.Level}", o + new Vector2(0, 46), C.Accent2, 17, UiTheme.Display);
        g.Text($"{p.Points} PTS", o + new Vector2(170, 48), C.Accent2, 16, UiTheme.Mono);
        g.Text($"{p.Xp} XP", o + new Vector2(290, 48), C.Text, 16, UiTheme.Mono);
        if (p.Creative) g.Text("CREATIVE", o + new Vector2(440, 48), C.Holo, 16, UiTheme.Label);
        Placed.Clear();
        TechLayout lay = LayoutFor(Tab);
        if (lay.Cells.Count == 0) return;

        // Misc: its deco sets, a row of buttons; one set's pieces form the last lane.
        float top = o.Y + 76;
        var groups = lay.Cells.Select(c => c.Node.Group).Where(x => x != null).Distinct().ToList();
        string group = null;
        if (groups.Count > 0)
        {
            if (Group == null || !groups.Contains(Group)) Group = groups[0];
            group = Group;
            const int PerRow = 12;
            float gw = (area.Size.X - LaneW) / PerRow;
            g.TextIn("DECO", new Rect2(o.X, top, LaneW - 8, 26), C.Holo, 13, HorizontalAlignment.Left, UiTheme.Display);
            for (int i = 0; i < groups.Count; i++)
            {
                var r = new Rect2(o.X + LaneW + i % PerRow * gw, top + i / PerRow * 30, gw - 4, 26);
                if (g.Button($"tech:group:{groups[i]}", r, groups[i].ToUpperInvariant(), C.Holo, lit: groups[i] == Group, size: 11)) { Group = groups[i]; group = Group; }
            }
            top += (groups.Count + PerRow - 1) / PerRow * 30 + 6;
        }

        GridArea = new Rect2(o.X, top, area.Size.X, area.End.Y - top);
        var at = new Dictionary<TechLayout.Cell, Rect2>();
        if (lay.Lanes.Count > 0) LaneGrid(g, p, lay, at);
        else LevelGrid(g, p, lay, group, at);
        TechLayout.Cell hover = null;
        foreach (var (c, r) in at)
        {
            Placed[c.Node.Id] = r;
            if (g.Over(r)) hover = c;
        }
        // Every tile stays lit; the one pointed at is marked and its tip says what it needs and opens.
        foreach (var (c, r) in at) Tile(g, p, c, r, true, c == hover);

        if (hover != null)
        {
            TechNode n = hover.Node;
            UnlockState state = p.StateOf(n);
            var lines = new List<(string, Color)>
            {
                (n.Name, C.Accent),
                ($"LEVEL {n.Level} · {n.Cost} PT", C.Text),
                (state == UnlockState.Unlocked ? "UNLOCKED" : p.Needs(n), state == UnlockState.Unlocked ? C.Good : state == UnlockState.Affordable ? C.Accent : C.Warn),
            };
            if (hover.Parent != null) lines.Add(($"NEEDS · {hover.Parent.Node.Name}", C.Dim));
            if (hover.Kids.Count > 0) lines.Add(($"OPENS · {string.Join(", ", hover.Kids.Take(4).Select(k => k.Node.Name))}{(hover.Kids.Count > 4 ? "..." : "")}", C.Dim));
            g.SetTip(at[hover], () => lines);
        }
    }

    /// <summary>A name on up to two lines: the largest size (down to <paramref name="min"/>) at which it fits, the second line cut if it still doesn't.</summary>
    static (string One, string Two, int Size) Wrap(string text, int size, int min, float width, Font font)
    {
        string[] words = text.Split(' ');
        for (int s = size; s >= min; s--)
        {
            string one = words[0];
            int k = 1;
            while (k < words.Length && Paint.TextWidth(font, s, one + " " + words[k]) <= width) one += " " + words[k++];
            string two = string.Join(" ", words.Skip(k));
            if (Paint.TextWidth(font, s, one) <= width && Paint.TextWidth(font, s, two) <= width) return (one, two, s);
            if (s == min) return (Paint.Fit(font, s, s, one, width).Text, Paint.Fit(font, s, s, two, width).Text, s);
        }
        return (text, "", min);
    }

    /// <summary>A name on one line: the largest size (down to <paramref name="min"/>) at which it fits, cut if it still doesn't.</summary>
    static (string One, string Two, int Size) OneLine(string text, int size, int min, float width, Font font)
    {
        var (fit, at) = Paint.Fit(font, size, min, text, width);
        return (fit, "", at);
    }

    /// <summary>One tile: the state's colour down its edge, the item's icon, its name (two lines when it is tall enough), and its cost or what it waits for.</summary>
    void Tile(Gui g, Progress p, TechLayout.Cell c, Rect2 r, bool lit, bool hot)
    {
        TechNode n = c.Node;
        UnlockState state = p.StateOf(n);
        Color tone = state switch { UnlockState.Unlocked => C.Good, UnlockState.Affordable => C.Accent, UnlockState.NeedsPoints => C.Accent2, _ => C.Dim };
        if (g.Button($"tech:{n.Id}", r, "", tone, enabled: state == UnlockState.Affordable, lit: false) && p.Unlock(n.Id)) g.Sound = "unlock";
        string name = n.Name;
        // Tall: the icon beside it all. Stacked (Structures): the name along the top, the icon, the level it waits for and the cost under it.
        bool tall = r.Size.Y >= 42, stacked = !tall && r.Size.Y >= MinTileH;
        // (A block's picture is clear for its top eighth and reaches down to its foot: stacked, that eighth lies under the name.)
        float icon = stacked ? (r.Size.Y - 16) * 1.14f : Math.Min(r.Size.Y - 6, 40);
        float textX = r.Position.X + 9 + (stacked ? 0 : icon + 5), textW = r.End.X - 4 - textX;
        const float BadgeW = 24, BadgeH = 14;
        string status = state switch
        {
            UnlockState.Unlocked => "",
            UnlockState.Affordable => "UNLOCK",
            UnlockState.NeedsLevel => $"LV {n.Level}",
            UnlockState.NeedsParent => "NEEDS " + (c.Parent != null ? c.Parent.Node.Name.ToUpperInvariant() : "PARENT"),
            _ => "POINTS",
        };
        string cost = state == UnlockState.Unlocked ? "" : $"{n.Cost}";
        // Tall: the name on two lines, the status and the cost under it. Short: the name on one line, the level it waits for and the cost beside it.
        string waits = !tall && state == UnlockState.NeedsLevel ? $"LV {n.Level}" : "";
        float waitsW = waits == "" ? 0 : Paint.TextWidth(UiTheme.Mono, 10, waits) + 6, nameW = stacked ? textW : textW - BadgeW - 4 - waitsW;
        var (one, two, ns) = tall ? Wrap(name, 12, 9, textW, UiTheme.Label) : OneLine(name, stacked ? NameSize : 12, 9, nameW, UiTheme.Label);
        var badge = tall || stacked ? new Rect2(r.End.X - BadgeW - 3, r.End.Y - BadgeH - (tall ? 3 : 2), BadgeW, BadgeH) : new Rect2(r.End.X - BadgeW - 3, r.Position.Y + (r.Size.Y - BadgeH) / 2f, BadgeW, BadgeH);
        var line1 = new Rect2(textX, r.Position.Y + 2, tall ? textW : nameW, stacked ? NameSize + 1 : tall ? 14 : r.Size.Y - 4);
        var waitsAt = new Rect2(badge.Position.X - 4 - waitsW, stacked ? badge.Position.Y : r.Position.Y, waitsW, stacked ? BadgeH : r.Size.Y);
        var line2 = new Rect2(textX, r.Position.Y + 15, textW, 14);
        var line3 = new Rect2(textX, r.End.Y - BadgeH - 3, badge.Position.X - 4 - textX, BadgeH);
        var (st, ss) = Paint.Fit(UiTheme.Label, 10, 8, status, line3.Size.X);
        if (!g.Drawing)
        {
            // Laid out in the input pass too, so the tests can measure it.
            g.TextIn(one, line1, C.Text, ns);
            if (tall && two != "") g.TextIn(two, line2, C.Text, ns);
            if (tall && st != "") g.TextIn(st, line3, C.Dim, ss);
            if (waits != "") g.TextIn(waits, waitsAt, C.Dim, 10, HorizontalAlignment.Right, UiTheme.Mono);
            if (cost != "") g.TextIn(cost, badge, C.Text, 11, HorizontalAlignment.Center, UiTheme.Mono);
            return;
        }
        float fade = lit ? 1f : 0.28f;
        Color F(Color col) => new(col, col.A * fade);
        g.Fill(r, F(g.Back(new Color(state == UnlockState.Unlocked ? C.Panel : C.Glass, 0.9f))));
        g.Fill(new Rect2(r.Position, new Vector2(5, r.Size.Y)), F(tone));
        if (hot || state == UnlockState.Affordable) g.Outline(r, F(hot ? C.Text : tone), hot ? 3f : 2f);
        Texture2D tex = ItemIcons.Shared.Get(n.ItemId);
        var iconBox = new Rect2(r.Position.X + (stacked ? 7 : 9), stacked ? r.End.Y - icon - 1 : r.Position.Y + (r.Size.Y - icon) / 2f, icon, icon);
        if (tex != null) g.Canvas.DrawTextureRect(tex, iconBox, false, new Color(1, 1, 1, (state == UnlockState.Unlocked || state == UnlockState.Affordable ? 1f : 0.45f) * fade));
        else g.Fill(iconBox, F(new Color(tone, 0.25f)));
        Color ink = F(state is UnlockState.Unlocked or UnlockState.Affordable ? C.Text : C.Dim);
        g.TextIn(one, line1, ink, ns);
        if (tall && two != "") g.TextIn(two, line2, ink, ns);
        if (tall && st != "") g.TextIn(st, line3, F(state == UnlockState.Affordable ? C.Accent : C.Warn), ss);
        if (waits != "") g.TextIn(waits, waitsAt, F(C.Warn), 10, HorizontalAlignment.Right, UiTheme.Mono);
        // The cost on its badge, or a tick once unlocked.
        g.Fill(badge, F(new Color(state == UnlockState.Unlocked ? C.Good : state == UnlockState.Affordable ? C.Accent : C.Rule, 0.85f)));
        if (cost != "") g.TextIn(cost, badge, F(C.Glass), 11, HorizontalAlignment.Center, UiTheme.Mono);
        else
        {
            Vector2 m = badge.GetCenter();
            g.Canvas.DrawPolyline(new[] { m + new Vector2(-5, 0), m + new Vector2(-2, 3), m + new Vector2(5, -4) }, F(C.Glass), 2f);
        }
    }}
