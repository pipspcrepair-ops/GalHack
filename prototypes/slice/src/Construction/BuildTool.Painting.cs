using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Planets.Look;
using Slice.Game;
using Slice.Ui;
using Slice.Vessels;

namespace Slice.Construction;

/// <summary>
/// The paint gun (DESIGN.md section 11, the paint sprayer): aimed at any side of a block, a device or a deco piece, the left button held
/// sprays the coat picked over what is there (a colour, a second one, a pattern, a stencil, grime, or a glow), and the right button takes
/// the coat off again. It uses nothing up (owner, 21 Dec: "paint guns do NOT need paint ammo to use. They have unlimited usages"). The
/// pick key takes the coat of the side aimed at; what the coat is made of is picked on the tile table. The plating owns its surface and
/// the coat goes over it, so there is no surface to pick here (owner, 13 Nov). Set to panels, it lays a covering on a plated wall, ceiling or
/// floor (carpet too) instead, just as freely (owner, 24 Dec), and leaves the paint there as it is (<see cref="PanelOn"/>).
/// </summary>
public sealed partial class BuildTool
{
    /// <summary>The coat in the gun.</summary>
    public Paint Coat { get; private set; } = Paint.Solid(0xe85d04);

    /// <summary>The colours on the table, a column a hue and a row a tone, each with its name.</summary>
    public static readonly IReadOnlyList<(string Name, uint Colour)> Rack = Array.AsReadOnly(Mixed().ToArray());

    static IEnumerable<(string, uint)> Mixed()
    {
        (string Name, uint Full)[] hues =
        {
            ("Red", 0xc1121f), ("Orange", 0xe85d04), ("Yellow", 0xf4a100), ("Green", 0x3f7d2c), ("Teal", 0x0a9396), ("Blue", 0x1d5fa8), ("Violet", 0x6a4c93), ("Brown", 0x7a4a2a),
        };
        (string Name, uint To, float By)[] tones = { ("Pale ", 0xf4f1e8, 0.65f), ("Light ", 0xf4f1e8, 0.35f), ("", 0, 0f), ("Deep ", 0x1b1b1b, 0.35f), ("Dark ", 0x1b1b1b, 0.65f) };
        (string, uint)[] greys = { ("White", 0xf4f1e8), ("Bone", 0xd8cfb6), ("Grey", 0x8d8d86), ("Slate", 0x2b2d42), ("Black", 0x1b1b1b) };
        for (int i = 0; i < tones.Length; i++)
        {
            foreach (var (name, full) in hues) yield return (tones[i].Name + name, Blend(full, tones[i].To, tones[i].By));
            yield return greys[i];
        }
    }

