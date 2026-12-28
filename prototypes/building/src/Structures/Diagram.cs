using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace GalHack.Structures;

/// <summary>
/// A chunk's cells as a diagram draws them, as they stood when read: plain data, so a worker draws from it while the structure goes on changing. A block is
/// listed in its anchor's chunk for its health, and in each of its cells' for its shape.
/// </summary>
public sealed class DiagramPart
{
    /// <summary>What a cell is to a diagram: a block of the hull, a door, or anything that stands or hangs in it.</summary>
    public const byte Hull = 1, Door = 2, Device = 3;

    public readonly Int3 Origin;
    public readonly ushort[] Cells;
    public readonly byte[] Is;
    /// <summary>The devices' cells here that belong to one of several cells, with its anchor.</summary>
    public readonly (Int3 Cell, Int3 Anchor)[] Wide;
    /// <summary>Every cell of the blocks anchored here that have lost health, with how much of it, of 255.</summary>
    public readonly (Int3 Cell, byte Lost)[] Hurt;
    /// <summary>The health of the blocks anchored here, and what they have whole.</summary>
    public readonly double Hp, MaxHp;
    /// <summary>A thruster is anchored here.</summary>
    public readonly bool Pushes;

    // (Whole at once: a chunk's loop, begun as quick code, would be built anew half way through it, on the frame.)
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    DiagramPart(Structure s, Int3 key, Chunk chunk)
    {
        Origin = Structure.ChunkOrigin(key);
        Cells = chunk.Filled;
        Is = new byte[Cells.Length];
        List<(Int3, Int3)> wide = null;
        List<(Int3, byte)> hurt = null;
        for (int i = 0; i < Is.Length; i++)
        {
            ref readonly Block b = ref chunk.Cells[Cells[i]];
            BlockType t = s.TypeOf(b);
            Is[i] = t.IsDoor ? Door : t.IsArmor ? Hull : Device;
            Int3 at = Origin + Chunk.At(Cells[i]);
            if (t.Multi && Is[i] == Device) (wide ??= new()).Add((at, at + b.ToAnchor));
            if (b.IsFiller) continue;
            Pushes |= t.IsThruster;
            float max = s.MaxHp(b);
            Hp += Math.Min(b.Hp, max);
            MaxHp += max;
            if (b.Hp >= max - 0.01f) continue;
            byte lost = (byte)Math.Clamp((int)MathF.Ceiling(255 * (1 - b.Hp / max)), 1, 255);
            foreach (Int3 c in s.CellsOf(at, b)) (hurt ??= new()).Add((c, lost));
        }
        Wide = wide?.ToArray() ?? Array.Empty<(Int3, Int3)>();
        Hurt = hurt?.ToArray() ?? Array.Empty<(Int3, byte)>();
    }

    /// <summary>A chunk as it stands; null when nothing is left there.</summary>
    public static DiagramPart Read(Structure s, Int3 key) => s.Chunks.TryGetValue(key, out Chunk chunk) ? new DiagramPart(s, key, chunk) : null;

    /// <summary>
    /// Reads a small structure of its own as a diagram reads one: a plate and a device of several cells, both hurt. The first reading of all builds the code for it, 3 ms and more where a
    /// chunk takes 0.03: done on a worker, no frame has that to do.
    /// </summary>
    public static void Rehearse(Catalogue catalogue)
    {
        var s = new Structure(catalogue);
        BlockType[] types = { catalogue.Types.First(t => t is { IsArmor: true, Multi: false }), catalogue.Types.First(t => t is { IsArmor: false, IsDoor: false, Multi: true }) };
        for (int i = 0; i < types.Length; i++)
        {
            Int3 at = new(i * Chunk.Size, 0, 0);
            Block b = Building.Make(s, types[i]);
            b.Hp = s.MaxHp(b) / 2;
            s.Set(at, b);
        }
        var parts = new Dictionary<Int3, DiagramPart>();
        for (int turn = 0; turn < 2; turn++)
            foreach (Int3 key in s.Chunks.Keys)
            {
                parts.TryGetValue(key, out DiagramPart was);
                parts[key] = Read(s, key);
                parts[key].Alike(was);
            }
    }

