using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace GalHack.Structures;

/// <summary>
/// What a wall display can show (owner, 27 Dec: "It would be cool if they showed real core structure information"): a figure of its structure's or its room's own,
/// a share of its scale, 0 to 1; <see cref="Figures.None"/> where there is none to show.
/// </summary>
public enum DisplayFigure : byte
{
    /// <summary>Its speed, of its top speed; the way it really moves, a share of the whole turn, clockwise from its heading; its height over the ground, of 100 m.</summary>
    Speed, Drift, Height,
    /// <summary>Its bank's charge; the power being made, and being used, of one scale; its shield; the minutes its generators' fuel lasts, of an hour; and 1 while its bank is nearly empty.</summary>
    Charge, Made, Used, Shield, Fuel, Low,
    /// <summary>How warm it is in the display's room and outside; and how freely one breathes there.</summary>
    RoomWarm, RoomAir, OutWarm, OutAir,
    /// <summary>1 while every force field that opens on its room is up.</summary>
    Field,
    /// <summary>How freely one breathes aboard, all its rooms together; and the health of its blocks, those shot away counted.</summary>
    Aboard, Hull,
}

/// <summary>A display's figures, by <see cref="DisplayFigure"/>.</summary>
public static class Figures
{
    public static readonly int Count = Enum.GetValues<DisplayFigure>().Length;

    /// <summary>Nothing to show: its bar is dark, its hand gone.</summary>
    public const float None = -1f;

    public static float[] Blank() => Enumerable.Repeat(None, Count).ToArray();
}

/// <summary>
/// A part of a display that lives, painted over its dark drawing: a flat convex outline, clockwise as seen, showing the art at <see cref="From"/>. It is lit where
/// <see cref="Fills"/> is past the share each corner stands for (<see cref="Share"/>; none: always), turned and slid by <see cref="Moves"/>, and there only while
/// <see cref="While"/> is from <see cref="Least"/> up to <see cref="Most"/>. All in the drawing's own units, y down.
/// </summary>
public sealed class LivePart
{
    public Vector2[] At, From;
    public float[] Share;
    public DisplayFigure? Fills, Moves, While;
    /// <summary>What it turns about, how far (radians, clockwise) and how far it slides for the whole of its figure.</summary>
    public Vector2 Pivot, Slide;
    public float Turn, Least = float.MinValue, Most = float.MaxValue;
}

/// <summary>A symbol of the sign set in a display's art: its name, its corner and width there, its colour.</summary>
public readonly record struct ArtSign(string Name, float X, float Y, float Size, uint Color);

/// <summary>
/// A picture of the structure's own on a display (its <see cref="Diagram"/>): where it goes, in the drawing's units, and what it shows, in shares of the structure's picture. Or, with
/// <paramref name="BowUp"/>, the view from above alone with the bow up, as large as the whole of this structure fits there (<see cref="Diagram.AboveAt"/>, handed over with the picture).
/// </summary>
public readonly record struct ArtView(Vector2 At, Vector2 Size, Vector2 From, Vector2 Of, bool BowUp = false);

/// <summary>Where a look has a display: which, and its pane's middle, right and top, in its block's own box (the look's <see cref="PartFinish.Live"/>).</summary>
public sealed record LivePane(Display Shows, Vector3 Middle, Vector3 Right, Vector3 Top);

/// <summary>
/// A kind of wall display (owner, 27 Dec: "different deco displays showing different things about the core structure they attached to"; the drawings agreed the same
/// day): what it draws, as data, one way for every kind. Its art is one picture: the drawing with everything dark, under it the same with every bar lit, then a strip
/// with what moves or comes and goes. Over the dark drawing go its <see cref="Parts"/>. The presentation makes the picture and the pane (DisplayArt).
/// </summary>
public sealed class Display
{
    // The drawing's colours: cyan, green, yellow, red, a dark bar, light, and the glass it is drawn on.
    const uint C = 0x6ee2f4, G = 0x7ee0a0, Y = 0xffd65a, R = 0xff4a3a, D = 0x1d2a30, L = 0xbff4fb, Glass = 0x0b0f12, Hot = 0xff9a6a, Cold = 0x7fa8ff;

