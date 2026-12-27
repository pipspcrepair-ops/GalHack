using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ShipHandling.Handling;

/// <summary>
/// Every handling number, loaded from data/handling.json. Plain classes so the file maps onto
/// them one to one; the comments in the file say what each number means.
/// </summary>
public sealed class Tunables
{
    public PlanetData Planet { get; set; } = new();
    public SpeedsData Speeds { get; set; } = new();
    public TurningData Turning { get; set; } = new();
    public AssistData Assist { get; set; } = new();
    public BoostData Boost { get; set; } = new();
    public PartsData Parts { get; set; } = new();

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Parses the tunables file. The caller reads the file, so this stays engine-free.</summary>
    public static Tunables FromJson(string json) =>
        JsonSerializer.Deserialize<Tunables>(json, Options) ?? throw new InvalidOperationException("empty tunables file");

    public sealed class PlanetData
    {
        public float Gravity { get; set; } = 9.8f;
        public float AtmosphereCeiling { get; set; } = 600f;
    }

    public sealed class SpeedsData
    {
        public SpeedData Hover { get; set; } = new();
        public SpeedData Flight { get; set; } = new();
        public float Brake { get; set; }
    }

    public class SpeedData
    {
        public float TopSpeedAir { get; set; }
        public float TopSpeedSpace { get; set; }
    }

    public sealed class TurningData
    {
        public float Floor { get; set; }
        public float Top { get; set; }
        public float RollFactor { get; set; }
        public float GatherTime { get; set; }
        public float GatherMass { get; set; }
        public float GatherLoad { get; set; }
        public float GatherMost { get; set; }
        public float SettleTime { get; set; }

        /// <summary>A heavier ship takes longer over a turn, as the cube root of its own tonnes: how many times longer.</summary>
        float Heft(float own) => MathF.Max(1f, MathF.Cbrt(own / GatherMass));

        /// <summary>
        /// How long a ship takes from rest to its full turn rate, seconds: by its own weight, and a loaded one longer by the share its cargo and
        /// parked craft add to it, though no load takes it past <see cref="GatherMost"/>.
        /// </summary>
        public float Gather(float own, float loaded)
        {
            float bare = GatherTime * Heft(own);
            return own > 0f ? MathF.Max(bare, MathF.Min(GatherMost, bare * (1f + GatherLoad * (loaded / own - 1f)))) : bare;
        }

        /// <summary>How long it takes from its full turn rate to rest, seconds: by its own weight alone, so a load never carries its nose further past where it is let go.</summary>
        public float Settle(float own) => SettleTime * Heft(own);
    }

    public sealed class AssistData
    {
        public float MinBrake { get; set; }
        public float EaseRate { get; set; }
        public float StopBelow { get; set; }
        public float CruiseRate { get; set; }
    }

    public sealed class BoostData
    {
        public float Multiplier { get; set; }
        public float Duration { get; set; }
        public float Cooldown { get; set; }
    }

    public sealed class PartsData
    {
        public Dictionary<string, ThrusterPart> Thrusters { get; set; } = new();
        public Dictionary<string, GyroPart> Gyros { get; set; } = new();
        public Dictionary<string, HoverPart> HoverEngines { get; set; } = new();
        public Dictionary<string, GearPart> LandingGear { get; set; } = new();
    }

    public sealed class ThrusterPart
    {
        public float Thrust { get; set; }
        public float Mass { get; set; }
    }

    public sealed class GyroPart
    {
        public float Torque { get; set; }
        public float Mass { get; set; }
    }

    public sealed class HoverPart
    {
        public float Lift { get; set; }
        public float RideHeight { get; set; }
        public float Mass { get; set; }
    }

    public sealed class GearPart
    {
        public float Length { get; set; }
        public float Mass { get; set; }
    }
}
