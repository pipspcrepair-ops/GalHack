using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;

namespace Slice.Vessels;

/// <summary>
/// A structure's real lights: one to each lit lamp and spotlight, kept from when it is first lit till the block goes, is switched off or is
/// set otherwise, so an edit remakes only what it changed. All are lit at once on anything up to <see cref="MaxLights"/> and
/// <see cref="MaxSpots"/>; past that, the lamps whose light the viewer may see first (<see cref="Slice.Surface.LampSight.SeenFrom"/>), so that shut
/// rooms close by don't take the places of a corridor's far end, and of those the nearest, each fading out before it is no longer among
/// them (<see cref="Band"/>), so none goes on or off in plain view as the viewer walks.
/// </summary>
public partial class StructureMesh
{
    /// <summary>
    /// The most lamps, and the most spotlights, of one structure lit at once. A lamp's light goes no further than its reach and is
    /// culled with what the camera doesn't see, so what they cost goes by how many reach one spot, not by how many there are. The wide
    /// frigate has 113 lamps and 20 spotlights, and from one end of its bay 98 lamps, on other decks, are nearer than the bay's last.
    /// </summary>
    public const int MaxLights = 128, MaxSpots = 32;
    /// <summary>How much nearer than the first lamp left out a lamp must be to be fully lit, m: it fades over this.</summary>
    public const float Band = 4f;
    /// <summary>How long a lamp keeps its place once its light is out of sight, s: a door's leaves are still to meet when it no longer counts as open.</summary>
    const float Keep = 2f;
    /// <summary>What puts a lamp that was in sight a moment ago (<see cref="Keep"/>) behind every one that is, and as much again one that wasn't, m.</summary>
    const float Behind = 1e5f;
    /// <summary>How long a lamp past <see cref="MaxLights"/> takes to come up or go down as it gets a place or loses it, s.</summary>
    const float Fade = 0.3f;
    /// <summary>How far in front of the viewer the ground their spotlights are ranked by is, m.</summary>
    const float Ahead = 20f;
    /// <summary>How far a lamp lights, m: to the corners of a room seven metres square from its middle.</summary>
    const float LampReach = 6.5f;
    /// <summary>A lamp's light at today's brightness; its own <see cref="LightSettings.Level"/> scales it, and its reach by the square root (as light falls off).</summary>
    const float LampEnergy = 1.4f;
    /// <summary>A spotlight's light, how far it reaches (m), its angle from its beam's middle to its edge (degrees), and how far its beam is seen in the air (m).</summary>
    const float SpotEnergy = 9f, SpotReach = 60f, SpotAngle = 30f, ShaftLength = 9f;

    /// <summary>One lit block's real light.</summary>
    sealed class Lamp
    {
        public Int3 Cell;
        public Block Block;
        public LightSettings Set;
        /// <summary>Where its light leaves it, in the structure's metres, and for a spotlight which way.</summary>
        public Vector3 At, Aim;
        public bool Spot;
        /// <summary>Made when it is first lit; null till then.</summary>
        public Light3D Node;
        public GeometryInstance3D Shaft;
        /// <summary>How near the viewer is to what it lights, m (<see cref="Near"/>), and how much of its light it is given for that, 0 to 1.</summary>
        public float Away, Share;
        /// <summary>Till when its light counts as in sight, by this mesh's own clock (<see cref="_clock"/>).</summary>
        public double Till;
        /// <summary>Its number in its structure's cells (<see cref="Slice.Surface.LampSight"/>): 0 none, its light then goes through walls; null while they are still to be worked out with it, and it waits.</summary>
        public int? Number;
        /// <summary>How much air there is at it for its beam to be seen in, 0 none to 1 (<see cref="AirSource"/>).</summary>
        public float Air = 1f;
    }

