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
        Run("Displays and bays on the front only", TestDisplayFaces);
        Run("Nothing floats: every detail piece touches its block", TestDetailTouches);
        Run("Blocks flush on every face of a core and a fabricator: no gap, nothing through", TestFlush);
        Run("Thruster: body blocks seal, nozzle blocks don't", TestThrusterSeal);
        Run("Styles: picked per placement, sealed by their own shape, saved in a blueprint, A when none is named", TestStyles);
    }

    IEnumerable<BlockType> Devices => _cat.Types.Skip(1).Where(t => !t.IsArmor);

    /// <summary>Each type in each of its styles (A, the type itself, first).</summary>
    static IEnumerable<BlockType> Looks(IEnumerable<BlockType> types) => types.SelectMany(t => t.Styles ?? new[] { t });

    static Catalogue _all;

    /// <summary>Every component the game builds: building's own and, as the slice loads them, the sandbox's vessel parts and the items' building parts.</summary>
    static Catalogue All => _all ??= Catalogue.Load(name => GameData.ReadText($"{GameData.DataDir}/{name}"),
        System.IO.File.ReadAllText(Godot.ProjectSettings.GlobalizePath("res://../physics-sandbox/data/vessel-parts.json")),
        System.IO.File.ReadAllText(Godot.ProjectSettings.GlobalizePath("res://../../shared/Items/data/building-parts.json")));

    static IEnumerable<BlockType> AllDevices => All.Types.Skip(1).Where(t => !t.IsArmor);

    /// <summary>A display: a window in a face, or a lit screen showing a symbol.</summary>
    static bool IsDisplay(Part p) => p.Window || p.Style == PartStyle.Glow && p.Finish is { Symbol: not DeviceSymbol.None };

    /// <summary>The box faces a part sits on: its mount, else every side its box reaches.</summary>
    static IEnumerable<Dir> FacesOf(Part p) => p.Mount is Dir m ? new[] { m } : Dirs.All.Where(d =>
    {
        float reach = d.Sign() > 0 ? Geometry.Get(p.Max, d.Axis()) : -Geometry.Get(p.Min, d.Axis());
        return reach >= 0.5f - 0.006f;
    });

    /// <summary>
    /// The owner's rule (12 Dec: "don't put displays on sides that are intended to be against a wall or on the outside"): a
    /// component with a display names its front, which is no mount or outside face; its displays and bays are on the front
    /// only, inside the box; and the display rule places one on every front.
    /// </summary>
    void TestDisplayFaces()
    {
        var noFront = new List<string>();
        var wrong = new List<string>();
        int shown = 0, bays = 0;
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
            if (t.Front != null && DeviceDetail.DisplayOn(t) == null) wrong.Add($"{t.Id}: no room for a display on its front");
        }
        Check(noFront.Count == 0, $"every component with a display names a front that is no mount or outside face ({string.Join(", ", noFront)})");
        Check(wrong.Count == 0 && shown > 0 && bays > 0, $"{shown} display pieces and {bays} bays all on their component's front, inside the box ({string.Join("; ", wrong.Distinct())})");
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
            var held = new bool[t.Detail.Count];
            for (bool more = true; more;)
            {
                more = false;
                for (int k = 0; k < t.Detail.Count; k++)
                    if (!held[k] && (t.Parts.Any(p => Touch(t.Detail[k], p)) || Enumerable.Range(0, t.Detail.Count).Any(j => held[j] && Touch(t.Detail[k], t.Detail[j]))))
                        held[k] = more = true;
            }
            pieces += t.Detail.Count;
            var loose = Enumerable.Range(0, t.Detail.Count).Where(k => !held[k]).ToList();
            if (loose.Count > 0) floating.Add($"{Named(t)}: {string.Join(" ", loose.Select(k => $"detail{k} {t.Detail[k].Min:F2}..{t.Detail[k].Max:F2}"))}");
        }
        Check(floating.Count == 0 && pieces > 0, $"every one of {pieces} detail pieces touches its block ({string.Join("; ", floating)})");
    }

    /// <summary>
    /// Steel built against every face of a core, and of each tier of fabricator (every cell of every side, in five turns): no
    /// face is drawn on the device's outside (each steel face against it is hidden, and so is each of its own: no gap), and
    /// nothing is drawn between its box and the steel's far faces (nothing of it stands through). What it draws inside its box,
    /// shut in, is never seen.
    /// </summary>
    void TestFlush()
    {
        Catalogue all = All;
        BlockType steel = all.Type("iron-plated");
        var wrong = new List<string>();
        int cases = 0;
        foreach (BlockType t in AllDevices.Where(t => t.IsCore || t.Function == "constructor"))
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
    /// Do two parts touch or overlap: no face of either has all of the other in front of it (a part is convex; one met only
    /// edge to edge counts as touching, a near miss the check lets by).
    /// </summary>
    static bool Touch(Part a, Part b) => !Apart(a, b) && !Apart(b, a);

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
        string row = "{\"schema\": \"galhack.styles\", \"version\": 1, \"styles\": {\"generator\": ["
            + Style("b", "\"none\"", "-0.5, -0.5, -0.5, -0.4, 0.5, 0.5", "0.4, -0.5, -0.5, 0.5, 0.5, 0.5") + ", "
            + Style("c", "\"all\"", "-0.5, -0.5, -0.2, 0.5, 0.5, 0.5", "-0.5, -0.5, -0.5, -0.3, 0.5, -0.2", "0.3, -0.5, -0.5, 0.5, 0.5, -0.2",
                "-0.3, -0.5, -0.5, 0.3, -0.3, -0.2", "-0.3, 0.3, -0.5, 0.3, 0.5, -0.2") + ", "
            + Style("d", "[\"-z\", \"+y\"]", "-0.5, -0.5, -0.5, -0.1, 0.5, 0.5", "0.1, -0.5, -0.5, 0.5, 0.5, 0.5", "-0.1, -0.5, -0.5, 0.1, -0.1, 0.5",
                "-0.1, -0.1, 0.1, 0.1, 0.1, 0.5", "-0.1, 0.1, -0.5, 0.1, 0.5, -0.1", "-0.1, 0.1, 0.1, 0.1, 0.5, 0.5") + "]}}";
        Catalogue cat = Catalogue.Load(name => name == Catalogue.StylesFile ? row : GameData.ReadText($"{GameData.DataDir}/{name}"));
        BlockType gen = cat.Type("generator-t1");
        Check(gen.StyleCount == 4 && gen.Styles[0] == gen && gen.StyleId == "a", $"{gen.Id} has A (itself), B, C and D ({gen.StyleCount} styles)");
        BlockType recess = gen.Styles[2], channel = gen.Styles[3];
        Check(!Uncovering(recess).Any() && !OpenPaths(recess).Any(), $"a recess closed at its back is a dead end: C seals all round ({string.Join("; ", Uncovering(recess).Concat(OpenPaths(recess)))})");
        var joins = OpenPaths(channel).ToList();
        Check(!Uncovering(channel).Any() && joins.Contains("-z to +y") && joins.Contains("+y to -z"),
            $"a channel covered seen straight on still breaks both faces it joins: D's front and top ({string.Join("; ", joins)})");
        BlockType b = gen.Styles[1];
        Check(b.Id == gen.Id && b.Index == gen.Index && b.Mass == gen.Mass && b.Size == gen.Size && b.Parts.Count == 2 && b.Detail.Count == 0,
            "B keeps the type's id, index, stats and size and takes its own parts, no detail rule");
        Check(Catalogue.TryGetStyle(gen, "b", out int one) && one == 1 && !Catalogue.TryGetStyle(gen, "z", out _), "a type knows its styles by id");

        var s = new Structure(cat);
        PlaceError[] placed = { Building.Place(s, new Int3(1, 0, 0), Building.Make(s, cat.CoreType), Claim.None),
            Building.Place(s, new Int3(0, 0, 0), Building.Make(s, gen), Claim.None), Building.Place(s, new Int3(2, 0, 0), Building.Make(s, gen, style: 1), Claim.None) };
        Block a = s.Get(new Int3(0, 0, 0)), made = s.Get(new Int3(2, 0, 0));
        Check(placed.All(e => e == PlaceError.None) && s.TypeOf(made) == gen && s.LookOf(made) == b && s.LookOf(a) == gen, $"a block in B is the type, drawn and sealed as B ({string.Join(", ", placed)})");
        Check(cat.SealMask(a) != 0 && cat.SealMask(made) == 0, $"the face tables seal by the style's shape (A {cat.SealMask(a):x}, B {cat.SealMask(made):x})");
        Check(Building.Make(s, gen, style: 9).Shape == 0, "a style the type hasn't makes A");

        string text = Blueprint.Save(s);
        Check(text.Contains($" {gen.Id} b") && !text.Contains($" {gen.Id} a"), "a blueprint names B after the id and nothing for A");
        Structure back = Blueprint.Load(text, cat, out List<string> errors);
        Check(errors.Count == 0 && back.LookOf(back.Get(new Int3(2, 0, 0))) == b && back.LookOf(back.Get(new Int3(0, 0, 0))) == gen,
            $"the blueprint loads B back and A where it names none ({string.Join("; ", errors)})");
        Blueprint.Load(text.Replace($" {gen.Id} b", $" {gen.Id} z"), cat, out List<string> wrong);
        Check(wrong.Count > 0, $"a style the type hasn't is refused ({string.Join("; ", wrong)})");
        Blueprint.Load(text, GameData.Catalogue, out List<string> plain);
        Check(plain.Count > 0, "a catalogue without the style refuses it rather than guessing");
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
        var open = looks.SelectMany(t => Uncovering(t).Select(f => $"{Named(t)} {f}")).ToList();
        var through = looks.SelectMany(t => OpenPaths(t).Select(f => $"{Named(t)} {f}")).ToList();
        Check(faces > 0 && open.Count == 0, $"every one of {faces} sealing faces is solid across the whole face ({string.Join("; ", open)})");
        Check(through.Count == 0, $"no sealing face has an open path through its block to another face ({string.Join("; ", through)})");
    }

    /// <summary>Each face a look says seals that its solid parts don't cover whole (as "+x (n cm2 open, first at u, v)").</summary>
    static IEnumerable<string> Uncovering(BlockType t) =>
        Dirs.All.Where(d => t.SealOn(d) != Coverage.None).Select(d => Uncovered(t, d, out string at) is int n && n > 0 ? $"{Dirs.Names[(int)d]} ({n} cm2 open, first at {at})" : null).Where(f => f != null);

    /// <summary>The voxels a block's box is cut into along each axis for <see cref="OpenPaths"/>: 5 cm a cell.</summary>
    const int VoxelsACell = 20;

    /// <summary>
    /// Each face a look says seals that empty space inside its box joins to another face (as "-z to +y"): its box cut into 5 cm
    /// voxels, a voxel solid where a solid part (standing closed) reaches into it; from the bare voxels on the face, over the cells
    /// that seal it, a flood through bare voxels that reaches a voxel on any other face of the box.
    /// </summary>
    static IEnumerable<string> OpenPaths(BlockType t)
    {
        int[] n = { t.Size.X * VoxelsACell, t.Size.Y * VoxelsACell, t.Size.Z * VoxelsACell };
        int Index(int x, int y, int z) => x + n[0] * (y + n[1] * z);
        var solid = new bool[n[0] * n[1] * n[2]];
        foreach (Part p in t.Parts.Where(p => p.Shows(default)))
        {
            // Its planes, each turned to face out from its middle.
            N.Vector3 middle = (p.Min + p.Max) * 0.5f;
            var planes = p.Polygons.Select(q => (Normal: q.Normal, D: N.Vector3.Dot(q.Normal, q.Points[0])))
                .Select(f => N.Vector3.Dot(f.Normal, middle) <= f.D ? f : (Normal: -f.Normal, D: -f.D)).ToArray();
            int Lo(int a) => Math.Max(0, (int)MathF.Floor((Geometry.Get(p.Min, a) + 0.5f) * n[a]));
            int Hi(int a) => Math.Min(n[a] - 1, (int)MathF.Ceiling((Geometry.Get(p.Max, a) + 0.5f) * n[a]) - 1);
            for (int z = Lo(2); z <= Hi(2); z++)
                for (int y = Lo(1); y <= Hi(1); y++)
                    for (int x = Lo(0); x <= Hi(0); x++)
                    {
                        N.Vector3 lo = new N.Vector3((float)x / n[0], (float)y / n[1], (float)z / n[2]) - new N.Vector3(0.5f),
                            hi = new N.Vector3((float)(x + 1) / n[0], (float)(y + 1) / n[1], (float)(z + 1) / n[2]) - new N.Vector3(0.5f);
                        // The part reaches into the voxel unless one of its planes has the whole voxel on or past it.
                        if (planes.All(f => N.Vector3.Dot(f.Normal, new N.Vector3(f.Normal.X < 0 ? hi.X : lo.X, f.Normal.Y < 0 ? hi.Y : lo.Y, f.Normal.Z < 0 ? hi.Z : lo.Z)) < f.D - 1e-5f))
                            solid[Index(x, y, z)] = true;
                    }
        }
        foreach (Dir d in Dirs.All)
        {
            if (t.SealOn(d) == Coverage.None) continue;
            int axis = (int)d / 2, layer = d.Sign() > 0 ? n[axis] - 1 : 0;
            var seen = new bool[solid.Length];
            var todo = new Stack<(int X, int Y, int Z)>();
            for (int z = 0; z < n[2]; z++)
                for (int y = 0; y < n[1]; y++)
                    for (int x = 0; x < n[0]; x++)
                    {
                        int[] at = { x, y, z };
                        if (at[axis] != layer || solid[Index(x, y, z)]) continue;
                        Int3 cell = new(x / VoxelsACell, y / VoxelsACell, z / VoxelsACell);
                        if (t.AirtightCells != null && !BlockType.Has(t.AirtightCells[Footprint.CellIndex(t, cell)], d)) continue;
                        seen[Index(x, y, z)] = true;
                        todo.Push((x, y, z));
                    }
            Dir? reached = null;
            while (todo.Count > 0 && reached == null)
            {
                var (x, y, z) = todo.Pop();
                int[] at = { x, y, z };
                foreach (Dir e in Dirs.All)
                    if (e != d && at[(int)e / 2] == (e.Sign() > 0 ? n[(int)e / 2] - 1 : 0)) reached = e;
                foreach (Dir e in Dirs.All)
                {
                    Int3 q = new Int3(x, y, z) + e.Vec();
                    if (q.X < 0 || q.Y < 0 || q.Z < 0 || q.X >= n[0] || q.Y >= n[1] || q.Z >= n[2]) continue;
                    int i = Index(q.X, q.Y, q.Z);
                    if (solid[i] || seen[i]) continue;
                    seen[i] = true;
                    todo.Push((q.X, q.Y, q.Z));
                }
            }
            if (reached is Dir to) yield return $"{Dirs.Names[(int)d]} to {Dirs.Names[(int)to]}";
        }
    }

    /// <summary>Does the cell of face <paramref name="d"/> under raster point (i, j) of R (its middle) seal it (each cell of a block sealed by layer its own)?</summary>
    static bool SealsAt(BlockType t, Dir d, int i, int j, int r)
    {
        if (t.AirtightCells == null) return BlockType.Has(t.AirtightFaces, d);
        int axis = (int)d / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
        var cell = new int[3];
        cell[axis] = d.Sign() > 0 ? Get(t.Size, axis) - 1 : 0;
        cell[u] = (2 * i + 1) * Get(t.Size, u) / (2 * r);
        cell[v] = (2 * j + 1) * Get(t.Size, v) / (2 * r);
        return (t.AirtightCells[Footprint.CellIndex(t, new Int3(cell[0], cell[1], cell[2]))] & (1 << (int)d)) != 0;
    }

    /// <summary>
    /// How much of face <paramref name="d"/>, over the cells that seal it, no solid part covers (cm² in box units, a 1 cm raster): a
    /// point is covered when a part that stands closed, seen along the face's normal, lies over it anywhere through the block.
    /// </summary>
    static int Uncovered(BlockType t, Dir d, out string first)
    {
        first = null;
        int axis = (int)d / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
        const int R = 100;
        // Each solid part seen along the normal: a convex part's outline is the hull of its corners.
        var outlines = t.Parts.Where(p => p.Shows(default)).Select(p => Hull2(p.Polygons.SelectMany(q => q.Points).Select(x => new N.Vector2(Geometry.Get(x, u), Geometry.Get(x, v))))).ToList();
        int open = 0;
        for (int i = 0; i < R; i++)
            for (int j = 0; j < R; j++)
            {
                if (!SealsAt(t, d, i, j, R)) continue;
                var at = new N.Vector2((i + 0.5f) / R - 0.5f, (j + 0.5f) / R - 0.5f);
                if (outlines.Any(o => InHull(o, at))) continue;
                first ??= $"{at.X:F3}, {at.Y:F3}";
                open++;
            }
        return open;
    }

    /// <summary>A 2D convex hull, counter-clockwise (monotone chain).</summary>
    static N.Vector2[] Hull2(IEnumerable<N.Vector2> points)
    {
        var p = points.Distinct().OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        if (p.Count < 3) return p.ToArray();
        static float Cross(N.Vector2 o, N.Vector2 a, N.Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<N.Vector2>();
        foreach (var pass in new[] { p, Enumerable.Reverse(p).ToList() })
        {
            int start = hull.Count;
            foreach (N.Vector2 q in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], q) <= 1e-7f) hull.RemoveAt(hull.Count - 1);
                hull.Add(q);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull.ToArray();
    }

    /// <summary>Is a point inside (or on) a counter-clockwise convex outline, to a hair?</summary>
    static bool InHull(N.Vector2[] hull, N.Vector2 at)
    {
        if (hull.Length < 3) return false;
        for (int k = 0; k < hull.Length; k++)
        {
            N.Vector2 a = hull[k], b = hull[(k + 1) % hull.Length];
            if ((b.X - a.X) * (at.Y - a.Y) - (b.Y - a.Y) * (at.X - a.X) < -1e-6f) return false;
        }
        return true;
    }

    /// <summary>A thruster's body and nozzle layers along its exhaust axis (z), by tier from its length: 1 of 2, 1 of 3, 2 of 5, 2 of 7, 3 of 9.</summary>
    static (int Body, int Nozzle) Thruster(BlockType t)
    {
        int nozzle = t.Size.Z switch { 2 or 3 => 1, 5 or 7 => 2, _ => 3 };
        return (t.Size.Z - nozzle, nozzle);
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
            if (pairs.Count > 0)
                laid.Add($"{Named(t)}: {string.Join(" ", pairs.Select(p => (faces[p.P].Source, faces[p.Q].Source)).Distinct().Take(6).Select(p => $"{Name(t, p.Item1)}/{Name(t, p.Item2)}"))}");
        }
        Check(past.Count == 0, $"nothing a device draws stands outside its box ({string.Join("; ", past)})");
        Check(laid.Count == 0, $"no two surfaces of a device lie in one plane facing one way ({string.Join("; ", laid)})");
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
        float low = t3.Detail.Min(p => p.Min.Z);
        Check(low >= split - 1e-4f && t3.Detail.Max(p => p.Max.Z) <= 0.5f + 1e-4f,
            $"its nozzle's detail lies within the nozzle blocks (z {low:F3}..{t3.Detail.Max(p => p.Max.Z):F3}, blocks from {split:F3})");
        Check(t3.Size.X >= 3 && t3.Detail.Count > _cat.Type("thruster-t1").Detail.Count, "a wider bell carries more ribs");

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
