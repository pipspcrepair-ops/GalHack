using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A long look meets the land where the eye does, past the ground's streamed collision too (T7.55, "A long look goes through a hill"). On a fresh
/// random world: lines of 50, 300 and 2,000 m over the land, each against the height map walked by the half metre; a gunner's mark on ridges and on
/// what stands past them; and a turret with a Husk behind a rise, which it leaves alone, and one in plain sight, which it fires at. Printed: what a look costs.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/LongLookTest.tscn [-Extra '--seed=N'] (<c>--part=looks|rise</c>, <c>--shots=DIR</c>)
/// </summary>
public partial class LongLookTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Zone => _game.Zone;
    readonly HashSet<ulong> _ours = new();

    protected override IEnumerable<int> Scenario()
    {
        MinSpec.Apply(new Dictionary<string, string> { ["screen"] = "0" }); // --minspec=1: the minimum spec's CPU stand-in
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        Harness.Spare(_game, "the subject is what a look meets, not the body");
        if (Arg("part") is null or "looks") foreach (int x in Looks()) yield return x;
        if (Arg("part") is null or "rise") foreach (int x in Rise()) yield return x;
        if (Arg("part") is null or "base") foreach (int x in Fight()) yield return x;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    float Land(Vector3 p) => Zone.Grounds.Natural(p.X, p.Z);
    float Over(Vector3 p) => p.Y - Land(p);
    const float Skin = 0.3f; // (the land between the corners a metre apart is flat to the game and bends a little here)
    Vector3 Ground(Vector3 p) => p with { Y = Land(p) };

    Vector3 Around(Vector3 mid, float least, float most)
    {
        float round = (float)Rolled.NextDouble() * MathF.Tau, off = least + (most - least) * (float)Rolled.NextDouble();
        return Ground(mid + new Vector3(MathF.Cos(round), 0f, MathF.Sin(round)) * off);
    }

    /// <summary>The land a line goes into, by the half metre: where first, and where first by more than an eye could overlook that far off (a quarter metre, and a hundredth of the way).</summary>
    (float First, float Plain) Walked(Vector3 a, Vector3 dir, float len)
    {
        float first = float.PositiveInfinity;
        for (float d = 0.5f; d <= len; d += 0.5f)
        {
            float over = Over(a + dir * d);
            if (over > Skin) continue;
            first = MathF.Min(first, d);
            if (over < -MathF.Max(0.25f, d * 0.01f)) return (first, d);
        }
        return (first, float.PositiveInfinity);
    }

    /// <summary>Does a point lie between the lowest and the highest corner of the metre of ground it is over?</summary>
    bool Hung(Vector3 p)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int x = 0; x <= 1; x++) for (int z = 0; z <= 1; z++) { float h = Land(new Vector3(Mathf.Floor(p.X) + x, 0f, Mathf.Floor(p.Z) + z)); (low, high) = (MathF.Min(low, h), MathF.Max(high, h)); }
        return p.Y > low - Skin && p.Y < high + Skin;
    }

    IEnumerable<int> Looks()
    {
        Vector3 home = _game.Survivor.WorldFeet;
        const float Clear = 150f; // (past the collision round the sleeper)
        foreach (var (len, lines) in new[] { (50f, 120), (300f, 80), (2000f, 40) })
        {
            int into = 0, missed = 0, off = 0, other = 0, hidden = 0;
            string worst = "";
            var ms = new List<double>();
            var read = new List<int>();
            for (int i = 0; i < lines; i++)
            {
                if (i % 4 == 0) yield return 0;
                Vector3 eye = Around(home, Clear + len, Clear + len + 600f) + Vector3.Up * (2f + 18f * (float)Rolled.NextDouble());
                // Onto a point on or a little over the land, that far off or nearer: over one ridge and into the next, or on.
                Vector3 to = Around(eye, len * 0.3f, len) + Vector3.Up * (12f * (float)Rolled.NextDouble() - 1f), dir = (to - eye).Normalized();
                long began = Stopwatch.GetTimestamp();
                bool met = _game.Arms.Sweep(eye.ToNumerics(), (eye + dir * len).ToNumerics(), null, 0, 0f, out ShotHit hit);
                ms.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                read.Add(_game.Arms.ColumnsRead);
                if (met && (hit.Kind != HitKind.Ground || hit.Thing != null)) { other++; continue; } // (a tree says ground too, and which it is)
                var (first, plain) = Walked(eye, dir, len);
                if (float.IsFinite(first)) into++;
                if (float.IsFinite(first) && first < eye.DistanceTo(to) - 5f) hidden++;
                if (plain + MathF.Max(1f, plain * 0.0075f) < (met ? hit.Distance : len)) { missed++; worst = $"; one from {eye:F1} along {dir:F3} goes into the land {plain:F1} m off, met {(met ? $"{hit.Distance:F1} m off" : "nowhere")}"; }
                // (On its face, to the metre its faces are wide: a cliff's rises metres in a step, so a metre before is clear of the land and one past is in it;
                // and along a cliff's foot the face it meets hangs between the corners of that metre, some up on the cliff and some down.)
                Vector3 on = hit.Point.ToGodot();
                if (met && MathF.Abs(Over(on)) > Skin && !(Over(on - dir) > -Skin && Over(on + dir) < Skin) && !Hung(on)) { off++; worst += $"; one from {eye:F1} along {dir:F3} met {hit.Kind} {hit.Distance:F2} m off, {Over(on):F2} m over the land, {Over(on - dir):F2} a metre before and {Over(on + dir):F2} one past, the line in it from {first:F1} m, plainly from {plain:F1}"; }
            }
            ms.Sort();
            read.Sort();
            if (into < lines / 5) throw new InvalidOperationException($"SET-UP MISS: only {into} of {lines} lines of {len} m go into the land");
            Check(missed == 0, $"no look of {len:F0} m goes through a hill ({missed} of {lines} do; {into} go into the land, {hidden} of them before what they were set on; {other} met something else first{worst})");
            Check(off == 0, $"a look of {len:F0} m meets the land on its face ({off} of {lines} off it{worst})");
            GD.Print($"  (a look of {len:F0} m: {ms[ms.Count / 2]:F4} ms the middle, {ms[(int)(ms.Count * 0.95)]:F4} the 95th of 100, {ms[^1]:F3} the worst; {read[read.Count / 2]} columns read, {read[^1]} the most)");
        }

        // A gunner's mark, by the view it is taken from: on a ridge, and on what stands past it.
        Vessel v = Vessel.SpawnBase(Zone, TestRows.Ours(TurretTest.Deck(Zone.Data.Catalogue, "turret-minigun")), (Around(home, 20f, 25f) + Vector3.Up * 0.5f).ToNumerics(), 0f);
        int ridges = 0, past = 0, wrong = 0;
        string which = "";
        for (int i = 0; i < 4000 && (ridges < 6 || past < 6); i++)
        {
            if (i % 40 == 0) yield return 0;
            Vector3 eye = Around(home, 400f, 1200f) + Vector3.Up * (4f + 10f * (float)Rolled.NextDouble()), far = Around(eye, 200f, 900f);
            Vector3 dir = (far - eye).Normalized();
            // The nearest the line comes to the land on its way: well over it (past a ridge), or into it (on one).
            float least = float.MaxValue, at = 0f;
            for (float d = 20f; d < eye.DistanceTo(far) * 0.8f; d += 4f) if (Over(eye + dir * d) is var o && o < least) (least, at) = (o, d);
            bool ridge = least < -3f, over = least is > 1f and < 8f;
            if (ridge ? ridges >= 6 : !over || past >= 6) continue;
            var (first, seen) = Walked(eye, dir, 2000f);
            if (!float.IsFinite(seen)) continue;
            _game.FixedCamera = new Transform3D(Basis.LookingAt(dir, Vector3.Up), eye);
            foreach (int x in _drive.Wait(4)) yield return x;
            for (int t = 0; t < 60 && _game.Camera.GlobalTransform.Origin.DistanceTo(eye) > 0.05f; t++) yield return 0;
            if (_game.Camera.GlobalTransform.Origin.DistanceTo(eye) > 0.05f) throw new InvalidOperationException($"SET-UP MISS: the view stands at {_game.Camera.GlobalTransform.Origin:F1}, not at {eye:F1}");
            if (ridge) ridges++; else past++;
            Vector3 on = _game.GunnerMark(v);
            float mark = on.DistanceTo(eye), spare = MathF.Max(2f, seen * 0.02f);
            // (From where the line first brushes the land to where it plainly goes in: an eye can't tell those apart.)
            if (mark < first - spare || mark > seen + spare) { wrong++; which += $"; {(ridge ? "a ridge" : "past one")} {first:F1} to {seen:F1} m off marked at {mark:F1}, {Over(on):F1} m over the land"; }
        }
        _game.FixedCamera = null;
        if (ridges + past < 6) throw new InvalidOperationException($"SET-UP MISS: {ridges} ridges and {past} slopes past one to set a mark on");
        Check(wrong == 0, $"a gunner's mark on a ridge, and on what stands past one, sits where the eye sees it ({wrong} of {ridges} ridges and {past} past one don't{which})");
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// What a base full of turrets asks: two dozen, each on a mark of its own on the run 60 to 400 m off, each looking along its line every tick as
    /// a turret does, on new ground every three seconds, till the land stored for lines has been dropped and filled again. By count, not by the clock.
    /// </summary>
    IEnumerable<int> Fight()
    {
        const int Guns = 24, Rounds = 12, Ticks = 180, Soon = 60;
        Vector3 home = _game.Survivor.WorldFeet;
        var marks = new (Vector3 From, Vector3 At, Vector3 Way)[Guns];
        var looks = new List<double>();
        var slow = new List<(double Ms, string What)>();
        int most = 0, latest = 0, late = 0, waits = 0, heights = 0, settled = 0, met = 0;
        for (int round = 0; round < Rounds; round++)
        {
            Vector3 middle = Around(home, 700f, 2500f);
            for (int i = 0; i < Guns; i++)
            {
                Vector3 from = Ground(middle + new Vector3(i % 6 * 6f, 0f, i / 6 * 6f)) + Vector3.Up * 6f, at = Around(from, 60f, 400f);
                marks[i] = (from, at, ((Around(at, 5f, 6f) - at) with { Y = 0f }).Normalized() * 8f); // (m/s, a Husk on the run)
            }
            var known = new bool[Guns];
            for (int t = 0; t < Ticks; t++)
            {
                MinSpec.Hold();
                int read = 0;
                TimeSpan stopped = GC.GetTotalPauseDuration(), compiled = System.Runtime.JitInfo.GetCompilationTime();
                ulong own = FrameProbe.Cycles();
                long began = Stopwatch.GetTimestamp();
                for (int k = 0; k < Guns; k++)
                {
                    int i = (t + k) % Guns; // (each first in its turn, as a structure's turrets are)
                    Vector3 on = marks[i].At + marks[i].Way * (t / 60f);
                    on.Y = Zone.Grounds.Natural(on.X, on.Z) + 1f;
                    bool? hit = _game.Arms.Look(marks[i].From.ToNumerics(), on.ToNumerics(), null, out _);
                    read += _game.Arms.ColumnsRead;
                    if (hit == true) met++;
                    if (hit != null && !known[i]) (known[i], latest) = (true, Math.Max(latest, t));
                    else if (hit == null && known[i]) waits++;
                }
                double ms = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                looks.Add(ms);
                double work = FrameProbe.CyclesPerMs > 0 ? (FrameProbe.Cycles() - own) / FrameProbe.CyclesPerMs : ms;
                slow.Add((ms, $"its thread's own work {work:F1} ms, round {round} tick {t}, {read} heights, the collector {(GC.GetTotalPauseDuration() - stopped).TotalMilliseconds:F1} ms, compiling {(System.Runtime.JitInfo.GetCompilationTime() - compiled).TotalMilliseconds:F1}"));
                most = Math.Max(most, read);
                heights += read;
                if (t >= Soon) settled += read;
                if (t == Soon) late += known.Count(k => !k);
                yield return 0;
            }
        }
        // (The last line of a tick may be a few over: a point's four corners are asked for together, and none is begun with none left.)
        Check(most <= Arms.ArmsHost.HeightsATick, $"{Guns} turrets' looks work out no more than {Arms.ArmsHost.HeightsATick} new heights together in any tick, on new ground every {Ticks / 60} s ({most} the most, {heights} in all)");
        Check(late == 0, $"each of {Guns} turrets on new ground knows its line within a second ({late} of {Guns * Rounds} don't; the last by tick {latest}; known once, not known on {waits} of {Guns * Rounds * Ticks} looks)");
        double first = looks[0];
        looks.Sort();
        GD.Print($"  ({Guns} turrets' looks a tick, {met * 100 / (Rounds * Ticks * Guns)}% hidden: {looks[looks.Count / 2]:F3} ms the middle, {looks[(int)(looks.Count * 0.95)]:F3} the 95th of 100, {looks[(int)(looks.Count * 0.99)]:F3} the 99th, {looks[^1]:F3} the worst, {first:F3} the first; {settled / (float)(Rounds * (Ticks - Soon)):F0} new heights a tick after the first second)");
        foreach (var (ms, what) in slow.OrderByDescending(s => s.Ms).Take(5)) GD.Print($"  (a slow tick: {ms:F1} ms, {what})"); // (the rest it waited for a core)
    }

    /// <summary>STAGING: only what the scene puts near is near.</summary>
    void Keep()
    {
        for (int i = 0; i < Zone.Wildlife.SimCount; i++)
        {
            WildSim sim = Zone.Wildlife.SimAt(i, out _);
            foreach (Creature c in sim.Creatures.ToList()) if (!c.Removed && !_ours.Contains(c.Born)) sim.Remove(c);
        }
    }

    /// <summary>
    /// STAGING: till the wildlife's patch is laid round where the sleeper was put: a creature spawned in the one they came from ends at its edge,
    /// a kilometre off (barren 1364743332095373261).
    /// </summary>
    IEnumerable<int> Arrived()
    {
        for (int t = 0; t < 60 * 30 && !Zone.Wildlife.Settled; t++) yield return 0;
        if (!Zone.Wildlife.Settled) throw new InvalidOperationException("SET-UP MISS: no wildlife patch round the sleeper in 30 s");
    }

    Creature Husk(Vector3 at)
    {
        Creature c = Zone.Wildlife.Sim.Spawn(Husks.Turn(CharacterModel.Corpse(true), 7, DataFiles.LoadWildlife().Husks), Zone.Wildlife.PatchLocal(Ground(at)));
        _ours.Add(c.Born);
        return c;
    }

    Creature Now(Creature c) => Zone.Whose(c.Born) as Creature ?? c;

    IEnumerable<int> Rise()
    {
        // A place for a turret with a rise some way off, land hidden behind it, and another way land in plain sight. (Its guns stand about 4.5 m up.)
        const float Up = 4.5f, Step = 1.5f, Most = 110f, Back = 14f, Streamed = 52f, Down = 0.12f; // (it points 10 degrees down at most, and its deck may lie a little aslant)
        (Vector3 Site, Vector3 Hid, Vector3 Seen, float Deep, float Into) best = default;
        for (int i = 0; i < 260 && best.Deep < 6f; i++)
        {
            yield return 0;
            Vector3 site = Around(_game.Start, 0f, 900f);
            if (Zone.Water.LiquidAt(site.X, site.Z, out _) || Steep(site) > 2f) continue;
            Vector3 eyes = site + Vector3.Up * Up;
            (Vector3 At, float Deep, float Into) hid = default;
            Vector3? seen = null;
            for (int k = 0; k < 24; k++)
            {
                Vector3 way = BarTest.Ahead(k * MathF.Tau / 24f);
                var land = new List<float>();
                for (float d = 0f; d <= Most; d += Step) land.Add(Land(site + way * d));
                for (int j = (int)(45f / Step); j < land.Count; j += 3)
                {
                    float far = j * Step, mark = land[j] + 1f, deep = 0f, into = 0f, least = float.MaxValue;
                    for (int q = 2; q < j; q++)
                    {
                        float under = land[q] - Mathf.Lerp(eyes.Y, mark, q / (float)j);
                        if (under > 0f && into == 0f) into = q * Step;
                        deep = MathF.Max(deep, under);
                        least = MathF.Min(least, -under);
                    }
                    Vector3 at = Ground(site + way * far);
                    if (Zone.Water.LiquidAt(at.X, at.Z, out _) || mark - eyes.Y < -Down * far) continue;
                    if (into > Streamed - Back && deep > hid.Deep) hid = (at, deep, into);
                    if (least > 1f && far < 75f) seen ??= at;
                }
            }
            if (seen is Vector3 open && hid.Deep > best.Deep) best = (site, hid.At, open, hid.Deep, hid.Into);
        }
        if (best.Deep < 1.5f) throw new InvalidOperationException($"SET-UP MISS: no rise near the start hides land from a turret (at best {best.Deep:F1} m under it)");
        Vector3 aim = (best.Hid - best.Site) with { Y = 0f };
        aim = aim.Normalized();
        _game.Survivor.PlaceOutside((Ground(best.Site - aim * Back) + Vector3.Up * 0.3f).ToNumerics());
        for (int t = 0; t < 60 * 30 && !Zone.Streamer.CollidesAt(best.Site); t++) yield return 0;
        Playthrough.Clearing(Zone, best.Site, 60f);
        const string Turret = "turret-minigun";
        foreach (Vessel own in Zone.Vessels.Where(o => o.Structure.Claim.Ours).ToList()) Zone.Remove(own); // STAGING: and nothing of ours in its cone (the start bunker), or it rightly holds its fire
        Vessel v = Vessel.SpawnBase(Zone, TestRows.Ours(TurretTest.Deck(Zone.Data.Catalogue, Turret)), (Ground(best.Site) + Vector3.Up * 0.5f).ToNumerics(), MathF.Atan2(-aim.X, -aim.Z));
        v.Storage.Add("biofuel", 20);
        v.Storage.Add(Zone.Data.Mounts.OfItem(Turret).Ammo, 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (int x in Arrived()) yield return x;
        Playthrough.Clearing(Zone, best.Site, 60f);
        foreach (int x in _drive.Wait(10)) yield return x;

        Keep();
        Creature behind = Husk(best.Hid);
        int was = _game.Arms.MountedFired, on = 0;
        for (int t = 0; t < 60 * 4; t++)
        {
            Keep();
            yield return 0;
            if (v.Turrets.TargetOf(TurretTest.Gun) != null) on++;
            if (t == 150) foreach (int x in Picture(best.Site, best.Hid)) yield return x;
        }
        int fired = _game.Arms.MountedFired - was;
        Check(fired == 0 && on == 0, $"a turret leaves a Husk behind a rise alone: {best.Site.DistanceTo(best.Hid):F0} m off, the line to it {best.Deep:F1} m under the land at its lowest and into it {best.Into:F0} m out "
            + $"({fired} rounds in 4 s, on it {on} ticks, the Husk {(Now(behind).Dead ? "down" : "up")}; its last rounds met {_game.Arms.Recent()})");
        Creature open2 = Husk(best.Seen);
        was = _game.Arms.MountedFired;
        int took = 0;
        for (; took < 60 * 12 && !Now(open2).Dead; took++) { Keep(); yield return 0; }
        fired = _game.Arms.MountedFired - was;
        Check(fired > 0 && Now(open2).Dead, $"with one in plain sight {best.Site.DistanceTo(best.Seen):F0} m off it fires at that one, and it goes down ({fired} rounds, {(Now(open2).Dead ? $"down in {took / 60f:F1} s" : "still up")}; its last rounds met {_game.Arms.Recent()}{(Now(open2).Dead ? "" : "; " + Holds(v, open2))})");
        Zone.Remove(v);
        foreach (Creature c in new[] { behind, open2 }) if (!Now(c).Dead) Zone.Wildlife.SimOf(Now(c), out _).Kill(Now(c), null);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>What keeps the turret off one, and what the line to it meets.</summary>
    string Holds(Vessel v, Creature c)
    {
        var s = v.Structure;
        Block gun = s.Get(TurretTest.Gun);
        Vector3 eyes = v.ToWorld(s.PointOf(TurretTest.Gun, gun, Aiming.Of(s.LookOf(gun)).Value.Pitch.Pivot) * s.Grid.CellSize);
        if (!_game.Arms.Where(Now(c), out N.Vector3 mark)) return "it is nowhere";
        bool met = _game.Arms.Sweep(eyes.ToNumerics(), mark, v.Bar.MountOf(TurretTest.Gun), 0, 0f, out ShotHit hit);
        return $"{v.Turrets.Stops(TurretTest.Gun, Now(c), _game.Arms)}; the line to it from {eyes:F1} to {mark:F1} meets {(met ? $"{hit.Kind} {hit.Thing} {hit.Distance:F1} m off, {Over(hit.Point.ToGodot()):F1} m over the land" : "nothing")}; {(v.Powered ? "powered" : "no power")}, on {v.Turrets.TargetOf(TurretTest.Gun) ?? "nothing"}, {(v.Turrets.Holding(TurretTest.Gun) ? "shows it holds" : "shows nothing")}, it stands {Now(c).State}";
    }

    /// <summary>How far the land rises or falls round a deck, m.</summary>
    float Steep(Vector3 site)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (int x = -4; x <= 4; x += 4) for (int z = -4; z <= 4; z += 4) { float h = Land(site + new Vector3(x, 0f, z)); (low, high) = (MathF.Min(low, h), MathF.Max(high, h)); }
        return high - low;
    }

    /// <summary>The turret and what it is on, from behind it and from the side (<c>--shots=DIR</c>).</summary>
    IEnumerable<int> Picture(Vector3 site, Vector3 on)
    {
        if (Arg("shots") is not string dir) yield break;
        Vector3 way = ((on - site) with { Y = 0f }).Normalized(), side = way.Cross(Vector3.Up), mid = Ground(site.Lerp(on, 0.6f));
        foreach (var (name, eye, at) in new[] { ("behind", site - way * 9f + Vector3.Up * 8f + side * 3f, on), ("side", mid + side * site.DistanceTo(on) * 0.75f + Vector3.Up * 26f, mid) })
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in _drive.Wait(8)) yield return x;
            _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        }
        _game.FixedCamera = null;
    }
}
