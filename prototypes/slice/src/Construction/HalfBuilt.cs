using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

/// <summary>
/// A blueprint half built (T7.39): kept on the craft that grows from it (<see cref="Vessel.Build"/>), a base too, so it is put down and gone on with
/// by any sleeper, folds away with its craft and is lost with it or its core. It carries its own plan: what the library's file says later is nothing
/// to it. What is missing of the hull is read off the craft each time, never counted, till the hull has once stood whole: from then on the hull is its
/// owner's, and only the cargo is left.
/// </summary>
public sealed class HalfBuilt
{
    /// <summary>The blueprint's name, and its blocks.</summary>
    public string Name { get; }
    public int Blocks { get; }

    /// <summary>The game's own blueprint file it is, or null for a player's.</summary>
    public string Stock { get; }

    /// <summary>What it is built from; null once it has stood whole.</summary>
    public Structure Plan { get; private set; }

    /// <summary>It comes with its cargo; else it is over as it stands once its hull is whole.</summary>
    public bool Stocked = true;

    /// <summary>Its cargo still to be made, or null for one with none to come with.</summary>
    public CargoLoading Loading { get; }

    /// <summary>Where its craft was last stood on the ground as it grew.</summary>
    public Vector3 StoodAt;

    /// <summary>Every block and deco piece of it has been on.</summary>
    public bool Whole => Plan == null;

    /// <summary>Nothing of it is left to do.</summary>
    public bool Over => Whole && (!Stocked || Loading is null or { Done: true });

    /// <summary>It was finished: kept only to say what was left out of its cargo.</summary>
    public bool Done;

    /// <param name="text">A player's blueprint as its file has it (written out here, for one that comes from no file).</param>
    public HalfBuilt(Structure plan, IReadOnlyList<CargoLot> cargo = null, bool stocked = true, string stock = null, string text = null)
    {
        (Name, Blocks, Plan, Stocked, Stock) = (plan.Name, plan.BlockCount, plan, stocked, stock);
        if (stock == null)
        {
            text ??= Blueprint.Save(plan);
            _packed = Task.Run(() => Pack(text));
        }
        Loading = cargo is { Count: > 0 } ? new CargoLoading(cargo) : null;
    }

    // ---- What is missing ---------------------------------------------------------------------------

    /// <summary>Its plan's blocks, outward from the core through shared faces.</summary>
    List<(Int3 Cell, Block Block)> _order;
    (Structure Of, int Version, List<(Int3 Cell, Block Block)> Left) _missing;

    /// <summary>
    /// Its plan's blocks not on a structure (all of them, for null), outward from the core. One standing in the cells of something set there since is
    /// that owner's place: it isn't missing, whichever of its cells it is, nor is a force field with anything in its sheet.
    /// </summary>
    public IReadOnlyList<(Int3 Cell, Block Block)> Missing(Structure s)
    {
        if (Whole) return Array.Empty<(Int3, Block)>();
        if (_missing.Left != null && _missing.Of == s && (s == null || _missing.Version == s.Version)) return _missing.Left;
        _order ??= Order();
        _missing = (s, s?.Version ?? 0, s == null ? _order : _order.Where(b => Free(s, b.Cell, b.Block)).ToList());
        return _missing.Left;
    }

    /// <summary>A block of it that wasn't on when last looked: while that one is still missing, nothing else need be asked.</summary>
    (Int3 Cell, Block Block)? _out;

    /// <summary>Something of its hull is missing: asked at every edit to its craft, so a big plan is gone through again only once the block it last found missing is on.</summary>
    bool Short(Structure s)
    {
        if (Whole) return false;
        if (_out is { } b && Free(s, b.Cell, b.Block)) return true;
        var left = Missing(s);
        _out = left.Count > 0 ? left[^1] : null; // (the last to go on)
        return left.Count > 0;
    }

    bool Free(Structure s, Int3 at, in Block b) =>
        Plan.FieldAt(at) is { } field ? field.Cells().All(c => !s.Has(c) && s.FieldAt(c) == null) : Plan.CellsOf(at, b).All(c => !s.Has(c));

    List<(Int3, Block)> Order()
    {
        var order = new List<(Int3, Block)>();
        var seen = new HashSet<Int3> { Plan.Core.Value };
        var queue = new Queue<Int3>(seen);
        while (queue.TryDequeue(out Int3 p))
        {
            Block b = Plan.Get(p);
            // The walk goes through every cell, but a block spanning several goes on whole from its anchor: placed alone,
            // its fillers were orphans in the way of it (the Skiff's chair never went on).
            if (!b.IsFiller) order.Add((p, b));
            foreach (Dir d in Dirs.All)
                if (p + d.Vec() is var q && Plan.Has(q) && seen.Add(q)) queue.Enqueue(q);
        }
        foreach (var (p, b) in Plan.Blocks())
            if (!seen.Contains(p)) order.Add((p, b));
        return order;
    }

    /// <summary>
    /// Its plan's deco pieces not on a craft, whatever paint one that is there wears now. With its blocks all on, only those that fit where they
    /// go: something else standing there is its owner's.
    /// </summary>
    public List<DecoRecord> MissingDecos(Vessel v)
    {
        if (Whole || Plan.Decos.Count == 0) return new();
        static (string, Int3, Dir, int) Key(DecoRecord d) => (d.Piece, d.At, d.On, d.Turns);
        var there = v.Structure.Decos.Select(Key).ToHashSet();
        bool blocks = Short(v.Structure);
        return Plan.Decos.Where(d => !there.Contains(Key(d)) && (blocks || v.Takes(d))).ToList();
    }

