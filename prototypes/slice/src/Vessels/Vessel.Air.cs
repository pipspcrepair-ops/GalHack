using System.Collections.Generic;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Player;
using Slice.Game;
using SurvivalVitals.Model;

namespace Slice.Vessels;

/// <summary>
/// A structure's rooms' air (ARCHITECTURE.md 6, "Shelter and air": each sealed room owns its air, held by its structure; root-fix
/// T2.3): one <see cref="RoomAir"/> a sealed room, keyed by the room, advanced by the structure's own tick on the game's one clock,
/// whoever is aboard or not. Everyone in a room breathes its one air.
/// </summary>
public sealed partial class Vessel
{
    readonly Dictionary<Int3, RoomAir> _air = new();
    /// <summary>The game clock at its rooms' last tick.</summary>
    double _airAt;
    RoomReport _keyed;
    readonly Dictionary<Room, Int3> _keys = new();

    /// <summary>The air each of its rooms holds, by room (tests, and its record).</summary>
    public IReadOnlyDictionary<Int3, RoomAir> Air => _air;

    /// <summary>A room's name among its structure's: its least cell (the same while the room stands as it is).</summary>
    Int3 KeyOf(Room room)
    {
        if (_keyed != Rooms)
        {
            _keyed = Rooms;
            _keys.Clear();
        }
        if (_keys.TryGetValue(room, out Int3 k)) return k;
        k = room.Cells[0];
        foreach (Int3 c in room.Cells)
            if (c.Y < k.Y || c.Y == k.Y && (c.Z < k.Z || c.Z == k.Z && c.X < k.X)) k = c;
        return _keys[room] = k;
    }

    /// <summary>The room (sealed or leaking) of its structure a point of its world is in, or null.</summary>
    public Room RoomAt(System.Numerics.Vector3 at) => Rooms.At(StructureBridge.CellAt(Structure, Body.InParentToLocal(at)));

    Exposure Outside(out double raw)
    {
        System.Numerics.Vector3 at = Body.WorldPosition;
        return Zone.Outside(new Pos(at.X, at.Y, at.Z), _airAt, out raw);
    }

    /// <summary>
    /// The oxygen, %, its life support keeps every sealed room at, or null when it keeps none: full air at <see cref="AirLevel"/> 1,
    /// else air as thin as the level is short, which leaves a breather short of breath by just that much (1 − level), so a sealed
    /// suit spends its carried air at the airless rate times 1 − level (Breather.OxygenDrainPerSecond) and tops up only at full.
    /// </summary>
    double? KeptOxygen
    {
        get
        {
            double level = AirLevel;
            if (level <= 0) return null;
            return level >= 1 ? Zone.Data.Rules.Climate.SealedRoomOxygen : GameData.Shared.Breathing.Oxygen.PercentShortBy(1 - level);
        }
    }

    /// <summary>
    /// The air of one of its rooms, or null for one that isn't sealed. Made the first time it is asked for, as its rooms' tick would
    /// have it: what its life support keeps (<see cref="KeptOxygen"/>), else the outside's.
    /// </summary>
    public RoomAir AirOf(Room room)
    {
        if (room is not { Sealed: true }) return null;
        Int3 key = KeyOf(room);
        if (_air.TryGetValue(key, out RoomAir air)) return air;
        Exposure outside = Outside(out double raw);
        var c = Zone.Data.Rules.Climate;
        return _air[key] = KeptOxygen is double kept ? new RoomAir(c.SealedRoomC, kept, _airAt) : new RoomAir(raw, outside.OxygenPercent, _airAt);
    }

    /// <summary>
    /// How much air there is at a cell of it, 0 none to 1 full: a sealed room's own (<see cref="AirOf"/>), against what life support
    /// keeps one at, and never less than the world's there; else the world's at that point of its metres (a wreck with no core holds none).
    /// </summary>
    public float AirShareAt(Int3 cell, Godot.Vector3 at)
    {
        float outside = Zone.AirShareAt(ToWorld(new System.Numerics.Vector3(at.X, at.Y, at.Z)));
        if (outside >= 1f || Structure.Core == null || AirOf(Rooms.At(cell)) is not { } air) return outside;
        return System.Math.Clamp((float)(air.Oxygen / Zone.Data.Rules.Climate.SealedRoomOxygen), outside, 1f);
    }

    /// <summary>
    /// One tick of its rooms' air at <paramref name="clock"/> (the game's): every sealed room eases to what its life support keeps
    /// (<see cref="KeptOxygen"/>) while it runs, else holds a while, then drifts to the outside's; a room no longer sealed (a door open with no field, a hole)
    /// takes the outside's at once; a room that no longer stands takes its air with it. A structure with no core (a wreck) holding
    /// no air has none to tick: its rooms are the outside's.
    /// </summary>
    public void TickAir(double clock)
    {
        _airAt = clock;
        if (Structure.Core == null && _air.Count == 0) return;
        Exposure outside = Outside(out double raw);
        double? kept = KeptOxygen;
        var climate = Zone.Data.Rules.Climate;
        _standing.Clear();
        foreach (Room room in Rooms.Rooms)
        {
            Int3 key = KeyOf(room);
            _standing.Add(key);
            if (room.Sealed) AirOf(room).Advance(clock, kept, raw, outside.OxygenPercent, climate);
            else if (_air.TryGetValue(key, out RoomAir open)) open.Let(raw, outside.OxygenPercent, clock);
        }
        _gone.Clear();
        foreach (Int3 k in _air.Keys)
            if (!_standing.Contains(k)) _gone.Add(k);
        foreach (Int3 k in _gone) _air.Remove(k);
    }

    readonly HashSet<Int3> _standing = new();
    readonly List<Int3> _gone = new();

    // ---- Its record (the ledger's, for a structure in a zone that is freed) ----------------------------

    /// <summary>One room's air as its structure's record keeps it.</summary>
    public sealed record AirRecord(int[] Room, double Temperature, double Oxygen, double Unpowered);

    /// <summary>Its rooms' air, for its record.</summary>
    public AirRecord[] AirRecords()
    {
        var list = new List<AirRecord>(_air.Count);
        foreach (var (k, a) in _air) list.Add(new AirRecord(new[] { k.X, k.Y, k.Z }, a.Temperature, a.Oxygen, a.Unpowered));
        return list.ToArray();
    }

    /// <summary>Its rooms' air as its record kept it, taken up again at the game clock (time away is caught up in T3.2).</summary>
    public void Restore(AirRecord[] records, double clock)
    {
        _airAt = clock;
        if (records == null) return;
        foreach (AirRecord r in records)
            _air[new Int3(r.Room[0], r.Room[1], r.Room[2])] = new RoomAir(r.Temperature, r.Oxygen, clock) { Unpowered = r.Unpowered };
    }
}
