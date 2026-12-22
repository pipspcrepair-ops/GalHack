using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using PInt3 = PoiGenerator.Gen.Int3;
using PBlock = PoiGenerator.Gen.Block;
using Exposure = SurvivalVitals.Model.Exposure;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Room air comes off the suit, and one breather (T2.3 slice 5). A sealed steel room is set down by the start (its generator fuelled,
/// a life support pod in it), and the harness wakes a second sleeper: both stand in it with its power off (so its air holds as it is)
/// and what the local sleeper's air comes to is the other's; with its power on and nobody aboard, air let down to almost nothing
/// refills under its life support; the suit's tank holds what its gear says, an oxygen booster on, and tops up there. Then in a
/// survivor town (forced) a closed room behind a door gives the sleeper its air: its own as the exposure, a room to top up in where
/// that air is freely breathable and not where it isn't; and a person of the town held in that room with its air let down to none
/// doesn't suffocate (people breathe through the breather from F2). Two sealed rooms of one structure share one air level, thin when
/// its Life Support is short for their volume (ThinAir). A world whose town has no closed room behind a door is rolled
/// again (another of its kind), three times at most.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/RoomAirTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class RoomAirTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game _game;
    Driver _drive;
    Sleeper _b;
    /// <summary>The sealed room's checks are made on the first roll only.</summary>
    bool _shared;
    Sleeper A => _game.Local;
    SurfaceZone Z => _game.Zone;
    VitalsRules Rules => A.Suit.Sim.Data.Vitals;
    const string TownFamily = "survivor_town";

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted("survivor town with a closed room behind a door (forced)", tries: 3);
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!wanted.Again) yield break;
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world with { Places = new[] { new PlanetSurface.Skies.PlaceWant(TownFamily) } } };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            Quiet(_game);
            if (!_shared)
            {
                _shared = true;
                foreach (int x in Shared()) yield return x;
            }
            ClosedRoom found = null;
            foreach (int x in FindClosedRoom(r => found = r)) yield return x;
            if (found == null) wanted.Lacked(world.ToString());
            else
            {
                wanted.Have();
                foreach (int x in TownRoom(found)) yield return x;
            }
            _game.QueueFree();
            yield return 0;
        }
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------

    /// <summary>Every sleeper's health kept up (their air is what is tested): only the checks could kill them.</summary>
    IEnumerable<int> Ticks(int n, Action each = null)
    {
        for (int i = 0; i < n; i++)
        {
            foreach (Sleeper s in _game.Sleepers) s.Suit.Vitals.Health = Rules.Health.Max;
            each?.Invoke();
            yield return 0;
        }
    }

    /// <summary>A sealed steel room 7 m across inside, 3 m tall: a core, a generator, a container and Life Support in it.</summary>
    Vessel SealedRoom(Vector3 near)
    {
        var text = new System.Text.StringBuilder("schema galhack.blueprint\nversion 1\nname \"Sealed\"\ngrid 1m\nmode base\ngravity off\n");
        for (int y = 0; y <= 4; y++)
        for (int z = -4; z <= 4; z++)
        for (int x = -4; x <= 4; x++)
            if (y == 0 || y == 4 || Math.Abs(x) == 4 || Math.Abs(z) == 4) text.Append($"block {x} {y} {z} iron-plated\n");
        text.Append("block 3 1 3 core\nblock -3 1 -3 generator-t1\nblock -3 1 2 container-t1\nblock 2 1 3 life-support-t1\n");
        Structure s = Blueprint.Load(text.ToString(), Z.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"set-up: the sealed room's blueprint: {string.Join("; ", errors)}");
        Vector3 site = new Playthrough(_game).FlatSpot(near, 0f, span: 7f);
        Vessel room = Vessel.SpawnBase(Z, TestRows.Ours(s), (site + Vector3.Up * 4f).ToNumerics(), 0f);
        room.Storage.Add("biofuel", 40); // its generator's fuel, in its storage
        GD.Print($"  (set-up: a sealed room with life support set down at {site})");
        return room;
    }

    // ---- One room, one air ----------------------------------------------------------------------------------------------------

    IEnumerable<int> Shared()
    {
        Vessel room = SealedRoom(_game.Start + new Vector3(40f, 0f, 0f));
        A.Body.PlaceAboard(room, new N.Vector3(-1f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), A.Body.WorldFeet + new Vector3(12f, 0f, 0f), s => _b = s)) yield return x;
        _b.Body.PlaceAboard(room, new N.Vector3(1f, 0.55f, -1f));
        foreach (int x in Ticks(90)) yield return x;

        // Its power off, its air holds as it is; the local sleeper's air let down as if breathed down (STAGING).
        room.PowerOn = false;
        foreach (int x in Ticks(10)) yield return x;
        RoomAir mine = A.Suit.Air;
        if (mine != null) mine.Oxygen = 10;
        foreach (int x in Ticks(5)) yield return x;
        double theirs = _b.Suit.Last.Exposure.OxygenPercent;
        Check(mine != null && A.Suit.InSealedRoom && _b.Suit.InSealedRoom && ReferenceEquals(mine, _b.Suit.Air) && Math.Abs(theirs - 10) < 0.01,
            $"two sleepers in one sealed room breathe one air: the local sleeper's let down to 10% is the other's ({theirs:F1}%; sealed {A.Suit.InSealedRoom} and {_b.Suit.InSealedRoom}, one air {ReferenceEquals(mine, _b.Suit.Air)})");

        // Power on and nobody aboard: under its life support the room's air refills all the same.
        room.PowerOn = true;
        foreach (int x in Ticks(30)) yield return x;
        RoomAir air = A.Suit.Air;
        Vector3 out1 = ClimateTest.OpenGround(_game, _game.Start + new Vector3(-30f, 0f, 0f));
        A.Body.PlaceOutside((out1 + Vector3.Up * 0.3f).ToNumerics());
        _b.Body.PlaceOutside((out1 + new Vector3(3f, 0.3f, 0f)).ToNumerics());
        foreach (int x in Ticks(20)) yield return x;
        bool left = A.Suit.Air != air && _b.Suit.Air != air;
        if (air != null) air.Oxygen = 5; // STAGING: as if it had vented
        foreach (int x in Ticks(60 * 30)) yield return x; // 30 s, its ease time (slice.json roomEaseSeconds)
        double refilled = air?.Oxygen ?? 0;
        Check(air != null && left && room.LifeSupport && refilled > 12,
            $"a room's air goes on with nobody in it: under its life support, let down to 5%, it is {refilled:F1}% after 30 s with both sleepers out (life support {room.LifeSupport}, left {left})");

        // The suit's tank: what its gear holds, an oxygen booster on; topped up in the room's air.
        A.Body.PlaceAboard(room, new N.Vector3(-1f, 0.55f, 0f));
        foreach (int x in Ticks(30)) yield return x;
        for (int i = 0; i < 60 * 180 && A.Suit.Last.Exposure.OxygenPercent < Rules.Oxygen.FullPercent - 1; i++) foreach (int x in Ticks(1)) yield return x; // its air back to nearly full from the 5% above (the better the air, the faster it tops up)
        SurvivalData data = A.Suit.Sim.Data;
        Loadout gear = A.Suit.Sim.Player.Gear;
        double bare = A.Suit.Sim.OxygenCapacity, suitOwn = gear.Total(data.Armor).OxygenCapacity;
        gear.Boosters.Add("oxygen");
        double boosted = A.Suit.Sim.OxygenCapacity, booster = data.Armor.Booster("oxygen").Modifiers.OxygenCapacity;
        A.Suit.Vitals.Oxygen = boosted * 0.2;
        foreach (int x in Ticks(60 * 10)) yield return x;
        double topped = A.Suit.Vitals.Oxygen;
        Check(bare == Rules.Oxygen.Max + suitOwn && boosted == bare + booster && A.Suit.Last.Exposure.Volume == VolumeKind.Room && topped == boosted,
            $"the suit's tank holds what its gear says ({bare:F0}: {Rules.Oxygen.Max:F0} and the suit's {suitOwn:F0}; {boosted:F0} with an oxygen booster's {booster:F0}) and tops up in a room's air ({boosted * 0.2:F0} to {topped:F0} in 10 s)");
        gear.Boosters.Remove("oxygen");
        A.Body.PlaceOutside((out1 + Vector3.Up * 0.3f).ToNumerics());
        _b.Body.PlaceOutside((out1 + new Vector3(3f, 0.3f, 0f)).ToNumerics());
        foreach (int x in Ticks(20)) yield return x;

        // Out in the world's own air, helmet off: the tank refills by how good that air is, as a room's does (owner, 22 Dec).
        double had = A.Suit.Vitals.Oxygen = A.Suit.Sim.OxygenCapacity * 0.5;
        Exposure there = A.Suit.Last.Exposure;
        foreach (int x in Ticks(60 * 2)) yield return x;
        double due = Refill(there) * 2, got = A.Suit.Vitals.Oxygen - had;
        Check(!A.Suit.InSealedRoom && (due > 0 ? Math.Abs(got - Math.Min(due, A.Suit.Sim.OxygenCapacity - had)) < 0.05 * due + 1 : got <= 0),
            $"out in the world's air the suit refills by its quality: {got:F1} in 2 s, {due:F1} due ({there.OxygenPercent:F1}% breathable, {there.Temperature:F0} °C, toxic {there.Toxic})");
        foreach (int x in ThinAir(out1)) yield return x;
    }

    /// <summary>What air gives a suit a second, by its quality (<see cref="OxygenRules.RefillShare"/>).</summary>
    double Refill(Exposure e) => Rules.Oxygen.RefillPerSecond * Rules.Oxygen.RefillShare(e.OxygenPercent, e.Toxic, Rules.Temperature.HardToBreathe(e.Temperature));

    // ---- Shared thin air ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// One air level for a structure's sealed rooms: its Life Support's air over their volume, at most 1, the same in each; at 1 a
    /// sealed suit tops up, short of it the suit spends its air at the airless rate times 1 − level. Two sealed rooms side by side
    /// (3 x 7 x 3 m inside each), a sleeper in each, helmets sealed; the unit's air set to the volume (100%), three quarters of it
    /// (75%) and next to none (0%), its rooms eased to each for 150 s (five times roomEaseSeconds).
    /// </summary>
    IEnumerable<int> ThinAir(Vector3 outside)
    {
        var text = new System.Text.StringBuilder("schema galhack.blueprint\nversion 1\nname \"Two rooms\"\ngrid 1m\nmode base\ngravity off\n");
        for (int y = 0; y <= 4; y++)
        for (int z = -4; z <= 4; z++)
        for (int x = -4; x <= 4; x++)
            if (y == 0 || y == 4 || Math.Abs(x) == 4 || Math.Abs(z) == 4 || x == 0) text.Append($"block {x} {y} {z} iron-plated\n");
        text.Append("block -3 1 3 core\nblock -3 1 -3 generator-t1\nblock -3 1 0 container-t1\nblock -1 1 3 life-support-t1\n");
        Structure s = Blueprint.Load(text.ToString(), Z.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"set-up: the two rooms' blueprint: {string.Join("; ", errors)}");
        Vector3 site = new Playthrough(_game).FlatSpot(outside + new Vector3(0f, 0f, 30f), 0f, span: 7f);
        Vessel v = Vessel.SpawnBase(Z, TestRows.Ours(s), (site + Vector3.Up * 4f).ToNumerics(), 0f);
        v.Storage.Add("biofuel", 40);
        GalHack.Structures.BlockType unit = Z.Data.Catalogue.Type("life-support-t1");
        float made = unit.Air;
        double volume = v.Rooms.Sealed.Sum(r => r.Cells.Count);
        A.Body.PlaceAboard(v, new N.Vector3(-2f, 0.55f, -1f));
        _b.Body.PlaceAboard(v, new N.Vector3(2f, 0.55f, 0f));
        foreach (int x in Ticks(90)) yield return x;
        A.Suit.Sim.Player.Gear.HelmetOn = _b.Suit.Sim.Player.Gear.HelmetOn = true;

        // The unit's air staged (STAGING: a bigger or smaller unit set down in its place, so its chunk counts it as it would a new one).
        void Unit(double share)
        {
            unit.Air = (float)(volume * share);
            (GalHack.Structures.Int3 at, GalHack.Structures.Block block) = v.Structure.Blocks().First(b => v.Structure.TypeOf(b.block) == unit);
            v.Structure.Set(at, block);
        }
        // What each sleeper's carried air does a second over 10 s, from 60% of the tank.
        var rate = new double[2];
        IEnumerable<int> Measure()
        {
            Sleeper[] two = { A, _b };
            var from = new double[2];
            for (int i = 0; i < 2; i++) from[i] = two[i].Suit.Vitals.Oxygen = two[i].Suit.Sim.OxygenCapacity * 0.6;
            foreach (int x in Ticks(60 * 10)) yield return x;
            for (int i = 0; i < 2; i++) rate[i] = (from[i] - two[i].Suit.Vitals.Oxygen) / 10.0;
        }
        string Rooms() => string.Join(" and ", v.Rooms.Sealed.Select(r => $"{v.AirOf(r).Oxygen:F2}%"));
        bool Same() => v.Rooms.Sealed.Count() == 2 && v.Rooms.Sealed.All(r => Math.Abs(v.AirOf(r).Oxygen - v.AirOf(v.Rooms.Sealed.First()).Oxygen) < 1e-6)
            && !ReferenceEquals(A.Suit.Air, _b.Suit.Air) && A.Suit.Air != null && _b.Suit.Air != null;

        Unit(1.0);
        foreach (int x in Ticks(60 * 150)) yield return x;
        double full = v.AirLevel;
        foreach (int x in Measure()) yield return x;
        Check(full == 1 && Same() && rate.All(r => r < 0) && A.Suit.Last.Exposure.Volume == VolumeKind.Room,
            $"its unit's air the sealed volume ({volume:F0} m³): air 100% in both rooms ({Rooms()}), the suits top up, no drain ({rate[0]:F3} and {rate[1]:F3} a second)");

        Unit(0.75);
        foreach (int x in Ticks(60 * 150)) yield return x;
        double three = v.AirLevel;
        foreach (int x in Measure()) yield return x;
        double[] quarter = (double[])rate.Clone();

        Unit(0.001);
        foreach (int x in Ticks(60 * 150)) yield return x;
        double none = v.AirLevel;
        foreach (int x in Measure()) yield return x;
        double[] airless = (double[])rate.Clone();

        Check(Math.Abs(three - 0.75) < 1e-6 && Same() && quarter.All(r => r > 0) && Math.Abs(quarter[0] - quarter[1]) < 1e-6
              && Math.Abs(quarter[0] / airless[0] - 0.25 / (1 - none)) < 0.02,
            $"three quarters of it: air 75% ({three * 100:F0}%) in both rooms, the suits drain at a quarter of the airless rate ({quarter[0]:F3} and {quarter[1]:F3} against {airless[0]:F3} a second)");
        Check(none < 0.01 && airless.All(r => r > 0) && Math.Abs(airless[0] - airless[1]) < 1e-6 && A.Suit.Room == RoomKind.Sealed,
            $"next to none: air {none * 100:F1}%, the suits drain at the full rate ({airless[0]:F3} and {airless[1]:F3} a second)");
        unit.Air = made;
        A.Suit.Sim.Player.Gear.HelmetOn = _b.Suit.Sim.Player.Gear.HelmetOn = false;
        A.Body.PlaceOutside((outside + Vector3.Up * 0.3f).ToNumerics());
        _b.Body.PlaceOutside((outside + new Vector3(3f, 0.3f, 0f)).ToNumerics());
        foreach (int x in Ticks(20)) yield return x;
    }

    // ---- A closed room in a town ----------------------------------------------------------------------------------------------

    /// <summary>A place's room shut behind a door: where to stand in it, and a second floor cell in it beside that.</summary>
    sealed record ClosedRoom(Place Place, Place.Door Door, PInt3 Stand, PInt3 Beside);

    IEnumerable<int> FindClosedRoom(Action<ClosedRoom> found)
    {
        var planet = Z.Planet;
        PoiSite site = planet.Pois.FirstOrDefault(s => s.Family.Id == TownFamily && s.Instance?.Townsfolk != null);
        if (site == null) yield break;
        if (site.Instance.Mood == Mood.Hostile) site.Instance.Mood = Mood.Wary; // its people have only themselves to mind
        Vector3 from = A.Body.WorldFeet;
        Vector3 origin = planet.NearestCopy(new Vector3(site.Origin.X, from.Y, site.Origin.Z), from);
        A.Body.PlaceOutside((ClimateTest.OpenGround(_game, origin + new Vector3(70f, 0f, 0f)) + Vector3.Up * 0.3f).ToNumerics());
        Place p = null;
        for (int i = 0; i < 60 * 60 && p is not { Ready: true }; i++)
        {
            p = _game.Zone.Places.PlaceOf(site);
            foreach (int x in Ticks(1)) yield return x;
        }
        if (p is not { Ready: true } || p.Memory.Town == null) yield break;
        bool Floor(PInt3 c) => p.Inst.Blocks.Get(c).IsAir && !p.Inst.Blocks.Get(c + PInt3.Down).IsAir;
        foreach (Place.Door d in p.Doors)
        {
            if (d.Jammed || d.Lift >= 0 || d.Cells == null || d.Cells.Count == 0) continue;
            var (a, b) = p.DoorSides(d);
            foreach (PInt3 side in new[] { a, b })
            {
                if (!Floor(side)) continue;
                float open = d.Open;
                d.Open = 0f;
                bool shut = p.ClosedRoom(side + PInt3.Up);
                d.Open = 1f;
                bool leaks = !p.ClosedRoom(side + PInt3.Up);
                d.Open = open;
                if (!shut || !leaks) continue;
                PInt3[] round = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1) };
                PInt3? beside = round.Select(r => side + r).Where(c => Floor(c) && !d.Cells.Contains(c) && !d.Cells.Contains(c + PInt3.Up)).Cast<PInt3?>().FirstOrDefault();
                if (beside == null) continue;
                found(new ClosedRoom(p, d, side, beside.Value));
                yield break;
            }
        }
    }

    /// <summary>STAGING: every door of the place held shut (its people open them on their ways), so the room stays closed.</summary>
    static void HoldShut(Place place)
    {
        foreach (Place.Door d in place.Doors) d.Target = 0f;
    }

    static Place.Door DoorAt(Place place, Place.Door was) => place.Doors.First(d => d.Cells != null && d.Cells.Contains(was.Cells[0]));

    /// <summary>
    /// What the places remember of their rooms, against what changes them: the room's door, a block of its wall shot out, blocks put in
    /// (STAGING: nothing in play puts one in a place), and the whole place put away and stood again. Each time the suit of the sleeper in
    /// the room and the bag of food beside them must both follow, a door at once and a block within half a second; and while nothing
    /// changes nothing is counted again.
    /// </summary>
    IEnumerable<int> Follows(ClosedRoom r, Slice.Items.Lootable bag)
    {
        Place place = r.Place;
        Place.Door door = r.Door;
        bool open = false;
        void Hold()
        {
            foreach (Place.Door d in place.Doors) d.Target = d.Open = open && d == door ? 1f : 0f; // (nobody in a doorway keeps it from shutting)
            Vector3 spot = place.WorldOf(r.Stand, 0.05f);
            if (new Vector2(A.Body.WorldFeet.X - spot.X, A.Body.WorldFeet.Z - spot.Z).Length() > 0.4f) A.Body.PlaceOutside(spot.ToNumerics());
        }
        // The suit in the room's air, or out of it, and the food at the temperature the suit reads.
        bool Suit(bool closed) => (A.Suit.Room == RoomKind.Closed) == closed;
        bool Food(bool closed) => (place.AirAt(bag.Position) != null) == closed && Math.Abs(Z.TemperatureAt(bag.Position, bag.Up) - A.Suit.Last.Exposure.Temperature) < 0.5;
        var told = new List<string>();
        bool right = true;
        IEnumerable<int> Case(string what, bool closed, int within, Action change)
        {
            foreach (int x in Ticks(60, Hold)) yield return x;
            bool before = Suit(!closed) && Food(!closed);
            change();
            int suit = -1, food = -1;
            for (int t = 1; t <= 90 && (suit < 0 || food < 0); t++)
            {
                foreach (int x in Ticks(1, Hold)) yield return x;
                if (suit < 0 && Suit(closed)) suit = t;
                if (food < 0 && Food(closed)) food = t;
            }
            right &= before && suit >= 0 && food >= 0 && suit <= within && food <= within;
            told.Add($"{what}: the suit in {suit} ticks, the food in {food}{(before ? "" : " (not as it should be before)")}");
        }
        const int AtOnce = 2, HalfSecond = 32;
        foreach (int x in Case("its door opened", false, AtOnce, () => open = true)) yield return x;
        foreach (int x in Case("shut", true, AtOnce, () => { open = false; door.Target = door.Open = 0f; })) yield return x;

        // Put away, its blocks let go, and stood again (before anything breaks: a changed place stays up): a new grid, its count from the start.
        BlockGrid old = place.Inst.Blocks;
        bag.Storage.Remove("meat", 10); // (an emptied bag goes; another is set down when the floor is back)
        bag.Grid.Reconcile();
        Vector3 distant = ClimateTest.OpenGround(_game, A.Body.WorldFeet + new Vector3(2500f, 0f, 0f)) + Vector3.Up * 0.3f;
        foreach (Sleeper s in _game.Sleepers) s.Body.PlaceOutside((distant + new Vector3(3f * (s.Number - 1), 0f, 0f)).ToNumerics()); // (a place stands by any sleeper)
        PoiSite site = place.Site;
        for (int i = 0; i < 60 * 60 && Z.Places.Standing.Contains(place); i++) foreach (int x in Ticks(1)) yield return x;
        foreach (int x in Ticks(600)) yield return x; // (taken down a piece a frame, then its blocks go)
        bool away = !Z.Places.Standing.Contains(place);
        A.Body.PlaceOutside((ClimateTest.OpenGround(_game, Z.NearestCopy(bag.Position, A.Body.WorldFeet) + new Vector3(70f, 0f, 0f)) + Vector3.Up * 0.3f).ToNumerics());
        for (int i = 0; i < 60 * 90 && Z.Places.PlaceOf(site) is not { Ready: true }; i++) foreach (int x in Ticks(1)) yield return x;
        if (Z.Places.PlaceOf(site) is not { Ready: true } back)
        {
            Fail($"set-up: {site.Name} stood again");
            yield break;
        }
        bool other = !ReferenceEquals(back, place), rebuilt = !ReferenceEquals(back.Inst.Blocks, old);
        (place, door) = (back, DoorAt(back, door));
        bag = Z.Loot.Spill(GalHack.Items.Bill.Of(("meat", 10)), place.WorldOf(r.Beside, 0.05f), GalHack.Claims.Claim.Sleepers, A);
        A.Body.PlaceOutside(place.WorldOf(r.Stand, 0.05f).ToNumerics());
        foreach (int x in Case("put away and stood again, its door opened", false, AtOnce, () => open = true)) yield return x;
        foreach (int x in Case("shut", true, AtOnce, () => { open = false; door.Target = door.Open = 0f; })) yield return x;
        // A block between the room and the open, away from every door, that a shot takes out.
        BlockGrid Grid() => place.Inst.Blocks;
        RoomAir air = A.Suit.Air;
        PInt3[] steps = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1) };
        bool InRoom(PInt3 c) => Grid().Get(c).IsAir && place.ClosedRoom(c) && ReferenceEquals(place.AirAt(place.WorldOf(c + PInt3.Down, 0.05f)), air);
        bool NearDoor(PInt3 c) => place.Doors.Any(d => d.Cells != null && d.Cells.Any(o => Math.Abs(o.X - c.X) + Math.Abs(o.Y - c.Y) + Math.Abs(o.Z - c.Z) < 3));
        PInt3? wall = null;
        for (int far = 1; far <= 14 && wall == null; far++)
        for (int y = 1; y <= 2 && wall == null; y++)
        for (int x = -far; x <= far && wall == null; x++)
        for (int z = -far; z <= far && wall == null; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != far) continue;
            PInt3 c = r.Stand + new PInt3(x, y, z);
            PBlock b = Grid().Get(c);
            if (b.IsAir || b.Role is Role.Loot or Role.Terminal or Role.Core or Role.Secret || NearDoor(c)) continue;
            if (steps.Any(s => InRoom(c + s) && Grid().Get(c - s).IsAir && !place.ClosedRoom(c - s))) wall = c;
        }
        if (wall is PInt3 w)
        {
            var was = new Dictionary<PInt3, PBlock>();
            foreach (var (c, b) in Grid().Blocks()) was[c] = b;
            foreach (int x in Case($"a block of its wall ({was[w].Type}) shot out", false, HalfSecond, () => Z.Places.Struck(new PoiPlaces.Hit(place, w, null, null), 1e6f))) yield return x;
            int put = 0;
            foreach (int x in Case("blocks put in the hole", true, HalfSecond, () =>
                     {
                         foreach (var (c, b) in was) if (Grid().Get(c).IsAir && !b.IsAir) { Grid().Set(c, b); put++; }
                     })) yield return x;
            told[^1] += $" ({put} put in)";
        }
        else Fail($"set-up: a block of {place.Site.Name}'s closed room with the open behind it");

        // Nothing changing: nothing counted again, though the suit and the food ask every tick.
        foreach (int x in Ticks(60, Hold)) yield return x;
        // (The town's people go on about their doors: a tick in which one moved is left out.)
        (string Doors, int Blocks) Now() => (string.Concat(place.Doors.Select(d => d.IsShut ? '1' : '0')), Grid().Version);
        int again = 0, asked = 0, still = 0;
        var last = Now();
        for (int t = 0; t < 180; t++)
        {
            int floods = place.Floods;
            foreach (int x in Ticks(1, Hold)) yield return x;
            bool both = Food(true) && Suit(true);
            var now = Now();
            if (now == last)
            {
                still++;
                again += place.Floods - floods;
                if (both) asked++;
            }
            last = now;
        }

        foreach (int x in Shuffled(place)) yield return x;

        foreach (string t in told) GD.Print($"  FOLLOWS {t}");
        bag.Storage.Remove("meat", 10);
        bag.Grid.Reconcile();
        Check(right && away && other && rebuilt, $"a closed room in {site.Name} opened or closed, by its door, a wall block shot out or blocks put in, and the place put away ({away && other}) and stood again, its blocks made again ({rebuilt}): the suit's air and the food's temperature both follow, a door within {AtOnce} ticks, a block within half a second: {string.Join("; ", told)}");
        Check(again == 0 && still >= 120 && asked == still, $"while no door or block changes a place's rooms are not counted again: {again} floods in the {still} ticks of 180 in which none did, the suit and the food right in the room's air in {asked} of them");
    }

    /// <summary>
    /// What the place remembers of its rooms against a count made anew, its doors thrown open and shut at random (STAGING): a few of the
    /// cells by its doors and in its doorways asked after each, so what is remembered is always part old and part new; and with every
    /// room by a door remembered, one door moved makes no more than the rooms it joins be counted again.
    /// </summary>
    IEnumerable<int> Shuffled(Place place)
    {
        var rng = new Random(1);
        List<Place.Door> doors = place.Doors.Where(d => !d.Jammed && d.Cells != null && d.Cells.Count > 0).ToList();
        List<PInt3> sides = doors.SelectMany(d => { var (a, b) = place.DoorSides(d); return new[] { a + PInt3.Up, b + PInt3.Up }; }).Distinct().ToList();
        List<PInt3> ways = doors.Select(d => d.Cells[0]).ToList();
        int asked = 0, closed = 0, wrong = 0, most = 0, rooms = 0;
        string first = "";
        for (int i = 0; i < 400; i++)
        {
            for (int k = rng.Next(1, 4); k > 0; k--)
            {
                Place.Door d = doors[rng.Next(doors.Count)];
                d.Target = d.Open = rng.Next(3) == 0 ? 1f : 0f;
            }
            for (int k = 0; k < 12; k++)
            {
                PInt3 c = k < 9 ? sides[rng.Next(sides.Count)] : ways[rng.Next(ways.Count)];
                PInt3? kept = place.RoomOf(c), anew = place.ClosedRoom(c, out PInt3 name) ? name : null;
                asked++;
                if (anew != null) closed++;
                if (kept == anew) continue;
                if (wrong++ == 0) first = $"; the first {c} after {i + 1} moves: {kept?.ToString() ?? "open"} for {anew?.ToString() ?? "open"}";
            }
            if (i % 10 == 9) foreach (int x in Ticks(1)) yield return x;
        }
        foreach (Place.Door d in doors) d.Target = d.Open = 0f;
        foreach (Place.Door d in doors)
        foreach (float to in new[] { 1f, 0f })
        {
            foreach (PInt3 c in sides) place.RoomOf(c);
            int before = place.Floods;
            d.Target = d.Open = to;
            rooms = Math.Max(rooms, sides.Select(c => place.RoomOf(c)).Where(n => n != null).Distinct().Count());
            most = Math.Max(most, place.Floods - before);
        }
        Check(wrong == 0 && closed > asked / 10 && closed < asked, $"what {place.Site.Name} remembers of its rooms is what a count made anew finds, its {doors.Count} doors opened and shut at random 400 times: {wrong} of {asked} answers wrong ({closed} in a closed room){first}");
        // Every store in it given food at once, none of its spaces remembered (STAGING): each has to be found, one to a tick.
        place.Memory.Air.Clear();
        PInt3 any = doors[0].Cells[0];
        place.Inst.Blocks.Set(any, place.Inst.Blocks.Get(any)); // (a write: what is remembered goes)
        void Shut() { foreach (Place.Door d in doors) d.Target = d.Open = 0f; }
        foreach (int x in Ticks(40, Shut)) yield return x;
        foreach (Slice.Items.Lootable l in Z.Loot.All.Where(l => Z.Places.PlaceAt(l.Position) == place)) l.Storage.Add("meat", 1);
        // (A tick in which the town's people opened a door, or one of theirs was shut again, is left out: the rooms it joins are counted then.)
        (string Doors, int Blocks) Now() => (string.Concat(place.Doors.Select(d => d.IsShut ? '1' : '0')), place.Inst.Blocks.Version);
        int found = 0, mostFound = 0;
        for (int i = 0; i < 300; i++)
        {
            int was = place.Floods;
            var before = Now();
            var shut = before;
            foreach (int x in Ticks(1, () => { Shut(); shut = Now(); })) yield return x;
            if (before != shut || shut != Now()) continue;
            found += place.Floods - was;
            mostFound = Math.Max(mostFound, place.Floods - was);
        }
        Check(mostFound == 1 && found >= 8, $"food put in every store of {place.Site.Name} at once has the spaces they are in found one to a tick, not all together: at most {mostFound} floods in a tick, {found} in all");
        Check(most <= 6 && rooms > 2 * most, $"a door that moves has only the rooms it joins counted again: at most {most} floods for one, of {rooms} rooms remembered");
    }

    IEnumerable<int> TownRoom(ClosedRoom r)
    {
        Place place = r.Place;
        Town town = place.Memory.Town;
        // STAGING: the room shut, and the sleeper put back on their spot in it when someone in the doorway shoves them off it, out of the room.
        void Stay()
        {
            HoldShut(place);
            Vector3 spot = place.WorldOf(r.Stand, 0.05f);
            if (new Vector2(A.Body.WorldFeet.X - spot.X, A.Body.WorldFeet.Z - spot.Z).Length() > 0.4f) A.Body.PlaceOutside(spot.ToNumerics());
        }
        for (int i = 0; i < 240 && !r.Door.IsShut; i++) { HoldShut(place); yield return 0; }
        A.Body.PlaceOutside(place.WorldOf(r.Stand, 0.05f).ToNumerics());
        // (Kept well while the ground settles too, as in every tick after: the town's people shoot at a sleeper in their rooms.)
        foreach (int _ in _drive.UntilSettled()) foreach (int x in Ticks(1, Stay)) yield return x;
        foreach (int x in Ticks(60, Stay)) yield return x;
        double cap = A.Suit.Sim.OxygenCapacity;
        A.Suit.Vitals.Oxygen = cap * 0.5;
        foreach (int x in Ticks(60 * 5, Stay)) yield return x;
        Exposure e = A.Suit.Last.Exposure;
        RoomAir air = A.Suit.Air;
        bool free = Rules.Oxygen.FreelyBreathable(e.OxygenPercent, e.Toxic, Rules.Temperature.HardToBreathe(e.Temperature));
        double due = Refill(e) * 5, gained = A.Suit.Vitals.Oxygen - cap * 0.5;
        bool topped = due > 0 ? Math.Abs(gained - Math.Min(due, cap * 0.5)) < 0.05 * due + 1 : gained <= 0;
        Check(A.Suit.InSealedRoom && A.Suit.Room == RoomKind.Closed && air != null && e.OxygenPercent == air.Oxygen && (e.Volume == VolumeKind.Room) == free && topped,
            $"a closed room in {place.Site.Name} gives the sleeper its air: {e.OxygenPercent:F1}% (the room's {air?.Oxygen:F1}%), toxic {e.Toxic}, a room to breathe {e.Volume == VolumeKind.Room} where it is freely breathable ({free}), the suit topped up by its quality {topped} ({gained:F0} of {due:F0} due in 5 s; sealed room {A.Suit.InSealedRoom}, {A.Suit.Room})");

        // Food in the room keeps by the room's air, not the outside's (F36): the world held at about freezing out there (STAGING), its day
        // and night swing too, the shut room part way to comfortable, a bag of meat beside the sleeper and play run on fast.
        double shift = 0;
        void Freeze() => shift += A.Suit.World(A.Suit.Sim.Player.Position, A.Suit.Sim.Time).Temperature;
        Func<double, double> field = Z.FieldStandIn;
        Z.FieldStandIn = c => c - shift;
        const double Fast = 240;
        double shelf = Z.Data.Items.Item("meat").ShelfSeconds, want = 0, outside = 0, ran = 0;
        _game.ClockScale = Fast;
        foreach (int x in Ticks(120, () => { Stay(); Freeze(); })) yield return x;
        Slice.Items.Lootable bag = Z.Loot.Spill(GalHack.Items.Bill.Of(("meat", 10)), place.WorldOf(r.Beside, 0.05f), GalHack.Claims.Claim.Sleepers, A);
        double at = _game.Clock;
        foreach (int x in Ticks(300, () =>
                 {
                     Stay();
                     Freeze();
                     double dt = (_game.Clock - at) / shelf;
                     at = _game.Clock;
                     want += dt * Z.Data.Rules.Food.RateAt(A.Suit.Last.Exposure.Temperature);
                     outside += dt * Z.Data.Rules.Food.RateAt(A.Suit.World(A.Suit.Sim.Player.Position, A.Suit.Sim.Time).Temperature);
                     ran += dt;
                 })) yield return x;
        double spent = bag.Storage.SpentOf("meat"), roomRan = ran, roomWant = want, roomOut = outside;

        // Its door held open the food keeps by the outside's cold, and by the room's air again once it is shut.
        var doorAges = new List<(double Spent, double Want, double Outside, double Ran)>();
        foreach (bool ajar in new[] { true, false })
        {
            void Door()
            {
                Stay();
                Freeze();
                r.Door.Target = r.Door.Open = ajar ? 1f : 0f; // (nobody in the doorway keeps it from shutting)
            }
            foreach (int x in Ticks(ajar ? 60 : 120, Door)) yield return x; // (the door moved, the air settled to it)
            (want, outside, ran, at) = (0, 0, 0, _game.Clock);
            double from = bag.Storage.SpentOf("meat");
            foreach (int x in Ticks(100, () =>
                     {
                         Door();
                         double dt = (_game.Clock - at) / shelf;
                         at = _game.Clock;
                         want += dt * Z.Data.Rules.Food.RateAt(A.Suit.Last.Exposure.Temperature);
                         outside += dt * Z.Data.Rules.Food.RateAt(A.Suit.World(A.Suit.Sim.Player.Position, A.Suit.Sim.Time).Temperature);
                         ran += dt;
                     })) yield return x;
            doorAges.Add((bag.Storage.SpentOf("meat") - from, want, outside, ran));
        }
        (want, outside, ran) = (roomWant, roomOut, roomRan);
        _game.ClockScale = 1;
        Z.FieldStandIn = field;
        Check(ran > 0.3 && Math.Abs(spent - want) < 0.015 && want - outside > 0.1 * ran,
            $"food in a place's closed room ages by the room's air as the suit reads it, not the outside's: {spent:F3} of a shelf life in {ran:F3} run (want {want:F3}, the outside's {outside:F3})");
        var (openTo, shutTo) = (doorAges[0], doorAges[1]);
        Check(Math.Abs(openTo.Spent - openTo.Outside) < 0.01 && Math.Abs(shutTo.Spent - shutTo.Want) < 0.01 && shutTo.Spent > openTo.Spent + 0.05 * shutTo.Ran,
            $"the same room's door opened to the cold, its food ages by the outside's, and shut again by the room's: {openTo.Spent:F4} of a shelf life in {openTo.Ran:F3} run open (the outside's {openTo.Outside:F4}), then {shutTo.Spent:F4} in {shutTo.Ran:F3} shut (want {shutTo.Want:F4})");
        Z.FieldStandIn = c => c - shift;
        foreach (int x in Follows(r, bag)) yield return x;
        Z.FieldStandIn = field;
        bag.Storage.Remove("meat", 10);
        bag.Grid.Reconcile();
        if (!Z.Places.Standing.Contains(place)) (place, town) = (Z.Places.PlaceOf(place.Site), Z.Places.PlaceOf(place.Site).Memory.Town); // (put away and stood again)
        r = r with { Place = place, Door = DoorAt(place, r.Door) };
        A.Body.PlaceOutside(place.WorldOf(r.Stand, 0.05f).ToNumerics());
        foreach (int x in Ticks(60, Stay)) yield return x;
        air = A.Suit.Air;

        // A person of the town held in the same room, its air let down to none (STAGING), for longer than a held breath and more.
        Town.Person who = town.People.FirstOrDefault(p => !p.Dead && !p.Gone);
        if (who == null)
        {
            Fail($"set-up: a person of {place.Site.Name} to hold in its closed room ({town.People.Count} people, none alive)");
            yield break;
        }
        Vector3 pin = town.Local(place.WorldOf(r.Beside, 0.05f));
        float health = who.Health.Current;
        double least = double.MaxValue;
        foreach (int x in Ticks(60 * 25, () =>
                 {
                     Stay();
                     who.Pos = pin;
                     if (A.Suit.Air is { } held) held.Oxygen = 0;
                     least = Math.Min(least, A.Suit.Last.Exposure.OxygenPercent);
                 })) yield return x;
        Check(air != null && least == 0 && !who.Dead && who.Health.Current >= health,
            $"no town person suffocates in an airless room: held 25 s in {place.Site.Name}'s closed room at {least:F1}% oxygen, health {health:F0} to {who.Health.Current:F0}");
    }
}