    /// <summary>Between the art's drawings, so none shows in another's smaller mipmaps; the strip's height.</summary>
    const float Apart = 16, Strip = 80;

    /// <summary>How far a live part reaches past what it shows, so the drawing's own soft edge is its edge.</summary>
    const float Past = 1.5f;

    /// <summary>Where what a sleeper stands bare lies on a thermometer (vitals.json's ambientComfort): the scale runs on past it, to what a sunlit and a shaded thing come to in space.</summary>
    public const float WarmFrom = 0.42f, WarmTo = 0.62f;

    /// <summary>The ends of a thermometer, °C: in the shade in space, and well past the sun there (decisions.md, 13 Dec: "Space temperature follows the star and the shade"). Colder or hotter, it stays at its end.</summary>
    public const double ColdestC = -130, HottestC = 170;

    /// <summary>Where a temperature stands on a thermometer.</summary>
    public static float Warm(double celsius) => (float)Math.Clamp((celsius - ColdestC) / (HottestC - ColdestC), 0, 1);

    /// <summary>A point of a drawing where nothing is drawn: the glass's own dark.</summary>
    public static readonly Vector2 Empty = new(4, 4);

    /// <summary>Under this share of a free breath a display says there is no air.</summary>
    public const float NoAir = 0.1f;

    /// <summary>The ladder's height, m; the clock's round, s; and how much of the scale of power made and used its supply takes, so there is room to show more used than can be made.</summary>
    public const float Ladder = 100f, Clock = 3600f, SupplyShare = 0.8f;

    public readonly string Name;
    /// <summary>Its drawing's size.</summary>
    public readonly float Width, Height;
    /// <summary>What it reads.</summary>
    public readonly DisplayFigure[] Reads;
    /// <summary>What it shows as a picture of the piece, part of no structure: the readings it was drawn with.</summary>
    public readonly float[] Drawn;
    public readonly IReadOnlyList<LivePart> Parts;
    /// <summary>Its art, but for its signs (SVG), and those; and its size.</summary>
    public readonly string Art;
    public readonly IReadOnlyList<ArtSign> Signs;
    public readonly float ArtWidth, ArtHeight;
    /// <summary>The structure's own pictures on it; none on most. Dark till the structure's are drawn, and as a picture of the piece: no ship is made up.</summary>
    public readonly IReadOnlyList<ArtView> Views;

    public static readonly Display Flight = new("flight", 1660, 700, DrawFlight, (DisplayFigure.Speed, 0.62f), (DisplayFigure.Drift, 14 / 360f), (DisplayFigure.Height, 0.36f), (DisplayFigure.Charge, 0.74f),
        (DisplayFigure.Made, 0.66f), (DisplayFigure.Used, 0.44f), (DisplayFigure.Shield, 0.9f), (DisplayFigure.Fuel, 42 / 60f), (DisplayFigure.Low, 0));
    public static readonly Display Air = new("air", 790, 700, DrawAir, (DisplayFigure.RoomWarm, 0.53f), (DisplayFigure.RoomAir, 0.96f), (DisplayFigure.OutWarm, 0.12f), (DisplayFigure.OutAir, 0));
    public static readonly Display Power = new("power", 790, 700, DrawPower, (DisplayFigure.Made, 0.74f), (DisplayFigure.Charge, 0.74f), (DisplayFigure.Used, 0.49f), (DisplayFigure.Low, 0));
    public static readonly Display Bay = new("bay", 790, 700, DrawBay, (DisplayFigure.Field, 1), (DisplayFigure.RoomAir, 0.98f));

    public static readonly Display Ship = new("ship", 2540, 700, DrawShip, (DisplayFigure.Aboard, 0.93f), (DisplayFigure.Charge, 0.74f), (DisplayFigure.Hull, 0.82f), (DisplayFigure.Low, 0));

    public static readonly Display Craft = new("craft", 800, 740, DrawCraft, (DisplayFigure.Aboard, 0.93f), (DisplayFigure.Charge, 0.74f), (DisplayFigure.Hull, 0.82f), (DisplayFigure.Low, 0));

