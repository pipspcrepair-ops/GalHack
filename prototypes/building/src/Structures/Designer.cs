using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GalHack.Structures;

/// <summary>
/// Writes blueprints from short descriptions instead of hand-typed cells: boxes of blocks, rooms
/// carved out of them, devices set by the corner of their footprint, doors across their doorways,
/// thrusters by the way they push. It builds a real <see cref="Structure"/> on the catalogue it is
/// given, so a device's size and turn come from the data, and writes it in the canonical text
/// (<see cref="Blueprint.Save"/>) under a header. The stock set (slice/tests/BlueprintSet.cs) is
/// written with it; the blueprint test checks what comes out.
/// </summary>
public sealed class Designer
{
    public readonly Structure S;
    readonly Catalogue _cat;

    public Designer(Catalogue catalogue, string name, CoreMode mode)
    {
        _cat = catalogue;
        S = new Structure(catalogue) { Name = name, Mode = mode };
    }

    /// <summary>A named paint, its palette slot.</summary>
    public ushort Paint(string name, Paint paint) => S.Palette.Intern(paint, name);

    /// <summary>The turn whose up and forward (-z) point these ways, as a blueprint writes it ("+y-z").</summary>
    public static string Rot(Dir up, Dir forward) => up.Name() + forward.Name();

    static (Int3, Int3) Order(Int3 a, Int3 b) => (Int3.Min(a, b), Int3.Max(a, b));

    /// <summary>Every cell of a box, corners inclusive, in either order.</summary>
    public static IEnumerable<Int3> Cells(Int3 a, Int3 b)
    {
        var (lo, hi) = Order(a, b);
        for (int y = lo.Y; y <= hi.Y; y++)
            for (int z = lo.Z; z <= hi.Z; z++)
                for (int x = lo.X; x <= hi.X; x++)
                    yield return new Int3(x, y, z);
    }

    /// <summary>Fills a box with one block (armour in a shape, or one-cell parts), all faces in one paint.</summary>
    public Designer Fill(Int3 a, Int3 b, string type, ushort paint = 0, string shape = null, string rot = null)
    {
        BlockType t = _cat.Type(type);
        ShapeDef sh = shape != null ? _cat.Shape(shape) : null;
        int r = Turn(rot);
        foreach (Int3 p in Cells(a, b))
        {
            Take(p, type);
            Block block = Building.Make(S, t, sh, r);
            block.Paint = FacePaint.All(paint);
            S.Set(p, block);
        }
        return this;
    }

    /// <summary>Clears a box (every block with a cell in it goes whole).</summary>
    public Designer Carve(Int3 a, Int3 b)
    {
        foreach (Int3 p in Cells(a, b))
        {
            Take(p, "carve");
            S.Clear(p);
        }
        return this;
    }

    /// <summary>
    /// A room: a box of one block with its inside carved out, so its floor, walls and roof are one
    /// cell thick round the clear space between <paramref name="a"/> and <paramref name="b"/>.
    /// The floor's top face takes <paramref name="floor"/>, the inner wall faces <paramref name="inner"/>.
    /// </summary>
    public Designer Room(Int3 a, Int3 b, string type, ushort outer, ushort inner, ushort floor)
    {
        var (lo, hi) = Order(a, b);
        Int3 one = new(1, 1, 1);
        Fill(lo - one, hi + one, type, outer).Carve(lo, hi);
        Face(new Int3(lo.X, lo.Y - 1, lo.Z), new Int3(hi.X, lo.Y - 1, hi.Z), Dir.PosY, floor);
        Face(new Int3(lo.X, hi.Y + 1, lo.Z), new Int3(hi.X, hi.Y + 1, hi.Z), Dir.NegY, inner);
        Face(new Int3(lo.X - 1, lo.Y, lo.Z), new Int3(lo.X - 1, hi.Y, hi.Z), Dir.PosX, inner);
        Face(new Int3(hi.X + 1, lo.Y, lo.Z), new Int3(hi.X + 1, hi.Y, hi.Z), Dir.NegX, inner);
        Face(new Int3(lo.X, lo.Y, lo.Z - 1), new Int3(hi.X, hi.Y, lo.Z - 1), Dir.PosZ, inner);
        return Face(new Int3(lo.X, lo.Y, hi.Z + 1), new Int3(hi.X, hi.Y, hi.Z + 1), Dir.NegZ, inner);
    }

    /// <summary>A run of slopes whose sloped face looks up (or down, <paramref name="under"/>) and out toward the horizontal <paramref name="face"/>.</summary>
    public Designer Slope(Int3 a, Int3 b, string type, ushort paint, Dir face, bool under = false) =>
        Fill(a, b, type, paint, "slope", Rot(under ? Dir.NegY : Dir.PosY, face));

    /// <summary>A column of vertical chamfers cutting off the corner that faces <paramref name="sx"/> and <paramref name="sz"/> (a 45 degree edge in plan).</summary>
    public Designer Chamfer(Int3 a, Int3 b, string type, ushort paint, Dir sx, Dir sz) =>
        Fill(a, b, type, paint, "slope", Rot(sx, sz));

