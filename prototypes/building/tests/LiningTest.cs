using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using static GalHack.Testing.Checks;

namespace BlockBuilding;

/// <summary>
/// The covering on plated walls (<see cref="Lining"/>), on rooms of random shape with doors, windows and pillars in them, across chunks: no
/// view of it goes through an open edge, no two faces share a plane, it stays within its depth, a change beside it redraws all it touches, and a
/// ship's file brings it back. Run with:
///   .\tools\test.ps1 -Project prototypes/building -Scene res://tests/LiningTest.tscn
/// </summary>
public partial class LiningTest : Node
{
    const int Rooms = 12, Rays = 6000;
    Catalogue _cat;

    public override void _Ready()
    {
        // A throw fails the test and ends it: left to the engine, the scene would stay open and the run hang.
        try { Run(); }
        catch (Exception e) { GD.PushError(e.ToString()); Fail($"the test threw: {e.GetType().Name}: {e.Message}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        _cat = GameData.Catalogue;
        Random rand = Rolls.Of(nameof(LiningTest));
        int through = 0, twice = 0, deep = 0, met = 0, walls = 0, covered = 0, stale = 0, changes = 0, lost = 0;
        string first = null, second2 = null, third = null, left = null;
        for (int r = 0; r < Rooms; r++)
        {
            var (s, air, core) = Room(rand);
            Dictionary<Int3, ChunkMeshData> drawn = s.Chunks.Keys.ToDictionary(c => c, c => ChunkMesher.Build(s, c, colliders: false));
            List<Tri> tris = drawn.Values.SelectMany(d => Tris(d.Opaque)).ToList();
            for (int i = 0; i < Rays; i++)
            {
                Int3 cell = air[rand.Next(air.Count)];
                Vector3 from = Mid(cell) + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 0.9f, way = new Vector3(Roll(rand), Roll(rand), Roll(rand)).Normalized();
                // Half of them along a wall, where an edge shows from the side.
                if (i % 2 == 0) { way[rand.Next(3)] *= 0.05f; way = way.Normalized(); }
                var (near, second) = Nearest(tris, from, way);
                if (near.Tri < 0) continue;
                met++;
                Tri t = tris[near.Tri];
                Vector3 at = from + way * near.Far;
                if ((at - Mid(core)).Length() < 1.3f) continue; // (seen through a hole: its core stands outside, a shape of its own)
                bool Glass(Vector3 of) => s.TryGet(new Int3((int)MathF.Round(of.X), (int)MathF.Round(of.Y), (int)MathF.Round(of.Z)), out Block o) && s.TypeOf(o).Id == "glass-plated";
                if (Glass(at) || Glass(at - t.Out * 0.05f) || Glass(at + t.Out * 0.05f)) continue; // (a window's own frame, set in its block)
                walls++;
                if (t.Out.Dot(way) > 1e-4f && Enumerable.Range(0, 3).All(_ => Behind(tris, from + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 1e-4f, way))) { through++; first ??= $"room {r}, an open edge at {at}, on a face looking {t.Out}, seen along {way}: {About(s, at)}"; }
                if (second.Tri >= 0 && second.Far - near.Far < 2e-4f && tris[second.Tri].Out.Dot(t.Out) > 0.999f && tris[second.Tri].Look != t.Look && MathF.Abs(way.Dot(t.Out)) > 0.05f && Enumerable.Range(0, 3).All(_ => Both(tris, from + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 2e-3f, way)))
                { twice++; second2 ??= $"room {r}, two faces at {at}"; }
                // How far from the nearest cell border it was met: a covering keeps within its depth and a bolt's.
                Vector3 off = (at + new Vector3(0.5f, 0.5f, 0.5f)) - (at + new Vector3(0.5f, 0.5f, 0.5f)).Round();
                if (MathF.Min(MathF.Abs(off.X), MathF.Min(MathF.Abs(off.Y), MathF.Abs(off.Z))) > Lining.Out + 0.007f) { deep++; third ??= $"room {r}, a face {off} from a border at {at}"; }
            }
            covered += s.Blocks().Sum(b => Dirs.All.Count(d => s.LiningAt(b.pos, d).Kind != LiningKind.None));

            // Its file, and what a copy of it keeps.
            Structure back = Blueprint.Load(Blueprint.Save(s), _cat, out List<string> errors);
            if (errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the room's own file doesn't read: {errors[0]}");
            foreach (var (p, _) in s.Blocks()) foreach (Dir d in Dirs.All) if (back.LiningAt(p, d) != s.LiningAt(p, d)) lost++;

            // Blocks taken out and put back, faces covered and bared: the chunks it names redrawn alone come to the whole drawn afresh.
            var blocks = s.Blocks().Select(b => b.pos).ToList();
            var changed = new List<string>();
            for (int n = 0; n < 10; n++)
            {
                s.DirtyChunks.Clear();
                Int3 p = blocks[rand.Next(blocks.Count)];
                if (!s.Has(p)) continue; // (gone already)
                if (n % 3 == 0) s.Clear(p);
                else if (n % 3 == 1) s.SetHp(p, _cat.MaxHp(s.Get(p)) * 0.3f);
                else foreach (Dir d in Dirs.All) s.SetLining(p, d, default);
                foreach (Int3 c in s.DirtyChunks) drawn[c] = ChunkMesher.Build(s, c, colliders: false);
                changes++;
                changed.Add($"{p} {(n % 3) switch { 0 => "out", 1 => "dented", _ => "bared" }}");
            }
            foreach (Int3 c in s.Chunks.Keys)
            {
                ChunkMeshData was = drawn.GetValueOrDefault(c), now = ChunkMesher.Build(s, c, colliders: false);
                if (Same(was, now)) continue;
                stale++;
                Vector3[] Only(ChunkMeshData a, ChunkMeshData b) => a == null ? Array.Empty<Vector3>() : a.Opaque.Vertices.Except(b?.Opaque.Vertices ?? new()).Take(4).ToArray();
                left ??= $"room {r}, chunk {c}: drawn {string.Join(" ", Only(was, now))}, now {string.Join(" ", Only(now, was))}; changed: {string.Join(", ", changed)}";
            }
        }
        if (covered < Rooms * 100 || walls < Rooms * Rays / 2) throw new InvalidOperationException($"SET-UP MISS: {covered} faces covered, {walls} looks met a wall");
        Check(through == 0, $"no look at a covered wall goes in through an open edge ({through} of {walls}, {covered} faces covered; {first ?? "-"})");
        Check(twice == 0, $"no two faces of a covering share a plane ({twice} of {walls}; {second2 ?? "-"})");
        Check(deep == 0, $"a covering stands no further out than its {Lining.Out * 100:F0} cm and a bolt ({deep} of {walls}; {third ?? "-"})");
        Check(lost == 0, $"a structure's file brings back every covered face as it was ({lost} of {covered} not)");
        Check(stale == 0, $"after {changes} changes to covered walls, the chunks redrawn are all that changed ({stale} left as they were; {left ?? "-"})");
        Bare(rand);
    }

    /// <summary>The blocks round a spot, each with the sides it has covered: what a corner is made of.</summary>
    string About(Structure s, Vector3 at)
    {
        var said = new List<string>();
        for (int x = (int)MathF.Round(at.X - 0.6f); x <= (int)MathF.Round(at.X + 0.6f); x++)
            for (int y = (int)MathF.Round(at.Y - 0.6f); y <= (int)MathF.Round(at.Y + 0.6f); y++)
                for (int z = (int)MathF.Round(at.Z - 0.6f); z <= (int)MathF.Round(at.Z + 0.6f); z++)
                {
                    var p = new Int3(x, y, z);
                    if (!s.TryGet(p, out Block b)) continue;
                    said.Add($"{x},{y},{z} {s.TypeOf(b).Id}{(b.Hp < _cat.MaxHp(b) ? " worn" : "")}{string.Concat(Dirs.All.Where(d => s.LiningAt(p, d).Kind != LiningKind.None).Select(d => $" {d}:{s.LiningAt(p, d).Kind}"))}");
                }
        return string.Join("; ", said);
    }

    /// <summary>What is no whole plated block takes no covering, and a wall without any is drawn as it always was.</summary>
    void Bare(Random rand)
    {
        var s = new Structure(_cat);
        s.Set(Int3.Zero, Building.Make(s, _cat.Type("generator-t1")));
        bool device = s.SetLining(Int3.Zero, Dir.PosZ, new Lining(LiningKind.Heavy)), nothing = s.SetLining(new Int3(40, 0, 0), Dir.PosZ, new Lining(LiningKind.Heavy));
        s.Set(new Int3(8, 0, 0), Building.Make(s, _cat.Type("glass-plated")));
        bool window = s.SetLining(new Int3(8, 0, 0), Dir.PosZ, new Lining(LiningKind.Smooth)); // (its glass is drawn whole: a sheet beside it ends at it)
        Check(!device && !nothing && !window && !s.AnyLined, $"a device, a window and an empty cell take no covering (device {device}, window {window}, empty {nothing})");
        var (a, _, _) = Room(rand);
        foreach (var (p, _) in a.Blocks().ToList()) foreach (Dir d in Dirs.All) a.SetLining(p, d, default);
        Structure b = Blueprint.Load(Blueprint.Save(a), _cat, out _);
        int unlike = a.Chunks.Keys.Count(c => !Same(ChunkMesher.Build(a, c, colliders: false), ChunkMesher.Build(b, c, colliders: false)));
        Check(unlike == 0 && !Blueprint.Save(a).Contains("lined="), $"a wall bared again is drawn and saved as one never covered ({unlike} chunks unlike)");
    }

    /// <summary>Is a face met from behind? (Asked again a tenth of a millimetre aside: on the very edge of a shape its near and its far side are met at once.)</summary>
    static bool Behind(List<Tri> tris, Vector3 from, Vector3 way) => Nearest(tris, from, way).Near is { Tri: >= 0 } n && tris[n.Tri].Out.Dot(way) > 1e-4f;

    /// <summary>Are two unlike faces met at one place? (Asked again a hair aside: on the very line where two pieces of one plane join, a look meets both.)</summary>
    static bool Both(List<Tri> tris, Vector3 from, Vector3 way)
    {
        var (near, second) = Nearest(tris, from, way);
        return near.Tri >= 0 && second.Tri >= 0 && second.Far - near.Far < 2e-4f && tris[second.Tri].Out.Dot(tris[near.Tri].Out) > 0.999f && tris[second.Tri].Look != tris[near.Tri].Look;
    }

    static float Roll(Random r) => r.NextSingle() - 0.5f;
    static Vector3 Mid(Int3 c) => new(c.X, c.Y, c.Z);

    /// <summary>A room of random size, pillars in it and holes and windows in its walls, lying across chunks, its walls covered; and the cells of air in it.</summary>
    (Structure, List<Int3>, Int3) Room(Random rand)
    {
        var s = new Structure(_cat);
        var low = new Int3(rand.Next(-20, 20), rand.Next(-20, 20), rand.Next(-20, 20));
        var size = new Int3(rand.Next(3, 9), rand.Next(2, 6), rand.Next(3, 9));
        string[] plates = { "iron-plated", "hardened-plated", "combat-plated", "concrete-plated" };
        uint[] coats = { 0xd8d3c6, 0x3f6f86, 0x8a4a3a };
        bool Inside(Int3 p) => p.X > low.X && p.Y > low.Y && p.Z > low.Z && p.X <= low.X + size.X && p.Y <= low.Y + size.Y && p.Z <= low.Z + size.Z;
        var air = new List<Int3>();
        for (int x = low.X - 1; x <= low.X + size.X + 2; x++)
            for (int y = low.Y - 1; y <= low.Y + size.Y + 2; y++)
                for (int z = low.Z - 1; z <= low.Z + size.Z + 2; z++)
                {
                    var p = new Int3(x, y, z);
                    if (Inside(p) && rand.Next(9) > 0) { air.Add(p); continue; }
                    int roll = rand.Next(30);
                    if (roll == 0 && !Inside(p)) continue; // a hole
                    s.Set(p, Building.Make(s, _cat.Type(roll == 1 ? "glass-plated" : plates[rand.Next(plates.Length)])));
                    Paint coat = Paint.Solid(coats[rand.Next(coats.Length)]);
                    foreach (Dir d in Dirs.All) Building.PaintFace(s, p, d, coat);
                }
        // One whole structure on a core, as its file must be: nothing that joins on nowhere.
        var core = new Int3(low.X - 2, low.Y, low.Z);
        s.Set(core + Dir.PosX.Vec(), Building.Make(s, _cat.Type("iron-plated")));
        s.SetCore(core, Building.Make(s, _cat.CoreType), Claim.Sleepers);
        HashSet<Int3> joined = Connectivity.Reachable(s, core);
        foreach (var (p, _) in s.Blocks().ToList()) if (!joined.Contains(p)) { s.Clear(p); if (Inside(p)) air.Add(p); }
        var kinds = Dirs.All.Select(_ => new Lining((LiningKind)rand.Next(1, 4), rand.Next(2), rand.Next(4))).ToArray();
        foreach (Int3 p in air)
            foreach (Dir d in Dirs.All)
                if (rand.Next(12) > 0) s.SetLining(p + d.Vec(), (Dir)((int)d ^ 1), kinds[(int)d]);
        return (s, air, core);
    }

    readonly record struct Tri(Vector3 A, Vector3 B, Vector3 C, Vector3 Out, (Color, Vector2) Look);

    static IEnumerable<Tri> Tris(MeshBuffers m)
    {
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            Vector3 a = m.Vertices[m.Indices[i]], b = m.Vertices[m.Indices[i + 1]], c = m.Vertices[m.Indices[i + 2]], n = (c - a).Cross(b - a);
            if (n.LengthSquared() < 1e-14f) continue;
            yield return new Tri(a, b, c, n.Normalized(), (m.Colors[m.Indices[i]], m.UV2s[m.Indices[i]])); // (the engine shows a face from where its corners run clockwise)
        }
    }

    static ((int Tri, float Far) Near, (int Tri, float Far) Second) Nearest(List<Tri> tris, Vector3 from, Vector3 way)
    {
        (int, float) near = (-1, float.MaxValue), second = (-1, float.MaxValue);
        for (int i = 0; i < tris.Count; i++)
        {
            Tri t = tris[i];
            float along = way.Dot(t.Out);
            if (MathF.Abs(along) < 1e-6f) continue;
            float far = (t.A - from).Dot(t.Out) / along;
            if (far <= 1e-4f || far >= second.Item2) continue;
            Vector3 at = from + way * far;
            if (Past(t.A, t.B) || Past(t.B, t.C) || Past(t.C, t.A)) continue;
            bool Past(Vector3 a, Vector3 b) => (at - a).Dot(t.Out.Cross(b - a)) > 1e-5f * (b - a).Length(); // (a hundredth of a millimetre, however short the edge)
            if (far < near.Item2) (second, near) = (near, (i, far));
            else second = (i, far);
        }
        return (near, second);
    }

    static bool Same(ChunkMeshData a, ChunkMeshData b) =>
        a != null && a.Opaque.Vertices.SequenceEqual(b.Opaque.Vertices) && a.Opaque.Colors.SequenceEqual(b.Opaque.Colors) && a.Opaque.UV2s.SequenceEqual(b.Opaque.UV2s) && a.Opaque.Indices.SequenceEqual(b.Opaque.Indices);
}
