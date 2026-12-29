using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using GalHack.Structures.Presentation;
using Godot;
using PlanetSurface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>A base whose one wall holds every door there is: a row a style, every size along it. The door check's and the door views' own.</summary>
public static class DoorWall
{
    /// <summary>The doors, by anchor, in the order they stand.</summary>
    /// <summary>
    /// A small airlock on an open deck, as the frigate's way out onto its roof (T7.34a): a corridor (z -6..-4) with a 3 m door out of it (z -3),
    /// 2 m of room, and a 3 m door to the open deck before it (z 0), all under one roof, a lamp in the corridor and one in the lock.
    /// </summary>
    public static (Vessel Base, List<Int3> Doors) Lock(Game.Game game, Vector3 ground, float yaw)
    {
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Door lock", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("hardened-plated"));
        for (int x = 0; x <= 14; x++) for (int z = -10; z <= 14; z++) s.Set(new Int3(x, 0, z), wall);
        var doors = new List<Int3> { new(6, 1, -3), new(6, 1, 0) };
        foreach (Int3 d in doors) s.Set(d, Building.Make(s, cat.Type("door-plain-3x3x1")));
        for (int z = -7; z <= 0; z++)
            for (int x = 3; x <= 11; x++)
                for (int y = 1; y <= 4; y++)
                {
                    bool corridor = z is >= -6 and <= -4, room = z is -2 or -1 && x is >= 6 and <= 8;
                    if ((y == 4 || !(corridor || room)) && !s.Has(new Int3(x, y, z))) s.Set(new Int3(x, y, z), wall);
                }
        Orientations.TryParse("+z-y", out int down);
        foreach (Int3 at in new[] { new Int3(4, 3, -5), new Int3(10, 3, -5), new Int3(7, 3, -2) }) s.Set(at, Building.Make(s, cat.Type("light"), null, down));
        s.SetCore(new Int3(2, 1, -9), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(5, 1, -9), Building.Make(s, cat.Type("command-chair")));
        s.Set(new Int3(8, 1, -9), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(11, 1, -9), Building.Make(s, cat.Type("capacitor-t1")));
        s.Set(new Int3(14, 1, -9), Building.Make(s, cat.Type("container-t1")));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, ground.ToNumerics(), yaw);
        foreach (var (p, _) in s.Blocks()) if (p.Y == 0) v.ClearGround(p);
        v.Storage.Add("biofuel", 40);
        return (v, doors);
    }

    public static (Vessel Base, List<Int3> Doors) Build(Game.Game game, Vector3 ground, float yaw = 0f, int[] sizes = null, string plate = "iron-plated")
    {
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Door wall", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type(plate));
        var types = cat.Types.Where(t => t is { IsDoor: true }).OrderBy(t => t.Size.X).ToList();
        int wide = types.Sum(t => t.Size.X + 1) + 1, row = types.Max(t => t.Size.Y) + 1, rows = types.Max(t => t.StyleCount);
        var doors = new List<Int3>();
        if (sizes != null) // each of these sizes, its styles side by side, all on the ground
        {
            int x = 1;
            foreach (BlockType t in types.Where(t => sizes.Contains(t.Size.X)))
                for (int k = 0; k < t.StyleCount; k++, x += t.Size.X + 1)
                {
                    Block b = Building.Make(s, t);
                    b.Shape = (byte)k;
                    s.Set(new Int3(x, 1, 0), b);
                    doors.Add(new Int3(x, 1, 0));
                }
            (wide, rows, row) = (Math.Max(x, 18), 1, types.Where(t => sizes.Contains(t.Size.X)).Max(t => t.Size.Y) + 1);
        }
        else for (int r = 0; r < rows; r++)
        {
            int x = 1;
            foreach (BlockType t in types)
            {
                var at = new Int3(x, r * row + 1, 0);
                Block b = Building.Make(s, t);
                b.Shape = (byte)Math.Min(r, t.StyleCount - 1);
                s.Set(at, b);
                doors.Add(at);
                x += t.Size.X + 1;
            }
        }
        for (int x = 0; x < wide; x++)
        {
            for (int y = 0; y <= rows * row; y++)
                if (!s.Has(new Int3(x, y, 0))) s.Set(new Int3(x, y, 0), wall);
            for (int z = -5; z <= (sizes != null ? 8 : 5); z++) s.Set(new Int3(x, 0, z), wall);
        }
        int kit = sizes != null ? 8 : -4; // (what runs it: behind whoever looks at the drawn sizes, so nothing shows through them)
        s.SetCore(new Int3(2, 1, kit), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(5, 1, kit), Building.Make(s, cat.Type("command-chair")));
        s.Set(new Int3(8, 1, kit), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(11, 1, kit), Building.Make(s, cat.Type("capacitor-t1")));
        s.Set(new Int3(14, 1, kit), Building.Make(s, cat.Type("container-t1")));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, ground.ToNumerics(), yaw);
        foreach (var (p, _) in s.Blocks()) if (p.Y == 0) v.ClearGround(p);
        v.Storage.Add("biofuel", 40);
        return (v, doors);
    }
}

