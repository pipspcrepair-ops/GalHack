using System.Collections.Generic;

namespace Slice.Player;

/// <summary>
/// The Sleepers faction's record (ARCHITECTURE.md 3): only what isn't physical, never the things it claims. Each settlement's
/// standing with the Sleepers, which every sleeper meets alike, and their charts (stars been to, wrecks seen, places, deposits and
/// marks, each on its world's map). The index of claimed things by ID comes with T3.1b.
/// </summary>
public sealed class FactionRecord
{
    /// <summary>
    /// Standing by settlement, -100 to 100 (<see cref="Slice.Places.Town"/>'s rules), none yet being 0, keyed by the place's ID: it
    /// outlasts the place's world being freed and made again.
    /// </summary>
    readonly Dictionary<ulong, float> _standing = new();

    public float StandingWith(ulong place) => _standing.GetValueOrDefault(place);

    public void SetStanding(ulong place, float standing) => _standing[place] = standing;

    /// <summary>What the Sleepers have charted, shared by every sleeper.</summary>
    public readonly Slice.Orbit.Charts Charts = new();
}
