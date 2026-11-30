using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;
using GalHack.Deco;
using GalHack.Testing;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A place's furniture is worked out in time to be there as you walk up. A Market's hall (100 m by 60, some 1,800 pieces) took
/// 11 to 27 s to plan, so in play its stalls came long after you were inside, and OccupantTest, which dresses three, ran past its
/// 10 minutes. Fresh places every run, laid out from the run's seed and dressed as the game dresses them: a Market, each other
/// settled family's place (a block of flats, a fort, a town, a hamlet) and a few places of any family in any state. Every plan's
/// fingerprint (every piece of every room, exactly) is printed, so a change to the planner can be held to the same plans on the
/// same seeds.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/DressPlanTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class DressPlanTest : Node
{
    /// <summary>The most a Market's dressing may take to plan, s: well inside the walk from where it comes into view to its door.</summary>
    const double MarketSeconds = 1;

    /// <summary>Places of any family dressed besides the settled ones.</summary>
    const int Others = 6;

    static readonly ulong RunSeed = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed=")) is { } s ? ulong.Parse(s[7..]) : (ulong)Random.Shared.NextInt64(1, long.MaxValue);

    public override void _Ready()
    {
        Backstop.Limit(6);
        var clock = Stopwatch.StartNew();
        GD.Print($"(run seed {RunSeed}: --seed={RunSeed} rolls these places again)");
        try { Run(); }
        catch (Exception e) { Check(false, $"the test threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        PoiLibrary lib = WorldChoice.Library;
        Random rng = Rolls.From(RunSeed);
        var settled = lib.Families.Where(f => f.Tags.Contains("settlement") || f.Tags.Contains("civilian")).ToList();
        var any = lib.Families.Where(f => f.Variants.Count > 0 && !settled.Contains(f)).ToList();
        var places = settled.Select(f => (Family: f, State: PoiState.Active)).ToList();
        for (int i = 0; i < Others; i++) places.Add((any[rng.Next(any.Count)], (PoiState)rng.Next(4)));
        // Each place's seeds drawn in turn; the Market dressed last, as one among many the game has dressed (the library loaded, its
        // code and the looks it shares with the others made), not the first thing it ever dresses.
        var rolled = places.Select(p => (p.Family, p.State, Layout: (ulong)rng.NextInt64(), Spawn: (ulong)rng.NextInt64())).OrderBy(p => p.Family.Id == "exchange_market").ToList();
        Decor decor = Decor.Shared;
        var market = new List<(string Name, double Seconds)>();
        foreach (var (f, state, layoutSeed, spawnSeed) in rolled)
        {
            Backstop.Stage($"{f.Id} (layout {layoutSeed}) laid out");
            if (PoiFactory.TryLayout(lib, f, 0, f.Rarity, layoutSeed, null, out string why) is not { } layout)
            {
                GD.Print($"  {f.Id} (layout {layoutSeed}): no layout ({why})");
                continue;
            }
            PoiInstance inst = PoiFactory.Spawn(lib, layout, state, spawnSeed);
            var memory = new PlaceMemory(new PoiSite { Instance = inst, Family = f, Name = f.Id });
            Backstop.Stage($"{layout.Name} spawned {spawnSeed} {state}: dressed");
            var watch = Stopwatch.StartNew();
            memory.Rooms = decor.Plan(memory);
            double seconds = watch.Elapsed.TotalSeconds;
            if (f.Id == "exchange_market") market.Add((layout.Name, seconds));
            GD.Print($"  {layout.Name} ({f.Id}) spawned {spawnSeed} {state}: {memory.Rooms.Values.Sum(r => r.Plan.Placements.Count)} pieces in {memory.Rooms.Count} rooms,"
                + $" planned in {seconds:F2} s, fingerprint {Fingerprint(memory)}");
        }
        Check(market.Count > 0 && market.All(m => m.Seconds < MarketSeconds),
            $"a Market's dressing is planned in under {MarketSeconds:0.#} s, there as you walk up: {string.Join(", ", market.Select(m => $"{m.Name} {m.Seconds:F2} s"))}");
    }

    /// <summary>Every room's dressing as planned, exactly (each float to its last bit), hashed.</summary>
    static string Fingerprint(PlaceMemory memory)
    {
        var text = new StringBuilder();
        static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        foreach (PlaceRoom r in memory.Rooms.Values.OrderBy(r => r.Module))
        {
            text.Append($"room {r.Module} {r.Corner} {F(r.Floor)} {r.Room.Set} {r.Room.Recipe} solid {string.Join(",", r.Solid.Order())}\n");
            foreach (DecoPlacement p in r.Plan.Placements)
                text.Append($"{p.Piece} {p.State} {p.Fall} {p.Doors} {p.Powered} {p.Cover} {p.Palette} {p.Age} {p.Exposed} {F(p.X)} {F(p.Y)} {F(p.Z)} {F(p.Yaw)} {p.Group} {p.Role} {p.Support} {p.Assembly} {p.Note}\n");
            foreach (DecoPlanCable c in r.Plan.Cables) text.Append($"cable {c.From}:{c.FromAnchor}-{c.To}:{c.ToAnchor} {c.Spanned}\n");
        }
        foreach (var (module, taken) in memory.DecoTaken.OrderBy(kv => kv.Key)) text.Append($"taken {module}: {string.Join(",", taken.Order())}\n");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
