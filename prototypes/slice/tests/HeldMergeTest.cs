using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Arms;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A held weapon's parts merged into one mesh (HeldFinish.Merge, as townsfolk carry them) draw as the parts did: every weapon
/// in the table drawn both ways, side on and from above, in the same light, and the pictures compared pixel by pixel. A drawn gun
/// (GunDrawings) is one mesh already: there the one others carry is held against the one in the hand, from two paces off.
/// It draws, so a run with no window starts it again in one (<see cref="Windowed.Relaunch"/>): godot --path prototypes/slice res://tests/HeldMergeTest.tscn [-- --out=dir]
/// </summary>
public partial class HeldMergeTest : Node
{
    SubViewport _view;
    Camera3D _camera;

    public override void _Ready()
    {
        if (Windowed.Relaunch(this) is int code)
        {
            Backstop.Quit(this, code); // (the windowed run did the work)
            return;
        }
        Backstop.Limit(5); // (inside the relaunch's 400 s)
        _view = new SubViewport { Size = new Vector2I(512, 256), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Disabled };
        AddChild(_view);
        var world = new Node3D();
        _view.AddChild(world);
        world.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, 30f, 0f), LightEnergy = 1.2f });
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.2f, 0.2f, 0.22f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.5f, 0.5f, 0.55f) } });
        _camera = new Camera3D { Fov = 30f };
        world.AddChild(_camera);
        Run(world);
    }

    async void Run(Node3D world)
    {
        string outDir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--out="))?[6..];
        foreach (var def in GunModel.Rows.All.Where(d => d.Look != null).Take(40))
        {
            if (GunDrawings.Has(def.Id)) { await Lighter(world, def); continue; }
            GunModel.Built parts = GunModel.Build(def), merged = GunModel.Build(def);
            Player.HeldFinish.Merge(merged.Root);
            int before = parts.Root.GetChildren().OfType<MeshInstance3D>().Count(), after = merged.Root.GetChildren().OfType<MeshInstance3D>().Count();
            double worst = 0, mean = 0;
            foreach (var (eye, look) in new[] { (new Vector3(0f, 0.05f, 1.1f), Vector3.Zero), (new Vector3(0.2f, 1.0f, 0.1f), Vector3.Zero) })
            {
                Image a = await Shot(world, parts.Root, eye, look), b = await Shot(world, merged.Root, eye, look);
                var (w, m) = Compare(a, b);
                worst = Math.Max(worst, w);
                mean = Math.Max(mean, m);
                if (outDir != null && w > 0.02)
                {
                    a.SavePng($"{outDir}/{def.Id}-parts.png");
                    b.SavePng($"{outDir}/{def.Id}-merged.png");
                }
            }
            Check(worst < 0.02 && after <= Math.Max(1, before), string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{def.Id}: {before} meshes drawn as {after}, pixels differ by {worst:F4} at most (mean {mean:F5})"));
            parts.Root.Free();
            merged.Root.Free();
        }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>The gun others carry against the one in the hand: the same outline and the same colours, seen from two paces.</summary>
    async System.Threading.Tasks.Task Lighter(Node3D world, GalHack.Arms.WeaponDef def)
    {
        double least = 1, colours = 0;
        // (Before a colour no gun has: a black one is lost against the grey.)
        Godot.Environment sight = world.GetChildren().OfType<WorldEnvironment>().First().Environment;
        Color grey = sight.BackgroundColor;
        sight.BackgroundColor = Colors.Magenta;
        var nothing = new Node3D();
        foreach (Vector3 eye in new[] { new Vector3(2f, 0.3f, -0.3f), new Vector3(-1.2f, 0.9f, -1.3f) })
        {
            GunModel.Built near = GunModel.Build(def), hung = GunModel.Build(def, false);
            Image a = await Shot(world, near.Root, eye, Vector3.Zero), b = await Shot(world, hung.Root, eye, Vector3.Zero), none = await Shot(world, nothing, eye, Vector3.Zero);
            int both = 0, either = 0;
            double apart = 0;
            for (int y = 0; y < a.GetHeight(); y++)
                for (int x = 0; x < a.GetWidth(); x++)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y), sky = none.GetPixel(x, y);
                    bool inA = Far(p, sky) > 0.02f, inB = Far(q, sky) > 0.02f;
                    if (inA || inB) either++;
                    if (!inA || !inB) continue;
                    both++;
                    apart += Far(p, q);
                }
            least = Math.Min(least, both / (double)Math.Max(1, either));
            colours = Math.Max(colours, apart / Math.Max(1, both));
            near.Root.Free();
            hung.Root.Free();
        }
        nothing.Free();
        sight.BackgroundColor = grey;
        // (A bow in anyone else's hands leaves its string and arrow to them.)
        Check(least > (Clip.IsBow(def) ? 0.6 : 0.86) && colours < 0.09, string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{def.Id}: the one others carry looks as the one in the hand does (its outline shares {least:P0}, its colours {colours:F3} apart)"));
    }

    static float Far(Color p, Color q) => Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B)));

    async System.Threading.Tasks.Task<Image> Shot(Node3D world, Node3D model, Vector3 eye, Vector3 look)
    {
        world.AddChild(model);
        _camera.Position = eye;
        _camera.LookAt(look, Mathf.Abs(eye.Normalized().Y) > 0.9f ? Vector3.Forward : Vector3.Up);
        // A few frames: its shaders compiled and drawn.
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image img = _view.GetTexture().GetImage();
        world.RemoveChild(model);
        return img;
    }

    static (double Worst, double Mean) Compare(Image a, Image b)
    {
        double worst = 0, sum = 0;
        int n = 0;
        for (int y = 0; y < a.GetHeight(); y++)
            for (int x = 0; x < a.GetWidth(); x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                double d = Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B)));
                worst = Math.Max(worst, d);
                sum += d;
                n++;
            }
        return (worst, sum / n);
    }

}