    static uint Blend(uint a, uint b, float t)
    {
        uint Part(int shift) => (uint)MathF.Round((a >> shift & 255) * (1f - t) + (b >> shift & 255) * t) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    /// <summary>A colour in words: its name on the table, or the name of the table's colour that looks nearest to it.</summary>
    public static string NameOf(uint colour)
    {
        static Oklab Seen(uint c) => Oklab.Of(new Rgb((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f));
        Oklab it = Seen(colour);
        return Rack.MinBy(r => Oklab.Gap(Seen(r.Colour), it)).Name;
    }

    /// <summary>What a coat is, in words: its colour, and whatever is on it.</summary>
    public static string Named(Paint p)
    {
        if (p.IsLamp) return $"{NameOf(p.Lamp.Value.Color)} · {p.Shape} glow";
        var said = new List<string> { NameOf(p.Base) };
        if (p.Pattern != Pattern.None) said.Add(p.Pattern.ToString());
        if (p.Stencil != 0) said.Add(StencilName(p.Stencil));
        if (p.Pattern != Pattern.None || p.Stencil != 0) said.Add($"in {NameOf(p.Accent)}");
        if (p.Grime > 0) said.Add(GrimeNames[p.Grime]);
        return string.Join(" · ", said);
    }

    static readonly string[] GrimeNames = { "Clean", "Dusty", "Grimy", "Filthy" };
    static string StencilName(ushort stencil) => Stencils.NameOf(stencil).Replace('_', ' ');

    /// <summary>The coat as plain paint: a glowing one keeps only its colour.</summary>
    static Paint Unlit(Paint p) => p.IsLamp ? Paint.Solid(p.Lamp.Value.Color) : p;

    /// <summary>What the gun was on at its last tick; null where there was nothing to paint.</summary>
    (Vessel Vessel, DecoPlaced Deco, Int3 Cell, Dir Side, string Name)? _painting;

    /// <summary>The corners, in the world, of what the verdict is about: the ghost of what is about to be placed, or, with the gun in hand, the piece or block it is on; none where there is neither.</summary>
    public IEnumerable<Vector3> NamedCorners(bool gun)
    {
        foreach (var (at, ghost) in _ghosts.Shown().Concat(new[] { _decoGhost, _fieldGhost, _deviceGhost }.Where(g => g is { Visible: true, Mesh: not null }).Select(g => (g.GlobalTransform, g.Mesh.GetAabb())))
                     .Concat(_planGhost.Visible ? _planGhost.Boxes.Select(b => (_planGhost.GlobalTransform, b)) : Array.Empty<(Transform3D, Aabb)>()))
            for (int i = 0; i < 8; i++) yield return at * ghost.GetEndpoint(i);
        if (!gun || _painting is not { } on || !GodotObject.IsInstanceValid(on.Vessel.Drawn)) yield break;
        Transform3D frame;
        Aabb box;
        if (on.Deco != null)
        {
            if (!GodotObject.IsInstanceValid(on.Deco.Node)) yield break;
            (frame, box) = (on.Deco.Node.GlobalTransform, on.Deco.Node.MeshInstance.Mesh.GetAabb());
        }
        else
        {
            Structure s = on.Vessel.Structure;
            if (!s.TryGetBlock(on.Cell, out Int3 anchor, out Block b)) yield break;
            Int3 w = Footprint.WorldSize(s.TypeOf(b), b.Rot);
            Vector3 size = new Vector3(w.X, w.Y, w.Z) * s.Grid.CellSize;
            (frame, box) = (on.Vessel.DrawTransform, new Aabb(s.CentreOf(anchor, b).ToGodot() * s.Grid.CellSize - size / 2f, size));
        }
        for (int i = 0; i < 8; i++) yield return frame * box.GetEndpoint(i);
    }

    /// <summary>One tick of the paint gun: the verdict for the side aimed at; the button held sprays each side it comes to, the other bares it.</summary>
    public void TickPaint(bool spray, bool strip)
    {
        _planGhost.Visible = false;
        _deviceGhost.Visible = false;
        _ghosts.HideGhosts();
        Aim();
        _painting = null;
        if (AimedSide() is not { } on)
        {
            _ghosts.HideOutline();
            Verdict = "PAINT · NOTHING TO PAINT";
            return;
        }
        _painting = on;
        if (Panel != null)
        {
            LayPanel(on, spray, strip);
            return;
        }
        Paint? now = on.Deco != null ? on.Deco.Coats[(int)on.Side] : Building.PaintOf(on.Vessel.Structure, on.Cell, on.Side);
        _ghosts.ShowOutline(on.Vessel.DrawTransform, on.Vessel.Structure, on.Cell, new Color(1f, 1f, 1f, 0.8f));
        Verdict = Seen(on, now);
        if (!spray && !strip) return;
        Paint? want = strip ? null : Coat;
        if (now == want) return;
        if (on.Deco != null) on.Vessel.PaintDeco(on.Deco, on.Side, want);
        else if (Building.PaintFace(on.Vessel.Structure, on.Cell, on.Side, want)) on.Vessel.ApplyEdits();
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, on.Vessel.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(on.Vessel.Structure, on.Cell)), 1.7f, -14f);
    }

    /// <summary>Takes the coat of the side aimed at into the gun. False where there is none.</summary>
    public bool PickCoat()
    {
        Aim();
        if (AimedSide() is not { } on) return false;
        if (Panel != null) return PickPanel(on);
        Paint? now = on.Deco != null ? on.Deco.Coats[(int)on.Side] : Building.PaintOf(on.Vessel.Structure, on.Cell, on.Side);
        if (now is not Paint p) { Said?.Invoke($"{on.Name} · BARE", Tones.Caution); return false; }
        Coat = p;
        return true;
    }

    /// <summary>Turns the stencil a quarter clockwise (a digit always stands); set to panels, the way they lie on a floor or a ceiling.</summary>
    public void TurnStencil()
    {
        if (Panel != null) { PanelTurned = !PanelTurned; return; }
        if (!Coat.IsLamp && Coat.Stencil >= Stencils.First) Coat = Coat with { StencilTurn = (byte)(Coat.StencilTurn + 1 & 3) };
    }

