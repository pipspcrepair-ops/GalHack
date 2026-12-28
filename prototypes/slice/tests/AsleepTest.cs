using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Testing;
using Godot;
using Slice.Places;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// People asleep in every kind of bed a place is furnished with (T7.40), each bed with a wall at its back and one at its pillow: laid as the
/// town lays them (<see cref="Town.Lies"/>), nobody goes through a wall, and nobody hangs over the bed's sides. Windowed, a picture of each (--dir=).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/AsleepTest.tscn [-Extra '--seed=N --dir=PATH']
/// </summary>
public partial class AsleepTest : Node
{
    const int People = 40, W = 640, H = 480;
    SubViewport _view;
    Node3D _set;
    IEnumerator<int> _run;
    string _dir;

    public override void _Ready()
    {
        Backstop.Limit(5);
        foreach (string a in OS.GetCmdlineUserArgs()) if (a.StartsWith("--dir=")) _dir = a[6..];
        Boot.ResourceMount.Mount();
        _run = Run().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (_run.MoveNext()) return;
        SetProcess(false);
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Run()
    {
        var rng = Rolls.Of(nameof(Run));
        ulong seed = (ulong)rng.NextInt64();
        WorldLife life = Bestiary.Roll(DataFiles.LoadWildlife(), new WorldConditions { Seed = seed, Alienness = 0.25f, TempC = 15f });
        PersonRole[] roles = { PersonRole.Scavenger, PersonRole.Guard, PersonRole.Elder, PersonRole.Child, PersonRole.Farmer, PersonRole.Trader };
        var people = Enumerable.Range(0, People).Select(i => life.People.Person((ulong)rng.NextInt64(), roles[i % roles.Length], Occupancy.Friendly)).ToList();
        var beds = Decor.Shared.Catalogue.Pieces.Where(p => Town.UseOf(p.Roles, false) == "bed").ToList();
        if (_dir != null) Stage();
        Image sheet = _dir == null ? null : Image.CreateEmpty(W * 4, H * ((beds.Count + 3) / 4), false, Image.Format.Rgba8);
        string past = null, over = null, high = null;
        for (int b = 0; b < beds.Count; b++)
        {
            DecoPiece bed = beds[b];
            float yaw = rng.Next(4) * MathF.PI / 2f, worstPast = float.MinValue, worstOver = float.MinValue;
            var place = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(rng.Next(-9, 9), 0f, rng.Next(-9, 9)));
            for (int i = 0; i < people.Count; i++)
            {
                (Vector3 feet, float to) = Town.Lies(bed, place.Origin, yaw, people[i].Figure.Top);
                var rig = new HumanRig(people[i]);
                rig.Drive(new Gesture { Feet = feet, Yaw = to, Down = 1f, Clock = 1f });
                var body = new PersonView();
                AddChild(body);
                body.Build(rig, byPiece: true);
                body.Sync();
                // As the bed sees them: how far past its back or its pillow's end, and how far over its other sides.
                float back = float.MinValue, head = float.MinValue, foot = float.MinValue, side = float.MinValue;
                for (int k = 0; k < rig.Pose.Length; k++)
                    if (body.Part(k) is { Mesh: Mesh mesh } part)
                        foreach (Vector3 v in Slice.Player.Sitter.Faces(mesh, body.Transform * part.Transform).SelectMany(f => f))
                        {
                            Vector3 q = place.AffineInverse() * v;
                            (back, head) = (MathF.Max(back, q.Z - bed.Depth / 2f), MathF.Max(head, (bed.HeadAcross ? q.X : q.Z) - MathF.Max(bed.Width, bed.Depth) / 2f));
                            (foot, side) = (MathF.Max(foot, -(bed.HeadAcross ? q.X : q.Z) - MathF.Max(bed.Width, bed.Depth) / 2f), MathF.Max(side, MathF.Abs(bed.HeadAcross ? q.Z : q.X) - MathF.Min(bed.Width, bed.Depth) / 2f));
                        }
                // (Someone longer than the bed, with what they wear, has that much of their feet past its end.)
                float p = MathF.Max(back, head), o = MathF.Max(foot - MathF.Max(0f, people[i].Figure.Top + 0.2f - MathF.Max(bed.Width, bed.Depth)), side);
                (worstPast, worstOver) = (MathF.Max(worstPast, p), MathF.Max(worstOver, o));
                if (p > 0.01f) past ??= $"{bed.Id}: someone {people[i].Figure.Height:F2} m tall goes {p:F2} m into the wall";
                if (o > 0.02f) over ??= $"{bed.Id}: someone {people[i].Figure.Height:F2} m tall hangs {o:F2} m over it";
                if (sheet != null && i == 0)
                {
                    RemoveChild(body);
                    Show(bed, place, body);
                    for (int f = 0; f < 5; f++) yield return 0;
                    Image shot = _view.GetTexture().GetImage();
                    shot.Convert(Image.Format.Rgba8);
                    sheet.BlitRect(shot, new Rect2I(0, 0, W, H), new Vector2I(b % 4 * W, b / 4 * H));
                }
                else body.QueueFree();
            }
            // The mattress is drawn where the bed's data has it: under the back of someone lying on it.
            float drawn = TopUnder(bed, bed.HeadAcross ? new Vector2(bed.Width * 0.2f, 0.03f) : new Vector2(0.03f, bed.Depth * 0.2f), bed.Lie + 0.25f);
            if (drawn - bed.Lie is < -0.01f or > 0.04f) high ??= $"{bed.Id}: drawn at {drawn:F2} m, {bed.Lie:F2} in its data";
            GD.Print($"  {bed.Id}: {worstPast:F2} m from the wall at the most, {worstOver:F2} m from the edge (minus is inside)");
        }
        if (sheet != null) GD.Print($"asleep.png: {sheet.SavePng(System.IO.Path.Combine(_dir, "asleep.png"))}");
        Check(beds.Count > 5 && past == null, $"asleep in every kind of bed, nobody goes through the wall at its back or its pillow ({beds.Count} kinds, {People} people; {past ?? "-"})");
        Check(high == null, $"each lies on its mattress, drawn where its data has it ({high ?? "-"})");
        Check(over == null, $"and nobody hangs over its sides, or past its foot by more than they are too long for it ({over ?? "-"})");
    }

