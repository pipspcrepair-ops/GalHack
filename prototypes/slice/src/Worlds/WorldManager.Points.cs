using System.Collections.Generic;
using GalHack.Physics.Engine;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;

namespace Slice.Worlds;

/// <summary>
/// Interest points (ARCHITECTURE.md 2): what keeps a world in play, found again every tick in one fixed order, so no
/// registration is kept to leak. A connected sleeper's world is occupied: it runs. A cabin's chain runs out to the world it is
/// in (<see cref="Survivor.Zone"/>), and steps with it, to any depth. A crossing the local sleeper holds makes its destination
/// a point too: prepared (parked, only its drawing streaming) until a jump wakes it under the tunnel. Every other world in play
/// parks the same tick. NPC vessels are never points.
/// </summary>
public partial class WorldManager
{
    readonly HashSet<SurfaceZone> _running = new(), _prepared = new();
    bool _stopped;

    public override void _Ready() => ProcessPhysicsPriority = -50; // before every world's tick, and the game's input (-20)

    public override void _PhysicsProcess(double delta)
    {
        Settle();
        FreeGone();
    }

    /// <summary>
    /// The worlds' points found and each world in play set by them: running if one is on it or a woken destination, prepared if it
    /// is only a destination, else parked. Each tick, and at once when a crossing moves the local sleeper.
    /// </summary>
    public void Settle()
    {
        if (_stopped) return; // the game is quitting: every world stays parked
        _running.Clear();
        _prepared.Clear();
        if (Game.Phase == Slice.Game.Phase.Playing)
        {
            foreach (Sleeper s in Game.Sleepers)
                if (s.Connected) _running.Add(s.Body.Zone);
        }
        else if (_systems.Count > 0 && Home.First != null) (Game.Holding ? _prepared : _running).Add(Home.First); // the start's load: its preparation
        if (Game.Spaceflight != null) Game.Spaceflight.HeldCrossings(_running, _prepared); // (none till the start is made)
        foreach (SystemInPlay system in _systems)
        {
            if (system.Orbits.Count == 0 && system.First != null) Set(system.First);
            foreach (OrbitZone o in system.Orbits)
            {
                Set(o);
                foreach (Celestial c in o.Bodies)
                    if (c.Surface != null) Set(c.Surface);
            }
        }
    }

    void Set(SurfaceZone z)
    {
        if (!z.IsInsideTree()) return; // made, not in play yet
        bool runs = _running.Contains(z);
        z.Prepared = !runs && _prepared.Contains(z);
        if (runs) OwnWorld.Of(z).Run();
        else OwnWorld.Of(z).Park();
    }

    /// <summary>Whether a world has a point on it now: an occupant or a crossing's destination.</summary>
    public bool Held(SurfaceZone z) => _running.Contains(z) || _prepared.Contains(z);
}
