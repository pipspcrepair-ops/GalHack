using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Construction;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A Skiff built by hand under a tree can take off (T7.24, T4.8 #771): the projector set going on its blueprint on level ground with a tree's
/// stem or limb in its hull's place or just over it, nothing round it cleared by the test. The tree is felled as the core is set down, as PLACE
/// fells it; built whole by holding the button, it stands where its blueprint was shown; boarded and flown straight up by Space alone, it
/// climbs clear of every treetop. A click there without the parts for it fells nothing. And where the thickest wood stands, the biggest stock
/// plan has every tree gone from where it goes and from the head room over it; PLACE sets it down there too, a tree over its far end where none
/// is solid, too far from the sleeper.
/// The other scenes that build a Skiff take the pad they find or have it cleared, so only this one asks for the tree. A world without such trees
/// is rolled again, once of its own kind and then of the others in turn (some kinds grow none).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BuildUnderTreeTest.tscn [-Extra '--seed=N','--type=K'] [-Window]
/// </summary>
public partial class BuildUnderTreeTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    /// <summary>How far over the Skiff's top a limb may hang, m (inside the head room PLACE clears), and how far from the start one is looked for, m.</summary>
    const float Over = 3f, Within = 150f;

    /// <summary>How much the ground may rise or fall across the pad, m, and how far over it the Skiff has to climb: past the tallest tree.</summary>
    const float Level = 0.6f, Clear = 60f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted($"tree in or low over a level place for a Skiff within {Within:F0} m of the start, with a wood 300 m off to PLACE a frigate in", tries: 8);
        foreach (WorldChoice world in World.Rerolls().Take(2).Concat(World.EveryKind()))
        {
            if (!wanted.Again) yield break;
            World = world;
            foreach (int x in Begin()) yield return x;
            _game = Play.Game;
            Quiet(_game);
            Harness.Spare(_game, "BuildUnderTreeTest's subject is the craft and the tree, never the builder's body");
            List<(Vector3 Pad, FloraSolid Tree, float Over)> pads = null;
            foreach (int x in Pads(p => pads = p)) yield return x;
            _placed = false;
            if (pads.Count > 0) foreach (int x in Biggest()) yield return x;
            if (_placed)
            {
                wanted.Have();
                foreach (int x in StandAt(_game, _game.Start)) yield return x;
                foreach (int x in Fly(pads)) yield return x;
            }
            else wanted.Lacked($"{world}");
            _game.QueueFree();
            yield return 0;
        }
    }

    /// <summary>The projector clicked at the first pad with nothing in the bag: refused for its parts, the tree left as it was.</summary>
    IEnumerable<int> Refused(Vector3 pad, FloraSolid tree)
    {
        foreach (int x in Play.MakeTool()) yield return x;
        _game.Progress.AllOpen = true;
        string said = null;
        void Heard(string what, Color _) => said = what;
        _game.Builder.Said += Heard;
        _game.Builder.Project();
        foreach (int x in StandAt(_game, pad + ((pad - _game.Start) with { Y = 0f }).Normalized() * 7f)) yield return x;
        for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++)
            foreach (int x in Play.Drive.LookAt(pad, 1)) yield return x;
        if (!_game.Builder.PlanShown) GD.Print($"  (no ghost shown at {pad}: {_game.Builder.Verdict})");
        foreach (int x in Play.Drive.Click()) yield return x;
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        _game.Builder.Said -= Heard;
        Check(_game.Builder.Underway == null && said?.StartsWith("NEEDS") == true && !Zone.Planet.Felled.Contains(tree.Id),
            $"without the parts a click there sets nothing down and fells nothing: '{said}', the {tree.Kind} {(Zone.Planet.Felled.Contains(tree.Id) ? "FELLED" : "standing")}");
    }

    bool _placed;

    /// <summary>
    /// The biggest stock plan's place cleared in the thickest wood of four looked at 300 m off, by the tool's own felling, the sleeper stood at its near end as
    /// PLACE has them stand; then they walk its middle, so all that stands there is solid, and the engine is asked what is left. Then PLACE itself (<see cref="Place"/>).
    /// </summary>
    IEnumerable<int> Biggest()
    {
        GalHack.Structures.Structure plan = Zone.Data.Blueprint("frigate.gbp");
        var (middle, size) = Room(plan);
        float way = Rolled.NextSingle() * MathF.Tau;
        Vector3 at = default;
        int stood = 0;
        List<FloraSolid> thickest = null;
        for (int k = 0; k < 4; k++)
        {
            Vector3 off = _game.Start + Vector3.Right.Rotated(Vector3.Up, way + k * MathF.Tau / 4f) * 300f;
            List<FloraSolid> wood = null;
            foreach (int x in Known(off, w => wood = w)) yield return x;
            var solids = wood.Select(s => Zone.Planet.NearestCopy(s.Center, off)).ToList();
            foreach (Vector3 p in solids)
            {
                int round = solids.Count(t => MathF.Abs(t.X - p.X) < size.X / 2f && MathF.Abs(t.Z - p.Z) < size.Z / 2f);
                if (round > stood && p.Y > 1f) (at, stood, thickest) = (p, round, wood);
            }
        }
        if (stood == 0) yield break;
        float bottom = middle.Y - size.Y / 2f;
        var frame = new Transform3D(Basis.Identity, Zone.Grounds.NaturalAt(at.X, at.Z) + new Vector3(-middle.X, 0.05f - bottom, -middle.Z));
        foreach (int x in StandAt(_game, at + Vector3.Back * (size.Z / 2f + 4f))) yield return x;
        int before = Solid(plan, frame).Count, felled = _game.Builder.FellUnder(plan, frame);
        foreach (int x in StandAt(_game, at)) yield return x;
        foreach (int x in Play.Drive.Wait(120)) yield return x;
        Dictionary<long, string> left = Solid(plan, frame);
        Check(left.Count == 0, $"the biggest stock plan's place in the thickest wood is cleared whole, and the 4 m over it: {plan.Name}, {size.X:F0} by {size.Z:F0} m, {stood} solids and crowns there, "
            + $"{before} plants solid in it, {felled} felled, {left.Count} left{(left.Count == 0 ? "" : $": {string.Join(", ", left.Values.Take(12))}")}");
        foreach (int x in Place(plan, at, thickest)) yield return x;
    }

    /// <summary>
    /// PLACE pressed where its spot has a tree over the craft's far end that no collider shows: the stands to try come from the scatter, then the tool is
    /// asked for its own spot and the engine for what is solid in it. Afterwards the sleeper goes to that end, all there is solid, and the engine is asked again.
    /// </summary>
    IEnumerable<int> Place(GalHack.Structures.Structure plan, Vector3 at, List<FloraSolid> wood)
    {
        var (middle, size) = Room(plan);
        foreach (var (stand, yaw) in Stands(plan, at, wood).Take(12).ToList())
        {
            foreach (int x in StandAt(_game, stand)) yield return x;
            (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            if (!_game.Builder.FindSite(plan, out Transform3D frame, out _)) continue;
            Dictionary<long, string> solid = Solid(plan, frame);
            var over = wood.Where(s => (s.IsTrunk || s.IsCanopy) && !solid.ContainsKey(s.Id) && !Zone.Planet.Felled.Contains(s.Id) && Outline(s, at).Any(p => In(frame.AffineInverse() * p - middle, size))).ToList();
            if (over.Count == 0 || solid.ContainsKey(0)) continue;
            _placed = true;
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            for (int i = 0; i < 1200 && !job.Done; i++) yield return 0;
            if (job.Vessel == null) throw new InvalidOperationException($"SET-UP MISS: PLACE set no {plan.Name} down where it had just found a spot ('{job.Why ?? "not done in 20 s"}')");
            foreach (int x in StandAt(_game, frame * (middle + new Vector3(size.X / 2f + 3f, 0f, -size.Z / 2f)))) yield return x;
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            Dictionary<long, string> left = Solid(plan, frame);
            string first = $"{over[0].Kind}, {((Zone.Planet.NearestCopy(over[0].Center, at) - stand) with { Y = 0f }).Length():F0} m from the sleeper";
            Check(left.Count == 0, $"PLACE clears a tree over a craft's far end where none is solid yet: {plan.Name}, {over.Select(s => s.Id).Distinct().Count()} such trees (a {first}), {solid.Count} plants solid there, "
                + $"{job.Felled} felled in {job.GroundMs:F1} ms, {left.Count} left{(left.Count == 0 ? "" : $": {string.Join(", ", left.Values.Take(12))}")}");
            yield break;
        }
        static bool In(Vector3 p, Vector3 whole) => MathF.Abs(p.X) < whole.X / 2f - 0.3f && MathF.Abs(p.Z) < whole.Z / 2f - 0.3f && p.Y > 0.3f - whole.Y / 2f && p.Y < whole.Y / 2f;
    }

    /// <summary>
    /// Where to stand, and the way to look, for PLACE's first spot to have a tree a metre into its far end that is rooted beyond it: PLACE lays a craft along the
    /// look, its middle its own half diagonal and 3 m ahead. On dry ground level enough for it to take that spot.
    /// </summary>
    IEnumerable<(Vector3 Stand, float Yaw)> Stands(GalHack.Structures.Structure plan, Vector3 at, List<FloraSolid> wood)
    {
        var (_, size) = Room(plan);
        float radius = new Vector2(size.X, size.Z).Length() / 2f;
        foreach (var tree in wood.Where(s => (s.IsTrunk || s.IsCanopy) && !Zone.Planet.Felled.Contains(s.Id)).GroupBy(s => s.Id).OrderBy(_ => Rolled.Next()).ToList())
        {
            FloraSolid any = tree.First();
            Vector3 root = Zone.Planet.NearestCopy(new Vector3(any.RootX + 0.5f, 0f, any.RootZ + 0.5f), at);
            root = Zone.Grounds.NaturalAt(root.X, root.Z);
            var low = tree.SelectMany(s => Outline(s, at)).Where(p => p.Y > root.Y + 1f && p.Y < root.Y + size.Y).ToList();
            if (low.Count == 0) continue;
            for (int q = 0; q < 4; q++)
            {
                float yaw = q * MathF.PI / 2f;
                Vector3 ahead = Vector3.Forward.Rotated(Vector3.Up, yaw), side = ahead.Cross(Vector3.Up), tip = low.MinBy(p => p.Dot(ahead));
                if ((root - tip).Dot(ahead) < 3f) continue;
                Vector3 centre = tip + ahead * (1f - size.Z / 2f), stand = centre - ahead * (radius + 3f);
                float least = float.MaxValue, most = float.MinValue;
                bool dry = Dry(stand);
                for (int i = -4; i <= 4 && dry; i++)
                for (int k = -2; k <= 2 && dry; k++)
                {
                    Vector3 p = centre + ahead * (i * size.Z / 8f) + side * (k * size.X / 4f);
                    float y = Zone.Grounds.Natural(p.X, p.Z);
                    (least, most, dry) = (MathF.Min(least, y), MathF.Max(most, y), Dry(p));
                }
                if (dry && most - least < 3.5f) yield return (stand, yaw);
            }
        }
        bool Dry(Vector3 p) => Zone.Grounds.Natural(p.X, p.Z) > 1f && (Zone.Water == null || !Zone.Water.LiquidAt(p.X, p.Z, out _));
    }

    /// <summary>A plan's room as PLACE clears it: its hull's box and the 4 m over it, its middle and its size in the plan's own frame.</summary>
    static (Vector3 Middle, Vector3 Size) Room(GalHack.Structures.Structure plan)
    {
        var (lo, hi) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        return (new Vector3(lo.X + hi.X, lo.Y + hi.Y, lo.Z + hi.Z) * 0.5f * cell + Vector3.Up * 2f, new Vector3(hi.X - lo.X + 1, hi.Y - lo.Y + 1, hi.Z - lo.Z + 1) * cell + Vector3.Up * 4f);
    }

    /// <summary>The plants the engine finds solid in that room, each once, and how far along it each stands.</summary>
    Dictionary<long, string> Solid(GalHack.Structures.Structure plan, Transform3D frame)
    {
        var (middle, size) = Room(plan);
        var met = new Dictionary<long, string>();
        foreach (Godot.Collections.Dictionary hit in Zone.Query.Overlaps(new BoxShape3D { Size = size }, frame * new Transform3D(Basis.Identity, middle), Mask.Trees, 4096))
            if (Zone.Streamer.SolidHit((Rid)hit["rid"], (int)hit["shape"], out FloraSolid s))
                met.TryAdd(s.Id, s.Id == 0 ? "a crown the streamer names no tree for" : $"{s.Kind} {(frame.AffineInverse() * Zone.Planet.NearestCopy(s.Center, frame.Origin) - middle).Z:F0} m along");
        return met;
    }

    /// <summary>Points of a plant's part as it stands near a place: along a trunk's or a limb's middle, a crown's hull.</summary>
    IEnumerable<Vector3> Outline(FloraSolid s, Vector3 near)
    {
        var at = new Transform3D(s.ShapeTransform.Basis, Zone.Planet.NearestCopy(s.Center, near));
        if (s.IsCanopy) return Zone.Planet.Flora.Book.Plants[s.Plant].Canopy[s.Variant][s.Part].Select(p => at * new Vector3(p.X, p.Y, p.Z));
        return Enumerable.Range(0, 21).Select(k => at * (Vector3.Up * (s.Extents.Y * (k - 10) / 10f)));
    }

    IEnumerable<int> Fly(List<(Vector3 Pad, FloraSolid Tree, float Over)> pads)
    {
        foreach (int x in Refused(pads[0].Pad, pads[0].Tree)) yield return x;
        Vessel skiff = null, begun = null;
        bool stood = false;
        Vector3 shown = default; // where the blueprint stood as you clicked: its craft goes down there, wherever your look came down on the pad
        float fell = 0f; // the fastest it moved while it was built
        void Down(Vessel v) => shown = v.Body.InParentPosition.ToGodot();
        _game.Builder.Started += Down;
        foreach (int x in Play.Drive.Pilot.BuildSkiff(s => skiff = s, pads.Select(p => p.Pad).ToList()))
        {
            // The tick its core is set down: one block of it stands, so nothing of it has met the tree yet.
            if (begun == null && (begun = _game.Builder.Underway) != null) stood = !Zone.Planet.Felled.Contains(On(begun).Tree.Id);
            if (begun != null && skiff == null) fell = MathF.Max(fell, begun.Body.InParentVelocity.Length());
            yield return x;
        }
        _game.Builder.Started -= Down;
        int whole = _game.StarterPlan.Count;
        if (skiff?.Structure.Count != whole) throw new InvalidOperationException($"SET-UP MISS: the projector built {skiff?.Structure.Count} of the Skiff's {whole} blocks under a tree ('{_game.Builder.Verdict}')");
        var (pad, tree, over) = On(skiff);
        Check(!stood, $"the tree over the plan's place is felled as its core is set down: a {tree.Kind}, {2f * tree.Extents.X:F1} m thick there and {2f * tree.Extents.Y:F0} m long, {(over < 0.3f ? "through the hull's place" : $"{over:F1} m over the hull's top")}, "
            + $"{(stood ? "STILL STOOD" : "gone")} with the core alone at {pad}");
        (Vector3 Pad, FloraSolid Tree, float Over) On(Vessel v) => pads.MinBy(p => p.Pad.DistanceTo(v.Body.InParentPosition.ToGodot()));

        Check(fell < 0.1f, $"it stands on the ground as it grows, block by block, and never drops from where its finished legs would hold it: at most {fell:F1} m/s");
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        // A tree left standing is never inside the hull: the physics keeps the two apart, so the craft ends up on it or pushed off it.
        Vector3 off = skiff.Body.InParentPosition.ToGodot() - shown;
        float aside = new Vector2(off.X, off.Z).Length();
        Check(aside < 0.3f && MathF.Abs(off.Y) < Level, $"built, it stands on the ground where its blueprint was shown, not on the tree or pushed off it: {aside:F2} m aside, {off.Y:F2} m up");

        foreach (int x in Play.Drive.Pilot.Board(skiff)) yield return x;
        if (_game.Survivor.Seated != skiff) throw new InvalidOperationException($"SET-UP MISS: the sleeper never sat down in the Skiff (seated {_game.Survivor.Seated?.Name ?? "nowhere"})");
        float from = skiff.Body.InParentPosition.Y;
        float Up() => skiff.Body.InParentPosition.Y - from;
        var watch = new ClimbStall(_game, skiff);
        _game.Controls.Hold(Key.Space);
        int ticks = 0;
        for (; ticks < 60 * 60 && Up() < Clear; ticks++)
        {
            watch.Tick();
            yield return 0;
        }
        if (Up() < Clear) foreach (int x in watch.End()) yield return x;
        _game.Controls.ReleaseAll();
        Check(Up() >= Clear, $"and it takes off and climbs clear of every treetop on Space alone: {Up():F1} m up in {ticks / 60f:F0} s of 60");
    }

    /// <summary>Where the Skiff's own middle is as it stands on a pad: its lowest block's underside on the ground.</summary>
    Vector3 Set(Vector3 pad) => pad + Vector3.Up * (0.5f - _game.StarterPlan.Bounds().min.Y) * _game.StarterPlan.Grid.CellSize;

    /// <summary>
    /// Pads with a stem, a limb or a bough in the Skiff's place or no more than <see cref="Over"/> over it, as the projector sets it down there (its
    /// nose to the start, the builder past its tail): three at most, on level, dry ground clear of all that isn't a plant, with no other tree over
    /// the way up past the head room. First those just clear of
    /// every block under them, the heaviest for how low it hangs before the rest: a hull breaks what it overlaps when it stirs, but meets a heavy
    /// limb just over it too slowly to break it, and can be held down.
    /// </summary>
    IEnumerable<int> Pads(Action<List<(Vector3, FloraSolid, float)>> found)
    {
        Vector3 start = _game.Start;
        GalHack.Structures.Structure plan = _game.StarterPlan;
        float cell = plan.Grid.CellSize;
        var tops = new Dictionary<(int, int), float>(); // the hull's top over each column of its cells
        foreach (var (at, _) in plan.Cells()) tops[(at.X, at.Z)] = Math.Max(tops.GetValueOrDefault((at.X, at.Z), float.MinValue), (at.Y + 0.5f) * cell);
        List<FloraSolid> near = null;
        foreach (int x in Known(start, n => near = n)) yield return x;
        var pads = new List<(Vector3 Pad, FloraSolid Limb, float Over)>();
        int stems = 0, hang = 0;
        foreach (FloraSolid limb in near.Where(s => s.IsTrunk && s.Fellable))
        {
            Vector3 middle = Zone.Planet.NearestCopy(limb.Center, start), up = limb.Basis.Y * MathF.Sign(limb.Basis.Y.Y), foot = middle - up * limb.Extents.Y;
            float length = 2f * limb.Extents.Y, reach = new Vector2(up.X, up.Z).Length() * length;
            stems++;
            Vector3 way = reach < 1f ? Vector3.Right : (up with { Y = 0f }).Normalized(), side = way.Cross(Vector3.Up);
            (Vector3 Pad, FloraSolid Limb, float Over)? best = null;
            for (float along = 0f; along < reach + 6f; along += 0.5f)
            for (float aside = -3f; aside <= 3f; aside += 1f)
            {
                Vector3 pad = foot + way * along + side * aside;
                pad = Zone.Grounds.NaturalAt(pad.X, pad.Z);
                if (pad.DistanceTo(start) < 20f) continue;
                Transform3D into = new Transform3D(Basis.LookingAt((start - pad) with { Y = 0f }), Set(pad)).AffineInverse();
                float over = float.MaxValue;
                for (int k = 0; k <= 60; k++)
                {
                    Vector3 p = into * (foot + up * (length * k / 60f));
                    if (tops.TryGetValue(((int)MathF.Round(p.X / cell), (int)MathF.Round(p.Z / cell)), out float top)) over = Math.Min(over, p.Y - limb.Extents.X - top);
                }
                if (over > Over || Low(over) >= (best is { } b ? Low(b.Over) : float.MaxValue)) continue;
                if (LiesLevel(pad) && Play.Room(pad, 8f)) best = (pad, limb, over);
            }
            if (best == null) continue;
            hang++;
            pads.Add(best.Value);
        }
        GD.Print($"  (of {stems} stems and limbs within {Within:F0} m, {hang} stand in a Skiff's place on level, open ground or hang within {Over:F1} m over it, {pads.Count(p => p.Over >= 0.3f)} of them just clear of it)");
        static float Low(float over) => over < 0.3f ? 100f : over;
        static float Holds((Vector3, FloraSolid Limb, float Over) p) => p.Limb.Extents.X * p.Limb.Extents.X * p.Limb.Extents.Y / Low(p.Over);
        int shut = 0;
        found(pads.OrderByDescending(p => Holds(p)).Where(p => Open(p.Pad)).Take(3).ToList());
        if (shut > 0) GD.Print($"  ({shut} passed over: another tree hangs over the way up past the head room, and a craft's push breaks none yet: T4.1)");

        // Whether nothing stands over the way up but what the clearing fells: that is all this scene asks of a climb.
        bool Open(Vector3 pad)
        {
            var frame = new Transform3D(Basis.LookingAt((start - pad) with { Y = 0f }), Set(pad));
            var (middle, size) = Room(plan);
            Vector3 half = size * 0.5f + new Vector3(1f, 0f, 1f), lo = middle - half, hi = middle + half;
            var felled = Zone.Scatter.In(frame, lo, hi).Select(p => p.Plant).ToHashSet();
            bool open = Zone.Scatter.In(frame, new Vector3(lo.X - 1f, hi.Y, lo.Z - 1f), hi + new Vector3(1f, Clear, 1f)).All(p => felled.Contains(p.Plant));
            if (!open) shut++;
            return open;
        }
    }

    /// <summary>What the terrain's scatter stands within <see cref="Within"/> of a point, once it is worked out.</summary>
    IEnumerable<int> Known(Vector3 at, Action<List<FloraSolid>> known)
    {
        List<FloraSolid> near;
        for (int i = 0; (near = Zone.Scatter.Near(at.ToNumerics(), Within)) == null; i++)
        {
            if (i > 60 * 60) throw new InvalidOperationException($"SET-UP MISS: the trees round {at} not known in a minute");
            yield return 0;
        }
        known(near);
    }

    /// <summary>Dry, and no more than <see cref="Level"/> up or down across the ground a Skiff stands on.</summary>
    bool LiesLevel(Vector3 pad)
    {
        if (pad.Y <= 1f || Zone.Water != null && Zone.Water.LiquidAt(pad.X, pad.Z, out _)) return false;
        for (int k = 0; k < 16; k++)
        {
            float a = k * MathF.Tau / 8f, r = k < 8 ? 3f : 6f;
            if (MathF.Abs(Zone.Grounds.Natural(pad.X + MathF.Cos(a) * r, pad.Z + MathF.Sin(a) * r) - pad.Y) > Level) return false;
        }
        return true;
    }
}
