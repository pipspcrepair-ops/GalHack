using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Construction;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>The vessels' cases: each kind the player can set down whole, flown or driven by a seated pilot through the same knocks.</summary>
public partial class VehicleGroundTest
{
    /// <summary>The deepest a vessel's collision shapes may go into anything solid, m.</summary>
    const float VesselTolerance = 0.1f;

    /// <summary>The big flyer of <see cref="Kinds"/>: a hull bigger than any roof.</summary>
    LibraryEntry _bigFlyer;

    /// <summary>The kinds the player can have: the smallest flyer, the smallest hover craft, the biggest flyer.</summary>
    List<LibraryEntry> Kinds()
    {
        var all = _game.Menu.Root.Blueprints.Library.Starters;
        var flyers = all.Where(e => e.Plan.Mode == CoreMode.Flight).OrderBy(e => e.Plan.Count).ToList();
        _bigFlyer = flyers.Count > 1 ? flyers[^1] : null;
        return new[] { flyers.FirstOrDefault(), all.Where(e => e.Plan.Mode == CoreMode.Hover).OrderBy(e => e.Plan.Count).FirstOrDefault(), _bigFlyer }
            .Where(e => e != null).ToList();
    }

    /// <summary>How far any of the vessel's collision shapes are into anything solid (the ground's own collision, a place's blocks, another hull), m, by the engine's own contact query.</summary>
    float Sunk(Vessel v)
    {
        CollisionObject3D self = v.Binding.Collider;
        var shapes = new List<(Shape3D, Transform3D)>();
        foreach (Node n in self.GetChildren())
            if (n is CollisionShape3D cs && cs.Shape != null && !cs.Disabled) shapes.Add((cs.Shape, cs.GlobalTransform));
        return Separation(shapes, self.GetRid());
    }

