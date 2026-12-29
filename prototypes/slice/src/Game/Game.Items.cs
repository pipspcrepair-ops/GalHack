using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Places;
using Slice.Start;
using Slice.Surface;
using Slice.Player;
using Slice.Vehicles;
using Slice.Vessels;
using SurvivalVitals.Model;
using Progress = Slice.Items.Progress;
using Wildlife;
using N = System.Numerics;

namespace Slice.Game;

/// <summary>What the inventory view has open beside your bag, and where it is.</summary>
public sealed class OpenContainer
{
    public string Title;
    public ItemGrid Grid;
    public Func<Vector3> Where;
    public Lootable Loot;
    public Vessel Vessel;
    public Device Device;
    /// <summary>A replicator's foods to pick from, in place of what the grid holds (then its fuel slot, or the structure's shared storage).</summary>
    public FoodMaker Foods;
}

/// <summary>A replicator in the world as one sleeper uses it to make food for carrying: the portable one, or one built into a structure.</summary>
public sealed class FoodMaker
{
    public ReplicatorTier Tier;
    /// <summary>How many of an item it has to draw on.</summary>
    public Func<string, int> Have;
    /// <summary>Makes one of a food of its tier's, by its item's id.</summary>
    public Func<string, Outcome> Make;
    /// <summary>Why it doesn't work now; null while it does, empty once it is no longer there.</summary>
    public Func<string> Stopped;
    /// <summary>What the last one made from the list said, or null before any.</summary>
    public Outcome? Last;
}

public partial class Game
{
    /// <summary>The light block the CORE tab is styling (Shift+E on it), or null for every light.</summary>
    public Int3? LightEdit;

    /// <summary>The container open beside the local sleeper's bag in the inventory view (E on it), or null: their own (<see cref="Sleeper.Opened"/>).</summary>
    public OpenContainer Opened => Local?.Opened;

    /// <summary>How far E reaches.</summary>
    public const float UseReach = 3.5f;

    // ---- E: one ordered query ------------------------------------------------------------------

    /// <summary>What E does with what it is on.</summary>
    public enum UseKind { None, Loot, Bike, Door, Device, Container, Fridge, Locker, Chair, LifeSupport, Light, Machine, Place, Sealed, Rob, Teleporter, Chart, Booth, Shower, Replicator }

    /// <summary>What E is on: what it does there, the thing, and the look that met it.</summary>
    public readonly record struct Aimed(UseKind Kind, object Thing, LookHit Look);

    /// <summary>
    /// What E and its prompt act on, one answer for both: the nearest usable thing along the look within reach (the world's look on
    /// <see cref="Mask.Use"/>, in the world the local sleeper is in: a bag, a body or a cache, a door, a device, a structure's block, a
    /// place's door, a bike, a locker, open to them or sealed), else someone close by with their hands up to them. What is in their hands has no say.
    /// </summary>
    public Aimed Aim()
    {
        SurfaceZone world = Local.Body.Zone;
        bool hit = world.Look(Local.Body, UseReach, Mask.Use, out LookHit look);
        // A world of a holo-table's projection (light, no shape: nothing else the look could meet), if nothing solid is nearer.
        if (ChartAimed(Local.Body.WorldEye(), Local.Body.WorldLook()) is var (table, body)
            && (!hit || look.Distance > table.Shown(body).DistanceTo(Local.Body.WorldEye()))) return new Aimed(UseKind.Chart, (table, body), default);
        if (hit && Usable(world, look, Local) is { Kind: not UseKind.None } aimed) return aimed;
        if (world.Places.Robbable(Local.Body.WorldFeet) is Town.Person p) return new Aimed(UseKind.Rob, p, default);
        return default;
    }

    /// <summary>What E does with what a look in a world met, for a sleeper (a locker not theirs is sealed to them), or nothing.</summary>
    static Aimed Usable(SurfaceZone world, LookHit look, Sleeper who)
    {
        switch (look.Thing)
        {
            case Lootable l: return new Aimed(UseKind.Loot, l, look);
            case HoverBike bike: return new Aimed(UseKind.Bike, bike, look);
            case BlockDoors.Door d: return Door(d.Vessel, d.Cell, look);
        }
        if (world.Devices.FirstOrDefault(d => d.Collider == look.Collider) is Device device) return new Aimed(UseKind.Device, device, look);
        if (look.Collider != null && world.Loot.All.FirstOrDefault(l => l.Collider == look.Collider) is Lootable bag) return new Aimed(UseKind.Loot, bag, look);
        if (look.Vessel is Vessel v && v.Structure.TryGet(look.Cell, out Block b))
        {
            BlockType type = v.Structure.TypeOf(b);
            if (type.IsDoor) return Door(v, look.Cell, look);
            if (type.HoldsOwn) return new Aimed(v.OpensTo(v.Structure.AnchorOf(look.Cell), who) ? UseKind.Locker : UseKind.Sealed, v, look);
            UseKind kind = type.IsContainer ? UseKind.Container : type.IsFridge ? UseKind.Fridge : type.IsCommandChair ? UseKind.Chair : type.IsLifeSupport ? UseKind.LifeSupport : type.IsHealingBooth ? UseKind.Booth : type.IsShower ? UseKind.Shower : type.IsReplicator ? UseKind.Replicator
                : type.IsLight ? UseKind.Light : type.IsTeleporter ? UseKind.Teleporter : type.Function == HoloTableFunction ? UseKind.Chart : world.Data.Items.Machines.ForBlock(type.Id) != null ? UseKind.Machine : UseKind.None;
            return kind == UseKind.None ? default : new Aimed(kind, v, look);
        }
        if (world.Places.Resolve(look.Collider, look.Point, look.Normal, out PoiPlaces.Hit h, look.Shape) && (h.Door != null || CacheAt(h) != null))
            return new Aimed(UseKind.Place, h, look);
        return default;
    }

    /// <summary>A door block, on any structure: its world's doors open or shut it (a wreck's dead door forced by hand).</summary>
    static Aimed Door(Vessel v, Int3 cell, LookHit look) => new(UseKind.Door, new BlockDoors.Door(v, cell), look);