    public static readonly IReadOnlyList<Display> All = new[] { Flight, Air, Power, Bay, Ship, Craft };

    Display(string name, float width, float height, Action<Pen> draw, params (DisplayFigure Of, float Is)[] drawn)
    {
        (Name, Width, Height) = (name, width, height);
        var pen = new Pen(width, height);
        draw(pen);
        Parts = pen.Parts;
        Signs = pen.Signs;
        Views = pen.Views;
        Reads = pen.Parts.SelectMany(p => new[] { p.Fills, p.Moves, p.While }).Where(f => f != null).Select(f => f.Value).Distinct().OrderBy(f => f).ToArray();
        Drawn = Figures.Blank();
        foreach (var (of, reads) in drawn) Drawn[(int)of] = reads;
        if (Reads.Any(f => Drawn[(int)f] < 0)) throw new ArgumentException($"display '{name}': a figure it reads has no drawn reading");
        (ArtWidth, ArtHeight) = (MathF.Max(width, pen.Along), 2 * height + 2 * Apart + Strip);
        Art = FormattableString.Invariant($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {ArtWidth} {ArtHeight}\" width=\"{ArtWidth}\" height=\"{ArtHeight}\"><rect width=\"{ArtWidth}\" height=\"{2 * height + Apart}\" fill=\"{Hex(Glass)}\"/>{pen.Drawing}</svg>");
    }

    // ==================================================================== THE DRAWINGS (the owner's agreed ones, 27 Dec)

    /// <summary>For the bridge: how fast, which way, how high; and beside it the power she flies on.</summary>
    static void DrawFlight(Pen p)
    {
        p.Move(150, 0);
        p.Dial(292, 408);
        p.Ladder(576, 110, 470);
        p.Rect(690, 50, 5, 600, Over(L, 0.3f));
        static float Row(int i) => 58 + i * 108;
        p.Battery(732, Row(0) + 4, C);
        p.Charge(850, Row(0), 380, 54, 10, 8);
        p.Sign("generator", 732, Row(1) - 4, 62, Y);
        p.Arrow(844, Row(1) + 27, true);
        p.Cells(DisplayFigure.Made, 886, Row(1), 344, 54, 5, 8, Y);
        p.Plug(732, Row(2) - 4, G);
        p.Arrow(844, Row(2) + 27, false);
        p.Cells(DisplayFigure.Used, 886, Row(2), 344, 54, 5, 8, G);
        p.Both($"<path d=\"M{p.X(770)} {p.Y(Row(3) - 6)} l28 10 v20 q0 24 -28 36 q-28 -12 -28 -36 v-20z\" fill=\"none\" stroke=\"{Hex(L)}\" stroke-width=\"7\"/>");
        p.Cells(DisplayFigure.Shield, 850, Row(3) + 8, 380, 34, 1, 0, L);
        p.Sign("generator", 732, Row(4) + 42, 62, Y);
        p.Clock(952, Row(4) + 74, 88);
    }

    /// <summary>For an airlock, a hall or a cabin: this room's air and warmth at its left, the outside's at its right.</summary>
    static void DrawAir(Pen p)
    {
        p.Move(85, 40);
        foreach (var (x, inside, warm, air) in new[] { (10f, true, DisplayFigure.RoomWarm, DisplayFigure.RoomAir), (320f, false, DisplayFigure.OutWarm, DisplayFigure.OutAir) })
        {
            p.Both($"<rect x=\"{p.X(x + 82)}\" y=\"{p.Y(34)}\" width=\"{(inside ? 64f : 39.68f)}\" height=\"64\" fill=\"none\" stroke=\"{Hex(L)}\" stroke-width=\"6\"/><circle cx=\"{p.X(x + (inside ? 114 : 146))}\" cy=\"{p.Y(66)}\" r=\"10.88\" fill=\"{Hex(L)}\"/>");
            p.Sign("extreme_heat", x + 14, 124, 60, Hot);
            p.Sign("extreme_cold", x + 14, 508, 60, 0x9ab8ff);
            p.Thermometer(warm, x + 90, 124, 444);
            p.Ring(air, x + 230, 346, 50);
            p.LitSign(air, NoAir, float.MaxValue, "life_support", x + 203, 319, 54, C);
            p.LitSign(air, 0, NoAir, "no_air", x + 203, 319, 54, R);
        }
        p.Rect(308, 40, 4, 540, Over(L, 0.35f));
    }

