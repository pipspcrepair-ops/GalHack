using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Start;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// A locker block's two screens in play (its look draws their panes, <see cref="Looks.LockerFace"/>): its owner's number in counted
/// marks on the marks' pane, none when it is nobody's (no numeral; owner, 15 Dec: "the block numbers we have for our symbols"); and
/// its status lamp's readout on the lamp's pane, red while it is sealed to the sleeper looking, green while it opens to them. Each
/// stands <see cref="DeviceDetail.OnPane"/> off its pane (never on it). Every locker block has one, made with the block and gone with it.
/// </summary>
public partial class LockerFace : Node3D
{
    /// <summary>How far proud of its pane what is drawn on it stands, m.</summary>
    const float Proud = DeviceDetail.OnPane;

    public Vessel Vessel { get; private set; }
    public Int3 Cell { get; private set; }

    /// <summary>Its owner's marks (null: nobody's), and the readout's colour as drawn (open to the one looking: green).</summary>
    public Node3D Marks { get; private set; }
    public bool ShowsOpen { get; private set; }

    readonly StandardMaterial3D _ink = new() { AlbedoColor = new Color("cfefff"), Roughness = 0.6f, EmissionEnabled = true, Emission = new Color("cfefff"), EmissionEnergyMultiplier = 1.2f };
    readonly StandardMaterial3D _lamp = new() { EmissionEnabled = true, EmissionEnergyMultiplier = 1.8f };
    ulong? _owner;
    bool? _open;

    /// <summary>The face of the locker block anchored at <paramref name="cell"/>, under <paramref name="at"/> at its block's bottom middle, facing out of its front.</summary>
    public static LockerFace On(Vessel v, Int3 cell, Node3D at)
    {
        Structure s = v.Structure;
        s.TryGet(cell, out Block b);
        Mat3 turn = Orientations.Matrix(b.Rot);
        N.Vector3 up = turn.Apply(N.Vector3.UnitY), front = turn.Apply((s.LookOf(b).Front ?? Dir.NegZ).Normal());
        N.Vector3 foot = s.PointOf(cell, b, new N.Vector3(0f, -0.5f, 0f)) * s.Grid.CellSize;
        var face = new LockerFace { Name = "LockerFace", Vessel = v, Cell = cell };
        at.AddChild(face);
        face.Transform = new Transform3D(Basis.LookingAt(front.ToGodot(), up.ToGodot()), foot.ToGodot());
        // The lamp's readout on its pane (the face local: the sheet turned round, -z out of the front, the sheet's x to -x).
        var readout = new MeshInstance3D { Name = "Readout", Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.025f, Proud) }, MaterialOverride = face._lamp };
        readout.Position = OnPane(Looks.LockerLampU, Looks.LockerLampV) + new Vector3(0f, 0f, -Proud / 2f);
        face.AddChild(readout);
        return face;
    }

    /// <summary>A point on a screen's pane (its back, a pane's depth into the face), from the sheet's (u, v) on the face.</summary>
    static Vector3 OnPane(float u, float v) => new(0.5f - u, v, 0.5f - (Looks.LockerFace - DeviceDetail.PaneDepth));

    public override void _Process(double delta) => Refresh();

    /// <summary>Its marks and readout brought up to date: whose it is, and whether it opens to the sleeper looking.</summary>
    public void Refresh()
    {
        Game.Game game = Vessel.Zone.Game;
        if (game == null) return;
        ulong owner = Vessel.OwnerOf(Cell);
        bool open = Vessel.OpensTo(Cell, game.Local);
        if (owner != _owner)
        {
            _owner = owner;
            int number = game.NumberOf(owner);
            Marks?.QueueFree();
            Marks = number > 0 ? CountedMarks.Build(number, 0.05f, Proud, _ink) : null;
            if (Marks != null)
            {
                Marks.Position = OnPane(Looks.LockerMarksU, Looks.LockerMarksV);
                AddChild(Marks);
            }
        }
        if (open != _open)
        {
            _open = open;
            ShowsOpen = open;
            Color c = open ? new Color("38b000") : new Color("c1121f");
            _lamp.AlbedoColor = c;
            _lamp.Emission = c;
        }
    }
}