    /// <summary>E: what <see cref="Aim"/> is on.</summary>
    void Use()
    {
        Aimed aim = Aim();
        LookHit look = aim.Look;
        if (Broken(aim))
        {
            Say("BROKEN", Tones.Caution);
            return;
        }
        switch (aim.Kind)
        {
            case UseKind.Loot:
                var loot = (Lootable)aim.Thing;
                Open(new OpenContainer { Title = loot.Name, Grid = loot.Grid, Loot = loot, Where = () => loot.WorldPosition });
                break;
            case UseKind.Bike:
                PickUp((HoverBike)aim.Thing);
                break;
            case UseKind.Door:
                var door = (BlockDoors.Door)aim.Thing;
                door.Vessel.Zone.Doors.Use(door.Vessel, door.Cell);
                break;
            case UseKind.Device:
                // The full panel: hopper beside the recipes and queue. E at a replicator feeds you (DESIGN 699), Shift+E makes food for carrying; a climate pod's fuel slot
                // opens beside the bag. A kit device's slot is a storage tab while it is in reach (YouSection), and the tool packs it up.
                var device = (Device)aim.Thing;
                if (device.Constructor != null) Menu.OpenCore(device);
                else if (device.Replicator != null && Controls.ModifierHeld(Godot.Key.Shift)) MakeFood(device.Label, device.Grid, MakerOf(Local, device), () => device.GlobalPosition);
                else if (device.Replicator != null) Report(Feed(Local, device));
                else Open(new OpenContainer { Title = device.Label, Grid = device.Grid, Device = device, Where = () => device.GlobalPosition });
                break;
            case UseKind.Container:
                var v = (Vessel)aim.Thing;
                Open(new OpenContainer { Title = $"{v.Name} storage", Grid = v.StorageGrid, Vessel = v, Where = () => v.ToWorld(StructureBridge.CellCenter(v.Structure, look.Cell)) });
                break;
            case UseKind.Fridge:
                var cooled = (Vessel)aim.Thing; // any fridge opens them all, the structure's one cold store
                Open(new OpenContainer { Title = $"{cooled.Name} cold store", Grid = cooled.ColdGrid, Vessel = cooled, Where = () => cooled.ToWorld(StructureBridge.CellCenter(cooled.Structure, look.Cell)) });
                break;
            case UseKind.Locker:
                // Its contents only, beside the bag: its door stays shut (owner, 6 Dec: "it should remain closed when we use it").
                var lv = (Vessel)aim.Thing;
                Int3 anchor = lv.Structure.AnchorOf(look.Cell);
                Open(new OpenContainer { Title = HeldName(lv, anchor), Grid = lv.Hold(anchor).Grid, Where = () => lv.ToWorld(StructureBridge.CellCenter(lv.Structure, anchor)) });
                break;
            case UseKind.LifeSupport:
                UseLifeSupport((Vessel)aim.Thing);
                break;
            case UseKind.Light when Godot.Input.IsKeyPressed(Godot.Key.Shift):
                LightEdit = look.Cell; // Shift+E: style this one light on the CORE tab
                Menu.OpenCore((Vessel)aim.Thing, 0);
                break;
            case UseKind.Light:
                ((Vessel)aim.Thing).ToggleLight(look.Cell);
                break;
            case UseKind.Machine:
                var m = (Vessel)aim.Thing;
                int at = 0, k = 0;
                foreach (var cell in m.Machines.Keys) { if (cell.Equals(look.Cell)) at = k; k++; }
                Menu.OpenCore(m, at);
                break;
            case UseKind.Teleporter:
                var sender = (Vessel)aim.Thing;
                Menu.OpenCore(sender, sender.Machines.Count); // its send page, after its machines
                break;
            case UseKind.Booth:
                if (BoothHeal(Local, (Vessel)aim.Thing, look.Cell) is string no) Say(no, Tones.Caution);
                break;
            case UseKind.Shower:
                Wash(Local, (Vessel)aim.Thing, look.Cell);
                break;
            case UseKind.Replicator when Controls.ModifierHeld(Godot.Key.Shift):
                var kitchen = (Vessel)aim.Thing; // Shift+E: food for carrying
                if (MakerOf(Local, kitchen, look.Cell) is { } maker)
                    MakeFood(maker.Tier.Name, kitchen.StorageGrid, maker, () => kitchen.ToWorld(StructureBridge.CellCenter(kitchen.Structure, look.Cell)));
                break;
            case UseKind.Replicator:
                Report(Feed(Local, (Vessel)aim.Thing, look.Cell));
                break;
            case UseKind.Chart when aim.Thing is (GalHack.Orrery.HoloTable table, GalHack.Orrery.OrreryBody body):
                table.Map.Select(body); // the jump target, as the map sets it
                break;
            case UseKind.Chart:
                SayJump((Vessel)aim.Thing); // the jump key, for the structure the table stands in
                break;
            case UseKind.Place:
                UsePlace((PoiPlaces.Hit)aim.Thing);
                break;
            case UseKind.Rob:
                Rob((Town.Person)aim.Thing);
                break;
        }
    }

    /// <summary>What is aimed at is a broken device, which does nothing until it is repaired.</summary>
    static bool Broken(Aimed aim) =>
        aim is { Thing: Vessel v, Kind: UseKind.LifeSupport or UseKind.Machine or UseKind.Teleporter or UseKind.Booth or UseKind.Replicator } && v.Structure.TryGetBlock(aim.Look.Cell, out _, out Block b) && b.Broken;

    /// <summary>The name of the block holding things of its own at a cell: a locker.</summary>
    static string HeldName(Vessel v, Int3 cell) => v.Structure.TryGetBlock(cell, out _, out Block b) ? v.Structure.TypeOf(b) is { Group: { } family } ? char.ToUpperInvariant(family[0]) + family[1..] : v.Structure.TypeOf(b).Name : "Locker";

