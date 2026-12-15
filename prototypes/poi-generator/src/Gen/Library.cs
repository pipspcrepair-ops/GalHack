#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GalHack.Claims;

namespace PoiGenerator.Gen;

/// <summary>
/// Guard, Turret, Hover and Boss defend a place for its faction. Corrupted are defenders the
/// Hollow Bloom has taken, Hollow are its own creatures, Fauna moved in after everyone left.
/// </summary>
public enum EnemyKind : byte { Guard, Turret, Hover, Boss, Corrupted, Hollow, Fauna }

/// <summary>
/// Who is firing, for the combat system: it ramps accuracy toward a class-versus-target
/// baseline after warning shots, and capital-class rounds fly slowly. Combat itself lives
/// elsewhere; places only tag their defenders.
/// </summary>
public enum ShooterClass : byte { None, Infantry, SmallVessel, Capital }

/// <summary>One roster line from data/rosters.txt.</summary>
public sealed record EnemyDef(string Name, EnemyKind Kind, ShooterClass Shooter, string Weapon)
{
    public bool Armed => Shooter != ShooterClass.None;
}

/// <summary>
/// An item a cache can hold: a real shared/Items id, its name and rarity on the five-step ladder,
/// a trade value for comparing hauls, and tags that match places (medical, military, ore...).
/// </summary>
public sealed record LootItem(string Id, string Name, Rarity Rarity, int Value, string[] Tags)
{
    public int Tier => (int)Rarity + 1;
    public bool Unique => Rarity == Rarity.Unique;
}

/// <summary>Every piece of authored data the generator reads, parsed and cross-checked.</summary>
public sealed class PoiLibrary
{
    public Dictionary<string, Kit> Kits = new();
    public List<FamilyDef> Families = new();
    /// <summary>The families the poi factory lays out (<see cref="FamilyDef.Laid"/>): the ones to ask it for a layout. <see cref="Families"/> also holds those the world build lays out itself.</summary>
    public List<FamilyDef> Laid => Families.Where(f => f.Laid).ToList();
    public Dictionary<string, List<EnemyDef>> Rosters = new();
    public List<LootItem> Loot = new();
    public Dictionary<string, RoomDef> Rooms = new();
    public Dictionary<string, ProgramDef> Programs = new();
    public Dictionary<string, SiteDef> Sites = new();
    /// <summary>Kinds of place as data, planned fresh for every spawn (data/place-types.txt).</summary>
    public List<PlaceType> Types = new();
    /// <summary>World types, themes, features and presences (data/world-layers.txt): a world rolls one of each kind it can and they combine.</summary>
    public List<WorldLayer> Layers = new();
    /// <summary>Places in space and how a system's space is filled (data and siting only for now).</summary>
    public List<SpaceSiteDef> SpaceSites = new();
    public List<OrbitTheme> OrbitThemes = new();
    /// <summary>Faction sigils as painted cells (data/sigils.txt), by faction.</summary>
    public Dictionary<string, SigilDef> Sigils = new();

    /// <summary>The house families (data/homes.txt): what a house is put together from, by climate, tech and era.</summary>
    public HomeBook Homes = new();

    /// <summary>What each layer value leaves lying about in a world's streets, squares, gardens and roads (data/world-dressing.txt).</summary>
    public DressBook Dressing = new();

    /// <summary>What places' faces are finished in (data/finishes.txt): the defaults by material, and each room purpose's own.</summary>
    public FinishBook Finishes = new();

    /// <summary>How a war's strikes came down and what they aimed at (data/strikes.txt).</summary>
    public StrikeBook Strikes = new();
    /// <summary>What each purpose below ground asks of its plan (data/depths.txt): see <see cref="Depths"/>.</summary>
    public Dictionary<string, DepthDef> Depths = new();

    /// <summary>What each age built with and how its buildings stand (data/eras.txt).</summary>
    public EraBook Eras = new();

