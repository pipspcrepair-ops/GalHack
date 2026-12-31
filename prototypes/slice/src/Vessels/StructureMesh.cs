using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// Draws a structure with building's own chunk mesher and materials (paint, patterns, stencils,
/// grime and glass), one mesh per 16³ chunk, rebuilt only for the chunks an edit dirtied, its devices' faces apart from its
/// blocks' (<see cref="DeviceDraws"/>), and gives its light blocks real light. Presentation only: it never moves anything.
///
/// Damage redraws by way of <see cref="Queue"/>: chunks wait here and are rebuilt once a frame up
/// to a time budget, so a heavy crash spreads over a frame or two instead of hitching one.
/// </summary>
public partial class StructureMesh : Node3D
{
    /// <summary>What damage may spend redrawing in one frame, ms. One chunk always goes, so the queue always drains.</summary>
    const double BudgetMs = 5.0;

    public Structure Structure { get; private set; }

    /// <summary>Whether the structure has power, asked a few times a second: its devices' lights and screens dim without it. Null: always powered.</summary>
    public System.Func<bool> PowerSource;
    /// <summary>Does the turret anchored here hold its fire for a block of ours (<see cref="Turrets.Holding"/>)? Null: none does.</summary>
    public System.Func<Int3, bool> Holds;

    /// <summary>
    /// The light in it as worked out from the world's while it stands there (<see cref="Slice.Surface.SkyLight.Within"/>), asked every frame; null, or null asked:
    /// it goes by its own, worked out then.
    /// </summary>
    public System.Func<Slice.Surface.StructureSky> SkySource;

    /// <summary>Whether its devices show power now (the shader's per-chunk <c>powered</c>).</summary>
    public bool Powered { get; private set; } = true;

    /// <summary>What its devices' displays read, asked with the power. Null: all full.</summary>
    public System.Func<Readouts> ReadoutSource;
    /// <summary>
    /// What the display on the device anchored at a cell, its pane's middle at a point of the structure's metres, shows: each figure
    /// its kind reads, written in its place. Asked a few times a second for those near enough to be seen. Null: all dark.
    /// </summary>
    public System.Action<Int3, Vector3, Display, float[]> DisplaySource;
    /// <summary>Where a worker of its that threw is reported (its world's <see cref="Slice.Surface.SurfaceZone.Fault"/>).</summary>
    public System.Action<string, System.Exception> Fault;

    /// <summary>What its displays show now (the shader's <c>readouts</c>).</summary>
    public Readouts Readouts { get; private set; } = Readouts.Full;

    /// <summary>Sparks, chips, marks and smoke on this structure.</summary>
    public DamageFx Fx { get; private set; }

    /// <summary>Chunks rebuilt since the start, and chunks waiting (tests).</summary>
    public int Rebuilt { get; private set; }
    public int Waiting => _waiting.Count;

    /// <summary>What damage cost in the last frame that had any, ms: applying its hits and redrawing (tests).</summary>
    public double LastFrameMs { get; private set; }

    readonly HashSet<Int3> _waiting = new();
    /// <summary>Each chunk's blocks, and its devices under them.</summary>
    readonly Dictionary<Int3, (MeshInstance3D Blocks, DeviceDraws Devices)> _chunks = new();
    /// <summary>What its solid faces are drawn with: the blocks' material, with the light in this structure (<see cref="Slice.Surface.StructureSky.Light"/>).</summary>
    ShaderMaterial _opaque;
    /// <summary>Scratch for the chunks built at once (<see cref="Remesh"/>), kept for the next.</summary>
    static readonly List<ChunkMeshData> _scratch = new();
    /// <summary>The pieces its devices' own state moves (a spin up and down, a turret's aim, a door's leaf), every chunk's, by anchor.</summary>
    List<KeyValuePair<Int3, DeviceDraws.Moving>> _own = new();
    /// <summary>Its own light, and which of its cells its lamps are seen from.</summary>
    Slice.Surface.StructureSky _sky = new();
    /// <summary>The light its blocks are drawn in: its own, or the world's in it (<see cref="SkySource"/>).</summary>
    Slice.Surface.StructureSky _lit = new();
    /// <summary>The structure's <see cref="Structure.LightWays"/> its lamps' cells were last worked out for, and its own daylight (not worked out while it has the world's).</summary>
    int _lampWays = -1, _dayWays = -1;
    /// <summary>Its <see cref="Structure.DoorWays"/> then.</summary>
    int _doorWays = -1;
    double _sinceLit, _sinceTold;
    StructureDiagram _diagram;
    /// <summary>How far its light has turned to what it is from what it was before it last changed (<c>dark_turn</c>).</summary>
    float _turned = 1f;
    /// <summary>The same for which cells its lamps are seen from (<c>lamp_turn</c>).</summary>
    float _lampsTurned = 1f;
    /// <summary>Its light being flooded on a worker, from the structure as it stood at <see cref="_lampWays"/>.</summary>
    Task<Slice.Surface.StructureSky> _flood;
    /// <summary>The last flood threw.</summary>
    bool _unlit;