    /// <summary>What E (or F) would do with what <see cref="Aim"/> is on, for the prompt beside the crosshair; empty if nothing usable is in reach.</summary>
    public string UsePrompt()
    {
        if (Local == null || Local.Suit.Dead || Local.Body.Seated != null || Local.Body.OnBike != null || Menu.IsOpen) return "";
        if (ShutPodAround(Local) != null) return "F  Open the pod";
        Aimed aim = Aim();
        if (Broken(aim)) return "BROKEN";
        switch (aim.Kind)
        {
            case UseKind.Loot: return $"E  Open {((Lootable)aim.Thing).Name.ToLowerInvariant()}";
            case UseKind.Bike: return "F  Ride  ·  E  Pick up";
            case UseKind.Door:
                var door = (BlockDoors.Door)aim.Thing;
                return door.Vessel.IsWreck ? "E  Force the door" : door.Vessel.Zone.Doors.Opening(door.Vessel, door.Cell) ? "E  Shut the door" : "E  Open the door";
            case UseKind.Device:
                var device = (Device)aim.Thing;
                return device.Constructor != null ? $"E  Open {device.Label.ToLowerInvariant()}"
                    : device.Replicator != null ? $"E  Eat  ·  FUEL {device.FuelLeft:F0}{Makes(device.Replicator.Tier)}"
                    : $"E  Fuel  ·  {(device.Running ? "ON" : "OFF")}  ·  {Slice.Ui.Alerts.Clock(device.SecondsLeft)}";
            case UseKind.Container: return "E  Open storage";
            case UseKind.Fridge: return "E  Open cold store";
            case UseKind.Locker: return $"E  Open {HeldName((Vessel)aim.Thing, aim.Look.Cell).ToLowerInvariant()}";
            case UseKind.Chair: return "F  Command chair";
            case UseKind.LifeSupport: return $"E  Air  ·  {(((Vessel)aim.Thing).LifeSupport ? "ON" : "OFF")}";
            case UseKind.Light:
                ((Vessel)aim.Thing).Structure.TryGet(aim.Look.Cell, out Block b);
                return (b.Off ? "E  Light on" : "E  Light off") + "   ·   Shift+E  Colour";
            case UseKind.Machine: return "E  Machine";
            case UseKind.Teleporter: return "E  Teleport";
            case UseKind.Booth: return "E  Heal";
            case UseKind.Shower: return "E  Shower";
            case UseKind.Replicator: return $"E  Eat  ·  BIOMASS {LarderOf((Vessel)aim.Thing).Count(Replicator.Biomass)}{(ReplicatorAt((Vessel)aim.Thing, aim.Look.Cell) is { } tier ? Makes(tier) : "")}";
            case UseKind.Chart: return aim.Thing is Vessel ? Spaceflight.Jumping?.Now == Slice.Orbit.Jump.Stage.Spool ? "E  Cancel" : "E  Jump" : "E  Set course";
            case UseKind.Place: return PlacePrompt((PoiPlaces.Hit)aim.Thing);
            case UseKind.Sealed: return "LOCKER · SEALED";
            case UseKind.Rob: return "E  Rob";
            default: return "";
        }
    }

    /// <summary>E at a Life Support unit: while the structure's life support works, it tops the suit's air up to full.</summary>
    public bool UseLifeSupport(Vessel v)
    {
        if (!v.LifeSupport) return false;
        Local.Suit.Vitals.Oxygen = Local.Suit.Sim.OxygenCapacity;
        return true;
    }

    /// <summary>A sleeper fed to full at a survival replicator (the world's), from the biomass in their pack.</summary>
    public Outcome Feed(Sleeper s, Device replicator) => s.Suit.Sim.Feed(replicator.Replicator, LarderOf(s));

    /// <summary>What the portable replicator draws from: its user's pack.</summary>
    static Larder LarderOf(Sleeper s) => new(s.Body.Zone.Data.Items, s.Pack.Grid);

    /// <summary>What a structure's own replicators draw from: its shared storage and its cold store.</summary>
    static Larder LarderOf(Vessel v) => new(v.Zone.Data.Items, v.StorageGrid, v.ColdGrid);

    /// <summary>
    /// A sleeper fed to full at a replicator built into a structure, by the same rule as the portable one, its tier's figures: from the
    /// biomass in the structure's shared storage and its cold store (its cargo containers and fridges, never a locker) and the energy in its bank. Broken, switched off
    /// or without power it says so, and takes nothing.
    /// </summary>
    public Outcome Feed(Sleeper s, Vessel v, Int3 cell) =>
        Installed(v, cell, out Outcome no) is { } replicator ? s.Suit.Sim.Feed(replicator, LarderOf(v)) : no;

    /// <summary>Shift+E at a replicator: its one food made at once, or with more than one its list opened beside the bag to pick from, as another maker's is.</summary>
    void MakeFood(string title, ItemGrid grid, FoodMaker maker, Func<Vector3> where)
    {
        if (maker.Tier.Foods.Count == 1) Report(maker.Make(maker.Tier.Foods[0].Item));
        else Open(new OpenContainer { Title = title, Grid = grid, Foods = maker, Where = where });
    }

    /// <summary>The portable replicator as a sleeper makes food at it.</summary>
    FoodMaker MakerOf(Sleeper s, Device d) => new()
    {
        Tier = d.Replicator.Tier,
        Have = item => LarderOf(s).Count(item),
        Make = food => Make(s, d, food),
        Stopped = () => IsInstanceValid(d) && !d.IsQueuedForDeletion() ? null : "",
    };

    /// <summary>The replicator built into a structure at a cell as a sleeper makes food at it, or null for none.</summary>
    FoodMaker MakerOf(Sleeper s, Vessel v, Int3 cell) => ReplicatorAt(v, cell) is not { } tier ? null : new()
    {
        Tier = tier,
        Have = item => LarderOf(v).Count(item),
        Make = food => Make(s, v, cell, food),
        Stopped = () => !v.Zone.Vessels.Contains(v) || ReplicatorAt(v, cell) != tier ? "" : Installed(v, cell, out Outcome no) == null ? no.Message : null,
    };

    /// <summary>One of a food a survival replicator makes for carrying, into a sleeper's pack, out of what is in it.</summary>
    public Outcome Make(Sleeper s, Device replicator, string food) =>
        s.Pack.Storage.RoomFor(food) < 1 ? Outcome.No("BAG FULL")
            : Make(s, replicator.Replicator, food, LarderOf(s), s.Pack.Grid); // (more than its slots show is set down, as anything put in the pack is)

    /// <summary>
    /// One of a food a built-in replicator makes for carrying, paid for as feeding there is (<see cref="Feed(Sleeper, Vessel, Int3)"/>):
    /// into the sleeper's pack, else the structure's cold store, else its shared storage (owner, 23 Dec), saying which when it isn't the
    /// pack. A pack with no free slot for it is full. With no room in any it says so, and takes nothing.
    /// </summary>
    public Outcome Make(Sleeper s, Vessel v, Int3 cell, string food)
    {
        if (Installed(v, cell, out Outcome no) is not { } replicator) return no;
        foreach (var (to, where) in new[] { (s.Pack.Grid, ""), (v.ColdGrid, " · COLD STORE"), (v.StorageGrid, " · CARGO") })
        {
            if (!to.Takes(food)) continue;
            Outcome made = Make(s, replicator, food, LarderOf(v), to);
            return made.Ok ? made with { Message = made.Message + where } : made;
        }
        return Outcome.No("NO ROOM");
    }

