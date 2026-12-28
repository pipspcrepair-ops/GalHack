using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using WeatherKind = Weather.Model.WeatherKind;
using Slice.Vessels;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>--view=furniture: the ship's furniture beside today's (T7.40), in a lined room in a living room's colours, from a sleeper's eye height.</summary>
public sealed partial class Staging
{
    IEnumerable<int> FurnitureView()
    {
        string dir = _args.GetValueOrDefault("dir", "furniture");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        Harness.TimeOfDay(_game.Zone, 0f);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 30f) + Vector3.Up * 0.2f).ToNumerics());
        _game.Visor.Visible = false;
        float fov = _game.Camera.Fov;

        void Set(Structure s, string type, Int3 at, Dir front, string style)
        {
            BlockType t = cat.Type(type);
            int look = Math.Max(0, Array.FindIndex(t.Styles, l => l.StyleId == style));
            // By the one placing rule, in a picture as in a ship: a back that faces out is turned to its wall, and a piece no wall takes isn't shown.
            if (t.StandsToWall && at.Y == 1 && t.UseFaces != 0)
            {
                if (Backs.Put(s, t, at, front, look) == null) throw new InvalidOperationException($"SET-UP MISS: no wall for the back of {type} at {at}");
                return;
            }
            int rot = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.NegZ) == front && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY);
            s.Set(at - Footprint.Box(t, rot).min, Building.Make(s, t, rot: rot, style: look));
        }
        // A room x 0..w-1, z 0..4, y 1..3: bone over a brown band, a wood-dark floor; its near side open to the camera, which stands in the room's own depth.
        Structure Room(int w, IEnumerable<(string Type, int X, int Z, Dir Front, string Style)> things)
        {
            var s = new Structure(cat) { Name = "Room", Mode = CoreMode.Base };
            Paint wall = Paint.Solid(0xd8cfb6), band = Paint.Solid(0x64493a), floor = Paint.Solid(0x7a5040), frame = Paint.Solid(0x5b6068), shell = Paint.Solid(0xc9c2b0);
            for (int x = -1; x <= w; x++) for (int y = 0; y <= 4; y++) for (int z = -1; z <= 8; z++)
            {
                if (x >= 0 && x < w && y is >= 1 and <= 3 && z is >= 0 and < 8) continue;
                var at = new Int3(x, y, z);
                s.Set(at, Building.Make(s, cat.Type("iron-plated")));
                foreach (Dir d in Dirs.All) Building.PaintFace(s, at, d, y == 0 ? floor : y == 1 ? band : wall);
                foreach (Dir d in Dirs.All)
                {
                    Int3 q = at + d.Vec();
                    if (q.X >= 0 && q.X < w && q.Y is >= 1 and <= 3 && q.Z is >= 0 and < 8) s.SetLining(at, d, new Lining(LiningKind.Smooth, d.Axis() == 0 ? 1 : 0, d.Axis() == 1 ? 1 : 2));
                }
            }
            BlockType lamp = cat.Type("light");
            for (int x = 1; x < w; x += 2) foreach (int z in new[] { 1, 4 }) Lamp(new Int3(x, 4, z));
            void Lamp(Int3 at)
            {
                int rot = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY && Orientations.ToWorld(o, Dir.PosY) == Dir.PosZ);
                s.Set(at, Building.Make(s, lamp, rot: rot, style: Array.FindIndex(lamp.Styles, l => l.Look == "lamp-set-in")));
            }
            s.SetCore(new Int3(w / 2, 5, 1), Building.Make(s, cat.CoreType), Claim.Sleepers);
            Set(s, "generator-t1", new Int3(0, 5, 0), Dir.NegZ, "a");
            Set(s, "capacitor-t1", new Int3(w - 1, 5, 1), Dir.NegZ, "a");
            foreach (var (type, x, z, front, style) in things)
            {
                Set(s, type, z < 0 ? new Int3(x, 2, z + 10) : new Int3(x, 1, z), front, style); // (ten less: a metre up)
            }
            s.DirtyChunks.Clear();
            return s;
        }
        var rows = new List<(string Name, int Wide, (string, int, int, Dir, string)[] Things, Vector3 Eye, Vector3 To, float Fov)>();
        foreach (string k in new[] { "a", "b", "c" })
        {
            rows.Add(($"table-{k}", 7, new (string, int, int, Dir, string)[] { ("table-3x1x1", 2, 3, Dir.PosZ, k), ("seat", 2, 4, Dir.NegZ, k), ("seat", 4, 4, Dir.NegZ, k), ("seat", 2, 2, Dir.PosZ, k), ("seat", 4, 2, Dir.PosZ, k) }, new(5.3f, 1.1f, 6.1f), new(3f, -0.15f, 3f), 44f));
            rows.Add(($"berth-{k}", 7, new (string, int, int, Dir, string)[] { ("bed", 1, 0, Dir.PosZ, k), ("desk-1x1x1", 3, 0, Dir.PosZ, k), ("seat", 3, 1, Dir.NegZ, k), ("shelf", 5, 0, Dir.PosZ, k) }, new(3.9f, 1.1f, 4.4f), new(3.1f, 0.1f, 0.6f), 58f));
        }
        rows.Add(("walls", 7, new (string, int, int, Dir, string)[] { ("shelf", 0, 0, Dir.PosZ, "a"), ("shelf", 2, 0, Dir.PosZ, "b"), ("shelf", 4, 0, Dir.PosZ, "c"), ("shelf", 6, 0, Dir.PosZ, "d") }, new(3f, 1.1f, 4.6f), new(3f, 0.45f, 0f), 50f));
        rows.Add(("chairs", 7, new (string, int, int, Dir, string)[] { ("seat", 1, 2, Dir.PosZ, "a"), ("seat", 3, 2, Dir.PosZ, "b"), ("seat", 5, 2, Dir.PosZ, "c") }, new(4.0f, 1.1f, 4.6f), new(3f, -0.1f, 2f), 52f));
        // The second sheet: today's on one picture, the ship's on the next, from the same place.
        foreach (string k in new[] { "a", "b" })
        {
            bool ours = k == "b";
            string S(string of) => ours ? of : "a";
            var lounge = new List<(string, int, int, Dir, string)>();
            for (int x = 1; x <= 5; x++) lounge.Add(ours && x == 3 ? ("cabinet", x, 0, Dir.PosZ, "c") : ("bench", x, 0, Dir.PosZ, S("c")));
            lounge.Add(("table-3x1x1", 2, 2, Dir.NegZ, S("d")));
            rows.Add(($"lounge-{k}", 7, lounge.ToArray(), new(5.3f, 0.75f, 4.2f), new(3f, -0.45f, 0.6f), 56f));
            var wall = new List<(string, int, int, Dir, string)>();
            for (int x = 2; x <= 4; x++) wall.Add(("cabinet", x, 0, Dir.PosZ, S("b")));
            if (ours) for (int x = 2; x <= 4; x++) wall.Add(("screen-1x1x1", x, -10, Dir.PosZ, "b"));
            rows.Add(($"media-{k}", 7, wall.ToArray(), new(4.3f, 0.75f, 3.2f), new(3f, 0.1f, 0f), 56f));
            rows.Add(($"wash-{k}", 7, new[] { ("shower", 0, 0, Dir.PosZ, S("b")), ("basin", 3, 0, Dir.PosZ, S("b")), ("basin", 4, 0, Dir.PosZ, S("b")), ("toilet", 6, 0, Dir.PosZ, S("b")) }, new(3.6f, 0.75f, 3.9f), new(3.1f, -0.2f, 0f), 74f)); // (the shower's two solid sides to the walls)
            rows.Add(($"stow-{k}", 7, new[] { ("locker", 0, 0, Dir.PosZ, S("b")), ("locker", 1, 0, Dir.PosZ, S("b")), ("chest", 3, 0, Dir.PosZ, S("b")), ("bench", 4, 0, Dir.NegZ, S("b")), ("bench", 5, 0, Dir.NegZ, S("b")), ("bench", 6, 0, Dir.NegZ, S("b")) }, new(3.3f, 0.75f, 3.7f), new(2.9f, -0.15f, 0f), 74f));
        }
        // A run of three mirrors over basins: the sleeper stands at it, then it is seen from the side; each with the room in it, then with its sheen alone, and what each costs.
        rows.Add(("mirror", 7, new (string, int, int, Dir, string)[] { ("shower", 0, 0, Dir.PosZ, "b"), ("basin", 3, 0, Dir.PosZ, "b"), ("basin", 4, 0, Dir.PosZ, "b"), ("basin", 5, 0, Dir.PosZ, "b"), ("mirror", 3, -10, Dir.PosZ, "a"), ("mirror", 4, -10, Dir.PosZ, "a"), ("mirror", 5, -10, Dir.PosZ, "a"), ("locker", 6, 4, Dir.NegX, "b"), ("bench", 2, 7, Dir.PosZ, "b"), ("bench", 3, 7, Dir.PosZ, "b") }, new(1.9f, 0.75f, 2.6f), new(4.4f, 0.6f, 0f), 75f));
        // The chest close to, today's and the ship's side by side.
        rows.Add(("chests", 7, new (string, int, int, Dir, string)[] { ("chest", 2, 0, Dir.PosZ, "a"), ("chest", 4, 0, Dir.PosZ, "b") }, new(3.4f, 0.55f, 2.6f), new(3f, -0.3f, 0.3f), 52f));
        string only = _args.GetValueOrDefault("only", "");
        int n = 0;
        foreach (var (name, wide, things, eye, to, wideness) in rows)
        {
            if (only != "" && !only.Split('+').Contains(name)) continue;
            Vessel v = Vessel.SpawnBase(_game.Zone, Room(wide, things), (ground + Vector3.Up * (45f + 12f * n++)).ToNumerics(), 0f);
            v.Storage.Add("biofuel", 100);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (int x in _drive.UntilSettled(60)) yield return x;
            for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
            Vector3 At(Vector3 p) => v.ToWorld((p + new Vector3(0f, 1f, 0f)).ToNumerics() * v.Structure.Grid.CellSize);
            _game.Camera.Fov = wideness;
            _game.FixedCamera = new Transform3D(Basis.LookingAt((At(to) - At(eye)).Normalized(), Vector3.Up), At(eye));
            foreach (int x in _drive.Wait(90)) yield return x;
            _game.Camera.Fov = wideness;
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
            if (name == "mirror") foreach (int x in Mirrored(v, dir, new(4f, 0.55f, 1.5f), new(4f, 1.95f, 0f))) yield return x;
            _game.Zone.Remove(v);
        }
        _game.Camera.Fov = fov;
        _game.FixedCamera = null;
    }

    /// <summary>
    /// "washroom": a ship's own washroom (--file=FILE.gbp) by its lamps, the sleeper at the basins with somebody beside: --stand and --to (x,y,z in cells) say where and
    /// at what, --beside where the other stands. Its pictures from the door and as the sleeper sees it, with the room in the mirror and with the sheen alone, and what each costs.
    /// </summary>
    IEnumerable<int> WashroomView()
    {
        string dir = _args["dir"];
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        System.Numerics.Vector3 Given(string name, string or)
        {
            float[] p = _args.GetValueOrDefault(name, or).Split(',').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new(p[0], p[1], p[2]);
        }
        Structure s = GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(_args["file"]), zone.Data.Catalogue, out List<string> errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: {_args["file"]}: {string.Join("; ", errors.Take(5))}");
        s.Mode = CoreMode.Base;
        Vector3 spot = Play.FlatSpot(_game.Start, 120f, span: 80f);
        Playthrough.Clearing(zone, spot, 70f);
        Vessel v = Vessel.SpawnBase(zone, s, (spot + Vector3.Up * (1f - s.Bounds().min.Y * s.Grid.CellSize)).ToNumerics(), 0f);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        System.Numerics.Vector3 stand = Given("stand", "13,6.55,-1.2"), to = Given("to", "13,8.1,0.4"), beside = Given("beside", "14.2,6.5,-1.35");
        _game.Survivor.PlaceAboard(v, stand);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        for (int i = 0; i < 1800 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        Harness.TimeOfDay(zone, HighSun(_game, highest: false));
        _game.Visor.Visible = false;
        _game.Pack.Selected = 8; // an empty hand
        Node3D other = Slice.Player.CharacterModel.Build(own: false);
        _game.AddChild(other);
        Vector3 at = v.ToWorld(beside), looks = v.ToWorld(to with { X = beside.X - 0.5f, Y = beside.Y });
        other.GlobalTransform = new Transform3D(Basis.LookingAt((looks - at).Normalized(), Vector3.Up), at);
        // From the door: the two of them at the basins, and the room behind them in the glass.
        System.Numerics.Vector3 door = Given("door", "12.9,8.1,-3.2");
        _game.FixedCamera = new Transform3D(Basis.LookingAt((v.ToWorld(to) - v.ToWorld(door)).Normalized(), Vector3.Up), v.ToWorld(door));
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (int x in Shot($"{dir}/from-the-door.png")) yield return x;
        foreach (int x in Mirrored(v, dir, stand, to)) yield return x;
        other.QueueFree();
        zone.Remove(v);
    }

    /// <summary>The mirror from the side and as the sleeper stands at it, with the room in it and with its sheen alone, and the frame's time each way.</summary>
    IEnumerable<int> Mirrored(Vessel v, string dir, System.Numerics.Vector3 stand, System.Numerics.Vector3 to)
    {
        var mirror = _game.GetNode<MirrorView>("Mirror");
        mirror.Off = true;
        foreach (int x in _drive.Wait(10)) yield return x;
        foreach (int x in Shot($"{dir}/mirror-sheen.png")) yield return x;
        _game.FixedCamera = null;
        _game.Survivor.PlaceAboard(v, stand);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (int x in _drive.LookAt(v.ToWorld(to), 30)) yield return x;
        Rid main = _game.GetViewport().GetViewportRid();
        foreach (Rid r in new[] { main, mirror.View }) RenderingServer.ViewportSetMeasureRenderTime(r, true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        for (int turn = 0; turn < 6; turn++) // by turns, so a slow moment falls on both
        {
            mirror.Off = turn % 2 == 0;
            foreach (int x in _drive.Wait(30)) yield return x;
            double cpu = 0, gpu = 0, own = 0, ownGpu = 0;
            int frames = 0;
            ulong last = Engine.GetProcessFrames(), first = last;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 120; i++)
            {
                yield return 0;
                if (Engine.GetProcessFrames() == last) continue;
                last = Engine.GetProcessFrames();
                frames++;
                cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(main) + RenderingServer.GetFrameSetupTimeCpu();
                gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(main);
                if (mirror.Off) continue;
                own += RenderingServer.ViewportGetMeasuredRenderTimeCpu(mirror.View);
                ownGpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(mirror.View);
            }
            GD.Print($"mirror {(mirror.Off ? "sheen" : "room ")}: the view {cpu / frames:F2} ms cpu, {gpu / frames:F2} gpu; the mirror's own {own / frames:F2} cpu, {ownGpu / frames:F2} gpu (a frame {clock.Elapsed.TotalMilliseconds / Math.Max(1UL, Engine.GetProcessFrames() - first):F2} ms; {frames} frames looked at in {clock.ElapsedMilliseconds} ms; shown {mirror.Shown != null})");
            if (turn < 2) foreach (int x in Shot($"{dir}/mirror-at-{(mirror.Off ? "sheen" : "room")}.png")) yield return x;
        }
    }
}