    /// <param name="deferred">Draw its chunks over the next frames, within the frame's budget (a whole structure set down at once), not all now.</param>
    /// <param name="day">The daylight in it, flooded on a worker as it stands now (<see cref="Readied"/>); flooded here if there is none.</param>
    public void Setup(Structure structure, bool deferred = false, Slice.Surface.StructureSky day = null)
    {
        Structure = structure;
        LetGo();
        foreach (var (blocks, _) in _chunks.Values) blocks.QueueFree();
        _chunks.Clear();
        _own.Clear();
        if (Fx == null)
        {
            Fx = new DamageFx { Name = "DamageFx" };
            AddChild(Fx);
        }
        Fx.Setup(structure);
        _opaque = BlockMaterials.OwnOpaque();
        _lampOwn = Slice.Surface.LampSight.NumberFor(this);
        _opaque.SetShaderParameter("lamp_own", (float)_lampOwn);
        (_flood, _unlit) = (null, false);
        (_looking, _lookedBy, _inSight) = (null, null, null);
        _lampWays = _dayWays = structure.LightWays;
        _doorWays = structure.DoorWays;
        (_turned, _lampsTurned) = (1f, 1f);
        _edited.Clear();
        _editedOnes.Remove(this);
        foreach (Lamp l in _lamps.Concat(_spots)) l.Node?.QueueFree(); // (the last structure's, if this drew another)
        _lamps.Clear();
        _out.Clear();
        _spots.Clear();
        ListLamps();
        // The daylight in it is there from its first frame; which cells each lamp is seen from follows from the worker, and its lamps wait for that.
        var cells = new CellMap(structure);
        _sky = day ?? new Slice.Surface.StructureSky().Flood(cells);
        _lit = _sky;
        _lit.Light(_opaque);
        if (_lamps.Count + _out.Count > 0) Flood(cells, day: false);
        if (!deferred) Remesh(structure.Chunks.Keys.Select(c => (this, c)).ToList());
        else _waiting.UnionWith(structure.Chunks.Keys);
        UpdateLights();
    }

    /// <summary>Chunks to redraw soon: their blocks wore away or healed, and nothing else about them changed.</summary>
    public void Queue(IEnumerable<Int3> chunks)
    {
        _waiting.UnionWith(chunks);
        _diagram?.Changed(chunks);
    }

