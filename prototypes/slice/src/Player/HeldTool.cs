using System.Collections.Generic;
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

    /// <summary>A drawn tool as others carry it or as it hangs: one mesh, one draw, lighter, in its own frame (the grip's top the origin, the front along -Z), to be set where a gun would be.</summary>
    public static MeshInstance3D Hung(string id) => new() { Name = id, Mesh = ToolDrawings.Draw(id, near: false).Done().Body, MaterialOverride = GunFinish.Hung };
}
