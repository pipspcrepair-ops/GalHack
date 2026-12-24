using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// A room's lamps switched on at night, filmed over their first frames: --view=warmup --out=DIR, on-NN.png a frame apart from the
    /// switch, and each frame's time and brightness printed (WARM lines), so a warm-up shows beside a snap.
    /// </summary>
    IEnumerable<int> WarmUpView()
    {
        string dir = _args.GetValueOrDefault("out", "warmup");
        System.IO.Directory.CreateDirectory(dir);
        Harness.TimeOfDay(_game.Zone, 0f);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Warm-up", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        static int Rot(Dir up, Dir back) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.PosY) == up);
        // One room seven metres square and four high inside, a lamp in its ceiling and one on its far wall.
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 5; y++) for (int z = -4; z <= 4; z++)
            if (Math.Abs(x) == 4 || Math.Abs(z) == 4 || y is 0 or 5) s.Set(new Int3(x, y, z), wall);
        s.Set(new Int3(0, 4, 0), Building.Make(s, cat.Type("light"), rot: Rot(Dir.PosZ, Dir.PosY)));
        s.Set(new Int3(0, 3, 3), Building.Make(s, cat.Type("light"), rot: Rot(Dir.PosY, Dir.PosZ)));
        s.SetCore(new Int3(-3, 1, -3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 14f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 12f) + Vector3.Up * 0.2f).ToNumerics());
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        Vector3 at = v.ToWorld(new System.Numerics.Vector3(-3.2f, 2.2f, -3.2f)), look = v.ToWorld(new System.Numerics.Vector3(1f, 2.8f, 3f));
        _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
        v.LightsOn = false;
        foreach (int x in _drive.Wait(30)) yield return x;
        var frames = new List<(double T, Image I, float Energy)>();
        double from = BlockMaterials.LampClock;
        v.LightsOn = true;
        for (int i = 0; i < 14; i++)
        {
            yield return 0;
            float energy = v.Drawn.FindChildren("*", "OmniLight3D", true, false).OfType<OmniLight3D>().Select(l => l.LightEnergy).DefaultIfEmpty(0f).Max();
            frames.Add(((BlockMaterials.LampClock - from + 3600.0) % 3600.0, _game.GetViewport().GetTexture().GetImage(), energy));
        }
        for (int i = 0; i < frames.Count; i++)
        {
            frames[i].I.SavePng($"{dir}/on-{i:00}.png");
            GD.Print($"WARM frame {i}: {frames[i].T * 1000:F0} ms after the switch, the lamp's light at {frames[i].Energy:F2}");
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
