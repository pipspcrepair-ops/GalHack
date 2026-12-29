using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using static GalHack.Testing.Checks;
using V = Godot.Vector3;

namespace BlockBuilding;

public partial class BuildTest
{
    /// <summary>
    /// What a device is lit by: every face of its mesh faces the way it truly lies as built, however its block's box is stretched over its cells (a
    /// door is five across and one deep): a flat one to a degree, a round one's corners, shaded into each other, on the whole within a coarse round's step.
    /// </summary>
    void TestNormals()
    {
        const float Flat = 1f, Round = 26f;
        var flat = new List<(float Off, string Look)>();
        var round = new List<(float Off, string Look)>();
        int looks = 0, stretched = 0, faces = 0, rounds = 0;
        foreach (BlockType t in _cat.Types.Where(t => t is { IsArmor: false } && t.Parts != null))
            for (int style = 0; style < t.StyleCount; style++)
            {
                var s = new Structure(_cat);
                DeviceLook look = ChunkMesher.BuildSingle(s, Building.Make(s, t, rot: 5, style: style)).Devices.FirstOrDefault().Item1;
                if (look.Type == null) continue;
                looks++;
                if (t.Size.X != t.Size.Y || t.Size.Y != t.Size.Z) stretched++;
                float offFlat = 0f, offRound = 0f;
                // A round part's small face can be shaded all one way, off its own plane by its share of the round, and so read as a flat one: as many as its look has.
                BlockType built = t.Styles?[style] ?? t;
                var size = built.Size.ToVector3();
                int even = built.Parts.Concat(built.Detail).SelectMany(p => p.Polygons).Count(p => p.Normals is { } n && n.All(x => (x - n[0]).Length() < 1e-4f) && Off(n[0] / size, Plane(p.Points.Select(x => x * size).ToArray())) > Flat), leant = 0;
                DeviceMesh.Faces drawn = ChunkMesher.Draw(look);
                foreach (MeshBuffers m in new[] { drawn.Still, drawn.Glass, drawn.Own, drawn.Own?.Panes })
                {
                    if (m == null) continue;
                    // A polygon's triangles fan out from its first corner.
                    foreach (var fan in Enumerable.Range(0, m.Indices.Count / 3).GroupBy(i => m.Indices[i * 3]))
                    {
                        V true_ = V.Zero;
                        var at = new HashSet<int>();
                        foreach (int i in fan)
                        {
                            int a = m.Indices[i * 3], b = m.Indices[i * 3 + 1], c = m.Indices[i * 3 + 2];
                            true_ += (m.Vertices[c] - m.Vertices[a]).Cross(m.Vertices[b] - m.Vertices[a]); // (wound clockwise, seen from in front)
                            at.UnionWith(new[] { a, b, c });
                        }
                        if (true_.Length() < 2e-4f) continue; // (a sliver under a square centimetre)
                        V mean = at.Aggregate(V.Zero, (sum, i) => sum + m.Normals[i]), first = m.Normals[at.First()];
                        float off = Godot.Mathf.RadToDeg(mean.AngleTo(true_));
                        faces++;
                        if (at.All(i => m.Normals[i].IsEqualApprox(first))) { if (off <= Flat || off <= Round && ++leant <= even) continue; offFlat = MathF.Max(offFlat, off); }
                        else { offRound = MathF.Max(offRound, off); rounds++; }
                    }
                }
                if (offFlat > Flat) flat.Add((offFlat, Named(t.Styles?[style] ?? t)));
                if (offRound > Round) round.Add((offRound, Named(t.Styles?[style] ?? t)));
            }
        static System.Numerics.Vector3 Plane(System.Numerics.Vector3[] q) => Enumerable.Range(1, q.Length - 2).Aggregate(System.Numerics.Vector3.Zero, (sum, i) => sum + System.Numerics.Vector3.Cross(q[i] - q[0], q[i + 1] - q[0]));
        static float Off(System.Numerics.Vector3 a, System.Numerics.Vector3 b) => MathF.Acos(Math.Clamp(MathF.Abs(System.Numerics.Vector3.Dot(System.Numerics.Vector3.Normalize(a), System.Numerics.Vector3.Normalize(b))), 0f, 1f)) * 180f / MathF.PI;
        static string Worst(List<(float Off, string Look)> of) => $"{of.Count} looks don't{(of.Count == 0 ? "" : $", worst {string.Join(", ", of.OrderByDescending(x => x.Off).Take(5).Select(x => $"{x.Look} {x.Off:F0}°"))}")}";
        Check(stretched > 100 && faces - rounds > 10000 && flat.Count == 0, $"every flat face of a device is lit the way it truly lies, on a stretched box too ({faces - rounds} faces of {looks} looks, {stretched} stretched; {Worst(flat)})");
        Check(rounds > 10000 && round.Count == 0, $"and every round part's, the way its true form does ({rounds} faces; {Worst(round)})");
    }
}
