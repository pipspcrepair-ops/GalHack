using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GalHack.Physics.Engine;
using DiegeticUi.Screens;
using Godot;

namespace Slice.Surface;

/// <summary>
/// Makes everything drawn in the world answer to <see cref="SkyField"/>. The sky's ambient is one
/// global value, so it reaches every surface whatever walls stand in the way; the one thing a
/// material can do about it is occlude it, and AO scales ambient and sky reflections and leaves
/// real lights alone. So every lit shader ends by setting AO from the field at that point, a
/// metre out from the surface, or nearer it where that is in a wall (sky_beside). This is done to the shaders where they are used, not in each
/// prototype's copy: mounted files as they are packed (ResourceMount), the rest as their meshes
/// enter the tree. Plain StandardMaterial3Ds can't take a line of shader, so each becomes the
/// small equivalent below.
/// </summary>
public static class SkyLit
{
    const string Globals = @"
global uniform sampler3D sky_a : filter_linear, repeat_disable;
global uniform sampler3D sky_b : filter_linear, repeat_disable;
global uniform sampler3D sky_air_a : filter_linear, repeat_disable;
global uniform sampler3D sky_air_b : filter_linear, repeat_disable;
global uniform vec3 sky_a_min;
global uniform vec3 sky_b_min;
global uniform float sky_new;
global uniform float sky_turn;
global uniform vec3 sky_field_size;
global uniform sampler2D sky_ground : filter_linear, repeat_disable;
global uniform vec4 sky_ground_rect;

// The field is in two textures, the newest (sky_new: 0 a, 1 b) and the one before it, which the light turns from.
vec3 sky_field_min() { return sky_new < 0.5 ? sky_a_min : sky_b_min; }
vec3 sky_was_min() { return sky_new < 0.5 ? sky_b_min : sky_a_min; }

// How much of the field's word a point goes by: 1 inside it, 0 past it, over its last few metres.
// Then how lit a surface facing n is by the sky. Inside the field, by the daylight coming at it (SkyField.Shown: how lit
// the cell is, and from which way; while the light turns, sky_turn of the way to it from the one before it). Past it, the
// coarse ground map: below the land is dark, on or above it is open, so a long tunnel doesn't end in a lit wall.
float sky_inside(vec3 q) {
	vec3 u = (q - sky_field_min()) / sky_field_size;
	vec3 e = min(u, 1.0 - u) * sky_field_size;
	return clamp(min(e.x, min(e.y, e.z)) / 4.0, 0.0, 1.0);
}

// What one of the two fields (a: which; low: its corner) says at a spot of how lit a surface facing n is, by the cells of air round the spot alone, and
// how much of what is blended there is air: solid cells hold no light, and blended in they drew a black band along the foot of every wall and in every
// corner under the open sky. Of several spots, sum both.
vec2 sky_says(bool a, vec3 low, vec3 q, vec3 n) {
	vec3 u = ((q - low) / sky_field_size).xzy;
	vec4 cell = a ? textureLod(sky_a, u, 0.0) : textureLod(sky_b, u, 0.0);
	return vec2(cell.r + dot(cell.gba - 128.0 / 255.0, n), a ? textureLod(sky_air_a, u, 0.0).r : textureLod(sky_air_b, u, 0.0).r);
}
float sky_by(vec2 says) { return says.y > 0.02 ? clamp(says.x / says.y, 0.0, 1.0) : 0.0; }

// How lit a surface is by the air on its own side (SkyField.Beside is the same sum). A metre out may be in the rock it faces, which is black, or past a
// wall, in the day outside: that far out counts only as far as more than half of what is blended there is air, and then the surface's own spot does. Only
// where that has next to no air (the ground close under a wall's foot, what stands in a wall) is half a metre out asked: from there a wall that stands half
// a metre off the light's cells is seen through already. A spot with no air in it knows nothing: where neither has any, what little there is at all three is
// gone by. Each fades into the next: nothing goes from lit to dark at one step on its way to a wall.
float sky_beside(bool a, vec3 low, vec3 p, vec3 n) {
	vec2 metre = sky_says(a, low, p + n, n);
	if (metre.y > 0.98) return sky_by(metre);
	vec2 here = sky_says(a, low, p, n);
	float near = sky_by(here);
	if (here.y < 0.06) {
		vec2 half_way = sky_says(a, low, p + n * 0.5, n);
		float past = mix(sky_by(metre + half_way + here), sky_by(half_way), smoothstep(0.02, 0.06, half_way.y));
		near = mix(past, near, smoothstep(0.02, 0.06, here.y));
	}
	return mix(near, sky_by(metre), smoothstep(0.5, 0.98, metre.y));
}

// (turn: how far from the field before to the one now; 0 and 1 are the one or the other alone.)
float sky_open_in(vec3 p, vec3 n, float turn) {
	vec3 q = p + n;
	float inside = sky_inside(q);
	float far_away = 1.0;
	if (inside < 1.0) {
		vec2 g = (q.xz - sky_ground_rect.xy) / sky_ground_rect.zw;
		if (g.x > 0.0 && g.x < 1.0 && g.y > 0.0 && g.y < 1.0) {
			float h = textureLod(sky_ground, g, 0.0).r;
			far_away = smoothstep(h - 10.0, h - 4.0, q.y);
		}
	}
	if (inside <= 0.0) return far_away;
	float near = sky_beside(sky_new < 0.5, sky_field_min(), p, n);
	near *= near;
	if (turn < 1.0) {
		vec3 w = (q - sky_was_min()) / sky_field_size;
		if (all(greaterThan(w, vec3(0.0))) && all(lessThan(w, vec3(1.0)))) {
			float before = sky_beside(sky_new >= 0.5, sky_was_min(), p, n);
			near = mix(before * before, near, turn);
		}
	}
	return mix(far_away, near, inside);
}
float sky_open(vec3 p, vec3 n) { return sky_open_in(p, n, sky_turn); }

// The voxel ground stops streaming about 80 m out, so a long passage ends in a hole that looks out on
// whatever far land lies behind it. A sight line still under the ground at that edge is really in
// rock: what it reaches is drawn black, as the rock it can't really see past would be.
bool sky_walled(vec3 p, vec3 eye) {
	vec3 d = p - eye;
	float l = length(d);
	if (l < 62.0) return false;
	vec3 at = eye + d / l * 60.0;
	vec2 g = (at.xz - sky_ground_rect.xy) / sky_ground_rect.zw;
	return g.x > 0.0 && g.x < 1.0 && g.y > 0.0 && g.y < 1.0 && at.y < textureLod(sky_ground, g, 0.0).r - 4.0;
}
";

