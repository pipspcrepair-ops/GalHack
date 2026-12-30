using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Orbit;
using Slice.Worlds;

namespace Slice.Game;

/// <summary>
/// Where a run starts (<c>--start</c>): the start world's bunker; the start world rolled with no air; or a world the test
/// harness takes the sleeper to by the game's own travel once the start world is up (tests/Harness.cs), whose
/// <see cref="WorldKey"/> it makes from the galaxy then: the start system's nearest moon in the start world's orbit world, the start world's
/// orbit, or a world of another star.
/// </summary>
public enum StartAt { Starter, Vacuum, Moon, Orbit, Star }

/// <summary>
/// Which world a game is played on: its seed, the planet type and size a test or a custom start fixed (null: the start's search
/// picks the world, its size rolled), and what a new game forced onto its roll (depth, theme, fall, mid-collapse, the two eras:
/// <see cref="WorldForce"/>; null when nothing is). A new game rolls a fresh seed and fixes nothing it wasn't asked to; a saved game
/// keeps the choice it was started with (this record is what a save stores); a test plays the one the queue gives its run
/// (<see cref="Tested"/>), and the command line can pin any of it (<see cref="FromArgs"/>).
/// </summary>
public sealed record WorldChoice(ulong Seed, Archetype? Archetype, int Variant, int? WidthKm = null, WorldForce Force = null)
{
    /// <summary>The planet types the command line knows by short keys (temperate first: the easy one).</summary>
    public static readonly IReadOnlyList<(string Key, string Name, Archetype Archetype, int Variant)> Types = new[]
    {
        ("temperate", "Temperate (easy)", Planets.Gen.Archetype.Temperate, 0),
        ("ice", "Ice", Planets.Gen.Archetype.Ice, 0),
        ("swamp", "Alien swamp", Planets.Gen.Archetype.Alien, 1),
        ("arid", "Arid", Planets.Gen.Archetype.Arid, 0),
        ("lava", "Lava", Planets.Gen.Archetype.Lava, 0),
    };

    /// <summary>
    /// Every world type of the world-layer data whose terrain the planet generator makes (its
    /// <c>arch</c> names an archetype's variant): what the new-game screen and <c>--type</c> offer.
    /// </summary>
    public static IReadOnlyList<(string Id, Archetype Archetype, int Variant)> LayerTypes => _layerTypes ??= ReadLayerTypes();
    static List<(string Id, Archetype Archetype, int Variant)> _layerTypes;

    static List<(string Id, Archetype Archetype, int Variant)> ReadLayerTypes()
    {
        var made = new Dictionary<string, (Archetype, int)>();
        foreach (Archetype a in Enum.GetValues<Archetype>().Where(a => a != Planets.Gen.Archetype.Barren)) // one kind: its type follows its body
            for (int v = 0; v < PlanetSpec.VariantCount; v++)
                made[$"{a.ToString().ToLowerInvariant()}.{Archetypes.Get(a, v).VariantName.Replace(' ', '_')}"] = (a, v);
        var list = new List<(string, Archetype, int)>();
        foreach (WorldLayer l in Library.Layers)
            if (l.Kind == LayerKind.Type && l.Arch != null && made.TryGetValue(l.Arch, out var av)) list.Add((l.Id, av.Item1, av.Item2));
        return list;
    }

    /// <summary>The world-layer data (the POI catalogue's library, loaded once for the game).</summary>
    public static PoiLibrary Library => Surface.SurfaceZone.PoiCatalog.Library;

    /// <summary>
    /// The kinds a test run's world is one of, in one fixed order (T1.15): every world-layer type the generator makes terrain for
    /// (<see cref="LayerTypes"/>), then barren, an airless body's kind: one kind, as its layer type (a cratered moon, a large barren world, an ice moon) follows
    /// what its body is made of (<see cref="Archetypes.Pick"/>); then <see cref="Search"/>, a start as a played game's, its
    /// world the search's pick, nothing fixed. A kind joins when its layer gains terrain. The queue (tools\env.ps1, Get-Kinds) reads
    /// the same data the same way and gives each run the next.
    /// </summary>
    public static IReadOnlyList<string> Kinds => LayerTypes.Select(t => t.Id).Append(nameof(Planets.Gen.Archetype.Barren).ToLowerInvariant()).Append(Search).ToList();

