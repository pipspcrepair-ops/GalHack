using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

/// <summary>Where a blueprint in the library comes from: the game's starter set, or one the player saved.</summary>
public enum BlueprintSource { Starter, Yours }

/// <summary>
/// One blueprint in the library: its plan (never built on: placing copies it) and the numbers that
/// change with nothing but the gravity they are on (size, mass, the four numbers, the blocks it takes).
/// </summary>
public sealed class LibraryEntry
{
    public string File;
    public BlueprintSource Source;
    public Structure Plan;
    /// <summary>A player's as its file had it when it was read, or null for one of the game's own.</summary>
    public string Text;
    public string Name => Plan.Name;

    /// <summary>Its bounding box, metres (x across, y up, z long).</summary>
    public Vector3 Size;
    public double MassT;

    /// <summary>Its blocks, each counted once however many cells it fills.</summary>
    public int Blocks;

    /// <summary>The four numbers in its own mode on the library's gravity; null in Base Mode, which never moves.</summary>
    public HandlingStats Handling { get; private set; }

    /// <summary>What it flies on, read once from its plan, or null in Base Mode.</summary>
    internal StructureVessel Flies;

    /// <summary>The items it uses (<see cref="BlueprintLibrary.Cost"/>), counted once: the page asks at every redraw, and a big ship has 20,000 blocks.</summary>
    public Bill Cost;

    /// <summary>Every block family it uses, by block id, and how many; and by item id its force fields' components and the plates on their emitters.</summary>
    public IReadOnlyList<(string BlockId, int Count)> Families;

    /// <summary>The cargo it can come with (<see cref="Construction.Cargo"/>): what its holds held as the player saved it, or, for one of the game's own, the stores worked out from its devices; empty for one with none.</summary>
    public IReadOnlyList<CargoLot> Cargo => _cargo ??= CargoOf();
    IReadOnlyList<CargoLot> _cargo;
    internal Func<IReadOnlyList<CargoLot>> CargoOf;

    /// <summary>Its numbers and its stores on a gravity.</summary>
    internal void On(float gravity, GameData data)
    {
        Handling = Flies == null ? null : HandlingModel.Compute(Flies, new FlightConditions(gravity, true), data.Handling);
        _cargo = null;
    }
}

/// <summary>
/// The BLUEPRINTS tab's library: the starter set the game ships (data/blueprints, listed in
/// slice.json's build.library) under Large and Small, and the blueprints the player saved
/// (build.saved, user://) under Yours. Any structure the player owns can be saved: as a design, at
/// full hit points, under a name of their own, in a new file (an old one is never overwritten).
/// Reading it takes a worker a good part of a second, so it is read once, ahead of the tab (<see cref="Ui.BlueprintsSection.Library"/>):
/// another gravity changes only its numbers (<see cref="On"/>), a blueprint saved or gone only its own entry.
/// </summary>
public sealed class BlueprintLibrary
{
    readonly GameData _data;
    /// <summary>The gravity its numbers are on, m/s².</summary>
    public float Gravity { get; private set; }
    readonly List<LibraryEntry> _starters = new();
    readonly List<LibraryEntry> _yours = new();

    /// <summary>The folder saved blueprints live in (a user:// path); tests point it elsewhere.</summary>
    public string Folder { get; private set; }

    /// <summary>Files under <see cref="Folder"/> that didn't load, and why (shown nowhere: tests and the log).</summary>
    public readonly List<string> Rejected = new();

    /// <summary>What each file under <see cref="Folder"/> was read as, or why it wasn't, and the file as it was then.</summary>
    readonly Dictionary<string, (DateTime Written, long Length, LibraryEntry Entry, string Why)> _read = new(StringComparer.Ordinal);

    public const int MaxName = 28;

