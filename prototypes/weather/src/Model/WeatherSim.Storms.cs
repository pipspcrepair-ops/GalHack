using System;
using System.Collections.Generic;
using Godot;

namespace Weather.Model;

/// <summary>
/// The world's large-scale weather as a function of its seed and the galaxy clock (ARCHITECTURE.md 8: "Fronts and storm cells
/// are a pure function of seed and galaxy clock, like the timetable, so a viewer in orbit and a world's catch-up read the same
/// storms"): its front, its storm cells, its dust storms and what lies on the ground, read at <see cref="Time"/>. Nothing here is
/// stepped: a world that ran, one parked and come back to, and the globe from orbit read the same at the same clock. A test's or
/// the debug keys' storm (<see cref="StartFront"/>, <see cref="AddCell"/>, <see cref="AddDustStorm"/>, a forced weather) is an
/// input put in at a time and read by the same rules.
/// </summary>
public sealed partial class WeatherSim
{
    /// <summary>A world with no map is measured on a square this wide round its origin (the weather tool's open field).</summary>
    const float OpenField = 40000f;

    /// <summary>The area the world's storms are laid out over: the world, or the open field round the origin.</summary>
    Vector2 Span => WorldSize.X > 0f && WorldSize.Y > 0f ? WorldSize : new Vector2(OpenField, OpenField);
    Vector2 SpanFrom => WorldSize.X > 0f && WorldSize.Y > 0f ? Vector2.Zero : new Vector2(-OpenField, -OpenField) * 0.5f;

    /// <summary>A point on the world's own map (a wrapping world's first copy), on the XZ plane.</summary>
    Vector3 Canon(Vector3 p) => WorldSize.X > 0f && WorldSize.Y > 0f
        ? new Vector3(p.X - WorldSize.X * MathF.Floor(p.X / WorldSize.X), 0f, p.Z - WorldSize.Y * MathF.Floor(p.Z / WorldSize.Y))
        : Flat(p);

    /// <summary>The copy of a map point nearest a place, on the XZ plane.</summary>
    Vector3 NearCopy(Vector3 x, Vector3 near)
    {
        Vector2 d = DustStorm.Apart(x, near, WorldSize);
        return new Vector3(near.X + d.X, 0f, near.Z + d.Y);
    }

    /// <summary>The squares a lattice of this side lays over the world, whole to it: how many each way, their size, their corner.</summary>
    (int nx, int nz, Vector2 size) Squares(float side)
    {
        Vector2 span = Span;
        int nx = Math.Max(1, (int)MathF.Round(span.X / side)), nz = Math.Max(1, (int)MathF.Round(span.Y / side));
        return (nx, nz, new Vector2(span.X / nx, span.Y / nz));
    }

    static float Clamp01(double x) => (float)Math.Clamp(x, 0.0, 1.0);

    // ---- Edits: what a test or a debug key put in --------------------------------------------------

    /// <summary>A storm placed at a time (tests, screenshots): it goes on by the same rules from there.</summary>
    readonly record struct Placed<T>(T Thing, Vector3 At, double Since, Vector2 Drift, float Strength);

    readonly List<Placed<StormCell>> _placedCells = new();
    readonly List<Placed<DustStorm>> _placedStorms = new();
    (Front front, Segment weather)? _placedFront;

    /// <summary>Cells, fronts and dust storms born before these times are gone (<see cref="ClearCells"/>, <see cref="ClearFront"/>, <see cref="ClearDustStorms"/> or a jump).</summary>
    double _cellsCut = double.NegativeInfinity, _frontCut = double.NegativeInfinity, _stormsCut = double.NegativeInfinity;

    /// <summary>The reads at <see cref="Time"/> are out of date (an edit, or a new time).</summary>
    void Reread()
    {
        _cellsAt = _stormsAt = double.NaN;
        ReadFront();
    }

    // ---- The front ------------------------------------------------------------------------------------

    /// <summary>How far ahead of a front's weather its front may come into the sky, s: in sight at the slowest a front goes, and its weather half in.</summary>
    double FrontLead => Data.Cells.FrontSight / 7f + 600.0;

