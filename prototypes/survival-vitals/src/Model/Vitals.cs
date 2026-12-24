using System;
using System.Collections.Generic;
using System.Linq;

namespace SurvivalVitals.Model;

public enum Pace { Idle, Walk, Run, Sprint }

/// <summary>
/// What the body is doing this tick. The scene fills it from input; tests script it.
/// <paramref name="FallSpeed"/> is the downward speed while airborne (0 on the ground).
/// </summary>
public readonly record struct Activity(Pace Pace, bool Mining = false, double FallSpeed = 0);

/// <summary>One flag per thing the visor can flash.</summary>
[Flags]
public enum Alert
{
    None = 0,
    Health = 1 << 0,
    Food = 1 << 1,
    Stamina = 1 << 2,
    Oxygen = 1 << 3,      // suit oxygen running low while you need it
    Breath = 1 << 4,      // nothing to breathe: holding your breath
    Cold = 1 << 5,
    Heat = 1 << 6,
    Radiation = 1 << 7,
    Fall = 1 << 8,        // falling faster than a safe landing
    Lava = 1 << 9,        // close to a lava pool
}

/// <summary>
/// Every way a body loses health. Harm is only ever health loss, and it stops as soon as its
/// cause stops: there are no lingering conditions to treat.
/// </summary>
public enum DamageKind { Hit, Fall, Starvation, Suffocation, Cold, Heat, Radiation, Lava, Debug }

/// <summary>What the worn gear means for the body this tick.</summary>
public readonly record struct GearState(bool HasSuit, bool HelmetOn, double OxygenCapacity, Modifiers Mods);

public sealed class TickReport
{
    /// <summary>Vitals flashing on the visor. Always includes everything in <see cref="Harm"/>.</summary>
    public Alert Warnings;
    /// <summary>Causes costing health right now.</summary>
    public Alert Harm;
    /// <summary>Health lost this tick.</summary>
    public double Damage;
    public Exposure Exposure;
    public Pace Pace;
}

/// <summary>
/// The body: health, food, stamina, body temperature and radiation, with every rate and threshold
/// from vitals.json; it breathes as the one <see cref="Breather"/> does (suit oxygen and held breath).
///
/// Exposure vitals (temperature, radiation, breath) lag behind the environment on purpose:
/// the lag is the warning. A vital crosses its warning line, the visor flashes, and only some
/// seconds later does it cross the line where health starts to drain. Health only drains while
/// the cause is still there, so stepping out of a hazard stops harm on the very next tick.
/// </summary>
public sealed class Vitals : Breather
{
    readonly VitalsRules _r;

    public double Health, Food, Stamina, BodyTemperature, Radiation;

    /// <summary>Ran stamina dry: no running until it is back to <c>runAgainAt</c>.</summary>
    public bool Winded { get; private set; }

    public DamageKind LastDamage { get; private set; }

    /// <summary>
    /// God mode, for tests only (U1; owner, 21 Dec: "God mod"): the body takes no harm and needs nothing. Every harm comes through
    /// <see cref="Damage"/> and every need through <see cref="Tick"/> (food) and <see cref="Breather.Breathe"/> (the suit's oxygen),
    /// so this one switch spares them all. What it spared is kept (<see cref="SparedHarm"/>, <see cref="SparedFood"/>,
    /// <see cref="WouldHaveDied"/>), so a scene can still say what the world would have done to the body. Off unless a test scene's
    /// set-up turns it on (Slice.Tests.Harness.Spare, which refuses a game being played); never saved.
    /// </summary>
    public bool Spared;

    /// <summary>The harm god mode spared the body, by its kind.</summary>
    public readonly Dictionary<DamageKind, double> SparedHarm = new();

    /// <summary>The food god mode spared the body.</summary>
    public double SparedFood;

    /// <summary>Health less the harm spared: what the body would have had without god mode.</summary>
    public double WouldBeHealth => Health - SparedHarm.Values.Sum();

    /// <summary>The harm that, spared, would have killed the body (null: none yet), and when it would have.</summary>
    public DamageKind? WouldHaveDied { get; private set; }
    public event Action<DamageKind> WouldHaveDiedOf;

    /// <summary>Harm god mode spares: kept, and the harm that would have killed the body told once.</summary>
    void Spare(double amount, DamageKind kind)
    {
        SparedHarm[kind] = SparedHarm.GetValueOrDefault(kind) + amount;
        if (WouldHaveDied != null || WouldBeHealth > 0) return;
        WouldHaveDied = kind;
        WouldHaveDiedOf?.Invoke(kind);
    }

    bool _fallWarned;

