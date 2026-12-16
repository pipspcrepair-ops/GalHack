using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The charge moving in play (T4.11, owner, 16 Dec: "if you're in battle and you have shields going and guns blasting, you want to feel
/// the cap management"), each against the second review's figures (research/power-balance-review-2.md): how long a full bank lasts with
/// everything on, what letting go of the trigger or the shield gives back, a craft at empty that stays up, and whether equal fights end.
/// </summary>
public partial class PowerTest
{
    /// <summary>The fire a shield takes in a fight between equals, hit points a second: four gatlings, a third of them on it, half the time.</summary>
    const double SteadyFire = 620;

    /// <summary>Two equal fighters on the power model alone, in passes of 10 s of fire and 8 s of turning, each easing off its push under a third of charge; how long until one is lost, and until a shield broke.</summary>
    (double Ends, double Fried) Duel(GameData data, string capacitor, int capacitors, string generator, int generators, Random rng)
    {
        const double Limit = 420, Step = 1.0 / 60, Hull = 25000, Push = 1800, Share = 0.35;
        var gun = data.Mounts.OfItem("gun-gatling");
        BlockType jet = data.Catalogue.Type("thruster-t1");
        const int Jets = 10, Guns = 4;
        // Its power gear along a keel of plates, each a few cells from the next.
        var gear = new[] { "container-t1", "shield-t1" }.Concat(Enumerable.Repeat(capacitor, capacitors)).Concat(Enumerable.Repeat(generator, generators)).Concat(Enumerable.Repeat("thruster-t1", Jets)).ToList();
        string[] blocks = gear.Select((id, i) => $"{1 + 6 * i} 1 0 {id}").Prepend($"1..{6 * gear.Count + 4} 0 0 iron-plated").ToArray();
        double mass = 80 + capacitors * data.Catalogue.Type(capacitor).Mass + generators * data.Catalogue.Type(generator).Mass;
        double lift = mass * StructureStats.G / (Jets * jet.Thrust), gyros = -0.5 * data.Catalogue.Type("gyro-t1").Power;
        var side = Enumerable.Range(0, 2).Select(_ =>
        {
            Structure s = Build(data, blocks);
            var store = new SharedStorage(data.Items, "Duel", BuildingBridge.StorageCapacity(s));
            store.Add("energy-cell", 400);
            store.Add("fold-crystal", 100);
            var p = new StructurePower(data.Power, s, store);
            p.ChargeMJ = p.CapacityMJ; // STAGING: charged, its shield standing
            p.ShieldHp = data.Power.Shields["shield-t1"].Hp;
            return p;
        }).ToArray();
        double[] hull = { Hull, Hull }, due = { 0, 0 };
        double fried = double.PositiveInfinity;
        for (double t = 0; t < Limit; t += Step)
        {
            bool pass = t % 18 < 10;
            var hits = new int[2];
            for (int i = 0; i < 2; i++)
            {
                StructurePower p = side[i];
                bool ease = p.ChargeMJ < p.CapacityMJ / 3;
                if (pass)
                    for (due[i] = Math.Min(Guns, due[i] + Guns * Step / gun.SecondsPerShot); due[i] >= 1 && p.Pay(gun.Energy); due[i]--)
                        if (rng.NextDouble() < Share) hits[1 - i]++;
                p.AddLoad(gyros);
                p.Tick(Step, true, false, (st, c, b) => st switch
                {
                    PowerState.Lifting => lift,
                    PowerState.Throttle => ease ? 0 : 0.6 * Push / (Jets * jet.Thrust),
                    PowerState.Up => p.ShieldUp && !p.ShieldRecharging ? 1 : 0,
                    PowerState.Recharging => p.ShieldRecharging ? 1 : 0,
                    _ => 0,
                });
            }
            for (int i = 0; i < 2; i++)
                for (; hits[i] > 0; hits[i]--)
                {
                    bool up = side[i].ShieldUp;
                    hull[i] -= side[i].Absorb(gun.Damage);
                    if (up && !side[i].ShieldUp) fried = Math.Min(fried, t);
                }
            if (hull.Min() <= 0) return (t, fried);
        }
        return (double.PositiveInfinity, fried);
    }

    void Duels(GameData data)
    {
        GD.Print("-- equal fighters: does it end --");
        var rng = new Random();
        foreach (var (name, cap, caps, gen, gens, predicted) in new[] { ("T1 power", "capacitor-t1", 3, "generator-t1", 2, 112.0), ("T2 power", "capacitor-t2", 1, "generator-t2", 1, 59.0) })
        {
            var runs = Enumerable.Range(0, 7).Select(_ => Duel(data, cap, caps, gen, gens, rng)).OrderBy(r => r.Ends).ToList();
            Check(double.IsFinite(runs[^1].Ends) && runs[3].Ends is > 30 and < 180,
                $"{name}, {caps} {cap} and {gens} {gen}: seven fights end in {runs[0].Ends:F0} to {runs[^1].Ends:F0} s, middle {runs[3].Ends:F0} (the review's {predicted:F0}); a shield breaks at {runs[3].Fried:F0} s");
        }
    }

    /// <summary>Full push, the way it goes turned about every two seconds so it never comes to its top speed, and its nose swung all the while.</summary>
    void Push(int tick, bool on)
    {
        Controls c = _game.Controls;
        bool ahead = tick / 120 % 2 == 0;
        c.Hold(Key.W, on && ahead);
        c.Hold(Key.S, on && !ahead);
        c.Hold(Key.Q, on);
    }

    static double Gauge(Vessel v) => 100 * (Slice.Ui.StructureReadout.Of(v).CapCharge ?? 0);

    /// <summary>The first flyer: its draw holding itself up, and how long a full bank lasts with everything on.</summary>
    IEnumerable<int> FirstFlyer(GameData data)
    {
        GD.Print("-- the Skiff with everything on --");
        AirCells.Give(_game); // (a world with no air: these two scenes take some minutes)
        Vessel v = null;
        foreach (int x in Aloft(data.Blueprint("starter.gbp"), 60f, got => v = got)) yield return x;
        float g = _game.Zone.Physics.Zone.Strength;
        double hover = 0;
        foreach (int x in Average(v, 60, d => hover = d)) yield return x;
        StructureStats st = StructureStats.Compute(v.Structure);
        double share = hover / v.Power.GeneratorMW, predicted = 0.42 * g / StructureStats.G;
        Check(Math.Abs(share - predicted) < 0.15 * predicted + 0.02, $"{v.Name}, {st.Mass:F1} t at {g:F1} m/s²: hovers on {share:P0} of its generator ({hover:F2} of {v.Power.GeneratorMW:F1} MW; the review's 42% at 1 g comes to {predicted:P0} here)");
        // All out as the review has it, climbing, pushing, sliding and turning at once: three seconds, before it comes to its speeds and its
        // jets ease off. Then as a pilot might push it, to and fro and turning.
        Controls c = _game.Controls;
        double most = 0;
        Full(v);
        foreach (Key k in new[] { Key.W, Key.D, Key.Space, Key.Q }) c.Hold(k);
        for (int i = 0; i < 180; i++)
        {
            yield return 0;
            most = Math.Max(most, v.Power.DrawMW);
        }
        c.ReleaseAll();
        foreach (int x in _drive.Wait(300)) yield return x;
        Full(v);
        for (int i = 0; i < 60 * 30; i++)
        {
            Push(i, true);
            yield return 0;
        }
        double after = Gauge(v);
        Push(0, false);
        if (_game.InOrbit || Height(v) < 20f) throw new InvalidOperationException($"setup: the {v.Name} is {Height(v):F0} m up, {(_game.InOrbit ? "in orbit" : "over the ground")}");
        double all = v.Power.CapacityMJ / (most - v.Power.GeneratorMW);
        Check(Math.Abs(all - 17) < 3 && after < 95, $"climbing, pushing, sliding and turning it asks {most:F2} MW of {v.Power.GeneratorMW:F1} made: at that its full {v.Power.CapacityMJ:F0} MJ last {all:F1} s (the review's 17 s); only pushed to and fro and turned, it is at {after:F0}% after 30 s");

        // Holding itself up on its bank alone, here and with half as much gravity again.
        foreach (ItemDef f in data.Power.Fuels) v.Storage.Remove(f.Id, v.Storage.Count(f.Id));
        v.Body.Rotation = N.Quaternion.Identity; // STAGING: level again, its roll left it lying on its one side jet
        v.Body.Velocity = v.Body.AngularVelocity = N.Vector3.Zero;
        double[] gone = new double[2];
        for (int heavy = 0; heavy < 2; heavy++)
        {
            _game.Zone.Physics.Zone.Strength = heavy == 0 ? g : 1.5f * g; // STAGING: the heavier world
            Full(v);
            v.Power.BurningUnits = 0;
            foreach (int x in _drive.Wait(120)) yield return x; // settled
            double before = v.Power.ChargeMJ;
            foreach (int x in _drive.Wait(300)) yield return x;
            gone[heavy] = before - v.Power.ChargeMJ;
        }
        _game.Zone.Physics.Zone.Strength = g;
        Check(gone[1] > gone[0] * 1.3, $"hovering with no fuel it drains faster on a heavier world: {v.Power.CapacityMJ / gone[0] * 5:F0} s of bank at {g:F1} m/s², {v.Power.CapacityMJ / gone[1] * 5:F0} s at {1.5f * g:F1} (the review's 49 s at 1 g)");
        Leave(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>The Dart with the review's fighter's power gear: three T1 capacitors, two T1 generators, a Shield T1.</summary>
    static Structure Fighter(GameData data)
    {
        Structure s = data.Blueprint("dart.gbp");
        foreach (Int3 p in s.Blocks().Where(b => s.TypeOf(b.block).Function == "capacitor").Select(b => b.pos).ToList()) s.Clear(p);
        while (s.Blocks().Count(b => s.TypeOf(b.block).Function == "generator") > 2) s.Clear(s.Blocks().Last(b => s.TypeOf(b.block).Function == "generator").pos);
        Fit(s, "shield-t1");
        for (int i = 0; i < 3; i++) Fit(s, "capacitor-t1");
        return s;
    }

    IEnumerable<int> Fight(GameData data)
    {
        GD.Print("-- a fighter under fire --");
        Vessel v = null;
        Structure s = Fighter(data);
        s.GravityOn = true;
        foreach (int x in Aloft(s, 80f, got => v = got)) yield return x;
        s = v.Structure;
        v.Storage.Add("belt-12mm", 60);
        StructurePower p = v.Power;
        float g = _game.Zone.Physics.Zone.Strength;
        StructureStats st = StructureStats.Compute(s);
        Int3 hull = s.Blocks().First(b => s.TypeOf(b.block).IsArmor).pos;
        foreach (BarSlot f in v.Bar.Arranged().Where(f => f?.Act == BarAct.Select)) v.Bar.Picked.Add(f.Key);
        int beat = 0;

        // One tick of it: the fire it takes, its trigger, its push.
        void Beat(bool guns, bool push)
        {
            if (beat % 6 == 0) v.Hits.Shot(hull, v.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, hull)).ToNumerics(), N.Vector3.UnitY, (float)(SteadyFire / 10), DamageType.Kinetic);
            _game.Controls.Primary = guns;
            _game.Controls.PrimaryPressed = guns && beat == 0;
            Push(beat, push);
            beat++;
        }

        GD.Print($"    {v.Name}: {st.Mass:F1} t at {g:F1} m/s², {p.CapacityMJ:F0} MJ, {p.GeneratorMW:F1} MW of generators, {st.AtOnceMW(CoreMode.Flight, g):F1} MW at once, its guns {st.GunLoad:F1}");
        int t = 0;
        for (; t < 60 * 60 && p.ChargeMJ > 0.01 * p.CapacityMJ; t++)
        {
            Beat(true, true);
            yield return 0;
            if (t % 60 == 59) GD.Print($"    {(t + 1) / 60,3} s: {Gauge(v):F0}%, shield {p.ShieldHp:F0}, {p.DrawMW:F1} MW besides its guns");
        }
        Check(t < 60 * 25, $"under steady fire, guns held and pushing, a full bank lasts {t / 60.0:F1} s (the review's 11 s)");

        // What letting go gives back, five seconds each from half a bank.
        var left = new Dictionary<string, double>();
        foreach (var (what, guns, shield) in new[] { ("everything on", true, true), ("holding fire", false, true), ("the shield dropped", true, false) })
        {
            (p.ChargeMJ, p.ShieldHp) = (0.5 * p.CapacityMJ, 0.6 * p.ShieldMaxHp); // STAGING
            v.SetSystem(StructureBar.Shields, shield);
            for (int i = 0; i < 300; i++)
            {
                if (shield) Beat(guns, true);
                else // (with its shield down the fire would be its hull's: the gauge alone is looked at)
                {
                    _game.Controls.Primary = guns;
                    Push(beat++, true);
                }
                yield return 0;
            }
            left[what] = Gauge(v);
            v.SetSystem(StructureBar.Shields, true);
        }
        Check(left["holding fire"] > left["everything on"] + 3 && left["the shield dropped"] > left["everything on"] + 3,
            $"five seconds from 50%: {string.Join(", ", left.Select(kv => $"{kv.Value:F0}% {kv.Key}"))}");

        // At empty: held, then pushing, then with the shield dropped.
        _game.Controls.Primary = false;
        Push(0, false);
        foreach (int x in _drive.Wait(60 * 4)) yield return x;
        (p.ChargeMJ, p.ShieldHp) = (0, 0.25 * p.ShieldMaxHp); // STAGING: run down
        float from = v.Body.Position.Y, low = from;
        double was = p.ShieldHp, most = 0;
        bool holds = true;
        foreach (string part in new[] { "hands off", "pushing", "shield dropped" })
        {
            if (part == "shield dropped") v.SetSystem(StructureBar.Shields, false);
            for (int i = 0; i < 60 * 6; i++)
            {
                Push(i, part == "pushing");
                yield return 0;
                if (part == "hands off") low = MathF.Min(low, v.Body.Position.Y);
                most = Math.Max(most, p.ShieldHp);
                holds &= v.GravityHolds;
                if (i % 60 == 59) GD.Print($"    {part,-14} {(i + 1) / 60} s: {v.Body.Position.Y - from:F1} m, shield {p.ShieldHp:F0}, {Gauge(v):F0}%, lift {p.Held:P0} and the rest {p.Supply:P0} of {p.DrawMW:F1} MW");
            }
        }
        Check(_game.Survivor.Seated == v && from - low < 1f && most > was && holds, $"at empty it keeps its height while its shield builds ({from - low:F1} m lost, shield {was:F0} to {most:F0}), its cabin's gravity on all the while");
        v.SetSystem(StructureBar.Shields, true);

        // The shield shot to nothing: its generator breaks, dark, until it is repaired.
        Int3 gen = s.Blocks().First(b => s.TypeOf(b.block).Function == "shield").pos;
        (p.ChargeMJ, p.ShieldHp) = (p.CapacityMJ, 100);
        foreach (int x in _drive.Wait(2)) yield return x;
        v.Hits.Shot(hull, v.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, hull)).ToNumerics(), N.Vector3.UnitY, 5000f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(120)) yield return x;
        bool broken = s.Get(gen).Broken && p.ShieldMaxHp == 0 && p.ShieldHp == 0;
        foreach (var (id, n) in v.Hits.RepairBill(gen)) v.Storage.Add(id, n);
        RepairStatus mended = v.Hits.Repair(gen);
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(broken && mended == RepairStatus.Repaired && !s.Get(gen).Broken && p.ShieldHp > 0 && p.ShieldHp < p.ShieldMaxHp, $"its shield shot to nothing breaks its generator; repaired for its bill it builds up again from nothing ({p.ShieldHp:F0} after 2 s)");
        Leave(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
