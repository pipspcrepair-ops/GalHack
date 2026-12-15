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
            Cap = map.Spec.CapMeters;
        }
        public double Width { get; }
        public double Depth { get; }
        public double Cap { get; }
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

    /// <summary>
    /// Setting a world's plan down, a batch at a time as the plan asks (<see cref="RegionPlan.Make"/>): each place it wants is built
    /// side by side, turned to face what it served, given its people, and seated in order near where the plan put it; the rolls and
    /// counts run on from batch to batch. A satellite is seated in its ring round where its seat stood (L40, L42), its planned spot moved
    /// as its seat moved; missing it there, it is tried round the ring, and one that can't stand in its ring is thrown away. A place
    /// with no seat keeps to the zone it was planned in, or like it to the wild. Its parts timed in the world's build times.
    /// </summary>
    sealed class Settler
    {
        readonly PoiLibrary _lib;
        readonly WorldRoll _roll;
        readonly WorldMap _map;
        readonly PlanetTerrainSource _bare;
        readonly LandingSite _landing;
        readonly WorldProfile _profile;
        readonly List<PoiSite> _sites;
        readonly Planets.Gen.BuildTimes _times;
        readonly bool _peopled;
        /// <summary>The places rolled lived in, against the world's cap (one set down again counts once).</summary>
        readonly HashSet<PlannedPlace> _living = new();
        int _stood, _broke;
        /// <summary>How far each place seated in this batch stood from its planned spot, by its index (a seat settled before stands where its satellites were planned).</summary>
        readonly Dictionary<int, (double X, double Z)> _moved = new();
        /// <summary>How long settling took, all batches, ms.</summary>
        public double Ms;

        public Settler(PoiLibrary lib, WorldRoll roll, WorldMap map, PlanetTerrainSource bare, LandingSite landing, WorldProfile profile, List<PoiSite> sites, Planets.Gen.BuildTimes times)
        {
            (_lib, _roll, _map, _bare, _landing, _profile, _sites, _times) = (lib, roll, map, bare, landing, profile, sites, times);
            // Where people survive, a home standing whole is usually lived in.
            _peopled = OccupancyLayer.Peopled(roll, profile);
        }

        /// <summary>A batch of the plan's places set down; those that stood.</summary>
        public IEnumerable<PlannedPlace> Settle(RegionPlan plan, IReadOnlyList<PlannedPlace> batch)
        {
            var whole = System.Diagnostics.Stopwatch.StartNew();
            _moved.Clear();
            var jobs = new List<(PlannedPlace Place, FamilyDef Family, PoiState State, int Variant, ulong Spawn, OccupancyRoll Occ)>();
            int cap = _profile.LivingCap;
            foreach (PlannedPlace p in batch)
            {
                // Its own draws (planned again, it is set down as it was), so no place's shifts another's.
                var rng = new Rng(Hash.Of(p.Seed, 0x5E7D0L));
                FamilyDef f = _lib.Family(p.Family);
                // The world's odds for its places, where the family can be in that state at all.
                float[] w = _profile.StateWeights(f);
                if (_roll.States is { } s)
                    for (int i = 0; i < w.Length; i++) w[i] = w[i] > 0f ? s[i] : 0f;
                if (w.All(v => v <= 0f)) w = _profile.StateWeights(f);
                if (w.All(v => v <= 0f)) continue;
                var state = (PoiState)Math.Max(0, rng.PickWeighted(w.ToList()));
                // A shanty town is where the survivors live: lived in wherever people survive, the few as much as the many.
                bool shanty = p.Role == "shanty" && _peopled && f.StateWeights[(int)PoiState.Active] > 0f;
                if (shanty) state = PoiState.Active;
                if (!shanty && WorldProfile.Living(f, state) && !WorldProfile.Unbuilt(f))
                {
                    if (_living.Count >= cap && !_living.Contains(p))
                    {
                        for (int i = 0; i < w.Length; i++) if (WorldProfile.Living(f, (PoiState)i)) w[i] = 0f;
                        if (w.All(v => v <= 0f)) continue;
                        state = (PoiState)Math.Max(0, rng.PickWeighted(w.ToList()));
                    }
                    else _living.Add(p);
                }
                int variant = _profile.Variant(f, state, rng, p.Port);
                ulong spawn = rng.Next();
                OccupancyRoll occ = OccupancyLayer.Applies(f, state) ? OccupancyLayer.Roll(_roll.Occupancy, f, spawn, null, _peopled && OccupancyLayer.Livable(f, state)) with { Tags = _roll.Tags } : null;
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
                    : Toward(Mathx.WrapDelta(served.X - j.Place.X, _map.WidthMeters), Mathx.WrapDelta(served.Z - j.Place.Z, _map.HeightMeters));
                // Built in its age: the old world's places at the pre-collapse level, the living's (and what survivors
                // built) at the post-collapse one; a wreck or an alien place keeps its makers' own.
                TechLevel? age = WorldProfile.Unbuilt(j.Family) ? null : _profile.LevelFor(j.Family, j.State);
                Rarity rarity = Deeper(j.Family.Rarity, _roll.Depth, j.Spawn);
                var hints = new LayoutHints(front, age, Ruin: _profile.Ruin);
                // Every spawn its own layout, from its own seed: the family's variants are what it draws from, never one building.
                string why;
                Layout layout = PoiFactory.SpawnLayout(_lib, j.Family, j.Variant, rarity, j.Spawn, hints, out why);
                // A place that won't lay out is left off the map with a warning, never a crash.
                if (layout == null) { Godot.GD.PushWarning($"place skipped: {why}"); return; }
                layout.Name = j.Family.Variants[j.Variant].Name;
                made[i] = layout;
                carvings[i] = new Carving(layout);
            });
            double layoutMs = clock.Elapsed.TotalMilliseconds;
            LastLayoutMs += layoutMs;
            LastPlanned += jobs.Count;
            LastSkipped += made.Where((m, i) => m == null && jobs[i].Family.Types.Count == 0).Count();
            var seatClock = System.Diagnostics.Stopwatch.StartNew();
            double typedMs = 0, width = _map.WidthMeters, height = _map.HeightMeters;
            var stood = new List<PlannedPlace>();
            for (int i = 0; i < jobs.Count; i++)
            {
                var j = jobs[i];
                if (j.Place.Breaks && _broke + 1 > RegionPlan.BreaksAllowed(_stood + _broke + 1, _roll.Break)) continue;
                PlannedPlace seat = j.Place.Serves >= 0 ? plan.Places[j.Place.Serves] : null;
                // A satellite whose seat never stood has nothing to serve: it is left off.
                if (seat is { Seated: null }) { LastUnseated++; continue; }
                // Its planned spot, moved as its seat moved.
                var (mx, mz) = seat != null ? _moved.GetValueOrDefault(seat.Index) : (0.0, 0.0);
                double x = Mathx.WrapX(j.Place.X + mx, width), z = Mathx.Wrap(j.Place.Z + mz, height);
                double atX, atZ;
                if (j.Family.Types.Count > 0)
                {
                    long typedFrom = System.Diagnostics.Stopwatch.GetTimestamp();
                    // One of its kind a world's set wanted, standing within what its seat could feel, is this place (the plan's port the
                    // airfield wanted there), a hub as it would have been: else it is sited by its own rule.
                    TypedPlace typed = _sites.FirstOrDefault(s => s.Want != null && s.Whole?.Anchor == s && s.Family == j.Family && !plan.Places.Any(o => o.Seated == s)
                                                                  && plan.Dist(s.Center.X, s.Center.Z, x, z) < Felt(s.Whole.Stamp, j.Place.Reach))?.Whole;
                    bool wanted = typed != null;
                    typed ??= SeatTypeNear(_lib, j.Family, j.Variant, j.State, j.Spawn, _profile, _bare, _map, x, z, _landing, _sites);
                    typedMs += System.Diagnostics.Stopwatch.GetElapsedTime(typedFrom).TotalMilliseconds;
                    if (typed == null) { LastUnseated++; continue; }
                    if (!wanted) foreach (PoiSite part in typed.Parts) { part.Planned = j.Place; part.Plan = plan; _sites.Add(part); }
                    typed.Anchor.Primary = j.Place.Primary;
                    j.Place.Seated = typed.Anchor;
                    (atX, atZ) = (typed.X, typed.Z);
                    // Its reach, as its sketch stood (the plan had the biggest its family draws): its satellites ring that.
                    j.Place.Reach = Math.Max(typed.Sketch.Footprint.W, typed.Sketch.Footprint.D) / 2.0;
                }
                else
                {
                    if (made[i] == null) continue;
                    // A satellite stands in its ring round its seat (L40); any other place in the zone it was planned in, or out of all of them;
                    // each clear of the reach of every place that stood (a town's streets, a hamlet's).
                    Region zone = plan.ZoneAt(j.Place.X, j.Place.Z);
                    var (lo, hi) = seat != null ? RegionPlan.Ring(seat.Reach, j.Place.Reach) : (0.0, 0.0);
                    var by = plan.Places.Where(o => o.Seated != null).ToList();
                    bool Keeps(PoiSite s) => s != null && (seat != null
                        ? plan.Dist(seat.X, seat.Z, s.Center.X, s.Center.Z) is var d && d >= lo && d <= hi
                        : plan.ZoneAt(s.Center.X, s.Center.Z) == zone)
                        && by.All(o => plan.Dist(o.X, o.Z, s.Center.X, s.Center.Z) >= o.Reach + j.Place.Reach);
                    PoiSite site = Seat(made[i], carvings[i], j.State, j.Family, _bare, _map, x, z, _landing, _sites);
                    // Missing its spot, it is tried round its ring (each way round from where it was planned, at that distance and the
                    // ring's middle), else round its spot.
                    double dx = seat != null ? Mathx.WrapDelta(x - seat.X, width) : 0, dz = seat != null ? Mathx.WrapDelta(z - seat.Z, height) : 0;
                    double round = Math.Clamp(Math.Sqrt(dx * dx + dz * dz), lo, hi), from = Math.Atan2(dz, dx);
                    int retries = seat != null ? 24 : j.Place.Primary ? 64 : 12;
                    for (int k = 1; !Keeps(site) && k <= retries; k++)
                    {
                        (double ox, double oz, double a, double r) = seat != null
                            ? (seat.X, seat.Z, from + (k + 1) / 2 * (k % 2 == 0 ? 1 : -1) * Math.PI / 12, k % 4 < 2 ? round : (lo + hi) / 2)
                            : (x, z, k * 2.399963, (j.Place.Primary ? 90 : 60) * k);
                        site = Seat(made[i], carvings[i], j.State, j.Family, _bare, _map, Mathx.WrapX(ox + Math.Cos(a) * r, width), Mathx.Wrap(oz + Math.Sin(a) * r, height), _landing, _sites);
                    }
                    if (!Keeps(site)) { LastUnseated++; continue; }
                    site.Primary = j.Place.Primary;
                    Layout layout = made[i];
                    site.Occupancy = j.Occ;
                    site.Make = () => PoiFactory.Spawn(_lib, layout, j.State, j.Spawn, _profile, j.Occ);
                    site.Planned = j.Place;
                    site.Plan = plan;
                    j.Place.Seated = site;
                    _sites.Add(site);
                    (atX, atZ) = site.Center;
                }
                _moved[j.Place.Index] = (Mathx.WrapDelta(atX - j.Place.X, width), Mathx.WrapDelta(atZ - j.Place.Z, height));
                (j.Place.X, j.Place.Z) = (atX, atZ);
                stood.Add(j.Place);
                if (j.Place.Breaks) _broke++; else _stood++;
            }
            double seatMs = seatClock.Elapsed.TotalMilliseconds;
            LastSeatMs += seatMs;
            _times.Add("places: layouts", layoutMs);
            _times.Add("places: seats typed", typedMs);
            _times.Add("places: seats whole", seatMs - typedMs);
            Ms += whole.Elapsed.TotalMilliseconds;
            return stood;
        }
    }
}
