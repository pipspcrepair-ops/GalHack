using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Player;
using WeatherKind = Weather.Model.WeatherKind;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Crouching, on a fresh random world, through the game's own keys: hold Ctrl and the eye eases
/// down with the body, its capsule shortens at once and the walk slows; a 1.2 m passage can't be walked standing and
/// is walked crouched; under it, letting go of Ctrl doesn't stand you up (no room) until you are out
/// from under; a crouched hop is low, and the jetpack still lifts a crouched body; and in shallow
/// water a crouch goes down and stays there, steady, never setting you swimming.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/CrouchTest.tscn
/// </summary>
public partial class CrouchTest : Node
{
    const int WatchdogMinutes = 10;
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    Survivor S => _game.Survivor;
    Controls Keys => _game.Controls;
    float Z => S.WorldFeet.Z;
    float Speed => new Vector2(S.Body.InParentVelocity.X, S.Body.InParentVelocity.Z).Length();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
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


    /// <summary>Waits until a condition holds, for at most this many ticks.</summary>
    static IEnumerable<int> Until(Func<bool> done, int ticks)
    {
        for (int i = 0; i < ticks && !done(); i++) yield return 0;
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = false, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Wildlife.Frozen = true;
        // Out of the cryopod and up the bunker's stairs to the surface, on foot.
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in _drive.WalkTo(_game.PodOf(_game.Local).Front, 0.3f, 10f)) yield return x;
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;

