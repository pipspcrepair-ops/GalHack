using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Start;
using Slice.Ui;
using Slice.Vessels;
using SurvivalVitals.Model;
using Survivor = Slice.Player.Survivor;
using Progress = Slice.Items.Progress;

namespace Slice.Game;

/// <summary>
/// The start of a game, kept apart from the rest so it can be swapped: each sleeper wakes in their own
/// cryopod of a bunker buried at the start site, gets up (F opens the pod), takes the starting kit from
/// their locker and climbs the stairwell out to the surface.
/// </summary>
public partial class Game
{
    /// <summary>The bunker the game starts in.</summary>
    public Bunker Bunker { get; private set; }

    /// <summary>Where the start site's stairs come out on the ground (the start, for anything that needs one).</summary>
    public Vector3 Start => Bunker?.Outside ?? (Zone.IsBuilt ? Zone.LandingSite : Vector3.Zero);

    /// <summary>
    /// Before anything lives there: the bunker set down at its world's start site (the start's want, sleeper_bunker, sited by its
    /// family's rule as the world was built), its way out where the world centres.
    /// </summary>
    void SetDownBunker()
    {
        PlanetSurface.Poi.PoiSite site = Zone.StartSite ?? throw new InvalidOperationException($"no {PlanetSurface.Skies.Requirements.Bunker.Family} on {World}: its set never wanted one");
        Bunker = Bunker.SetDown(Zone, site);
        PlanetSurface.Poi.BuriedPlan plan = site.Buried;
        Vector3 exit = Bunker.Outside;
        GD.Print($"start site: {World}; {plan.FromLanding:F0} m from the landing site, {plan.Steps} steps up to {exit.Y:F0} m ({Zone.AirAt(exit + Vector3.Up * Survivor.EyeHeight).Oxygen:F1}% oxygen){(Bunker.Landmark is Vector3 l ? $", facing {Bunker.Poi?.Name} {l.DistanceTo(exit):F0} m off" : "")}; sited in {plan.SitingMs:F0} ms");
    }

    /// <summary>Creative: every player weapon (guns and the rest) and the ammo each mode takes, in the locker.</summary>
    void StockArmoury(Bill kit)
    {
        ItemCatalogue items = Zone.Data.Items;
        foreach (GalHack.Arms.WeaponDef def in Zone.Data.Arms.All)
        {
            if (items.Has(def.Item)) kit.Add(def.Item, def.Ammo == def.Item ? 20 : 1); // a mine is its own ammo
            foreach (GalHack.Arms.WeaponDef d in System.Linq.Enumerable.Prepend(def.Modes, def))
                if (d.Ammo != "" && d.Ammo != def.Item && items.Has(d.Ammo) && kit[d.Ammo] == 0) kit.Add(d.Ammo, 20);
        }
    }

    /// <summary>The local sleeper in their cryopod.</summary>
    void WakeInBunker()
    {
        Local = AddSleeper();
        if (SkipIntro) PodOf(Local).OpenLid();
    }

