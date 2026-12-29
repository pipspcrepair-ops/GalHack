using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Vessels;
using Int3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

public sealed partial class BuildTool
{
    // The universal deco block in hand: the piece is picked from a gallery (the strip above the
    // toolbar) before placing. Each placement uses one block whatever the piece; pieces go on the
    // grid, floor pieces on a floor face, wall pieces on a wall face, ceiling pieces under a ceiling.

    /// <summary>The piece the gallery has chosen, and the theme (deco set) it is filtered to (null: every theme).</summary>
    public string DecoPieceId;
    public string DecoTheme;

    /// <summary>Quarter turns of the piece about the vertical (R turns it).</summary>
    public int DecoYaw;

    MeshInstance3D _decoGhost;
    string _decoGhostPiece;

    /// <summary>One gallery entry: a living fitting (a block type, its sizes and styles on the tile table) or a deco piece.</summary>
    public sealed record DecoChoice(string Id, string Name, Slice.Ui.IconModel Icon, DecoPiece Piece, BlockType Living);

    /// <summary>
    /// What the gallery offers: the living fittings placed from it first (every theme's; the personal locker has an item of its own),
    /// then the deco pieces unlocked (every one in Creative) in the chosen theme, less those a living fitting stands for.
    /// </summary>
    public List<DecoChoice> DecoChoices()
    {
        Decor decor = Decor.Shared;
        var heads = _catalogue.Types.Skip(1).Where(t => t.Flavour && (t.Head ?? t) == t).ToList();
        var replaced = _catalogue.Types.Skip(1).Where(t => t.Living != null).SelectMany(t => t.Living.Replaces).ToHashSet();
        var living = heads.Select(t => new DecoChoice("block:" + t.Id, t.Group == null ? t.Name : Cap(t.Group), new(Slice.Ui.IconModelKind.Block, t.Id), null, t));
        return living.Concat(decor.Catalogue.Pieces
            .Where(p => p.Listed && !replaced.Contains(p.Id) && (DecoTheme == null || p.InSet(DecoTheme))
                        && (Creative || Progress == null || (Items.BlockItem(p.Id) is ItemDef i && Progress.ItemAllowed(i))))
            .OrderBy(p => p.Set != DecoTheme).ThenBy(p => p.Set, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => new DecoChoice(p.Id, p.Name, new(Slice.Ui.IconModelKind.Piece, p.Id), p, null)))
            .ToList();
        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>The themes that have any piece to offer on a grid.</summary>
    public List<DecoSet> DecoThemes()
    {
        Decor decor = Decor.Shared;
        string was = DecoTheme;
        DecoTheme = null;
        var offered = DecoChoices().Where(p => p.Piece != null).Select(p => p.Piece.Set).ToHashSet();
        DecoTheme = was;
        return decor.Catalogue.Sets.Where(s => offered.Contains(s.Id)).ToList();
    }

    /// <summary>The gallery's current piece (the first on offer if none is chosen yet).</summary>
    public DecoChoice CurrentDeco()
    {
        List<DecoChoice> choices = DecoChoices();
        if (choices.Count == 0) return null;
        return choices.FirstOrDefault(p => p.Id == DecoPieceId) ?? choices[0];
    }

    /// <summary>Wheel: the next or previous piece in the gallery.</summary>
    public void NextPiece(int step)
    {
        List<DecoChoice> choices = DecoChoices();
        if (choices.Count == 0) return;
        int at = Math.Max(0, choices.FindIndex(p => p.Id == DecoPieceId));
        DecoPieceId = choices[(at + (step > 0 ? 1 : -1) + choices.Count) % choices.Count].Id;
    }

    /// <summary>G: the next theme (every theme, then each in turn).</summary>
    public void NextTheme()
    {
        List<DecoSet> themes = DecoThemes();
        if (themes.Count == 0) return;
        int at = DecoTheme == null ? -1 : themes.FindIndex(t => t.Id == DecoTheme);
        DecoTheme = at + 1 >= themes.Count ? null : themes[at + 1].Id;
        DecoPieceId = DecoChoices().FirstOrDefault(p => p.Piece != null)?.Id;
    }

    public void TurnDeco() => DecoYaw = (DecoYaw + 1) & 3;

    /// <summary>
    /// Where a piece would go: the cells it takes, its place in the structure's frame, or why it can't
    /// go there. The aimed block is <paramref name="target"/> and <paramref name="place"/> the empty cell
    /// against its face.
    /// </summary>
    public (List<Int3> Cells, Transform3D Local, int Yaw, string Why) PlanDeco(Vessel v, DecoPiece piece, Int3 target, Int3 place, int turns) => v.PlanDeco(piece, target, place, turns);

    void TickDeco(ItemDef item, int slotIndex, bool place, bool remove)
    {
        _planGhost.Visible = false;
        _deviceGhost.Visible = false;
        _ghosts.HideGhosts();
        Aim();
        DecoPiece piece = CurrentDeco()?.Piece;
        if (piece == null)
        {
            HideDeco();
            Verdict = "NO DECO UNLOCKED";
            return;
        }
        if (!HasTarget || TargetVessel == null)
        {
            HideDeco();
            Verdict = HasTarget ? "NO STRUCTURE · CORE FIRST" : "";
            return;
        }
        Vessel v = TargetVessel;
        if (remove)
        {
            RemoveDecoNear(v);
            return;
        }
        var (cells, local, _, why) = PlanDeco(v, piece, TargetCell, PlaceCell, DecoYaw);
        why ??= InSurvivorAny(v, cells) ? "YOU · IN THE WAY" : null;
        why ??= SourceProblem(v, item, slotIndex);
        if (cells.Count > 0) ShowDecoGhost(v, piece, local, why == null);
        else HideDeco();
        Verdict = why ?? $"{piece.Name} · {Available(v, item, slotIndex)}";
        _ghosts.ShowOutline(v.DrawTransform, v.Structure, TargetCell, new Color(1, 1, 1, 0.8f));
        if (!place) return;
        if (why != null)
        {
            Said?.Invoke(why, Tones.Caution);
            return;
        }
        if (!Take(v, item, slotIndex, 1))
        {
            Said?.Invoke(SourceProblem(v, item, slotIndex) ?? $"{item.Name} · 0", Tones.Caution);
            return;
        }
        v.AddDeco(piece.Id, PlaceCell, DecoYaw, cells, local, on: Dirs.Closest((PlaceCell - TargetCell).ToVector3()));
        Judge(v);
        Count(Bill.Of((item.Id, 1)));
        Placed++;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, v.ToWorld(StructureBridge.CellCenter(v.Structure, PlaceCell)), 1.3f, -6f);
    }