    /// <summary>The kind that fixes no world: the start's search picks it (F66), as a played game's.</summary>
    public const string Search = "search";

    /// <summary>
    /// The world a test run plays, its one source (T1.15): the seed and kind the queue gives every run (<c>--seed=N --type=K</c>,
    /// tools\godot-q.ps1), so each run is a new seed on the next kind; a run started without them rolls both. It prints
    /// "world: seed N, kind" once, which the run's result names; <c>--seed=N --type=K</c> replays it, and every world the test
    /// rolls from it (<see cref="Rerolls"/>, <see cref="EveryKind"/>). A kind not in <see cref="Kinds"/> fails the run.
    /// </summary>
    public static WorldChoice Tested => _tested.Value;
    static readonly Lazy<WorldChoice> _tested = new(RollTested);

    static WorldChoice RollTested()
    {
        string[] args = Godot.OS.GetCmdlineUserArgs();
        if ((Value(args, "--type") ?? Value(args, "--planet")) is string kind && !Kinds.Contains(kind))
            GalHack.Testing.Checks.Fail($"--type {kind}: not a kind a test plays (one of {string.Join(", ", Kinds)})");
        WorldChoice tested = FromArgs(args, Fresh(Kinds[GalHack.Testing.Rolls.Of("kind").Next(Kinds.Count)], GalHack.Testing.Rolls.Seed));
        Godot.GD.Print($"world: {tested}");
        return tested;
    }

    /// <summary>
    /// The world type this choice plays: the one it fixes, else the one its start's search picks (its start world's, <see cref="Place"/>:
    /// a galaxy and a search each call). For a test that rolls plain worlds of its run's kind.
    /// </summary>
    public (Archetype Archetype, int Variant) Type => Archetype is { } a ? (a, Variant) : Place().Body.Spec is var s ? (s.Archetype, s.Variant) : default;

    /// <summary>The run's world type (<see cref="Tested"/>'s <see cref="Type"/>), read once.</summary>
    public static (Archetype Archetype, int Variant) TestedType => _testedType.Value;
    static readonly Lazy<(Archetype, int)> _testedType = new(() => Tested.Type);

    /// <summary>
    /// This world, then more of its kind without end (a test that plays several, or rolls again until its situation comes up):
    /// each seed drawn from this one's, so <c>--seed=N --type=K</c> replays every one.
    /// </summary>
    public IEnumerable<WorldChoice> Rerolls()
    {
        yield return this;
        Random rolls = GalHack.Testing.Rolls.From(Seed ^ 0x5EEDu);
        while (true) yield return this with { Seed = (ulong)rolls.NextInt64(1, long.MaxValue), Start = null };
    }

    /// <summary>How many fresh starts <see cref="Having"/> looks at.</summary>
    public const int Tries = 100;

    /// <summary>A moon a ship can land on and lift off again: not a high-gravity world.</summary>
    public static bool Light(Orbiter moon) => moon.Spec is { HighGravity: false };

    /// <summary>
    /// The start system's moons that stay in the start world's orbit world (<see cref="WorldManager.MoonsIn"/>), nearest first: no
    /// moon is made for a start, so some have none.
    /// </summary>
    public static IReadOnlyList<Orbiter> MoonsOf(StartPlace start) => WorldManager.MoonsIn(OrbitRules.Shared, start.System, start.Body).ToList();

    /// <summary>The nearest of <see cref="MoonsOf"/>, or null.</summary>
    public static Orbiter MoonOf(StartPlace start) => MoonsOf(start).FirstOrDefault();

