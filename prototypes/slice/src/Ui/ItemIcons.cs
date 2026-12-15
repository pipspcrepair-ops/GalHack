using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Structure = GalHack.Structures.Structure;

namespace Slice.Ui;

/// <summary>What kind of model an <see cref="IconModel"/> is.</summary>
public enum IconModelKind { Piece, Shape, Block }

/// <summary>
/// A model that is no item, for an icon: a deco piece, an armour shape (in iron plate), or a block type in a style
/// (its <see cref="Catalogue.StyledKey"/>: a door's size), each from its own mesh.
/// </summary>
public sealed record IconModel(IconModelKind Kind, string Id);

/// <summary>
/// Small 3D icons for items: each object's own model (a block's real mesh from building's mesher, a deco
/// piece's from the decorations library, and whatever <see cref="ItemModels"/> has a model for: the
/// tools and the scanner as they are held, the hover bike, the placed devices) rendered once in its
/// own tiny viewport, then kept as a plain texture; only ore, bars, parts, food and ammo, which
/// have no model of their own, get a simple stand-in by kind. A held, driven or placed model is
/// shown at one fixed angle: its front toward the right, a little toward you, from above, filling
/// the icon. Slots draw the texture, so a full bag costs nothing per frame. A headless run, which
/// cannot render, has no icons and the slots keep their text labels.
/// </summary>
public partial class ItemIcons : Node
{
    public const int Size = 96;

    /// <summary>The game's icon cache (set when the game builds).</summary>
    public static ItemIcons Shared;

    // Keyed by an item's id or an IconModel: a string never equals an IconModel, so the two never collide.
    readonly Dictionary<object, Texture2D> _done = new();
    readonly HashSet<object> _failed = new();
    readonly Queue<(object key, object of)> _waiting = new(); // of: the ItemDef or IconModel to render
    readonly HashSet<object> _queued = new();
    readonly List<(object key, SubViewport view, int frames)> _active = new();
    Catalogue _blocks;
    ItemCatalogue _items;

    public static bool CanRender => DisplayServer.GetName() != "headless";

    /// <summary>Icons made so far (tests, screenshots).</summary>
    public int Count => _done.Count;

    /// <summary>Where an item's icon model comes from.</summary>
    public enum Source { Block, Piece, Held, Vehicle, Placed, StandIn }

    /// <summary>Where an item's icon model comes from, without rendering it (tests, the icon sheet).</summary>
    public Source SourceOf(ItemDef item)
    {
        if (item.Id == "deco-block") return Source.StandIn;
        if (item.IsBlock && _blocks != null && _blocks.TryGetType(item.BlockId, out _)) return Source.Block;
        if (ItemModels.Has(item, out ModelSource origin)) return origin switch { ModelSource.Held => Source.Held, ModelSource.Vehicle => Source.Vehicle, _ => Source.Placed };
        return Source.StandIn;
    }

    /// <summary>Where a model's icon comes from.</summary>
    public static Source SourceOf(IconModel model) => model.Kind == IconModelKind.Piece ? Source.Piece : Source.Block;

    /// <summary>An icon that has been rendered, or null (tests and the icon sheet).</summary>
    public Texture2D Rendered(string itemId) => itemId != null && _done.TryGetValue(itemId, out Texture2D t) ? t : null;

    /// <summary>Did making this item's icon fail (tests)?</summary>
    public bool Failed(string itemId) => _failed.Contains(itemId);

    public void Setup(ItemCatalogue items, Catalogue blocks)
    {
        _items = items;
        _blocks = blocks;
    }

    /// <summary>The icon of an item once it is rendered, else null (and it is queued to be).</summary>
    public Texture2D Get(ItemDef item) => item == null ? null : Want(item.Id, item);

    public Texture2D Get(string itemId) => _items != null && itemId != null && _items.TryGet(itemId, out ItemDef item) ? Get(item) : null;

