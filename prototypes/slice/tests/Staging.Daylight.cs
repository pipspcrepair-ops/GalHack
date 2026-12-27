using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// Daylight indoors at the sun's highest: --view=daylight --out=DIR. A bare room with one doorway, a cabin with one window lit by its
    /// vessel's own field (as in flight), a sealed room and the foot of its walls outside, and the nearest cave's mouth, each looked at from inside
    /// both ways; every wall's brightness printed.
    /// </summary>
    IEnumerable<int> DaylightView()
    {
        string dir = _args.GetValueOrDefault("out", "daylight");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        zone.Game.ClockScale = 0;
        GD.Print($"DAY world {_game.World}");
        Harness.TimeOfDay(zone, HighSun(_game));
        _game.Visor.Visible = false;

        Catalogue cat = zone.Data.Catalogue;
        // A box seven wide, nine deep and three high inside, its opening in the middle of its z = 0 wall.
        Vessel Box(string name, Vector3 at, Func<Int3, bool> open, string pane)
        {
            var s = new Structure(cat) { Name = name, Mode = CoreMode.Base };
            Block plate = Building.Make(s, cat.Type("iron-plated"));
            for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 10; z++)
            {
                var c = new Int3(x, y, z);
                if (Math.Abs(x) != 4 && y is not (0 or 4) && z is not (0 or 10)) continue;
                if (z == 0 && open(c)) { if (pane != null) s.Set(c, Building.Make(s, cat.Type(pane))); }
                else s.Set(c, plate);
            }
            s.SetCore(new Int3(4, 5, 10), Building.Make(s, cat.CoreType), Claim.Sleepers); // (on the roof, out of the pictures)
            s.DirtyChunks.Clear();
            return Vessel.SpawnBase(zone, s, at.ToNumerics(), 0f);
        }
        // beside: a metre past the opening's edge, along its wall (the doorway is one block wide, the window three).
        IEnumerable<int> Look(Vessel v, string name, float beside)
        {
            foreach (var (view, eye, to) in new[]
            {
                ("from-opening", new Vector3(0f, 2.4f, 1.2f), new Vector3(0f, 1.8f, 9f)), ("to-opening", new Vector3(0f, 2.4f, 8.8f), new Vector3(0f, 1.8f, 1f)),
                ("corner", new Vector3(2.9f, 2.6f, 8.6f), new Vector3(-2.2f, 1.6f, 1.2f)),
            })
            {
                Vector3 at = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
                _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
                foreach (int x in _drive.Wait(90)) yield return x; // (the eye's own opening settles)
                Image image = _game.GetViewport().GetTexture().GetImage();
                image.SavePng($"{dir}/{name}-{view}.png");
                foreach (var (what, p) in new[]
                {
                    ("the opening's wall, 1 m beside it", new Vector3(-beside, 1.8f, 0.5f)), ("the opening's wall, its corner", new Vector3(-3.1f, 1.8f, 0.5f)),
                    ("the facing wall", new Vector3(0f, 1.8f, 9.5f)), ("the facing wall, its corner", new Vector3(-3.1f, 1.8f, 9.5f)),
                    ("a side wall, 2 m in", new Vector3(-3.5f, 1.8f, 2.5f)), ("a side wall, 7 m in", new Vector3(-3.5f, 1.8f, 7.5f)),
                    ("the floor, 2 m in", new Vector3(0f, 0.5f, 2.5f)), ("the floor, 7 m in", new Vector3(0f, 0.5f, 7.5f)), ("the ceiling, 2 m in", new Vector3(0f, 3.5f, 2.5f)),
                })
                    if (Bright(image, v.ToWorld(p.ToNumerics())) is { } lum) GD.Print($"DAY {name} {view}: {what} {lum:F3}");
            }
        }
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z - 16f) + Vector3.Up * 0.2f).ToNumerics());
        // --shift=S: the room's blocks stand S of a metre off the world's whole metres, 0 as a blueprint's base is set down (BuildTool.FindSite).
        if (_args.ContainsKey("shift")) ground = new Vector3(MathF.Round(ground.X) + (float)Num("shift", 0), ground.Y, MathF.Round(ground.Z) + (float)Num("shift", 0));
        Vessel room = Box("Room", ground + Vector3.Up * 0.5f, c => c.X == 0 && (c.Y is 1 or 2), null);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (int x in Look(room, "room", 1.5f)) yield return x;
        Vessel cabin = Box("Cabin", ground + new Vector3(24f, 0.5f, 0f), c => Math.Abs(c.X) <= 1 && (c.Y is 2 or 3), "glass-plated");
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        zone.Light.Active = false; // its own field, as it has in flight
        foreach (int x in Look(cabin, "cabin", 2.5f)) yield return x;
        zone.Light.Active = true;
        zone.Light.Touch();
        // One with no opening at all, from inside, and the foot of its wall from outside, in the open.
        Vessel shut = Box("Sealed", ground + new Vector3(-24f, 0.5f, 0f), _ => false, null);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (int x in Look(shut, "sealed", 1.5f)) yield return x;
        foreach (var (side, eye, to) in new[] { ("front", new Vector3(3f, 2.2f, -6f), new Vector3(-1f, 0.8f, -0.5f)), ("side", new Vector3(10f, 2.2f, 3f), new Vector3(4.5f, 0.8f, 6f)) })
        {
            Vector3 at = shut.ToWorld(eye.ToNumerics()), look = shut.ToWorld(to.ToNumerics());
            at.Y = MathF.Max(at.Y, zone.Grounds.Natural(at.X, at.Z) + 1.2f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
            foreach (int x in _drive.Wait(90)) yield return x;
            foreach (int x in Shot($"{dir}/foot-{side}.png")) yield return x;
        }

        if (NearestCave(_game) is { } cave)
        {
            Vector3 Eye(int i) => cave.Line[Math.Min(i, cave.Line.Length - 1)] + Vector3.Up * 1.2f;
            int into = Math.Max(2, (cave.Line.Length - 1) / 3);
            foreach (var (view, from, to) in new[] { ("into", 0, 3), ("out", into, 0), ("on", into, into + 3) })
            {
                foreach (int x in DarkAt(Eye(from), Eye(to))) yield return x;
                Harness.TimeOfDay(zone, HighSun(_game));
                foreach (int x in _drive.Wait(90)) yield return x;
                foreach (int x in Shot($"{dir}/cave-{view}.png")) yield return x;
            }
            GD.Print($"DAY cave mouth {cave.Mouth}, {cave.Line.Length} steps, {cave.Line[0].DistanceTo(cave.Line[^1]):F0} m");
        }
        else GD.Print("DAY no cave mouth near on this world");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>How bright a spot in the world is drawn in a picture just taken (a few pixels round it), or null if it is out of the picture.</summary>
    float? Bright(Image image, Vector3 at)
    {
        Camera3D camera = _game.GetViewport().GetCamera3D();
        if (camera.IsPositionBehind(at)) return null;
        Vector2 p = camera.UnprojectPosition(at) * new Vector2(image.GetWidth(), image.GetHeight()) / _game.GetViewport().GetVisibleRect().Size;
        if (p.X < 6 || p.Y < 6 || p.X > image.GetWidth() - 7 || p.Y > image.GetHeight() - 7) return null;
        float sum = 0f;
        for (int y = -5; y <= 5; y++) for (int x = -5; x <= 5; x++) sum += image.GetPixel((int)p.X + x, (int)p.Y + y).Luminance;
        return sum / 121f;
    }
}
