using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Construction;
using Slice.Places;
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
        _bigFlyer = flyers.Find(e => e.File == "frigate.gbp"); // (by name: what is known of this scene is of that one, not of the wide one, seven times its blocks)
        return new[] { flyers.FirstOrDefault(), all.Where(e => e.Plan.Mode == CoreMode.Hover).OrderBy(e => e.Plan.Count).FirstOrDefault(), _bigFlyer }
            .Where(e => e != null).ToList();
    }

    /// <summary>How deep the vessel is in anything solid (the ground, a place's blocks, another hull), m (<see cref="Into"/>).</summary>
    float Sunk(Vessel v) => Into(HullSolids.Standing(v.HullShapes), v.Binding.Collider.GetRid());

    /// <summary>Whether a craft is a piece that broke off another.</summary>
    static bool Broke(Vessel piece, Vessel off) => piece.IsWreck && piece.Name.StartsWith($"{off.Name} wreck");

    /// <summary>What it is in, by name.</summary>
    string InWhat(Vessel v)
    {
        var names = new SortedSet<string>();
        foreach (var (shape, at) in HullSolids.Standing(v.HullShapes))
        {
            Shape3D core = Core(shape, out Vector3 middle);
            if (_game.Zone.Grounds.Solid(at * middle, 0.25f)) names.Add("the ground");
            foreach (var met in _game.Zone.Query.Overlaps(core, at, Mask.Solid, 32, v.Binding.Collider.GetRid()))
            {
                var o = met["collider"].AsGodotObject();
                names.Add((o as Node)?.GetParent() == _game.Zone.Streamer ? "the ground"
                    : _game.Zone.Vessels.FirstOrDefault(x => x.Binding?.Collider == o) is { } craft ? $"{craft.Name} ({craft.Structure.Count} blocks){(Broke(craft, v) ? $", a loose piece of its own (a known fault: \"{OwnPiece}\")" : "")}"
                    : _game.Zone.Places.PlaceOf(o)?.Site.Name ?? (o as Node)?.GetPath().ToString() ?? "something with no node");
            }
        }
        return names.Count == 0 ? "a block or the ground, wholly" : string.Join(" and ", names);
    }

    /// <summary>What is taken off every side of a shape before it is asked about, m: what it rests on or presses against isn't in it.</summary>
    const float Skin = 0.01f;

    /// <summary>
    /// How deep a set of shapes is in anything solid on the layers asked for (the ground's, a place's blocks, hulls; or the flora's), m: the least way up, or aside, that has all of them clear of it, so for
    /// one set into a floor, how far its lowest point is under that floor. Each step asks the engine only whether anything is met, never for its contacts: it gives one for each triangle, a floor's hundreds of them,
    /// so the first so many say neither how deep a shape is nor what else it is in. What is wholly inside the ground or a whole block meets no face there: that is asked of the ground and of the place's blocks.
    /// </summary>
    float Into(IReadOnlyList<(Shape3D shape, Transform3D at)> shapes, Rid? self, uint mask = Layers.World | Layers.Hull)
    {
        const float Most = 16f, Fine = 0.002f;
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        var q = new PhysicsShapeQueryParameters3D { CollisionMask = mask, Margin = 0f };
        if (self is Rid rid) q.Exclude = new Godot.Collections.Array<Rid> { rid };
        var cores = shapes.Select(s => (Shape: Core(s.shape, out Vector3 middle), At: s.at, Middle: s.at * middle)).ToList();
        if (Clear(Vector3.Zero)) return 0f;
        float least = Way(Vector3.Up, Most);
        for (int k = 0; k < 8 && least > Skin; k++) least = Way(Vector3.Right.Rotated(Vector3.Up, k * MathF.Tau / 8f), least);
        return least + Skin;

        bool Clear(Vector3 by)
        {
            foreach (var (shape, at, middle) in cores)
            {
                (q.Shape, q.Transform) = (shape, new Transform3D(at.Basis, at.Origin + by));
                if (space.IntersectShape(q, 1).Count > 0 || (mask & Layers.World) != 0 && Buried(middle + by)) return false;
            }
            return true;
        }

        // The least it must go that way, or the most, if that is no less.
        float Way(Vector3 way, float most)
        {
            float held = 0f, free = 0.02f;
            for (; free < most && !Clear(way * free); free *= 2f) held = free;
            if (free >= most) { if (!Clear(way * most)) return most; free = most; }
            while (free - held > Fine)
            {
                float half = (held + free) * 0.5f;
                if (Clear(way * half)) free = half; else held = half;
            }
            return free;
        }
    }

    /// <summary>Whether a point is in the ground, or in a whole block of a place that stands.</summary>
    bool Buried(Vector3 p)
    {
        if (_game.Zone.Grounds.Solid(p, 0.25f)) return true;
        foreach (Place place in _game.Zone.Places.Standing)
        {
            Vector3 c = place.FromWorld(p);
            var cell = new PoiGenerator.Gen.Int3(Mathf.FloorToInt(c.X), Mathf.FloorToInt(c.Y), Mathf.FloorToInt(c.Z));
            if (place.Inst.Blocks is { } g && g.InBounds(cell) && g.Get(cell).Type == PoiGenerator.Gen.BlockType.Cube) return true;
        }
        return false;
    }

    /// <summary>A shape without its <see cref="Skin"/>, and its middle.</summary>
    Shape3D Core(Shape3D shape, out Vector3 middle)
    {
        Vector3[] points = (shape as ConvexPolygonShape3D)?.Points;
        Vector3 lo = points?.Aggregate((a, b) => a.Min(b)) ?? default, hi = points?.Aggregate((a, b) => a.Max(b)) ?? default;
        middle = (lo + hi) * 0.5f;
        if (_cores.TryGetValue(shape, out Shape3D core)) return core;
        Vector3 In(Vector3 size) => (size - Vector3.One * 2f * Skin).Max(size * 0.5f);
        if (shape is BoxShape3D box) return _cores[shape] = new BoxShape3D { Size = In(box.Size) };
        if (points == null) throw new InvalidOperationException($"SET-UP MISS: a hull's shape is a {shape.GetType().Name}, which is neither a box nor a hull of points");
        Vector3 mid = middle, by = In(hi - lo) / (hi - lo);
        return _cores[shape] = new ConvexPolygonShape3D { Points = points.Select(p => mid + (p - mid) * by).ToArray() };
    }

    readonly Dictionary<Shape3D, Shape3D> _cores = new();

    /// <summary>Moved this much more in one tick than in the tick before, m, a craft was put there and didn't fly (360 m/s² at sixty ticks a second: no thrust nor weight gives that).</summary>
    const float Jerk = 0.1f;

    /// <summary>The game's known faults that a case names rather than blame on the ground or a place (root-fix-tasks.md).</summary>
    const string JumpsOut = "A craft set partly in something jumps out of it", OwnPiece = "A craft goes through a loose piece that broke off it";

    sealed class Hull
    {
        public float Sunk;
        /// <summary>What the craft was doing when it was deepest in, for a failure to say.</summary>
        public string Deepest = "";
        public int Ticks;
        /// <summary>How far it came down when it was let go without power, m; null: it wasn't.</summary>
        public float? Fell;
        /// <summary>How deep it was put in, m, when it was set down in something; null: it wasn't. And how deep it is now.</summary>
        public float? Put;
        public float Now;
        /// <summary>Where it was put then, where it was a tick ago and what that tick had moved it, and whether it has been clear of everything since.</summary>
        public N.Vector3 Set, Last, Step;
        public bool Out;
        /// <summary>
        /// A jump on its way out (<see cref="Jerk"/>): from where, on which tick of the case (0: none), how far that and the ticks after it moved it, and how many they were.
        /// </summary>
        public N.Vector3 JumpFrom, Jump;
        public int JumpAt, JumpTicks;
        /// <summary>What the stuck guard found its middle in, when it was that guard that moved it (<see cref="StuckGuard.Rescue"/>).</summary>
        public string Rescued;
    }

    IEnumerable<int> ObserveHull(Vessel v, Hull w, int ticks, Func<bool> done = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return 0;
            w.Ticks++;
            if (w.Put != null && !w.Out)
            {
                N.Vector3 now = v.Body.WorldPosition, step = now - w.Last;
                if (step.Length() >= Jerk && (w.JumpAt > 0 || (step - w.Step).Length() >= Jerk))
                {
                    if (w.JumpAt == 0) (w.JumpAt, w.JumpFrom) = (w.Ticks, w.Last);
                    (w.Jump, w.JumpTicks) = (now - w.JumpFrom, w.Ticks - w.JumpAt + 1);
                }
                (w.Step, w.Last) = (step, now);
            }
            if (i % 2 == 0 && (w.Now = Sunk(v)) > w.Sunk)
            {
                w.Sunk = w.Now;
                VesselController c = v.Controller;
                w.Deepest = $"in {InWhat(v)}; {w.Ticks} ticks into the case{(w.Put != null ? $", {(w.Set.Y - v.Body.WorldPosition.Y) * 100f:F1} cm lower than it was put" : "")}: frozen {c?.Frozen}, settling {c?.Settling}, gear attached {c?.Gear?.Attached}, tossed {v.Body.Tossed:F1}, "
                    + $"{v.Body.WorldVelocity.Length():F1} m/s, up {MathX.Up(v.Body.WorldRotation)}";
            }
            w.Out |= i % 2 == 0 && w.Now < VesselTolerance;
            if (done != null && i > 5 && done()) yield break;
        }
    }

    /// <summary>
    /// Let go with its power off, till it lies still again, and then its power on: with it on, a flyer holds its height and never drops at all, and a hover craft comes down on its cushion.
    /// </summary>
    IEnumerable<int> Drop(Vessel v, Hull w)
    {
        float from = v.Body.WorldPosition.Y;
        v.PowerOn = false;
        foreach (int x in ObserveHull(v, w, 900, () => v.Controller == null || Resting(v) && v.Body.WorldPosition.Y < from - 1f)) yield return x;
        w.Fell = from - v.Body.WorldPosition.Y;
        v.PowerOn = true;
        foreach (int x in ObserveHull(v, w, 30)) yield return x;
    }

    /// <summary>At rest again: landed, or still in the air under its own power.</summary>
    static bool Resting(Vessel v) => v.Controller == null || v.Controller.Frozen || v.Body.WorldVelocity.Length() < 0.3f && v.Body.WorldAngularVelocity.Length() < 0.05f;

    /// <summary>The pilot still seated takes the controls: a flyer lifts off and climbs, a hover craft runs along the ground.</summary>
    IEnumerable<int> Operable(Vessel v, string mode, string what, Hull w)
    {
        for (int t = 0; t < 600 && !Resting(v); t++)
            if (w.Put == null) yield return 0;
            else foreach (int x in ObserveHull(v, w, 1)) yield return x;
        if (v.Controller == null)
        {
            Check(false, $"{mode}, {v.Name}, {what}: broken to a wreck ({v.Body.Damage:F0} damage, {v.Structure.Count} blocks left): nothing left to fly");
            yield break;
        }
        if (w.Fell < 1f) Fail($"SET-UP MISS: {mode}, {v.Name}, {what}: let go without power it came down {w.Fell:F1} m");
        bool seated = _game.Survivor.Seated == v;
        N.Vector3 from = v.Body.WorldPosition, way = default;
        bool hover = v.Structure.Mode == CoreMode.Hover, back = false;
        int took = -1, ticks = 0, clear = -1, parked = w.Ticks;
        foreach (int x in Press(hover ? Key.W : Key.Space)) yield return x;
        N.Vector3 to = v.Body.WorldPosition;
        float ran = new Vector2(to.X - from.X, to.Z - from.Z).Length(), rose = to.Y - from.Y;
        bool moved = hover ? ran > 4f : rose > 3f;
        if (back = hover && !moved)
        {
            // Nose against something it came to rest facing (a rock, a trunk): the driver backs off it, as anyone would.
            from = v.Body.WorldPosition;
            foreach (int x in Press(Key.S)) yield return x;
            to = v.Body.WorldPosition;
            ran = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            moved = ran > 4f;
        }

        // Two seconds on a key: when it had moved a metre, since when it has been clear of everything, and how far it had then come from where it was put.
        IEnumerable<int> Press(Key key)
        {
            _game.Controls.Hold(key);
            for (int t = 0; t < 120; t++, ticks++)
            {
                foreach (int x in ObserveHull(v, w, 1)) yield return x;
                N.Vector3 now = v.Body.WorldPosition;
                if (took < 0 && !back && (hover ? new Vector2(now.X - from.X, now.Z - from.Z).Length() > 1f : now.Y - from.Y > 1f)) took = t;
                if (w.Now >= VesselTolerance) clear = -1;
                else if (clear < 0) (clear, way) = (ticks, now - w.Set);
            }
            _game.Controls.Hold(key, false);
        }
        if (!moved)
            GD.Print($"  (stuck: frozen {v.Controller?.Frozen}, settling {v.Controller?.Settling}, asleep {v.Body.Asleep}, tossed {v.Body.Tossed:F1}, kind {v.Body.Kind}, motion {v.Body.Motion}, flight {(v.Flight != null)}, "
                + $"input {v.Flight?.Input.Move}, can lift {v.Stats?.CanLiftOff}, pilot {v.Roles.Pilot}, message '{v.Controller?.ConsoleMessage}', velocity {v.Body.WorldVelocity}, up {MathX.Up(v.Body.WorldRotation)}, hover grounded {v.Controller?.Hover?.Grounded} clearance {v.Controller?.Hover?.Clearance:F2} slope refused {v.Controller?.Hover?.SlopeRefused} steepest {v.Controller?.Hover?.SteepestAhead:F0}, on floor {v.Body.OnFloor}, seated {_game.Survivor.Seated == v}, sunk now {Sunk(v):F2}, damage {v.Body.Damage:F2}, "
                + $"{v.Spec?.Thrusters.Count} thrusters, {v.Structure.Count} blocks, {v.Power.ChargeMJ:F1} of {v.Power.CapacityMJ:F1} MJ, brownout {v.Power.Brownout}, held {v.Power.Held:F2}, broken {string.Join(' ', v.Structure.Blocks().Where(b => b.block.Broken && !b.block.IsFiller).Select(b => v.Structure.TypeOf(b.block).Id))}, parked on {v.Body.DockedTo?.Kind.ToString() ?? "nothing"}, underfoot {v.Body.Underfoot?.Kind.ToString() ?? "nothing"})");
        string goes = $"the pilot still seated (pilot role: {v.Roles.Pilot}), under its own power it {(hover ? $"runs {ran:F1} m {(back ? "in reverse" : "forward")}" : $"climbs {rose:F1} m")} in two seconds, moving a metre {(took < 0 ? "never" : $"{took / 60f:F2} s")} after the input";
        bool flown = seated && _game.Survivor.Seated == v && moved;
        if (w.Put == null)
            Check(flown && w.Sunk < VesselTolerance, $"{mode}, {v.Name}, {what}: deepest {w.Sunk * 100f:F1} cm into anything solid (tolerance {VesselTolerance * 100f:F0} cm{(w.Sunk >= VesselTolerance ? $"; {w.Deepest}" : "")}); {goes}");
        else
        {
            Vector3 ahead = new Basis(Vector3.Up, MathX.Heading(v.Body.WorldRotation)) * Vector3.Forward;
            string Come(N.Vector3 by)
            {
                float on = ahead.Dot(by.ToGodot());
                return $"{(by.Y < 0f ? "down" : "up")} {MathF.Abs(by.Y):F2} m, {(on < 0f ? "back" : "forward")} {MathF.Abs(on):F2} m and aside {(new Vector3(by.X, 0f, by.Z) - ahead * on).Length():F2} m";
            }
            string came = clear < 0 ? $"never clear of everything ({w.Now * 100f:F1} cm in {InWhat(v)} at the end; "
                : $"clear of everything {clear / 60f:F2} s after the input and to the end, having come {Come(way)} (";
            string jumped = w.JumpAt == 0 ? "it didn't jump"
                : $"it jumped {Come(w.Jump)} in {w.JumpTicks} tick{(w.JumpTicks == 1 ? "" : "s")}, from tick {(w.JumpAt <= parked ? $"{w.JumpAt} after it was put there, still parked" : $"{w.JumpAt - parked} after the input")}{(w.Rescued != null ? $", moved by the stuck guard: its middle was in {w.Rescued}" : "")} (a known fault, not judged here: T4.8, \"{JumpsOut}\")";
            Check(flown && clear >= 0, $"{mode}, {v.Name}, {what}, given power: {came}limit {ticks / 60f:F0} s; tolerance {VesselTolerance * 100f:F0} cm); {goes}; {jumped}");
        }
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
    /// What broke off it is taken away: it is carried along with it wherever it is set, and the next case would meet it.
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
        foreach (Vessel o in _game.Zone.Vessels.Where(o => Broke(o, v)).ToList()) _game.Zone.Remove(o);
        _cores.Clear();
        // The same state for each case: what a crash took off it is back, and as full as it was, and its core on (one that loses its pilot's chair is switched off).
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        v.PowerOn = true;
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

    /// <summary>
    /// Set down landed, partly in something. A structure moves only by its own thrust, by gravity or by a hit, and one keyed into the ground stays there, whole, until it has lift (root-fix-history.md, T1.16): parked it stays as
    /// deep as it was put and takes no harm, and given power it comes clear. A jump on its way out is said, with the known fault it is.
    /// </summary>
    IEnumerable<int> SetIn(Vessel v, string mode, string what, Hull w, N.Vector3 at, float heading)
    {
        foreach (int x in _drive.Wait(2)) yield return x; // (what broke off it in the last case is out of the engine's space only as the frame ends)
        Riding.Move(v.Body, null);
        v.Controller.PlaceLanded(v.Body, at, heading);
        v.Binding.Teleport();
        void Rescued(RescueInfo r) { if (r.Body == v.Body) w.Rescued ??= r.Inside; }
        _game.Zone.Physics.Rescued += Rescued;
        float put = Sunk(v), harm = v.Body.Damage;
        int blocks = v.Structure.Count;
        w.Put = put;
        w.Set = w.Last = v.Body.WorldPosition;
        string into = InWhat(v);
        if (put < VesselTolerance) Fail($"SET-UP MISS: {mode}, {v.Name}, {what}: it is only {put * 100f:F1} cm in");
        foreach (int x in ObserveHull(v, w, 30)) yield return x;
        Check(v.Controller != null && w.Sunk < put + VesselTolerance && v.Body.Damage <= harm && v.Structure.Count == blocks,
            $"{mode}, {v.Name}, {what}, parked: put {put * 100f:F1} cm in {into}, it is never more than {w.Sunk * 100f:F1} cm in (tolerance {VesselTolerance * 100f:F0} cm deeper{(w.Sunk >= put + VesselTolerance ? $"; {w.Deepest}" : "")}), and takes no harm ({v.Body.Damage - harm:F0} damage, {blocks - v.Structure.Count} blocks lost)");
        foreach (int x in Operable(v, mode, what, w)) yield return x;
        _game.Zone.Physics.Rescued -= Rescued;
    }

    /// <summary>The same over the ground, and as much higher as has all of it start clear: a big hull with its nose down reaches far under its middle, and into the slope before it.</summary>
    void PutOver(Vessel v, N.Vector3 position, N.Quaternion rotation, N.Vector3 velocity)
    {
        Put(v, position, rotation, velocity);
        for (int k = 0; k < 20 && Sunk(v) is > 0f and var deep; k++) Put(v, position += N.Vector3.UnitY * (deep + 1f), rotation, velocity);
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

            // Dropped from a height, its power off.
            if (v.Controller == null) goto wrecked;
            var w = Mend(v, e.Plan);
            PutOver(v, v.Body.WorldPosition + N.Vector3.UnitY * 20f, level, N.Vector3.Zero);
            foreach (int x in Drop(v, w)) yield return x;
            foreach (int x in Operable(v, mode, "dropped from 20 m", w)) yield return x;

            // Into the ground at speed.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            PutOver(v, v.Body.WorldPosition + N.Vector3.UnitY * 8f, level, f * 25f - N.Vector3.UnitY * 18f);
            foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
            foreach (int x in Operable(v, mode, "a crash into the ground at 31 m/s", w)) yield return x;

            // A steep hit: nose down at 50°.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            N.Quaternion nose = N.Quaternion.Normalize(level * MathX.AxisAngle(N.Vector3.UnitX, -0.87f));
            PutOver(v, v.Body.WorldPosition + N.Vector3.UnitY * 10f, nose, f * 10f - N.Vector3.UnitY * 20f);
            foreach (int x in ObserveHull(v, w, 600, () => Resting(v))) yield return x;
            foreach (int x in Operable(v, mode, "a steep hit, nose down at 50°", w)) yield return x;

            // Placed partly in the ground: set down landed with its keel a metre under, on level ground: at a cliff's foot, where the last crash left it, that metre was sixteen, and beside a building it was in that.
            if (v.Controller == null) goto wrecked;
            w = Mend(v, e.Plan);
            float half = 0.5f * new Vector2(e.Size.X, e.Size.Z).Length();
            Vector3 flat = new Playthrough(_game).FlatSpot(v.Body.WorldPosition.ToGodot(), 40f, spread: 0.2f, span: MathF.Max(14f, half)), all = new(half, 0f, half);
            for (int t = 0; t < 1800 && (t < 10 || !_game.Zone.Streamer.SolidsReady || !_game.Zone.Streamer.CollidesUnder(flat - all, flat + all)); t++)
            {
                Put(v, flat.ToNumerics() + N.Vector3.UnitY * (feet + 10f), level, N.Vector3.Zero);
                yield return 0;
            }
            foreach (int x in SetIn(v, mode, "placed with its keel 1 m in the ground", w, flat.ToNumerics() + N.Vector3.UnitY * (feet - 1f), MathX.Heading(level))) yield return x;

            // Against a place's blocks (the small ones: a large hull is bigger than any roof): dropped onto them, and set down partly in them.
            if (_placeFor.TryGetValue(e, out var spot) && v.Controller != null)
            {
                Vector3 top = spot.Top;
                level = MathX.Yaw(spot.Heading);
                w = Mend(v, e.Plan);
                // (Held over it till the place stands: it goes when nobody is near, and the cases before went where they went.)
                for (int t = 0; t < 1800 && _game.Zone.Places.PlaceOf(spot.Site) is not { Ready: true }; t++)
                {
                    Put(v, top.ToNumerics() + N.Vector3.UnitY * (feet + 3f), level, N.Vector3.Zero);
                    yield return 0;
                }
                Put(v, top.ToNumerics() + N.Vector3.UnitY * (feet + 3f), level, N.Vector3.Zero);
                foreach (int x in Drop(v, w)) yield return x;
                foreach (int x in Operable(v, mode, "dropped 3 m onto a place's blocks", w)) yield return x;
                if (v.Controller == null) goto wrecked;
                w = Mend(v, e.Plan);
                foreach (int x in SetIn(v, mode, "placed 0.4 m into a place's blocks", w, top.ToNumerics() + N.Vector3.UnitY * (feet - 0.4f), spot.Heading)) yield return x;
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
