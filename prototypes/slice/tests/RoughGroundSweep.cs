using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using PlanetSurface.Poi;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Worlds of every kind in turn, each only loaded (--worlds=N of them, 22 for a proof of the rule; by default as many as it takes to come to one with a ship, some two minutes): where its ship would land and where PLACE sets blueprints
/// down, beside what main's rule at c2c51c6d9 took (kept here for the comparison): a visiting ship's spot level to 0.9 m on two circles round its middle,
/// PLACE's by its share of the plan's size. Nothing that rule took may be refused now, and no tree is felled where it had a spot clear of them. Counts
/// which of the three kinds of spot each ship takes: clear, one with trees on it, the best of rough ground; and how many stand on a road, on a bridge, or have a spot only
/// because roads are ground to land on now; and how many the limit on what is left under a foot sends elsewhere (the search done again without it). (What a landing asks of the world's plan is held against what stands there in RoughGroundSweep.Ground.cs.)
///
/// With --worlds=N, --type=K is the kind the first of them is of, the rest following in their order, so short runs cover them all between them.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/RoughGroundSweep.tscn [-Extra '--seed=N','--type=K','--worlds=N','--part=land|roads|pieces|yards|maps|place|doors|cost|place,press','--sets=K:N:worlds,...','--stands=file']
/// </summary>
public partial class RoughGroundSweep : FocusScene
{
    protected override double WatchdogMinutes => 150; // (22 worlds, some two minutes each on a quiet machine)

    const int StopsEach = 4, StandsEach = 8;

    readonly List<string> _lost = new(), _none = new(), _refused = new(), _axed = new();
    readonly SortedDictionary<string, int> _homeKinds = new(), _stopKinds = new();
    int _homes, _homesBefore, _homesNow, _stops, _stopsBefore, _stopsNow, _tries, _placedBefore, _placedNow, _fitsNow;
    readonly List<float> _gaps = new();
    /// <summary>What PLACE leaves under a foot of each craft, and whether main's rule had taken a spot from that stand too.</summary>
    readonly SortedDictionary<string, List<(float Gap, bool Before)>> _placedGaps = new();
    readonly List<string> _byRoads = new();
    readonly List<float> _inOther = new();
    readonly List<string> _strayed = new();
    float _furthest;
    /// <summary>Ships the limit on what is left under a foot sent elsewhere, worlds it left with none (and those of them main's rule had a spot in), and spots taken past it.</summary>
    readonly List<string> _sent = new(), _shipless = new(), _hung = new();
    int _shiplessNow;
    /// <summary>Presses main's rule had a spot for, every one of which leaves more under a foot than its size allows.</summary>
    readonly List<string> _tooFar = new();

    /// <summary>Why PLACE refused, by craft.</summary>
    readonly SortedDictionary<string, int> _placeNot = new();
    int _onRoad, _onDeck, _inPlace, _inPlaceNew, _ships, _rolledCraft;

    /// <summary>Craft rolled a world for how many stand on their hull.</summary>
    const int CraftEach = 20;

    readonly List<string> _onBelly = new(), _rolledOnBelly = new();

