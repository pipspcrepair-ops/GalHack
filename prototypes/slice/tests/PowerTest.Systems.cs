using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Planets.Gen;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Power phase 2 (design section 13, owner 15 Nov): solar panels charge the capacitors by daylight before any fuel burns;
/// a structure's shield takes hits before the hull, holds on a trickle of power and refills on full power plus dribbles
/// of fold crystal, only while it recharges; the drives start on a whole spool's charge, spool on it, then burn their jump fuel from
/// core storage, shields down; guns pay by the shot off the bank, their ammo from core storage; an outage drops the core's gravity.
/// </summary>
public partial class PowerTest
{
    /// <summary>What the shields and drives are doing, as the vessel tells its power.</summary>
    static double Systems(StructurePower p, Structure s, PowerState state, Block b) => state switch
    {
        PowerState.Up => p.ShieldUp && !p.ShieldRecharging ? 1 : 0,
        PowerState.Recharging => p.ShieldRecharging ? 1 : 0,
        PowerState.Engaged => p.Engaged(s.TypeOf(b).Function) ? 1 : 0,
        _ => 0,
    };

    static double MwOf(Structure s, string function) =>
        s.Blocks().Where(x => s.TypeOf(x.block).Function == function).Sum(x => -s.TypeOf(x.block).Power);

    void Sun(GameData data)
    {
        GD.Print("-- solar panels --");
        PowerRules rules = data.Power;
        Structure s = Build(data, "-1 0 0 generator-t1", "-2 0 0 container-t1", "0 0 -1 light", "0 1 0 solar-t1", "-2 1 0 solar-t1");
        var store = new SharedStorage(data.Items, "Sun", BuildingBridge.StorageCapacity(s));
        var p = new StructurePower(rules, s, store);
        Func<PowerState, Int3, Block, double> lit = (st, c, b) => st == PowerState.Lit ? 1 : 0;
        double panels = p.SolarMW;
        p.Sun = 1;
        p.Tick(1.0 / 60, true, false, lit);
        Check(panels > 0 && Math.Abs(p.OutputMW - panels) < 1e-9 && p.Supply == 1 && store.IsEmpty,
            $"two panels in full sun give their {panels * 1000:F1} kW with no fuel at all, and the light is lit");
        p.Sun = 0.4;
        p.Tick(1.0 / 60, true, false, lit);
        Check(Math.Abs(p.OutputMW - panels * 0.4) < 1e-9, $"under a lower sun they give its share: {p.OutputMW * 1000:F2} kW at 40%");
        p.Sun = 0;
        p.ChargeMJ = 0;
        p.Tick(1.0 / 60, true, false, lit);
        Check(p.Supply == 0 && p.OutputMW == 0, "at night with no fuel and the capacitor empty: no power");

        store.Add("biofuel", 5);
        p.ChargeMJ = p.CapacityMJ;
        p.Sun = 1;
        Run(p, 60, lit);
        Check(store.Count("biofuel") == 5 && p.BurningUnits == 0 && double.IsPositiveInfinity(p.SecondsLeft) && p.Usage < 1,
            $"in full sun, the sun covers the light first: a minute burns no fuel ({p.Usage:P0} of the supply in use)");
        p.Sun = 0;
        Run(p, 5, lit);
        Check(store.Count("biofuel") == 4 && p.Supply == 1, "after dark the generator takes over on its fuel");
    }

