using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using Slice.Surface;
using Weather.Model;
using Archetype = Planets.Gen.Archetype;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Regional weather on real rolled worlds, the weather model alone (no game): fresh worlds every
/// run, never a pinned seed. On each, storms are run over several stretches of its land, and every
/// hazard is checked against the ground it forms and stands on: tornadoes only over broad open warm
/// humid land and never over high mountains, waterspouts over open water, dust devils over dry loose
/// ground in clear air, blizzards on cold or high ground, fog in damp low ground. Then a front is
/// followed across the map from one region into the next.
///
/// Run: --headless --fixed-fps 60 --quit-after 60000 --path prototypes/slice res://tests/RegionTest.tscn
/// </summary>
public partial class RegionTest : Node
{
    readonly Random _rng = Rolls.From(Slice.Game.WorldChoice.Tested.Seed); // the run's dice, from its world's seed
    WeatherData _data;
    RegionRules _rules;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>One rolled world, ready for the weather: its map, and the sim's view of its land.</summary>
    sealed class World
    {
        public PlanetSpec Spec;
        public WorldMap Map;
        public Func<float, float, Ground> Land;
        public Func<float, float, bool> Sea;
    }

    /// <summary>
    /// The kinds a test plays whose weather (the data's profile for a world of that kind) holds a situation: each weather section
    /// rolls among the kinds where its situation happens (T1.15), as DustStormTest's dust storms do.
    /// </summary>
    internal static List<(string Id, Archetype Archetype, int Variant)> KindsWhere(WeatherData data, Func<WeatherSim, bool> holds) =>
        Slice.Game.WorldChoice.LayerTypes.Where(t => holds(new WeatherSim(data, SurfaceWeather.ArchetypeFor(PlanetSpec.Roll(1, t.Archetype, t.Variant) with { Modifiers = Modifier.None }), 1))).ToList();

    /// <summary>An 8 km world of one of these kinds, picked and its seed rolled from the run's dice.</summary>
    World Roll(List<(string Id, Archetype Archetype, int Variant)> kinds)
    {
        var (_, archetype, variant) = kinds[_rng.Next(kinds.Count)];
        var spec = PlanetSpec.Roll((ulong)_rng.NextInt64(), archetype, variant, 8);
        WorldMap map = PlanetGenerator.Generate(spec);
        bool Water(float x, float z) => map.Has(map.CellAt(Mathx.WrapX(x, map.WidthMeters), Mathx.Wrap(z, map.HeightMeters)), CellFlags.Water);
        return new World
        {
            Spec = spec, Map = map, Land = SurfaceWeather.LandOf(map, _rules),
            Sea = (x, z) => Water(x, z) && Water(x + 60f, z) && Water(x - 60f, z) && Water(x, z + 60f) && Water(x, z - 60f),
        };
    }

    WeatherSim Sim(World w, WeatherKind start)
    {
        var sim = new WeatherSim(_data, SurfaceWeather.ArchetypeFor(w.Spec), (ulong)_rng.NextInt64(), start, baseC: (float)w.Map.Climate.BaseC)
        {
            Land = w.Land, OpenWater = w.Sea, WorldSize = new Vector2((float)w.Map.WidthMeters, (float)w.Map.HeightMeters),
            GroundHeight = (x, z) => MathF.Max(0f, w.Map.Sample(w.Map.Elevation, Mathx.WrapX(x, w.Map.WidthMeters), Mathx.Wrap(z, w.Map.HeightMeters))),
        };
        return sim;
    }

    Vector3 Anywhere(World w) => new((float)(_rng.NextDouble() * w.Map.WidthMeters), 0f, (float)(_rng.NextDouble() * w.Map.HeightMeters));

