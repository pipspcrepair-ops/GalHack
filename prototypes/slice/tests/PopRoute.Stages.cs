using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Slice.Places;
using Slice.Surface;

namespace Slice.Tests;

/// <summary>
/// --stages=1 (with --split=1): where a place's stand-up spends its time, place by place, measured from outside the game's code.
/// On its worker: its blocks, its world's life, its rooms' plans, its dressing's meshes, its creatures, its town, its collision mesh
/// and its water (the worker's own named parts, <see cref="GalHack.Testing.AllocMeter"/>). On the main thread: the tick that takes
/// its worker's answer (and how long that tick waited for it), then each stage's ticks. And every tick over 50 ms split into the
/// places' tick, the ticks that waited for a worker (any job's), the slowest creature site's step with its path searches, and the
/// slowest town's tick.
/// </summary>
/// <summary>A node whose physics tick calls back, at a priority of its own (the tick's order): PopRoute's --stages hooks.</summary>
public partial class StagesHook : Node
{
    public Action Hook;
    public override void _PhysicsProcess(double delta) => Hook?.Invoke();
}

public partial class PopRoute
{
    sealed class StandRec
    {
        public string Site;
        public object Job;
        public Task Task;
        public long Asked, Due, Taken = -1, Stood = -1;
        public long AskedStamp, End;
        public double Wait, TakeMs;
        public readonly Dictionary<string, (double Sum, double Worst, int Ticks)> Stages = new();
        public string Size = "";
    }

    static readonly FieldInfo JobField = typeof(PoiPlaces).GetField("_job", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo AheadField = typeof(PoiPlaces).GetField("_ahead", BindingFlags.NonPublic | BindingFlags.Instance);

    bool _stages;
    readonly List<StandRec> _recs = new();
    readonly Dictionary<object, StandRec> _recOf = new(ReferenceEqualityComparer.Instance);
    readonly List<string> _bigTicks = new();
    readonly List<(string What, double Ms)> _waits = new();
    readonly List<string> _siteSteps = new(), _townTicks = new();
    readonly Dictionary<DeepSite, (double Think, double Move, double Rig)> _siteProfile = new();
    long _tickStart, _t59;
    object _preJob;
    bool _preSteps;
    string _preStage;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    static object Field(object o, string name) => o?.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o);

    void StagesStart()
    {
        if (!_args.ContainsKey("stages") || _frameSplit == null) return;
        if (!_stages)
        {
            _stages = true;
            foreach (var (prio, hook) in new (int, Action)[] { (-1000, TickBegins), (59, BeforePlaces), (61, AfterPlaces), (1000, TickEnds) })
                AddChild(new StagesHook { Name = $"Stages{prio}", ProcessPhysicsPriority = prio, Hook = hook });
            _game.Zone.Places.Stood += OnStood;
        }
        GalHack.Testing.AllocMeter.Timed = true;
        while (GalHack.Testing.AllocMeter.Calls.TryDequeue(out _)) { }
        _recs.Clear();
        _recOf.Clear();
        _bigTicks.Clear();
        _waits.Clear();
        _siteSteps.Clear();
        _townTicks.Clear();
        TickJobs.Reset();
    }

    void TickBegins()
    {
        _tickStart = Stopwatch.GetTimestamp();
        if (!_stages) return;
        TickJobs.Reset(); // (so a tick's own waits are read at its end)
        foreach (DeepSite s in _game.Zone.Wildlife.Sites) s.Sim.Profile = true;
    }

    void BeforePlaces()
    {
        _t59 = Stopwatch.GetTimestamp();
        if (!_stages) return;
        object j = JobField.GetValue(_game.Zone.Places);
        _preJob = j;
        _preSteps = Field(j, "Steps") != null;
        _preStage = Field(j, "Stage") as string;
    }

    StandRec RecOf(object tickJob, object site)
    {
        if (tickJob == null) return null;
        if (_recOf.TryGetValue(tickJob, out StandRec r)) return r;
        r = new StandRec
        {
            Site = (site as PlanetSurface.Poi.PoiSite)?.Name ?? "?", Job = tickJob, Task = Field(tickJob, "Task") as Task,
            Asked = _game.Zone.Tick, Due = (long)Field(tickJob, "Due"), AskedStamp = Stopwatch.GetTimestamp(),
        };
        if (r.Task != null)
        {
            if (r.Task.IsCompleted) r.End = r.AskedStamp;
            else r.Task.ContinueWith(_ => r.End = Stopwatch.GetTimestamp(), TaskContinuationOptions.ExecuteSynchronously);
        }
        _recOf[tickJob] = r;
        _recs.Add(r);
        return r;
    }