    /// <summary>
    /// A sleeper woken (ARCHITECTURE.md rule 4) in the bunker's next cryopod (<see cref="Bunker.NextPod"/>), which comes alive for them
    /// and is their start pod: their body (<see cref="Survivor.Spawn"/>) standing in it, facing out; their suit, a pack holding the
    /// starting toolbar, and their progress; their pod's locker (<see cref="Bunker.LockerOf"/>) theirs, holding the starting kit; seen by
    /// the world's creatures. Every sleeper is made here, the local one too; past four it fails loudly.
    /// </summary>
    public Sleeper AddSleeper()
    {
        CryoPod pod = Bunker.NextPod();
        SurfaceZone world = pod.World;
        GameData data = world.Data;
        Sleeper sleeper = null;
        var suit = new Suit(data.Survival(), (int)world.Spec.Seed)
        {
            Sheltered = () => Bunker.Inside(sleeper.Body.WorldFeet, sleeper.Body.Zone),
            PlaceAir = feet => sleeper.Body.Zone.Places.PlaceAt(feet) is Slice.Places.Place { Ready: true } p ? p.AirAt(feet) : null,
            UnderCover = () => UnderCover(sleeper.Body),
        };
        var pack = new PlayerInventory(data.Items);
        for (int i = 0; i < data.Rules.Materials.Toolbar.Count && i < PlayerInventory.ToolbarSlots; i++)
        {
            pack.Storage.Add(data.Rules.Materials.Toolbar[i], 1);
            pack.Grid[i].Item = data.Rules.Materials.Toolbar[i];
            pack.Grid[i].Count = 1;
        }
        pack.Grid.Reconcile();
        sleeper = new Sleeper(NewBody(world, pod), suit, pack, new Progress(data.Progress, data.Items, data.Catalogue, Settings.Rules), new RespawnChoices(pod.Id), Sheltered) { Id = Worlds.Made(world), Number = pod.Slot + 1, Spread = Rng.For((ulong)world.Spec.Seed, "spread", _sleepers.Count) };
        _sleepers.Add(sleeper);

        var kit = new Bill();
        foreach (var (id, n) in data.Rules.Materials.StartKit) kit.Add(id, n);
        if (Mode == GameMode.Creative) StockArmoury(kit);
        Bunker.Ruin.Own(Bunker.LockerOf(pod), sleeper.Id);
        Bunker.Ruin.Stow(Bunker.LockerOf(pod), kit, sleeper.Id);
        pod.Wake(sleeper);
        return sleeper;
    }

    /// <summary>A sleeper's body as a pod holds it, and as the world's placement sets it down.</summary>
    static readonly GalHack.Physics.StuckShape BodyShape = new(Survivor.Height, Survivor.Radius);

    /// <summary>
    /// A new body for a sleeper, standing in a pod as the pod stands (its up the pod's, <see cref="CryoPod.Up"/>) and facing out of it,
    /// waking or waking again; the pod must take it (<see cref="CryoPod.Take"/>, which sets out what lies loose in its stand first): a pod
    /// that can't hold a body refuses it, loudly, as a seat does, and nobody wakes anywhere else. It wakes on the pod's structure as
    /// anyone stands on it (<see cref="Survivor.StandOn"/>), and from its first step its up is its gravity's, as any body's on a deck
    /// (CharacterBinding.Move): aboard a ship whose core's gravity holds, the ship's own, so it walks out as the pod stands and rights
    /// itself to the world's as it steps off the ship (Riding.LeaveCabin); on a wreck, a base or a ship without its gravity, the world's.
    /// </summary>
    Survivor NewBody(SurfaceZone world, CryoPod pod)
    {
        Vector3 feet = pod.Take(_sleepers, BodyShape) ? pod.Stand
            : throw new InvalidOperationException($"{pod.Name}: its stand can't hold a body (something fixed stands in it, or a sleeper is in or before it); nobody wakes in it");
        Survivor body = Survivor.Spawn(world, feet.ToNumerics());
        body.StandOn(pod.Vessel, feet.ToNumerics(), pod.Up.ToNumerics());
        Vector3 outward = pod.Front - pod.Stand;
        body.Yaw = MathF.Atan2(-outward.X, -outward.Z);
        return body;
    }

    /// <summary>
    /// The number a locker's marks show for its owner (<see cref="Vessel.OwnerOf"/>): a sleeper's own (<see cref="Sleeper.Number"/>), a
    /// start pod's slot's while it is held for that pod's sleeper, none (0) for nobody's.
    /// </summary>
    public int NumberOf(ulong owner) =>
        owner == 0 ? 0 : _sleepers.FirstOrDefault(s => s.Id == owner)?.Number ?? (Pod(new PodId(owner)) is { Slot: >= 0 } pod ? pod.Slot + 1 : 0);