    /// <summary>A jump straight into a front's weather puts you this far behind its edge, metres, and never past the middle of its deck: a small world's front is narrow.</summary>
    static float JumpedPast(Front f) => MathF.Min(1500f, f.Depth * DeckShare * 0.5f);

    /// <summary>How much of a front's depth its deck is, from its edge back: under it, its weather holds.</summary>
    const float DeckShare = 0.75f;

    /// <summary>Its front ids stand clear of the hazards' counted ones.</summary>
    const int FrontIds = 1 << 24;

    Front _front;
    Segment _frontSegment;

    static bool Snapped(Segment s) => s.Forced && s.Transition <= 0f;

    /// <summary>
    /// When a segment's front comes into the sky, as it is rolled: a front weather's comes in sight (<see cref="CellRules.FrontSight"/>
    /// at its speed) before its weather is half in, but never before the last front has faded, nor over a forced weather (a jump holds
    /// the whole world while it lasts); a forced one's at once. A front weather that follows another carries on under its front.
    /// </summary>
    void PlanFront(Segment s)
    {
        if (!FrontOf(s.To)) return;
        Segment before = s.Index > 0 ? _segments[s.Index - 1] : null;
        if (!s.Forced && before != null && !double.IsNaN(before.FrontFrom))
        {
            (s.FrontFrom, s.FrontRun) = (before.FrontFrom, before.FrontRun ?? before);
            return;
        }
        if (s.Forced)
        {
            s.FrontFrom = s.Start;
            return;
        }
        double from = s.Start + s.Transition * 0.5 - Data.Cells.FrontSight / FrontSpeed(s.To.WindSpeed);
        for (int i = s.Index - 1; i >= 0; i--)
        {
            Segment b = _segments[i];
            if (!double.IsNaN(b.FrontFrom)) from = Math.Max(from, b.End + FrontFadeSeconds);
            else if (b.Forced) from = Math.Max(from, b.End);
            else continue;
            break;
        }
        s.FrontFrom = from;
    }

    /// <summary>
    /// A front weather's front, its shape fixed from the seed and the segment: its line on the world's lattice, its edge passing a point
    /// of the map (where it was forced, for a forced one) as its weather is half in (a jump's: already <see cref="JumpedPast"/> past).
    /// </summary>
    Front ShapeOf(Segment s)
    {
        if (s.FrontRun != null) return ShapeOf(s.FrontRun);
        if (s.FrontShape != null && s.FrontSpan == WorldSize) return s.FrontShape;
        var rng = new Rng(Hash.Of(Seed, 0xF50E7, s.Index));
        Vector2 span = Span, from = SpanFrom;
        Vector3 anchor = s.Anchor ?? new Vector3(from.X + rng.Float() * span.X, 0f, from.Y + rng.Float() * span.Y);
        float speed = FrontSpeed(s.To.WindSpeed);
        Front f = MakeFront(anchor, 0f, s.To.Wind, speed, rng, FrontIds + s.Index);
        f.Origin = f.Centre;
        f.Since = s.Start + s.Transition * 0.5 - (Snapped(s) ? JumpedPast(f) / speed : 0f);
        (s.FrontShape, s.FrontSpan) = (f, WorldSize);
        return f;
    }

    /// <summary>
    /// The front in the sky at <see cref="Time"/>, and the weather it carries: the front weather in now, or the next whose front has come;
    /// else the last, its front fading away.
    /// </summary>
    void ReadFront()
    {
        (_front, _frontSegment) = (null, null);
        if (IsStill) return;
        if (_placedFront is var (placed, weather))
        {
            (_front, _frontSegment) = (placed.Read(Time, 1f), weather);
            return;
        }
        if (FrontsOff) return;
        EnsureTimeline(Time + FrontLead);
        int now = IndexAt(Time);
        for (int i = now; i < _segments.Count && _segments[i].Start <= Time + FrontLead; i++)
            if (InSky(_segments[i]))
            {
                Show(_segments[i], 1f);
                return;
            }
        for (int i = now - 1; i >= 0 && _segments[i].End + FrontFadeSeconds > Time; i--)
            if (InSky(_segments[i]))
            {
                Show(_segments[i], Clamp01(1.0 - (Time - _segments[i].End) / FrontFadeSeconds));
                return;
            }

        bool InSky(Segment s) => !double.IsNaN(s.FrontFrom) && s.FrontFrom <= Time && s.FrontFrom > _frontCut;

        void Show(Segment s, float fade)
        {
            float grow = Snapped(s.FrontRun ?? s) ? 1f : Clamp01((Time - s.FrontFrom) / FrontGrowSeconds);
            (_front, _frontSegment) = (ShapeOf(s).Read(Time, MathF.Min(grow, fade)), s);
        }
    }