    /// <summary>Every lamp and every spotlight switched on, as of the structure's version they were listed at.</summary>
    List<Lamp> _lamps = new(), _spots = new();
    /// <summary>Its lamps switched off: worked out with the rest, so that each lights at once when it is switched on.</summary>
    readonly List<Lamp> _out = new();
    int _lampsVersion = -1;
    /// <summary>Its number among the structures whose lamps are told apart (<see cref="Slice.Surface.LampSight.NumberFor"/>).</summary>
    int _lampOwn;
    /// <summary>The lamps whose light may be in sight, being worked out on a worker: from which cell, by which cells of theirs, and which those were the last time. Only past <see cref="MaxLights"/>.</summary>
    Task<HashSet<Int3>> _looking;
    Slice.Surface.LampSight _lookedBy;
    System.Numerics.Vector3 _lookedFrom;
    HashSet<Int3> _inSight;
    /// <summary>Seconds this has been drawn, as of the last frame and as of when its lamps last had their shares.</summary>
    double _clock, _shared;
    bool _hadPower;
    /// <summary>Scratch: how near each is, to sort (<see cref="Pick"/>).</summary>
    float[] _away = Array.Empty<float>();
    /// <summary>How much air there is at a cell of it (or, in no room, at that place in its metres), 0 none to 1 a normal world's; null: full air.</summary>
    public Func<Int3, Vector3, float> AirSource;
    /// <summary>Spotlights whose air is asked again each time the lights are gone over, four times a second: every one lit within a second.</summary>
    const int AirsATurn = MaxSpots / 4;
    int _airTurn;
    /// <summary>The air each style of spotlight lights up, in its block's own frame.</summary>
    readonly Dictionary<int, ArrayMesh> _shafts = new();

    /// <summary>Its real lights fade out where far points take over (FarLights' one hand-off): a vessel whose lamps are also far points.</summary>
    public bool HandOff
    {
        get => _handOff;
        set
        {
            _handOff = value;
            if (value) foreach (Lamp l in _lamps.Concat(_spots)) if (l.Node != null) PlanetSurface.Poi.FarLights.HandOff(l.Node);
        }
    }
    bool _handOff;

    /// <summary>Lists the lamps again if the structure changed, and lights them while it has power.</summary>
    void UpdateLights()
    {
        if (_lampsVersion != Structure.Version) ListLamps();
        Pick();
        for (int i = 0, asked = 0; i < _spots.Count && asked < AirsATurn; i++)
        {
            Lamp l = _spots[_airTurn = (_airTurn + 1) % _spots.Count];
            if (l.Share <= 0f) continue;
            asked++;
            Breathe(l);
        }
    }

    /// <summary>A spotlight's beam as bright as there is air at the lamp to show it, none without; what it lights is lit all the same.</summary>
    void Breathe(Lamp l)
    {
        float air = AirSource?.Invoke(l.Cell, l.At) ?? 1f;
        if (air == l.Air) return;
        l.Air = air;
        Beam(l);
    }

    static void Beam(Lamp l)
    {
        l.Shaft.Visible = l.Air > 0f;
        l.Shaft.SetInstanceShaderParameter("share", l.Share * l.Air);
    }

    /// <summary>Every lamp and spotlight now switched on: one that stands as it did keeps its light, the rest are new or gone.</summary>
    void ListLamps()
    {
        _lampsVersion = Structure.Version;
        var was = _lamps.Concat(_spots).Concat(_out).ToDictionary(l => l.Cell);
        _lamps.Clear();
        _spots.Clear();
        _out.Clear();
        float cell = Structure.Grid.CellSize;
        foreach (var (p, b) in Structure.Devices())
        {
            BlockType t = Structure.TypeOf(b);
            if (b.Off && !t.IsLight || !t.IsLight && !t.IsSpotlight) continue;
            LightSettings set = t.IsLight ? Structure.LightAt(p) : default;
            if (was.TryGetValue(p, out Lamp l) && l.Block.Type == b.Type && l.Block.Rot == b.Rot && l.Block.Shape == b.Shape && l.Set == set && !(b.Off && l.Node != null)) was.Remove(p);
            else
            {
                l = new Lamp { Cell = p, Block = b, Set = set, Spot = t.IsSpotlight, Number = l?.Number }; // (one only set otherwise keeps its number till the cells are worked out again)
                if (l.Spot)
                {
                    Looks.LampBeam beam = Structure.LookOf(b).Beam;
                    l.At = In(p, b, beam.Lens);
                    l.Aim = (In(p, b, beam.Lens + beam.Aim) - l.At).Normalized();
                }
                else
                {
                    System.Numerics.Vector3 out_ = Orientations.Matrix(b.Rot).Apply(new System.Numerics.Vector3(0, 0, -0.6f));
                    l.At = (new Vector3(p.X, p.Y, p.Z) + new Vector3(out_.X, out_.Y, out_.Z)) * cell;
                }
            }
            (b.Off ? _out : l.Spot ? _spots : _lamps).Add(l);
        }
        foreach (Lamp l in was.Values) l.Node?.QueueFree();
    }

