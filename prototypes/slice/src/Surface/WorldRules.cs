using System;
using GalHack.Physics;
using Planets.Gen;
using PlanetSurface.Skies;
using Slice.Game;

namespace Slice.Surface;

/// <summary>
/// One world's own rules, read from its spec, never the start world's (root-fix T1.3). Its gravity is standard g times its
/// size's scale (<see cref="PlanetSpec.GravityScale"/>, DESIGN.md: gravity from size alone). Its temperatures are its
/// generator's temperature field on the game's climate scale (data/slice.json climate): any point's reading in °C, and its
/// range, the coldest and warmest its ground gets at sea level (<see cref="ArchetypeDef.SeaLevelTemperature"/>). Its oxygen
/// is its kind of air's figure (T1.4), and its air's thickness thins with height (owner, 30 Nov).
/// </summary>
public sealed class WorldRules
{
    /// <summary>Its surface gravity, m/s².</summary>
    public readonly float Gravity;

    /// <summary>The coldest and the warmest its ground gets at sea level, °C.</summary>
    public readonly double ColdestC, HottestC;

    readonly SliceRules.ClimateRules _scale;
    readonly PlanetSpec _spec;

    /// <summary>Its kind of air, or none: its record's (<see cref="PlanetSpec.Air"/>).</summary>
    readonly AirKind? _air;

    public WorldRules(PlanetSpec spec, SliceRules.ClimateRules scale)
    {
        _scale = scale;
        _spec = spec;
        Gravity = Units.StandardGravity * spec.GravityScale;
        var (coldest, warmest) = Archetypes.For(spec).SeaLevelTemperature;
        ColdestC = Celsius(coldest);
        HottestC = Celsius(warmest);
        _air = spec.Air.Present ? spec.Air.Kind : null;
    }

    /// <summary>A reading of its temperature field (0 to 1) in °C.</summary>
    public double Celsius(float field) => _scale.ColdestC + (_scale.HottestC - _scale.ColdestC) * field;

    /// <summary>
    /// The oxygen in its air, %: its kind of air's (data/slice.json climate.oxygenByAir), none with no air. The world's one figure,
    /// which the air at any point is made from (<see cref="SurfaceZone.AirAt"/>).
    /// </summary>
    public double Oxygen => _air is AirKind air ? _scale.OxygenByAir[air] : 0;

    /// <summary>Its kind of air is toxic (data/slice.json climate.toxicByAir), never breathed without the helmet whatever its oxygen.</summary>
    public bool Toxic => _air is AirKind air && _scale.ToxicByAir[air];

    /// <summary>
    /// How thick its air is at a height, m, against a normal world's at sea level (owner, 30 Nov): its own thickness
    /// (<see cref="PlanetSpec.Air"/>) at its sea level (its record's, <see cref="PlanetSpec.Sea"/>) and below, thinning steadily with
    /// height over it (by e every climate.airScaleHeight metres) and fading smoothly to none over the last climate.airFadeMetres
    /// under the air's ceiling.
    /// </summary>
    public double ThicknessAt(double height, double ceiling)
    {
        double sea = _spec.Sea.Level, h = Math.Max(sea, height), fade = Math.Clamp((ceiling - h) / _scale.AirFadeMetres, 0, 1);
        return _spec.Air.Thickness * Math.Exp(-(h - sea) / _scale.AirScaleHeight) * fade * fade * (3 - 2 * fade);
    }
}
