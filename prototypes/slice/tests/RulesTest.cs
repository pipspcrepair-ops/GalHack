using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Items.Production;
using GalHack.Stars;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// One settings object for the game, and each world's own rules (root-fix T1.3), by the game's own travel (the harness):
/// <list type="bullet">
/// <item>switched to Creative while away, the machines of worlds made earlier charge nothing, before you arrive and once you have;</item>
/// <item>a frozen moon's own rules give its temperature range, not the start world's;</item>
/// <item>a core gives 1 g on a high-g world, set down whole and claimed;</item>
/// <item>with <c>-- --start=star</c> (RulesTest.passes): every world in play at another star pulls standard g times its own scale.</item>
/// <item>every world has every system (root-fix T1.4): the world probe passes on the start world, its orbit and its moon (and,
/// with <c>--start=star</c>, the harness's probe on another star's world); a missing system throws; shots step in orbit.</item>
/// </list>
/// Setting up is the harness's ship (printed) and machines set down whole on worlds (printed). Fresh world every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/RulesTest.tscn [-Extra '--start=star']
/// </summary>
public partial class RulesTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    Spaceflight Flight => _game.Spaceflight;
    WorldManager Worlds => _game.Worlds;
    Harness Harness => _drive.Harness;

    public override void _Ready()
    {
        Backstop.Limit(14);
        ProcessPhysicsPriority = 100;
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
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        if (WorldChoice.Tested.WithMoon().FirstOrDefault() is not { } world) yield break; // (no moon in the start world's orbit world: the set-up miss, failed by name)
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = Path.Combine(OS.GetUserDataDir(), "rules-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying(600)) yield return x;
        GD.Print($"world: {_game.World}");
        if (_game.World.Start is WorldKey start && start.Anchor.System != _game.Place.System.Root.Key)
        {
            AtAnotherStar();
            yield break;
        }
        GD.Print("-- every world has every system --");
        Harness.Probe(_game.Zone);
        MissingThrows();
        FrozenMoon();
        foreach (int x in CreativeWhileAway()) yield return x;
        foreach (int x in HighGravityCore()) yield return x;
    }

    // ---- One settings object --------------------------------------------------------------------------------------------------

    /// <summary>A survival constructor set down whole on a world's ground near a point (printed; the world may be parked, made and not yet arrived), an order on it with its hopper empty.</summary>
    Device MachineOn(SurfaceZone zone, PlanetWorld world, Vector3 near)
    {
        MachineDef def = zone.Data.Items.Machines.Get("survival");
        Vector3 at = near + new Vector3(45f, 0f, -40f);
        at.Y = world.Terrain.Natural(at.X, at.Z);
        Device d = Device.Place(zone, def, "survival-constructor", at, 0f, Claim.Sleepers);
        ItemDef item = zone.Data.Items.Items.First(i => d.Constructor.CanMake(i) && i.Recipe.Inputs.Count > 0);
        OrderResult order = d.Constructor.Order(item.Id);
        GD.Print($"  (setup: a survival constructor set down whole on {zone.Name} at {at}, an order for {item.Id} on it with its hopper empty: {order.Status})");
        return d;
    }

    /// <summary>What a machine still wants from its hopper for its orders: nothing at all in Creative.</summary>
    static string Wants(Device d) => d.Constructor.Missing.IsEmpty ? "nothing" : string.Join(", ", d.Constructor.Missing.Select(kv => $"{kv.Value} {kv.Key}"));

    IEnumerable<int> CreativeWhileAway()
    {
        GD.Print("-- Creative, switched while away --");
        Check(_game.Mode == GameMode.Survival, $"the game starts in {_game.Mode}");
        Device home = MachineOn(_game.Surface, _game.Surface.Planet, _game.Survivor.WorldFeet);
        Check(!home.Constructor.Missing.IsEmpty, $"in Survival the start world's machine wants its materials: {Wants(home)}");
        foreach (int x in Harness.ToOrbit()) yield return x;
        if (!_game.InOrbit) yield break;
        Harness.Probe(_game.Zone);
        ShotsStepInOrbit();
        Orbiter moonBody = WorldChoice.MoonOf(_game.Place);
        SurfaceZone moon = WorldManager.CelestialOf(_game.Orbit, moonBody)?.Surface;
        if (moon == null) { Fail($"the start's nearest moon {moonBody.Name} has no surface zone once in orbit"); yield break; }
        if (!moon.Making) moon.Make();
        for (int i = 0; i < 60 * 120 && moon.Made == null; i++) yield return 0;
        if (moon.Made == null) { Fail($"{moon.Name}'s world was never made"); yield break; }
        Device there = MachineOn(moon, moon.Made, new Vector3((float)moon.Made.Landing.X, 0f, (float)moon.Made.Landing.Y));
        Check(!there.Constructor.Missing.IsEmpty, $"in Survival {moon.Name}'s machine (made before you arrive) wants its materials: {Wants(there)}");

        _game.Mode = GameMode.Creative;
        GD.Print($"  switched to {_game.Mode} in {_game.Zone.Name}");
        Check(home.Constructor.Missing.IsEmpty, $"switched while away, the start world's machine charges nothing: it wants {Wants(home)}");
        Check(there.Constructor.Missing.IsEmpty, $"switched while away, {moon.Name}'s machine (made earlier) charges nothing before you arrive: it wants {Wants(there)}");

        foreach (int x in Harness.Arrive(moonBody)) yield return x;
        if (_game.Zone != moon) { Fail($"never arrived on {moon.Name} (in {_game.Zone.Name})"); yield break; }
        Harness.Probe(moon);
        Check(there.Constructor.Missing.IsEmpty, $"arrived at {moon.Name}, made earlier: its machine charges nothing: it wants {Wants(there)}");
        Check(home.Constructor.Missing.IsEmpty, $"on {moon.Name}, the start world's machine still charges nothing: it wants {Wants(home)}");
    }

    // ---- Every world has every system ------------------------------------------------------------------------------------------

    static bool Throws(Func<object> read)
    {
        try { read(); return false; }
        catch (InvalidOperationException) { return true; }
    }

    /// <summary>A world made and never set up holds none of its systems: reading one throws, never hands back a null to step round.</summary>
    static void MissingThrows()
    {
        var bare = new SurfaceZone { Name = "Bare" };
        var weather = new SurfaceWeather();
        var life = new WildlifePatch();
        Check(Throws(() => bare.Weather) && Throws(() => bare.Wildlife) && Throws(() => bare.Loot) && Throws(() => bare.Blood) && Throws(() => bare.Physics),
            "a world never set up: reading its weather, wildlife, loot, blood or physics throws");
        Check(Throws(() => weather.Sim) && Throws(() => weather.Bridge) && Throws(() => life.Sim), "a weather system and a wildlife patch never given a world: reading their sims throws");
        bare.Free();
        weather.Free();
        life.Free();
    }

    /// <summary>A round fired in orbit flies on the arms' own step (it hangs off the start world, parked in orbit, until T2.5: the step is run by hand, printed).</summary>
    void ShotsStepInOrbit()
    {
        Slice.Arms.ArmsHost arms = _game.Arms;
        WeaponDef d = arms.Table.All.First(w => w.Delivery == Delivery.Bolt && w.Item != null);
        Vector3 from = _game.Survivor.WorldEye() + Vector3.Up * 40f;
        int slot = arms.Pool.Spawn(d, 0, from.ToNumerics(), (Vector3.Up * d.Speed).ToNumerics(), 0f);
        N.Vector3 was = arms.Pool.Shots[slot].Pos;
        GD.Print($"  (setup: a {d.Item} round fired straight up 40 m over the sleeper in {_game.Zone.Name}; the arms' physics step run by hand, as its node runs it)");
        arms._PhysicsProcess(1.0 / 60.0);
        Shot s = arms.Pool.Shots[slot];
        Check(s.Live && s.Pos.Y > was.Y + d.Speed / 120f, $"a shot fired in {_game.Zone.Name} steps: from {was} to {s.Pos} in a tick (live {s.Live})");
    }

    // ---- Each world's own rules -----------------------------------------------------------------------------------------------

    /// <summary>A world's temperature range, Â°C, by its own rules.</summary>
    (double Coldest, double Hottest) RangeOf(PlanetSpec spec)
    {
        var rules = new WorldRules(spec, _game.Surface.Data.Rules.Climate);
        return (rules.ColdestC, rules.HottestC);
    }

    static bool Frozen(PlanetSpec s) => s.Archetype == Archetype.Ice || s.Archetype == Archetype.Barren && s.Variant == Archetypes.Icy;

    void FrozenMoon()
    {
        GD.Print("-- a frozen moon's own rules --");
        var found = new Wanted("frozen moon in the start system or its four nearest stars' systems");
        Galaxy galaxy = Flight.Stars.Galaxy;
        IEnumerable<StarSystem> systems = new[] { Worlds.HomeSystem }.Concat(galaxy.Neighbours(Worlds.HomeStar, 60f).Take(4).Select(s => Worlds.Profile.System(s)));
        Orbiter moon = systems.SelectMany(s => s.Bodies).FirstOrDefault(b => b.Kind == OrbiterKind.Moon && b.Spec != null && Frozen(b.Spec));
        if (moon == null) { found.Lacked(_game.World.ToString()); return; }
        found.Have();
        (double Coldest, double Hottest) start = (_game.Surface.WorldRules.ColdestC, _game.Surface.WorldRules.HottestC);
        var own = RangeOf(moon.Spec);
        Check(own != start && own.Hottest < start.Hottest,
            $"{moon.Name} ({moon.Spec.Archetype} {moon.Spec}): its own range {own.Coldest:F0} to {own.Hottest:F0} Â°C, the start world's {start.Coldest:F0} to {start.Hottest:F0} Â°C");
    }

    /// <summary>A core gives its 1 g on the start system's high-g world: a ship set down whole there, and a wreck claimed there by a core.</summary>
    IEnumerable<int> HighGravityCore()
    {
        GD.Print("-- a core on a high-g world --");
        // A heavy world every system (StarSystem: a rock round the star, or a giant's moon): a planet first.
        Orbiter heavy = Worlds.HomeSystem.Bodies.Where(b => b != _game.Place.Body && b.Spec is { HighGravity: true }).OrderBy(b => b.Kind != OrbiterKind.Planet).FirstOrDefault();
        if (heavy == null) { Fail("the start system has no high-g world (every system holds one)"); yield break; }
        foreach (int x in Harness.ToOrbit()) yield return x;
        if (!_game.InOrbit) yield break;
        foreach (int x in Harness.WarpSpeed(_game.Survivor.Seated, heavy)) yield return x;
        string refused = Flight.Warp(heavy);
        if (refused != null) { Fail($"the warp to {heavy.Name} won't spool: {refused}"); yield break; }
        foreach (int x in Harness.UntilJumped()) yield return x;
        OrbitZone o = _game.Orbit;
        Celestial c = WorldManager.CelestialOf(o, heavy);
        if (c == null) { Fail($"the warp to {heavy.Name} arrived in {_game.Zone.Name}, which doesn't hold it"); yield break; }
        foreach (int x in Harness.UntilUp(o, c)) yield return x;
        SurfaceZone ground = c.Surface;
        if (ground?.IsBuilt != true) { Fail($"{heavy.Name}'s ground was never made"); yield break; }
        float g = ground.Physics.Zone.Strength;
        Check(g > Units.StandardGravity * 1.5f, $"{heavy.Name} is a high-g world: {g:F1} m/sÂ² ({heavy.Spec})");

        GameData data = ground.Data;
        PlanetWorld w = ground.Planet;
        Vector3 at = new((float)w.Landing.X, 0f, (float)w.Landing.Y);
        at.Y = ground.Grounds.Natural(at.X, at.Z) + 3f;
        Vessel ship = Vessel.Spawn(ground, TestRows.Ours(data.Blueprint(data.Rules.Build.StarterBlueprint)), at.ToNumerics(), 0f, landed: true);
        Check(ship.Body.Core.Strength == Units.StandardGravity, $"a ship's core set down on {heavy.Name} gives {ship.Body.Core.Strength:F1} m/sÂ², 1 g, under the world's {g:F1}");

        Structure hull = data.Blueprint(data.Rules.Build.StarterBlueprint);
        Int3 cell = hull.Core.Value;
        hull.Clear(cell); // its core shot out: a wreck
        Vector3 beside = at + new Vector3(30f, 0f, 0f);
        beside.Y = ground.Grounds.Natural(beside.X, beside.Z) + 3f;
        Vessel wreck = Vessel.Spawn(ground, hull, beside.ToNumerics(), 0f, landed: true);
        GD.Print($"  (setup: the Skiff set down whole on {heavy.Name}, and one with its core taken out beside it)");
        string why = wreck.ClaimWith(cell);
        Check(why == null && wreck.Body.Core.Strength == Units.StandardGravity, $"a wreck claimed on {heavy.Name} by a core gives {wreck.Body.Core.Strength:F1} m/sÂ², 1 g ({why ?? "claimed"})");
    }

    /// <summary>Every world in play at the star the harness flew to pulls standard g times its own scale.</summary>
    void AtAnotherStar()
    {
        GD.Print("-- gravity at another star --");
        StarSystem system = Flight.SystemHere;
        GD.Print($"  at {Flight.Stars.Galaxy.Name(Flight.StarHere)}: its system's first world {system.Home.Spec}");
        foreach (SurfaceZone z in Worlds.AllZones().Where(z => z is not OrbitZone && z.Body != null && system.Bodies.Contains(z.Body)))
        {
            float want = Units.StandardGravity * z.Spec.GravityScale;
            Check(Mathf.IsEqualApprox(z.Physics.Zone.Strength, want), $"{z.Name} ({z.Spec}) pulls {z.Physics.Zone.Strength:F2} m/sÂ²: standard g Ã— its scale {z.Spec.GravityScale} is {want:F2}");
        }
    }
}
