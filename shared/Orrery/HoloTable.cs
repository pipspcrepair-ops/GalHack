using System.Collections.Generic;
using DiegeticUi.Theme;
using Godot;

namespace GalHack.Orrery;

/// <summary>What a holo-table shows a body as.</summary>
public enum OrreryKind { Star, World, GasGiant, Moon, Belt, Station, Unknown }

/// <summary>
/// A body on a holo-table: what it is, its colour, its drawn radius (m, exaggerated: worlds are what you pick), the radius of its
/// orbit on the table round its parent (m; 0 for the star), whether it is known, and what it circles on the table (null: the star).
/// </summary>
public sealed record OrreryBody(object Key, OrreryKind Kind, Color Colour, float Radius, float Orbit, bool Known, OrreryBody Parent = null);

/// <summary>What a holo-table projects: one star system's bodies where they are now, you, and the one picked.</summary>
public interface IOrrery
{
    /// <summary>The bodies, star first, each after its parent. A new list is a new system: the table rebuilds.</summary>
    IReadOnlyList<OrreryBody> Bodies { get; }

    /// <summary>Where a body is now on the table's orbital plane, m from the star.</summary>
    Vector3 Where(OrreryBody body);

    /// <summary>Where you are on the plane and which way you head (radians about up), or null where it shows no "you".</summary>
    (Vector3 At, float Yaw)? You { get; }

    /// <summary>The body picked, or null.</summary>
    OrreryBody Selected { get; }

    void Select(OrreryBody body);

    /// <summary>What floats over a body (null: over you), or null for nothing.</summary>
    string Label(OrreryBody body);
}

/// <summary>
/// The holo-table: a pedestal projecting a star system as glowing light. Known worlds are bright; unknown contacts are dim violet.
/// The ring of light is a cursor that slides over the orbital plane and snaps round the world under it; the picked world wears a
/// turning ring and a drop line to the glass. Its host adds the rest (<see cref="Furnish"/>): how it is used, and its rim screen.
///
/// Local space: the origin is on the floor at the pedestal's foot; the user approaches from +Z, where the rim screen faces.
/// </summary>
public partial class HoloTable : Node3D
{
    public const float HoloY = 1.5f;      // height of the orbital plane
    public const float TableRadius = 1.05f;
    /// <summary>How far the projection reaches from the column's axis, m: the furthest orbit sits inside it.</summary>
    public const float Reach = 0.85f;

    public IOrrery Map { get; init; }

    /// <summary>Whether the node draws its own pedestal; false where the pedestal is a block that draws (and collides) itself.</summary>
    public bool Pedestal { get; init; } = true;

    public bool InUse { get; private set; }

    /// <summary>The world under the cursor, or null.</summary>
    public OrreryBody Hovered { get; private set; }

    readonly Dictionary<OrreryBody, (Node3D Node, float Radius, Label3D Label)> _bodies = new();
    IReadOnlyList<OrreryBody> _built;
    Node3D _holo, _you;
    Label3D _youLabel;
    MeshInstance3D _cursor, _selection, _dropLine;
    ShaderMaterial _cursorMaterial;

    /// <summary>The host's part: how the table is used, and its rim screen.</summary>
    partial void Furnish();

    public override void _Ready()
    {
        if (Pedestal) BuildPedestal();
        BuildEmitter();
        BuildHologram();
        Furnish();
    }

