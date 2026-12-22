using System;

namespace SurvivalVitals.Model;

/// <summary>
/// What one tick of breathing came to: the air can be breathed unaided, there is breath (that air, or carried air through a seal),
/// carried air is low, and held breath has run out with nothing to breathe (suffocation's harm).
/// </summary>
public readonly record struct Breathing(bool AirOk, bool Breathes, bool Low, bool Suffocating);

/// <summary>
/// One breather for everyone who breathes (root-fix T2.3): breath held, the air carried and suffocation, by vitals.json's oxygen rules.
/// How much air it carries is its worn gear's, given each tick: a sleeper's suit has a tank to top up (<see cref="Loadout.OxygenCapacity"/>),
/// a person's rebreather or suit an endless supply (owner, 29 Nov: no NPC dies of empty air; +∞ holds, and never runs down), a bare body
/// none. It breathes the air it is in: a room's (a sealed volume, <see cref="Exposure.Volume"/>, tops its carried air up) or the
/// world's. Sleepers breathe through it (<see cref="Vitals"/>); people and creatures are wired to it in F2.
/// </summary>
public class Breather
{
    readonly OxygenRules _o;

    /// <summary>The air carried now (a suit's tank), up to what the gear holds.</summary>
    public double Oxygen;

    /// <summary>Seconds of held breath left: with nothing to breathe it runs out, then suffocation starts.</summary>
    public double Breath;

    public Breather(OxygenRules rules, double holds)
    {
        _o = rules;
        Oxygen = holds;
        Breath = rules.HoldBreathSeconds;
    }

    /// <summary>
    /// How short of breath it is in this air, 0 to 1: none in a room's air, nor sealed with carried air left; else the air's own
    /// (<see cref="OxygenRules.Shortness"/>, <paramref name="hardAir"/> its heat or cold, <see cref="TemperatureRules.HardToBreathe"/>).
    /// </summary>
    public double Shortness(Exposure env, double hardAir, bool sealedOn) =>
        env.Volume != null || sealedOn && Oxygen > 0 ? 0 : _o.Shortness(env.OxygenPercent, env.Toxic, hardAir);

    /// <summary>
    /// Carried air per second while sealed: the full rate times how short of breath the air outside would leave it, which the seal
    /// spares it (DESIGN: at the cost of carried air). Free air costs nothing, thin air less than none, and air that can't be breathed
    /// at all (none, toxic, under the floor, too hot or cold) the full rate.
    /// </summary>
    public double OxygenDrainPerSecond(Exposure env, double hardAir, double use) =>
        _o.DrainPerSecond * _o.Shortness(env.OxygenPercent, env.Toxic, hardAir) * use;

    /// <summary>
    /// One tick: the carried air kept to what the gear <paramref name="holds"/>, refilled by any air breathed freely, a room's or the
    /// world's, faster the better it is (<see cref="OxygenRules.RefillShare"/>), spent while <paramref name="sealedOn"/> (a helmet, a
    /// mask) in air it can't breathe freely; with nothing to breathe the breath is held,
    /// then runs out (<see cref="Breathing.Suffocating"/>).
    /// </summary>
    public Breathing Breathe(double dt, Exposure env, double hardAir, double holds, bool sealedOn, double use)
    {
        Oxygen = Math.Min(Oxygen, holds); // what it holds shrinks when an oxygen booster comes off
        bool room = env.Volume != null;
        bool airOk = room || _o.Breathable(env.OxygenPercent, env.Toxic, hardAir);
        Oxygen = Math.Min(holds, Oxygen + _o.RefillPerSecond * _o.RefillShare(env.OxygenPercent, env.Toxic, hardAir) * dt);
        if (!room && sealedOn) Oxygen = Math.Max(0, Oxygen - OxygenDrainPerSecond(env, hardAir, use) * dt);
        bool breathing = airOk || sealedOn && Oxygen > 0;
        Breath = breathing ? Math.Min(_o.HoldBreathSeconds, Breath + _o.HoldBreathSeconds * dt) : Math.Max(0, Breath - dt);
        return new Breathing(airOk, breathing, sealedOn && !airOk && Oxygen < _o.WarnBelow * holds, !breathing && Breath <= 0);
    }
}
