using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A craft's straight leg, made clear before it is flown or ridden: at 50 m/s anything standing on it wrecks the craft, and what is
/// judged after that is the wreck. How far the leg goes is the craft's own (the game's flight law run on its own figures), and what
/// stands on it is what the hull would meet there (the world's own collision, streamed in along it). And what the craft met on it,
/// for a failure to name.
/// </summary>
public partial class BlueprintTest
{
    /// <summary>Room left either side of the hull and past where it stops, m: it drifts a little, and creeps back to within 1.5 m of its line.</summary>
    const float Beside = 2f, Beyond = 5f;

    /// <summary>What the craft under test met since its leg began (a cause each, the first few), and whether anyone listens.</summary>
    readonly List<string> _met = new();
    Vessel _onLeg;

    /// <summary>How far W held for so many ticks and then let go carries a craft, m: the game's flight law on the craft's own figures.</summary>
    float RunOut(Vessel v, int ticks)
    {
        var where = new FlightConditions(v.Stats.PlanetGravity, true);
        FlightState s = FlightState.At(Basis.Identity) with { Seat = v.ChairBasis };
        float dt = 1f / Engine.PhysicsTicksPerSecond, ran = 0f;
        for (int i = 0; i < ticks || i < ticks + 1800 && s.Velocity.Length() > 0.05f; i++)
        {
            FlightModel.Step(ref s, i < ticks ? PilotInput.Hands(Vector3.Forward) : PilotInput.LetGo, v.Stats, where, _game.Zone.Data.Handling, dt);
            ran += s.Velocity.Length() * dt;
        }
        return ran;
    }

    /// <summary>The way W takes a craft, level.</summary>
    static Vector3 Ahead(Vessel v) => (-(v.Body.InParentRotation.ToBasis() * v.ChairBasis).Z with { Y = 0f }).Normalized();

    /// <summary>The eighths of a turn a leg is looked for at: straight on, then an eighth either side, on round.</summary>
    static readonly int[] Eighths = { 0, -1, 1, -2, 2, -3, 3, 4 };

    static Vector3 Turned(Vector3 way, int eighths) => way.Rotated(Vector3.Up, eighths * MathF.Tau / 8f);

    /// <summary>How long W is held on a craft's leg, ticks: a flyer's, a hover craft's.</summary>
    static int Held(CoreMode mode) => mode == CoreMode.Hover ? 120 : 60;

    /// <summary>How far a flyer climbs before its leg, m (<see cref="Fly"/>'s take-off).</summary>
    const float Climb = 8f;

