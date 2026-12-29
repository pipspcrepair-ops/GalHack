using System;
using System.Collections.Generic;
using Godot;
using Names = PlanetSurface.Fx.Names;

namespace Slice.Player;

/// <summary>
/// The plasma drill's stream: a steady, hot flow from the wheel's mouth to what it lands on, thick at the mouth and drawn in as it goes,
/// white in its middle and teal round it (the drill's own fire), with a lit spot where it lands and the ground there glowing a moment
/// after. It comes up and dies away smoothly and its lights hold steady, so held fire never strobes. One a drill, by whose it is.
/// </summary>
public partial class ShotFx
{
    /// <summary>A stream: its flow and the haze round it, its spot, its two lights, how far up it is (0 to 1), how long since it was last asked for, and the glowing spots it has left.</summary>
    sealed class Stream
    {
        public MeshInstance3D Flow, Haze, Spot;
        public ShaderMaterial Look, HazeLook;
        public StandardMaterial3D SpotLook;
        public OmniLight3D Mouth, Landing;
        public Func<Vector3> From, To;
        public Vector3 Normal;
        public Node3D Onto;
        public bool Lands;
        public float Up, Age, SinceSpot;
    }

    readonly Dictionary<object, Stream> _streams = new();
    readonly List<(Decal Mark, float Age)> _embers = new();
    CylinderMesh _plasmaMesh;
    ImageTexture _emberTexture;

    /// <summary>The plasma's own colour (the drill's fire), its white middle, and what the ground cools through.</summary>
    public static readonly Color PlasmaTeal = new(0.12f, 0.86f, 0.78f), PlasmaWhite = new(0.86f, 1f, 0.97f), PlasmaEmber = new(1f, 0.42f, 0.1f);

    /// <summary>How long the stream takes to come up and to die away, s, how long it lasts unasked for (a few ticks), how long the ground it leaves glows, and the most spots glowing at once.</summary>
    const float PlasmaRise = 0.09f, PlasmaFall = 0.16f, PlasmaHeld = 0.05f, EmberSeconds = 1.1f, EmberGap = 0.12f;
    const int MostEmbers = 12;

    /// <summary>For tests: streams started so far.</summary>
    public int Plasmas { get; private set; }

    /// <summary>A drill's stream as it is drawn now, end to end, and how far up it is; null while it is out (tests).</summary>
    public (Vector3 From, Vector3 To, float Up, bool Lands)? DrawnPlasma(object key) => _streams.TryGetValue(key, out Stream s) && s.Flow.Visible ? (s.From(), s.To(), s.Up, s.Lands) : null;

    /// <summary>The stream's shader, one for every world's effects: its first drawing is waited for once a run (<see cref="Warm"/>).</summary>
    static readonly Lazy<Shader> PlasmaLook = new(() => new Shader { Code = PlasmaShader });

