using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Planets.Gen;
using PlanetSurface.Infra;
using PoiCatalog = PlanetSurface.Poi.PoiCatalog;
using PoiSite = PlanetSurface.Poi.PoiSite;
using WorldProfile = PoiGenerator.Gen.WorldProfile;

namespace PlanetSurface.World;

/// <summary>The world round the places: the old world's infrastructure, its power lines and its abandoned vehicles.</summary>
public sealed partial class PlanetWorld
{
    /// <summary>What is left of the old world's roads, railways, bridges and tunnels (none on a world never inhabited).</summary>
    public InfraNetwork Infra => _around as InfraNetwork ?? new InfraNetwork();

    /// <summary>A start world's ruined town, where the start begins: the slice's start-site search starts from its <see cref="StartTown.Edge"/>.</summary>
    public StartTown StartTown => Infra.Town;

    /// <summary>What runs under the world's towns (sewers, drains, galleries), each built with the world; none on a world whose towns have none.</summary>
    public IReadOnlyList<UnderTown> Undergrounds => Infra.Undergrounds;

    /// <summary>This world's decorations library (its abandoned vehicles' looks and meshes), loaded on first need, gone with the world.</summary>
    public InfraDeco Deco { get; } = new();

    readonly object _dressGate = new();
    WorldDress _dress;

    /// <summary>What the world's layers left in its streets, squares, gardens and roads (planned on first need, on whatever thread asks).</summary>
    public WorldDress Dress
    {
        get
        {
            lock (_dressGate) return _dress ??= WorldDress.Plan(this);
        }
    }