    /// <summary>Would a diagram draw the other alike?</summary>
    public bool Alike(DiagramPart o) => o != null && Pushes == o.Pushes && Cells.AsSpan().SequenceEqual(o.Cells) && Is.AsSpan().SequenceEqual(o.Is) && Hurt.AsSpan().SequenceEqual(o.Hurt)
        && Wide.AsSpan().SequenceEqual(o.Wide);
}

/// <summary>Where a structure is cut: whether it has a bow, whether it is cut along x (else along z), and the cell the plane goes through across that.</summary>
public readonly record struct DiagramCut(bool Bow, bool AlongX, int Plane);

/// <summary>
/// The diagram of a structure, from its own blocks and nothing else (owner, 27 Dec: "it must be derived from the actual core structure"): a cut through its decks and
/// the view from above, the bow to the left in both, what has lost health red in both, at whatever depth it lies ("with damaged areas market in red").
///
/// Where it is cut: what has a thruster has a bow, and is cut fore and aft; what has none, along its longer side. Of the planes that way, those with the most floor to
/// stand on (two clear cells or more over it), its decks one over another each counted; a tenth less counts as the same, and of those the one nearest the middle is taken.
/// Where nothing has such a floor, by how many blocks a plane cuts instead. Once taken, a plane is kept while nothing is built where nothing stood: fire takes away and mending
/// gives back, and neither moves it. Built on, it is kept until another has a quarter more than it had itself, or till little of its own is left and much is new.
/// </summary>
public sealed class Diagram
{
    /// <summary>Points of the picture a unit of a display's drawing.</summary>
    public const float Fine = 0.75f;

    /// <summary>The room for the two views on the display, in its drawing's units (the agreed drawing's), and between them in the picture, points.</summary>
    public const int CutX = 60, CutY = 50, CutWide = 900, CutHigh = 600, TopX = 1040, TopY = 30, TopWide = 740, TopHigh = 640, Gap = 16;

    const int CutW = (int)(CutWide * Fine), CutH = (int)(CutHigh * Fine), TopW = (int)(TopWide * Fine), TopH = (int)(TopHigh * Fine);

    /// <summary>The picture's size, points, and where the view from above starts in it: the same for every structure.</summary>
    public const int Width = CutW + Gap + TopW, Height = TopH, TopAt = CutW + Gap;

    /// <summary>How near the best a plane counts as good; how much better another must be than the one taken was; and the share that is little of a plane's own, and much of a structure.</summary>
    const double Near = 0.9, Better = 1.25, Quarter = 0.25;

    /// <summary>Its colours, red first: hull, a device in a room, a room, a door, a line, and the glass; and what stands from above, from low to high.</summary>
    static readonly uint HullIs = Rgb(58, 150, 172), DeviceIs = Rgb(38, 104, 122), RoomIs = Rgb(17, 34, 42), DoorIs = Rgb(150, 226, 238), LineIs = Rgb(190, 250, 255), GlassIs = Rgb(11, 15, 18), Red = Rgb(255, 52, 40);
    static readonly uint[] Steps = { Rgb(30, 84, 100), Rgb(44, 126, 146), Rgb(74, 178, 200) };
    /// <summary>The shares of its height the view from above grows lighter at.</summary>
    static readonly double[] StepAt = { 0.45, 0.8 };

    static uint Rgb(uint r, uint g, uint b) => r | g << 8 | b << 16 | 0xff000000u;

    /// <summary>One view: its cells across and down, each what it is and its colour. Lines are drawn between what differs.</summary>
    public sealed class View
    {
        /// <summary>Nothing there; inside, a room's air or a device; a force field's sheet; anything over 0, solid (from above, how high it stands).</summary>
        public const int Out = 0, Inside = -1, Sheet = -2;

        public readonly int Across, Down;
        public readonly int[] Is;
        public readonly uint[] Color;
        /// <summary>The cells there that have lost health, and how much, of 255.</summary>
        public readonly byte[] Lost;
        /// <summary>How much two solids differ in height to have a line between them.</summary>
        public int Step = int.MaxValue;

        public View(int across, int down) => (Across, Down, Is, Color, Lost) = (across, down, new int[across * down], new uint[across * down], new byte[across * down]);
    }

