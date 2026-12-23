using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Godot;
using SurvivalVitals.Model;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace SurvivalVitals;

/// <summary>
/// Headless test of survival. Run with:
///   godot --headless --path prototypes/survival-vitals res://tests/VitalsTest.tscn
/// Every check runs on the model, without a scene. Exits 0 if every check passes, 1 if any fails.
/// </summary>
public partial class VitalsTest : Node
{
    const double Dt = 1.0 / 60.0;

    public override void _Ready()
    {
        Section(DrainRates);
        Section(WarningsComeFirst);
        Section(ColdZone);
        Section(RadiationZone);
        Section(Oxygen);
        Section(Feeding);
        Section(NoLingeringConditions);
        Section(DeathAndWaking);
        Section(DamageIsNotCapped);
        Section(Determinism);
        Section(EarlyGameIsLightPressure);
        Finish();
    }

    // ---- Food, stamina and starving ------------------------------------------------------

    void DrainRates()
    {
        SurvivalData d = Fresh();
        VitalsRules r = d.Vitals;
        GearState gear = GearOf(d, Suit("light"));
        foreach (var (name, pace, mining, multiplier) in new[]
        {
            ("walking", Pace.Walk, false, r.Food.Pace.Walk),
            ("running", Pace.Run, false, r.Food.Pace.Run),
            ("sprinting", Pace.Sprint, false, r.Food.Pace.Sprint),
            ("mining", Pace.Idle, true, r.Food.Pace.Idle * r.Food.MiningMultiplier),
        })
        {
            var v = new Vitals(r, gear.OxygenCapacity) { Food = 400 };
            const double seconds = 8;
            for (int i = 0; i < seconds * 60; i++) v.Tick(Dt, new Activity(pace, mining), Exposure.Mild, gear);
            double lost = 400 - v.Food, expected = r.Food.DrainPerMinute / 60 * multiplier * seconds;
            Check(Math.Abs(lost - expected) < 1e-6,
                $"food drain {name}: {lost:F3} in {seconds} s, data says {expected:F3} ({multiplier}x of {r.Food.DrainPerMinute}/min)");
        }

        var winded = new Vitals(r, gear.OxygenCapacity);
        TickReport last = null;
        double healthBefore = winded.Health;
        double dry = r.Stamina.Max / r.Stamina.SprintDrainPerSecond;
        for (int i = 0; i < (dry + 1) * 60; i++) last = winded.Tick(Dt, new Activity(Pace.Sprint), Exposure.Mild, gear);
        Check(winded.Winded && last.Pace == Pace.Walk && winded.Health == healthBefore,
            $"sprinting stamina dry ({dry:F0} s) drops you to a walk and costs no health");

        var starving = new Vitals(r, gear.OxygenCapacity) { Food = 0, Health = 300 };
        for (int i = 0; i < 10 * 60; i++) starving.Tick(Dt, new Activity(Pace.Idle), Exposure.Mild, gear);
        double drained = 300 - starving.Health, data = r.Food.StarvingDamagePerSecond * 10;
        Check(Math.Abs(drained - data) < 1e-6, $"at zero food health drains {drained:F2} in 10 s (data says {data:F2})");

        double before = starving.Health;
        Check(starving.Heal(50) == 0 && starving.Health == before, "at zero food healing is blocked");
    }

    // ---- Every hazard flashes before it hurts --------------------------------------------

