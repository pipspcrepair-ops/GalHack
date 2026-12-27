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
    /// A room whose walls are covered, with every kind of end a sheet has: inside and outside corners, a door's side, a
    /// window, a lamp on a sheet, a stencil and a stripe, a missing block. --dir=DIR --kind=smooth|heavy --plate=iron-plated --set=1 (its ceiling lamps set into the ceiling).
    /// </summary>
    IEnumerable<int> LinedView()
    {
        string dir = _args.GetValueOrDefault("dir", "lined"), kindName = _args.GetValueOrDefault("kind", "heavy"), plate = _args.GetValueOrDefault("plate", "iron-plated");
        LiningKind kind = kindName == "heavy" ? LiningKind.Heavy : LiningKind.Smooth;
        bool plates = Num("floor", 0f) > 0f;
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        Harness.TimeOfDay(_game.Zone, Num("time", 0f));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        Structure Room(LiningKind walls)
        {
            var s = new Structure(cat) { Name = "Room", Mode = CoreMode.Base };
            Paint light = Paint.Solid(0xd8d3c6), floor = Paint.Solid(0x54585c), band = light with { Base = 0x3f6f86 };
            void Put(int x, int y, int z, string type, Paint coat)
            {
                var at = new Int3(x, y, z);
                s.Set(at, Building.Make(s, cat.Type(type)));
                foreach (Dir d in Dirs.All) Building.PaintFace(s, at, d, coat);
            }
            // Inside x −7..7, y 1..3, z −9..−1.
            bool Air(int x, int y, int z) => x is >= -7 and <= 7 && y is >= 1 and <= 3 && z is >= -9 and <= -1 && !(x is 2 or 3 && z == -1); // (a rib two wide on the far wall: outside corners)
            for (int x = -8; x <= 8; x++) for (int y = 0; y <= 4; y++) for (int z = -10; z <= 0; z++)
            {
                if (Air(x, y, z)) continue;
                if (z == 0 && x is -3 or -2 && y is 1 or 2 && z == 0) continue;                              // the door
                bool window = z == 0 && x is 5 or 6 && y == 2 && z == 0;
                Put(x, y, z, window ? "glass-plated" : plate, y == 0 ? floor : y == 2 && z == 0 && x is -6 or -5 && y == 2 && z == 0 ? band : light);
            }
            BlockType lamp = cat.Type("light");
            bool sunk = Num("set", 0f) > 0f;
            foreach (int x in new[] { -4, 0, 4 }) Set(s, lamp, new Int3(x, sunk ? 4 : 3, -5), Dir.PosZ, Dir.PosY, sunk ? Array.FindIndex(lamp.Styles, l => l.Look == "lamp-set-in") : 0);
            int strip = Array.FindIndex(lamp.Styles, l => l.Look == "lamp-strip");
            Set(s, lamp, new Int3(0, 2, -1), sunk ? Dir.PosX : Dir.PosY, Dir.PosZ, sunk ? strip : 0);      // a lamp on a sheet (a strip upright, with the lamps set in)
            if (sunk) foreach (int x in new[] { -6, -5 }) Set(s, lamp, new Int3(x, 3, -1), Dir.PosY, Dir.PosZ, strip); // and two in a line
            Set(s, cat.Type("door-plain-2x2x1"), new Int3(-3, 1, 0), Dir.PosY, Dir.PosZ);
            var sign = new DecoRecord { Piece = "sign-plate", At = new Int3(-1, 2, -1), On = Dir.NegZ };
            sign.Paint[Dir.NegZ] = s.Palette.Intern(Paint.Solid(0xe8b828).WithStencil("radiation", 0x1f2226));
            s.Decos.Add(sign);
            // Direction boards, on the wall one looks along the room at: one way with one place, one with two, and two ways.
            void Board(string piece, int x, params (string Sign, int Turn, uint Stripe)[] places)
            {
                var board = new DecoRecord { Piece = piece, At = new Int3(x, 2, -1), On = Dir.NegZ };
                for (int i = 0; i < places.Length; i++)
                    if (places[i].Sign != null) board.Paint[(Dir)i] = s.Palette.Intern(Paint.Solid(places[i].Stripe).WithStencil(places[i].Sign, 0x14171a, places[i].Turn));
                s.Decos.Add(board);
            }
            const uint None = 0xefeadb, Orange = 0xe85d04, Yellow = 0xf4a100, Green = 0x3f7d2c, Teal = 0x0a9396, Blue = 0x1d5fa8;
            Board("sign-board-short", -7, ("medical", 0, None), ("arrow", 0, Green));
            Board("sign-board", -4, ("arrow", 2, Blue), ("ready_room", 0, Teal), ("command", 0, None));
            Board("sign-board-double", 4, ("arrow", 2, Orange), ("lift", 0, None), ("teleporter", 0, None), ("storage", 0, None), ("generator", 0, None), ("arrow", 0, Yellow));
            if (walls != LiningKind.None)
                foreach (var (p, b) in s.Blocks().ToList())
                    if (s.TypeOf(b).IsArmor)
                        foreach (Dir d in Dirs.All)
                        {
                            Int3 q = p + d.Vec();
                            if (!Air(q.X, q.Y, q.Z) || d == Dir.PosY && !plates) continue;
                            s.SetLining(p, d, new Lining(d.Axis() == 1 ? LiningKind.Smooth : walls, d.Axis() == 0 ? 1 : 0, d.Axis() == 1 ? 1 : 2));
                        }
            s.SetCore(new Int3(0, 5, -5), Building.Make(s, cat.CoreType), Claim.Sleepers);
            Set(s, cat.Type("generator-t1"), new Int3(-6, 5, -6), Dir.PosY, Dir.PosZ);
            Set(s, cat.Type("capacitor-t1"), new Int3(-2, 5, -8), Dir.PosY, Dir.PosZ);
            Set(s, cat.Type("container-t1"), new Int3(4, 5, -8), Dir.PosY, Dir.PosZ);
            s.DirtyChunks.Clear();
            return s;
        }
        void Set(Structure s, BlockType t, Int3 at, Dir up, Dir back, int style = 0)
        {
            int rot = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.PosY) == up);
            s.Set(at, Building.Make(s, t, rot: rot, style: style));
        }
        Structure made = Room(kind);
        string text = Blueprint.Save(made);
        GD.Print($"LINED {kindName}: {made.Blocks().Count()} blocks, blueprint {text.Length} characters");
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        Vessel v = Vessel.SpawnBase(_game.Zone, made, (ground + Vector3.Up * 45f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 18f) + Vector3.Up * 0.2f).ToNumerics());
        v.Storage.Add("biofuel", 100);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        float fov = _game.Camera.Fov;
        string only = _args.GetValueOrDefault("only", "");
        foreach (var (name, eye, to, wide) in new[]
        {
            ("board-double", new Vector3(4.2f, 2.1f, -2.2f), new Vector3(4f, 2f, -0.5f), 45f),
            ("board-one", new Vector3(-3.8f, 2.1f, -2.2f), new Vector3(-4f, 2f, -0.5f), 45f),
            ("board-short", new Vector3(-6.8f, 2.1f, -2.2f), new Vector3(-7f, 2f, -0.5f), 45f),
            ("board-far", new Vector3(5f, 2.1f, -9f), new Vector3(4f, 2f, -0.5f), 75f),
            ("board-side", new Vector3(5.3f, 2.1f, -1.1f), new Vector3(4f, 2f, -0.6f), 60f),
            ("room", new Vector3(-4.5f, 2.1f, -9f), new Vector3(1.5f, 1.9f, 0f), 75f),
            ("wall", new Vector3(0f, 2.1f, -5.5f), new Vector3(0f, 2f, 0f), 60f),
            ("low", new Vector3(-6.8f, 1.7f, -1.3f), new Vector3(2f, 1.9f, -0.5f), 45f),
            ("corner", new Vector3(-4.6f, 2.1f, -3.4f), new Vector3(-7.5f, 2f, -0.5f), 45f),
            ("rib", new Vector3(0.6f, 2.1f, -3.6f), new Vector3(2.4f, 2f, -1.4f), 45f),
            ("lamp", new Vector3(-1.6f, 2.1f, -7.2f), new Vector3(0f, 3.5f, -5f), 60f),
            ("strip", new Vector3(-1.6f, 2.1f, -2.6f), new Vector3(0f, 2f, -0.5f), 45f),
            ("strips", new Vector3(-4f, 2.1f, -2.4f), new Vector3(-5.5f, 2.9f, -0.5f), 50f),
            ("along", new Vector3(-6.6f, 2.1f, -1.35f), new Vector3(0f, 2f, -0.8f), 60f),
            ("floor", new Vector3(-5.5f, 2.1f, -7.5f), new Vector3(0.5f, 0.6f, -2.5f), 75f),
            ("feet", new Vector3(-1.5f, 2.1f, -5.2f), new Vector3(-0.6f, 0.5f, -3.4f), 60f),
            ("window", new Vector3(5.5f, 2.1f, -3.2f), new Vector3(5.5f, 2f, 0f), 60f),
            ("sign", new Vector3(-0.6f, 2.1f, -1.9f), new Vector3(-1f, 2f, -0.5f), 45f),
        })
        {
            if (!name.StartsWith(only)) continue;
            Vector3 at = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
            foreach (int x in _drive.Wait(40)) { _game.Camera.Fov = wide; yield return x; }
            foreach (int x in Shot($"{dir}/{kindName}-{name}.png")) yield return x;
        }
        GD.Print($"LINED draw calls {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}, triangles {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)}, powered {v.Powered}");
        _game.Camera.Fov = fov;
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
