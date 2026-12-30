using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Terrain;
using Slice.Construction;
using Slice.Ui;
using Slice.Vehicles;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Heavy ships break trees (the owner's ruling): the biggest flyer let down by its pilot onto a wood ends on its gear on the
/// ground, the trees under it felled and none left in its hull, and the frames while they break keep the 16.7 ms budget; the
/// smallest flyer let down onto the nearest tree's crown ends landed there or clear of it, never held up, neither flying nor landed.
/// And the hover bike ridden flat out at a trunk and at a crown's low edge (a tree stood for it) stops short of each, never into it.
/// </summary>
public partial class VehicleGroundTest
{
    /// <summary>
    /// The ridden bike set 14 m out from a trunk, and from the edge of a crown at its body's height (<see cref="Low"/> to
    /// <see cref="High"/> over the ground), with nothing else in the way, and ridden at it for four seconds: it comes up to it
    /// on its cushion (within 3 m, or the ride said nothing and the next is tried; so too where the ground fell away and it flew
    /// off it, past a trunk that leans), stops short and never goes into it. The trunk is one of the
    /// world's, looked for round the open ground, then round flat spots further out (the bike and rider set there, the trees
    /// streamed in), five places in all; the crown is a tree stood for the case (<see cref="LowCrown"/>).
    /// </summary>
    IEnumerable<int> IntoTrees(HoverBike bike, string mode)
    {
        var wanted = new Wanted("trunk within 120 m with a clear 14 m run at it", 5);
        for (int roll = 0; wanted.Again; roll++)
        {
            Vector3 around = roll == 0 ? _openGround : new Playthrough(_game).FlatSpot(_openGround, 150f * roll, roll * 2.1f, span: 12f);
            foreach (int x in BikeTo(bike, around)) yield return x;
            var (seen, clear, rode) = (0, 0, false);
            foreach (int x in RideAt(bike, mode, "trunk", Runs(around).Take(16), r => (seen, clear, rode) = r)) yield return x;
            if (rode) wanted.Have();
            else wanted.Lacked($"{_game.World}, round {around}: {seen} runs, {clear} of them clear");
        }
        foreach (int x in LowCrown(bike)) yield return x;
        if (_lowCrown is var (tree, at, low, stem))
        {
            var (seen, clear, rode) = (0, 0, false);
            foreach (int x in RideAt(bike, mode, "crown's low edge", CrownRuns(tree, at, low, stem), r => (seen, clear, rode) = r)) yield return x;
            if (!rode) Fail($"{mode}: ridden at the stood tree's low crown, the bike never came up to it ({seen} runs, {clear} of them clear)");
        }
        foreach (int x in BikeTo(bike, _openGround)) yield return x; // back where the bike's cases began
    }

    /// <summary>The ridden bike set on a spot, the ground and its flora's collision streamed in round it.</summary>
    IEnumerable<int> BikeTo(HoverBike bike, Vector3 at)
    {
        TerrainStreamer streamer = _game.Zone.Streamer;
        bike.Position = at + Vector3.Up * HoverBike.Hover;
        bike.Settle();
        for (int i = 0; i < 900 && !(streamer.SolidsReady && streamer.CollidesAt(at)); i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// Rides the bike at each run in turn till one comes up to its target: that one is checked (it stops short of it and never goes
    /// into the flora). A run-up is clear of anything solid and over ground a rider takes. Reports how many runs there were, how many
    /// had a clear run-up, and whether one was ridden.
    /// </summary>
    IEnumerable<int> RideAt(HoverBike bike, string mode, string name, IEnumerable<(Vector3 target, Vector3 away, float stop, long id)> runs, Action<(int, int, bool)> report)
    {
        int seen = 0, clear = 0;
        foreach (var (target, away, stop, _) in runs)
        {
            seen++;
            Vector3 start = _game.Zone.Grounds.NaturalAt(target.X + away.X * 14f, target.Z + away.Z * 14f);
            if (!Open(start, -away, 14f - stop - 2f, 12f)) continue;
            clear++;
            bike.Position = start + Vector3.Up * HoverBike.Hover;
            bike.Yaw = _game.Survivor.Yaw = YawOf(-away);
            bike.Velocity = Vector3.Zero;
            bike.SetUpright();
            float nearest = float.MaxValue, deepest = 0f;
            float? over = null; // how high over the ground it was as it came up to the target, before it could meet it
            _game.Controls.Hold(Key.W);
            for (int i = 0; i < 240; i++)
            {
                yield return 0;
                nearest = MathF.Min(nearest, new Vector2(bike.Position.X - target.X, bike.Position.Z - target.Z).Length());
                if (nearest < stop + 2.5f) over ??= bike.Position.Y - _game.Bikes.SurfaceAt(bike.Position.X, bike.Position.Z, bike.Position.Y + 0.5f, out bool _);
                deepest = MathF.Max(deepest, Sunk(bike, Layers.Flora | Layers.Canopy));
            }
            _game.Controls.Hold(Key.W, false);
            foreach (int x in Stop(bike)) yield return x;
            if (nearest > stop + 3f)
            {
                GD.Print($"  ({mode}: ridden at a {name} at {target}, it came no nearer than {nearest:F1} m: the next)");
                continue;
            }
            if (over > HoverBike.Hover + 0.5f && deepest < BikeTolerance) // (into the flora is a fault however it came to it)
            {
                GD.Print($"  ({mode}: ridden at a {name} at {target}, it came to it in the air, {over:F1} m over the ground: the next)");
                continue;
            }
            report((seen, clear, true));
            Check(nearest > stop, $"{mode}, a hover bike ridden at a {name} stops short of it: closest {nearest:F2} m to its {(name == "trunk" ? "axis" : "edge")} (solid within {stop:F2} m)");
            Check(deepest < BikeTolerance, $"{mode}, a hover bike ridden at a {name} never goes into it: deepest {deepest * 100f:F1} cm into the flora (tolerance {BikeTolerance * 100f:F0} cm)");
            yield break;
        }
        report((seen, clear, false));
    }

    /// <summary>
    /// The tree stood for the crown case (its scatter id), where it stands, the point of its crown in the band, and how far out from
    /// its axis its crown begins (its stem's radius and half a metre); stood once, ridden at in each mode.
    /// </summary>
    (long id, Vector3 at, Vector3 low, float stem)? _lowCrown;

    /// <summary>How far out from its axis that tree's crown reaches, m.</summary>
    float _crownReach;

    /// <summary>
    /// Set-up (printed): one of this world's own trees, of a species and a size in its kind's range on this world that hang a point of
    /// its crown, half a metre or more out from its stem, at the ridden bike's body height (its lowest that can), stood on dry, flat
    /// ground a rider can come at from three sides or more (so the crown hangs that high over the ground ridden), 1.8 km from
    /// the start or the nearest farther out that has any (toward the world's middle first, then round; beyond the ground streamed in at full detail so far) the way the world
    /// stands a ruin's trees: in the ground palette's planted set, which the streamer builds, trunk and crown colliders and all, as it
    /// brings that ground in. Anything else solid within 20 m felled for a clear run. The bike and rider are taken there, to a spot clear
    /// of its crown and of everything else, and the tree waited for (a minute at most).
    /// </summary>
    IEnumerable<int> LowCrown(HoverBike bike)
    {
        var zone = _game.Zone;
        var planet = zone.Planet;
        TerrainStreamer streamer = zone.Streamer;
        if (_lowCrown == null)
        {
            // From 1.8 km out, toward the world's middle first, then round: inside the frame (a spot past its edge would shift it).
            Vector3 middle = new Vector3((float)planet.Width * 0.5f, 0f, (float)planet.Height * 0.5f), from = planet.Canonical(_game.Start);
            Vector3 toward = (middle - from) with { Y = 0f };
            toward = toward.LengthSquared() < 1f ? Vector3.Right : toward.Normalized();
            Vector3? found = null;
            // (Hilly country may have no such ground that near: then farther, as far as the world goes.)
            const float Nearest = 1800f, Ring = 600f;
            float farthest = (float)Math.Min(planet.Width, planet.Height) * 0.5f;
            for (int k = 0; found == null && Nearest + k / 8 * Ring < farthest; k++)
            {
                Vector3 there = _game.Start + toward.Rotated(Vector3.Up, k * Mathf.Tau / 8f) * (Nearest + k / 8 * Ring);
                if (there.X > 400f && there.X < planet.Width - 400f && there.Z > 400f && there.Z < planet.Height - 400f) found = RideableSpot(there);
            }
            if (found is not Vector3 spot)
            {
                Fail($"ground to stand a tree on for the bike's crown case: no dry, flat spot with rideable ground round it 1.8 to {farthest / 1000f:F1} km from the start, eight ways ({_game.World})");
                yield break;
            }
            GD.Print($"  (set-up: the bike's crown case on dry, flat ground {(spot - _game.Start).Length() / 1000f:F1} km from the start)");
            Vector3 c = planet.Canonical(spot);
            GroundPalette pal = planet.Palette;
            PlanetFlora book = pal.Flora;
            // Of every tree species in the world's own book, at a size in its kind's range on this world, the one that hangs a point of
            // its crown, half a metre or more out from its stem, in the band: its lowest point if it can (nothing of the crown under the
            // bike), else as low a point as can, at a size nearest the middle of that range.
            (Planets.Look.Flora kind, GalHack.Plants.Plant plant, float scale, N.Vector3 point)? best = null;
            (int rank, float off) bestFit = (int.MaxValue, float.MaxValue);
            foreach (GalHack.Plants.Plant plant in book.Book.Plants)
            {
                if (!plant.Tree || plant.Canopy is not { Length: > 0 } hulls || hulls[0].Length == 0 || book.ScaleRange(plant.Family) is not var (lo, hi)) continue;
                if (Enum.GetValues<Planets.Look.Flora>().Where(k => Planets.Surface.FloraMeshes.IsTree(k) && PlanetFlora.FamilyOf(k) == plant.Family).Select(k => (Planets.Look.Flora?)k).FirstOrDefault() is not Planets.Look.Flora treeKind) continue;
                N.Vector3[] points = hulls[0].SelectMany(h => h).Where(v => v.Y > 0.05f).OrderBy(v => v.Y).ToArray();
                for (int rank = 0; rank < points.Length && rank <= bestFit.rank; rank++)
                {
                    // That point over the ground at a size: on the plant, scaled, over its foot sunk into the ground.
                    N.Vector3 v = points[rank];
                    float least = MathF.Max(lo, (Low + FloraSolidRules.Sink) / v.Y), most = MathF.Min(hi, (High + FloraSolidRules.Sink) / v.Y);
                    float scale = (least + most) * 0.5f, off = MathF.Abs(scale - (lo + hi) * 0.5f), outward = MathF.Sqrt(v.X * v.X + v.Z * v.Z);
                    if (least > most || (outward - plant.TrunkRadius) * scale < 0.5f) continue;
                    if (rank < bestFit.rank || off < bestFit.off) (bestFit, best) = ((rank, off), (treeKind, plant, scale, v));
                    break;
                }
            }
            if (best is not var (kind, species, size, point))
            {
                Fail($"a tree to stand for the bike's crown case: no species of this world's hangs its crown, half a metre or more out from its stem, {Low:F2} to {High:F2} m over the ground at a size it grows to ({_game.World})");
                yield break;
            }
            long id = FarBuilder.ScatterIdAt(c.X, c.Z);
            pal.Planted[id] = new PlantedFlora(kind, c.X, c.Z, planet.Source.SurfaceHeight(c.X, c.Z), size, 0f, book.Tint(species, 0.5f, c.X, c.Z), species);
            GD.Print($"  (set-up: a {kind} of this world's, scale {size:F2}, its crown {species.Canopy[0].SelectMany(h => h).Min(v => v.Y) * size - FloraSolidRules.Sink:F2} to {species.Canopy[0].SelectMany(h => h).Max(v => v.Y) * size - FloraSolidRules.Sink:F2} m over the ground, stood at {spot}, {spot.DistanceTo(_game.Start):F0} m from the start)");
            _crownReach = species.Canopy[0].SelectMany(h => h).Max(v => MathF.Sqrt(v.X * v.X + v.Z * v.Z)) * size;
            _lowCrown = (id, spot, spot + new Vector3(point.X, point.Y, point.Z) * size + Vector3.Down * FloraSolidRules.Sink, species.TrunkRadius * size + 0.5f);
        }
        var (tree, at, _, _) = _lowCrown.Value;
        // Beside it, 4 m clear of its crown, on whichever side has nothing else there: not on its own spot, where the tree would come in round the bike.
        float Met() => Sunk(bike, Layers.World | Layers.Hull | Layers.Flora | Layers.Canopy);
        for (int k = 0; k < 8 && (k == 0 || Met() > 0f); k++)
        {
            Vector3 aside = Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f) * (_crownReach + 4f);
            foreach (int x in BikeTo(bike, zone.Grounds.NaturalAt(at.X + aside.X, at.Z + aside.Z))) yield return x;
        }
        bool Stands() => streamer.SolidsNear(at, 3f, canopies: true).Any(s => s.solid.Id == tree);
        for (int i = 0; i < 3600 && !Stands(); i++) yield return 0;
        if (!Stands())
        {
            Fail($"the tree stood for the bike's crown case at {at} comes in with the ground round it (it never did in a minute)");
            yield break;
        }
        int felled = 0;
        foreach (var (s, off) in streamer.SolidsNear(at, 20f, canopies: true).ToList())
            if (s.Id != tree && zone.Fell(s.Id, s.Center + off)) felled++;
        GD.Print($"  (set-up: {felled} other trees and boulders felled round it)");
        // Felling sends the ground's flora back to be built again: the tree is waited for once more.
        for (int i = 0; i < 3600 && !(streamer.SolidsReady && Stands()); i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        if (Met() is > 0f and var deep) Fail($"SET-UP MISS: the bike waits for its crown case {deep * 100f:F0} cm in something, {new Vector2(bike.Position.X - at.X, bike.Position.Z - at.Z).Length():F1} m from the tree (its crown reaches {_crownReach:F1} m)");
    }

    /// <summary>
    /// A dry, flat spot near a point (a ring search outward, 400 m at most): the ground 5 and 10 m out on all eight sides within half a
    /// metre of it, and a rider's way in from 20 m out on three of the sides or more; or null.
    /// </summary>
    Vector3? RideableSpot(Vector3 near)
    {
        var zone = _game.Zone;
        for (int i = 0; i < 160; i++)
        {
            float a = i * 0.7f, r = i * 2.5f;
            Vector3 p = zone.Grounds.NaturalAt(near.X + MathF.Cos(a) * r, near.Z + MathF.Sin(a) * r);
            if (p.Y < zone.Planet.Source.WaterLevel + 1f) continue;
            var sides = Enumerable.Range(0, 8).Select(k => Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f)).ToList();
            if (sides.Any(d => new[] { 5f, 10f }.Any(r => MathF.Abs(zone.Grounds.Natural(p.X + d.X * r, p.Z + d.Z * r) - p.Y) > 0.5f))) continue;
            if (sides.Count(d => Open(zone.Grounds.NaturalAt(p.X + d.X * 20f, p.Z + d.Z * 20f), -d, 0f, 18f)) >= 3) return p;
        }
        return null;
    }

    /// <summary>The band over the ground a stood crown's point is hung in, m: inside the ridden bike's body, so it meets it.</summary>
    const float Low = HoverBike.Hover + 0.05f, High = HoverBike.Hover + 0.9f;

    /// <summary>
    /// The runs at the world's trunks within 120 m of a point (wider than half a metre), the nearest four, each from 8 sides: the
    /// trunk's axis, the way back out from it, its radius, and its tree.
    /// </summary>
    IEnumerable<(Vector3 target, Vector3 away, float stop, long id)> Runs(Vector3 around) =>
        _game.Zone.Streamer.SolidsNear(around, 120f).Where(n => n.solid.IsTrunk && n.solid.Fellable && n.solid.Extents.X > 0.25f).GroupBy(n => n.solid.Id).Select(g => g.First())
            .OrderBy(n => (n.solid.Center + n.offset).DistanceTo(around)).Take(4)
            .SelectMany(n => Enumerable.Range(0, 8).Select(k => (n.solid.Center + n.offset, Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f), n.solid.Extents.X, n.solid.Id)));

    /// <summary>
    /// The runs at the stood tree's crown, from 8 sides out of the cleared ground round it, the side its point in the band is on first:
    /// each at the point where the tree first meets level rays from 20 m out at that point's height and every 10 cm through the bike's
    /// box over the tree's foot, bottom to top and a bob above (where the bike will meet it), and the way back out from it. A hit
    /// counts as crown by where it is, <paramref name="stem"/> or more out from the axis (the streamer gives a crown's hit as its
    /// tree's trunk); a side with none has no run.
    /// </summary>
    IEnumerable<(Vector3 target, Vector3 away, float stop, long id)> CrownRuns(long tree, Vector3 at, Vector3 low, float stem)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        Vector3 side = ((low - at) with { Y = 0f }).Normalized();
        float[] heights = Enumerable.Range(0, 13).Select(i => HoverBike.Hover + HoverBike.HullMin.Y + 0.1f * i).Prepend(low.Y - at.Y + 0.02f).ToArray();
        for (int k = 0; k < 8; k++)
        {
            Vector3 away = side.Rotated(Vector3.Up, k * Mathf.Tau / 8f), from = _game.Zone.Grounds.NaturalAt(at.X + away.X * 20f, at.Z + away.Z * 20f);
            Vector3? first = null;
            float Out(Vector3 q) => new Vector2(q.X - from.X, q.Z - from.Z).Length();
            foreach (float up in heights)
            {
                Vector3 o = new Vector3(from.X, at.Y + up, from.Z);
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(o, new Vector3(at.X, o.Y, at.Z), Layers.Flora | Layers.Canopy));
                if (hit.Count == 0) continue;
                _game.Zone.Streamer.SolidHit((Rid)hit["rid"], (int)hit["shape"], out FloraSolid met);
                Vector3 p = (Vector3)hit["position"];
                if (met.Id == tree && new Vector2(p.X - at.X, p.Z - at.Z).Length() >= stem && (first is not Vector3 f || Out(p) < Out(f))) first = p;
            }
            if (first is Vector3 t) yield return (t, away, 0.3f, tree);
        }
    }

    IEnumerable<int> Woods()
    {
        GD.Print("== woods ==");
        List<LibraryEntry> kinds = Kinds();
        foreach (var (e, heavy) in new[] { (_bigFlyer, true), (kinds.FirstOrDefault(k => k.Plan.Mode == CoreMode.Flight), false) })
        {
            if (e == null) continue;
            Vessel v = null;
            foreach (int x in SetDown(e, r => v = r)) yield return x;
            if (!Check(v != null && v.Flight != null && _game.Survivor.Sit(v), $"woods: the {e.Name} set down whole and seated")) continue;
            foreach (int x in LetDownOnTrees(v, heavy)) yield return x;
            if (_ramShots != null)
            {
                foreach (int x in LookOn(v, v.Body.InParentPosition.ToGodot(), -v.DrawTransform.Basis.Z, v.DrawTransform.Basis.X, 40f)) yield return x;
                RamShot($"{e.Name.ToLowerInvariant()}-let-down.png");
            }
            _game.Survivor.StandUp();
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 30f).ToGodot().ToNumerics());
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
    }

    /// <summary>The standing trees' trunks near a point: id, where the trunk stands (frame), its radius.</summary>
    List<(long Id, Vector3 At, float Radius)> TrunksNear(Vector3 p, float reach) =>
        _game.Zone.Streamer.SolidsNear(p, reach).Where(s => s.solid.Fellable)
            .Select(s => (s.solid.Id, s.solid.Center + s.offset, s.solid.Extents.X)).GroupBy(t => t.Id).Select(g => g.First()).ToList();

    /// <summary>The highest point of any crown within a reach of a point, m (the ground there when there is none).</summary>
    float CrownTop(Vector3 p, float reach)
    {
        float top = _game.Zone.Grounds.Natural(p.X, p.Z);
        foreach (var (s, off) in _game.Zone.Streamer.SolidsNear(p, reach, canopies: true))
            if (s.IsCanopy)
                foreach (N.Vector3 q in _game.Zone.SpeciesOf(s.Plant).Canopy[s.Variant][s.Part])
                    top = MathF.Max(top, (s.Center + off + s.Basis * new Vector3(q.X, q.Y, q.Z) * s.Scale).Y);
            else top = MathF.Max(top, s.Center.Y + off.Y + s.Extents.Y);
        return top;
    }

    /// <summary>A heavy ship over the nearest wood near by that it breaks; a light one over the nearest trunk with a crown. Null where this world has no trees near.</summary>
    Vector3? WoodSpot(Vessel v, bool heavy)
    {
        var play = new Playthrough(_game);
        Vector3 from = v.Body.InParentPosition.ToGodot();
        float water = _game.Zone.Planet.Source.WaterLevel + 1f;
        var trunks = TrunksNear(from, 260f).Where(t => t.At.DistanceTo(from) > 30f && _game.Zone.Grounds.Natural(t.At.X, t.At.Z) > water).ToList();
        if (trunks.Count == 0) return null;
        if (!heavy)
        {
            var canopied = trunks.Where(t => _game.Zone.Streamer.SolidsNear(t.At, 0.5f, canopies: true).Any(s => s.solid.IsCanopy && s.solid.Id == t.Id)).ToList();
            return canopied.Count == 0 ? null : canopied.MaxBy(t => t.Radius).At;
        }
        // A wood it breaks: no trunk under or round it thick enough to take its weight (one that is holds it, by the same rule).
        float weight = _game.Zone.Physics.WeightOf(v.Body);
        PhysicsRules.FloraData rule = _game.Zone.Physics.Rules.Flora;
        var open = trunks.Where(t => !play.RuinAt(_game.Zone.Grounds.NaturalAt(t.At.X, t.At.Z), 24f) && !trunks.Any(o => o.At.DistanceTo(t.At) < 45f && rule.Takes(o.Radius) >= weight)).ToList();
        int Stand(Vector3 at) => trunks.Count(o => o.At.DistanceTo(at) < 9f);
        var wood = open.Count == 0 ? default : open.MaxBy(t => Stand(t.At));
        return open.Count == 0 || Stand(wood.At) < 4 ? null : wood.At; // a stand of trees, not one
    }

    /// <summary>The standing trees whose colliders the hull's own shapes overlap.</summary>
    int TreesInHull(Vessel v) => Touching(v, 0f).Count(s => s.StartsWith("tree"));

    /// <summary>The standing trees under the hull within 5 cm of it, their surface facing up into it: what could hold it up.</summary>
    int TreesBearing(Vessel v)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        var q = new PhysicsShapeQueryParameters3D { CollisionMask = Layers.Flora | Layers.Canopy, Margin = 0.05f };
        var trees = new HashSet<long>();
        foreach (var (shape, at) in HullSolids.Standing(v.HullShapes))
        {
            q.Shape = shape;
            q.Transform = at;
            var rest = space.GetRestInfo(q);
            if (rest.Count > 0 && rest["normal"].AsVector3().Y > 0.3f && _game.Zone.TreeAt(((Rid)rest["rid"], (int)rest["shape"]), out FloraTree tree) && tree.Mass > 0f) trees.Add(tree.Id);
        }
        return trees.Count;
    }

    /// <summary>What the hull's own shapes touch within a margin: each standing tree (its trunk), or anything else solid by its node.</summary>
    HashSet<string> Touching(Vessel v, float margin)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        var q = new PhysicsShapeQueryParameters3D { CollisionMask = Layers.VesselMask, Margin = margin, Exclude = new Godot.Collections.Array<Rid> { v.Binding.Collider.GetRid() } };
        var touching = new HashSet<string>();
        foreach (var (shape, at) in HullSolids.Standing(v.HullShapes))
        {
            q.Shape = shape;
            q.Transform = at;
            foreach (Godot.Collections.Dictionary hit in space.IntersectShape(q, 16))
            {
                if (hit["collider"].AsGodotObject() is Node node) touching.Add(node.GetPath().ToString());
                else if (_game.Zone.TreeAt(((Rid)hit["rid"], (int)hit["shape"]), out FloraTree tree)) { if (tree.Mass > 0f) touching.Add($"tree {tree.Id} ({tree.Trunk:F2} m)"); }
                else touching.Add(_game.Zone.Streamer.SolidHit((Rid)hit["rid"], (int)hit["shape"], out FloraSolid rock) || rock.Extents != Vector3.Zero ? $"rock ({rock.Kind}, plant {rock.Plant})" : "a trunkless crown");
            }
        }
        return touching;
    }

    IEnumerable<int> LetDownOnTrees(Vessel v, bool heavy)
    {
        string name = v.Name;
        if (WoodSpot(v, heavy) is not Vector3 spot)
        {
            GD.Print($"  ({name}: no {(heavy ? "wood" : "crowned tree")} within 260 m on this world: nothing to let it down on)");
            yield break;
        }
        float feet = v.Body.Shape.FeetBelowOrigin, weight = _game.Zone.Physics.WeightOf(v.Body);
        float above = CrownTop(spot, 20f) + feet + 4f;
        Put(v, new N.Vector3(spot.X, above, spot.Z), MathX.Yaw(MathX.Heading(v.Body.InParentRotation)), N.Vector3.Zero);
        TerrainStreamer streamer = _game.Zone.Streamer;
        int wait = 0;
        for (; wait < 900 && !(streamer.SolidsReady && streamer.CollidesAt(spot)); wait++)
        {
            Put(v, new N.Vector3(spot.X, above, spot.Z), v.Body.InParentRotation, N.Vector3.Zero); // held there while the ground and trees under it come in
            yield return 0;
        }
        foreach (int x in _drive.Wait(30)) yield return x;
        var before = TrunksNear(spot, 30f);
        // Those that leave a stump when felled: trees, not a cactus, and not one on stilts.
        var stumped = _game.Zone.Streamer.FloraNear(spot, 30f).Where(f => Player.TreeFx.IsTree(f.Kind) && _game.Zone.SpeciesOf(f.Plant)?.Genome.Perched != true).Select(f => f.Id).ToHashSet();
        var nearest = before.OrderBy(t => new Vector2(t.At.X - spot.X, t.At.Z - spot.Z).Length()).FirstOrDefault();
        GD.Print($"  ({name}, {v.Body.Mass / 1000f:F0} t: over {before.Count} trees within 30 m, the one under it {nearest.Radius:F2} m thick (takes {_game.Zone.Physics.Rules.Flora.Takes(nearest.Radius) / 1000f:F0} kN, it weighs {weight / 1000f:F0} kN), {above - _game.Zone.Grounds.Natural(spot.X, spot.Z):F0} m up, streamed in {wait / 60f:F1} s)");

        float hurt = v.Body.Damage;
        // The pilot lets it down: Ctrl to sink, gently near the ground, and hands off once it stands on something or stops sinking.
        var probe = new PlanetSurface.FrameProbe(this);
        int rescued = 0;
        string inside = "";
        void Rescue(RescueInfo r) { if (r.Body == v.Body) { rescued++; inside = r.Inside; } }
        _game.Zone.Physics.Rescued += Rescue;
        // Each frame trees break in, or one of their trunks falls in (one a frame), judged once it is over: here, in its
        // physics tick, the probe holds the frame before's.
        double worstBreaking = 0;
        bool breaking = false;
        int felledAt = _game.Zone.Planet.Felled.Count, broke = 0, breakingFrames = 0, worstAt = 0, still = 0, t = 0;
        void Frame()
        {
            if (breaking && probe.LastCpuMs > worstBreaking) (worstBreaking, worstAt) = (probe.LastCpuMs, breakingFrames);
            int felled = _game.Zone.Planet.Felled.Count;
            breaking = felled > felledAt || _game.Zone.Toppling > 0;
            if (breaking) breakingFrames++;
            broke += felled - felledAt;
            felledAt = felled;
        }
        var c = _game.Controls;
        for (; t < 60 * 60; t++)
        {
            float agl = v.Body.InParentPosition.Y - feet - _game.Zone.Grounds.Natural(v.Body.InParentPosition.X, v.Body.InParentPosition.Z);
            float wanted = agl > 8f ? -3f : -1f, vy = v.Body.InParentVelocity.Y;
            // Hands off while it stands on its gear (it lands there); on again should its footing give way under it.
            bool onGear = v.Controller.Gear is { Attached: true };
            still = !onGear && MathF.Abs(vy) < 0.2f ? still + 1 : 0;
            if (v.Controller.Frozen || still > 120) break; // landed, or held fast
            c.Hold(Key.Ctrl, !onGear && vy > wanted + 0.5f);
            c.Hold(Key.Space, !onGear && vy < 2f * wanted - 1f);
            yield return 0;
            Frame();
        }
        c.ReleaseAll();
        int left = 0;
        for (; left < 600 && (!v.Controller.Frozen || breaking); left++)
        {
            yield return 0;
            Frame();
        }
        probe.Remove();
        _game.Zone.Physics.Rescued -= Rescue;

        VesselController ctl = v.Controller;
        LandingGear gear = ctl.Gear;
        Check(v.Body.Damage == hurt, $"{name}: let down gently among trees, it isn't hurt: {v.Body.Damage - hurt:F3} damage, {broke} trees broken under it");
        Vector3 at = v.Body.InParentPosition.ToGodot();
        float over = at.Y - feet - _game.Zone.Grounds.Natural(at.X, at.Z);
        var onTree = Enumerable.Range(0, gear?.Count ?? 0).Where(i => gear.Touching(i) && gear.FootTree[i] != 0).ToList();
        string how = $"frozen {ctl.Frozen} after {(t + left) / 60f:F1} s, gear attached {gear?.Attached}, {onTree.Count} feet on a tree, keel {over:F1} m over the ground, {broke} trees broken, {TreesInHull(v)} in its hull; touching {string.Join(", ", Touching(v, 0.05f).Take(6))}; rescued {rescued} times{(rescued > 0 ? $" from {inside}" : "")}";
        if (heavy)
        {
            // The trees that stood under where it ended: every one felled.
            var (lo, hi) = v.Structure.Bounds();
            float cell = v.Structure.Grid.CellSize;
            Transform3D toLocal = v.DrawTransform.AffineInverse();
            var under = before.Where(b =>
            {
                Vector3 l = toLocal * b.At;
                return l.X > (lo.X - 0.5f) * cell && l.X < (hi.X + 0.5f) * cell && l.Z > (lo.Z - 0.5f) * cell && l.Z < (hi.Z + 0.5f) * cell;
            }).ToList();
            // Every one it came down on is felled: none left bearing it up (one too short to reach its belly may stand, and one
            // it slid down beside may still lean on its side).
            int standing = under.Count(b => !_game.Zone.Planet.Felled.Contains(b.Id)), bearing = TreesBearing(v);
            Check(ctl.Frozen && gear is { Attached: true } && onTree.Count == 0 && under.Count > standing && bearing == 0,
                $"{name}: let down on a wood, it ends on its gear on the ground, {under.Count - standing} of the {under.Count} trees under it felled, none left bearing it up ({bearing}; {standing} short ones still standing beneath; {how})");
            int leaves = before.Count(b => stumped.Contains(b.Id) && _game.Zone.Planet.Felled.Contains(b.Id));
            if (leaves == 0) GD.Print($"  ({name}: nothing it broke leaves a stump on this world: cacti, or trees on stilts)");
            else Check(_game.Zone.Trees.Stumps >= leaves, $"{name}: the trees it broke leave what harvesting leaves: {_game.Zone.Trees.Stumps} stumps of {leaves} trees, their trunks and crowns fallen");
            Check(broke > 0 && worstBreaking < 16.7,
                $"{name}: no frame a tree breaks or falls in goes over the budget in CPU time: worst {worstBreaking:F1} ms (frame {worstAt} of {breakingFrames}), {broke} trees (budget 16.7; headless)");
        }
        else
            Check(ctl.Frozen && TreesInHull(v) == 0,
                $"{name}: let down on a {nearest.Radius:F2} m tree's crown, it ends {(onTree.Count > 0 ? "landed on it, its gear on the crown" : over < 3f ? "clear of it, landed on the ground" : "landed resting in it")}, never held up neither flying nor landed ({how})");
    }
}