    /// <summary>
    /// For a test that needs something of its start no start is made to have: the fresh starts (<see cref="Rerolls"/>, this one's own
    /// first) that have it, each asked of <see cref="Place"/> alone with no build, without end like <see cref="Rerolls"/> (the test
    /// takes what it needs). If none of the first <paramref name="tries"/> starts has <paramref name="what"/> it is the test's set-up
    /// miss, failed by name, and the sequence ends: the test has nothing to run.
    /// </summary>
    public IEnumerable<WorldChoice> Having(string what, Func<StartPlace, bool> has, int tries = Tries)
    {
        int lacked = 0;
        bool found = false;
        foreach (WorldChoice world in Rerolls())
        {
            if (has(world.Place()))
            {
                if (!found && lacked > 0) Godot.GD.Print($"  (set-up, {what}: {world}; {lacked} fresh start(s) before it had none)");
                found = true;
                yield return world;
            }
            else if (!found && ++lacked == tries)
            {
                GalHack.Testing.Checks.Fail($"SET-UP MISS, no {what} in {tries} fresh starts");
                yield break;
            }
        }
    }

    /// <summary>
    /// The fresh starts with a moon in the start world's orbit world (<see cref="Having"/>, <see cref="MoonsOf"/>); a test that lands on
    /// moons asks for <paramref name="light"/> of them light ones (<see cref="Light"/>), the nearest among them.
    /// </summary>
    public IEnumerable<WorldChoice> WithMoon(int light = 0, int tries = Tries) => Having(
        $"{(light > 0 ? $"{light} light moon(s)" : "moon")} in the start world's orbit world",
        place => MoonsOf(place) is { Count: > 0 } moons && (light == 0 || Light(moons[0]) && moons.Count(Light) >= light), tries);

    /// <summary>The fresh starts with a star in the fold drive's first reach of the start's (<see cref="Having"/>): no start is made to have one.</summary>
    public IEnumerable<WorldChoice> WithNeighbour(int tries = Tries) =>
        Having("star in the fold drive's first reach of the start's", place => place.Galaxy.Neighbours(place.Star, GalHack.Stars.Galaxy.JumpT1).Count > 0, tries);

    /// <summary>
    /// Worlds of every kind in turn, without end (<see cref="Kinds"/>, in order: a cheap generator sweep that builds every kind's
    /// start in one run), each seed drawn from this one's, so <c>--seed=N</c> replays the sweep.
    /// </summary>
    public IEnumerable<WorldChoice> EveryKind()
    {
        Random rolls = GalHack.Testing.Rolls.From(Seed ^ 0xE7E4u);
        IReadOnlyList<string> kinds = Kinds;
        for (int i = 0; ; i++) yield return Fresh(kinds[i % kinds.Count], (ulong)rolls.NextInt64(1, long.MaxValue)) with { WidthKm = WidthKm, Force = Force };
    }

    /// <summary>The world the run starts in, as a test asked (<c>--start</c>, <see cref="KeyOf"/>); null when nothing asked (a played game, a test as it always ran).</summary>
    public WorldKey? Start { get; init; }

    /// <summary>Tests and shots: the kind of star the start is searched for (<c>--force-star</c>); null: any, as every start's.</summary>
    public GalHack.Stars.StarKind? Star { get; init; }

    /// <summary>A vacuum start (<c>--start vacuum</c>): its world has no air, its kind left to its star (so barren, unless a warm giant's heated moon).</summary>
    public bool Vacuum { get; init; }

    /// <summary>
    /// Tests: the start given air whatever its kind, fixed before its roll as any requirement is (an airless kind's world then has its
    /// kind's own air at its size's thickness: AirTest stages air on every kind); false: none. Null: as its kind has it.
    /// </summary>
    public bool? HasAir { get; init; }

    /// <summary>
    /// Tests and shots: the places the start world must hold (<c>--place</c>, <see cref="PlaceWant"/>), fixed before its roll as any
    /// requirement is and set down by the one generator; null: none.
    /// </summary>
    public PlaceWant[] Places { get; init; }

