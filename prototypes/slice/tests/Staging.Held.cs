using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Player;
using Wildlife;
using WeatherKind = Weather.Model.WeatherKind;
using Slice.Surface;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// --view=held --dir=DIR [--items=a,b] [--parts=items,helmet,walk,wall,gap,corner,along,spin,ladder,hands,first]: a sleeper with each thing in hand on a level pad (best on bare
    /// ground: --type=dune), one PNG a moment (part-item-stance-side.png). STAGING: another sleeper's record is set by hand; on the ladder it is
    /// the player's own, by the game's keys.
    /// </summary>
    IEnumerable<int> HeldView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.38));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        string dir = _args.GetValueOrDefault("dir", "held");
        Directory.CreateDirectory(dir);
        string[] parts = _args.GetValueOrDefault("parts", "items,helmet,walk,wall,gap,corner,along,ladder,hands,first").Split(',');
        string[] items = _args.GetValueOrDefault("items", "line-rifle,pump-scattergun,tack-pistol,hunting-bow,sleeper-tool,mining-drill,plating-gun,scanner").Split(',');
        Vector3 spot = Play.FlatSpot(_game.Survivor.WorldFeet, 20f, span: 10f);
        foreach (int x in _drive.Wait(20)) yield return x;
        CrouchRig rig = CrouchRig.Build(_game, spot);
        Vector3 at = rig.Start + new Vector3(0f, 0f, 0.5f);
        _game.Survivor.PlaceOutside((at + new Vector3(5f, 0f, 4f)).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        Sleeper b = null;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), at, s => b = s)) yield return x;
        _game.Visor.Visible = false;
        foreach (long id in _game.Zone.Streamer.FloraNear(at, 45f).Select(p => p.Id).ToList()) // STAGING: bare ground round them
        {
            _game.Zone.Planet.Felled.Add(id);
            _game.Zone.Streamer.Fell(id);
        }

        double max = _game.Suit.Sim.Data.Vitals.Health.Max;
        void Live() => _game.Suit.Vitals.Health = b.Suit.Vitals.Health = max;
        void Stand(Vector3 feet, float yaw)
        {
            b.Body.PlaceOutside(feet.ToNumerics());
            (b.Body.Yaw, b.Body.Pitch) = (yaw, 0f);
        }
        void Look(Sleeper who, bool low, Vector3 from)
        {
            Basis turn = new(Vector3.Up, who.Body.Yaw);
            bool beside = MathF.Abs(from.X) > MathF.Abs(from.Z); // (from the front what is held comes at the lens: further off)
            float side = beside ? 0.35f : 0f;
            Vector3 mid = who.Body.WorldFeet + turn * new Vector3(0f, low ? 0.55f : 0.95f, -side);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(-(turn * from).Normalized(), Vector3.Up), mid + turn * from.Normalized() * (beside ? low ? 1.9f : 2f : low ? 2.6f : 2.8f));
        }
        IEnumerable<int> Holding(string item, bool low, bool up, bool walks, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Live();
                b.Body.WantCrouch = low;
                b.Body.Legs.Move = walks ? new System.Numerics.Vector2(0f, -1f) : default;
                b.Holds = new HeldSight(item, up, At: b.Body.WorldEye() + b.Body.WorldLook() * 20f, Lamp: new Color("ffb703"));
                yield return 0;
            }
        }
        void Save(string name) => _game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        var sides = new (string Name, Vector3 From)[] { ("right", new(1f, 0.05f, 0f)), ("left", new(-1f, 0.05f, 0f)), ("front", new(0.15f, 0.05f, -1f)), ("back", new(0.15f, 0.05f, 1f)) };
        IEnumerable<int> Stances(string part, IEnumerable<string> some, bool walks, Func<bool, bool, (Vector3 Feet, float Yaw)> place)
        {
            var lamp = new OmniLight3D { OmniRange = 9f, LightEnergy = 1.6f, Visible = part is "wall" or "gap" }; // STAGING: it's dark under the passage's roof
            _game.AddChild(lamp);
            foreach (string item in some)
                foreach (bool low in part == "gap" ? new[] { true } : new[] { false, true })
                    foreach (bool up in new[] { false, true })
                    {
                        (Vector3 feet, float yaw) = place(low, up);
                        Stand(feet, yaw);
                        foreach (int x in Holding(item, low, up, walks || part == "wall", 50)) yield return x;
                        foreach (var (name, from) in sides)
                        {
                            if (part is "wall" or "gap" && name is "front" or "back") continue;
                            Look(b, low, from);
                            foreach (int x in Holding(item, low, up, walks, 3)) { Look(b, low, from); lamp.GlobalPosition = _game.FixedCamera.Value.Origin + Vector3.Up * 0.2f; yield return x; }
                            Save($"{part}-{item}-{(low ? "crouch" : "stand")}-{(up ? "up" : "low")}-{name}");
                        }
                    }
        }
        string[] few = items.Where(i => i is "line-rifle" or "hunting-bow" or "mining-drill" or "sleeper-tool").ToArray();
        if (parts.Contains("first")) // (the hands before the eye have a render layer of their own now: the same frame drawn with it, on main's layer, and with it again)
            foreach (string item in few)
            {
                if (_game.Pack[item] == 0) _game.Pack.Add(item, 1);
                foreach (int x in CoreScanStage.Hold(Play, item, _ => { })) yield return x;
                foreach (int x in _drive.Wait(40)) yield return x;
                var hands = _game.Hands.FindChildren("*", nameof(MeshInstance3D), owned: false).Cast<MeshInstance3D>().Where(m => m.Layers == 1u << (Hands.Layer - 1)).ToList();
                byte[] Drawn(uint layers)
                {
                    foreach (MeshInstance3D m in hands) m.Layers = layers;
                    RenderingServer.ForceDraw(false, 0d);
                    return _game.GetViewport().GetTexture().GetImage().GetData();
                }
                uint own = 1u << (Hands.Layer - 1);
                byte[] now = Drawn(own), main = Drawn(1u), again = Drawn(own), none = Drawn(0u);
                Drawn(own);
                int Off(byte[] other) => now.Zip(other, (p, q) => p == q ? 0 : 1).Sum();
                GD.Print($"(first person with {item}: {Off(main)} of {now.Length} bytes differ from main's layer, {Off(again)} from itself drawn again, {Off(none)} with no hands; {hands.Count} parts)");
                Save($"first-{item}");
            }
        if (parts.Contains("items")) foreach (int x in Stances("items", items, false, (_, _) => (at, 0f))) yield return x;
        if (parts.Contains("helmet"))
        {
            b.Suit.Sim.Player.Gear.HelmetOn = true;
            foreach (int x in Stances("helmet", few, false, (_, _) => (at, 0f))) yield return x;
            b.Suit.Sim.Player.Gear.HelmetOn = false;
        }
        if (parts.Contains("walk")) foreach (int x in Stances("walk", few, true, (_, _) => (at + new Vector3(3f, 0f, 2f), 0f))) yield return x;
        if (parts.Contains("wall")) foreach (int x in Stances("wall", few, false, (_, _) => (new Vector3(rig.Start.X + CrouchRig.Width / 2f + 0.15f, at.Y, rig.Near + 0.8f), 0f))) yield return x; // (at the passage's corner)
        if (parts.Contains("gap")) foreach (int x in Stances("gap", few, false, (_, _) => (new Vector3(rig.Start.X, at.Y, rig.Near - 0.6f), 0f))) yield return x;
        if (parts.Contains("corner") || parts.Contains("along") || parts.Contains("spin"))
        {
            // An inner corner on the pad, seen from over and behind them; and a walk into it, turned out of it and on along its other wall, a picture every fourth frame.
            Vector3 in1 = at + new Vector3(-3f, 0f, 1f);
            var corner = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0 };
            foreach (Aabb box in new[] { new Aabb(in1 + new Vector3(-3f, 0f, -0.3f), new Vector3(3.3f, 2.4f, 0.3f)), new Aabb(in1, new Vector3(0.3f, 2.4f, 3f)) })
            {
                corner.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size }, Position = box.GetCenter() });
                corner.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = box.Size }, Position = box.GetCenter(), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("8d8a82"), Roughness = 0.9f } });
            }
            _game.Zone.AddChild(corner);
            var from = new Transform3D(Basis.LookingAt(new Vector3(0.75f, -0.45f, -0.8f).Normalized(), Vector3.Up), in1 + new Vector3(-2.2f, 2.2f, 2.3f));
            if (parts.Contains("corner"))
                foreach (string item in few)
                    foreach (bool low in new[] { false, true })
                        foreach (bool up in new[] { false, true })
                        {
                            Stand(in1 + new Vector3(-0.5f, 0f, 0.5f), -MathF.PI / 4f);
                            _game.FixedCamera = from;
                            foreach (int x in Holding(item, low, up, true, 60)) yield return x;
                            Save($"corner-{item}-{(low ? "crouch" : "stand")}-{(up ? "up" : "low")}-over");
                        }
            if (parts.Contains("along"))
                foreach (string item in few.Where(i => i is "line-rifle" or "hunting-bow"))
                    foreach (bool low in new[] { false, true })
                    {
                        Stand(in1 + new Vector3(-0.45f, 0f, 2.2f), 0f);
                        _game.FixedCamera = from;
                        foreach (int x in Holding(item, low, false, false, 30)) yield return x;
                        for (int i = 0; i < 120; i++)
                        {
                            b.Body.Yaw = Math.Clamp((i - 70) / 30f, 0f, 1f) * MathF.PI / 2f;
                            foreach (int x in Holding(item, low, false, i is < 70 or > 100, 1)) yield return x;
                            if (i >= 24 && i % 4 == 0) Save($"along-{item}-{(low ? "crouch" : "stand")}-{i:000}");
                        }
                    }
            if (parts.Contains("spin")) // once round on the spot in a second and a half, every frame of it, and how far each elbow goes in it over the body
                foreach (var (item, up) in new[] { ("mining-drill", true), ("hunting-bow", false) })
                {
                    Stand(in1 + new Vector3(-0.45f, 0f, 0.45f), -MathF.PI / 4f);
                    _game.FixedCamera = from;
                    foreach (int x in Holding(item, false, up, false, 60)) yield return x;
                    for (int i = 0; i < 90; i++)
                    {
                        b.Body.Yaw = -MathF.PI / 4f + i / 90f * MathF.Tau;
                        foreach (int x in Holding(item, false, up, false, 1)) yield return x;
                        Save($"spin-{item}-{i:00}");
                        if (CharacterModel.RigOf(_game.FigureOf(b)) is { } bones) GD.Print($"SPIN|{item}|{i}|{bones.ArmOf(0).elbow}|{bones.ArmOf(1).elbow}"); // (not on main)
                    }
                }
            corner.QueueFree();
        }
        if (parts.Contains("hands")) b.Suit.Sim.Player.Gear.HelmetOn = true; // (the same whatever parts ran before)
        if (parts.Contains("hands")) // (the crouched hand close up, from the same spots whatever it does)
            foreach (var (item, up, look, from) in new[]
                     {
                         ("tack-pistol", true, new Vector3(0.1f, 0.78f, -0.5f), new Vector3(0.75f, 0.12f, -0.15f)), ("tack-pistol", false, new(0.15f, 0.45f, -0.35f), new(0.75f, 0.12f, -0.15f)),
                         ("line-rifle", true, new(0.15f, 0.7f, -0.4f), new(0.9f, 0.1f, -0.1f)), ("line-rifle", false, new(0.15f, 0.5f, -0.4f), new(0.9f, 0.1f, -0.1f)),
                         ("hunting-bow", true, new(-0.1f, 0.7f, -0.35f), new(1.6f, 0.1f, -0.2f)), ("hunting-bow", true, new(-0.1f, 0.65f, -0.5f), new(0.2f, 0.1f, -1.6f)),
                         ("hunting-bow", false, new(-0.25f, 0.4f, -0.2f), new(-1.5f, 0.15f, -0.1f)),
                     })
            {
                Stand(at, 0f);
                foreach (int x in Holding(item, true, up, false, 60)) yield return x;
                Vector3 mid = b.Body.WorldFeet + look;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(-from.Normalized(), Vector3.Up), mid + from);
                foreach (int x in Holding(item, true, up, false, 4)) yield return x;
                Save($"hands-{item}-{(up ? "up" : "low")}-{(MathF.Abs(from.Z) > MathF.Abs(from.X) ? "front" : "side")}");
            }
        if (parts.Contains("door")) // (raised: walked up to an open door 2 m wide, in it, and at the wall beside it; the bow and the drill before one 1 m wide too)
        {
            Vector3 clear = Play.FlatSpot(at, 30f, span: 14f);
            CrouchRig pad = CrouchRig.Build(_game, clear);
            var (wall, doors, near, _) = HeldSeenTest.Doorways(_game.Zone, pad.Start with { Y = pad.Top });
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (var (item, name, x0, z0, from) in new[]
                     {
                         ("line-rifle", "before", doors[1], near + 0.5f, new Vector3(1f, 0.12f, 0.55f)), ("line-rifle", "in", doors[1], near - 0.5f, new Vector3(0.8f, 0.12f, -1f)), ("line-rifle", "beside", doors[1] - 2f, near + 0.5f, new Vector3(1f, 0.12f, 0.55f)),
                         ("line-rifle", "before1", doors[0], near + 0.5f, new Vector3(1f, 0.12f, 0.55f)), ("mining-drill", "before1", doors[0] + 0.1f, near + 0.5f, new Vector3(1f, 0.12f, 0.55f)),
                         ("hunting-bow", "before1", doors[0], near + 0.5f, new Vector3(1f, 0.12f, 0.55f)), ("hunting-bow", "before", doors[1], near + 0.5f, new Vector3(1f, 0.12f, 0.55f)),
                         ("hunting-bow", "behind", doors[1], near + 0.5f, new Vector3(0.25f, 0.12f, 1f)),
                     })
            {
                // (Walked there, and pictured as they come to it.)
                Stand(new Vector3(x0, pad.Top + 0.05f, z0 + 1.6f), 0f);
                for (int i = 0; i < 240 && b.Body.WorldFeet.Z > z0; i++)
                {
                    foreach (int x in Holding(item, false, true, true, 1)) yield return x;
                    Vector3 mid = new(x0, pad.Top + 0.95f, z0 - 0.35f);
                    _game.FixedCamera = new Transform3D(Basis.LookingAt(-from.Normalized(), Vector3.Up), mid + from.Normalized() * 2.5f);
                }
                foreach (int x in Holding(item, false, true, false, 25)) yield return x;
                Save($"door-{item}-{name}");
                GD.Print($"(held view: {item} {name}: {b.Body.WorldFeet.Z - near:F2} m before the wall's face, room {b.Room:F2}, beside {string.Join(' ', Enumerable.Range(0, Wildlife.Beside.Ways).Select(k => $"{b.Beside[k].Z:F2}"))})");
            }
            b.Holds = default;
        }
        if (parts.Contains("ladder"))
        {
            b.Holds = default;
            var cat = _game.Zone.Data.Catalogue;
            var wall = new GalHack.Structures.Structure(cat) { Name = "Ladder" };
            for (int x = -1; x <= 1; x++)
                for (int y = 0; y <= 3; y++) wall.Set(new GalHack.Structures.Int3(x, y, 1), GalHack.Structures.Building.Make(wall, cat.Type("steel")));
            for (int y = 0; y <= 3; y++) wall.Set(new GalHack.Structures.Int3(0, y, 0), GalHack.Structures.Building.Make(wall, cat.Type("ladder"), null, GalHack.Structures.Orientations.Identity));
            wall.Set(new GalHack.Structures.Int3(2, 0, 1), GalHack.Structures.Building.Make(wall, cat.CoreType));
            wall = TestRows.Ours(wall);
            wall.DirtyChunks.Clear();
            float cell = wall.Grid.CellSize;
            var v = Slice.Vessels.Vessel.SpawnBase(_game.Zone, wall, (at + new Vector3(4f, cell * 0.5f, 0f)).ToNumerics(), 0f);
            foreach (int x in _drive.Wait(60)) yield return x;
            string arrows = _game.Arms.Table.OfItem("hunting-bow").Ammo;
            _game.Pack.Add(arrows, 60); // (an arrow on the string)
            GD.Print($"(held view: {_game.Pack[arrows]} {arrows} in the pack)");
            Survivor me = _game.Survivor;
            Vector3 foot = v.Body.InParentPoint(new System.Numerics.Vector3(0f, -0.4f, -0.4f) * cell).ToGodot(), into = v.Body.InParentPoint(new System.Numerics.Vector3(0f, -0.4f, 1f) * cell).ToGodot() - foot;
            void Told(string what)
            {
                Sleeper l = _game.Local;
                string near = string.Join(' ', Enumerable.Range(0, Wildlife.Beside.Ways).Select(k => $"{Wildlife.Beside.Degrees[k]:F0}:{l.Beside[k].Z:F2}"));
                Vector3 way = CharacterModel.HeldOf(_game.Figure) is { } h && _game.SeenMuzzle(l) is Vector3 tip ? (tip - me.WorldOn(1.4f)) : default;
                GD.Print($"(held view: {what}: room ahead {l.Room:F2} m, roof {l.Roof:F2} over the feet, beside {near}; its muzzle {way.Dot(into.Normalized()):F2} on toward the wall, {way.Y:F2} over 1.4 m)");
            }
            foreach (string item in parts.Contains("looks") ? new[] { "tack-pistol", "hunting-bow" } : []) // (the ladder whole: the pistol up, and the bow drawn, looking out to the side, back over the shoulder, and at the rungs)
            {
                if (_game.Pack[item] == 0) _game.Pack.Add(item, 1);
                foreach (int x in CoreScanStage.Hold(Play, item, _ => { })) yield return x;
                for (int i = 0; i < 600 && item == "hunting-bow" && !(_game.Local.Guns.InHand is { Loaded: > 0, Reloading: false }); i++) { Live(); _game.Controls.PrimaryPressed = i == 0; yield return 0; } // (a pull nocks one; it stays on the string while the button is only held)
                me.PlaceOutside((foot + Vector3.Up * 0.05f).ToNumerics());
                for (int i = 0; i < 90; i++)
                {
                    Live();
                    _drive.Face(me.WorldEye() + into * 4f);
                    _game.Controls.Hold(Key.W, me.WorldFeet.Y < foot.Y + 1.2f);
                    yield return 0;
                }
                _game.Controls.ReleaseAll();
                Vector3 on = into.Normalized(), out_ = on.Cross(Vector3.Up);
                foreach (var (name, look) in new[] { ("right", out_), ("left", -out_), ("rear", -on), ("half", (out_ - on).Normalized()) })
                {
                    foreach (var (view, from) in new[] { ("a", (out_ - on * 0.8f).Normalized()), ("b", (-out_ - on * 0.8f).Normalized()) })
                    {
                        for (int i = 0; i < 40; i++)
                        {
                            Live();
                            _drive.Face(me.WorldEye() + look * 4f);
                            Vector3 mid = me.WorldFeet + Vector3.Up * 0.95f;
                            _game.FixedCamera = new Transform3D(Basis.LookingAt(-from, Vector3.Up), mid + from * 2.6f + Vector3.Up * 0.1f);
                            _game.Controls.Primary = true;
                            yield return 0;
                        }
                        Save($"looks-{item}-{name}-{view}");
                        if (item == "hunting-bow") GD.Print($"(held view: bow {name}-{view}: {_game.Pack[arrows]} {arrows} in the pack, {_game.Local.Guns.InHand?.Loaded} on the string, {(_game.Local.Guns.InHand is { Reloading: true } ? "nocking" : "not nocking")}, {_game.Local.Holds}, {(CharacterModel.RigOf(_game.Figure).Drawn ? "drawn" : "not drawn")})");
                    }
                    Told($"on the whole ladder, {item}, looking {name}, {me.Legs.Climb}");
                }
                _game.Controls.Primary = false;
                foreach (int x in _drive.Wait(20)) yield return x;
            }
            foreach (string item in few.Append("tack-pistol"))
            {
                if (_game.Pack[item] == 0) _game.Pack.Add(item, 1);
                foreach (int x in CoreScanStage.Hold(Play, item, _ => { })) yield return x;
                me.PlaceOutside((foot + Vector3.Up * 0.05f).ToNumerics());
                for (int i = 0; i < 90; i++)
                {
                    Live();
                    _drive.Face(me.WorldEye() + into * 4f);
                    _game.Controls.Hold(Key.W, me.WorldFeet.Y < foot.Y + 1.2f);
                    yield return 0;
                }
                _game.Controls.ReleaseAll();
                foreach (bool up in new[] { false, true })
                {
                    foreach (var (name, from) in new[] { ("side", new Vector3(1f, 0.05f, 0.1f)), ("back", new Vector3(0.45f, 0.15f, 1f)) })
                    {
                        for (int i = 0; i < 25; i++) { Live(); Look(_game.Local, false, from); if (up) _game.Controls.Primary = true; yield return 0; }
                        Save($"ladder-{item}-{(up ? "fires" : "climbs")}-{name}");
                    }
                    if (up) Told($"on the ladder, {item} up, facing the wall");
                    _game.Controls.Primary = false;
                }
                GD.Print($"(held view: on the ladder with {item}: climbing {me.Legs.Climb}, {me.WorldFeet.Y - foot.Y:F2} m up)");
                foreach (int x in _drive.Wait(20)) yield return x;
            }
        }
        if (parts.Contains("flame")) // (another sleeper's, at their record; then a raider's, by the game's own fight)
        {
            b.Suit.Sim.Player.Gear.HelmetOn = false; // (the same whatever parts ran before)
            const string Thrower = "pressure-thrower";
            WeaponDef thrower = _game.Arms.Table.OfItem(Thrower);
            foreach (bool low in new[] { false, true })
            {
                Stand(at, 0f);
                foreach (int x in Holding(Thrower, low, true, false, 50)) yield return x;
                Look(b, low, new Vector3(1f, 0.05f, 0f));
                _game.FixedCamera = _game.FixedCamera.Value.Translated(new Vector3(1.1f, 0.1f, -1.2f));
                int t = 0;
                foreach (int x in Holding(Thrower, low, true, false, 40))
                {
                    if (t++ % 5 == 0) _game.Arms.Fire(b, thrower, 1);
                    yield return x;
                    if (t is 30 or 38) Save($"flame-sleeper-{(low ? "crouch" : "stand")}-{t}");
                }
            }
            b.Holds = default;
            WildlifePatch patch = _game.Zone.Wildlife;
            patch.Frozen = false;
            Species kind = patch.Life.People.Person(Hash.Of(patch.Life.World.Seed, 911), PersonRole.Raider, Occupancy.Raider);
            kind.Figure.Prop = Thrower;
            Vector3 foe = Play.FlatSpot(at, 45f, span: 10f), prey = _game.Zone.Grounds.NaturalAt(foe.X, foe.Z + 3.6f); // (on the bare ice: the pad is no ground of theirs)
            Stand(prey, 0f);
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(foe.X - 9f, foe.Z + 9f) + Vector3.Up * 0.1f).ToNumerics());
            List<Creature> band = PutBand(patch.Sim, kind, patch.PatchLocal(foe), 1);
            foreach (Creature more in band.Skip(1)) more.Removed = true;
            Creature raider = band[0];
            raider.Herd.Party.Temper.Stance = Stance.Hostile;
            raider.Herd.Home = raider.Herd.Goal = raider.Position;
            raider.Herd.GoalTimer = 1e9f;
            b.Body.WantCrouch = false;
            int fired = 0;
            void Fired(object by, Vector3 muzzle) { if (by == raider) fired++; }
            _game.Arms.OtherFired += Fired;
            for (int i = 0, saved = 0, since = 99, was = 0; i < 60 * 40 && saved < 12; i++)
            {
                Live();
                raider.Health = MathF.Max(raider.Health, 50f);
                Vector3 chest = patch.WorldOf(raider) + Vector3.Up * 1.1f, line = (b.Body.WorldFeet + Vector3.Up * 1.1f - chest) with { Y = 0f }, off = line.Normalized().Cross(Vector3.Up).Normalized(), mid = chest + line.Normalized() * 1.3f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(-off, Vector3.Up), mid + off * 3.2f + Vector3.Up * 0.1f);
                yield return 0;
                since = fired > was ? 0 : since + 1;
                was = fired;
                if (since is 3 or 6 or 9 or 12) Save($"flame-raider-{++saved}");
            }
            _game.Arms.OtherFired -= Fired;
            GD.Print($"(held view: the raider fired {fired} times, {raider.State})");
        }
        if (parts.Contains("states")) // STAGING: a figure posed by hand floating and swimming, as Game.PoseFigure lays a swimmer; then another sleeper killed, a rifle in hand
        {
            Node3D doll = CharacterModel.Build();
            _game.AddChild(doll);
            foreach (bool swims in new[] { false, true })
                foreach (string item in new[] { "line-rifle", "hunting-bow" })
                    foreach (bool up in new[] { false, true })
                    {
                        Transform3D place = new(Basis.Identity, at + new Vector3(-3f, 1.2f, 0f));
                        if (swims) place *= new Transform3D(Basis.Identity, Vector3.Up * 1.1f) * new Transform3D(new Basis(Vector3.Right, -1.2f), Vector3.Zero) * new Transform3D(Basis.Identity, Vector3.Down * 1.1f);
                        doll.GlobalTransform = place;
                        Vector3 aim = at + new Vector3(-3f, 2.8f, -20f), mid = at + new Vector3(-3f, 2.2f, 0f);
                        for (int i = 0; i < 60; i++)
                        {
                            CharacterModel.Drive(doll, new SleeperMotion { Swimming = swims, Floating = !swims, Holds = new HeldSight(item, up, At: aim), HeldAt = place.AffineInverse() * aim, Weapon = _game.Arms.Table.OfItem(item) }, null, 99f, 1f / 60f); // (not on main)
                            _game.FixedCamera = new Transform3D(Basis.LookingAt(Vector3.Left, Vector3.Up), mid + Vector3.Right * 2.6f);
                            yield return 0;
                        }
                        Save($"state-{(swims ? "swim" : "float")}-{item}-{(up ? "up" : "low")}");
                    }
            doll.QueueFree();
            Stand(at, 0f);
            foreach (int x in Holding("line-rifle", false, true, false, 40)) yield return x;
            b.Suit.Vitals.Health = 0;
            for (int i = 0; i < 180; i++) { _game.Suit.Vitals.Health = max; yield return 0; }
            _game.FixedCamera = new Transform3D(Basis.LookingAt(new Vector3(-1f, -1.1f, 0f).Normalized(), Vector3.Up), at + new Vector3(2f, 2.3f, 0f));
            yield return 0;
            yield return 0;
            GD.Print($"(held view: dead {b.Suit.Dead})");
            Save("state-corpse");
        }
        _game.FixedCamera = null;
    }
}
