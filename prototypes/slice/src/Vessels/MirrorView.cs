using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// The mirror one stands at (T7.40): the room drawn once more from behind its glass, the sleeper in it too, while the eye is near and before it. One at a time,
/// the nearest; every other mirror, and any past <see cref="Near"/>, keeps the plain sheen its piece is drawn with.
/// </summary>
public partial class MirrorView : Node3D
{
    /// <summary>How near the eye must be, m.</summary>
    public const float Near = 4f;

    /// <summary>How fine its picture is, points a metre of glass, and at the most.</summary>
    const float Fine = 260f, Most = 900f;

    /// <summary>How far past its glass the room is drawn, m.</summary>
    const float Deep = 30f;

    /// <summary>How long it takes to come and go over the last half metre of <see cref="Near"/>, m.</summary>
    const float Fades = 0.6f;

    /// <summary>The runs of mirrors on each structure met, as its blocks were then; none is kept by it once it has left the game.</summary>
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, Found> _known = new();
    sealed record Found(int Version, List<Glass> Of);
    SubViewport _view;
    Camera3D _eye;
    MeshInstance3D _pane;
    ShaderMaterial _face;
    Glass _on;

    /// <summary>One run of mirrors: its glass's middle in its structure, the way it faces, up, and its width and height, m.</summary>
    public sealed record Glass(Vessel Of, N.Vector3 Middle, N.Vector3 Out, N.Vector3 Up, float Wide, float High);

    /// <summary>Every mirror keeps its plain sheen.</summary>
    public bool Off { get; set; }

    /// <summary>Its picture's view, for its times (tests).</summary>
    public Rid View => _view.GetViewportRid();

    /// <summary>The run whose reflection is drawn now, or null.</summary>
    public Glass Shown => _pane is { Visible: true } ? _on : null;

    public override void _Ready()
    {
        _view = new SubViewport { Name = "Room", Size = new Vector2I(64, 64), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, UseHdr2D = true, HandleInputLocally = false, GuiDisableInput = true };
        AddChild(_view);
        _view.AddChild(_eye = new Camera3D { Name = "Eye", KeepAspect = Camera3D.KeepAspectEnum.Height });
        _face = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;
uniform sampler2D room : filter_linear, repeat_disable;
uniform float shown = 0.0;
void fragment() {
    ALBEDO = texture(room, vec2(1.0 - UV.x, UV.y)).rgb * vec3(0.90, 0.93, 0.93); // (silver takes a little of the light)
    ALPHA = shown;
}" } };
        _face.SetShaderParameter("room", _view.GetTexture());
        AddChild(_pane = new MeshInstance3D { Name = "Pane", Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = _face, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false });
    }

    /// <summary>The runs of mirrors on <paramref name="v"/>, found again only when its blocks change.</summary>
    List<Glass> On(Vessel v)
    {
        if (_known.TryGetValue(v, out Found k) && k.Version == v.Structure.Version) return k.Of;
        Structure s = v.Structure;
        var of = new List<Glass>();
        var left = new Dictionary<Int3, Block>();
        foreach (var (at, b) in s.Devices()) if (s.TypeOf(b).Function == "mirror" && !b.Broken) left[at] = b;
        while (left.Count > 0)
        {
            var (first, b) = left.OrderBy(m => (m.Key.X, m.Key.Y, m.Key.Z)).First();
            Mat3 turn = Orientations.Matrix(b.Rot);
            N.Vector3 up = turn.Apply(N.Vector3.UnitY), front = turn.Apply(-N.Vector3.UnitZ), across = N.Vector3.Cross(up, front);
            var step = new Int3((int)MathF.Round(across.X), (int)MathF.Round(across.Y), (int)MathF.Round(across.Z));
            Int3 a = first, z = first;
            left.Remove(first);
            bool Joins(Int3 c) => left.TryGetValue(c, out Block o) && o.Rot == b.Rot;
            while (Joins(a - step)) left.Remove(a -= step);
            while (Joins(z + step)) left.Remove(z += step);
            float cells = (new N.Vector3(z.X - a.X, z.Y - a.Y, z.Z - a.Z)).Length() + 1f;
            N.Vector3 mid = (new N.Vector3(a.X, a.Y, a.Z) + new N.Vector3(z.X, z.Y, z.Z)) * 0.5f * s.Grid.CellSize;
            of.Add(new Glass(v, mid + front * (Looks.MirrorFace - 0.5f) + up * ((Looks.MirrorLow + Looks.MirrorHigh) * 0.5f - 0.5f), front, up, cells - 2f * Looks.MirrorEdge, Looks.MirrorHigh - Looks.MirrorLow));
        }
        _known.AddOrUpdate(v, new Found(s.Version, of));
        return of;
    }

