using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>"lampship": a craft's rooms by its own lamps at night (--plan=FILE), a picture a room into --out, with what each frame took to draw.</summary>
public partial class Staging
{
    IEnumerable<int> LampShipView()
    {
        string dir = _args.GetValueOrDefault("out", "lampship");
        System.IO.Directory.CreateDirectory(dir);
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        Structure s = GalHack.Structures.Blueprint.Load(FileAccess.GetFileAsString(_args["plan"]), zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: {_args["plan"]} doesn't load: {string.Join("; ", errors)}");
        GD.Print($"LAMPSHIP loaded, {errors.Count} errors: {string.Join("; ", errors.Take(5))}");
        s.Mode = CoreMode.Base;
        Vector3 spot = Play.FlatSpot(_game.Start, 120f, span: 80f);
        Playthrough.Clearing(zone, spot, 70f);
        var (low, high) = s.Bounds();
        Vessel v = Vessel.SpawnBase(zone, s, (spot + Vector3.Up * (1f - low.Y * s.Grid.CellSize)).ToNumerics(), 0f);
        Vector3 At(float x, float y, float z) => v.ToWorld(new System.Numerics.Vector3(x, y, z) * s.Grid.CellSize);
        _game.Survivor.PlaceOutside((At(0f, 0f, high.Z + 6f) + Vector3.Up * 0.5f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        for (int i = 0; i < 1200 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        Harness.TimeOfDay(zone, HighSun(_game, highest: false));
        _game.Visor.Visible = false;
        _game.ClockScale = 0;
        Rid seen = _game.GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(seen, true);
        foreach (var (name, eye, to) in new[]
        {
            ("1-bay", new Vector3(-16f, 3.1f, -12f), new Vector3(8f, 3.5f, -30f)), ("2-workshop", new Vector3(-24f, 3.1f, -8f), new Vector3(-24.5f, 3f, -20f)),
            ("3-corridor", new Vector3(18f, 8.1f, -6f), new Vector3(0f, 7.8f, -6f)), ("4-cabin-passage", new Vector3(21.5f, 8.1f, -5f), new Vector3(21.5f, 7.8f, -20f)),
            ("5-lounge", new Vector3(-23f, 8.1f, -6.6f), new Vector3(-26f, 7.8f, -12f)), ("6-deck-3", new Vector3(7f, 14.1f, -13f), new Vector3(7f, 13.8f, -24f)),
            ("7-crawlway", new Vector3(21f, 3f, -25f), new Vector3(21f, 2.7f, -36f)), ("8-mess", new Vector3(9.4f, 8.1f, -0.6f), new Vector3(4f, 7.6f, -2.4f)),
        })
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            Vector3 e = At(eye.X, eye.Y, eye.Z), l = At(to.X, to.Y, to.Z);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
            foreach (int x in _drive.Wait(90)) yield return x;
            var gpu = new List<double>();
            var cpu = new List<double>();
            for (int i = 0; i < 180; i++)
            {
                yield return 0;
                gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(seen));
                cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(seen) + RenderingServer.GetFrameSetupTimeCpu());
            }
            gpu.Sort();
            cpu.Sort();
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
            GD.Print($"LAMPSHIP {name}: card {gpu[90]:F2} ms (95th {gpu[171]:F2}), processor {cpu[90]:F2} ms (95th {cpu[171]:F2}); powered {v.Powered}, inside a block {s.TryGetBlock(new Int3((int)MathF.Round(eye.X), (int)MathF.Round(eye.Y), (int)MathF.Round(eye.Z)), out _, out _)}");
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
