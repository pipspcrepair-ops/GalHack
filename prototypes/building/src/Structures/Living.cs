using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GalHack.Structures;

/// <summary>How a living fitting joins like neighbours (<see cref="Joins"/>).</summary>
public enum JoinKind { None, Run, Stack, Corner }

/// <summary>
/// A living fitting's rules, from its data's "living" object (T7.40): the room roles it fills (what a room reads for its purpose),
/// the faces it is used from, and how it joins like neighbours: "run" side by side (benches, lockers, shelves, basins, curtains,
/// wall screens), "stack" one on another (beds, up to <see cref="Most"/>), "corner" in a run that also turns an L (counters,
/// desks). Like means the same <see cref="With"/> key and style. Flavour only: no storage, power or job.
/// </summary>
public sealed class Living
{
    public string[] Roles = Array.Empty<string>();
    /// <summary>The faces it is used from, in the type's frame (a bed's side, a counter's front).</summary>
    public Dir[] Use = Array.Empty<Dir>();
    public JoinKind Join;
    /// <summary>What it joins with: its function unless the data names a key (a sink and a hob are counters in a run).</summary>
    public string With;
    /// <summary>A stack's most levels.</summary>
    public int Most = 1;
    /// <summary>Cells kept clear above it (a bed's one metre to sit up in).</summary>
    public int Headroom;
    /// <summary>The deco pieces it stands for: the gallery offers it in their place.</summary>
    public string[] Replaces = Array.Empty<string>();
    /// <summary>A run's support (the data's "brace"; 0 none): the joint before every n-th unit of a run carries one (a desk's back leg).</summary>
    public int Brace;

    /// <summary>
    /// Its forms (see <see cref="Joins"/>): a run's four (a like neighbour at its -x side, its +x, both, neither), a stack's five, a
    /// corner's six; a braced corner run two more, its units that carry the support at their -x joint.
    /// </summary>
    public int Forms => Join switch { JoinKind.Run => 4, JoinKind.Stack => 5, JoinKind.Corner => Brace > 0 ? 8 : 6, _ => 1 };

    internal static Living Load(BlockType t, JsonElement e)
    {
        var l = new Living
        {
            Join = e.TryGetProperty("join", out JsonElement j) ? Enum.Parse<JoinKind>(j.GetString(), ignoreCase: true) : JoinKind.None,
            With = e.TryGetProperty("with", out JsonElement w) ? w.GetString() : t.Function,
            Most = e.TryGetProperty("most", out JsonElement m) ? m.GetInt32() : 1,
            Headroom = e.TryGetProperty("headroom", out JsonElement h) ? h.GetInt32() : 0,
            Brace = e.TryGetProperty("brace", out JsonElement b) ? b.GetInt32() : 0,
        };
        if (e.TryGetProperty("replaces", out JsonElement was)) l.Replaces = was.EnumerateArray().Select(r => r.GetString()).ToArray();
        if (e.TryGetProperty("roles", out JsonElement roles)) l.Roles = roles.EnumerateArray().Select(r => r.GetString()).ToArray();
        if (e.TryGetProperty("use", out JsonElement use))
            l.Use = use.EnumerateArray().Select(u => Dirs.TryParse(u.GetString(), out Dir d) ? d : throw new InvalidDataException($"{t.Id}: bad use face '{u.GetString()}'")).ToArray();
        if (l.Roles.Length == 0) throw new InvalidDataException($"{t.Id}: a living fitting names the room roles it fills");
        return l;
    }
}

/// <summary>
/// One rule joins every living fitting to its like neighbours, read from the structure as it stands, so a run re-forms whenever a
/// neighbour comes or goes (<see cref="Structure.Set"/> calls <see cref="Reform"/>). Its form lives in the block's shape index
/// (shape = style × forms + form) and picks the look the catalogue drew for it:
/// <list type="bullet">
/// <item>Run: bit 1 a like neighbour at its sheet's -x side, bit 2 at its +x, each the same way round or facing it (a corner
/// unit beside the run): sides only at a run's ends.</item>
/// <item>Stack: 0 alone; 1 the bottom of a stack; 2 its middle; 3 the top of two; 4 the top of three.</item>
/// <item>Corner: its run bits, or 4 and 5, the corner unit: a like neighbour in front turned across it, facing its -x or +x; with a
/// brace every n units, 6 and 7: run bits 1 and 3 on a unit whose -x joint carries the support (n, 2n... units before it in its run).</item>
/// </list>
/// </summary>
public static class Joins
{
    /// <summary>The block's sheet axes in the structure: its front, its up and its sheet's +x (cross of up and front).</summary>
    static (Int3 Front, Int3 Up, Int3 X) Axes(Structure s, in Block b)
    {
        Dir front = Orientations.ToWorld(b.Rot, s.LookOf(b).Front ?? Dir.NegZ), up = Orientations.ToWorld(b.Rot, Dir.PosY);
        return (front.Vec(), up.Vec(), Int3.Cross(up.Vec(), front.Vec()));
    }

