using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GalHack.Physics;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using ShipHandling.Handling;
using SurvivalVitals.Model;
using Wildlife;
using Weather.Model;
using Structure = GalHack.Structures.Structure;

namespace Slice.Game;

/// <summary>
/// Every data file the slice plays from, read where each prototype keeps it (never copied), plus
/// the slice's own few numbers in data/slice.json. Loaded once and shared: the game and the tests
/// read exactly the same data.
/// </summary>
public sealed class GameData
{
    public PhysicsRules Physics { get; private init; }
    public Tunables Handling { get; private init; }
    public Catalogue Catalogue { get; private init; }
    public WeatherData Weather { get; private init; }
    public WildlifeData Wildlife { get; private init; }
    public SliceRules Rules { get; private init; }

    /// <summary>shared/Items' catalogue with the slice's additions (data/items.json): items, recipes, block bills, machines and tech-tree nodes.</summary>
    public GalHack.Items.ItemCatalogue Items { get; private init; }
    /// <summary>shared/Items' deposits: what an ore's cell takes to dig, among the rest.</summary>
    public GalHack.Items.Deposits.DepositRules Deposits { get; private init; }

    /// <summary>Structure power (shared/Items/data/power.json): fuel energy, the core's capacitor, what each device draws by.</summary>
    public GalHack.Items.Bridge.PowerRules Power { get; private init; }

    /// <summary>What using each consumable does.</summary>
    public Dictionary<string, Slice.Items.ConsumableEffect> Consumables { get; private init; }

    /// <summary>Levels and experience (data/progress.json).</summary>
    public Slice.Items.ProgressRules Progress { get; private init; }

    public static string SharedPath(params string[] parts) => Path.GetFullPath(Path.Combine(PrototypesRoot, "..", "shared", Path.Combine(parts)));
    readonly string[] _survival;

    static GameData _shared;
    public static GameData Shared => _shared ??= Load();

    public static string PrototypesRoot => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."));
    public static string Proto(params string[] parts) => Path.Combine(PrototypesRoot, Path.Combine(parts));
    public static string Own(string relative) => ProjectSettings.GlobalizePath("res://" + relative);

    GameData(string[] survival) => _survival = survival;

    static GameData Load()
    {
        string[] survival =
        {
            File.ReadAllText(Proto("survival-vitals", "data", "vitals.json")),
            File.ReadAllText(Proto("survival-vitals", "data", "armor.json")),
            File.ReadAllText(Proto("survival-vitals", "data", "food.json")),
            File.ReadAllText(Own("data/survival.json")),
        };
        var items = Slice.Items.SliceItems.Load(SharedPath("Items", "data"), Own("data/items.json"), out var consumables);
        // Deco pieces are block items on the tech tree's deco tab (nodes and gallery entries); the one universal deco block places any of them.
        var decoLibrary = GalHack.Items.DecoCatalogue.LoadDirectory(SharedPath("Items", "data"));
        decoLibrary.AddBillsTo(items);
        decoLibrary.AddUniversalBlockTo(items);
        var catalogue = Catalogue.LoadGameFrom(Path.GetFullPath(Path.Combine(PrototypesRoot, "..")));
        // Block items are named after building's blocks: "Steel block (large)".
        GalHack.Items.Bridge.BuildingBridge.NameBlockItems(items, catalogue);
        var data = new GameData(survival)
        {
            Physics = PhysicsRules.FromJson(File.ReadAllText(SharedPath("Physics", "physics.json"))),
            Handling = Tunables.FromJson(File.ReadAllText(Proto("ship-handling", "data", "handling.json"))),
            // Building's catalogue with the vessel parts (gyros, hover pads, landing legs) the
            // physics sandbox appends to it, and shared/Items' production machines, guns and
            // extra armour, all read in place.
            Catalogue = catalogue,
            Items = items,
            Deposits = GalHack.Items.Deposits.DepositRules.LoadDirectory(SharedPath("Items", "data")),
            Power = GalHack.Items.Bridge.PowerRules.LoadDirectory(SharedPath("Items", "data"), items),
            Consumables = consumables,
            Progress = Slice.Items.ProgressRules.Parse(File.ReadAllText(Own("data/progress.json"))),
            Weather = WeatherData.Parse(File.ReadAllText(Proto("weather", "data", "weather.json"))),
            Wildlife = WildlifeData.FromJson(File.ReadAllText(Proto("..", "shared", "Bestiary", "data", "wildlife.json"))),
            Rules = SliceRules.Parse(File.ReadAllText(Own("data/slice.json"))),
            Arms = LoadArms(items),
            Mounts = LoadMounts(items, catalogue),
        };
        data.Deposits.CheckHardness(items, Enum.GetNames<Planets.Gen.DepositKind>());
        foreach (ReplicatorTier t in data.Food.Replicators)
        {
            if (t.Foods.Count == 0 || t.Foods.DistinctBy(f => f.Item).Count() < t.Foods.Count) throw new InvalidDataException($"replicator '{t.Id}': its foods are at least one, each listed once");
            foreach (ReplicatorFood f in t.Foods)
            {
                if (f.Item == null || !items.TryGet(f.Item, out var food) || food.Source != GalHack.Items.ItemSource.Replicated || !consumables.TryGetValue(food.Id, out var eaten) || eaten.Food <= 0)
                    throw new InvalidDataException($"replicator '{t.Id}': '{f.Item}' is not a replicator's food that feeds");
                if (f.From.Count == 0 || f.From.Any(p => p.Value < 1 || !items.TryGet(p.Key, out _))) throw new InvalidDataException($"replicator '{t.Id}': '{f.Item}' has no bill of known items");
            }
        }
        return data;
    }