    const string Ending = @"
	{
		vec3 sky_at = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
		float open = sky_open(sky_at, normalize(mat3(INV_VIEW_MATRIX) * NORMAL));
		AO = min(AO, open);
		if (sky_walled(sky_at, CAMERA_POSITION_WORLD)) {
			ALBEDO = vec3(0.0);
			EMISSION = vec3(0.0);
			SPECULAR = 0.0;
			METALLIC = 0.0;
		}
	}
";

    /// <summary>
    /// The light on a surface: the engine's own (Burley and GGX, as it has them), and of a lamp's a little whichever way the surface
    /// faces (lamps.gdshaderinc, the ground's light too), so no face in a lit room is pure black.
    /// </summary>
    const string Lamps = @"
#include ""res://shaders/lamps.gdshaderinc""
varying vec3 sky_f0;
float sky_fresnel(float u) { float m = 1.0 - u, n = m * m; return n * n * m; }
void light() {
	float nl = clamp(dot(NORMAL, LIGHT), 0.0, 1.0), nv = max(dot(NORMAL, VIEW), 1e-4);
	vec3 h = normalize(VIEW + LIGHT);
	float nh = clamp(dot(NORMAL, h), 0.0, 1.0), lh = clamp(dot(LIGHT, h), 0.0, 1.0);
	float reached = LIGHT_IS_DIRECTIONAL ? ATTENUATION : ATTENUATION * LAMP_SEEN;
	vec3 lit = LIGHT_COLOR / PI * reached;
	float fd = 2.0 * lh * lh * ROUGHNESS - 0.5;
	float burley = (1.0 + fd * sky_fresnel(nv)) * (1.0 + fd * sky_fresnel(nl)) * nl;
	DIFFUSE_LIGHT += lit * (burley + (LIGHT_IS_DIRECTIONAL ? 0.0 : LAMP_BOUNCE));
	if (ROUGHNESS > 0.0 && nl > 0.0) {
		float a = ROUGHNESS * ROUGHNESS;
		float k = nh * a, d = a / (1.0 - nh * nh + k * k);
		float D = d * d / PI, G = 0.5 / mix(2.0 * nl * nv, nl + nv, a);
		vec3 f = sky_f0 + (clamp(dot(sky_f0, vec3(16.5)), METALLIC, 1.0) - sky_f0) * sky_fresnel(lh);
		SPECULAR_LIGHT += nl * D * G * f * LIGHT_COLOR * reached * SPECULAR_AMOUNT;
	}
}
";

