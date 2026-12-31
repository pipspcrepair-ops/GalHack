using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;

namespace GalHack.Structures;

/// <summary>
/// What a core is set to run as: anchored (Base), riding its hover plates near the ground (Hover)
/// or flying on its thrusters (Flight). Every structure has all three; what a mode lacks is only a
/// warning. Every block works in every mode; only what the blocks do changes.
/// </summary>
public enum CoreMode { Base, Hover, Flight }

public static class CoreModes
{
    /// <summary>A mode by name, old data's included: "capital" and "vessel" were the two flying modes and read as Flight.</summary>
    public static bool TryParse(string name, out CoreMode mode)
    {
        switch (name?.ToLowerInvariant())
        {
            case "base": mode = CoreMode.Base; return true;
            case "hover": mode = CoreMode.Hover; return true;
            case "flight" or "capital" or "vessel": mode = CoreMode.Flight; return true;
            default: mode = CoreMode.Flight; return false;
        }
    }
}

[Flags]
public enum BlockFlags : byte
{
    None = 0,
    /// <summary>A door that stands open, or a cryopod with its lid open.</summary>
    Open = 1,
    /// <summary>A light (or other component) switched off.</summary>
    Off = 2,
    /// <summary>A device in its other mode (a mining laser repairing, a cryopod dead): parts shown in one mode only follow it.</summary>
    Alt = 4,
    /// <summary>A device broken (<see cref="Structure.Break"/>): it does nothing and draws nothing until it is repaired to full.</summary>
    Broken = 8,
    /// <summary>A window's frame (<see cref="Block.Frame"/>), in two bits: neither is the default.</summary>
    FrameSlim = 16, FrameSplayed = 32,
}

/// <summary>The frame round a window, a style its glass blocks carry (owner, 22 Dec: "Keep them all as styles with rounded as default").</summary>
public enum WindowFrame : byte { Rounded, Slim, Splayed }

/// <summary>
/// A block's own record, kept by its structure at the block's anchor (<see cref="Structure.RecordAt"/>): what is that block's alone
/// and goes with it wherever the block goes (cut away with its section, kept in its structure's record and put back), never worked
/// out from where it stands. A block that is taken down, destroyed or replaced takes its record with it, and what it held is let go
/// (<see cref="Structure.Dropped"/>); one rewritten in place (switched, painted) keeps it; a block placed new has none until it is
/// given one. Two parts:
/// <list type="bullet">
/// <item>its identity, the live block's only, never copied: its ID (a cryopod's, which its sleepers' respawn choices hold), 0 until it
/// is given one; whose it is (<see cref="Owner"/>: a personal locker's sleeper, 0 nobody's); and what it holds (<see cref="Held"/>: a
/// container's share of its structure's shared storage, a fridge's of its cold store, or a locker's own contents outside both, by item id, with their ages when it
/// can say them (<see cref="IAged"/>); the game keeps its live storage behind it, the blueprint text writes it as id:count pairs), null for nothing;</item>
/// <item>its settings (<see cref="Settings"/>), which go wherever the block's look goes, a design, a copy and a blueprint's text too:
/// a light's colour and animation (<see cref="Light"/>), null for its block's own glow, steady; a shield generator's bubble shape
/// (<see cref="Shield"/>), null for a sphere.</item>
/// <item>while it is broken (<see cref="Structure.Break"/>), how: the draw made as it broke, and the charge locked in it.</item>
/// </list>
/// </summary>
public readonly record struct BlockRecord(ulong Id = 0, ulong Owner = 0, IEnumerable<KeyValuePair<string, int>> Held = null, LightSettings? Light = null, Breakage? Broke = null, ShieldShape? Shield = null, Linings Lined = default)
{
    /// <summary>Its settings alone, its identity left behind: what a design, a copy or a blueprint carries of the block.</summary>
    public BlockRecord Settings => new(Light: Light, Shield: Shield, Lined: Lined);
}

/// <summary>
/// The shape of a shield generator's bubble (owner, 21 Dec: "I think we should have options. To make it a bubble or an oval, and we can
/// change the orientation of the oval"): a sphere, or an oval whose long axis lies along one of its structure's three axes. A new
/// generator's is a sphere.
/// </summary>
public enum ShieldShape { Sphere, OvalX, OvalY, OvalZ }

public static class ShieldShapes
{
    public static readonly ShieldShape[] All = { ShieldShape.Sphere, ShieldShape.OvalZ, ShieldShape.OvalX, ShieldShape.OvalY };

    /// <summary>As a blueprint writes it.</summary>
    public static string Text(ShieldShape s) => s switch { ShieldShape.OvalX => "oval-x", ShieldShape.OvalY => "oval-y", ShieldShape.OvalZ => "oval-z", _ => "sphere" };

    public static bool TryParse(string text, out ShieldShape shape)
    {
        foreach (ShieldShape s in All)
            if (Text(s) == text) { shape = s; return true; }
        shape = ShieldShape.Sphere;
        return false;
    }

    /// <summary>As the core panel says it: along a structure's own axes (its front is -z, its up +y).</summary>
    public static string Name(ShieldShape s) => s switch { ShieldShape.OvalX => "OVAL, SIDE TO SIDE", ShieldShape.OvalY => "OVAL, UP AND DOWN", ShieldShape.OvalZ => "OVAL, FORE AND AFT", _ => "SPHERE" };

    /// <summary>Its three half lengths, metres: the reach each way for a sphere; for an oval the reach along its long axis and so much of it across.</summary>
    public static System.Numerics.Vector3 Half(ShieldShape s, float reach, float across) => s switch
    {
        ShieldShape.OvalX => new(reach, reach * across, reach * across),
        ShieldShape.OvalY => new(reach * across, reach, reach * across),
        ShieldShape.OvalZ => new(reach * across, reach * across, reach),
        _ => new(reach, reach, reach),
    };
}

/// <summary>
/// What a block holds as a blueprint's text gives it (<see cref="BlockRecord.Held"/>): counts by item id, each with its age
/// (<see cref="IAged"/>, F36), so a fridge's food comes back as old as it went.
/// </summary>
public sealed class HeldItems : Dictionary<string, int>, IAged
{
    readonly Dictionary<string, double> _spent = new(StringComparer.Ordinal);

    public HeldItems() : base(StringComparer.Ordinal) { }

    /// <summary>Units of an item that have spent this much of their shelf life, its age becoming the mean of what was and what came.</summary>
    public void Add(string id, int count, double spent)
    {
        int was = TryGetValue(id, out int had) ? had : 0, n = was + count;
        this[id] = n;
        double mean = (SpentOf(id) * was + spent * count) / n;
        if (mean > 0) _spent[id] = mean;
    }

