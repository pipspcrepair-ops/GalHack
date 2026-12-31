using System;

namespace Wildlife;

/// <summary>How a carried thing is held: the rig's hold for each.</summary>
public enum HoldKind { None, LongGun, Pistol, Spear, Bow, Blade, Palm, Tool, Hip }

/// <summary>
/// What people fight with, by the world's tech era: low worlds have spears, bows, crossbows,
/// clubs and machetes (and the rare old long gun), mid worlds rifles, shotguns and pistols, high
/// worlds energy weapons alongside them. A role that carries a weapon carries its era's.
/// </summary>
public static class Weapons
{
    public static HoldKind HoldOf(string prop) => prop switch
    {
        "rifle" or "shotgun" or "musket" or "crossbow" or "laser_rifle" => HoldKind.LongGun,
        "break-launcher" or "shoulder-tube" or "stage-rifle" or "fork-gun" or "bend-rounds" or "pressure-thrower" or "wormspitter" or "hornet-hive" => HoldKind.LongGun, // (no townsperson is given one of these: a sleeper or a looter has it, by its item)
        "prox-mine" => HoldKind.Palm,
        "pistol" or "energy_pistol" => HoldKind.Pistol,
        Tool => HoldKind.Tool,
        "mining-drill" or "plasma-drill" or GunHolds.HeavyDrill => HoldKind.Hip, // (a sleeper's, by their items' names)
        "spear" => HoldKind.Spear,
        "bow" => HoldKind.Bow,
        "club" or "machete" => HoldKind.Blade,
        _ => HoldKind.None,
    };

    /// <summary>What a sleeper with any hand tool is said to carry: held in one hand by its grip, as a pistol is.</summary>
    public const string Tool = "tool";

    public static bool Armed(string prop) => HoldOf(prop) != HoldKind.None;
    /// <summary>Shoots: raised and held on a target rather than swung.</summary>
    public static bool Ranged(string prop) => HoldOf(prop) is HoldKind.LongGun or HoldKind.Pistol or HoldKind.Bow;
    /// <summary>A gun made by a mid or high tech world.</summary>
    public static bool Modern(string prop) => prop is "rifle" or "shotgun" or "pistol" or "laser_rifle" or "energy_pistol";
    public static bool Energy(string prop) => prop is "laser_rifle" or "energy_pistol";

    /// <summary>
    /// The weapon item (a row of shared/Arms/data/weapons.json) a carried weapon is: the same item the
    /// player picks up, fires and drops. Anything that isn't a weapon is "fists" (no item).
    /// </summary>
    public static string ItemOf(string prop) => prop switch
    {
        "rifle" => "line-rifle",
        "shotgun" => "pump-scattergun",
        "pistol" => "tack-pistol",
        "musket" => "ball-musket",
        "crossbow" => "crank-crossbow",
        "bow" => "hunting-bow",
        "laser_rifle" => "beam-rifle",
        "energy_pistol" => "beam-pistol",
        "club" => "spiked-club",
        "machete" => "machete",
        "spear" => "spear",
        _ when HoldOf(prop) != HoldKind.None => prop, // (carried by its item's own name)
        _ => Fists,
    };

    /// <summary>What someone carrying a weapon item is said to carry (<see cref="ItemOf"/> the other way).</summary>
    public static string PropOf(string item)
    {
        foreach (var table in new[] { Low, Mid, High })
            foreach (var (prop, _) in table)
                if (ItemOf(prop) == item) return prop;
        return item;
    }

    /// <summary>The bare-hands row: what the unarmed hit with.</summary>
    public const string Fists = "fists";

    /// <summary>
    /// Carried weapons whose model the game draws itself (the player's own generated gun or hand
    /// weapon, set in the hand): the body leaves them out of its mesh. Null: the body draws them all
    /// (the bestiary viewer). A bow's string is the body's either way: the rig draws it.
    /// </summary>
    public static Func<string, bool> GameDraws;

    /// <summary>Whether the body leaves this carried thing to the game to draw.</summary>
    public static bool DrawnByGame(string prop) => Armed(prop) && GameDraws?.Invoke(prop) == true;

    static readonly (string prop, float weight)[] Low = { ("spear", 0.3f), ("bow", 0.24f), ("crossbow", 0.14f), ("machete", 0.12f), ("club", 0.12f), ("musket", 0.08f) };
    static readonly (string prop, float weight)[] Mid = { ("rifle", 0.55f), ("shotgun", 0.25f), ("pistol", 0.2f) };
    static readonly (string prop, float weight)[] High = { ("laser_rifle", 0.35f), ("energy_pistol", 0.15f), ("rifle", 0.3f), ("shotgun", 0.1f), ("pistol", 0.1f) };

    /// <summary>
    /// The weapon someone carries in place of a role's weapon: their world's era now, and now and
    /// then a relic of a higher era before the fall (0 low, 1 mid, 2 high).
    /// </summary>
    public static string ForEra(int now, int before, Rng rng)
    {
        int era = now >= 1 && before > now && rng.Chance(0.05f) ? before : now; // (a low world keeps to its own: its old long gun is the musket)
        var table = era <= 0 ? Low : era == 1 ? Mid : High;
        float total = 0f;
        foreach (var t in table) total += t.weight;
        float r = rng.Range(0f, total);
        foreach (var t in table)
            if ((r -= t.weight) <= 0f) return t.prop;
        return table[^1].prop;
    }
}
