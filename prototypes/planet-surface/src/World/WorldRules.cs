using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GalHack.Physics;
using Planets.Gen;
using SurvivalVitals.Model;

namespace PlanetSurface.World;

/// <summary>
/// One world's own rules, read from its spec, never the start world's (root-fix T1.3). Its gravity is standard g times its
/// size's scale (<see cref="PlanetSpec.GravityScale"/>, DESIGN.md: gravity from size alone). Its temperatures are its one
/// temperature field's (<see cref="ClimateField"/>), today's: its range, the coldest and warmest its ground gets at sea level. Its oxygen
/// is its kind of air's figure (T1.4), and its air's thickness thins with height (owner, 30 Nov).
/// </summary>
public sealed class WorldRules
{
    /// <summary>Its surface gravity, m/s².</summary>
    public readonly float Gravity;

    /// <summary>The coldest and the warmest its ground gets at sea level, °C.</summary>
    public readonly double ColdestC, HottestC;

    /// <summary>Its mean at sea level today, °C: its field's base (<see cref="ClimateField.BaseC"/>).</summary>
    public readonly double MeanC;

    readonly ClimateRules _scale;
    readonly PlanetSpec _spec;

    /// <summary>Its kind of air, or none: its record's (<see cref="PlanetSpec.Air"/>).</summary>
    readonly AirKind? _air;

    /// <param name="climate">its temperature field today (its map's, <see cref="WorldMap.Climate"/>); none given, its record's alone, no fall on it</param>
    public WorldRules(PlanetSpec spec, ClimateRules scale, ClimateField climate = null)
    {
        _scale = scale;
        _spec = spec;
        Gravity = Units.StandardGravity * spec.GravityScale;
        ClimateField field = climate ?? ClimateField.Of(spec);
        (ColdestC, HottestC) = field.SeaLevelRange;
        MeanC = field.BaseC;
        _air = spec.Air.Present ? spec.Air.Kind : null;
    }

    /// <summary>
    /// The oxygen in its air, %: its kind of air's (data/slice.json climate.oxygenByAir), none with no air. The world's one figure,
    /// which the air at any point is made from (the slice's <c>SurfaceZone.AirAt</c>).
    /// </summary>
    public double Oxygen => _air is AirKind air ? _scale.OxygenByAir[air] : 0;

    /// <summary>Its kind of air is toxic (data/slice.json climate.toxicByAir), never breathed without the helmet whatever its oxygen.</summary>
    public bool Toxic => _air is AirKind air && _scale.ToxicByAir[air];

    /// <summary>Where its air ends, m: the world's crossing to space, the one cap on every world (climate.airCeiling). The physics' ceiling, the air's fade and the hunt for free air all read it here.</summary>
    public float AirCeiling => _scale.AirCeiling;

    /// <summary>
    /// How thick its air is at a height, m, against a normal world's at sea level (owner, 30 Nov): its own thickness
    /// (<see cref="PlanetSpec.Air"/>) at its sea level (its record's, <see cref="PlanetSpec.Sea"/>) and below, thinning steadily with
    /// height over it (by e every climate.airScaleHeight metres) and fading smoothly to none over the last climate.airFadeMetres
    /// under the air's ceiling (<see cref="AirCeiling"/>).
    /// </summary>
    public double ThicknessAt(double height)
    {
        double sea = _spec.Sea.Level, h = Math.Max(sea, height), fade = Math.Clamp((AirCeiling - h) / _scale.AirFadeMetres, 0, 1);
        return _spec.Air.Thickness * Math.Exp(-(h - sea) / _scale.AirScaleHeight) * fade * fade * (3 - 2 * fade);
    }

    /// <summary>
    /// Whether a sleeper lives out on it (owner, 9 Dec: a non-hostile world, breathable air and a climate a person survives outside
    /// in): its air at sea level breathed freely, not short of breath at all, at its most breathable sea-level temperature
    /// (<see cref="BreathingC"/>), by the body's one breathing rule (<see cref="AirWord"/> is <c>open</c>; Director, 12 Dec); and its
    /// climate survived outside: its mean at sea level (<see cref="MeanC"/>) inside the body's ambient comfort, no hard air at it
    /// (<see cref="TemperatureRules.HardToBreathe"/>). A lava world fails it on its air, a frozen one on its cold, a cold one with one
    /// mild belt on its mean, a vacuum or barren one on having no air.
    /// </summary>
    public bool Livable(VitalsRules body) => AirWord(body) == "open" && body.Temperature.HardToBreathe(MeanC) == 0;

