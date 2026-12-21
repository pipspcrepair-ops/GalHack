using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Wildlife;

namespace Slice.Surface;

/// <summary>
/// A sim of creatures that live inside something: a place's rooms (in its blocks) or a cave (in
/// the planet's own rock). It is anchored where the place or cave is, so it never moves and is
/// never rebuilt when the surface patch follows you: its creatures keep their dens, ambushes,
/// nests, routes and wounds for the whole game. It is drawn (wildlife's own creature views and
/// lair marks, put in a few at a time so a full place never hitches), heard and told like the
/// patch's own, and its creatures hunt, bite, die and drop bodies through the patch's events, so
/// the game treats them all alike. Steps only while it stands near.
/// </summary>
public partial class DeepSite : Node3D
{
    public WildlifePatch Patch;
    public WildSim Sim { get; private set; }
    public TellView Tells { get; private set; }

    /// <summary>The place's own people (its town: squatters, a gang, keepers), hunted by its creatures as anyone is: each in this sim's frame.</summary>
    public Slice.Places.Town Town;
    readonly Dictionary<Slice.Places.Town.Person, HostFrame> _people = new();

    /// <summary>Each of the world's sleepers in this sim's frame (<see cref="FrameOf(ITarget)"/>).</summary>
    readonly Dictionary<ITarget, FrameTarget> _sleepers = new();

    /// <summary>The ear its quiet sounds are for: the view's (the camera), in this sim's frame.</summary>
    readonly DummyTarget _ear = new() { Name = "Ear" };
    Vector3 _at;

    /// <summary>Tells shown so far (tests).</summary>
    public int TellsShown { get; private set; }
    public event Action<TellEvent> Told;

    /// <summary>
    /// The most time one frame spent putting views in, ms (tests). A collector pause that lands in the
    /// frame is left out and named apart (<see cref="WorstPauseMs"/>), as the terrain streamer's timing
    /// does: a gen1 collection stops the whole game for up to about 100 ms wherever it lands, whatever
    /// this code does, and views are where it lands most often because they allocate.
    /// </summary>
    public double WorstViewMs { get; private set; }

    /// <summary>What that worst frame was made of (tests): lair marks, views built, the walk over the creatures, collector pauses.</summary>
    public string WorstViewNote { get; private set; } = "";

    /// <summary>The longest the collector stopped the game between two frames while this site stood, ms, and what kind of collection it was (tests).</summary>
    public double WorstPauseMs { get; private set; }
    public string WorstPauseNote { get; private set; } = "";

    public float FarDistance = 90f, NearDistance = 40f;

    /// <summary>Past this from the eye a creature isn't stepped (unless something just stirred it up).</summary>
    public float SleepDistance = 100f;

    /// <summary>Unseen, a creature with nothing to deal with steps only within this of the eye, m: a little past where its small sounds carry through a wall (<see cref="Quiet.ThroughWall"/>).</summary>
    const float WakeReach = Quiet.ThroughWall + 6f;

    /// <summary>Tests: the unseen step wherever they are within <see cref="SleepDistance"/> (the old way, for an A/B).</summary>
    public static bool AllAwake;

    /// <summary>
    /// Whether it heard a loud sound (a shot, a blast) in the last second, through the walls and floors on the way (asleep it still
    /// listens: <see cref="WildSim.Hears"/>), or it is within <see cref="WakeReach"/> of one of the place's people (who live on out of your sight, and it with them).
    /// </summary>
    bool Stirring(Creature c)
    {
        if (Sim.Time - c.HeardAt <= 1f) return true;
        foreach (Vector3 p in _peopleAt)
            if ((p - c.Position).LengthSquared() <= WakeReach * WakeReach) return true;
        return false;
    }

    /// <summary>Where the place's living people are this frame, in this sim's frame.</summary>
    readonly List<Vector3> _peopleAt = new();

