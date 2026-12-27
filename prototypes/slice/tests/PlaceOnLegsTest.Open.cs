using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using GalHack.Terrain;
using Godot;
using PlanetSurface.Poi;
using PlanetSurface.Infra;
using PlanetSurface.World;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class PlaceOnLegsTest
{
    /// <summary>
    /// PLACE minds what is solid where a craft would stand, never whose ground it is: pressed on a clear stretch of road it sets the craft down on the road, and in a place's
    /// open yard, in the yard (--part=open runs only this).
    /// </summary>
    IEnumerable<int> OnOpenGround(Structure plan)
    {
        var planet = Zone.Planet;
        float r = RoughGroundSweep.Reach(plan);
        var misses = new List<string>();
        int roads = 0, yards = 0;

        // Two clear stretches of road, nearest the start first.
        Vector3 Near(double x, double z) => planet.NearestCopy(new Vector3((float)x, 0f, (float)z), _game.Start);
        float Off(Vector3 p) => new Vector2(p.X - _game.Start.X, p.Z - _game.Start.Z).Length();
        var stretches = planet.Infra.Routes.Where(q => q.Kind is RouteKind.Highway or RouteKind.Road && !q.Maglev)
            .SelectMany(q => Enumerable.Range(10, Math.Max(0, q.Count - 20)).Where(k => k % 5 == 0).Select(k => (Route: q, K: k, At: Near(q.X[k], q.Z[k])))).OrderBy(s => Off(s.At)).ToList();
        foreach (var (route, k, at) in stretches)
        {
            if (roads == 2) break;
            if (Enumerable.Range(k - 10, 20).Any(i => route.Span[i] != RoadSpan.Ground)) continue;
            Vector3 way = (Near(route.X[k + 1], route.Z[k + 1]) - at).Normalized(), stand = at - way * (r + 1.5f);
            // (Nothing by the road there or on it, no place's ground, and the craft fits it.)
            var land = new LandingGround(planet, Zone.Infra, new(), at.ToNumerics(), r + 20f, plan.Grid.CellSize * 0.5f);
            if (land.Taken(at.ToNumerics(), r + 1f) || land.Taken(stand.ToNumerics(), 1.5f) || new[] { -0.7f, 0f, 0.7f }.Any(o => MathF.Abs(Zone.Grounds.Natural(at.X, at.Z) - Zone.Grounds.Natural(at.X + way.X * r * o, at.Z + way.Z * r * o)) > 0.4f)) continue;
            foreach (int x in Press(plan, stand, way)) yield return x;
            string where = $"on a {route.Kind} at {at:F0}";
            if (_job.Vessel is not { } v) { misses.Add($"{where}: {_job.Why}"); roads++; continue; }
            float off = new Vector2(v.Body.InParentPosition.X - at.X, v.Body.InParentPosition.Z - at.Z).Length();
            Stood s = Look(v);
            GD.Print($"  ({plan.Name}, pressed {where}: {off:F1} m from the spot ahead; {Said(s)})");
            if (off > r || Hangs(s) || s.Belly < -Sunk) misses.Add($"{where}: put {off:F1} m from the spot ahead, {Said(s)}");
            roads++;
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }

        // A place's yard: two spots of its pad, one to stand on and one ahead for the craft, with nothing of it over the ground there once it stands.
        foreach (PoiSite site in planet.Pois.Where(p => p.Generated && p.Laid && p.Stamp != null && p.Whole == null && p.Occupancy == null).OrderBy(p => Off(Near(p.Center.X, p.Center.Z))).Take(12))
        {
            if (yards == 1) break;
            (Vector3 At, Vector3 Way)? found = null;
            TerrainStamp pad = site.Stamp;
            if (Yard() is null) continue; // (none by its plan: not worth building)
            Vector3 middle = Near(site.Center.X, site.Center.Z);
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(middle.X + (pad.MaxX - pad.MinX) * 0.5f + 6f, middle.Z) + Vector3.Up * 0.2f).ToNumerics());
            for (int i = 0; i < 3600 && Zone.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
            if (Zone.Places.PlaceOf(site) is not { Ready: true }) continue;
            found = Yard();
            if (found is not { } yard) { GD.Print($"  ({site.Family.Name}: its yard is taken up by what stands in it)"); continue; }
            foreach (int x in Press(plan, yard.At - yard.Way * (r + 1.5f), yard.Way)) yield return x;
            string where = $"in the yard of the {site.Family.Name}";
            yards++;
            if (_job.Vessel is not { } v) { misses.Add($"{where}: {_job.Why}"); continue; }
            Vector3 on = v.Body.InParentPosition.ToGodot();
            double x0 = Mathx.WrapDelta(on.X - pad.MinX, planet.Width), z0 = Mathx.WrapDelta(on.Z - pad.MinZ, planet.Height);
            Stood s = Look(v);
            GD.Print($"  ({plan.Name}, pressed {where}: {Said(s)})");
            if (x0 < 0 || z0 < 0 || x0 > pad.MaxX - pad.MinX || z0 > pad.MaxZ - pad.MinZ || Hangs(s) || s.Belly < -Sunk) misses.Add($"{where}: put {x0:F0}, {z0:F0} m into its {pad.MaxX - pad.MinX} by {pad.MaxZ - pad.MinZ} m, {Said(s)}");
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;

            (Vector3 At, Vector3 Way)? Yard()
            {
                BlockGrid blocks = site.Built?.Blocks ?? site.Layout.Blocks;
                bool Clear(double x, double z, float reach)
                {
                    int cx = (int)Math.Floor(Mathx.WrapDelta(x - site.Origin.X, planet.Width)), cz = (int)Math.Floor(Mathx.WrapDelta(z - site.Origin.Z, planet.Height)), n = (int)MathF.Ceiling(reach);
                    for (int dx = -n; dx <= n; dx++)
                        for (int dz = -n; dz <= n; dz++)
                            for (int y = Math.Max(0, blocks.Min.Y); y < 8; y++)
                                if (BlockInfo.Collides(blocks.Get(new PoiGenerator.Gen.Int3(cx + dx, y, cz + dz)).Type)) return false;
                    return true;
                }
                for (float x = pad.MinX + r + 1; x < pad.MaxX - r - 1; x += 2)
                    for (float z = pad.MinZ + r + 1; z < pad.MaxZ - r - 1; z += 2)
                        foreach (Vector3 way in new[] { Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward })
                            if (Clear(x, z, r + 1f) && Clear(x - way.X * (r + 1.5f), z - way.Z * (r + 1.5f), 1.5f)) return (Near(x, z), way);
                return null;
            }
        }
        if (roads == 0 && yards == 0) { Fail("SET-UP MISS: no clear stretch of road and no open yard near the start"); yield break; }
        Check(misses.Count == 0, $"PLACE sets a craft down on a road and in a place's open yard as anywhere ({roads} pressed on roads, {yards} in yards{All(misses)})");
    }

    /// <summary>PLACE pressed from a spot, facing a way.</summary>
    IEnumerable<int> Press(Structure plan, Vector3 stand, Vector3 way)
    {
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        Play.Drive.Face(_game.Survivor.WorldEye() + way * 10f);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        _job = _game.Builder.PlaceWhole(plan);
        for (int t = 0; t < 1800 && !_job.Done; t++) yield return 0;
        for (int t = 0; t < 600 && _job.Vessel is { } v && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
    }
}