    static partial void PlanAround(PlanetSpec spec, PoiCatalog catalog, WorldMap map, PlanetTerrainSource bare, List<PoiSite> pois, WorldProfile profile, LandingSite landing, List<TerrainStamp> stamps,
        PoiGenerator.Gen.WorldRoll roll, List<PoiGenerator.Gen.Strike> blasts, BuildContext context, ref object around)
    {
        // The roads, railways, bridges and tunnels between the places, laid after the places' own stamps.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var laps = new List<string>();
        void Lap(string what) { laps.Add($"{what} {clock.Elapsed.TotalSeconds:F1}"); clock.Restart(); }
        var infra = InfraNetwork.Plan(map, bare, pois, profile, Hash.Of(spec.Seed, 0x1AF7));
        // Every street grid laid has what runs under it, from the grid, the world's old tech and how long ago and how hard it fell:
        // reserved now, so nothing built along the streets stands where its ways come up (none on a world never inhabited).
        PoiGenerator.Gen.RuinAge age = roll == null ? PoiGenerator.Gen.RuinAge.Default : PoiGenerator.Gen.RuinAge.Of(roll);
        for (int i = 0; i < infra.Grids.Count; i++)
            infra.Grids[i].Under = UnderTown.Reserve(infra.Grids[i], profile, age, PoiGenerator.Gen.Hash.Combine(Hash.Of(spec.Seed, 0x5E3E), (ulong)i));
        Lap("roads");
        // A start world begins at the edge of a ruined town by the landing site.
        var ruins = new List<FlavourRuin>();
        if (context.Set.StartTown)
            infra.Town = StartTown.Plan(context, infra, catalog?.Library, map, bare, pois, profile, age, landing, Hash.Of(spec.Seed, 0x57A2), ruins);
        // A city on a world whose layers built one: its streets are the network's, its buildings places of their own.
        Lap("town");
        infra.City = CityPlan.Plan(infra, catalog?.Library, map, bare, pois, profile, landing, Hash.Of(spec.Seed, 0xC171));
        if (infra.City != null)
        {
            pois.AddRange(infra.City.Sites);
            foreach (PoiSite p in infra.City.Sites) p.Load = context.Load;
            stamps.AddRange(infra.City.Stamps);
            foreach (PoiSite p in infra.City.Sites) stamps.AddRange(p.Stamps);   // the pad, then a house's front garden
            Godot.GD.Print($"city: {infra.City.Streets.Count} streets, {infra.City.Lots.Count} lots, {infra.City.Sites.Count} buildings, fall {infra.City.Fall:F2}, {infra.City.BridgeAnchors.Count} bridge anchors, {infra.City.PlanMs:F0} ms {infra.City.Why}");
        }
        // A war's strikes, on what was worth striking: planned once the places, the city and the roads are
        // known, each ground burst's crater beside its target (laid after the places' own, before the ruins'
        // pads and the roads, which keep off it), the bridges they hit dropped. The world's blasts are one list.
        Lap("city");
        List<PoiGenerator.Gen.Strike> strikes = StrikeSites.Plan(catalog?.Library.Strikes, roll, infra, map, bare, pois, profile, landing, ruins,
            context.Set.StartTown, Hash.Of(spec.Seed, 0x57B1), stamps);
        blasts.AddRange(strikes);
        infra.Blasts.AddRange(blasts);
        stamps.AddRange(infra.Craters.Where(c => !stamps.Contains(c)));
        // The houses' yards where no house stands beside them, now that the strikes have taken theirs.
        if (infra.City != null) stamps.AddRange(infra.City.Yards(map.WidthMeters, map.HeightMeters));
        if (strikes.Count > 0) Godot.GD.Print($"strikes: {strikes.Count} ({strikes.Count(s => s.Bowl)} craters, {strikes.Count(s => s.Air && !s.Naval)} airbursts, {strikes.Count(s => s.Naval)} on the water, {strikes.Count(s => s.Miss)} missed, {strikes.Count(s => s.Wild)} over open country, {strikes.Count(s => s.Within)} in the towns they hit, {strikes.Count(s => s.Field)} shell holes) on {infra.Targets.Count} targets in {infra.StrikeMs:F0} ms");
        // Flavour ruins by the roads and in the country, their pads laid before the roads.
        Lap("strikes");
        infra.Ruins = FlavourRuins.Plan(context, infra, catalog?.Library, map, bare, pois, profile, Hash.Of(spec.Seed, 0xF1A7), ruins);
        foreach (FlavourRuin ruin in infra.Ruins) stamps.Add(ruin.Stamp);
        stamps.AddRange(infra.Stamps());
        foreach (FlavourRuin ruin in infra.Ruins) if (ruin.Drive != null) stamps.Add(ruin.Drive);
        Lap("ruins");
        // What runs under each town, planned on the ground its streets, houses and ruins left: side by side on the cores, added in
        // grid order, so a seed makes the same world on every run; its ways in on pads of their own, after the roads so they win there.
        var unders = infra.Grids.Select(g => g.Under).Where(u => u != null).ToList();
        if (unders.Count > 0 || infra.Town != null)
        {
            var ground = new PlanetTerrainSource(map, stamps, bare: true);
            infra.Town?.FindEdge(ground);
            var pads = pois.Select(p => p.Stamp).Concat(infra.Ruins.Select(r => r.Stamp)).ToList();
            var wall = System.Diagnostics.Stopwatch.StartNew();
            System.Threading.Tasks.Parallel.For(0, unders.Count, i => unders[i].Plan(ground, pads));
            foreach (UnderTown under in unders)
            {
                stamps.AddRange(under.Stamps);
                infra.Undergrounds.Add(under);
            }
            if (unders.Count > 0)
                Godot.GD.Print($"under: {unders.Count} towns in {wall.Elapsed.TotalMilliseconds:F0} ms on {System.Environment.ProcessorCount} cores, {unders.Sum(u => u.PlanMs):F0} ms of work (each {string.Join(", ", unders.Select(u => $"{u.PlanMs:F0}"))} ms)");
        }
        Lap("under");
        // The ground each place's people made round it, painted by the terrain shader: its pads are marked so the mesh leaves them to it.
        infra.Grounds = MadeGrounds.Plan(infra, pois, stamps, profile, map.WidthMeters, map.HeightMeters);
        Lap("grounds");
        LastAroundTimes = string.Join(", ", laps);
        around = infra;
    }

    static partial void FinishAround(PlanetSpec spec, PlanetTerrainSource source, List<PoiSite> pois, object around)
    {
        if (around is not InfraNetwork infra) return;
        source.Grounds = infra.Grounds;
        // Power lines and wrecked traffic stand on the finished ground, beside the roads.
        infra.Power = PowerLines.Plan(infra, source, Hash.Of(spec.Seed, 0x90E7));
        infra.Wrecks = Wrecks.Plan(infra, source, pois, Hash.Of(spec.Seed, 0x3EC5));
    }
}
