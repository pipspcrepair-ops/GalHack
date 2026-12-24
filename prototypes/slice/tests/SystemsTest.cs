using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Skies;
using GalHack.Items.Bridge;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The star-system and planet rules (the owner's, 13, 17 and 22 Nov), over fresh random systems every run (no seed
/// is ever pinned): gravity is the size class's from the one table; the smallest bodies are almost all vacuum and
/// the largest never, with the densest air; a moon is smaller than what it orbits (a giant's any size), some of a
/// giant's moons have moons of their own, in reach and on the one clock; suns and gas giants out-size every world
/// you could land on, have bands, storms and spots and no ground; warp fuel lies on vacuum worlds only (as a
/// deposit, plus loot in space places and ships), fold fuel on the dangerous high-gravity ones (plus ships), and
/// the drives' materials with them: each drive's whole bill, walked down to ore, comes from its own worlds and is dug
/// and made there (SystemsTest.Drives.cs); every system holds a high-gravity world; a start system is any system (no moon is
/// made for it, as the owner ruled 9 Dec); moons have no rings, and a ring's look follows the frost line and its
/// giant's moons; every landable world holds what the cheapest flyer the recipe tree allows takes; and nothing
/// marks a planet for a jump fuel. The rules on the systems' bodies run over thousands of systems; the ones
/// that need a world's map over the first <see cref="Mapped"/>.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/SystemsTest.tscn
/// </summary>
public partial class SystemsTest : Node
{
    const int Systems = 4000, Mapped = 240;
    const double TimeLimitMinutes = 12;

    /// <summary>
    /// Warp cells for a first warp jump: 15, a cell a chart AU, past any world's distance from its star (GalaxyTest measures under 10 AU).
    /// The warp drive has no reach of its own since 21 Dec (owner); 15 is what a wreck's warp drive hold carries (orbit.json).
    /// </summary>
    internal const int FirstJumpCells = 15;


    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(TimeLimitMinutes);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        GalHack.Testing.Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>The set each start system was generated carrying.</summary>
    static readonly Dictionary<StarSystem, Requirements> Sets = new(ReferenceEqualityComparer.Instance);

    /// <summary>The body each start is on: the anchor when its set fixes the world, else the search's first that it takes.</summary>
    static readonly Dictionary<StarSystem, Orbiter> StartBodies = new(ReferenceEqualityComparer.Instance);

    /// <summary>The worlds you can land on: planets and moons with ground.</summary>
    static IEnumerable<Orbiter> Landable(StarSystem s) => s.Bodies.Where(b => b.Spec != null);

    void Run()
    {
        var systems = new List<StarSystem>();
        var daySeconds = new List<double>();
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(Systems)) // the run's start and more of its kind
        {
            PlanetSurface.World.StartPlace start = Starts.Of(world);
            StarSystem system = start.System;
            systems.Add(system);
            Sets[system] = world.Set;
            StartBodies[system] = start.Body;
            daySeconds.Add(system.DayMinutes * 60.0);
        }
        GD.Print($"({systems.Count} systems round {StartBodies.Values.Select(b => b.Spec.Seed).Distinct().Count()} distinct start worlds, {systems.Sum(s => Landable(s).Count())} worlds with ground; maps for the first {Mapped})");
        MoonSpeeds(systems, daySeconds);
        Gravity(systems);
        Vacuum(systems);
        Barren(systems);
        OneRecord(systems);
        Moons(systems);
        StartMoons(systems);
        WayToADrive(systems);
        Planes(systems);
        Rings(systems);
        SunsAndGiants(systems);
        HeavyWorlds(systems);
        DriveMaterials(systems);
        WayOut();
        List<StarSystem> mapped = systems.Take(Mapped).ToList();
        Memory("the systems made");
        List<Ground> ground = Survey(mapped);
        Memory($"{ground.Count} worlds' maps read");
        Fuels(ground);
        NoWaterOnBareWorlds(ground, mapped);
        DriveBills(ground);
        BarrenMaps(ground);
        Flyer(ground);
        Loot();
        NoMarkers(systems);
        DriveProof(mapped.Take(2));
        Memory("the proof dug and made");
    }

    /// <summary>Prints what the process holds now and the most it has held (the test is kept to a few GB).</summary>
    static void Memory(string when)
    {
        using var self = Process.GetCurrentProcess();
        GD.Print($"(memory after {when}: {GC.GetTotalMemory(false) / 1e9:F2} GB managed, {self.WorkingSet64 / 1e9:F2} GB held, peak {self.PeakWorkingSet64 / 1e9:F2} GB)");
    }

    // ---- 0. Moons can be caught; planets keep their years -----------------------------------------

    void MoonSpeeds(List<StarSystem> systems, List<double> daySeconds)
    {
        int moons = 0, fast = 0, unlocked = 0, years = 0, offYear = 0;
        double fastest = 0;
        for (int i = 0; i < systems.Count; i++)
        {
            StarSystem s = systems[i];
            foreach (Orbiter b in s.Bodies)
            {
                if (b.Kind == OrbiterKind.Moon)
                {
                    moons++;
                    double v = Math.Tau * b.Orbit / (b.Period * daySeconds[i]);
                    fastest = Math.Max(fastest, v);
                    if (v > StarSystem.MoonSpeedCap + 1e-6) fast++;
                    if (b != s.Home && b.DayLength != b.Period) unlocked++;
                }
                else if (b.Parent == s.Star)
                {
                    years++;
                    if (Math.Abs(b.Period / (StarSystem.TemperateYearDays * Math.Pow(b.Habitable, 1.5)) - 1) > 1e-9) offYear++;
                }
            }
        }
        Check(moons > systems.Count && fast == 0,
            $"moons: all {moons} go round their parents at {StarSystem.MoonSpeedCap:F0} m/s at most, fastest {fastest:F1} m/s ({fast} over)");
        Check(unlocked == 0, $"moons: every one keeps one face to its parent, its day its month ({unlocked} did not)");
        Check(years > systems.Count && offYear == 0, $"moons: all {years} planets, giants and belts keep the year their distance gives ({offYear} did not)");
    }

    // ---- 1. Gravity comes from size ---------------------------------------------------------------

    void Gravity(List<StarSystem> systems)
    {
        int off = 0, worlds = 0;
        var bySize = new SortedDictionary<int, HashSet<float>>();
        foreach (StarSystem s in systems)
            foreach (Orbiter b in Landable(s))
            {
                worlds++;
                float g = new PlanetSurface.World.WorldRules(b.Spec, Slice.Game.GameData.Shared.Rules.Climate).Gravity; // the world's own rules
                // The owner's ladder (22 Nov): 8 km 0.2 g, 16 km 1 g, 32 km 2.2 g, 64 km 5 g, from the one table.
                float want = 9.8f * (b.Spec.WidthKm switch { 8 => 0.2f, 16 => 1f, 32 => 2.2f, 64 => 5f, _ => float.NaN });
                if (!(Math.Abs(g - want) < 1e-3f)) off++;
                if (!bySize.TryGetValue(b.Spec.WidthKm, out var set)) bySize[b.Spec.WidthKm] = set = new HashSet<float>();
                set.Add(MathF.Round(g, 3));
            }
        Check(off == 0 && bySize.Count == 4 && bySize.Values.All(v => v.Count == 1),
            $"gravity: every one of {worlds} worlds pulls its size's: {string.Join(", ", bySize.Select(p => $"{p.Key} km {p.Value.First():F2} m/s²"))} ({off} did not)");
    }

    // ---- 2. Air by size: the smallest almost all vacuum, the largest never and the densest ------------

    void Vacuum(List<StarSystem> systems)
    {
        var total = new SortedDictionary<int, int>();
        var airless = new SortedDictionary<int, int>();
        var thick = new SortedDictionary<int, (float Min, float Max)>();
        int smallMoons = 0, smallMoonsBare = 0, kindsThinner = 0;
        foreach (StarSystem s in systems)
            foreach (Orbiter b in Landable(s))
            {
                if (b == s.Home) continue;
                int w = b.Spec.WidthKm;
                if (b.Kind == OrbiterKind.Moon && b.Parent is { Kind: OrbiterKind.Planet, Spec.WidthKm: PlanetSpec.StartWidthKm }) { smallMoons++; smallMoonsBare += b.Spec.Airless ? 1 : 0; }
                total[w] = total.GetValueOrDefault(w) + 1;
                if (b.Spec.Airless)
                {
                    airless[w] = airless.GetValueOrDefault(w) + 1; // what it is and its weather: Barren
                    continue;
                }
                // The air's thickness is rolled inside the world's size's range, and the same world's grows with its size.
                SkySystem sky = SkySystem.For(b.Spec), start = SkySystem.For(PlanetSpec.Roll(b.Spec.Seed, b.Spec.Archetype, b.Spec.Variant, PlanetSpec.StartWidthKm, b.Spec.Airless, b.Spec.Star));
                var (lo, hi) = thick.GetValueOrDefault(w, (float.MaxValue, 0f));
                thick[w] = (MathF.Min(lo, sky.Air.Thickness), MathF.Max(hi, sky.Air.Thickness));
                if (sky.Air.Kind != start.Air.Kind || (w > PlanetSpec.StartWidthKm ? sky.Density <= start.Density : w < PlanetSpec.StartWidthKm && sky.Density >= start.Density)) kindsThinner++;
            }
        double Rate(int w) => airless.GetValueOrDefault(w) / (double)Math.Max(1, total.GetValueOrDefault(w));
        string rates = string.Join(", ", total.Keys.Select(w => $"{w} km {Rate(w) * 100:F1}% of {total[w]}"));
        Check(total.GetValueOrDefault(8) > 500 && Rate(8) is > 0.92 and < 0.98, $"vacuum: the smallest bodies are about 95% airless ({rates})");
        Check(total.GetValueOrDefault(64) > 50 && Rate(64) == 0.0, $"vacuum: the largest worlds always have air ({rates})");
        var widths = total.Keys.ToList();
        bool falling = true;
        for (int i = 1; i < widths.Count; i++) falling &= Rate(widths[i]) < Rate(widths[i - 1]);
        Check(falling, $"vacuum: the bigger the body the likelier it keeps its air ({rates})");
        bool inRange = thick.Count == 4 && thick.All(p => PlanetSpec.AirThicknessRanges[PlanetSpec.ClassOf(p.Key)] is var (low, high) && p.Value.Min >= low && p.Value.Max <= high);
        Check(inRange && kindsThinner == 0, $"air: every body's thickness inside its size's range ({string.Join(", ", thick.Select(p => $"{p.Key} km {p.Value.Min:F2} to {p.Value.Max:F2}"))}); the same world's air is denser made bigger ({kindsThinner} were not)");
        // The owner's bug (17 Nov): three small moons round a start world, every one with air. The moons of a start-sized world
        // (any system's, a start's among them: its kind may hold none) are smaller than it, so 8 km, and those are almost all airless.
        Check(smallMoons > systems.Count / 20 && smallMoonsBare >= smallMoons * 0.92, $"vacuum: the moons of a start-sized world are small and {smallMoonsBare} of {smallMoons} airless");
    }

    // ---- 3. Moons: smaller than what they orbit; a giant's any size, with moons of their own -------------

    void Moons(List<StarSystem> systems)
    {
        int moons = 0, notSmaller = 0, smallHolds = 0, ofMoons = 0, ofMoonsWrong = 0, farApart = 0;
        var giantMoonSizes = new SortedDictionary<int, int>();
        foreach (StarSystem s in systems)
            foreach (Orbiter b in Landable(s).Where(b => b.Kind == OrbiterKind.Moon))
            {
                moons++;
                Orbiter p = b.Parent;
                if (p.Kind == OrbiterKind.GasGiant) giantMoonSizes[b.Spec.WidthKm] = giantMoonSizes.GetValueOrDefault(b.Spec.WidthKm) + 1;
                else if (p.Spec == null || b.Spec.WidthKm >= p.Spec.WidthKm) notSmaller++;
                if (p.Spec?.WidthKm == PlanetSpec.Widths[0]) smallHolds++;
                if (p.Kind != OrbiterKind.Moon || p == s.Home) continue;
                // A moon's moon: its parent a giant's moon, inside half the parent's reach against the giant, on the one clock.
                ofMoons++;
                double hill = p.Orbit * p.Radius / p.Parent.Radius / Math.Cbrt(3.0);
                if (p.Parent.Kind != OrbiterKind.GasGiant || b.Orbit > hill * 0.5 + 1.0 || b.Orbit < p.Radius + b.Radius) ofMoonsWrong++;
                double day = Rolls.Of(nameof(Moons)).NextDouble() * 400.0;
                if (Math.Abs((s.Position(b, day) - s.Position(p, day)).Length - b.Orbit) > 1.0) farApart++;
            }
        Check(notSmaller == 0 && smallHolds == 0, $"moons: all {moons} are smaller than the world they orbit ({notSmaller} were not), and no 8 km world has one ({smallHolds} did)");
        Check(giantMoonSizes.Count == 4, $"moons: a giant's are of any size ({string.Join(", ", giantMoonSizes.Select(p => $"{p.Key} km x{p.Value}"))})");
        Check(ofMoons > systems.Count / 20 && ofMoonsWrong == 0 && farApart == 0,
            $"moons: {ofMoons} giants' moons have moons of their own, each in its parent's reach ({ofMoonsWrong} not) and going round it on the one clock ({farApart} off their orbit)");
        SameFromEverywhere(systems);
    }

    /// <summary>
    /// Celestial bodies are real: a moon's moon stands in the same direction from the start world's ground, from its
    /// sibling's sky and from space, because every view reads the one model (<see cref="StarSystem.See"/>, <see cref="StarSystem.SeenFrom"/>).
    /// </summary>
    void SameFromEverywhere(List<StarSystem> systems)
    {
        int seen = 0, off = 0;
        foreach (StarSystem s in systems)
            foreach (Orbiter b in s.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b.Parent.Kind == OrbiterKind.Moon && b.Parent != s.Home))
            {
                double day = Rolls.Of(nameof(SameFromEverywhere)).NextDouble() * 400.0;
                var eye = new D3(0, s.Home.Radius + 2.0, 0);
                StarSystem.Orientation o = s.Orient(day);
                D3 fromGround = o.ToSystem(s.See(b, day, eye).Direction);
                D3 at = s.Position(s.Home, day) + o.ToSystem(eye), truly = (s.Position(b, day) - at).Normalized;
                StarSystem sibling = s.SeenFrom(b.Parent);
                StarSystem.Orientation so = sibling.Orient(day);
                var near = new D3(0, b.Parent.Radius * 1.5, 0);
                D3 fromParent = so.ToSystem(sibling.See(b, day, near).Direction), trulyThere = (s.Position(b, day) - (s.Position(b.Parent, day) + so.ToSystem(near))).Normalized;
                seen++;
                if (fromGround.Dot(truly) < 1.0 - 1e-9 || fromParent.Dot(trulyThere) < 1.0 - 1e-9) off++;
            }
        Check(seen > 0 && off == 0, $"moons: each of {seen} moons' moons stands where it truly is from the ground and from its parent's sky ({off} did not)");
    }

    // ---- 3b. Orbits aren't one flat plane (owner, 22 Nov) ------------------------------------------------

    /// <summary>An orbit's normal in the system's frame, as <see cref="StarSystem.Position"/> turns it.</summary>
    static D3 Normal(double i, double node) => new(-Math.Sin(i) * Math.Sin(node), Math.Cos(i), -Math.Sin(i) * Math.Cos(node));

    static double Deg(double radians) => radians * 180.0 / Math.PI;

    void Planes(List<StarSystem> systems)
    {
        StarSystem.OrbitPlanes p = StarSystem.Planes;
        int planets = 0, flat = 0, innerOff = 0, outerTilted = 0, wanderers = 0, tooSteep = 0, near = 0, nearOff = 0, far = 0, captured = 0, backwards = 0;
        double worstNear = 0;
        foreach (StarSystem s in systems)
            foreach (Orbiter b in s.Bodies)
            {
                double i = Deg(b.Inclination);
                if (b.Parent == s.Star && (b.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant) && b != s.Home)
                {
                    planets++;
                    if (i <= p.Planets) flat++;
                    else if (b.Habitable <= StarSystem.FrostLine) innerOff++;
                    else if (i <= p.Outer) outerTilted++;
                    else if (i <= p.Wanderer) wanderers++;
                    else tooSteep++;
                    continue;
                }
                if (b.Kind != OrbiterKind.Moon || b == s.Home || b.Parent == s.Home.Parent && b.Orbit == s.Home.Orbit) continue; // the start world, and its sister on its orbit
                if (b.Orbit / b.Parent.Radius < p.LockedRadii)
                {
                    near++;
                    D3 equator = b.Parent.Axis;
                    double off = Deg(Math.Acos(Math.Clamp(Normal(b.Inclination, b.Node).Dot(equator), -1.0, 1.0)));
                    worstNear = Math.Max(worstNear, off);
                    if (off > p.NearMoons * 1.5) nearOff++;
                    continue;
                }
                far++;
                if (i > p.FarMoons) captured++;
                if (i > 90.0) backwards++;
            }
        Check(innerOff == 0 && tooSteep == 0 && flat >= planets * 0.9 && outerTilted > 0 && wanderers > 0,
            $"planes: of {planets} worlds round the star {flat} lie within {p.Planets}° of the plane, {outerTilted} outer ones up to {p.Outer}°, {wanderers} wanderers up to {p.Wanderer}° ({innerOff} inner ones off the plane, {tooSteep} steeper)");
        Check(near > 0 && nearOff == 0, $"planes: all {near} moons within {p.LockedRadii} radii keep to their parent's equator, where its rings lie ({worstNear:F1}° off at worst)");
        Check(far > 0 && Math.Abs(captured / (double)far - p.CapturedShare) < 0.03 && backwards > 0,
            $"planes: {captured} of {far} farther moons are captured, past {p.FarMoons}° ({captured * 100.0 / far:F1}%, {p.CapturedShare:P0} wanted), {backwards} going round backwards");
    }

    // ---- 4. Rings ---------------------------------------------------------------------------------------

    /// <summary>A colour's brightness: its brightest channel.</summary>
    static float Bright(Rgb c) => MathF.Max(c.R, MathF.Max(c.G, c.B));

    void Rings(List<StarSystem> systems)
    {
        int moonRings = 0, moonLooks = 0, giants = 0, ringed = 0, rockRings = 0, rockWrong = 0, iceRings = 0, rockRingsIn = 0;
        float iceBright = 1f, rockBright = 0f, crowdedOuter = 0f, openOuter = 9f;
        foreach (StarSystem s in systems)
            foreach (Orbiter b in s.Bodies)
            {
                if (b.Kind == OrbiterKind.Moon)
                {
                    if (b.Ring != null) moonRings++;
                    if (b != s.Home && b.Spec != null && (ArchetypeLook.For(b.Spec).Ring || b.Spec.Has(Modifier.RingedSky))) moonLooks++;
                    continue;
                }
                if (b.Kind == OrbiterKind.Planet && b.Ring is { } own)
                {
                    rockRings++;
                    if (b.Spec.WidthKm < PlanetSpec.StartWidthKm || own.Outer != StarSystem.SmallRing) rockWrong++;
                }
                if (b.Kind != OrbiterKind.GasGiant) continue;
                // The odds leave out the start's own giant, whose rings come from its sky's roll; the look is every giant's.
                if (b != s.Neighbour) { giants++; ringed += b.Ring != null ? 1 : 0; }
                if (b.Ring is not { } ring) continue;
                if (b.Habitable > StarSystem.FrostLine) iceRings++;
                else rockRingsIn++;
                bool crowded = s.Under(b).Count(m => m.Spec.HighGravity) >= StarSystem.CrowdingMoons;
                if (b.Habitable > StarSystem.FrostLine && !crowded) iceBright = MathF.Min(iceBright, Bright(ring.Color));
                if (b.Habitable <= StarSystem.FrostLine && !crowded) rockBright = MathF.Max(rockBright, Bright(ring.Color));
                if (crowded) crowdedOuter = MathF.Max(crowdedOuter, (float)ring.Outer);
                else openOuter = MathF.Min(openOuter, (float)ring.Outer);
            }
        Check(moonRings == 0 && moonLooks == 0, $"rings: no moon has rings, in the model or in its own look ({moonRings} did, {moonLooks} looked it)");
        Check(giants > 0 && Math.Abs(ringed / (double)giants - 0.45) < 0.04, $"rings: {ringed} of {giants} giants are ringed (45% wanted)");
        Check(rockWrong == 0 && rockRings < giants / 10, $"rings: {rockRings} rocky worlds have rings, all start-sized or bigger and narrow ({rockWrong} not)");
        Check(iceRings > 0 && rockRingsIn > 0 && iceBright > rockBright && crowdedOuter < openOuter,
            $"rings: the {iceRings} ice rings past the frost line are brighter (at least {iceBright:F2}) than the {rockRingsIn} of rock and dust in (at most {rockBright:F2}); a giant with several large moons keeps a smaller ring (out to {crowdedOuter:F2} radii, others {openOuter:F2} or more)");
    }

    // ---- 5. Drive materials ----------------------------------------------------------------------------

    void DriveMaterials(List<StarSystem> systems)
    {
        int faults = 0;
        foreach (StarSystem s in systems)
            if (s.Meets(Sets[s]) is { } fault) { faults++; GD.Print($"   start fault: {fault}"); }
        Check(faults == 0, $"drives: in all {systems.Count} systems a start meets what it was made to carry ({faults} faults)");
    }

    // ---- 3. Suns and gas giants -----------------------------------------------------------------------

    void SunsAndGiants(List<StarSystem> systems)
    {
        int bigs = 0, small = 0, ground = 0, plain = 0, geoOnGround = 0;
        var tiny = new SortedDictionary<string, int>();
        foreach (StarSystem s in systems)
        {
            double largest = Landable(s).Max(b => b.Radius);
            foreach (Orbiter b in s.Bodies.Where(b => b.Kind is OrbiterKind.Star or OrbiterKind.GasGiant))
            {
                bigs++;
                // A sun is its kind's true size at the ruler (docs/solar-systems.md section 6): a neutron star's or a black hole's is
                // smaller than a world, as a start under any star now meets; a giant is bigger than every world.
                bool sun = b.Kind == OrbiterKind.Star, smaller = b.Radius <= StarSystem.LargestLandableRadius || b.Radius <= largest;
                if (sun && smaller) tiny[s.Kind.ToString()] = tiny.GetValueOrDefault(s.Kind.ToString()) + 1;
                if (sun ? Math.Abs(b.Radius - StarSystem.StarRadius(s.Kind)) > 1e-6 * b.Radius : smaller) small++;
                if (b.Spec != null) ground++;
                Geography g = b.Geography;
                bool bands = b.Kind == OrbiterKind.GasGiant ? g is { BandCount: > 0 } : g != null;
                if (g == null || !bands || g.Marks.Count == 0 || g.Marks.Any(m => m.Size <= 0 || Math.Abs(m.Latitude) > Math.PI / 2)) plain++;
            }
            geoOnGround += s.Bodies.Count(b => b.Spec != null && b.Geography != null);
        }
        Check(small == 0, $"suns and giants: all {bigs} suns are their kind's true size and giants bigger than the largest landable world ({StarSystem.LargestLandableRadius / 1000:F1} km radius) and than every world in their system ({small} were not; suns smaller than a world: {(tiny.Count == 0 ? "none" : string.Join(", ", tiny.Select(kv => $"{kv.Value} {kv.Key}")))})");
        Check(ground == 0 && geoOnGround == 0, $"suns and giants: none has a surface to land on, and no world with ground wears a giant's bands ({ground} did, {geoOnGround} worlds)");
        Check(plain == 0, $"suns and giants: each has its bands, storms or spots ({plain} had none)");
    }

    // ---- 6. Every system has a dangerous high-gravity world -----------------------------------------------

    void HeavyWorlds(List<StarSystem> systems)
    {
        int without = 0, wrongSizeHome = 0, total = 0;
        var sizes = new SortedDictionary<int, int>();
        foreach (StarSystem s in systems)
        {
            var heavy = Landable(s).Where(b => b.Spec.HighGravity).ToList();
            if (heavy.Count == 0) without++;
            total += heavy.Count;
            foreach (Orbiter b in heavy) sizes[b.Spec.WidthKm] = sizes.GetValueOrDefault(b.Spec.WidthKm) + 1;
            if (StartBodies[s].Spec.WidthKm != PlanetSpec.StartWidthKm && Sets[s].WidthKm == null) wrongSizeHome++;
        }
        Check(without == 0, $"every system has a dangerous high-gravity world ({without} of {systems.Count} had none; {total} found, by size: {string.Join(", ", sizes.Select(p => $"{p.Key} km x{p.Value}"))})");
        Check(wrongSizeHome == 0, $"the start world is 16 km unless a size was asked for it ({wrongSizeHome} were not)");
    }

    // ---- 7. A start's moons are as any system rolls them -----------------------------------------------------

    /// <summary>
    /// A start system is generated as any system is (owner, 9 Dec): no moon is made for it, so a start world may have no vacuum moon
    /// in thruster reach (the old guarantee: within seven of the world's radii, past the world's own, and the sister of a giant's moon)
    /// and the way off is whatever the galaxy rolled. Counted over the fresh starts.
    /// </summary>
    void StartMoons(List<StarSystem> systems)
    {
        const double Reach = 8.0;
        int near = systems.Count(s => s.Bodies.Any(b => b.Kind == OrbiterKind.Moon && b != s.Home && b.Spec is { Airless: true } && Slice.Worlds.WorldManager.Apart(s.Home, b) <= s.Home.Radius * Reach));
        int inOrbit = systems.Count(s => Slice.Worlds.WorldManager.MoonsIn(Slice.Orbit.OrbitRules.Shared, s, s.Home).Any());
        Check(near < systems.Count, $"start: a start is an ordinary system, no vacuum moon made for it: {near} of {systems.Count} fresh starts ({near * 100.0 / systems.Count:F1}%) have one within {Reach:F0} of their world's radii; {inOrbit} ({inOrbit * 100.0 / systems.Count:F1}%) have a moon in their world's orbit world");
    }

    /// <summary>
    /// Every world has a way to a first warp drive (T4.3; owner, 9 Dec): its metal in reach of a craft of thrusters, or a wreck that
    /// had one overhead, its hold with the cells to jump to the nearest world that holds their ore, however far round its star that stands.
    /// Every orbit world of every system here, the start's and the rest; one that rolls a way already keeps its places as rolled.
    /// </summary>
    void WayToADrive(List<StarSystem> systems)
    {
        OrbitRules rules = OrbitRules.Shared;
        PoiGenerator.Gen.PoiLibrary library = WorldChoice.Library;
        int worlds = 0, needing = 0, given = 0, without = 0, changed = 0;
        string first = null, farthest = null;
        int cells = rules.LootFor("warp_drive").Where(l => l.item == "warp-cell").Sum(l => l.least), noOre = 0, heavy = 0;
        var trips = new SortedDictionary<int, int>();
        foreach (StarSystem s in systems)
            foreach (Orbiter b in s.Bodies.Where(b => b.Spec != null && !(b.Parent is { Kind: not OrbiterKind.Star } parent && Slice.Worlds.WorldManager.Stays(rules, parent, b))))
            {
                static bool Drove(List<PoiGenerator.Gen.OrbitPoi> places) => places.Any(p => p.Overhead && p.Site.HadWarp);
                static string Told(List<PoiGenerator.Gen.OrbitPoi> places) => string.Join("; ", places.Select(p => $"{p} {p.Bearing} {p.Seed}"));
                var places = Derelicts.Over(library, rules, s, b);
                var plain = PoiGenerator.Gen.OrbitPlacement.Place(library, OrbitZone.OrbitSeed(s, b));
                worlds++;
                bool needs = Derelicts.NeedsDrive(rules, s, b), had = Drove(plain);
                if (needs) needing++;
                if (needs && !had) given++;
                if (needs)
                {
                    static bool Pentaxite(Orbiter o) => o.Spec is { } spec && DepositField.Holds(spec).Contains(DepositKind.WarpFuel);
                    var ores = s.Bodies.Where(Pentaxite).ToList();
                    // A world a first ship can lift off again, where the system has one.
                    if (ores.Any(o => !o.Spec.HighGravity)) ores.RemoveAll(o => o.Spec.HighGravity);
                    else if (ores.Count > 0) heavy++;
                    if (ores.Count == 0) noOre++;
                    else
                    {
                        // From the far side of its own space, as a jump starts in orbit and burns a cell for each AU begun.
                        int trip = Pentaxite(b) ? 0 : ores.Min(o => (int)Math.Ceiling((Farthest(b, o) + rules.Space.ZoneRadius) / StarSystem.AuMetres));
                        trips[trip] = trips.GetValueOrDefault(trip) + 1;
                        if (trip == trips.Keys.Max()) farthest = $"{b.Name}, {b.Spec}, orbit {OrbitZone.OrbitSeed(s, b)}";
                    }
                }
                if (needs && !Drove(places)) { without++; first ??= $"{b.Name}, {b.Spec}, orbit {OrbitZone.OrbitSeed(s, b)}"; }
                if ((!needs || had) && Told(places) != Told(plain)) changed++;
            }
        Check(without == 0 && given > 0 && changed == 0, $"a way to a first warp drive on every world: of {worlds} orbits {worlds - needing} have its metal in reach by thrusters, {needing} need a wreck that had one and {given} of those rolled none and are given one; {without} without{(first != null ? $" (first: {first})" : "")}, {changed} orbits with a way already changed");
        int most = trips.Count > 0 ? trips.Keys.Max() : 0;
        GD.Print($"-- cells to the nearest pentaxite, worst case: {string.Join(", ", trips.Select(t => $"{t.Key} x{t.Value}"))}; farthest {farthest} --");
        Check(noOre == 0 && trips.Count > 0 && most <= cells, $"a way to a first warp drive: the drive's wreck holds the {cells} warp cells its longest trip to pentaxite takes: {trips.Where(t => t.Key > cells).Sum(t => t.Value)} of {needing} worlds farther, the farthest {most}{(most > cells ? ", " + farthest : "")}; {noOre} with none in their system, {heavy} with it on high-gravity worlds alone");
    }

    /// <summary>The farthest apart two bodies of a system ever stand, m: their orbits below the body both go round, end to end.</summary>
    static double Farthest(Orbiter a, Orbiter b)
    {
        var above = new HashSet<Orbiter>(ReferenceEqualityComparer.Instance);
        for (Orbiter x = a; x != null; x = x.Parent) above.Add(x);
        Orbiter common = b;
        while (!above.Contains(common)) common = common.Parent;
        double sum = 0;
        for (Orbiter x = a; !ReferenceEquals(x, common); x = x.Parent) sum += x.Orbit;
        for (Orbiter x = b; !ReferenceEquals(x, common); x = x.Parent) sum += x.Orbit;
        return sum;
    }

    /// <summary>What a deposit yields dug out, in ore: its sphere of ore at the terrain's radius, a dug cell giving 12 (the poorest grade, 0.6).</summary>
    static double Units(Planets.Gen.Deposit d)
    {
        float r = GalHack.Terrain.PlanetTerrainSource.OreRadius(d);
        return 4.0 / 3.0 * Math.PI * r * r * r * 12 * 0.6;
    }

    /// <summary>
    /// What one landable world's coarse map holds, kept in place of the map: a large world's map and deposit index run
    /// to megabytes, and thousands are walked. Its ore is what digs as itself: deposits on one spot are one ore body, the
    /// first laid there (the terrain's), so only that one counts.
    /// </summary>
    sealed record Ground(StarSystem System, Orbiter Body, Dictionary<DepositKind, double> Ore, double BiggestWarp, bool Dry, BarrenRead? Barren);

    /// <summary>Every landable world of the mapped systems, each coarse map made, read and dropped on a worker: no more than one a core is held at once.</summary>
    static List<Ground> Survey(List<StarSystem> systems)
    {
        var worlds = systems.SelectMany(s => Landable(s).Select(b => (System: s, Body: b))).ToList();
        var ground = new Ground[worlds.Count];
        System.Threading.Tasks.Parallel.For(0, worlds.Count, i =>
        {
            WorldMap map = BodySurfaces.Coarse(worlds[i].Body.Spec);
            var spots = new HashSet<(double, double)>();
            var dug = map.Deposits.All().Where(d => spots.Add((d.X, d.Y))).ToList();
            var ore = dug.GroupBy(d => d.Kind).ToDictionary(g => g.Key, g => g.Sum(Units));
            double biggest = dug.Where(d => d.Kind == DepositKind.WarpFuel).Select(Units).DefaultIfEmpty(0).Max();
            ground[i] = new Ground(worlds[i].System, worlds[i].Body, ore, biggest, Dry(map), ReadBarren(map));
        });
        return ground.ToList();
    }

    // ---- 4 and 5. The jump fuels ------------------------------------------------------------------------------

    void Fuels(List<Ground> ground)
    {
        int warpOn = 0, warpWrong = 0, hyperOn = 0, hyperMissing = 0, hyperElsewhere = 0, bare = 0, warpAdded = 0, heavy = 0;
        foreach (Ground g in ground)
        {
            Orbiter b = g.Body;
            bool warp = g.Ore.ContainsKey(DepositKind.WarpFuel), crystal = g.Ore.ContainsKey(DepositKind.Crystal);
            if (warp) warpOn++;
            // Vacuum worlds, icy or not (owner, 13 Nov), and a world its system added it to, having none (T2.11).
            bool added = (b.Spec.Added & DepositField.Bit(DepositKind.WarpFuel)) != 0;
            if (warp != (b.Spec.Airless || added)) warpWrong++;
            if (b.Spec.Airless) bare++;
            if (added) warpAdded++;
            if (b.Spec.HighGravity)
            {
                heavy++;
                if (crystal) hyperOn++;
                else hyperMissing++;
            }
            // Only the alien crystal world's own signature or a world its system added it to (T2.11), else the heavy worlds' alone.
            else if (crystal && b.Spec.Archetype != Archetype.Alien && (b.Spec.Added & DepositField.Bit(DepositKind.Crystal)) == 0) hyperElsewhere++;
        }
        Check(warpWrong == 0 && bare > 0, $"warp fuel (pentaxite): it lies on {warpOn} worlds, every vacuum one of {bare}, plus the {warpAdded} its system added it to, and no other ({warpWrong} wrong)");
        Check(hyperMissing == 0 && heavy > 0, $"fold fuel: every one of the {heavy} dangerous high-gravity worlds holds some ({hyperMissing} did not)");
        Check(hyperElsewhere == 0, $"fold fuel: it lies nowhere else, but on the alien crystal worlds that always had it and any world its system added it to ({hyperElsewhere} other worlds had it)");
    }

    // ---- 8. Every world has what the cheapest flyer takes ------------------------------------------------------------

    void Flyer(List<Ground> ground)
    {
        GameData data = GameData.Shared;
        ItemCatalogue items = data.Items;
        string folder = GameData.Own("data/blueprints");
        Expansion cheapest = null;
        string name = null;
        foreach (string file in Directory.GetFiles(folder, "*.gbp"))
        {
            Structure s;
            try { s = data.Blueprint(Path.GetFileName(file)); }
            catch { continue; }
            if (!StructureStats.Compute(s).Flies) continue;
            Expansion e = items.Graph.Expand(items.Blocks.Total(BuildingBridge.BlocksOf(s)));
            if (cheapest == null || e.Leaves.Total < cheapest.Leaves.Total) (cheapest, name) = (e, Path.GetFileName(file));
        }
        Check(cheapest != null, "flyer: the stock blueprints include a flyer");
        if (cheapest == null) return;

        // What it takes, as ore: each raw leaf of its recipe tree with its count (dug stone is everywhere).
        var need = new Dictionary<DepositKind, int>();
        foreach (var (id, n) in cheapest.Leaves)
        {
            ItemDef leaf = items.Item(id);
            if (leaf.Source == ItemSource.Dug) continue;
            if (!Enum.TryParse(leaf.DepositKind, out DepositKind kind)) { Check(false, $"flyer: {id} is a leaf of the cheapest flyer and no deposit gives it"); return; }
            need[kind] = need.GetValueOrDefault(kind) + n;
        }
        GD.Print($"(the cheapest flyer is {name}: {cheapest.Leaves.Total} ore, tier {cheapest.MaxTier}: {items.Describe(cheapest.Leaves)})");

        var short1 = new List<string>();
        foreach (Ground g in ground)
            foreach (var (kind, n) in need)
                if (g.Ore.GetValueOrDefault(kind) < n) short1.Add($"{g.Body.Spec} lacks {kind} ({g.Ore.GetValueOrDefault(kind):F0} of {n})");
        Check(short1.Count == 0, $"flyer: all {ground.Count} worlds hold the {string.Join(", ", need.Select(p => $"{p.Value} {p.Key}"))} of the cheapest flyer ({short1.Count} fell short{(short1.Count > 0 ? ": " + short1[0] : "")})");
    }

    // ---- 4 and 5, loot: in space places and in ships -----------------------------------------------------------------

    void Loot()
    {
        GameData data = GameData.Shared;
        PoiGenerator.Gen.PoiLibrary library = WorldChoice.Library;
        foreach (string fuel in new[] { "warp-cell", "fold-crystal" })
            Check(data.Items.Has(fuel) && library.Loot.Any(l => l.Id == fuel && l.Tags.Contains("ship")), $"loot: {fuel} is in the places' loot pool, leaning to ships");

        // Ships on the ground: every family tagged ship, many seeds.
        int ships = 0, withWarp = 0, withHyper = 0;
        var rng = Rolls.Of(nameof(Loot));
        foreach (var family in library.Families.Where(f => f.Tags.Contains("ship")))
            for (int i = 0; i < 40; i++)
            {
                var inst = PoiGenerator.Gen.PoiFactory.Generate(library, family, i % Math.Max(1, family.Variants.Count), family.Rarity, PoiGenerator.Gen.PoiState.Abandoned, (ulong)rng.NextInt64());
                ships++;
                var ids = inst.Caches.SelectMany(c => c.Items).Select(l => l.Id).ToHashSet();
                if (ids.Contains("warp-cell")) withWarp++;
                if (ids.Contains("fold-crystal") || ids.Contains("fold-crystal-raw")) withHyper++;
            }
        Check(withWarp > 0 && withWarp < ships, $"loot: {withWarp} of {ships} grounded or crashed ships hold warp cells, some and not all");
        Check(withHyper > 0 && withHyper < ships, $"loot: {withHyper} of {ships} grounded or crashed ships hold fold crystal (fold fuel), some and not all");

        // Wrecks in space: a system's planned derelicts, fresh seeds.
        int sites = 0, spaceWarp = 0;
        OrbitRules rules = OrbitRules.Shared;
        for (int i = 0; i < 30; i++)
        {
            var map = new GlobeMap(16000, 8000, 16000 / Math.Tau);
            foreach (DerelictPlan p in Derelicts.Plan(library, PoiGenerator.Gen.OrbitPlacement.Place(library, (ulong)rng.NextInt64()), map, 16000 / Math.Tau * 1.2, rules, data.Catalogue, data.Items, Slice.Places.Decor.Shared))
            {
                sites++;
                if (p.Loot["warp-cell"] > 0) spaceWarp++;
            }
        }
        Check(spaceWarp > 0 && spaceWarp < sites, $"loot: {spaceWarp} of {sites} wrecks in space hold warp cells, some and not all");
    }

    // ---- 10. Vacuum worlds have no liquid water -------------------------------------------------------------------

    /// <summary>No sea, lake or river on an airless world: no water or river cell, no ground under the waterline. Ice deposits stay.</summary>
    static bool Dry(WorldMap map)
    {
        for (int k = 0; k < map.Count; k++)
            if (map.Has(k, CellFlags.Water) || map.Has(k, CellFlags.River) || map.Elevation[k] < 0f || map.RiverFlow[k] > 0f) return false;
        return true;
    }

    void NoWaterOnBareWorlds(List<Ground> ground, List<StarSystem> systems)
    {
        int bare = 0, wet = 0, wetOnes = 0, withAir = 0, watery = 0, ice = 0;
        foreach (Ground g in ground)
        {
            if (!g.Body.Spec.Airless)
            {
                withAir++;
                if (!g.Dry) watery++;
                continue;
            }
            bare++;
            if (!g.Dry) wet++;
            if ((g.Body.Spec.Archetype == Archetype.Ice || g.Body.Spec is { Archetype: Archetype.Barren, Variant: Archetypes.Icy }) && g.Ore.ContainsKey(DepositKind.Water)) ice++;
        }
        // The same at the game's own resolution, on each system's smallest airless world (each map dropped once read).
        List<PlanetSpec> bare8 = systems.Select(s => Landable(s).Where(b => b.Spec.Airless).MinBy(b => b.Spec.WidthKm)?.Spec).Where(p => p != null).ToList();
        var full = new bool[bare8.Count];
        System.Threading.Tasks.Parallel.For(0, full.Length, i => full[i] = Dry(PlanetGenerator.Generate(bare8[i])));
        wetOnes = full.Count(d => !d);
        Check(bare > 0 && wet == 0, $"no water: none of {bare} airless worlds has a sea, lake or river, or ground under the waterline ({wet} had) ; {withAir} worlds with air keep theirs ({watery} have some)");
        Check(watery > 0, "no water: the worlds with air still have their seas and rivers (the rule is the vacuum's alone)");
        Check(full.Length > 0 && wetOnes == 0, $"no water: and at the game's own resolution none of the {full.Length} airless worlds made has any ({wetOnes} had)");
        Check(ice > 0, $"no water: ice deposits stay on airless ice worlds ({ice} such worlds had them)");
    }

    // ---- 9. No map marker for warp fuel -----------------------------------------------------------------------

    void NoMarkers(List<StarSystem> systems)
    {
        var fuels = new[] { "warp-fuel", "fold-fuel", "hyperdrive-fuel", "hyperspace-fuel", "warp-cell", "fold-crystal" };
        int marked = systems.Sum(s => s.Bodies.Sum(b => b.Deposits.Count(d => fuels.Any(f => d.Contains(f, StringComparison.OrdinalIgnoreCase)))));
        Check(marked == 0, $"no markers: no planet or moon in {systems.Count} systems is marked as holding a jump fuel ({marked} were)");
        Check(DepositFinder.Kinds.All(k => k is not (DepositKind.WarpFuel or DepositKind.Crystal)), "no markers: the scanner and the compass never look for a jump fuel");
    }
}