    /// <summary>A pod by its ID, on whatever structure holds its block, from the worlds in play (ARCHITECTURE.md 2: a world out of play gives back "not here", null).</summary>
    public CryoPod Pod(PodId id) => Worlds.AllZones().SelectMany(z => z.Pods).FirstOrDefault(p => p.Id == id);

    /// <summary>A sleeper's start pod.</summary>
    public CryoPod PodOf(Sleeper s) => Pod(s.Respawn.Start);

    /// <summary>
    /// A sleeper's respawn choices in this star system, best first (DESIGN.md 8, "Death and respawn"): the pod they flagged as home,
    /// while it works, on whatever structure holds it (PLANNING, 15 Dec: a home survives anything short of its pod's own removal or
    /// destruction, so its section cut away, a wreck nobody holds, is still home); then the pods they hold, by the claim (every working
    /// pod on a structure of the Sleepers'), but other sleepers' start pods, nearest first, those on the world they are in before the
    /// rest; then their own start pod. A pod in another star's system is none of them until jumps carry every sleeper (T2.8a).
    /// </summary>
    public IEnumerable<CryoPod> Choices(Sleeper s)
    {
        SurfaceZone at = s.Body.Zone;
        Vector3 feet = s.Body.WorldFeet;
        var system = Worlds.SystemOf(at);
        List<CryoPod> held = Worlds.AllZones().Where(z => Worlds.SystemOf(z) == system).SelectMany(z => z.Vessels)
            .Where(v => v.IsPlayers).SelectMany(v => v.Pods.Values).Where(p => p.Alive).ToList();
        var starts = _sleepers.Select(o => o.Respawn.Start).ToHashSet();
        if (s.Respawn.Home is PodId h && Pod(h) is { Alive: true } home && Worlds.SystemOf(home.World) == system) yield return home;
        foreach (CryoPod p in held.Where(p => !starts.Contains(p.Id) && p.Id != s.Respawn.Home)
                     .OrderBy(p => p.World == at ? at.NearestCopy(p.Stand, feet).DistanceTo(feet) : float.MaxValue))
            yield return p;
        if (held.Find(p => p.Id == s.Respawn.Start) is CryoPod start && start.Id != s.Respawn.Home) yield return start;
    }

    /// <summary>
    /// A sleeper flags a pod as home, in their record (the one Home flag, owner 4 Dec: the structure holding it is Home), or with none
    /// clears it. Only a working pod they hold can be home: false, and nothing changed, otherwise.
    /// </summary>
    public bool SetHome(Sleeper s, CryoPod pod)
    {
        if (pod == null) s.Respawn.ClearHome();
        else if (pod.Alive && pod.Vessel.IsPlayers) s.Respawn.FlagHome(pod.Id, Clock);
        else return false;
        return true;
    }

    /// <summary>
    /// Home (owner, 4 Dec: "One Home flag"): the structure holding the home pod most recently flagged by any sleeper (ARCHITECTURE.md
    /// 4c), of those in play; null with none. Auto-transmit sends there.
    /// </summary>
    public Vessel Home => _sleepers.Where(s => s.Respawn.Home != null).OrderByDescending(s => s.Respawn.HomeSetAt)
        .Select(s => Pod(s.Respawn.Home.Value)?.Vessel).FirstOrDefault(v => v != null);

    /// <summary>
    /// A pod let go by its structure (<see cref="Vessel.Pods"/>): freed, and any sleeper's home on it cleared, unless its block stands on
    /// another structure in play (cut away with its section: moved, not freed). Only the pod's own removal or destruction frees it.
    /// </summary>
    internal void PodFreed(PodId id)
    {
        if (Pod(id) != null) return;
        foreach (Sleeper s in _sleepers) s.Respawn.Forget(id);
    }

    /// <summary>The longest the loading screen holds the world for what is drawn round the start, seconds (the world doesn't tick meanwhile).</summary>
    const double MostWait = 30;
    System.Diagnostics.Stopwatch _streaming, _waiting;

