using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>A fixed gun on feet and sealed (owner, 29 Dec): where its feet stand, what holds it, what it seals, what a new one and an old file's one are.</summary>
public partial class BuildTest
{
    /// <summary>The feet the mesher draws for the gun at this anchor, and the look it draws (one with trimmed feet, beside an edge).</summary>
    static (HashSet<Foot> Feet, BlockType Look) Stands(Structure s, Int3 at)
    {
        DeviceLook d = ChunkMesher.Build(s, Structure.ChunkOf(at)).Devices.Single(x => x.Item2 == at).Item1;
        BlockType t = d.Type;
        return (t.Detail.Where((p, k) => p.Foot != null && p.Polygons.Count > 0 && (d.Shown & 1UL << (t.Parts.Count + k)) != 0).Select(p => p.Foot.Value).ToHashSet(), t);
    }

    /// <summary>How much of a foot's pad a shape's own face bears, by points a centimetre or so apart (the rule's own figure is cut from its outline).</summary>
    static float Bears(ShapeDef shape, Dir d)
    {
        int on = 0;
        const int n = 30;
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (OnFace(shape, d, 0.34f * ((i + 0.5f) / n - 0.5f), 0.34f * ((j + 0.5f) / n - 0.5f), 0f)) on++;
        return on / (float)(n * n);
    }

    /// <summary>Is the point, off the middle of the cell's face that way (along the next two axes in turn), on the shape's own face there, or this near it?</summary>
    static bool OnFace(ShapeDef shape, Dir d, float u, float v, float near)
    {
        int a = d.Axis();
        foreach (Polygon p in shape.Polygons.Where(p => p.Boundary == d))
        {
            var q = p.Points.Select(x => new N.Vector2(Geometry.Get(x, (a + 1) % 3), Geometry.Get(x, (a + 2) % 3))).ToArray();
            float least = float.MaxValue, most = float.MinValue;
            for (int i = 0; i < q.Length; i++)
            {
                N.Vector2 e = q[(i + 1) % q.Length] - q[i], w = new N.Vector2(u, v) - q[i];
                if (e.LengthSquared() < 1e-10f) continue;
                float off = (e.X * w.Y - e.Y * w.X) / e.Length();
                least = MathF.Min(least, off); most = MathF.Max(most, off);
            }
            if (least >= -near || most <= near) return true;
        }
        return false;
    }

    /// <summary>Pairs of drawn faces in one plane that face one way, over a structure's hull and its devices as they stand: any two of different colours or different blocks.</summary>
    static int InOnePlane(Structure s)
    {
        var faces = new List<GalHack.Geometry.Coplanar.Face>();
        int block = 0;
        void Add(MeshBuffers m, Int3 at)
        {
            if (m == null) return;
            N.Vector3 V(int i) { Godot.Vector3 v = m.Vertices[i]; return new N.Vector3(v.X, v.Y, v.Z) + at.ToVector3(); }
            for (int i = 0; i + 2 < m.Indices.Count; i += 3)
            {
                Godot.Vector3 n = m.Normals[m.Indices[i]];
                Godot.Color c = m.Colors[m.Indices[i]];
                faces.Add(new(V(m.Indices[i]), V(m.Indices[i + 1]), V(m.Indices[i + 2]), new N.Vector3(n.X, n.Y, n.Z), HashCode.Combine(block, c.R8, c.G8, c.B8), block));
            }
        }
        foreach (Int3 chunk in s.Chunks.Keys.ToList())
        {
            ChunkMeshData d = ChunkMesher.Blocks(s, chunk, colliders: false);
            Add(d.Opaque, Int3.Zero);
            foreach (var (look, at) in d.Devices) { block++; DeviceMesh.Faces f = ChunkMesher.Draw(look); Add(f.Still, at); Add(f.Own, at); }
            block = 0;
        }
        return GalHack.Geometry.Coplanar.Find(faces).Count;
    }

