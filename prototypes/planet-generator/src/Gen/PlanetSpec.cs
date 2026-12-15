using System;
using System.Collections.Generic;
using System.Linq;

namespace Planets.Gen;

/// <summary>A world's kind. Barren: a body with no air at all (regolith, icy or metal, <see cref="Archetypes.Pick"/>), every airless moon and small world.</summary>
public enum Archetype { Temperate, Arid, Ice, Lava, Alien, Barren }

/// <summary>
/// Planet modifiers. The first five change the terrain; the last three only change the look
/// (sky tint, clouds, night glow), so they never affect generation or the map hash.
/// </summary>
[Flags]
public enum Modifier
{
    None = 0,
    Archipelago = 1 << 0,
    Highlands = 1 << 1,
    Cratered = 1 << 2,
    Mesas = 1 << 3,
    Canyons = 1 << 4,
    RingedSky = 1 << 5,
    PerpetualStorm = 1 << 6,
    GlowingNights = 1 << 7,
}

/// <summary>What a world is, for its size roll (<see cref="PlanetSpec.RollWidthKm"/>).</summary>
public enum WorldKind { Planet, Moon }

/// <summary>A world's kind of air; <see cref="None"/> for a body with none.</summary>
public enum AirKind { Thin, Breathable, Humid, Dusty, Ash, Sulfurous, Exotic, None }

/// <summary>
/// A body's air, one fact of its record (T2.9): its kind and how thick it is at sea level against a normal world's 1, rolled once
/// with the body and read from here by everything that breathes it, lights it or draws it.
/// </summary>
public readonly record struct Air(AirKind Kind, float Thickness)
{
    /// <summary>No air at all.</summary>
    public static readonly Air None = new(AirKind.None, 0f);

    public bool Present => Kind != AirKind.None;
}

/// <summary>
/// A body's sea, one fact of its record (T2.9): where its liquid's surface stands in the world's frame (m), the share of its
/// ground above that, and what the liquid is (<see cref="Planets.Gen.Liquid.None"/> on a body with none: its basins are dry).
/// The generator builds every world's ground round its own waterline and stands it at <see cref="Level"/>; everything that asks
/// where the sea is reads it here. Every body's level is 0 until landscape mixing rolls others (F11).
/// </summary>
public readonly record struct Sea(float Level, float LandShare, Liquid Liquid)
{
    public bool Present => Liquid != Liquid.None;
}

/// <summary>
/// Everything needed to regenerate a planet exactly: a body's record (T2.9), each fact rolled once by <see cref="Roll"/> and read
/// from here, never derived again by its readers. Sizes are in kilometres.
/// </summary>
public sealed record PlanetSpec(ulong Seed, Archetype Archetype, int Variant, Modifier Modifiers, int WidthKm = 16)
{
    /// <summary>The star whose light it gets (<see cref="GalHack.Stars.StarModel"/>): its system's. Its palette, its sky and its sun read it.</summary>
    public required GalHack.Stars.StarKind Star { get; init; }

    /// <summary>Its air (<see cref="Planets.Gen.Air"/>): none, or its kind and thickness. Everything that breathes, lights or draws it reads it.</summary>
    public required Air Air { get; init; }

    /// <summary>Its sea (<see cref="Planets.Gen.Sea"/>): its level, its land share and its liquid. The generator and everything that asks where the water is read it.</summary>
    public required Sea Sea { get; init; }

    /// <summary>Its sunlight (<see cref="Planets.Gen.Sunlight"/>): its habitable distance, its tilt and whether it is locked. Its one climate is made from it (<see cref="ClimateField"/>).</summary>
    public required Sunlight Sunlight { get; init; }

    /// <summary>
    /// The deposit kinds its system added to its ground, one bit a <see cref="DepositKind"/> (T2.11: a kind on
    /// <see cref="DepositField.WayOut"/> no body in its system held); laid with its drive kinds (<see cref="DepositField.DriveKinds"/>).
    /// </summary>
    public int Added { get; init; }

    public const int VariantCount = 2;
    public static readonly int[] Widths = { 8, 16, 32, 64 };
    public const Modifier TerrainModifiers =
        Modifier.Archipelago | Modifier.Highlands | Modifier.Cratered | Modifier.Mesas | Modifier.Canyons;

    /// <summary>Maps are twice as wide as they are tall, so they wrap onto a sphere without stretching.</summary>
    public int HeightKm => WidthKm / 2;
    public double WidthMeters => WidthKm * 1000.0;
    public double HeightMeters => HeightKm * 1000.0;