    public double SpentOf(string id) => _spent.TryGetValue(id, out double s) ? s : 0;
}

/// <summary>
/// What a broken device keeps of its breaking: <see cref="Lot"/>, drawn once as it broke (0 to <see cref="Lots"/> - 1, so one of up to six
/// kinds comes of it evenly), which says which rare part it kept; and the charge locked in it, MJ (a capacitor's), null until its bank has let it go.
/// </summary>
public readonly record struct Breakage(byte Lot, double? Charge = null)
{
    public const int Lots = 60;
}

/// <summary>One placed block. A small struct so a chunk is a flat array the mesher can scan quickly.</summary>
public struct Block
{
    /// <summary>Index into <see cref="Catalogue.Types"/>; 0 means the cell is empty.</summary>
    public ushort Type;
    /// <summary>Armour: its index into <see cref="Catalogue.Shapes"/>. A component: its style (<see cref="BlockType.Styles"/>, 0 for A).</summary>
    public byte Shape;
    /// <summary>One of the 24 <see cref="Orientations"/>.</summary>
    public byte Rot;
    public BlockFlags Flags;
    /// <summary>
    /// A filler's offset to its block's anchor, in cells (see <see cref="Footprint"/>). Zero on
    /// an anchor and on every one-cell block.
    /// </summary>
    public sbyte Ox, Oy, Oz;
    public float Hp;
    public FacePaint Paint;

    public readonly bool IsEmpty => Type == 0;
    public readonly bool Open => (Flags & BlockFlags.Open) != 0;
    public readonly bool Off => (Flags & BlockFlags.Off) != 0;
    public readonly bool Alt => (Flags & BlockFlags.Alt) != 0;
    public readonly bool Broken => (Flags & BlockFlags.Broken) != 0;

    /// <summary>A window block's frame style; a block that names none, as every one built before there were styles, has the default.</summary>
    public WindowFrame Frame
    {
        readonly get => (Flags & BlockFlags.FrameSlim) != 0 ? WindowFrame.Slim : (Flags & BlockFlags.FrameSplayed) != 0 ? WindowFrame.Splayed : WindowFrame.Rounded;
        set => Flags = Flags & ~(BlockFlags.FrameSlim | BlockFlags.FrameSplayed) | value switch { WindowFrame.Slim => BlockFlags.FrameSlim, WindowFrame.Splayed => BlockFlags.FrameSplayed, _ => BlockFlags.None };
    }

    /// <summary>One cell of a block that spans several, other than its anchor: it only points back.</summary>
    public readonly bool IsFiller => Ox != 0 || Oy != 0 || Oz != 0;

    /// <summary>From this cell to its block's anchor (zero on the anchor).</summary>
    public readonly Int3 ToAnchor => new(Ox, Oy, Oz);

    /// <summary>Same block apart from damage: used to merge runs in blueprints.</summary>
    public readonly bool SameAs(in Block o) =>
        Type == o.Type && Shape == o.Shape && Rot == o.Rot && Flags == o.Flags && Hp == o.Hp && Paint.Equals(o.Paint)
        && Ox == o.Ox && Oy == o.Oy && Oz == o.Oz;
}

/// <summary>16×16×16 cells. Structures store blocks in chunks so meshing and rebuilding stay local.</summary>
public sealed class Chunk
{
    public const int Bits = 4, Size = 1 << Bits, Mask = Size - 1, Volume = Size * Size * Size;
    public readonly Block[] Cells = new Block[Volume];
    public int Count;

    public static int Index(int x, int y, int z) => (x & Mask) | ((y & Mask) << Bits) | ((z & Mask) << (2 * Bits));

    /// <summary>Where a cell of it is, by its index, from its first cell.</summary>
    public static Int3 At(int i) => new(i & Mask, (i >> Bits) & Mask, i >> (2 * Bits));

    /// <summary>The occupied cells, by index, in order.</summary>
    public ushort[] Filled => _filled ??= Fill();
    ushort[] _filled;

    ushort[] Fill()
    {
        var filled = new ushort[Count];
        for (int i = 0, n = 0; n < filled.Length; i++)
            if (!Cells[i].IsEmpty) filled[n++] = (ushort)i;
        return filled;
    }

    object[] _counts = Array.Empty<object>();

    /// <summary>
    /// What these cells alone come to (their mass, the faces they seal), counted once and kept until one of them changes: a whole
    /// structure's answer is its chunks' put together, so a block changed costs its own chunk's count, however big the structure.
    /// One count a type; a block's hit points are no part of any (<see cref="Structure.SetHp"/> changes none).
    /// </summary>
    public T Counted<T, TFrom>(TFrom from, Func<Chunk, TFrom, T> count) where T : class
    {
        foreach (object o in _counts) if (o is T known) return known;
        T made = count(this, from);
        _counts = _counts.Append(made).ToArray();
        return made;
    }

    /// <summary>A cell of it changed: nothing counted from them holds.</summary>
    internal void Changed()
    {
        _filled = null;
        _counts = Array.Empty<object>();
    }
}

/// <summary>One cell of a structure changed: what stood there and what stands there now, either empty. Plain data, all an edit comes down to.</summary>
public readonly record struct CellChange(Int3 Cell, Block Was, Block Now);

/// <summary>
/// A structure's edits, cell by cell in the order made, whatever made them (the tool, a weapon, a storm, a piece cut loose): what is
/// too slow to work out afresh after each is brought up to date from these. Each reader keeps its own place in it. Only so many are
/// kept; a reader further behind than that works it out afresh.
/// </summary>
public sealed class ChangeRecord
{
    const int Most = 4096;
    readonly List<CellChange> _kept = new();
    long _first;
    bool _read;

    /// <summary>The place after the last change: where a reader that has just counted afresh goes on from.</summary>
    public long End => _first + _kept.Count;

    internal void Add(in CellChange change)
    {
        if (!_read) { _first++; return; } // (no reader yet: nothing to keep it for)
        if (_kept.Count == Most) { _kept.RemoveRange(0, Most / 2); _first += Most / 2; }
        _kept.Add(change);
    }

    /// <summary>The changes since a reader's place, which moves to the end; null if they are no longer all kept (it has never read, or is too far behind).</summary>
    public List<CellChange> Since(ref long? place)
    {
        _read = true;
        List<CellChange> since = place is long p && p >= _first ? _kept.GetRange((int)(p - _first), (int)(End - p)) : null;
        place = End;
        return since;
    }
}

