using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// Carpet, 6 by 6 m of it and a tongue beside a floor of steel plates, in rust, in petrol and on bare plating: --view=carpet --dir=DIR. By warm lamps at night,
    /// then by day with the ceiling off; from 1 m, standing and 10 m off. Then printed for carpet, steel and a plain floor in one place: what each costs
    /// to draw, and how much of the picture changes from frame to frame as one walks over it.
    /// </summary>
    IEnumerable<int> CarpetView()
    {
        string dir = _args.GetValueOrDefault("dir", "carpet");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        _game.ClockScale = 0;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;

        // Inside x 0..5, y 1..3, z 0..13: carpet over the far 6 m and down the right half to z 9.
        static bool Air(Int3 p) => p.X is >= 0 and <= 5 && p.Y is >= 1 and <= 3 && p.Z is >= 0 and <= 13;
        static bool Laid(Int3 p) => p.Z <= 5 || p.X >= 3 && p.Z <= 9;
        var floor = new List<Int3>();
        for (int x = 0; x <= 5; x++) for (int z = 0; z <= 13; z++) floor.Add(new Int3(x, 0, z));
        var s = new Structure(cat) { Name = "Room", Mode = CoreMode.Base };
        for (int x = -1; x <= 6; x++) for (int y = 0; y <= 4; y++) for (int z = -1; z <= 14; z++)
        {
            var at = new Int3(x, y, z);
            if (Air(at)) continue;
            s.Set(at, Building.Make(s, cat.Type("iron-plated")));
            foreach (Dir d in Dirs.All) Building.PaintFace(s, at, d, Paint.Solid(y == 0 ? 0x54585cu : 0xd8d3c6u));
            foreach (Dir d in Dirs.All)
                if (Air(at + d.Vec()) && d != Dir.PosY && x != 6) s.SetLining(at, d, new Lining(LiningKind.Smooth, 0, d.Axis() == 1 ? 0 : 2)); // (one wall left bare)
        }
        BlockType lamp = cat.Type("light");
        int down = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY && Orientations.ToWorld(o, Dir.PosY) == Dir.PosZ);
        foreach (int x in new[] { 1, 4 }) foreach (int z in new[] { 2, 7, 11 })
        {
            var at = new Int3(x, 4, z);
            s.Set(at, Building.Make(s, lamp, rot: down, style: Array.FindIndex(lamp.Styles, l => l.Look == "lamp-set-in")));
            s.SetLight(at, LightSettings.Steady(0xffe2b0));
        }
        s.SetCore(new Int3(-1, 5, 3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(-1, 5, 6), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(-1, 5, 9), Building.Make(s, cat.Type("capacitor-t1")));
        void Cover(Func<Int3, LiningKind> kind) { foreach (Int3 p in floor) s.SetLining(p, Dir.PosY, new Lining(kind(p))); }
        void Dye(uint? coat) { foreach (Int3 p in floor) if (Laid(p)) Building.PaintFace(s, p, Dir.PosY, coat is uint c ? Paint.Solid(c) : null); }
        Cover(p => Laid(p) ? LiningKind.Carpet : LiningKind.Smooth);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 45f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 24f) + Vector3.Up * 0.2f).ToNumerics());
        v.Storage.Add("biofuel", 100);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        float fov = _game.Camera.Fov;
        void Stand(Vector3 eye, Vector3 to, bool over = false)
        {
            Vector3 at = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), over ? Vector3.Forward : Vector3.Up), at);
        }
        IEnumerable<int> Settle(int ticks) { foreach (int x in _drive.Wait(ticks)) { _game.Camera.Fov = 75f; yield return x; } }

        foreach (string light in new[] { "lamp", "day" })
        {
            Harness.TimeOfDay(_game.Zone, HighSun(_game, light == "day"));
            if (light == "day")
            {
                for (int x = 0; x <= 5; x++) for (int z = 0; z <= 13; z++) s.Clear(new Int3(x, 4, z));
                v.ApplyEdits();
            }
            foreach (var (name, coat) in new (string, uint?)[] { ("rust", 0x7a5040), ("petrol", 0x2c4a50), ("bare", null) })
            {
                Dye(coat);
                v.ApplyEdits();
                foreach (var (view, eye, to) in new[]
                {
                    ("close", new Vector3(2.5f, 1.2f, 3.7f), new Vector3(2.5f, 0.5f, 3f)), ("edge", new Vector3(2.2f, 1.3f, 7.6f), new Vector3(2.6f, 0.5f, 6.9f)),
                    ("standing", new Vector3(1.6f, 2.2f, 9.6f), new Vector3(3f, 0.5f, 6.2f)), ("far", new Vector3(2.5f, 2.2f, 13.2f), new Vector3(2.5f, 1.1f, 3f)),
                })
                {
                    Stand(eye, to);
                    foreach (int x in Settle(60)) yield return x;
                    foreach (int x in Shot($"{dir}/{light}-{name}-{view}.png")) yield return x;
                }
            }
            if (light == "day") break;

            // The same 6 by 6 m, under the same lamps, as each kind of floor.
            Rid seen = _game.GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(seen, true);
            Dye(0x7a5040);
            foreach (LiningKind kind in new[] { LiningKind.Carpet, LiningKind.Smooth, LiningKind.None, LiningKind.Carpet, LiningKind.Smooth, LiningKind.None })
            {
                Cover(p => p.Z <= 5 ? kind : LiningKind.Smooth);
                v.ApplyEdits();
                int triangles = s.Chunks.Keys.Sum(c => ChunkMesher.Build(s, c, colliders: false).Opaque.Indices.Count / 3);
                Stand(new Vector3(2.5f, 2.2f, 2.5f), new Vector3(2.5f, 0.5f, 2.5f), over: true);
                foreach (int x in Settle(60)) yield return x;
                var costs = new List<double>();
                const int Frames = 120;
                for (int i = 0; i < Frames; i++) { foreach (int x in Settle(1)) yield return x; costs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(seen)); }
                costs.Sort();

                // Walking: 1 cm a frame, looking at the floor from 3 to 6 m ahead.
                float[] was = null;
                double change = 0;
                const int Steps = 24;
                for (int i = 0; i <= Steps; i++)
                {
                    Stand(new Vector3(2.5f, 2.2f, 8.2f - i * 0.01f), new Vector3(2.5f, 0.5f, 3.6f - i * 0.01f));
                    foreach (int x in Settle(i == 0 ? 60 : 2)) yield return x;
                    Image shot = _game.GetViewport().GetTexture().GetImage();
                    var now = new float[200 * 160];
                    for (int y = 0; y < 160; y++) for (int x = 0; x < 200; x++) now[x + y * 200] = shot.GetPixel(shot.GetWidth() / 2 - 100 + x, shot.GetHeight() / 2 - 80 + y).Luminance;
                    if (was != null) change += now.Zip(was, (a, b) => Math.Abs(a - b)).Average() / now.Average() / Steps;
                    was = now;
                }
                GD.Print($"CARPET {(kind == LiningKind.Smooth ? "Steel" : kind)}: {triangles} triangles in the room, {costs[Frames / 10]:F3} ms a frame on the GPU (a tenth of the frames are under it, half under {costs[Frames / 2]:F3}) looking straight down at it, {change:P2} of its brightness changes a frame walking");
            }
            Cover(p => Laid(p) ? LiningKind.Carpet : LiningKind.Smooth);
        }
        _game.Camera.Fov = fov;
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
