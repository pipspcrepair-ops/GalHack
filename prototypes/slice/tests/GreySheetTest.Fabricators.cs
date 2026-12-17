using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The fabricators (--only=fabricators): the portable one and each tier's, in their own colours, a row from their fronts and a row from
/// their backs at one scale, someone beside each. Any devices the same way (--only=tiers:shield,comms): every tier and style of each. The cargo containers (--only=containers): each style's tiers from above, one alone and
/// two stacked, then each style's sides, a row a tier. Prints what each costs to draw.
/// </summary>
public partial class GreySheetTest
{
    static readonly (string Id, string Name)[] Fabs = { ("portable-fabricator", "Portable"), ("fabricator-t1", "T1  press"), ("fabricator-t2", "T2  carousel"), ("fabricator-t3", "T3  robot cell") };

    IEnumerable<int> Fabricators() => InColour(Fabs.Select(f => (_cat.Type(f.Id), 0, f.Name)).ToList(), "fabricators.png", 1.12f);

    /// <summary>Every tier and style of each of these functions, comma separated, in colour: a sheet each.</summary>
    IEnumerable<int> Tiers(string functions)
    {
        foreach (string f in functions.Split(','))
        {
            if (f == "cryopod") // as it stands: shut, open and dead, from its front and round both its sides
            {
                Daylight();
                var shots = new List<Image>();
                foreach (var (state, flags) in PodStates)
                    foreach (float turn in new[] { -35f, 50f })
                    {
                        foreach (int x in Fab(_cat.Types.Skip(1).First(t => t.IsCryopod), 0, turn, state, 4.9f, 2.2f, flags)) yield return x;
                        shots.Add(_shot);
                    }
                Save(Beside(shots), "cryopod-states.png");
                continue;
            }
            var looks = _cat.Types.Where(t => t?.Function == f).OrderBy(Tier).SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => (t, k, $"{(t.Page != null ? t.Name : $"T{Tier(t)}")}{(k > 0 ? $"  style {t.Styles[k].StyleName}" : "")}"))).ToList();
            foreach (int x in InColour(looks, $"tiers-{f}.png", looks.Max(l => l.t.Size.Y) * 0.5f + 2.2f)) yield return x;
        }
    }

    /// <summary>Devices side by side in their own colours, a row from their fronts and a row from their backs at one scale, seen from <paramref name="eye"/> up.</summary>
    IEnumerable<int> InColour(List<(BlockType Type, int Style, string Name)> looks, string file, float eye)
    {
        foreach (var (t, k, _) in looks) Cost(t.Styles?[k] ?? t);
        Daylight();
        float high = MathF.Max(4.9f, looks.Max(l => l.Type.Size.Y) + 1.6f);
        var rows = new List<Image>();
        foreach (float turn in new[] { -35f, 145f })
        {
            var row = new List<Image>();
            foreach (var (t, k, name) in looks)
            {
                foreach (int x in Fab(t, k, turn, name, high, eye)) yield return x;
                row.Add(_shot);
            }
            rows.Add(Beside(row));
        }
        Save(Stacked(rows), file);
    }

    void Daylight()
    {
        (_sun.LightEnergy, _sun.DirectionalShadowMaxDistance, _sun.ShadowBias) = (0.8f, 24f, 0.03f);
        _lamp.Visible = false;
        _cam.Projection = Camera3D.ProjectionType.Perspective;
    }

    static void Cost(BlockType t) =>
        GD.Print($"COST {t.Id} {t.Look}: {t.Parts.Count} parts, {t.Detail.Count} detail, {t.Parts.Concat(t.Detail).Sum(p => p.Polygons.Sum(q => q.Points.Length - 2))} triangles");

    IEnumerable<int> Containers()
    {
        var tiers = Enumerable.Range(1, 4).Select(k => _cat.Type($"container-t{k}")).ToList();
        Daylight();
        var rows = new List<Image>();
        for (int style = 0; style < tiers[0].StyleCount; style++)
        {
            var row = new List<Image>();
            foreach (BlockType t in tiers)
            {
                Cost(t.Styles?[style] ?? t);
                var s = new Structure(_cat);
                // One alone, and behind it two, one on the other.
                foreach (var low in new[] { Int3.Zero, new Int3(-t.Size.X - 1, 0, 0), new Int3(-t.Size.X - 1, t.Size.Y, 0) })
                {
                    var (a, b) = LivingTest.At(s, t, low, Facing(t), style);
                    s.Set(a, b);
                }
                Aabb box = Show(s, greyed: false);
                Vector3 mid = box.GetCenter() with { Y = t.Size.Y * 0.8f };
                _view.Size = new Vector2I(900, 760);
                _cam.Fov = 30f;
                _sun.LookAtFromPosition(new Vector3(0.4f, 1.1f, -0.8f) * 5f, Vector3.Zero, Vector3.Up);
                _cam.LookAtFromPosition(mid + new Vector3(0.45f, 0.75f, -0.85f).Normalized() * box.Size.Length() * 2.1f, mid, Vector3.Up);
                for (int f = 0; f < 2; f++) yield return 0;
                Captions(Array.Empty<(string, Vector3, bool)>());
                Write($"{"ABC"[style]}   T{Tier(t)}", new Vector2(450, 720), 26, centred: true);
                for (int f = 0; f < 6; f++) yield return 0;
                _shot = _view.GetTexture().GetImage();
                _shot.Convert(Image.Format.Rgba8);
                row.Add(_shot);
            }
            rows.Add(Beside(row));
        }
        Save(Stacked(rows), "containers.png");
        SideStudio();
        _view.Size = new Vector2I(SideW, SideH);
        for (int style = 0; style < tiers[0].StyleCount; style++)
        {
            rows.Clear();
            foreach (BlockType t in tiers)
            {
                foreach (int x in SideRow(_cat, t, $"{"ABC"[style]}  T{Tier(t)}", style)) yield return x;
                rows.Add(_shot);
            }
            Save(Stacked(rows), $"containers-{"abc"[style]}.png");
        }
    }

    /// <summary>One device on the floor, <paramref name="turn"/> degrees round from its front; someone beside its front. The picture is <paramref name="high"/> metres and more from top to bottom.</summary>
    IEnumerable<int> Fab(BlockType t, int style, float turn, string title, float high, float eye, BlockFlags flags = BlockFlags.None)
    {
        var s = new Structure(_cat);
        var (a, b) = LivingTest.At(s, t, Int3.Zero, Facing(t.Styles?[style] ?? t), style);
        b.Flags |= flags;
        s.Set(a, b);
        Show(s, greyed: false);
        var cells = s.CellsOf(a, b).ToList();
        Vector3 mid = new((float)cells.Average(c => c.X), high / 2f - 1.2f, (float)cells.Average(c => c.Z));
        if (turn < 0) Person(new Vector3(cells.Max(c => c.X) + 1f, -0.5f, cells.Min(c => c.Z) - 0.1f));
        float r = Mathf.DegToRad(turn);
        _view.Size = new Vector2I(420 + 160 * t.Size.X, 900);
        _cam.Fov = 34f;
        float sun = Mathf.DegToRad((turn < 0 ? 0f : 180f) - 25f);
        _sun.LookAtFromPosition(new Vector3(MathF.Sin(sun), 0.85f, -MathF.Cos(sun)) * 5f, Vector3.Zero, Vector3.Up);
        _cam.LookAtFromPosition((mid + new Vector3(MathF.Sin(r), 0f, -MathF.Cos(r)) * high * 2.15f) with { Y = eye }, mid, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(Array.Empty<(string, Vector3, bool)>());
        Write(title, new Vector2(_view.Size.X / 2f, 860), 22, centred: true);
        for (int f = 0; f < 6; f++) yield return 0;
        _shot = _view.GetTexture().GetImage();
        _shot.Convert(Image.Format.Rgba8);
    }
}
