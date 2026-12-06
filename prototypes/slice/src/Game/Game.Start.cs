using System;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Start;
using Slice.Ui;
using SurvivalVitals.Model;
using Survivor = Slice.Player.Survivor;
using Progress = Slice.Items.Progress;
using N = System.Numerics;

namespace Slice.Game;

/// <summary>
/// The start of a game, kept apart from the rest so it can be swapped: the sleeper wakes in the
/// one working cryopod of a bunker buried at the start site, gets up (F opens the pod), takes the
/// starting kit from the locker and climbs the stairwell out to the surface.
/// </summary>
public partial class Game
{
    /// <summary>The bunker the game starts in.</summary>
    public Bunker Bunker { get; private set; }

    /// <summary>Where the start site's stairs come out on the ground (the start, for anything that needs one).</summary>
    public Vector3 Start => Bunker?.Outside ?? (Zone.IsBuilt ? Zone.LandingSite : Vector3.Zero);

    Bunker.Site? _site;

    /// <summary>Before any ground streams in: the bunker's site on this world, near the generator's landing site. Its way out is where the world centres.</summary>
    Vector3? PickStart()
    {
        _site = Bunker.FindSite(Zone, Bunker.TemperateNear(Zone, Zone.LandingSite), out int tried);
        if (_site is not Bunker.Site site) return null;
        Bunker.Reserve(Zone, site);
        Vector3 exit = Bunker.ExitOf(site);
        GD.Print($"start site: {World}; {site.FromLanding:F0} m from the landing site, {site.Steps} steps up to {exit.Y:F0} m ({Zone.AirAt(exit + Vector3.Up * Survivor.EyeHeight).Oxygen:F1}% oxygen){(site.Landmark is Vector3 l ? $", facing {site.Poi?.Name} {l.DistanceTo(exit):F0} m off" : "")}; {tried} of {Bunker.Budget} candidates tried");
        return Bunker.ExitOf(site);
    }

    /// <summary>Creative: every player weapon (guns and the rest) and the ammo each mode takes, in the locker.</summary>
    void StockArmoury(SharedStorage locker)
    {
        ItemCatalogue items = Zone.Data.Items;
        foreach (GalHack.Arms.WeaponDef def in Zone.Data.Arms.All)
        {
            if (items.Has(def.Item)) locker.Add(def.Item, def.Ammo == def.Item ? 20 : 1); // a mine is its own ammo
            foreach (GalHack.Arms.WeaponDef d in System.Linq.Enumerable.Prepend(def.Modes, def))
                if (d.Ammo != "" && d.Ammo != def.Item && items.Has(d.Ammo) && locker.Count(d.Ammo) == 0) locker.Add(d.Ammo, 20);
        }
    }

    /// <summary>The sleeper in their cryopod, the kit in the locker, the bunker their respawn point.</summary>
    void WakeInBunker()
    {
        if (_site is not Bunker.Site site) throw new InvalidOperationException($"no start site for a bunker on {World} ({Zone.Planet.Pois.Count} places on the planet: {string.Join(", ", System.Linq.Enumerable.Select(Zone.Planet.Pois, q => $"{q.Name} {q.State} {new Vector2(q.Origin.X - Zone.LandingSite.X, q.Origin.Z - Zone.LandingSite.Z).Length():F0} m off, {q.Siting}"))})");
        Bunker = Bunker.Dig(Zone, site);
        Zone.Wildlife.SetBunker(Bunker);
        foreach (var (id, n) in Zone.Data.Rules.Materials.StartKit) Bunker.MineLocker.Loot.Storage.Add(id, n);
        if (Mode == GameMode.Creative) StockArmoury(Bunker.MineLocker.Loot.Storage);
        Bunker.MineLocker.Loot.Grid.Reconcile();

        Local = AddSleeper(Zone, Bunker.CryoStand);
        Vector3 outward = Bunker.CryoFront - Bunker.CryoStand;
        Local.Body.Yaw = MathF.Atan2(-outward.X, -outward.Z);
        N.Vector3 front = Bunker.CryoFront.ToNumerics();
        Suit suit = Local.Suit;
        suit.Sim.RespawnPoints.Add(new RespawnPoint
        {
            Id = "bunker", Name = "Cryo bunker", Kind = RespawnKind.SurvivalTent,
            Position = new Pos(front.X, front.Y, front.Z), Stand = new Pos(front.X, front.Y, front.Z),
        });
        // The survival kit's "escape pod" rations are the locker's.
        suit.Sim.Pods[0].Position = new Pos(front.X, front.Y, front.Z);
        if (SkipIntro) Bunker.Mine.OpenLid();
    }