    public override void _Process(double delta)
    {
        DrawEdited();
        _clock += delta;
        AnimateLights();
        if (_warming.Count > 0) Settle();
        Spin((float)delta);
        Slide();
        Stand();
        long start = Stopwatch.GetTimestamp();
        int rebuilt = Rebuilt, queued = _waiting.Count;
        if (_turned < 1f) _opaque.SetShaderParameter("dark_turn", _turned = Turned(_turned, delta));
        if (_lampsTurned < 1f) _opaque.SetShaderParameter("lamp_turn", _lampsTurned = Turned(_lampsTurned, delta));
        if (_flood is { IsCompleted: true } done)
        {
            _flood = null; // (first: one that threw must not stand in the way of the next)
            if (_unlit = done.IsFaulted) Fault?.Invoke("the daylight in its rooms", done.Exception); // (lit as it was till it next changes)
            else if ((_sky = done.Result).Shine(_opaque)) _opaque.SetShaderParameter("lamp_turn", _lampsTurned = 0f);
            Number();
            UpdateLights(); // (a lamp just set down has waited for this)
        }
        _worlds = SkySource?.Invoke();
        if (Structure != null && (Structure.DoorWays != _doorWays || _worlds == null && _dayWays != _lampWays)) Relight(); // a door moves, or it has set off: its light with it
        TurnTo(_worlds ?? (_dayWays == _lampWays && _flood == null ? _sky : _lit), delta); // (one that set off keeps the world's till its own is there)
        // Blocks shot away let daylight in: redone a few times a second, not once a hit.
        if ((_sinceLit += delta) > 0.25)
        {
            Relight();
            UpdateLights();
        }
        // What it shows of its state, on a clock of its own: an edit starts the light's again, and one that is shot at or built on without a pause would show nothing new.
        if ((_sinceTold += delta) > 0.25)
        {
            _sinceTold = 0;
            if (PowerSource != null && PowerSource() != Powered) ShowAll("powered", Powered = !Powered);
            if (ReadoutSource != null && ReadoutSource() is var now && now != Readouts)
            {
                Readouts = now;
                foreach (var (_, devices) in _chunks.Values)
                    foreach (GeometryInstance3D g in devices.Nodes) BlockMaterials.SetReadouts(g, now);
            }
            if (_diagram != null && !Displays.Any(d => d.Display.Pane.Shows.Views.Count > 0)) LetGo();
            TellDisplays();
        }
        _diagram?.Step();
        if (_waiting.Count > 0 && !Held) DrainShared();
        if (Rebuilt != rebuilt || queued > 0) LastFrameMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    /// <summary>Its displays, each by its device's anchor, and what each was last told (tests).</summary>
    public IEnumerable<(Int3 Anchor, DeviceDraws.Showing Display)> Displays => _chunks.Values.SelectMany(c => c.Devices.Displays).SelectMany(d => d.Value.Select(s => (d.Key, s)));

    /// <summary>Displays read, values handed to them, and the ms it took, since the start (tests).</summary>
    public (int Read, int Told, double Ms) DisplayWork { get; private set; }

    /// <summary>The diagram its boards show, made when the first of them is seen and let go with the last; null while it has none.</summary>
    public StructureDiagram Diagram => _diagram;

    void LetGo()
    {
        _diagram?.Dispose();
        _diagram = null;
    }

    /// <summary>Reads what each display near enough to the eye shows, and hands it what changed: no mesh is touched.</summary>
    void TellDisplays()
    {
        if (DisplaySource == null || !Powered || GalHack.View.Viewer.Of(this) is not { } eye) return;
        long started = Stopwatch.GetTimestamp();
        Vector3 from = default;
        bool any = false, drawn = false;
        var (read, told, ms) = DisplayWork;
        foreach (var (_, devices) in _chunks.Values)
            foreach (var (anchor, displays) in devices.Displays)
                foreach (DeviceDraws.Showing d in displays)
                {
                    if (!any) (any, from) = (true, GlobalTransform.AffineInverse() * eye.GlobalPosition);
                    if (from.DistanceTo(d.Pane.Middle) > DisplayArt.Seen) continue;
                    if (d.Pane.Shows.Views.Count > 0)
                    {
                        drawn = true;
                        d.Node.MaterialOverride = (_diagram ??= new StructureDiagram(Structure, Fault)).Material(d.Pane.Shows);
                    }
                    float[] now = Figures.Blank();
                    DisplaySource(anchor, d.Pane.Middle, d.Pane.Shows, now);
                    read++;
                    told += DisplayArt.Show(d.Node, now, d.Shown);
                    d.Shown = now;
                }
        if (drawn) _diagram.Refresh();
        DisplayWork = (read, told, ms + Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>The world's light in it, as of this frame.</summary>
    Slice.Surface.StructureSky _worlds;

    static float Turned(float turned, double delta) => MathF.Min(1f, turned + (float)delta / Slice.Surface.SkyLight.Turn);

    /// <summary>Draws its blocks in another light, turned to from the one they are in, once that has turned from the last. It sets out this frame, as the world's field does (SkyLight), so the two turn in step.</summary>
    void TurnTo(Slice.Surface.StructureSky light, double delta)
    {
        if (light == _lit || _turned < 1f) return;
        bool same = light.SameDay(_lit);
        if (!same && !light.Light(_opaque, _lit)) return;
        _lit = light;
        if (same) return;
        _opaque.SetShaderParameter("dark_turn", _turned = Turned(0f, delta));
    }

    static ulong _drawFrame;
    static double _drawSpent;

    /// <summary>
    /// Redraws waiting chunks within the frame's budget, every structure's together: a zone that arrives with many wrecks to
    /// draw (a warp's destination) shares the one budget rather than each spending it.
    /// </summary>
    void DrainShared()
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame != _drawFrame) (_drawFrame, _drawSpent) = (frame, 0.0);
        if (_drawSpent >= BudgetMs) return;
        long started = Stopwatch.GetTimestamp();
        DrainQueue(BudgetMs - _drawSpent);
        _drawSpent += (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
    }
    /// <summary>Redraws waiting chunks, until the frame's budget is spent.</summary>
    public void DrainQueue(double budgetMs = BudgetMs)
    {
        long start = Stopwatch.GetTimestamp();
        int done = 0;
        var chunks = new List<Int3>(_waiting);
        foreach (Int3 c in chunks)
        {
            double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (done > 0 && ms > budgetMs) break;
            Remesh(new[] { (this, c) });
            done++;
        }
        if (done > 0) UpdateLights(); // a lamp switched on or off has its real light follow
    }

    /// <summary>All of it shown one way together (its devices' lights dim or light up with the power): one value a drawing, nothing rebuilt.</summary>
    void ShowAll(string parameter, bool on)
    {
        foreach (var (blocks, devices) in _chunks.Values)
            foreach (GeometryInstance3D g in devices.Nodes.Prepend(blocks)) g.SetInstanceShaderParameter(parameter, on ? 1f : 0f);
    }

    /// <summary>A new chunk's or device's drawing, shown as the rest is.</summary>
    void ShowNew(GeometryInstance3D m)
    {
        if (!Powered) m.SetInstanceShaderParameter("powered", 0f);
        if (Readouts != Readouts.Full) BlockMaterials.SetReadouts(m, Readouts);
    }

    /// <summary>Is its own light worked out for the structure as it stands, with no flood of it still to come back, nor the last one failed?</summary>
    public bool Relit => _flood == null && !_unlit && (Structure == null || Structure.LightWays == _lampWays && (_worlds != null || _dayWays == _lampWays));

    /// <summary>
    /// If a block or a door of the structure changed what light gets through, floods its light again on a worker, once the last has turned: its blocks' material has it
    /// once it is done (<see cref="_Process"/>). While it has the world's, only its lamps are looked at again.
    /// </summary>
    void Relight()
    {
        _sinceLit = 0;
        if (_flood != null || _lampsTurned < 1f || Structure == null) return;
        bool day = _worlds == null;
        if (day && _turned < 1f) return;
        if (Structure.LightWays == _lampWays && (!day || _dayWays == _lampWays)) return;
        (_lampWays, _doorWays) = (Structure.LightWays, Structure.DoorWays);
        if (day) _dayWays = _lampWays;
        if (_lampsVersion != Structure.Version) ListLamps();
        Flood(new CellMap(Structure), day);
    }

    /// <summary>Its light, its lamps' with it, on a worker.</summary>
    void Flood(CellMap cells, bool day)
    {
        Slice.Surface.StructureSky lit = _sky;
        List<Slice.Surface.LampAt> lamps = LampsAt();
        _flood = Task.Run(() => lit.Flood(cells, lamps, day));
    }

    /// <summary>The chunks edited since a frame was last drawn, and the structures they are of: drawn together before the next is (<see cref="DrawEdited"/>).</summary>
    readonly HashSet<Int3> _edited = new();
    /// <summary>Chunks with a lamp warming up: drawn again once it is warm.</summary>
    readonly HashSet<Int3> _warming = new();
    static readonly List<StructureMesh> _editedOnes = new();

    /// <summary>Drawn as it was, whatever of it changes, until this is off again: what broke off it is drawn by it till it has a body and a look of its own (<see cref="Vessel.Parting"/>).</summary>
    public bool Held;

    /// <summary>After an edit: the chunks it changed are in the next frame drawn, lit as they were (the light follows), with the lamps.</summary>
    public void Rebuild(IEnumerable<Int3> chunks)
    {
        if (_edited.Count == 0) _editedOnes.Add(this);
        _edited.UnionWith(chunks);
        _diagram?.Changed(chunks);
    }

    /// <summary>Every edit of every structure since the last frame, at once: one chunk edited twice is drawn once, and four structures' chunks are four cores' work.</summary>
    static void DrawEdited()
    {
        if (_editedOnes.Count == 0) return;
        _editedOnes.RemoveAll(m => !IsInstanceValid(m) || m.IsQueuedForDeletion());
        List<StructureMesh> now = _editedOnes.FindAll(m => !m.Held);
        if (now.Count == 0) return;
        Remesh(now.SelectMany(m => m._edited.Select(c => (m, c))).ToList());
        foreach (StructureMesh m in now)
        {
            m._edited.Clear();
            m.Relight();
            m.UpdateLights();
        }
        _editedOnes.RemoveAll(m => !m.Held);
    }

    /// <summary>
    /// Draws chunks again now: their triangles worked out and laid out as the engine keeps them on as many cores as there are (<see cref="Crew"/>),
    /// one chunk's shared out among them as several chunks are (the wide frigate's fullest took one hand 12 ms, and 6 more to hand over); their
    /// meshes made here.
    /// </summary>
    static void Remesh(IReadOnlyList<(StructureMesh Of, Int3 Chunk)> chunks)
    {
        while (_scratch.Count < chunks.Count) _scratch.Add(new ChunkMeshData());
        DeviceDraws[] devices = chunks.Select(c => c.Of.Drawn(c.Chunk).Devices).ToArray();
        var surfaces = new Godot.Collections.Array[chunks.Count];
        Crew.Run(chunks.Count, i =>
        {
            ChunkMesher.Blocks(chunks[i].Of.Structure, chunks[i].Chunk, _scratch[i], colliders: false, Crew.Run);
            surfaces[i] = ChunkMesher.Surfaces(_scratch[i], chunks[i].Of._opaque, Crew.Run);
            devices[i]?.Work(_scratch[i].Devices, Crew.Run);
        });
        for (int i = 0; i < chunks.Count; i++)
        {
            chunks[i].Of._waiting.Remove(chunks[i].Chunk);
            chunks[i].Of.Draw(chunks[i].Chunk, _scratch[i], surfaces[i]);
        }
        if (_scratch.Count > Kept) _scratch.RemoveRange(Kept, _scratch.Count - Kept); // (a whole structure's at once, set down: not kept)
    }

    /// <summary>The most scratch kept: a few edits' worth.</summary>
    const int Kept = 16;

    void Draw(Int3 chunk, ChunkMeshData built, Godot.Collections.Array surfaces)
    {
        Rebuilt++;
        if (!Structure.Chunks.ContainsKey(chunk))
        {
            if (_chunks.Remove(chunk, out var gone)) gone.Blocks.QueueFree();
            ListOwn();
            Fx?.Smoke(chunk, built.Smoking);
            return;
        }
        var drawn = Drawn(chunk);
        drawn.Blocks.Mesh = ChunkMesher.ToMesh(built, surfaces);
        drawn.Devices.Show();
        if (drawn.Devices.Warm.Count > 0) _warming.Add(chunk); // (drawn again once its lamps are warm, without the warm-up)
        ListOwn();
        Slide();
        Fx?.Smoke(chunk, built.Smoking);
    }

    /// <summary>What a chunk is drawn with, new if it wasn't drawn yet; none if the structure has nothing there.</summary>
    (MeshInstance3D Blocks, DeviceDraws Devices) Drawn(Int3 chunk)
    {
        if (!Structure.Chunks.ContainsKey(chunk)) return default;
        if (_chunks.TryGetValue(chunk, out var drawn)) return drawn;
        var blocks = new MeshInstance3D { Name = $"Chunk{chunk.X}_{chunk.Y}_{chunk.Z}", ProcessMode = ProcessModeEnum.Disabled }; // never processes: a zone's mode passes it by (StructureShapes)
        AddChild(blocks);
        ShowNew(blocks);
        return _chunks[chunk] = (blocks, new DeviceDraws(blocks, Structure.Grid.CellSize, _opaque, ShowNew));
    }

    void ListOwn() => _own = _chunks.Values.SelectMany(c => c.Devices.Own).ToList();

    /// <summary>Each door's leaf drawn as far open as it stands between the last two ticks; right back, it is all in its frame and not drawn (a lid is, where it lies open).</summary>
    void Slide()
    {
        if (_own.Count == 0) return;
        float between = (float)Engine.GetPhysicsInterpolationFraction();
        foreach (var (anchor, leaf) in _own)
        {
            if (!leaf.Leaf) continue;
            float open = Structure.AjarAt(anchor, between);
            if (open == leaf.Open) continue;
            leaf.Open = open;
            leaf.Set("spool_clock", open);
            foreach (GeometryInstance3D n in leaf.Nodes) n.Visible = open < 1f || leaf.Stays; // (a lid is drawn open too, swung and slid round)
        }
    }

    /// <summary>Each landing leg drawn as it stands between the last two ticks.</summary>
    void Stand()
    {
        if (_own.Count == 0) return;
        float between = (float)Engine.GetPhysicsInterpolationFraction();
        foreach (var (anchor, part) in _own)
            if (part.Leg != null) part.StandAt(Structure.LegAt(anchor, between));
    }

    /// <summary>Turns each spinning part's pieces by its clock (the vessel's power tick runs the spin) and each turret's by its aim, and sounds the whirrs.</summary>
    void Spin(float dt)
    {
        if (_own.Count == 0 && _spin.Count == 0) return;
        foreach (string f in _spin.Keys.ToList()) _spin[f] = default;
        float cell = Structure.Grid.CellSize;
        foreach (var (anchor, part) in _own)
        {
            if (part.Leaf || part.Leg != null) continue;
            if (Structure.AimOf(anchor) is var (yaw, pitch))
            {
                part.Set("aim_yaw", yaw);
                part.Set("aim_pitch", pitch);
                bool holds = Holds?.Invoke(anchor) == true;
                if (holds != part.Holds) part.Set("holds", (part.Holds = holds) ? 1f : 0f);
            }
            if (Structure.SpoolAt(anchor) is not Spooling sp || !Structure.TryGet(anchor, out Block b)) continue;
            if (part.Clock != sp.Clock) part.Set("spool_clock", (float)(part.Clock = sp.Clock));
            if (!sp.Spool.Worked) continue; // only a tool worked is heard
            string f = Structure.TypeOf(b).Function;
            var (speed, n, at) = _spin.GetValueOrDefault(f);
            _spin[f] = (speed + sp.Speed, n + 1, at + new Vector3(anchor.X + 0.5f, anchor.Y + 0.5f, anchor.Z + 0.5f) * cell);
        }
        foreach (var (f, (speed, n, at)) in _spin)
        {
            float mean = n == 0 ? 0f : speed / n;
            if (!_whirrs.TryGetValue(f, out AudioStreamPlayer3D p))
            {
                if (mean <= 0.01f) continue;
                AddChild(p = _whirrs[f] = new AudioStreamPlayer3D { Name = $"Whirr_{f}", Stream = Wildlife.ProceduralAudio.Whirr, UnitSize = 6f, MaxDistance = 80f });
            }
            if (mean <= 0.01f) { if (p.Playing) p.Stop(); continue; }
            p.Position = at / n;
            p.PitchScale = 0.45f + 0.75f * mean;
            p.VolumeDb = Mathf.LinearToDb(mean) - 4f;
            if (!p.Playing) p.Play();
        }
    }

    /// <summary>Each function's spinning parts this frame: their speeds summed, how many, and their middles summed (local).</summary>
    readonly Dictionary<string, (float Speed, int N, Vector3 At)> _spin = new(StringComparer.Ordinal);
    /// <summary>One whirr per function of spinning part (drills, harvesters), at their middle, its pitch and loudness by their mean speed.</summary>
    readonly Dictionary<string, AudioStreamPlayer3D> _whirrs = new(StringComparer.Ordinal);

    /// <summary>Is the whirr of a function's spinning parts sounding (tests)?</summary>
    public bool Whirring(string function) => _whirrs.TryGetValue(function, out AudioStreamPlayer3D p) && IsInstanceValid(p) && p.Playing;

    /// <summary>Each chunk whose lamps have all warmed up is drawn again without their warm-up (so none replays it an hour on, when the clock comes round).</summary>
    void Settle()
    {
        List<Int3> warm = null;
        foreach (Int3 chunk in _warming)
            if (!_chunks.TryGetValue(chunk, out var drawn) || drawn.Devices.Warm.Values.All(from => DeviceDraws.Since(from) > LightSettings.WarmUp))
                (warm ??= new()).Add(chunk);
        if (warm == null) return;
        _warming.ExceptWith(warm);
        Rebuild(warm.Where(_chunks.ContainsKey));
    }
}