    /// <summary>shared/Arms' weapon rows, each checked against the items: the weapon is a weapon item, and its ammo is an item.</summary>
    public GalHack.Arms.Armoury Arms { get; private init; }

    static GalHack.Arms.Armoury LoadArms(GalHack.Items.ItemCatalogue items)
    {
        var arms = GalHack.Arms.Armoury.LoadFile(SharedPath("Arms", "data", "weapons.json"));
        foreach (GalHack.Arms.WeaponDef w in arms.All)
        {
            bool strike = w.Delivery == GalHack.Arms.Delivery.Strike; // a hand weapon needs no ammo; bare hands are no item
            if (strike && !items.Has(w.Item)) continue;
            if (!items.TryGet(w.Item, out var item) || item.Category != GalHack.Items.ItemCategory.Weapon)
                throw new InvalidDataException($"weapon '{w.Id}': '{w.Item}' is not a weapon item");
            foreach (GalHack.Arms.WeaponDef m in w.Modes)
                if (!(strike && m.Ammo == "") && !items.TryGet(m.Ammo, out _)) throw new InvalidDataException($"weapon '{w.Id}': no ammo item '{m.Ammo}'");
        }
        foreach (var item in items.InCategory(GalHack.Items.ItemCategory.Weapon))
            if (arms.OfItem(item.Id) == null) throw new InvalidDataException($"weapon item '{item.Id}' has no row in shared/Arms/data/weapons.json");
        return arms;
    }

    /// <summary>shared/Arms' mounted guns (data/mounted.json): each row is a weapon block that fires from a structure, its ammo an item.</summary>
    public GalHack.Arms.Armoury Mounts { get; private init; }

    static GalHack.Arms.Armoury LoadMounts(GalHack.Items.ItemCatalogue items, Catalogue catalogue)
    {
        var mounts = GalHack.Arms.Armoury.LoadFile(SharedPath("Arms", "data", "mounted.json"));
        foreach (GalHack.Arms.WeaponDef w in mounts.All)
        {
            if (!catalogue.TryGetType(w.Item, out BlockType t) || t.Function is not ("weapon" or "turret")) throw new InvalidDataException($"mounted gun '{w.Id}': '{w.Item}' is not a weapon or turret block");
            if (w.Ammo != "" && !items.TryGet(w.Ammo, out _)) throw new InvalidDataException($"mounted gun '{w.Id}': no ammo item '{w.Ammo}'");
            if (w.Energy <= 0f || t.Power != 0f) throw new InvalidDataException($"mounted gun '{w.Id}': it pays by the shot (\"energy\"), its block no power of its own");
        }
        return mounts;
    }

    /// <summary>
    /// A fresh copy of survival's data (the game and each test get their own, since the model
    /// keeps state in some of it). The visor's fall warning uses the physics module's safe
    /// speed: the one damage formula starts hurting there, so that is where the warning belongs.
    /// </summary>
    public SurvivalData Survival()
    {
        SurvivalData data = SurvivalData.Parse(_survival[0], _survival[1], _survival[2], _survival[3]);
        data.Vitals.Fall.SafeSpeed = Physics.Contacts.SafeSpeed;
        return data;
    }

