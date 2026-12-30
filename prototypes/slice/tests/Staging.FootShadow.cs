using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using Slice.Player;
using Slice.Surface;
using Wildlife;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// --view=footshadow --dir=DIR: does the sun's shadow meet what casts it? A sleeper, a raider, the smallest animal that walks here, posts
    /// 3, 6 and 12 cm wide, a rail and a ladder on level ground, at each sun height of --elevs (60,30,10), from 3.6 m off times each of --backs (1), under each of --variants
    /// ("as set/split=12/blur=1,nbias=0/level=Low"). Each is drawn with the sun's shadows and without; how dark the ground lies along its
    /// shadow, as a share of a broad block's shade there, is printed by the distance from its foot. --floor=steel stands them on plates.
    /// STAGING: they are put down there, and the clock is held.
    /// </summary>
    IEnumerable<int> FootShadowView()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        Directory.CreateDirectory(dir);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        foreach (int x in _drive.UntilSettled()) yield return x;
        Vector3 at = Ground(Play.FlatSpot(_game.Survivor.WorldFeet, (float)Num("off", 60), span: 12f));
        _game.Survivor.PlaceOutside((at + new Vector3(0f, 0.2f, 14f)).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        WildlifePatch patch = _game.Zone.Wildlife;
        patch.Frozen = true;
        float deck = 0f;
        if (_args.TryGetValue("floor", out string made))
        {
            var cat = _game.Zone.Data.Catalogue;
            var slab = new GalHack.Structures.Structure(cat) { Name = "Floor" };
            for (int x = -9; x <= 9; x++)
                for (int z = -9; z <= 9; z++) slab.Set(new GalHack.Structures.Int3(x, 0, z), GalHack.Structures.Building.Make(slab, x == 9 && z == 9 ? cat.CoreType : cat.Type(made)));
            slab = TestRows.Ours(slab);
            slab.DirtyChunks.Clear();
            float top = Enumerable.Range(-9, 19).SelectMany(x => Enumerable.Range(-9, 19).Select(z => Ground(at + new Vector3(x, 0f, z)).Y)).Max(), cell = slab.Grid.CellSize;
            at.Y = deck = top + 0.1f;
            Slice.Vessels.Vessel.SpawnBase(_game.Zone, slab, (at + Vector3.Down * cell * 0.5f).ToNumerics(), 0f);
            foreach (int x in _drive.Wait(60)) yield return x;
        }
        Vector3 row = Vector3.Right; // the line they stand on: across the sun, so no shadow falls on the next
        Vector3 On(float along) => deck != 0f ? at + row * along : Ground(at + row * along);
        var placed = new List<Action>();

        var grey = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.36f, 0.4f), Roughness = 0.8f };
        void Boxes(float along, params (Vector3 Size, Vector3 Mid)[] of)
        {
            var root = new Node3D();
            foreach (var (size, mid) in of) root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = grey }, Position = mid });
            _game.AddChild(root);
            placed.Add(() => root.GlobalTransform = new Transform3D(Basis.LookingAt(row.Cross(Vector3.Up), Vector3.Up), On(along)));
        }
        (Vector3, Vector3) Post(float wide, float high, float x = 0f) => (new Vector3(wide, high + 0.2f, wide), new Vector3(x, high * 0.5f - 0.1f, 0f));
        Boxes(-8f, (new Vector3(1f, 1.4f, 1f), new Vector3(0f, 0.6f, 0f)));
        Boxes(-5.5f, Post(0.12f, 1.2f));
        Boxes(-4f, Post(0.06f, 1.2f));
        Boxes(-2.5f, Post(0.03f, 1.2f));
        Boxes(-0.5f, Post(0.05f, 1f, -0.6f), Post(0.05f, 1f, 0.6f), (new Vector3(1.25f, 0.05f, 0.05f), new Vector3(0f, 1f, 0f)));
        Boxes(1.5f, Enumerable.Range(1, 6).Select(i => (new Vector3(0.4f, 0.03f, 0.03f), new Vector3(0f, i * 0.3f, 0f))).Append(Post(0.04f, 2f, -0.2f)).Append(Post(0.04f, 2f, 0.2f)).ToArray());
        Node3D doll = CharacterModel.Build(own: false);
        _game.AddChild(doll);
        placed.Add(() => doll.GlobalTransform = new Transform3D(new Basis(Vector3.Up, 0.6f), On(3.5f)));
        void Put(Species of, float along)
        {
            Creature c = patch.Sim.Spawn(of, patch.PatchLocal(On(along)));
            placed.Add(() =>
            {
                (c.Position, c.Yaw) = (patch.PatchLocal(On(along)), 0.6f);
                c.Rig.Reset(patch.Sim, c);
            });
        }
        var raider = patch.Life.People.Person(Hash.Of(patch.Life.World.Seed, 911), PersonRole.Raider, Occupancy.Raider);
        raider.Hosts = new List<Species> { raider };
        if (deck == 0f) Put(raider, 5.5f); // (creatures stand on the land's own height, under a floor laid over it)
        Species small = deck != 0f ? null : patch.Life.Moving.Where(s => !s.Flies && s.Plan != BodyPlan.Giant && s.Body.LegLength > 0.1f).OrderBy(s => s.Body.LegLength).FirstOrDefault();
        if (small != null) Put(small, 7.5f);
        GD.Print($"FOOT {_game.World}: at {at}, the animal {small?.CommonName ?? "none"} (legs {small?.Body.LegLength:F2} m)");
        var things = new List<(string Name, float Along, float Half)> { ("block", -8f, 0.5f), ("post12", -5.5f, 0.06f), ("post6", -4f, 0.03f), ("post3", -2.5f, 0.015f), ("rail", -0.5f, 0.7f), ("ladder", 1.5f, 0.25f), ("sleeper", 3.5f, 0.25f) };
        if (deck == 0f) things.Add(("raider", 5.5f, 0.3f));
        if (small != null) things.Add(("animal", 7.5f, 0.4f));

        DirectionalLight3D sun = _game.Zone.Sky.Sun;
        float reach = 0f, slack = sun.ShadowBias; // (the engine's own, which no setting puts back)
        float[] steps = { 0.05f, 0.1f, 0.2f, 0.3f, 0.45f, 0.6f, 0.8f };
        foreach (string elev in _args.GetValueOrDefault("elevs", "60,30,10").Split(','))
        {
            foreach (int x in SunAt(float.Parse(elev, CultureInfo.InvariantCulture))) yield return x;
            for (int i = 0; i < 4; i++) { Harness.TimeOfDay(_game.Zone, _sunTime); yield return 0; } // (the sky follows the clock a frame late)
            row = (sun.GlobalBasis.Z with { Y = 0f }).Normalized().Cross(Vector3.Up);
            foreach (Action put in placed) put();
            foreach (string variant in _args.GetValueOrDefault("variants", "as set").Split('/'))
            {
                string level = variant.Split(',').FirstOrDefault(p => p.StartsWith("level="))?[6..];
                _game.Settings.Shadows = Enum.Parse<ShadowLevel>(level ?? "High");
                sun.ShadowBias = slack;
                _game.ApplySettings();
                ShadowVary.Apply(_game, variant);
                for (int i = 0; i < 60; i++) { Harness.TimeOfDay(_game.Zone, _sunTime); yield return 0; }
                reach = sun.DirectionalShadowMaxDistance;
                float split = sun.DirectionalShadowSplit1;
                foreach (float back in _args.GetValueOrDefault("backs", "1").Split(',').Select(b => float.Parse(b, CultureInfo.InvariantCulture)))
                {
                    float[] full = null;
                    foreach (var (name, along, half) in things)
                    {
                        Vector3 foot = On(along), away = (sun.GlobalBasis.Z with { Y = 0f }).Normalized() * -1f, side = away.Cross(Vector3.Up);
                        Vector3 eye = foot + (away * 2.4f + side * 2.2f + Vector3.Up * 1.5f) * back;
                        var frames = new Image[2];
                        foreach (int off in new[] { 0, 1 })
                        {
                            (sun.DirectionalShadowMaxDistance, sun.DirectionalShadowSplit1) = off == 1 ? (0.2f, split) : (reach, split);
                            for (int i = 0; i < 12; i++)
                            {
                                Harness.TimeOfDay(_game.Zone, _sunTime);
                                _game.FixedCamera = new Transform3D(Basis.LookingAt((foot + away * 0.4f + Vector3.Up * 0.55f - eye).Normalized(), Vector3.Up), eye);
                                yield return 0;
                            }
                            frames[off] = _game.GetViewport().GetTexture().GetImage();
                        }
                        sun.DirectionalShadowMaxDistance = reach;
                        float Shade(Vector3 p) // how much darker the ground there is for the sun's shadows, 0 to 1
                        {
                            if (deck == 0f) p.Y = _game.Zone.Grounds.Natural(p.X, p.Z);
                            Vector2 on = _game.Camera.UnprojectPosition(p) * frames[0].GetWidth() / _game.GetViewport().GetVisibleRect().Size.X;
                            if (on.X < 0 || on.Y < 0 || on.X >= frames[0].GetWidth() || on.Y >= frames[0].GetHeight()) return 0f;
                            float a = frames[0].GetPixel((int)on.X, (int)on.Y).SrgbToLinear().Luminance, b = frames[1].GetPixel((int)on.X, (int)on.Y).SrgbToLinear().Luminance;
                            return 1f - a / MathF.Max(b, 0.001f);
                        }
                        float Dark(float s) // the darkest spot across its shadow, s from its foot's far edge
                        {
                            float most = 0f, from = name is "block" ? half : name.StartsWith("post") ? half : 0f;
                            for (float w = name == "block" ? 0f : -half; w <= (name == "block" ? 0f : half + 0.001f); w += 0.01f)
                            {
                                Vector3 p = foot + away * (from + s) + side * w;
                                most = MathF.Max(most, Shade(p));
                            }
                            return most;
                        }
                        float[] dark = steps.Select(Dark).ToArray();
                        full ??= dark;
                        float whole = full.Max();
                        GD.Print($"FOOT sun {elev} ({Mathf.RadToDeg(MathF.Asin(sun.GlobalBasis.Z.Y)):F0}) [{variant}{(back == 1f ? "" : $" x{back}")}] {name}: {string.Join(' ', dark.Select((d, i) => $"{steps[i] * 100:F0}cm {d / MathF.Max(whole, 0.01f):P0}"))}{(name == "block" ? $" of {whole:F2}" : "")}");
                        if (name == "post3") // lit ground beside its thin shadow: any stripes the ground throws on itself
                        {
                            float[] lit = Enumerable.Range(0, 60).SelectMany(i => Enumerable.Range(0, 12).Select(k => Shade(foot + side * (0.45f + k * 0.03f) + away * (0.2f + i * 0.02f)))).ToArray();
                            GD.Print($"FOOT sun {elev} [{variant}{(back == 1f ? "" : $" x{back}")}] lit ground: {lit.Average():P1} darker, the darkest {lit.Max():P0}");
                        }
                        Image shot = frames[0];
                        shot.Resize(640, 640 * shot.GetHeight() / shot.GetWidth(), Image.Interpolation.Lanczos);
                        shot.SavePng($"{dir}/{elev}-{variant.Replace(" ", "").Replace("=", "").Replace(",", "+")}-x{back}-{name}.png");
                    }
                }
                foreach (int x in MeasureGpu(60)) yield return x;
                GD.Print($"FOOT sun {elev} [{variant}] GPU {_gpuTotal / Math.Max(1, _gpuFrames):F2} ms a frame");
            }
        }
        _game.FixedCamera = null;
        _game.ApplySettings();
    }
}