    /// <summary>
    /// When a weather is over a point, and until when: the timeline's for most; a front weather's while its front's deck is over it,
    /// from when its edge reaches it (none if its weather is over first: a storm that passes by never comes). One carried on under the
    /// front before it comes at its own start, however long the front has been over the point.
    /// </summary>
    bool Reaches(Segment s, Vector3 p, out double from, out double until)
    {
        (from, until) = (s.Start, s.End);
        if (FrontsOff || _placedFront != null || double.IsNaN(s.FrontFrom) || s.FrontFrom <= _frontCut) return true;
        Front f = ShapeOf(s);
        float ahead = f.AheadAt(p, Time), deck = f.Depth * DeckShare;
        if (ahead <= -deck) ahead += f.Spacing; // its deck has passed: the next copy's edge
        double edge = Time + ahead / f.Speed;
        from = Math.Max(edge, s.FrontRun == null ? s.FrontFrom : s.Start);
        until = Math.Min(s.End, edge + deck / f.Speed);
        return from < until;
    }

    Front MakeFront(Vector3 at, float distance, Vector2 wind, float speed, Rng rng, int id, bool? roll = null)
    {
        var (heading, period, spacing, shear) = Front.Lattice(wind, WorldSize, MinFrontSpacing);
        float bow = MathF.Min(rng.Range(500f, 1400f), spacing * 0.12f);
        float reach = spacing * 0.5f - bow;
        float seed = rng.Float(), along = rng.Range(0f, period);
        var f = new Front
        {
            Id = id, Kind = FrontKind.Storm, Heading = heading, Speed = speed, Period = period, Spacing = spacing, Shear = shear, Bow = bow,
            Bows = Math.Max(1, (int)MathF.Round(period / 22000f)), Bays = Math.Max(2, (int)MathF.Round(period / 5000f)),
            Depth = MathF.Min(rng.Range(7000f, 14000f), reach * 0.85f),
            Severity = rng.Range(0.5f, 1f), Roll = roll ?? rng.Float() < 0.3f,
            Seed = seed,
        };
        // Its edge passes the point's stretch of it `distance` upwind of it.
        distance = Math.Clamp(distance, -reach + 300f, reach - 300f);
        var perp = new Vector2(-heading.Y, heading.X);
        Vector2 c = new Vector2(at.X, at.Z) - heading * (distance - f.Lag(along)) - perp * along;
        f.Centre = new Vector3(c.X, 0f, c.Y);
        return f;
    }

    /// <summary>
    /// A front this far upwind of a point, fully grown, its cells already standing (tests, screenshots), in place of the weather's own
    /// till <see cref="ClearFront"/>. <paramref name="wind"/> sets the way it advances (the weather's wind if not given); <paramref name="roll"/> gives it a roll cloud.
    /// It carries the timeline's own front weather, if one is in or due: the weather before it ahead of its edge, its own behind.
    /// </summary>
    public Front StartFront(FrontKind kind, Vector3 observer, float distance, Vector2? wind = null, bool? roll = null)
    {
        int id = _nextId++;
        Front f = MakeFront(observer, distance, wind ?? Current.Wind, FrontSpeed(Current.WindSpeed), new Rng(Hash.Of(Seed, 0x57A27, id)), id, roll);
        (f.Origin, f.Since) = (f.Centre, Time);
        _placedFront = (f, Due(Time, Data.Cells.FrontSight / 7f));
        Reread();
        return _front;
    }

