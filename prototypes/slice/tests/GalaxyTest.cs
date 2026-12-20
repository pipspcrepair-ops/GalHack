using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Stars;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using Slice.Orbit;
using Slice.Ui;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The galaxy, and the sky drawn from it, on fresh seeds every run: same seed, same galaxy; its size
/// and shape; regions, nebulae, double stars and satellites; every system follows the recipe; every
/// star on the map is in the sky in the right direction; a jump shifts directions by true parallax;
/// the map's trail goes down and back up; and, climbing out through the real game, the sky's own
/// uniforms hold every star's direction still from the ground to space.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/GalaxyTest.tscn
/// </summary>
public partial class GalaxyTest : Node
{
    const int WatchdogMinutes = 12;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    IEnumerator<int> _climb;
    readonly Random _rng = new((int)(WorldChoice.Tested.Seed % int.MaxValue)); // the run's dice, from its world's seed

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        try
        {
            // The catalogue's own galaxy, apart from the game's: -- --galaxy-seed=N replays it.
            string asked = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--galaxy-seed="))?["--galaxy-seed=".Length..];
            ulong seed = asked != null && ulong.TryParse(asked, out ulong given) ? given : (ulong)_rng.NextInt64();
            GD.Print($"galaxy seed {seed}; -- --galaxy-seed={seed} replays it");
            var made = Stopwatch.StartNew();
            long before = GC.GetTotalMemory(true);
            Galaxy g = Galaxy.Make(seed);
            double makeMs = made.Elapsed.TotalMilliseconds;
            long catalogue = GC.GetTotalMemory(true) - before;
            Sameness(seed, g);
            Shape(g);
            Regions(g);
            Nebulae(g);
            Names(g);
            Starts();
            OneStarModel(g);
            Recipe(g);
            // The map's and the jump's views need neighbours: the search's first rim yellow star with some (no search prefers them).
            int home = g.Search(new[] { StarKind.YellowDwarf }, 0f, seed).First(id => g.Neighbours(id).Count >= 4);
            made.Restart();
            before = GC.GetTotalMemory(true);
            SkyView view = SkyView.From(g, home);
            double bakeMs = made.Elapsed.TotalMilliseconds;
            long sky = GC.GetTotalMemory(true) - before;
            OnTheMap(g, view, home);
            Lookup(g, view);
            Jump(g, view, home);
            CoreGlow(g);
            FromInside(g);
            Frames();
            Trail();
            GD.Print($"catalogue: {g.Stars.Length} stars in {makeMs:F0} ms, {catalogue / 1024} KB; sky baked in {bakeMs:F0} ms, {sky / 1024} KB on the heap ({view.StarTexels.Length / 4} list entries)");
        }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested }; // -- --seed N replays the climb's world
        AddChild(_game);
        GD.Print($"world: seed {_game.World.Seed}, {_game.World.Name}");
        _climb = new Staging(_game, new Dictionary<string, string>()).Run("galaxy-climb").GetEnumerator();
        ProcessPhysicsPriority = 100;
    }

    // ---- The catalogue ---------------------------------------------------------------------------

    void Sameness(ulong seed, Galaxy g)
    {
        Galaxy again = Galaxy.Make(seed);
        Check(g.Stars.SequenceEqual(again.Stars), "same seed, same stars, in the same order");
        Check(g.Nebulae.Select(n => (n.Centre, n.Radius, n.Name)).SequenceEqual(again.Nebulae.Select(n => (n.Centre, n.Radius, n.Name))), "same seed, same nebulae");
        Check(g.SystemSeed(1234) == again.SystemSeed(1234) && g.Name(1234) == again.Name(1234), "a star's system seed and name are the same every time");
        Galaxy other = Galaxy.Make(seed + 1);
        Check(g.Stars[100].Position != other.Stars[100].Position, "another seed, another galaxy");
        var seeds = new HashSet<ulong>(g.Stars.Select(s => g.SystemSeed(s.Id)));
        Check(seeds.Count == g.Stars.Length, "every star has a system seed of its own");
    }

    void Shape(Galaxy g)
    {
        Check(g.Stars.Length is >= 20000 and <= 35000, $"{g.Stars.Length} stars, 20,000 to 35,000");
        Star[] disc = g.Stars.Where(s => s.Region != Region.Satellite).ToArray();
        float widest = disc.Max(s => new Vector2(s.Position.X, s.Position.Z).Length());
        Check(widest is > 450f and < 560f, $"a disc about 500 LY in radius: its furthest star {widest:F0} LY out");
        double rms = Math.Sqrt(disc.Average(s => (double)s.Position.Y * s.Position.Y));
        Check(rms is > 5 and < 60, $"and thin: {rms:F1} LY rms off its plane");
        int stacked = 0;
        foreach (Star s in g.Stars.Take(2000))
            if (g.Within(s.Position, 0.5f, s.Id).Count > 0) stacked++;
        Check(stacked == 0, "no two stars on top of each other");
        Check(g.Stars[0].Kind == StarKind.BlackHole && g.Stars[0].Position == N.Vector3.Zero, "a black hole at the centre");
        Check(g.Stars.Count(s => s.Companions > 0) * 100 / g.Stars.Length is > 8 and < 25, $"double stars: {g.Stars.Count(s => s.Companions > 0)}, triples {g.Stars.Count(s => s.Companions > 1)}");
        Check(g.Satellites.Length >= 3 && g.Satellites.All(s => s.Count > 100 && new Vector2(s.Centre.X, s.Centre.Z).Length() > 600f), $"{g.Satellites.Length} small satellite galaxies, off past the disc");
    }

    void Regions(Galaxy g)
    {
        foreach (Region r in Enum.GetValues<Region>())
            Check(g.Stars.Any(s => s.Region == r), $"{r}: {g.Stars.Count(s => s.Region == r)} stars");
        float Crowd(Region r)
        {
            Star[] all = g.Stars.Where(s => s.Region == r).ToArray();
            Star[] some = Enumerable.Range(0, 120).Select(i => all[i * all.Length / 120]).ToArray();
            return (float)some.Average(s => g.Within(s.Position, 25f, s.Id).Count);
        }
        Check(Crowd(Region.Core) > Crowd(Region.OuterArm) * 2f && Crowd(Region.Void) < Crowd(Region.InnerArm), $"the core crowded ({Crowd(Region.Core):F0} within 25 LY), the voids empty ({Crowd(Region.Void):F0}), the arms between ({Crowd(Region.InnerArm):F0})");
        double Old(Region r) => g.Stars.Where(s => s.Region == r).Average(s => s.Kind is StarKind.RedGiant or StarKind.WhiteDwarf ? 1.0 : 0.0);
        Check(Old(Region.Core) > Old(Region.OuterArm) * 2, "the region picks the classes: old stars in the core");
    }

    void Nebulae(Galaxy g)
    {
        Check(g.Nebulae.Length >= 30, $"{g.Nebulae.Length} nebulae");
        foreach (NebulaKind k in Enum.GetValues<NebulaKind>()) Check(g.Nebulae.Any(n => n.Kind == k), $"{k}: {g.Nebulae.Count(n => n.Kind == k)}");
        int empty = g.Nebulae.Count(n => g.Stars.Count(s => s.Nebula == n.Id) < 3);
        Check(empty == 0, $"every nebula has systems in it to go to ({empty} without)");
        int wrong = g.Stars.Count(s => g.NebulaAt(s.Position) != s.Nebula);
        Check(wrong == 0, $"a star's nebula is the nebula at its place ({wrong} wrong)");
        Nebula big = g.Nebulae.OrderByDescending(n => n.Radius).First(n => n.Kind == NebulaKind.Emission);
        Check(g.Stars.Where(s => s.Nebula == big.Id).All(s => N.Vector3.Distance(s.Position, big.Centre) <= big.Radius), "its members lie inside it");
        Check(g.Nebulae.Count(n => new Vector2(n.Centre.X, n.Centre.Z).Length() > Galaxy.RimFrom && n.Kind != NebulaKind.Dark) >= 3, "and some lie out on the rim");
    }

    void Names(Galaxy g)
    {
        var names = g.Stars.Select(s => g.Name(s.Id)).ToList();
        Check(names.Distinct().Count() == names.Count, $"every star has its own name: {names[5]}, {names[50]}, {names[500]}");
        Check(!names.Any(GalaxyNames.IsForbidden), "none is a real star or anything of Earth");
        Check(!g.Nebulae.Any(n => GalaxyNames.IsForbidden(n.Name)), $"nor any nebula: {g.Nebulae[0].Name}, {g.Nebulae[1].Name}");
    }

    // ---- The start (T2.9 slice 3) ----------------------------------------------------------------------

    /// <summary>Why a start body isn't the world a choice fixed (its kind, its air, its size), or null.</summary>
    static string NotAsChosen(Orbiter body, WorldChoice w, bool vacuum)
    {
        PlanetSpec spec = body.Spec;
        if (vacuum) return spec.Airless ? null : $"a vacuum start with air ({spec})";
        if (spec.Archetype != w.Archetype || spec.Variant != w.Variant) return $"{spec.Archetype} {spec.Variant}, not {w.Archetype} {w.Variant}";
        if (spec.Airless != (w.Archetype == Archetype.Barren)) return spec.Airless ? "airless" : "with air";
        return w.WidthKm is int asked && spec.WidthKm != asked ? $"{spec.WidthKm} km, not {asked}" : null;
    }

    /// <summary>Why a start's star isn't on the rim (depth under a quarter, out past the rim's edge), or null.</summary>
    static string OffRim(Galaxy g, int star)
    {
        Star s = g.Stars[star];
        float r = new Vector2(s.Position.X, s.Position.Z).Length();
        return g.DepthOf(star) >= 0.25f || r < Galaxy.RimFrom ? $"{r:F0} ly out, depth {g.DepthOf(star):F2}" : null;
    }

    /// <summary>How many fresh starts of the search's own pick are looked at.</summary>
    const int Searched = 12;

    /// <summary>
    /// The start (T2.9, F66, docs/solar-systems.md). A start nothing fixes, as a played game's ("search"), on fresh seeds: its world
    /// is freely breathable and survivable (the one breathing rule, <see cref="BreathingRule.Livable"/>) and 16 km
    /// (owner, 12 Dec), so no lava, frozen or other-sized world; its star on the rim, the first of its search
    /// with such a world, and its system the very one the galaxy gives that star with nothing asked of it (nothing was forced). Then
    /// a start of every kind a test can fix (each world-layer type and barren) and a vacuum start, each on its own fresh seed, every
    /// other one with a size asked: what it fixed arrives only as requirements into the one generator, its world as fixed, its
    /// system the one the galaxy gives its star carrying the set, its star the search's first whose world is 16 km unless a
    /// size was asked, any kind of star; another rim star carrying the same set meets it too.
    /// </summary>
    void Starts()
    {
        var rng = new Random();
        var stars = new Dictionary<StarKind, int>();
        var worlds = new Dictionary<string, int>();
        int wrong = 0, passedOver = 0, differ = 0, hot = 0, cold = 0, wrongSize = 0;
        var comfort = BreathingRule.Shared.Body.Temperature.AmbientComfort; // decisions.md "Start world": a climate a person survives outside in
        string first = null;
        foreach (WorldChoice choice in WorldChoice.Tested.EveryKind().Where(c => c.Kind == WorldChoice.Search).Take(Searched))
        {
            StartPlace place = choice.Place();
            var (g, star, body) = (place.Galaxy, place.Star, place.Body);
            StarSystem plain = StarSystem.Of(g, star, Requirements.None);
            int before = g.Search(Array.Empty<StarKind>(), choice.Set.Depth, choice.Seed).TakeWhile(id => id != star).Count(), livableBefore = g.Search(Array.Empty<StarKind>(), choice.Set.Depth, choice.Seed)
                .TakeWhile(id => id != star).Count(id => StarSystem.Of(g, id, Requirements.None).Bodies.Any(o => o.Spec is { WidthKm: PlanetSpec.StartWidthKm } && BreathingRule.Shared.Livable(o.Spec)));
            var rules = new WorldRules(body.Spec, BreathingRule.Shared.Climate);
            string differs = Differs(place.System, plain);
            if (differs != null) differ++;
            if (rules.MeanC > comfort.High) hot++;
            if (rules.MeanC < comfort.Low) cold++;
            if (body.Spec.WidthKm != PlanetSpec.StartWidthKm) wrongSize++;
            string why = choice.Set.Stars.Length > 0 || choice.Set.Archetype != null || choice.Set.WidthKm != null || choice.Set.Airless != null ? "its set fixes more than depth and the bunker"
                : !BreathingRule.Shared.Livable(body.Spec) ? $"not livable: {rules.Oxygen:F0}% oxygen, toxic {rules.Toxic}, {rules.ColdestC:F0} to {rules.HottestC:F0} C"
                : body.Spec.WidthKm != PlanetSpec.StartWidthKm ? $"a {body.Spec.WidthKm} km world, not {PlanetSpec.StartWidthKm}"
                : OffRim(g, star) ?? (livableBefore > 0 ? $"{livableBefore} star(s) earlier in its search had a livable {PlanetSpec.StartWidthKm} km world" : null)
                ?? (differs != null ? $"its system not the one its star has with nothing asked ({differs})" : null);
            passedOver += before;
            stars[g.Stars[star].Kind] = stars.GetValueOrDefault(g.Stars[star].Kind) + 1;
            string kind = $"{body.Spec.Archetype} {body.Spec.Variant}";
            worlds[kind] = worlds.GetValueOrDefault(kind) + 1;
            GD.Print($"  (start search, seed {choice.Seed}: star {star}, a {g.Stars[star].Kind} at depth {g.DepthOf(star):F2}, {before} star(s) passed over; body {place.System.Bodies.ToList().IndexOf(body)} of {place.System.Bodies.Count}, {body.Spec}, {rules.Oxygen:F0}% oxygen, {rules.ColdestC:F0} to {rules.HottestC:F0} C, mean {rules.MeanC:F1}{(why != null ? $"; {why}" : "")})");
            if (why == null) continue;
            wrong++;
            first ??= $"search {choice.Seed}: {why}";
        }
        GD.Print($"  (start search picked: stars {string.Join(", ", stars.Select(kv => $"{kv.Key} {kv.Value}"))}; worlds {string.Join(", ", worlds.Select(kv => $"{kv.Key} {kv.Value}"))}; {passedOver} stars passed over in all)");
        Check(wrong == 0 && hot + cold + wrongSize == 0, $"starts: {Searched} unforced starts on fresh seeds each land on a freely breathable, survivable 16 km world round a rim star, the first of their search with one, in the system its star has with nothing asked ({wrong} not; {cold} with a mean under {comfort.Low} °C, {hot} over {comfort.High}, {wrongSize} not 16 km; {differ} in a system not their star's own{(first != null ? "; " + first : "")})");

        var choices = WorldChoice.Tested.EveryKind().Take(WorldChoice.Kinds.Count).Where(c => c.Archetype != null)
            .Select((c, i) => (Id: c.Kind, Choice: i % 2 == 0 ? c : c with { WidthKm = PlanetSpec.Widths[rng.Next(PlanetSpec.Widths.Length)] }))
            .Append((Id: "vacuum", Choice: WorldChoice.Tested.StartingFrom(new[] { "--start", "vacuum" }))).ToList();
        wrong = 0;
        first = null;
        foreach (var (id, choice) in choices)
        {
            StartPlace place = choice.Place();
            var (g, star, system, body) = (place.Galaxy, place.Star, place.System, place.Body);
            Requirements set = choice.Set;
            string why = set.Stars.Length > 0 ? $"its set fixes its star, {string.Join(", ", set.Stars)}"
                : choice.WidthKm == null && body.Spec.WidthKm != PlanetSpec.StartWidthKm ? $"a {body.Spec.WidthKm} km world, with no size asked"
                : OffRim(g, star) ?? (g.Search(set.Stars, set.Depth, choice.Seed).TakeWhile(id => id != star).FirstOrDefault(id => choice.WidthKm != null || StarSystem.Of(g, id, set).Home.Spec.WidthKm == PlanetSpec.StartWidthKm, -1) is int earlier and >= 0
                    ? $"star {star}, not the first its search finds with its world{(choice.WidthKm == null ? " of 16 km" : "")} (star {earlier})" : null)
                ?? NotAsChosen(body, choice, id == "vacuum") ?? system.Meets(set)
                ?? (Differs(system, StarSystem.Of(g, star, set)) is string d ? $"its system not the one its star has carrying the set ({d})" : null);
            GD.Print($"  (start {id}, seed {choice.Seed}, size {choice.WidthKm?.ToString() ?? "rolled"}: star {star}, a {g.Stars[star].Kind} at depth {g.DepthOf(star):F2}; {body.Spec}{(why != null ? $"; {why}" : "")})");
            if (why == null) continue;
            wrong++;
            first ??= $"{id} (seed {choice.Seed}): {why}";
        }
        Check(wrong == 0, $"starts: all {choices.Count} fixed starts, each on a fresh seed, some with a size asked, have what they fixed as requirements only: the search's first rim star of any kind with their world, 16 km unless a size was asked, their world as fixed, their system the one the galaxy gives that star carrying the set ({wrong} not{(first != null ? ": " + first : "")})");

        // Another rim star carrying the same set meets it: a requirement holds on any star.
        WorldChoice fixedOne = choices[rng.Next(choices.Count - 1)].Choice;
        StartPlace start = fixedOne.Place();
        Galaxy sg = start.Galaxy;
        var others = Enumerable.Range(0, sg.Stars.Length).Where(id => id != start.Star && OffRim(sg, id) == null && sg.Stars[id].Region != Region.Satellite).ToList();
        int other = others[rng.Next(others.Count)];
        StarSystem carried = StarSystem.Of(sg, other, fixedOne.Set);
        string fault = NotAsChosen(carried.Home, fixedOne, false) ?? carried.Meets(fixedOne.Set);
        GD.Print($"  (another rim star carrying {fixedOne}'s set: star {other}, {carried.Home.Spec})");
        Check(fault == null, $"starts: another rim {sg.Stars[other].Kind} (star {other}) carrying the start's set meets it ({fault ?? "met"})");

        var map = new GlobeMap(16000, 8000, 16000 / Math.Tau);
        GameData data = GameData.Shared;

        // #746: a wreck's holds carry its drives' materials, starsilver for a warp drive and fold crystal for a fold drive, and nothing
        // else in orbit does. Orbits on fresh seeds until a wreck of each kind of drive has been met: both (a capital
        // hull), a warp drive only (a wreck field) and none (a station, pods).
        var met = new HashSet<string>();
        int sites = 0, wrongLoot = 0, jump = (int)Math.Ceiling(data.Power.Drives[Spaceflight.WarpDrive].Reach["warp-drive-t1"]);
        string firstWrong = null;
        for (int i = 0; i < 64 && met.Count < 3; i++)
        {
            ulong at = (ulong)rng.NextInt64();
            foreach (var site in Derelicts.Plan(WorldChoice.Library, PoiGenerator.Gen.OrbitPlacement.Place(WorldChoice.Library, at), map, 16000 / Math.Tau * 1.2, OrbitRules.Shared, data.Catalogue, data.Items, Slice.Places.Decor.Shared).GroupBy(p => p.SiteKey))
            {
                var hold = new GalHack.Items.Bill();
                foreach (DerelictPlan piece in site) hold.Add(piece.Loot);
                PoiGenerator.Gen.SpaceSiteDef kind = site.First().Site;
                bool warp = kind.Tags.Contains("warp_drive"), fold = kind.Tags.Contains("fold_drive");
                if (hold.IsEmpty && !warp && !fold) continue; // (a wreck that had a drive always has a hold)
                sites++;
                met.Add(warp && fold ? "both" : warp ? "warp" : fold ? "fold" : "none");
                bool paid = (warp ? hold["starsilver-bar"] >= 4 && hold["warp-cell"] >= jump : hold["starsilver-bar"] == 0) && (fold ? hold["fold-crystal"] >= 3 : hold["fold-crystal"] == 0);
                if (paid) continue;
                wrongLoot++;
                firstWrong ??= $"{kind.Id} on orbit seed {at}: {hold}";
            }
        }
        Check(met.SetEquals(new[] { "both", "warp", "none" }) && wrongLoot == 0,
            met.SetEquals(new[] { "both", "warp", "none" }) ? $"#746: every default-theme derelict's hold carries 4 starsilver bars or more and the {jump} warp cells of a T1 drive's longest jump if its kind had a warp drive, and 3 fold crystals or more if a fold drive, and neither otherwise ({wrongLoot} of {sites} not{(firstWrong != null ? ", first " + firstWrong : "")})"
                : $"#746: SET-UP MISS, wrecks with both drives, a warp drive only and none not all met in 64 fresh default-theme orbits (met: {string.Join(", ", met)})");
    }

    /// <summary>How two builds of a system differ, or null: their bodies, kind, parent, orbit and world, one for one.</summary>
    static string Differs(StarSystem a, StarSystem b)
    {
        if (a.Bodies.Count != b.Bodies.Count) return $"{a.Bodies.Count} bodies against {b.Bodies.Count}";
        for (int i = 0; i < a.Bodies.Count; i++)
        {
            Orbiter x = a.Bodies[i], y = b.Bodies[i];
            int px = x.Parent == null ? -1 : a.Bodies.ToList().IndexOf(x.Parent), py = y.Parent == null ? -1 : b.Bodies.ToList().IndexOf(y.Parent);
            string wx = x.Spec == null ? "-" : $"{x.Spec.Archetype} {x.Spec.Variant} {x.Spec.WidthKm} {x.Spec.Airless}", wy = y.Spec == null ? "-" : $"{y.Spec.Archetype} {y.Spec.Variant} {y.Spec.WidthKm} {y.Spec.Airless}";
            if (x.Kind != y.Kind || px != py || Math.Abs(x.Orbit - y.Orbit) > 1e-6 * Math.Max(1.0, x.Orbit) || wx != wy)
                return $"body {i}: {x.Kind} round {px} at {x.Orbit:F0} m, {wx}, against {y.Kind} round {py} at {y.Orbit:F0} m, {wy}";
        }
        return null;
    }

    // ---- One star model (T2.9) ---------------------------------------------------------------------

    /// <summary>The sky a world of a catalogue star's system gets, as the game makes it on a fold there (Spaceflight.Fold, MakeSpace).</summary>
    static SkySystem SkyOf(Galaxy g, int id, StarSystem system) => SkySystem.For(system.Home.Spec);

    /// <summary>
    /// One star model: a red giant, a white dwarf and a black hole each keep their own kind through to the sky their worlds
    /// get; every star is the same colour in the far galaxy as its disc is on arrival; and every star's light in the far sky
    /// is its kind's brightness (its companions' with it) within the per-star spread.
    /// </summary>
    void OneStarModel(Galaxy g)
    {
        int lightOff = 0;
        string firstOff = null;
        foreach (Star s in g.Stars)
        {
            float kind = StarModel.Of(s.Kind).Brightness + s.Companions * StarModel.Of(s.Companion).Brightness;
            float share = s.Light / kind;
            if (share >= StarModel.Least * 0.999f && share <= StarModel.Most * 1.001f) continue;
            lightOff++;
            firstOff ??= $"star {s.Id}, a {s.Kind}{(s.Companions > 0 ? $" with {s.Companions} {s.Companion}" : "")}, shines {s.Light:G3} suns against its kind's {kind:G3}";
        }
        Check(lightOff == 0, $"every star's far light is its kind's brightness within ×{StarModel.Least} to ×{StarModel.Most}: {lightOff} of {g.Stars.Length} not{(firstOff == null ? "" : $" ({firstOff})")}");

        foreach (StarKind k in new[] { StarKind.RedGiant, StarKind.WhiteDwarf, StarKind.BlackHole })
        {
            int id = Array.FindIndex(g.Stars, s => s.Kind == k);
            if (!Check(id >= 0, $"galaxy {g.Seed} has a {k} to look at")) continue;
            StarSystem system = StarSystem.Of(g, id, Requirements.None);
            SkySystem sky = SkyOf(g, id, system);
            StarModel model = StarModel.Of(k);
            Check(system.Kind == k && sky.Star == k && sky.Palette.Kelvin == model.Kelvin && system.Luminosity == model.Brightness,
                $"a {k}'s worlds see a {k} in their sky: {g.Name(id)} (star {id}): its system's star a {system.Kind} of {system.Luminosity:G3} suns, its sky's a {sky.Star} lighting at {sky.Palette.Kelvin:F0} K (the model: {model.Brightness:G3} suns, {model.Kelvin:F0} K)");
        }

        int kinds = 0, unlike = 0;
        string worst = null;
        float most = 0f;
        foreach (StarKind k in Enum.GetValues<StarKind>())
        {
            int id = Array.FindIndex(g.Stars, s => s.Kind == k);
            if (id < 0) continue;
            kinds++;
            N.Vector3 far = SkyView.Colour(g.Stars[id].Kind);
            Planets.Look.Rgb disc = SkyOf(g, id, StarSystem.Of(g, id, Requirements.None)).Palette.Disc;
            float off = MathF.Max(MathF.Abs(far.X - disc.R), MathF.Max(MathF.Abs(far.Y - disc.G), MathF.Abs(far.Z - disc.B)));
            if (off <= 0.01f) continue;
            unlike++;
            if (off > most) (most, worst) = (off, $"a {k}: far ({far.X:F2}, {far.Y:F2}, {far.Z:F2}), its disc ({disc.R:F2}, {disc.G:F2}, {disc.B:F2})");
        }
        Check(kinds >= 10 && unlike == 0, $"every star is the same colour in the far galaxy as its disc on arrival: {unlike} of {kinds} kinds differ{(worst == null ? "" : $", the worst {worst}")}");

        // No star's high orbit (where a warp or a fold arrives, and as close as you get) is nearer than a yellow dwarf's, so play
        // round a compact star stands as it does round any star until F1 draws them. Every kind the galaxy has, the hole's among them.
        int yellow = Array.FindIndex(g.Stars, s => s.Kind == StarKind.YellowDwarf);
        if (!Check(yellow >= 0, $"galaxy {g.Seed} has a yellow dwarf to measure against")) return;
        WarpRules warp = WarpRules.Shared;
        float least = Spaceflight.HighOrbitOf(StarSystem.Of(g, yellow, Requirements.None).Star, warp);
        var nearer = new List<string>();
        int measured = 0;
        foreach (StarKind k in Enum.GetValues<StarKind>())
        {
            int id = Array.FindIndex(g.Stars, s => s.Kind == k);
            if (id < 0) continue;
            measured++;
            float high = Spaceflight.HighOrbitOf(StarSystem.Of(g, id, Requirements.None).Star, warp);
            if (high < least * 0.999f) nearer.Add($"a {k}'s {high / 1000f:F1} km");
        }
        Check(measured >= 10 && nearer.Count == 0, $"no star's high orbit is nearer than a yellow dwarf's ({least / 1000f:F0} km): {measured} kinds measured{(nearer.Count == 0 ? "" : $"; nearer: {string.Join(", ", nearer)}")}");
    }

    // ---- The recipe (docs/solar-systems.md section 4) -----------------------------------------------------

    /// <summary>
    /// Every system follows the recipe and none is shaped for a start (owner, 9 Dec), over up to <c>PerKind</c> catalogue stars of
    /// each kind, nothing required: about 70% of inner chains are scaled to put their nearest slot on h 1.0 to 1.3 (step 3); the first
    /// outer slot is a giant at its star's chance (step 1's table, step 5), judged on every kind with enough stars; a rock belt lies
    /// inside every first giant and nowhere else (step 7); every system has at least 8 worlds, the giantless too (step 8); the cold
    /// band holds whatever steps 3 to 5 roll, with no neighbour put there for a start; and an anchor no set fixed is the look its
    /// facts pick, as every body's.
    /// </summary>
    void Recipe(Galaxy g)
    {
        const int PerKind = 2000, Judged = 300;
        const double OuterFrom = 3.4; // step 4: the outer slots lie at h 3.4 or beyond, a warm giant at 1.0 to 1.6
        var ids = new List<int>();
        foreach (StarKind k in Enum.GetValues<StarKind>())
        {
            int[] all = g.Stars.Where(s => s.Kind == k).Select(s => s.Id).ToArray();
            for (int i = 0; i < Math.Min(PerKind, all.Length); i++) ids.Add(all[(int)((long)i * all.Length / Math.Min(PerKind, all.Length))]);
        }
        var systems = new StarSystem[ids.Count];
        var threw = new string[ids.Count];
        var made = Stopwatch.StartNew();
        System.Threading.Tasks.Parallel.For(0, ids.Count, i =>
        {
            try { systems[i] = StarSystem.Of(g, ids[i], Requirements.None); }
            catch (Exception e) { threw[i] = $"star {ids[i]}, a {g.Stars[ids[i]].Kind}: {e.GetType().Name} {e.Message}"; }
        });
        GD.Print($"(recipe: {ids.Count} systems made in {made.Elapsed.TotalSeconds:F1} s)");
        int scaled = 0, beltWrong = 0, giantless = 0, shortOf = 0, anchorWrong = 0;
        string firstBelt = null, firstShort = null, firstAnchor = null;
        var byKind = new SortedDictionary<StarKind, (int Systems, int Giants, int Cold)>();
        foreach (StarSystem s in systems)
        {
            if (s == null) continue;
            if (s.ChainScaled) scaled++;
            // Later outer giants only follow a first one (step 5), so an outer giant at all is a first giant.
            bool giant = s.Bodies.Any(b => b.Parent == s.Star && b.Kind == OrbiterKind.GasGiant && b.Habitable >= OuterFrom);
            // A rock round the star in the cold band (zones 5 and 6): whatever steps 3 to 5 rolled there, none put there.
            bool cold = s.Bodies.Any(b => b.Parent == s.Star && b.Kind == OrbiterKind.Planet && b.Zone is 5 or 6);
            var (n, giants, colds) = byKind.GetValueOrDefault(s.Kind);
            byKind[s.Kind] = (n + 1, giants + (giant ? 1 : 0), colds + (cold ? 1 : 0));
            // The rock belt lies inside the outer slots; the ice belt past the last of them.
            double outermost = s.Bodies.Where(b => b.Parent == s.Star && b.Kind != OrbiterKind.Belt).Max(b => b.Habitable);
            bool rockBelt = s.Bodies.Any(b => b.Kind == OrbiterKind.Belt && b.Habitable < outermost);
            if (rockBelt != giant) { beltWrong++; firstBelt ??= $"star {s.StarKey}, a {s.Kind}: {(giant ? "a first giant, no rock belt" : "a rock belt with no first giant")}"; }
            if (!s.Bodies.Any(b => b.Kind == OrbiterKind.GasGiant)) giantless++;
            int worlds = s.Bodies.Count(b => b.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant or OrbiterKind.Moon);
            if (worlds < 8) { shortOf++; firstShort ??= $"a {s.Kind} with {worlds}"; }
            Orbiter home = s.Home;
            var (type, variant) = StarSystem.TypeOf(home, home.Spec.Air.Thickness, home.Spec.WidthKm);
            if (home.Spec.Archetype != type || home.Spec.Variant != variant)
            {
                anchorWrong++;
                firstAnchor ??= $"a {s.Kind}'s anchor at h {home.Habitable:F2} is {home.Spec.Archetype} {home.Spec.Variant}, its facts' pick {type} {variant}";
            }
        }
        int built = systems.Count(s => s != null), failed = threw.Count(t => t != null);
        double share = scaled / (double)Math.Max(1, built);
        Check(built > 3000 && Math.Abs(share - 0.7) < 0.03, $"recipe: {scaled} of {built} inner chains ({share:P1}) are scaled to put their nearest slot on h 1.0 to 1.3, about 70% wanted (step 3)");
        int judged = 0, off = 0;
        var said = new List<string>();
        foreach (var (k, (n, giants, _)) in byKind)
        {
            float p = StarModel.Of(k).GiantChance;
            double got = giants / (double)n;
            bool judge = n >= Judged, within = Math.Abs(got - p) <= 4.0 * Math.Sqrt(p * (1 - p) / n) + 0.01;
            if (judge) { judged++; off += within ? 0 : 1; }
            said.Add($"{k} {got:P0} of {n}, {p:P0} wanted{(judge && !within ? " OFF" : judge ? "" : " (too few to judge)")}");
        }
        Check(judged >= 5 && off == 0, $"recipe: the first outer slot is a giant at its star's chance (step 1's table), {judged} kinds judged, {off} off: {string.Join("; ", said)}");
        Check(beltWrong == 0, $"recipe: a rock belt inside every first giant and nowhere else (step 7): {beltWrong} of {built} systems not{(firstBelt != null ? $", first {firstBelt}" : "")}");
        Check(failed == 0 && giantless > 0, $"recipe: {giantless} giantless systems built, and none of {ids.Count} systems threw ({failed} did{(failed > 0 ? $", first {threw.First(t => t != null)}" : "")})");
        Check(shortOf == 0, $"recipe: every system has at least 8 worlds (step 8): {shortOf} of {built} short{(firstShort != null ? $", first {firstShort}" : "")}");
        int withCold = byKind.Values.Sum(v => v.Cold);
        Check(withCold > 0 && withCold < built, $"recipe: the cold band holds what steps 3 to 5 roll, no world put there (owner, 9 Dec): {withCold} of {built} systems ({withCold / (double)Math.Max(1, built):P1}) have a rock in zone 5 or 6: {string.Join("; ", byKind.Select(p => $"{p.Key} {p.Value.Cold / (double)p.Value.Systems:P0} of {p.Value.Systems}"))}");
        Check(anchorWrong == 0, $"recipe: an anchor no set fixed is the look its facts pick, as every body's (step 9): {anchorWrong} of {built} not{(firstAnchor != null ? $", first {firstAnchor}" : "")}");
    }

    // ---- The sky ---------------------------------------------------------------------------------

    void OnTheMap(Galaxy g, SkyView view, int home)
    {
        List<StarEntry> stars = Charts.Stars(g, view, home);
        Check(stars.Count(s => s.Home) == 1 && stars.Count >= 2, $"the map holds home and {stars.Count - 1} neighbours");
        Check(stars.Where(s => !s.Home).All(s => s.Light is > 0f and <= Galaxy.JumpT1), "each within a jump (30 LY)");
        Check(stars.Select(s => s.Name).SequenceEqual(Charts.Stars(g, view, home).Select(s => s.Name)), "the same every time");
        double worst = 0;
        int missing = 0;
        string first = null;
        foreach (StarEntry s in stars.Where(s => !s.Home))
        {
            N.Vector3 truth = N.Vector3.Normalize(g.Stars[s.Id].Position - g.Stars[home].Position);
            worst = Math.Max(worst, Angle(truth, s.Direction));
            bool listed = view.Listed(SkyView.CellOf(s.Direction)).Contains(s.Id);
            if (view.Resolved[s.Id] && listed && view.Shown[s.Id] >= SkyView.ChartFloor) continue;
            missing++;
            first ??= $"star {s.Id}, a {g.Stars[s.Id].Kind} {s.Light:F1} LY off: resolved {view.Resolved[s.Id]}, listed {listed}, shown {view.Shown[s.Id]:F3} against {SkyView.ChartFloor}";
        }
        Check(worst < 1e-3 && missing == 0, $"every star on the map is in the sky, in the right direction (worst {worst:E1} degrees{(first != null ? $"; galaxy {g.Seed}, home {home}, first {first}" : "")}, {missing} missing)");
        Check(view.Shown[home] == 0f && !view.Resolved[home], "your own star isn't among the night's stars");
    }

    void Lookup(Galaxy g, SkyView view)
    {
        // How many in all are points depends on the galaxy (20,000 to 35,000 stars, and where home lies); where the sky doesn't crowd,
        // off the band (over 15 degrees from the disc's plane) and outside the core and the satellite clouds, every star that shows is one.
        int resolved = view.Resolved.Count(r => r), apart = 0, apartResolved = 0;
        string first = null;
        foreach (Star s in g.Stars)
        {
            if (view.Shown[s.Id] < SkyView.FaintestShown || MathF.Abs(view.Direction[s.Id].Y) < 0.26f || s.Region is GalHack.Stars.Region.Core or GalHack.Stars.Region.Satellite) continue;
            apart++;
            if (view.Resolved[s.Id]) apartResolved++;
            else first ??= $"star {s.Id}, a {s.Kind} of the {s.Region}, shown {view.Shown[s.Id]:F4}";
        }
        Check(apart >= 20 && apartResolved == apart, $"away from the band, the core and the satellite clouds every star that shows is a point of its own: {apartResolved} of {apart}{(first != null ? $", not {first}" : "")}; {resolved} of {g.Stars.Length} in all, the rest in the soft light of the crowded core and band");
        // Each face round trip, and a star found from just beside it, as a pixel would look it up.
        for (int i = 0; i < 2000; i++)
        {
            var d = N.Vector3.Normalize(new N.Vector3((float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 2 - 1));
            var (f, s, t) = SkyView.Face(d);
            if (Angle(SkyView.Through(f, s, t), d) > 1e-2) { Check(false, "a cube face round trip"); return; }
        }
        int lost = 0;
        for (int id = 1; id < g.Stars.Length; id += 3)
        {
            if (!view.Resolved[id]) continue;
            N.Vector3 d = view.Direction[id];
            var off = N.Vector3.Normalize(d + N.Vector3.Normalize(N.Vector3.Cross(d, N.Vector3.UnitY + new N.Vector3(0.3f, 0f, 0.1f))) * 0.0009f);
            if (!view.Listed(SkyView.CellOf(off)).Contains(id)) lost++;
        }
        Check(lost == 0, $"a star's whole point is listed in every cell it touches ({lost} cut off at a cell edge)");
        // The band: most of the light of the sky lies along the disc's plane, because that is where the stars are.
        double along = 0, across = 0;
        for (int id = 0; id < g.Stars.Length; id++)
            if (MathF.Abs(view.Direction[id].Y) < 0.26f) along += view.Shown[id];
            else across += view.Shown[id];
        Check(along > across * 0.9, $"the galaxy's band is simply where the stars are: {along / (along + across):P0} of the light within 15 degrees of the plane (that band is 26% of the sky)");
        double near = g.Stars.Where(s => view.Shown[s.Id] > 0f && N.Vector3.Distance(s.Position, view.Eye) < 25f && s.Kind == StarKind.YellowDwarf).Select(s => (double)view.Shown[s.Id]).DefaultIfEmpty(1).Average();
        double far = g.Stars.Where(s => N.Vector3.Distance(s.Position, view.Eye) > 300f && s.Kind == StarKind.YellowDwarf).Select(s => (double)view.Shown[s.Id]).DefaultIfEmpty(0).Average();
        Check(near > far * 2, $"brightness comes from distance: yellow dwarfs near {near:F3}, far {far:F3}");
    }

    void Jump(Galaxy g, SkyView a, int home)
    {
        int to = g.Neighbours(home).Last();
        SkyView b = SkyView.From(g, to);
        N.Vector3 hop = g.Stars[to].Position - g.Stars[home].Position;
        double worst = 0, nearShift = 0, farShift = 0;
        int near = 0, far = 0;
        foreach (Star s in g.Stars)
        {
            if (s.Id == home || s.Id == to) continue;
            N.Vector3 truth = N.Vector3.Normalize(s.Position - g.Stars[to].Position);
            worst = Math.Max(worst, Angle(truth, b.Direction[s.Id]));
            double shift = Angle(a.Direction[s.Id], b.Direction[s.Id]);
            float d = N.Vector3.Distance(s.Position, g.Stars[home].Position);
            if (d < 60f) { nearShift += shift; near++; }
            else if (d > 400f) { farShift += shift; far++; }
        }
        Check(worst < 1e-3, $"after a jump of {hop.Length():F1} LY every star stands in its true direction from there (worst {worst:E1} degrees)");
        Check(nearShift / Math.Max(near, 1) > farShift / Math.Max(far, 1) * 4, $"constellations shift by parallax: stars within 60 LY {nearShift / Math.Max(near, 1):F1} degrees on average, past 400 LY {farShift / Math.Max(far, 1):F2}");
        N.Vector3 back = N.Vector3.Normalize(g.Stars[home].Position - g.Stars[to].Position);
        Check(Angle(b.Direction[home], back) < 1e-3 && b.Resolved[home], "the star you left is in the sky behind you, just where it should be");
        Check(!b.Resolved[to], "and the star you came to is the sun now, not a point in the sky");
        var charts = new Charts();
        charts.Visited.Add(PlanetSurface.Skies.Anchor.Root(g, home).Key);
        var shown = charts.Shown(g);
        Check(shown.Count == g.Neighbours(home).Count + 1 && !shown.Contains(0), "the map shows where you have been and its neighbours, not the rest of the galaxy");
        charts.Visited.Add(PlanetSurface.Skies.Anchor.Root(g, to).Key);
        Check(charts.Shown(g).Count > shown.Count, "and each jump reveals more");
    }

    /// <summary>From any system the core is a real feature of the sky: a dense glow in its true direction.</summary>
    void CoreGlow(Galaxy g)
    {
        float Light(SkyView v, N.Vector3 dir)
        {
            var (f, s, t) = SkyView.Face(N.Vector3.Normalize(dir));
            int x = Math.Clamp((int)((s * 0.5f + 0.5f) * SkyView.GlowSize), 0, SkyView.GlowSize - 1), y = Math.Clamp((int)((t * 0.5f + 0.5f) * SkyView.GlowSize), 0, SkyView.GlowSize - 1), k = (x + y * SkyView.GlowSize) * 3;
            return v.Glow[f][k] + v.Glow[f][k + 1] + v.Glow[f][k + 2];
        }
        for (int i = 0; i < 4; i++)
        {
            Star[] rim = g.Stars.Where(s => s.Region is Region.OuterArm or Region.Periphery && s.Nebula < 0).ToArray();
            Star from = rim[_rng.Next(rim.Length)];
            SkyView v = SkyView.From(g, from.Id);
            N.Vector3 core = N.Vector3.Normalize(-from.Position);
            N.Vector3 side = N.Vector3.Normalize(N.Vector3.Cross(core, N.Vector3.UnitY));
            float peak = 0f;
            for (int a = 0; a < 200; a++)
                peak = MathF.Max(peak, Light(v, core + new N.Vector3((float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f) * 0.05f));
            // Along the band a quarter of the sky away: the arms, without the core.
            float band = 0f;
            for (int a = 0; a < 200; a++)
                band += Light(v, core + side * ((float)_rng.NextDouble() * 0.5f + 0.9f) * (a % 2 == 0 ? 1f : -1f)) / 200f;
            Check(peak > 0.15f && peak > band * 2f, $"seen from {g.Name(from.Id)}, {from.Position.Length():F0} LY out, the core glows in its true direction: {peak:F2} against {band:F2} along the band");
        }
    }

    void FromInside(Galaxy g)
    {
        Nebula n = g.Nebulae.OrderByDescending(x => x.Radius).First(x => x.Kind == NebulaKind.Emission);
        Star inside = g.Stars.Where(s => s.Nebula == n.Id).OrderBy(s => N.Vector3.Distance(s.Position, n.Centre)).First();
        SkyView within = SkyView.From(g, inside.Id);
        // Outside: from the nebula's own distance out along the plane it covers a patch, and the sky behind you is dark.
        N.Vector3 outward = N.Vector3.Normalize(n.Centre with { Y = 0f });
        SkyView away = SkyView.Bake(g, n.Centre + outward * (n.Radius * 3.2f));
        float Lit(SkyView v, N.Vector3 dir)
        {
            var (f, s, t) = SkyView.Face(N.Vector3.Normalize(dir));
            int x = Math.Clamp((int)((s * 0.5f + 0.5f) * SkyView.GlowSize), 0, SkyView.GlowSize - 1), y = Math.Clamp((int)((t * 0.5f + 0.5f) * SkyView.GlowSize), 0, SkyView.GlowSize - 1), k = (x + y * SkyView.GlowSize) * 3;
            return v.Glow[f][k] + v.Glow[f][k + 1] + v.Glow[f][k + 2];
        }
        var dirs = new List<N.Vector3>();
        for (int i = 0; i < 400; i++) dirs.Add(N.Vector3.Normalize(new N.Vector3((float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f)));
        // Median, so the galaxy's band doesn't count.
        float Median(SkyView v) => dirs.Select(d => Lit(v, d)).OrderBy(x => x).ElementAt(dirs.Count / 2);
        float inMedian = Median(within), outMedian = Median(away);
        Check(inMedian > outMedian * 3f, $"from inside a nebula it fills the sky: typical direction {inMedian:F3}, from outside {outMedian:F3}");
        N.Vector3 toward = N.Vector3.Normalize(n.Centre - away.Eye);
        float patch = 0f;
        for (int i = 0; i < 40; i++)
            patch = MathF.Max(patch, Lit(away, toward + new N.Vector3((float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f) * 0.3f));
        Check(patch > Lit(away, -toward) * 3f, $"from outside it is a patch in its real direction: toward it {patch:F3}, behind you {Lit(away, -toward):F3}");
        Nebula dark = g.Nebulae.OrderByDescending(x => x.Dust).First(x => x.Kind == NebulaKind.Dark);
        Check(g.Clear(dark.Centre - N.Vector3.UnitX * dark.Radius * 2f, dark.Centre + N.Vector3.UnitX * dark.Radius * 2f) < 0.97f || g.Clear(dark.Centre - N.Vector3.UnitZ * dark.Radius * 2f, dark.Centre + N.Vector3.UnitZ * dark.Radius * 2f) < 0.97f, "a dark nebula blocks the light of what lies behind it");
    }

    /// <summary>The sky over the map's north and south seam: one sky on both sides, and no jump on the way.</summary>
    void Frames()
    {
        const double H = 8000;
        Check(Math.Abs(SkyFrame.SeamColatitude(2000, H) - Math.PI / 4) < 1e-9 && Math.Abs(SkyFrame.SeamColatitude(6500, H) - 6500 / H * Math.PI) < 1e-9, "away from the seam the sky is the true one");
        N.Vector3 Up(double z)
        {
            var (_, up, _) = StarSystem.FrameAt(1.2, SkyFrame.SeamColatitude(z, H));
            return new N.Vector3((float)up.X, (float)up.Y, (float)up.Z);
        }
        N.Vector3 South(double z)
        {
            var (_, _, south) = StarSystem.FrameAt(1.2, SkyFrame.SeamColatitude(z, H));
            return new N.Vector3((float)south.X, (float)south.Y, (float)south.Z);
        }
        Check(Angle(Up(0.01), Up(H - 0.01)) < 0.01 && Angle(South(0.01), South(H - 0.01)) < 0.01, $"both sides of the seam are one sky ({Angle(Up(0.01), Up(H - 0.01)):F3} degrees apart)");
        double worst = 0, last = SkyFrame.SeamColatitude(0, H);
        for (double z = 1; z <= H; z += 1)
        {
            double c = SkyFrame.SeamColatitude(z, H);
            worst = Math.Max(worst, Math.Abs(c - last) * 180.0 / Math.PI);
            last = c;
        }
        Check(worst < 1.0, $"walking the whole way round, the sky never turns faster than {worst:F2} degrees a metre");
        Check(Math.Abs(SkyFrame.SeamColatitude(0, H) - Math.PI / 2) < 1e-9, "and the seam's sky stands on the same longitude, so night stays night there");
    }

    void Trail()
    {
        var t = new MapTrail { You = 7 };
        t.Open(MapLevel.Local);
        Check(t.Star == 7, "the map starts where you are");
        Check(t.Up() && t.Up() && t.Up() && t.Up() && t.Level == MapLevel.Galaxy && !t.Up(), "up from the ground: world, high orbit, system, galaxy, and no further");
        t.OpenStar(99);
        Check(t.Level == MapLevel.System && t.Star == 99 && !t.CanGoDown && !t.Down(), "down to any star's system; an unvisited one goes no lower");
        Check(t.Crumbs("Vask").Select(c => c.name).SequenceEqual(new[] { "GALAXY", "VASK" }), "and the trail says so");
        t.Up();
        t.OpenStar(7);
        Check(t.Down() && t.Level == MapLevel.HighOrbit && t.Down() && t.Level == MapLevel.World && t.Down() && t.Level == MapLevel.Local && !t.Down(), "your own star goes all the way down to the ground under you");
        Check(t.Crumbs("Vask").Count == 5, "the trail from the ground names every level");
        t.Open(MapLevel.Galaxy);
        t.OpenStar(99);
        t.Open(MapLevel.World);
        Check(t.Star == 7, "a world on the map is always yours");
        var view = new GalaxyMapView { Focus = new N.Vector3(100, 5, -40), Distance = 80 };
        view.Project(view.Focus, 1000f, out N.Vector2 at, out float depth);
        Check(at.Length() < 1e-3f && Math.Abs(depth - 80f) < 1e-3f, "the 3D map turns round its focus");
        N.Vector3 above = view.Focus + N.Vector3.UnitY * 20f;
        view.Project(above, 1000f, out N.Vector2 high, out _);
        Check(high.Y < 0f, "a star over the plane stands above the plane on the screen");
        double yaw = view.Yaw;
        view.Turn(50f, 0f);
        N.Vector3 off = view.Focus + N.Vector3.UnitX * 20f;
        view.Project(off, 1000f, out N.Vector2 one, out _);
        view.Turn(100f, 0f);
        view.Project(off, 1000f, out N.Vector2 two, out _);
        Check(view.Yaw != yaw && N.Vector2.DistanceSquared(one, two) > 1f, "a drag turns the map");
        view.Turn(0f, 100000f);
        Check(view.Pitch <= 1.5, "and it stops short of tipping over the pole");
        view.Zoom(-100);
        Check(view.AtClosest, "the wheel closes in as far as a star");
        view.Zoom(100);
        Check(view.Distance == GalaxyMapView.Widest, "and out as far as the whole galaxy");
    }

    // ---- The climb, through the real game ----------------------------------------------------------

    readonly N.Vector3[] _watch = new N.Vector3[3];
    N.Vector3[] _last;
    double _worstStep;
    string _worstAt = "";
    bool _sawSurface, _sawUnder, _sawOver, _sawSpace, _picked;
    readonly Dictionary<string, double> _truth = new();

    public override void _PhysicsProcess(double delta)
    {
        if (_climb == null) return;
        bool more;
        try { more = _climb.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"the climb threw: {e}");
            more = false;
        }
        Watch();
        if (more) return;
        _climb = null;
        Finish();
    }

    /// <summary>What the sky's own materials say a catalogue direction looks like in the world, this tick.</summary>
    void Watch()
    {
        GalaxySky stars = _game.Surface?.Sky?.Stars;
        if (stars?.View == null || _game.Phase != Phase.Playing) return;
        if (!_picked)
        {
            _picked = true;
            for (int i = 0; i < 3; i++) _watch[i] = stars.View.Direction[stars.Galaxy.Neighbours(stars.Here)[i]];
        }
        var space = _game.Orbit?.Space;
        bool inSpace = space?.World?.Environment != null;
        var material = (inSpace ? space.Environment : _game.Surface.Sky.Environment).Sky.SkyMaterial as ShaderMaterial;
        Basis turn = (Basis)material.GetShaderParameter("star_turn");
        Basis sky = inSpace ? Basis.FromEuler(space.Environment.SkyRotation) : Basis.Identity;
        var now = new N.Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            Vector3 w = sky * (turn.Inverse() * new Vector3(_watch[i].X, _watch[i].Y, _watch[i].Z));
            now[i] = new N.Vector3(w.X, w.Y, w.Z);
        }
        float y = _game.Survivor?.Seated?.Body.Position.Y ?? 0f;
        string where = inSpace ? "space" : _game.InOrbit ? "over the cap" : y > 300f ? "under the cap" : "the ground";
        if (where == "the ground") _sawSurface = true;
        else if (where == "under the cap") _sawUnder = true;
        else if (where == "over the cap") _sawOver = true;
        else _sawSpace = true;
        // Measured from the seat: getting there is staged, and walking a kilometre on so small a world turns the sky too.
        if (_last != null && _game.Survivor?.Seated != null)
        {
            double step = 0;
            for (int i = 0; i < 3; i++) step = Math.Max(step, Angle(now[i], _last[i]));
            if (step > _worstStep) (_worstStep, _worstAt) = (step, $"{where}, {y:F0} m");
        }
        if (_game.Orbit is { } orbit)
        {
            // The truth, from the one function the map and the visor use.
            Vector3 say = _game.Spaceflight.LookToward(stars.Galaxy.Neighbours(stars.Here)[0]);
            _truth[where] = Math.Max(_truth.GetValueOrDefault(where), inSpace || _game.InOrbit ? Angle(new N.Vector3(say.X, say.Y, say.Z), now[0]) : 0);
        }
        _last = now;
    }

    void Finish()
    {
        Check(_sawSurface && _sawUnder && _sawOver && _sawSpace, $"the climb went from the ground, under the cap and over it, to space ({_sawSurface}, {_sawUnder}, {_sawOver}, {_sawSpace})");
        Check(_worstStep < 0.5, $"no star jumps anywhere on the way: worst step in one tick {_worstStep:F3} degrees ({_worstAt})");
        foreach (var (where, angle) in _truth) Check(angle < 0.5, $"{where}: the sky's own uniforms agree with the map's direction to a star, worst {angle:F3} degrees");
        GalaxySky s = _game.Surface.Sky.Stars;
        Check(s.Galaxy.Stars[s.Home].Kind == _game.Surface.Planet.Sky.Star, $"this world's home star is a {s.Galaxy.Stars[s.Home].Kind}, the class of its own sun; id {s.Home}, {s.Galaxy.Name(s.Home)}");
        StarSystem system = _game.Surface.Planet.StarSystem;
        Check(system.StarKey == s.Galaxy.SystemSeed(s.Home), "and the system model is built from that star's own catalogue seed");
        Check(system.Bodies.Count(b => b.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant or OrbiterKind.Moon) >= 8 && system.Meets(_game.Place.Set) == null, "with all a start system promises");
        GD.Print($"timings: galaxy made in {s.MakeMs:F0} ms and sky baked in {s.BakeMs:F0} ms on workers; {s.UploadMs:F1} ms on the main thread to upload {s.TextureBytes / 1024} KB");
        Check(s.UploadMs < 12.0, "the upload is no visible hitch: one texture a frame");
        Report();
    }

    void Report()
    {
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    static double Angle(N.Vector3 a, N.Vector3 b) => Math.Atan2(N.Vector3.Cross(a, b).Length(), N.Vector3.Dot(a, b)) * 180.0 / Math.PI;

}
