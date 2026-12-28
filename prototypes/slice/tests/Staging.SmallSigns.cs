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
    /// --view=smallsigns --dir=DIR: a sign plate for every sign of the set on a wall, painted all over with it as a blueprint's are: a third of
    /// them a picture, from the front, from both sides and from above.
    /// </summary>
    IEnumerable<int> SmallSignsView()
    {
        string dir = _args.GetValueOrDefault("dir", "smallsigns");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Small signs", Mode = CoreMode.Base };
        // The wall looks along -z, so its reader's left is +x: the names run from there.
        string[] signs = Stencils.Names.Take(Stencils.Names.ToList().IndexOf("workshop") + 1).ToArray();
        const int High = 6;
        int wide = (signs.Length + High - 1) / High;
        for (int x = 0; x < wide; x++) for (int y = 0; y <= High; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("iron-plated")));
        for (int i = 0; i < signs.Length; i++)
        {
            var plate = new DecoRecord { Piece = "sign-plate", At = new Int3(wide - 1 - i / High, High - i % High, -1), On = Dir.NegZ };
            foreach (Dir d in Dirs.All) plate.Paint[d] = s.Palette.Intern(Paint.Solid(0xd8d3c6).WithStencil(signs[i], 0x14171a));
            s.Decos.Add(plate);
        }
        s.SetCore(new Int3(wide / 2, 1, 1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        // Turned so the plates look at the sun, at an hour it stands about 35 degrees up.
        double hour = Enumerable.Range(0, 96).Select(i => i / 96.0).OrderBy(t => MathF.Abs(zone.Sky.SunAt(t).Y - 0.57f)).First();
        Vector3 sun = zone.Sky.SunAt(hour);
        Vessel v = Vessel.SpawnBase(zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), MathF.Atan2(-sun.X, -sun.Z));
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        while (v.PendingDecos > 0) yield return 0; // (its plates stand up one a tick)
        Harness.TimeOfDay(zone, hour);
        for (int third = 0; third < 3; third++)
        {
            float mid = wide - 0.5f - wide * (third + 0.5f) / 3f;
            foreach (var (from, off) in new[] { ("front", new Vector3(0f, 0f, -5f)), ("left", new Vector3(4.2f, 0f, -2.4f)), ("right", new Vector3(-4.2f, 0f, -2.4f)), ("above", new Vector3(0f, 4.6f, -2.4f)) })
            {
                Vector3 to = new(mid, 3.5f, -0.75f), e = v.ToWorld((to + off).ToNumerics()), l = v.ToWorld(to.ToNumerics());
                _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
                foreach (int x in _drive.Wait(30)) yield return x;
                _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{from}-{third + 1}.png");
            }
        }
        GD.Print($"SMALL SIGNS {signs.Length} signs, {_game.GetTree().GetNodeCount()} nodes, shots in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
