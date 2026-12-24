using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using Slice.Vessels;

namespace Slice.Game;

/// <summary>
/// The structure's toolbar from a command chair (<see cref="StructureBar"/>): a number toggles a toggle slot, picks a gun
/// slot or runs a scan, Y turns the bar to its next page, and the trigger fires the picked guns. Standing up hands the bottom of the visor back to BAG.
/// </summary>
public partial class Game
{
    /// <summary>The numbers, seated: each presses its slot on the page shown of the structure's bar; the toolbar key turns the page.</summary>
    void StepBar(Vessel v, Controls c)
    {
        if (Menu.IsOpen) return;
        for (int i = 0; i < StructureBar.Slots; i++)
            if (c.WasPressed(Godot.Key.Key1 + i)) v.Bar.Press(this, v.Bar.Page * StructureBar.Slots + i);
        if (c.WasPressed(Godot.Key.Y)) v.Bar.Turn();
    }

    /// <summary>After the physics, seated: the pilot's trigger on the picked guns (the other guns finish their reloads).</summary>
    void FireBar(float dt)
    {
        if (Local.Body.Seated is not Vessel v || Local.Suit.Dead) return;
        bool trigger = !Menu.IsOpen && v.Roles.Pilot == Vessel.Player;
        v.Bar.Fire(Local, v.Zone.Arms, dt, trigger && Controls.Primary, trigger && Controls.PrimaryPressed);
        // The gunner's turret groups, on the same trigger (one player may hold both roles): onto what the view's middle is on.
        if (v.Roles.Gunner != Vessel.Player) return;
        bool pull = !Menu.IsOpen;
        v.Turrets.Man(Local, GunnerMark(v), pull && Controls.Primary, pull && Controls.PrimaryPressed);
    }

    /// <summary>How far a gunner's mark is looked for along the view, m: past any turret's reach.</summary>
    const float GunnerReach = 2000f;

    /// <summary>What the middle of the view is on (the gunner's mark), first or third person, the hull and the gunner's own body left out; its reach's end if nothing.</summary>
    public Godot.Vector3 GunnerMark(Vessel v)
    {
        Godot.Transform3D eye = Camera.GlobalTransform;
        Godot.Vector3 from = eye.Origin, to = from - eye.Basis.Z.Normalized() * GunnerReach;
        return v.Zone.Arms.Sweep(from.ToNumerics(), to.ToNumerics(), v, Local.Id, 0f, out GalHack.Arms.ShotHit hit) ? hit.Point.ToGodot() : to;
    }
}
