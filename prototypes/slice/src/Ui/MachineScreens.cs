using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Screens;
using DiegeticUi.Theme;
using GalHack.Items.Production;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Ui;

/// <summary>
/// The in-world screen of every placed survival constructor, on a mast at its front. A base's fabricators draw no display and have
/// none (owner, 17 Dec), nor has a core: the CORE tab runs them. Each hosts the very panel that tab shows
/// (<see cref="ConstructorSection"/>), used by looking at it: a cursor sits where you aim (<see cref="ScreenPointer"/>) and the
/// left button clicks there instead of firing the tool. The Tab menu stays the main way in; these are the same controls where
/// the machine stands.
/// </summary>
public partial class MachineScreens : Node3D
{
    public Game.Game Game;

    public ScreenPointer Pointer { get; private set; }

    /// <summary>The screens up now, by what they belong to.</summary>
    public IReadOnlyDictionary<Device, Mounted> Screens => _screens;

    readonly Dictionary<Device, Mounted> _screens = new();
    double _sync;
    bool _down;

    /// <summary>A screen and the panel on it.</summary>
    public sealed class Mounted
    {
        public WorldScreen Screen;
        public SectionPanel Panel;
        public Node3D Holder;
    }

    // Portrait, the constructor panel's shape: a survival constructor's is the largest display (DeviceDetail.DisplayMost).
    static readonly Vector2 Size = new(DeviceDetail.DisplayMost.X, DeviceDetail.DisplayMost.Y);
    static readonly Vector2I Pixels = new(624, 888);

    public override void _Ready()
    {
        Pointer = new ScreenPointer { Name = "Pointer", Camera = Game.Camera, Reach = 3f, QueryOf = () => Game.Drawn?.Query };
        AddChild(Pointer);
    }

    public override void _Process(double delta)
    {
        // The pointer has the mouse only on foot with the menu shut (the menu, a seat, death take it).
        Pointer.Enabled = Game.Survivor != null && Game.Survivor.Seated == null && !Game.Menu.IsOpen && !Game.Suit.Dead;
        _sync -= delta;
        if (_sync > 0) return;
        _sync = 0.5;
        Sync();
    }

    /// <summary>Puts up a screen on whatever has newly appeared and takes down those whose machine has gone.</summary>
    public void Sync()
    {
        if (Game.Zone == null) return;
        var want = new HashSet<Device>();
        foreach (Device d in Game.Zone.Devices)
        {
            if (d.Constructor == null) continue;
            want.Add(d);
            if (!_screens.ContainsKey(d)) _screens[d] = OnDevice(d);
        }
        foreach (var key in _screens.Keys.Where(k => !want.Contains(k)).ToList())
        {
            if (IsInstanceValid(_screens[key].Holder)) _screens[key].Holder.QueueFree();
            _screens.Remove(key);
        }
    }

    /// <summary>
    /// The buttons while your aim is on a screen: they click it, and nothing else fires. True
    /// while the cursor is on one (the game then leaves the tool and the build tool alone).
    /// </summary>
    public bool Use(Controls c)
    {
        if (Pointer.Target == null)
        {
            _down = false;
            return false;
        }
        bool shift = c.ModifierHeld(Key.Shift);
        if (c.PrimaryPressed && !_down)
        {
            _down = true;
            Pointer.HandleInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left, ShiftPressed = shift });
        }
        else if (_down && (c.PrimaryReleased || !c.Primary))
        {
            _down = false;
            Pointer.HandleInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, ShiftPressed = shift });
        }
        if (c.SecondaryPressed)
            Pointer.HandleInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        return true;
    }

    /// <summary>Where a widget on a screen's panel is, in the world (for aiming at it: a test, a hint).</summary>
    public static Vector3? WidgetPoint(Mounted m, string id)
    {
        if (m.Panel.RectOf(id) is not Rect2 r) return null;
        Vector2 pixel = m.Panel.Fit * r.GetCenter();
        return m.Screen.PixelToWorld(pixel);
    }

    // ---- Putting them up ------------------------------------------------------------------------

    /// <summary>A survival constructor's screen: on a little mast at the front of its top, at eye height (it is no building block).</summary>
    Mounted OnDevice(Device d)
    {
        var holder = new Node3D { Name = "Screen" };
        d.AddChild(holder);
        // In the device's own frame: its floor is y 0, its front faces -z.
        Transform3D local = ScreenMount.OnFace(new Vector3(0f, 0f, -0.3f), Vector3.Forward, 0f, tipBackDegrees: 8f, rise: 0.04f);
        holder.Transform = local;
        var mast = new StandardMaterial3D { AlbedoColor = new Color("1b263b"), Roughness = 0.7f };
        holder.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.5f, 0.05f) }, Position = new Vector3(0f, -Size.Y * 0.5f - 0.1f, -0.06f), MaterialOverride = mast });
        return Hang(holder, Size, 0.025f, new ConstructorSection(Game, () => d.Constructor, d.Label.ToUpperInvariant(), "screen"), () => MachineState(d.Constructor));
    }

    Mounted Hang(Node3D holder, Vector2 size, float bezel, IMenuSection section, System.Func<string> state)
    {
        var screen = new WorldScreen { Name = "Glass", Pixels = Pixels, SizeMeters = size, MovesCamera = false, Bezel = bezel, Prompt = "LOOK TO USE" };
        holder.AddChild(screen);
        var panel = new SectionPanel { Section = section, State = state };
        screen.SetContent(panel);
        return new Mounted { Screen = screen, Panel = panel, Holder = holder };
    }

    // What makes each panel look different (it redraws only then).
    string MachineState(Constructor c) =>
        c == null ? "" : $"{c.Status}|{c.Version}|{c.Current?.Item.Id}|{(int)((c.Current?.Progress ?? 0) * 40)}|{c.Storage.Version}|{Game.Progress.Points}|{Game.Progress.State.Unlocked.Count}";
}
