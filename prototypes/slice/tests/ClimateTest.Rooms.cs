using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Places;
using Slice.Player;
using Slice.Vessels;
using SurvivalVitals.Model;
using WeatherKind = Weather.Model.WeatherKind;
using N = System.Numerics;
using PInt3 = PoiGenerator.Gen.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Rooms' air: a powered sealed room eases to comfortable, an unpowered one holds then drifts to the
/// outside's, an open door's force field holds the air while powered and the outside comes in without it; a place's shut room takes the edge off a blizzard;
/// the bunker's air is its room's, kept by its Life Support from the start.
/// </summary>
public partial class ClimateTest
{
    /// <summary>STAGING: the game clock, and so rooms' air, at this many times play speed, so the minutes pass in seconds of the run.</summary>
    const double AirSpeedUp = 8;

    Pos Here => new(Me.Body.WorldPosition.X, Me.Body.WorldPosition.Y, Me.Body.WorldPosition.Z);
    double RoomC => _game.Suit.Last.Exposure.Temperature;
    double OutsideC => _game.Suit.World(Here, _game.Suit.Sim.Time).Temperature;

    /// <summary>The cryo bunker, its door shut: a sealed room as any structure's, its air kept by its own Life Support from the start.</summary>
    IEnumerable<int> Bunker()
    {
        foreach (int x in _drive.Wait(2)) yield return x;
        var climate = Zone.Data.Rules.Climate;
        Exposure e = _game.Suit.Last.Exposure;
        Check(_game.Suit.Room == RoomKind.Sealed && _game.Suit.InSealedRoom && _game.Bunker.Ruin.Air.Values.Contains(_game.Suit.Air) && e.Temperature == climate.SealedRoomC && e.OxygenPercent == climate.SealedRoomOxygen,
            $"the bunker is sealed and heated at once: {e.Temperature:F0} Â°C, {e.OxygenPercent:F0}% (the world's {OutsideC:F0} Â°C)");
    }

    /// <summary>STAGING: the sleeper kept whole through the long cold waits (rooms' air is tested here, not the body's).</summary>
    void Keep()
    {
        _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        _game.Suit.Vitals.Normalise();
        _game.Suit.Vitals.Oxygen = _game.Suit.Sim.OxygenCapacity;
    }

    /// <summary>STAGING: the world's climate pinned to one temperature (a cold or a hot world) without leaving this one.</summary>
    Func<double, double> Pin(double c)
    {
        Func<double, double> was = Zone.FieldStandIn;
        Zone.FieldStandIn = _ => c;
        return was;
    }