    /// <summary>The harmless (<see cref="Importance.Ambient"/>: a room's insects) are drawn within this of the eye, m, and of them in sight only the nearest few step.</summary>
    public float AmbientReach = 25f;
    const int AmbientBudget = 8;
    readonly List<(Creature C, float D)> _ambient = new();
    readonly HashSet<Creature> _awake = new();
    const double BudgetMs = 1.2;
    double _allow;

    readonly Dictionary<Creature, CreatureView> _views = new();
    readonly List<Creature> _gone = new();
    readonly HashSet<Creature> _unseen = new();
    const int SightEvery = 6;
    int _sightTick;
    Node3D _creatures, _lairs;
    TimeSpan _pausedAtLastFrame;
    int _built;
    double _buildMs;
    readonly Dictionary<int, LairView> _lairViews = new();
    int _lairFrame;

    /// <summary>Lair marks stand within this of the eye.</summary>
    const float LairReach = 50f;

    public static DeepSite Create(WildlifePatch patch, WildSim sim, string name)
    {
        var site = new DeepSite { Name = name, Patch = patch, Sim = sim };
        patch.Rule(sim);
        site._creatures = new Node3D { Name = "Creatures" };
        site.AddChild(site._creatures);
        site._lairs = new Node3D { Name = "Lairs" };
        site.AddChild(site._lairs);
        // Tells play through the patch's own sounds, at this site's frame (set round each call).
        site.Tells = new TellView { Name = "Tells" };
        site.AddChild(site.Tells);
        return site;
    }

    public override void _Ready()
    {
        foreach (ITarget s in Patch.Sleepers) FrameOf(s);
        Sim.SightLine = (a, b) => Patch.SightClear(ToGlobal(a), ToGlobal(b));
        Tells.Bind(Sim);
        Tells.Shown += OnTold;
        Sim.Telegraph += OnTelegraph;
        Sim.Warned += OnWarned;
        Sim.Attacked += OnAttacked;
        Sim.Turned += Patch.RaiseTurned;
        Sim.Died += OnDied;
        Sim.Seized += OnSeized;
        Sim.LetGo += OnLetGo;
        Sim.Murmured += OnMurmured;
        Patch.Sites.Add(this);
    }

    public override void _ExitTree() => Release(free: false);

    /// <summary>
    /// Let go on its world's tick: out of its world's sites and its sim no longer stepped from this tick on, never when the engine
    /// gets round to freeing its node (a place taken down frees a piece a frame; a queued free waits for the frame's end). Freed
    /// now as well, or left to whoever frees what holds it.
    /// </summary>
    public void Release(bool free = true)
    {
        if (free) QueueFree();
        if (!Patch.Sites.Remove(this)) return;
        ProcessMode = ProcessModeEnum.Disabled;
        Tells.Shown -= OnTold;
        Sim.Telegraph -= OnTelegraph;
        Sim.Warned -= OnWarned;
        Sim.Attacked -= OnAttacked;
        Sim.Turned -= Patch.RaiseTurned;
        Sim.Died -= OnDied;
        Sim.Seized -= OnSeized;
        Sim.LetGo -= OnLetGo;
        Sim.Murmured -= OnMurmured;
        // Its frames go stale with it: off the sim's list, and each one fixed where it last stood and no longer to be attacked, so a
        // creature still holding one (chasing, watching, mid-attack; the sim outlives its site when a place is stood again) lets go by
        // its own rules, and none reads this node once it is freed.
        foreach (FrameTarget t in _sleepers.Values) { Sim.Targets.Remove(t); t.Release(); }
        _sleepers.Clear();
        foreach (HostFrame t in _people.Values) { Sim.Targets.Remove(t); t.Release(); }
        _people.Clear();
        Sim.SightLine = null;
    }

    void OnTold(TellEvent e)
    {
        TellsShown++;
        Patch.Sound(GlobalPosition, a => a.Tell(e));
        Told?.Invoke(e);
    }

    void OnTelegraph(AttackEvent e)
    {
        Patch.Sound(GlobalPosition, a => a.Telegraph(e.Creature));
        if (Patch.IsSleeper(e.Target)) Patch.RaiseTelegraphed(e);
    }

