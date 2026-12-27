using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Ui;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tools;

/// <summary>A picture the game shows: its file (<see cref="ItemIcons.FileOf(ItemDef)"/>) and its model set up to draw.</summary>
public sealed record Picture((string Folder, string Id) File, Func<SubViewport> SetUp)
{
    public string Name => $"{File.Folder}/{File.Id}";
}

/// <summary>A picture that isn't as it should be: what is wrong, in words, and the picture to draw (null: its file belongs to nothing).</summary>
public sealed record PictureFault(string Name, string Why, Picture Draw);

/// <summary>
/// How every picture in the item lists is drawn (tools\item-pictures.ps1 draws them, the game only loads them, <see cref="ItemIcons"/>):
/// each object's own model (a block's real mesh from building's mesher, a deco piece's from the decorations library, and whatever
/// <see cref="ItemModels"/> has a model for: the tools and the scanner as they are held, the hover bike, the placed devices) in a tiny
/// viewport of its own; ore, bars and the other materials, which have no model in play, are drawn as what they are (<see cref="MaterialLooks"/>); parts, food and ammo still get a simple stand-in by kind. A held,
/// driven or placed model is shown at one fixed angle: its front toward the right, a little toward you, from above, filling the picture.
/// </summary>
public sealed class PictureStudio
{
    readonly ItemCatalogue _items = GameData.Shared.Items;
    readonly Catalogue _blocks = GameData.Shared.Catalogue;

    /// <summary>Where an item's model comes from.</summary>
    public enum Source { Block, Held, Vehicle, Placed, StandIn }

    public Source SourceOf(ItemDef item)
    {
        if (item.Id == "deco-block") return Source.StandIn;
        if (item.IsBlock && _blocks.TryGetType(item.BlockId, out _)) return Source.Block;
        if (ItemModels.Has(item, out ModelSource origin)) return origin switch { ModelSource.Held => Source.Held, ModelSource.Vehicle => Source.Vehicle, _ => Source.Placed };
        return Source.StandIn;
    }

    // ---- The set -----------------------------------------------------------------------------

    /// <summary>The command that brings the pictures up to date (from the repository's root).</summary>
    public const string Command = @"tools\item-pictures.ps1";

    /// <summary>Every picture the game shows: every item, deco piece, armour shape and block in each of its styles, each file once (a device's item shows the device, a deco piece's the piece).</summary>
    public List<Picture> Wanted()
    {
        var all = _items.Items.Where(i => !i.IsDecoPiece).Select(i => new Picture(ItemIcons.FileOf(i), () => Render(i))).ToList();
        void Model(IconModelKind kind, string id) => all.Add(new Picture(ItemIcons.FileOf(new IconModel(kind, id)), () => Render(new IconModel(kind, id))));
        foreach (DecoPiece p in Decor.Shared.Catalogue.Pieces) Model(IconModelKind.Piece, p.Id);
        foreach (ShapeDef s in _blocks.Shapes) Model(IconModelKind.Shape, s.Id);
        foreach (var bike in Slice.Vehicles.BikeModel.Styles) Model(IconModelKind.Bike, bike.Id);
        foreach (BlockType t in _blocks.Types.Skip(1).Where(t => !t.IsArmor))
            for (int style = 0; style < t.StyleCount; style++) Model(IconModelKind.Block, Catalogue.StyledKey(t, style));
        foreach (BlockType t in _blocks.Types.Skip(1).Where(t => t.IsArmor && t.Transparent))
            foreach (WindowFrame frame in Enum.GetValues<WindowFrame>()) Model(IconModelKind.Block, Catalogue.FramedKey(t, frame));
        return all.DistinctBy(p => p.File).ToList();
    }

    static string PrintsFile => Path.Combine(ItemIcons.Folder, "prints.tsv");