    /// <summary>One of a replicator's foods for carrying (food.json "foods"), fresh, into a store with room for it, for its bill and the energy of feeding what it is worth; with too little to pay it says so and takes nothing.</summary>
    static Outcome Make(Sleeper s, Replicator replicator, string food, Larder from, ItemGrid to)
    {
        Outcome made = replicator.Make(replicator.Tier.Food(food), s.Body.Zone.Data.Consumables[food].Food * s.Suit.Sim.Data.Vitals.Food.Max, from);
        if (!made.Ok) return made;
        to.Storage.Add(food, 1);
        to.Reconcile();
        return made;
    }

    /// <summary>The replicator tier a structure's block is, or null.</summary>
    static ReplicatorTier ReplicatorAt(Vessel v, Int3 cell) => v.Structure.TryGetBlock(cell, out _, out Block b) ? v.Zone.Data.Food.OfBlock(v.Structure.TypeOf(b).Id) : null;

    /// <summary>The prompt's words for what Shift+E does at a replicator: its one food named, or that there is a choice.</summary>
    string Makes(ReplicatorTier tier) =>
        $"   ·   Shift+E  {(tier.Foods.Count == 1 ? $"Make {Local.Body.Zone.Data.Items.Item(tier.Foods[0].Item).Name.ToLowerInvariant()}" : "Choose a food")}";

    /// <summary>The replicator built into a structure at a cell, on its bank's energy, or null, saying why it doesn't work.</summary>
    static Replicator Installed(Vessel v, Int3 cell, out Outcome no)
    {
        no = Outcome.No("");
        if (ReplicatorAt(v, cell) is not { } tier || !v.Structure.TryGetBlock(cell, out _, out Block b)) return null;
        string why = b.Broken ? "BROKEN" : !v.PowerOn ? "POWER OFF" : v.IsWreck || !v.Powered || v.Power.ChargeMJ <= 0 ? "NO POWER" : null;
        no = Outcome.No(why);
        if (why != null) return null;
        // (A unit of its energy is what the portable's fuel gives: so much a fuel unit, which is so many MJ in a generator.)
        return new Replicator { Tier = tier, Energy = new BankEnergy(v.Power, v.Power.Rules.FuelUnitMJ / v.Zone.Data.Food.Portable.EnergyPerFuelUnit) };
    }

    /// <summary>
    /// The suit asks for air (vitals.json autoBottle): one air item from the sleeper's pack plugged in (any the data gives oxygen), the
    /// biggest that won't be wasted, else the smallest they carry.
    /// </summary>
    void PlugAir(Sleeper s)
    {
        var data = s.Body.Zone.Data.Consumables;
        double room = s.Suit.Sim.OxygenCapacity - s.Suit.Vitals.Oxygen;
        var air = s.Pack.Storage.Stacks.Select(st => (st.Item.Id, Oxygen: data.TryGetValue(st.Item.Id, out ConsumableEffect e) ? e.Oxygen : 0)).Where(a => a.Oxygen > 0).ToList();
        if (air.Count == 0) return;
        var (id, oxygen) = air.Where(a => a.Oxygen <= room).OrderByDescending(a => a.Oxygen).FirstOrDefault() is { Id: not null } fits ? fits : air.MinBy(a => a.Oxygen);
        s.Pack.Storage.Remove(id, 1);
        s.Pack.Grid.Reconcile();
        s.Suit.Sim.Breathe(oxygen);
    }

    /// <summary>Opens a container beside your bag in the inventory view.</summary>
    public void Open(OpenContainer c)
    {
        CloseContainer();
        Local.Opened = c;
        if (c.Loot != null) Local.Body.Zone.Loot.Open.Add(c.Loot);
        c.Grid.Reconcile();
        Menu.OpenInventory();
    }

    /// <summary>The container view closes (the menu closed, or you walked away from it).</summary>
    public void CloseContainer() => Close(Local);

    /// <summary>A sleeper's open container closes.</summary>
    void Close(Sleeper s)
    {
        if (s.Opened?.Loot is { } loot) s.Body.Zone.Loot.Open.Remove(loot);
        s.Opened = null;
    }

    /// <summary>Uses one of a consumable from a toolbar or bag slot: eats, heals or refills air.</summary>
    public bool Consume(int slot)
    {
        // On the remote toolbar the food stays in its core's storage until it is eaten.
        bool remote = Local.Pack.OnRemoteBar && slot == Local.Pack.Selected;
        Slot s = remote ? Local.Pack.InHand : Local.Pack.Grid[slot];
        if (remote && !Local.Pack.HandUsable) return false;
        if (s.Item == null || !Local.Body.Zone.Data.Consumables.TryGetValue(s.Item, out ConsumableEffect e)) return false;
        Vitals v = Local.Suit.Vitals;
        VitalsRules r = Local.Suit.Sim.Data.Vitals;
        if (e.Food > 0 && v.Food >= r.Food.Max - 0.5 && e.Health <= 0 && e.Oxygen <= 0)
        {
            Say("NOT HUNGRY", Tones.Text);
            return false;
        }
        string name = Local.Body.Zone.Data.Items.Item(s.Item).Name;
        // (Food feeds its full value until it spoils, whatever its freshness: owner, 23 Dec.)
        if (remote ? Local.Pack.HandSource.Remove(s.Item, 1) != 1 : !Local.Pack.Grid.TakeOne(slot)) return false;
        if (e.Food > 0) v.Food = Math.Min(r.Food.Max, v.Food + e.Food * r.Food.Max);
        if (e.Health > 0) v.Heal(e.Health);
        if (e.Oxygen > 0) v.Oxygen = Math.Min(Local.Suit.Sim.OxygenCapacity, v.Oxygen + e.Oxygen);
        Stats.Used++;
        return true;
    }

    /// <summary>Sets things down where they can be picked up again (a full bag, a full storage, a refund with nowhere to go): into your bag lying there, or a new one. Never lost.</summary>
    public void SetDown(Bill items, Vector3 at)
    {
        if (items == null || items.IsEmpty) return;
        SurfaceZone world = Local.Body.Zone;
        world.Loot.Spill(items, at, Claim.Sleepers, Local);
        Say($"BAG FULL · DROPPED {world.Data.Items.Describe(items, 3)}", Tones.Caution);
    }

    /// <summary>Drops a stack from the bag onto the ground in front of you (dragged out of the inventory window): into your bag there (in space it floats where it was let go).</summary>
    public void Drop(ItemGrid from, int slot)
    {
        Slot s = from[slot];
        if (s.Item == null) return;
        var bill = Bill.Of((s.Item, s.Count));
        if (!from.Storage.TryTake(bill)) return; // (taken with its age)
        s.Clear();
        from.Reconcile();
        Vector3 look = Local.Body.WorldLook();
        Local.Body.Zone.Loot.Spill(bill, Local.Body.WorldFeet + new Vector3(look.X, 0f, look.Z).Normalized() * 1.2f, Claim.Sleepers, Local);
    }