    protected override IEnumerable<int> Scenario()
    {
        int? worlds = Arg("worlds") is { } n ? int.Parse(n) : null;
        string kind = Arg("type") ?? World.Kind;
        int first = worlds == null ? 0 : WorldChoice.Kinds.ToList().IndexOf(kind), loaded = 0;
        if (first < 0) { Fail($"--type={kind}: no world of that kind to start from (one of {string.Join(", ", WorldChoice.Kinds)})"); yield break; }
        // (--sets=kind:seed:worlds,...: the worlds of several short runs in one.)
        IEnumerable<WorldChoice> visited = Arg("sets") is not { } sets ? World.EveryKind().Skip(first).Take(worlds ?? 22) : sets.Split(',').Select(s => s.Split(':'))
            .SelectMany(s => (World with { Seed = ulong.Parse(s[1]) }).EveryKind().Skip(WorldChoice.Kinds.ToList().IndexOf(s[0])).Take(int.Parse(s[2])));
        foreach (WorldChoice world in visited)
        {
            if (worlds == null && _furthest > 0f && _yardBuilt > 0 && _tries > 0) break; // (a ship has landed, a place it could land in been built and PLACE pressed: every check has something to look at)
            var game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
            AddChild(game);
            var drive = new Driver(game);
            IEnumerator<int> load = drive.UntilPlaying().GetEnumerator();
            string broke = null;
            while (true)
            {
                try { if (!load.MoveNext()) break; }
                catch (Exception e) { broke = e.Message; break; }
                yield return 0;
            }
            if (broke != null) GD.Print($"sweep | {world} | never played: {broke}");
            else
            {
                loaded++;
                if (Arg("part")?.Contains("cost") == true) foreach (int x in Costs(game, world)) yield return x; // (first, before anything has built them)
                if (Part("land")) foreach (int x in Ships(game, world)) yield return x;
                Structure craft = game.Zone.Traffic.Ship?.Vessel.Structure ?? SmallCraft.Roll(game.Zone.Data.Catalogue, CraftRole.Trader, CraftStyle.Freeholder, Rolled.Next(), game.Zone.Physics.Zone.Strength);
                if (craft != null && Part("roads")) foreach (int x in Roads(game, world, craft)) yield return x;
                if (Part("pieces")) foreach (int x in Pieces(game, world)) yield return x;
                if (craft != null && Part("yards")) foreach (int x in Yards(game, world, craft)) yield return x;
                if (Part("place")) foreach (int x in Places(game, drive, world)) yield return x;
                if (Part("doors")) foreach (int x in Doors(game, world)) yield return x;
                Cells(game.Zone);
                if (Part("maps") && (_mapped < MapsWorlds || Arg("part") != null)) foreach (int x in Maps(game, world, craft)) yield return x; // (last: it builds every place there is)
            }
            game.QueueFree();
            yield return 0;
            yield return 0;
        }
        GD.Print($"sweep | worlds loaded: {loaded}{(worlds is { } wanted ? $" of {wanted} asked for, from {kind} on" : "")}");
        _gaps.Sort();
        GD.Print($"sweep | homes {_homes}: a ship before {_homesBefore}, now {_homesNow}; stops {_stops}: before {_stopsBefore}, now {_stopsNow}; the gaps left where not nothing: {string.Join(" ", _gaps.Select(g => g.ToString("F2")))}");
        GD.Print($"sweep | the kinds of spot: homes {Kinds(_homeKinds)}; other stops {Kinds(_stopKinds)}; {TickJobs.ByName}");
        GD.Print($"sweep | the limit on what is left under a foot: {_sent.Count} of {_homes + _stops} ships sent elsewhere by it alone{All(_sent)}; {_shipless.Count} worlds with no ship because of it, {_shiplessNow} of them with one by main's rule{All(_shipless)}; the most left under a visiting ship's foot {_gaps.DefaultIfEmpty().Max():F2} m; PLACE's refusals: {string.Join(", ", _placeNot.Select(p => $"{p.Value} {p.Key}"))}");
        GD.Print($"sweep | ships with legs {_ships}, {_onBelly.Count} of them standing on what hangs under them with no foot down{All(_onBelly)}; of {_rolledCraft} more craft rolled the same way {_rolledOnBelly.Count}{All(_rolledOnBelly.Take(6).ToList())}");
        GD.Print($"sweep | PLACE {_tries}: before {_placedBefore}, now {_placedNow}, {_fitsNow} of them fitting; {_tooFar.Count} main's rule took are past what may be left under a foot{All(_tooFar)}");
        foreach (var (name, gaps) in _placedGaps)
            GD.Print($"sweep | PLACE leaves under a foot of the {name}, of {gaps.Count} presses: nothing {gaps.Count(g => g.Gap <= 0f)}, {string.Join(", ", new[] { 1f, 2f, 3f, 4f, 6f, 9f }.Select(m => $"over {m:F0} m {gaps.Count(g => g.Gap > m)}"))}, at most {gaps.Max(g => g.Gap):F2} m; where main's rule took a spot too, at most {gaps.Where(g => g.Before).Select(g => g.Gap).DefaultIfEmpty().Max():F2} m");
        GD.Print($"sweep | landings in a place {_inPlace} ({_inPlaceNew} where main's rule had none; {_inOther.Count} of them not the one it was bound for, {_inOther.DefaultIfEmpty().Max():F0} m off that one's edge at most), on a road {_onRoad}, on a bridge {_onDeck}; places with a spot only because roads are ground now: {_byRoads.Count}{All(_byRoads)}");
        Told();
        ToldDoors();
        ToldPresses();
        if (Arg("part") is { } part)
        {
            foreach (var (what, list) in new[] { ("solid things a landing's map has nothing of", _unmarked), ("spots main's rule had, lost", _lost), ("trees felled where main's rule had a clear spot", _axed), ("landings further off than the search looks", _strayed), ("PLACE's refusals of what main took", _refused), ("pieces out of their boxes", _out), ("yards' spots with something standing on them", _yards), ("no spot at all", _none) })
                foreach (string one in list.Take(30)) GD.Print($"sweep | {what} ({list.Count}): {one}");
            GD.Print($"sweep | only {part}: its figures, and no check"); // (all of it together is what is checked)
            yield break;
        }
        Check(_yardBuilt > 0 && _yards.Count == 0, $"nothing stands on a spot a landing calls open in a place, once the place is built and furnished ({_yardSpots} spots of {_yardBuilt} places{All(_yards)})");
        Check(_mapped > 0 && _mapsOff.Count == 0, $"a place's kept map says of each column what its blocks do, at every place of a world as it is built ({_maps} places of {_mapped} worlds{All(_mapsOff)})");
        Check(_mapped > 0 && _unmarked.Count == 0, $"whatever solid a place is built and furnished with stands where a landing's map of it says something does, at every place of a world ({_maps} places of {_mapped} worlds{All(_unmarked)})");
        Check(_furthest > 0f && _strayed.Count == 0, $"a ship lands no further from the place it is bound for than its search looks round it, in another place or not (the furthest {_furthest:F0} m from its middle{All(_strayed)})");
        Check(_homes > 0 && _lost.Count == 0, $"no landing spot main's rule had is lost ({_homes} homes and {_stops} stops{All(_lost)})");
        Check(_homes > 0 && _hung.Count == 0, $"no visiting ship's spot leaves more under a foot than its size allows ({_homes} homes and {_stops} stops, {_gaps.DefaultIfEmpty().Max():F2} m left at the most{All(_hung)})");
        Check(_axed.Count == 0, $"no tree falls where there is a clear spot that fits ({_homesBefore + _stopsBefore} places where main's rule had one{All(_axed)})");
        Check(_tries > 0 && _refused.Count == 0, $"PLACE refuses nothing main's rule took, but where every spot in reach leaves more under a foot than its size allows ({_tries} presses, {_tooFar.Count} of those{All(_refused)})");
        Check(_pieces.Count > 0 && _out.Count == 0, $"nothing by the roads or on them stands out of the box its plan states, which a landing keeps off ({_pieces.Values.Sum(p => p.Seen)} pieces of {_pieces.Count} kinds{All(_out)})");
        if (_none.Count > 0) GD.Print($"sweep | no spot at all: {string.Join("; ", _none)}");
    }