    /// <summary>What each picture was drawn from, by its name.</summary>
    public static Dictionary<string, PicturePrint> Prints() => !File.Exists(PrintsFile) ? new() :
        File.ReadLines(PrintsFile).Select(l => l.Split('\t')).ToDictionary(p => p[0], p => PicturePrint.Parse(p[1]));

    public static void Write(Dictionary<string, PicturePrint> prints) =>
        File.WriteAllText(PrintsFile, string.Concat(prints.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}\t{p.Value}\n")));

    /// <summary>
    /// Every picture that isn't as it should be: missing, drawn from a look its object no longer has, or belonging to nothing.
    /// <paramref name="now"/>: what each object's look is now, by its picture's name. Needs no window.
    /// </summary>
    public List<PictureFault> Faults(IReadOnlyList<Picture> wanted, out Dictionary<string, PicturePrint> now)
    {
        Dictionary<string, PicturePrint> drawn = Prints();
        HashSet<string> files = ItemIcons.Files().Select(f => $"{f.Key.Folder}/{f.Key.Id}").ToHashSet();
        var reader = new PicturePrint.Reader();
        var faults = new List<PictureFault>();
        now = new();
        foreach (Picture p in wanted)
        {
            SubViewport view = p.SetUp();
            try { now[p.Name] = reader.Of(view); }
            catch (Exception e) { throw new InvalidOperationException($"{p.Name}: {e.Message}", e); }
            finally { view.Free(); }
            if (!files.Remove(p.Name)) faults.Add(new(p.Name, "has no picture", p));
            else if (!drawn.TryGetValue(p.Name, out PicturePrint was)) faults.Add(new(p.Name, "has a picture nothing says the look of", p));
            else if (!was.Matches(now[p.Name])) faults.Add(new(p.Name, $"no longer looks as its picture does ({was} drawn, {now[p.Name]} now)", p));
        }
        var looks = now;
        foreach (string left in files.Union(drawn.Keys.Where(k => !looks.ContainsKey(k) && !files.Contains(k)))) faults.Add(new(left, "is a picture of nothing in the game", null));
        return faults;
    }

    // ---- Drawing -----------------------------------------------------------------------------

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
    /// Where armour's icon camera sits, looking at the origin: above, to the right and behind, one three-quarter view for every
    /// shape, so a slope shows its ramp (rising toward +z) and its upright back face both, and a cube its top and two sides.
    /// </summary>
    static readonly Vector3 BlockCameraAt = new Vector3(1f, 1.25f, 0.65f).Normalized() * 2.95f;

    /// <summary>Where a device's icon camera sits: in front of it and a little above, its front turned to +z (<see cref="FrontToViewer"/>).</summary>
    static readonly Vector3 DeviceCameraAt = new Vector3(0.5f, 0.55f, 1f).Normalized() * 2.95f;

    /// <summary>
    /// How a device is turned for its picture: its front to +z, upright as its look is drawn. Its front is its data's: the one it names,
    /// else a side it keeps to the outside (a thruster's nozzle), else -z, where every look's is.
    /// </summary>
    static Basis FrontToViewer(BlockType look)
    {
        Dir side = look.Front ?? Dirs.All.Where(d => d.Axis() != 1 && BlockType.Has(look.OutsideFaces, d)).Append(Dir.NegZ).First();
        Vector3 front = MeshBuffers.ToGodot(side.Normal()), up = side.Axis() == 1 ? Vector3.Forward : Vector3.Up;
        return new Basis(up.Cross(front), up, front).Transposed();
    }

    /// <summary>An item's picture set up to draw: its model in a tiny viewport of its own, in no tree yet.</summary>
    public SubViewport Render(ItemDef item) => IsMaterial(item) ? RenderMaterial(MaterialLooks.Of(item.Id)) : Render(ModelOf(item, out ModelSource? source), source,
        SourceOf(item) != Source.Block ? null : _blocks.Type(item.BlockId).IsArmor ? BlockCameraAt : DeviceCameraAt);

    /// <summary>A model's picture set up to draw.</summary>
    public SubViewport Render(IconModel model) => Render(ModelOf(model), model.Kind == IconModelKind.Bike ? ModelSource.Vehicle : null,
        model.Kind switch { IconModelKind.Piece or IconModelKind.Bike => null, IconModelKind.Shape => BlockCameraAt, _ => DeviceCameraAt });

    /// <summary>The same weak light from everywhere, on nothing behind.</summary>
    static WorldEnvironment Wash(float energy) => new()
    {
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.78f, 0.8f, 0.86f), AmbientLightEnergy = energy,
        },
    };

    /// <summary>Raw or refined: a thing with no model in play, drawn as what it is (<see cref="MaterialLooks"/>).</summary>
    public static bool IsMaterial(ItemDef item) => item.Category is ItemCategory.Raw or ItemCategory.Refined;

    /// <summary>How many times its size a material's picture is drawn at, to be shrunk: its veins and worn edges are finer than a picture's dot.</summary>
    const int Finer = 4;

    /// <summary>A material's picture: a small thing in the hand, so a strong light with its shadows and a weak wash; framed by its own corners.</summary>
    static SubViewport RenderMaterial(Node3D look)
    {
        var view = new SubViewport
        {
            Size = Vector2I.One * ItemIcons.Size * Finer, TransparentBg = true, OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once, Msaa3D = Viewport.Msaa.Msaa4X,
        };
        view.AddChild(Framed(look));
        view.AddChild(Wash(0.62f));
        var sun = new DirectionalLight3D
        {
            LightEnergy = 1.35f, ShadowEnabled = true, ShadowBias = 0.02f, ShadowNormalBias = 0.6f, ShadowOpacity = 0.75f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 6f,
        };
        view.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-1.2f, 3f, -2.6f), Vector3.Zero);
        var cam = new Camera3D { Fov = Lens, Current = true };
        view.AddChild(cam);
        cam.LookAtFromPosition(CameraAt, Vector3.Zero);
        return view;
    }

    /// <summary>A model's picture, a block's seen from <paramref name="from"/> (null: no block).</summary>
    static SubViewport Render(Node3D model, ModelSource? source, Vector3? from)
    {
        bool block = from != null;
        var view = new SubViewport
        {
            Size = new Vector2I(ItemIcons.Size, ItemIcons.Size), TransparentBg = true, OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once, Msaa3D = Viewport.Msaa.Msaa4X,
        };
        Vector3 eye = from ?? CameraAt;
        Node3D holder = source is ModelSource shown ? FaceRight(model, shown) : Boxed(model, eye);
        view.AddChild(holder);
        // A block's faces read apart in three tones (top lightest, its +z side mid, its +x side dark: a key light from above
        // and to one side, a weak fill, no ambient wash) and its outline and creases are drawn in.
        if (block) model.AddChild(Lines(model, holder.Transform.AffineInverse() * eye));
        view.AddChild(Wash(block ? 0f : 0.9f));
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
        return view;
    }

    /// <summary>
    /// A block's lines, seen from <paramref name="eye"/> (the model's frame): a thin dark line on its outline and on every crease
    /// where its faces' shading turns more than 20° (a smoothed surface, a round's or a twisted slope's, shades as one: no lines
    /// across it), so slopes, chamfers and rounds show their form. Each line stands a hair toward the eye off the faces it
    /// borders, never lying in them. A flat surface laid out in several pieces (cut round what is set in it) has no line where they meet.
    /// </summary>
    static MeshInstance3D Lines(Node3D model, Vector3 eye)
    {
        const float Crease = 0.94f; // cos 20°
        var normals = new List<(Vector3 N, Vector3 At)>();
        var flats = new List<(Vector3 N, float At, List<(Vector3 A, Vector3 B, Vector3 C)> Of)>(); // the triangles of each plane
        var flat = new List<int>(); // each face's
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
                    Vector3 facing = normals[^1].N;
                    int plane = flats.FindIndex(f => f.N.Dot(facing) > 0.99999f && Mathf.Abs(f.At - facing.Dot(a)) < 1e-3f);
                    if (plane < 0)
                    {
                        plane = flats.Count;
                        flats.Add((facing, facing.Dot(a), new()));
                    }
                    flats[plane].Of.Add((a, b, c));
                    flat.Add(plane);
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
        // Whether a face's surface goes on past an edge only it has: a point a hair either side of the edge's middle is on it.
        bool GoesOn(int f, Vector3 a, Vector3 b)
        {
            Vector3 n = normals[f].N, mid = (a + b) * 0.5f, off = (b - a).Cross(n).Normalized() * 0.0005f;
            bool On(Vector3 p) => flats[flat[f]].Of.Any(t =>
            {
                float u = (t.B - t.A).Cross(p - t.A).Dot(n), v = (t.C - t.B).Cross(p - t.B).Dot(n), w = (t.A - t.C).Cross(p - t.C).Dot(n);
                return u <= 1e-7f && v <= 1e-7f && w <= 1e-7f;
            });
            return On(mid + off) && On(mid - off);
        }
        var lines = new ImmediateMesh();
        lines.SurfaceBegin(Mesh.PrimitiveType.Lines, new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.07f, 0.08f, 0.09f) });
        int drawn = 0;
        foreach (var (a, b, faces) in edges.Values)
        {
            bool outline = faces.Count == 1 ? Facing(faces[0].Face) && !GoesOn(faces[0].Face, a, b) : faces.Any(f => Facing(f.Face)) && !faces.All(f => Facing(f.Face));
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
        foreach (Vector3 corner in Corners(model, Transform3D.Identity, BoxOf))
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

    /// <summary>The camera's angle, and how much of a material's picture its look reaches across, whichever way it is longer.</summary>
    const float Lens = 28f, Across = 7f / 8f;

    /// <summary>A material's look scaled and moved until its own corners, as the camera sees them, stand in the middle of the picture and reach <see cref="Across"/> it: nearer parts are seen larger, so no shape runs over the edge.</summary>
    static Node3D Framed(Node3D look)
    {
        Basis eye = Basis.LookingAt(-CameraAt, Vector3.Up);
        float far = CameraAt.Length(), half = MathF.Tan(Mathf.DegToRad(Lens / 2f));
        Vector3[] corners = Corners(look, Transform3D.Identity, mesh => mesh.GetFaces()).Select(c => eye.Transposed() * c).ToArray();
        float scale = 1f;
        Vector3 to = Vector3.Zero;
        for (int i = 0; i < 8; i++) // (each pass nearer: moving or scaling it changes how near its parts are)
        {
            Vector2 lo = Vector2.Inf, hi = -Vector2.Inf;
            foreach (Vector3 c in corners)
            {
                Vector3 p = c * scale + to;
                Vector2 seen = new Vector2(p.X, p.Y) / (half * (far - p.Z)); // -1 to 1 over the picture
                (lo, hi) = (lo.Min(seen), hi.Max(seen));
            }
            float more = 2f * Across / MathF.Max(hi.X - lo.X, hi.Y - lo.Y);
            Vector2 mid = (lo + hi) / 2f * half * far;
            to = (to - new Vector3(mid.X, mid.Y, 0f)) * more;
            scale *= more;
        }
        var holder = new Node3D { Scale = Vector3.One * scale, Position = eye * to };
        holder.AddChild(look);
        return holder;
    }

    static IEnumerable<Vector3> BoxOf(Mesh mesh)
    {
        Aabb a = mesh.GetAabb();
        for (int i = 0; i < 8; i++) yield return a.Position + a.Size * new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
    }

    /// <summary>Every corner of every mesh in a model, in the model's own frame: its bounds', or whatever <paramref name="of"/> gives for it.</summary>
    static IEnumerable<Vector3> Corners(Node node, Transform3D parent, Func<Mesh, IEnumerable<Vector3>> of)
    {
        Transform3D t = node is Node3D d ? parent * d.Transform : parent;
        if (node is MeshInstance3D m && m.Mesh != null)
            foreach (Vector3 v in of(m.Mesh)) yield return t * v;
        foreach (Node c in node.GetChildren())
            foreach (Vector3 v in Corners(c, t, of)) yield return v;
    }

    static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        foreach (Node c in n.GetChildren())
            foreach (Node d in Walk(c)) yield return d;
    }

    // ---- Models ------------------------------------------------------------------------------

    /// <summary>The model an item's picture shows; <paramref name="origin"/> is set when it is a held, driven or placed model.</summary>
    Node3D ModelOf(ItemDef item, out ModelSource? origin)
    {
        origin = null;
        if (item.Id == "deco-block") return DecoBlockModel();
        if (item.IsBlock && _blocks.TryGetType(item.BlockId, out BlockType type))
            return BlockModel(type, type.IsArmor ? _blocks.TryGetShape("slope", out ShapeDef slope) ? slope : _blocks.Cube : null);
        // Anything with a real model of its own (the one in the hands, on the road or on the ground) is drawn from that.
        if (ItemModels.Build(item) is ItemModel own)
        {
            origin = own.Source;
            return Unlit(own.Root);
        }
        return Simple(item);
    }

    /// <summary>A model without its lamps: the picture has its own light, and they would only wash it out.</summary>
    static Node3D Unlit(Node3D root)
    {
        foreach (Node n in Walk(root).Where(n => n is Light3D).ToList())
        {
            n.GetParent().RemoveChild(n);
            n.Free();
        }
        return root;
    }

    Node3D ModelOf(IconModel model) => model.Kind switch
    {
        IconModelKind.Bike => Unlit(Slice.Vehicles.BikeModel.Build(model.Id)),
        IconModelKind.Piece => PieceModel(model.Id),
        IconModelKind.Shape => BlockModel(_blocks.Type("iron-plated"), _blocks.Shape(model.Id)),
        _ when _blocks.TryGetFramed(model.Id, out BlockType window, out WindowFrame frame) => BlockModel(window, null, frame: frame),
        _ => _blocks.TryGetStyled(model.Id, out BlockType styled, out int style) ? BlockModel(styled, null, style) : throw new KeyNotFoundException($"no block '{model.Id}'"),
    };

    /// <summary>A block's own mesh: a type in a shape (armour), a window in a frame, or a component in a style.</summary>
    Node3D BlockModel(BlockType type, ShapeDef shape, int style = 0, WindowFrame frame = default)
    {
        var s = new Structure(_blocks);
        Block b = Building.Make(s, type, shape, 0, style);
        b.Frame = frame;
        s.Set(Int3.Zero, b);
        var data = new ChunkMeshData();
        var root = new Node3D();
        Basis turn = type.IsArmor ? Basis.Identity : FrontToViewer(_blocks.Look(b));
        foreach (Int3 chunk in s.Chunks.Keys)
        {
            ChunkMesher.Build(s, chunk, data);
            root.AddChild(new MeshInstance3D { Mesh = ChunkMesher.ToMesh(data), Basis = turn });
        }
        return root;
    }

    static Node3D PieceModel(string pieceId)
    {
        Decor decor = Decor.Shared;
        if (!decor.Catalogue.TryGet(pieceId, out DecoPiece piece)) throw new KeyNotFoundException($"no deco piece '{pieceId}'");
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

    /// <summary>A part or other thing without a block or a model of its own: shape by kind, colour by item; a unique find as itself (<see cref="Find"/>).</summary>
    static Node3D Simple(ItemDef item)
    {
        Color tone = Tone(item);
        Color dark = tone.Darkened(0.35f), light = tone.Lightened(0.3f);
        var root = new Node3D();
        switch (item.Category)
        {
            case ItemCategory.Part:
            case ItemCategory.Component:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 0.22f, RadialSegments = 12 }, tone, Vector3.Zero, 0.4f, rotate: new Vector3(90, 0, 0)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.4f, RadialSegments = 8 }, dark, Vector3.Zero, 0.3f, rotate: new Vector3(90, 0, 0)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.22f, 0.22f, 0.22f) }, light, new Vector3(0.5f, 0.1f, 0), 0.4f));
                break;
            case ItemCategory.Consumable when item.Id == "meat-meal":
                // An open tray, not the other foods' tin: a browned steak on its bone with a pale rim of fat, and its green side.
                root.AddChild(Part(new BoxMesh { Size = new Vector3(1.3f, 0.08f, 0.95f) }, new Color("7d8791"), new Vector3(0, -0.12f, 0), 0.35f));
                foreach (float side in new[] { -1f, 1f })
                {
                    root.AddChild(Part(new BoxMesh { Size = new Vector3(1.3f, 0.2f, 0.06f) }, new Color("aab3bb"), new Vector3(0, -0.05f, side * 0.475f), 0.35f));
                    root.AddChild(Part(new BoxMesh { Size = new Vector3(0.06f, 0.2f, 0.95f) }, new Color("aab3bb"), new Vector3(side * 0.65f, -0.05f, 0), 0.35f));
                }
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.42f, Height = 0.14f, RadialSegments = 20 }, new Color("e8c9a0"), new Vector3(-0.18f, 0f, 0), 0.6f));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.36f, Height = 0.18f, RadialSegments = 20 }, new Color("8c2f1b"), new Vector3(-0.18f, 0.01f, 0), 0.55f));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.2f, RadialSegments = 12 }, new Color("f4ead6"), new Vector3(-0.26f, 0.02f, 0.06f), 0.6f));
                foreach (var (z, size) in new[] { (-0.24f, 0.15f), (0.02f, 0.17f), (0.27f, 0.14f) })
                    root.AddChild(Part(new SphereMesh { Radius = size, Height = size * 1.7f, RadialSegments = 10, Rings = 5 }, new Color("5fae3a"), new Vector3(0.43f, 0.02f, z), 0.9f));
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
            default:
                return Find(item);
        }
        return root;
    }

    // The Precursors' own colours (the deco's precursor set): bronze that never rusted, jade lines that still glow.
    static readonly Color Bronze = Color.Color8(142, 98, 40), BronzeWorn = Color.Color8(206, 146, 62), BronzeLit = Color.Color8(255, 236, 186), Jade = Color.Color8(86, 226, 170);

    /// <summary>A unique find, each drawn as what it is: there are few, and nothing stands in for one that has no picture yet.</summary>
    static Node3D Find(ItemDef item)
    {
        var root = new Node3D();
        switch (item.Id)
        {
            case "precursor-alloy":
                // A plate of theirs with one end torn off: bright metal, its cut edge and a streak across it catching the light, two of their glyphs in it.
                Vector3[] torn = { new(-0.62f, 0f, 0.36f), new(-0.62f, 0f, -0.36f), new(0.30f, 0f, -0.36f), new(0.36f, 0f, -0.17f), new(0.56f, 0f, -0.08f), new(0.36f, 0f, 0.06f), new(0.60f, 0f, 0.2f), new(0.46f, 0f, 0.36f) };
                var plate = new Node3D { RotationDegrees = new Vector3(-38f, -18f, 0f) };
                plate.AddChild(Part(Solid(torn, 0.1f), Bronze, Vector3.Zero, 0.3f));
                plate.AddChild(Part(Solid(torn.Select(p => p * 0.93f).ToArray(), 0.02f), BronzeWorn, new Vector3(0f, 0.055f, 0f), 0.25f));
                plate.AddChild(Part(Solid(new Vector3[] { new(-0.01f, 0f, 0.33f), new(0.07f, 0f, 0.33f), new(-0.01f, 0f, -0.33f), new(-0.09f, 0f, -0.33f) }, 0.01f), BronzeLit, new Vector3(0.12f, 0.066f, 0f), 0.2f));
                foreach (var (x, z, w, d) in new[] { (-0.44f, 0f, 0.1f, 0.44f), (-0.31f, -0.17f, 0.2f, 0.1f), (-0.13f, 0.02f, 0.1f, 0.44f), (-0.27f, 0.19f, 0.12f, 0.1f) })
                    plate.AddChild(Part(new BoxMesh { Size = new Vector3(w, 0.02f, d) }, Jade, new Vector3(x, 0.075f, z), 0.3f, emissive: true));
                root.AddChild(plate);
                break;
            case "echo-shard":
                // A long splinter of jade glass, and the same splinter again behind it, smaller and dimmer each time.
                for (int i = 0; i < 3; i++)
                {
                    float size = 1f - 0.16f * i;
                    Node3D shard = Part(Splinter(0.24f * size, 0.62f * size, 0.42f * size), Jade.Darkened(0.28f * i), new Vector3(0.24f * i - 0.22f, -0.05f * i, 0.16f * i), 0.12f, emissive: i == 0, rotate: new Vector3(0f, 20f, -16f));
                    root.AddChild(shard);
                }
                break;
            default:
                throw new KeyNotFoundException($"{item.Id} is a {item.Category} with no picture of its own drawn (PictureStudio.Find)");
        }
        return root;
    }

    /// <summary>A flat-sided solid from its corners, its outside whichever way round they come.</summary>
    static ArrayMesh Faces(IEnumerable<Vector3[]> faces, Vector3 inside)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (Vector3[] f in faces)
        {
            Vector3 n = (f[1] - f[0]).Cross(f[2] - f[0]).Normalized();
            bool turned = n.Dot(f[0] - inside) > 0f; // (Godot's front faces are clockwise)
            for (int i = 1; i + 1 < f.Length; i++)
                foreach (Vector3 p in turned ? new[] { f[0], f[i + 1], f[i] } : new[] { f[0], f[i], f[i + 1] })
                {
                    tool.SetNormal(turned ? n : -n);
                    tool.AddVertex(p);
                }
        }
        return tool.Commit();
    }

    /// <summary>A plate of this outline (every corner of it seen from its middle), <paramref name="thick"/> thick about y 0.</summary>
    static ArrayMesh Solid(Vector3[] round, float thick)
    {
        Vector3 up = Vector3.Up * thick / 2f;
        var faces = new List<Vector3[]>();
        for (int i = 0; i < round.Length; i++)
        {
            Vector3 a = round[i], b = round[(i + 1) % round.Length];
            faces.Add(new[] { a - up, b - up, b + up, a + up });
            faces.Add(new[] { up, a + up, b + up });
        }
        return Faces(faces, Vector3.Zero);
    }

    /// <summary>A five-sided splinter: widest a little under its middle, drawn out to a point above and a shorter one below.</summary>
    static ArrayMesh Splinter(float wide, float above, float below)
    {
        Vector3[] belt = Enumerable.Range(0, 5).Select(i => new Vector3(MathF.Cos(MathF.Tau * i / 5f) * wide, (i % 2 == 0 ? 0.05f : -0.06f) * above, MathF.Sin(MathF.Tau * i / 5f) * wide)).ToArray();
        Vector3 tip = new(wide * 0.2f, above, 0f), foot = new(-wide * 0.2f, -below, 0f);
        return Faces(Enumerable.Range(0, 5).SelectMany(i => new[] { new[] { belt[i], belt[(i + 1) % 5], tip }, new[] { belt[i], belt[(i + 1) % 5], foot } }), Vector3.Zero);
    }

    /// <summary>A stable colour for an item: a hue from its id, brightened by rarity.</summary>
    static Color Tone(ItemDef item)
    {
        float hue = Hash.Of(item.Id) % 360 / 360f;
        return Color.FromHsv(hue, 0.45f + 0.1f * (int)item.Rarity, 0.62f + 0.07f * (int)item.Rarity);
    }
}
