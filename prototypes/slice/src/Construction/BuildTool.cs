using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

/// <summary>What placing something new starts.</summary>
public enum NewThing { None, Base, Device }

/// <summary>
/// Building with what is on the toolbar, on building's structure model and rules (attach through
/// a shared face, one core, nothing lost when something is cut loose), its ghosts and mesher,
/// and shared/Items' rule that blocks are craftable items (Empyrion's way).
///
/// A block item in hand places that block, in any of its shapes or sizes (wheel: shape or door
/// size, R / T rotate, X mirror), on the face under the crosshair, and only on a structure: every
/// structure starts with its core. Any block goes on any structure. In Survival each placement uses one item from the
/// source you chose: your own toolbar's stack, or, on the structure toolbar, the shared storage of
/// the structure you are building on while you are in its area. An empty stack can't place.
/// Taking a block down (the Sleeper tool's deconstruct mode, or right click with a block in
/// hand) gives its item back, whole: to your bag (the structure's storage when you build from the
/// structure toolbar), then the structure's storage, then a container on the ground. Creative is
/// free and unlimited, with every block available, and follows the same core-first rule.
///
/// A core item in hand founds a new structure on open ground, a base fixed where it stands, and
/// the CORE tab sets its mode. A device
/// item (the survival constructor) is set down as itself. The blueprint projector is not
/// on the toolbar: the BLUEPRINTS tab starts it (<see cref="Project"/>), and it builds a blueprint block by
/// block while the button is held, each block one item from your bag.
/// </summary>
public sealed partial class BuildTool
{
    /// <summary>The world it acts on: the one its sleeper is in, read on every use, so it builds wherever they are (tests' world probe reads it).</summary>
    public SurfaceZone Zone => _user.Body.Zone;
    /// <summary>The sleeper building, and their body now (a new one after each respawn).</summary>
    readonly Sleeper _user;
    /// <summary>The view its ghosts are drawn in (outside every world, so drawn in whichever is), and its whole placements step under.</summary>
    readonly Node3D _view;
    Survivor _survivor => _user.Body;
    readonly PlayerInventory _pack;
    readonly SliceRules.BuildRules _rules;
    readonly GhostPreview _ghosts;
    readonly MeshInstance3D _planGhost, _deviceGhost;
    readonly Catalogue _catalogue;
    readonly BlockPlacer _placer;
    public Progress Progress;

    /// <summary>The blueprint projector is running (started from the BLUEPRINTS tab, not the toolbar).</summary>
    public bool Projecting { get; private set; }

    public int Rot = Orientations.Identity;
    public bool MirrorX;

    /// <summary>The blueprint being followed and the vessel growing from it.</summary>
    public Structure Plan { get; private set; }
    public Vessel Underway { get; private set; }

    /// <summary>Blocks of the plan still to place, nearest the core first.</summary>
    public IReadOnlyList<(Int3 cell, Block block)> Remaining => _remaining;

    /// <summary>Blocks placed, taken down, and block items used since the start (tests, stats).</summary>
    public int Placed { get; private set; }
    public int TakenDown { get; private set; }
    public readonly SortedDictionary<string, int> Spent = new(StringComparer.Ordinal);

    /// <summary>What the tool says: "No Steel block (large) left", "the Skiff is complete".</summary>
    public event Action<string, Color> Said;

    /// <summary>A wreck was claimed with a core set into it (news, for the notices and tests).</summary>
    public event Action<Vessel> Claimed;

    /// <summary>A structure came into being (a core placed), or was finished from its blueprint.</summary>
    public event Action<Vessel> Started, Finished;

    /// <summary>A block was placed, and the experience it is worth.</summary>
    public event Action<Vessel, int> BlockPlaced;

    /// <summary>A device was set down.</summary>
    public event Action<Device> DeviceSet;

    /// <summary>Things that had nowhere to go, set down at a place.</summary>
    public event Action<Bill, Vector3> Spilled;

    // Aim, each tick.
    public bool HasTarget { get; private set; }
    public Vessel TargetVessel { get; private set; }
    public Int3 TargetCell { get; private set; }
    public Int3 PlaceCell { get; private set; }
    public string Verdict { get; private set; } = "";
    public Vector3 GroundPoint => _groundPoint;
    Vector3 _groundPoint;
    bool _onGround;

    readonly List<(Int3 cell, Block block)> _remaining = new();
    float _placeTimer;
    bool _planDirty = true;
    int _structures;

