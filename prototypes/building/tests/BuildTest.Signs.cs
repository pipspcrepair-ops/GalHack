using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>Signs painted on devices' faces (F8, <see cref="Sign"/>): whatever device names one, at whatever tier and turn.</summary>
public partial class BuildTest
{
    void TestDeviceSigns()
    {
        var wrong = new List<string>();
        static IEnumerable<Part> Signed(BlockType t) => t.Parts.Concat(t.Detail).Where(p => p.Finish?.Sign != null);

        // Every sign a look names: in the set, and on a face of the look all over, as drawn (its mouths are cut away): a face of its own
        // kind, opaque for a painted sign, glass for one printed in a pane (a cryopod's lid).
        int laid = 0;
        foreach (BlockType t in Looks(AllDevices))
            foreach (Part p in Signed(t))
            {
                laid++;
                Sign sign = p.Finish.Sign;
                if (!SignSet.Has(sign.Name)) wrong.Add($"{Named(t)} names '{sign.Name}', which the set doesn't have");
                N.Vector3 size = t.Size.ToVector3(), facing = p.Polygons[0].Normal;
                bool glass = p.Style == PartStyle.Glass;
                var level = t.Parts.Concat(t.Detail).Where(q => q.Finish?.Sign == null && (q.Style == PartStyle.Glass) == glass).SelectMany(q => q.Polygons.Select(g => (q.Window, Face: g)))
                    .Where(g => N.Vector3.Dot(g.Face.Normal, facing) > 0.999f && MathF.Abs(N.Vector3.Dot(g.Face.Points[0] * size - sign.Middle, facing)) < 1e-3f).ToList();
                const int grid = 24;
                for (int i = 0; i <= grid; i++)
                    for (int j = 0; j <= grid; j++)
                    {
                        N.Vector3 at = (sign.Middle + sign.Across * (sign.Size * (i / (float)grid - 0.5f)) + sign.Up * (sign.Size * (j / (float)grid - 0.5f))) / size;
                        var under = level.Where(g => Covers(g.Face, at)).ToList();
                        if (under.Count > 0 && !under.Any(g => g.Window)) continue;
                        wrong.Add($"{Named(t)}'s '{sign.Name}' hangs past its face");
                        (i, j) = (grid, grid);
                    }
            }
        Check(laid > 0 && wrong.Count == 0, $"every sign the looks name is in the set and lies inside its face ({laid} signs{Told(wrong)})");

        // As drawn, at every turn: square in true metres at its own size, whole, upright with its block, and never mirrored.
        wrong.Clear();
        int drawn = 0;
        foreach (BlockType t in AllDevices)
            for (int style = 0; style < t.StyleCount; style++)
            {
                BlockType look = t.Styles?[style] ?? t;
                if (!Signed(look).Any()) continue;
                foreach (BlockFlags stands in look.Parts.Concat(look.Detail).Any(p => p.Motion is { Kind: MotionKind.Lid }) ? new[] { BlockFlags.None, BlockFlags.Open } : new[] { BlockFlags.None }) // a cryopod's lid carries its signs round
                for (int rot = 0; rot < Orientations.Count; rot++)
                {
                    var s = new Structure(GameData.Catalogue);
                    Block on = Building.Make(s, t, rot: rot, style: style);
                    on.Flags |= stands;
                    var signs = Signed(look).Where(p => p.DrawnOn(on)).Select(p => p.Finish.Sign).ToList();
                    s.Set(new Int3(8, 8, 8), on);
                    var area = new Dictionary<int, float>();
                    foreach (Int3 chunk in s.Chunks.Keys.ToList())
                    {
                        ChunkMeshData made = ChunkMesher.Build(s, chunk);
                        // (a turret's head is drawn apart; a lid's panes with it; a sign in glass with the glass)
                        foreach (MeshBuffers m in made.Own.Values.SelectMany(o => o.Panes == null ? new[] { o } : new[] { o, o.Panes }).Prepend(made.Glass).Prepend(made.Opaque))
                        for (int i = 0; i < m.Indices.Count; i += 3)
                        {
                            int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
                            if (((int)m.UV2s[a].Y & BlockMaterials.SignMark) != BlockMaterials.SignMark) continue;
                            drawn++;
                            // The way the surface runs for one picture across, and one down.
                            Godot.Vector3 p = m.Vertices[b] - m.Vertices[a], q = m.Vertices[c] - m.Vertices[a];
                            Godot.Vector2 u = m.UVs[b] - m.UVs[a], v = m.UVs[c] - m.UVs[a];
                            float k = u.X * v.Y - u.Y * v.X;
                            Godot.Vector3 across = (p * v.Y - q * u.Y) / k, down = (q * u.X - p * v.X) / k;
                            int layer = (int)m.UV2s[a].X;
                            N.Vector3 Own(Godot.Vector3 w) => Orientations.Matrix(rot).Transposed().Apply(new N.Vector3(w.X, w.Y, w.Z));
                            if (!signs.Any(g => g.Layer == layer && (Own(across) - g.Across * g.Size).Length() < 1e-3f && (Own(down) + g.Up * g.Size).Length() < 1e-3f)) wrong.Add($"{Named(look)} turned {rot}: a sign stretched, turned over or not the look's");
                            if (across.Cross(-down).Dot(m.Normals[a]) <= 0) wrong.Add($"{Named(look)} turned {rot}: a sign mirrored");
                            area[layer] = area.GetValueOrDefault(layer) + p.Cross(q).Length() / 2;
                        }
                    }
                    foreach (var same in signs.GroupBy(g => g.Layer))
                        if (MathF.Abs(area.GetValueOrDefault(same.Key) - same.Sum(g => g.Size * g.Size)) > 1e-4f) wrong.Add($"{Named(look)} turned {rot}: '{same.First().Name}' is not all drawn");
                }
            }
        Check(drawn > 0 && wrong.Count == 0, $"and is drawn whole, square and the right way round at every turn ({drawn} triangles{Told(wrong)})");

        // The call itself, on a block of every tier from a look drawn at tier 2's size: square at the size asked for on all six sides.
        wrong.Clear();
        BlockType two = GameData.Catalogue.Type("generator-t2");
        foreach (int tier in new[] { 1, 2, 3, 4 })
        {
            BlockType t = GameData.Catalogue.Type($"generator-t{tier}");
            var sheet = new GalHack.Structures.Looks.Sheet(t, t.Front ?? Dir.NegZ, two.Size.ToVector3());
            sheet.Box(0, 0, 0, sheet.W, sheet.H, sheet.D, 0x808080);
            foreach (string face in new[] { "+x", "-x", "+y", "-y", "+z", "-z" })
            {
                Part p = sheet.Sign(face, "medical", 0.3f, 0.4f, 0.25f, 0x808080);
                N.Vector3[] at = p.Polygons[0].Points.Select(q => q * t.Size.ToVector3()).ToArray();
                float[] sides = Enumerable.Range(0, 4).Select(i => (at[(i + 1) % 4] - at[i]).Length()).Append((at[2] - at[0]).Length() / MathF.Sqrt(2)).ToArray();
                if (sides.Any(l => MathF.Abs(l - 0.25f) > 1e-4f) || face[1] != 'y' && p.Finish.Sign.Up != N.Vector3.UnitY) wrong.Add($"tier {tier} {face}: {string.Join(", ", sides.Select(l => $"{l:F3}"))} m");
            }
        }
        Check(wrong.Count == 0, $"a sign asked for at 25 cm is 25 cm square and upright on every side of every tier{Told(wrong)}");

        static string Told(List<string> wrong) => wrong.Count == 0 ? "" : $": {wrong.Count} wrong, {string.Join("; ", wrong.Distinct().Take(4))}";
    }

    /// <summary>Whether a flat convex face covers a point of its own plane (its edge counts).</summary>
    static bool Covers(Polygon face, N.Vector3 at)
    {
        N.Vector3[] p = face.Points;
        bool pos = false, neg = false;
        for (int i = 0; i < p.Length; i++)
        {
            float side = N.Vector3.Dot(N.Vector3.Cross(p[(i + 1) % p.Length] - p[i], at - p[i]), face.Normal);
            pos |= side > 1e-5f;
            neg |= side < -1e-5f;
        }
        return !(pos && neg);
    }
}
