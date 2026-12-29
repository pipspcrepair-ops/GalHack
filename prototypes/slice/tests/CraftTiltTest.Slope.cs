using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Game;
using Slice.Orbit;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class CraftTiltTest
{
    /// <summary>The most a craft may be turned to a slope, degrees.</summary>
    internal const float MostTurn = 15f;

    /// <summary>How far off the ground's face a foot of it may stand and how deep in it its hull, m; how far it may stir at rest, m, and turn, degrees.</summary>
    const float OffFace = 0.05f, Sunk = 0.06f, Stirs = 0.05f, Turns = 0.5f;

    /// <summary>The stock craft on legs.</summary>
    static readonly string[] Crafts = { "Skiff", "Dart Fighter", "Shuttle", "Hauler", "Frigate" };

    internal static float Leans(Vessel v) => Mathf.RadToDeg(MathF.Acos(Math.Clamp(MathX.Up(v.Body.WorldRotation).Y, -1f, 1f)));

    /// <summary>
    /// PLACE pressed for every stock craft on legs where its legs take up no ground ahead with it level, but some with it turned (--part=slope): how it stands, and that it goes on standing so
    /// whatever wakes it, saved and loaded, and with its ground gone and back; then it lifts off.
    /// </summary>
    IEnumerable<int> OnSlopes()
    {
        var stood = new List<string>();
        var held = new List<string>();
        var flown = new List<string>();
        var aboard = new List<string>();
        var limits = new List<float>();
        int set = 0, lifts = 0;
        float steepest = 0f;
        string[] crafts = Crafts.ToArray();
        Rolls.Of("which craft are set on a slope").Shuffle(crafts);
        foreach (string name in crafts)
        {
            if (Arg("craft") is { } only && only != name) continue;
            if (Arg("part") is null && set == 2) break;
            Structure plan = TestRows.Ours(Starter(name));
            var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            (Vector3 At, float Yaw)? from = null;
            WholePlacement job = null;
            // (Where it stands with its way in over a cliff nobody gets aboard any craft: another stand is asked.)
            for (int tries = 0; tries < 6; tries++)
            {
                from = null;
                foreach (int x in Sloping(plan, stands, tries, s => from = s)) yield return x;
                if (from is not var (s, y)) break;
                _game.Survivor.PlaceOutside((s + Vector3.Up * 0.2f).ToNumerics());
                (_game.Survivor.Yaw, _game.Survivor.Pitch) = (y, 0f);
                yield return 0;
                job = _game.Builder.PlaceWhole(plan, Slice.Construction.Cargo.Stores(plan, Zone.Data, Zone.Physics.Zone.Strength));
                for (int t = 0; t < 3600 && !job.Done; t++) yield return 0;
                if (tries == 5 || job.Vessel is not { } put || WayOut.Of(plan).FirstOrDefault() is not { } door || Doorstep(door, new Transform3D(put.Body.WorldRotation.ToBasis(), put.Body.WorldPosition.ToGodot()))) break;
                GD.Print($"  ({name} at {put.Body.WorldPosition.ToGodot():F0} has its way in over a cliff: another stand)");
                Zone.Remove(put);
                foreach (int x in Play.Drive.Wait(5)) yield return x;
            }
            if (from is not var (stand, yaw)) { GD.Print($"  ({name}: no stand found that has only slopes ahead)"); continue; }
            set++;
            if (job.Vessel is not { } v) { stood.Add($"{name} from {stand:F0} facing {yaw:F2}: {job.Why}"); continue; }
            for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
            foreach (int x in Play.Drive.Wait(30)) yield return x;

            // How it stands, before anything wakes it: every foot down, its hull clear, turned no more than it takes and facing the way it was to.
            var at = new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot());
            float lean = Leans(v), quarter = MathF.Round(yaw / (Mathf.Pi * 0.5f)) * Mathf.Pi * 0.5f, off = Mathf.RadToDeg(MathF.Abs(MathX.WrapAngle(MathX.Heading(v.Body.WorldRotation) - quarter)));
            var (feet, belly) = OnFaces(stands, at);
            float takes = RoughGroundSweep.Turn(stands, (x, z) => Zone.Grounds.Top(x, z), new Basis(Vector3.Up, quarter), at.Origin, MostTurn + 2f, 0.05f, out _);
            string how = $"{name} at {at.Origin:F1}, turned {lean:F1} degrees where {takes:F1} is the least that has every foot down, {off:F1} off its heading, its feet {string.Join(", ", feet.Select(f => $"{f * 100f:F0}"))} cm past their reach of the ground's faces, its hull {belly:F2} m over them; found in {job.SiteMs:F0} ms, {job.SiteTickMs:F1} in the worst tick";
            GD.Print($"  ({how})");
            steepest = MathF.Max(steepest, lean);
            if (feet.Max() > OffFace || belly < -Sunk || lean > MostTurn + 0.1f || lean > takes + 1f || off > 3f || v.Controller is not { Frozen: true }) stood.Add(how);
            foreach (int x in Shot(v, $"{name}-slope", at * (Vector3.Right * 10f))) yield return x;

            Vessel left = v;
            foreach (int x in Proved(v, plan, stand, lean, held, aboard, flown, l => left = l)) yield return x;
            lifts++;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            Zone.Remove(left);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (Arg("craft") is null or "Shuttle") foreach (int x in LevelToo("Shuttle", held)) yield return x;
        foreach (int x in AtTheLimit(held, aboard, flown, t => { lifts++; limits.Add(t); })) yield return x;
        if (set == 0) { Fail($"SET-UP MISS: no stand on {World} has only slopes ahead for any craft"); yield break; }
        Check(stood.Count == 0, $"where a craft's legs take up no ground ahead with it level, PLACE turns it to the slope as far as every foot needs to stand and no further, its hull out of the ground ({set} pressed, turned {steepest:F1} degrees at the most{All(stood)})");
        Check(lifts > 0 && held.Count == 0, $"and it stands there, neither sliding nor turning, whatever wakes it, saved and loaded, and with its ground gone and back ({set} pressed{All(held)})");
        if (limits.Count == 0) Fail($"SET-UP MISS: no ground on {World} turns a craft at all");
        Check(limits.Count > 0 && aboard.Count == 0, $"and a sleeper gets aboard it as they do where it stands level, stands and walks on its deck with its core's gravity on and off, and it never stirs under them (the ones with a door that leads out, turned {string.Join(", ", limits.Select(t => $"{t:F1}"))} degrees too{All(aboard)})");
        Check(lifts > 0 && flown.Count == 0, $"and it lifts off clean, held at the angle it stood at till its pilot turns it ({lifts} flown{All(flown)})");
    }

    /// <summary>A craft that stands turned to its slope: it stands so whatever wakes it, with somebody about its deck, saved and loaded, and with its ground gone and back; then it lifts off.</summary>
    IEnumerable<int> Proved(Vessel v, Structure plan, Vector3 stand, float lean, List<string> held, List<string> aboard, List<string> flown, Action<Vessel> last)
    {
        Vector3 spot = v.Body.WorldPosition.ToGodot(), beside = Zone.Grounds.NaturalAt(spot.X + RoughGroundSweep.Reach(plan) + 6f, spot.Z) + Vector3.Up * 0.3f;
        var stirs = new List<string>();
        // Somebody near it, its ground solid under it; and it stands so whatever wakes it.
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        for (int t = 0; t < 1800 && !Zone.Streamer.CollidesAt(spot); t++) yield return 0;
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        foreach (int x in Holds(v, "at rest", () => { }, stirs)) yield return x;
        foreach (int x in Holds(v, "woken", () => v.Controller.Wake(v.Body), stirs)) yield return x;
        foreach (int x in Holds(v, "its ground dug at beside it", () => Zone.Physics.NotifyChanged(GalHack.Physics.Region.Around(v.Controller.Gear.FootGround[0], 1f)), stirs)) yield return x;
        foreach (int x in Walked(v, plan, lean, stirs, aboard)) yield return x;
        v.PowerOn = false;
        v.ApplyEdits();
        foreach (int x in Holds(v, "woken with its power off", () => v.Controller.Wake(v.Body), stirs)) yield return x;
        v.PowerOn = true;
        v.ApplyEdits();
        // Saved and loaded; and with everybody gone from there, till its ground isn't solid, and back.
        var before = (At: v.Body.WorldPosition, Turned: v.Body.WorldRotation);
        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, Zone);
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        v = WorldManager.PutBack(Zone, Seeds.Record(kept.Id), kept, new Bill());
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        Told(v, before, "saved and loaded", stirs);
        foreach (int x in Holds(v, "woken after a load", () => v.Controller.Wake(v.Body), stirs)) yield return x;
        foreach (int x in GoneAndBack(v, beside, before, stirs, l => v = l)) yield return x;
        if (stirs.Count > 0) held.Add($"{plan.Name}, turned {lean:F1} degrees: {string.Join(", ", stirs)}");

        // Off again: straight up its own way, nothing of it struck, and no turn but the pilot's.
        string said = null;
        foreach (int x in LiftsOff(v, s => said = s)) yield return x;
        if (said != null) flown.Add($"{plan.Name}, turned {lean:F1} degrees: {said}");
        last(v);
    }

    /// <summary>Everybody gone from about it till its ground isn't solid, woken there with its power on, off and on again, and loaded there from a save, its feet with nothing to find; and somebody back.</summary>
    IEnumerable<int> GoneAndBack(Vessel v, Vector3 beside, (N3 At, System.Numerics.Quaternion Turned) before, List<string> stirs, Action<Vessel> last)
    {
        Vector3 spot = v.Body.WorldPosition.ToGodot();
        Vector3 away = Zone.Grounds.NaturalAt(spot.X + 700f, spot.Z);
        _game.Survivor.PlaceOutside((away + Vector3.Up * 0.3f).ToNumerics());
        for (int t = 0; t < 900 && Zone.Streamer.CollidesAt(spot); t++) yield return 0;
        bool gone = !Zone.Streamer.CollidesAt(spot);
        foreach (int x in Holds(v, "woken with its ground gone", () => v.Controller.Wake(v.Body), stirs, gone: true)) yield return x;
        v.PowerOn = false;
        v.ApplyEdits();
        foreach (int x in Holds(v, "its power off with its ground gone", () => v.Controller.Wake(v.Body), stirs, gone: true)) yield return x;
        v.PowerOn = true;
        v.ApplyEdits();
        foreach (int x in Holds(v, "woken again with its ground gone", () => v.Controller.Wake(v.Body), stirs, gone: true)) yield return x;
        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, Zone);
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        last(v = WorldManager.PutBack(Zone, Seeds.Record(kept.Id), kept, new Bill()));
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        Told(v, before, "loaded with its ground gone", stirs);
        foreach (int x in Holds(v, "loaded and woken with its ground gone", () => v.Controller.Wake(v.Body), stirs, gone: true)) yield return x;
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        for (int t = 0; t < 1800 && !Zone.Streamer.CollidesAt(spot); t++) yield return 0;
        foreach (int x in Play.Drive.Wait(180)) yield return x;
        Told(v, before, gone ? "its ground gone and back" : "SET-UP MISS: its ground never went", stirs);
        if (!gone) stirs.Add("its ground never went, 700 m off");
        foreach (int x in Holds(v, "woken after its ground came back", () => v.Controller.Wake(v.Body), stirs)) yield return x;
    }

    /// <summary>One that stands level goes through the same with nobody near, as one turned to its slope is to do no worse.</summary>
    IEnumerable<int> LevelToo(string name, List<string> held)
    {
        Structure plan = TestRows.Ours(Starter(name));
        (Vector3 At, Basis Heading, float High)? found = null;
        foreach (int x in LevelAt(plan, WayOut.Of(plan).First(), 2.2f, s => found = s)) yield return x;
        if (found is not var (at, heading, _)) { held.Add($"SET-UP MISS: no ground found where {name} stands level"); yield break; }
        Vector3 beside = Zone.Grounds.NaturalAt(at.X + RoughGroundSweep.Reach(plan) + 6f, at.Z) + Vector3.Up * 0.3f;
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        Vessel v = Stand(plan, heading, at);
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        var stirs = new List<string>();
        foreach (int x in GoneAndBack(v, beside, (v.Body.WorldPosition, v.Body.WorldRotation), stirs, l => v = l)) yield return x;
        if (stirs.Count > 0) held.Add($"{name}, standing level: {string.Join(", ", stirs)}");
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    static string All(List<string> l) => l.Count == 0 ? "" : $"; {l.Count} not: {string.Join("; ", l)}";

    /// <summary>The Frigate and the Shuttle stood where they are turned as far as PLACE turns any, or on a flat world as far as any ground of it found turns them: judged by what that ground calls for, and proved the same (--part=steepest: only judged).</summary>
    IEnumerable<int> AtTheLimit(List<string> held, List<string> aboard, List<string> flown, Action<float> proved)
    {
        var seen = new List<string>();
        var wrong = new List<string>();
        foreach (string name in new[] { "Frigate", "Shuttle" })
        {
            if (Arg("craft") is { } only && only != name) continue;
            Structure plan = TestRows.Ours(Starter(name));
            var stands = StandsOf(plan);
            Underfoot ground = Underfoot.Ground(Zone);
            (Standing.Stance Stance, Vector3 At, Basis Level)? best = null;
            foreach (int x in Steepest(name, plan, stands, s => best = s)) yield return x;
            if (best is not var (stance, spot, level)) { GD.Print($"  ({name}: no ground found that turns it)"); continue; }
            float turn = Mathf.RadToDeg(stance.Lean);
            Vector3 stand = Zone.Grounds.NaturalAt(spot.X + RoughGroundSweep.Reach(plan) + 8f, spot.Z);
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
            Vessel v = Stand(plan, stance.Turned, spot);
            foreach (int x in Play.Drive.Wait(90)) yield return x;
            // What that ground calls for: the steepest way between two of its feet, what a level craft leaves under one, and the least of all turns that has every one down.
            var stood = new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot());
            var (feet, belly) = OnFaces(stands, stood);
            List<Vector3> under = stands.Legs.Select(l => spot + level * l.Hip.ToGodot()).Select(p => p with { Y = Zone.Grounds.Face(p.X, p.Z) }).ToList();
            float slope = under.SelectMany(p => under.Where(q => q != p).Select(q => Mathf.RadToDeg(MathF.Atan(MathF.Abs(p.Y - q.Y) / new Vector2(p.X - q.X, p.Z - q.Z).Length())))).Max();
            float takes = RoughGroundSweep.Turn(stands, (x, z) => Zone.Grounds.Top(x, z), level, spot, MostTurn + 2f, 0.05f, out _), hangs = stands.On(ground, level, spot.X, spot.Z, 99f)?.Gap ?? 99f;
            string how = $"{name} at {spot:F1}, on a slope of {slope:F1} degrees between its feet, where a level one leaves {hangs:F2} m under a foot{(hangs < 0.05f ? ", so nothing to turn for" : "")}: turned {Leans(v):F1} degrees where {takes:F1} is the least that has every foot down, its feet {string.Join(", ", feet.Select(f => $"{f * 100f:F0}"))} cm past their reach of the ground's faces, its hull {belly:F2} m over them";
            GD.Print($"  (on the steepest: {how})");
            seen.Add($"{name} {Leans(v):F1} degrees on {slope:F1}");
            if (feet.Max() > OffFace || belly < -Sunk || Leans(v) > MostTurn + 0.1f || Leans(v) > takes + 1f || v.Controller is not { Frozen: true }) wrong.Add(how);
            foreach (int x in Shot(v, $"{name}-limit", new Transform3D(stance.Turned, spot) * (Vector3.Right * 10f))) yield return x;
            if (Arg("part") != "steepest")
            {
                foreach (int x in Proved(v, plan, stand, turn, held, aboard, flown, l => v = l)) yield return x;
                proved(turn);
            }
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.3f).ToNumerics());
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        Check(seen.Count > 0 && wrong.Count == 0, $"on the steepest ground of a world a craft stands as that ground calls for, every foot down and its hull clear, turned no further than the least that does it ({string.Join(", ", seen)}{All(wrong)})");
    }

    /// <summary>Where on this world a craft stands turned the most, as far as PLACE turns any, every foot of it down and room for it there: how, where, and its heading with it level.</summary>
    IEnumerable<int> Steepest(string name, Structure plan, Standing stands, Action<(Standing.Stance Stance, Vector3 At, Basis Level)?> found)
    {
        Underfoot ground = Underfoot.Ground(Zone);
        var random = Rolls.Of($"limit {name}");
        (Standing.Stance Stance, Vector3 At, Basis Level)? best = null;
        for (int i = 0; i < 6000 && !(best?.Stance.Lean >= Mathf.DegToRad(MostTurn - 1.5f)); i++)
        {
            if (i % 5 == 0) yield return 0;
            float a = random.NextSingle() * MathF.Tau, d = 60f + random.NextSingle() * (i < 2000 ? 1500f : 7000f);
            Vector3 at = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _) || Play.RuinAt(at, 80f)) continue;
            var heading = new Basis(Vector3.Up, random.Next(4) * MathF.PI * 0.5f);
            if (stands.Turned(ground, heading, at.X, at.Z, stands.MostTurn) is not { Gap: < 0.02f } s || s.Lean <= (best?.Stance.Lean ?? 0f)) continue;
            at.Y = s.Y;
            if (RoughGroundSweep.Free(Zone, plan, s.Turned, at) && (WayOut.Of(plan).FirstOrDefault() is not { } door || Doorstep(door, new Transform3D(s.Turned, at)))) best = (s, at, heading);
        }
        found(best);
    }

    Standing StandsOf(Structure plan) => new(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);

    /// <summary>Somebody can come up to its way in over the ground before it: no cliff there.</summary>
    bool Doorstep(WayOut way, Transform3D at)
    {
        float edge = way.Level - MathF.Ceiling(WayOut.LevelOut / way.Cell) + 0.5f;
        Vector3 sill = at * At(way, edge), before = at * At(way, edge + 6f / way.Cell);
        float under = Zone.Grounds.Natural(sill.X, sill.Z);
        return sill.Y - under < 4f && MathF.Abs(under - Zone.Grounds.Natural(before.X, before.Z)) < 6f;
    }

    /// <summary>Somebody gets aboard by its way in, stands there and walks about, with the core's gravity on and then off; the craft stands still all the while.</summary>
    IEnumerable<int> Walked(Vessel v, Structure plan, float lean, List<string> stirs, List<string> wrong)
    {
        if (WayOut.Of(plan).FirstOrDefault() is not { } way) yield break;
        // How they get aboard it where it stands level, its way in as high over the ground as it is here.
        float high = Sill(way, new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot()));
        (Vector3 At, Basis Heading, float High)? alike = null;
        foreach (int x in LevelAt(plan, way, high, s => alike = s)) yield return x;
        if (alike is not var (spot, heading, there)) { wrong.Add($"SET-UP MISS: no ground found where {plan.Name} stands level, to compare with"); yield break; }
        Vector3 beside = Zone.Grounds.NaturalAt(spot.X + RoughGroundSweep.Reach(plan) + 5f, spot.Z) + Vector3.Up * 0.3f;
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        Vessel level = Stand(plan, heading, spot);
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        int asLevel = Ways.Length;
        foreach (int x in Boards(level, way, w => asLevel = w)) yield return x;
        string flat = $"{(asLevel < Ways.Length ? Ways[asLevel] : "not aboard")} where it stands level, its way in {there:F2} m over the ground";
        GD.Print($"  ({plan.Name} level at {spot:F0}: {flat})");
        _game.Survivor.PlaceOutside(beside.ToNumerics());
        Zone.Remove(level);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        foreach (bool pulls in new[] { true, false })
        {
            string with = $"gravity {(pulls ? "on" : "off")}";
            v.SetGravity(pulls);
            var was = (At: v.Body.WorldPosition, Turned: v.Body.WorldRotation);
            int by = Ways.Length;
            foreach (int x in Boards(v, way, w => by = w)) yield return x;
            float slid = 0f, walked = 0f;
            bool on = by < Ways.Length;
            if (on)
            {
                // (Off the jetpack they come down some way in, still at 6 m/s a second later: from when they have come to a stand.)
                for (int t = 0; t < 300 && (t < 60 || _game.Survivor.Body.InParentVelocity.Length() > 0.05f); t++) yield return 0;
                N3 stood = _game.Survivor.Body.InParentPosition;
                foreach (int x in Play.Drive.Wait(120)) yield return x;
                slid = (_game.Survivor.Body.InParentPosition - stood).Length();
                // About the deck: in further and back, and to its sides.
                foreach (var (along, aside) in new[] { (-5f, 0f), (-1f, 0f), (-2.5f, 3f), (-2.5f, -3f) })
                {
                    stood = _game.Survivor.Body.InParentPosition;
                    for (int t = 0; t < 60; t++)
                    {
                        Play.Drive.Face(v.Body.WorldPoint((At(way, along) + new Vector3(way.Across.X, 0f, way.Across.Z) * aside + Vector3.Up * 1.6f).ToNumerics()).ToGodot());
                        Play.Drive.Controls.Hold(Key.W);
                        yield return 0;
                    }
                    Play.Drive.Controls.Hold(Key.W, false);
                    walked += (_game.Survivor.Body.InParentPosition - stood).Length();
                    on &= _game.Survivor.Aboard == v;
                }
                foreach (int x in Play.Drive.Wait(20)) yield return x;
            }
            // A crate let down on its deck.
            Body crate = CraftLegsTest.Crate(Zone, v.Body.WorldPoint((At(way, -2.5f) + Vector3.Up * 0.27f).ToNumerics()), 0.5f, v.Body.WorldRotation, out Node3D box);
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            N3 lay = v.Body.InParentToLocal(crate.WorldPosition);
            foreach (int x in Play.Drive.Wait(180)) yield return x;
            N3 lies = v.Body.InParentToLocal(crate.WorldPosition);
            float crept = (lies - lay).Length();
            string crated = $"a crate on its deck slid {crept:F2} m in 3 s";
            Zone.Physics.Unregister(crate);
            box.QueueFree();
            float went = (v.Body.WorldPosition - was.At).Length(), turned = Apart(v.Body.WorldRotation, was.Turned);
            string said = $"{plan.Name}, turned {lean:F1} degrees, its way in {high:F2} m over the ground, {with}: {(by < Ways.Length ? Ways[by] : "NOT aboard")} ({flat}), slid {slid:F2} m in 2 s standing, walked {walked:F1} m about its deck{(on ? "" : ", NOT aboard after")}, {crated}; it went {went:F2} m and turned {turned:F1} degrees";
            GD.Print($"  ({said})");
            if (by > asLevel || by == Ways.Length || !on || slid > 0.1f || walked < 2f || crept > 0.1f) wrong.Add(said);
            if (went > Stirs || turned > Turns) stirs.Add($"with somebody about its deck, {with}, it went {went:F2} m and turned {turned:F1} degrees");
        }
        v.SetGravity(true);
    }

    /// <summary>How high the edge of its way in is over the ground one stands on before it, m.</summary>
    float Sill(WayOut way, Transform3D at)
    {
        float edge = way.Level - MathF.Ceiling(WayOut.LevelOut / way.Cell) + 0.5f;
        Vector3 sill = at * At(way, edge), stand = at * At(way, edge + 0.5f / way.Cell);
        // (They stand before the hull, not under its edge: where the land falls away from the door that is lower.)
        return sill.Y - MathF.Min(Zone.Grounds.Natural(sill.X, sill.Z), Zone.Grounds.Natural(stand.X, stand.Z));
    }

    /// <summary>Ground its legs take up with it level, its way in as near to so high over the ground as any found has it.</summary>
    IEnumerable<int> LevelAt(Structure plan, WayOut way, float high, Action<(Vector3 At, Basis Heading, float High)?> found)
    {
        var random = Rolls.Of($"level {plan.Name}");
        Standing stands = StandsOf(plan);
        Underfoot ground = Underfoot.Ground(Zone);
        (Vector3 At, Basis Heading, float High)? best = null;
        for (int i = 0; i < 4000 && !(MathF.Abs((best?.High ?? 99f) - high) < 0.05f); i++)
        {
            if (i % 10 == 0) yield return 0;
            float a = random.NextSingle() * MathF.Tau, d = 60f + random.NextSingle() * (i < 2000 ? 1500f : 7000f);
            Vector3 at = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _) || Play.RuinAt(at, 80f)) continue;
            var heading = new Basis(Vector3.Up, random.Next(4) * MathF.PI * 0.5f);
            if (stands.On(ground, heading, at.X, at.Z, Standing.Any) is not var (y, _)) continue;
            at.Y = y;
            var there = new Transform3D(heading, at);
            float has = Sill(way, there);
            if (MathF.Abs(has - high) < MathF.Abs((best?.High ?? 99f) - high) && Doorstep(way, there) && RoughGroundSweep.Free(Zone, plan, heading, at)) best = (at, heading, has);
        }
        found(best);
    }

    /// <summary>A point of a craft's own, so far out from the edge of its first deck block at its way in (in, under 0), at its floor.</summary>
    static Vector3 At(WayOut way, float along) => new Vector3(way.First.X + way.Across.X * (way.Wide - 1) * 0.5f + way.Way.X * along, way.Foot - 0.5f, way.First.Z + way.Across.Z * (way.Wide - 1) * 0.5f + way.Way.Z * along) * way.Cell;

    /// <summary>From the ground before its way in to a point past its door: which of the ways it took (<see cref="Ways"/>), or none told.</summary>
    IEnumerable<int> Boards(Vessel v, WayOut way, Action<int> by)
    {
        float edge = way.Level - MathF.Ceiling(WayOut.LevelOut / way.Cell) + 0.5f;
        Vector3 World(Vector3 local) => v.Body.WorldPoint(local.ToNumerics()).ToGodot();
        Vector3 before = World(At(way, edge + 6f));
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(before.X, before.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in Play.Drive.Wait(40)) yield return x;
        string how = null;
        foreach (int x in Into(v, World, At(way, -1.5f), (edge + 1.5f) * way.Cell, h => how = h)) yield return x;
        if (how != null) by(Array.FindIndex(Ways, w => how.StartsWith(w)));
    }

    /// <summary>A stand from which none of the dry spots PLACE looks at has every foot of a craft down with it level, and one does with it turned within the limit.</summary>
    IEnumerable<int> Sloping(Structure plan, Standing stands, int nth, Action<(Vector3 At, float Yaw)> found)
    {
        var random = Rolls.Of($"slope {plan.Name}{(nth > 0 ? $" {nth}" : "")}");
        Func<float, float, float> top = (x, z) => Zone.Grounds.Top(x, z);
        for (int i = 0; i < 9000; i++) // (near the start, and over the whole world where it is flat there)
        {
            if (i % 10 == 0) yield return 0;
            float a = random.NextSingle() * MathF.Tau, d = 60f + random.NextSingle() * (i < 3000 ? 1500f : 7000f), yaw = random.NextSingle() * MathF.Tau;
            Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _) || Play.RuinAt(stand, 80f)) continue;
            var ahead = new List<(Basis Turn, Vector3 Origin, float Gap)>();
            bool level = false;
            foreach (var s in PlaceOnLegsTest.Ahead(Zone, plan, stand, yaw))
            {
                float gap = RoughGroundSweep.Stood(stands, top, s.Turn, s.Origin).Gap;
                if (level = gap < 0.3f) break;
                ahead.Add((s.Turn, s.Origin, gap));
            }
            if (level || ahead.Count < 100) continue;
            // (Three of the spots nearest to fitting: one that every foot stands on with some degrees to spare.)
            if (!ahead.OrderBy(s => s.Gap).Take(3).Any(s => RoughGroundSweep.Turn(stands, top, s.Turn, s.Origin, MostTurn - 2f, 0f, out _) < MostTurn - 2f)) continue;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            yield return 0;
            if ((_game.Survivor.WorldFeet - stand).Length() > 1f) continue;
            found((stand, yaw));
            yield break;
        }
    }

    /// <summary>A craft on the ground's own faces: how far each foot's reach falls short of them, m, and how far the lowest of its hull is over them, in them under 0.</summary>
    (float[] Feet, float Belly) OnFaces(Standing stands, Transform3D at)
    {
        Vector3 box = new(stands.Reach + 3f, stands.Reach + 12f, stands.Reach + 3f);
        var faces = new GroundFaces(Zone, at.Origin - box, at.Origin + box);
        float Over(Vector3 p) => faces.At(p.X, p.Z) is { Count: > 0 } tops ? p.Y - tops[^1] : float.PositiveInfinity;
        return (stands.Legs.Select(l => MathF.Max(0f, Over(at * (l.Hip.ToGodot() + Vector3.Down * l.Length)))).ToArray(), stands.Underside.Min(p => Over(at * p)));
    }

    /// <summary>
    /// Whatever is done to it, four seconds on it stands where and as it stood, and is at rest again. With nothing solid under it (nobody is near), where and as it stood at the end of them: with power it
    /// holds itself there awake, and without it falls a hand's breadth before the world holds it (<see cref="SurfaceZone.Held"/>).
    /// </summary>
    IEnumerable<int> Holds(Vessel v, string what, Action done, List<string> stirs, bool gone = false)
    {
        var was = (At: v.Body.WorldPosition, Turned: v.Body.WorldRotation);
        done();
        float most = 0f, turned = 0f, meanwhile = 0f;
        for (int t = 0; t < 240; t++)
        {
            yield return 0;
            meanwhile = MathF.Max(meanwhile, (v.Body.WorldPosition - was.At).Length());
            if (!gone || t == 239) (most, turned) = (MathF.Max(most, (v.Body.WorldPosition - was.At).Length()), MathF.Max(turned, Apart(v.Body.WorldRotation, was.Turned)));
        }
        if (gone) GD.Print($"  ({v.Name}, turned {Leans(v):F1} degrees, {what}: it went {meanwhile:F2} m at the most and is {most:F2} m off after 4 s)");
        if (most > Stirs || turned > Turns || !(gone && v.PowerOn) && v.Controller is not { Frozen: true }) stirs.Add($"{what} it went {most:F2} m ({(v.Body.WorldPosition - was.At).ToGodot():F2}) and turned {turned:F1} degrees{(v.Controller is { Frozen: true } ? "" : ", not at rest after 4 s")}");
    }

    void Told(Vessel v, (N3 At, System.Numerics.Quaternion Turned) was, string what, List<string> stirs)
    {
        float went = (Zone.Planet.NearestCopy(v.Body.WorldPosition.ToGodot(), was.At.ToGodot()) - was.At.ToGodot()).Length(), turned = Apart(v.Body.WorldRotation, was.Turned);
        if (went > Stirs || turned > Turns) stirs.Add($"{what} it is {went:F2} m off and turned {turned:F1} degrees from where it was");
    }

    static float Apart(System.Numerics.Quaternion a, System.Numerics.Quaternion b) => Mathf.RadToDeg(2f * MathF.Acos(Math.Clamp(MathF.Abs(System.Numerics.Quaternion.Dot(System.Numerics.Quaternion.Normalize(a), System.Numerics.Quaternion.Normalize(b))), 0f, 1f)));

    /// <summary>Its pilot throttles up from where it stands: what went wrong, or null.</summary>
    IEnumerable<int> LiftsOff(Vessel v, Action<string> wrong)
    {
        var struck = new List<string>();
        void Struck(ImpactInfo i) => struck.Add(i.ToString());
        N3 was = v.Body.WorldPosition, up = MathX.Up(v.Body.WorldRotation);
        var turned = v.Body.WorldRotation;
        int blocks = v.Structure.BlockCount;
        _game.Survivor.Sit(v);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        Zone.Physics.Impact += Struck;
        Play.Drive.Controls.Hold(Key.Space);
        float most = 0f;
        for (int t = 0; t < 600 && (v.Body.WorldPosition - was).Length() < 12f; t++)
        {
            yield return 0;
            most = MathF.Max(most, Apart(v.Body.WorldRotation, turned));
        }
        Play.Drive.Controls.Hold(Key.Space, false);
        Zone.Physics.Impact -= Struck;
        N3 went = v.Body.WorldPosition - was;
        float along = N3.Dot(went, up), aside = (went - up * along).Length();
        GD.Print($"  ({v.Name} lifts off: {along:F1} m along its own up, {aside:F1} aside, turned {most:F1} degrees; {struck.Count} struck{(struck.Count > 0 ? $": {struck[0]}" : "")}; '{v.Controller?.ConsoleMessage}')");
        if (along < 8f || struck.Count > 0 || most > 2f || v.Structure.BlockCount != blocks) wrong($"{along:F1} m up its own way and {aside:F1} aside, turned {most:F1} degrees, {struck.Count} struck{(struck.Count > 0 ? $" ({struck[0]})" : "")}, {blocks - v.Structure.BlockCount} blocks lost, '{v.Controller?.ConsoleMessage}'");
        _game.Survivor.StandUp();
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }
}
