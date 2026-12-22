using System.Collections.Generic;

namespace GalHack.Structures;

/// <summary>
/// A deco piece set on a structure: which piece, the cell it was set in and the side it stands on (up on a floor, down from a ceiling,
/// outward from a wall), how it is turned, and the paint on its six sides (its own frame's, palette slots as a block's). No block: it
/// takes no part in what the structure does, and the game stands its model there. A blueprint keeps it on a line of its own.
/// </summary>
public sealed class DecoRecord
{
    public string Piece;
    public Int3 At;
    /// <summary>Which way it stands out of what it was set on.</summary>
    public Dir On = Dir.PosY;
    /// <summary>Quarter turns, 0 to 3 (a wall piece always faces out).</summary>
    public int Turns;
    public FacePaint Paint;

    public DecoRecord Copy() => (DecoRecord)MemberwiseClone();
}

public sealed partial class Structure
{
    /// <summary>The deco pieces set on it.</summary>
    public readonly List<DecoRecord> Decos = new();
}
