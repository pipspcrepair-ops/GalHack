using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The one landing every flight scene shares (T0.7, #97): the Skiff let go 30 m over flat ground on four bodies of a fresh
/// galaxy, its pilot brings it down as every flight scene did (<see cref="Pilot.Land"/>, once: no second try), and it must come
/// to rest on its gear: settled with its gear out and on a surface, upright, undamaged, down on the ground on its gear and not
/// resting over it, every foot on the ground under it, and none of it, feet or belly, in the ground. The bodies, each its
/// kind's pick from the run's seed: the start world; a moon of its system; another star's world (a zone made new); a
/// high-gravity world (the lightest kind there is, in that star's system or else the start's). Each is
/// reached by the harness's travel (<see cref="Harness.Travel"/>), the start world where the Skiff is set down; it is put 30 m
/// up there directly (printed). The other flight scenes reach their bodies the same way and land by no flight of their own
/// (<see cref="Harness.SetDown"/>); MoonTest, whose point is the flight, still flies and lands.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/LandingTest.tscn [-Extra '--seed=N','--case=moon']
/// (--case=start|moon|star|heavy replays one case. The spot is picked near where the ship arrived, which differs from run to run:
/// each case prints its own as spot=case:x,z,heading, and --spots=star:3909.65,1748.28,0.52/heavy:... takes it back, so that two
/// builds are compared on one spot.)
/// </summary>
public partial class LandingTest : FocusScene
{
    /// <summary>How far over the ground it is let go, m; how far a foot or its belly may stand in the ground, and its lowest foot over it, at rest, m; the reach round the pad cleared of trees and boulders, m.</summary>
    const float Drop = 30f, InGround = 0.2f, OverGround = 0.3f, Clear = 15f;

    protected override double WatchdogMinutes => 14;

    Vessel _ship;

    protected override IEnumerable<int> Scenario()
    {
        // A start with another star in the fold drive's first reach, for the star case (no start is made to have one).
        if (World.WithNeighbour().FirstOrDefault() is not { } world) yield break;
        World = world;
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Harness.Spare(game, "LandingTest's subject is the craft's landing, never its pilot's body on whatever world they reach");
        Harness harness = Play.Drive.Harness;
        StartPlace start = game.Place;
        ulong seed = game.World.Seed;
        WorldKey Key(Orbiter body) => WorldKey.At(seed, body.Anchor, Layer.Surface);
        static string Say(Orbiter o) => $"{Charts.Tidy(o.Name)}, {o.Spec.GravityScale:F1} g, {o.Spec.WidthKm} km{(o.Spec.Airless ? ", airless" : "")}";

        // The four bodies. A moon light enough to land on (a start system may have none: that case then lacks its body, as the heavy one does); another star's world, as
        // --start star picks it; the lightest high-gravity worlds of that star's system (or else the start's), one picked.
        List<Orbiter> moons = start.System.Bodies.Where(o => o.Kind == OrbiterKind.Moon && o.Spec is { HighGravity: false } && o.Spec.GravityScale <= start.Body.Spec.GravityScale * 1.05f).ToList();
        Orbiter moon = moons.Count == 0 ? null : Pick(moons);
        WorldKey far = WorldChoice.KeyOf(StartAt.Star, start, seed);
        int farStar = Harness.StarOf(start.Galaxy, far);
        StarSystem there = StarSystem.Of(start.Galaxy, farStar, Requirements.None);
        Orbiter farBody = there.Bodies.First(b => b.Anchor == far.Anchor);
        StarSystem heavyIn = there.Bodies.Any(Heavy) ? there : start.System;
        List<Orbiter> heavies = heavyIn.Bodies.Where(Heavy).ToList();
        Orbiter heavy = heavies.Count == 0 ? null : Pick(heavies.Where(o => o.Spec.GravityScale == heavies.Min(h => h.Spec.GravityScale)).ToList());
        var cases = new List<(string Name, string Where, WorldKey? To, Orbiter Body)>
        {
            ("start", $"on the start world ({Say(start.Body)})", null, start.Body),
            ("moon", moon == null ? null : $"on a moon ({Say(moon)})", moon == null ? null : Key(moon), moon),
            ("star", $"on another star's world, a new zone ({Say(farBody)})", far, farBody),
            ("heavy", heavy == null ? null : $"on a high-gravity world ({Say(heavy)})", heavy == null ? null : Key(heavy), heavy),
        };
        string only = Arg("case");
        if (only != null && cases.All(c => c.Name != only)) throw new ArgumentException($"--case={only}: one of {string.Join(", ", cases.Select(c => c.Name))}");
        cases.RemoveAll(c => only != null && c.Name != only);

        // The Skiff the harness sets down, with lift for the heaviest of them.
        foreach (int x in harness.Ship(v => _ship = v)) yield return x;
        float g = game.Zone.Physics.Zone.Strength / start.Body.Spec.GravityScale * cases.Where(c => c.Body != null).Select(c => c.Body.Spec.GravityScale).DefaultIfEmpty(start.Body.Spec.GravityScale).Max();
        Harness.Lift(_ship, _ship.Structure.Blocks().First(b => _ship.Structure.TypeOf(b.block).Function == "warp-drive").pos, g);

        foreach (var (name, where, to, body) in cases)
        {
            if (body == null)
            {
                new GalHack.Testing.Wanted($"{(name == "moon" ? "light moon" : "high-gravity world")} in the systems of {start.Galaxy.Name(start.Star)}{(name == "moon" ? "" : $" or {start.Galaxy.Name(farStar)}")}").Lacked(World.ToString());
                continue;
            }
            GD.Print($"-- {name}: {where} --");
            if (to is WorldKey key)
            {
                foreach (int x in harness.Travel(key)) yield return x;
                if (harness.Here() != key) throw new InvalidOperationException($"the harness was to reach {key}, but the sleeper is at {harness.Here()}");
            }
            foreach (int x in LetGo(name, where)) yield return x;
        }
    }

    /// <summary>The spot --spots gives this case (x, z and the ship's heading), or null.</summary>
    static float[] Given(string name)
    {
        string mine = Arg("spots")?.Split('/').FirstOrDefault(p => p.StartsWith(name + ":"));
        if (mine == null) return null;
        float[] at = mine[(name.Length + 1)..].Split(',').Select(t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return at.Length == 3 ? at : throw new ArgumentException($"--spots: {mine} is not case:x,z,heading");
    }

    static bool Heavy(Orbiter o) => o.Spec is { HighGravity: true };

    /// <summary>
    /// The Skiff, its pilot at the controls, put 30 m over flat ground near where it stands (printed), the ground's collision built
    /// there and its trees and boulders felled (a craft is held by a trunk that takes its weight: the test lands it on the ground),
    /// and brought down by the pilot's hands; then judged at rest.
    /// </summary>
    IEnumerable<int> LetGo(string name, string where)
    {
        foreach (int x in Play.Drive.Harness.Aboard()) yield return x;
        Vessel v = _ship;
        SurfaceZone zone = Play.Game.Zone;
        if (v.Stats?.CanLiftOff != true) throw new InvalidOperationException($"set-up: the {v.Name} can't hold itself up {where} (lift margin {v.Stats?.LiftMargin:F0} kN)");
        Vector3 pad = Play.Drive.Harness.Pad(v.Body.InParentPosition.ToGodot(), 30f, Rolled.Next(6));
        float heading = MathX.Heading(v.Body.InParentRotation);
        if (Given(name) is { } spot)
        {
            pad = new Vector3(spot[0], zone.Grounds.Top(spot[0], spot[1]), spot[1]);
            heading = spot[2];
        }
        GD.Print(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  spot={name}:{pad.X:R},{pad.Z:R},{heading:R}"));
        v.Controller.Place(v.Body, (pad + Vector3.Up * (v.Body.Shape.FeetBelowOrigin + Drop)).ToNumerics(), heading);
        v.Binding.Teleport();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !zone.Streamer.ReadyAround(pad, 1, needCollision: true)) yield return 0;
        GD.Print($"  (set-up: the {v.Name} put {Drop:F0} m over flat ground at {pad}, {Playthrough.Clearing(zone, pad, Clear)} trees and boulders within {Clear:F0} m felled, its pilot at the controls: {v.Body.Mass / 1000f:F1} t, lift margin {v.Stats.LiftMargin:F0} kN in {zone.Physics.Zone.Strength:F1} m/s²)");
        float hurt = v.Body.Damage;
        int blocks = v.Structure.Count, ticks = 0;
        foreach (int x in Play.Drive.Pilot.Land(v, pad))
        {
            ticks++;
            yield return x;
        }
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        Judge(where, v, zone, hurt, blocks, ticks);
    }

    /// <summary>
    /// At rest: on its gear, upright, undamaged, and against the ground's own collision under them, down on the ground on its gear
    /// (its lowest foot on it, not hanging over it), every foot on it, and nothing of it, feet or belly, in it.
    /// </summary>
    static void Judge(string where, Vessel v, SurfaceZone zone, float hurt, int blocks, int ticks)
    {
        VesselController c = v.Controller;
        LandingGear gear = c?.Gear;
        Check(c?.Frozen == true && gear?.Attached == true,
            $"{where}: let go {Drop:F0} m up, it comes to rest on its gear (settled {c?.Frozen == true}, gear out {gear?.Deployed == true}, a foot on a surface {gear?.Contact == true}; after {ticks / 60f:F0} s, moving {v.Body.InParentVelocity.Length():F1} m/s)");
        float tilt = Mathf.RadToDeg(MathX.Up(v.Body.InParentRotation).ToGodot().AngleTo(Vector3.Up));
        Check(tilt < 5f, $"{where}: it stands upright, its top {tilt:F1}° off the vertical");
        Check(v.Body.Damage == hurt && v.Structure.Count == blocks, $"{where}: undamaged by the landing: {v.Body.Damage - hurt:F2} damage, {v.Structure.Count} of {blocks} blocks");
        float Over(N.Vector3 local, float down)
        {
            Vector3 p = v.Body.InParentPoint(local).ToGodot();
            return p.Y - down - zone.Grounds.Top(p.X, p.Z);
        }
        // Each foot (its leg out as far as it reaches) and the bottom of each block of its lowest layer.
        var feet = gear == null ? new List<float>() : Enumerable.Range(0, gear.Count).Select(i => Over(gear.Leg(i).Hip, gear.Reach(i))).ToList();
        int low = v.Structure.Bounds().min.Y;
        float half = v.Structure.Grid.CellSize * 0.5f;
        float belly = v.Structure.Cells().Where(b => b.pos.Y == low).Select(b => Over(StructureBridge.CellCenter(v.Structure, b.pos), half)).DefaultIfEmpty(float.NaN).Min();
        string Feet() => string.Join(", ", feet.Select(f => f.ToString("+0.00;-0.00")));
        string under = gear == null ? "no gear" : string.Join(", ", Enumerable.Range(0, gear.Count).Select(i => !gear.FootFound[i] ? "nothing" : gear.FootTree[i] != 0 ? "a tree" : gear.FootBody[i]?.Label ?? "the ground"));
        Check(feet.Count > 0 && feet.Min() >= -InGround && belly >= -InGround,
            $"{where}: none of it in the ground: its feet {Feet()} m and its belly {belly:+0.00;-0.00} m over the ground's top under them");
        Check(feet.Count > 0 && feet.Min() <= OverGround, $"{where}: down on the ground on its gear, not resting over it: its feet {Feet()} m over the ground's top under them (the surface its gear found under each: {under})");
        // Each leg reaches its own ground (the gear's rule), so every foot stands on it: within the gear's own touch, the distance
        // at which it counts a foot on its surface (a foot farther off is one it calls in the air).
        Check(feet.Count > 0 && (feet.Max() <= LandingGear.Touch || belly <= LandingGear.Touch), $"{where}: every foot rests on the ground under it, within {LandingGear.Touch:F1} m, or its hull does and lets it down no further: its feet {Feet()} m and its belly {belly:+0.00;-0.00} m over the ground's top under them (the surface its gear found under each: {under})");
    }
}