    /// <summary>
    /// What this choice's start requires (<see cref="Requirements.Start"/>): the depth a new game asked for and the bunker, and what
    /// a test or a custom start fixed before the roll: its world's kind with its kind's air, its size, no air, air whatever its kind,
    /// its star's kind, the places it wants. Nothing more: an unfixed choice's start is the search's pick.
    /// </summary>
    public Requirements Set
    {
        get
        {
            Requirements set = Requirements.Start(Force?.Depth ?? 0f).OfKind(Vacuum ? null : Archetype, Variant);
            return set with
            {
                Airless = HasAir is bool air ? !air : Vacuum ? true : set.Airless,
                WidthKm = WidthKm,
                Stars = Star is GalHack.Stars.StarKind k ? new[] { k } : set.Stars,
                Places = set.Places.Concat(Places ?? Array.Empty<PlaceWant>()).ToArray(),
            };
        }
    }

    /// <summary>
    /// The start this choice makes (T2.9, F66): the galaxy from its seed, the first star of its set's search whose system, carrying
    /// the set, has a world to start on, and that world (<see cref="StartPlace.Of"/>). Made anew each call (a galaxy and a search).
    /// </summary>
    public StartPlace Place() => StartPlace.Of(Seed, Set, Skip);

    /// <summary>The start search's candidates passed over (<see cref="StartPlace.Of"/>): worlds a game counted no start, its bunker unable to stand there.</summary>
    public int Skip { get; init; }

    /// <summary>
    /// This choice, started where the command line's <c>--start</c> says (its world's key, from its start: <see cref="KeyOf"/>), or
    /// as it is. A vacuum start is the same choice with no air, its kind left to its star, on the same seed; a moon start is the
    /// first of this one and its fresh rolls that has a moon (<see cref="WithMoon"/>), a star start the first with a star in reach
    /// (<see cref="WithNeighbour"/>).
    /// </summary>
    public WorldChoice StartingFrom(IReadOnlyList<string> args)
    {
        if (Value(args, "--start") is not string name) return this;
        if (!Enum.TryParse(name, true, out StartAt at) || int.TryParse(name, out _))
        {
            Godot.GD.PrintErr($"--start {name}: one of {string.Join(", ", Enum.GetNames<StartAt>()).ToLowerInvariant()}");
            return this;
        }
        WorldChoice choice = at == StartAt.Vacuum ? this with { Vacuum = true } : this;
        IEnumerable<WorldChoice> fits = at == StartAt.Moon ? WithMoon() : at == StartAt.Star ? WithNeighbour() : new[] { choice };
        if (fits.FirstOrDefault() is not { } fit) return this; // (the set-up miss, named by Having)
        return fit with { Start = KeyOf(at, fit.Place(), fit.Seed) };
    }

