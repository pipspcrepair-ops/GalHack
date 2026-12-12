using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using Planets.Gen;
using PlanetSurface.World;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using N = System.Numerics;

namespace Slice.Player;

/// <summary>
/// The survival suit: survival-vitals' model (food, oxygen, body temperature, radiation,
/// stamina, health) worn on the generated planet. The planet, its
/// sky and its weather supply what the suit feels (<see cref="Exposure"/>); the survivor's
/// movement supplies how hard it is working. Every hit the physics module deals arrives here in
/// full; a fall can only hurt once the visor has flashed IMPACT.
/// </summary>
public sealed class Suit
{
    public readonly SurvivalSim Sim;
    readonly SurfaceZone _zone;

    /// <summary>The world it acts on (tests' world probe reads it).</summary>
    public SurfaceZone Zone => _zone;
    readonly PlanetSurface.World.ClimateRules _climate;

    public Vitals Vitals => Sim.Player.Vitals;
    public TickReport Last => Sim.Last;
    public double HealthShare => Vitals.Health / Sim.Data.Vitals.Health.Max;
    public double FoodShare => Vitals.Food / Sim.Data.Vitals.Food.Max;
    public double OxygenShare => Sim.OxygenCapacity > 0 ? Vitals.Oxygen / Sim.OxygenCapacity : 0;
    public bool Dead => Sim.Player.Dead;

    /// <summary>
    /// In a sealed room aboard a structure (or the bunker): its own air, the room's (<see cref="RoomAir"/>).
    /// A command chair gives no air of its own: in the open, or in a leaking hull, the suit is all you have.
    /// </summary>
    public bool InSealedRoom;

    /// <summary>Somewhere that counts as a sealed room without being a structure's: the cryo bunker, heated and with air of its own.</summary>
    public Func<bool> Sheltered;

    /// <summary>The air of the closed room of a place a spot (feet) is in, held by the place, or null: open doors and holes let the outside in.</summary>
    public Func<Vector3, RoomAir> PlaceAir;

    /// <summary>Where the survivor is breathing.</summary>
    public RoomKind Room { get; private set; }

    /// <summary>In vacuum: no air at all round the suit (space, above the air's ceiling), outside any room holding its air and not under water.</summary>
    public bool InVacuum { get; private set; }

    /// <summary>The air of the room the survivor is in (a vessel's or base's sealed room, a place's shut one), held by its structure or place, or null.</summary>
    public RoomAir Air { get; private set; }

    /// <summary>What is outside instead of the planet (space, in orbit), or null on the surface.</summary>
    public Func<Pos, double, Exposure> Beyond;

    /// <summary>Out of a storm's reach (the game's cover check, physics step only).</summary>
    public Func<bool> UnderCover;

    /// <summary>Lines for the visor (helmet sealing, bottles, hard landings, deaths).</summary>
    public event Action<string> Said;

    /// <summary>When each alert last came on, in survival time (tests check harm never comes first).</summary>
    public readonly Dictionary<Alert, double> WarnedAt = new();
    Alert _warning;

    /// <summary>Health lost, by cause, since the start (tests).</summary>
    public readonly Dictionary<DamageKind, double> Lost = new();

    float _miningLeft;

    public Suit(SurfaceZone zone, SurvivalData data, int seed)
    {
        _zone = zone;
        _climate = zone.Data.Rules.Climate;
        Sim = new SurvivalSim(data, seed) { Environment = Exposure };
    }

    // ---- What the suit feels -----------------------------------------------------------------

