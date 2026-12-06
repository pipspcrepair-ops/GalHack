using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;

namespace Slice.Tests;

/// <summary>
/// Every drawn frame's pixels whose colour is no number (NaN) or infinite, counted in the HDR scene after the transparent pass
/// (before glow and tone): glow spreads such a pixel into a flash, a hard dark block in a white halo (the far blobs of 30 Nov,
/// the galaxy's heart of 1 Dec). A compute pass reads the bits of every sample, so neither a resolve nor a compiler's fast maths
/// can hide one. <see cref="Watch"/> puts it on a game's view.
/// </summary>
public partial class NanProbe : CompositorEffect
{
    /// <summary>A frame with NaN or Inf pixels: when it was drawn, how many of each and the box each covers on screen, and the camera that drew it.</summary>
    public readonly record struct Bad(ulong Frame, int NaN, int Inf, Rect2I NaNBox, Rect2I InfBox, Vector2I Size, Transform3D Eye, Projection Lens);

    /// <summary>The frames with NaN or Inf pixels, as their counts come back from the graphics card (a frame or two late).</summary>
    public readonly ConcurrentQueue<Bad> Found = new();
    /// <summary>Frames probed so far, and those whose counts have come back.</summary>
    public long Probed, Returned;

    // A pixel is NaN where any of its samples is, else Inf where one is (MS: 1 for a multisampled buffer, read as it is).
    const string Glsl = @"#version 450
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
#if MS
layout(set = 0, binding = 0) uniform sampler2DMS color;
#define FETCH(s) texelFetch(color, at, s)
#else
layout(set = 0, binding = 0) uniform sampler2D color;
#define FETCH(s) texelFetch(color, at, 0)
#endif
layout(set = 0, binding = 1, std430) restrict buffer Counts { uint c[10]; };
layout(push_constant, std430) uniform Size { ivec2 size; int samples; int pad; } p;
// c: NaN pixels, Inf pixels, then each one's box (min x, min y, max x, max y).
void main() {
	ivec2 at = ivec2(gl_GlobalInvocationID.xy);
	if (at.x >= p.size.x || at.y >= p.size.y) return;
	bool nan = false, inf = false;
	for (int s = 0; s < p.samples; s++) {
		uvec3 b = floatBitsToUint(FETCH(s).rgb);
		bvec3 special = equal(b & 0x7f800000u, uvec3(0x7f800000u));
		bvec3 mantissa = notEqual(b & 0x007fffffu, uvec3(0u));
		nan = nan || (special.x && mantissa.x) || (special.y && mantissa.y) || (special.z && mantissa.z);
		inf = inf || any(special);
	}
	if (!inf) return;
	uint o = nan ? 0u : 1u;
	atomicAdd(c[o], 1u);
	atomicMin(c[2u + o * 4u], uint(at.x));
	atomicMin(c[3u + o * 4u], uint(at.y));
	atomicMax(c[4u + o * 4u], uint(at.x));
	atomicMax(c[5u + o * 4u], uint(at.y));
}";

    static readonly uint[] Clear = { 0, 0, uint.MaxValue, uint.MaxValue, 0, 0, uint.MaxValue, uint.MaxValue, 0, 0 };
    static readonly byte[] Cleared = MemoryMarshal.AsBytes(Clear.AsSpan()).ToArray();
    RenderingDevice _rd;
    readonly Rid[] _shader = new Rid[2], _pipeline = new Rid[2];
    Rid _counts, _sampler;

