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
/// grime and glass), one mesh per 16³ chunk, rebuilt only for the chunks an edit dirtied, and
/// gives its light blocks real light. Presentation only: it never moves anything.
///
/// Damage redraws by way of <see cref="Queue"/>: chunks wait here and are rebuilt once a frame up
/// to a time budget, so a heavy crash spreads over a frame or two instead of hitching one.
/// </summary>
public partial class StructureMesh : Node3D
{
    const int MaxLights = 8, MaxSpots = 6;

    /// <summary>What damage may spend redrawing in one frame, ms. One chunk always goes, so the queue always drains.</summary>
    const double BudgetMs = 5.0;

    public Structure Structure { get; private set; }

    /// <summary>Whether the structure has power, asked a few times a second: its devices' lights and screens dim without it. Null: always powered.</summary>
    public System.Func<bool> PowerSource;

    /// <summary>Whether it stands in the world's own light (<see cref="Slice.Surface.SkyLight.Stands"/>), asked with the power: that light then says how dark it is inside, not the dark baked into it. Null: never.</summary>
    public System.Func<bool> SkySource;
    bool _inSky;

    /// <summary>Whether its devices show power now (the shader's per-chunk <c>powered</c>).</summary>
    public bool Powered { get; private set; } = true;

    /// <summary>Sparks, chips, marks and smoke on this structure.</summary>
    public DamageFx Fx { get; private set; }

    /// <summary>Chunks rebuilt since the start, and chunks waiting (tests).</summary>
    public int Rebuilt { get; private set; }
    public int Waiting => _waiting.Count;

    /// <summary>What damage cost in the last frame that had any, ms: applying its hits and redrawing (tests).</summary>
    public double LastFrameMs { get; private set; }

    readonly HashSet<Int3> _waiting = new();
    readonly Dictionary<Int3, MeshInstance3D> _chunks = new();
    /// <summary>Each part's pieces moved by its own state (a spin up and down, a turret's aim, a door's leaf), by anchor: an instance of its own under its chunk.</summary>
    readonly Dictionary<Int3, MeshInstance3D> _own = new();
    /// <summary>Scratch for the chunks built at once (<see cref="Remesh"/>), kept for the next.</summary>
    static readonly List<ChunkMeshData> _scratch = new();
    /// <summary>The doors' leaves among them, and how far open each is drawn.</summary>
    readonly Dictionary<Int3, Leaf> _leaves = new();
    sealed class Leaf { public MeshInstance3D Mesh; public float Open; }
    readonly List<Light3D> _lights = new();

    /// <summary>Its real lights fade out where far points take over (FarLights' one hand-off): a vessel whose lamps are also far points.</summary>
    public bool HandOff
    {
        get => _handOff;
        set
        {
            _handOff = value;
            if (value) foreach (Light3D l in _lights) PlanetSurface.Poi.FarLights.HandOff(l);
        }
    }
    bool _handOff;
    /// <summary>Every lit lamp and spotlight, as of the structure's version they were listed at.</summary>
    List<(Int3 pos, Block block)> _lamps, _spots;
    int _lampsVersion = -1;
    readonly List<LightSettings> _lightSettings = new();
    string _lightKey = "";
    Slice.Surface.StructureSky _sky = new();
    int _litVersion = -1;
    double _sinceLit;
    /// <summary>Its light being flooded on a worker, from the structure as it stood at <see cref="_litVersion"/>.</summary>
    Task<(Slice.Surface.StructureSky Sky, HashSet<Int3> Changed)> _flood;

    /// <param name="deferred">Draw its chunks over the next frames, within the frame's budget (a whole structure set down at once), not all now.</param>
    public void Setup(Structure structure, bool deferred = false)
    {
        Structure = structure;
        foreach (MeshInstance3D m in _chunks.Values) m.QueueFree();
        _chunks.Clear();
        _own.Clear();
        _leaves.Clear();
        if (Fx == null)
        {
            Fx = new DamageFx { Name = "DamageFx" };
            AddChild(Fx);
        }
        Fx.Setup(structure);
        _sky = new Slice.Surface.StructureSky().Flood(new CellMap(structure)).Sky;
        _flood = null;
        _litVersion = structure.Version;
        _edited.Clear();
        _editedOnes.Remove(this);
        if (!deferred) Remesh(structure.Chunks.Keys.Select(c => (this, c)).ToList());
        else _waiting.UnionWith(structure.Chunks.Keys);
        UpdateLights();
    }

