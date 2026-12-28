using System;
using System.Globalization;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// What covers a plated wall's face on the side a room sees: nothing, smooth sheets, heavy ones with a raised edge and a bolt at each corner, or smooth ones
/// that lie overhead along x and not along z. A floor has its steel plates under any of these, or carpet, which goes on a floor alone.
/// </summary>
public enum LiningKind : byte { None, Smooth, Heavy, Cross, Carpet }

/// <summary>
/// The covering on one face of a block: its kind, and where its sheets begin there, counted in cells from the structure's own grid.
/// Smooth sheets on a wall are 1 m wide, heavy ones 2; a level joint comes every 3 m. Overhead a sheet is 2 m by 4 m.
/// </summary>
public readonly record struct Lining(LiningKind Kind, int Across = 0, int Up = 0)
{
    /// <summary>How far a sheet stands out of its wall, in cells.</summary>
    public const float Out = 0.03f;

    /// <summary>Whether this kind of covering goes on a side facing that way: carpet on a floor alone.</summary>
    public static bool Suits(LiningKind kind, Dir d) => kind != LiningKind.Carpet || d == Dir.PosY;
}

/// <summary>
/// The coverings of a block's six faces, six bits each, kept in its record: none is 0, so a structure saved before there were any reads
/// as it was. The plating behind keeps its hits, its seal and its colliders; a covering is only how the face is drawn, and takes the face's paint.
/// </summary>
public readonly record struct Linings(ulong Bits)
{
    public bool None => Bits == 0;

    public Lining this[Dir d]
    {
        get { ulong b = Bits >> 6 * (int)d; return new((LiningKind)(b & 7), (int)(b >> 3 & 1), (int)(b >> 4 & 3)); }
    }

    public Linings With(Dir d, Lining l)
    {
        ulong b = l.Kind == LiningKind.None ? 0 : (ulong)l.Kind | (ulong)(l.Across & 1) << 3 | (ulong)(l.Up & 3) << 4;
        int at = 6 * (int)d;
        return new(Bits & ~(63ul << at) | b << at);
    }

    const string Letters = "-shck", Sides = "+x-x+y-y+z-z";

    /// <summary>As a blueprint writes it: each covered face, its kind's letter and where its sheets begin: "+z:h02,-y:s10"; a carpet, which has no sheets, "+y:k00".</summary>
    public string Text()
    {
        Linings self = this;
        return string.Join(",", Dirs.All.Where(d => self[d].Kind != LiningKind.None).Select(d => $"{Sides.Substring(2 * (int)d, 2)}:{Letters[(int)self[d].Kind]}{self[d].Across}{self[d].Up}"));
    }

    public static bool TryParse(string text, out Linings linings)
    {
        Linings read = linings = default;
        foreach (string f in text.Split(','))
        {
            int side = f.Length == 6 && f[2] == ':' ? Sides.IndexOf(f[..2], StringComparison.Ordinal) : -1, kind = side < 0 ? -1 : Letters.IndexOf(f[3]);
            if (side < 0 || side % 2 != 0 || kind <= 0 || f[4] is not ('0' or '1') || f[5] is < '0' or > '3' || !Lining.Suits((LiningKind)kind, (Dir)(side / 2))) return false;
            read = read.With((Dir)(side / 2), new Lining((LiningKind)kind, f[4] - '0', f[5] - '0'));
        }
        linings = read;
        return true;
    }
}

public sealed partial class Structure
{
    bool _lined;

    /// <summary>Whether any block's face was ever covered here: the mesher asks no face about its covering where none was.</summary>
    public bool AnyLined => _lined;

    /// <summary>How far a face's covering stands out of it, metres: what hangs on the wall hangs on the covering.</summary>
    public float LiningOut(Int3 p, Dir d) => LiningAt(p, d).Kind == LiningKind.None ? 0f : Lining.Out * Grid.CellSize;

    /// <summary>The covering on a cell's face, none where nothing stands.</summary>
    public Lining LiningAt(Int3 p, Dir d) => _lined ? RecordAt(p).Lined[d] : default;

    /// <summary>Whether this side of what stands here takes a covering.</summary>
    public bool TakesLining(Int3 p, Dir d) => TryGet(p, out Block b) && !b.IsFiller && TakesLining(b, d);

    /// <summary>
    /// The one rule for what is covered, a side at a time: any side of a plated block that isn't glass (a post's, a slope's or a beam's by the side
    /// each of its faces takes its paint by), and a closed side of a device that fills its cell and is held by more than its back (a lamp set
    /// into a ceiling, all but the side its light leaves by).
    /// </summary>
    bool TakesLining(in Block b, Dir d)
    {
        BlockType t = Catalogue.Types[b.Type];
        if (t.IsArmor) return !t.Transparent && (Catalogue.Shapes[b.Shape] is var shape && shape.IsCube || shape.HasSide(b.Rot, d));
        BlockType look = LookOf(b);
        return !look.Multi && look.MountFaces == 0 && look.AttachFaces != 0x3f && BlockType.Has(look.AttachFaces, Orientations.ToLocal(b.Rot, d)) && Occludes(b, d);
    }

    /// <summary>Whether this side takes that kind: carpet goes on a flat floor alone, no slope.</summary>
    public bool TakesLining(Int3 p, Dir d, LiningKind kind) => TryGet(p, out Block b) && !b.IsFiller && TakesLining(b, d, kind);

    bool TakesLining(in Block b, Dir d, LiningKind kind) => TakesLining(b, d) && Lining.Suits(kind, d) && (kind != LiningKind.Carpet || !Catalogue.Types[b.Type].IsArmor || Catalogue.Shapes[b.Shape].IsCube);

    /// <summary>Covers a side, or bares it. False where the side takes none, or not that kind.</summary>
    public bool SetLining(Int3 p, Dir d, Lining lining)
    {
        if (!TryGet(p, out Block b) || b.IsFiller) return false;
        BlockRecord r = RecordAt(p);
        return SetRecord(p, r with { Lined = r.Lined.With(d, lining) }) && RecordAt(p).Lined[d].Kind == lining.Kind;
    }
}