    static int StyleOf(Structure s, in Block b) => b.Shape / s.TypeOf(b).FormCount;

    /// <summary>The like block at a cell, if any: a joining fitting of the same join key and style as <paramref name="b"/> (a sink in a counter run), or one made in a single style, which goes with any (a replicator).</summary>
    static bool Like(Structure s, Int3 cell, Int3 anchor, in Block b, out Int3 at, out Block other)
    {
        if (!s.TryGetBlock(cell, out at, out other) || at == anchor) return false;
        Living mine = s.TypeOf(b).Living, theirs = s.TypeOf(other).Living;
        return theirs is { Join: not JoinKind.None } && theirs.With == mine.With
            && (StyleOf(s, other) == StyleOf(s, b) || s.TypeOf(other).Styles.Length < 2 || s.TypeOf(b).Styles.Length < 2);
    }

    /// <summary>The cells just past the block's bottom row, out along <paramref name="d"/>.</summary>
    static IEnumerable<Int3> Beside(Structure s, Int3 anchor, Block b, Int3 up, Int3 d)
    {
        var cells = s.CellsOf(anchor, b).ToList();
        int low = cells.Min(c => Int3.Dot(c, up));
        return cells.Where(c => Int3.Dot(c, up) == low).Select(c => c + d).Where(n => !cells.Contains(n));
    }

    /// <summary>The form a joining block takes where it stands.</summary>
    public static int FormOf(Structure s, Int3 anchor, in Block b)
    {
        Living l = s.TypeOf(b).Living;
        var (front, up, x) = Axes(s, b);
        if (l.Join == JoinKind.Stack)
        {
            int below = Levels(s, anchor, b, -1), above = Levels(s, anchor, b, 1);
            if (below + above == 0) return 0;
            return below == 0 ? 1 : above > 0 ? 2 : below == 1 ? 3 : 4;
        }
        if (l.Join == JoinKind.Corner && s.TypeOf(b).Cells == 1) // a corner unit is one cell
            foreach (Int3 n in Beside(s, anchor, b, up, front))
                if (Like(s, n, anchor, b, out _, out Block across))
                {
                    int dot = Int3.Dot(Axes(s, across).Front, x);
                    if (dot != 0) return dot < 0 ? 4 : 5;
                }
        int form = (Next(s, anchor, b, -x, out _) ? 1 : 0) | (Next(s, anchor, b, x, out _) ? 2 : 0);
        if (l.Brace > 0 && (form & 1) != 0)
        {
            int before = 0;
            for (Int3 at = anchor; before < 64 && s.TryGetBlock(at, out _, out Block o) && Next(s, at, o, -x, out at); ) before++;
            if (before % l.Brace == 0) form = form == 1 ? 6 : 7;
        }
        return form;
    }

    /// <summary>The like neighbour in its run past the block's side <paramref name="d"/>: the same way round, or facing it (a corner unit).</summary>
    static bool Next(Structure s, Int3 anchor, in Block b, Int3 d, out Int3 at)
    {
        Int3 front = Axes(s, b).Front, up = Axes(s, b).Up;
        foreach (Int3 n in Beside(s, anchor, b, up, d))
            if (Like(s, n, anchor, b, out at, out Block nb) && Axes(s, nb).Front is var f && (f == front || f == -d)) return true;
        at = anchor;
        return false;
    }

    /// <summary>Like blocks stacked straight above (+1) or below (-1) this one, the same way round.</summary>
    public static int Levels(Structure s, Int3 anchor, in Block b, int way)
    {
        int n = 0;
        Int3 step = Axes(s, b).Up * (way * s.TypeOf(b).Size.Y);
        for (Int3 at = anchor + step; s.TryGetBlock(at, out Int3 a, out Block o) && a == at && o.Type == b.Type && o.Rot == b.Rot && StyleOf(s, o) == StyleOf(s, b); at += step) n++;
        return n;
    }

