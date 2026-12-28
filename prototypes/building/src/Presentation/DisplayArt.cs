using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using NVec = System.Numerics.Vector2;

namespace GalHack.Structures.Presentation;

/// <summary>A display where a device has it: what it shows, and its pane's middle and half its width and height as vectors, metres.</summary>
public readonly record struct DisplayPane(Display Shows, Vector3 Middle, Vector3 Right, Vector3 Up)
{
    public Vector2 Size => new(2 * Right.Length(), 2 * Up.Length());

    /// <summary>How far before the glass it is drawn, m: it never fights it.</summary>
    const float Clear = 0.002f;

    /// <summary>Its frame: x to its right, y up, z out of it.</summary>
    public Transform3D Frame
    {
        get
        {
            Vector3 x = Right.Normalized(), y = Up.Normalized(), z = x.Cross(y);
            return new Transform3D(new Basis(x, y, z), Middle + z * Clear);
        }
    }

    public DisplayPane Moved(Vector3 by) => this with { Middle = Middle + by };
}

/// <summary>
/// Draws the displays (<see cref="Display"/>): one picture and one material for each kind, every display of it alike but for the figures
/// handed to its own drawing (<see cref="Show"/>). It is a pane of light: it takes no light, casts none and no shadow.
/// </summary>
public static class DisplayArt
{
    /// <summary>Points of the picture a unit of the drawing.</summary>
    const float Fine = Diagram.Fine;

    /// <summary>How far off a display is seen at all, m: one of a metre is a dozen points of a screen there.</summary>
    public const float Seen = 40f;

    /// <summary>A kind's material, made when the first of the kind is drawn, and its picture, made on a worker: it is dark for the moment that takes.</summary>
    sealed class Art
    {
        public readonly ShaderMaterial Material = new() { Shader = TheShader.Value };
        public readonly Task<Texture2D> Picture;

        public Art(Display d)
        {
            Picture = Task.Run(() => Drawn(d));
            Dress(Material, d);
        }

        /// <summary>Gives a material the kind's drawn readings, and its picture once that is made.</summary>
        public void Dress(ShaderMaterial material, Display d)
        {
            material.SetShaderParameter("drawn", Enumerable.Range(0, Shows.Length).Select(i => Four(d.Drawn, i)).ToArray());
            if (Picture.IsCompletedSuccessfully) material.SetShaderParameter("art", Picture.Result);
            else Picture.ContinueWith(t => Callable.From(() => { if (GodotObject.IsInstanceValid(material)) material.SetShaderParameter("art", t.Result); }).CallDeferred(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }
    }

    /// <summary>A material of a structure's own for a kind that shows pictures of it (<see cref="Display.Views"/>, the shader's <c>views</c>).</summary>
    internal static ShaderMaterial Own(Display d)
    {
        var own = new ShaderMaterial { Shader = TheShader.Value };
        Arts[d].Value.Dress(own, d);
        return own;
    }

    static readonly IReadOnlyDictionary<Display, Lazy<Art>> Arts = Display.All.ToDictionary(d => d, d => new Lazy<Art>(() => new Art(d)));
    static readonly Lazy<Shader> TheShader = new(() => new Shader { Code = Code() });

    /// <summary>The names of the shader's figures, four to a value.</summary>
    static readonly string[] Shows = Enumerable.Range(0, (Figures.Count + 3) / 4).Select(i => $"shows{i}").ToArray();

    /// <summary>A display's drawing under a structure, its figures not told yet: dark till they are.</summary>
    public static MeshInstance3D Node(in DisplayPane pane, string name)
    {
        var mesh = new ArrayMesh();
        Add(mesh, pane.Shows, pane.Size, Transform3D.Identity);
        var node = new MeshInstance3D
        {
            Name = name, Mesh = mesh, MaterialOverride = Arts[pane.Shows].Value.Material, Transform = pane.Frame, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeEnd = Seen, ProcessMode = Godot.Node.ProcessModeEnum.Disabled,
        };
        node.SetInstanceShaderParameter("live", 1f);
        Show(node, Figures.Blank(), null);
        return node;
    }

    /// <summary>Hands a display its figures, those of them that changed since <paramref name="was"/> (null: all). How many values were handed over.</summary>
    public static int Show(GeometryInstance3D node, float[] now, float[] was)
    {
        int told = 0;
        for (int i = 0; i < Shows.Length; i++)
        {
            Vector4 v = Four(now, i);
            if (was != null && v == Four(was, i)) continue;
            node.SetInstanceShaderParameter(Shows[i], v);
            told++;
        }
        return told;
    }

    static Vector4 Four(float[] of, int i)
    {
        float At(int k) => i * 4 + k < of.Length ? of[i * 4 + k] : Figures.None;
        return new Vector4(At(0), At(1), At(2), At(3));
    }

    /// <summary>A display as part of a mesh that belongs to no structure (a picture, a preview): it shows what it was drawn with.</summary>
    public static void AddTo(ArrayMesh mesh, in DisplayPane pane)
    {
        Add(mesh, pane.Shows, pane.Size, pane.Frame);
        Art art = Arts[pane.Shows].Value;
        art.Material.SetShaderParameter("art", art.Picture.Result); // (a picture is taken at once: it waits)
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, art.Material);
    }