    // ---- Death and the bag ----------------------------------------------------------------------

    /// <summary>A sleeper's death was met: their corpse and their bag (null if they carried nothing off the Belt), where they fell.</summary>
    public event Action<Sleeper, Creature, Lootable> Died;

    /// <summary>
    /// A sleeper's death, met once (every sleeper's): their things not on the Belt go into their bag where they fell, labelled with
    /// them, the Sleepers' claim, marked on the compass and the map; the Belt and the Sleeper tool stay with them. The one death path:
    /// vitals.json's drop setting (DESIGN 705, the bag or nothing) is read here. Their body becomes a
    /// corpse held by the world they died in, whatever world that is (<see cref="Aftermath"/>), and whoever was about takes it in.
    /// </summary>
    void CheckDeaths()
    {
        foreach (Sleeper s in _sleepers)
        {
            if (!s.Suit.Dead || s.Down) continue;
            s.Down = true;
            if (s.Body.Seated != null) s.Body.StandUp();
            Bill all = s.Body.Zone.Data.Breathing.Death.Drop == DropRule.Nothing ? new Bill() : s.Pack.TakeBagForDeath();
            SurfaceZone world = s.Body.Zone;
            Vector3 feet = s.Body.WorldFeet, ahead = s.Body.WorldLook() with { Y = 0f };
            ahead = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward;
            // At the feet, a little ahead of them: the body goes down the other way.
            Lootable bag = all.IsEmpty ? null : world.Loot.Bag(all, feet + ahead * 0.5f, "Your bag", Lootables.YourColour, Claim.Sleepers, s);
            Close(s);
            if (Builder?.User == s) Builder.StopProjecting(); // (what they were building stays on its craft)
            if (s == Local)
            {
                Notices.ForgetItems(); // the lines are about a pack that's gone, the drop included
                Stats.Deaths++;
                Menu.Close();
            }
            Creature corpse = Aftermath(s, feet, -ahead);
            Died?.Invoke(s, corpse, bag);
        }
    }

    /// <summary>
    /// The cryopod holding a sleeper, each tick, as a seat holds its sitter (<see cref="Survivor.HoldIn"/>): a body stepping into a pod's
    /// stand (<see cref="CryoPod.StandsIn"/>) is taken into its hold, one body to a pod, and rests there, still, its up the pod's, until its
    /// sleeper moves to step out (<see cref="Survivor.StepsOut"/>) and the pod lets them out (<see cref="CryoPod.LetsOut"/>: its lid
    /// open, its way out clear for their body); then it is let go, set down out of the pod's front (<see cref="CryoPod.Outside"/>), as a seat sets its sitter
    /// down a step behind it, and never into anything. A pod gone from under it lets it go where it stands. A seated sleeper is held by
    /// their seat.
    /// </summary>
    CryoPod PodHolding(Sleeper s)
    {
        Slice.Player.Survivor body = s.Body;
        if (body.Seated != null) return null;
        if (body.HeldIn is { } held)
        {
            if (body.Leaving) return null; // stepping out, eased to its front
            CryoPod holding = body.Zone.Pods.FirstOrDefault(p => p.Holder == held);
            if (holding == null)
            {
                body.SetDown(held.At);
                return null;
            }
            if (!body.StepsOut) return holding;
            if (!holding.Open) holding.OpenLid(); // moving to step out opens its lid, and they wait till it has slid round
            if (!holding.LetsOut(s, _sleepers)) return holding;
            body.EaseOut(holding.Outside);
            holding.Used(); // it shuts again shortly after
            return null;
        }
        Vector3 feet = body.WorldFeet;
        CryoPod pod = body.Zone.Pods.FirstOrDefault(p => p.StandsIn(feet) && !_sleepers.Any(o => !o.Suit.Dead && o.Body.HeldIn == p.Holder));
        if (pod != null)
        {
            body.StandIn(pod.Holder);
            pod.Used(); // it shuts behind them
        }
        return pod;
    }

    /// <summary>
    /// Standing in a working cryopod on a structure of ours that has power to give heals a hurt sleeper gradually (owner, 15 Dec: "cryo
    /// pod healing requires us to stand in the pod and it gradually heals us"): its heal a second, by the share of the structure's draw
    /// met, while the pod draws its power from the structure's capacitors like any device (power.json "healing") and steam jets from its
    /// sides (<see cref="CryoPod.Heals"/>). Unpowered or dead, it
    /// heals nothing; starving, healing doesn't work (<see cref="Vitals.Heal"/>), and the pod draws nothing.
    /// </summary>
    void PodHeal(Sleeper s, CryoPod pod, float dt)
    {
        if (s.Suit.Dead || s.Suit.Vitals.Health >= s.Suit.Sim.Data.Vitals.Health.Max) return;
        if (pod is not { Alive: true } || !pod.Vessel.IsPlayers || !pod.Vessel.Powered) return;
        Vessel v = pod.Vessel;
        BlockType t = v.Structure.TypeOf(pod.Block);
        if (t.Heal <= 0 || s.Suit.Vitals.Heal(t.Heal * dt * v.Power.Supply) <= 0) return;
        v.Healing(pod.Cell);
        pod.Heals();
    }

    /// <summary>
    /// A sleeper uses a healing booth (E on it): all their health back at once (owner, 15 Dec: "a healing pod instantly replenishes all
    /// health when we interact with it"), paid for at once off its structure's bank, its block's power for power.json's "send" seconds
    /// (<see cref="GalHack.Items.StructurePower.Send"/>). Null once healed, else why not, and nothing is taken: no hurt to heal, starving
    /// (healing doesn't work: <see cref="Vitals.Heal"/>), or a bank that can't pay it.
    /// </summary>
    public string BoothHeal(Sleeper s, Vessel v, Int3 cell)
    {
        Vitals body = s.Suit.Vitals;
        double full = s.Suit.Sim.Data.Vitals.Health.Max;
        if (body.Health >= full) return "NOT HURT";
        if (body.Starving) return "STARVING";
        if (v.Structure.TryGetBlock(cell, out _, out Block booth) && booth.Broken) return "BROKEN";
        if (!v.PowerOn) return "POWER OFF";
        if (v.IsWreck || !v.Structure.TryGet(cell, out Block b) || !v.Power.Send(-v.Structure.TypeOf(b).Power)) return "NO POWER";
        body.Heal(full);
        return null;
    }

