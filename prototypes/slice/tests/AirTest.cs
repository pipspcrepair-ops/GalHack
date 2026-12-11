using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Planets.Gen;
using Slice.Game;
using SurvivalVitals.Model;
using Wildlife;
using static GalHack.Testing.Checks;
using Activity = SurvivalVitals.Model.Activity;
using Pace = SurvivalVitals.Model.Pace;
using Suit = Slice.Player.Suit;
using Survivor = Slice.Player.Survivor;

namespace Slice.Tests;

/// <summary>
/// The air a body can use at a point (owner, 30 Nov): its world's oxygen figure times its air's thickness, thinning steadily with
/// height over sea level and fading to none just under the air's ceiling, never above the figure; free breathing at the suit's
/// breathable figure and up, short of breath below it down to the floor, where the helmet seals itself; toxic air never breathed
/// at all; extreme cold and heat short of breath too, adding up with thin air. Every world's climate is pinned comfortable unless
/// a check sets the temperature it's about. Worlds of each size roll their own thickness. The run's world and more of its kind, every staged value rolled from the run's seed
/// (<c>--seed=N --type=K</c> replays a run): a normal world (every kind of air staged at 21% and none toxic, its thickness at 1, the run's kind given air so an airless one plays it too) with the sleeper held at heights, its air staged
/// in turn, and made again with its air staged 1.4 and 0.5 thick (thickness is the world's record's); a medium world that rolled thin air; a swamp, an ice and a lava world as they roll (rules about those kinds); and two worlds
/// whose air is staged just over and just under the floor before they're made.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/AirTest.tscn
/// </summary>
public partial class AirTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>Where the sleeper is held: over the lowest ground near the start, sea or land.</summary>
    Vector3 _low;

    public override void _Ready()
    {
        Backstop.Limit(15);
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
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    Suit Suit => _game.Suit;
    OxygenRules O2 => Suit.Sim.Data.Vitals.Oxygen;
    bool Sealed => Suit.Sim.Player.Gear.HelmetOn;
    double Reading => Suit.Last.Exposure.OxygenPercent;
    double Shortness => ShortnessOf(Suit.Last.Exposure);

    /// <summary>How short of breath the air of an exposure leaves the sleeper breathing it unaided: its oxygen, its toxicity and its heat or cold.</summary>
    double ShortnessOf(Exposure e) => O2.Shortness(e.OxygenPercent, e.Toxic, Suit.Sim.Data.Vitals.Temperature.HardToBreathe(e.Temperature));

    /// <summary>The air's ceiling on the world being played, m.</summary>
    float Ceiling => _game.Zone.Physics.Zone.Ceiling;

    IEnumerable<int> Scenario()
    {
        WorldChoice run = WorldChoice.Tested with { HasAir = true }; // the run's kind given air, an airless one too: its air is staged below
        Random rng = Rolls.From(run.Seed);
        Dictionary<AirKind, double> figures = GameData.Shared.Rules.Climate.OxygenByAir;
        var figuresWere = new Dictionary<AirKind, double>(figures);
        Dictionary<AirKind, bool> toxic = GameData.Shared.Rules.Climate.ToxicByAir;
        var toxicWere = new Dictionary<AirKind, bool>(toxic);
        void Air(double figure)
        {
            foreach (AirKind k in figuresWere.Keys) figures[k] = figure;
        }
        void AirAsIs()
        {
            foreach (var (k, v) in figuresWere) figures[k] = v;
            foreach (var (k, v) in toxicWere) toxic[k] = v;
        }
        // A normal world's air on whatever kind the run plays: every kind of air as rich as a temperate world's, and none toxic.
        void Normal()
        {
            Air(figuresWere[AirKind.Breathable]);
            foreach (AirKind k in toxicWere.Keys) toxic[k] = false;
        }
        var ranges = PlanetSpec.AirThicknessRanges;
        var medium = ranges[1];
        void Thick(float t) => ranges[1] = (t, t);

        Spread(run, rng);
        FromTheRecord(run, rng);

        // ---- A normal world: 21% air, none of it toxic, its thickness staged at 1 ----
        Normal();
        Thick(1f);
        foreach (int x in Play(run, "a normal world, its air's thickness staged at 1")) yield return x;
        foreach (int x in StepsOut("a normal world")) yield return x;

        // Short of breath from 600 m (owner).
        foreach (int x in Ready()) yield return x;
        foreach (int x in HeadAt(590f)) yield return x;
        double at590 = Reading, short590 = Shortness;
        bool open590 = !Sealed;
        foreach (int x in HeadAt(610f)) yield return x;
        Check(open590 && short590 == 0 && !Sealed && Shortness > 0,
            $"on a normal world the sleeper breathes freely held at 590 m ({at590:F2}%) and is short of breath at 610 m ({Reading:F2}%, shortness {Shortness:F3}), the helmet {(Sealed ? "sealed" : "open")}");

        // Free at 500 m, short at 900 m with the helmet open, and rising through the fade band the helmet seals itself.
        foreach (int x in HeadAt(500f)) yield return x;
        double short500 = Shortness;
        foreach (int x in HeadAt(900f)) yield return x;
        double at900 = Reading, short900 = Shortness;
        bool open900 = !Sealed;
        float sealedAt = float.NaN;
        foreach (int x in Rise(900f, Ceiling - 1f, 1f, h =>
        {
            if (float.IsNaN(sealedAt) && Sealed) sealedAt = h;
        })) yield return x;
        Check(short500 == 0 && open900 && short900 > 0 && sealedAt >= Ceiling - 100f && sealedAt < Ceiling,
            $"rising on a normal world: free at 500 m, short of breath at 900 m ({at900:F1}%, shortness {short900:F2}) with the helmet {(open900 ? "open" : "sealed")}, "
            + $"and it seals itself {(float.IsNaN(sealedAt) ? "at no height under the ceiling" : $"at {sealedAt:F0} m")}, inside the last 100 m under the air's {Ceiling:F0} m ceiling");

        // Air with less oxygen in it, 18%: free on the ground, short of breath on low hills.
        foreach (int x in Ready()) yield return x;
        Air(18);
        foreach (int x in HeadAt(200f)) yield return x;
        double at200 = Reading, short200 = Shortness;
        foreach (int x in HeadAt(300f)) yield return x;
        Check(short200 == 0 && Shortness > 0 && !Sealed,
            $"in 18% air the sleeper breathes freely at 200 m ({at200:F1}%) and is short of breath at 300 m ({Reading:F1}%), the helmet open");
        Normal();

        // Short of breath: stamina comes back slower and goes faster, in step with how short.
        foreach (int x in Ready()) yield return x;
        var (back, spent) = Stamina();
        Air(12);
        foreach (int x in HeadAt(_low.Y + 3f)) yield return x;
        bool open12 = !Sealed;
        Exposure here12 = Suit.Sim.Environment(Suit.Sim.Player.Position, Suit.Sim.Time);
        double reading12 = here12.OxygenPercent, s12 = ShortnessOf(here12);
        var (back12, spent12) = Stamina();
        StaminaRules st = Suit.Sim.Data.Vitals.Stamina;
        double slower = (back - back12) / st.RestIdlePerSecond, faster = (spent12 - spent) / (st.SprintDrainPerSecond * Suit.Sim.Mods.StaminaUse * 0.5);
        Check(open12 && s12 > 0.3 && Math.Abs(slower - s12) < 0.01 && Math.Abs(faster - s12) < 0.01,
            $"at {reading12:F1}% oxygen the helmet stays {(open12 ? "open" : "sealed")} and the sleeper is short of breath ({s12:F2}): stamina comes back {back12:F2} a second against {back:F2} in free air "
            + $"({slower:F2} slower) and goes {spent12:F2} in half a second's sprint against {spent:F2} ({faster:F2} faster)");
        Normal();

        // Extreme cold and heat are hard to breathe (owner, 30 Nov): the air as it's felt, the breath going past the suit. How short of
        // breath is read off the stamina won back in a second against the same air felt at 20 °C.
        foreach (int x in Ready()) yield return x;
        foreach (int x in FeltAt(_low.Y + 3f, 20)) yield return x;
        var (backFree, _) = Stamina();
        double ShortBy(double backHere) => (backFree - backHere) / st.RestIdlePerSecond;
        foreach (int x in FeltAt(_low.Y + 3f, -20)) yield return x;
        double feltCold = Felt;
        double sCold = ShortBy(Stamina().Back);
        bool openCold = !Sealed;
        Check(openCold && Math.Abs(sCold - 0.4) < 0.02,
            $"in 21% air felt at {feltCold:F1} °C the sleeper is short of breath ({sCold:F2}, about 0.4) with the helmet {(openCold ? "open" : "sealed")}");
        foreach (int x in FeltAt(_low.Y + 3f, 30)) yield return x;
        double feltWarm = Felt, sWarm = ShortBy(Stamina().Back);
        Check(!Sealed && Math.Abs(sWarm) < 0.01, $"felt at {feltWarm:F1} °C the sleeper breathes freely ({sWarm:F2}), the helmet {(Sealed ? "sealed" : "open")}");

        // On a thin peak, cold and thin add up.
        foreach (int x in FeltAt(800f, 20)) yield return x;
        double sThin = ShortBy(Stamina().Back);
        foreach (int x in FeltAt(_low.Y + 3f, -14)) yield return x;
        double sLowCold = ShortBy(Stamina().Back);
        foreach (int x in FeltAt(800f, -14)) yield return x;
        double peakO2 = Reading, peakFelt = Felt, sPeak = ShortBy(Stamina().Back);
        Check(!Sealed && sPeak > sThin + 0.1 && sPeak > sLowCold + 0.1 && Math.Abs(sPeak - (sThin + sLowCold)) < 0.03,
            $"held 800 m up in {peakO2:F1}% air felt at {peakFelt:F1} °C the sleeper is shorter of breath ({sPeak:F2}) than up there at 20 °C ({sThin:F2}) "
            + $"or down low at -14 °C ({sLowCold:F2}): cold and thin add up, the helmet {(Sealed ? "sealed" : "open")}");

        // Too cold to breathe at all: the helmet seals itself, and sealed it costs the suit's oxygen at vacuum's rate.
        foreach (int x in FeltAt(_low.Y + 3f, -50)) yield return x;
        bool sealedCold = Sealed;
        Check(sealedCold, $"felt at {Felt:F1} °C the helmet {(sealedCold ? "seals itself" : "stays open")}");
        double suitWas = Suit.Vitals.Oxygen, since = Suit.Sim.Time;
        foreach (int x in HeadAt(_low.Y + 3f, 60)) yield return x;
        double drawn = (suitWas - Suit.Vitals.Oxygen) / (Suit.Sim.Time - since), vacuumRate = O2.DrainPerSecond * Suit.Sim.Mods.OxygenUse;
        Check(sealedCold && drawn > 0.9 * vacuumRate,
            $"sealed in {Reading:F0}% air felt at {Felt:F1} °C, the suit's oxygen falls {drawn:F2} a second ({drawn / vacuumRate:P0} of vacuum's rate)");
        Comfortable();

        // The suit's drain rises with height, with no jump anywhere under the ceiling.
        foreach (int x in Ready()) yield return x;
        if (!Sealed) Suit.Sim.ToggleHelmet();
        Suit.Vitals.Oxygen = Suit.Sim.OxygenCapacity;
        var drains = new List<(float Height, double Drain)>();
        double was = Suit.Vitals.Oxygen, then = Suit.Sim.Time;
        foreach (int x in Rise(500f, Ceiling - 1f, 1f, _ =>
        {
            double now = Suit.Sim.Time;
            if (now > then) drains.Add(((float)Suit.Sim.Player.Position.Y + Survivor.EyeHeight, (was - Suit.Vitals.Oxygen) / (now - then)));
            (was, then) = (Suit.Vitals.Oxygen, now);
        })) yield return x;
        double full = O2.DrainPerSecond * Suit.Sim.Mods.OxygenUse, jump = 0, fell = 0;
        for (int i = 1; i < drains.Count; i++)
        {
            jump = Math.Max(jump, drains[i].Drain - drains[i - 1].Drain);
            fell = Math.Max(fell, drains[i - 1].Drain - drains[i].Drain);
        }
        double top = drains.Count > 0 ? drains[^1].Drain : 0;
        bool none600 = drains.Where(d => d.Height < 595f).All(d => d.Drain == 0);
        Check(drains.Count > 400 && none600 && fell < 1e-6 && jump < 0.03 * full && top > 0.95 * full,
            $"the helmet sealed by hand, rising 1 m a tick from 500 m to {Ceiling - 1f:F0} m, the suit's oxygen drain {(none600 ? "is nothing up to 600 m" : "already runs under 600 m")}, "
            + $"then grows to {top:F3} a second ({top / full:P0} of vacuum's) with its biggest step {jump / full:P1} of vacuum's{(fell > 1e-6 ? $", but it falls by {fell:F4} somewhere" : "")} ({drains.Count} ticks)");

        // ---- The same world made again, its air's thickness staged before it's made (thickness is its record's) ----
        // Thick air breathes freely higher up.
        Thick(1.4f);
        foreach (int x in Play(run, "the same world, its air's thickness staged at 1.4")) yield return x;
        foreach (int x in Ready()) yield return x;
        foreach (int x in HeadAt(900f)) yield return x;
        Check(short900 > 0 && Shortness == 0 && !Sealed,
            $"at 900 m the sleeper is short of breath in a normal world's air ({at900:F1}%) and breathes freely in thick air, 1.4 ({Reading:F1}%)");

        // Half-thick air: short of breath on the ground; the helmet seals itself about 900 m up.
        Thick(0.5f);
        foreach (int x in Play(run, "the same world, its air's thickness staged at 0.5")) yield return x;
        foreach (int x in Ready()) yield return x;
        foreach (int x in HeadAt(_low.Y + 3f)) yield return x;
        double low = Reading, shortLow = Shortness;
        bool openLow = !Sealed;
        float halfSealed = float.NaN;
        foreach (int x in Rise(_low.Y + 3f, Ceiling - 1f, 2f, h =>
        {
            if (float.IsNaN(halfSealed) && Sealed) halfSealed = h;
        })) yield return x;
        Check(openLow && shortLow > 0 && halfSealed is > 870f and < 920f,
            $"in half-thick air the sleeper is short of breath held 3 m over the low ground ({_low.Y:F0} m: {low:F1}%, shortness {shortLow:F2}) with the helmet {(openLow ? "open" : "sealed")}, "
            + $"and rising, the helmet seals itself {(float.IsNaN(halfSealed) ? "at no height under the ceiling" : $"at {halfSealed:F0} m")} (about 900 m)");
        Thick(1f);

        // ---- A medium world that rolled thin air, about 0.8 ----
        ranges[1] = medium;
        WorldChoice thin = null;
        for (int i = 0; i < 64 && thin == null; i++)
        {
            WorldChoice w = run with { Seed = (ulong)rng.NextInt64(1, long.MaxValue) };
            if (w.Place().Body.Spec.Air.Thickness is >= 0.78f and <= 0.84f) thin = w;
        }
        if (thin == null)
            Fail($"no 16 km start of 64 rolls air about 0.8 thick (they roll {string.Join(", ", Enumerable.Range(0, 6).Select(_ => (run with { Seed = (ulong)rng.NextInt64(1, long.MaxValue) }).Place().Body.Spec.Air.Thickness.ToString("F2")))}...)");
        else
        {
            foreach (int x in Play(thin, $"a medium world that rolled thin air ({thin.Place().Body.Spec.Air.Thickness:F2} thick)")) yield return x;
            foreach (int x in StepsOut("a medium world with thin air")) yield return x;
            foreach (int x in Ready()) yield return x;
            double lowThin = Reading, shortThin = Shortness;
            foreach (int x in HeadAt(300f)) yield return x;
            Check(shortThin == 0 && Shortness > 0 && !Sealed,
                $"in thin air ({thin.Place().Body.Spec.Air.Thickness:F2}) the sleeper breathes freely 3 m over the low ground ({_low.Y:F0} m: {lowThin:F1}%) and is short of breath held 300 m up ({Reading:F1}%), the helmet open");
        }

        AirAsIs(); // (each kind's own air, as it is)
        // ---- The start screen's other kinds of air, as their worlds roll them: swamp air is toxic, ice air is under the floor, lava's ash air is thin ----
        foreach (int x in Play(WithAir("swamp", rng), "a swamp world")) yield return x;
        foreach (int x in StepOut()) yield return x;
        int swampMasked = Masked(rng);
        Check(Sealed && swampMasked == Dressed,
            $"on a swamp world ({_game.Zone.Planet.Sky.Air} air, {Reading:F1}% oxygen at the way out) the sleeper steps out of the bunker and the helmet {(Sealed ? "seals itself" : "stays open")}, and {swampMasked} of {Dressed} people its world dresses wear a respirator");
        foreach (int x in Play(WithAir("ice", rng), "an ice world")) yield return x;
        foreach (int x in StepOut()) yield return x;
        Check(Sealed, $"on an ice world ({_game.Zone.Planet.Sky.Air} air, {Reading:F1}% oxygen at the way out) the helmet {(Sealed ? "seals itself" : "stays open")} as the sleeper steps out");
        foreach (int x in Play(WithAir("lava", rng), "a lava world")) yield return x;
        foreach (int x in StepOut()) yield return x;
        Check(!Sealed && Shortness is > 0 and < 1,
            $"on a lava world ({_game.Zone.Planet.Sky.Air} air, {Reading:F1}% oxygen at the way out) the sleeper steps out short of breath ({Shortness:F2}), the helmet {(Sealed ? "sealed" : "open")}");

        // ---- The floor: air staged just over it and just under it, before each world is made ----
        Thick(1f);
        Normal();
        double over = Math.Round(O2.FloorPercent + 0.6 + rng.NextDouble() * 0.3, 1), under = Math.Round(O2.FloorPercent - 0.1 - rng.NextDouble() * 0.8, 1);
        bool overOpen = false, underSealed = false;
        int overBare = 0, underMasked = 0;
        foreach (var (staged, isOver) in new[] { (over, true), (under, false) })
        {
            Air(staged);
            foreach (int x in Play(run with { Seed = (ulong)rng.NextInt64(1, long.MaxValue) }, $"every kind of air staged at {staged}% oxygen before it's made")) yield return x;
            // The helmet opened in the bunker's air, then out over the low ground: under the floor it seals itself.
            if (Sealed) Suit.Sim.ToggleHelmet();
            foreach (int x in _drive.Wait(5)) yield return x;
            foreach (int x in HeadAt(_low.Y + 3f, 30)) yield return x;
            int masked = Masked(rng);
            if (isOver) (overOpen, overBare) = (!Sealed, Dressed - masked);
            else (underSealed, underMasked) = (Sealed, masked);
            GD.Print($"  ({staged}%: held 3 m over the low ground at {Reading:F2}%, the helmet {(Sealed ? "sealed" : "open")}, {masked} of {Dressed} people masked)");
            Normal();
        }
        ranges[1] = medium;
        Check(overOpen && overBare == Dressed && underSealed && underMasked == Dressed,
            $"in air just over the {O2.FloorPercent}% floor ({over}%) the helmet stays {(overOpen ? "open" : "sealed")} and {overBare} of {Dressed} people go bare-faced; "
            + $"just under it ({under}%) it {(underSealed ? "seals itself" : "stays open")} and {underMasked} of {Dressed} wear a respirator");
    }

    /// <summary>
    /// Worlds of each size class roll their air thickness from their seed, spread inside their class's range (owner, 30 Nov):
    /// forty worlds of each size, rolled from the run's seed.
    /// </summary>
    static void Spread(WorldChoice run, Random rng)
    {
        var (kind, variant) = run.Type;
        var lines = new List<string>();
        bool spread = true;
        for (int c = 0; c < PlanetSpec.Widths.Length; c++)
        {
            var (lo, hi) = PlanetSpec.AirThicknessRanges[c];
            float[] t = Enumerable.Range(0, 40).Select(_ => PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), kind, variant, PlanetSpec.Widths[c], airless: false).Air.Thickness).ToArray();
            bool inside = t.All(x => x >= lo && x <= hi), wide = t.Max() - t.Min() >= 0.6f * (hi - lo) && t.Distinct().Count() >= 30;
            spread &= inside && wide;
            lines.Add($"{PlanetSpec.Widths[c]} km {t.Min():F2} to {t.Max():F2} ({t.Distinct().Count()} values) in {lo:F2} to {hi:F2}");
        }
        Check(spread, $"forty worlds of each size roll their own air thickness, spread inside their size's range: {string.Join("; ", lines)}");
    }

    /// <summary>
    /// Air is read from the body's record, never from its terrain (T2.9): an ice world whose record has thin air at a normal
    /// thickness, staged with natural craters in its ground, has that air to every reader: the world's air and its oxygen, its
    /// creatures' conditions, its sky, its music.
    /// </summary>
    static void FromTheRecord(WorldChoice run, Random rng)
    {
        var (kind, variant) = run.Type;
        PlanetSpec rolled = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), Archetype.Ice, 0);
        PlanetSpec spec = rolled with { Modifiers = rolled.Modifiers | Modifier.Cratered, Air = new Planets.Gen.Air(AirKind.Thin, 1f) };
        var rules = new PlanetSurface.World.WorldRules(spec, GameData.Shared.Rules.Climate);
        WorldConditions living = WorldConditions.Of(spec);
        SkySystem sky = SkySystem.For(spec);
        GalHack.Music.DroneMood mood = MusicScenes.MoodOf(spec);
        Check(!spec.Airless && rules.Oxygen > 0 && rules.ThicknessAt(0, 1060) > 0.99 && !living.Vacuum && sky.Density >= Slice.Surface.SurfaceWeather.NoAir && mood != GalHack.Music.DroneMood.Airless,
            $"an ice world whose record has air, its ground cratered, has that air to every reader: airless {spec.Airless}, oxygen {rules.Oxygen:F0}%, thickness at sea level {rules.ThicknessAt(0, 1060):F2}, creatures' vacuum {living.Vacuum}, sky density {sky.Density:F2}, music {mood}");

        // The air thins with height over the world's own sea level, as its record stands it (staged 50 m up).
        PlanetSpec aired = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), kind, variant, airless: false);
        PlanetSpec high = aired with { Sea = aired.Sea with { Level = 50f } };
        var highRules = new PlanetSurface.World.WorldRules(high, GameData.Shared.Rules.Climate);
        double atSea = highRules.ThicknessAt(50, 1060);
        Check(Math.Abs(atSea - high.Air.Thickness) < 1e-4,
            $"a world whose record stands its sea 50 m up has its full air there: {atSea:F4} thick at 50 m against its {high.Air.Thickness:F4}");

        // The air only ever thins with height, so where it stops breathing freely is one height (the bunker's site search reads it, T1.13).
        string rises = null;
        for (int c = 0; c < PlanetSpec.Widths.Length && rises == null; c++)
            for (int i = 0; i < 40 && rises == null; i++)
            {
                PlanetSpec rolledAny = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), kind, variant, PlanetSpec.Widths[c], airless: false);
                PlanetSpec any = rolledAny with { Sea = rolledAny.Sea with { Level = (float)(rng.NextDouble() * 50) } };
                var anyRules = new PlanetSurface.World.WorldRules(any, GameData.Shared.Rules.Climate);
                double last = double.MaxValue;
                for (double h = any.Sea.Level - 100; h <= 1060 && rises == null; h += 0.25)
                {
                    double t = anyRules.ThicknessAt(h, 1060);
                    if (t > last) rises = $"a {any.WidthKm} km world {any.Air.Thickness:F2} thick, its sea {any.Sea.Level:F1} m up, is {t:F6} thick at {h:F2} m, over {last:F6} just under";
                    last = t;
                }
            }
        Check(rises == null, $"on forty fresh worlds of each size, their sea anywhere 0 to 50 m up, the air never thickens with height from 100 m under the sea to the ceiling{(rises == null ? "" : $": {rises}")}");
    }

    /// <summary>A fresh game on a world, played (the last one let go first), and the low spot near its start.</summary>
    IEnumerable<int> Play(WorldChoice world, string what)
    {
        if (_game != null)
        {
            _game.QueueFree();
            for (int i = 0; i < 5; i++) yield return 0;
        }
        GD.Print($"world: {world}: {what}");
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying(300)) yield return x;
        _low = LowSpot();
        Comfortable();
        GD.Print($"  (its air: {_game.Zone.Planet.Sky.Air}, {_game.Zone.Spec.Air.Thickness:F2} thick, {_game.Zone.Oxygen:F1}%; the low spot {_low.Y:F0} m up, {new Vector2(_low.X - _game.Start.X, _low.Z - _game.Start.Z).Length():F0} m from the start)");
    }

    /// <summary>The sleeper wakes breathing freely: out of the bunker and stood at its way out, the helmet open.</summary>
    IEnumerable<int> StepsOut(string world)
    {
        foreach (int x in StepOut()) yield return x;
        Check(!Sealed && Shortness == 0,
            $"on {world} the sleeper steps out of the bunker breathing freely, the helmet open: {Reading:F1}% at the way out, {_game.Bunker.Outside.Y:F0} m up (shortness {Shortness:F2})");
    }

    /// <summary>The helmet opened in the bunker's air, then out of the bunker and stood at its way out: in air that can't be breathed it seals itself.</summary>
    IEnumerable<int> StepOut()
    {
        if (Sealed) Suit.Sim.ToggleHelmet();
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Survivor.PlaceOutside((_game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>A fresh world of a start type with air (one of a type that can be airless rolled again until it has some), from the run's seed.</summary>
    static WorldChoice WithAir(string type, Random rng)
    {
        WorldChoice w;
        int tries = 0;
        do w = WorldChoice.Fresh(type, (ulong)rng.NextInt64(1, long.MaxValue));
        while (w.Place().Body.Spec.Airless && ++tries < 64);
        return w;
    }

    const int Dressed = 12;

    /// <summary>How many of a dozen people the world dresses, in any role, wear a respirator.</summary>
    int Masked(Random rng)
    {
        PeopleGenerator people = _game.Zone.Wildlife.Life.People;
        PersonRole[] roles = Enum.GetValues<PersonRole>();
        int masked = 0;
        for (int i = 0; i < Dressed; i++)
            if (people.Person((ulong)rng.NextInt64(), roles[rng.Next(roles.Length)], Occupancy.Friendly).Figure.Has("respirator")) masked++;
        return masked;
    }

    /// <summary>The sleeper over the low spot in the world's own air, the helmet open.</summary>
    IEnumerable<int> Ready()
    {
        foreach (int x in HeadAt(_low.Y + 3f, 8)) yield return x;
        if (Sealed) Suit.Sim.ToggleHelmet();
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    /// <summary>The air's temperature as the sleeper feels it, before the suit's insulation, °C.</summary>
    double Felt => Suit.Last.Exposure.Temperature;

    /// <summary>
    /// The climate pinned comfortable, 30 °C at sea level before the weather's and the day's swing and the height's lapse: the air's
    /// own checks feel no cold or heat.
    /// </summary>
    static void Comfortable()
    {
        PlanetSurface.World.ClimateRules climate = GameData.Shared.Rules.Climate;
        climate.ColdestC = climate.HottestC = 30;
    }

    /// <summary>Holds the sleeper's head at a height with the climate shifted so the air there is felt at a temperature (the weather's, the day's and the height's own changes allowed for).</summary>
    IEnumerable<int> FeltAt(float head, double c)
    {
        PlanetSurface.World.ClimateRules climate = GameData.Shared.Rules.Climate;
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (int x in HeadAt(head, 6)) yield return x;
            double off = c - Felt;
            climate.ColdestC += off;
            climate.HottestC += off;
        }
        foreach (int x in HeadAt(head, 6)) yield return x;
    }

    /// <summary>Holds the sleeper in the air over the low spot, their head at a height over sea level, for some ticks.</summary>
    IEnumerable<int> HeadAt(float height, int ticks = 12)
    {
        for (int i = 0; i < ticks; i++)
        {
            Hold(height);
            yield return 0;
        }
    }

    void Hold(float head) => _game.Survivor.PlaceOutside(new System.Numerics.Vector3(_low.X, head - Survivor.EyeHeight, _low.Z), glide: true);

    /// <summary>Carries the sleeper's head up from one height to another a step a tick, telling each tick the height it was held at.</summary>
    IEnumerable<int> Rise(float from, float to, float step, Action<float> each)
    {
        for (float h = from; h <= to; h += step)
        {
            Hold(h);
            yield return 0;
            each(h);
        }
    }

    /// <summary>Stamina won back in a second standing still, and spent in half a second's sprint, ticked straight through the suit's model where the sleeper is.</summary>
    (double Back, double Spent) Stamina()
    {
        SurvivalSim sim = Suit.Sim;
        Vitals v = sim.Player.Vitals;
        double was = v.Stamina;
        v.Stamina = 50;
        for (int i = 0; i < 60; i++) sim.Tick(1.0 / 60, new Activity(Pace.Idle));
        double back = v.Stamina - 50;
        v.Stamina = 60;
        for (int i = 0; i < 30; i++) sim.Tick(1.0 / 60, new Activity(Pace.Sprint));
        double spent = 60 - v.Stamina;
        v.Stamina = was;
        return (back, spent);
    }

    /// <summary>The lowest spot within 1.5 km of the start, sea or land (the sea's surface over water).</summary>
    Vector3 LowSpot()
    {
        Vector3 start = _game.Start, best = start;
        float lowest = float.MaxValue;
        for (float r = 0f; r <= 1500f; r += 50f)
        for (int i = 0; i < 24; i++)
        {
            float a = i * MathF.Tau / 24f;
            Vector3 g = _game.Zone.Grounds.NaturalAt(start.X + MathF.Cos(a) * r, start.Z + MathF.Sin(a) * r);
            float h = MathF.Max(g.Y, 0f);
            if (h < lowest)
            {
                lowest = h;
                best = g with { Y = h };
            }
        }
        return best;
    }
}