    public bool Has(Modifier modifier) => (Modifiers & modifier) != 0;

    /// <summary>
    /// The share of its height each polar cap takes at its map edge, where no places, roads or infrastructure are planned
    /// (decisions.md "Polar caps", 13 Dec, and "Polar bands follow Empyrion's", 15 Dec): 10%, the latitudes past 72 degrees, where
    /// Empyrion's PoleEdge band starts and its POI spawns stop. Landing, the bunker, the region plan, seating and routing read it.
    /// </summary>
    public double PolarCap { get; init; } = DefaultPolarCap;

    public const double DefaultPolarCap = 0.10;

    /// <summary>
    /// The share of its height the level ice plateau takes at each map edge, inside the polar cap, where the crossing meets matching
    /// ground (decisions.md "Polar caps" and "Polar bands follow Empyrion's"): 1.25%, the last 2.5% of latitude, past about 88 degrees,
    /// where Empyrion's Pole biome starts. T2.10 builds the plateau on it; between it and the cap's edge the land keeps its own ground.
    /// </summary>
    public double PolarPlateau { get; init; } = 0.0125;

    /// <summary>How far each polar cap reaches in from its map edge, metres.</summary>
    public double CapMeters => HeightMeters * PolarCap;

    /// <summary>Whether ground from <paramref name="reach"/> north to as far south of a latitude (y, metres) runs into either polar cap.</summary>
    public bool Polar(double y, double reach = 0) => y - reach < CapMeters || y + reach > HeightMeters - CapMeters;

    /// <summary>The width every start world has, km: gravity is measured against it.</summary>
    public const int StartWidthKm = 16;

    /// <summary>
    /// Surface gravity in g by size class, beside <see cref="Widths"/> (owner, 22 Nov: from size alone; the start
    /// size 1 g, the largest 5 g, moons as low as 0.2 g). The one table every fall and thrust reads.
    /// </summary>
    public static readonly float[] Gravities = { 0.2f, 1.0f, 2.2f, 5.0f };

    /// <summary>The chance a world of each size class has no air (owner, 22 Nov: the smallest about 95%, too light to hold it; the largest never).</summary>
    public static readonly float[] VacuumChances = { 0.95f, 0.6f, 0.25f, 0f };

    /// <summary>
    /// The range a world's air thickness is rolled in, by size class, beside <see cref="Widths"/>, against a normal world's 1
    /// (owner, 22 Nov: air density grows with size; 30 Nov: it varies within each size class, thin on the smallest that keep
    /// any, dense on the largest).
    /// </summary>
    public static readonly (float Low, float High)[] AirThicknessRanges = { (0.4f, 0.7f), (0.75f, 1.2f), (1.1f, 1.7f), (1.6f, 2.4f) };

    /// <summary>A width's size class: its place in <see cref="Widths"/> and the tables beside it.</summary>
    public static int ClassOf(int widthKm) => Math.Max(0, Array.FindLastIndex(Widths, w => w <= widthKm));

    public int SizeClass => ClassOf(WidthKm);

    /// <summary>The gravity from which a world is dangerous (Empyrion's high-gravity worlds pull 25 or more against its usual 5 to 12): 32 km worlds and up.</summary>
    public const float DangerousGravity = 1.8f;

    /// <summary>Surface gravity against a start world's (1 g), from <see cref="Gravities"/>.</summary>
    public float GravityScale => Gravities[SizeClass];

    /// <summary>Whether a world of this width is a dangerous high-gravity one: they hold fold fuel and fold drive materials.</summary>
    public static bool Heavy(int widthKm) => Gravities[ClassOf(widthKm)] >= DangerousGravity;

    public bool HighGravity => Heavy(WidthKm);

    /// <summary>
    /// Whether natural impact craters stay on a kind of world with no air: nothing wears them away. A barren body always keeps
    /// them; an ice or lava world when it has no air (a giant's tidally heated moon). A desert is never airless (owner, 22 Nov: an
    /// airless moon is a grey cratered moonscape, never dunes), nor is a living world. The roll marks them with
    /// <see cref="Modifier.Cratered"/>, which only the terrain reads. A war's blast craters are something else: they go on the
    /// war's targets (the POI generator's strikes).
    /// </summary>
    public static bool Craters(Archetype archetype) => archetype is Archetype.Barren or Archetype.Ice or Archetype.Lava;

