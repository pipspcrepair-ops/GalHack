using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using GalHack.Testing;
using Slice.Game;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Broken devices (owner, 16 Dec): a device that does a job stops at a quarter of its health and works again only whole; broken, it holds
/// one rare part and its ordinary ones by its health, and mending takes exactly the rest; its charge stays locked in it; a first
/// Fabricator can be mended with nothing that needs it. Every block of the catalogue, at health rolled fresh each run.
/// </summary>
public partial class PowerTest
{
    void Broken(GameData data)
    {
        GD.Print("-- broken devices --");
        ItemCatalogue items = data.Items;
        var rng = Rolls.Of(nameof(Broken));
        Int3 at = default;
        bool Rare(string id) => items.Item(id).Rarity >= Rarity.Rare;
        Structure With(BlockType t)
        {
            Structure s = Build(data, "-9..12 -1 -6..6 iron-plated"); // stood on a floor, clear of the core
            at = new Int3(7, 0, 0) - Footprint.Box(t, Orientations.Identity).min;
            s.Set(at, Building.Make(s, t));
            return s;
        }
        void To(Structure s, float share) => Damage.Hit(s, at, DamageType.Energy, s.Get(at).Hp - s.MaxHp(s.Get(at)) * share, new DamageReport(), at.ToVector3(), System.Numerics.Vector3.Zero, wear: true);
        bool Dark(Structure s) => ChunkMesher.Blocks(s, Structure.ChunkOf(at)).Devices.Any(d => d.At == at && d.Look.Dark);
        double Asks(Structure s) // what it would draw doing all it can
        {
            var p = new StructurePower(data.Power, s, new SharedStorage(items, "Broken", 1000));
            p.ChargeMJ = p.CapacityMJ;
            p.Tick(1.0 / 60, true, false, (st, c, b) => c == at ? 1 : 0);
            return p.DrawMW;
        }

        var devices = data.Catalogue.Types.Where(t => t != null && !t.IsArmor && !t.IsCore && !t.IsFieldEmitter && BuildingBridge.ItemOf(items, With(t), Building.Make(With(t), t)) != null).ToList();
        var wrong = new List<string>();
        int breaks = 0, rares = 0;
        foreach (BlockType t in devices)
        {
            void Want(bool ok, string what) { if (!ok) wrong.Add($"{t.Id}: {what}"); }
            Structure s = With(t);
            double asks = Asks(s);
            To(s, 0.26f);
            Want(!s.Get(at).Broken && s.Working().Any(d => d.pos == at) && Math.Abs(Asks(s) - asks) < 1e-9, "doesn't work just over a quarter");
            float share = t.Breaks ? 0.02f + 0.23f * rng.NextSingle() : 0.01f;
            To(s, share);
            if (!t.Breaks)
            {
                Want(!s.Get(at).Broken && Math.Abs(Asks(s) - asks) < 1e-9, "doesn't work to its last point");
                continue;
            }
            breaks++;
            Want(s.Get(at).Broken && Dark(s) && Asks(s) == 0 && s.Working().All(d => d.pos != at), $"isn't dark and still at {share:P0}");
            // What it holds and what mends it, a twentieth at a time, come to its bill; saved and loaded, it holds the same.
            Bill whole = BuildingBridge.BillOf(items, s, s.Get(at)), held = BuildingBridge.Gives(items, s, at), lost = BuildingBridge.Mends(items, s, at);
            if (whole.Ids.Any(Rare)) rares++;
            Want(held.Clone().Add(lost).Equals(whole), $"holds {held} and takes {lost} of {whole}");
            Want(held.Where(kv => Rare(kv.Key)).Sum(kv => kv.Value) == (whole.Ids.Any(Rare) ? 1 : 0), $"holds {held.Where(kv => Rare(kv.Key)).Sum(kv => kv.Value)} rare parts");
            Want(whole.Where(kv => !Rare(kv.Key)).All(kv => held[kv.Key] == Math.Max(1, (int)(kv.Value * s.Get(at).Hp / s.MaxHp(s.Get(at)) + 1e-4f))), $"holds {held} of {whole} at {share:P1}");
            Structure back = Blueprint.Build(Blueprint.Parse(Blueprint.Save(s)), data.Catalogue); // (built unchecked: a floor takes not every device)
            Want(back.Get(at).Broken && BuildingBridge.Gives(items, back, at).Equals(held), $"loaded, holds {BuildingBridge.Gives(items, back, at)}, not {held}");
            var paid = new Bill();
            float step = s.MaxHp(s.Get(at)) * 0.05f;
            while (s.Get(at).Broken)
            {
                if (Asks(s) != 0) { Want(false, "works before it is whole"); break; }
                paid.Add(BuildingBridge.MendsBroken(items, s, at, MathF.Min(step, s.MaxHp(s.Get(at)) - s.Get(at).Hp)));
                s.SetHp(at, s.Get(at).Hp + step);
            }
            Want(paid.Equals(lost) && !Dark(s) && Math.Abs(Asks(s) - asks) < 1e-9, $"mended for {paid}, not {lost}, or not at work again");
        }
        Check(wrong.Count == 0 && breaks > 40 && rares > 10,
            $"{devices.Count} devices: {breaks} break at a quarter, dark and drawing nothing until whole, {rares} of them with a rare part, one kept; what each holds and what mends it are its bill; the other {devices.Count - breaks} work to their last point"
            + (wrong.Count > 0 ? $"; wrong: {string.Join(" | ", wrong.Take(8))}" : ""));

        // Every rare kind of a bill comes up, evenly.
        var uneven = new List<string>();
        foreach (BlockType t in devices.Where(t => t.Breaks))
        {
            Structure s = With(t);
            List<string> kinds = BuildingBridge.BillOf(items, s, s.Get(at)).Ids.Where(Rare).ToList();
            if (kinds.Count < 2) continue;
            var kept = kinds.ToDictionary(k => k, _ => 0);
            for (int i = 0; i < 400; i++)
            {
                To(s, 0.02f + 0.23f * rng.NextSingle());
                kept[kinds.Single(k => BuildingBridge.Gives(items, s, at)[k] == 1)]++;
                Building.Repair(s, at, 1f);
            }
            if (kept.Values.Any(n => Math.Abs(n - 400.0 / kinds.Count) > 80)) uneven.Add($"{t.Id}: {string.Join(", ", kept)}");
            else if (t.Id is "fold-drive-t1" or "capacitor-t3") GD.Print($"      a {t.Name} broken 400 times kept {string.Join(", ", kept.Select(kv => $"{items.Item(kv.Key).Name} {kv.Value}"))}");
        }
        Check(uneven.Count == 0, $"built from several rare kinds, each comes up as often{(uneven.Count > 0 ? $"; wrong: {string.Join(" | ", uneven.Take(8))}" : "")}");

        // A scratch takes no rare part.
        Structure cap = With(data.Catalogue.Type("capacitor-t3"));
        To(cap, 0.9f);
        Bill scratch = BuildingBridge.Mends(items, cap, at);
        To(cap, 0.2f);
        Check(!scratch.IsEmpty && scratch.Ids.All(id => items.Item(id).Rarity == Rarity.Common), $"a T3 capacitor scratched mends with {items.Describe(scratch)}; broken, with {items.Describe(BuildingBridge.Mends(items, cap, at))}");

        // A capacitor's charge: locked in it broken, through a save, and the bank's again once it is whole.
        Structure two = With(data.Catalogue.Type("capacitor-t1"));
        two.Set(new Int3(-6, 0, 0), Building.Make(two, data.Catalogue.Type("capacitor-t1")));
        var bank = new StructurePower(data.Power, two, new SharedStorage(items, "Bank", 1000));
        double one = data.Catalogue.Type("capacitor-t1").Charge, full = bank.CapacityMJ;
        bank.ChargeMJ = full * 0.6;
        To(two, 0.2f);
        double left = bank.CapacityMJ > 0 ? bank.ChargeMJ : -1;
        double saved = Blueprint.Build(Blueprint.Parse(Blueprint.Save(two)), data.Catalogue).RecordAt(at).Broke?.Charge ?? -1;
        Building.Repair(two, at, 1f);
        double again = bank.CapacityMJ;
        Check(Math.Abs(left - (full - one) * 0.6) < 1e-6 && Math.Abs(saved - one * 0.6) < 0.01 && again == full && Math.Abs(bank.ChargeMJ - full * 0.6) < 1e-6,
            $"a bank at 60% ({full * 0.6:F1} MJ) with a capacitor broken has {left:F1} MJ, {saved:F1} locked in it, saved with it; whole again, {bank.ChargeMJ:F1}");

        // A wreck's warp drive, mended for what it lost, jumps.
        Structure craft = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", "0 1 0 warp-drive-t1", "-5 0 0 capacitor-t4");
        at = new Int3(0, 1, 0);
        var store = new SharedStorage(items, "Wreck", BuildingBridge.StorageCapacity(craft));
        store.Add("warp-cell", 5);
        var p = new StructurePower(data.Power, craft, store);
        To(craft, 0.1f);
        p.ChargeMJ = p.CapacityMJ;
        string broken = p.Engage("warp-drive", 2);
        Bill gives = BuildingBridge.Gives(items, craft, at), takes = BuildingBridge.Mends(items, craft, at);
        Building.Repair(craft, at, 1f);
        p.Tick(1.0 / 60, true, false, (st, c, b) => 0);
        Check(broken == "BROKEN" && gives["warp-coil"] == 1 && takes["warp-coil"] == 1 && p.Engage("warp-drive", 2) == null && p.Spooling == "warp-drive",
            $"a wreck's warp drive won't start ({broken}) and gives {items.Describe(gives)}; mended with {items.Describe(takes)}, it spools");

        // A first Fabricator of each tier, broken, takes nothing made only on that tier.
        var stuck = new List<string>();
        foreach (BlockType t in devices.Where(t => t.Id.StartsWith("fabricator-t")))
        {
            int tier = items.Machines.ForBlock(t.Id).Tier;
            Structure s = With(t);
            To(s, 0.1f);
            void Walk(ItemDef i)
            {
                if (i.Recipe == null) return;
                if (tier > 1 && i.Recipe.Tier >= tier) stuck.Add($"{t.Id} needs {i.Id} (tier {i.Recipe.Tier})");
                foreach (var (input, _) in i.Recipe.Inputs) Walk(input);
            }
            foreach (string id in BuildingBridge.Mends(items, s, at).Ids) Walk(items.Item(id));
        }
        Check(stuck.Count == 0, $"a first Fabricator of each tier, broken, is mended with parts the tier below makes (tier 1's, the portable one){(stuck.Count > 0 ? $": {string.Join("; ", stuck.Distinct())}" : "")}");

        // A hard landing: what a Skiff's thrusters take, all of them broken.
        Structure skiff = data.Blueprint("starter.gbp");
        var bill = new Bill();
        int jets = 0;
        foreach (var (c, b) in skiff.Devices().ToList())
        {
            if (!skiff.TypeOf(b).IsThruster) continue;
            jets++;
            skiff.Break(c);
            bill.Add(BuildingBridge.Mends(items, skiff, c));
        }
        Check(jets > 0 && bill.Ids.All(id => items.Item(id).Rarity == Rarity.Common), $"a Skiff's {jets} thrusters all broken by a landing take {items.Describe(bill, 9)}: common parts, off the ground it landed on");
    }
}
