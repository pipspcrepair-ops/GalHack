using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Player;
using Wildlife;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The healing booth's three looks, greyed (--only=booth): one picture of them in a row from eye height, an adult and a child
/// using each, the cryopod, the teleporter and Life Support beside them; then a sheet a look: its six sides square on and two
/// three-quarter views. Prints what each look seals.
/// </summary>
public partial class GreySheetTest
{
    static readonly string[] BoothNames = { "A  arm station", "B  dispenser", "C  open frame" };

    /// <summary>A child of 1.2 m, in plain clothes.</summary>
    static Species Child()
    {
        Species s = CharacterModel.Sleeper.Copy();
        Figure f = s.Figure = s.Figure.Clone();
        (f.Stage, f.Age, f.Height, f.Dress, f.Padding, f.Build) = (LifeStage.Child, 8f, 1.2f, "shirt", 1f, 0.35f);
        f.Wear.Clear();
        f.Measure();
        return s;
    }

    IEnumerable<int> Booths()
    {
        BlockType booth = _cat.Type("healing-booth");
        for (int k = 0; k < booth.StyleCount; k++)
        {
            BlockType look = booth.Styles[k];
            var cells = Footprint.Cells(Int3.Zero, booth, Orientations.Identity).ToList();
            GD.Print($"booth {look.Look}: {look.Parts.Count} parts, {look.Detail.Count} detail; seals " + string.Join(" | ", Dirs.All.Select(d =>
                $"{d} {cells.Count(c => !Footprint.Contains(booth, c + d.Vec()) && ((look.AirtightCells?[Footprint.CellIndex(booth, c)] ?? look.AirtightFaces) & (1 << (int)d)) != 0)} of {cells.Count(c => !Footprint.Contains(booth, c + d.Vec()))}")));
        }
        var env = _view.GetChildren().OfType<WorldEnvironment>().First().Environment;
        (env.SsaoEnabled, env.SsaoRadius, env.SsaoIntensity, env.AmbientLightEnergy) = (true, 0.25f, 3f, 0.45f);
        _sun.LightEnergy = 0.8f;
        _sun.DirectionalShadowMaxDistance = 14f;
        _sun.ShadowBias = 0.03f;
        _lamp.Visible = false;
        _cam.Projection = Camera3D.ProjectionType.Perspective;
        Species child = Child();

        // The row: each as its user sees it coming up, the adult at it, then the child (from the other side).
        const int High = 800;
        var tops = new List<Image>();
        for (int k = 0; k < 3; k++)
        {
            foreach (int x in Eye(booth, k, 500, High, -52f, BoothNames[k], CharacterModel.Sleeper)) yield return x;
            tops.Add(_shot);
        }
        foreach (var (id, wide) in new[] { ("cryopod", 340), ("teleporter", 600), ("life-support-t1", 340) })
        {
            foreach (int x in Eye(_cat.Type(id), 0, wide, High, -52f, _cat.Type(id).Name, null)) yield return x;
            tops.Add(_shot);
        }
        var lows = new List<Image>();
        for (int k = 0; k < 3; k++)
        {
            foreach (int x in Eye(booth, k, tops.Sum(t => t.GetWidth()) / 3, High, -62f, BoothNames[k] + ", a child of 1.2 m", child, 1.15f)) yield return x;
            lows.Add(_shot);
        }
        Save(Stacked(new List<Image> { Beside(tops), Beside(lows) }), "booth-options.png");

        // Each option alone, from its front and its back; then its six sides.
        var alone = new List<Image>();
        for (int k = 0; k < 3; k++)
        {
            var two = new List<Image>();
            foreach (float turn in new[] { -35f, 145f })
            {
                foreach (int x in Eye(booth, k, SideW * 3, 1100, turn, turn < 0 ? "front" : "back", null, 1.14f)) yield return x;
                two.Add(_shot);
            }
            alone.Add(Beside(two));
        }
        env.SsaoEnabled = false;
        SideStudio();
        for (int k = 0; k < 3; k++)
        {
            _view.Size = new Vector2I(SideW, 1000);
            foreach (int x in SideRow(_cat, booth, BoothNames[k], k, 1000)) yield return x;
            Save(Stacked(new List<Image> { _shot, alone[k] }), $"booth-{"abc"[k]}.png");
        }
    }

    static Image Beside(List<Image> shots)
    {
        var sheet = Image.CreateEmpty(shots.Sum(s => s.GetWidth()), shots.Max(s => s.GetHeight()), false, Image.Format.Rgba8);
        int x = 0;
        foreach (Image s in shots) { sheet.BlitRect(s, new Rect2I(0, 0, s.GetWidth(), s.GetHeight()), new Vector2I(x, 0)); x += s.GetWidth(); }
        return sheet;
    }

