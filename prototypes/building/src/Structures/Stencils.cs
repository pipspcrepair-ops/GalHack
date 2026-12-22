using System;
using System.Collections.Generic;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// The one catalogue of what can be stencilled on a face, by name (F37; owner, 22 Dec: "We should use signs to indicate where things
/// are located in the interior"): the sign set's symbols, its arrow with them, the counted marks, the deck and zone markers, and the corner, T and cross that join their lines. Each is
/// one flat colour, the paint's second, a metre across. Their masks are one sheet, shared/Signs/stencils.png, a cell each in this
/// order, drawn by shared/Signs/stencils.py from this file's list: run it when a name joins. A paint names a stencil in blueprints and
/// saves, so the order may change.
/// </summary>
public static class Stencils
{
    /// <summary>The sign set's symbols (signs/svg-stencil on the docs branch), by their signs' names.</summary>
    const string Signs = @"
        airlock ammo_store armoury arrow avalanche biohazard bulkhead cells clone cold_store command comms contaminated contamination
        crash cryo decontamination deep_drop deep_water do_not_open docking dust_storm evacuation exit explosives extreme_cold
        extreme_heat falling_debris fire flood food_store fuel galley generator geyser gravity_anomaly gravity_on hangar hazard
        healing_booth high_radiation high_voltage high_wind hull_breach lab ladder landing_pad laser lava life_support lift lounge maintenance
        medical mines moving_machinery no_air no_gravity ore pressurised quarters quicksand radiation ready_room recycler restricted rockfall sealed
        seismic sinkhole stairs storage storm storm_shelter suit teleporter terminal thin_ice tornado toxic_air trade_post unstable
        venom_plant washroom water wildlife workshop";

    /// <summary>What joins a plain band's lines (cobalt_main) on a floor: a corner from its right side to its foot, a T from side to side with its stem at its foot, and a cross.</summary>
    const string Joins = "line_corner line_t line_cross";

    /// <summary>The wings a deck marker's band can be of, each a pattern of its own: a stencil has no colour to tell them by.</summary>
    const string Wings = "cobalt orange yellow green magenta white";

    /// <summary>How far one row of marks counts: two blocks of five and four bars.</summary>
    public const int MostMarks = 14;

    /// <summary>A stencil's number in a <see cref="Paint"/>: this and its place in <see cref="Names"/>. Below it a stencil is a digit, '0' to '9'.</summary>
    public const int First = 256;

    /// <summary>Every stencil but the digits: the signs, <c>count_1</c> to <c>count_14</c>, the lines' joins, then each wing's <c>cobalt_main</c>, <c>cobalt_up1</c> … <c>cobalt_down14</c>.</summary>
    public static readonly IReadOnlyList<string> Names = Array.AsReadOnly(Listed().ToArray());

    static readonly IReadOnlyDictionary<string, ushort> ByName = Names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => (ushort)(First + x.i), StringComparer.Ordinal);

    static IEnumerable<string> Listed()
    {
        foreach (string sign in Signs.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)) yield return sign;
        for (int n = 1; n <= MostMarks; n++) yield return $"count_{n}";
        foreach (string join in Joins.Split(' ')) yield return join;
        foreach (string wing in Wings.Split(' '))
        {
            yield return $"{wing}_main";
            for (int n = 1; n <= MostMarks; n++) yield return $"{wing}_up{n}";
            for (int n = 1; n <= MostMarks; n++) yield return $"{wing}_down{n}";
        }
    }

    public static bool TryFind(string name, out ushort stencil)
    {
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) { stencil = name[0]; return true; }
        return ByName.TryGetValue(name, out stencil);
    }

    public static ushort Named(string name) => TryFind(name, out ushort s) ? s : throw new ArgumentException($"no stencil '{name}'");

    public static string NameOf(ushort stencil) => stencil >= First ? Names[stencil - First] : ((char)stencil).ToString();

    /// <summary>A count in our counted marks (owner, 15 Dec), 1 to <see cref="MostMarks"/>.</summary>
    public static ushort Count(int n) => Named($"count_{n}");
}
