using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GalHack.Arms;
using Godot;
using Slice.Arms;
using Wildlife;

namespace Slice.Tests;

/// <summary>
/// What a crowd's guns cost to draw: a hundred armed people a pace and a half apart before the eye, each era's weapons in turn, half
/// with theirs up, drawn with the guns in their hands and with none, by turns; the processor's and the graphics card's time for each is
/// printed. No world is loaded and nothing moves, so what differs is the guns. It calls only what the tree before the drawn guns had too,
/// so the same file runs there. A measure, not a check: run windowed in a quiet window; it quits itself.
///   godot --path prototypes/slice res://tests/GunCrowd.tscn [-- --people=100] [--frames=600]
/// </summary>
public partial class GunCrowd : Node
{
    static int Arg(string name, int or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}=")) is { } a ? int.Parse(a[(name.Length + 3)..]) : or;

    static readonly string[] Props = { "rifle", "shotgun", "pistol", "musket", "crossbow", "bow", "laser_rifle", "energy_pistol" };

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(6);
        Slice.Boot.ResourceMount.Mount();
        Weapons.GameDraws = _ => true;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        Run();
    }

    async void Run()
    {
        try { await Measure(Arg("people", 100), Arg("frames", 600)); }
        catch (Exception e) { GD.PrintErr($"gun crowd failed: {e}"); GalHack.Testing.Backstop.Quit(this, 1); return; }
        GalHack.Testing.Backstop.Quit(this, 0);
    }

    async System.Threading.Tasks.Task Measure(int count, int frames)
    {
        Slice.Surface.SkyLit.Watch(GetTree()); // (lit as in play)
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() }, AmbientLightSource = Godot.Environment.AmbientSource.Sky } });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, -35f, 0f), ShadowEnabled = true });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = Vector2.One * 80f }, Position = Vector3.Down * 0.001f });
        var camera = new Camera3D { Fov = 75f, Current = true };
        AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0f, 1.7f, -2.5f), new Vector3(0f, 1.2f, 4f));
        var people = new PeopleGenerator(DataFiles.LoadWildlife().People, new WorldConditions { Seed = 11, Alienness = 0.2f, TempC = 18f });
        var guns = new List<Node3D>();
        var made = new Stopwatch();
        for (int i = 0; i < count; i++)
        {
            Species s = people.Person((ulong)(100 + i), PersonRole.Guard);
            string prop = s.Figure.Prop = Props[i % Props.Length];
            var rig = new HumanRig(s);
            rig.Drive(new Gesture { Feet = new Vector3((i % 10 - 4.5f) * 1.5f + (i / 10 % 2) * 0.7f, 0f, i / 10 * 1.5f), Yaw = 0f, Aim = i / Props.Length % 2, Clock = i * 0.13f });
            var view = new PersonView();
            AddChild(view);
            view.Build(rig);
            view.Sync();
            if (!Weapons.DrawnByGame(prop)) continue; // (a body that draws its own is the same either way)
            WeaponDef def = GunModel.Rows.OfItem(Weapons.ItemOf(prop));
            Basis way = prop == "bow" ? new Basis(Vector3.Up, MathF.PI) : Clip.GunInProp;
            made.Start();
            GunModel.Hang(view, def, rig.Pose[rig.Layout.Pieces.FindIndex(p => p.Name == "prop")] * new Transform3D(way.Scaled(Vector3.One * HumanBody.ArmScale(s.Figure)), Vector3.Zero));
            made.Stop();
            guns.Add(view.GetNode<Node3D>("Weapon"));
        }
        Rid port = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(port, true);
        var times = new Dictionary<bool, List<(double Cpu, double Gpu)>> { [true] = new(), [false] = new() };
        var drawn = new Dictionary<bool, (ulong Draws, ulong Triangles)>();
        for (int turn = 0; turn < 8; turn++)
        {
            bool on = turn % 2 == 0;
            foreach (Node3D g in guns) g.Visible = on;
            for (int f = 0; f < 60 + frames / 4; f++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (f < 60) continue; // (its shaders made, the last turn's times gone)
                times[on].Add((RenderingServer.ViewportGetMeasuredRenderTimeCpu(port), RenderingServer.ViewportGetMeasuredRenderTimeGpu(port)));
            }
            drawn[on] = (RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame), RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
        }
        static double Median(IEnumerable<double> of) { var a = of.OrderBy(x => x).ToList(); return a[a.Count / 2]; }
        foreach (bool on in new[] { true, false })
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"CROWD {(on ? "armed  " : "unarmed")} {count} people, {guns.Count} guns: processor {Median(times[on].Select(t => t.Cpu)):F3} ms, card {Median(times[on].Select(t => t.Gpu)):F3} ms a frame (median of {times[on].Count}); {drawn[on].Draws} draws, {drawn[on].Triangles} triangles"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"CROWD making and hanging {guns.Count} guns: {made.Elapsed.TotalMilliseconds:F1} ms"));
    }
}
