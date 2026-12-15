using DiegeticUi.Screens;
using DiegeticUi.Theme;
using Godot;
using PlanetSurface.Skies;
using Slice.Orbit;

namespace GalHack.Orrery;

/// <summary>The game's holo-table (shared/Orrery/HoloTable.cs): its rim screen, pictograms and values only, never names.</summary>
public partial class HoloTable
{
    /// <summary>The game whose jump target and warp the rim shows.</summary>
    public Slice.Game.Game Game { get; init; }

    partial void Furnish()
    {
        if (Game == null) return;
        var rim = new WorldScreen
        {
            Name = "Rim", Pixels = new Vector2I(640, 360), SizeMeters = new Vector2(0.64f, 0.36f), Pickable = false, MovesCamera = false, Bezel = 0.03f,
            // Laid back on the table's top at its near edge: its foot on the glass (y 1.035, 0.14 m in from the rim), never hanging off it.
            Position = new Vector3(0, 1.15f, TableRadius - 0.19f), RotationDegrees = new Vector3(-52, 0, 0),
        };
        AddChild(rim);
        rim.SetContent(new OrreryRim(Game));
    }
}

/// <summary>
/// The rim: the target's kind as a glyph, its distance, the warp cells and the trip; the drive's state as chevrons (grey idle or
/// refused, struck through when refused; amber spooling, its spool as a ring and its seconds; holo-blue in the tunnel).
/// </summary>
public partial class OrreryRim : Control
{
    readonly Slice.Game.Game _game;
    string _shown;

    public OrreryRim(Slice.Game.Game game) => _game = game;

    Spaceflight Flight => _game.Spaceflight;

    public override void _Process(double delta)
    {
        string now = Reading();
        if (now == _shown) return;
        _shown = now;
        QueueRedraw();
    }

    string Reading()
    {
        Jump j = Flight.Jumping;
        WarpRoute r = Flight.Target?.Body is { } b ? Flight.Route(b) : null;
        return $"{Flight.Target?.Body?.Name}|{Flight.Target?.Star}|{r?.Au:0.0}|{r?.Cells}|{r?.TripSeconds:0}|{r?.Refusal != null}|{j?.Now}|{j?.Running}|{j?.Spooled:0.00}";
    }

    public override void _Draw()
    {
        Palette c = UiTheme.Colors;
        Vector2 size = Size;
        DrawRect(new Rect2(Vector2.Zero, size), new Color(c.Glass, 0.92f));
        Font font = UiTheme.Mono;
        Orbiter body = Flight.Target?.Body;
        // Three columns: the target's kind, its values, the drive.
        var at = new Vector2(size.X * 0.12f, size.Y * 0.5f);
        float r = size.X * 0.08f;
        if (body == null) Dashed(at, r, c.Text);
        else Glyph(body.Kind, at, r, c.Holo);
        // Its distance, the cells it burns, the trip.
        if (body != null)
        {
            WarpRoute route = Flight.Route(body);
            float x = size.X * 0.25f;
            DrawString(font, new Vector2(x, size.Y * 0.4f), $"{route.Au:0.00} AU", HorizontalAlignment.Left, -1, 40, c.Text);
            DrawRect(new Rect2(x, size.Y * 0.58f, 22, 34), c.Accent2);                     // a warp cell
            DrawRect(new Rect2(x + 7, size.Y * 0.58f - 5, 8, 5), c.Accent2);
            DrawString(font, new Vector2(x + 32, size.Y * 0.58f + 30), $"{route.Cells}", HorizontalAlignment.Left, -1, 34, c.Text);
            Clock(new Vector2(x + 132, size.Y * 0.58f + 17), 16, c.Text);                  // the trip
            DrawString(font, new Vector2(x + 154, size.Y * 0.58f + 30), $"{route.TripSeconds:0} s", HorizontalAlignment.Left, -1, 34, c.Text);
        }
        // The drive.
        Jump j = Flight.Jumping;
        bool spooling = j?.Now == Jump.Stage.Spool, tunnel = j?.Running == true && !spooling;
        bool refused = !spooling && !tunnel && (body == null || Flight.Route(body).Refusal != null);
        Color drive = spooling ? c.Accent2 : tunnel ? c.Holo : new Color(c.Text, 0.45f);
        var centre = new Vector2(size.X * 0.84f, size.Y * 0.45f);
        Chevrons(centre, size.X * 0.06f, drive);
        if (refused) DrawLine(centre + new Vector2(-r, r), centre + new Vector2(r, -r), c.Danger, 6);
        if (spooling)
        {
            DrawArc(centre, r * 1.15f, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * (float)j.Spooled, 48, c.Accent2, 6);
            double left = j.Carrier?.Power.SpoolLeft ?? 0;
            DrawString(font, centre + new Vector2(-r * 0.8f, r * 1.9f), $"{left:0} s", HorizontalAlignment.Left, -1, 30, c.Accent2);
        }
    }

    void Glyph(OrbiterKind kind, Vector2 at, float r, Color colour)
    {
        switch (kind)
        {
            case OrbiterKind.Star:
                DrawCircle(at, r * 0.55f, colour);
                for (int i = 0; i < 8; i++)
                {
                    Vector2 d = Vector2.Right.Rotated(i * Mathf.Tau / 8);
                    DrawLine(at + d * r * 0.7f, at + d * r, colour, 5);
                }
                break;
            case OrbiterKind.GasGiant:
                DrawCircle(at, r * 0.7f, colour);
                DrawSetTransform(at, -0.35f, new Vector2(1, 0.32f));
                DrawArc(Vector2.Zero, r * 1.15f, 0, Mathf.Tau, 48, colour, 6);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                break;
            case OrbiterKind.Moon:
                DrawArc(at, r, 0, Mathf.Tau, 48, new Color(colour, 0.5f), 3);
                DrawCircle(at + Vector2.Right.Rotated(-0.8f) * r, r * 0.35f, colour);
                DrawCircle(at, r * 0.2f, new Color(colour, 0.5f));
                break;
            case OrbiterKind.Belt:
                for (int i = 0; i < 9; i++) DrawCircle(at + Vector2.Right.Rotated(i * Mathf.Tau / 9) * r * 0.85f, r * 0.12f, colour);
                break;
            default:
                DrawCircle(at, r * 0.7f, colour);
                break;
        }
    }

    void Dashed(Vector2 at, float r, Color colour)
    {
        for (int i = 0; i < 12; i += 2) DrawArc(at, r * 0.7f, i * Mathf.Tau / 12, (i + 1) * Mathf.Tau / 12, 8, new Color(colour, 0.5f), 4);
    }

    void Clock(Vector2 at, float r, Color colour)
    {
        DrawArc(at, r, 0, Mathf.Tau, 32, colour, 3);
        DrawLine(at, at + new Vector2(0, -r * 0.75f), colour, 3);
        DrawLine(at, at + new Vector2(r * 0.55f, 0), colour, 3);
    }

    void Chevrons(Vector2 at, float r, Color colour)
    {
        foreach (float dx in new[] { -0.6f, 0.4f })
        {
            Vector2 tip = at + new Vector2((dx + 0.6f) * r, 0);
            DrawLine(tip + new Vector2(-r, -r), tip, colour, 8);
            DrawLine(tip + new Vector2(-r, r), tip, colour, 8);
        }
    }
}
