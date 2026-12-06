using System.Runtime.CompilerServices;
using PlanetSurface.Poi;

namespace Slice.Player;

/// <summary>
/// The Sleepers faction's record (ARCHITECTURE.md 3): only what isn't physical, never the things it claims. Each settlement's
/// standing with the Sleepers, which every sleeper meets alike, and their charts (stars been to, wrecks seen, places, deposits and
/// marks, each on its world's map). The index of claimed things by ID comes with T3.1b.
/// </summary>
public sealed class FactionRecord
{
    /// <summary>
    /// Standing by settlement, -100 to 100 (<see cref="Slice.Places.Town"/>'s rules), none yet being 0. Keyed by the place's site, an object
    /// until T3.1a gives places IDs, and held weakly: a freed world's places go with it, as their memory does.
    /// </summary>
    readonly ConditionalWeakTable<PoiSite, StrongBox<float>> _standing = new();

    public float StandingWith(PoiSite site) => _standing.TryGetValue(site, out StrongBox<float> s) ? s.Value : 0f;

    public void SetStanding(PoiSite site, float standing) => _standing.GetOrCreateValue(site).Value = standing;

    /// <summary>What the Sleepers have charted, shared by every sleeper.</summary>
    public readonly Slice.Orbit.Charts Charts = new();
}
