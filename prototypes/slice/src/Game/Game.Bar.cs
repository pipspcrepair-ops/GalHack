using Slice.Vessels;

namespace Slice.Game;

/// <summary>
/// The structure's toolbar from a command chair (<see cref="StructureBar"/>): a number toggles a toggle slot, picks a gun
/// slot or runs a scan, and the trigger fires the picked guns. Standing up hands the bottom of the visor back to BAG.
/// </summary>
public partial class Game
{
    /// <summary>The numbers, seated: each presses its slot of the structure's bar.</summary>
    void StepBar(Vessel v, Controls c)
    {
        if (Menu.IsOpen) return;
        for (int i = 0; i < StructureBar.Slots; i++)
            if (c.WasPressed(Godot.Key.Key1 + i)) v.Bar.Press(this, i);
    }

    /// <summary>After the physics, seated: the pilot's trigger on the picked guns (the other guns finish their reloads).</summary>
    void FireBar(float dt)
    {
        if (Local.Body.Seated is not Vessel v || Local.Suit.Dead) return;
        bool trigger = !Menu.IsOpen && v.Roles.Pilot == Vessel.Player;
        v.Bar.Fire(Local, v.Zone.Arms, dt, trigger && Controls.Primary, trigger && Controls.PrimaryPressed);
    }
}
