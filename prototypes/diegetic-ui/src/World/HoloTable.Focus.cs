using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Logic;
using DiegeticUi.Pages;
using DiegeticUi.Screens;
using DiegeticUi.Theme;
using Godot;
using Layers = DiegeticUi.World.Layers;

namespace GalHack.Orrery;

/// <summary>
/// The prototype's holo-table (shared/Orrery/HoloTable.cs): used like a screen (look, E). The view eases to an elevated framing;
/// a click on a world selects it, the rim screen describes it and the visor marks it.
/// </summary>
public partial class HoloTable : IFocusTarget
{
    public string Prompt => "STAR MAP";
    public bool MovesCamera => true;

    public WorldScreen Info { get; private set; }

    partial void Furnish()
    {
        var pick = new StaticBody3D { Name = "Pick", CollisionLayer = Layers.Pick, CollisionMask = 0 };
        pick.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = Reach, Height = 0.7f },
            Position = new Vector3(0, HoloY, 0),
        });
        pick.SetMeta("focus_target", this);
        AddChild(pick);

        Info = new WorldScreen
        {
            Name = "InfoScreen",
            Pixels = new Vector2I(HoloInfoPage.Width, HoloInfoPage.Height),
            SizeMeters = new Vector2(0.64f, 0.36f),
            Pickable = false,
            Bezel = 0.03f,
            Prompt = "STAR MAP",
            Position = new Vector3(0, 1.12f, TableRadius + 0.12f),
            RotationDegrees = new Vector3(-52, 0, 0),
        };
        AddChild(Info);
        Info.SetContent(new HoloInfoPage(((StarMapOrrery)Map).Stars));
    }

    public Transform3D FocusView(Camera3D camera)
    {
        Vector3 centre = ToGlobal(new Vector3(0, HoloY, 0));
        // Up and back from the near rim, tipped down enough to keep the rim screen in the frame.
        Vector3 eye = ToGlobal(new Vector3(0, HoloY + 0.75f, 1.75f));
        return new Transform3D(Basis.Identity, eye).LookingAt(centre + GlobalBasis * new Vector3(0, -0.32f, 0.45f), Vector3.Up);
    }

    public Rect2 ScreenRect(Camera3D camera)
    {
        var rect = new Rect2();
        int i = 0;
        foreach (float x in new[] { -Reach, Reach })
            foreach (float y in new[] { -0.1f, 0.2f })
                foreach (float z in new[] { -Reach, Reach })
                {
                    Vector3 p = ToGlobal(new Vector3(x, HoloY + y, z));
                    if (camera.IsPositionBehind(p)) return camera.GetViewport().GetVisibleRect();
                    Vector2 s = camera.UnprojectPosition(p);
                    rect = i++ == 0 ? new Rect2(s, Vector2.Zero) : rect.Expand(s);
                }
        return rect;
    }

    void IFocusTarget.Point(Vector3 origin, Vector3 direction, InputEvent e) =>
        Point(origin, direction, e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true });
}

/// <summary>The prototype's star map on a holo-table: map units to metres, names over known worlds, "?" over contacts.</summary>
public sealed class StarMapOrrery : IOrrery
{
    const float MapScale = 0.62f; // metres per map unit

    public StarMap Stars { get; }
    public IReadOnlyList<OrreryBody> Bodies { get; }

    public StarMapOrrery(StarMap stars)
    {
        Stars = stars;
        Bodies = stars.Bodies.Select(b => new OrreryBody(b, b.Kind switch
        {
            BodyKind.Star => OrreryKind.Star,
            BodyKind.GasGiant => OrreryKind.GasGiant,
            BodyKind.Station => OrreryKind.Station,
            BodyKind.Unknown => OrreryKind.Unknown,
            _ => OrreryKind.World,
        }, Paint.Rgb(b.Color), b.Kind == BodyKind.Star ? 0.09f : 0.034f + (float)b.Size * 0.7f, (float)b.Orbit * MapScale, b.Discovered)).ToList();
    }

    static Vector3 ToHolo((double X, double Y) p) => new((float)p.X * MapScale, 0, -(float)p.Y * MapScale);

    public Vector3 Where(OrreryBody body) => ToHolo(((Body)body.Key).PositionAt(Stars.Clock));
    public (Vector3 At, float Yaw)? You => (ToHolo(Stars.Ship.PositionAt(Stars.Clock)), (float)Stars.Ship.AngleAt(Stars.Clock));
    public OrreryBody Selected => Bodies.FirstOrDefault(b => b.Key == Stars.Selected);
    public void Select(OrreryBody body) => Stars.Select((Body)body.Key);
    public string Label(OrreryBody body) => body == null ? "YOU" : body.Known ? ((Body)body.Key).Name : "?";
}
