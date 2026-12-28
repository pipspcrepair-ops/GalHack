using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// DaylightTest's room with a doorway a block wide at the sun's highest, looked at from its doorway in and lit by nothing else: a base square on the
    /// world's metres, one turned, one leaning, a craft landed, one leaning in the ground with its doorway against rock, and the first sealed. And the foot
    /// of a wall in the open, on the metres and off them. --view=doorway --out=DIR: rooms.png and foot.png, 800 px wide. Prints how bright each is drawn.
    /// </summary>
    IEnumerable<int> DoorwayView()
    {
        string dir = _args.GetValueOrDefault("out", "doorway");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        zone.Game.ClockScale = 0;
        Harness.TimeOfDay(zone, HighSun(_game));
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f), corner = new(MathF.Round(ground.X) + 0.5f, MathF.Round(ground.Y) + 2.5f, MathF.Round(ground.Z) + 0.5f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z - 16f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;

        Vessel Stand(GalHack.Structures.Structure s, Vector3 at, float turn, float lean, bool craft = false)
        {
            Vessel v = Vessel.SpawnBase(zone, TestRows.Ours(s), at.ToNumerics(), Mathf.DegToRad(turn));
            if (craft) v.SwitchMode(CoreMode.Flight);
            if (lean == 0f) return v;
            v.Body.InParentRotation = (new Basis(new Vector3(1f, 0f, 0.4f).Normalized(), Mathf.DegToRad(lean)) * new Basis(Vector3.Up, Mathf.DegToRad(turn))).GetRotationQuaternion().ToNumerics();
            v.Binding.Teleport();
            return v;
        }
        Image sheet = null;
        IEnumerable<int> Shot(string file, int cell, int cells, Vessel v, System.Numerics.Vector3 eye, System.Numerics.Vector3 to, string name, params Vector3[] at)
        {
            Vector3 from = v.ToWorld(eye), look = v.ToWorld(to);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - from).Normalized(), Vector3.Up), from);
            zone.Light.Touch();
            foreach (int x in _drive.Wait(150)) yield return x;
            Image image = _game.GetViewport().GetTexture().GetImage();
            GD.Print($"DOORWAY {name}: {string.Join(", ", at.Select(p => Bright(image, v.ToWorld(p.ToNumerics()))?.ToString("F3") ?? "out of sight"))}");
            const int W = 400, H = 225;
            sheet ??= Image.CreateEmpty(W * 2, H * ((cells + 1) / 2), false, Image.Format.Rgb8);
            image.Convert(Image.Format.Rgb8);
            image.Resize(W, H, Image.Interpolation.Lanczos);
            sheet.BlitRect(image, new Rect2I(0, 0, W, H), new Vector2I(cell % 2 * W, cell / 2 * H));
            if (cell == cells - 1) { sheet.SavePng($"{dir}/{file}.png"); sheet = null; }
        }

        int n = 0;
        foreach (var (name, turn, lean, craft, deep, door) in new[] { ("a base square on the metres", 0f, 0f, false, 0f, true), ("turned 35 degrees", 35f, 0f, false, 0f, true), ("leaning 10 degrees", 20f, 10f, false, 0f, true),
            ("a craft landed, turned 50", 50f, 0f, true, 0f, true), ("in the ground, leaning", 35f, 10f, false, 9f, true), ("sealed, turned 35", 35f, 0f, false, 0f, false) })
        {
            Vessel v = Stand(DaylightTest.Room(cat, door), corner + new Vector3(turn != 0f ? 0.3f : 0f, (lean != 0f ? 1.6f : 0f) - deep, turn != 0f ? 0.4f : 0f), turn, lean, craft);
            if (deep > 0f) for (int x = -4; x <= 4; x++) for (int y = 0; y <= 5; y++) for (int z = 0; z <= 10; z++) v.ClearGround(new Int3(x, y, z));
            foreach (int x in Shot("rooms", n++, 6, v, new(2.9f, 2.6f, 1.2f), new(-1.5f, 1.4f, 8f), $"{name}: floor 3 m in, 6 m in, a side wall, the facing wall", new(0f, 0.5f, 3.5f), new(0f, 0.5f, 6.5f), new(-3.5f, 1.8f, 5f), new(0f, 1.8f, 9.5f))) yield return x;
            zone.Remove(v);
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        // A wall three high on a slab: its foot from a couple of metres off.
        n = 0;
        foreach (var (name, off, turn) in new[] { ("a wall on the metres", 0f, 0f), ("half a metre off them", 0.5f, 0f), ("a quarter off", 0.25f, 0f), ("turned 35", 0.3f, 35f) })
        {
            var slab = new GalHack.Structures.Structure(cat) { Name = "Slab", Mode = CoreMode.Base };
            Block plain = Building.Make(slab, cat.Type("base-block"));
            for (int x = 0; x < 14; x++) for (int z = 0; z < 5; z++) { if (x + z > 0) slab.Set(new Int3(x, 0, z), plain); if (z == 4 || x == 9) for (int y = 1; y <= 3; y++) slab.Set(new Int3(x, y, z), plain); }
            slab.SetCore(Int3.Zero, Building.Make(slab, cat.CoreType), GalHack.Claims.Claim.Sleepers);
            slab.DirtyChunks.Clear();
            Vessel v = Stand(slab, corner + new Vector3(off - 6f, off - 1f, off), turn, 0f);
            foreach (int x in Shot("foot", n++, 4, v, new(5.2f, 2.1f, 1f), new(7.2f, 0.8f, 3.4f), $"{name}: the wall 0.05, 0.15, 0.5, 1 and 2 m up, the floor 0.1 and 0.6 m from it", new(6.5f, 0.55f, 3.5f), new(6.5f, 0.65f, 3.5f), new(6.5f, 1f, 3.5f), new(6.5f, 1.5f, 3.5f), new(6.5f, 2.5f, 3.5f), new(6.5f, 0.5f, 3.4f), new(6.5f, 0.5f, 2.9f))) yield return x;
            zone.Remove(v);
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
