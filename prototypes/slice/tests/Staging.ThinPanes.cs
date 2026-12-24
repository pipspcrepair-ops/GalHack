using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// The thin shapes as windows: a shelf of all eleven, each alone in front and two together behind, in glass-plated, and one of window-block, by day.
    /// --set=slant: the slanted and round shapes whose corners reach furthest in, on the same shelf.
    /// --dir=DIR --name=NAME: NAME-left.png, NAME-right.png and NAME-steel.png; and a sheet of plates and one of frames, each with a hole in it (NAME-hole.png, NAME-hole-frame.png).
    /// </summary>
    IEnumerable<int> ThinPanesView()
    {
        string dir = _args.GetValueOrDefault("dir", "thin"), name = _args.GetValueOrDefault("name", "thin");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        _game.ClockScale = 0;
        Harness.TimeOfDay(zone, HighSun(_game));
        Catalogue cat = zone.Data.Catalogue;
        string[] shapes = { "plate", "plate-l", "plate-tri", "plate-round", "pipe-flange", "frame", "frame-face", "truss", "truss-panel", "rail", "rail-corner" };
        if (_args.GetValueOrDefault("set") == "slant")
            shapes = new[] { "slope", "slope-to-steep", "slope-to-steep-mirrored", "valley-45", "valley-1-2-low", "valley-1-3-low", "round-valley", "cylinder-cube", "slope-to-round-corner", "slope-to-round-corner-mirrored", "invcorner" };
        var s = new Structure(cat) { Name = "Thin panes", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        int long_ = shapes.Length * 2;
        for (int x = 0; x <= long_; x++) for (int z = 0; z <= 10; z++) for (int y = 0; y <= (z < 6 ? 0 : 1); y++) s.Set(new Int3(x, y, z), plate);
        for (int i = 0; i < shapes.Length; i++)
        {
            int x = 1 + i * 2;
            s.Set(new Int3(x, 1, 1), Building.Make(s, cat.Type("glass-plated"), cat.Shape(shapes[i])));
            foreach (int z in new[] { 3, 4 }) s.Set(new Int3(x, 1, z), Building.Make(s, cat.Type("glass-plated"), cat.Shape(shapes[i])));
            s.Set(new Int3(x, 2, 7), Building.Make(s, cat.Type("window-block"), cat.Shape(shapes[i])));
        }
        // Two sheets, 5 m by 4 m, a hole of an L of three cells in each: its corners turn in and out.
        foreach (var (shape, x0) in new[] { ("plate", 3), ("frame-face", 13) })
            for (int x = -1; x <= 5; x++)
                for (int z = 11; z <= 17; z++)
                {
                    s.Set(new Int3(x0 + x, 0, z), plate);
                    if (x is >= 0 and < 5 && z is >= 13 and < 17 && (x, z) is not ((2, 14) or (2, 15) or (3, 14))) s.Set(new Int3(x0 + x, 1, z), Building.Make(s, cat.Type("glass-plated"), cat.Shape(shape)));
                }
        s.SetCore(new Int3(1, 2, 10), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        Playthrough.Clearing(zone, ground, 60f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 24f) + Vector3.Up * 0.2f).ToNumerics());
        Vessel v = Vessel.SpawnBase(zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (var (what, eye, to) in new[]
        {
            ("left", new Vector3(6f, 3.6f, -2.6f), new Vector3(6f, 0.9f, 2.4f)), ("right", new Vector3(17f, 3.6f, -2.6f), new Vector3(17f, 0.9f, 2.4f)),
            ("steel", new Vector3(11f, 6.5f, 0.5f), new Vector3(11f, 1.6f, 7f)),
            ("hole", new Vector3(5f, 4.2f, 11.6f), new Vector3(5.4f, 0.7f, 14.6f)), ("hole-frame", new Vector3(15f, 4.2f, 11.6f), new Vector3(15.4f, 0.7f, 14.6f)),
        })
        {
            Vector3 e = v.ToWorld(eye.ToNumerics()), l = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
            foreach (int x in _drive.Wait(30)) yield return x;
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}-{what}.png");
        }
        GD.Print($"THIN PANES: shots in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
