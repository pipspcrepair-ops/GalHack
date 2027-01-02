using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>
/// Every device's data against the owner's rules (12 Dec), in each of its styles: what each block of it seals, stated with no
/// default, and only where its shape is solid across the whole face with no open path through the block to another face (a dead
/// end seals); nothing drawn outside its box; no two of its surfaces laid on one another; displays and bays on the front only;
/// no detail piece floating. Then a thruster's seal:
/// its body blocks seal, its nozzle blocks don't; and styles: picked per placement, saved in blueprints, A when none is named.
/// </summary>
public partial class BuildTest
{
    void DeviceTests()
    {
        Run("Device data: every face that seals is solid across the whole face, with no open path to another (every style)", TestDeviceSeals);
        Run("Device data: inside the box, nothing laid on anything", () => TestDeviceForms(Looks(Devices)));
        Run("Core and machines (with the vessel and items parts): inside the box, nothing laid on anything",
            () => TestDeviceForms(Looks(AllDevices.Where(t => t.IsCore || t.Function is "constructor" or "deconstructor" or "factory"))));
        Run("Skins", TestSkins);
        Run("Landing legs", TestLegs);
        Run("Displays and bays on the front only", TestDisplayFaces);
        Run("Nothing floats: every detail piece touches its block", TestDetailTouches);
        Run("Blocks flush on every face of a core and a fabricator: no gap, nothing through", TestFlush);
        Run("Thruster: body blocks seal, nozzle blocks don't", TestThrusterSeal);
        Run("Styles: picked per placement, sealed by their own shape, saved in a blueprint, A when none is named", TestStyles);
        Run("Drawn looks: every kind's styles, seals as the sheet labels them, and every moving piece's sweep inside its box", TestDrawnLooks);
        Run("Device solids: few boxes, met where they are drawn", TestSolids);
        Run("Device sides: each names what it shows, none a copy of another, every recess in hull", TestDeviceSides);
        Run("Device signs: in the set, inside their faces, square and the right way round", TestDeviceSigns);
        Run("Ship weapons: own forms, the mount face their only seal, turrets aimed inside their box, clear arcs and lines of fire", TestWeapons);
        Run("Guns on feet", TestGunFeet);
        Run("Which way faces are lit", TestNormals);
    }

    IEnumerable<BlockType> Devices => _cat.Types.Skip(1).Where(t => !t.IsArmor);

    /// <summary>Each type in each of its styles (A, the type itself, first).</summary>
    static IEnumerable<BlockType> Looks(IEnumerable<BlockType> types) => types.SelectMany(t => t.Styles ?? new[] { t });

    static IEnumerable<BlockType> AllDevices => GameData.Catalogue.Types.Skip(1).Where(t => !t.IsArmor);

    /// <summary>A display: a lit screen showing a symbol (a window is any recess's mouth: relief cut into a face).</summary>
    static bool IsDisplay(Part p) => p.Style == PartStyle.Glow && p.Finish is { Symbol: not DeviceSymbol.None };

    /// <summary>The box faces a part sits on: its mount, else every side its box reaches.</summary>
    static IEnumerable<Dir> FacesOf(Part p) => p.Mount is Dir m ? new[] { m } : Dirs.All.Where(d =>
    {
        float reach = d.Sign() > 0 ? Geometry.Get(p.Max, d.Axis()) : -Geometry.Get(p.Min, d.Axis());
        return reach >= 0.5f - 0.006f;
    });

    /// <summary>
    /// The owner's rule (12 Dec: "don't put displays on sides that are intended to be against a wall or on the outside"): a
    /// component with a display names its front, which is no mount or outside face; its displays and bays are on the front
    /// only, inside the box; and a display is read (<see cref="DeviceDetail.DisplayOn"/>) exactly where it
    /// draws a window for one, a lit symbol set back behind it.
    /// </summary>
    void TestDisplayFaces()
    {
        var noFront = new List<string>();
        var wrong = new List<string>();
        var misread = new List<string>();
        int shown = 0, bays = 0, windowed = 0, plain = 0;
        static N.Vector4 Across(Dir d, Part p)
        {
            N.Vector3 right = DeviceDetail.OnFace(d, 1f, 0f, 0f), up = DeviceDetail.OnFace(d, 0f, 1f, 0f);
            var at = p.Polygons.SelectMany(q => q.Points).Select(v => new N.Vector2(N.Vector3.Dot(v, right), N.Vector3.Dot(v, up))).ToList();
            N.Vector2 lo = at.Aggregate(N.Vector2.Min), hi = at.Aggregate(N.Vector2.Max);
            return new N.Vector4(lo, hi.X, hi.Y);
        }
        static bool Same(N.Vector4 a, N.Vector4 b) => N.Vector4.Distance(a, b) < 1e-4f;
        foreach (BlockType t in Looks(AllDevices))
        {
            var displays = t.Parts.Concat(t.Detail).Where(IsDisplay).ToList();
            if (displays.Count > 0 && (t.Front is not Dir front || BlockType.Has(t.PlainFaces, front)))
                noFront.Add($"{t.Id} ({(t.Front is Dir f ? $"front {Dirs.Names[(int)f]} is a mount or outside face" : "no front")})");
            foreach (Part p in displays.Concat(t.Parts.Where(p => p.Bay)))
            {
                shown += IsDisplay(p) ? 1 : 0;
                bays += p.Bay ? 1 : 0;
                foreach (Dir d in FacesOf(p))
                    if (d != t.Front || BlockType.Has(t.PlainFaces, d)) wrong.Add($"{t.Id}: a {(p.Bay ? "bay" : "display")} on {Dirs.Names[(int)d]}");
                if (p.Polygons.Any(q => q.Points.Any(v => MathF.Abs(v.X) > 0.5001f || MathF.Abs(v.Y) > 0.5001f || MathF.Abs(v.Z) > 0.5001f)))
                    wrong.Add($"{t.Id}: a display past its box");
            }
            var drawn = new List<N.Vector4>();
            if (t.Front is Dir face)
            {
                var windows = t.Detail.Where(p => p.Window && p.Mount == face).SelectMany(p => p.Pieces ?? new List<Part> { p }).Select(p => Across(face, p)).ToList();
                drawn = displays.Where(p => p.Mount == face).Select(p => Across(face, p)).Where(p => windows.Any(w => Same(w, p))).ToList();
            }
            var read = DeviceDetail.DisplayOn(t) is var (u0, v0, u1, v1) ? new[] { new N.Vector4(u0, v0, u1, v1) } : Array.Empty<N.Vector4>();
            if (drawn.Count != read.Length || drawn.Count == 1 && !Same(drawn[0], read[0]))
                misread.Add($"{Named(t)}: draws {string.Join(" ", drawn.DefaultIfEmpty())}, read {string.Join(" ", read.DefaultIfEmpty())}");
            if (drawn.Count > 0) windowed++;
            else plain++;
        }
        Check(noFront.Count == 0, $"every component with a display names a front that is no mount or outside face ({string.Join(", ", noFront)})");
        Check(wrong.Count == 0 && shown > 0 && bays > 0, $"{shown} display pieces and {bays} bays all on their component's front, inside the box ({string.Join("; ", wrong.Distinct())})");
        Check(misread.Count == 0 && windowed > 0 && plain > 0, $"a look has a display exactly where it draws a window for one: {windowed} looks do, {plain} draw none and have none ({string.Join("; ", misread)})");
    }

    /// <summary>
    /// The owner's rule (12 Dec: "don't hover a display in mid air where the part is hollowed out"): every detail piece touches a
    /// solid surface of its own block: it touches or overlaps one of the block's parts, or a piece that does.
    /// </summary>
    void TestDetailTouches()
    {
        var floating = new List<string>();
        int pieces = 0;
        foreach (BlockType t in Looks(AllDevices))
        {
            // Piece by convex piece: a drawn look's merged detail is held when every piece of it is.
            var solid = t.Parts.SelectMany(p => p.Pieces ?? new List<Part> { p }).ToList();
            // Each solid piece held by the box's side it reaches, or by a held piece it touches; each piece of detail by what it touches, never by the side.
            static bool AtSide(Part p) => Enumerable.Range(0, 3).Any(a => Geometry.Get(p.Min, a) <= -0.5f + 1e-3f || Geometry.Get(p.Max, a) >= 0.5f - 1e-3f);
            var stands = solid.Select(p => t.Styles == null || AtSide(p)).ToArray(); // (a drawn look's: the kept builds' parts are their data's)
            var each = t.Detail.SelectMany((d, k) => (d.Pieces ?? new List<Part> { d }).Select(p => (k, p))).ToList();
            var held = new bool[each.Count];
            for (bool more = true; more;)
            {
                more = false;
                for (int i = 0; i < solid.Count; i++)
                    if (!stands[i] && (Enumerable.Range(0, solid.Count).Any(j => stands[j] && Touch(solid[i], solid[j])) || Enumerable.Range(0, each.Count).Any(j => held[j] && Touch(solid[i], each[j].p))))
                        stands[i] = more = true;
                for (int i = 0; i < each.Count; i++)
                    if (!held[i] && (Enumerable.Range(0, solid.Count).Any(j => stands[j] && Touch(each[i].p, solid[j])) || Enumerable.Range(0, each.Count).Any(j => held[j] && Touch(each[i].p, each[j].p))))
                        held[i] = more = true;
            }
            for (int i = 0; i < solid.Count; i++)
                if (!stands[i]) floating.Add($"{Named(t)}: part {solid[i].Min:F2}..{solid[i].Max:F2}");
            pieces += t.Detail.Count;
            var loose = Enumerable.Range(0, each.Count).Where(i => !held[i]).ToList();
            if (loose.Count > 0) floating.Add($"{Named(t)}: {loose.Count} loose, {string.Join(" ", loose.Take(8).Select(i => $"detail{each[i].k} {each[i].p.Min:F3}..{each[i].p.Max:F3}"))}");
        }
        Check(floating.Count == 0 && pieces > 0, $"every part stands on its box's side or on a part that does, and every one of {pieces} detail pieces touches its block ({string.Join("; ", floating)})");
    }

