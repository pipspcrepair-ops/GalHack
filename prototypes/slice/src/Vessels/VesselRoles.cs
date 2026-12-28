using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// Who sits where aboard a vessel, and who holds the pilot role (design: every seat is a control
/// seat; one player flies at a time, and roles can be handed to anyone in a seat). Plain data, so
/// co-op and the full roles console can plug in: alone, you hold the role when you sit. A vessel's
/// heading is set by the seat of whoever holds the role: handing it to someone in a seat facing
/// another way turns what counts as forward, and nothing else: the ship itself doesn't move.
/// </summary>
public sealed class VesselRoles
{
    readonly Dictionary<string, Int3> _seated = new();

    /// <summary>Who holds the pilot role, or null.</summary>
    public string Pilot { get; private set; }

    /// <summary>
    /// Who holds the gunner role, or null (DESIGN.md 12: the structure's turrets, by turret group, aimed from any seat). One player
    /// may hold it and the pilot role both; alone, you hold both when you sit.
    /// </summary>
    public string Gunner { get; private set; }

    /// <summary>Everyone in a seat, and which.</summary>
    public IReadOnlyDictionary<string, Int3> Seated => _seated;

    /// <summary>The seat the pilot role sits in now, or null.</summary>
    public Int3? PilotSeat => Pilot != null && _seated.TryGetValue(Pilot, out Int3 c) ? c : null;

    /// <summary>The pilot's seat changed (or the role did).</summary>
    public event Action PilotChanged;

    /// <summary>Someone took a seat: if nobody holds the pilot role, they do.</summary>
    public void Sat(string player, Int3 seat)
    {
        _seated[player] = seat;
        if (Pilot == null) Pilot = player;
        Gunner ??= player;
        PilotChanged?.Invoke();
    }

    /// <summary>Someone got up: the role passes to anyone still seated, or stands empty.</summary>
    public void Stood(string player)
    {
        _seated.Remove(player);
        if (Pilot == player) Pilot = _seated.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
        if (Gunner == player) Gunner = _seated.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
        PilotChanged?.Invoke();
    }

    /// <summary>Hands the pilot role to someone in a seat. False if they aren't in one.</summary>
    public bool Assign(string player)
    {
        if (!_seated.ContainsKey(player)) return false;
        Pilot = player;
        PilotChanged?.Invoke();
        return true;
    }

    /// <summary>The way a chair faces in its structure: right, up and back along the columns (hull axes), for the seat's control frame.</summary>
    public static Basis BasisOf(Structure s, Int3 chair)
    {
        Block b = s.Get(chair);
        Int3 r = Orientations.ToWorld(b.Rot, Dir.PosX).Vec(), u = Orientations.ToWorld(b.Rot, Dir.PosY).Vec(), k = Orientations.ToWorld(b.Rot, Dir.PosZ).Vec();
        return new Basis(new Vector3(r.X, r.Y, r.Z), new Vector3(u.X, u.Y, u.Z), new Vector3(k.X, k.Y, k.Z));
    }
}

/// <summary>Chairs aboard: every seat is a control seat.</summary>
public sealed partial class Vessel
{
    /// <summary>The one player of the slice, by name in the roles (co-op brings the rest).</summary>
    public const string Player = "sleeper";

    /// <summary>Who sits where, and who flies.</summary>
    public readonly VesselRoles Roles = new();

    /// <summary>
    /// One of theirs with an NPC flying it: its generators run without using its fuel (owner, 1 Dec: "one less thing to track"). Ours once we claim its
    /// core, taken over by a player, or its pilot gone, it burns fuel as any craft does.
    /// </summary>
    public bool FlownByNpc => !Structure.Claim.Ours && Roles.Pilot is string pilot && pilot != Player;

    /// <summary>Every chair aboard (the one place that asks what a chair is: command chairs are coming to the catalogue).</summary>
    public IEnumerable<Int3> Chairs => Structure.Devices().Where(b => IsChair(Structure.TypeOf(b.block))).Select(b => b.pos);

    public static bool IsChair(BlockType type) => type.IsCommandChair;

    /// <summary>The chair nearest a world point, and how far it is to its seat (a structure with none: infinitely far).</summary>
    public float NearestChair(Vector3 world, out Int3 chair)
    {
        float best = float.PositiveInfinity;
        chair = default;
        foreach (Int3 c in Chairs)
        {
            // To its seat: a chair spans several cells, and its anchor is at one end of them.
            float d = ToWorld(Vessel.SitPoint(Structure, c, Structure.Get(c))).DistanceTo(world);
            if (d < best)
            {
                best = d;
                chair = c;
            }
        }
        return best;
    }

    /// <summary>The chair you take: where <see cref="Seat"/> stands from now on.</summary>
    public void TakeChair(Int3 chair)
    {
        _chair = chair;
        if (Structure.TryGetBlock(chair, out Int3 anchor, out Block b)) SitAt(anchor, b);
    }

    Int3? _chair;

    /// <summary>The chair in use (the one last taken, or the first aboard).</summary>
    public Int3? Chair => _chair;

    /// <summary>The way the chair in use faces in the hull, for the view from it.</summary>
    public Basis ChairBasis => _chair is Int3 c && Structure.Has(c) ? VesselRoles.BasisOf(Structure, c) : Basis.Identity;

    /// <summary>The pilot's frame in the hull: its forward is the way the ship flies (the pilot seat's facing, or the last pilot's; the hull's own before any).</summary>
    public Basis PilotBasis => Flight?.State.Seat ?? Basis.Identity;

    /// <summary>
    /// The control frame follows the pilot's seat at once: the ship doesn't turn, only what counts as forward. With nobody in it, it stays
    /// as the last pilot had it, so a cruise carries on the way they set it.
    /// </summary>
    void FollowPilot()
    {
        if (Flight != null && Roles.PilotSeat is Int3 c && Structure.Has(c)) Flight.State.Seat = VesselRoles.BasisOf(Structure, c);
    }

    /// <summary>
    /// A living sleeper is in its cabin space (<see cref="GalHack.Physics.Body.Frame"/>): seated, on foot, in a pod of it or out on its
    /// hull, or aboard a craft parked on it. A dead one never counts.
    /// </summary>
    public bool SleeperAboard
    {
        get
        {
            foreach (Slice.Player.Sleeper s in Zone.Sleepers)
                if (!s.Suit.Dead)
                    for (GalHack.Physics.Body b = s.Body.Body; b != null; b = b.Frame ?? b.ParkedOn)
                        if (b == Body) return true;
            return false;
        }
    }

    /// <summary>
    /// One of ours with nobody flying it (owner, 22 Dec): while a living sleeper is aboard it does what its flight mode does with the
    /// controls let go (assist off, it drifts on; on, it slows to a stop and holds; cruise keeps its speed); with none it slows to a stop
    /// and holds whatever its mode, for as long as it has power. A base still falling is brought to rest. Others' craft fly by their own pilots.
    /// Its power gone in space, one of ours drifts on in any mode, flown or not, while a living sleeper is aboard and it has a chair left; its
    /// last chair lost, or with none aboard, it slows gradually to a stop (owner, 4 Dec: else "a ship drifting off into deep space, forever").
    /// </summary>
    void LeftAlone()
    {
        if (Flight != null) Flight.Drifts = !IsPlayers || Seat != null && SleeperAboard;
        if (Flight == null || Roles.Pilot != null || !IsPlayers) return;
        Flight.Input = !Unanchored && SleeperAboard ? ShipHandling.Handling.PilotInput.LetGo : ShipHandling.Handling.PilotInput.Station;
    }
}
