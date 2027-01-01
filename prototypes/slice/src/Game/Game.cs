using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using ShipHandling.Handling;
using Slice.Boot;
using Slice.Construction;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vehicles;
using Slice.Vessels;
using SurvivalVitals.Model;
using Progress = Slice.Items.Progress;
using Weather.Model;
using Wildlife;
using Survivor = Slice.Player.Survivor;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Game;

/// <summary>Where the run is: the planet generating (and the sleeper asleep in the cryopod), or play.</summary>
public enum Phase { Generating, Playing }

/// <summary>
/// The playable slice: wake in a buried cryopod bunker, survive, gather, craft, build a base and
/// machines, build a vessel and fly it. It owns the surface zone and the sleepers (<see cref="Sleepers"/>:
/// each one's body, suit, pack and progress; the local one's tools), turns one tick's <see cref="Controls"/>
/// into what the local sleeper does, and places the camera. Tests and screenshots run this same node and drive it through
/// <see cref="Controls"/>.
/// </summary>
public partial class Game : Node3D
{
    /// <summary>False for tests and screenshots: no mouse capture, no keyboard; a script fills <see cref="Controls"/>.</summary>
    public bool Interactive = true;

    /// <summary>Start with the cryopod already open (the systems test only; the real-player test wakes in it shut).</summary>
    public bool SkipIntro;

    /// <summary>
    /// The world: its seed and planet type. Set before the game enters the tree to pin it (tests,
    /// screenshots, <c>--seed N --planet type</c>); left null, a played game asks on the start
    /// screen and anything else rolls a fresh one. A saved game keeps its own.
    /// </summary>
    public WorldChoice World;

    /// <summary>
    /// TEST TIME-SCALE: crafting runs this many times faster. 1 in play; the real-player test sets
    /// it (and prints that it did) so an hour of crafting fits in a test run. Nothing is skipped.
    /// </summary>
    public double CraftTimeScale = 1;

    /// <summary>
    /// TEST SHORTCUT: generators run without burning fuel, as in Creative. False in play; a test of flight or handling,
    /// not of fuel, sets it (marked where it does) for the ships it builds without storage for fuel.
    /// </summary>
    public bool FreePower;

    /// <summary>Where the ledger's files go (tests point it at their own folder; null: the game's own, by its seed). Set before the game enters the tree.</summary>
    public string LedgerFolder;

    /// <summary>The worlds: made, parked, freed and recorded (ARCHITECTURE.md 2).</summary>
    public Slice.Worlds.WorldManager Worlds { get; private set; }

    public readonly Controls Controls = new();

    public SurfaceZone Zone { get; private set; }
    public Camera3D Camera { get; private set; }
    public Phase Phase { get; private set; } = Phase.Generating;

    /// <summary>Why the world never came up: its start's search or its build threw. Generating ends with it (nothing waits on).</summary>
    public Exception Fault { get; private set; }

    /// <summary>Whether play has begun; a wait on it ends with the world's <see cref="Fault"/>, by name, the moment there is one.</summary>
    public bool Playing => Phase == Phase.Playing || (Fault is { } f ? throw new InvalidOperationException($"the world never came up: {f.Message}", f) : false);

    /// <summary>Every sleeper in the game (ARCHITECTURE.md rule 4), made by <see cref="AddSleeper"/>, the local one first.</summary>
    public IReadOnlyList<Sleeper> Sleepers => _sleepers;
    readonly List<Sleeper> _sleepers = new();

    /// <summary>The Sleepers faction's record: what they hold that isn't physical (each town's standing with them).</summary>
    public FactionRecord SleepersFaction { get; } = new();

    /// <summary>The sleeper this machine's player is (null till they wake): input drives only them, and the view shows their world.</summary>
    public Sleeper Local { get; private set; }

    /// <summary>The game's one clock (ARCHITECTURE.md 2: one per game), s of play since the start: what records note their time by.</summary>
    public double Clock { get; private set; }

    /// <summary>The same, to be read by what keeps its own time by it (a store's food: <see cref="SharedStorage.Clock"/>).</summary>
    public Func<double> ClockNow => _clockNow ??= () => Clock;
    Func<double> _clockNow;

    /// <summary>STAGING: tests' marked speed-up of the game clock (rooms' air, power and fuel, every sky), 1 in play; 0 holds the time.</summary>
    public double ClockScale = 1;

    /// <summary>The hour the galaxy clock started at, 0 to 1: the start world's data's (a test sets it by its printed <c>Harness.TimeOfDay</c>).</summary>
    public double StartTimeOfDay;

    /// <summary>
    /// The galaxy clock in a system's days (ARCHITECTURE.md 2: one clock per game): days since its day 0, the fraction its hour. Every
    /// world's sky and every orbit read it, so every world in a system tells the same day, whether it ran or sat parked.
    /// </summary>
    public double DaysIn(PlanetSurface.Skies.StarSystem system) => StartTimeOfDay + Clock / (system.DayMinutes * 60.0);

    // The view's read of the local sleeper (camera, visor, menus, sound; and tests). Simulation never reads these: it takes the sleeper it acts for.
    public Survivor Survivor => Local?.Body;
    public Suit Suit => Local?.Suit;
    public PlayerInventory Pack => Local?.Pack;
    public Progress Progress => Local?.Progress;
    public SleeperTool Tool { get; private set; }
    public BuildTool Builder { get; private set; }
    public Visor Visor { get; private set; }

    /// <summary>Hazards and attacks as symbols, over every menu.</summary>
    public Alerts Alerts { get; private set; }
    /// <summary>News in its own slot: levels, unlocks, recipes learnt, claims, orders made, blueprints saved.</summary>
    public Notices Notices { get; private set; }
    public TabMenu Menu { get; private set; }
    public CockpitConsole Console { get; private set; }
    /// <summary>The in-world screens on constructors: a survival constructor's mast, a base constructor block's display (looked at to use).</summary>
    public MachineScreens MachineScreens { get; private set; }
    public DebugHud Debug { get; private set; }
    public Hands Hands { get; private set; }
    public SpotLight3D Torch { get; private set; }
    public GameStats Stats { get; } = new();
    public SliceAudio Audio { get; private set; }

    /// <summary>The suit fabricator (You tab): the bare minimum, from what is in your bag.</summary>
    public GalHack.Items.Production.Constructor Fabricator { get; private set; }

    /// <summary>Building pays materials (Survival) or costs nothing (Creative): the game's one setting (<see cref="GameSettings.Rules"/>), read by every world and machine when it acts.</summary>
    public GameMode Mode
    {
        get => Settings.Rules.Mode;
        set => Settings.Rules.Mode = value;
    }

    /// <summary>The starter vessel's blueprint, as the data has it.</summary>
    public Structure StarterPlan => _starter ??= Zone.Data.Blueprint(Zone.Data.Rules.Build.StarterBlueprint);
    Structure _starter;

    /// <summary>Chase camera instead of first person.</summary>
    public bool ThirdPerson;

    /// <summary>The seat the camera last switched for: sitting at a vessel's controls goes to the chase view, standing up back to first person (owner, 24 Nov); V still toggles in between.</summary>
    Vessel _viewSeat;

    /// <summary>Screenshots: the camera stays here.</summary>
    public Transform3D? FixedCamera;

    /// <summary>A line for the visor, and its colour.</summary>
    public event Action<string, Color> Said;


    Vector2 _stick;
    readonly List<WarningEntry> _warnings = new();