    void Run()
    {
        _data = WeatherData.Parse(System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://") + "../weather/data/weather.json"));
        _rules = _data.Regions;
        const int Worlds = 10;
        var tornadic = KindsWhere(_data, s => s.Share(WeatherKind.Tornado) > 0f);
        GD.Print($"  (tornadoes blow on: {string.Join(", ", tornadic.Select(t => t.Id))})");
        int tornadoes = 0, onMountain = 0, badSpawn = 0, nearPlayer = 0, spouts = 0, spoutsOffWater = 0, devils = 0, badDevils = 0;
        int ropedOut = 0, wanderedOn = 0, worlds = 0, mountainWorlds = 0, mountainPoints = 0, mountainOpen = 0;
        float closest = float.MaxValue;
        var survey = new List<string>();
        for (int n = 0; n < Worlds; n++)
        {
            World w = Roll(tornadic);
            worlds++;
            bool mountains = false;
            Vector3 peak = Vector3.Zero;
            for (int k = 0; k < 3000; k++)
            {
                Vector3 p = Anywhere(w);
                Ground m = w.Land(p.X, p.Z);
                if (m.Height <= _rules.MountainHeight && m.Mountain < 0.5f) continue;
                mountains = true;
                peak = p;
                mountainPoints++;
                if (Regions.TornadoGround(_rules, w.Land, p) > 0f) mountainOpen++;
            }
            if (mountains) mountainWorlds++;
            int before = tornadoes;
            // Storms over eight stretches of its land, a quarter of an hour each (since the landforms bar rugged
            // country, four left some runs of ten worlds with ten tornadoes or fewer).
            for (int stretch = 0; stretch < 8; stretch++)
            {
                WeatherSim sim = Sim(w, WeatherKind.Tornado);
                sim.FrontsOff = true;
                Vector3 observer = mountains && stretch < 2 ? peak : Anywhere(w); // storms over the mountains themselves too
                var seen = new HashSet<int>();
                for (int i = 0; i < 900 * 2; i++)
                {
                    if (i % 240 == 0) sim.Snap(i % 480 == 0 ? WeatherKind.Tornado : WeatherKind.Thunderstorm);
                    sim.Step(0.5f, observer);
                    foreach (Tornado t in sim.Tornadoes)
                    {
                        Ground g = w.Land(t.Position.X, t.Position.Z);
                        bool fresh = seen.Add(t.Id);
                        if (t.Kind == TornadoKind.Waterspout)
                        {
                            if (fresh) { spouts++; if (!w.Sea(t.Position.X, t.Position.Z)) spoutsOffWater++; }
                            continue;
                        }
                        if (t.Kind != TornadoKind.Tornado) continue;
                        if (fresh)
                        {
                            tornadoes++;
                            float d = new Vector2(t.Position.X - observer.X, t.Position.Z - observer.Z).Length();
                            closest = MathF.Min(closest, d);
                            if (d < _rules.Tornado.MinDistance) nearPlayer++;
                            if (Regions.TornadoGround(_rules, w.Land, t.Position) <= 0f) badSpawn++;
                        }
                        // Standing at full strength on a mountain or a steep slope: never. It ropes out as it wanders on.
                        if (t.Touchdown && !t.Dissipating && Regions.Barred(_rules, g)) onMountain++;
                        if (t.Touchdown && t.Dissipating && t.Age < t.Lifetime - 1f && (Regions.Barred(_rules, g) || g.Forest >= _rules.Tornado.DenseForest)) ropedOut++;
                    }
                }
                foreach (Tornado t in sim.Tornadoes) if (t.Kind == TornadoKind.Tornado && Regions.High(_rules, w.Land(t.Position.X, t.Position.Z)) > 0.3f) wanderedOn++;
            }
            // Clear hot days for dust devils.
            {
                WeatherSim sim = Sim(w, WeatherKind.Clear);
                Vector3 observer = Anywhere(w);
                var seen = new HashSet<int>();
                for (int i = 0; i < 600 * 2; i++)
                {
                    if (i % 200 == 0) { sim.Snap(WeatherKind.Clear); observer = Anywhere(w); }
                    sim.Step(0.5f, observer);
                    foreach (Tornado t in sim.Tornadoes)
                    {
                        if (t.Kind != TornadoKind.DustDevil || !seen.Add(t.Id)) continue;
                        devils++;
                        Ground g = w.Land(t.Position.X, t.Position.Z);
                        if (Regions.DustGround(_rules, g) < 0.6f || sim.CellCover(t.Position) > 0.02f || sim.Current.CloudCover > _rules.Dust.DevilCloud
                            || new Vector2(t.Position.X - observer.X, t.Position.Z - observer.Z).Length() < 100f) badDevils++;
                    }
                }
            }
            float top = w.Map.Elevation.Max(), steep = w.Map.Slope.Count(s => s > _rules.SteepSlope) / (float)w.Map.Count;
            survey.Add($"{w.Spec.Archetype} {w.Spec.Seed:X}: {tornadoes - before} tornadoes; highest {top:F0} m{(mountains ? ", has mountains" : "")}, {steep:P0} steep");
        }
        foreach (string s in survey) GD.Print("      " + s);
        Check(tornadoes > 10, $"tornadoes form on these worlds ({tornadoes} over {worlds} worlds, {mountainWorlds} with high mountains)");
        Check(badSpawn == 0, $"every one forms over broad open flat or rolling warm humid land ({badSpawn} did not)");
        Check(mountainOpen == 0, $"no point of high mountains is ground a tornado may form over ({mountainPoints} such points sampled on {mountainWorlds} worlds, {mountainOpen} allowed)");
        Check(onMountain == 0, $"none ever stands at strength over high mountains or steep ground ({onMountain} tornado-ticks did)");
        Check(nearPlayer == 0, $"none forms on top of the player (closest {closest:F0} m, the rule {_rules.Tornado.MinDistance:F0} m)");
        Check(spoutsOffWater == 0, $"waterspouts form only over open water ({spouts} formed, {spoutsOffWater} off it)");
        Check(badDevils == 0, $"dust devils form only over dry loose ground in clear air, never on top of the player ({devils} formed, {badDevils} wrong)");
        GD.Print($"      {ropedOut} tornado-ticks roping out on high or wooded ground, {wanderedOn} left standing near mountains at the end");

        Blizzards();
        Fog();
        FrontsCross();
        CloudGrain();
    }

    /// <summary>A blizzard falls as snow on cold or high ground; on warm low ground the same weather is rain and wind.</summary>
    void Blizzards()
    {
        int coldSnow = 0, cold = 0, warmRain = 0, warm = 0, warmSnow = 0;
        // A blizzard staged on the kinds whose weather has them (cold ground), and on those whose ground runs warm (above freezing).
        var snowy = KindsWhere(_data, s => s.Share(WeatherKind.Blizzard) > 0f);
        // The kinds whose base is above freezing wherever their orbit puts them (their temperature words, ClimateWords).
        var warmKinds = Slice.Game.WorldChoice.LayerTypes.Where(t => Archetypes.Get(t.Archetype, t.Variant).Temps.All(word => ClimateWords.BandOf(word).Low >= 0)).ToList();
        for (int n = 0; n < 4; n++)
        {
            World w = Roll(n % 2 == 0 ? snowy : warmKinds);
            WeatherSim sim = Sim(w, WeatherKind.Blizzard);
            sim.Snap(WeatherKind.Blizzard);
            sim.Step(0.1f, Anywhere(w));
            for (int i = 0; i < 300; i++)
            {
                Vector3 p = Anywhere(w);
                Ground g = w.Land(p.X, p.Z);
                if (g.Water) continue;
                Conditions c = sim.LocalAt(p);
                float coldness = Regions.ColdGround(_rules, g);
                if (coldness > 0.9f) { cold++; if (c.Snow > 0.3f) coldSnow++; }
                // Warm as the sim reckons it: over 10 °C and over the world's own base (its field's), so a hot world's
                // cold side (2 °C under its rain), where sleet is fair, isn't counted.
                else if (coldness < 0.05f && g.Temperature > MathF.Max(10f, sim.BaseC) && g.Height < 200f)
                {
                    warm++;
                    if (c.Rain > 0.2f && c.Snow < 0.05f) warmRain++;
                    if (c.Snow > 0.3f) warmSnow++;
                }
            }
        }
        Check(cold == 0 || coldSnow > cold * 0.9f, $"a blizzard blows snow on cold or high ground ({coldSnow} of {cold} such points)");
        Check(warm > 10 && warmSnow == 0 && warmRain > warm * 0.9f, $"and is rain and wind on warm low ground ({warmRain} of {warm} rain, {warmSnow} snow)");
    }

    /// <summary>Fog pools in damp low ground and valleys; high dry ground under the same weather stays clear of it.</summary>
    void Fog()
    {
        int damp = 0, dampFog = 0, dry = 0, dryFog = 0;
        // Fog staged on the kinds whose weather has it (damp ground), and on those whose weather has dust storms (dry ground).
        var foggy = KindsWhere(_data, s => s.Share(WeatherKind.Fog) > 0f);
        var dusty = KindsWhere(_data, s => s.Share(WeatherKind.DustStorm) > 0f);
        for (int n = 0; n < 4; n++)
        {
            World w = Roll(n % 2 == 0 ? foggy : dusty);
            WeatherSim sim = Sim(w, WeatherKind.Fog);
            sim.Snap(WeatherKind.Fog);
            sim.Step(0.1f, Anywhere(w));
            for (int i = 0; i < 400; i++)
            {
                Vector3 p = Anywhere(w);
                Ground g = w.Land(p.X, p.Z);
                if (g.Water) continue;
                Conditions c = sim.LocalAt(p);
                if (g.Humidity > 0.7f && g.Height < 40f) { damp++; if (c.GroundFog > 0.5f) dampFog++; }
                if (g.Humidity < 0.3f) { dry++; if (c.GroundFog > 0.5f) dryFog++; }
            }
        }
        Check(damp == 0 || dampFog > damp * 0.8f, $"fog pools in damp low ground ({dampFog} of {damp} such points)");
        Check(dry > 10 && dryFog < dry * 0.1f, $"and not on dry ground ({dryFog} of {dry} such points)");
    }

    /// <summary>
    /// A storm front forms on its own and is followed while it is in the sky, twenty minutes at most: it advances across the map
    /// over ground of different kinds, and at a point ahead of it the weather turns from the fair one to
    /// the storm's as its edge comes over.
    /// </summary>
    void FrontsCross()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            World w = Roll(new() { (Slice.Game.WorldChoice.Tested.Kind, Slice.Game.WorldChoice.TestedType.Archetype, Slice.Game.WorldChoice.TestedType.Variant) }); // the run's kind: its storm profile is staged
            var sim = new WeatherSim(_data, "storm", (ulong)_rng.NextInt64(), WeatherKind.Clear)
            {
                Land = w.Land, OpenWater = w.Sea, WorldSize = new Vector2((float)w.Map.WidthMeters, (float)w.Map.HeightMeters),
            };
            Vector3 observer = Anywhere(w);
            for (int i = 0; i < 3 * 3600 && (sim.Front == null || sim.Front.Kind != FrontKind.Storm || sim.Front.Ahead(observer) < 3000f); i++) sim.Step(1f, observer);
            Front f = sim.Front;
            if (f == null || f.Ahead(observer) < 3000f || sim.FrontWeather == null) continue;
            WeatherKind before = sim.FrontWeather.FromKind, behind = sim.FrontWeather.Kind;
            float boltsAhead = sim.LocalAt(observer).LightningPerMinute, boltsUnder = 0f;
            // A storm already here: nothing to tell apart (the front's own weather before it, or the weather of the hour
            // still running where its edge hasn't come yet).
            if (_data.State(before).Lightning > 0.2f || boltsAhead >= 0.3f) continue;
            // That one front, followed while it stays in the sky (each run of a front weather has its own): its own advance summed
            // tick by tick, not counting a tick where the copy nearest the point changes over.
            float along = f.Along(observer), lastAhead = f.Ahead(observer), moved = 0f;
            var crossed = new HashSet<string>();
            int ticks = 0;
            bool passed = false;
            for (; ticks < 1200 && sim.Front == f; ticks++)
            {
                sim.Step(1f, observer);
                if (sim.Front != f) break;
                float ahead = f.Ahead(observer);
                if (MathF.Abs(lastAhead - ahead) < 1000f) moved += lastAhead - ahead;
                lastAhead = ahead;
                if (ticks % 30 != 0) continue;
                Vector3 edge = f.EdgeAt(along, observer);
                crossed.Add(Kind(w.Land(edge.X, edge.Z)));
                // Well past the point while its weather is still on (fading once its weather has gone, a front brings none).
                if (ahead >= -1500f || sim.FrontWeather is not { } on || sim.Time >= on.End) continue;
                passed = true;
                boltsUnder = MathF.Max(boltsUnder, sim.LocalAt(observer).LightningPerMinute);
            }
            // Its edge not well past the point while its weather was on: its weather was over before it came (a storm that passes
            // by never comes), so another world.
            if (!passed) continue;
            // A front whose edge ran over open sea the whole way (an island world) can't show one region giving way to the next: another world.
            if (crossed.Count < 2 && attempt < 11) continue;
            Check(moved > 5000f && crossed.Count >= 2,
                $"a front advances {moved / 1000f:F1} km across the map in its {ticks / 60f:F0} minutes in the sky (20 at most), over {crossed.Count} kinds of ground ({string.Join(", ", crossed)})");
            Check(boltsAhead < 0.3f && boltsUnder > 1f,
                $"the weather at a point turns as its edge comes over: {before} ahead of it ({boltsAhead:F1} strikes a minute), {behind} under it ({boltsUnder:F1} a minute)");
            return;
        }
        Check(false, "a storm front formed on its own on a storm world within three hours and came over the point (12 worlds tried, the weather before it fair)");
    }

    /// <summary>
    /// The clouds as they form, at thin cover and thicker: rounded heaps, never prisms. The coverage is a field
    /// over the ground, and a cloud cut from it with a top that stood a fifth of the slab tall right at its edge
    /// was a block with sheer walls (square-sided from the side), every wrinkle of the field drawn straight up
    /// into a column (streaks under every cloud). So: 25 m in from its edge, a cloud stands no more than a tenth
    /// of the slab tall, while the prism it was stood a fifth. And the noise has nothing in it at the scale of its
    /// texels (the warp's default octaves scratched it there): its second differences stay small against its first.
    /// </summary>
    void CloudGrain()
    {
        const int size = 512;
        FastNoiseLite now = PlanetSurface.Skies.SkyRig.CloudNoiseSource();
        Image image = now.GetSeamlessImage(size, size, false, false, 0.1f, true);
        var was = (FastNoiseLite)now.Duplicate();
        was.DomainWarpFractalType = FastNoiseLite.DomainWarpFractalTypeEnum.Progressive; // the warp's default: five octaves, each six times the last
        float rough = Roughness(image), scratched = Roughness(was.GetSeamlessImage(size, size, false, false, 0.1f, true));
        Check(rough < 0.6f && scratched >= 0.6f,
            $"the clouds' noise has no grain at its texels: second differences {rough:F2} of its first (the warp's default octaves scratched it to {scratched:F2})");

        var clouds = PlanetSurface.Skies.CloudCoverage.Of(image);
        var scale = new Vector2(8000f, 8000f);
        const float cloudBase = 1600f, thick = 900f;
        var random = Rolls.Of(nameof(CloudGrain));
        float worst = 0f, prism = 1f, worstCover = 0f;
        int edges = 0;
        foreach (float cover in new[] { 0.15f, 0.3f, 0.5f })
        {
            var heaps = new List<float>();
            var walls = new List<float>();
            for (int i = 0; i < 20000; i++)
            {
                // An edge along a line: clear here, cloud 40 m on, found to a few centimetres.
                float x = random.NextSingle() * scale.X, z = random.NextSingle() * scale.Y;
                if (clouds.Coverage(x, z, cover, Vector2.Zero, scale) > 0f || clouds.Coverage(x + 40f, z, cover, Vector2.Zero, scale) <= 0f) continue;
                float lo = x, hi = x + 40f;
                for (int k = 0; k < 20; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (clouds.Coverage(mid, z, cover, Vector2.Zero, scale) <= 0f) lo = mid; else hi = mid;
                }
                float c = clouds.Coverage(hi + 25f, z, cover, Vector2.Zero, scale);
                float heap = 0f, wall = 0f;
                for (float h = 0.005f; h < 1.5f; h += 0.005f)
                {
                    if (clouds.Density(hi + 25f, cloudBase + h * thick, z, cover, cloudBase, thick, Vector2.Zero, scale) > 0.02f) heap = h;
                    if (Prism(c, h) > 0.02f) wall = h;
                }
                heaps.Add(heap);
                walls.Add(wall);
            }
            if (heaps.Count == 0) continue;
            edges += heaps.Count;
            heaps.Sort();
            walls.Sort();
            float median = heaps[heaps.Count / 2], before = walls[walls.Count / 2];
            if (median >= worst) (worst, worstCover) = (median, cover);
            prism = MathF.Min(prism, before);
        }
        Check(edges > 50 && worst <= 0.1f && prism > 0.1f,
            $"forming clouds are heaps, not prisms: 25 m in from their edges they stand {worst * thick:F0} m at most (median, at cover {worstCover:F2}, {edges} edges), the old flat-topped prism {prism * thick:F0} m");
    }

    /// <summary>The share of a noise image's change that is at its texels: RMS second difference over RMS first difference, both ways.</summary>
    static float Roughness(Image image)
    {
        int w = image.GetWidth(), h = image.GetHeight();
        double one = 0, two = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = image.GetPixel(x, y).R;
                float r = image.GetPixel((x + 1) % w, y).R, l = image.GetPixel((x + w - 1) % w, y).R;
                float d = image.GetPixel(x, (y + 1) % h).R, u = image.GetPixel(x, (y + h - 1) % h).R;
                one += (r - v) * (r - v) + (d - v) * (d - v);
                two += (r - 2f * v + l) * (r - 2f * v + l) + (d - 2f * v + u) * (d - 2f * v + u);
            }
        return (float)Math.Sqrt(two / Math.Max(one, 1e-12));
    }

    /// <summary>The cloud shape before (proto/cloudgrain), kept to show the check above still tells it apart: a flat top a fifth of the slab tall right up to its edge.</summary>
    static float Prism(float coverage, float h)
    {
        if (coverage <= 0f || h <= 0f || h >= 1f) return 0f;
        float top = Math.Clamp(0.2f + coverage * 2.6f, 0.2f, 1f);
        float profile = Smooth(0f, 0.07f, h) * (1f - Smooth(top * 0.55f, top, h));
        return Math.Clamp(coverage * 3.2f * profile * 1.8f, 0f, 1f);
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>A rough name for a stretch of land, to tell regions apart.</summary>
    string Kind(in Ground g) =>
        g.Water ? "water" : Regions.High(_rules, g) > 0.5f ? "mountains" : g.Forest > 0.5f ? "forest" : g.Slope > 0.15f ? "hills" : g.Humidity < 0.35f ? "dry plain" : "plain";
}
