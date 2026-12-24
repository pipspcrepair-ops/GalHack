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
    const int MaxLights = 8, MaxSpots = 6;
    /// <summary>How far a lamp lights, m: to the corners of a room seven metres square from its middle.</summary>
    const float LampReach = 6.5f;

    /// <summary>A lamp's light at today's brightness; its own <see cref="LightSettings.Level"/> scales it, and its reach by the square root (as light falls off).</summary>
    const float LampEnergy = 1.4f;

    /// <summary>What damage may spend redrawing in one frame, ms. One chunk always goes, so the queue always drains.</summary>
    const double BudgetMs = 5.0;

    public Structure Structure { get; private set; }

    /// <summary>Whether the structure has power, asked a few times a second: its devices' lights and screens dim without it. Null: always powered.</summary>
    public System.Func<bool> PowerSource;
    /// <summary>Does the turret anchored here hold its fire for a block of ours (<see cref="Turrets.Holding"/>)? Null: none does.</summary>
    public System.Func<Int3, bool> Holds;

    /// <summary>Whether it stands in the world's own light (<see cref="Slice.Surface.SkyLight.Stands"/>), asked with the power: that light then says how dark it is inside, not its own. Null: never.</summary>
    public System.Func<bool> SkySource;
    bool _inSky;

    /// <summary>Whether its devices show power now (the shader's per-chunk <c>powered</c>).</summary>
    public bool Powered { get; private set; } = true;

    /// <summary>What its devices' displays read, asked with the power. Null: all full.</summary>
    public System.Func<Readouts> ReadoutSource;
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
    /// <summary>The cell of each of <see cref="_lights"/>' lamps, so one just switched on warms up with its glow.</summary>
    readonly List<Int3> _lightCells = new();
    string _lightKey = "";
    Slice.Surface.StructureSky _sky = new();
    int _litVersion = -1, _litHeadings;
    double _sinceLit;
    /// <summary>How far its light has turned to what it is from what it was before it last changed (<c>dark_turn</c>).</summary>
    float _turned = 1f;
    /// <summary>Its light being flooded on a worker, from the structure as it stood at <see cref="_litVersion"/>.</summary>
    Task<Slice.Surface.StructureSky> _flood;
    /// <summary>The last flood threw.</summary>
    bool _unlit;

    /// <param name="deferred">Draw its chunks over the next frames, within the frame's budget (a whole structure set down at once), not all now.</param>
    public void Setup(Structure structure, bool deferred = false)
    {
        Structure = structure;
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
        Lit(new Slice.Surface.StructureSky().Flood(new CellMap(structure)));
        _flood = null;
        (_litVersion, _litHeadings) = (structure.Version, structure.Headings);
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
        if (_warming.Count > 0) Settle();
        Spin((float)delta);
        Slide();
        long start = Stopwatch.GetTimestamp();
        int rebuilt = Rebuilt, queued = _waiting.Count;
        if (_turned < 1f) _opaque.SetShaderParameter("dark_turn", _turned = MathF.Min(1f, _turned + (float)delta / Slice.Surface.SkyLight.Turn));
        if (_flood is { IsCompleted: true } done)
        {
            _flood = null; // (first: one that threw must not stand in the way of the next)
            if (_unlit = done.IsFaulted) Fault?.Invoke("the daylight in its rooms", done.Exception); // (lit as it was till it next changes)
            else if (Lit(done.Result)) _opaque.SetShaderParameter("dark_turn", _turned = 0f);
        }
        if (Structure != null && Structure.Headings != _litHeadings) Relight(); // a door moves: its light with it
        // Blocks shot away let daylight in: redone a few times a second, not once a hit.
        if ((_sinceLit += delta) > 0.25)
        {
            Relight();
            if (PowerSource != null && PowerSource() != Powered) ShowAll("powered", Powered = !Powered);
            if (ReadoutSource != null && ReadoutSource() is var now && now != Readouts)
            {
                Readouts = now;
                foreach (var (_, devices) in _chunks.Values)
                    foreach (GeometryInstance3D g in devices.Nodes) BlockMaterials.SetReadouts(g, now);
            }
            if (SkySource != null && SkySource() != _inSky) ShowAll("in_sky", _inSky = !_inSky);
            UpdateLights();
        }
        if (_waiting.Count > 0) DrainShared();
        if (Rebuilt != rebuilt || queued > 0) LastFrameMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    bool Lit(Slice.Surface.StructureSky sky) => (_sky = sky).Light(_opaque);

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
        if (_inSky) m.SetInstanceShaderParameter("in_sky", 1f);
        if (Readouts != Readouts.Full) BlockMaterials.SetReadouts(m, Readouts);
    }

    /// <summary>Is the light it is drawn in worked out for the structure as it stands, with no flood of it still to come back, nor the last one failed?</summary>
    public bool Relit => _flood == null && !_unlit && (Structure == null || Structure.Version == _litVersion && Structure.Headings == _litHeadings);

    /// <summary>If the structure or a door of it changed, floods its light again on a worker, once the last has turned: its blocks' material has it once it is done (<see cref="_Process"/>).</summary>
    void Relight()
    {
        _sinceLit = 0;
        if (_flood != null || _turned < 1f || Structure == null || Structure.Version == _litVersion && Structure.Headings == _litHeadings) return;
        (_litVersion, _litHeadings) = (Structure.Version, Structure.Headings);
        Slice.Surface.StructureSky lit = _sky;
        var cells = new CellMap(Structure);
        _flood = Task.Run(() => lit.Flood(cells));
    }

    /// <summary>The chunks edited since a frame was last drawn, and the structures they are of: drawn together before the next is (<see cref="DrawEdited"/>).</summary>
    readonly HashSet<Int3> _edited = new();
    /// <summary>Chunks with a lamp warming up: drawn again once it is warm.</summary>
    readonly HashSet<Int3> _warming = new();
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
        DeviceDraws[] devices = chunks.Select(c => c.Of.Drawn(c.Chunk).Devices).ToArray();
        Crew.Run(chunks.Count, i =>
        {
            ChunkMesher.Blocks(chunks[i].Of.Structure, chunks[i].Chunk, _scratch[i], colliders: false);
            devices[i]?.Work(_scratch[i].Devices, Crew.Run);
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
            if (_chunks.Remove(chunk, out var gone)) gone.Blocks.QueueFree();
            ListOwn();
            Fx?.Smoke(chunk, built.Smoking);
            return;
        }
        var drawn = Drawn(chunk);
        drawn.Blocks.Mesh = ChunkMesher.ToMesh(built, _opaque);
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

    /// <summary>Turns each spinning part's pieces by its clock (the vessel's power tick runs the spin) and each turret's by its aim, and sounds the whirrs.</summary>
    void Spin(float dt)
    {
        if (_own.Count == 0 && _spin.Count == 0) return;
        foreach (string f in _spin.Keys.ToList()) _spin[f] = default;
        float cell = Structure.Grid.CellSize;
        foreach (var (anchor, part) in _own)
        {
            if (part.Leaf) continue;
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

    /// <summary>How far up the lamp at a cell has come since it was switched on (1 when it isn't warming): as its glow is drawn.</summary>
    float WarmedAt(Int3 cell) =>
        _chunks.TryGetValue(GalHack.Structures.Structure.ChunkOf(cell), out var drawn) && drawn.Devices.Warm.TryGetValue(cell, out double from) ? LightSettings.Warmed(DeviceDraws.Since(from)) : 1f;

    /// <summary>The real lights follow their glow: the same intensity and colour the shader draws, from the same clock.</summary>
    void AnimateLights()
    {
        if (_lights.Count == 0) return;
        double now = BlockMaterials.LampClock;
        for (int i = 0; i < _lights.Count && i < _lightSettings.Count; i++)
        {
            LightSettings s = _lightSettings[i];
            if (s.Anim == LightAnim.Steady)
            {
                // A steady lamp just switched on comes up with its glow (DeviceDraws.Warm), then holds.
                float warmed = WarmedAt(_lightCells[i]);
                if (warmed < 1f || _lights[i].LightEnergy != LampEnergy * s.Level) _lights[i].LightEnergy = LampEnergy * s.Level * warmed;
                continue;
            }
            _lights[i].LightEnergy = LampEnergy * s.Level * s.Intensity(now);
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
        string key = string.Join(";", lights.ConvertAll(l => $"{l.pos}/{l.block.Rot}/{Structure.LightAt(l.pos).ToText()}")) + "|" + string.Join(";", spots.ConvertAll(l => $"{l.pos}/{l.block.Rot}/{l.block.Shape}"));
        if (key == _lightKey) return;
        _lightKey = key;
        foreach (Light3D l in _lights) l.QueueFree();
        _lights.Clear();
        _lightSettings.Clear();
        _lightCells.Clear();
        float cell = Structure.Grid.CellSize;
        foreach (var (pos, block) in lights)
        {
            System.Numerics.Vector3 out_ = Orientations.Matrix(block.Rot).Apply(new System.Numerics.Vector3(0, 0, -0.6f));
            var light = new OmniLight3D
            {
                Position = (new Vector3(pos.X, pos.Y, pos.Z) + new Vector3(out_.X, out_.Y, out_.Z)) * cell,
                LightColor = ChunkMesher.Rgb(Structure.LightAt(pos).Color),
                LightEnergy = LampEnergy * Structure.LightAt(pos).Level * (Structure.LightAt(pos).Anim == LightAnim.Steady ? WarmedAt(pos) : 1f),
                OmniRange = LampReach * MathF.Sqrt(Structure.LightAt(pos).Level),
                OmniAttenuation = 1.2f,
            };
            AddChild(light);
            if (_handOff) PlanetSurface.Poi.FarLights.HandOff(light);
            _lights.Add(light);
            _lightSettings.Add(Structure.LightAt(pos));
            _lightCells.Add(pos);
        }
        // A spotlight's beam leaves its lens the way its style aims: after the lights, which animate by index.
        foreach (var (pos, block) in spots)
        {
            Looks.LampBeam beam = Structure.LookOf(block).Beam;
            Vector3 In(System.Numerics.Vector3 p) => Structure.PointOf(pos, block, p) is var q ? new Vector3(q.X, q.Y, q.Z) * cell : default;
            Vector3 at = In(beam.Lens), dir = (In(beam.Lens + beam.Aim) - at).Normalized();
            var spot = new SpotLight3D
            {
                Name = "Spotlight",
                LightColor = ChunkMesher.Rgb(Structure.TypeOf(block).GlowColor),
                LightEnergy = 9f,
                SpotRange = 60f,
                SpotAngle = SpotAngle,
                SpotAngleAttenuation = 0.45f, // bright in its middle, fading all the way to its edge
                SpotAttenuation = 0.9f,
                ShadowEnabled = false,
            };
            AddChild(spot);
            if (_handOff) PlanetSurface.Poi.FarLights.HandOff(spot);
            spot.Position = at;
            spot.Basis = Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.9f ? Vector3.Forward : Vector3.Up);
            spot.AddChild(new MeshInstance3D // the air its beam lights up, faint, gone within a few metres
            {
                Name = "Shaft", Mesh = Shaft(beam.Rim.Select(In).ToArray(), dir, ShaftLength), MaterialOverride = ShaftLook,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Transform = spot.Transform.AffineInverse(),
            });
            _lights.Add(spot);
        }
    }

    /// <summary>A spotlight's angle from its beam's middle to its edge, degrees, and how far its beam is seen in the air, m.</summary>
    const float SpotAngle = 30f, ShaftLength = 9f;

    static readonly ShaderMaterial ShaftLook = new()
    {
        Shader = new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
void fragment() {
    float face = abs(dot(normalize(NORMAL), normalize(VIEW)));
    ALBEDO = vec3(1.0, 0.93, 0.78) * 0.11 * pow(1.0 - clamp(UV.y, 0.0, 1.0), 2.2) * pow(face, 1.6);
}",
        },
    };

    /// <summary>
    /// The sides of a lamp's beam: from its mouth's edge (<paramref name="rim"/>, in order round it) out along <paramref name="aim"/>, its
    /// shape kept as it widens to the spotlight's own cone: it starts on its lamp, whatever shape that is, and ends where the light it
    /// throws does. UV.y: 0 at the lamp to 1 at its end.
    /// </summary>
    public static ArrayMesh Shaft(Vector3[] rim, Vector3 aim, float length)
    {
        Vector3 middle = rim.Aggregate(Vector3.Zero, (a, b) => a + b) / rim.Length;
        float wide = rim.Max(p => p.DistanceTo(middle));
        float spread = MathF.Tan(Mathf.DegToRad(SpotAngle)) - wide / length;
        Vector3 End(Vector3 p) => p + (aim + (p - middle) / wide * spread) * length;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        bool round = rim.Length > 8; // a round mouth's sides are shaded smooth, a square one's flat
        for (int i = 0; i < rim.Length; i++)
        {
            Vector3 a = rim[i], b = rim[(i + 1) % rim.Length], flat = (End(a) - a).Cross(b - a).Normalized();
            void Corner(Vector3 p, Vector3 from, float along)
            {
                tool.SetNormal(round ? ((from - middle).Normalized() - aim * spread).Normalized() : flat);
                tool.SetUV(new Vector2(0f, along));
                tool.AddVertex(p);
            }
            foreach (var (from, along) in new[] { (a, 0f), (b, 0f), (b, 1f), (a, 0f), (b, 1f), (a, 1f) }) Corner(along > 0f ? End(from) : from, from, along);
        }
        return tool.Commit();
    }
}