    /// <summary>
    /// The world a word of <c>--start</c> names, from a start (T2.9): the one place the words become a key. The start world's
    /// ground (starter, vacuum) or its orbit; its nearest moon's ground (<see cref="MoonOf"/>; <c>NoMoon</c> thrown when it has none); or, for star, a neighbour in the fold drive's first reach with a landable world, picked from the seed
    /// (thrown when none has one), on that world nearest its star (a planet, else a moon).
    /// </summary>
    public static WorldKey KeyOf(StartAt at, StartPlace start, ulong seed)
    {
        if (at == StartAt.Moon) return WorldKey.At(seed, (MoonOf(start) ?? throw new InvalidOperationException($"NoMoon: star {start.Star}'s start system has no moon in the start world's orbit world")).Anchor, Layer.Surface);
        if (at == StartAt.Orbit) return WorldKey.At(seed, start.Body.Anchor, Layer.Orbit);
        if (at != StartAt.Star) return WorldKey.At(seed, start.Body.Anchor, Layer.Surface);
        GalHack.Stars.Galaxy galaxy = start.Galaxy;
        List<int> near = galaxy.Neighbours(start.Star, GalHack.Stars.Galaxy.JumpT1);
        if (near.Count == 0) throw new InvalidOperationException($"star {start.Star} has no neighbour in the fold drive's first reach");
        int first = GalHack.Testing.Rolls.From(seed).Next(near.Count);
        bool Light(Orbiter o) => o.Spec is { HighGravity: false } && o.Spec.GravityScale <= start.Body.Spec.GravityScale * 1.05f;
        Orbiter Lightest(int star)
        {
            StarSystem there = StarSystem.Of(galaxy, star, Requirements.None);
            return there.Bodies.Where(o => o.Kind == OrbiterKind.Planet && Light(o)).MinBy(o => o.Orbit) ?? there.Bodies.Where(o => o.Kind == OrbiterKind.Moon && Light(o)).MinBy(o => o.Orbit);
        }
        // (The seed's pick, else the next of them with such a world: a star may have none.)
        Orbiter world = Enumerable.Range(0, near.Count).Select(i => Lightest(near[(first + i) % near.Count])).FirstOrDefault(w => w != null)
            ?? throw new InvalidOperationException($"none of the {near.Count} stars in the fold drive's first reach of star {start.Star} has a world a ship can come down on");
        return WorldKey.At(seed, world.Anchor, Layer.Surface);
    }

    /// <summary>A fresh seed: one of about 9 quintillion, different for every new game (stays positive as a long, so saves can hold it).</summary>
    public static ulong FreshSeed() => (ulong)Random.Shared.NextInt64(1, long.MaxValue);

    /// <summary>
    /// A new game on a planet type, fixed before its roll (by its key, a world-layer type or an archetype); "random",
    /// <see cref="Search"/>, null or anything unknown fixes none: the start's search picks the world (F66).
    /// </summary>
    public static WorldChoice Fresh(string type, ulong? seed = null)
    {
        ulong s = seed ?? FreshSeed();
        if (Lookup(type) is { } t) return new WorldChoice(s, t.Archetype, t.Variant);
        if (LayerType(type) is { } l) return new WorldChoice(s, l.Archetype, l.Variant);
        return new WorldChoice(s, Named(type), 0);
    }

