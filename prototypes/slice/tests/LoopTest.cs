using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Start;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The loop, the one chain played the way a person plays it, headless: the pod comes down for real with the sleeper strapped
/// in, and from then on only the game's own inputs are used (look, walk, keys, the mouse on the Tab menu). No teleports, no
/// grants: every part is crafted from ore dug, every block paid for, every unlock earned. The one help is the marked TEST
/// TIME-SCALE on crafting, so an hour of fabricating fits in a run; weather is calm and creatures still (printed), once the
/// opening's weather is seen calm as a new game has it. Its point is the chain, so it checks only the milestones: woke (on a
/// survivable start), out, a core, a base, a vessel, flew, landed (the pilot unhurt, the sleeper healthy), died and got the bag back.
/// Every step on the way prints what it did; a milestone fails with the steps it missed, and the rest isn't played. The detail
/// of each step is its own scene's (GatherTest, InventoryHandsTest, BaseBuildTest, TabMenuTest, JetpackAlertTest). Slow: once
/// a batch.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/LoopTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class LoopTest : FocusScene
{
    const double CraftScale = 40;
    const string Fuel = "energy-cell";
    const int FuelCells = 20;
    protected override double WatchdogMinutes => 25;

    Game.Game _game;
    Driver Drive => Play.Drive;
    PlayerInventory Pack => _game.Pack;
    Device _fab;
    Vessel _base, _vessel;
    /// <summary>Where the vessel was built and took off from, by the base.</summary>
    Vector3 _pad;
    readonly List<string> _missed = new();
    readonly List<RescueInfo> _rescues = new();

    /// <summary>A step on the way to a milestone: printed, and a miss remembered for the milestone's check.</summary>
    void Step(bool ok, string what)
    {
        GD.Print($"  ({(ok ? "done" : "MISSED")}: {what})");
        if (!ok) _missed.Add(what);
        else _stepsDone++;
    }

    /// <summary>The steps done so far: each one the leg getting somewhere (<see cref="Progress"/>).</summary>
    int _stepsDone;

    /// <summary>
    /// How long a leg plays on with no progress on what it is for before it stops short, s of play: the same for every leg and every
    /// world, well above the longest stretch without progress a passing leg shows (each leg prints its own as it ends). It was set when
    /// the longest was the vessel's leg waiting out its 300 s for the base's constructor an ore or two short (301 to 302 s on twelve of
    /// thirteen worlds, 21 Dec); since Playthrough.MakeAll digs what the constructor says it lacks as it says so (U1, 22 Dec) that leg's
    /// longest is 5 to 9 s, and the longest seen is 219 s, a walk back to the bag.
    /// </summary>
    const double StallSeconds = 600;

    /// <summary>
    /// The leg's progress on what it is for, as one count that only goes up: ore dug, items made, blocks placed, a step done, and the
    /// walk getting nearer than ever to where it is going (<see cref="Driver.Nearer"/>). Not merely moving: a walk stuck in a hole hops
    /// and slides all the time, and digs soil, and none of that is in it. (And an item being made, <see cref="Making"/>.)
    /// </summary>
    long Progress() => _game.Tool.OreCells + _game.Stats.Crafted + _game.Builder.Placed + _stepsDone + Drive.Nearer;

    /// <summary>
    /// Whether a machine is making something this tick (the suit's fabricator, a device's, a structure's): a run under way is items
    /// being made before the first is done. One short of what it needs makes nothing, and is not this.
    /// </summary>
    bool Making() => _game.Fabricator.Current is { Running: true }
        || _game.Zone.Devices.Any(d => d.Constructor?.Current is { Running: true })
        || _game.Zone.Vessels.Any(v => v.Machines.Values.Any(c => c.Current is { Running: true }));

    /// <summary>Where a leg that got nowhere stopped: the spot, how far under the ground, and where it was going.</summary>
    string Stalled(double seconds)
    {
        Vector3 feet = _game.Survivor.WorldFeet;
        string going = Drive.Heading is Vector3 h
            ? $"walking to {h} ({new Vector2(h.X - feet.X, h.Z - feet.Z).Length():F0} m off on the flat, {h.Y - feet.Y:F0} m up; the nearest it got {Drive.Nearest:F0} m)"
            : "going nowhere";
        return $"no progress on the leg's own subject (ore dug, items made or being made, blocks placed, a step done, a walk getting nearer) for {seconds:F0} s of play: at {feet}, {Drive.Below():F1} m under the ground, {going}";
    }

    /// <summary>A milestone: passed if no step on the way to it was missed.</summary>
    bool Milestone(string what)
    {
        bool ok = Check(_missed.Count == 0, _missed.Count == 0 ? what : $"{what}: missed {string.Join("; ", _missed)}");
        _missed.Clear();
        _stopped |= !ok;
        return ok;
    }

    /// <summary>A milestone failed: the rest of the loop is not played.</summary>
    bool _stopped;

    /// <summary>The harm god mode spared that would have killed the sleeper in the legs played with it: its cause, where and when (null: none).</summary>
    string _wouldDie;

    /// <summary>
    /// The legs about mining and building (a core, a base, a vessel) are played in god mode and judged on their own subject: a body
    /// that would have died on the way no longer stops them (U1). The body is judged after them by what god mode spared (<see cref="Body"/>),
    /// so a world that would kill it (the volcanic overheat) still fails, on its own line. The rest are played with it off.
    /// </summary>
    static readonly string[] SparedLegs = { nameof(Core), nameof(Base), nameof(Craft) };

    /// <summary>God mode off after the legs played in it, and the body judged by what it spared (<see cref="JudgeBody"/>).</summary>
    void Body()
    {
        if (!_game.Suit.Vitals.Spared) return;
        Harness.Spare(_game, "the loop's legs about the body (the flight home, the death and the bag) are played without it", false);
        JudgeBody();
    }

    /// <summary>The body judged once: as soon as the harm spared would have killed it (so a leg that runs on to the watchdog still says so), or when god mode goes off.</summary>
    bool _bodyJudged;

    /// <summary>
    /// The body judged by what god mode spared: it would have lived, above half health and fed, as "the sleeper comes through the
    /// loop healthy" judges the rest. Once.
    /// </summary>
    void JudgeBody()
    {
        if (_bodyJudged) return;
        _bodyJudged = true;
        SurvivalVitals.Model.Vitals v = _game.Suit.Vitals;
        double max = _game.Suit.Sim.Data.Vitals.Health.Max, food = v.Food - v.SparedFood, foodMax = _game.Suit.Sim.Data.Vitals.Food.Max;
        Check(_wouldDie == null && v.WouldBeHealth > max * 0.5 && food > 0,
            $"the sleeper's body would come through the loop's legs played in god mode: {(_wouldDie == null ? "alive" : $"dead ({_wouldDie})")}, {Math.Max(0, v.WouldBeHealth):F0} health and food {Math.Max(0, food) / foodMax * 100:F0}% without it; {v.SparedHarm.Values.Sum():F0} health of harm spared ({string.Join(", ", v.SparedHarm.Select(k => $"{k.Key} {k.Value:F0}"))}), after {_game.Stats.Seconds / 60:F0} min of play");
    }

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin(CraftScale, skipIntro: false)) yield return x;
        _game = Play.Game;
        // The weather as a new game opens it, before the set-up calms it: nothing severe forecast for its first minutes.
        var opening = _game.Zone.Weather.Sim.Timeline.Where(s => s.Start < Slice.Surface.SurfaceWeather.CalmOpening).ToList();
        Step(opening.Count > 0 && !opening.Any(s => _game.Zone.Data.Weather.State(s.Kind).Severe),
            $"the weather opens calm: {string.Join(", ", opening.Select(s => s.Kind))} for the first {Slice.Surface.SurfaceWeather.CalmOpening / 60:F0} minutes");
        Quiet(_game);
        // The steps are tested at full experience; the pace of levelling (the gain) is BuildTest's.
        _game.Zone.Data.Progress.Xp.Gain = 1;
        _game.Zone.Physics.Rescued += r =>
        {
            if (r.Body != _game.Survivor.Body) return;
            _rescues.Add(r);
            GD.Print($"  (rescued the sleeper at {_game.Stats.Seconds:F0} s: {r.From} -> {r.To}, inside {r.Inside})");
        };
        _game.Suit.Vitals.WouldHaveDiedOf += kind =>
        {
            _wouldDie ??= $"{SurvivalVitals.Model.SurvivalSim.CauseOfDeath(kind)} at {_game.Survivor.WorldFeet}, {_game.Stats.Seconds:F0} s in";
            JudgeBody();
        };
        foreach (Func<IEnumerable<int>> part in new Func<IEnumerable<int>>[] { Woke, Out, Core, Base, Craft, Fly, Death })
        {
            if (SparedLegs.Contains(part.Method.Name) && !_game.Suit.Vitals.Spared)
                Harness.Spare(_game, "the loop's legs about mining and building (a core, a base, a vessel) are judged on their own subject; the body after them, by what it spared");
            else if (!SparedLegs.Contains(part.Method.Name)) Body();
            // A step that throws (a widget that isn't there after a step missed) stops its milestone short, as a missed step; so does
            // a leg that has got nowhere on what it is for for StallSeconds, saying where.
            using IEnumerator<int> steps = part().GetEnumerator();
            long progress = Progress();
            double since = _game.Stats.Seconds, longest = 0, longestFrom = since;
            while (true)
            {
                bool more;
                try { more = steps.MoveNext(); }
                catch (Exception e)
                {
                    _missed.Add($"threw {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message.Split('(')[0].Trim()}");
                    more = false;
                }
                double now = _game.Stats.Seconds;
                if (Progress() is var p && (p != progress || Making()))
                {
                    if (now - since > longest) (longest, longestFrom) = (now - since, since);
                    progress = p;
                    since = now;
                }
                else if (now - since > StallSeconds)
                {
                    _missed.Add(Stalled(now - since));
                    _game.Controls.ReleaseAll();
                    more = false;
                }
                if (!more) break;
                yield return steps.Current;
            }
            if (_game.Stats.Seconds - since > longest) (longest, longestFrom) = (_game.Stats.Seconds - since, since);
            GD.Print($"  ({part.Method.Name.ToLowerInvariant()}: its longest stretch without progress on its own subject {longest:F0} s of play, from {longestFrom:F0} s in; the guard's limit {StallSeconds:F0} s)");
            if (_game.Suit.Dead && part != Death) _missed.Add($"the sleeper died ({_game.Suit.Sim.Player.DeathCause} at {_game.Survivor.WorldFeet}, {_game.Stats.Seconds:F0} s in)");
            if (_missed.Count > 0) Milestone($"{part.Method.Name.ToLowerInvariant()}: stopped short");
            if (_stopped)
            {
                GD.Print("  (the rest of the loop is not played)");
                break;
            }
        }
        Body();
        GD.Print($"  level {_game.Progress.Level}, {_game.Progress.Xp} XP; {_game.Stats.Crafted} items crafted, {_game.Builder.Placed} blocks placed, {_game.Tool.OreCells} ore cells dug; {_rescues.Count} rescues of the sleeper; {_game.Stats.Seconds / 60:F1} min of play");
        _game.QueueFree();
        yield return 0;
    }

    // ==== Woke, and out ===========================================================================

    IEnumerable<int> Woke()
    {
        GD.Print("-- woke --");
        // Survivable: full health, and wherever the world's air is breathed freely at sea level, it is at the way out too.
        Bunker b = _game.Bunker;
        var o2 = _game.Zone.Data.Breathing.Oxygen;
        var (sea, seaToxic) = _game.Zone.AirAt(new Vector3(0f, _game.Zone.Spec.Sea.Level, 0f));
        var (exit, exitToxic) = _game.Zone.AirAt(b.Outside + Vector3.Up * Slice.Player.Survivor.EyeHeight);
        bool free = o2.FreelyBreathable(sea, seaToxic, hardAir: 0);
        Step(_game.Suit.Vitals.Health == _game.Suit.Sim.Data.Vitals.Health.Max && (!free || o2.FreelyBreathable(exit, exitToxic, hardAir: 0)),
            $"the start is survivable: {_game.Suit.Vitals.Health:F0} health, and {(free ? "the world's air breathes freely, as it does" : "the world's air can't be breathed freely, nor")} at the way out ({exit:F1}% oxygen{(exitToxic ? ", toxic" : "")}, {b.Outside.Y:F0} m up)");
        foreach (int x in Play.Wake(Step)) yield return x;
        Milestone("woke: the weather calm and the start survivable, in the cryopod, the Sleeper tool made, out of the pod and the locker's kit taken");
    }

    IEnumerable<int> Out()
    {
        GD.Print("-- out --");
        Bunker b = _game.Bunker;
        int jumps = Drive.StairJumps;
        foreach (int x in Drive.ClimbOut(b)) yield return x;
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 3)) yield return x;
        Step(Drive.OnSurface && _game.Survivor.WorldFeet.DistanceTo(b.Outside) < 2f && _game.Survivor.Body.OnFloor, $"up the stairwell's {b.Steps} steps to the surface");
        Step(Drive.StairJumps == jumps, $"at a walk: no jump, no jetpack ({Drive.StairJumps - jumps} needed)");
        Milestone("out: up the stairwell to the surface at a walk");
    }

    // ==== A core ==================================================================================

    /// <summary>The base's blocks, as items: two containers (one T1 holds 1000 SU, and the ore stored for the vessel's parts can fill it, leaving the constructor no room for what it makes).</summary>
    static (string block, int n)[] BaseBlocks => Items(new[] { ("container", 2), ("generator", 1), ("smallfab", 1), ("steel", 2) });

    /// <summary>The vessel's blocks (<see cref="Playthrough.VesselLayout"/>), as items.</summary>
    static (string block, int n)[] VesselBlocks => Items(Playthrough.VesselLayout.Select(b => (b.block, 1)));

    /// <summary>Blocks as the items they take: a family's block its units of the family's item, one a cell (<see cref="BuildingBridge.BillOf"/>).</summary>
    static (string block, int n)[] Items(IEnumerable<(string block, int n)> blocks) =>
        blocks.GroupBy(b => b.block).Select(g => (g.Key, g.Sum(b => b.n) * GameData.Shared.Catalogue.Type(g.Key).Units)).ToArray();

    /// <summary>The ores the loop digs, by their deposits.</summary>
    static readonly (DepositKind kind, string ore)[] Ores = { (DepositKind.Iron, "iron-ore"), (DepositKind.Copper, "copper-ore"), (DepositKind.Carbon, "carbon-ore"), (DepositKind.Silicon, "silicon-ore") };

    /// <summary>What the whole loop needs from the ground, worked out from the recipes for what this run builds.</summary>
    Bill Plan()
    {
        ItemCatalogue items = _game.Zone.Data.Items;
        var need = new Bill();
        need.Add("survival-constructor", 1);
        need.Add("core", 2);
        foreach (var (block, n) in BaseBlocks.Concat(VesselBlocks)) need.Add(items.Blocks.For(BuildingBridge.ItemBlockOf(GameData.Shared.Catalogue.Type(block))), n);
        need.Add(Fuel, FuelCells);
        return items.Graph.Expand(need).Leaves;
    }

    bool FabPanelOpen => _game.Menu.IsOpen && _game.Menu.Tab == MenuTab.Core && _game.Menu.Root.Core.Picked == _fab;

    /// <summary>Up to the constructor and E on it: at its front, or round another side if the ground stands in the way of the look, as a player would.</summary>
    IEnumerable<int> OpenFab()
    {
        foreach (var (x0, z0) in new[] { (0f, -1.4f), (1.6f, 0f), (-1.6f, 0f), (0f, 1.4f) })
        {
            Vector3 stand = _fab.GlobalTransform * new Vector3(x0, 0f, z0);
            foreach (int x in Play.WalkAround(_fab.GlobalPosition, stand, 2.6f)) yield return x;
            foreach (int x in Drive.WalkTo(stand, 0.4f, 15f)) yield return x;
            foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 5)) yield return x;
            foreach (Vector3 aim in new[] { _fab.Front, _fab.GlobalTransform * new Vector3(0f, 1.1f, 0f) })
            {
                foreach (int x in Drive.LookAt(aim, 6)) yield return x;
                foreach (int x in Drive.Tap(Key.E)) yield return x;
                foreach (int x in Drive.Wait(2)) yield return x;
                if (FabPanelOpen) yield break;
            }
        }
        GD.Print($"  (E at the constructor: feet {_game.Survivor.WorldFeet}, {_game.Survivor.WorldFeet.DistanceTo(_fab.GlobalPosition):F1} m from it, on floor {_game.Survivor.Body.OnFloor}; prompt '{_game.UsePrompt()}')");
    }

    IEnumerable<int> Core()
    {
        GD.Print("-- a core: ore dug, a survival constructor, the Big Core --");
        Bill raw = Plan();
        GD.Print($"  the whole loop needs {_game.Zone.Data.Items.Describe(raw)} from the ground");
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        foreach (var (kind, ore) in Ores)
            if (raw[ore] > 0)
                foreach (int x in Play.Gather(kind, raw[ore] + 6)) yield return x;
        Step(raw.All(kv => kv.Key == "stone" || Pack[kv.Key] >= kv.Value), $"the loop's ore dug: {string.Join(", ", raw.Select(kv => $"{Pack[kv.Key]}/{kv.Value} {kv.Key}"))}");

        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Play.Order("fab", "survival-constructor", 1)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        // It makes it while you walk to a flat spot near by (at about your own height: the walk may have ended at the foot of a cliff).
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 22f, within: 12f);
        foreach (int x in Drive.WalkTo(site, 5f, 60f)) yield return x;
        foreach (int x in Play.WaitFor(() => Pack["survival-constructor"] > 0, 60)) yield return x;
        Step(Pack["survival-constructor"] == 1, "the suit fabricator made a survival constructor");
        if (Pack["survival-constructor"] == 0) yield break;
        foreach (int x in Play.ToToolbar("survival-constructor", 2)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        var devices = _game.Zone.Devices.ToList();
        foreach (int x in Play.PlaceOnGround(2, Play.FlatSpot(_game.Survivor.WorldFeet, 4f, within: 6f))) yield return x;
        _fab = _game.Zone.Devices.FirstOrDefault(d => !devices.Contains(d));
        Step(_fab != null, $"set down on open ground ('{_game.Builder.Verdict}')");
        if (_fab == null) yield break;
        foreach (int x in OpenFab()) yield return x;
        Step(FabPanelOpen, "E on it opens its CORE panel");
        if (!FabPanelOpen) yield break;
        foreach (int x in Drive.ClickWidget("storage:store-all")) yield return x;
        Step(_fab.Storage.Count("iron-ore") > 0 && Pack["iron-ore"] == 0, $"STORE ALL loads the bag's ore into it ({_fab.Storage.UsedSu:F0} SU)");
        foreach (int x in Play.MakeAll("core", _fab.Constructor, _fab.Storage, Bill.Of(("core", 1)), 120, OpenFab)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(_fab.Storage.Count("core") == 1, $"the Big Core made in it{Short()}");
        if (Play.Short != null) yield break;
        Milestone("a core: the loop's ore dug, a survival constructor made and set down, and the Big Core made in it");
    }

    // ==== A base ==================================================================================

    /// <summary>The core in toolbar slot 3 set down on the ground there; <paramref name="started"/> gets the structure it started, never one already standing near.</summary>
    IEnumerable<int> PlaceCore(Vector3 site, Action<Vessel> started)
    {
        _game.Builder.Started += started;
        try { foreach (int x in Play.PlaceOnGround(3, site)) yield return x; }
        finally { _game.Builder.Started -= started; }
    }

    IEnumerable<int> Base()
    {
        GD.Print("-- a base --");
        // The base's blocks and the fuel, crafted as items in the survival constructor's own lane; the small constructor once its level and node are in.
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        Bill blocks = new();
        foreach (var (b, n) in BaseBlocks)
            if (b != "smallfab") blocks.Add(Play.BlockItem(b), n);
        blocks.Add(Fuel, FuelCells);
        foreach (int x in Play.MakeAll("core", _fab.Constructor, _fab.Storage, blocks, 240, OpenFab)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(blocks.All(kv => _fab.Storage.Count(kv.Key) + Pack[kv.Key] >= kv.Value), $"the survival constructor crafted the base's blocks and fuel: {_game.Zone.Data.Items.Describe(blocks, 6)}{Short()}");
        if (Play.Short != null) yield break;
        int fabLevel = _game.Progress.Node("fabricator-t1").Level;
        foreach (int x in Play.WaitFor(() => _game.Progress.Level >= fabLevel, 60)) yield return x;
        foreach (int x in Play.Unlock("fabricator-t1")) yield return x;
        Step(_game.Progress.IsUnlocked("fabricator-t1"), $"the small constructor unlocked at level {_game.Progress.Level}");
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        string smallfab = Play.BlockItem("smallfab");
        foreach (int x in Play.MakeAll("core", _fab.Constructor, _fab.Storage, Bill.Of((smallfab, 1)), 240, OpenFab)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(_fab.Storage.Count(smallfab) == 1, $"and the small constructor crafted{Short()}");
        if (Play.Short != null) yield break;
        foreach (int x in OpenFab()) yield return x;
        foreach (int x in Drive.ClickWidget("storage:open")) yield return x; // beside the bag, for the lot
        foreach (int x in Drive.ClickWidget("box:take-all")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(Pack["core"] == 1 && blocks.All(kv => Pack[kv.Key] >= kv.Value), "taken into the bag");

        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vector3 site = Play.FlatSpot(_fab.GlobalPosition, 14f, 1.2f, 0.5f);
        foreach (int x in Play.StandOff(site, _game.Survivor.WorldFeet, 6f)) yield return x;
        foreach (int x in PlaceCore(site, v => _base = v)) yield return x;
        Step(_base != null && _base.Structure.Mode == CoreMode.Base, "the core set down founds a base");
        if (_base == null) yield break;
        foreach (var (block, slot) in new[] { ("container", 4), ("generator", 5), ("smallfab", 6), ("steel", 8) })
            foreach (int x in Play.BlockToToolbar(block, slot)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vector3 core = _base.Body.InParentPosition.ToGodot();
        int placed = 0;
        var steps = new (string block, int slot)[] { ("container", 4), ("container", 4), ("generator", 5), ("smallfab", 6), ("steel", 8), ("steel", 8) };
        foreach (var (block, slot) in steps)
        {
            var (on, face) = Play.RoomFor(_base, block);
            Vector3 faceAt = _base.ToWorld(StructureBridge.CellCenter(_base.Structure, on) + face.Vec().ToVector3() * 1f);
            Vector3 outward = (faceAt - core) with { Y = 0f };
            foreach (int x in Play.WalkAround(core, faceAt + outward.Normalized() * 4f, 9f)) yield return x;
            foreach (int x in Play.PlaceBlock(slot, _base, on, face, p => placed += p ? 1 : 0)) yield return x;
        }
        Step(placed == steps.Length, $"{placed} of {steps.Length} blocks built onto it: containers, a generator, the small constructor, steel");
        // Its generator's fuel into its storage (core storage: there are no fuel tanks): half the cells, split off with a right-click.
        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Drive.RightClickWidget($"bag:{Play.BagSlotOf(Fuel)}")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Play.StoreInto(_base, Fuel);
        foreach (int x in Drive.Wait(2)) yield return x;
        Step(_base.Machines.Count == 1 && _base.Powered && _base.Storage.Count(Fuel) > 0, "its generator burns the fuel put in its storage");
        Milestone("a base: the core set down founds a base, built up with containers, a generator, a constructor and steel, and powered");
    }

    // ==== A vessel ================================================================================

    /// <summary>Back to the base's constructor from a dig (MakeAll's way back): up to its core, however far, and its CORE panel open on it.</summary>
    IEnumerable<int> BackToBase()
    {
        Vector3 core = _base.Body.InParentPosition.ToGodot();
        for (int tries = 0; tries < 3 && _game.Survivor.WorldFeet.DistanceTo(core) > 12f; tries++)
            foreach (int x in Drive.WalkTo(core, 6f, MathF.Max(60f, 30f + _game.Survivor.WorldFeet.DistanceTo(core) / 3f))) yield return x;
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(_base)) yield return x;
    }

    /// <summary>What the last MakeAll stopped short of and why, for a step's line ("" if it made it all).</summary>
    string Short() => Play.Short == null ? "" : $" ({Play.Short})";

    IEnumerable<int> Craft()
    {
        GD.Print("-- a vessel: its parts and core from the base's constructor, built on its core --");
        Vector3 core = _base.Body.InParentPosition.ToGodot();
        foreach (int x in Drive.WalkTo(core, 6f, 30f)) yield return x;
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(_base)) yield return x;
        foreach (int x in Drive.ClickWidget("storage:store-raw")) yield return x;
        Bill parts = new();
        foreach (var (b, n) in VesselBlocks) parts.Add(_game.Zone.Data.Items.Blocks.For(BuildingBridge.ItemBlockOf(GameData.Shared.Catalogue.Type(b))), n);
        // And what its core is made of, so making the core later leaves the blocks' parts whole.
        parts.Add(_game.Zone.Data.Items.Item("core").Recipe.InputsFor(1));
        GalHack.Items.Production.Constructor c = _base.Machines.Values.FirstOrDefault();
        if (c == null) { Step(false, "the base has a constructor"); yield break; }
        // Short of ore (the plan counts the recipes' runs once over the whole loop, the machines round each order to whole runs and what
        // the bag's fabricator made over stays in the bag): what the constructor says it lacks dug and stored as it says so, as a player tops up.
        foreach (int x in Play.MakeAll("core", c, _base.Storage, parts, 300, BackToBase)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(Play.Short == null && !c.Busy && c.Missing.IsEmpty, $"the base's constructor made the vessel's parts: {_game.Zone.Data.Items.Describe(parts, 6)} (it says {c.Status}{(c.Missing.IsEmpty ? "" : ", short of " + _game.Zone.Data.Items.Describe(c.Missing, 6))}, {_base.Storage.FreeSu:F0} SU free){Short()}");
        if (Play.Short != null) yield break;
        // Level 5 by playing: a deposit or two more to dig if it isn't there yet.
        for (int round = 0; round < 6 && _game.Progress.Level < 5; round++)
        {
            DepositKind kind = new[] { DepositKind.Iron, DepositKind.Copper, DepositKind.Carbon }[round % 3];
            foreach (int x in Play.Gather(kind, Pack[_game.Tool.OreOf(kind).Id] + 60, 250f, retry: round < 3)) yield return x;
        }
        string[] tech = { "hover-t1", "thruster-t1", "gyro-t1", "gear-standard", "capacitor-t1" };
        foreach (string node in tech)
            foreach (int x in Play.Unlock(node)) yield return x;
        Step(_game.Progress.Level >= 5 && tech.All(_game.Progress.IsUnlocked),
            $"level {_game.Progress.Level} earned by playing, and the vessel's tech unlocked");
        for (int tries = 0; tries < 3 && _game.Survivor.WorldFeet.DistanceTo(core) > 12f; tries++)
            foreach (int x in Drive.WalkTo(core, 6f, 60f)) yield return x;
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(_base)) yield return x;
        Bill vesselItems = Bill.Of(("core", 1));
        foreach (var (b, n) in VesselBlocks) vesselItems.Add(Play.BlockItem(b), n);
        foreach (int x in Play.MakeAll("core", c, _base.Storage, vesselItems, 300, BackToBase)) yield return x;
        if (Play.Short == null)
        {
            foreach (int x in Play.PickCore(_base)) yield return x;
            foreach (int x in Drive.ClickWidget("storage:open")) yield return x;
            foreach (int x in Drive.ClickWidget("box:take-all")) yield return x;
        }
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(Pack["core"] == 1 && vesselItems.All(kv => Pack[kv.Key] >= kv.Value), $"its core and block stacks made in the base's constructor and taken into the bag{Short()}");
        if (Play.Short != null) yield break;

        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (var (block, slot) in Playthrough.VesselSlots)
            foreach (int x in Play.BlockToToolbar(block, slot)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vector3 pad = Play.FlatSpot(core, 26f, 2.4f, 0.3f);
        foreach (int x in Play.StandOff(pad, core, 5f)) yield return x;
        foreach (int x in PlaceCore(pad, v => _vessel = v)) yield return x;
        Step(_vessel != null && _vessel.IsBase, $"the second core set down starts a new structure where it stands ('{_game.Builder.Verdict}')");
        if (_vessel == null) yield break;
        Vessel v = _vessel;
        int ok = 0;
        foreach (int x in Play.BuildVessel(v, Playthrough.VesselSlots, n => ok = n)) yield return x;
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(v)) yield return x;
        foreach (int x in Drive.ClickWidget("core:mode:flight")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        foreach (int x in Drive.Wait(30)) yield return x;
        Step(ok == Playthrough.VesselLayout.Length && v.Seat != null && v.Controller?.Gear?.Count == 3, $"built block by block from the toolbar: {ok} of {Playthrough.VesselLayout.Length}, a seat and three legs");
        Step(!_game.Zone.Stuck.IsInside(v.Body, v.Body.WorldPosition, v.Body.Shape), "standing on its legs, never in the ground");
        Step(v.Structure.Mode == CoreMode.Flight && v.Flight != null && v.Stats.CanLiftOff, $"switched to Flight Mode on the CORE tab, able to lift off ({(v.Flight == null ? 0 : v.Stats.LiftMargin):+0} kN)");
        Milestone("a vessel: its parts and core made in the base's constructor, built on its core from the toolbar, in Flight Mode and able to lift off");
    }

    // ==== Flew and landed =========================================================================

    void Steer(Vessel v, Vector3 to, float flat)
    {
        N.Vector3 f = MathX.Forward(v.Body.InParentRotation);
        float heading = MathF.Atan2(-f.X, -f.Z), wanted = MathF.Atan2(-to.X, -to.Z);
        float err = Mathf.Wrap(wanted - heading, -MathF.PI, MathF.PI);
        _game.Controls.Look = new Vector2(Math.Clamp(-err * 12f, -4f, 4f), 0f);
        _game.Controls.Hold(Key.W, MathF.Abs(err) < 0.35f && flat > 60f);
    }

    IEnumerable<int> Fly()
    {
        GD.Print("-- flew 500 m, and landed --");
        Vessel v = _vessel;
        Step(!v.Powered, "built, it has no power until there is fuel in its storage");
        Play.StoreInto(v, Fuel);
        foreach (int x in Drive.Wait(2)) yield return x;
        double fuelled = v.Power.FuelUnits;
        Step(v.Storage.Count(Fuel) > 0 && v.Powered, $"its fuel in its storage: {v.Storage.Count(Fuel)} {Fuel}");
        foreach (int x in Drive.Board(v)) yield return x;
        Step(_game.Survivor.Seated == v, "F at its command chair");
        if (_game.Survivor.Seated != v) yield break;
        Vector3 start = v.Body.InParentPosition.ToGodot();
        _pad = start;
        float built = v.Body.Damage;
        double harm = BodyHarm();
        Vector3 target = Play.FlatSpot(start, 560f, 0.5f, 0.3f);
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 120; i++) yield return 0;
        float top = 0f;
        for (int t = 0; t < 60 * 120; t++)
        {
            Vector3 p = v.Body.InParentPosition.ToGodot(), to = target - p;
            float flat = new Vector2(to.X, to.Z).Length();
            if (flat < 30f) break;
            Steer(v, to, flat);
            // Height over the ground under it and over what it is flying at: at 70 m/s a hillside arrives faster than a look straight down can tell.
            float agl = v.AboveGround;
            for (float ahead = 1f; ahead <= 5f; ahead += 1f)
                agl = MathF.Min(agl, p.Y - _game.Zone.Grounds.Natural(p.X + v.Body.InParentVelocity.X * ahead, p.Z + v.Body.InParentVelocity.Z * ahead));
            _game.Controls.Hold(Key.Space, agl < 45f);
            _game.Controls.Hold(Key.Ctrl, agl > 80f);
            if (agl < 20f) _game.Controls.Hold(Key.W, false);
            top = MathF.Max(top, v.Body.InParentVelocity.Length());
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        float flown = new Vector2(v.Body.InParentPosition.X - start.X, v.Body.InParentPosition.Z - start.Z).Length();
        Step(flown >= 500f, $"it flew {flown:F0} m, top speed {top:F0} m/s");
        if (!Milestone($"flew: lifted off and flew 500 m, burning fuel")) yield break;
        for (int t = 0; t < 60 * 90 && v.Controller is { Frozen: false }; t++)
        {
            Vector3 p = v.Body.InParentPosition.ToGodot(), to = target - p;
            Steer(v, to, new Vector2(to.X, to.Z).Length());
            _game.Controls.Hold(Key.W, false);
            float agl = v.AboveGround, vy = v.Body.InParentVelocity.Y, wanted = agl > 20f ? -5f : agl > 5f ? -2.5f : -1.0f;
            _game.Controls.Hold(Key.Ctrl, vy > wanted + 0.4f);
            _game.Controls.Hold(Key.Space, vy < wanted - 0.4f);
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        foreach (int x in Drive.Wait(60)) yield return x;
        Step(v.Controller.Frozen && v.Body.Damage == built, $"landed on its gear, undamaged ({v.AboveGround:F1} m up, damage {v.Body.Damage:F3}, {built:F3} before take-off)");
        Step(v.Power.FuelUnits < fuelled, $"the flight burned fuel: {fuelled:F1} fuel units to {v.Power.FuelUnits:F1}");
        Step(BodyHarm() <= harm, $"the pilot came through the flight unhurt ({BodyHarm() - harm:F1} health to blows and falls)");
        var suit = _game.Suit;
        Step(suit.Vitals.Health > suit.Sim.Data.Vitals.Health.Max * 0.5 && suit.Vitals.Food > 0,
            $"the sleeper comes through the loop healthy: {suit.Vitals.Health:F0} health, food {suit.FoodShare * 100:F0}%, after {_game.Stats.Seconds / 60:F0} min of play");
        Milestone("landed: on its gear, undamaged, 500 m from where it took off, the pilot unhurt and the sleeper healthy");
    }

    /// <summary>What blows and falls have cost, apart from what the climate wears away.</summary>
    double BodyHarm() => _game.Suit.Lost.GetValueOrDefault(SurvivalVitals.Model.DamageKind.Hit) + _game.Suit.Lost.GetValueOrDefault(SurvivalVitals.Model.DamageKind.Fall);

    // ==== Died and got the bag back ================================================================

    /// <summary>
    /// The flattest stretch of dry ground (24 m across) with nothing built on it, along the bunker's walkable ways, 20 to 120 m out,
    /// or round the places already walked to: a fall that hits a slope only glances, and water breaks it.
    /// </summary>
    Vector3 FlattestOut(Bunker b, Vector3 pad)
    {
        Vector3 best = b.Outside;
        float bestSpread = float.MaxValue;
        // Dry for 12 m round (water breaks a fall, and a lake's bed is the flattest ground there is).
        bool Dry(Vector3 p) => Enumerable.Range(0, 9).All(k => !_game.Zone.Water.LiquidAt(p.X + (k < 8 ? MathF.Cos(k * 0.785f) * 12f : 0f), p.Z + (k < 8 ? MathF.Sin(k * 0.785f) * 12f : 0f), out _));
        // And clear of trees (a fall into a crown hangs the bag up in it).
        bool Treeless(Vector3 p) => !_game.Zone.Streamer.FloraNear(p, 12f).Any(f => Slice.Player.TreeFx.IsTree(f.Kind));
        bool Clear(Vector3 p) => Dry(p) && Treeless(p) && !b.Over(p, 8f) && _game.Zone.Devices.All(d => d.GlobalPosition.DistanceTo(p) > 8f)
            && _game.Zone.Vessels.All(v => v == _vessel || v.IsWreck || v == _game.Bunker?.Ruin || new Vector2(v.Body.InParentPosition.X - p.X, v.Body.InParentPosition.Z - p.Z).Length() > 24f);
        void Try(Vector3 p)
        {
            float h = _game.Zone.Grounds.Natural(p.X, p.Z), spread = 0f;
            if (h < 2f || !Clear(p)) return;
            for (int k = 0; k < 12; k++)
            {
                float a = k * MathF.Tau / 12f;
                foreach (float r in new[] { 4f, 8f, 12f })
                    spread = MathF.Max(spread, MathF.Abs(_game.Zone.Grounds.Natural(p.X + MathF.Cos(a) * r, p.Z + MathF.Sin(a) * r) - h) / r);
            }
            if (spread < bestSpread) { bestSpread = spread; best = _game.Zone.Grounds.NaturalAt(p.X, p.Z); }
        }
        foreach (Vector3 way in b.Ways.Count > 0 ? b.Ways : new List<Vector3> { (b.Outside - b.StairTop).Normalized() })
            for (float d = 20f; d <= 120f; d += 10f) Try(b.Outside + way * d);
        // Near the way out if it is flat enough there to kill (the walk back to the bag is then a short one); else round the places walked to.
        if (bestSpread < 0.12f)
        {
            GD.Print($"  (the drop: over ground that rises at most {bestSpread:F2} m a metre, {best.DistanceTo(b.Outside):F0} m from the way out)");
            return best;
        }
        foreach (Vector3 place in new[] { pad, _base.Body.InParentPosition.ToGodot(), _fab.GlobalPosition })
            for (float d = 16f; d <= 64f; d += 8f)
                for (int k = 0; k < 16; k++)
                    Try(place + new Vector3(MathF.Cos(k * MathF.Tau / 16f), 0f, MathF.Sin(k * MathF.Tau / 16f)) * d);
        GD.Print($"  (the drop: over ground that rises at most {bestSpread:F2} m a metre, {best.DistanceTo(b.Outside):F0} m from the way out)");
        return best;
    }

    IEnumerable<int> Death()
    {
        GD.Print("-- died, and the bag back --");
        Lootable bag = null; // this death's bag, as the death is met
        _game.Died += (s, _, b) => { if (s == _game.Local) bag = b; };
        Vessel v = _vessel;
        // Back over the flattest ground near home on the way up (a landing on a slope glances), 220 m up: from there nobody walks away.
        Vector3 over = FlattestOut(_game.Bunker, _pad);
        for (int t = 0; t < 60 * 60; t++)
        {
            Vector3 to = over - v.Body.InParentPosition.ToGodot();
            float flat = new Vector2(to.X, to.Z).Length();
            N.Vector3 vel = v.Body.InParentVelocity;
            float speed = new Vector2(vel.X, vel.Z).Length();
            if (v.AboveGround >= 220f && flat < 4f && speed < 3f) break;
            if (v.Body.InParentPosition.Y > _game.Zone.Physics.Zone.Ceiling - 500f) break;
            Steer(v, to, flat);
            // Right over it, not near it: forward while far and slow enough to stop, back thrust to brake.
            _game.Controls.Hold(Key.W, MathF.Abs(Mathf.Wrap(MathF.Atan2(-to.X, -to.Z) - MathF.Atan2(-MathX.Forward(v.Body.InParentRotation).X, -MathX.Forward(v.Body.InParentRotation).Z), -MathF.PI, MathF.PI)) < 0.35f && speed < flat * 0.5f);
            _game.Controls.Hold(Key.S, speed > flat * 0.6f + 1f);
            _game.Controls.Hold(Key.Space, v.AboveGround < 220f);
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        for (int t = 0; t < 60 * 15 && MathF.Abs(v.Body.InParentVelocity.Y) > 2f; t++)
        {
            _game.Controls.Hold(Key.Ctrl, v.Body.InParentVelocity.Y > 2f);
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        foreach (int x in Drive.Wait(30)) yield return x;
        Bill carried = Pack.Storage.Contents;
        // What stays on the body: every toolbar stack, and the Sleeper tool wherever it sits; the rest goes in the bag.
        Pack.Grid.Reconcile();
        var onBar = Enumerable.Range(0, Pack.Grid.Toolbar).Select(i => Pack.Grid[i].ToString()).ToList();
        var stays = new Bill();
        for (int i = 0; i < Pack.Grid.Toolbar; i++)
            if (Pack.Grid[i].Item is string id) stays.Add(id, Pack.Grid[i].Count);
        string tool = PlayerInventory.SleeperTool;
        if (carried[tool] > stays[tool]) stays.Add(tool, carried[tool] - stays[tool]);
        Bill drops = new();
        foreach (var (id, n) in carried) if (n > stays[id]) drops.Add(id, n - stays[id]);
        foreach (int x in Drive.Tap(Key.F)) yield return x;
        foreach (int x in Drive.Wait(5)) yield return x;
        // Out of the seat on top of it: a slow step off the edge (a run-up would carry the fall far off the flat ground below);
        // round the deck to another side when a block on top stands in the way.
        bool OnBoard() => _game.Survivor.Aboard == v || _game.Survivor.Body.Frame != null || _game.Survivor.Body.OnFloor;
        foreach (N.Vector3 side in new[] { new N.Vector3(-8f, 0f, 0f), new N.Vector3(8f, 0f, 0f), new N.Vector3(0f, 0f, -8f), new N.Vector3(0f, 0f, 8f) })
        {
            Vector3 off = v.ToWorld(side);
            for (int t = 0; t < 120 && OnBoard(); t++)
            {
                Drive.Face(new Vector3(off.X, _game.Survivor.WorldEye().Y, off.Z));
                _game.Controls.Hold(Key.W);
                // Held up at the edge (a rail, a block on top): a hop over it, as a player would.
                _game.Controls.Hold(Key.Space, t is > 60 and < 75);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            if (!OnBoard()) break;
        }
        if (OnBoard())
            GD.Print($"  (still on the {v.Name} after every side: aboard {_game.Survivor.Aboard == v}, frame {_game.Survivor.Body.Frame?.Label}, on floor {_game.Survivor.Body.OnFloor}, at {v.Body.InParentToLocal(_game.Survivor.Body.WorldPosition)} in its frame)");
        _game.Controls.ReleaseAll();
        // On the way down, steered back over the flat ground (the step off carries the body on; a landing on a slope only glances).
        // Down onto the craft's own underside (a leg, a lift jet): off it again, away from its middle, and on down.
        bool Down() => _game.Survivor.Body.OnFloor && _game.Survivor.WorldFeet.Y - _game.Zone.Grounds.Natural(_game.Survivor.WorldFeet.X, _game.Survivor.WorldFeet.Z) < 3f;
        for (int t = 0; t < 60 * 40 && !_game.Suit.Dead && !Down(); t++)
        {
            Vector3 feet = _game.Survivor.WorldFeet, away = feet - (v.Body.InParentPosition.ToGodot() with { Y = feet.Y });
            away = away.LengthSquared() < 0.01f ? Vector3.Right : away.Normalized();
            Vector3 aim = _game.Survivor.Body.OnFloor ? feet + away * 6f : over;
            Drive.Face(new Vector3(aim.X, _game.Survivor.WorldEye().Y, aim.Z));
            _game.Controls.Hold(Key.W, new Vector2(aim.X - feet.X, aim.Z - feet.Z).Length() > 1.5f);
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        foreach (int x in Play.WaitFor(() => _game.Suit.Dead, 5)) yield return x;
        Vector3 down = _game.Survivor.WorldFeet;
        GD.Print($"  (landed {new Vector2(over.X - down.X, over.Z - down.Z).Length():F1} m from the flat ground picked, {down.Y - _game.Zone.Grounds.Natural(down.X, down.Z):F1} m over the ground, in water {_game.Zone.Water.LiquidAt(down.X, down.Z, out _)}: health {_game.Suit.Vitals.Health:F0}, dead {_game.Suit.Dead})");
        // A suited body falls no faster than about 41 m/s, and boots and armour soften the landing: a hop on the jetpack and the drop after it finish them.
        for (int hop = 0; hop < 6 && !_game.Suit.Dead; hop++)
        {
            _game.Controls.Hold(Key.Space);
            for (int t = 0; t < 60 * 4; t++) yield return 0;
            _game.Controls.ReleaseAll();
            foreach (int x in Play.WaitFor(() => _game.Suit.Dead, 12)) yield return x;
        }
        foreach (int x in Play.WaitFor(() => bag != null, 2)) yield return x;
        Step(_game.Suit.Dead && bag != null && bag.Storage.Contents.Equals(drops), $"a fall from 220 m kills the sleeper, their things in their bag where they fell ({_game.Suit.Sim.Player.DeathCause}; {_game.Zone.Data.Items.Describe(drops, 4)})");
        Step(Pack.Storage.Contents.Equals(stays) && Enumerable.Range(0, Pack.Grid.Toolbar).All(i => Pack.Grid[i].ToString() == onBar[i]) && Pack[tool] == carried[tool],
            $"the toolbar stays, slot for slot, and the Sleeper tool is never dropped ({_game.Zone.Data.Items.Describe(stays, 4)})");
        if (bag == null) { Milestone("died and got the bag back"); yield break; }
        foreach (int x in Drive.Wait(30)) yield return x;
        foreach (int x in Drive.Tap(Key.R)) yield return x;
        foreach (int x in Drive.Wait(10)) yield return x;
        Step(!_game.Suit.Dead && _game.Survivor.WorldFeet.DistanceTo(_game.PodOf(_game.Local).Front) < 1.5f, "R: awake in the bunker, by the cryopod");
        foreach (int x in Drive.ClimbOut(_game.Bunker)) yield return x;
        float far = bag.Position.DistanceTo(_game.Survivor.WorldFeet);
        foreach (int x in Drive.WalkTo(bag.Position, 1.6f, MathF.Max(120f, 30f + far / 3f))) yield return x;
        if (_game.Survivor.WorldFeet.DistanceTo(bag.Position) > 2.2f) foreach (int x in Drive.WalkTo(bag.Position, 1.0f, 30f)) yield return x;
        foreach (int x in Play.WaitFor(() => _game.Survivor.Body.OnFloor, 5)) yield return x;
        foreach (int x in Drive.LookAt(bag.Position + Vector3.Up * 0.25f, 6)) yield return x;
        foreach (int x in Drive.Tap(Key.E)) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
        // On a bank over a walker's head: up on the jetpack and E from the air.
        if (_game.Opened?.Loot != bag)
            foreach (int x in Drive.HopToward(bag.Position + Vector3.Up * 0.25f, Game.Game.UseReach - 0.5f, 1f, () => _game.Opened?.Loot == bag, () => _game.Controls.Tap(Key.E))) yield return x;
        if (_game.Opened?.Loot == bag) foreach (int x in Drive.ClickWidget("box:take-all")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Step(Pack.Storage.Contents.Equals(carried) && !_game.Zone.Loot.All.Contains(bag), $"walked to the bag's marker: E and TAKE ALL, everything back ({bag.Position.DistanceTo(_game.Survivor.WorldFeet):F1} m from it)");
        Step(_rescues.Count == 0, $"never rescued from the ground on the way ({_rescues.Count} rescues)");
        Milestone("died and got the bag back: a fall from high up kills, the toolbar and the tool stay, R wakes in the bunker, the bag walked to gives everything back, and nothing on the way needed a rescue");
    }
}