    /// <summary>
    /// Set-up (printed): the craft set down whole by PLACE where some way out has nothing fixed on it for as far as its leg goes. In a
    /// hollow or a street with none, it is taken up again and set down farther on, up to eight spots; the last is kept, and its leg's own
    /// check names what stands there.
    /// </summary>
    IEnumerable<int> PlaceWithLeg(GalHack.Structures.Structure plan, Action<Vessel, string> placed)
    {
        Vessel v = null;
        string why = null;
        for (int spot = 0; spot < 8; spot++)
        {
            foreach (int x in new Playthrough(_game).PlaceWhole(plan, (at, refused) => (v, why) = (at, refused))) yield return x;
            if (v == null || plan.Mode == CoreMode.Base || spot == 7) break;
            var inWay = new List<string>();
            foreach (int eighths in Eighths)
            {
                List<string> fixedThere = null;
                foreach (int x in Sweep(v, Turned(Ahead(v), eighths), RunOut(v, Held(plan.Mode)), plan.Mode == CoreMode.Hover ? 0f : Climb, (stands, _) => fixedThere = stands)) yield return x;
                if (fixedThere.Count == 0) { inWay.Clear(); break; }
                inWay.Add($"{eighths * 45}°: {fixedThere[0]}");
            }
            if (inWay.Count == 0) break;
            GD.Print($"    (set-up: {plan.Name} taken up and set down farther on: no way out of {v.Body.InParentPosition:F0} for its leg: {string.Join("; ", inWay)})");
            _game.Zone.Remove(v);
            v = null;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        placed(v, why);
    }

    /// <summary>
    /// Set-up (printed): a leg ahead of the craft with nothing on it for as far as W held for its time carries it. Straight on if
    /// it can be: what grows or lies loose there is felled, as a builder clears a strip. Something fixed there (a building, rising
    /// ground, a hole) can't be: the craft is turned, by the pilot's own stick, to the first of eight ways without. A SET-UP MISS names
    /// what stands in each. Its bank is filled for it: started at a twentieth, a heavy craft browns out as it brakes and coasts on past
    /// what its figures say.
    /// </summary>
    IEnumerable<int> ClearLeg(Vessel v, Action<bool> found)
    {
        string name = v.Structure.Name;
        float run = RunOut(v, Held(v.Structure.Mode));
        Vector3 first = Ahead(v);
        var inWay = new List<string>();
        bool clear = false;
        foreach (int eighths in Eighths)
        {
            Vector3 way = Turned(first, eighths);
            List<string> fixedThere = null;
            foreach (int x in Sweep(v, way, run, 0f, (stands, _) => fixedThere = stands)) yield return x;
            if (fixedThere.Count == 0 && eighths != 0)
            {
                // By the mouse, as a pilot comes round; then looked at again along where the nose really points.
                var pilot = new Pilot(_game, _drive);
                for (int i = 0, steady = 0; i < 1200 && steady < 20; i++)
                {
                    _game.Controls.Hold(Key.W, v.Controller.Frozen); // (parked, a craft wakes to thrust, never to a turn: VesselController.TryWake)
                    pilot.Aim(v, (-v.Body.InParentRotation.ToBasis().Z).Rotated(Vector3.Up, Ahead(v).SignedAngleTo(way, Vector3.Up))); // (it aims the hull's nose; the chair may face another way)
                    steady = Ahead(v).AngleTo(way) < 0.03f && v.Body.InParentAngularVelocity.Length() < 0.02f ? steady + 1 : 0;
                    yield return 0;
                }
                _game.Controls.ReleaseAll();
                _game.Controls.Look = Vector2.Zero;
                foreach (int x in _drive.Wait(30)) yield return x;
                if (Ahead(v).AngleTo(way) is var off and > 0.1f) fixedThere.Add($"nothing, but the craft came round {Mathf.RadToDeg(off):F0}° short of it in 20 s");
            }
            int felled = 0;
            for (int pass = 0; pass < 4 && fixedThere.Count == 0; pass++) // (a tree felled can bare a piece of the next)
            {
                Dictionary<long, Vector3> grows = null;
                foreach (int x in Sweep(v, Ahead(v), run, 0f, (stands, loose) => (fixedThere, grows) = (stands, loose))) yield return x;
                if (fixedThere.Count > 0) break;
                if (grows.Count == 0)
                {
                    GD.Print($"    (set-up: {name}'s leg, {run:F0} m from its own thrust and brakes: {(eighths == 0 ? "straight on" : $"turned {eighths * 45}° from {string.Join("; ", inWay)}")}, {felled} trees and boulders felled off it; its bank filled)");
                    clear = true;
                    break;
                }
                if (pass == 3) { fixedThere.Add($"{grows.Count} plants still there, felled three times over"); break; }
                foreach (var (id, at) in grows) if (_game.Zone.Fell(id, at)) felled++;
                yield return 0;
            }
            if (clear)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                break;
            }
            inWay.Add($"{eighths * 45}°: {string.Join(", ", fixedThere.Distinct().Take(3))}");
        }
        found(Check(clear, $"{name}: nothing stands on the leg it is to take, {run:F0} m by its own thrust and brakes{(clear ? "" : $": SET-UP MISS, no way clear round {v.Body.InParentPosition}: {string.Join("; ", inWay)}")}"));
    }

