using System.Collections.Generic;
using DiegeticUi.Theme;
using Godot;

namespace GalHack.Orrery;

/// <summary>
/// The figures over a chart's worlds, kept clear of each other and of the star's bright disc as the eye sees them: the nearest stands
/// where it is, and each one farther off steps up over what it would lie on, with a thin line down to its world.
/// </summary>
public partial class HoloTable
{
    /// <summary>A figure over a world: its label, the world's node, its height over it at rest, how far it is stepped up, m, and its line.</summary>
    sealed class Figure
    {
        public Label3D Label;
        public Node3D World;
        public float Rest;
        public float Up = float.NaN;
        public MeshInstance3D Line;
        public string Measured;
        public Vector2 Half;
    }

    /// <summary>From further than this off nobody reads a figure, and they stay as they stand.</summary>
    const float ReadFrom = 15f;
    /// <summary>Clear air between two figures, m; how quickly one glides to its new height, a second; and the step a line is drawn from, m.</summary>
    const float FigureGap = 0.006f, FigureGlide = 14f, LineFrom = 0.02f;
    /// <summary>The star's disc with the brightest of its glow, in its radii: no figure can be read on it.</summary>
    const float StarGlare = 1.15f;

    readonly List<Figure> _figures = new();
    readonly List<(Figure F, Vector3 At, Rect2 Box)> _seen = new();
    readonly List<Rect2> _taken = new();

    void AddFigure(Label3D label, Node3D world, float rest, Color colour)
    {
        var line = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.002f, 1, 0.002f) },
            MaterialOverride = Holo(colour, 0.7f, body: 1, rim: 0, scan: 0),
            Visible = false,
        };
        world.AddChild(line);
        _figures.Add(new Figure { Label = label, World = world, Rest = rest, Line = line });
    }

    /// <summary>Steps apart the figures that would lie over each other from where the eye is.</summary>
    void KeepApart(float delta)
    {
        if (View.Viewer.Of(this) is not { } eye || eye.GlobalPosition.DistanceSquaredTo(_holo.GlobalPosition) > ReadFrom * ReadFrom) return;
        Transform3D toEye = eye.GlobalTransform.AffineInverse();
        _seen.Clear();
        foreach (Figure f in _figures)
        {
            if (f.Label.Text.Length == 0) { f.Line.Visible = false; continue; }
            if (f.Measured != f.Label.Text)
            {
                f.Measured = f.Label.Text;
                // Its ink with the outline: a figure's own height is about 0.72 of its font's.
                float wide = f.Label.Font.GetStringSize(f.Measured, HorizontalAlignment.Left, -1, f.Label.FontSize).X;
                f.Half = new Vector2(wide + f.Label.OutlineSize, 0.72f * f.Label.FontSize + f.Label.OutlineSize) * f.Label.PixelSize / 2;
            }
            Vector3 at = toEye * f.World.ToGlobal(Vector3.Up * f.Rest); // a figure faces the eye's own plane
            if (at.Z > -0.1f) continue;
            Vector2 half = f.Half + Vector2.One * FigureGap / 2;
            _seen.Add((f, at, new Rect2((new Vector2(at.X, at.Y) - half) / -at.Z, half * 2 / -at.Z)));
        }
        _seen.Sort((a, b) => b.At.Z.CompareTo(a.At.Z));
        _taken.Clear();
        (Vector2 Mid, float R) star = default;
        foreach (var (body, (node, radius, _)) in _bodies)
            if (body.Kind == OrreryKind.Star && toEye * node.GlobalPosition is { Z: < -0.1f } s)
                star = (new Vector2(s.X, s.Y) / -s.Z, radius * StarGlare / -s.Z);
        foreach (var (f, at, box) in _seen)
        {
            Rect2 now = box;
            while (Lies(now, star.Mid, star.R) is { } top) now.Position = new Vector2(now.Position.X, top + 1e-5f); // over this one, it may have come to another
            _taken.Add(now);
            float up = (now.Position.Y - box.Position.Y) * -at.Z;
            f.Up = float.IsNaN(f.Up) ? up : Mathf.Lerp(f.Up, up, 1 - Mathf.Exp(-FigureGlide * delta));
            Vector3 step = f.World.GlobalBasis.Inverse() * (eye.GlobalBasis.Y * f.Up), rest = Vector3.Up * f.Rest;
            f.Label.Position = rest + step;
            f.Line.Visible = f.Up > LineFrom;
            if (!f.Line.Visible) continue;
            // From where the figure stood up to its foot now.
            Vector3 way = step.Normalized();
            float low = -f.Half.Y, high = f.Up - f.Half.Y;
            f.Line.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way)) * Basis.FromScale(new Vector3(1, high - low, 1)), rest + way * (low + high) / 2);
        }
    }

    /// <summary>The top of what a figure's box lies on, a figure set already or the star's disc, or null where it lies on nothing.</summary>
    float? Lies(Rect2 box, Vector2 star, float radius)
    {
        foreach (Rect2 set in _taken)
            if (box.Intersects(set)) return set.End.Y;
        Vector2 near = star.Clamp(box.Position, box.End);
        float aside = near.X - star.X;
        return near.DistanceTo(star) < radius ? star.Y + Mathf.Sqrt(radius * radius - aside * aside) : null;
    }
}