    /// <summary>Its lamps as its light's worker takes them.</summary>
    List<Slice.Surface.LampAt> LampsAt() => _lamps.Concat(_out).Select(l => new Slice.Surface.LampAt(l.Cell, new System.Numerics.Vector3(l.At.X, l.At.Y, l.At.Z), Reach(l.Set))).ToList();

    /// <summary>Gives each lamp its number in the cells the material has now; one that isn't in them yet waits for it.</summary>
    void Number()
    {
        foreach (Lamp l in _lamps.Concat(_out))
        {
            l.Number = _sky.Lamps == null ? 0 : _sky.Lamps.NumberOf(l.Cell) ?? (_unlit ? 0 : l.Number);
            if (l.Node != null) l.Node.LightSpecular = Slice.Surface.LampSight.Shine(_lampOwn, l.Number ?? 0);
        }
    }

    /// <summary>Which of its cells each of its lamps is seen from, as its blocks are drawn now (tests), or null before any was worked out.</summary>
    public Slice.Surface.LampSight Sight => _sky.Lamps;
    /// <summary>Every lamp now lit: its cell, its light as the engine has it and the number it goes by (tests).</summary>
    public IEnumerable<(Int3 Cell, OmniLight3D Light, int Number)> LitLamps() => _lamps.Where(l => l.Share > 0f && l.Node != null).Select(l => (l.Cell, (OmniLight3D)l.Node, l.Number ?? 0));
    /// <summary>Its number among structures, as its lamps' shine carries it (tests).</summary>
    public int LampOwn => _lampOwn;

    /// <summary>A point of a block's own frame, in the structure's metres.</summary>
    Vector3 In(Int3 cell, Block block, System.Numerics.Vector3 p) => Structure.PointOf(cell, block, p) is var q ? new Vector3(q.X, q.Y, q.Z) * Structure.Grid.CellSize : default;

    /// <summary>Gives each its share of light for where the viewer is; all of it where there are no more than can be lit.</summary>
    void Pick()
    {
        Camera3D camera = GalHack.View.Viewer.Of(this);
        Vector3 eye = camera != null ? ToLocal(camera.GlobalPosition) : Vector3.Zero; // no viewer: from its middle
        if (_lamps.Count > MaxLights) LookRound(eye);
        Pick(_lamps, MaxLights, eye, eye);
        (_shared, _hadPower) = (_clock, Powered);
        // A spotlight lights what is far off: by where the viewer looks too, so those ahead of them come before those behind.
        Pick(_spots, MaxSpots, eye, camera != null ? ToLocal(camera.GlobalPosition - camera.GlobalBasis.Z * Ahead) : eye);
    }

    /// <summary>Which lamps' light may be in sight from where the viewer is, asked again on a worker as they step to another cell or the light in it changes; till it is back, the last answer.</summary>
    void LookRound(Vector3 eye)
    {
        if (_looking is { IsCompleted: true } done)
        {
            _looking = null;
            if (done.IsFaulted) Fault?.Invoke("which of its lamps are in sight", done.Exception);
            else _inSight = done.Result ?? _inSight; // (a camera in a wall: as it was)
        }
        if (_inSight != null) foreach (Lamp l in _lamps) if (_inSight.Contains(l.Cell)) l.Till = _clock + Keep;
        Slice.Surface.LampSight sight = _sky.Lamps;
        if (sight == null || _looking != null) return;
        var at = new System.Numerics.Vector3(eye.X, eye.Y, eye.Z) / Structure.Grid.CellSize;
        if (sight == _lookedBy && System.Numerics.Vector3.Distance(at, _lookedFrom) < 0.5f + 0.02f * sight.Off(at)) return; // (from far off a step shows nothing new)
        (_lookedBy, _lookedFrom) = (sight, at);
        _looking = Task.Run(() => sight.SeenFrom(at));
    }