    /// <summary>For a reactor room: power made, stored and used.</summary>
    static void DrawPower(Pen p)
    {
        p.Move(85, 40);
        p.Sign("generator", 50, 50, 110, Y);
        p.Line($"M{p.X(190)} {p.Y(105)} h60 m-22 -20 l24 20 l-24 20", L, 9);
        p.Cells(DisplayFigure.Made, 290, 50, 272, 110, 4, 16, Y);
        p.Both($"<rect x=\"{p.X(56)}\" y=\"{p.Y(272)}\" width=\"88\" height=\"66\" fill=\"none\" stroke=\"{Hex(C)}\" stroke-width=\"10\"/>");
        p.Rect(149, 290, 12, 30, C);
        p.Rect(70, 286, 38, 38, C);
        p.Charge(190, 250, 381, 110, 8, 11);
        p.Both($"<path d=\"M{p.X(74)} {p.Y(482)} h62 v30 a31 31 0 0 1 -62 0z\" fill=\"{Hex(G)}\"/>");
        foreach (var (x, y) in new[] { (84f, 456f), (114f, 456f), (99f, 540f) }) p.Rect(x, y, 12, 26, G);
        p.Line($"M{p.X(250)} {p.Y(505)} h-60 m22 -20 l-24 20 l24 20", L, 9);
        p.Cells(DisplayFigure.Used, 290, 450, 272, 110, 4, 16, G);
    }

    /// <summary>For a hangar: whether its force field is up, and whether it holds air.</summary>
    static void DrawBay(Pen p)
    {
        p.Move(85, 40);
        p.Sign("hangar", 220, 36, 180, L);
        p.Rect(90, 262, 24, 240, L);
        p.Rect(506, 262, 24, 240, L);
        for (int i = 0; i < 8; i++) p.Lamp(DisplayFigure.Field, 126, 272 + i * 30, 368, 14, 0.5f, Over(G, 0.95f - 0.06f * i));
        p.Sign("life_support", 84, 530, 54, C);
        p.Cells(DisplayFigure.RoomAir, 160, 540, 370, 34, 1, 0, C);
    }

    /// <summary>For the bridge and where the crew sits: the structure itself, cut through its decks and from above, what is hurt in red; and the air aboard, its charge and its hull.</summary>
    static void DrawShip(Pen p)
    {
        p.View(Diagram.CutX, Diagram.CutY, Diagram.CutWide, Diagram.CutHigh, 0, (Diagram.TopHigh - Diagram.CutHigh) / 2f);
        p.View(Diagram.TopX, Diagram.TopY, Diagram.TopWide, Diagram.TopHigh, Diagram.TopAt / Diagram.Fine, 0);
        p.Sign("life_support", 1860, 120, 90, C);
        p.Cells(DisplayFigure.Aboard, 2000, 142, 480, 46, 1, 0, C);
        p.Battery(1864, 330, C);
        p.Charge(2000, 328, 480, 46, 10, 8);
        p.Sign("bulkhead", 1860, 510, 90, L);
        p.Cells(DisplayFigure.Hull, 2000, 532, 480, 46, 1, 0, L);
    }

    /// <summary>For a cabin's cupboard (owner, 29 Dec, on the drawing of it: "This with a correct ship display"): the structure from above, bow up; under it the air aboard, its charge and its hull.</summary>
    static void DrawCraft(Pen p)
    {
        p.Above(40, 34, 720, 474);
        p.Sign("life_support", 43, 520, 78, C);
        p.Cells(DisplayFigure.Aboard, 146, 542, 606, 34, 1, 0, C);
        p.Battery(44, 603, Y);
        p.Charge(146, 608, 606, 34, 1, 0, Y);
        p.Sign("bulkhead", 43, 652, 78, G);
        p.Cells(DisplayFigure.Hull, 146, 674, 606, 34, 1, 0, G);
    }

    static string Hex(uint c) => "#" + c.ToString("x6", CultureInfo.InvariantCulture);

