using System;
using System.IO;
using DiegeticUi.Theme;
using Godot;
using Slice.Game;
using Slice.Vessels;
using BarKind = Slice.Game.SliceRules.BarKind;

namespace Slice.Ui;

/// <summary>A slot of the structure's toolbar as the visor shows it: its label, its value (on or off, a gun's rounds), lit or not, and its icon.</summary>
public readonly record struct BarShown(string Label, string Value, bool On, HudIcon Icon, BarAct Act, bool Holds = false);

/// <summary>
/// Seated in a command chair, the toolbar along the bottom is the structure's (design: Visor HUD layout): a slot for each
/// function its devices bring, equipment from the left and core systems from the right, each with its icon, its label
/// and its state. Of more than nine, a page at a time, the key that turns it and a mark for each page at its right. Standing
/// up, BAG comes back.
/// </summary>
public partial class Visor
{
    /// <summary>A kind's icon, from its data name.</summary>
    public static HudIcon IconOf(BarKind k) =>
        Enum.TryParse(k.Icon, true, out HudIcon icon) ? icon : throw new InvalidDataException($"structureBar kind '{k.Id}': no icon '{k.Icon}'");

    /// <summary>The structure's bar, every page of it, left to right (null: an empty slot).</summary>
    public BarShown?[] BarSlots(Vessel v)
    {
        BarSlot[] slots = v.Bar.Arranged();
        var shown = new BarShown?[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is not BarSlot f) continue;
            bool on = v.Bar.IsOn(f);
            string value = v.Bar.Broken(f) ? "BROKEN" : f.Act switch
            {
                BarAct.Toggle when on && f.Kind.Id == StructureBar.Shields => $"{100 * v.Power.ShieldHp / System.Math.Max(1, v.Power.ShieldMaxHp):F0}%", // the shield's charge
                BarAct.Toggle => on ? "ON" : "OFF",
                BarAct.Select when v.Bar.Armed(f) => $"{v.Bar.Rounds(f)}",
                BarAct.Select => on ? v.Bar.Mode(f)?.ToUpperInvariant() ?? "ON" : "OFF", // a working part's mode
                _ => Game.ScanWait > 0 ? $"{Game.ScanWait:F0}s" : $"{Game.ScanRangeOf(v) / 1000f:0.#}KM", // a scanner's range, or its cooldown
            };
            // A turret of the slot's that holds its fire for a block of ours says so in its value's place.
            bool holds = f.Act != BarAct.Run && !v.Bar.Broken(f) && v.Bar.Holding(f);
            shown[i] = new BarShown(f.Label, holds ? "HOLD" : value, on, IconOf(f.Kind), f.Act, holds);
        }
        return shown;
    }

    /// <summary>The structure's bar in the toolbar's place, the page the pilot is on, its name at its left and its pages at its right.</summary>
    void DrawBar(HudLayout layout, Vessel v)
    {
        float s = layout.Scale, cell = HudLayout.Cell * s, gap = HudLayout.CellGap * s;
        BarShown?[] slots = BarSlots(v)[(v.Bar.Page * StructureBar.Slots)..((v.Bar.Page + 1) * StructureBar.Slots)];
        for (int i = 0; i < slots.Length; i++)
        {
            var box = new Rect2(layout.Toolbar.Position + new Vector2(i * (cell + gap), 0), new Vector2(cell, cell));
            _hud.Text(UiTheme.Mono, (int)(11 * s), box.Position + new Vector2(3, 1), $"{i + 1}", C.Dim);
            if (slots[i] is not BarShown b)
            {
                _hud.Block(box, new Color(C.Glass, 0.35f));
                continue;
            }
            Color tone = b.Act switch { BarAct.Select => C.Accent, BarAct.Run => C.Holo, _ => C.Good };
            bool picked = b.Act == BarAct.Select && b.On;
            _hud.Block(box, new Color(picked ? tone : C.Glass, picked ? 0.9f : 0.6f));
            if (b.On || b.Holds) _hud.Frame(box, new Color(b.Holds ? C.Warn : tone, 0.95f), 2f * s);
            Color ink = picked ? C.Glass : b.On || b.Act == BarAct.Run ? tone : C.Dim;
            var glyph = new Rect2(box.Position + new Vector2((cell - 30 * s) / 2, 7 * s), new Vector2(30 * s, 30 * s));
            DrawGlyph(b.Icon, glyph, new Color(ink, b.On || b.Act == BarAct.Run ? 1f : 0.6f), s * 0.85f);
            _hud.TextIn(UiTheme.Label, (int)(9 * s), new Rect2(box.Position + new Vector2(1, cell - 14 * s), new Vector2(cell - 2, 13 * s)),
                HudLayout.Fit(UiTheme.Label, (int)(9 * s), b.Label, cell - 3), picked ? C.Glass : C.Text, HorizontalAlignment.Center);
            if (b.Value.Length > 0)
                _hud.TextIn(UiTheme.Mono, (int)(10 * s), new Rect2(box.Position + new Vector2(2, 1), new Vector2(cell - 4, 13 * s)), b.Value, picked ? C.Glass : b.Holds ? C.Warn : ink, HorizontalAlignment.Right);
        }
        int nameSize = (int)(13 * s);
        _hud.TextIn(UiTheme.Display, nameSize, layout.BarName, HudLayout.Fit(UiTheme.Display, nameSize, v.Name.ToUpperInvariant(), layout.BarName.Size.X), C.Accent, HorizontalAlignment.Right);
        if (v.Bar.Pages > 1) DrawPages(layout.BarPage, v.Bar, s);
    }

    /// <summary>The key that turns the page, and a box for each page with its number: the one shown filled, one with something on it picked for the trigger framed as that is.</summary>
    void DrawPages(Rect2 at, StructureBar bar, float s)
    {
        _hud.TextIn(UiTheme.Mono, (int)(13 * s), new Rect2(at.Position + new Vector2(0, 5 * s), new Vector2(at.Size.X, 16 * s)), $"[{KeyBindings.Name(Game.Settings.Keys["switch-bar"])}]", C.Accent);
        for (int p = 0; p < bar.Pages; p++)
        {
            var box = new Rect2(at.Position + new Vector2(p * 24 * s, 27 * s), new Vector2(20 * s, 20 * s));
            bool shown = p == bar.Page, picked = bar.PickedOn(p);
            _hud.Block(box, new Color(shown ? C.Accent : C.Glass, shown ? 0.9f : 0.6f));
            if (picked && !shown) _hud.Frame(box, C.Accent, 2f * s);
            _hud.TextIn(UiTheme.Mono, (int)(12 * s), box, $"{p + 1}", shown ? C.Glass : picked ? C.Accent : C.Dim, HorizontalAlignment.Center);
        }
    }
}