    void Shield(GameData data)
    {
        GD.Print("-- the shield --");
        PowerRules rules = data.Power;
        Structure s = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", "2 0 0 shield-t1", "-4 0 0 capacitor-t2");
        var store = new SharedStorage(data.Items, "Shield", BuildingBridge.StorageCapacity(s));
        store.Add("biofuel", 20);
        const int Crystals = 10;
        store.Add("fold-crystal", Crystals);
        var p = new StructurePower(rules, s, store);
        p.ChargeMJ = p.CapacityMJ; // STAGING: charged
        Func<PowerState, Int3, Block, double> doing = (st, c, b) => Systems(p, s, st, b);
        double mw = MwOf(s, "shield"), most = rules.Shields["shield-t1"].Hp, recharge = rules.Shields["shield-t1"].Recharge;
        int Taken(double hp) => (int)Math.Floor(hp * rules.ShieldFoldPerHp); // whole crystals a charge of so many points has burnt
        p.Tick(1.0 / 60, true, false, doing);
        Check(p.ShieldMaxHp == most && p.ShieldRecharging && Math.Abs(p.DrawMW - mw) < 1e-12,
            $"a shield generator holds {most:F0} points and charges up from nothing on its full {mw * 1000:F1} kW");
        Run(p, most / recharge + 1, doing);
        Check(p.ShieldHp == most && !p.ShieldRecharging && Math.Abs(p.DrawMW - 0.01 * mw) < 1e-12 && store.Count("fold-crystal") == Crystals - Taken(most),
            $"full in {most / recharge:F0} s at {recharge:F0} a second; holding, it draws a hundredth ({p.DrawMW * 1000:F2} kW); {Taken(most)} whole crystal burnt, the rest owed");
        double hull = p.Absorb(most / 4);
        Check(hull == 0 && p.ShieldHp == most * 0.75, $"a hit of {most / 4:F0} the shield takes whole: nothing reaches the hull");
        p.Tick(1.0 / 60, true, false, doing);
        Check(p.ShieldRecharging && p.ShieldHp > most * 0.75, "the tick after, it is building up again: it rebuilds under fire");

        // Shot to nothing its generator breaks, and stays broken through a save until it is repaired to full.
        Int3 gen = new(2, 0, 0);
        float max = s.MaxHp(s.Get(gen));
        double ShieldLoad() => StructureStats.Compute(s).ShieldLoad; // counted a chunk at a time: a mark that left a count standing shows here
        double whole = ShieldLoad();
        bool Dark() => ChunkMesher.Blocks(s, Structure.ChunkOf(gen)).Devices.First(d => d.At == gen).Look.Dark; // as its chunk is drawn now
        bool Redraws() // its chunk marked for drawing since last asked
        {
            bool marked = s.DirtyChunks.Contains(Structure.ChunkOf(gen));
            s.DirtyChunks.Clear();
            return marked;
        }
        bool lit = !Dark();
        Redraws();
        hull = p.Absorb(most * 2);
        bool fried = Redraws() && Dark();
        Run(p, 20, doing);
        Check(hull > 0 && s.Get(gen).Broken && s.Get(gen).Hp == max * 0.25f && Damage.Bucket(s.Get(gen).Hp, max) == 3 && p.ShieldMaxHp == 0 && p.ShieldHp == 0 && p.DrawMW == 0,
            $"a hit past its points takes it to nothing and {hull:F0} goes through: its generator breaks, a quarter of its health left, dark and drawing nothing 20 s on");
        double broken = ShieldLoad();
        Structure back = Blueprint.Load(Blueprint.Save(s), data.Catalogue, out List<string> wrong);
        Check(wrong.Count == 0 && back.Get(gen).Broken && MathF.Abs(back.Get(gen).Hp - s.Get(gen).Hp) < 0.1f, "saved and loaded, it is still broken");
        Building.Repair(s, gen, 0.5f);
        Run(p, 1, doing);
        Check(s.Get(gen).Broken && p.ShieldHp == 0, "repaired by half, it does nothing yet");
        int worn = Damage.Bucket(s.Get(gen).Hp, max);
        bool half = worn < 3 && Dark();
        Redraws();
        Building.Repair(s, gen);
        Check(lit && fried && half && Redraws() && !Dark(), $"it is drawn lit, dark once broken, dark still repaired by half (wear {worn} of 3) and lit again whole, its chunk drawn again at each");
        Check(whole == mw && broken == 0 && ShieldLoad() == mw, $"its stats count its {whole:F1} MW whole, {broken:F1} broken and {ShieldLoad():F1} repaired");
        p.Tick(1.0 / 60, true, false, doing);
        Check(!s.Get(gen).Broken && p.ShieldRecharging && p.ShieldHp > 0 && p.ShieldHp < most * 0.1, "repaired to full, it works again and builds up from nothing");
        Run(p, most / recharge + 1, doing);

        p.ShieldsOn = false;
        p.Tick(1.0 / 60, true, false, doing);
        Check(p.ShieldHp == 0 && p.Absorb(100) == 100 && p.DrawMW == 0, "switched off, it is down and draws nothing: hits go to the hull");
        p.ShieldsOn = true;
        store.Remove("fold-crystal", store.Count("fold-crystal"));
        Run(p, 20, doing);
        Check(p.ShieldHp == 0 && !p.ShieldRecharging, "on again with no fold crystal in core storage, it can't recharge");
        store.Add("fold-crystal", 1);
        foreach (ItemDef f in rules.Fuels) store.Remove(f.Id, store.Count(f.Id));
        p.BurningUnits = 0;
        p.ChargeMJ = 0;
        Run(p, 2, doing);
        Check(p.ShieldHp == 0, "with no power, no shield");
        p.ShieldHp = most; // STAGING: standing
        p.Tick(1.0 / 60, true, false, doing);
        store.Add("biofuel", 5);
        for (int i = 0; i < 60 * 10 && p.ShieldHp <= 0; i++) p.Tick(1.0 / 60, true, false, doing); // (its bank holds a little again first)
        Check(!s.Get(gen).Broken && p.ShieldHp > 0 && p.ShieldHp < most, "its power cut, a standing shield is down and nothing broke: it builds up again when the power is back");
    }

