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
/// And the hover bike ridden flat out at a trunk and at a crown's low edge stops short of each, never into it.
/// </summary>
public partial class VehicleGroundTest
{
    /// <summary>
    /// The ridden bike set 14 m out from a trunk, and from the lowest edge of a crown its body reaches (<see cref="Low"/> to
    /// <see cref="High"/> over the ground) on the side away from its tree's middle, with nothing else in the way, and ridden at it
    /// for four seconds: it comes up to it (within 3 m, or the ride said nothing and the next is tried), stops short and never goes
    /// into it. Looked for round the open ground, then round flat spots further out (the bike and rider set there, the trees
    /// streamed in), five places in all.
    /// </summary>
    IEnumerable<int> IntoTrees(HoverBike bike, string mode)
    {
        TerrainStreamer streamer = _game.Zone.Streamer;
        foreach (bool trunks in new[] { true, false })
        {
            string name = trunks ? "trunk" : "crown's low edge";
            var wanted = new Wanted($"{name} within 120 m with a clear 14 m run at it", 5);
            for (int roll = 0; wanted.Again; roll++)
            {
                Vector3 around = roll == 0 ? _openGround : new Playthrough(_game).FlatSpot(_openGround, 150f * roll, roll * 2.1f, span: 12f);
                bike.Position = around + Vector3.Up * HoverBike.Hover;
                bike.Settle();
                for (int i = 0; i < 900 && !(streamer.SolidsReady && streamer.CollidesAt(around)); i++) yield return 0;
                foreach (int x in _drive.Wait(30)) yield return x;
                bool rode = false;
                int seen = 0, clear = 0;
                foreach (var (target, away, stop) in Runs(around, trunks).Take(16))
                {
                    if (rode) break;
                    seen++;
                    Vector3 start = _game.Zone.GroundAt(target.X + away.X * 14f, target.Z + away.Z * 14f);
                    if (!Open(start, -away, 14f - stop - 2f, 12f)) continue;
                    clear++;
                    bike.Position = start + Vector3.Up * HoverBike.Hover;
                    bike.Yaw = _game.Survivor.Yaw = YawOf(-away);
                    bike.Velocity = Vector3.Zero;
                    bike.SetUpright();
                    float nearest = float.MaxValue, deepest = 0f;
                    _game.Controls.Hold(Key.W);
                    for (int i = 0; i < 240; i++)
                    {
                        yield return 0;
                        nearest = MathF.Min(nearest, new Vector2(bike.Position.X - target.X, bike.Position.Z - target.Z).Length());
                        deepest = MathF.Max(deepest, Sunk(bike, Layers.Flora));
                    }
                    _game.Controls.Hold(Key.W, false);
                    foreach (int x in Stop(bike)) yield return x;
                    if (nearest > stop + 3f)
                    {
                        GD.Print($"  ({mode}: ridden at a {name} at {target}, it came no nearer than {nearest:F1} m: the next)");
                        continue;
                    }
                    rode = true;
                    wanted.Have();
                    Check(nearest > stop, $"{mode}, a hover bike ridden at a {name} stops short of it: closest {nearest:F2} m to its {(trunks ? "axis" : "edge")} (solid within {stop:F2} m)");
                    Check(deepest < BikeTolerance, $"{mode}, a hover bike ridden at a {name} never goes into it: deepest {deepest * 100f:F1} cm into the flora (tolerance {BikeTolerance * 100f:F0} cm)");
                }
                if (!rode) wanted.Lacked($"{_game.World}, round {around}: {seen} runs, {clear} of them clear");
            }
        }
        // Back on the open ground, streamed in, for the cases after.
        bike.Position = _openGround + Vector3.Up * HoverBike.Hover;
        bike.Settle();
        for (int i = 0; i < 900 && !(streamer.SolidsReady && streamer.CollidesAt(_openGround)); i++) yield return 0;
    }

    /// <summary>The heights over the ground the ridden bike's body spans, m: the lowest edge of a crown in this band is met by it.</summary>
    const float Low = HoverBike.Hover + 0.05f, High = HoverBike.Hover + 0.9f;