    /// <summary>The shut steel room (its generator powering it): warming and cooling with the power, holding with it off, its door let open.</summary>
    IEnumerable<int> RoomAir(Vessel room)
    {
        var climate = Zone.Data.Rules.Climate;
        var band = Zone.Data.Rules.ClimateNode;
        Suit suit = _game.Suit;
        Structure s = room.Structure;
        // The door into the east wall at its foot (the building rules: the wall blocks out, the door in: 1 m wide, 2 m tall).
        var doorCell = new Int3(5, 1, 0);
        Building.Remove(s, doorCell, null);
        Building.Remove(s, doorCell + Int3.UnitY, null); // the door is two cells tall on the 1 m grid
        int rot = Orientations.Find(new Mat3(new Int3(0, 0, -1), Int3.UnitY, Int3.UnitX)); // its leaf across the wall, its face east
        PlaceError placed = Building.Place(s, doorCell, Building.Make(s, s.Catalogue.Type("door"), null, rot), Claim.None);
        room.ApplyEdits();
        Me.PlaceAboard(room, new N.Vector3(-2f * s.Grid.CellSize, s.Grid.CellSize * 0.5f + 0.05f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(placed == PlaceError.None && room.Powered && suit.InSealedRoom && suit.Room == RoomKind.Sealed,
            $"a door in its wall, shut, and its generator on: sealed and powered ({placed}, powered {room.Powered}, {suit.Room}; aboard {Me.Aboard?.Name ?? "nothing"}, sealed rooms {GalHack.Structures.Rooms.Detect(s).Sealed.Count()}, door open {BlockDoors.IsOpen(room, doorCell)})");
        if (suit.Air == null) yield break;
        _game.ClockScale = AirSpeedUp;
        Func<double, double> was = Zone.FieldStandIn;

        // A cold world and a hot one: the room starts as the outside and eases to comfortable.
        foreach (double world in new[] { -40.0, 60.0 })
        {
            Pin(world);
            foreach (int x in _drive.Wait(2)) yield return x;
            double outside = OutsideC;
            suit.Air.Temperature = outside; // STAGING: as if it had stood a long while unpowered
            foreach (int x in _drive.Wait(2)) yield return x;
            double start = RoomC;
            double begun = _game.Suit.Sim.Time, at5 = double.NaN, took = double.NaN;
            for (int i = 0; i < 60 * 30 && double.IsNaN(took); i++)
            {
                double t = (_game.Suit.Sim.Time - begun) * AirSpeedUp;
                if (double.IsNaN(at5) && t >= 5) at5 = RoomC;
                if (RoomC >= band.LowC && RoomC <= band.HighC) took = t;
                yield return 0;
            }
            Check(!double.IsNaN(took) && took <= 90 && Math.Abs(at5 - start) < Math.Abs(climate.SealedRoomC - start) * 0.3,
                $"on a {(world < 0 ? "cold" : "hot")} world ({outside:F0} Â°C outside) a powered room eases from {start:F0} Â°C: {at5:F0} Â°C after 5 s, comfortable ({band.LowC:F0}-{band.HighC:F0}) after {took:F0} s");
        }

        // Power off on the cold world: it holds, then drifts toward the outside, its oxygen too.
        Pin(-40);
        Planets.Gen.AirKind air = Zone.Planet.Sky.Air.Kind;
        double o2 = climate.OxygenByAir[air];
        climate.OxygenByAir[air] = 4; // STAGING: thin air outside, so the room's own can be seen to run down
        for (int i = 0; i < 600 && Math.Abs(RoomC - climate.SealedRoomC) > 0.5; i++) yield return 0;
        room.PowerOn = false;
        double off = _game.Suit.Sim.Time;
        double Since() => (_game.Suit.Sim.Time - off) * AirSpeedUp;
        while (Since() < climate.RoomHoldSeconds * 0.9) { Keep(); yield return 0; }
        double held = RoomC, heldO2 = suit.Last.Exposure.OxygenPercent;
        Check(suit.Room == RoomKind.Unpowered && Math.Abs(held - climate.SealedRoomC) < 1 && heldO2 > 20,
            $"power off, the room holds its air: {held:F1} Â°C and {heldO2:F0}% after {Since():F0} s ({suit.Room})");
        // The outside is the world's own and may swing as the room cools (a fire storm coming over adds 38 °C), so the room is judged by
        // the outside as it goes: past its hold, its gap to the air outside shrinks by e every roomDriftSeconds.
        var skies = new List<string>();
        WeatherKind? over = null;
        double follows = held, coldest = double.PositiveInfinity, warmest = double.NegativeInfinity, last = Since();
        while (Since() < climate.RoomHoldSeconds + climate.RoomDriftSeconds * 2)
        {
            Keep();
            yield return 0;
            double now = Since(), there = OutsideC;
            (coldest, warmest) = (Math.Min(coldest, there), Math.Max(warmest, there));
            if (Zone.Weather.Sim is { } sky && over != sky.Dominant) skies.Add($"{over = sky.Dominant} from {now:F0} s at {there:F0} °C");
            follows += (there - follows) * (1 - Math.Exp(-Math.Max(0, now - Math.Max(last, climate.RoomHoldSeconds)) / climate.RoomDriftSeconds));
            last = now;
        }
        double drifted = RoomC, driftedO2 = suit.Last.Exposure.OxygenPercent;
        Check(Math.Abs(drifted - follows) < 1.5 && held - drifted > 8 && driftedO2 < 8,
            $"then drifts toward the outside, as it goes: {drifted:F1} °C, {follows:F1} by the outside's own course ({coldest:F0} to {warmest:F0}; {string.Join(", ", skies)}), and its air down to {driftedO2:F1}% after {Since():F0} s");
        climate.OxygenByAir[air] = o2;

        // Power back on, then the door held open: its force field holds the air while the room is
        // powered; with the power off the outside comes straight in.
        room.PowerOn = true;
        for (int i = 0; i < 60 * 20 && RoomC < band.LowC; i++) yield return 0;
        double warm = RoomC;
        var feet = _game.Doors.Feet;
        Vector3 inDoor = room.ToWorld(StructureBridge.CellCenter(s, doorCell)) - Vector3.Up * 0.9f;
        _game.Doors.Feet = () => new[] { inDoor }; // STAGING: held open as if someone stood in it
        _game.Doors.Use(room, doorCell);
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(BlockDoors.IsOpen(room, doorCell) && suit.InSealedRoom && suit.Room == RoomKind.Sealed && RoomC >= band.LowC,
            $"its door open while powered, the door's field holds the air: {RoomC:F0} Â°C ({suit.Room})");
        room.PowerOn = false;
        foreach (int x in _drive.Wait(60)) yield return x;
        double opened = RoomC, outsideOpen = OutsideC;
        Check(BlockDoors.IsOpen(room, doorCell) && !suit.InSealedRoom && Math.Abs(opened - outsideOpen) < 0.5 && suit.Room == RoomKind.None,
            $"its door open with the power off, the room leaks and the outside comes in: {warm:F0} Â°C to {opened:F0} Â°C ({outsideOpen:F0} outside)");
        room.PowerOn = true;
        _game.Doors.Feet = feet;
        for (int i = 0; i < 300 && BlockDoors.IsOpen(room, doorCell); i++) yield return 0;
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(suit.InSealedRoom && RoomC < band.LowC,
            $"shut again, it starts from the cold that came in: {RoomC:F0} Â°C");

        // Space outside, by the same rule (STAGING: the orbit's own outside set on the world, round the suit and the room).
        Zone.SpaceStandIn = _game.Spaceflight.Space;
        double vacuumC = _game.Spaceflight.Space(Here, suit.Sim.Time).Temperature;
        for (int i = 0; i < 60 * 30 && Math.Abs(RoomC - climate.SealedRoomC) > 0.5; i++) { Keep(); yield return 0; }
        double spaceHeld = RoomC, spaceO2 = suit.Last.Exposure.OxygenPercent;
        Check(suit.Room == RoomKind.Sealed && Math.Abs(spaceHeld - climate.SealedRoomC) <= 0.5 && spaceO2 > 20.5,
            $"in orbit a powered sealed room holds {spaceHeld:F1} °C and {spaceO2:F0}% ({vacuumC:F0} °C and no air outside)");
        room.PowerOn = false;
        off = suit.Sim.Time;
        while (Since() < climate.RoomHoldSeconds + climate.RoomDriftSeconds * 2) { Keep(); yield return 0; }
        double spaceDrift = RoomC, spaceDriftO2 = suit.Last.Exposure.OxygenPercent;
        double spaceShare = (climate.SealedRoomC - spaceDrift) / (climate.SealedRoomC - vacuumC);
        Check(suit.Room == RoomKind.Unpowered && spaceShare > 0.7 && spaceDriftO2 < 4 && suit.Last.Exposure.Volume == null,
            $"power off in orbit, it drifts toward space: {spaceDrift:F0} °C ({spaceShare:P0} of the way to {vacuumC:F0}) and {spaceDriftO2:F1}% oxygen after {Since():F0} s");
        Zone.SpaceStandIn = null;
        room.PowerOn = true;
        foreach (int x in _drive.Wait(10)) yield return x;

        // The Life Support unit: using it tops the suit's air up; take it out and the powered room has no air of its own.
        double cap = suit.Sim.OxygenCapacity;
        suit.Vitals.Oxygen = cap * 0.3;
        bool topped = _game.UseLifeSupport(room);
        Check(room.LifeSupport && topped && suit.Vitals.Oxygen == cap, $"using the unit tops the suit's air up to full ({suit.Vitals.Oxygen:F0} of {cap:F0})");
        var podCell = new Int3(3, 1, 4);
        Building.Remove(s, podCell, null);
        room.ApplyEdits();
        suit.Vitals.Oxygen = cap * 0.3;
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(room.Powered && room.LifeSupportAir == 0 && !room.LifeSupport && suit.Room == RoomKind.Unpowered && !_game.UseLifeSupport(room),
            $"with no unit the powered room holds its air then drifts like an unpowered one ({suit.Room}), and the missing unit gives no air");

        Zone.FieldStandIn = was;
        _game.ClockScale = 1;
    }

    /// <summary>
    /// The same shut room set in the start world's orbit, a world kept running by a second sleeper there and not drawn (the local
    /// sleeper stays on the ground): its power and fuel and its rooms' air tick on that world's own tick, against the galaxy clock
    /// (root-fix task T2.4 slice 1c). A second of it is made from the blueprint; its air starts cold (STAGING) and its generator has fuel to burn.
    /// </summary>
    IEnumerable<int> Undrawn(string blueprint)
    {
        var climate = Zone.Data.Rules.Climate;
        var band = Zone.Data.Rules.ClimateNode;
        for (int i = 0; i < 60 * 120 && !_game.Spaceflight.LoadOrbit(); i++) yield return 0;
        Slice.Orbit.OrbitZone orbit = _game.Orbit;
        // Open space over its shell, toward the zone's centre.
        N.Vector3 o = orbit.ToGlobe(N.Vector3.Zero);
        N.Vector3 up = o.LengthSquared() > 1f ? N.Vector3.Normalize(o) : N.Vector3.UnitY;
        Vector3 at = orbit.ToWorld(up * MathF.Max(o.Length(), orbit.ShellRadius + 3000f)).ToGodot();
        Slice.Player.Sleeper second = null;
        foreach (int x in _drive.Harness.AddSleeper(_game.Worlds.WorldKeyOf(orbit), at, s => second = s)) yield return x;
        Vessel room = Vessel.SpawnBase(orbit, TestRows.Ours(Blueprint.Load(blueprint, Zone.Data.Catalogue, out _)), (at + new Vector3(30f, 0f, 0f)).ToNumerics(), 0f);
        room.Storage.Add("biofuel", 20);
        // A climate pod set down beside it, fuelled: a device on that world draws on its tick too.
        Slice.Vessels.Device pod = Slice.Vessels.Device.PlaceKit(orbit, Zone.Data.Items.Item(Slice.Vessels.Device.ClimateItem), at + new Vector3(-8f, 0f, 0f), 0f, Claim.Sleepers);
        pod.Storage.Add("fuel-pack", 1);
        foreach (int x in _drive.Wait(2)) yield return x;
        int sealedRooms = 0;
        foreach (Room r in room.Rooms.Rooms)
            if (room.AirOf(r) is { } air) { air.Temperature = -60; sealedRooms++; } // STAGING: as if it had stood a long while unpowered
        double fuel = room.Storage.Count("biofuel") + room.Power.BurningUnits, clock = _game.Clock, podLeft = pod.SecondsLeft;
        _game.ClockScale = AirSpeedUp;
        for (int i = 0; i < 60 * 30 && !(room.AirOf(room.Rooms.Rooms.First(r => r.Sealed)) is { } a && a.Temperature >= band.LowC); i++) yield return 0;
        _game.ClockScale = 1;
        var warmed = room.AirOf(room.Rooms.Rooms.First(r => r.Sealed));
        double burnt = fuel - (room.Storage.Count("biofuel") + room.Power.BurningUnits), ran = _game.Clock - clock, podBurnt = podLeft - pod.SecondsLeft;
        Check(_game.Zone != orbit && !Driver.Parked(orbit) && sealedRooms > 0 && room.Powered && burnt > 0 && warmed.Temperature >= band.LowC && pod.Running && Math.Abs(podBurnt - ran) < 1,
            $"on a running world that isn't drawn ({orbit.Name}, a second sleeper in it; {_game.Zone.Name} drawn), a room's power ticks (powered {room.Powered}, {burnt:F3} fuel burnt) "
            + $"and its air with it: from -60 to {warmed.Temperature:F0} °C (comfortable {band.LowC:F0}) in {ran:F0} s of the clock; a climate pod there burns {podBurnt:F0} s of its fuel (running {pod.Running})");
        orbit.Devices.Remove(pod);
        pod.QueueFree();
        second.Connected = false; // the orbit parks again
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    /// <summary>A shut room in a place in a blizzard: warmer than out there, not comfortable; its door open, it is out there.</summary>
    IEnumerable<int> PlaceRoom()
    {
        var climate = Zone.Data.Rules.Climate;
        var band = Zone.Data.Rules.ClimateNode;
        var planet = Zone.Planet;
        Vector3 from = Me.WorldFeet;
        Place place = null;
        Place.Door door = null;
        PInt3 stand = default;
        foreach (var site in planet.Pois.OrderBy(q => planet.NearestCopy(new Vector3(q.Origin.X, from.Y, q.Origin.Z), from).DistanceTo(from)).Take(6))
        {
            Vector3 origin = planet.NearestCopy(new Vector3(site.Origin.X, from.Y, site.Origin.Z), from);
            // STAGING: set down by it, for it to stand up.
            Me.PlaceOutside((OpenGround(_game, origin + new Vector3(70f, 0f, 0f)) + Vector3.Up * 0.3f).ToNumerics());
            Place p = null;
            for (int i = 0; i < 60 * 40 && p is not { Ready: true }; i++)
            {
                p = _game.Zone.Places.PlaceOf(site);
                yield return 0;
            }
            if (p is not { Ready: true }) continue;
            foreach (Place.Door d in p.Doors)
            {
                if (d.Jammed || d.Lift >= 0 || d.Cells == null || d.Cells.Count == 0) continue;
                var (a, b) = p.DoorSides(d);
                foreach (PInt3 side in new[] { a, b })
                {
                    if (!p.Inst.Blocks.Get(side).IsAir || p.Inst.Blocks.Get(side + PInt3.Down).IsAir) continue;
                    float open = d.Open;
                    d.Open = 0f;
                    bool shut = p.ClosedRoom(side + PInt3.Up);
                    d.Open = 1f;
                    bool leaks = !p.ClosedRoom(side + PInt3.Up);
                    d.Open = open;
                    if (!shut || !leaks) continue;
                    (place, door, stand) = (p, d, side);
                    break;
                }
                if (place != null) break;
            }
            if (place != null) break;
        }
        if (place == null)
        {
            Check(false, "a place near with a shut room behind a door (6 nearest tried)");
            yield break;
        }
        // Shut, the sleeper inside, a blizzard on a cold world outside.
        door.Target = 0f;
        for (int i = 0; i < 240 && !door.IsShut; i++) yield return 0;
        Me.PlaceOutside(place.WorldOf(stand, 0.05f).ToNumerics());
        Weather.Model.WeatherSim sky = Zone.Weather.Sim;
        var land = sky.Land;
        sky.Land = null;
        sky.Snap(WeatherKind.Blizzard);
        var was = Pin(-30);
        _game.ClockScale = AirSpeedUp;
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
        double inside = RoomC, outside = OutsideC;
        Check(_game.Suit.Room == RoomKind.Closed && inside > outside + 3 && inside < band.LowC,
            $"in {place.Site.Name}'s shut room in a blizzard: {inside:F0} Â°C, between the {outside:F0} Â°C out there and comfortable ({band.LowC:F0}) ({_game.Suit.Room})");
        door.Target = 1f;
        for (int i = 0; i < 240 && door.IsShut; i++) yield return 0;
        foreach (int x in _drive.Wait(45)) yield return x;
        double opened = RoomC;
        Check(_game.Suit.Room == RoomKind.None && Math.Abs(opened - OutsideC) < 0.5,
            $"its door open, it is the blizzard's: {opened:F0} Â°C ({OutsideC:F0} outside)");
        door.Target = 0f;
        Zone.FieldStandIn = was;
        _game.ClockScale = 1;
        sky.Snap(WeatherKind.Clear);
        sky.Land = land;
        foreach (int x in OnOpenGround(Me.WorldFeet + new Vector3(80f, 0f, 0f))) yield return x;
    }
}