    public BlueprintLibrary(GameData data, float gravity, string folder = null)
    {
        _data = data;
        Gravity = gravity;
        foreach (string file in data.Rules.Build.Library)
            _starters.Add(Entry(data.Blueprint(file), file, BlueprintSource.Starter, System.IO.File.ReadAllText(GameData.Own("data/blueprints/" + file))));
        UseFolder(folder ?? data.Rules.Build.Saved);
    }

    public IReadOnlyList<LibraryEntry> Starters => _starters;
    public IReadOnlyList<LibraryEntry> Yours => _yours;
    public IEnumerable<LibraryEntry> All => _starters.Concat(_yours);

    /// <summary>Changes are counted, so the tab redraws when the library does.</summary>
    public int Version { get; private set; }

    /// <summary>Puts its numbers on a gravity: nothing is read again.</summary>
    public void On(float gravity)
    {
        if (gravity == Gravity) return;
        Gravity = gravity;
        foreach (LibraryEntry e in All) e.On(gravity, _data);
        Version++;
    }

    /// <summary>Reads saved blueprints from another folder (tests use their own).</summary>
    public void UseFolder(string folder)
    {
        Folder = folder;
        Refresh();
    }

    /// <summary>The saved blueprints as their files are now, oldest name first: only a file that is new or changed is read.</summary>
    public void Refresh()
    {
        _yours.Clear();
        Rejected.Clear();
        string dir = ProjectSettings.GlobalizePath(Folder);
        string[] files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.gbp").OrderBy(f => f, StringComparer.Ordinal).ToArray() : Array.Empty<string>();
        foreach (string gone in _read.Keys.Except(files).ToList()) _read.Remove(gone);
        foreach (string path in files)
        {
            var f = new FileInfo(path);
            if (!_read.TryGetValue(path, out var was) || (was.Written, was.Length) != (f.LastWriteTimeUtc, f.Length))
            {
                LibraryEntry e = Saved(path, out string why);
                _read[path] = was = (f.LastWriteTimeUtc, f.Length, e, why);
            }
            if (was.Entry != null) _yours.Add(was.Entry);
            else Rejected.Add(was.Why);
        }
        Version++;
    }

    /// <summary>A saved blueprint's file read, or null and why not.</summary>
    LibraryEntry Saved(string path, out string why)
    {
        why = null;
        string text = System.IO.File.ReadAllText(path);
        Structure s = Blueprint.Load(text, _data.Catalogue, out List<string> errors);
        errors.AddRange(s?.Fields.Select(_data.Rules.ForceFields.Refuses).Where(no => no != null) ?? Enumerable.Empty<string>());
        if (errors.Count > 0)
        {
            why = $"{Path.GetFileName(path)}: {string.Join("; ", errors.Take(3))}";
            return null;
        }
        s.DirtyChunks.Clear();
        return Entry(s, path, BlueprintSource.Yours, text);
    }

    LibraryEntry Entry(Structure plan, string file, BlueprintSource source, string text)
    {
        var (min, max) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        StructureStats st = StructureStats.Compute(plan);
        var entry = new LibraryEntry
        {
            File = file, Source = source, Plan = plan, Text = source == BlueprintSource.Yours ? text : null,
            Size = new Vector3(max.X - min.X + 1, max.Y - min.Y + 1, max.Z - min.Z + 1) * cell,
            MassT = st.Mass, Blocks = plan.BlockCount, Flies = plan.Mode == CoreMode.Base ? null : new StructureVessel(plan, _data.Handling), Cost = Cost(_data.Items, plan),
            Families = BuildingBridge.BlocksOf(plan).Select(b => (b.BlockId, b.Count))
                .Concat(plan.Fields.SelectMany(f => BuildingBridge.FieldItems(plan, f)).GroupBy(kv => kv.Key).Select(g => (g.Key, g.Sum(kv => kv.Value))))
                .OrderByDescending(f => f.Item2).ThenBy(f => f.Item1, StringComparer.Ordinal).ToList(),
            CargoOf = () => source == BlueprintSource.Starter ? Cargo.Stores(plan, _data, Gravity) : Cargo.Recorded(plan, _data.Items),
        };
        entry.On(Gravity, _data);
        return entry;
    }