    /// <summary>
    /// What the suit feels at a place and time: the air of the room the survivor is in, held by its structure or place (a structure's
    /// sealed room its own; a place's closed room its air, the outside's radiation, a climate node in it still holding its band), the
    /// bunker as it always was, else the world's own air (<see cref="SurfaceZone.Outside"/>), or space's.
    /// </summary>
    public Exposure Exposure(Pos p, double time)
    {
        if (InSealedRoom && Room == RoomKind.Bunker) return new Exposure(_climate.SealedRoomC, _climate.SealedRoomOxygen, 0, VolumeKind.Room, "Sealed room", double.PositiveInfinity);
        if (!InSealedRoom || Air == null) return Outside(p, time, out _);
        double raw = 0;
        Exposure outside = Room == RoomKind.Closed ? Outside(p, time, out raw) : default;
        double t = Air.Temperature;
        if (Room == RoomKind.Closed && outside.Temperature != raw) t = Math.Clamp(t, _zone.Data.Rules.ClimateNode.LowC, _zone.Data.Rules.ClimateNode.HighC);
        // Its air while it lasts: a dead room on a world with none to breathe runs down to the world's.
        VitalsRules r = Sim.Data.Vitals;
        VolumeKind? held = r.Oxygen.FreelyBreathable(Air.Oxygen, Air.Toxic, r.Temperature.HardToBreathe(t)) ? VolumeKind.Room : null;
        if (Room == RoomKind.Closed) return outside with { Temperature = t, OxygenPercent = Air.Oxygen, Toxic = Air.Toxic, Volume = held, Place = "Indoors" };
        return new Exposure(t, Air.Oxygen, 0, held, Room == RoomKind.Sealed ? "Sealed room" : "Unpowered room", double.PositiveInfinity);
    }

    /// <summary>The world's own air at a spot, whatever room the survivor is in (a running climate node near it holding its band).</summary>
    public Exposure World(Pos p, double time) => Outside(p, time, out _);

    /// <summary>The world's own air at a spot (space's, out in it), with how near lava is; raw is the temperature before a climate node.</summary>
    Exposure Outside(Pos p, double time, out double raw)
    {
        if (Beyond == null) return _zone.Outside(p, time, out raw) with { LavaMetres = LavaMetres(p) };
        Exposure beyond = Beyond(p, time);
        raw = beyond.Temperature;
        return beyond;
    }

    static readonly float[] LavaRings = { 1f, 2f, 3f, 5f, 8f, 12f };
    bool _riding;

    /// <summary>
    /// How far the nearest lava is, metres: 0 standing in it, the ring it first shows on, or nowhere
    /// near. Someone in a seat or on a bike is carried over it, and only what lies around their
    /// own height counts: not the lava at the foot of a cliff you stand on.
    /// </summary>
    double LavaMetres(Pos p)
    {
        PlanetWater liquid = _zone.Water;
        if (liquid == null || !liquid.IsLava || _riding) return double.PositiveInfinity;
        float x = (float)p.X, y = (float)p.Y, z = (float)p.Z;
        if (liquid.LiquidAt(x, z, out float surface) && y <= surface + 0.6f) return 0;
        foreach (float r in LavaRings)
            for (int i = 0; i < 12; i++)
            {
                float a = i * MathF.Tau / 12f;
                if (liquid.LiquidAt(x + MathF.Cos(a) * r, z + MathF.Sin(a) * r, out surface) && surface > y - 6f) return r;
            }
        return double.PositiveInfinity;
    }

    Structure _roomsOf;
    int _roomsVersion = -1;
    readonly Dictionary<Int3, Room> _roomAt = new();
    bool _sealedAboard;

    /// <summary>Whether a structure has active air: its life support running (powered, switched on), with a sealed room aboard (known for the one the survivor sits in or stands aboard).</summary>
    public bool HoldsAir(Vessel v) => v != null && v.Structure == _roomsOf && _sealedAboard && v.LifeSupport;

    /// <summary>The room (sealed or leaking) the survivor's chest is in, of the structure they sit in or stand aboard, this tick.</summary>
    Room _roomHere;