    /// <summary>
    /// What a hull would meet along a way: the collision streamed in along it, as it is round a sleeper who gets there, and the hull's own
    /// box laid along it, a flyer's at the height it holds, a hover craft's over the ground it follows. What is fixed there, by name,
    /// and what grows there (id, where). <paramref name="rise"/>: how far over where it is now it will take the leg, m.
    /// </summary>
    IEnumerable<int> Sweep(Vessel v, Vector3 way, float run, float rise, Action<List<string>, Dictionary<long, Vector3>> found)
    {
        const float Step = 4f;
        SurfaceZone zone = _game.Zone;
        TerrainStreamer ground = zone.Streamer;
        bool hover = v.Structure.Mode == CoreMode.Hover;
        Vector3 at = v.Body.InParentPosition.ToGodot() + Vector3.Up * rise, right = way.Cross(Vector3.Up).Normalized();
        // The hull's box along the way and across it, from its own blocks.
        var (lo, hi) = v.Structure.Bounds();
        N.Vector3 half = N.Vector3.One * 0.5f * v.Structure.Grid.CellSize, a = StructureBridge.CellCenter(v.Structure, lo) - half, b = StructureBridge.CellCenter(v.Structure, hi) + half;
        var corners = Enumerable.Range(0, 8).Select(k => v.ToWorld(new N.Vector3((k & 1) == 0 ? a.X : b.X, (k & 2) == 0 ? a.Y : b.Y, (k & 4) == 0 ? a.Z : b.Z)) - v.Body.InParentPosition.ToGodot()).ToList();
        float left = corners.Min(c => c.Dot(right)) - Beside, wide = corners.Max(c => c.Dot(right)) + Beside;
        float tail = corners.Min(c => c.Dot(way)), nose = corners.Max(c => c.Dot(way)) + run + Beyond;
        float under = corners.Min(c => c.Y), over = corners.Max(c => c.Y);

        // Its collision, streamed as round anyone who stood along it.
        var points = new List<TerrainStreamer.Interest>();
        int columns = 1 + (int)MathF.Ceiling(MathF.Max(-left, wide) / 16f);
        for (float d = 0f; d < nose + 16f; d += 16f) points.Add(new TerrainStreamer.Interest(at + way * d, columns, Still: true, Key: ulong.MaxValue - (ulong)points.Count));
        var was = ground.Interests;
        ground.Interests = () => was().Concat(points).ToList();
        bool live = false;
        for (int t = 0; t < 1200 && !live; t++)
        {
            yield return 0;
            live = ground.Arrivals.Pending == 0 && points.All(p => ground.CollisionAround(p.At, columns));
        }
        var stands = new List<string>();
        var grows = new Dictionary<long, Vector3>();
        if (!live) stands.Add("ground whose collision hasn't come in after 20 s");

        PhysicsDirectSpaceState3D space = zone.GetWorld3D().DirectSpaceState;
        var box = new BoxShape3D();
        float steepest = MathF.Tan(Mathf.DegToRad(zone.Physics.Rules.Hover.MaxSlope)), length = nose - run - Beyond - tail;
        var place = new Playthrough(_game);
        for (float d = tail; d < nose; d += Step)
        {
            Vector3 middle = at + way * (d + Step / 2f) + right * (left + wide) / 2f;
            float bottom = at.Y + under - 1f, top = at.Y + over + 1f;
            if (hover)
            {
                float natural = zone.Grounds.Natural(middle.X, middle.Z);
                (bottom, top) = (natural + 0.3f, natural + 2f * v.Stats.RideHeight + over - under + 1f); // it bobs up to twice its ride height as it starts
                // The ground it rides: no steeper than it climbs, over its own length, and no hole in it.
                foreach (float side in new[] { left, (left + wide) / 2f, wide })
                {
                    Vector3 p = at + way * d + right * side, q = p + way * length;
                    float grade = (zone.Grounds.Natural(q.X, q.Z) - zone.Grounds.Natural(p.X, p.Z)) / length;
                    if (MathF.Abs(grade) > steepest) stands.Add($"ground {(grade > 0f ? "rising" : "falling")} {Mathf.RadToDeg(MathF.Atan(MathF.Abs(grade))):F0}° {d:F0} m on");
                }
                if (place.Hollowed(middle, (wide - left) / 2f)) stands.Add($"a hole {d:F0} m on");
            }
            foreach (var site in zone.Planet.Pois)
                if (zone.Places.PlaceOf(site) is not { Ready: true } && zone.Places.DistanceTo(site, middle) <= (wide - left) / 2f) stands.Add($"{site.Name}, not built yet, {d:F0} m on");
            box.Size = new Vector3(wide - left, top - bottom, Step);
            var query = new PhysicsShapeQueryParameters3D { Shape = box, Transform = new Transform3D(new Basis(right, Vector3.Up, -way), middle with { Y = (bottom + top) / 2f }), CollisionMask = Layers.VesselMask };
            foreach (var hit in space.IntersectShape(query, 512))
            {
                if (hit["collider"].AsGodotObject() is Node n)
                {
                    if (n == v.Node || v.Node.IsAncestorOf(n) || hover && n.GetParent() == ground) continue; // (a hover craft's ground is judged by its slope)
                    stands.Add($"{(n.GetParent() == ground ? "the ground" : n.GetPath())} {d:F0} m on");
                }
                else if (Grown(hit["rid"].AsRid(), (int)hit["shape"], out FloraSolid s, out long id)) grows[id] = s.Id == id ? s.Center : middle;
            }
        }
        ground.Interests = was;
        found(stands, grows);
    }

    /// <summary>The tree or boulder a shape of the flora's is (a crown its tree's), if it still stands.</summary>
    bool Grown(Rid body, int shape, out FloraSolid solid, out long id)
    {
        bool stands = _game.Zone.Streamer.SolidHit(body, shape, out solid);
        id = solid.Id;
        if (stands && solid.Extents != Vector3.Zero) return true;
        // A crown over from the next column: its tree by where it stands.
        if (!_game.Zone.TreeAt((body, shape), out FloraTree tree)) return false;
        id = tree.Id;
        return !_game.Zone.Planet.Felled.Contains(id);
    }

