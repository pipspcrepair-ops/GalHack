using System;
using Slice.Game;

namespace Slice.Player;

/// <summary>Where the survivor breathes: out in the world, the cryo bunker, a powered or unpowered sealed room, a place's shut room.</summary>
public enum RoomKind { None, Bunker, Sealed, Unpowered, Closed }

/// <summary>
/// One room's air (a vessel's or base's sealed room, a place's closed one), held by its structure or place, keyed by the room, and
/// advanced by its holder's tick on the game's one clock (<see cref="Game.Game.Clock"/>), whoever is in it or not; every breather in
/// the room breathes this one air. Kept by life support, it eases to the comfortable temperature and the oxygen kept (full, or thin
/// when the life support is short for the volume); with none kept it holds a
/// while, then drifts to the outside's; let open, it is the outside's at once. Time between ticks is caught up on the next one, as
/// though the power stood as it is now.
/// </summary>
public sealed class RoomAir
{
    public double Temperature, Oxygen;
    /// <summary>Toxic, whatever its oxygen: a place's closed room has the outside's air; a structure's is its life support's, never toxic.</summary>
    public bool Toxic;
    /// <summary>How long, room-clock seconds, its power has been off.</summary>
    public double Unpowered;
    double _clock;

    public RoomAir(double temperature, double oxygen, double clock) => (Temperature, Oxygen, _clock) = (temperature, oxygen, clock);

    static double Ease(double from, double to, double dt, double tau) => tau <= 0 ? to : to + (from - to) * Math.Exp(-dt / tau);

    /// <summary>Catches up to the clock: with oxygen <paramref name="kept"/>, toward comfortable and that; with none kept, held, then toward the outside.</summary>
    public void Advance(double clock, double? kept, double outsideC, double outsideO2, PlanetSurface.World.ClimateRules rules)
    {
        double dt = Math.Max(0, clock - _clock);
        _clock = clock;
        if (kept is double oxygen)
        {
            Unpowered = 0;
            Temperature = Ease(Temperature, rules.SealedRoomC, dt, rules.RoomEaseSeconds);
            Oxygen = Ease(Oxygen, oxygen, dt, rules.RoomEaseSeconds);
            return;
        }
        double before = Unpowered;
        Unpowered += dt;
        double drift = Math.Min(dt, Math.Max(0, Unpowered - rules.RoomHoldSeconds)); // only the time past the hold
        if (before + dt <= rules.RoomHoldSeconds || drift <= 0) return;
        Temperature = Ease(Temperature, outsideC, drift, rules.RoomDriftSeconds);
        Oxygen = Ease(Oxygen, outsideO2, drift, rules.RoomDriftSeconds);
    }

    /// <summary>A place's closed room: toward a temperature, its air (oxygen, toxicity) the outside's.</summary>
    public void Toward(double clock, double target, double tau, double outsideO2, bool toxic)
    {
        double dt = Math.Max(0, clock - _clock);
        _clock = clock;
        Temperature = Ease(Temperature, target, dt, tau);
        (Oxygen, Toxic) = (outsideO2, toxic);
    }

    /// <summary>Opened to the world: the outside's air at once, the power's count left as it was.</summary>
    public void Let(double outsideC, double outsideO2, double clock)
    {
        (Temperature, Oxygen, _clock) = (outsideC, outsideO2, clock);
    }
}
