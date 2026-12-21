using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A shot passes through the dead and meets the first living thing on its line, wherever it stands (T4.1): a small Husk set down in
/// the middle of the world's biggest walker's carcass is hit by a hand gun, by a structure's fixed gun and by a turret by itself,
/// each firing at it through the carcass from where the carcass comes first on the line.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/CarcassShotTest.tscn
/// </summary>
public partial class CarcassShotTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    WildlifePatch W => _game.Zone.Wildlife;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        foreach (Creature c in W.Sim.Creatures.ToList()) W.Sim.Remove(c); // STAGING: only what is set down here is near
        SurfaceZone zone = _game.Zone;
        Vector3 Ground(Vector3 at) => at with { Y = zone.Grounds.Natural(at.X, at.Z) };

        // The rig: a landed skiff with two gatlings ahead and a turret on its front corner, a target wall 24 m on catching what misses.
        Vector3 site = Play.FlatSpot(_game.Start, 40f, span: 34f);
        Vessel v = BarTest.Rig(_game, site, 24f, out Vessel wall);
        v.Storage.Add("belt-12mm", 40);
        v.SwitchBlocks(t => t.Function == "turret", false);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Vector3 ahead = (v.ToWorld(N.Vector3.Zero) - v.ToWorld(new N.Vector3(0f, 0f, 1f))).Normalized();
        Vector3 side = ahead.Cross(Vector3.Up).Normalized();
        _game.Survivor.PlaceOutside(Ground(site + side * 14f + ahead * 12f).ToNumerics() + N.Vector3.UnitY * 0.2f);
        // STAGING: the wildlife's patches laid round where the sleeper now stands before anything is set down (a living creature
        // is carried into a new patch as a new one of its ID; a body isn't carried), and the sleeper stays there.
        int baked = -1, still = 0;
        for (int t = 0; t < 60 * 30 && still < 180; t++)
        {
            still = W.Baked == baked ? still + 1 : 0;
            baked = W.Baked;
            yield return 0;
        }

        // The carcass: the biggest walker, down 12 m ahead of the guns.
        PlanetFauna fauna = CreatureShotTest.FaunaOf(_game);
        Species big = CreatureShotTest.Biggest(fauna);
        Species small = fauna.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && !s.Husk && s.Husked != null).OrderBy(s => s.Body.Size).First().Husked;
        Creature carcass = W.Sim.Spawn(big, W.PatchLocal(Ground(site + ahead * 12f)));
        foreach (int x in _drive.Wait(10)) yield return x;
        W.Sim.Kill(carcass, null);
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 middle = Carcass.At(zone, carcass);
        GD.Print($"  (set-up: a {big.CommonName} ({big.Body.Size:F1} m) down {middle.DistanceTo(Ground(site + ahead * 12f)):F1} m from 12 m ahead of the rig; a husked {small.CommonName} ({small.Body.Size:F1} m) set down in its middle for each gun in turn)");

        Creature live = null;
        int hits = 0;
        void Dealt(HitKind kind, object thing, float amount)
        {
            if (kind == HitKind.Creature && thing is Creature c && c.Born == live.Born) hits++;
        }
        _game.Arms.Dealt += Dealt;

        // A fresh one in the carcass's middle; where it can be hit through the carcass from a muzzle: the carcass met first on the line.
        IEnumerable<int> SetDown()
        {
            if (live != null && (zone.Whose(live.Born) as Creature ?? live) is var was) W.SimOf(was, out _)?.Remove(was);
            live = W.Sim.Spawn(small, W.PatchLocal(Ground(middle)));
            hits = 0;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        Vector3 Mark() => Carcass.At(zone, zone.Whose(live.Born) as Creature ?? live);
        string Line(Vector3 from)
        {
            Vector3 to = Mark(), dir = (to - from).Normalized();
            float reach = from.DistanceTo(to) + 2f;
            bool dead = zone.Look(from, dir, reach, Mask.Dead, out LookHit d) && d.Thing == carcass;
            bool living = zone.Look(from, dir, reach, Mask.Living, out LookHit l) && l.Thing is Creature c && c.Born == live.Born;
            return dead && living && d.Distance < l.Distance ? $"the carcass met at {d.Distance:F1} m, the Husk at {l.Distance:F1} m"
                : $"NOT THROUGH THE CARCASS: {(dead ? $"the carcass at {d.Distance:F1} m" : "no carcass")}, {(living ? $"the Husk at {l.Distance:F1} m" : "no Husk")}";
        }

        // A hand gun: the sleeper off to the side, firing at the Husk's middle.
        foreach (int x in SetDown()) yield return x;
        WeaponDef pistol = WeaponTest.Arm(_game, "tack-pistol", 30);
        string hand = Line(_game.Survivor.WorldEye());
        for (int k = 0; k < 6 && hits == 0; k++)
            foreach (int x in WeaponTest.Shoot(_drive, pistol, Mark())) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(hits > 0 && !hand.StartsWith("NOT"), $"a hand gun's shot at a Husk standing in a carcass passes through the dead and hits it ({hits} hits; {hand})");

        // A fixed gun: a gatling on the rig, its bores on the Husk, its trigger held a second.
        foreach (int x in SetDown()) yield return x;
        Int3 gun = BarTest.Guns[0];
        Vector3 muzzle = v.Bar.Muzzles().OrderBy(m => m.DistanceTo(Mark())).First();
        string fixedLine = Line(muzzle);
        int was = _game.Arms.MountedFired;
        for (int t = 0; t < 60 && hits == 0; t++)
        {
            v.Bar.Shoot(gun, null, _game.Arms, (float)GetPhysicsProcessDeltaTime(), held: true, pressed: t == 0, onto: Mark());
            yield return 0;
        }
        v.Bar.Shoot(gun, null, _game.Arms, (float)GetPhysicsProcessDeltaTime(), held: false, pressed: false);
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(hits > 0 && _game.Arms.MountedFired > was && !fixedLine.StartsWith("NOT"),
            $"a fixed gun's round at a Husk standing in a carcass passes through the dead and hits it ({hits} hits of {_game.Arms.MountedFired - was} rounds; {fixedLine})");

        // A turret by itself: switched on, it takes the Husk, firing through the carcass.
        foreach (int x in SetDown()) yield return x;
        Int3 turret = BarTest.Turret;
        Vector3 pivot = v.ToWorld(v.Structure.PointOf(turret, v.Structure.Get(turret), GalHack.Structures.Aiming.Of(v.Structure.LookOf(v.Structure.Get(turret))).Value.Pitch.Pivot) * v.Structure.Grid.CellSize);
        string turretLine = Line(pivot);
        was = _game.Arms.MountedFired;
        v.SwitchBlocks(t => t.Function == "turret", true);
        for (int t = 0; t < 60 * 8 && hits == 0; t++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            yield return 0;
        }
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(hits > 0 && _game.Arms.MountedFired > was && !turretLine.StartsWith("NOT"),
            $"a turret by itself takes a Husk standing in a carcass, its rounds through the dead hitting it ({hits} hits of {_game.Arms.MountedFired - was} rounds; {turretLine})");

        _game.Arms.Dealt -= Dealt;
        _game.QueueFree();
        yield return 0;
    }
}
