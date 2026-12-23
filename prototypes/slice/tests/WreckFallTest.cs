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
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A loose wreck falls as hard far off, where the ground has no collision, as beside its sleeper (T4.8): the same craft wrecked at the same
/// height, dropped once in each place, strikes the ground at the same speed, takes the same damage by the one impact rule, and lies on the ground.
/// And a crate knocked loose, a wreck of one block, falls as far as from a shelf or a hand and is none the worse, however it bounces and rolls.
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

    /// <summary>One fall: how fast its hit on the ground was judged, what every strike in it did together, what that speed is worth by the one rule, and how it lay after.</summary>
    record Fall(float Speed, float Damage, float Worth, int Strikes, int Blocks, int Left, float Deepest, float Clear, float Still);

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
        Vector3 far = _play.FlatSpot(_game.Start, 150f, 1.1f, span: 14f, dry: 30f);
        Fall away = null, beside = null;
        foreach (int x in Drop(far, 600f, f => away = f)) yield return x;
        // (As far off the other way: the flattest ground is the same from both sides of the start, and the second fell on the first where it lay.)
        Vector3 near = _play.FlatSpot(_game.Start * 2f - far, 6f, span: 14f, dry: 30f);
        if (near.DistanceTo(far) < 60f) throw new InvalidOperationException($"SET-UP MISS: the two wrecks would fall {near.DistanceTo(far):F0} m from each other");
        foreach (int x in Drop(near, 22f, f => beside = f)) yield return x;
        Check(beside.Strikes > 0 && away.Strikes > 0 && MathF.Abs(away.Speed - beside.Speed) < 1.5f,
            $"a wreck dropped far off strikes the ground as fast as one beside its sleeper ({away.Speed:F1} m/s, {beside.Speed:F1} beside them; {away.Strikes} and {beside.Strikes} strikes)");
        Check(away.Damage > 0f && MathF.Abs(away.Damage - beside.Damage) < 0.15f * beside.Damage,
            $"and takes the same harm ({away.Damage:F1} damage, {beside.Damage:F1} beside them; one hit at that speed is worth {away.Worth:F1} and {beside.Worth:F1}; {away.Left} of {away.Blocks} blocks left, {beside.Left} of {beside.Blocks})");
        foreach (var (where, f) in new[] { ("far off", away), ("beside them", beside) })
            Check(f.Still < 40f && f.Deepest > -0.5f && MathF.Abs(f.Clear) < 1f, $"what is left of the one {where} lies on the ground (still after {f.Still:F0} s, its lowest corner {f.Clear:F2} m over it, {f.Deepest:F2} at its deepest)");
        foreach (int x in Crates(near + Vector3.Back * 12f)) yield return x;
    }

    /// <summary>Crates cut off their posts, turned each its own way and dropped as fast as a fall may be that costs nothing, at the most the rule lets off.</summary>
    IEnumerable<int> Crates(Vector3 at)
    {
        const int many = 6;
        var crates = new List<Vessel>();
        for (int k = 0; k < many; k++)
        {
            Vector3 g = Zone.Grounds.NaturalAt(at.X + (k % 3 - 1) * 5f, at.Z + (k / 3) * 5f);
            var own = new Structure(Zone.Data.Catalogue) { Name = $"Post{k}" };
            for (int x = 0; x < 3; x++) own.Set(new Int3(x, 0, 0), Building.Make(own, Zone.Data.Catalogue.Type(x < 2 ? "iron-plated" : "container-t1")));
            own.DirtyChunks.Clear();
            Vessel post = Vessel.SpawnBase(Zone, own, (g + Vector3.Up * 0.5f).ToNumerics(), 0f);
            var before = Zone.Vessels.ToHashSet();
            for (int x = 1; x >= 0; x--) // the block that holds it first, then the stump
            {
                N.Vector3 local = StructureBridge.CellCenter(own, new Int3(x, 0, 0)) - N.Vector3.UnitZ * own.Grid.CellSize * 0.5f;
                post.Hits.Shot(new Int3(x, 0, 0), post.Body.InParentPoint(local), MathX.Rotate(post.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
                foreach (int t in _drive.Wait(2)) yield return t;
            }
            crates.AddRange(Zone.Vessels.Where(v => !before.Contains(v) && v.IsWreck && v.Structure.Count == 1));
        }
        if (crates.Count != many) throw new InvalidOperationException($"SET-UP MISS: {crates.Count} of {many} crates came loose of their posts");
        float gravity = Zone.Physics.Zone.Strength, safe = Zone.Physics.Rules.Contacts.SafeSpeed - 0.5f, high = safe * safe / (2f * gravity);
        Random rng = Rolls.From(WorldChoice.Tested.Seed);
        foreach (Vessel v in crates) // STAGING: each at the height whose fall ends just under the safe speed, turned its own way
        {
            (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (N.Vector3.Zero, N.Vector3.Zero);
            v.Body.InParentRotation = N.Quaternion.CreateFromYawPitchRoll(rng.NextSingle() * MathF.Tau, rng.NextSingle() * MathF.Tau, rng.NextSingle() * MathF.Tau);
            v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y + v.DepthBelow((x, z) => Zone.Grounds.Top(x, z)) + high };
            v.Binding.Teleport();
        }
        float[] whole = crates.Select(v => v.Structure.Blocks().Sum(b => b.block.Hp)).ToArray();
        float fastest = 0f, damage = 0f;
        int strikes = 0;
        void Struck(ImpactInfo i)
        {
            if (!crates.Any(v => v.Body == i.Body)) return;
            (fastest, strikes) = (MathF.Max(fastest, i.Speed), strikes + 1);
            damage += i.Damage;
        }
        Zone.Physics.Impact += Struck;
        foreach (int t in _drive.Wait(60 * 6)) yield return t;
        Zone.Physics.Impact -= Struck;
        int worse = crates.Where((v, k) => v.Structure.Count != 1 || v.Structure.Blocks().Sum(b => b.block.Hp) < whole[k]).Count();
        Check(strikes >= many && fastest > safe - 2f && damage == 0f && worse == 0,
            $"a crate knocked loose falls {high:F1} m and is none the worse ({many} crates, {strikes} strikes, the fastest {fastest:F1} m/s, {damage:F3} damage; {worse} of them the worse for it)");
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
        (v.Body.InParentRotation, v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (N.Quaternion.Identity, N.Vector3.Zero, N.Vector3.Zero);
        v.Body.InParentPosition = v.Body.InParentPosition with { X = at.X, Z = at.Z };
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y - Clear() + High };
        v.Binding.Teleport();
        float speed = 0f, damage = 0f, deepest = 0f, mass = v.Body.Mass;
        int strikes = 0, blocks = v.Structure.Count, tick = 0;
        void Struck(ImpactInfo i)
        {
            if (i.Other != null && (i.Body == v.Body || i.Other == v.Body))
            {
                Body other = i.Body == v.Body ? i.Other : i.Body;
                GD.Print($"  tick {tick}: it met {other.Label} ({other.Kind}, {other.Mass:F0} kg, {other.Motion}) at {i.Speed:F1} m/s, {i.Damage:F1} damage, {Clear():F1} m up");
            }
            if (i.Body != v.Body || i.Other != null) return;
            speed = MathF.Max(speed, i.Speed);
            damage += i.Damage;
            strikes++;
            GD.Print($"  strike {strikes}, tick {tick}: {i.Speed:F1} m/s on {i.Surface}, {i.Damage:F1} damage, normal {i.Normal:F2}, {(i.Point - v.Body.InParentCenterOfMass):F1} from its middle; it goes at {v.Body.InParentVelocity:F1}, turning {v.Body.InParentAngularVelocity:F2}");
        }
        Zone.Physics.Impact += Struck;
        // (14 s at least; then till it is still, as one can roll on a good way after it has struck. One that isn't by 40 s fails.)
        for (int t = 0; t < 60 * 14 || t < 60 * 40 && v.Body.InParentVelocity.Length() >= 0.1f; t++)
        {
            yield return 0;
            tick = t;
            deepest = MathF.Min(deepest, Clear());
            if (t % 60 == 0) GD.Print($"  {off:F0} m off, {t / 60} s: {Clear():F1} m up, {-v.Body.InParentVelocity.Y:F1} m/s down, {v.Body.InParentVelocity.Length():F1} in all, {v.Structure.Count} blocks, held {Zone.Held.Contains(v.Body)}, asleep {v.Body.Asleep}");
        }
        Zone.Physics.Impact -= Struck;
        fell(new Fall(speed, damage, Impacts.Damage(mass, speed, Zone.Physics.Rules.Contacts, v.Body.Kind), strikes, blocks, v.Structure.Count, deepest, Clear(),
            v.Body.InParentVelocity.Length() < 0.1f ? (tick + 1) / 60f : float.PositiveInfinity));
    }
}