    /// <summary>Whether a shader's lamps can be given <see cref="Lamps"/>: it takes the engine's stock light, with nothing of its own (the far shade's shaders light themselves).</summary>
    static bool Stock(string code)
    {
        string modes = RenderModes(code);
        return !code.Contains("void light(") && !code.Contains("shade.gdshaderinc") && !modes.Contains("diffuse_toon") && !modes.Contains("diffuse_lambert") && !modes.Contains("specular_toon") && !modes.Contains("specular_disabled")
            && !code.Contains("BACKLIGHT") && !code.Contains("SSS_") && !code.Contains("CLEARCOAT") && !code.Contains("RIM =") && !code.Contains("ANISOTROPY");
    }

    /// <summary>
    /// The same for a structure's blocks, which have a light of their own (<see cref="StructureSky"/>), turning from what it was: each of the two alone
    /// where it was worked out from the world round it, else no lighter than the field has it. A craft that sets down or lifts off turns from the one kind
    /// to the other as the field turns to one with it in it or without: its own light goes by the field without it, or its doorways would dim on the way.
    /// </summary>
    const string Own = @"if (dark_turn < 1.0 && dark_alone.x != dark_alone.y) open = sky_open_in(sky_at, normalize(mat3(INV_VIEW_MATRIX) * NORMAL), dark_alone.x);
		AO = mix(min(day_was, max(dark_alone.x, open)), min(day_is, max(dark_alone.y, open)), dark_turn);";

    /// <summary>Where the field sits while there is none: everything then reads as open.</summary>
    public static readonly Vector3 Nowhere = new(1e7f, 1e7f, 1e7f);

    static readonly List<Resource> Keep = new();
    static bool _declared;

    /// <summary>The field's shader globals. Call before any shader compiles.</summary>
    public static void Declare()
    {
        if (_declared) return;
        _declared = true;
        var white = Image.CreateFromData(1, 1, false, Image.Format.Rgba8, new byte[] { 255, 128, 128, 128 });
        var field = new ImageTexture3D();
        field.Create(Image.Format.Rgba8, 1, 1, 1, false, new Godot.Collections.Array<Image> { white });
        Keep.Add(field);
        var ground = ImageTexture.CreateFromImage(Image.CreateFromData(1, 1, false, Image.Format.Rf, new byte[4]));
        Keep.Add(ground);
        var all = new ImageTexture3D();
        all.Create(Image.Format.R8, 1, 1, 1, false, new Godot.Collections.Array<Image> { Image.CreateFromData(1, 1, false, Image.Format.R8, new byte[] { 255 }) });
        Keep.Add(all);
        GalHack.View.Render.Add("sky_air_a", RenderingServer.GlobalShaderParameterType.Sampler3D, all.GetRid());
        GalHack.View.Render.Add("sky_air_b", RenderingServer.GlobalShaderParameterType.Sampler3D, all.GetRid());
        GalHack.View.Render.Add("sky_a", RenderingServer.GlobalShaderParameterType.Sampler3D, field.GetRid());
        GalHack.View.Render.Add("sky_b", RenderingServer.GlobalShaderParameterType.Sampler3D, field.GetRid());
        GalHack.View.Render.Add("sky_a_min", RenderingServer.GlobalShaderParameterType.Vec3, Nowhere);
        GalHack.View.Render.Add("sky_b_min", RenderingServer.GlobalShaderParameterType.Vec3, Nowhere);
        GalHack.View.Render.Add("sky_new", RenderingServer.GlobalShaderParameterType.Float, 0f);
        GalHack.View.Render.Add("sky_turn", RenderingServer.GlobalShaderParameterType.Float, 1f);
        GalHack.View.Render.Add("sky_field_size", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(SkyField.SizeX, SkyField.SizeY, SkyField.SizeZ));
        GalHack.View.Render.Add("sky_ground", RenderingServer.GlobalShaderParameterType.Sampler2D, ground.GetRid());
        GalHack.View.Render.Add("sky_ground_rect", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(Nowhere.X, Nowhere.Z, 1f, 1f));
    }