    /// <summary>A planet type by key or name, or null for "random" or anything unknown.</summary>
    public static (string Key, string Name, Archetype Archetype, int Variant)? Lookup(string type)
    {
        if (string.IsNullOrWhiteSpace(type) || type.Equals("random", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var t in Types)
            if (t.Key.Equals(type, StringComparison.OrdinalIgnoreCase) || t.Archetype.ToString().Equals(type, StringComparison.OrdinalIgnoreCase))
                return t;
        return null;
    }

    /// <summary>
    /// Any world type by its archetype's name, for the command line and tests only (the start screen offers <see cref="Types"/>):
    /// a barren body to play on (<c>--type barren --variant 1</c>), as one is reached from orbit.
    /// </summary>
    static Archetype? Named(string type) => !int.TryParse(type, out _) && Enum.TryParse(type, true, out Archetype a) ? a : null;

    /// <summary>A world-layer type by id (meadow, dune, hot_spring_ice...), or null.</summary>
    public static (string Id, Archetype Archetype, int Variant)? LayerType(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Equals("random", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var t in LayerTypes)
            if (t.Id.Equals(id.Replace('-', '_'), StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    /// <summary>Its planet type's name (<see cref="NameOf"/>), or the search's when it fixes none.</summary>
    public string Name => Archetype is { } a ? NameOf(a, Variant) : "Searched";

    /// <summary>A planet type's name: its short key's (<see cref="Types"/>), or its archetype's and variant's.</summary>
    public static string NameOf(Archetype a, int variant) => Types.FirstOrDefault(t => t.Archetype == a && t.Variant == variant).Name ?? $"{a} {Archetypes.Get(a, variant).VariantName}";

    /// <summary>The world-layer type this planet is, as its roll takes it (null when the search picks it).</summary>
    public string TypeId => Archetype == null ? null : LayerTypes.FirstOrDefault(t => t.Archetype == Archetype && t.Variant == Variant).Id;

    /// <summary>Its kind, as <see cref="Kinds"/> names it and <c>--type</c> takes it: its world-layer type, its archetype's name, or <see cref="Search"/>.</summary>
    public string Kind => TypeId ?? Archetype?.ToString().ToLowerInvariant() ?? Search;

    public override string ToString() => $"seed {Seed}, {Kind}{(WidthKm is int w ? $", {w}x{w / 2} km" : "")}{(Force is { Empty: false } f ? $", {f}" : "")}{(Vacuum ? ", vacuum" : "")}{(Start is WorldKey s ? $", start at {s}" : "")}{(Star is GalHack.Stars.StarKind k ? $", under a {k}" : "")}{(Places is { Length: > 0 } p ? $", wanting {string.Join("; ", p.Select(w => w.ToString()))}" : "")}{(Skip > 0 ? $", its start search's candidate {Skip + 1}" : "")}";

    /// <summary>
    /// What the command line pins, rolling everything it leaves out: <c>--seed N</c>, <c>--planet</c>
    /// or <c>--type</c> (a key such as temperate, or a world-layer type such as meadow), <c>--size 32x16</c>,
    /// <c>--depth 0.7</c> (or random), <c>--theme id</c>, <c>--fall id</c>, <c>--mid-collapse</c> or
    /// <c>--mid-collapse=no</c>, <c>--era-old high</c>, <c>--era-now low</c>, <c>--pop-old billions</c> and <c>--pop-now survivors</c>; and
    /// <c>--place=family,...</c>, each a place the start must hold (<see cref="PlaceWant.Parse"/>). Each takes
    /// <c>--name value</c> or <c>--name=value</c>. Null when it pins nothing, so the start screen
    /// (or a fresh roll) decides. Unknown values are printed and left to the roll.
    /// </summary>
    public static WorldChoice FromArgs(IReadOnlyList<string> args, WorldChoice fallback = null)
    {
        string seedText = Value(args, "--seed"), planet = Value(args, "--type") ?? Value(args, "--planet");
        string size = Value(args, "--size");
        WorldForce force = ForceFromArgs(args);
        PlaceWant[] places = PlacesFromArgs(args);
        if (places != null) fallback = fallback == null ? null : fallback with { Places = places };
        if (seedText == null && planet == null && size == null && force == null) return fallback;
        ulong? seed = ulong.TryParse(seedText, out ulong s) ? s : fallback?.Seed;
        WorldChoice picked = planet == null && fallback != null ? fallback with { Seed = seed ?? fallback.Seed } : Fresh(planet, seed);
        if (planet != null && Lookup(planet) == null && LayerType(planet) == null && Named(planet) == null && !planet.Equals("random", StringComparison.OrdinalIgnoreCase) && planet != Search)
            Godot.GD.PrintErr($"--type {planet}: no such world type (one of {string.Join(", ", Types.Select(t => t.Key).Concat(LayerTypes.Select(t => t.Id)).Append(Search))}); the search picks one");
        if (int.TryParse(Value(args, "--variant"), out int variant)) picked = picked with { Variant = variant };
        if (size != null)
        {
            if (Size(size) is int width) picked = picked with { WidthKm = width };
            else Godot.GD.PrintErr($"--size {size}: one of {string.Join(", ", PlanetSpec.Widths.Select(w => $"{w}x{w / 2}"))}");
        }
        if (places != null) picked = picked with { Places = places };
        return force == null ? picked : picked with { Force = force };
    }

    /// <summary>Every <c>--place=family,...</c> on the command line, in order (<see cref="PlaceWant.Parse"/>); null when there are none.</summary>
    public static PlaceWant[] PlacesFromArgs(IReadOnlyList<string> args)
    {
        var wants = new List<PlaceWant>();
        foreach (string a in args.Where(a => a.StartsWith("--place=", StringComparison.Ordinal)))
        {
            if (PlaceWant.Parse(a["--place=".Length..], out string why) is { } want) wants.Add(want);
            else Godot.GD.PrintErr($"{a}: {why}");
        }
        return wants.Count == 0 ? null : wants.ToArray();
    }

    /// <summary>The forced options on the command line, checked against the world-layer data; null when there are none.</summary>
    public static WorldForce ForceFromArgs(IReadOnlyList<string> args)
    {
        var force = new WorldForce();
        if (Value(args, "--depth") is string d)
        {
            if (d.Equals("random", StringComparison.OrdinalIgnoreCase)) force = force with { Depth = Random.Shared.NextSingle() };
            else if (float.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out float depth) && depth is >= 0f and <= 1f) force = force with { Depth = depth };
            else Godot.GD.PrintErr($"--depth {d}: a number from 0 (the rim) to 1 (the core), or random");
        }
        force = force with { Theme = Known(args, "--theme", LayerKind.Theme), Fall = Known(args, "--fall", LayerKind.Fall) };
        int mid = IndexOf(args, "--mid-collapse");
        if (mid >= 0)
        {
            string said = args[mid].Contains('=') ? args[mid][(args[mid].IndexOf('=') + 1)..] : "yes";
            force = force with { MidCollapse = said is not ("no" or "false" or "0") };
        }
        if (IndexOf(args, "--no-mid-collapse") >= 0) force = force with { MidCollapse = false };
        force = force with { Before = Era(args, "--era-old"), Now = Era(args, "--era-now"), Layers = Value(args, "--layer") };
        if (Value(args, "--pop-old") is string po)
        {
            if (WorldForce.Pop(po) is int pop) force = force with { Population = pop };
            else Godot.GD.PrintErr($"--pop-old {po}: 0 to 10, or none, sparse ... millions, billions");
        }
        if (Value(args, "--pop-now") is string pn)
        {
            if (WorldForce.PopNow(pn) is PopulationNow now) force = force with { PopulationNow = now };
            else Godot.GD.PrintErr($"--pop-now {pn}: none, survivors, outposts or settled");
        }
        return force.Empty ? null : force;
    }

    static string Known(IReadOnlyList<string> args, string name, LayerKind kind)
    {
        if (Value(args, name) is not string id) return null;
        if (Library.Layers.Any(l => l.Kind == kind && l.Id == id)) return id;
        Godot.GD.PrintErr($"{name} {id}: no such {kind.ToString().ToLowerInvariant()} in the world-layer data; rolled one");
        return null;
    }

    static TechLevel? Era(IReadOnlyList<string> args, string name)
    {
        if (Value(args, name) is not string word) return null;
        if (WorldForce.Era(word) is TechLevel t) return t;
        Godot.GD.PrintErr($"{name} {word}: low, mid or high");
        return null;
    }

    /// <summary>A size class from "32x16" or "32": the width in km, or null.</summary>
    public static int? Size(string text)
    {
        string w = text.Split('x', 'X')[0].Trim();
        return int.TryParse(w, out int width) && PlanetSpec.Widths.Contains(width) ? width : null;
    }

    static int IndexOf(IReadOnlyList<string> args, string name)
    {
        for (int i = 0; i < args.Count; i++)
            if (args[i] == name || args[i].StartsWith(name + "=", StringComparison.Ordinal)) return i;
        return -1;
    }

    static string Value(IReadOnlyList<string> args, string name)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i].StartsWith(name + "=", StringComparison.Ordinal)) return args[i][(name.Length + 1)..];
            if (args[i] == name && i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) return args[i + 1];
        }
        return null;
    }

    /// <summary>A typed seed: digits as they are, anything else hashed to a number (so "red moon" replays too).</summary>
    public static ulong ParseSeed(string text)
    {
        text = text?.Trim() ?? "";
        if (ulong.TryParse(text, out ulong n)) return n;
        return Hash.Of(text) & long.MaxValue;
    }
}