    /// <summary>What is missing, as a structure of its own (drawn as its ghost, and priced).</summary>
    public Structure Rest(Structure s)
    {
        Structure rest = Like(Plan);
        foreach (var (cell, block) in Missing(s)) rest.Set(cell, block);
        rest.Fields.AddRange(Plan.Fields.Where(f => rest.Has(f.Corner(0))).Select(f => f.Fresh()));
        return rest;
    }

    /// <summary>The items its hull still takes.</summary>
    public Bill Owed(ItemCatalogue items, Vessel v)
    {
        if (Whole) return new Bill();
        var bill = new Bill();
        foreach (var (at, b) in Missing(v.Structure))
            if (Plan.FieldAt(at) is not { } field) bill.Add(BuildingBridge.ItemsOf(items, Plan, b));
            else if (field.Corner(0) == at) bill.Add(BuildingBridge.FieldItems(Plan, field)); // (its emitters come with it, all four or none)
        if (MissingDecos(v).Count is > 0 and int decos) bill.Add(items.Item(DecoCatalogue.UniversalItem).Id, decos);
        return bill;
    }

    /// <summary>With nothing of its hull missing now, it has stood whole: what is taken off or shot off after this is its owner's to see to.</summary>
    public void Judge(Vessel v)
    {
        if (Whole || Short(v.Structure) || MissingDecos(v).Count > 0) return;
        (Plan, _order, _packed, _missing, _out) = (null, null, null, default, null);
    }

    // ---- Its paints --------------------------------------------------------------------------------

    /// <summary>An empty structure with a plan's mode, gravity and paints (so its blocks' paint slots mean the same).</summary>
    public static Structure Like(Structure plan)
    {
        var s = new Structure(plan.Catalogue) { Name = plan.Name, Mode = plan.Mode, GravityOn = plan.GravityOn, Bar = (string[])plan.Bar?.Clone() };
        for (int i = 1; i < plan.Palette.Count; i++) s.Palette.Intern(plan.Palette[(ushort)i], plan.Palette.NameOf((ushort)i));
        return s;
    }

    /// <summary>A structure as it stands now, to be pictured while the one it is of goes on changing: its blocks as they look (their wear, lights and covering), nobody's and holding nothing.</summary>
    public static Structure Copy(Structure of)
    {
        Structure s = Like(of);
        foreach (var (p, b) in of.Blocks())
        {
            s.Set(p, b);
            s.SetRecord(p, of.RecordAt(p).Settings);
        }
        return s;
    }

    /// <summary>Its paint on a structure's own palette: one written down and read back has only the paints it wore then, in slots of its own.</summary>
    FacePaint On(Structure s, FacePaint paint)
    {
        foreach (Dir d in Dirs.All)
            if (paint[d] is var slot and not 0) paint[d] = s.Palette.Intern(Plan.Palette[slot], Plan.Palette.NameOf(slot));
        return paint;
    }

    public Block On(Structure s, Block block)
    {
        block.Paint = On(s, block.Paint);
        return block;
    }

    public DecoRecord On(Structure s, DecoRecord deco)
    {
        deco = deco.Copy();
        deco.Paint = On(s, deco.Paint);
        return deco;
    }

    // ---- Its record --------------------------------------------------------------------------------

    /// <summary>A player's plan as its craft's record keeps it, packed on a worker as it is picked: a big ship's takes longer than a frame, and the first record may be of the tick it crosses to space.</summary>
    Task<string> _packed;

    /// <summary>
    /// As its craft's record keeps it. While its hull isn't whole that says what it is built from: one of the game's own by its file, which goes on from
    /// that file as it is then (what stands stays, and is never billed again); a player's as its plan, packed, for their file may be changed or gone by then.
    /// </summary>
    public ZoneLedger.Building Kept() =>
        new(Name, Blocks, Whole ? null : Stock, Whole || Stock != null ? null : _packed.Result, Stocked, new[] { StoodAt.X, StoodAt.Y, StoodAt.Z }, Loading?.Kept());

    /// <summary>Taken up again from its craft's record (any thread). Null, said, if its plan won't load.</summary>
    public static HalfBuilt From(ZoneLedger.Building kept, GameData data)
    {
        if (kept == null) return null;
        Structure plan = null;
        if ((kept.Plan ?? kept.Stock) != null)
        {
            var errors = new List<string> { $"the game has no {kept.Stock} any more" };
            if (kept.Plan != null) plan = Blueprint.LoadKept(Unpack(kept.Plan), data.Catalogue, out errors);
            else if (File.Exists(GameData.Own("data/blueprints/" + kept.Stock))) (plan, errors) = (data.Blueprint(kept.Stock), new());
            if (plan == null || errors.Count > 0)
            {
                GD.PrintErr($"fold: the half-built {kept.Name}'s blueprint didn't come back: {string.Join("; ", errors)}");
                return null;
            }
        }
        return new HalfBuilt(kept, plan, data.Items);
    }

    static string Pack(string text)
    {
        using var into = new MemoryStream();
        using (var z = new ZLibStream(into, CompressionLevel.SmallestSize)) z.Write(Encoding.UTF8.GetBytes(text));
        return Convert.ToBase64String(into.ToArray());
    }

    static string Unpack(string packed)
    {
        using var z = new StreamReader(new ZLibStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress), Encoding.UTF8);
        return z.ReadToEnd();
    }

    HalfBuilt(ZoneLedger.Building kept, Structure plan, ItemCatalogue items)
    {
        (Name, Blocks, Stock, Plan, Stocked, StoodAt) = (kept.Name, kept.Blocks, kept.Stock, plan, kept.Stocked, new Vector3(kept.StoodAt[0], kept.StoodAt[1], kept.StoodAt[2]));
        if (kept.Plan != null) _packed = Task.FromResult(kept.Plan);
        Loading = kept.Cargo == null ? null : new CargoLoading(kept.Cargo, items);
        Done = Over;
    }
}
