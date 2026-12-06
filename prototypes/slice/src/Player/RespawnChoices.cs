namespace Slice.Player;

/// <summary>
/// A cryopod's ID (ARCHITECTURE.md 3): a typed stand-in until root-fix task T3.1a gives every thing its ID, numbered by the game
/// as each pod is made. Respawn choices hold it, never the pod; it is resolved through the worlds in play (<see cref="Game.Game.Pod"/>).
/// </summary>
public readonly record struct PodId(long Value)
{
    public override string ToString() => $"pod {Value}";
}

/// <summary>
/// A sleeper's respawn choices, in their record (ARCHITECTURE.md 3): their start pod, and the pod they flagged as home with when they
/// flagged it (the only Home flag, owner 4 Dec: it is theirs, never the shared block's). They wake at home if one is flagged, else in
/// their start pod. Built cryopods, the other choices, are F8's.
/// </summary>
public sealed class RespawnChoices
{
    public RespawnChoices(PodId start) => Start = start;

    public PodId Start { get; }

    public PodId? Home { get; private set; }

    /// <summary>When home was flagged, on the game's clock (<see cref="Game.Game.Clock"/>), s.</summary>
    public double HomeSetAt { get; private set; }

    /// <summary>The pod they wake in next.</summary>
    public PodId Wake => Home ?? Start;

    public void FlagHome(PodId pod, double now)
    {
        Home = pod;
        HomeSetAt = now;
    }
}
