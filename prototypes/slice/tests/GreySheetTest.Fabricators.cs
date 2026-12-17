using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The fabricators, greyed (--only=fabricators): every tier of each style in a row at one scale, someone beside each, and the portable
/// one; then a sheet a style: close up from its front and its back, and its six sides square on. Prints what each costs to draw.
/// </summary>
public partial class GreySheetTest
{
    static readonly string[] FabNames = { "A  robot cell", "B  press", "C  carousel" };

    IEnumerable<int> Fabricators()
    {
        BlockType[] tiers = Enumerable.Range(1, 3).Select(i => _cat.Type($"fabricator-t{i}")).ToArray();
        BlockType small = _cat.Type("portable-fabricator");
        foreach (var (t, k) in tiers.SelectMany(t => Enumerable.Range(0, 3).Select(k => (t, k))).Append((small, 0)))
        {
            BlockType look = t.Styles?[k] ?? t;
            GD.Print($"COST {t.Id} {look.Look}: {look.Parts.Count} parts, {look.Detail.Count} detail, {look.Parts.Concat(look.Detail).Sum(p => p.Polygons.Sum(q => q.Points.Length - 2))} triangles; past its box by {look.Parts.Concat(look.Detail).SelectMany(p => p.Polygons).SelectMany(q => q.Points).Max(v => MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z)))) - 0.5f:0.0000}");
        }
        var env = _view.GetChildren().OfType<WorldEnvironment>().First().Environment;
        (env.SsaoEnabled, env.SsaoRadius, env.SsaoIntensity, env.AmbientLightEnergy) = (true, 0.25f, 3f, 0.45f);
        (_sun.LightEnergy, _sun.DirectionalShadowMaxDistance, _sun.ShadowBias) = (0.8f, 24f, 0.03f);
        _lamp.Visible = false;
        _cam.Projection = Camera3D.ProjectionType.Perspective;

        var rows = new List<Image>();
        for (int k = 0; k < 3; k++)
        {
            var row = new List<Image>();
            foreach (BlockType t in tiers)
            {
                foreach (int x in Fab(t, k, 420 + 160 * t.Size.X, 900, -35f, $"{FabNames[k]}, T{t.Size.X - 1}", true, 10.5f, 1.62f, 1.75f)) yield return x;
                row.Add(_shot);
            }
            rows.Add(Beside(row));
        }
        Save(Stacked(rows), "fabricators-options.png");
        var two = new List<Image>();
        foreach (float turn in new[] { -35f, 145f })
        {
            foreach (int x in Fab(small, 0, 1000, 1100, turn, turn < 0 ? "Portable, front" : "Portable, back", turn < 0, 6f, 1.62f, 1f)) yield return x;
            two.Add(_shot);
        }
        Save(Beside(two), "fabricator-portable.png");

        var alone = new List<Image>[3];
        for (int k = 0; k < 3; k++)
        {
            alone[k] = new();
            foreach (BlockType t in new[] { tiers[0], tiers[2] })
            {
                two = new List<Image>();
                foreach (float turn in new[] { -35f, 145f })
                {
                    foreach (int x in Fab(t, k, SideW * 3, 1250, turn, $"T{t.Size.X - 1}, {(turn < 0 ? "front" : "back")}", false, t.Size.X * 2.45f, t.Size.X * 0.85f, t.Size.X * 0.48f)) yield return x;
                    two.Add(_shot);
                }
                alone[k].Add(Beside(two));
            }
        }
        env.SsaoEnabled = false;
        SideStudio();
        for (int k = 0; k <= 3; k++)
        {
            _view.Size = new Vector2I(SideW, 560);
            foreach (int x in SideRow(_cat, k < 3 ? tiers[1] : small, k < 3 ? FabNames[k] + ", T2" : "Portable", k < 3 ? k : 0, 560)) yield return x;
            Save(k < 3 ? Stacked(alone[k].Append(_shot).ToList()) : _shot, k < 3 ? $"fabricator-{"abc"[k]}.png" : "fabricator-portable-sides.png");
        }
    }

    /// <summary>One fabricator on the floor, <paramref name="turn"/> degrees round from its front, from <paramref name="far"/> m off and <paramref name="eye"/> up, looking at <paramref name="at"/> up; someone beside its front.</summary>
    IEnumerable<int> Fab(BlockType t, int style, int wide, int high, float turn, string title, bool who, float far, float eye, float at)
    {
        var s = new Structure(_cat);
        var (a, b) = LivingTest.At(s, t, Int3.Zero, Facing(t.Styles?[style] ?? t), style);
        s.Set(a, b);
        Show(s);
        var cells = s.CellsOf(a, b).ToList();
        Vector3 mid = new((float)cells.Average(c => c.X), -0.5f + at, (float)cells.Average(c => c.Z));
        if (who) Person(new Vector3(cells.Max(c => c.X) + 1f, -0.5f, cells.Min(c => c.Z) - 0.1f));
        float r = Mathf.DegToRad(turn);
        _view.Size = new Vector2I(wide, high);
        _cam.Fov = 34f;
        float sun = Mathf.DegToRad((Mathf.Abs(turn) < 90f ? 0f : 180f) - 25f);
        _sun.LookAtFromPosition(new Vector3(MathF.Sin(sun), 0.85f, -MathF.Cos(sun)) * 5f, Vector3.Zero, Vector3.Up);
        _cam.LookAtFromPosition((mid + new Vector3(MathF.Sin(r), 0f, -MathF.Cos(r)) * far) with { Y = -0.5f + eye }, mid, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(Array.Empty<(string, Vector3, bool)>());
        Write(title, new Vector2(wide / 2f, high - 40), 22, centred: true);
        for (int f = 0; f < 6; f++) yield return 0;
        _shot = _view.GetTexture().GetImage();
        _shot.Convert(Image.Format.Rgba8);
    }
}
