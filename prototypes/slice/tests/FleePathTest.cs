using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using Wildlife;
using static GalHack.Testing.Checks;
using Terrain = Wildlife.Terrain;

namespace Slice.Tests;

/// <summary>
/// A creature frightened while it is well along another way (T4.10), this world's own walkers, each in a sim of its own. On open ground, ringed
/// by rocks with two gaps, so that it goes round something: its new way is taken from its start, and nothing throws (one that kept its place on
/// the old way read past the end of a shorter one, and every creature round it stood still that step). In a hall, its search handed to a worker
/// that answers ten steps later: it keeps to the way it has until then, and takes the answer from its start.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FleePathTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class FleePathTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    const float Dt = 1f / 60f;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        WorldLife life = Play.Game.Zone.Wildlife.Life;
        List<Species> walkers = life.Fauna.Species.Where(s => s.Rig == RigKind.Legged && !s.Flies && !s.Climbs && !s.Mechanical && s.Body.Size < 2.5f).Take(4).ToList();
        if (walkers.Count == 0) walkers.Add(life.Settlers);
        GD.Print($"  (frightened: {string.Join(", ", walkers.Select(s => s.CommonName))})");
        Outside(walkers);
        yield return 0;
        Inside(walkers);
    }

    /// <summary>A long way, and the creature at the end of it but one.</summary>
    static Vector3[] WellAlong(Creature c, Vector3 from, Vector3 to)
    {
        Vector3[] way = Enumerable.Range(0, 40).Select(k => from.Lerp(to, k / 39f)).ToArray();
        c.Path.Clear();
        c.Path.AddRange(way);
        (c.PathIndex, c.PathGoal, c.PathAge, c.Repath) = (38, way[^1], 0f, false);
        return way;
    }

    void Outside(List<Species> walkers)
    {
        int frights = 0, thrown = 0, farther = 0;
        string first = null;
        foreach (Species s in walkers)
            for (int spot = 0; spot < 6; spot++)
            {
                var nav = new NavGrid(60f, 3f);
                float gap = Rolled.NextSingle() * MathF.Tau;
                for (float a = 0f; a < MathF.PI - 0.8f; a += 0.2f)
                    foreach (float half in new[] { 0f, MathF.PI }) nav.AddObstacle(Vector3.Right.Rotated(Vector3.Up, gap + half + 0.4f + a) * 9f, 1.2f);
                var sim = new WildSim(life(), new Terrain((x, z) => 0f, 60f), nav) { Arms = Arming.Bare };
                Creature c = sim.Spawn(s, Vector3.Zero);
                WellAlong(c, new Vector3(-20f, 0f, 0f), new Vector3(1f, 0f, 0f));
                Vector3 fright = Vector3.Right.Rotated(Vector3.Up, Rolled.NextSingle() * MathF.Tau) * 5f;
                sim.Scare(c, fright, 4f);
                frights++;
                try
                {
                    for (int t = 0; t < 60 * 4; t++) sim.Step(Dt);
                }
                catch (Exception e)
                {
                    thrown++;
                    first ??= $"; first a {s.CommonName}: {e.GetType().Name} {e.StackTrace?.Split('\n')[Math.Min(1, e.StackTrace.Split('\n').Length - 1)].Trim()}";
                }
                if (WildSim.Flat(c.Position - fright).Length() > 7f) farther++;
            }
        Check(thrown == 0 && farther >= frights * 0.8f, $"frightened on open ground, well along another way, a creature takes its new way from its start and gets away: {thrown} of {frights} threw, {farther} got farther off{first}");

        WildlifeData life() => Play.Game.Zone.Wildlife.Life.Data;
    }

    void Inside(List<Species> walkers)
    {
        int frights = 0, kept = 0, taken = 0;
        var notes = new List<string>();
        foreach (Species s in walkers)
        {
            var hall = new Hall();
            Late job = null;
            var sim = new WildSim(Play.Game.Zone.Wildlife.Life.Data, new Terrain((x, z) => -50f, 60f), new NavGrid(60f, 3f)) { Arms = Arming.Bare };
            sim.SearchLater = search => job = new Late(search);
            Creature c = sim.SpawnIn(s, hall, new Vector3(0f, 0f, 0f));
            if (c.Removed) { notes.Add($"a {s.CommonName} doesn't fit the hall"); continue; }
            Vector3 fright = c.Position + Vector3.Right * 5f;
            Vector3[] way = WellAlong(c, c.Position + Vector3.Right * 8f, c.Position + Vector3.Left * 6f);
            (c.HasAway, c.AwayGoal, c.AwayFrom, c.AwayAt) = (true, way[^1], fright, sim.Time - 10f);
            sim.Scare(c, fright, 4f);
            c.FellAt = sim.Time;
            frights++;
            string why = null;
            try
            {
                for (int t = 0; t < 10 && why == null; t++)
                {
                    sim.Step(Dt);
                    if (!c.Path.SequenceEqual(way)) why = $"another way on step {t + 1}, {c.Path.Count} points, the nearest at {(c.Path.Count == 0 ? 0f : c.Path.Min(p => p.Y)):F0} m up";
                }
            }
            catch (Exception e) { why = $"threw {e.GetType().Name}"; }
            if (why == null && job != null) kept++;
            else notes.Add($"a {s.CommonName}: {why ?? "nothing asked"}");
            if (job == null || why != null) continue;
            job.Due = true;
            for (int t = 0; t < 20 && job.Answer == null; t++) sim.Step(Dt);
            if (job.Answer is { } a && c.PathIndex < Math.Max(1, c.Path.Count) && c.Path.SequenceEqual(a.Path)) taken++;
            else notes.Add($"a {s.CommonName}: answered with {job.Answer?.Path.Length ?? -1} points, has {c.Path.Count} and is at {c.PathIndex}");
        }
        string said = notes.Count > 0 ? $" ({string.Join("; ", notes)})" : "";
        if (frights == 0) { Fail($"SET-UP MISS: no walker of this world fits a hall 40 m long and 8 m high{said}"); return; }
        Check(kept == frights, $"in a hall, one that has asked a worker for a way out keeps the way it has till it is answered: {kept} of {frights}{said}");
        Check(taken == frights, $"and takes the answer from its start when it comes: {taken} of {frights}{said}");
    }

    /// <summary>A search kept waiting till it is <see cref="Due"/>, then made and taken.</summary>
    sealed class Late : IPathJob
    {
        readonly Func<PathAnswer> _search;
        public bool Due;
        public PathAnswer? Answer;
        public Late(Func<PathAnswer> search) => _search = search;
        public bool Taken(out PathAnswer answer)
        {
            answer = default;
            if (!Due) return false;
            Answer = answer = _search();
            return true;
        }
    }

    /// <summary>A hall 40 m long, 20 wide and 8 high, walled all round.</summary>
    sealed class Hall : ISolidSpace
    {
        public float Density(Vector3 p) => MathF.Max(MathF.Max(-p.Y, p.Y - 8f), MathF.Max(MathF.Abs(p.X) - 20f, MathF.Abs(p.Z) - 10f));
        public bool SolidCell(int x, int y, int z) => Density(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) > 0f;
    }
}