    void AfterPlaces()
    {
        if (!_stages) return;
        long now = _t61 = Stopwatch.GetTimestamp();
        double ms = Ms(now - _t59);
        PoiPlaces places = _game.Zone.Places;
        object j = JobField.GetValue(places);
        // The jobs on the worker now: the one standing up and the one after it.
        if (AheadField.GetValue(places) is { } ahead) RecOf(Field(ahead, "Item2"), Field(ahead, "Item1"));
        StandRec now0 = j != null ? RecOf(Field(j, "Meshing"), Field(j, "Site")) : null;
        StandRec pre = _preJob != null ? RecOf(Field(_preJob, "Meshing"), Field(_preJob, "Site")) : null;
        // Its worker's answer taken this tick: the job now has its steps, or the job that had none is gone (faulted, or stood in one tick).
        StandRec took = now0 != null && now0.Taken < 0 && Field(j, "Steps") != null ? now0 : pre != null && pre.Taken < 0 && !_preSteps && j != _preJob ? pre : null;
        if (took != null)
        {
            took.Taken = _game.Zone.Tick;
            took.Wait = took.End > _t59 ? Ms(took.End - _t59) : 0;
            took.TakeMs = Math.Max(0, ms - took.Wait);
        }
        else if (pre != null && _preSteps)
        {
            string stage = j == _preJob ? Field(j, "Stage") as string ?? _preStage : _preStage + " (and finish)";
            var e = pre.Stages.GetValueOrDefault(stage);
            pre.Stages[stage] = (e.Sum + ms, Math.Max(e.Worst, ms), e.Ticks + 1);
        }
    }

    void OnStood(Place p)
    {
        if (!_stages) return;
        StandRec r = _recs.LastOrDefault(q => q.Site == p.Site.Name && q.Stood < 0);
        if (r == null) return;
        r.Stood = _game.Zone.Tick;
        var size = p.Inst.Blocks.Size;
        r.Size = $"{size.X} x {size.Z} m, {size.Y} m tall";
    }

    void TickEnds()
    {
        if (!_stages) return;
        long now = Stopwatch.GetTimestamp();
        double total = Ms(now - _tickStart);
        string waited = "";
        if (TickJobs.Waits > 0)
        {
            _waits.Add((TickJobs.WorstFor, TickJobs.WorstMs));
            waited = string.Create(CultureInfo.InvariantCulture, $"{TickJobs.Waits} waits for a worker, worst {TickJobs.WorstMs:F1} ms ({TickJobs.WorstFor})");
        }
        // The slowest creature site's step this tick, with its sim's parts and the place's path searches.
        DeepSite worst = _game.Zone.Wildlife.Sites.MaxBy(s => s.LastStepMs);
        string site = "";
        var paths = _game.Zone.Places.Fauna?.Paths;
        foreach (DeepSite s in _game.Zone.Wildlife.Sites)
        {
            var sim = s.Sim;
            var was = _siteProfile.GetValueOrDefault(s);
            _siteProfile[s] = (sim.ThinkMs, sim.MoveMs, sim.RigMs);
            if (s != worst || s.LastStepMs < 20) continue;
            site = string.Create(CultureInfo.InvariantCulture,
                $"site {s.GetParent()?.Name}/{s.Name} step {s.LastStepMs:F1} ms ({sim.Creatures.Count} creatures; brains {sim.ThinkMs - was.Think:F1}, moving {sim.MoveMs - was.Move:F1}, rigs {sim.RigMs - was.Rig:F1}; longest path search {paths?.WorstMs ?? 0:F1} ms {paths?.Worst})");
            _siteSteps.Add(site);
        }
        if (paths != null) (paths.WorstMs, paths.Worst) = (0, "");
        string town = "";
        if (_game.Zone.Places.Towns.MaxBy(t => t.LastTickMs) is { LastTickMs: >= 20 } slow)
        {
            town = string.Create(CultureInfo.InvariantCulture, $"town {slow.Memory?.Site?.Name} tick {slow.LastTickMs:F1} ms ({slow.People.Count} people)");
            _townTicks.Add(town);
        }
        if (total < 50) return;
        string job = (Field(JobField.GetValue(_game.Zone.Places), "Site") as PlanetSurface.Poi.PoiSite)?.Name ?? "none";
        _bigTicks.Add(string.Create(CultureInfo.InvariantCulture,
            $"tick {_game.Zone.Tick} {total:F0} ms: places' tick {Ms(_t61 - _t59):F1} ms (job {job}, stage {_preStage ?? "-"}); {waited}; {site}; {town}"));
    }