    public Vitals(VitalsRules rules, double oxygenCapacity) : base(rules.Oxygen, oxygenCapacity)
    {
        _r = rules;
        Health = rules.Health.Max;
        Food = rules.Food.Max;
        Stamina = rules.Stamina.Max;
        BodyTemperature = rules.Temperature.Normal;
    }

    public bool CanRun => !Winded && Stamina > 0;
    public bool Starving => Food <= 0;
    public bool Dead => Health <= 0;

    /// <summary>Food per second at this pace, mining or not, with the suit's hunger multiplier.</summary>
    public double FoodDrainPerSecond(Pace pace, bool mining, Modifiers mods) =>
        _r.Food.DrainPerMinute / 60.0 * _r.Food.Pace.For(pace) * (mining ? _r.Food.MiningMultiplier : 1) * mods.Hunger;

    public TickReport Tick(double dt, Activity act, Exposure env, GearState gear)
    {
        var report = new TickReport { Exposure = env };
        if (Dead) return report;
        Modifiers m = gear.Mods;
        Pace pace = act.Pace >= Pace.Run && !CanRun ? Pace.Walk : act.Pace;
        report.Pace = pace;

        // Food: always draining, faster when working hard (in god mode, kept as spared).
        double eaten = FoodDrainPerSecond(pace, act.Mining, m) * dt;
        if (Spared) SparedFood += eaten;
        else Food = Math.Max(0, Food - eaten);

        // Body temperature settles toward a point set by how much felt cold or heat the suit
        // can't handle, slowly, faster the further past comfort, and recovers quickly once that is gone.
        TemperatureRules t = _r.Temperature;
        double cold = Math.Max(0, t.AmbientComfort.Low - env.Temperature - m.ColdProtection);
        double heat = Math.Max(0, env.Temperature - t.AmbientComfort.High - m.HeatProtection);
        double target = Math.Clamp(t.Normal + (heat - cold) * t.BodyDegreesPerDegree, t.Normal - 8, t.Normal + 8);
        bool worsening = target != t.Normal && Math.Sign(target - BodyTemperature) == Math.Sign(target - t.Normal);
        double drift = t.DriftPerSecond * (1 + Math.Max(cold, heat) / 20); // the harsher the air, the sooner it tells
        BodyTemperature = MoveToward(BodyTemperature, target, (worsening ? drift : t.RecoverPerSecond) * dt);

        // Breathing thin air unaided, below the free-breathing figure, leaves you short of breath, the more the thinner it is down to
        // the floor, and very cold or hot air adds to it; a room's air, or a sealed helmet with oxygen in it, ends it.
        double hard = t.HardToBreathe(env.Temperature);
        double shortness = Shortness(env, hard, gear.HelmetOn);

        // Stamina: running costs it, resting restores it (fastest standing still), heat saps it. Short of breath, it comes back
        // slower and goes faster, in step.
        StaminaRules s = _r.Stamina;
        double staminaRate = pace switch
        {
            Pace.Idle => s.RestIdlePerSecond,
            Pace.Walk => s.RestWalkPerSecond,
            Pace.Run => -s.RunDrainPerSecond * m.StaminaUse,
            _ => -s.SprintDrainPerSecond * m.StaminaUse,
        };
        staminaRate *= staminaRate > 0 ? 1 - shortness : 1 + shortness;
        Stamina = Math.Clamp(Stamina + (staminaRate - heat * s.HeatDrainPerDegree) * dt, 0, s.Max);
        if (Stamina <= 0) Winded = true;
        else if (Winded && Stamina >= s.RunAgainAt) Winded = false;

        // Oxygen: the suit's tank, spent with the helmet sealed in step with the shortness it spares you, topped up in any
        // breathable room or cockpit. With nothing to breathe you hold your breath first.
        Breathing breath = Breathe(dt, env, hard, gear.OxygenCapacity, gear.HelmetOn, Spared ? 0 : m.OxygenUse);

        // Radiation: the body's dose follows the shielded ambient level at a capped rate.
        RadiationRules r = _r.Radiation;
        double ambientRad = env.Radiation * (1 - m.RadiationShielding);
        Radiation = MoveToward(Radiation, ambientRad, (ambientRad > Radiation ? r.RisePerSecond : r.ClearPerSecond) * dt);

        // ---- Warnings, then harm -----------------------------------------------------------
        Alert warn = Alert.None, harm = Alert.None;
        double damage = 0;
        void Hurt(Alert why, DamageKind kind, double amount)
        {
            harm |= why;
            damage += Damage(amount, kind, m);
        }

        if (Food < _r.Food.WarnBelow * _r.Food.Max) warn |= Alert.Food;
        if (Food <= 0) Hurt(Alert.Food, DamageKind.Starvation, _r.Food.StarvingDamagePerSecond * dt);

        if (Stamina < s.WarnBelow * s.Max) warn |= Alert.Stamina;

        if (breath.Low) warn |= Alert.Oxygen;
        if (!breath.Breathes) warn |= Alert.Breath;
        if (breath.Suffocating) Hurt(Alert.Breath, DamageKind.Suffocation, _r.Oxygen.SuffocationDamagePerSecond * dt);

        if (BodyTemperature < t.WarnBand.Low) warn |= Alert.Cold;
        if (BodyTemperature > t.WarnBand.High) warn |= Alert.Heat;
        if (cold > 0 && BodyTemperature < t.ComfortBand.Low)
            Hurt(Alert.Cold, DamageKind.Cold, (t.DamagePerSecond + t.DamagePerDegree * cold) * dt);
        if (heat > 0 && BodyTemperature > t.ComfortBand.High)
            Hurt(Alert.Heat, DamageKind.Heat, (t.DamagePerSecond + t.DamagePerDegree * heat) * dt);

        if (Radiation > r.WarnAbove) warn |= Alert.Radiation;
        if (Radiation > r.DamageAbove && ambientRad > r.DamageAbove)
            Hurt(Alert.Radiation, DamageKind.Radiation, (r.DamagePerSecond + r.DamagePerRad * (Radiation - r.DamageAbove)) * dt);

        if (env.LavaMetres <= _r.Lava.WarnMetres) warn |= Alert.Lava;
        if (env.LavaMetres <= 0) Hurt(Alert.Lava, DamageKind.Lava, _r.Lava.DamagePerSecond * dt);
        else if (env.LavaMetres <= _r.Lava.BesideMetres) Hurt(Alert.Lava, DamageKind.Lava, _r.Lava.BesideDamagePerSecond * dt);

        _fallWarned = act.FallSpeed > _r.Fall.SafeSpeed;
        if (_fallWarned) warn |= Alert.Fall;

        if (Health < _r.Health.WarnBelow * _r.Health.Max) warn |= Alert.Health;

        report.Warnings = warn | harm;
        report.Harm = harm;
        report.Damage = damage;
        return report;
    }

