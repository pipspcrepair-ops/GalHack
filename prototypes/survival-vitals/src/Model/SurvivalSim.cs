using System;
using System.Globalization;
using System.Text;

namespace SurvivalVitals.Model;

public sealed class Survivor
{
    public Vitals Vitals;
    public readonly Loadout Gear = new();
    public Pos Position;
    public bool Dead;
    public string DeathCause;
    public Pos DeathPosition;
}

/// <summary>
/// One body surviving: its vitals and the gear it wears, and nothing else (root-fix T2.3: the survival sim keeps only vitals). What it
/// carries is the game's pack, and the things it uses (a replicator, a bag) are the world's: an action that needs one is given it.
/// The scene sets the body's position and activity each physics tick and calls the actions below; tests drive exactly the same calls
/// without any scene at all.
/// </summary>
public sealed class SurvivalSim
{
    public readonly SurvivalData Data;
    public readonly Planet Planet;
    public readonly int Seed;
    public double Time;

    public readonly Survivor Player = new();

    /// <summary>Things that happened on their own (helmet sealed, death), for the visor.</summary>
    public readonly System.Collections.Generic.List<string> Events = new();
    public TickReport Last = new();

    /// <summary>
    /// The suit wants air plugged in (vitals.json autoBottle): the helmet is on in air it can't breathe and suit oxygen is under its
    /// warning line. Whoever holds the pack plugs in what it carries; the sim keeps no stock of its own.
    /// </summary>
    public bool WantsAir { get; private set; }

    bool _airOkBefore = true;

    VitalsRules Rules => Data.Vitals;

    public SurvivalSim(SurvivalData data, int seed)
    {
        Data = data;
        Seed = seed;
        Planet = new Planet(data.Planet, seed);
        StartData start = data.Planet.Start;
        if (start.Suit != null) Player.Gear.Suit = new SuitItem { Kind = start.Suit };
        Player.Vitals = new Vitals(Rules, OxygenCapacity) { Food = start.Food * Rules.Food.Max };
        Player.Position = start.Position;
    }

    // ---- State the scene and HUD read ----------------------------------------------------

    public Modifiers Mods => Player.Gear.Total(Data.Armor);
    public double OxygenCapacity => Player.Gear.OxygenCapacity(Data.Armor, Rules.Oxygen);
    public GearState Gear => new(Player.Gear.HasSuit, Player.Gear.HelmetOn, OxygenCapacity, Mods);
    public Exposure Here => Environment?.Invoke(Player.Position, Time) ?? Planet.Sample(Player.Position, Time);

    /// <summary>
    /// Optional: where the exposure comes from instead of the data file's planet (a game with its
    /// own generated world, climate and weather). Same contract: a pure function of place and time.
    /// </summary>
    public Func<Pos, double, Exposure> Environment;

    // ---- The tick ------------------------------------------------------------------------

    public TickReport Tick(double dt, Activity activity)
    {
        Time += dt;
        if (Player.Dead)
        {
            WantsAir = false;
            Last = new TickReport { Exposure = Here };
            return Last;
        }

        Exposure env = Here;
        OxygenRules o = Rules.Oxygen;
        bool airOk = env.Volume != null || o.Breathable(env.OxygenPercent, env.Toxic, Rules.Temperature.HardToBreathe(env.Temperature));
        // The helmet seals itself on the way into bad air, once; the player can still open it.
        if (o.AutoHelmet && _airOkBefore && !airOk && Player.Gear.HasSuit && !Player.Gear.HelmetOn)
        {
            Player.Gear.HelmetOn = true;
            Events.Add("HELMET SEALED · BAD AIR");
        }
        _airOkBefore = airOk;

        Last = Player.Vitals.Tick(dt, activity, env, Gear);
        double cap = OxygenCapacity;
        WantsAir = o.AutoBottle && !airOk && Player.Gear.HelmetOn && cap > 0 && Player.Vitals.Oxygen < o.WarnBelow * cap;
        if (Player.Vitals.Dead) Die(CauseOfDeath(Player.Vitals.LastDamage));
        return Last;
    }

