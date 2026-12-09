#nullable enable
using GalHack.Claims;

namespace PoiGenerator.Gen;

/// <summary>
/// Two rules every placer shares about a family: how much of its infested share it keeps, and whether a faction owns it.
/// (What was here besides, a theme's place set and the planet-wide scatter that drew from it, went with T2.6: a world's
/// places come from its layer roll and its region plan.)
/// </summary>
public static class ThemeDef
{
    /// <summary>How much of its share of infested sites a family keeps: the Hollow grows toward the core.</summary>
    public const float InfestedShare = 0.3f;

    /// <summary>A family's state weights with the infested share cut.</summary>
    public static float[] Thinned(float[] weights)
    {
        var w = (float[])weights.Clone();
        w[(int)PoiState.Infested] *= InfestedShare;
        return w;
    }

    /// <summary>Whether a family belongs to a faction (its people, its core): on a start world it may only lie in ruins.</summary>
    public static bool FactionOwned(FamilyDef f) => f.Core == CoreRule.Owned || f.Faction != Faction.None;
}
