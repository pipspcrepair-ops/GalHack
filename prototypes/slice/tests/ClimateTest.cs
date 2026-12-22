using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Player;
using SurvivalVitals.Model;
using Weather.Model;
using Wildlife;
using WeatherKind = Weather.Model.WeatherKind;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The world pushing back, on a real world, through the game itself: swimming and going under.
///
/// Run: --headless --fixed-fps 60 --path prototypes/slice res://tests/ClimateTest.tscn
/// </summary>
public partial class ClimateTest : Node
{
    const int WatchdogMinutes = 15;
    Game.Game _game;
    Playthrough _play;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    SurfaceZone Zone => _game.Zone;
    Slice.Player.Survivor Me => _game.Survivor;

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = false, World = WorldChoice.Tested };
        AddChild(_game);
        _play = new Playthrough(_game);
        _drive = _play.Drive;
        while (!_game.Playing) yield return 0;
        if (Zone.Weather.Bridge != null) Zone.Weather.Bridge.Calm = true;
        Zone.Weather.Sim?.Snap(WeatherKind.Clear); // an airless world has no weather
        Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.UntilPlaying()) yield return x;
        foreach (int x in Bunker()) yield return x;
        foreach (int x in _play.WakeAndLeave((_, _) => { })) yield return x;
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;
        // Out of the bunker, what the run's world has: on an airless one vacuum, as one landed on from orbit is; on a lava one its
        // lava; on the rest the climate's sections.
        foreach (int x in !Zone.HasAir ? Airless() : Zone.Water.IsLava ? Lava() : Sections()) yield return x;
    }

    IEnumerable<int> Sections()
    {
        Check(Zone.Weather.FallStopsOnContact, "rain, snow and dust die on what they hit: no cover check, a collision with whatever is there");
        foreach (int x in Rooms()) yield return x;
        foreach (int x in PlaceRoom()) yield return x;
        foreach (int x in Swim()) yield return x;
        foreach (int x in Storms()) yield return x;
        foreach (int x in Cells()) yield return x;
        SwimmingAnimal();
    }

    /// <summary>A shut box of steel on open ground, in a monsoon: nothing of the storm gets in, and it is all still out there.</summary>
    IEnumerable<int> Rooms()
    {
        foreach (int x in OnOpenGround(Me.WorldFeet)) yield return x;
        Weather.Model.WeatherSim sky = Zone.Weather.Sim;
        sky.Snap(WeatherKind.Monsoon);
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 feet = Me.WorldFeet;
        Check(Zone.Weather.SkyAtEye > 0.9f && Zone.Weather.RainShown && Zone.Weather.SplashShown, $"in the open a monsoon falls and splashes around the eye (sky {Zone.Weather.SkyAtEye:F2})");
        Zone.Weather.StrikeAt(feet + new Vector3(12f, 0f, 0f));
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Zone.Weather.StrikeLight > 1f, $"and a strike nearby lights the ground ({Zone.Weather.StrikeLight:F1})");

        var text = new System.Text.StringBuilder("schema galhack.blueprint\nversion 1\nname \"Shut\"\ngrid 1m\nmode base\ngravity off\n");
        // On the 1 m grid: 9 m across inside and 4 m floor to ceiling. Wide enough that its door (east wall, at its foot) is
        // past the reach that opens it for anyone in the middle.
        for (int y = 0; y <= 5; y++)
        for (int z = -5; z <= 5; z++)
        for (int x = -5; x <= 5; x++)
            if (y == 0 || y == 5 || Math.Abs(x) == 5 || Math.Abs(z) == 5) text.Append($"block {x} {y} {z} iron-plated\n");
        text.Append("block 4 1 4 core\nblock -4 1 -4 generator-t1\nblock -4 1 3 container-t1\nblock 3 1 4 life-support-t1\n");
        var shut = Blueprint.Load(text.ToString(), Zone.Data.Catalogue, out List<string> errors);
        Check(shut != null, $"the room's blueprint loads {string.Join("; ", errors)}");
        Vector3 site = Zone.Grounds.NaturalAt(feet.X + 30f, feet.Z);
        Slice.Vessels.Vessel room = Slice.Vessels.Vessel.SpawnBase(Zone, TestRows.Ours(shut), (site + Vector3.Up * 4f).ToNumerics(), 0f);
        room.Storage.Add("biofuel", 20); // its generator's fuel, in its storage
        Vector3 inside = room.ToWorld(new N.Vector3(0f, 0.6f, 0f)); // on its floor
        Me.PlaceOutside(inside.ToNumerics());
        Zone.Light.Touch();
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(Zone.Light.EyeOpen < 0.05f, $"in a sealed room the eye sees no sky ({Zone.Light.EyeOpen:F3})");
        Check(Zone.Weather.SkyAtEye < 0.5f && !Zone.Weather.RainShown && !Zone.Weather.SplashShown, $"so no drop and no splash is drawn there (sky {Zone.Weather.SkyAtEye:F2})");
        Zone.Weather.StrikeAt(Me.WorldFeet + new Vector3(12f, 0f, 0f));
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Zone.Weather.StrikeLight < 0.01f, $"and a strike right outside sheds no light in there ({Zone.Weather.StrikeLight:F2})");

        sky.Snap(WeatherKind.Blizzard);
        double health = _game.Suit.Vitals.Health;
        foreach (int x in _drive.Wait(180)) yield return x;
        Check(health - _game.Suit.Vitals.Health < 1, $"a blizzard outside takes nothing from anyone in there ({health - _game.Suit.Vitals.Health:F1} in 3 s)");
        sky.Snap(WeatherKind.Clear);
        foreach (int x in RoomAir(room)) yield return x;
        foreach (int x in Undrawn(text.ToString())) yield return x;
        Me.PlaceOutside((feet + Vector3.Up * 0.5f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
    }

    /// <summary>A storm is a place in the sky: its rain, strikes and funnels come from its cells, and its thunder takes its time.</summary>
    IEnumerable<int> Cells()
    {
        Weather.Model.WeatherSim sky = Zone.Weather.Sim;
        // Loose cells, the weather's own: a thunderstorm otherwise comes on a front (its deck and its
        // line of cells are checked in GlobeTest and the weather prototype), and a front left from the
        // storms before would hold its weather kilometres off.
        sky.FrontsOff = true;
        sky.ClearFront();
        sky.ClearCells();
        sky.Snap(WeatherKind.Thunderstorm);
        foreach (int x in _drive.Wait(10)) yield return x;
        foreach (StormCell c in sky.Cells)
            GD.Print($"  (a storm cell {Zone.Planet.NearestCopy(c.Position, Me.WorldFeet).DistanceTo(Me.WorldFeet with { Y = c.Position.Y }):F0} m from the sleeper, {c.Radius:F0} m its radius, {c.Strength:F2} strong)");
        Check(sky.Cells.Count > 0 && sky.CellCover(Me.WorldFeet) > 0.2f, $"a storm that arrives at once has its first cell overhead ({sky.Cells.Count} in the sky)");
        StormCell over = sky.Cells[0];
        Vector3 outside = over.Position + Vector3.Right * (over.Radius + 1500f);
        Check(sky.RainAt(over.Position) > sky.Current.Rain * 0.95f && sky.RainAt(outside) < sky.Current.Rain * 0.25f,
            $"it rains from the cell: {sky.RainAt(over.Position):F2} under it, {sky.RainAt(outside):F2} a way off");

        // Moved well off: the strikes go there, every one under a cell.
        sky.ClearCells();
        StormCell off = sky.AddCell(Me.WorldFeet + new Vector3(1400f, 0f, 0f), 1f);
        int strikes = 0, underCell = 0;
        for (int i = 0; i < 2400 && strikes < 4; i++)
        {
            foreach (WeatherEvent e in sky.Events)
                if (e.Kind == WeatherEventKind.LightningStrike)
                {
                    strikes++;
                    foreach (StormCell c in sky.Cells)
                        if (DustStorm.Apart(e.Position, c.Position, sky.WorldSize).Length() < c.Radius) { underCell++; break; }
                }
            yield return 0;
        }
        Check(strikes > 0 && underCell == strikes, $"lightning comes from the cells: {underCell} of {strikes} strikes under one");

        Tornado funnel = sky.SpawnTornado(off.Position, off.Position);
        bool Towered() => Zone.Weather.Drawn.Any(t => t.Funnel && DustStorm.Apart(t.At, funnel.Position, sky.WorldSize).Length() < 5f);
        foreach (int x in _drive.Wait(2)) yield return x;
        bool towered = Towered();
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(towered && Towered(), $"a funnel has its storm's tower over it, and the tower stays over it ({(towered ? "drawn" : "none")} at once, {(Towered() ? "drawn" : "none")} 30 ticks on; {Zone.Weather.Drawn.Count} towers drawn)");
        sky.ClearTornadoes();

        // The storm's own strikes and thunder gone first: this one is counted alone.
        sky.Snap(WeatherKind.Clear);
        for (int i = 0; i < 3600 && Zone.Weather.ThunderComing > 0; i++) yield return 0;
        Vector3 eye = _game.Camera.GlobalPosition;
        int coming = Zone.Weather.ThunderComing;
        Zone.Weather.Thunder(eye + new Vector3(1000f, 0f, 0f));
        Check(Zone.Weather.ThunderComing == coming + 1 && MathF.Abs(SurfaceWeather.ThunderDelay(1000f) - 2.9f) < 0.1f, "a strike a kilometre off is seen at once, its thunder on its way");
        foreach (int x in _drive.Wait(120)) yield return x;
        bool still = Zone.Weather.ThunderComing >= coming + 1;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(still && Zone.Weather.ThunderComing <= coming, $"and arrives about three seconds later (still on its way at 2 s: {still}; {coming} before it, {Zone.Weather.ThunderComing} left at 4 s)");
        sky.Snap(WeatherKind.Clear);
        sky.ClearCells();
        sky.FrontsOff = false;
    }

    /// <summary>
    /// The survival climate pod, bench-made, set down on open ground with no structure near: it burns fuel from its own
    /// slot to hold the air's temperature in a small radius, and gives no air. With no fuel it stops. (Run on an airless world.)
    /// </summary>
    IEnumerable<int> Pod()
    {
        var items = Zone.Data.Items;
        string pod = Slice.Vessels.Device.ClimateItem;
        Check(items.TryGet(pod, out _) && items.Current("climate-node") == pod, "the survival climate pod is an item, and an old save's climate node is the same item");
        _game.Pack.Add(pod, 1);
        _game.Pack.Grid.Reconcile();
        int slot = -1;
        for (int i = 0; i < Slice.Items.PlayerInventory.ToolbarSlots; i++)
            if (_game.Pack.Grid[i].Item == pod) slot = i;
        if (slot >= 0)
        {
            _game.Select(slot);
            Check(_game.Pack.Hand == Slice.Items.HandKind.Device, "held, it is set down like a device");
        }
        var rules = Zone.Data.Rules.ClimateNode;
        double day = _game.Suit.Sim.Data.Planet.DayLengthSeconds, rate = rules.BurnPerSecond;
        // Open ground out of every structure's reach.
        Vector3 at = Me.WorldFeet + Vector3.Right * 2f;
        for (int k = 1; k <= 12 && Slice.Construction.StructureArea.Around(Zone, at, Zone.Data.Rules.Build.Area).Count > 0; k++)
            at = Zone.Grounds.NaturalAt(Me.WorldFeet.X + MathF.Cos(k) * 30f * k, Me.WorldFeet.Z + MathF.Sin(k) * 30f * k);
        Check(Slice.Construction.StructureArea.Around(Zone, at, Zone.Data.Rules.Build.Area).Count == 0, "set down with no structure anywhere near");
        // A pod keeps the rate it is set down with: this one a quick staging rate, so a pack burns out in seconds.
        rules.BurnPerSecond = 6;
        Slice.Vessels.Device node = Slice.Vessels.Device.PlaceKit(Zone, Zone.Data.Items.Item(pod), at, 0f, Claim.Sleepers);
        var here = new Pos(at.X, at.Y + 0.1, at.Z);
        var far = new Pos(here.X + rules.Radius + 3, here.Y, here.Z);
        Exposure Now(Pos p) => _game.Suit.Exposure(p, _game.Suit.Sim.Time);
        // The world's own air there now, whatever a pod does: it warms and cools with the light (SpotWarmth).
        double Air()
        {
            Zone.Outside(here, _game.Suit.Sim.Time, out double now);
            return now;
        }
        double raw = Now(here).Temperature;
        (double low, double high) = (rules.LowC, rules.HighC);
        rules.LowC = raw + 5; // STAGING: a band away from whatever the air is here, so holding it shows
        rules.HighC = raw + 9;
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(!node.Running && node.SecondsLeft == 0 && Math.Abs(Now(here).Temperature - raw) < 0.5, "with no fuel it does nothing");

        node.Storage.Add("fuel-pack", 1);
        double oxygen = _game.Suit.OxygenShare, outside = Now(far).OxygenPercent;
        foreach (int x in _drive.Wait(5)) yield return x;
        double before = node.SecondsLeft;
        foreach (int x in _drive.Wait(60)) yield return x;
        double burned = before - node.SecondsLeft;
        Exposure held = Now(here);
        Check(node.Running && held.Temperature == raw + 5 && Math.Abs(burned - 1.0) < 0.25,
            $"with fuel it holds the band ({raw:F1} to {held.Temperature:F1} °C) and burns it at the set rate ({burned:F2} s of {before:F1} s gone in one second at {rules.BurnPerSecond} units a second)");
        Check(Now(far).Temperature < held.Temperature && Now(far).Temperature >= raw - 5, "a few metres outside its radius the air is the world's own");
        Check(held.OxygenPercent == outside && held.Volume == null && _game.Suit.OxygenShare <= oxygen + 1e-9, $"it gives no air: {held.OxygenPercent:F0}% as outside, no room held, suit air {oxygen:P1} to {_game.Suit.OxygenShare:P1}");
        for (int i = 0; i < 900 && node.Running; i++) yield return 0;
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(!node.Running && node.Storage.IsEmpty && Math.Abs(Now(here).Temperature - Air()) < 0.5, "the fuel gone, it stops and the cold is back");

        // Set down at the real rate, one burnstone pack is about a day and night.
        rules.BurnPerSecond = rate;
        Zone.Devices.Remove(node);
        node.QueueFree();
        node = Slice.Vessels.Device.PlaceKit(Zone, Zone.Data.Items.Item(pod), at, 0f, Claim.Sleepers);
        node.Storage.Add("fuel-pack", 1);
        Check(node.SecondsLeft > day * 0.9 && node.SecondsLeft < day * 1.2, $"at {rate} units a second one burnstone pack lasts {node.SecondsLeft:F0} s: a day is {day:F0} s");
        (rules.LowC, rules.HighC) = (low, high);
        Zone.Devices.Remove(node);
        node.QueueFree();
    }

    /// <summary>On a lava world: the real distance reaches the visor, and beside it and in it health goes fast.</summary>
    IEnumerable<int> Lava()
    {
        if (!Check(Zone.Water.IsLava, $"a lava world's liquid is lava ({_game.World})")) yield break;
        Vector3 near = Me.WorldFeet, shore = default, inside = default;
        bool found = false;
        for (float r = 30f; r < 8000f && !found; r += 15f)
        for (int i = 0; i < 64 && !found; i++)
        {
            float a = i * MathF.Tau / 64f, x = near.X + MathF.Cos(a) * r, z = near.Z + MathF.Sin(a) * r;
            if (!Zone.Water.LiquidAt(x, z, out float surface)) continue;
            Vector3 dir = new Vector3(near.X - x, 0f, near.Z - z).Normalized();
            for (float out1 = 2f; out1 < 40f; out1 += 1f)
            {
                Vector3 p = new(x + dir.X * out1, 0f, z + dir.Z * out1);
                if (Zone.Water.LiquidAt(p.X, p.Z, out _)) continue;
                float g = Zone.Grounds.Natural(p.X, p.Z);
                if (g > surface + 3f) break;
                shore = new Vector3(p.X, g, p.Z);
                inside = new Vector3(x, surface, z);
                found = true;
                break;
            }
        }
        if (!found)
        {
            new Wanted("lava shore within 8 km").Lacked(_game.World.ToString());
            yield break;
        }
        Exposure far = _game.Suit.Exposure(new Pos(near.X, near.Y, near.Z), _game.Suit.Sim.Time);
        Exposure at = _game.Suit.Exposure(new Pos(shore.X, shore.Y, shore.Z), _game.Suit.Sim.Time);
        Check(at.LavaMetres <= 3, $"at the shore the suit reads lava {at.LavaMetres:F0} m off ({(double.IsInfinity(far.LavaMetres) ? "none" : far.LavaMetres.ToString("F0") + " m")} where the sleeper stood)");
        Check(_game.Suit.Exposure(new Pos(inside.X, inside.Y, inside.Z), _game.Suit.Sim.Time).LavaMetres == 0, "in it the distance is nothing");
        // STAGING: the sleeper set down on the shore, then in it.
        Me.PlaceOutside((shore + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        double before = _game.Suit.Vitals.Health;
        foreach (int x in _drive.Wait(90)) yield return x;
        Check(before - _game.Suit.Vitals.Health >= 8 && (_game.Suit.Last.Warnings & Alert.Lava) != 0, $"beside lava health drains fast: {before - _game.Suit.Vitals.Health:F0} in 1.5 s, the visor flashing");
        before = _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        Me.PlaceOutside((inside + Vector3.Down * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(before - _game.Suit.Vitals.Health >= 15 && (_game.Suit.Last.Harm & Alert.Lava) != 0, $"in lava it goes faster still: {before - _game.Suit.Vitals.Health:F0} in 0.5 s");
    }

    /// <summary>STAGING: this planet's water is declared ice for a moment: a temperate world's water stands in.</summary>
    IEnumerable<int> IceWater(Vector3 water)
    {
        var rules = Zone.Data.Rules.Climate;
        double held = rules.IceWaterC;
        rules.IceWaterC = 100;
        double before = _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        foreach (int x in _drive.Wait(30)) yield return x;
        bool warned = (_game.Suit.Last.Warnings & Alert.Cold) != 0 && _game.Suit.Vitals.Health >= before;
        foreach (int x in _drive.Wait(240)) yield return x;
        rules.IceWaterC = held;
        Check(warned && before - _game.Suit.Vitals.Health >= 12, $"ice water: the visor warns first, then health goes fast: {before - _game.Suit.Vitals.Health:F0} in 4 s");
    }

    /// <summary>Back on dry open ground, whole and fed: each section starts as a sleeper would.</summary>
    IEnumerable<int> OnOpenGround(Vector3 near)
    {
        Vector3 spot = OpenGround(_game, near);
        Me.PlaceOutside((spot + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        _game.Suit.Vitals.Normalise();
    }

    /// <summary>
    /// Dry open ground out of every place, the nearest of a spiral round a point within 400 m (or the ground at the point), however it
    /// slopes: a spot to stand a sleeper on. A structure goes on <see cref="Playthrough.FlatSpot"/>, or a hillside runs through it.
    /// </summary>
    public static Vector3 OpenGround(Game.Game game, Vector3 near)
    {
        SurfaceZone zone = game.Zone;
        for (float r = 0f; r < 400f; r += 12f)
        for (int i = 0; i < 16; i++)
        {
            Vector3 g = zone.Grounds.NaturalAt(near.X + MathF.Cos(i * 0.39f) * r, near.Z + MathF.Sin(i * 0.39f) * r);
            if (g.Y > 1.5f && !zone.Water.LiquidAt(g.X, g.Z, out _) && game.Zone.Places.PlaceAt(g) == null) return g;
        }
        return zone.Grounds.NaturalAt(near.X, near.Z);
    }

    IEnumerable<int> Storms()
    {
        foreach (int x in OnOpenGround(Me.WorldFeet)) yield return x;
        Weather.Model.WeatherSim sky = Zone.Weather.Sim;
        double max = _game.Suit.Sim.Data.Vitals.Health.Max;

        // The weather itself, not the region's take on it: on warm low ground a blizzard falls as rain
        // and wind and freezes no one (RegionTest checks that rule).
        var land = sky.Land;
        sky.Land = null;
        foreach (var (kind, alert, name) in new[] { (WeatherKind.Blizzard, Alert.Cold, "blizzard"), (WeatherKind.FireStorm, Alert.Heat, "fire storm") })
        {
            _game.Suit.Vitals.Health = max;
            _game.Suit.Vitals.Normalise();
            sky.Snap(kind);
            double at = _game.Suit.Vitals.Health;
            foreach (int x in _drive.Wait(300)) yield return x;
            double lost = at - _game.Suit.Vitals.Health;
            Check(lost >= 15 && (_game.Suit.Last.Warnings & alert) != 0 && !_game.Suit.Dead,
                $"out in a {name} health drains fast: {lost:F0} in 5 s, the visor warning {alert} (sealed {_game.Suit.InSealedRoom}, {_game.Suit.Room}, exposure {sky.Here.Exposure:F2}, warnings {_game.Suit.Last.Warnings}, aboard {Me.Aboard?.Name}, seated {Me.Seated?.Name}, feet {Me.WorldFeet}, cover {_game.UnderCover(_game.Survivor)})");
            sky.Snap(WeatherKind.Clear);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        sky.Land = land;

        // A hole dug deep enough: a shaft down through the ground, by the planet's own edits.
        Vector3 top = Me.WorldFeet;
        var center = TerrainDigging.Terrain.Int3.Floor((top + Vector3.Down * 2f).ToNumerics());
        for (int d = 0; d < 6; d++) Zone.Edits.Dig(new TerrainDigging.Terrain.Int3(center.X, center.Y - d, center.Z), 2.4f);
        // STAGING: set down in the shaft (whatever else stood on the spot stays where it stood).
        Me.PlaceOutside((top + Vector3.Down * 5f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x;
        Vector3 bottom = Me.WorldFeet;
        Check(_game.Sheltered(_game.Survivor.WorldFeet), $"down a hole {Zone.Grounds.Natural(top.X, top.Z) - bottom.Y:F1} m deep counts as shelter");
        _game.Suit.Vitals.Health = max;
        _game.Suit.Vitals.Normalise();
        sky.Snap(WeatherKind.Blizzard);
        foreach (int x in _drive.Wait(240)) yield return x;
        double kept = max - _game.Suit.Vitals.Health;
        Check(kept < 1 && !_game.Suit.Lost.ContainsKey(DamageKind.Debug), $"in the hole a blizzard takes nothing: {kept:F1} health in 4 s");

        // Wind can't reach down there, a hurricane or a funnel right on top.
        sky.Snap(WeatherKind.Hurricane);
        Zone.Weather.Bridge.Calm = false;
        Tornado funnel = sky.SpawnTornado(bottom, bottom);
        funnel.SkipFormation();
        foreach (int x in _drive.Wait(30)) yield return x;
        N.Vector3 still = Me.Body.WorldPosition;
        foreach (int x in _drive.Wait(150)) yield return x;
        float moved = (Me.Body.WorldPosition - still).Length();
        Check(moved < 0.3f, $"a hurricane and a funnel overhead don't touch anyone in shelter: moved {moved:F2} m in 2.5 s");
        sky.ClearTornadoes();
        if (Zone.Weather.Bridge != null) Zone.Weather.Bridge.Calm = true;

        // A tunnel off the bottom of the shaft: with a gale over it, its mouth moans.
        var walls = new float[16];
        Array.Fill(walls, 3f);
        walls[4] = 25f;
        Check(WindHowl.FindGap(walls, out _) == 4 && WindHowl.FindGap(new float[16], out _) < 0 && WindHowl.FindGap(new[] { 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f, 28f }, out _) < 0,
            "an opening is a long line with walls both sides of it: not a closed room, not open ground");
        var floor = TerrainDigging.Terrain.Int3.Floor((bottom + Vector3.Up * 1.2f).ToNumerics());
        for (int k = 0; k < 19; k++) Zone.Edits.Dig(new TerrainDigging.Terrain.Int3(floor.X + k, floor.Y, floor.Z), 1.5f);
        Me.PlaceOutside((bottom + new Vector3(17.5f, 0.5f, 0f)).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(_game.Howl.Opening != null && _game.Howl.Level > 0.1f, $"at the end of a tunnel in a gale the wind howls at its mouth: level {_game.Howl.Level:F2}");
        sky.Snap(WeatherKind.Monsoon);
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(!Zone.Weather.RainShown && !Zone.Weather.SplashShown, $"and no rain reaches that far into a cave (eye open {Zone.Light.EyeOpen:F3})");
        sky.Snap(WeatherKind.Clear);
        foreach (int x in _drive.Wait(150)) yield return x;
        Check(_game.Howl.Level < 0.05f, "and the howl dies with the wind");
        foreach (int x in Ravage()) yield return x;
    }

    /// <summary>A funnel set down among trees and an animal: the trees go, for good, and it is thrown.</summary>
    IEnumerable<int> Ravage()
    {
        // Open ground with a tree within reach: tried at four spots 400 m apart round the start.
        var near = new Wanted("tree within 90 m of open ground", 4);
        Vector3 first = Me.WorldFeet, stand = default, trunk = default;
        long tree = 0;
        for (int spot = 0; near.Again; spot++)
        {
            foreach (int x in OnOpenGround(first + new Vector3(30f, 0f, 30f) + new Basis(Vector3.Up, spot * MathF.PI / 2f) * new Vector3(400f * Math.Sign(spot), 0f, 0f))) yield return x;
            stand = Me.WorldFeet;
            foreach (var (solid, offset) in Zone.Streamer.SolidsNear(stand, 90f))
            {
                if (!solid.Fellable || (solid.Center + offset).DistanceTo(stand) < 30f) continue;
                tree = solid.Id;
                trunk = solid.Center + offset;
                break;
            }
            if (tree != 0) near.Have();
            else near.Lacked($"{_game.World}, at {stand.X:F0}, {stand.Z:F0}");
        }
        if (tree == 0) yield break;
        Weather.Model.WeatherSim sky = Zone.Weather.Sim;
        WildlifePatch patch = Zone.Wildlife;
        Species kind = patch.Fauna.Species.Find(s => s.Body.Size < 2f && s.Rig == RigKind.Legged) ?? patch.Fauna.Species[0];
        Creature beast = patch.Sim.Spawn(kind, patch.PatchLocal(trunk + Vector3.Right * 2f));
        Vector3 from = beast.Position;
        int before = Zone.Weather.TreesTorn;
        Tornado funnel = sky.SpawnTornado(trunk, trunk);
        funnel.SkipFormation();
        bool flew = false;
        float highest = 0f;
        for (int i = 0; i < 240; i++)
        {
            if (beast.Thrown) { flew = true; highest = MathF.Max(highest, beast.Position.Y - from.Y); }
            yield return 0;
        }
        sky.ClearTornadoes();
        Check(Zone.Planet.Felled.Contains(tree) && Zone.Weather.TreesTorn > before, $"the funnel tears trees up through the felled list: {Zone.Weather.TreesTorn - before} down around it");
        Check(flew && highest > 1.5f, $"and flings a {kind.CommonName}: {highest:F1} m up");
        beast.Removed = true;
    }

    /// <summary>The nearest deep water to the sleeper, found in the generator's own columns; null on a dry world.</summary>
    public static Vector3? DeepWater(SurfaceZone zone, Vector3 near, float depth, float within)
    {
        for (float r = 40f; r <= within; r += 40f)
        for (int i = 0; i < 48; i++)
        {
            float a = i * MathF.Tau / 48f, x = near.X + MathF.Cos(a) * r, z = near.Z + MathF.Sin(a) * r;
            if (zone.Water.IsLava || !zone.Water.LiquidAt(x, z, out float surface, out float ground) || surface - ground < depth) continue;
            return new Vector3(x, surface, z);
        }
        return null;
    }

    IEnumerable<int> Swim()
    {
        if (DeepWater(Zone, Me.WorldFeet, 5f, 3000f) is not Vector3 water)
        {
            new Wanted("deep water within 3 km").Lacked(_game.World.ToString());
            yield break;
        }
        // STAGING: set down over the water (swimming is tested, not the walk there).
        Me.PlaceOutside((water + Vector3.Up * 2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        bool floats = Me.Legs.Swimming && !Me.Body.Water.Underwater && Me.WorldEye().Y > water.Y;
        Check(floats, $"dropped in, the sleeper floats and swims with the head out: swimming {Me.Legs.Swimming}, eye {Me.WorldEye().Y - water.Y:F2} m over the surface");
        Check(!Zone.Underwater.CameraUnder, "with the head out the view stays above the surface");

        double oxygen = _game.Suit.Vitals.Oxygen;
        _game.Controls.Hold(Key.Ctrl);
        for (int i = 0; i < 600 && !(Zone.Underwater.CameraUnder && Me.WorldEye().Y < water.Y - 1.5f); i++) yield return 0;
        foreach (int x in _drive.Wait(240)) yield return x;
        _game.Controls.ReleaseAll();
        Exposure air = _game.Suit.Last.Exposure;
        Zone.Weather.Sim.Snap(WeatherKind.Monsoon);
        foreach (int x in _drive.Wait(2)) yield return x;
        bool rainUnder = !Zone.Weather.RainShown && !Zone.Weather.SplashShown;
        Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Check(Me.Body.Water.Underwater && Zone.Underwater.CameraUnder, $"Ctrl dives: wholly under, {Zone.Underwater.Depth:F1} m down, and the view has gone under with it");
        Check(_game.Camera.Environment != null, "under the surface the camera sees the murk, not the sky");
        Check(air.OxygenPercent == 0 && _game.Suit.Sim.Player.Gear.HelmetOn && _game.Suit.Vitals.Oxygen < oxygen,
            $"nothing to breathe under water: the helmet sealed and the suit's oxygen falls ({oxygen:F1} to {_game.Suit.Vitals.Oxygen:F1})");
        for (int i = 0; i < 1200 && Me.Body.Water.Underwater; i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(rainUnder, "under the surface a monsoon overhead draws no drop");
        Check(!Me.Body.Water.Underwater && !Zone.Underwater.CameraUnder && _game.Camera.Environment == null, "let go, the body floats back up and the sky returns");

        foreach (int x in IceWater(water)) yield return x;

        // A land animal out over deep water swims, its back at the surface (Locomotion.Swim), or too heavy to swim, sinks: it never
        // stands on the water.
        WildlifePatch patch = Zone.Wildlife;
        patch.FinishFollowing();
        foreach (int x in _drive.Wait(5)) yield return x;
        Vector3 local = patch.PatchLocal(Me.WorldFeet);
        if (patch.Fauna.Species.Count > 0 && patch.Sim.Terrain.Inside(local, 20f))
        {
            Species s = patch.Fauna.Species.FirstOrDefault(f => !f.Flies && !f.Rooted && f.Rig is not (RigKind.GasBag or RigKind.Swarm or RigKind.Finned)) ?? patch.Fauna.Species[0]; // (one that walks: fliers and floaters are over the water, not in it)
            // (Left to the water while the rest goes on, so nothing after waits on it: judged at the end, SwimmingAnimal.)
            _swimmer = (patch.Sim.Spawn(s, local with { Y = water.Y - patch.Origin.Y }), water.Y);
        }
    }

    /// <summary>The land animal left in deep water (Swim), and the water's surface there.</summary>
    (Creature Animal, float Surface)? _swimmer;

    /// <summary>
    /// The land animal left in deep water: one that swims has its back at the surface, or has swum out onto a bank; one too heavy to
    /// swim sank (and drowned). Never standing on the water.
    /// </summary>
    void SwimmingAnimal()
    {
        if (_swimmer is not var (c, top)) return;
        WildlifePatch patch = Zone.Wildlife;
        if (c.Removed || !patch.Sim.Creatures.Contains(c)) { GD.Print("  (the animal left in the water went with its patch: not judged)"); return; }
        Vector3 w = patch.FromPatch(c.Position);
        bool inWater = _game.Zone.Planet.WaterSurfaceAt(w) != null, swims = Shore.Swims(c.Species);
        float below = top - w.Y, swim = c.Species.BodyHeight * patch.Sim.SwimShare;
        Check(swims ? !inWater || MathF.Abs(below - swim) < 0.35f : c.Dead || below > swim,
            $"a land animal ({c.Species.Name}, {c.Species.Rig}) left in deep water {(swims ? inWater ? "swims, its back at the surface" : "swam out onto a bank" : "too heavy to swim, sank")}: its feet {below:F2} m under the surface ({swim:F2} swimming){(c.Dead ? ", dead" : "")}");
        c.Removed = true;
    }
}
