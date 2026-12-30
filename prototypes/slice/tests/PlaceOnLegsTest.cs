using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using N3 = System.Numerics.Vector3;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Items;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft set down whole by PLACE stands as a flown one lands: every foot on its own ground, its hull out of it, and nothing drops or slides
/// once it wakes (T4.5). The Skiff, the Hover Rover and any blueprint given, each on flat ground, on uneven ground and on the most uneven
/// PLACE counts as level near the start; those with legs are then flown up and landed again on the same spot. And its legs hold a landed craft that is
/// knocked awake (--part=hold runs only this): small knocks don't slide it, another craft pressing on its deck doesn't push it down. And one
/// that comes down far from anyone, where the ground has no collision, stands on them too (--part=far; with what comes last, how it stands and lands: --part=stand). Where no ground ahead is level, PLACE
/// takes the best there is (--part=steep), but none that leaves more under a foot than its size allows (--part=gap), and of the biggest craft on legs every foot reaches its ground where that can be had (--part=feet); and a road or a place's open yard is ground like any other (--part=open); but never does a craft stand in what is built (--part=built).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceOnLegsTest.tscn [-Extra '--seed=N','--type=K','--plan=file.gbp'] [-Window]
/// </summary>
public partial class PlaceOnLegsTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    /// <summary>How far round the start ground is looked for, m; how much a hull may stand in it, how far one may move as it wakes, and how far apart its two heights over the ground may be, m.</summary>
    const float Within = 420f, Sunk = 0.06f, Stirs = 0.08f, Apart = 0.25f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    /// <param name="Gaps">How far each foot is over the ground's faces, what is drawn and collides, m.</param>
    /// <param name="Cells">The same over where its cells have it (<see cref="Grounds.Top"/>), up to 20 cm off the faces on steep broken ground: told, never judged.</param>
    internal sealed record Stood(float Over, List<float> Gaps, List<float> Cells, float Belly, Vector3 Lowest);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the craft and the ground, never the sleeper's body");
        _game.Mode = GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        if (Arg("part") is null or "hold") foreach (int x in LegsHold(TestRows.Ours(_game.StarterPlan))) yield return x;
        if (Arg("part") is null or "far" or "stand") foreach (int x in CameDownFar(TestRows.Ours(_game.StarterPlan), TestRows.Ours(Starter("Hover Rover")))) yield return x;
        if (Arg("part") is null or "steep") foreach (int x in OnSteepGround(TestRows.Ours(_game.StarterPlan), TestRows.Ours(Starter("Hover Rover")), TestRows.Ours(Starter("Outpost")))) yield return x;
        if (Arg("part") is null or "gap") foreach (int x in HungTooFar(TestRows.Ours(_game.StarterPlan), TestRows.Ours(Starter("Hover Rover")), TestRows.Ours(Starter("Frigate")))) yield return x;
        if (Arg("part") is null or "faces") foreach (int x in OnTheFaces(TestRows.Ours(_game.StarterPlan), TestRows.Ours(Starter("Dart Fighter")), TestRows.Ours(Starter("Hauler")))) yield return x;
        if (Arg("part") is null or "built") foreach (int x in BesideWhatIsBuilt((TestRows.Ours(Starter("Frigate")), 8), (TestRows.Ours(_game.StarterPlan), 4), (TestRows.Ours(Starter("Outpost")), 4))) yield return x;
        if (Arg("part") is "cost") foreach (int x in Costs(TestRows.Ours(Starter("Frigate")))) yield return x;
        if (Arg("part") is null or "open") foreach (int x in OnOpenGround(TestRows.Ours(_game.StarterPlan))) yield return x;
        Structure given = null;
        if (Arg("plan") is { } file)
        {
            given = Blueprint.Load(FileAccess.GetFileAsString(file), Zone.Data.Catalogue, out var errors);
            if (given == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: {file} doesn't load: {string.Join("; ", errors)}");
            given = TestRows.Ours(given);
        }
        if (Arg("part") is null or "feet") foreach (int x in EveryFoot(given ?? TestRows.Ours(Starter("Frigate")), int.Parse(Arg("presses") ?? "2"))) yield return x;
        if (Arg("part") is "hold" or "far" or "steep" or "gap" or "faces" or "cost" or "open" or "feet" or "built") yield break;
        var plans = new List<Structure> { TestRows.Ours(_game.StarterPlan), TestRows.Ours(Starter("Hover Rover")) };
        if (given != null) plans.Add(given);
        var hangs = new List<string>();
        var sunk = new List<string>();
        var stirred = new List<string>();
        var landed = new List<string>();
        int stood = 0, flown = 0, uneven = 0;
        foreach (Structure plan in plans)
        {
            var sites = Sites(plan);
            foreach (var (what, at, range) in sites)
            {
                Vessel v = null;
                foreach (int x in Place(plan, at, made => v = made)) yield return x;
                if (v == null) { GD.Print($"  ({plan.Name}, {what}: PLACE took none of it at {at}: {_why})"); continue; }
                string which = $"{plan.Name}, {what}, {range:F1} m from its lowest to its highest";
                N3 put = v.Body.InParentPosition;
                Stood s = Look(v);
                stood++;
                if (range > 0.6f) uneven++;
                GD.Print($"  ({which}: {Said(s)}; found in {_job.SiteMs:F0} ms)");
                if (Hangs(s)) hangs.Add($"{which}: {Said(s)}");
                if (s.Belly < -Sunk) sunk.Add($"{which}: {Said(s)}");
                bool legs = s.Gaps.Count > 0;
                if (legs) v.Controller?.Wake(v.Body); // (a craft on hover plates rises on them as it wakes, as it should)
                float most = 0f, fastest = 0f;
                for (int i = 0; i < 240; i++)
                {
                    yield return 0;
                    most = MathF.Max(most, (v.Body.InParentPosition - put).Length());
                    fastest = MathF.Max(fastest, v.Body.InParentVelocity.Length());
                }
                if (most > Stirs) stirred.Add($"{which}: {most:F2} m, at {fastest:F1} m/s");
                if (legs && v.Stats?.CanLiftOff == true)
                {
                    var met = new List<string>(); // (what it touched on the way: a scratch is a fault only if the landing gave it)
                    float trees = 0f; // (a crown it goes up through costs it by the trees' own rule, wherever it lands)
                    void Met(ImpactInfo i) { if (i.Body != v.Body) return; if (i.Surface == GalHack.Physics.Surface.Flora) trees += i.Damage; met.Add($"{i.Surface}{(i.Other != null ? " " + i.Other.Label : "")} at {i.Speed:F1} m/s, {i.Damage:F4}, {v.Body.InParentPosition.Y - put.Y:F1} m up"); }
                    Zone.Physics.Impact += Met;
                    foreach (int x in UpAndDown(v, put)) yield return x;
                    Zone.Physics.Impact -= Met;
                    Stood after = Look(v);
                    float harm = v.Body.Damage - trees;
                    float aside = new Vector2(v.Body.InParentPosition.X - put.X, v.Body.InParentPosition.Z - put.Z).Length();
                    bool still = v.Controller?.Frozen == true;
                    GD.Print($"    (flown up and landed {aside:F1} m aside: {Said(after)}, at rest {still}, damage {v.Body.Damage:F4}, {trees:F4} of it from trees; it met {(met.Count == 0 ? "nothing" : string.Join("; ", met))})");
                    if (after.Belly < -Sunk) GD.Print($"    (its hull's deepest: {Under(after.Lowest, v)}; as placed, there: {s.Belly:F2} at {s.Lowest:F1})");
                    var bare = v.Structure.Cells().Select(c => v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, c.pos)).ToGodot()).Where(p => !Zone.Streamer.CollidesAt(p)).ToList();
                    GD.Print($"    ({bare.Count} of its {v.Structure.Count} blocks stand over ground that has no collision{(bare.Count == 0 ? "" : $", the nearest {bare.Min(p => new Vector2(p.X - v.Body.InParentPosition.X, p.Z - v.Body.InParentPosition.Z).Length()):F0} m from its origin")})");
                    flown++;
                    if (!still || Hangs(after) || after.Belly < -Sunk || MathF.Abs(after.Over - s.Over) > Apart || harm > 1e-5f)
                        landed.Add($"{which}: as placed {Said(s)}; landed {Said(after)}, at rest {still}, damage {v.Body.Damage:F4}, {trees:F4} of it from trees, having met {(met.Count == 0 ? "nothing" : string.Join("; ", met))}");
                }
                if (_game.Survivor.Seated == v) _game.Survivor.StandUp();
                _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X + 40f, at.Z) + Vector3.Up * 0.3f).ToNumerics());
                foreach (int x in Play.Drive.Wait(5)) yield return x;
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(5)) yield return x;
            }
        }
        if (stood < 4 || uneven < 2 || flown < 2) throw new InvalidOperationException($"SET-UP MISS: {stood} craft stood, {uneven} of them on uneven ground, and {flown} flown: too few to tell");
        Check(hangs.Count == 0, $"a craft set down whole stands on its legs, every foot that can on its own ground ({stood} set down{All(hangs)})");
        Check(sunk.Count == 0, $"and none of its hull is in the ground ({stood} set down{All(sunk)})");
        Check(stirred.Count == 0, $"woken, it neither drops nor slides ({stood} set down{All(stirred)})");
        Check(landed.Count == 0, $"flown up and landed on the same spot it stands as it was placed, every foot on its ground, unharmed by it ({flown} flown{All(landed)})");
    }

    static string All(List<string> l) => l.Count == 0 ? "" : $"; {l.Count} not: {string.Join("; ", l)}";

    internal static string Said(Stood s) => $"its feet {(s.Gaps.Count == 0 ? "none" : string.Join(", ", s.Gaps.Select(g => g.ToString("F2"))))} m off the ground{(s.Gaps.Count == 0 ? "" : $" ({string.Join(", ", s.Cells.Select(g => g.ToString("F2")))} by its cells)")}, its hull's lowest {s.Belly:F2} m over it, its middle {s.Over:F2}";

    /// <summary>A foot hangs though the craft could come lower, its hull and its first pad still over the ground; without legs, its hull does.</summary>
    internal static bool Hangs(Stood s) => (s.Gaps.Count == 0 ? s.Belly : MathF.Min(s.Gaps.Max(), s.Belly)) > LandingGear.Touch;

    Structure Starter(string name) => _game.Menu.Root.Blueprints.Library.Starters.FirstOrDefault(e => e.Name == name)?.Plan ?? throw new InvalidOperationException($"SET-UP MISS: no stock {name}");

    /// <summary>How it stands against the ground's own shape: each foot's gap with its leg full out, its hull's lowest underside over the ground, its origin over the mean ground under its feet (or middle).</summary>
    Stood Look(Vessel v) => Look(Zone, v);

    internal static Stood Look(SurfaceZone zone, Vessel v)
    {
        float Over(N3 local) { Vector3 p = v.Body.InParentPoint(local).ToGodot(); return p.Y - zone.Grounds.Top(p.X, p.Z); }
        Vector3 lowest = default;
        GearLeg[] legs = v.Spec?.Legs ?? Array.Empty<GearLeg>();
        Vector3[] feet = Array.ConvertAll(legs, l => v.Body.InParentPoint(l.Hip - N3.UnitY * l.Length).ToGodot()); // (along its own down, as its legs reach)
        var gaps = feet.Select(p => MathF.Max(0f, p.Y - zone.Grounds.Face(p.X, p.Z))).ToList();
        var cells = feet.Select(p => MathF.Max(0f, p.Y - zone.Grounds.Top(p.X, p.Z))).ToList();
        float cell = v.Structure.Grid.CellSize, belly = float.PositiveInfinity;
        foreach (var column in v.Structure.Cells().Select(c => c.pos).GroupBy(p => (p.X, p.Z)))
        {
            N3 under = StructureBridge.CellCenter(v.Structure, column.MinBy(p => p.Y)) - N3.UnitY * (cell * 0.5f);
            for (int k = 0; k < 4; k++)
            {
                N3 corner = under + new N3((k & 1) - 0.5f, 0f, (k >> 1) - 0.5f) * (cell * 0.98f);
                if (Over(corner) is var o && o < belly) (belly, lowest) = (o, v.Body.InParentPoint(corner).ToGodot());
            }
        }
        N3 at = v.Body.InParentPosition;
        float ground = legs.Length > 0 ? legs.Average(l => v.Body.InParentPoint(l.Hip).ToGodot() is var p ? zone.Grounds.Top(p.X, p.Z) : 0f) : zone.Grounds.Top(at.X, at.Z);
        return new Stood(at.Y - ground, gaps, cells, belly, lowest);
    }

    /// <summary>What is under a point of a hull that stands in the ground: the ground's own shape there, and what collides from 6 m over it down.</summary>
    string Under(Vector3 p, Vessel v)
    {
        var hit = Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(p with { Y = Zone.Grounds.Top(p.X, p.Z) + 6f }, p + Vector3.Down * 10f, GalHack.Physics.Engine.Mask.Rest.Bits));
        return $"{p:F1}, the ground's top there {Zone.Grounds.Top(p.X, p.Z):F2}, natural {Zone.Grounds.NaturalAt(p.X, p.Z).Y:F2}, solid just under its top {Zone.Grounds.Solid(p with { Y = Zone.Grounds.Top(p.X, p.Z) - 0.1f })}; the first that collides {(hit.Count == 0 ? "nothing" : $"{hit["position"].AsVector3().Y:F2}, {(hit["collider"].AsGodotObject() as Node)?.GetPath()}")}; {_game.Survivor.WorldFeet.DistanceTo(p):F0} m from the sleeper, {new Vector2(p.X - v.Body.InParentPosition.X, p.Z - v.Body.InParentPosition.Z).Length():F0} m from the point collision streams round, and the ground collides there: {Zone.Streamer.CollidesAt(p)}";
    }

    Slice.Construction.WholePlacement _job;
    string _why;

    /// <summary>Creative's PLACE, the sleeper stood off the spot so its middle is the first PLACE tries.</summary>
    IEnumerable<int> Place(Structure plan, Vector3 at, Action<Vessel> placed)
    {
        Vector3 stand = at + Vector3.Back * (Radius(plan) + 3f);
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        (_game.Survivor.Yaw, _game.Survivor.Pitch) = (0f, 0f);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        _job = _game.Builder.PlaceWhole(plan);
        for (int t = 0; t < 900 && !_job.Done; t++) yield return 0;
        _why = _job.Why;
        for (int t = 0; t < 600 && _job.Vessel is { } v && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
        placed(_job.Vessel);
    }

    /// <summary>STAGING: sat at its controls, its bank full. Then by the pilot's own keys: up ten metres, and down on the spot it stood on.</summary>
    IEnumerable<int> UpAndDown(Vessel v, N3 put)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        if (_game.Survivor.Seated != v && !_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {v.Name}");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 1200 && v.Body.InParentPosition.Y < put.Y + 10f; i++) yield return 0;
        _game.Controls.ReleaseAll();
        if (v.Body.InParentPosition.Y < put.Y + 5f) throw new InvalidOperationException($"SET-UP MISS: the {v.Name} never rose off its spot ({v.Body.InParentPosition.Y - put.Y:F1} m up)");
        foreach (int x in Play.Drive.Pilot.Land(v, put.ToGodot(), 60f)) yield return x;
        foreach (int x in Play.Drive.Wait(120)) yield return x;
    }

    static float Radius(Structure plan)
    {
        var (lo, hi) = plan.Bounds();
        return 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * plan.Grid.CellSize;
    }

    /// <summary>Three spots for a plan near the start, dry and clear: the flattest, one middling, and the most uneven PLACE takes for its size.</summary>
    List<(string What, Vector3 At, float Range)> Sites(Structure plan)
    {
        var (lo, hi) = plan.Bounds();
        float cell = plan.Grid.CellSize, hx = (hi.X - lo.X + 1) * 0.5f * cell, hz = (hi.Z - lo.Z + 1) * 0.5f * cell, radius = Radius(plan);
        float takes = Math.Clamp(0.2f * radius, 0.75f, 6f) * 0.85f; // (a share of its size, as far as its legs are likely to reach)
        var found = new List<(Vector3 At, float Range)>();
        for (float r = 30f + radius; r <= Within; r += MathF.Max(12f, radius * 0.6f))
            for (float a = 0f; a < MathF.Tau; a += MathF.Max(12f, radius * 0.6f) / r)
            {
                Vector3 at = _game.Start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r;
                float top = float.MinValue, low = float.MaxValue;
                bool dry = true;
                for (int i = 0; i <= 8 && dry && top - low <= takes; i++)
                    for (int j = 0; j <= 8 && dry; j++)
                    {
                        float x = at.X + hx * (i / 4f - 1f), z = at.Z + hz * (j / 4f - 1f), h = Zone.Grounds.Natural(x, z);
                        (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
                        dry = h > 1f && !(Zone.Water != null && Zone.Water.LiquidAt(x, z, out _));
                    }
                at.Y = Zone.Grounds.Natural(at.X, at.Z);
                if (!dry || top - low > takes || Zone.Vessels.Any(o => o.Body.InParentPosition.ToGodot().DistanceTo(at) < radius + 30f)
                    || Zone.Devices.Any(d => d.GlobalPosition.DistanceTo(at) < radius + 8f) || Play.RuinAt(at, radius + 4f) || Play.Hollowed(at, radius)) continue;
                found.Add((at, top - low));
            }
        if (found.Count < 3) { GD.Print($"  ({plan.Name}: only {found.Count} clear spots within {Within:F0} m)"); return found.Select(f => ("the ground there is", f.At, f.Range)).ToList(); }
        found.Sort((a, b) => a.Range.CompareTo(b.Range));
        return new() { ("flat ground", found[0].At, found[0].Range), ("uneven ground", found[found.Count * 2 / 3].At, found[found.Count * 2 / 3].Range), ("the most uneven PLACE takes", found[^1].At, found[^1].Range) };
    }
}
