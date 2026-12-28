using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class PlaceOnLegsTest
{
    /// <summary>How far off the ground's faces a craft just set down may still hang, m (Planning's figure).</summary>
    const float OffFaces = 0.05f;

    /// <summary>Stands PLACE's spot is looked at from for each craft, and how many of them, those that leave it furthest off, it is set down from.</summary>
    const int FaceLooks = 150, FacePresses = 2;

    /// <summary>
    /// What a craft stands on is the ground as it is drawn and as it collides, up to 15 cm off where its cells have it on steep broken ground. Of many spots PLACE finds it is set down on those that
    /// leave it furthest off the faces, and looked at before anything wakes it (--part=faces runs only this).
    /// </summary>
    IEnumerable<int> OnTheFaces(params Structure[] plans)
    {
        var random = GalHack.Testing.Rolls.Of(nameof(OnTheFaces));
        var off = new List<string>();
        int looked = 0, set = 0;
        float most = 0f, found = 0f;
        foreach (Structure plan in plans)
        {
            var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            var spots = new List<(Vector3 At, float Yaw, float Low)>();
            for (int i = 0; i < 4 * FaceLooks && spots.Count < FaceLooks; i++) // (near the start, and over the whole world where it is flat there)
            {
                float a = random.NextSingle() * MathF.Tau, d = 40f + random.NextSingle() * (i % 2 == 0 ? 1500f : 7000f), yaw = random.NextSingle() * MathF.Tau;
                Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
                if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _) || Play.RuinAt(stand, 80f)) continue;
                _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
                _game.Survivor.Yaw = yaw;
                yield return 0;
                if (_game.Builder.FindSite(plan, out Transform3D spot, out _)) spots.Add((stand, yaw, MathF.Abs(Low(stands, spot))));
            }
            looked += spots.Count;
            GD.Print($"  (memory after {looked} looks: {Held()})");
            foreach (var (stand, yaw, low) in spots.OrderByDescending(s => s.Low).Take(FacePresses))
            {
                found = MathF.Max(found, low);
                _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
                _game.Survivor.Yaw = yaw;
                yield return 0;
                _job = _game.Builder.PlaceWhole(plan);
                for (int t = 0; t < 1800 && !_job.Done; t++) yield return 0;
                if (_job.Vessel is not { } v) { off.Add($"{plan.Name} at {stand:F0}: {_job.Why}"); continue; }
                set++;
                for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
                foreach (int x in Play.Drive.Wait(30)) yield return x;
                // As it was set down: how much lower it would stand, or how deep in the ground it is.
                var at = new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot());
                float hangs = Low(stands, at);
                bool rests = v.Controller.Frozen;
                Vector3 box = new(stands.Reach + 3f, stands.Reach + 12f, stands.Reach + 3f);
                float into = new GroundFaces(Zone, at.Origin - box, at.Origin + box).Into(plan, at);
                v.Controller.Wake(v.Body);
                foreach (int x in Play.Drive.Wait(240)) yield return x;
                float moved = (v.Body.WorldPosition.ToGodot() - at.Origin).Length();
                most = MathF.Max(most, MathF.Abs(hangs));
                string one = $"{plan.Name} at {at.Origin:F1} stands {hangs:F3} m off the faces under it, moved {moved:F3} m once woken, the ground up to {into:F3} m into its hull between the points it is asked at";
                GD.Print($"  ({one}; found in {_job.SiteMs:F0} ms, the search's worst tick {_job.SiteTickMs:F1})");
                if (!rests || MathF.Abs(hangs) > OffFaces || moved > OffFaces) off.Add(one);
                _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(5)) yield return x;
            }
        }
        if (set == 0) { Fail("SET-UP MISS: PLACE found no spot near the start for any craft"); yield break; }
        Check(off.Count == 0, $"a craft PLACE has just set down stands on the ground's own faces before anything wakes it, on the most broken of the spots it finds ({looked} looked at, {set} set down, {most:F3} m off at the most{All(off)})");
    }

    /// <summary>What is kept of the ground as the world made it, and what the process holds, now.</summary>
    string Held() => $"{Zone.Planet.Terrain.Store.Base.Count} of the ground's chunks kept, {GC.GetTotalMemory(false) / 1048576.0:F0} MB managed ({GC.GetTotalMemory(true) / 1048576.0:F0} of it in use), {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / 1048576.0:F0} MB in all";

    /// <summary>
    /// --part=cost: what one press of PLACE takes and keeps, and one search of a visiting ship's: how many chunks of the ground as the world made it are made for it and kept, the memory, and the time.
    /// From stands where the ground round the sleeper is there already, as when somebody plays, with everything kept let go first. Figures only.
    /// </summary>
    IEnumerable<int> Costs(Structure plan)
    {
        var random = GalHack.Testing.Rolls.Of(nameof(Costs));
        var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        var kept = Zone.Planet.Terrain.Store.Base;
        for (int i = 0; i < 6; i++)
        {
            float a = random.NextSingle() * MathF.Tau, d = 200f + random.NextSingle() * 3000f, yaw = random.NextSingle() * MathF.Tau;
            Vector3 stand = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(stand.X, stand.Z, out _)) continue;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.3f).ToNumerics());
            _game.Survivor.Yaw = yaw;
            foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
            foreach (int x in Play.Drive.Wait(300)) yield return x;
            int round = kept.Count;
            long full = GC.GetTotalMemory(true);
            // As it is played: what is round the sleeper kept already.
            bool found = _game.Builder.FindSite(plan, out Transform3D spot, out string why);
            string told = $"{(found ? $"at {spot.Origin:F0}" : why)}; with what is round the sleeper kept ({round} chunks): {kept.Count - round} chunks more";
            // And from nothing.
            kept.Clear();
            long before = GC.GetTotalMemory(true);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _game.Builder.FindSite(plan, out _, out _);
            double cold = clock.Elapsed.TotalMilliseconds;
            int made = kept.Count;
            long holds = GC.GetTotalMemory(true) - before;
            clock.Restart();
            _game.Builder.FindSite(plan, out _, out _);
            double warm = clock.Elapsed.TotalMilliseconds;
            // Each reading of the ground by itself, over every spot a press looks at till one fits: the thread's own work, the least of five.
            var grounds = Zone.Grounds;
            Func<float, float, float> top = (x, z) => grounds.Top(x, z);
            var all = Ahead(Zone, plan, stand, yaw).ToList();
            double Work(Underfoot on, out double worst)
            {
                double least = double.PositiveInfinity;
                worst = double.PositiveInfinity;
                for (int k = 0; k < 5; k++)
                {
                    double sum = 0.0, most = 0.0;
                    foreach (var (turn, origin, _, _) in all)
                    {
                        ulong from = FrameProbe.Cycles();
                        bool fits = stands.On(on, turn, origin.X, origin.Z) is (_, 0f);
                        double ms = (FrameProbe.Cycles() - from) / Math.Max(1.0, FrameProbe.CyclesPerMs);
                        (sum, most) = (sum + ms, Math.Max(most, ms));
                        if (fits) break;
                    }
                    (least, worst) = (Math.Min(least, sum), Math.Min(worst, most));
                }
                return least;
            }
            double cells = Work(new(top, top, top, grounds.Solid, false), out double cellsWorst), faces = Work(Underfoot.Ground(Zone), out double facesWorst);
            GD.Print($"cost |   the looks alone, the thread's own work: by the cells {cells:F1} ms, {cellsWorst:F2} the most for a spot; by the faces {faces:F1} ms, {facesWorst:F2} the most for a spot");
            // A visiting ship's looks at the ground, as many as a press's and as far off, from nothing.
            kept.Clear();
            before = GC.GetTotalMemory(true);
            var land = new Slice.Places.LandingGround(Zone.Planet, Zone.Infra, new(), stand.ToNumerics(), 90f, stands.Pad);
            int looks = 0;
            clock.Restart();
            foreach (var (turn, origin, _, _) in Ahead(Zone, plan, stand, yaw))
            {
                looks++;
                stands.On(land.FloorAt(origin.ToNumerics(), stands.Reach), turn, origin.X, origin.Z);
            }
            double ship = clock.Elapsed.TotalMilliseconds;
            GD.Print($"cost | {plan.Name} pressed at {stand:F0} facing {yaw:F2}: {told}; from nothing: {made} chunks kept, {holds / 1048576.0:F1} MB, {cold:F0} ms, and {warm:F0} ms again; a visiting ship's {looks} looks there: {kept.Count} chunks, {(GC.GetTotalMemory(true) - before) / 1048576.0:F1} MB, {ship:F0} ms; {full / 1048576.0:F0} MB managed before it");
            _job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !_job.Done; t++) yield return 0;
            GD.Print($"cost |   pressed: found in {_job.SiteMs:F0} ms, the search's worst tick {_job.SiteTickMs:F1} ms, the press's {_job.WorstTickMs:F1}; {_job.Why ?? "placed"}; {Held()}");
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.3f).ToNumerics());
            if (_job.Vessel is { } v) Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
    }

    /// <summary>
    /// How far off a craft stands from where its legs would have it on the faces of the ground under it, m: lower, till every foot is on them that can be before a pad's own face or its hull is (one
    /// with its ground further down hangs, which is <see cref="HungTooFar"/>'s); under 0, how deep its hull or a pad is in them.
    /// </summary>
    float Low(Standing stands, Transform3D at)
    {
        Vector3 box = new(stands.Reach + 3f, stands.Reach + 12f, stands.Reach + 3f);
        var faces = new GroundFaces(Zone, at.Origin - box, at.Origin + box);
        float Over(Vector3 p) => faces.At(p.X, p.Z) is { Count: > 0 } tops ? p.Y - tops[^1] : float.PositiveInfinity;
        float room = MathF.Min(stands.Underside.Min(p => Over(at * p)), stands.Legs.Min(l => Over(at * l.Hip.ToGodot())));
        if (room < 0f) return room;
        var reach = stands.Legs.Select(l => Over(at * (l.Hip.ToGodot() + Vector3.Down * l.Length))).Where(over => over < room - 0.03f).ToList(); // (its hull is kept 2 cm clear; a foot that would only just reach is neither here nor there)
        return reach.Count > 0 ? MathF.Max(reach.Max(), 0f) : room;
    }
}