    /// <summary>
    /// How far a set of shapes must move to be clear of every collision shape it overlaps on the layers asked for (the ground's,
    /// a place's blocks, hulls; or the flora's), m, by the engine's own contact query: the deepest contact's way out, out the top
    /// first where it is in a floor, a pass at a time until nothing overlaps by more than 5 mm. (A single contact's depth
    /// overstates it: a mesh of blocks offers a long way out sideways at every seam.)
    /// </summary>
    float Separation(IReadOnlyList<(Shape3D shape, Transform3D at)> shapes, Rid? self, uint mask = Layers.World | Layers.Hull)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        Vector3 moved = Vector3.Zero;
        for (int pass = 0; pass < 8; pass++)
        {
            Vector3 push = Vector3.Zero, up = Vector3.Zero;
            float deepest = 0.005f, deepestUp = 0.005f;
            foreach (var (shape, at) in shapes)
            {
                var q = new PhysicsShapeQueryParameters3D
                {
                    Shape = shape, Transform = new Transform3D(at.Basis, at.Origin + moved), CollisionMask = mask, Margin = 0f,
                };
                if (self is Rid rid) q.Exclude = new Godot.Collections.Array<Rid> { rid };
                var points = space.CollideShape(q, 16);
                for (int i = 0; i + 1 < points.Count; i += 2)
                {
                    Vector3 way = points[i + 1] - points[i];
                    float depth = way.Length();
                    if (way.Y > 0.7f * depth && depth > deepestUp) { deepestUp = depth; up = way; }
                    if (depth > deepest) { deepest = depth; push = way; }
                }
            }
            if (up != Vector3.Zero) push = up;
            if (push == Vector3.Zero) break;
            moved += push;
        }
        return moved.Length();
    }

    sealed class Hull
    {
        public float Sunk;
        /// <summary>What the craft was doing when it was deepest in, for a failure to say.</summary>
        public string Deepest = "";
        public int Ticks;
    }

    IEnumerable<int> ObserveHull(Vessel v, Hull w, int ticks, Func<bool> done = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return 0;
            w.Ticks++;
            if (i % 2 == 0 && Sunk(v) is float sunk && sunk > w.Sunk)
            {
                w.Sunk = sunk;
                VesselController c = v.Controller;
                w.Deepest = $"{w.Ticks} ticks into the case: frozen {c?.Frozen}, settling {c?.Settling}, gear attached {c?.Gear?.Attached}, tossed {v.Body.Tossed:F1}, "
                    + $"{v.Body.WorldVelocity.Length():F1} m/s, up {MathX.Up(v.Body.WorldRotation)}";
            }
            if (done != null && i > 5 && done()) yield break;
        }
    }

    /// <summary>At rest again: landed, or still in the air under its own power.</summary>
    static bool Resting(Vessel v) => v.Controller == null || v.Controller.Frozen || v.Body.WorldVelocity.Length() < 0.3f && v.Body.WorldAngularVelocity.Length() < 0.05f;

    /// <summary>The pilot still seated takes the controls: a flyer lifts off and climbs, a hover craft runs along the ground.</summary>
    IEnumerable<int> Operable(Vessel v, string mode, string what, Hull w)
    {
        for (int t = 0; t < 600 && !Resting(v); t++) yield return 0;
        if (v.Controller == null)
        {
            Check(false, $"{mode}, {v.Name}, {what}: broken to a wreck ({v.Body.Damage:F0} damage, {v.Structure.Count} blocks left): nothing left to fly");
            yield break;
        }
        bool seated = _game.Survivor.Seated == v;
        N.Vector3 from = v.Body.WorldPosition;
        float high = v.AboveGround;
        bool hover = v.Structure.Mode == CoreMode.Hover;
        Key key = hover ? Key.W : Key.Space;
        _game.Controls.Hold(key);
        int took = -1;
        for (int t = 0; t < 120; t++)
        {
            foreach (int x in ObserveHull(v, w, 1)) yield return x;
            N.Vector3 now = v.Body.WorldPosition;
            if (took < 0 && (hover ? new Vector2(now.X - from.X, now.Z - from.Z).Length() > 1f : now.Y - from.Y > 1f)) took = t;
        }
        _game.Controls.Hold(key, false);
        N.Vector3 to = v.Body.WorldPosition;
        float ran = new Vector2(to.X - from.X, to.Z - from.Z).Length(), rose = to.Y - from.Y;
        bool moved = hover ? ran > 4f : rose > 3f;
        string way = "forward";
        if (hover && !moved)
        {
            // Nose against something it came to rest facing (a rock, a trunk): the driver backs off it, as anyone would.
            from = v.Body.WorldPosition;
            _game.Controls.Hold(Key.S);
            foreach (int x in ObserveHull(v, w, 120)) yield return x;
            _game.Controls.Hold(Key.S, false);
            to = v.Body.WorldPosition;
            ran = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            moved = ran > 4f;
            way = "in reverse";
        }
        if (!moved)
            GD.Print($"  (stuck: frozen {v.Controller?.Frozen}, settling {v.Controller?.Settling}, asleep {v.Body.Asleep}, tossed {v.Body.Tossed:F1}, kind {v.Body.Kind}, motion {v.Body.Motion}, flight {(v.Flight != null)}, "
                + $"input {v.Flight?.Input.Move}, can lift {v.Stats?.CanLiftOff}, pilot {v.Roles.Pilot}, message '{v.Controller?.ConsoleMessage}', velocity {v.Body.WorldVelocity}, up {MathX.Up(v.Body.WorldRotation)}, hover grounded {v.Controller?.Hover?.Grounded} clearance {v.Controller?.Hover?.Clearance:F2} slope refused {v.Controller?.Hover?.SlopeRefused} steepest {v.Controller?.Hover?.SteepestAhead:F0}, on floor {v.Body.OnFloor}, seated {_game.Survivor.Seated == v}, sunk now {Sunk(v):F2}, damage {v.Body.Damage:F2}, "
                + $"{v.Spec?.Thrusters.Count} thrusters, {v.Structure.Count} blocks, parked on {v.Body.DockedTo?.Kind.ToString() ?? "nothing"}, underfoot {v.Body.Underfoot?.Kind.ToString() ?? "nothing"})");
        Check(seated && _game.Survivor.Seated == v && moved && w.Sunk < VesselTolerance,
            $"{mode}, {v.Name}, {what}: deepest {w.Sunk * 100f:F1} cm into anything solid (tolerance {VesselTolerance * 100f:F0} cm{(w.Sunk >= VesselTolerance ? $"; {w.Deepest}" : "")}); the pilot still seated (pilot role: {v.Roles.Pilot}), under its own power it {(hover ? $"runs {ran:F1} m {way}" : $"climbs {rose:F1} m")} in two seconds, moving a metre {(took >= 0 ? $"{took / 60f:F2} s" : "never")} after the input");
        // Set down again for the next case, on the ground under it (flown down at full tilt over a place it once wrecked itself on a roof).
        if (!hover)
        {
            N.Vector3 p = v.Body.WorldPosition;
            Riding.Move(v.Body, null);
            v.Controller.PlaceLanded(v.Body, new N.Vector3(p.X, _game.Zone.Grounds.Natural(p.X, p.Z) + v.Body.Shape.FeetBelowOrigin + 1.5f, p.Z), MathX.Heading(v.Body.WorldRotation));
            v.Binding.Teleport();
        }
        else
        {
            _game.Controls.Hold(Key.S);
            foreach (int x in _drive.Wait(45)) yield return x;
            _game.Controls.Hold(Key.S, false);
        }
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// Between cases the knocks' damage is put right (as Creative builds and repairs, free), so each case starts from a
    /// whole vessel: a chair or the lift thrusters broken by the last crash is fair damage, not what is checked here.
    /// </summary>
    Hull Mend(Vessel v, GalHack.Structures.Structure plan)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            int placed = 0;
            foreach (var (p, b) in plan.Blocks())
                if (!v.Structure.Has(p) && Building.Place(v.Structure, p, b, Claim.Sleepers) == PlaceError.None) placed++;
            if (placed == 0) break;
        }
        foreach (var (p, _) in v.Structure.Blocks().ToList())
            if (Building.IsDamaged(v.Structure, p)) Building.Repair(v.Structure, p, 1f);
        v.ApplyEdits();
        if (_game.Survivor.Seated != v) _game.Survivor.Sit(v);
        return new Hull();
    }

    /// <summary>Sets the hull somewhere, as a knock or a placement would, and lets it go.</summary>
    static void Put(Vessel v, N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Riding.Move(v.Body, null);
        v.Body.InParentPosition = position;
        v.Body.InParentRotation = rotation;
        v.Body.InParentVelocity = velocity;
        v.Body.InParentAngularVelocity = N.Vector3.Zero;
        v.Controller?.Wake(v.Body);
        v.Binding.Teleport();
    }

    IEnumerable<int> Vessels(string mode)
    {
        foreach (LibraryEntry e in Kinds())
        {
            GD.Print($"-- {mode}: {e.Name} ({e.Plan.Count} blocks, {e.Plan.Mode}) --");
            Vessel v = null;
            foreach (int x in SetDown(e, r => v = r)) yield return x;
            if (!Check(v != null && v.Flight != null, $"{mode}: the {e.Name} set down whole{(v == null ? $" ({_game.Builder.Verdict})" : "")}")) continue;
            GD.Print($"  (tested at {v.Body.WorldPosition.X:F1}, {v.Body.WorldPosition.Z:F1}, heading {Mathf.RadToDeg(MathX.Heading(v.Body.WorldRotation)):F0}°)"); // (what it meets is the spot's: two runs are alike only on one)
            Check(_game.Survivor.Sit(v), $"{mode}, {v.Name}: in its seat");
            foreach (int x in _drive.Wait(10)) yield return x;
            Vector3 fwd = new Basis(Vector3.Up, MathX.Heading(v.Body.WorldRotation)) * Vector3.Forward;
            N.Vector3 f = fwd.ToNumerics();
            N.Quaternion level = MathX.Yaw(MathX.Heading(v.Body.WorldRotation));
            float feet = v.Body.Shape.FeetBelowOrigin;

            // The owner's case first: flown into the ground under its own thrust by a seated pilot's keys (a small flyer):
            // nose first at a steep angle, belly first, and skidding in shallow, pressing into the ground a second after.
            if (e != _bigFlyer && v.Structure.Mode == CoreMode.Flight)
                foreach (var (what, pitch, up, keys) in new[] { ("flown nose first into the ground at 60°", -1.05f, 30f, new[] { Key.W, Key.Ctrl }), ("flown belly first into the ground", 0f, 25f, new[] { Key.Ctrl }), ("flown skidding into the ground at a shallow angle", -0.15f, 6f, new[] { Key.W, Key.Ctrl }) })
                {
                    if (v.Controller == null) goto wrecked;
                    var hit = Mend(v, e.Plan);
                    N.Vector3 p = v.Body.WorldPosition;
                    Put(v, new N.Vector3(p.X, _game.Zone.Grounds.Natural(p.X, p.Z) + feet + up, p.Z), N.Quaternion.Normalize(level * MathX.AxisAngle(N.Vector3.UnitX, pitch)), N.Vector3.Zero);
                    foreach (Key k in keys) _game.Controls.Hold(k);
                    float fastest = 0f;
                    int pressed = 0;
                    for (int t = 0; t < 600 && pressed < 60; t++)
                    {
                        foreach (int x in ObserveHull(v, hit, 1)) yield return x;
                        if (v.Controller == null) break; // broken to a wreck in the crash: Operable says so
                        fastest = MathF.Max(fastest, v.Body.WorldVelocity.Length());
                        if (pressed > 0 || v.AboveGround < feet + 0.6f || v.Controller.Frozen) pressed++;
                    }
                    foreach (Key k in keys) _game.Controls.Hold(k, false);
                    GD.Print($"  ({mode}, {v.Name} {what}: up to {fastest:F0} m/s, then pressed into the ground for a second)");
                    foreach (int x in Operable(v, mode, what, hit)) yield return x;
                }

            // Dropped from a height, engines idle.
            if (v.Controller == null) goto wrecked;
            var w = Mend(v, e.Plan);
            Put(v, v.Body.WorldPosition + N.Vector3.UnitY * 20f, level, N.Vector3.Zero);
            foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
            foreach (int x in Operable(v, mode, "dropped from 20 m", w)) yield return x;

            // Into the ground at speed.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            Put(v, v.Body.WorldPosition + N.Vector3.UnitY * 8f, level, f * 25f - N.Vector3.UnitY * 18f);
            foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
            foreach (int x in Operable(v, mode, "a crash into the ground at 31 m/s", w)) yield return x;

            // A steep hit: nose down at 50°.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            N.Quaternion nose = N.Quaternion.Normalize(level * MathX.AxisAngle(N.Vector3.UnitX, -0.87f));
            Put(v, v.Body.WorldPosition + N.Vector3.UnitY * 10f, nose, f * 10f - N.Vector3.UnitY * 20f);
            foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
            foreach (int x in Operable(v, mode, "a steep hit, nose down at 50°", w)) yield return x;

            // Placed partly in the ground: set down landed with its keel a metre under.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            N.Vector3 at = v.Body.WorldPosition;
            float ground = _game.Zone.Grounds.Natural(at.X, at.Z);
            Riding.Move(v.Body, null);
            v.Controller.PlaceLanded(v.Body, new N.Vector3(at.X, ground + feet - 1f, at.Z), MathX.Heading(v.Body.WorldRotation));
            v.Binding.Teleport();
            foreach (int x in ObserveHull(v, w, 30)) yield return x;
            foreach (int x in Operable(v, mode, "placed with its keel 1 m in the ground", w)) yield return x;

            // Against a place's blocks (the small ones: a large hull is bigger than any roof): dropped onto them, and set down partly in them.
            if (_placeTop is Vector3 top && e != _bigFlyer && v.Controller != null)
            {
                w = Mend(v, e.Plan);
                Put(v, top.ToNumerics() + N.Vector3.UnitY * (feet + 3f), level, N.Vector3.Zero);
                foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
                foreach (int x in Operable(v, mode, "dropped 3 m onto a place's blocks", w)) yield return x;
                if (v.Controller == null) goto wrecked;
                w = Mend(v, e.Plan);
                Riding.Move(v.Body, null);
                v.Controller.PlaceLanded(v.Body, top.ToNumerics() + N.Vector3.UnitY * (feet - 0.4f), MathX.Heading(v.Body.WorldRotation));
                v.Binding.Teleport();
                foreach (int x in ObserveHull(v, w, 30)) yield return x;
                foreach (int x in Operable(v, mode, "placed 0.4 m into a place's blocks", w)) yield return x;
            }
            // A crash that broke it to a wreck (no power left to fly) ends its cases: Operable said so.
            wrecked:

            _game.Survivor.StandUp();
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Survivor.PlaceOutside((v.Body.WorldPosition + N.Vector3.UnitY * 30f).ToGodot().ToNumerics());
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
    }

    /// <summary>Creative's PLACE: the whole starter set down on level ground just ahead of you.</summary>
    IEnumerable<int> SetDown(LibraryEntry e, Action<Vessel> result)
    {
        float radius = 0.5f * new Vector2(e.Size.X, e.Size.Z).Length();
        var play = new Playthrough(_game);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector3 spot = play.FlatSpot(_game.Survivor.WorldFeet, 60f + 40f * attempt, attempt * 1.3f, 0.5f + attempt * 0.5f, span: MathF.Max(14f, radius));
            float yaw = attempt * 0.9f;
            Vector3 ahead = new Basis(Vector3.Up, yaw) * Vector3.Forward;
            Vector3 stand = spot - ahead * (radius + 4f);
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            _game.Survivor.Yaw = yaw;
            _game.Survivor.Pitch = 0f;
            foreach (int x in _drive.Wait(30)) yield return x;
            WholePlacement job = _game.Builder.PlaceWhole(e.Plan);
            for (int t = 0; t < 600 && !job.Done; t++) yield return 0;
            foreach (int x in _drive.Wait(20)) yield return x;
            if (job.Vessel != null)
            {
                for (int t = 0; t < 300 && (job.Vessel.PendingShapes > 0 || job.Vessel.View.Waiting > 0); t++) yield return 0;
                result(job.Vessel);
                yield break;
            }
            GD.Print($"  ({e.Name} would not go down near {spot}: {job.Why})");
        }
    }
}
