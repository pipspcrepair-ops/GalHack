using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The fabricators (--only=fabricators): the portable one and each tier's, in their own colours, a row from their fronts and a row from
/// their backs at one scale, someone beside each. Prints what each costs to draw.
/// </summary>
public partial class GreySheetTest
{
    static readonly (string Id, string Name)[] Fabs = { ("portable-fabricator", "Portable"), ("fabricator-t1", "T1  press"), ("fabricator-t2", "T2  carousel"), ("fabricator-t3", "T3  robot cell") };

    IEnumerable<int> Fabricators()
    {
        foreach (BlockType t in Fabs.Select(f => _cat.Type(f.Id)))
            GD.Print($"COST {t.Id} {t.Look}: {t.Parts.Count} parts, {t.Detail.Count} detail, {t.Parts.Concat(t.Detail).Sum(p => p.Polygons.Sum(q => q.Points.Length - 2))} triangles");
        (_sun.LightEnergy, _sun.DirectionalShadowMaxDistance, _sun.ShadowBias) = (0.8f, 24f, 0.03f);
        _lamp.Visible = false;
        _cam.Projection = Camera3D.ProjectionType.Perspective;
        var rows = new List<Image>();
        foreach (float turn in new[] { -35f, 145f })
        {
            var row = new List<Image>();
            foreach (var (id, name) in Fabs)
            {
                foreach (int x in Fab(_cat.Type(id), turn, name)) yield return x;
                row.Add(_shot);
            }
            rows.Add(Beside(row));
        }
        Save(Stacked(rows), "fabricators.png");
    }

    /// <summary>One fabricator on the floor, <paramref name="turn"/> degrees round from its front; someone beside its front.</summary>
    IEnumerable<int> Fab(BlockType t, float turn, string title)
    {
        var s = new Structure(_cat);
        var (a, b) = LivingTest.At(s, t, Int3.Zero, Facing(t), 0);
        s.Set(a, b);
        Show(s, greyed: false);
        var cells = s.CellsOf(a, b).ToList();
        Vector3 mid = new((float)cells.Average(c => c.X), 1.25f, (float)cells.Average(c => c.Z));
        if (turn < 0) Person(new Vector3(cells.Max(c => c.X) + 1f, -0.5f, cells.Min(c => c.Z) - 0.1f));
        float r = Mathf.DegToRad(turn);
        _view.Size = new Vector2I(420 + 160 * t.Size.X, 900);
        _cam.Fov = 34f;
        float sun = Mathf.DegToRad((turn < 0 ? 0f : 180f) - 25f);
        _sun.LookAtFromPosition(new Vector3(MathF.Sin(sun), 0.85f, -MathF.Cos(sun)) * 5f, Vector3.Zero, Vector3.Up);
        _cam.LookAtFromPosition((mid + new Vector3(MathF.Sin(r), 0f, -MathF.Cos(r)) * 10.5f) with { Y = 1.12f }, mid, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(Array.Empty<(string, Vector3, bool)>());
        Write(title, new Vector2(_view.Size.X / 2f, 860), 22, centred: true);
        for (int f = 0; f < 6; f++) yield return 0;
        _shot = _view.GetTexture().GetImage();
        _shot.Convert(Image.Format.Rgba8);
    }
}
