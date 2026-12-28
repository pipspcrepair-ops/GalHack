using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>How deep a hull lies in the land, by the short walk and by every corner of it (--part=walk).</summary>
public partial class WreckFallTest
{
    /// <summary>
    /// A stock Frigate laid at random over open land, cliffs, the edges of places and fresh craters, level and tumbled, from some metres in the ground to a dozen over it: the walk that asks only corners
    /// the ground can reach finds the very number the walk of every corner finds. And asked only how near it is, it says nothing further off than that, and the same number nearer.
    /// </summary>
    IEnumerable<int> Walk()
    {
        const int poses = 600;
        Random rng = Rolls.Of("poses of a hull over the land");
        Vector3 start = _game.Start;
        Structure plan = TestRows.Ours(Zone.Data.Blueprint("frigate.gbp"));
        Vessel v = Vessel.Spawn(Zone, plan, (Zone.Grounds.NaturalAt(start.X + 200f, start.Z) + Vector3.Up * 60f).ToNumerics(), 0f, landed: true);
        yield return 0;
        var places = Zone.Planet.Source.Stamps.ToList();
        var (was, way) = (v.Body.InParentPosition, v.Body.InParentRotation);
        foreach (string kind in new[] { "open land", "the steepest land", "the edges of places", "fresh craters" })
        {
            int done = 0, differ = 0, near = 0;
            string worst = "none";
            double quick = 0, whole = 0;
            Vector3 Anywhere()
            {
                float a = rng.NextSingle() * MathF.Tau, d = Mathf.Lerp(150f, 2500f, rng.NextSingle());
                return Zone.Grounds.NaturalAt(start.X + MathF.Cos(a) * d, start.Z + MathF.Sin(a) * d);
            }
            // Cliffs, where the world has any: the steepest of all those places.
            var steep = new List<(float Falls, Vector3 At)>();
            for (int i = 0; kind == "the steepest land" && i < 60000; i++)
            {
                if (i % 200 == 199) yield return 0;
                Vector3 p = Anywhere();
                steep.Add((MathF.Abs(Zone.Grounds.Natural(p.X + 2f, p.Z) - Zone.Grounds.Natural(p.X - 2f, p.Z)) + MathF.Abs(Zone.Grounds.Natural(p.X, p.Z + 2f) - Zone.Grounds.Natural(p.X, p.Z - 2f)), p));
            }
            steep.Sort((a, b) => b.Falls.CompareTo(a.Falls));
            if (steep.Count > 0) GD.Print($"  (the steepest land falls {steep[0].Falls:F1} m to {steep[poses - 1].Falls:F1} in 4 each way)");
            for (int i = 0; done < poses; i++)
            {
                if (i % 200 == 199) yield return 0;
                Vector3 at = steep.Count > 0 ? steep[done].At : Anywhere();
                if (kind == "the edges of places")
                {
                    if (places.Count == 0) break;
                    var p = places[rng.Next(places.Count)];
                    at = Zone.Grounds.NaturalAt(Mathf.Lerp(p.MinX - 15f, p.MaxX + 15f, rng.NextSingle()), Mathf.Lerp(p.MinZ - 15f, p.MaxZ + 15f, rng.NextSingle()));
                }
                if (kind == "fresh craters")
                    for (int k = 0; k < 4; k++) // STAGING: craters nobody shot
                        Zone.Edits.Blast(Zone.Grounds.NaturalAt(at.X + Mathf.Lerp(-9f, 9f, rng.NextSingle()), at.Z + Mathf.Lerp(-9f, 9f, rng.NextSingle())).ToNumerics(), Mathf.Lerp(2f, 6f, rng.NextSingle()));
                for (int turn = 0; turn < (kind == "fresh craters" ? 10 : 1); turn++, done++)
                {
                    bool level = turn % 2 == 0 && done % 2 == 0;
                    v.Body.InParentRotation = N.Quaternion.CreateFromYawPitchRoll(rng.NextSingle() * MathF.Tau, level ? 0f : rng.NextSingle() * MathF.Tau, level ? 0f : rng.NextSingle() * MathF.Tau);
                    v.Body.InParentPosition = (at + Vector3.Up * Mathf.Lerp(-3f, 12f, rng.NextSingle())).ToNumerics();
                    float within = rng.NextSingle();
                    long t = Stopwatch.GetTimestamp();
                    float deep = v.DepthBelow();
                    quick += Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    int ahead = 1;
                    float asked = v.DepthBelow(within, ref ahead);
                    t = Stopwatch.GetTimestamp();
                    float all = v.ShapeCorners().Max(w => Zone.Grounds.Top(w.X, w.Z, w.Y) - w.Y);
                    whole += Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    (v.Body.InParentPosition, v.Body.InParentRotation) = (was, way);
                    if (all >= -within) near++;
                    if (deep == all && (all >= -within ? asked == all : asked < -within)) continue;
                    differ++;
                    worst = $"at {at:F1}, {deep:F4} and {asked:F4} within {within:F2} for {all:F4}";
                }
            }
            string told = $"{done} poses of {v.ShapeCorners().Count()} corners, {near} of them in the ground or within a metre; {quick / Math.Max(1, done):F3} ms for {whole / Math.Max(1, done):F2} each; {differ} differ, the last {worst}";
            GD.Print($"  (over {kind}: {told})");
            if (kind == "the edges of places" && places.Count == 0) continue;
            Check(done >= poses && near > poses / 10 && differ == 0, $"over {kind} the walk of the corners the land can reach finds what the walk of all of them finds, to the last bit ({told})");
        }
        Zone.Remove(v);
        yield return 0;

        // And before those squares are read, the height all of it is taken to be well over.
        float over = 0f;
        for (int i = 0; i < 3000; i++)
        {
            if (i % 20 == 19) yield return 0;
            float a = rng.NextSingle() * MathF.Tau, d = Mathf.Lerp(150f, 6000f, MathF.Sqrt(rng.NextSingle()));
            Vector3 at = Zone.Grounds.NaturalAt(start.X + MathF.Cos(a) * d, start.Z + MathF.Sin(a) * d);
            if (i % 2 == 0 && MathF.Abs(Zone.Grounds.Natural(at.X + 4f, at.Z) - at.Y) + MathF.Abs(Zone.Grounds.Natural(at.X, at.Z + 4f) - at.Y) < 4f) continue;
            GalHack.Terrain.Ground ground = Zone.Grounds.Of(at);
            GalHack.Terrain.Ground.Bound high = ground.Over(at.X, at.Z, at.X, at.Z);
            over = MathF.Max(over, high.Most(0) - (ground.Rough(at.X, at.Z, at.X, at.Z) - GalHack.Terrain.Ground.BetweenPoints));
        }
        Check(over < GalHack.Terrain.Ground.BetweenPoints * 0.5f, $"no square of land stands anywhere near {GalHack.Terrain.Ground.BetweenPoints:F0} m over the points round it that are asked before it is read ({over:F1} m at the most)");
    }
}
