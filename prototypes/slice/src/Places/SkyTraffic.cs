using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PlanetSurface.Poi;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Places;

/// <summary>
/// A world's sky (design, "The journey to the core"). How much traffic a
/// world has is its own (T2.6; F6 replaces this ruling): one lone ship where its roll is settled and it has stops (two at
/// least, somewhere to fly between), none anywhere else. That ship, one generated Freeholder vessel (<see cref="SmallCraft"/>, never a stock blueprint), comes in
/// from out of sight to a settlement or port near the world's start or first point, flies between the world's places and lands at the
/// inhabited ones for a while, a scout circling the places it looks at on the way. Its lights are on at night; far off it is
/// drawn as a cheap stand-in. Trading at its stops waits for the trade system: <see cref="Stopped"/> is where that hooks in.
/// </summary>
public partial class SkyTraffic : Node
{
    public SurfaceZone Zone;

    public override void _Ready()
    {
        if (Zone == null) throw new InvalidOperationException($"{Name} was made without its world");
    }

    /// <summary>Who holds the pilot role aboard.</summary>
    public const string PilotName = "skyship-pilot";

    /// <summary>The highest it flies, m: under the 1,060 m altitude cap.</summary>
    public const float Ceiling = 1030f;

    /// <summary>How far from the start its stops lie, m: the sleeper sees it come and go.</summary>
    public float RouteReach = 5000f;

    /// <summary>Beyond this from the eye it is drawn as its stand-in, m.</summary>
    public float StandInFrom = 900f;

    public Skyship Ship { get; private set; }

    /// <summary>It came down at a place and stands there a while: where a trade at its stop would open.</summary>
    public event Action<Skyship, PoiSite> Stopped;

    /// <summary>Why there is no ship where its world's roll gives one: a fault, never the world having none (tests).</summary>
    public string Missing { get; private set; }

    /// <summary>Its traffic is worked out from its world: a ship, none, or a fault (<see cref="Missing"/>).</summary>
    public bool Rolled { get; private set; }

    /// <summary>The stops it would put down at (tests).</summary>
    public int StopCount => _stops?.Count ?? 0;

    List<PoiSite> _settled, _looks, _stops;
    StandIn _standIn;
    Rng _rng;
    bool _settledOnCollision, _night;
    int _tick;
    Vector3 _start;

    /// <summary>What its ticks (and a town's walk of its people out on runs) are timed by, ms: the wall clock, or (tests) the main thread's own time, which the OS's other work never adds to.</summary>
    public static Func<double> Clock = () => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>What its last tick cost, ms: the pilot, and every tenth tick its upkeep (tests).</summary>
    public double LastTickMs { get; private set; }

    /// <summary>A garbage collection ran during its last tick.</summary>
    public bool LastTickCollected { get; private set; }

    /// <summary>Its worst tick since it spawned, ms, and what it was doing then (tests).</summary>
    public double WorstMs { get; private set; }
    public string WorstWhat { get; private set; } = "";

    /// <summary>The longest a spot search took in one tick, ms (tests).</summary>
    public double SearchWorstMs { get; private set; }

    List<GalHack.Structures.Int3> _lamps = new();
    int _firstLamp = -1;