    void WarningsComeFirst()
    {
        SurvivalData d = Calm();
        VitalsRules r = d.Vitals;
        var planet = new Planet(d.Planet, 1);
        double min = r.MinimumWarningSeconds;
        GearState light = GearOf(d, Suit("light"));
        Loadout sealedSuit = Suit("light");
        sealedSuit.HelmetOn = true;
        GearState helmet = GearOf(d, sealedSuit);
        GearState noSuit = GearOf(d, new Loadout());
        Exposure At(string zone, double east) =>
            planet.Sample(new Pos(d.Planet.Zone(zone).Center.X + east, 0, d.Planet.Zone(zone).Center.Z), Moment);
        Exposure airless = At("airless-sinkhole", 0);

        var cases = new (string name, Vitals body, Exposure env, GearState gear, Alert flags)[]
        {
            ("food", new Vitals(r, light.OxygenCapacity) { Food = 0.17 * r.Food.Max }, Exposure.Mild, light, Alert.Food),
            ("suit oxygen", new Vitals(r, helmet.OxygenCapacity) { Oxygen = 150 }, airless, helmet, Alert.Oxygen | Alert.Breath),
            ("no suit in no air", new Vitals(r, 0), airless, noSuit, Alert.Breath),
            ("cold", new Vitals(r, light.OxygenCapacity), At("frozen-valley", 0), light, Alert.Cold),
            ("heat", new Vitals(r, light.OxygenCapacity), At("volcanic-vent", 6), light, Alert.Heat),
            ("radiation", new Vitals(r, light.OxygenCapacity), At("radiation-crater", 0), light, Alert.Radiation),
        };
        foreach (var (name, body, env, gear, flags) in cases)
        {
            var (warn, harm) = FirstWarnAndHarm(body, _ => env, gear, flags, 2000);
            Check(!double.IsNaN(harm) && warn < harm && harm - warn >= min,
                $"{name}: the visor flashes {harm - warn:F1} s before health drains (needs {min} s)");
        }

        // Lava: sprint straight at a pool from 30 m out. The flash comes with distance to spare.
        Zone vent = d.Planet.Zone("volcanic-vent");
        double sprint = r.Movement.SprintSpeed, startX = vent.Center.X + vent.LavaRadius + 30;
        Exposure Run(double t) => planet.Sample(new Pos(startX - sprint * t, 0, vent.Center.Z), Moment);
        var lavaBody = new Vitals(r, light.OxygenCapacity);
        var (lavaWarn, lavaHarm) = FirstWarnAndHarm(lavaBody, Run, light, Alert.Lava, 10);
        double warnedAt = Run(lavaWarn).LavaMetres;
        Check(!double.IsNaN(lavaHarm) && lavaWarn < lavaHarm && warnedAt >= r.Lava.WarnMetres - sprint * Dt,
            $"lava: the visor flashes {warnedAt:F1} m from the edge, {lavaHarm - lavaWarn:F1} s ahead even at a sprint");

        // Falls: the visor flashes once you fall faster than a safe landing, before you land.
        (double warned, double landedAfter, double lost) Drop(double height)
        {
            var body = new Vitals(r, light.OxygenCapacity);
            double h = height, speed = 0, t = 0, first = double.NaN;
            while (h > 0)
            {
                speed += r.Movement.Gravity * Dt;
                h -= speed * Dt;
                t += Dt;
                TickReport rep = body.Tick(Dt, new Activity(Pace.Idle, false, speed), Exposure.Mild, light);
                if (double.IsNaN(first) && (rep.Warnings & Alert.Fall) != 0) first = t;
            }
            return (first, t, body.Land(speed, light.Mods));
        }
        var (fallWarn, fallLand, fallLost) = Drop(25);
        Check(!double.IsNaN(fallWarn) && fallWarn < fallLand && fallLost > 0,
            $"a 25 m fall flashes {fallLand - fallWarn:F1} s before the landing that costs {fallLost:F0} health");
        var (hopWarn, _, hopLost) = Drop(4);
        Check(double.IsNaN(hopWarn) && hopLost == 0, "a 4 m drop neither flashes nor hurts");
    }

    // ---- Cold, radiation, oxygen ---------------------------------------------------------

