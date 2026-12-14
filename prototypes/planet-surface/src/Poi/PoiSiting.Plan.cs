using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Terrain;
using Planets.Gen;
using PoiGenerator.Gen;

namespace PlanetSurface.Poi;

/// <summary>
/// Setting a world down from its plan: what the world rolled (<see cref="WorldRoll"/>) decides what each
/// region was for (<see cref="RegionPlan"/>), and each place the plan wants is built, turned to face what
/// it served, given its people, and fitted to the ground near where the plan put it.
/// </summary>
public static partial class PoiSiting
{
    /// <summary>The planet's land as the region planner sees it.</summary>
    sealed class PlanetLand : ILand
    {
        readonly PlanetTerrainSource _bare;
        readonly PlanetMap _map;
        public PlanetLand(WorldMap map, PlanetTerrainSource bare, PlanetMap placement)
        {
            _bare = bare;
            _map = placement;
            Width = map.WidthMeters;
            Depth = map.HeightMeters;
        }
        public double Width { get; }
        public double Depth { get; }
        public float Height(double x, double z) => _bare.Sampler.Sample(x, z, 2).Height;
        public (float Height, bool Wet) Ground(double x, double z)
        {
            GroundSample g = _bare.Sampler.Sample(x, z, 2);
            return (g.Height, _bare.Wet(g, 2.5f));
        }
        public bool Wet(double x, double z)
        {
            return _bare.Wet(_bare.Sampler.Sample(x, z, 2), 2.5f);
        }
        public bool Rich(double x, double z)
        {
            int cx = Math.Clamp((int)(x / _map.CellSize), 0, _map.Width - 1), cz = Math.Clamp((int)(z / _map.CellSize), 0, _map.Height - 1);
            return _map.Deposit[_map.Index(cx, cz)];
        }
    }

    /// <summary>How long the last world's places took to lay out and spawn, side by side (tests read it).</summary>
    public static double LastLayoutMs;

    /// <summary>The last world's planned places that never stood: no layout (skipped with a warning), or no ground found to seat them (tests read it).</summary>
    public static int LastSkipped, LastUnseated, LastPlanned;

    /// <summary>The last world's place timings, ms: its region plan, setting it down, and the seating part of that (tests print them).</summary>
    public static double LastPlanMs, LastSetDownMs, LastSeatMs;

    static Dir Toward(double dx, double dz) => Math.Abs(dx) >= Math.Abs(dz) ? (dx > 0 ? Dir.East : Dir.West) : (dz > 0 ? Dir.South : Dir.North);

