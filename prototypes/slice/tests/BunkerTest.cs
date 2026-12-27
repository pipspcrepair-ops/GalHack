using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Items.Bridge;
using GalHack.Music;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The sleepers' bunker as a structure like any other: every part of it one a player builds, its Life Support run by its own
/// generator off the fuel in its storage, from the first tick till the fuel and the charge are gone; its air its three sealed rooms', behind
/// doors anyone opens by hand, powered or not; its rooms laid out so every part is got to and used by every size of body; its mound whole
/// over them but for its panels' pole, the panels charging its bank by day and sparing its fuel; and stood on another world, everything
/// in it stands there with it.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BunkerTest.tscn [-Extra '--seed=N','--type=K','--shots=DIR' (its pictures, in a window)]
/// </summary>
public partial class BunkerTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game Game => Play.Game;
    Vessel Ruin => Game.Bunker.Ruin;

    protected override IEnumerable<int> Scenario()
    {
        World = World.WithMoon().FirstOrDefault() ?? World; // (none rolled: the set-up miss, failed by name)
        foreach (int x in Waking()) yield return x;
        if (Pictures != null && LidOnly)
        {
            foreach (int x in LidShots()) yield return x;
            yield break;
        }
        if (Pictures != null)
        {
            foreach (int x in Shots()) yield return x;
            yield break;
        }
        foreach (int x in RunsOut()) yield return x;
        foreach (int x in Under()) yield return x;
        foreach (int x in Sunned()) yield return x;
        foreach (int x in Flown()) yield return x;
    }

    /// <summary>The bunker as drawn, its blocks, devices, pods and fittings: no two faces fight (ZFightTest's rule).</summary>
    void Fights()
    {
        // In its own frame: 8 km from the world's middle a float steps 1 mm, half of what a mark on a pane clears the least gap by.
        Transform3D stands = Ruin.Drawn.Transform;
        Ruin.Drawn.GlobalTransform = Transform3D.Identity;
        var scene = new CoplanarScene();
        Harness.DrawnAfresh(Ruin);
        scene.Gather(Ruin.Drawn, Vector3.Zero, Vector3.Zero);
        Ruin.Drawn.Transform = stands;
        bool Body(int face) => scene.Sources[scene.Faces[face].Source].StartsWith("Drawn/"); // (its dead sleepers' own limbs, 1 mm apart as they slump: the figure's, which ZFightTest finds here too)
        var pairs = scene.Fighting(CoplanarScene.Live(Game.Camera)).Where(p => !Body(p.P) || !Body(p.Q)).ToList();
        Check(scene.Faces.Count > 0 && pairs.Count == 0, $"no two of the {scene.Faces.Count} faces the bunker draws fight ({pairs.Count} pairs{string.Concat(Coplanar.BySource(scene.Faces, pairs, s => scene.Sources[s]).Take(5).Select(p => $"; {p.Item2} {p.Item1}"))})");
    }

    /// <summary>What the sleeper breathes, as their suit feels it.</summary>
    Exposure Breathed => Game.Suit.Last.Exposure;

    /// <summary>In a sealed room of the bunker's, breathing its air, full and warm.</summary>
    bool FullAndWarm => Game.Suit.InSealedRoom && Ruin.Air.Values.Contains(Game.Suit.Air)
        && Math.Abs(Breathed.Temperature - Game.Zone.Data.Rules.Climate.SealedRoomC) < 0.5 && Breathed.OxygenPercent > Game.Zone.Data.Rules.Climate.SealedRoomOxygen - 0.1;

    string Air() => $"{Breathed.Temperature:F1} °C, {Breathed.OxygenPercent:F1}% oxygen, {Breathed.Place}";

    /// <summary>F opens their pod, and the sleeper steps out to its front.</summary>
    IEnumerable<int> OutOf(CryoPod pod)
    {
        foreach (int x in Play.Drive.Tap(Key.F)) yield return x;
        foreach (int x in Play.Drive.Wait(40)) yield return x;
        foreach (int x in Play.Drive.WalkTo(pod.Front, 0.3f, 10f)) yield return x;
    }

    /// <summary>From the structure's first power tick, well before the sleeper wakes, to a full bank.</summary>
    IEnumerable<int> Waking()
    {
        int ticked = 0, dark = 0;
        foreach (int x in Begin())
        {
            if (Play?.Game.Bunker?.Ruin is { Power.DrawMW: > 0 } v)
            {
                ticked++;
                if (!v.LifeSupport) dark++;
            }
            yield return x;
        }
        Quiet(Game);
        Exposure world = Game.Suit.World(Game.Suit.Sim.Player.Position, Game.Suit.Sim.Time);
        Check(FullAndWarm && !BlockDoors.IsOpen(Ruin, Game.Bunker.DoorBlock), $"at the start, its door shut, its sleeper breathes its sealed room's air, full and warm ({Air()}; the world's {world.Temperature:F1} °C, {world.OxygenPercent:F1}%; rooms {Ruin.Rooms.Sealed.Count()} sealed, {Ruin.Rooms.Leaking.Count()} leaking)");
        var kept = Ruin.Air.Values.ToList();
        Check(Ruin.Rooms.Sealed.Count() == BuriedPlan.Rooms.Length && kept.Count == BuriedPlan.Rooms.Length && kept.All(a => Math.Abs(a.Temperature - Game.Zone.Data.Rules.Climate.SealedRoomC) < 0.5 && a.Oxygen > Game.Zone.Data.Rules.Climate.SealedRoomOxygen - 0.1),
            $"its doors shut, its {BuriedPlan.Rooms.Length} rooms are each sealed, the one Life Support keeping the air in each ({Ruin.Rooms.Sealed.Count()} sealed; {string.Join(", ", kept.Select(a => $"{a.Temperature:F1} °C {a.Oxygen:F1}%"))})");
        Laid();
        Bodies();
        Mounded();
        Lasts();
        Centred();
        Lit();
        Dusty();
        var items = Game.Zone.Data.Items;
        Structure s = Ruin.Structure;
        var parts = s.Blocks().GroupBy(b => s.TypeOf(b.block).Id).ToDictionary(g => g.Key, g => g.First().block);
        var unbuildable = parts.Where(p => BuildingBridge.ItemOf(items, s, p.Value) == null || BuildingBridge.BillOf(items, s, p.Value).IsEmpty).Select(p => p.Key).ToList();
        Check(unbuildable.Count == 0 && parts.Count > 1, $"every part of the bunker is a block or device a player builds, with its item and its bill ({string.Join(", ", parts.Keys)}{(unbuildable.Count == 0 ? "" : $"; not buildable: {string.Join(", ", unbuildable)}")})");
        Check(ticked > 0 && dark == 0, $"its Life Support runs from its first tick, nothing charged by hand ({dark} of {ticked} ticks without it by the time the sleeper stands)");

        StructurePower p = Ruin.Power;
        double had = Game.Zone.Data.Rules.Materials.StartFuel.Sum(f => f.Value * (double)items.Item(f.Key).FuelUnits);
        for (int i = 0; i < 60 * 30 && !p.GeneratorsPaused; i++) yield return 0;
        double burnt = (had - p.FuelUnits) * p.Rules.FuelUnitMJ, own = s.Catalogue.CoreType.Charge;
        Check(p.CapacityMJ > own && p.ChargeMJ > p.CapacityMJ * 0.99 && burnt >= p.ChargeMJ,
            $"its generator burns its fuel and charges its capacitor: {p.ChargeMJ:F1} of {p.CapacityMJ:F1} MJ (its core's own {own:F1}) off {burnt:F1} MJ of fuel");
        Fights();
        GD.Print($"  (its draw {p.DrawMW * 1000:F1} kW; {p.FuelUnits:F0} units of fuel left; {p.SecondsLeft / 3600:F1} hours by its devices' draw, {(p.FuelUnits * p.Rules.FuelUnitMJ + p.ChargeMJ) / (p.DrawMW * 3600 + p.CapacityMJ * p.Rules.LeakPerHour):F1} with its bank's leak)");
    }

    /// <summary>
    /// On a world staged cold and all but airless: its door open, its field holds its air while it has power. By night, its fuel gone, the bank
    /// carries its Life Support; the bank empty, it stops, and behind its shut door its air runs down to the outside's. Its door opens
    /// all the same, and lets the outside in.
    /// </summary>
    IEnumerable<int> RunsOut()
    {
        Driver drive = Play.Drive;
        CryoPod pod = Game.PodOf(Game.Local);
        Int3 door = Game.Bunker.DoorBlock;
        var climate = Game.Zone.Data.Rules.Climate;
        Vector3 byDoor = Game.Bunker.BeforeDoor;
        var cold = new Exposure(-60, 2, 0, null, "Staged", double.PositiveInfinity);
        Game.Zone.SpaceStandIn = (_, _) => cold;
        GD.Print($"  (STAGING: the world's own air stood in for by {cold.Temperature} °C and {cold.OxygenPercent}% oxygen)");
        foreach (int x in OutOf(pod)) yield return x;
        foreach (int x in Walked()) yield return x;
        foreach (int x in Doors()) yield return x;
        foreach (int x in drive.WalkTo(byDoor, 0.2f, 10f)) yield return x;
        foreach (int x in drive.Wait(120)) yield return x;
        Check(BlockDoors.IsOpen(Ruin, door) && Ruin.Powered && FullAndWarm, $"its door open and its power on, the door's field holds its air ({(BlockDoors.IsOpen(Ruin, door) ? "open" : "shut")}; {Air()})");
        foreach (int x in drive.WalkTo(pod.Front, 0.3f, 10f)) yield return x;

        StructurePower p = Ruin.Power;
        Night();
        GalHack.Items.Bill fuel = Unfuelled();
        foreach (int x in drive.Wait(10)) yield return x;
        bool carried = Ruin.LifeSupport;
        p.ChargeMJ = 0.1; // STAGING: the last of the bank, hours on
        int lasted = 0;
        while (lasted < 60 * 60 && Ruin.LifeSupport) { Night(); lasted++; yield return 0; }
        Check(carried && lasted > 60 && !Ruin.LifeSupport && p.ChargeMJ < 1e-6,
            $"its fuel gone, its bank carries its Life Support; the bank run down, it stops ({lasted / 60f:F0} s off the last 0.1 MJ, {p.ChargeMJ:F3} MJ left, running {Ruin.LifeSupport})");

        Game.ClockScale = 8; // STAGING: rooms' air at 8 times play speed
        for (double from = Game.Clock; Game.Clock - from < climate.RoomHoldSeconds + climate.RoomDriftSeconds * 3;) { Keep(); Night(); yield return 0; }
        Game.ClockScale = 1;
        Check(!BlockDoors.IsOpen(Ruin, door) && Game.Suit.InSealedRoom && Breathed.Temperature < cold.Temperature + 10 && Breathed.OxygenPercent < cold.OxygenPercent + 3,
            $"its Life Support stopped and its door shut, its air runs down to the outside's ({Air()})");
        foreach (int x in drive.WalkTo(byDoor, 0.2f, 10f)) { Keep(); Night(); yield return x; }
        foreach (int x in drive.Wait(60)) { Keep(); Night(); yield return x; }
        Check(BlockDoors.IsOpen(Ruin, door) && !Game.Suit.InSealedRoom && Breathed.Temperature == cold.Temperature && Breathed.OxygenPercent == cold.OxygenPercent,
            $"its door open with no power, it is the outside's air ({(BlockDoors.IsOpen(Ruin, door) ? "open" : "shut")}; {Air()})");
        foreach (int x in Doors(() => { Keep(); Night(); })) yield return x;
        Lit();
        Game.Zone.SpaceStandIn = null;
        Ruin.Storage.AddAll(fuel);
    }

    /// <summary>STAGING: the sleeper kept whole while the bunker's air is what is tested.</summary>
    void Keep()
    {
        Game.Suit.Vitals.Health = Game.Suit.Sim.Data.Vitals.Health.Max;
        Game.Suit.Vitals.Normalise();
        Game.Suit.Vitals.Oxygen = Game.Suit.Sim.OxygenCapacity;
    }

    /// <summary>
    /// The bunker on another world: its sleeper flies to the nearest moon in a ship, and the bunker, switched to Flight, is handed over
    /// to it as a crossing hands a vessel over and set down (its own lift-off is LiftOffTest's, a crossing OrbitTest's). Dying there,
    /// they wake in their own pod, in it.
    /// </summary>
    IEnumerable<int> Flown()
    {
        Driver drive = Play.Drive;
        Sleeper a = Game.Local;
        CryoPod pod = Game.PodOf(a);
        SurfaceZone home = Ruin.Zone;
        var drawn = Ruin.Drawn.FindChildren("*", nameof(Node3D), true, false).Cast<Node3D>().Prepend(Ruin.Drawn).Where(n => n.Visible).ToList();
        foreach (int x in drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = Game.Zone;
        Quiet(Game);
        Game.FreePower = false; // (the ship's set-up, done with: the bunker's generator burns its own fuel)
        Ruin.SwitchMode(CoreMode.Flight);
        Handover.Move(home, moon, a.Body, Ruin, (a.Body.WorldFeet + Vector3.Up * 200f).ToNumerics(), Ruin.Body.InParentRotation, System.Numerics.Vector3.Zero);
        GD.Print($"  (SETUP SHORTCUT: the bunker switched to Flight and handed over from {home.Name} to {moon.Name} as it stands, with no flight between)");
        // A crossing takes only what is in view: the bunker, taken here from a world hidden as its sleeper left it, is drawn again as it was.
        foreach (Node3D n in drawn.Where(IsInstanceValid)) n.Visible = true;
        foreach (int x in drive.Harness.SetDown(Ruin, Play.FlatSpot(a.Body.WorldFeet, 60f, span: 18f))) yield return x;
        Ruin.SwitchMode(CoreMode.Base);
        for (int i = 0; i < 600 && Ruin.Body.Motion != GalHack.Physics.Motion.Fixed; i++) yield return 0;
        Check(moon != home && Ruin.Zone == moon && Ruin.Body.Motion == GalHack.Physics.Motion.Fixed && Ruin.LifeSupport,
            $"the bunker stands on {moon.Name}, a base again, its Life Support running ({Ruin.Zone.Name}, {Ruin.Body.Motion}, {Ruin.LifeSupport})");

        Harness.Gathered(Game); // (switched to Flight, handed over and switched back)
        foreach (int x in Sunned($"on {moon.Name}: ")) yield return x;
        Lit($"on {moon.Name}: ");

        a.Hurt(a.Suit.Sim.Data.Vitals.Health.Max * 3, DamageKind.Hit, null);
        for (int i = 0; i < 120 && !a.Suit.Dead; i++) yield return 0;
        bool died = a.Suit.Dead;
        foreach (int x in drive.Wait(60)) yield return x;
        foreach (int x in drive.Tap(Key.R)) yield return x;
        foreach (int x in drive.Wait(30)) yield return x;
        Vessel within = a.Body.Within(out Room room);
        Check(died && !a.Suit.Dead && pod.World == moon && a.Body.Zone == moon && a.Body.WorldFeet.DistanceTo(pod.Stand) < 0.3f && within == Ruin && room != null,
            $"killed on {moon.Name}, the sleeper wakes in their own pod there, in the bunker ({(died ? "died" : "never died")}, {(a.Suit.Dead ? "still dead" : "awake")} in {a.Body.Zone.Name}, {a.Body.WorldFeet.DistanceTo(pod.Stand):F2} m from their pod's stand; in {within?.Name ?? "no structure"}, {(room == null ? "no room" : $"a room of {room.Cells.Count} cells")})");
        Check(MusicScenes.Ground(Game).Place == MusicPlace.Bunker, $"and hears the bunker's music in it ({MusicScenes.Ground(Game).Place})");

        Exposure world = Game.Suit.World(Game.Suit.Sim.Player.Position, Game.Suit.Sim.Time);
        Check(FullAndWarm, $"and breathes the bunker's air, its door shut ({Air()}; {moon.Name}'s {world.Temperature:F1} °C, {world.OxygenPercent:F1}%)");

        foreach (int x in OutOf(pod)) yield return x;
        foreach (int x in Play.OpenLocker(pod)) yield return x;
        Int3 at = Bunker.LockerOf(pod);
        Check(Game.Opened != null && Game.Opened.Grid == Ruin.Hold(at)?.Grid && Ruin.OwnerOf(at) == a.Id, $"out of the pod, E opens their own locker there ({(Game.Opened == null ? "nothing opened" : Game.Opened.Grid == Ruin.Hold(at)?.Grid ? "theirs" : "something else")})");
        foreach (int x in Play.CloseMenu()) yield return x;
    }

    /// <summary>SET-UP: the fuel taken out of its storage, and out of its generator.</summary>
    GalHack.Items.Bill Unfuelled()
    {
        var out_ = new GalHack.Items.Bill();
        foreach (var f in Ruin.Power.Rules.Fuels)
            if (Ruin.Storage.Count(f.Id) is > 0 and int n) out_.Add(f.Id, Ruin.Storage.Remove(f.Id, n));
        Ruin.Power.BurningUnits = 0;
        return out_;
    }
}