    /// <summary>A colour as thin as <paramref name="share"/> over the glass, as one plain colour.</summary>
    static uint Over(uint c, float share)
    {
        uint At(int shift) => (uint)MathF.Round((c >> shift & 255) * share + (Glass >> shift & 255) * (1 - share)) << shift;
        return At(16) | At(8) | At(0);
    }

    /// <summary>Draws a display: its dark drawing, the same lit, and its live parts, each laid down as it is drawn.</summary>
    sealed class Pen
    {
        public readonly StringBuilder Drawing = new();
        public readonly List<LivePart> Parts = new();
        public readonly List<ArtSign> Signs = new();
        public readonly List<ArtView> Views = new();
        /// <summary>How far along the strip is taken.</summary>
        public float Along { get; private set; } = Apart;
        readonly float _w, _down, _strip;
        Vector2 _by;

        public Pen(float w, float h) => (_w, _down, _strip) = (w, h + Apart, 2 * (h + Apart));

        /// <summary>What follows is drawn from this corner.</summary>
        public void Move(float x, float y) => _by = new Vector2(x, y);
        public float X(float x) => x + _by.X;
        public float Y(float y) => y + _by.Y;

        void Write(FormattableString svg) => Drawing.Append(svg.ToString(CultureInfo.InvariantCulture));

        /// <summary>Room for a part of the structure's own picture, from this corner of it, in the drawing's units.</summary>
        public void View(float x, float y, float w, float h, float fromX, float fromY)
        {
            Vector2 all = new Vector2(Diagram.Width, Diagram.Height) / Diagram.Fine;
            Views.Add(new(new(X(x), Y(y)), new(w, h), new Vector2(fromX, fromY) / all, new Vector2(w, h) / all));
        }

        /// <summary>Room for the structure from above, its bow up.</summary>
        public void Above(float x, float y, float w, float h) => Views.Add(new(new(X(x), Y(y)), new(w, h), default, default, BowUp: true));

        /// <summary>What never changes.</summary>
        public void Both(FormattableString svg) => Write(svg);
        public void Rect(float x, float y, float w, float h, uint col) => Write($"<rect x=\"{X(x)}\" y=\"{Y(y)}\" width=\"{w}\" height=\"{h}\" fill=\"{Hex(col)}\"/>");
        public void Line(FormattableString path, uint col, float wide) => Drawing.Append(FormattableString.Invariant($"<path d=\"{path.ToString(CultureInfo.InvariantCulture)}\" stroke=\"{Hex(col)}\" stroke-width=\"{wide}\" fill=\"none\"/>"));
        public void Sign(string name, float x, float y, float size, uint col) => Signs.Add(new(name, X(x), Y(y), size, col));

        /// <summary>A shape dark in the one drawing and in its colour in the other.</summary>
        void Lit(Func<uint, FormattableString> svg, uint col)
        {
            Write(svg(D));
            Write($"<g transform=\"translate(0 {_down})\">");
            Write(svg(col));
            Write($"</g>");
        }

        LivePart Add(Vector2[] at, Vector2 from, DisplayFigure? fills, params float[] share)
        {
            var part = new LivePart { At = at, From = at.Select(p => p + from).ToArray(), Fills = fills, Share = share.Length == 1 ? Enumerable.Repeat(share[0], at.Length).ToArray() : share };
            Parts.Add(part);
            return part;
        }

        /// <summary>The upright box round a shape, a little past it.</summary>
        static Vector2[] Box(float x, float y, float w, float h, float past = Past) =>
            new Vector2[] { new(x - past, y - past), new(x + w + past, y - past), new(x + w + past, y + h + past), new(x - past, y + h + past) };

        /// <summary>A bar in <paramref name="n"/> cells, filling to the right.</summary>
        public void Cells(DisplayFigure shows, float x, float y, float w, float h, int n, float gap, uint col)
        {
            float c = (w - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                float at = X(x + i * (c + gap)), top = Y(y), from = i / (float)n, to = (i + 1) / (float)n;
                Lit(k => $"<rect x=\"{at}\" y=\"{top}\" width=\"{c}\" height=\"{h}\" fill=\"{Hex(k)}\"/>", col);
                Add(Box(at, top, c, h), new(0, _down), shows, from, to, to, from);
            }
        }

