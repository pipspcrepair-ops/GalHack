using GalHack.Physics.Engine;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Structures;
using ShipHandling.Handling;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// A structure's live power (shared/Items' <see cref="StructurePower"/>): its devices draw from its capacitor bank (its
/// core's and its capacitors') by what they are doing, and its generators burn fuel from its storage to keep it charged. Out of power, its machines
/// stop, its lights go dark, its sealed rooms stop holding their air, its core's gravity fails, its shield drops, and a
/// flying ship loses thrust and falls. Its solar panels charge it by the sun on them before any fuel burns.
/// </summary>
public sealed partial class Vessel
{
    /// <summary>Its capacitor bank, generators and draw.</summary>
    public StructurePower Power { get; private set; }

    /// <summary>Power to its devices: switched on, and power to give (charge, the sun, or a generator with fuel), however short it runs.</summary>
    public bool Powered => PowerOn && Power.Live;

    System.Func<PowerState, Int3, Block, double> _doing;

    /// <summary>The galaxy clock at its last power tick (NaN till its first: a structure starts with no time behind it).</summary>
    double _powerAt = double.NaN;

    /// <summary>
    /// One tick of its power at <paramref name="clock"/> (the galaxy clock), by its holder's tick: what its devices draw and its generators
    /// burn over the clock's step since the last, in one step, as though they stood as they do now (T3.2 orders a long gap's events)
    /// (<paramref name="free"/>: its generators burn nothing, in Creative and with an NPC flying it). What holds it up gets the share met of what is paid
    /// first, its push and its turn the share met of the rest; its core's gravity holds while it has power (<see cref="GravityHolds"/>).
    /// </summary>
    public void TickPower(double clock, bool free)
    {
        double dt = double.IsNaN(_powerAt) ? 0 : System.Math.Max(0, clock - _powerAt);
        _powerAt = clock;
        _doing ??= Doing;
        Power.Sun = SunOnPanels();
        Power.ShieldsOn = SystemOn(StructureBar.Shields);
        Bar.Cool(dt);
        TickRooms();
        RunMoving();
        Structure.TickSpools((float)dt); // its parts' spin, on the sim's tick (the mesh only turns them by their clocks)
        Power.Tick(dt, PowerOn && !IsWreck && Structure.Core != null, free, _doing);
        _healing.Clear();
        ShowSends();
        if (Flight != null) (Flight.LiftPower, Flight.Power) = Powered ? ((float)Power.Held, (float)Power.Supply) : (0f, 0f);
        bool gravity = GravityHolds;
        if (Body.Core != null && Body.Core.On != gravity)
        {
            Body.Core.On = gravity;
            Cabin.SetGravity(Body.Core);
        }
    }

    /// <summary>
    /// The share of full sun on its panels: the sun's height here (day, night and latitude), less what the cloud over it
    /// takes, or the weather's own cut there where that is deeper (a dust storm's murk, only inside the storm).
    /// </summary>
    double SunOnPanels()
    {
        if (Power.SolarMW <= 0 || Zone.Sky == null) return 0;
        double sun = System.Math.Clamp(Zone.ToSunAt(Body.WorldPosition.ToGodot()).Y, 0, 1); // the world's sun on it, not the sky's at the eye
        Weather.Model.Conditions air = Slice.Surface.SurfaceWeather.AirAt(Zone.Weather.Sim, Body.WorldPosition.ToGodot());
        return sun * System.Math.Min(1 - Power.Rules.SolarCloudCut * System.Math.Clamp(air.CloudCover, 0, 1), System.Math.Clamp(air.Solar, 0, 1));
    }

    int _sendsAt = -1;
    double _sendMW;
    bool? _short;

    /// <summary>A send's power from its teleporters (their block's power, power.json "send"), MW; 0 with none.</summary>
    public double SendMW
    {
        get
        {
            if (_sendsAt == Structure.Version) return _sendMW;
            _sendsAt = Structure.Version;
            _sendMW = 0;
            foreach (var (_, b) in Structure.Working())
                if (Structure.TypeOf(b) is { IsTeleporter: true } t) _sendMW = System.Math.Max(_sendMW, -t.Power);
            return _sendMW;
        }
    }

    /// <summary>Its teleporters can send now: switched on, and its bank pays a send at once (no generator or sun pays it).</summary>
    public bool CanSend => PowerOn && !IsWreck && SendMW > 0 && Power.CanSend(SendMW);

    /// <summary>Its teleporters' pads show its bank short of a send (their other mode: red, a bolt lit), changed only as that does.</summary>
    void ShowSends()
    {
        if (SendMW <= 0 || _short == !CanSend) return;
        _short = !CanSend;
        FlagBlocks(t => t.IsTeleporter, BlockFlags.Alt, !CanSend, _ => true);
    }

    /// <summary>
    /// Its core's gravity holds: switched on, and power to give, however short (it is paid with its lift, so a hard fight never drops
    /// it): it fails in a brownout, and with nothing making power. A core's own charge gives out too little to hold it alone, so it
    /// takes a capacitor bank (owner, 12 Dec: "Gravity needs power, definitely").
    /// </summary>
    public bool GravityHolds => Structure.GravityOn && PowerOn && Power.Runs(-Structure.Catalogue.CoreType.Power);