    readonly List<(Int3 lo, Int3 hi)> _voids = new();

    /// <summary>Clears a box that is a room's air, to be lined by <see cref="Lining"/> (a floor and wall finish on whatever bounds it).</summary>
    public Designer Hollow(Int3 a, Int3 b)
    {
        _voids.Add(Order(a, b));
        return Carve(a, b);
    }

    /// <summary>Paints the faces of armour that look into every hollow: <paramref name="floor"/> on what lies under it, <paramref name="inner"/> on the rest.</summary>
    public Designer Lining(ushort inner, ushort floor)
    {
        foreach (var (lo, hi) in _voids)
            foreach (Int3 c in Cells(lo, hi))
            {
                if (S.TryGet(c, out _)) continue;
                foreach (Dir f in Dirs.All)
                    if (S.TryGet(c + f.Vec(), out Block nb) && !nb.IsFiller && S.TypeOf(nb).IsArmor)
                    {
                        nb.Paint[f.Opposite()] = f == Dir.NegY ? floor : inner;
                        S.Set(c + f.Vec(), nb);
                    }
            }
        return this;
    }

    /// <summary>Paints one face of every armour block in a box (a floor's finish, a stripe).</summary>
    public Designer Face(Int3 a, Int3 b, Dir face, ushort paint)
    {
        foreach (Int3 p in Cells(a, b))
            if (S.TryGet(p, out Block block) && !block.IsFiller && S.TypeOf(block).IsArmor)
            {
                block.Paint[face] = paint;
                S.Set(p, block);
            }
        return this;
    }

    /// <summary>
    /// A device with its turned footprint's low corner at <paramref name="corner"/>: whatever was in
    /// its cells goes. Returns its anchor (where the blueprint writes it).
    /// </summary>
    public Int3 Put(string type, Int3 corner, string rot = null, ushort paint = 0)
    {
        BlockType t = _cat.Type(type);
        int r = Turn(rot);
        Int3 anchor = Footprint.AnchorFor(t, r, corner);
        foreach (Int3 c in Footprint.Cells(anchor, t, r))
        {
            Take(c, type);
            S.Clear(c);
        }
        Block block = Building.Make(S, t, null, r);
        block.Paint = FacePaint.All(paint);
        S.Set(anchor, block);
        return anchor;
    }

    /// <summary>A thruster pushing the structure toward <paramref name="push"/>; its exhaust (and any length it has) points the other way.</summary>
    public Int3 Thruster(string type, Int3 corner, Dir push) =>
        Put(type, corner, Rot(push.Axis() == 1 ? Dir.PosZ : Dir.PosY, push));

    /// <summary>A door across its doorway: the leaf spans the wall, <paramref name="through"/> is the way you walk through it.</summary>
    public Int3 Door(string type, Int3 corner, Dir through) => Put(type, corner, Rot(Dir.PosY, through));

    /// <summary>A stair rising toward <paramref name="up"/>: armour (iron-plated unless said) in the stairs shape, two 0.5 m steps a cell.</summary>
    public Int3 Stairs(Int3 at, Dir up, ushort paint = 0, string type = "iron-plated")
    {
        Fill(at, at, type, paint, "stairs", Rot(Dir.PosY, up.Opposite()));
        return at;
    }

    /// <summary>A part that hangs on a face by its back (+z): a light on a ceiling or wall, a ladder.</summary>
    public Int3 Mount(string type, Int3 at, Dir onto) => Put(type, at, Rot(onto.Axis() == 1 ? Dir.PosZ : Dir.PosY, onto.Opposite()));

    readonly List<string> _lost = new();

    /// <summary>
    /// Notes a device (anything but armour) a later fill, carve or put is about to take away: a design that loses one is wrong, and
    /// <see cref="Text"/> refuses it (a device grown by T7.34 once took the Tank's, Frigate's and Tender's generators out silently).
    /// </summary>
    void Take(Int3 c, string by)
    {
        if (S.TryGetBlock(c, out Int3 at, out Block old) && !S.TypeOf(old).IsArmor) _lost.Add($"{S.TypeOf(old).Id} at {at} (by {by} at {c})");
    }

    int Turn(string rot)
    {
        if (rot == null) return Orientations.Identity;
        if (!Orientations.TryParse(rot, out int r)) throw new ArgumentException($"bad turn '{rot}'");
        return r;
    }

    /// <summary>When set, <see cref="Text"/> first caps every open ramp side (see <see cref="Cap"/>).</summary>
    public bool Seal;

    /// <summary>Told which cells took a frame block (the blueprint test prints them).</summary>
    public static System.Action<string> OnFrames;

    /// <summary>Space a design keeps empty for what it carries (a hangar's bay): nothing added after, such as a capacitor bank, goes in it.</summary>
    public readonly HashSet<Int3> Bays = new();

    public Designer Bay(Int3 a, Int3 b)
    {
        Bays.UnionWith(Cells(a, b));
        return this;
    }

    /// <summary>The cells where <see cref="Cap"/> closed a ramp end with a plain block for want of a piece that carries the line on.</summary>
    public readonly List<Int3> Frames = new();

