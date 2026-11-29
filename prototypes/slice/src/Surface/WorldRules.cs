using GalHack.Physics;
using Planets.Gen;
using Slice.Game;

namespace Slice.Surface;

/// <summary>
/// One world's own rules, read from its spec, never the start world's (root-fix T1.3). Its gravity is standard g times its
/// size's scale (<see cref="PlanetSpec.GravityScale"/>, DESIGN.md: gravity from size alone). Its temperatures are its
/// generator's temperature field on the game's climate scale (data/slice.json climate): any point's reading in °C, and its
/// range, the coldest and warmest its ground gets at sea level (<see cref="ArchetypeDef.SeaLevelTemperature"/>).
/// </summary>
public sealed class WorldRules
{
    /// <summary>Its surface gravity, m/s².</summary>
    public readonly float Gravity;

    /// <summary>The coldest and the warmest its ground gets at sea level, °C.</summary>
    public readonly double ColdestC, HottestC;

    readonly SliceRules.ClimateRules _scale;

    public WorldRules(PlanetSpec spec, SliceRules.ClimateRules scale)
    {
        _scale = scale;
        Gravity = Units.StandardGravity * spec.GravityScale;
        var (coldest, warmest) = Archetypes.For(spec).SeaLevelTemperature;
        ColdestC = Celsius(coldest);
        HottestC = Celsius(warmest);
    }

    /// <summary>A reading of its temperature field (0 to 1) in °C.</summary>
    public double Celsius(float field) => _scale.ColdestC + (_scale.HottestC - _scale.ColdestC) * field;
}