    public BuildTool(Sleeper user, Node3D view)
    {
        _user = user;
        _view = view;
        _pack = user.Pack;
        Progress = user.Progress;
        SurfaceZone zone = user.Body.Zone; // (the game's data and rules: the same in every world)
        _rules = zone.Data.Rules.Build;
        _catalogue = zone.Data.Catalogue;
        Shape = _catalogue.Cube;
        _placer = new BlockPlacer(zone.Data.Items, zone.Settings.Rules, new CrateYard(zone.Data.Items));
        _ghosts = new GhostPreview { Name = "BuildGhosts" };
        view.AddChild(_ghosts);
        _planGhost = new MeshInstance3D
        {
            Name = "BlueprintGhost", MaterialOverride = BlockMaterials.Ghost(GhostPreview.Valid, 0.18f), Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        view.AddChild(_planGhost);
        _deviceGhost = new MeshInstance3D
        {
            Name = "DeviceGhost", Mesh = new BoxMesh { Size = new Vector3(1.1f, 1.2f, 0.8f) }, Visible = false,
            MaterialOverride = BlockMaterials.Ghost(GhostPreview.Valid, 0.3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        view.AddChild(_deviceGhost);
    }

    bool Creative => Zone.Settings.Rules.Creative;
    ItemCatalogue Items => Zone.Data.Items;

    /// <summary>The shape armour goes down in, picked on the tile table (the cube to start).</summary>
    public ShapeDef Shape { get; private set; }

    /// <summary>The size picked on the tile table for each variant group (a door's), and the style, by its id, for each device function (none to start: the first its table shows).</summary>
    readonly Dictionary<string, BlockType> _variants = new();
    readonly Dictionary<string, string> _styles = new();

    /// <summary>The block type of an item in hand, or null.</summary>
    public BlockType TypeOf(string itemId) =>
        itemId == null || !Items.TryGet(itemId, out ItemDef item) || !item.IsBlock ? null
        : item.IsUniversalDeco ? CurrentDeco()?.Living : _catalogue.TryGetType(item.BlockId, out BlockType t) ? t : null;

    /// <summary>
    /// The tile table's pages for a block: armour's shape families, and a window's frames after them; the weapons' pages (FIXED GUNS, TURRETS, HEAVY TURRETS), a tile
    /// for each weapon in each style; a device's family, its styles (A first) in each of its group's sizes; none for a device with one
    /// look. Each tile carries what its shape or style seals.
    /// </summary>
    public IReadOnlyList<Slice.Ui.TilePage> Pages(BlockType t)
    {
        if (t.IsArmor)
        {
            var shapes = _catalogue.ShapeFamilies.Select(f => new Slice.Ui.TilePage(f.Name, f.Shapes.Select(s => new Slice.Ui.Tile(s.Id, s.Name, new(Slice.Ui.IconModelKind.Shape, s.Id), s.Faces)).ToList())).ToList();
            if (t.Transparent)
                shapes.Add(new Slice.Ui.TilePage("frames", Enum.GetValues<WindowFrame>().Select(f => new Slice.Ui.Tile(FrameTile + f, f.ToString(),
                    new(Slice.Ui.IconModelKind.Block, Catalogue.FramedKey(t, f)), _catalogue.Cube.Faces, Also: f == Frame)).ToList()));
            return shapes;
        }
        Slice.Ui.Tile Tile(BlockType v, int style, string label)
        {
            BlockType look = v.Styles?[style] ?? v;
            string key = Catalogue.StyledKey(v, style);
            return new Slice.Ui.Tile(key, label, new(Slice.Ui.IconModelKind.Block, key), Dirs.All.Select(look.SealOn).ToArray());
        }
        if (t.Page != null)
            return _catalogue.Types.Skip(1).Where(v => v.Page != null).GroupBy(v => v.Page)
                .Select(p => new Slice.Ui.TilePage(p.Key, p.SelectMany(v => v.StyleOrder.Select(k => Tile(v, k, k == v.FirstStyle ? v.Name : $"{v.Name}, {v.Styles[k].StyleName}"))).ToList())).ToList();
        IReadOnlyList<BlockType> sizes = _catalogue.VariantsOf(t);
        var tiles = new List<Slice.Ui.Tile>();
        for (int style = 0; style < sizes.Max(v => v.StyleCount); style++)
            foreach (BlockType v in sizes.Where(v => style < v.StyleCount))
                tiles.Add(Tile(v, style, t.Group == null ? (v.Styles?[style] ?? v).StyleName : style == 0 ? v.Name : $"{v.Name} {v.Styles[style].StyleName}"));
        return tiles.Count > 1 ? new[] { new Slice.Ui.TilePage(t.Group ?? t.Function, tiles) } : Array.Empty<Slice.Ui.TilePage>();
    }

    /// <summary>The frame the next window blocks get, picked on their tile table's own page.</summary>
    public WindowFrame Frame { get; set; }
    const string FrameTile = "frame:";

    /// <summary>The look the next hover bike is set down in, picked on the tile table (the default to start).</summary>
    public string BikeStyle { get; set; } = Slice.Vehicles.BikeModel.Styles[0].Id;

    /// <summary>The tile table's page for the hover bike in hand: its looks, which seal nothing.</summary>
    public IReadOnlyList<Slice.Ui.TilePage> BikePages() =>
        new[] { new Slice.Ui.TilePage("Hover bike", Slice.Vehicles.BikeModel.Styles.Select(s => new Slice.Ui.Tile(s.Id, s.Name, new(Slice.Ui.IconModelKind.Bike, s.Id), null)).ToList()) };

    /// <summary>The table every weapon shares.</summary>
    const string Weapons = "weapons";

    /// <summary>Which pages a block's table remembers its page and pick by: armour's, the weapons', or its device family's.</summary>
    public static string TableOf(BlockType t) => t.IsArmor ? "armour" : t.Page != null ? Weapons : t.Group ?? t.Function;

    /// <summary>The tile picked now for a block: its shape for armour, else its group's size in its function's style.</summary>
    public string Picked(BlockType t) => t.IsArmor ? Shape.Id : Catalogue.StyledKey(Variant(t), StyleOf(Variant(t)));

    /// <summary>Picks a tile for a block: a shape for armour, a size and style for a device.</summary>
    public void Pick(BlockType t, string id)
    {
        if (id.StartsWith(FrameTile)) Frame = Enum.Parse<WindowFrame>(id[FrameTile.Length..]);
        else if (t.IsArmor) Shape = _catalogue.Shape(id);
        else if (_catalogue.TryGetStyled(id, out BlockType v, out int style))
        {
            if (t.Group != null || t.Page != null) _variants[TableOf(t)] = v;
            _styles[v.Function] = (v.Styles?[style] ?? v).StyleId;
        }
    }

    /// <summary>The size picked for a type's group (a door's), or the weapon picked on the weapons' table; any other type is itself.</summary>
    BlockType Variant(BlockType t) => (t.Group != null || t.Page != null) && _variants.TryGetValue(TableOf(t), out BlockType v) ? v : t;

    /// <summary>The style picked for a device's function, if this type has it (else the one its table shows first).</summary>
    int StyleOf(BlockType t) => _styles.TryGetValue(t.Function, out string id) && System.Array.FindIndex(t.Styles ?? new[] { t }, s => s.StyleId == id) is >= 0 and var style ? style : t.FirstStyle;
    public void Rotate(int axis) => Rot = Orientations.Rotate(Rot, axis, 1);

    public void Hide()
    {
        if (_decoGhost != null) _decoGhost.Visible = false;
        _ghosts.HideGhosts();
        _ghosts.HideOutline();
        _planGhost.Visible = false;
        _deviceGhost.Visible = false;
        _drag = null; // a field being drawn is let go
        if (_fieldGhost != null) _fieldGhost.Visible = false;
    }

    /// <summary>The ghost and the label for what is in hand, and acting on the buttons.</summary>
    public void Tick(float dt, HandKind hand, Slot slot, int slotIndex, bool held, bool pressed, bool removePressed)
    {
        if (Projecting) hand = HandKind.Blueprint;
        string item = slot.Block ?? slot.Item;
        switch (hand)
        {
            case HandKind.Block: TickBlock(item, slotIndex, pressed, removePressed); break;
            case HandKind.Core: TickNew(NewThing.Base, item, slotIndex, pressed); break;
            case HandKind.Device when FieldRules.TierOf(item) != null: TickField(Items.Item(item), slotIndex, held, pressed, removePressed); break;
            case HandKind.Device: TickNew(NewThing.Device, item, slotIndex, pressed); break;
            case HandKind.Blueprint:
                if (Plan == null && Underway == null) Follow(Zone.Data.Blueprint(_rules.StarterBlueprint));
                TickBlueprint(dt, held, pressed, removePressed);
                break;
            default: Hide(); break;
        }
    }

    /// <summary>
    /// The Sleeper tool's aim at what it takes down (Empyrion's multi-tool pick-up): a block or a deco piece of a structure (wrecks
    /// too), outlined, or a survival kit device of ours (a climate pod, a replicator: DESIGN 699, "the tool's take-down mode packs it
    /// up"), each saying what comes back. False when it is on none. <see cref="TakeDown"/> takes it.
    /// </summary>
    public bool AimTakeDown()
    {
        _planGhost.Visible = false;
        _deviceGhost.Visible = false;
        _ghosts.HideGhosts();
        TargetDevice = Zone.Look(_survivor, _rules.Reach, Mask.Use, out LookHit near) && Zone.Devices.FirstOrDefault(d => d.Collider == near.Collider) is { Kit: not DeviceKit.None } kit && kit.Claim.Ours ? kit : null;
        if (TargetDevice != null)
        {
            _ghosts.HideOutline();
            Verdict = $"{TargetDevice.Label} · +1 {TargetDevice.Label}";
            return true;
        }
        Aim(wrecks: true);
        if (DecoToDeconstruct(out string decoVerdict))
        {
            _ghosts.HideOutline();
            Verdict = decoVerdict;
            return true;
        }
        if (!HasTarget || TargetVessel == null || !TargetVessel.Structure.TryGet(TargetCell, out Block b))
        {
            _ghosts.HideOutline();
            Verdict = "";
            return false;
        }
        Structure s = TargetVessel.Structure;
        _ghosts.ShowOutline(TargetVessel.DrawTransform, s, TargetCell, new Color(0.45f, 0.7f, 1f, 0.9f));
        Bill back = s.FieldAt(s.AnchorOf(TargetCell)) is ForceField whole ? BuildingBridge.Gives(Items, s, whole) : BuildingBridge.Gives(Items, s, s.AnchorOf(TargetCell));
        if (s.TypeOf(b).IsCore) Verdict = CoreStays;
        else Verdict = Creative ? s.TypeOf(b).Name : $"{s.TypeOf(b).Name} · +{Items.Describe(back, 3)}";
        return true;
    }

    /// <summary>Takes down a block the Sleeper tool's blast took apart (a field's emitter, the whole field), or the deco piece <see cref="AimTakeDown"/> is on there.</summary>
    public void TakeDown(Vessel v, Int3 cell)
    {
        if (TargetVessel == v && DecoToDeconstruct(out _)) RemoveDecoNear(v);
        else Remove(v, cell);
    }

    /// <summary>The survival kit device of ours <see cref="AimTakeDown"/> is on, or null.</summary>
    public Device TargetDevice { get; private set; }

    /// <summary>Takes down a survival kit device of ours: it goes back in the bag with the fuel in its slot (what was alight is spent), set down beside you if the bag is full.</summary>
    public void TakeDown(Device kit)
    {
        var back = new Bill();
        back.Add(kit.ItemId, 1);
        foreach (var (id, n) in kit.Storage.Contents) back.Add(id, n);
        Zone.TakeDown(kit);
        TakenDown++;
        GiveBack(back, null, kit.GlobalPosition);
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, kit.GlobalPosition, 0.9f, -6f);
        Said?.Invoke($"+{Items.Describe(back, 3)}", Tones.Text);
    }

    /// <summary>Starts the blueprint projector (from the BLUEPRINTS tab): the blueprint's ghost (the Skiff's if none is given) follows the crosshair until a click sets it down.</summary>
    /// <param name="cargo">The cargo it can come with, made last, once every block and deco piece is on; null for one with none.</param>
    /// <param name="file">The library's file it is, by which it is taken up again (<see cref="TakeUp"/>).</param>
    /// <param name="stocked">It comes with that cargo, until it is told otherwise (<see cref="ComeEmpty"/>).</param>
    public void Project(Structure blueprint = null, IReadOnlyList<CargoLot> cargo = null, string file = null, bool stocked = true)
    {
        Follow(blueprint ?? Zone.Data.Blueprint(_rules.StarterBlueprint));
        Loading = cargo is { Count: > 0 } ? new CargoLoading(cargo) : null;
        File = file;
        Stocked = stocked;
        Projecting = true;
    }

    /// <summary>Puts the projector away.</summary>
    public void StopProjecting()
    {
        Projecting = false;
        Plan = null;
        Underway = null;
        Loading = null;
        File = null;
        _ship = 0;
        _planGhost.Visible = false;
    }

    // ---- Blocks ----------------------------------------------------------------------------------

    void TickBlock(string itemId, int slotIndex, bool place, bool remove)
    {
        // The deco block in hand places the gallery's piece: a living fitting as a block like any other (T7.40), else a deco piece.
        BlockType type = null;
        ItemDef item = null;
        if (itemId != null && Items.TryGet(itemId, out item) && item.IsUniversalDeco)
        {
            if (CurrentDeco()?.Living is not BlockType living)
            {
                TickDeco(item, slotIndex, place, remove);
                return;
            }
            type = living;
        }
        if (_decoGhost != null) _decoGhost.Visible = false;
        _planGhost.Visible = false;
        _deviceGhost.Visible = false;
        Aim();
        if (type == null && (itemId == null || !Items.TryGet(itemId, out item) || !item.IsBlock || !_catalogue.TryGetType(item.BlockId, out type)))
        {
            Hide();
            Verdict = itemId != null && Items.TryGet(itemId, out ItemDef d) && d.Family == BlockFamily.Deco ? $"{d.Name} · NOT PLACEABLE" : "";
            return;
        }
        // A size or style picked on the table; a weapon picked there is its own item, so it goes down in place of the one in hand
        // only in Creative (in Survival the weapon in hand is the one placed).
        BlockType variant = Variant(type);
        if (type.Page == null) type = variant;
        else if (Creative && Items.BlockItem(BuildingBridge.ItemBlockOf(variant)) is ItemDef picked) (type, item) = (variant, picked);
        if (!HasTarget || TargetVessel == null)
        {
            Hide();
            Verdict = HasTarget ? "NO STRUCTURE · CORE FIRST" : "";
            if (remove && HasTarget) Said?.Invoke(Verdict, Tones.Caution);
            return;
        }
        Structure s = TargetVessel.Structure;
        Block b = Make(s, type, AutoOrient(type, Rot));
        // A block spanning several cells grows out from the face it's built on; its anchor may sit away from the aimed cell.
        Int3 anchor = Footprint.AnchorFor(s.LookOf(b), b.Rot, PlaceCell, Dirs.Closest((PlaceCell - TargetCell).ToVector3()));
        var copies = Copies(s, anchor, b);
        string why = Problem(TargetVessel, anchor, b) ?? SourceProblem(TargetVessel, item, slotIndex, copies.Count * type.Units);
        var tinted = copies.Select(c => (c.cell, c.block, Problem(TargetVessel, c.cell, c.block) == null ? GhostPreview.Valid : GhostPreview.Invalid)).ToList();
        if (why != null) tinted = tinted.Select(t => (t.cell, t.block, GhostPreview.Invalid)).ToList();
        string form = type.IsArmor ? $", {Shape.Name}{(type.Transparent ? $", {Frame} frame" : "")}" : (type.Group != null ? $", {Footprint.Label(type, _catalogue.Grid.CellSize)}" : "") + (b.Shape != 0 || type.FirstStyle != 0 ? $", {s.LookOf(b).StyleName}" : "");
        Verdict = why ?? $"{item.Name}{form} · {Available(TargetVessel, item, slotIndex)}";
        _ghosts.ShowGhosts(TargetVessel.DrawTransform, s, tinted);
        if (Aiming.Of(s.LookOf(b)) != null) _ghosts.ShowArc(TargetVessel.DrawTransform, s, anchor, b);
        else _ghosts.HideArc();
        if (type.Multi) _ghosts.ShowBlocked(TargetVessel.DrawTransform, s, copies.SelectMany(c => Building.Blocked(s, c.cell, c.block)).ToList());
        _ghosts.ShowOutline(TargetVessel.DrawTransform, s, TargetCell, new Color(1, 1, 1, 0.8f));
        if (place)
        {
            if (why != null) Said?.Invoke(why, Tones.Caution);
            else foreach (var (cell, block) in copies) TryPlace(TargetVessel, cell, block, quiet: cell != anchor, slotIndex);
        }
        if (remove) Remove(TargetVessel, TargetCell);
    }

    /// <summary>The remote toolbar is in use: blocks come from the origin core's storage, never your bag.</summary>
    bool FromStructure => _pack.OnRemoteBar;

    /// <summary>Can a structure's storage be drawn on from a point: is it a linkable structure, and the point in its area?</summary>
    public bool CanDrawFrom(Vessel v, Vector3 at) => v.IsPlayers && StructureArea.Contains(v, at, _rules.Area);

    /// <summary>How many of the block item the chosen source holds: "12 in your stack", "340 in Base 1".</summary>
    public string Available(Vessel v, ItemDef item, int slotIndex)
    {
        if (Creative) return "free";
        if (FromStructure) return $"{_pack.HandSource.Count(item.Id)} in {_pack.HandRemote?.Origin}";
        Slot slot = _pack.Grid[slotIndex];
        return $"{(slot.Item == item.Id ? slot.Count : 0)} in your stack";
    }

    /// <summary>Why the chosen source can't pay for <paramref name="n"/> placements on this structure, or null.</summary>
    string SourceProblem(Vessel v, ItemDef item, int slotIndex, int n = 1)
    {
        if (Creative) return null;
        if (FromStructure)
        {
            RemoteSlot slotRef = _pack.HandRemote;
            if (slotRef == null || slotRef.ItemId != item.Id) return $"REMOTE SLOT · NO {item.Name}";
            if (!_pack.HandUsable) return $"{slotRef.Origin.ToUpperInvariant()} STORAGE · OUT OF RANGE";
            return slotRef.Count >= n ? null : $"{slotRef.Origin.ToUpperInvariant()} STORAGE · {slotRef.Count} {item.Name}";
        }
        Slot slot = _pack.Grid[slotIndex];
        if (slot.Block != null) return $"{item.Name} · CREATIVE";
        return slot.Item == item.Id && slot.Count >= n ? null : $"{item.Name} · STACK {(slot.Item == item.Id ? slot.Count : 0)}";
    }

    /// <summary>Uses one block item from the chosen source (nothing in Creative). False if it has none.</summary>
    bool Take(Vessel v, ItemDef item, int slotIndex, int n)
    {
        if (Creative) return true;
        if (FromStructure) return _pack.HandUsable && _pack.HandSource.Count(item.Id) >= n && _pack.HandSource.Remove(item.Id, n) == n;
        Slot slot = _pack.Grid[slotIndex];
        if (slot.Item != item.Id || slot.Count < n) return false;
        for (int i = 0; i < n; i++) _pack.Grid.TakeOne(slotIndex);
        return true;
    }

    /// <summary>Uses one of the item in hand: from your stack, or from the remote slot's storage.</summary>
    bool TakeHand(string itemId, int slotIndex) => FromStructure ? _pack.HandUsable && _pack.HandSource.Remove(itemId, 1) == 1 : _pack.Grid.TakeOne(slotIndex);

    /// <summary>Which way the block face aimed at looks, in its structure's frame, and how far off whatever is aimed at is (the reach, for nothing).</summary>
    N.Vector3 _aimNormal;
    float _aimDistance;

    /// <summary>
    /// What the crosshair is on, in the world its sleeper is in: a structure's block face, or open ground. In a world with no ground
    /// (space) a look that meets nothing ends in open space at the reach, and that is where a new thing is set down, pinned there as
    /// a base in space is.
    /// </summary>
    void Aim(bool wrecks = false)
    {
        HasTarget = false;
        TargetVessel = null;
        _onGround = false;
        _aimDistance = _rules.Reach;
        if (!Zone.Look(_survivor, _rules.Reach, Mask.Solid, out LookHit hit))
        {
            if (Zone.HasGround) return;
            _groundPoint = _survivor.WorldEye() + _survivor.WorldLook() * _rules.Reach;
            _onGround = HasTarget = true;
            return;
        }
        _aimDistance = hit.Distance;
        if (hit.Vessel is Vessel v && (wrecks || !v.IsWreck))
        {
            if (!v.Structure.Has(hit.Cell)) return;
            TargetCell = hit.Cell;
            N.Vector3 n = MathX.Unrotate(v.Body.WorldRotation, hit.Normal.ToNumerics());
            PlaceCell = TargetCell + Dirs.Closest(n).Vec();
            _aimNormal = n;
            TargetVessel = v;
            HasTarget = true;
            return;
        }
        if (hit.Vessel == null && Zone.Host.BodyOf(hit.Collider) == null)
        {
            _groundPoint = hit.Point;
            _onGround = true;
            HasTarget = true;
        }
    }

    // ---- New structures and devices -------------------------------------------------------------

    void TickNew(NewThing what, string itemId, int slotIndex, bool place)
    {
        _planGhost.Visible = false;
        _ghosts.HideOutline();
        Aim();
        if (what != NewThing.Device && ClaimAim(what, itemId, slotIndex, place)) return;
        if (!_onGround)
        {
            Hide();
            Verdict = "NEEDS OPEN GROUND";
            return;
        }
        // A core or a device is set down from your own stack, or from the remote slot's storage while its core is in reach.
        string from = FromStructure && !_pack.HandUsable ? $"{_pack.HandRemote?.Origin.ToUpperInvariant()} STORAGE · OUT OF RANGE" : FromStructure && _pack.HandSource.Count(itemId) == 0 ? $"{_pack.HandRemote?.Origin.ToUpperInvariant()} STORAGE · 0 {Items.Item(itemId).Name}" : null;
        if (what == NewThing.Device)
        {
            _ghosts.HideGhosts();
            Transform3D at = GroundFrame(_groundPoint, 0f);
            _deviceGhost.GlobalTransform = at.TranslatedLocal(Vector3.Up * 0.6f);
            _deviceGhost.Visible = true;
            Verdict = from ?? $"[LMB] SET DOWN · {Items.Item(itemId).Name}";
            if (place && from == null && TakeHand(itemId, slotIndex))
            {
                ItemDef item = Items.Item(itemId);
                float yaw = _survivor.Heading;
                Device d = item.Kit != DeviceKit.None ? Device.PlaceKit(Zone, item, at.Origin, yaw, Claim.Sleepers)
                    : Device.Place(Zone, Items.Machines.All.First(m => m.ItemId == itemId), itemId, at.Origin, yaw, Claim.Sleepers);
                Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, at.Origin, 0.8f, -2f);
                DeviceSet?.Invoke(d);
            }
            else if (place && from != null) Said?.Invoke(from, Tones.Caution);
            return;
        }
        _deviceGhost.Visible = false;
        var scratch = new Structure(_catalogue);
        Block core = Building.Make(scratch, _catalogue.CoreType);
        // A new structure sits on the ground as a base; the CORE tab lifts it off once it can fly.
        Transform3D frame = GroundFrame(Founded(_groundPoint, scratch.Grid.CellSize), 0f);
        _ghosts.ShowGhosts(frame, scratch, new List<(Int3, Block, Color)> { (Int3.Zero, core, from == null ? GhostPreview.Valid : GhostPreview.Invalid) });
        Verdict = from ?? "[LMB] FOUND BASE · Core";
        if (!place) return;
        if (from != null)
        {
            Said?.Invoke(from, Tones.Caution);
            return;
        }
        if (!Creative && !TakeHand(itemId, slotIndex)) return;
        Vessel v = StartStructure(frame);
        if (v == null && !Creative) { if (FromStructure) _pack.HandSource.Add(itemId, 1); else _pack.Add(itemId, 1); }
    }

    /// <summary>
    /// Where a core in hand would seat in the wreck under the crosshair (a wreck with no core, a step past E's reach): the cell
    /// outside the face the look meets, and that point; null with no such wreck there. The claim's one pick (tests print it).
    /// </summary>
    public Int3? ClaimCell(out Vessel wreck, out Vector3 at)
    {
        (wreck, at) = (null, default);
        if (!Zone.Look(_survivor, Slice.Game.Game.UseReach + 1f, Mask.Hulls, out LookHit look) || look.Vessel is not { } w || w.Structure.Core != null)
            return null;
        (wreck, at) = (w, look.Point);
        N.Vector3 n = MathX.Unrotate(w.Body.WorldRotation, look.Normal.ToNumerics());
        N.Vector3 a = N.Vector3.Abs(n);
        Int3 face = a.X >= a.Y && a.X >= a.Z ? new Int3(Math.Sign(n.X), 0, 0) : a.Y >= a.Z ? new Int3(0, Math.Sign(n.Y), 0) : new Int3(0, 0, Math.Sign(n.Z));
        return look.Cell + face;
    }

    /// <summary>
    /// A core in hand aimed at a wreck with no core (a crashed hulk, a derelict adrift, a severed section), a step past E's reach: set
    /// into it, it claims it (design: "Any wreck with no core ... can be claimed by placing a core in it"): any wreck takes the core,
    /// in any world. The one way a wreck is claimed. True while a wreck is under the crosshair.
    /// </summary>
    bool ClaimAim(NewThing what, string itemId, int slotIndex, bool place)
    {
        if (ClaimCell(out Vessel wreck, out Vector3 at) is not Int3 cell) return false;
        Hide();
        Verdict = $"[LMB] CLAIM · {wreck.Name}";
        if (!place) return true;
        if (!Creative && !TakeHand(itemId, slotIndex)) return true;
        string why = wreck.ClaimWith(cell);
        if (why != null)
        {
            if (!Creative) { if (FromStructure) _pack.HandSource.Add(itemId, 1); else _pack.Add(itemId, 1); }
            Said?.Invoke(why, Tones.Caution);
            return true;
        }
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, at, 0.7f, -2f);
        Claimed?.Invoke(wreck);
        Started?.Invoke(wreck);
        return true;
    }

