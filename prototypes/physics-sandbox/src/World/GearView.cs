using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using N = System.Numerics;

namespace PhysicsSandbox.World;

/// <summary>Draws a vessel's landing legs as far out as they are: the gear blocks' own limbs (<see cref="LandingLeg"/>), in the sandbox's plain colours. Presentation only.</summary>
public partial class GearView : Node3D
{
    static readonly StandardMaterial3D Plain = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.6f, Metallic = 0.2f };

    Ship _ship;
    readonly List<(LandingLeg Form, Mat3 Turn, (Limb Limb, MeshInstance3D Node)[] Limbs)> _legs = new();

    public void Setup(Ship ship)
    {
        _ship = ship;
        Structure s = ship.Structure;
        foreach (var (_, b) in s.Working())
        {
            BlockType t = s.LookOf(b);
            if (t.Function != "gear") continue;
            _legs.Add((LandingLeg.Of(t.Size.X, t.Size.Z), Orientations.Matrix(b.Rot), t.Detail.Where(p => p.Motion is { Kind: MotionKind.Leg }).GroupBy(p => (Limb)(int)p.Motion.Value.Phase).Select(g =>
            {
                var node = new MeshInstance3D { Mesh = Drawn(g, t.Size.ToVector3()) };
                AddChild(node);
                return (g.Key, node);
            }).ToArray()));
        }
        Refresh();
    }

    /// <summary>A limb's faces, in its block's frame from the middle of its underside.</summary>
    static Mesh Drawn(IEnumerable<Part> parts, N.Vector3 size)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (Part p in parts.SelectMany(p => p.Pieces ?? new List<Part> { p }))
            foreach (Polygon q in p.Polygons)
            {
                Vector3[] at = q.Points.Select(v => ((v + new N.Vector3(0, 0.5f, 0)) * size).ToGodot()).ToArray();
                tool.SetColor(Palette.Hex(p.Finish.Color.Value));
                tool.SetNormal(N.Vector3.Normalize(q.Normal / size).ToGodot());
                for (int i = 1; i + 1 < at.Length; i++) foreach (int k in new[] { 0, i + 1, i }) tool.AddVertex(at[k]); // (clockwise is the front)
            }
        tool.SetMaterial(Plain);
        return tool.Commit();
    }

    public void Refresh()
    {
        LandingGear gear = _ship?.Vessel?.Gear;
        if (gear == null) return;
        for (int i = 0; i < gear.Count && i < _legs.Count; i++)
        {
            var (form, turn, limbs) = _legs[i];
            Basis block = new(turn.Apply(N.Vector3.UnitX).ToGodot(), turn.Apply(N.Vector3.UnitY).ToGodot(), turn.Apply(N.Vector3.UnitZ).ToGodot());
            LegPose pose = form.At(gear.Reach(i), N.Vector3.UnitY);
            foreach (var (limb, node) in limbs)
            {
                Vector3 At(N.Vector3 v) => form.Moved(limb, v, pose).ToGodot();
                Vector3 o = At(default);
                node.Transform = new Transform3D(block, gear.Leg(i).Hip.ToGodot()) * new Transform3D(new Basis(At(N.Vector3.UnitX) - o, At(N.Vector3.UnitY) - o, At(N.Vector3.UnitZ) - o), o);
            }
        }
    }
}
