using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Ui;
using Slice.Vessels;

namespace Slice.Construction;

/// <summary>
/// The paint gun set to panels (owner, 24 Dec: the wall panels and the floor go on a player's own blocks too): the left button held lays the
/// covering on each side it comes to, the right one takes it off, and the pick key sets the gun to what is there. It is a finish on the
/// block's own face: it uses nothing up, and the paint there stays and shows on it. A floor takes its plate and a ceiling its smooth sheets, whichever
/// panel is picked; the turning key turns those two a quarter. Carpet is picked by itself, and goes on floors alone (owner, 24 Dec: "Carpet texture on
/// floors in living areas").
/// </summary>
public sealed partial class BuildTool
{
    /// <summary>How far down a wall's panels look for the floor they start from, cells.</summary>
    const int FloorWithin = 6;

    /// <summary>The panel the gun lays (null: it paints).</summary>
    public LiningKind? Panel { get; private set; }

    /// <summary>Whether what it lays on a floor or a ceiling lies along x, and not along z.</summary>
    public bool PanelTurned { get; private set; }

    static string PanelName(LiningKind kind, Dir side) => kind == LiningKind.None ? null : kind == LiningKind.Carpet ? "Carpet" : side == Dir.PosY ? "Floor plate" : kind == LiningKind.Heavy ? "Heavy panels" : "Smooth panels";

    /// <summary>What the side aimed at is, in words: the block, its panels if it has any, its coat.</summary>
    static string Seen((Vessel Vessel, DecoPlaced Deco, Int3 Cell, Dir Side, string Name) on, Paint? coat)
    {
        string panel = on.Deco != null ? null : PanelName(on.Vessel.Structure.LiningAt(on.Cell, on.Side).Kind, on.Side);
        return $"{on.Name}{(panel == null ? "" : $" · {panel}")} · {(coat is Paint p ? Named(p) : "Bare")}";
    }

    void LayPanel((Vessel Vessel, DecoPlaced Deco, Int3 Cell, Dir Side, string Name) on, bool lay, bool strip)
    {
        Structure s = on.Vessel.Structure;
        _ghosts.ShowOutline(on.Vessel.DrawTransform, s, on.Cell, new Color(1f, 1f, 1f, 0.8f));
        if (on.Deco != null || !s.TakesLining(on.Cell, on.Side))
        {
            Verdict = $"{on.Name} · TAKES NO PANELS";
            return;
        }
        if (!strip && !s.TakesLining(on.Cell, on.Side, Panel.Value))
        {
            Verdict = $"{on.Name} · CARPET GOES ON FLOORS";
            return;
        }
        Verdict = Seen(on, Building.PaintOf(s, on.Cell, on.Side));
        if (!lay && !strip) return;
        Lining now = s.LiningAt(on.Cell, on.Side), want = strip ? default : PanelOn(s, on.Cell, on.Side, Panel.Value, PanelTurned);
        if (now == want || !s.SetLining(on.Cell, on.Side, want)) return;
        on.Vessel.ApplyEdits();
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, on.Vessel.ToWorld(StructureBridge.CellCenter(s, on.Cell)), 1.3f, -12f);
    }

    /// <summary>
    /// The covering a side takes. Its sheets go on from those beside it on the same wall; with none there they start by the structure's own
    /// grid, so that they run on over the whole of it, and up a wall from its floor: the first level joint is 1 m over that, as on a ship's own walls.
    /// </summary>
    public static Lining PanelOn(Structure s, Int3 p, Dir d, LiningKind kind, bool turned)
    {
        if (kind == LiningKind.Carpet) return new Lining(kind);
        bool level = d.Axis() == 1;
        if (level) kind = turned ? LiningKind.Cross : LiningKind.Smooth;
        foreach (Dir e in new[] { Dir.NegY, Dir.NegX, Dir.PosX, Dir.NegZ, Dir.PosZ, Dir.PosY })
            if (e.Axis() != d.Axis() && s.LiningAt(p + e.Vec(), d) is var beside && beside.Kind != LiningKind.None && (!level || beside.Kind == kind))
                return beside with { Kind = kind };
        if (level) return new Lining(kind);
        Int3 front = p + d.Vec();
        for (int n = 1; n <= FloorWithin; n++)
            if (s.TryGetBlock(front - new Int3(0, n, 0), out _, out Block b) && s.TypeOf(b).IsArmor)
                return new Lining(kind, 0, ((front.Y - n + 2) % 3 + 3) % 3);
        return new Lining(kind);
    }

    bool PickPanel((Vessel Vessel, DecoPlaced Deco, Int3 Cell, Dir Side, string Name) on)
    {
        LiningKind there = on.Deco != null ? LiningKind.None : on.Vessel.Structure.LiningAt(on.Cell, on.Side).Kind;
        if (there == LiningKind.None) { Said?.Invoke($"{on.Name} · NO PANELS", Tones.Caution); return false; }
        if (there == LiningKind.Carpet || on.Side.Axis() != 1) Panel = there;
        else
        {
            PanelTurned = there == LiningKind.Cross;
            if (Panel == LiningKind.Carpet) Panel = LiningKind.Smooth;
        }
        return true;
    }

    List<Tile> PanelTiles(uint colour)
    {
        Tile Of(string id, string label, bool lit, Action<Gui, Rect2> draw) => new($"panel:{id}", label, null, null, lit, draw);
        Color face = ChunkMesher.Rgb(colour), joint = ChunkMesher.Rgb(0x16181b);
        return new()
        {
            Of("", "Paint, no panels", Panel == null, (g, r) => g.Fill(r.Grow(-10), face)),
            Of(nameof(LiningKind.Smooth), "Smooth panels", Panel == LiningKind.Smooth, (g, r) =>
            {
                Rect2 b = r.Grow(-10);
                g.Fill(b, face);
                for (int i = 1; i < 3; i++) g.Fill(new Rect2(b.Position + new Vector2(b.Size.X * i / 3f - 1f, 0f), new Vector2(2f, b.Size.Y)), joint);
                g.Fill(new Rect2(b.Position + new Vector2(0f, b.Size.Y * 0.68f), new Vector2(b.Size.X, 2f)), joint);
            }),
            Of(nameof(LiningKind.Heavy), "Heavy panels", Panel == LiningKind.Heavy, (g, r) =>
            {
                Rect2 b = r.Grow(-10);
                g.Fill(b, joint);
                Rect2 sheet = b.Grow(-3);
                g.Fill(sheet, face);
                g.Outline(sheet.Grow(-9), joint, 2f);
                foreach (Vector2 c in new[] { new Vector2(0, 0), new(1, 0), new(0, 1), new(1, 1) })
                    g.Fill(new Rect2(sheet.Position + new Vector2(3f, 3f) + c * (sheet.Size - new Vector2(9f, 9f)), new Vector2(3f, 3f)), joint);
            }),
            Of(nameof(LiningKind.Carpet), "Carpet", Panel == LiningKind.Carpet, (g, r) =>
            {
                Rect2 b = r.Grow(-10);
                g.Fill(b, face.Darkened(0.3f));
                Rect2 pile = b.Grow(-3);
                g.Fill(pile, face);
                const float Loop = 4f;
                for (int y = 0; (y + 1) * Loop <= pile.Size.Y; y++)
                    for (int x = y % 2; (x + 1) * Loop <= pile.Size.X; x += 2)
                        g.Fill(new Rect2(pile.Position + new Vector2(x, y) * Loop, new Vector2(Loop, Loop)), (x * 7 + y * 5) % 3 == 0 ? face.Darkened(0.22f) : face.Darkened(0.12f));
            }),
        };
    }
}
