using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Places;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// The paint gun's work: the same row on a base and on a ship, a block, devices and deco pieces, bare in front and painted behind;
    /// then the gun in hand on a wall, and its pages of paints. --dir=DIR.
    /// </summary>
    IEnumerable<int> PaintsView()
    {
        string dir = _args.GetValueOrDefault("dir", "paints");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        Paint teal = Paint.Solid(0x0a9396).WithPattern(Pattern.Stripes, 0xf4f1e8), orange = Paint.Solid(0xe85d04).WithStencil("arrow", 0xf4f1e8),
            hazard = Paint.Solid(0xf4a100).WithPattern(Pattern.Hazard, 0x1b1b1b) with { Grime = 2 }, glow = Paint.Lit(LampShape.Strip, LightSettings.Make(0x39d0ff));
        Paint[] coats = { teal, orange, hazard, glow };
        string[] devices = { "container-t1", "generator-t1", "command-chair", "healing-booth" };
        string[] pieces = { "cargo-crate", "ship-locker", "office-desk", "junction-box" };

        Structure Row(CoreMode mode)
        {
            var s = new Structure(cat) { Name = "Paints", Mode = mode };
            for (int x = 0; x < 16; x++) for (int z = 0; z < 9; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            s.SetCore(new Int3(15, 1, 8), Building.Make(s, cat.CoreType), Claim.Sleepers);
            for (int line = 0; line < 2; line++)
                for (int i = 0; i < devices.Length; i++)
                {
                    var at = new Int3(1 + i * 4, 1, line * 5 + 1);
                    if (cat.TryGetType(devices[i], out BlockType t)) s.Set(at, Building.Make(s, t));
                    var block = new Int3(3 + i * 4, 1, line * 5 + 1);
                    if (!s.Has(block)) s.Set(block, Building.Make(s, cat.Type("iron-plated")));
                    if (line == 0) continue;
                    foreach (Dir d in Dirs.All) { Building.PaintFace(s, at, d, coats[i]); Building.PaintFace(s, block, d, coats[i]); }
                }
            s.DirtyChunks.Clear();
            return s;
        }
        void Dress(Vessel v)
        {
            for (int line = 0; line < 2; line++)
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (!Decor.Shared.Catalogue.TryGet(pieces[i], out var piece)) { GD.Print($"PAINTS: no piece {pieces[i]}"); continue; }
                    bool wall = piece.Mount == GalHack.Items.DecoMount.Wall;
                    // Floor pieces stand in front of the row; a wall piece hangs on the front of the row's block.
                    Int3 on = wall ? new Int3(3 + i * 4, 1, line * 5 + 1) : new Int3(1 + i * 4, 0, line * 5), next = wall ? on + new Int3(0, 0, -1) : on + new Int3(0, 1, 0);
                    var plan = _game.Builder.PlanDeco(v, piece, on, next, 0);
                    if (plan.Why != null) { GD.Print($"PAINTS: {plan.Why}"); continue; }
                    DecoPlaced d = v.AddDeco(piece.Id, next, 0, plan.Cells, plan.Local);
                    if (line == 1) foreach (Dir side in Dirs.All) v.PaintDeco(d, side, coats[i]);
                }
        }
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 36f), at = ground + Vector3.Up * 0.5f;
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        double hour = Enumerable.Range(0, 96).Select(i => i / 96.0).OrderBy(t => MathF.Abs(zone.Sky.SunAt(t).Y - 0.57f)).First();
        var sun = zone.Sky.SunAt(hour);
        float turned = MathF.Atan2(-sun.X, -sun.Z);
        Vessel home = Vessel.SpawnBase(zone, Row(CoreMode.Base), at.ToNumerics(), turned);
        Vector3 aside = home.ToWorld(new Vector3(26f, 1.5f, 0f).ToNumerics());
        Vessel ship = Vessel.Spawn(zone, Row(CoreMode.Flight), aside.ToNumerics(), turned, landed: true);
        foreach (Vessel v in new[] { home, ship }) Dress(v);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        Harness.TimeOfDay(zone, hour);
        IEnumerable<int> Shot(string view, Vessel v, Vector3 eye, Vector3 to)
        {
            Vector3 e = v.ToWorld(eye.ToNumerics()), l = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
            foreach (int x in _drive.Wait(40)) yield return x;
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{view}.png");
        }
        foreach (var (name, v) in new[] { ("base", home), ("ship", ship) })
        {
            foreach (int x in Shot($"{name}-all", v, new Vector3(7.5f, 7f, -7f), new Vector3(7.5f, 1f, 4f))) yield return x;
            foreach (int x in Shot($"{name}-left", v, new Vector3(3.5f, 3f, 1.8f), new Vector3(3.5f, 1.2f, 6f))) yield return x;
            foreach (int x in Shot($"{name}-right", v, new Vector3(11.5f, 3f, 1.8f), new Vector3(11.5f, 1.2f, 6f))) yield return x;
        }
        // The gun in hand, on a painted block of the base; then its pages.
        _game.FixedCamera = null;
        _game.ThirdPerson = false;
        _game.Visor.Visible = true;
        Vector3 aim = home.ToWorld(new System.Numerics.Vector3(3f, 1f, 5.5f));
        _game.Survivor.PlaceOutside(home.ToWorld(new System.Numerics.Vector3(3f, 0.55f, 2.6f)).ToNumerics());
        foreach (int x in Play.PaintGun()) yield return x;
        _game.Builder.PickPaint("base:0a9396");
        _game.Builder.PickPaint("stencil:arrow");
        foreach (int x in _drive.LookAt(aim, 30)) yield return x;
        _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/gun.png");
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(10)) yield return x;
        for (int i = 0; i < _game.Menu.Tiles.Pages.Count; i++)
        {
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/page-{i + 1}.png");
            foreach (int x in _drive.Tap(Key.N)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        GD.Print($"PAINTS shots in {dir}");
    }
}