    /// <summary>
    /// A display's art as a picture: its drawing, with the signs in it from the set's own masks. Its colours are multiplied by how much each point covers, so that
    /// its smaller mipmaps keep them at an edge.
    /// </summary>
    static Texture2D Drawn(Display d)
    {
        var art = new Image();
        if (art.LoadSvgFromString(d.Art, Fine) != Error.Ok) throw new InvalidOperationException($"display '{d.Name}': its drawing can't be read");
        art.Convert(Image.Format.Rgba8);
        int w = art.GetWidth(), h = art.GetHeight();
        byte[] px = art.GetData();
        List<Image> masks = SignSet.MaskPictures(Stencils.Names.Count);
        foreach (ArtSign sign in d.Signs)
        {
            int at = Stencils.Names.ToList().IndexOf(sign.Name);
            if (at < 0) throw new InvalidOperationException($"display '{d.Name}': no sign '{sign.Name}' in the set");
            int size = Mathf.RoundToInt(sign.Size * Fine), x0 = Mathf.RoundToInt(sign.X * Fine), y0 = Mathf.RoundToInt(sign.Y * Fine);
            Image mask = masks[at];
            mask.ClearMipmaps();
            mask.Resize(size, size, Image.Interpolation.Lanczos);
            byte[] cover = mask.GetData();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = 4 * ((y0 + y) * w + x0 + x);
                    float a = cover[y * size + x] / 255f, under = px[i + 3] / 255f * (1 - a), all = a + under;
                    if (all <= 0) continue;
                    for (int k = 0; k < 3; k++) px[i + k] = (byte)MathF.Round(((sign.Color >> 16 - 8 * k & 255) * a + px[i + k] * under) / all);
                    px[i + 3] = (byte)MathF.Round(all * 255);
                }
        }
        for (int i = 0; i < px.Length; i += 4)
        {
            if (px[i + 3] == 255) continue;
            Color c = new Color(px[i] / 255f, px[i + 1] / 255f, px[i + 2] / 255f).SrgbToLinear() * (px[i + 3] / 255f);
            c = c.LinearToSrgb();
            (px[i], px[i + 1], px[i + 2]) = ((byte)MathF.Round(c.R * 255), (byte)MathF.Round(c.G * 255), (byte)MathF.Round(c.B * 255));
        }
        art.SetData(w, h, false, Image.Format.Rgba8, px);
        art.GenerateMipmaps();
        return ImageTexture.CreateFromImage(art);
    }

