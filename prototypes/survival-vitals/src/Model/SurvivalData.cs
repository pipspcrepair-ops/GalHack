using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SurvivalVitals.Model;

/// <summary>
/// Everything survival reads from the data folder: vitals.json, armor.json, food.json and
/// planet.json. The model never hard-codes a rate; tests read the same files the game does.
/// </summary>
public sealed class SurvivalData
{
    public VitalsRules Vitals { get; set; }
    public ArmorCatalog Armor { get; set; }
    public FoodCatalog Food { get; set; }
    public PlanetData Planet { get; set; }

    /// <summary>
    /// Comments and trailing commas are allowed so the data can explain itself. Unknown fields
    /// are an error: a typo in a data file should fail loudly, not silently use a default.
    /// </summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static SurvivalData Parse(string vitals, string armor, string food, string planet) => new()
    {
        Vitals = JsonSerializer.Deserialize<VitalsRules>(vitals, Json),
        Armor = JsonSerializer.Deserialize<ArmorCatalog>(armor, Json),
        Food = JsonSerializer.Deserialize<FoodCatalog>(food, Json),
        Planet = JsonSerializer.Deserialize<PlanetData>(planet, Json),
    };
}

public sealed class Band
{
    public double Low { get; set; }
    public double High { get; set; }
    public bool Contains(double v) => v >= Low && v <= High;
}

// ---- vitals.json --------------------------------------------------------------------------

public sealed class VitalsRules
{
    public HealthRules Health { get; set; } = new();
    public FoodRules Food { get; set; } = new();
    public StaminaRules Stamina { get; set; } = new();
    public OxygenRules Oxygen { get; set; } = new();
    public TemperatureRules Temperature { get; set; } = new();
    public RadiationRules Radiation { get; set; } = new();
    public FallRules Fall { get; set; } = new();
    public LavaRules Lava { get; set; } = new();
    public DeathRules Death { get; set; } = new();
    public MovementRules Movement { get; set; } = new();
    public double MinimumWarningSeconds { get; set; }
}

public sealed class HealthRules
{
    public double Max { get; set; }
    public double WarnBelow { get; set; }
}

public sealed class PaceTable
{
    public double Idle { get; set; } = 1;
    public double Walk { get; set; } = 1;
    public double Run { get; set; } = 1;
    public double Sprint { get; set; } = 1;

    public double For(Pace pace) => pace switch
    {
        Pace.Idle => Idle,
        Pace.Walk => Walk,
        Pace.Run => Run,
        _ => Sprint,
    };
}

public sealed class FoodRules
{
    public double Max { get; set; }
    public double DrainPerMinute { get; set; }
    public PaceTable Pace { get; set; } = new();
    public double MiningMultiplier { get; set; } = 1;
    public double WarnBelow { get; set; }
    public double StarvingDamagePerSecond { get; set; }
}

public sealed class StaminaRules
{
    public double Max { get; set; }
    public double RunDrainPerSecond { get; set; }
    public double SprintDrainPerSecond { get; set; }
    public double HeatDrainPerDegree { get; set; }
    public double RestIdlePerSecond { get; set; }
    public double RestWalkPerSecond { get; set; }
    public double RunAgainAt { get; set; }
    public double WarnBelow { get; set; }
}

public sealed class OxygenRules
{
    public double Max { get; set; }
    public double DrainPerSecond { get; set; }
    public double BreathablePercent { get; set; }
    /// <summary>At or below this much oxygen, %, there is no breath at all (owner, 30 Nov: people survive on Everest; "Yes, gradual").</summary>
    public double FloorPercent { get; set; }
    /// <summary>At or above this much oxygen, %, air breathed freely refills the suit at its full <see cref="RefillPerSecond"/>.</summary>
    public double FullPercent { get; set; }
    public double RefillPerSecond { get; set; }
    public double WarnBelow { get; set; }
    public double HoldBreathSeconds { get; set; }
    public double SuffocationDamagePerSecond { get; set; }
    public bool AutoHelmet { get; set; }
    public bool AutoBottle { get; set; }

    /// <summary>
    /// How short of breath air leaves you, breathing it unaided, 0 to 1 (owner, 30 Nov): from its oxygen, none at or over
    /// <see cref="BreathablePercent"/>, rising evenly to 1 at <see cref="FloorPercent"/> ("Yes, gradual"); plus how hard its heat
    /// or cold makes it to breathe (<paramref name="hardAir"/>, <see cref="TemperatureRules.HardToBreathe"/>), the two adding up;
    /// toxic air is no breath at all whatever its oxygen. The one place the two figures and toxicity are read.
    /// </summary>
    public double Shortness(double oxygenPercent, bool toxic, double hardAir) =>
        toxic ? 1 : System.Math.Clamp(System.Math.Max(0, (BreathablePercent - oxygenPercent) / (BreathablePercent - FloorPercent)) + hardAir, 0, 1);

