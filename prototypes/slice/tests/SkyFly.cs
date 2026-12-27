using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What a flight over new ground costs the light a sleeper sees by, on one branch: run it on two with the same --seed and --type to set
/// them side by side. STAGING: a craft is carried along a line at 70 m/s with a sleeper in its chair, high and level over the hills, then low
/// over the ground on another line, so both branches meet the same ground on the same ticks. It judges nothing: numbers to compare.
/// --minspec=1: the 4-core stand-in; --only=high: the high line alone.
/// </summary>
public partial class SkyFly : Node
{
    /// <summary>m/s, and the metres its hull keeps over the ground, high and low (low, over the trees and with the ground still in the field: at 12 m it struck a tree at 70 m/s and lost its chair).</summary>
    const float Speed = 70f, Over = 25f, Low = 24f;
    const int Seconds = 30, Warm = 180;

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly List<double> _ticksMs = new(), _framesMs = new();
    readonly Start _start = new();
    readonly List<string> _waits = new();
    bool _timing;
    long _last;

    /// <summary>A tick's start, before all else in it.</summary>
    sealed partial class Start : Node
    {
        public long At;
        public override void _Ready() => ProcessPhysicsPriority = -1_000_000;
        public override void _PhysicsProcess(double delta) => At = Stopwatch.GetTimestamp();
    }

