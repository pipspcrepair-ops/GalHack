using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// A sign of the game's set (signs/ on the docs branch) painted on a flat piece of a look (F8; owner, 30 Nov: "this should be a
/// texture, too"): its picture's place in its block's own frame, in true metres from the block's middle. It belongs to the look, not
/// to where a block stands, so every block of one look has the same. Laid by <see cref="Looks.Sheet.Sign"/> and <see cref="Looks.Sheet.Rec.Sign"/>.
/// </summary>
public sealed class Sign
{
    /// <summary>The sign's name in the set: its picture's file.</summary>
    public readonly string Name;
    /// <summary>The picture's place among those the looks name (<see cref="Named"/>).</summary>
    public readonly int Layer;
    /// <summary>The middle of the picture, and the ways across it (to its right as read) and up it, each a unit long.</summary>
    public readonly Vector3 Middle, Across, Up;
    /// <summary>How wide and high it is, true metres.</summary>
    public readonly float Size;

    /// <summary>The picture facing <paramref name="facing"/>, its right to a reader's right whatever frame it was laid in, so it is never mirrored.</summary>
    internal Sign(string name, Vector3 middle, Vector3 up, Vector3 facing, float size)
    {
        (Name, Middle, Across, Up, Size) = (name, middle, Vector3.Cross(up, facing), up, size);
        lock (All)
        {
            Layer = All.IndexOf(name);
            if (Layer >= 0) return;
            Layer = All.Count;
            All.Add(name);
        }
    }

    static readonly List<string> All = new();

    /// <summary>Every sign the looks name, each once, in <see cref="Layer"/>'s order: the pictures the blocks' material holds.</summary>
    public static string[] Named { get { lock (All) return All.ToArray(); } }

    /// <summary>Where a point of the block (its own −0.5..0.5 box) lies on the picture: 0 to 1 from its left, and down from its top.</summary>
    public Vector2 On(Vector3 point, Int3 block)
    {
        Vector3 from = point * block.ToVector3() - Middle;
        return new Vector2(Vector3.Dot(from, Across), -Vector3.Dot(from, Up)) / Size + new Vector2(0.5f);
    }

    /// <summary>The picture's outline in the block's own box.</summary>
    internal Vector3[] Outline(Int3 block)
    {
        Vector3 a = Across * (Size / 2), u = Up * (Size / 2), size = block.ToVector3();
        return new[] { (Middle - a - u) / size, (Middle + a - u) / size, (Middle + a + u) / size, (Middle - a + u) / size };
    }
}