    /// <summary>The side the gun is on: of a deco piece, in the piece's own frame, or of a block or device.</summary>
    (Vessel Vessel, DecoPlaced Deco, Int3 Cell, Dir Side, string Name)? AimedSide()
    {
        // The nearest piece the look meets before the block behind it (a piece has no body of its own for the look to land on).
        (Vessel, DecoPlaced, Int3, Dir, string)? found = null;
        float nearest = _aimDistance + 0.01f;
        Vector3 eye = _survivor.WorldEye(), look = _survivor.WorldLook();
        foreach (Vessel v in Zone.Vessels)
        {
            if (v.IsWreck || v.Decos.Count == 0) continue;
            Vector3 from = v.Body.FromWorld(eye.ToNumerics()).ToGodot(), along = MathX.Unrotate(v.Body.WorldRotation, look.ToNumerics()).ToGodot();
            // (A piece out of the gun's reach is passed over by its own cells: its box is the engine's to give, and slow to ask every piece for each tick.)
            float reach = nearest + 2f * v.Structure.Grid.CellSize;
            foreach (DecoPlaced d in v.Decos)
                if (Near(d) && DecoPaint.Met(d, from, along) is var (distance, side) && distance < nearest)
                {
                    nearest = distance;
                    found = (v, d, d.Cells[0], side, Slice.Places.Decor.Shared.Catalogue.TryGet(d.Piece, out var piece) ? piece.Name : d.Piece);
                }

            bool Near(DecoPlaced d)
            {
                foreach (Int3 c in d.Cells)
                    if (from.DistanceSquaredTo(PhysicsSandbox.Bridges.StructureBridge.CellCenter(v.Structure, c).ToGodot()) < reach * reach) return true;
                return false;
            }
        }
        if (found != null) return found;
        if (!HasTarget || TargetVessel == null || !TargetVessel.Structure.TryGetBlock(TargetCell, out _, out Block b)) return null;
        return (TargetVessel, null, TargetCell, Dirs.Closest(_aimNormal), TargetVessel.Structure.TypeOf(b).Name);
    }

    // ---- The tile table ---------------------------------------------------------------------

    /// <summary>The paint gun's tables: colours, what goes on them, and every stencil.</summary>
    public const string PaintTable = "paint";

    Dictionary<string, Texture2D> _stencilTiles;

