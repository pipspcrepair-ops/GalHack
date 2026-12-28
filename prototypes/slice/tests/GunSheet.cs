using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using Godot;
using Slice.Arms;
using Slice.Items;
using Slice.Player;
using Wildlife;

namespace Slice.Tests;

/// <summary>
/// Pictures of every drawn gun with no world loaded: as its drawing was shown (near, and as others carry it), in the sleeper's own
/// hands as the eye has it, and in another person's, up and carried; with each one's triangles printed. Run windowed (not a *Test
/// scene, so the gate doesn't run it); it quits itself:
///   godot --path prototypes/slice res://tests/GunSheet.tscn -- --out=DIR [--only=line-rifle,hunting-bow] [--views=page,hung,hand,aim,carry]
/// </summary>
public partial class GunSheet : Node
{
    static string Arg(string name, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..] ?? or;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(8);
        Slice.Boot.ResourceMount.Mount();
        Weapons.GameDraws = _ => true;
        foreach (ShaderMaterial m in new[] { GunFinish.Held, GunFinish.Hung }) Slice.Surface.SkyLit.Patch(m); // (lit as in play)
        Run();
    }

    static readonly string[] Props = { "rifle", "shotgun", "pistol", "musket", "crossbow", "bow", "laser_rifle", "energy_pistol" };

    async void Run()
    {
        try { await Draw(); }
        catch (Exception e) { GD.PrintErr($"gun sheet failed: {e}"); GalHack.Testing.Backstop.Quit(this, 1); }
    }

    async System.Threading.Tasks.Task Draw()
    {
        string dir = Arg("out", "gun-sheet"), only = Arg("only", ""), views = Arg("views", "page,hung,hand,aim,carry");
        Directory.CreateDirectory(dir);
        var people = new PeopleGenerator(DataFiles.LoadWildlife().People, new WorldConditions { Seed = 11, Alienness = 0f, TempC = 18f });
        foreach (WeaponDef def in GunModel.Rows.All.Where(d => GunDrawings.Has(d.Id) && (only == "" || only.Split(',').Contains(d.Id))))
        {
            GD.Print($"COUNT {def.Id} {GunDrawings.Draw(def.Id, true).Triangles} in the hand, {GunDrawings.Draw(def.Id, false).Triangles} hung, {Generated(def)} before; muzzle {GunLook.Build(def).Muzzle}");
            foreach (string view in views.Split(','))
            {
                var world = new Node3D();
                bool shown = view is "page" or "hung";
                var size = shown ? new Vector2I(640, 640) : view == "hand" ? new Vector2I(1920, 1080) : new Vector2I(1920, 1080);
                var port = new SubViewport { Size = size * (shown ? 2 : 1), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
                port.AddChild(world);
                AddChild(port);
                if (shown) Page(world, def, view == "page");
                else
                {
                    Daylight(world);
                    if (view == "hand") InHand(world, def);
                    else InOthers(world, people, def, view == "aim");
                }
                for (int i = 0; i < 6; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Image img = port.GetTexture().GetImage();
                if (shown) img.Resize(size.X, size.Y, Image.Interpolation.Lanczos);
                else if (view != "hand") img = img.GetRegion(new Rect2I(size.X / 2 - 260, size.Y / 2 - 230, 520, 460));
                img.SavePng(Path.Combine(dir, $"{def.Id}-{view}.png"));
                port.QueueFree();
            }
        }
        GD.Print("GUN SHEET DONE");
        GalHack.Testing.Backstop.Quit(this, 0);
    }

    /// <summary>What the generated look drew before the drawings, in triangles (its parts as the engine makes them).</summary>
    static int Generated(WeaponDef def) => GunLook.Build(def).Parts.Sum(p => p.Shape switch { PartShape.Box => 12, PartShape.Cylinder => 84, PartShape.Sphere => 224, PartShape.Torus => 168, _ => 420 });

    static IEnumerable<Node> Walk(Node n) => n.GetChildren().SelectMany(Walk).Prepend(n);

    /// <summary>As the page of drawings has it: the same eye, light and size.</summary>
    static void Page(Node3D world, WeaponDef def, bool near)
    {
        Vector3 eye = new(2.55f, 0.95f, -1.15f);
        Node3D model = GunModel.Build(def, near).Root;
        var holder = new Node3D();
        world.AddChild(holder);
        holder.AddChild(model);
        Basis look = Basis.LookingAt(-eye, Vector3.Up);
        Vector3 lo = Vector3.Inf, hi = -Vector3.Inf;
        foreach (MeshInstance3D m in Walk(model).OfType<MeshInstance3D>())
            foreach (Vector3 v in m.Mesh.GetFaces()) { Vector3 s = look.Transposed() * (m.Transform * v); lo = lo.Min(s); hi = hi.Max(s); }
        float k = 1.2f / Math.Max(hi.X - lo.X, hi.Y - lo.Y);
        holder.Scale = Vector3.One * k;
        holder.Position = -(look * ((lo + hi) / 2f)) * k;
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("4a4d52"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.78f, 0.8f, 0.86f), AmbientLightEnergy = 0.62f } });
        var sun = new DirectionalLight3D { LightEnergy = 1.35f, ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 6f, ShadowBias = 0.02f, ShadowNormalBias = 0.6f, ShadowOpacity = 0.75f };
        world.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-1.2f, 3f, -2.6f), Vector3.Zero);
        var camera = new Camera3D { Fov = 28f, Current = true };
        world.AddChild(camera);
        camera.LookAtFromPosition(eye, Vector3.Zero);
    }

    static void Daylight(Node3D world)
    {
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() }, AmbientLightSource = Godot.Environment.AmbientSource.Sky, TonemapMode = Godot.Environment.ToneMapper.Filmic } });
        world.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, -35f, 0f), LightEnergy = 1.2f, ShadowEnabled = true });
        world.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = Vector2.One * 60f }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("6d6a5c"), Roughness = 1f }, Position = Vector3.Down * 0.001f });
    }

    /// <summary>In the sleeper's own hands: the rig as <see cref="Hands"/> sets it before the eye.</summary>
    static void InHand(Node3D world, WeaponDef def)
    {
        var camera = new Camera3D { Fov = 75f, Current = true, Near = 0.05f, Position = new Vector3(0f, 1.7f, 0f) };
        world.AddChild(camera);
        var rig = new Node3D { Scale = Vector3.One * 0.75f, Position = new Vector3(0.05f, -0.03f, 0f) };
        camera.AddChild(rig);
        rig.AddChild(new Node3D { Transform = GunModel.InGlove });
        rig.GetChild(0).AddChild(GunModel.Build(def).Root);
        MeshInstance3D hands = GunHands.Build(def.Id);
        hands.Transform = GunModel.InGlove;
        rig.AddChild(hands);
    }

    static void InOthers(Node3D world, PeopleGenerator people, WeaponDef def, bool aim)
    {
        string prop = Props.FirstOrDefault(p => Weapons.ItemOf(p) == def.Id) ?? (def.Id is "prox-mine" ? "pistol" : "rifle");
        Species s = people.Person(5, PersonRole.Guard);
        s.Figure.Prop = prop;
        var rig = new HumanRig(s);
        rig.Drive(new Gesture { Feet = Vector3.Zero, Yaw = 0f, Aim = aim ? 1f : 0f, Clock = 0.2f });
        var view = new PersonView();
        world.AddChild(view);
        view.Build(rig);
        view.Sync();
        GunModel.Hang(view, def, rig.Pose[rig.Layout.Pieces.FindIndex(p => p.Name == "prop")] * Clip.InProp(def, s.Figure));
        var camera = new Camera3D { Fov = 75f, Current = true }; // (two paces off, as large as on the screen in play)
        world.AddChild(camera);
        Vector3 at = new(0f, aim ? 1.4f : 1.1f, -0.35f);
        camera.LookAtFromPosition(at + new Vector3(aim ? 1.5f : 0.9f, 0.25f, aim ? -1.5f : -2.1f), at);
    }
}