/// <summary>
/// The canonical structure model: a grid of blocks with one core. Ships, bases, POIs and wrecks
/// are all structures. It has no engine dependencies; the presentation layer watches
/// <see cref="DirtyChunks"/> and <see cref="Version"/> and redraws what changed.
///
/// Coordinates are cells. Cell (0, 0, 0) is centred on the structure's origin; +Y is up and -Z
/// is forward, matching Godot.
/// </summary>
public sealed partial class Structure
{
    public Catalogue Catalogue { get; }
    public GridDef Grid => Catalogue.Grid;
    public string Name = "Structure";

    /// <summary>
    /// Its core's claim (ARCHITECTURE.md 6, Wreck): whoever placed the core (<see cref="SetCore"/>), none once the core is gone, and
    /// none with no core (a wreck, a severed piece). A core written as a design's block (<see cref="Set"/>) is nobody's.
    /// </summary>
    public Claim Claim { get; private set; }

    /// <summary>The core's mode.</summary>
    public CoreMode Mode = CoreMode.Flight;

    /// <summary>The core's artificial gravity switch. It also needs power to work (see <see cref="StructureStats"/>).</summary>
    public bool GravityOn = true;

    /// <summary>What the things in its shared storage weigh, each item by its own mass, tonnes.</summary>
    public double CargoMass;

    /// <summary>What each block that holds things of its own (a locker, a fridge) holds, tonnes, by its anchor: beside <see cref="CargoMass"/>, never in it.</summary>
    public readonly Dictionary<Int3, double> HeldMass = new();

    /// <summary>All it carries, tonnes: its shared storage's and what its lockers and fridges hold.</summary>
    public double CarriedMass
    {
        get
        {
            double all = CargoMass;
            foreach (double held in HeldMass.Values) all += held;
            return all;
        }
    }

    /// <summary>
    /// The pilot's arrangement of the structure's toolbar, a function's key per slot (null for an empty slot), or null
    /// for the default arrangement. Kept with the structure and carried by its blueprint; the game says what the keys mean.
    /// </summary>
    public string[] Bar;

    /// <summary>The structure's systems switched off, by name (its toolbar's toggles): the game and its power model read them.</summary>
    public readonly SortedSet<string> SystemsOff = new(StringComparer.Ordinal);

    public PaintPalette Palette { get; } = new();

    /// <summary>Its force fields, each spanning the cells between its four emitter blocks.</summary>
    public readonly List<ForceField> Fields = new();

    /// <summary>The placed field with a corner in this cell, or null.</summary>
    public ForceField FieldAt(Int3 cell)
    {
        foreach (ForceField f in Fields)
            for (int i = 0; i < 4; i++)
                if (f.Corner(i) == cell) return f;
        return null;
    }

    /// <summary>Its open doors hold the air (a field across each, while it is powered): the rooms read this.</summary>
    public bool DoorFields;

    readonly Dictionary<Int3, Spooling> _spools = new();

    /// <summary>The spin of the part anchored here whose pieces spin up and down (<see cref="Spool"/>), made at rest on first asking; null if it has none.</summary>
    public Spooling SpoolAt(Int3 anchor)
    {
        if (_spools.TryGetValue(anchor, out Spooling sp)) return sp;
        if (!TryGet(anchor, out Block b) || Spooling.Of(LookOf(b)) is not Spool spool) return null;
        return _spools[anchor] = new Spooling(spool);
    }

    /// <summary>Holds or lets go the spin input of the part anchored here (off until set): its pieces spin up, or down to still.</summary>
    public void SpinInput(Int3 anchor, bool held)
    {
        if (SpoolAt(anchor) is Spooling sp) sp.Input = held;
    }

    readonly Dictionary<Int3, (float Yaw, float Pitch)> _aims = new();

    /// <summary>
    /// The aim of the part anchored here that aims (a turret's head and barrels, <see cref="Aiming"/>): its yaw from its zero bearing
    /// and its pitch from level, radians; level on its zero bearing until aimed, and its barrels parked at their least while it is
    /// switched off. Null for a part that doesn't aim.
    /// </summary>
    public (float Yaw, float Pitch)? AimOf(Int3 anchor)
    {
        if (!TryGet(anchor, out Block b) || Aiming.Of(LookOf(b)) is not Aiming aim) return null;
        var (yaw, pitch) = _aims.GetValueOrDefault(anchor);
        return (yaw, b.Off ? aim.Least : Math.Clamp(pitch, aim.Least, aim.Most));
    }

    /// <summary>
    /// Aims the part anchored here, its pitch held to its range; refused (false) where its line would meet its own structure (<see cref="Arcs"/>).
    /// One whose line meets it already (mounted facing it, or blocks set down before it since) may turn on through such aims till it is clear of them.
    /// </summary>
    public bool Aim(Int3 anchor, float yaw, float pitch)
    {
        if (!TryGet(anchor, out Block b) || Aiming.Of(LookOf(b)) is not Aiming aim) return false;
        yaw = MathF.IEEERemainder(yaw, MathF.Tau);
        pitch = Math.Clamp(pitch, aim.Least, aim.Most);
        if (!Arcs.Clear(this, anchor, yaw, pitch) && AimOf(anchor) is var (y, p) && Arcs.Clear(this, anchor, y, p)) return false;
        _aims[anchor] = (yaw, pitch);
        return true;
    }

    /// <summary>Runs every part's spin up or down; a part no longer there is forgotten.</summary>
    public void TickSpools(float dt)
    {
        List<Int3> gone = null;
        foreach (var (anchor, sp) in _spools)
            if (TryGet(anchor, out Block b) && Spooling.Of(LookOf(b)) == sp.Spool) sp.Tick(dt);
            else (gone ??= new()).Add(anchor);
        if (gone != null) foreach (Int3 a in gone) _spools.Remove(a);
    }

    /// <summary>
    /// The cells held fields stand in, each one's sheet and its emitters' brackets: while a field holds (up and powered) they
    /// seal and cover like a wall (owner, 12 Dec); down or unpowered, none of them does. The rooms and the sky read this.
    /// One whose emitters don't all stand holds nothing from that moment: its corners cut away, its sheet would lie outside what is left.
    /// </summary>
    public IEnumerable<Int3> HeldCells()
    {
        foreach (ForceField f in Fields)
            if (f.Holding && Hung(f))
                foreach (Int3 c in f.Cells()) yield return c;
    }

