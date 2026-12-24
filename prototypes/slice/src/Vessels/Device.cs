using System;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using DiegeticUi.Screens;
using Godot;
using Slice.Items;
using Slice.Surface;
using SurvivalVitals.Model;

namespace Slice.Vessels;

/// <summary>
/// A standalone device set down on open ground, held by the world it stands in (<see cref="SurfaceZone.Devices"/>, wrapped with it):
/// the survival constructor, made by the suit fabricator (Empyrion's flow: the suit makes the bare minimum, the placed survival
/// constructor makes the first core, the basics and the next constructor up), its own little structure with a hopper you load from
/// your bag and its panel in the Tab menu's Core tab when you stand next to it, needing no power. Or a survival kit device (DESIGN
/// 726, <see cref="DeviceKit"/>): no core, no power, a slot for fuel it burns from its own storage (owner, 4 Dec: "The pod needs fuel
/// put inside it's storage"): the climate pod burns it slowly to hold the air round it, the survival replicator as it feeds you.
/// Procedural look, no assets. It is what it draws, its screen with it; its collider stands apart (<see cref="IPlaced"/>).
/// </summary>
public partial class Device : Drawn, IEnergySource, IPlaced
{
    /// <summary>Its ID (ARCHITECTURE.md 4): made in play, its world's next count.</summary>
    public ulong Id { get; private init; }
    public string Label;
    public string ItemId;
    /// <summary>Who claims it: whoever set it down (a sleeper's: the Sleepers').</summary>
    public Claim Claim { get; private set; }
    public Constructor Constructor { get; private set; }
    /// <summary>The survival kit device it is (none: a constructor).</summary>
    public DeviceKit Kit { get; private set; }
    /// <summary>A survival replicator's feeding (survival-vitals' model), drawing energy from the fuel in its slot; null for anything else.</summary>
    public Replicator Replicator { get; private set; }
    /// <summary>Its hopper (a kit device's is its one fuel slot).</summary>
    public ItemGrid Grid { get; private set; }
    public SharedStorage Storage => Grid?.Storage;
    MeshInstance3D _panel;
    LampMaterial _panelMaterial;

    /// <summary>The device's collider (rays that hit it mean it).</summary>
    public StaticBody3D Collider { get; private set; }
    public Vessel HeldBy { get; set; }
    public Transform3D At { get; set; }
    bool IPlaced.Solid => true;
    Drawn IPlaced.Drawn => this;

    /// <summary>The hopper's room, storage units.</summary>
    public const double Capacity = 1500;

    /// <summary>The survival climate pod's item (tests name it).</summary>
    public const string ClimateItem = "survival-climate-pod";

    public bool IsClimate => Kit == DeviceKit.Climate;

    /// <summary>A kit device with fuel alight (a climate pod: the air round it holds its band, <see cref="Slice.Player.Suit"/>).</summary>
    public bool Running => _units > 0;

    /// <summary>Fuel units left in what is alight now, not counting the slot.</summary>
    double _units;

    /// <summary>The fuel units burning in it now, not counting its slot's (its record keeps them).</summary>
    public double Alight => _units;

    /// <summary>Fuel units a climate pod burns a second (the game's rules, the same in every world it stands in).</summary>
    double _burn;

    /// <summary>Fuel units it holds: what is alight and what the slot holds.</summary>
    public double FuelLeft => _units + Grid.Storage.Stacks.Sum(s => (double)s.Item.FuelUnits * s.Count);

    /// <summary>A climate pod's seconds of burn left.</summary>
    public double SecondsLeft => FuelLeft / _burn;

    /// <summary>
    /// A survival kit device set down (its item's <see cref="ItemDef.Kit"/>), with an empty fuel slot: a fuel item in it is lit one at
    /// a time as fuel is drawn. Picked up, it goes back in the pack with the slot's fuel; what was alight is spent.
    /// </summary>
    /// <param name="id">the ID it had, put back from its record; 0 for one set down now</param>
    public static Device PlaceKit(SurfaceZone zone, ItemDef item, Vector3 at, float yaw, Claim claim, ulong id = 0)
    {
        if (item.Kit == DeviceKit.None) throw new ArgumentException($"{item.Id} is no survival kit device");
        var storage = new SharedStorage(zone.Data.Items, "Fuel", FuelRoom) { Clock = zone.Game.ClockNow };
        var d = new Device { Id = id != 0 ? id : zone.Game.Worlds.Made(zone), Name = item.Name.Replace(" ", ""), Label = item.Name, ItemId = item.Id, Kit = item.Kit, Claim = claim, _burn = zone.Data.Rules.ClimateNode.BurnPerSecond, Grid = new ItemGrid(storage, 1, 1) };
        if (item.Kit == DeviceKit.Replicator) d.Replicator = new Replicator { Tier = zone.Data.Food.Portable, Energy = d };
        return SetDown(zone, d, at, yaw);
    }