    public FamilyDef Family(string id)
    {
        // Looked up by id thousands of times a world: indexed, and indexed again whenever the list changes.
        var index = _byId;
        if (index == null || _indexed != Families.Count || _indexedList != Families)
        {
            index = new Dictionary<string, FamilyDef>();
            foreach (FamilyDef f in Families) index.TryAdd(f.Id, f);
            (_byId, _indexed, _indexedList) = (index, Families.Count, Families);
        }
        return index.TryGetValue(id, out FamilyDef found) ? found : Families.First(f => f.Id == id);
    }
    Dictionary<string, FamilyDef>? _byId;
    int _indexed = -1;
    List<FamilyDef>? _indexedList;

    /// <summary>
    /// How far a family's ground reaches from its middle, m: half the longer side of the most ground its places take, read from what
    /// each spawn of it is built from: every variant laid out as authored, or for a place type's family its sketch as a world this size
    /// has it (<see cref="PlaceTypes.PlanFor"/>). The plan spaces and rings its places by it (RegionPlan), seating keeps their rings by
    /// it, and the tests measure by it. Worked out once a family (and world size, for a sketch), side by side safely.
    /// </summary>
    public double Reach(FamilyDef f, double worldWidth, double worldDepth) =>
        _reach.GetOrAdd(f.Types.Count > 0 ? (f, worldWidth, worldDepth) : (f, 0, 0), k => new Lazy<double>(() =>
        {
            if (k.F.Types.Count == 0) return PoiFactory.Ground(this, k.F);
            SketchBox box = PlaceTypes.PlanFor(this, k.F, null, Hash.Of(k.F.Id), k.W, k.D).Footprint;
            return Math.Max(box.W, box.D) / 2.0;
        })).Value;
    readonly System.Collections.Concurrent.ConcurrentDictionary<(FamilyDef F, double W, double D), Lazy<double>> _reach = new();
    public RoomDef Room(string id) => Rooms.TryGetValue(id, out var r) ? r : throw new KeyNotFoundException($"no room '{id}' in rooms.txt");

    /// <summary>Loads from (file name, text) pairs, so the caller decides where files come from.</summary>
    public static PoiLibrary Load(IEnumerable<(string Name, string Text)> files)
    {
        var lib = new PoiLibrary();
        foreach (var (name, text) in files.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            if (name.EndsWith(".kit", StringComparison.Ordinal))
            {
                var kit = KitParser.Parse(text, name);
                lib.Kits.Add(kit.Id, kit);
            }
            else if (name.EndsWith("families.txt", StringComparison.Ordinal)) lib.Families.AddRange(FamilyParser.Parse(text, name));
            else if (name.EndsWith("rosters.txt", StringComparison.Ordinal)) lib.Rosters = ParseRosters(text, name);
            else if (name.EndsWith("loot.txt", StringComparison.Ordinal)) lib.Loot = ParseLoot(text, name);
            else if (name.EndsWith("rooms.txt", StringComparison.Ordinal)) lib.Rooms = ArchParser.Rooms(text, name);
            else if (name.EndsWith("programs.txt", StringComparison.Ordinal)) lib.Programs = ArchParser.Programs(text, name);
            else if (name.EndsWith("sites.txt", StringComparison.Ordinal)) lib.Sites = ArchParser.Sites(text, name);
            else if (name.EndsWith("place-types.txt", StringComparison.Ordinal)) lib.Types = PlaceType.Parse(text, name);
            else if (name.EndsWith("world-layers.txt", StringComparison.Ordinal)) lib.Layers = LayerParser.Parse(text, name);
            else if (name.EndsWith("sigils.txt", StringComparison.Ordinal)) lib.Sigils = SigilDef.Parse(text, name);
            else if (name.EndsWith("orbit.txt", StringComparison.Ordinal)) OrbitParser.Parse(text, name, lib.SpaceSites, lib.OrbitThemes);
            else if (name.EndsWith("homes.txt", StringComparison.Ordinal)) lib.Homes = HomeBook.Parse(text, name);
            else if (name.EndsWith("world-dressing.txt", StringComparison.Ordinal)) lib.Dressing = DressBook.Parse(text, name);
            else if (name.EndsWith("finishes.txt", StringComparison.Ordinal)) lib.Finishes = FinishBook.Parse(text, name);
            else if (name.EndsWith("strikes.txt", StringComparison.Ordinal)) lib.Strikes = StrikeBook.Parse(text, name);
            else if (name.EndsWith("depths.txt", StringComparison.Ordinal)) lib.Depths = DepthParser.Parse(text, name);
            else if (name.EndsWith("eras.txt", StringComparison.Ordinal)) lib.Eras = EraBook.Parse(text, name);
        }
        lib.Check();
        return lib;
    }