    /// <summary>The air can be breathed unaided, short of breath or not.</summary>
    public bool Breathable(double oxygenPercent, bool toxic, double hardAir) => Shortness(oxygenPercent, toxic, hardAir) < 1;

    /// <summary>The oxygen, %, that leaves a breather (in mild, clean air) short of breath by <paramref name="shortness"/>: <see cref="Shortness"/> turned round.</summary>
    public double PercentShortBy(double shortness) => BreathablePercent - System.Math.Clamp(shortness, 0, 1) * (BreathablePercent - FloorPercent);

    /// <summary>The air is breathed freely: not short of breath at all.</summary>
    public bool FreelyBreathable(double oxygenPercent, bool toxic, double hardAir) => Shortness(oxygenPercent, toxic, hardAir) == 0;

    /// <summary>
    /// How fast the air around a suit refills it, 0 to 1 of <see cref="RefillPerSecond"/> (owner, 22 Dec: "it should replenish based on
    /// air quality"): all of it at <see cref="FullPercent"/> and richer, falling evenly to none at <see cref="BreathablePercent"/>; none in
    /// air that isn't breathed freely (thin, toxic, too hot or cold). One rule for a room's air and the world's.
    /// </summary>
    public double RefillShare(double oxygenPercent, bool toxic, double hardAir) =>
        FreelyBreathable(oxygenPercent, toxic, hardAir) ? System.Math.Clamp((oxygenPercent - BreathablePercent) / (FullPercent - BreathablePercent), 0, 1) : 0;
}

public sealed class TemperatureRules
{
    public double Normal { get; set; }
    public Band ComfortBand { get; set; } = new();
    public Band WarnBand { get; set; } = new();
    public Band AmbientComfort { get; set; } = new();
    public double BodyDegreesPerDegree { get; set; }
    public double DriftPerSecond { get; set; }
    public double RecoverPerSecond { get; set; }
    public double DamagePerSecond { get; set; }
    public double DamagePerDegree { get; set; }
    /// <summary>Felt air this many degrees past <see cref="AmbientComfort"/> can't be breathed at all.</summary>
    public double BreathRampDegrees { get; set; }

    /// <summary>
    /// How hard air felt at this temperature, °C, is to breathe, 0 to 1 (owner, 30 Nov: extreme heat and cold are hard to breathe):
    /// nothing inside <see cref="AmbientComfort"/>, growing evenly with the degrees past it to 1 at <see cref="BreathRampDegrees"/>
    /// past. The felt air before the suit's insulation, since the breath goes past the suit; <see cref="OxygenRules.Shortness"/> adds it.
    /// </summary>
    public double HardToBreathe(double feltC) =>
        System.Math.Clamp(System.Math.Max(AmbientComfort.Low - feltC, feltC - AmbientComfort.High) / BreathRampDegrees, 0, 1);
}

public sealed class RadiationRules
{
    public double WarnAbove { get; set; }
    public double DamageAbove { get; set; }
    public double RisePerSecond { get; set; }
    public double ClearPerSecond { get; set; }
    public double DamagePerSecond { get; set; }
    public double DamagePerRad { get; set; }
}

public sealed class FallRules
{
    public double SafeSpeed { get; set; }
    public double DamagePerMetrePerSecond { get; set; }
}

public sealed class LavaRules
{
    public double DamagePerSecond { get; set; }
    public double WarnMetres { get; set; }

    /// <summary>This close to the edge the heat alone does harm, health per second.</summary>
    public double BesideMetres { get; set; }
    public double BesideDamagePerSecond { get; set; }
}

/// <summary>What a death drops (DESIGN 705, a difficulty setting): the bag of everything off the Belt, or nothing. The game's one death path reads it.</summary>
public enum DropRule { Bag, Nothing }

public sealed class DeathRules
{
    public DropRule Drop { get; set; }
    public double ArmorDurabilityLoss { get; set; }
    public double RespawnFoodFloor { get; set; }
}

public sealed class MovementRules
{
    public double WalkSpeed { get; set; }
    public double RunSpeed { get; set; }
    public double SprintSpeed { get; set; }
    public double CrouchSpeed { get; set; }
    public double JumpSpeed { get; set; }
    public double Gravity { get; set; }
    public double JetpackThrust { get; set; }
}

