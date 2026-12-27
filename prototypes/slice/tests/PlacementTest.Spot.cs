using System;
using System.Collections.Generic;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Terrain;
using Slice.Player;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The one placement query itself (<see cref="Surface.Placement.Spot"/>), judged as the spawns are: on a support with room; on a
/// support with none (another structure stands on it); in a world with no interest point (no collision anywhere); over a chunk
/// nobody has streamed, dug there.
/// </summary>
public partial class PlacementTest
{
    static readonly StuckShape Body = new(Survivor.Height, Survivor.Radius);

    /// <summary>A base standing on a floor at a point: a core at its middle, steel out to a square so many cells from it, nobody's.</summary>
    Vessel Slab(Vector3 foot, int half, string name)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = name, Mode = CoreMode.Base };
        var cells = new List<Int3>();
        for (int r = 0; r <= half; r++)
            for (int z = -r; z <= r; z++)
                for (int x = -r; x <= r; x++)
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) == r) cells.Add(new Int3(x, 0, z));
        cells.Sort((a, b) => (Math.Abs(a.X) + Math.Abs(a.Z)).CompareTo(Math.Abs(b.X) + Math.Abs(b.Z))); // each touching one placed before it
        foreach (Int3 c in cells)
        {
            PlaceError e = Building.Place(s, c, Building.Make(s, c == Int3.Zero ? cat.CoreType : cat.Type("steel")), Claim.None);
            if (e != PlaceError.None) Fail($"set-up: {name}'s block at {c} wasn't placed ({e})");
        }
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(Zone, s, (foot + Vector3.Up * (s.Grid.CellSize * 0.5f)).ToNumerics(), 0f);
        GD.Print($"  (set-up: {name}, {cells.Count} block(s) standing at {foot.X:F1}, {foot.Y:F2}, {foot.Z:F1})");
        return v;
    }

    /// <summary>Whether the floor just under a spot is a structure's own blocks.</summary>
    static bool On(Vessel v, Vector3 feet) => v.Structure.SolidAt(v.Body.InParentToLocal((feet + Vector3.Down * 0.15f).ToNumerics()) / v.Structure.Grid.CellSize);

    IEnumerable<int> Spots()
    {
        GD.Print("-- the placement query: on a support, on one with no room, with no interest point, over an unstreamed pit --");
        Vector3 site = Play.FlatSpot(G.Start, 50f, Rolled.Next(6), span: 10f);
        foreach (int x in StandAt(G, site + new Vector3(0f, 0f, -8f))) yield return x;
        Vector3 ground = Zone.Grounds.NaturalAt(site.X, site.Z);

        // On a support with room: a point on the ground beside a slab comes up onto the slab.
        Vessel slab = Slab(ground, 1, "Slab");
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Vector3 beside = Zone.Grounds.NaturalAt(site.X + 2.2f, site.Z) + Vector3.Up * 0.05f;
        Vector3 on = Zone.Placement.Spot(beside, slab, Body);
        Check(Fine(on, Body) && On(slab, on),
            $"on a support: the placement query's spot is clear of every shape, on the support's own top ({Judge(on, Body)}; {(On(slab, on) ? "on the slab" : "not on the slab")}, {on.DistanceTo(beside):F2} m from the point)");

        // On a support with no room: a post with another's block standing on it.
        Vector3 postFoot = Zone.Grounds.NaturalAt(site.X - 5f, site.Z);
        Vessel post = Post(postFoot, 1, "Covered post");
        Post(postFoot + Vector3.Up * post.Structure.Grid.CellSize, 1, "Block on the post");
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Vector3 top = postFoot + Vector3.Up * (post.Structure.Grid.CellSize + 0.05f);
        Vector3 off = Zone.Placement.Spot(top, post, Body);
        Check(Fine(off, Body) && !On(post, off),
            $"on a support with no room: the placement query's spot is clear of every shape, off the support, on what is under it ({Judge(off, Body)}; {(On(post, off) ? "on the post" : "off the post")}, {off.DistanceTo(top):F2} m from the point)");
    }

    IEnumerable<int> NoInterest()
    {
        GD.Print("-- a world with no interest point: no collision anywhere --");
        Vector3 site = Play.FlatSpot(G.Start, 90f, Rolled.Next(6), span: 10f);
        Vector3 ground = Zone.Grounds.NaturalAt(site.X, site.Z);
        // The sleeper stands on a slab of its own meanwhile: a base collides wherever it is.
        Vector3 standFoot = Zone.Grounds.NaturalAt(site.X, site.Z - 9f);
        Vessel stand = Slab(standFoot, 1, "Stand");
        foreach (int x in StandAt(G, site + new Vector3(0f, 0f, -12f))) yield return x;
        A.Body.PlaceOutside((standFoot + Vector3.Up * (stand.Structure.Grid.CellSize + 0.05f)).ToNumerics());
        Post(ground, 2, "Post where no one is");
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        Func<IReadOnlyList<TerrainStreamer.Interest>> was = Zone.Streamer.Interests;
        Zone.Streamer.Interests = () => Array.Empty<TerrainStreamer.Interest>();
        for (int i = 0; i < 1200 && (Zone.Streamer.CollidesAt(ground) || Zone.Streamer.CollidesAt(A.Body.WorldFeet)); i++) yield return 0;
        if (Zone.Streamer.CollidesAt(ground)) Fail("set-up: the ground still collides 20 s after the world's last interest point went");
        Vector3 inside = ground + Vector3.Up * 0.5f;
        Vector3 spot = Zone.Placement.Spot(inside, null, Body);
        Check(!Zone.Streamer.CollidesAt(spot) && Fine(spot, Body),
            $"with no interest point: the placement query's spot is clear of every shape, on what is under it ({Judge(spot, Body)}; {spot.DistanceTo(inside):F2} m from a point in a post, collision there {Zone.Streamer.CollidesAt(spot)})");
        Zone.Streamer.Interests = was;
        foreach (int x in StandAt(G, site + new Vector3(0f, 0f, -14f))) yield return x;
    }

    IEnumerable<int> Unstreamed()
    {
        GD.Print("-- over a chunk nobody has streamed, dug there --");
        Vector3 far = Play.FlatSpot(G.Start, 2500f, Rolled.Next(6), span: 8f);
        Vector3 ground = Zone.Grounds.NaturalAt(far.X, far.Z);
        for (float down = 0.5f; down <= 5.5f; down += 1f)
            Zone.Edits.Dig(TerrainDigging.Terrain.Int3.Floor((ground + Vector3.Down * down).ToNumerics()), 2f);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        var chunk = TerrainDigging.Terrain.ChunkStore.ChunkOf(TerrainDigging.Terrain.Int3.Floor((ground + Vector3.Down * 3f).ToNumerics()));
        if (Zone.Streamer.IsReady(chunk) || Zone.Streamer.CollidesAt(ground)) Fail($"set-up: the pit's chunk {chunk} 2.5 km off is streamed");
        // Its floor, by the density alone (the judge's own walk down the column): the point is set just over it.
        float floor = ground.Y;
        while (floor > ground.Y - 20f && SolidAt(new Vector3(ground.X, floor - 0.05f, ground.Z)) == null) floor -= 0.05f;
        Vector3 over = new(ground.X, floor + 0.3f, ground.Z);
        Vector3 spot = Zone.Placement.Spot(over, null, Body);
        Check(Fine(spot, Body) && spot.Y < ground.Y - 2f,
            $"over an unstreamed chunk with edits: the placement query's spot is clear of every shape, in the dug pit, not on the undug ground ({Judge(spot, Body)}; the floor {floor:F2}, the undug ground {ground.Y:F2}, streamed {Zone.Streamer.IsReady(chunk)})");
    }
}