    public DiagramCut Cut { get; private init; }
    public View Side { get; private init; }
    public View Above { get; private init; }

    /// <summary>Where the view from above lies in the picture, points: the whole structure and nothing round it, its bow at the left.</summary>
    public (int X, int Y, int Wide, int High) AboveAt
    {
        get
        {
            var (x, y, each) = Fit(Above, TopAt, 0, TopW, TopH, middle: true);
            return (x, y, (int)MathF.Round(Above.Across * each), (int)MathF.Round(Above.Down * each));
        }
    }

    /// <summary>The most its plane had since it was taken, and whether that is floor (else blocks cut).</summary>
    int _had;
    bool _byFloor;
    /// <summary>The structure as it was then.</summary>
    IReadOnlyList<DiagramPart> _taken;

    /// <summary>Works out a structure's diagram from its chunks and its force fields' cells (any thread); <paramref name="last"/>: what was drawn of it before. Null for nothing at all.</summary>
    public static Diagram Of(IReadOnlyList<DiagramPart> parts, IReadOnlyList<Int3> sheets, Diagram last)
    {
        DiagramCut? was = last?.Cut;
        Int3 min = new(int.MaxValue, int.MaxValue, int.MaxValue), max = new(int.MinValue, int.MinValue, int.MinValue);
        int count = sheets.Count;
        bool bow = was?.Bow == true; // (its last thruster shot away, it still points where it did)
        foreach (DiagramPart part in parts)
        {
            count += part.Cells.Length;
            bow |= part.Pushes;
            foreach (ushort i in part.Cells) (min, max) = (Int3.Min(min, part.Origin + Chunk.At(i)), Int3.Max(max, part.Origin + Chunk.At(i)));
        }
        if (count == sheets.Count) return null;
        foreach (Int3 c in sheets) (min, max) = (Int3.Min(min, c), Int3.Max(max, c));
        Int3 size = max - min + new Int3(1, 1, 1);
        int built = last == null ? 0 : Built(parts, last._taken);
        bool alongX = !bow && (was is { Bow: false } old ? built == 0 ? old.AlongX : old.AlongX ? size.X * Better >= size.Z : size.X > size.Z * Better : size.X > size.Z);

        // As it is cut: a across the planes, y up, l along them from the bow.
        int na = alongX ? size.Z : size.X, ny = size.Y, nl = alongX ? size.X : size.Z;
        (int A, int Y, int L) At(Int3 p) => alongX ? (p.Z - min.Z, p.Y - min.Y, max.X - p.X) : (p.X - min.X, p.Y - min.Y, p.Z - min.Z);

        ArrayPool<int> pool = ArrayPool<int>.Shared;
        var rented = new List<int[]>();
        int[] Rent(int n, int with) { int[] a = pool.Rent(n); Array.Fill(a, with, 0, n); rented.Add(a); return a; }
        try
        {
            // The first and last block of every line along each of the three ways: inside is between them on all three, so one hole opens one line and no more.
            int[] lowY = Rent(na * nl, int.MaxValue), highY = Rent(na * nl, -1), lowL = Rent(na * ny, int.MaxValue), highL = Rent(na * ny, -1), lowA = Rent(ny * nl, int.MaxValue), highA = Rent(ny * nl, -1);
            int[] topped = Rent(na * nl, -1), perY = Rent(ny + 1, 0), cut = Rent(na, 0);
            // Every cell as one number, its height's, then its column's, order: found column by column from below without a box as large as the structure's.
            int[] cells = Rent(count, 0), byY = Rent(count, 0), columns = Rent(na * nl + 1, 0), column = Rent(count, 0), kinds = Rent(count, 0);
            int n = 0;
            void Note(Int3 p, int kind)
            {
                var (a, y, l) = At(p);
                int al = a * nl + l, ay = a * ny + y, yl = y * nl + l;
                if (y < lowY[al]) lowY[al] = y;
                if (y > highY[al]) highY[al] = y;
                if (l < lowL[ay]) lowL[ay] = l;
                if (l > highL[ay]) highL[ay] = l;
                if (a < lowA[yl]) lowA[yl] = a;
                if (a > highA[yl]) highA[yl] = a;
                if (kind != Field && y > topped[al]) topped[al] = y;
                (column[n], cells[n], kinds[n]) = (al, y, kind);
                perY[y + 1]++;
                columns[al + 1]++;
                cut[a]++;
                n++;
            }
            var sheet = new HashSet<Int3>(sheets);
            foreach (DiagramPart part in parts)
                for (int i = 0; i < part.Cells.Length; i++)
                {
                    Int3 p = part.Origin + Chunk.At(part.Cells[i]);
                    if (sheet.Count > 0) sheet.Remove(p); // (an emitter stands in its own sheet)
                    Note(p, part.Is[i]);
                }
            foreach (Int3 p in sheet) Note(p, Field);
            for (int y = 0; y < ny; y++) perY[y + 1] += perY[y];
            for (int c = 0; c < na * nl; c++) columns[c + 1] += columns[c];
            for (int i = 0; i < n; i++) byY[perY[cells[i]]++] = i;
            int[] order = Rent(n, 0), next = Rent(na * nl, 0);
            Array.Copy(columns, next, na * nl);
            for (int k = 0; k < n; k++) order[next[column[byY[k]]]++] = byY[k];

            bool Enclosed(int a, int y, int l) => y > lowY[a * nl + l] && y < highY[a * nl + l] && l > lowL[a * ny + y] && l < highL[a * ny + y] && a > lowA[y * nl + l] && a < highA[y * nl + l];

            // A device is in a room only if all of it is: one that stands out of the hull is drawn as the hull is.
            var outside = new HashSet<Int3>();
            foreach (DiagramPart part in parts)
                foreach (var (cell, anchor) in part.Wide)
                    if (At(cell) is var (a, y, l) && !Enclosed(a, y, l)) outside.Add(anchor);
            int[] whose = Rent(n, 0);
            if (outside.Count > 0)
            {
                // Marked on its cells: 1 where its device stands out.
                var at = new HashSet<int>();
                foreach (DiagramPart part in parts)
                    foreach (var (cell, anchor) in part.Wide)
                        if (outside.Contains(anchor) && At(cell) is var (a, y, l)) at.Add((a * ny + y) * nl + l);
                for (int i = 0; i < n; i++) if (kinds[i] == DiagramPart.Device && at.Contains((column[i] / nl * ny + cells[i]) * nl + column[i] % nl)) whose[i] = 1;
            }
            bool InRoom(int i) => kinds[i] == DiagramPart.Device && whose[i] == 0 && Enclosed(column[i] / nl, cells[i], column[i] % nl);

            // How much floor each plane has.
            int[] floor = Rent(na, 0);
            for (int c = 0; c < na * nl; c++)
            {
                int a = c / nl, l = c % nl, clear = 0, y = 0;
                bool counted = false;
                for (int k = columns[c]; k < columns[c + 1]; k++)
                {
                    int i = order[k];
                    if (k > columns[c])
                        for (; y < cells[i]; y++)
                        {
                            if (!Enclosed(a, y, l)) { (clear, counted) = (0, false); continue; }
                            if (++clear != 2 || counted) continue;
                            floor[a]++;
                            counted = true; // (one room, whatever stands or hangs in it)
                        }
                    y = cells[i] + 1;
                    clear = 0;
                    if (!InRoom(i)) counted = false;
                }
            }
            int Most(int[] of) { int most = 0; for (int a = 0; a < na; a++) most = Math.Max(most, of[a]); return most; }
            int plane = -1, had = 0;
            IReadOnlyList<DiagramPart> taken = parts;
            bool byFloor = Most(floor) > 0;
            if (was is DiagramCut before && before.AlongX == alongX && before.Bow == bow && before.Plane - (alongX ? min.Z : min.X) is var kept && kept >= 0 && kept < na && cut[kept] > 0)
            {
                int[] own = last._byFloor ? floor : cut;
                int most = Most(own);
                // (Taken by its blocks for want of any floor, it is given up for a floor that is a room's, not for a hole's.)
                bool better = most > last._had * Better || !last._byFloor && Most(floor) >= nl * Quarter;
                bool another = built >= count * Quarter && own[kept] < last._had * Quarter && most > own[kept] * Better;
                if (built == 0 || !better && !another) (plane, had, byFloor, taken) = (kept, Math.Max(last._had, own[kept]), last._byFloor, last._taken);
            }
            if (plane < 0)
            {
                int[] good = byFloor ? floor : cut;
                int best = Most(good);
                for (int a = 0; a < na; a++)
                    if (good[a] >= best * Near && (plane < 0 || (Math.Abs(2 * a - na + 1), -good[a]).CompareTo((Math.Abs(2 * plane - na + 1), -good[plane])) < 0)) plane = a;
                had = good[plane];
            }

            var side = new View(nl, ny);
            for (int l = 0; l < nl; l++)
                for (int y = 0; y < ny; y++)
                {
                    int o = (ny - 1 - y) * nl + l;
                    bool room = Enclosed(plane, y, l);
                    (side.Is[o], side.Color[o]) = room ? (View.Inside, RoomIs) : (View.Out, GlassIs);
                }
            for (int k = columns[plane * nl]; k < columns[(plane + 1) * nl]; k++)
            {
                int i = order[k], o = (ny - 1 - cells[i]) * nl + column[i] % nl;
                (side.Is[o], side.Color[o]) = kinds[i] switch
                {
                    Field => (View.Sheet, RoomIs),
                    DiagramPart.Door => (1, DoorIs),
                    DiagramPart.Device when InRoom(i) => (View.Inside, DeviceIs),
                    _ => (1, HullIs),
                };
            }

            var above = new View(nl, na);
            // Low and high as nearly all of it stands: a mast or a leg says nothing of the rest.
            int[] tops = Rent(ny, 0);
            int stands = 0;
            for (int c = 0; c < na * nl; c++) if (topped[c] >= 0) { tops[topped[c]]++; stands++; }
            double low = Part(tops, stands, 0.02), high = Part(tops, stands, 0.98);
            above.Step = Math.Max(1, (int)Math.Round((high - low) / 7));
            for (int c = 0; c < na * nl; c++)
            {
                int o = (na - 1 - c / nl) * nl + c % nl;
                double share = (topped[c] - low) / (high - low + 1);
                (above.Is[o], above.Color[o]) = topped[c] < 0 ? (View.Out, GlassIs) : (topped[c] + 1, Steps[share >= StepAt[1] ? 2 : share >= StepAt[0] ? 1 : 0]);
            }

            // Hurt shows in both, wherever it lies behind or before the cut and under whatever stands over it: the worst of each line.
            foreach (DiagramPart part in parts)
                foreach (var (cell, lost) in part.Hurt)
                {
                    var (a, y, l) = At(cell);
                    if (a < 0 || y < 0 || l < 0 || a >= na || y >= ny || l >= nl) continue; // (a block shot away between two chunks' readings)
                    int s = (ny - 1 - y) * nl + l, t = (na - 1 - a) * nl + l;
                    side.Lost[s] = Math.Max(side.Lost[s], lost);
                    above.Lost[t] = Math.Max(above.Lost[t], lost);
                }
            return new Diagram { Cut = new(bow, alongX, plane + (alongX ? min.Z : min.X)), Side = side, Above = above, _had = had, _byFloor = byFloor, _taken = taken };
        }
        finally { foreach (int[] a in rented) pool.Return(a); }
    }

