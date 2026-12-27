using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Where things are set down (T2.3 slice 3a; ARCHITECTURE.md 6, Placement): every spawn, restore and fallback comes down clear of
/// every shape, on what is under it. A sleeper woken again where a block now stands in front of their pod; a container put back
/// where a block now stands; a bag let go far from anyone, with no collision under it, over a pit dug there. What blocks is
/// judged here on its own, from the shapes' own data: the ground's density (seed and every edit, straight from its store), every
/// structure's blocks and every standing place's blocks, never the streamed collision. Every situation is set up here.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlacementTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class PlacementTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game G => Play.Game;
    Sleeper A => G.Local;
    SurfaceZone Zone => G.Zone;

    /// <summary>A bag as it stands, for the judge: its sack's widest from its middle and its height.</summary>
    static readonly StuckShape BagShape = new(Lootables.BagHeight, Lootables.BagRadius);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(G);
        foreach (int x in Spawned()) yield return x;
        foreach (int x in Restored()) yield return x;
        foreach (int x in Fallback()) yield return x;
        foreach (int x in Spots()) yield return x;
        foreach (int x in Unstreamed()) yield return x;
        foreach (int x in Cost()) yield return x;
        foreach (int x in NoInterest()) yield return x;
        G.QueueFree();
        yield return 0;
    }

    // ---- The judge -------------------------------------------------------------------------------------------------------------

    /// <summary>What is solid at a point, by the shapes' own data, or null: the ground, a structure's blocks or a place's.</summary>
    string SolidAt(Vector3 p)
    {
        if (Zone.HasGround && Zone.Planet.Terrain.Store.SampleDensity(p.ToNumerics()) > 0f) return "the ground";
        foreach (Vessel v in Zone.Vessels)
            if (v.Structure.SolidAt(v.Body.InParentToLocal(p.ToNumerics()) / v.Structure.Grid.CellSize)) return v.Name;
        return G.Zone.Places.SolidAt(p) ? "a place's blocks" : null;
    }

    /// <summary>What a shape standing on its feet there is in (an upright capsule: its axis, and round it just inside its skin, from its foot to its head), or null when clear.</summary>
    string InShape(Vector3 feet, StuckShape shape)
    {
        float r = shape.Radius, h = MathF.Max(shape.Height, 2f * r);
        float Across(float up) => 0.95f * MathF.Sqrt(MathF.Max(0f, r * r - (r - up) * (r - up)));
        for (float y = 0.05f; y <= h - 0.05f + 1e-3f; y += 0.1f)
        {
            float a = y < r ? Across(y) : y > h - r ? Across(h - y) : 0.95f * r;
            foreach (Vector3 o in new[] { Vector3.Zero, new(a, 0f, 0f), new(-a, 0f, 0f), new(0f, 0f, a), new(0f, 0f, -a) })
                if (SolidAt(feet + o + Vector3.Up * y) is string what) return $"in {what} {y:F2} m over its foot";
        }
        return null;
    }

    /// <summary>Whether something solid lies just under the feet (within 0.15 m), so it rests there rather than hangs.</summary>
    bool Rests(Vector3 feet, StuckShape shape)
    {
        float r = shape.Radius * 0.6f;
        foreach (Vector3 o in new[] { Vector3.Zero, new(r, 0f, 0f), new(-r, 0f, 0f), new(0f, 0f, r), new(0f, 0f, -r) })
            if (SolidAt(feet + o + Vector3.Down * 0.15f) != null) return true;
        return false;
    }

    string Judge(Vector3 feet, StuckShape shape) =>
        $"at {feet.X:F1}, {feet.Y:F2}, {feet.Z:F1}: {InShape(feet, shape) ?? "clear"}, {(Rests(feet, shape) ? "resting" : "hanging")}";

    bool Fine(Vector3 feet, StuckShape shape) => InShape(feet, shape) == null && Rests(feet, shape);

    // ---- Set-ups -----------------------------------------------------------------------------------------------------------------

    /// <summary>A post, so many blocks high (a core, then steel), standing on a floor at a point (its foot there), turned to a heading: a base, nobody's.</summary>
    Vessel Post(Vector3 foot, int high, string name, float heading = 0f)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = name, Mode = CoreMode.Base };
        for (int y = 0; y < high; y++)
        {
            PlaceError e = Building.Place(s, new Int3(0, y, 0), Building.Make(s, y == 0 ? cat.CoreType : cat.Type("steel")), Claim.None);
            if (e != PlaceError.None) Fail($"set-up: {name}'s block {y} wasn't placed ({e})");
        }
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(Zone, s, (foot + Vector3.Up * (s.Grid.CellSize * 0.5f)).ToNumerics(), heading);
        GD.Print($"  (set-up: {name}, {high} block(s) of steel standing at {foot.X:F1}, {foot.Y:F2}, {foot.Z:F1})");
        return v;
    }

    /// <summary>A sleeper killed where they stand, the death met (a second at most).</summary>
    IEnumerable<int> Kill(Sleeper s)
    {
        s.Hurt(s.Suit.Sim.Data.Vitals.Health.Max * 3, DamageKind.Hit, null);
        for (int i = 0; i < 60 && !s.Down; i++) yield return 0;
        if (!s.Down) Fail($"set-up: {(s == A ? "A" : "a sleeper")} was hurt to death but the death was never met");
    }

    // ---- A spawn -----------------------------------------------------------------------------------------------------------------

    IEnumerable<int> Spawned()
    {
        GD.Print("-- spawn: a sleeper wakes again where a block now stands in front of their pod --");
        CryoPod pod = G.PodOf(A);
        // Against the pod's own space: its front cells are its way out, its own and empty (the cryopod owns the cell in front of it,
        // 20 Dec), so the nearest a block can stand is the next cell on, a second structure's (a pod's own refuses anything there).
        float cell = pod.Vessel.Structure.Grid.CellSize;
        Vector3 ahead = -pod.GlobalBasis.Z.Normalized();
        Post(pod.GlobalPosition + ahead * (2f * cell), 2, "Post before the pod", MathF.Atan2(ahead.X, ahead.Z)); // square to the pod, as a block in that cell stands
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        foreach (int x in Kill(A)) yield return x;
        bool woke = G.Respawn(A);
        Vector3 feet = A.Body.WorldFeet;
        Check(woke && Fine(feet, A.Body.Body.Shape),
            $"spawn: woken again outside their pod, the body comes down clear of every shape, on what is under it ({(woke ? Judge(feet, A.Body.Body.Shape) : "not woken")}; the pod's front {pod.Front.DistanceTo(feet):F2} m off)");
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8) is string shots)
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shots, "placement-wake.png"));
    }

    // ---- A restore ---------------------------------------------------------------------------------------------------------------

    IEnumerable<int> Restored()
    {
        GD.Print("-- restore: a container put back where a block now stands --");
        Vector3 site = Play.FlatSpot(G.Start, 40f, Rolled.Next(6), span: 6f);
        foreach (int x in StandAt(G, site + new Vector3(4f, 0f, 0f))) yield return x;
        Vector3 ground = Zone.Grounds.NaturalAt(site.X, site.Z);
        Post(ground, 1, "Block on the stored spot");
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        var held = new Bill();
        held.Add("iron-bar", 3);
        // As a fold's restore puts a container back: spilled at its stored place, with its claim (Spaceflight.Fold.Restore).
        Lootable bag = Zone.Loot.Spill(held, ground + Vector3.Up * 0.5f, Claim.None, null);
        Check(bag != null && Fine(bag.Position, BagShape),
            $"restore: a container put back where a block now stands comes down clear of every shape, on what is under it ({(bag == null ? "no bag" : Judge(bag.Position, BagShape))})");
    }

    // ---- A fallback --------------------------------------------------------------------------------------------------------------

    IEnumerable<int> Fallback()
    {
        GD.Print("-- fallback: a bag let go far from anyone, no collision under it, over a pit dug there --");
        Vector3 far = Play.FlatSpot(G.Start, 1500f, Rolled.Next(6), span: 8f);
        Vector3 ground = Zone.Grounds.NaturalAt(far.X, far.Z);
        for (float down = 0.5f; down <= 3.5f; down += 1f)
            Zone.Edits.Dig(TerrainDigging.Terrain.Int3.Floor((ground + Vector3.Down * down).ToNumerics()), 2f);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        if (Zone.Streamer.CollidesAt(ground)) Fail($"set-up: the ground 1.5 km off collides ({far.DistanceTo(A.Body.WorldFeet):F0} m from the sleeper)");
        var held = new Bill();
        held.Add("iron-bar", 2);
        Lootable bag = Zone.Loot.Spill(held, ground + Vector3.Up * 0.5f, Claim.None, null);
        Check(bag != null && Fine(bag.Position, BagShape),
            $"fallback: a bag let go with no collision under it, over a pit, comes down clear of every shape, on what is under it ({(bag == null ? "no bag" : Judge(bag.Position, BagShape))}; the undug ground {ground.Y:F2})");
    }
}
