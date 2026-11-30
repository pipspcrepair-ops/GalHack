using System;
using System.Collections.Generic;
using System.Linq;

namespace Planets.Gen;

/// <summary>A world's kind. Barren: a body with no air at all (regolith, icy or metal, <see cref="Archetypes.BarrenVariant"/>), every airless moon and small world.</summary>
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
public enum WorldKind { Planet, Moon, Start }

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

/// <summary>Everything needed to regenerate a planet exactly. Sizes are in kilometres.</summary>
public sealed record PlanetSpec(ulong Seed, Archetype Archetype, int Variant, Modifier Modifiers, int WidthKm = 16)
{
    /// <summary>The star whose light it gets (<see cref="GalHack.Stars.StarModel"/>): its system's.</summary>
    public GalHack.Stars.StarKind Star { get; init; }

    /// <summary>Its air (<see cref="Planets.Gen.Air"/>), rolled with it.</summary>
    public Air Air { get; init; }

    public const int VariantCount = 2;
    public static readonly int[] Widths = { 8, 16, 32, 64 };
    public const Modifier TerrainModifiers =
        Modifier.Archipelago | Modifier.Highlands | Modifier.Cratered | Modifier.Mesas | Modifier.Canyons;

    /// <summary>Maps are twice as wide as they are tall, so they wrap onto a sphere without stretching.</summary>
    public int HeightKm => WidthKm / 2;
    public double WidthMeters => WidthKm * 1000.0;
    public double HeightMeters => HeightKm * 1000.0;

    public bool Has(Modifier modifier) => (Modifiers & modifier) != 0;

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

    /// <summary>
    /// This world's air thickness at sea level: 0 in vacuum, else rolled from its seed inside its size class's range
    /// (<see cref="AirThicknessRanges"/>; the same seed, the same air). The one value its sky, its globe's air shell and the air
    /// a body breathes on it read, beside its air kind (<c>SkySystem.Air</c>, <c>SkySystem.Thickness</c>).
    /// </summary>
    public float AirThickness
    {
        get
        {
            if (Airless) return 0f;
            var (low, high) = AirThicknessRanges[SizeClass];
            return low + (high - low) * new Rng(Hash.Of(Seed, 0x41495254)).NextFloat();
        }
    }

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
    /// Whether natural impact craters stay on a kind of world: one with no air or water to wear them away.
    /// A barren body always keeps them; an ice or lava world only when it lost its air (a tidally heated moon,
    /// <see cref="Modifier.Cratered"/>). A desert is never airless (owner, 22 Nov: an airless moon is a grey
    /// cratered moonscape, never dunes), nor is a living world: air, weather and seas erode and fill old impacts.
    /// A war's blast craters are something else: they go on the war's targets (the POI generator's strikes).
    /// </summary>
    public static bool Craters(Archetype archetype) => archetype is Archetype.Barren or Archetype.Ice or Archetype.Lava;

    /// <summary>
    /// No air to speak of: a barren body, or an ice or lava world that kept its craters for want of air.
    /// The one rule the flora, the creatures and the slice all read, so they can't disagree.
    /// </summary>
    public bool Airless => Has(Modifier.Cratered) && Craters(Archetype);

    /// <summary>
    /// A planet of the given archetype with 1-2 modifiers rolled from the seed (craters only where the archetype keeps them).
    /// <paramref name="airless"/>: whether it has air, when its place already decided (a system's body); else as rolled.
    /// </summary>
    public static PlanetSpec Roll(ulong seed, Archetype archetype, int variant, int widthKm = 16, bool? airless = null)
    {
        var spec = new PlanetSpec(seed, archetype, variant, RollModifiers(seed, 0, archetype, airless), widthKm);
        return spec with { Star = StarFor(seed, archetype, variant), Air = spec.Airless ? Air.None : new Air(KindOf(archetype, variant), spec.AirThickness) };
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
        float r = new Rng(Hash.Of(seed, 0x534B59, (long)archetype, variant)).NextFloat();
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
    /// a 32 km world's are 8 km 1 in 9 and 16 km 8 in 9, and an 8 km world has none. A start world is
    /// always 16x8 km. Separate from <see cref="Roll"/>'s width, so a caller that names a size keeps it.
    /// </summary>
    public static int RollWidthKm(ulong seed, WorldKind kind = WorldKind.Planet, int parentWidthKm = int.MaxValue)
    {
        if (kind == WorldKind.Start) return StartWidthKm;
        int last = kind == WorldKind.Moon ? Array.FindLastIndex(Widths, w => w < parentWidthKm) : Widths.Length - 1;
        if (last < 0) throw new ArgumentException($"no world is small enough to be a moon of a {parentWidthKm} km one");
        float roll = new Rng(Hash.Of(seed, 0x53495A45)).NextFloat() * SizeOdds.Take(last + 1).Sum();
        for (int i = 0; i < last; i++)
            if ((roll -= SizeOdds[i]) < 0f) return Widths[i];
        return Widths[last];
    }

    static readonly float[] SizeOdds = { 0.05f, 0.4f, 0.5f, 0.05f };

    /// <summary>Whether a world of this width can have moons: something smaller than it must exist.</summary>
    public static bool HoldsMoons(int widthKm) => widthKm > Widths[0];

    /// <summary>A planet with its modifiers and its size both rolled from the seed.</summary>
    public static PlanetSpec RollSized(ulong seed, Archetype archetype, int variant, WorldKind kind = WorldKind.Planet) =>
        Roll(seed, archetype, variant, RollWidthKm(seed, kind));

    /// <summary>
    /// 1-2 distinct modifiers. Different rerolls of the same seed give different sets. The one air rule goes through here
    /// (docs/solar-systems.md 8): where craters stay (<see cref="Craters"/>), <see cref="Modifier.Cratered"/> is the mark of a
    /// world with no air (<see cref="Airless"/>), on as <paramref name="airless"/> says when that is known, else as rolled; and a
    /// world with no air has no weather, so no perpetual storm. A barren body is its craters alone. What one of those rules
    /// takes off is replaced by the next of the rest, so every other world rolls as it always did.
    /// </summary>
    public static Modifier RollModifiers(ulong seed, int reroll, Archetype? archetype = null, bool? airless = null)
    {
        // A barren body is its craters: no mesas, canyons or seas (there was never weather or water to make them), no storm in its black sky.
        if (archetype == Archetype.Barren) return Modifier.Cratered;
        var rng = new Rng(Hash.Of(seed, 0x6D6F64, reroll));
        var all = (Modifier[])Enum.GetValues(typeof(Modifier));
        var pool = new List<Modifier>();
        foreach (Modifier m in all) if (m != Modifier.None) pool.Add(m);

        int count = rng.NextFloat() < 0.55f ? 1 : 2;
        Modifier result = Modifier.None;
        for (int i = 0; i < count; i++)
        {
            int pick = rng.Next(pool.Count);
            result |= pool[pick];
            pool.RemoveAt(pick);
        }
        bool none = (archetype is not Archetype a || Craters(a)) && (airless ?? (result & Modifier.Cratered) != 0);
        Modifier off = none ? Modifier.PerpetualStorm : Modifier.Cratered;
        if ((result & off) != 0)
        {
            result &= ~off;
            result |= pool[rng.Next(pool.Count)];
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