    /// <summary>How many cells of it stand where nothing did then.</summary>
    static int Built(IReadOnlyList<DiagramPart> now, IReadOnlyList<DiagramPart> then)
    {
        Dictionary<Int3, DiagramPart> old = then.ToDictionary(p => p.Origin);
        Span<bool> stood = stackalloc bool[Chunk.Volume];
        int built = 0;
        foreach (DiagramPart part in now)
        {
            if (!old.TryGetValue(part.Origin, out DiagramPart was)) { built += part.Cells.Length; continue; }
            if (was.Cells.AsSpan().SequenceEqual(part.Cells)) continue;
            stood.Clear();
            foreach (ushort i in was.Cells) stood[i] = true;
            foreach (ushort i in part.Cells) if (!stood[i]) built++;
        }
        return built;
    }

    /// <summary>A force field's cell, beside a part's kinds.</summary>
    const int Field = 4;

    /// <summary>The height a share of the columns stands under, between two as they lie.</summary>
    static double Part(int[] tops, int all, double share)
    {
        double at = (all - 1) * share;
        int Nth(int k) { int y = 0; for (int seen = tops[0]; seen <= k; seen += tops[++y]) { } return y; }
        int under = (int)at;
        return Nth(under) + (at - under) * (Nth(Math.Min(all - 1, under + 1)) - Nth(under));
    }

