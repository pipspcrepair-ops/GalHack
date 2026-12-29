using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Arms;
using Slice.Tests;

public partial class Main : Node
{
    static GunMesher Drawn(string d, string t) => DrillDrawings.Designs.Contains(d) ? DrillDrawings.Draw(d) : ToolDrawings.Draw(d, t);
    static MeshInstance3D Tool(string d, string t) => new() { Mesh = Drawn(d, t).Done().Body, MaterialOverride = GunFinish.Held };
    static void Light(Node3D w)
    {
        w.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("5d6a78"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.78f, 0.8f, 0.86f), AmbientLightEnergy = 0.62f } });
        var sun = new DirectionalLight3D { LightEnergy = 1.35f, ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 6f, ShadowBias = 0.02f, ShadowNormalBias = 0.6f, ShadowOpacity = 0.75f };
        w.AddChild(sun); sun.LookAtFromPosition(new Vector3(-1.2f, 3f, -2.6f), Vector3.Zero);
    }
    async System.Threading.Tasks.Task Shot(Node3D world, Vector2I size, string name)
    {
        var view = new SubViewport { Size = size * 2, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
        view.AddChild(world); AddChild(view);
        for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image img = view.GetTexture().GetImage(); img.Resize(size.X, size.Y, Image.Interpolation.Lanczos);
        img.SavePng($"F:/Galhack test/sleeper-tool/mini/out/{name}.png"); view.QueueFree();
    }
    public override async void _Ready()
    {
        try
        {
            var only = OS.GetCmdlineUserArgs().Where(a => !a.StartsWith("--") && a != "count").ToArray();
            foreach (string d in DrillDrawings.Designs.Where(i => only.Length == 0 || only.Contains(i)))
            {
                GunMesher.Count = new();
                GD.Print($"COUNT {d} {Drawn(d, "").Triangles}");
                string[] src = System.IO.File.ReadAllLines("F:/Galhack test/sleeper-tool/mini/DrillDrawings.cs");
                foreach (var (line, n) in GunMesher.Count.OrderByDescending(q => q.Value).Take(24)) GD.Print($"  {d} {n} @{line} {src[line - 1].Trim()[..Math.Min(90, src[line - 1].Trim().Length)]}");
                GunMesher.Count = null;
                if (OS.GetCmdlineUserArgs().Contains("count")) continue;
                string t = "mining-drill";
                foreach (var (n, eye) in new[] { ("front", new Vector3(-0.62f, 0.3f, -0.75f)), ("back", new Vector3(-0.5f, 0.42f, 0.75f)), ("side", new Vector3(-1f, 0.03f, 0f)), ("top", new Vector3(0f, 1f, 0.02f)) })
                {
                    var w = new Node3D(); Light(w); w.AddChild(Tool(d, t));
                    var c = new Camera3D { Fov = 26, Current = true }; w.AddChild(c); Vector3 mid = new(0, 0.02f, -0.085f);
                    c.LookAtFromPosition(mid + eye.Normalized() * 1.15f, mid, n == "top" ? Vector3.Forward : Vector3.Up);
                    await Shot(w, new(800, 700), $"{d}-{n}");
                }
                {
                    var w = new Node3D(); Light(w); var cam = new Camera3D { Fov = 75f, Current = true, Near = 0.05f }; w.AddChild(cam);
                    var rig = new Node3D { Scale = Vector3.One * 0.75f, Position = new Vector3(0.05f, -0.03f, 0f) }; cam.AddChild(rig);
                    var at = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(2.5f)).Scaled(Vector3.One * 0.62f), new Vector3(0.19f, -0.175f, -0.36f));
                    MeshInstance3D tool = Tool(d, t); tool.Transform = at; rig.AddChild(tool);
                    MeshInstance3D hands = Slice.Player.GunHands.Build("tack-pistol"); hands.Transform = at; rig.AddChild(hands);
                    await Shot(w, new(1920, 1080), $"{d}-hand");
                }
            }
            GD.Print("MINI DONE");
        }
        catch (Exception e) { GD.PrintErr("MINI THREW " + e); }
        GetTree().Quit();
    }
}