    /// <summary>No air at all: its record's <see cref="Air"/>. The one fact the flora, the creatures, the sky and the slice read.</summary>
    public bool Airless => !Air.Present;

    /// <summary>
    /// A body's record, rolled once from its seed: 1-2 modifiers (craters where it has no air and its kind keeps them), its air
    /// (none, or its kind's air at a thickness rolled inside its size class's range, <see cref="AirThicknessRanges"/>) and its star.
    /// <paramref name="airless"/>: whether it has air, when its system rolled that by its size (<see cref="RollsAirless"/>) or a
    /// requirement fixed it; none given, a world of a chosen kind has its kind's air (a barren body none, every other kind some).
    /// <paramref name="thickness"/>: its air's thickness, when its system rolled it before its look was picked; none given, its seed's
    /// (<see cref="ThicknessOf"/>).
    /// <paramref name="star"/>: its system's star; none given, the one a world of its type is found under (until T2.9 S3, where every
    /// world comes from its system). <paramref name="sunlight"/>: its place round that star; none given, its type's own
    /// (<see cref="Sunlight.Home"/>).
    /// </summary>
    public static PlanetSpec Roll(ulong seed, Archetype archetype, int variant, int widthKm = 16, bool? airless = null, GalHack.Stars.StarKind? star = null, Sunlight? sunlight = null, float? thickness = null)
    {
        bool none = airless ?? archetype == Archetype.Barren;
        Modifier modifiers = RollModifiers(seed, 0, archetype, none);
        ArchetypeDef def = Archetypes.Get(archetype, variant);
        Air air = none ? Air.None : new Air(KindOf(archetype, variant), thickness ?? ThicknessOf(seed, widthKm));
        return new PlanetSpec(seed, archetype, variant, modifiers, widthKm)
        {
            Star = star ?? StarFor(seed, archetype, variant),
            Air = air,
            Sea = new Sea(0f, LandShareOf(seed, def, modifiers), none ? Liquid.None : def.Liquid),
            Sunlight = sunlight ?? Sunlight.Home(seed, def, air.Thickness),
        };
    }

    /// <summary>The share of its ground above its sea level, rolled from its seed inside its type's band; an archipelago sits low in it: many small islands.</summary>
    static float LandShareOf(ulong seed, ArchetypeDef def, Modifier modifiers)
    {
        var rng = new Rng(Hash.Of(seed, 0x4C414E44));
        float t = (modifiers & Modifier.Archipelago) != 0 ? rng.Range(0.1f, 0.4f) : rng.Range(0.15f, 0.85f);
        return Mathx.Lerp(def.LandMin, def.LandMax, t);
    }

    /// <summary>Whether a body of this size has no air, rolled from its seed (owner, 22 Nov: <see cref="VacuumChances"/>, the smallest almost all vacuum, the largest never).</summary>
    public static bool RollsAirless(ulong seed, int widthKm) => new Rng(Hash.Of(seed, 0x564143)).Float() < VacuumChances[ClassOf(widthKm)];

    /// <summary>Its air's thickness at sea level, rolled from its seed inside its size class's range (owner, 30 Nov): the same seed, the same air.</summary>
    public static float ThicknessOf(ulong seed, int widthKm)
    {
        var (low, high) = AirThicknessRanges[ClassOf(widthKm)];
        return low + (high - low) * new Rng(Hash.Of(seed, 0x41495254)).Float();
    }

    /// <summary>A world's kind of air, from its type and variant.</summary>
    static AirKind KindOf(Archetype archetype, int variant) => (archetype, variant) switch
    {
        (Archetype.Temperate, 0) => AirKind.Breathable,
        (Archetype.Temperate, _) => AirKind.Humid,
        (Archetype.Arid, _) => AirKind.Dusty,
        (Archetype.Ice, 0) => AirKind.Thin,
        (Archetype.Ice, _) => AirKind.Humid,
        (Archetype.Lava, 0) => AirKind.Ash,
        (Archetype.Lava, _) => AirKind.Sulfurous,
        _ => AirKind.Exotic,
    };

