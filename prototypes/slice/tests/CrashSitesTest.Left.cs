using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Player;
using Slice.Vehicles;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>What players leave at a crash site (PLANNING, 30 Dec): all of it is there when they come back, or the site is kept.</summary>
public partial class CrashSitesTest
{
    /// <summary>What each block that has a record of its own says: whose it is and what it holds, its own ID and how it broke.</summary>
    static Dictionary<Int3, string> Records(Vessel v) => v.Structure.Blocks().Select(b => (b.pos, R: v.Structure.RecordAt(b.pos)))
        .Select(r => (r.pos, Says: $"{r.R.Id} {r.R.Owner} {r.R.Broke} {string.Join(",", (r.R.Held ?? new Bill()).OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => $"{i.Key}:{i.Value}"))}"))
        .Where(r => r.Says != "0 0  ").ToDictionary(r => r.pos, r => r.Says);

    /// <summary>A block built onto it, on its upper side, by the rule and the calls the build tool goes by.</summary>
    Int3 BuildOn(Vessel v, string type)
    {
        Structure s = v.Structure;
        Block block = Building.Make(s, Zone.Data.Catalogue.Type(type));
        foreach (Int3 cell in s.Blocks().Select(b => b.pos + Int3.UnitY).Where(p => !s.Has(p)).Distinct().OrderByDescending(p => v.ToWorld(StructureBridge.CellCenter(s, p)).Y).ToList())
            if (Building.Place(s, cell, block, Claim.Sleepers) == PlaceError.None) { v.ApplyEdits(); return cell; }
        throw new InvalidOperationException($"SET-UP MISS: nowhere on {v.Name} for a {type}");
    }

    IEnumerable<int> LeftThere()
    {
        GD.Print("-- what players leave there --");
        foreach (int x in Near()) yield return x;
        Vessel v = Down.OrderByDescending(w => w.Structure.Count).First();
        ulong id = v.Id;
        // The most open floor inside: as many free cells round it as there are, the first such by its place.
        HashSet<Int3> floor = WreckAudit.Of(v.Structure).FloorCells;
        int Open(Int3 c) => Enumerable.Range(-2, 5).Sum(x => Enumerable.Range(-2, 5).Count(z => floor.Contains(c + new Int3(x, 0, z))));
        Vector3 On(Int3 c) => v.ToWorld(StructureBridge.CellCenter(v.Structure, c)) + Vector3.Down * 0.4f;
        var spots = new List<Int3>();
        foreach (Int3 c in floor.OrderByDescending(Open).ThenBy(c => (c.X, c.Y, c.Z)))
        {
            if (spots.Count == 3) break;
            if (spots.All(p => On(p).DistanceTo(On(c)) > 6f)) spots.Add(c);
        }
        if (spots.Count < 3) throw new InvalidOperationException($"SET-UP MISS: {spots.Count} open floors 6 m apart in {v.Name}, 3 wanted");

        BuildOn(v, "iron-plated");
        BuildOn(v, "container-t1");
        Int3 locker = BuildOn(v, "locker");
        v.Own(locker, _game.Local.Id);
        int stored = v.Storage.Add("iron-plate", 9), locked = v.Hold(locker)?.Storage.Add("medkit", 1) ?? 0;
        Lootable bag = Zone.Loot.Spill(Bill.Of(("stone", 5)), On(spots[0]) + Vector3.Up * 0.3f, Claim.Sleepers, _game.Local);
        Device made = Device.Place(Zone, Zone.Data.Items.Machines.Get("survival"), "survival-constructor", On(spots[1]), 0.6f, Claim.Sleepers);
        foreach (int x in _drive.Wait(90)) yield return x;
        if (stored != 9 || locked != 1) throw new InvalidOperationException($"SET-UP MISS: {stored} of 9 plates went into {v.Name}, {locked} of 1 medkit into the locker");
        Vector3 bagAt = bag.WorldPosition, madeAt = made.GlobalPosition;
        List<Left> was = Now();
        var records = Down.ToDictionary(w => w.Id, Records);
        GD.Print($"  (set-up: a plate, a container and a locker built onto {v.Name}, 9 iron plates and a medkit put in, a bag of stone and a constructor on its floors; {records.Sum(r => r.Value.Count)} blocks have records)");
        foreach (int x in Away()) yield return x;
        Check(Down == null, "with only things left there, the site is let go of");
        foreach (int x in Near()) yield return x;
        Compare(was, "with what was left there");
        int other = Down.Sum(w => { var now = Records(w); return records[w.Id].Count(r => now.GetValueOrDefault(r.Key) != r.Value) + now.Keys.Count(k => !records[w.Id].ContainsKey(k)); });
        Check(other == 0, $"each container, locker and fridge holds what was put in it, and is whose it was ({records.Sum(r => r.Value.Count)} blocks with records, {other} not the same)");
        Check(Zone.Loot.All.Contains(bag) && bag.WorldPosition.DistanceTo(bagAt) < 0.05f && Zone.Devices.Contains(made) && made.GlobalPosition.DistanceTo(madeAt) < 0.05f,
            $"the bag and the constructor on its floors are where they were ({bag.WorldPosition.DistanceTo(bagAt):F2} and {made.GlobalPosition.DistanceTo(madeAt):F2} m off)");

        // A hover bike parked in it.
        v = Down.First(w => w.Id == id);
        HoverBike bike = Zone.Bikes.Place(On(spots[2]), 0f);
        foreach (int x in _drive.Wait(180)) yield return x;
        Vector3 parked = bike.Position;
        float under = parked.Y - Zone.Grounds.Top(parked.X, parked.Z, parked.Y);
        foreach (int x in Away(600)) yield return x;
        Check(Down != null && bike.Position.DistanceTo(parked) < 0.1f, $"a wreck with a hover bike parked in it stays, and the bike where it was ({bike.Position.DistanceTo(parked):F2} m off; it stood {under:F1} m over the ground)");
        Zone.Bikes.Remove(bike);
        foreach (int x in Near()) yield return x;

        // Somebody aboard, awake, then logged off where they are, with everybody else far away.
        Sleeper b = null;
        v = Down.First(w => w.Id == id);
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), _game.Survivor.WorldFeet + new Vector3(4f, 0f, 3f), s => b = s)) yield return x;
        Harness.Spare(_game, "and whoever joins them");
        b.Body.PlaceOutside((On(spots[2]) + Vector3.Up * 0.1f).ToNumerics());
        foreach (int x in _drive.Wait(120)) yield return x;
        Vector3 stands = b.Body.WorldFeet;
        foreach (int x in Away(600)) yield return x;
        Check(Down != null && b.Body.WorldFeet.DistanceTo(stands) < 0.1f, $"a wreck with somebody aboard stays while the others are far off, and they stand where they stood ({b.Body.WorldFeet.DistanceTo(stands):F2} m off)");
        b.Connected = false;
        foreach (int x in Away(600)) yield return x;
        Check(Down != null && b.Body.WorldFeet.DistanceTo(stands) < 0.1f, $"and with somebody aboard who has logged off ({b.Body.WorldFeet.DistanceTo(stands):F2} m off)");
        b.Connected = true;
        was = Now();
        _drive.Harness.MoveSleeper(b, Zone, _game.Survivor.WorldFeet + new Vector3(4f, 0f, 3f));
        foreach (int x in Away()) yield return x;
        Check(Down == null, "once they have left it too, it is let go of");
        foreach (int x in Near()) yield return x;
        Compare(was, "after somebody was aboard");
    }
}
