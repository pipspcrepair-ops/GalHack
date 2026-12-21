using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PlanetSurface.Terrain;

namespace Slice.Tests;

/// <summary>
/// --split=1: where each route's main thread goes, frame by frame (<see cref="FrameSplit"/>), by system (<see cref="SystemSplit"/>
/// over the game, the zone, the wildlife and the places), and what the creatures, the streamer, the places and the engine's
/// physics had on their hands meanwhile. --live=1 lets the wildlife go about its business (the routes hold it still otherwise).
/// </summary>
public partial class PopRoute
{
    FrameSplit _frameSplit;
    SystemSplit _systemSplit;
    double[] _sections0;
    int _rays0, _paths0, _gc0, _gc1, _gc2;
    double _physicsObjects, _pairs, _creatures, _stepped, _creaturesDrawn, _siteCreatures, _siteStepped, _siteDrawn, _people, _peopleDrawn, _townMs;
    int _samplesTaken;
    double _stepMs0, _viewMs0, _think0, _move0, _rig0;

    void SplitStart()
    {
        if (!_args.ContainsKey("split")) return;
        Slice.Places.PoiPlaces.TakenDown.Clear();
        Array.Clear(Slice.Places.Place.PartMs);
        Array.Clear(Slice.Places.Place.PartWorst);
        _frameSplit ??= new FrameSplit(GetTree().Root, GetViewport().GetViewportRid());
        if (_args.TryGetValue("hitch", out string hitch)) _frameSplit.HitchMs = double.Parse(hitch, CultureInfo.InvariantCulture);
        // --deeper=1: each place split into its children by class too (heavy: a marker a child).
        // (The arms split into their own step and their looks, flashes and sounds: a body's weapon is hung in their step.)
        _systemSplit ??= new SystemSplit(_game, _game.Zone, _game.Zone.Wildlife, _game.Zone.Places) { Deeper = n => _args.ContainsKey("deeper") && n is Slice.Places.Place || n is Slice.Arms.ArmsHost };
        _frameSplit.Systems = _systemSplit;
        _frameSplit.Doing = Doing;
        _frameSplit.Events = Events;
        _game.Zone.DryWorstMs = 0;
        (_dryRedraws, _skyShown, _armsDrawn) = (_game.Zone.DryRedraws, _game.Zone.Light.Shown, _game.Zone.Arms.People.Drawn);
        _dryRedraws0 = _dryRedraws;
        _frameSplit.Reset();
        // --allocs=1: the main thread's allocations by type; --allocs=all: every thread's (the main thread's marked).
        if (_args.TryGetValue("allocs", out string allocs))
        {
            (_allocTypes ??= new AllocCensus { On = true, MainOnly = allocs != "all" }).Take();
            GalHack.Testing.AllocMeter.On = true;
            GalHack.Testing.AllocMeter.Take(1);
            _allocClock.Restart();
        }
        _systemSplit.Reset();
        var zone = _game.Zone;
        _sections0 = (double[])zone.Streamer.SectionTotals.Clone();
        _rays0 = zone.Wildlife.SightRays;
        _paths0 = zone.Wildlife.Sim.Paths + zone.Wildlife.Sites.Sum(s => s.Sim.Paths);
        (_gc0, _gc1, _gc2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        _physicsObjects = _pairs = _creatures = _stepped = _creaturesDrawn = _siteCreatures = _siteStepped = _siteDrawn = _people = _peopleDrawn = _townMs = 0;
        _samplesTaken = 0;
        var sim = zone.Wildlife.Sim;
        sim.Profile = true;
        (_stepMs0, _viewMs0, _think0, _move0, _rig0) = (zone.Wildlife.StepMs, zone.Wildlife.ViewMs, sim.ThinkMs, sim.MoveMs, sim.RigMs);
        _game.Zone.Places.ResetWorst();
        _game.Zone.Places.StageWorst.Clear();
        _game.Zone.Places.SlowSteps.Clear();
        StagesStart();
    }

    /// <summary>A sample of what is live (every third tick of a route).</summary>
    void SplitSample()
    {
        if (_frameSplit == null) return;
        var w = _game.Zone.Wildlife;
        _samplesTaken++;
        if (_args.ContainsKey("deeper") && _samplesTaken % 40 == 0) _systemSplit.MarkNew(); // places stood up since
        _physicsObjects += Performance.GetMonitor(Performance.Monitor.Physics3DActiveObjects);
        _pairs += Performance.GetMonitor(Performance.Monitor.Physics3DCollisionPairs);
        _creatures += w.Sim.Creatures.Count(c => !c.Removed);
        _stepped += w.Sim.Stepped;
        _creaturesDrawn += w.View.DrawnCount;
        foreach (var s in w.Sites)
        {
            _siteCreatures += s.Sim.Creatures.Count(c => !c.Removed);
            _siteStepped += s.Sim.Stepped;
            _siteDrawn += s.DrawnCount;
        }
        foreach (var p in _game.Zone.Places.Standing)
            if (p.Memory.Town is { } town)
            {
                _people += town.People.Count;
                _peopleDrawn += town.People.Count(q => q.View is { Visible: true });
                _townMs += town.LastTickMs;
            }
    }

    /// <summary>What was going on, for a hitch's note: the place standing up, the slowest site and town tick, the patch, the streamer.</summary>
    string Doing()
    {
        var w = _game.Zone.Wildlife;
        var site = w.Sites.MaxBy(s => s.LastStepMs);
        var town = _game.Zone.Places.Standing.Select(p => p.Memory.Town).Where(t => t != null).MaxBy(t => t.LastTickMs);
        return string.Create(CultureInfo.InvariantCulture, $"building {_game.Zone.Places.Building ?? "nothing"}, slowest site step {site?.LastStepMs ?? 0:F1} ms ({site?.Name}, {site?.Sim.Creatures.Count} creatures), slowest town tick {town?.LastTickMs ?? 0:F1} ms, patches {w.Baked}, nodes {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)}, streamer {_game.Zone.Streamer.LastFrameMs:F1} ms");
    }

    int _dryRedraws, _dryRedraws0, _skyShown, _armsDrawn;

    /// <summary>What happened in the frame just ended worth following through the frames after it: the sea's dry mask redrawn, the sky light's field sent to the shaders, weapons hung on bodies.</summary>
    string Events()
    {
        var zone = _game.Zone;
        var said = new List<string>();
        if (zone.DryRedraws != _dryRedraws)
        {
            _dryRedraws = zone.DryRedraws;
            said.Add(string.Create(CultureInfo.InvariantCulture, $"the sea's dry mask taken and shown, {zone.DryLastMs:F2} ms (made in {zone.DryWorkerMs:F1} ms on a worker)"));
        }
        if (zone.Light.Shown != _skyShown)
        {
            _skyShown = zone.Light.Shown;
            said.Add(string.Create(CultureInfo.InvariantCulture, $"sky light's field shown, {zone.Light.LastUploadMs:F2} ms"));
        }
        if (zone.Arms.People.Drawn != _armsDrawn)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"{zone.Arms.People.Drawn - _armsDrawn} weapons hung on bodies, the look for them {zone.Arms.People.LastDrawMs:F1} ms"));
            _armsDrawn = zone.Arms.People.Drawn;
        }
        if (zone.Arms.People.LastFireMs > 4 || zone.Arms.LastStepMs > 4)
            said.Add(string.Create(CultureInfo.InvariantCulture, $"the arms' step: shots {zone.Arms.LastStepMs:F1} ms, firing {zone.Arms.People.LastFireMs:F1} ms ({zone.Arms.People.LastFired} rounds)"));
        return string.Join("; ", said);
    }

    AllocCensus _allocTypes;
    readonly System.Diagnostics.Stopwatch _allocClock = new();

    /// <summary>
    /// What stands drawn at the route's end, by where it hangs (the zone's or the game's child, a level further for the
    /// wildlife) and its kind: instances visible in the tree and within their visibility range of the eye, those of them in
    /// view, how many cast shadows, and the instances their multimeshes hold.
    /// </summary>
    string DrawnCensus()
    {
        Camera3D cam = _game.Camera;
        Vector3 eye = cam.GlobalPosition;
        var groups = new Dictionary<string, (int Nodes, int InView, int Casting, long Multi)>();
        void Walk(Node n, string group)
        {
            if (n is Node3D { Visible: false }) return;
            if (n is GeometryInstance3D g)
            {
                Aabb box = g.GlobalTransform * g.GetAabb();
                float d = (box.GetCenter() - eye).Length();
                if (g.VisibilityRangeEnd <= 0f || d <= g.VisibilityRangeEnd + g.VisibilityRangeEndMargin)
                {
                    // Under the roads and the places, by what holds it too (its name without numbers): a ruin's chunk, a room's piece, a tile's mesh.
                    string key = group + " " + g.GetClass() + (group is "Infra" or "Places" ? " in " + System.Text.RegularExpressions.Regex.Replace(g.GetParent().Name.ToString(), "[-0-9@ ,()]+", "") : "");
                    var e = groups.GetValueOrDefault(key);
                    e.Nodes++;
                    if (cam.IsPositionInFrustum(box.GetCenter()) || box.HasPoint(eye) || d < box.Size.Length()) e.InView++;
                    if (g.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off) e.Casting++;
                    if (g is MultiMeshInstance3D { Multimesh: { } mm }) e.Multi += mm.VisibleInstanceCount >= 0 ? mm.VisibleInstanceCount : mm.InstanceCount;
                    groups[key] = e;
                }
            }
            // Split at the game's children, the zone's and the wildlife's.
            foreach (Node child in n.GetChildren())
                Walk(child, group ?? (child == _game.Zone || child == _game.Zone.Wildlife ? null : child.Name.ToString()));
        }
        Walk(_game, null);
        return string.Join(", ", groups.OrderByDescending(kv => kv.Value.Nodes).Take(24).Select(kv => $"{kv.Key} {kv.Value.Nodes} ({kv.Value.InView} in view, {kv.Value.Casting} casting{(kv.Value.Multi > 0 ? $", {kv.Value.Multi} in multimeshes" : "")})"));
    }

    void SplitReport(string name, int ticks)
    {
        if (_frameSplit == null) return;
        var zone = _game.Zone;
        TerrainStreamer s = zone.Streamer;
        var w = zone.Wildlife;
        double n = Math.Max(1, _samplesTaken), t = Math.Max(1, ticks);
        string sections = string.Join(", ", TerrainStreamer.SectionNames.Select((sec, i) => string.Create(CultureInfo.InvariantCulture, $"{sec} {(s.SectionTotals[i] - _sections0[i]) / Math.Max(1, _frameSplit.Frames.Count):F2}")));
        int paths = w.Sim.Paths + w.Sites.Sum(q => q.Sim.Paths) - _paths0;
        var places = _game.Zone.Places;
        GD.Print($"SPLIT {name} frames: {_frameSplit.Report()}");
        foreach (string h in _frameSplit.Hitches) GD.Print($"SPLIT {name} hitch {h}");
        foreach (string e in _frameSplit.Followed) GD.Print($"SPLIT {name} followed {e}");
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"SPLIT {name} the sea's dry mask: taken {zone.DryRedraws - _dryRedraws0} times, the worst {zone.DryWorstMs:F2} ms on the main thread"));
        double frames = Math.Max(1, _frameSplit.Frames.Count);
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"SPLIT {name} the patch's creatures, ms a frame: sim {(w.StepMs - _stepMs0) / frames:F2} (brains {(w.Sim.ThinkMs - _think0) / frames:F2}, moving {(w.Sim.MoveMs - _move0) / frames:F2}, rigs {(w.Sim.RigMs - _rig0) / frames:F2}), bodies {(w.ViewMs - _viewMs0) / frames:F2}"));
        GD.Print($"SPLIT {name} by system (cpu ms a frame): {_systemSplit.Report(18)}");
        GD.Print($"SPLIT {name} drawn at the end: {DrawnCensus()}");
        if (_allocTypes != null) GD.Print($"SPLIT {name} {(_allocTypes.MainOnly ? "the main thread" : "every thread")} allocated, by type: {_allocTypes.Take(24)}");
        GD.Print($"SPLIT {name} places' frame work, ms a frame (worst one): {string.Join(", ", Slice.Places.Place.PartNames.Select((p, i) => string.Create(CultureInfo.InvariantCulture, $"{p} {Slice.Places.Place.PartMs[i] / Math.Max(1, _frameSplit.Frames.Count):F2} ({Slice.Places.Place.PartWorst[i]:F1})")))}");
        GD.Print($"SPLIT {name} places' longest single steps: {string.Join(", ", Slice.Places.Place.PartNames.Select((p, i) => string.Create(CultureInfo.InvariantCulture, $"{p} {Slice.Places.Place.StepWorst[i]:F1} ({Slice.Places.Place.StepWhat[i] ?? "-"})")))}; looks found cold by the dressing {_game.Zone.Places.ColdLooks} (most {_game.Zone.Places.ColdWorstMs:F1} ms)");
        (_game.Zone.Places.ColdLooks, _game.Zone.Places.ColdWorstMs) = (0, 0);
        var down = Slice.Places.PoiPlaces.TakenDown;
        if (down.Count > 0) GD.Print(string.Create(CultureInfo.InvariantCulture, $"SPLIT {name} places taken down: {down.Count}, ms each mean {down.Average(d => d.Ms):F1} (most {down.Max(d => d.Ms):F1}), pieces each mean {down.Average(d => d.Pieces):F0}, longest piece {down.Max(d => d.Worst):F2} ms ({down.MaxBy(d => d.Worst).Name})"));
        down.Clear();
        Array.Clear(Slice.Places.Place.PartMs);
        Array.Clear(Slice.Places.Place.PartWorst);
        Array.Clear(Slice.Places.Place.StepWorst);
        Array.Clear(Slice.Places.Place.StepWhat);
        if (GalHack.Testing.AllocMeter.On) GD.Print($"SPLIT {name} workers allocated, MB a second by job: {GalHack.Testing.AllocMeter.Take(_allocClock.Elapsed.TotalSeconds)}");
        GD.Print(string.Create(CultureInfo.InvariantCulture,
            $"SPLIT {name} live (means): creatures in the patch {_creatures / n:F0}, stepped {_stepped / n:F0}, drawn {_creaturesDrawn / n:F0}; in {w.Sites.Count} places and caves {_siteCreatures / n:F0}, stepped {_siteStepped / n:F0}, drawn {_siteDrawn / n:F0}; " +
            $"people {_people / n:F0}, drawn {_peopleDrawn / n:F0}, their towns' ticks {_townMs / n:F2} ms; sight rays {(w.SightRays - _rays0) / t:F1} a tick, path searches {paths / t:F2} a tick; " +
            $"physics: active objects {_physicsObjects / n:F0}, collision pairs {_pairs / n:F0}, ground bodies {s.CollisionBodies}, solid flora {s.SolidColliders} in {s.SolidBodies} bodies; " +
            $"streaming ms a frame by section: {sections}; places standing {places.Standing.Count}, worst stand-up frame {places.WorstFrameMs:F1} ms, worst step {places.WorstStepMs:F1} ms " +
            $"({string.Join(", ", places.StageWorst.OrderByDescending(kv => kv.Value).Take(4).Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} {kv.Value:F1}")))}); " +
            $"collections gen0 {GC.CollectionCount(0) - _gc0}, gen1 {GC.CollectionCount(1) - _gc1}, gen2 {GC.CollectionCount(2) - _gc2}"));
        StagesReport(name);
    }
}