    /// <summary>Is the survivor in a sealed room of the structure they sit in or stand aboard? (Building's room check, cached per structure version.)</summary>
    bool InRoom(Survivor survivor)
    {
        _roomHere = null;
        Vessel v = survivor.Seated ?? survivor.Aboard;
        if (v == null) return false;
        Structure s = v.Structure;
        if (s != _roomsOf || s.Version != _roomsVersion)
        {
            _roomsOf = s;
            _roomsVersion = s.Version;
            _roomAt.Clear();
            _sealedAboard = false;
            foreach (Room room in v.Rooms.Rooms)
            {
                _sealedAboard |= room.Sealed;
                foreach (Int3 cell in room.Cells) _roomAt[cell] = room;
            }
        }
        if (_roomAt.Count == 0) return false;
        N.Vector3 chest = v.Body.ToLocal(survivor.Body.WorldPosition + survivor.Body.Up * 1f);
        if (survivor.Seated != null && v.Seat is N.Vector3 seat) chest = seat;
        _roomHere = _roomAt.GetValueOrDefault(StructureBridge.CellAt(s, chest));
        return _roomHere is { Sealed: true };
    }

    // ---- A room's air ---------------------------------------------------------------------------

    /// <summary>
    /// The room the survivor breathes in this tick, and its air, held by its structure or place, never the suit: the bunker as it
    /// always was; a sealed room of the structure they sit in or stand aboard (its life support running or not); a place's closed
    /// room; else none, the world's air.
    /// </summary>
    void FindRoom(Survivor survivor)
    {
        if (Beyond == null && (Sheltered?.Invoke() ?? false))
        {
            (InSealedRoom, Room, Air) = (true, RoomKind.Bunker, null);
            return;
        }
        if ((survivor.Seated ?? survivor.Aboard) is Vessel v)
        {
            InSealedRoom = InRoom(survivor);
            Air = v.AirOf(_roomHere);
            Room = Air == null ? RoomKind.None : v.AirLevel > 0 ? RoomKind.Sealed : RoomKind.Unpowered;
            return;
        }
        Air = Beyond == null ? PlaceAir?.Invoke(survivor.WorldFeet) : null;
        (InSealedRoom, Room) = (Air != null, Air != null ? RoomKind.Closed : RoomKind.None);
    }

    // ---- Each tick ------------------------------------------------------------------------------

    /// <summary>Advances the suit by a tick of the survivor's work: walking, running, digging, falling.</summary>
    public TickReport Tick(float dt, Survivor survivor)
    {
        N.Vector3 at = survivor.Body.WorldPosition;
        Sim.Player.Position = new Pos(at.X, at.Y, at.Z);
        FindRoom(survivor);
        _riding = survivor.Seated != null || survivor.OnBike != null;
        _miningLeft -= dt;
        Activity activity = new(PaceOf(survivor), Mining: _miningLeft > 0f, FallSpeed: survivor.ImpactSpeed);
        double before = Vitals.Health;
        TickReport report = Sim.Tick(dt, activity);
        InVacuum = report.Exposure.OxygenPercent <= 0 && report.Exposure.Volume == null && _zone.Water?.Under(survivor.WorldEye(), out _) != true;
        if (Vitals.Health < before) Count(DamageKindFor(report.Harm), before - Vitals.Health);
        Outdoors(dt, survivor, report);
        foreach (Alert a in Enum.GetValues<Alert>())
            if (a != Alert.None && (report.Warnings & a) != 0 && (_warning & a) == 0) WarnedAt[a] = Sim.Time;
        _warning = report.Warnings;
        // The model's own lines (helmet sealed, oxygen low, a hard landing) stay off the visor: the vitals show them.
        return report;
    }