    void Pick(List<Lamp> of, int most, Vector3 eye, Vector3 looked)
    {
        // The nearest one left out gets no light, and those just nearer than it a little: none jumps as they change places.
        float edge = float.PositiveInfinity;
        if (of.Count > most)
        {
            if (_away.Length < of.Count) _away = new float[of.Count];
            for (int i = 0; i < of.Count; i++) _away[i] = of[i].Away = MathF.Min(Near(of[i], eye), Near(of[i], looked)) + (of[i].Spot ? 0f : of[i].Till >= _clock + Keep ? 0f : of[i].Till > _clock ? Behind : 2f * Behind);
            Array.Sort(_away, 0, of.Count);
            edge = _away[most];
        }
        // One that comes into sight, or goes, does over a moment, not at once. With the power, all at once.
        float step = edge == float.PositiveInfinity || Powered != _hadPower ? 1f : (float)(_clock - _shared) / Fade;
        // One that comes up waits for a place while those that lost theirs go down: never more than can be lit at once. The nearest first.
        int free = 0;
        if (step < 1f)
        {
            free = most;
            foreach (Lamp l in of) if (l.Share > 0f) free--;
            of.Sort((a, b) => a.Away.CompareTo(b.Away));
        }
        foreach (Lamp l in of)
        {
            float share = !Powered || !l.Spot && l.Number == null ? 0f : edge == float.PositiveInfinity ? 1f : Math.Clamp((edge - l.Away) / Band, 0f, 1f); // (no power, no light)
            if (!l.Spot && step < 1f) share = share > 0f && l.Share == 0f && free-- <= 0 ? 0f : Mathf.MoveToward(l.Share, share, step);
            if (share == 0f && l.Node == null) continue;
            if (l.Node == null)
            {
                Make(l);
                if (l.Spot) Breathe(l);
            }
            if (share != l.Share)
            {
                l.Node.Visible = share > 0f;
                l.Share = share;
                if (l.Spot) Beam(l);
            }
            if (l.Spot) { if (l.Node.LightEnergy != SpotEnergy * share) l.Node.LightEnergy = SpotEnergy * share; }
            else Burn(l, BlockMaterials.LampClock);
        }
    }

    /// <summary>
    /// How far the viewer is from the nearest spot a light lights, m, 0 in its light: a lamp's ball or a spotlight's cone. From a pilot's
    /// chair every beam on the ground ahead is near, however far back along the hull its lamp is.
    /// </summary>
    static float Near(Lamp l, Vector3 eye)
    {
        Vector3 to = eye - l.At;
        float far = to.Length();
        if (!l.Spot) return MathF.Max(0f, far - Reach(l.Set));
        float along = to.Dot(l.Aim), beside = (to - l.Aim * along).Length(), wide = Mathf.DegToRad(SpotAngle);
        if (MathF.Atan2(beside, along) <= wide) return MathF.Max(0f, far - SpotReach);
        (float sin, float cos) = MathF.SinCos(wide);
        float edge = Math.Clamp(along * cos + beside * sin, 0f, SpotReach);
        return new Vector2(along - edge * cos, beside - edge * sin).Length();
    }

    static float Reach(LightSettings s) => LampReach * MathF.Sqrt(s.Level);