        /// <summary>The bank's charge in cells: red all along while it is nearly empty, as on every other bar of it.</summary>
        public void Charge(float x, float y, float w, float h, int n, float gap, uint col = C)
        {
            int first = Parts.Count;
            Cells(DisplayFigure.Charge, x, y, w, h, n, gap, col);
            foreach (LivePart lit in Parts.Skip(first).ToList())
            {
                (lit.While, lit.Most) = (DisplayFigure.Low, 0.5f);
                Vector2 red = Swatch(R);
                Parts.Add(new LivePart
                {
                    At = lit.At.Select((p, i) => p + new Vector2(i is 0 or 3 ? Past : -Past, i < 2 ? Past : -Past)).ToArray(), From = lit.At.Select(_ => red).ToArray(),
                    Fills = DisplayFigure.Charge, Share = lit.Share, While = DisplayFigure.Low, Least = 0.5f,
                });
            }
        }

        /// <summary>A bar all of it lit past one share of its figure.</summary>
        public void Lamp(DisplayFigure shows, float x, float y, float w, float h, float past, uint col)
        {
            Lit(k => $"<rect x=\"{X(x)}\" y=\"{Y(y)}\" width=\"{w}\" height=\"{h}\" fill=\"{Hex(k)}\"/>", col);
            Add(Box(X(x), Y(y), w, h), new(0, _down), shows, past);
        }

        /// <summary>A mark across a circle's line, <paramref name="turn"/> radians round from its top, from <paramref name="r0"/> to <paramref name="r1"/> out; lit past a share.</summary>
        void Tick(DisplayFigure shows, float cx, float cy, float turn, float r0, float r1, float wide, float past, uint col)
        {
            var o = new Vector2(MathF.Sin(turn), -MathF.Cos(turn));
            Vector2 mid = new(X(cx), Y(cy)), a = mid + o * r0, b = mid + o * r1, side = new Vector2(-o.Y, o.X) * (wide / 2 + 1); // (no nearer the next mark than that)
            Lit(k => $"<line x1=\"{a.X}\" y1=\"{a.Y}\" x2=\"{b.X}\" y2=\"{b.Y}\" stroke=\"{Hex(k)}\" stroke-width=\"{wide}\"/>", col);
            Add(new[] { a - o * Past + side, a - o * Past - side, b + o * Past - side, b + o * Past + side }, new(0, _down), shows, past);
        }

        /// <summary>A plain colour in the strip: any part of any size may show it.</summary>
        Vector2 Swatch(uint col)
        {
            Vector2 at = Take(24, 24);
            Write($"<rect x=\"{at.X}\" y=\"{at.Y}\" width=\"24\" height=\"24\" fill=\"{Hex(col)}\"/>");
            return at + new Vector2(12);
        }

        /// <summary>Room in the strip, its corner.</summary>
        Vector2 Take(float w, float h)
        {
            var at = new Vector2(Along, _strip + Apart / 2);
            Along += w + Apart;
            return at;
        }

        /// <summary>
        /// A piece that moves, drawn upright in the strip in a box <paramref name="w"/> by <paramref name="h"/> by what <paramref name="svg"/> says from the box's own corner:
        /// it stands with that corner at (x, y), turned by <paramref name="turned"/> round <paramref name="pivot"/>, while its figure is nothing.
        /// </summary>
        LivePart Hand(DisplayFigure moves, float x, float y, float w, float h, string svg, Vector2 pivot, float turned = 0)
        {
            Vector2 at = Take(w + 4, h + 4) + new Vector2(2);
            Write($"<g transform=\"translate({at.X} {at.Y})\">");
            Drawing.Append(svg).Append("</g>");
            var (sin, cos) = MathF.SinCos(turned);
            Vector2 about = pivot + _by;
            Vector2[] box = Box(X(x), Y(y), w, h);
            var part = new LivePart
            {
                At = box.Select(p => p - about).Select(p => about + new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos)).ToArray(), From = Box(at.X, at.Y, w, h),
                Share = Enumerable.Repeat(-1f, 4).ToArray(), Moves = moves, Pivot = about,
            };
            Parts.Add(part);
            return part;
        }

