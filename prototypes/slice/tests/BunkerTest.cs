using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Music;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The sleepers' bunker as a structure like any other: every part of it one a player builds, its Life Support run by its own
/// generator off the fuel in its storage, from the first tick till the fuel and the charge are gone; and stood on another world,
/// everything in it stands there with it.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BunkerTest.tscn [-Extra '--seed=N','--type=K']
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
        foreach (int x in RunsOut()) yield return x;
        foreach (int x in Flown()) yield return x;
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
        GD.Print($"  (its draw {p.DrawMW * 1000:F1} kW; {p.FuelUnits:F0} units of fuel left; {p.SecondsLeft / 3600:F1} hours by its devices' draw, {(p.FuelUnits * p.Rules.FuelUnitMJ + p.ChargeMJ) / (p.DrawMW * 3600 + p.CapacityMJ * p.Rules.LeakPerHour):F1} with its bank's leak)");
    }

    /// <summary>Its fuel gone, the bank carries its Life Support; the bank empty, it stops.</summary>
    IEnumerable<int> RunsOut()
    {
        StructurePower p = Ruin.Power;
        GalHack.Items.Bill fuel = Unfuelled();
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        bool carried = Ruin.LifeSupport;
        p.ChargeMJ = 0.1; // STAGING: the last of the bank, hours on
        int lasted = 0;
        while (lasted < 60 * 60 && Ruin.LifeSupport) { lasted++; yield return 0; }
        Check(carried && lasted > 60 && !Ruin.LifeSupport && p.ChargeMJ < 1e-6,
            $"its fuel gone, its bank carries its Life Support; the bank run down, it stops ({lasted / 60f:F0} s off the last 0.1 MJ, {p.ChargeMJ:F3} MJ left, running {Ruin.LifeSupport})");
        Ruin.Storage.AddAll(fuel);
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
        foreach (int x in drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = Game.Zone;
        Quiet(Game);
        Ruin.SwitchMode(CoreMode.Flight);
        Handover.Move(home, moon, a.Body, Ruin, (a.Body.WorldFeet + Vector3.Up * 200f).ToNumerics(), Ruin.Body.Rotation, System.Numerics.Vector3.Zero);
        GD.Print($"  (SETUP SHORTCUT: the bunker switched to Flight and handed over from {home.Name} to {moon.Name} as it stands, with no flight between)");
        foreach (int x in drive.Harness.SetDown(Ruin, drive.Harness.Pad(a.Body.WorldFeet, 60f))) yield return x;
        Ruin.SwitchMode(CoreMode.Base);
        for (int i = 0; i < 600 && Ruin.Body.Motion != GalHack.Physics.Motion.Fixed; i++) yield return 0;
        Check(moon != home && Ruin.Zone == moon && Ruin.Body.Motion == GalHack.Physics.Motion.Fixed && Ruin.LifeSupport,
            $"the bunker stands on {moon.Name}, a base again, its Life Support running ({Ruin.Zone.Name}, {Ruin.Body.Motion}, {Ruin.LifeSupport})");

        a.Hurt(a.Suit.Sim.Data.Vitals.Health.Max * 3, SurvivalVitals.Model.DamageKind.Hit, null);
        for (int i = 0; i < 120 && !a.Suit.Dead; i++) yield return 0;
        bool died = a.Suit.Dead;
        foreach (int x in drive.Wait(60)) yield return x;
        foreach (int x in drive.Tap(Key.R)) yield return x;
        foreach (int x in drive.Wait(30)) yield return x;
        Vessel within = a.Body.Within(out Room room);
        Check(died && !a.Suit.Dead && pod.World == moon && a.Body.Zone == moon && a.Body.WorldFeet.DistanceTo(pod.Stand) < 0.3f && within == Ruin && room != null,
            $"killed on {moon.Name}, the sleeper wakes in their own pod there, in the bunker ({(died ? "died" : "never died")}, {(a.Suit.Dead ? "still dead" : "awake")} in {a.Body.Zone.Name}, {a.Body.WorldFeet.DistanceTo(pod.Stand):F2} m from their pod's stand; in {within?.Name ?? "no structure"}, {(room == null ? "no room" : $"a room of {room.Cells.Count} cells")})");
        Check(MusicScenes.Ground(Game).Place == MusicPlace.Bunker, $"and hears the bunker's music in it ({MusicScenes.Ground(Game).Place})");

        foreach (int x in drive.Tap(Key.F)) yield return x;
        foreach (int x in drive.Wait(40)) yield return x;
        foreach (int x in drive.WalkTo(pod.Front, 0.3f, 10f)) yield return x;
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
