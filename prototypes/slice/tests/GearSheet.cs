using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The landing gear's three sizes on one contact sheet, under a hull plate, stood by <see cref="Structure.SetLeg"/> as a craft's are: folded, half and all the way out, on slopes, from under,
/// the foot from close by, painted, damaged, broken, on its side and on its back. Run windowed:
///   godot-q.ps1 -Console --path prototypes/slice res://tests/GearSheet.tscn -After --dir=PATH
/// </summary>
public partial class GearSheet : Node
{
    const int Cell = 560, CellH = 400, Across = 3;

    SubViewport _view;
    Camera3D _camera;
    MeshInstance3D _ground;
    StructureMesh _mesh;
    IEnumerator<int> _run;
    string _dir = ".";

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--dir=")) _dir = a[6..];
        System.IO.Directory.CreateDirectory(_dir);
        Boot.ResourceMount.Mount();
        Build();
        _run = Run().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (_run.MoveNext()) return;
        SetProcess(false);
        GalHack.Testing.Backstop.Quit(this);
    }

    /// <summary>One picture: which gear, its leg's share out, how steep and which way the ground faces (degrees), where it is seen from (a way, and how near: 1, all of it), and how the block is.</summary>
    readonly record struct Shot(string Id, float Out, float Steep = 0, float Way = 0, Vector3? From = null, float Near = 1, string As = "");

    IEnumerable<int> Run()
    {
        string[] ids = { "gear-standard", "gear-heavy", "gear-long" };
        var under = new Vector3(-0.6f, -0.75f, -0.5f);
        var shots = new List<Shot>();
        void Row(Func<string, Shot> of) => shots.AddRange(ids.Select(of));
        Row(i => new(i, 0));
        Row(i => new(i, 0, From: under));
        Row(i => new(i, 0.5f));
        Row(i => new(i, 1));
        Row(i => new(i, 1, 15, 0));
        Row(i => new(i, 1, 15, 90));
        Row(i => new(i, 0.3f, 15, 200, From: new(-0.3f, -0.05f, 1f)));
        Row(i => new(i, 1, From: new(-0.8f, 0.05f, 0.55f), Near: 0.42f));
        Row(i => new(i, 1, From: new(0.75f, -0.1f, -0.6f), As: "painted"));
        Row(i => new(i, 1, As: "damaged"));
        Row(i => new(i, 0, As: "broken"));
        shots.AddRange(new Shot[] { new(ids[1], 0, As: "side"), new(ids[1], 0, As: "back"), new(ids[2], 0, As: "side") });
        int rows = (shots.Count + Across - 1) / Across;
        var sheet = Image.CreateEmpty(Cell * Across, CellH * rows, false, Image.Format.Rgba8);
        for (int i = 0; i < shots.Count; i++)
        {
            Show(shots[i]);
            for (int f = 0; f < 12; f++) yield return 0;
            Image shot = _view.GetTexture().GetImage();
            shot.Convert(Image.Format.Rgba8);
            sheet.BlitRect(shot, new Rect2I(0, 0, Cell, CellH), new Vector2I(i % Across * Cell, i / Across * CellH));
        }
        string file = System.IO.Path.Combine(_dir, "gear.png");
        GD.Print(sheet.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }

    void Build()
    {
        _view = new SubViewport { Size = new Vector2I(Cell, CellH), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
        AddChild(_view);
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.45f, 0.6f, 0.8f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.72f, 0.75f, 0.82f), AmbientLightEnergy = 0.7f,
            },
        });
        var sun = new DirectionalLight3D { LightEnergy = 1.25f, ShadowEnabled = true, DirectionalShadowMaxDistance = 40f };
        _view.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-6, 4, -4), Vector3.Zero);
        _ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(60, 60) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.34f, 0.3f), Roughness = 1f } };
        _view.AddChild(_ground);
        _camera = new Camera3D { Fov = 32f, Current = true, Near = 0.05f, Far = 400f };
        _view.AddChild(_camera);
    }

    void Show(Shot shot)
    {
        _mesh?.QueueFree();
        Catalogue cat = GameData.Shared.Catalogue;
        var s = new Structure(cat);
        BlockType gear = cat.Type(shot.Id), steel = cat.Type("steel");
        LandingLeg leg = LandingLeg.Of(gear.Size.X, gear.Size.Z);
        // The mount's side of it, hull: over it as it stands, beside it or under it as it is turned.
        Dir up = shot.As switch { "side" => Dir.PosX, "back" => Dir.NegY, _ => Dir.PosY };
        int rot = Enumerable.Range(0, 24).First(r => Orientations.ToWorld(r, Dir.PosY) == up && Orientations.ToWorld(r, Dir.PosZ) == Dir.PosZ);
        var at = new Int3(0, 0, 0);
        s.Set(at, GalHack.Structures.Building.Make(s, gear, null, rot));
        for (int x = -3; x <= 4; x++)
            for (int y = -3; y <= 4; y++)
                for (int z = -3; z <= 5; z++)
                {
                    int over = up == Dir.PosX ? x : up == Dir.NegY ? -y : y;
                    if (over == 1 && !s.TryGetBlock(new Int3(x, y, z), out _, out _)) s.Set(new Int3(x, y, z), GalHack.Structures.Building.Make(s, steel));
                }
        if (shot.As == "painted")
            foreach (Dir d in Enum.GetValues<Dir>()) GalHack.Structures.Building.PaintFace(s, at, d, new Paint(0xc8102e, 0xf2e8d5, Pattern.Hazard, 0, 1));
        if (shot.As == "damaged" && s.TryGetBlock(at, out Int3 hurt, out Block h)) s.SetHp(hurt, h.Hp * 0.4f);
        if (shot.As == "broken") s.Break(at);
        s.TryGetBlock(at, out Int3 anchor, out Block b);
        float a = Mathf.DegToRad(shot.Steep), w = Mathf.DegToRad(shot.Way);
        var facing = new Vector3(Mathf.Sin(a) * Mathf.Sin(w), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Cos(w));
        var stand = new LegStand(leg.Reach * shot.Out, new(facing.X, facing.Y, facing.Z));
        s.SetLeg(anchor, (stand, stand));
        _mesh = new StructureMesh { Name = "Gear" };
        _view.AddChild(_mesh);
        _mesh.Setup(s);
        // Its underside's middle: as the block's cells lie.
        var cells = s.CellsOf(anchor, b).Select(c => new Vector3(c.X, c.Y, c.Z)).ToList();
        Vector3 middle = cells.Aggregate((p, q) => p + q) / cells.Count, foot = middle + Vector3.Down * (0.5f + stand.Out);
        bool turned = shot.As is "side" or "back";
        _ground.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, facing)), turned ? middle + Vector3.Down * 4f : shot.Out == 0 ? foot + Vector3.Down * 1.5f : foot);
        _ground.Visible = shot.From is not { Y: < -0.5f };
        Vector3 look = shot.Near < 1 ? foot + Vector3.Up * 0.25f : (middle + foot) / 2, way = (shot.From ?? new Vector3(-0.75f, 0.02f, -0.65f)).Normalized();
        if (turned) way = new Vector3(shot.As == "side" ? -0.9f : -0.6f, shot.As == "side" ? 0.3f : 0.6f, -0.55f).Normalized();
        float wide = Mathf.Max(gear.Size.Z * 1.25f, 1.6f + stand.Out * 1.25f);
        _camera.LookAtFromPosition(look + way * (wide * 1.9f + 1f) * shot.Near, look);
    }
}
