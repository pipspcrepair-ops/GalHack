using System;
using System.Collections.Generic;
using System.Diagnostics;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using TerrainDigging.Terrain;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// What the ground lookups on hot paths cost per call, before (the lookups the Ground service replaced, as they were, here only)
/// and after: printed, not judged (a slower hot path goes to the owner). Over the ground round the sleeper, dug in places, where
/// its collision stands (the old top was a ray against it).
/// </summary>
public partial class PlacementTest
{
    IEnumerable<int> Cost()
    {
        GD.Print("-- cost per call of the ground lookups on hot paths, before and after --");
        Vector3 site = Play.FlatSpot(G.Start, 30f, Rolled.Next(6), span: 10f);
        foreach (int x in StandAt(G, site)) yield return x;
        GalHack.Terrain.Ground ground = Zone.Planet.Terrain;
        ChunkStore store = ground.Store;
        Vector3 feet = A.Body.WorldFeet;
        // Some of it dug, as play leaves it.
        for (int i = 0; i < 6; i++)
        {
            Vector3 d = Zone.Grounds.NaturalAt(feet.X + 4f + i * 1.5f, feet.Z + 3f);
            Zone.Edits.Dig(Int3.Floor((d + Vector3.Down * 0.5f).ToNumerics()), 2f);
        }
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        var rng = new Random(Rolled.Next());
        var columns = new List<Vector2>();
        for (int i = 0; i < 400; i++) columns.Add(new Vector2(feet.X + (float)(rng.NextDouble() * 24 - 12), feet.Z + (float)(rng.NextDouble() * 24 - 12)));
        double w = ground.Width, hgt = ground.Height;
        var under = new Dictionary<Vector2, float>();
        foreach (Vector2 c in columns) under[c] = ground.Source.SurfaceHeight(Mathx.WrapX(c.X, w), Mathx.Wrap(c.Y, hgt));

        float OldNatural(float x, float z) => ground.Source.SurfaceHeight(Mathx.WrapX(x, w), Mathx.Wrap(z, hgt));
        float OldCollisionTop(float x, float z)
        {
            float natural = OldNatural(x, z);
            return Zone.Query.Ray(new Vector3(x, natural + 3f, z), new Vector3(x, natural - 3f, z), Mask.Ground, out QueryHit hit) ? hit.Point.Y : natural;
        }
        float OldDugTop(float x, float z)
        {
            float h = ground.Source.SurfaceHeight(x, z);
            Int3 c = ground.Canonical(new Int3((int)MathF.Floor(x), (int)MathF.Floor(h - 0.05f), (int)MathF.Floor(z)));
            bool Open(Int3 q) => store.IsRemoved(q) && !store.IsCovered(q);
            if (!Open(c)) c = new Int3(c.X, c.Y - 1, c.Z);
            if (!Open(c)) return h;
            while (c.Y > GalHack.Terrain.Ground.MinChunkY * GalHack.Terrain.Ground.S && Open(c)) c = new Int3(c.X, c.Y - 1, c.Z);
            return c.Y + 1;
        }
        float OldRideWalk(float x, float z, float from)
        {
            float y = from;
            for (int i = 0; i < 24 && store.SampleDensity(new N.Vector3(x, y, z)) > 0f; i++) y += 1f;
            float top = y;
            for (int i = 0; i < 80; i++)
            {
                float next = top - 0.5f;
                if (store.SampleDensity(new N.Vector3(x, next, z)) > 0f)
                {
                    float lo = next, hi = top;
                    for (int b = 0; b < 7; b++) { float mid = (lo + hi) * 0.5f; if (store.SampleDensity(new N.Vector3(x, mid, z)) > 0f) lo = mid; else hi = mid; }
                    return (lo + hi) * 0.5f;
                }
                top = next;
            }
            return from - 40f;
        }

        double Per(Func<Vector2, float> call)
        {
            float sink = 0f;
            foreach (Vector2 c in columns) sink += call(c); // warm: chunks made, caches filled
            var clock = Stopwatch.StartNew();
            for (int k = 0; k < 5; k++) foreach (Vector2 c in columns) sink += call(c);
            double us = clock.Elapsed.TotalMilliseconds * 1000.0 / (5 * columns.Count);
            return float.IsNaN(sink) ? -1 : us;
        }
        void Row(string what, string callers, Func<Vector2, float> before, Func<Vector2, float> after) =>
            GD.Print($"  cost: {what} ({callers}): {Per(before):F2} us a call before, {Per(after):F2} us after");

        float Over(Vector2 c) => under[c] + 2.4f;
        Row("the undug ground (GroundAt, GroundHeight -> Natural)", "per frame: the visor's marks, ambient exposure, the music; per tick: a vessel's height, a shot's sweep",
            c => OldNatural(c.X, c.Y), c => Zone.Grounds.Natural(c.X, c.Y));
        Row("the ground's top (GroundTop's ray -> Top)", "per frame: the build tool's ghost, 9 columns; per tick: sky traffic set down",
            c => OldCollisionTop(c.X, c.Y), c => Zone.Grounds.Top(c.X, c.Y));
        Row("the dug ground's top (GroundNow -> Top)", "per tick: a town person falling, the town's banks; per dig: the wildlife's ground",
            c => OldDugTop(c.X, c.Y), c => Zone.Grounds.Top(c.X, c.Y));
        Row("the bike's ride height, its ground part (its density walk -> Top)", "per tick per bike",
            c => OldRideWalk(c.X, c.Y, Over(c)), c => Zone.Grounds.Top(c.X, c.Y, Over(c)));
        Row("the density at a point (store -> Solid)", "per tick per body: the stuck guard",
            c => store.SampleDensity(new N.Vector3(c.X, under[c] - 0.3f, c.Y)), c => Zone.Grounds.Density(new Vector3(c.X, under[c] - 0.3f, c.Y)));
        Row("a cell's material (store -> Material)", "per tick: a mine's anchor; per dig: the tool",
            c => (float)store.MaterialAt(Int3.Floor(new N.Vector3(c.X, under[c] - 0.5f, c.Y))), c => (float)Zone.Grounds.Material(new Vector3(c.X, under[c] - 0.5f, c.Y)));
        var clock = Stopwatch.StartNew();
        int spots = 0;
        foreach (Vector2 c in columns.GetRange(0, 40)) { Zone.Placement.Spot(Zone.Grounds.NaturalAt(c.X, c.Y), null, Body); spots++; }
        GD.Print($"  cost: the placement query (spawns, drops, rescues; never per tick): {clock.Elapsed.TotalMilliseconds * 1000.0 / spots:F0} us a call");
    }
}
