using System;

namespace Wildlife;

/// <summary>
/// What a creature fights with when it carries a weapon (a person's gun or club, a machine's mounted gun). The sim has no weapons
/// of its own: the world that runs it answers these, from the same weapon rows the player uses. Each world's arms make one and give
/// it to every sim of that world (<see cref="WildSim.Arms"/>); a sim asked for one it was never given fails loudly, so an armed
/// body never quietly fights with its own attack instead. Only a body that carries something (<see cref="Carries"/>) asks.
/// </summary>
public sealed class Arming
{
    readonly Func<Creature, ITarget, float> _reach;
    readonly Func<WildSim, Creature, ITarget, float> _fire;
    readonly Func<Creature, float> _blow;
    readonly Func<Creature, ITarget, bool> _masked;

    /// <param name="reach">How far it can shoot at a target from where it stands now (it has a gun, rounds for it and a clear line), m; 0: it can't.</param>
    /// <param name="fire">It fires at the target now, from its own muzzle. Its own cadence: how long it waits after.</param>
    /// <param name="blow">A blow's damage: its hand weapon's, or bare hands' for anyone carrying nothing; below 0, its body's own attack.</param>
    /// <param name="masked">Whether its line to the target was last found to have someone in it (a friend, a bystander): it steps aside for a clear one rather than fire through them.</param>
    public Arming(Func<Creature, ITarget, float> reach, Func<WildSim, Creature, ITarget, float> fire, Func<Creature, float> blow, Func<Creature, ITarget, bool> masked)
    {
        _reach = reach ?? throw new ArgumentNullException(nameof(reach));
        _fire = fire ?? throw new ArgumentNullException(nameof(fire));
        _blow = blow ?? throw new ArgumentNullException(nameof(blow));
        _masked = masked ?? throw new ArgumentNullException(nameof(masked));
    }

    /// <summary>
    /// The arming of a sim that stands in no world (the wildlife prototype's, a test's pen): no world's weapons, so no gun reaches
    /// and every blow is the body's own. A world's sims carry that world's own (<see cref="WildSim.Arms"/>), never this.
    /// </summary>
    public static readonly Arming Bare = new((_, _) => 0f, (_, _, _) => 0f, _ => -1f, (_, _) => false);

    /// <summary>How far it can shoot at a target from where it stands now, m (0: it closes in).</summary>
    public float Reach(Creature c, ITarget t) => _reach(c, t);

    /// <summary>It fires at the target now; how long it waits after.</summary>
    public float Fire(WildSim w, Creature c, ITarget t) => _fire(w, c, t);

    /// <summary>A blow's damage: its weapon's or bare hands'; below 0, its body's own attack.</summary>
    public float Blow(Creature c) => _blow(c);

    /// <summary>Whether its line to the target was last found to have someone in it.</summary>
    public bool Masked(Creature c, ITarget t) => _masked(c, t);

    /// <summary>
    /// Whether a body carries something to fight with that the world's arms answer for: a machine its mount, a person (never a Husk) a
    /// weapon or bare hands. Animals and Husks fight with their bodies alone, and never ask.
    /// </summary>
    public static bool Carries(Species s) => s.Mechanical ? !string.IsNullOrEmpty(s.Mount) : s.Figure != null && !s.Husk;

    /// <summary>Who stands with whom when one of them is set on: people and machines that aren't animals, by side (a friendly place's people with each other, everyone else together).</summary>
    public static bool Fights(Species s) => (s.Figure != null || s.Mechanical) && !s.Husk && s.Domestic == DomesticKind.None;

    public static bool Friendly(Species s) => s.Figure != null && !s.Mechanical && s.Figure.Occupancy == Occupancy.Friendly;

    /// <summary>How far a group hears one of its own set on, m.</summary>
    public const float RallyRadius = 32f;

    /// <summary>How high above its feet a shot at a target is aimed: a person's chest (yours too), an animal's middle.</summary>
    public static float Chest(ITarget t) => t is CreatureTarget { Creature: var c } ? Chest(c) : 1.15f;
    public static float Chest(Creature c) => c.Species.Figure is { } f ? f.Height * 0.68f : MathF.Max(0.3f, c.Species.BodyHeight * 0.6f);
}