    /// <summary>Does an emitter stand in each of a field's four corners?</summary>
    bool Hung(ForceField f)
    {
        for (int i = 0; i < 4; i++)
            if (!TryGet(f.Corner(i), out Block b) || !TypeOf(b).IsFieldEmitter) return false;
        return true;
    }

    /// <summary>A field went up or down, or the door fields switched: what the air does changed, no block did.</summary>
    public void AirChanged() => Version++;

    /// <summary>Chunks whose blocks (or whose neighbours' blocks) changed since the presentation last looked.</summary>
    public readonly HashSet<Int3> DirtyChunks = new();

    /// <summary>Bumped on every edit, so derived data (stats, colliders) knows when to recompute. A door's swing is none (<see cref="Openings"/>).</summary>
    public int Version { get; private set; }

    /// <summary>Moves on with every change to its blocks, health, records and doors too, which <see cref="Version"/> lets by: whether anything on it has changed since it was looked at.</summary>
    public int Touched { get; private set; }

    /// <summary>Its block lines as last written (<see cref="Blueprint.Save"/>).</summary>
    internal Blueprint.BlockLines Lines;

    /// <summary>Every cell's change, in order.</summary>
    public readonly ChangeRecord Changes = new();

    /// <summary>Where its changes were last looked through for pieces cut loose (<see cref="Connectivity.SplitOff"/>): up to there it holds together.</summary>
    internal long? Whole;

    /// <summary>
    /// Moves on whenever an opening does: a door swung, and every edit. What reads openings (the rooms and their air, the world's
    /// light) is worked out again by this; all else by <see cref="Version"/>, which a swing leaves alone.
    /// </summary>
    public int Openings => Version + _swings;
    int _swings;

    /// <summary>
    /// Moves on whenever how it flies may have changed: with every edit, and as its core's mode is switched (<see cref="Building.SetCoreMode"/>), which changes none of its blocks. All that
    /// comes of its blocks alone (its rooms, its power, its lamps) goes by <see cref="Version"/>, which a switch leaves alone.
    /// </summary>
    public int Handling => Version + _switches;
    int _switches;

    /// <summary>Its core's mode was switched.</summary>
    internal void Switched()
    {
        _switches++;
        Touched++; // (a wreck set to fly is not as its plan made it)
    }

    /// <summary>Doors swung since their collision last followed them, by anchor.</summary>
    public readonly HashSet<Int3> Swung = new();

    /// <summary>
    /// A door opened or shut, its anchor rewritten with nothing but <see cref="Block.Open"/> changed: no edit. Nothing is built,
    /// taken down or drawn otherwise, so its chunk and <see cref="Version"/> stand; only what reads openings moves on. Every way a
    /// door is toggled writes its block, so every one comes here.
    /// </summary>
    bool Swing(Int3 p, in Block block)
    {
        if (!TryGet(p, out Block was) || was.IsFiller || was.Open == block.Open || !Catalogue.Types[was.Type].IsDoor) return false;
        was.Flags ^= BlockFlags.Open;
        if (!was.SameAs(block)) return false;
        foreach (Int3 cell in CellsOf(p, block))
            if (_chunks.TryGetValue(ChunkOf(cell), out Chunk chunk))
            {
                chunk.Cells[Chunk.Index(cell.X, cell.Y, cell.Z)].Flags ^= BlockFlags.Open;
                chunk.Changed(); // (what its cells seal)
            }
        _swings++;
        if (!_shutting.Contains(p)) DoorWays++; // (one on its way shut let no light through already)
        Touched++; // (a wreck whose door was forced is not as its plan made it)
        Swung.Add(p);
        return true;
    }

    readonly Dictionary<Int3, (float Was, float Now)> _ajar = new();

    /// <summary>How far open a door's leaf stands, 0 shut to 1 drawn right back: as it was set while it moves, else as the door stands. Between ticks, the share <paramref name="between"/> of the way from the last one's.</summary>
    public float AjarAt(Int3 anchor, float between = 1f) =>
        _ajar.TryGetValue(anchor, out var a) ? a.Was + (a.Now - a.Was) * between : TryGet(anchor, out Block b) && b.Open ? 1f : 0f;

    /// <summary>Sets how far open a moving door's leaf stands, and stood a tick before; null, it has stopped and stands as its door does.</summary>
    public void SetAjar(Int3 anchor, (float Was, float Now)? at)
    {
        if (at is { } a) _ajar[anchor] = a;
        else _ajar.Remove(anchor);
    }

    readonly Dictionary<Int3, (LegStand Was, LegStand Now)> _legs = new();

    /// <summary>How a gear block's leg stands, folded unless it was set; between ticks, the share <paramref name="between"/> of the way from the last to this.</summary>
    public LegStand LegAt(Int3 anchor, float between = 1f) => _legs.TryGetValue(anchor, out var a) ? LegStand.Between(a.Was, a.Now, between) : LegStand.Folded;

    /// <summary>
    /// Sets how a gear block's leg stands, and stood a tick before; null, it is folded. It is drawn by this and nothing else goes by it: no edit, nothing is built,
    /// drawn or met otherwise, and no save has it (its landing gear works it out again).
    /// </summary>
    public void SetLeg(Int3 anchor, (LegStand Was, LegStand Now)? at)
    {
        if (at is { } a) _legs[anchor] = a;
        else _legs.Remove(anchor);
    }

    readonly HashSet<Int3> _shutting = new();

    /// <summary>The open doors whose leaves are on their way shut, by anchor: light reads them as shut already, so it has gone by the time they meet.</summary>
    public IReadOnlyCollection<Int3> Shutting => _shutting;

    /// <summary>Says whether a door's leaves are on their way shut.</summary>
    public void SetShutting(Int3 anchor, bool on)
    {
        if (!(on ? _shutting.Add(anchor) : _shutting.Remove(anchor))) return;
        if (TryGet(anchor, out Block b) && b.Open) DoorWays++;
    }

    /// <summary>
    /// Moves on with every edit, and once for each door that begins or ends letting light through (<see cref="Shutting"/>): as it opens, and as
    /// it starts to shut, not again as its leaves meet. What the light in and round it is worked out from stands as long as this does.
    /// </summary>
    public int LightWays => Version + DoorWays;
    /// <summary>The doors' share of <see cref="LightWays"/>.</summary>
    public int DoorWays { get; private set; }

    /// <summary>Occupied cells. A block that spans several cells counts each of them (<see cref="BlockCount"/> counts it once).</summary>
    public int Count { get; private set; }

    /// <summary>Blocks: one per anchor, however many cells each spans.</summary>
    public int BlockCount => Count - _fillers;