    public override void _Ready()
    {
        PlanetSurface.Skies.StarSystem.TemperateYearDays = Slice.Orbit.OrbitRules.Shared.Globe.TemperateYearDays;
        PlanetSurface.Skies.StarSystem.StarSkyScale = Slice.Orbit.OrbitRules.Shared.Globe.StarSkyScale;
        ResourceMount.Mount();
        AheadOfTime.Begin();
        ProcessPhysicsPriority = -20; // input before the physics host (-10) steps
        // The world stops with the escape menu open, whatever runs it (a test's or the screenshots' node runs on through a pause).
        ProcessMode = ProcessModeEnum.Pausable;
        LoadSettings();
        // The last game's world let go of (its streets' layouts forgotten, sound drained, shared caches released, collected) before this one is built.
        // Asked before this game's own worlds are in the tree: it stops the work of every world it finds there, and none of this game's ever ran again.
        if (AskWorld) _settling = Settle();
        AddChild(Worlds = new Slice.Worlds.WorldManager { Name = "Worlds", Game = this }); // before the start is found: it makes the worlds
        // The command line pins the world and the mode: -- --seed 123 --type meadow --depth 0.7 --fall famine --creative (WorldChoice.FromArgs)
        // A game started by NEW GAME pins nothing: it asks, as at launch. A test's game plays the run's world (WorldChoice.Tested).
        string[] args = AskWorld ? Array.Empty<string>() : OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--creative") >= 0) Mode = GameMode.Creative;
        World ??= Interactive || AskWorld ? WorldChoice.FromArgs(args) : WorldChoice.Tested;
        if (World == null && (Interactive || AskWorld))
        {
            // A new game: the start screen asks for the mode, the planet type and (if any) a seed.
            StartScreen = new StartScreen { Name = "Start" };
            StartScreen.Chosen += (world, mode) =>
            {
                World = world;
                Mode = mode;
                StartScreen = null;
                if (_settling is { IsCompleted: false }) BeginSettled();
                else Begin();
            };
            AddChild(StartScreen);
            return;
        }
        // Where a test asked to start (--start): a vacuum start rolls an airless world, the rest the harness travels to.
        World = World.StartingFrom(args);
        if (_settling is { IsCompleted: false }) BeginSettled();
        else Begin();
    }

    /// <summary>The new-game screen while it is up (at launch, and after NEW GAME), or null.</summary>
    public StartScreen StartScreen { get; private set; }

    /// <summary>Show the start screen whatever runs the game (a test too), and pin nothing from the command line: set on the game NEW GAME starts.</summary>
    public bool AskWorld;

    /// <summary>The game that took this one's place on NEW GAME (a test follows it there), or null.</summary>
    public Game Next { get; private set; }

    System.Threading.Tasks.Task _settling;

    /// <summary>The last game's world let go of (at once for a game that followed none).</summary>
    public bool Settled => _settling?.IsCompleted ?? true;

    /// <summary>The sound drained, the creature caches released and all the last game left collected. (Its worlds' looks and layouts went with them: they are their own.)</summary>
    System.Threading.Tasks.Task Settle() => Wildlife.Shutdown.Quiet(this);

    async void BeginSettled()
    {
        await _settling;
        if (IsInsideTree()) Begin();
    }

    /// <summary>
    /// NEW GAME (the escape menu's, and STATS'): the settings written, then this game torn down
    /// whole (its zones, places, wildlife, weather, orbit, vessels, sound and workers go with its
    /// nodes) and a fresh game put in its place, on the start screen exactly as at launch.
    /// </summary>
    public void NewGame()
    {
        if (Next != null || !IsInsideTree()) return;
        SaveSettings();
        HandTo(new Game { Interactive = Interactive, SkipIntro = SkipIntro, CraftTimeScale = CraftTimeScale, SettingsPath = SettingsPath, AskWorld = true });
    }

    /// <summary>
    /// A start whose world can't hold its bunker (its want unmet) is no start: the game moves on to its search's next candidate, by
    /// the rule that passes over any world that is no start (<see cref="WorldChoice.Skip"/>), and starts there instead.
    /// </summary>
    void NextStart()
    {
        GD.Print($"no start on {World}: {Zone.BuildFault.Message}; its search's next");
        HandTo(new Game { Interactive = Interactive, SkipIntro = SkipIntro, CraftTimeScale = CraftTimeScale, SettingsPath = SettingsPath, AskWorld = true, Mode = Mode, World = World with { Skip = World.Skip + 1 } });
    }

    /// <summary>This game torn down and <paramref name="next"/> put in its place (deferred).</summary>
    void HandTo(Game next)
    {
        if (Next != null || !IsInsideTree()) return;
        Next = next;
        if (!Name.ToString().Contains('@')) Next.Name = Name; // the running scene's "Game" (an engine-given name is the engine's to give again)
        Callable.From(HandOver).CallDeferred();
    }

    /// <summary>Out of the tree and freed, every sound stopped first, and the next game where this one was (the running scene, in play).</summary>
    void HandOver()
    {
        Node parent = GetParent();
        SceneTree tree = GetTree();
        int at = GetIndex();
        bool scene = tree.CurrentScene == this;
        Audio?.StopAll();
        foreach (Node n in FindChildren("*", "", true, false))
            switch (n)
            {
                case AudioStreamPlayer p: p.Stop(); break;
                case AudioStreamPlayer2D p: p.Stop(); break;
                case AudioStreamPlayer3D p: p.Stop(); break;
            }
        parent.RemoveChild(this);
        QueueFree();
        parent.AddChild(Next);
        parent.MoveChild(Next, at);
        if (scene) tree.CurrentScene = Next;
    }

    /// <summary>
    /// The game's start (T2.9): the galaxy made from the world's seed, its star found, its system generated carrying the start's
    /// set and the world it starts on; made at <see cref="Begin"/>. Null till then.
    /// </summary>
    public PlanetSurface.World.StartPlace Place { get; private set; }

    /// <summary>The start being found, on a worker, till it lands (<see cref="Made"/>), or null.</summary>
    System.Threading.Tasks.Task<PlanetSurface.World.StartPlace> _finding;
    System.Diagnostics.Stopwatch _findingFor;

    /// <summary>
    /// The world chosen: its start found on a worker (the galaxy, the search, the system: 50 to 650 ms, root-fix task T2.4), the game
    /// generating meanwhile; the tick it lands, its world is made there (<see cref="Made"/>).
    /// </summary>
    void Begin()
    {
        GD.Print($"world: {World}");
        WorldChoice world = World;
        Slice.Ui.ItemIcons.Load();
        _findingFor = System.Diagnostics.Stopwatch.StartNew();
        _finding = System.Threading.Tasks.Task.Run(world.Place);
    }

    /// <summary>What a game still generating is on: finding its start, then its surface build's phase (a test's timeout names it).</summary>
    public string Making => _finding != null ? "finding its start" : Zone is { } zone ? $"surface build: {zone.BuildPhase}" : "no start";

