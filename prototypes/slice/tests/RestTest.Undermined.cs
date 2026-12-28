using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>A long wreck asleep across a hollow, one end's ground dug away far from its middle.</summary>
public partial class RestTest
{
    /// <summary>The girder's cells either way of its middle; a bite's radius, and how far from the middle one wakes nothing by the middle alone: its reach, the metre an edit adds, the two that are looked round.</summary>
    const int HalfLong = 14;
    const float Bite = 3.5f, Past = Bite + 1f + 2f;

    /// <summary>
    /// A girder of plated iron, 29 m long and out of hull points, lies asleep on the ground across a hollow, on its two ends. A sleeper digs beside one end for ten
    /// seconds and takes nothing it lies on: how long that keeps it awake is printed. Then that end's ground is dug away, all of it further from the girder's middle
    /// than a dig wakes by itself: it wakes at once and comes down.
    /// </summary>
    IEnumerable<int> Undermined()
    {
        GD.Print("== Undermined ==");
        Vector3 at = Play.FlatSpot(Play.Game.Survivor.WorldFeet, 90f, span: 30f);
        GD.Print($"  (set-up: at {at}, {Playthrough.Clearing(Zone, at, 34f)} trees and boulders felled round it)");
        // STAGING: the hollow, before anything lies there.
        for (int x = -5; x <= 5; x += 2) Zone.Edits.Blast(Zone.Grounds.NaturalAt(at.X + x, at.Z).ToNumerics(), 4f);
        Play.Game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X, at.Z + 14f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        for (int i = 0; i < Ticks(30f) && !Zone.Streamer.CollisionAround(at, 1); i++) yield return 0;

        BlockType plate = Zone.Data.Catalogue.Type("iron-plated");
        var girder = new Structure(Zone.Data.Catalogue) { Name = "Girder" };
        for (int x = -HalfLong; x <= HalfLong; x++) for (int y = 0; y < 2; y++) for (int z = -1; z <= 1; z++)
                    if ((x, y, z) != (0, 1, 0)) girder.Set(new Int3(x, y, z), Building.Make(girder, plate));
        girder.Set(new Int3(0, 1, 0), Building.Make(girder, Zone.Data.Catalogue.Type("core")));
        float cell = girder.Grid.CellSize, top = float.NegativeInfinity;
        for (int x = -HalfLong; x <= HalfLong; x++) for (int z = -2; z <= 2; z++) top = MathF.Max(top, Zone.Grounds.Face(at.X + x * cell, at.Z + z * cell));
        Vessel v = Vessel.Spawn(Zone, girder, new Vector3(at.X, top + cell * 0.5f + 0.1f, at.Z).ToNumerics(), 0f, landed: false);
        Zone.Physics.MakeWreck(v.Body);
        while (v.PendingShapes > 0) yield return 0;
        var hull = new Thing { Name = "a girder across a hollow", Body = v.Body, Node = ((FreeBinding)v.Binding).Rigid };
        All.Add(hull);
        var one = new List<Thing> { hull };
        int rest = -1;
        foreach (int x in UntilAsleep(one, 30f, i => rest = i)) yield return x;

        // What it lies on now: the ground's own faces under its underside.
        Vector3 Under(float x, float z) => hull.Node.GlobalTransform * new Vector3(x * cell, -0.5f * cell, z * cell);
        float Over(int x) => Enumerable.Range(-1, 3).Min(z => Under(x, z) is var p ? p.Y - Zone.Grounds.Face(p.X, p.Z) : 0f);
        float left = Enumerable.Range(-HalfLong, 5).Min(Over), right = Enumerable.Range(HalfLong - 4, 5).Min(Over), middle = Enumerable.Range(-7, 15).Min(Over);
        if (rest < 0 || left > 0.1f || right > 0.1f || middle < 0.3f)
            throw new InvalidOperationException($"SET-UP MISS: the girder doesn't lie on its two ends alone: asleep {Seconds(rest)}, its ends {left:F2} and {right:F2} m over the ground, its middle {middle:F2}");
        foreach (int x in Seen("before-its-end-goes", at)) yield return x;

        // A sleeper digging beside its far end, a bite every half second.
        hull.Start();
        int awake = 0;
        for (int t = 0; t < Ticks(10f); t++)
        {
            if (t % 30 == 0)
            {
                Vector3 bite = Zone.Grounds.NaturalAt(at.X + HalfLong - 4f + t / 30 % 5, at.Z + 1.5f * cell + 2.4f + t / 150 * 0.4f);
                Zone.Edits.Dig(new TerrainDigging.Terrain.Int3(Mathf.FloorToInt(bite.X), Mathf.FloorToInt(bite.Y - 0.5f), Mathf.FloorToInt(bite.Z)), 1.6f);
            }
            yield return 0;
            if (!hull.Node.Sleeping) awake++;
        }
        GD.Print($"  (dug beside for ten seconds, a bite every half second, none under it: awake for {awake} of {Ticks(10f)} ticks, moved {hull.Moved * 100f:F1} cm)");
        foreach (int x in UntilAsleep(one, 20f, i => rest = i)) yield return x;
        if (rest < 0) throw new InvalidOperationException("SET-UP MISS: the girder didn't come to rest again after the dig beside it");

        // That end's ground, from past its tip in to as near its middle as a dig wakes nothing by that alone.
        Vector3 tip = Under(HalfLong, 0f), mid = hull.Body.WorldCenterOfMass.ToGodot(), from = hull.At;
        float near = float.MaxValue;
        int dug = 0;
        for (float x = HalfLong + 2f; x >= HalfLong - 4f; x -= 2f)
        {
            Vector3 p = Under(x / cell, 0f);
            near = MathF.Min(near, MathF.Min(new Vector2(p.X - mid.X, p.Z - mid.Z).Length(), new Vector2(p.X - from.X, p.Z - from.Z).Length()));
            dug += Zone.Edits.Blast(p.ToNumerics(), Bite).Removed.Count;
        }
        if (near <= Past) throw new InvalidOperationException($"SET-UP MISS: dug {near:F1} m from the girder's middle, which wakes it by that alone (within {Past:F1} m)");
        float gone = Enumerable.Range(HalfLong - 4, 5).Min(Over);
        var first = new int[1];
        foreach (int x in FirstAwake(one, Ticks(6f), first)) yield return x;
        float fell = tip.Y - Under(HalfLong, 0f).Y;
        foreach (int x in Seen("its-end-undermined", at)) yield return x;
        Check(first[0] is 1 or 2, $"a wreck 29 m long, asleep on its two ends across a hollow, wakes at once when the ground under one end is dug away, {near:F1} m and more from its middle ({dug} cells; awake from step {first[0]})");
        Check(gone > 0.5f && fell > 0.3f, $"and that end comes down ({fell:F2} m; {gone:F1} m of air was under it, {Enumerable.Range(HalfLong - 4, 5).Min(Over):F2} m now)");
        Clear(one);
        yield return 0;
    }

    /// <summary>With --shots: the girder's end from the side, far enough off to have the ground under it in the picture.</summary>
    IEnumerable<int> Seen(string name, Vector3 at)
    {
        if (Shots == null || DisplayServer.GetName() == "headless") yield break;
        Vector3 stood = Play.Game.Survivor.WorldFeet, end = new(at.X + HalfLong - 4f, 0f, at.Z);
        end.Y = Zone.Grounds.Natural(end.X, end.Z);
        Play.Game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(end.X, end.Z + 18f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(10)) yield return x;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        foreach (int x in Play.Drive.LookAt(end, 30)) yield return x;
        for (int i = 0; i < 4; i++) yield return 0;
        GetViewport().GetTexture().GetImage().SavePng($"{Shots}/{World.Kind}-{name}.png");
        GD.Print($"  picture: {Shots}/{World.Kind}-{name}.png");
        Play.Game.Survivor.PlaceOutside((stood + Vector3.Up * 0.02f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(10)) yield return x;
    }
}