    /// <summary>
    /// Landing. Only a fall the visor was already flashing for can hurt, so no fall is ever
    /// silent. Returns the health lost.
    /// </summary>
    public double Land(double speed, Modifiers mods)
    {
        bool warned = _fallWarned;
        _fallWarned = false;
        if (!warned || speed <= _r.Fall.SafeSpeed) return 0;
        return Damage((speed - _r.Fall.SafeSpeed) * _r.Fall.DamagePerMetrePerSecond, DamageKind.Fall, mods);
    }

    /// <summary>Applies one damage event: armor softens hits and falls. Returns the health lost.</summary>
    public double Damage(double amount, DamageKind kind, Modifiers mods)
    {
        if (amount <= 0 || Dead) return 0;
        if (kind is DamageKind.Hit or DamageKind.Fall) amount *= 1 - mods.Armor;
        if (kind is DamageKind.Fall) amount *= mods.FallDamage;
        if (Spared)
        {
            Spare(amount, kind);
            return 0;
        }
        amount = Math.Min(amount, Health);
        Health -= amount;
        LastDamage = kind;
        return amount;
    }

    /// <summary>Restores health. Healing doesn't work while starving; returns the health gained.</summary>
    public double Heal(double amount)
    {
        if (Starving || Dead) return 0;
        double before = Health;
        Health = Math.Min(_r.Health.Max, Health + amount);
        return Health - before;
    }

    /// <summary>Washes the body's radiation off, all of it at once; where it is still radiated it climbs again from nothing.</summary>
    public void Cleanse() => Radiation = 0;

    /// <summary>Clears every exposure the body carries: what healing does besides health.</summary>
    public void Normalise()
    {
        BodyTemperature = _r.Temperature.Normal;
        Radiation = 0;
        Breath = _r.Oxygen.HoldBreathSeconds;
    }

    /// <summary>Back on your feet: full health and no death spiral, with at least some food.</summary>
    public void ResetForRespawn(double oxygenCapacity)
    {
        Health = _r.Health.Max;
        Food = Math.Max(Food, _r.Death.RespawnFoodFloor * _r.Food.Max);
        Stamina = _r.Stamina.Max;
        Winded = false;
        Oxygen = oxygenCapacity;
        Normalise();
    }

    /// <summary>For the K key: death on demand, to test death and respawn.</summary>
    public void Kill()
    {
        Health = 0;
        LastDamage = DamageKind.Debug;
    }

    static double MoveToward(double from, double to, double step) =>
        Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
}