    /// <summary>
    /// The runs at the trees within 120 m of a point, nearest first: at a trunk (wider than half a metre) from any of 8 sides, or at
    /// the lowest edge of a crown the bike's body reaches from outside it; each the point ridden at, the way back out from it, and
    /// how near its solid stands.
    /// </summary>
    IEnumerable<(Vector3 target, Vector3 away, float stop)> Runs(Vector3 around, bool trunks)
    {
        var near = _game.Zone.Streamer.SolidsNear(around, 120f, canopies: !trunks).ToList();
        if (trunks)
            return near.Where(n => n.solid.IsTrunk && n.solid.Fellable && n.solid.Extents.X > 0.25f).GroupBy(n => n.solid.Id).Select(g => g.First())
                .OrderBy(n => (n.solid.Center + n.offset).DistanceTo(around)).Take(4)
                .SelectMany(n => Enumerable.Range(0, 8).Select(k => (n.solid.Center + n.offset, Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f), n.solid.Extents.X)));
        var edges = new List<(Vector3 target, Vector3 away, float stop)>();
        foreach (var (s, off) in near.Where(n => n.solid.IsCanopy))
        {
            Vector3 middle = s.Center + off;
            Vector3? lowest = null;
            foreach (N.Vector3 p in _game.Zone.SpeciesOf(s.Plant).Canopy[s.Variant][s.Part])
            {
                Vector3 w = middle + s.Basis * new Vector3(p.X, p.Y, p.Z) * s.Scale;
                float up = w.Y - _game.Zone.GroundAt(w.X, w.Z).Y;
                if (up >= Low && up <= High && (lowest is not Vector3 l || w.Y < l.Y)) lowest = w;
            }
            Vector3 out_ = lowest is Vector3 e ? new Vector3(e.X - middle.X, 0f, e.Z - middle.Z) : Vector3.Zero;
            if (out_.LengthSquared() > 0.01f) edges.Add((lowest.Value, out_.Normalized(), 0.3f));
        }
        return edges.OrderBy(e => e.target.DistanceTo(around));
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
            _game.Survivor.StandUp();
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Survivor.PlaceOutside((v.Body.Position + N.Vector3.UnitY * 30f).ToGodot().ToNumerics());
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
        float top = _game.Zone.GroundAt(p.X, p.Z).Y;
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
        Vector3 from = v.Body.Position.ToGodot();
        float water = _game.Zone.Planet.Source.WaterLevel + 1f;
        var trunks = TrunksNear(from, 260f).Where(t => t.At.DistanceTo(from) > 30f && _game.Zone.GroundAt(t.At.X, t.At.Z).Y > water).ToList();
        if (trunks.Count == 0) return null;
        if (!heavy)
        {
            var canopied = trunks.Where(t => _game.Zone.Streamer.SolidsNear(t.At, 0.5f, canopies: true).Any(s => s.solid.IsCanopy && s.solid.Id == t.Id)).ToList();
            return canopied.Count == 0 ? null : canopied.MaxBy(t => t.Radius).At;
        }
        // A wood it breaks: no trunk under or round it thick enough to take its weight (one that is holds it, by the same rule).
        float weight = _game.Zone.Physics.WeightOf(v.Body);
        PhysicsRules.FloraData rule = _game.Zone.Physics.Rules.Flora;
        var open = trunks.Where(t => !play.RuinAt(_game.Zone.GroundAt(t.At.X, t.At.Z), 24f) && !trunks.Any(o => o.At.DistanceTo(t.At) < 45f && rule.Takes(o.Radius) >= weight)).ToList();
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
        var q = new PhysicsShapeQueryParameters3D { CollisionMask = Layers.Flora, Margin = 0.05f };
        var trees = new HashSet<long>();
        foreach (Node n in v.Binding.Collider.GetChildren())
        {
            if (n is not CollisionShape3D cs || cs.Shape == null || cs.Disabled) continue;
            q.Shape = cs.Shape;
            q.Transform = cs.GlobalTransform;
            var rest = space.GetRestInfo(q);
            if (rest.Count > 0 && rest["normal"].AsVector3().Y > 0.3f && _game.Zone.TreeAt(((Rid)rest["rid"], (int)rest["shape"]), out long tree, out float r) && r > 0f) trees.Add(tree);
        }
        return trees.Count;
    }

    /// <summary>What the hull's own shapes touch within a margin: each standing tree (its trunk), or anything else solid by its node.</summary>
    HashSet<string> Touching(Vessel v, float margin)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        var q = new PhysicsShapeQueryParameters3D { CollisionMask = Layers.VesselMask, Margin = margin, Exclude = new Godot.Collections.Array<Rid> { v.Binding.Collider.GetRid() } };
        var touching = new HashSet<string>();
        foreach (Node n in v.Binding.Collider.GetChildren())
        {
            if (n is not CollisionShape3D cs || cs.Shape == null || cs.Disabled) continue;
            q.Shape = cs.Shape;
            q.Transform = cs.GlobalTransform;
            foreach (Godot.Collections.Dictionary hit in space.IntersectShape(q, 16))
            {
                if (hit["collider"].AsGodotObject() is Node node) touching.Add(node.GetPath().ToString());
                else if (_game.Zone.TreeAt(((Rid)hit["rid"], (int)hit["shape"]), out long tree, out float r)) { if (r > 0f) touching.Add($"tree {tree} ({r:F2} m)"); }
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
        Put(v, new N.Vector3(spot.X, above, spot.Z), MathX.Yaw(MathX.Heading(v.Body.Rotation)), N.Vector3.Zero);
        TerrainStreamer streamer = _game.Zone.Streamer;
        int wait = 0;
        for (; wait < 900 && !(streamer.SolidsReady && streamer.CollidesAt(spot)); wait++)
        {
            Put(v, new N.Vector3(spot.X, above, spot.Z), v.Body.Rotation, N.Vector3.Zero); // held there while the ground and trees under it come in
            yield return 0;
        }
        foreach (int x in _drive.Wait(30)) yield return x;
        var before = TrunksNear(spot, 30f);
        var nearest = before.OrderBy(t => new Vector2(t.At.X - spot.X, t.At.Z - spot.Z).Length()).FirstOrDefault();
        GD.Print($"  ({name}, {v.Body.Mass / 1000f:F0} t: over {before.Count} trees within 30 m, the one under it {nearest.Radius:F2} m thick (takes {_game.Zone.Physics.Rules.Flora.Takes(nearest.Radius) / 1000f:F0} kN, it weighs {weight / 1000f:F0} kN), {above - _game.Zone.GroundAt(spot.X, spot.Z).Y:F0} m up, streamed in {wait / 60f:F1} s)");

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
            float agl = v.Body.Position.Y - feet - _game.Zone.GroundAt(v.Body.Position.X, v.Body.Position.Z).Y;
            float wanted = agl > 8f ? -3f : -1f, vy = v.Body.Velocity.Y;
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
        Vector3 at = v.Body.Position.ToGodot();
        float over = at.Y - feet - _game.Zone.GroundAt(at.X, at.Z).Y;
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
            Check(_game.Zone.Trees.Stumps > 0, $"{name}: the trees it broke leave what harvesting leaves: {_game.Zone.Trees.Stumps} stumps, their trunks and crowns fallen");
            Check(broke > 0 && worstBreaking < 16.7,
                $"{name}: no frame a tree breaks or falls in goes over the budget in CPU time: worst {worstBreaking:F1} ms (frame {worstAt} of {breakingFrames}), {broke} trees (budget 16.7; headless)");
        }
        else
            Check(ctl.Frozen && TreesInHull(v) == 0,
                $"{name}: let down on a {nearest.Radius:F2} m tree's crown, it ends {(onTree.Count > 0 ? "landed on it, its gear on the crown" : over < 3f ? "clear of it, landed on the ground" : "landed resting in it")}, never held up neither flying nor landed ({how})");
    }
}