// ---- armor.json ---------------------------------------------------------------------------

public sealed class SuitKind
{
    public string Id { get; set; }
    public string Name { get; set; }
    public int Slots { get; set; }
    public Modifiers Modifiers { get; set; } = new();
}

public sealed class BoosterKind
{
    public string Id { get; set; }
    public string Name { get; set; }
    public Modifiers Modifiers { get; set; } = new();
}

public sealed class ArmorCatalog
{
    public double BrokenSuitEffect { get; set; } = 1;
    public List<SuitKind> Suits { get; set; } = new();
    public List<BoosterKind> Boosters { get; set; } = new();

    public SuitKind Suit(string id) => Suits.First(s => s.Id == id);
    public BoosterKind Booster(string id) => Boosters.First(b => b.Id == id);
}

// ---- food.json ----------------------------------------------------------------------------

/// <summary>A food a replicator makes for carrying.</summary>
public sealed class ReplicatorFood
{
    /// <summary>The item it is (its nourishment and shelf life are the item's own).</summary>
    public string Item { get; set; }
    /// <summary>What one of it is made from: items and counts, nothing standing in for another.</summary>
    public Dictionary<string, int> From { get; set; } = new();
}

public sealed class ReplicatorTier
{
    public int Tier { get; set; }
    public string Id { get; set; }
    public string Name { get; set; }
    public bool Portable { get; set; }
    /// <summary>The block it is, for one built into a structure (null: none).</summary>
    public string Block { get; set; }
    /// <summary>What one biomass feeds.</summary>
    public double NourishmentPerBiomass { get; set; }
    public double EnergyPerNourishment { get; set; }
    /// <summary>The foods it makes for carrying, in the order they are listed to pick from.</summary>
    public List<ReplicatorFood> Foods { get; set; } = new();
    /// <summary>One of its foods by its item's id.</summary>
    public ReplicatorFood Food(string item) => Foods.First(f => f.Item == item);
    /// <summary>Energy from one unit of fuel drawn from its own storage, for replicators that carry their own (0: a structure's power).</summary>
    public double EnergyPerFuelUnit { get; set; }
}

public sealed class FoodCatalog
{
    public System.Collections.Generic.List<ReplicatorTier> Replicators { get; set; } = new();

    public ReplicatorTier Tier(int tier) => Replicators.First(r => r.Tier == tier);

    /// <summary>The replicator carried and set down in the field.</summary>
    public ReplicatorTier Portable => Replicators.First(r => r.Portable);

    /// <summary>The replicator a block is, or null.</summary>
    public ReplicatorTier OfBlock(string block) => Replicators.FirstOrDefault(r => r.Block != null && r.Block == block);
}

// ---- planet.json --------------------------------------------------------------------------

public sealed class WeatherKind
{
    public string Name { get; set; }
    public double Weight { get; set; }
    public double Temperature { get; set; }
}

public sealed class WeatherRules
{
    public double IntervalSeconds { get; set; }
    public List<WeatherKind> Kinds { get; set; } = new();
}

public sealed class TerrainHint
{
    public string Shape { get; set; }
    public double Depth { get; set; }
    public double Width { get; set; }
}

public sealed class Zone
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Sign { get; set; }
    public Pos Center { get; set; }
    public double Radius { get; set; }
    public double Falloff { get; set; }
    public double Temperature { get; set; }
    public double Radiation { get; set; }
    public double? OxygenPercent { get; set; }
    public double LavaRadius { get; set; }
    public TerrainHint Terrain { get; set; }
}

public enum VolumeKind { Room, Cockpit }

public sealed class Volume
{
    public string Id { get; set; }
    public string Name { get; set; }
    public VolumeKind Kind { get; set; }
    public Pos Min { get; set; }
    public Pos Max { get; set; }
    public double Temperature { get; set; }

    public bool Contains(Pos p) =>
        p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y - 0.5 && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
}

public sealed class StartData
{
    public Pos Position { get; set; }
    public double Food { get; set; } = 1;
    public string Suit { get; set; }
}

public sealed class PlanetData
{
    public string Name { get; set; }
    public double DayLengthSeconds { get; set; }
    public double BaseTemperature { get; set; }
    public double OxygenPercent { get; set; }
    public WeatherRules Weather { get; set; } = new();
    public List<Zone> Zones { get; set; } = new();
    public List<Volume> Volumes { get; set; } = new();
    public StartData Start { get; set; } = new();

    public Zone Zone(string id) => Zones.First(z => z.Id == id);
}
