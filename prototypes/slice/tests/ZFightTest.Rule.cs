using System;
using System.Collections.Generic;
using GalHack.Deco;
using GalHack.Geometry;
using NV3 = System.Numerics.Vector3;
using NV4 = System.Numerics.Vector4;
using Matrix = System.Numerics.Matrix4x4;

namespace Slice.Tests;

/// <summary>
/// The rule against z-fighting on cases set up directly, each one the check or the cut once got wrong, set down at random
/// out in a place (engine-free, so the cases run as well against any version of <see cref="Coplanar"/>): a long strip's
/// cut, a fleck clear of a floor, a dented panel leant across a face, two faces either side of a cell's face, and a leaf's
/// card from behind. Where the check itself was blind, the case asks that it sees the fight first.
/// </summary>
static class CoplanarCases
{
    static readonly Coplanar.Depth Float = new(true, 0.05f);

    /// <summary>Each case's text and whether it holds.</summary>
    public static IEnumerable<(string Name, bool Ok)> Run(Random rng)
    {
        // Somewhere out in a place, up to 300 m from its origin, in the middle of a 2 m cell.
        Matrix Anywhere() => Matrix.CreateTranslation(2f * rng.Next(-150, 150) + 1f, 2f * rng.Next(-15, 15) + 1f, 2f * rng.Next(-150, 150) + 1f);

        // A coach's window strip runs its whole side, 15 m, and an end door's panel lies flush on its end: the strip loses
        // the panel's area and nothing of it is left under the panel (the cut was millimetres off along a long thin face).
        Matrix at = Matrix.CreateTranslation(0f, 0f, 2f * rng.Next(-5, 5));
        var faces = new List<Coplanar.Face>();
        Quad(faces, at, new NV3(0, 1.6f, -7.45f), new NV3(0, 1.75f, 7.45f), NV3.UnitX, 1);
        Quad(faces, at, new NV3(0, 1.0f, 6.55f), new NV3(0, 2.95f, 7.25f), NV3.UnitX, 2);
        yield return ("a 15 m strip flush with a door panel is cut cleanly round it: no sliver of it left under the panel", Fighting(CutOf(faces)) == 0);

        // A flake of plaster lies 7 mm over a floor 10 m out, leant a twentieth of a degree: two things, the floor whole
        // under it (its plane, measured from the origin along its own leant facing, came out level with the floor's, and
        // the cut holed the floor).
        float out_ = 8f + (float)rng.NextDouble() * 4f;
        at = Matrix.CreateTranslation(out_, 12f, 2f * rng.Next(-10, 10) + 0.3f);
        faces.Clear();
        Quad(faces, at, new NV3(0, 0, 0), new NV3(1, 0, 1), NV3.UnitY, 1);
        NV3 flake = new(0.5f, 0.007f, 0.5f);
        var lean = Matrix.CreateTranslation(-flake) * Matrix.CreateRotationZ(MathF.Asin(0.007f / (out_ + flake.X))) * Matrix.CreateTranslation(flake);
        faces.Add(Face(lean * at, new NV3(0.3f, 0.007f, 0.3f), new NV3(0.7f, 0.007f, 0.5f), new NV3(0.4f, 0.007f, 0.7f), NV3.UnitY, 2));
        yield return ("a flake of plaster 7 mm over a floor, leant a hair, leaves the floor whole: nothing is cut out of it", Coplanar.Cut(faces, Parts(faces.Count)).Count == 0);

        // A dented panel leans 0.9 degrees across a crate's side, crossing it in the middle: the side is cut under it (faces
        // leant a little to each other were sorted by their facings, rounded, into two lots never tried together).
        at = Anywhere();
        faces.Clear();
        Quad(faces, at, new NV3(0, 0, -0.45f), new NV3(0, 0.9f, 0.45f), NV3.UnitX, 1);
        var dent = Matrix.CreateTranslation(0, -0.45f, 0) * Matrix.CreateRotationZ(0.015f) * Matrix.CreateTranslation(0, 0.45f, 0);
        Quad(faces, dent * at, new NV3(0, 0.2f, -0.2f), new NV3(0, 0.7f, 0.2f), NV3.UnitX, 2);
        yield return ("a dented panel leant across a crate's side is seen fighting it, and cut into it: none left", Fighting(faces) > 0 && Fighting(CutOf(faces)) == 0);

        // A curtain hangs a millimetre in front of a panel, exactly where one 2 m cell meets the next: the panel is cut
        // under it (their boxes met no cell in common, so they were never tried).
        at = Matrix.CreateTranslation(2f * rng.Next(-150, 150) + (float)rng.NextDouble(), 2f * rng.Next(-15, 15) + (float)rng.NextDouble(), 2f * rng.Next(-150, 150));
        faces.Clear();
        Quad(faces, at, new NV3(-0.4f, 0, 0.0004f), new NV3(0.4f, 1.2f, 0.0004f), NV3.UnitZ, 1);
        Quad(faces, at, new NV3(-0.3f, 0.1f, -0.0007f), new NV3(0.3f, 1.1f, -0.0007f), NV3.UnitZ, 2);
        yield return ("a panel a millimetre behind a curtain across a cell's face is seen fighting it, and cut under it: none left", Fighting(faces) > 0 && Fighting(CutOf(faces)) == 0);

        // A leaf (a card drawn from both sides) lies a millimetre off the inside of a cabinet's back: its back, facing the
        // same way as the back's inside, is cut into it like its front would be (a leaf went to the cut from one side only).
        var mesh = new DecoMeshData();
        NV3 l0 = new(-0.2f, 0.3f, 0.239f), l1 = new(0.2f, 0.3f, 0.239f), l2 = new(0.2f, 0.7f, 0.239f), l3 = new(-0.2f, 0.7f, 0.239f);
        NV3 b0 = new(-0.48f, 0.06f, 0.24f), b1 = new(0.48f, 0.06f, 0.24f), b2 = new(0.48f, 1.92f, 0.24f), b3 = new(-0.48f, 1.92f, 0.24f);
        var wood = new DecoRgb(0.4f, 0.3f, 0.2f);
        mesh.AddTriangle(DecoSurface.Matte, b0, b2, b1, wood); // the back's inside, facing in (-Z)
        mesh.AddTriangle(DecoSurface.Matte, b0, b3, b2, wood);
        var leaf = new DecoRgb(0.2f, 0.5f, 0.1f);
        mesh.AddTriangle(DecoSurface.Leaf, l0, l1, l2, leaf); // the leaf's front faces out (+Z)
        mesh.AddTriangle(DecoSurface.Leaf, l0, l2, l3, leaf);
        DecoCut.Apply(mesh, floor: false);
        at = Anywhere();
        faces.Clear();
        for (int s = 0; s < mesh.Surfaces.Length; s++)
        {
            DecoSurfaceData d = mesh.Surfaces[s];
            for (int t = 0; t + 2 < d.Positions.Count; t += 3)
            {
                NV3 front = d.Normals[t] + d.Normals[t + 1] + d.Normals[t + 2];
                faces.Add(Face(at, d.Positions[t], d.Positions[t + 1], d.Positions[t + 2], front, Coplanar.Look(s, d.Colors[t])));
                if ((DecoSurface)s == DecoSurface.Leaf) faces.Add(Face(at, d.Positions[t], d.Positions[t + 1], d.Positions[t + 2], -front, Coplanar.Look(s, d.Colors[t])));
            }
        }
        yield return ("a leaf a millimetre off a cabinet's back, seen from behind, is cut into it: no two faces fight", Fighting(faces) == 0);
    }