    void OnWarned(Creature c) => Patch.Sound(GlobalPosition, a => a.Telegraph(c));

    void OnAttacked(AttackEvent e)
    {
        if (Patch.IsSleeper(e.Target)) Patch.RaiseAttacked(e);
        else if (e.Target is HostFrame { Inner: var who }) Patch.RaiseBitten(e with { Target = who });
    }

    void OnDied(Creature c, ITarget killer) => Patch.RaiseDied(c, killer is FrameTarget f ? f.Inner : killer);

    /// <summary>Whoever did something, as this sim sees them: a sleeper, one of the place's people, one of its creatures; null if none of those.</summary>
    public ITarget Frame(object who) => who switch
    {
        Slice.Player.Sleeper s => FrameOf(s.Target),
        Creature c => Sim.Creatures.Contains(c) ? c.AsTarget : null,
        Slice.Places.Town.Person p when p.Town == Town => FrameOf(p),
        _ => null,
    };

    /// <summary>A sleeper (as the open country sees them) in this sim's frame: hunted by its creatures (put in the first time they're asked for).</summary>
    public FrameTarget FrameOf(ITarget sleeper)
    {
        if (_sleepers.TryGetValue(sleeper, out FrameTarget t)) return t;
        _sleepers[sleeper] = t = new FrameTarget(sleeper, () => GlobalPosition, () => Slice.Player.SleeperTarget.Of(sleeper).Body.WorldFeet);
        Sim.Targets.Add(t);
        return t;
    }

    /// <summary>A sleeper this sim no longer sees (they left the world, or woke again in a new body elsewhere).</summary>
    public void Forget(ITarget sleeper)
    {
        if (_sleepers.Remove(sleeper, out FrameTarget t)) Sim.Targets.Remove(t);
    }

    /// <summary>One of the place's people as its creatures see them (put in the first time they're asked for).</summary>
    public HostFrame FrameOf(Slice.Places.Town.Person p)
    {
        if (_people.TryGetValue(p, out HostFrame t)) return t;
        _people[p] = t = new HostFrame(p, () => _at, () => p.Town.World(p.Pos));
        Sim.Targets.Add(t);
        return t;
    }

    /// <summary>The place's people as its creatures see them: the living put in, the dead and the taken let go (now and then).</summary>
    void SeePeople()
    {
        if (Town == null || Sim.Frame % 30 != 0) return;
        foreach (Slice.Places.Town.Person p in Town.People)
        {
            if (!p.Dead && !p.Gone) FrameOf(p);
            else if (_people.Remove(p, out HostFrame gone)) Sim.Targets.Remove(gone);
        }
    }

    // A Husk of this place seizing a sleeper is the game's to settle, as one outside is.
    void OnSeized(SeizeEvent e)
    {
        if (Patch.IsSleeper(e.Victim)) Patch.RaiseSeized(e, Sim);
    }

    void OnLetGo(SeizeEvent e)
    {
        if (Patch.IsSleeper(e.Victim)) Patch.RaiseLetGo(e);
    }

    void OnMurmured(Creature c) => Patch.Sound(GlobalPosition, a => a.Murmur(c));

    public Vector3 Local(Vector3 world) => world - GlobalPosition;
    public Vector3 World(Vector3 local) => local + GlobalPosition;

    public CreatureView ViewOf(Creature c) => _views.GetValueOrDefault(c);

    /// <summary>Bodies drawn at the last sync (measurements).</summary>
    public int DrawnCount { get; private set; }

