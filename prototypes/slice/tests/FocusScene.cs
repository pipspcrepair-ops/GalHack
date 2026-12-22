using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The run of a focused scene (the place scenes; LoopTest, GatherTest, InventoryHandsTest, BaseBuildTest, TabMenuTest and
/// JetpackAlertTest): a fresh world each run (<c>--seed=N</c> replays one), the test's own picks drawn from its seed (<see cref="Rolled"/>), the scenario
/// stepped once a physics tick, anything it throws a failure, a run with no check at all a failure, then the summary line and
/// the quit. Past its watchdog the run ends itself.
/// </summary>
public abstract partial class FocusScene : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>This run's world, and the test's picks from its seed (which family, which place, which cache).</summary>
    protected WorldChoice World { get; set; }
    protected Random Rolled { get; private set; }

    protected abstract double WatchdogMinutes { get; }
    protected abstract IEnumerable<int> Scenario();

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        World = WorldChoice.Tested;
        Rolled = Rolls.From(World.Seed);
        GD.Print($"-- {Name}, {World} --");
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        // A named failure (a set-up miss) is a report too: only a run that said nothing at all ran no check.
        if (Total == 0 && Failures == 0) Fail("no check ran");
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed, {_clock.Elapsed.TotalSeconds:F1} s)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The value of <c>--name=value</c> on the command line, or null.</summary>
    protected static string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    /// <summary>One of a list, picked from the run's seed.</summary>
    protected T Pick<T>(IReadOnlyList<T> from) => from[Rolled.Next(from.Count)];

    /// <summary>The world's seated places in an order rolled from the run's seed (each test takes those it can use).</summary>
    protected List<PoiSite> Shuffled(Game.Game game) => game.Zone.Planet.Pois.Where(p => p.Layout != null && p.Whole == null).OrderBy(_ => Rolled.Next()).ToList();

    /// <summary>
    /// The Sleeper tool given (set-up, printed), dragged onto the toolbar and in hand; or, for a scene that tests the drag itself
    /// (<paramref name="byDrag"/> false), put on the toolbar directly.
    /// </summary>
    protected static IEnumerable<int> ToolInHand(Playthrough play, bool byDrag = true)
    {
        var pack = play.Game.Pack;
        if (pack["sleeper-tool"] == 0)
        {
            pack.Add("sleeper-tool", 1);
            GD.Print("  (set-up: the Sleeper tool given)");
        }
        int bar = Slice.Items.PlayerInventory.ToolbarSlots;
        if (byDrag) foreach (int x in CoreScanStage.Hold(play, "sleeper-tool", _ => { })) yield return x;
        else
        {
            pack.Grid.Reconcile();
            if (!Enumerable.Range(0, bar).Any(i => pack.Grid[i].Item == "sleeper-tool"))
                Slice.Items.ItemGrid.Move(pack.Grid, play.BagSlotOf("sleeper-tool"), pack.Grid, Enumerable.Range(0, bar).First(i => pack.Grid[i].IsEmpty), 1);
        }
        foreach (int x in play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
    }

    /// <summary>The game on this run's world with a player's hands on it, once <see cref="Begin"/> has it playing.</summary>
    protected Playthrough Play { get; private set; }

    /// <summary>The game on this run's world, playing (crafting sped up by <paramref name="craftScale"/>, printed when it is).</summary>
    protected IEnumerable<int> Begin(double craftScale = 1, bool skipIntro = true, string settings = null)
    {
        var game = new Game.Game { Interactive = false, SkipIntro = skipIntro, World = World, CraftTimeScale = craftScale, SettingsPath = settings };
        AddChild(game);
        Play = new Playthrough(game);
        if (craftScale != 1) GD.Print($"  (TEST TIME-SCALE: crafting runs {craftScale}x faster; everything else is real time)");
        foreach (int x in Play.Drive.UntilPlaying()) yield return x;
    }

    /// <summary>Set-up (printed): calm, clear weather and creatures held still, for checks about something else.</summary>
    protected static void Quiet(Game.Game game)
    {
        if (game.Zone.Weather.Bridge is { } bridge) bridge.Calm = true; // (a world of thin air has none)
        game.Zone.Weather.Sim?.Snap(Weather.Model.WeatherKind.Clear);
        game.Zone.Wildlife.Frozen = true;
        GD.Print("  (set-up: calm, clear weather; creatures held still)");
    }

    /// <summary>
    /// A flat spot at least this far from the start where the world's creatures may be: out of every base's and town's no-spawn
    /// zone (the bunker's among them), with room to spare.
    /// </summary>
    protected Vector3 WildSpot(float from, float span = 10f)
    {
        Slice.Surface.WildlifePatch w = Play.Game.Zone.Wildlife;
        Vector3 p = Play.Game.Start;
        for (int i = 0; i < 12; i++)
        {
            p = Play.FlatSpot(Play.Game.Start, from + 50f * i, Rolled.Next(6), span: span);
            if (!w.Sim.InBaseZone(w.PatchLocal(p), 20f)) break;
        }
        return p;
    }

    /// <summary>
    /// Set-up: the world's creatures caught up with the sleeper put somewhere new (their patch baked round them again and swapped
    /// in, waited for), so one set down now isn't swapped for a new object a moment later.
    /// </summary>
    protected static IEnumerable<int> WildlifeHere(Game.Game game)
    {
        Slice.Surface.WildlifePatch w = game.Zone.Wildlife;
        float Away() { Vector3 l = w.PatchLocal(game.Survivor.WorldFeet); return new Vector2(l.X, l.Z).Length(); }
        for (int i = 0; i < 600 && Away() > w.Sim.Terrain.HalfSize * 0.5f; i++) yield return 0;
        w.FinishFollowing();
        for (int i = 0; i < 5; i++) yield return 0;
    }

    /// <summary>
    /// One of a species set down this far from the sleeper, on the first of twelve spots round them where an animal can stand with nothing a
    /// shot would stop on between the two (a trunk, a rise); null if there is none. Exactly there: <see cref="Wildlife.WildSim.SpawnGroup"/>
    /// puts even a lone one twice its size off the point it is given. One too big for that is set down as far off as keeps it clear of them.
    /// </summary>
    protected static Wildlife.Creature SpawnNear(Slice.Surface.WildlifePatch w, Wildlife.Species s, Vector3 feet, float distance)
    {
        distance = MathF.Max(distance, s.Body.Size + 1f);
        Vector3 eye = feet + Vector3.Up * 1.6f;
        for (int k = 0; k < 12; k++)
        {
            Vector3 at = w.PatchLocal(w.Zone.Grounds.NaturalAt(feet.X + MathF.Cos(k * 0.52f) * distance, feet.Z + MathF.Sin(k * 0.52f) * distance));
            if (w.Sim.InBaseZone(at) || w.Sim.Nav.Blocked(at) || w.Sim.Steep(at) || Wildlife.Interpenetration.SolidSurface(w.Sim, at, s)) continue;
            if (w.Zone.Arms.Probe(eye, w.FromPatch(at) + Vector3.Up * MathF.Max(0.4f, s.BodyHeight * 0.5f)) != "clear") continue;
            return w.Sim.Spawn(s, at);
        }
        return null;
    }

    /// <summary>
    /// Set-up: the sleeper put on the ground at a point and kept there until the ground's collision round them is built (caught a
    /// metre down and put back if they fell through first), then left to settle. Waited for by the clock (a minute at most):
    /// the ground is built on workers, which a loaded machine slows while the fixed-rate frames run on.
    /// </summary>
    protected static IEnumerable<int> StandAt(Game.Game game, Vector3 at)
    {
        Vector3 feet = game.Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 0.2f;
        game.Survivor.PlaceOutside(feet.ToNumerics());
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !game.Zone.Streamer.ReadyAround(feet, 1, needCollision: true))
        {
            if (game.Survivor.WorldFeet.Y < feet.Y - 1f) game.Survivor.PlaceOutside(feet.ToNumerics());
            yield return 0;
        }
        for (int i = 0; i < 30; i++) yield return 0;
    }
}