    /// <summary>Blocks aboard that span several cells. While there are none, nothing pays for them.</summary>
    public int MultiCellBlocks { get; private set; }

    int _fillers;
    /// <summary>Cells aboard that can be seen through (window blocks).</summary>
    int _panes;
    public Int3? Core { get; private set; }
    public bool IsWreck => Core == null;

    readonly Dictionary<Int3, Chunk> _chunks = new();
    int _boundsVersion = -1;
    Int3 _min, _max;

    public Structure(Catalogue catalogue) => Catalogue = catalogue;

    public IReadOnlyDictionary<Int3, Chunk> Chunks => _chunks;

    /// <summary>What is inside it: the one answer, for whoever asks (<see cref="InsideSet"/>).</summary>
    public InsideSet Inside => _inside ??= new(this);
    InsideSet _inside;

    public static Int3 ChunkOf(Int3 p) => new(p.X >> Chunk.Bits, p.Y >> Chunk.Bits, p.Z >> Chunk.Bits);
    public static Int3 ChunkOrigin(Int3 chunk) => chunk * Chunk.Size;

    public bool TryGet(Int3 p, out Block block)
    {
        if (_chunks.TryGetValue(ChunkOf(p), out Chunk chunk))
        {
            block = chunk.Cells[Chunk.Index(p.X, p.Y, p.Z)];
            return !block.IsEmpty;
        }
        block = default;
        return false;
    }

    public Block Get(Int3 p) => TryGet(p, out Block b) ? b : default;
    public bool Has(Int3 p) => TryGet(p, out _);

    /// <summary>The anchor of the block that holds this cell: the cell itself unless it is a filler.</summary>
    public Int3 AnchorOf(Int3 p) => TryGet(p, out Block b) ? p + b.ToAnchor : p;

    /// <summary>The block that holds a cell, read at its anchor (a filler reads as its whole block).</summary>
    public bool TryGetBlock(Int3 p, out Int3 anchor, out Block block)
    {
        if (!TryGet(p, out block)) { anchor = p; return false; }
        anchor = p + block.ToAnchor;
        if (block.IsFiller && !TryGet(anchor, out block)) return false;
        return true;
    }

    /// <summary>Every cell a block at <paramref name="anchor"/> fills, anchor first.</summary>
    public IEnumerable<Int3> CellsOf(Int3 anchor, in Block b) => Footprint.Cells(anchor, Catalogue.Types[b.Type], b.Rot);

    /// <summary>A point given in a block's -0.5..0.5 box (a chair's seat or eye), in the structure's cells.</summary>
    public System.Numerics.Vector3 PointOf(Int3 anchor, in Block b, System.Numerics.Vector3 box) =>
        anchor.ToVector3() + Orientations.Matrix(b.Rot).Apply(Footprint.PartPoint(Catalogue.Types[b.Type], box));

    /// <summary>The middle of a block in cell units: its anchor's centre, or the middle of all its cells.</summary>
    public System.Numerics.Vector3 CentreOf(Int3 anchor, in Block b) =>
        anchor.ToVector3() + Footprint.Centre(Catalogue.Types[b.Type], b.Rot);

    /// <summary>
    /// Writes a block with no rules at all (placement rules live in <see cref="Building"/>). Pass
    /// an empty block to clear it. A block that spans several cells is written whole from its
    /// anchor, fillers and all; clearing (or overwriting) any of its cells clears all of them.
    /// </summary>
    public void Set(Int3 p, Block block)
    {
        if (Swing(p, block)) return;
        // A block rewritten in place (switched, painted) keeps its aim and its record; any other block's go with it (ClearBlock,
        // SetCell), and a new one starts level, with none.
        bool inPlace = TryGet(p, out Block before) && !before.IsFiller && !block.IsFiller && before.Type == block.Type;
        bool keep = _aims.TryGetValue(p, out var aim) && inPlace;
        bool keepRecord = _records.TryGetValue(p, out BlockRecord record) && inPlace;
        bool multi = !block.IsEmpty && !block.IsFiller && Catalogue.Types[block.Type].Multi;
        // A living fitting that joins (or the one it replaces) re-forms its like neighbours once it is written (Joins).
        List<Int3> joins = null;
        if (TryGetBlock(p, out Int3 was, out Block gone) && Joining(gone)) (joins ??= new()).AddRange(CellsOf(was, gone));
        if (!block.IsEmpty && !block.IsFiller && Joining(block)) (joins ??= new()).AddRange(CellsOf(p, block));
        if (MultiCellBlocks > 0 || _fillers > 0)
        {
            // Whatever block held this cell goes first, whole, unless this rewrites that same block's cell.
            if (TryGet(p, out Block old) && InMulti(old) && !(block.IsFiller && block.Type == old.Type && block.ToAnchor == old.ToAnchor))
                ClearBlock(p + old.ToAnchor);
        }
        if (multi)
            foreach (Int3 cell in CellsOf(p, block))
            {
                if (cell == p) continue;
                if (TryGet(cell, out Block there) && InMulti(there) && cell + there.ToAnchor != p) ClearBlock(cell + there.ToAnchor);
                SetCell(cell, Footprint.Filler(block, p, cell));
            }
        SetCell(p, block);
        if (keep) _aims[p] = aim;
        if (keepRecord)
        {
            _records[p] = record; // rewritten in place: its record, and what it holds, stay with it
            if (record.Held != null) Dropped.RemoveAll(d => d.Anchor == p && ReferenceEquals(d.Record.Held, record.Held));
        }
        if (joins != null) Joins.Reform(this, joins);
    }

    bool Joining(in Block b) => Catalogue.Types[b.Type].Living is { Join: not JoinKind.None };

    /// <summary>Rewrites a block's shape index in every cell it fills, nothing else (a joining fitting's form: <see cref="Joins"/>).</summary>
    internal void Reshape(Int3 anchor, byte shape)
    {
        if (!TryGet(anchor, out Block a)) return;
        foreach (Int3 cell in CellsOf(anchor, a))
            if (TryGet(cell, out Block c) && cell + c.ToAnchor == anchor) { c.Shape = shape; SetCell(cell, c); }
    }

    bool InMulti(in Block b) => b.IsFiller || Catalogue.Types[b.Type].Multi;

    /// <summary>Clears every cell still pointing at <paramref name="anchor"/>: a whole block, or what's left of a broken one.</summary>
    void ClearBlock(Int3 anchor)
    {
        if (!TryGet(anchor, out Block a)) return;
        _aims.Remove(anchor);
        foreach (Int3 cell in CellsOf(anchor, a))
            if (TryGet(cell, out Block f) && f.Type == a.Type && cell + f.ToAnchor == anchor) SetCell(cell, default);
    }