public partial class ForceFieldTest
{
    /// <summary>
    /// Every door, each style and size (owner: "doors are different models when they're opening and closing ... the game freezes for a
    /// moment to swap the model in"): shut, moving and open it is drawn by the same meshes and stands on the same collision shapes, its
    /// leaf keeps its size as it slides, its window and bands with it ("Windows on doors remained in fixed positions"), leaves the doorway clear and never leaves the door's box, and no frame of any swing is late.
    /// </summary>
    IEnumerable<int> Swings(Vector3 ground)
    {
        var (v, doors) = DoorWall.Build(_game, ground);
        Structure s = v.Structure;
        var feet = _game.Doors.Feet;
        _game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by them: they move when they are told to
        for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        string Named(Int3 at) => $"{s.TypeOf(s.Get(at)).Id} {s.LookOf(s.Get(at)).StyleName}";

        // What is drawn and what collides, object by object: a swing changes neither.
        Dictionary<ulong, ulong> Stands()
        {
            var all = v.Drawn.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => !m.IsQueuedForDeletion()).ToDictionary(m => m.GetInstanceId(), m => m.Mesh?.GetInstanceId() ?? 0);
            foreach (StructureShapes on in new[] { v.HullShapes, v.Cabin.Shapes })
            {
                if (HullSolids.Amiss(on, on.Owner) is { Length: > 0 } wrong) throw new InvalidOperationException($"{on.Owner.Name}: {wrong}");
                foreach (HullShape c in on.All) all[unchecked(on.Owner.GetInstanceId() * 100003 + (ulong)c.Index)] = (ulong)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c); // (the very one, not one like it)
            }
            return all;
        }
        // A doorway stood open: how high it is over its sill as drawn, and as it stops a body (up, down and to each side of its middle).
        var low = new List<string>();
        var space = v.Node.GetWorld3D().DirectSpaceState;
        void Measure(Int3 at)
        {
            Block b = s.Get(at);
            Vector3 size = s.TypeOf(b).Size.ToVector3().ToGodot(), middle = s.CentreOf(at, b).ToGodot();
            var frame = s.LookOf(b).Parts.Where(p => !p.ClosedOnly).Select(p => (Lo: p.Min.ToGodot() * size, Hi: p.Max.ToGodot() * size)).ToList();
            float Drawn(Vector3 d) => frame.Where(f => d.X != 0 ? f.Lo.Y < 0 && f.Hi.Y > 0 : f.Lo.X < 0 && f.Hi.X > 0).Select(f => d.X + d.Y > 0 ? (f.Lo * d).Abs().Length() * (f.Lo.Dot(d) > 0 ? 1 : -1) : (f.Hi * d).Abs().Length() * (f.Hi.Dot(d) > 0 ? 1 : -1)).Where(x => x > 0).DefaultIfEmpty(-1f).Min();
            float Stops(Vector3 d)
            {
                Vector3 from = v.Node.ToGlobal(middle);
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, v.Node.ToGlobal(middle + d * size.Length())));
                return hit.Count == 0 ? -2f : from.DistanceTo((Vector3)hit["position"]);
            }
            float clear = Drawn(Vector3.Up) + Drawn(Vector3.Down);
            if (clear < Wildlife.Figure.HeightCap - 0.001f) low.Add($"{Named(at)}: {clear:F2} m");
            if (size.Y / 2f - Drawn(Vector3.Up) < size.Y / 50f - 0.001f) low.Add($"{Named(at)}: its head is {size.Y / 2f - Drawn(Vector3.Up):F3} m deep");
            foreach (Vector3 d in new[] { Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right })
                if (MathF.Abs(Drawn(d) - Stops(d)) > 0.01f) low.Add($"{Named(at)}: drawn {Drawn(d):F2} m from its middle toward {d}, stops a body at {Stops(d):F2}");
        }
        var swapped = new List<string>();
        var shut = Stands();
        double worst = 0, sum = 0, quiet = 0;
        string late = "";
        int frames = 0;
        ulong from = FrameProbe.Cycles();
        void Frame(ref double most)
        {
            ulong now = FrameProbe.Cycles();
            double ms = (now - from) / FrameProbe.CyclesPerMs;
            most = Math.Max(most, ms);
            sum += ms;
            frames++;
            from = FrameProbe.Cycles();
        }
        for (int i = 0; i < 120; i++) { yield return 0; Frame(ref quiet); }
        string mean = $"{sum / frames:F1}";
        (sum, frames) = (0, 0);
        foreach (Int3 at in doors)
        {
            bool same = true, opened = false;
            foreach (bool open in new[] { true, false })
            {
                _game.Doors.Use(v, at);
                for (int i = 0; i < 30; i++)
                {
                    yield return 0;
                    double before = worst;
                    Frame(ref worst);
                    if (worst > before) late = $"{Named(at)} {(open ? "opening" : "shutting")}, frame {i}";
                    if (i != 12 && i != 29) continue;
                    Dictionary<ulong, ulong> now = Stands();
                    if (open && i == 29) Measure(at);
                    same &= now.Count == shut.Count && now.All(e => shut.TryGetValue(e.Key, out ulong was) && was == e.Value);
                    from = FrameProbe.Cycles(); // (looking isn't the game's cost)
                }
                if (open) opened = BlockDoors.IsOpen(v, at);
            }
            if (!same || !opened || BlockDoors.IsOpen(v, at)) swapped.Add($"{Named(at)}{(opened ? "" : " never opened")}");
            shut = Stands();
            from = FrameProbe.Cycles();
        }
        Check(swapped.Count == 0, $"{doors.Count} doors, every style and size: shut, moving and open each is the same meshes on the same collision ({swapped.Count} changed: {string.Join(", ", swapped)})");
        Check(low.Count == 0, $"each stands open at least as high as the tallest person ({Wildlife.Figure.HeightCap} m) under a head a fiftieth of its height deep, its head, sill and jambs stopping a body where they are drawn ({string.Join("; ", low.Take(8))})");
        Check(worst < 1000.0 / 60, $"no frame of their {doors.Count * 2} swings is late: the worst {worst:F1} ms ({late}), the mean {sum / frames:F1} ({s.BlockCount} blocks; standing still {quiet:F1} and {mean})");

        // Its leaf, posed as the shader poses it; and how far past the frame's edge it goes into that puts a point of it (less than nothing: short of it, in the doorway).
        static Vector3 Reach(MeshBuffers leaf, int i) => new(leaf.Move2[i * 4], leaf.Move2[i * 4 + 1], leaf.Move2[i * 4 + 2]);
        static float Into(MeshBuffers leaf, int i, Vector3 p) => (p - new Vector3(leaf.Move1[i * 4], leaf.Move1[i * 4 + 1], leaf.Move1[i * 4 + 2])).Dot(Reach(leaf, i).Normalized());
        static Vector3 Posed(MeshBuffers leaf, int i, float open)
        {
            Vector3 p = leaf.Vertices[i] + Reach(leaf, i) * open;
            return p - Reach(leaf, i).Normalized() * MathF.Max(0f, Into(leaf, i, p));
        }
        const int Fine = 200;
        // The points of the door's box, seen from the front, that a triangle lies before (its corners in the box's own measure, from its middle).
        static void Cover(bool[] of, Vector3 a, Vector3 b, Vector3 c)
        {
            static float Side(Vector3 p, Vector3 q, float x, float y) => (q.X - p.X) * (y - p.Y) - (q.Y - p.Y) * (x - p.X);
            int From(float v) => Math.Clamp((int)MathF.Ceiling((v + 0.5f) * Fine - 0.5f), 0, Fine);
            int x0 = From(MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = From(MathF.Max(a.X, MathF.Max(b.X, c.X))), y0 = From(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = From(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
            for (int j = y0; j < y1; j++)
                for (int i = x0; i < x1; i++)
                {
                    float x = (i + 0.5f) / Fine - 0.5f, y = (j + 0.5f) / Fine - 0.5f, ab = Side(a, b, x, y), bc = Side(b, c, x, y), ca = Side(c, a, x, y);
                    if (ab >= 0f && bc >= 0f && ca >= 0f || ab <= 0f && bc <= 0f && ca <= 0f) of[j * Fine + i] = true;
                }
        }
        static float Past(MeshBuffers leaf, int i, float open) => Into(leaf, i, Posed(leaf, i, open));
        var wrong = new List<string>();
        foreach (Int3 at in doors)
        {
            Block b = s.Get(at);
            Vector3 size = s.TypeOf(b).Size.ToVector3().ToGodot(), middle = s.CentreOf(at, b).ToGodot(), half = size * 0.5f + Vector3.One * 0.001f;
            ChunkMeshData drawn = ChunkMesher.Build(s, Structure.ChunkOf(at), colliders: false);
            if (!drawn.Own.TryGetValue(at, out MeshBuffers leaf)) { wrong.Add($"{Named(at)}: no leaf of its own"); continue; }
            // Nothing of it stands still in the doorway: no still face, solid or glass, where the shut leaf is clear of the frame (its slots are the frame's), and at half open and right open its panes too have left the way clear.
            Vector3 lo = leaf.Vertices.Aggregate((a, p) => a.Min(p)) + Vector3.One * 0.02f, hi = leaf.Vertices.Aggregate((a, p) => a.Max(p)) - Vector3.One * 0.02f;
            (lo.Z, hi.Z) = (lo.Z - 0.03f, hi.Z + 0.03f);
            var frame = s.LookOf(b).Parts.Where(p => !p.ClosedOnly).Select(p => (Lo: p.Min.ToGodot() * size, Hi: p.Max.ToGodot() * size)).ToList();
            foreach (var f in frame.Where(f => f.Lo.Y < 0f && f.Hi.Y > 0f))
                if (f.Hi.X < 0f) lo.X = MathF.Max(lo.X, middle.X + f.Hi.X + 0.02f); else if (f.Lo.X > 0f) hi.X = MathF.Min(hi.X, middle.X + f.Lo.X - 0.02f);
            foreach (var f in frame.Where(f => f.Lo.X < 0f && f.Hi.X > 0f))
                if (f.Hi.Y < 0f) lo.Y = MathF.Max(lo.Y, middle.Y + f.Hi.Y + 0.02f); else if (f.Lo.Y > 0f) hi.Y = MathF.Min(hi.Y, middle.Y + f.Lo.Y - 0.02f);
            foreach (MeshBuffers still in new[] { drawn.Opaque, drawn.Glass })
                for (int t = 0; t < still.Indices.Count; t += 3)
                    if (new Aabb(lo, hi - lo).HasPoint((still.Vertices[still.Indices[t]] + still.Vertices[still.Indices[t + 1]] + still.Vertices[still.Indices[t + 2]]) / 3f)) { wrong.Add($"{Named(at)}: {(still == drawn.Glass ? "a pane" : "a piece")} of it stays in the doorway"); break; }
            if ((s.LookOf(b).Parts.Any(p => p.Style == PartStyle.Glass)) != (leaf.Panes != null)) wrong.Add($"{Named(at)}: its window is not on its leaf");
            foreach (float open in new[] { 0.5f, 1f })
                foreach (MeshBuffers of in new[] { leaf, leaf.Panes })
                    if (of != null && Enumerable.Range(0, of.Vertices.Count).Any(i => Past(of, i, open) < -(1f - open) * Reach(of, i).Length() - 0.001f)) wrong.Add($"{Named(at)}: some of its {(of == leaf ? "leaf" : "window")} is in the way at {open:P0}");
            double whole = 0;
            var covers = new bool[Fine * Fine]; // (the door's box from the front, in points: a leaf's halves meet one behind the other, so its faces' areas don't add up to it)
            for (int k = 0; k <= 8; k++)
            {
                float open = k / 8f;
                Array.Clear(covers);
                bool inside = true, folded = false;
                foreach (MeshBuffers of in new[] { leaf, leaf.Panes }) // (the pane fills the opening it stands in: the two together are the whole leaf)
                for (int t = 0; t < (of?.Indices.Count ?? 0); t += 3)
                {
                    Vector3 a = Posed(of, of.Indices[t], open), c = Posed(of, of.Indices[t + 1], open), d = Posed(of, of.Indices[t + 2], open), n = of.Normals[of.Indices[t]];
                    foreach (Vector3 p in new[] { a, c, d }) { Vector3 q = (p - middle).Abs(); inside &= q.X <= half.X && q.Y <= half.Y && q.Z <= half.Z; }
                    double facing = -(c - a).Cross(d - a).Dot(n) * 0.5;
                    folded |= facing < -1e-5;
                    if (n.Z > 0.01f) Cover(covers, (a - middle) / size, (c - middle) / size, (d - middle) / size);
                }
                double area = covers.Count(c => c);
                if (k == 0) whole = area;
                if (!inside) wrong.Add($"{Named(at)}: outside its box at {open:P0}");
                if (folded) wrong.Add($"{Named(at)}: folded at {open:P0}");
                if (Math.Abs(area - whole * (1 - open)) > whole * 0.02) wrong.Add($"{Named(at)}: {area / whole:P0} of its face shows at {open:P0} open");
            }
        }
        Check(wrong.Count == 0, $"each leaf slides at its own size into its frame, its window with it, what has passed the jamb cut away, none of it outside the door's box or left in the doorway ({string.Join("; ", wrong.Take(20))})");
        _game.Doors.Feet = feet;
    }
}