    /// <summary>A stencil's mask, white on nothing, for its tile.</summary>
    Texture2D StencilTile(string name)
    {
        if (_stencilTiles == null)
        {
            _stencilTiles = new();
            List<Image> masks = SignSet.MaskPictures(Stencils.Names.Count);
            for (int i = 0; i < masks.Count; i++)
            {
                Image mask = masks[i];
                int n = mask.GetWidth();
                byte[] ink = mask.GetData();
                var white = new byte[n * n * 2];
                for (int k = 0; k < n * n; k++) (white[k * 2], white[k * 2 + 1]) = (255, ink[k]);
                _stencilTiles[Stencils.Names[i]] = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.La8, white));
            }
        }
        return _stencilTiles[name];
    }

    public IReadOnlyList<TilePage> PaintPages()
    {
        const int Page = 45;
        Paint c = Coat, flat = Unlit(c);
        uint colour = c.IsLamp ? c.Lamp.Value.Color : c.Base;
        Tile Swatch(string id, string label, bool lit, Action<Gui, Rect2> draw) => new(id, label, null, null, lit, draw);
        void Chip(Gui g, Rect2 r, uint rgb) => g.Fill(r.Grow(-10), ChunkMesher.Rgb(rgb));
        void Mark(Gui g, Rect2 r, string stencil)
        {
            Chip(g, r, colour);
            if (stencil.Length == 1) g.TextIn(stencil, r, ChunkMesher.Rgb(c.Accent), 56, HorizontalAlignment.Center);
            else g.Image(StencilTile(stencil), r.Grow(-14), ChunkMesher.Rgb(c.Accent));
        }
        void Bands(Gui g, Rect2 r, Pattern p)
        {
            Chip(g, r, colour);
            Rect2 b = r.Grow(-10);
            float s = b.Size.X / 4f;
            Color ink = ChunkMesher.Rgb(c.Accent);
            void Cut(params Vector2[] at) => g.Poly(at.Select(v => b.Position + v * s).ToArray(), ink);
            if (p == Pattern.Stripes) { g.Fill(new Rect2(b.Position + new Vector2(0, s * 1.76f), new Vector2(b.Size.X, s * 1.6f)), ink); g.Fill(new Rect2(b.Position + new Vector2(0, s * 0.8f), new Vector2(b.Size.X, s * 0.48f)), ink); }
            if (p == Pattern.Checker) { g.Fill(new Rect2(b.Position, b.Size / 2f), ink); g.Fill(new Rect2(b.GetCenter(), b.Size / 2f), ink); }
            if (p == Pattern.Hazard) { Cut(new(0, 2), new(2, 0), new(3, 0), new(0, 3)); Cut(new(2, 4), new(4, 2), new(4, 3), new(3, 4)); }
            if (p == Pattern.Chevrons) { Cut(new(0.4f, 0), new(2, 0), new(3.6f, 2), new(2, 2)); Cut(new(2, 2), new(3.6f, 2), new(2, 4), new(0.4f, 4)); }
        }
        void Glow(Gui g, Rect2 r, LampShape shape)
        {
            Rect2 b = r.Grow(-10);
            g.Fill(b, ChunkMesher.Rgb(0x1b1b1b));
            Color lit = ChunkMesher.Rgb(colour);
            if (shape == LampShape.Full) g.Fill(b, lit);
            if (shape == LampShape.Strip) g.Fill(new Rect2(b.Position + new Vector2(0, b.Size.Y * 0.38f), new Vector2(b.Size.X, b.Size.Y * 0.24f)), lit);
            if (shape == LampShape.Panel) g.Fill(b.Grow(-10), lit);
            if (shape == LampShape.Border) g.Outline(b.Grow(-3), lit, 6f);
        }
        var pages = new List<TilePage>
        {
            new("Colour", Rack.Select(k => Swatch($"base:{k.Colour:x6}", k.Name, k.Colour == colour, (g, r) => Chip(g, r, k.Colour))).ToList()),
            new("Second colour", Rack.Select(k => Swatch($"accent:{k.Colour:x6}", k.Name, !c.IsLamp && k.Colour == c.Accent, (g, r) => Chip(g, r, k.Colour))).ToList()),
            new("Finish", Enum.GetValues<Pattern>().Select(p => Swatch($"pattern:{p}", p == Pattern.None ? "Plain" : p.ToString(), !c.IsLamp && c.Pattern == p, (g, r) => Bands(g, r, p)))
                .Concat(GrimeNames.Select((n, i) => Swatch($"grime:{i}", n, !c.IsLamp && c.Grime == i, (g, r) => Chip(g, r, Blend(colour, 0x2a241c, i * 0.22f)))))
                .Concat(Enum.GetValues<LampShape>().Select(l => Swatch($"glow:{l}", l == LampShape.None ? "No glow" : $"{l} glow", l == c.Shape, (g, r) => Glow(g, r, l)))).ToList()),
        };
        Tile Stencil(string name) => Swatch($"stencil:{name}", name.Replace('_', ' '), !c.IsLamp && c.Stencil == (name == "" ? 0 : Stencils.Named(name)), (g, r) => Mark(g, r, name));
        void Paged(string title, IEnumerable<string> names)
        {
            List<string[]> split = names.Chunk(Page).ToList();
            for (int i = 0; i < split.Count; i++) pages.Add(new TilePage(split.Count == 1 ? title : $"{title} {i + 1}", split[i].Select(Stencil).ToList()));
        }
        bool Deck(string n) => n.StartsWith("line_") || n.EndsWith("_main") || n.Contains("_up") || n.Contains("_down");
        Paged("Signs", Stencils.Names.Where(n => !Deck(n) && !n.StartsWith("count_")));
        Paged("Marks", Enumerable.Range(0, 10).Select(i => i.ToString()).Concat(Stencils.Names.Where(n => n.StartsWith("count_"))));
        Paged("Decks", Stencils.Names.Where(Deck));
        // Every stencil page opens with none.
        for (int i = 3; i < pages.Count; i++)
            if (pages[i].Tiles.Count < Page)
                pages[i] = pages[i] with { Tiles = pages[i].Tiles.Append(Swatch("stencil:", "No stencil", !c.IsLamp && c.Stencil == 0, (g, r) => Chip(g, r, colour))).ToList() };
        pages.Add(new TilePage("Panels", PanelTiles(colour)));
        return pages;
    }

    /// <summary>Puts what a tile stands for into the coat.</summary>
    public void PickPaint(string tile)
    {
        string kind = tile[..tile.IndexOf(':')], value = tile[(kind.Length + 1)..];
        Paint flat = Unlit(Coat);
        Panel = kind != "panel" || value == "" ? null : Enum.Parse<LiningKind>(value); // (a coat picked puts the gun back to paint)
        switch (kind)
        {
            case "base" when Paint.TryParseHex(value, out uint c): Coat = Coat.IsLamp ? Paint.Lit(Coat.Shape, Coat.Lamp.Value with { Color = c }) : Coat with { Base = c }; break;
            case "accent" when Paint.TryParseHex(value, out uint c): Coat = flat with { Accent = c }; break;
            case "pattern": Coat = flat with { Pattern = Enum.Parse<Pattern>(value) }; break;
            case "grime": Coat = flat with { Grime = byte.Parse(value) }; break;
            case "glow": Coat = Enum.Parse<LampShape>(value) is var shape && shape == LampShape.None ? flat : Paint.Lit(shape, LightSettings.Make(Coat.IsLamp ? Coat.Lamp.Value.Color : Coat.Base)); break;
            case "stencil": Coat = value == "" ? flat with { Stencil = 0, StencilTurn = 0 } : flat.WithStencil(value, flat.Accent); break;
        }
    }
}