    public override void _PhysicsProcess(double delta)
    {
        Sim.Clock.Time01 = (float)Patch.Zone.TimeOfDay;
        Sim.Frozen = Patch.Frozen;
        _at = GlobalPosition;
        SeePeople();
        long start = Stopwatch.GetTimestamp();
        Judge();
        Sim.Step((float)delta);
        long stepped = Stopwatch.GetTimestamp();
        LastStepMs = (stepped - start) * 1000.0 / Stopwatch.Frequency;
        StepMs += LastStepMs;
        // What lives here keeps quiet; what it's doing out of sight gives it away, to the view's ear (none where nothing is drawn).
        _quiet.Clear();
        if (Patch.Zone.Camera is { } eye)
        {
            _ear.Position = Local(eye.GlobalPosition) - Vector3.Up * 1.5f;
            Quiet.Step(Sim, _ear, (float)delta, _earRng, _quiet);
        }
        foreach (QuietSound q in _quiet) Patch.Sound(GlobalPosition, a => a.Quiet(q));
        QuietSounds += _quiet.Count;
        QuietMs += Stopwatch.GetElapsedTime(stepped).TotalMilliseconds;
    }

    readonly List<QuietSound> _quiet = new();
    /// <summary>The view's ear's own draws for when small sounds come (never a creature's).</summary>
    readonly Rng _earRng = new(0x51E7);

    /// <summary>The last tick's step of this site's sim, ms (measurements).</summary>
    public double LastStepMs { get; private set; }

    /// <summary>This site's sim steps and its quiet sounds (physics ticks), and its bodies' syncing (frames), ms in all so far (measurements).</summary>
    public double StepMs { get; private set; }
    public double QuietMs { get; private set; }
    public double ViewMs { get; private set; }

    /// <summary>Small sounds made so far (tests).</summary>
    public int QuietSounds { get; private set; }

