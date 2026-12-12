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
/// With --close=id,id --name=NAME it makes one sheet NAME.png instead: each named shape greyed, close up, from two sides.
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
    string[] _close;

    /// <summary>Where the camera looks from, toward the shape: the sheets' view (the front, -z, and the right), and the other side's.</summary>
    static readonly Vector3[] Views = { new(0.75f, 0.7f, -0.9f), new(-0.9f, 0.8f, 0.55f) };

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--dir=")) _dir = a[6..];
            else if (a.StartsWith("--close=")) _close = a[8..].Split(',');
            else if (a.StartsWith("--name=")) _name = a[7..];
        System.IO.Directory.CreateDirectory(_dir);
        Boot.ResourceMount.Mount();
        Build();
        _run = (_close != null ? Close() : Run()).GetEnumerator();
    }

    public override void _Process(double delta)
    {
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

    /// <summary>The named shapes close up, greyed, a row each: from the sheets' side and from the other.</summary>
    IEnumerable<int> Close()
    {
        Catalogue cat = GameData.Shared.Catalogue;
        BlockType steel = cat.Type("iron-plated");
        var sheet = Image.CreateEmpty(Cell * Views.Length, Cell * _close.Length, false, Image.Format.Rgba8);
        _camera.Size = 1.9f;
        for (int i = 0; i < _close.Length; i++)
        {
            var s = new Structure(cat);
            s.Set(new Int3(0, 0, 0), Building.Make(s, steel));
            s.Set(new Int3(0, 1, 0), Building.Make(s, steel, cat.Shape(_close[i]), Orientations.Identity));
            _label.Text = _close[i];
            Show(s, true);
            for (int v = 0; v < Views.Length; v++)
            {
                _camera.LookAtFromPosition(new Vector3(0, 1, 0) + Views[v].Normalized() * 30f, new Vector3(0, 0.8f, 0));
                for (int f = 0; f < 4; f++) yield return 0;
                Image shot = _view.GetTexture().GetImage();
                shot.Convert(Image.Format.Rgba8);
                sheet.BlitRect(shot, new Rect2I(0, 0, Cell, Cell), new Vector2I(v * Cell, i * Cell));
            }
        }
        string file = System.IO.Path.Combine(_dir, $"{_name}.png");
        GD.Print(sheet.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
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
        var sun = new DirectionalLight3D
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

    void Show(Structure s, bool greyed)
    {
        _model?.QueueFree();
        _model = new Node3D { Name = "Model" };
        var data = new ChunkMeshData();
        var flat = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.63f, 0.65f), Roughness = 0.85f };
        foreach (Int3 chunk in s.Chunks.Keys)
        {
            ChunkMesher.Build(s, chunk, data);
            _model.AddChild(new MeshInstance3D { Mesh = ChunkMesher.ToMesh(data), MaterialOverride = greyed ? flat : null });
        }
        _view.AddChild(_model);
    }
}
