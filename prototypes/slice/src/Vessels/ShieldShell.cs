using GalHack.Items.Bridge;
using Godot;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// One shield bubble as seen (design section 15): a clear pinkish purple shell (owner, 14 Dec), faint face on and stronger at its rim,
/// the size the bubble stops shots at. It grows out of its generator with it, brighter while it grows; ripples run out from each hit;
/// and it fades when the bubble goes. One mesh and a generated shader.
/// </summary>
public partial class ShieldShell : MeshInstance3D
{
    const int Ripples = 4;
    const float Life = 0.9f, Fade = 0.35f;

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
    ALBEDO = mix(tint.rgb, vec3(1.0, 0.85, 1.0), clamp(glow * 0.4, 0.0, 0.6));
    ALPHA = clamp((0.035 + 0.3 * rim) * (1.0 + 1.5 * growing) + glow * 0.6, 0.0, 0.9) * shown;
}";

    static Shader _shader;
    readonly Vector3[] _hits = new Vector3[Ripples];
    readonly float[] _ages = new float[Ripples];
    int _next;
    float _shown;
    ShaderMaterial _material;
    Vessel _vessel;

    /// <summary>The bubble it shows.</summary>
    public ShieldBubble Bubble { get; private set; }

    ShieldShell()
    {
        for (int i = 0; i < Ripples; i++) _ages[i] = Life;
    }

    /// <summary>A bubble's shell on its vessel, made the first time it comes up.</summary>
    public static ShieldShell Of(Vessel v, ShieldBubble bubble)
    {
        foreach (Node child in v.Node.GetChildren())
            if (child is ShieldShell shell && shell.Bubble == bubble) return shell;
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
        v.Node.AddChild(made);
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

    public override void _Process(double delta)
    {
        bool up = Bubble.Up && _vessel.Power.ShieldsOn;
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
        _material.SetShaderParameter("growing", 1f - (float)Bubble.Grown);
    }
}
