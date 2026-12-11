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
/// Which world a game is played on: its seed, its planet type and size, and what a new game forced
/// onto its roll (depth, theme, fall, mid-collapse, the two eras: <see cref="WorldForce"/>; null
/// when nothing is). A new game rolls a fresh seed (and, if asked, a random type); a saved game keeps
/// the choice it was started with (this record is what a save stores); a test plays the one the queue
/// gives its run (<see cref="Tested"/>), and the command line can pin any of it (<see cref="FromArgs"/>).
/// </summary>
public sealed record WorldChoice(ulong Seed, Archetype Archetype, int Variant, int WidthKm = 16, WorldForce Force = null)
{
    /// <summary>The planet types the slice starts on, as the start screen offers them (temperate first: the easy one).</summary>
    public static readonly IReadOnlyList<(string Key, string Name, Archetype Archetype, int Variant)> Types = new[]
    {
        ("temperate", "Temperate (easy)", Archetype.Temperate, 0),
        ("ice", "Ice", Archetype.Ice, 0),
        ("swamp", "Alien swamp", Archetype.Alien, 1),
        ("arid", "Arid", Archetype.Arid, 0),
        ("lava", "Lava", Archetype.Lava, 0),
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
        foreach (Archetype a in Enum.GetValues<Archetype>().Where(a => a != Archetype.Barren)) // one kind: its type follows its body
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
    /// what its body is made of (<see cref="Archetypes.BarrenVariant"/>). A kind joins when its
    /// layer gains terrain. The queue (tools\env.ps1, Get-Kinds) reads the same data the same way and gives each run the next.
    /// </summary>
    public static IReadOnlyList<string> Kinds => LayerTypes.Select(t => t.Id).Append(nameof(Archetype.Barren).ToLowerInvariant()).ToList();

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
        WorldChoice tested = FromArgs(args, Fresh(Kinds[Random.Shared.Next(Kinds.Count)]));
        Godot.GD.Print($"world: {tested}");
        return tested;
    }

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

    /// <summary>How many fresh starts <see cref="WithMoon"/> looks at.</summary>
    public const int MoonTries = 100;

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
    /// For a test that needs the start's moon: the fresh starts (<see cref="Rerolls"/>, this one's own first) that have one, each asked
    /// of <see cref="Place"/> alone with no build, without end like <see cref="Rerolls"/> (the test takes what it needs). A test that
    /// lands on moons asks for <paramref name="light"/> of them light ones (<see cref="Light"/>), the nearest among them. If none of
    /// the first <paramref name="tries"/> starts has them it is the test's set-up miss, failed by name, and the sequence ends: the
    /// test has nothing to run.
    /// </summary>
    public IEnumerable<WorldChoice> WithMoon(int light = 0, int tries = MoonTries)
    {
        int lacked = 0;
        bool found = false;
        foreach (WorldChoice world in Rerolls())
        {
            StartPlace place = world.Place();
            IReadOnlyList<Orbiter> moons = MoonsOf(place);
            Godot.GD.Print($"  (moon roll, seed {world.Seed}: {(moons.Count == 0 ? $"none in the orbit world, {place.System.Bodies.Count(b => b.Parent == place.Body)} moons of the start world in all" : $"{moons.Count} in the orbit world, {moons.Count(Light)} light")})");
            if (moons.Count > 0 && (light == 0 || Light(moons[0]) && moons.Count(Light) >= light))
            {
                found = true;
                yield return world;
            }
            else if (!found && ++lacked == tries)
            {
                GalHack.Testing.Checks.Fail($"SET-UP MISS, no {(light > 0 ? $"{light} light moon(s)" : "moon")} in the start world's orbit world in {tries} fresh starts");
                yield break;
            }
        }
    }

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

    /// <summary>Tests and shots: the kind of star the start is searched for (<c>--force-star</c>); null: a G or K, as every start's.</summary>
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

    /// <summary>What this choice's start requires (<see cref="Requirements.Start"/>): its kind, air and size, the depth a new game asked for, the places it wants.</summary>
    public Requirements Set
    {
        get
        {
            Requirements set = Requirements.Start(Vacuum ? null : Archetype, Variant, Vacuum, WidthKm, Force?.Depth ?? 0f);
            set = set with { Places = set.Places.Concat(Places ?? Array.Empty<PlaceWant>()).ToArray() };
            if (HasAir is bool air) set = set with { Airless = !air };
            return Star is GalHack.Stars.StarKind k ? set with { Stars = new[] { k } } : set;
        }
    }

    /// <summary>
    /// The start this choice makes (T2.9): the galaxy from its seed, the star its set's search finds there, that star's system
    /// carrying the set, the world it starts on. Made anew each call (a galaxy and a search, about a quarter of a second).
    /// </summary>
    public StartPlace Place() => StartPlace.Of(Seed, Set, Skip);

    /// <summary>The start search's candidates passed over (<see cref="StartPlace.Of"/>): worlds a game counted no start, its bunker unable to stand there.</summary>
    public int Skip { get; init; }