    public NanProbe()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        RenderingServer.CallOnRenderThread(Callable.From(Make));
    }

    void Make()
    {
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null) return;
        for (int ms = 0; ms < 2; ms++)
        {
            RDShaderSpirV spirv = _rd.ShaderCompileSpirVFromSource(new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = Glsl.Replace("#version 450", $"#version 450\n#define MS {ms}") });
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            {
                GD.PushError($"NaN probe: {spirv.CompileErrorCompute}");
                _rd = null;
                return;
            }
            _shader[ms] = _rd.ShaderCreateFromSpirV(spirv);
            _pipeline[ms] = _rd.ComputePipelineCreate(_shader[ms]);
        }
        _counts = _rd.StorageBufferCreate((uint)Cleared.Length, Cleared);
        _sampler = _rd.SamplerCreate(new RDSamplerState());
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        if (_rd == null || !_pipeline[1].IsValid || renderData.GetRenderSceneBuffers() is not RenderSceneBuffersRD buffers) return;
        Vector2I size = buffers.GetInternalSize();
        if (size.X == 0 || size.Y == 0) return;
        _rd.BufferUpdate(_counts, 0, (uint)Cleared.Length, Cleared);
        Rid tex = buffers.GetColorLayer(0);
        int samples = 1 << (int)_rd.TextureGetFormat(tex).Samples, ms = samples > 1 ? 1 : 0;
        var image = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 0 };
        image.AddId(_sampler);
        image.AddId(tex);
        var counts = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = 1 };
        counts.AddId(_counts);
        Rid set = UniformSetCacheRD.GetCache(_shader[ms], 0, new Godot.Collections.Array<RDUniform> { image, counts });
        byte[] push = MemoryMarshal.AsBytes(new[] { size.X, size.Y, samples, 0 }.AsSpan()).ToArray();
        long list = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, _pipeline[ms]);
        _rd.ComputeListBindUniformSet(list, set, 0);
        _rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
        _rd.ComputeListDispatch(list, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        _rd.ComputeListEnd();
        RenderSceneData scene = renderData.GetRenderSceneData();
        _asked.Enqueue((Engine.GetFramesDrawn(), size, scene.GetCamTransform(), scene.GetCamProjection()));
        // (A method of this object, not a closure: a count still on its way as the game quits finds no script, not a dead runtime.)
        _rd.BufferGetDataAsync(_counts, new Callable(this, MethodName.Read));
        System.Threading.Interlocked.Increment(ref Probed);
    }

    /// <summary>Each frame's details as its counts were asked for (they come back in that order).</summary>
    readonly ConcurrentQueue<(long Frame, Vector2I Size, Transform3D Eye, Projection Lens)> _asked = new();

    public void Read(byte[] data)
    {
        if (!_asked.TryDequeue(out var a)) return;
        System.Threading.Interlocked.Increment(ref Returned);
        uint[] c = MemoryMarshal.Cast<byte, uint>(data).ToArray();
        if (c[0] == 0 && c[1] == 0) return;
        Rect2I Box(int o) => c[o] == 0 ? default : new Rect2I((int)c[2 + o * 4], (int)c[3 + o * 4], (int)(c[4 + o * 4] - c[2 + o * 4] + 1), (int)(c[5 + o * 4] - c[3 + o * 4] + 1));
        Found.Enqueue(new Bad((ulong)a.Frame, (int)c[0], (int)c[1], Box(0), Box(1), a.Size, a.Eye, a.Lens));
    }

    /// <summary>Off, and what it holds on the graphics card let go (on the render thread, after any frame still using it).</summary>
    public void Release()
    {
        Enabled = false;
        RenderingServer.CallOnRenderThread(new Callable(this, MethodName.Unmake));
    }

    public void Unmake()
    {
        if (_rd == null) return;
        foreach (Rid r in new[] { _sampler, _counts, _shader[0], _shader[1] }) if (r.IsValid) _rd.FreeRid(r);
        _rd = null;
    }

    /// <summary>
    /// The probe on <paramref name="game"/>'s view (its world environment's compositor, whichever camera draws) and a node that
    /// prints each frame it finds ("NANPIXEL" lines: the frame, the counts and boxes, what lies under them) and keeps them in <see cref="NanWatch.Seen"/>.
    /// </summary>
    public static NanWatch Watch(Node game, string label = "")
    {
        var watch = new NanWatch { Probe = new NanProbe(), Label = label };
        game.AddChild(watch);
        return watch;
    }

    /// <summary>A small square drawing NaN (or, with <paramref name="inf"/>, infinity) wherever it is seen: the probe's own check that it sees them.</summary>
    public static MeshInstance3D Planted(bool inf = false)
    {
        var look = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, cull_disabled;\nuniform uint bits;\nvoid fragment() { ALBEDO = vec3(uintBitsToFloat(bits)); }" } };
        look.SetShaderParameter("bits", inf ? 0x7f800000u : 0x7fc00000u);
        return new MeshInstance3D { Name = inf ? "PlantedInf" : "PlantedNaN", Mesh = new QuadMesh { Size = new Vector2(0.1f, 0.1f) }, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }
}