    /// <summary>
    /// Steel built against every face of a core, and of each tier of fabricator (every cell of every side, in five turns): no
    /// face is drawn on the device's outside (each steel face against it is hidden, and so is each of its own: no gap), and
    /// nothing is drawn between its box and the steel's far faces (nothing of it stands through). What it draws inside its box,
    /// shut in, is never seen.
    /// </summary>
    void TestFlush()
    {
        Catalogue all = GameData.Catalogue;
        BlockType steel = all.Type("iron-plated");
        var wrong = new List<string>();
        int cases = 0;
        foreach (BlockType t in AllDevices.Where(t => t.IsCore))
            for (int rot = 0; rot < Orientations.Count; rot += 5)
            {
                var s = new Structure(all);
                s.Set(Int3.Zero, Building.Make(s, t, rot: rot));
                var own = Footprint.Cells(Int3.Zero, t, rot).ToHashSet();
                foreach (Int3 c in own)
                    foreach (Dir d in Dirs.All)
                        if (!own.Contains(c + d.Vec())) s.Set(c + d.Vec(), Building.Make(s, steel));
                float size = s.Grid.CellSize;
                N.Vector3 lo = new N.Vector3(own.Min(c => c.X), own.Min(c => c.Y), own.Min(c => c.Z)) - N.Vector3.One * 0.5f;
                N.Vector3 hi = new N.Vector3(own.Max(c => c.X), own.Max(c => c.Y), own.Max(c => c.Z)) + N.Vector3.One * 0.5f;
                const float E = 1e-3f;
                int onIt = 0, through = 0;
                foreach (Int3 chunk in s.Chunks.Keys)
                {
                    MeshBuffers m = ChunkMesher.Build(s, chunk).Opaque;
                    for (int i = 0; i < m.Indices.Count; i += 3)
                    {
                        Godot.Vector3 g = (m.Vertices[m.Indices[i]] + m.Vertices[m.Indices[i + 1]] + m.Vertices[m.Indices[i + 2]]) / (3f * size);
                        var c = new N.Vector3(g.X, g.Y, g.Z);
                        bool inside = c.X > lo.X - E && c.Y > lo.Y - E && c.Z > lo.Z - E && c.X < hi.X + E && c.Y < hi.Y + E && c.Z < hi.Z + E;
                        bool deep = c.X > lo.X + E && c.Y > lo.Y + E && c.Z > lo.Z + E && c.X < hi.X - E && c.Y < hi.Y - E && c.Z < hi.Z - E;
                        // A steel face lies on its cell's side: one coordinate a half-cell step.
                        bool onCell = MathF.Abs(c.X - MathF.Round(c.X - 0.5f) - 0.5f) < E || MathF.Abs(c.Y - MathF.Round(c.Y - 0.5f) - 0.5f) < E || MathF.Abs(c.Z - MathF.Round(c.Z - 0.5f) - 0.5f) < E;
                        if (inside && !deep) onIt++;
                        else if (!inside && !onCell) through++;
                    }
                }
                cases++;
                if (onIt > 0 || through > 0) wrong.Add($"{t.Id} turn {rot}: {onIt} triangles on its outside, {through} between it and the steel's far faces");
            }
        Check(cases > 0 && wrong.Count == 0, $"steel built flush on every face of the core and every fabricator ({cases} cases): no gap, nothing through{(wrong.Count > 0 ? "; " + string.Join("; ", wrong.Take(6)) : "")}");
    }

    /// <summary>
    /// Do two parts touch or overlap: no face of either has all of the other in front of it (both convex, else by their skins; one met only
    /// edge to edge counts as touching, a near miss the check lets by).
    /// </summary>
    static bool Touch(Part a, Part b)
    {
        N.Vector3[][] fa = a.Polygons.Select(p => p.Points).ToArray(), fb = b.Polygons.Select(p => p.Points).ToArray();
        return Convex(fa) && Convex(fb) ? !Apart(a, b) && !Apart(b, a) : SkinsMeet(fa, fb, -1e-3f);
    }

    /// <summary>Does a piece lie behind every one of its own faces? One turned with a waist, or bent, doesn't: what it meets goes by its skin (<see cref="SkinsMeet"/>).</summary>
    static bool Convex(N.Vector3[][] faces) => faces.All(f =>
    {
        N.Vector3 n = Newell(f);
        float lo = faces.Min(g => g.Min(v => N.Vector3.Dot(n, v - f[0]))), hi = faces.Max(g => g.Max(v => N.Vector3.Dot(n, v - f[0])));
        return MathF.Min(-lo, hi) < 1e-3f;
    });