    void ColdZone()
    {
        SurvivalData d = Calm();
        VitalsRules r = d.Vitals;
        TemperatureRules t = r.Temperature;
        var planet = new Planet(d.Planet, 1);
        GearState light = GearOf(d, Suit("light"));
        GearState insulated = GearOf(d, Suit("light", "insulation"));
        Pos valley = d.Planet.Zone("frozen-valley").Center;
        Exposure cold = planet.Sample(valley, Moment);

        var body = new Vitals(r, light.OxygenCapacity);
        bool harmedInBand = false;
        double firstHarm = double.NaN;
        for (double s = 0; s < 120; s += Dt)
        {
            TickReport rep = body.Tick(Dt, new Activity(Pace.Walk), cold, light);
            if (rep.Damage <= 0) continue;
            if (body.BodyTemperature >= t.ComfortBand.Low) harmedInBand = true;
            if (double.IsNaN(firstHarm)) firstHarm = s;
        }
        Check(!harmedInBand && !double.IsNaN(firstHarm),
            $"the valley ({cold.Temperature:F0} °C) harms a light suit only once body temperature leaves the {t.ComfortBand.Low}-{t.ComfortBand.High} °C band, {firstHarm:F0} s in");

        Exposure open = planet.Sample(d.Planet.Start.Position, Moment);
        double before = body.Health;
        TickReport outside = body.Tick(Dt, new Activity(Pace.Walk), open, light);
        Check(outside.Damage == 0 && outside.Harm == Alert.None && body.Health == before,
            $"leaving the valley stops harm on the next tick (body still {body.BodyTemperature:F1} °C, recovering)");

        var warm = new Vitals(r, insulated.OxygenCapacity);
        double lost = 0;
        for (int i = 0; i < 300 * 60; i++) lost += warm.Tick(Dt, new Activity(Pace.Walk), cold, insulated).Damage;
        Check(lost == 0,
            $"an insulation booster makes the valley harmless ({cold.Temperature:F0} °C; body settles at {warm.BodyTemperature:F1} °C)");
    }

    void RadiationZone()
    {
        SurvivalData d = Calm();
        VitalsRules r = d.Vitals;
        var planet = new Planet(d.Planet, 1);
        Exposure crater = planet.Sample(d.Planet.Zone("radiation-crater").Center, 0);
        GearState light = GearOf(d, Suit("light"));
        GearState shielded = GearOf(d, Suit("light", "radiation"));

        double Lost(GearState gear, Exposure env)
        {
            var body = new Vitals(r, gear.OxygenCapacity);
            for (int i = 0; i < 60 * 60; i++) body.Tick(Dt, new Activity(Pace.Idle), env, gear);
            return r.Health.Max - body.Health;
        }
        double bare = Lost(light, crater), boosted = Lost(shielded, crater);
        Check(bare > 0, $"the crater's {crater.Radiation:F0} RAD drains a light suit: -{bare:F0} health in 60 s");
        Check(boosted < bare * 0.5, $"a radiation booster cuts that to -{boosted:F0}");

        Exposure belowLine = Exposure.Mild with { Radiation = (r.Radiation.DamageAbove - 0.3) / (1 - light.Mods.RadiationShielding) };
        Check(Lost(light, belowLine) == 0, $"just under {r.Radiation.DamageAbove} RAD the visor flashes but health holds");
    }