    /// <summary>Writes one cell, nothing else.</summary>
    void SetCell(Int3 p, Block block)
    {
        Int3 c = ChunkOf(p);
        if (!_chunks.TryGetValue(c, out Chunk chunk))
        {
            if (block.IsEmpty) return;
            chunk = new Chunk();
            _chunks[c] = chunk;
        }

        ref Block cell = ref chunk.Cells[Chunk.Index(p.X, p.Y, p.Z)];
        // Its block gone, its record with it; what it held is let go, never lost.
        if (_records.Count > 0 && (block.IsEmpty || block.IsFiller || block.Type != cell.Type) && _records.Remove(p, out BlockRecord gone) && gone.Held != null)
            Dropped.Add((p, gone));
        bool was = !cell.IsEmpty, now = !block.IsEmpty;
        if (was && Core == p) Core = null;
        if (now) // (filled: a hole no more)
        {
            _shattered.Remove(p);
            _inside?.Fill(p);
        }
        if (was && Catalogue.Types[cell.Type].Transparent) _panes--;
        if (now && Catalogue.Types[block.Type].Transparent) _panes++;
        if (was && cell.IsFiller) _fillers--;
        else if (was && Catalogue.Types[cell.Type].Multi) MultiCellBlocks--;
        Changes.Add(new CellChange(p, cell, block));
        cell = block;
        chunk.Changed();
        if (now && block.IsFiller) _fillers++;
        else if (now && Catalogue.Types[block.Type].Multi) MultiCellBlocks++;
        if (now && !block.IsFiller && Catalogue.Types[block.Type].IsCore) Core = p;
        if (Core == null) Claim = Claim.None; // no core, no claim

        if (!was && now) { chunk.Count++; Count++; }
        else if (was && !now)
        {
            chunk.Count--;
            Count--;
            if (chunk.Count == 0) _chunks.Remove(c);
        }
        MarkDirty(p);
    }

    public void Clear(Int3 p) => Set(p, default);

    /// <summary>Seats a core at a cell for a claim (placing it, or replacing it): the one way a structure is claimed.</summary>
    public void SetCore(Int3 p, Block core, Claim claim)
    {
        if (core.IsFiller || core.IsEmpty || !Catalogue.Types[core.Type].IsCore) throw new ArgumentException($"{Name}: a {TypeOf(core).Id} at {p} is no core");
        Set(p, core);
        Claim = claim;
    }

    /// <summary>Its blocks' own records (<see cref="BlockRecord"/>), by anchor: only the blocks that have been given one.</summary>
    readonly Dictionary<Int3, BlockRecord> _records = new();

    /// <summary>The record of the block anchored here: none (default) for a block never given one.</summary>
    public BlockRecord RecordAt(Int3 anchor) => _records.GetValueOrDefault(anchor);

    /// <summary>
    /// The records of blocks taken down, destroyed or replaced that held things of their own (<see cref="BlockRecord.Held"/>), with the
    /// anchor each stood on, until the game lets what they held go (a locker's contents set down as its owner's). A block moved to another
    /// structure takes its record with it (<see cref="Connectivity.Extract"/>), so it is never here.
    /// </summary>
    public readonly List<(Int3 Anchor, BlockRecord Record)> Dropped = new();

    /// <summary>
    /// Gives the block anchored here its record (none, default, drops it). A light's settings are kept on a light only, and none for its
    /// block's own glow, steady; a change to them is redrawn, nothing else is (the rest is the block's own, not its look). False, and
    /// nothing kept, with no block anchored here.
    /// </summary>
    public bool SetRecord(Int3 anchor, BlockRecord record)
    {
        if (!TryGet(anchor, out Block b) || b.IsFiller) return false;
        BlockType t = Catalogue.Types[b.Type];
        if (record.Light is LightSettings l && (!t.IsLight || l == LightSettings.Steady(t.GlowColor))) record = record with { Light = null };
        if (record.Shield is ShieldShape sh && (t.Function != "shield" || sh == ShieldShape.Sphere)) record = record with { Shield = null };
        if (!record.Lined.None) foreach (Dir d in Dirs.All) if (record.Lined[d].Kind is not LiningKind.None and var kind && !TakesLining(b, d, kind)) record = record with { Lined = record.Lined.With(d, default) };
        BlockRecord was = RecordAt(anchor);
        _lined |= !record.Lined.None;
        if (record == default) _records.Remove(anchor);
        else _records[anchor] = record;
        if (record != was) Touched++;
        if (record.Light != was.Light || record.Shield != was.Shield || record.Lined != was.Lined) MarkDirty(anchor); // (a bubble's shape: its power sees the build changed)
        return true;
    }

    /// <summary>A light block's colour and animation, from its record: what was set, else its type's glow colour, steady.</summary>
    public LightSettings LightAt(Int3 p) =>
        RecordAt(p).Light ?? (TryGet(p, out Block b) ? LightSettings.Steady(Catalogue.Types[b.Type].GlowColor) : LightSettings.Steady(0xffffff));

    /// <summary>Sets a light block's colour and animation, in its record. False if the cell is not a light.</summary>
    public bool SetLight(Int3 p, LightSettings settings)
    {
        if (!TryGet(p, out Block b) || b.IsFiller || !Catalogue.Types[b.Type].IsLight) return false;
        SetRecord(p, RecordAt(p) with { Light = settings });
        return true;
    }

    /// <summary>
    /// Changes only a block's hit points: damage that doesn't destroy it, or a repair. Nothing
    /// about its shape changes, so only its own chunk redraws (a neighbour across a chunk edge only where a wall's covering
    /// comes or goes) and <see cref="Version"/> stands still: stats, rooms and colliders stay valid. A device brought down to a
    /// quarter breaks, and a broken one brought to full works again (<see cref="Break"/>): a change like any other.
    /// </summary>
    public void SetHp(Int3 p, float hp)
    {
        if (_fillers > 0) p = AnchorOf(p);
        Int3 c = ChunkOf(p);
        if (!_chunks.TryGetValue(c, out Chunk chunk)) return;
        ref Block cell = ref chunk.Cells[Chunk.Index(p.X, p.Y, p.Z)];
        if (cell.IsEmpty) return;
        if (cell.Broken && hp >= MaxHp(cell) - 0.01f)
        {
            Mark(p, cell, hp, broken: false);
            return;
        }
        if (hp < cell.Hp && !cell.Broken && hp <= MaxHp(cell) * BrokenAt && Catalogue.Types[cell.Type].Breaks)
        {
            Break(p, hp);
            return;
        }
        // A covered wall dented so far that its covering goes, or mended so that it is back, turns the edges of the sheets beside it.
        bool uncovers = _lined && Damage.Bucket(cell.Hp, MaxHp(cell)) >= 2 != Damage.Bucket(hp, MaxHp(cell)) >= 2 && !RecordAt(p).Lined.None;
        cell.Hp = hp;
        Touched++;
        DirtyChunks.Add(c);
        if (uncovers) MarkSheets(p);
    }

