using System;
using System.Collections.Generic;
using Godot;

namespace Weather.Model;

/// <summary>
/// One stretch of the timeline: a weather that blends in from <see cref="From"/> over
/// <see cref="Transition"/> seconds, then holds until the next segment starts.
/// </summary>
public sealed class Segment
{
    public WeatherKind Kind { get; init; }
    public WeatherKind FromKind { get; init; }
    public double Start { get; init; }
    public double Duration { get; internal set; }
    public float Transition { get; init; }
    public Conditions From { get; init; }
    public Conditions To { get; init; }
    public float WindHeading { get; init; }

    /// <summary>Forced by a debug key: arrives with no forecast lead.</summary>
    public bool Forced { get; init; }

    /// <summary>When the visor first shows the forecast, and when a severe warning goes up.</summary>
    public double ForecastAt { get; init; }
    public double WarningAt { get; init; }

    public double End => Start + Duration;

    /// <summary>Its place in the timeline: its front's rolls are keyed by it.</summary>
    public int Index { get; internal set; }

    /// <summary>Where it was forced round (a debug key's or a test's jump): its front's edge and its dust storm stand there. Null for the world's own weather.</summary>
    public Vector3? Anchor { get; init; }

    /// <summary>When its front comes into the sky (galaxy clock s); NaN: it comes on none.</summary>
    internal double FrontFrom = double.NaN;

    /// <summary>The front weather that began the run of them it is in, whose front it carries on under; null if it began it, or comes on none.</summary>
    internal Segment FrontRun;

    /// <summary>Its front's shape, made when first read, and the world size it was made for.</summary>
    internal Front FrontShape;
    internal Vector2 FrontSpan;
}

public readonly record struct ForecastEntry(WeatherKind Kind, string Name, double Eta, bool Severe);

public enum WarningLevel { Advisory, Warning, Danger }

/// <summary>
/// A visor warning. <see cref="ArrivesAt"/> is when the danger lands; <see cref="Kind"/> is set for
/// weather warnings. Lightning and debris hits are never warned. For a symbol-only
/// visor: <see cref="Sign"/> names the hazard's sign, <see cref="Left"/> is how long it lasts once
/// here (seconds; 0 when unknown) and <see cref="From"/> is where it is or comes from.
/// </summary>
public readonly record struct WarningEntry(WarningLevel Level, string Text, double Eta, WeatherKind? Kind = null, double ArrivesAt = 0,
    string Sign = null, double Left = 0, Vector3? From = null);

/// <summary>Weather that lingers on the ground after it has passed.</summary>
public struct GroundCover
{
    public float Wetness, Snow, Dust;
}

/// <summary>
/// The weather model: plain C#, no scene nodes, deterministic from a seed.
///
/// The timeline is a list of segments generated ahead of time from the planet archetype's
/// weights, so a forecast is simply a look at segments that haven't started yet. Conditions
/// at any moment are a pure function of the timeline: a smoothstep blend from the previous
/// weather to the next, stretched so no parameter changes faster than its data-defined max
/// rate. The large-scale weather, the front, the storm cells, the dust storms and what lies on
/// the ground, is a function of the seed and the time it is read at, the galaxy clock
/// (<see cref="At"/>; ARCHITECTURE.md 8), never stepped. Only hazards (lightning, falling debris,
/// funnels) are simulated, round each interest point by its own numbers (<see cref="Step"/>), so
/// where the player walks never changes what weather comes next.
///
/// The timeline is the world's air: what is coming, and when. What it does at a place is the
/// region's (<see cref="LocalAt"/>): the front over it, and its land and climate, which decide what
/// can form there (<see cref="Land"/>, <see cref="RegionRules"/>). Each world leans its type's weights
/// by its own dials (<see cref="WorldWeather"/>).
/// </summary>
public sealed partial class WeatherSim
{
    public WeatherData Data { get; }
    public Archetype Archetype { get; private set; }
    public ulong Seed { get; }

    /// <summary>The time the weather is read at, s: the galaxy clock's (the world's bridge's <c>Clock</c>), or the tool's own steps.</summary>
    public double Time { get; private set; }

    /// <summary>How many times the hazards have stepped: a new <see cref="Events"/> each.</summary>
    public int Steps { get; private set; }
    public Conditions Current { get; private set; }

    /// <summary>Things lightning can hit. The world adds them and keeps their positions current.</summary>
    public List<StrikePoint> StrikePoints { get; } = new();

    /// <summary>Terrain height, for strikes on bare ground and for tornado bases.</summary>
    public Func<float, float, float> GroundHeight { get; set; } = static (_, _) => 0f;

    public IReadOnlyList<Segment> Timeline => _segments;
    public IReadOnlyList<Tornado> Tornadoes => _tornadoes;

    /// <summary>The front in the sky (one arriving, or arrived), or null: a storm's line.</summary>
    public Front Front => _front;

    /// <summary>The stretch of the timeline the front carries (its weather behind the edge, the one before it ahead), or null.</summary>
    public Segment FrontWeather => _frontSegment;

    /// <summary>No fronts: storms come as loose cells (single-cell views, tests).</summary>
    public bool FrontsOff
    {
        get => _frontsOff;
        set
        {
            _frontsOff = value;
            Reread();
        }
    }
    bool _frontsOff;

    /// <summary>The world's size, metres, for what is measured across it (a front's line): zero for no wrap.</summary>
    public Vector2 WorldSize
    {
        get => _worldSize;
        set
        {
            _worldSize = value;
            Remap();
        }
    }
    Vector2 _worldSize;

    /// <summary>Open water at a point (a sea or a lake, not a stream): waterspouts form only over it. Null: none anywhere.</summary>
    public Func<float, float, bool> OpenWater { get; set; }

    /// <summary>
    /// The land and climate at a point, from the world's map. Null: no map, the same open plain
    /// everywhere, and nothing is held back by region (the weather prototype's own field).
    /// </summary>
    public Func<float, float, Ground> Land
    {
        get => _land;
        set
        {
            _land = value;
            Remap();
        }
    }
    Func<float, float, Ground> _land;

    /// <summary>The world's map or size has changed: its storms are laid out and rolled again on it.</summary>
    void Remap()
    {
        _storms.Clear();
        Reread();
    }

    /// <summary>
    /// The world's base temperature today, °C: its one temperature field's mean at sea level (Planets.Gen.ClimateField.BaseC), given by
    /// whatever makes the weather of a world. The weather's own change is on top of it; a world with no map is a mild plain's.
    /// </summary>
    public float BaseC { get; }

    /// <summary>This world's own dials on its type's weights.</summary>
    public WorldWeather World { get; }

    /// <summary>The weather where the first point was at the last <see cref="Step"/>: their region's, under their part of the front.</summary>
    public Conditions Here { get; private set; }

    /// <summary>What happened during the last <see cref="Step"/>.</summary>
    public IReadOnlyList<WeatherEvent> Events => _events;

    readonly List<Segment> _segments = new();
    readonly List<Tornado> _tornadoes = new();
    Segment _calmSegment;
    Conditions _calm;
    double _calmTime = -1;
    readonly List<WeatherEvent> _events = new();
    readonly List<(HazardKind kind, Vector3 center)> _queued = new();
    readonly Rng _hazardRng;
    Rng _timelineRng;
    readonly uint _gustSeed;
    float _groundCheck;

    /// <summary>The first point at the last step: where a forced weather is forced round.</summary>
    Vector3 _observer;

    /// <summary>
    /// One interest point's own hazards (ARCHITECTURE.md 8: "only hazards near a point are simulated"): its own charge toward each
    /// kind of hit and funnel, drawn on its own numbers (the world's seed and the point's key), so one point's strikes never draw from,
    /// hold back or reset another's, and a point's hazards stay its own whoever else comes or goes. Dropped when its point goes.
    /// </summary>
    sealed class PointHazards
    {
        public Rng Rng;
        public float LightningCharge, LightningNext, DebrisCharge, DebrisNext, TornadoCharge, TornadoNext, SpoutCharge, SpoutNext = 1f, DevilCharge, DevilNext = 1f;

