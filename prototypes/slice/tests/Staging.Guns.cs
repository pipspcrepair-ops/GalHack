using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// --view=guns --dir=DIR [--only=fixed,turrets,hole,others]: the ship guns on real hull. Each fixed gun on feet on a deck with a bulkhead behind; the first two again beside slopes, by the
    /// back and past the hull's edge; each turret level, as high and as low as it aims; and one gun over a hole in a room's roof, on feet and sealed, as the build preview shows
    /// it and as built, with what the game makes of the room. "others" (asked for by name): six devices that aren't guns, on the same deck.
    /// </summary>
    IEnumerable<int> GunsView()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        string[] only = _args.GetValueOrDefault("only", "fixed,turrets,hole").Split(',');
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1600, 1000));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        BlockType steel = cat.Type("iron-plated"), hard = cat.Type("hardened-plated") ?? cat.Type("iron-plated");
        Vector3 ground = Play.FlatSpot(_game.Start, 90f, span: 30f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 24f) + Vector3.Up * 0.2f).ToNumerics());
        Fell(ground, 90f);
        // The sun just past half way up.
        double hour = Harness.SunHour(zone, at: ground), day = Math.Floor(zone.Days);
        for (double h = 0, noon = hour; h < 0.45; h += 0.01) if (zone.ToSunAt(ground, day + noon + h).Y > 0.55f) hour = noon + h; else break;
        Vector3 sun = zone.ToSunAt(ground, day + hour), air = ground + Vector3.Up * 14f;
        float turn = MathF.Atan2(-sun.X, -sun.Z) - 0.5f;
        Harness.TimeOfDay(zone, hour);
        int shots = 0;

        IEnumerable<int> Shoot(Vessel v, N.Vector3 to, N.Vector3 off, string name, float fov = 45f)
        {
            Vector3 e = v.ToWorld(to + off), l = v.ToWorld(to), up = v.ToWorld(N.Vector3.UnitY) - v.ToWorld(N.Vector3.Zero);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), up), e);
            foreach (int x in _drive.Wait(40)) yield return x;
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
            shots++;
        }
        Structure Hull(string name) => new(cat) { Name = name, Mode = CoreMode.Base };
        void Fill(Structure s, int x0, int x1, int y0, int y1, int z0, int z1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) s.Set(new Int3(x, y, z), Building.Make(s, steel)); }
        void Slope(Structure s, Int3 at, params Dir[] whole) => s.Set(at, Building.Make(s, steel, cat.Shapes.First(q => q.Id == "slope"), Enumerable.Range(0, Orientations.Count).First(r =>
            cat.Shapes.First(q => q.Id == "slope").TurnedTo(r).Where(p => p.Boundary != null && p.Points.Length == 4).Select(p => p.Boundary.Value).ToHashSet().SetEquals(whole))));
        Vessel Stand(Structure s)
        {
            var (lo, hi) = s.Bounds();
            s.SetCore(new Int3(lo.X, lo.Y, hi.Z + 60), Building.Make(s, cat.CoreType), Claim.Sleepers); // (far off, out of the picture)
            s.DirtyChunks.Clear();
            return Vessel.SpawnBase(zone, s, air.ToNumerics(), turn, stood: true);
        }
        // A gun's muzzle is towards -z: cells 0 to D - 1 from its back run from z = 0 down.
        Int3 Gun(Structure s, string id, Int3 back, int? style = null)
        {
            BlockType t = cat.Type(id);
            var (lo, hi) = Footprint.Box(t, Orientations.Identity);
            Int3 at = back - new Int3(0, 0, hi.Z);
            foreach (Int3 c in Footprint.Cells(at, t, Orientations.Identity)) if (!s.Get(c).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: {id} at {at} is in the hull at {c}");
            s.Set(at, style is int k ? Building.Make(s, t, rot: Orientations.Identity, style: k) : Building.Make(s, t, rot: Orientations.Identity));
            return at;
        }
        string[] all = { "gun-gatling", "gun-cannon", "gun-rocket", "gun-laser", "gun-salvage" };
        if (only.Contains("fixed"))
            foreach (string id in all)
            {
                int D = cat.Type(id).Size.Z;
                for (int k = 0; k < cat.Type(id).StyleCount; k++)
                {
                    string name = $"{id}-{cat.Type(id).Styles[k].StyleId}";
                    Structure s = Hull(name);
                    Fill(s, -2, 2, -1, -1, -D, 1); Fill(s, -2, 2, 0, 1, 1, 1);
                    Gun(s, id, Int3.Zero, k);
                    Vessel v = Stand(s);
                    foreach (int x in _drive.UntilSettled(20)) yield return x;
                    N.Vector3 mid = new(0f, 0f, -(D - 1) / 2f);
                    foreach (int x in Shoot(v, mid + new N.Vector3(0, -0.2f, 0), N.Vector3.Normalize(new(-1.0f, 0.62f, -0.85f)) * (0.9f + 0.72f * D), name)) yield return x;
                    if (s.LookOf(s.Get(Int3.Zero)).StyleId == cat.Type(id).Styles[cat.Type(id).FirstStyle].StyleId)
                        foreach (int x in Shoot(v, new N.Vector3(0f, -0.2f, -0.6f), new(-1.5f, 0.35f, -0.9f), name + "-feet")) yield return x;
                    zone.Remove(v);
                }
                if (id is not ("gun-gatling" or "gun-cannon" or "gun-salvage")) continue;
                // Its back third between slopes, a wall of hull on its left only past its body; and hung by its back; and its barrel alone over hull.
                foreach (string how in new[] { "slopes", "back", "nose" })
                {
                    Structure s = Hull($"{id} {how}");
                    if (how == "slopes")
                    {
                        Fill(s, -2, 2, -2, -2, -D, 1);
                        for (int z = -D + 1; z <= 0; z++) { Slope(s, new Int3(-1, -1, z), Dir.NegY, Dir.NegX); Slope(s, new Int3(1, -1, z), Dir.NegY, Dir.PosX); }
                        Slope(s, new Int3(0, -1, -1), Dir.NegY, Dir.PosZ); Fill(s, 0, 0, -1, -1, 0, 1); Slope(s, new Int3(-1, 0, 0), Dir.NegX, Dir.NegY); Fill(s, -2, -2, -1, 0, -D, 1);
                    }
                    else if (how == "back") Fill(s, -2, 2, -2, 2, 1, 1);
                    else Fill(s, -2, 2, -1, -1, -D - 1, -D + 1);
                    Gun(s, id, Int3.Zero);
                    Vessel v = Stand(s);
                    foreach (int x in _drive.UntilSettled(20)) yield return x;
                    if (how == "slopes")
                    {
                        foreach (int x in Shoot(v, new N.Vector3(0f, -0.3f, -0.6f), new(1.3f, 1.1f, -1.5f), $"{id}-{how}")) yield return x;
                        foreach (int x in Shoot(v, new N.Vector3(-0.3f, -0.3f, -0.2f), new(1.9f, 0.35f, 0.1f), $"{id}-{how}-2")) yield return x;
                    }
                    else foreach (int x in Shoot(v, new N.Vector3(0f, -0.2f, -(D - 1) / 2f), N.Vector3.Normalize(how == "back" ? new(-1.0f, 0.5f, -0.4f) : new(-1.0f, 0.45f, -0.7f)) * (0.9f + 0.72f * D), $"{id}-{how}")) yield return x;
                    zone.Remove(v);
                }
            }
        if (only.Contains("turrets"))
            foreach (string id in new[] { "turret-pd", "turret-minigun", "turret-flak", "turret-rocket", "turret-salvage", "turret-plasma", "turret-artillery" })
            {
                int W = cat.Type(id).Size.X;
                Structure s = Hull(id);
                Fill(s, -1, W, -1, -1, -1, W);
                Int3 at = Gun(s, id, new Int3(0, 0, W - 1));
                Vessel v = Stand(s);
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                Aiming aim = Aiming.Of(s.LookOf(s.Get(at))).Value;
                N.Vector3 mid = new((W - 1) / 2f, W * 0.24f - 0.3f, (W - 1) / 2f);
                foreach (var (name, pitch) in new[] { ("level", 0f), ("high", aim.Most), ("low", aim.Least) })
                {
                    if (name != "level" && !s.Aim(at, 0f, pitch)) throw new InvalidOperationException($"SET-UP MISS: {id} doesn't aim {name}");
                    foreach (int x in Shoot(v, mid, N.Vector3.Normalize(new(-1.0f, 0.55f, -0.95f)) * (1.2f * W + 0.5f), $"{id}-{name}")) yield return x;
                    if (name != "low") foreach (int x in Shoot(v, mid, N.Vector3.Normalize(new(-1.0f, 0.55f, 0.95f)) * (1.2f * W + 0.5f), $"{id}-{name}-rear")) yield return x;
                }
                // The point defence's drum lies low under its barrel: as it reads from across a deck.
                if (id == "turret-pd") { s.Aim(at, 0f, 0f); foreach (int x in Shoot(v, mid, N.Vector3.Normalize(new(-1.0f, 0.25f, -0.95f)) * 15f, $"{id}-far", 20f)) yield return x; }
                zone.Remove(v);
            }
        // What stood here before the guns, on the same deck at the same height: a round thruster beside where a gun's feet are; and the devices a stretched box shows most on.
        if (only.Contains("others"))
            foreach (var (id, style) in new[] { ("thruster-t1", 2), ("thruster-t5", 2), ("warp-drive-t1", 0), ("comms-t3", 0), ("door-plain-5x5x1", 2), ("double-bed", 0) })
            {
                BlockType t = cat.Type(id);
                Int3 z = t.Size;
                Structure s = Hull(id);
                Fill(s, -1, z.X, -1, -1, -1, z.Z);
                Gun(s, id, new Int3(0, 0, z.Z - 1), style);
                Vessel v = Stand(s);
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                N.Vector3 mid = new((z.X - 1) / 2f, z.Y * 0.4f - 0.4f, (z.Z - 1) / 2f);
                float far = 0.8f + 1.05f * z.ToVector3().Length();
                foreach (int x in Shoot(v, mid, N.Vector3.Normalize(new(-1.0f, 0.45f, -0.85f)) * far, id)) yield return x;
                foreach (int x in Shoot(v, mid, N.Vector3.Normalize(new(-1.0f, 0.3f, 0.95f)) * far, id + "-rear")) yield return x;
                if (id == "thruster-t1") foreach (int x in Shoot(v, new N.Vector3(0f, -0.2f, 1f), new(-1.5f, 0.35f, 0.9f), id + "-under")) yield return x; // (as near and as low as a gun's feet are looked at)
                zone.Remove(v);
                if (id != "thruster-t1") continue;
                // And turned about, its nozzle where a gun's body is, from the very place a gun's feet are looked at.
                int about = Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, Dir.PosY) == Dir.PosY && Orientations.ToWorld(r, Dir.PosZ) == Dir.NegZ);
                s = Hull(id + " turned");
                Fill(s, -2, 2, -1, -1, -3, 1); Fill(s, -2, 2, 0, 1, 1, 1);
                s.Set(new Int3(0, 0, -Footprint.Box(t, about).max.Z), Building.Make(s, t, rot: about, style: style));
                v = Stand(s);
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                foreach (int x in Shoot(v, new N.Vector3(0f, -0.2f, -0.6f), new(-1.5f, 0.35f, -0.9f), id + "-as-a-gun")) yield return x;
                zone.Remove(v);
            }
        if (only.Contains("hole"))
        {
            const string id = "gun-gatling";
            foreach (string style in new[] { "bare", "a" })
            {
                BlockType t = cat.Type(id);
                Structure s = Hull($"{id} over a hole");
                Fill(s, -2, 2, -4, -1, -5, 1);
                for (int x = -1; x <= 1; x++) for (int y = -3; y <= -2; y++) for (int z = -4; z <= 0; z++) s.Set(new Int3(x, y, z), default);
                s.Set(new Int3(0, -1, -1), default);
                Vessel v = Stand(s);
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                Block block = Building.Make(s, t, rot: Orientations.Identity, style: Array.FindIndex(t.Styles, q => q.StyleId == style));
                Int3 at = Int3.Zero - new Int3(0, 0, Footprint.Box(t, Orientations.Identity).max.Z);
                var ghosts = new GhostPreview();
                _game.AddChild(ghosts);
                Vector3 o = v.ToWorld(N.Vector3.Zero);
                ghosts.ShowGhosts(new Transform3D(new Basis(v.ToWorld(N.Vector3.UnitX) - o, v.ToWorld(N.Vector3.UnitY) - o, v.ToWorld(N.Vector3.UnitZ) - o), o), s, new List<(Int3, Block, Color)> { (at, block, GhostPreview.Valid) });
                N.Vector3 mid = new(0f, -0.4f, -1.5f), above = N.Vector3.Normalize(new(-1.0f, 0.62f, -0.75f)) * 4.0f, inside = new(0.9f, -1.6f, 1.2f);
                foreach (int x in Shoot(v, mid, above, $"hole-{style}-preview")) yield return x;
                foreach (int x in Shoot(v, new N.Vector3(0f, -0.8f, -1f), inside, $"hole-{style}-preview-inside")) yield return x;
                ghosts.QueueFree();
                s.Set(at, block);
                v.ApplyEdits();
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                RoomReport r = Rooms.Detect(s);
                GD.Print($"GUNS over a hole, {s.LookOf(s.Get(at)).StyleName}: {r.Sealed.Count()} sealed, {r.Leaking.Count()} leaking");
                foreach (int x in Shoot(v, mid, above, $"hole-{style}")) yield return x;
                foreach (int x in Shoot(v, new N.Vector3(0f, -0.8f, -1f), inside, $"hole-{style}-inside")) yield return x;
                zone.Remove(v);
            }
        }
        GD.Print($"GUNS {shots} pictures in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