        /// <summary>A sign there only while its figure is from one share up to another.</summary>
        public void LitSign(DisplayFigure shows, float least, float most, string name, float x, float y, float size, uint col)
        {
            Vector2 at = Take(size, size);
            Signs.Add(new(name, at.X, at.Y, size, col));
            Parts.Add(new LivePart
            {
                At = Box(X(x), Y(y), size, size), From = Box(at.X, at.Y, size, size), Share = Enumerable.Repeat(-1f, 4).ToArray(), While = shows, Least = least, Most = most,
            });
        }

        /// <summary>
        /// Forty steps of speed over two thirds of a turn, a hand at them; and round the ship in its middle the way it moves, against the way it points. All dark for what doesn't fly.
        /// </summary>
        public void Dial(float cx, float cy)
        {
            const float From = -MathF.PI * 2 / 3, Whole = MathF.PI * 4 / 3;
            for (int i = 0; i <= 40; i++) Tick(DisplayFigure.Speed, cx, cy, From + Whole * i / 40, i % 5 == 0 ? 192 : 214, 250, i % 5 == 0 ? 13 : 8, (i - 0.5f) / 40, C);
            Hand(DisplayFigure.Speed, cx - 13, cy - 184, 26, 57, FormattableString.Invariant($"<path d=\"M13 0 L0.2 56.6 L25.8 56.6z\" fill=\"{Hex(Y_)}\"/>"), new(cx, cy), From).Turn = Whole;
            Both($"<circle cx=\"{X(cx)}\" cy=\"{Y(cy)}\" r=\"104\" fill=\"none\" stroke=\"{Hex(D)}\" stroke-width=\"10\"/>");
            Lit(k => $"<path d=\"M{X(cx)} {Y(cy - 52)} l26 34 v60 h-52 v-60z\" fill=\"none\" stroke=\"{Hex(k)}\" stroke-width=\"6\"/>", L);
            Add(Box(X(cx - 29), Y(cy - 57), 58, 102), new(0, _down), DisplayFigure.Speed, -0.5f);
            Hand(DisplayFigure.Drift, cx - 16, cy - 120, 32, 54, FormattableString.Invariant($"<circle cx=\"16\" cy=\"16\" r=\"16\" fill=\"{Hex(G)}\"/><rect x=\"12\" y=\"30\" width=\"8\" height=\"24\" fill=\"{Hex(G)}\"/>"), new(cx, cy)).Turn = MathF.Tau;
        }

        const uint Y_ = Display.Y;

        /// <summary>Its height over the ground beside a ladder of ten steps. All dark where there is no ground.</summary>
        public void Ladder(float x, float y, float h)
        {
            for (int i = 0; i < 10; i++) Lamp(DisplayFigure.Height, x, y + h * i / 10 - 2.5f, i % 5 == 0 ? 34 : 20, 5, -0.5f, Over(L, 0.6f));
            Lit(k => $"<path d=\"M{X(x - 10)} {Y(y + h)} h84 M{X(x - 6)} {Y(y + h + 18)} l14 -18 M{X(x + 16)} {Y(y + h + 18)} l14 -18 M{X(x + 38)} {Y(y + h + 18)} l14 -18\" stroke=\"{Hex(k)}\" stroke-width=\"6\" fill=\"none\"/>", L);
            Add(Box(X(x - 12), Y(y + h - 3), 88, 24), new(0, _down), DisplayFigure.Height, -0.5f);
            Hand(DisplayFigure.Height, x + 40, y + h - 16, 26, 32, FormattableString.Invariant($"<path d=\"M0 16 l26 -16 v32z\" fill=\"{Hex(Y_)}\"/>"), default).Slide = new(0, -h);
        }