        public PointHazards(Rng rng)
        {
            Rng = rng;
            LightningNext = rng.Exponential();
            DebrisNext = rng.Exponential();
            TornadoNext = rng.Exponential();
        }
    }

    readonly Dictionary<ulong, PointHazards> _hazards = new();
    readonly List<ulong> _gone = new();

    /// <summary>The hazards of a point by its key (made when it first comes).</summary>
    PointHazards HazardsOf(ulong key)
    {
        if (!_hazards.TryGetValue(key, out PointHazards h))
            _hazards[key] = h = new PointHazards(new Rng(Seed ^ 0x6A09_E667_F3BC_C908UL ^ (key + 1) * 0x9E37_79B9_7F4A_7C15UL));
        return h;
    }

    /// <summary>The hazards of points not stepped this time let go.</summary>
    void DropGone(IReadOnlyList<HazardPoint> points)
    {
        _gone.Clear();
        foreach (ulong key in _hazards.Keys)
        {
            bool here = false;
            for (int i = 0; i < points.Count && !here; i++) here = points[i].Key == key;
            if (!here) _gone.Add(key);
        }
        foreach (ulong key in _gone) _hazards.Remove(key);
    }

    readonly HazardPoint[] _one = new HazardPoint[1];
    int _nextId = 1;

    /// <param name="baseC">the world's base temperature today, °C (<see cref="BaseC"/>)</param>
    public WeatherSim(WeatherData data, string archetypeId, ulong seed, WeatherKind? start = null, WorldWeather world = null, float baseC = Model.Ground.PlainC)
    {
        Data = data;
        BaseC = baseC;
        Archetype = data.Archetype(archetypeId);
        Seed = seed;
        World = world ?? WorldWeather.Neutral;
        _timelineRng = new Rng(TimelineKey(0));
        _hazardRng = new Rng(seed ^ 0xA5A5_5A5A_C3C3_3C3CUL);
        _gustSeed = (uint)Hash.Of(seed, 0x6057);

        WeatherKind kind = start ?? PickNext(null);
        float heading = _timelineRng.Range(0f, MathF.Tau);
        var settled = Conditions.FromState(data.State(kind), BaseC, heading);
        _segments.Add(new Segment
        {
            Kind = kind, FromKind = kind, Start = 0, Duration = PickDuration(data.State(kind), 0f),
            From = settled, To = settled, WindHeading = heading,
            ForecastAt = ForecastAtFor(data.State(kind), 0), WarningAt = WarningAtFor(data.State(kind), 0),
        });
        PlanFront(_segments[0]);
        EnsureTimeline(Horizon);
        Current = ConditionsAt(0);
        Here = Current;
        Reread();
    }

    /// <summary>
    /// The weather of a world with no air (a vacuum body, space): still air for ever. It answers everything any weather does,
    /// with nothing in it: no wind, cloud, rain or storm forms, and a hit asked for (<see cref="Strike"/>) never lands.
    /// </summary>
    public static WeatherSim Still(WeatherData data) => new(data);

    /// <summary>A world with no air's (<see cref="Still"/>): nothing in it ever changes.</summary>
    public bool IsStill { get; }

    WeatherSim(WeatherData data)
    {
        Data = data;
        Archetype = new Archetype { Id = "still", Name = "No air" };
        World = WorldWeather.Neutral;
        IsStill = true;
        _timelineRng = _hazardRng = new Rng(0);
        var still = Conditions.FromState(new WeatherState { Kind = WeatherKind.Clear, Name = "No air" }, 0f, 0f);
        _segments.Add(new Segment
        {
            Kind = WeatherKind.Clear, FromKind = WeatherKind.Clear, Duration = double.PositiveInfinity, From = still, To = still,
            ForecastAt = double.MaxValue, WarningAt = double.MaxValue,
        });
        Current = Here = still;
    }

    /// <summary>The timeline is always known this far ahead, so every forecast can go up on time.</summary>
    double Horizon => Data.MaxLead + 60.0;

    // ---- Ticking ----------------------------------------------------------------------

    /// <summary>
    /// Reads the weather at a time (the galaxy clock's): the timeline, the front, the cells, the dust storms and the ground are what
    /// the seed puts there then, whatever the weather was read at before. Nothing is stepped: a parked world, or the globe from orbit,
    /// reads it so.
    /// </summary>
    public void At(double now)
    {
        Time = now;
        if (IsStill) return;
        EnsureTimeline(Time + Horizon);
        Current = ConditionsAt(Time);
        Reread();
    }

    /// <summary>The weather tool's own clock: the weather read <paramref name="dt"/> on, with one point of interest the hazards happen round.</summary>
    public void Step(float dt, Vector3 observer)
    {
        _one[0] = new HazardPoint(0, observer);
        Step(dt, Time + dt, _one);
    }

    /// <summary>
    /// The weather read at <paramref name="now"/> (<see cref="At"/>), and its hazards stepped by the tick's <paramref name="dt"/>.
    /// <paramref name="points"/> are the world's interest points, in a fixed order: hits, falling debris and funnels happen round each
    /// of them, each point's own by its key (<see cref="PointHazards"/>), at the rate of the air over it. <see cref="Here"/> is the
    /// first's. With no points, nothing happens round anyone.
    /// </summary>
    public void Step(float dt, double now, IReadOnlyList<HazardPoint> points)
    {
        _events.Clear();
        Steps++;
        At(now);
        if (IsStill)
        {
            _queued.Clear(); // no air: nothing to strike from
            return;
        }
        DropGone(points);
        if (points.Count > 0) _observer = points[0].At;
        StepStrikes(dt, points);
        StepTornadoes(dt, points);
        Here = LocalAt(_observer);
    }

    // ---- Timeline ---------------------------------------------------------------------

    /// <summary>The conditions at any time on the timeline: a pure function, so tests can sample it freely.</summary>
    public Conditions ConditionsAt(double time)
    {
        Segment s = SegmentAt(time);
        return Conditions.Lerp(s.From, s.To, Blend(s, time));
    }

    public Segment SegmentAt(double time) => _segments[IndexAt(time)];

