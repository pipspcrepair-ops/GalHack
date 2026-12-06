using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>WorldQuery itself: a look from inside a cabin, and what a query through it costs against the direct call it replaced.</summary>
public partial class QueryTest
{
    /// <summary>
    /// Seated in the Skiff: a look from inside its cabin, through the zone's WorldQuery, meets the cabin's own walls and floor as
    /// a ray in the cabin's own space does (the cabin's world, structure-local), and never the Skiff's hull in the zone beyond.
    /// Then the cost.
    /// </summary>
    IEnumerable<int> AboardChecks()
    {
        Vessel ship = _game.Survivor.Aboard;
        if (!Check(ship?.Cabin != null, $"aboard the Skiff, in its cabin world ({ship?.Name})")) yield break;
        SurfaceZone zone = _game.Zone;
        Transform3D frame = GodotMath.TransformOf(ship.Body);
        var from = new Aboard(ship.Cabin, frame, ship.Binding.Collider.GetRid());
        Vector3 eye = _game.Survivor.WorldEye();
        int met = 0, same = 0, open = 0, tried = 0;
        var said = new List<string>();
        foreach (Vector3 local in new[] { Vector3.Down, Vector3.Up, Vector3.Forward, Vector3.Back, Vector3.Left, Vector3.Right })
        {
            Vector3 dir = (frame.Basis * local).Normalized();
            tried++;
            bool hit = zone.Query.Look(eye, dir, 12f, Mask.Solid, out QueryHit q, from);
            // The cabin's own space, asked directly (the test's own probe): structure-local, on its one layer.
            Transform3D toLocal = frame.AffineInverse();
            var probe = PhysicsRayQueryParameters3D.Create(toLocal * eye, toLocal * (eye + dir * 12f), Layers.Interior);
            var own = ship.Cabin.FindWorld3D().DirectSpaceState.IntersectRay(probe);
            float ownAt = own.Count > 0 ? (toLocal * eye).DistanceTo((Vector3)own["position"]) : float.NaN;
            if (hit && q.Cabin == ship.Cabin) met++;
            if (hit && own.Count > 0 && MathF.Abs(q.Distance - ownAt) < 0.01f) same++;
            if (own.Count == 0) open++; // (out through the cockpit's opening: the look goes on into the world, as it should)
            said.Add($"{local}: {(hit ? $"{(q.Cabin == ship.Cabin ? "cabin" : "world")} at {q.Distance:F2}" : "nothing")}, its own space {ownAt:F2}");
        }
        Check(met >= 2 && met == same && met + open == tried, $"a look from inside the cabin meets its own walls and floor where its own space does, at the same distance ({met} of {tried} in the cabin, {same} at the same distance, {open} out through an opening: {string.Join("; ", said)})");
        bool looked = zone.Look(eye, (frame.Basis * Vector3.Down).Normalized(), 12f, Mask.Solid, out LookHit look, ship);
        Check(looked && look.Vessel == ship, $"and the zone's look from the sleeper's eye down to the cabin's floor names the Skiff's block it met ({(looked ? $"{look.Vessel?.Name} {look.Cell} at {look.Distance:F2} m" : "it met nothing")})");
        foreach (int x in Cost()) yield return x;
    }

    /// <summary>
    /// The two hot paths, through WorldQuery against the direct calls they replaced, here on this world in the same frame: the shot's
    /// ray (the RayCast3D node ArmsHost kept, on what stops a shot) and wildlife's sight ray (a new parameters object a ray, on World
    /// and Hull). Each 4,000 times between the eye and points round it; time and the managed bytes each call allocated.
    /// </summary>
    IEnumerable<int> Cost()
    {
        yield return 0;
        const int Rays = 4000;
        SurfaceZone zone = _game.Zone;
        WorldQuery world = zone.Query;
        PhysicsDirectSpaceState3D space = zone.GetWorld3D().DirectSpaceState;
        Vector3 eye = _game.Survivor.WorldEye();
        var ends = new Vector3[64];
        for (int i = 0; i < ends.Length; i++)
        {
            float a = i * MathF.Tau / ends.Length;
            ends[i] = eye + new Vector3(MathF.Cos(a) * 40f, -6f + (i % 5) * 3f, MathF.Sin(a) * 40f);
        }
        var node = new RayCast3D { Enabled = false, HitFromInside = false, CollisionMask = Mask.ShotStop.Physics, TargetPosition = Vector3.Forward };
        zone.AddChild(node);
        yield return 0;
        (double us, double bytes) Time(Action<Vector3> ray)
        {
            for (int i = 0; i < 200; i++) ray(ends[i % ends.Length]); // (warm)
            long b = GC.GetAllocatedBytesForCurrentThread(), t = Stopwatch.GetTimestamp();
            for (int i = 0; i < Rays; i++) ray(ends[i % ends.Length]);
            double us = Stopwatch.GetElapsedTime(t).TotalMilliseconds * 1000.0 / Rays;
            return (us, (GC.GetAllocatedBytesForCurrentThread() - b) / (double)Rays);
        }
        int hits = 0;
        var shotBefore = Time(to => { node.GlobalPosition = eye; node.TargetPosition = to - eye; node.ForceRaycastUpdate(); if (node.IsColliding()) { hits++; _ = node.GetCollisionPoint(); _ = node.GetCollisionNormal(); _ = node.GetCollider(); } });
        var shotAfter = Time(to => { if (world.Ray(eye, to, Mask.ShotStop, out QueryHit h)) { hits++; _ = h.Collider; } });
        var sightBefore = Time(to => { if (space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, to, Layers.World | Layers.Hull)).Count == 0) hits++; });
        var sightSame = Time(to => { if (space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, to, Mask.Sight.Physics)).Count == 0) hits++; });
        var sightAfter = Time(to => { if (zone.Wildlife.SightClear(eye, to)) hits++; });
        node.QueueFree();
        GD.Print($"  cost a call ({(_args.ContainsKey("minspec") ? "min-spec stand-in" : "this machine")}, at {eye}, {hits} hits): the shot's ray {shotBefore.us:F2} us and {shotBefore.bytes:F0} bytes by the RayCast3D node, " +
                 $"{shotAfter.us:F2} us and {shotAfter.bytes:F0} bytes through WorldQuery; the sight ray {sightBefore.us:F2} us and {sightBefore.bytes:F0} bytes as it was (World and Hull), " +
                 $"{sightSame.us:F2} us and {sightSame.bytes:F0} bytes the old way on the new mask, {sightAfter.us:F2} us and {sightAfter.bytes:F0} bytes through WorldQuery (World, Hull and trunks)");
        Check(shotAfter.bytes <= shotBefore.bytes + 1 && sightAfter.bytes <= sightSame.bytes + 1,
            $"a query through WorldQuery allocates no more than the direct call it replaced (shot {shotAfter.bytes:F0} against {shotBefore.bytes:F0} bytes, sight {sightAfter.bytes:F0} against {sightSame.bytes:F0})");
    }
}