    /// <summary>The icon of a model that is no item once it is rendered, else null (and it is queued to be).</summary>
    public Texture2D GetModel(IconModel model) => model == null ? null : Want(model, model);

    Texture2D Want(object key, object of)
    {
        if (_done.TryGetValue(key, out Texture2D t)) return t;
        if (!CanRender || _failed.Contains(key) || !_queued.Add(key)) return null;
        _waiting.Enqueue((key, of));
        return null;
    }

    public override void _Process(double delta)
    {
        // Harvest viewports that have had their frames.
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var (key, view, frames) = _active[i];
            if (frames < 3) { _active[i] = (key, view, frames + 1); continue; }
            Image img = view.GetTexture()?.GetImage();
            if (img != null && !img.IsEmpty() && !IsBlank(img)) _done[key] = ImageTexture.CreateFromImage(img);
            else _failed.Add(key);
            view.QueueFree();
            _active.RemoveAt(i);
        }
        while (_waiting.Count > 0 && _active.Count < 4)
        {
            var (key, of) = _waiting.Dequeue();
            if ((of is IconModel m ? Render(m) : Render((ItemDef)of)) is { } view) _active.Add((key, view, 0));
            else _failed.Add(key);
        }
    }

    static bool IsBlank(Image img)
    {
        for (int y = 8; y < img.GetHeight(); y += 16)
            for (int x = 8; x < img.GetWidth(); x += 16)
                if (img.GetPixel(x, y).A > 0.05f) return false;
        return true;
    }

    // ---- Rendering ---------------------------------------------------------------------------

    /// <summary>Where the icon camera sits, looking at the origin: above, to the right and in front of the origin.</summary>
    static readonly Vector3 CameraAt = new(1.55f, 1.25f, -2.2f);

    /// <summary>How wide the longest side of a model should look: 1.3 of the 1.48 the camera sees across the origin.</summary>
    const float Fill = 1.3f;

    /// <summary>
    /// How far a model's front turns from the icon's right toward the viewer, degrees: a gun, a tool or a
    /// bike shows its side with its muzzle or nose a little toward you; a device, whose face is its front,
    /// shows more of that face.
    /// </summary>
    static float TurnToward(ModelSource source) => source == ModelSource.Placed ? 40f : 22f;

    /// <summary>
    /// Where a block's icon camera sits, looking at the origin: above, to the right and behind, one three-quarter view for every
    /// block, so a slope shows its ramp (rising toward +z) and its upright back face both, and a cube its top and two sides.
    /// </summary>
    static readonly Vector3 BlockCameraAt = new Vector3(1f, 1.25f, 0.65f).Normalized() * 2.95f;

    /// <summary>An item's icon set up to draw: its model in a tiny viewport of its own under this node (tests too), or null when it has none.</summary>
    public SubViewport Render(ItemDef item) => Render(ModelOf(item, out ModelSource? source), source, SourceOf(item) == Source.Block);

    /// <summary>A model's icon set up to draw, or null when it has none.</summary>
    SubViewport Render(IconModel model) => Render(ModelOf(model), null, SourceOf(model) == Source.Block);

    SubViewport Render(Node3D model, ModelSource? source, bool block)
    {
        if (model == null) return null;
        var view = new SubViewport
        {
            Size = new Vector2I(Size, Size), TransparentBg = true, OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once, Msaa3D = Viewport.Msaa.Msaa4X,
        };
        Vector3 eye = block ? BlockCameraAt : CameraAt;
        Node3D holder = source is ModelSource shown ? FaceRight(model, shown) : Boxed(model, eye);
        view.AddChild(holder);
        // A block's faces read apart in three tones (top lightest, its +z side mid, its +x side dark: a key light from above
        // and to one side, a weak fill, no ambient wash) and its outline and creases are drawn in.
        if (block) model.AddChild(Lines(model, holder.Transform.AffineInverse() * eye));
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.78f, 0.8f, 0.86f), AmbientLightEnergy = block ? 0f : 0.9f,
            },
        });
        var sun = new DirectionalLight3D { LightEnergy = block ? 1.3f : 1.15f, ShadowEnabled = false };
        view.AddChild(sun);
        sun.LookAtFromPosition(block ? new Vector3(-0.3f, 1f, 0.55f) : new Vector3(-2, 3, -3), Vector3.Zero);
        if (block)
        {
            var fill = new DirectionalLight3D { LightEnergy = 0.3f, ShadowEnabled = false };
            view.AddChild(fill);
            fill.LookAtFromPosition(new Vector3(1f, 0.2f, -0.3f), Vector3.Zero);
        }
        var cam = new Camera3D { Fov = 28, Current = true };
        view.AddChild(cam);
        cam.LookAtFromPosition(eye, Vector3.Zero);
        AddChild(view);
        return view;
    }

    /// <summary>
    /// A block's lines, seen from <paramref name="eye"/> (the model's frame): a thin dark line on its outline and on every crease
    /// where its faces' shading turns more than 20° (a smoothed surface, a round's or a twisted slope's, shades as one: no lines
    /// across it), so slopes, chamfers and rounds show their form. Each line stands a hair toward the eye off the faces it
    /// borders, never lying in them.
    /// </summary>
    static MeshInstance3D Lines(Node3D model, Vector3 eye)
    {
        const float Crease = 0.94f; // cos 20°
        var normals = new List<(Vector3 N, Vector3 At)>();
        // Each edge: its ends, and each face along it with its shading normals at those ends.
        var edges = new Dictionary<(Vector3I, Vector3I), (Vector3 A, Vector3 B, List<(int Face, Vector3 NA, Vector3 NB)> Faces)>();
        static Vector3I Key(Vector3 v) => new(Mathf.RoundToInt(v.X * 1000f), Mathf.RoundToInt(v.Y * 1000f), Mathf.RoundToInt(v.Z * 1000f));
        foreach (MeshInstance3D m in Walk(model).OfType<MeshInstance3D>())
            for (int s = 0; m.Mesh is ArrayMesh mesh && s < mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arrays = mesh.SurfaceGetArrays(s);
                Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), vn = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    Vector3 a = m.Transform * v[idx[t]], b = m.Transform * v[idx[t + 1]], c = m.Transform * v[idx[t + 2]];
                    Vector3 n = (b - a).Cross(c - a);
                    if (n.LengthSquared() < 1e-12f) continue;
                    normals.Add((-n.Normalized(), a)); // Godot's front faces wind clockwise
                    for (int k = 0; k < 3; k++)
                    {
                        int i = idx[t + k], j = idx[t + (k + 1) % 3];
                        Vector3 p = m.Transform * v[i], q = m.Transform * v[j], np = m.Transform.Basis * vn[i], nq = m.Transform.Basis * vn[j];
                        Vector3I kp = Key(p), kq = Key(q);
                        var key = kp < kq ? (kp, kq) : (kq, kp);
                        if (!edges.TryGetValue(key, out var e)) edges[key] = e = (p, q, new List<(int, Vector3, Vector3)>());
                        e.Faces.Add(kp < kq ? (normals.Count - 1, np, nq) : (normals.Count - 1, nq, np));
                    }
                }
            }
        bool Facing(int f) => normals[f].N.Dot(eye - normals[f].At) > 0f;
        var lines = new ImmediateMesh();
        lines.SurfaceBegin(Mesh.PrimitiveType.Lines, new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.07f, 0.08f, 0.09f) });
        int drawn = 0;
        foreach (var (a, b, faces) in edges.Values)
        {
            bool outline = faces.Count == 1 ? Facing(faces[0].Face) : faces.Any(f => Facing(f.Face)) && !faces.All(f => Facing(f.Face));
            bool crease = faces.Count > 1 && faces.Any(f => Facing(f.Face)) && faces.Skip(1).Any(f => f.NA.Dot(faces[0].NA) < Crease || f.NB.Dot(faces[0].NB) < Crease);
            if (!outline && !crease) continue;
            foreach (Vector3 p in new[] { a, b }) lines.SurfaceAddVertex(p + (eye - p).Normalized() * 0.006f);
            drawn++;
        }
        if (drawn == 0) lines.SurfaceAddVertex(Vector3.Zero); // a surface needs a vertex
        lines.SurfaceEnd();
        return new MeshInstance3D { Mesh = lines, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>A block or stand-in: as it comes, scaled and centred by how it looks from <paramref name="eye"/>.</summary>
    static Node3D Boxed(Node3D model, Vector3 eye) => Fitted(model, 0f, eye);

    /// <summary>
    /// A held, driven or placed model (front -Z, up +Y): turned so its front points to the right of the icon and a little
    /// toward the viewer, then fitted (<see cref="Fitted"/>).
    /// </summary>
    static Node3D FaceRight(Node3D model, ModelSource source)
    {
        Basis look = Basis.LookingAt(-CameraAt, Vector3.Up);
        Vector3 toward = new Vector3(CameraAt.X, 0f, CameraAt.Z).Normalized();
        float turn = Mathf.DegToRad(TurnToward(source));
        Vector3 front = look.X * Mathf.Cos(turn) + toward * Mathf.Sin(turn);
        return Fitted(model, Mathf.Atan2(-front.X, -front.Z), CameraAt);
    }

    /// <summary>A model turned by <paramref name="yaw"/>, then scaled and centred by how it looks from <paramref name="eye"/>, so every one fills the icon the same way whatever its shape.</summary>
    static Node3D Fitted(Node3D model, float yaw, Vector3 eye)
    {
        Basis look = Basis.LookingAt(-eye, Vector3.Up);
        Vector3 right = look.X, up = look.Y, back = look.Z;
        var spin = new Basis(Vector3.Up, yaw);
        Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
        foreach (Vector3 corner in Corners(model, Transform3D.Identity))
        {
            Vector3 p = spin * corner;
            var seen = new Vector3(p.Dot(right), p.Dot(up), p.Dot(back));
            lo = new Vector3(Math.Min(lo.X, seen.X), Math.Min(lo.Y, seen.Y), Math.Min(lo.Z, seen.Z));
            hi = new Vector3(Math.Max(hi.X, seen.X), Math.Max(hi.Y, seen.Y), Math.Max(hi.Z, seen.Z));
        }
        if (lo.X > hi.X) { lo = -Vector3.One * 0.5f; hi = Vector3.One * 0.5f; }
        float scale = Fill / Math.Max(0.001f, Math.Max(hi.X - lo.X, hi.Y - lo.Y));
        Vector3 mid = (lo + hi) * 0.5f;
        var holder = new Node3D { Rotation = new Vector3(0f, yaw, 0f), Scale = Vector3.One * scale };
        holder.Position = -(right * mid.X + up * mid.Y + back * mid.Z) * scale;
        holder.AddChild(model);
        return holder;
    }

    /// <summary>Every corner of every mesh's bounds in a model, in the model's own frame.</summary>
    static IEnumerable<Vector3> Corners(Node node, Transform3D parent)
    {
        Transform3D t = node is Node3D d ? parent * d.Transform : parent;
        if (node is MeshInstance3D m && m.Mesh != null)
        {
            Aabb a = m.Mesh.GetAabb();
            for (int i = 0; i < 8; i++)
                yield return t * (a.Position + a.Size * new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1));
        }
        foreach (Node c in node.GetChildren())
            foreach (Vector3 v in Corners(c, t)) yield return v;
    }

    static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        foreach (Node c in n.GetChildren())
            foreach (Node d in Walk(c)) yield return d;
    }

    // ---- Models ------------------------------------------------------------------------------

    /// <summary>The model an item's icon shows; <paramref name="origin"/> is set when it is a held, driven or placed model.</summary>
    Node3D ModelOf(ItemDef item, out ModelSource? origin)
    {
        origin = null;
        try
        {
            if (item.Id == "deco-block") return DecoBlockModel();
            if (item.IsBlock && _blocks != null && _blocks.TryGetType(item.BlockId, out BlockType type))
                return BlockModel(type, type.IsArmor ? _blocks.TryGetShape("slope", out ShapeDef slope) ? slope : _blocks.Cube : null);
            // Anything with a real model of its own (the one in the hands, on the road or on the ground) is drawn from that.
            if (ItemModels.Build(item) is ItemModel own)
            {
                origin = own.Source;
                // The icon has its own light: a model's lamps would only wash it out.
                foreach (Node n in Walk(own.Root).Where(n => n is Light3D).ToList())
                {
                    n.GetParent().RemoveChild(n);
                    n.Free();
                }
                return own.Root;
            }
            return Simple(item);
        }
        catch (Exception e)
        {
            GD.PushWarning($"icon for {item.Id}: {e.Message}");
            return null;
        }
    }

    /// <summary>The model a model's icon shows, or null.</summary>
    Node3D ModelOf(IconModel model)
    {
        try
        {
            return model.Kind switch
            {
                IconModelKind.Piece => PieceModel(model.Id),
                IconModelKind.Shape => BlockModel(_blocks.Type("iron-plated"), _blocks.Shape(model.Id)),
                _ => _blocks.TryGetStyled(model.Id, out BlockType styled, out int style) ? BlockModel(styled, null, style) : null,
            };
        }
        catch (Exception e)
        {
            GD.PushWarning($"icon for {model}: {e.Message}");
            return null;
        }
    }

    /// <summary>A block's own mesh: a type in a shape (armour), or a component in a style.</summary>
    Node3D BlockModel(BlockType type, ShapeDef shape, int style = 0)
    {
        var s = new Structure(_blocks);
        Block b = Building.Make(s, type, shape, 0, style);
        s.Set(Int3.Zero, b);
        var data = new ChunkMeshData();
        var root = new Node3D();
        foreach (Int3 chunk in s.Chunks.Keys)
        {
            ChunkMesher.Build(s, chunk, data);
            root.AddChild(new MeshInstance3D { Mesh = ChunkMesher.ToMesh(data) });
        }
        return root;
    }

    static Node3D PieceModel(string pieceId)
    {
        Decor decor = Decor.Shared;
        if (!decor.Catalogue.TryGet(pieceId, out DecoPiece piece)) return null;
        var look = new DecoLook(pieceId, DecoState.Intact, DecoFall.None, true, DecoCover.Vines, piece.Palette);
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = decor.Meshes.Mesh(look) });
        return root;
    }

    static Node3D DecoBlockModel()
    {
        var root = new Node3D();
        root.AddChild(Part(new BoxMesh { Size = new Vector3(1, 1, 1) }, new Color("c9b27a"), Vector3.Zero));
        // A lamp, a chair's leg and a plant on the faces say "any piece".
        root.AddChild(Part(new BoxMesh { Size = new Vector3(1.04f, 0.18f, 1.04f) }, new Color("3a3f4a"), new Vector3(0, 0.3f, 0)));
        root.AddChild(Part(new SphereMesh { Radius = 0.2f, Height = 0.4f, RadialSegments = 10, Rings = 5 }, new Color("ffd36a"), new Vector3(0, 0.62f, 0), emissive: true));
        return root;
    }

    static MeshInstance3D Part(Mesh mesh, Color colour, Vector3 at, float roughness = 0.7f, bool emissive = false, Vector3? rotate = null)
    {
        var m = new StandardMaterial3D { AlbedoColor = colour, Roughness = roughness, Metallic = 0.1f };
        if (emissive)
        {
            m.EmissionEnabled = true;
            m.Emission = colour;
            m.EmissionEnergyMultiplier = 1.4f;
        }
        var n = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Position = at };
        if (rotate is Vector3 r) n.RotationDegrees = r;
        return n;
    }

    /// <summary>A recognisable stand-in for everything without a block or deco model: shape by kind, colour by item.</summary>
    Node3D Simple(ItemDef item)
    {
        Color tone = Tone(item);
        Color dark = tone.Darkened(0.35f), light = tone.Lightened(0.3f);
        var root = new Node3D();
        switch (item.Category)
        {
            case ItemCategory.Raw:
                root.AddChild(Part(new SphereMesh { Radius = 0.5f, Height = 0.8f, RadialSegments = 7, Rings = 4 }, tone, Vector3.Zero, 0.95f));
                root.AddChild(Part(new SphereMesh { Radius = 0.3f, Height = 0.5f, RadialSegments = 6, Rings = 3 }, light, new Vector3(0.38f, -0.12f, 0.2f), 0.95f));
                root.AddChild(Part(new SphereMesh { Radius = 0.22f, Height = 0.36f, RadialSegments = 6, Rings = 3 }, dark, new Vector3(-0.4f, -0.2f, -0.1f), 0.95f));
                break;
            case ItemCategory.Refined:
                root.AddChild(Part(new BoxMesh { Size = new Vector3(1f, 0.28f, 0.45f) }, tone, new Vector3(0, -0.16f, 0), 0.35f));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(1f, 0.28f, 0.45f) }, light, new Vector3(0.1f, 0.16f, 0.05f), 0.35f));
                break;
            case ItemCategory.Part:
            case ItemCategory.Component:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 0.22f, RadialSegments = 12 }, tone, Vector3.Zero, 0.4f, rotate: new Vector3(90, 0, 0)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.4f, RadialSegments = 8 }, dark, Vector3.Zero, 0.3f, rotate: new Vector3(90, 0, 0)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.22f, 0.22f, 0.22f) }, light, new Vector3(0.5f, 0.1f, 0), 0.4f));
                break;
            case ItemCategory.Consumable:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.4f, Height = 0.8f, RadialSegments = 12 }, tone, Vector3.Zero, 0.5f));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.16f, RadialSegments = 12 }, light, new Vector3(0, 0.45f, 0), 0.4f));
                break;
            case ItemCategory.Ammo:
                for (int i = 0; i < 3; i++)
                {
                    root.AddChild(Part(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.7f, RadialSegments = 8 }, light, new Vector3(-0.3f + i * 0.3f, 0, 0), 0.3f));
                    root.AddChild(Part(new CylinderMesh { TopRadius = 0.001f, BottomRadius = 0.12f, Height = 0.22f, RadialSegments = 8 }, tone, new Vector3(-0.3f + i * 0.3f, 0.46f, 0), 0.3f));
                }
                break;
            case ItemCategory.Tool:
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.18f, 1f, 0.18f) }, dark, Vector3.Zero, 0.6f, rotate: new Vector3(0, 0, 35)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.7f, 0.3f, 0.3f) }, tone, new Vector3(0.28f, 0.34f, 0), 0.4f));
                break;
            default: // unique finds and anything else: a crystal
                root.AddChild(Part(new PrismMesh { Size = new Vector3(0.7f, 0.9f, 0.7f) }, tone, new Vector3(0, 0.45f, 0), 0.15f, emissive: true));
                root.AddChild(Part(new PrismMesh { Size = new Vector3(0.7f, 0.9f, 0.7f) }, tone, new Vector3(0, -0.45f, 0), 0.15f, emissive: true, rotate: new Vector3(180, 0, 0)));
                break;
        }
        return root;
    }

    /// <summary>A stable colour for an item: a hue from its id, brightened by rarity.</summary>
    static Color Tone(ItemDef item)
    {
        float hue = Hash.Of(item.Id) % 360 / 360f;
        return Color.FromHsv(hue, 0.45f + 0.1f * (int)item.Rarity, 0.62f + 0.07f * (int)item.Rarity);
    }
}