    /// <summary>The share of its health a device breaks at.</summary>
    public const float BrokenAt = 0.25f;

    /// <summary>
    /// Breaks a device (<see cref="BlockType.Breaks"/>), leaving it <paramref name="hp"/> hit points, a quarter of its health at most: it does nothing
    /// until it is repaired to full (<see cref="SetHp"/>). The mark is the block's own, with what was drawn as it broke (<see cref="Breakage"/>):
    /// saved with it, and with it when it is cut away.
    /// </summary>
    /// <param name="lot">Its draw, when it is known already (<see cref="LotAt"/>); drawn now when left out.</param>
    public void Break(Int3 p, float hp = float.PositiveInfinity, byte? lot = null)
    {
        if (!TryGetBlock(p, out p, out Block b) || b.Broken || !TypeOf(b).Breaks) return;
        hp = MathF.Min(MathF.Min(b.Hp, hp), MaxHp(b) * BrokenAt);
        hp = MathF.Max(0.1f, MathF.Floor(hp * 10f + 0.01f) / 10f); // as a blueprint writes it, so a load changes nothing it holds
        SetRecord(p, RecordAt(p) with { Broke = new Breakage(lot ?? LotAt(p, hp)) });
        Mark(p, b, hp, broken: true);
    }

    /// <summary>The draw a device breaking here now is given: from where it stands, the health left it and the edits so far, so the same in every sleeper's game.</summary>
    public byte LotAt(Int3 p, float hp) =>
        (byte)(Hash.Of(Hash.Of((ulong)Version, BitConverter.SingleToInt32Bits(hp), Count), p.X, p.Y, p.Z) % Breakage.Lots);

    /// <summary>
    /// Every device aboard broken, as a wreck's are (owner, 16 Dec: "a quarter or less! It doesn't have to be fucking exact"), each left its own share of
    /// the quarter a device breaks at, from <paramref name="seed"/> and where it stands. A pod holding its dead stays as it is.
    /// </summary>
    public void BreakAll(ulong seed)
    {
        foreach (var (p, b) in Devices().ToList())
            if (!(b.Alt && TypeOf(b).IsCryopod)) Break(p, MaxHp(b) * BrokenAt * MathF.Max(0.02f, Hash.Unit(Hash.Of(seed, p.X, p.Y, p.Z))));
    }

    /// <summary>
    /// The one place a device's broken mark is set or cleared, its health with it: an edit (<see cref="Set"/>), as all that is counted from its blocks
    /// goes by it. Mended, how it broke is forgotten, but a charge locked in it, which its bank takes back first.
    /// </summary>
    void Mark(Int3 p, Block b, float hp, bool broken)
    {
        if (!broken && RecordAt(p) is { Broke.Charge: null } record) SetRecord(p, record with { Broke = null });
        b.Hp = hp;
        b.Flags = broken ? b.Flags | BlockFlags.Broken : b.Flags & ~BlockFlags.Broken;
        Set(p, b);
    }

    /// <summary>Hits since the presentation last looked, for sparks and marks. Capped: nobody may be looking.</summary>
    public readonly List<BlockHit> RecentHits = new();

    internal void NoteHit(in BlockHit hit)
    {
        if (RecentHits.Count < MaxRecentHits) RecentHits.Add(hit);
    }

    const int MaxRecentHits = 256;

