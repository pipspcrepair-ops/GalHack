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
/// Every device's data against the owner's rules (12 Dec): what each block of it seals, stated for every component with no
/// default and by the owner's classes; nothing drawn outside its box; no two of its surfaces laid on one another; and no
/// face that seals with a hollow cut into it. Then a thruster's seal: its body blocks seal, its nozzle blocks don't.
/// </summary>
public partial class BuildTest
{
    /// <summary>The owner's seal classes by function: all round, the mounting face only (its attach face), or nothing. A thruster seals by block.</summary>
    static readonly string[] SealAll = { "core", "generator", "container", "warp-drive", "fold-drive", "life-support", "constructor", "deconstructor", "factory", "gyro", "shield", "door" },
        SealMount = { "hover", "gear", "turret", "weapon" },
        SealNone = { "chair", "light", "ladder", "scanner", "solar", "spotlight", "forecast", "field-emitter" };

    void DeviceTests()
    {
        Run("Device data: seals", TestDeviceSeals);
        Run("Device data: inside the box, nothing laid on anything, no hollow face sealing", TestDeviceForms);
        Run("Thruster: body blocks seal, nozzle blocks don't", TestThrusterSeal);
    }

    IEnumerable<BlockType> Devices => _cat.Types.Skip(1).Where(t => !t.IsArmor);

    void TestDeviceSeals()
    {
        var unstated = Devices.Where(t => !t.SealStated).Select(t => t.Id).ToList();
        Check(unstated.Count == 0, $"every component states what it seals ({string.Join(", ", unstated)})");
        var wrong = new List<string>();
        foreach (BlockType t in Devices)
        {
            bool ok = t.Function == "thruster"
                ? t.AirtightCells != null && Thruster(t) is var (body, _) && Enumerable.Range(0, t.Cells).All(i =>
                    t.AirtightCells[i] == (i / (t.Size.X * t.Size.Y) < body ? 0x3f : 0))
                : SealAll.Contains(t.Function) ? t.AirtightFaces == 0x3f
                : SealMount.Contains(t.Function) ? t.AirtightFaces == t.AttachFaces && BitCount(t.AttachFaces) == 1
                : SealNone.Contains(t.Function) && t.AirtightFaces == 0;
            if (!ok) wrong.Add($"{t.Id} ({t.Function})");
        }
        Check(wrong.Count == 0, $"every component seals by the owner's class: all round, its mounting face, nothing, or a thruster by block ({string.Join(", ", wrong)})");
    }

    static int BitCount(int m) => System.Numerics.BitOperations.PopCount((uint)m);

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

    void TestDeviceForms()
    {
        var past = new List<string>();
        var laid = new List<string>();
        var hollow = new List<string>();
        const float Box = 0.5f + 1e-4f;
        foreach (BlockType t in Devices)
        {
            var (drawn, parts) = AsDrawn(t);
            // Nothing outside the box: data parts and detail pieces alike.
            var outside = Enumerable.Range(0, parts.Length).Where(k => parts[k].Polygons.Any(poly => poly.Points.Any(v => Math.Abs(v.X) > Box || Math.Abs(v.Y) > Box || Math.Abs(v.Z) > Box))).ToList();
            if (outside.Count > 0)
                past.Add($"{t.Id}: {outside.Count(k => k < t.Parts.Count)} parts, {outside.Count(k => k >= t.Parts.Count)} of {t.Detail.Count} detail pieces");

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
                laid.Add($"{t.Id}: {string.Join(" ", pairs.Select(p => (faces[p.P].Source, faces[p.Q].Source)).Distinct().Take(6).Select(p => $"{Name(t, p.Item1)}/{Name(t, p.Item2)}"))}");

            // No hollow in a face that seals: over the cells that seal it, nothing uncovered on the face is shut in by what covers it.
            foreach (Dir d in Dirs.All)
                if (HollowIn(t, drawn, d) is int n && n > 0) hollow.Add($"{t.Id} {Dirs.Names[(int)d]} ({n} cm2)");
        }
        Check(past.Count == 0, $"nothing a device draws stands outside its box ({string.Join("; ", past)})");
        Check(laid.Count == 0, $"no two surfaces of a device lie in one plane facing one way ({string.Join("; ", laid)})");
        Check(hollow.Count == 0, $"no face that seals has a hollow cut into it ({string.Join("; ", hollow)})");
    }

