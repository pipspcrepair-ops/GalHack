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
    /// What can be stencilled on a face (<see cref="Stencils"/>), painted on a base's plating: a wall of the sign set and the counted marks,
    /// a block with the arrow on every side, the four turns beside it, and a run of each wing's deck markers. Seen from 5 m and close to. --dir=DIR.
    /// </summary>
    IEnumerable<int> StencilsView()
    {
        string dir = _args.GetValueOrDefault("dir", "stencils");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Stencils", Mode = CoreMode.Base };
        void Plate(int x, int y, int z) => s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        // The wall looks along -z, so its reader's left is +x: the names run from there.
        const int Wide = 18, High = 6;
        for (int x = 0; x < Wide; x++) for (int y = 0; y <= High + 1; y++) Plate(x, y, 0);
        uint[] coats = { 0xe9dfc4, 0xe85d04, 0x2b2d42, 0x0a9396 };
        for (int i = 0; i < Wide * High && i < Stencils.Names.Count; i++)
        {
            int x = i % Wide, y = i / Wide;
            uint coat = coats[(x / 3 + y) % 4];
            if (Stencils.Names[i].Contains("_main")) break;
            Building.PaintFace(s, new Int3(Wide - 1 - x, High - y, 0), Dir.NegZ, Paint.Solid(coat).WithStencil(Stencils.Names[i], coat == 0xe9dfc4 ? 0x2b2d42u : 0xf4f1e8u));
        }
        // The arrow on every side of a block on a post, and its four turns.
        for (int y = 0; y <= 1; y++) Plate(22, y, -2);
        Plate(22, 2, -2);
        foreach (Dir d in Dirs.All) Building.PaintFace(s, new Int3(22, 2, -2), d, Paint.Solid(0xf4a100).WithStencil(d.Axis() == 1 ? "quarters" : "arrow", 0x1b1b1b));
        for (int i = 0; i < 4; i++)
        {
            for (int y = 0; y <= 2; y++) Plate(28 - i, y, 0);
            Building.PaintFace(s, new Int3(28 - i, 2, 0), Dir.NegZ, Paint.Solid(0xe9dfc4).WithStencil("arrow", 0xc1121f, i));
        }
        // A passage's wall with each wing's marker run along it, its deck counted at every third block.
        string[] wings = { "cobalt", "orange", "yellow", "green", "magenta", "white" };
        for (int x = 0; x < 15; x++) for (int y = 0; y <= 7; y++) Plate(x - 20, y, 0);
        for (int w = 0; w < wings.Length; w++)
            for (int x = 0; x < 15; x++)
                Building.PaintFace(s, new Int3(x - 20, 6 - w, 0), Dir.NegZ, Paint.Solid(0xb9b4a4)
                    .WithStencil(x % 3 == 1 ? $"{wings[w]}_{(w % 2 == 0 ? "up" : "down")}{w + x / 3 * 2 + 1}" : $"{wings[w]}_main", 0x2b2d42));
        for (int x = -20; x <= 28; x++) if (!s.Has(new Int3(x, 0, 0))) Plate(x, 0, 0);
        for (int z = -2; z <= -1; z++) if (!s.Has(new Int3(22, 0, z))) Plate(22, 0, z);
        s.SetCore(new Int3(8, 1, 1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 30f), at = ground + Vector3.Up * 0.5f;
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        // Turned so the painted faces look at the sun, at an hour it stands about 35 degrees up.
        double hour = Enumerable.Range(0, 96).Select(i => i / 96.0).OrderBy(t => MathF.Abs(zone.Sky.SunAt(t).Y - 0.57f)).First();
        var sun = zone.Sky.SunAt(hour);
        Vessel v = Vessel.SpawnBase(zone, s, at.ToNumerics(), MathF.Atan2(-sun.X, -sun.Z));
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        Harness.TimeOfDay(zone, hour);
        foreach (var (view, eye, to) in new[]
        {
            ("signs-left", new Vector3(14.5f, 3.5f, -5.5f), new Vector3(14.5f, 3.5f, 0f)), ("signs-middle", new Vector3(8.5f, 3.5f, -5.5f), new Vector3(8.5f, 3.5f, 0f)),
            ("signs-right", new Vector3(2.5f, 3.5f, -5.5f), new Vector3(2.5f, 3.5f, 0f)), ("signs-far", new Vector3(8.5f, 4f, -24f), new Vector3(8.5f, 3.5f, 0f)),
            ("signs-close", new Vector3(16f, 5.6f, -1.5f), new Vector3(16f, 5.6f, 0f)),
            ("sides-front-left", new Vector3(24.6f, 4.1f, -5f), new Vector3(22f, 2f, -2f)), ("sides-front-right", new Vector3(19.4f, 4.1f, -5f), new Vector3(22f, 2f, -2f)),
            ("sides-back", new Vector3(20.6f, 2.9f, 0.6f), new Vector3(22f, 2f, -2f)), ("turns", new Vector3(26.5f, 2f, -4f), new Vector3(26.5f, 2f, 0f)),
            ("decks", new Vector3(-13f, 3.6f, -9f), new Vector3(-13f, 3.6f, 0f)),
        })
        {
            Vector3 e = v.ToWorld(eye.ToNumerics()), l = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
            foreach (int x in _drive.Wait(40)) yield return x;
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{view}.png");
        }
        GD.Print($"STENCILS shots in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