    /// <summary>
    /// Do two pieces of any form meet, by their skins: an edge of one through a face of the other with both its ends over <paramref name="deep"/> off that
    /// face, or a corner of one inside the other and that far from its skin; under 0, near enough counts too (that near, or nearer).
    /// </summary>
    static bool SkinsMeet(N.Vector3[][] a, N.Vector3[][] b, float deep)
    {
        float near = MathF.Max(0f, -deep), by = MathF.Max(0f, deep);
        static (N.Vector3 Lo, N.Vector3 Hi) Box(IEnumerable<N.Vector3> v) => (v.Aggregate(N.Vector3.Min), v.Aggregate(N.Vector3.Max));
        static bool Clear((N.Vector3 Lo, N.Vector3 Hi) p, (N.Vector3 Lo, N.Vector3 Hi) q, float gap) =>
            p.Lo.X > q.Hi.X + gap || q.Lo.X > p.Hi.X + gap || p.Lo.Y > q.Hi.Y + gap || q.Lo.Y > p.Hi.Y + gap || p.Lo.Z > q.Hi.Z + gap || q.Lo.Z > p.Hi.Z + gap;
        var (ba, bb) = (Box(a.SelectMany(f => f)), Box(b.SelectMany(f => f)));
        if (Clear(ba, bb, near)) return false;
        static List<N.Vector3[]> Cut(N.Vector3[][] of) => of.SelectMany(f => Enumerable.Range(1, f.Length - 2).Select(i => new[] { f[0], f[i], f[i + 1] })).ToList();
        List<N.Vector3[]> wa = Cut(a), wb = Cut(b);
        var ta = wa.Select(t => (T: t, Box: Box(t))).Where(t => !Clear(t.Box, bb, near)).ToList();
        var tb = wb.Select(t => (T: t, Box: Box(t))).Where(t => !Clear(t.Box, ba, near)).ToList();
        bool Through(N.Vector3 p, N.Vector3 q, N.Vector3[] t)
        {
            N.Vector3 n = Newell(t);
            float u = N.Vector3.Dot(n, p - t[0]), v = N.Vector3.Dot(n, q - t[0]);
            return u * v < 0 && MathF.Min(MathF.Abs(u), MathF.Abs(v)) > by && Over(p + (q - p) * (u / (u - v)), t, n, -by);
        }
        static bool Over(N.Vector3 x, N.Vector3[] t, N.Vector3 n, float past)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 3; i++) { N.Vector3 e = t[(i + 1) % 3] - t[i]; if (e.LengthSquared() < 1e-14f) return false; float s = N.Vector3.Dot(N.Vector3.Cross(n, N.Vector3.Normalize(e)), x - t[i]); lo = MathF.Min(lo, s); hi = MathF.Max(hi, s); }
            return lo >= -past || hi <= past; // (past under 0: that far inside its edges)
        }
        static float Off(N.Vector3 p, N.Vector3 q, N.Vector3 r, N.Vector3 s) // how far two edges pass each other by
        {
            N.Vector3 d = q - p, e = s - r, w = p - r;
            float A = N.Vector3.Dot(d, d), B = N.Vector3.Dot(d, e), C = N.Vector3.Dot(e, e), D = N.Vector3.Dot(d, w), E = N.Vector3.Dot(e, w), k = A * C - B * B;
            if (A < 1e-14f || C < 1e-14f) return float.MaxValue;
            float i = k < 1e-12f ? 0f : Math.Clamp((B * E - C * D) / k, 0f, 1f), j = Math.Clamp((B * i + E) / C, 0f, 1f);
            i = Math.Clamp((B * j - D) / A, 0f, 1f);
            return N.Vector3.Distance(p + d * i, r + e * j);
        }
        foreach (var (t, x) in ta)
            foreach (var (u, y) in tb)
            {
                if (Clear(x, y, near)) continue;
                for (int i = 0; i < 3; i++) if (Through(t[i], t[(i + 1) % 3], u) || Through(u[i], u[(i + 1) % 3], t)) return true;
                if (deep >= 0f) continue;
                N.Vector3 nt = Newell(t), nu = Newell(u);
                for (int i = 0; i < 3; i++)
                {
                    if (MathF.Abs(N.Vector3.Dot(nu, t[i] - u[0])) <= near && Over(t[i], u, nu, near) || MathF.Abs(N.Vector3.Dot(nt, u[i] - t[0])) <= near && Over(u[i], t, nt, near)) return true;
                    for (int j = 0; j < 3; j++) if (Off(t[i], t[(i + 1) % 3], u[j], u[(j + 1) % 3]) <= near) return true;
                }
            }
        // No skin through the other: one lies wholly inside the other, or they are apart.
        static bool Inside(N.Vector3 p, List<N.Vector3[]> skin) => new[] { new N.Vector3(0.531f, 0.317f, 0.786f), new N.Vector3(-0.613f, 0.722f, 0.321f), new N.Vector3(0.219f, -0.911f, -0.35f) }.All(d => skin.Count(t =>
        {
            N.Vector3 n = Newell(t);
            float k = N.Vector3.Dot(n, d);
            return MathF.Abs(k) > 1e-7f && N.Vector3.Dot(n, t[0] - p) / k is > 0 and var far && Over(p + d * far, t, n, 0f);
        }) % 2 == 1);
        return Inside(a[0][0], wb) && Deep(a[0][0], wb) || Inside(b[0][0], wa) && Deep(b[0][0], wa);
        bool Deep(N.Vector3 p, List<N.Vector3[]> skin) => by == 0f || skin.All(t => { N.Vector3 n = Newell(t); return MathF.Abs(N.Vector3.Dot(n, p - t[0])) > by || !Over(p, t, n, by); });
    }

    /// <summary>Is some face of <paramref name="a"/> a plane with every corner of <paramref name="b"/> over a millimetre in front of it?</summary>
    static bool Apart(Part a, Part b) => a.Polygons.Any(pa =>
    {
        N.Vector3 n = N.Vector3.Normalize(pa.Normal);
        return b.Polygons.All(pb => pb.Points.All(v => N.Vector3.Dot(n, v - pa.Points[0]) > 1e-3f));
    });

    /// <summary>
    /// The style mechanism on a catalogue given test styles for the generators: B an open frame that seals nothing, C a solid block
    /// with a recess in its front closed at the back, D one with a channel from its front turning up out of its top. A is the type
    /// itself; a block made in B keeps the type's id and stats but takes B's parts and seal (the face tables too); a blueprint
    /// saves B after the id and loads it back; a block line naming no style is A; a style the type hasn't is refused. The seal
    /// rule on the shapes: C's recess is a dead end and seals; D's channel is covered seen straight on, but joins its front and top,
    /// so neither seals.
    /// </summary>
    static void TestStyles()
    {
        static string Style(string id, string airtight, params string[] boxes) =>
            $"{{\"id\": \"{id}\", \"name\": \"{id.ToUpperInvariant()}\", \"airtight\": {airtight}, \"collide\": \"parts\", \"parts\": [{string.Join(", ", boxes.Select(x => $"{{\"box\": [{x}]}}"))}]}}";
        string row = "{\"schema\": \"galhack.styles\", \"version\": 1, \"styles\": {\"generator\": [{\"id\": \"a\", \"name\": \"A\", \"look\": \"generator-a\"}, "
            + Style("b", "\"none\"", "-0.5, -0.5, -0.5, -0.4, 0.5, 0.5", "0.4, -0.5, -0.5, 0.5, 0.5, 0.5") + ", "
            + Style("c", "\"all\"", "-0.5, -0.5, -0.2, 0.5, 0.5, 0.5", "-0.5, -0.5, -0.5, -0.3, 0.5, -0.2", "0.3, -0.5, -0.5, 0.5, 0.5, -0.2",
                "-0.3, -0.5, -0.5, 0.3, -0.3, -0.2", "-0.3, 0.3, -0.5, 0.3, 0.5, -0.2") + ", "
            + Style("d", "[\"-z\", \"+y\"]", "-0.5, -0.5, -0.5, -0.1, 0.5, 0.5", "0.1, -0.5, -0.5, 0.5, 0.5, 0.5", "-0.1, -0.5, -0.5, 0.1, -0.1, 0.5",
                "-0.1, -0.1, 0.1, 0.1, 0.1, 0.5", "-0.1, 0.1, -0.5, 0.1, 0.5, -0.1", "-0.1, 0.1, 0.1, 0.1, 0.5, 0.5") + "]}}";
        Catalogue cat = Catalogue.Load(name => name == Catalogue.StylesFile ? row : GameData.ReadText($"{GameData.DataDir}/{name}"));
        BlockType gen = cat.Type("generator-t1");
        Check(gen.StyleCount == 4 && gen.Styles[0] == gen && gen.StyleId == "a", $"{gen.Id} has A (itself), B, C and D ({gen.StyleCount} styles)");
        BlockType recess = gen.Styles[2], channel = gen.Styles[3];
        Check(!SealFaults(recess).Any(), $"a recess closed at its back is a dead end: C seals all round ({string.Join("; ", SealFaults(recess))})");
        var joins = SealFaults(channel).ToList();
        Check(joins.Any(f => f.EndsWith("-z to +y")) && joins.Any(f => f.EndsWith("+y to -z")),
            $"a channel covered seen straight on still breaks both faces it joins: D's front and top ({string.Join("; ", joins)})");
        BlockType b = gen.Styles[1];
        Check(b.Id == gen.Id && b.Index == gen.Index && b.Mass == gen.Mass && b.Size == gen.Size && b.Parts.Count == 2 && b.Detail.Count == 0,
            "B keeps the type's id, index, stats and size and takes its own parts, no detail rule");
        Check(Catalogue.TryGetStyle(gen, "b", out int one) && one == 1 && !Catalogue.TryGetStyle(gen, "z", out _), "a type knows its styles by id");

        var s = new Structure(cat);
        PlaceError[] placed = { Building.Place(s, new Int3(1, 0, 0), Building.Make(s, cat.CoreType), Claim.None),
            Building.Place(s, new Int3(0, 0, 0), Building.Make(s, gen), Claim.None), Building.Place(s, new Int3(2, 0, 0), Building.Make(s, gen, style: 1), Claim.None),
            Building.Place(s, new Int3(3, 0, 0), Building.Make(s, gen, style: 3), Claim.None) };
        Block a = s.Get(new Int3(0, 0, 0)), made = s.Get(new Int3(2, 0, 0));
        Check(placed.All(e => e == PlaceError.None) && s.TypeOf(made) == gen && s.LookOf(made) == b && s.LookOf(a) == gen, $"a block in B is the type, drawn and sealed as B ({string.Join(", ", placed)})");
        Check(cat.SealMask(a) != 0 && cat.SealMask(made) == 0, $"the face tables seal by the style's shape (A {cat.SealMask(a):x}, B {cat.SealMask(made):x})");
        Check(Building.Make(s, gen, style: 9).Shape == 0, "a style the type hasn't makes A");

        string text = Blueprint.Save(s);
        Check(text.Contains($" {gen.Id} b") && text.Contains($" {gen.Id} d") && !text.Contains($" {gen.Id} a"), "a blueprint names B and D after the id and nothing for A");
        Structure back = Blueprint.Load(text, cat, out List<string> errors);
        Check(errors.Count == 0 && back.LookOf(back.Get(new Int3(2, 0, 0))) == b && back.LookOf(back.Get(new Int3(0, 0, 0))) == gen,
            $"the blueprint loads B back and A where it names none ({string.Join("; ", errors)})");
        Blueprint.Load(text.Replace($" {gen.Id} d", $" {gen.Id} z"), cat, out List<string> wrong);
        Check(wrong.Count > 0, $"a style the type hasn't is refused ({string.Join("; ", wrong)})");
        Blueprint.Load(text, GameData.Catalogue, out List<string> plain);
        Check(plain.Count > 0, "a catalogue without the style (D) refuses it rather than guessing");
    }

    /// <summary>
    /// The approved device sheet (owner, 12 Dec: "Alright, lets go with that"): each kind has its styles, A first; what each seals
    /// is what the sheet labels it (machines all round; a solar panel and the shields their bottom, a hover plate and gear their
    /// mount top, a drill, laser or harvester its mount back and never its front; masts, lights and ladders nothing; a teleporter's
    /// booth all round, its glass tube its top and bottom, its ring gate its bottom; a cryopod its bottom, its base, its flanks and roof short of its other faces; a healing booth its bottom, its open frame nothing);
    /// every kind the sheet says moves has a moving or pulsing piece; and every moving piece, swept through its whole turn or
    /// stroke on the block's true size as the shader moves it, stays inside its box.
    /// </summary>
    void TestDrawnLooks()
    {
        var styles = new Dictionary<string, int>
        {
            ["gear"] = 1, ["door"] = 4,
            ["deconstructor"] = 2,
            ["light"] = 4, ["ladder"] = 1, ["teleporter"] = 3, ["cryopod"] = 1, ["healing-booth"] = 3,
        };
        // Each tier its own look (owner, 17 Dec: "keep the look between tiers distinct"); warp A and fold C stay, second styles of their tier 2.
        var tiers = new Dictionary<string, int> { ["fabricator-t1"] = 1, ["fabricator-t2"] = 1, ["fabricator-t3"] = 1, ["warp-drive-t1"] = 1, ["warp-drive-t2"] = 2, ["fold-drive-t1"] = 1, ["fold-drive-t2"] = 2,
            ["drill-t1"] = 1, ["mining-laser-t2"] = 1, ["mining-laser-t3"] = 3 };
        foreach (string line in new[] { "shield", "scanner", "comms", "solar", "gyro", "hover", "harvester" }) for (int i = 1; i <= 3; i++) tiers[$"{line}-t{i}"] = 1;
        foreach (string line in new[] { "generator", "capacitor", "container", "life-support" }) for (int i = 1; i <= (line == "life-support" ? 3 : 4); i++) tiers[$"{line}-t{i}"] = 1;
        var kinds = AllDevices.Where(t => styles.ContainsKey(t.Function) || tiers.ContainsKey(t.Id)).ToList();
        var wrong = kinds.Where(t => t.StyleCount != (tiers.TryGetValue(t.Id, out int own) ? own : t.Page != null ? 1 : styles[t.Function])).Select(t => $"{t.Id} {t.StyleCount}").ToList();
        wrong.AddRange(Looks(kinds.Where(t => tiers.ContainsKey(t.Id))).GroupBy(t => t.Look).Where(g => g.Count() > 1).Select(g => $"{g.Key} on {string.Join(" and ", g.Select(Named))}"));
        Check(wrong.Count == 0 && styles.Keys.All(f => kinds.Any(t => t.Function == f)), $"every kind has its styles, every tier ({string.Join(", ", wrong)})");

        // Bores (owner, 13 Dec: "you need a hole in the barrel for bullets/rockets/projectiles to come out of. lasers don't"): a weapon whose
        // row fires a projectile (it has ammo: rounds, shells, rockets, a plasma charge) has an open bore, its mouth inside its box and the
        // point its shots leave from; a beam (no ammo, or no weapon row: the lasers) has none.
        var rows = System.Text.Json.Nodes.JsonNode.Parse(GameData.ReadText(Godot.ProjectSettings.GlobalizePath("res://../../shared/Arms/data/mounted.json")), documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })["weapons"].AsArray()
            .ToDictionary(w => (string)w["item"], w => w["ammo"] != null);
        var bored = new List<string>();
        foreach (BlockType t in AllDevices.Where(t => t.Page != null))
        {
            var bores = Bores.Of(t);
            bool fires = rows.GetValueOrDefault(t.Id);
            bool inside = bores.All(b => MathF.Max(MathF.Abs(b.Mouth.Value.X), MathF.Max(MathF.Abs(b.Mouth.Value.Y), MathF.Abs(b.Mouth.Value.Z))) <= 0.5f + 1e-4f);
            bool leaves = Enumerable.Range(0, bores.Count).All(k => N.Vector3.Distance(Bores.Muzzle(t, k).Mouth, bores[k].Mouth.Value) < 1e-4f);
            if (fires != bores.Count > 0 || !inside || !leaves) bored.Add($"{t.Id} {(fires ? "fires rounds" : "a beam")}, {bores.Count} bores{(inside ? "" : ", a mouth outside its box")}{(leaves ? "" : ", shots not from its mouths")}");
        }
        Check(bored.Count == 0 && rows.Count(r => r.Value) >= 9, $"every weapon that fires a projectile has an open bore its shots leave from, inside its box, and no beam has one ({string.Join("; ", bored)})");

        const int all = 0x3f;
        int Bit(Dir d) => 1 << (int)d;
        string SealFault(BlockType t)
        {
            // What its outer faces seal, wholly: a cell solid through (a dead end) may seal a face on its own.
            int m = Dirs.All.Where(d => t.SealOn(d) == Coverage.Full).Aggregate(0, (a, d) => a | Bit(d)),
                some = Dirs.All.Where(d => t.SealOn(d) != Coverage.None).Aggregate(0, (a, d) => a | Bit(d));
            Dir back = (t.Front ?? Dir.NegZ).Opposite();
            bool ok = t.Page != null ? m == Bit(Dir.NegY) && some == m : t.Function switch // a weapon: its mount face only (owner, 12 Dec)
            {
                "solar" => m == Bit(Dir.NegY),
                "shield" => (m & Bit(Dir.NegY)) != 0 && (some & Bit(Dir.PosY)) == 0,
                "fold-drive" when t.Look == "fold-a" => m == (Bit(Dir.NegY) | Bit(Dir.PosY)),
                "fold-drive" when t.Look == "fold-b" => m == Bit(Dir.NegY) && (some & Bit(Dir.PosY)) == 0,
                "teleporter" when t.StyleName == "B" => m == (Bit(Dir.NegY) | Bit(Dir.PosY)),
                "teleporter" when t.StyleName == "C" => m == Bit(Dir.NegY),
                "hover" or "gear" => m == Bit(Dir.PosY),
                "harvester" => m == Bit(back) && (some & Bit(t.Front ?? Dir.NegZ)) == 0,
                "drill" or "mining-laser" => (m & Bit(back)) != 0 && (some & Bit(t.Front ?? Dir.NegZ)) == 0,
                "light" => m == (t.Look == "lamp-set-in" ? all : 0), // (one set into a ceiling fills its metre)
                "scanner" or "comms" or "ladder" => m == 0,
                "cryopod" => m == 0 && some == Bit(Dir.NegY), // its base, under its back cell alone: the one before it is open
                "healing-booth" => m == (t.StyleName == "C" ? 0 : Bit(Dir.NegY)), // its foot; C's two runners cover none
                "constructor" => (m & ~Bit(Dir.NegY)) == 0, // open to the room (owner, 17 Dec): its foot at most
                _ => m == all,
            };
            return ok ? null : $"{Named(t)} seals {m:x} whole, {some:x} in part";
        }
        var seals = Looks(kinds).Select(SealFault).Where(f => f != null).ToList();
        Check(seals.Count == 0, $"each style seals as the sheet labels it ({string.Join(", ", seals)})");

        var moves = new[] { "generator-a", "generator-c", "generator-d", "gyro-b", "gyro-d", "fabricator/a", "deconstructor/a", "deconstructor/b",
            "warp-a", "warp-c", "fold-a", "fold-b", "scanner-t1", "scanner-t2", "scanner-t3", "drill-a", "mining-laser", "laser-blades", "laser-rails", "laser-jaws",
            "harvester-a", "harvester-b", "harvester-c", "teleporter/a", "teleporter/b", "teleporter/c" };
        string Kind(BlockType t) => (t.Id.StartsWith("fabricator-t") ? "fabricator" : t.Function) + "/" + t.StyleId;
        bool Moving(Part p) => p.Motion != null || p.Finish?.Anim == LightAnim.Pulse;
        var still = Looks(kinds).Where(t => (moves.Contains(Kind(t)) || moves.Contains(t.Look)) && !t.Parts.Concat(t.Detail).Any(Moving)).Select(Named).ToList();
        Check(still.Count == 0, $"every kind the sheet says moves has a moving piece ({string.Join(", ", still)})");

        var (swept, outside) = Sweep(Looks(kinds));
        Check(swept > 0 && outside.Count == 0, $"all {swept} moving pieces stay inside their box through their whole turn or stroke ({string.Join(", ", outside.Distinct().Take(10))})");

        // Tools in use only (owner, 12 Dec): a drill's bits and a harvester's drums spin up and down while worked, and a teleporter's lights run only
        // while it sends (and on the pad it sends to), up in half a second, down in one; every other kind's run by themselves while it works (17 Dec).
        bool Tool(BlockType t) => t.Function is "drill" or "harvester";
        var spooled = Looks(kinds).Where(t => t.Parts.Concat(t.Detail).Any(p => p.Motion is { Kind: MotionKind.Spin or MotionKind.Slide } m && m.Spool?.Worked != (Tool(t) || t.IsTeleporter))).Select(Named).ToList();
        Check(spooled.Count == 0 && Looks(kinds).Where(Tool).All(t => Spooling.Of(t) == new Spool(1f, 1.5f)) && Looks(kinds).Where(t => t.IsTeleporter).All(t => Spooling.Of(t) == new Spool(0.5f, 1f)),
            $"a drill's and a harvester's moving pieces spin only in use, up in 1 s and down in 1.5 s, a teleporter's only as it sends, up in 0.5 s and down in 1 s; every other kind's on its own clock too, run while it works ({string.Join(", ", spooled)})");
        var spin = new Spooling(new Spool(1f, 1.5f)) { Input = true };
        var clocks = new List<double>();
        for (int i = 0; i < 40; i++) { if (i == 15) spin.Input = false; spin.Tick(0.1f); clocks.Add(spin.Clock); }
        var steps = clocks.Zip(clocks.Skip(1), (a, b) => b - a).ToList();
        Check(steps.Take(14).Zip(steps.Skip(1).Take(13)).All(p => p.Second >= p.First - 1e-9) && Math.Abs(steps[12] - 0.1) < 1e-6 && steps[15] > 0.05 && steps[30] < 1e-9
              && steps.Skip(15).Take(12).Zip(steps.Skip(16).Take(12)).All(p => p.Second <= p.First + 1e-9),
            $"held, it spins up to full in a second; let go, it coasts down to still over a second and a half, its clock never jumping (steps {string.Join(" ", steps.Select(d => d.ToString("F2")))})");
        var rig = new Structure(_cat);
        BlockType drill = _cat.Type("drill-t1");
        rig.Set(Int3.Zero, Building.Make(rig, drill));
        ChunkMeshData drawn = ChunkMesher.Build(rig, Int3.Zero);
        bool own = drawn.Own.TryGetValue(Int3.Zero, out MeshBuffers bits) && bits.Move1.Count > 0 && Enumerable.Range(0, bits.Move1.Count / 4).All(i => bits.Move1[i * 4 + 3] > BlockMaterials.SpoolMark / 2)
                   && Enumerable.Range(0, drawn.Opaque.Move1.Count / 4).All(i => drawn.Opaque.Move1[i * 4 + 3] == 0f);
        rig.SpinInput(Int3.Zero, true);
        rig.TickSpools(0.5f);
        Check(own && rig.SpoolAt(Int3.Zero) is { Speed: 0.5f, Input: true },
            $"a drill's bits are drawn apart, on its own clock, still until its spin input is held, then spinning up ({drawn.Own.Count} spooled, speed {rig.SpoolAt(Int3.Zero)?.Speed})");
    }

    /// <summary>
    /// Every moving piece of the looks swept through its whole turn or stroke on the block's true size, as the shader moves it (an
    /// aimed piece, or one riding it, through every bearing and its pitch from least to most): how many, and each look that leaves its box and where.
    /// </summary>
    static (int Swept, List<string> Outside) Sweep(IEnumerable<BlockType> looks)
    {
        var outside = new List<string>();
        int swept = 0;
        foreach (BlockType t in looks)
        {
            N.Vector3 size = t.Size.ToVector3(), half = size * 0.5f + new N.Vector3(0.005f);
            Aiming? aim = Aiming.Of(t);
            foreach (Part p in t.Parts.Concat(t.Detail).Where(p => p.Motion is { Kind: not MotionKind.Pulse }))
            {
                bool aimed = p.Motion.Value.AimedBy > 0;
                swept++;
                for (int k = 0; k < (aimed ? 32 * 9 : 32); k++)
                {
                    float a = MathF.Tau * (k % 32) / 32, pitch = aimed ? aim.Value.Least + (aim.Value.Most - aim.Value.Least) * (k / 32) / 8f : 0f;
                    foreach (N.Vector3 q in p.Polygons.SelectMany(g => g.Points))
                    {
                        N.Vector3 at = Posed(p.Motion, aim, size, q, a, a, pitch);
                        if (MathF.Abs(at.X) > half.X || MathF.Abs(at.Y) > half.Y || MathF.Abs(at.Z) > half.Z) { outside.Add($"{Named(t)} at {a:F2}{(aimed ? $", pitch {pitch * 180 / MathF.PI:F0}°" : "")}"); goto next; }
                    }
                }
                next:;
            }
        }
        return (swept, outside);
    }

    /// <summary>
    /// A point of a piece (box units) in its block's own metres, where its motion has it: turned <paramref name="a"/> round its spin or
    /// along its slide, then, aimed or riding an aimed piece, by its block's aim, as the shader moves it.
    /// </summary>
    static N.Vector3 Posed(PartMotion? motion, Aiming? aim, N.Vector3 size, N.Vector3 q, float a, float yaw, float pitch)
    {
        q *= size;
        if (motion is not PartMotion m) return q;
        N.Vector3 o = m.Pivot * size;
        q = m.Kind switch
        {
            MotionKind.Spin => o + N.Vector3.Transform(q - o, N.Quaternion.CreateFromAxisAngle(m.Axis, a)),
            MotionKind.Slide => q + m.Axis * size * MathF.Sin(a),
            MotionKind.Leaf => Cut(q + m.Axis * size * MathF.Abs(MathF.Sin(a))),
            _ => q,
        };
        return m.AimedBy > 0 ? aim.Value.Turn(m, q, size, yaw, pitch) : q;

        // A leaf past its jamb is drawn no further than it.
        N.Vector3 Cut(N.Vector3 p) { N.Vector3 to = N.Vector3.Normalize(m.Axis); return p - to * MathF.Max(0f, N.Vector3.Dot(p - o, to)); }
    }

    /// <summary>
    /// The looks' pieces that move apart (a still piece and a moving one, a turret's head and its barrels, a rotary and its cradle)
    /// at every pose, every 22.5° of bearing, five turns of a spin and seven pitches from least to most: no pair passes into each other deeper than
    /// <paramref name="gap"/> metres (a piece may ride on its bearing: a turntable on its race, a trunnion's ends on the slot's walls).
    /// A piece is a part's polygons that share corners, tried as a convex one or by its skin (<see cref="SkinsMeet"/>); decals lie on their pieces and are left aside. Each look and pose where two meet.
    /// </summary>
    static List<string> Meets(IEnumerable<BlockType> looks, float gap = 0.002f)
    {
        var met = new List<string>();
        foreach (BlockType t in looks)
        {
            N.Vector3 size = t.Size.ToVector3();
            Aiming? aim = Aiming.Of(t);
            var pieces = t.Parts.Concat(t.Detail).SelectMany(p => Pieces(p).Select(g => (Motion: p.Motion is { Kind: not MotionKind.Pulse } m ? m : (PartMotion?)null, Faces: g))).ToList();
            if (pieces.Select(x => x.Motion).Distinct().Count() < 2) continue;
            bool spins = pieces.Any(x => x.Motion is { Kind: MotionKind.Spin or MotionKind.Slide });
            bool[] convex = pieces.Select(x => Convex(x.Faces)).ToArray();
            // What turns in a recess is clear of the body the recess is cut in (a convex piece here, so whole): it is tried against what else stands in it, not its walls.
            var recesses = SideReading.Recesses(t, new List<string>());
            bool In(SideReading.Cut c, N.Vector3[][] piece) => piece.SelectMany(f => f).Select(q => (q + new N.Vector3(0.5f)) * size)
                .All(q => N.Vector3.Min(q - c.Min, c.Max - q) is var m && MathF.Min(m.X, MathF.Min(m.Y, m.Z)) > -1e-3f);
            bool Walls(SideReading.Cut c, N.Vector3[][] piece) => piece.SelectMany(f => f).Select(q => (q + new N.Vector3(0.5f)) * size).ToList() is var at
                && (at.Aggregate(N.Vector3.Min) - c.Min).Length() + (at.Aggregate(N.Vector3.Max) - c.Max).Length() < 2e-3f;
            var within = pieces.Select(x => recesses.FindIndex(c => In(c, x.Faces) && !Walls(c, x.Faces))).ToArray();
            int yaws = aim != null ? 16 : 1, pitches = aim != null ? 7 : 1, turns = spins ? 5 : 1; // five turns: never a rotary's symmetry
            for (int pose = 0; pose < yaws * pitches * turns; pose++)
            {
                float yaw = MathF.Tau * (pose % yaws) / yaws, a = MathF.Tau * (pose / yaws / pitches) / turns,
                    pitch = aim == null ? 0f : aim.Value.Least + (aim.Value.Most - aim.Value.Least) * (pose / yaws % pitches) / (pitches - 1f);
                var posed = pieces.Select(x => x.Faces.Select(f => f.Select(q => Posed(x.Motion, aim, size, q, a, yaw, pitch)).ToArray()).ToArray()).ToArray();
                var boxes = posed.Select(f => (Lo: f.SelectMany(v => v).Aggregate(N.Vector3.Min), Hi: f.SelectMany(v => v).Aggregate(N.Vector3.Max))).ToArray();
                for (int i = 0; i < pieces.Count; i++)
                    for (int j = i + 1; j < pieces.Count; j++)
                    {
                        if (Equals(pieces[i].Motion, pieces[j].Motion) || within[i] != within[j] && (pieces[i].Motion == null || pieces[j].Motion == null) && aim == null) continue;
                        var (li, hi) = boxes[i];
                        var (lj, hj) = boxes[j];
                        if (li.X > hj.X + gap || lj.X > hi.X + gap || li.Y > hj.Y + gap || lj.Y > hi.Y + gap || li.Z > hj.Z + gap || lj.Z > hi.Z + gap) continue;
                        if (convex[i] && convex[j] ? Apart(posed[i], posed[j], gap) : !SkinsMeet(posed[i], posed[j], gap)) continue;
                        met.Add($"{Named(t)} at bearing {yaw * 180 / MathF.PI:F0}°, pitch {pitch * 180 / MathF.PI:F0}°, turn {a * 180 / MathF.PI:F0}°: " +
                                $"{(pieces[i].Motion?.Kind.ToString() ?? "still")} piece round {(li + hi) / 2:F2} meets {(pieces[j].Motion?.Kind.ToString() ?? "still")} piece round {(lj + hj) / 2:F2}");
                        goto nextLook;
                    }
            }
            nextLook:;
        }
        return met;
    }

    /// <summary>A part's pieces: its polygons gathered where they share a corner, each piece's faces as corner lists; flat ones (decals) left out.</summary>
    static List<N.Vector3[][]> Pieces(Part p)
    {
        int n = p.Polygons.Count;
        var root = Enumerable.Range(0, n).ToArray();
        int Find(int i) => root[i] == i ? i : root[i] = Find(root[i]);
        var seen = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < n; i++)
            foreach (N.Vector3 v in p.Polygons[i].Points)
            {
                var key = ((int)MathF.Round(v.X * 1e4f), (int)MathF.Round(v.Y * 1e4f), (int)MathF.Round(v.Z * 1e4f));
                if (seen.TryGetValue(key, out int other)) root[Find(i)] = Find(other);
                else seen[key] = i;
            }
        return Enumerable.Range(0, n).GroupBy(Find).Select(g => g.Select(i => p.Polygons[i].Points).ToArray())
            .Where(faces =>
            {
                N.Vector3 o = faces[0][0], normal = Newell(faces[0]);
                return faces.SelectMany(f => f).Any(v => MathF.Abs(N.Vector3.Dot(normal, v - o)) > 1e-4f);
            }).ToList();
    }

    /// <summary>A polygon's unit normal by Newell's sum (either way round).</summary>
    static N.Vector3 Newell(N.Vector3[] f)
    {
        N.Vector3 n = N.Vector3.Zero;
        for (int i = 0; i < f.Length; i++) n += N.Vector3.Cross(f[i], f[(i + 1) % f.Length]);
        return n.LengthSquared() < 1e-20f ? N.Vector3.UnitY : N.Vector3.Normalize(n);
    }

    /// <summary>
    /// Do two convex pieces pass into each other no deeper than <paramref name="gap"/>: some axis (a face's normal of either, or across an
    /// edge of each) on which their spans overlap by no more than it (the separating axis test).
    /// </summary>
    static bool Apart(N.Vector3[][] a, N.Vector3[][] b, float gap)
    {
        var pa = a.SelectMany(f => f).ToArray();
        var pb = b.SelectMany(f => f).ToArray();
        static List<N.Vector3> Edges(N.Vector3[][] faces)
        {
            var d = new List<N.Vector3>();
            foreach (N.Vector3[] f in faces)
                for (int i = 0; i < f.Length; i++)
                {
                    N.Vector3 e = f[(i + 1) % f.Length] - f[i];
                    if (e.LengthSquared() < 1e-12f) continue;
                    e = N.Vector3.Normalize(e);
                    if (!d.Any(x => MathF.Abs(N.Vector3.Dot(x, e)) > 0.9999f)) d.Add(e);
                }
            return d;
        }
        var axes = a.Concat(b).Select(Newell).ToList();
        List<N.Vector3> ea = Edges(a), eb = Edges(b);
        foreach (N.Vector3 x in ea)
            foreach (N.Vector3 y in eb)
            {
                N.Vector3 c = N.Vector3.Cross(x, y);
                if (c.LengthSquared() > 1e-8f) axes.Add(N.Vector3.Normalize(c));
            }
        foreach (N.Vector3 n in axes)
        {
            float loA = float.MaxValue, hiA = float.MinValue, loB = float.MaxValue, hiB = float.MinValue;
            foreach (N.Vector3 v in pa) { float t = N.Vector3.Dot(n, v); loA = MathF.Min(loA, t); hiA = MathF.Max(hiA, t); }
            foreach (N.Vector3 v in pb) { float t = N.Vector3.Dot(n, v); loB = MathF.Min(loB, t); hiB = MathF.Max(hiB, t); }
            if (loB - hiA >= -gap || loA - hiB >= -gap) return true;
        }
        return false;
    }

    /// <summary>
    /// The ship weapons (owner, 12 Dec, option A; the bare gun and its drum, 29 Dec): each weapon is its own form, no tiers. A turret has one style, and seals its underside. A fixed gun has
    /// three (the salvage laser five: its three looks on feet): sealed on the plate under it, on feet, sealed at its back; it seals the side its plate is on and, on feet, nothing. None has a display or a bay; a turret's head yaws and its barrels pitch, inside its box at every
    /// bearing and pitch (the air round its head is its own), its barrels' reach at most half its footprint from the pivot; a fixed
    /// gun's front is its muzzle end; the gatling's barrels spin up and down with use. They sit on the weapons' pages.
    /// </summary>
    void TestWeapons()
    {
        var weapons = AllDevices.Where(t => t.Page != null).ToList();
        var pages = weapons.GroupBy(t => t.Page).ToDictionary(g => g.Key, g => g.Select(t => t.Id).ToList());
        Check(weapons.Count == 12 && pages.Keys.OrderBy(k => k).SequenceEqual(new[] { "FIXED GUNS", "HEAVY TURRETS", "TURRETS" }) && pages["FIXED GUNS"].Count == 5,
            $"twelve weapons on three pages: {string.Join("; ", pages.Select(p => $"{p.Key} {string.Join(" ", p.Value)}"))}");
        var sizes = new Dictionary<string, Int3>
        {
            ["gun-gatling"] = new(1, 1, 4), ["gun-cannon"] = new(1, 1, 6), ["gun-rocket"] = new(1, 1, 3), ["gun-laser"] = new(1, 1, 4), ["gun-salvage"] = new(1, 1, 4),
            ["turret-pd"] = new(2, 3, 2), ["turret-minigun"] = new(3, 3, 3), ["turret-flak"] = new(3, 3, 3), ["turret-rocket"] = new(3, 3, 3), ["turret-salvage"] = new(3, 3, 3),
            ["turret-plasma"] = new(4, 4, 4), ["turret-artillery"] = new(5, 5, 5),
        };
        static int Styles(BlockType t) => t.Id == "gun-salvage" ? 5 : t.Page == "FIXED GUNS" ? 3 : 1;
        static Coverage Seal(BlockType t, Dir d) => t.Feet.Length == 0 && d == (t.StyleId.EndsWith("sealed-back") ? Dir.PosZ : Dir.NegY) ? Coverage.Full : Coverage.None;
        var wrong = weapons.Where(t => !sizes.TryGetValue(t.Id, out Int3 z) || z != t.Size || t.StyleCount != Styles(t) || t.Front != Dir.NegZ || System.Text.RegularExpressions.Regex.IsMatch(t.Id, @"-t\d$"))
            .Select(t => $"{t.Id} {t.Size} {t.StyleCount} styles front {t.Front}").ToList();
        Check(wrong.Count == 0, $"each at its own size, a turret in one style, a fixed gun in three (the salvage laser five), no tier, its front its muzzle end or zero bearing ({string.Join(", ", wrong)})");
        var seals = Looks(weapons).Where(t => Dirs.All.Any(d => t.SealOn(d) != Seal(t, d)) || SealFaults(t).Any())
            .Select(t => $"{Named(t)} {string.Join(" ", Dirs.All.Select(d => $"{Dirs.Names[(int)d]}:{t.SealOn(d)}"))}").ToList();
        Check(seals.Count == 0, $"a turret and a sealed gun seal the side their plate is on, whole, and nothing else; a gun on feet seals nothing ({string.Join("; ", seals)})");
        var shown = weapons.Where(t => t.Parts.Concat(t.Detail).Any(p => p.Bay || p.Style == PartStyle.Glow && p.Finish is { Symbol: not DeviceSymbol.None })).Select(t => t.Id).ToList();
        Check(shown.Count == 0, $"no display or bay on any weapon ({string.Join(", ", shown)})");

        var turrets = weapons.Where(t => t.Id.StartsWith("turret-")).ToList();
        var reach = new List<string>();
        foreach (BlockType t in turrets)
        {
            if (Aiming.Of(t) is not Aiming aim) { reach.Add($"{t.Id} doesn't aim"); continue; }
            N.Vector3 size = t.Size.ToVector3(), pivot = aim.Pitch.Pivot * size;
            float far = t.Parts.Concat(t.Detail).Where(p => p.Motion is { Kind: MotionKind.Pitch }).SelectMany(p => p.Polygons).SelectMany(g => g.Points)
                .Max(x => N.Vector3.Dot(x * size - pivot, new N.Vector3(0, 0, -1)));
            if (far > 0.5f * MathF.Min(size.X, size.Z) + 0.01f) reach.Add($"{t.Id} reaches {far:F2} m");
        }
        Check(reach.Count == 0, $"each turret yaws and pitches, its barrels' reach from the pivot at most half its footprint ({string.Join(", ", reach)})");
        var (swept, outside) = Sweep(turrets);
        Check(swept >= turrets.Count * 2 && outside.Count == 0, $"every turret's head and barrels stay inside its box at every bearing and pitch: {swept} pieces ({string.Join(", ", outside.Distinct().Take(10))})");
        var met = Meets(weapons);
        Check(met.Count == 0, $"no piece of a weapon meets another that moves apart from it, at any bearing, pitch or spin: the gun tips between its fork's legs ({string.Join("; ", met.Take(6))})");

        BlockType gatling = _cat.Type("gun-gatling");
        var rotary = new[] { gatling, _cat.Type("turret-minigun") };
        Check(rotary.All(t => Spooling.Of(t) == new Spool(1f, 1.5f)) && weapons.Except(rotary).All(t => Spooling.Of(t) == null)
              && rotary[1].Parts.Concat(rotary[1].Detail).Any(p => p.Motion is { Kind: MotionKind.Spin, Rides: MotionKind.Pitch }),
            "the gatling's and the minigun's barrels spin up in a second and down in a second and a half with use, the minigun's riding its pitch; no other weapon spins");

        // Drawn apart and aimed by the shader: a turret's head and barrels are drawn as an instance of their own, by the block's aim.
        var rig = new Structure(_cat);
        BlockType minigun = _cat.Type("turret-minigun");
        Int3 at = new(1, 1, 1);
        for (int x = 0; x <= 4; x++)
            for (int z = 0; z <= 4; z++) rig.Set(new Int3(x, 0, z), Building.Make(rig, _cat.Type("iron-plated")));
        rig.Set(at, Building.Make(rig, minigun));
        ChunkMeshData drawn = ChunkMesher.Build(rig, Int3.Zero);
        bool apart = drawn.Own.TryGetValue(at, out MeshBuffers head) && head.Aim is var (_, up, across) && up.IsEqualApprox(Godot.Vector3.Up) && MathF.Abs(across.Y) < 1e-4f
            && Enumerable.Range(0, head.Move1.Count / 4).All(i => head.Move1[i * 4 + 3] >= BlockMaterials.AimMark);
        Check(apart, "a turret's head and barrels are drawn apart, turned by its aim about its block's up");
        bool level = rig.AimOf(at) == (0f, 0f), aimed = rig.Aim(at, 1f, 0.5f) && rig.AimOf(at) is var (yw, pi) && MathF.Abs(yw - 1f) < 1e-5f && MathF.Abs(pi - 0.5f) < 1e-5f;
        Block on = rig.Get(at);
        on.Flags |= BlockFlags.Off;
        rig.Set(at, on);
        Check(level && aimed && rig.AimOf(at) is (1f, var parked) && parked == Aiming.Of(minigun).Value.Least,
            "it starts level on its zero bearing, takes an aim, and parks its barrels low while switched off, keeping its bearing");

        // Its clear arc: never into its own structure. A wall beside it blocks the low bearings that way, not the sky.
        for (int y = 1; y <= 2; y++) rig.Set(new Int3(4, y, 2), Building.Make(rig, _cat.Type("iron-plated")));
        on.Flags &= ~BlockFlags.Off;
        rig.Set(at, on);
        var arc = Arcs.Arc(rig, at, rig.Get(at));
        bool towardWall(float yaw) => Arcs.Line(rig, at, on, Aiming.Of(minigun).Value, yaw, 0f).Dir.X > 0.9f;
        int blocked = arc.Count(a => !a.Clear), wallLow = arc.Count(a => !a.Clear && towardWall(a.Yaw) && a.Pitch < 0.7f);
        Check(blocked > 0 && blocked == wallLow && arc.Where(a => a.Pitch > 1.2f).All(a => a.Clear) && !rig.Aim(at, arc.First(a => !a.Clear).Yaw, arc.First(a => !a.Clear).Pitch),
            $"its clear arc keeps out of its own structure: {blocked} of {arc.Count} directions blocked, all low toward the wall beside it; it refuses an aim into it");

        // A fixed gun's line of fire runs clear of its structure, or it is blocked.
        var line = new Structure(_cat);
        for (int z = -4; z <= 4; z++) line.Set(new Int3(0, -1, z), Building.Make(line, _cat.Type("iron-plated")));
        line.Set(new Int3(0, 0, 0), Building.Make(line, gatling));
        bool clear = Arcs.LineOfFire(line, Int3.Zero, line.Get(Int3.Zero));
        line.Set(new Int3(0, 0, -2), Building.Make(line, _cat.Type("iron-plated")));
        Check(clear && !Arcs.LineOfFire(line, Int3.Zero, line.Get(Int3.Zero)), "a fixed gun's line of fire is clear ahead of it, and blocked by a block of its own in front of its muzzle");
    }

    /// <summary>A look's name in a report: its id, and its style past A.</summary>
    static string Named(BlockType t) => t.Styles == null || t.Styles[0] == t ? t.Id : $"{t.Id}/{t.StyleId}";

    /// <summary>
    /// The owner's rules (12 Dec: "why would any of these seal it's mount face? It looks like the base doesn't cover the whole face";
    /// "Yes, dead-ends seal"): every component, in every style, states what it seals, and a face it says seals is solid across the
    /// whole of it (over each of its cells that seals it, its solid parts as it stands closed cover every point, seen along the
    /// face's normal) with no open path from it through the block to another face. A recess closed at its back is a dead end and
    /// seals; a channel, an open frame, a notch across an edge or the gap round a post doesn't. The data can't claim a seal its
    /// shape doesn't make.
    /// </summary>
    void TestDeviceSeals()
    {
        var looks = Looks(AllDevices).ToList();
        var unstated = looks.Where(t => !t.SealStated).Select(Named).ToList();
        Check(unstated.Count == 0, $"every component, in every style, states what it seals ({string.Join(", ", unstated)})");
        int faces = looks.Sum(t => Dirs.All.Count(d => t.SealOn(d) != Coverage.None));
        var faults = looks.SelectMany(t => SealFaults(t).Select(f => $"{Named(t)} {f}")).ToList();
        Check(faces > 0 && faults.Count == 0, $"every one of {faces} sealing faces is solid across the whole face with no open path to another ({string.Join("; ", faults.Take(12))})");
    }

    /// <summary>
    /// Each cell face a look says seals that its shape doesn't (<see cref="SealGeometry"/>): bare somewhere, seen along its normal
    /// ("(0, 0, 1) +x: 12 cm2 bare, first at u, v"), or joined by empty space to another face ("(0, 0, 1) -z to +y").
    /// </summary>
    static IEnumerable<string> SealFaults(BlockType t)
    {
        var v = new SealGeometry.Voxels(t);
        foreach (Dir d in Dirs.All)
        {
            if (t.SealOn(d) == Coverage.None) continue;
            var bare = SealGeometry.Uncovered(t, d);
            foreach (Int3 c in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
            {
                if (Footprint.Contains(t, c + d.Vec()) || !BlockType.Has(t.AirtightCells?[Footprint.CellIndex(t, c)] ?? t.AirtightFaces, d)) continue;
                if (bare.TryGetValue(c, out var b)) yield return $"{c} {Dirs.Names[(int)d]}: {b.Bare * 4} cm2 bare, first at {b.First.X:F3}, {b.First.Y:F3}";
                else if (v.Leak(c, d) is Dir to) yield return $"{c} {Dirs.Names[(int)d]} to {Dirs.Names[(int)to]}";
            }
        }
    }

    /// <summary>A thruster's body and nozzle layers along its exhaust axis (z), by tier from its length: 1 of 2, 1 of 3, 2 of 5, 2 of 7, 3 of 9.</summary>
    static (int Body, int Nozzle) Thruster(BlockType t)
    {
        int nozzle = t.Size.Z switch { 2 or 3 => 1, 5 or 7 => 2, _ => 3 };
        return (t.Size.Z - nozzle, nozzle);
    }

    /// <summary>
    /// Corners of a part's drawn pieces that lie partway along another piece's edge in the same flat face, which has no corner
    /// there: the two edges are rounded apart as they are drawn, and what is behind shows through in specks.
    /// </summary>
    static (int Count, string First) Unshared(BlockType t, Polygon[][] drawn, Part[] parts)
    {
        const float Off = 2e-5f, Near = 1e-4f, Same = 1e-5f; // m: how far off the edge counts as on it, how far from its ends as partway along, how near two corners are one
        int count = 0;
        string first = "";
        for (int k = 0; k < drawn.Length; k++)
        {
            if (!parts[k].Shows(default) || parts[k].Style == PartStyle.Glass) continue;
            // Two solids merged into one part and set side by side are no one face: each is taken alone (a piece is the smallest face's it lies in).
            var solids = (parts[k].Pieces ?? new List<Part> { parts[k] }).SelectMany((p, i) => (p.Shown ?? p.Polygons).Select(q => (Of: i, Face: q, Area: Enumerable.Range(1, q.Points.Length - 2).Sum(c =>
                N.Vector3.Cross(q.Points[c] - q.Points[0], q.Points[c + 1] - q.Points[0]).Length())))).OrderBy(q => q.Area).ToList();
            int Solid(Polygon poly) => solids.FirstOrDefault(s => N.Vector3.Dot(s.Face.Normal, poly.Normal) > 0.999f && poly.Points.All(v => Enumerable.Range(0, s.Face.Points.Length).All(i =>
            {
                N.Vector3 a = s.Face.Points[i], e = s.Face.Points[(i + 1) % s.Face.Points.Length] - a;
                return MathF.Abs(N.Vector3.Dot(s.Face.Normal, v - a)) < 1e-4f && (e.Length() < 1e-6f || N.Vector3.Dot(N.Vector3.Cross(s.Face.Normal, N.Vector3.Normalize(e)), v - a) > -1e-4f);
            })), (-1, null, 0f)).Of;
            var faces = drawn[k].Select(poly => (Of: Solid(poly), N: poly.Normal, P: poly.Points.Select(v => t.Multi ? Footprint.PartPoint(t, v) : v).ToArray())).ToList();
            foreach (var flat in faces.GroupBy(f => (f.Of, (int)MathF.Round(f.N.X * 500f), (int)MathF.Round(f.N.Y * 500f), (int)MathF.Round(f.N.Z * 500f), (int)MathF.Round(N.Vector3.Dot(f.N, f.P[0]) * 2000f))))
            {
                if (flat.Count() == 1) continue;
                var corners = flat.SelectMany(f => f.P).Distinct().ToList();
                foreach (var f in flat)
                    for (int i = 0; i < f.P.Length; i++)
                    {
                        N.Vector3 a = f.P[i], d = f.P[(i + 1) % f.P.Length] - a;
                        float len = d.Length();
                        if (len < 2f * Near) continue;
                        N.Vector3 b = a + d;
                        if (faces.Any(g => g.Of == f.Of && N.Vector3.Dot(g.N, f.N) > 0.999f && Enumerable.Range(0, g.P.Length).Any(j => N.Vector3.Distance(g.P[j], b) < Same && N.Vector3.Distance(g.P[(j + 1) % g.P.Length], a) < Same))) continue; // (one edge, shared whole: asked of all of them, as two pieces of one plane can round to either side of a step)
                        d /= len;
                        foreach (N.Vector3 c in corners)
                        {
                            float along = N.Vector3.Dot(c - a, d);
                            if (along < Near || along > len - Near || f.P.Contains(c) || (c - a - d * along).Length() > Off) continue;
    if (count++ == 0) first = $"{Name(t, k)} at {c.X:F3}, {c.Y:F3}, {c.Z:F3}";
                        }
                    }
            }
        }
        return (count, first);
    }

    /// <summary>What a device draws standing closed and switched on: its parts, then its detail, each cut where another lies on it.</summary>
    static (Polygon[][] Drawn, Part[] Parts) AsDrawn(BlockType t)
    {
        Part[] parts = t.Parts.Concat(t.Detail).Take(64).ToArray();
        ulong shown = 0;
        for (int k = 0; k < parts.Length; k++)
            if (parts[k].Shows(default)) shown |= 1UL << k;
        return (ChunkMesher.Drawn(t, shown), parts);
    }

    void TestDeviceForms(IEnumerable<BlockType> types)
    {
        var past = new List<string>();
        var laid = new List<string>();
        var slits = new List<(float Area, string Text)>();
        var cracks = new List<(int Count, string Text)>();
        const float Box = 0.5f + 1e-4f;
        foreach (BlockType t in types)
        {
            var (drawn, parts) = AsDrawn(t);
            // Nothing outside the box: data parts and detail pieces alike.
            var outside = Enumerable.Range(0, parts.Length).Where(k => parts[k].Polygons.Any(poly => poly.Points.Any(v => Math.Abs(v.X) > Box || Math.Abs(v.Y) > Box || Math.Abs(v.Z) > Box))).ToList();
            if (outside.Count > 0)
                past.Add($"{Named(t)}: {outside.Count(k => k < t.Parts.Count)} parts, {outside.Count(k => k >= t.Parts.Count)} of {t.Detail.Count} detail pieces");

            // Nothing laid on anything: no two drawn surfaces in one plane facing one way, in metres as built.
            var faces = new List<GalHack.Geometry.Coplanar.Face>();
            var group = new List<int>();
            for (int k = 0; k < drawn.Length; k++)
                if (parts[k].Shows(default) && parts[k].Style != PartStyle.Glass)
                    foreach (Polygon poly in drawn[k])
                        for (int i = 1; i + 1 < poly.Points.Length; i++)
                        {
                            N.Vector3 At(int j) => t.Multi ? Footprint.PartPoint(t, poly.Points[j]) : poly.Points[j];
                            faces.Add(new GalHack.Geometry.Coplanar.Face(At(0), At(i), At(i + 1), poly.Normal, k, k));
                            group.Add(k);
                        }
            var pairs = GalHack.Geometry.Coplanar.Find(faces, group: group);
            foreach (var p in pairs.Take(6)) Godot.GD.Print($"    (one plane, {Named(t)}: {Name(t, faces[p.P].Source)} #{parts[faces[p.P].Source].Finish?.Color:x} and {Name(t, faces[p.Q].Source)} #{parts[faces[p.Q].Source].Finish?.Color:x} by {(faces[p.P].A + faces[p.P].B + faces[p.P].C) / 3f:F2})");
            if (pairs.Count > 0)
                laid.Add($"{Named(t)}: {string.Join(" ", pairs.Select(p => (faces[p.P].Source, faces[p.Q].Source)).Distinct().Take(6).Select(p => $"{Name(t, p.Item1)}/{Name(t, p.Item2)}"))}");

            var (open, first) = Unshared(t, drawn, parts);
            if (open > 0) cracks.Add((open, $"{Named(t)} {open}, first {first}"));

            if (Slit(t, parts) is { } slit) slits.Add((slit.Area, $"{Named(t)}: {slit.Text}"));
        }
        Check(past.Count == 0, $"nothing a device draws stands outside its box ({string.Join("; ", past)})");
        Check(laid.Count == 0, $"no two surfaces of a device lie in one plane facing one way ({string.Join("; ", laid)})");
        Check(cracks.Count == 0, $"the pieces of a device's cut faces share every corner along their edges, no hairline for light to come through ({cracks.Sum(c => c.Count)} unshared on {cracks.Count} looks{(cracks.Count == 0 ? "" : ", worst first: ")}{string.Join("; ", cracks.OrderByDescending(c => c.Count).Take(12).Select(c => c.Text))})");
        Check(slits.Count == 0, $"no two parts of a device face each other within 2 cm without touching, a slit to see through ({slits.Count} looks, worst first: {string.Join("; ", slits.OrderByDescending(s => s.Area).Select(s => s.Text))})");
    }

    /// <summary>
    /// The owner's rule (15 Dec: "I see gapes in the polygons here"): walls that meet, meet. Two parts whose faces lie parallel,
    /// facing each other, within 2 cm but not touching, over a shared span, read as a slit; in any state the device is drawn in
    /// (shut or open, on or off, either mode). Its worst: the two parts sharing the most such span, their gap and span.
    /// </summary>
    static (float Area, string Text)? Slit(BlockType t, Part[] parts)
    {
        const float Near = 0.02f, Touching = 1e-3f;
        (float Area, string Text)? worst = null;
        var states = Enumerable.Range(0, 8).Select(f => new Block { Flags = (BlockFlags)f })
            .Select(b => (b, shown: Enumerable.Range(0, parts.Length).Where(k => parts[k].Shows(b)).ToArray()))
            .DistinctBy(s => string.Join(",", s.shown));
        foreach (var (b, shown) in states)
        {
            // Each face as drawn (look 0) and turned to face back (look 1): a drawn face and a turned one facing one way are
            // faces of two parts facing each other.
            var faces = new List<GalHack.Geometry.Coplanar.Face>();
            var group = new List<int>();
            foreach (int k in shown)
                foreach (Polygon poly in parts[k].Polygons)
                    for (int i = 1; i + 1 < poly.Points.Length; i++)
                        for (int look = 0; look < 2; look++)
                        {
                            N.Vector3 At(int j) => t.Multi ? Footprint.PartPoint(t, poly.Points[j]) : poly.Points[j];
                            faces.Add(new GalHack.Geometry.Coplanar.Face(At(0), At(i), At(i + 1), look == 0 ? poly.Normal : -poly.Normal, look, k));
                            group.Add(k);
                        }
            var span = new Dictionary<(int, int), List<(float Area, float Gap, N.Vector3 At)>>();
            foreach (var p in GalHack.Geometry.Coplanar.Find(faces, Near, group: group))
            {
                bool drawnFirst = faces[p.P].Look == 0;
                int drawn = drawnFirst ? p.P : p.Q, turned = drawnFirst ? p.Q : p.P;
                // The turned face in front of the drawn one with a gap between (behind it, the parts overlap); each pair once.
                if (p.Above != drawnFirst || p.Gap <= Touching || faces[drawn].Source > faces[turned].Source) continue;
                var key = (faces[drawn].Source, faces[turned].Source);
                if (!span.TryGetValue(key, out var found)) span[key] = found = new();
                found.Add((p.Area, p.Gap, (faces[drawn].A + faces[drawn].B + faces[drawn].C) / 3f));
            }
            foreach (var ((a, c), found) in span)
            {
                float area = found.Sum(f => f.Area), gap = found.Min(f => f.Gap);
                Godot.GD.Print($"    (slit, {Named(t)}: {Name(t, a)}/{Name(t, c)} {gap * 1000f:F0} mm over {area * 1e4f:F0} cm2, most {string.Join(" ", found.OrderByDescending(f => f.Area).DistinctBy(f => f.At).Take(4).Select(f => $"{f.Gap * 1000f:F0} mm by {f.At:F2}"))}, {string.Join(" and ", new[] { a, c }.Select(k => $"{parts[k].Mount} #{parts[k].Finish?.Color:x}"))})");
                if (worst == null || area > worst.Value.Area)
                    worst = (area, $"{Name(t, a)}/{Name(t, c)} {gap * 1000f:F0} mm apart over {area * 1e4f:F0} cm2{(b.Flags != 0 ? $" ({b.Flags})" : "")}");
            }
        }
        return worst;
    }

    static string Name(BlockType t, int k) => k < t.Parts.Count ? $"part{k}" : $"detail{k - t.Parts.Count}";

    static int Get(Int3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    /// <summary>
    /// A hull round a T3 thruster: its three body blocks stand in the room and its back wall, its two nozzle blocks outside; the room
    /// is sealed. Moved two blocks in, so a nozzle block stands in the room and one makes the wall, the room leaks through them. Its
    /// nozzle (bell, ribs, lip) is drawn within its nozzle blocks.
    /// </summary>
    void TestThrusterSeal()
    {
        BlockType t3 = _cat.Type("thruster-t3");
        var (body, nozzle) = Thruster(t3);
        float split = 0.5f - (float)nozzle / t3.Size.Z;
        Check(Math.Abs(t3.Parts[0].Max.Z - split) < 1e-4f, $"T3's body ends at its block boundary (z {t3.Parts[0].Max.Z:F3} of the box, {split:F3})");
        // The nozzle's own detail is hidden with its face; the warning signs are the body's, and stay off the nozzle.
        static (List<Part> Bell, List<Part> Signs) Split(BlockType t) => (t.Detail.Where(p => p.Mount == Dir.PosZ).SelectMany(p => p.Pieces ?? new List<Part> { p }).ToList(), t.Detail.Where(p => p.Finish?.Sign != null).ToList());
        var (bell, signs) = Split(t3);
        float low = bell.Min(p => p.Min.Z), high = bell.Max(p => p.Max.Z), signed = signs.Count == 0 ? 1f : signs.Max(p => p.Max.Z);
        Check(low >= split - 1e-4f && high <= 0.5f + 1e-4f, $"its nozzle's detail lies within the nozzle blocks (z {low:F3}..{high:F3}, blocks from {split:F3})");
        Check(signed <= split + 1e-4f, $"its {signs.Count} warning signs lie on its body (to z {signed:F3}, the nozzle from {split:F3})");
        int ribs = bell.Count, narrow = Split(_cat.Type("thruster-t1")).Bell.Count;
        Check(t3.Size.X >= 3 && ribs > narrow, $"a wider bell carries more ribs ({ribs} parts to {narrow})");

        foreach (int z0 in new[] { 1, -1 })
        {
            // A steel hull x 0..6, y 0..4, z -3..3, core in the floor; the thruster's cells x 2..4, y 1..3 from z0 along z, its exhaust out of the z = 3 wall.
            var s = new Structure(_cat);
            var anchor = new Int3(2, 1, z0);
            var cells = Footprint.Cells(anchor, t3, Orientations.Identity).ToHashSet();
            for (int x = 0; x <= 6; x++)
                for (int y = 0; y <= 4; y++)
                    for (int z = -3; z <= 3; z++)
                        if ((x == 0 || y == 0 || z == -3 || x == 6 || y == 4 || z == 3) && !cells.Contains(new Int3(x, y, z)))
                            s.Set(new Int3(x, y, z), Building.Make(s, x == 3 && y == 0 && z == -1 ? _cat.CoreType : _steel));
            PlaceError placed = Building.Place(s, anchor, Building.Make(s, t3), Claim.None);
            RoomReport r = Rooms.Detect(s);
            if (z0 == 1)
            {
                int sealing = cells.Count(c => _cat.SealMask(s.Get(c)) == 0x3f), open = cells.Count(c => _cat.SealMask(s.Get(c)) == 0);
                Check(placed == PlaceError.None && sealing == 3 * 3 * body && open == 3 * 3 * nozzle,
                    $"T3 placed ({placed}): {sealing} cells seal all round (its {body} body blocks), {open} seal nothing (its {nozzle} nozzle blocks)");
                Check(cells.Count(c => c.Z > 3) == 3 * 3 * nozzle, "its nozzle blocks stand outside the hull");
                Check(r.Sealed.Count() == 1 && !r.Sealed.First().Cells.Any(cells.Contains) && r.Leaking.All(l => l.Cells.All(cells.Contains)),
                    $"the hull round it is sealed against its body; only its nozzle's own space is open ({r.Sealed.Count()} sealed, {r.Leaking.Count()} open)");
            }
            else
                Check(placed == PlaceError.None && !r.Sealed.Any() && r.LeakFaces.Any(f => cells.Contains(f.Cell) || cells.Contains(f.Cell + f.Dir.Vec())),
                    $"two blocks further in, the room leaks through its nozzle blocks ({string.Join(", ", r.LeakFaces.Take(4).Select(f => $"{f.Cell} {f.Dir.Name()}"))})");
        }
    }
}
