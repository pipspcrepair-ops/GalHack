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
    /// Today's window blocks, for the owner (T7.34's windows row): a hall whose front holds a pane of window-block, one of glass-plated
    /// and a raked row of glass-plated wedges over it, filmed from outside and in, by day and by night; then (--space=1) the same hall
    /// beside the Skiff once it has climbed into orbit. --out=DIR, WHERE-VIEW-TIME.png.
    /// </summary>
    IEnumerable<int> WindowsView()
    {
        string dir = _args.GetValueOrDefault("out", "windows");
        System.IO.Directory.CreateDirectory(dir);
        bool space = Num("space", 0f) > 0.5f;
        if (space)
        {
            foreach (int x in ToOrbit()) yield return x;
            if (!_game.InOrbit) { GD.Print("WINDOWS never reached orbit"); yield break; }
        }
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Windows", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        // A hall twelve wide, four high and seven deep inside; its front (z = 0, facing -z) holds the panes.
        for (int x = -7; x <= 7; x++) for (int y = 0; y <= 5; y++) for (int z = 0; z <= 8; z++)
            if (Math.Abs(x) == 7 || y is 0 or 5 || z is 0 or 8) s.Set(new Int3(x, y, z), plate);
        for (int x = -6; x <= -3; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("window-block")));
        for (int x = -1; x <= 2; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("glass-plated")));
        // The raked row: wedges along the roof's front edge, over flat glass, as a canopy is built (the rover's windscreen's way round).
        for (int x = 4; x <= 6; x++)
        {
            s.Set(new Int3(x, 5, 0), Building.Make(s, cat.Type("glass-plated"), cat.Shape("slope")));
            for (int y = 1; y <= 4; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("glass-plated")));
        }
        s.SetCore(new Int3(6, 1, 7), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 at;
        if (space) at = _game.Camera.GlobalPosition + new Vector3(0f, -4f, -40f); // (ahead of the Skiff where it hangs in orbit)
        else
        {
            Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 20f);
            at = ground + Vector3.Up * 0.5f;
            _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        }
        Vessel v = Vessel.SpawnBase(zone, s, at.ToNumerics(), 0f);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in space ? _drive.Wait(90) : _drive.UntilSettled(60)) yield return x; // (orbit streams no ground)
        string where = space ? "space" : "ground";
        foreach (var (time, when) in space ? new[] { (-1.0, "as-is") } : new[] { (HighSun(_game), "day"), (0.0, "night") })
        {
            if (time >= 0) Harness.TimeOfDay(zone, time);
            foreach (var (view, eye, to) in new[]
            {
                ("outside", new Vector3(-1f, 2.6f, -7f), new Vector3(0f, 2.6f, 0f)), ("outside-wedge", new Vector3(3f, 3.5f, -4f), new Vector3(5f, 4.6f, 0f)),
                ("outside-close", new Vector3(-3.4f, 2.2f, -1.6f), new Vector3(-3.5f, 2.2f, 0f)),
                ("inside", new Vector3(0f, 2.2f, 7.2f), new Vector3(0f, 2.4f, 0f)), ("inside-wedge", new Vector3(3.5f, 2.4f, 3f), new Vector3(5f, 4.8f, 0f)),
                ("inside-close", new Vector3(-3.4f, 2.2f, 1.6f), new Vector3(-3.5f, 2.2f, 0f)),
            })
            {
                Vector3 e = v.ToWorld(eye.ToNumerics()), l = v.ToWorld(to.ToNumerics());
                _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
                foreach (int x in _drive.Wait(40)) yield return x;
                _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{where}-{view}-{when}.png");
            }
        }
        GD.Print($"WINDOWS {where}: shots in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
