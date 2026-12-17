using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Game;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The shape library on contact sheets, a sheet per family: each shape placed on a little iron-plated deck, as it stands
/// unturned (slopes rise away from the viewer's left), labelled with its id; greyed (the form alone) and plated (its
/// iron plating's look, the game's own materials). Run windowed:
///   godot-q.ps1 -Console --path prototypes/slice res://tests/ShapeSheet.tscn -After --dir=PATH
/// With --close=id,id --name=NAME it makes one sheet NAME.png instead: each named shape greyed, close up, from two sides;
/// with --types=id,id --name=NAME the same for block types (a device's tiers side by side), as built. With --grid as well, the
/// types (an id or "id/style") on one sheet in rows, each alone from its own front three-quarters, as built and lit from the
/// front; with --moving, each twice (a part that spins up and down, its input held and up to speed), at times its own motion picks (a slide at both ends of its stroke, a spin 0.2 rad on
/// at its slowest piece, a pulse at its brightest and dimmest; a turret level, then swung round with its barrels up), and a third panel of what changed between the two, so what moves shows moving;
/// with --muzzles, each close up on its bores' mouths, from ahead.
/// </summary>
public partial class ShapeSheet : Node
{
    const int Cell = 300, Cols = 6;

    SubViewport _view;
    Camera3D _camera;
    Label _label;
    Node3D _model;
    IEnumerator<int> _run;
    string _dir = ".", _name = "close";
    string[] _close, _types;
    bool _grid, _muzzles;
    bool _moving;
    /// <summary>The shown structure while its part spins (<see cref="Spooling"/>): ticked each frame, its clock set on the model.</summary>
    Structure _spinning;
    DirectionalLight3D _sun;