    public override void _Process(double delta)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan paused = GC.GetTotalPauseDuration();
        double pause = (paused - _pausedAtLastFrame).TotalMilliseconds;
        if (_pausedAtLastFrame != default && pause > WorstPauseMs)
        {
            WorstPauseMs = pause;
            GCMemoryInfo gc = GC.GetGCMemoryInfo(GCKind.Any);
            WorstPauseNote = $"gen{gc.Generation} {(gc.Concurrent ? "background" : "blocking")}{(gc.Compacted ? ", compacted" : "")}, {gc.PromotedBytes / 1e6:F0} MB promoted, heap {gc.HeapSizeBytes / 1e6:F0} MB";
        }
        // This frame's share of the loading allowance, shared with the places and the other sites (bodies, lair marks, masses made).
        _allow = PlanetSurface.Fx.LoadBudget.Left(BudgetMs);
        // (The lair marks are drawing alone, the sim's food and nests untouched: they stay on the view's eye.)
        Vector3? eye = Patch.Zone.Camera != null ? Local(Patch.Zone.Camera.GlobalPosition) : null;
        if (eye is Vector3 lairEye) TickLairs(lairEye, clock);
        double lairMs = clock.Elapsed.TotalMilliseconds;
        _built = 0;
        _buildMs = 0;
        if (eye is Vector3 at) SyncViews(at, clock);
        SyncMasses((float)delta, clock);
        _pausedAtLastFrame = GC.GetTotalPauseDuration();
        PlanetSurface.Fx.LoadBudget.Spend(lairMs + _buildMs);
        double all = clock.Elapsed.TotalMilliseconds, stopped = (_pausedAtLastFrame - paused).TotalMilliseconds, ms = all - stopped;
        ViewMs += all;
        if (ms > WorstViewMs)
        {
            WorstViewMs = ms;
            WorstViewNote = $"{lairMs:F1} ms on lair marks, {_buildMs:F1} ms on {_built} views, {all - lairMs - _buildMs:F1} ms on the rest, with {stopped:F1} ms of collector pauses left out";
        }
    }

    /// <summary>
    /// The lair marks (moss and scraps, nests) round the eye, a few at a time: wildlife's own
    /// lair view, each drawing one (they keep scaling with the nests and food). A large place has
    /// thousands, so only those in reach stand.
    /// </summary>
    void TickLairs(Vector3 eye, Stopwatch clock)
    {
        if (++_lairFrame % 20 != 0) return;
        int count = Sim.Food.Count + Sim.Nests.Count;
        for (int k = 0; k < count && clock.Elapsed.TotalMilliseconds < _allow; k++)
        {
            float d = (MarkAt(k) - eye).Length();
            if (d < LairReach && !_lairViews.ContainsKey(k)) _lairViews[k] = BuildLair(k);
            else if (d > LairReach * 1.4f && _lairViews.Remove(k, out LairView view)) view.QueueFree();
        }
    }

    Vector3 MarkAt(int k)
    {
        if (k < Sim.Food.Count) return Sim.Food[k].Position;
        return Sim.Nests[k - Sim.Food.Count].Position;
    }

    LairView BuildLair(int k)
    {
        var part = new WildSim(Sim.Data, Sim.Terrain, Sim.Nav) { SpaceNav = Sim.SpaceNav };
        if (k < Sim.Food.Count) part.Food.Add(Sim.Food[k]);
        else part.Nests.Add(Sim.Nests[k - Sim.Food.Count]);
        var view = new LairView { Name = "Lair" };
        _lairs.AddChild(view);
        view.Build(part);
        return view;
    }

    /// <summary>Where each sleeper on the world looks from, in this sim's frame (filled on the tick).</summary>
    readonly List<Vector3> _eyes = new();

    /// <summary>
    /// Each creature's share of the step, on the world's tick, judged from every sleeper on the world (ARCHITECTURE.md rules 4 and
    /// 12: drawn or not, two runs of one seed alike): who sleeps, how often it steps and is posed, who casts rays, whose body is
    /// shown. Seen is a line through the place's cells from a sleeper's eye, looked at again every few ticks.
    /// </summary>
    void Judge()
    {
        _sightTick++;
        _eyes.Clear();
        foreach (ITarget s in Patch.Sleepers) _eyes.Add(FrameOf(s).Position + Vector3.Up * 1.6f);
        _peopleAt.Clear();
        if (Town != null) foreach (Slice.Places.Town.Person p in Town.People) if (!p.Dead && !p.Gone) _peopleAt.Add(Local(Town.World(p.Pos)));
        foreach (Creature c in Sim.Creatures)
        {
            if (c.Removed) { _unseen.Remove(c); continue; }
            bool ambient = c.Species.Importance == Importance.Ambient, stirred = Sim.Time - c.ProvokedAt <= 10f || c.Falling; // (a fall is stepped through, never slept in)
            float far = ambient ? AmbientReach : FarDistance;
            // Behind a wall from every eye it needs no more than the far rate: a full place is hundreds of bodies within a few
            // rooms. (Looked at again every few ticks, so turning a corner shows it moving.)
            bool look = (_sightTick + c.Id) % SightEvery == 0, sees = false, offAWay = !AllAwake;
            float d = float.PositiveInfinity;
            foreach (Vector3 eye in _eyes)
            {
                float e = WildSim.Flat(c.Position - eye).Length() + MathF.Abs(c.Position.Y - eye.Y) * 0.5f;
                d = MathF.Min(d, e);
                if (look && e < far && !sees) sees = Sees(c, eye);
                offAWay &= (c.Position - eye).LengthSquared() > WakeReach * WakeReach;
            }
            if (look && d < far)
            {
                if (sees) _unseen.Remove(c);
                else _unseen.Add(c);
            }
            // Set for every creature: a place holds hundreds, and one left at the default re-posed its body every tick though
            // nobody could see it (the patch's own go to 12 too).
            c.RigInterval = d < NearDistance ? 1 : d < FarDistance * 0.6f ? 2 : d < FarDistance ? 4 : 12;
            bool seen = !_unseen.Contains(c);
            // The harmless (a room's insects) are shown and about only near a sleeper, the nearest few of them in sight.
            if (ambient && d < far && seen) _ambient.Add((c, d));
            bool about = !ambient || stirred || MustDraw(c, d) || d < far && seen && _awake.Contains(c);
            // Out of sight and out of reach, it sleeps where it is: a large place's far rooms cost nothing. So does one
            // unseen and past where its small sounds carry (another storey of a tower, the far side of a wall), unless
            // it has something to deal with (it has sensed someone, is chasing, fleeing or fighting, or just heard a
            // shot, or one of the place's people is near it): what can't be seen or heard holds still, and what is coming for you keeps coming.
            bool engaged = stirred || c.Attacking || Brain.Busy(c) || Stirring(c);
            c.Dormant = ambient ? !about : !engaged && (d > SleepDistance || !seen && offAWay);
            // Awake out of sight and off a way (it heard a shot, it is after one of the place's people), it is stepped
            // less often with the time it missed: it comes on as fast, for a half or a third of the work.
            c.StepEvery = seen && d < far || !offAWay || stirred ? 1 : d < NearDistance ? 2 : 3;
            // Past the near ring nothing casts a line through the world's collision for it.
            c.NoRays = ambient || d > NearDistance;
            if (c.RigInterval < 4 && !seen) c.RigInterval = 4;
            // Behind a wall from every sleeper its body isn't shown (nothing attacks from a body that isn't).
            c.Shown = MustDraw(c, d) || d < far && seen && about;
        }
        // The harmless about next tick: the nearest few in sight.
        _awake.Clear();
        _ambient.Sort(static (a, b) => a.D.CompareTo(b.D));
        for (int i = 0; i < _ambient.Count && i < AmbientBudget; i++) _awake.Add(_ambient[i].C);
        _ambient.Clear();
    }

    /// <summary>Wildlife's creature views for the bodies the sim shows in the view's range (new ones within the frame's budget), drawn as often as they are posed.</summary>
    void SyncViews(Vector3 camera, Stopwatch clock)
    {
        DrawnCount = 0;
        _gone.Clear();
        foreach (Creature c in Sim.Creatures)
        {
            if (c.Removed) continue;
            float d = WildSim.Flat(c.Position - camera).Length() + MathF.Abs(c.Position.Y - camera.Y) * 0.5f;
            float far = c.Species.Importance == Importance.Ambient ? AmbientReach : FarDistance;
            bool visible = MustDraw(c, d) || d < far && c.Shown;
            if (!_views.TryGetValue(c, out CreatureView view))
            {
                // One that can reach you is built at once, whatever the frame's budget (no unseen attacker).
                if (!visible || !MustDraw(c, d) && (clock.Elapsed.TotalMilliseconds > _allow || !CreatureView.Ready(c))) continue;
                double before = clock.Elapsed.TotalMilliseconds;
                view = new CreatureView();
                _creatures.AddChild(view);
                view.Build(c);
                _views[c] = view;
                _built++;
                _buildMs += clock.Elapsed.TotalMilliseconds - before;
            }
            if (view.Visible != visible) view.Visible = visible;
            if (visible) DrawnCount++;
            if (visible && (c.RigInterval == 1 || c.RigPending == 0f)) view.Sync();
            else if (d > FarDistance * 1.5f) _gone.Add(c);
        }
        // Well out of sight, its body goes too (it is made again when you come back).
        foreach (Creature c in _gone)
        {
            _views[c].QueueFree();
            _views.Remove(c);
        }
        _gone.Clear();
        foreach (var (c, v) in _views)
            if (c.Removed)
            {
                v.QueueFree();
                _gone.Add(c);
            }
        foreach (Creature c in _gone) _views.Remove(c);
    }

    readonly List<WormMassView> _massViews = new();
    Node3D _masses;
    VeinView _veins;

    /// <summary>Veins drawn (tests).</summary>
    public int VeinsDrawn => _veins == null ? 0 : Sim.Veins.Count;

    /// <summary>Views of a den's worm masses (built a few at a time within the frame's budget), stirred every frame.</summary>
    void SyncMasses(float dt, Stopwatch clock)
    {
        // The veins round them: one mesh for the whole place, made once.
        if (_veins == null && Sim.Veins.Count > 0)
        {
            AddChild(_veins = new VeinView());
            _veins.Build(Sim.Veins);
        }
        if (Sim.Masses.Count == 0) return;
        if (_masses == null) AddChild(_masses = new Node3D { Name = "WormMasses" });
        while (_massViews.Count < Sim.Masses.Count && clock.Elapsed.TotalMilliseconds < _allow)
        {
            var view = new WormMassView();
            _masses.AddChild(view);
            view.Build(Sim.Masses[_massViews.Count]);
            _massViews.Add(view);
        }
        foreach (WormMassView v in _massViews) v.Sync(dt);
        // Those alight: flame and smoke off them until they're gone.
        if ((_flameIn -= dt) > 0f) return;
        _flameIn = 0.12f;
        foreach (WormMass m in Sim.Masses)
        {
            if (m.Dead || m.Burning <= 0f) continue;
            Vector3 at = World(m.Middle), up = m.Normal;
            Patch.Zone.Dust.Sparks(at, up, new Color(1f, 0.55f, 0.18f));
            Patch.Zone.Dust.Puff(at + up * m.Size * 0.3f, new Color(0.12f, 0.1f, 0.09f, 0.7f), 0.6f + m.Size * 0.5f);
        }
    }

    float _flameIn;

    /// <summary>Worm masses drawn so far (tests).</summary>
    public int MassesDrawn => _massViews.Count;

    /// <summary>Near you or mid-attack: its body is always built and drawn, never held back by a frame's budget or a wall's say-so (what hurts you is seen to).</summary>
    public static bool MustDraw(Creature c, float distance) => distance < DrawNear || c.Attacking;

    const float DrawNear = 14f;

    /// <summary>Whether a line from the eye reaches a creature living in solid space: cell by cell, half a metre at a time, up to a metre short of it (it lies against a wall).</summary>
    static bool Sees(Creature c, Vector3 eye)
    {
        if (c.Space == null) return true;
        Vector3 to = c.Position - eye;
        float len = to.Length();
        Vector3 step = to / MathF.Max(len, 0.01f) * 0.5f, p = eye;
        for (float t = 0f; t < len - 1f; t += 0.5f, p += step)
            if (c.Space.SolidCell(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z))) return false;
        return true;
    }
}