    const string PlasmaShader = @"shader_type spatial;
render_mode unshaded, blend_mix, cull_back, depth_draw_never, shadows_disabled;
uniform vec3 fire : source_color;
uniform vec3 hot : source_color;
uniform float up = 0.0;      // how far up the stream is
uniform float long = 1.0;    // its length, m
uniform float open = 0.0;    // 1: it lands on nothing, and thins away
uniform float haze = 0.0;    // 1: the glow round it
varying float along;
varying float round;
varying vec3 axis;

float cell(vec2 p) { p = fract(p * vec2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return fract((p.x + p.y) * p.x); }
float flow(vec2 p) {
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    vec2 j = vec2(mod(i.x + 1.0, 8.0), i.y + 1.0); i.x = mod(i.x, 8.0);
    return mix(mix(cell(i), cell(vec2(j.x, i.y)), u.x), mix(cell(vec2(i.x, j.y)), cell(j), u.x), u.y);
}

void vertex() {
    along = 0.5 - VERTEX.y;
    round = atan(VERTEX.z, VERTEX.x) / TAU + 0.5;
    float at = along * long, left = (1.0 - along) * long;
    float wide = mix(mix(0.028, 0.046, smoothstep(0.0, 0.5, at)), 0.024, smoothstep(0.7, 3.5, at)) + 0.02 * (1.0 - open) * (1.0 - smoothstep(0.0, 0.3, left));
    wide *= 1.0 + (0.17 * sin(at * 7.0 - TIME * 30.0) + 0.1 * sin(at * 17.0 - TIME * 47.0) + 0.12 * sin(round * TAU * 2.0 + at * 11.0 - TIME * 36.0)) * smoothstep(0.1, 0.8, at);
    vec2 out_ = normalize(VERTEX.xz + vec2(1e-5, 0.0));
    vec2 sway = 0.007 * vec2(sin(at * 3.1 - TIME * 19.0), sin(at * 2.3 - TIME * 23.0 + 1.7)) * smoothstep(0.2, 1.5, at) * smoothstep(0.0, 0.5, left);
    VERTEX.xz = out_ * wide * mix(1.0, 2.7, haze) * (0.35 + 0.65 * up) + sway;
    axis = normalize((MODELVIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}

void fragment() {
    // How near the stream's middle the eye looks through it: across its axis only, so that it is as full seen from behind it as from the side.
    vec3 n = normalize(NORMAL - axis * dot(NORMAL, axis)), v = normalize(VIEW - axis * dot(VIEW, axis));
    float middle = clamp(dot(n, v), 0.0, 1.0);
    float at = along * long;
    float streaks = flow(vec2(round * 8.0, at * 5.0 - TIME * 26.0)) * 0.6 + flow(vec2(round * 8.0 + 3.0, at * 11.0 - TIME * 41.0)) * 0.4;
    float core = smoothstep(0.45, 0.95, middle + (streaks - 0.5) * 0.8);
    float thin = 1.0 - open * smoothstep(0.45, 1.0, along);
    ALBEDO = mix(mix(fire * (0.9 + 0.9 * streaks), hot * 2.2, core), fire * 1.2, haze);
    ALPHA = up * thin * mix(smoothstep(0.0, 0.4, middle) * mix(0.55 + 0.4 * streaks, 1.0, core), 0.2 * middle * middle, haze);
}";

    /// <summary>A stream lit once where nothing sees it, with the glow it leaves (<see cref="Warm"/>): the shader, the lights and the glow's picture are then made and compiled, and the first drill to fire takes the stream itself.</summary>
    void WarmPlasma(Vector3 at)
    {
        Plasma(this, () => at, () => at + Vector3.Down, Vector3.Up);
        Plasmas = 0;
    }

    /// <summary>A stream for a drill new to it: the one lit in the warm-up, else a new one.</summary>
    Stream Ready()
    {
        if (!_streams.Remove(this, out Stream s)) return MakeStream();
        s.Flow.Visible = false;
        return s;
    }

    Stream MakeStream()
    {
        _plasmaMesh ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 12, Rings = 40, CapTop = false, CapBottom = false };
        ShaderMaterial Look(float haze)
        {
            var m = new ShaderMaterial { Shader = PlasmaLook.Value, RenderPriority = haze > 0f ? 1 : 2 };
            m.SetShaderParameter("fire", PlasmaTeal);
            m.SetShaderParameter("hot", PlasmaWhite);
            m.SetShaderParameter("haze", haze);
            return m;
        }
        // (The shader draws the unit cylinder in: its true bounds are given, so it is never taken for a metre-wide thing.)
        MeshInstance3D Part(string name, Mesh mesh, Material look)
        {
            var part = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
            AddChild(part);
            return part;
        }
        OmniLight3D Light(float range)
        {
            var light = new OmniLight3D { LightColor = PlasmaTeal.Lerp(PlasmaWhite, 0.45f), OmniRange = range, LightEnergy = 0f, ShadowEnabled = false, Visible = false, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
            AddChild(light);
            return light;
        }
        ShaderMaterial flow = Look(0f), haze = Look(1f);
        var spot = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true, AlbedoTexture = _bloomTexture, RenderPriority = 3,
        };
        var s = new Stream { Look = flow, HazeLook = haze, SpotLook = spot, Flow = Part("Plasma", _plasmaMesh, flow), Haze = Part("PlasmaHaze", _plasmaMesh, haze), Spot = Part("PlasmaSpot", _quad, spot), Mouth = Light(2.5f), Landing = Light(4.5f) };
        foreach (MeshInstance3D part in new[] { s.Flow, s.Haze }) part.CustomAabb = new Aabb(new Vector3(-0.15f, -0.5f, -0.15f), new Vector3(0.3f, 1f, 0.3f));
        return s;
    }

    /// <summary>
    /// A plasma drill's stream (<paramref name="key"/>: whose) from its mouth to where it lands, both asked afresh each rendered frame, as the hands
    /// and what it is on move; <paramref name="normal"/>: which way the surface there faces, or null when it meets nothing and thins away. Asked for
    /// each tick it runs; it dies away once it isn't. <paramref name="onto"/>: the moving thing the glow it leaves rides on.
    /// </summary>
    public void Plasma(object key, Func<Vector3> from, Func<Vector3> to, Vector3? normal, Node3D onto = null)
    {
        ProcessPriority = 100; // after the camera and the hands
        if (!_streams.TryGetValue(key, out Stream s)) s = _streams[key] = Ready();
        if (!s.Flow.Visible) { Plasmas++; s.Up = 0f; s.SinceSpot = EmberGap; }
        (s.From, s.To, s.Lands, s.Normal, s.Onto, s.Age) = (from, to, normal != null, normal ?? Vector3.Zero, onto, 0f);
        s.Flow.Visible = s.Haze.Visible = s.Mouth.Visible = true;
    }

    void TickPlasma(float dt)
    {
        foreach (Stream s in _streams.Values)
        {
            if (!s.Flow.Visible) continue;
            bool on = (s.Age += dt) <= PlasmaHeld;
            s.Up = Mathf.MoveToward(s.Up, on ? 1f : 0f, dt / (on ? PlasmaRise : PlasmaFall));
            Vector3 from = s.From(), to = s.To(), line = to - from;
            float length = line.Length();
            bool shows = (on || s.Up > 0f) && length > 1e-3f;
            s.Flow.Visible = s.Haze.Visible = s.Mouth.Visible = shows;
            s.Spot.Visible = s.Landing.Visible = shows && s.Lands;
            if (!shows) continue;
            Vector3 y = -line / length, x = y.Cross(MathF.Abs(y.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized(), z = x.Cross(y);
            s.Flow.GlobalTransform = s.Haze.GlobalTransform = new Transform3D(new Basis(x, y * length, z), from + line * 0.5f);
            foreach (ShaderMaterial m in new[] { s.Look, s.HazeLook })
            {
                m.SetShaderParameter(Names.Of("up"), s.Up);
                m.SetShaderParameter(Names.Of("long"), length);
                m.SetShaderParameter(Names.Of("open"), s.Lands ? 0f : 1f);
            }
            s.Mouth.GlobalPosition = from - y * 0.15f;
            s.Mouth.LightEnergy = 0.7f * s.Up;
            if (!s.Lands) continue;
            Vector3 clear = to + s.Normal * 0.04f;
            s.Spot.GlobalPosition = clear;
            s.Spot.Scale = Vector3.One * 0.34f * (0.4f + 0.6f * s.Up);
            s.SpotLook.AlbedoColor = PlasmaTeal.Lerp(PlasmaWhite, 0.55f) * (1.1f * s.Up);
            s.Landing.GlobalPosition = to + s.Normal * 0.3f;
            s.Landing.LightEnergy = 2.2f * s.Up;
            s.SinceSpot += dt;
            if (on && s.SinceSpot >= EmberGap) { s.SinceSpot = 0f; Ember(to, s.Normal, s.Onto); }
        }
        for (int i = _embers.Count - 1; i >= 0; i--)
        {
            var (mark, age) = _embers[i];
            age += dt;
            if (!IsInstanceValid(mark) || age >= EmberSeconds)
            {
                if (IsInstanceValid(mark)) mark.QueueFree();
                _embers.RemoveAt(i);
                continue;
            }
            // White-hot where it lands, cooling through orange as the stream goes on.
            float t = age / EmberSeconds, left = (1f - t) * (1f - t);
            mark.Modulate = new Color(PlasmaWhite.Lerp(PlasmaEmber, MathF.Min(1f, t * 3f)), 0.85f * left);
            mark.EmissionEnergy = 3.5f * left;
            _embers[i] = (mark, age);
        }
    }

    /// <summary>A soft round, dark at its edge as well as clear (a decal's light takes no notice of how clear it is).</summary>
    static ImageTexture EmberTexture()
    {
        const int n = 48;
        var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).Length(), a = MathF.Pow(Mathf.Clamp(1f - r, 0f, 1f), 1.5f);
            image.SetPixel(x, y, new Color(a, a, a, a));
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The ground left glowing where the stream was.</summary>
    void Ember(Vector3 at, Vector3 normal, Node3D onto)
    {
        if (_embers.Count >= MostEmbers) return;
        var mark = new Decal { Size = new Vector3(0.45f, 0.5f, 0.45f), TextureAlbedo = _emberTexture ??= EmberTexture(), TextureEmission = _emberTexture, AlbedoMix = 0.8f, CullMask = 1, UpperFade = 0.2f, LowerFade = 0.2f };
        (IsInstanceValid(onto) ? onto : this).AddChild(mark); // (what it was on may have gone since the stream was last asked for)
        Vector3 n = normal == Vector3.Zero ? Vector3.Up : normal.Normalized(), x = (MathF.Abs(n.Dot(Vector3.Forward)) > 0.9f ? Vector3.Right : Vector3.Forward).Cross(n).Normalized();
        mark.GlobalTransform = new Transform3D(new Basis(x, n, x.Cross(n)), at);
        _embers.Add((mark, 0f));
    }
}