    /// <summary>Does a survivor stand in one of these cells?</summary>
    bool InSurvivorAny(Vessel v, List<Int3> cells) => cells.Any(c => InSurvivor(v, c));

    /// <summary>A block taken down by hand takes the pieces standing on it down too: their deco blocks come back as if each had been.</summary>
    void TakeDecos(Vessel v, Vector3 at)
    {
        int gone = v.DropDecos();
        if (gone == 0 || Creative || !Items.TryGet(DecoCatalogue.UniversalItem, out ItemDef block)) return;
        GiveBack(BuildingBridge.Gives(v.Structure, block).Times(gone), v, at);
    }

    /// <summary>
    /// A piece standing on the face under the crosshair (or in the cell against it) comes down: its
    /// deco block (off no core of ours, its components) goes to your bag (the core's storage when you build from the remote bar).
    /// </summary>
    public bool RemoveDecoNear(Vessel v)
    {
        if (!(v.DecoAt(PlaceCell, out DecoPlaced d) || v.DecoAt(TargetCell, out d))) return false;
        v.RemoveDeco(d);
        TakenDown++;
        if (!Creative && Items.TryGet(DecoCatalogue.UniversalItem, out ItemDef block))
        {
            Bill back = BuildingBridge.Gives(v.Structure, block);
            Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, d.Anchor));
            GiveBack(back, v, at);
            Said?.Invoke($"+{Items.Describe(back, 3)}", Tones.Text);
        }
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, v.ToWorld(StructureBridge.CellCenter(v.Structure, d.Anchor)), 0.9f, -6f);
        return true;
    }

    /// <summary>The deco piece the aim is on (the face under it, or the cell it sits in), or null.</summary>
    public DecoPlaced AimedDeco() =>
        HasTarget && TargetVessel != null && (TargetVessel.DecoAt(PlaceCell, out DecoPlaced d) || TargetVessel.DecoAt(TargetCell, out d)) ? d : null;

    /// <summary>The Sleeper tool on a piece: aiming at the face under it takes it down.</summary>
    public bool DecoToDeconstruct(out string verdict)
    {
        verdict = null;
        if (AimedDeco() is not { } d) return false;
        verdict = $"{Decor.Shared.Catalogue.Piece(d.Piece).Name}{(Creative ? "" : $" · +{Items.Describe(BuildingBridge.Gives(TargetVessel.Structure, Items.Item(DecoCatalogue.UniversalItem)), 3)}")}";
        return true;
    }

    // ---- The ghost -------------------------------------------------------------------------------------

    void ShowDecoGhost(Vessel v, DecoPiece piece, Transform3D local, bool valid)
    {
        Decor decor = Decor.Shared;
        if (_decoGhost == null)
        {
            _decoGhost = new MeshInstance3D { Name = "DecoGhost", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off };
            _view.AddChild(_decoGhost);
        }
        if (_decoGhostPiece != piece.Id)
        {
            var look = new DecoLook(piece.Id, DecoState.Intact, DecoFall.None, true, DecoCover.Vines, piece.Palette);
            _decoGhost.Mesh = decor.Meshes.Mesh(look);
            _decoGhostPiece = piece.Id;
        }
        _decoGhost.MaterialOverride = BlockMaterials.Ghost(valid ? GhostPreview.Valid : GhostPreview.Invalid, 0.35f);
        _decoGhost.GlobalTransform = v.DrawTransform * local;
        _decoGhost.Visible = true;
    }

    void HideDeco()
    {
        if (_decoGhost != null) _decoGhost.Visible = false;
        _ghosts.HideOutline();
    }
}