    public override void _Ready()
    {
        Backstop.Limit(15);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 60;
        AddChild(_start);
        ProcessPhysicsPriority = 1_000_000;
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_timing)
        {
            double ms = Stopwatch.GetElapsedTime(_start.At).TotalMilliseconds;
            _ticksMs.Add(ms);
            if (TickJobs.Waits > 0) _waits.Add($"{TickJobs.WorstFor}: {TickJobs.WorstMs:F1} ms on tick {_ticksMs.Count} (all of it {ms:F1})");
            TickJobs.Reset();
        }
        MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? "ALL TIMED" : $"{Failures} CHECK(S) FAILED");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        if (_timing) _framesMs.Add(Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds);
        _last = now;
    }

    IEnumerable<int> Scenario()
    {
        foreach (int x in _drive.UntilPlaying()) yield return x;
        SurfaceZone zone = _game.Zone;
        zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "the subject is the sky light's own work");
        foreach (int x in Harness.Noon(zone)) yield return x;
        foreach (int x in Flown(zone, false)) yield return x;
        if (_args.GetValueOrDefault("only") != "high") foreach (int x in Flown(zone, true)) yield return x;
    }

    static string Of(IEnumerable<double> l)
    {
        List<double> o = l.Order().ToList();
        double At(double q) => o[Math.Min(o.Count - 1, (int)(q * o.Count))];
        return o.Count == 0 ? "none" : $"p50 {At(0.5):F2} p95 {At(0.95):F2} p99 {At(0.99):F2} worst {o[^1]:F2}";
    }

    /// <summary>How far to the side of the start a low line runs past every place and town: the least of 300 m and more.</summary>
    static float Clear(SurfaceZone zone, Vector3 start)
    {
        const float Beside = 60f;
        PlanetSurface.World.PlanetWorld w = zone.Planet;
        float far = Speed * Seconds + 100f;
        bool Near(double x, double z, double halfX, double halfZ, float side) => Math.Abs(Mathx.WrapDelta(z - start.Z - side, w.Height)) < halfZ + Beside
            && Math.Abs(Mathx.WrapDelta(x - start.X - far / 2, w.Width)) < halfX + far / 2 + Beside;
        bool Meets(float side) => w.Pois.Any(p => Near(p.Center.X, p.Center.Z, (p.Stamp.MaxX - p.Stamp.MinX) / 2.0, (p.Stamp.MaxZ - p.Stamp.MinZ) / 2.0, side))
            || w.Infra.City is { } c && Near(c.CenterX, c.CenterZ, c.Radius, c.Radius, side);
        for (float d = 300f; d < w.Height / 2; d += 50f)
            foreach (float side in new[] { d, -d })
                if (!Meets(side)) { GD.Print($"  (setup: the low line {side:F0} m to the side, clear of every place)"); return side; }
        throw new InvalidOperationException("SET-UP MISS: no low line is clear of every place");
    }

    /// <summary>The Skiff carried along its line, timed, and taken away.</summary>
    IEnumerable<int> Flown(SurfaceZone zone, bool low)
    {
        Structure plan = Blueprint.Load(FileAccess.GetFileAsString("res://data/blueprints/starter.gbp"), zone.Data.Catalogue, out var errors);
        if (plan == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the starter doesn't load: {string.Join("; ", errors)}");
        Vector3 from = _game.Start + new Vector3(0f, 0f, low ? Clear(zone, _game.Start) : 0f);
        int n = (int)((Speed * Seconds + 400f) / 8f);
        // The highest ground near each 8 m of the way; low, eased so that the craft climbs before a hill.
        var ground = new float[n];
        for (int i = 0; i < n; i++) for (float s = -24f; s <= 24f; s += 12f) ground[i] = MathF.Max(s == -24f ? float.NegativeInfinity : ground[i], zone.Grounds.Natural(from.X + i * 8f, from.Z + s));
        float down = -plan.Bounds().min.Y * plan.Grid.CellSize, top = ground.Max() + Over + down;
        float Y(float along)
        {
            if (!low) return top;
            float sum = 0f;
            for (int k = -6; k <= 6; k++)
            {
                float most = float.NegativeInfinity;
                for (int m = -6; m <= 6; m++) most = MathF.Max(most, ground[Math.Clamp((int)(along / 8f) + k + m, 0, n - 1)]);
                sum += most;
            }
            return sum / 13f + Low + down;
        }
        Vessel v = Vessel.Spawn(zone, TestRows.Ours(plan), new N3(from.X, Y(0f), from.Z), -MathF.PI / 2f, landed: false);
        int t = 0;
        var hits = new List<string>();
        void Hit(GalHack.Physics.ImpactInfo i)
        {
            if (i.Body == v.Body && hits.Count < 6) hits.Add($"{i.Surface}{(i.Other == null ? "" : $" ({i.Other.Label})")} at {i.Speed:F0} m/s, {i.Point.X - from.X:F0} m on, {i.Point.Y - zone.Grounds.Natural(i.Point.X, i.Point.Z):F1} m over the ground, the craft's own {v.Body.InParentPosition.Y - down - zone.Grounds.Natural(v.Body.InParentPosition.X, v.Body.InParentPosition.Z):F1}");
        }
        zone.Physics.Impact += Hit;
        void Carry()
        {
            float along = Speed * MathF.Max(0, t - Warm) / 60f;
            v.Body.InParentPosition = new N3(from.X + along, Y(along), from.Z);
            v.Body.InParentVelocity = t > Warm ? new N3(Speed, 0f, 0f) : N3.Zero;
            v.Body.InParentAngularVelocity = N3.Zero;
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            t++;
        }
        for (int i = 0; i < 60; i++) { Carry(); t = 0; yield return 0; }
        if (!_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {plan.Name}");
        for (int i = 0; i < Warm; i++) { Carry(); yield return 0; }
        _ticksMs.Clear(); _framesMs.Clear(); _waits.Clear();
        TickJobs.Reset();
        int floods = zone.Light.Floods, late = zone.Light.Late;
        float began = _game.Survivor.WorldEye().X;
        _timing = true;
        int outside = 0;
        float darkest = 1f;
        for (int i = 0; i < Seconds * 60; i++)
        {
            Carry();
            yield return 0;
            Vector3 eye = _game.Survivor.WorldEye();
            if (zone.Light.Field is not { } f || !f.Holds(Mathf.FloorToInt(eye.X), Mathf.FloorToInt(eye.Y), Mathf.FloorToInt(eye.Z))) outside++;
            // Open air over the way ahead, near and past the field's edge: the ground there stays lit.
            for (float on = 10f; on <= 90f; on += 20f) darkest = MathF.Min(darkest, zone.Light.Openness(new Vector3(eye.X + on, zone.Grounds.Natural(eye.X + on, eye.Z) + 30f, eye.Z)));
        }
        _timing = false;
        string how = low ? "low over the ground" : "high and level";
        float gone = _game.Survivor.WorldEye().X - began, due = Speed * Seconds;
        if (MathF.Abs(gone - due) > Speed) throw new InvalidOperationException($"SET-UP MISS: {how}, the sleeper went {gone:F0} m of {due:F0}, {(_game.Survivor.Seated == v ? "in its chair" : "no longer in its chair")}; hit: {(hits.Count == 0 ? "nothing" : string.Join("; ", hits))}");
        GD.Print($"SKYFLY {how}, {Seconds} s at {Speed:F0} m/s | tick {Of(_ticksMs)} | frame {Of(_framesMs)} ms | {zone.Light.Floods - floods} fields, {zone.Light.Late - late} late for creatures, the most {zone.Light.WorstLate} ticks behind | {_waits.Count} ticks waited for a worker | the eye outside its field on {outside} ticks, the open air ahead at least {darkest:F2} open | {(MinSpec.On ? MinSpec.Report : "all cores")}");
        foreach (string w in _waits) GD.Print($"  (waited for {w})");
        zone.Physics.Impact -= Hit;
        _game.Survivor.StandUp();
        zone.Remove(v);
        _game.Survivor.PlaceOutside(new N3(from.X, zone.Grounds.Natural(from.X, from.Z) + 0.2f, from.Z));
        foreach (int x in _drive.UntilSettled(60)) yield return x;
    }
}