    void Make(Lamp l)
    {
        if (!l.Spot)
        {
            l.Node = new OmniLight3D { Position = l.At, LightColor = ChunkMesher.Rgb(l.Set.Color), OmniRange = Reach(l.Set), OmniAttenuation = 1.2f, LightSpecular = Slice.Surface.LampSight.Shine(_lampOwn, l.Number ?? 0) };
            AddChild(l.Node);
        }
        else
        {
            l.Node = new SpotLight3D
            {
                Name = "Spotlight",
                LightColor = ChunkMesher.Rgb(Structure.TypeOf(l.Block).GlowColor),
                SpotRange = SpotReach,
                SpotAngle = SpotAngle,
                SpotAngleAttenuation = 0.45f, // bright in its middle, fading all the way to its edge
                SpotAttenuation = 0.9f,
                ShadowEnabled = false,
                Transform = new Transform3D(Basis.LookingAt(l.Aim, MathF.Abs(l.Aim.Y) > 0.9f ? Vector3.Forward : Vector3.Up), l.At),
            };
            AddChild(l.Node);
            // The air its beam lights up, faint, gone within a few metres: one mesh a style, turned with its block.
            Looks.LampBeam beam = Structure.LookOf(l.Block).Beam;
            float cell = Structure.Grid.CellSize;
            Vector3 Own(System.Numerics.Vector3 p) => new Vector3(p.X, p.Y, p.Z) * cell;
            if (!_shafts.TryGetValue(l.Block.Shape, out ArrayMesh shaft))
                _shafts[l.Block.Shape] = shaft = Shaft(beam.Rim.Select(Own).ToArray(), Own(beam.Aim).Normalized(), ShaftLength);
            Vector3 at = In(l.Cell, l.Block, default);
            var turn = new Basis(In(l.Cell, l.Block, System.Numerics.Vector3.UnitX) - at, In(l.Cell, l.Block, System.Numerics.Vector3.UnitY) - at, In(l.Cell, l.Block, System.Numerics.Vector3.UnitZ) - at);
            l.Node.AddChild(l.Shaft = new MeshInstance3D
            {
                Name = "Shaft", Mesh = shaft, MaterialOverride = ShaftLook, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = l.Node.Transform.AffineInverse() * new Transform3D(turn.Orthonormalized(), at),
            });
        }
        if (_handOff) PlanetSurface.Poi.FarLights.HandOff(l.Node);
    }

    /// <summary>The real lights follow their glow, and the viewer past the most that are lit at once.</summary>
    void AnimateLights()
    {
        if (_lamps.Count > MaxLights || _spots.Count > MaxSpots) { Pick(); return; }
        double now = BlockMaterials.LampClock;
        foreach (Lamp l in _lamps) if (l.Share > 0f) Burn(l, now);
    }

    /// <summary>A lamp's light now: the same intensity and colour the shader draws its glow with, from the same clock, by its share.</summary>
    void Burn(Lamp l, double now)
    {
        // A steady lamp just switched on comes up with its glow (DeviceDraws.Warm), then holds.
        float energy = LampEnergy * l.Set.Level * l.Share * (l.Set.Anim == LightAnim.Steady ? WarmedAt(l.Cell) : l.Set.Intensity(now));
        if (l.Node.LightEnergy != energy) l.Node.LightEnergy = energy;
        if (l.Set.Anim == LightAnim.Fade) l.Node.LightColor = ChunkMesher.Rgb(l.Set.ColorAt(now));
    }

    /// <summary>How far up the lamp at a cell has come since it was switched on (1 when it isn't warming): as its glow is drawn.</summary>
    float WarmedAt(Int3 cell) =>
        _warming.Count > 0 && _chunks.TryGetValue(GalHack.Structures.Structure.ChunkOf(cell), out var drawn) && drawn.Devices.Warm.TryGetValue(cell, out double from) ? LightSettings.Warmed(DeviceDraws.Since(from)) : 1f;

    /// <summary>The air a beam lights up; its share of light an instance's own.</summary>
    public static readonly ShaderMaterial ShaftLook = new()
    {
        Shader = new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
instance uniform float share = 1.0;
void fragment() {
    float face = abs(dot(normalize(NORMAL), normalize(VIEW)));
    ALBEDO = vec3(1.0, 0.93, 0.78) * 0.11 * share * pow(1.0 - clamp(UV.y, 0.0, 1.0), 2.2) * pow(face, 1.6);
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