    /// <summary>What stands within a hull's own box, or over it as far as this, by name and by how far over its middle (for a take-off held down to name).</summary>
    string Over(Vessel v, float rise)
    {
        var (lo, hi) = v.Structure.Bounds();
        N.Vector3 half = N.Vector3.One * 0.5f * v.Structure.Grid.CellSize, a = StructureBridge.CellCenter(v.Structure, lo) - half, b = StructureBridge.CellCenter(v.Structure, hi) + half;
        var box = new BoxShape3D { Size = (b - a).ToGodot() + Vector3.Up * rise };
        var at = new Transform3D(v.Body.InParentRotation.ToBasis(), v.ToWorld((a + b) / 2f) + Vector3.Up * rise / 2f);
        var there = new List<string>();
        foreach (var hit in _game.Zone.GetWorld3D().DirectSpaceState.IntersectShape(new PhysicsShapeQueryParameters3D { Shape = box, Transform = at, CollisionMask = Layers.VesselMask }, 64))
            if (hit["collider"].AsGodotObject() is Node n) { if (n != v.Node && !v.Node.IsAncestorOf(n)) there.Add(n.GetPath()); }
            else if (Grown(hit["rid"].AsRid(), (int)hit["shape"], out FloraSolid s, out long id)) there.Add($"{(PhysicsServer3D.BodyGetCollisionLayer(hit["rid"].AsRid()) == Layers.Canopy ? "the crown of " : "")}a {s.Kind} {id}, {s.Extents * 2f:F1} m, its middle {(PhysicsServer3D.BodyGetState(hit["rid"].AsRid(), PhysicsServer3D.BodyState.Transform).AsTransform3D() * s.Center - v.Body.InParentPosition.ToGodot()):F1} from the craft's");
        return there.Count == 0 ? "nothing over it" : "over it " + string.Join(", ", there.Distinct().Take(6));
    }

    /// <summary>From here what this craft meets is kept, for a failure to name (none: no one listens).</summary>
    void Listen(Vessel v)
    {
        if (_onLeg != null) _game.Zone.Physics.Impact -= Met;
        _onLeg = v;
        _met.Clear();
        if (v != null) _game.Zone.Physics.Impact += Met;
    }

    void Met(ImpactInfo i)
    {
        if (i.Body != _onLeg.Body && i.Other != _onLeg.Body || _met.Count >= 4) return;
        string what = i.Body == _onLeg.Body ? i.Other?.Label : i.Body.Label;
        if (what == null)
        {
            var query = new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = 0.5f }, Transform = new Transform3D(Basis.Identity, i.Point.ToGodot()), CollisionMask = Layers.VesselMask };
            what = $"{i.Surface}";
            foreach (var hit in _game.Zone.GetWorld3D().DirectSpaceState.IntersectShape(query, 8))
                if (hit["collider"].AsGodotObject() is Node n) { if (n != _onLeg.Node && !_onLeg.Node.IsAncestorOf(n)) { what = n.GetPath(); break; } }
                else if (Grown(hit["rid"].AsRid(), (int)hit["shape"], out FloraSolid s, out _)) { what = $"a {s.Kind} {s.Extents.Y * 2f:F0} m high"; break; }
        }
        _met.Add($"{what} at {i.Speed:F0} m/s, {i.Damage:F0} damage");
    }

    /// <summary>The craft came through whole, its sleeper alive in the chair: on a cleared leg a craft that loses a block hit something, however soon it stopped.</summary>
    bool Whole(Vessel v, int blocks) => v.Structure.BlockCount == blocks && !_game.Suit.Dead && _game.Survivor.Seated == v;

    /// <summary>What went wrong on the leg, for a failure's text: what the hull met, blocks lost, and the sleeper out of the chair or dead, and of what. Empty when nothing did.</summary>
    string Trouble(Vessel v, int blocks)
    {
        var said = new List<string>();
        if (_met.Count > 0) said.Add("it met " + string.Join(", then ", _met));
        if (v.Structure.BlockCount < blocks) said.Add($"{blocks - v.Structure.BlockCount} of its {blocks} blocks lost");
        if (v.Power.Supply < 0.995) said.Add($"its bank gives {v.Power.Supply:P0} of what it asks");
        if (_game.Suit.Dead) said.Add($"the sleeper is dead: {_game.Suit.Sim.Player.DeathCause}");
        else if (_game.Survivor.Seated != v) said.Add("the sleeper is out of its chair, alive");
        return said.Count == 0 ? "" : $" ({string.Join("; ", said)})";
    }
}
