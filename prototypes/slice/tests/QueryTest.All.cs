using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using Slice.Construction;
using Slice.Vessels;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A question that needs everything there is gets everything (T4.8, "How deep a hull or a bike is in something is read too shallow"): the engine stops at the number asked for, in no order, and
/// a place's blocks meet a hull in hundreds of faces. A small flyer and a hover craft are put into the walls of the nearest places, a little or half a metre in, turned any way, and asked how deep
/// they are as a turn asks it; and then turned there by the game's own rule, which may take them no deeper into anything.
/// </summary>
public partial class QueryTest
{
    IEnumerable<int> Deep()
    {
        const int Places = 3, Poses = 30, Tries = 1200;
        const float Short = 0.01f; // m
        GD.Print("-- how deep a hull is --");
        Slice.Surface.SurfaceZone zone = _game.Zone;
        var starters = _game.Menu.Root.Blueprints.Library.Starters;
        LibraryEntry Least(CoreMode mode) => starters.Where(e => e.Plan.Mode == mode).MinBy(e => e.Plan.Count);
        int asked = 0, fell = 0, turned = 0, deeper = 0, most = 0, sites = 0;
        float worst = 0f, worstIn = 0f;
        string where = "", whereIn = "";
        long ours = 0;
        Vector3 from = _game.Survivor.WorldFeet;
        foreach (PoiSite site in zone.Planet.Pois.Where(s => s.Instance?.Blocks != null).OrderBy(s => zone.Places.DistanceTo(s, from)).Take(8).ToList())
        {
            if (sites == Places) break;
            var box = site.Footprint;
            Vector3 mid = zone.Planet.NearestCopy(new Vector3((box.Min.X + box.Max.X) * 0.5f, site.Origin.Y, (box.Min.Z + box.Max.Z) * 0.5f), from);
            var half = new Vector2(box.Max.X - box.Min.X, box.Max.Z - box.Min.Z) * 0.5f;
            Vector3 stand = mid + new Vector3(half.X + 12f, 0f, 0f);
            _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
            for (int t = 0; t < 1800 && zone.Places.PlaceOf(site) is not { Ready: true }; t++) yield return 0;
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            if (zone.Places.PlaceOf(site) is not { Ready: true }) continue;
            int before = asked;
            foreach (CoreMode mode in new[] { CoreMode.Flight, CoreMode.Hover })
            {
                LibraryEntry e = Least(mode);
                N.Vector3 up = (mid + Vector3.Up * 60f).ToNumerics();
                Vessel v = Vessel.Spawn(zone, TestRows.Ours(e.Plan), up, 0f, landed: false);
                foreach (int x in _drive.Wait(5)) yield return x;
                var hull = (HullBinding)v.Binding;
                Aabb bounds = v.HullShapes.Bounds;
                int whole = v.HullShapes.ShapeCount;
                Mask solid = Mask.Of(hull.Collider).Without(Mask.Trees);
                Rid self = hull.Collider.GetRid();
                for (int i = 0, had = 0; i < Tries && had < Poses; i++)
                {
                    if (i % 100 == 99) { Clear(); yield return 0; }
                    // A wall of it, met by a level line from above its footprint's edge or within it; the hull with its side that far past the wall's face.
                    Vector3 eye = mid + new Vector3((_rng.NextSingle() * 2f - 1f) * half.X, 0f, (_rng.NextSingle() * 2f - 1f) * half.Y);
                    eye.Y = zone.Grounds.Natural(eye.X, eye.Z) + 0.5f + _rng.NextSingle() * 6f;
                    if (!zone.Query.Ray(eye, eye + Vector3.Forward.Rotated(Vector3.Up, _rng.NextSingle() * Mathf.Tau) * 40f, Mask.Built, out QueryHit met) || zone.Places.PlaceOf(met.Collider) == null) continue;
                    var way = new Basis(MathX.Yaw(_rng.NextSingle() * Mathf.Tau).ToGodot()) * new Basis(Vector3.Right, (_rng.NextSingle() - 0.5f) * 0.4f) * new Basis(Vector3.Back, (_rng.NextSingle() - 0.5f) * 0.4f);
                    N.Quaternion turn = way.GetRotationQuaternion().ToNumerics();
                    way = new Basis(turn.ToGodot()); // (as the game makes it of what a body keeps: a contact's depth can jump by a hair's turn)
                    Vector3 across = way.Inverse() * met.Normal, reach = bounds.Size * 0.5f;
                    float side = Mathf.Abs(across.X) * reach.X + Mathf.Abs(across.Y) * reach.Y + Mathf.Abs(across.Z) * reach.Z;
                    var pose = new Transform3D(way, met.Point + met.Normal * (side - (0.05f + _rng.NextSingle() * 0.6f)) - way * bounds.GetCenter());
                    float truth = Into(pose, out int faces);
                    if (truth <= 0.005f) continue;
                    asked++;
                    had++;
                    most = Math.Max(most, faces);
                    long began = Stopwatch.GetTimestamp();
                    float told = hull.Deepest(pose);
                    ours += Stopwatch.GetTimestamp() - began;
                    if (truth - told > Short) fell++;
                    if (truth - told > worst) (worst, where) = (truth - told, $"{e.Name} in {site.Name}, {told * 100f:F1} cm told of {truth * 100f:F1}, {faces} contacts");
                    // Turned on the spot, both ways, by what the game lets a hull turn.
                    foreach (float by in new[] { -0.05f, 0.05f })
                    {
                        (v.Body.InParentPosition, v.Body.InParentRotation) = (pose.Origin.ToNumerics(), turn);
                        N.Quaternion to = N.Quaternion.Normalize(N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, by) * turn);
                        float after = Into(new Transform3D(new Basis(hull.SweptTurn(v.Body, turn, to).ToGodot()), pose.Origin), out _);
                        turned++;
                        if (after - truth > Short) deeper++;
                        if (after - truth > worstIn) (worstIn, whereIn) = (after - truth, $"{e.Name} in {site.Name}, {truth * 100f:F1} to {after * 100f:F1} cm");
                    }
                    Clear();
                    if (had % 10 == 9) yield return 0;
                }
                if (v.HullShapes.ShapeCount != whole) throw new InvalidOperationException($"SET-UP MISS: {e.Name} lost some of its hull while it was asked: {whole} shapes, now {v.HullShapes.ShapeCount}");
                zone.Remove(v);
                foreach (int x in _drive.Wait(5)) yield return x;

                // Out of the wall before the world goes on: left in it for a tick it is crushed there.
                void Clear()
                {
                    (v.Body.InParentPosition, v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (up, default, default);
                    v.Binding.Teleport();
                }

                // Its deepest contact with anything solid, of every one there is.
                float Into(Transform3D pose, out int faces)
                {
                    float far = 0f;
                    faces = 0;
                    foreach (HullShape s in v.HullShapes.All.Where(s => !s.Off))
                    {
                        Godot.Collections.Array<Vector3> points = zone.Query.Collide(s.Shape, pose * s.Transform, solid, 1 << 15, self);
                        faces = Math.Max(faces, points.Count / 2);
                        for (int k = 0; k + 1 < points.Count; k += 2) far = Mathf.Max(far, points[k].DistanceTo(points[k + 1]));
                    }
                    return far;
                }
            }
            GD.Print($"  ({site.Name}: {asked - before} poses)");
            if (asked > before) sites++;
        }
        if (asked < 40) throw new InvalidOperationException($"SET-UP MISS: a hull was put into a place's walls {asked} times only, at {sites} places");
        GD.Print($"  (asked {asked} times at {sites} places, a shape with up to {most} contacts; {ours * 1000.0 / Stopwatch.Frequency / asked:F2} ms a question)");
        Check(fell == 0, $"a hull is told its whole depth in what it lies in, however many faces of it touch: more than {Short * 100f:F0} cm short {fell} times of {asked}, the worst {worst * 100f:F1} cm ({where})");
        Check(deeper == 0, $"and no turn takes it deeper into anything: over {Short * 100f:F0} cm deeper {deeper} times of {turned}, the worst {worstIn * 100f:F1} cm ({whereIn})");
    }
}