    void Drives(GameData data)
    {
        GD.Print("-- the drives --");
        PowerRules rules = data.Power;
        Structure s = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", "2 0 0 shield-t1", "0 1 0 warp-drive-t1", "0 3 0 fold-drive-t1", "4 0 0 capacitor-t4"); // a bank to spool the drives from
        var store = new SharedStorage(data.Items, "Drives", BuildingBridge.StorageCapacity(s));
        store.Add("biofuel", 50);
        store.Add("warp-cell", 5);
        int charging = (int)Math.Floor(rules.Shields["shield-t1"].Hp * rules.ShieldFoldPerHp); // whole crystals its shield burns charging up
        store.Add("fold-crystal", 3 + charging);
        var p = new StructurePower(rules, s, store);
        Func<PowerState, Int3, Block, double> doing = (st, c, b) => Systems(p, s, st, b);
        p.ChargeMJ = p.CapacityMJ; // STAGING: charged
        Run(p, 10, doing);
        Check(p.ShieldUp && p.Engage("warp-drive", 3.2) == "SHIELDS UP", "with its shield up, the warp drive won't engage");
        p.ShieldsOn = false;
        p.Tick(1.0 / 60, true, false, doing);
        Check(p.Engage("warp-drive", 6) == "NO FUEL" && p.Engage("jump-gate", 1) == "NOT FITTED", "shields down: 6 AU is past its 5 warp cells, and there's no such drive as a jump gate");
        DriveFuel warp = rules.Drives["warp-drive"], fold = rules.Drives["fold-drive"];
        Check(p.Engage("warp-drive", 3.2) == null && p.Spooling == "warp-drive", "3.2 AU: the warp drive spools");
        p.Tick(1.0 / 60, true, false, doing);
        double mw = MwOf(s, "warp-drive");
        Check(Math.Abs(p.DrawMW - mw) < 1e-9, $"spooling, it draws its {mw:F2} MW from the capacitors");
        Run(p, warp.Spool - 0.5, doing);
        Check(p.Spooling != null && store.Count("warp-cell") == 5, $"nothing burns while it spools ({p.SpoolLeft:F1} s left of {warp.Spool:F0})");
        Run(p, 1, doing);
        Check(p.Spooling == null && p.LastJump == ("warp-drive", 3.2, 4) && store.Count("warp-cell") == 1 && p.DrawMW == 0,
            $"spooled, it jumps and burns 4 warp cells for 3.2 AU ({store.Count("warp-cell")} left), and draws nothing after");
        p.ChargeMJ = p.CapacityMJ; // STAGING: charged
        Check(p.Engage("fold-drive", 2.5) == null, "2.5 LY: the fold drive spools");
        Run(p, fold.Spool + 0.5, doing);
        Check(p.LastJump == ("fold-drive", 2.5, 3) && store.Count("fold-crystal") == 0 && p.Range("fold-drive") is { Reach: 0, Unit: "LY" },
            $"after its {fold.Spool:F0} s it burns 3 fold crystals for 2.5 LY, and reads 0 LY left");
        p.ChargeMJ = p.CapacityMJ; // STAGING: charged
        Check(p.Engage("warp-drive", 1) == null, "the last warp cell's AU: spooling");
        p.Tick(1.0 / 60, false, false, doing);
        Check(p.Spooling == null && store.Count("warp-cell") == 1, "power switched off mid-spool: it winds down and nothing burns");

        // Each drive starts only with its whole spool's charge in the bank; refused, it draws nothing.
        foreach (string id in data.Catalogue.Types.Where(t => t != null && rules.Drives.ContainsKey(t.Function)).Select(t => t.Id).ToList())
        {
            Structure one = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", $"0 1 0 {id}", "-5 0 0 capacitor-t4");
            var hold = new SharedStorage(data.Items, id, BuildingBridge.StorageCapacity(one));
            hold.Add("biofuel", 20);
            string drive = data.Catalogue.Type(id).Function;
            hold.Add(rules.Drives[drive].Item, 5);
            var d = new StructurePower(rules, one, hold) { ChargeMJ = 1 };
            d.Tick(1.0 / 60, true, false, (st, c, b) => 0);
            double spool = d.SpoolMJ(drive), power = MwOf(one, drive);
            d.ChargeMJ = spool - 0.01; // STAGING: a hair under
            string refused = d.Engage(drive, 1);
            d.Tick(1.0 / 60, true, false, (st, c, b) => Systems(d, one, st, b));
            double drew = d.DrawMW;
            d.ChargeMJ = spool;
            Check(refused == "NO CHARGE" && drew == 0 && d.Spooling == null && Math.Abs(spool - power * rules.Drives[drive].Spool) < 1e-9 && d.Engage(drive, 1) == null,
                $"{id}: its spool takes {power:F2} MW for {rules.Drives[drive].Spool:F0} s; a hair under {spool:F1} MJ it says {refused} and draws nothing, at it, it starts");
        }
    }