    /// <summary>Its picture, a point four bytes, written over <paramref name="points"/> (<see cref="Width"/> by <see cref="Height"/>).</summary>
    public void Paint(Span<uint> points)
    {
        points[..(Width * Height)].Fill(GlassIs);
        Paint(Side, points, 0, (Height - CutH) / 2, CutW, CutH, middle: false);
        Paint(Above, points, TopAt, 0, TopW, TopH, middle: true);
    }

    /// <summary>A cell's colour with its hurt: any at all is plainly red, and redder the more it has lost.</summary>
    static uint Shown(View v, int o)
    {
        if (v.Lost[o] == 0) return v.Color[o];
        float lost = v.Lost[o] / 255f, red = MathF.Min(1, 0.5f + (v.Is[o] > 0 ? lost : lost * 0.6f));
        uint from = v.Color[o], made = 0xff000000u;
        for (int k = 0; k < 24; k += 8) made |= (uint)MathF.Round((from >> k & 255) + ((float)(Red >> k & 255) - (from >> k & 255)) * red) << k;
        return made;
    }

    /// <summary>A view's first corner and a cell's size, points, as large as all of it fits its room.</summary>
    static (int X, int Y, float Each) Fit(View v, int x0, int y0, int wide, int high, bool middle)
    {
        float each = MathF.Min(wide / (float)v.Across, high / (float)v.Down);
        return (middle ? x0 + (wide - (int)MathF.Round(v.Across * each)) / 2 : x0, y0 + (high - (int)MathF.Round(v.Down * each)) / 2, each);
    }

