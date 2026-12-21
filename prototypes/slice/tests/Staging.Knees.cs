using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Wildlife;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// --view=knees: the bent knee (T7.2) on three bodies, the smallest and the biggest grown human the people code rolls (the
/// biggest in the bulkiest dress, <see cref="SeatedTest.End"/>) and one rolled as it rolls them, and the sleeper's own (where the tab was seen, in a cryopod), each seated, crouched and
/// standing as in a pod: a line-up, then a close-up of each one's knee from beside and in front. --out=DIR is the folder.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> KneesView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        string dir = Folder("knees");
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;
        var rng = new Random((int)Num("seed2", 41));
        var bodies = new (string Name, Species Body)[]
        {
            ("smallest", SeatedTest.End(SeatedTest.Person(rng, Sex.Female), false, 1f)),
            ("rolled", SeatedTest.Person(rng)),
            ("biggest", SeatedTest.End(SeatedTest.Person(rng, Sex.Male), true, SeatedTest.Bulkiest)),
            ("sleeper", Player.CharacterModel.Sleeper),
        };
        string[] poses = { "seated", "crouched", "standing" };
        Vector3 spot = Ground(Play.FlatSpot(_game.Survivor.WorldFeet, 30f, span: 14f));
        var stage = new Node3D { Name = "Knees" };
        _game.Zone.AddChild(stage);
        var shown = new List<(string Name, HumanRig Rig)>();
        for (int b = 0; b < bodies.Length; b++)
            for (int p = 0; p < poses.Length; p++)
            {
                var rig = new HumanRig(bodies[b].Body);
                Vector3 at = Ground(spot + new Vector3((p - 1) * 1.6f, 0f, (b - 1.5f) * 2.2f));
                // Seated with its hips at a chair's height over the ground: the feet go up as a seat lifts them (Sitter.Lift).
                Vector3 feet = poses[p] == "seated" ? at + Vector3.Up * Player.Sitter.Lift(bodies[b].Body.Figure, 0.45f, 0f) : at;
                rig.Drive(new Gesture { Feet = feet, Yaw = MathF.PI, Clock = 0f, Sit = poses[p] == "seated" ? 1f : 0f, Crouch = poses[p] == "crouched" ? 1f : 0f });
                var view = new PersonView();
                stage.AddChild(view);
                view.Build(rig);
                view.Sync();
                view.SyncFar(at, MathF.PI);
                shown.Add(($"{bodies[b].Name}-{poses[p]}", rig));
                GD.Print($"  {bodies[b].Name} {poses[p]}: {bodies[b].Body.Figure.Height:F2} m, padding {bodies[b].Body.Figure.Padding:F2}");
            }
        _game.Visor.Visible = false;
        Look(spot + new Vector3(0f, 2.2f, 8f), spot + Vector3.Up * 0.6f);
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "lineup.png"))) yield return x;
        foreach (var (name, rig) in shown)
        {
            // From the knee's own side, level with it and a little ahead: the kneecap and the thigh's end against the shin's.
            Vector3 knee = rig.Pose[rig.Layout.Pieces.FindIndex(q => q.Name == "leg0l")].Origin;
            Vector3 hips = rig.Pose[rig.Layout.Pieces.FindIndex(q => q.Name == "body")].Origin;
            Vector3 side = rig.Side * MathF.Sign((knee - hips).Dot(rig.Side));
            // (Its own camera: Look lifts an eye to 1.2 m over the ground, over a seated or crouched knee.)
            Vector3 eye = knee + side * 0.42f + rig.Facing * 0.22f + Vector3.Up * 0.04f;
            eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Natural(eye.X, eye.Z) + 0.12f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((knee - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in _drive.Wait(4)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, $"{name}-knee.png"))) yield return x;
        }
        stage.QueueFree();
    }
}