/// <summary>The main thread's side of a <see cref="NanProbe"/>: keeps it on the view's environment, and prints and keeps what it finds.</summary>
public partial class NanWatch : Node
{
    public NanProbe Probe;
    public string Label = "";
    /// <summary>Every frame found, with what the view was doing as it was drawn (<see cref="Stop"/>).</summary>
    public readonly List<(NanProbe.Bad Bad, string Stop)> Seen = new();
    /// <summary>What the view is doing, set by its script: each frame found is told by the one in force as it was drawn.</summary>
    public string Stop
    {
        get => _stops[^1].Stop;
        set => _stops.Add((Engine.GetFramesDrawn(), value));
    }
    readonly List<(long From, string Stop)> _stops = new() { (0, "") };
    /// <summary>Called on the main thread with each frame found as it comes back (a shot of the frame drawn then, say).</summary>
    public Action<NanProbe.Bad> OnBad;
    /// <summary>Hangs a planted NaN square and an Inf one a metre before the view's camera for this many frames (the probe's own check).</summary>
    public int Plant;
    MeshInstance3D[] _planted;
    string _told;

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    /// <summary>
    /// Stops probing and waits (a few frames) for the counts still on their way, so the probe is let go with no read waiting
    /// on its buffer (two runs that quit with one on its way ended in an access violation).
    /// </summary>
    public IEnumerable<int> Drain()
    {
        Probe.Enabled = false;
        for (int i = 0; i < 60 && System.Threading.Interlocked.Read(ref Probe.Returned) < System.Threading.Interlocked.Read(ref Probe.Probed); i++) yield return 0;
    }

    public override void _ExitTree()
    {
        Probe?.Release();
        GD.Print($"NANPIXEL {Label}probed {Probe?.Probed ?? 0} frames ({Probe?.Returned ?? 0} read back), {Seen.Count} with NaN or Inf pixels");
    }

    public override void _Process(double delta)
    {
        if (Probe == null) return;
        if (Plant > 0 && Probe.Probed > 0 && GetViewport().GetCamera3D() is { } eye)
        {
            if (_planted == null)
            {
                _planted = new[] { NanProbe.Planted(), NanProbe.Planted(inf: true) };
                for (int i = 0; i < 2; i++)
                {
                    eye.AddChild(_planted[i]);
                    _planted[i].Position = new Vector3(i * 0.2f - 0.6f, 0.3f, -1f); // up and to the left, clear of the middle
                }
            }
            if (--Plant == 0) foreach (MeshInstance3D m in _planted) m.QueueFree();
        }
        // Kept on whichever world environment draws the view now (a world's sky can be rebuilt). Each world sits in a viewport of
        // its own that is never drawn; the view draws one by taking its World3D (T2.2), so the environment is the one in that world.
        foreach (WorldEnvironment w in GetParent().FindChildren("*", "WorldEnvironment", true, false).OfType<WorldEnvironment>())
        {
            if (w.GetViewport().FindWorld3D() != GetViewport().FindWorld3D()) continue;
            w.Compositor ??= new Compositor();
            if (!w.Compositor.CompositorEffects.Contains(Probe)) w.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(w.Compositor.CompositorEffects) { Probe };
        }
        while (Probe.Found.TryDequeue(out NanProbe.Bad b))
        {
            string stop = _stops.FindLast(s => s.From <= (long)b.Frame).Stop ?? "";
            Seen.Add((b, stop));
            // Each new kind of frame is told, and every hundredth of a run of alike ones.
            string kind = $"{b.NaN > 0}{b.Inf > 0}{b.NaNBox}{b.InfBox}";
            if (kind != _told || Seen.Count % 100 == 0)
            {
                GD.Print(System.FormattableString.Invariant($"NANPIXEL {Label}frame {b.Frame} ({stop}): {b.NaN} NaN px in {b.NaNBox}, {b.Inf} Inf px in {b.InfBox} of {b.Size}; camera at {b.Eye.Origin:F1} facing {-b.Eye.Basis.Z:F2} ({Seen.Count} found so far)"));
                GD.Print($"NANPIXEL {Label}  under it: {Under(b, b.NaN > 0 ? b.NaNBox : b.InfBox)}");
            }
            _told = kind;
            OnBad?.Invoke(b);
        }
    }

