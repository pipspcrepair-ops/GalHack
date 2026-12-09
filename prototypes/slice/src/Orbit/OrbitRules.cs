using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Slice.Game;

namespace Slice.Orbit;

/// <summary>The slice's orbit numbers (data/orbit.json): the globe, the crossings, the wrecks and space itself.</summary>
public sealed class OrbitRules
{
    public GlobeRules Globe { get; set; } = new();
    public CrossingRules Crossing { get; set; } = new();
    public WreckRules Wrecks { get; set; } = new();
    public SpaceRules Space { get; set; } = new();

    public sealed class GlobeRules
    {
        public double RadiusScale { get; set; } = 1.0;
        public double Atmosphere { get; set; } = 0.075;
        public int Segments { get; set; } = 192;
        public int Rings { get; set; } = 96;
        public int TextureWidth { get; set; } = 4096;
        public double TexelMetres { get; set; } = 4.0;
        public double NearMetres { get; set; } = 2.0;
        public int NearTexels { get; set; } = 1536;
        public int CloudWidth { get; set; } = 1024;
        public double CloudHeight { get; set; } = 0.012;
        public double ReliefFar { get; set; } = 0.12;
        public double SphereReach { get; set; } = 105;
        public double MapDaysPerTurn { get; set; } = 1.0;
        public double TemperateYearDays { get; set; } = 24.0;
        public double StarSkyScale { get; set; } = 3.0;
        public double CloudOpacity { get; set; } = 0.55;
        public double CloudCoverAtLeast { get; set; } = 0.38;
    }

    public sealed class CrossingRules
    {
        public Dictionary<string, float> Altitude { get; set; } = new() { ["default"] = 1060f };
        public float PreloadAt { get; set; } = 0.2f;
        public float Gap { get; set; } = 80f;
        public float FadeFrom { get; set; } = 700f;
        public float Band { get; set; } = 1000f;
        public float SwapFrom { get; set; } = 960f;
        public float FlatCurve { get; set; } = 300000f;
        public float MapWrapsBy { get; set; } = 2400f;
        public float StreamAhead { get; set; } = 1.5f;
    }

    public sealed class WreckRules
    {
        public float[] Near { get; set; } = { 260f, 1500f };
        public float[] Orbit { get; set; } = { 1500f, 4200f };
        public float MaxLatitude { get; set; } = 55f;
        public double SalvageReturn { get; set; } = 0.33;
        public float SalvageSecondsPerTonne { get; set; } = 0.6f;
        public float SalvageMinSeconds { get; set; } = 1.2f;
        public float SalvageReach { get; set; } = 4f;
        /// <summary>Per salvage grade: (item, least, most) rolls for each container block.</summary>
        public Dictionary<string, List<JsonElement[]>> Loot { get; set; } = new();
    }

    public sealed class SpaceRules
    {
        public float CameraFar { get; set; } = 60000f;
        public float MoonDistance { get; set; } = 40000f;
        public float[] Ambient { get; set; } = { 0.035f, 0.038f, 0.055f };
        public float SunEnergy { get; set; } = 1.6f;
        public double VacuumC { get; set; } = 4;
        public double Radiation { get; set; } = 0.4;
        /// <summary>Space's own air, what a suit or a room out in it has outside: none, at its temperature and radiation.</summary>
        public SurvivalVitals.Model.Exposure Vacuum => new(VacuumC, 0, Radiation, null, "Space", double.PositiveInfinity);
        /// <summary>The jetpack in zero g: the top speed it pushes to, with sprint held, and how hard, m/s and m/s².</summary>
        public float JetpackSpeed { get; set; } = 12f;
        public float JetpackSprint { get; set; } = 20f;
        public float JetpackAccel { get; set; } = 8f;
        /// <summary>How far past the top of a moon's crossing band its reach ends, m: within it a moon carries what is near it along, and it is the body below.</summary>
        public float ReachPast { get; set; } = 2500f;
        /// <summary>
        /// An orbit world's radius round its fixed centre, m (owner, 2 Dec: a float's step is 3.9 mm out to here, as at a surface map's
        /// far edge). The one figure every world's extent comes from: which moons stay in their planet's world (<see cref="Slice.Worlds.WorldManager.Stays"/>;
        /// any farther one is reached by warp), and the edge that holds what flies on past it (<see cref="OrbitZone.HoldAtEdge"/>).
        /// </summary>
        public float ZoneRadius { get; set; } = 64000f;
        /// <summary>A moon's own globe fades in over its far look between these distances from its ground, m.</summary>
        public float[] MoonGlobeFrom { get; set; } = { 9000f, 7000f };
        /// <summary>A moon's surface starts being made once you are this near its ground, m: a few minutes out at a small vessel's top speed (the thruster moon's is made from the start).</summary>
        public float MakeMoonWithin { get; set; } = 45000f;
    }

    public FoldRules Fold { get; set; } = new();

    public sealed class FoldRules
    {
        /// <summary>The least time in a fold's tunnel, s: longer still while the destination is made.</summary>
        public double Tunnel { get; set; } = 4;
    }

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static OrbitRules Parse(string json) =>
        JsonSerializer.Deserialize<OrbitRules>(json, Json) ?? throw new InvalidDataException("empty orbit.json");

    static OrbitRules _shared;
    /// <summary>data/orbit.json, read once.</summary>
    public static OrbitRules Shared => _shared ??= Parse(File.ReadAllText(GameData.Own("data/orbit.json")));

    /// <summary>Where orbit starts on a world, m: a hard cap, the same however tall its peaks (the design keeps the land under it).</summary>
    public float OrbitAltitude(string airKind) =>
        Crossing.Altitude.TryGetValue(airKind, out float a) ? a : Crossing.Altitude["default"];

    /// <summary>The loot rolls for a salvage grade (scrap if the grade has none).</summary>
    public IEnumerable<(string item, int least, int most)> LootFor(string grade)
    {
        if (!Wrecks.Loot.TryGetValue(grade ?? "", out List<JsonElement[]> rows) && !Wrecks.Loot.TryGetValue("scrap", out rows)) yield break;
        foreach (JsonElement[] row in rows)
            yield return (row[0].GetString(), row[1].GetInt32(), row[2].GetInt32());
    }

    /// <summary>The drives a wreck's kind can have had (its orbit.txt or families.txt tags): each has its own loot table of its materials.</summary>
    public static readonly string[] Drives = { "warp_drive", "fold_drive" };

    /// <summary>
    /// A wreck's hold, every wreck's alike (orbit's derelicts, a world's crashed hulks): <paramref name="rolls"/> rolls of its grade's
    /// table (the nth roll's grade <paramref name="grade"/>(n)), and where it has a hold, one of the table of each drive its kind had
    /// (<see cref="Drives"/>: starsilver for a warp drive, fold crystal for a fold drive; #746).
    /// </summary>
    public void Hold(GalHack.Items.Bill into, int rolls, Func<int, string> grade, IEnumerable<string> tags, Random rng, GalHack.Items.ItemCatalogue items)
    {
        for (int i = 0; i < rolls; i++) Table(into, grade(i), rng, items);
        if (rolls > 0) foreach (string drive in tags.Where(Drives.Contains)) Table(into, drive, rng, items);
    }

    void Table(GalHack.Items.Bill into, string table, Random rng, GalHack.Items.ItemCatalogue items)
    {
        foreach (var (item, least, most) in LootFor(table))
        {
            if (!items.Has(item)) continue;
            int n = rng.Next(least, most + 1);
            if (n > 0) into.Add(item, n);
        }
    }
}