    /// <summary>The cells kept clear round a structure's doors, stairs, ladders and chairs, and along its thrusters' and hover plates' exhaust (5 cells).</summary>
    public static HashSet<Int3> Keep(Structure s)
    {
        var keep = new HashSet<Int3>();
        foreach (var (p, b) in s.Blocks())
        {
            BlockType t = s.TypeOf(b);
            bool stairs = t.IsArmor && s.ShapeOf(b).IsStairs;
            if (t.IsDoor || stairs || t.IsLadder || t.IsCommandChair)
            {
                int r = stairs || t.IsCommandChair ? 1 : 2;
                foreach (Int3 c in s.CellsOf(p, b))
                    foreach (Int3 o in Cells(c - new Int3(r, r, r), c + new Int3(r, r, r))) keep.Add(o);
            }
            bool jet = t.IsThruster || t.Function == "hover";
            if (!jet) continue;
            Dir away = Orientations.ToWorld(b.Rot, t.IsThruster ? Dir.PosZ : Dir.NegY);
            foreach (Int3 c in s.CellsOf(p, b))
                for (int k = 1; k <= 5; k++) keep.Add(c + away.Vec() * k);
        }
        return keep;
    }

    /// <summary>
    /// Fills each open triangular ramp side that looks onto outside air with the corner, inverted corner, slope or 1:2 slope, in
    /// whatever turn, whose own face matches it exactly and that leaves the fewest open sides, until none are left or no piece
    /// helps. Cells near doors, stairs and ladders and in line with an exhaust are left clear.
    /// </summary>
    public Designer Cap()
    {
        HashSet<Int3> keep = Keep(S);
        string[] shapes = { "corner", "invcorner", "slope", "slope-2-low" };
        // Each other open side takes the piece whose face matches it, chained up to five deep, when that leaves fewer open sides.
        var whole = System.Diagnostics.Stopwatch.StartNew();
        var faceClock = System.Diagnostics.Stopwatch.StartNew();
        // Bounded: a face gets a quarter of a second and the whole blueprint two; what is not filled by then stays open and is counted.
        bool Spent() => faceClock.ElapsedMilliseconds > 250 || whole.ElapsedMilliseconds > 2000;
        bool Close(Int3 pos, Dir face, int depth, int baseline)
        {
            if (Spent()) return false;
            Int3 cell = pos + face.Vec();
            // A filler is flush with the hull: it sits against at least two blocks, never alone on the end of a ramp.
            if (keep.Contains(cell) || S.Has(cell) || Dirs.All.Count(d => S.Has(cell + d.Vec())) < 2 || !S.TryGet(pos, out Block src)) return false;
            var outline = Notches.Outline(S, src, face);
            foreach (string name in shapes)
                for (int r = 0; r < Orientations.Count; r++)
                {
                    Block cand = Building.Make(S, S.TypeOf(src), _cat.Shape(name), r);
                    if (!Notches.Outline(S, cand, face.Opposite()).SequenceEqual(outline)) continue;
                    cand.Paint = src.Paint;
                    S.Set(cell, cand);
                    var now = Notches.Open(S);
                    if (now.Count < baseline) return true;
                    if (depth > 0 && !Spent() && now.Where(n => n.pos == cell).ToList().Any(n => Close(n.pos, n.face, depth - 1, baseline))) return true;
                    S.Clear(cell);
                }
            // Failing a piece that carries the line on, a plain block beside it closes the side (a frame).
            Block cube = Building.Make(S, S.TypeOf(src), _cat.Cube, Orientations.Identity);
            cube.Paint = src.Paint;
            S.Set(cell, cube);
            if (Notches.Open(S).Count < baseline)
            {
                Frames.Add(cell);
                return true;
            }
            S.Clear(cell);
            return false;
        }
        var failed = new HashSet<(Int3, Dir)>();
        for (int guard = 0; guard < 600; guard++)
        {
            var open = Notches.Open(S);
            bool progress = false;
            foreach (var n in open)
            {
                if (failed.Contains(n)) continue;
                if (whole.ElapsedMilliseconds > 2000) break;
                faceClock.Restart();
                if (Close(n.pos, n.face, 4, open.Count)) { progress = true; break; }
                failed.Add(n);
            }
            if (!progress) break;
        }
        return this;
    }

    /// <summary>The blueprint's text: the description as comments, then the canonical blocks; a design the placement check refuses throws.</summary>
    public string Text(string description)
    {
        if (_lost.Count > 0) throw new InvalidOperationException($"{S.Name} loses {_lost.Count} device(s) it placed: {string.Join("; ", _lost)}");
        if (Seal)
        {
            Cap();
            if (Frames.Count > 0) OnFrames?.Invoke($"{S.Name}: {string.Join("; ", Frames)}");
        }
        Building.Legal(S);
        var sb = new StringBuilder();
        foreach (string line in description.Trim().Split('\n')) sb.Append("# ").Append(line.Trim()).Append('\n');
        sb.Append("# Written by slice/tests/BlueprintSet.cs (Designer); regenerate rather than edit.\n");
        return sb.Append(Blueprint.Save(S)).ToString();
    }
}