    // ---- Shaders --------------------------------------------------------------------------------

    /// <summary>A lit spatial shader's code with the field worked in; anything else unchanged.</summary>
    public static string Inject(string code)
    {
        if (!Wants(code)) return code;
        int body = code.IndexOf("void fragment()", System.StringComparison.Ordinal);
        int open = body < 0 ? -1 : code.IndexOf('{', body);
        if (open < 0) return code;
        int depth = 0, close = -1;
        for (int i = open; i < code.Length && close < 0; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) close = i;
        }
        if (close < 0) return code;
        string ending = Ending;
        bool stock = Stock(code);
        if (stock) ending += "\n\tsky_f0 = mix(vec3(0.16 * SPECULAR * SPECULAR), ALBEDO, METALLIC);\n";
        if (code.Contains("uniform vec2 dark_alone")) ending = ending.Replace("AO = min(AO, open);", Own);
        code = code.Insert(close, ending);
        // (a structure's blocks know which of its lamps each spot is seen from: BlockMaterials' own_lamp)
        if (stock) code = code.Insert(code.IndexOf("void fragment()", System.StringComparison.Ordinal), Lamps.Replace("LAMP_SEEN", code.Contains("float own_lamp(") ? "own_lamp(SPECULAR_AMOUNT)" : "1.0"));
        return code.Insert(AfterHeader(code), Globals);
    }

    static bool Wants(string code) =>
        code.Contains("shader_type spatial") && !code.Contains("sky_open(") && !RenderModes(code).Contains("unshaded");

    static string RenderModes(string code)
    {
        int at = code.IndexOf("render_mode", System.StringComparison.Ordinal);
        return at < 0 ? "" : code[at..code.IndexOf(';', at)];
    }

    static int AfterHeader(string code)
    {
        int at = code.IndexOf("render_mode", System.StringComparison.Ordinal);
        if (at < 0) at = code.IndexOf("shader_type", System.StringComparison.Ordinal);
        return code.IndexOf(';', at) + 1;
    }

    static readonly Dictionary<string, Shader> Shaders = new();

    /// <summary>Works the field into a shader material's shader, in place.</summary>
    public static void Patch(ShaderMaterial material)
    {
        Shader shader = material.Shader;
        if (shader == null || shader.GetMeta(Done, false).AsBool()) return;
        string code = shader.Code;
        if (!Wants(code))
        {
            shader.SetMeta(Done, true);
            return;
        }
        if (!Shaders.TryGetValue(code, out Shader patched))
        {
            patched = new Shader { Code = Inject(code) };
            patched.SetMeta(Done, true);
            Shaders[code] = patched;
        }
        material.Shader = patched;
    }

    static readonly StringName Done = "sky_lit";

    // ---- Plain materials ------------------------------------------------------------------------

    const string PlainShader = @"
