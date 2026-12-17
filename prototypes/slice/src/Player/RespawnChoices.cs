namespace Slice.Player;

/// <summary>
/// A cryopod's ID (ARCHITECTURE.md 3): its block's own, given it as it is placed and kept in its structure's record of the block
/// (<see cref="GalHack.Structures.BlockRecord"/>), so it goes with the block wherever the block goes: its structure moved, its section
/// cut away, its structure kept in its record and put back. Respawn choices hold it, never the pod; it is resolved through the worlds
/// in play (<see cref="Game.Game.Pod"/>).
/// </summary>
public readonly record struct PodId(ulong Block)
{
    public override string ToString() => $"pod {Slice.Game.Seeds.Record(Block)}";
}

/// <summary>
/// A sleeper's respawn choices, in their record (ARCHITECTURE.md 3): their start pod, and the pod they flagged as home with when they
/// flagged it (the only Home flag, owner 4 Dec: it is theirs, never the shared block's). The pods they hold are the rest
/// (<see cref="Game.Game.Choices"/>).
/// </summary>
public sealed class RespawnChoices
{
    public RespawnChoices(PodId start) => Start = start;

    public PodId Start { get; }

    public PodId? Home { get; private set; }

    /// <summary>When home was flagged, on the game's clock (<see cref="Game.Game.Clock"/>), s.</summary>
    public double HomeSetAt { get; private set; }

    public void FlagHome(PodId pod, double now)
    {
        Home = pod;
        HomeSetAt = now;
    }

    public void ClearHome() => Home = null;

    /// <summary>A pod is gone (taken down or destroyed): home clears if it was this one.</summary>
    public void Forget(PodId pod)
    {
        if (Home == pod) ClearHome();
    }
}
