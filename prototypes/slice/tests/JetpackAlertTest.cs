using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Surface;
using SurvivalVitals.Model;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The jetpack, and the suit's warnings coming before harm. On a fresh world, the sleeper stood on flat open ground (the trees
/// round it felled, printed), weather calm and creatures held still (printed). Rising is never a fall: lifting off on the
/// jetpack, or thrown up 20 m/s by a blow, raises no fall alert on the way up; coming down from the blow fast, the alert shows
/// before the landing hurts. An empty pack with Space held never reads below nothing and doesn't stutter, a held Space jumps
/// once, a spent pack stays off until it has taken a little back, and left alone it fills. A hunter provoked 8 m off (set
/// down, printed): THREAT on the visor before its bite. And over the whole run, every loss of health comes after its warning.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/JetpackAlertTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class JetpackAlertTest : FocusScene
{
    /// <summary>How hard a blow throws the sleeper up, m/s: past the fall alert's speed, so a rise counted as a fall would show, and past a player's safe landing (15.5), so the way down hurts.</summary>
    const float Thrown = 20f;
    protected override double WatchdogMinutes => 6;

    Game.Game _game;
    Driver Drive => Play.Drive;
    readonly List<string> _unwarned = new();
    double _lastHealth = -1, _fallShown = double.MinValue;

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        if (_game != null && IsInstanceValid(_game) && _game.Suit is { } suit) WatchVitals(suit);
    }

    /// <summary>Every tick: any health lost must follow a warning of its kind on an earlier tick.</summary>
    void WatchVitals(Suit suit)
    {
        double now = suit.Vitals.Health;
        if (_lastHealth >= 0 && now < _lastHealth - 1e-6)
        {
            double t = suit.Sim.Time;
            Alert harm = suit.Last.Harm;
            bool warned = harm == Alert.None
                ? _game.Visor.ThreatShowing || t - _fallShown < 1.0 // a blow on the visor, or the landing of a fall the suit was warning of
                : Enum.GetValues<Alert>().Where(a => a != Alert.None && (harm & a) != 0).All(a => suit.WarnedAt.TryGetValue(a, out double at) && at < t);
            if (!warned) _unwarned.Add($"{_lastHealth - now:F1} health at {t:F1} s ({harm})");
        }
        _lastHealth = now;
        if ((suit.Last.Warnings & Alert.Fall) != 0) _fallShown = suit.Sim.Time; // (after the check: a warning on an earlier tick)
    }

    double BodyHarm() => _game.Suit.Lost.GetValueOrDefault(DamageKind.Hit) + _game.Suit.Lost.GetValueOrDefault(DamageKind.Fall);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Vector3 site = WildSpot(120f, 12f);
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, site, 14f)} trees and boulders felled round the spot)");
        foreach (int x in StandAt(_game, site)) yield return x;
        foreach (int x in Rising()) yield return x;
        foreach (int x in EmptyPack()) yield return x;
        foreach (int x in Hunter()) yield return x;
        foreach (int x in GodMode()) yield return x;
        Check(_unwarned.Count == 0, _unwarned.Count == 0
            ? $"every loss of health in the run came after its warning ({_game.Suit.TotalLost:F0} health lost in all)"
            : $"health was lost without a warning first: {string.Join("; ", _unwarned.Take(5))}");
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>Up on the jetpack, then thrown up by a blow: no fall alert while rising; the blow's way down warns before it lands.</summary>
    IEnumerable<int> Rising()
    {
        var legs = _game.Survivor.Legs;
        Alert Warnings() => _game.Suit.Last.Warnings;
        float up = 0f;
        bool warnedRising = false;
        void Watch()
        {
            float vy = _game.Survivor.Body.InParentVelocity.Y;
            up = MathF.Max(up, vy);
            if (vy > 0.5f && (Warnings() & Alert.Fall) != 0) warnedRising = true;
        }
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 60 && !_game.Suit.Dead; i++) { yield return 0; Watch(); }
        _game.Controls.Hold(Key.Space, false);
        float jetted = up;
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 10)) yield return x;
        foreach (int x in Play.WaitFor(() => legs.JetpackFuel >= legs.JetpackFuelMax, 12)) yield return x;

        // A blow throws the sleeper up (the game's own knock, set up here): faster than the safe landing speed, both ways.
        double safe = _game.Suit.Sim.Data.Vitals.Fall.SafeSpeed, harm = BodyHarm();
        up = 0f;
        _game.Survivor.Knock(Vector3.Up * Thrown);
        int alertAt = -1, hurtAt = -1, landed = 0;
        for (int i = 0; i < 600 && landed < 10 && !_game.Suit.Dead; i++)
        {
            yield return 0;
            Watch();
            if (alertAt < 0 && (Warnings() & Alert.Fall) != 0) alertAt = i;
            if (hurtAt < 0 && BodyHarm() > harm) hurtAt = i;
            if (i > 30 && _game.Survivor.Body.OnFloor) landed++;
        }
        Check(!warnedRising && jetted > 2f && up > safe,
            $"rising is never a fall: lifted off on the jetpack ({jetted:F1} m/s up) and thrown up by a blow ({up:F1} m/s, past the safe {safe:F0}), no fall alert on the way up");
        Check(alertAt >= 0 && hurtAt > alertAt,
            $"coming down from the blow, the fall alert shows ({(alertAt < 0 ? "never" : $"{alertAt / 60f:F2} s in")}) before the landing hurts ({(hurtAt < 0 ? "no harm" : $"{hurtAt / 60f:F2} s in, {BodyHarm() - harm:F0} health")})");
        foreach (int x in Drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// An empty pack with Space held: fuel never dips below nothing, the pack doesn't stutter on and off a tick at a time, the held
    /// Space jumps once (landing with it held stands, never hops), and the pack fills again underfoot while held. Spent again, it
    /// stays off until it has taken a little back on the ground; left alone, it fills.
    /// </summary>
    IEnumerable<int> EmptyPack()
    {
        var legs = _game.Survivor.Legs;
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 10)) yield return x;
        legs.JetpackFuel = 0.02f;
        float lowest = legs.JetpackFuel, prev = legs.JetpackFuel, atFire = -1f;
        int bursts = 0, firingTicks = 0, airTicks = 0, jumps = 0;
        bool wasFiring = false, readsZero = true;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 300 && !_game.Suit.Dead; i++)
        {
            yield return 0;
            lowest = MathF.Min(lowest, legs.JetpackFuel);
            // Underfoot it fills on the ground until the jump lifts it off: the burst is whatever it held when it first fired.
            if (legs.JetpackFiring) { firingTicks++; if (!wasFiring) bursts++; if (atFire < 0f) atFire = prev; }
            prev = legs.JetpackFuel;
            wasFiring = legs.JetpackFiring;
            if (legs.Jumped) jumps++;
            if (legs.JetpackSpent && legs.JetpackFuel < 0.005f) readsZero &= string.Format("{0:0.00}", MathF.Max(0f, legs.JetpackFuel)) == "0.00";
            if (!_game.Survivor.Body.OnFloor) airTicks++;
        }
        float refilled = legs.JetpackFuel;
        _game.Controls.Hold(Key.Space, false);
        float tick = 1f / Engine.PhysicsTicksPerSecond;
        int held = atFire < 0f ? 0 : (int)MathF.Ceiling(atFire / tick - 0.01f);
        Check(lowest >= 0f && atFire < 3f * tick && firingTicks <= held && bursts <= 1 && readsZero,
            $"an empty pack with Space held 5 s: fuel never below zero ({lowest:0.000}), it fired {firingTicks} ticks in {bursts} burst on the {atFire:0.000} s it held, then stayed off, the spent pack reading 0.00, never -0.00");
        Check(jumps == 1 && refilled > legs.JetpackFuelMax - 0.5f,
            $"and the held Space jumped once ({jumps} jumps, {airTicks} airborne ticks): landed, the sleeper stands, the pack filling again underfoot with Space still held ({refilled:0.00} s)");
        // Spent again: it stays off until it has taken a little back on the ground.
        legs.JetpackFuel = 0.02f;
        foreach (int x in Drive.Tap(Key.Space)) yield return x;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 20; i++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 10)) yield return x;
        foreach (int x in Drive.Wait(12)) yield return x; // 0.2 s on the ground: not yet enough
        bool stillOff = true;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 30; i++)
        {
            yield return 0;
            stillOff &= !legs.JetpackFiring;
        }
        _game.Controls.Hold(Key.Space, false);
        Check(legs.JetpackFuel < legs.JetpackMinRefill && legs.JetpackSpent && stillOff, $"a spent pack stays off until it has taken back {legs.JetpackMinRefill:0.0} s of fuel (has {legs.JetpackFuel:0.00})");
        foreach (int x in Play.WaitFor(() => legs.JetpackFuel >= legs.JetpackFuelMax, 12)) yield return x;
        Check(!legs.JetpackSpent && legs.JetpackFuel >= legs.JetpackFuelMax, "left alone on the ground it fills again and is ready");
    }

    /// <summary>
    /// God mode (U1, for scenes whose subject is not the body), the one case here with it on: the same blow's way down, and the time
    /// it takes, cost the sleeper no health, no food and no oxygen, and what it spared is kept for the scene to tell. Off again after.
    /// </summary>
    IEnumerable<int> GodMode()
    {
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 10)) yield return x;
        Vitals v = _game.Suit.Vitals;
        bool offFirst = !v.Spared;
        Harness.Spare(_game, "JetpackAlertTest's god-mode case only: the blow's way down again");
        double health = v.Health, food = v.Food, o2 = v.Oxygen, lost = _game.Suit.TotalLost, spared = v.SparedHarm.Values.Sum();
        _game.Survivor.Knock(Vector3.Up * Thrown);
        int landed = 0;
        for (int i = 0; i < 600 && landed < 10; i++)
        {
            yield return 0;
            if (i > 30 && _game.Survivor.Body.OnFloor) landed++;
        }
        foreach (int x in Drive.Wait(120)) yield return x;
        double sparedNow = v.SparedHarm.Values.Sum() - spared;
        Check(offFirst && !_game.Suit.Dead && v.Health == health && v.Food == food && v.Oxygen >= o2 && _game.Suit.TotalLost == lost && sparedNow > 0,
            $"with god mode on, a blow's way down takes nothing from the sleeper and they need nothing (off until the scene turned it on: {offFirst}): health {health:F0} to {v.Health:F0}, food {food:F2} to {v.Food:F2}, oxygen {o2:F1} to {v.Oxygen:F1}, {_game.Suit.TotalLost - lost:F1} lost; {sparedNow:F0} health of harm spared and kept ({string.Join(", ", v.SparedHarm.Select(k => $"{k.Key} {k.Value:F0}"))}), {v.SparedFood:F3} food");
        Harness.Spare(_game, "JetpackAlertTest's god-mode case done", false);
    }

    /// <summary>A hunter of the world's own, provoked 8 m off (set down, printed): THREAT on the visor before its bite lands.</summary>
    IEnumerable<int> Hunter()
    {
        WildlifePatch w = _game.Zone.Wildlife;
        Species hunter = w.Fauna.Species.FirstOrDefault(s => s.Behaviour == Behaviour.Predator && !s.Flies)
                         ?? w.Fauna.Species.FirstOrDefault(s => s.Behaviour == Behaviour.PackHunter && !s.Flies)
                         ?? w.Fauna.Species.FirstOrDefault(s => s.Attack != null && !s.Flies);
        if (hunter == null) { new Wanted("walking hunter in the world's fauna").Lacked(World.ToString()); yield break; }
        foreach (int x in WildlifeHere(_game)) yield return x;
        Creature g = SpawnNear(w, hunter, _game.Survivor.WorldFeet, 8f);
        if (g == null) { Fail($"a {hunter.CommonName} set down 8 m from the sleeper"); yield break; }
        g.ProvokedBy = _game.Local.Target;
        g.ProvokedAt = w.Sim.Time;
        GD.Print($"  (set-up: a {hunter.CommonName} set down 8 m off, provoked; creatures let go)");
        w.Frozen = false;
        double threatAt = -1, hurtAt = -1, health = _game.Suit.Vitals.Health, bitten = BodyHarm();
        for (int i = 0; i < 60 * 25 && hurtAt < 0; i++)
        {
            if (threatAt < 0 && _game.Visor.ThreatShowing) threatAt = i;
            if (BodyHarm() > bitten) hurtAt = i; // the climate can wear at you all the while: only a blow counts
            yield return 0;
        }
        w.Frozen = true;
        if (!g.Dead) w.Sim.Kill(g, _game.Local.Target);
        Check(threatAt >= 0 && hurtAt > threatAt,
            $"a {hunter.CommonName}'s attack: THREAT on the visor {(threatAt < 0 ? "never" : $"at {threatAt / 60.0:F1} s")}, its bite {(hurtAt < 0 ? "never in 25 s" : $"at {hurtAt / 60.0:F1} s, {health - _game.Suit.Vitals.Health:F0} health")}");
    }
}