    void Oxygen()
    {
        SurvivalData d = Calm();
        VitalsRules r = d.Vitals;
        OxygenRules o = r.Oxygen;
        var planet = new Planet(d.Planet, 1);
        Pos sink = d.Planet.Zone("airless-sinkhole").Center;
        Loadout sealedSuit = Suit("light");
        sealedSuit.HelmetOn = true;
        GearState helmet = GearOf(d, sealedSuit), open = GearOf(d, Suit("light"));

        double Used(GearState gear, Exposure env, double seconds)
        {
            var body = new Vitals(r, gear.OxygenCapacity);
            for (int i = 0; i < seconds * 60; i++) body.Tick(Dt, new Activity(Pace.Walk), env, gear);
            return gear.OxygenCapacity - body.Oxygen;
        }
        Exposure vacuum = planet.Sample(sink, 0);
        double used = Used(helmet, vacuum, 10);
        Check(vacuum.OxygenPercent == 0 && Math.Abs(used - o.DrainPerSecond * 10) < 1e-6,
            $"helmet on in the sinkhole's no air: -{used:F2} suit oxygen in 10 s (data says {o.DrainPerSecond * 10:F2})");
        double thinPercent = (o.BreathablePercent + o.FloorPercent) / 2, thin = Used(helmet, Exposure.Mild with { OxygenPercent = thinPercent }, 10);
        Check(Math.Abs(thin - used / 2) < 1e-6, $"thin air at {thinPercent}%, halfway to the floor, drains half as fast as none (-{thin:F2})");
        Exposure field = planet.Sample(d.Planet.Start.Position, 0);
        Check(Used(open, field, 10) == 0 && Used(helmet, field, 10) == 0, "breathable open air costs no suit oxygen, helmet on or off");

        void Refills(Planet where, Pos at, VolumeKind kind, string name)
        {
            Exposure inside = where.Sample(at, 0);
            var body = new Vitals(r, helmet.OxygenCapacity) { Oxygen = 10 };
            double highest = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                body.Tick(Dt, new Activity(Pace.Idle), inside, helmet);
                highest = Math.Max(highest, body.Oxygen);
            }
            Check(inside.Volume == kind && body.Oxygen == helmet.OxygenCapacity && highest <= helmet.OxygenCapacity,
                $"suit oxygen refills to exactly {helmet.OxygenCapacity:F0} in a {name}, never more");
        }
        Volume shelter = d.Planet.Volumes.First();
        Refills(planet, new Pos((shelter.Min.X + shelter.Max.X) / 2, 0.1, (shelter.Min.Z + shelter.Max.Z) / 2), VolumeKind.Room, "breathable room");
        d.Planet.Volumes.Add(new Volume
        {
            Id = "lander", Name = "Lander cockpit", Kind = VolumeKind.Cockpit, Temperature = 20,
            Min = new Pos(sink.X - 2, -20, sink.Z - 2), Max = new Pos(sink.X + 2, 20, sink.Z + 2),
        });
        Refills(new Planet(d.Planet, 1), sink, VolumeKind.Cockpit, "cockpit parked in the airless sinkhole");

        // By the quality of the air, a room's or the world's alike (owner, 22 Dec): the same tank, half full, 2 s in each.
        double Gains(Exposure air, GearState gear)
        {
            var body = new Vitals(r, gear.OxygenCapacity) { Oxygen = gear.OxygenCapacity / 2 };
            for (int i = 0; i < 120; i++) body.Tick(Dt, new Activity(Pace.Idle), air, gear);
            return (body.Oxygen - gear.OxygenCapacity / 2) / 2;
        }
        double full = o.RefillPerSecond, half = (o.BreathablePercent + o.FullPercent) / 2;
        Exposure outdoors = Exposure.Mild with { OxygenPercent = o.FullPercent }, indoors = outdoors with { Volume = VolumeKind.Room };
        foreach (var (gear, on) in new[] { (open, "off"), (helmet, "on") })
        {
            double[] gains = { Gains(indoors, gear), Gains(outdoors, gear), Gains(outdoors with { OxygenPercent = 30 }, gear), Gains(outdoors with { OxygenPercent = half }, gear),
                Gains(indoors with { OxygenPercent = half }, gear), Gains(outdoors with { OxygenPercent = o.BreathablePercent + 0.1 }, gear) };
            Check(Math.Abs(gains[0] - full) < 1e-6 && Math.Abs(gains[1] - full) < 1e-6 && Math.Abs(gains[2] - full) < 1e-6 && Math.Abs(gains[3] - full / 2) < 1e-6 && Math.Abs(gains[4] - full / 2) < 1e-6 && gains[5] > 0 && gains[5] < full / 20,
                $"helmet {on}, the suit's air refills by the quality of the air around it, indoors and out alike: {string.Join(", ", gains.Select(g => $"{g:F1}"))} a second in a full room, full air outdoors, richer still, halfway down outdoors and in a room, and just breathed freely");
        }
        Check(Gains(outdoors with { OxygenPercent = o.BreathablePercent }, helmet) == 0 && Gains(outdoors with { OxygenPercent = thinPercent }, helmet) < 0 && Gains(outdoors with { Toxic = true }, helmet) < 0
              && Gains(outdoors with { Temperature = r.Temperature.AmbientComfort.High + 10 }, helmet) < 0 && Gains(outdoors with { OxygenPercent = thinPercent }, open) == 0,
            "air that isn't breathed freely never refills the suit: thin, toxic or too hot, it is spent with the helmet sealed");