    /// <summary>A new structure where a core item was set down. The item is its price.</summary>
    Vessel StartStructure(Transform3D frame)
    {
        _structures++;
        var s = new Structure(_catalogue) { Name = $"Base {_structures}", Mode = CoreMode.Base, GravityOn = true };
        Building.Place(s, Int3.Zero, Building.Make(s, _catalogue.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        N.Vector3 origin = frame.Origin.ToNumerics();
        float heading = MathX.Heading(frame.Basis.GetRotationQuaternion().ToNumerics());
        Vessel v = Vessel.SpawnBase(Zone, s, origin, heading);
        v.ClearGround(Int3.Zero);
        Placed++;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, frame.Origin, 0.7f, -2f);
        Started?.Invoke(v);
        BlockPlaced?.Invoke(v, XpOf(s, s.Get(Int3.Zero)));
        return v;
    }

    /// <summary>
    /// Where a base is founded on the ground at a point: its core's centre, the core's foot on the ground. The base is level from
    /// there, whatever the ground does under the rest of it, and every block of it at or under the ground clears it flush
    /// (<see cref="Vessel.ClearGround(bool)"/>). The one way a base meets uneven ground; a whole blueprint set down (<see cref="FindSite"/>) looks for level enough ground first.
    /// </summary>
    public static Vector3 Founded(Vector3 ground, float cell) => ground + Vector3.Up * (cell * 0.5f);

    /// <summary>The frame of a new structure standing on the ground at a point, facing away from the survivor.</summary>
    Transform3D GroundFrame(Vector3 ground, float lift) =>
        new(new Basis(Vector3.Up, _survivor.Heading), ground + Vector3.Up * lift);

    // ---- Blueprints (the projector) ---------------------------------------------------------------

    /// <summary>The blueprint's ghost is standing where you look: a click sets it down there.</summary>
    public bool PlanShown => Plan != null && Underway == null && _ship == 0 && _planGhost.Visible;

    /// <summary>Starts following a blueprint: its ghost goes down where you look; the first click sets it there.</summary>
    public void Follow(Structure blueprint)
    {
        Plan = blueprint;
        Underway = null;
        Loading = null;
        File = null;
        (_ship, _whole, Stocked) = (0, false, true);
        _remaining.Clear();
        _planDirty = true;
    }

    void TickBlueprint(float dt, bool held, bool pressed, bool cancel)
    {
        _ghosts.HideGhosts();
        _ghosts.HideOutline();
        _deviceGhost.Visible = false;
        if (Plan == null)
        {
            _planGhost.Visible = false;
            Verdict = "No blueprint chosen";
            return;
        }
        if (cancel)
        {
            Said?.Invoke(Underway == null ? "BLUEPRINT PUT AWAY" : $"BLUEPRINT STOPPED · {Underway.Name}", Tones.Text);
            StopProjecting();
            return;
        }
        if (Underway == null && _ship == 0)
        {
            Aim();
            if (!_onGround)
            {
                _planGhost.Visible = false;
                Verdict = "NEEDS OPEN GROUND";
                if (pressed) Said?.Invoke(Verdict, Tones.Caution); // a click that can't place never goes unanswered
                return;
            }
            Transform3D frame = AnchorFrame(_groundPoint, out bool clears);
            ShowPlan(frame, all: true);
            if (!clears)
            {
                Verdict = "BRIDGE · IN THE WAY";
                if (pressed) Said?.Invoke(Verdict, Tones.Caution);
                return;
            }
            Verdict = $"{Plan.Name} · {Plan.BlockCount} BLOCKS · {Items.Describe(TotalCost(Plan), 4)}   [LMB] SET DOWN";
            if (pressed) StartFromPlan(frame);
            return;
        }
        if (Underway != null && (Underway.IsWreck || Underway.Structure.Core == null))
        {
            Said?.Invoke("BLUEPRINT · CORE LOST", Tones.Warning);
            StopProjecting();
            return;
        }
        if (!Here())
        {
            _planGhost.Visible = false;
            Verdict = "";
            return;
        }
        if (_planDirty) RefreshRemaining();
        ShowPlan(Underway.DrawTransform, all: false);
        Verdict = $"{Plan.Name} · {(AtCargo ? $"CARGO {Loading.Total - Loading.Left}/{Loading.Total}" : $"{Plan.BlockCount - _remaining.Count}/{Plan.BlockCount} BLOCKS")}   [LMB] HOLD";
        if (!held)
        {
            _placeTimer = 0f;
            return;
        }
        _placeTimer += dt;
        float interval = 1f / Math.Max(1f, _rules.BlueprintPlacesPerSecond);
        while (_placeTimer >= 0f)
        {
            _placeTimer -= interval;
            if (!PlaceNext()) { _placeTimer = 0f; break; }
        }
    }

    /// <summary>
    /// Places the next block of the plan that can go on now: attached to what is built, clear of
    /// the survivor, and paid for. False if none can (and says why).
    /// </summary>
    public bool PlaceNext()
    {
        if (Plan == null || !Here()) return false;
        // (A hold it still has cargo for that no longer stands is built again first.)
        if (AtCargo && Loading.Missing(at => !Underway.Structure.Has(at)) != null) _planDirty = true;
        if (_planDirty) RefreshRemaining();
        Structure s = Underway.Structure;
        string blocked = null;
        for (int i = 0; i < _remaining.Count; i++)
        {
            var (cell, block) = _remaining[i];
            if (Building.Check(s, cell, block) != PlaceError.None) continue;
            ForceField field = Plan.FieldAt(cell);
            string why = field == null ? Problem(Underway, cell, block) : FieldProblem(Underway, field, field.Corner(2), c => Plan.Get(field.Corner(c))) ?? Short(field);
            if (why != null)
            {
                blocked ??= why;
                continue;
            }
            if (field != null)
            {
                // A force field goes on whole, its four emitters with it, for its one component and any plates on them.
                Bill takes = Creative ? new Bill() : BuildingBridge.FieldItems(Plan, field);
                if (!_pack.Storage.TryTake(takes)) continue;
                _pack.Grid.Reconcile();
                PlaceField(Underway, field.Fresh(), c => Plan.Get(field.Corner(c)), takes);
                _remaining.RemoveAll(r => Enumerable.Range(0, 4).Any(c => field.Corner(c) == r.cell));
            }
            else
            {
                if (!TryPlace(Underway, cell, block, quiet: true, -1)) continue;
                _remaining.RemoveAt(i);
            }
            ShowPlanMesh();
            FinishIfDone();
            return true;
        }
        // Every block on, its deco pieces go up, one deco block each.
        if (_remaining.Count == 0 && _decosLeft.Count > 0)
        {
            string deco = DecoCatalogue.UniversalItem;
            if (Creative || _pack.Storage.TryTake(Bill.Of((deco, 1))))
            {
                if (!Creative) { _pack.Grid.Reconcile(); Count(Bill.Of((deco, 1))); }
                Underway.StandLater(_decosLeft.Dequeue().Copy());
                FinishIfDone();
                return true;
            }
            blocked = $"{Items.Item(deco).Name} · BAG 0";
        }
        if (AtCargo)
        {
            bool made = Loading.Next(Underway, _pack.Storage, Items, i => Progress == null || Progress.ItemAllowed(i), Creative, ToBag, out Bill paid, out blocked);
            if (made)
            {
                _pack.Grid.Reconcile();
                Count(paid);
            }
            else if (blocked != null) blocked = $"CARGO · {blocked} · [TAB] {EmptyLabel} TO FINISH";
            if (!Loading.LeftOut.IsEmpty) Said?.Invoke($"LEFT OUT · {Items.Describe(Loading.LeftOut, 4)}", Tones.Caution);
            if (Loading.Done)
            {
                FinishIfDone();
                return made;
            }
            if (made) return true;
        }
        if (blocked != null) Said?.Invoke(blocked, Tones.Caution);
        return false;
    }

    /// <summary>The plan's deco pieces not yet set on what is being built.</summary>
    readonly Queue<DecoRecord> _decosLeft = new();

    // ---- Its cargo ---------------------------------------------------------------------------------

    /// <summary>What the BLUEPRINTS tab's toggle calls a build with no cargo, there and in what is said while one waits for it.</summary>
    public const string EmptyLabel = "EMPTY";

    /// <summary>The cargo of the blueprint in hand still to be made, or null for one that has none to come with.</summary>
    public CargoLoading Loading { get; private set; }

    /// <summary>The library's file the blueprint in hand is, or null.</summary>
    public string File { get; private set; }

    /// <summary>The blueprint in hand comes with its cargo; turned off (<see cref="ComeEmpty"/>), it is finished as it stands once its last block is on.</summary>
    public bool Stocked { get; private set; } = true;

    /// <summary>The ship under way, by its ID: its world may be put away and come back to, and it is another object then.</summary>
    ulong _ship;

    /// <summary>Every block and deco piece of the plan has been on: only its cargo is left.</summary>
    bool _whole;

    /// <summary>Its blocks and pieces are all on, and it waits for cargo.</summary>
    public bool AtCargo => Loading != null && Stocked && _whole && _remaining.Count == 0 && _decosLeft.Count == 0;

    /// <summary>
    /// The BLUEPRINTS tab's toggle on the blueprint in hand: empty, no more cargo is made or asked for, and one whose blocks are all on is finished as it
    /// stands, what went in left in its holds. Stocked again before then, it goes on.
    /// </summary>
    public void ComeEmpty(bool empty)
    {
        if (Loading == null) return;
        Stocked = !empty;
        if (empty && _whole) Finish();
    }

    /// <summary>What a lot's runs left over, into the bag; what it has no room for is set down beside you, and returned.</summary>
    Bill ToBag(Bill bill)
    {
        Bill left = _pack.Storage.AddAll(bill);
        if (!left.IsEmpty) Spilled?.Invoke(left, _survivor.WorldFeet);
        return left;
    }

    /// <summary>The ship under way is in the world you are in: found again there by its ID if it was put away and has come back.</summary>
    bool Here()
    {
        if (Underway != null && Zone.Vessels.Contains(Underway)) return true;
        if (_ship == 0 || Zone.Vessels.Find(v => v.Id == _ship) is not { } back) return false;
        Underway = back;
        _planDirty = true;
        return true;
    }

    /// <summary>Whose tool it is.</summary>
    public Sleeper User => _user;

    /// <summary>The blueprint under way as its sleeper's record keeps it, or null: with none, or one that is no file of the library's.</summary>
    public ZoneLedger.Building Under
    {
        get
        {
            if (_ship == 0 || File == null) return null;
            var (left, over) = Loading?.Kept() ?? (Array.Empty<ZoneLedger.CargoLeft>(), new Dictionary<string, int>());
            return new ZoneLedger.Building(_ship, File, _decosLeft.Count, _whole, Stocked, left, Loading?.Total ?? 0, over);
        }
    }

    /// <summary>A blueprint a sleeper's record says they were building taken up again, from its plan: it goes on once its ship is in the world they are in.</summary>
    public void TakeUp(ZoneLedger.Building kept, Structure plan)
    {
        Follow(plan);
        (_ship, File, _whole, Stocked) = (kept.Ship, kept.File, kept.Whole, kept.Stocked);
        Loading = kept.Cargo > 0 ? new CargoLoading(kept) : null;
        _decosLeft.Clear();
        foreach (DecoRecord d in plan.Decos.TakeLast(kept.Decos)) _decosLeft.Enqueue(d);
        Projecting = true;
    }

    /// <summary>The projector is put away once every block and deco piece of its plan is on, and its cargo, if it comes with it, is in.</summary>
    void FinishIfDone()
    {
        if (_remaining.Count > 0 || _decosLeft.Count > 0) return;
        _whole = true;
        if (Loading is { Done: false } && Stocked) return;
        Finish();
    }

    void Finish()
    {
        Vessel done = Underway;
        StopProjecting();
        Finished?.Invoke(done);
    }

    /// <summary>What the bag is short of for a blueprint's force field, or null.</summary>
    string Short(ForceField field)
    {
        if (Creative) return null;
        foreach (var (id, n) in BuildingBridge.FieldItems(Plan, field))
            if (_pack.Storage.Count(id) < n) return $"{Items.Item(id).Name} · BAG {_pack.Storage.Count(id)}";
        return null;
    }

    /// <summary>Where a blueprint stands on the ground or a bridge, as the craft built from it will (<see cref="Standing"/>); aimed at something else over the ground, on that at its full height.</summary>
    /// <param name="clears">A craft there is under any bridge's deck over it, none of it in the deck.</param>
    Transform3D AnchorFrame(Vector3 ground, out bool clears)
    {
        var basis = new Basis(Vector3.Up, _survivor.Heading);
        if (_standing.Of != Plan || _standing.Version != Plan.Version) _standing = (Plan, Plan.Version, StandingOf(Plan), Feet(Plan));
        Underfoot on = Underfoot.Here(Zone, ground, ground.X, ground.Z, _standing.Stands.Reach, _standing.Stands.Pad);
        float y = _standing.Stands.Height(on, basis, ground.X, ground.Z);
        if (!(ground.Y <= on.Top(ground.X, ground.Z) + 0.3f)) y = MathF.Max(y, ground.Y + _standing.Feet + 0.02f);
        var at = new Vector3(ground.X, y, ground.Z);
        clears = Plan.Mode == CoreMode.Base || _standing.Stands.Clears(on, basis, at);
        return new Transform3D(basis, at);
    }

    /// <summary>How the plan shown stands, worked out once for each build of it.</summary>
    (Structure Of, int Version, Standing Stands, float Feet) _standing;

    /// <summary>How a blueprint's craft stands landed: on its legs, or on its hull.</summary>
    Standing StandingOf(Structure plan) => new(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, _rules.CraftGap);

    void ShowPlan(Transform3D frame, bool all)
    {
        if (all && _planDirty)
        {
            _remaining.Clear();
            foreach (var (p, b) in Plan.Blocks()) _remaining.Add((p, b));
            ShowPlanMesh();
            _planDirty = false;
        }
        _planGhost.GlobalTransform = frame;
        _planGhost.Visible = true;
    }

    /// <summary>The remaining blocks as one translucent mesh (building's mesher on a scratch structure).</summary>
    void ShowPlanMesh()
    {
        Structure ghost = Like(Plan);
        foreach (var (cell, block) in _remaining) ghost.Set(cell, block);
        var data = new ChunkMeshData();
        var surfaces = new Godot.Collections.Array();
        foreach (Int3 chunk in ghost.Chunks.Keys)
        {
            ChunkMesher.Build(ghost, chunk, data);
            foreach (MeshBuffers b in data.Own.Values.Prepend(data.Glass).Prepend(data.Opaque))
                if (b.VertexCount > 0) surfaces.Add(b.Surface(null));
        }
        _planGhost.Mesh = surfaces.Count > 0 ? ChunkMesher.Mesh(surfaces) : null;
    }

    /// <summary>The plan's blocks not yet built, ordered outward from the core through shared faces.</summary>
    void RefreshRemaining()
    {
        _planDirty = false;
        Structure s = Underway.Structure;
        var order = new List<(Int3, Block)>();
        var seen = new HashSet<Int3> { Plan.Core.Value };
        var queue = new Queue<Int3>();
        queue.Enqueue(Plan.Core.Value);
        while (queue.Count > 0)
        {
            Int3 p = queue.Dequeue();
            Block pb = Plan.Get(p);
            // The walk goes through every cell, but a block spanning several goes on whole from its anchor: placed alone,
            // its fillers were orphans in the way of it (the Skiff's chair never went on).
            if (!s.Has(p) && !pb.IsFiller) order.Add((p, pb));
            foreach (Dir d in Dirs.All)
            {
                Int3 q = p + d.Vec();
                if (seen.Contains(q) || !Plan.TryGet(q, out _)) continue;
                seen.Add(q);
                queue.Enqueue(q);
            }
        }
        foreach (var (p, b) in Plan.Blocks())
            if (!seen.Contains(p) && !s.Has(p)) order.Add((p, b));
        _remaining.Clear();
        _remaining.AddRange(order);
        ShowPlanMesh();
    }

    /// <summary>The blueprint's core goes down where its ghost stands, paid for by its bill, and what grows where the whole of it will stand is felled, as PLACE fells it; the rest is built from there.</summary>
    void StartFromPlan(Transform3D frame)
    {
        Structure s = Like(Plan);
        Int3 coreCell = Plan.Core.Value;
        Block core = Plan.Get(coreCell);
        Bill bill = _placer.CostOf(s, core);
        if (!_pack.Storage.TryTake(bill))
        {
            Said?.Invoke($"NEEDS · {Items.Describe(bill)}", Tones.Caution);
            return;
        }
        _pack.Grid.Reconcile();
        Count(bill);
        FellUnder(Plan, frame); // all of it, now it is paid for: a limb over what is still to be built would hold it down
        Building.Place(s, coreCell, core, Claim.Sleepers);
        s.DirtyChunks.Clear();
        N.Vector3 origin = frame.Origin.ToNumerics();
        float heading = MathX.Heading(frame.Basis.GetRotationQuaternion().ToNumerics());
        Vessel v = s.Mode == CoreMode.Base ? Vessel.SpawnBase(Zone, s, origin, heading) : Vessel.Spawn(Zone, s, origin, heading, landed: true);
        Placed++;
        Started?.Invoke(v);
        Underway = v;
        _ship = v.Id;
        _planDirty = true;
        _decosLeft.Clear();
        foreach (DecoRecord d in Plan.Decos) _decosLeft.Enqueue(d);
        Stand(v);
    }

    /// <summary>Where the craft under way was last stood on the ground.</summary>
    Vector3 _stoodAt;

    /// <summary>The craft under way stands on the ground on the lowest blocks it has so far, held as a landed one is.</summary>
    void Stand(Vessel v)
    {
        v.Settle();
        _stoodAt = v.Body.WorldPosition.ToGodot();
    }

    /// <summary>
    /// Blocks went on or came off a structure. An edit wakes everything near it, the craft it is on too, and a blueprint's craft stands on
    /// the ground as it grows: still where it was stood, it is stood there again, or it would drop from under its finished legs' height and
    /// slide off its place. One moved since (flown off, knocked away) is left to itself.
    /// </summary>
    void Changed(Vessel v)
    {
        bool stands = v == Underway && Zone.HasGround && Zone.Planet.NearestCopy(v.Body.WorldPosition.ToGodot(), _stoodAt).DistanceTo(_stoodAt) < 0.01f;
        v.ApplyEdits();
        if (stands) Stand(v);
    }

    /// <summary>An empty structure with a plan's mode, gravity and paints (so its blocks' paint slots mean the same).</summary>
    Structure Like(Structure plan)
    {
        var s = new Structure(_catalogue) { Name = plan.Name, Mode = plan.Mode, GravityOn = plan.GravityOn };
        for (int i = 1; i < plan.Palette.Count; i++) s.Palette.Intern(plan.Palette[(ushort)i], plan.Palette.NameOf((ushort)i));
        return s;
    }

    // ---- Placing and removing ------------------------------------------------------------------

    /// <summary>Why a block can't go here, or null: the rules, the survivor in the way, the ground.</summary>
    string Problem(Vessel v, Int3 cell, in Block block)
    {
        Structure s = v.Structure;
        PlaceError e = Building.Check(s, cell, block);
        if (e != PlaceError.None) return e switch
        {
            PlaceError.Occupied => "OCCUPIED",
            PlaceError.NoSharedFace when s.LookOf(block).Feet.Length > 0 => "NO HULL FOR A FOOT TO STAND ON",
            PlaceError.NotAttached or PlaceError.NoSharedFace => "NO SHARED FACE",
            PlaceError.OneCoreOnly => "ONE CORE PER STRUCTURE",
            _ => e.ToString(),
        };
        if (!Creative && BuildingBridge.ItemOf(Items, s, block) == null) return $"{s.TypeOf(block).Name} · NO ITEM";
        // A fixed gun never fires into its own structure (owner, 12 Dec): its line of fire runs clear of its blocks.
        if (s.TypeOf(block).Page != null && Aiming.Of(s.LookOf(block)) == null && !Arcs.LineOfFire(s, cell, block)) return "LINE OF FIRE · BLOCKED";
        // A blueprint's craft rests on its lowest blocks (Vessel.Settle): one going on level with them or under all of it (its
        // gear, a lift jet under the deck) is in the ground only until the craft stands up onto it, as it does once it is on.
        int lowest = v == Underway ? s.Bounds().min.Y : int.MinValue;
        foreach (Int3 c in s.CellsOf(cell, block))
        {
            if (InSurvivor(v, c)) return "YOU · IN THE WAY";
            if (!v.IsBase && c.Y > lowest && InGround(v, c)) return "GROUND · IN THE WAY";
        }
        return null;
    }

    /// <summary>Places one block, using its item from the chosen source (<paramref name="slotIndex"/> -1: the projector, from your bag): one, or a door's units.</summary>
    bool TryPlace(Vessel v, Int3 cell, Block block, bool quiet, int slotIndex)
    {
        Structure s = v.Structure;
        if (Problem(v, cell, block) is string why)
        {
            if (!quiet) Said?.Invoke(why, Tones.Caution);
            return false;
        }
        ItemDef item = BuildingBridge.ItemOf(Items, s, block);
        int units = s.TypeOf(block).Units;
        if (!Creative && item != null)
        {
            bool took = slotIndex < 0 ? _pack.Storage.Count(item.Id) >= units && _pack.Storage.Remove(item.Id, units) == units : Take(v, item, slotIndex, units);
            if (!took)
            {
                if (!quiet) Said?.Invoke(slotIndex < 0 ? $"{item.Name} · BAG {_pack.Storage.Count(item.Id)}" : SourceProblem(v, item, slotIndex, units) ?? $"{item.Name} · 0", Tones.Caution);
                return false;
            }
            if (slotIndex < 0) _pack.Grid.Reconcile();
            Count(Bill.Of((item.Id, units)));
        }
        Set(v, cell, block);
        BlockPlaced?.Invoke(v, XpOf(s, block));
        return true;
    }

    /// <summary>
    /// The Sleeper tool's repair restores a block destroyed where it stood, at <paramref name="hp"/> hit
    /// points (the tool pays for it as it fills); a device that breaks comes back broken, with the draw it was paid for by
    /// (<see cref="BuildingBridge.Restores"/>). Null when it's back, else why not.
    /// </summary>
    public string Restore(Vessel v, Int3 cell, Block block, float hp, byte? lot = null)
    {
        if (Problem(v, cell, block) is string why) return why;
        Set(v, cell, block);
        v.Hits.Heal(cell, hp, lot);
        return null;
    }

    /// <summary>A block goes in: its ground, its shapes and its storage (<see cref="Vessel.ApplyEdits"/>), a sound.</summary>
    void Set(Vessel v, Int3 cell, Block block)
    {
        Structure s = v.Structure;
        Building.Place(s, cell, block, Claim.Sleepers);
        MadeYours(s, cell, block);
        if (v.IsBase)
            foreach (Int3 c in s.CellsOf(cell, block)) v.ClearGround(c);
        Changed(v);
        Placed++;
        _planDirty |= Underway == v;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, v.ToWorld(StructureBridge.BlockCenter(s, cell, block)), 1.3f, -6f);
    }