    /// <summary>
    /// Its air as the layers name it (world-layers.md, the air layer), by the body's one breathing rule
    /// (<see cref="OxygenRules.FreelyBreathable"/> and <see cref="OxygenRules.Breathable"/> with <see cref="TemperatureRules.HardToBreathe"/>):
    /// its air at sea level (its mix's breathable share at its thickness there, never above the figure, and whether it is toxic) at
    /// its most breathable sea-level temperature (<see cref="BreathingC"/>). <c>open</c> breathed freely, <c>thin</c> breathable but
    /// short of breath, <c>none</c> no air at all, <c>foul</c> any other air that can't be breathed (toxic, too thin or poor, too hot
    /// or cold everywhere at sea level).
    /// </summary>
    public string AirWord(VitalsRules body)
    {
        if (_air is null) return "none";
        double share = Oxygen * Math.Min(1, _spec.Air.Thickness), hard = body.Temperature.HardToBreathe(BreathingC(body));
        return body.Oxygen.FreelyBreathable(share, Toxic, hard) ? "open" : body.Oxygen.Breathable(share, Toxic, hard) ? "thin" : "foul";
    }

    /// <summary>
    /// Its temperature for breathing, °C (Director, 14 Dec: people live and build where they can breathe): the most breathable it has
    /// at sea level, the point of its range (<see cref="ColdestC"/> to <see cref="HottestC"/>) nearest the body's ambient comfort
    /// (<see cref="TemperatureRules.AmbientComfort"/>), so inside the band wherever the two overlap.
    /// </summary>
    double BreathingC(VitalsRules body)
    {
        Band comfort = body.Temperature.AmbientComfort;
        return Math.Clamp((comfort.Low + comfort.High) * 0.5, ColdestC, HottestC);
    }

    /// <summary>
    /// The highest a standing eye breathes freely, m, under its air (<see cref="AirCeiling"/>): the last float height the
    /// air at a point (its oxygen at its thickness there, never above the figure: so thick air doesn't make bad air good) is free at,
    /// by the body's one breathing rule, which only thins with height (<see cref="ThicknessAt"/>). Minus infinity where it isn't free
    /// even as low as a standing eye over any way out of a buried site can be (toxic, or too thin). A site that wants free air
    /// (siting buried) keeps under it wherever it can.
    /// </summary>
    public float FreeAir(VitalsRules body)
    {
        bool Free(float y) => body.Oxygen.FreelyBreathable(Oxygen * Math.Min(1, ThicknessAt(y)), Toxic, hardAir: 0);
        float lo = _spec.Sea.Level + PlanetSurface.Poi.PoiSiting.LowestEye, hi = AirCeiling; // no air at all at the air's ceiling
        if (!Free(lo)) return float.NegativeInfinity;
        while (true)
        {
            float mid = lo + (hi - lo) * 0.5f;
            if (mid <= lo || mid >= hi) return lo;
            if (Free(mid)) lo = mid;
            else hi = mid;
        }
    }
}

/// <summary>
/// The planet's climate as the suit feels it (the slice's data/slice.json climate): the day's swing on the world's temperature
/// field (its height's lapse is the field's, ClimateField.LapseC), each kind of air's oxygen and toxicity, how the air thins with height, rooms' air and the weather's harm.
/// </summary>
public sealed class ClimateRules
{
    public double DayNightSwing { get; set; } = 7;
    /// <summary>Oxygen in a world's air, %, by its kind of air: every kind has its figure (<see cref="WorldRules.Oxygen"/>).</summary>
    public Dictionary<AirKind, double> OxygenByAir { get; set; } = new();
    /// <summary>Whether a kind of air is toxic, never breathed without the helmet whatever its oxygen: every kind has its flag (<see cref="WorldRules.Toxic"/>).</summary>
    public Dictionary<AirKind, bool> ToxicByAir { get; set; } = new();
    /// <summary>Air thins with height by e every this many metres, on every world, and fades to none over the last <see cref="AirFadeMetres"/> under its ceiling (<see cref="WorldRules.ThicknessAt"/>).</summary>
    public double AirScaleHeight { get; set; } = 2206.4;
    public double AirFadeMetres { get; set; } = 100;
    /// <summary>Where every world's air ends, m: its crossing to space (<see cref="WorldRules.AirCeiling"/>). No default: the data states it.</summary>
    public float AirCeiling { get; set; }
    public Dictionary<string, double> RadiationByArchetype { get; set; } = new();
    /// <summary>The share of a nuclear-blasted world's strongest crater reading that a dust storm's lifted fallout carries, deep inside it.</summary>
    public double DustFallout { get; set; } = 0.25;
    public double SealedRoomC { get; set; } = 20;
    /// <summary>The oxygen, %, of a room its life support keeps full (and the bunker's).</summary>
    public double SealedRoomOxygen { get; set; }