    /// <summary>--part=land|roads|pieces|yards|maps|place|doors|cost: only those of its counts (what a place costs to build is told alone).</summary>
    bool Part(string name) => Arg("part") is not { } only || only.Contains(name);

    static string Kinds(SortedDictionary<string, int> k) => string.Join(", ", k.Select(e => $"{e.Value} {e.Key}"));

    static string Kind(SkyTraffic.LandingSpot s) => s.Gap > 0f ? s.Wooded ? "rough with trees" : "rough" : s.Wooded ? "fits, with trees" : "fits, clear";

    static string All(List<string> l) => l.Count == 0 ? "" : $"; {l.Count}: {string.Join("; ", l)}";

    IEnumerable<int> Ships(Game.Game game, WorldChoice world)
    {
        SurfaceZone z = game.Zone;
        SkyTraffic sky = z.Traffic;
        long asked = z.Tick;
        for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
        Asked(sky, world, own: true);
        if (!z.Planet.Reading.Settled || sky.StopCount < 2) { GD.Print($"sweep | {world} | no ship by its roll ({sky.StopCount} stops)"); yield break; }
        string down = sky.Ship is { } ship ? $"home {ship.Bound.Family.Name}: {Kind(ship.Down)}, gap {ship.Down.Gap:F2}, spot after {z.Tick - asked} ticks" : $"NONE: {sky.Missing}";
        GD.Print($"sweep | {world} | {down}; {sky.StopCount} stops; the search's worst tick {sky.SearchWorstMs:F2} ms");
        Structure s = sky.Ship?.Vessel.Structure ?? sky.Came?.Craft ?? SmallCraft.Roll(z.Data.Catalogue, CraftRole.Trader, CraftStyle.Freeholder, Rolled.Next(), z.Physics.Zone.Strength);
        var gear = new StructureVessel(s, z.Data.Handling).Legs;
        var stands = new Standing(s, gear, z.Data.Rules.Build.CraftGap);
        int least = gear.Length == 0 ? 0 : s.Cells().Min(c => c.pos.Y), pads = gear.Length == 0 ? 0 : s.Blocks().Where(b => s.TypeOf(b.block).Function == "gear").Min(b => b.pos.Y);
        GD.Print($"sweep |   its craft {s.Name}, {s.BlockCount} blocks: {gear.Length} legs {string.Join("/", gear.Select(l => l.Length.ToString("F2")).Distinct())} m long, {stands.Legs.Count} of them reaching level ground; its lowest block {pads - least} cells under its pads{(pads > least ? $" ({string.Join(", ", s.Cells().Where(c => c.pos.Y == least).Select(c => s.TryGetBlock(c.pos, out _, out GalHack.Structures.Block b) ? s.TypeOf(b).Id : "?").Distinct())})" : "")}");
        if (gear.Length > 0)
        {
            _ships++;
            if (stands.Legs.Count == 0) _onBelly.Add($"{world}, {s.Name} ({s.BlockCount} blocks)");
        }
        // Craft rolled as the world rolls its ship: how many stand on what hangs under them, none of their feet down.
        for (int i = 0; i < CraftEach; i++)
        {
            int seed = Rolled.Next();
            var role = i % 2 == 0 ? CraftRole.Trader : CraftRole.Scout;
            if (SmallCraft.Roll(z.Data.Catalogue, role, CraftStyle.Freeholder, seed, z.Physics.Zone.Strength) is not { } made || new StructureVessel(made, z.Data.Handling).Legs is not { Length: > 0 } legs) continue;
            _rolledCraft++;
            if (new Standing(made, legs, z.Data.Rules.Build.CraftGap).Legs.Count == 0) _rolledOnBelly.Add($"{role} {seed} at {z.Physics.Zone.Strength:F2} g");
            yield return 0;
        }
        if (sky.Ship == null)
        {
            _homes++;
            _none.Add($"{world}: {sky.Missing}");
            if (sky.Came is { Done: true, Spot: null, Turn: { } round } came)
            {
                // (Whether main gives this world a ship at the home it was bound for, and whether the limit alone leaves it without.)
                N.Vector3? had = Before(sky, came.Site, s, null, round, new(), out _);
                string home = $"{world}, home {came.Site.Family.Name}";
                if (had != null) { _homesBefore++; _lost.Add($"{home}: before a spot, now none"); }
                SkyTraffic.SpotSearch free = sky.Unlimited(came, null);
                while (!sky.Advance(free)) yield return 0;
                if (free.Spot is { } spare)
                {
                    _shipless.Add($"{home}: {spare.Gap:F2} m would be left, {stands.Most:F2} allowed{(had != null ? ", MAIN GIVES IT ONE" : "")}");
                    if (had != null) _shiplessNow++;
                }
            }
        }
        else if (sky.Ship.Down.Gap is var under && under > PlaceOnLegsTest.MostOf(stands) + 0.001f) _hung.Add($"{world}, home {sky.Ship.Bound.Family.Name}: {under:F2} m, {stands.Most:F2} allowed");
        // Its home, then more of its places: each by main's rule and by the game's own search, for a craft standing where the sleeper is.
        if (sky.Ship == null) yield break;
        int at = 0;
        var split = new SystemSplit(game, z, z.Places);
        foreach (PoiSite site in z.Planet.Pois.Where(p => p.Stamp != null && (p.Occupancy != null || p.Tier >= PoiTier.Town) && p != sky.Ship.Bound).OrderBy(_ => Rolled.Next()).Take(StopsEach).Prepend(sky.Ship.Bound).ToList())
        {
            bool home = at++ == 0;
            var why = new SortedDictionary<string, int>();
            var clock = Stopwatch.StartNew();
            var q = sky.FindSpot(site, sky.Ship.Vessel);
            long from = z.Tick;
            while (!sky.Advance(q))
            {
                (long began, ulong ran) = (Stopwatch.GetTimestamp(), FrameProbe.Cycles());
                yield return 0;
                double clocked = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                if (clocked > _slowFrame.Ms) _slowFrame = (clocked, $"{clocked:F1} ms by the clock, {(FrameProbe.Cycles() - ran) / Math.Max(1.0, FrameProbe.CyclesPerMs):F1} the main thread's own work: {split.LastFrame()}, on {world} by {site.Family.Name}");
            }
            N.Vector3? before = Before(sky, site, s, sky.Ship.Vessel, q.Turn.Value, why, out double steps); // (the same spots main's search would have looked at)
            SkyTraffic.LandingSpot? now = q.Spot;
            if (now is { } took) (home ? _homeKinds : _stopKinds)[Kind(took)] = (home ? _homeKinds : _stopKinds).GetValueOrDefault(Kind(took)) + 1;
            if (home) { _homes++; if (before != null) _homesBefore++; if (now != null) _homesNow++; }
            else { _stops++; if (before != null) _stopsBefore++; if (now != null) _stopsNow++; }
            if (now is { Gap: > 0f and var left })
            {
                _gaps.Add(left);
                if (left > PlaceOnLegsTest.MostOf(stands) + 0.001f) _hung.Add($"{world}, {site.Family.Name}: {left:F2} m, {stands.Most:F2} allowed");
            }
            else if (now == null)
            {
                SkyTraffic.SpotSearch free = sky.Unlimited(q, sky.Ship.Vessel);
                while (!sky.Advance(free)) yield return 0;
                if (free.Spot is { } spare) _sent.Add($"{world}, {(home ? "home" : "stop")} {site.Family.Name}: {spare.Gap:F2} m would be left, {stands.Most:F2} allowed");
            }
            string on = "";
            if (now is { } stood)
            {
                // (The short way round the world, as the ship goes: it has moved since its search began, which may have been nearer another copy of the place.)
                N.Vector3 middle = sky.CentreOf(site, stood.At);
                float far = GalHack.Physics.MathX.Flat(stood.At - middle).Length(), most = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f + SkyTraffic.RoundIt;
                _furthest = MathF.Max(_furthest, far);
                if (far > most) _strayed.Add($"{world}, {site.Family.Name}: {far:F0} m from its middle, {most:F0} m at most");
                var (hx, hz) = (Mathx.WrapX(stood.At.X, z.Planet.Width), Mathx.Wrap(stood.At.Z, z.Planet.Height));
                if (stood.InPlace)
                {
                    _inPlace++;
                    if (before == null) _inPlaceNew++;
                    var stamp = site.Whole?.Stamp ?? site.Stamp;
                    float ox = MathF.Abs((float)Mathx.WrapDelta(hx - stamp.CenterX, z.Planet.Width)), oz = MathF.Abs((float)Mathx.WrapDelta(hz - stamp.CenterZ, z.Planet.Height));
                    bool other = ox > (stamp.MaxX - stamp.MinX) * 0.5f || oz > (stamp.MaxZ - stamp.MinZ) * 0.5f;
                    if (other) _inOther.Add(MathF.Sqrt(ox * ox + oz * oz) - MathF.Max(stamp.MaxX - stamp.MinX, stamp.MaxZ - stamp.MinZ) * 0.5f);
                    on = $", in {(other ? $"another place, {_inOther[^1]:F0} m off its edge" : "the place")}";
                }
                else if (stood.Deck != null) { _onDeck++; on = ", on a bridge"; }
                else if (z.Planet.Source.StampsAt(hx, hz).Any(i => z.Planet.Source.Stamps[i] is { Shape: StampShape.Road } road && road.Weight(hx, hz) > 0.9f)) { _onRoad++; on = ", on a road"; }
                if (before == null && OnlyByRoads(sky, site, s, sky.Ship.Vessel)) { _byRoads.Add($"{world}, {(home ? "home" : "stop")} {site.Family.Name}"); on += ", and none but for the roads"; }
            }
            string line = $"{(home ? "home" : "stop")} {site.Family.Name}: before {(before != null ? "a spot" : "none")} ({string.Join(", ", why.Select(w => $"{w.Value} {w.Key}"))}; {steps:F2} ms for 24 spots at worst), now {(now is { } n ? $"{Kind(n)}, gap {n.Gap:F2}{on}" : "none")} after {z.Tick - from} ticks";
            GD.Print($"sweep |   {line}");
            if (before != null && now == null) _lost.Add($"{world}, {line}");
            if (before != null && now is { Wooded: true }) _axed.Add($"{world}, {line}");
            if (now == null) _none.Add($"{world}, {line}");
        }
        GD.Print($"sweep |   the search's worst tick after its stops {sky.SearchWorstMs:F2} ms");
        foreach (Node n in GetTree().Root.GetChildren()) if (SystemSplit.IsMark(n)) n.QueueFree();
        Asked(sky, world, own: false);
    }

