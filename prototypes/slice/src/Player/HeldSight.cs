using System;
using GalHack.Arms;
using GalHack.Items;
using Godot;
using Slice.Items;

namespace Slice.Player;

/// <summary>
/// What a sleeper is seen to hold, by everyone (ARCHITECTURE.md rule 4): the host's record of it, set each tick from their own pack,
/// trigger and stance (<see cref="Slice.Game.Game"/>), never from anybody's screen. Their figure draws it (<see cref="CharacterModel"/>).
/// </summary>
/// <param name="Item">The item in hand, "" for the plain tool a block or a device is set with, null for empty hands.</param>
/// <param name="Up">Raised at what they aim at, not held low.</param>
/// <param name="Works">Its trigger is held on something that turns or shines while it works.</param>
/// <param name="Empty">A gun with nothing loaded: a bow has no arrow on it.</param>
/// <param name="At">What it is aimed at, in the world, while it is up.</param>
/// <param name="Lamp">The colour its lamps show.</param>
public readonly record struct HeldSight(string Item, bool Up = false, bool Works = false, bool Empty = false, Vector3 At = default, Color Lamp = default)
{
    /// <summary>How long it stays up once the trigger is let go, s.</summary>
    public const float StaysUp = 1.5f;
}

/// <summary>A held item's model on a figure: a gun as townsfolk have theirs, a tool or the scanner by its own model, set where a gun would be.</summary>
public sealed class HeldModel
{
    /// <summary>Set in the figure's hand (<see cref="At"/>), its barrel's tip, and the gun it is, if it is one (its kick).</summary>
    public Node3D Holder { get; private init; }
    public Node3D Tip { get; private init; }
    public Slice.Arms.GunModel.Built Gun { get; private init; }
    /// <summary>How the rig is told it is carried (<see cref="Wildlife.HumanRig.Carry"/>).</summary>
    public string Prop { get; private init; }
    WeaponDef _def;
    ItemModel _tool;
    Color _lamp;
    float _turned, _rate;

    /// <summary>The model for what is in hand, hung on a figure's body.</summary>
    public static HeldModel Hang(Node3D on, string item, WeaponDef weapon)
    {
        if (weapon != null)
        {
            var gun = Slice.Arms.GunModel.Hang(on, weapon.Base ?? weapon, Transform3D.Identity);
            return new HeldModel { Holder = gun.Root.GetParent<Node3D>(), Tip = gun.Muzzle, Gun = gun, Prop = Wildlife.Weapons.PropOf(weapon.Item), _def = weapon };
        }
        ItemModel tool = (item == "" ? null : ItemModels.Build(new ItemDef { Id = item })) ?? HeldTool.Build(null);
        var holder = new Node3D { Name = "Weapon" };
        tool.Root.Transform = HeldTool.InGlove.AffineInverse() * tool.Root.Transform; // (out of the glove, at its own size)
        holder.AddChild(tool.Root);
        on.AddChild(holder);
        return new HeldModel { Holder = holder, Tip = tool.Tip, Prop = Wildlife.Weapons.HoldOf(item) != Wildlife.HoldKind.None ? item : Wildlife.Weapons.Tool, _tool = tool };
    }

    /// <summary>Where it goes on a figure whose rig carries it there (<see cref="Wildlife.HumanRig.CarriedAt"/>).</summary>
    public void At(in Transform3D carried, Wildlife.Figure f) => Holder.Transform = carried * Slice.Arms.Clip.InProp(_def, Prop, f);

    /// <summary>How far it goes past its grip, along it, on a figure this size, m.</summary>
    public float Long(Wildlife.Figure f) { Measure(f); return _long; }

    /// <summary>And how far back past it, m.</summary>
    public float Behind(Wildlife.Figure f) { Measure(f); return _behind; }

    void Measure(Wildlife.Figure f)
    {
        if (_long > 0f) return;
        Transform3D set = Slice.Arms.Clip.InProp(_def, Prop, f);
        void Reach(Node3D n, Transform3D at)
        {
            if (n is MeshInstance3D { Mesh: Mesh mesh })
            {
                Aabb box = mesh.GetAabb();
                for (int i = 0; i < 8; i++)
                {
                    float y = (at * box.GetEndpoint(i)).Y;
                    (_long, _behind) = (MathF.Max(_long, y), MathF.Max(_behind, -y));
                }
            }
            foreach (Node c in n.GetChildren()) if (c is Node3D { Visible: true } on) Reach(on, at * on.Transform);
        }
        Reach(Holder, set);
        _long = MathF.Max(_long, 0.05f);
    }

    float _long, _behind;

    /// <summary>The barrel's tip in the world, while it is drawn.</summary>
    public Vector3? Muzzle => GodotObject.IsInstanceValid(Tip) && Tip.IsVisibleInTree() ? Tip.GlobalPosition : null;

    /// <summary>A tool's lamps in their colour, and its head turning while it works.</summary>
    public void Work(in HeldSight seen, float dt)
    {
        if (_tool == null) return;
        if (seen.Lamp != _lamp)
        {
            _lamp = seen.Lamp;
            foreach (ShaderMaterial lens in _tool.Lenses) lens.SetShaderParameter("tint", _lamp);
        }
        if (_tool.Turning.Count == 0) return;
        _rate = Mathf.MoveToward(_rate, seen.Works ? Hands.HeadTurns(seen.Item) : 0f, dt * Hands.HeadTurns(seen.Item) / Hands.TurnSeconds);
        if (_rate > 0f) _tool.Spin(_turned = (_turned + _rate * dt) % (MathF.Tau * 10f));
    }
}