    /// <summary>
    /// This choice, started where the command line's <c>--start</c> says (its world's key, from its start: <see cref="KeyOf"/>), or
    /// as it is. A vacuum start is the same choice with no air, its kind left to its star, on the same seed; a moon start is the first of this one and its fresh rolls that has a moon (<see cref="WithMoon"/>).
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
        if (at == StartAt.Moon && WithMoon().FirstOrDefault() is { } moony) choice = moony; // (this start, or the first fresh one with a moon)
        else if (at == StartAt.Moon) return this; // (WithMoon named the miss)
        return choice with { Start = KeyOf(at, choice.Place(), choice.Seed) };
    }

    /// <summary>
    /// The world a word of <c>--start</c> names, from a start (T2.9): the one place the words become a key. The start world's
    /// ground (starter, vacuum) or its orbit; its nearest moon's ground (<see cref="MoonOf"/>; <c>NoMoon</c> thrown when it has none); or, for star, a neighbour in the fold drive's first reach
    /// picked from the seed, on its lightest landable world nearest its star (a planet, else a moon).
    /// </summary>
    public static WorldKey KeyOf(StartAt at, StartPlace start, ulong seed)
    {
        StarSystem s = start.System;
        int Index(StarSystem system, Orbiter b) => system.Bodies.ToList().IndexOf(b);
        if (at == StartAt.Moon) return WorldKey.At(seed, start.Star, Index(s, MoonOf(start) ?? throw new InvalidOperationException($"NoMoon: star {start.Star}'s start system has no moon in the start world's orbit world")), Layer.Surface);
        if (at == StartAt.Orbit) return WorldKey.At(seed, start.Star, Index(s, s.Home), Layer.Orbit);
        if (at != StartAt.Star) return WorldKey.At(seed, start.Star, Index(s, s.Home), Layer.Surface);
        GalHack.Stars.Galaxy galaxy = start.Galaxy;
        List<int> near = galaxy.Neighbours(start.Star, GalHack.Stars.Galaxy.JumpT1);
        if (near.Count == 0) throw new InvalidOperationException($"star {start.Star} has no neighbour in the fold drive's first reach");
        int star = near[GalHack.Testing.Rolls.From(seed).Next(near.Count)];
        StarSystem there = StarSystem.Of(galaxy, star, Requirements.None);
        bool Light(Orbiter o) => o.Spec is { HighGravity: false } && o.Spec.GravityScale <= start.Body.Spec.GravityScale * 1.05f;
        Orbiter world = there.Bodies.Where(o => o.Kind == OrbiterKind.Planet && Light(o)).MinBy(o => o.Orbit)
            ?? there.Bodies.Where(o => o.Kind == OrbiterKind.Moon && Light(o)).MinBy(o => o.Orbit)
            ?? throw new InvalidOperationException($"{galaxy.Name(star)} has no world a ship can come down on");
        return WorldKey.At(seed, star, Index(there, world), Layer.Surface);
    }

    /// <summary>A fresh seed: one of about 9 quintillion, different for every new game (stays positive as a long, so saves can hold it).</summary>
    public static ulong FreshSeed() => (ulong)Random.Shared.NextInt64(1, long.MaxValue);

    /// <summary>A new game on a planet type (by its key, a world-layer type or an archetype; "random", null or anything unknown rolls one of <see cref="Types"/>).</summary>
    public static WorldChoice Fresh(string type, ulong? seed = null)
    {
        ulong s = seed ?? FreshSeed();
        if (Lookup(type) is { } t) return new WorldChoice(s, t.Archetype, t.Variant);
        if (LayerType(type) is { } l) return new WorldChoice(s, l.Archetype, l.Variant);
        if (Named(type) is Archetype a) return new WorldChoice(s, a, 0);
        var r = Types[(int)(s % (ulong)Types.Count)];
        return new WorldChoice(s, r.Archetype, r.Variant);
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

    public string Key => Types.FirstOrDefault(t => t.Archetype == Archetype && t.Variant == Variant).Key ?? Archetype.ToString().ToLowerInvariant();
    public string Name => Types.FirstOrDefault(t => t.Archetype == Archetype && t.Variant == Variant).Name ?? $"{Archetype} {Archetypes.Get(Archetype, Variant).VariantName}";

    /// <summary>The world-layer type this planet is, as its roll takes it.</summary>
    public string TypeId => LayerTypes.FirstOrDefault(t => t.Archetype == Archetype && t.Variant == Variant).Id;

    /// <summary>Its kind, as <see cref="Kinds"/> names it and <c>--type</c> takes it: its world-layer type, or its archetype's name.</summary>
    public string Kind => TypeId ?? Archetype.ToString().ToLowerInvariant();

    public override string ToString() => $"seed {Seed}, {Kind}{(WidthKm != 16 ? $", {WidthKm}x{WidthKm / 2} km" : "")}{(Force is { Empty: false } f ? $", {f}" : "")}{(Vacuum ? ", vacuum" : "")}{(Start is WorldKey s ? $", start at {s}" : "")}{(Star is GalHack.Stars.StarKind k ? $", under a {k}" : "")}{(Places is { Length: > 0 } p ? $", wanting {string.Join("; ", p.Select(w => w.ToString()))}" : "")}{(Skip > 0 ? $", its start search's candidate {Skip + 1}" : "")}";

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
        WorldChoice picked = planet == null && fallback != null ? fallback with { Seed = seed ?? fallback.Seed } : Fresh(planet ?? "temperate", seed);
        if (planet != null && Lookup(planet) == null && LayerType(planet) == null && Named(planet) == null && !planet.Equals("random", StringComparison.OrdinalIgnoreCase))
            Godot.GD.PrintErr($"--type {planet}: no such world type (one of {string.Join(", ", Types.Select(t => t.Key).Concat(LayerTypes.Select(t => t.Id)))}); rolled one");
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
        ulong h = 1469598103934665603UL;
        foreach (char c in text) h = (h ^ c) * 1099511628211UL;
        return h & long.MaxValue;
    }
}