    /// <summary>A view as large as the whole structure fits its room, half way down it (not what of it is cut: a hit beside that would move the picture): its cells, then the lines between what differs, two points wide.</summary>
    static void Paint(View v, Span<uint> points, int x0, int y0, int wide, int high, bool middle)
    {
        (x0, y0, float each) = Fit(v, x0, y0, wide, high, middle);
        int X(int c) => x0 + (int)MathF.Round(c * each);
        int Y(int r) => y0 + (int)MathF.Round(r * each);
        int right = X(v.Across), foot = Y(v.Down);
        for (int r = 0; r < v.Down; r++)
            for (int c = 0; c < v.Across; c++)
            {
                uint col = Shown(v, r * v.Across + c);
                int from = X(c), n = X(c + 1) - from;
                if (n > 0 && col != GlassIs) for (int y = Y(r); y < Y(r + 1); y++) points.Slice(y * Width + from, n).Fill(col);
            }
        int Is(int c, int r) => c < 0 || r < 0 || c >= v.Across || r >= v.Down ? View.Out : v.Is[r * v.Across + c];
        bool Line(int a, int b) => a != b && (a > 0 || b > 0 || a + b == View.Sheet && (a == 0 || b == 0)) && (a <= 0 || b <= 0 || Math.Abs(a - b) >= v.Step);
        for (int r = 0; r <= v.Down; r++)
            for (int c = 0; c <= v.Across; c++)
            {
                // Inside its room at the very edge, half over the seam elsewhere.
                if (c < v.Across && Line(Is(c, r - 1), Is(c, r)))
                {
                    int y = Math.Clamp(Y(r) - 1, y0, foot - 2), from = Math.Max(x0, X(c) - 1), n = Math.Min(right, X(c + 1) + 1) - from;
                    for (int k = 0; k < 2; k++) points.Slice((y + k) * Width + from, n).Fill(LineIs);
                }
                if (r < v.Down && Line(Is(c - 1, r), Is(c, r)))
                {
                    int x = Math.Clamp(X(c) - 1, x0, right - 2);
                    for (int y = Y(r); y < Y(r + 1); y++) points.Slice(y * Width + x, 2).Fill(LineIs);
                }
            }
    }
}