    static string Name(BlockType t, int k) => k < t.Parts.Count ? $"part{k}" : $"detail{k - t.Parts.Count}";

    /// <summary>
    /// How much of face <paramref name="d"/>, over the cells that seal it, is a hollow (cm² in box units, a 1 cm raster): bare, and shut in
    /// by what is drawn on the face so no edge of the face reaches it. A face only partly covered (a mount smaller than its cell, a
    /// doorway's frame) is no hollow; a pocket cut into a covered face is.
    /// </summary>
    int HollowIn(BlockType t, Polygon[][] drawn, Dir d)
    {
        int axis = (int)d / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
        const int R = 100;
        bool Seals(int i, int j)
        {
            if (t.AirtightCells == null) return BlockType.Has(t.AirtightFaces, d);
            var cell = new int[3];
            cell[axis] = d.Vec().X + d.Vec().Y + d.Vec().Z > 0 ? Get(t.Size, axis) - 1 : 0;
            cell[u] = i * Get(t.Size, u) / R;
            cell[v] = j * Get(t.Size, v) / R;
            return (t.AirtightCells[Footprint.CellIndex(t, new Int3(cell[0], cell[1], cell[2]))] & (1 << (int)d)) != 0;
        }
        var on = drawn.Where((_, k) => k < t.Parts.Count + t.Detail.Count && (k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count]).Shows(default))
            .SelectMany(p => p).Where(p => p.Boundary == d).ToList();
        var bare = new bool[R, R];
        bool any = false;
        for (int i = 0; i < R; i++)
            for (int j = 0; j < R; j++)
            {
                if (!Seals(i, j)) continue;
                any = true;
                float a = (i + 0.5f) / R - 0.5f, b = (j + 0.5f) / R - 0.5f;
                bare[i, j] = !on.Any(p => Inside(p.Points, u, v, a, b));
            }
        if (!any) return 0;
        // Flood the bare from the face's edges (and from what doesn't seal: open to it): what stays unreached is shut in.
        var open = new bool[R, R];
        var todo = new Stack<(int, int)>();
        for (int i = 0; i < R; i++)
            for (int j = 0; j < R; j++)
                if ((i == 0 || j == 0 || i == R - 1 || j == R - 1 || !Seals(i, j)) && (bare[i, j] || !Seals(i, j))) { open[i, j] = true; todo.Push((i, j)); }
        while (todo.Count > 0)
        {
            var (i, j) = todo.Pop();
            foreach (var (x, y) in new[] { (i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1) })
                if (x >= 0 && y >= 0 && x < R && y < R && !open[x, y] && bare[x, y]) { open[x, y] = true; todo.Push((x, y)); }
        }
        int shut = 0;
        for (int i = 0; i < R; i++)
            for (int j = 0; j < R; j++)
                if (bare[i, j] && !open[i, j]) shut++;
        return shut;
    }

    static int Get(Int3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    /// <summary>Is (a, b) inside the convex polygon, its points taken on axes u and v?</summary>
    static bool Inside(N.Vector3[] pts, int u, int v, float a, float b)
    {
        int sign = 0;
        for (int k = 0; k < pts.Length; k++)
        {
            N.Vector3 p = pts[k], q = pts[(k + 1) % pts.Length];
            float pu = Geometry.Get(p, u), pv = Geometry.Get(p, v), qu = Geometry.Get(q, u), qv = Geometry.Get(q, v);
            float cross = (qu - pu) * (b - pv) - (qv - pv) * (a - pu);
            if (MathF.Abs(cross) < 1e-9f) continue;
            int s = cross > 0 ? 1 : -1;
            if (sign == 0) sign = s;
            else if (s != sign) return false;
        }
        return sign != 0;
    }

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