    /// <summary>The body's rules (survival-vitals' vitals.json), read once: the free-breathing figure, the floor and the hard-to-breathe heat and cold every world's air is read against (<see cref="PlanetSurface.World.BreathingRule"/>, the one read every build shares).</summary>
    public VitalsRules Breathing => PlanetSurface.World.BreathingRule.Shared.Body;

    /// <summary>The replicators' tiers (survival-vitals' food.json), read once.</summary>
    public FoodCatalog Food => _food ??= Survival().Food;
    FoodCatalog _food;

    public Structure Blueprint(string file)
    {
        Structure s = GalHack.Structures.Blueprint.Load(File.ReadAllText(Own("data/blueprints/" + file)), Catalogue, out List<string> errors);
        if (errors.Count > 0 || s == null) throw new InvalidDataException($"{file}: {string.Join("; ", errors)}");
        s.DirtyChunks.Clear();
        return s;
    }
}

/// <summary>The slice's own numbers (data/slice.json). Everything marked placeholder there is.</summary>
public sealed class SliceRules
{
    public PlanetRules Planet { get; set; } = new();
    public MaterialRules Materials { get; set; } = new();
    public PlanetSurface.World.ClimateRules Climate { get; set; } = new();
    public ClimateNodeRules ClimateNode { get; set; } = new();
    public FoodRules Food { get; set; } = new();
    public ToolRules Tool { get; set; } = new();
    public PlantRules Plants { get; set; } = new();
    public BuildRules Build { get; set; } = new();
    public WildlifeRules Wildlife { get; set; } = new();
    public TorchRules Torch { get; set; } = new();
    public BikeLampRules BikeLamps { get; set; } = new();
    public ContainerRules Containers { get; set; } = new();
    public FieldRules ForceFields { get; set; } = new();
    public BarRules StructureBar { get; set; } = new();
    public StoreRules Stores { get; set; } = new();

    /// <summary>How long a blueprint set down stocked is stocked for (<see cref="Slice.Construction.Stores"/>).</summary>
    public sealed class StoreRules
    {
        /// <summary>Hours its generators run at full output, and minutes its guns fire on.</summary>
        public double FuelHours { get; set; }
        public double FireMinutes { get; set; }
        /// <summary>Trips by warp across the widest system there is and back, and folds as far as its drive goes.</summary>
        public double WarpTrips { get; set; }
        public double Folds { get; set; }
        /// <summary>The share of its hold that stays free, at least.</summary>
        public double FreeShare { get; set; }
    }
    /// <summary>A vessel's working parts, by block id (<see cref="Slice.Vessels.StructureWork"/>).</summary>
    public Dictionary<string, WorkingPart> Working { get; set; } = new();
    /// <summary>How far a structure's scan marks places, m, by scanner block id.</summary>
    public Dictionary<string, float> Scanners { get; set; } = new();

    /// <summary>How far a structure's panels reach by its best comms block (slice.json comms), past its own area.</summary>
    public Dictionary<string, CommsReach> Comms { get; set; } = new();

    /// <summary>How near its structure a working weather forecast block warns everyone, comms or not, m.</summary>
    public float ForecastRange { get; set; }

    /// <summary>What a metre of ground takes off a blast going through it, in hit points of a block (slice.json blast).</summary>
    public GroundTakes Blast { get; set; } = new();

    public sealed class GroundTakes
    {
        public float Soil { get; set; }
        public float Rock { get; set; }
    }

    public sealed class CommsReach
    {
        /// <summary>zone: within <see cref="Metres"/> in the same zone; world: anywhere on its world and in its orbit; system: anywhere in its star system.</summary>
        public string Scope { get; set; } = "zone";
        public float Metres { get; set; }
        public int Rank => Scope switch { "system" => 2, "world" => 1, _ => 0 };
    }
    /// <summary>What a person of each trade carries besides their weapon (by role, lower case), each good by chance: what their bag holds when they fall, and what a frightened one gives up.</summary>
    public Dictionary<string, CarriedGood[]> Carried { get; set; } = new();