    /// <summary>The modules a family can use for one step.</summary>
    public List<ModuleTemplate> Modules(FamilyDef family, string alias, ModuleKind kind)
    {
        if (!family.Kits.TryGetValue(alias, out KitRef r)) r = family.Kits["main"];
        return Kits[r.KitId].Modules.Where(m => m.Kind == kind && m.HasTag(r.Tag)).ToList();
    }

    public Kit KitFor(FamilyDef family, string alias = "main")
    {
        if (family.Generator == Generator.Kit)
            return Kits[(family.Kits.TryGetValue(alias, out KitRef r) ? r : family.Kits["main"]).KitId];
        string style = family.Site != null ? Sites[family.Site].Style : family.Types.Count > 0 ? PlaceTypes.Style : Programs[family.Program!].Style;
        return Kits[style];
    }

    public List<EnemyDef> Roster(string section) => Rosters.TryGetValue(section, out var r) ? r : new List<EnemyDef>();

    /// <summary>Fails loudly at load time if a family asks for something no kit, program or site provides.</summary>
    void Check()
    {
        foreach (var f in Families)
        {
            if (!f.Buried && !Rosters.ContainsKey(f.Roster)) throw new FormatException($"family {f.Id}: no roster [{f.Roster}]"); // (a buried family has no defenders)
            if (f.Generator == Generator.Kit)
            {
                foreach (var (_, r) in f.Kits)
                    if (!Kits.ContainsKey(r.KitId)) throw new FormatException($"family {f.Id}: no kit '{r.KitId}'");
                foreach (var v in f.Variants)
                {
                    var kinds = v.Path.Select(s => new KindRef(s.Alias, s.Kind)).Concat(v.Grow).Concat(v.BranchChains.SelectMany(c => c));
                    foreach (var k in kinds)
                        if (Modules(f, k.Alias, k.Kind).Count == 0)
                            throw new FormatException($"family {f.Id} '{v.Name}': no {k} modules in its kits");
                }
                continue;
            }
            foreach (string t in f.Types)
                if (Types.All(x => x.Id != t)) throw new FormatException($"family {f.Id}: no place type '{t}'");
            foreach (var v in f.Variants)
            {
                string? site = v.Site ?? f.Site, program = v.Program ?? f.Program;
                if (site != null && !Sites.ContainsKey(site)) throw new FormatException($"family {f.Id}: no site '{site}'");
                if (site == null && program != null && !Programs.ContainsKey(program)) throw new FormatException($"family {f.Id}: no program '{program}'");
            }
        }
        foreach (var p in Programs.Values)
        {
            if (!Kits.ContainsKey(p.Style)) throw new FormatException($"program {p.Id}: no style kit '{p.Style}'");
            foreach (var d in p.Bands.Values.SelectMany(b => b))
                if (!Rooms.ContainsKey(d.Room)) throw new FormatException($"program {p.Id}: no room '{d.Room}'");
            foreach (string r in p.Fill)
                if (!Rooms.ContainsKey(r)) throw new FormatException($"program {p.Id}: no fill room '{r}'");
        }
        foreach (var s in Sites.Values)
        {
            if (!Kits.ContainsKey(s.Style)) throw new FormatException($"site {s.Id}: no style kit '{s.Style}'");
            foreach (var part in s.Parts.Where(p => p.Kind == "building"))
                if (!Programs.ContainsKey(part.Arg("program"))) throw new FormatException($"site {s.Id}: no program '{part.Arg("program")}'");
            foreach (var part in s.Parts.Where(p => p.Kind == "below" || p.Kind == "grand" && p.Arg("what") == "below"))
                if (!Depths.ContainsKey(part.Arg("purpose"))) throw new FormatException($"site {s.Id}: no depth purpose '{part.Arg("purpose")}'");
        }
        foreach (var d in Depths.Values)
            foreach (string r in d.RoomIds)
                if (!Rooms.ContainsKey(r)) throw new FormatException($"depth {d.Id}: no room '{r}'");
        foreach (var r in Rooms.Values)
            foreach (string n in r.Near.Concat(r.Avoid))
                if (!Rooms.ContainsKey(n)) throw new FormatException($"room {r.Id}: near/avoid names unknown room '{n}'");
        if (Rooms.Count > 0 && !Rooms.ContainsKey("vault")) throw new FormatException("rooms.txt needs a 'vault' room");
    }