    /// <summary>Whether every spot its search would look at by a place that is open now was refused before for a road's ground or something standing within 14 m by one.</summary>
    static bool OnlyByRoads(SkyTraffic sky, PoiSite site, Structure s, Vessel self)
    {
        float r = Reach(s), half = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f;
        N.Vector3 c = sky.CentreOf(site, self.Body.WorldPosition);
        LandingGround land = sky.GroundRound(c, half + 260f + r, self);
        for (float ring = half + r + 10f; ring < half + 260f; ring += 14f)
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.Tau / 16f;
                var p = new N.Vector3(c.X + MathF.Cos(a) * ring, 0f, c.Z + MathF.Sin(a) * ring);
                if (Built(sky.Zone, p, r) == null && !land.Taken(p, r)) return false;
            }
        return true;
    }

    /// <summary>What main's rule had against a spot of the places' and roads' ground and what stands by them, or null.</summary>
    static string Built(SurfaceZone z, N.Vector3 p, float r)
    {
        var planet = z.Planet;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        float m = r + 4f;
        foreach (var (ox, oz) in new[] { (0f, 0f), (-m, -m), (m, -m), (-m, m), (m, m) })
            foreach (int i in planet.Source.StampsAt(cx + ox, cz + oz))
            {
                TerrainStamp st = planet.Source.Stamps[i];
                double dx = Mathx.WrapDelta(cx - st.MinX, planet.Width), dz = Mathx.WrapDelta(cz - st.MinZ, planet.Height);
                if (dx > -m && dx < st.MaxX - st.MinX + m && dz > -m && dz < st.MaxZ - st.MinZ + m) return "built";
            }
        return z.Infra.PieceNear(cx, cz, r + 14f) ? "roadside" : null;
    }

    /// <summary>Main's search at c2c51c6d9: the first spot of the same rings level to 0.9 m on two circles, with nothing growing there.</summary>
    static N.Vector3? Before(SkyTraffic sky, PoiSite site, Structure s, Vessel self, float turn, SortedDictionary<string, int> why, out double worst)
    {
        SurfaceZone z = sky.Zone;
        float r = Reach(s);
        N.Vector3 c = sky.CentreOf(site, self?.Body.WorldPosition ?? z.Start.ToNumerics());
        float half = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f;
        worst = 0;
        var clock = Stopwatch.StartNew();
        double woods = 0;
        int looked = 0;
        for (float ring = half + r + 10f; ring < half + 260f; ring += 14f)
            for (int k = 0; k < 16; k++)
            {
                if (looked++ % 24 == 0) { worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - woods); clock.Restart(); woods = 0; }
                float a = turn + k * MathF.Tau / 16f;
                var p = new N.Vector3(c.X + MathF.Cos(a) * ring, 0f, c.Z + MathF.Sin(a) * ring);
                string no = Fits(p);
                if (no == null)
                {
                    double t = clock.Elapsed.TotalMilliseconds;
                    if (Unwooded(p)) return p;
                    woods += clock.Elapsed.TotalMilliseconds - t;
                    no = "wooded";
                }
                why[no] = why.GetValueOrDefault(no) + 1;
            }
        return null;

        string Fits(N.Vector3 p)
        {
            var planet = z.Planet;
            double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
            if (planet.Map.IsSea(cx, cz) || planet.Source.WaterSurfaceAt(cx, cz, out _)) return "wet";
            if (Built(z, p, r) is { } built) return built;
            foreach (Vessel v in z.Vessels)
                if (v != self && !v.IsWreck && GalHack.Physics.MathX.Flat(v.Body.WorldPosition - p).Length() < r + 25f) return "hull";
            float h0 = z.Grounds.Natural(p.X, p.Z);
            if (!float.IsFinite(h0) || h0 < planet.Source.WaterLevel + 1f) return "wet";
            for (int k = 0; k < 8; k++)
                foreach (float d in new[] { r, r * 0.5f })
                    if (MathF.Abs(z.Grounds.Natural(p.X + MathF.Cos(k * MathF.Tau / 8f) * d, p.Z + MathF.Sin(k * MathF.Tau / 8f) * d) - h0) > 0.9f) return "uneven";
            return null;
        }

        bool Unwooded(N.Vector3 p)
        {
            var planet = z.Planet;
            double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
            foreach (var solid in TickJobs.Now(z.Scatter.Later(p, r + 12f), "the sweep's trees"))
            {
                float dx = (float)Mathx.WrapDelta(solid.Center.X - cx, planet.Width), dz = (float)Mathx.WrapDelta(solid.Center.Z - cz, planet.Height), reach = r + 1.5f + ScatterSolids.Reach(solid);
                if (dx * dx + dz * dz < reach * reach) return false;
            }
            return true;
        }
    }

    /// <summary>PLACE asked for its spot from stands picked at random round the start, facing any way, for a small craft, a craft without legs, the biggest stock craft and a base.</summary>
    IEnumerable<int> Places(Game.Game game, Driver drive, WorldChoice world)
    {
        SurfaceZone z = game.Zone;
        var stock = game.Menu.Root.Blueprints.Library.Starters.Where(e => e.Plan != null).Select(e => e.Plan).ToList();
        var plans = new List<Structure> { game.StarterPlan, stock.First(p => p.Name == "Hover Rover"), stock.Where(p => p.Mode == CoreMode.Flight).MaxBy(p => p.Count), stock.Where(p => p.Mode == CoreMode.Base).MinBy(p => p.Count), stock.Where(p => p.Mode == CoreMode.Base).MaxBy(p => p.Count) };
        var line = new List<string>();
        List<(Vector3 At, float Yaw)> kept = Kept(world);
        for (int dry = 0, rolled = 0; kept != null ? dry < kept.Count : dry < StandsEach && rolled < 10 * StandsEach; rolled++) // (one in the water is no stand)
        {
            float a = Rolled.NextSingle() * MathF.Tau, d = 60f + Rolled.NextSingle() * 500f;
            Vector3 stand = kept != null ? kept[dry].At : z.Grounds.NaturalAt(game.Start.X + MathF.Cos(a) * d, game.Start.Z + MathF.Sin(a) * d);
            if (kept == null && z.Water != null && z.Water.LiquidAt(stand.X, stand.Z, out _)) continue;
            dry++;
            game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            game.Survivor.Yaw = kept != null ? kept[dry - 1].Yaw : Rolled.NextSingle() * MathF.Tau;
            GD.Print(FormattableString.Invariant($"stand | {world.Seed} {stand.X:R} {stand.Y:R} {stand.Z:R} {game.Survivor.Yaw:R}"));
            foreach (int x in drive.UntilSettled(20)) yield return x;
            foreach (Structure plan in plans.Where(p => p != null).Distinct())
            {
                bool before = PlaceOnLegsTest.LevelAhead(z, plan, game.Survivor.WorldFeet, game.Survivor.Yaw, out _);
                var clock = Stopwatch.StartNew();
                bool now = game.Builder.FindSite(plan, out Transform3D frame, out string why);
                double ms = clock.Elapsed.TotalMilliseconds;
                _tries++;
                if (before) _placedBefore++;
                if (now) _placedNow++;
                else _placeNot[$"{plan.Name} {why}"] = _placeNot.GetValueOrDefault($"{plan.Name} {why}") + 1;
                float gap = float.NaN;
                if (now && plan.Mode != CoreMode.Base)
                {
                    gap = new Standing(plan, new StructureVessel(plan, z.Data.Handling).Legs, z.Data.Rules.Build.CraftGap).On(Underfoot.Here(z, frame.Origin, frame.Origin.X, frame.Origin.Z, 40f, 0f), frame.Basis, frame.Origin.X, frame.Origin.Z)?.Gap ?? float.NaN;
                    if (gap <= 0f) _fitsNow++;
                    if (!_placedGaps.TryGetValue(plan.Name, out var gaps)) _placedGaps[plan.Name] = gaps = new();
                    gaps.Add((gap, before));
                }
                line.Add($"{plan.Name} {(before ? "y" : "n")}>{(now ? "y" : $"n ({why})")}{(gap > 0f ? $" gap {gap:F2}" : "")} {ms:F0}ms");
                if (before && !now)
                {
                    // (Main's rule knew no such limit: where every spot in reach leaves more than it allows, a refusal is the limit's own.)
                    var stands = plan.Mode == CoreMode.Base ? null : new Standing(plan, new StructureVessel(plan, z.Data.Handling).Legs, z.Data.Rules.Build.CraftGap);
                    float least = stands == null ? 0f : PlaceOnLegsTest.LeastGap(z, plan, stands, game.Survivor.WorldFeet, game.Survivor.Yaw);
                    (stands != null && least > PlaceOnLegsTest.MostOf(stands) ? _tooFar : _refused).Add($"{world}, {plan.Name} from {stand:F0} facing {game.Survivor.Yaw:F2}: {why}, {least:F2} m the least left under a foot");
                }
                yield return 0;
            }
            if (Arg("part")?.Contains("press") == true)
                foreach (Structure plan in plans.Concat(stock.Where(p => p.Mode == CoreMode.Flight)).DistinctBy(p => p.Name))
                {
                    Pressed(game, world, plan);
                    yield return 0;
                }
        }
        GD.Print($"sweep |   PLACE: {string.Join(", ", line)}");
    }
}
