using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;

namespace Slice.Tools;

/// <summary>
/// What a picture was drawn from, in a few characters: everything set up before its camera (each node's own settings, its meshes' arrays,
/// its materials' shaders, settings and images), read back from the scene itself, so whatever the drawing sets is in it. Three parts: a
/// hash of all that is exact (names, code, whole numbers, how many corners), and two weighted sums of every fraction, colours and settings
/// in one and the meshes' forms in the other, since another machine's sine may differ in its last bit: sums this near each other are one
/// look. The same headless and in a window. A face with a sign on it is read by the sign's name and picture, never by its number, so a sign
/// that joins the set makes no other's picture stale (root-fix-tasks.md, U1).
/// </summary>
public readonly record struct PicturePrint(string Exact, double Colours, double Forms)
{
    /// <summary>
    /// How far apart two machines' sums may be: colours and settings under one step in 255; forms, whose normals are stored in steps
    /// and whose sides may start from either of two like corners, by a box's side moved a centimetre (measured with the processor's own vector maths off: 0.052 at the most).
    /// </summary>
    const double NearColours = 0.002, NearForms = 0.15;

    public bool Matches(PicturePrint other) =>
        Exact == other.Exact && Math.Abs(Colours - other.Colours) <= NearColours && Math.Abs(Forms - other.Forms) <= NearForms;

    /// <summary>
    /// Whether this is what <paramref name="drawn"/> was drawn from to the last digit written down: how the tool judges, on the machine that draws, so a
    /// piece moved by less than two machines may differ by is drawn again too (<see cref="Matches"/> would call it one look, and its picture stay stale).
    /// </summary>
    public bool Same(PicturePrint drawn) => ToString() == drawn.ToString();

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Exact} {Colours:F4} {Forms:F3}");

    public static PicturePrint Parse(string s) => s.Split(' ') is [var exact, var colours, var forms]
        ? new(exact, double.Parse(colours, CultureInfo.InvariantCulture), double.Parse(forms, CultureInfo.InvariantCulture)) : throw new FormatException($"no fingerprint: '{s}'");

    /// <summary>The signs a face can show, by their numbers: the stencils' names and masks, and the names of the pictures the blocks' material holds.</summary>
    public sealed record SignLists(IReadOnlyList<string> Stencils, IReadOnlyList<Image> Masks, IReadOnlyList<string> Pictures, Func<string, Image> Drawing)
    {
        public static SignLists OfTheGame() => new(GalHack.Structures.Stencils.Names, SignSet.MaskPictures(GalHack.Structures.Stencils.Names.Count), Sign.Named, SignSet.Picture);
    }

    /// <summary>Is this the material the blocks are drawn with? Only its faces hold paint, and a sign's number, in their second set of places (others hold what they like there: a prop's boards, how big each is).</summary>
    public static bool OfBlocks(Material m) => m is ShaderMaterial s && (s.Shader == BlockMaterials.Opaque.Shader || s.Shader == BlockMaterials.Glass.Shader);

    /// <summary>Reads looks. One reader for a run: what many pictures share (a material, its shader) is read once. <paramref name="lists"/>: the game's, unless a test tries others.</summary>
    public sealed class Reader(SignLists lists = null)
    {
        readonly SignLists _lists = lists ?? SignLists.OfTheGame();
        readonly Dictionary<ulong, PicturePrint> _shared = new();
        readonly List<Resource> _held = new(); // (an id is another's once its resource is gone)
        readonly Dictionary<string, string[]> _settings = new();

        public PicturePrint Of(Node root)
        {
            var into = new Sink();
            Read(root, into);
            return into.Print();
        }

        /// <summary>Takes a look in: the exact part as bytes, the fractions as a sum, each by a weight of its own from its place.</summary>
        sealed class Sink
        {
            readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            /// <summary>A whole number this big is marks packed into a float (the mesher's), exact, and no size.</summary>
            const double Packed = 4096;

            double _colours, _forms;
            uint _place = 1;

            public void Add(string s) => _hash.AppendData(Encoding.UTF8.GetBytes(s + "\n"));
            public void Add(ReadOnlySpan<byte> b) => _hash.AppendData(b);
            public void Add(long n) => _hash.AppendData(BitConverter.GetBytes(n));

            public void Add(double x) => Take(x, ref _colours);
            public void Form(double x) => Take(x, ref _forms);

            void Take(double x, ref double sum)
            {
                _place = _place * 1664525 + 1013904223;
                if (Math.Abs(x) >= Packed && x == Math.Floor(x)) Add((long)x);
                else if (double.IsFinite(x)) sum += x * (1 + (_place >> 8) / (double)(1 << 24));
                else Add(x.ToString(CultureInfo.InvariantCulture));
            }

            public PicturePrint Print() => new(Convert.ToHexString(_hash.GetHashAndReset(), 0, 8), _colours, _forms);
        }

        void Read(Node n, Sink into)
        {
            if (n is MeshInstance3D { Mesh: { } mesh } shown)
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    if (OfBlocks(shown.GetActiveMaterial(s)) && !OfBlocks(mesh.SurfaceGetMaterial(s)))
                        throw new NotSupportedException($"{n.Name}'s faces are drawn with the blocks' material by the node, not the mesh: the signs on them wouldn't be read");
            into.Add(n.GetClass());
            Settings(n, into);
            foreach (Node c in n.GetChildren()) Read(c, into);
            into.Add("/");
        }

        /// <summary>A thing's own settings, as the engine would save them.</summary>
        void Settings(GodotObject o, Sink into)
        {
            string kind = o.GetClass();
            if (!_settings.TryGetValue(kind, out string[] names))
                _settings[kind] = names = ClassDB.ClassGetPropertyList(kind)
                    .Where(p => ((PropertyUsageFlags)(long)p["usage"] & PropertyUsageFlags.Storage) != 0)
                    .Select(p => (string)p["name"])
                    .Where(p => p is not ("script" or "owner" or "unique_name_in_owner" or "resource_local_to_scene" or "resource_path" or "resource_scene_unique_id")).ToArray();
            foreach (string name in names)
            {
                Variant v = o.Get(name);
                if (v.VariantType == Variant.Type.Nil) continue;
                into.Add(name);
                Read(v, into);
            }
        }

        void Read(Variant v, Sink into)
        {
            into.Add((long)v.VariantType);
            switch (v.VariantType)
            {
                case Variant.Type.Nil: break;
                case Variant.Type.Bool: into.Add(v.AsBool() ? 1L : 0L); break;
                case Variant.Type.Int: into.Add(v.AsInt64()); break;
                case Variant.Type.Float: into.Add(v.AsDouble()); break;
                case Variant.Type.String or Variant.Type.StringName or Variant.Type.NodePath: into.Add(v.AsString()); break;
                case Variant.Type.Vector2: Floats(stackalloc float[] { v.AsVector2().X, v.AsVector2().Y }, into); break;
                case Variant.Type.Vector2I: into.Add(v.AsVector2I().X); into.Add(v.AsVector2I().Y); break;
                case Variant.Type.Vector3: Add(v.AsVector3(), into); break;
                case Variant.Type.Vector4: { Vector4 a = v.AsVector4(); Floats(stackalloc float[] { a.X, a.Y, a.Z, a.W }, into); break; }
                case Variant.Type.Color: Add(v.AsColor(), into); break;
                case Variant.Type.Rect2: { Rect2 r = v.AsRect2(); Floats(stackalloc float[] { r.Position.X, r.Position.Y, r.Size.X, r.Size.Y }, into); break; }
                case Variant.Type.Aabb: Add(v.AsAabb().Position, into); Add(v.AsAabb().Size, into); break;
                case Variant.Type.Basis: foreach (int i in new[] { 0, 1, 2 }) Add(v.AsBasis()[i], into); break;
                case Variant.Type.Transform3D: foreach (int i in new[] { 0, 1, 2, 3 }) Add(v.AsTransform3D()[i], into); break;
                case Variant.Type.Array: { var a = v.AsGodotArray(); into.Add((long)a.Count); foreach (Variant x in a) Read(x, into); break; }
                case Variant.Type.Dictionary: { var d = v.AsGodotDictionary(); foreach (Variant k in d.Keys.OrderBy(k => k.ToString(), StringComparer.Ordinal)) { Read(k, into); Read(d[k], into); } break; }
                case Variant.Type.PackedByteArray: into.Add(v.AsByteArray()); break;
                case Variant.Type.PackedInt32Array: { int[] a = v.AsInt32Array(); into.Add((long)a.Length); into.Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<int>(a)); break; }
                case Variant.Type.PackedFloat32Array: Floats(v.AsFloat32Array(), into); break;
                case Variant.Type.PackedVector2Array: { var a = v.AsVector2Array(); into.Add((long)a.Length); Floats(System.Runtime.InteropServices.MemoryMarshal.Cast<Vector2, float>(a), into); break; }
                case Variant.Type.PackedVector3Array: { var a = v.AsVector3Array(); into.Add((long)a.Length); Floats(System.Runtime.InteropServices.MemoryMarshal.Cast<Vector3, float>(a), into); break; }
                case Variant.Type.PackedVector4Array: { var a = v.AsVector4Array(); into.Add((long)a.Length); Floats(System.Runtime.InteropServices.MemoryMarshal.Cast<Vector4, float>(a), into); break; }
                case Variant.Type.PackedColorArray: { var a = v.AsColorArray(); into.Add((long)a.Length); Floats(System.Runtime.InteropServices.MemoryMarshal.Cast<Color, float>(a), into); break; }
                case Variant.Type.Object when v.AsGodotObject() is Resource r: Shared(r, into); break;
                case Variant.Type.Object when v.AsGodotObject() is null: break;
                default: throw new NotSupportedException($"a picture's look holds a {v.VariantType}, which its fingerprint can't read");
            }
        }

        static void Add(Vector3 a, Sink into) => Floats(stackalloc float[] { a.X, a.Y, a.Z }, into);
        static void Add(Color c, Sink into) => Floats(stackalloc float[] { c.R, c.G, c.B, c.A }, into);
        static void Floats(ReadOnlySpan<float> a, Sink into) { foreach (float x in a) into.Add((double)x); }

        /// <summary>A resource: its own print, taken once however many pictures hold it.</summary>
        void Shared(Resource r, Sink into)
        {
            ulong id = r.GetInstanceId();
            if (!_shared.TryGetValue(id, out PicturePrint known))
            {
                var own = new Sink();
                own.Add(r.GetClass());
                switch (r)
                {
                    case Shader s: own.Add(s.Code); break;
                    case ShaderMaterial m: Material(m, own); break;
                    case PrimitiveMesh: Settings(r, own); break;
                    case Mesh mesh: Faces(mesh, own); break;
                    case Texture t: Pixels(t, own); break;
                    default: Settings(r, own); break;
                }
                _shared[id] = known = own.Print();
                _held.Add(r);
            }
            into.Add(known.Exact);
            into.Add(known.Colours);
            into.Form(known.Forms);
        }

        static readonly Regex Uniform = new(@"^\s*uniform\s+(?:lowp\s+|mediump\s+|highp\s+)?\w+\s+(\w+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        /// <summary>A shader material: its shader, and what each of the shader's settings is set to.</summary>
        void Material(ShaderMaterial m, Sink into)
        {
            into.Add((long)m.RenderPriority);
            Read(m.NextPass, into);
            Read(m.Shader, into);
            foreach (Match u in Uniform.Matches(m.Shader.Code))
            {
                into.Add(u.Groups[1].Value);
                Variant set = m.GetShaderParameter(u.Groups[1].Value);
                if (!OfFaces(m, set)) Read(set, into);
            }
        }

        /// <summary>Whether this is the blocks' own material holding a whole set of signs: a look has those its faces show (<see cref="Shown"/>), and no other.</summary>
        bool OfFaces(ShaderMaterial m, Variant set) =>
            OfBlocks(m) && set.VariantType == Variant.Type.Object
            && set.AsGodotObject() is Texture2DArray sheet && (sheet == _signs || sheet == BlockMaterials.StencilSheet);

        void Faces(Mesh mesh, Sink into)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                bool blocks = OfBlocks(mesh.SurfaceGetMaterial(s));
                into.Add((long)mesh._SurfaceGetPrimitiveType(s));
                Godot.Collections.Array a = mesh.SurfaceGetArrays(s);
                if (a.Count == 0 || a[(int)Mesh.ArrayType.Vertex].VariantType == Variant.Type.Nil) throw new InvalidOperationException($"a {mesh.GetClass()}'s faces can't be read back");
                for (int k = 0; k < a.Count; k++)
                    if ((Mesh.ArrayType)k is Mesh.ArrayType.Tangent) continue; // (from the normals and the picture places, in coarser steps)
                    else if ((Mesh.ArrayType)k is Mesh.ArrayType.Color or Mesh.ArrayType.Index) Read(a[k], into);
                    else if (blocks && (Mesh.ArrayType)k is Mesh.ArrayType.TexUV2 && a[k].VariantType == Variant.Type.PackedVector2Array) Form(Shown(a[k].AsVector2Array(), into), into);
                    else Form(a[k], into);
                Read(mesh.SurfaceGetMaterial(s), into);
            }
        }

        readonly Dictionary<string, string> _pictures = new();

        /// <summary>
        /// The corners' paint on the blocks' own faces with each sign's number taken out, and what it stood for put in once a run of corners: its name and its picture.
        /// The number is only its place in a list, which moves when another sign joins.
        /// </summary>
        Vector2[] Shown(Vector2[] paint, Sink into)
        {
            string last = null;
            for (int i = 0; i < paint.Length; i++)
            {
                (uint accent, int flags) = ((uint)paint[i].X, (int)paint[i].Y);
                string shown = null;
                if (BlockMaterials.StencilOf(flags, accent) is (>= 0, var turn) mark)
                {
                    Known(mark.Place, _lists.Stencils, "stencil");
                    FaceLook bare = BlockMaterials.Stencilled(new FaceLook(default, accent, flags), 0, turn);
                    paint[i] = new Vector2(bare.Accent, bare.Flags);
                    shown = PictureOf("stencil " + _lists.Stencils[mark.Place], () => _lists.Masks[mark.Place]);
                }
                else if ((flags & BlockMaterials.SignMark) == BlockMaterials.SignMark)
                {
                    Known(accent, _lists.Pictures, "sign");
                    paint[i] = new Vector2(0f, flags);
                    shown = PictureOf("sign " + _lists.Pictures[(int)accent], () => _lists.Drawing(_lists.Pictures[(int)accent]));
                }
                if (shown == last) continue;
                into.Add((long)i);
                into.Add(shown ?? "none");
                last = shown;
            }
            return paint;
        }

        static void Known(long place, IReadOnlyList<string> names, string what)
        {
            if (place >= names.Count) throw new InvalidOperationException($"a look's faces show {what} {place}, and there are {names.Count}: its picture's print can't say which it is");
        }

        /// <summary>A sign's name and its picture's own print, the picture read once.</summary>
        string PictureOf(string name, Func<Image> picture)
        {
            if (_pictures.TryGetValue(name, out string known)) return known;
            var own = new Sink();
            Pixels(picture(), name, own);
            return _pictures[name] = $"{name} {own.Print().Exact}";
        }

        static void Form(Variant a, Sink into)
        {
            ReadOnlySpan<float> all = a.VariantType switch
            {
                Variant.Type.Nil => default,
                Variant.Type.PackedVector3Array => System.Runtime.InteropServices.MemoryMarshal.Cast<Vector3, float>(a.AsVector3Array()),
                Variant.Type.PackedVector2Array => System.Runtime.InteropServices.MemoryMarshal.Cast<Vector2, float>(a.AsVector2Array()),
                Variant.Type.PackedFloat32Array => a.AsFloat32Array(),
                Variant.Type.PackedByteArray => System.Array.ConvertAll(a.AsByteArray(), b => b / 255f), // (what each corner is made of, a drawn gun's: in steps of a colour's)
                _ => throw new NotSupportedException($"a mesh holds a {a.VariantType}, which its fingerprint can't read"),
            };
            into.Add((long)all.Length);
            foreach (float x in all) into.Form(x);
        }

        /// <summary>The signs' pictures on the blocks: a run with no window can't read a layered texture back, so they are read where it was made from.</summary>
        readonly Texture2DArray _signs = BlockMaterials.Opaque.GetShaderParameter("signs").As<Texture2DArray>();

        /// <summary>An image's pixels, or every layer's.</summary>
        void Pixels(Texture t, Sink into)
        {
            IEnumerable<Image> images = t switch
            {
                Texture2DArray signs when signs == _signs => Sign.Named.Select(SignSet.Picture),
                Texture2DArray masks when masks == BlockMaterials.StencilSheet => SignSet.MaskPictures(Stencils.Names.Count),
                Texture2D flat => new[] { flat.GetImage() },
                _ => throw new NotSupportedException($"a picture's look holds a {t.GetClass()}, which its fingerprint can't read"),
            };
            foreach (Image i in images) Pixels(i, $"a {t.GetClass()}", into);
        }

        static void Pixels(Image i, string whose, Sink into)
        {
            if (i == null || i.IsEmpty()) throw new InvalidOperationException($"{whose}'s pixels can't be read back");
            into.Add((long)i.GetWidth());
            into.Add((long)i.GetFormat());
            into.Add(i.GetData());
        }
    }
}