    /// <summary>Each frame, its lamps' far points where its lamps are drawn now, lit while they are (none once it is a wreck).</summary>
    public override void _Process(double delta)
    {
        if (Ship == null || _firstLamp < 0 || Zone.Pois?.Far is not { } far) return;
        Vessel v = Ship.Vessel;
        if (!GodotObject.IsInstanceValid(v.Node)) return;
        Transform3D at = v.DrawTransform;
        Structure s = v.Structure;
        float cell = s.Grid.CellSize;
        for (int i = 0; i < _lamps.Count; i++)
        {
            GalHack.Structures.Int3 p = _lamps[i];
            bool lit = s.TryGet(p, out GalHack.Structures.Block b) && s.TypeOf(b).IsLight && !b.Off && Ship.Phase != SkyPhase.Wrecked;
            N.Vector3 out_ = Orientations.Matrix(b.Rot).Apply(new N.Vector3(0, 0, -0.6f));
            Vector3 local = (new Vector3(p.X, p.Y, p.Z) + new Vector3(out_.X, out_.Y, out_.Z)) * cell;
            LightSettings l = s.LightAt(p);
            far.SetLamp(_firstLamp + i, at * local, GalHack.Structures.Presentation.ChunkMesher.Rgb(l.Color), lit ? 1.4f : 0f, l.Anim == LightAnim.Strobe);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn || Ship == null && Rolled) return;
        double start = Clock();
        int gcs = GC.CollectionCount(0);
        string what;
        if (Ship == null) { Coming(); what = "spawn"; }
        else
        {
            what = Ship.Phase.ToString();
            Ship.Tick((float)delta);
            if (++_tick % 10 == 0) { Upkeep(); what += " + upkeep"; }
        }
        LastTickMs = Clock() - start;
        // A collection that fell in its tick is the whole game's garbage, not its own work: it is told apart (tests).
        LastTickCollected = GC.CollectionCount(0) != gcs;
        if (!LastTickCollected && LastTickMs > WorstMs && Ship != null && what != "spawn") (WorstMs, WorstWhat) = (LastTickMs, $"{what} to {Ship.Phase}, searching {SearchWorstMs:F1} ms at most");
    }

    // ---- The ship ---------------------------------------------------------------------------------------------

    /// <summary>Its ship on the way in: what it is, whose place it stands by, and the spot being looked for there. Null before its roll.</summary>
    (Structure Craft, CraftRole Role, PoiSite Home, SpotSearch Spot)? _coming;

    /// <summary>The world's roll, once, then its ship's spot looked for as any flight's is, a little each tick, and the ship on its way in to it.</summary>
    void Coming()
    {
        if (_coming is not { } c) Roll();
        else if (Advance(c.Spot))
        {
            Rolled = true;
            if (c.Spot.Spot is N.Vector3 at) FlyIn(c.Craft, c.Role, c.Home, at);
            else Missing = "no clear ground by its home";
        }
    }

    void Roll()
    {
        Rolled = true; // (until a ship of its own is found to be coming)
        _rng = new Rng(Slice.Game.Seeds.Seed(Zone.Game.Worlds.WorldKeyOf(Zone), 0, Slice.Game.Roll.Traffic)); // the world's own: site 0
        _start = Zone.Places.NearestPoint(Zone.Start); // where the world's sleeper is (its start's own point before play)
        Stops();
        if (!Zone.Planet.Reading.Settled || _stops.Count < 2) return; // none: a valid answer
        CraftRole role = _rng.Below(2) == 0 ? CraftRole.Trader : CraftRole.Scout;
        float gravity = Zone.Physics.Zone.Strength;
        Structure s = null;
        for (int i = 0; i < 8 && s == null; i++) s = SmallCraft.Roll(Zone.Data.Catalogue, role, CraftStyle.Freeholder, _rng.Below(int.MaxValue), gravity);
        if (s == null) { Missing = "no roll met its needs"; return; }
        // Its home: the nearest inhabited place to the start that isn't on top of it.
        PoiSite home = _stops.OrderBy(p => (_settled.Contains(p) ? 0f : 1500f) + (Distance(p, _start) < 400f ? 1e6f : Distance(p, _start))).First();
        SpotSearch q = Search(home, s, null);
        q.From = Zone.Tick + ComingLead;
        _coming = (s, role, home, q);
        Rolled = false;
    }