    public sealed class CarriedGood
    {
        public string Item { get; set; } = "";
        public float Chance { get; set; } = 0.5f;
        /// <summary>The most of it, from one.</summary>
        public int Most { get; set; } = 1;
    }

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static SliceRules Parse(string json)
    {
        SliceRules rules = JsonSerializer.Deserialize<SliceRules>(json, Json) ?? throw new InvalidDataException("empty slice.json");
        if (rules.Food.RoomC <= rules.Food.FrozenC) throw new InvalidDataException("slice.json food: roomC must be warmer than frozenC");
        foreach (var (id, part) in rules.Working.Where(w => w.Value.As != null).ToList())
            rules.Working[id] = rules.Working.TryGetValue(part.As, out WorkingPart same) && same.As == null ? same
                : throw new InvalidDataException($"working part '{id}': 'as' names no part of its own ('{part.As}')");
        return rules;
    }

    public sealed class PlanetRules
    {
        public double StartTimeOfDay { get; set; } = 0.27;
        public float ValleyFogScale { get; set; } = 0.45f;
    }

    public sealed class MaterialRules
    {
        /// <summary>Raw ore items per 1 m cell of ore dug (shared/Items' pacing reference).</summary>
        public int OrePerCell { get; set; } = 3;
        /// <summary>Stone per cell of rock dug.</summary>
        public int StonePerRockCell { get; set; } = 1;
        public int BiomassPerPlant { get; set; } = 2;
        /// <summary>The starting kit, in the bunker's locker.</summary>
        public Dictionary<string, int> StartKit { get; set; } = new();
        /// <summary>The generator fuel the bunker starts with, in its storage, by item id.</summary>
        public Dictionary<string, int> StartFuel { get; set; } = new();
        /// <summary>What the sleeper starts with on the toolbar, by item id, in slot order.</summary>
        public List<string> Toolbar { get; set; } = new();
    }

    public sealed class ClimateNodeRules
    {
        public float Radius { get; set; } = 9f;
        public double LowC { get; set; } = 12;
        public double HighC { get; set; } = 26;

        /// <summary>Fuel units it burns a second: a burnstone pack (30) lasts about a day and night (1,440 s, survival.json).</summary>
        public double BurnPerSecond { get; set; } = 0.02;
    }

    /// <summary>How the cold where food lies keeps it (F36; owner, 21 Dec).</summary>
    public sealed class FoodRules
    {
        /// <summary>At this or colder, °C, food doesn't age.</summary>
        public double FrozenC { get; set; }
        /// <summary>At this or warmer, °C, it ages at its shelf life's own rate; between the two, evenly from none to all of it.</summary>
        public double RoomC { get; set; } = 20;

        /// <summary>The share of its rate food ages at, by the temperature where it lies.</summary>
        public double RateAt(double c) => Math.Clamp((c - FrozenC) / (RoomC - FrozenC), 0, 1);
    }

    public sealed class ToolRules
    {
        public float Reach { get; set; } = 7.5f;
        public float DigRadius { get; set; } = 1.42f;
        public float DigInterval { get; set; } = 0.18f;
        public float CutReach { get; set; } = 4f;
        public float ShotDamage { get; set; } = 18f;
        public float ShotInterval { get; set; } = 0.3f;
        public LightningRules Lightning { get; set; } = new();
        public RepairRules Repair { get; set; } = new();

        /// <summary>Gathering works at a rate: damage per second to the cell or plant under the beam at tier 1 (the Sleeper tool), against each thing's durability.</summary>
        public float GatherRate { get; set; } = 3f;
        public DurabilityRules Durability { get; set; } = new();
        /// <summary>Each hand tool by item id: the faster drills the tech tree unlocks.</summary>
        public Dictionary<string, ToolTier> Tiers { get; set; } = new();

        public ToolTier TierOf(string itemId) => itemId != null && Tiers.TryGetValue(itemId, out ToolTier t) ? t : new ToolTier();
    }

