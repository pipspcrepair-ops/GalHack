using System;
using System.Collections.Generic;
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
    /// One spotlight on a wall, shining on another fourteen metres off, at night: --view=beam --out=DIR, seen from the side and from
    /// behind it, in space with --space=1, else on the ground (--type=barren: an airless world's): its beam shows only in air, its spot anywhere.
    /// </summary>
    IEnumerable<int> BeamView()
    {
        string dir = _args.GetValueOrDefault("out", "beam");
        System.IO.Directory.CreateDirectory(dir);
        if (_args.ContainsKey("space")) foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        var zone = _game.Zone;
        bool space = !zone.HasGround;
        if (!space)
        {
            Harness.TimeOfDay(zone, Num("time", 0f));
            zone.Weather.Sim.Snap(WeatherKind.Clear);
            zone.Weather.Bridge.Calm = true;
            zone.Wildlife.Frozen = true;
        }
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Beam", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        for (int x = -7; x <= 7; x++) for (int z = -5; z <= 5; z++) s.Set(new Int3(x, 0, z), plate);
        for (int y = 1; y <= 9; y++) for (int z = -5; z <= 5; z++) { s.Set(new Int3(7, y, z), plate); if (y <= 5 && Math.Abs(z) <= 1) s.Set(new Int3(-7, y, z), plate); }
        s.Set(new Int3(-6, 4, 0), Building.Make(s, cat.Type("spotlight"), rot: LampCraft.Rot(Dir.PosY, Dir.NegX)));
        s.SetCore(new Int3(-7, 1, 4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 at = space ? _game.Survivor.WorldEye() + new Vector3(0f, 0f, -60f) : Play.FlatSpot(_game.Start, 70f, span: 24f) + Vector3.Up * 0.5f;
        Vessel v = Vessel.SpawnBase(zone, s, at.ToNumerics(), 0f);
        if (!space) _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(at.X, at.Z + 22f) + Vector3.Up * 0.2f).ToNumerics());
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        if (!space) foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        foreach (var (name, eye, to) in new[] { ("side", new Vector3(1f, 4.5f, 15f), new Vector3(0.3f, 4f, 0f)), ("behind", new Vector3(-12f, 7.5f, 5f), new Vector3(3f, 3.5f, 0f)) })
        {
            Vector3 from = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - from).Normalized(), Vector3.Up), from);
            foreach (int x in _drive.Wait(90)) yield return x;
            GD.Print($"BEAM {name}: in {(space ? "space" : zone.Spec.Archetype.ToString())}, powered {v.Powered}, air at the lamp {v.AirShareAt(new Int3(-6, 4, 0), new Vector3(-6f, 4f, 0f)):F2}");
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
