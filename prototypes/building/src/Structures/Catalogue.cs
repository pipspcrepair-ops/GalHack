using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GalHack.Structures;

public enum DamageType { Kinetic, Explosive, Energy }

public enum BlockKind { Armor, Component }

/// <summary>How a component collides: as a whole cell, as its part boxes, or not at all (ladders, lights).</summary>
public enum Collide { Cell, Parts, None }

/// <summary>How a component part is drawn. Body faces take the block's paint; the rest are fixed.</summary>
public enum PartStyle { Body, Dark, Accent, Glow, Glass }

/// <summary>
/// How a material shows damage, and (the shader reads the same two bits) which surface it has bare
/// or under paint: metal dents and scorches over plates, concrete chips, alien alloy bruises and
/// bleeds light, bare polymer wears like metal, glass cracks and shatters.
/// </summary>
public enum DamageLook { Metal, Concrete, Alien, Polymer, Glass }

/// <summary>Resistance to each damage type, 0 (none) to 1 (immune).</summary>
public readonly record struct Resist(float Kinetic, float Explosive, float Energy)
{
    public float this[DamageType t] => t switch { DamageType.Kinetic => Kinetic, DamageType.Explosive => Explosive, _ => Energy };
}

/// <summary>The one block grid: its cell size and how much a structure's containers may hold.</summary>
public sealed class GridDef
{
    public string Id;
    public float CellSize;
    public double StorageCap;
}

public sealed class Part
{
    public PartStyle Style;
    public List<Polygon> Polygons;
    public Vector3 Min, Max;

    /// <summary>Its faces as drawn, where they differ from the solid it is (<see cref="Polygons"/>: what seals, collides, covers and stops light): a whole box's, its edges crimped (<see cref="Looks.Crimp"/>). Null: the solid's.</summary>
    public List<Polygon> Shown;

    /// <summary>Solid, and closing what it stands in, only while its block is closed: a door's leaf, a cryopod's lid shut. Drawn only then too, but for a door's leaf (<see cref="DrawnOn"/>).</summary>
    public bool ClosedOnly;

    /// <summary>Drawn (and solid) only while its block stands open: a cryopod's lid slid round behind its side.</summary>
    public bool OpenOnly;

    /// <summary>Drawn (and solid) only while its block is switched on, or only while it is off: a turret's barrels run out or parked.</summary>
    public bool OnOnly, OffOnly;

    /// <summary>Drawn only in its block's main mode, or only in its other mode (a mining laser's mode lights).</summary>
    public bool MainOnly, AltOnly;

    /// <summary>Is it there on this block, as the block stands (a door open, a device switched off, in its other mode)?</summary>
    public bool Shows(in Block b) => !(ClosedOnly && b.Open) && !(OpenOnly && !b.Open) && !(OnOnly && b.Off) && !(OffOnly && !b.Off) && !(MainOnly && b.Alt) && !(AltOnly && !b.Alt);

    /// <summary>
    /// Is it drawn on this block as it stands? A door's leaf, or a lid, is shut or open alike: it slides into its frame
    /// (<see cref="MotionKind.Leaf"/>) or round its side (<see cref="MotionKind.Lid"/>) and is never taken away; in its block's mode only
    /// (a cryopod's clear lid working, its frosted one dead), and switched on or off as its block is.
    /// </summary>
    public bool DrawnOn(in Block b) => Motion is { Kind: MotionKind.Leaf or MotionKind.Lid }
        ? !(OnOnly && b.Off) && !(OffOnly && !b.Off) && !(MainOnly && b.Alt) && !(AltOnly && !b.Alt)
        : Shows(b);

    /// <summary>How its faces depart from the style's look (colour, pattern, a screen's symbol, a pulse), or null.</summary>
    public PartFinish Finish;

    /// <summary>A machine's work bay, on its front (the data's "bay"): a display drawn on that front stands beside it.</summary>
    public bool Bay;

    // Detail parts only (see BlockType.Detail).
    /// <summary>The face it sits on: hidden, with all of it, when a neighbour hides that face.</summary>
    public Dir? Mount;

    /// <summary>
    /// A display's window in a face: never drawn, the faces it lies on lose its area (the mesher's cut, as for anything laid on a
    /// face), so the display's pane behind it, or a world screen in it, shows. It closes the face as the pane does: a window seals.
    /// </summary>
    public bool Window;

    /// <summary>The pane of the look's display, set back behind its window on the front (<see cref="DeviceDetail.DisplayOn"/>).</summary>
    public bool Display;

    /// <summary>How it moves as the device works (a rotor turning, an arm working, a glow pulsing), or null: still. Seals and collision take it at rest.</summary>
    public PartMotion? Motion;

    /// <summary>A barrel's bore (its dark tube): the middle of its mouth, box units, where a round or rocket leaves.</summary>
    public Vector3? Mouth;

    /// <summary>The convex pieces a drawn look merged into it (each drawn, hidden and moved alike), or null: it is one.</summary>
    public List<Part> Pieces;

    /// <summary>A foot at this place of its look, there only where hull carries it (<see cref="Feet"/>), or null. Detail always: it is never solid, covers nothing and seals nothing.</summary>
    public Foot? Foot;

    /// <summary>It with other faces, or other pieces, and all else its own.</summary>
    internal Part Redrawn(List<Polygon> polygons, List<Part> pieces)
    {
        var p = (Part)MemberwiseClone();
        (p.Polygons, p.Pieces) = (polygons, pieces);
        var points = polygons.SelectMany(q => q.Points).ToList();
        if (points.Count > 0) (p.Min, p.Max) = (points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max));
        return p;
    }

    /// <summary>
    /// Detail that is drawn, hidden and moved alike (one style, one finish, one face) as one part, its pieces kept: a type draws at
    /// most 64 parts.
    /// </summary>
    public static List<Part> Merge(IEnumerable<Part> detail) =>
        detail.GroupBy(p => (p.Style, p.Finish, p.Mount, p.ClosedOnly, p.OpenOnly, p.MainOnly, p.AltOnly, p.Window, p.Display, p.Motion, p.Foot))
            .Select(g => g.Count() == 1 ? g.First() : new Part
            {
                Style = g.Key.Style, Finish = g.Key.Finish, Mount = g.Key.Mount, ClosedOnly = g.Key.ClosedOnly, OpenOnly = g.Key.OpenOnly, MainOnly = g.Key.MainOnly, AltOnly = g.Key.AltOnly,
                Window = g.Key.Window, Display = g.Key.Display, Motion = g.Key.Motion, Foot = g.Key.Foot,
                Pieces = g.ToList(), Polygons = g.SelectMany(p => p.Polygons).ToList(), Min = g.Select(p => p.Min).Aggregate(Vector3.Min), Max = g.Select(p => p.Max).Aggregate(Vector3.Max),
            }).ToList();
}

/// <summary>
/// What a part changes about its style's look. Unset values keep the style's: a body part keeps
/// the block's paint, a dark part the housing grey, a glow its type's colour.
/// </summary>
public sealed class PartFinish
{
    public uint? Color, Accent;
    /// <summary>A <see cref="Structures.Pattern"/> or one of the detail patterns (<see cref="DetailPattern"/>).</summary>
    public int Pattern;
    public FaceTexture? Texture;
    /// <summary>0..3 like a material's; -1 keeps the style's.</summary>
    public int Metal = -1;
    /// <summary>A symbol shown on the part's faces: lit on a screen (a glow part), stencilled on anything else.</summary>
    public DeviceSymbol Symbol;
    /// <summary>A sign of the set painted on the part, over its finish (<see cref="Structures.Sign"/>).</summary>
    public Sign Sign;
    /// <summary>A glow that moves: a slow pulse, a blinking lamp.</summary>
    public LightAnim Anim;
    /// <summary>A status light that is out while its structure has no power: unlit, its glass dark grey with no hue (the grav lift's LEDs).</summary>
    public bool Dark;
    /// <summary>A status light that stays lit without power, in this colour instead of its own (a door's lamp: its force field is gone).</summary>
    public uint? Unpowered;
    /// <summary>A turret's status light in this colour instead of its own while it holds its fire for a block of our own (owner, 24 Dec).</summary>
    public uint? Holding;
    /// <summary>A bar that shows one of its structure's own figures, lit as far as it goes (<see cref="Structures.Gauge"/>).</summary>
    public Gauge Gauge;
    /// <summary>A display on it that shows its structure's or its room's own figures (<see cref="Structures.Display"/>).</summary>
    public LivePane Live;
    public float Speed = 0.5f;
}

/// <summary>Patterns only parts use, beyond the paint patterns: fine hazard trim, slotted grilles, a symbol.</summary>
public static class DetailPattern
{
    public const int FineHazard = 5, Grille = 6, Symbol = 7;
}

/// <summary>
/// Anything that can be placed: an armour material (combined with any shape) or a component
/// (a functional block with a fixed shape). Both carry the same stats.
/// </summary>
public sealed class BlockType
{
    public string Id, Name;
    public int Index;
    public BlockKind Kind;

    // Stats for a full cube. Shapes scale hit points, mass and plates by volume.
    public float Hp, Armor, Mass;
    public Resist Resist;