    /// <summary>
    /// In the air on its way to its spot, on the far side of it from the sleeper: as far from them as its stops lie, or half its world round, where
    /// it is too small to be seen turning up.
    /// </summary>
    void FlyIn(Structure s, CraftRole role, PoiSite home, N.Vector3 spot)
    {
        N.Vector3 off = MathX.Flat(spot - Zone.Places.NearestPoint(spot.ToGodot()).ToNumerics());
        float d = off.Length(), far = MathF.Min(RouteReach, 0.45f * (float)Math.Min(Zone.Planet.Width, Zone.Planet.Height));
        N.Vector3 out_ = d > 1f ? off / d : N.Vector3.UnitX, from = spot + out_ * MathF.Max(far - d, 600f);
        from.Y = Skyship.Height(this, from, -out_, role);
        Vessel v = Vessel.Spawn(Zone, s, from, SkyPilot.HeadingOf(-out_), landed: false);
        v.Roles.Sat(PilotName, v.Chairs.First());
        Stock(v, role);
        Ship = new Skyship(this, v, role, home, spot, _rng.Next());
        v.Wrapped += Ship.Shift; // its route is bound to its ship, round the map with it
        _standIn = new StandIn { Name = "StandIn", Visible = false };
        v.Drawn.AddChild(_standIn);
        _standIn.Build(s);
        // Its lamps carry at night as a lived-in place's do: far points, its real lights handing off to them.
        v.View.HandOff = true;
        _lamps = s.Blocks().Where(b => s.TypeOf(b.block).IsLight).Select(b => b.pos).ToList();
        _firstLamp = Zone.Pois?.Far?.AddLamps(_lamps.Count) ?? -1;
        GD.Print($"skyship: a {role} ({s.BlockCount} blocks, {StructureStats.Compute(s).Mass:F0} t) on its way in to {home.Family.Name}, {Distance(home, _start):F0} m from the start, from {MathX.Flat(from - spot).Length():F0} m off it");
    }