    static Coplanar.Face Face(Matrix at, NV3 a, NV3 b, NV3 c, NV3 front, int look) =>
        new(NV3.Transform(a, at), NV3.Transform(b, at), NV3.Transform(c, at), NV3.TransformNormal(front, at), look, look);

    /// <summary>A rectangle from one corner to the other, flat across one axis, as two triangles of one look facing <paramref name="front"/>.</summary>
    static void Quad(List<Coplanar.Face> into, Matrix at, NV3 lo, NV3 hi, NV3 front, int look)
    {
        NV3 a = lo, c = hi, b, d;
        if (front.X != 0) { b = new NV3(lo.X, hi.Y, lo.Z); d = new NV3(lo.X, lo.Y, hi.Z); }
        else if (front.Y != 0) { b = new NV3(hi.X, lo.Y, lo.Z); d = new NV3(lo.X, lo.Y, hi.Z); }
        else { b = new NV3(hi.X, lo.Y, lo.Z); d = new NV3(lo.X, hi.Y, lo.Z); }
        into.Add(Face(at, a, b, c, front, look));
        into.Add(Face(at, a, c, d, front, look));
    }

    static int[] Parts(int n)
    {
        var part = new int[n];
        for (int i = 0; i < n; i++) part[i] = i;
        return part;
    }

    /// <summary>The faces as drawn once the cut is made: each cut one as what is left of it.</summary>
    static List<Coplanar.Face> CutOf(List<Coplanar.Face> faces)
    {
        Dictionary<int, List<Coplanar.Piece>> cuts = Coplanar.Cut(faces, Parts(faces.Count));
        var drawn = new List<Coplanar.Face>();
        for (int i = 0; i < faces.Count; i++)
        {
            Coplanar.Face f = faces[i];
            if (!cuts.TryGetValue(i, out List<Coplanar.Piece> pieces)) { drawn.Add(f); continue; }
            NV3 W(NV3 w) => f.A * w.X + f.B * w.Y + f.C * w.Z;
            foreach (Coplanar.Piece p in pieces) drawn.Add(f with { A = W(p.A), B = W(p.B), C = W(p.C) });
        }
        return drawn;
    }

    static int Fighting(List<Coplanar.Face> faces) => Coplanar.Fighting(faces, _ => Coplanar.Reach.Deco, Float).Count;
}
