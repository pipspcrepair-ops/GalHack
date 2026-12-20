using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// What no lamp looks at: --view=backs --out=DIR. In the start bunker, a dead pod's marks with the room lit and dark, and a locker's
    /// end; in a built room at night, a container seen from the side its lamp is behind, lit and with the lamp out, and the room through the wall behind the lamp, which has none.
    /// </summary>
    IEnumerable<int> BacksView()
    {
        string dir = _args.GetValueOrDefault("out", "backs");
        System.IO.Directory.CreateDirectory(dir);
        _game.Visor.Visible = false;
        IEnumerable<int> See(string name, Vector3 eye, Vector3 at, int wait = 30)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in _drive.Wait(wait)) yield return x;
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
            Image im = _game.GetViewport().GetTexture().GetImage();
            float sum = 0f;
            int n = 0;
            for (int y = im.GetHeight() * 2 / 5; y < im.GetHeight() * 3 / 5; y += 4) for (int x = im.GetWidth() * 2 / 5; x < im.GetWidth() * 3 / 5; x += 4) { sum += im.GetPixel(x, y).Luminance; n++; }
            GD.Print($"BACKS {name}: middle {sum / n:F4}");
        }
        Harness.TimeOfDay(_game.Zone, HighSun(_game));
        Vector3 room = _game.Bunker.RoomCentre;
        CryoPod pod = _game.Bunker.Pods.First(p => !p.Alive);
        Vector3 marks = pod.Marks.GlobalPosition, out_ = (pod.Front - pod.Stand).Normalized();
        foreach (int x in See("marks-lit", marks + out_ * 0.9f + Vector3.Down * 0.15f, marks)) yield return x;
        var lamps = SkyLit.LightsOf(SkyLit.WorldOf(_game.Zone)).Where(l => l.GlobalPosition.DistanceTo(room) < 14f && l.Visible).ToList();
        GD.Print($"BACKS {lamps.Count} lamps by the room");
        // A locker's end: the side of one no block stands by, from a metre off, a little before it.
        Vessel v = pod.Vessel;
        foreach (var (cell, b) in v.Structure.Devices().Where(d => v.Structure.TypeOf(d.Item2).Function == "locker").ToList())
        {
            N.Vector3 Axis(N.Vector3 a) => v.Structure.PointOf(cell, b, a);
            N.Vector3 mid = Axis(N.Vector3.Zero), ahead = Axis(new(0, 0, -0.5f)) - mid;
            foreach (float side in new[] { -1f, 1f })
            {
                N.Vector3 end = Axis(new(side * 0.5f, 0, 0)) - mid, by = mid + end * 2f;
                if (v.Structure.TryGetBlock(new Int3((int)MathF.Round(by.X), (int)MathF.Round(by.Y), (int)MathF.Round(by.Z)), out _, out _)) continue;
                Vector3 m = v.ToWorld(mid + end), eye = v.ToWorld(mid + end * 3.4f + ahead * 1.2f + new N.Vector3(0, 0.4f, 0));
                foreach (int x in See($"locker-{cell.X}-{cell.Y}-{cell.Z}{(side < 0 ? "l" : "r")}", eye, m)) yield return x;
            }
        }
        foreach (Light3D l in lamps) l.Visible = false;
        foreach (int x in See("marks-dark", marks + out_ * 0.9f + Vector3.Down * 0.15f, marks)) yield return x;
        foreach (Light3D l in lamps) l.Visible = true;

        // A built room at night: its lamp on the far wall, a container between it and the eye.
        Harness.TimeOfDay(_game.Zone, 0.0);
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Backs", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = -4; z <= 4; z++)
            if (Math.Abs(x) == 4 || Math.Abs(z) == 4 || y is 0 or 4) s.Set(new Int3(x, y, z), wall);
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = -10; z <= -5; z++) // the next room, its own lamp none
            if (Math.Abs(x) == 4 || z == -10 || y is 0 or 4) s.Set(new Int3(x, y, z), wall);
        s.Set(new Int3(0, 1, -6), Building.Make(s, cat.Type("container-t1")));
        var lamp = new Int3(0, 3, -3);
        s.Set(lamp, Building.Make(s, cat.Type("light"), rot: Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.NegZ && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY)));
        s.Set(new Int3(0, 1, -2), Building.Make(s, cat.Type("container-t1")));
        s.SetCore(new Int3(3, 1, 3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 12f);
        Vessel built = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 10f) + Vector3.Up * 0.2f).ToNumerics());
        built.Power.ChargeMJ = built.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        Vector3 from = built.ToWorld(new N.Vector3(0.9f, 2.1f, 1.2f)), to = built.ToWorld(new N.Vector3(0f, 1.3f, -1.5f));
        foreach (int x in See("built-lit", from, to, 40)) yield return x;
        foreach (int x in See("next-room", built.ToWorld(new N.Vector3(0.9f, 2.1f, -8.6f)), built.ToWorld(new N.Vector3(0f, 1.8f, -4.5f)), 40)) yield return x;
        built.FlagBlock(lamp, BlockFlags.Off, true, t => t.IsLight);
        foreach (int x in See("built-dark", from, to, 40)) yield return x;
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