    /// <summary>Where the camera looks from, toward the shape: the sheets' view (the front, -z, and the right), and the other side's.</summary>
    static readonly Vector3[] Views = { new(0.75f, 0.7f, -0.9f), new(-0.9f, 0.8f, 0.55f) };

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--dir=")) _dir = a[6..];
            else if (a.StartsWith("--close=")) _close = a[8..].Split(',');
            else if (a.StartsWith("--types=")) _types = a[8..].Split(',');
            else if (a == "--grid") _grid = true;
            else if (a == "--moving") _moving = true;
            else if (a == "--muzzles") _muzzles = true;
            else if (a.StartsWith("--name=")) _name = a[7..];
        System.IO.Directory.CreateDirectory(_dir);
        Boot.ResourceMount.Mount();
        Build();
        _run = (_close != null ? Close(_close, false) : _types != null ? _grid ? Grid(_types) : Close(_types, true) : Run()).GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (_spinning != null)
        {
            _spinning.TickSpools((float)delta);
            float clock = (float)_spinning.SpoolAt(Int3.Zero).Clock;
            foreach (MeshInstance3D m in _model.GetChildren().OfType<MeshInstance3D>()) m.SetInstanceShaderParameter("spool_clock", clock);
        }
        if (_run.MoveNext()) return;
        SetProcess(false);
        GetTree().Quit();
    }

    IEnumerable<int> Run()
    {
        Catalogue cat = GameData.Shared.Catalogue;
        BlockType steel = cat.Type("iron-plated");
        foreach (ShapeFamily family in cat.ShapeFamilies)
        {
            int rows = (family.Shapes.Count + Cols - 1) / Cols;
            var grey = Image.CreateEmpty(Cell * Cols, Cell * rows, false, Image.Format.Rgba8);
            var plated = Image.CreateEmpty(Cell * Cols, Cell * rows, false, Image.Format.Rgba8);
            grey.Fill(new Color(0.16f, 0.17f, 0.19f));
            plated.Fill(new Color(0.16f, 0.17f, 0.19f));
            for (int i = 0; i < family.Shapes.Count; i++)
            {
                ShapeDef shape = family.Shapes[i];
                var s = new Structure(cat);
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++) s.Set(new Int3(x, 0, z), Building.Make(s, steel));
                s.Set(new Int3(0, 1, 0), Building.Make(s, steel, shape, Orientations.Identity));
                _label.Text = shape.Id;
                foreach (bool greyed in new[] { true, false })
                {
                    Show(s, greyed);
                    for (int f = 0; f < 4; f++) yield return 0;
                    Image shot = _view.GetTexture().GetImage();
                    shot.Convert(Image.Format.Rgba8);
                    (greyed ? grey : plated).BlitRect(shot, new Rect2I(0, 0, Cell, Cell), new Vector2I(i % Cols * Cell, i / Cols * Cell));
                }
            }
            foreach (var (image, look) in new[] { (grey, "grey"), (plated, "plated") })
            {
                string file = System.IO.Path.Combine(_dir, $"{family.Id}-{look}.png");
                GD.Print(image.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
            }
            GD.Print($"{family.Name}: {string.Join(", ", family.Shapes.Select(x => x.Id))}");
        }
    }

    /// <summary>
    /// The named shapes (greyed, on a block) or block types (as built, alone, framed to their size) close up: a column each,
    /// a row from the sheets' side and one from the other.
    /// </summary>
    IEnumerable<int> Close(string[] ids, bool types)
    {
        Catalogue cat = GameData.Shared.Catalogue;
        BlockType steel = cat.Type("iron-plated");
        var sheet = Image.CreateEmpty(Cell * ids.Length, Cell * Views.Length, false, Image.Format.Rgba8);
        for (int i = 0; i < ids.Length; i++)
        {
            var s = new Structure(cat);
            if (types) s.Set(Int3.Zero, Building.Make(s, cat.Type(ids[i])));
            else
            {
                s.Set(new Int3(0, 0, 0), Building.Make(s, steel));
                s.Set(new Int3(0, 1, 0), Building.Make(s, steel, cat.Shape(ids[i]), Orientations.Identity));
            }
            _label.Text = ids[i];
            Aabb box = Show(s, !types);
            Vector3 middle = types ? box.GetCenter() : new(0, 0.8f, 0);
            _camera.Size = types ? box.Size.Length() : 1.9f;
            for (int v = 0; v < Views.Length; v++)
            {
                _camera.LookAtFromPosition(middle + Views[v].Normalized() * 30f, middle);
                for (int f = 0; f < 4; f++) yield return 0;
                Image shot = _view.GetTexture().GetImage();
                shot.Convert(Image.Format.Rgba8);
                sheet.BlitRect(shot, new Rect2I(0, 0, Cell, Cell), new Vector2I(i * Cell, v * Cell));
            }
        }
        string file = System.IO.Path.Combine(_dir, $"{_name}.png");
        GD.Print(sheet.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }

    /// <summary>The types on one sheet, each from its own front three-quarters (a style's front, the sheet's -z when it names none).</summary>
    IEnumerable<int> Grid(string[] ids)
    {
        Catalogue cat = GameData.Shared.Catalogue;
        int per = _moving ? 3 : 1, shots = ids.Length * per, cols = _moving ? 6 : System.Math.Min(8, shots), rows = (shots + cols - 1) / cols;
        var sheet = Image.CreateEmpty(Cell * cols, Cell * rows, false, Image.Format.Rgba8);
        sheet.Fill(new Color(0.16f, 0.17f, 0.19f));
        for (int i = 0; i < ids.Length; i++)
        {
            if (!cat.TryGetStyled(ids[i], out BlockType t, out int style)) (t, style) = (cat.Type(ids[i]), 0);
            var s = new Structure(cat);
            s.Set(Int3.Zero, Building.Make(s, t, style: style));
            BlockType look = s.LookOf(s.Get(Int3.Zero));
            Aabb box = Show(s, false);
            Vector3 middle = box.GetCenter(), n = MeshBuffers.ToGodot((look.Front ?? Dir.NegZ).Normal());
            Vector3 up = Mathf.Abs(n.Y) > 0.5f ? new Vector3(0, 0, -1) : Vector3.Up, side = n.Cross(up);
            Vector3 view = (n * 0.9f + side * 0.75f + up * 0.7f).Normalized();
            _camera.Size = box.Size.Length() * 0.9f;
            if (_muzzles && Bores.Of(look) is { Count: > 0 } bores)
            {
                Block b = s.Get(Int3.Zero);
                Vector3 Mouth(Part p) => MeshBuffers.ToGodot(s.PointOf(Int3.Zero, b, p.Mouth.Value) * s.Grid.CellSize); // (the model stands at the origin)
                var mouths = bores.Select(Mouth).ToList();
                middle = mouths.Aggregate(Vector3.Zero, (a, m) => a + m) / mouths.Count;
                _camera.Size = mouths.Max(m => m.DistanceTo(middle)) * 2.4f + 0.45f;
                view = (n * 1.2f + side * 0.45f + up * 0.35f).Normalized();
            }
            _camera.LookAtFromPosition(middle + view * 30f, middle, up);
            _sun.LookAtFromPosition(middle + (n + up * 1.4f - side * 0.6f).Normalized() * 20f, middle, Mathf.Abs(n.Y) > 0.5f ? Vector3.Back : Vector3.Up);
            for (int w = 0; w < 6; w++) yield return 0;
            // A part whose pieces spin up and down: its input held, and up to speed first.
            if (_moving && s.SpoolAt(Int3.Zero) is Spooling spin)
            {
                spin.Input = true;
                _spinning = s;
                for (double until = BlockMaterials.LampClock + spin.Spool.Up + 0.2; BlockMaterials.LampClock < until;) yield return 0;
            }
            var (wait, gap) = _moving ? Timing(look) : (0.0, 0.0);
            double start = BlockMaterials.LampClock + wait;
            var shot = new Image[2];
            for (int f = 0; f < (_moving ? 2 : 1); f++)
            {
                // On the clock the shader moves by; one label on both frames, so the difference panel shows only what moved.
                _label.Text = _moving ? $"{ids[i]}  t, t + {gap:F2} s" : ids[i];
                // A turret: level on its zero bearing, then swung round and its barrels at their highest.
                if (_moving && Aiming.Of(look) is Aiming aim)
                {
                    var (yaw, pitch) = f == 0 ? (0f, 0f) : (2.2f, aim.Most);
                    foreach (MeshInstance3D m in _model.GetChildren().OfType<MeshInstance3D>())
                    {
                        m.SetInstanceShaderParameter("aim_yaw", yaw);
                        m.SetInstanceShaderParameter("aim_pitch", pitch);
                    }
                    _label.Text = $"{ids[i]} yaw 126° pitch {Mathf.RadToDeg(aim.Most):F0}°"; // (short enough for the cell)
                }
                while (BlockMaterials.LampClock < start + f * gap) yield return 0;
                yield return 0;
                shot[f] = _view.GetTexture().GetImage();
                shot[f].Convert(Image.Format.Rgba8);
                int k = i * per + f;
                sheet.BlitRect(shot[f], new Rect2I(0, 0, Cell, Cell), new Vector2I(k % cols * Cell, k / cols * Cell));
            }
            _spinning = null;
            if (!_moving) continue;
            // What changed between the two, four times as bright on black: nothing moved, nothing shows.
            var diff = Image.CreateEmpty(Cell, Cell, false, Image.Format.Rgba8);
            int changed = 0;
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    Color a = shot[0].GetPixel(x, y), b = shot[1].GetPixel(x, y);
                    float d = Mathf.Min(1f, 4f * (Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B)) / 3f);
                    if (d > 0.1f && y > 30) changed++;
                    diff.SetPixel(x, y, new Color(d, d * 0.9f, d * 0.5f));
                }
            int at = i * per + 2;
            sheet.BlitRect(diff, new Rect2I(0, 0, Cell, Cell), new Vector2I(at % cols * Cell, at / cols * Cell));
            GD.Print($"moving {ids[i]}: {changed} pixels changed over {gap:F2} s");
        }
        string file = System.IO.Path.Combine(_dir, $"{_name}.png");
        GD.Print(sheet.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }

    /// <summary>
    /// When to shoot a moving type, from now, and how far apart: a slide at the two ends of its stroke; else a spin 0.2 rad on at
    /// its slowest piece; else a pulse at its brightest and dimmest.
    /// </summary>
    static (double Wait, double Gap) Timing(BlockType t)
    {
        var motions = t.Parts.Concat(t.Detail).Select(p => p.Motion).OfType<PartMotion>().ToList();
        if (motions.FirstOrDefault(m => m.Kind == MotionKind.Slide) is { Kind: MotionKind.Slide } slide)
        {
            // sin(rate t + phase) at 1: one end; half a turn on, the other.
            double now = slide.Rate * BlockMaterials.LampClock + slide.Phase, to = Mathf.Pi / 2 - now % Mathf.Tau;
            while (to < 0.05) to += Mathf.Tau;
            return (to / slide.Rate, Mathf.Pi / slide.Rate);
        }
        var spins = motions.Where(m => m.Kind == MotionKind.Spin).ToList();
        if (spins.Count > 0) return (0, 0.2 / spins.Min(m => m.Rate));
        // A pulse (the slowest): at its brightest, then half its period on, its dimmest, as the mesher seeds the block's glow at the origin.
        float speed = t.Parts.Concat(t.Detail).Where(p => p.Finish?.Anim == LightAnim.Pulse).Select(p => p.Finish.Speed).DefaultIfEmpty(1f).Min();
        var glow = LightSettings.Make(0xffffff, LightAnim.Pulse, speed, (int)(ChunkMesher.FaceSeed(Int3.Zero, Dir.PosY) & 127));
        double clock = BlockMaterials.LampClock, period = 1.0 / glow.Speed;
        double peak = Enumerable.Range(0, 64).Select(k => 0.05 + period * k / 64).OrderByDescending(w => glow.Intensity(clock + w)).First();
        return (peak, period / 2);
    }

    void Build()
    {
        _view = new SubViewport { Size = new Vector2I(Cell, Cell), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
        AddChild(_view);
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.16f, 0.17f, 0.19f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.72f, 0.75f, 0.82f), AmbientLightEnergy = 0.7f,
            },
        });
        // The camera stands 30 m off: its shadow map spans just that far, one split, so its texels are small on the shape (no jagged shadow edges).
        var sun = _sun = new DirectionalLight3D
        {
            LightEnergy = 1.25f, ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 34f,
        };
        _view.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-3, 6, 4), Vector3.Zero);
        var fill = new DirectionalLight3D { LightEnergy = 0.35f, LightColor = new Color(0.6f, 0.75f, 1f) };
        _view.AddChild(fill);
        fill.LookAtFromPosition(new Vector3(4, 1, -3), Vector3.Zero);
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 3.4f, Current = true, Near = 0.5f, Far = 100f };
        _view.AddChild(_camera);
        // Seen from the front (-z) and the right, a little from above: a slope's ramp and its side both show.
        _camera.LookAtFromPosition(new Vector3(0, 1, 0) + Views[0].Normalized() * 30f, new Vector3(0, 0.75f, 0));
        _label = new Label { Position = new Vector2(8, 6) };
        _label.AddThemeFontSizeOverride("font_size", 18);
        _view.AddChild(_label);
    }

    /// <summary>Builds the structure's model, greyed or as built; returns its bounds.</summary>
    Aabb Show(Structure s, bool greyed)
    {
        _model?.QueueFree();
        (_model, Aabb box) = Model(s, greyed ? new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.63f, 0.65f), Roughness = 0.85f } : null);
        _view.AddChild(_model);
        return box;
    }

    /// <summary>
    /// A structure's model as the game meshes it (<see cref="ChunkMesher"/>), at the origin: as built, or with <paramref name="over"/>
    /// laid over every surface (a greyed sheet's one matte material: no glow, no animation); and its bounds.
    /// </summary>
    internal static (Node3D Model, Aabb Box) Model(Structure s, Material over)
    {
        var model = new Node3D { Name = "Model" };
        var data = new ChunkMeshData();
        Aabb? box = null;
        foreach (Int3 chunk in s.Chunks.Keys)
        {
            ChunkMesher.Build(s, chunk, data);
            if (ChunkMesher.ToMesh(data) is not ArrayMesh built) continue;
            var mesh = new MeshInstance3D { Mesh = built, MaterialOverride = over };
            foreach (MeshBuffers own in data.Own.Values) BlockMaterials.SetAim(mesh, own.Aim);
            model.AddChild(mesh);
            box = box?.Merge(mesh.GetAabb()) ?? mesh.GetAabb();
        }
        return (model, box ?? new Aabb());
    }
}
