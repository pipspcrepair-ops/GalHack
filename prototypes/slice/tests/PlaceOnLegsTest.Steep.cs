using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Slice.Vessels;
using N3 = System.Numerics.Vector3;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class PlaceOnLegsTest
{
    /// <summary>
    /// PLACE pressed where no ground ahead is as level as it once asked for (T4.5): a craft goes down on the best there is, its hull out of the ground, and stays
    /// put once woken; a base goes down on the slope as it is, with nothing added under it (--part=steep runs only this).
    /// </summary>
    IEnumerable<int> OnSteepGround(params Structure[] plans)
    {
        var random = GalHack.Testing.Rolls.Of(nameof(OnSteepGround));
        var refused = new List<string>();
        var stands = new List<string>();
        var added = new List<string>();
        var turned = new List<string>();
        int craft = 0, bases = 0;
        foreach (Structure plan in plans)
        {
            Standing own = plan.Mode == CoreMode.Base ? null : new(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            // A spot ahead that PLACE may take: a hair of a slide can lose the one there is, for a craft that may leave nothing under it.
            bool Fits(Vector3 stand, float yaw) => own == null || LeastGap(Zone, plan, own, stand, yaw) <= MostOf(own) * 0.9f;
            // (On a slope they can slide from where it was looked at, to where level ground lies ahead, or none that fits: another then.)
            (Vector3 At, float Yaw)? from = null;
            bool slid = true;
            for (int tries = 0; tries < 5 && slid; tries++)
            {
                from = null;
                for (int i = 0; i < 12000 && from == null; i++) // (near the start, and over the whole world where it is flat there)
                {
                    float a = random.NextSingle() * MathF.Tau, d = 40f + random.NextSingle() * (i < 4000 ? 1500f : 7000f), yaw = random.NextSingle() * MathF.Tau;
                    Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
                    if (i % 40 == 0) yield return 0;
                    if (!LevelAhead(Zone, plan, stand, yaw, out int dry) && dry >= 40 && !(plan.Mode == CoreMode.Base && LeastRise(Zone, plan, stand, yaw) > BaseFall - 0.5f) && !Play.RuinAt(stand, 80f) && Fits(stand, yaw)) from = (stand, yaw);
                }
                if (from is not { } at) break;
                _game.Survivor.PlaceOutside((at.At + Vector3.Up * 0.2f).ToNumerics());
                foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
                (_game.Survivor.Yaw, _game.Survivor.Pitch) = (at.Yaw, 0f);
                foreach (int x in Play.Drive.Wait(20)) yield return x;
                slid = LevelAhead(Zone, plan, _game.Survivor.WorldFeet, at.Yaw, out _) || !Fits(_game.Survivor.WorldFeet, at.Yaw);
            }
            if (from is not { } press) { GD.Print($"  ({plan.Name}: level ground lies ahead of every stand looked at)"); continue; }
            if (slid) { GD.Print($"  ({plan.Name}: they slid to where level ground lies ahead, or none that fits)"); continue; }
            _job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !_job.Done; t++) yield return 0;
            bool isBase = plan.Mode == CoreMode.Base;
            if (isBase) bases++;
            else craft++;
            if (_job.Vessel is not { } v) { refused.Add($"{plan.Name} at {press.At:F0}: {_job.Why}"); continue; }
            float quarter = MathF.Round(press.Yaw / (Mathf.Pi * 0.5f)) * Mathf.Pi * 0.5f, off = MathF.Abs(GalHack.Physics.MathX.WrapAngle(GalHack.Physics.MathX.Heading(v.Body.WorldRotation) - quarter));
            if (off > 0.01f) turned.Add($"{plan.Name}: {Mathf.RadToDeg(off):F0} degrees off it");
            for (int t = 0; t < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            if (isBase)
            {
                int raised = v.Structure.Cells().Select(c => (c.pos.X, c.pos.Z)).Distinct().Count(c =>
                {
                    Vector3 p = v.Body.WorldPoint(new N3(c.X, 0f, c.Z) * v.Structure.Grid.CellSize).ToGodot();
                    return Zone.Grounds.Top(p.X, p.Z) > Zone.Grounds.Natural(p.X, p.Z) + 0.6f;
                });
                GD.Print($"  ({plan.Name}, no level ground ahead: placed at {v.Body.WorldPosition.ToGodot():F1}, {v.Structure.BlockCount} blocks of {plan.BlockCount}, the ground raised in {raised} of its columns; found in {_job.SiteMs:F0} ms)");
                if (v.Structure.BlockCount != plan.BlockCount || raised > 0) added.Add($"{plan.Name}: {v.Structure.BlockCount} blocks of {plan.BlockCount}, the ground raised in {raised} columns");
            }
            else
            {
                N3 put = v.Body.WorldPosition;
                Stood s = Look(v);
                GD.Print($"  ({plan.Name}, no level ground ahead: {Said(s)}; found in {_job.SiteMs:F0} ms)");
                if (s.Gaps.Count > 0) v.Controller?.Wake(v.Body);
                float aside = 0f, settled = 0f;
                for (int i = 0; i < 240; i++)
                {
                    yield return 0;
                    if (s.Gaps.Count == 0) continue;
                    N3 gone = v.Body.WorldPosition - put;
                    (aside, settled) = (MathF.Max(aside, new Vector2(gone.X, gone.Z).Length()), MathF.Max(settled, MathF.Abs(gone.Y)));
                }
                // (Woken it comes down onto the ground's own faces, which lie a little lower than its cells have it where it is steep and broken: no further than a foot may be off it and stand.)
                if (Hangs(s) || s.Belly < -Sunk || Look(v).Belly < -Sunk || aside > Stirs || settled > GalHack.Physics.LandingGear.Touch) stands.Add($"{plan.Name}: {Said(s)}, moved {aside:F2} m aside and {settled:F2} m up or down once woken");
            }
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (craft == 0 || bases == 0) { Fail($"SET-UP MISS: no stand near the start with no level ground ahead for {(craft == 0 ? "a craft" : "a base")}"); yield break; }
        Check(refused.Count == 0, $"PLACE takes the best ground there is where none ahead is level ({craft} craft and {bases} bases pressed there{All(refused)})");
        Check(turned.Count == 0, $"PLACE turns what it sets down to the quarter turn nearest the way they face ({craft + bases - refused.Count} set down{All(turned)})");
        Check(stands.Count == 0, $"a craft stands there on what legs reach, its hull out of the ground, and stays put once woken ({craft} set down{All(stands)})");
        Check(added.Count == 0, $"a base goes down there as it is, nothing added under it ({bases} set down{All(added)})");
        foreach (int x in TooSteep()) yield return x;
    }

    float BaseFall => Zone.Data.Rules.Build.BaseFall;

    /// <summary>The most a craft may leave under a foot, past what counts as fitting it: none for one without legs (<see cref="Standing.Past"/>).</summary>
    internal static float MostOf(Standing stands) => stands.Legs.Count > 0 ? stands.Most : 0f;

    /// <summary>The least any spot PLACE looks at ahead of someone leaves under a craft's feet as the ground lies, m.</summary>
    internal static float LeastGap(SurfaceZone z, Structure plan, Standing stands, Vector3 from, float look) =>
        Ahead(z, plan, from, look).Select(s => GapAt(z, stands, s.Turn, s.Origin)).DefaultIfEmpty(float.PositiveInfinity).Min();

    static float GapAt(SurfaceZone z, Standing stands, Basis turn, Vector3 at) =>
        stands.On(Underfoot.Here(z, z.Grounds.NaturalAt(at.X, at.Z), at.X, at.Z, stands.Reach, stands.Pad), turn, at.X, at.Z)?.Gap ?? float.PositiveInfinity;

    /// <summary>
    /// The most a craft may leave under a foot (data/slice.json build.craftGap): from a stand where every spot PLACE looks at leaves more, it refuses and says so; from one where none is level but some
    /// leave less, it sets it down on one of those (--part=gap runs only this).
    /// </summary>
    IEnumerable<int> HungTooFar(params Structure[] plans)
    {
        var random = GalHack.Testing.Rolls.Of(nameof(HungTooFar));
        var (wrong, over, said) = (new List<string>(), new List<string>(), new List<string>());
        int refused = 0, took = 0;
        float most = 0f;
        // (In a window the processor may take the tiniest numbers for nothing, and a limit as small as those lets no spot through. No hidden run has shown it, so the limit itself is asked.)
        var tiny = plans.Select(p => (p.Name, Stands: new Standing(p, new StructureVessel(p, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap))).Where(p => !float.IsNormal(p.Stands.Past) || p.Stands.Past <= MostOf(p.Stands)).Select(p => p.Name).ToList();
        Check(tiny.Count == 0, $"what PLACE may leave under a craft is a length any processor counts, legs or none{All(tiny)}");
        foreach (Structure plan in plans)
        {
            var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            bool no = false, yes = false;
            for (int i = 0; i < 4000 && !(no && yes); i++) // (near the start, and over the whole world where it is flat there)
            {
                if (i % 10 == 0) yield return 0;
                float a = random.NextSingle() * MathF.Tau, d = 40f + random.NextSingle() * (i < 1500 ? 1500f : 7000f), yaw = random.NextSingle() * MathF.Tau;
                Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
                if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _) || LevelAhead(Zone, plan, stand, yaw, out int dry) || dry < 140 || Kind(stand) is not { } kind || (kind ? no : yes) || Play.RuinAt(stand, 80f)) continue;
                _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
                _game.Survivor.Yaw = yaw;
                yield return 0;
                if ((_game.Survivor.WorldFeet - stand).Length() > 1f || Kind(_game.Survivor.WorldFeet) != kind) continue;
                bool found = _game.Builder.FindSite(plan, out Transform3D frame, out string why);
                float left = found ? GapAt(Zone, stands, frame.Basis, frame.Origin) : 0f;
                string one = $"{plan.Name} from {stand:F0} facing {yaw:F2}, where {LeastGap(Zone, plan, stands, _game.Survivor.WorldFeet, yaw):F2} m is the least left under a foot and {MostOf(stands):F2} m the most allowed: {(found ? $"set down with {left:F2} m left" : why)}";
                said.Add(one);
                if (kind) (no, refused) = (true, refused + 1);
                else (yes, took) = (true, took + 1);
                if (kind ? found || why != "NO LEVEL GROUND AHEAD" : !found) wrong.Add(one);
                if (found && left > MostOf(stands) + 0.02f) over.Add(one);
                most = MathF.Max(most, left);

                // Every spot past the limit, one with legs turned to the slope as far as PLACE turns it too (true), some within it (false), or too near it to tell.
                bool? Kind(Vector3 from) => LeastGap(Zone, plan, stands, from, yaw) is var least && least <= MostOf(stands) * 0.9f ? false
                    : least > MostOf(stands) + (stands.Legs.Count > 0 ? 1f : 0.1f) && (stands.Legs.Count == 0 || !Turnable(from)) ? true : null;
                // (A look every three degrees, twelve ways round: a metre to spare for what lies between two.)
                bool Turnable(Vector3 from) => Ahead(Zone, plan, from, yaw).Any(s => Enumerable.Range(1, (int)MathF.Ceiling(CraftTiltTest.MostTurn / 3f)).Any(t => Enumerable.Range(0, 12).Any(k =>
                    RoughGroundSweep.Stood(stands, (x, z) => Zone.Grounds.Top(x, z), new Basis(new Vector3(MathF.Cos(k * MathF.Tau / 12f), 0f, MathF.Sin(k * MathF.Tau / 12f)), Mathf.DegToRad(t * 3f)) * s.Turn, s.Origin, MostOf(stands) + 1f).Gap <= MostOf(stands) + 1f)));
            }
        }
        foreach (string s in said) GD.Print($"  ({s})");
        if (refused == 0 || took == 0) { GD.Print($"  (nowhere {(refused == 0 ? "steep enough for a refusal" : "rough enough for one just within the limit")}: the limit isn't checked whole here)"); if (refused + took == 0) yield break; }
        Check(wrong.Count == 0, $"PLACE refuses a craft where every spot in reach leaves more under a foot than its size allows, however it is turned, NO LEVEL GROUND AHEAD, and takes one that leaves less ({refused} refused, {took} set down{All(wrong)})");
        Check(over.Count == 0, $"no craft is set down with more left under a foot than its size allows ({took} set down, {most:F2} m left at the most{All(over)})");
    }

    /// <summary>
    /// The most the ground may fall under a base (data/slice.json build.baseFall): from a stand where it falls more on every spot PLACE looks at, it refuses and says so; from one where the best falls just
    /// within that, it sets it down there; and from one where the nearest dry spot falls more, it goes on to one that doesn't. A floor of so many blocks each way, wide enough for this world's hills.
    /// </summary>
    IEnumerable<int> TooSteep()
    {
        var random = GalHack.Testing.Rolls.Of(nameof(TooSteep));
        var (refused, just, past) = (new List<string>(), new List<string>(), new List<string>());
        var (wrong, over) = (new List<string>(), new List<string>());
        foreach (int side in new[] { 9, 17, 25, 41 })
        {
            Structure floor = Blueprint.Load($"schema galhack.blueprint\nversion 1\nname \"Floor {side}\"\ngrid 1m\nmode base\nblock 0 0 0 core\nblock 1..{side - 1} 0 0 base-block\nblock 0..{side - 1} 0 1..{side - 1} base-block\n", Zone.Data.Catalogue, out var errors);
            if (floor == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the floor doesn't load: {string.Join("; ", errors)}");
            floor = TestRows.Ours(floor);
            for (int i = 0; i < 1500 && (refused.Count == 0 || just.Count == 0 || past.Count == 0); i++)
            {
                if (i % 20 == 0) yield return 0;
                float a = random.NextSingle() * MathF.Tau, d = 40f + random.NextSingle() * 2500f, yaw = random.NextSingle() * MathF.Tau;
                Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
                if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _)) continue;
                var ahead = Ahead(Zone, floor, stand, yaw).ToList();
                float least = ahead.Select(s => s.Rise).DefaultIfEmpty().Min();
                if (ahead.Count < 140) continue; // (some of it is under water: 145 it looks at)
                List<string> kind = least > BaseFall + 0.1f ? refused : least > BaseFall - 1.5f && least < BaseFall - 0.1f ? just : ahead[0].Rise > BaseFall + 0.1f && least < BaseFall - 0.1f ? past : null;
                if (kind == null || kind.Count > 0) continue;
                _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
                _game.Survivor.Yaw = yaw;
                yield return 0;
                if ((_game.Survivor.WorldFeet - stand).Length() > 1f) continue;
                least = Ahead(Zone, floor, _game.Survivor.WorldFeet, yaw).Min(s => s.Rise);
                bool found = _game.Builder.FindSite(floor, out Transform3D frame, out string why);
                float fall = found ? Ahead(Zone, floor, _game.Survivor.WorldFeet, yaw).Where(s => new Vector2(s.Origin.X - frame.Origin.X, s.Origin.Z - frame.Origin.Z).Length() < 0.1f).Select(s => s.Rise).DefaultIfEmpty(99f).Min() : 0f;
                string said = $"{floor.Name} from {stand:F0} facing {yaw:F2}, where the ground falls {least:F1} m at the least and {ahead[0].Rise:F1} m on the nearest spot: {(found ? $"set down on {fall:F1} m of fall" : why)}";
                kind.Add(said);
                if (kind == refused ? found || why != "NO LEVEL GROUND AHEAD" : !found) wrong.Add(said);
                if (found && fall > BaseFall) over.Add(said);
            }
        }
        foreach (string s in refused.Concat(just).Concat(past)) GD.Print($"  ({s})");
        if (refused.Count == 0 || just.Count == 0 || past.Count == 0) { GD.Print($"  (no hill near the start for {(refused.Count == 0 ? "a refusal" : just.Count == 0 ? "a spot just within it" : "a nearest spot past it")}: the limit isn't checked whole here)"); if (refused.Count + just.Count + past.Count == 0) yield break; }
        Check(wrong.Count == 0, $"PLACE refuses a base where every spot in reach falls over {BaseFall:F0} m, NO LEVEL GROUND AHEAD, and takes one just within that ({refused.Count} refused, {just.Count} just within it, {past.Count} past a nearer one{All(wrong)})");
        Check(over.Count == 0, $"no base is set down where the ground falls more under it than the rule allows ({just.Count + past.Count} set down{All(over)})");
    }

    /// <summary>
    /// PLACE pressed where the first ground ahead that is level enough by its old rule (6 m of rise under a big ship) would leave a foot in the air: of the spots it looks at it takes one every
    /// foot reaches with it level, or where there is none, the one that leaves the least under a foot turned to its slope (--part=feet runs only this; --plan=file.gbp and --presses=N to measure another craft).
    /// </summary>
    IEnumerable<int> EveryFoot(Structure plan, int presses)
    {
        var random = GalHack.Testing.Rolls.Of(nameof(EveryFoot));
        var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        float r = RoughGroundSweep.Reach(plan), hung = 0f, left = 0f;
        var worse = new List<string>();
        int pressed = 0, fitted = 0;
        for (int i = 0; i < 4000 && pressed < presses; i++)
        {
            if (i % 5 == 0) yield return 0;
            float a = random.NextSingle() * MathF.Tau, d = 40f + random.NextSingle() * 1500f, yaw = random.NextSingle() * MathF.Tau;
            Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _) || Play.RuinAt(stand, 80f)) continue;
            if (Took(stand, yaw) is not { } first || first < 0.5f) continue;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
            (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
            foreach (int x in Play.Drive.Wait(20)) yield return x;
            Vector3 feet = _game.Survivor.WorldFeet;
            first = Took(feet, yaw) ?? 0f;
            if (first < 0.5f) continue; // (they slid)
            _job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !_job.Done; t++) yield return 0;
            pressed++;
            string where = $"{plan.Name} pressed at {feet:F0}";
            if (_job.Vessel is not { } v)
            {
                // (Refused where every spot leaves more than a craft may stand with, it is as the rule has it, and nothing to judge here: the limit has its own check.)
                float had = Least(feet, yaw, 99f);
                GD.Print($"  ({where}: {_job.Why}; the least anywhere it looked is {had:F2} m, the most allowed {stands.Most:F2})");
                if (_job.Why == "NO LEVEL GROUND AHEAD" && had > stands.Most) pressed--;
                else worse.Add($"{where}: {_job.Why}, where {had:F2} m can be had of {stands.Most:F2} allowed");
                continue;
            }
            Vector3 at = v.Body.WorldPosition.ToGodot();
            float gap = Left(v.Body.WorldRotation.ToBasis(), at) ?? 99f, off = new Vector2(at.X - feet.X, at.Z - feet.Z).Length(), least = Least(feet, yaw, gap);
            // Nothing of the scatter's in her hull or under her legs either: its rocks and plants go as she is set down.
            int met = Zone.InTheWay(v.Structure, new Transform3D(v.Body.WorldRotation.ToBasis(), at), 0f, v.Spec.Legs).Count;
            Stood s = Look(v);
            (hung, left) = (MathF.Max(hung, first), MathF.Max(left, gap));
            if (gap == 0f) fitted++;
            GD.Print($"  ({where}: the first ground level enough by the old rule leaves {first:F2} m under a foot; it took one that leaves {gap:F2} m ({(gap == 0f ? "every foot reaches" : $"none fits: the least anywhere it looked is {least:F2}")}), turned {CraftTiltTest.Leans(v):F1} degrees, {off:F0} m off; found in {_job.SiteMs:F0} ms, the search's worst tick {_job.SiteTickMs:F1} ms, the press's {_job.WorstTickMs:F1}; {_job.Felled} plants and rocks gone from under her, {met} left in her way; {Said(s)})");
            if (met > 0 || gap > least + (CraftTiltTest.Leans(v) > 0.05f ? 0.05f : 0.02f) || s.Belly < -Sunk || s.Gaps.DefaultIfEmpty().Max() > gap + 0.1f) worse.Add($"{where}: {gap:F2} m left under a foot where {least:F2} m can be had; {met} rocks or plants in her way; {Said(s)}");
            foreach (int x in Snapped(v, $"feet-{plan.Name}-{pressed}")) yield return x;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (pressed == 0) { Fail($"SET-UP MISS: nowhere near the start would the old rule have left a foot of the {plan.Name} in the air"); yield break; }
        Check(worse.Count == 0, $"PLACE sets the biggest craft on legs down where every foot reaches its ground, or with none such ahead, where the least is left under one ({pressed} pressed where the old rule left up to {hung:F2} m: {fitted} fitted, {left:F2} m left at the most{All(worse)})");

        float? Left(Basis basis, Vector3 origin) => stands.On(Underfoot.Here(Zone, Zone.Grounds.NaturalAt(origin.X, origin.Z), origin.X, origin.Z, stands.Reach, stands.Pad), basis, origin.X, origin.Z)?.Gap;
        // The least any spot it looks at leaves under a foot, level or turned to the slope there, but those something stands on.
        float Least(Vector3 from, float yaw, float least)
        {
            var land = new Places.LandingGround(Zone.Planet, Zone.Infra, new(), from.ToNumerics(), 2f * r + 80f, stands.Pad);
            foreach (var (basis, origin, _, _) in Ahead(Zone, plan, from, yaw))
            {
                float other = Left(basis, origin) ?? 99f;
                if (other > 0f && stands.Turned(Underfoot.Ground(Zone), basis, origin.X, origin.Z, stands.MostTurn) is { } turned) other = MathF.Min(other, turned.Gap);
                if (other < least && !land.Taken(origin.ToNumerics(), r)) least = other;
            }
            return least;
        }
        // What main's rule left under a foot: at the first dry spot as level as it asked for.
        float? Took(Vector3 from, float yaw)
        {
            foreach (var (basis, origin, rise, takes) in Ahead(Zone, plan, from, yaw))
                if (rise <= takes) return Left(basis, origin);
            return null;
        }
    }

    /// <summary>--shots=folder: a craft as it stands, low from its side.</summary>
    IEnumerable<int> Snapped(Vessel v, string name)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        for (int t = 0; t < 900 && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
        foreach (int x in Harness.Noon(Zone, v.Body.WorldPosition.ToGodot())) yield return x;
        var (min, max) = v.Structure.Bounds();
        float size = (max - min).ToVector3().Length() * v.Structure.Grid.CellSize;
        Vector3 at = v.Body.WorldPosition.ToGodot(), side = v.Body.WorldRotation.ToBasis().X, eye = Zone.Grounds.NaturalAt(at.X + side.X * size * 0.8f, at.Z + side.Z * size * 0.8f);
        eye.Y = MathF.Max(eye.Y + 2.5f, at.Y - 1f);
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        string file = $"{dir}/{World.Kind}-{name.Replace(' ', '-').ToLowerInvariant()}.png";
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>How far the ground falls under a plan on the most level dry spot PLACE has ahead of someone, m; null where none is dry.</summary>
    public static float? LeastRise(SurfaceZone z, Structure plan, Vector3 from, float look)
    {
        float? least = null;
        foreach (var (_, _, rise, _) in Ahead(z, plan, from, look))
            if (!(rise >= least)) least = rise;
        return least;
    }

    /// <summary>
    /// Whether a spot PLACE looks at, ahead of someone, is dry and as level under a plan's footprint as PLACE asked for before it went by a craft's legs
    /// (its rule at c2c51c6d9: the ground within a share of the plan's size). And how many of its spots are dry.
    /// </summary>
    public static bool LevelAhead(SurfaceZone z, Structure plan, Vector3 from, float look, out int dry)
    {
        dry = 0;
        foreach (var (_, _, rise, takes) in Ahead(z, plan, from, look))
        {
            dry++;
            if (rise <= takes) return true;
        }
        return false;
    }

    /// <summary>The dry spots PLACE looks at ahead of someone, nearest first: how a plan would stand turned there, its origin's place on the map, how much the ground rises under its footprint, and how much its old rule took.</summary>
    internal static IEnumerable<(Basis Turn, Vector3 Origin, float Rise, float Takes)> Ahead(SurfaceZone z, Structure plan, Vector3 from, float look)
    {
        var (min, max) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        Vector3 lo = new Vector3(min.X, min.Y, min.Z) * cell - Vector3.One * cell * 0.5f, hi = new Vector3(max.X, max.Y, max.Z) * cell + Vector3.One * cell * 0.5f, centre = (lo + hi) * 0.5f;
        float sx = hi.X - lo.X, sz = hi.Z - lo.Z, radius = 0.5f * MathF.Sqrt(sx * sx + sz * sz);
        Basis basis = new(Vector3.Up, MathF.Round(look / (Mathf.Pi * 0.5f)) * Mathf.Pi * 0.5f), way = new(Vector3.Up, look);
        float takes = plan.Mode == CoreMode.Base ? Math.Clamp(0.1f * radius, 0.5f, 2.5f) : Math.Clamp(0.2f * radius, 0.75f, 6f), step = MathF.Max(cell, MathF.Max(sx, sz) / 8f);
        int nx = Math.Max(1, (int)MathF.Ceiling(sx / step)), nz = Math.Max(1, (int)MathF.Ceiling(sz / step));
        for (float d = radius + 3f; d <= radius + 60f; d += MathF.Max(2f, cell))
            foreach (float s in new[] { 0f, -0.7f, 0.7f, -1.4f, 1.4f })
            {
                Vector3 origin = from + way * Vector3.Forward * d + way * Vector3.Right * (s * radius) - basis * new Vector3(centre.X, 0f, centre.Z);
                (origin.X, origin.Z) = (MathF.Round(origin.X / cell) * cell, MathF.Round(origin.Z / cell) * cell);
                float top = float.MinValue, low = float.MaxValue;
                bool wet = false;
                for (int i = 0; i <= nx && !wet; i++)
                    for (int j = 0; j <= nz && !wet; j++)
                    {
                        Vector3 p = origin + basis * new Vector3(Mathf.Lerp(lo.X, hi.X, i / (float)nx), 0f, Mathf.Lerp(lo.Z, hi.Z, j / (float)nz));
                        float h = z.Grounds.Natural(p.X, p.Z);
                        (top, low, wet) = (MathF.Max(top, h), MathF.Min(low, h), z.Water != null && z.Water.LiquidAt(p.X, p.Z, out _));
                    }
                if (!wet) yield return (basis, origin, top - low, takes);
            }
    }
}