    /// <summary>
    /// A sleeper uses a shower (E on it): their radiation gone at once, and the water runs for a moment (owner, 24 Dec: "Make the shower functional, too.
    /// When we use it, the shower animates for a moment and it instantly cleanses our radiation."). It takes nothing: no power, no water, and it heals nothing.
    /// </summary>
    public void Wash(Sleeper s, Vessel v, Int3 cell)
    {
        s.Suit.Vitals.Cleanse();
        ShowerWater.Run(v, v.Structure.AnchorOf(cell)); // (the look meets any cell of it)
    }

    /// <summary>
    /// A sleeper wakes again (R for the local one): standing in the first of their respawn choices that takes them (<see cref="Choices"/>:
    /// home, the pods they hold nearest first, their start pod; one with another sleeper waking in it, or something fixed in its stand,
    /// doesn't), in whatever world holds it, in a new body, at full health; the body they died in is gone (its corpse lies where they
    /// fell), and whatever lay loose in the pod's stand, their own death bag too, is set out at its front. The local sleeper's view goes
    /// with them. A better choice passed over is said, with why it can't take them and where they wake instead (F8: "a built pod that
    /// can't be used says why"). With no choice that takes them, that is said loudly and they stay down.
    /// </summary>
    public bool Respawn(Sleeper s)
    {
        if (!s.Down) return false;
        CryoPod pod = null;
        (CryoPod Pod, string Why)? passed = null;
        foreach (CryoPod p in Choices(s))
        {
            if (p.Refusal(_sleepers, BodyShape) is not string why) { pod = p; break; }
            passed ??= (p, why);
        }
        if (pod == null)
        {
            GD.PushError($"no pod of theirs in this star system takes them (home {s.Respawn.Home?.ToString() ?? "none"}, start {s.Respawn.Start}; a pod in another system is a jump away, T2.8a); nobody wakes. {Refusals(s)}");
            return false;
        }
        SurfaceZone from = s.Body.Zone, to = pod.World;
        void Wake()
        {
            Slice.Player.Survivor old = s.Body;
            old.Attached.Detach();
            from.Physics.Unregister(old.Body);
            old.Node.QueueFree();
            old.Binding.Drawn.Leave();
            s.Rebody(NewBody(to, pod)); // (each world's creatures find them on their next tick: WildlifePatch.Gather)
        }
        if (s == Local && passed is { } over)
            Say($"{over.Pod.Vessel.Name.ToUpperInvariant()}'S {over.Pod.Name.ToString().ToUpperInvariant()} CAN'T TAKE YOU · {CryoPod.Head(over.Why).ToUpperInvariant()} · WAKING IN {pod.Vessel.Name.ToUpperInvariant()}", Tones.Caution);
        if (s == Local && from != to) Spaceflight.WakeIn(from, to, Wake);
        else Wake();
        s.Suit.Sim.Revive();
        s.Down = false;
        return true;
    }

    /// <summary>Why each pod that could take a sleeper doesn't (<see cref="CryoPod.Refusal"/>), and how their start pod stands if it is no choice.</summary>
    string Refusals(Sleeper s)
    {
        var choices = Choices(s).ToList();
        string each = choices.Count == 0 ? "No pod to choose from" : string.Join("; ", choices.Select(p => $"{p.Id} in {p.Vessel.Name}: {p.Refusal(_sleepers, BodyShape) ?? "takes them now"}"));
        return Pod(s.Respawn.Start) is CryoPod start && !choices.Contains(start)
            ? $"{each}; their start pod is in {start.World.Name}, on {start.Vessel.Name}{(start.Vessel.IsPlayers ? "" : ", not ours")}{(start.Alive ? "" : start.Block.Broken ? ", broken" : ", dead")}" : each;
    }

    // ---- Creatures' bodies ---------------------------------------------------------------------

    /// <summary>
    /// A creature died in a world: its body holds its drops (wildlife's drop table: meat by size, hide, and a rare part
    /// by chance; a person's weapon, ammo and goods) and is searched as a body (owner). Blown apart or
    /// burned away, a person's bag drops from them, and what an animal had is in a bag where it was. A
    /// sleeper's kill is worth experience to that sleeper (<see cref="Credit"/>). The sleeper's own body is
    /// none of this: its things are in its bag already.
    /// </summary>
    void OnCreatureDied(SurfaceZone world, Creature c, ITarget killer)
    {
        Species s = c.Species;
        Sleeper by = SleeperTarget.Of(killer);
        if (s.Id == Slice.Player.CharacterModel.Sleeper.Id) return;
        Laid(s);
        if (s.Rig == RigKind.Swarm)
        {
            // A swarm doesn't lie down and leave a body: the last of it goes in a burst.
            world.Wildlife.SimOf(c, out Vector3 origin);
            world.Blood.Pop(c.Position + origin + Vector3.Up * c.Altitude, s.Blood, 40);
            world.Wildlife.Sound(origin, a => a.Play("pop", c.Position + Vector3.Up, 0.7f, 2f));
            c.Removed = true;
            Credit(by, s);
            return;
        }
        Bill drops = BodyDrops(world, s, c.Born);
        world.Arms.People.Drops(c, drops); // the weapon it carried, and the ammo it had left for it
        if (_given.Remove(c.Born, out Bill given)) drops = Less(drops, given); // (what it tossed you is on the ground already)
        if (!EndCreature(world, c, out Vector3 left)) Corpse(world, s, drops, world.Wildlife.WorldOf(c), c, () => c.Removed);
        else if (BagCarrier(s)) DropBag(world, s, drops, left, c.HitDir, c);
        else world.Loot.Leftovers(drops, left, SackColour(s), Claim.None, c);
        if (by == null) return;
        Credit(by, s);
        // One of a band out on a town's ground that never came for them: its people hear of it.
        if (s.Behaviour == Behaviour.Folk && c.Herd?.Party?.Temper.Stance is { } rolled && rolled != Stance.Hostile)
            world.Places.TownHolding(world.Wildlife.WorldOf(c), BandReach)?.Did(Slice.Places.Deed.Kill, by.Body.WorldFeet);
    }

    /// <summary>A kill is worth its experience to the sleeper who made it (none: nobody's); the Stats tab counts the local sleeper's.</summary>
    void Credit(Sleeper by, Species s)
    {
        if (by == null) return;
        if (by == Local) Stats.Kills++;
        by.Progress.Earn(s.Stats.Xp, $"{s.CommonName} brought down");
    }

    /// <summary>How far out from a town its people go about on its ground (bands on its roads), m: your standing with the town is your standing with them.</summary>
    public const float BandReach = 400f;

