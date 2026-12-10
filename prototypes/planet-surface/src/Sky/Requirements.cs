using System;
using GalHack.Stars;
using Planets.Gen;
using PoiGenerator.Gen;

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

    /// <summary>
    /// The places its anchor's ground must hold (<see cref="PlaceWant"/>), each set down by its family's own rule before the plan's,
    /// in this order, round the landing site. The world's roll and plan draw nothing for them: the same world with and without a
    /// want differs only where the want stands. One that cannot stand fails the build by name.
    /// </summary>
    public PlaceWant[] Places { get; init; } = Array.Empty<PlaceWant>();

    public static Requirements Start(Archetype? archetype, int? variant, bool vacuum, int widthKm, float depth) => new()
    {
        GroundWithout = new[] { "crashed_freighter", "wreck_field" },
        Stars = new[] { StarKind.YellowDwarf, StarKind.OrangeDwarf }, Depth = depth,
        Archetype = archetype, Variant = archetype == null ? null : variant, Airless = vacuum || archetype == Planets.Gen.Archetype.Barren,
        WidthKm = widthKm, VacuumMoon = true, StartTown = true, NoFactionGround = true, SalvageTheme = "start",
    };
}

/// <summary>
/// A place a world must hold (<see cref="Requirements.Places"/>): its family, and whatever of it is fixed; each fact left null is
/// rolled as for any place. It stands nearest the landing site its family's rule allows within its band of metres from the landing
/// site (<see cref="From"/> null: the rule's own, 700 m out for a place, 2 km for a typed one).
/// </summary>
public sealed record PlaceWant(string Family)
{
    /// <summary>A typed family's type (airport, airstrip...), or null for the one its world's age picks.</summary>
    public string Type { get; init; }
    public int? Variant { get; init; }
    public PoiState? State { get; init; }
    /// <summary>Who holds it, or null as rolled.</summary>
    public OccupancyRoll Occupancy { get; init; }
    /// <summary>Its people's temper, or null as its spawn rolls it.</summary>
    public Mood? Mood { get; init; }
    public float? From { get; init; }
    public float To { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// A want as the command line gives it (<c>--place=family[,type=][,variant=][,state=][,who=][,mood=][,from=][,to=]</c>), or
    /// null with why.
    /// </summary>
    public static PlaceWant Parse(string text, out string why)
    {
        why = null;
        string[] parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0].Contains('=')) { why = "a family first"; return null; }
        var want = new PlaceWant(parts[0]);
        foreach (string part in parts[1..])
        {
            string[] kv = part.Split('=', 2);
            string key = kv[0].ToLowerInvariant(), value = kv.Length > 1 ? kv[1] : "";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            switch (key)
            {
                case "type": want = want with { Type = value }; break;
                case "variant" when int.TryParse(value, out int v): want = want with { Variant = v }; break;
                case "state" when Enum.TryParse(value, true, out PoiState st): want = want with { State = st }; break;
                case "who" when Enum.TryParse(value, true, out Occupant who): want = want with { Occupancy = new OccupancyRoll(who) }; break;
                case "mood" when Enum.TryParse(value, true, out Mood m): want = want with { Mood = m }; break;
                case "from" when float.TryParse(value, System.Globalization.NumberStyles.Float, ci, out float f): want = want with { From = f }; break;
                case "to" when float.TryParse(value, System.Globalization.NumberStyles.Float, ci, out float t): want = want with { To = t }; break;
                default: why = $"{part}: not type, variant, state, who, mood, from or to with a value they take"; return null;
            }
        }
        return want;
    }

    public override string ToString() => Family + (Type != null ? $" as {Type}" : "") + (Variant is int v ? $" variant {v}" : "") + (State is PoiState s ? $", {s}" : "")
        + (Occupancy != null ? $", held by {Occupancy}" : "") + (Mood is Mood m ? $", {m}" : "") + (From is float f ? $", from {f:F0} m" : "") + (float.IsFinite(To) ? $", within {To:F0} m" : "");
}