    public bool Airtight, Transparent;
    public uint Color, Accent = 0xe85d04, GlowColor = 0xffc46b;
    public FaceTexture Texture = FaceTexture.Panel;
    public byte Metal;
    public DamageLook DamageLook;
    public string UpgradesTo;
    public BlockType Upgrade;
    public Dictionary<string, int> Cost = new();

    // Plated blocks only: the block under the plating, and the plate item sprayed on per full cube.
    // Armour takes plating, and so does a component listed as a plated one's base (a field emitter).
    public BlockType Base;
    public string Plate;
    public int Plates;
    public bool IsPlated => Plate != null;

    /// <summary>The plated blocks with this one under them (empty: it takes no plating).</summary>
    public readonly List<BlockType> Platings = new();

    // Components only.
    /// <summary>
    /// Cells the component spans, in its own frame (x, y, z), from its anchor towards +x, +y and
    /// +z. One cell unless the data gives a size; its parts fill the whole of it (see <see cref="Footprint"/>).
    /// </summary>
    public Int3 Size = Footprint.One;
    /// <summary>True when <see cref="Size"/> is more than one cell.</summary>
    public bool Multi;
    public string Function = "";
    public float Power, Thrust, Storage;
    /// <summary>MJ it adds to the structure's capacitor bank (the core's own meagre charge, a capacitor's), and the seconds it gives the whole of it out in.</summary>
    public float Charge, ChargeSeconds;
    /// <summary>The most its charge gives out at once, MW.</summary>
    public double GivesMW => Charge > 0 ? Charge / (double)ChargeSeconds : 0;
    /// <summary>MW it draws at full load: its power, or a gun's shots firing without a stop (<see cref="Shots"/>).</summary>
    public double FullLoad => _shots > 0 ? _shots : Math.Max(0, -Power);
    double _shots;
    /// <summary>A gun's full load, worked out from its one figure, the energy a shot takes (shared/Arms' mounted.json), and the seconds between two on average.</summary>
    public void Shots(double mj, double seconds) => _shots = mj / seconds;
    // What the handling model reads: gyro torque, hover lift (kN) and ride height (m), leg reach (m).
    public float Torque, Lift, RideHeight, LegLength;
    /// <summary>Life Support: m³ of sealed interior one unit keeps aired; a structure's units add up, wherever they stand.</summary>
    public float Air;
    /// <summary>A cryopod: the health a second it gives whoever stands in it while it has power to draw (its block's power, power.json "healing").</summary>
    public float Heal;
    /// <summary>Chairs and seats: where a seated person's hips rest and where their eyes are, in the block's -0.5..0.5 box.</summary>
    public Vector3 Seat, Eye;

    /// <summary>
    /// Where a sitter's hips go, in the block's -0.5..0.5 box: over <see cref="Seat"/>, drawn forward (or back) until the sitter
    /// rests against what is behind it: each part or detail behind the seat point that rises over the seat, met by the sitter as far
    /// as it reaches behind its hips within that part's height and width (<paramref name="back"/>, m, its stand-off included; not
    /// at all, -infinity). A seat with nothing behind keeps its point. Cells are a metre.
    /// </summary>
    public Vector3 SitPoint(Func<Part, float> back)
    {
        float z = float.MaxValue;
        foreach (Part p in Solids)
            if (p.Min.Z > Seat.Z && p.Max.Y > Seat.Y + 0.01f && back(p) is float reach && reach > float.NegativeInfinity)
                z = MathF.Min(z, p.Min.Z - reach / Size.Z);
        return z == float.MaxValue ? Seat : Seat with { Z = z };
    }

    /// <summary>
    /// A family of styles placed from one item, its style and size picked like a shape (doors, landing gear), or null.
    /// The first type listed in the family is its head, the one the item names.
    /// </summary>
    public string Group;
    public BlockType Head;
    /// <summary>
    /// Its page in the weapons' tile table (owner, 12 Dec: FIXED GUNS, TURRETS and HEAVY TURRETS), or null: a weapon has its own
    /// item, and the table holds every weapon, a tile each, so one in hand picks any other to place in its stead.
    /// </summary>
    public string Page;
    /// <summary>How many of the family's item one block takes: one a cell, so a style's cost follows its size (owner, 12 Dec).</summary>
    public int Units = 1;
    public int AttachFaces = 0x3f, AirtightFaces;

    /// <summary>Its working face, meant to face into a room (the data's "front"): its display and any bay are on it and nowhere else. Null: none.</summary>
    public Dir? Front;
    /// <summary>Faces that face out of a hull (the data's "outside": a thruster's nozzle end, a solar panel's top, a hover plate's underside, a gun's muzzle).</summary>
    public int OutsideFaces;
    /// <summary>The sides that stand to a wall, never out into a room (the data's "backs": a shower's two tiled sides, a cabinet's back): <see cref="Backs"/>.</summary>
    public int BackFaces;
    /// <summary>The sides of which one to a wall is enough (the data's "backsAny": a bed's head and its long sides): <see cref="Backs"/>.</summary>
    public int BackAnyFaces;
    /// <summary>Some side of it belongs at a wall.</summary>
    public bool StandsToWall => (BackFaces | BackAnyFaces) != 0;
    /// <summary>The data says which sides stand to a wall, if any (a data check: every piece of furniture must, with no default).</summary>
    public bool BacksStated;
    /// <summary>The sides it is used from, one of them clear is enough (the data's "use": a machine's bay, a locker's door): <see cref="Backs.Put"/>.</summary>
    public int UseFaces;
    /// <summary>Its outside faces must see the sky: nothing of its structure out past them (the data's "sky": a weather forecast block's mast top).</summary>
    public bool Sky;
    /// <summary>The one face a part mounts by, when it attaches by one face only (a hover plate's top, a gun's mount), else none.</summary>
    public int MountFaces => System.Numerics.BitOperations.PopCount((uint)AttachFaces) == 1 ? AttachFaces : 0;
    /// <summary>Faces that carry no display and no bay: its mount face and its outside faces.</summary>
    public int PlainFaces => MountFaces | OutsideFaces;

    /// <summary>
    /// A block spanning several cells sealed cell by cell (the data's "airtight" given layer by layer along one axis: a thruster's
    /// body blocks seal all round, its nozzle blocks not at all): each cell's local faces that seal, by <see cref="Footprint.CellIndex"/>;
    /// null when every cell takes <see cref="AirtightFaces"/>.
    /// </summary>
    public byte[] AirtightCells;

    /// <summary>The data says what its faces seal (a data check: every component must, with no default).</summary>
    public bool SealStated;


    /// <summary>How much of a side seals (closed): all of it, some of its cells (a thruster's flank: its body, not its nozzle), or none.</summary>
    public Coverage SealOn(Dir d)
    {
        if (AirtightCells == null) return Has(AirtightFaces, d) ? Coverage.Full : Coverage.None;
        int cells = 0, sealing = 0;
        foreach (Int3 c in Footprint.Cells(Int3.Zero, this, Orientations.Identity))
            if (!Footprint.Contains(this, c + d.Vec()))
            {
                cells++;
                if (Has(AirtightCells[Footprint.CellIndex(this, c)], d)) sealing++;
            }
        return sealing == 0 ? Coverage.None : sealing == cells ? Coverage.Full : Coverage.Partial;
    }

    // A door's faces seal and hide what is behind them only while it is closed.
    public int AirtightFacesOpen;

    /// <summary>What each of its cells hides behind it, shut and open, and what light can't pass of it (<see cref="CoverGeometry"/>): a component's, worked out from its drawn shape.</summary>
    internal (byte[] Hides, byte[] Light) Cover, CoverOpen;

    /// <summary>Its cells nothing of it stands in, by <see cref="Footprint.CellIndex"/>, kept clear (before a cryopod); null for a block of one cell.</summary>
    internal bool[] Clear;

    /// <summary>Which of its cells none of its parts reaches into.</summary>
    internal bool[] ClearCells() => Enumerable.Range(0, Cells).Select(i =>
    {
        var cell = new Vector3(i % Size.X, i / Size.X % Size.Y, i / (Size.X * Size.Y));
        const float eps = 1e-3f;
        return Parts.Count > 0 && !Parts.Any(p =>
        {
            Vector3 lo = Footprint.PartPoint(this, p.Min) - cell, hi = Footprint.PartPoint(this, p.Max) - cell;
            return hi.X > eps - 0.5f && lo.X < 0.5f - eps && hi.Y > eps - 0.5f && lo.Y < 0.5f - eps && hi.Z > eps - 0.5f && lo.Z < 0.5f - eps;
        });
    }).ToArray();

    /// <summary>It is drawn as its whole box with crimped edges (<see cref="Part.Shown"/>): along them its neighbours show in the groove.</summary>
    public bool Crimped { get; private set; }
    public Collide Collide = Collide.Cell;
    public List<Part> Parts = new();

    /// <summary>Its parts as its data gives them, before a drawn look takes their place: what every style of it keeps (a thruster's nozzle).</summary>
    internal List<Part> Given;

    /// <summary>Its data seals it cell by cell (a thruster's body, not its nozzle): so does every style of it, whatever is drawn.</summary>
    internal bool SealGiven;