    /// <summary>Whether a body carries its things in a bag: a person (not a Husk, not a machine).</summary>
    public static bool BagCarrier(Species s) => s.Figure != null && !s.Husk && !s.Mechanical;

    /// <summary>What's left of a bill once another is taken out of it.</summary>
    static Bill Less(Bill from, Bill taken)
    {
        var left = new Bill();
        foreach (var (id, n) in from) if (n > taken[id]) left.Add(id, n - taken[id]);
        return left;
    }

    /// <summary>A person blown apart or burned away: their bag drops from their hip as they go, onto the ground where they were, on the side they didn't fall to.</summary>
    void DropBag(SurfaceZone world, Species s, Bill drops, Vector3 feet, Vector3 fell, object owner)
    {
        if (drops.IsEmpty) return;
        Vector3 back = new(-fell.X, 0f, -fell.Z);
        back = back.LengthSquared() > 1e-4f ? back.Normalized() : Vector3.Back;
        world.Loot.Toss(drops, feet + Vector3.Up * s.Figure.Height * 0.5f, feet + back * 0.45f, "Bag", Lootables.BagColour(s.Figure), Claim.None, owner);
    }

    /// <summary>
    /// What a body holds follows what it was. A machine (robot, drone, cyborg) leaves salvage by its
    /// size: metal, wiring, and a board or plate by chance. A person carries the goods of their trade
    /// (its world's rules' "carried", each by chance) and what their hands held besides a weapon (their weapon
    /// and its ammo are added from what they really had), never meat or hide. An animal, a Husk or a
    /// Hollow leaves meat and hide (no coat has a material of its own yet) and its rare part by chance. Rolled from the world and
    /// whose body it is (<paramref name="born"/>: a creature's <see cref="Creature.Born"/>), so asking again gives the same.
    /// </summary>
    public Bill BodyDrops(SurfaceZone world, Species s, ulong born)
    {
        var rng = new Rng(Seeds.Seed(Worlds.WorldKeyOf(world), born, Roll.Drops));
        var drops = new Bill();
        if (s.Mechanical)
        {
            float r = MathF.Max(0.3f, s.Stats.Radius);
            int bulk = Math.Clamp((int)MathF.Round(r * 4f), 1, 12);
            drops.Add("iron-bar", bulk);
            drops.Add("copper-wire", Math.Max(1, bulk / 2));
            if (rng.Chance(MathF.Min(0.9f, 0.3f + r * 0.3f))) drops.Add("circuit-board", Math.Max(1, bulk / 4));
            if (r >= 1f) drops.Add("hull-plate", Math.Max(1, bulk / 3));
            return drops;
        }
        if (s.Figure != null && !s.Husk)
        {
            switch (s.Figure.Prop)
            {
                // (A weapon and its ammo are what they carried: Slice.Arms.SimArms.Drops.)
                case "hoe" or "cane": if (rng.Chance(0.5f)) drops.Add("iron-bar", 1); break;
                case "umbrella": drops.Add("polymer", 1); break;
            }
            if (world.Data.Rules.Carried.TryGetValue(s.Figure.Role.ToString().ToLowerInvariant(), out var goods))
                foreach (SliceRules.CarriedGood g in goods)
                    if (rng.Chance(g.Chance) && world.Data.Items.Has(g.Item)) drops.Add(g.Item, rng.Between(1, Math.Max(1, g.Most)));
            return drops;
        }
        if (s.Drops.Meat > 0) drops.Add("meat", s.Drops.Meat);
        drops.Add("hide", Math.Max(1, s.Drops.Meat / 3));
        if (s.Drops.RarePart != "" && rng.Chance(s.Drops.RareChance)) drops.Add("rare-tissue", 1);
        return drops;
    }

    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ---- Machines -----------------------------------------------------------------------------

    readonly Dictionary<Constructor, List<(Job job, int done)>> _watch = new();

    /// <summary>
    /// Every machine runs while its world does (T2.7: drawn or not, ARCHITECTURE.md rule 12): the suit fabricator in your bag, and in
    /// every world running each device's constructor and each powered structure's constructors (at the tests' marked time-scale, 1 in
    /// play). A parked world's stand still, caught up by its clock when it runs again (T3.2). Finished runs earn crafting experience;
    /// products with no room wait in the machine (shared/Items).
    /// </summary>
    void TickMachines(float dt)
    {
        double t = dt * CraftTimeScale;
        Craft(Fabricator, t);
        foreach (SurfaceZone world in Worlds.AllZones())
            if (Runs(world)) TickMachinesIn(world, t);
        // Storage the machines filled past what slots show is set down, never lost (only the bag has a fixed grid).
        Local.Pack.Grid.Reconcile();
        if (!Local.Pack.Grid.Overflow.IsEmpty)
        {
            Bill over = Local.Pack.Grid.Overflow.Clone();
            Local.Pack.Storage.TryTake(over); // with their ages
            Local.Pack.Grid.Reconcile();
            SetDown(over, Local.Body.WorldFeet);
        }
        AutoTransmit(dt);
        // A structure's storage stays open while you are in its reach (its area, its comms); anything else within a few steps; an emptied bag is gone at once, and so is a replicator's list with the replicator.
        if (Opened != null && (Opened.Foods is { } foods && foods.Stopped() == "" || Opened.Loot != null && !Local.Body.Zone.Loot.All.Contains(Opened.Loot) || (Opened.Vessel != null
                ? !InReach(Opened.Vessel, Local.Body.Zone, Local.Body.WorldFeet)
                : Opened.Where().DistanceTo(Local.Body.WorldFeet) > 6f))) CloseContainer();
    }

    /// <summary>A world in play whose things step now: arrived, and not parked (its sleepers gone, or nobody's point on it).</summary>
    static bool Runs(SurfaceZone world) => world != null && world.Arrived && world.IsInsideTree() && OwnWorld.Of(world) is { Stepping: true };

    /// <summary>One running world's machines, on its tick: its devices' constructors, its structures' modes and constructors, its loot.</summary>
    void TickMachinesIn(SurfaceZone world, double t)
    {
        foreach (Device d in world.Devices)
        {
            if (d.Constructor == null) continue; // a climate pod's burn is its world's own tick's (SurfaceZone.TickHolders)
            Snapshot(d.Constructor);
            d.Tick(t);
            Finished(d.Constructor);
        }
        foreach (Vessel v in world.Vessels)
        {
            // A vessel on its build stand holds there until its pilot first takes its seat.
            if (v.Stand != null && Local.Body.Seated == v) v.Stand = null;
            v.HoldOnStand();
            v.TickMode(); // its power and its rooms' air are its world's own tick's (SurfaceZone.TickHolders)
            if (v.Machines.Count == 0) continue;
            foreach (Constructor c in v.Machines.Values) Snapshot(c);
            v.TickMachines(t);
            foreach (Constructor c in v.Machines.Values) Finished(c);
        }
        foreach (Device d in world.Devices) d.Grid?.Reconcile();
        world.Loot.Tick();
    }