    /// <summary>Air plugged into the suit (a cell from the pack): its oxygen, up to what the suit holds.</summary>
    public void Breathe(double oxygen) => Player.Vitals.Oxygen = Math.Min(OxygenCapacity, Player.Vitals.Oxygen + oxygen);

    /// <summary>The player hit the ground at this speed. Returns the health lost.</summary>
    public double Land(double speed)
    {
        if (Player.Dead) return 0;
        double lost = Player.Vitals.Land(speed, Mods);
        if (lost > 0) Events.Add($"HARD LANDING · -{lost:F0} HEALTH");
        if (Player.Vitals.Dead) Die(CauseOfDeath(DamageKind.Fall));
        return lost;
    }

    // ---- Death and waking again -----------------------------------------------------------

    public void Kill()
    {
        if (Player.Dead) return;
        Player.Vitals.Kill();
        Die(CauseOfDeath(DamageKind.Debug));
    }

    /// <summary>A death's cause by the harm that killed: as the death message and the death log say it.</summary>
    public static string CauseOfDeath(DamageKind kind) => kind switch
    {
        DamageKind.Starvation => "Starved",
        DamageKind.Suffocation => "Suffocated",
        DamageKind.Cold => "Froze",
        DamageKind.Heat => "Overheated",
        DamageKind.Radiation => "Radiation",
        DamageKind.Lava => "Fell into lava",
        DamageKind.Fall => "Hard landing",
        DamageKind.Hit => "Killed",
        _ => "Self-destruct (K)",
    };

    /// <summary>Dead: the cause and where, and worn armor takes the knock. What was carried is the game's to drop (its one death path).</summary>
    void Die(string cause)
    {
        Survivor p = Player;
        p.Dead = true;
        p.DeathCause = cause;
        p.DeathPosition = p.Position;
        WantsAir = false;
        if (p.Gear.Suit != null)
            p.Gear.Suit.Durability = Math.Max(0, p.Gear.Suit.Durability - Rules.Death.ArmorDurabilityLoss);
        Events.Add(cause.ToUpperInvariant());
    }

    /// <summary>Alive again at full health, wherever the game wakes them (the slice's cryopods: its own respawn choices).</summary>
    public void Revive()
    {
        Player.Dead = false;
        Player.Vitals.ResetForRespawn(OxygenCapacity);
        _airOkBefore = true;
    }

    // ---- Gear ----------------------------------------------------------------------------

    public Outcome ToggleHelmet()
    {
        if (!Player.Gear.HasSuit) return Outcome.No("NO SUIT");
        Player.Gear.HelmetOn = !Player.Gear.HelmetOn;
        return Outcome.Done(Player.Gear.HelmetOn ? "HELMET SEALED" : "HELMET OPEN");
    }

    // ---- Eating --------------------------------------------------------------------------

    /// <summary>Fed to full at a replicator (the world's), from the biomass in the larder given (the pack).</summary>
    public Outcome Feed(Replicator replicator, ILarder larder) => replicator.FeedToFull(Player.Vitals, larder, Rules.Food.Max);

    // ---- Determinism ---------------------------------------------------------------------

    /// <summary>Every number that matters, exactly, so two runs can be compared bit for bit.</summary>
    public string Digest()
    {
        static string R(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        Vitals v = Player.Vitals;
        var sb = new StringBuilder();
        sb.Append($"t={R(Time)} hp={R(v.Health)} food={R(v.Food)} st={R(v.Stamina)} o2={R(v.Oxygen)} ");
        sb.Append($"temp={R(v.BodyTemperature)} rad={R(v.Radiation)} breath={R(v.Breath)} dead={Player.Dead} ");
        sb.Append($"weather={Planet.WeatherAt(Time).Name} ");
        sb.Append($"suit={Player.Gear.Suit?.Kind}:{R(Player.Gear.Suit?.Durability ?? 0)} boosters={string.Join(",", Player.Gear.Boosters)}");
        return sb.ToString();
    }
}
