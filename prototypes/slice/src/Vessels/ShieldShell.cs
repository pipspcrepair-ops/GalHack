using GalHack.Items.Bridge;
using Godot;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// One shield bubble as seen (design section 15): a clear pinkish purple shell (owner, 14 Dec), faint face on and stronger at its rim,
/// the size the bubble stops shots at. It grows out of its generator with it, brighter while it grows; ripples run out from each hit; it
/// thins as its health drains (owner, 21 Dec: "The opacity of the shield reflects its bubbles health"); when it bursts it flashes white
/// and is gone, breaking into shards (<see cref="ShieldShards"/>), with a weird glass shattering (owner, 21 Dec: "we want it frying to be
/// obvious", "It would be good if it broke into shards"); switched off or without power it only fades.
/// One mesh and a generated shader.
/// </summary>
public partial class ShieldShell : MeshInstance3D
{
    const int Ripples = 4;
    const float Life = 0.9f, Fade = 0.35f;

    /// <summary>How long a burst bubble shows white before it is gone, seconds.</summary>
    public const float Flash = 0.12f;

    /// <summary>How much of its look a bubble keeps at no health: a near-empty one is faint, never quite unseen.</summary>
    const float Least = 0.12f;

    const string Code = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.85, 0.42, 0.95, 1.0);
uniform vec3 hits[4];
uniform float ages[4];
uniform float life = 0.9;
uniform vec3 half_size = vec3(1.0);
uniform float shown = 1.0;
uniform float growing = 0.0;
uniform float health = 1.0;
uniform float flash = 0.0;
varying vec3 at;
void vertex() { at = VERTEX * half_size; }
void fragment() {
    float glow = 0.0;
    for (int i = 0; i < 4; i++) {
        float t = ages[i] / life;
        if (t < 0.0 || t >= 1.0) continue;
        float d = distance(at, hits[i]);
        float ring = exp(-pow((d - t * 9.0) * 1.1, 2.0));
        float core = exp(-d * 0.8) * (1.0 - t);
        glow += (ring * 0.6 + core) * (1.0 - t) * (1.0 - t);
    }
    float rim = pow(1.0 - abs(dot(normalize(NORMAL), VIEW)), 3.0);
    ALBEDO = mix(mix(tint.rgb, vec3(1.0, 0.85, 1.0), clamp(glow * 0.4, 0.0, 0.6)), vec3(1.0), flash);
    ALPHA = mix(clamp((0.035 + 0.3 * rim) * (1.0 + 1.5 * growing) * health + glow * 0.6, 0.0, 0.9) * shown, 0.55 + 0.35 * rim, flash);
}";

    static Shader _shader;
    readonly Vector3[] _hits = new Vector3[Ripples];
    readonly float[] _ages = new float[Ripples];
    int _next;
    float _shown, _flash = -1f;
    ShaderMaterial _material;
    Vessel _vessel;

    /// <summary>The bubble it shows.</summary>
    public ShieldBubble Bubble { get; private set; }

    ShieldShell()
    {
        for (int i = 0; i < Ripples; i++) _ages[i] = Life;
    }

    /// <summary>A new shell for a bubble on its vessel (<see cref="Shields.ShellOf"/> keeps one a bubble).</summary>
    public static ShieldShell On(Vessel v, ShieldBubble bubble)
    {
        _shader ??= new Shader { Code = Code };
        var made = new ShieldShell
        {
            Name = "ShieldShell",
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 64, Rings = 32 },
            CastShadow = ShadowCastingSetting.Off,
            _vessel = v,
            Bubble = bubble,
        };
        made._material = new ShaderMaterial { Shader = _shader };
        made.MaterialOverride = made._material;
        made._material.SetShaderParameter("life", Life);
        made.Position = new Vector3(bubble.Centre.X, bubble.Centre.Y, bubble.Centre.Z);
        v.Drawn.AddChild(made);
        made.Size();
        made.Push();
        return made;
    }

    /// <summary>A hit taken at a point in the structure's frame, metres: a ripple starts there.</summary>
    public void Struck(N.Vector3 local)
    {
        _hits[_next] = new Vector3(local.X, local.Y, local.Z) - Position;
        _ages[_next] = 0f;
        _next = (_next + 1) % Ripples;
    }

    /// <summary>Is a ripple still showing?</summary>
    public bool Rippling
    {
        get
        {
            foreach (float a in _ages)
                if (a < Life) return true;
            return false;
        }
    }

    /// <summary>It burst and shows white now (tests).</summary>
    public bool Flashing => _flash >= 0f;

    /// <summary>Its look's share kept for its health now, <see cref="Least"/> to 1 (tests).</summary>
    public float Opacity => Least + (1f - Least) * (float)Bubble.Health;

    public override void _Process(double delta)
    {
        if (Bubble.Fried)
        {
            // Burst: white at once, then gone, no fade.
            if (_flash < 0f)
            {
                _flash = 0f;
                _vessel.Zone.Arms.Sounds.Play(GalHack.Arms.CombatSound.Shatter, GlobalPosition, 0.92f + 0.16f * ((Bubble.Cell.X * 7 + Bubble.Cell.Y * 13 + Bubble.Cell.Z * 29) & 15) / 15f, 2f, loud: true);
                _material.SetShaderParameter("flash", 1f);
                N.Vector3 carried = _vessel.Body.InParentVelocity;
                _vessel.Zone.Shields.Shards.Burst(GlobalTransform, new Vector3(carried.X, carried.Y, carried.Z),
                    (uint)(Bubble.Cell.X * 73856093 ^ Bubble.Cell.Y * 19349663 ^ Bubble.Cell.Z * 83492791) ^ (uint)GetInstanceId());
                Push();
                return;
            }
            _flash += (float)delta;
            if (_flash >= Flash) QueueFree(); // the next time it comes up it has a new one
            return;
        }
        bool up = Bubble.Up && _vessel.Power.ShieldsOn && _vessel.Power.BubbleAt(Bubble.Cell) == Bubble; // (one reshaped is grown again, a new bubble)
        _shown = Mathf.MoveToward(_shown, up ? 1f : 0f, (float)delta / Fade);
        for (int i = 0; i < Ripples; i++) _ages[i] = Mathf.Min(Life, _ages[i] + (float)delta);
        if (!up && _shown <= 0f)
        {
            QueueFree(); // gone: the next time it comes up it has a new one
            return;
        }
        if (up) Size();
        Push();
    }

    /// <summary>As big as the bubble stands now (one that has gone fades at the size it last was).</summary>
    void Size()
    {
        Vector3 half = new(Bubble.Half.X, Bubble.Half.Y, Bubble.Half.Z);
        if (half.X <= 0f || Scale == half) return;
        Scale = half;
        _material.SetShaderParameter("half_size", half);
    }

    void Push()
    {
        _material.SetShaderParameter("hits", _hits);
        _material.SetShaderParameter("ages", _ages);
        _material.SetShaderParameter("shown", _shown);
        _material.SetShaderParameter("growing", 1f - (float)Bubble.Size);
        _material.SetShaderParameter("health", Opacity);
    }
}