/// <summary>A target seen from another sim's frame: the same body, its position moved into that frame.</summary>
public class FrameTarget : ITarget
{
    readonly ITarget _inner;
    readonly Func<Vector3> _origin, _world;

    public FrameTarget(ITarget inner, Func<Vector3> origin, Func<Vector3> world)
    {
        _inner = inner;
        _origin = origin;
        _world = world;
    }

    /// <summary>Its frame let go of it (<see cref="Release"/>): where it last stood, never to be attacked again.</summary>
    Vector3? _left;

    public ITarget Inner => _inner;
    public string Name => _inner.Name;
    public Vector3 Position => _left ?? _world() - _origin();
    public Vector3 Forward => _inner.Forward;
    public Health Health => _inner.Health;
    /// <summary>What lives in a place or a cave can reach you there, under its roof: only on foot and alive, and only while its frame stands.</summary>
    public bool Attackable => _left == null && (_inner is Slice.Player.SleeperTarget p ? p.OnFoot : _inner.Attackable);

    /// <summary>
    /// Its frame is gone (its site let go): fixed where it stood, no longer attackable, its frame never read again. Whatever still
    /// holds it drops it as it drops anyone it can't reach. Called while the frame is still whole.
    /// </summary>
    public void Release() => _left ??= _world() - _origin();
    public bool Released => _left != null;
    public float ThreatScale => _inner.ThreatScale;
    public bool Crouched => _inner.Crouched;
}

/// <summary>One of a place's people seen from its creatures' frame: hunted, seized and turned as they would be out in the open.</summary>
public sealed class HostFrame : FrameTarget, IHost
{
    public HostFrame(IHost inner, Func<Vector3> origin, Func<Vector3> world) : base(inner, origin, world) { }
    public Species Body => ((IHost)Inner).Body;
    public void Taken() => ((IHost)Inner).Taken();
}
