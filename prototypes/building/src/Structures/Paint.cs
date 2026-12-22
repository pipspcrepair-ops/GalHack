using System;
using System.Collections.Generic;
using System.Globalization;

namespace GalHack.Structures;

public enum Pattern : byte { None, Stripes, Chevrons, Checker, Hazard }

/// <summary>A device part's own surface finish: panel seams, plain, riveted plates or ribs. Armour never takes one: its surface is its plating's.</summary>
public enum FaceTexture : byte { Panel, Smooth, Plates, Ribbed }

/// <summary>
/// A coat over a face's plating: a base colour, an accent colour for the pattern and stencil
/// and a grime level (0 clean to 3 filthy). The plating keeps the surface (its plates, seams and
/// bevels shade the coat). Colours are 0xRRGGBB. A stencil is a digit ('0'..'9'), one of <see cref="Stencils"/>, or 0 for
/// none, upright as its face is seen or turned (<see cref="StencilTurn"/>). Paint is a value: identical paints share one palette slot.
/// </summary>
public readonly record struct Paint(uint Base, uint Accent, Pattern Pattern, ushort Stencil, byte Grime)
{
    /// <summary>Quarter turns the stencil lies clockwise from upright, 0 to 3: the set's one arrow points any way. A digit always stands.</summary>
    public byte StencilTurn { get; init; }

    /// <summary>Set for glowing paint: the colour, second colour, mode, speed and offset it lights with (the paint's Base is ignored for the glow). A lit paint has no pattern or stencil.</summary>
    public LightSettings? Lamp { get; init; }
    public LampShape Shape { get; init; }
    public bool IsLamp => Lamp != null && Shape != LampShape.None;

    /// <summary>Glowing paint: a face, strip, panel or border lit with these settings.</summary>
    public static Paint Lit(LampShape shape, LightSettings settings) =>
        new(settings.Color, DefaultAccent, Pattern.None, 0, 0) { Lamp = settings, Shape = shape };

    public const uint DefaultAccent = 0x2b2d42;

    public static Paint Solid(uint color) => new(color, DefaultAccent, Pattern.None, 0, 0);

    public Paint WithPattern(Pattern p, uint accent) => this with { Pattern = p, Accent = accent };
    public Paint WithStencil(char c, uint accent) => this with { Stencil = c, StencilTurn = 0, Accent = accent };

    /// <summary>With one of <see cref="Stencils"/>, by its name.</summary>
    public Paint WithStencil(string name, uint accent, int turn = 0) =>
        this with { Stencil = Stencils.Named(name), StencilTurn = (byte)(Stencils.Named(name) < Stencils.First ? 0 : turn & 3), Accent = accent };

    public static string Hex(uint c) => c.ToString("x6", CultureInfo.InvariantCulture);

    public static bool TryParseHex(string s, out uint c)
    {
        c = 0;
        s = s.TrimStart('#');
        return s.Length == 6 && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out c);
    }
}

/// <summary>
/// A structure's paints. Faces store a slot number, so a block costs 12 bytes of paint however
/// fancy its livery. Slot 0 means unpainted: the face shows its plating's own colour. Painted or
/// not, the plating's surface shows, so upgrading iron to hardened changes the plates of every face.
/// </summary>
public sealed class PaintPalette
{
    readonly List<Paint> _paints = new() { default };
    readonly List<string> _names = new() { "-" };
    readonly Dictionary<Paint, ushort> _bySlot = new();
    readonly Dictionary<string, ushort> _byName = new(StringComparer.Ordinal);

    public int Count => _paints.Count;
    public Paint this[ushort slot] => _paints[slot];
    public string NameOf(ushort slot) => _names[slot];
    public bool TryFind(string name, out ushort slot) => _byName.TryGetValue(name, out slot);

    /// <summary>The slot for a paint, adding it if new. A name is only used for a new slot.</summary>
    public ushort Intern(Paint paint, string name = null)
    {
        if (_bySlot.TryGetValue(paint, out ushort slot)) return slot;
        if (_paints.Count >= ushort.MaxValue) throw new InvalidOperationException("too many paints in one structure");
        slot = (ushort)_paints.Count;
        name = UniqueName(string.IsNullOrEmpty(name) ? $"p{slot}" : name);
        _paints.Add(paint);
        _names.Add(name);
        _bySlot[paint] = slot;
        _byName[name] = slot;
        return slot;
    }

    string UniqueName(string name)
    {
        if (!_byName.ContainsKey(name) && name != "-") return name;
        for (int i = 2; ; i++)
            if (!_byName.ContainsKey($"{name}{i}")) return $"{name}{i}";
    }
}

/// <summary>A palette slot for each of a block's six faces, indexed by <see cref="Dir"/>.</summary>
public struct FacePaint : IEquatable<FacePaint>
{
    public ushort PX, NX, PY, NY, PZ, NZ;

    public static FacePaint All(ushort slot) => new() { PX = slot, NX = slot, PY = slot, NY = slot, PZ = slot, NZ = slot };

    public ushort this[Dir d]
    {
        readonly get => d switch { Dir.PosX => PX, Dir.NegX => NX, Dir.PosY => PY, Dir.NegY => NY, Dir.PosZ => PZ, _ => NZ };
        set
        {
            switch (d)
            {
                case Dir.PosX: PX = value; break;
                case Dir.NegX: NX = value; break;
                case Dir.PosY: PY = value; break;
                case Dir.NegY: NY = value; break;
                case Dir.PosZ: PZ = value; break;
                default: NZ = value; break;
            }
        }
    }

    public readonly bool Uniform => PX == NX && PX == PY && PX == NY && PX == PZ && PX == NZ;

    public readonly bool Equals(FacePaint o) =>
        PX == o.PX && NX == o.NX && PY == o.PY && NY == o.NY && PZ == o.PZ && NZ == o.NZ;
    public override readonly bool Equals(object obj) => obj is FacePaint o && Equals(o);
    public override readonly int GetHashCode() => HashCode.Combine(PX, NX, PY, NY, PZ, NZ);
}