    /// <summary>
    /// Looks only: the bolts, vents, screens, fins and trim that make a device read as a machine
    /// (<see cref="DeviceDetail"/>). Never solid, never covering a face, never sealing one.
    /// </summary>
    public List<Part> Detail = new();

    /// <summary>Its parts and every piece of its detail, each with its own box: a merged part's box takes in the empty room between its pieces.</summary>
    public IEnumerable<Part> Solids => Parts.Concat(Detail.SelectMany(d => d.Pieces ?? new List<Part> { d }));

    /// <summary>
    /// Its parts' and details' polygons as drawn, by which of them show (a bit each, parts first): where one lies on another
    /// it is cut into it (filled by the block mesher as it meets each set; lock it to use it).
    /// </summary>
    public Dictionary<ulong, Polygon[][]> Drawn { get; private set; } = new();

    /// <summary>
    /// Its styles (owner, 12 Dec), picked per placement like armour's shapes and kept in the block's shape index: each its own
    /// form (parts, detail) and seal, its stats, size and id this type's. The first, A, is the type itself as the data gives it;
    /// styles.json adds the rest, by function. Null when its function lists none (its one look is A).
    /// </summary>
    public BlockType[] Styles;
    /// <summary>This look's style: its id in a blueprint and its name on a tile ("a" and "A" for the type itself).</summary>
    public string StyleId = "a", StyleName = "A";
    /// <summary>Styles of this block that are no more, which old saves and blueprints still name: they load as this one.</summary>
    public string[] StyleWas = Array.Empty<string>();
    /// <summary>The drawn look it wears (<see cref="Looks"/>), or null for one built from the data's parts or DeviceDetail.</summary>
    public string Look;
    /// <summary>What each of its sides shows, by name, for a look that gives its device its sides (<see cref="Looks.Sheet.Face"/>); empty for one that doesn't.</summary>
    public IReadOnlyDictionary<Dir, string> Sides = new Dictionary<Dir, string>();
    /// <summary>A living fitting's style: whose places it furnishes (styles.json "makers": old-low, old-mid, old-high, or a faction's id).</summary>
    public string[] Makers = Array.Empty<string>();
    public int StyleCount => Styles?.Length ?? 1;
    /// <summary>Its styles in the order the tile table shows them (A's row may put A after others): the first is the one a new block is built in.</summary>
    public IReadOnlyList<int> StyleOrder => _order ??= Enumerable.Range(0, StyleCount).ToArray();
    internal int[] _order;
    /// <summary>The style a block of it is built in when none is picked or named. A blueprint or a save that names none has A.</summary>
    public int FirstStyle => StyleOrder[0];

    /// <summary>The places this look stands feet at (<see cref="Structures.Feet"/>); none for one that fills or seals the side it is held by.</summary>
    public Foot[] Feet { get; private set; } = Array.Empty<Foot>();
    /// <summary>This look with feet of it trimmed, by which and by what (<see cref="Structures.Feet.Stand"/>; lock it to use it), and what one of those was trimmed by.</summary>
    internal Dictionary<string, BlockType> Trims { get; private set; } = new();
    public string Trim { get; private set; } = "";

    internal BlockType Trimmed(string by, List<Part> detail)
    {
        BlockType t = Restyled(StyleId, StyleName, Parts);
        (t.Detail, t.Look, t.Sides, t.Trim) = (detail, Look, Sides, by);
        return t;
    }

    /// <summary>A living fitting's rules (T7.40): the room roles it fills, its use faces, how it joins like neighbours; null for any other block.</summary>
    public Living Living;
    /// <summary>
    /// A living fitting that is flavour only, holding nothing of its own and doing no job (living.json's header): placed, priced and given
    /// back as the one universal deco block. One that holds things (the personal locker, <see cref="IsLocker"/>) or does a job (one that
    /// <see cref="Breaks"/>: the replicators) is a device with an item of its own.
    /// </summary>
    public bool Flavour => Living != null && Storage == 0 && !Breaks;
    /// <summary>A joining fitting's looks, one a form (<see cref="Joins"/>), the first this look itself; null for a block that never joins.</summary>
    public BlockType[] Forms;
    /// <summary>Forms a joining fitting's shape index holds a style (shape = style × forms + form): one for any other block.</summary>
    public int FormCount => Living?.Forms ?? 1;

    /// <summary>A style of this type: the type with its own parts in place of the type's, and nothing else of its own yet.</summary>
    internal BlockType Restyled(string id, string name, List<Part> parts)
    {
        var s = (BlockType)MemberwiseClone();
        (s.StyleId, s.StyleName, s.Parts, s.Detail, s.Drawn) = (id, name, parts, new List<Part>(), new Dictionary<ulong, Polygon[][]>());
        (s._sided, s.Solid, s.Trims) = (-1, new SolidBox[8][], new Dictionary<string, BlockType>());
        (s.Look, s.Sides) = (null, new Dictionary<Dir, string>());
        return s;
    }

    /// <summary>Its parts were drawn anew: forget their cut polygons.</summary>
    internal void Redrawn() => (Drawn, _sided, Crimped, Solid, Feet) = (new Dictionary<ulong, Polygon[][]>(), -1, Parts.Any(p => p.Shown != null && p.Motion == null), new SolidBox[8][],
        Detail.Where(p => p.Foot != null).Select(p => p.Foot.Value).Distinct().ToArray());

    /// <summary>The boxes it collides by where it doesn't fill its cells, a list for each way it stands, worked out when first asked for (<see cref="Solids.Of"/>).</summary>
    internal SolidBox[][] Solid = new SolidBox[8][];

    /// <summary>Its own sides that, hidden by a neighbour, change how it is drawn, a bit each: something is mounted on one, or a face of it lies there.</summary>
    internal int Sided
    {
        get
        {
            if (_sided >= 0) return _sided;
            int sided = 0;
            foreach (Part p in Parts.Concat(Detail))
            {
                if (p.Mount is Dir mount) sided |= 1 << (int)mount;
                foreach (Polygon q in p.Polygons) if (q.Boundary is Dir side) sided |= 1 << (int)side;
            }
            return _sided = sided;
        }
    }
    int _sided = -1;

    public bool IsArmor => Kind == BlockKind.Armor;
    public bool IsCore => Function == "core";
    public bool IsDoor => Function == "door";
    public bool IsLadder => Function == "ladder";
    public bool IsLight => Function == "light";
    /// <summary>An exterior spotlight: a lamp throwing a beam outward from the hull, switched apart from the lights inside.</summary>
    public bool IsSpotlight => Function == "spotlight";
    /// <summary>Where a spotlight's beam leaves it (its lens's middle, box units) and the way it goes, as its look draws them.</summary>
    public Looks.LampBeam Beam;
    /// <summary>
    /// The middle of the lens a fixed laser's beam leaves (box units), as its look draws it (<see cref="Looks.Sheet.Lens"/>); null for a look that names none.
    /// </summary>
    public Vector3? Lens;
    /// <summary>Where the beam of a look that names its lens crosses the look's front face: from there it works, as far as its reach.</summary>
    public Vector3? BeamFace => Lens is Vector3 lens && (Front ?? Dir.NegZ).Normal() is var front ? lens + front * (0.5f - Vector3.Dot(lens, front)) : null;
    /// <summary>A lamp: a light or a spotlight.</summary>
    public bool IsLamp => IsLight || IsSpotlight;
    public bool IsTurret => Function == "turret";
    /// <summary>A block with a switch of its own (its Off flag): a lamp or a turret. Switched off it draws no power, its glow goes dark and its off-only parts show.</summary>
    public bool Switches => IsLamp || IsTurret;
    public bool IsThruster => Function == "thruster";
    public bool IsGenerator => Function == "generator";
    public bool IsContainer => Function == "container";
    /// <summary>
    /// A personal locker (owner, 15 Dec: "personal lockers per player"): its own contents (<see cref="Storage"/> of them) for one
    /// sleeper, kept on its block's record (<see cref="BlockRecord"/>), outside the structure's one shared storage, which never counts it.
    /// </summary>
    public bool IsLocker => Function == "locker";
    /// <summary>
    /// A block that holds things of its own (<see cref="Storage"/> of them), outside its structure's one shared storage, kept on its
    /// block's record: one with storage that is neither a container nor a fridge, the personal locker.
    /// </summary>
    public bool HoldsOwn => Storage > 0 && !IsContainer && !IsFridge;
    /// <summary>A fridge (F36): what it holds is its share of its structure's one cold store (owner, 23 Dec), as a container's is of the cargo.</summary>
    public bool IsFridge => Cold > 0;
    /// <summary>
    /// A fridge's cold (data: <c>cold</c>, F36): while it works (whole, its structure powered) the food it holds ages at this share of its
    /// rate, or slower where the place is colder still; 0 for a block that keeps nothing cold.
    /// </summary>
    public double Cold;
    /// <summary>A weather forecast block: the structure it is on broadcasts the weather warnings.</summary>
    public bool IsForecast => Function == "forecast";

