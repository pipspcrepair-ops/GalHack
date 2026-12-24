using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What lamps cost the graphics card: a closed room 20 m by 12 m, with the most lamps and spotlights one craft shows (eight and six), all
/// of them in view. Timed in turns, three times each: as they are, and with a shorter reach and no beams (--reach=M, 4 m unless named;
/// --angle=DEG --energy=E, the spotlights' then, 22 and 6), so whatever else the machine does falls on both.
/// </summary>
public partial class DeviceRoomPerf
{
    IEnumerable<int> Lamps(Playthrough play)
    {
        float Arg(string name, float or) => _args.TryGetValue(name, out string t) ? float.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : or;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Lamp room", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        static int Rot(Dir up, Dir back) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.PosY) == up);
        for (int x = -1; x <= 12; x++) for (int y = 0; y <= 5; y++) for (int z = -1; z <= 20; z++)
            if (x is -1 or 12 || y is 0 or 5 || z is -1 or 20) s.Set(new Int3(x, y, z), wall);
        for (int i = 0; i < 8; i++) s.Set(new Int3(i % 2 * 5 + 3, 4, i / 2 * 5 + 2), Building.Make(s, cat.Type("light"), rot: Rot(Dir.PosZ, Dir.PosY), style: i % 2));
        for (int i = 0; i < 6; i++) s.Set(new Int3(i * 2, 3, 19), Building.Make(s, cat.Type("spotlight"), rot: Rot(Dir.PosY, Dir.PosZ), style: i % 4));
        s.SetCore(new Int3(0, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = play.FlatSpot(_game.Start, 40f, span: 24f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        _room = v;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X - 8f, ground.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        Vector3 eye = v.ToWorld(new System.Numerics.Vector3(10.5f, 2.4f, 0.3f)), to = v.ToWorld(new System.Numerics.Vector3(5f, 2.2f, 19f));
        _game.FixedCamera = new Transform3D(Basis.LookingAt((to - eye).Normalized(), Vector3.Up), eye);
        foreach (int x in _drive.Wait(120)) yield return x;

        var lamps = v.Drawn.FindChildren("*", "OmniLight3D", true, false).Cast<OmniLight3D>().ToList();
        var spots = v.Drawn.FindChildren("*", "SpotLight3D", true, false).Cast<SpotLight3D>().ToList();
        Vector2I window = DisplayServer.WindowGetSize();
        GD.Print($"LAMPS {lamps.Count} lamps of {lamps.Max(l => l.OmniRange):F1} m and {spots.Count} spotlights of {spots.Max(l => l.SpotAngle):F0} degrees lit, powered {v.Powered}, {window.X} x {window.Y}");
        var was = (Reach: lamps.Max(l => l.OmniRange), Angle: spots.Max(l => l.SpotAngle), Energy: spots.Max(l => l.LightEnergy));
        void Light(bool now)
        {
            foreach (OmniLight3D l in lamps) l.OmniRange = now ? was.Reach : Arg("reach", 4f);
            foreach (SpotLight3D l in spots)
            {
                l.SpotAngle = now ? was.Angle : Arg("angle", 22f);
                l.LightEnergy = now ? was.Energy : Arg("energy", 6f);
                foreach (Node3D beam in l.GetChildren().OfType<Node3D>()) beam.Visible = now;
            }
        }
        var gpu = new Dictionary<bool, List<double>> { [true] = new(), [false] = new() };
        for (int turn = 0; turn < 6; turn++)
        {
            bool now = turn % 2 == 0;
            Light(now);
            foreach (int x in Timed()) yield return x;
            gpu[now].Add(At(_gpu, 0.5));
            GD.Print($"PERF lamps {(now ? "as they are" : "shorter, no beams")}: GPU p50 {At(_gpu, 0.5):F2} p95 {At(_gpu, 0.95):F2} ms; frame p50 {At(_times, 0.5):F2} ms, p95 {At(_times, 0.95):F2} ms");
            if (turn < 2 && _args.TryGetValue("shot", out string shot)) GetViewport().GetTexture().GetImage().SavePng(shot.Replace(".png", now ? "-now.png" : "-shorter.png"));
        }
        GD.Print($"PERF lamps: as they are {At(gpu[true], 0.5):F2} ms of the graphics card, shorter with no beams {At(gpu[false], 0.5):F2} ms, {At(gpu[true], 0.5) - At(gpu[false], 0.5):+0.00;-0.00} ms");
        _game.FixedCamera = null;
    }

    /// <summary>
    /// What a big ship's lights cost (--hall=1): the lit hull of <see cref="LampCraft"/>, 113 lamps and 20 spotlights, seen from the end of
    /// its hall, from its pilot's chair and from the ground ahead with every beam in view. Each in turns, three times: all of them lit, and
    /// the 8 nearest lamps and first 6 spotlights alone, which is what was lit before. Then a lamp set to another colour and a spotlight
    /// switched off and on again and again, for the frames that takes.
    /// </summary>
    IEnumerable<int> Hall(Playthrough play)
    {
        Vector3 ground = play.FlatSpot(_game.Start, 60f, span: 40f);
        var (s, ahead, _) = LampCraft.Make(_game.Zone.Data.Catalogue, new System.Random(1));
        Vessel v = _room = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        Harness.TimeOfDay(_game.Zone, 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 40f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        void Look(Vector3 from, Vector3 to)
        {
            Vector3 eye = v.ToWorld(from.ToNumerics()), at = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye);
        }
        foreach (var (name, from, to) in new[]
        {
            ("the hall's end", new Vector3(-19.6f, 2.2f, -0.5f), new Vector3(19f, 3.5f, -0.5f)), ("the chair", LampCraft.Chair + Vector3.Up * 6f, LampCraft.Chair + new Vector3(0f, 0f, -22f)),
            ("the ground ahead", new Vector3(16f, 9f, -46f), new Vector3(-1f, 5f, -8f)),
        })
        {
            Look(from, to);
            foreach (int x in _drive.Wait(60)) yield return x;
            var lamps = v.View.FindChildren("*", "OmniLight3D", true, false).Cast<OmniLight3D>().OrderBy(l => l.Position.DistanceSquaredTo(from)).ToList();
            var spots = v.View.FindChildren("*", "SpotLight3D", true, false).Cast<SpotLight3D>().ToList();
            var gpu = new Dictionary<bool, List<double>> { [true] = new(), [false] = new() };
            var frame = new Dictionary<bool, List<double>> { [true] = new(), [false] = new() };
            for (int turn = 0; turn < 6; turn++)
            {
                bool all = turn % 2 == 0;
                for (int i = 0; i < lamps.Count; i++) lamps[i].Visible = all || i < 8;
                for (int i = 0; i < spots.Count; i++) spots[i].Visible = all || i < 6;
                foreach (int x in Timed()) yield return x;
                gpu[all].Add(At(_gpu, 0.5));
                frame[all].Add(At(_times, 0.5));
                GD.Print($"PERF {name}, {(all ? $"{lamps.Count} lamps and {spots.Count} spotlights" : "8 and 6")}: GPU p50 {At(_gpu, 0.5):F2} p95 {At(_gpu, 0.95):F2} ms; frame p50 {At(_times, 0.5):F2} p95 {At(_times, 0.95):F2} worst {_times.Max():F2} ms; CPU p50 {At(_cpu, 0.5):F2}");
            }
            foreach (Light3D l in lamps.Concat<Light3D>(spots)) l.Visible = true;
            GD.Print($"PERF {name}: all lit {At(gpu[true], 0.5):F2} ms of the graphics card, 8 and 6 {At(gpu[false], 0.5):F2} ms ({At(gpu[true], 0.5) / At(gpu[false], 0.5):F2} times); frame {At(frame[true], 0.5):F2} and {At(frame[false], 0.5):F2} ms");
        }

        // From the hall's end: the frames an edit of a light falls in, and those after it, beside the frames about them.
        Look(new Vector3(-19.6f, 2.2f, -0.5f), new Vector3(19f, 3.5f, -0.5f));
        var edits = new List<double>();
        var rest = new List<double>();
        _times = new List<double>();
        while (_times.Count < Warm) yield return 0;
        for (int k = 0; k < 24; k++)
        {
            int from = _times.Count;
            if (k % 2 == 0) v.StyleLights(LampCraft.Hall[k / 2], l => l.WithColor(0xffddaa));
            else v.FlagBlock(ahead[k / 2 % ahead.Count], BlockFlags.Off, k % 4 == 1, t => t.IsSpotlight);
            while (_times.Count < from + 60) yield return 0;
            edits.Add(_times.Skip(from).Take(20).Max());
            rest.Add(_times.Skip(from + 40).Take(20).Max());
        }
        GD.Print($"PERF a light set, or switched off or on, 24 times: the worst of the 20 frames from it p50 {At(edits, 0.5):F2}, most {edits.Max():F2} ms; of 20 frames with none p50 {At(rest, 0.5):F2}, most {rest.Max():F2} ms");
        _game.FixedCamera = null;
    }
}
