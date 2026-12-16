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
/// In-world screens on the things that make things: one on every placed survival constructor, on a mast at its front, and one
/// in the display of every constructor block of a base whose look draws one, filling the display's window in its front face
/// (<see cref="DeviceDetail.DisplayOn"/>; a look with no window has no screen): nothing stands past the block (owner, 12 Dec:
/// "no extraneous details outside the defined block"). Each hosts the very panel the Tab menu's CORE tab shows
/// (<see cref="ConstructorSection"/>), used by looking at it: a cursor sits where you aim (<see cref="ScreenPointer"/>) and the
/// left button clicks there instead of firing the tool. The Tab menu stays the main way in; these are the same controls where
/// the machine stands. A core has none (its settings are on the CORE tab).
/// </summary>
public partial class MachineScreens : Node3D
{
    public Game.Game Game;

    public ScreenPointer Pointer { get; private set; }

    /// <summary>The screens up now, by what they belong to.</summary>
    public IReadOnlyDictionary<(object owner, Int3 cell), Mounted> Screens => _screens;

    readonly Dictionary<(object owner, Int3 cell), Mounted> _screens = new();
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

    /// <summary>Puts up a screen on whatever has newly appeared and takes down those whose machine has gone or whose front is covered.</summary>
    public void Sync()
    {
        if (Game.Zone == null) return;
        var want = new HashSet<(object, Int3)>();
        foreach (Device d in Game.Zone.Devices)
        {
            if (d.Constructor == null) continue;
            var key = ((object)d, Int3.Zero);
            want.Add(key);
            if (!_screens.ContainsKey(key)) _screens[key] = OnDevice(d);
        }
        foreach (Vessel v in Game.Zone.Vessels)
        {
            if (!v.IsBase || v.IsWreck) continue;
            foreach (var (cell, machine) in v.Machines)
            {
                if (FrontCovered(v.Structure, cell) || ScreenOn(v.Structure, cell) is not var (glass, size)) continue;
                var key = ((object)v, cell);
                want.Add(key);
                Constructor c = machine;
                if (!_screens.ContainsKey(key)) _screens[key] = OnBlock(v, cell, glass, size, c);
            }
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

    /// <summary>
    /// A block's display glass in its structure's frame (metres): filling the display's window on its front,
    /// <see cref="DeviceDetail.OnPane"/> off its pane (never in the face's plane), +Z out of the face, and its size. Null: its look draws no display.
    /// </summary>
    public static (Transform3D Glass, Vector2 Size)? ScreenOn(Structure s, Int3 cell)
    {
        Block b = s.Get(cell);
        BlockType t = s.LookOf(b);
        if (t.Front is not Dir d || DeviceDetail.DisplayOn(t) is not var (u0, v0, u1, v1)) return null;
        float um = (u0 + u1) / 2f, vm = (v0 + v1) / 2f;
        N.Vector3 At(float u, float v) => s.PointOf(cell, b, DeviceDetail.OnFace(d, u, v, 0.5f)) * s.Grid.CellSize;
        N.Vector3 c = At(um, vm), across = At(u1, vm) - At(u0, vm), up = At(um, v1) - At(um, v0);
        Vector3 x = across.ToGodot().Normalized(), y = up.ToGodot().Normalized(), z = x.Cross(y);
        return (new Transform3D(new Basis(x, y, z), c.ToGodot() - z * (DeviceDetail.PaneDepth - DeviceDetail.OnPane)), new Vector2(across.Length(), up.Length()));
    }

    /// <summary>Is anything built against the block's front (any cell of that side), so its display is hidden?</summary>
    public static bool FrontCovered(Structure s, Int3 cell)
    {
        Block b = s.Get(cell);
        BlockType t = s.TypeOf(b);
        if (t.Front is not Dir front) return true;
        Int3 out_ = Orientations.ToWorld(b.Rot, front).Vec();
        var own = Footprint.Cells(cell, t, b.Rot).ToHashSet();
        return own.Any(c => !own.Contains(c + out_) && s.Has(c + out_));
    }

    /// <summary>A screen in the display of a base's constructor block, in the base's own frame (its node carries it).</summary>
    Mounted OnBlock(Vessel v, Int3 cell, Transform3D glass, Vector2 size, Constructor c)
    {
        var holder = new Node3D { Name = $"Screen{cell.X}_{cell.Y}_{cell.Z}", Transform = glass };
        v.Node.AddChild(holder);
        return Hang(holder, size, 0f, new ConstructorSection(Game, () => c, c.Def.Name.ToUpperInvariant(), "screen"), () => MachineState(c));
    }

    Mounted Hang(Node3D holder, Vector2 size, float bezel, IMenuSection section, System.Func<string> state)
    {
        var screen = new WorldScreen { Name = "Glass", Pixels = Pixels, SizeMeters = size, MovesCamera = false, Bezel = bezel, Prompt = "LOOK TO USE" };
        holder.AddChild(screen);
        var panel = new SectionPanel { Section = section, State = state };
        screen.SetContent(panel);
        return new Mounted { Screen = screen, Panel = panel, Holder = holder };
    }

    // What makes each panel look different (it redraws only then): the icons too, which render a few a frame.
    string MachineState(Constructor c) =>
        c == null ? "" : $"{c.Status}|{c.Version}|{c.Current?.Item.Id}|{(int)((c.Current?.Progress ?? 0) * 40)}|{c.Storage.Version}|{Game.Progress.Points}|{Game.Progress.State.Unlocked.Count}|{ItemIcons.Shared?.Count}";
}
