using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>
/// The landing gear's leg (<see cref="LandingLeg"/>) at every length it stands at, on level ground and on slopes to every side: its sole lies on its ground under the block's middle, nothing of it goes
/// into the ground, into the hull over it or past its own footprint, and no limb goes through the housing or the shoe through another. Folded, the shoe shuts it from under.
/// </summary>
public partial class BuildTest
{
    /// <summary>One convex piece as it is drawn: its corners with points between them, its faces' planes, and what it moves with (null: the housing).</summary>
    sealed class LegPiece
    {
        public Limb? With;
        public N.Vector3[] Points;
        public N.Plane[] Planes;
        public N.Vector3 Min, Max;

        public LegPiece Moved(LandingLeg leg, in LegPose pose)
        {
            if (With is not { } limb) return this;
            N.Vector3 o = leg.Moved(limb, default, pose), x = leg.Moved(limb, N.Vector3.UnitX, pose) - o, y = leg.Moved(limb, N.Vector3.UnitY, pose) - o, z = leg.Moved(limb, N.Vector3.UnitZ, pose) - o;
            N.Vector3 Turn(N.Vector3 v) => x * v.X + y * v.Y + z * v.Z;
            return Made(With, Points.Select(p => Turn(p) + o).ToArray(), Planes.Select(p => { N.Vector3 n = Turn(p.Normal); return new N.Plane(n, p.D - N.Vector3.Dot(n, o)); }).ToArray());
        }

        public static LegPiece Made(Limb? with, N.Vector3[] points, N.Plane[] planes) => new() { With = with, Points = points, Planes = planes, Min = points.Aggregate(N.Vector3.Min), Max = points.Aggregate(N.Vector3.Max) };

        /// <summary>How deep another's points come into it, m.</summary>
        float Holds(LegPiece other)
        {
            float deepest = 0f;
            foreach (N.Vector3 p in other.Points)
            {
                float d = MathF.Min(Least(p - Min), Least(Max - p));
                foreach (N.Plane f in Planes) { if (d <= deepest) break; d = MathF.Min(d, -N.Plane.DotCoordinate(f, p)); }
                deepest = MathF.Max(deepest, d);
            }
            return deepest;
        }
        /// <summary>How high over a place of the underside it is first met going up, m; infinite where it isn't.</summary>
        public float Over(float x, float z)
        {
            float from = -1f, to = 2f;
            foreach (N.Plane f in Planes)
            {
                float at = f.Normal.X * x + f.Normal.Z * z + f.D;
                if (MathF.Abs(f.Normal.Y) < 1e-6f) { if (at > 0f) return float.PositiveInfinity; continue; }
                if (f.Normal.Y > 0f) to = MathF.Min(to, -at / f.Normal.Y); else from = MathF.Max(from, -at / f.Normal.Y);
            }
            return from < to ? from : float.PositiveInfinity;
        }
        static float Least(N.Vector3 v) => MathF.Min(v.X, MathF.Min(v.Y, v.Z));

        public float Cuts(LegPiece b) => N.Vector3.Min(Max, b.Max) is var hi && N.Vector3.Max(Min, b.Min) is var lo && Least(hi - lo) <= 0f ? 0f : MathF.Max(Holds(b), b.Holds(this));
    }