    /// <summary>The Sleeper tool's gather blast: a short arc of lightning (see data/slice.json).</summary>
    public sealed class LightningRules
    {
        public float Range { get; set; } = 9f;
        public float PersonDamage { get; set; } = 4f;
        public float StunSeconds { get; set; } = 1.1f;
        public float RestunSeconds { get; set; } = 1.5f;
        /// <summary>Hit points a second off any block not on a core of ours, times the tool's shot: every tool's one pace.</summary>
        public float BlockPerSecond { get; set; } = 5f;
        /// <summary>The share of its bill a place's door or piece of dressing gives as it is worn.</summary>
        public float ExtractShare { get; set; } = 0.3f;
        /// <summary>The tool's shake in the hand with each bolt (the view stays still): how long, how far (m), how fast (Hz), and a gathering pulse's as a share of a blast's.</summary>
        public float ShakeSeconds { get; set; } = 0.12f;
        public float ShakeAmplitude { get; set; } = 0.004f;
        public float ShakeHz { get; set; } = 38f;
        public float GatherShakeShare { get; set; } = 0.6f;
        /// <summary>The steady shake while fire is held, as a share of a blast's jolt, and how long it takes to settle once let go, s.</summary>
        public float HeldShakeShare { get; set; } = 0.45f;
        public float SettleSeconds { get; set; } = 0.08f;
        public float FlashEnergy { get; set; } = 6f;
        public float FlashRange { get; set; } = 11f;
        /// <summary>The bolt comes up, holds and fades smoothly (an arc over a block a little longer); its light comes up and fades. Seconds.</summary>
        public float BoltRise { get; set; } = 0.08f;
        public float BoltHold { get; set; } = 0.07f;
        public float BoltFade { get; set; } = 0.09f;
        public float FlashRise { get; set; } = 0.1f;
        public float FlashFade { get; set; } = 0.25f;
        public float ThunderGap { get; set; } = 0.28f;
    }

    /// <summary>The Sleeper tool's repair cone: reach, half-angle in degrees, the time between its sound's pulses (and tries at restoring), how fast it fills a block (hit points a second), and the share a destroyed block comes back at.</summary>
    public sealed class RepairRules
    {
        public float Range { get; set; } = 6f;
        public float Angle { get; set; } = 14f;
        public float Interval { get; set; } = 0.35f;
        public float Rate { get; set; } = 50f;
        public float RestoreShare { get; set; } = 0.1f;
    }

    /// <summary>How much a hand tool does: its gather rate as a multiple of the Sleeper tool's, the ball of ground its beam reaches, its shots' damage as a multiple.</summary>
    public sealed class ToolTier
    {
        public string Name { get; set; } = "Sleeper tool";
        public float Rate { get; set; } = 1f;
        public float Radius { get; set; } = 1.42f;
        public float Shot { get; set; } = 1f;
        /// <summary>How it works: by lightning, by its head's touch, or by a stream of plasma.</summary>
        public ToolWork Work { get; set; } = ToolWork.Lightning;
        /// <summary>How far it works anything, m: off the eye, or for one that works by touch off the hips of who holds it; null: the Sleeper tool's reaches, one for the ground, one for plants, one for its blast.</summary>
        public float? Reach { get; set; }
        /// <summary>How deep a pulse may wear, m from the eye, when that is further than it reaches to touch; null: as far as it reaches.</summary>
        public float? Depth { get; set; }
    }

    /// <summary>How a hand tool gathers.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ToolWork>))]
    public enum ToolWork { Lightning, Touch, Plasma }

    /// <summary>How much work each kind of ground takes before it is gone (damage units; a pulse does rate x interval of them); an ore's is its hardness (shared/Items/data/deposits.json).</summary>
    public sealed class DurabilityRules
    {
        public float Soil { get; set; } = 1f;
        public float Rock { get; set; } = 2f;
        public float DeepRock { get; set; } = 3f;
    }

    /// <summary>Plants' hit points at scale 1 (a tree's by its trunk against <see cref="Trunk"/> m), worn by the tool's blast and by weapons alike; and what they give, by the share taken.</summary>
    public sealed class PlantRules
    {
        public float Plant { get; set; } = 2.5f;
        public float Tree { get; set; } = 15f;
        public float Boulder { get; set; } = 8.3f;
        public float Trunk { get; set; } = 0.3f;
        /// <summary>A tree gives this many times a plant's materials; a boulder this much stone a scale.</summary>
        public float TreeYield { get; set; } = 1.5f;
        public float BoulderStone { get; set; } = 3f;
    }