    /// <summary>When the places' tick ended (AfterPlaces), for the tick's line.</summary>
    long _t61;

    void StagesReport(string name)
    {
        if (!_stages) return;
        var calls = new List<(string Name, int Thread, long Start, long End)>();
        while (GalHack.Testing.AllocMeter.Calls.TryDequeue(out var c)) calls.Add(c);
        var roots = calls.Where(c => c.Name == "place build").ToList();
        string[] parts = { "  its instance", "  its world's life", "  its rooms' plans", "  its dressing's meshes", "  its creatures", "  its town", "  its collision mesh", "  its water" };
        string[] labels = { "blocks", "life", "room plans", "dressing", "creatures", "town", "collision", "water" };
        var byPart = new double[parts.Length];
        double workerAll = 0;
        GD.Print($"STAGES {name}: {_recs.Count} places asked for, {_recs.Count(r => r.Stood >= 0)} stood");
        foreach (StandRec r in _recs.OrderByDescending(r => r.End > 0 ? Ms(r.End - r.AskedStamp) : 0))
        {
            // Its worker's own span: the measured root that ended as its task did.
            var root = roots.Where(c => r.End > 0 && c.End <= r.End + Stopwatch.Frequency / 1000 && c.End >= r.End - Stopwatch.Frequency / 20).OrderByDescending(c => c.End).FirstOrDefault();
            string worker = "not measured";
            if (root.Name != null)
            {
                var inner = calls.Where(c => c.Thread == root.Thread && c.Start >= root.Start && c.End <= root.End && c.Name.StartsWith("  ")).ToList();
                var split = parts.Select(p => inner.Where(c => c.Name == p).Sum(c => Ms(c.End - c.Start))).ToArray();
                for (int i = 0; i < parts.Length; i++) byPart[i] += split[i];
                double all = Ms(root.End - root.Start);
                workerAll += all;
                worker = string.Create(CultureInfo.InvariantCulture, $"worker {all:F0} ms ({string.Join(", ", labels.Select((l, i) => $"{l} {split[i]:F0}"))}), began {Ms(root.Start - r.AskedStamp):F0} ms after it was asked for");
            }
            string main = string.Join(", ", r.Stages.OrderByDescending(kv => kv.Value.Sum).Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} {kv.Value.Sum:F0} in {kv.Value.Ticks} ticks (worst {kv.Value.Worst:F1})")));
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"STAGES {name} place {r.Site} ({r.Size}): asked tick {r.Asked}, due {r.Due} (+{r.Due - r.Asked}), taken {r.Taken}, stood {r.Stood}; {worker}; ready {(r.End > 0 ? Ms(r.End - r.AskedStamp) : double.NaN):F0} ms after asked; its tick waited {r.Wait:F0} ms; main thread: taking tick {r.TakeMs:F1} ms (made, and its first piece), {main}"));
        }
        var largest = labels.Select((l, i) => (l, byPart[i])).OrderByDescending(x => x.Item2).Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.l} {x.Item2:F0}"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"STAGES {name} the places' workers, {workerAll:F0} ms in all, largest first: {string.Join(", ", largest)}"));
        // Every other worker job measured meanwhile, by name.
        GD.Print($"STAGES {name} worker jobs by name (count, ms in all, worst): {string.Join(", ", calls.Where(c => !c.Name.StartsWith("  ")).GroupBy(c => c.Name).OrderByDescending(g => g.Sum(c => c.End - c.Start)).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count()}, {g.Sum(c => Ms(c.End - c.Start)):F0}, {g.Max(c => Ms(c.End - c.Start)):F0}")))}");
        GD.Print($"STAGES {name} ticks that waited for a worker: {_waits.Count}; by job (count, ms in all, worst): {string.Join(", ", _waits.GroupBy(w => w.What).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count()}, {g.Sum(w => w.Ms):F0}, {g.Max(w => w.Ms):F0}")))}");
        GD.Print($"STAGES {name} sleepers' sky lights late for creatures (nothing waited): {_game.Zone.Light.Late}, the most {_game.Zone.Light.WorstLate} ticks behind, since the world was made");
        foreach (string s in _siteSteps.Take(20)) GD.Print($"STAGES {name} slow {s}");
        foreach (string s in _townTicks.Take(20)) GD.Print($"STAGES {name} slow {s}");
        foreach (string s in _bigTicks) GD.Print($"STAGES {name} big {s}");
        _recs.Clear();
        _recOf.Clear();
        _bigTicks.Clear();
        _waits.Clear();
        _siteSteps.Clear();
        _townTicks.Clear();
    }
}