    /// <summary>A grav lift: no gravity inside it while its structure has power.</summary>
    public bool IsGravLift => Function == "grav-lift";
    /// <summary>Life Support: with the structure's other units, keeps its sealed rooms' air and warmth, and tops up the suit's air when used.</summary>
    public bool IsLifeSupport => Function == "life-support";
    /// <summary>A scanner: a scan from the structure marks the places within its tier's range.</summary>
    public bool IsScanner => Function == "scanner";
    /// <summary>A seat that gives control: the command chair.</summary>
    public bool IsCommandChair => Function == "chair";
    /// <summary>A force field's corner emitter (any plating).</summary>
    public bool IsFieldEmitter => Function == "field-emitter";
    /// <summary>A teleporter: a pad a sleeper stands on to be sent to any other teleporter the sleepers have built.</summary>
    public bool IsTeleporter => Function == "teleporter";
    /// <summary>A cryopod: a sleeper's wake point that heals them slowly while they stand in it, its lid shut until it opens (the start bunker's pod made a block; owner, 25 Nov and 15 Dec).</summary>
    public bool IsCryopod => Function == "cryopod";
    /// <summary>A healing booth: used from its front, it gives a sleeper all their health back at once, off its structure's bank; never a wake point (owner, 15 Dec).</summary>
    public bool IsHealingBooth => Function == "healing-booth";
    /// <summary>A shower: E on it washes a sleeper's radiation off (T7.40).</summary>
    public bool IsShower => Function == "shower";

    /// <summary>A replicator built in (E feeds you: DESIGN 8, "Food and replicators").</summary>
    public bool IsReplicator => Function == "replicator";
    /// <summary>A block that stands open or shut (<see cref="BlockFlags.Open"/>): a door, a cryopod's lid.</summary>
    public bool Opens => IsDoor || IsCryopod;
    /// <summary>
    /// A device that does a job, which it stops doing at a quarter of its health (<see cref="Structure.Break"/>; owner, 16 Dec). The core, doors,
    /// containers, ladders, chairs, lights, gear and living fittings (all but the replicators, which feed you, and the fridges, which keep food cold) never break: they are whole until they are destroyed.
    /// </summary>
    public bool Breaks => Breaking.Contains(Function ?? "");

    static readonly HashSet<string> Breaking = new(StringComparer.Ordinal)
    {
        "thruster", "hover", "gyro", "generator", "capacitor", "solar", "shield", "warp-drive", "fold-drive", "weapon", "turret", "drill", "mining-laser", "harvester",
        "scanner", "comms", "forecast", "life-support", "constructor", "deconstructor", "factory", "teleporter", "grav-lift", "field-emitter", "cryopod", "healing-booth", "replicator",
        "refrigeration", "fridge",
    };

    /// <summary>How its moving pieces spin up and down, as its look (one of its <see cref="Styles"/>) names it, or null: worked out once, as it is asked every tick.</summary>
    internal (bool Known, Spool? Spool) Spools;

    public int Cells => Size.X * Size.Y * Size.Z;

    public static bool Has(int mask, Dir d) => (mask & (1 << (int)d)) != 0;
}

/// <summary>
/// Every grid, shape, material and component, loaded from the JSON files in data/. Nothing about
/// blocks is hard-coded: a new material or component is a new entry in a data file.
/// </summary>
public sealed partial class Catalogue
{
    public const string GridsFile = "grids.json", MaterialsFile = "materials.json",
        ShapesFile = "shapes.json", ComponentsFile = "components.json", StylesFile = "styles.json";

    readonly List<ShapeDef> _shapes = new();
    readonly List<BlockType> _types = new() { null }; // type 0 is "empty"
    readonly Dictionary<string, ShapeDef> _shapeById = new();
    readonly Dictionary<string, BlockType> _typeById = new();
    readonly List<(string old, string now)> _was = new(); // old ids, read as the types that replaced them
    readonly Dictionary<string, string> _wasShape = new(); // old ids that are a type in a shape now: the shape

    public GridDef Grid { get; private set; }
    public IReadOnlyList<ShapeDef> Shapes => _shapes;
    public IReadOnlyList<BlockType> Types => _types;

    bool? _hasSky;

    /// <summary>Whether any of its types must see the sky (<see cref="BlockType.Sky"/>): the placement check's sky rule runs only then.</summary>
    public bool HasSky => _hasSky ??= _types.Any(t => t?.Sky == true);
    public ShapeDef Cube => _shapes[0];
    public BlockType CoreType { get; private set; }

    /// <summary>A placed block's look: its type in the style it was placed in (the type itself when it has no styles).</summary>
    public BlockType Look(in Block b)
    {
        BlockType t = _types[b.Type];
        int f = t.FormCount, style = b.Shape / f;
        BlockType look = t.Styles is BlockType[] styles && style < styles.Length ? styles[style] : t;
        return look.Forms?[b.Shape % f] ?? look;
    }

    /// <summary>A style of a type by its id: its index (0 for A, the type itself, which a type with no styles has alone).</summary>
    public static bool TryGetStyle(BlockType t, string id, out int style)
    {
        style = Array.FindIndex(t.Styles ?? new[] { t }, s => s.StyleId == id);
        if (style < 0) style = Array.FindIndex(t.Styles ?? new[] { t }, s => s.StyleWas.Contains(id));
        return style >= 0;
    }

    /// <summary>A type and style from a key "id" or "id/style" (a tile's, an icon's): A when it names none. False for an unknown one.</summary>
    public bool TryGetStyled(string key, out BlockType type, out int style)
    {
        string[] parts = key.Split('/', 2);
        style = 0;
        return TryGetType(parts[0], out type) && (parts.Length == 1 || TryGetStyle(type, parts[1], out style));
    }

    /// <summary>A window block's key in a frame style: its id, and "/slim" or "/splayed" past the default (a tile's, an icon's).</summary>
    public static string FramedKey(BlockType t, WindowFrame frame) => frame == default ? t.Id : $"{t.Id}/{frame.ToString().ToLowerInvariant()}";

    /// <summary>A window block and its frame from a <see cref="FramedKey"/>; false for anything else.</summary>
    public bool TryGetFramed(string key, out BlockType type, out WindowFrame frame)
    {
        string[] parts = key.Split('/', 2);
        frame = default;
        return TryGetType(parts[0], out type) && type.IsArmor && type.Transparent
            && (parts.Length == 1 || Enum.TryParse(parts[1], true, out frame) && FramedKey(type, frame) == key);
    }

    /// <summary>A type's key for one of its styles: its id, and "/style" past A.</summary>
    public static string StyledKey(BlockType t, int style) => style == 0 ? t.Id : $"{t.Id}/{t.Styles[style].StyleId}";

    /// <summary>A variant family's types in data order, head first (just the type itself when it has no family).</summary>
    public IReadOnlyList<BlockType> VariantsOf(BlockType t) =>
        t.Group == null ? new[] { t } : _types.Skip(1).Where(v => v.Group == t.Group).ToList();

    public bool TryGetShape(string id, out ShapeDef shape) => _shapeById.TryGetValue(id, out shape);
    public bool TryGetType(string id, out BlockType type) => _typeById.TryGetValue(id, out type);