    static Dictionary<string, List<string>> ParseSections(string text)
    {
        var sections = new Dictionary<string, List<string>>();
        List<string>? current = null;
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                string name = line[1..^1];
                if (!sections.TryGetValue(name, out current)) sections[name] = current = new List<string>();
                continue;
            }
            current?.Add(line);
        }
        return sections;
    }

    // kind  shooter  weapon  name...
    static Dictionary<string, List<EnemyDef>> ParseRosters(string text, string source)
    {
        var result = new Dictionary<string, List<EnemyDef>>();
        foreach (var (section, lines) in ParseSections(text))
        {
            var list = new List<EnemyDef>();
            foreach (string line in lines)
            {
                string[] p = line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 4) throw new FormatException($"{source} [{section}]: '{line}' is not 'kind shooter weapon name'");
                var kind = Enum.Parse<EnemyKind>(p[0], true);
                var shooter = p[1] switch
                {
                    "none" => ShooterClass.None,
                    "infantry" => ShooterClass.Infantry,
                    "small-vessel" => ShooterClass.SmallVessel,
                    "capital" => ShooterClass.Capital,
                    _ => throw new FormatException($"{source} [{section}]: unknown shooter class '{p[1]}'"),
                };
                list.Add(new EnemyDef(string.Join(' ', p.Skip(3)), kind, shooter, p[2]));
            }
            result[section] = list;
        }
        return result;
    }

    /// <summary>Trade value by rarity, so hauls can be compared (shared/Items has no prices).</summary>
    public static int ValueOf(Rarity r) => r switch
    {
        Rarity.Common => 6, Rarity.Uncommon => 22, Rarity.Rare => 65, Rarity.Exotic => 160, _ => 420,
    };

    // id  rarity  tags  name...
    static List<LootItem> ParseLoot(string text, string source)
    {
        var items = new List<LootItem>();
        int n = 0;
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            n++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] p = line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 4) throw new FormatException($"{source}:{n}: loot lines are 'id rarity tags name'");
            if (!Enum.TryParse(p[1], true, out Rarity rarity)) throw new FormatException($"{source}:{n}: '{p[1]}' is not a rarity");
            string[] tags = p[2] == "-" ? Array.Empty<string>() : p[2].Split(',');
            items.Add(new LootItem(p[0], string.Join(' ', p.Skip(3)), rarity, ValueOf(rarity), tags));
        }
        if (items.Count == 0) throw new FormatException($"{source}: no loot");
        foreach (Rarity r in Enum.GetValues<Rarity>())
            if (!items.Any(i => i.Rarity == r)) throw new FormatException($"{source}: no {r} items");
        return items;
    }
}