    /// <summary>Its holds: usable goods for a trader, a little for a scout; its generator fuel (CraftNeeds' minutes of its own hover) in core storage, its capacitor charged.</summary>
    void Stock(Vessel v, CraftRole role)
    {
        var items = Zone.Data.Items;
        var bill = new GalHack.Items.Bill();
        for (int i = 0; i < (role == CraftRole.Trader ? 4 : 1); i++)
            foreach (var (item, least, most) in Slice.Orbit.OrbitRules.Shared.LootFor(i % 2 == 0 ? "scrap" : "salvage"))
                if (items.Has(item) && _rng.Between(least, most) is int n && n > 0) bill.Add(item, n);
        if (items.TryGet("fuel-pack", out var pack) && pack.FuelUnits > 0)
            bill.Add(pack.Id, (int)Math.Ceiling(CraftNeeds.Default.FuelMJ(StructureStats.Compute(v.Structure), Zone.Physics.Zone.Strength) / (pack.FuelUnits * v.Power.Rules.FuelUnitMJ)));
        v.Storage.AddAll(bill);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    /// <summary>A few times a second: its lights by the daylight, its stand-in by the distance, and a landed hull set on the ground's collision once it streams in.</summary>
    void Upkeep()
    {
        Vessel v = Ship.Vessel;
        if (!GodotObject.IsInstanceValid(v.Node)) return;
        float day = PlanetSurface.Skies.SkyRig.DaylightOf(Zone.ToSunAt(v.Body.InParentPosition.ToGodot()).Y); // the world's day there, not the sky's at the eye
        if (_night ? day > 0.4f : day < 0.3f) _night = !_night;
        if (Ship.Phase != SkyPhase.Wrecked && v.LightsOn != _night) v.LightsOn = _night;
        Vector3 eye = Zone.Places.EyeAt();
        bool far = v.Body.InParentPosition.ToGodot().DistanceTo(eye) > StandInFrom;
        if (far) _standIn.Build(v.Structure);
        _standIn.Visible = far;
        v.View.Visible = !far;
        if (Ship.Phase != SkyPhase.Landed) _settledOnCollision = false;
        else if (!_settledOnCollision && v.Controller is { Frozen: true } && Collides(v.Body.InParentPosition))
        {
            _settledOnCollision = true;
            v.Settle();
        }
    }

    public void Landed(Skyship ship) => Stopped?.Invoke(ship, ship.At);

    /// <summary>What it runs from: the sleeper on the world nearest it.</summary>
    public N.Vector3 Threat(N.Vector3 from) => Zone.Places.NearestPoint(from.ToGodot()).ToNumerics();

    // ---- Places ---------------------------------------------------------------------------------------------

    /// <summary>The inhabited places (or towns, ports and cities), the places a scout looks at (anything bigger than a shed), and the stops it puts down at.</summary>
    void Stops()
    {
        Growth = Zone.Planet.Flora.Book.Plants.Select(p => Zone.Planet.Flora.HeightRange(p)?.Max ?? 0f).DefaultIfEmpty().Max();
        var wholes = new HashSet<object>();
        var sites = Zone.Planet.Pois.Where(p => p.Whole == null || wholes.Add(p.Whole)).Where(p => p.Stamp != null).ToList();
        _settled = sites.Where(p => p.Occupancy != null || p.Tier >= PoiTier.Town).ToList();
        _looks = sites.Where(p => p.Tier >= PoiTier.Site && !p.Family.Id.StartsWith("flavour_")).ToList();
        // Where it puts down: the inhabited places within its reach of the start; where they are few, the nearest other places too.
        _stops = _settled.Where(p => Distance(p, _start) < RouteReach).ToList();
        foreach (PoiSite p in _looks.Where(p => !_stops.Contains(p)).OrderBy(p => Distance(p, _start)))
            if (_stops.Count < 4) _stops.Add(p);
        if (_stops.Count < 2) _stops = _settled.Concat(_looks).Distinct().ToList();
        _roofs = sites.Select(s => (s.Center.X, s.Center.Z, MathF.Max(s.Stamp.MaxX - s.Stamp.MinX, s.Stamp.MaxZ - s.Stamp.MinZ) * 0.5f + 60f, s.Origin.Y + Buildings(s))).ToArray();
    }

    /// <summary>A place's middle in the frame, nearest a point.</summary>
    public N.Vector3 CentreOf(PoiSite p, N.Vector3 near)
    {
        var (x, z) = p.Center;
        return Zone.Planet.NearestCopy(new Vector3((float)x, p.Origin.Y, (float)z), near.ToGodot()).ToNumerics();
    }

    float Distance(PoiSite p, Vector3 from) => MathX.Flat(CentreOf(p, from.ToNumerics()) - from.ToNumerics()).Length();

    /// <summary>
    /// Where to go next: a place it isn't at, near it, and within its reach of the start (running, away from the
    /// sleeper too). One of the few best, at random.
    /// </summary>
    public PoiSite NextStop(Skyship ship, bool lands, bool awayFromThreat = false)
    {
        N.Vector3 p = ship.Vessel.Body.InParentPosition, threat = Threat(p);
        List<PoiSite> pool = lands || _looks.Count < 2 ? _stops : _looks;
        var ranked = pool.Where(s => s != ship.At && s != ship.Bound).Select(s =>
        {
            N.Vector3 c = CentreOf(s, p);
            float score = MathX.Flat(c - p).Length() + MathF.Max(0f, Distance(s, _start) - RouteReach) * 3f;
            if (awayFromThreat) score -= MathX.Flat(c - threat).Length() * 0.5f;
            return (s, score);
        }).OrderBy(x => x.score).Take(4).ToList();
        return ranked.Count == 0 ? null : ranked[_rng.Below(ranked.Count)].s;
    }

    /// <summary>A search for a clear spot to put down by a place, worked a little each tick (<see cref="Advance"/>) so no frame pays for all of it.</summary>
    public sealed class SpotSearch
    {
        public PoiSite Site;
        public bool Done;
        public N.Vector3? Spot;
        internal IEnumerator<bool> Steps;
        /// <summary>No spot's trees are read before this tick of the world.</summary>
        internal long From;
    }

    /// <summary>Starts looking for a spot by a place: flat, dry, off every place's and road's ground, away from other hulls and trees.</summary>
    public SpotSearch FindSpot(PoiSite site, Vessel ship) => Search(site, ship.Structure, ship);

    SpotSearch Search(PoiSite site, Structure s, Vessel self)
    {
        var q = new SpotSearch { Site = site };
        q.Steps = Candidates(q, site, s, self).GetEnumerator();
        return q;
    }

    /// <summary>Candidate spots a search looks at in a tick: a count, never a time (T1.11), so where a ship sets down is the seed's.</summary>
    const int StepsPerTick = 24;

    /// <summary>
    /// Ticks from a spot's trees asked for to the tick they are read on. They come of the ground's own finest build, up to four chunks of it, and
    /// nobody waits the lead out: a ship stands at its stop, or holds over it, while it looks.
    /// </summary>
    const int WoodsLead = 120;

    /// <summary>The same as a world lets its ship in: every worker is on the ground and the places round whoever has just come.</summary>
    const int ComingLead = 600;

    /// <summary>Spots whose trees are asked for together, so a wooded place's many are not each waited out in turn.</summary>
    const int SpotsAhead = 8;

    /// <summary>Works a search on by this many steps (a tick's); true once it is done (found, or nowhere fits).</summary>
    public bool Advance(SpotSearch q, int steps = StepsPerTick)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < steps && !q.Done; i++)
            if (!q.Steps.MoveNext()) q.Done = true;
        SearchWorstMs = Math.Max(SearchWorstMs, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        return q.Done;
    }