    /// <summary>One block on the floor seen from eye height (1.62 m), <paramref name="turn"/> degrees round from its front, someone using it if given, into <see cref="_shot"/>.</summary>
    IEnumerable<int> Eye(BlockType t, int style, int wide, int high, float turn, string title, Species who, float near = 1f)
    {
        var s = new Structure(_cat);
        BlockType look = t.Styles?[style] ?? t;
        var (a, b) = LivingTest.At(s, t, Int3.Zero, Facing(look), style);
        s.Set(a, b);
        Show(s);
        var cells = s.CellsOf(a, b).ToList();
        Vector3 at = new((float)cells.Average(c => c.X), 0.87f, cells.Min(c => c.Z)); // its front cell: a deeper block is no nearer
        if (who != null) { User(who, style); at.Z -= 0.35f; }
        float r = Mathf.DegToRad(turn);
        _view.Size = new Vector2I(wide, high);
        _cam.Fov = 34f;
        Vector3 from = at + new Vector3(MathF.Sin(r), 0f, -MathF.Cos(r)) * (6.4f / near);
        // Lit from its own front (or back), a little from the side seen: both lit, the face more.
        float sun = Mathf.DegToRad((Mathf.Abs(turn) < 90f ? 0f : 180f) - 25f);
        _sun.LookAtFromPosition(new Vector3(MathF.Sin(sun), 0.85f, -MathF.Cos(sun)) * 5f, Vector3.Zero, Vector3.Up);
        from.Y = -0.5f + 1.62f;
        _cam.LookAtFromPosition(from, at, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(Array.Empty<(string, Vector3, bool)>());
        Write(title, new Vector2(wide / 2f, high - 40), 22, centred: true);
        for (int f = 0; f < 6; f++) yield return 0;
        _shot = _view.GetTexture().GetImage();
        _shot.Convert(Image.Format.Rgba8);
    }

    /// <summary>
    /// Someone using an option (its front at world z -0.5, facing -z; sheet (x, y, z) at world (0.5 - x, y - 0.5, 0.5 - z)): A, the right forearm
    /// in the cuff; B, the right forearm laid on the cup (a child's palm); C, a fist on each grip.
    /// </summary>
    void User(Species who, int style)
    {
        var rig = new HumanRig(who);
        bool small = who.Figure.Stage == LifeStage.Child;
        for (int i = 0; i < 60; i++) rig.Drive(new Gesture { Clock = 1f + i / 60f });
        float q = HandMake.Size(who.Figure, 1), side = who.Figure.ShoulderW;
        // Where the body stands, in the sheet's x and z: the arm it uses before the place it goes to.
        (float X, float Z) stand = style switch { 0 => (0.5f - side, small ? 1.2f : 1.3f), 1 => small ? (0.5f - side * 0.8f, 1.28f) : (0.62f - side, 1.2f), _ => (0.5f, small ? 1.26f : 1.4f) };
        // The figure faces -z; turned to the machine its right is the sheet's +x: a sheet point in its own frame.
        Vector3 Own(float x, float y, float z) => new(x - stand.X, y, z - stand.Z);
        Vector3 down = Vector3.Down, ahead = Vector3.Forward;
        switch (style)
        {
            case 0: Sitter.Reach(rig, 1, Own(0.49f, 1.17f, small ? 0.86f : 0.84f), (down + Vector3.Back * 0.4f).Normalized(), down, HandShape.Open); break;
            case 1 when !small: Sitter.Reach(rig, 1, Own(0.377f, 1.0f, 1.04f), new Vector3(0.12f, -0.055f, -0.075f).Normalized(), ahead, HandShape.Open); break;
            case 1: Sitter.Reach(rig, 1, Own(0.5f, 1.085f - 0.07f * q, 0.985f + 0.02f * q), (down + Vector3.Right * 0.3f).Normalized(), ahead, HandShape.Open); break;
            default:
                foreach (int i in new[] { 0, 1 })
                    Sitter.Reach(rig, i, Own(i == 0 ? 0.31f : 0.69f, 1.04f + HandMake.Fist.Z * q, 0.905f + HandMake.Fist.Y * q), (down + (i == 0 ? Vector3.Left : Vector3.Right) * 0.5f).Normalized(), down, HandShape.Fist);
                break;
        }
        var view = new PersonView();
        _stage.AddChild(view);
        view.Build(rig, byPiece: true);
        view.Sync();
        void Grey(Node n) { if (n is MeshInstance3D m) m.MaterialOverride = _grey; foreach (Node c in n.GetChildren()) Grey(c); }
        Grey(view);
        view.Transform = new Transform3D(new Basis(Vector3.Up, MathF.PI), new Vector3(0.5f - stand.X, -0.5f, 0.5f - stand.Z));
    }
}