    void TestGunFeet()
    {
        var guns = _cat.Types.Where(t => t?.Page == "FIXED GUNS").ToList();
        var wrong = new List<string>();

        // Names: what a new one is, what the tile table shows first, what a file writes and what one that names nothing gets.
        foreach (BlockType t in guns)
        {
            string[] ids = t.StyleOrder.Select(k => t.Styles[k].StyleId).ToArray();
            string[] want = t.Id == "gun-salvage" ? new[] { "blades", "rails", "jaws", "a", "blades-sealed-back" } : new[] { "bare", "a", "bare-sealed-back" };
            var s = new Structure(_cat);
            for (int x = 0; x <= 3; x++) s.Set(new Int3(x, -1, 0), Building.Make(s, _steel));
            s.SetCore(new Int3(1, 0, 0), Building.Make(s, _core), Claim.None);
            s.Set(Int3.Zero, Building.Make(s, t));
            s.Set(new Int3(3, 0, 0), Building.Make(s, t, style: 0));
            string[] lines = Blueprint.Save(s).Split('\n').Select(l => l.Trim()).Where(l => l.Contains(t.Id)).ToArray();
            if (!ids.SequenceEqual(want) || s.LookOf(s.Get(Int3.Zero)).StyleId != want[0] || !lines.Any(l => l.EndsWith($"{t.Id} {want[0]}")) || !lines.Any(l => l.EndsWith(t.Id)))
                wrong.Add($"{t.Id}: shows {string.Join(" ", ids)}, a new one is {s.LookOf(s.Get(Int3.Zero)).StyleId}, written {string.Join(" / ", lines)}");
            Structure back = Blueprint.Load(Blueprint.Save(s), _cat, out List<string> refused);
            if (back == null) wrong.Add($"{t.Id}: not read back ({string.Join(", ", refused)})");
            else if (back.LookOf(back.Get(Int3.Zero)).StyleId != want[0] || back.LookOf(back.Get(new Int3(3, 0, 0))).StyleId != "a") wrong.Add($"{t.Id}: read back as {back.LookOf(back.Get(Int3.Zero)).StyleId} and {back.LookOf(back.Get(new Int3(3, 0, 0))).StyleId}");
        }
        Check(guns.Count == 5 && wrong.Count == 0, $"a new fixed gun stands on feet and the tile table shows that one first; a file writes the name for feet, and one that names nothing is the sealed gun ({string.Join("; ", wrong)})");

        // Hull put beside each cell of each side, across chunks' borders and in four turns: the one foot there, on that edit's own redraw, and gone with it.
        wrong.Clear();
        int edits = 0, most = 0;
        foreach (BlockType t in guns)
            for (int style = 0; style < t.StyleCount; style++)
            {
                BlockType look = t.Styles[style];
                if (look.Feet.Length == 0) continue;
                foreach (int rot in new[] { 0, 5, 10, 19 })
                {
                    var s = new Structure(_cat);
                    Int3 at = new(-1, 15, -2);
                    s.Set(at, Building.Make(s, t, rot: rot, style: style));
                    Mat3 turn = Orientations.Matrix(rot);
                    Int3 Beside(Foot f) => at + turn.Apply(f.Cell) + Orientations.ToWorld(rot, f.Side).Vec();
                    if (Stands(s, at).Feet.Count != 0) wrong.Add($"{Named(look)} turned {rot}: feet with no hull");
                    foreach (Foot f in look.Feet)
                    {
                        foreach (bool put in new[] { true, false })
                        {
                            s.DirtyChunks.Clear();
                            s.Set(Beside(f), put ? Building.Make(s, _steel) : default);
                            edits++; most = Math.Max(most, s.DirtyChunks.Count);
                            var now = Stands(s, at).Feet;
                            if (!s.DirtyChunks.Contains(Structure.ChunkOf(at))) wrong.Add($"{Named(look)} turned {rot}: an edit beside its cell {f.Cell} doesn't redraw it");
                            if (!now.SetEquals(put ? new[] { f } : Array.Empty<Foot>())) wrong.Add($"{Named(look)} turned {rot}, hull {(put ? "at" : "gone from")} {f.Side.Name()} of {f.Cell}: {now.Count} feet");
                        }
                    }
                    foreach (Foot f in look.Feet) s.Set(Beside(f), Building.Make(s, _steel));
                    var (all, stood) = Stands(s, at);
                    if (!all.SetEquals(look.Feet.Where(f => !f.Reach))) wrong.Add($"{Named(look)} turned {rot}, hull all round: {all.Count} feet, of {look.Feet.Count(f => !f.Reach)} nearest ones");
                    int corners = stood.Parts.Concat(stood.Detail.Where(p => p.Foot == null || all.Contains(p.Foot.Value))).Sum(p => DrawnAs(p).Sum(q => q.Points.Length));
                    if (corners > 5000 || look.Parts.Count + look.Detail.Count > 64) wrong.Add($"{Named(look)}: {corners} corners with every foot, {look.Parts.Count + look.Detail.Count} parts");
                }
            }
        Check(edits > 900 && wrong.Count == 0, $"a gun's foot stands wherever hull is beside it and only there, comes and goes on that edit's own redraw, a reaching one only where nothing nearer holds that side, 5,000 corners at most with every foot ({edits} edits, {most} chunks redrawn at most; {string.Join("; ", wrong.Take(6))})");

        // Every shape by every one of its faces, under a gun: it holds one on feet where it bears four tenths of a pad, placed and joined alike, and a sealed one wherever it touches. A foot over an edge keeps to what bears it.
        wrong.Clear();
        BlockType gatling = _cat.Type("gun-gatling");
        int faces = 0, held = 0, cut = 0, fights = 0;
        var fought = new List<string>();
        foreach (ShapeDef shape in _cat.Shapes)
            foreach (Dir face in Dirs.All)
            {
                int rot = Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, face) == Dir.PosY);
                float share = Bears(shape, face);
                if (MathF.Abs(share - 0.4f) < 0.02f) continue; // (too near the line for a count of points to say)
                faces++;
                foreach (int style in new[] { gatling.FirstStyle, 0 })
                {
                    var s = new Structure(_cat);
                    s.SetCore(new Int3(0, -2, 2), Building.Make(s, _core), Claim.None);
                    Int3 under = new(0, -1, 2); // (under its second cell from the back)
                    s.Set(under, Building.Make(s, _steel, shape, rot));
                    bool want = style == 0 ? shape.Face(face) != Coverage.None : share > 0.4f;
                    Block gun = Building.Make(s, gatling, style: style);
                    bool may = Building.Check(s, Int3.Zero, gun) == PlaceError.None;
                    s.Set(Int3.Zero, gun);
                    bool joined = s.Joined(under, Dir.PosY);
                    if (want && InOnePlane(s) is > 0 and var pairs) { fights += pairs; fought.Add($"{shape.Id} {face.Name()} {(style == 0 ? "sealed" : "on feet")} {pairs}"); }
                    if (may != want || joined != want) wrong.Add($"{shape.Id} {face.Name()} bears {share:P0}: {(style == 0 ? "sealed" : "on feet")} {(may ? "placed" : "refused")}, {(joined ? "joined" : "loose")}");
                    if (style == 0) continue;
                    var (feet, look) = Stands(s, Int3.Zero);
                    if (feet.Count != (want ? 1 : 0)) wrong.Add($"{shape.Id} {face.Name()} bears {share:P0}: {feet.Count} feet");
                    if (!want) continue;
                    held++;
                    if (!ReferenceEquals(look, gatling.Styles[style])) cut++;
                    // Its pad's points on the hull, in the shape's own frame.
                    Mat3 back = Orientations.Matrix(rot).Transposed();
                    foreach (N.Vector3 p in look.Detail.Where(p => p.Foot is Foot f && feet.Contains(f)).SelectMany(p => p.Polygons).SelectMany(p => p.Points).Select(p => Footprint.PartPoint(look, p)))
                    {
                        if (p.Y > -0.4995f) continue;
                        N.Vector3 q = back.Apply(p - under.ToVector3());
                        int a = face.Axis();
                        if (!OnFace(shape, face, Geometry.Get(q, (a + 1) % 3), Geometry.Get(q, (a + 2) % 3), 0.002f)) { wrong.Add($"{shape.Id} {face.Name()}: a foot past its edge at {q}"); break; }
                    }
                }
            }
        Check(faces > 200 && held > 50 && cut > 5 && wrong.Count == 0, $"by every face of every shape a gun on feet is held where the face bears four tenths of a foot, a sealed one where it touches, and no foot stands past what bears it ({faces} faces, {held} hold a foot, {cut} of them trimmed; {wrong.Count} wrong: {string.Join("; ", wrong.Take(8))})");

        // Every foot under and behind every gun on feet, beside every shape at every fourth turn: a foot that stands has a pad 10 cm wide or more, all of it on what bears it.
        wrong.Clear();
        int pads = 0;
        foreach (BlockType t in guns)
        {
            int style = t.FirstStyle, turned = 0;
            BlockType look = t.Styles[style];
            foreach (ShapeDef shape in _cat.Shapes)
                foreach (Foot f in look.Feet.Where(f => f.Side is Dir.NegY || f.Side.Axis() == 2))
                    for (int rot = turned++ % 4; rot < Orientations.Count; rot += 4)
                    {
                        var s = new Structure(_cat);
                        Block gun = Building.Make(s, t, style: style);
                        s.Set(Int3.Zero, gun);
                        Int3 at = f.Cell + f.Side.Vec();
                        s.Set(at, Building.Make(s, _steel, shape, rot));
                        var (stood, shown) = Feet.Stand(s, gun, Int3.Zero, look, ulong.MaxValue);
                        var foot = stood.Detail.Where((p, k) => p.Foot == f && (shown & 1UL << (stood.Parts.Count + k)) != 0).ToList();
                        if (foot.Count == 0) continue;
                        pads++;
                        Mat3 back = Orientations.Matrix(rot).Transposed();
                        Dir face = Dirs.All.First(d => Orientations.ToWorld(rot, d) == f.Side.Opposite());
                        var pad = foot.SelectMany(p => p.Polygons).SelectMany(p => p.Points).Select(p => Footprint.PartPoint(t, p) - at.ToVector3()).Where(p => N.Vector3.Dot(p, f.Side.Normal()) > -0.5005f).ToList();
                        int a = f.Side.Axis(), b = face.Axis();
                        float Wide(int axis) => pad.Max(p => Geometry.Get(p, axis)) - pad.Min(p => Geometry.Get(p, axis));
                        string what = $"{t.Id}'s foot {f.Side.Name()} of {f.Cell} by {shape.Id} turned {rot}";
                        if (pad.Count == 0) wrong.Add($"{what}: no pad");
                        else if (MathF.Min(Wide((a + 1) % 3), Wide((a + 2) % 3)) is < 0.1f and var wide) wrong.Add($"{what}: its pad {wide:F2} m wide");
                        else if (pad.Select(back.Apply).Any(q => !OnFace(shape, face, Geometry.Get(q, (b + 1) % 3), Geometry.Get(q, (b + 2) % 3), 0.002f))) wrong.Add($"{what}: past its edge");
                    }
        }
        Check(pads > 2000 && wrong.Count == 0, $"every foot under and behind every gun, beside every shape: its pad 10 cm wide or more and all on what bears it ({pads} feet; {wrong.Count} wrong: {string.Join("; ", wrong.Take(6))})");

        // Guns side by side and one over another in a bay of hull, on feet and sealed by turns: no foot, plate or hull lies in another's plane.
        for (int turn = 0; turn < 2; turn++)
        {
            var s = new Structure(_cat);
            for (int x = -1; x <= 4; x++) for (int y = -1; y <= 2; y++) for (int z = -7; z <= 1; z++) if (x is -1 or 4 || y is -1 or 2 || z == 1) s.Set(new Int3(x, y, z), Building.Make(s, _steel));
            for (int i = 0; i < 8; i++)
            {
                BlockType t = guns[i % guns.Count];
                var (_, hi) = Footprint.Box(t, Orientations.Identity);
                s.Set(new Int3(i % 4, i / 4, -hi.Z), Building.Make(s, t, style: (i + turn) % 2 == 0 ? t.FirstStyle : 0));
            }
            if (InOnePlane(s) is > 0 and var pairs) { fights += pairs; fought.Add($"a bay of eight, {pairs}"); }
        }
        Check(fights == 0, $"no foot, sealing plate or gun lies in one plane with the hull it stands on or a gun beside it, over every shape's face and in a bay of eight ({fights} pairs: {string.Join("; ", fought.Take(6))})");

        // Side by side: nothing stands on a bare gun, and a sealed gun's plate bears a foot.
        {
            bool Holds(int below, Int3 off) { var s = new Structure(_cat); s.Set(Int3.Zero, Building.Make(s, gatling, style: below)); s.Set(off, Building.Make(s, gatling, style: gatling.FirstStyle)); return s.Joined(Int3.Zero, off.Y != 0 ? Dir.NegY : Dir.PosX); }
            Check(!Holds(gatling.FirstStyle, Int3.UnitX) && !Holds(0, Int3.UnitX) && Holds(0, new Int3(0, -1, 0)), "two bare guns side by side don't hold each other; one hung under a sealed gun's plate is held by it");
        }

        // Over a hole in a room: on feet it lets the air out, sealed it keeps it in, by the side its plate is on.
        wrong.Clear();
        foreach (BlockType t in guns)
            for (int style = 0; style < t.StyleCount; style++)
                foreach (bool behind in new[] { false, true })
                {
                    var s = new Structure(_cat);
                    for (int x = -2; x <= 2; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 6; z++)
                        if (Math.Abs(x) == 2 || y is 0 or 4 || z is 0 or 6) s.Set(new Int3(x, y, z), Building.Make(s, _steel));
                    var (_, hi) = Footprint.Box(t, Orientations.Identity);
                    Int3 hole = behind ? new(0, 2, 0) : new(0, 4, 3), at = behind ? new(0, 2, -1 - hi.Z) : new(0, 5, 4 - hi.Z);
                    s.Clear(hole);
                    s.Set(at, Building.Make(s, t, style: style));
                    string id = t.Styles[style].StyleId;
                    bool sealedNow = Rooms.Detect(s).Sealed.Any(), want = behind ? id.EndsWith("sealed-back") : id == "a";
                    if (sealedNow != want) wrong.Add($"{Named(t.Styles[style])} {(behind ? "behind" : "under")}: {(sealedNow ? "sealed" : "leaks")}");
                }
        Check(wrong.Count == 0, $"over a hole in a room's roof a gun sealed below keeps its air in, over one in its wall a gun sealed behind does, and one on feet never does ({string.Join("; ", wrong)})");

        // What the preview frames as sealing: each gun in each style one after another in one place, at every turn.
        wrong.Clear();
        var ghosts = new GhostPreview();
        AddChild(ghosts);
        var deck = new Structure(_cat);
        for (int x = -2; x <= 2; x++) for (int z = -6; z <= 6; z++) deck.Set(new Int3(x, -1, z), Building.Make(deck, _steel));
        foreach (BlockType t in guns)
            for (int rot = 0; rot < Orientations.Count; rot++)
                for (int style = 0; style < t.StyleCount; style++)
                {
                    string id = t.Styles[style].StyleId;
                    ghosts.ShowGhosts(Godot.Transform3D.Identity, deck, new[] { (Int3.Zero, Building.Make(deck, t, rot: rot, style: style), GhostPreview.Valid) });
                    Dir plate = Orientations.ToWorld(rot, id == "a" ? Dir.NegY : Dir.PosZ);
                    var cells = Footprint.Cells(Int3.Zero, t, rot).ToHashSet();
                    var want = id == "a" || id.EndsWith("sealed-back") ? cells.Where(c => !cells.Contains(c + plate.Vec())).Select(c => (c, plate)).ToHashSet() : new();
                    var framed = ghosts.Seals().SelectMany(g => Framed(g.Frames, deck.Grid.CellSize).Select(f => (g.Cell + f.Cell, f.Side))).ToHashSet();
                    if (!framed.SetEquals(want)) wrong.Add($"{Named(t.Styles[style])} turned {rot}: {framed.Count} faces framed ({string.Join(" ", framed.Select(f => f.Item2).Distinct())}), {want.Count} seal");
                }
        ghosts.Free();
        Check(wrong.Count == 0, $"the build preview frames the whole of its plate's side for a sealed gun and nothing for one on feet, one after another in the same place at every turn ({wrong.Count} wrong: {string.Join("; ", wrong.Take(4))})");
    }

    /// <summary>The cell faces the preview's frames stand on: a square each, just off its face.</summary>
    static IEnumerable<(Int3 Cell, Dir Side)> Framed(Godot.Mesh frames, float size)
    {
        if (frames == null) yield break;
        var v = (Godot.Vector3[])frames.SurfaceGetArrays(0)[(int)Godot.Mesh.ArrayType.Vertex];
        for (int i = 0; i + 3 < v.Length; i += 4)
        {
            Godot.Vector3 g = (v[i] + v[i + 1] + v[i + 2] + v[i + 3]) / 4 / size;
            var middle = new N.Vector3(g.X, g.Y, g.Z);
            foreach (Dir d in Dirs.All)
            {
                N.Vector3 c = middle - d.Normal() * 0.5f;
                var cell = new Int3((int)MathF.Round(c.X), (int)MathF.Round(c.Y), (int)MathF.Round(c.Z));
                if (N.Vector3.Distance(c, cell.ToVector3()) < 0.05f && N.Vector3.Dot(c - cell.ToVector3(), d.Normal()) > 0f) yield return (cell, d); // off its own cell, not into the next
            }
        }
    }
}
