using GalHack.Structures;

namespace Slice.Player;

/// <summary>
/// A cryopod's ID (ARCHITECTURE.md 3): the structure holding it and its block's anchor there, so a pod keeps its ID wherever its
/// structure goes and when it is put back from its record (a structure keeps its own ID: <see cref="Slice.Vessels.Vessel.Id"/>).
/// A typed stand-in until root-fix task T3.1a gives every thing its ID. Respawn choices hold it, never the pod; it is resolved through
/// the worlds in play (<see cref="Game.Game.Pod"/>).
/// </summary>
public readonly record struct PodId(ulong Structure, Int3 Cell)
{
    public override string ToString() => $"pod {Cell} on {Slice.Game.Seeds.Record(Structure)}";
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

    /// <summary>A pod is gone (taken down, destroyed, cut away): home clears if it was this one.</summary>
    public void Forget(PodId pod)
    {
        if (Home == pod) ClearHome();
    }
}