    public sealed class BuildRules
    {
        public float Reach { get; set; } = 9f;
        public float BlueprintPlacesPerSecond { get; set; } = 8f;
        /// <summary>The most the ground may fall under a base's footprint where PLACE sets one down, m.</summary>
        public float BaseFall { get; set; } = 6f;
        public CraftGapRules CraftGap { get; set; } = new();
        public string StarterBlueprint { get; set; } = "starter.gbp";
        /// <summary>The BLUEPRINTS tab's starter set (data/blueprints), Large and Small together.</summary>
        public List<string> Library { get; set; } = new() { "starter.gbp" };
        /// <summary>Where blueprints the player saves go (the library's Yours).</summary>
        public string Saved { get; set; } = "user://blueprints";
        public AreaRules Area { get; set; } = new();
    }

    /// <summary>The most a landed craft may leave under a foot (<see cref="Vessels.Standing.Most"/>): a share of half its footprint's diagonal, within limits, m.</summary>
    public sealed class CraftGapRules
    {
        public float Share { get; set; } = 0.2f;
        public float Least { get; set; } = 0.75f;
        public float Most { get; set; } = 2f;

        /// <summary>The most a craft PLACE sets down is turned off level to a slope its legs can't take up, degrees.</summary>
        public float Turn { get; set; } = 15f;

        public float Of(float half) => Math.Clamp(Share * half, Least, Most);
    }

    /// <summary>A structure's area: its bounding box plus one margin and a share of its size, m.</summary>
    public sealed class AreaRules
    {
        public float Margin { get; set; } = 12f;
        public float SizeShare { get; set; } = 0.9f;
    }

    public sealed class TorchRules
    {
        public float Range { get; set; } = 45f;
        public float Angle { get; set; } = 32f;
        public float Energy { get; set; } = 5.5f;
        public float Attenuation { get; set; } = 1f;
    }

    /// <summary>A hover bike's lamps: its headlamps' light (shared where it has two), and the tail lamp's glow on what is near it.</summary>
    public sealed class BikeLampRules
    {
        public float Range { get; set; }
        public float Angle { get; set; }
        public float Energy { get; set; }
        public float Attenuation { get; set; }
        public float TailRange { get; set; }
        public float TailEnergy { get; set; }
    }

    /// <summary>Force fields: each tier by its component's item id, the draw on the capacitors, and the sizes a field may be drawn.</summary>
    public sealed class FieldRules
    {
        public Dictionary<string, FieldTier> Tiers { get; set; } = new();
        /// <summary>MW for each 1 m tile of a field that is up; an open outer door's field, MW.</summary>
        public double DrawPerTile { get; set; } = 0.01;
        public double DoorDraw { get; set; } = 0.0005;
        public int MinSide { get; set; } = 2;
        public int MaxSide { get; set; } = 48;

        public FieldTier TierOf(string itemId) => itemId != null && Tiers.TryGetValue(itemId, out FieldTier t) ? t : null;

        /// <summary>Why a blueprint's field can't be built, or null: a component there isn't, or a size none is drawn in.</summary>
        public string Refuses(ForceField f) =>
            TierOf(f.Tier) == null ? $"no force field '{f.Tier}'"
            : Math.Min(f.Width, f.Height) < MinSide || Math.Max(f.Width, f.Height) > MaxSide ? $"a force field {f.Width} x {f.Height} ({MinSide} to {MaxSide} each way)" : null;
    }

    /// <summary>What a field of one tier can take before it fizzles (its cap), seconds at zero before it starts growing back, and seconds to grow from zero to its cap.</summary>
    public sealed class FieldTier
    {
        public float Strength { get; set; } = 600f;
        public float RegrowDelay { get; set; } = 30f;
        public float RegrowSeconds { get; set; } = 20f;
    }

    /// <summary>The structure's toolbar in a command chair: its kinds of slot, in data order (<see cref="Slice.Vessels.StructureBar"/>).</summary>
    public sealed class BarRules
    {
        public List<BarKind> Kinds { get; set; } = new();
    }

    /// <summary>A kind of slot on the structure's toolbar: its label, the block functions that bring it, what its key does, its icon, its end, and a slot per block type or one.</summary>
    public sealed class BarKind
    {
        public string Id { get; set; } = "";
        public string Label { get; set; }
        public List<string> Functions { get; set; } = new();
        public string Act { get; set; } = "toggle";
        public string Icon { get; set; } = "";
        public string End { get; set; } = "left";
        public bool PerType { get; set; }
        /// <summary>A picked slot's modes, its key stepping through them and back to unpicked (a mining laser's mine and repair; none: one); at most two, its blocks' main and other mode.</summary>
        public List<string> Modes { get; set; } = new();
    }

