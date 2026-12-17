using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Every device kind from all six sides (F8 "Every component can be told from any side"; owner, 16 Dec: "we SHOULD be able tell what
/// sort of component block it is, regardless of which side we see"): look A of each at its T2 size (T1, or its smallest, where it
/// has no T2), the kept parts too, greyed and seen square on, a row a kind, three rows a sheet. Left and right are the viewer's,
/// facing its front. Every side is turned to the camera under one light, so none is in shade; a row keeps one scale, its bar 1 m.
/// Then each look that gives its device its sides: a sheet a look, a row a tier, under each side what it shows.
/// </summary>
public partial class GreySheetTest
{
    const int SideW = 426, SideH = 480, SideTop = 56, SideFoot = 34, SideRows = 3;

    /// <summary>The six sides of a block whose front faces -z: each side's way out, and which way is up as it is drawn.</summary>
    static readonly (string Name, Vector3 Out, Vector3 Up)[] SixSides =
    {
        ("front", Vector3.Forward, Vector3.Up), ("back", Vector3.Back, Vector3.Up), ("left", Vector3.Right, Vector3.Up), ("right", Vector3.Left, Vector3.Up),
        ("top, front edge below", Vector3.Up, Vector3.Back), ("bottom, front edge above", Vector3.Down, Vector3.Forward),
    };

    /// <summary>A kind's one row: its line (an id less its tier), or its group (doors, gear); a weapon is a kind of its own.</summary>
    static string KindOf(BlockType t) => t.Group ?? Regex.Replace(t.Id, @"-t\d+$", "");

    /// <summary>Every device kind's block for the sheet, in the catalogue's order: its T2, else its T1, else its smallest.</summary>
    static IEnumerable<BlockType> Kinds(Catalogue cat) => cat.Types.Skip(1).Where(t => !t.IsArmor && t.Living == null && !t.IsPlated)
        .GroupBy(KindOf).OrderBy(g => g.Min(t => t.Index)).Select(g => g.OrderBy(t => Tier(t) == 2 ? 0 : Tier(t) == 1 ? 1 : 2).ThenBy(t => t.Cells).ThenBy(t => t.Index).First());

    /// <summary>
    /// Laid over a side as seen: what lies behind its surroundings is shaded by how deep it lies, and an edge between two depths or
    /// two facings is ruled in a thin line, since relief seen square on has no sides of its own to show.
    /// </summary>
    const string Relieved = @"shader_type spatial;
render_mode unshaded, blend_mul, depth_test_disabled, cull_disabled, shadows_disabled;
uniform sampler2D depths : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D facings : hint_normal_roughness_texture, filter_nearest, repeat_disable;
void vertex() { POSITION = vec4(VERTEX.xy, 1.0, 1.0); }
float raw(vec2 uv, mat4 inv) { vec4 p = inv * vec4(uv * 2.0 - 1.0, texture(depths, uv).r, 1.0); return -p.z / p.w; }
// A hair of light through the seam of two polygons is no hollow: the nearest of a pixel and those across it.
float far(vec2 uv, vec2 px, mat4 inv) {
    vec2 x = vec2(px.x, 0.0), y = vec2(0.0, px.y);
    return min(raw(uv, inv), min(max(raw(uv - x, inv), raw(uv + x, inv)), max(raw(uv - y, inv), raw(uv + y, inv))));
}
void fragment() {
    vec2 px = 1.0 / VIEWPORT_SIZE;
    float here = far(SCREEN_UV, px, INV_PROJECTION_MATRIX), metre = 0.5 * PROJECTION_MATRIX[1][1], sunk = 0.0, line = 0.0;
    vec2 per = vec2(metre * VIEWPORT_SIZE.y / VIEWPORT_SIZE.x, metre);
    for (int i = 0; i < 48; i++) {
        float r = 0.16 * sqrt((float(i) + 0.5) / 48.0), a = float(i) * 2.39996;
        sunk += clamp((here - raw(SCREEN_UV + per * r * vec2(cos(a), sin(a)), INV_PROJECTION_MATRIX)) / 0.1, 0.0, 1.0) / 48.0;
    }
    vec3 facing = texture(facings, SCREEN_UV).xyz * 2.0 - 1.0;
    for (int i = 0; i < 4; i++) {
        vec2 to = px * vec2(float(i == 0) - float(i == 1), float(i == 2) - float(i == 3));
        float there = far(SCREEN_UV + to, px, INV_PROJECTION_MATRIX), other = far(SCREEN_UV - to, px, INV_PROJECTION_MATRIX);
        line = max(line, step(0.006, there - here - max(0.0, here - other))); // a step down, not a slope
        bool whole = raw(SCREEN_UV, INV_PROJECTION_MATRIX) - here < 0.001 && raw(SCREEN_UV + to, INV_PROJECTION_MATRIX) - there < 0.001; // no seam
        if (whole && here < 40.0 && there < 40.0 && other < 40.0 && dot(facing, texture(facings, SCREEN_UV + to).xyz * 2.0 - 1.0) < 0.9
            && dot(facing, texture(facings, SCREEN_UV - to).xyz * 2.0 - 1.0) > 0.9) line = 1.0;
    }
    ALBEDO = vec3(here > 40.0 ? 1.0 : (1.0 - 0.55 * sunk) * (1.0 - 0.6 * line));
}";

    /// <summary>The studio turned for sides seen square on.</summary>
    void SideStudio()
    {
        // The floor away (a block's bottom is seen too), and the sun over the camera's left shoulder, which every side is turned to.
        _floor.Visible = _lamp.Visible = false;
        _view.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // a side turned to the camera stands there at once, never caught part way
        _sun.LookAtFromPosition(new Vector3(-0.55f, 0.95f, 1.1f), Vector3.Zero);
        // Shadows as fine as the relief: the atlas at its largest, hardly biased (and only as deep as the block: SideRow).
        RenderingServer.DirectionalShadowAtlasSetSize(8192, false);
        (_sun.LightEnergy, _sun.ShadowBias, _sun.ShadowNormalBias, _sun.ShadowBlur) = (1f, 0.02f, 0.4f, 1f);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftUltra);
        _cam.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 2f }, MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = Relieved } }, ExtraCullMargin = 1000f });
        _cam.Projection = Camera3D.ProjectionType.Orthogonal;
    }

    IEnumerable<int> Sides()
    {
        SideStudio();
        _view.Size = new Vector2I(SideW, SideH);
        var rows = new List<Image>();
        foreach (BlockType t in Kinds(_cat))
        {
            foreach (int x in SideRow(_cat, t, KindOf(t))) yield return x;
            rows.Add(_shot);
        }
        for (int i = 0; i < rows.Count; i += SideRows) Save(Stacked(rows.Skip(i).Take(SideRows).ToList()), $"sides-{i / SideRows + 1:00}.png");
        foreach (var look in _cat.Types.Skip(1).Where(t => !t.IsArmor).SelectMany(t => (t.Styles ?? new[] { t }).Select((l, k) => (T: t, L: l, K: k))).Where(l => l.L.Sides.Count > 0).GroupBy(l => l.L.Look))
        {
            rows.Clear();
            foreach (var (t, l, k) in look.OrderBy(l => Tier(l.T)))
            {
                foreach (int x in SideRow(_cat, t, $"{l.Look}  T{Tier(t)}", k)) yield return x;
                rows.Add(_shot);
            }
            Save(Stacked(rows), $"look-{look.Key}.png");
        }
    }

    /// <summary>One kind's six sides in a row, into <see cref="_shot"/>.</summary>
    IEnumerable<int> SideRow(Catalogue cat, BlockType t, string title, int style = 0, int SideH = SideH)
    {
        var s = new Structure(cat);
        var (anchor, block) = LivingTest.At(s, t, Int3.Zero, Facing(t.Styles?[style] ?? t));
        block = Building.Make(s, t, rot: block.Rot, style: style);
        BlockType look = t.Styles?[style] ?? t;
        s.Set(anchor, block);
        Aabb box = Show(s);
        var model = _stage.GetChild<Node3D>(0);
        var cells = s.CellsOf(anchor, block).Select(c => new Aabb(new Vector3(c.X, c.Y, c.Z) - Vector3.One * 0.5f, Vector3.One)).Aggregate((a, b) => a.Merge(b));
        Vector3 size = cells.Size;
        float across = MathF.Max(size.X, size.Z), tall = MathF.Max(size.Y, size.Z);
        float ppm = MathF.Min(MathF.Min((SideW - 28) / across, (SideH - SideTop - SideFoot - 8) / tall), 330f);
        var row = Image.CreateEmpty(SideW * SixSides.Length, SideH, false, Image.Format.Rgba8);
        for (int i = 0; i < SixSides.Length; i++)
        {
            var (side, facing, up) = SixSides[i];
            var turn = new Basis(up.Cross(facing), up, facing).Transposed(); // the side to the camera (+z), its up to the screen's
            model.Transform = new Transform3D(turn, -(turn * cells.GetCenter()));
            _cam.Size = SideH / ppm;
            float deep = MathF.Abs(facing.Dot(size)); // the camera half a metre off the near face, the shadows to just past the far one
            _cam.Position = new Vector3(0, (SideTop - SideFoot) * 0.5f / ppm, deep * 0.5f + 0.5f);
            _sun.DirectionalShadowMaxDistance = deep + 0.6f;
            _cam.Basis = Basis.Identity;
            Captions(Array.Empty<(string, Vector3, bool)>());
            string shows = look.Sides.GetValueOrDefault(Orientations.ToLocal(block.Rot, Dirs.Closest(new System.Numerics.Vector3(facing.X, facing.Y, facing.Z))));
            Write(shows == null ? side : $"{side.Split(',')[0]}: {shows}", new Vector2(SideW / 2f, SideH - SideFoot + 4), 16, centred: true);
            if (i == 0)
            {
                Write($"{title}   {size.X:0} x {size.Y:0} x {size.Z:0} m", new Vector2(12, 4), 21);
                _ui.AddChild(new ColorRect { Position = new Vector2(12, 42), Size = new Vector2(MathF.Min(ppm, SideW - 60), 3), Color = new Color(0.08f, 0.08f, 0.1f) });
                Write("1 m", new Vector2(18 + MathF.Min(ppm, SideW - 60), 32), 14);
            }
            for (int f = 0; f < 5; f++) yield return 0;
            Image shot = _view.GetTexture().GetImage();
            shot.Convert(Image.Format.Rgba8);
            row.BlitRect(shot, new Rect2I(0, 0, SideW, SideH), new Vector2I(i * SideW, 0));
            if (i > 0) row.FillRect(new Rect2I(i * SideW, SideTop, 1, SideH - SideTop), new Color(0.62f, 0.62f, 0.64f));
        }
        _shot = row;
    }

    /// <summary>Rows one under another, a rule between them.</summary>
    static Image Stacked(List<Image> rows)
    {
        var sheet = Image.CreateEmpty(rows.Max(r => r.GetWidth()), rows.Sum(r => r.GetHeight()), false, Image.Format.Rgba8);
        int y = 0;
        foreach (Image r in rows)
        {
            sheet.BlitRect(r, new Rect2I(0, 0, r.GetWidth(), r.GetHeight()), new Vector2I(0, y));
            if (y > 0) sheet.FillRect(new Rect2I(0, y, sheet.GetWidth(), 2), new Color(0.35f, 0.35f, 0.38f));
            y += r.GetHeight();
        }
        return sheet;
    }
}