    IEnumerable<bool> Candidates(SpotSearch q, PoiSite site, Structure s, Vessel self)
    {
        N.Vector3 c = CentreOf(site, self?.Body.InParentPosition ?? _start.ToNumerics());
        float r = Radius(s), half = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f;
        float turn = (float)(_rng.Float() * Math.Tau);
        // What the scatter grows at each spot that fits, worked out for its chunks as the terrain does, never streamed in: read on its
        // tick, a fixed lead on, whether its chunks were worked out already or not, and in the order the spots were looked at.
        var asked = new Queue<(N.Vector3 At, TickJob<List<PlanetSurface.Terrain.FloraSolid>> Woods)>();
        for (float ring = half + r + 10f; ring < half + 260f; ring += 14f)
            for (int k = 0; k < 16; k++)
            {
                float a = turn + k * MathF.Tau / 16f;
                var p = new N.Vector3(c.X + MathF.Cos(a) * ring, 0f, c.Z + MathF.Sin(a) * ring);
                if (Fits(p, r, self) is not float y)
                {
                    yield return false;
                    continue;
                }
                asked.Enqueue((p with { Y = y }, new(Zone.Scatter.Later(p, r + CrownReach), Math.Max(q.From, Zone.Tick + WoodsLead), "a landing spot's trees")));
                yield return false;
                while (asked.Count == SpotsAhead)
                {
                    if (First()) yield break;
                    yield return false;
                }
            }
        while (asked.Count > 0)
        {
            if (First()) yield break;
            yield return false;
        }

        // The first of those asked for, once its tick has come: the spot if nothing grows there, else it is passed over.
        bool First()
        {
            var (at, woods) = asked.Peek();
            if (!woods.Taken(Zone.Tick)) return false;
            asked.Dequeue();
            if (!Unwooded(at, r, woods.Task.Result)) return false;
            q.Spot = at;
            return true;
        }
    }

    /// <summary>Whether a spot it means to put down on is still clear of other hulls (its trees and rocks were known when it was picked).</summary>
    public bool Clear(N.Vector3 spot, Vessel self) => Fits(spot, Radius(self.Structure), self) != null && Unwooded(spot, Radius(self.Structure)) != false;

    /// <summary>The ground's height at a spot if a hull this wide can put down there: dry, off every place, road and roadside piece, flat, no other hull.</summary>
    float? Fits(N.Vector3 p, float r, Vessel self)
    {
        var planet = Zone.Planet;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        if (planet.Map.IsSea(cx, cz) || planet.Source.WaterSurfaceAt(cx, cz, out _)) return null;
        // Off every stamp (a place's pad, its cuttings, a road) by its reach and a margin, looked up in the ground's own buckets.
        float m = r + 4f;
        foreach (var (ox, oz) in new[] { (0f, 0f), (-m, -m), (m, -m), (-m, m), (m, m) })
            foreach (int i in planet.Source.StampsAt(cx + ox, cz + oz))
            {
                TerrainStamp st = planet.Source.Stamps[i];
                double dx = Mathx.WrapDelta(cx - st.MinX, planet.Width), dz = Mathx.WrapDelta(cz - st.MinZ, planet.Height);
                if (dx > -m && dx < st.MaxX - st.MinX + m && dz > -m && dz < st.MaxZ - st.MinZ + m) return null;
            }
        // Nor by anything the roads and the ground lay beside them: poles, wreck sites, ruins, ore tells.
        if (Zone.Infra == null || Zone.Infra.PieceNear(cx, cz, r + 14f)) return null;
        foreach (Vessel v in Zone.Vessels)
            if (v != self && !v.IsWreck && MathX.Flat(v.Body.InParentPosition - p).Length() < r + 25f) return null;
        float h0 = Zone.Grounds.Natural(p.X, p.Z);
        if (!float.IsFinite(h0) || h0 < planet.Source.WaterLevel + 1f) return null;
        for (int k = 0; k < 8; k++)
        {
            float b = k * MathF.Tau / 8f;
            foreach (float d in new[] { r, r * 0.5f })
                if (MathF.Abs(Zone.Grounds.Natural(p.X + MathF.Cos(b) * d, p.Z + MathF.Sin(b) * d) - h0) > 0.9f) return null;
        }
        return h0;
    }