    /// <summary>The sites a plan asks for, built side by side and seated in order, its parts timed in <paramref name="times"/>. Empty if the plan found no land.</summary>
    static List<PoiSite> SetDown(PoiLibrary lib, RegionPlan plan, WorldRoll roll, WorldMap map, PlanetTerrainSource bare, LandingSite landing, WorldProfile profile, List<PoiSite> sites, Planets.Gen.BuildTimes times)
    {
        var rng = new Rng(Hash.Of(map.Spec.Seed, 0x5E7D0));
        var jobs = new List<(PlannedPlace Place, FamilyDef Family, PoiState State, int Variant, ulong Spawn, OccupancyRoll Occ)>();
        int living = 0, cap = profile.LivingCap;
        // Where people survive, a home standing whole is usually lived in.
        bool peopled = OccupancyLayer.Peopled(roll, profile);
        foreach (PlannedPlace p in plan.Places)
        {
            FamilyDef f = lib.Family(p.Family);
            // The world's odds for its places, where the family can be in that state at all.
            float[] w = profile.StateWeights(f);
            if (roll.States is { } s)
                for (int i = 0; i < w.Length; i++) w[i] = w[i] > 0f ? s[i] : 0f;
            if (w.All(v => v <= 0f)) w = profile.StateWeights(f);
            if (w.All(v => v <= 0f)) continue;
            var state = (PoiState)Math.Max(0, rng.PickWeighted(w.ToList()));
            // A shanty town is where the survivors live: lived in wherever people survive, the few as much as the many.
            bool shanty = p.Role == "shanty" && peopled && f.StateWeights[(int)PoiState.Active] > 0f;
            if (shanty) state = PoiState.Active;
            if (!shanty && WorldProfile.Living(f, state) && !WorldProfile.Unbuilt(f))
            {
                if (living >= cap)
                {
                    for (int i = 0; i < w.Length; i++) if (WorldProfile.Living(f, (PoiState)i)) w[i] = 0f;
                    if (w.All(v => v <= 0f)) continue;
                    state = (PoiState)Math.Max(0, rng.PickWeighted(w.ToList()));
                }
                else living++;
            }
            int variant = profile.Variant(f, state, rng, p.Port);
            ulong spawn = rng.Next();
            OccupancyRoll occ = OccupancyLayer.Applies(f, state) ? OccupancyLayer.Roll(roll.Occupancy, f, spawn, null, peopled && OccupancyLayer.Livable(f, state)) with { Tags = roll.Tags } : null;
            jobs.Add((p, f, state, variant, spawn, occ));
        }
        // The places that break from the theme are seated last, as their roll's share of what stands: a place the plan asked for that
        // finds no ground (or is left off) takes its share of the breaks with it.
        jobs = jobs.OrderBy(j => j.Place.Breaks).ToList();
        // Whole works take a moment each: they're laid out side by side, then seated in order; each is spawned when it is first wanted.
        var made = new Layout[jobs.Count];
        var carvings = new Carving[jobs.Count];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The biggest begun first (whole sites, then by tier), each taken as a thread comes free, so a long works doesn't finish alone at
        // the end; each layout is its own job's, whatever the order.
        var biggestFirst = Enumerable.Range(0, jobs.Count).OrderByDescending(i => jobs[i].Family.Site != null).ThenByDescending(i => jobs[i].Family.Tier).ToArray();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(biggestFirst, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), i =>
        {
            var j = jobs[i];
            // A place type is sited from its sketch alone: no layout at load.
            if (j.Family.Types.Count > 0) return;
            PlannedPlace served = j.Place.Serves >= 0 ? plan.Places[j.Place.Serves] : null;
            Dir front = served == null ? Dir.North
                : Toward(Mathx.WrapDelta(served.X - j.Place.X, map.WidthMeters), Mathx.WrapDelta(served.Z - j.Place.Z, map.HeightMeters));
            // Built in its age: the old world's places at the pre-collapse level, the living's (and what survivors
            // built) at the post-collapse one; a wreck or an alien place keeps its makers' own.
            TechLevel? age = WorldProfile.Unbuilt(j.Family) ? null : profile.LevelFor(j.Family, j.State);
            Rarity rarity = Deeper(j.Family.Rarity, roll.Depth, j.Spawn);
            var hints = new LayoutHints(front, age, Ruin: profile.Ruin);
            // Every spawn its own layout, from its own seed: the family's variants are what it draws from, never one building.
            string why;
            Layout layout = PoiFactory.SpawnLayout(lib, j.Family, j.Variant, rarity, j.Spawn, hints, out why);
            // A place that won't lay out is left off the map with a warning, never a crash.
            if (layout == null) { Godot.GD.PushWarning($"place skipped: {why}"); return; }
            layout.Name = j.Family.Variants[j.Variant].Name;
            made[i] = layout;
            carvings[i] = new Carving(layout);
        });
        LastLayoutMs = clock.Elapsed.TotalMilliseconds;
        LastPlanned = jobs.Count;
        LastSkipped = made.Where((m, i) => m == null && jobs[i].Family.Types.Count == 0).Count();
        LastUnseated = 0;
        var seatClock = System.Diagnostics.Stopwatch.StartNew();
        double seatTypedMs = 0;
        int mark = sites.Count, stood = 0, broke = 0;
        for (int i = 0; i < jobs.Count; i++)
        {
            var j = jobs[i];
            if (j.Place.Breaks && broke + 1 > RegionPlan.BreaksAllowed(stood + broke + 1, roll.Break)) continue;
            double x = Mathx.WrapX(j.Place.X, map.WidthMeters), z = Mathx.Wrap(j.Place.Z, map.HeightMeters);
            if (j.Family.Types.Count > 0)
            {
                long typedFrom = System.Diagnostics.Stopwatch.GetTimestamp();
                TypedPlace typed = SeatTypeNear(lib, j.Family, j.Variant, j.State, j.Spawn, profile, bare, map, x, z, landing, sites);
                seatTypedMs += System.Diagnostics.Stopwatch.GetElapsedTime(typedFrom).TotalMilliseconds;
                if (typed == null) { LastUnseated++; continue; }
                foreach (PoiSite part in typed.Parts) { part.Planned = j.Place; part.Plan = plan; sites.Add(part); }
                typed.Anchor.Primary = j.Place.Primary;
                j.Place.Seated = typed.Anchor;
                if (j.Place.Breaks) broke++; else stood++;
                continue;
            }
            if (made[i] == null) continue;
            PoiSite site = Seat(made[i], carvings[i], j.State, j.Family, bare, map, x, z, landing, sites);
            // Missing its spot, it is tried again where the plan would have it: a satellite round its seat at the same distance, so it stays
            // in its ring and its zone (L38, L40), anything else close round its spot.
            int retries = j.Place.Primary ? 64 : j.Place.Role is "hub" or "port" or "need" or "industry" or "plant" ? 12 : 4;
            PlannedPlace seat = j.Place.Serves >= 0 ? plan.Places[j.Place.Serves] : null;
            double ox = seat?.X ?? x, oz = seat?.Z ?? z, dx = Mathx.WrapDelta(x - ox, map.WidthMeters), dz = Mathx.WrapDelta(z - oz, map.HeightMeters);
            double round = Math.Sqrt(dx * dx + dz * dz), from = Math.Atan2(dz, dx);
            for (int k = 0; site == null && k < retries; k++)
            {
                double step = (k / 2 + 1) * (k % 2 == 0 ? 1 : -1);
                (double a, double r) = seat != null ? (from + step * Math.Min(0.5, 120 / Math.Max(round, 1)), round) : (k * 2.399963, (j.Place.Primary ? 90 : 60) * (k + 1.0));
                site = Seat(made[i], carvings[i], j.State, j.Family, bare, map, Mathx.WrapX(ox + Math.Cos(a) * r, map.WidthMeters), Mathx.Wrap(oz + Math.Sin(a) * r, map.HeightMeters), landing, sites);
            }
            if (site == null) { LastUnseated++; continue; }
            site.Primary = j.Place.Primary;
            Layout layout = made[i];
            site.Occupancy = j.Occ;
            site.Make = () => PoiFactory.Spawn(lib, layout, j.State, j.Spawn, profile, j.Occ);
            site.Planned = j.Place;
            site.Plan = plan;
            j.Place.Seated = site;
            sites.Add(site);
            if (j.Place.Breaks) broke++; else stood++;
        }
        LastSeatMs = seatClock.Elapsed.TotalMilliseconds;
        times.Add("places: layouts", LastLayoutMs);
        times.Add("places: seats typed", seatTypedMs);
        times.Add("places: seats whole", LastSeatMs - seatTypedMs);
        return sites.Skip(mark).ToList();
    }
}
