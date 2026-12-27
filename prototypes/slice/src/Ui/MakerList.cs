using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Theme;
using GalHack.Items;
using Godot;
using Slice.Items;
using SurvivalVitals.Model;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>What a maker's list says of each thing in it, and what its buttons do.</summary>
public sealed class MakerRows
{
    public Func<ItemDef, IReadOnlyList<(ItemDef Item, int Count)>> Inputs;
    /// <summary>How many one run makes.</summary>
    public Func<ItemDef, int> Count = _ => 1;
    /// <summary>The words before the buttons (how long a run takes, what a food feeds), and the room they have.</summary>
    public Func<ItemDef, string> Note;
    public float NoteW = 44;
    /// <summary>Why it can't be made here at all, shown for its inputs, or null.</summary>
    public Func<ItemDef, string> Barred = _ => null;
    /// <summary>How many of an input are there to use.</summary>
    public Func<ItemDef, int> Have;
    /// <summary>Is an input that is short made here too? (null: not told apart)</summary>
    public Func<ItemDef, bool> Made;
    /// <summary>Each input's count with what is there of it, not only on hover.</summary>
    public bool Stock;
    /// <summary>How many each button makes.</summary>
    public int[] Buttons = { 1, 5, 10 };
    /// <summary>A button pressed: true when it was taken.</summary>
    public Func<ItemDef, int, bool> Order;
}

/// <summary>
/// The list of what a maker makes, one line each and the same for every maker (a constructor's recipes, a replicator's foods): its
/// picture and name, its inputs' icons and counts (<see cref="Ingredients"/>) in columns, a note, and a button for each number to make.
/// </summary>
public static class MakerList
{
    static Palette C => UiTheme.Colors;

    /// <summary>A row's height, and from one row to the next.</summary>
    public const float RowH = 30, Step = RowH + 2;

    const float ButtonW = 42;

    /// <summary>Rows <paramref name="from"/> on, as many as <paramref name="rows"/>, from the top of <paramref name="r"/>.</summary>
    public static void Draw(Gui g, Game.Game game, string key, Rect2 r, IReadOnlyList<ItemDef> list, int from, int rows, MakerRows of)
    {
        // The inputs' slots line up down the list; the name takes what they leave (narrow on an in-world screen).
        float buttonsW = of.Buttons.Length * (ButtonW + 3), slot = Ingredients.Slot(RowH, list.Select(of.Inputs), of.Stock ? of.Have : null);
        float room = r.Size.X - (RowH + 8) - 6 - of.NoteW - 6 - buttonsW;
        float nameW = Math.Clamp(room - Ingredients.Room(slot, list.Select(of.Inputs)), 130, 220);
        float y = r.Position.Y;
        for (int k = from; k < Math.Min(list.Count, from + rows); k++, y += Step)
        {
            ItemDef item = list[k];
            string barred = of.Barred(item);
            bool open = barred == null;
            int count = of.Count(item);
            var row = new Rect2(r.Position.X, y, r.Size.X, RowH);
            g.Fill(row, g.Back(new Color(open ? C.Panel : C.Glass, 0.75f)));
            g.Fill(new Rect2(row.Position, new Vector2(4, row.Size.Y)), new Color(Rarities.Color(item.Rarity) << 8 | 0xff));
            if (ItemIcons.Shared.Get(item) is Texture2D icon)
                g.Image(icon, new Rect2(row.Position + new Vector2(7, 2), new Vector2(RowH - 4, RowH - 4)), new Color(1, 1, 1, open ? 1f : 0.45f));
            float x = row.Position.X + RowH + 8;
            g.TextIn(HudLayout.Fit(UiTheme.Label, 14, $"{item.Name}{(count > 1 ? $" ×{count}" : "")}", nameW), new Rect2(x, y, nameW, RowH), open ? C.Text : C.Dim, 14);
            x += nameW + 6;
            float buttons = row.End.X - buttonsW;
            float inputsW = buttons - of.NoteW - 6 - x;
            // The row's tooltip first: an input's own, over its icon, wins.
            g.SetTip(new Rect2(row.Position, new Vector2(buttons - row.Position.X, row.Size.Y)), () => Tooltips.For(game, item, 0));
            if (!open) g.TextIn(HudLayout.Fit(UiTheme.Label, 12, barred, inputsW), new Rect2(x, y, inputsW, RowH), C.Warn, 12);
            else Ingredients.Draw(g, game, new Rect2(x, y, inputsW, RowH), of.Inputs(item), slot, of.Have, of.Made, stock: of.Stock);
            g.TextIn(of.Note(item), new Rect2(buttons - of.NoteW - 4, y, of.NoteW, RowH), C.Dim, 12, HorizontalAlignment.Right, UiTheme.Mono);
            for (int n = 0; n < of.Buttons.Length; n++)
            {
                var b = new Rect2(buttons + n * (ButtonW + 3), row.Position.Y + 2, ButtonW, RowH - 4);
                if (g.Button($"order:{key}:{item.Id}:{of.Buttons[n]}", b, $"+{of.Buttons[n]}", C.Accent, open, size: 13))
                    g.Sound = of.Order(item, of.Buttons[n]) ? "queued" : "refused";
            }
        }
    }
}

/// <summary>
/// The foods of the replicator opened (<see cref="Game.OpenContainer.Foods"/>), in the makers' own list: each with its bill, what there
/// is of each part to draw on, and how much of a full belly it feeds. One is made at once at a press; what that said shows under the list.
/// </summary>
public sealed class ReplicatorSection : IMenuSection
{
    static Palette C => UiTheme.Colors;
    readonly Game.Game _game;

    public ReplicatorSection(Game.Game game) => _game = game;

    public Vector2 PreferredSize => new(520, 740);

    public void Build(Gui g, Rect2 area)
    {
        if (_game.Opened is not { Foods: { } maker } open) return;
        ItemCatalogue items = _game.Zone.Data.Items;
        Vector2 o = area.Position;
        g.Caption(open.Title.ToUpperInvariant(), o, area.Size.X);
        string stopped = maker.Stopped();
        g.TextIn(stopped ?? "READY", new Rect2(o.X + 200, o.Y + 28, area.Size.X - 200, 20), stopped == null ? C.Good : C.Danger, 14, HorizontalAlignment.Right, UiTheme.Mono);
        List<ItemDef> foods = maker.Tier.Foods.Select(f => items.Item(f.Item)).ToList();
        MakerList.Draw(g, _game, "foods", new Rect2(o.X, o.Y + 54, area.Size.X, foods.Count * MakerList.Step), foods, 0, foods.Count, new MakerRows
        {
            Inputs = i => maker.Tier.Food(i.Id).From.Select(p => (items.Item(p.Key), p.Value)).ToList(),
            Note = i => $"FOOD +{_game.Zone.Data.Consumables[i.Id].Food * 100:0}%",
            NoteW = 84,
            Have = i => maker.Have(i.Id),
            Made = _ => false,
            Stock = true,
            Buttons = new[] { 1 },
            Order = (i, _) => (maker.Last = maker.Make(i.Id)).Value.Ok,
        });
        if (maker.Last is Outcome last)
            g.TextIn(HudLayout.Fit(UiTheme.Label, 13, last.Message, area.Size.X), new Rect2(o.X, o.Y + 54 + foods.Count * MakerList.Step + 4, area.Size.X, 26), last.Ok ? C.Good : C.Warn, 13);
    }
}