    /// <summary>
    /// What the suit can't keep out, on top of survival's slow vitals, all warned on the visor as it
    /// comes on. A blizzard or a fire storm, for anyone left out in it.
    /// </summary>
    void Outdoors(float dt, Survivor survivor, TickReport report)
    {
        if (Dead || !_zone.HasAir) return; // no air: no weather to be out in
        Weather.Model.WeatherSim weather = _zone.Weather.Sim;
        IceWater(dt, survivor, report);
        float exposure = weather.Here.Exposure; // the region's: a blizzard that falls as rain down here does not freeze you
        if (exposure < _climate.StormWarnFrom || InSealedRoom) return;
        if (_zone.Water?.Under(survivor.WorldEye(), out _) == true || (UnderCover?.Invoke() ?? false)) return;
        bool heat = weather.Data.State(weather.Dominant).ExposureLabel == "heat";
        Alert alert = heat ? Alert.Heat : Alert.Cold;
        report.Warnings |= alert;
        if (exposure < _climate.StormHarmFrom) return;
        report.Harm |= alert;
        report.Damage += Hit(_climate.StormHealthPerSecond * exposure * dt, heat ? DamageKind.Heat : DamageKind.Cold);
    }

    /// <summary>Ice water: the cold goes straight through the suit. The visor warns on going in, the health follows.</summary>
    void IceWater(float dt, Survivor survivor, TickReport report)
    {
        if (_riding || survivor.Body.Water.Fraction < 0.35f || report.Exposure.Temperature > _climate.IceWaterC)
        {
            _inIce = 0f;
            return;
        }
        _inIce += dt;
        report.Warnings |= Alert.Cold;
        if (_inIce < _climate.IceWaterWarnSeconds) return;
        report.Harm |= Alert.Cold;
        report.Damage += Hit(_climate.IceWaterHealthPerSecond * dt, DamageKind.Cold);
    }

    float _inIce;

    /// <summary>Working the tool: food drains faster for a moment (survival's mining rule).</summary>
    public void Worked() => _miningLeft = 0.6f;

    static Pace PaceOf(Survivor s)
    {
        if (s.Seated != null) return Pace.Idle;
        N.Vector3 v = s.Body.Velocity - s.Body.Up * N.Vector3.Dot(s.Body.Velocity, s.Body.Up);
        float speed = v.Length();
        if (speed < 0.5f) return Pace.Idle;
        if (s.Legs.Sprint && speed > s.Legs.WalkSpeed + 0.5f) return Pace.Sprint;
        return Pace.Walk;
    }

    static DamageKind DamageKindFor(Alert harm) =>
        (harm & Alert.Breath) != 0 ? DamageKind.Suffocation
        : (harm & Alert.Cold) != 0 ? DamageKind.Cold
        : (harm & Alert.Heat) != 0 ? DamageKind.Heat
        : (harm & Alert.Radiation) != 0 ? DamageKind.Radiation
        : (harm & Alert.Food) != 0 ? DamageKind.Starvation
        : (harm & Alert.Lava) != 0 ? DamageKind.Lava
        : DamageKind.Hit;

    void Count(DamageKind kind, double amount) => Lost[kind] = (Lost.TryGetValue(kind, out double had) ? had : 0) + amount;

    // ---- Damage --------------------------------------------------------------------------------

    /// <summary>The visor is flashing IMPACT: a landing now is a fall (<see cref="Sleeper.Take"/>).</summary>
    public bool Falling => (Last.Warnings & Alert.Fall) != 0;

    /// <summary>Health lost to a hit of some kind (a creature's bite, a strike), armor applied: only ever through <see cref="Sleeper.Hurt"/>.</summary>
    public double Hit(double amount, DamageKind kind)
    {
        if (Dead) return 0;
        double lost = Vitals.Damage(amount, kind, Sim.Mods);
        Count(kind, lost);
        if (Vitals.Dead)
        {
            int events = Sim.Events.Count;
            Sim.Tick(0, default); // lets the model notice: the death message
            for (int i = events; i < Sim.Events.Count; i++) Said?.Invoke(Sim.Events[i]);
        }
        return lost;
    }

    public double TotalLost
    {
        get
        {
            double t = 0;
            foreach (double v in Lost.Values) t += v;
            return t;
        }
    }
}
