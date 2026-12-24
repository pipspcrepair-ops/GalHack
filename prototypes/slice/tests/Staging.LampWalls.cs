using System;
using System.Collections.Generic;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>"lampwalls": what a lamp's light goes through (LampRooms), a picture a case into --out, with how bright each is on the screen.</summary>
public partial class Staging
{
    IEnumerable<int> LampWallsView()
    {
        string dir = _args.GetValueOrDefault("out", "lampwalls");
        System.IO.Directory.CreateDirectory(dir);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Vector3 spot = Play.FlatSpot(_game.Start, 70f, span: 24f);
        var v = LampRooms.Build(_game, spot, 0.4f);
        Structure s = v.Structure;
        Playthrough.Clearing(_game.Zone, spot, 40f); // STAGING: the trees felled
        Vector3 At(float x, float y, float z) => v.ToWorld(new System.Numerics.Vector3(x, y, z) * s.Grid.CellSize);
        var feet = _game.Doors.Feet;
        _game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by the door till one is
        _game.Survivor.PlaceOutside((At(12.5f, 0.6f, -2.5f) + Vector3.Up * 0.3f).ToNumerics()); // (outside, by its machines)
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        _game.Visor.Visible = false;
        IEnumerable<int> Case(string name, Vector3 from, Vector3 to)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            _game.FixedCamera = new Transform3D(Basis.LookingAt((to - from).Normalized(), Vector3.Up), from);
            foreach (int x in _drive.Wait(90)) yield return x;
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
            Image seen = _game.GetViewport().GetTexture().GetImage();
            seen.Resize(64, 36, Image.Interpolation.Lanczos);
            double sum = 0;
            for (int y = 0; y < 36; y++) for (int x = 0; x < 64; x++) sum += seen.GetPixel(x, y).SrgbToLinear().Luminance;
            GD.Print($"LAMPWALLS {name}: {sum / (64 * 36):F4} (powered {v.Powered})");
        }
        Vector3 past = At(4.6f, 2.1f, 10.6f), door = At(2.6f, 1f, 6f), under = At(4.8f, 2.4f, 4.8f), floor = At(1.6f, 0.5f, 1.8f);
        foreach (int x in Case("1-lit-room", At(4.8f, 2.4f, 4.8f), At(2f, 1f, 1f))) yield return x;
        foreach (int x in Case("2-past-shut-door", past, door)) yield return x;
        _game.Doors.Feet = () => new[] { At(2.5f, 0.6f, 6.8f) };
        foreach (int x in Case("3-past-open-door", past, door)) yield return x;
        _game.Doors.Feet = feet; // (the sleeper outside, far enough off for it to shut)
        foreach (int x in Case("4-door-shut-again", past, door)) yield return x;
        foreach (int x in Case("5-past-a-pane", At(10.6f, 2.1f, 4.6f), At(6f, 1f, 2.6f))) yield return x;
        LampRooms.Switch(v, LampRooms.Lit, false);
        foreach (int x in Case("6-under-a-lit-room", under, floor)) yield return x;
        v.Hits.Shot(LampRooms.Floor, new System.Numerics.Vector3(2f, 4.5f, 2f), System.Numerics.Vector3.UnitY, 1e5f, GalHack.Structures.DamageType.Kinetic);
        foreach (int x in Case("7-under-a-hole-in-its-floor", under, floor)) yield return x;
        GD.Print($"LAMPWALLS the block of the floor is gone: {!s.Has(LampRooms.Floor)}");
        LampRooms.Switch(v, LampRooms.Above, false);
        foreach (int x in Case("8-every-lamp-off", under, floor)) yield return x;
        _game.Doors.Feet = feet;
    }
}