    /// <summary>
    /// Why a living fitting can't go here, or None: its headroom (cells above it must be clear) and a stack's most levels. A stack's
    /// level with a like level on it keeps its headroom inside the stack (a bunk's lower mattress has its metre under the next);
    /// the stack's top level holds the clear cells for the whole stack.
    /// </summary>
    public static PlaceError Refuse(Structure s, Int3 anchor, in Block b)
    {
        Living l = s.TypeOf(b).Living;
        if (l == null) return PlaceError.None;
        if (l.Join == JoinKind.Stack && Levels(s, anchor, b, -1) + 1 > l.Most) return PlaceError.StackFull;
        if (l.Join == JoinKind.Stack && Levels(s, anchor, b, 1) > 0) return PlaceError.None;
        Int3 up = Axes(s, b).Up;
        var cells = s.CellsOf(anchor, b).ToList();
        int top = cells.Max(c => Int3.Dot(c, up));
        foreach (Int3 c in cells.Where(c => Int3.Dot(c, up) == top))
            for (int k = 1; k <= l.Headroom; k++)
                if (s.Has(c + up * k)) return PlaceError.NoHeadroom;
        return PlaceError.None;
    }

    /// <summary>Re-forms every joining block near <paramref name="cells"/> (a block's, just set or cleared).</summary>
    internal static void Reform(Structure s, List<Int3> cells)
    {
        var lo = new Int3(cells.Min(c => c.X), cells.Min(c => c.Y), cells.Min(c => c.Z));
        var hi = new Int3(cells.Max(c => c.X), cells.Max(c => c.Y), cells.Max(c => c.Z));
        var seen = new HashSet<Int3>();
        var todo = new Queue<Int3>();
        const int reach = 3; // a stack's most levels, whichever way it stands; a run's neighbour is one away
        for (int x = lo.X - reach; x <= hi.X + reach; x++)
            for (int y = lo.Y - reach; y <= hi.Y + reach; y++)
                for (int z = lo.Z - reach; z <= hi.Z + reach; z++)
                    if (s.TryGetBlock(new Int3(x, y, z), out Int3 anchor, out _) && seen.Add(anchor)) todo.Enqueue(anchor);
        while (todo.TryDequeue(out Int3 anchor))
        {
            if (!s.TryGetBlock(anchor, out _, out Block b)) continue;
            BlockType t = s.TypeOf(b);
            if (t.Living is not { Join: not JoinKind.None }) continue;
            if (t.Living.Brace > 0) // a braced run counts its units from its end: the whole run re-forms
                foreach (Int3 d in new[] { Axes(s, b).X, -Axes(s, b).X })
                    if (Next(s, anchor, b, d, out Int3 n) && seen.Add(n)) todo.Enqueue(n);
            int shape = StyleOf(s, b) * t.FormCount + FormOf(s, anchor, b);
            if (shape != b.Shape) s.Reshape(anchor, (byte)shape);
        }
    }
}

/// <summary>What a room is for, read from the living fittings in it (living.json's "rooms": each purpose's needs by role, first met wins).</summary>
public sealed record RoomUse(string Purpose, (string Role, int Count)[] Needs)
{
    internal static RoomUse Load(JsonElement e) =>
        new(e.GetProperty("purpose").GetString(), e.GetProperty("needs").EnumerateObject().Select(n => (n.Name, n.Value.GetInt32())).ToArray());

    /// <summary>The purpose of a room by the fittings standing in its air, or null where they meet none.</summary>
    public static string Of(Structure s, Room room)
    {
        var roles = new Dictionary<string, int>();
        var seen = new HashSet<Int3>();
        foreach (Int3 cell in room.Cells)
            if (s.TryGetBlock(cell, out Int3 anchor, out Block b) && seen.Add(anchor) && s.TypeOf(b).Living is Living l)
                foreach (string r in l.Roles) roles[r] = roles.GetValueOrDefault(r) + 1;
        return s.Catalogue.RoomUses.FirstOrDefault(u => u.Needs.All(n => roles.GetValueOrDefault(n.Role) >= n.Count))?.Purpose;
    }
}