    void BuildPedestal()
    {
        var cream = new StandardMaterial3D { AlbedoColor = new Color("e9dfc4"), Roughness = 0.7f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color("23252e"), Roughness = 0.5f, Metallic = 0.3f };
        var orange = new StandardMaterial3D { AlbedoColor = new Color("e85d04"), Roughness = 0.6f };
        Add(new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.9f, Height = 0.8f }, cream, new Vector3(0, 0.4f, 0));
        Add(new CylinderMesh { TopRadius = TableRadius, BottomRadius = 0.8f, Height = 0.16f }, cream, new Vector3(0, 0.88f, 0));
        Add(new CylinderMesh { TopRadius = TableRadius + 0.04f, BottomRadius = TableRadius + 0.04f, Height = 0.07f }, orange, new Vector3(0, 0.99f, 0));
        Add(new CylinderMesh { TopRadius = 0.92f, BottomRadius = 0.92f, Height = 0.02f }, dark, new Vector3(0, 1.025f, 0));
        Add(new CylinderMesh { TopRadius = 0.92f, BottomRadius = 0.92f, Height = 0.08f }, dark, new Vector3(0, 0.04f, 0));
    }

    /// <summary>The emitter: rings of light on the glass, and the faintest column up to the map.</summary>
    void BuildEmitter()
    {
        foreach (float r in new[] { 0.22f, 0.45f, 0.68f, 0.88f })
            Add(Ring(r, 0.006f), Holo(UiTheme.Colors.Holo, 0.7f, body: 1, rim: 0, scan: 0), new Vector3(0, 1.038f, 0));
        Add(new CylinderMesh { TopRadius = 0.88f, BottomRadius = 0.88f, Height = 0.42f, RadialSegments = 48, CapTop = false, CapBottom = false },
            Holo(UiTheme.Colors.Holo, 0.05f, body: 0.05f, rim: 0.5f, scan: 0.7f), new Vector3(0, 1.25f, 0));
        AddChild(new OmniLight3D { Position = new Vector3(0, 1.4f, 0), LightColor = UiTheme.Colors.Holo, LightEnergy = 0.9f, OmniRange = 3.5f });
    }

    void BuildHologram()
    {
        _holo?.QueueFree();
        _bodies.Clear();
        _figures.Clear();
        _built = Map.Bodies;
        _holo = new Node3D { Name = "Hologram", Position = new Vector3(0, HoloY, 0) };
        AddChild(_holo);
        Color holo = UiTheme.Colors.Holo, dark = new("8b6fb3");

        foreach (OrreryBody body in _built)
        {
            bool known = body.Known;
            Color colour = known ? body.Colour : dark;
            var node = new Node3D { Name = $"Body{_bodies.Count}" };
            _holo.AddChild(node);
            if (body.Orbit > 0) // the orbit line round the body's parent (the star's is the projection's centre)
                (body.Parent != null && _bodies.TryGetValue(body.Parent, out var parent) ? parent.Node : _holo).AddChild(new MeshInstance3D
                {
                    Mesh = Ring(body.Orbit, body.Kind == OrreryKind.Belt ? 0.012f : 0.0035f),
                    MaterialOverride = Holo(known ? holo : dark, known ? 0.55f : 0.3f, body: 1, rim: 0, scan: 0),
                });
            float radius = body.Radius;
            Label3D label = null;
            if (body.Kind != OrreryKind.Belt) // a belt is its band alone
            {
                Mesh mesh = body.Kind == OrreryKind.Station
                    ? new BoxMesh { Size = Vector3.One * radius * 1.2f }
                    : new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 24, Rings = 12 };
                var view = new MeshInstance3D
                {
                    Mesh = mesh,
                    MaterialOverride = Holo(colour, known ? (body.Kind == OrreryKind.Star ? 2.2f : 1.3f) : 0.6f,
                        body: body.Kind == OrreryKind.Star ? 0.9f : 0.3f, rim: 1.8f),
                };
                if (body.Kind == OrreryKind.Station) view.RotationDegrees = new Vector3(45, 0, 35);
                node.AddChild(view);
                if (body.Kind == OrreryKind.GasGiant)
                    node.AddChild(new MeshInstance3D
                    {
                        Mesh = Ring(radius * 1.75f, radius * 0.35f),
                        MaterialOverride = Holo(colour, 0.22f, body: 1, rim: 0, scan: 0.3f),
                        RotationDegrees = new Vector3(18, 0, 10),
                    });
                label = new Label3D
                {
                    Font = UiTheme.Label3D,
                    FontSize = 44,
                    PixelSize = 0.0009f,
                    OutlineSize = 6,
                    OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.6f),
                    Modulate = known ? colour.Lightened(0.6f) : dark.Lightened(0.3f),
                    RenderPriority = 2,         // after the additive glow of the worlds, so labels stay crisp
                    OutlineRenderPriority = 1,
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    Shaded = false,
                    Position = new Vector3(0, radius + 0.045f, 0),
                };
                node.AddChild(label);
                AddFigure(label, node, radius + 0.045f, known ? colour : dark);
            }
            _bodies[body] = (node, radius, label);
        }

        // You are here: a small yellow arrowhead.
        _you = new Node3D { Name = "You" };
        _holo.AddChild(_you);
        _you.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.05f, 0.06f, 0.02f) },
            MaterialOverride = Holo(UiTheme.Colors.Accent2, 1.6f, body: 0.8f, rim: 1),
            RotationDegrees = new Vector3(-90, 0, 0),
        });
        _youLabel = new Label3D
        {
            Font = UiTheme.Label3D, FontSize = 36, PixelSize = 0.0009f, OutlineSize = 10,
            OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.85f),
            Modulate = UiTheme.Colors.Accent2, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false,
            Position = new Vector3(0, -0.06f, 0),
        };
        _you.AddChild(_youLabel);
        AddFigure(_youLabel, _you, -0.06f, UiTheme.Colors.Accent2);

        _selection = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 48, RingSegments = 6 },
            MaterialOverride = Holo(UiTheme.Colors.Accent2, 1.4f, body: 1, rim: 0, scan: 0),
            Visible = false,
        };
        _holo.AddChild(_selection);
        _dropLine = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.003f, BottomRadius = 0.003f, Height = 1 },
            MaterialOverride = Holo(UiTheme.Colors.Accent2, 0.8f, body: 1, rim: 0),
            Visible = false,
        };
        _holo.AddChild(_dropLine);

        _cursorMaterial = Holo(UiTheme.Colors.Text, 1.6f, body: 1, rim: 0, scan: 0);
        _cursor = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1f, Rings = 40, RingSegments = 6 },
            MaterialOverride = _cursorMaterial,
            Visible = InUse,
        };
        _holo.AddChild(_cursor);
    }

    public override void _Process(double delta)
    {
        if (!ReferenceEquals(_built, Map.Bodies)) BuildHologram();
        foreach (var (body, (node, _, label)) in _bodies)
        {
            node.Position = Map.Where(body);
            if (label != null) label.Text = Map.Label(body) ?? "";
        }
        _you.Visible = Map.You is not null;
        if (Map.You is var (at, yaw))
        {
            _you.Position = at + Vector3.Up * 0.03f;
            _you.Rotation = new Vector3(0, yaw, 0);
        }
        _youLabel.Text = Map.Label(null) ?? "";
        KeepApart((float)delta);

        OrreryBody selected = Map.Selected;
        _selection.Visible = _dropLine.Visible = selected != null && _bodies.ContainsKey(selected);
        if (_selection.Visible)
        {
            var (node, radius, _) = _bodies[selected];
            float r = radius + 0.035f;
            _selection.Position = node.Position;
            _selection.Scale = Vector3.One * r;
            _selection.RotateY((float)delta * 1.5f);
            _dropLine.Position = node.Position + Vector3.Down * (HoloY - 1.04f) / 2;
            _dropLine.Scale = new Vector3(1, HoloY - 1.04f, 1);
        }
    }

    /// <summary>Where a body's light is drawn now, in the world.</summary>
    public Vector3 Shown(OrreryBody body) => _bodies.TryGetValue(body, out var b) ? b.Node.GlobalPosition : GlobalPosition;

    public void SetInUse(bool inUse)
    {
        InUse = inUse;
        if (_cursor != null) _cursor.Visible = inUse;
        if (!inUse) Hovered = null;
    }

    /// <summary>The cursor follows a look; with <paramref name="pick"/> (a click), the world under it is picked.</summary>
    public void Point(Vector3 origin, Vector3 direction, bool pick)
    {
        Hovered = Pick(origin, direction);
        if (Hovered != null)
        {
            var (node, radius, _) = _bodies[Hovered];
            _cursor.Position = node.Position;
            _cursor.Scale = Vector3.One * (radius + 0.06f);
        }
        else
        {
            // Off any world: the ring rides the orbital plane under the cursor.
            Vector3 o = _holo.ToLocal(origin), d = _holo.GlobalBasis.Inverse() * direction;
            if (Mathf.Abs(d.Y) > 1e-4f)
            {
                Vector3 p = o + d * (-o.Y / d.Y);
                p.Y = 0;
                _cursor.Position = p.LimitLength(Reach);
            }
            _cursor.Scale = Vector3.One * 0.035f;
        }
        _cursorMaterial.SetShaderParameter("tint", Hovered != null ? UiTheme.Colors.Accent2 : UiTheme.Colors.Text);
        if (pick && Hovered != null) Map.Select(Hovered);
    }

    /// <summary>The nearest world whose pick sphere the ray passes through, or null.</summary>
    public OrreryBody Pick(Vector3 origin, Vector3 direction)
    {
        OrreryBody best = null;
        float bestT = float.MaxValue;
        Vector3 dir = direction.Normalized();
        foreach (var (body, (node, radius, _)) in _bodies)
        {
            if (body.Kind == OrreryKind.Belt) continue; // a band, not a place
            float r = radius + 0.04f; // a little generous: small worlds are fiddly targets
            Vector3 oc = origin - node.GlobalPosition;
            float b = oc.Dot(dir), c = oc.LengthSquared() - r * r, disc = b * b - c;
            if (disc < 0) continue;
            float t = -b - Mathf.Sqrt(disc);
            if (t > 0 && t < bestT)
            {
                best = body;
                bestT = t;
            }
        }
        return best;
    }

    // ---- Helpers ---------------------------------------------------------------------

    void Add(Mesh mesh, Material material, Vector3 position) =>
        AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = position });

    static ShaderMaterial Holo(Color tint, float intensity, float body = 0.25f, float rim = 1.6f, float scan = 0.45f)
    {
        var m = new ShaderMaterial { Shader = HoloShader };
        m.SetShaderParameter("tint", tint);
        m.SetShaderParameter("intensity", intensity);
        m.SetShaderParameter("body", body);
        m.SetShaderParameter("rim", rim);
        m.SetShaderParameter("scan", scan);
        return m;
    }

    static Shader _holoShader;
    static Shader HoloShader => _holoShader ??= GD.Load<Shader>("res://shaders/hologram.gdshader");

    /// <summary>A flat annulus in the XZ plane: an orbit line, or a planet's rings.</summary>
    static ArrayMesh Ring(float radius, float halfWidth, int segments = 128)
    {
        var verts = new Vector3[(segments + 1) * 2];
        var normals = new Vector3[verts.Length];
        var indices = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.Tau / segments;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            verts[i * 2] = dir * (radius - halfWidth);
            verts[i * 2 + 1] = dir * (radius + halfWidth);
            normals[i * 2] = normals[i * 2 + 1] = Vector3.Up;
            if (i == segments) break;
            int k = i * 6, v = i * 2;
            (indices[k], indices[k + 1], indices[k + 2]) = (v, v + 1, v + 2);
            (indices[k + 3], indices[k + 4], indices[k + 5]) = (v + 1, v + 3, v + 2);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