    /// <summary>
    /// The pane, <paramref name="size"/> m: its glass's dark, the dark drawing as large as goes on it, then each live part, painted in that order. A corner has its
    /// place in the picture; the share it stands for and what moves, fills and lets it be (figures by number, −1 none); how it moves: from what it turns about, how far
    /// it turns and slides (metres, along the pane's right and up: its tangent, and square to it).
    /// </summary>
    static void Add(ArrayMesh mesh, Display d, Vector2 size, Transform3D at)
    {
        var points = new List<Vector3>();
        var uvs = new List<Vector2>();
        List<float> how = new(), moves = new(), when = new();
        var triangles = new List<int>();
        float unit = MathF.Min(size.X / d.Width, size.Y / d.Height);
        Vector2 On(NVec p) => new((p.X - d.Width / 2) * unit, (d.Height / 2 - p.Y) * unit);
        void Corner(Vector2 p, NVec from, float share, LivePart part)
        {
            points.Add(at * new Vector3(p.X, p.Y, 0));
            uvs.Add(new Vector2(from.X / d.ArtWidth, from.Y / d.ArtHeight));
            how.AddRange(new[] { share, Of(part?.Fills), Of(part?.Moves), Of(part?.While) });
            Vector2 arm = part == null ? default : p - On(part.Pivot);
            moves.AddRange(new[] { arm.X, arm.Y, (part?.Slide.X ?? 0) * unit, -(part?.Slide.Y ?? 0) * unit });
            when.AddRange(new[] { MathF.Max(part?.Least ?? -9, -9), MathF.Min(part?.Most ?? 9, 9), part?.Turn ?? 0, 0 });
        }
        static float Of(DisplayFigure? f) => f is DisplayFigure has ? (float)has : -1;
        void Close(int n)
        {
            int first = points.Count - n;
            for (int i = 1; i + 1 < n; i++) triangles.AddRange(new[] { first, first + i, first + i + 1 }); // (clockwise as seen: the drawing's y runs down)
        }
        foreach (var (x, y) in new[] { (-0.5f, 0.5f), (0.5f, 0.5f), (0.5f, -0.5f), (-0.5f, -0.5f) }) Corner(new Vector2(x, y) * size, Display.Empty, -1, null);
        Close(4);
        foreach (NVec p in new NVec[] { new(0, 0), new(d.Width, 0), new(d.Width, d.Height), new(0, d.Height) }) Corner(On(p), p, -1, null);
        Close(4);
        foreach (ArtView view in d.Views)
        {
            foreach (NVec c in new NVec[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) })
            {
                Vector2 corner = On(view.At + view.Size * c);
                Corner(corner, default, -1, null);
                NVec from = view.From + view.Of * c;
                uvs[^1] = new Vector2(from.X, from.Y);
                when[^1] = view.BowUp ? 2 : 1;
                if (!view.BowUp) continue;
                Vector2 arm = corner - On(view.At + view.Size / 2); // (from its place's middle: the shader draws the corner in to the structure's own shape)
                (moves[^4], moves[^3]) = (arm.X, arm.Y);
            }
            Close(4);
        }
        foreach (LivePart part in d.Parts)
        {
            for (int i = 0; i < part.At.Length; i++) Corner(On(part.At[i]), part.From[i], part.Share[i], part);
            Close(part.At.Length);
        }
        Vector3 right = at.Basis.X.Normalized(), outwards = at.Basis.Z.Normalized();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = Enumerable.Repeat(outwards, points.Count).ToArray();
        arrays[(int)Mesh.ArrayType.Tangent] = Enumerable.Range(0, points.Count).SelectMany(_ => new[] { right.X, right.Y, right.Z, 1f }).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = how.ToArray();
        arrays[(int)Mesh.ArrayType.Custom1] = moves.ToArray();
        arrays[(int)Mesh.ArrayType.Custom2] = when.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = triangles.ToArray();
        const long Four = (long)Mesh.ArrayCustomFormat.RgbaFloat;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)(Four << (int)Mesh.ArrayFormat.FormatCustom0Shift
            | Four << (int)Mesh.ArrayFormat.FormatCustom1Shift | Four << (int)Mesh.ArrayFormat.FormatCustom2Shift));
    }

    /// <summary>The one shader: it knows no kind, only figures by their number.</summary>
    static string Code() => $@"
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_back, fog_disabled, shadows_disabled;
uniform sampler2D art : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent;
uniform sampler2D views : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent; // the structure's own pictures (CUSTOM2.w: 1 a share of them, 2 the view from above, bow up)
uniform vec4 above = vec4(0.0); // where that view lies in them, points: its corner and its size, the bow at its left
uniform vec4 drawn[{Shows.Length}];
// In a picture a display's pane is one mesh with its piece, and what is set on it goes by number: the power is the blocks' own, first, and the rest are past the last of theirs.
{string.Concat(Shows.Select((s, i) => $"instance uniform vec4 {s} : instance_index({12 + i}) = vec4(-1.0);\n"))}
instance uniform float live : instance_index(11) = 0.0; // it is a structure's: it shows its figures, not those it was drawn with
instance uniform float powered : instance_index(0) = 1.0;
varying float share;
varying flat float level;
varying flat float own;
varying flat float lit;

