using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Structures;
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

        // The rig: a landed skiff with two gatlings ahead and a turret on its front corner, a target wall 32 m on catching what misses.
        // STAGING: the flattest ground that holds the rig, the carcass and the wall, as wide as the world allows (a barren world's
        // craters leave little 44 m round level): then any open dry ground, the rig facing where the ground rises least ahead.
        Vector3 site = default;
        string ground = null;
        foreach (float span in new[] { 44f, 32f, 24f, 16f })
            try { site = Play.FlatSpot(_game.Start, 40f, span: span); ground = $"flat {span:F0} m round"; break; }
            catch (InvalidOperationException) { }
        if (ground == null) { site = Play.OpenSpot(_game.Start, 40f, 24f); ground = "open, as it lies"; }

        Vessel v = BarTest.Rig(_game, site, 32f, out Vessel wall);
        v.Structure.SetCore(new Int3(-3, 1, 3), v.Structure.Get(new Int3(-3, 1, 3)), GalHack.Claims.Claim.Sleepers); // STAGING: the sleeper's own, as a core set by hand is (its turret runs for its owner)
        v.Storage.Add("belt-12mm", 40);
        foreach (Int3 spot in BarTest.Spots) v.Structure.Clear(spot); // STAGING: the spotlights hung under the turret's front would hide low ground from it
        v.SwitchBlocks(t => t.Function == "turret", false);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Vector3 ahead = (v.ToWorld(N.Vector3.Zero) - v.ToWorld(new N.Vector3(0f, 0f, 1f))).Normalized();
        Vector3 side = ahead.Cross(Vector3.Up).Normalized();
        _game.Survivor.PlaceOutside(Ground(site + side * 14f + ahead * 20f).ToNumerics() + N.Vector3.UnitY * 0.2f);
        // STAGING: the wildlife's patches laid round where the sleeper now stands before anything is set down (a living creature
        // is carried into a new patch as a new one of its ID; a body isn't carried), and the sleeper stays there.
        int baked = -1, still = 0;
        for (int t = 0; t < 60 * 30 && still < 180; t++)
        {
            still = W.Baked == baked ? still + 1 : 0;
            baked = W.Baked;
            yield return 0;
        }
        // STAGING: the spot as the game now holds the rig on it, the sleeper beside it. On a wrapping world the spot found may lie a
        // whole planet off the copy the game keeps them in (barren 130135600310822735: 8000 m along its length, once the sleeper
        // stood there); what is set down from here is set by it.
        Vector3 found = site;
        site = zone.NearestCopy(site, v.Body.Position.ToGodot());
        GD.Print($"  (set-up: the rig's ground {ground}{(found.DistanceTo(site) > 1f ? $", found a whole planet off ({found.DistanceTo(site):F0} m) and taken in the rig's copy" : "")})");

        // The carcass: the biggest walker, down 20 m ahead (as far as the turret looks down to low ground) of the guns.
        PlanetFauna fauna = CreatureShotTest.FaunaOf(_game);
        Species big = CreatureShotTest.Biggest(fauna);
        Species small = fauna.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && !s.Husk && s.Husked != null).OrderBy(s => s.Body.Size).First().Husked;
        Creature carcass = W.Sim.Spawn(big, W.PatchLocal(Ground(site + ahead * 20f)));
        foreach (int x in _drive.Wait(10)) yield return x;
        W.Sim.Kill(carcass, null);
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 middle = Carcass.At(zone, carcass);
        GD.Print($"  (set-up: a {big.CommonName} ({big.Body.Size:F1} m) down {middle.DistanceTo(Ground(site + ahead * 20f)):F1} m from 20 m ahead of the rig; a husked {small.CommonName} ({small.Body.Size:F1} m) set down in its middle for each gun in turn)");

        // STAGING: the trees and crowns within 4 m of a gun's line to the carcass are felled, falling away from it (the lines are the
        // test's, not a wood's: a tree in the way takes a shot, as it should).
        Vector3[] guns = v.Bar.Muzzles().Append(_game.Survivor.WorldEye())
            .Append(v.ToWorld(v.Structure.PointOf(BarTest.Turret, v.Structure.Get(BarTest.Turret), Aiming.Of(v.Structure.LookOf(v.Structure.Get(BarTest.Turret))).Value.Pitch.Pivot) * v.Structure.Grid.CellSize)).ToArray();
        int felled = 0;
        foreach (var (solid, offset) in zone.Streamer.SolidsNear(middle, 40f, canopies: true))
        {
            Vector3 at = solid.Center + offset;
            foreach (Vector3 g in guns)
            {
                Vector2 a = new(g.X, g.Z), b = new(middle.X, middle.Z), p = new(at.X, at.Z);
                float t = Math.Clamp((p - a).Dot(b - a) / (b - a).LengthSquared(), 0f, 1.2f);
                Vector2 off = p - (a + (b - a) * t);
                if (off.Length() > 4f) continue;
                Vector2 out_ = off.Length() > 0.01f ? off.Normalized() : (b - a).Orthogonal().Normalized();
                zone.Fell(solid.Id, at.ToNumerics(), new N.Vector3(out_.X, 0f, out_.Y));
                felled++;
                break;
            }
        }
        foreach (int x in _drive.Wait(120)) yield return x;
        if (felled > 0) GD.Print($"  (set-up: {felled} trees and crowns by the guns' lines felled)");

        Creature live = null;
        int hits = 0;
        void Dealt(HitKind kind, object thing, float amount)
        {
            if (kind == HitKind.Creature && thing is Creature c && c.Born == live.Born) hits++;
        }
        _game.Arms.Dealt += Dealt;

        // Where a body lies across a line, by its hit spheres: from where the line meets the first to where it leaves the last (m along it).
        (float In, float Out) Span(Creature c, Vector3 from, Vector3 dir)
        {
            W.SimOf(c, out Vector3 so);
            float a = float.MaxValue, b = float.MinValue;
            for (int i = 0; i < c.Rig.HitCount; i++)
            {
                Vector4 h = c.Rig.Hits[i];
                Vector3 m = from - so - new Vector3(h.X, h.Y, h.Z);
                float k = m.Dot(dir), q = m.Dot(m) - h.W * h.W, disc = k * k - q;
                if (disc <= 0f) continue;
                a = MathF.Min(a, -k - MathF.Sqrt(disc));
                b = MathF.Max(b, -k + MathF.Sqrt(disc));
            }
            return (a, b);
        }
        Creature Live() => zone.Whose(live.Born) as Creature ?? live;
        Vector3 Mark() => Carcass.At(zone, Live());
        // The line from a muzzle to the Husk's middle: the carcass met first, and the Husk met before the line leaves the carcass (where
        // a shot that jumped past the body to its far side would pass it by).
        string Line(Vector3 from)
        {
            Vector3 dir = (Mark() - from).Normalized();
            var (cIn, cOut) = Span(carcass, from, dir);
            var (hIn, _) = Span(Live(), from, dir);
            string where = $"the carcass from {cIn:F2} to {cOut:F2} m along it, the Husk from {hIn:F2} m";
            return cIn < hIn && hIn < cOut ? where : $"NOT IN THE CARCASS: {where}";
        }
        // STAGING: a fresh one set down at the carcass's middle, then on along the line from the muzzle a quarter metre at a time, till
        // its front is inside the carcass's span along that line.
        IEnumerable<int> SetDown(Func<Vector3> muzzle)
        {
            for (float k = 0f; k <= 3f; k += 0.25f)
            {
                if (live != null) W.SimOf(Live(), out _)?.Remove(Live());
                Vector3 away = (middle - muzzle()) with { Y = 0f };
                live = W.Sim.Spawn(small, W.PatchLocal(Ground(middle + away.Normalized() * k)));
                foreach (int x in _drive.Wait(10)) yield return x;
                if (!Line(muzzle()).StartsWith("NOT")) break;
            }
            hits = 0;
        }

        // A hand gun: the sleeper off to the side, firing at the Husk's middle.
        foreach (int x in SetDown(() => _game.Survivor.WorldEye())) yield return x;
        WeaponDef pistol = WeaponTest.Arm(_game, "tack-pistol", 30);
        string hand = Line(_game.Survivor.WorldEye());
        for (int k = 0; k < 6 && hits == 0; k++)
            foreach (int x in WeaponTest.Shoot(_drive, pistol, Mark())) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(hits > 0 && !hand.StartsWith("NOT"), $"a hand gun's shot at a Husk standing in a carcass passes through the dead and hits it ({hits} hits; {hand})");

        // A fixed gun: a gatling on the rig, its bores on the Husk, its trigger held a second.
        Int3 gun = BarTest.Guns[0];
        Vector3 Muzzle() => v.Bar.Muzzles().OrderBy(m => m.DistanceTo(middle)).First();
        foreach (int x in SetDown(Muzzle)) yield return x;
        Vector3 muzzle = Muzzle();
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
        Int3 turret = BarTest.Turret;
        Vector3 pivot = v.ToWorld(v.Structure.PointOf(turret, v.Structure.Get(turret), GalHack.Structures.Aiming.Of(v.Structure.LookOf(v.Structure.Get(turret))).Value.Pitch.Pivot) * v.Structure.Grid.CellSize);
        foreach (int x in SetDown(() => pivot)) yield return x;
        string turretLine = Line(pivot);
        was = _game.Arms.MountedFired;
        v.SwitchBlocks(t => t.Function == "turret", true);
        for (int t = 0; t < 60 * 8 && hits == 0; t++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            yield return 0;
        }
        foreach (int x in _drive.Wait(20)) yield return x;
        bool met = _game.Arms.Sweep(pivot.ToNumerics(), (Mark() + (Mark() - pivot).Normalized()).ToNumerics(), v, 0, 1f, out ShotHit sweep);
        GalHack.Structures.Block tb = v.Structure.Get(turret);
        GalHack.Structures.Aiming aim = GalHack.Structures.Aiming.Of(v.Structure.LookOf(tb)).Value;
        var (ty, tp) = Arcs.Angles(v.Structure, tb, aim, GalHack.Physics.MathX.Unrotate(v.Body.Rotation, (Mark() - pivot).ToNumerics()));
        bool can = tp >= aim.Least && tp <= aim.Most && Arcs.Clear(v.Structure, turret, ty, tp);
        string after = $"{(can ? "it can point there" : $"it can't point there (pitch {tp:F2} in {aim.Least:F2}..{aim.Most:F2}, clear of its own structure {Arcs.Clear(v.Structure, turret, ty, Math.Clamp(tp, aim.Least, aim.Most))})")}, {(Slice.Vessels.Turrets.Hostile(Live()) ? "hostile" : "not hostile")}, its target {(v.Turrets.TargetOf(turret) is Creature tc ? tc.Species.CommonName : v.Turrets.TargetOf(turret)?.ToString() ?? "none")}, its line met by {(met ? $"{sweep.Kind} at {sweep.Distance:F1} m" : "nothing")}";
        Check(hits > 0 && _game.Arms.MountedFired > was && !turretLine.StartsWith("NOT"),
            $"a turret by itself takes a Husk standing in a carcass, its rounds through the dead hitting it ({hits} hits of {_game.Arms.MountedFired - was} rounds; {turretLine}; {after})");

        _game.Arms.Dealt -= Dealt;
        _game.QueueFree();
        yield return 0;
    }
}
