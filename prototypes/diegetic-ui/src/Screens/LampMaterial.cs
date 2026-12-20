using Godot;

namespace DiegeticUi.Screens;

/// <summary>
/// A small lit part that can glow and stop glowing while it is in the world (a pod's marks, a locker's readout, a machine's band, a
/// screen's bezel). Its own shader from the start, so it takes the light where it stands at any glow: a plain StandardMaterial3D that
/// glows as it comes into the world is left as it is there, and stays as bright as day in a dark room once its glow goes out.
/// </summary>
public partial class LampMaterial : ShaderMaterial
{
    static readonly Shader Lit = new()
    {
        Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;
uniform vec4 albedo : source_color = vec4(1.0);
uniform vec4 emission : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float glow = 0.0;
uniform float roughness = 1.0;
uniform float metallic = 0.0;
void fragment() {
	ALBEDO = albedo.rgb;
	EMISSION = emission.rgb * glow;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = 0.5;
}",
    };

    static readonly StringName AlbedoName = "albedo", EmissionName = "emission", GlowName = "glow";

    Color _colour, _emission;
    float _glow;

    public LampMaterial() : this(Colors.White) { }

    public LampMaterial(Color colour, float glow = 0f, float roughness = 1f, float metallic = 0f)
    {
        Shader = Lit;
        SetShaderParameter("roughness", roughness);
        SetShaderParameter("metallic", metallic);
        SetShaderParameter(AlbedoName, _colour = colour);
        SetShaderParameter(EmissionName, _emission = colour);
        SetShaderParameter(GlowName, _glow = glow);
    }

    /// <summary>How brightly it glows: 0 is out, and it is then as light as the place it is in.</summary>
    public float Glow
    {
        get => _glow;
        set
        {
            if (_glow != value) SetShaderParameter(GlowName, _glow = value);
        }
    }

    /// <summary>The colour it is and glows in.</summary>
    public void Show(Color colour, float glow) => Show(colour, colour, glow);

    /// <summary>The colour it is, and the one it glows in.</summary>
    public void Show(Color colour, Color emission, float glow)
    {
        if (_colour != colour) SetShaderParameter(AlbedoName, _colour = colour);
        if (_emission != emission) SetShaderParameter(EmissionName, _emission = emission);
        Glow = glow;
    }
}
