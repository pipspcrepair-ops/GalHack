using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// --view=holdfire: how a turret holding its fire shows it. Every kind of turret on one deck, ready (1-ready.png) and holding (2-holding.png),
/// from a sleeper's eye; then a minigun turret with a Husk ahead of it and a rover of ours parked beside its line, from outside
/// (3-held-outside.png) and from the chair with the structure's bar (4-held-chair.png), and the same two with the rover gone and the turret
/// firing (5-, 6-). And four minigun turrets side by side, one firing, one holding, one without power and one switched off, from 15 m by day
/// (7-states-day.png) and at night (8-states-night.png). --dir=DIR is the folder, --time=T the time of day.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> HoldFireView()
    {
        double day = _args.ContainsKey("time") ? Num("time", 0.4) : HighSun(_game);
        Harness.TimeOfDay(_game.Zone, day);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        string dir = _args.GetValueOrDefault("dir", "holdfire");
        Directory.CreateDirectory(dir);
        SurfaceZone zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 60f, span: 34f);
        Playthrough.Clearing(zone, site, 80f);
        float heading = BarTest.Sighted(_game, site, 50f).Heading;
        Vector3 ahead = BarTest.Ahead(heading), side = ahead.Cross(Vector3.Up).Normalized();
        Vector3 Ground(Vector3 at) => at with { Y = zone.Grounds.Natural(at.X, at.Z) };
        IEnumerable<int> From(string name, Vector3 eye, Vector3 at)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(8)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, name))) yield return x;
            _game.FixedCamera = null;
        }

        // Every kind, side by side on one deck.
        string[] kinds = { "turret-pd", "turret-minigun", "turret-flak", "turret-rocket", "turret-salvage", "turret-plasma", "turret-artillery" };
        var all = new Structure(cat) { Name = "Turrets", Mode = GalHack.Structures.CoreMode.Base };
        int wide = kinds.Sum(k => cat.Type(k).Size.X + 1) + 1, at = 1;
        for (int x = 0; x < wide; x++) for (int z = -1; z < 6; z++) all.Set(new Int3(x, 0, z), Building.Make(all, cat.Type("iron-plated")));
        foreach (string k in kinds)
        {
            all.Set(new Int3(at, 1, 0), Building.Make(all, cat.Type(k)));
            at += cat.Type(k).Size.X + 1;
        }
        all.SetCore(new Int3(0, 1, 5), Building.Make(all, cat.CoreType), Claim.Sleepers);
        all.DirtyChunks.Clear();
        _game.Survivor.PlaceOutside((Ground(site - ahead * 20f) + Vector3.Up * 0.3f).ToNumerics());
        Vessel row = Vessel.SpawnBase(zone, all, (Ground(site) + Vector3.Up * 0.2f).ToNumerics(), heading);
        foreach (int x in _drive.UntilSettled()) yield return x;
        float cell = cat.Grid.CellSize;
        Vector3 middle = row.ToWorld(new N.Vector3(wide / 2f, 1.6f, 1f) * cell);
        Vector3 stand = row.ToWorld(new N.Vector3(wide + 4f, 2.2f, 9f) * cell); // (a sleeper's eye above the deck, off its corner: the heads' flanks show)
        foreach (var (name, holds) in new[] { ("1-ready.png", false), ("2-holding.png", true) })
        {
            row.View.Holds = _ => holds;
            foreach (int x in From(name, stand, middle)) yield return x;
        }
        zone.Remove(row);
        foreach (int x in _drive.Wait(10)) yield return x;

        // Its four states side by side, from 15 m off: each on a deck of its own, their flanks to the camera.
        string[] states = { "firing", "holding", "without power", "switched off" };
        var decks = new List<Vessel>();
        for (int i = 0; i < states.Length; i++)
        {
            Vessel d = Vessel.SpawnBase(zone, TestRows.Ours(TurretTest.Deck(cat, "turret-minigun")), (Ground(site - ahead * (i * 7.6f - 11.4f)) + Vector3.Up * 0.5f).ToNumerics(), heading);
            d.Storage.Add("biofuel", 20);
            d.Storage.Add(zone.Data.Mounts.OfItem("turret-minigun").Ammo, 60);
            d.Power.ChargeMJ = d.Power.CapacityMJ;
            decks.Add(d);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        decks[1].View.Holds = _ => true; // STAGING: the sign as the rule sets it (the rule's own are pictures 3 to 6)
        decks[2].PowerOn = false;
        Block off = decks[3].Structure.Get(TurretTest.Gun);
        off.Flags |= BlockFlags.Off;
        decks[3].Structure.Set(TurretTest.Gun, off);
        decks[3].ApplyEdits();
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Visor.Visible = false;
        Vector3 line = Ground(site) + Vector3.Up * 3.6f, off15 = Ground(site + side * 15f) + Vector3.Up * 1.7f;
        foreach (var (name, hour) in new[] { ("7-states-day.png", day), ("8-states-night.png", 0.0) })
        {
            Harness.TimeOfDay(zone, hour);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(line - off15, Vector3.Up), off15);
            bool lit = false;
            for (int i = 0; i < 90; i++) // (its shots are drawn for a tick or two: the picture is taken on one)
            {
                decks[0].Bar.Shoot(TurretTest.Gun, null, _game.Arms, 1f / 60f, true, true);
                yield return 0;
                if (i > 60 && decks[0].Bar.Firing(TurretTest.Gun)) { lit = true; break; }
            }
            GD.Print($"  (hold fire, {name}: {string.Join(", ", states.Select((what, i) => $"{what}: powered {decks[i].Powered}, off {decks[i].Structure.Get(TurretTest.Gun).Off}"))}; firing {lit})");
            foreach (int x in Shot(Path.Combine(dir, name))) yield return x;
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
        foreach (Vessel d in decks) zone.Remove(d);
        Harness.TimeOfDay(zone, day);
        foreach (int x in _drive.Wait(10)) yield return x;

        // The rule at work: one of our rovers beside its line, a Husk past it.
        _game.ClockScale = 1; // (turrets work by the galaxy's clock)
        Vessel v = Vessel.SpawnBase(zone, TestRows.Ours(TurretTest.Deck(cat, "turret-minigun", chair: true)), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading + MathF.PI); // (its chair behind the gun: a turret won't fire over its own)
        v.Storage.Add("biofuel", 20);
        v.Storage.Add(zone.Data.Mounts.OfItem("turret-minigun").Ammo, 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Vessel rover = Vessel.Spawn(zone, TestRows.Ours(zone.Data.Blueprint("rover.gbp")), (Ground(site + ahead * 24f + side * 2.6f) + Vector3.Up * 3f).ToNumerics(), heading, true);
        // (its near side just inside the cone, the line itself clear past it)
        var (low, high) = rover.Structure.Bounds();
        Vector3 mid = rover.ToWorld((low.ToVector3() + high.ToVector3()) * 0.5f * cell), beside = Ground(site) + ahead * 24f + side * ((high.X - low.X + 1) * 0.5f * cell + 0.3f);
        rover.Body.InParentPosition += new N.Vector3(beside.X - mid.X, 0f, beside.Z - mid.Z);
        rover.Settle();
        zone.Wildlife.Frozen = true; // (it stands where it is put)
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 mark = Ground(site + ahead * 50f);
        string Sees(Vessel of, Creature who)
        {
            Vector3 eye = of.ToWorld(of.Structure.PointOf(TurretTest.Gun, of.Structure.Get(TurretTest.Gun), N.Vector3.Zero) * cell);
            if (!_game.Arms.Where(who, out N.Vector3 there)) return "to nobody";
            return _game.Arms.Sweep(eye.ToNumerics(), there + (there - eye.ToNumerics()) * 0.02f, of.Bar.MountOf(TurretTest.Gun), 0, 0f, out var hit) ? $"meets {(ReferenceEquals(hit.Thing, who) ? "the Husk" : $"{hit.Kind} {hit.Thing}")} at {hit.Distance:F1} m of {(there.ToGodot() - eye).Length():F1}" : "meets nothing";
        }
        for (int round = 0; round < 2; round++)
        {
            bool held = round == 0;
            if (!held) { zone.Remove(rover); foreach (int x in _drive.Wait(10)) yield return x; }
            Creature husk = zone.Wildlife.Sim.Spawn(Husks.Turn(CharacterModel.Corpse(true), 7, DataFiles.LoadWildlife().Husks), zone.Wildlife.PatchLocal(mark));
            v.TakeChair(TurretTest.Chair);
            _game.ThirdPerson = false;
            _game.Survivor.Sit(v);
            foreach (int x in _drive.LookAt(mark + Vector3.Up)) yield return x;
            int t = 0;
            for (; t < 60 * 8 && !(held ? v.Turrets.Holding(TurretTest.Gun) : v.Bar.Firing(TurretTest.Gun)); t++) yield return 0;
            GD.Print($"  (hold fire: {(held ? "held" : "firing")} after {t / 60f:F1} s, holding {v.Turrets.Holding(TurretTest.Gun)}, the Husk {(husk.Dead ? "down" : "up")}, {_game.Survivor.WorldFeet.DistanceTo(mark):F0} m off, powered {v.Powered}, a clear line for {v.Turrets.Ready} ticks, after {(v.Turrets.TargetOf(TurretTest.Gun) == null ? "nothing" : "something")}, a gunner's {v.Bar.Holds(v.Structure.TypeOf(v.Structure.Get(TurretTest.Gun)))}, its line {Sees(v, husk)})");
            foreach (int x in Shot(Path.Combine(dir, held ? "4-held-chair.png" : "6-firing-chair.png"))) yield return x;
            Vector3 gun = v.ToWorld(v.Structure.PointOf(TurretTest.Gun, v.Structure.Get(TurretTest.Gun), N.Vector3.Zero) * cell);
            foreach (int x in From(held ? "3-held-outside.png" : "5-firing-outside.png", gun - ahead * 5f - side * 4.5f + Vector3.Up * 2.2f, gun + ahead * 9f + Vector3.Up * 0.4f)) yield return x;
            if (!husk.Dead) zone.Wildlife.SimOf(husk, out _)?.Kill(husk, null);
            foreach (int x in _drive.Wait(90)) yield return x;
        }
    }
}