    /// <summary>
    /// What lies along the ray through a box's middle as the frame's camera drew it: the drawings whose bounds it crosses, nearest
    /// first (node, type, shader), and how far it points from each light's way.
    /// </summary>
    public string Under(NanProbe.Bad b, Rect2I box)
    {
        Vector3 way = Ray(b, box), from = b.Eye.Origin;
        var hits = new List<(float At, string What)>();
        foreach (Node n in GetParent().FindChildren("*", "GeometryInstance3D", true, false))
        {
            if (n is not GeometryInstance3D g || !g.IsVisibleInTree()) continue;
            Aabb bounds = g.GlobalTransform * g.GetAabb();
            if (bounds.Size.LengthSquared() > 1e12f || Enters(bounds, from, way) is not float at) continue;
            Material m = g.MaterialOverride ?? (g is MeshInstance3D mi && mi.Mesh?.GetSurfaceCount() > 0 ? mi.GetActiveMaterial(0) : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh?.SurfaceGetMaterial(0) : null);
            string shader = m is ShaderMaterial sm ? sm.Shader?.ResourcePath is { Length: > 0 } p ? p.GetFile() : "inline shader" : m?.GetType().Name ?? "no material";
            hits.Add((at, $"{g.GetPath().ToString().Replace("/root/", "")} ({g.GetType().Name}, {shader}) {at:F0} m"));
        }
        string lights = string.Join(", ", GetParent().FindChildren("*", "DirectionalLight3D", true, false).OfType<DirectionalLight3D>().Where(l => l.IsVisibleInTree())
            .Select(l => $"{l.Name} {Mathf.RadToDeg(way.AngleTo(l.GlobalBasis.Z)):F2} deg off"));
        // Bounds round the eye itself (the ground, the sea) say little: they are named after the rest.
        var round = hits.Where(h => h.At <= 0f).Select(h => h.What[..h.What.IndexOf(" (")]).ToList();
        return System.FormattableString.Invariant($"ray {way:F3}; {string.Join("; ", hits.Where(h => h.At > 0f).OrderBy(h => h.At).Take(8).Select(h => h.What))}; round the eye: {round.Count} ({string.Join(", ", round.Take(6))}); lights: {lights}");
    }

    /// <summary>The way through a box's middle from the camera that drew the frame.</summary>
    public static Vector3 Ray(NanProbe.Bad b, Rect2I box)
    {
        // (The drawn lens is flipped for the device: its y runs down the screen.)
        Vector2 ndc = new((box.Position.X + box.Size.X * 0.5f) / b.Size.X * 2f - 1f, (box.Position.Y + box.Size.Y * 0.5f) / b.Size.Y * 2f - 1f);
        Vector4 far = b.Lens.Inverse() * new Vector4(ndc.X, ndc.Y, 1f, 1f);
        return (b.Eye.Basis * (new Vector3(far.X, far.Y, far.Z) / far.W)).Normalized();
    }

    /// <summary>How far along a ray it enters a box (0 from inside), or null where it misses.</summary>
    static float? Enters(Aabb box, Vector3 from, Vector3 way)
    {
        float near = 0f, far = float.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            float lo = (box.Position[k] - from[k]) / way[k], hi = (box.End[k] - from[k]) / way[k];
            if (lo > hi) (lo, hi) = (hi, lo);
            near = MathF.Max(near, float.IsNaN(lo) ? near : lo);
            far = MathF.Min(far, float.IsNaN(hi) ? far : hi);
        }
        return near <= far ? near : null;
    }
}