    /// <summary>The star a world of this type is found under, rolled from its seed (until the galaxy gives every body its system's: T2.9 S3).</summary>
    static GalHack.Stars.StarKind StarFor(ulong seed, Archetype archetype, int variant)
    {
        float r = new Rng(Hash.Of(seed, 0x534B59, (long)archetype, variant)).Float();
        return archetype switch
        {
            Archetype.Temperate => r < 0.7f ? GalHack.Stars.StarKind.YellowDwarf : GalHack.Stars.StarKind.OrangeDwarf,
            Archetype.Arid => r < 0.55f ? GalHack.Stars.StarKind.YellowDwarf : GalHack.Stars.StarKind.WhiteStar,
            Archetype.Ice => r < 0.5f ? GalHack.Stars.StarKind.WhiteStar : r < 0.75f ? GalHack.Stars.StarKind.BlueGiant : GalHack.Stars.StarKind.OrangeDwarf,
            Archetype.Lava => r < 0.5f ? GalHack.Stars.StarKind.OrangeDwarf : GalHack.Stars.StarKind.RedDwarf,
            _ => r < 0.3f ? GalHack.Stars.StarKind.BlueGiant : r < 0.55f ? GalHack.Stars.StarKind.RedDwarf : r < 0.8f ? GalHack.Stars.StarKind.WhiteStar : GalHack.Stars.StarKind.YellowDwarf,
        };
    }

    /// <summary>
    /// A world's width in km, rolled from its seed on Empyrion's planet classes 2-5 (5/40/50/5%):
    /// 8x4 km 5%, 16x8 km 40%, 32x16 km 50%, 64x32 km 5%. A moon rolls the same odds among the sizes
    /// smaller than what it orbits (owner, 22 Nov), its parent's width given (a giant's moons, any size):
    /// a 32 km world's are 8 km 1 in 9 and 16 km 8 in 9, and an 8 km world has none. Separate from <see cref="Roll"/>'s width,
    /// so a caller that names a size keeps it (a start's is the game's choice, 16 km unless asked).
    /// </summary>
    public static int RollWidthKm(ulong seed, WorldKind kind = WorldKind.Planet, int parentWidthKm = int.MaxValue)
    {
        int last = kind == WorldKind.Moon ? Array.FindLastIndex(Widths, w => w < parentWidthKm) : Widths.Length - 1;
        if (last < 0) throw new ArgumentException($"no world is small enough to be a moon of a {parentWidthKm} km one");
        float roll = new Rng(Hash.Of(seed, 0x53495A45)).Float() * SizeOdds.Take(last + 1).Sum();
        for (int i = 0; i < last; i++)
            if ((roll -= SizeOdds[i]) < 0f) return Widths[i];
        return Widths[last];
    }

    static readonly float[] SizeOdds = { 0.05f, 0.4f, 0.5f, 0.05f };

    /// <summary>Whether a world of this width can have moons: something smaller than it must exist.</summary>
    public static bool HoldsMoons(int widthKm) => widthKm > Widths[0];

    /// <summary>
    /// 1-2 distinct modifiers. Different rerolls of the same seed give different sets. A world with no air (<paramref name="airless"/>,
    /// its record's) whose kind keeps craters (<see cref="Craters"/>) is <see cref="Modifier.Cratered"/>, and no other is; a world
    /// with no air has no weather, so no perpetual storm. A barren body is its craters alone. What one of those rules takes off is
    /// replaced by the next of the rest, so every other world rolls as it always did.
    /// </summary>
    public static Modifier RollModifiers(ulong seed, int reroll, Archetype archetype, bool airless)
    {
        // A barren body is its craters: no mesas, canyons or seas (there was never weather or water to make them), no storm in its black sky.
        if (archetype == Archetype.Barren) return Modifier.Cratered;
        var rng = new Rng(Hash.Of(seed, 0x6D6F64, reroll));
        var all = (Modifier[])Enum.GetValues(typeof(Modifier));
        var pool = new List<Modifier>();
        foreach (Modifier m in all) if (m != Modifier.None) pool.Add(m);

        int count = rng.Float() < 0.55f ? 1 : 2;
        Modifier result = Modifier.None;
        for (int i = 0; i < count; i++)
        {
            int pick = rng.Below(pool.Count);
            result |= pool[pick];
            pool.RemoveAt(pick);
        }
        bool none = Craters(archetype) && airless;
        Modifier off = none ? Modifier.PerpetualStorm : Modifier.Cratered;
        if ((result & off) != 0)
        {
            result &= ~off;
            result |= pool[rng.Below(pool.Count)];
        }
        return none ? result | Modifier.Cratered : result;
    }

    public override string ToString()
    {
        var def = Archetypes.Get(Archetype, Variant);
        string mods = Modifiers == Modifier.None ? "none" : Modifiers.ToString();
        return $"{Archetype} / {def.VariantName}   seed {Seed}   {WidthKm}x{HeightKm} km   modifiers: {mods}";
    }
}