    /// <summary>The fuel slot's room, storage units.</summary>
    const double FuelRoom = 10;

    /// <summary>Draws fuel units: the slot's fuel lit one item at a time as what is alight runs out; with none, as far as it goes.</summary>
    void Take(double units)
    {
        while (_units < units && Grid.Storage.Stacks.FirstOrDefault(s => s.Item.FuelUnits > 0).Item is { } fuel)
        {
            Grid.Storage.Remove(fuel.Id, 1);
            _units += fuel.FuelUnits;
        }
        _units = Math.Max(0, _units - units);
    }

    // A replicator's energy is its fuel (food.json: energy per unit).
    double IEnergySource.Available => FuelLeft * Replicator.Tier.EnergyPerFuelUnit;
    void IEnergySource.Draw(double amount) => Take(amount / Replicator.Tier.EnergyPerFuelUnit);

    /// <summary>
    /// A device its record kept put back where it stood, turned as it was, holding what it held (what its run had taken in its hopper, and what
    /// that has no room for set down by it) with its fuel still alight. The jobs it had queued aren't kept, as no machine's are.
    /// </summary>
    internal static Device PutBack(SurfaceZone zone, string itemId, Transform3D at, Claim claim, ulong id, Bill held, double alight)
    {
        ItemCatalogue items = zone.Data.Items;
        if (!items.TryGet(itemId, out ItemDef item)) { GD.PrintErr($"fold: a {itemId} didn't come back: the game has none"); return null; }
        Device d = item.Kit != DeviceKit.None ? PlaceKit(zone, item, at.Origin, 0f, claim, id) : Place(zone, items.Machines.All.First(m => m.ItemId == itemId), itemId, at.Origin, 0f, claim, id);
        d.GlobalTransform = at;
        zone.Loot.Spill(d.Storage.AddAll(items.Still(held)), d.Front, claim, null);
        d._units = alight;
        d.Grid.Reconcile();
        return d;
    }

    public static Device Place(SurfaceZone zone, MachineDef machine, string itemId, Vector3 at, float yaw, Claim claim, ulong id = 0)
    {
        var storage = new SharedStorage(zone.Data.Items, machine.Name, Capacity) { Clock = zone.Game.ClockNow };
        var d = new Device { Id = id != 0 ? id : zone.Game.Worlds.Made(zone), Name = machine.Name.Replace(" ", ""), Label = machine.Name, ItemId = itemId, Claim = claim };
        d.Grid = new ItemGrid(storage, 8, 5, growable: true);
        d.Constructor = new Constructor(zone.Data.Items, machine, storage, zone.Settings.Rules) { SetDown = left => zone.Loot.Spill(left, d.Front, claim, null) };
        return SetDown(zone, d, at, yaw);
    }