    // ---- In the world ------------------------------------------------------------------------------------

    IEnumerable<int> Armed(GameData data)
    {
        GD.Print("-- a base with a gun, a shield, a solar panel and gravity --");
        Structure s = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", "0 0 -4..-1 iron-plated", "0 1 -4 gun-gatling", "2 0 0 shield-t1", "0 1 0 solar-t1", "-2 0 0 iron-plated", "-5 0 0 capacitor-t2");
        s.Name = "Armed base";
        s.GravityOn = true;
        Vector3 spot = new Playthrough(_game).FlatSpot(_game.Survivor.WorldFeet, 50f, span: 10f);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), (spot + Vector3.Up * 0.5f).ToNumerics(), 0f);
        v.Storage.Add("biofuel", 40);
        v.Storage.Add("belt-12mm", 2);
        v.Storage.Add("fold-crystal", 2);
        StructurePower p = v.Power;
        p.ChargeMJ = p.CapacityMJ; // STAGING: charged; its shield builds for 20 s on it
        foreach (int x in _drive.Wait(60 * 21)) yield return x;
        Check(v.Powered && v.Body.Core.On && p.ShieldHp == p.ShieldMaxHp && p.ShieldMaxHp > 0,
            $"set down with fuel in its storage: powered, its gravity on, its shield full ({p.ShieldHp:F0})");

        // The sun on its panel: the sun's height here, less the cloud.
        float height = _game.Zone.ToSunAt(v.Body.WorldPosition.ToGodot()).Y; // (where the panel is: at the sleeper's eye, up to 50 m off, the sun stands a little otherwise)
        Check(p.Sun >= 0 && p.Sun <= Math.Max(0, height) + 1e-3 && (height > 0 || p.Sun == 0) && Math.Abs(p.SolarNowMW - p.SolarMW * p.Sun) < 1e-12,
            $"its panel gets the sun's share: the sun {height:F2} high, {p.Sun:P0} of full sun, {p.SolarNowMW * 1000:F2} kW");

        // The gun: it draws while it fires, its belts from core storage.
        BarSlot gun = v.Bar.Arranged().FirstOrDefault(f => f?.Act == BarAct.Select);
        if (!Check(gun != null, "the gatling has its slot on the chair bar")) yield break;
        v.Bar.Picked.Add(gun.Key);
        int rounds = v.Bar.Rounds(gun);
        float shotMj = _game.Zone.Data.Mounts.OfItem("gun-gatling").Energy;
        double standing = p.DrawMW, paid = 0, drew = 0; // (its gravity draws all the while)
        for (int t = 0; t < 60; t++)
        {
            double charge = p.ChargeMJ;
            int left = v.Bar.Rounds(gun);
            v.Bar.Fire(_game.Local, _game.Arms, 1f / 60, true, t == 0);
            if (v.Bar.Rounds(gun) < left) paid = Math.Max(paid, charge - p.ChargeMJ);
            yield return 0;
            drew = Math.Max(drew, p.DrawMW);
        }
        Check(Math.Abs(paid - shotMj) < 1e-6 && drew <= standing + 1e-9 && v.Bar.Rounds(gun) < rounds && v.Storage.Count("belt-12mm") < 2,
            $"firing a second, the gatling pays {paid:F4} MJ a shot off the bank and draws nothing more; {rounds - v.Bar.Rounds(gun)} rounds gone, a belt taken from core storage");

        // A shot the bank can't pay isn't fired: no round gone.
        foreach (ItemDef f in data.Power.Fuels) v.Storage.Remove(f.Id, v.Storage.Count(f.Id));
        (double kept, double burning) = (p.ChargeMJ, p.BurningUnits);
        p.BurningUnits = 0;
        rounds = v.Bar.Rounds(gun);
        for (int t = 0; t < 30; t++)
        {
            p.ChargeMJ = shotMj * 0.5; // STAGING: half a shot's charge
            v.Bar.Fire(_game.Local, _game.Arms, 1f / 60, true, t == 0);
            yield return 0;
        }
        Check(v.Bar.Rounds(gun) == rounds, $"with half a shot's charge in its bank the trigger fires nothing ({rounds - v.Bar.Rounds(gun)} rounds gone)");
        (p.ChargeMJ, p.BurningUnits) = (kept, burning);
        v.Storage.Add("biofuel", 40);
        foreach (int x in _drive.Wait(60)) yield return x;

        // A hit: the shield takes it, then with the shield off the hull does.
        Int3 at = new(-2, 0, 0);
        float before = v.Structure.Get(at).Hp;
        double shield = p.ShieldHp;
        v.Hits.Shot(at, v.ToWorld(StructureBridge.CellCenter(v.Structure, at)).ToNumerics(), -N.Vector3.UnitX, 160f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(5)) yield return x;
        string ShieldSlot() => _game.Visor.BarSlots(v).FirstOrDefault(x => x?.Icon == Slice.Ui.HudIcon.Shield)?.Value;
        Check(p.ShieldHp >= shield - 160 && p.ShieldHp < shield && v.Structure.Get(at).Hp == before && ShieldSlot() == $"{100 * p.ShieldHp / p.ShieldMaxHp:F0}%",
            $"a 160 round on the hull is the shield's: {shield:F0} to {p.ShieldHp:F0} five ticks on, already building up again, the plate untouched; the bar's SHIELD slot reads {ShieldSlot()}");
        ShieldShell shell = v.Node.GetChildren().OfType<ShieldShell>().FirstOrDefault();
        Check(shell is { Visible: true, Rippling: true }, "the shield ripples where it was struck: its shell shows");
        float underside = (v.Structure.Bounds().min.Y - 0.5f) * v.Structure.Grid.CellSize;
        Check(shell != null && shell.Floor >= underside - 1e-4f && shell.Position.Y - shell.Scale.Y < underside,
            $"on a grounded base it is a dome: nothing drawn below its lowest cell ({shell?.Floor:F2} m, the ellipsoid reaching {shell?.Position.Y - shell?.Scale.Y:F2})");
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(shell is { Visible: false, Rippling: false }, "and fades out within a second, hidden till the next hit");
        v.SetSystem(StructureBar.Shields, false);
        foreach (int x in _drive.Wait(2)) yield return x;
        v.Hits.Shot(at, v.ToWorld(StructureBridge.CellCenter(v.Structure, at)).ToNumerics(), -N.Vector3.UnitX, 160f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(p.ShieldHp == 0 && ShieldSlot() == "OFF" && v.Structure.Get(at).Hp < before,
            $"the bar's SHIELD switched off: down, and the next round hits the plate ({before:F0} to {v.Structure.Get(at).Hp:F0})");
        v.SetSystem(StructureBar.Shields, true);

        // An outage drops the gravity; power back brings it back. The panel comes off first, so the sun can't keep it going.
        Building.Remove(v.Structure, new Int3(0, 1, 0), null);
        v.ApplyEdits();
        foreach (ItemDef f in data.Power.Fuels) v.Storage.Remove(f.Id, v.Storage.Count(f.Id));
        p.BurningUnits = 0;
        p.ChargeMJ = 0; // STAGING: run dry at once
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(!v.Powered && !v.Body.Core.On && v.Structure.GravityOn, "out of fuel, its panel gone: no power, and its gravity fails though still switched on");
        v.Storage.Add("biofuel", 5);
        int dark = 0;
        for (; dark < 60 * 10 && !(v.Powered && v.Body.Core.On); dark++) yield return 0;
        Check(v.Powered && v.Body.Core.On, $"fuel back in its storage: power, and its gravity with it, once its bank holds a little again ({dark / 60.0:F2} s)");
        _game.Zone.Remove(v);
    }
}