    /// <summary>A block just set down by the tool, block by block or a plan whole: a locker is the placer's, and empty (a blueprint carries no owner or contents).</summary>
    void MadeYours(Structure s, Int3 cell, in Block block)
    {
        if (s.TypeOf(block).IsLocker) s.SetRecord(cell, s.RecordAt(cell) with { Owner = _user.Id });
    }

    /// <summary>
    /// What the tool says on a core: design 693, with no exception for the last block.
    /// </summary>
    public const string CoreStays = "CORE · CAN'T REMOVE";

    /// <summary>
    /// Takes a block down: Survival gives what <see cref="BuildingBridge.Gives(ItemCatalogue, Structure, Int3)"/> says, and sets down whatever has nowhere
    /// to go; sections it cuts loose become wrecks. The core stays: it can only be destroyed or
    /// hijacked, even when it is the last block.
    /// </summary>
    public void Remove(Vessel v, Int3 cell)
    {
        Structure s = v.Structure;
        // Any cell of a block spanning several takes the whole block down; a field's emitter, the whole field.
        if (!s.TryGetBlock(cell, out cell, out Block b)) return;
        if (s.TypeOf(b).IsFieldEmitter && s.FieldAt(cell) is ForceField whole)
        {
            TakeDown(v, whole);
            return;
        }
        N.Vector3 centre = StructureBridge.BlockCenter(s, cell, b);
        List<Int3> left = s.CellsOf(cell, b).ToList();
        Bill back = Creative ? new Bill() : BuildingBridge.Gives(Items, s, cell);
        RemoveResult r = Building.Remove(s, cell, null);
        if (r.Status == RemoveStatus.CoreHoldsStructure)
        {
            Said?.Invoke(CoreStays, Tones.Caution);
            return;
        }
        if (r.Status != RemoveStatus.Removed) return;
        // A base's blocks hold the ground off their faces: the ones that left it (the block's own, the pieces' it cut loose) let go.
        foreach (Int3 p in left.Concat(r.Wrecks.SelectMany(w => w.Cells().Select(x => x.pos)))) v.ReleaseGround(p);
        v.Hits.Worked.Remove(cell);
        TakenDown++;
        Vector3 at = v.ToWorld(centre);
        foreach (Structure piece in r.Wrecks) v.Sever(piece);
        v.FitStores(); // (what comes back goes in a container that still stands; what this one held is set down where it stood)
        GiveBack(back, v, at);
        TakeDecos(v, at);
        Changed(v);
        _planDirty |= Underway == v;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, at, 0.9f, -6f);
        if (!back.IsEmpty) Said?.Invoke($"+{Items.Describe(back, 3)}", Tones.Text);
    }

    /// <summary>
    /// Where a block taken down goes: building from the structure toolbar, back into that
    /// structure's storage; otherwise into your bag, then (in its area) the structure's storage;
    /// then a container on the ground. Nothing is ever lost.
    /// </summary>
    void GiveBack(Bill bill, Vessel v, Vector3 at)
    {
        if (bill.IsEmpty) return;
        bool inArea = v != null && StructureArea.Contains(v, _survivor.WorldFeet, _rules.Area);
        Bill left;
        if (v != null && FromStructure && _pack.HandSource == v.Storage && inArea) left = v.Storage.AddAll(bill);
        else
        {
            left = _pack.Storage.AddAll(bill);
            _pack.Grid.Reconcile();
            if (inArea) left = v.Storage.AddAll(left);
        }
        if (!left.IsEmpty) Spilled?.Invoke(left, at);
    }

    void Count(Bill bill)
    {
        foreach (var (item, n) in bill) Spent[item] = Spent.GetValueOrDefault(item) + n;
    }

    /// <summary>Would a block at this cell overlap the survivor's body?</summary>
    bool InSurvivor(Vessel v, Int3 cell)
    {
        N.Vector3 feet = _survivor.Body.WorldPosition;
        N.Vector3 up = _survivor.Body.WorldUp;
        float cellSize = v.Structure.Grid.CellSize, half = cellSize * 0.5f;
        N.Vector3 c = StructureBridge.CellCenter(v.Structure, cell);
        for (float y = 0.2f; y <= Survivor.Height - 0.1f; y += 0.4f)
        {
            N.Vector3 local = v.Body.FromWorld(feet + up * y);
            N.Vector3 d = N.Vector3.Abs(local - c);
            if (d.X < half + Survivor.Radius && d.Z < half + Survivor.Radius && d.Y < half + 0.25f) return true;
        }
        return false;
    }

    /// <summary>Would a block at this cell sit mostly in the ground (natural or not)?</summary>
    bool InGround(Vessel v, Int3 cell)
    {
        N.Vector3 c = v.Body.WorldPoint(StructureBridge.CellCenter(v.Structure, cell));
        return Zone.Grounds.Solid(c.ToGodot(), 0.25f);
    }

    // ---- Helpers --------------------------------------------------------------------------------

    Block Make(Structure s, BlockType type, int rot)
    {
        if (!type.IsArmor) return Building.Make(s, type, rot: rot, style: StyleOf(type));
        Block b = Building.Make(s, type, Shape, rot);
        if (type.Transparent) b.Frame = Frame;
        return b;
    }

    List<(Int3 cell, Block block)> Copies(Structure s, Int3 cell, Block block)
    {
        var sym = Symmetry.Through(s.Core ?? Int3.Zero);
        sym.Set(0, MirrorX, (s.Core ?? Int3.Zero).X * 2);
        return Building.MirrorCopies(s, cell, block, sym).Select(c => (c.Pos, c.Block)).ToList();
    }

    /// <summary>
    /// Components that mount by one face (each look by its own: a gun sealed at its back) turn it toward the face clicked (as building's
    /// tool does). A look on feet (<see cref="Feet"/>) stands as the tool is turned, on any side that has feet, and turns only from one that has none (its muzzle's). A
    /// ladder on a wall also stands upright, its rails up the wall and its rungs level, however the
    /// tool was turned.
    /// </summary>
    int AutoOrient(BlockType type, int preferred)
    {
        if (type.IsArmor) return preferred;
        BlockType look = (type.Styles ?? new[] { type })[StyleOf(type)];
        int mask = look.Feet.Length > 0 || look.MountFaces != 0 ? look.AttachFaces : type.AttachFaces;
        if (mask == 0 || look.Feet.Length == 0 && (mask & (mask - 1)) != 0) return preferred;
        bool Holds(int o, Dir to) => BlockType.Has(mask, Orientations.ToLocal(o, to));
        Dir wanted = Dirs.Closest((TargetCell - PlaceCell).ToVector3());
        // One held by its sides as well (a lamp set into a ceiling) turns its light to whoever places it, whichever side of the gap they aim at.
        if (look.AttachFaces != mask && TargetVessel != null) wanted = (Dir)((int)OpenSide() ^ 1);
        bool upright = (type.IsLadder || type.Living != null) && wanted.Axis() != Dir.PosY.Axis(); // a ladder, a wall screen, a basin hang upright
        bool Stands(int o) => !upright || Orientations.ToWorld(o, Dir.PosY) == Dir.PosY;
        if (Holds(preferred, wanted) && Stands(preferred)) return preferred;
        Mat3 pref = Orientations.Matrix(preferred);
        int best = preferred, bestScore = int.MinValue;
        for (int o = 0; o < Orientations.Count; o++)
        {
            if (!Holds(o, wanted)) continue;
            Mat3 m = Orientations.Matrix(o);
            int score = Int3.Dot(m.X, pref.X) + Int3.Dot(m.Y, pref.Y) + Int3.Dot(m.Z, pref.Z) + (Stands(o) ? 100 : 0);
            if (score > bestScore) { bestScore = score; best = o; }
        }
        return best;
    }

    /// <summary>The open side of the cell aimed into that faces whoever builds the most; with none open, the way back to the block aimed at from it.</summary>
    Dir OpenSide()
    {
        System.Numerics.Vector3 to = TargetVessel.Body.FromWorld(_survivor.WorldEye().ToNumerics()) / TargetVessel.Structure.Grid.CellSize - PlaceCell.ToVector3();
        Dir best = Dirs.Closest((PlaceCell - TargetCell).ToVector3());
        float most = float.NegativeInfinity;
        foreach (Dir d in Dirs.All)
            if (!TargetVessel.Structure.Has(PlaceCell + d.Vec()) && System.Numerics.Vector3.Dot(to, d.Normal()) is var faces && faces > most) (best, most) = (d, faces);
        return best;
    }

    /// <summary>Experience for placing a block: its item's (shared/Items blocks.json), a door's for each unit.</summary>
    int XpOf(Structure s, in Block b) =>
        Items.Blocks.TryGet(BuildingBridge.ItemBlockOf(s.TypeOf(b)), out BlockBill bill) ? bill.Xp * s.TypeOf(b).Units : 1;

    /// <summary>What placing a block uses: one of its item (nothing in Creative).</summary>
    public Bill CostOf(string blockId) =>
        Creative || Items.BlockItem(blockId) is not ItemDef item ? new Bill() : Bill.Of((item.Id, 1));

    /// <summary>What a whole blueprint takes: its block items and its force fields' components (what the projector uses from your bag); nothing in Creative.</summary>
    public Bill TotalCost(Structure plan) => Creative ? new Bill() : BuildingBridge.ItemsOf(Items, plan);
}