    /// <summary>A vessel's working part (a drill, a mining laser, a harvester), run from the chair bar: what it does to what it meets.</summary>
    public sealed class WorkingPart
    {
        /// <summary>The same part as another block's, on another mount (the salvage laser and turret: the mining laser T2, owner 12 Dec).</summary>
        public string As { get; set; }
        /// <summary>dig: wears the ground into ore (drills, a laser's mine mode); mow: chips plants and runs down the living, taking what they give (harvesters).</summary>
        public string Work { get; set; } = "dig";
        /// <summary>Its digging, on the hand tools' scale (the Sleeper tool's 1), and the cells about the centre it wears.</summary>
        public float Rate { get; set; }
        public float Radius { get; set; } = 1.42f;
        /// <summary>How far past its working face it works, m.</summary>
        public float Reach { get; set; } = 2f;
        /// <summary>Hit points a second into the living and plants.</summary>
        public float Harm { get; set; }
        public float Wear { get; set; }
        /// <summary>Into a block or a shield, whoever's, times <see cref="LightningRules.BlockPerSecond"/>.</summary>
        public float Shot { get; set; }
        /// <summary>How hard a pulse of a drill's bit bites, against a block's armour and resistance as a shot of so many points; 0 is a beam's, which passes armour.</summary>
        public float Bite { get; set; }
        /// <summary>
        /// How well it consumes what it kills, a harvester's 1 (owner, 12 Dec: a mining laser does too, "but not as effective"): its
        /// harm into the living and wear into plants, and what it takes of them, all scale by it. 0 consumes nothing (a drill: it
        /// "can kill people, wildelife and trees, but doesn't consume them or take their stuff"): it harms them at its whole harm, and a
        /// tree it fells falls.
        /// </summary>
        public float Consume { get; set; }
        /// <summary>In its other mode: hit points a second it mends a block it meets (0: none).</summary>
        public float Repair { get; set; }
        /// <summary>A beam shows from its lens while it fires.</summary>
        public bool Beam { get; set; }
    }

    public sealed class ContainerRules
    {
        public int[] Corpse { get; set; } = { 4, 4 };
        /// <summary>The one bag, whoever's it is.</summary>
        public int[] Bag { get; set; } = { 8, 8 };
    }

    public sealed class WildlifeRules
    {
        public float PatchHalfSize { get; set; } = 300f;
        public float SafeRadius { get; set; } = 60f;
        public float Alienness { get; set; } = 0.25f;
        /// <summary>Server setting: whether block-breaking creatures can damage players' bases.</summary>
        public bool BreakBases { get; set; } = true;

        /// <summary>The most wild creatures a patch holds on the most livable world.</summary>
        public int MostPerPatch { get; set; } = 70;

        /// <summary>Groups of each species a patch holds on the most livable world, against its natural number (giants 1, the rest 2).</summary>
        public float Density { get; set; } = 1f;

        /// <summary>
        /// How much the world's layers (a dead or barren world, a rich one) move its numbers: 0 not at
        /// all, 1 fully. Most of the way: a dead world plainly quiet, a living one alive.
        /// </summary>
        public float LayerWeight { get; set; } = 0.8f;

        /// <summary>
        /// Topping up as you go: every few seconds, once you have moved on, a group comes back out of
        /// sight while fewer than this share of the patch's most live within 250 m of you.
        /// </summary>
        public float NearShare { get; set; } = 0.6f;

        /// <summary>How livable a world of each archetype is, 0..1: lush worlds busiest, lava all but dead.</summary>
        public Dictionary<string, float> Livable { get; set; } = new() { ["Temperate"] = 1f, ["Alien"] = 0.6f, ["Arid"] = 0.35f, ["Ice"] = 0.3f, ["Lava"] = 0.08f };

        /// <summary>An airless cratered body (barren rock) holds this share of that.</summary>
        public float Cratered { get; set; } = 0.4f;

        public float LivableOn(Planets.Gen.PlanetSpec spec) =>
            Livable.GetValueOrDefault(spec.Archetype.ToString(), 0.5f) * (spec.Airless ? Cratered : 1f);
    }
}
