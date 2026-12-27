using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Weather.Model;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Loose props on the ground in wind. Fittings (lights) cut off a base or a hull become free bodies; this tracks every one near
/// the player, in the weather's normal wind then a gale: how deep any corner of it sinks into the ground (limit 2 cm), how much
/// it jitters vertically while it lies in one place (limit 1 cm), how many move in a normal wind (none whose friction holds it against the gusts), and that in a
/// gale they may slide and tumble but never sink. Fresh random world every run.
/// Run: --headless --fixed-fps 60 --path prototypes/slice res://tests/LooseTest.tscn
/// </summary>
public partial class LooseTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;

    SurfaceZone Zone => _game.Zone;
    Catalogue Cat => Zone.Data.Catalogue;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100; // checks after the game has stepped
        GalHack.Testing.Backstop.Limit(14);
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e) { GD.Print($"FAIL  threw: {e}"); Checks.Failures++; more = false; }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? "ALL PASSED" : $"{Checks.Failures} CHECK(S) FAILED");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>A short spar of plated blocks with a fitting on its end, set down as a base; shooting the middle cuts the fitting loose.</summary>
    Vessel Spar(Vector3 at, string fitting)
    {
        var s = new Structure(Cat) { Name = $"Spar{_n++}" };
        s.Set(new Int3(0, 0, 0), Building.Make(s, Cat.Type("iron-plated")));
        s.Set(new Int3(1, 0, 0), Building.Make(s, Cat.Type("iron-plated")));
        s.Set(new Int3(2, 0, 0), Building.Make(s, Cat.Type(fitting), rot: Held));
        s.DirtyChunks.Clear();
        return Vessel.SpawnBase(Zone, s, at.ToNumerics(), 0f);
    }

    /// <summary>Upright, its back to the spar: a fitting holds on by its back.</summary>
    static readonly int Held = Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, Dir.PosZ) == Dir.NegX && Orientations.ToWorld(r, Dir.PosY) == Dir.PosY);

    int _n;
    static readonly int NormalSeconds = OS.GetCmdlineUserArgs().Contains("--short") ? 15 : 100, GaleSeconds = OS.GetCmdlineUserArgs().Contains("--short") ? 15 : 60;

    sealed class Track
    {
        public Vessel V;
        public float Deepest, Jitter, HeldBelow;
        public Vector3 Rested;
        public readonly List<Vector3> Path = new();
    }

    /// <summary>How deep the body's collision shapes overlap the world right now, m: the engine's own contact depth, not a height difference.</summary>
    float Sinking(Vessel v)
    {
        if (v.Structure.Count == 0) return 0f; // broken up and gone: counted by the checks below
        var space = Zone.GetWorld3D().DirectSpaceState;
        float deepest = 0f;
        foreach (CollisionShape3D cs in ((FreeBinding)v.Binding).Rigid.GetChildren().OfType<CollisionShape3D>())
        {
            var q = new PhysicsShapeQueryParameters3D { Shape = cs.Shape, Transform = cs.GlobalTransform, CollisionMask = GalHack.Physics.Layers.World, Margin = 0f };
            Godot.Collections.Array<Vector3> pairs = space.CollideShape(q, 32); // on-shape and on-world contact points, in pairs
            for (int k = 0; k + 1 < pairs.Count; k += 2) deepest = MathF.Max(deepest, pairs[k].DistanceTo(pairs[k + 1]));
        }
        return deepest;
    }

    /// <summary>Dry, level ground near a spot east and south of the player (no water, no slope), so the props are judged on ground.</summary>
    Vector3 DrySpot(float east, float south)
    {
        Vector3 from = _game.Survivor.WorldFeet + new Vector3(east, 0f, south);
        for (int k = 0; k < 400; k++)
        {
            float a = k * 2.399f, r = MathF.Sqrt(k) * 2.5f;
            Vector3 p = from + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
            Vector3 g = Zone.Grounds.NaturalAt(p.X, p.Z);
            bool level = true;
            foreach (Vector2 o in new[] { new Vector2(2.5f, 0f), new Vector2(-2.5f, 0f), new Vector2(0f, 2.5f), new Vector2(0f, -2.5f) })
                level &= MathF.Abs(Zone.Grounds.Natural(p.X + o.X, p.Z + o.Y) - g.Y) < 0.5f;
            if (level && !Zone.Water.LiquidAt(p.X, p.Z, out _) && !_used.Any(u => u.DistanceTo(g) < 4f))
            {
                _used.Add(g);
                return g;
            }
        }
        return Zone.Grounds.NaturalAt(from.X, from.Z);
    }

    readonly List<Vector3> _used = new();

    IEnumerable<int> Scenarios()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        WeatherSim sim = Zone.Weather.Sim;
        sim.FrontsOff = true;
        Zone.Wildlife.Frozen = true;
        Zone.Weather.Bridge.Calm = true;
        sim.Snap(WeatherKind.Clear);
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;

        int rescues = 0;
        Zone.Physics.Rescued += r => { rescues++; if (rescues <= 12) GD.Print($"  rescue {r.Body.Label}: {r.From.Y:F2} -> {r.To.Y:F2} inside {r.Inside}"); };
        var spars = new List<Vessel>();
        int k = 0;
        for (; k < 6; k++)
        {
            Vector3 g = DrySpot(-8f + k * 3.5f, 8f + (k % 2) * 4f);
            spars.Add(Spar(g + Vector3.Up * 0.2f, "light"));
        }
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (Vessel v in spars)
        {
            N.Vector3 local = StructureBridge.CellCenter(v.Structure, new Int3(1, 0, 0)) - N.Vector3.UnitZ * v.Structure.Grid.CellSize * 0.5f;
            v.Hits.Shot(new Int3(1, 0, 0), v.Body.InParentPoint(local), MathX.Rotate(v.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
        }
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (Vessel v in spars) // and the stump of the spar goes too, so nothing it leaves props the fittings up
        {
            if (v.Structure.Count == 0) continue;
            N.Vector3 local = StructureBridge.CellCenter(v.Structure, new Int3(0, 0, 0)) - N.Vector3.UnitZ * v.Structure.Grid.CellSize * 0.5f;
            v.Hits.Shot(new Int3(0, 0, 0), v.Body.InParentPoint(local), MathX.Rotate(v.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
        }
        foreach (int x in _drive.Wait(3)) yield return x;
        var tracks = Zone.Vessels.Where(v => v.IsWreck && v.Structure.Count == 1).Select(v => new Track { V = v }).ToList();
        GD.Print($"{tracks.Count} loose fittings; {string.Join(", ", tracks.Select(t => $"{t.V.Body.Mass:F1} kg / {t.V.Body.WindArea():F2} m2"))}");
        Check(tracks.Count == spars.Count, "every fitting cut off became its own loose piece");

        for (int i = 0; i < 60 * 12; i++) // they fall and settle
        {
            yield return 0;
            if (i % 90 != 0) continue;
            foreach (Track t in new[] { tracks[0], tracks[3] })
            {
                Vector3 w = t.V.ToWorld(N.Vector3.Zero);
                GD.Print($"  t{i / 60f:F1}s {t.V.Name}: y {w.Y:F2} ground {Zone.Grounds.Natural(w.X, w.Z):F2} v {t.V.Body.InParentVelocity.Length():F2} asleep {t.V.Body.Asleep} sink {Sinking(t.V) * 100f:F0} cm, {t.V.HullShapes.ShapeCount} shapes, f grav {t.V.Body.LastForce(ForceKind.Gravity).Y:F0} weather {t.V.Body.LastForce(ForceKind.Weather).Length():F1} contact {t.V.Body.LastForce(ForceKind.Contact).Length():F0} other {t.V.Body.LastForce(ForceKind.Other).Length():F0} water {t.V.Body.LastForce(ForceKind.Water).Length():F0} rot {t.V.Body.InParentRotation}");
            }
        }

        if (OS.GetCmdlineUserArgs().Contains("--trace"))
            for (int i = 0; i < 180; i++)
            {
                yield return 0;
                if (i % 6 != 0) continue;
                Track t = tracks[0];
                Vector3 com = t.V.Body.InParentCenterOfMass.ToGodot();
                var rg = ((FreeBinding)t.V.Binding).Rigid;
                GD.Print($"  tr{i}: comY-ground {com.Y - Zone.Grounds.Natural(com.X, com.Z):F2} lowest {-Sinking(t.V) * 100f:F1} cm  vRig {rg.LinearVelocity.Length():F2} wRig {rg.AngularVelocity.Length():F2} sleepRig {rg.Sleeping} asleep {t.V.Body.Asleep} rescues {rescues}");
            }

        // Normal wind.
        Zone.Weather.Bridge.Calm = false;
        sim.Snap(WeatherKind.Clouds);
        float windNormal = sim.Current.WindSpeed;
        float grav = Zone.Physics.GravityAt(tracks[0].V.Body).Length();
        // A prop is held by friction against a wind up to sqrt(mu m g / (rho/2 CdA)): a 0.4 kg lamp lying flat is, one standing on its edge may not be.
        float gusts = windNormal * (1f + sim.Current.Gustiness);
        foreach (Track t in tracks)
        {
            t.Rested = t.V.ToWorld(N.Vector3.Zero); t.Deepest = float.MinValue; t.Path.Clear();
            t.HeldBelow = MathF.Sqrt(GalHack.Physics.Engine.FreeBinding.Friction * t.V.Body.Mass * grav / (0.5f * 1.225f * MathF.Max(t.V.Body.WindArea(), 1e-4f)));
        }
        GD.Print($"  at rest, g {grav:F2} m/s2: wind areas {string.Join(", ", tracks.Select(t => $"{t.V.Body.WindArea():F3}"))} m2, so held below {string.Join(", ", tracks.Select(t => $"{t.HeldBelow:F1}"))} m/s; gusts to {gusts:F1}");
        int asleep = 0, ticks = 0;
        for (int i = 0; i < 60 * NormalSeconds; i++)
        {
            yield return 0;
            foreach (Track t in tracks)
            {
                t.Deepest = MathF.Max(t.Deepest, Sinking(t.V));
                t.Path.Add(t.V.Body.InParentCenterOfMass.ToGodot());
                if (t.V.Body.Asleep) asleep++;
            }
            ticks += tracks.Count;
        }
        int moved = 0, heldMoved = 0, stills = 0;
        foreach (Track t in tracks)
        {
            Vector3 now = t.V.ToWorld(N.Vector3.Zero);
            bool went = new Vector2(now.X - t.Rested.X, now.Z - t.Rested.Z).Length() > 0.5f;
            if (went) moved++;
            if (went && t.HeldBelow > gusts) heldMoved++;
            (t.Jitter, int still) = AtRest(t.Path);
            stills += still;
            GD.Print($"  {t.V.Name}: {still} half-seconds at rest, {t.Jitter * 100f:F2} cm up and down in the worst of them; over the whole time {(t.Path.Max(p => p.Y) - t.Path.Min(p => p.Y)) * 100f:F1} cm up and down, {new Vector2(now.X - t.Rested.X, now.Z - t.Rested.Z).Length():F1} m along the ground");
        }
        float sink1 = tracks.Max(t => t.Deepest), jit1 = tracks.Max(t => t.Jitter);
        GD.Print($"{rescues} rescues so far");
        GD.Print($"NORMAL WIND {windNormal:F1} m/s for {NormalSeconds} s: deepest overlap {sink1 * 100f:F2} cm, worst resting jitter {jit1 * 100f:F1} cm, {moved}/{tracks.Count} moved over 0.5 m, asleep {100f * asleep / ticks:F0}% of the time");
        Check(sink1 <= 0.02f, "in a normal wind no loose prop sinks more than 2 cm into the ground");
        Check(stills > 0 && jit1 <= 0.01f, "and none jitters more than 1 cm while it lies where it is");
        Check(heldMoved == 0, $"and none that its friction holds against the gusts moves ({tracks.Count(t => t.HeldBelow > gusts)} held, {heldMoved} of them moved)");
        Check(tracks.All(t => t.V.Structure.Count > 0), $"and none is blown into anything and broken ({tracks.Count(t => t.V.Structure.Count == 0)} gone)");

        // A gale.
        sim.Snap(WeatherKind.Hurricane);
        float gale = sim.Current.WindSpeed;
        foreach (Track t in tracks) { t.Rested = t.V.ToWorld(N.Vector3.Zero); t.Deepest = float.MinValue; }
        float spin = 0f, slid = 0f;
        int bad = 0;
        for (int i = 0; i < 60 * GaleSeconds; i++)
        {
            yield return 0;
            foreach (Track t in tracks)
            {
                float depth = Sinking(t.V);
                if (depth > 0.05f && depth > t.Deepest && bad++ < 14)
                {
                    Vector3 at = t.V.Body.WorldPosition.ToGodot();
                    GD.Print($"  deep {depth * 100f:F1} cm: {t.V.Name} held {Zone.Held.Contains(t.V.Body)} collides {Zone.Streamer.CollidesAt(at)} above {at.Y - Zone.Grounds.Natural(at.X, at.Z):F2} m v {t.V.Body.InParentVelocity.Length():F1} asleep {t.V.Body.Asleep}");
                }
                t.Deepest = MathF.Max(t.Deepest, depth);
                spin = MathF.Max(spin, t.V.Body.InParentAngularVelocity.Length());
            }
        }
        foreach (Track t in tracks)
        {
            Vector3 now = t.V.ToWorld(N.Vector3.Zero);
            slid = MathF.Max(slid, new Vector2(now.X - t.Rested.X, now.Z - t.Rested.Z).Length());
        }
        float sink2 = tracks.Max(t => t.Deepest);
        GD.Print($"GALE {gale:F1} m/s for {GaleSeconds} s: deepest overlap {sink2 * 100f:F2} cm, furthest slide {slid:F1} m, fastest tumble {spin:F1} rad/s");
        // A piece skimming the ground at the gale's own speed (40 m/s and more) touches down a tick deep; burying is what this guards.
        Check(sink2 <= 0.05f, "in a gale nothing sinks more than 5 cm into the ground");
        Zone.Weather.Bridge.Calm = true;
    }

    /// <summary>
    /// How far a piece goes up and down while it lies in one place, m: the worst of its half-seconds in which it goes nowhere along the ground (a gust
    /// that slides it up a slope lifts it, and is no jitter), and how many of those there were.
    /// </summary>
    static (float Jitter, int Still) AtRest(List<Vector3> path)
    {
        const int Ticks = 30;
        float worst = 0f;
        int still = 0;
        for (int i = 0; i + Ticks <= path.Count; i += Ticks)
        {
            List<Vector3> part = path.GetRange(i, Ticks);
            if (part.Max(p => p.X) - part.Min(p => p.X) > 0.005f || part.Max(p => p.Z) - part.Min(p => p.Z) > 0.005f) continue;
            still++;
            worst = MathF.Max(worst, part.Max(p => p.Y) - part.Min(p => p.Y));
        }
        return (worst, still);
    }
}