    /// <summary>The start found (<see cref="Place"/>): its world generated there, and everything that lives in it.</summary>
    void Made()
    {
        System.Threading.Tasks.Task<PlanetSurface.World.StartPlace> found = _finding;
        _finding = null;
        if (found.IsFaulted) { Fault = found.Exception.InnerException; GalHack.Testing.Checks.Fault(World.ToString(), World.Seed, "finding its start", Fault); return; }
        Place = found.Result;
        GD.Print($"start: star {Place.Star} (a {Place.System.Kind}, depth {Place.Galaxy.DepthOf(Place.Star):F2}), {Place.Body.Spec}, found in {_findingFor.Elapsed.TotalMilliseconds:F0} ms on a worker");
        Wildlife.Weapons.GameDraws = _ => true; // people hold the player's own weapon models (Slice.Arms), not the body's
        Zone = new SurfaceZone { Name = "Surface", Settings = Settings, Game = this, Spec = Place.Body.Spec, Context = Place.Context(World.Force), SetDown = SetDownBunker };
        Zone.Context.Times.Add("start: its search", _findingFor.Elapsed.TotalMilliseconds);
        Worlds.AddStart(Zone);
        Zone.Streamer.Arrivals.Loading = true; // till its sleeper can move: nothing of it is drawn or played (Waking)
        StartTimeOfDay = Zone.Data.Rules.Planet.StartTimeOfDay;
        Draw(Zone);
        GalHack.Crew.Lead();
        AddChild(Gc = new GcPacer { Name = "GC pacer", Room = () => Pacer.Room });
        SoundGuard.Of(GetTree());
        GD.Print(CompiledOnce.Holds ? "code: a method with a loop is compiled once, in full" : $"code: a method with a loop is compiled {CompiledOnce.Times} times, some in the middle of a tick (tools/env.ps1 sets otherwise)");
        // Placed every frame from interpolated transforms, so it is not interpolated itself. The view's: outside every world.
        Camera = new Camera3D { Name = "Camera", Fov = 75f, Near = 0.05f, Far = 12000f, Current = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
        AddChild(Camera);
        Zone.Camera = Camera;
        Pacer.Deferred = () => Zone.IsBuilt ? Zone.Streamer.LastFrameMs : 0;
        Zone.Built += OnPlanetBuilt;
        StartZones();
        AddChild(new AfterStep { Name = "AfterStep", Game = this });
        AddChild(new DiegeticUi.Screens.ScreenManager { Name = "Screens", Camera = Camera });
        Visor = new Visor { Name = "Visor", Game = this };
        AddChild(Visor);
        Menu = new TabMenu { Name = "Menu", Game = this };
        AddChild(Menu);
        Escape = new EscapeMenu { Name = "Escape", Game = this };
        AddChild(Escape);
        Alerts = new Alerts { Name = "Alerts", Game = this };
        AddChild(Alerts);
        Notices = new Notices { Name = "Notices", Game = this };
        AddChild(Notices);
        Debug = new DebugHud { Name = "Debug", Game = this, Visible = false };
        AddChild(Debug);
        Said += (text, colour) => Visor.Say(text, colour);
        if (Interactive)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            // Closing the window quits through wildlife's shutdown: sound drained, caches released.
            GetTree().AutoAcceptQuit = false;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && Interactive) Wildlife.Shutdown.Quit(this);
    }

    Vector3 Focus()
    {
        if (Local == null) return Zone.IsBuilt ? Start : Vector3.Zero;
        if (Local.Body.OnBike is HoverBike bike) return bike.Position + new Vector3(bike.Velocity.X, 0f, bike.Velocity.Z).LimitLength(48f) * 0.5f;
        if (Local.Body.Seated is Vessel v)
        {
            // Streaming leads a flying vessel a little, so the ground ahead has collision when it gets there.
            Vector3 lead = v.Body.WorldVelocity.ToGodot() * 0.5f;
            lead.Y = 0f;
            return v.Body.WorldPosition.ToGodot() + lead.LimitLength(32f);
        }
        return Local.Body.WorldFeet;
    }

    /// <summary>
    /// Where a world's view looks, or will (what its drawing streams round, ARCHITECTURE.md rule 12): the view's world, at the local
    /// sleeper's focus; a world a crossing of theirs is coming into, at the point it streams under; any other, its first connected
    /// sleeper (what <see cref="SurfaceZone.Wrap"/> still shifts its blood, shots and light by, till each wraps on its own),
    /// else its start. An undrawn world's drawing doesn't stream (<see cref="SurfaceZone.Drawing"/>).
    /// </summary>
    public Vector3 ViewFocus(SurfaceZone z)
    {
        if (z == Zone) return Focus();
        if (Spaceflight != null && Spaceflight.StreamingAt(z) is Vector3 ahead) return ahead;
        foreach (Sleeper s in Sleepers)
            if (s.Connected && s.Body.Zone == z) return s.Body.WorldFeet;
        return z.Start;
    }

    public void Say(string text, Color colour) => Said?.Invoke(text, colour);

    /// <summary>
    /// The jump key pressed (J: the structure you pilot; a holo-table: the structure it stands in): its readout said, good while a
    /// drive spools, a warning otherwise.
    /// </summary>
    public void SayJump(Vessel carrier)
    {
        string readout = Spaceflight.JumpKey(carrier);
        Say(readout, Spaceflight.Spooling ? Tones.Good : Tones.Warning);
    }

    // ---- Arriving ---------------------------------------------------------------------------

    void OnPlanetBuilt()
    {
        GameData data = Zone.Data;
        WakeInBunker();
        // The view's: the local sleeper's harm, the suit's lines and every gain and use from here on.
        Local.Hurts += OnHurt;
        Local.Suit.Said += line => Say(line, Tones.Caution);
        Local.Pack.Storage.Changed += (id, n) => Notices.Item(id, data.Items.Item(id).Name, n);
        Slice.Items.ItemViews.Reset();
        _ = Slice.Ui.ItemIcons.Shared; // (loading since Begin: in by now, and before play whatever)
        Fabricator = new GalHack.Items.Production.Constructor(data.Items, data.Items.Machines.Get("suit"), Local.Pack.Storage, Settings.Rules) { SetDown = left => SetDown(left, Local.Body.WorldFeet) };
        Builder = new BuildTool(Local, this);
        Builder.Said += Say;
        Builder.Spilled += SetDown;
        Tool = new SleeperTool(Local, Builder);
        Tool.Said += Say;
        Tool.Overflowed += left => SetDown(left, Local.Body.WorldFeet);
        Tool.CreatureHit += c => Local.Body.Zone.Arms.Confirm(Local, c.Dead);
        Tool.CreatureStruck += (c, at, dir) => OnCreatureStruck(Local.Body.Zone, c, at, dir); // (in the world the tool is used in)
        Tool.Salvaged += () => Local.Progress.Earn(2, "salvage");
        WireProgress();

        SetUpHusks();
        Zone.Weather.Bridge.Shelter = body => Zone.OffWeather(body) || Sheltered(body.WorldPosition.ToGodot());
        Zone.Weather.Shelter = Sheltered;
        Zone.Weather.Enclosed = () => Local.Body.Body.Roofed && Local.Body.Aboard is { } ship && !Slice.Surface.SkyLight.Stands(ship);

        Console = new CockpitConsole { Name = "Console", Game = this };
        Zone.DrawnRoot.AddChild(Console);
        MachineScreens = new MachineScreens { Name = "MachineScreens", Game = this };
        AddChild(MachineScreens);
        Hands = new Hands { Name = "Hands", Game = this };
        Camera.AddChild(Hands);
        SliceRules.TorchRules torch = data.Rules.Torch;
        Torch = new SpotLight3D
        {
            Name = "HeadTorch", Visible = false, SpotRange = torch.Range, SpotAngle = torch.Angle, LightEnergy = torch.Energy, SpotAttenuation = torch.Attenuation,
            SpotAngleAttenuation = 0.8f, LightColor = new Color(1f, 0.95f, 0.85f), ShadowEnabled = true, Position = new Vector3(0.12f, 0.05f, 0f),
        };
        Camera.AddChild(Torch);
        Paperdoll.Attach(this);
        Audio = new SliceAudio { Name = "Audio", Game = this };
        AddChild(Audio);
        // The view's sound (rule 12), outside every world, so heard in whichever is drawn: of the world the local sleeper is in, read each survey.
        Howl = new WindHowl { Name = "Howl", World = () => Local.Body.Zone, Eye = () => Local.Body.WorldEye(), Quiet = () => Spaceflight.AirGone > 0.5f };
        Audio.AddChild(Howl);
        Exposure = new AmbientExposure { Name = "Exposure", World = () => Local.Body.Zone, Eye = () => Local.Body.WorldEye() };
        Audio.AddChild(Exposure);
        // The sleeper seen from outside (third person and screenshots); the first-person camera leaves it out.
        Figure = CharacterModel.Build();
        // Placed every drawn frame from the same interpolated transforms the eye and the vehicle draw
        // with (PoseFigure), so never interpolated again on its own, and not hung off the body node:
        // that is set down on a seat or a bike each physics tick (and lives in a cabin's own world
        // aboard), and the figure jittered against the vehicle with it.
        Figure.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        Figure.TopLevel = true;
        AddChild(Figure);
        Zone.Places.WarmUp(); // still loading: the first build's one-off costs are paid now
        Vessels.Turrets.WarmUp(data); // (and the first look of a turret along its shots)
        Vehicles.BikeModel.WarmUp(); // (and the hover bikes' meshes)
        TreeFx.WarmUp(Zone); // (and all that a felled tree shows)
        HeldTool.WarmUp(); // (and the outside of the mining drill's head)
        WarmTables(); // (and a holo-table's light)
        Vessels.Vessel.WarmUp(Zone, Builder); // (and a craft measured for a spot and made whole, as the first one placed and the first visiting ship are)
    }