    /// <summary>
    /// A saved block's type and shape, as a blueprint names them: the shape it names (the cube when none), or for an old
    /// id that is a type in a shape now, that shape ("stairs" reads as iron-plated stairs). False for an unknown shape.
    /// </summary>
    public bool TryGetShape(string typeId, string shapeId, out ShapeDef shape)
    {
        if (shapeId == null && _wasShape.TryGetValue(typeId, out string now)) shapeId = now;
        if (shapeId != null) return TryGetShape(shapeId, out shape);
        shape = Cube;
        return true;
    }
    public BlockType Type(string id) => _typeById.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"unknown block type '{id}'");
    public ShapeDef Shape(string id) => _shapeById.TryGetValue(id, out var s) ? s : throw new KeyNotFoundException($"unknown shape '{id}'");

    /// <summary>Building's data folder, from the repository root.</summary>
    public const string DataFolder = "prototypes/building/data";

    /// <summary>
    /// The game's one parts list, from the repository root, appended to building's own in this order: the vessel
    /// parts (gyros, hover plates, landing gear) and the items' building parts (production machines, weapons).
    /// </summary>
    public static readonly string[] PartsFiles = { "prototypes/physics-sandbox/data/vessel-parts.json", "shared/Items/data/building-parts.json", "prototypes/building/data/living.json" };

    /// <summary>Plating building's materials don't have, from the repository root (precursor armour).</summary>
    public static readonly string[] MoreMaterialsFiles = { "shared/Items/data/building-materials.json" };

    /// <summary>The guns mounted on structures (shared/Arms): each names its block, what a shot of it takes and how many it fires a minute.</summary>
    public const string GunsFile = "shared/Arms/data/mounted.json";

    /// <summary>
    /// The game's catalogue, the one every project builds from: building's data folder plus <see cref="PartsFiles"/> and
    /// <see cref="MoreMaterialsFiles"/>, read through <paramref name="readRepoFile"/> by their paths from the repository root.
    /// </summary>
    public static Catalogue LoadGame(Func<string, string> readRepoFile) =>
        Load(name => readRepoFile($"{DataFolder}/{name}"), PartsFiles.Select(readRepoFile), MoreMaterialsFiles.Select(readRepoFile), readRepoFile(GunsFile));

    /// <summary><see cref="LoadGame"/> from a repository on disk (tools, servers, tests outside the engine).</summary>
    public static Catalogue LoadGameFrom(string repoRoot) => LoadGame(p => File.ReadAllText(Path.Combine(repoRoot, p)));

    /// <summary>
    /// Loads a catalogue through a file reader, so the engine can supply res:// files; <paramref name="moreComponents"/> and
    /// <paramref name="moreMaterials"/> are further components and materials files' text, appended in order. The game's
    /// catalogue is <see cref="LoadGame"/>; this alone is for tests that change a file.
    /// </summary>
    public static Catalogue Load(Func<string, string> readFile, IEnumerable<string> moreComponents = null, IEnumerable<string> moreMaterials = null, string guns = null)
    {
        var c = new Catalogue();
        c.LoadGrids(Parse(readFile(GridsFile), "galhack.grids"));
        c.LoadShapes(Parse(readFile(ShapesFile), "galhack.shapes"));
        c.LoadMaterials(Parse(readFile(MaterialsFile), "galhack.materials"));
        foreach (string more in moreMaterials ?? Enumerable.Empty<string>()) c.LoadMaterials(Parse(more, "galhack.materials"));
        c.LoadComponents(Parse(readFile(ComponentsFile), "galhack.components"));
        foreach (string more in moreComponents ?? Enumerable.Empty<string>()) c.LoadComponents(Parse(more, "galhack.components"));
        if (guns != null) // before the looks are drawn: a gun's warnings go by its load
            foreach (JsonElement g in Parse(guns, "galhack.weapons").GetProperty("weapons").EnumerateArray())
            {
                // The seconds a round takes on average, its bursts and pauses counted (F58: a gun fires in its own rhythm; WeaponDef.AverageSecondsPerShot).
                double every = 60 / g.GetProperty("rpm").GetDouble(), pause = g.TryGetProperty("pause", out JsonElement p) ? p.GetDouble() : 0;
                int burst = g.TryGetProperty("burst", out JsonElement n) ? Math.Max(1, n.GetInt32()) : 1;
                c.Type(g.GetProperty("item").GetString()).Shots(g.GetProperty("energy").GetDouble(), pause > 0 ? ((burst - 1) * every + pause) / burst : every);
            }
        Dictionary<string, JsonElement[]> styles = LoadStyles(Parse(readFile(StylesFile), "galhack.styles"));
        foreach (BlockType t in c._types.Skip(1))
        {
            t.Base?.Platings.Add(t);
            if (t.UpgradesTo != null) t.Upgrade = c.Type(t.UpgradesTo);
            if (t.Group == null) continue;
            t.Head = c._types.Skip(1).First(v => v.Group == t.Group);
            t.Units = t.Flavour ? 1 : t.Cells; // a living fitting of any size is one deco block
        }
        // Each device's styles; a device whose A is no drawn look takes its detail from the rules.
        foreach (BlockType t in c._types.Skip(1).Where(t => !t.IsArmor))
            if (!((styles.TryGetValue(t.Id, out JsonElement[] rows) || styles.TryGetValue(Regex.Replace(t.Id, @"-t\d$", ""), out rows) || styles.TryGetValue(t.Function, out rows)) && c.Restyle(t, rows)))
                t.Detail = DeviceDetail.For(t);
        foreach (var (old, now) in c._was)
            if (!c._typeById.TryAdd(old, c.Type(now))) throw new InvalidDataException($"'{old}' is listed as replaced but is a block id");
        foreach (var (old, shape) in c._wasShape)
            if (!c.TryGetShape(shape, out _)) throw new InvalidDataException($"'{old}' is replaced by an unknown shape '{shape}'");
        c.CoreType = c._types.Skip(1).FirstOrDefault(t => t.IsCore) ?? throw new InvalidDataException("no core component in components.json");
        c.BuildFaceTables();
        return c;
    }

    // ---- Face tables -------------------------------------------------------------------------
    // What each face of a block does depends only on its type, shape, orientation and whether it
    // is open, so it is worked out once for every combination. The mesher, the room flood fill
    // and connectivity then read one byte per block instead of re-deriving faces.

    byte[] _touch, _full, _occlude, _seal, _carry; // one bit per world Dir
    bool[] _footed; // by type: some style of it stands on feet

    int FaceIndex(in Block b) => (((b.Type * _shapes.Count + b.Shape) * Orientations.Count + b.Rot) << 1) | (b.Open ? 1 : 0);

    // A cell of a block that spans several cells has only the faces on the outside of the
    // block: the faces between two of its cells don't exist. An outer face does what the
    // component's face list says for that side, so "+z" means the whole +z side of the block.

    /// <summary>World faces the block touches at all (full or partial): it can attach through these.</summary>
    public byte TouchMask(in Block b) => KeptClear(b) ? (byte)0 : Outer(b, _touch[FaceIndex(b)]);
    /// <summary>World faces the block covers completely.</summary>
    public byte FullMask(in Block b) => KeptClear(b) ? (byte)0 : Outer(b, _full[FaceIndex(b)]);

    /// <summary>World faces of the cell a foot can stand on (<see cref="Feet"/>): a shape's that bears enough of its pad, a component's that closes the cell's side whole while it is shut.</summary>
    public byte CarryMask(in Block b) => !_types[b.Type].Multi ? _carry[FaceIndex(b)]
        : (byte)(TouchMask(b) & ToWorld(b.Rot, Look(b).Cover.Hides[Footprint.CellIndex(_types[b.Type], Footprint.LocalCell(b))]));

    /// <summary>
    /// Whether two neighbours, the second next to the first that way, hold to each other through the face between them: both touch it, and
    /// where one of them stands on feet the other carries one there. The one answer, for placing a block and for what holds a structure together.
    /// </summary>
    public bool Joins(in Block a, in Block b, Dir d)
    {
        int there = 1 << (int)d, back = 1 << (int)d.Opposite();
        return (TouchMask(a) & there) != 0 && (TouchMask(b) & back) != 0
            && (!_footed[a.Type] || Look(a).Feet.Length == 0 || (CarryMask(b) & back) != 0) && (!_footed[b.Type] || Look(b).Feet.Length == 0 || (CarryMask(a) & there) != 0);
    }

    /// <summary>
    /// This cell of a block is its own but empty (before a cryopod, where its lid swings and a sleeper steps out): nothing else goes there,
    /// and nothing stands there, so it holds nothing up and hangs from nothing.
    /// </summary>
    public bool KeptClear(in Block b) => _types[b.Type].Multi && Look(b).Clear is { } clear && clear[Footprint.CellIndex(_types[b.Type], Footprint.LocalCell(b))];

    /// <summary>World faces fully and opaquely covered: the neighbour's face behind is hidden.</summary>
    public byte OccludeMask(in Block b)
    {
        BlockType t = _types[b.Type];
        if (!t.Multi) return _occlude[FaceIndex(b)];
        BlockType look = Look(b);
        return ToWorld(b.Rot, (b.Open ? look.CoverOpen : look.Cover).Hides[Footprint.CellIndex(t, Footprint.LocalCell(b))]);
    }

    /// <summary>The block's own outer faces whose edges are crimped (none, or every one): where two of them meet there is a groove. A cell its body doesn't fill (a thruster's nozzle) has none.</summary>
    public byte RimMask(in Block b) => !_types[b.Type].IsArmor && Look(b).Crimped && OccludeMask(b) != 0 ? Footprint.OuterMask(_types[b.Type], b) : (byte)0;

    /// <summary>World faces the cell fills to their edges but for a crimp: those it hides its neighbours behind, and a crimped box's own inner ones.</summary>
    public byte FillMask(in Block b) => (byte)(OccludeMask(b) | (RimMask(b) is byte rim and not 0 ? ~rim & 0x3f : 0));

    /// <summary>A set of a block's own faces, as the world's faces they are turned to.</summary>
    static byte ToWorld(int rot, byte local)
    {
        byte world = 0;
        foreach (Dir d in Dirs.All)
            if ((local & (1 << (int)d)) != 0) world |= (byte)(1 << (int)Orientations.ToWorld(rot, d));
        return world;
    }

    byte Outer(in Block b, byte mask) => _types[b.Type].Multi ? (byte)(mask & Footprint.OuterMask(_types[b.Type], b)) : mask;

    /// <summary>World faces of the cell light can't pass, for opaque parts close the whole of them (a slope's back, a thruster's sides), and <see cref="CellMap.StopsLight"/> if it lets none in at all.</summary>
    public byte LightMask(in Block b)
    {
        BlockType t = _types[b.Type];
        if (t.IsArmor) return _occlude[FaceIndex(b)] is var shut and not 0x3f ? shut : (byte)(0x3f | CellMap.StopsLight);
        byte own = (b.Open ? Look(b).CoverOpen : Look(b).Cover).Light[t.Multi ? Footprint.CellIndex(t, Footprint.LocalCell(b)) : 0];
        return (byte)(ToWorld(b.Rot, own) | own & CellMap.StopsLight);
    }

    /// <summary>
    /// World faces air cannot pass. Inside a block that spans several cells, air passes between
    /// its cells unless the block seals all round (then all of it is solid to air, like a cube).
    /// </summary>
    public byte SealMask(in Block b)
    {
        byte seal = _seal[FaceIndex(b)];
        BlockType t = Look(b);
        if (!t.Multi) return seal;
        if (t.AirtightCells != null)
        {
            // Sealed cell by cell: each cell seals the faces its layer names, inner ones too (solid to air there).
            return ToWorld(b.Rot, t.AirtightCells[Footprint.CellIndex(t, Footprint.LocalCell(b))]);
        }
        byte outer = Footprint.OuterMask(t, b);
        bool allRound = (b.Open ? t.AirtightFacesOpen : t.AirtightFaces) == 0x3f;
        return (byte)((seal & outer) | (allRound ? ~outer & 0x3f : 0));
    }

    void BuildFaceTables()
    {
        int n = _types.Count * _shapes.Count * Orientations.Count * 2;
        _touch = new byte[n];
        _full = new byte[n];
        _occlude = new byte[n];
        _seal = new byte[n];
        _carry = new byte[n];
        _footed = _types.Select(t => t != null && (t.Styles ?? new[] { t }).Any(s => s.Feet.Length > 0)).ToArray();
        var carried = _shapes.Select(s => Dirs.All.Aggregate(0, (m, d) => Feet.Carried(s, d) >= Feet.Least - 1e-4f ? m | 1 << (int)d : m)).ToArray();
        for (int type = 1; type < _types.Count; type++)
        {
            BlockType t = _types[type];
            if (!t.IsArmor)
                foreach (BlockType look in (t.Styles ?? new[] { t }).SelectMany(s => s.Forms ?? new[] { s }))
                {
                    look.Cover = (CoverGeometry.Hides(look, false), CoverGeometry.Light(look, false));
                    look.Clear = t.Multi ? look.ClearCells() : null;
                    look.CoverOpen = look.Opens ? (CoverGeometry.Hides(look, true), CoverGeometry.Light(look, true)) : look.Cover;
                }
            if (t.Styles != null) t.Clear = (t.Styles[0].Forms ?? new[] { t.Styles[0] })[0].Clear; // the type's own: its first look's
            for (int shape = 0; shape < (t.IsArmor ? _shapes.Count : t.StyleCount * t.FormCount); shape++)
                for (int rot = 0; rot < Orientations.Count; rot++)
                    for (int open = 0; open < 2; open++)
                    {
                        var b = new Block { Type = (ushort)type, Shape = (byte)shape, Rot = (byte)rot, Flags = open == 1 ? BlockFlags.Open : BlockFlags.None };
                        BlockType look = Look(b); // a component's shape index is its style (and a joining fitting's, its form)
                        int i = FaceIndex(b);
                        foreach (Dir world in Dirs.All)
                        {
                            Dir local = Orientations.ToLocal(rot, world);
                            byte bit = (byte)(1 << (int)world);
                            Coverage cover = t.IsArmor ? _shapes[shape].Face(local)
                                : BlockType.Has(look.AttachFaces, local) ? Coverage.Full : Coverage.None;
                            if (cover != Coverage.None) _touch[i] |= bit;
                            if (cover == Coverage.Full) _full[i] |= bit;
                            bool occludes = t.IsArmor
                                ? !t.Transparent && cover == Coverage.Full
                                : !t.Multi && BlockType.Has((open == 1 ? look.CoverOpen : look.Cover).Hides[0], local); // several cells: each its own (OccludeMask)
                            if (occludes) _occlude[i] |= bit;
                            if (t.IsArmor ? BlockType.Has(carried[shape], local) : !t.Multi && cover != Coverage.None && BlockType.Has(look.Cover.Hides[0], local)) _carry[i] |= bit;
                            bool seals = t.IsArmor
                                ? t.Airtight && cover == Coverage.Full
                                : BlockType.Has(open == 1 ? look.AirtightFacesOpen : look.AirtightFaces, local);
                            if (seals) _seal[i] |= bit;
                        }
                    }
        }
    }

    /// <summary>Full hit points of a placed block: the type's, scaled by the shape's volume.</summary>
    public float MaxHp(in Block b) => _types[b.Type].Hp * VolumeOf(b);

    float VolumeOf(in Block b) => _types[b.Type].IsArmor ? _shapes[b.Shape].Volume : 1f;

    /// <summary>Plates a plated block of this shape carries: the cube's share by volume, never fewer than one.</summary>
    public int PlatesOf(in Block b)
    {
        BlockType t = _types[b.Type];
        return t.IsPlated ? Math.Max(1, (int)MathF.Round(t.Plates * VolumeOf(b), MidpointRounding.AwayFromZero)) : 0;
    }

    static JsonElement Parse(string json, string schema)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        JsonElement root = JsonDocument.Parse(json, options).RootElement.Clone();
        string found = Str(root, "schema", "");
        if (found != schema) throw new InvalidDataException($"expected schema '{schema}', found '{found}'");
        if (Int(root, "version", 0) != 1) throw new InvalidDataException($"{schema}: unsupported version");
        return root;
    }

    void LoadGrids(JsonElement root)
    {
        JsonElement g = root.GetProperty("grids").EnumerateArray().Single();
        Grid = new GridDef { Id = Str(g, "id"), CellSize = Num(g, "cellSize"), StorageCap = Num(g, "storageCap") };
    }

    void LoadMaterials(JsonElement root)
    {
        foreach (JsonElement m in root.GetProperty("materials").EnumerateArray())
        {
            BlockType t = Common(m, BlockKind.Armor);
            t.Airtight = Bool(m, "airtight", true);
            t.Transparent = Bool(m, "transparent", false);
            t.UpgradesTo = m.TryGetProperty("upgradesTo", out JsonElement up) ? up.GetString() : null;
            Add(t);
            if (!m.TryGetProperty("base", out JsonElement under)) continue;
            // A plated block is made of its base block and its plates.
            t.Base = Type(under.GetString());
            t.Plate = Str(m, "plate");
            t.Plates = Int(m, "plates", 1);
            t.Cost = new Dictionary<string, int>(t.Base.Cost) { [t.Plate] = t.Plates };
        }
    }

    /// <summary>
    /// The one style pick for anything that furnishes a place (stock blueprints, room dressing, a room's needs): the first style of
    /// <paramref name="t"/> whose makers include the place's <paramref name="maker"/>, or -1 when it has none. Never another era's.
    /// </summary>
    public static int StyleFor(BlockType t, string maker) =>
        Array.FindIndex(t.Styles ?? new[] { t }, s => Array.IndexOf(s.Makers, maker) >= 0);

    /// <summary>What a place by <paramref name="maker"/> furnishes a room role with: each living fitting filling it and its style there.</summary>
    public IEnumerable<(BlockType Type, int Style)> Furnishing(string role, string maker) =>
        _types.Skip(1).Where(t => t.Living != null && Array.IndexOf(t.Living.Roles, role) >= 0)
            .Select(t => (t, StyleFor(t, maker))).Where(p => p.Item2 >= 0);

    /// <summary>What each room purpose needs of the living fittings in it (<see cref="RoomUse"/>), in the order they are tried.</summary>
    public readonly List<RoomUse> RoomUses = new();

    void LoadComponents(JsonElement root)
    {
        if (root.TryGetProperty("rooms", out JsonElement rooms)) RoomUses.AddRange(rooms.EnumerateArray().Select(RoomUse.Load));
        foreach (JsonElement c in root.GetProperty("components").EnumerateArray())
        {
            BlockType t = Common(c, BlockKind.Component);
            if (c.TryGetProperty("base", out JsonElement under))
            {
                // A plated component is its base under plates: the same shape, faces and work, its own hit points, armour and colour.
                BlockType b = Type(under.GetString());
                (t.Function, t.Power, t.Charge, t.ChargeSeconds, t.Size, t.Multi, t.Collide, t.Parts, t.GlowColor, t.Accent) = (b.Function, b.Power, b.Charge, b.ChargeSeconds, b.Size, b.Multi, b.Collide, b.Parts, b.GlowColor, b.Accent);
                (t.AttachFaces, t.Front, t.OutsideFaces) = (b.AttachFaces, b.Front, b.OutsideFaces);
                Seals(t, c);
                (t.Base, t.Plate, t.Plates) = (b, Str(c, "plate"), Int(c, "plates", 1));
                t.Cost = new Dictionary<string, int>(b.Cost) { [t.Plate] = t.Plates };
                Add(t);
                continue;
            }
            t.Function = Str(c, "function", "");
            t.Power = Num(c, "power", 0);
            t.Charge = Num(c, "charge", 0);
            t.ChargeSeconds = Num(c, "chargeSeconds", 0);
            if (t.Charge > 0 && t.ChargeSeconds <= 0) throw new InvalidDataException($"{t.Id}: a charge needs the seconds it is given out in (\"chargeSeconds\")");
            t.Thrust = Num(c, "thrust", 0);
            t.Storage = Num(c, "storage", 0);
            t.Cold = Num(c, "cold", 0);
            if (t.Cold < 0 || t.Cold >= 1 || (t.Cold > 0 && t.Storage <= 0)) throw new InvalidDataException($"{t.Id}: \"cold\" is the share of food's ageing it keeps, between 0 and 1, on a block that holds things");
            t.Torque = Num(c, "torque", 0);
            t.Lift = Num(c, "lift", 0);
            t.RideHeight = Num(c, "rideHeight", 0);
            t.LegLength = Num(c, "legLength", 0);
            t.Air = Num(c, "air", 0);
            t.Heal = Num(c, "heal", 0);
            if (c.TryGetProperty("group", out JsonElement group)) t.Group = group.GetString();
            if (c.TryGetProperty("page", out JsonElement page)) t.Page = page.GetString();
            if (c.TryGetProperty("seat", out JsonElement seat)) t.Seat = Vec(seat);
            if (c.TryGetProperty("eye", out JsonElement eye)) t.Eye = Vec(eye);
            if (c.TryGetProperty("size", out JsonElement size))
            {
                int[] n = size.EnumerateArray().Select(e => e.GetInt32()).ToArray();
                if (n.Length != 3 || n.Any(v => v < 1 || v > Footprint.MaxSize))
                    throw new InvalidDataException($"{t.Id}: size must be three whole cell counts from 1 to {Footprint.MaxSize}");
                t.Size = new Int3(n[0], n[1], n[2]);
                t.Multi = t.Size != Footprint.One;
            }
            t.AttachFaces = Faces(c, "attach", 0x3f);
            t.OutsideFaces = Faces(c, "outside", 0);
            t.BackFaces = Faces(c, "backs", 0);
            t.BackAnyFaces = Faces(c, "backsAny", 0);
            t.BacksStated = c.TryGetProperty("backs", out _) || t.BackAnyFaces != 0;
            t.Sky = Bool(c, "sky", false);
            if (c.TryGetProperty("front", out JsonElement front))
                t.Front = Dirs.TryParse(front.GetString(), out Dir d) ? d : throw new InvalidDataException($"{t.Id}: bad front '{front.GetString()}'");
            Seals(t, c);
            t.Collide = CollideOf(c, Collide.Cell);
            if (c.TryGetProperty("parts", out JsonElement parts))
                foreach (JsonElement p in parts.EnumerateArray())
                    t.Parts.Add(LoadPart(p));
            if (c.TryGetProperty("living", out JsonElement living)) t.Living = Living.Load(t, living);
            t.UseFaces = t.Living != null ? t.Living.Use.Aggregate(0, (f, d) => f | 1 << (int)d) : Faces(c, "use", 0);
            Add(t);
        }
    }

    /// <summary>
    /// What a component's faces seal: "airtight" as faces every cell takes ("all", "none" or a list), or, for a block spanning
    /// several cells, layer by layer along one axis ({"z": ["all", "all", "none"]}, one entry a cell layer: a thruster's body and
    /// nozzle). "airtightOpen" is a door's while open.
    /// </summary>
    static void Seals(BlockType t, JsonElement c)
    {
        t.SealStated = c.TryGetProperty("airtight", out JsonElement seal);
        t.AirtightCells = null;
        if (t.SealStated && seal.ValueKind == JsonValueKind.Object)
        {
            JsonProperty layers = seal.EnumerateObject().Single();
            int axis = AxisIndex(layers.Name);
            JsonElement[] each = layers.Value.EnumerateArray().ToArray();
            if (each.Length != Geometry.Get(t.Size.ToVector3(), axis))
                throw new InvalidDataException($"{t.Id}: airtight gives {each.Length} layers along {layers.Name} for {Geometry.Get(t.Size.ToVector3(), axis)} cells");
            t.AirtightCells = new byte[t.Cells];
            t.AirtightFaces = 0;
            foreach (Int3 cell in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
            {
                int mask = FaceList(each[(int)Geometry.Get(cell.ToVector3(), axis)]);
                t.AirtightCells[Footprint.CellIndex(t, cell)] = (byte)mask;
                t.AirtightFaces |= mask;
            }
        }
        else t.AirtightFaces = Faces(c, "airtight", 0);
        t.AirtightFacesOpen = Faces(c, "airtightOpen", t.AirtightFaces);
        t.Airtight = t.AirtightFaces != 0;
    }

    /// <summary>styles.json: each function's styles past A, in tile order.</summary>
    static Dictionary<string, JsonElement[]> LoadStyles(JsonElement root) =>
        root.GetProperty("styles").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.EnumerateArray().ToArray());

    /// <summary>
    /// A type's styles, from its own rows (by its id: each fabricator tier is its own machine), else its line's (its id less its tier) or its function's: A (itself), then each
    /// row's, each its own form and seal, and optionally its own collide and the faces it is held by ("attach"). A row's form is a drawn look (<see cref="Looks"/>,
    /// "look", optionally on its own "front"), whose seal comes from its shape unless stated, or its own "parts" (box units, so
    /// it fits every tier), whose seal ("airtight") is required. A row with A's id restyles the type itself, and comes first.
    /// True if it drew A.
    /// </summary>
    bool Restyle(BlockType t, JsonElement[] rows)
    {
        bool drawn = false;
        t.Given = t.Parts;
        t.SealGiven = t.AirtightCells != null;
        Dir? front = t.Front; // the type's own, before A's row may turn it: each row's look stands on it unless the row names its own
        var looks = new List<BlockType> { t };
        foreach (JsonElement r in rows)
        {
            string id = Str(r, "id");
            bool self = id == t.StyleId;
            if (self ? looks.Count > 1 : looks.Any(l => l.StyleId == id))
                throw new InvalidDataException($"{t.Function}: style '{id}' twice, or A's after another");
            BlockType s = self ? t : t.Restyled(id, Str(r, "name"), r.TryGetProperty("parts", out JsonElement parts) ? parts.EnumerateArray().Select(LoadPart).ToList() : new List<Part>());
            if (r.TryGetProperty("look", out JsonElement look))
            {
                Draw(s, r, look.GetString(), t, front);
                drawn |= self;
                // A joining fitting draws each of its forms, each its own seal and cover, on a copy of the style.
                if (t.FormCount > 1)
                    s.Forms = Enumerable.Range(0, t.FormCount).Select(f => f == 0 ? s : Draw(s.Restyled(s.StyleId, s.StyleName, new List<Part>()), r, look.GetString(), t, front, f)).ToArray();
            }
            else Seals(s, r);
            if (r.TryGetProperty("was", out JsonElement was)) s.StyleWas = was.EnumerateArray().Select(w => w.GetString()).ToArray();
            s.Collide = CollideOf(r, s.Collide);
            s.AttachFaces = Faces(r, "attach", s.AttachFaces);
            if (t.Living != null)
                s.Makers = r.TryGetProperty("makers", out JsonElement makers) && makers.GetArrayLength() > 0
                    ? makers.EnumerateArray().Select(m => m.GetString()).ToArray()
                    : throw new InvalidDataException($"{t.Function}: style '{id}' names no makers");
            foreach (BlockType form in s.Forms ?? Array.Empty<BlockType>()) (form.Collide, form.AttachFaces) = (s.Collide, s.AttachFaces);
            if (!self) looks.Add(s);
        }
        if (looks.Count * t.FormCount > _shapes.Count) throw new InvalidDataException($"{t.Function}: more styles and forms than the block's shape index holds");
        BlockType[] all = looks.ToArray();
        var order = Enumerable.Range(1, all.Length - 1).ToList();
        order.Insert(rows.Where(r => Str(r, "id") == t.StyleId).Select(r => Int(r, "tile", 0)).FirstOrDefault(), 0);
        t._order = order.ToArray();
        foreach (BlockType l in all.SelectMany(l => l.Forms ?? new[] { l })) l.Styles = all;
        return drawn;
    }

    /// <summary>
    /// A drawn look on a style: its parts and detail in place of any it had; its seal from its shape (<see cref="SealGeometry"/>)
    /// unless the row states one; and, unless it fills its box, it collides
    /// by its parts (a door keeps its own: its leaf comes and goes).
    /// </summary>
    static BlockType Draw(BlockType s, JsonElement r, string look, BlockType of, Dir? typeFront, int form = 0)
    {
        if (!Looks.Exists(look)) throw new InvalidDataException($"{s.Id}: no look '{look}'");
        bool none = r.TryGetProperty("front", out JsonElement f) && f.GetString() == "none"; // drawn on -z, but it faces nobody
        Dir front = f.ValueKind == JsonValueKind.String && !none
            ? Dirs.TryParse(f.GetString(), out Dir d) ? d : throw new InvalidDataException($"{s.Id}: bad front '{f.GetString()}'")
            : typeFront ?? Dir.NegZ;
        (s.Parts, s.Detail, s.Sides, s.Beam, s.Lens) = Looks.Make(look, s, front, form);
        s.Look = look;
        s.Front = none ? null : front;
        s.Redrawn();
        if (r.TryGetProperty("airtight", out _)) Seals(s, r);
        else if (!s.SealGiven)
        {
            byte[] cells = SealGeometry.Derive(s);
            s.AirtightCells = cells.All(m => m == cells[0]) ? null : cells;
            s.AirtightFaces = cells.Aggregate(0, (a, m) => a | m);
            s.Airtight = s.AirtightFaces != 0;
            s.SealStated = true;
        }
        bool fills = s.Parts.Any(p => p.Polygons.Count == 6 && Vector3.Distance(p.Min, new Vector3(-0.5f)) < 1e-4f && Vector3.Distance(p.Max, new Vector3(0.5f)) < 1e-4f);
        if (!fills && !s.IsDoor && of.Collide != Collide.None) s.Collide = Collide.Parts;
        return s;
    }

    static Part LoadPart(JsonElement p)
    {
        ShapePoint[] prism = p.TryGetProperty("prism", out JsonElement pr) ? PartPrism(pr) : null;
        var (min, max) = prism != null ? (prism.Select(q => q.P).Aggregate(Vector3.Min), prism.Select(q => q.P).Aggregate(Vector3.Max)) : Box(p.GetProperty("box"));
        var part = new Part
        {
            Min = min,
            Max = max,
            Style = Enum.Parse<PartStyle>(Str(p, "style", "body"), ignoreCase: true),
            ClosedOnly = Bool(p, "closedOnly", false),
            Bay = Bool(p, "bay", false),
            OnOnly = Str(p, "shown", "always") == "on",
            OffOnly = Str(p, "shown", "always") == "off",
            Finish = LoadFinish(p),
        };
        part.Polygons = prism != null ? Geometry.ConvexHull(prism.Select(q => q.P).ToList())
            : p.TryGetProperty("cylinder", out JsonElement axis) ? Geometry.Cylinder(AxisIndex(axis.GetString()), min, max, Int(p, "segments", 12))
            : Geometry.ConvexHull(Geometry.BoxPoints(min, max).ToList());
        if (prism != null) Geometry.Smooth(part.Polygons, prism); // (an arc of its profile shades round)
        return part;
    }

    /// <summary>
    /// A prism part's corners, in the shapes' prism format ({"prism": {"along": "z", "from": -0.07, "to": 0.07, "profile": [[x, y], ...]}},
    /// see <see cref="Prism"/>); a part is one convex piece, so its profile must be convex.
    /// </summary>
    static ShapePoint[] PartPrism(JsonElement e)
    {
        var pieces = Prism(e).ToList();
        if (pieces.Count != 1) throw new InvalidDataException($"a part's prism is one convex piece, not {pieces.Count}");
        return pieces[0];
    }

    /// <summary>A part's finish from its optional fields: color, accent, pattern, texture, metal, symbol, anim, speed, dark.</summary>
    static PartFinish LoadFinish(JsonElement p)
    {
        string[] keys = { "color", "accent", "pattern", "texture", "metal", "symbol", "anim", "dark" };
        if (!keys.Any(k => p.TryGetProperty(k, out _))) return null;
        var f = new PartFinish
        {
            Metal = Int(p, "metal", -1),
            Speed = Num(p, "speed", 0.5f),
            Dark = Bool(p, "dark", false),
        };
        if (p.TryGetProperty("color", out JsonElement c) && Paint.TryParseHex(c.GetString(), out uint cv)) f.Color = cv;
        if (p.TryGetProperty("accent", out JsonElement a) && Paint.TryParseHex(a.GetString(), out uint av)) f.Accent = av;
        if (p.TryGetProperty("pattern", out JsonElement pat))
            f.Pattern = pat.GetString() switch
            {
                "fine-hazard" => DetailPattern.FineHazard,
                "grille" => DetailPattern.Grille,
                var name => (int)Enum.Parse<Pattern>(name, ignoreCase: true),
            };
        if (p.TryGetProperty("texture", out JsonElement tex)) f.Texture = Enum.Parse<FaceTexture>(tex.GetString(), ignoreCase: true);
        if (p.TryGetProperty("symbol", out JsonElement sym)) f.Symbol = Enum.Parse<DeviceSymbol>(sym.GetString(), ignoreCase: true);
        if (p.TryGetProperty("anim", out JsonElement anim)) f.Anim = Enum.Parse<LightAnim>(anim.GetString(), ignoreCase: true);
        return f;
    }

    BlockType Common(JsonElement e, BlockKind kind)
    {
        var t = new BlockType
        {
            Id = Str(e, "id"),
            Kind = kind,
            Hp = Num(e, "hp"),
            Armor = Num(e, "armor", 0),
            Mass = Num(e, "mass"),
            Metal = (byte)Int(e, "metal", 0),
        };
        t.Name = Str(e, "name", t.Id);
        t.DamageLook = e.TryGetProperty("damageLook", out JsonElement look) ? Enum.Parse<DamageLook>(look.GetString(), ignoreCase: true) : DamageLook.Metal;
        if (e.TryGetProperty("resist", out JsonElement r))
            t.Resist = new Resist(Num(r, "kinetic", 0), Num(r, "explosive", 0), Num(r, "energy", 0));
        t.Color = Color(e, "color", 0xc9c3b4);
        t.Accent = Color(e, "accent", t.Accent);
        t.GlowColor = Color(e, "glow", t.GlowColor);
        if (e.TryGetProperty("texture", out JsonElement tex))
            t.Texture = Enum.Parse<FaceTexture>(tex.GetString(), ignoreCase: true);
        if (e.TryGetProperty("cost", out JsonElement cost))
            foreach (JsonProperty item in cost.EnumerateObject())
                t.Cost[item.Name] = item.Value.GetInt32();
        if (e.TryGetProperty("was", out JsonElement was))
            foreach (JsonElement old in was.EnumerateArray())
            {
                // An old id, or { "id", "shape" }: an old block that is this one in a shape.
                string id = old.ValueKind == JsonValueKind.Object ? Str(old, "id") : old.GetString();
                _was.Add((id, t.Id));
                if (old.ValueKind == JsonValueKind.Object) _wasShape[id] = Str(old, "shape");
            }
        return t;
    }

    void Add(BlockType t)
    {
        if (_typeById.ContainsKey(t.Id))
            throw new InvalidDataException($"duplicate block id '{t.Id}'");
        t.Index = _types.Count;
        _types.Add(t);
        _typeById[t.Id] = t;
    }

    // ---- Per-block numbers --------------------------------------------------------------

    /// <summary>A placed block's stats: hit points and mass scale with shape volume, armour and resistances don't.</summary>
    public BlockStats StatsFor(in Block b)
    {
        BlockType t = _types[b.Type];
        float volume = VolumeOf(b);
        return new BlockStats(t.Hp * volume, t.Armor, t.Resist, t.Mass * volume);
    }

    /// <summary>
    /// The materials a block is built from, returned when it is taken down: each by the shape's
    /// volume, never fewer than one. The core's mode never changes a recipe.
    /// </summary>
    public Dictionary<string, int> CostOf(in Block b)
    {
        float volume = VolumeOf(b);
        var cost = new Dictionary<string, int>();
        foreach (var (item, n) in _types[b.Type].Cost)
            cost[item] = Math.Max(1, (int)MathF.Round(n * volume, MidpointRounding.AwayFromZero));
        return cost;
    }

    // ---- JSON helpers ---------------------------------------------------------------------

    static string Str(JsonElement e, string name, string fallback = null) =>
        e.TryGetProperty(name, out JsonElement v) ? v.GetString() : fallback ?? throw new InvalidDataException($"missing '{name}'");

    static float Num(JsonElement e, string name, float? fallback = null) =>
        e.TryGetProperty(name, out JsonElement v) ? v.GetSingle() : fallback ?? throw new InvalidDataException($"missing '{name}'");

    static int Int(JsonElement e, string name, int fallback) =>
        e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : fallback;

    static bool Bool(JsonElement e, string name, bool fallback) =>
        e.TryGetProperty(name, out JsonElement v) ? v.GetBoolean() : fallback;

    static uint Color(JsonElement e, string name, uint fallback) =>
        e.TryGetProperty(name, out JsonElement v) && Paint.TryParseHex(v.GetString(), out uint c) ? c : fallback;

    static Vector3 Vec(JsonElement e)
    {
        float[] f = e.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        return new Vector3(f[0], f[1], f[2]);
    }

    static (Vector3 min, Vector3 max) Box(JsonElement e)
    {
        float[] f = e.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        return (new Vector3(f[0], f[1], f[2]), new Vector3(f[3], f[4], f[5]));
    }

    static Collide CollideOf(JsonElement e, Collide fallback) =>
        e.TryGetProperty("collide", out JsonElement v) ? v.GetString() switch { "none" => Collide.None, "parts" => Collide.Parts, _ => Collide.Cell } : fallback;

    static int AxisIndex(string axis) => axis switch { "x" => 0, "y" => 1, "z" => 2, _ => throw new InvalidDataException($"bad axis '{axis}'") };

    /// <summary>A face list: "all", "none" or local directions such as ["-y", "+z"].</summary>
    static int Faces(JsonElement e, string name, int fallback) => e.TryGetProperty(name, out JsonElement v) ? FaceList(v) : fallback;

    static int FaceList(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.String)
            return v.GetString() switch { "all" => 0x3f, "none" => 0, _ => throw new InvalidDataException($"bad face list '{v.GetString()}'") };
        int mask = 0;
        foreach (JsonElement f in v.EnumerateArray())
        {
            if (!Dirs.TryParse(f.GetString(), out Dir d)) throw new InvalidDataException($"bad face '{f.GetString()}'");
            mask |= 1 << (int)d;
        }
        return mask;
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{_types.Count - 1} block types, {_shapes.Count} shapes");
}

/// <summary>A placed block's numbers, after shape scaling.</summary>
public readonly record struct BlockStats(float MaxHp, float Armor, Resist Resist, float Mass);
