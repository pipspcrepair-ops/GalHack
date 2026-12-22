using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A loose wreck falls as hard far off, where the ground has no collision, as beside its sleeper (T4.8): the same craft wrecked at the same
/// height, dropped once in each place, strikes the ground at the same speed, takes the same damage by the one impact rule, and lies on the ground.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/WreckFallTest.tscn
/// </summary>
public partial class WreckFallTest : Node
{
    /// <summary>How high over the ground it is wrecked, m.</summary>
    const float High = 50f;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;

    SurfaceZone Zone => _game.Zone;

    public override void _Ready()
    {
        Backstop.Limit(10);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>One fall: how fast it first struck the ground, what every strike of it on the ground did, what the first is worth by the one rule, and how it lay after.</summary>
    record Fall(float Speed, float Damage, float First, float Worth, int Strikes, int Blocks, int Left, float Deepest, float Clear, bool Still);

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Zone.Weather.Bridge.Calm = true;
        Zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "the subject is the wreck, not the body");
        Vector3 far = _play.FlatSpot(_game.Start, 150f, 1.1f, span: 14f, dry: 30f), near = _play.FlatSpot(_game.Start, 150f, 3.1f, span: 14f, dry: 30f);
        Fall away = null, beside = null;
        foreach (int x in Drop(far, 600f, f => away = f)) yield return x;
        foreach (int x in Drop(near, 22f, f => beside = f)) yield return x;
        Check(beside.Strikes > 0 && away.Strikes > 0 && MathF.Abs(away.Speed - beside.Speed) < 1.5f,
            $"a wreck dropped far off strikes the ground as fast as one beside its sleeper ({away.Speed:F1} m/s, {beside.Speed:F1} beside them; {away.Strikes} and {beside.Strikes} strikes)");
        Check(away.Damage > 0f && MathF.Abs(away.Damage - beside.Damage) < 0.15f * beside.Damage,
            $"and takes the same harm ({away.Damage:F1} damage, {beside.Damage:F1} beside them; the first strike {away.First:F1} and {beside.First:F1}, worth {away.Worth:F1} and {beside.Worth:F1}; {away.Left} of {away.Blocks} blocks left, {beside.Left} of {beside.Blocks})");
        foreach (var (where, f) in new[] { ("far off", away), ("beside them", beside) })
            Check(f.Still && f.Deepest > -0.5f && MathF.Abs(f.Clear) < 1f, $"what is left of the one {where} lies on the ground (still {f.Still}, its lowest corner {f.Clear:F2} m over it, {f.Deepest:F2} at its deepest)");
    }

    /// <summary>The stock starter ship wrecked in the air over a spot, level and still, and left to fall with the sleeper so far from it.</summary>
    IEnumerable<int> Drop(Vector3 at, float off, Action<Fall> fell)
    {
        Vector3 stand = at + Vector3.Back * off;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 60 * 30 && Zone.Streamer.CollidesAt(at) != off < 100f; t++) yield return 0;
        if (Zone.Streamer.CollidesAt(at) != off < 100f) throw new InvalidOperationException($"SET-UP MISS: collision at {at} with the sleeper {off} m off: {Zone.Streamer.CollidesAt(at)}");
        if (Zone.Weather.Sim is { IsStill: false } sky) sky.Snap(Weather.Model.WeatherKind.Clear); // no lightning
        Vector3 up = Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * High;
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, up, 60f)} trees and boulders felled round {at})");
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Zone.Data.Catalogue, out _));
        Vessel v = Vessel.Spawn(Zone, plan, up.ToNumerics(), 0f, false);
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        float Clear() => -v.DepthBelow((x, z) => Zone.Grounds.Top(x, z));
        Zone.Physics.Hurt(v.Body, v.Body.Integrity * 2f + 1e5f);
        for (int t = 0; t < 60 && !v.IsWreck; t++) yield return 0;
        if (!v.IsWreck) throw new InvalidOperationException("SET-UP MISS: the ship took the damage and is no wreck");
        // STAGING: set level and still at the one height, whatever it did as it broke.
        (v.Body.Rotation, v.Body.Velocity, v.Body.AngularVelocity) = (N.Quaternion.Identity, N.Vector3.Zero, N.Vector3.Zero);
        v.Body.Position = v.Body.Position with { X = at.X, Z = at.Z };
        v.Body.Position = v.Body.Position with { Y = v.Body.Position.Y - Clear() + High };
        v.Binding.Teleport();
        ImpactInfo first = null;
        float damage = 0f, deepest = 0f, mass = v.Body.Mass;
        int strikes = 0, blocks = v.Structure.Count, tick = 0;
        void Struck(ImpactInfo i)
        {
            if (i.Body != v.Body || i.Other != null) return;
            first ??= i;
            damage += i.Damage;
            strikes++;
            GD.Print($"  strike {strikes}, tick {tick}: {i.Speed:F1} m/s on {i.Surface}, {i.Damage:F1} damage, normal {i.Normal:F2}, {(i.Point - v.Body.CenterOfMassPosition):F1} from its middle; it goes at {v.Body.Velocity:F1}, turning {v.Body.AngularVelocity:F2}");
        }
        Zone.Physics.Impact += Struck;
        for (int t = 0; t < 60 * 14; t++)
        {
            yield return 0;
            tick = t;
            deepest = MathF.Min(deepest, Clear());
            if (t % 60 == 0) GD.Print($"  {off:F0} m off, {t / 60} s: {Clear():F1} m up, {-v.Body.Velocity.Y:F1} m/s down, {v.Structure.Count} blocks, held {Zone.Held.Contains(v.Body)}, asleep {v.Body.Asleep}");
        }
        Zone.Physics.Impact -= Struck;
        fell(new Fall(first?.Speed ?? 0f, damage, first?.Damage ?? 0f, Impacts.Damage(mass, first?.Speed ?? 0f, Zone.Physics.Rules.Contacts, v.Body.Kind), strikes, blocks, v.Structure.Count, deepest, Clear(),
            v.Body.Velocity.Length() < 0.1f));
    }
}