    /// <summary>
    /// How many stores have their temperature asked in one tick (<see cref="AgeStores"/>): these few, or with more than they get round in
    /// a second, a sixtieth of the stores holding food, so none waits much over a second and no tick asks for them all. One whose place
    /// had to work out the space it is in, the dear part, once for each space, ends the tick's turns.
    /// </summary>
    public const int StoresATick = 4, RoundTicks = 60;

    /// <summary>Play time since the stores' last round was listed, s.</summary>
    double _unaged;

    /// <summary>This round's stores, each with what holds it (a sleeper, a structure and the anchor in it, a loose thing, a device), and whose turn is next.</summary>
    readonly List<(StoragePart Store, object Holder, SurfaceZone World, Int3 Anchor)> _turns = new();
    int _nextTurn;

    /// <summary>How many stores have had their temperature asked since the start (tests).</summary>
    public long StoresAsked { get; private set; }

    /// <summary>
    /// Food spoils (F36), wherever it is: in each sleeper's pack, and in every world in play in each structure's containers, lockers and
    /// fridges, each bag, crate and body, and each device set down. A store works its ages out when it is read
    /// (<see cref="SharedStorage.Clock"/>); here only the rate they run at is found, by the temperature where it is (owner, 21 Dec), a
    /// pack's by what reaches its sleeper: in turn, a few a tick (<see cref="StoresATick"/>), the stores holding food listed anew once a
    /// second or when the last have had their turn, whichever is later. A parked world's are not asked: its food runs on at the rate last
    /// found, as its power and air catch up on the galaxy clock when it is back (till T3.2's segments).
    /// </summary>
    void AgeStores(double seconds)
    {
        _unaged += seconds;
        if (_nextTurn >= _turns.Count)
        {
            if (_unaged < 1) return;
            _unaged = 0;
            _nextTurn = 0;
            _turns.Clear();
            foreach (Sleeper s in _sleepers)
                if (s.Pack.Storage.Spoils) _turns.Add((s.Pack.Storage.Parts[0], s, null, default));
            foreach (SurfaceZone zone in Worlds.AllZones())
            {
                if (!Runs(zone)) continue;
                foreach (Vessel v in zone.Vessels)
                foreach (var (store, anchor) in v.FoodStores()) _turns.Add((store, v, zone, anchor));
                foreach (Lootable l in zone.Loot.All)
                    if (l.Storage.Spoils) _turns.Add((l.Storage.Parts[0], l, zone, default));
                foreach (Device d in zone.Devices)
                    if (d.Storage is { Spoils: true }) _turns.Add((d.Storage.Parts[0], d, zone, default));
            }
        }
        for (int n = 0, few = Math.Max(StoresATick, (_turns.Count + RoundTicks - 1) / RoundTicks); n < few && _nextTurn < _turns.Count; _nextTurn++)
        {
            var (store, holder, world, anchor) = _turns[_nextTurn];
            // (Listed some ticks ago: emptied since, its world parked or freed, or itself taken away.)
            if (!store.Spoils || world != null && !(IsInstanceValid(world) && Runs(world)) || holder is GodotObject node && !IsInstanceValid(node)) continue;
            int floods = world == null ? 0 : world.Places.Floods; // (a pack's turn has no world: it is as cold as its sleeper feels)
            store.Rate = holder switch
            {
                Sleeper s => s.Body.Zone.Data.Rules.Food.RateAt(s.Suit.FeltC),
                Vessel v => v.FoodRate(store, anchor),
                IPlaced thing => world.FoodRate(thing),
                _ => store.Rate,
            };
            StoresAsked++;
            n = world != null && world.Places.Floods != floods ? few : n + 1;
        }
    }

    float _transmitTimer;

    /// <summary>
    /// Auto-transmit (capital-base's rule, at its numbers): a vessel with it on sends what its
    /// storage holds to Home's storage (<see cref="Home"/>, the structure holding the home cryopod) every
    /// half second while Home is within 1 km, or within its comms' reach, whatever fits, never deleting anything.
    /// </summary>
    void AutoTransmit(float dt)
    {
        if ((_transmitTimer -= dt) > 0f) return;
        _transmitTimer = 0.5f;
        if (Home is not { IsWreck: false } home) return;
        Vector3 there = home.Body.WorldPosition.ToGodot();
        foreach (Vessel v in Worlds.AllZones().SelectMany(z => z.Vessels).ToList())
        {
            if (!v.AutoTransmit || v == home || v.Storage.IsEmpty) continue;
            if (!(v.Zone == home.Zone && v.Body.WorldPosition.ToGodot().DistanceTo(there) <= 1000f) && !InComms(v, home.Zone, there)) continue;
            foreach (var (item, n) in v.Storage.Stacks.ToList()) v.Storage.MoveTo(home.Storage, item.Id, n); // ages with them
        }
    }

    void Craft(Constructor c, double dt)
    {
        Snapshot(c);
        c.Tick(dt);
        Finished(c);
    }

    void Snapshot(Constructor c)
    {
        c.Lock ??= item => Local.Progress.ItemAllowed(item) ? null : Local.Progress.LockReason(item.Id);
        if (!c.Busy) { _watch.Remove(c); return; }
        _watch[c] = c.AllJobs.Select(j => (j, j.RunsDone)).ToList();
    }

    /// <summary>Runs finished since the snapshot: a job still queued counts its new runs, one gone finished all it had left.</summary>
    void Finished(Constructor c)
    {
        if (!_watch.TryGetValue(c, out var before)) return;
        var now = c.AllJobs.ToHashSet();
        foreach (var (job, done) in before)
        {
            int runs = now.Contains(job) ? job.RunsDone - done : job.Runs - done;
            if (runs <= 0) continue;
            Stats.Crafted += runs * job.Recipe.Count;
            int xp = runs * Math.Max(1, (int)Math.Round(job.Recipe.Seconds / Local.Progress.Rules.Xp.CraftSecondsPerXp));
            Local.Progress.Earn(xp, $"made {job.Item.Name}");
            if (!now.Contains(job) && job.Lane == Lane.Order) Notices.Post(Slice.Ui.NoticeKind.Made, "MADE", $"{job.Count} {job.Item.Name}");
        }
    }
}
