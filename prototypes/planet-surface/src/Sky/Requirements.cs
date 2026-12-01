using System;
using GalHack.Stars;
using Planets.Gen;

namespace PlanetSurface.Skies;

/// <summary>
/// What a system must hold, as data any system can carry into the one generator (<see cref="StarSystem.Generate"/>; T2.9). A fact
/// it fixes is fixed before the roll; every fact it leaves out is rolled as for any system. <see cref="StarSystem.Meets"/> says
/// whether a system holds them. The start's set (<see cref="Start"/>) is the one carried today: a new game's star is found by its
/// search half (<see cref="Stars"/>, <see cref="Depth"/>), and its system is generated carrying it.
/// </summary>
public sealed record Requirements
{
    /// <summary>The kinds its star may be (the search only); empty: any.</summary>
    public StarKind[] Stars { get; init; } = Array.Empty<StarKind>();

    /// <summary>Where in the galaxy its star stands (the search only): 0 the rim, the arms' outer tips; 1 the core.</summary>
    public float Depth { get; init; }

    /// <summary>Its anchor world's kind, or null for its star's own pick.</summary>
    public Archetype? Archetype { get; init; }
    public int? Variant { get; init; }

    /// <summary>Whether its anchor world has no air, or null for the size rule.</summary>
    public bool? Airless { get; init; }

    /// <summary>Its anchor world's size, km, or null for a rolled one.</summary>
    public int? WidthKm { get; init; }

    /// <summary>A vacuum moon in thruster reach of the anchor, holding the warp drive's materials and warp fuel, marked for them.</summary>
    public bool VacuumMoon { get; init; }

    /// <summary>A ruined town by its anchor's landing site, the country round it quiet: no living settlement or blast site near, the strikes sparing it.</summary>
    public bool StartTown { get; init; }

    /// <summary>No faction holds ground on its anchor: their places only as ruins of the old days, no stellar tech brought in, someone to find.</summary>
    public bool NoFactionGround { get; init; }

    /// <summary>Its orbits' salvage theme (poi-generator data/orbit.txt), or null for the default's.</summary>
    public string SalvageTheme { get; init; }

    /// <summary>Nothing required: a system as its star makes it.</summary>
    public static readonly Requirements None = new();

    /// <summary>
    /// A new game's start (DESIGN, docs/solar-systems.md section 8): a G or K star at <paramref name="depth"/> (the rim unless a
    /// new game asked for deeper), its anchor the chosen kind (any its star suits when null), airless if <paramref name="vacuum"/>
    /// or barren and with its kind's air if not, the chosen size, with a vacuum moon in thruster reach; a ruined town by the
    /// landing in quiet country, no faction holding ground; salvage close by in orbit.
    /// </summary>
    /// <summary>
    /// What the world's ground never holds: place families and region kinds. A layer value that brings any of them is never
    /// rolled for the world, and no family named stands there. A start's: no crashed ship (owner, 1 Dec: "wrecked ships
    /// shouldn't be in the starter world POI list"; their loot carries drive materials, so those are found by exploring).
    /// </summary>
    public string[] GroundWithout { get; init; } = Array.Empty<string>();

    public static Requirements Start(Archetype? archetype, int? variant, bool vacuum, int widthKm, float depth) => new()
    {
        GroundWithout = new[] { "crashed_freighter", "wreck_field" },
        Stars = new[] { StarKind.YellowDwarf, StarKind.OrangeDwarf }, Depth = depth,
        Archetype = archetype, Variant = archetype == null ? null : variant, Airless = vacuum || archetype == Planets.Gen.Archetype.Barren,
        WidthKm = widthKm, VacuumMoon = true, StartTown = true, NoFactionGround = true, SalvageTheme = "start",
    };
}