        /// <summary>An hour round, a mark a minute, lit for each minute the fuel lasts: a full ring is an hour or more. Its long hand points at them, its short one stays up.</summary>
        public void Clock(float cx, float cy, float r)
        {
            for (int i = 0; i < 60; i++) Tick(DisplayFigure.Fuel, cx, cy, MathF.Tau * i / 60, r - (i % 5 == 0 ? 26 : 16), r, i % 5 == 0 ? 8 : 5, i / 60f, Y_);
            foreach (var (reach, turn) in new[] { (0.3f, 0f), (0.62f, MathF.Tau) })
                Hand(DisplayFigure.Fuel, cx - 4, cy - r * reach, 8, r * reach + 4, FormattableString.Invariant($"<rect width=\"8\" height=\"{r * reach + 4}\" fill=\"{Hex(L)}\"/>"), new(cx, cy)).Turn = turn;
        }

        /// <summary>Cold below, hot above, the band one stands bare let in green; its column blue, green or orange as it is colder, within it or hotter.</summary>
        public void Thermometer(DisplayFigure shows, float x, float y, float h)
        {
            Rect(x, y, 34, h, D);
            Rect(x, y + h * (1 - WarmTo), 34, h * (WarmTo - WarmFrom), Over(G, 0.38f));
            for (int i = 0; i <= 8; i++) Rect(x - 14, y + h * i / 8 - 2, 8, 4, Over(L, 0.5f));
            foreach (var (col, least, most) in new[] { (Cold, float.MinValue, WarmFrom), (G, WarmFrom, WarmTo + 1e-4f), (Hot, WarmTo + 1e-4f, float.MaxValue) })
            {
                Vector2 from = Swatch(col);
                Vector2[] at = Box(X(x), Y(y), 34, h, 0);
                Parts.Add(new LivePart { At = at, From = at.Select(_ => from).ToArray(), Fills = shows, Share = new[] { 1f, 1f, 0f, 0f }, While = shows, Least = least, Most = most });
            }
            Hand(shows, x + 44, y + h - 13, 22, 26, FormattableString.Invariant($"<path d=\"M0 13 l22 -13 v26z\" fill=\"{Hex(L)}\"/>"), default).Slide = new(0, -h);
        }

        /// <summary>A ring filling clockwise from its top.</summary>
        public void Ring(DisplayFigure shows, float cx, float cy, float r)
        {
            const int Steps = 48;
            const float Half = 12;
            Lit(k => $"<circle cx=\"{X(cx)}\" cy=\"{Y(cy)}\" r=\"{r}\" fill=\"none\" stroke=\"{Hex(k)}\" stroke-width=\"{Half * 2}\"/>", C);
            Vector2 mid = new(X(cx), Y(cy));
            Vector2 On(int i, float at) => mid + new Vector2(MathF.Sin(MathF.Tau * i / Steps), -MathF.Cos(MathF.Tau * i / Steps)) * at;
            for (int i = 0; i < Steps; i++)
                Add(new[] { On(i, r + Half + Past), On(i + 1, r + Half + Past), On(i + 1, r - Half - Past), On(i, r - Half - Past) }, new(0, _down), shows,
                    i / (float)Steps, (i + 1) / (float)Steps, (i + 1) / (float)Steps, i / (float)Steps);
        }

        // ---- symbols the sign set has none of

        public void Arrow(float x, float y, bool right)
        {
            int s = right ? 1 : -1;
            Line($"M{X(x) - 24 * s} {Y(y)} h{46 * s} m{-20 * s} -18 l{20 * s} 18 l{-20 * s} 18", L, 8);
        }

        public void Battery(float x, float y, uint col)
        {
            Both($"<rect x=\"{X(x)}\" y=\"{Y(y)}\" width=\"66\" height=\"44\" fill=\"none\" stroke=\"{Hex(col)}\" stroke-width=\"7\"/>");
            Rect(x + 69, y + 12, 9, 20, col);
            Rect(x + 12, y + 12, 26, 20, col);
        }

        public void Plug(float x, float y, uint col)
        {
            Rect(x + 16, y, 8, 18, col);
            Rect(x + 36, y, 8, 18, col);
            Both($"<path d=\"M{X(x + 6)} {Y(y + 18)} h48 v14 a24 20 0 0 1 -48 0z\" fill=\"{Hex(col)}\"/>");
            Rect(x + 26, y + 50, 8, 14, col);
        }
    }
}