    /// <summary>
    /// A sleeper woken in a world at a point (ARCHITECTURE.md rule 4): their body (<see cref="Survivor.Spawn"/>, set outside there), their
    /// suit, a pack holding the starting toolbar, and their progress; seen by the world's creatures (registered with its wildlife here,
    /// as the one player was: T2.4 moves it into the world's Attach). Every sleeper is made here, the local one too.
    /// </summary>
    public Sleeper AddSleeper(SurfaceZone world, Vector3 at)
    {
        GameData data = world.Data;
        Survivor body = Survivor.Spawn(world, at.ToNumerics());
        body.Bikes = Bikes;
        var suit = new Suit(world, data.Survival(), (int)world.Spec.Seed)
        {
            Sheltered = () => Bunker.Inside(body.WorldFeet, body.Zone),
            ClosedPlace = feet => Places.PlaceAt(feet) is Slice.Places.Place p && p.Ready && p.Closed(feet) ? p : null,
            InPlace = feet => Places.PlaceAt(feet),
            UnderCover = () => UnderCover(body),
        };
        var pack = new PlayerInventory(data.Items);
        for (int i = 0; i < data.Rules.Materials.Toolbar.Count && i < PlayerInventory.ToolbarSlots; i++)
        {
            pack.Storage.Add(data.Rules.Materials.Toolbar[i], 1);
            pack.Grid[i].Item = data.Rules.Materials.Toolbar[i];
            pack.Grid[i].Count = 1;
        }
        pack.Grid.Reconcile();
        var sleeper = new Sleeper(body, suit, pack, new Progress(data.Progress, data.Items, data.Catalogue, Settings.Rules), Sheltered);
        _sleepers.Add(sleeper);
        world.Wildlife.AddSleeper(sleeper.Target);
        return sleeper;
    }

    /// <summary>The longest the loading screen holds the world for what is drawn round the start, seconds (the world doesn't tick meanwhile).</summary>
    const double MostWait = 30;
    System.Diagnostics.Stopwatch _waiting;

    /// <summary>Tests: how long the loading screen held the world, once its solids were in, for the places, the roads' tiles and orbit, seconds.</summary>
    public double WaitedPlaces, WaitedInfra, WaitedOrbit;

    /// <summary>Whether everything that stands round the start is drawn: a place's blocks, the roads' ruins, wrecks and bridges.</summary>
    public bool WorldStanding => Zone.Pois.Built && Zone.Infra.Planned && Zone.Infra.Built;

    /// <summary>
    /// Playing once every streamed solid round the start is live (the ground, its trees and rocks, the roads' ruins: T1.11, on the
    /// world's ticks, so a number of ticks the seed sets), and then what is only drawn round it stands (places, the roads' tiles, orbit):
    /// nothing appears after you've come up the stairs. While the drawing is awaited the world is held, not ticking (<see cref="Surface.SurfaceZone.HoldForDrawing"/>),
    /// so play starts on the same tick on every machine and the wait is only the loading screen's.
    /// </summary>
    void Waking()
    {
        if (Local == null || !Zone.Streamer.ReadyAround(Local.Body.WorldFeet, 1, needCollision: true) || Zone.Streamer.Arrivals.Pending > 0) return;
        _waiting ??= System.Diagnostics.Stopwatch.StartNew();
        Zone.Infra.Hurry = !WorldStanding;
        bool orbit = Spaceflight.LoadOrbit();
        double tick = 1.0 / Engine.PhysicsTicksPerSecond;
        if (!Zone.Pois.Built) WaitedPlaces += tick;
        if (!(Zone.Infra.Planned && Zone.Infra.Built)) WaitedInfra += tick;
        if (!orbit) WaitedOrbit += tick;
        bool waiting = (Zone.Infra.Hurry || !orbit) && _waiting.Elapsed.TotalSeconds < MostWait;
        Zone.HoldForDrawing(waiting);
        if (waiting) return;
        Zone.Infra.Hurry = false;
        Spaceflight.ChartStartPlace(); // on the compass and the map with the bunker, from the first moment
        Zone.Planet.Context.Load.End();   // the rest of the places are built from here on, nearest first (PoiBuilds)
        Phase = Phase.Playing;
        Woke?.Invoke();
    }

    /// <summary>F in the cryopod: its lid swings open.</summary>
    bool OpenCryopod()
    {
        if (Bunker?.Mine is not CryoPod pod || pod.Open) return false;
        if (Local.Body.WorldFeet.DistanceTo(Bunker.CryoStand) > 1.5f) return false;
        pod.OpenLid();
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Ping, Bunker.CryoStand + Vector3.Up * 1.5f, 0.6f, -10f);
        return true;
    }

    /// <summary>Back in the bunker after dying: out of the cryopod, standing.</summary>
    void WakeAgain()
    {
        Local.Body.PlaceOutside(Bunker.CryoFront.ToNumerics());
        Vector3 outward = Bunker.CryoFront - Bunker.CryoStand;
        Local.Body.Yaw = MathF.Atan2(-outward.X, -outward.Z);
    }

    /// <summary>The sleeper is awake and can move (fires once).</summary>
    public event Action Woke;
}