    /// <summary>Flying under its own power: on the flight model and not landed.</summary>
    bool Flying => Flight != null && Structure.Mode != CoreMode.Base && Controller is { Frozen: false };

    /// <summary>The handling direction a thruster pushes the hull, by the structure direction it pushes toward.</summary>
    static readonly Direction[] Pushes = { Direction.Right, Direction.Left, Direction.Up, Direction.Down, Direction.Back, Direction.Forward };

    /// <summary>The handling direction a thruster block pushes the hull (away from its nozzle).</summary>
    public static Direction PushOf(Block b) => Pushes[(int)Orientations.ToWorld(b.Rot, Dir.NegZ)];

    /// <summary>What a device is doing now, 0 to 1, in a state its function draws in (power.json).</summary>
    double Doing(PowerState state, Int3 cell, Block b) => state switch
    {
        PowerState.Lifting => Flying ? Flight.Lifting[(int)PushOf(b)] : 0,
        PowerState.Throttle => Flying ? Flight.Throttle[(int)PushOf(b)] - Flight.Lifting[(int)PushOf(b)] : 0,
        PowerState.Turning => Flying ? Flight.Turning : 0,
        PowerState.Hovering => Flying ? Flight.Hovering : 0,
        PowerState.Lit => b.Off ? 0 : 1,
        PowerState.Working => SystemOn(StructureBar.Fabricators) && Machines.TryGetValue(cell, out Constructor c) && c.Works ? 1 : 0,
        PowerState.Seated => SeatTaken(cell) ? 1 : 0,
        PowerState.On => 1,
        PowerState.Airing => SystemOn(StructureBar.LifeSupport) ? 1 : 0,
        PowerState.Firing => Bar.Firing(cell) ? 1 : 0,
        PowerState.Up => Power.BubbleAt(cell) is { Up: true, Recharging: false } ? 1 : 0,
        PowerState.Recharging => Power.BubbleAt(cell) is { Recharging: true } ? 1 : 0,
        PowerState.Engaged => Power.Engaged(Structure.TypeOf(b).Function) ? 1 : 0,
        PowerState.Gravity => GravityHolds ? 1 : 0, // (on a bank that can't hold it, it takes nothing from what can run)
        PowerState.Healing => _healing.Contains(cell) ? 1 : 0,
        _ => 0,
    };

    int _movesAt = -1;
    readonly System.Collections.Generic.List<Int3> _moves = new();

    /// <summary>
    /// Every device with moving parts runs them while it works, and eases them still when it doesn't (owner, 17 Dec): all but the tools, guns and
    /// teleporters, whose trigger or send runs theirs.
    /// </summary>
    void RunMoving()
    {
        if (_movesAt != Structure.Version)
        {
            _movesAt = Structure.Version;
            _moves.Clear();
            foreach (var (cell, b) in Structure.Devices())
                if (Spooling.Of(Structure.LookOf(b)) is { Worked: false }) _moves.Add(cell);
        }
        foreach (Int3 cell in _moves) Structure.SpinInput(cell, Works(cell, Structure.Get(cell)));
    }

    /// <summary>What its devices' displays show, each from the figure the sim keeps, to a two-hundredth (a bar shows no finer).</summary>
    public Readouts Readouts
    {
        get
        {
            static float Share(double part, double whole) => whole <= 0 ? 0f : (float)(System.Math.Round(System.Math.Clamp(part / whole, 0, 1) * 200) / 200);
            float Spool(string drive) => Share(Power.Engaged(drive) ? Power.SpoolShare : 0, 1);
            return new(Share(Power.ChargeMJ, Power.CapacityMJ), Share(Power.OutputMW, Power.GeneratorMW), Share(AirLevel, 1),
                Share(Power.ShieldsOn ? Power.ShieldHp : 0, Power.ShieldMaxHp), Spool("warp-drive"), Spool("fold-drive"), Power.Low);
        }
    }

    /// <summary>A device at work now: powered, whole, switched on; and a fabricator only while it makes something.</summary>
    public bool Works(Int3 cell, in Block b) => Powered && !b.Broken && !b.Off && Structure.TypeOf(b).Function switch
    {
        "constructor" => SystemOn(StructureBar.Fabricators) && Machines.TryGetValue(cell, out Constructor c) && c.Works,
        "life-support" => SystemOn(StructureBar.LifeSupport),
        "shield" => SystemOn(StructureBar.Shields),
        _ => true,
    };

    /// <summary>Its cryopods healing someone since its last power tick, by anchor: each draws its power (power.json "healing").</summary>
    readonly System.Collections.Generic.HashSet<Int3> _healing = new();

    /// <summary>One of its cryopods healing someone now: it draws its power at the next power tick.</summary>
    public void Healing(Int3 anchor) => _healing.Add(anchor);

    bool SeatTaken(Int3 cell)
    {
        foreach (Int3 c in Roles.Seated.Values)
            if (c == cell) return true;
        return false;
    }
}