    /// <summary>Why a name can't be saved under, or null.</summary>
    public static string NameProblem(string name)
    {
        string n = (name ?? "").Trim();
        if (n.Length == 0) return "NAME IT";
        if (n.Length > MaxName) return $"{MaxName} LETTERS AT MOST";
        if (n.Any(c => char.IsControl(c))) return "LETTERS AND DIGITS";
        return null;
    }

    /// <summary>
    /// Saves a structure as a new blueprint under a name: a design, so every block at full hit
    /// points, in its mode, with its paint and lights, and what its holds hold now. Null (and why) if the name won't do.
    /// </summary>
    public LibraryEntry Save(Structure s, string name, out string why)
    {
        why = NameProblem(name);
        if (why != null) return null;
        if (s.Core == null) { why = "NO CORE"; return null; }
        string dir = ProjectSettings.GlobalizePath(Folder);
        Directory.CreateDirectory(dir);
        string slug = Slug(name.Trim()), path = Path.Combine(dir, slug + ".gbp");
        for (int i = 2; System.IO.File.Exists(path); i++) path = Path.Combine(dir, $"{slug}-{i}.gbp");
        System.IO.File.WriteAllText(path, Text(s, name.Trim()), new UTF8Encoding(false));
        Refresh();
        return _yours.FirstOrDefault(e => e.File == path);
    }

    /// <summary>A structure as blueprint text: a copy at full hit points, named, so the live structure is untouched.</summary>
    public static string Text(Structure s, string name) => Blueprint.Save(Design(s, name));

    /// <summary>
    /// A copy of a structure as a design: its blocks, shapes, turns, paint, doors and their settings (a light's colour and animation),
    /// its force fields and deco pieces, its toolbar and switches, every block whole; nobody's (its core claims for whoever places it), and none of its blocks' identity
    /// (<see cref="BlockRecord.Settings"/>): a design placed is new blocks, each given its own ID as it is set down, never a copy of a live one's.
    /// What each hold holds is written on its block (its counts; food comes fresh), a record of its cargo and no cargo: nothing placed or built from
    /// a design takes it from there (<see cref="Cargo"/> is the one way it comes aboard).
    /// </summary>
    public static Structure Design(Structure s, string name)
    {
        var copy = new Structure(s.Catalogue) { Name = name, Mode = s.Mode, GravityOn = s.GravityOn, Bar = (string[])s.Bar?.Clone() };
        copy.SystemsOff.UnionWith(s.SystemsOff);
        for (int i = 1; i < s.Palette.Count; i++) copy.Palette.Intern(s.Palette[(ushort)i], s.Palette.NameOf((ushort)i));
        foreach (var (p, b) in s.Blocks())
        {
            Block whole = b;
            whole.Hp = s.StatsOf(b).MaxHp;
            whole.Flags &= ~BlockFlags.Broken;
            copy.Set(p, whole);
            copy.SetRecord(p, s.RecordAt(p).Settings with { Held = Cargo.Counts(s.RecordAt(p).Held) });
        }
        copy.Fields.AddRange(s.Fields.Select(f => f.Fresh()));
        copy.Decos.AddRange(s.Decos.Select(d => d.Copy()));
        copy.DirtyChunks.Clear();
        return copy;
    }

    static string Slug(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.ToLowerInvariant())
            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : '-');
        string slug = sb.ToString().Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal)) slug = slug.Replace("--", "-", StringComparison.Ordinal);
        return slug.Length == 0 ? "blueprint" : slug;
    }

    // ---- What it takes ---------------------------------------------------------------------------

    /// <summary>The items a blueprint uses: one per block, a door's units, a component per force field (what the projector draws from your bag).</summary>
    public static Bill Cost(ItemCatalogue items, Structure plan) => BuildingBridge.ItemsOf(items, plan);
}