    /// <summary>A creature of a world winds up at the local sleeper: the visor shows where from, and the alerts name it (never a Husk's: it looks like anyone until it has you).</summary>
    void OnTelegraphed(SurfaceZone world, AttackEvent e)
    {
        if (SleeperTarget.Of(e.Target) != Local) return;
        Vector3 from = world.Wildlife.WorldOf(e.Creature);
        Visor.Threat(from);
        if (!e.Creature.Species.Husk) Alerts.Attack(Alerts.SignFor(e.Creature.Species), from);
    }

    /// <summary>Wind moaning in the openings around you.</summary>
    public WindHowl Howl { get; private set; }

    /// <summary>Roof, walls, lee and relief round the eye: what the weather's sound hears.</summary>
    public AmbientExposure Exposure { get; private set; }

    /// <summary>The view's: the arms of the world the local sleeper is in (its shots in flight, stuck or set down, and what they meet).</summary>
    public Slice.Arms.ArmsHost Arms => Local.Body.Zone.Arms;
    /// <summary>The view's: the flashes, tracers and impacts of the world the local sleeper is in.</summary>
    public ShotFx Shots => Arms.Flashes;

    /// <summary>The view's: the hover bikes standing in the world the local sleeper is in.</summary>
    public HoverBikes Bikes => Local.Body.Zone.Bikes;