    /// <summary>Drawn for this frame's eye; <paramref name="vessels"/> are the structures of the world it is in.</summary>
    public void Look(Camera3D by, IReadOnlyList<Vessel> vessels)
    {
        Vector3 e = by.GlobalPosition;
        Glass best = null;
        float nearest = Near;
        foreach (Vessel v in Off ? Array.Empty<Vessel>() : vessels)
        {
            if (v.Drawn is not { } drawn || !drawn.IsInsideTree() || On(v) is not { Count: > 0 } runs) continue;
            Vector3 l = drawn.GlobalTransform.AffineInverse() * e;
            var at = new N.Vector3(l.X, l.Y, l.Z);
            foreach (Glass g in runs)
            {
                N.Vector3 d = at - g.Middle, across = N.Vector3.Cross(g.Up, g.Out);
                float off = N.Vector3.Dot(d, g.Out);
                if (off < 0.05f) continue; // behind it
                float x = MathF.Max(0f, MathF.Abs(N.Vector3.Dot(d, across)) - g.Wide * 0.5f), y = MathF.Max(0f, MathF.Abs(N.Vector3.Dot(d, g.Up)) - g.High * 0.5f);
                float far = MathF.Sqrt(off * off + x * x + y * y);
                if (far >= nearest || !Seen(by, drawn, g)) continue;
                (best, nearest) = (g, far);
            }
        }
        _on = best;
        _pane.Visible = best != null;
        _view.RenderTargetUpdateMode = best != null ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (best == null) return;

        Transform3D place = best.Of.Drawn.GlobalTransform;
        static Vector3 G(N.Vector3 v) => new(v.X, v.Y, v.Z);
        Vector3 mid = place * G(best.Middle), n = (place.Basis * G(best.Out)).Normalized(), up2 = (place.Basis * G(best.Up)).Normalized();
        float away = (e - mid).Dot(n);
        Vector3 from = e - n * (2f * away);
        // The eye's image behind the glass looks out through it: what it sees through each point of the glass is what is mirrored there.
        var turned = Basis.LookingAt(n, up2);
        _eye.GlobalTransform = new Transform3D(turned, from);
        Vector3 to = mid - from;
        _eye.SetFrustum(best.High, new Vector2(to.Dot(turned.X), to.Dot(turned.Y)), away + 0.01f, away + Deep);
        float fine = Mathf.Min(Fine, Most / Mathf.Max(best.Wide, best.High));
        var size = new Vector2I(Mathf.Max(16, Mathf.RoundToInt(best.Wide * fine)), Mathf.Max(16, Mathf.RoundToInt(best.High * fine)));
        if (_view.Size != size) _view.Size = size;
        _eye.CullMask = by.CullMask & ~(1u << (Slice.Player.Hands.Layer - 1)) | 1u << (Slice.Player.CharacterModel.BodyLayer - 1) | 1u << (Slice.Player.CharacterModel.HeadLayer - 1); // the sleeper whole, as the eye itself never sees it, and not the hands before that eye
        // (A quad faces its own +z, its u along its +x: turned to face out, its x runs against the eye's image's, so its picture is laid the other way round.)
        _pane.GlobalTransform = new Transform3D(new Basis(-turned.X * best.Wide, turned.Y * best.High, n), mid + n * 0.002f);
        _face.SetShaderParameter("shown", Mathf.Clamp((Near - nearest) / Fades, 0f, 1f));
    }

    static bool Seen(Camera3D by, Node3D drawn, Glass g)
    {
        N.Vector3 across = N.Vector3.Cross(g.Up, g.Out) * (g.Wide * 0.5f), up = g.Up * (g.High * 0.5f);
        var c = new[] { g.Middle - across - up, g.Middle + across - up, g.Middle - across + up, g.Middle + across + up }.Select(p => drawn.GlobalTransform * new Vector3(p.X, p.Y, p.Z)).ToArray();
        return !by.GetFrustum().Any(p => c.All(p.IsPointOver));
    }
}