    /// <summary>Marks the cell's chunk dirty, and neighbouring chunks when it sits on a chunk edge (their culling changes).</summary>
    public void MarkDirty(Int3 p)
    {
        Version++;
        Touched++;
        Int3 c = ChunkOf(p);
        DirtyChunks.Add(c);
        if (_lined) MarkSheets(p);
        // Every cell round it, across its edges and corners too: what a groove shows depends on them (ChunkMesher.Grooves).
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    Int3 at = p + new Int3(x, y, z), n = ChunkOf(at);
                    if (n != c) DirtyChunks.Add(n);
                    // A block spanning several cells is drawn from its anchor's chunk: a change beside any
                    // of its cells can hide or show its faces there.
                    if (_fillers > 0 && at != p && TryGet(at, out Block nb) && nb.IsFiller) DirtyChunks.Add(ChunkOf(at + nb.ToAnchor));
                }
    }

    /// <summary>A covering's sheets turn their edges on what stands two cells off (ChunkMesher.Lining's corners): the chunks they may be in.</summary>
    void MarkSheets(Int3 p)
    {
        for (int i = 0; i < 8; i++) DirtyChunks.Add(ChunkOf(p + new Int3((i & 1) * 4 - 2, (i & 2) * 2 - 2, (i & 4) - 2)));
    }

    /// <summary>
    /// Every block, once, at its anchor: what counting, costing, saving and copying want. A
    /// block spanning several cells is listed at its anchor only (<see cref="Cells"/> lists them all).
    /// </summary>
    public IEnumerable<(Int3 pos, Block block)> Blocks()
    {
        foreach (var (p, b) in Cells())
            if (!b.IsFiller) yield return (p, b);
    }

    /// <summary>Every block that does something, once, at its anchor: all but the armour. What looks for a kind of device walks these, never the hull.</summary>
    public IEnumerable<(Int3 pos, Block block)> Devices()
    {
        foreach (var (c, chunk) in _chunks)
        {
            Int3 origin = ChunkOrigin(c);
            foreach (ushort i in chunk.Counted(this, static (own, s) => new DeviceCells(own.Filled.Where(i => !own.Cells[i].IsFiller && !s.TypeOf(own.Cells[i]).IsArmor).ToArray())).At)
                if (!chunk.Cells[i].IsEmpty) yield return (origin + Chunk.At(i), chunk.Cells[i]);
        }
    }

    /// <summary>Its devices that aren't broken: what looks for one to do its job walks these.</summary>
    public IEnumerable<(Int3 pos, Block block)> Working() => Devices().Where(d => !d.block.Broken);

    /// <summary>Where a chunk's devices are anchored (<see cref="Devices"/>).</summary>
    sealed record DeviceCells(ushort[] At);

    /// <summary>Every occupied cell, fillers included: what space, air and light want.</summary>
    public IEnumerable<(Int3 pos, Block block)> Cells()
    {
        foreach (var (c, chunk) in _chunks)
        {
            Int3 origin = ChunkOrigin(c);
            foreach (ushort i in chunk.Filled)
                if (!chunk.Cells[i].IsEmpty) yield return (origin + Chunk.At(i), chunk.Cells[i]);
        }
    }

    /// <summary>Smallest and largest occupied cell. Only valid while <see cref="Count"/> is above zero.</summary>
    public (Int3 min, Int3 max) Bounds()
    {
        if (_boundsVersion == Version) return (_min, _max);
        _min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        _max = new Int3(int.MinValue, int.MinValue, int.MinValue);
        foreach (var (c, chunk) in _chunks)
        {
            Extent e = chunk.Counted(c, static (chunk, c) =>
            {
                Int3 min = Chunk.At(chunk.Filled[0]), max = min;
                foreach (ushort i in chunk.Filled) (min, max) = (Int3.Min(min, Chunk.At(i)), Int3.Max(max, Chunk.At(i)));
                return new Extent(ChunkOrigin(c) + min, ChunkOrigin(c) + max);
            });
            _min = Int3.Min(_min, e.Min);
            _max = Int3.Max(_max, e.Max);
        }
        _boundsVersion = Version;
        return (_min, _max);
    }

    /// <summary>A chunk's smallest and largest occupied cell.</summary>
    sealed record Extent(Int3 Min, Int3 Max);

    /// <summary>
    /// The height of the lowest occupied cell in each column of its <see cref="Bounds"/>, x running first, then z; int.MaxValue in a column
    /// with none. Only valid while <see cref="Count"/> is above zero. A chunk keeps its own columns until one of its blocks changes.
    /// </summary>
    public int[] Undersides()
    {
        var (min, max) = Bounds();
        int wide = max.X - min.X + 1;
        var low = new int[wide * (max.Z - min.Z + 1)];
        Array.Fill(low, int.MaxValue);
        foreach (var (c, chunk) in _chunks)
        {
            Underside own = chunk.Counted(c, static (chunk, c) => new Underside(chunk.Filled.Select(i => ChunkOrigin(c) + Chunk.At(i))
                .GroupBy(p => (p.X, p.Z)).Select(g => g.MinBy(p => p.Y)).ToArray()));
            foreach (Int3 p in own.Lowest)
            {
                int at = p.X - min.X + (p.Z - min.Z) * wide;
                low[at] = Math.Min(low[at], p.Y);
            }
        }
        return low;
    }

    /// <summary>The lowest occupied cell of each of a chunk's columns.</summary>
    sealed record Underside(Int3[] Lowest);

    // ---- What a block's faces do -----------------------------------------------------------

    public BlockType TypeOf(in Block b) => Catalogue.Types[b.Type];
    public ShapeDef ShapeOf(in Block b) => Catalogue.Shapes[b.Shape];
    /// <summary>A block's look: its type in its style (<see cref="Catalogue.Look"/>).</summary>
    public BlockType LookOf(in Block b) => Catalogue.Look(b);
    public BlockStats StatsOf(in Block b) => Catalogue.StatsFor(b);

    public float MaxHp(in Block b) => Catalogue.MaxHp(b);

    /// <summary>How much of a cell face the block touches, for attaching blocks to each other.</summary>
    public Coverage AttachCoverage(in Block b, Dir world)
    {
        int bit = 1 << (int)world;
        return (Catalogue.FullMask(b) & bit) != 0 ? Coverage.Full
            : (Catalogue.TouchMask(b) & bit) != 0 ? Coverage.Partial : Coverage.None;
    }

    /// <summary>True if the block's face fully and opaquely covers the cell face, so the neighbour's face behind it is hidden.</summary>
    public bool Occludes(in Block b, Dir world) => (Catalogue.OccludeMask(b) & (1 << (int)world)) != 0;

    /// <summary>True if air cannot pass this face of the block. Doors only seal while closed.</summary>
    public bool Seals(in Block b, Dir world) => (Catalogue.SealMask(b) & (1 << (int)world)) != 0;

    /// <summary>True if a character cannot walk through the block's cell.</summary>
    public bool IsSolid(in Block b)
    {
        BlockType t = LookOf(b);
        if (t.IsArmor) return true;
        if (t.IsDoor) return !b.Open;
        return t.Collide != Collide.None;
    }

    /// <summary>
    /// True if a point (structure frame, in cells; cell (0,0,0) is centred on the origin) is inside a block's real shape, as
    /// it collides: an armour block's shape (its parts), a part-colliding block's boxes (<see cref="Solids"/>), a whole cell for the
    /// rest. The air over a half block or a slope, or above a stair's step, is open; of an open door, all but its frame. A point on a face is outside.
    /// </summary>
    public bool SolidAt(System.Numerics.Vector3 local)
    {
        Int3 cell = Int3.Round(local);
        if (!TryGet(cell, out Block b)) return false;
        BlockType t = LookOf(b);
        bool frame = t.IsDoor && b.Open;
        if (!IsSolid(b) && !frame) return false;
        if (t.IsArmor ? ShapeOf(b).IsCube : t.Collide != Collide.Parts && !frame) return true;
        const float Eps = 1e-3f;
        // In the block's own frame (unturned), from its anchor's centre.
        System.Numerics.Vector3 q = Orientations.Matrix(b.Rot).Transposed().Apply(local - (cell + b.ToAnchor).ToVector3());
        if (t.IsArmor) return ShapeOf(b).Contains(q, Eps);
        foreach (SolidBox x in Solids.Of(t, b)) if (x.Holds(q, Eps)) return true;
        return false;
    }

    /// <summary>Two neighbouring blocks are joined if both hold there through their shared face (structural connection: <see cref="Structures.Catalogue.Joins"/>).</summary>
    public bool Joined(Int3 a, Dir d)
    {
        return TryGet(a, out Block ba) && TryGet(a + d.Vec(), out Block bb) && Joined(ba, bb, d);
    }

    /// <summary>The same of two blocks in hand, the second next to the first that way.</summary>
    public bool Joined(in Block ba, in Block bb, Dir d)
    {
        // The cells of one block always hold together.
        if ((ba.IsFiller || bb.IsFiller) && ba.Type == bb.Type && ba.ToAnchor - bb.ToAnchor == d.Vec()) return true;
        return Catalogue.Joins(ba, bb, d);
    }
}