    /// <summary>Takes the front away at once, and its cells (tests, screenshots); a front that forms later still comes.</summary>
    public void ClearFront()
    {
        _placedFront = null;
        _frontCut = Time;
        Reread();
    }

    // ---- Storm cells --------------------------------------------------------------------------------

    readonly List<StormCell> _cells = new(), _pool = new();
    int _used;
    double _cellsAt = double.NaN;

    /// <summary>The world's storm cells at <see cref="Time"/>, everywhere on it: a front's line of them, or the loose cells of a stormy sky, and any placed.</summary>
    public IReadOnlyList<StormCell> Cells => ReadCells();

    StormCell Cell(int id, Vector3 at, float radius, float strength, bool onFront)
    {
        if (_used == _pool.Count) _pool.Add(new StormCell());
        StormCell c = _pool[_used++];
        (c.Id, c.Position, c.Radius, c.Strength, c.OnFront) = (id, Canon(at), radius, strength, onFront);
        _cells.Add(c);
        return c;
    }

    List<StormCell> ReadCells()
    {
        if (_cellsAt == Time) return _cells;
        _cellsAt = Time;
        _cells.Clear();
        _used = 0;
        if (IsStill) return _cells;
        foreach (var p in _placedCells)
        {
            StormCell c = p.Thing;
            (c.Position, c.Strength) = (Canon(p.At + new Vector3(p.Drift.X, 0f, p.Drift.Y) * (float)(Time - p.Since)), p.Strength);
            _cells.Add(c);
        }
        JumpedCells();
        float onFront = 0f;
        if (_front is { Kind: FrontKind.Storm } f && f.Strength > 0.02f)
        {
            FrontCells(f);
            onFront = f.Strength;
        }
        LooseCells(1f - onFront); // a front's sky has its line, and the loose cells die away
        return _cells;
    }

    /// <summary>
    /// A front's cells, all along its line (it closes on itself across the world): one to each stretch of it, just behind the edge, riding
    /// it, as strong as the front is.
    /// </summary>
    void FrontCells(Front f)
    {
        CellRules r = Data.Cells;
        int slots = Math.Max(1, (int)MathF.Round(f.Period / r.FrontSpacing));
        float spacing = f.Period / slots;
        var back = new Vector3(f.Heading.X, 0f, f.Heading.Y);
        for (int k = 0; k < slots; k++)
        {
            float u = (k + 0.5f) * spacing - f.Period * 0.5f + (Fract(MathF.Sin(k * 12.9898f + f.Id * 78.233f) * 43758.547f) - 0.5f) * spacing * 0.35f;
            ulong key = Hash.Of(Seed, 0xCE11F, f.Id, k);
            float radius = Rng.Range(ref key, r.RadiusMin, r.RadiusMax);
            Cell((int)(key >> 33), f.EdgeAt(u, f.Centre) - back * radius * Rng.Range(ref key, 0.55f, 0.85f), radius, f.Strength, true);
        }
    }

    /// <summary>
    /// A jump straight into a storm that comes on no front (or with fronts off) stands its first cell over where it was forced, fully
    /// grown, drifting off on the wind and dying away at its life's end like any.
    /// </summary>
    void JumpedCells()
    {
        CellRules r = Data.Cells;
        for (int i = IndexAt(Time); i >= 0; i--)
        {
            Segment s = _segments[i];
            if (s.Start + r.LifeSeconds < Time) break;
            if (!Snapped(s) || s.Anchor is not Vector3 at || s.Start < _cellsCut || (!FrontsOff && !double.IsNaN(s.FrontFrom)) || Storminess(s.To) < 0.7f) continue;
            double age = Time - s.Start;
            ulong key = Hash.Of(Seed, 0xCE1F, s.Index);
            Vector2 drift = s.To.Wind * r.DriftShare * (float)age;
            Cell((int)(key >> 33), at + new Vector3(drift.X, 0f, drift.Y), Rng.Range(ref key, r.RadiusMin, r.RadiusMax), Clamp01((r.LifeSeconds - age) / r.GrowSeconds), false);
        }
    }

