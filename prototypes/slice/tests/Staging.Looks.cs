using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vehicles;
using Slice.Vessels;
using Weather.Model;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// Every style of the thrusters (all tiers), the command chairs with a sleeper in each, the hover bikes standing and ridden, and the
    /// crates, junction boxes and healing booth, each from more than one side: --dir=folder, --time=hour of the day (0 to 1), --part=thrusters,
    /// chairs, bikes or pieces, or several joined by a + (all of them when left out), --lamp: at midnight there, by one lit lamp.
    /// </summary>
    IEnumerable<int> LooksView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.36));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        _game.Visor.Visible = false;
        string dir = _args.GetValueOrDefault("dir", "looks");
        string[] only = _args.GetValueOrDefault("part")?.Split('+');
        bool Wanted(string part) => only == null || only.Contains(part);
        Directory.CreateDirectory(dir);
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 40f, span: 26f);
        Fell(site, 34f);
        if (_args.ContainsKey("lamp"))
        {
            double lon = ((site.X / _game.Zone.Planet.Width) % 1.0 + 1.0) % 1.0;
            Harness.TimeOfDay(_game.Zone, ((0.5 - lon) % 1.0 + 1.0) % 1.0);
        }
        IEnumerable<int> From(string tag, Vector3 eye, Vector3 at)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(12)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, $"{tag}.png"))) yield return x;
        }

        Catalogue cat = _game.Zone.Data.Catalogue;
        // A slab to stand things on, clear of the ground.
        Vessel Slab(string name, int w, int d, System.Action<Structure> on)
        {
            var s = new Structure(cat) { Name = name };
            for (int x = 0; x < w; x++)
                for (int z = 0; z < d; z++)
                    if (x + z > 0) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("base-block")));
            s.SetCore(Int3.Zero, Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
            on(s);
            s.DirtyChunks.Clear();
            float highest = float.MinValue;
            for (int x = 0; x <= w; x += 2) for (int z = 0; z <= d; z += 2) highest = Mathf.Max(highest, _game.Zone.Grounds.Natural(site.X + x - w / 2, site.Z + z - d / 2));
            return Vessel.SpawnBase(_game.Zone, s, new N.Vector3(site.X - w / 2, highest + 1.6f, site.Z - d / 2), 0f);
        }
        _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, -26f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        if (_args.ContainsKey("lamp"))
        {
            // A lamp on a post, shining to -x across the site, with the power for it behind.
            var s = new Structure(cat) { Name = "Lamp post", Mode = CoreMode.Base };
            Block wall = Building.Make(s, cat.Type("base-block"));
            for (int x = 1; x <= 11; x++) for (int z = -1; z <= 2; z++) s.Set(new Int3(x, 0, z), wall);
            for (int y = 1; y <= 3; y++) s.Set(new Int3(1, y, 0), wall);
            Orientations.TryParse("+y-x", out int port);
            s.Set(new Int3(0, 3, 0), Building.Make(s, cat.Type("light"), null, port));
            s.SetCore(new Int3(3, 1, -1), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
            s.Set(new Int3(3, 1, 1), Building.Make(s, cat.Type("generator-t1")));
            s.Set(new Int3(6, 1, 0), Building.Make(s, cat.Type("capacitor-t1")));
            s.Set(new Int3(9, 1, 0), Building.Make(s, cat.Type("container-t1")));
            s.DirtyChunks.Clear();
            Vector3 foot = site + new Vector3(3.6f, 0f, -1f);
            Vessel lamp = Vessel.SpawnBase(_game.Zone, s, new N.Vector3(foot.X, _game.Zone.Grounds.Natural(foot.X, foot.Z) + 0.5f, foot.Z), 0f);
            lamp.Storage.Add("biofuel", 40);
            foreach (int x in _drive.Wait(60)) yield return x;
            if (!lamp.Powered) throw new System.InvalidOperationException("SET-UP MISS: the lamp post has no power");
        }

        if (Wanted("thrusters"))
        {
            var tiers = cat.Types.Where(t => t is { Function: "thruster" } && t.Styles != null && t.Styles[0] == t).OrderBy(t => t.Cells).ToList();
            foreach (BlockType t in tiers)
            {
                Int3 z = t.Size;
                Vessel v = Slab(t.Id, 3 * (z.X + 2) + 2, z.Z + 4, s =>
                {
                    for (int style = 0; style < t.StyleCount; style++) s.Set(new Int3(2 + style * (z.X + 2), 1, 2), Building.Make(s, t, style: style));
                });
                foreach (int x in _drive.Wait(20)) yield return x;
                float size = Mathf.Max(z.X, Mathf.Max(z.Y, z.Z));
                Vector3 mid = v.ToWorld(new N.Vector3(1.5f * (z.X + 2) + 0.5f, 0.5f + z.Y * 0.5f, 1.5f + z.Z * 0.5f));
                float back = 2.4f + 1.9f * size;
                foreach (int x in From($"{t.Id}-1-mount", mid + new Vector3(back * 0.35f, back * 0.3f, -back), mid)) yield return x;
                foreach (int x in From($"{t.Id}-2-nozzles", mid + new Vector3(-back * 0.4f, back * 0.45f, back), mid)) yield return x;
                for (int style = 0; style < t.StyleCount; style++)
                {
                    // Each on its own, from either side: a person's height over it, near enough to read its signs.
                    Vector3 one = v.ToWorld(new N.Vector3(2f + style * (z.X + 2) + (z.X - 1) * 0.5f, 0.5f + z.Y * 0.5f, 1.5f + z.Z * 0.5f));
                    float near = 0.9f + 1.25f * size;
                    foreach (int side in new[] { -1, 1 })
                        foreach (int x in From($"{t.Id}-{(char)('a' + style)}-{(side < 0 ? "left" : "right")}", one + new Vector3(side * near, near * 0.75f, near * 0.45f), one)) yield return x;
                }
                _game.FixedCamera = null;
                _game.Zone.Remove(v);
                foreach (int x in _drive.Wait(3)) yield return x;
            }
        }
        if (Wanted("chairs"))
        {
            foreach (BlockType type in cat.Types.Where(t => t != null && Vessel.IsChair(t) && t.StyleCount > 1 && t.Styles[0] == t).ToList())
                for (int style = 0; style < type.StyleCount; style++)
                {
                    Vessel v = SeatedTest.Floor(_game, type, site, 0, style);
                    foreach (int x in _drive.Wait(20)) yield return x;
                    Vector3 seat = v.DrawTransform * (v.Seat ?? N.Vector3.Zero).ToGodot();
                    string tag = $"chair-{(char)('a' + style)}";
                    foreach (int x in From($"{tag}-1-empty", seat + new Vector3(1.6f, 0.9f, -2.2f), seat + Vector3.Up * 0.1f)) yield return x;
                    foreach (int x in From($"{tag}-2-behind", seat + new Vector3(-1.5f, 1.1f, 2.1f), seat + Vector3.Up * 0.1f)) yield return x;
                    v.TakeChair(SeatedTest.Anchor);
                    _game.Survivor.Sit(v);
                    foreach (int x in _drive.Wait(60)) yield return x;
                    foreach (int x in From($"{tag}-3-sat", seat + new Vector3(1.6f, 0.9f, -2.2f), seat + Vector3.Up * 0.2f)) yield return x;
                    foreach (int x in From($"{tag}-4-sat-side", seat + new Vector3(2.5f, 0.5f, 0.1f), seat + Vector3.Up * 0.2f)) yield return x;
                    _game.FixedCamera = null;
                    _game.ThirdPerson = false;
                    foreach (int x in _drive.Wait(10)) yield return x;
                    foreach (int x in Shot(Path.Combine(dir, $"{tag}-5-own-eyes.png"))) yield return x;
                    _game.Survivor.StandUp();
                    foreach (int x in _drive.Wait(5)) yield return x;
                    _game.Zone.Remove(v);
                    _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, -26f)).ToNumerics()); // (out of the next one's picture)
                    foreach (int x in _drive.Wait(5)) yield return x;
                }
        }
        if (Wanted("bikes"))
        {
            var row = BikeModel.Styles.Select((s, i) => _game.Bikes.Place(Ground(site + new Vector3(3f * (i - 1), 0f, 0f)), 0f, s.Id)).ToList();
            foreach (int x in _drive.Wait(60)) yield return x;
            Vector3 mid = row[1].Position + Vector3.Up * 0.3f;
            foreach (int x in From("bikes-1-front", mid + new Vector3(2.5f, 1.8f, -5.5f), mid)) yield return x;
            foreach (int x in From("bikes-2-behind", mid + new Vector3(-2.5f, 1.8f, 5.5f), mid)) yield return x;
            foreach (HoverBike bike in row) _game.Bikes.Remove(bike);
            foreach (var style in BikeModel.Styles)
            {
                HoverBike bike = _game.Bikes.Place(Ground(site), 0f, style.Id);
                foreach (int x in _drive.Wait(30)) yield return x;
                Vector3 still = bike.Position + Vector3.Up * 0.25f;
                foreach (int x in From($"bike-{style.Id}-front", still + new Vector3(1.6f, 0.7f, -1.9f), still)) yield return x;
                foreach (int x in From($"bike-{style.Id}-side", still + new Vector3(-2.6f, 0.4f, 0.1f), still)) yield return x;
                _game.FixedCamera = null;
                _game.Survivor.Mount(bike);
                _game.ThirdPerson = true;
                _game.Controls.Hold(Key.W);
                foreach (int x in _drive.Wait(45)) yield return x;
                Vector3 to = bike.Position + bike.Attitude.X * 2.6f + bike.Attitude.Z * 1.4f + Vector3.Up * 0.9f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(bike.Position + Vector3.Up * 0.4f - bike.Attitude.Z * 0.4f - to, Vector3.Up), to);
                foreach (int x in Shot(Path.Combine(dir, $"bike-{style.Id}-ridden.png"))) yield return x;
                // The hands on the bars, from ahead.
                to = bike.Position + bike.Attitude.X * 1.1f - bike.Attitude.Z * 1.5f + Vector3.Up * 1.35f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(bike.Position + Vector3.Up * 0.9f - bike.Attitude.Z * 0.3f - to, Vector3.Up), to);
                foreach (int x in Shot(Path.Combine(dir, $"bike-{style.Id}-hands.png"))) yield return x;
                _game.FixedCamera = null;
                foreach (int x in Shot(Path.Combine(dir, $"bike-{style.Id}-ridden-behind.png"))) yield return x;
                _game.Controls.Hold(Key.W, false);
                foreach (int x in _drive.Wait(60)) yield return x;
                _game.Survivor.Dismount();
                _game.ThirdPerson = false;
                _game.Bikes.Remove(bike);
            }
        }
        if (Wanted("pieces"))
        {
            Vessel v = Slab("Pieces", 14, 5, s =>
            {
                for (int x = 0; x < 14; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 4), Building.Make(s, cat.Type("base-block")));
                s.Set(new Int3(11, 1, 2), Building.Make(s, cat.Types.First(t => t != null && t.Function == "healing" || t != null && t.Id.StartsWith("healing"))));
            });
            foreach (int x in _drive.Wait(20)) yield return x;
            int at = 2;
            foreach (string id in new[] { "cargo-crate", "timber-crate", "junction-box", "breaker-panel" })
            {
                DecoPiece piece = Slice.Places.Decor.Shared.Catalogue.Piece(id);
                bool wall = piece.Mount == DecoMount.Wall;
                Int3 place = wall ? new Int3(at, 2, 3) : new Int3(at, 1, 2), target = wall ? new Int3(at, 2, 4) : new Int3(at, 0, 2);
                var plan = _game.Builder.PlanDeco(v, piece, target, place, 0);
                GD.Print($"  {id}: {plan.Why ?? "set"}");
                if (plan.Why == null) v.AddDeco(id, place, plan.Yaw, plan.Cells, plan.Local);
                Vector3 p = v.ToWorld(place.ToVector3());
                foreach (int x in From($"{id}-1", p + new Vector3(1.0f, 0.8f, -1.9f), p)) yield return x;
                foreach (int x in From($"{id}-2", p + new Vector3(-1.4f, 0.9f, wall ? -1.0f : 1.4f), p)) yield return x;
                at += 2;
            }
            Vector3 booth = v.ToWorld(new N.Vector3(11f, 1.3f, 2f));
            foreach (int x in From("booth-1", booth + new Vector3(1.8f, 0.8f, -3.2f), booth)) yield return x;
            foreach (int x in From("booth-2-foot", booth + new Vector3(1.4f, 0.2f, -2.0f), booth - Vector3.Up * 0.7f)) yield return x;
            _game.FixedCamera = null;
            _game.Zone.Remove(v);
        }
    }
}
