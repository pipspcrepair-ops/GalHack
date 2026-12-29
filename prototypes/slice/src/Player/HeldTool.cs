using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Items;
using Godot;
using Slice.Arms;
using Slice.Items;

namespace Slice.Player;

/// <summary>
/// The hand tools' models, each a drawing of its own (<see cref="ToolDrawings"/>).
/// The first-person hands hold exactly this and the inventory icons render exactly this, because
/// both ask <see cref="ItemModels"/>, which asks here. Its parts sit where the glove holds them
/// (the grip at about 0.17, -0.21, -0.33 in the hands' frame) and the barrel points down -Z.
/// </summary>
public static class HeldTool
{
    /// <summary>Where a drawn tool sits in the hands' rig: smaller than drawn, as the guns are, its grip and its muzzle where every tool has them.</summary>
    public static readonly Transform3D InGlove = new(Basis.FromScale(Vector3.One * 0.62f), new Vector3(0.17f, -0.1744f, -0.3461f));

    /// <summary>The barrel's tip in the hands' rig: where flashes, bolts and beams begin.</summary>
    public static readonly Vector3 TipAt = new(0.17f, -0.145f, -0.56f);

    /// <summary>The model for a tool item (null: the Sleeper tool, as a block or a core in the hands shows).</summary>
    public static ItemModel Build(ItemDef item) => Drawn(item?.Id ?? PlayerInventory.SleeperTool);

    /// <summary>A drawn tool in the glove: one mesh, one more for its lamps, which take a colour together, and one for each part that turns.</summary>
    static ItemModel Drawn(string id)
    {
        var root = new Node3D { Name = "Tool", Transform = InGlove };
        var (body, lamps) = ToolDrawings.Draw(id, near: true).Done();
        ShaderMaterial lens = GunFinish.Lens();
        root.AddChild(new MeshInstance3D { Name = "Parts", Mesh = body, MaterialOverride = GunFinish.Held });
        root.AddChild(new MeshInstance3D { Name = "Lamps", Mesh = lamps[0], MaterialOverride = lens });
        ToolDrawings.Turning[] turns = ToolDrawings.Turns(id);
        var turning = new List<(MeshInstance3D, ToolDrawings.Turning)>();
        for (int i = 0; i < turns.Length; i++)
        {
            var part = new MeshInstance3D { Name = $"Turning{i}", Mesh = lamps[1 + i], MaterialOverride = GunFinish.Held };
            root.AddChild(part);
            turning.Add((part, turns[i]));
        }
        var tip = new Node3D { Name = "BarrelTip", Position = InGlove.AffineInverse() * TipAt };
        root.AddChild(tip);
        return new ItemModel { Root = root, Tip = tip, Lenses = new[] { lens }, Drawing = id, Turning = turning };
    }

    /// <summary>
    /// The outside of the mining drill's head as it turns, from the very points drawn: for each lean of the surface to it (none, head on, to a quarter turn) the
    /// point that meets that surface first, as how far off the head's axis it is and how far back from the tip, m in the hand. The head is laid on the rock by it.
    /// The kind's own, not a model's: worked out once on a worker while the world is loading (<see cref="WarmUp"/>), as it takes longer than a frame.
    /// </summary>
    public static (float Off, float Back)[] Rim => Rimmed.Value.GetAwaiter().GetResult();

    /// <summary>Whether <see cref="Rim"/> is there without a wait.</summary>
    public static bool RimReady => Rimmed.Value.IsCompleted;

    /// <summary>Starts the mining drill's rim on a worker, while the world is loading.</summary>
    public static void WarmUp() => _ = Rimmed.Value;

    static readonly Lazy<Task<(float Off, float Back)[]>> Rimmed = new(() => Task.Run(() => RimOf(ToolDrawings.MiningDrill)));

    static (float Off, float Back)[] RimOf(string id)
    {
        const int leans = 32, rolls = 12;
        var drawn = ToolDrawings.Draw(id, near: true);
        ToolDrawings.Turning[] turns = ToolDrawings.Turns(id);
        Vector3[][] faces = turns.Select((_, i) => drawn.Points(1 + i)).ToArray(); // (the first stage is its lamps)
        var points = new List<(float Off, float Back)>();
        for (int k = 0; k < rolls; k++)
        {
            Transform3D head = Transform3D.Identity;
            for (int i = 0; i < turns.Length; i++)
            {
                Transform3D way = InGlove * turns[i].Turned(k * MathF.Tau / rolls, ref head);
                foreach (Vector3 v in faces[i])
                {
                    Vector3 p = way * v - TipAt;
                    points.Add((new Vector2(p.X, p.Y).Length(), p.Z));
                }
            }
        }
        return Enumerable.Range(0, leans + 1).Select(i =>
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.PI * 0.5f / leans);
            return points.MaxBy(p => p.Off * sin - p.Back * cos);
        }).ToArray();
    }

    /// <summary>A drawn tool as others carry it or as it hangs: one mesh, one draw, lighter, in its own frame (the grip's top the origin, the front along -Z), to be set where a gun would be.</summary>
    public static MeshInstance3D Hung(string id) => new() { Name = id, Mesh = ToolDrawings.Draw(id, near: false).Done().Body, MaterialOverride = GunFinish.Hung };
}