        var sim = new SurvivalSim(Fresh(), 1);
        Vitals v = sim.Player.Vitals;
        double cap = sim.OxygenCapacity;
        sim.Player.Position = sink;
        sim.Player.Gear.HelmetOn = false;
        sim.Tick(Dt, new Activity(Pace.Walk));
        Check(sim.Player.Gear.HelmetOn && sim.Events.Any(e => e.StartsWith("HELMET SEALED")),
            "walking into no air seals the helmet by itself");
        bool notYet = sim.WantsAir;
        v.Oxygen = 50;
        sim.Tick(Dt, new Activity(Pace.Walk));
        bool wants = sim.WantsAir;
        sim.Breathe(cap);
        Check(!notYet && wants && v.Oxygen == cap, $"low suit oxygen in no air asks for air to be plugged in, and air plugged in tops it up to {cap:F0}, never more");
    }

    // ---- Replicators and food ------------------------------------------------------------

    /// <summary>A store of biomass, standing in for the game's pack.</summary>
    sealed class Larder : ILarder
    {
        public int Biomass { get; set; }
        public int Count(string item) => item == Replicator.Biomass ? Biomass : 0;
        public void Take(string item, int count) => Biomass -= item == Replicator.Biomass && count <= Biomass ? count : throw new InvalidOperationException($"{count} {item} taken of {Biomass} biomass");
        public string Name(string item) => item;
    }

    /// <summary>A replicator's energy, standing in for the fuel in the game's device.</summary>
    sealed class Tank : IEnergySource
    {
        public double Available { get; set; }
        public void Draw(double amount) => Available = Math.Max(0, Available - amount);
    }

    static Replicator Portable(SurvivalData d, double energy) => new() { Tier = d.Food.Portable, Energy = new Tank { Available = energy } };

    void Feeding()
    {
        SurvivalData d = Fresh();
        double max = d.Vitals.Food.Max;
        var sim = new SurvivalSim(d, 1);
        Replicator t1 = Portable(d, 1500);
        var larder = new Larder();
        Vitals v = sim.Player.Vitals;

        (int biomass, double energy) Feed(double hunger)
        {
            v.Food = max - hunger;
            larder.Biomass = 200;
            double fuel = t1.Energy.Available;
            sim.Feed(t1, larder);
            return (200 - larder.Biomass, fuel - t1.Energy.Available);
        }
        var small = Feed(100);
        bool full = v.Food == max;
        var big = Feed(300);
        Check(full && v.Food == max && small.biomass > 0 && big.biomass == 3 * small.biomass && Math.Abs(big.energy - 3 * small.energy) < 1e-9,
            $"feeding to full costs in proportion to hunger: 100 food = {small.biomass} biomass + {small.energy:F0} energy, 300 = {big.biomass} biomass + {big.energy:F0}");

        var quotes = d.Food.Replicators.OrderBy(t => t.Tier).Select(t => (t, q: new Replicator { Tier = t }.Quote(300))).ToList();
        bool better = quotes.Zip(quotes.Skip(1), (a, b) => b.q.Biomass < a.q.Biomass && b.q.Energy < a.q.Energy).All(x => x);
        Check(better, "higher tiers are more efficient: 300 food costs " +
            string.Join(", ", quotes.Select(x => $"T{x.t.Tier} {x.q.Biomass:F1} biomass / {x.q.Energy:F0} energy")));

        v.Food = max - 300;
        larder.Biomass = 4;
        sim.Feed(t1, larder);
        double expected = max - 300 + 4 * t1.Tier.NourishmentPerBiomass;
        Check(Math.Abs(v.Food - expected) < 1e-9 && larder.Biomass == 0, $"short of biomass it feeds as far as they go ({v.Food:F0} of {max:F0})");

        Replicator dry = Portable(d, 0);
        v.Food = max - 300;
        larder.Biomass = 100;
        Outcome none = sim.Feed(dry, larder);
        Check(!none.Ok && v.Food == max - 300 && larder.Biomass == 100, $"with no fuel it feeds nothing and takes nothing: \"{none.Message}\"");
    }

    // ---- Nothing lingers -----------------------------------------------------------------

    void NoLingeringConditions()
    {
        // The banned words are stored backwards, so this file never contains them itself.
        string[] banned = new[] { "tnemlia", "rujni", "rutcarf", "dnuow", "deelb", "nrub", "nosiop", "nixot", "tisarap",
                                        "tcefni", "saesid", "ssenlli", "ssenkcis", "suriv", "aesuan" }
            .Select(w => new string(w.Reverse().ToArray())).ToArray();

        string root = ProjectSettings.GlobalizePath("res://");
        var hits = new List<string>();
        int files = 0;
        foreach (string dir in new[] { "src", "tests", "data" })
            foreach (string path in Directory.EnumerateFiles(Path.Combine(root, dir), "*.*", SearchOption.AllDirectories)
                         .Where(p => p.EndsWith(".cs") || p.EndsWith(".json") || p.EndsWith(".tscn")))
            {
                files++;
                string text = File.ReadAllText(path).ToLowerInvariant();
                hits.AddRange(banned.Where(text.Contains).Select(w => $"{Path.GetFileName(path)}: {w}"));
            }

        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Namespace?.StartsWith("SurvivalVitals") == true))
        {
            var names = new List<string> { type.Name };
            names.AddRange(type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name));
            if (type.IsEnum) names.AddRange(Enum.GetNames(type));
            hits.AddRange(names.SelectMany(n => banned.Where(n.ToLowerInvariant().Contains).Select(w => $"{type.Name}.{n}: {w}")));
        }
        Check(files > 10 && hits.Count == 0,
            hits.Count == 0 ? $"no lingering conditions anywhere: {files} code and data files and every type, member and enum value are free of {banned.Length} banned words"
                            : "banned words found: " + string.Join(", ", hits.Distinct()));
        string[] kinds = Enum.GetNames(typeof(DamageKind));
        string[] allowed = { "Hit", "Fall", "Starvation", "Suffocation", "Cold", "Heat", "Radiation", "Lava", "Debug" };
        Check(kinds.All(allowed.Contains), "harm is only health loss, from: " + string.Join(", ", kinds));
    }

    // ---- Death and waking ----------------------------------------------------------------

    void DeathAndWaking()
    {
        SurvivalData d = Fresh();
        VitalsRules r = d.Vitals;
        var sim = new SurvivalSim(d, 3);
        sim.Player.Vitals.Food = 0;
        sim.Player.Position = d.Planet.Zone("radiation-crater").Center;
        sim.Kill();
        bool dead = sim.Player.Dead && sim.Player.DeathPosition == d.Planet.Zone("radiation-crater").Center && sim.Events.Last() == "SELF-DESTRUCT (K)";
        sim.Revive();
        Vitals v = sim.Player.Vitals;
        Check(dead && !sim.Player.Dead && v.Health == r.Health.Max && v.Food >= r.Death.RespawnFoodFloor * r.Food.Max
              && Math.Abs(sim.Player.Gear.Suit.Durability - (1 - r.Death.ArmorDurabilityLoss)) < 1e-12,
            $"dead where they fell, then awake at full health, food {v.Food:F0}, armor at {sim.Player.Gear.Suit.Durability:P0}");
    }

    void DamageIsNotCapped()
    {
        SurvivalData d = Fresh();
        VitalsRules r = d.Vitals;
        var body = new Vitals(r, 0);
        double lost = body.Damage(r.Health.Max * 0.9, DamageKind.Hit, new Modifiers());
        Check(lost == r.Health.Max * 0.9, $"vitals don't cap a hit ({lost:F0} of {r.Health.Max:F0}); fairness lives in combat code");
        var armored = new Vitals(r, 0);
        double softened = armored.Damage(100, DamageKind.Hit, GearOf(d, Suit("heavy", "armor")).Mods);
        Check(Math.Abs(softened - 58) < 1e-9, $"armor softens hits: a heavy suit and armor booster take 100 down to {softened:F0}");
    }

    // ---- Determinism ---------------------------------------------------------------------

    void Determinism()
    {
        string a = Scenario(42), b = Scenario(42), c = Scenario(7);
        Check(a == b, $"the same seed and the same inputs give exactly the same result ({a.Length:N0} characters of trace, bit for bit)");
        Check(a != c, "a different seed gives different weather, and so a different result");
    }

    /// <summary>
    /// A scripted 25-minute outing: mine, feed, cross the valley, crater and sinkhole, fall, die,
    /// respawn. Returns every vital every 10 s plus the final state, as exact numbers.
    /// </summary>
    static string Scenario(int seed)
    {
        var trace = new System.Text.StringBuilder();
        SurvivalData d = DataFiles.Load();
        var sim = new SurvivalSim(d, seed);
        Pos start = d.Planet.Start.Position, valley = d.Planet.Zone("frozen-valley").Center;
        Pos crater = d.Planet.Zone("radiation-crater").Center, sink = d.Planet.Zone("airless-sinkhole").Center;
        Replicator t1 = Portable(d, 1500);
        var larder = new Larder { Biomass = 12 };
        var legs = new (double seconds, Pos to, Pace pace, bool mining)[]
        {
            (30, start, Pace.Idle, true),
            (20, start, Pace.Walk, false),
            (70, valley, Pace.Run, false),
            (120, valley, Pace.Walk, false),
            (60, crater, Pace.Sprint, false),
            (60, crater, Pace.Idle, false),
            (90, sink, Pace.Run, false),
            (200, sink, Pace.Walk, false),
            (300, start, Pace.Walk, false),
            (600, start, Pace.Idle, false),
        };
        Pos from = sim.Player.Position;
        int tick = 0, leg = 0;
        foreach (var (seconds, to, pace, mining) in legs)
        {
            int steps = (int)(seconds * 60);
            for (int i = 1; i <= steps; i++, tick++)
            {
                double f = (double)i / steps;
                sim.Player.Position = new Pos(from.X + (to.X - from.X) * f, 0, from.Z + (to.Z - from.Z) * f);
                sim.Tick(Dt, new Activity(pace, mining));
                if (tick % 600 == 0)
                {
                    Vitals v = sim.Player.Vitals;
                    trace.Append(FormattableString.Invariant($"{v.Health:R},{v.Food:R},{v.Stamina:R},{v.Oxygen:R},{v.BodyTemperature:R},{v.Radiation:R};"));
                }
                if (sim.Player.Dead) sim.Revive();
            }
            from = to;
            switch (leg++)
            {
                case 0:
                    sim.Feed(t1, larder);
                    break;
                case 5:
                    sim.Land(16);
                    break;
            }
        }
        return trace.Append(sim.Digest()).Append(FormattableString.Invariant($" biomass={larder.Biomass} energy={t1.Energy.Available:R}")).ToString();
    }

    // ---- Tuning: the condensed early game ------------------------------------------------

    /// <summary>
    /// 90 minutes of an experienced player's climb to a first vessel: every minute 24 s walking,
    /// 18 s running, 6 s sprinting and 12 s mining, over days, nights and weather. They eat only
    /// when the visor flashes, by feeding to full at the survival replicator they carry.
    /// </summary>
    void EarlyGameIsLightPressure()
    {
        SurvivalData d = Fresh();
        var sim = new SurvivalSim(d, 5);
        sim.Player.Position = d.Planet.Start.Position;
        const double fuel0 = 1500;
        Replicator t1 = Portable(d, fuel0);
        var larder = new Larder();
        const double step = 0.1;
        int feeds = 0;
        int biomassUsed = 0;
        double fuelUsed = 0, lost = 0;
        var minute = new (double seconds, Pace pace, bool mining)[] { (24, Pace.Walk, false), (18, Pace.Run, false), (6, Pace.Sprint, false), (12, Pace.Idle, true) };
        for (int m = 0; m < 90; m++)
            foreach (var (seconds, pace, mining) in minute)
                for (int i = 0; i < seconds / step; i++)
                {
                    lost += sim.Tick(step, new Activity(pace, mining)).Damage;
                    if ((sim.Last.Warnings & Alert.Food) == 0) continue;
                    larder.Biomass = 200;
                    double fuel = t1.Energy.Available;
                    sim.Feed(t1, larder);
                    biomassUsed += 200 - larder.Biomass;
                    fuelUsed += fuel - t1.Energy.Available;
                    feeds++;
                }
        Check(feeds <= 2 && lost == 0 && fuelUsed < fuel0 / 4,
            $"90 min of mixed activity: fed {feeds} times ({biomassUsed} biomass; {fuelUsed:F0} energy, {fuelUsed / t1.Tier.EnergyPerFuelUnit:F1} units of fuel), never harmed");
    }

    void Finish()
    {
        GD.Print(Checks.Failures == 0 ? "ALL PASSED" : $"{Checks.Failures} CHECK(S) FAILED");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    // ---- Helpers -------------------------------------------------------------------------

    static SurvivalData Fresh() => DataFiles.Load();

    /// <summary>Real data with the weather held clear, so a check never depends on a cold snap.</summary>
    static SurvivalData Calm()
    {
        SurvivalData d = DataFiles.Load();
        d.Planet.Weather.Kinds = new List<WeatherKind> { new() { Name = "Clear", Weight = 1 } };
        return d;
    }

    static Loadout Suit(string kind, params string[] boosters)
    {
        var loadout = new Loadout { Suit = new SuitItem { Kind = kind } };
        loadout.Boosters.AddRange(boosters);
        return loadout;
    }

    static GearState GearOf(SurvivalData d, Loadout l) =>
        new(l.HasSuit, l.HelmetOn, l.OxygenCapacity(d.Armor, d.Vitals.Oxygen), l.Total(d.Armor));

    /// <summary>The moment the hazards are read at: the patch has no clock-hour day, only its weather by the clock.</summary>
    const double Moment = 0;

    /// <summary>Runs a hazard until it costs health: when did these flags first flash, and first hurt?</summary>
    static (double warn, double harm) FirstWarnAndHarm(Vitals body, Func<double, Exposure> env, GearState gear, Alert flags, double maxSeconds)
    {
        double warn = double.NaN;
        for (int i = 0; i * Dt < maxSeconds; i++)
        {
            double t = i * Dt;
            TickReport rep = body.Tick(Dt, new Activity(Pace.Walk), env(t), gear);
            if (double.IsNaN(warn) && (rep.Warnings & flags) != 0) warn = t;
            if (rep.Damage > 0 && (rep.Harm & flags) != 0) return (warn, t);
        }
        return (warn, double.NaN);
    }

    void Section(Action body)
    {
        GD.Print($"-- {body.Method.Name}");
        try { body(); }
        catch (Exception e) { Fail($"{body.Method.Name} threw {e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
    }


}