void vertex() {{
    vec4 of[{Shows.Length}] = {{ {string.Join(", ", Shows.Select((s, i) => $"live > 0.5 ? {s} : drawn[{i}]"))} }};
    share = CUSTOM0.x;
    own = CUSTOM2.w;
    level = 2.0;
    bool there = true;
    if (CUSTOM0.y > -0.5) {{ int f = int(CUSTOM0.y + 0.5); level = of[f / 4][f % 4]; }}
    if (CUSTOM0.w > -0.5) {{ int f = int(CUSTOM0.w + 0.5); float v = of[f / 4][f % 4]; there = v >= CUSTOM2.x && v < CUSTOM2.y; }}
    if (CUSTOM0.z > -0.5) {{
        int f = int(CUSTOM0.z + 0.5);
        float v = of[f / 4][f % 4];
        there = there && v >= 0.0;
        float turn = CUSTOM2.z * v, s = sin(turn), c = cos(turn);
        vec2 arm = CUSTOM1.xy;
        vec2 by = vec2(arm.x * c + arm.y * s, arm.y * c - arm.x * s) - arm + CUSTOM1.zw * v; // (clockwise as seen)
        VERTEX += TANGENT * by.x + cross(NORMAL, TANGENT) * by.y;
    }}
    if (own > 1.5) {{ // (as large as the whole structure fits its place, a quarter turn clockwise)
        there = there && above.z > 0.5;
        vec2 arm = CUSTOM1.xy, side = sign(arm), size = max(above.wz, vec2(1.0));
        vec2 by = side * size * min(abs(arm.x) / size.x, abs(arm.y) / size.y) - arm;
        VERTEX += TANGENT * by.x + cross(NORMAL, TANGENT) * by.y;
        UV = (above.xy + above.zw * (0.5 - 0.5 * side.yx)) / vec2(textureSize(views, 0));
    }}
    if (!there) VERTEX = vec3(0.0); // (all its corners at one point: nothing is drawn)
    lit = powered * (1.0 - smoothstep({FormattableString.Invariant($"{Seen - 6:F1}, {Seen - 1:F1}")}, length(NODE_POSITION_VIEW)));
}}

void fragment() {{
    float edge = fwidth(share);
    float past = clamp((level - share) / max(edge, 1e-5), 0.0, 1.0);
    vec4 t = (own > 0.5 ? texture(views, UV) : texture(art, UV)) * (past * lit);
    ALBEDO = t.rgb;
    ALPHA = t.a;
}}";
}
