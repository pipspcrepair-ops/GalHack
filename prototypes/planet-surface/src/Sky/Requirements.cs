using System;
using GalHack.Stars;
using Planets.Gen;
using PoiGenerator.Gen;

namespace PlanetSurface.Skies;

/// <summary>
/// What a system must hold, as data any system can carry into the one generator (<see cref="StarSystem.Generate"/>; T2.9). A fact
/// it fixes is fixed before the roll; every fact it leaves out is rolled as for any system. <see cref="StarSystem.Meets"/> says
/// whether a system holds them. A new game's set (<see cref="Start"/>) fixes nothing of the system: its search half
/// (<see cref="Stars"/>, <see cref="Depth"/>) is where the start's search looks, and its one place is the bunker.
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

    /// <summary>Nothing required: a system as its star makes it.</summary>
    public static readonly Requirements None = new();

    /// <summary>
    /// The places the ground of the world its set is built for must hold (<see cref="PlaceWant"/>; the body its start is on, PlanetSurface.World.StartPlace), each set down by its family's own rule before the plan's
    /// (one whose rule needs what stands, siting buried, after them), in this order, round the landing site. The world's roll and
    /// plan draw nothing for them; the plan's places keep clear of them, and what is planned round the places (roads, a city,
    /// strikes, ruins) takes them as any place. One that cannot stand fails the build by name.
    /// </summary>
    public PlaceWant[] Places { get; init; } = Array.Empty<PlaceWant>();

    /// <summary>
    /// A new game's start (DESIGN, docs/solar-systems.md section 8): searched for at <paramref name="depth"/> (the rim unless a new
    /// game asked for deeper), its system and its world fixed in nothing (decisions.md: a start world is an ordinary world, which the
    /// search picks and nothing makes); and the sleepers' bunker, where every sleeper wakes (the start's one want: sleeper_bunker).
    /// A test or a custom start fixes more onto it (kind, air, size, star), each a requirement before the roll.
    /// </summary>
    public static Requirements Start(float depth) => new() { Depth = depth, Places = new[] { Bunker } };

    /// <summary>
    /// This set with its anchor's kind fixed (a test's or a custom start, before the roll), with its kind's air: none on barren, its
    /// own on the rest. A null kind fixes nothing.
    /// </summary>
    public Requirements OfKind(Archetype? kind, int variant) =>
        kind is { } k ? this with { Archetype = k, Variant = variant, Airless = k == Planets.Gen.Archetype.Barren } : this;

    /// <summary>The start's one want: the sleepers' bunker, sited by its family's rule (siting buried).</summary>
    public static readonly PlaceWant Bunker = new("sleeper_bunker");
}

/// <summary>
/// A place a world must hold (<see cref="Requirements.Places"/>): its family, and whatever of it is fixed; each fact left null is
/// rolled as for any place. It stands nearest the landing site its family's rule allows within its band of metres from the landing
/// site (<see cref="From"/> null: no near edge; its search starts where its rule does, 700 m out for a place, 2 km for a typed one).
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
