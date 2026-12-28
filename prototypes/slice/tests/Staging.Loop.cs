using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// The loop's screenshot views: the Tab menu on each tab, a body's loot, a bolt in flight, a shot
/// inside the pod, the head torch at night, a base and a vessel built by hand. Staged quickly:
/// things are handed over (marked STAGING) and Creative is used where it only saves time; every
/// placement and every menu click still goes through the game's own controls.
/// </summary>
public sealed partial class Staging
{
    Playthrough _play;
    Playthrough Play => _play ??= new Playthrough(_game);

    /// <summary>STAGING: things in the bag to show (the screenshots show menus and building, not gathering).</summary>
    void Hand(params (string id, int n)[] items)
    {
        foreach (var (id, n) in items) _game.Pack.Add(id, n);
    }

    /// <summary>The Tab menu on one tab (--tab=you|tech|stats|core|map; --hand=ID+ID: the bag alone), by the pod with a survival constructor set down and working.</summary>
    IEnumerable<int> Menu()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.33));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        if (_args.TryGetValue("hand", out string held)) // --hand=ID+ID: the bag open on these alone
        {
            Hand(held.Split('+').Select(i => (i, 3)).ToArray());
            foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
            foreach (int x in _drive.Wait(60)) yield return x;
            yield break;
        }
        Hand(("iron-ore", 160), ("copper-ore", 80), ("carbon-ore", 70), ("silicon-ore", 30), ("biomass", 44), ("stone", 22), ("ice", 12), ("meat", 6), ("hide", 2));
        _game.Progress.Earn(420, "staging", false);
        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Play.Order("fab", "survival-constructor", 1)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        _game.CraftTimeScale = 200;
        foreach (int x in Play.WaitFor(() => _game.Pack["survival-constructor"] > 0, 20)) yield return x;
        _game.CraftTimeScale = 1;
        foreach (int x in Play.ToToolbar("survival-constructor", 2)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        // Out from the hatch, then set it down a few metres on.
        Vector3 away = _game.Bunker.Ahead(5f);
        foreach (int x in _drive.WalkTo(away, 1f, 20f)) yield return x;
        Vector3 spot = _game.Zone.Grounds.NaturalAt(_game.Bunker.Ahead(9f, 2f).X, _game.Bunker.Ahead(9f, 2f).Z);
        foreach (int x in Play.PlaceOnGround(2, spot)) yield return x;
        if (_game.Zone.Devices.FirstOrDefault() is Device fab)
        {
            fab.Storage.AddAll(new Bill().Add("iron-ore", 60).Add("carbon-ore", 40).Add("copper-ore", 30));
            fab.Constructor.Order("core", 1);
            fab.Tick(3); // under way
        }
        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Play.Order("fab", "trail-ration", 5)) yield return x;
        foreach (int x in _drive.DragWidget($"bag:{Play.BagSlotOf("biomass")}", "bar:4")) yield return x;
        var target = Enum.Parse<MenuTab>(_args.TryGetValue("tab", out string t) ? t : "you", true);
        if (target != MenuTab.You) foreach (int x in Play.OpenMenu(target)) yield return x;
        if (target == MenuTab.Tech) foreach (int x in _drive.ClickWidget($"tech:tab:{(_args.TryGetValue("techtab", out string tt) ? tt : "structures")}")) yield return x;
        // --scroll=end: the tech tree scrolled to its far corner (a screenshot of the long tabs' far end).
        if (target == MenuTab.Tech && _args.TryGetValue("scroll", out string sc) && sc == "end") _game.Menu.Root.Tech.ColOff = _game.Menu.Root.Tech.RowOff = 999;
        if (target == MenuTab.Tech && _args.TryGetValue("coloff", out string co) && int.TryParse(co, out int cols)) _game.Menu.Root.Tech.ColOff = cols;
        if (target == MenuTab.Tech && _args.TryGetValue("rowoff", out string ro) && int.TryParse(ro, out int rows)) _game.Menu.Root.Tech.RowOff = rows;
        foreach (int x in _drive.Wait(target == MenuTab.Tech ? 120 : 30)) yield return x; // the tech tiles' icons render a few a frame
    }

    /// <summary>A creature brought down with the tool and its body opened beside the bag.</summary>
    IEnumerable<int> Loot()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.34));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        var w = _game.Zone.Wildlife;
        Vector3 feet = _game.Survivor.WorldFeet;
        // An upright creature (a walker or a hopper), shot from closer whenever a shot doesn't land.
        var prey = w.Sim.Creatures.Where(c => !c.Dead && !c.Removed && !c.Species.Flies && c.Species.Plan is Wildlife.BodyPlan.Walker or Wildlife.BodyPlan.Hopper)
            .OrderBy(c => w.FromPatch(c.Position).DistanceTo(feet)).First();
        float close = 20f;
        for (int i = 0; i < 40 && !prey.Dead; i++)
        {
            if (w.FromPatch(prey.Position).DistanceTo(_game.Survivor.WorldFeet) > close)
            {
                foreach (int x in _drive.WalkTo(w.FromPatch(prey.Position), close * 0.6f, 30f)) yield return x;
                continue;
            }
            float before = prey.Health;
            foreach (int x in Play.ShootAt(() => w.FromPatch(prey.Rig.BoundsCenter))) yield return x;
            if (prey.Health >= before) close = MathF.Max(6f, close * 0.6f);
        }
        Lootable body = _game.Zone.Loot.All.FirstOrDefault(l => l.Creature == prey);
        if (body == null)
        {
            // STAGING: the hunt didn't land (the creature out of reach): a body set down in front
            // of the sleeper with what that creature drops, to show the loot view.
            Vector3 at = _game.Zone.Grounds.NaturalAt(_game.Survivor.WorldFeet.X, _game.Survivor.WorldFeet.Z) + _game.Survivor.WorldLook() * 2.5f;
            at = _game.Zone.Grounds.NaturalAt(at.X, at.Z);
            int[] size = _game.Zone.Data.Rules.Containers.Corpse;
            body = _game.Zone.Loot.Create(LootKind.Corpse, $"{prey.Species.CommonName} body", at, size[0], size[1], Claim.None, new GalHack.Items.Bill().Add("meat", 8).Add("hide", 2));
            GD.Print("STAGING: the hunt didn't land; a body set down to show the loot view");
        }
        foreach (int x in _drive.WalkTo(body.Position, 1.6f, 30f)) yield return x;
        foreach (int x in _drive.LookAt(body.Position + Vector3.Up * 0.3f, 6)) yield return x;
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(40)) yield return x;
    }

    /// <summary>A shot in flight from the tool's muzzle, beside the sparks and scorches of the two before it.</summary>
    IEnumerable<int> Bolt()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.3));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clouds);
        Vector3 feet = _game.Survivor.WorldFeet;
        Vector3 rock = _game.Zone.Grounds.NaturalAt(feet.X + 14f, feet.Z - 8f);
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in Play.ShootAt(() => rock)) yield return x;
        foreach (int x in Play.ShootAt(() => rock + new Vector3(1.2f, 0f, 0.6f))) yield return x;
        foreach (int x in _drive.LookAt(rock + new Vector3(-1f, 0.2f, 0f), 4)) yield return x;
        _game.Controls.Primary = true;
        yield return 0;
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait((int)Num("frames", 2))) yield return x;
    }

    /// <summary>Inside the bunker, a shot at its wall: the bolt, and the scorch on the wall.</summary>
    IEnumerable<int> BunkerShot()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.3));
        foreach (int x in _drive.WalkTo(_game.Bunker.At(new Vector3(-1.5f, 0.25f, -0.5f)), 0.4f, 15f)) yield return x;
        Vector3 wall = _game.Bunker.At(new Vector3(2f, 1.3f, -2.5f)); // its front wall, to starboard of the way out
        foreach (int x in Play.ShootAt(() => wall)) yield return x;
        foreach (int x in Play.ShootAt(() => wall + new Vector3(0f, 0.25f, 0f))) yield return x;
        foreach (int x in _drive.LookAt(wall + new Vector3(0, 0.1f, 0), 4)) yield return x;
        _game.Controls.Primary = true;
        yield return 0;
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait(1)) yield return x;
    }

    /// <summary>Night, the head torch on, out by the bunker's stairs.</summary>
    IEnumerable<int> Torch()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.02));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Vector3 out1 = _game.Bunker.Ahead(6f, 3f);
        foreach (int x in _drive.WalkTo(out1, 1f, 30f)) yield return x;
        foreach (int x in _drive.Tap(Key.L)) yield return x;
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.LookAt(_game.Bunker.StairTop + Vector3.Up * 0.8f, 30)) yield return x;
    }

    /// <summary>Walks to the side of a block's face and places against it.</summary>
    IEnumerable<int> PlaceFrom(Vessel v, int slot, Int3 on, Dir face, float back)
    {
        Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, on));
        Vector3 centre = v.Body.InParentPosition.ToGodot();
        Vector3 dir = face is Dir.NegY or Dir.PosY ? v.ToWorld(new N.Vector3(on.X, 0, on.Z)) - centre : v.ToWorld(new N.Vector3(face.Vec().X, 0, face.Vec().Z)) - centre;
        dir.Y = 0;
        Vector3 stand = at + (dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Back) * back;
        // STAGING: straight there, on the ground beside the face.
        _game.Survivor.PlaceOutside(_game.Zone.Grounds.NaturalAt(stand.X, stand.Z).ToNumerics() + N.Vector3.UnitY * 0.1f);
        foreach (int x in _drive.Wait(25)) yield return x;
        foreach (int x in Play.PlaceBlock(slot, v, on, face)) yield return x;
    }

    /// <summary>A base built by hand: its core, a container, a generator, a small constructor, steel and glass, the survival constructor beside it. With survival, from carried block stacks.</summary>
    IEnumerable<int> BaseView(bool survival = false)
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.36));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        if (!survival) _game.Mode = GameMode.Creative; // STAGING: free blocks, everything unlocked
        else Hand((Play.BlockItem("container"), 3), (Play.BlockItem("generator"), 2), (Play.BlockItem("smallfab"), 2), (Play.BlockItem("steel"), 40), (Play.BlockItem("glass"), 12));
        Hand(("core", 1), ("survival-constructor", 1));
        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (int x in Play.ToToolbar("survival-constructor", 2)) yield return x;
        foreach (var (b, s) in new[] { ("container", 4), ("generator", 5), ("smallfab", 6), ("steel", 7), ("glass", 8) })
            foreach (int x in Play.BlockToToolbar(b, s)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vector3 site = Play.FlatSpot(_game.Start, 24f, 1.0f, 0.6f);
        foreach (int x in Play.StandOff(site, _game.Start, 7f)) yield return x;
        foreach (int x in Play.PlaceOnGround(3, site)) yield return x;
        Vessel b0 = _game.Zone.Vessels.FirstOrDefault(v => v.IsBase && v != _game.Bunker?.Ruin);
        if (b0 == null) yield break;
        var steps = new (int slot, Int3 on, Dir face)[]
        {
            (7, Int3.Zero, Dir.NegX), (7, Int3.Zero, Dir.PosX), (7, new Int3(-1, 0, 0), Dir.NegX), (4, new Int3(1, 0, 0), Dir.PosX),
            (5, Int3.Zero, Dir.PosZ), (6, new Int3(-1, 0, 0), Dir.PosZ), (8, new Int3(1, 0, 0), Dir.PosZ), (8, new Int3(-2, 0, 0), Dir.PosZ),
        };
        foreach (var (slot, on, face) in steps)
            foreach (int x in PlaceFrom(b0, slot, on, face, 5f)) yield return x;
        Vector3 core = b0.Body.InParentPosition.ToGodot();
        Vector3 fabAt = b0.ToWorld(new N.Vector3(0f, -1f, -6f));
        foreach (int x in _drive.WalkTo(b0.ToWorld(new N.Vector3(0f, -1f, -9f)), 1f, 20f)) yield return x;
        foreach (int x in Play.PlaceOnGround(2, _game.Zone.Grounds.NaturalAt(fabAt.X, fabAt.Z))) yield return x;
        foreach (int x in _drive.UntilSettled()) yield return x;
        // From the first side with a clear view of it (no tree or hill in the way).
        Vector3 eye = core;
        float first = (float)Num("heading", 210);
        for (int k = 0; k < 12; k++)
        {
            float heading = (first + k * 30f) * Mathf.Pi / 180f;
            eye = core + new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * 15f;
            eye.Y = _game.Zone.Grounds.Natural(eye.X, eye.Z) + 5f;
            var ray = PhysicsRayQueryParameters3D.Create(eye, core, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Props);
            var hit = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(ray);
            bool ground = hit.Count > 0 && ((Vector3)hit["position"]).DistanceTo(core) >= 6f;
            // Canopies have no colliders: no plant near the line of sight either.
            bool leaves = false;
            for (float t = 0f; t < 0.75f && !leaves; t += 0.1f)
                leaves = _game.Zone.Streamer.FloraNear(eye.Lerp(core, t), 3.5f).Any();
            if (!ground && !leaves) break;
        }
        _game.FixedCamera = new Transform3D(Basis.LookingAt(core - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(20)) yield return x;
    }

    /// <summary>A small vessel built by hand on its core, lifting off.</summary>
    IEnumerable<int> VesselTakeoff()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.37));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Mode = GameMode.Creative; // STAGING: free blocks, everything unlocked
        Hand(("core", 1));
        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (var (b, s) in Playthrough.VesselSlots) foreach (int x in Play.BlockToToolbar(b, s)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vector3 pad = Play.FlatSpot(_game.Start, 20f, 2.0f, 0.3f);
        foreach (int x in Play.StandOff(pad, _game.Start, 5f)) yield return x;
        foreach (int x in Play.PlaceOnGround(3, pad)) yield return x;
        Vessel v = _game.Zone.Vessels.FirstOrDefault(x => !x.IsBase && x.IsPlayers && x != _game.Bunker?.Ruin);
        if (v == null) yield break;
        v.SwitchMode(CoreMode.Flight);
        foreach (int x in Play.BuildVessel(v, Playthrough.VesselSlots, _ => { })) yield return x;
        Vector3 ground = v.Body.InParentPosition.ToGodot();
        foreach (int x in _drive.Board(v)) yield return x;
        _game.Visor.Visible = false;
        _game.Controls.Hold(Key.Space);
        // A moment after lift-off (it climbs at about 10 g): a few metres up, seen from close by.
        foreach (int x in _drive.Wait((int)Num("ticks", 24))) yield return x;
        _game.Controls.Hold(Key.Space, false);
        Vector3 now = v.Body.InParentPosition.ToGodot();
        float heading = (float)Num("heading", 140) * Mathf.Pi / 180f;
        Vector3 eye = ground + new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * 11f;
        eye.Y = _game.Zone.Grounds.Natural(eye.X, eye.Z) + 1.7f;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(now - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(4)) yield return x;
    }
}