    /// <summary>A device made, given its look and its body and stood in a world.</summary>
    static Device SetDown(SurfaceZone zone, Device d, Vector3 at, float yaw)
    {
        d.AddChild(Look(d.Kit, out d._panel, out d._panelMaterial));
        d.Collider = new StaticBody3D { Name = d.Name, CollisionMask = 0 };
        d.Collider.AddChild(d.Kit switch
        {
            DeviceKit.Climate => new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.5f, Height = 1.2f }, Position = Vector3.Up * 0.6f },
            DeviceKit.Replicator => new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.6f, 0.9f, 0.5f) }, Position = Vector3.Up * 0.45f },
            _ => new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.1f, 1.25f, 0.8f) }, Position = Vector3.Up * 0.625f },
        });
        d.At = new Transform3D(new Basis(Vector3.Up, yaw), at);
        zone.Put(d);
        zone.Devices.Add(d);
        return d;
    }

    /// <summary>
    /// A device's look, meshes only: the climate pod is a squat vented drum on a plinth, its ring lit while it runs; the survival
    /// replicator a small teal cabinet, its band lit while it has fuel; anything else a constructor's cabinet on hazard feet.
    /// Procedural, no assets. The inventory icon is this same model.
    /// </summary>
    static Node3D Look(DeviceKit kit, out MeshInstance3D panel, out LampMaterial panelMaterial)
    {
        var root = new Node3D { Name = "Look" };
        var dark = new StandardMaterial3D { AlbedoColor = new Color("1b263b"), Roughness = 0.7f };
        MeshInstance3D Add(Mesh mesh, Vector3 at, Material material)
        {
            var m = new MeshInstance3D { Mesh = mesh, Position = at, MaterialOverride = material };
            root.AddChild(m);
            return m;
        }
        if (kit == DeviceKit.Climate)
        {
            var drum = new StandardMaterial3D { AlbedoColor = new Color("6c757d"), Roughness = 0.5f, Metallic = 0.5f };
            panelMaterial = new LampMaterial(new Color("2ec4b6"), 0.15f);
            Add(new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.55f, Height = 0.12f }, Vector3.Up * 0.06f, dark);
            Add(new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.42f, Height = 0.9f }, Vector3.Up * 0.57f, drum);
            panel = Add(new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.37f, Height = 0.08f }, Vector3.Up * 0.72f, panelMaterial);
            Add(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.3f, Height = 0.14f }, Vector3.Up * 1.09f, dark);
            return root;
        }
        var shell = new StandardMaterial3D { AlbedoColor = new Color("0a9396"), Roughness = 0.55f, Metallic = 0.3f };
        panelMaterial = new LampMaterial(new Color("f4a100"), 0.6f);
        if (kit == DeviceKit.Replicator)
        {
            // The shell in two, above and below its band, both standing on the plinth: nothing passes through anything.
            Add(new BoxMesh { Size = new Vector3(0.6f, 0.58f, 0.5f) }, Vector3.Up * 0.35f, shell);
            Add(new BoxMesh { Size = new Vector3(0.6f, 0.14f, 0.5f) }, Vector3.Up * 0.83f, shell);
            panel = Add(new BoxMesh { Size = new Vector3(0.62f, 0.12f, 0.52f) }, Vector3.Up * 0.7f, panelMaterial);
            Add(new BoxMesh { Size = new Vector3(0.34f, 0.22f, 0.02f) }, new Vector3(0f, 0.42f, -0.261f), dark); // stood 1 mm off the shell's front
            Add(new BoxMesh { Size = new Vector3(0.66f, 0.06f, 0.56f) }, Vector3.Up * 0.03f, dark); // its plinth
            return root;
        }
        Add(new BoxMesh { Size = new Vector3(1.1f, 1.15f, 0.8f) }, Vector3.Up * 0.575f, shell);
        Add(new BoxMesh { Size = new Vector3(1.16f, 0.12f, 0.86f) }, Vector3.Up * 1.2f, dark);
        Add(new BoxMesh { Size = new Vector3(0.7f, 0.35f, 0.02f) }, new Vector3(0f, 0.85f, -0.41f), dark);
        panel = Add(new BoxMesh { Size = new Vector3(0.62f, 0.08f, 0.02f) }, new Vector3(0f, 0.45f, -0.41f), panelMaterial);
        // Hazard feet.
        foreach (float x in new[] { -0.45f, 0.45f })
            Add(new BoxMesh { Size = new Vector3(0.18f, 0.08f, 0.9f) }, new Vector3(x, 0.04f, 0f), dark);
        return root;
    }

    /// <summary>The model of a device item, as the world and the inventory icon show it.</summary>
    public static ItemModel Model(DeviceKit kit) => new() { Root = Look(kit, out _, out _) };

    /// <summary>Runs its constructor, or a climate pod's burn; its panel glows while it works (a replicator's while it has fuel).</summary>
    public void Tick(double dt)
    {
        switch (Kit)
        {
            case DeviceKit.Climate:
                Take(_burn * dt);
                _panelMaterial.Glow = Running ? 2.2f : 0.15f;
                return;
            case DeviceKit.Replicator:
                _panelMaterial.Glow = FuelLeft > 0 ? 1.6f : 0.15f;
                return;
        }
        Constructor.Tick(dt);
        if (_panelMaterial != null) _panelMaterial.Glow = Constructor.Works ? 2.2f : 0.6f;
    }

    /// <summary>Where it stands, at the middle of its front.</summary>
    public Vector3 Front => GlobalTransform * new Vector3(0f, 0.8f, -0.45f);
}
