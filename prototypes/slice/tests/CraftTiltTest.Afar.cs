using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Arms;
using Slice.Construction;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class CraftTiltTest
{
    /// <summary>How far off somebody is as they harm it, m: nothing is solid under it then, but one shot at is in sight.</summary>
    const float Afar = 100f;

    /// <summary>
    /// What wakes a craft at rest with nobody near it (--part=afar): from 100 m off rockets take blocks of it, or a craft shot down falls beside it. It stands as it stood, whether or not somebody has
    /// come up to it. And the ground gone from under all of it, it comes down, and doesn't wait for somebody to come. The Frigate and the Shuttle turned to a slope, the Shuttle's power on and off, and the
    /// Shuttle level.
    /// (That hole is staged: a gun's blast that reaches a hull leaves none, one further off doesn't reach a foot, what falls beside it digs under itself, and who digs there has the ground solid round them.)
    /// </summary>
    IEnumerable<int> FromAfar()
    {
        var shot = new List<string>();
        var fell = new List<string>();
        var hung = new List<string>();
        int shots = 0, falls = 0, holes = 0;
        var cases = new[] { ("Frigate", false, true), ("Shuttle", false, true), ("Shuttle", false, false), ("Shuttle", true, true) };
        Rolls.Of("which cases from afar").Shuffle(cases);
        foreach (var (name, level, power) in Arg("part") is null ? cases.Take(2) : cases)
        {
            if (Arg("craft") is { } only && only != name) continue;
            Structure plan = TestRows.Ours(Starter(name));
            Standing stands = StandsOf(plan);
            var harms = new Queue<Harm>(Enum.GetValues<Harm>());
            int shotAt = 0;
            while (harms.TryDequeue(out Harm harm))
            {
                (Vector3 At, Basis Turned)? found = null;
                if (level) foreach (int x in LevelAt(plan, WayOut.Of(plan).First(), 2.2f, s => found = s is var (a, h, _) ? (a, h) : null)) yield return x;
                else foreach (int x in Steepest(name, plan, stands, s => found = s is var (t, a, _) ? (a, t.Turned) : null)) yield return x;
                if (found is not var (spot, turned)) { Fail($"SET-UP MISS: no ground on {World} for the {name} {(level ? "level" : "turned")}"); continue; }
                Vector3 beside = Zone.Grounds.NaturalAt(spot.X + RoughGroundSweep.Reach(plan) + 6f, spot.Z) + Vector3.Up * 0.3f;
                _game.Survivor.PlaceOutside(beside.ToNumerics());
                foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
                Vessel v = Stand(Another(plan), turned, spot);
                v.PowerOn = power;
                v.ApplyEdits();
                foreach (int x in Play.Drive.Wait(90)) yield return x;
                void Wrong(string what)
                {
                    GD.Print($"  (not: {what})");
                    (harm switch { Harm.Shot => shot, Harm.Crash => fell, _ => hung }).Add(what);
                }
                // (One in sight from nowhere can't be shot at, and one whose core went with the blocks is a wreck then, which says nothing of a craft at rest: another one, four at the most.)
                void OneMore(string why)
                {
                    GD.Print($"  ({why}: another one)");
                    if (++shotAt < 4) harms.Enqueue(Harm.Shot);
                    else Wrong($"SET-UP MISS: {why}, the last of {shotAt}");
                }
                foreach (int x in Harmed(v, stands, harm, beside, Wrong, OneMore, () => _ = harm switch { Harm.Shot => shots++, Harm.Crash => falls++, _ => holes++ })) yield return x;
                _game.Survivor.PlaceOutside(beside.ToNumerics());
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(5)) yield return x;
            }
        }
        Check(shots > 0 && shot.Count == 0, $"blocks shot off a craft at rest from {Afar:F0} m off, nobody near it, leave it standing as it stood, and so it stands once somebody has come up to it ({shots} shot at{All(shot)})");
        Check(falls > 0 && fell.Count == 0, $"a craft shot down beside it, nobody near, leaves it standing as it stood too ({falls} fell{All(fell)})");
        Check(holes > 0 && hung.Count == 0, $"and the ground blown out from under all of it with nobody near, it comes down onto what is left and never hangs there ({holes} holes{All(hung)})");
    }

    enum Harm { Shot, Crash, Hole }

    /// <summary>It is harmed from afar, watched for seven seconds, and walked up to: how it stands then.</summary>
    IEnumerable<int> Harmed(Vessel v, Standing stands, Harm by, Vector3 beside, Action<string> wrong, Action<string> another, Action done)
    {
        string who = $"{v.Name}{(v.PowerOn ? "" : " without power")}, turned {Leans(v):F1} degrees";
        Vector3 middle = v.Body.WorldCenterOfMass.ToGodot();
        if (v.Controller is not { Frozen: true }) { wrong($"SET-UP MISS: {who}: not at rest"); yield break; }
        bool Solid() => Zone.Streamer.CollidesAt(v.Body.WorldPosition.ToGodot());
        Vector3? off = null;
        var hidden = new List<string>();
        for (int way = 0; way < 3 * 72 && off == null && hidden.Count < 12; way++)
        {
            (float s, float c) = MathF.SinCos(way * 5 % 72 * MathF.Tau / 72f);
            float ring = Afar + way / 72 * 20f;
            Vector3 p = Zone.Grounds.NaturalAt(middle.X + c * ring, middle.Z + s * ring);
            if (Zone.Water != null && Zone.Water.LiquidAt(p.X, p.Z, out _)) continue;
            yield return 0;
            // (Only one that is shot at has to be in sight: past the land first, and then from the eye of whoever stands there, as what grows between is solid only with somebody near it.)
            if (by == Harm.Shot && !(Clear(p + Vector3.Up * 1.7f, middle) && Sees(p + Vector3.Up * 1.7f, middle, v))) continue;
            _game.Survivor.PlaceOutside((p + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
            for (int t = 0; t < 900 && Solid(); t++) yield return 0;
            Vector3 eye = _game.Survivor.WorldFeet + Vector3.Up * 1.7f;
            if (Solid() || by != Harm.Shot || Clear(eye, middle) && Sees(eye, middle, v)) off = p;
            else if (_game.Arms.Stops(eye, (middle - eye).Normalized(), eye.DistanceTo(middle), null, out ShotHit met))
                hidden.Add($"{(met.Thing is Rid ? "a plant or a boulder" : met.Kind.ToString())} {met.Distance:F0} m out, {met.Point.Y - Zone.Grounds.Face(met.Point.X, met.Point.Z):F1} m over the ground");
            else hidden.Add("the land");
        }
        if (hidden.Count > 0) GD.Print($"  ({who}: not in sight from {hidden.Count} stands: {string.Join("; ", hidden)})");
        if (off == null && by == Harm.Shot) { another($"{who}: nowhere {Afar:F0} m off or more to shoot it from"); yield break; }
        if (off == null) { wrong($"SET-UP MISS: {who}: nowhere {Afar:F0} m off to stand"); yield break; }
        if (Solid()) { wrong($"SET-UP MISS: {who}: its ground is still solid with nobody within {Afar:F0} m"); yield break; }

        var was = (At: v.Body.WorldPosition, Turned: v.Body.WorldRotation);
        List<Vector3> feet = stands.Legs.Select(l => v.Body.WorldPoint(l.Hip + N3.UnitY * -l.Length).ToGodot()).ToList();
        List<float> ground = feet.Select(f => Zone.Grounds.Face(f.X, f.Z)).ToList();
        int blocks = v.Structure.BlockCount, legs = Legs(v), woken = -1, since = 0;
        float most = 0f;
        void Watched()
        {
            since++;
            if (woken < 0 && v.Controller is { Frozen: false }) woken = since;
            most = MathF.Max(most, (v.Body.WorldPosition - was.At).Length());
        }
        string harm;
        Vessel fell = null;
        if (by == Harm.Hole)
        {
            // STAGING: under all of its hull too, so nothing of it is left on the ground between them.
            var under = new List<Vector3>(feet);
            var stood = new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot());
            foreach (Vector3 p in stands.Underside.Select(p => stood * p))
                if (!under.Any(q => new Vector2(q.X - p.X, q.Z - p.Z).Length() < 3.5f)) under.Add(p with { Y = Zone.Grounds.Face(p.X, p.Z) });
            foreach (Vector3 p in under) Zone.Edits.Blast(p.ToNumerics(), 5f);
            var (short_, belly) = OnFaces(stands, stood);
            if (MathF.Min(short_.Min(), belly) < 1f) { wrong($"SET-UP MISS: {who}: {under.Count} holes, and its hull is still {belly:F2} m over the ground, a foot {short_.Min():F2}"); yield break; }
            harm = $"{under.Count} holes of 5 m blown under all of it, the nearest ground {MathF.Min(short_.Min(), belly):F1} m under it";
        }
        else if (by == Harm.Crash)
        {
            // A craft with no power left, coming down as near as its hull clears this one's by a metre, on the side that is nearest its middle.
            Structure wreck = TestRows.Ours(Another(Starter("Skiff")));
            float reach = RoughGroundSweep.Reach(wreck) + 1f;
            Vector3 at = default;
            for (int way = 0; way < 48; way++)
                for (float d = 2f; d < 40f; d += 0.5f)
                {
                    (float s, float c) = MathF.SinCos(way * MathF.Tau / 48f);
                    var p = new Vector3(middle.X + c * d, 0f, middle.Z + s * d);
                    p.Y = Zone.Grounds.Face(p.X, p.Z);
                    if (v.DistanceFromHull(v.Body.FromWorld(p.ToNumerics() with { Y = middle.Y }), reach + 1f) < reach) continue;
                    if (at == default || d < new Vector2(at.X - middle.X, at.Z - middle.Z).Length()) at = p;
                    break;
                }
            float? dug = null;
            void Cut(CraterInfo c) => dug = c.Radius;
            Zone.Physics.Cratered += Cut;
            fell = Vessel.Spawn(Zone, wreck, (at + Vector3.Up * 90f).ToNumerics(), 0f, landed: false);
            fell.PowerOn = false;
            fell.ApplyEdits();
            fell.Body.InParentVelocity = new N3(0f, -30f, 0f);
            for (int t = 0; t < 600 && dug == null; t++) { yield return 0; Watched(); }
            Zone.Physics.Cratered -= Cut;
            if (dug is not { } radius) { wrong($"SET-UP MISS: {who}: what fell beside it dug no crater"); Zone.Remove(fell); yield break; }
            harm = $"a Skiff fell {new Vector2(at.X - middle.X, at.Z - middle.Z).Length():F1} m from its middle and dug a crater of {radius:F1} m";
        }
        else
        {
            // A sleeper's own rockets first, then a ship's rocket turret from there, till a block goes.
            WeaponDef tube = _game.Arms.Table.Get("shoulder-tube"), turret = Zone.Data.Mounts.Get("turret-rocket"), gun = tube;
            int fired = 0, hits = _game.Arms.BlockHits;
            for (; fired < 12 && v.Structure.BlockCount == blocks; fired++)
            {
                gun = fired < 4 ? tube : turret;
                Vector3 eye = _game.Survivor.WorldFeet + Vector3.Up * 1.7f, to = middle - eye;
                float flies = to.Length() / gun.Speed;
                WorldFire.Fire(_game, gun, eye + to.Normalized() * 3f, middle + Vector3.Up * (gun == tube ? 0.5f * Zone.Physics.Zone.Strength * 0.08f * flies * flies : 0f));
                for (int t = 0; t < 60f * flies + 60f && v.Structure.BlockCount == blocks; t++) { yield return 0; Watched(); }
            }
            string shots = $"{Math.Min(fired, 4)} of a sleeper's rockets{(fired > 4 ? $" and {fired - 4} of a ship's turret" : "")}, {_game.Arms.BlockHits - hits} hits";
            if (v.Structure.BlockCount == blocks) { wrong($"SET-UP MISS: {who}: no block shot off it by {shots}"); yield break; }
            harm = shots;
        }
        for (int t = 0; t < 420; t++) { yield return 0; Watched(); }
        if (by == Harm.Shot && v.IsWreck)
        {
            another($"{who}: {harm}, {blocks - v.Structure.BlockCount} blocks lost and its core with them");
            yield break;
        }
        done();
        int kept = feet.Where((f, i) => MathF.Abs(Zone.Grounds.Face(f.X, f.Z) - ground[i]) < 0.05f).Count(), left = Legs(v);
        harm += $", {blocks - v.Structure.BlockCount} blocks lost, {legs - left} legs with them, the ground as it was under {kept} of {feet.Count} feet";
        GD.Print($"  ({who}: {harm}: {(woken < 0 ? "it never woke" : $"it woke {woken} ticks on")}, went {most:F2} m at the most; 7 s after {How(v, stands, was, out bool hung)})");
        var told = new List<string>();
        // (With a leg shot off it stands on the others, as it would with somebody near.)
        bool same = by != Harm.Hole && left == legs;
        if (by != Harm.Hole && kept < feet.Count) told.Add($"SET-UP MISS: {feet.Count - kept} of its feet lost their ground");
        if (by == Harm.Hole && kept > 0) told.Add($"SET-UP MISS: {kept} of its feet still have their ground");
        if (same) Told(v, was, "with nobody near", told);
        if (hung) told.Add("it hung there with nobody near");
        // Somebody comes up to it.
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        for (int t = 0; t < 1800 && !Zone.Streamer.CollidesAt(v.Body.WorldPosition.ToGodot()); t++) yield return 0;
        foreach (int x in Play.Drive.Wait(300)) yield return x;
        string after = How(v, stands, was, out hung);
        GD.Print($"  ({who}, somebody come up to it: {after})");
        if (same) Told(v, was, "somebody beside it", told);
        if (hung) told.Add("it hung there with somebody beside it");
        if (v.Controller is not { Frozen: true }) told.Add("it wasn't at rest 5 s after somebody came");
        if (told.Count > 0) wrong($"{who}: {harm}: {string.Join(", ", told)}");
        if (fell != null && Zone.Vessels.Contains(fell)) Zone.Remove(fell);
    }

    /// <summary>How it stands now, and whether it hangs over its ground: neither a foot nor its hull on it.</summary>
    string How(Vessel v, Standing stands, (N3 At, System.Numerics.Quaternion Turned) was, out bool hung)
    {
        var (feet, belly) = OnFaces(stands, new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot()));
        hung = MathF.Min(feet.Min(), belly) > LandingGear.Touch;
        return $"it is {(v.Controller is { Frozen: true } ? "at rest" : "AWAKE")}, {(v.Body.WorldPosition - was.At).Length():F2} m off and turned {Apart(v.Body.WorldRotation, was.Turned):F1} degrees from how it stood, its legs "
            + $"{v.Controller?.Gear?.Extension * 100f:F0}% out, its feet {string.Join(", ", feet.Select(f => $"{f * 100f:F0}"))} cm short of the ground, its hull {belly:F2} m over it";
    }

    /// <summary>A plan's blocks on a structure of its own: what is shot off that is not off the plan.</summary>
    static Structure Another(Structure plan) => Blueprint.Load(Blueprint.Save(plan), plan.Catalogue, out _);

    int Legs(Vessel v) => new StructureVessel(v.Structure, Zone.Data.Handling).Legs.Count();

    /// <summary>Whether the land's own heights stand clear of the line between them, as far as the last 15 m: out where nobody is no ground is solid, for a ray to meet.</summary>
    bool Clear(Vector3 eye, Vector3 aim)
    {
        float far = eye.DistanceTo(aim);
        for (float d = 2f; d < far - 15f; d += 1f)
        {
            Vector3 p = eye.Lerp(aim, d / far);
            if (Zone.Grounds.Face(p.X, p.Z) > p.Y - 0.5f) return false;
        }
        return true;
    }

    /// <summary>Whether a shot from there at its middle comes to the craft.</summary>
    bool Sees(Vector3 eye, Vector3 aim, Vessel v)
    {
        Vector3 to = aim - eye;
        return _game.Arms.Stops(eye, to.Normalized(), to.Length(), null, out ShotHit hit) && hit.Thing == v;
    }
}
