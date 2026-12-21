using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Int3 = PoiGenerator.Gen.Int3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// People in places, the sleeper put among them where each check begins. On a fresh world a settlement of a random family
/// (a survivor hamlet, town or frontier base) is seated near the start and made peaceful (printed): its people go about their
/// day and you walk among them in peace; you can't walk through one standing in the way in, though walking into them presses
/// them aside; two of them meeting there get past each other; a braced guard holds longer; no capsule is left on anyone out of
/// range; their jobs set their days; made wary, its checkpoint warns you off and holds you at gunpoint; a Husk among them is
/// fought, fled or shut out; a wave on the wheel is answered and the sleeper's arm waves; a threat costs goodwill; a robbery is
/// remembered and spreads; night sends them in and morning brings them out; wildlife keeps out; a shot turns it hostile, they
/// take it in each in their own time and the unarmed run for cover; a silent carrier shows nothing in company and rises a Husk
/// alone with you. Then on a second fresh world (from the run's seed), scavengers camped in a large place of a random family: people,
/// not enemies, who watch and leave you be, with nothing that hunts on their storeys and wildlife keeping off their ground,
/// until a shot starts it.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlacePeopleTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class PlacePeopleTest : FocusScene
{
    static readonly string[] Settlements = { "survivor_hamlet", "survivor_town", "frontier_base" };
    protected override double WatchdogMinutes => 12;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Settlement(Pick(Settlements))) yield return x;
        // A band camped in a large place (a base, as it stands abandoned), whose storeys they don't keep are nobody's.
        var camps = PlaceSeat.Seatable().Where(f => f.Tier == PoiTier.Base && OccupancyLayer.Applies(f, PoiState.Abandoned) && f.StateWeights[(int)PoiState.Abandoned] > 0f).ToList();
        foreach (int x in Camp(Pick(camps).Id, World with { Seed = World.Seed ^ 0x5CA7E5UL })) yield return x;
    }

    /// <summary>On their feet and about: not asleep, sitting, down or drunk (a drunk lies where they fall, and a body down has no capsule).</summary>
    static bool Afoot(Town.Person q) => !q.Asleep && !q.Sitting && !q.Laid && q.Down <= 0f && q.Job != Wildlife.PersonRole.Drunk;

    static void TopUp(Game.Game game) => game.Suit.Vitals.Health = game.Suit.Sim.Data.Vitals.Health.Max;

    /// <summary>A settlement on a fresh world, its people about, and every check of them in turn, each set up where it begins.</summary>
    IEnumerable<int> Settlement(string family)
    {
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, World, family, mood: Mood.Wary)) yield return x;
        (Game.Game game, Driver drive) = (seat.Game, seat.Drive);
        var play = new Playthrough(game);
        GD.Print($"-- a {family}, {World} --");
        PoiSite site = PlaceSeat.Wanted(game, family);
        Check(site?.Instance.Townsfolk != null, $"the {family} its start wanted stands with people");
        if (site?.Instance.Townsfolk == null) { game.QueueFree(); yield break; }
        foreach (int x in seat.Arrive(site)) yield return x;
        Place place = seat.Place;
        Town town = place?.Memory.Town;
        Check(town != null && town.People.Count > 0 && place.Memory.Mood == Mood.Wary, $"it stands as a structure, its people about ({town?.People.Count}), and wary as its want asked ({place?.Memory.Mood})");
        if (town == null) { game.QueueFree(); yield break; }
        GD.Print($"  (TEST: the place made peaceful (it rolled {place.Memory.Mood}); creatures held still; the clock set to the middle of the day (it was {game.Zone.Sky.TimeOfDay:F2}), when every job is out)");
        place.Memory.Mood = Mood.Peaceful;
        Harness.TimeOfDay(game.Zone, 0.45);
        game.Zone.Wildlife.Frozen = true;
        foreach (int x in ToolInHand(play)) yield return x;
        for (var rolled = System.Diagnostics.Stopwatch.StartNew(); rolled.Elapsed.TotalSeconds < 60 && town.People.Any(p => p.Looks == null);) yield return 0; // (rolled on a worker: by the clock)
        // (Its own rolled carriers would rise as Husks among the scenes below, alone with someone, and a guard's gun goes up at one.)
        GD.Print($"  (TEST: its {town.CarriersAtStart} rolled carriers made clean: no Husk rises here but the one the carrier scene makes)");
        foreach (Town.Person q in town.People) q.Carrier = false;

        // Ten seconds among them: they go about their day, and what their bodies say changes cleanly.
        var before = town.People.ToDictionary(q => q, q => q.Pos);
        foreach (int x in drive.Wait(600)) yield return x;
        int moved = town.People.Count(q => q.Pos.DistanceTo(before[q]) > 1f), stayed = town.People.Count(q => q.Role is "vendor" or "worker" && q.Pos.DistanceTo(before[q]) < 1f);
        Check(town.Flickers == 0, $"what their bodies say changes cleanly: {town.People.Sum(q => q.ActChanges)} gestures, none flipped straight back ({town.Flickers})");
        Check(moved >= 2 && town.People.Any(q => q.Role is "rusher" or "wanderer" && q.Pos.DistanceTo(before[q]) > 2f), $"in 10 s {moved} of {town.People.Count} have gone somewhere; {stayed} vendors and workers keep to their places ({string.Join(", ", town.People.GroupBy(q => q.Role).Select(g => $"{g.Count()} {g.Key}"))})");

        // Through it at a walk and back among them: nobody minds. (Its people stand in the way of a walker at times: what is under
        // test is the peace over at least 8 m walked among them, not that the walker gets there.)
        var walk = new PlaceWalk(game, drive);
        var nav = place.Nav();
        Int3 here = walk.Here(place, nav);
        Vector3 start = game.Survivor.WorldFeet;
        var reach = nav.Reachable(here);
        ActivitySpot far = town.Data.Spots.Where(q => reach.Contains(q.Cell) && q.Cell.Manhattan(here) is >= 10 and <= 40).OrderByDescending(q => q.Cell.Manhattan(here)).FirstOrDefault();
        double health = game.Suit.HealthShare;
        float among = 0f;
        if (far != null)
        {
            foreach (int x in walk.To(place, far.Cell, _ => { })) { among = MathF.Max(among, game.Survivor.WorldFeet.DistanceTo(start)); yield return x; }
            foreach (int x in walk.To(place, here, _ => { })) yield return x;
        }
        Check(among >= 8f && place.Memory.Mood == Mood.Peaceful && town.GuardShots == 0 && town.GuardAims == 0 && game.Suit.HealthShare >= health - 0.3, $"walked among them {among:F0} m out ({far?.Cell.Manhattan(here)} cells to a spot of theirs) and back in peace (health {game.Suit.HealthShare * 100:F0}%): still {place.Memory.Mood}, no guard raised a gun{(walk.Notes.Count > 0 ? $" ({string.Join("; ", walk.Notes.TakeLast(1))})" : "")}{(far == null ? $"; no spot of theirs 10 to 40 cells on foot from {here} ({(nav.Standable(here) ? "a floor" : "not a floor")}, {reach.Count} cells reached, feet {place.FromWorld(start):F2})" : "")}");

        // In the way in: two meeting there get past each other; one standing there can't be walked through, but is pressed aside; a braced guard holds longer.
        foreach (int x in WayIn(game, drive, place, town)) yield return x;

        // Out of range, no capsule is left behind.
        Vector3 back = game.Survivor.WorldFeet;
        game.Survivor.PlaceOutside((back + new Vector3(0f, 0f, 160f) with { Y = game.Zone.Grounds.Natural(back.X, back.Z + 160f) + 0.3f }).ToNumerics());
        foreach (int x in drive.Wait(10)) yield return x;
        Check(town.SolidsInUse == 0, $"out of range, no capsule is left on anyone ({town.SolidsInUse} in use, {town.SolidsMade} ever made)");
        game.Survivor.PlaceOutside((back + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in drive.Wait(30)) yield return x;

        // Each job keeps its own day, from the generator: who they are, what they carry, how they get about.
        var jobs = town.People.Where(q => q.Looks != null).GroupBy(q => q.Job).ToDictionary(g => g.Key, g => g.Count());
        Check(jobs.Count >= 4 && town.People.All(q => q.Looks?.Figure.Routine != null), $"their jobs set their days ({string.Join(", ", jobs.Select(kv => $"{kv.Value} {kv.Key}"))})");

        foreach (int x in Checkpoint(game, drive, place, town)) yield return x;
        foreach (int x in Husk(game, drive, place, town)) yield return x;
        foreach (int x in Gestures(game, drive, place, town)) yield return x;

        // Night sends them in (the clock wound on, printed), morning brings them out.
        GD.Print("  (TEST: the clock wound on to night and back)");
        double morning = game.Zone.Sky.TimeOfDay;
        int civilians = town.People.Count(q => q.Role != "guard"), byDay = town.People.Count(town.AtNight), dayFolk = town.People.Count(q => q.Role != "guard" && q.Looks != null && !q.Figure.OutAt(0.93f)), more = Math.Max(2, dayFolk / 4);
        Harness.TimeOfDay(game.Zone, 0.93);
        // (Each job keeps its own hours: a quarter of those whose day is done more home than by day, a minute at most, a big town being a long way home.)
        for (int i = 0; i < 3600 && town.People.Count(town.AtNight) < byDay + more; i++) yield return 0;
        foreach (int x in drive.Wait(60)) yield return x;
        int inside = town.People.Count(town.AtNight);
        Check(inside >= byDay + more && town.People.Where(q => q.Role == "guard").All(q => !town.AtNight(q)), $"at night {inside} of {civilians} have gone home ({byDay} by day, {dayFolk} whose day is done); the guards hold their posts");
        Harness.TimeOfDay(game.Zone, morning);
        foreach (int x in drive.Wait(240)) yield return x;
        Check(town.People.Count(town.AtNight) < inside, $"by day they come out again ({town.People.Count(town.AtNight)} still home)");
        Check(game.Zone.Wildlife.Sim.Settlements.Count > 0, $"wildlife keeps out of the town: {game.Zone.Wildlife.Sim.Settlements.Count} settlement in the patch's sim; {town.Culled} strays culled");

        foreach (int x in Shot(game, drive, play, place, town)) yield return x;
        foreach (int x in Carrier(game, drive, place, town)) yield return x;
        foreach (int x in RoutesWhileChanged(drive, place, town)) yield return x;
        game.QueueFree();
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// Routes searched on a worker while the place's parts change on the tick as play changes them (its doors moved, its furniture's
    /// blocks made again): each reads the parts as they stood when it was asked, and none throws (T4.10: one did, PartSet's lists
    /// changed under it). The changes are driven by the searches, never by a timer: the first on the tick they are asked, the rest
    /// while any is still running, and one more on a later tick before they are taken, so every search is out while its parts change.
    /// Last, as the changes leave many parts behind them.
    /// </summary>
    IEnumerable<int> RoutesWhileChanged(Driver drive, Place place, Town town)
    {
        PlaceMemory m = place.Memory;
        List<DoorWay> doors = DoorWays.Of(m).Where(d => !d.Lift).ToList();
        var was = doors.ToDictionary(d => d, d => d.InParts);
        List<Int3> cells = m.Inst.Blocks.Blocks().Where(t => BlockInfo.IsPart(t.Item2.Type)).Select(t => t.Item1).ToList();
        if (doors.Count == 0 && cells.Count == 0) { Check(false, $"a route searched on a worker reads the place's parts as they stood when it was asked: SET-UP MISS, {place.Name} has no door and no furniture block to change"); yield break; }
        int asked = town.AskRoutes(64);
        if (asked == 0) { Check(false, $"a route searched on a worker reads the place's parts as they stood when it was asked: SET-UP MISS, every route between {place.Name}'s spots was already worked out"); yield break; }
        int changes = 0, running = 0, outOf = 0;
        void Change()
        {
            var (o, d, _) = town.RoutesOut;
            outOf = Math.Min(outOf == 0 ? o : outOf, o);
            if (d < o) running++;
            foreach (DoorWay w in doors) DoorWays.Put(m.Parts, w, changes % 2 == 0 ? 1f : 0f);
            if (cells.Count > 0) PlaceParts.Refresh(m, new[] { cells[changes % cells.Count] });
            changes++;
        }
        // On the tick they are asked: at once, then while any still runs (a change every 50 microseconds, the tick held, at most 3 s).
        var spin = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Change();
            for (var gap = System.Diagnostics.Stopwatch.StartNew(); gap.Elapsed.TotalMilliseconds < 0.05;) { }
        }
        while (town.RoutesOut.Done < town.RoutesOut.Out && spin.Elapsed.TotalSeconds < 3 && changes < 20000);
        // And on a later tick, before they are taken (a route is taken RouteLead ticks after it is asked).
        yield return 0;
        Change();
        var (_, done, threw) = town.RoutesOut;
        foreach (DoorWay d in doors) DoorWays.Put(m.Parts, d, was[d]);
        foreach (int x in drive.Wait(70)) yield return x; // (their tick comes, and they are taken as play takes them)
        town.TakeRoutes();
        Check(changes >= 2 && outOf >= asked && threw == 0, $"a route searched on a worker reads the place's parts as they stood when it was asked: {asked} asked; their parts changed {changes} times while they were out, never fewer than {outOf} out (on the tick asked, and a tick later), {running} of the changes while a search still ran ({doors.Count} doors moved, {cells.Count} furniture blocks made again); {done} done, {threw} threw");
    }

    /// <summary>
    /// A spot of theirs in the open (local) with ground they can stand on 4 m either way along a line (a street, a yard), and
    /// nothing solid but people across it at your height (a bench, a stall, the ground rising), and that line.
    /// </summary>
    static (Vector3 At, Vector3 Along)? OpenGround(Town town, Place place)
    {
        var space = place.GetWorld3D().DirectSpaceState;
        bool Clear(Vector3 at, Vector3 along) => new[] { 0.4f, 1f, 1.6f }.All(h => new[] { -0.3f, 0f, 0.3f }.All(o =>
        {
            Vector3 side = along.Cross(Vector3.Up) * o + Vector3.Up * h;
            return space.IntersectRay(PhysicsRayQueryParameters3D.Create(town.World(at - along * 4f + side), town.World(at + along * 4f + side), GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull | GalHack.Physics.Layers.Flora | GalHack.Physics.Layers.Canopy)).Count == 0;
        }));
        foreach (int k in Enumerable.Range(0, town.Spots.Count).Where(k => town.Spots[k].Tag is not ("sit" or "bed")))
        {
            Vector3 at = town.SpotAt(k);
            if (place.Roofed(town.World(at + Vector3.Up))) continue;
            for (int a = 0; a < 8; a++)
            {
                var along = new Vector3(MathF.Cos(a * MathF.Tau / 8f), 0f, MathF.Sin(a * MathF.Tau / 8f));
                if (Enumerable.Range(-8, 17).All(i => town.CanStand(at + along * (i * 0.5f))) && Clear(at, along)) return (at, along);
            }
        }
        return null;
    }

    IEnumerable<int> WayIn(Game.Game game, Driver drive, Place place, Town town)
    {
        Int3 door = place.Inst.Layout.EntranceCell;
        Vector3 doorAt = new(door.X + 0.5f, door.Y, door.Z + 0.5f);
        Int3 facing = place.Inst.Layout.EntranceFacing.Vec();
        Vector3 outv = new(facing.X, 0f, facing.Z);
        // Two of them meeting in the way in: one waits or steps aside, neither passes through the other.
        var pair = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null && q.Role is "rusher" or "worker" && q.Run == null && Afoot(q)).OrderBy(q => q.Role == "rusher" ? 0 : 1).Take(2).ToList(); // (going somewhere: a wanderer stops to chat with whoever they meet)
        if (pair.Count < 2) Fail($"two of them to meet in the way in ({pair.Count} awake)");
        else
        {
            // (A wild beast grazing by the town is watched, and turns them from their way: the two are what is under test.)
            Wildlife.WildSim wild = game.Zone.Wildlife.Sim;
            var near = wild.Creatures.Where(c => !c.Removed && c.Keeper == null && Wildlife.WildSim.Flat(game.Zone.Wildlife.WorldOf(c) - place.ToWorld(doorAt)).Length() < 80f).ToList();
            foreach (Wildlife.Creature c in near) wild.Remove(c);
            GD.Print($"  (TEST: two of them set either side of the way in, each sent through it; {near.Count} wild creatures within 80 m taken away)");
            game.Survivor.PlaceOutside(place.ToWorld(doorAt + outv * 12f + Vector3.Up * 0.3f).ToNumerics());
            pair[0].Pos = doorAt - outv * 3f; pair[1].Pos = doorAt + outv * 3f;
            pair[0].Path = new List<Vector3> { doorAt, doorAt + outv * 3f }; pair[1].Path = new List<Vector3> { doorAt, doorAt - outv * 3f };
            foreach (var q in pair) { q.Step = 0; q.Wait = 30f; q.Speed = 1.3f; q.ScaredFor = 0f; q.Threat = null; }
            float closest = float.MaxValue, need = (pair[0].Looks.Stats.Radius + pair[1].Looks.Stats.Radius) * 0.78f;
            for (int i = 0; i < 720; i++)
            {
                closest = MathF.Min(closest, new Vector2(pair[0].Pos.X - pair[1].Pos.X, pair[0].Pos.Z - pair[1].Pos.Z).Length());
                yield return 0;
            }
            bool through = pair[0].Pos.DistanceTo(doorAt + outv * 3f) < 1.6f && pair[1].Pos.DistanceTo(doorAt - outv * 3f) < 1.6f; // (both past the way in)
            Check(through && closest > need - 0.07f, $"two meeting in the way in get past each other without passing through (closest {closest:F2} m, bodies {need:F2} m; {(through ? "both through" : "not through")}; ends {pair[0].Pos.DistanceTo(doorAt + outv * 3f):F1} and {pair[1].Pos.DistanceTo(doorAt - outv * 3f):F1} m short, paths {pair[0].Path?.Count}/{pair[0].Step} {pair[1].Path?.Count}/{pair[1].Step}, yield {pair[0].Yield:F1}/{pair[1].Yield:F1}{(through ? "" : $"; threat {pair[0].Threat?.Species.CommonName}/{pair[1].Threat?.Species.CommonName}, act {pair[0].Act}/{pair[1].Act}, seat {pair[0].Seat}/{pair[1].Seat}, partner {pair[0].Partner != null}/{pair[1].Partner != null}, fleeing {pair[0].Fleeing}/{pair[1].Fleeing}")})");
        }
        // One standing in your way in the open (a spot of theirs with ground clear 4 m either way: the way in's door can be shut on
        // you): you can't walk through them; walking into them presses them aside, and you get through.
        if (OpenGround(town, place) is not var (spot, along)) { Fail("a spot of theirs in the open with ground clear 4 m either way, nothing solid across it"); yield break; }
        Town.Person block = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null && q.Role != "guard" && q.Run == null && Afoot(q) && q.Figure.Stage != Wildlife.LifeStage.Child).OrderBy(q => q.Pos.DistanceTo(spot)).FirstOrDefault();
        if (block == null) { Fail("one of them on their feet, not a guard or a child, to stand in your way"); yield break; }
        GD.Print("  (TEST: one of them set standing in the open at a spot of theirs)");
        int pushes = town.Pushed;
        (float civClosest, float civGave, float civThrough) = (0f, 0f, 0f);
        foreach (int x in Press(game, drive, place, town, block, spot, along, (c, g, th) => (civClosest, civGave, civThrough) = (c, g, th))) yield return x;
        float need1 = block.Looks.Stats.Radius * 0.78f + Slice.Player.Survivor.Radius;
        Check(civClosest > need1 - 0.08f, $"you can't walk through a standing person (closest {civClosest:F2} m, bodies {need1:F2} m; {town.SolidsInUse} capsules on people, theirs {(town.HasSolid(block) ? "on" : "none")}; they were {block.Job} {block.Act}, far {block.Far}, {place.ToWorld(block.Pos).Y - game.Survivor.WorldFeet.Y:+0.00;-0.00} m above your feet)");
        Check(town.Pushed > pushes && civGave > 1f && civThrough < 1.2f, $"one standing in your way is pressed aside, {civGave:F2} m in a second of walking into them (a metre and more: they step aside, not only out of you), and you get past ({civThrough:F1} m from the far side; they ended {block.Pos.DistanceTo(spot):F1} m from where they stood, {MathF.Abs((block.Pos - spot).Cross(along).Y):F1} m off the line, and answered {block.Answer})");
        // A braced guard holds: walked into the same way, they give far less ground.
        Town.Person brace = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null && q.Role == "guard" && Afoot(q)).OrderBy(q => q.Pos.DistanceTo(spot)).FirstOrDefault();
        if (brace == null) { Fail("a guard to brace in your way"); yield break; }
        GD.Print("  (TEST: a guard set braced in the same spot)");
        float guardGave = 0f;
        brace.Halt = 1f; // braced: they've halted someone
        foreach (int x in Press(game, drive, place, town, brace, spot, along, (_, g, _) => guardGave = g, keepBraced: true)) yield return x;
        (brace.Halt, brace.Pursue, brace.Holding) = (0f, 0f, false);
        Check(guardGave < civGave * 0.75f, $"a braced guard holds: {guardGave:F2} m given in a second of walking into them, against {civGave:F2} m by one not braced");
    }

    /// <summary>
    /// One set standing at a spot (local), you 3 m off it along a line: up to them and a second of walking straight into them (W
    /// held, looking at their chest), then on past to 3 m beyond. The nearest you came to them, the most ground they gave in that
    /// second, m, and how far short of the far side you ended.
    /// </summary>
    IEnumerable<int> Press(Game.Game game, Driver drive, Place place, Town town, Town.Person who, Vector3 doorAt, Vector3 outv, Action<float, float, float> result, bool keepBraced = false)
    {
        (who.Pos, who.Path, who.Wait, who.ScaredFor, who.Pursue, who.Threat, who.Working) = (doorAt, null, 30f, 0f, 0f, null, false); // (standing there, not at work)
        // Anyone else there would part them before you touch them: sent off for the push.
        var near = town.People.Where(q => q != who && !q.Dead && !q.Gone && new Vector2(q.Pos.X - doorAt.X, q.Pos.Z - doorAt.Z).Length() < 2.5f).ToList();
        foreach (Town.Person q in near) (q.Pos, q.Path, q.Wait) = (town.SpotAt(q.Home), null, 15f);
        if (near.Count > 0) GD.Print($"  (TEST: {near.Count} others there sent home for the push)");
        game.Survivor.PlaceOutside(place.ToWorld(doorAt + outv * 3f + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in drive.Wait(10)) yield return x;
        float closest = float.MaxValue, gave = 0f, touch = who.Looks.Stats.Radius * 0.78f + Slice.Player.Survivor.Radius + 0.15f;
        Vector3 stood = who.Pos;
        void Near() => closest = MathF.Min(closest, new Vector2(game.Survivor.WorldFeet.X - place.ToWorld(who.Pos).X, game.Survivor.WorldFeet.Z - place.ToWorld(who.Pos).Z).Length());
        for (int t = 0, pressed = -1; t < 300 && pressed < 60; t++)
        {
            // Braced: holding you where they stand (as a guard who has stopped someone does), their halt kept up.
            if (keepBraced) { who.Halt = 1f; who.Pursue = MathF.Max(who.Pursue, 1f); }
            Near();
            if (pressed < 0 && closest < touch) (pressed, stood) = (0, who.Pos);
            if (pressed >= 0) { pressed++; gave = MathF.Max(gave, new Vector2(who.Pos.X - stood.X, who.Pos.Z - stood.Z).Length()); }
            drive.Face(place.ToWorld(who.Pos) + Vector3.Up * 1.2f);
            game.Controls.Hold(Key.W, true);
            yield return 0;
        }
        // On past at a walk, straight at the far side (no hop: a player walks into someone, never over them).
        foreach (int x in drive.WalkStraight(place.ToWorld(doorAt - outv * 3f), 0.8f, 480)) { Near(); yield return x; }
        result(closest, gave, (place.FromWorld(game.Survivor.WorldFeet) - (doorAt - outv * 3f)).Length());
    }

    /// <summary>A checkpoint (the place made wary of you, printed): warned off at a guard's post, then held at gunpoint if you come on; nobody fires; back off and the gun goes down.</summary>
    IEnumerable<int> Checkpoint(Game.Game game, Driver drive, Place place, Town town)
    {
        place.Memory.Mood = Mood.Wary;
        GD.Print("  (TEST: the place made wary of you, to meet its checkpoint)");
        // A guard with a gun whose post has floor 8 to 14 m off on foot from it, set down there (printed), and up to it on foot.
        var nav = place.Nav();
        Int3? Approach(Town.Person g)
        {
            Int3 at = town.Data.Spots[g.Spawn.Spot].Cell;
            Int3 stand = Enumerable.Range(0, 27).Select(i => at + new Int3(i % 3 - 1, i / 9 - 1, i / 3 % 3 - 1)).Where(nav.Standable).OrderBy(c => c.Manhattan(at)).DefaultIfEmpty(at).First();
            return nav.Reachable(stand).Where(c => Math.Abs(c.Y - at.Y) <= 4 && new Vector2(c.X - at.X, c.Z - at.Z).Length() is > 8f and < 14f).OrderBy(c => Math.Abs(c.Y - at.Y)).ThenBy(c => MathF.Abs(new Vector2(c.X - at.X, c.Z - at.Z).Length() - 9f)).Cast<Int3?>().FirstOrDefault();
        }
        var posts = town.People.Where(q => q.Role == "guard" && !q.Dead && !q.Gone && Wildlife.Weapons.Ranged(q.Figure.Prop) && q.Threat == null).Select(q => (Guard: q, From: Approach(q))).ToList();
        if (posts.FirstOrDefault(g => g.From != null) is not (Town.Person post, Int3 from))
        {
            Fail($"a guard with a gun at a post with floor 8 to 14 m off on foot from it ({posts.Count} guards with guns, posts at {string.Join(" ", posts.Select(g => $"{town.Data.Spots[g.Guard.Spawn.Spot].Cell} ({nav.Reachable(town.Data.Spots[g.Guard.Spawn.Spot].Cell).Count} cells on foot)"))})");
            place.Memory.Mood = Mood.Peaceful;
            yield break;
        }
        int halts = town.Halts, holds = town.HoldAims, shots = town.GuardShots;
        Int3 spot = town.Data.Spots[post.Spawn.Spot].Cell;
        Vector3 postAt = new(spot.X + 0.5f, spot.Y, spot.Z + 0.5f);
        GD.Print("  (TEST: the guard stood at their post, as a guard holds it)");
        (post.Pos, post.Path, post.Wait) = (postAt, null, 30f);
        GD.Print($"  (TEST: set down {new Vector2(from.X - spot.X, from.Z - spot.Z).Length():F1} m from the guard's post, walking up to it)");
        game.Survivor.PlaceOutside((PlaceWalk.Feet(place, from) + Vector3.Up * 0.1f).ToNumerics());
        foreach (int x in drive.Wait(20)) yield return x;
        Vector3 at = place.ToWorld(post.Pos), toward = (at - game.Survivor.WorldFeet) with { Y = 0f };
        foreach (int x in drive.WalkTo(at - toward.Normalized() * 3f, 0.6f, 25f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in drive.Wait(200)) yield return x;
        Check((town.Halts > halts || post.Halt > 0f) && (town.HoldAims > holds || post.Holding) && town.GuardShots == shots, $"at the post a guard warns you off, then holds you at gunpoint as you come on ({town.Halts - halts} warnings, {town.HoldAims - holds} guns up, {town.GuardShots - shots} shots, {game.Survivor.WorldFeet.DistanceTo(at):F1} m off; the guard {post.Job} {post.Pos.DistanceTo(postAt):F1} m from post, halt {post.Halt:F1}, unwelcome {town.Unwelcome}, act {post.Act})");
        GD.Print("  (TEST: set down back where you came from, 8 to 14 m off, as one who backs off)");
        game.Survivor.PlaceOutside((PlaceWalk.Feet(place, from) + Vector3.Up * 0.1f).ToNumerics()); // (past the 7.5 m a gun stays up to)
        foreach (int x in drive.Wait(90)) yield return x;
        Check(!post.Holding, "back off and the gun goes down");
        place.Memory.Mood = Mood.Peaceful;
    }

    /// <summary>A Husk set down at the edge of them (printed): by the place's temper and each one's nerve they fight it, shut themselves in, or run.</summary>
    IEnumerable<int> Husk(Game.Game game, Driver drive, Place place, Town town)
    {
        var sim = game.Zone.Wildlife.Sim;
        Town.Person near = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null).OrderBy(q => q.Pos.DistanceTo(place.FromWorld(game.Survivor.WorldFeet))).First();
        game.Zone.Wildlife.Frozen = false;
        Wildlife.Creature h = sim.Spawn(game.Zone.Wildlife.Life.People.Person(Hash.Of(place.Inst.SpawnSeed, 77), Wildlife.PersonRole.Worker, Wildlife.Occupancy.Friendly, 0.2f, husk: true), near.Position + new Vector3(11f, 0f, 0f));
        GD.Print("  (TEST: a Husk set down 11 m from one of them, the wild let loose for it)");
        int answered = town.Fought + town.FledFrom + town.Barricades;
        foreach (int x in drive.Wait(100)) { TopUp(game); yield return x; }
        int sighting = town.People.Count(q => q.Facing > 0f);
        Check(town.Fought + town.FledFrom + town.Barricades + sighting > answered, $"a Husk among them: {town.Fought} fought it ({sighting} with it in their sights), {town.FledFrom} ran, {town.Barricades} barricades");
        if (!h.Removed) sim.Remove(h);
        game.Zone.Wildlife.Frozen = true;
        for (int i = 0; i < 2400 && (town.Barricaded || town.People.Count(q => q.Fleeing) > 0 && i < 1500); i++) yield return 0; // until the scare has passed and they are out again
    }

    /// <summary>
    /// The gesture wheel through the real keyboard (Z pressed and held through the engine's input, read by the game's own poll; the
    /// mouse up for the top of the wheel, a wave): they answer it, and the sleeper's arm waves. A threat costs goodwill. Robbing
    /// one of them (covered, close): they remember, word spreads, prices rise, and the guards who heard come for you.
    /// </summary>
    IEnumerable<int> Gestures(Game.Game game, Driver drive, Place place, Town town)
    {
        Vector3 Here() => place.FromWorld(game.Survivor.WorldFeet);
        Town.Person seen = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null).OrderBy(q => q.Pos.DistanceTo(Here())).First();
        GD.Print("  (TEST: set down 3.5 m from one of them, facing them)");
        Vector3 off = (Here() - seen.Pos) with { Y = 0f };
        game.Survivor.PlaceOutside(place.ToWorld(seen.Pos + (off.LengthSquared() > 0.01f ? off.Normalized() : Vector3.Right) * 3.5f + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in drive.Wait(20)) yield return x;
        foreach (int x in drive.LookAt(place.ToWorld(seen.Pos) + Vector3.Up * 1.5f, 10)) yield return x;
        int heard = town.Answered;
        drive.ReleaseAll();
        game.Keyboard = true;
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Z, Keycode = Key.Z, Pressed = true });
        for (int i = 0; i < 12; i++)
        {
            game.Controls.Look = new Vector2(0f, -30f); // the mouse's movement, as play hands it over
            yield return 0;
        }
        bool open = game.WheelOpen && game.WheelPick == 0;
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Z, Keycode = Key.Z, Pressed = false });
        float shoulder = game.Figure.ToGlobal(new Vector3(0.27f, 1.38f, 0f)).Y, hand = float.MinValue;
        for (int i = 0; i < 40; i++)
        {
            hand = MathF.Max(hand, Slice.Player.CharacterModel.RightHand(game.Figure).Y);
            yield return 0;
        }
        game.Keyboard = false;
        foreach (int x in drive.Wait(50)) yield return x;
        Check(open && game.LastGesture == Wildlife.PlayerGesture.Wave && town.Answered > heard, $"Z held on the keyboard, the wheel opens; up and let go, a wave, and they answer it ({town.LastHeard}, {town.Answered - heard} answered; the nearest {town.People.Where(q => !q.Dead && !q.Gone).Select(q => q.Pos.DistanceTo(Here())).DefaultIfEmpty(-1f).Min():F1} m off; {string.Join(", ", town.People.Where(q => q.Answer != Wildlife.BodyAct.None).GroupBy(q => q.Answer).Select(g => $"{g.Count()} {g.Key}"))})");
        Check(hand > shoulder + 0.2f, $"and the sleeper's own arm waves: the right hand {hand - shoulder:+0.00;-0.00} m over the shoulder");
        // A threat costs goodwill.
        float stood = town.Standing;
        game.MakeGesture(Wildlife.PlayerGesture.Threaten);
        foreach (int x in drive.Wait(60)) yield return x;
        Check(town.Standing < stood, $"a threat costs the place's goodwill ({stood:F0} to {town.Standing:F0})");
        // Robbing one of them: possible, and costly. Covered (looked at down your sights, close), their hands go up.
        Town.Person mark = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null && !q.Fleeing && q.Role != "guard" && q.Run == null && q.Figure.Stage != Wildlife.LifeStage.Child).OrderBy(q => q.Pos.DistanceTo(Here())).FirstOrDefault();
        if (mark == null) { Fail("one of them, not a guard or a child, to rob"); yield break; }
        GD.Print("  (TEST: set down 1.8 m from one of them, to rob them)");
        int holds = town.HoldAims;
        game.Survivor.PlaceOutside(place.ToWorld(mark.Pos + new Vector3(1.8f, 0.2f, 0f)).ToNumerics());
        for (int i = 0; i < 150 && mark.Act is not (Wildlife.BodyAct.HandsUp or Wildlife.BodyAct.Cower); i++)
        {
            foreach (int x in drive.LookAt(place.ToWorld(mark.Pos + Vector3.Up * mark.Figure.Height * 0.6f), 1)) yield return x;
            if (mark.Pos.DistanceTo(Here()) > 2.4f) game.Survivor.PlaceOutside(place.ToWorld(mark.Pos + new Vector3(1.8f, 0.2f, 0f)).ToNumerics());
        }
        GD.Print($"  (covered, they {mark.Act})");
        float wasStanding = town.Standing;
        game.Controls.Tap(Key.E);
        foreach (int x in drive.Wait(5)) yield return x;
        Check(game.Robbed >= 1 && town.Robberies >= 1 && town.People.Any(q => q.Robbed) && town.Standing <= wasStanding - 25f, $"E on them and you take what they carry: they remember, the standing falls ({wasStanding:F0} to {town.Standing:F0})");
        int knew = town.HeardOf;
        foreach (int x in drive.Wait(600)) { TopUp(game); yield return x; }
        Check(town.HeardOf >= knew && town.HeardOf >= 1 && town.PriceFactor > 1.2f, $"word spreads ({knew} knew at once, {town.HeardOf} after 10 s), prices rise ({town.PriceFactor:F2}x), gates {(town.GatesShut ? "shut" : "open")}");
        Check(town.People.Any(q => q.Pursue > 0f || q.Holding) || town.HoldAims > holds, $"and the guards who heard come for you ({town.People.Count(q => q.Pursue > 0f)} after you, {town.HoldAims - holds} guns up)");
    }

    /// <summary>
    /// A shot in the town (the Sleeper tool's bolt into the air: one at the ground in reach digs it, and gathering angers nobody): a peaceful place turns hostile, they take it in
    /// each in their own time (the bold and the near first), and those without a weapon who have taken it in run for cover.
    /// </summary>
    IEnumerable<int> Shot(Game.Game game, Driver drive, Playthrough play, Place place, Town town)
    {
        place.Memory.Mood = Mood.Peaceful;
        GD.Print("  (TEST: the place made peaceful again for the shot)");
        foreach (int x in play.ShootIntoTheAir()) yield return x;
        Check(place.Memory.Mood == Mood.Hostile, "a shot in a peaceful place turns it hostile");
        var told = town.People.Where(q => !q.Dead && !q.Gone && q.Run == null).ToList();
        var reacts = told.Select(q => q.ReactAt).ToList();
        int together = reacts.Count == 0 ? 0 : reacts.GroupBy(t => MathF.Round(t * 60f)).Max(g => g.Count());
        Check(reacts.Count >= 3 && reacts.Max() - reacts.Min() > 0.3f && together <= Math.Max(2, reacts.Count / 4), $"nobody reacts on the same instant: {reacts.Count} take it in over {(reacts.Count > 0 ? reacts.Max() - reacts.Min() : 0f):F2} s, at most {together} on one tick");
        // Each one without a weapon, once they have taken it in (and a second after), is seen running for cover.
        var tookAt = new Dictionary<Town.Person, int>();
        var ran = new HashSet<Town.Person>();
        for (int i = 0; i < 600; i++)
        {
            TopUp(game);
            foreach (Town.Person q in told)
            {
                if (q.Reacted && !tookAt.ContainsKey(q)) tookAt[q] = i;
                if (q.Fleeing) ran.Add(q);
            }
            yield return 0;
        }
        var unarmed = told.Where(q => q.Role != "guard" && !q.Armed && !q.Dead && !q.Asleep && tookAt.TryGetValue(q, out int at) && at < 540).ToList();
        Check(unarmed.Count > 0 && unarmed.All(ran.Contains), $"the unarmed run for cover: {unarmed.Count(ran.Contains)} of the {unarmed.Count} without a weapon who took it in ran ({told.Count(q => !tookAt.ContainsKey(q))} yet to take it in; {told.Count(q => q.Engaged)} armed in the fight)"
            + (unarmed.All(ran.Contains) ? "" : $"; e.g. {string.Join(", ", unarmed.Where(q => !ran.Contains(q)).Take(3).Select(q => $"{q.Role} {q.Job} act {q.Act}, sitting {q.Sitting}, far {q.Far}"))}"));
    }

    /// <summary>A silent carrier (one still out made one, the rest sent off, printed): nothing shows in company; alone with you it rises a Husk, the same body.</summary>
    IEnumerable<int> Carrier(Game.Game game, Driver drive, Place place, Town town)
    {
        // (One the worms can take, never a machine, with someone else near them.)
        float alone = game.Zone.Wildlife.Life.Data.Husks.CarrierAlone * 0.8f;
        bool Company(Town.Person c) => town.People.Any(q => q != c && !q.Dead && !q.Gone && q.Pos.DistanceTo(c.Pos) < alone);
        Town.Person carrier = town.People.Where(q => !q.Dead && !q.Gone && q.Looks != null && q.Figure.Stage != Wildlife.LifeStage.Child && Wildlife.Husks.CanTurn(q.Looks) && Company(q)).OrderBy(q => q.Fleeing).FirstOrDefault();
        if (carrier == null) { Fail("one of them the worms can take, in company, to carry them"); yield break; }
        GD.Print($"  (TEST: {town.CarriersAtStart} carriers were rolled here; one of those still out, in company, is made a carrier, then the rest are sent off)");
        carrier.Carrier = true;
        game.Survivor.PlaceOutside(place.ToWorld(carrier.Pos + new Vector3(1.2f, 0.2f, 0f)).ToNumerics());
        foreach (int x in drive.Wait(60)) { TopUp(game); yield return x; } // (longer than one alone with you takes to rise)
        Check(!carrier.Looks.Husk && !carrier.Figure.Torn && carrier.Figure.Wrongs == Wildlife.Wrong.None, "a second beside you, a carrier looks like anyone else in the place");
        Check(town.Risen == 0 && !carrier.Gone, $"beside you in company it gives nothing away ({town.Risen} risen)");
        foreach (Town.Person q in town.People) if (q != carrier) q.Gone = true;
        game.Survivor.PlaceOutside(place.ToWorld(carrier.Pos + new Vector3(1.2f, 0.2f, 0f)).ToNumerics());
        foreach (int x in drive.Wait(40)) { TopUp(game); yield return x; }
        Vector3 stood = place.ToWorld(carrier.Pos);
        Wildlife.Creature risen = game.Zone.Wildlife.Sim.Creatures.FirstOrDefault(c => c.Species.Husk && !c.Removed && Wildlife.WildSim.Flat(game.Zone.Wildlife.WorldOf(c) - stood).Length() < 3f);
        Check(town.Risen >= 1 && carrier.Gone && risen != null && MathF.Abs(risen.Species.Figure.Height - carrier.Figure.Height) < 0.01f,
            $"alone with you it rises a Husk where it stood, the same body ({town.Risen} risen{(town.Risen > 0 ? "" : $"; the carrier {carrier.Role}, {(carrier.Fleeing ? "fleeing" : "not fleeing")}, {place.FromWorld(game.Survivor.WorldFeet).DistanceTo(carrier.Pos):F1} m from you")})");
    }

    /// <summary>
    /// Scavengers camped in a place (forced, a fresh world from the run's seed): people, not enemies; among them a while they
    /// watch and leave you be; nothing that hunts lives on the storeys they keep; wildlife knows their ground as a town's; a shot
    /// starts it.
    /// </summary>
    IEnumerable<int> Camp(string family, WorldChoice world)
    {
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, world, family, PoiState.Abandoned, new OccupancyRoll(Occupant.Scavengers))) yield return x;
        (Game.Game game, Driver drive) = (seat.Game, seat.Drive);
        var play = new Playthrough(game);
        GD.Print($"-- scavengers camped in a {family}, {world} --");
        PoiSite site = PlaceSeat.Wanted(game, family);
        Check(site?.Instance.Occupancy?.Main == Occupant.Scavengers, $"the {family} its start wanted stands, held by scavengers");
        if (site?.Instance.Occupancy?.Main != Occupant.Scavengers) { game.QueueFree(); yield break; }
        ActivitySpot camp = site.Instance.Townsfolk?.Spots.FirstOrDefault();
        Check(camp != null && site.Instance.Mood == Mood.Wary && site.Instance.Enemies.Count == 0, $"they are in the place as people, not enemies: {site.Instance.Townsfolk?.People.Count} people, {site.Instance.Mood}, {site.Instance.Enemies.Count} enemies");
        if (camp == null) { game.QueueFree(); yield break; }
        foreach (int x in seat.Arrive(site)) yield return x;
        Place place = seat.Place;
        if (place != null) foreach (int x in seat.Put(camp.Cell)) yield return x;
        Town town = place?.Memory.Town;
        Check(town != null && town.People.Count > 0, $"it stands, and its people are about ({town?.People.Count})");
        if (town == null) { game.QueueFree(); yield break; }
        foreach (int x in ToolInHand(play)) yield return x;
        double health = game.Suit.HealthShare;
        // Among them for a while: a look, and nothing more.
        foreach (int x in drive.Wait(600)) yield return x;
        Check(town.GuardShots == 0 && town.GuardAims == 0 && game.Suit.HealthShare >= health - 0.05 && place.Memory.Mood == Mood.Wary, $"they watch and leave you be: {town.GuardShots} shots in 10 s among them, health {game.Suit.HealthShare * 100:F0}%, still {place.Memory.Mood}");
        // (They keep the storeys they are on, and one either side; a large place's others are nobody's.)
        var pop = place.Memory.Fauna?.Population;
        HashSet<int> kept = place.Memory.Fauna?.Rooms.Kept;
        int hunters = pop == null || pop.Silent ? 0 : pop.Spawns.Count(s => s.Role != Wildlife.DeepRole.Subsister && (kept?.Contains(s.Room) ?? true));
        Check(hunters == 0, $"nothing that hunts lives where they do ({pop?.Note ?? "nothing"}; {kept?.Count.ToString() ?? "all"} of {place.Memory.Fauna?.Rooms.Rooms.Count} rooms theirs)");
        Check(game.Zone.Wildlife.Sim.Settlements.Any(q => q.Name == site.Name), "and wildlife knows their ground as it knows a town's");
        foreach (int x in play.ShootIntoTheAir()) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        Check(place.Memory.Mood == Mood.Hostile, $"a shot starts it: they turn on you ({place.Memory.Mood}; the crosshair on '{game.Tool.TargetLabel}', {(game.Zone.Places.TownAt(game.Survivor.WorldEye()) != null ? "on" : "not on")} their ground)");
        game.QueueFree();
        yield return 0;
    }
}