    /// <summary>The highest face of a bed as it is drawn over a point of it, under <paramref name="below"/>.</summary>
    static float TopUnder(DecoPiece bed, Vector2 q, float below)
    {
        float top = float.MinValue;
        foreach (Vector3[] f in Slice.Player.Sitter.Faces(Decor.Shared.Meshes.Mesh(new DecoPlacement { Piece = bed.Id, Palette = bed.Palette }.Look), Transform3D.Identity))
        {
            Vector2 a = new(f[0].X, f[0].Z), b = new(f[1].X, f[1].Z), c = new(f[2].X, f[2].Z);
            float d = (b - a).Cross(c - a);
            if (MathF.Abs(d) < 1e-7f) continue;
            float u = (q - a).Cross(c - a) / d, v = (b - a).Cross(q - a) / d;
            if (u < 0f || v < 0f || u + v > 1f) continue;
            float y = f[0].Y + (f[1].Y - f[0].Y) * u + (f[2].Y - f[0].Y) * v;
            if (y < below && y > top) top = y;
        }
        return top;
    }

    void Stage()
    {
        System.IO.Directory.CreateDirectory(_dir);
        _view = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
        AddChild(_view);
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.16f, 0.17f, 0.19f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.72f, 0.75f, 0.82f), AmbientLightEnergy = 0.7f,
            },
        });
        _view.AddChild(new Camera3D { Current = true, Fov = 40f, Name = "Eye" });
        _view.AddChild(new DirectionalLight3D { LightEnergy = 1.1f, ShadowEnabled = true, RotationDegrees = new Vector3(-55f, 35f, 0f) });
    }

    /// <summary>One bed with its sleeper, a thin wall at its back drawn only behind it: what goes through it shows past it.</summary>
    void Show(DecoPiece bed, Transform3D place, Node3D body)
    {
        _set?.Free();
        _set = new Node3D();
        _view.AddChild(_set);
        var room = new Node3D { Transform = place };
        _set.AddChild(room);
        void Slab(Vector3 size, Vector3 at) => room.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size }, Position = at,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.47f, 0.5f), Roughness = 0.9f },
        });
        Slab(new Vector3(3f, 0.05f, 3.2f), new Vector3(0f, -0.025f, 0f));
        Slab(new Vector3(3f, 1.6f, 0.05f), new Vector3(0f, 0.8f, bed.Depth / 2f + 0.025f));
        _set.AddChild(DecoNode.Create(Decor.Shared.Meshes, new DecoPlacement { Piece = bed.Id, Palette = bed.Palette }.Look, place, collide: false));
        _set.AddChild(body);
        // From above and to one side, over the wall, so a head beyond it is seen.
        _view.GetNode<Camera3D>("Eye").LookAtFromPosition(place * new Vector3(-2.6f, 3.1f, -2.9f), place * new Vector3(0f, 0.4f, 0.1f));
    }
}