shader_type spatial;
render_mode CULL, diffuse_burley, specular_schlick_ggx;
uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, hint_default_white;
uniform bool vertex_albedo = false;
uniform bool vertex_srgb = false;
uniform float roughness = 1.0;
uniform float metallic = 0.0;
uniform float specular = 0.5;
void fragment() {
	vec4 c = albedo * texture(albedo_texture, UV);
	if (vertex_albedo) c *= vec4(vertex_srgb ? pow(clamp(COLOR.rgb, 0.0, 1.0), vec3(2.2)) : COLOR.rgb, COLOR.a);
	ALBEDO = c.rgb;
	OPACITY
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}";

    static readonly Dictionary<(BaseMaterial3D.CullModeEnum, bool), Shader> PlainShaders = new();
    static readonly ConditionalWeakTable<Material, Material> Converted = new();

    static Shader PlainOf(BaseMaterial3D.CullModeEnum cull, bool alpha)
    {
        if (PlainShaders.TryGetValue((cull, alpha), out Shader s)) return s;
        string mode = cull switch { BaseMaterial3D.CullModeEnum.Disabled => "cull_disabled", BaseMaterial3D.CullModeEnum.Front => "cull_front", _ => "cull_back" };
        s = new Shader { Code = Inject(PlainShader.Replace("CULL", mode).Replace("OPACITY", alpha ? "ALPHA = c.a;" : "")) };
        s.SetMeta(Done, true);
        return PlainShaders[(cull, alpha)] = s;
    }

    /// <summary>
    /// Whether a plain material can be swapped: lit, in the world, nothing a shader line doesn't
    /// cover. Glowing ones and see-through fx are left alone: code animates those through their
    /// own StandardMaterial3D, and they shine or barely show in the dark anyway. So what can stop
    /// glowing in play is never one: it is a <see cref="DiegeticUi.Screens.LampMaterial"/>.
    /// </summary>
    static bool Swappable(BaseMaterial3D m) =>
        m.ShadingMode == BaseMaterial3D.ShadingModeEnum.PerPixel && m.BillboardMode == BaseMaterial3D.BillboardModeEnum.Disabled
        && !m.EmissionEnabled && !m.NormalEnabled && !m.NoDepthTest && m.DistanceFadeMode == BaseMaterial3D.DistanceFadeModeEnum.Disabled
        && (m.Transparency == BaseMaterial3D.TransparencyEnum.Disabled || m.VertexColorUseAsAlbedo);

    static Material Swap(BaseMaterial3D m)
    {
        if (Converted.TryGetValue(m, out Material done)) return done;
        Material made = m;
        if (Swappable(m))
        {
            var s = new ShaderMaterial { Shader = PlainOf(m.CullMode, m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) };
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("albedo"), m.AlbedoColor);
            if (m.AlbedoTexture != null) s.SetShaderParameter(PlanetSurface.Fx.Names.Of("albedo_texture"), m.AlbedoTexture);
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("vertex_albedo"), m.VertexColorUseAsAlbedo);
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("vertex_srgb"), m.VertexColorIsSrgb);
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("roughness"), m.Roughness);
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("metallic"), m.Metallic);
            s.SetShaderParameter(PlanetSurface.Fx.Names.Of("specular"), m.MetallicSpecular);
            made = s;
        }
        Converted.AddOrUpdate(m, made);
        return made;
    }

    static Material Adapted(Material m)
    {
        if (m is ShaderMaterial s)
        {
            Patch(s);
            return s;
        }
        return m is BaseMaterial3D b ? Swap(b) : m;
    }

    // ---- The world as it comes in ---------------------------------------------------------------

    /// <summary>
    /// The lights a world lights by, for <see cref="SkyLight.LightAt"/>: every real light in play (<see cref="InPlay"/>) in a world is
    /// filed with the world it lights (<see cref="OwnWorld.Lights"/>, the outermost world it is in, <see cref="WorldOf"/>: a cabin's
    /// with the world its hull is in, at any depth). The view's own (the head torch, the hands' flashes) light no world: a sleeper's
    /// torch is theirs, lit from their own state (<see cref="SkyLight"/>'s torches). Sun and moon aren't filed.
    /// </summary>
    public static IReadOnlyCollection<Light3D> LightsOf(Viewport world) => world is OwnWorld w ? w.Lights : System.Array.Empty<Light3D>();

    /// <summary>Whether a light in the tree is filed with its world.</summary>
    public static bool Taken(Light3D l) => WorldOf(l) is OwnWorld w && w.Lights.Contains(l);

    /// <summary>The world a node lights: the outermost world it is in, out through every cabin, or the view's when it is in none.</summary>
    public static Viewport WorldOf(Node n)
    {
        Viewport v = n.GetViewport();
        while (v is OwnWorld w && OwnWorld.Of(w.GetParent()) is { } outer) v = outer;
        return v;
    }

    /// <summary>A light's place in the frame of the world it lights: a cabin's, where its structure stands in it (<see cref="OwnWorld.InWorld"/>).</summary>
    public static Transform3D PlaceOf(Light3D l) => l.GetViewport() is OwnWorld { InWorld: { } stands } ? stands() * l.GlobalTransform : l.GlobalTransform;

    static void File(Light3D l) { if (WorldOf(l) is OwnWorld w) w.Lights.Add(l); }

    /// <summary>(Taken out while still in the tree, so still in the world it was filed with: a hull moved between worlds takes its cabins' lights out and puts them back.)</summary>
    static void Unfile(Light3D l) { if (WorldOf(l) is OwnWorld w) w.Lights.Remove(l); }

    static SceneTree _watching;

    /// <summary>Adapts what is in the tree now and whatever comes in after.</summary>
    public static void Watch(SceneTree tree)
    {
        Patch(GalHack.Structures.Presentation.BlockMaterials.Opaque);
        Patch(GalHack.Structures.Presentation.BlockMaterials.Glass);
        if (_watching == tree) return;
        _watching = tree;
        tree.NodeAdded += Adopt;
        tree.NodeRemoved += node =>
        {
            if (node is Light3D l) Unfile(l);
        };
        Walk(tree.Root);
    }

    static void Walk(Node node)
    {
        Adopt(node);
        foreach (Node child in node.GetChildren()) Walk(child);
    }

    /// <summary>
    /// Whether the field reaches a node, by what it belongs to: a world in play (<see cref="OwnWorld"/>, a cabin nested in its
    /// own included) or the view, outside every world (the head torch, the hands, the figure). An icon, a preview or any other
    /// offscreen view holds a little scene of its own the field knows nothing of, so what is in one is left alone. The viewport a
    /// node draws in is what it belongs to: its world (<see cref="OwnWorld.Of"/>), or the view's when it is in none.
    /// </summary>
    static bool InPlay(Node n) => n.GetViewport() is var v && (v is OwnWorld || v == n.GetTree().Root);

    static void Adopt(Node node)
    {
        if (node is Light3D light)
        {
            if (light is not DirectionalLight3D && InPlay(light)) File(light);
            return;
        }
        if (node is not GeometryInstance3D g || !InPlay(g)) return;
        if (g.MaterialOverride != null)
        {
            g.MaterialOverride = Adapted(g.MaterialOverride);
            return;
        }
        switch (g)
        {
            case MeshInstance3D m when m.Mesh != null:
                for (int i = m.Mesh.GetSurfaceCount() - 1; i >= 0; i--)
                {
                    Material used = m.GetSurfaceOverrideMaterial(i) ?? m.Mesh.SurfaceGetMaterial(i);
                    if (used == null) continue;
                    Material adapted = Adapted(used);
                    if (adapted != used) m.SetSurfaceOverrideMaterial(i, adapted);
                }
                break;
            case MultiMeshInstance3D mm when mm.Multimesh?.Mesh is { } mesh:
                for (int i = mesh.GetSurfaceCount() - 1; i >= 0; i--)
                {
                    Material used = mesh.SurfaceGetMaterial(i);
                    if (used == null) continue;
                    Material adapted = Adapted(used);
                    if (adapted == used) continue;
                    if (mesh is ArrayMesh a) a.SurfaceSetMaterial(i, adapted);
                    else if (mesh is PrimitiveMesh p) p.Material = adapted;
                }
                break;
        }
    }
}
