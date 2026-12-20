using GalHack.Physics.Engine;
using PlanetSurface.Fx;

namespace Slice.Vessels;

/// <summary>
/// A craft docked to something (F70; owner, 14 Dec: "Do we have an indicator in the hud and a sound effect when a ship or hovercraft is
/// docked to something?", "Yes, add it"): its gear on another structure, or its hull resting on one (<c>Body.ParkedOn</c>). Its clamps
/// are heard taking hold and letting go, and the visor's docked icon is lit to whoever sits at its controls.
/// </summary>
public sealed partial class Vessel
{
    /// <summary>How long it holds on, or is off, before that counts, ticks: a touch and go, or a bounce as it settles, is neither.</summary>
    const int DockTicks = 15;

    int _dockFor, _dockAge;

    /// <summary>Docked to another structure.</summary>
    public bool Docked { get; private set; }

    /// <summary>One tick of it, by its holder's tick. One that is put down docked (loaded, spawned) is so without a sound.</summary>
    public void TickDock()
    {
        bool on = Body.ParkedOn != null;
        if (_dockAge < DockTicks * 2)
        {
            _dockAge++;
            Docked = on;
            return;
        }
        if (on == Docked) { _dockFor = 0; return; }
        if (++_dockFor < DockTicks) return;
        (Docked, _dockFor) = (on, 0);
        Zone.Sfx.Play(on ? Sfx.Sound.Dock : Sfx.Sound.Undock, Body.WorldPosition.ToGodot(), 1f, on ? -2f : -6f);
    }
}