    void TestLegs()
    {
        const float Fine = 1e-3f;
        foreach (BlockType t in _cat.Types.Where(t => t?.Function == "gear"))
        {
            LandingLeg leg = LandingLeg.Of(t.Size.X, t.Size.Z);
            N.Vector3 size = t.Size.ToVector3();
            var pieces = new List<LegPiece>();
            foreach (Part p in t.Parts.Concat(t.Detail).SelectMany(p => p.Pieces ?? new List<Part> { p }))
            {
                N.Vector3[][] faces = p.Polygons.Select(q => q.Points.Select(v => (v + new N.Vector3(0, 0.5f, 0)) * size).ToArray()).ToArray();
                if (faces.Length < 4) continue; // (paint on a face)
                var points = faces.SelectMany(f => f.SelectMany((v, i) => Enumerable.Range(0, 6).Select(k => N.Vector3.Lerp(v, f[(i + 1) % f.Length], k / 6f)))).ToArray();
                var planes = p.Polygons.Select((q, i) => { N.Vector3 n = N.Vector3.Normalize(q.Normal / size); return new N.Plane(n, -N.Vector3.Dot(n, faces[i][0])); }).ToArray();
                // (A face that lies on another piece isn't drawn: there its own box shuts it.)
                N.Vector3 lo = points.Aggregate(N.Vector3.Min), hi = points.Aggregate(N.Vector3.Max);
                planes = planes.Concat(new[] { new N.Plane(1, 0, 0, -hi.X), new N.Plane(0, 1, 0, -hi.Y), new N.Plane(0, 0, 1, -hi.Z), new N.Plane(-1, 0, 0, lo.X), new N.Plane(0, -1, 0, lo.Y), new N.Plane(0, 0, -1, lo.Z) }).ToArray();
                pieces.Add(LegPiece.Made(p.Motion is { Kind: MotionKind.Leg } m ? (Limb)(int)m.Phase : null, points, planes));
            }
            LegPiece[] house = pieces.Where(p => p.With == null).ToArray(), limbs = pieces.Where(p => p.With != null).ToArray();
            Check(Enum.GetValues<Limb>().All(l => limbs.Any(p => p.With == l)) && house.Length > 0, $"{t.Id} is drawn with a housing and all six limbs of a leg ({house.Length} and {limbs.Length} pieces)");

            // The hip's pin holds the thigh, the ram hangs by its upper end from the plate, and they are joined there folded: only what they go into past that is a cut.
            (float Deep, string Where) through = (0f, "nowhere"), low = (0f, "nowhere"), off = (0f, "nowhere"), past = (0f, "nowhere");
            void Worst(ref (float Deep, string Where) worst, float deep, string where) { if (deep > worst.Deep) worst = (deep, where); }
            var joined = new HashSet<(int, int)>();
            for (int i = 0; i < limbs.Length; i++)
                for (int k = 0; k < house.Length; k++)
                    if (limbs[i].With is Limb.Thigh or Limb.Barrel && limbs[i].Cuts(house[k]) > Fine) joined.Add((i, k));
            // Folded, the shoe is the lid (the owner's pick): from under, nowhere is a way up into the housing wider than the room its shoe moves in.
            float gap = 0f, most = 0f, atX = 0f, atZ = 0f;
            for (float x = -size.X / 2 + 0.15f; x < size.X / 2 - 0.15f; x += 0.02f, gap = 0f)
                for (float z = -size.Z / 2 + 0.05f; z < size.Z / 2 - 0.05f; z += 0.005f)
                {
                    gap = pieces.Any(p => p.Over(x, z) < 0.13f) ? 0f : gap + 0.005f;
                    if (gap > most) (most, atX, atZ) = (gap, x, z);
                }
            Check(most <= 0.06f, $"{t.Id} is shut from under while its leg is folded: the widest gap is {most * 100f:F1} cm (at {atX:F2}, {atZ:F2})");
            const int Steps = 70;
            for (int step = 0; step <= Steps; step++)
                foreach (var (steep, ways) in new[] { (0f, 1), (8f, 4), (15f, 8), (40f, 4) })
                    for (int way = 0; way < ways; way++)
                    {
                        float reach = (leg.Reach + leg.Settles) * step / Steps, a = float.DegreesToRadians(steep), w = MathF.Tau * way / ways;
                        var up = new N.Vector3(MathF.Sin(a) * MathF.Sin(w), MathF.Cos(a), MathF.Sin(a) * MathF.Cos(w));
                        string at = $"{reach:F2} m out, {steep:F0} degrees to {way * 360 / ways}";
                        LegPose pose = leg.At(reach, up);
                        N.Vector3 faces = leg.ShoeUp(reach, up), foot = new(0, -reach, 0);
                        LegPiece[] now = limbs.Select(p => p.Moved(leg, pose)).ToArray();
                        Worst(ref off, MathF.Abs(now.Where(p => p.With == Limb.Shoe).Min(p => p.Points.Min(v => N.Vector3.Dot(v - foot, faces)))), at);
                        for (int i = 0; i < now.Length; i++)
                        {
                            LegPiece p = now[i];
                            Worst(ref low, -p.Points.Min(v => N.Vector3.Dot(v - foot, faces)), $"{p.With} {at}");
                            Worst(ref past, MathF.Max(p.Max.Y - 1f, MathF.Max(MathF.Max(p.Max.X, -p.Min.X) - size.X / 2, MathF.Max(p.Max.Z, -p.Min.Z) - size.Z / 2)), $"{p.With} {at}");
                            for (int k = 0; k < house.Length; k++)
                                if (!joined.Contains((i, k))) Worst(ref through, p.Cuts(house[k]), $"{p.With} into the housing's piece {k}, {at}");
                            if (p.With == Limb.Shoe) foreach (LegPiece q in now) if (q.With is Limb.Thigh or Limb.Shin or Limb.Barrel or Limb.Rod) Worst(ref through, p.Cuts(q), $"the shoe into the {q.With}, {at}");
                        }
                    }
            string Said((float Deep, string Where) w) => $"{w.Deep * 1000f:F1} mm: {w.Where}";
            Check(off.Deep <= Fine, $"{t.Id}'s sole lies on its ground, straight under the block's middle, at every length and on every slope ({Said(off)})");
            Check(low.Deep <= Fine, $"and nothing of its leg is in the ground ({Said(low)})");
            Check(past.Deep <= Fine, $"nor in the hull over it, nor past the block's own footprint ({Said(past)})");
            Check(through.Deep <= 1.5f * Fine, $"nor through its housing, nor its shoe through another limb ({Said(through)}; {joined.Count} joints left out)");
        }
    }
}