    /// <summary>How far round a spot the scatter is looked at: a crown reaches out over its trunk.</summary>
    const float CrownReach = 12f;

    /// <summary>Nothing of the scatter within a hull's reach of a spot (true), something there (false), or not known yet (null).</summary>
    bool? Unwooded(N.Vector3 p, float r) => Zone.Scatter.Near(p, r + CrownReach) is { } near ? Unwooded(p, r, near) : null;

    bool Unwooded(N.Vector3 p, float r, List<PlanetSurface.Terrain.FloraSolid> near)
    {
        var planet = Zone.Planet;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        foreach (var s in near)
        {
            float dx = (float)Mathx.WrapDelta(s.Center.X - cx, planet.Width), dz = (float)Mathx.WrapDelta(s.Center.Z - cz, planet.Height);
            float reach = r + 1.5f + ScatterSolids.Reach(s);
            if (dx * dx + dz * dz < reach * reach) return false;
        }
        return true;
    }

    /// <summary>Its reach round its middle on the ground, m.</summary>
    static float Radius(Structure s)
    {
        var (lo, hi) = s.Bounds();
        return 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * s.Grid.CellSize + 1.5f;
    }

    /// <summary>The highest thing on the way ahead but for what grows there (<see cref="Growth"/>): the ground (or the sea) every 40 m, and over a place its buildings' allowance.</summary>
    public float HighestAhead(N.Vector3 from, N.Vector3 dir, float ahead)
    {
        float top = float.MinValue, sea = Zone.Planet.Source.WaterLevel;
        for (float d = 0f; d <= ahead + 1f; d += 40f)
        {
            N.Vector3 q = from + dir * d;
            top = MathF.Max(top, MathF.Max(Zone.Grounds.Natural(q.X, q.Z), sea));
        }
        var planet = Zone.Planet;
        double fx = Mathx.WrapX(from.X, planet.Width), fz = Mathx.Wrap(from.Z, planet.Height);
        foreach (var (x, z, reach, roof) in _roofs)
        {
            if (roof <= top) continue;
            float rx = (float)Mathx.WrapDelta(x - fx, planet.Width), rz = (float)Mathx.WrapDelta(z - fz, planet.Height);
            if (MathF.Abs(rx) > ahead + reach || MathF.Abs(rz) > ahead + reach) continue;
            float along = Math.Clamp(rx * dir.X + rz * dir.Z, 0f, ahead);
            float sx = rx - dir.X * along, sz = rz - dir.Z * along;
            if (sx * sx + sz * sz < reach * reach) top = roof;
        }
        return top;
    }

    /// <summary>Every place's middle (canonical), its reach and how high its buildings may stand: what the way ahead is held over.</summary>
    (double X, double Z, float Reach, float Roof)[] _roofs;

    /// <summary>How high its tallest tree may stand over the ground, m: whatever flies low over land it doesn't know keeps over that.</summary>
    public float Growth { get; private set; }

    /// <summary>The height a place's buildings may reach over its pad, m: a city's towers stand tall.</summary>
    static float Buildings(PoiSite s) => s.Tier >= PoiTier.City ? 90f : s.Tier >= PoiTier.Town ? 40f : 25f;

    public bool Collides(N.Vector3 p) => Zone.Streamer.CollidesAt(p.ToGodot());
}
