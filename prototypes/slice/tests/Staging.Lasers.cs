using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// --view=lasers --dir=DIR [--ship=FILE]: the salvage laser and the T3 mining laser in every style: alone, square on from all six sides; on a wall; worked, its
    /// beam on; the small one on the Dart's wing, and the large one in place of the one in a ship's file.
    /// </summary>
    IEnumerable<int> LasersView()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1600, 1000));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        BlockType steel = cat.Type("iron-plated"), small = cat.Type("gun-salvage"), big = cat.Type("mining-laser-t3");
        var set = new[] { small, big }.SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => (Type: t, Style: k))).ToList();
        int shots = 0;

        Vector3 ground = Play.FlatSpot(_game.Start, 90f, span: 30f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 24f) + Vector3.Up * 0.2f).ToNumerics());
        Fell(ground, 90f);
        // The sun as high as it gets over the wall itself, down to just past half way up.
        double noon = Harness.SunHour(zone, at: ground), hour = noon, day = Math.Floor(zone.Days);
        for (double h = 0; h < 0.45; h += 0.01) if (zone.ToSunAt(ground, day + noon + h).Y > 0.55f) hour = noon + h; else break;
        Vector3 sun = zone.ToSunAt(ground, day + hour);
        if (sun.Y < 0.35f) throw new InvalidOperationException($"SET-UP MISS: the sun is never higher than {sun.Y:0.00} here");
        float turn = MathF.Atan2(-sun.X, -sun.Z) + 0.6f; // (a laser's front looks off the sun by more than a quarter of a right angle, so its faces differ)
        Vector3 air = ground + Vector3.Up * 14f;

        N.Vector3 Mid(Int3 at, BlockType t, int rot)
        {
            var (lo, hi) = Footprint.Box(t, rot);
            return new N.Vector3(at.X, at.Y, at.Z) + new N.Vector3(lo.X + hi.X, lo.Y + hi.Y, lo.Z + hi.Z) * 0.5f;
        }
        IEnumerable<int> Shoot(Vessel v, N.Vector3 from, N.Vector3 to, string name, int wait, Action each = null)
        {
            Vector3 e = v.ToWorld(from), l = v.ToWorld(to), way = (l - e).Normalized(), up = v.ToWorld(N.Vector3.UnitY) - v.ToWorld(N.Vector3.Zero);
            if (MathF.Abs(way.Dot(up)) > 0.98f) up = v.ToWorld(-N.Vector3.UnitZ) - v.ToWorld(N.Vector3.Zero);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(way, up), e);
            for (int t = 0; t < wait; t++) { each?.Invoke(); foreach (int x in _drive.Wait(1)) yield return x; }
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
            shots++;
        }
        static string Named(BlockType t, int style) => $"{t.Id}-{t.Styles[style].StyleId}";

        // Alone in the air, its core far off to the side; then on a wall.
        const int Gap = 8;
        var wall = new Structure(cat) { Name = "Lasers on a wall", Mode = CoreMode.Base };
        for (int x = 0; x < set.Count * Gap; x++) for (int y = 0; y <= 7; y++) wall.Set(new Int3(x, y, 0), Building.Make(wall, steel));
        wall.SetCore(new Int3(4, 1, 1), Building.Make(wall, cat.CoreType), Claim.Sleepers);
        var mids = new List<N.Vector3>();
        for (int i = 0; i < set.Count; i++)
        {
            var (t, style) = set[i];
            var one = new Structure(cat) { Name = Named(t, style), Mode = CoreMode.Base };
            one.Set(Int3.Zero, Building.Make(one, t, rot: Orientations.Identity, style: style));
            one.SetCore(new Int3(0, 0, 70), Building.Make(one, cat.CoreType), Claim.Sleepers);
            one.DirtyChunks.Clear();
            Vessel v = Vessel.SpawnBase(zone, one, air.ToNumerics(), turn, stood: true);
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            if (i == 0) Harness.TimeOfDay(zone, hour);
            N.Vector3 mid = Mid(Int3.Zero, t, Orientations.Identity);
            float far = t.Size.Y > 1 ? 7.5f : 4.6f;
            foreach (var (side, off) in new[]
            {
                ("front", new N.Vector3(0.12f, 0.1f, -1f)), ("back", new N.Vector3(0.12f, 0.1f, 1f)), ("left", -N.Vector3.UnitX), ("right", N.Vector3.UnitX), ("top", N.Vector3.UnitY), ("under", -N.Vector3.UnitY),
            })
                foreach (int x in Shoot(v, mid + off * far, mid, $"{Named(t, style)}-{side}", side == "front" ? 45 : 15)) yield return x;
            zone.Remove(v);

            var (lo, hi) = Footprint.Box(t, Orientations.Identity);
            var at = new Int3(i * Gap + 4 - (lo.X + hi.X) / 2, 4 - (t.Size.Y > 1 ? 1 : 0) - lo.Y, -1 - hi.Z);
            if (t == small) for (int z = -2; z <= -1; z++) wall.Set(new Int3(i * Gap + 4, 3, z), Building.Make(wall, steel)); // (a ledge under its body)
            wall.Set(at, Building.Make(wall, t, rot: Orientations.Identity, style: style));
            mids.Add(Mid(at, t, Orientations.Identity));
        }
        wall.DirtyChunks.Clear();
        Vessel w = Vessel.SpawnBase(zone, wall, (ground + Vector3.Up * 0.5f).ToNumerics(), turn);
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        for (int i = 0; i < set.Count; i++)
        {
            float far = set[i].Type.Size.Y > 1 ? 4.6f : 3.1f;
            foreach (var (view, off) in new[] { ("wall", new N.Vector3(-0.62f, 0.42f, -0.9f)), ("wallbelow", new N.Vector3(-0.55f, -0.65f, -0.75f)) })
                foreach (int x in Shoot(w, mids[i] + off * far, mids[i], $"{Named(set[i].Type, set[i].Style)}-{view}", 45)) yield return x;
        }
        zone.Remove(w);

        // Worked: the beam the game draws, from its lens on out.
        foreach (var (t, style) in set)
        {
            Vessel v = LaserLookTest.Rig(_game, t.Id, style, air + Vector3.Up * 20f, turn, out Int3 at);
            N.Vector3 mid = Mid(at, t, v.Structure.Get(at).Rot);
            float far = t.Size.Y > 1 ? 4.6f : 3.1f;
            void Hold() => LaserLookTest.Hold(_game, v);
            foreach (var (view, off) in new[] { ("beam", new N.Vector3(-0.62f, 0.42f, -0.9f)), ("beamside", new N.Vector3(-1.05f, 0.08f, -0.35f)) })
                foreach (int x in Shoot(v, mid + off * far, mid + new N.Vector3(0f, 0f, view == "beam" ? 0f : -1f), $"{Named(t, style)}-{view}", 60, Hold)) yield return x;
            zone.Remove(v);
        }

        // On craft: the Dart with the small one in place of each fixed gun, and a ship's file with the large one it carries.
        for (int k = 0; k < small.StyleCount; k++)
        {
            Structure dart = zone.Data.Blueprint("dart.gbp");
            var seats = dart.Cells().Where(c => dart.TypeOf(c.block)?.Id == "gun-gatling").Select(c => c.pos).ToList();
            foreach (Int3 c in seats) dart.Set(c, default);
            var mid = new List<N.Vector3>();
            foreach (int x in new[] { seats.Min(c => c.X), seats.Max(c => c.X) })
            {
                // As far forward as it goes with its back half over the wing.
                var spots = Enumerable.Range(-4, 9).Select(z => new Int3(x, seats[0].Y, z)).Where(a => Footprint.Cells(a, small, Orientations.Identity).ToList() is var cells
                    && cells.All(c => dart.Get(c).IsEmpty) && cells.Count(c => !dart.Get(c + new Int3(0, -1, 0)).IsEmpty) >= 2).ToList();
                if (spots.Count == 0) throw new InvalidOperationException("SET-UP MISS: no room for the salvage laser on the Dart");
                Int3 at = spots.MinBy(a => a.Z);
                dart.Set(at, Building.Make(dart, small, style: k));
                mid.Add(Mid(at, small, Orientations.Identity));
            }
            dart.DirtyChunks.Clear();
            Vessel d = Vessel.SpawnBase(zone, dart, air.ToNumerics(), turn, stood: true);
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            foreach (var (view, from, to) in new[] { ("craft", mid[0] + new N.Vector3(-3.1f, 1.7f, -3.6f), mid[0]), ("craftwhole", new N.Vector3(-7f, 4.2f, -10f), new N.Vector3(0f, 0.3f, 0f)) })
                foreach (int x in Shoot(d, from, to, $"{Named(small, k)}-{view}", 30)) yield return x;
            zone.Remove(d);
        }
        if (_args.TryGetValue("ship", out string file))
        {
            Structure ship = Blueprint.Load(System.IO.File.ReadAllText(file), cat, out var errors);
            ship.DirtyChunks.Clear();
            Int3 nose = ship.Cells().First(c => ship.TypeOf(c.block)?.Id == big.Id).pos;
            Block came = ship.Get(nose);
            GD.Print($"LASERS {file}: {errors.Count} lines not read; its laser comes as {ship.LookOf(came).StyleId} ({ship.LookOf(came).StyleName})");
            Vessel f = Vessel.SpawnBase(zone, ship, (air + Vector3.Up * 14f).ToNumerics(), turn, stood: true);
            foreach (int x in _drive.UntilSettled(60)) yield return x;
            N.Vector3 centre = Mid(nose, big, came.Rot);
            for (int k = 0; k < big.StyleCount; k++)
            {
                ship.Set(nose, Building.Make(ship, big, rot: came.Rot, style: k));
                f.ApplyEdits();
                foreach (var (view, off, to) in new[] { ("craft", new N.Vector3(-5f, 2.6f, -7.5f), default(N.Vector3)), ("craftwhole", new N.Vector3(-15f, 6f, -20f), new N.Vector3(5f, -1f, 5f)) })
                    foreach (int x in Shoot(f, centre + off, centre + to, $"{Named(big, k)}-{view}", 45)) yield return x;
            }
        }
        GD.Print($"LASERS {shots} pictures in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>
    /// --view=laser-modes --dir=DIR: every laser that mines and repairs, in each form of its lens and bar, close by: worked in each mode, and at rest once
    /// switched to repair; then two of them worked in the dark.
    /// </summary>
    IEnumerable<int> LaserModesView()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1600, 1000));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        Vector3 ground = Play.FlatSpot(_game.Start, 90f, span: 30f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 24f) + Vector3.Up * 0.2f).ToNumerics());
        double noon = Harness.SunHour(zone, at: ground);
        Vector3 sun = zone.ToSunAt(ground, Math.Floor(zone.Days) + noon);
        float turn = MathF.Atan2(-sun.X, -sun.Z) + 0.6f; // (as in LasersView)
        int shots = 0;
        foreach (var (hour, light, wanted) in new[] { (noon, "day", (string[])null), (noon + 0.5, "dark", new[] { "mining-laser-t3-a", "gun-salvage-a" }) })
        {
            Harness.TimeOfDay(zone, hour);
            foreach (var (id, style) in new[] { ("mining-laser-t2", "a"), ("mining-laser-t3", "a"), ("mining-laser-t3", "rails"), ("mining-laser-t3", "jaws"), ("gun-salvage", "a"), ("gun-salvage", "rails"), ("gun-salvage", "jaws"), ("turret-salvage", "a") })
            {
                if (wanted != null && !wanted.Contains($"{id}-{style}")) continue;
                BlockType t = cat.Type(id);
                Vessel v = LaserLookTest.Rig(_game, id, Enumerable.Range(0, t.StyleCount).First(k => t.Styles[k].StyleId == style), ground + Vector3.Up * 34f, turn, out Int3 at);
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                var (lo, hi) = Footprint.Box(t, v.Structure.Get(at).Rot);
                N.Vector3 mid = new N.Vector3(at.X, at.Y, at.Z) + new N.Vector3(lo.X + hi.X, lo.Y + hi.Y, lo.Z + hi.Z) * 0.5f, ahead = mid - N.Vector3.UnitZ * (t.Size.Z * 0.3f);
                Vector3 eye = v.ToWorld(ahead + new N.Vector3(-0.8f, 0.45f, -0.75f) * (t.Size.Y > 1 ? 3.4f : 2.3f));
                _game.FixedCamera = new Transform3D(Basis.LookingAt((v.ToWorld(ahead) - eye).Normalized(), v.ToWorld(N.Vector3.UnitY) - v.ToWorld(N.Vector3.Zero)), eye);
                foreach (var (shot, repair, held) in new[] { ("mine", false, true), ("repair", true, true), ("rest", true, false) })
                {
                    if (light == "dark" && !held) continue;
                    v.FlagBlocks(x => x == t, BlockFlags.Alt, repair, _ => false); // (as its slot's mode does)
                    for (int k = 0; k < 60; k++) { if (held) LaserLookTest.Hold(_game, v); foreach (int x in _drive.Wait(1)) yield return x; }
                    _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{id}-{style}-{light}-{shot}.png");
                    shots++;
                }
                zone.Remove(v);
            }
        }
        GD.Print($"LASER MODES {shots} pictures in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
