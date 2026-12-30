using System;
using System.Linq;
using GalHack.Orrery;
using Godot;
using PlanetSurface.Skies;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>What LivingTest (a bridge on a base) and WarpTest (a table in orbit) both prove of a holo-table.</summary>
public static class HoloTableChecks
{
    /// <summary>
    /// The table shows the system the sky shows, at the sky's time: every body the table has, its world at the bearing round the
    /// star the system puts it at on the sky's day (its distance on the table's own scale), and you where the warp counts you.
    /// </summary>
    public static void MatchesSky(Game.Game game, HoloTable table, string where)
    {
        StarSystem model = game.Surface.Planet.StarSystem;
        double days = game.Surface.Sky.Days;
        var round = table.Map.Bodies.Where(b => b.Parent == null && b.Kind is not (OrreryKind.Star or OrreryKind.Belt)).ToList();
        static double Bearing(double x, double z) => Math.Atan2(z, x) * 180.0 / Math.PI;
        static double Off(double a, double b) => Math.Abs((a - b + 540.0) % 360.0 - 180.0);
        double worst = round.Count == 0 ? 999 : round.Max(b =>
        {
            D3 p = model.Position((Orbiter)b.Key, days);
            var w = table.Map.Where(b);
            return Off(Bearing(w.X, w.Z), Bearing(p.X, p.Z));
        });
        int bodies = model.Bodies.Count(o => o.Parent != null);
        Check(table.Map.Bodies.Count(b => b.Kind != OrreryKind.Star) == bodies && worst < 0.5 && Math.Abs(game.DaysIn(model) - days) < 1e-6,
            $"{where}: the table shows the sky's system ({bodies} bodies) on the sky's day {days:0.000}, each world at its bearing round the star (worst {worst:0.00}°)");
        D3 here = game.Spaceflight.HereInSystem();
        var you = table.Map.You;
        Check(you is { } y && Off(Bearing(y.At.X, y.At.Z), Bearing(here.X, here.Z)) < 0.5,
            $"{where}: you are shown where the warp counts you from ({(you is { } u ? $"{Bearing(u.At.X, u.At.Z):0.0}°" : "none")}, the system's {Bearing(here.X, here.Z):0.0}°)");
    }

    /// <summary>The distances a chart shows now, each with the world's node it stands over.</summary>
    static System.Collections.Generic.List<(Label3D Label, Node3D World)> Shown(HoloTable table) =>
        table.FindChildren("*", nameof(Label3D), true, false).OfType<Label3D>()
            .Where(l => l.IsVisibleInTree() && l.Text.Length > 0 && l.GetParent() is Node3D).Select(l => (l, l.GetParent<Node3D>())).ToList();

    /// <summary>The distances a chart shows, each figure's box as <paramref name="eye"/> sees it (across and up, over the way off).</summary>
    static System.Collections.Generic.List<(string Text, Rect2 Box)> Seen(HoloTable table, Camera3D eye) => Shown(table).Select(s =>
    {
        Vector3 at = eye.GlobalTransform.AffineInverse() * s.Label.GlobalPosition; // it faces the eye's own plane
        var half = new Vector2(s.Label.Font.GetStringSize(s.Label.Text, HorizontalAlignment.Left, -1, s.Label.FontSize).X, 0.7f * s.Label.FontSize) * s.Label.PixelSize / 2;
        return (s.Label.Text, new Rect2((new Vector2(at.X, at.Y) - half) / -at.Z, half * 2 / -at.Z));
    }).ToList();

    /// <summary>A distance whose figure lies over the star's own disc as <paramref name="eye"/> sees them, or null.</summary>
    public static string OnStar(HoloTable table, Camera3D eye)
    {
        OrreryBody star = table.Map.Bodies.First(b => b.Kind == OrreryKind.Star);
        Vector3 at = eye.GlobalTransform.AffineInverse() * table.Shown(star);
        Vector2 mid = new Vector2(at.X, at.Y) / -at.Z;
        foreach (var (text, box) in Seen(table, eye))
            if (mid.DistanceTo(mid.Clamp(box.Position, box.End)) < star.Radius / -at.Z) return $"{text} on the star";
        return null;
    }

    /// <summary>Two of the chart's distances whose figures lie over each other as <paramref name="eye"/> sees them, or null.</summary>
    public static string Crossed(HoloTable table, Camera3D eye)
    {
        var seen = Seen(table, eye);
        for (int i = 0; i < seen.Count; i++)
            for (int j = 0; j < i; j++)
                if (seen[i].Box.Intersects(seen[j].Box)) return $"{seen[i].Text} over {seen[j].Text}, {seen.Count} shown";
        return null;
    }

    /// <summary>What is wrong with the distances over the worlds round the star (one without, or one far from its world), or null.</summary>
    public static string Missing(HoloTable table)
    {
        var shown = Shown(table);
        foreach (OrreryBody b in table.Map.Bodies.Where(b => b.Parent == null && b.Kind is not (OrreryKind.Star or OrreryKind.Belt)))
        {
            var own = shown.Where(s => s.World.GlobalPosition.DistanceTo(table.Shown(b)) < 0.001f).Select(s => s.Label).FirstOrDefault();
            if (own == null) return $"a world at {table.Map.Label(b)} shows none";
            if (own.Text != table.Map.Label(b) || own.GlobalPosition.DistanceTo(table.Shown(b)) > 0.45f)
                return $"a world at {table.Map.Label(b)} shows {own.Text}, {own.GlobalPosition.DistanceTo(table.Shown(b)):0.00} m off";
        }
        return null;
    }

    /// <summary>The worlds of the table the sky draws now (ones the visor can mark), the largest seen first.</summary>
    public static System.Collections.Generic.IEnumerable<OrreryBody> DrawnAll(Game.Game game, HoloTable table)
    {
        var drawn = game.Zone is Orbit.OrbitZone o && o.Space != null ? o.Space.Drawn : game.Surface.Sky.Drawn;
        return drawn.Select(d => table.Map.Bodies.FirstOrDefault(b => b.Key == d.Body)).Where(b => b != null && b.Kind != OrreryKind.Belt);
    }

    /// <summary>A world of the table the sky draws now, the largest seen.</summary>
    public static OrreryBody Drawn(Game.Game game, HoloTable table) => DrawnAll(game, table).FirstOrDefault();

    /// <summary>The pick: the map's one target is the world picked, and the visor marks it where the sky draws it.</summary>
    public static void Picked(Game.Game game, OrreryBody body, string where)
    {
        var target = game.Spaceflight.Target;
        Check(target?.Body == body.Key && game.Spaceflight.TargetDirection is not null,
            $"{where}: the world picked at the table is the map's jump target ({target?.Body?.Name ?? "none"}) and the visor marks it ({(game.Spaceflight.TargetDirection is { } d ? $"{d.X:0.00}, {d.Y:0.00}, {d.Z:0.00}" : "unmarked")})");
    }
}