    // ---- Each tick: input in, before the physics steps ------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (Zone == null)
        {
            if (_finding is { IsCompleted: true }) Made(); // else the start screen is up, or the start is still being found
            return;
        }
        if (Interactive || Keyboard) PollKeyboard();
        // Esc with no menu open: the escape menu, and the world stops (with the Tab menu open, Esc is the Tab menu's, below).
        if (Controls.KeyWasPressed(Key.Escape) && !Menu.IsOpen)
        {
            Escape.Open();
            return;
        }
        if (Phase == Phase.Generating)
        {
            if (Fault == null && Zone.BuildFault is { } fault)
            {
                if (fault is PlanetSurface.Poi.PoiSiting.PlaceWantUnmet && Interactive) NextStart(); // (a test's start is the one it forced: it throws by name)
                else Fault = fault; // (the zone has named it)
            }
            else if (Zone.IsBuilt) Waking();
            return;
        }
        Controls c = Controls;
        if (c.WasPressed(Key.F3)) Debug.Visible = !Debug.Visible;
        // A filter box with the keyboard takes the typing; Escape clears it, then lets go, then closes the menu.
        if (Menu.IsOpen && Slice.Items.ItemViews.Focused != null && (c.Typed.Length > 0 || c.Backspaces > 0))
            Slice.Items.ItemViews.Type(c.Typed, c.Backspaces);
        if (c.WasPressed(Key.Tab)) { Slice.Items.ItemViews.Focused = null; Menu.Toggle(); }
        if (Slice.Items.ItemViews.Focused == null)
        {
            if (c.WasPressed(Key.B)) ToggleTiles();
            if (c.WasPressed(Key.N) && Menu.Tiles.Visible) Menu.Tiles.TurnPage();
        }
        if (c.WasPressed(Key.M) && Slice.Items.ItemViews.Focused == null)
        {
            if (Menu.IsOpen && Menu.Tab == Slice.Ui.MenuTab.Map) Menu.Close();
            else if (!Menu.IsOpen) Menu.OpenMap(Slice.Ui.MapLevel.Local);
            else Menu.Tab = Slice.Ui.MenuTab.Map;
        }
        if (c.KeyWasPressed(Key.Escape) && Menu.IsOpen && !Slice.Items.ItemViews.Escape()) Menu.Close();
        if (c.KeyWasPressed(Key.Slash) && Menu.IsOpen && Slice.Items.ItemViews.Focused == null) Menu.FocusFilter();
        if (Menu.IsOpen && c.KeyWasPressed(Key.A) && c.ModifierHeld(Key.Ctrl) && Slice.Items.ItemViews.Focused == null) Menu.Root.Gui.Picks.SelectAll();
        if (Menu.IsOpen) Menu.Input(c);
        if (Local?.Body.Seated != _viewSeat) ThirdPerson = (_viewSeat = Local?.Body.Seated) != null;
        if (c.WasPressed(Key.V) && !Menu.IsOpen) ThirdPerson = !ThirdPerson;
        StepOrbit(c, (float)delta);
        if (c.WasPressed(Key.L)) ToggleTorch();
        if (!Menu.IsOpen) StepGestures(c);
        Local.Body.WantCrouch = false; // only the walk below asks for it
        StepWrongness((float)delta);
        if (Local.Suit.Dead)
        {
            Local.Body.Dismount();
            if (c.WasPressed(Key.R)) Respawn(Local);
            Local.Body.Legs.Move = default;
            Local.Body.Legs.Jump = Local.Body.Legs.Jetpack = false;
            return;
        }
        // Seized by a Husk: the hold has the body until it ends.
        if (Held(Local, c, (float)delta)) return;
        if (Local.Body.OnBike is HoverBike bike) Ride(bike, c, (float)delta);
        else if (Local.Body.Seated is Vessel vessel) Fly(vessel, c);
        else Walk(c);
    }

    /// <summary>Looking around from the bike's seat (Alt held), or easing the view back onto its heading after.</summary>
    bool _lookingAround;

    /// <summary>
    /// On the hover bike: W/S throttle and brake, A/D steer, Shift boosts, Space hops, F gets off. The
    /// mouse steers: the bike comes round toward where you look. Alt held looks around without steering,
    /// and on letting go the view eases back onto the bike's heading.
    /// </summary>
    void Ride(HoverBike bike, Controls c, float dt)
    {
        Survivor s = Local.Body;
        s.Legs.Move = default;
        s.Legs.Jump = s.Legs.Jetpack = false;
        s.Legs.Vertical = 0f;
        bool typing = Menu.IsOpen && Slice.Items.ItemViews.Focused != null;
        if (!Menu.IsOpen) Turn(s, c);
        if (c.ModifierHeld(Key.Alt)) _lookingAround = true;
        else if (_lookingAround)
        {
            s.Yaw = Mathf.LerpAngle(s.Yaw, bike.Yaw, 1f - MathF.Exp(-10f * dt));
            if (MathF.Abs(Mathf.Wrap(bike.Yaw - s.Yaw, -MathF.PI, MathF.PI)) < 0.01f) _lookingAround = false;
        }
        bike.Aim = _lookingAround ? float.NaN : s.Yaw;
        if (c.WasPressed(Key.F) && !Menu.IsOpen)
        {
            s.Dismount();
            return;
        }
        bike.Throttle = typing ? 0f : c.Axis(Key.W, Key.S);
        bike.Steer = typing ? 0f : c.Axis(Key.D, Key.A);
        bike.Boost = !typing && c.IsHeld(Key.Shift);
        bike.Hop = !typing && c.IsHeld(Key.Space);
    }

    /// <summary>Sets the hover bike in hand down on the ground in front of you.</summary>
    void PlaceBike()
    {
        SurfaceZone world = Local.Body.Zone;
        if (!world.Look(Local.Body, 9f, Mask.Solid, out LookHit look) || look.Normal.Y < 0.5f)
        {
            Say("NEEDS OPEN GROUND", Tones.Caution);
            return;
        }
        if (Local.Pack.Remove(HoverBike.ItemId, 1) < 1) return;
        Local.Pack.Grid.Reconcile();
        world.Bikes.Place(world.Placement.Spot(look.Point, null, HoverBike.Shape), Local.Body.Heading, Builder.BikeStyle);
    }

    /// <summary>E at a standing hover bike: it goes back in the pack.</summary>
    void PickUp(HoverBike bike)
    {
        Bill left = Local.Pack.Add(HoverBike.ItemId, 1);
        if (!left.IsEmpty) SetDown(left, bike.Position);
        Local.Body.Zone.Bikes.Remove(bike);
    }

    void Walk(Controls c)
    {
        Survivor s = Local.Body;
        // The menu takes the mouse (the game doesn't pause: you can still walk with it open).
        if (!Menu.IsOpen) Turn(s, c);
        // Typing into a filter box doesn't move you.
        bool typing = Menu.IsOpen && Slice.Items.ItemViews.Focused != null;
        s.Legs.Move = typing ? N.Vector2.Zero : new N.Vector2(c.Axis(Key.D, Key.A), c.Axis(Key.S, Key.W));
        s.Legs.Sprint = c.IsHeld(Key.Shift) && !Menu.IsOpen;
        s.WantCrouch = c.IsHeld(Key.Ctrl) && !Menu.IsOpen; // hold Ctrl to crouch (where Ctrl is "down" instead, in water, on a ladder or in a shaft, the survivor ignores it)
        s.Legs.Jump = !typing && c.IsHeld(Key.Space);
        s.Legs.Jetpack = !typing && c.IsHeld(Key.Space);
        s.Legs.Vertical = typing ? 0f : c.Axis(Key.Space, Key.Ctrl);
        Tangled(Local, (float)GetPhysicsProcessDeltaTime());
        Climb(c); // a ladder or a lift shaft at the feet
        if (Menu.IsOpen) return;

        // A number picks a slot; the same number again, or Y, switches between your own toolbar
        // and the linked structure's (Empyrion's virtual toolbar).
        for (int i = 0; i < PlayerInventory.ToolbarSlots; i++)
            if (c.WasPressed(Key.Key1 + i))
            {
                bool twice = i == Local.Pack.Selected && Stats.Seconds - _numberAt < DoubleTap;
                _numberAt = Stats.Seconds;
                if (twice) SwitchBar();
                else Select(i);
            }
        if (c.WasPressed(Key.Y)) SwitchBar();
        if (c.WasPressed(Key.F) && !OpenCryopod()) TrySit();
        if (c.WasPressed(Key.E)) Use();
        if (c.WasPressed(Key.H)) Report(Local.Suit.Sim.ToggleHelmet());
        HandKind hand = Local.Pack.Hand;
        if (hand == HandKind.Weapon)
        {
            if (c.WasPressed(Key.Q)) Local.Guns.NextMode();   // fire mode or shell type
            if (c.WasPressed(Key.R)) Local.Guns.Reload();
        }
        if (hand == HandKind.Tool && c.WasPressed(Key.Q)) Tool.Mode = Tool.Mode == ToolMode.Gather ? ToolMode.Repair : ToolMode.Gather;
        bool plating = hand == HandKind.Plater;
        if (plating && c.Wheel != 0) Builder.NextPlating(c.Wheel);
        if (hand == HandKind.Painter && !Menu.IsOpen)
        {
            if (c.WasPressed(Key.Q)) Builder.PickCoat();
            if (c.WasPressed(Key.R)) Builder.TurnStencil();
        }
        if (hand is HandKind.Block or HandKind.Core or HandKind.Blueprint)
        {
            bool decoInHand = hand == HandKind.Block && Local.Pack.HandItem == GalHack.Items.DecoCatalogue.UniversalItem;
            if (c.Wheel != 0 && hand == HandKind.Block)
            {
                if (decoInHand) Builder.NextPiece(c.Wheel);
                else StepBar(c.Wheel);
            }
            if (decoInHand && c.WasPressed(Key.G)) Builder.NextTheme();
            if (decoInHand && c.WasPressed(Key.R)) Builder.TurnDeco();
            else if (c.WasPressed(Key.R)) Builder.Rotate(1);
            if (c.WasPressed(Key.T)) Builder.Rotate(0);
            if (c.WasPressed(Key.X))
            {
                Builder.MirrorX = !Builder.MirrorX;
            }
        }
        else if (c.Wheel != 0 && !plating) StepBar(c.Wheel);
    }

    void StepBar(int wheel) => Select((Local.Pack.Selected + Math.Sign(wheel) + PlayerInventory.ToolbarSlots) % PlayerInventory.ToolbarSlots);

    /// <summary>
    /// The shape key: shuts the tile table, or opens it for the block in hand (armour's shapes, a door's sizes, a force field's emitters) or the hover bike (its looks),
    /// a tile clicked picked for it.
    /// </summary>
    public void ToggleTiles()
    {
        if (Menu.Tiles.Visible) { Menu.Close(); return; }
        if (!Menu.IsOpen && Local?.Pack.Hand == HandKind.Painter) { ShowPaint(); return; }
        if (Menu.IsOpen || Local == null) return;
        if (Local.Pack.Hand == HandKind.Vehicle)
        {
            Menu.OpenTiles("hover-bike", Builder.BikePages(), Builder.BikeStyle, id => Builder.BikeStyle = id);
            return;
        }
        if (Builder.TableFor(Local.Pack.Hand, Local.Pack.HandItem) is not { } t) return;
        var pages = Builder.Pages(t);
        if (pages.Count > 0) Menu.OpenTiles(Slice.Construction.BuildTool.TableOf(t), pages, Builder.Picked(t), id => Builder.Pick(t, id));
    }

    /// <summary>The paint gun's table: it stays up while the coat is put together, till the shape key or Escape shuts it.</summary>
    void ShowPaint() => Menu.OpenTiles(Slice.Construction.BuildTool.PaintTable, Builder.PaintPages(), null, id => { Builder.PickPaint(id); ShowPaint(); });

    /// <summary>How soon a number pressed again counts as a double tap, seconds.</summary>
    const double DoubleTap = 0.4;
    double _numberAt = -1;

    /// <summary>The Sleeper tool has been in your hands. Until then the visor says how to make it.</summary>
    public bool ToolEquipped { get; private set; }

    /// <summary>The hint at waking, until the tool is equipped; null after.</summary>
    public string ToolHint => ToolEquipped ? null : "SUIT FABRICATOR";

    /// <summary>Puts a toolbar slot in your hands.</summary>
    public void Select(int slot)
    {
        if (slot == Local.Pack.Selected) return;
        Local.Pack.Selected = slot;
        Builder.Hide();
    }

    /// <summary>Switches between your own toolbar and the remote one (an empty remote bar can't be opened).</summary>
    public void SwitchBar()
    {
        string refused = Local.Pack.ToggleBar();
        if (refused != null)
        {
            Say(refused, Tones.Caution);
            return;
        }
        Builder.Hide();
    }

    /// <summary>The structure you are linked to (its area holds you), or null.</summary>
    public Vessel LinkedStructure { get; private set; }

    /// <summary>The cores whose area holds you, nearest first, then yours whose comms reach you (the remote toolbar's reach).</summary>
    public IReadOnlyList<Vessel> CoresInReach { get; private set; } = Array.Empty<Vessel>();

    /// <summary>Links to the structure whose area you are in (the one you build on first), and works out which cores are in reach.</summary>
    public void LinkStructure()
    {
        SurfaceZone world = Local.Body.Zone;
        var rules = world.Data.Rules.Build.Area;
        Vessel v = Slice.Construction.StructureArea.Linked(world, Local.Body.WorldFeet, rules, Builder.TargetVessel, Local.Body.Seated, Local.Body.Aboard);
        LinkedStructure = v;
        Local.Pack.Link(v?.Storage, v?.Name);
        var reach = Slice.Construction.StructureArea.Around(world, Local.Body.WorldFeet, rules);
        // A structure you are aboard or seated in counts even when its area test misses (a hull far from its blocks' box).
        foreach (Vessel p in new[] { Local.Body.Seated as Vessel, Local.Body.Aboard }.Concat(Reachable()))
            if (p != null && p.IsPlayers && !reach.Contains(p)) reach.Add(p);
        CoresInReach = reach;
        Local.Pack.InRange = s => reach.Any(r => r.Storage == s);
    }

    void Fly(Vessel vessel, Controls c)
    {
        // The mouse moves a virtual stick that recentres by itself (as in ship-handling).
        if (!Menu.IsOpen) _stick = (_stick * 0.85f + StickPush(c)).Clamp(new Vector2(-1, -1), new Vector2(1, 1));
        if (_stick.LengthSquared() < 1e-8f) _stick = Vector2.Zero; // recentred means centred: the decay alone never reaches zero
        if (c.WasPressed(Key.F) && !Menu.IsOpen)
        {
            Local.Body.StandUp();
            _stick = Vector2.Zero;
            return;
        }
        StepBar(vessel, c);
        if (vessel.Flight == null) return;
        var move = new Vector3(c.Axis(Key.D, Key.A), c.Axis(Key.Space, Key.Ctrl), c.Axis(Key.S, Key.W));
        var turn = new Vector3(-_stick.Y, -_stick.X, c.Axis(Key.Q, Key.E));
        // Anyone in a seat can reach the ship's systems; only the pilot role's holder flies it. Held in the ground, the hands strain it against the ground instead (the climb then flies it).
        if (vessel.Roles.Pilot != Vessel.Player) return;
        var hands = PilotInput.Hands(move, turn, c.IsHeld(Key.Shift));
        if (vessel.Held)
        {
            vessel.Strain(hands);
            return;
        }
        vessel.Flight.Input = hands;
        if (c.WasPressed(Key.C)) vessel.Flight.ToggleCruise();
        if (c.WasPressed(Key.I)) vessel.Flight.ToggleAssist();
        if (c.WasPressed(Key.J)) SayJump(Spaceflight.WarpCarrier); // the map may be open: pick, then J
    }

    void ToggleTorch()
    {
        Torch.Visible = Local.Lamp = !Torch.Visible;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Ping, Camera.GlobalPosition, Torch.Visible ? 2.2f : 1.8f, -18f);
    }

    /// <summary>F on foot: the nearest command chair within reach (one on a core not the Sleepers' refuses them), or a bike nearer.</summary>
    void TrySit()
    {
        SurfaceZone world = Local.Body.Zone;
        Vector3 eye = Local.Body.WorldEye();
        Vessel best = null;
        GalHack.Structures.Int3 chair = default;
        float bestDistance = 3.2f;
        foreach (Vessel v in world.Vessels)
        {
            if (v.IsWreck) continue;
            float d = v.NearestChair(eye, out GalHack.Structures.Int3 c);
            if (d < bestDistance) (best, chair, bestDistance) = (v, c, d);
        }
        HoverBike bike = world.Bikes.Nearest(eye, bestDistance, out _);
        if (bike != null && Local.Body.Mount(bike)) return;
        if (best != null && !Local.Body.Sit(best, chair)) Say("NOT YOUR CORE", Tones.Caution);
    }

    void Report(Outcome o) { if (!o.Ok) Say(o.Message, Tones.Caution); } // what worked shows for itself

    // ---- Each tick: after the physics ----------------------------------------------------------

    /// <summary>After the physics host and the world have stepped: the body's frame, the suit, the tools, the machines.</summary>
    internal void AfterPhysics(float dt)
    {
        if (Phase != Phase.Playing)
        {
            Controls.EndTick();
            return;
        }
        Clock += dt * ClockScale;
        AgeStores(dt * ClockScale);
        if (Local.Body.OnBike is HoverBike ridden) Local.Body.Yaw += ridden.LastTurn;
        // Every sleeper's body, suit, a cryopod's heal and how creatures see them; a hold on any but the local one plays out here (theirs takes input).
        foreach (Sleeper s in _sleepers)
        {
            s.Body.AfterPhysics(dt);
            Slice.Start.CryoPod pod = PodHolding(s);
            if (s == Local) _viewPod = pod;
            s.Suit.Tick(dt, s.Body);
            PodHeal(s, pod, dt);
            if (s.Suit.Sim.WantsAir) PlugAir(s);
            s.Target.Sync();
            if (s != Local && !Held(s, null, dt)) Tangled(s, dt); // (theirs is driven by whoever moves them, before this)
        }
        Local.Pack.Grid.Reconcile();
        LinkStructure();
        HandKind hand = Local.Pack.Hand;
        Local.Pack.Tick(); // an emptied remote toolbar hands back to your own: the bar's name shows it
        // A remote slot out of its origin's range stays in the hand, greyed, and does nothing.
        bool hands = !Local.Suit.Dead && Local.Body.Seated == null && Local.Body.OnBike == null && !Menu.IsOpen && Local.Pack.HandUsable;
        // Aim on an in-world screen within reach: the buttons click it, and nothing else fires.
        if (hands && MachineScreens.Use(Controls)) hands = false;
        bool primary = hands && Controls.Primary, pressed = hands && Controls.PrimaryPressed;
        if (hand == HandKind.Tool) ToolEquipped = true;
        bool plating = hand == HandKind.Plater, painting = hand == HandKind.Painter;
        bool building = Builder.Projecting || hand is HandKind.Block or HandKind.Core or HandKind.Device or HandKind.Blueprint;
        if (hands && Builder.Projecting) Builder.Tick(dt, HandKind.Blueprint, Local.Pack.InHand, Local.Pack.Selected, primary, pressed, Controls.SecondaryPressed);
        else if (hands && plating)
        {
            Builder.TickPlate(pressed, Controls.SecondaryPressed);
            if (primary && Builder.HasTarget && Builder.TargetVessel is Vessel pv)
                Tool.ShowBeam(pv.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(pv.Structure, Builder.TargetCell)));
        }
        else if (hands && painting) Builder.TickPaint(primary, Controls.Secondary);
        else if (hands && hand == HandKind.Tool) { Tool.ItemId = Local.Pack.HandItem; Tool.Tick(dt, primary); }
        else if (hands && hand == HandKind.Weapon) Local.Guns.Hold(dt, Local.Pack.HandItem, primary, pressed);
        else if (hands && building)
            Builder.Tick(dt, hand, Local.Pack.InHand, Local.Pack.Selected, primary, pressed, hands && Controls.SecondaryPressed);
        else if (hands && hand == HandKind.Consumable && pressed) Consume(Local.Pack.Selected);
        else if (hands && hand == HandKind.Vehicle && pressed) PlaceBike();
        else if (hands && hand == HandKind.Scanner && pressed) Scan();
        TickPings();
        if (!hands || !(building || plating || painting || hand == HandKind.Tool && Tool.OnStructure)) Builder.Hide();
        if (!hands || hand != HandKind.Weapon) Local.Guns.Idle(dt);
        See(Local, hand, primary, dt);
        foreach (Slice.Player.Sleeper who in Sleepers) (who.Room, who.Beside, who.Roof) = who.Holds.Item != null ? RoomRound(who.Body) : default;
        FireBar(dt);
        TickMachines(dt);
        CheckDeaths();
        KeepRisen();
        Stats.Tick(this, dt);
        TrackProgress();
        Controls.EndTick();
    }

    /// <summary>A creature's blow at a sleeper (the one it went for) lands: it hurts them, from where it struck, and throws them by its mass.</summary>
    void OnBitten(AttackEvent e)
    {
        Sleeper s = SleeperTarget.Of(e.Target);
        Survivor body = s.Body;
        // A lunge that meets a wall on the way lands on the wall.
        if (Slice.Vessels.VesselDamage.Struck(body.Zone, e.Creature, body.WorldEye())) return;
        if (!e.Hit || e.Damage <= 0f) return;
        s.HurtBy = e.Creature;
        s.HurtAt = Engine.GetPhysicsFrames();
        s.Hurt(e.Damage / 100.0 * s.Suit.Sim.Data.Vitals.Health.Max, DamageKind.Hit, body.Zone.Wildlife.WorldOf(e.Creature), Alerts.SignFor(e.Creature.Species));
        body.Knock(e.Push); // thrown by the blow, by the striker's mass
    }

    /// <summary>The local sleeper hurt from somewhere: the visor flashes on that side, the view jolts, their grunt, and the hazard's sign if it has one.</summary>
    void OnHurt(Sleeper.Harm h)
    {
        if (h.From is not Vector3 from) return;
        Visor.Hurt(from);
        Hands?.Jolt(from, MathF.Min(1f, (float)h.Share * 4f));
        Zone.Wildlife.Audio.PlayUi("hurt", -4f);
        if (h.Sign != null) Alerts.Attack(h.Sign, from);
    }

    /// <summary>The ground of a world shakes under a stomp or a heavy charge: a stomp kicks up dust round the foot, and the local sleeper's view shakes there, harder close in.</summary>
    void OnQuake(SurfaceZone world, QuakeEvent e)
    {
        if (e.Stomp) world.Dust.Puff(e.Position, world.Grit(e.Position), 1.2f + 3f * e.Strength);
        if (Local?.Body.Zone != world) return;
        float near = Local.Body.WorldFeet.DistanceTo(e.Position);
        if (near < e.Reach) Hands?.Shake(e.Strength * (1f - near / e.Reach));
    }

    /// <summary>A weapon's hit on a creature: the same smack and blood as the tool's.</summary>
    public void CreatureStruck(SurfaceZone world, Creature c, Vector3 point, Vector3 dir) => OnCreatureStruck(world, c, point, dir);

    /// <summary>The fewest seconds between a struck thing's cries (a shot's pellets cry once).</summary>
    public const float CryEvery = 0.35f;

    /// <summary>A hit lands on a creature in its world: a wet smack where it landed, its cry, its blood, and a critter of a swarm gone with a pop.</summary>
    void OnCreatureStruck(SurfaceZone world, Creature c, Vector3 point, Vector3 dir)
    {
        Species s = c.Species;
        bool swarm = s.Rig == RigKind.Swarm;
        world.Wildlife.SimOf(c, out Vector3 origin);
        c.Struck(point - origin, dir); // the struck part snaps away from where it landed
        float pitch = Math.Clamp(1.2f / MathF.Sqrt(MathF.Max(0.3f, s.Body.Size)), 0.6f, 1.6f);
        world.Wildlife.Sound(origin, a => a.Play(swarm ? "pop" : "hit", c.Position + Vector3.Up * 0.5f, pitch, -2f));
        float now = Time.GetTicksMsec() / 1000f;
        if (now - c.CriedAt > CryEvery)
        {
            c.CriedAt = now;
            world.Wildlife.Sound(origin, a => a.Cry(s, c.Position + Vector3.Up * s.BodyHeight * 0.8f));
        }
        if (swarm) world.Blood.Pop(point, s.Blood, 8);
        else world.Blood.Hit(point, dir, s.Blood, s.Body.Size);
    }

    /// <summary>
    /// Lightning or flung debris lands in a world: the thunder, and every sleeper there hurt by what of the bolt reaches them
    /// (<see cref="SurfaceZone.Lightning"/>), or by the debris in its reach and out of cover.
    /// </summary>
    void OnWeather(SurfaceZone world, WeatherEvent e)
    {
        if (e.Kind is not (WeatherEventKind.LightningStrike or WeatherEventKind.DebrisImpact)) return;
        if (e.Kind == WeatherEventKind.LightningStrike)
        {
            world.Weather.Thunder(e.Position);
            if (e.DamageRadius <= 0f) return;
            GalHack.Structures.BlastField bolt = world.Lightning(e);
            foreach (Sleeper s in _sleepers)
                if (s.Body.Zone == world && bolt.Share(s.Body.WorldOn(1f).ToNumerics()) is > 0f and var share) s.Hurt(e.Damage * share, DamageKind.Hit, e.Position, "storm");
            return;
        }
        foreach (Sleeper s in _sleepers)
            if (s.Body.Zone == world && s.Body.WorldFeet.DistanceTo(e.Position) < e.DamageRadius && !UnderCover(s.Body))
                s.Hurt(e.Damage, DamageKind.Hit, e.Position, "storm");
    }

    /// <summary>
    /// Whether a working forecast block reaches you: on the structure whose chair you are seated in, on a core structure whose broadcast
    /// holds you, or on any structure within its forecast range of you (slice.json forecastRange), round the wrapped map.
    /// </summary>
    public bool ForecastReaches => Local?.Body.Seated?.Forecasting == true || CoresInReach.Any(v => v.Forecasting)
        || Local?.Body is { } me && me.Zone.Vessels.Any(v => v.Forecasting
            && me.Zone.NearestCopy(v.Body.WorldPosition.ToGodot(), me.WorldFeet).DistanceTo(me.WorldFeet) <= me.Zone.Data.Rules.ForecastRange);

    /// <summary>The weather's warnings for the visor, nearest first; none at all without a forecast reaching you.</summary>
    public IReadOnlyList<WarningEntry> WeatherWarnings()
    {
        _warnings.Clear();
        if (ForecastReaches) Zone.Weather.Sim.GetWarnings(_warnings, Local?.Body.WorldFeet ?? Vector3.Zero);
        return _warnings;
    }

    // ---- The keyboard and mouse ----------------------------------------------------------------

    static readonly Key[] Watched =
    {
        Key.W, Key.A, Key.S, Key.D, Key.Space, Key.Ctrl, Key.Shift, Key.Q, Key.E, Key.M, Key.Z,
    };

    /// <summary>
    /// Reads the real keyboard every tick, as play does. On whenever <see cref="Interactive"/> is;
    /// a test turns it on to press real keys through the engine's input (and off again before its
    /// script holds keys itself, since the keyboard's state overwrites them).
    /// </summary>
    public bool Keyboard;

    /// <summary>The view turned by a tick's mouse movement, at your sensitivity, the pitch held short of straight up and down.</summary>
    void Turn(Survivor s, Controls c)
    {
        Vector2 turn = LookTurn(c);
        s.Yaw -= turn.X;
        s.Pitch = Mathf.Clamp(s.Pitch - turn.Y, -1.5f, 1.5f);
    }

    void PollKeyboard()
    {
        // Each held action by the key bound to it; the modifiers themselves too, for the menus' Shift- and Ctrl-clicks.
        KeyBindings keys = Settings.Keys;
        foreach (Key k in Watched) Controls.Hold(k, Input.IsPhysicalKeyPressed(keys.BoundFor(k)));
        foreach (Key m in new[] { Key.Shift, Key.Ctrl, Key.Alt })
            if (Input.IsPhysicalKeyPressed(m)) Controls.Modifiers.Add(m);
            else Controls.Modifiers.Remove(m);
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        Controls.Primary = (captured || Menu.IsOpen) && Input.IsMouseButtonPressed(MouseButton.Left);
        Controls.Secondary = (captured || Menu.IsOpen) && Input.IsMouseButtonPressed(MouseButton.Right);
        Controls.Mouse = Menu.ToVirtual(GetViewport().GetMousePosition());
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Interactive || Zone == null) return; // the start screen takes its own
        switch (e)
        {
            case InputEventMouseMotion motion when Input.MouseMode == Input.MouseModeEnum.Captured:
                Controls.Look += motion.Relative;
                break;
            case InputEventMouseButton { Pressed: true } button:
                if (Input.MouseMode != Input.MouseModeEnum.Captured && !Menu.IsOpen)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                    break;
                }
                if (button.ButtonIndex == MouseButton.Left) Controls.PrimaryPressed = true;
                else if (button.ButtonIndex == MouseButton.Right) Controls.SecondaryPressed = true;
                else if (button.ButtonIndex == MouseButton.WheelUp) Controls.Wheel--;
                else if (button.ButtonIndex == MouseButton.WheelDown) Controls.Wheel++;
                break;
            case InputEventMouseButton { Pressed: false } release:
                if (release.ButtonIndex == MouseButton.Left) Controls.PrimaryReleased = true;
                else if (release.ButtonIndex == MouseButton.Right) Controls.SecondaryReleased = true;
                break;
            case InputEventKey { Pressed: true } key:
                // A focused filter box on the menu takes printable keys and backspace (repeats too).
                if (Menu.IsOpen && Slice.Items.ItemViews.Focused != null && key.PhysicalKeycode is not (Key.Escape or Key.Tab))
                {
                    if (key.PhysicalKeycode == Key.Backspace) Controls.Backspaces++;
                    else if (key.Unicode > 31) Controls.Type(char.ConvertFromUtf32((int)key.Unicode));
                    break;
                }
                if (key.Echo) break;
                Press(key.PhysicalKeycode);
                break;
        }
    }

    // ---- The camera -----------------------------------------------------------------------------

    bool _menuWasOpen;

    public override void _Process(double delta)
    {
        Slice.Ui.ItemIcons.Step();
        if (Zone == null) return; // the start screen is up
        KeepSettingsApplied();
        if (Interactive)
        {
            var want = Menu.IsOpen ? Input.MouseModeEnum.Visible : _menuWasOpen ? Input.MouseModeEnum.Captured : Input.MouseMode;
            _menuWasOpen = Menu.IsOpen; // the moment the menu closes, by any means, aim is back
            if (Input.MouseMode != want) Input.MouseMode = want;
        }
        Worlds.ShareUploads(Pacer.Room); // what the frame's pace leaves room for, shared by the worlds that draw (collision arrives on ticks)
        if (Local == null) return;
        LoadAhead(delta);
        KeepHoloTables();
        Local.Body.ViewLead = ViewLead();
        PoseFigure(delta);
        // Seen from outside, the whole figure; in first person only seated (its lap under the view), and never the head the eye is in.
        bool outside = ThirdPerson || FixedCamera != null;
        Camera.SetCullMaskValue(Slice.Player.CharacterModel.BodyLayer, outside || Local.Body.Seated != null);
        Camera.SetCullMaskValue(Slice.Player.CharacterModel.HeadLayer, outside);
        Camera.GlobalTransform = FixedCamera ?? View((float)delta);
        if (_mirror == null) AddChild(_mirror = new Slice.Vessels.MirrorView { Name = "Mirror" });
        _mirror.Look(Camera, Zone.Vessels);
    }

    /// <summary>The mirror one stands at, if any.</summary>
    Slice.Vessels.MirrorView _mirror;

    Vector3 _focusWas;
    double _focusFor;

    /// <summary>What streams round you is told how you're moving, however you are: on foot, by bike, in a vessel, or carried. It loads ahead of you.</summary>
    void LoadAhead(double delta)
    {
        if (!Zone.IsBuilt || Zone.Streamer == null) return; // (an orbit streams no ground)
        Vector3 focus = Focus();
        // Over the time since the focus last moved: it moves a physics tick at a time, so on a fast screen a frame
        // that saw no move and the next that saw a whole tick's made the heading (and the rings it leads) jitter
        // with the frame rate. The same easing a second, whatever the frame rate.
        _focusFor += delta;
        if (focus == _focusWas && _focusFor < 0.1) return;
        Vector3 moved = (focus - _focusWas) / (float)Math.Max(_focusFor, 0.001);
        float ease = 1f - MathF.Exp(-(float)_focusFor / 0.15f);
        _focusWas = focus;
        _focusFor = 0;
        if (moved.Length() > 400f || InSpace) moved = Vector3.Zero; // a seam or a crossing moved the frame, not you
        Vector3 heading = Zone.Streamer.Heading.Lerp(moved, ease);
        Zone.Streamer.Heading = heading;
        Zone.Infra.Heading = heading;
        if (Zone.Pois != null) Zone.Pois.Heading = heading;
    }

    /// <summary>Runs <see cref="Game.AfterPhysics"/> once the physics host (-10) and the world's logic (0) have stepped.</summary>
    sealed partial class AfterStep : Node
    {
        public Game Game;
        public override void _Ready() => ProcessPhysicsPriority = 5;
        public override void _PhysicsProcess(double delta) => Game.AfterPhysics((float)delta);
    }
}
