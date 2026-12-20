using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The spotlights and the lamps, greyed (--only=lights): each spotlight on a wall, close, from before it and from its side, a cone showing
/// the way it aims; the four on a hull's nose, belly, flank and back; and the lamps, today's beside the new ones.
/// </summary>
public partial class GreySheetTest
{
    /// <summary>Which way each spotlight style aims, in its block: it stands on its +z face, its tilt towards -y.</summary>
    static readonly (string Name, Vector3 Aim)[] Aims =
    {
        ("A  straight out", new(0, 0, -1)), ("B  halfway over", new(0, -1, -1)), ("C  along the hull", new(0, -1, 0)), ("D  cornerwise, along the hull", new(-1, -1, -0.5f)),
    };

    static int Turned(Dir back, Dir down) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.NegY) == down);

    static Vector3 World(int rot, Vector3 v) { var q = Orientations.Matrix(rot).Apply(new System.Numerics.Vector3(v.X, v.Y, v.Z)); return new(q.X, q.Y, q.Z); }

    /// <summary>A see-through cone from a lamp the way it shines.</summary>
    void Beam(Vector3 from, Vector3 aim, float length)
    {
        aim = aim.Normalized();
        var cone = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = length * 0.4f, BottomRadius = 0.2f, Height = length, RadialSegments = 32, CapTop = false, CapBottom = false },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.72f, 0.1f, 0.3f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _stage.AddChild(cone);
        Vector3 side = aim.Cross(Mathf.Abs(aim.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        cone.Transform = new Transform3D(new Basis(side, aim, side.Cross(aim)), from + aim * length * 0.5f);
    }

    IEnumerable<int> Lights()
    {
        Daylight();
        _sun.LightEnergy = 0.9f;
        BlockType spot = _cat.Type("spotlight"), light = _cat.Type("light");
        IEnumerable<int> Close(BlockType t, int style, Vector3 eye, Vector3 at, string name, Vector3? aim, int wide = 480, int high = 440)
        {
            var s = new Structure(_cat);
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) s.Set(new Int3(x, y + 1, 1), Building.Make(s, _iron));
            int rot = Turned(Dir.PosZ, Dir.NegY);
            s.Set(new Int3(0, 1, 0), Building.Make(s, t, rot: rot, style: style));
            Cost(t.Styles[style]);
            Show(s);
            if (aim is { } a) Beam(new Vector3(0, 1, 0) + World(rot, a.Normalized()) * 0.35f, World(rot, a), 0.9f);
            _view.Size = new Vector2I(wide, high);
            _cam.Fov = 32f;
            _cam.LookAtFromPosition(at + eye.Normalized() * 3.1f, at, Vector3.Up);
            _sun.LookAtFromPosition(new Vector3(1.2f, 2f, -2f), Vector3.Zero, Vector3.Up);
            for (int f = 0; f < 2; f++) yield return 0;
            Captions(name == null ? new List<(string, Vector3, bool)>() : new List<(string, Vector3, bool)> { (name, at + Vector3.Down * 0.62f, false) });
            for (int f = 0; f < 5; f++) yield return 0;
            _shot = _view.GetTexture().GetImage();
            _shot.Convert(Image.Format.Rgba8);
        }
        var rows = new List<Image>();
        foreach (var (eye, beam) in new[] { (new Vector3(-0.75f, 0.35f, -1f), false), (new Vector3(-1f, 0.12f, -0.25f), true) })
        {
            var row = new List<Image>();
            for (int k = 0; k < 4; k++)
            {
                foreach (int x in Close(spot, k, eye, new Vector3(0, 0.95f, 0), beam ? null : Aims[k].Name, beam ? Aims[k].Aim : null)) yield return x;
                row.Add(_shot);
            }
            rows.Add(Beside(row));
        }
        Save(Above(rows), "greyed-spotlights.png");

        var lamps = new List<Image>();
        foreach (var (k, name) in new[] { (0, "today's A"), (2, "new A, a ribbed panel"), (1, "today's B"), (3, "new B, a caged dome") })
        {
            foreach (int x in Close(light, k, new Vector3(-0.8f, 0.45f, -1f), new Vector3(0, 0.95f, 0.2f), name, null)) yield return x;
            lamps.Add(_shot);
        }
        Save(Beside(lamps), "greyed-lamps.png");

        // On a hull: nose to the left (+x), 7 long, 3 wide, 2 high, 2 m up.
        var hull = new Structure(_cat);
        for (int x = -3; x <= 3; x++) for (int y = 3; y <= 4; y++) for (int z = -1; z <= 1; z++) hull.Set(new Int3(x, y, z), Building.Make(hull, _iron));
        var on = new[]
        {
            (Style: 0, At: new Int3(4, 4, 0), Rot: Turned(Dir.NegX, Dir.NegY), Says: "A on the nose: ahead"),
            (Style: 1, At: new Int3(3, 2, 0), Rot: Turned(Dir.PosY, Dir.PosX), Says: "B under the nose: forward and down"),
            (Style: 1, At: new Int3(-3, 5, 0), Rot: Turned(Dir.NegY, Dir.NegX), Says: "B on top: back and up"),
            (Style: 2, At: new Int3(-2, 4, -2), Rot: Turned(Dir.PosZ, Dir.NegY), Says: "C on the side: straight down"),
            (Style: 3, At: new Int3(0, 4, -2), Rot: Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosZ && World(o, Aims[3].Aim) is { Y: < -0.5f, X: > 0.5f }), Says: "D on the side: forward and down"),
        };
        foreach (var q in on) hull.Set(q.At, Building.Make(hull, spot, rot: q.Rot, style: q.Style));
        Show(hull);
        foreach (var q in on) Beam(new Vector3(q.At.X, q.At.Y, q.At.Z) + World(q.Rot, Aims[q.Style].Aim.Normalized()) * 0.35f, World(q.Rot, Aims[q.Style].Aim), 1.8f);
        Person(new Vector3(-3.5f, -0.5f, -2.5f));
        _view.Size = new Vector2I(W, 900);
        _cam.Fov = 34f;
        Vector3 mid = new(0.4f, 2.6f, -0.5f);
        _cam.LookAtFromPosition(mid + new Vector3(0.35f, 0.02f, -1f).Normalized() * 13.5f, mid, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(on.Select(q => (q.Says, new Vector3(q.At.X, q.At.Y, q.At.Z) + (q.At.Y >= 5 ? Vector3.Up * 1.1f : q.Style == 2 ? new Vector3(0, -2.5f, 0) : q.Style == 3 ? new Vector3(1.1f, -2.1f, 0) : q.Style == 1 ? new Vector3(1.6f, -1.9f, 0) : new Vector3(1.4f, -1f, 0)), false)));
        for (int f = 0; f < 5; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "greyed-spotlights-hull.png");
    }

    static Image Above(List<Image> rows)
    {
        var sheet = Image.CreateEmpty(rows.Max(r => r.GetWidth()), rows.Sum(r => r.GetHeight()), false, Image.Format.Rgba8);
        int y = 0;
        foreach (Image r in rows)
        {
            r.Convert(Image.Format.Rgba8);
            sheet.BlitRect(r, new Rect2I(0, 0, r.GetWidth(), r.GetHeight()), new Vector2I(0, y));
            y += r.GetHeight();
        }
        return sheet;
    }
}