    /// <summary>Chunks to redraw soon: their blocks wore away or healed, and nothing else about them changed.</summary>
    public void Queue(IEnumerable<Int3> chunks) => _waiting.UnionWith(chunks);

    public override void _Process(double delta)
    {
        DrawEdited();
        AnimateLights();
        Spin((float)delta);
        Slide();
        long start = Stopwatch.GetTimestamp();
        int rebuilt = Rebuilt, queued = _waiting.Count;
        if (_flood is { IsCompleted: true })
        {
            (_sky, HashSet<Int3> changed) = _flood.Result;
            _flood = null;
            _waiting.UnionWith(changed);
        }
        // Blocks shot away let daylight in: redone a few times a second, not once a hit.
        if ((_sinceLit += delta) > 0.25)
        {
            Relight();
            if (PowerSource != null && PowerSource() != Powered) ShowAll("powered", Powered = !Powered);
            if (SkySource != null && SkySource() != _inSky) ShowAll("in_sky", _inSky = !_inSky);
            UpdateLights();
        }
        if (_waiting.Count > 0) DrainShared();
        if (Rebuilt != rebuilt || queued > 0) LastFrameMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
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

    /// <summary>All of it shown one way together (its devices' lights dim or light up with the power): one value per chunk, nothing rebuilt.</summary>
    void ShowAll(string parameter, bool on)
    {
        foreach (MeshInstance3D m in _chunks.Values.Concat(_own.Values).Where(IsInstanceValid)) m.SetInstanceShaderParameter(parameter, on ? 1f : 0f);
    }

    /// <summary>A new chunk's or part's mesh, shown as the rest is.</summary>
    void ShowNew(MeshInstance3D m)
    {
        if (!Powered) m.SetInstanceShaderParameter("powered", 0f);
        if (_inSky) m.SetInstanceShaderParameter("in_sky", 1f);
    }

    /// <summary>If the structure changed, floods its light again on a worker: the chunks where it moved are drawn again once it is done (<see cref="_Process"/>).</summary>
    void Relight()
    {
        _sinceLit = 0;
        if (_flood != null || Structure == null || Structure.Version == _litVersion) return;
        _litVersion = Structure.Version;
        Slice.Surface.StructureSky lit = _sky;
        var cells = new CellMap(Structure);
        _flood = Task.Run(() => lit.Flood(cells));
    }

    /// <summary>The chunks edited since a frame was last drawn, and the structures they are of: drawn together before the next is (<see cref="DrawEdited"/>).</summary>
    readonly HashSet<Int3> _edited = new();
    static readonly List<StructureMesh> _editedOnes = new();

    /// <summary>After an edit: the chunks it changed are in the next frame drawn, lit as they were (the light follows), with the lamps.</summary>
    public void Rebuild(IEnumerable<Int3> chunks)
    {
        if (_edited.Count == 0) _editedOnes.Add(this);
        _edited.UnionWith(chunks);
    }

    /// <summary>Every edit of every structure since the last frame, at once: one chunk edited twice is drawn once, and four structures' chunks are four cores' work.</summary>
    static void DrawEdited()
    {
        if (_editedOnes.Count == 0) return;
        _editedOnes.RemoveAll(m => !IsInstanceValid(m) || m.IsQueuedForDeletion());
        Remesh(_editedOnes.SelectMany(m => m._edited.Select(c => (m, c))).ToList());
        foreach (StructureMesh m in _editedOnes)
        {
            m._edited.Clear();
            m.Relight();
            m.UpdateLights();
        }
        _editedOnes.Clear();
    }

    /// <summary>Draws chunks again now: their triangles on as many cores as there are (<see cref="Crew"/>), what is drawn set here.</summary>
    static void Remesh(IReadOnlyList<(StructureMesh Of, Int3 Chunk)> chunks)
    {
        while (_scratch.Count < chunks.Count) _scratch.Add(new ChunkMeshData());
        Crew.Run(chunks.Count, i =>
        {
            ChunkMesher.Build(chunks[i].Of.Structure, chunks[i].Chunk, _scratch[i], colliders: false);
            chunks[i].Of._sky.Bake(_scratch[i].Opaque);
            foreach (MeshBuffers own in _scratch[i].Own.Values) chunks[i].Of._sky.Bake(own);
        });
        for (int i = 0; i < chunks.Count; i++)
        {
            chunks[i].Of._waiting.Remove(chunks[i].Chunk);
            chunks[i].Of.Draw(chunks[i].Chunk, _scratch[i]);
        }
        if (_scratch.Count > Kept) _scratch.RemoveRange(Kept, _scratch.Count - Kept); // (a whole structure's at once, set down: not kept)
    }

    /// <summary>The most scratch kept: a few edits' worth.</summary>
    const int Kept = 16;

    void Draw(Int3 chunk, ChunkMeshData built)
    {
        Rebuilt++;
        if (!Structure.Chunks.ContainsKey(chunk))
        {
            if (_chunks.Remove(chunk, out MeshInstance3D gone)) gone.QueueFree();
            Fx?.Smoke(chunk, built.Smoking);
            return;
        }
        if (!_chunks.TryGetValue(chunk, out MeshInstance3D mesh))
        {
            mesh = new MeshInstance3D { Name = $"Chunk{chunk.X}_{chunk.Y}_{chunk.Z}", ProcessMode = ProcessModeEnum.Disabled }; // never processes: a zone's mode passes it by (StructureShapes)
            AddChild(mesh);
            ShowNew(mesh);
            _chunks[chunk] = mesh;
        }
        mesh.Mesh = ChunkMesher.ToMesh(built, ownApart: true);
        foreach (var (anchor, old) in _own.Where(e => !IsInstanceValid(e.Value) || e.Value.GetParent() == mesh).ToList())
        {
            if (IsInstanceValid(old)) old.QueueFree();
            _own.Remove(anchor);
            _leaves.Remove(anchor);
        }
        foreach (var (anchor, buffers) in built.Own)
        {
            var part = new MeshInstance3D { Name = $"Spool{anchor.X}_{anchor.Y}_{anchor.Z}", Mesh = ChunkMesher.ToMesh(buffers), ProcessMode = ProcessModeEnum.Disabled };
            mesh.AddChild(part);
            ShowNew(part);
            BlockMaterials.SetAim(part, buffers);
            _own[anchor] = part;
            if (buffers.Leaf) _leaves[anchor] = new Leaf { Mesh = part };
        }
        Slide();
        Fx?.Smoke(chunk, built.Smoking);
    }

    /// <summary>Each door's leaf drawn as far open as it stands between the last two ticks; right back, it is all in its frame and not drawn.</summary>
    void Slide()
    {
        if (_leaves.Count == 0) return;
        float between = (float)Engine.GetPhysicsInterpolationFraction();
        foreach (var (anchor, leaf) in _leaves)
        {
            float open = Structure.AjarAt(anchor, between);
            if (open == leaf.Open || !IsInstanceValid(leaf.Mesh)) continue;
            leaf.Open = open;
            leaf.Mesh.SetInstanceShaderParameter("spool_clock", open);
            leaf.Mesh.Visible = open < 1f;
        }
    }

    /// <summary>Turns each spinning part's pieces by its clock (the vessel's power tick runs the spin) and each turret's by its aim, and sounds the whirrs.</summary>
    void Spin(float dt)
    {
        if (_own.Count == _leaves.Count) return;
        foreach (string f in _spin.Keys.ToList()) _spin[f] = default;
        float cell = Structure.Grid.CellSize;
        foreach (var (anchor, part) in _own)
        {
            if (_leaves.ContainsKey(anchor) || !IsInstanceValid(part)) continue;
            if (Structure.AimOf(anchor) is var (yaw, pitch))
            {
                part.SetInstanceShaderParameter("aim_yaw", yaw);
                part.SetInstanceShaderParameter("aim_pitch", pitch);
            }
            if (Structure.SpoolAt(anchor) is not Spooling sp || !Structure.TryGet(anchor, out Block b)) continue;
            part.SetInstanceShaderParameter("spool_clock", (float)sp.Clock);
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

    /// <summary>The real lights follow their glow: the same intensity and colour the shader draws, from the same clock.</summary>
    void AnimateLights()
    {
        if (_lights.Count == 0) return;
        double now = BlockMaterials.LampClock;
        for (int i = 0; i < _lights.Count && i < _lightSettings.Count; i++)
        {
            LightSettings s = _lightSettings[i];
            if (s.Anim == LightAnim.Steady) continue;
            _lights[i].LightEnergy = 1.4f * s.Intensity(now);
            _lights[i].LightColor = ChunkMesher.Rgb(s.ColorAt(now));
        }
    }

    /// <summary>
    /// The real lights while it has power: the structure's lit lamps nearest whoever is looking (all of them on a small craft; on a capital hull, the
    /// few round the camera, so the room you stand in is lit by its own lamps), redone as the camera moves.
    /// </summary>
    void UpdateLights()
    {
        if (_lamps == null || _lampsVersion != Structure.Version)
        {
            _lamps = new();
            _spots = new();
            foreach (var (p, b) in Structure.Devices())
            {
                BlockType t = Structure.TypeOf(b);
                if (t.IsLight && !b.Off) _lamps.Add((p, b));
                else if (t.IsSpotlight && !b.Off) _spots.Add((p, b));
            }
            _lampsVersion = Structure.Version;
        }
        // No power, no light: its lamps are dark until something runs them.
        var lights = Powered ? _lamps : new List<(Int3 pos, Block block)>();
        var spots = Powered ? _spots.Take(MaxSpots).ToList() : new List<(Int3 pos, Block block)>();
        if (lights.Count > MaxLights)
        {
            Vector3 eye = GalHack.View.Viewer.Of(this) is { } camera ? ToLocal(camera.GlobalPosition) / Structure.Grid.CellSize : Vector3.Zero; // no viewer: from its middle
            lights = lights.OrderBy(l => new Vector3(l.pos.X, l.pos.Y, l.pos.Z).DistanceSquaredTo(eye)).Take(MaxLights).ToList();
        }
        string key = string.Join(";", lights.ConvertAll(l => $"{l.pos}/{l.block.Rot}/{Structure.LightAt(l.pos).ToText()}")) + "|" + string.Join(";", spots.ConvertAll(l => $"{l.pos}/{l.block.Rot}"));
        if (key == _lightKey) return;
        _lightKey = key;
        foreach (Light3D l in _lights) l.QueueFree();
        _lights.Clear();
        _lightSettings.Clear();
        float cell = Structure.Grid.CellSize;
        foreach (var (pos, block) in lights)
        {
            System.Numerics.Vector3 out_ = Orientations.Matrix(block.Rot).Apply(new System.Numerics.Vector3(0, 0, -0.6f));
            var light = new OmniLight3D
            {
                Position = (new Vector3(pos.X, pos.Y, pos.Z) + new Vector3(out_.X, out_.Y, out_.Z)) * cell,
                LightColor = ChunkMesher.Rgb(Structure.LightAt(pos).Color),
                LightEnergy = 1.4f,
                OmniRange = 4f,
                OmniAttenuation = 1.2f,
            };
            AddChild(light);
            if (_handOff) PlanetSurface.Poi.FarLights.HandOff(light);
            _lights.Add(light);
            _lightSettings.Add(Structure.LightAt(pos));
        }
        // A spotlight's beam leaves its lens along its facing (-z), out from the hull: after the lights, which animate by index.
        foreach (var (pos, block) in spots)
        {
            System.Numerics.Vector3 lens = Structure.PointOf(pos, block, new System.Numerics.Vector3(0, 0, -0.2f)) * cell,
                ahead = Structure.PointOf(pos, block, new System.Numerics.Vector3(0, 0, -1f)) * cell;
            Vector3 at = new(lens.X, lens.Y, lens.Z), dir = (new Vector3(ahead.X, ahead.Y, ahead.Z) - at).Normalized();
            var spot = new SpotLight3D
            {
                Name = "Spotlight",
                LightColor = ChunkMesher.Rgb(Structure.TypeOf(block).GlowColor),
                LightEnergy = 6f,
                SpotRange = 60f,
                SpotAngle = 22f,
                SpotAttenuation = 0.9f,
                ShadowEnabled = false,
            };
            AddChild(spot);
            if (_handOff) PlanetSurface.Poi.FarLights.HandOff(spot);
            spot.Position = at;
            spot.Basis = Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.9f ? Vector3.Forward : Vector3.Up);
            _lights.Add(spot);
        }
    }
}