    /// <summary>A sealed room's air, seconds: how fast its life support brings it to sealedRoomC (the gap shrinks by e each), how long it holds once the power is off, and how fast it then drifts to the outside's.</summary>
    public double RoomEaseSeconds { get; set; } = 30;
    public double RoomHoldSeconds { get; set; } = 120;
    public double RoomDriftSeconds { get; set; } = 180;

    /// <summary>A shut room in a place: the share of the way from the outside's temperature to sealedRoomC its walls take it, and how fast it gets there, seconds.</summary>
    public double PlaceShelter { get; set; } = 0.5;
    public double PlaceEaseSeconds { get; set; } = 60;

    /// <summary>The weather's exposure (weather.json) at which the visor warns and at which an exposed body loses health, and how fast: health per second per exposure.</summary>
    public double StormWarnFrom { get; set; } = 0.5;
    public double StormHarmFrom { get; set; } = 1;
    public double StormHealthPerSecond { get; set; } = 3;

    /// <summary>Water colder than this is ice water: past the warning it takes health at this rate, whatever the suit.</summary>
    public double IceWaterC { get; set; } = 2;
    public double IceWaterHealthPerSecond { get; set; } = 7;
    public double IceWaterWarnSeconds { get; set; } = 1.5;
}

/// <summary>
/// The breathing rule a world is read against, as every build reads it, the game's or a tool's: the body's rules (survival-vitals'
/// data/vitals.json) and the climate, where the air ends too (the slice's data/slice.json climate), read once where each
/// is kept. The start's search asks it whether a world is livable (<see cref="Livable"/>), and a world's build where its air is free
/// (<see cref="FreeAir"/>).
/// </summary>
public sealed record BreathingRule(VitalsRules Body, ClimateRules Climate)
{
    /// <summary>The prototypes' own files, read the first time it is asked.</summary>
    public static BreathingRule Shared => _shared.Value;
    static readonly Lazy<BreathingRule> _shared = new(() => Load(Path.Combine(Godot.ProjectSettings.GlobalizePath("res://"), "..")));

    /// <summary>The two files, under the prototypes' folder.</summary>
    public static BreathingRule Load(string prototypes)
    {
        string slice = File.ReadAllText(Path.Combine(prototypes, "slice", "data", "slice.json"));
        using JsonDocument doc = JsonDocument.Parse(slice, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        ClimateRules climate = doc.RootElement.GetProperty("climate").Deserialize<ClimateRules>(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        });
        var body = JsonSerializer.Deserialize<VitalsRules>(File.ReadAllText(Path.Combine(prototypes, "survival-vitals", "data", "vitals.json")), SurvivalData.Json);
        return new BreathingRule(body, climate);
    }

    /// <summary>Whether a sleeper lives out on a world (<see cref="WorldRules.Livable"/>).</summary>
    public bool Livable(PlanetSpec spec) => new WorldRules(spec, Climate).Livable(Body);

    /// <summary>A world's air as the layers name it: open, thin, foul or none (<see cref="WorldRules.AirWord"/>).</summary>
    public string AirWord(PlanetSpec spec) => new WorldRules(spec, Climate).AirWord(Body);

    /// <summary>The highest a standing eye breathes freely on a world, m (<see cref="WorldRules.FreeAir"/>).</summary>
    public float FreeAir(PlanetSpec spec) => new WorldRules(spec, Climate).FreeAir(Body);
}
