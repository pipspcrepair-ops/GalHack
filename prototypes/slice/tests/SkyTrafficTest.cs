using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Each world's sky traffic comes from that world's own roll (T2.6 slice 3; the ruling stands until F6): one lone trader or scout
/// where the roll is settled and the world has stops (two at least), none anywhere else. Counted on fresh worlds of the run's kind: a start world as
/// rolled (settled), its moon by the game's own travel (a world that isn't the start, its traffic from its own roll), and a start
/// world whose new-game pick is no people ever (unsettled), until a settled and an unsettled world have both been counted. A world
/// whose ship finds no clear ground by its home is the known row "SKYSHIP NEVER SPAWNS ON SOME WORLDS": named, not counted.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/SkyTrafficTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class SkyTrafficTest : FocusScene
{
    protected override double WatchdogMinutes => 30;

    /// <summary>Rounds at most (a round: a world, its moon, and a world nobody ever settled, all fresh).</summary>
    const int Rounds = 3;

    readonly List<string> _counted = new(), _faults = new();
    int _wrong, _settled, _unsettled, _away;

    protected override IEnumerable<int> Scenario()
    {
        int round = 0;
        foreach (WorldChoice world in World.WithMoon().Take(Rounds))
        {
            if (_settled > 0 && _unsettled > 0 && _away > 0) break;
            round++;
            foreach (int x in Round(world, toMoon: true)) yield return x;
            foreach (int x in Round(world with { Force = (world.Force ?? new WorldForce()) with { Population = 0 } }, toMoon: false)) yield return x;
        }
        string seen = string.Join("; ", _counted.Concat(_faults));
        int worlds = _counted.Count + _faults.Count;
        if (_settled == 0) Fail($"SET-UP MISS, no settled world in {worlds} ({seen})");
        if (_unsettled == 0) Fail($"SET-UP MISS, no unsettled world in {worlds} ({seen})");
        if (_away == 0) Fail($"SET-UP MISS, no world but the start counted in {round} round(s) ({seen})");
        Check(_counted.Count > 0 && _wrong == 0,
            $"each world's sky traffic is its roll's: one ship where settled with two stops or more, none elsewhere ({_wrong} of {_counted.Count} not: {string.Join("; ", _counted)}{(_faults.Count > 0 ? $"; not counted, the known row: {string.Join("; ", _faults)}" : "")})");
    }

    IEnumerable<int> Round(WorldChoice world, bool toMoon)
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(game);
        var drive = new Driver(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        foreach (int x in Count(game.Zone, $"{world}")) yield return x;
        Harness.Gathered(game);
        if (toMoon)
        {
            SurfaceZone start = game.Zone;
            foreach (int x in drive.Harness.Travel(StartAt.Moon)) yield return x;
            if (game.Zone != start && game.Zone.Planet != null) foreach (int x in Count(game.Zone, $"its moon {game.Zone.Name}", away: true)) yield return x;
            else _faults.Add($"{world}: the harness never reached its moon's ground");
        }
        game.QueueFree();
        yield return 0;
    }

    /// <summary>A world's ships in the sky against what its roll gives it.</summary>
    IEnumerable<int> Count(SurfaceZone z, string name, bool away = false)
    {
        SkyTraffic sky = z.Traffic;
        for (int i = 0; i < 3600 && !sky.Rolled; i++) yield return 0;
        bool settled = z.Planet.Reading.Settled;
        int stops = sky.StopCount, ships = z.Vessels.Count(v => v.Roles.Pilot == SkyTraffic.PilotName);
        string line = $"{name}: {(settled ? "settled" : "unsettled")}, {stops} stops, {ships} ship(s)";
        GD.Print($"  {line}{(sky.Missing != null ? $" ({sky.Missing})" : "")}");
        if (sky.Missing != null) { _faults.Add($"{line}, {sky.Missing}"); yield break; }
        int want = settled && stops >= 2 ? 1 : 0;
        if (!sky.Rolled || ships != want) { _wrong++; line += $" (wanted {want}{(sky.Rolled ? "" : ", never rolled")})"; }
        _counted.Add(line);
        if (want == 1) _settled++;
        if (!settled) _unsettled++;
        if (away) _away++;
    }
}