    /// <summary>How stormy the world's air is, 0 to 1: what makes cells.</summary>
    static float Storminess(in Conditions c) => c.TornadoesPerMinute > 0.05f ? 1f : MathF.Max(c.Rain, MathF.Min(1f, c.LightningPerMinute / 4f));

    /// <summary>
    /// The loose cells of a stormy sky: the world laid out in squares, two cells born to each a life apart (so <see cref="CellRules.MaxCells"/>
    /// stand within <see cref="CellRules.Range"/> of anywhere at full storm), each with its own place, size and the storm it needs, drifting
    /// on the wind of its birth, growing and dying away at its life's ends; a lighter storm stands fewer of them.
    /// </summary>
    void LooseCells(float scale)
    {
        CellRules r = Data.Cells;
        float storm = Storminess(Current);
        float stands = Front.Smooth(r.From * 0.5f, r.From, storm) * (1f + storm * (r.MaxCells - 1)) / r.MaxCells;
        if (scale < 0.005f || stands <= 0f) return;
        var (nx, nz, size) = Squares(r.Range * MathF.Sqrt(MathF.PI * 2f / r.MaxCells));
        Vector2 from = SpanFrom;
        double life = r.LifeSeconds;
        for (int phase = 0; phase < 2; phase++)
        {
            double k = Math.Floor((Time - phase * life * 0.5) / life), born = k * life + phase * life * 0.5, age = Time - born;
            if (born < _cellsCut) continue;
            float envelope = Clamp01(Math.Min(age, life - age) / r.GrowSeconds) * scale;
            if (envelope <= 0f) continue;
            Vector2 drift = ConditionsAt(Math.Max(0.0, born)).Wind * r.DriftShare * (float)age;
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                ulong key = Hash.Of(Seed, 0xCE11, i * 4096 + j, (long)k, phase);
                float needs = Rng.Float(ref key);
                float strength = envelope * Front.Smooth(needs, needs + 0.15f, stands);
                if (strength < 0.005f) continue;
                float x = from.X + (i + Rng.Float(ref key)) * size.X + drift.X, z = from.Y + (j + Rng.Float(ref key)) * size.Y + drift.Y;
                Cell((int)(key >> 33), new Vector3(x, 0f, z), Rng.Range(ref key, r.RadiusMin, r.RadiusMax), strength, false);
            }
        }
    }

    /// <summary>A storm cell placed at a point, this strong (tests, screenshots): it drifts on the wind of now and holds its strength till <see cref="ClearCells"/>.</summary>
    public StormCell AddCell(Vector3 at, float strength)
    {
        var cell = new StormCell { Id = _nextId++, Position = Canon(at), Strength = strength, Radius = _hazardRng.Range(Data.Cells.RadiusMin, Data.Cells.RadiusMax) };
        _placedCells.Add(new Placed<StormCell>(cell, Flat(at), Time, Current.Wind * Data.Cells.DriftShare, strength));
        _cellsAt = double.NaN;
        return cell;
    }

    /// <summary>Empties the sky of cells at once (tests, screenshots): every placed one, and the weather's born before now.</summary>
    public void ClearCells()
    {
        _placedCells.Clear();
        _cellsCut = Time;
        _cellsAt = double.NaN;
    }

    /// <summary>How much storm hangs over a point, 0 to 1: its cells', and the deck trailing behind a front's edge.</summary>
    public float CellCover(Vector3 p)
    {
        float cover = _front is { Kind: FrontKind.Storm } f ? f.Cover(p) : 0f;
        foreach (StormCell c in ReadCells()) cover = MathF.Max(cover, c.Cover(p, WorldSize));
        return cover;
    }

    /// <summary>The cells nearest a point that the sky shows (their storm through the weather's share of cells), nearest first, at most <paramref name="most"/>.</summary>
    public void CellsNear(Vector3 p, List<StormCell> into, int most)
    {
        into.Clear();
        float cellular = Current.Cellular;
        foreach (StormCell c in ReadCells())
            if (c.Strength * cellular >= 0.04f) into.Add(c);
        into.Sort((a, b) => DustStorm.Apart(a.Position, p, WorldSize).LengthSquared().CompareTo(DustStorm.Apart(b.Position, p, WorldSize).LengthSquared()));
        if (into.Count > most) into.RemoveRange(most, into.Count - most);
    }

    StormCell NearestCell(Vector3 p)
    {
        StormCell best = null;
        float nearest = float.MaxValue;
        foreach (StormCell c in ReadCells())
        {
            float d = DustStorm.Apart(c.Position, p, WorldSize).Length() - c.Radius;
            if (d < nearest) (nearest, best) = (d, c);
        }
        return best;
    }

    static float Fract(float x) => x - MathF.Floor(x);

    // ---- Dust storms ------------------------------------------------------------------------------------

    readonly List<DustStorm> _dust = new();
    readonly Dictionary<ulong, Rolled> _storms = new();

    /// <summary>A dust storm as it was rolled: where and when it was born, and when it was fed no more.</summary>
    readonly record struct Rolled(DustStorm Storm, Vector3 At, double Born, double Fed);
    readonly List<ulong> _stale = new();
    double _stormsAt = double.NaN;

    /// <summary>The dust storms on the land at <see cref="Time"/>, everywhere on the world: the only places a dust storm's weather holds.</summary>
    public IReadOnlyList<DustStorm> DustStorms => ReadStorms();

    List<DustStorm> ReadStorms()
    {
        if (_stormsAt == Time) return _dust;
        _stormsAt = Time;
        _dust.Clear();
        if (IsStill) return _dust;
        double cut = _stormsCut;
        foreach (var p in _placedStorms)
        {
            if (p.Since < cut) continue;
            DustStorm d = p.Thing;
            (d.Position, d.Strength, d.Age) = (Canon(p.At + new Vector3(p.Drift.X, 0f, p.Drift.Y) * (float)(Time - p.Since)), p.Strength, (float)(Time - p.Since));
            _dust.Add(d);
        }
        _stale.Clear();
        foreach (ulong key in _storms.Keys) _stale.Add(key);
        LatticeStorms(cut);
        JumpedStorms(cut);
        foreach (ulong key in _stale) _storms.Remove(key);
        return _dust;
    }

    /// <summary>
    /// The world laid out in squares (so <see cref="DustStormRules.MaxStorms"/> stand within <see cref="DustStormRules.Range"/> of anywhere):
    /// through each dust-storm weather, one storm born to each square a life apart, over dry loose ground not wet or snowed on (the first
    /// of four spots in the square that is), with its own place, size and life.
    /// </summary>
    void LatticeStorms(double cut)
    {
        DustStormRules r = Data.DustStorms;
        var (nx, nz, size) = Squares(r.Range * MathF.Sqrt(MathF.PI / r.MaxStorms));
        double every = r.LifeMax + r.FadeSeconds;
        Vector2 from = SpanFrom;
        for (int i = IndexAt(Time); i >= 0; i--)
        {
            Segment s = _segments[i];
            if (s.End + every < Time) break; // born before its end, every storm of it is gone a life and a fade later
            if (s.Kind != WeatherKind.DustStorm) continue;
            for (int slot = 0; s.Start + slot * every < s.End; slot++)
            for (int q = 0; q < nx * nz; q++)
            {
                ulong key = Hash.Of(Seed, 0xD057, q, s.Index * 1024L + slot);
                if (!_storms.TryGetValue(key, out Rolled known))
                {
                    ulong roll = key;
                    float life = Rng.Range(ref roll, r.LifeMin, r.LifeMax);
                    double opens = s.Start + slot * every, born = opens + Rng.Float(ref roll) * Math.Min(every, s.End - opens);
                    if (born > Time) continue; // not born yet: nothing to keep
                    Vector3 at = default;
                    for (int tries = 0; tries < 4 && (tries == 0 || DustGroundAt(at) < r.FormGround); tries++)
                        at = new Vector3(from.X + (q % nx + Rng.Float(ref roll)) * size.X, 0f, from.Y + (q / nx + Rng.Float(ref roll)) * size.Y);
                    GroundCover g = born < cut ? default : CoverAt(born);
                    known = born < cut || g.Wetness >= 0.4f || g.Snow >= 0.3f || DustGroundAt(at) < r.FormGround
                        ? new Rolled(null, at, born, born) // none forms in this square this time
                        : Storm((int)(key >> 33), at, s.To.Wind, life, ref roll, born);
                }
                Keep(key, known, cut);
            }
        }
    }

    /// <summary>A forced dust storm's, the jump's (a debug key's, a test's): one stands where it was forced, fully grown, once it is half in.</summary>
    void JumpedStorms(double cut)
    {
        DustStormRules r = Data.DustStorms;
        for (int i = IndexAt(Time); i >= 0; i--)
        {
            Segment s = _segments[i];
            if (s.Start + s.Transition * 0.5 + r.LifeMax + r.FadeSeconds < Time) break;
            if (s.Kind != WeatherKind.DustStorm || s.Anchor is not Vector3 at) continue;
            double born = s.Start + s.Transition * 0.5;
            ulong key = Hash.Of(Seed, 0xD0F0, s.Index);
            if (born > Time) continue;
            if (!_storms.TryGetValue(key, out Rolled known))
            {
                ulong roll = key;
                known = DustGroundAt(at) < r.FormGround ? new Rolled(null, at, born, born) : Storm((int)(key >> 33), at, s.To.Wind, r.LifeMax, ref roll, born);
            }
            Keep(key, known, cut, grown: true);
        }
    }

    /// <summary>A dust storm rolled from its numbers, born at a time at a place on a wind, and when it is fed no more: its life spent, or its middle off dry loose ground.</summary>
    Rolled Storm(int id, Vector3 at, Vector2 wind, float life, ref ulong roll, double born)
    {
        DustStormRules r = Data.DustStorms;
        WeatherState state = Data.State(WeatherKind.DustStorm);
        Vector2 heading = wind.LengthSquared() > 1e-4f ? wind.Normalized() : new Vector2(1f, 0f);
        float half = Rng.Range(ref roll, r.HalfWidthMin, r.HalfWidthMax);
        var d = new DustStorm
        {
            Id = id, Position = Canon(at), Heading = heading, Speed = MathF.Max(3f, wind.Length() * r.DriftShare),
            HalfWidth = half, HalfLength = half * Rng.Range(ref roll, r.LengthMin, r.LengthMax), Height = Rng.Range(ref roll, r.HeightMin, r.HeightMax),
            Edge = r.Edge, Life = life, Seed = Rng.Float(ref roll),
            Air = Conditions.FromState(state, BaseC, MathF.Atan2(heading.Y, heading.X)),
        };
        double fed = born + life;
        for (double t = born; t < fed; t += 20.0)
            if (DustGroundAt(at + d.Velocity * (float)(t - born)) < r.FedGround) fed = t;
        return new Rolled(d, at, born, fed);
    }

    /// <summary>
    /// A square's roll kept while its time lasts (none formed, or a storm), and the storm where it is at <see cref="Time"/>, as strong as
    /// it is: growing, fed, dying away; a jump's fully grown.
    /// </summary>
    void Keep(ulong key, Rolled s, double cut, bool grown = false)
    {
        _storms[key] = s;
        _stale.Remove(key);
        DustStormRules r = Data.DustStorms;
        if (s.Storm is not { } d || s.Born < cut || Time >= s.Fed + r.FadeSeconds) return;
        float grow = grown ? 1f : Clamp01((Time - s.Born) / r.GrowSeconds), fade = Clamp01(1.0 - (Time - s.Fed) / r.FadeSeconds);
        (d.Position, d.Strength, d.Age) = (Canon(s.At + d.Velocity * (float)(Time - s.Born)), MathF.Min(grow, fade), (float)(Time - s.Born));
        _dust.Add(d);
    }

    /// <summary>A dust storm centred at a place, this strong, on a wind (the dust storm's own, the way the weather blows, if not given), placed now (tests, screenshots): it rolls on and holds its strength.</summary>
    public DustStorm AddDustStorm(Vector3 at, float strength, Vector2? wind = null)
    {
        WeatherState state = Data.State(WeatherKind.DustStorm);
        Vector2 w = wind ?? (Current.WindSpeed > 0.01f ? Current.Wind.Normalized() : new Vector2(1f, 0f)) * state.WindSpeed;
        ulong roll = Hash.Of(Seed, 0xD0AD, _placedStorms.Count); // the n-th placed since the last clear: the same storm each time
        DustStorm d = Storm(_nextId++, Flat(at), w, Data.DustStorms.LifeMax, ref roll, Time).Storm;
        _placedStorms.Add(new Placed<DustStorm>(d, Flat(at), Time, new Vector2(d.Velocity.X, d.Velocity.Z), strength));
        _stormsAt = double.NaN;
        return d;
    }

    /// <summary>Takes every dust storm away at once (tests, screenshots): every placed one, and the weather's born before now.</summary>
    public void ClearDustStorms()
    {
        _placedStorms.Clear();
        _stormsCut = Time;
        _stormsAt = double.NaN;
    }

    /// <summary>How liftable the ground at a point is, 0 to 1 (everywhere, with no map).</summary>
    float DustGroundAt(Vector3 p) => Land == null ? 1f : Regions.DustGround(Data.Regions, GroundAt(p));

    // ---- The ground -----------------------------------------------------------------------------------

    /// <summary>What lies on the ground is the world's air over the hour before, read on this grid of the clock, s.</summary>
    const double CoverStep = 15.0, CoverSpan = 3600.0;

    readonly (long step, GroundCover cover)[] _covers = { (long.MinValue, default), (long.MinValue, default), (long.MinValue, default) };
    GroundCover? _groundSet;

    /// <summary>Weather that lingers on the ground after it has passed, at <see cref="Time"/>: wet and snow from the world's air over the hour before, and dust where a dust storm stands over the first point (<see cref="DustDepth"/>).</summary>
    public GroundCover Ground
    {
        get
        {
            if (_groundSet is { } set) return set;
            GroundCover g = CoverAt(Time);
            g.Dust = IsStill ? 0f : DustDepth(_observer);
            return g;
        }
    }

    /// <summary>Sets what's lying on the ground, for good (screenshots).</summary>
    public void DebugSetGround(GroundCover cover) => _groundSet = cover;

    /// <summary>What lies on the ground at a time, between the two grid times round it.</summary>
    GroundCover CoverAt(double t)
    {
        if (IsStill) return default;
        double k = Math.Floor(t / CoverStep);
        GroundCover a = CoverOn((long)k), b = CoverOn((long)k + 1);
        float f = (float)(t / CoverStep - k);
        return new GroundCover { Wetness = a.Wetness + (b.Wetness - a.Wetness) * f, Snow = a.Snow + (b.Snow - a.Snow) * f };
    }

    /// <summary>What lies on the ground at a grid time: the world's air over the hour before it, from dry bare ground.</summary>
    GroundCover CoverOn(long step)
    {
        foreach (var (k, c) in _covers) if (k == step) return c;
        GroundRules r = Data.Ground;
        float dt = (float)CoverStep, wet = 0f, snow = 0f;
        for (long n = Math.Max(0, step - (long)(CoverSpan / CoverStep)); n < step; n++)
        {
            Conditions c = ConditionsAt(n * CoverStep);
            float drying = (1f - MathF.Min(1f, c.Rain * 2f)) * (0.4f + c.Solar);
            wet = Math.Clamp(wet + (c.Rain * r.WetRate - drying * r.DryRate) * dt, 0f, 1f);
            snow = Math.Clamp(snow + (c.Snow * r.SnowRate - MathF.Max(0f, c.Temperature) * r.MeltRate * (1f - c.Snow)) * dt, 0f, 1f);
        }
        var cover = new GroundCover { Wetness = wet, Snow = snow };
        _covers[(int)(((step % 3) + 3) % 3)] = (step, cover);
        return cover;
    }
}