        // A level pad with a 1.2 m passage in a bulkhead, on flat ground near the way out.
        Vector3 spot = new Playthrough(_game).FlatSpot(S.WorldFeet, 20f, span: 10f);
        foreach (int x in _drive.Wait(20)) yield return x;
        CrouchRig rig = CrouchRig.Build(_game, spot);
        S.PlaceOutside(rig.Start.ToNumerics());
        S.Yaw = 0f;
        S.Pitch = 0f;
        foreach (int x in Until(() => S.Body.OnFloor, 120)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        GD.Print($"-- the passage is {CrouchRig.Gap:F1} m high, mouth at z {rig.Near:F1}, start z {Z:F1} --");
        Check(S.Body.OnFloor && !S.Crouched && Mathf.IsEqualApprox(S.CapsuleHeight, Survivor.Height) && Mathf.IsEqualApprox(S.EyeAbove, Survivor.EyeHeight, 0.01f),
            $"on the pad, standing: capsule {S.CapsuleHeight:F2} m, eye {S.EyeAbove:F2} m");

        // ---- Holding Ctrl: the body glides down, what a shot meets and the eye as one; to the walls it is down at once -----
        var eyes = new List<float>();
        float apart = 0f, walls = 0f;
        Keys.Hold(Key.Ctrl);
        for (int i = 0; i < 45; i++)
        {
            yield return 0;
            eyes.Add(S.EyeAbove);
            apart = MathF.Max(apart, Apart());
            walls = MathF.Max(walls, S.CapsuleHeight);
        }
        bool falling = true;
        for (int i = 1; i < eyes.Count; i++) falling &= eyes[i] <= eyes[i - 1] + 1e-4f;
        Check(S.Crouched && Mathf.IsEqualApprox(S.CapsuleHeight, Survivor.CrouchHeight) && S.Body.Shape.Height == Survivor.CrouchHeight && walls == Survivor.CrouchHeight && apart < 1e-4f,
            $"Ctrl crouches: the capsule shortens at once to {S.CapsuleHeight:F2} m (the body's stuck-check shape {S.Body.Shape.Height:F2} m), and all the way down the eye, the body and what a shot meets are as far down as each other (at most {apart * 1000f:F1} mm apart)");
        Check(falling && eyes.Any(e => e > Survivor.CrouchEyeHeight + 0.15f && e < Survivor.EyeHeight - 0.15f) && Mathf.Abs(eyes[^1] - Survivor.CrouchEyeHeight) < 0.02f,
            $"the eye eases down, not in one jump: {string.Join(" ", eyes.Take(8).Select(e => e.ToString("F2")))} ... {eyes[^1]:F2} m");
        Check(_game.Local.Target.Crouched, "wildlife is told: the player's target is crouched");

        // ---- Crouch-walking is slow ------------------------------------------------------------------
        Keys.Hold(Key.W);
        foreach (int x in _drive.Wait(40)) yield return x;
        float crouchSpeed = Speed;
        Keys.Hold(Key.Shift);
        foreach (int x in _drive.Wait(20)) yield return x;
        float crouchSprint = Speed;
        Keys.ReleaseAll();
        Check(crouchSpeed > 1.8f && crouchSpeed < S.Legs.WalkSpeed * 0.6f, $"crouch-walking is slow: {crouchSpeed:F1} m/s against a walk of {S.Legs.WalkSpeed:F1}");
        Check(crouchSprint < S.Legs.WalkSpeed * 0.6f, $"and Shift doesn't sprint it ({crouchSprint:F1} m/s)");

        // ---- Standing can't get through the passage ----------------------------------------------------
        S.PlaceOutside(rig.Start.ToNumerics());
        S.Yaw = 0f;
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(!S.Crouched, "Ctrl let go: standing again, there being room");
        Keys.Hold(Key.W);
        foreach (int x in _drive.Wait(300)) yield return x;
        float stoodAt = Z;
        Keys.ReleaseAll();
        Check(stoodAt > rig.Near && Speed < 0.5f, $"walking upright into the 1.2 m passage stops at its mouth (z {stoodAt:F2}, mouth {rig.Near:F2})");

        // ---- Crouched, it goes through ----------------------------------------------------------------
        S.PlaceOutside(rig.Start.ToNumerics());
        S.Yaw = 0f;
        foreach (int x in _drive.Wait(30)) yield return x;
        Keys.Hold(Key.Ctrl);
        Keys.Hold(Key.W);
        bool crouchedAllTheWay = true;
        float lowest = 9f;
        for (int i = 0; i < 900 && Z > rig.Far - 2f; i++)
        {
            yield return 0;
            if (Z < rig.Near && Z > rig.Far) crouchedAllTheWay &= S.Crouched;
            lowest = MathF.Min(lowest, S.Body.WorldPosition.Y - rig.Top);
        }
        Check(Z < rig.Far - 1.5f && crouchedAllTheWay, $"crouched, it walks the whole passage and out the far end (z {Z:F2}, end {rig.Far:F2}); lowest feet {lowest:F2} m over the pad{(Z < rig.Far - 1.5f ? "" : $"; in the way: {InTheWay()}")}");

        // ---- Back in, then let go of Ctrl: no room to stand ----------------------------------------------
        Keys.Hold(Key.W, false);
        Keys.Hold(Key.S);
        foreach (int x in Until(() => Z > (rig.Near + rig.Far) / 2f, 600)) yield return x;
        Keys.ReleaseAll();
        foreach (int x in _drive.Wait(90)) yield return x;
        bool under = Z < rig.Near - 0.5f && Z > rig.Far + 0.5f;
        Check(under && S.Crouched && !S.CanStand() && S.EyeAbove < Survivor.CrouchEyeHeight + 0.03f && S.Body.Shape.Height == Survivor.CrouchHeight,
            $"under the lintel, Ctrl let go: still crouched, no room to stand (eye {S.EyeAbove:F2} m, z {Z:F2})");

        // ---- Out from under: it stands up -------------------------------------------------------------------
        Keys.Hold(Key.W);
        bool stillLowAtTheLip = false;
        for (int i = 0; i < 600 && S.Crouched; i++)
        {
            yield return 0;
            if (S.Crouched && Z > rig.Far - 0.1f && Z < rig.Far + 0.4f) stillLowAtTheLip = true;
        }
        float stoodUpAt = Z;
        Check(!S.Crouched && stoodUpAt < rig.Far && stillLowAtTheLip, $"walking out it stands up once it is clear of the lintel (z {stoodUpAt:F2}, far end {rig.Far:F2})");
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(Mathf.IsEqualApprox(S.CapsuleHeight, Survivor.Height) && Mathf.Abs(S.EyeAbove - Survivor.EyeHeight) < 0.02f && Speed > S.Legs.WalkSpeed * 0.8f,
            $"and the eye comes back up ({S.EyeAbove:F2} m) and the walk quickens ({Speed:F1} m/s)");
        Keys.ReleaseAll();

        // ---- Getting up: never into anything --------------------------------------------------------------------
        foreach (int x in GettingUp(rig)) yield return x;
        foreach (int x in Tapping(rig)) yield return x;

        // ---- Halfway down, it is met as high as it is drawn; and run at the passage, it gets in ------------------
        foreach (int x in MetAsDrawn(rig)) yield return x;
        foreach (int x in RunAtIt(rig)) yield return x;
        foreach (int x in FlameAndArc(rig)) yield return x;

        // ---- Hops and the jetpack from a crouch ---------------------------------------------------------------
        S.PlaceOutside(rig.Start.ToNumerics());
        S.Yaw = 0f;
        foreach (int x in _drive.Wait(60)) yield return x;
        float standHop = 0f;
        foreach (int x in Hop(h => standHop = h)) yield return x;
        Keys.Hold(Key.Ctrl);
        foreach (int x in _drive.Wait(30)) yield return x;
        float crouchHop = 0f;
        foreach (int x in Hop(h => crouchHop = h)) yield return x;
        Check(crouchHop > 0.15f && crouchHop < standHop * 0.7f, $"a hop from a crouch is a low one: {crouchHop:F2} m against {standHop:F2} m standing");
        Check(S.Crouched, "and it stays crouched through the hop");
        float y0 = S.WorldFeet.Y, peak = y0;
        Keys.Hold(Key.Space);
        for (int i = 0; i < 90; i++)
        {
            yield return 0;
            peak = MathF.Max(peak, S.WorldFeet.Y);
        }
        Keys.ReleaseAll();
        Check(peak - y0 > 3f && S.Legs.JetpackFuel < S.Legs.JetpackFuelMax, $"holding Space with Ctrl down still lights the jetpack: up {peak - y0:F1} m");
        foreach (int x in Until(() => S.Body.OnFloor, 600)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(S.Body.OnFloor && !S.Crouched && Mathf.IsEqualApprox(S.CapsuleHeight, Survivor.Height), "landed with Ctrl let go: standing, nothing stuck");

        // ---- Crouching in shallow water: down and steady, never set swimming or floated off ----------------
        GalHack.Physics.IWaterField dry = _game.Zone.Physics.Water;
        foreach (float depth in new[] { 0.6f, 0.85f, 1.05f })
        {
            _game.Zone.Physics.Water = new StillWater(rig.Top + depth);
            S.PlaceOutside(rig.Start.ToNumerics());
            foreach (int x in _drive.Wait(60)) yield return x;
            Keys.Hold(Key.Ctrl);
            foreach (int x in _drive.Wait(90)) yield return x;
            float eyeLo = float.MaxValue, eyeHi = float.MinValue, feetLo = float.MaxValue, feetHi = float.MinValue;
            bool down = true, swam = false;
            for (int i = 0; i < 120; i++)
            {
                yield return 0;
                down &= S.Crouched;
                swam |= S.Legs.Swimming;
                eyeLo = MathF.Min(eyeLo, S.EyeAbove); eyeHi = MathF.Max(eyeHi, S.EyeAbove);
                feetLo = MathF.Min(feetLo, S.WorldFeet.Y); feetHi = MathF.Max(feetHi, S.WorldFeet.Y);
            }
            Keys.ReleaseAll();
            foreach (int x in _drive.Wait(30)) yield return x;
            Check(down && !swam && eyeHi - eyeLo < 0.01f && feetHi - feetLo < 0.02f && Mathf.Abs(eyeHi - Survivor.CrouchEyeHeight) < 0.03f,
                $"crouched in {depth:F2} m of still water it stays down and steady: never swimming, the eye at {eyeLo:F2} to {eyeHi:F2} m, the feet within {(feetHi - feetLo) * 100f:F1} cm");
        }
        _game.Zone.Physics.Water = dry;
    }

    /// <summary>How far the eye and what a shot meets are from where the body's height has them, m: all are the same share of the way down.</summary>
    float Apart()
    {
        float low = (Survivor.Height - S.Tall) / (Survivor.Height - Survivor.CrouchHeight);
        float met = (S.WorldMet() - S.WorldFeet).Dot(S.WorldUp()), eye = (S.WorldEye() - S.WorldFeet).Dot(S.WorldUp());
        return MathF.Max(MathF.Abs(S.Low - low), MathF.Max(MathF.Abs(eye - Mathf.Lerp(Survivor.EyeHeight, Survivor.CrouchEyeHeight, low)),
            MathF.Abs(met - Mathf.Lerp(Survivor.EyeHeight, Survivor.CrouchEyeHeight, low))));
    }

    /// <summary>
    /// Ctrl let go with something overhead at every height a body passes on its way up, and something come overhead while it is on its way: the
    /// capsule is never in any of it, and where it can't stand it goes back down.
    /// </summary>
    IEnumerable<int> GettingUp(CrouchRig rig)
    {
        Vector3 at = rig.Start + new Vector3(-3f, 0f, 1f);
        StaticBody3D Slab(float up)
        {
            var slab = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0, Position = new Vector3(at.X, rig.Top + up + 0.1f, at.Z) };
            slab.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2f, 0.2f, 2f) } });
            _game.Zone.AddChild(slab);
            return slab;
        }
        float into = 0f;
        var stayed = new List<string>();
        bool right = true;
        foreach (float up in new[] { 1.15f, 1.3f, 1.5f, 1.75f, 1.85f })
        {
            S.PlaceOutside(at.ToNumerics());
            Keys.Hold(Key.Ctrl);
            foreach (int x in _drive.Wait(60)) yield return x;
            StaticBody3D slab = Slab(up);
            foreach (int x in _drive.Wait(3)) yield return x;
            Keys.ReleaseAll();
            for (int i = 0; i < 90; i++)
            {
                yield return 0;
                into = MathF.Max(into, S.WorldFeet.Y + S.CapsuleHeight - (rig.Top + up));
            }
            bool stands = !S.Crouched && Mathf.IsEqualApprox(S.CapsuleHeight, Survivor.Height);
            right &= stands == up > Survivor.Height + 0.03f && (stands || S.CapsuleHeight == Survivor.CrouchHeight);
            stayed.Add($"{up:F2} m {(stands ? "stands" : $"stays {S.CapsuleHeight:F2}")}");
            slab.QueueFree();
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        Check(right && into < 0.01f, $"Ctrl let go under a slab, it stands only where it can and its body is never in the slab (at most {into * 100f:F1} cm): {string.Join(", ", stayed)}");
        // On its way up as the slab comes: back down again.
        Keys.Hold(Key.Ctrl);
        foreach (int x in _drive.Wait(60)) yield return x;
        Keys.ReleaseAll();
        foreach (int x in _drive.Wait(4)) yield return x;
        float half = S.CapsuleHeight;
        StaticBody3D late = Slab(1.7f);
        float most = 0f;
        for (int i = 0; i < 90; i++) { yield return 0; most = MathF.Max(most, S.CapsuleHeight); }
        Check(half > Survivor.CrouchHeight + 0.1f && half < 1.65f && most < 1.7f && S.Crouched && S.CapsuleHeight == Survivor.CrouchHeight, $"a slab come overhead at 1.70 m as the body is {half:F2} m on its way up: it reaches {most:F2} m and goes back down to {S.CapsuleHeight:F2}");
        late.QueueFree();
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>Ctrl tapped quickly, at several paces, on the way in under the lintel and out again: the body is never in it.</summary>
    IEnumerable<int> Tapping(CrouchRig rig)
    {
        float into = -9f, tallest = 0f, deepest = rig.Near;
        int under = 0;
        foreach (int pace in new[] { 2, 5, 9, 14, 22 })
        {
            S.PlaceOutside((new Vector3(rig.Start.X, rig.Top + 0.02f, rig.Near + 1f)).ToNumerics());
            S.Yaw = 0f;
            foreach (int x in _drive.Wait(40)) yield return x;
            for (int i = 0; i < 480; i++)
            {
                Keys.Hold(Key.Ctrl, i / pace % 2 == 0);
                Keys.Hold(Key.W, i < 300);
                Keys.Hold(Key.S, i >= 300);
                yield return 0;
                if (Z > rig.Near || Z < rig.Far) continue;
                under++;
                into = MathF.Max(into, S.WorldFeet.Y + S.CapsuleHeight - (rig.Top + CrouchRig.Gap));
                tallest = MathF.Max(tallest, S.CapsuleHeight);
                deepest = MathF.Min(deepest, Z);
            }
            Keys.ReleaseAll();
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        Check(under > 100 && into < 0.02f, $"Ctrl tapped quickly in and out under the lintel, it is never up in it: {under} ticks under it, as far as {rig.Near - deepest:F1} m in, at the tallest {tallest:F2} m, {into * 100f:F1} cm into it (under 0: clear)");
    }

    /// <summary>Every tick of the way down and up, level lines just under and just over the top of what a shot meets, and the figure as it is drawn.</summary>
    IEnumerable<int> MetAsDrawn(CrouchRig rig)
    {
        Vector3 at = rig.Start + new Vector3(-3f, 0f, 1f);
        S.PlaceOutside(at.ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        bool Meets(float up)
        {
            Vector3 from = S.WorldFeet + new Vector3(-2f, up, 0f);
            return _game.Arms.Sweep(from.ToNumerics(), (from + Vector3.Right * 4f).ToNumerics(), null, 0, 1f, out var hit) && ReferenceEquals(hit.Thing, _game.Local);
        }
        // (What lies over the body's own height, standing and crouched, a shot meets as well: told, not judged.)
        int ticks = 0, between = 0, wrong = 0;
        float off = 0f, was = S.Tall;
        foreach (bool down in new[] { true, false })
        {
            Keys.Hold(Key.Ctrl, down);
            for (int i = 0; i < 50; i++)
            {
                yield return 0;
                float top = Mathf.Lerp(Survivor.EyeHeight, Survivor.CrouchEyeHeight, (Survivor.Height - S.Tall) / (Survivor.Height - Survivor.CrouchHeight)) + Survivor.MetRound;
                ticks++;
                if (S.Tall > Survivor.CrouchHeight + 0.02f && S.Tall < Survivor.Height - 0.02f) between++;
                if (!Meets(top - 0.03f) || Meets(top + 0.03f)) wrong++;
                // (Drawn a frame after its body moved: as tall as it is now or was the tick before.)
                float drawn = _game.Figure.Scale.Y * Survivor.Height;
                off = MathF.Max(off, MathF.Max(MathF.Min(was, S.Tall) - drawn, drawn - MathF.Max(was, S.Tall)));
                was = S.Tall;
            }
        }
        Keys.ReleaseAll();
        Check(between > 20 && wrong == 0 && off < 0.005f, $"on the way down and up again a level shot meets the body as high as it is just then ({ticks} ticks, {between} of them between; wrong {wrong}), and it is drawn that low ({off * 1000f:F1} mm off at most)");
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// Walked and run at the passage, crouched only just before it: the slowest it gets from the key to a metre in under the lintel, and how near
    /// the mouth the key may come for it not to be held up there (as slow as a crouched walk, not slower).
    /// </summary>
    IEnumerable<int> RunAtIt(CrouchRig rig)
    {
        foreach (bool run in new[] { false, true })
        {
            var took = new List<string>();
            bool through = true, smooth = true;
            float nearest = 9f, ran = 0f;
            foreach (float before in new[] { 1.5f, 1.2f, 1f, 0.85f, 0.7f, 0.6f, 0.5f, 0.45f })
            {
                S.PlaceOutside((rig.Start + Vector3.Back * 2f).ToNumerics());
                S.Yaw = 0f;
                foreach (int x in _drive.Wait(60)) yield return x;
                Keys.Hold(Key.Shift, run);
                Keys.Hold(Key.W);
                // (To the millimetre: the key goes down on the last tick before it would be nearer than that.)
                foreach (int x in Until(() => Z + S.Body.InParentVelocity.Z / 60f < rig.Near + before, 400)) yield return x;
                (ran, float from, float least) = (Speed, Z - rig.Near, 9f);
                Keys.Hold(Key.Ctrl);
                int ticks = 0;
                for (; ticks < 300 && Z > rig.Near - 1f; ticks++)
                {
                    yield return 0;
                    least = MathF.Min(least, Speed);
                }
                through &= Z <= rig.Near - 1f;
                smooth &= least > 2f;
                if (smooth) nearest = from;
                took.Add($"{from:F2} m: {ticks / 60f:F2} s, {least:F1} m/s");
                Keys.ReleaseAll();
            }
            Check(through && nearest < Smooth, $"{(run ? "run" : "walked")} at the passage at {ran:F1} m/s and crouched just before it, it goes in without being held up from {nearest:F2} m on (key this far before the mouth: time to a metre in, slowest): {string.Join("; ", took)}");
        }
    }

    /// <summary>How near the passage's mouth the key may come, m, for a body on the move to go in without being held up (its round is 0.35 of it).</summary>
    const float Smooth = 0.65f;

    /// <summary>A flame thrown and an arc's jump at them, over a wall a metre high and in the open, standing and crouched: only behind the wall and crouched is one out of both.</summary>
    IEnumerable<int> FlameAndArc(CrouchRig rig)
    {
        Vector3 at = rig.Start + new Vector3(-3f, 0f, 1f), from = new(at.X + 3f, rig.Top + 1.5f, at.Z);
        GalHack.Arms.WeaponDef thrower = _game.Arms.Table.Get("pressure-thrower");
        float flamed = 0f;
        void Dealt(GalHack.Arms.HitKind kind, object thing, float amount) { if (ReferenceEquals(thing, _game.Local)) flamed += amount; }
        _game.Arms.Dealt += Dealt;
        foreach (bool wall in new[] { false, true })
        {
            StaticBody3D block = null;
            if (wall)
            {
                block = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0, Position = new Vector3(at.X + 0.9f, rig.Top + 0.5f, at.Z) };
                block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1f, 1f, 2f) } });
                _game.Zone.AddChild(block);
            }
            foreach (bool low in new[] { false, true })
            {
                S.PlaceOutside(at.ToNumerics());
                Keys.Hold(Key.Ctrl, low);
                foreach (int x in _drive.Wait(60)) yield return x;
                flamed = 0f;
                _game.Arms.FireFrom(thrower, from, S.WorldFeet + Vector3.Up * 0.9f - from, 0f, this);
                bool arced = _game.Arms.Nearest(from.ToNumerics(), 7f, 0f, Array.Empty<object>(), 0, out object met, out _) && ReferenceEquals(met, _game.Local), safe = wall && low;
                Check(flamed > 0f == !safe && arced == !safe, $"{(low ? "crouched" : "standing")} {(wall ? "behind a wall a metre high" : "in the open")}, one is {(safe ? "out of" : "in")} a flame's harm and an arc's (flame {flamed:F0}, arc {(arced ? "jumps to them" : "doesn't")})");
                _game.Local.Suit.Vitals.Health = _game.Local.Suit.Sim.Data.Vitals.Health.Max;
                foreach (int x in _drive.Wait(20)) yield return x;
            }
            block?.QueueFree();
        }
        Keys.ReleaseAll();
        _game.Arms.Dealt -= Dealt;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>What solid stands just ahead of the body, -Z (when a walk stops short).</summary>
    string InTheWay()
    {
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.6f },
            Transform = new Transform3D(Basis.Identity, S.WorldFeet + new Vector3(0f, 0.6f, -0.5f)),
            CollisionMask = uint.MaxValue,
        };
        var names = new List<string>();
        foreach (var hit in _game.Zone.GetWorld3D().DirectSpaceState.IntersectShape(query, 8))
            if (hit["collider"].AsGodotObject() is Node n) names.Add(n.GetPath().ToString());
        return names.Count == 0 ? "nothing in the scene's physics" : string.Join(", ", names.Distinct());
    }

    /// <summary>A sheet of still water at one level everywhere (the shallows a crouch is tried in).</summary>
    sealed class StillWater : GalHack.Physics.IWaterField
    {
        readonly float _level;
        public StillWater(float level) => _level = level;
        public bool SurfaceAt(System.Numerics.Vector3 point, out float surface)
        {
            surface = _level;
            return true;
        }
    }

    /// <summary>Taps jump on the ground and reports how high the feet rose.</summary>
    IEnumerable<int> Hop(Action<float> height)
    {
        float y0 = S.WorldFeet.Y, peak = y0;
        Keys.Hold(Key.Space);
        yield return 0;
        Keys.Hold(Key.Space, false);
        for (int i = 0; i < 90; i++)
        {
            yield return 0;
            peak = MathF.Max(peak, S.WorldFeet.Y);
        }
        foreach (int x in Until(() => S.Body.OnFloor, 120)) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        height(peak - y0);
    }
}