    /// <summary>Tests: how long the loading screen held the world, once its solids were in, for the places, the roads' tiles and orbit, seconds.</summary>
    public double WaitedPlaces, WaitedInfra, WaitedOrbit;

    /// <summary>Whether everything that stands round the start is drawn: a place's blocks, the roads' ruins, wrecks and bridges.</summary>
    public bool WorldStanding => Zone.Pois.Built && Zone.Infra.Planned && Zone.Infra.Built;

    /// <summary>
    /// Playing once every streamed solid round the start is live (the ground, its trees and rocks, the roads' ruins: T1.11, on the
    /// world's ticks, so a number of ticks the seed sets), and then what is only drawn round it stands (places, the roads' tiles, orbit):
    /// nothing appears after you've come up the stairs. While the drawing is awaited the world is held, prepared, not ticking (<see cref="Holding"/>),
    /// so play starts on the same tick on every machine and the wait is only the loading screen's.
    /// </summary>
    void Waking()
    {
        _streaming ??= System.Diagnostics.Stopwatch.StartNew();
        if (Local == null || !Zone.Streamer.ReadyAround(Local.Body.WorldFeet, 1, needCollision: true) || Zone.Streamer.Arrivals.Pending > 0) return;
        if (_waiting == null) Zone.Planet.Context.Times.Add("waking: the solids round the start", _streaming.Elapsed.TotalMilliseconds);
        _waiting ??= System.Diagnostics.Stopwatch.StartNew();
        Zone.Infra.Hurry = !WorldStanding;
        bool orbit = Spaceflight.LoadOrbit();
        double tick = 1.0 / Engine.PhysicsTicksPerSecond;
        if (!Zone.Pois.Built) WaitedPlaces += tick;
        if (!(Zone.Infra.Planned && Zone.Infra.Built)) WaitedInfra += tick;
        if (!orbit) WaitedOrbit += tick;
        bool waiting = (Zone.Infra.Hurry || !orbit) && _waiting.Elapsed.TotalSeconds < MostWait;
        Holding = waiting;
        if (waiting) return;
        Zone.Infra.Hurry = false;
        Zone.Streamer.Arrivals.Loading = false;
        Zone.Planet.Context.Times.Add("waking: what is drawn round the start", _waiting.Elapsed.TotalMilliseconds);
        Spaceflight.ChartStartPlace(); // on the compass and the map with the bunker, from the first moment
        Zone.Planet.Context.Load.End();   // the rest of the places are built from here on, nearest first (PoiBuilds)
        Phase = Phase.Playing;
        Woke?.Invoke();
    }

    /// <summary>
    /// The cryopod a sleeper stands in, if its lid is theirs to open (alive and shut), else null: the pod whose stand is nearest their
    /// feet, within reach of it. The pods stand a cell (1 m) apart, inside that reach, so the nearest decides, never the first in the row.
    /// </summary>
    CryoPod ShutPodAround(Sleeper s)
    {
        Vector3 feet = s.Body.WorldFeet;
        CryoPod pod = s.Body.Zone.Pods.MinBy(p => feet.DistanceTo(p.Stand));
        return pod is { Alive: true, Open: false } && feet.DistanceTo(pod.Stand) <= 1.5f ? pod : null;
    }

    /// <summary>F in a cryopod: its lid slides round behind its side.</summary>
    bool OpenCryopod()
    {
        if (ShutPodAround(Local) is not CryoPod pod) return false;
        pod.OpenLid();
        Local.Body.Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Ping, pod.Stand + Vector3.Up * 1.5f, 0.6f, -10f);
        return true;
    }

    /// <summary>The start world is held while what is only drawn round the start comes in: the start's load is its preparation (<see cref="Slice.Worlds.WorldManager.Settle"/>).</summary>
    public bool Holding { get; private set; }

    /// <summary>The sleeper is awake and can move (fires once).</summary>
    public event Action Woke;
}