    /// <summary>The index of the segment in at a time.</summary>
    int IndexAt(double time)
    {
        int lo = 0, hi = _segments.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_segments[mid].Start <= time) lo = mid;
            else hi = mid - 1;
        }
        return lo;
    }

    static float Blend(Segment s, double time)
    {
        if (s.Transition <= 0f) return 1f;
        float t = (float)Math.Clamp((time - s.Start) / s.Transition, 0.0, 1.0);
        return t * t * (3f - 2f * t);
    }

    /// <summary>The weather that dominates right now (the incoming one once it is more than half in).</summary>
    public WeatherKind Dominant
    {
        get
        {
            Segment s = SegmentAt(Time);
            return Blend(s, Time) >= 0.5f ? s.Kind : s.FromKind;
        }
    }

    /// <summary>The weather currently blending in, and how far in it is (0..1).</summary>
    public (WeatherKind kind, float blend) Incoming
    {
        get
        {
            Segment s = SegmentAt(Time);
            return (s.Kind, Blend(s, Time));
        }
    }

    public void EnsureTimeline(double until)
    {
        while (_segments[^1].End < until)
        {
            _timelineRng = new Rng(TimelineKey(_segments.Count));
            Segment last = _segments[^1];
            WeatherKind kind = PickNext(last.Kind);
            WeatherState state = Data.State(kind);
            float heading = last.WindHeading + _timelineRng.Range(-0.9f, 0.9f);
            var to = Conditions.FromState(state, BaseC, heading);
            float transition = MathF.Max(Data.Transitions.NaturalSeconds, Conditions.RequiredSeconds(last.To, to, Data.MaxRates));
            double start = last.End;
            Add(new Segment
            {
                Kind = kind, FromKind = last.Kind, Start = start, Duration = PickDuration(state, transition),
                Transition = transition, From = last.To, To = to, WindHeading = heading,
                ForecastAt = ForecastAtFor(state, start), WarningAt = WarningAtFor(state, start),
            });
        }
    }

    /// <summary>When word of a weather starting at <paramref name="start"/> goes up: its forecast's lead ahead, and a severe one's warning's (the world's opening weather's too, for where its front is still to reach).</summary>
    static double ForecastAtFor(WeatherState state, double start) => start - state.ForecastLead;
    static double WarningAtFor(WeatherState state, double start) => state.Severe ? start - state.WarningLead : double.MaxValue;

    /// <summary>Each segment's rolls are its own, by its place in the timeline: the weather after a forced one is the same however far ahead it had been rolled.</summary>
    ulong TimelineKey(int index) => Hash.Of(Seed, 0x71E1, index);

    /// <summary>A segment onto the end of the timeline, its front planned.</summary>
    void Add(Segment s)
    {
        s.Index = _segments.Count;
        _segments.Add(s);
        PlanFront(s);
    }

    WeatherKind PickNext(WeatherKind? previous)
    {
        float total = 0f;
        foreach (var (kind, weight) in Archetype.Weights)
            if (kind != previous) total += Weight(kind, weight);
        float pick = _timelineRng.Float() * total;
        WeatherKind chosen = previous ?? WeatherKind.Clear;
        foreach (var (kind, weight) in Archetype.Weights)
        {
            if (kind == previous) continue;
            chosen = kind;
            pick -= Weight(kind, weight);
            if (pick < 0f) break;
        }
        return chosen;
    }

    /// <summary>How often a weather visits this world: its type's weight, leaned by the world's own dials.</summary>
    public float Weight(WeatherKind kind, float weight) => World.Weigh(Data.Worlds, kind, weight);

    /// <summary>A weather's share of this world's timeline, 0..1, by weight (tests, surveys).</summary>
    public float Share(WeatherKind kind)
    {
        float total = 0f, mine = 0f;
        foreach (var (k, w) in Archetype.Weights)
        {
            float x = Weight(k, w);
            total += x;
            if (k == kind) mine = x;
        }
        return total > 0f ? mine / total : 0f;
    }

    /// <summary>Every weather holds for a while after it has fully arrived.</summary>
    float PickDuration(WeatherState state, float transition) =>
        MathF.Max(_timelineRng.Range(state.DurationMin, state.DurationMax), transition + 30f);

    /// <summary>
    /// Debug: bring in a weather now. It still blends in smoothly from whatever the sky is
    /// doing at this moment (even mid-transition), but it gets no forecast lead.
    /// </summary>
    public void Force(WeatherKind kind) => Replace(kind, snap: false);

    /// <summary>Tests and screenshots: jump straight to a weather, no transition, round the first point. Every dust storm goes with the jump; a jump into one stands its own there.</summary>
    public void Snap(WeatherKind kind)
    {
        if (IsStill) return;
        _stormsCut = Time;
        Replace(kind, snap: true);
    }

    void Replace(WeatherKind kind, bool snap)
    {
        if (IsStill) return; // no air to change
        Conditions now = ConditionsAt(Time);
        WeatherKind dominant = Dominant;
        Segment current = SegmentAt(Time);
        int index = _segments.IndexOf(current);
        _segments.RemoveRange(index + 1, _segments.Count - index - 1);
        if (current.Start >= Time && _segments.Count > 1) _segments.RemoveAt(index); // replaced again this tick
        else current.Duration = Time - current.Start;

        WeatherState state = Data.State(kind);
        _timelineRng = new Rng(TimelineKey(_segments.Count));
        float heading = MathF.Atan2(now[Param.WindZ], now[Param.WindX]) + _timelineRng.Range(-0.5f, 0.5f);
        var to = Conditions.FromState(state, BaseC, heading);
        float transition = snap ? 0f : MathF.Max(Data.Transitions.MinSeconds, Conditions.RequiredSeconds(now, to, Data.MaxRates));
        var segment = new Segment
        {
            Kind = kind, FromKind = dominant, Start = Time, Duration = MathF.Max(state.DurationMax, transition + 30f),
            Transition = transition, From = snap ? to : now, To = to, WindHeading = heading, Forced = true,
            ForecastAt = Time, WarningAt = state.Severe ? Time : double.MaxValue, Anchor = Flat(_observer),
        };
        if (_segments.Count == 1 && _segments[0].Duration <= 0) _segments.Clear();
        Add(segment);
        _storms.Clear(); // the dust storms' rolls read the timeline: rolled again from it
        EnsureTimeline(Time + Horizon);
        Current = ConditionsAt(Time);
        Reread();
    }

    // ---- Regions ----------------------------------------------------------------------

    /// <summary>The land at a point (an open plain if the world has no map).</summary>
    public Ground GroundAt(Vector3 p) => Land?.Invoke(p.X, p.Z) ?? (Model.Ground.Plain with { Temperature = BaseC });

    /// <summary>The mean height of the land round a point, for what pools in low ground.</summary>
    float AroundHeight(Vector3 p)
    {
        float sum = 0f;
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.Tau / 4f + 0.4f;
            sum += Land(p.X + MathF.Cos(a) * 400f, p.Z + MathF.Sin(a) * 400f).Height;
        }
        return sum / 4f;
    }

    /// <summary>What a weather is in a region: itself where its land allows it, else what it falls back to there.</summary>
    public WeatherKind LocalKind(WeatherKind kind, Vector3 p)
    {
        if (Land == null || !Data.Regions.Fallback.TryGetValue(kind, out WeatherKind fallback)) return kind;
        Ground g = GroundAt(p);
        if (Regions.Suits(Data.Regions, kind, g, kind == WeatherKind.Fog ? AroundHeight(p) : g.Height) >= 0.5f) return kind;
        // A tornado storm is the area's danger, not one spot's: funnels that form on open land in reach
        // wander, so it is a tornado storm wherever such land lies within a few kilometres.
        if (kind == WeatherKind.Tornado)
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float a = k * MathF.Tau / 8f + ring * 0.4f;
                    Vector3 q = p + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (1500f * ring);
                    if (Regions.TornadoGround(Data.Regions, Land, q) > 0.25f) return kind;
                }
        return fallback;
    }

    /// <summary>
    /// The world's air over a point. The timeline's weather, except that a dust storm's holds only
    /// inside its storms (<see cref="InStorm"/>): everywhere else it is its fallback, wind and all.
    /// Under a front's storm it is the storm's, ahead of its edge and past its deck still the weather
    /// before it.
    /// </summary>
    Conditions AirOver(Vector3 p, out WeatherKind from, out WeatherKind to, out float blend)
    {
        Segment s = SegmentAt(Time);
        (from, to, blend) = (s.FromKind, s.Kind, Blend(s, Time));
        Conditions c = Calmed(s);
        if (FrontOver(s))
        {
            // The front's own weather behind its edge, the one before it everywhere else.
            float under = _front.Strength * _front.Under(p);
            Conditions before = _frontSegment.Start > Time ? c : Calm(_frontSegment.From, _frontSegment.FromKind);
            c = Conditions.Lerp(before, Calm(_frontSegment.To, _frontSegment.Kind), under);
            (from, to, blend) = (_frontSegment.FromKind, _frontSegment.Kind, under);
        }
        return c;
    }

    /// <summary>The timeline's air with a dust storm's taken for its fallback: the same everywhere at one moment, so worked out once a tick (every body's wind reads it every tick).</summary>
    ref readonly Conditions Calmed(Segment s)
    {
        if (s != _calmSegment || Time != _calmTime)
            (_calm, _calmSegment, _calmTime) = (Conditions.Lerp(Calm(s.From, s.FromKind), Calm(s.To, s.Kind), Blend(s, Time)), s, Time);
        return ref _calm;
    }

    /// <summary>A front's weather is over its part of the map: its own behind its edge, the one before it ahead.</summary>
    bool FrontOver(Segment now) => _front != null && _frontSegment != null && (_frontSegment == now || _frontSegment.Start > Time);

    /// <summary>Inside a dust storm, its weather over the world's, as deep as the point is in it (returned, 0 to 1): whatever the world's weather is doing there, the storm's own is the storm's.</summary>
    float InStorm(ref Conditions c, Vector3 p)
    {
        DustStorm deepest = Deepest(p, out float depth);
        if (deepest != null) c = Conditions.Lerp(c, deepest.Air, depth);
        return depth;
    }

    /// <summary>The dust storm a point is deepest in, and how deep (0 to 1); null outside every one.</summary>
    DustStorm Deepest(Vector3 p, out float depth)
    {
        depth = 0f;
        DustStorm deepest = null;
        foreach (DustStorm d in ReadStorms())
        {
            if (d.Inside(p, WorldSize) <= 0f) continue;
            float k = d.Depth(p, WorldSize, p.Y - GroundHeight(p.X, p.Z));
            if (k > depth) (depth, deepest) = (k, d);
        }
        return deepest;
    }

    /// <summary>A dust storm's settled weather as it is outside its storms: its fallback's (clear skies), on its heading.</summary>
    Conditions Calm(in Conditions c, WeatherKind kind)
    {
        if (kind != WeatherKind.DustStorm || !Data.Regions.Fallback.TryGetValue(kind, out WeatherKind fallback)) return c;
        return Conditions.FromState(Data.State(fallback), BaseC, MathF.Atan2(c[Param.WindZ], c[Param.WindX]));
    }

    /// <summary>How deep in a dust storm a point is, 0 to 1 (0 outside every one).</summary>
    public float DustDepth(Vector3 p)
    {
        Deepest(p, out float depth);
        return depth;
    }

    /// <summary>
    /// The weather at a point: the world's air (<see cref="AirOver"/>), where its land allows it (a
    /// blizzard on warm low ground is rain), then a dust storm's inside one (<see cref="InStorm"/>).
    /// Then the region has the rest of its say: the air is colder up high, rain falls as snow where it
    /// is cold enough and snow as rain where it isn't, dust lifts only off dry loose ground (or in a
    /// storm that carries it), fog pools in damp low ground, and the wind blows harder on the heights
    /// and softer in the woods.
    /// </summary>
    public Conditions LocalAt(Vector3 p)
    {
        Conditions c = AirOver(p, out WeatherKind from, out WeatherKind to, out float blend);
        if (Land == null)
        {
            InStorm(ref c, p);
            return c;
        }

        RegionRules r = Data.Regions;
        Ground g = Land(p.X, p.Z);
        float around = AroundHeight(p);
        if (from != to) c = Conditions.Lerp(Localize(c, from, g, around), Localize(c, to, g, around), blend);
        else c = Localize(c, to, g, around);
        float storm = InStorm(ref c, p);

        // Warmer and colder ground than the world's base: its field there, the cold of its height already in it.
        float temperature = c.Temperature + (g.Temperature - BaseC);
        c[Param.Temperature] = temperature;
        float snowy = 1f - Front.Smooth(r.Blizzard.SnowBelow, r.Blizzard.SnowBelow + 2f, temperature);
        float fall = c.Rain + c.Snow;
        c[Param.Snow] = fall * snowy;
        c[Param.Rain] = fall * (1f - snowy);
        c[Param.Dust] *= MathF.Max(Regions.DustGround(r, g), storm); // a storm carries its dust over firm ground too
        c[Param.GroundFog] *= 0.25f + 0.75f * Regions.FogGround(r, g, around);
        c[Param.Tornadoes] *= Regions.TornadoPoint(r, g);
        float wind = (1f + r.Wind.HighBoost * Regions.High(r, g)) * (1f - r.Wind.ForestCut * g.Forest);
        c[Param.WindX] *= wind;
        c[Param.WindZ] *= wind;
        return c;
    }

    /// <summary>A weather's conditions where its land allows it only so far: the rest is its fallback's, the wind kept.</summary>
    Conditions Localize(in Conditions c, WeatherKind kind, in Ground g, float around)
    {
        RegionRules r = Data.Regions;
        // A dust storm's land is its storms' own: they form and are fed only over dry loose ground (LatticeStorms).
        if (kind == WeatherKind.DustStorm || !r.Fallback.TryGetValue(kind, out WeatherKind fallback)) return c;
        float suits = Regions.Suits(r, kind, g, around);
        if (suits >= 1f) return c;
        float heading = MathF.Atan2(c[Param.WindZ], c[Param.WindX]);
        Conditions instead = Conditions.FromState(Data.State(fallback), BaseC, heading);
        instead[Param.WindX] = c[Param.WindX];
        instead[Param.WindZ] = c[Param.WindZ];
        instead[Param.Gustiness] = c[Param.Gustiness];
        return Conditions.Lerp(instead, c, suits);
    }

    // ---- Forecast and warnings --------------------------------------------------------

    /// <summary>Upcoming weather whose forecast has gone up, soonest first.</summary>
    public void GetForecast(List<ForecastEntry> into) => GetForecast(into, _observer);

    /// <summary>Upcoming weather whose forecast has gone up, soonest first, as it will be in the observer's region: a front's when its edge reaches them, none for a storm that passes them by.</summary>
    public void GetForecast(List<ForecastEntry> into, Vector3 observer)
    {
        into.Clear();
        foreach (Segment s in _segments)
        {
            if (!Reaches(s, observer, out double from, out _) || from <= Time || Time < Lead(s, s.ForecastAt, from)) continue;
            WeatherKind kind = LocalKind(s.Kind, observer);
            WeatherState state = Data.State(kind);
            into.Add(new ForecastEntry(kind, state.Name, from - Time, state.Severe));
        }
        into.Sort((a, b) => a.Eta.CompareTo(b.Eta));
    }

    /// <summary>When word of a weather goes up for a point it reaches at <paramref name="from"/>: its lead ahead of that (a forced one's at once).</summary>
    static double Lead(Segment s, double at, double from) => s.Forced || at == double.MaxValue ? at : from - (s.Start - at);

    /// <summary>Everything dangerous the visor should be shouting about, most urgent first.</summary>
    public void GetWarnings(List<WarningEntry> into, Vector3 observer)
    {
        into.Clear();
        foreach (Tornado t in _tornadoes)
        {
            float distance = Flat(t.Position - observer).Length();
            if (t.Kind != TornadoKind.Tornado)
            {
                // A waterspout coming in is worth a word; a dust devil is not.
                if (t.Kind == TornadoKind.Waterspout && t.Touchdown && distance < 400f)
                    into.Add(new WarningEntry(WarningLevel.Advisory, $"Waterspout {distance:F0} m {Bearing(observer, t.Position)}", 0));
                continue;
            }
            if (!t.Touchdown)
                into.Add(new WarningEntry(WarningLevel.Danger,
                    $"Funnel forming {distance:F0} m {Bearing(observer, t.Position)}, touchdown in {t.Rules.FormSeconds - t.Age:F0} s",
                    t.Rules.FormSeconds - t.Age, Sign: "tornado", From: t.Position));
            else if (!t.Dissipating || distance < 200f)
                into.Add(new WarningEntry(WarningLevel.Danger,
                    $"Tornado {distance:F0} m {Bearing(observer, t.Position)}{(t.Homing ? ", heading your way" : "")}", 0,
                    Sign: "tornado", Left: Math.Max(0, t.Rules.Lifetime - t.Age), From: t.Position));
        }

        // A dust storm in whose path the observer stands: from when it is a warning's lead away until its back has passed.
        WeatherState dust = Data.State(WeatherKind.DustStorm);
        foreach (DustStorm d in ReadStorms())
        {
            Vector2 l = d.Local(observer, WorldSize);
            if (d.Strength < 0.2f || MathF.Abs(l.Y) >= d.HalfWidth) continue;
            float edge = d.EdgeAlong(l.Y); // its outline, ahead of and behind its middle, on the observer's line
            float eta = MathF.Max(0f, (l.X - edge) / d.Speed);
            if (l.X < -edge || eta > dust.WarningLead) continue;
            into.Add(new WarningEntry(WarningLevel.Warning, dust.Warning, eta, WeatherKind.DustStorm, Time + eta,
                Sign: SignOf(WeatherKind.DustStorm), Left: (MathF.Min(l.X, edge) + edge) / d.Speed, From: NearCopy(d.Position, observer)));
        }

        foreach (Segment s in _segments)
        {
            // A front's weather is warned for when its edge reaches the observer; one passing them by is not.
            if (!Reaches(s, observer, out double from, out double until)) continue;
            // A dust storm weather is warned while it is coming; once it is in, its storms warn for themselves, where they are.
            if (Time < Lead(s, s.WarningAt, from) || Time >= until || (s.Kind == WeatherKind.DustStorm && Time >= s.Start)) continue;
            // As it will be here: a tornado storm over the mountains is a lightning storm, a blizzard on warm low ground no blizzard.
            WeatherKind kind = LocalKind(s.Kind, observer);
            // Only a real hazard warns, and by its own sign: clear skies, clouds and fog never do.
            if (SignOf(kind) == null) continue;
            WeatherState state = Data.State(kind);
            double eta = from - Time;
            string text = eta > 0 ? $"{state.Name} in {Clock(eta)}. {state.Warning}" : state.Warning;
            // Weather comes in on the wind: from upwind of the observer.
            var upwind = new Vector3(-MathF.Cos(s.WindHeading), 0f, -MathF.Sin(s.WindHeading));
            into.Add(new WarningEntry(WarningLevel.Warning, text, Math.Max(0, eta), kind, from,
                Sign: SignOf(kind), Left: Math.Max(0, until - Math.Max(Time, from)), From: observer + upwind * 2000f));
        }
    }

    /// <summary>
    /// The sign a weather is warned with (the names of the game's sign set), or null for weather that is
    /// no danger on foot and so never warns: clear skies, clouds and fog. There is no generic sign to fall
    /// back on: a hazard without a sign of its own gets one drawn.
    /// </summary>
    public static string SignOf(WeatherKind kind) => kind switch
    {
        WeatherKind.Tornado => "tornado",
        WeatherKind.Thunderstorm => "storm",
        WeatherKind.Hurricane => "high_wind",
        WeatherKind.DustStorm => "dust_storm",
        WeatherKind.Blizzard or WeatherKind.Snow => "extreme_cold",
        WeatherKind.FireStorm => "fire",
        WeatherKind.Monsoon or WeatherKind.Rain => "flood",
        _ => null, // Clear, Clouds, Fog
    };

    // ---- Fronts ---------------------------------------------------------------------

    /// <summary>How long a front takes to grow as it comes into sight, and to fade once its weather has gone, seconds.</summary>
    const float FrontGrowSeconds = 40f, FrontFadeSeconds = 90f;

    /// <summary>Copies of a front stand at least this far apart across the world, metres: room for its storm and the open air ahead of it.</summary>
    const float MinFrontSpacing = 5500f;

    /// <summary>A front advances a little slower than its storm's wind, m/s.</summary>
    static float FrontSpeed(float wind) => MathF.Max(7f, wind * 0.9f);

    /// <summary>Whether a weather comes on a front: thunderstorms and tornado storms on a storm's line.</summary>
    static bool FrontOf(in Conditions to) => to.Cellular > 0.3f && (to.LightningPerMinute >= 1f || to.TornadoesPerMinute > 0.05f);

    /// <summary>The weather in at a time, or the next one due within <paramref name="ahead"/> seconds of it, that comes on a front; null for none.</summary>
    Segment Due(double at, float ahead)
    {
        EnsureTimeline(at + ahead);
        for (int i = IndexAt(at); i < _segments.Count && _segments[i].Start <= at + ahead; i++)
            if (_segments[i].End > at && FrontOf(_segments[i].To)) return _segments[i];
        return null;
    }

    /// <summary>The rain falling at a point: its region's, as much of it as its cells' share lets through there.</summary>
    public float RainAt(Vector3 p)
    {
        Conditions c = Land == null && _frontSegment == null ? Current : LocalAt(p);
        return c.Rain * (1f - c.Cellular * (1f - CellCover(p)));
    }

    /// <summary>Where a point's next bolt aims: near it if a cell hangs over it (or none is within a cell's range of it), else out of the nearest cell.</summary>
    Vector3 StrikeSpot(Vector3 observer, Rng rng)
    {
        StormCell cell = NearestCell(observer);
        // Under a storm (a cell's tower or the deck behind a front's edge), strikes come down round you.
        if (cell == null || CellCover(observer) > 0.2f || DustStorm.Apart(cell.Position, observer, WorldSize).Length() > Data.Cells.Range)
            return observer + RandomOffset(rng, Data.Lightning.StrikeOffset);
        return NearCopy(cell.Position, observer) + RandomOffset(rng, cell.Radius * 0.6f);
    }

    // ---- Hits: lightning and falling debris -------------------------------------------

    /// <summary>Each hit lands the moment it is rolled, round each point by its own charge: no build-up, no warning, just the event.</summary>
    void StepStrikes(float dt, IReadOnlyList<HazardPoint> points)
    {
        for (int i = 0; i < points.Count; i++) // indexed: no enumerator boxed every tick
        {
            HazardPoint p = points[i];
            PointHazards h = HazardsOf(p.Key);
            Conditions c = Over(p.At);
            if (Accumulate(ref h.LightningCharge, ref h.LightningNext, c.LightningPerMinute, dt, h.Rng))
                Hit(HazardKind.Lightning, StrikeSpot(p.At, h.Rng));
            if (Accumulate(ref h.DebrisCharge, ref h.DebrisNext, c.DebrisPerMinute, dt, h.Rng))
                Hit(HazardKind.Debris, p.At + RandomOffset(h.Rng, Data.Debris.StrikeOffset));
        }
        foreach (var (kind, center) in _queued) Hit(kind, center);
        _queued.Clear();
    }

    /// <summary>Random events at a varying rate: charge builds with the rate and fires at an exponential threshold.</summary>
    static bool Accumulate(ref float charge, ref float next, float perMinute, float dt, Rng rng)
    {
        if (perMinute <= 0.001f) return false;
        charge += perMinute / 60f * dt;
        if (charge < next) return false;
        charge = 0f;
        next = rng.Exponential();
        return true;
    }

    Vector3 RandomOffset(float radius) => RandomOffset(_hazardRng, radius);

    static Vector3 RandomOffset(Rng rng, float radius)
    {
        float angle = rng.Range(0f, MathF.Tau);
        float distance = MathF.Sqrt(rng.Float()) * radius;
        return new Vector3(MathF.Cos(angle) * distance, 0f, MathF.Sin(angle) * distance);
    }

    /// <summary>Tests, screenshots and debug keys: a hit aimed at <paramref name="center"/> lands on the next <see cref="Step"/>, with no lead-up.</summary>
    public void Strike(HazardKind kind, Vector3 center) => _queued.Add((kind, center));

    /// <summary>Lands a hit: lightning goes to the highest point within its radius.</summary>
    void Hit(HazardKind kind, Vector3 center)
    {
        StrikeRules rules = kind == HazardKind.Lightning ? Data.Lightning : Data.Debris;
        var (point, target) = HighestPoint(Flat(center), kind == HazardKind.Lightning ? rules.Radius : 0f);
        _events.Add(new WeatherEvent(kind == HazardKind.Lightning ? WeatherEventKind.LightningStrike : WeatherEventKind.DebrisImpact,
            _nextId++, point, target, rules.Damage, rules.DamageRadius));
    }

    /// <summary>The highest strike point within <paramref name="radius"/> (horizontally) of a spot, or the ground there.</summary>
    public (Vector3 point, StrikePoint target) HighestPoint(Vector3 center, float radius)
    {
        var best = new Vector3(center.X, GroundHeight(center.X, center.Z), center.Z);
        StrikePoint bestPoint = null;
        foreach (StrikePoint p in StrikePoints)
        {
            float dx = p.Position.X - center.X, dz = p.Position.Z - center.Z;
            if (dx * dx + dz * dz > radius * radius || p.Position.Y <= best.Y) continue;
            best = p.Position;
            bestPoint = p;
        }
        return (best, bestPoint);
    }

    // ---- Tornadoes --------------------------------------------------------------------

    void StepTornadoes(float dt, IReadOnlyList<HazardPoint> points)
    {
        TornadoRules rules = Data.Tornado;
        for (int i = 0; i < points.Count; i++) // indexed: no enumerator boxed every tick
        {
            HazardPoint p = points[i];
            PointHazards h = HazardsOf(p.Key);
            int active = 0;
            foreach (Tornado t in _tornadoes) if (!t.Dissipating && t.Kind == TornadoKind.Tornado) active++;
            Conditions c = Over(p.At);
            if (OpenWater != null) StepSpouts(dt, p.At, h, c);
            if (Land != null) StepDevils(dt, p.At, h, c);
            if (Accumulate(ref h.TornadoCharge, ref h.TornadoNext, c.TornadoesPerMinute, dt, h.Rng) && active < rules.MaxActive)
                TryTornado(p.At, h.Rng);
        }

        bool stormGone = Current.TornadoesPerMinute < 0.05f;
        _groundCheck -= dt;
        bool look = _groundCheck <= 0f;
        if (look) _groundCheck = 0.5f;
        for (int i = _tornadoes.Count - 1; i >= 0; i--)
        {
            Tornado t = _tornadoes[i];
            bool wasDown = t.Touchdown;
            if (stormGone && !t.Homing && !t.Kept && t.Kind == TornadoKind.Tornado) t.Dissipate();
            if (t.Kind == TornadoKind.Waterspout)
            {
                SpoutFate(t);
                if (t.Storm && Current.LightningPerMinute < 0.1f && Current.TornadoesPerMinute < 0.05f) t.Dissipate();
            }
            t.Step(dt, NearestTo(t.Position, points), GroundHeight);
            if (look) GroundFate(t, 0.5f);
            if (t.Touchdown && !wasDown)
                _events.Add(new WeatherEvent(WeatherEventKind.TornadoTouchdown, t.Id, t.Position, null, 0f, 0f));
            if (!t.Done) continue;
            _events.Add(new WeatherEvent(WeatherEventKind.TornadoGone, t.Id, t.Position, null, 0f, 0f));
            _tornadoes.RemoveAt(i);
        }
    }

    /// <summary>The air over a point that its hazards come out of: the world's over it (<see cref="AirOver"/>), a dust storm's inside one.</summary>
    Conditions Over(Vector3 p)
    {
        Conditions c = AirOver(p, out _, out _, out _);
        InStorm(ref c, p);
        return c;
    }

    /// <summary>The point nearest a spot (flat), or the last observer with none: what a funnel bears on.</summary>
    Vector3 NearestTo(Vector3 at, IReadOnlyList<HazardPoint> points)
    {
        Vector3 best = _observer;
        float nearest = float.MaxValue;
        for (int i = 0; i < points.Count; i++) // indexed: no enumerator boxed every tick
        {
            HazardPoint p = points[i];
            float d = Flat(p.At - at).LengthSquared();
            if (d < nearest) (nearest, best) = (d, p.At);
        }
        return best;
    }

    /// <summary>
    /// A storm lets a funnel down: only from one of its strong cells, never within the rule's distance
    /// of the player, and only where the region allows it (broad open flat or rolling land in warm
    /// humid air; rarely over dense forest; never over high mountains). Over open water the same cell
    /// lets down waterspouts instead. Where no cell has such ground under it, none forms.
    /// </summary>
    void TryTornado(Vector3 observer, Rng rng)
    {
        TornadoGround rules = Data.Regions.Tornado;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            StormCell cell = null;
            int strong = 0;
            foreach (StormCell c in ReadCells())
                if (c.Strength >= rules.MinCell && DustStorm.Apart(c.Position, observer, WorldSize).Length() < Data.Cells.Range * 0.8f && rng.Float() * ++strong < 1f) cell = c;
            if (cell == null) return;
            Vector3 at = NearCopy(cell.Position, observer) + RandomOffset(rng, cell.Radius * 0.55f);
            if (Flat(at - observer).Length() < rules.MinDistance) continue;
            if (OpenWater != null && OpenWater(at.X, at.Z))
            {
                if (SpoutGroups() < 2) SpawnSpouts(at, storm: true);
                return;
            }
            if (rng.Float() >= Regions.TornadoGround(Data.Regions, Land, at)) continue;
            // Natural tornadoes do not chase the player: a random heading, no homing, a slow wander.
            Tornado born = SpawnTornado(at, observer, Roll(Current.WindSpeed));
            born.Homing = false;
            born.SetHeading(_hazardRng.Range(0f, MathF.Tau));
            born.WanderRate = 0.12f;
            return;
        }
    }

    /// <summary>
    /// A tornado's own speed, life and shape, from its storm's wind: ground speed rolled up to the
    /// 60 km/h cap; its life falls as its speed rises (a fast one brief, a slow meandering one lingering
    /// longest); and its shape leans by its speed (fast ones ropes and cones, slow ones wide wedges).
    /// </summary>
    public (TornadoRules rules, TornadoShapeRules shape) Roll(float stormWind)
    {
        TornadoRules b = Data.Tornado;
        float speed = Math.Clamp(MathF.Max(stormWind, 4f) * _hazardRng.Range(b.SteerMin, b.SteerMax), b.SpeedMin, b.SpeedMax);
        float fast = (speed - b.SpeedMin) / (b.SpeedMax - b.SpeedMin);
        float life = (b.LifeSlow + (b.LifeFast - b.LifeSlow) * fast) * (1f + _hazardRng.Range(-b.LifeJitter, b.LifeJitter));
        float total = 0f;
        foreach (TornadoShapeRules s in b.Shapes) total += ShapeOdds(s, fast);
        float pick = _hazardRng.Float() * total;
        TornadoShapeRules shape = b.Shapes[^1];
        foreach (TornadoShapeRules s in b.Shapes)
        {
            pick -= ShapeOdds(s, fast);
            if (pick < 0f) { shape = s; break; }
        }
        return (b.Shaped(shape, speed, life), shape);
    }

    static float ShapeOdds(TornadoShapeRules s, float fast)
    {
        float d = (fast - s.Speed) / MathF.Max(s.Spread, 0.01f);
        return s.Weight * MathF.Exp(-d * d);
    }

    /// <summary>Starts a tornado of a rolled shape and speed forming at <paramref name="at"/> (see <see cref="Roll"/>).</summary>
    public Tornado SpawnTornado(Vector3 at, Vector3 homeOn, (TornadoRules rules, TornadoShapeRules shape) rolled)
    {
        Tornado t = SpawnTornado(at, homeOn, rolled.rules);
        Shape(t, rolled.shape);
        return t;
    }

    void Shape(Tornado t, TornadoShapeRules shape)
    {
        t.Shape = shape.Shape;
        t.Look = _hazardRng.Range(shape.LookMin, shape.LookMax);
        t.Smooth = _hazardRng.Float() < shape.Smooth;
    }

    /// <summary>
    /// What the ground does to a whirl as it wanders (every half second): a tornado that wanders onto
    /// ground it can't stand on (high mountains, steep ground) ropes out; over dense forest it weakens
    /// and soon ropes out too; onto open water a strong one goes on as a waterspout, a weak one falls
    /// apart. A dust devil dies off dry loose ground or under cloud.
    /// </summary>
    void GroundFate(Tornado t, float dt)
    {
        if (!t.Touchdown || t.Dissipating || t.Homing || t.Kept) return;
        if (t.Kind == TornadoKind.DustDevil)
        {
            if (Land == null) return;
            Ground d = GroundAt(t.Position);
            if (Regions.DustGround(Data.Regions, d) < 0.3f || CellCover(t.Position) > 0.05f || Current.CloudCover > Data.Regions.Dust.DevilCloud * 1.3f
                || !Regions.Stands(Data.Regions, Land, t.Position)) t.Dissipate();
            else Deflect(t);
            return;
        }
        if (t.Kind != TornadoKind.Tornado) return;
        if (OpenWater != null && OpenWater(t.Position.X, t.Position.Z))
        {
            if (t.Strength > 0.7f && _hazardRng.Float() < 0.5f)
            {
                t.Kind = TornadoKind.Waterspout;
                t.Ashore = false;
            }
            else t.Dissipate();
            return;
        }
        if (Land == null) return;
        RegionRules r = Data.Regions;
        Ground g = GroundAt(t.Position);
        if (Regions.Barred(r, g) || !Regions.Stands(r, Land, t.Position)) t.Dissipate();
        else if (Deflect(t)) { }
        else if (g.Forest >= r.Tornado.DenseForest && _hazardRng.Float() < 0.25f * dt) t.Dissipate();
    }

    /// <summary>
    /// Ground rising sharply ahead of a moving whirl (a mesa wall, a steep hill) turns it aside to the lower
    /// way, or breaks it up if both are as steep. Returns whether it was turned or broken.
    /// </summary>
    bool Deflect(Tornado t)
    {
        if (Land == null) return false;
        RegionRules r = Data.Regions;
        if (Regions.RiseAhead(r, Land, t.Position, t.Heading) <= r.AheadRise) return false;
        float left = Regions.RiseAhead(r, Land, t.Position, t.Heading - 0.9f), right = Regions.RiseAhead(r, Land, t.Position, t.Heading + 0.9f);
        if (MathF.Min(left, right) > r.AheadRise * 0.6f || t.Homing) t.Dissipate();
        else t.SetHeading(t.Heading + (left < right ? -0.9f : 0.9f));
        return true;
    }

    // ---- Dust devils --------------------------------------------------------------------

    /// <summary>
    /// Dust devils: fair-weather whirls off hot dry loose ground on clear calm days, never under
    /// cloud and never on top of the player. Short, small and mostly harmless.
    /// </summary>
    void StepDevils(float dt, Vector3 observer, PointHazards h, in Conditions c)
    {
        DustGround rules = Data.Regions.Dust;
        float fair = c.Rain < 0.02f && c.Snow < 0.02f && c.CloudCover < rules.DevilCloud ? Front.Smooth(rules.DevilWind, rules.DevilWind * 0.4f, c.WindSpeed) : 0f;
        if (!Accumulate(ref h.DevilCharge, ref h.DevilNext, fair * rules.DevilsPerMinute, dt, h.Rng)) return;
        int devils = 0;
        foreach (Tornado t in _tornadoes) if (t.Kind == TornadoKind.DustDevil) devils++;
        if (devils >= 3) return;
        for (int k = 0; k < 8; k++)
        {
            Vector3 p = observer + RandomOffset(h.Rng, 900f);
            if (Flat(p - observer).Length() < 120f || CellCover(p) > 0.02f || (OpenWater?.Invoke(p.X, p.Z) ?? false)) continue;
            Ground g = GroundAt(p);
            if (Regions.DustGround(Data.Regions, g) < 0.6f || g.Temperature < rules.DevilC || !Regions.Stands(Data.Regions, Land, p)) continue;
            SpawnDevil(p);
            return;
        }
    }

    /// <summary>A dust devil at a point (natural ones from <see cref="StepDevils"/>; tests and screenshots).</summary>
    public Tornado SpawnDevil(Vector3 at)
    {
        TornadoRules rules = Data.Tornado.Scaled(0.3f, 0.12f, 0.35f, 3f, _hazardRng.Range(20f, 70f), 6f);
        rules.Speed = _hazardRng.Range(1f, 4f);
        var devil = new Tornado(_nextId++, rules, new Vector3(at.X, GroundHeight(at.X, at.Z), at.Z), _hazardRng.Range(0f, MathF.Tau), homing: false, _hazardRng.Range(0f, MathF.Tau))
        {
            Kind = TornadoKind.DustDevil, Storm = false, Height = _hazardRng.Range(15f, 120f), WanderRate = 0.3f,
        };
        _tornadoes.Add(devil);
        _events.Add(new WeatherEvent(WeatherEventKind.TornadoForming, devil.Id, devil.Position, null, 0f, 0f));
        return devil;
    }

    // ---- Waterspouts --------------------------------------------------------------------

    /// <summary>
    /// Waterspouts form only over open water: under growing cumulus on warm fair days with little wind
    /// (short, mostly harmless), or out of a storm's cells. Two to four hang from one base at different
    /// stages, some never reaching the water.
    /// </summary>
    void StepSpouts(float dt, Vector3 observer, PointHazards h, in Conditions c)
    {
        float fair = c.Rain < 0.05f && c.LightningPerMinute < 0.1f && c.CloudCover > 0.25f && c.CloudCover < 0.85f
            ? Front.Smooth(12f, 26f, c.Temperature) * Front.Smooth(11f, 4f, c.WindSpeed) : 0f;
        float stormy = MathF.Min(1f, c.LightningPerMinute / 4f) * c.Cellular;
        if (!Accumulate(ref h.SpoutCharge, ref h.SpoutNext, fair * 0.3f + stormy * 0.35f, dt, h.Rng)) return;
        if (SpoutGroups() >= 2) return;
        if (stormy > fair)
            foreach (StormCell cell in ReadCells())
            {
                if (cell.Strength < 0.6f || DustStorm.Apart(cell.Position, observer, WorldSize).Length() > Data.Cells.Range) continue;
                Vector3 p = NearCopy(cell.Position, observer) + RandomOffset(h.Rng, cell.Radius * 0.5f);
                if (OpenWater(p.X, p.Z)) { SpawnSpouts(p, storm: true); return; }
            }
        if (fair <= 0f) return;
        for (int k = 0; k < 12; k++)
        {
            Vector3 p = observer + RandomOffset(h.Rng, 1800f);
            if (Flat(p - observer).Length() > 250f && OpenWater(p.X, p.Z)) { SpawnSpouts(p, storm: false); return; }
        }
    }

    /// <summary>How many bases have spouts hanging from them now.</summary>
    int SpoutGroups()
    {
        int n = 0;
        for (int i = 0; i < _tornadoes.Count; i++)
        {
            Tornado t = _tornadoes[i];
            if (t.Kind != TornadoKind.Waterspout) continue;
            bool first = true;
            for (int j = 0; j < i && first; j++) first = !(_tornadoes[j].Kind == TornadoKind.Waterspout && _tornadoes[j].Group == t.Group);
            if (first) n++;
        }
        return n;
    }

    /// <summary>
    /// Two to four spouts from one base, coming down at different times, a few stopping short of the
    /// water. A storm's base is its funnel's tower; a fair day's is the cumulus they grow under.
    /// </summary>
    public IReadOnlyList<Tornado> SpawnSpouts(Vector3 at, bool storm)
    {
        var made = new List<Tornado>();
        int n = 2 + Math.Min(2, (int)(_hazardRng.Float() * 3f));
        int group = _nextId++;
        Vector2 wind = Current.Wind;
        float heading = wind.LengthSquared() > 0.01f ? MathF.Atan2(wind.Y, wind.X) : _hazardRng.Range(0f, MathF.Tau);
        for (int k = 0; k < n; k++)
        {
            Vector3 p = k == 0 ? at : at + RandomOffset(storm ? 260f : 170f);
            if (OpenWater != null && !OpenWater(p.X, p.Z)) p = at;
            float life = storm ? _hazardRng.Range(70f, 160f) : _hazardRng.Range(45f, 110f);
            TornadoRules rules = storm ? Data.Tornado.Scaled(0.7f, 0.5f, 0.6f, 18f, life, 14f) : Data.Tornado.Scaled(0.35f, 0.15f, 0.45f, 22f, life, 16f);
            rules.Speed = MathF.Max(1f, Current.WindSpeed * 0.25f);
            var spout = new Tornado(_nextId++, rules, new Vector3(p.X, GroundHeight(p.X, p.Z), p.Z), heading, homing: false, _hazardRng.Range(0f, MathF.Tau))
            {
                Kind = TornadoKind.Waterspout, Group = group, Storm = storm,
                Reach = k > 0 && _hazardRng.Float() < 0.45f ? _hazardRng.Range(0.3f, 0.75f) : 1f,
                WanderRate = 0.1f,
            };
            spout.Delay(k == 0 ? 0f : _hazardRng.Range(4f, 30f));
            _tornadoes.Add(spout);
            made.Add(spout);
            _events.Add(new WeatherEvent(WeatherEventKind.TornadoForming, spout.Id, spout.Position, null, 0f, 0f));
        }
        return made;
    }

    /// <summary>A spout that drifts ashore decays, unless a storm's strong one goes on over the land as a tornado.</summary>
    void SpoutFate(Tornado t)
    {
        if (t.Ashore || !t.Touchdown || OpenWater == null || OpenWater(t.Position.X, t.Position.Z)) return;
        t.Ashore = true;
        // Only onto land a tornado could stand on.
        bool land = Land == null || Regions.TornadoPoint(Data.Regions, GroundAt(t.Position)) > 0.2f;
        if (land && t.Storm && t.Strength > 0.6f && t.Reach >= 1f && _hazardRng.Float() < 0.35f)
        {
            t.Kind = TornadoKind.Tornado;
            var (rules, shape) = Roll(Current.WindSpeed);
            rules.Lifetime = MathF.Min(rules.Lifetime, t.Lifetime);
            t.Rules = rules;
            Shape(t, shape);
        }
        else t.Dissipate();
    }

    /// <summary>Starts a tornado forming at <paramref name="at"/>, heading for <paramref name="homeOn"/>.</summary>
    public Tornado SpawnTornado(Vector3 at, Vector3 homeOn) => SpawnTornado(at, homeOn, Data.Tornado);

    /// <summary>Starts a tornado with these rules forming at <paramref name="at"/>, heading for <paramref name="homeOn"/>.</summary>
    public Tornado SpawnTornado(Vector3 at, Vector3 homeOn, TornadoRules rules)
    {
        float heading = MathF.Atan2(homeOn.Z - at.Z, homeOn.X - at.X);
        at = new Vector3(at.X, GroundHeight(at.X, at.Z), at.Z);
        var tornado = new Tornado(_nextId++, rules, at, heading, homing: true, _hazardRng.Range(0f, MathF.Tau));
        _tornadoes.Add(tornado);
        _events.Add(new WeatherEvent(WeatherEventKind.TornadoForming, tornado.Id, at, null, 0f, 0f));
        return tornado;
    }

    /// <summary>Removes every tornado at once (tests, screenshots).</summary>
    public void ClearTornadoes() => _tornadoes.Clear();

    /// <summary>Calls off every strike asked for and not yet landed (tests, screenshots).</summary>
    public void ClearHazards() => _queued.Clear();

    // ---- Wind -------------------------------------------------------------------------

    /// <summary>
    /// The wind at a place, m/s: the mean wind plus gusts. Gust fronts travel downwind at the
    /// wind's own speed, so a gust visibly sweeps across the grass before it hits you.
    /// </summary>
    public Vector3 WindAt(Vector3 position)
    {
        (Vector2 air, float gustiness) = WindAir(position);
        Vector2 mean = RegionWind(air, position);
        float speed = mean.Length();
        if (speed < 0.01f) return Vector3.Zero;
        Vector2 dir = mean / speed;
        float along = position.X * dir.X + position.Z * dir.Y;
        float phase = ((float)Time * speed - along) / 80f;
        float gust = gustiness * (0.55f * Noise.Value1D(phase, _gustSeed) + 0.25f * Noise.Value1D(phase * 2.7f + 31f, _gustSeed));
        float veer = gustiness * 0.2f * Noise.Value1D(phase * 0.5f + 77f, _gustSeed);
        Vector2 wind = dir.Rotated(veer) * speed * MathF.Max(0.1f, 1f + gust);
        return new Vector3(wind.X, 0f, wind.Y);
    }

    /// <summary>The mean wind at a place, m/s: its part of the front's (the storm's behind the edge), a dust storm's inside it, harder on the heights, softer in the woods.</summary>
    public Vector2 MeanWindAt(Vector3 p) => RegionWind(WindAir(p).wind, p);

    /// <summary>The wind and its gustiness at a point: the world's, and a dust storm's inside one. With no front over the map it is the air worked out once a tick, and a look for storms.</summary>
    (Vector2 wind, float gust) WindAir(Vector3 p)
    {
        Segment s = SegmentAt(Time);
        Vector2 wind;
        float gust;
        if (FrontOver(s))
        {
            Conditions air = AirOver(p, out _, out _, out _);
            (wind, gust) = (air.Wind, air.Gustiness);
        }
        else
        {
            ref readonly Conditions calm = ref Calmed(s);
            (wind, gust) = (calm.Wind, calm.Gustiness);
        }
        if (Deepest(p, out float depth) is not { } d) return (wind, gust);
        return (wind.Lerp(d.Air.Wind, depth), gust + (d.Air.Gustiness - gust) * depth);
    }

    Vector2 RegionWind(Vector2 mean, Vector3 p)
    {
        if (Land == null) return mean;
        RegionRules r = Data.Regions;
        Ground g = Land(p.X, p.Z);
        return mean * (1f + r.Wind.HighBoost * Regions.High(r, g)) * (1f - r.Wind.ForestCut * g.Forest);
    }

    // ---- Helpers ----------------------------------------------------------------------

    static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    /// <summary>Compass direction from one point to another; -Z is north.</summary>
    public static string Bearing(Vector3 from, Vector3 to)
    {
        float angle = MathF.Atan2(to.X - from.X, -(to.Z - from.Z)); // 0 = north, clockwise
        string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        int i = (int)MathF.Round(angle / (MathF.Tau / 8f));
        return names[((i % 8) + 8) % 8];
    }

    public static string Clock(double seconds)
    {
        int s = (int)Math.Ceiling(Math.Max(0, seconds));
        return $"{s / 60}:{s % 60:D2}";
    }
}
