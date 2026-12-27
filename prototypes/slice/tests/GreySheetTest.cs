using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using GalHack.Testing;
using Slice.Game;
using Slice.Player;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The greyed sheets (T7.38-T7.43 slice 4): every piece drawn by the game's own look code and mesher, one matte grey laid over it
/// (no glow, no motion), on a light grey floor with a 1 m grid under plain light, the sleeper's body (1.8 m) greyed beside each
/// row, each piece captioned with its id. Sheets of 1920 by 1080: the device ladders (each kind's tiers from T1 up, a row a style),
/// the weapons, the shape families, the living set and its joins, and one furnished cabin from outside, roof off, and from inside
/// at eye height; the cryopod, shut, open and dead, with the body standing in each (GreySheetTest.Cryopod.cs); and every device kind
/// from all six sides (GreySheetTest.Sides.cs, sides-*.png). Saves greyed-*.png and quits, 0 when every sheet saved and every check passed. Headless (as the gate runs it), it starts itself again in a window
/// (<see cref="GalHack.Testing.Windowed"/>). Run (--only=cryopod or --only=sides: those sheets alone):
///   tools\test.ps1 -Project prototypes/slice -Scene res://tests/GreySheetTest.tscn -Extra --dir=PATH
/// </summary>
public partial class GreySheetTest : Node
{
    const int W = 1920, H = 1080, TitleBand = 40, CaptionBand = 50;
    /// <summary>How wide a strip may grow before the next ladder starts a strip of its own, m.</summary>
    const float Packed = 24f;
    /// <summary>Where the strips' camera looks from: the front (-z), a little from the -x side, about 25° up.</summary>
    static readonly Vector3 Look = new Vector3(-0.3f, 0.5f, -1f).Normalized();

    SubViewport _view;
    Camera3D _cam;
    Node3D _stage;
    Control _ui;
    OmniLight3D _lamp;
    DirectionalLight3D _sun;
    MeshInstance3D _floor;
    Catalogue _cat;
    BlockType _iron;
    string _dir, _only;
    int _wanted, _saved;
    Image _shot;
    IEnumerator<int> _run;
    readonly StandardMaterial3D _grey = new() { AlbedoColor = new Color(0.62f, 0.62f, 0.62f), Roughness = 0.9f };
    readonly StandardMaterial3D _clear = new()
    {
        AlbedoColor = new Color(0.62f, 0.62f, 0.62f, 0.35f), Roughness = 0.9f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
    };

    /// <summary>One strip of a sheet: a structure of pieces in a line along -x (the screen's right), people, captions and titles.</summary>
    sealed class Strip
    {
        public Structure S;
        /// <summary>The next free cell column, counted along -x.</summary>
        public int C;
        public readonly List<(string Text, Vector3 At, bool Title)> Labels = new();
        public readonly List<Vector3> People = new();
    }

    /// <summary>A ladder: a titled run of pieces beside a person, laid into a strip.</summary>
    sealed record Ladder(string Title, List<Piece> Pieces);

    /// <summary>A piece: a block (type, style, turn, shape), or a group built by hand (joins), its caption and its width and depth in cells.</summary>
    sealed record Piece(string Caption, int Width, int Depth, Action<Structure, Int3> Build);

    public override void _Ready()
    {
        if (GalHack.Testing.Windowed.Relaunch(this, 780) is int code)
        {
            SetProcess(false); // the windowed run did the work: nothing is left to draw here
            GetTree().Quit(code);
            return;
        }
        GalHack.Testing.Backstop.Limit(12); // inside the relaunch's 13 minutes, inside the gate's 15
        _dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", ".proof", "grey"));
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--dir=")) _dir = a[6..];
            if (a.StartsWith("--only=")) _only = a[7..];
        }
        System.IO.Directory.CreateDirectory(_dir);
        Boot.ResourceMount.Mount();
        _cat = GameData.Shared.Catalogue;
        _iron = _cat.Type("iron-plated");
        Studio();
        _run = Run().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            GD.Print($"FAIL  grey sheets threw: {e}"); // (printed, so a windowed run passes it on)
            more = false;
            _wanted++;
        }
        if (more) return;
        SetProcess(false);
        bool ok = _saved == _wanted && GalHack.Testing.Checks.Failures == 0;
        GD.Print(ok ? $"ALL PASSED ({_saved} sheets saved, {GalHack.Testing.Checks.Looks} LOOK)" : $"{_wanted - _saved} SHEET(S) NOT SAVED ({_saved} saved), {GalHack.Testing.Checks.Failures} CHECK(S) FAILED, {GalHack.Testing.Checks.Looks} LOOK");
        GetTree().Quit(ok ? 0 : 1);
    }

    IEnumerable<int> Run()
    {
        Audit();
        if (_only == "booth") // the healing booth's looks
        {
            foreach (int x in Booths()) yield return x;
            yield break;
        }
        if (_only == "lights")
        {
            foreach (int x in Lights()) yield return x;
            yield break;
        }
        if (_only == "fabricators")
        {
            foreach (int x in Fabricators()) yield return x;
            yield break;
        }
        if (_only?.StartsWith("tiers:") == true)
        {
            foreach (int x in Tiers(_only[6..])) yield return x;
            yield break;
        }
        if (_only == "containers")
        {
            foreach (int x in Containers()) yield return x;
            yield break;
        }
        if (_only == "living") // the living fittings in their own colours
        {
            Daylight();
            foreach (int x in Sheets("living", Living(), greyed: false, packed: 17)) yield return x;
            yield break;
        }
        // (--only=cryopod, --only=sides: those sheets alone.)
        if (_only == null)
        {
            foreach (int x in Sheets("greyed-devices", Devices(t => t.Page == null))) yield return x;
            foreach (int x in Sheets("greyed-weapons", Devices(t => t.Page != null))) yield return x;
            foreach (int x in Sheets("greyed-shapes", Shapes())) yield return x;
            foreach (int x in Sheets("greyed-living", Living())) yield return x;
            foreach (int x in Cabin()) yield return x;
            foreach (int x in Desks()) yield return x;
            foreach (int x in Lifts()) yield return x;
        }
        if (_only != "sides")
            foreach (int x in Cryopod()) yield return x;
        if (_only != "cryopod")
            foreach (int x in Sides()) yield return x; // last: it turns the studio's light
    }

    /// <summary>
    /// The grav lift (owner, 14 Dec: "a wireframe, 2x2x2 in size", "LED lights along its struts to show its active"), both its styles
    /// for the owner to pick between: A, open (four struts and four top rails; a stacked block's struts stand on the rails below) and
    /// B, the full twelve-edge frame. Each as one block and a stack of three on a deck, someone walking into each stack, greyed; the same
    /// in colour with power (the LEDs lit) and without (out); close up, greyed, where each stack's first and second frames meet; and
    /// lit, from inside the open shaft at eye height looking up.
    /// </summary>
    IEnumerable<int> Lifts()
    {
        _view.Size = new Vector2I(W, H);
        _cam.Projection = Camera3D.ProjectionType.Perspective;
        _lamp.Visible = false;
        var s = new Structure(_cat) { Name = "Lifts", Mode = CoreMode.Base };
        BlockType lift = _cat.Type("grav-lift");
        for (int x = -1; x <= 14; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, _iron));
        // Each style, one block and a stack of three: A (open: four struts and four top rails) and B (the full twelve-edge frame).
        foreach (var (x0, style) in new[] { (0, 0), (8, 1) })
        {
            s.Set(Footprint.AnchorFor(lift, Orientations.Identity, new Int3(x0, 1, 0)), Building.Make(s, lift, style: style));
            for (int k = 0; k < 3; k++) s.Set(Footprint.AnchorFor(lift, Orientations.Identity, new Int3(x0 + 3, 1 + 2 * k, 0)), Building.Make(s, lift, style: style));
        }
        s.Set(new Int3(6, 1, 1), Building.Make(s, _cat.CoreType)); // their power, on the plinth between them
        Building.Legal(s);
        var labels = new List<(string, Vector3, bool)>
        {
            ("open", new Vector3(0.5f, 0.5f, -2.2f), false), ("open x3", new Vector3(3.5f, 0.5f, -2.2f), false),
            ("full frame", new Vector3(8.5f, 0.5f, -2.2f), false), ("full frame x3", new Vector3(11.5f, 0.5f, -2.2f), false),
        };
        Vector3 at = new(6.5f, 2.6f, 0.5f);
        foreach (var (name, greyed, powered) in new[] { ("greyed-lift", true, true), ("greyed-lift-lit", false, true), ("greyed-lift-dark", false, false) })
        {
            Show(s, greyed);
            foreach (MeshInstance3D m in _stage.GetChildren().SelectMany(n => n.GetChildren()).OfType<MeshInstance3D>())
                m.SetInstanceShaderParameter("powered", powered ? 1f : 0f);
            // Someone stepping into each stack from the deck, through its front, facing in.
            Person(new Vector3(3.5f, 0.5f, -0.35f), turned: true);
            Person(new Vector3(11.5f, 0.5f, -0.35f), turned: true);
            _cam.Fov = 40f;
            _cam.LookAtFromPosition(at + new Vector3(-0.35f, 0.3f, -1f).Normalized() * 19f, at, Vector3.Up);
            for (int f = 0; f < 2; f++) yield return 0;
            Captions(labels);
            for (int f = 0; f < 5; f++) yield return 0;
            Save(_view.GetTexture().GetImage(), name + ".png");
        }
        // Where each stack's first frame meets the second, 2 m over the deck (its top at 0.5): its -x -z corner, from outside.
        foreach (var (name, x) in new[] { ("greyed-lift-join", 2.5f), ("greyed-lift-join-full", 10.5f) })
        {
            Show(s);
            Vector3 join = new(x, 2.5f, -0.5f);
            _cam.Fov = 30f;
            _cam.LookAtFromPosition(join + new Vector3(-1f, 0.25f, -1f).Normalized() * 0.7f, join, Vector3.Up);
            for (int f = 0; f < 2; f++) yield return 0;
            Captions(new List<(string, Vector3, bool)>());
            for (int f = 0; f < 5; f++) yield return 0;
            Save(_view.GetTexture().GetImage(), name + ".png");
        }
        // Lit, from inside the open stack's bottom block at eye height (1.62 m over the deck), looking up the shaft.
        Show(s, false);
        foreach (MeshInstance3D m in _stage.GetChildren().SelectMany(n => n.GetChildren()).OfType<MeshInstance3D>())
            m.SetInstanceShaderParameter("powered", 1f);
        Vector3 eye = new(3.5f, 0.5f + 1.62f, 0.5f); // the bottom block's middle
        _cam.Fov = 75f;
        _cam.LookAtFromPosition(eye, eye + new Vector3(0.35f, 1f, 0.2f), Vector3.Forward);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(new List<(string, Vector3, bool)>());
        for (int f = 0; f < 5; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "greyed-lift-up.png");
    }

    /// <summary>
    /// Prints, for every look of every component (each style and joining form), what lies outside its box and what reaches no face it
    /// attaches by through the parts and detail it touches (what floats): what the sheets are looked over for, in numbers.
    /// </summary>
    void Audit()
    {
        foreach (BlockType t in _cat.Types.Skip(1).Where(t => !t.IsArmor))
            foreach (var (style, k) in (t.Styles ?? new[] { t }).Select((x, i) => (x, i)))
                foreach (var (look, form) in (style.Forms ?? new[] { style }).Select((x, i) => (x, i)))
                {
                    string name = Catalogue.StyledKey(t, k) + (look.Forms != null || style.Forms != null ? $"#{form}" : "");
                    var all = look.Parts.Concat(look.Detail).ToList();
                    System.Numerics.Vector3 size = new(t.Size.X, t.Size.Y, t.Size.Z);
                    float over = all.SelectMany(q => q.Polygons).SelectMany(q => q.Points)
                        .Select(v => System.Numerics.Vector3.Max(System.Numerics.Vector3.Abs(v) - new System.Numerics.Vector3(0.5f), System.Numerics.Vector3.Zero) * size)
                        .Select(v => MathF.Max(v.X, MathF.Max(v.Y, v.Z))).DefaultIfEmpty(0f).Max();
                    if (over > 0.0005f) GD.Print($"audit, outside its box: {name} by {over * 100:0.0} cm");
                    var loose = LivingTest.Floating(t, all);
                    if (loose.Count > 0)
                        GD.Print($"audit, floats: {name}: {string.Join("; ", loose.Select(i => $"{(i < look.Parts.Count ? "part" : "detail")} {all[i].Style} at {((all[i].Min + all[i].Max) * 0.5f + new System.Numerics.Vector3(0.5f)) * size:F2} m"))}");
                }
    }

    // ---- what goes on the sheets ----------------------------------------------------------------------------------

    static int Tier(BlockType t) => Regex.Match(t.Id, @"-t(\d+)$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    /// <summary>The upright turn that sets a look's front facing the camera (-z); none for a look with no front or one facing up or down.</summary>
    internal static int Facing(BlockType look) => look.Front is Dir f && f != Dir.PosY && f != Dir.NegY
        ? Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, f) == Dir.NegZ && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY)
        : Orientations.Identity;

    /// <summary>A block as a piece: in its style, its front to the camera, held by what it attaches to when it doesn't stand on the floor.</summary>
    Piece One(BlockType t, int style, ShapeDef shape = null, string caption = null, BlockFlags flags = BlockFlags.None)
    {
        BlockType look = t.Styles is BlockType[] styles ? styles[style] : t;
        int rot = shape == null ? Facing(look) : Orientations.Identity;
        var (min, max) = Footprint.Box(t, rot);
        Int3 size = max - min + Footprint.One;
        return new Piece(caption ?? Catalogue.StyledKey(t, style), size.X, size.Z, (s, low) =>
        {
            var (a, b) = LivingTest.At(s, t, low, rot, style, shape);
            b.Flags |= flags;
            s.Set(a, b);
            Hold(s, t, a, b);
        });
    }

    /// <summary>
    /// What a piece that doesn't stand on the floor hangs from, in iron: a wall behind it (attached at its back), else a beam over
    /// it (attached at its top), else plating on its one mount face.
    /// </summary>
    void Hold(Structure s, BlockType t, Int3 anchor, Block b)
    {
        var faces = Dirs.All.Where(d => BlockType.Has(t.AttachFaces, d)).Select(d => Orientations.ToWorld(b.Rot, d)).ToList();
        if (faces.Count == 0 || faces.Contains(Dir.NegY)) return;
        Dir on = faces.Contains(Dir.PosZ) ? Dir.PosZ : faces.Contains(Dir.PosY) ? Dir.PosY : faces[0];
        var cells = s.CellsOf(anchor, b).ToHashSet();
        foreach (Int3 c in cells)
            if (!cells.Contains(c + on.Vec()) && !s.Has(c + on.Vec())) s.Set(c + on.Vec(), Building.Make(s, _iron));
    }

    /// <summary>Device ladders: each kind's tiers from T1 up, a ladder a style (weapons by their page).</summary>
    IEnumerable<Ladder> Devices(Func<BlockType, bool> which)
    {
        var kinds = _cat.Types.Skip(1).Where(t => !t.IsArmor && t.Living == null && which(t))
            .GroupBy(t => t.Page ?? t.Function).OrderBy(g => g.Min(t => t.Index));
        foreach (var kind in kinds)
        {
            var types = kind.OrderBy(Tier).ThenBy(t => t.Cells).ThenBy(t => t.Index).ToList();
            int styles = types.Max(t => t.StyleCount);
            if (kind.Key == types[0].Page)
                // Weapons: a ladder a page of the weapons' tile table, each weapon in each of its styles.
                yield return new Ladder(kind.Key, types.SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => One(t, k))).ToList());
            else
                for (int k = 0; k < styles; k++)
                    yield return new Ladder((kind.Key == "" ? types[0].Id : kind.Key) + (styles > 1 ? $"  style {types.Select(t => t.Styles).First(st => st != null && k < st.Length)[k].StyleName}" : ""),
                        types.Where(t => k < t.StyleCount).Select(t => One(t, k)).ToList());
        }
    }

    /// <summary>The shape families, a ladder each, every shape in iron plating as it stands unturned.</summary>
    IEnumerable<Ladder> Shapes() => _cat.ShapeFamilies.Select(f => new Ladder(f.Name, f.Shapes.Select(sh => One(_iron, 0, sh, sh.Id)).ToList()));

    /// <summary>The living set: each fitting, its sizes and styles, a ladder a kind; then the joins.</summary>
    IEnumerable<Ladder> Living()
    {
        var living = _cat.Types.Skip(1).Where(t => t.Living != null && ((t.Head ?? t) == t || t.Group != null));
        foreach (var kind in living.GroupBy(t => t.Group ?? t.Function).OrderBy(g => g.Min(t => t.Index)))
            yield return new Ladder(kind.Key, kind.SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => One(t, k))).ToList());

        BlockType Type(string id) => _cat.Type(id);
        void Put(Structure s, string id, Int3 low, Dir front = Dir.NegZ)
        {
            var (a, b) = LivingTest.At(s, Type(id), low, LivingTest.Facing(front));
            s.Set(a, b);
            Hold(s, Type(id), a, b);
        }
        // A run along a back wall (fronts -z) turning a corner at its L unit to a run along a side wall (fronts toward the run's open side).
        // An L: a run of a units, the corner unit, and b more turned across.
        Piece Corner(string id, int a, int b) => new($"{id} {a} + corner + {b}", a + 1, b + 1, (s, o) =>
        {
            for (int x = 0; x < a; x++) Put(s, id, o + new Int3(x, 0, b));
            Put(s, id, o + new Int3(a, 0, b));
            for (int z = 0; z < b; z++) Put(s, id, o + new Int3(a, 0, z), Dir.NegX);
        });
        Piece Bunk(int high) => new($"bed x{high} (bunk)", 1, 2, (s, o) =>
        {
            for (int y = 0; y < high; y++) Put(s, "bed", o + new Int3(0, y, 0));
            GD.Print($"bunk {high} high: forms {string.Join(" ", Enumerable.Range(0, high).Select(y => s.Get(LivingTest.At(s, Type("bed"), o + new Int3(0, y, 0), Orientations.Identity).Anchor).Shape))}");
        });
        Piece Run(string id, int n) => new($"{id} x{n}", n, 1, (s, o) => { for (int x = 0; x < n; x++) Put(s, id, o + new Int3(x, 0, 0)); });
        yield return new Ladder("joins", new List<Piece> { Corner("counter-1x1x1", 3, 2), Corner("desk-1x1x1", 1, 1), Run("desk-1x1x1", 5), Bunk(2), Bunk(3) });
    }

    // ---- strips into sheets ----------------------------------------------------------------------------------------

    /// <summary>Lays the ladders into strips (several to a strip while it stays within <paramref name="packed"/> metres), shoots each, and packs them into sheets.</summary>
    IEnumerable<int> Sheets(string name, IEnumerable<Ladder> ladders, bool greyed = true, float packed = Packed)
    {
        static int Gap(int depth) => 1 + (int)MathF.Ceiling(0.45f * depth);
        static int Span(Piece p) => p.Width + Gap(p.Depth);
        var strips = new List<Strip>();
        Strip now = null;
        foreach (Ladder ladder in ladders)
        {
            // A ladder wider than a strip is split between strips, between its pieces.
            var parts = new List<List<Piece>> { new() };
            int width = 2;
            foreach (Piece p in ladder.Pieces)
            {
                if (parts[^1].Count > 0 && width + Span(p) > packed + 4) { parts.Add(new()); width = 2; }
                parts[^1].Add(p);
                width += Span(p);
            }
            for (int i = 0; i < parts.Count; i++)
            {
                int need = 2 + parts[i].Sum(Span);
                if (now == null || now.C + need > packed) strips.Add(now = new Strip { S = new Structure(_cat) });
                // The person at the ladder's left, its title over them.
                now.People.Add(new Vector3(-now.C, -0.5f, 0.3f));
                now.Labels.Add((parts.Count > 1 ? $"{ladder.Title} ({i + 1}/{parts.Count})" : ladder.Title, new Vector3(-now.C + 0.6f, 1.9f, 0f), true));
                now.C += 2;
                foreach (Piece p in parts[i])
                {
                    Int3 low = new(-(now.C + p.Width - 1), 0, 0);
                    p.Build(now.S, low);
                    now.Labels.Add((p.Caption, new Vector3(low.X + (p.Width - 1) * 0.5f, -0.5f, -0.5f), false));
                    now.C += Span(p);
                }
            }
        }
        var shots = new List<Image>();
        foreach (Strip st in strips)
        {
            foreach (int x in Shoot(st, greyed)) yield return x;
            shots.Add(_shot);
        }
        // Into sheets, top to bottom, a thin rule between strips.
        var sheets = new List<Image>();
        int y = H;
        foreach (Image shot in shots)
        {
            if (y + shot.GetHeight() > H)
            {
                var sheet = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
                sheet.Fill(new Color(0.83f, 0.83f, 0.83f));
                sheets.Add(sheet);
                y = 0;
            }
            sheets[^1].BlitRect(shot, new Rect2I(0, 0, W, shot.GetHeight()), new Vector2I(0, y));
            y += shot.GetHeight();
            sheets[^1].FillRect(new Rect2I(0, Math.Min(y, H - 2), W, 2), new Color(0.35f, 0.35f, 0.38f));
            y += 2;
        }
        for (int i = 0; i < sheets.Count; i++) Save(sheets[i], $"{name}-{i + 1}.png");
    }

    /// <summary>Shoots one strip into <see cref="_shot"/>: framed whole, 1920 wide, at most 150 px a metre and half a sheet tall.</summary>
    IEnumerable<int> Shoot(Strip st, bool greyed = true)
    {
        Aabb box = Show(st.S, greyed);
        // Framed on what is there: each block's own box and each person's (the strip's whole box overreaches on screen).
        var boxes = st.S.Blocks().Select(x => st.S.CellsOf(x.pos, x.block).Select(q => new Aabb(new Vector3(q.X, q.Y, q.Z) - Vector3.One * 0.5f, Vector3.One))
            .Aggregate((a, b) => a.Merge(b))).ToList();
        foreach (Vector3 p in st.People) boxes.Add(Person(p));
        boxes.AddRange(st.Labels.Where(l => l.Title).Select(l => new Aabb(l.At, new Vector3(0.1f, 0.4f, 0.1f)))); // room for the titles
        box = boxes.Aggregate(box, (a, b) => a.Merge(b));
        _lamp.Visible = false;
        _cam.Projection = Camera3D.ProjectionType.Orthogonal;
        Vector3 c = box.GetCenter();
        _cam.LookAtFromPosition(c + Look * 80f, c, Vector3.Up);
        Basis bs = _cam.GlobalTransform.Basis;
        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
        foreach (Aabb one in boxes)
            for (int i = 0; i < 8; i++)
            {
                Vector3 d = one.GetEndpoint(i) - c;
                float u = d.Dot(bs.X), v = d.Dot(bs.Y);
                (x0, x1, y0, y1) = (MathF.Min(x0, u), MathF.Max(x1, u), MathF.Min(y0, v), MathF.Max(y1, v));
            }
        float wide = x1 - x0 + 1.6f, tall = y1 - y0 + 0.4f;
        // Two strips to a sheet, unless that would shrink a strip below 45 px a metre (a sheet of its own then).
        float ppm = MathF.Min(MathF.Min(W / wide, 150f), (H / 2 - 1 - TitleBand - CaptionBand) / tall);
        if (ppm < 45f) ppm = MathF.Min(W / wide, (H - TitleBand - CaptionBand) / tall);
        int h = Math.Max(Math.Min(H, (int)(tall * ppm) + TitleBand + CaptionBand), 240);
        _view.Size = new Vector2I(W, h);
        _cam.Size = h / ppm;
        // The content's middle sits between the title band above and the captions below.
        Vector3 mid = c + bs.X * ((x0 + x1) * 0.5f) + bs.Y * ((y0 + y1) * 0.5f - (CaptionBand - TitleBand) * 0.5f / ppm);
        _cam.LookAtFromPosition(mid + Look * 80f, mid, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(st.Labels);
        for (int f = 0; f < 5; f++) yield return 0;
        _shot = _view.GetTexture().GetImage();
        _shot.Convert(Image.Format.Rgba8);
    }

    // ---- the cabin ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// A small cabin, 6 by 4 cells inside and 3 m high, on its own floor: quarters (a bunk two high, a locker, a desk and its seat, a
    /// chest, a rug) and a galley corner (a counter run along the back wall turning its L down the side wall: counter, hob, sink,
    /// fridge), a door in the front wall, the core outside. Each fitting placed by the building rules in a modern style.
    /// </summary>
    (Structure S, List<(string, Vector3, bool)> Labels) Furnished(bool roof)
    {
        var s = new Structure(_cat) { Name = "Cabin", Mode = CoreMode.Base };
        Block Iron() => Building.Make(s, _iron);
        for (int x = -1; x <= 7; x++)
            for (int z = -1; z <= 4; z++)
            {
                s.Set(new Int3(x, 0, z), Iron());
                if (x == 7) continue; // a strip outside the east wall for the core
                if (roof) s.Set(new Int3(x, 4, z), Iron());
                for (int y = 1; y <= 3; y++)
                    if (x == -1 || x == 6 || z == -1 || z == 4) s.Set(new Int3(x, y, z), Iron());
            }
        s.Set(new Int3(7, 1, 3), Building.Make(s, _cat.CoreType));
        s.Clear(new Int3(3, 1, -1));
        s.Clear(new Int3(3, 2, -1));
        s.Set(new Int3(3, 1, -1), Building.Make(s, _cat.Type("door-plain-1x2x1")));
        if (roof)
        {
            int up = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY);
            foreach (Int3 c in new[] { new Int3(1, 3, 1), new Int3(4, 3, 1) }) s.Set(c, Building.Make(s, _cat.Type("light"), rot: up));
        }
        var labels = new List<(string, Vector3, bool)>();
        void P(string id, Int3 low, Dir front = Dir.NegZ)
        {
            BlockType t = _cat.Type(id);
            int style = Math.Max(0, Catalogue.StyleFor(t, "old-mid"));
            var (a, b) = LivingTest.At(s, t, low, LivingTest.Facing(front), style);
            PlaceError e = Building.Place(s, a, b, GalHack.Claims.Claim.None);
            if (e != PlaceError.None)
            {
                GD.Print($"cabin: {id} at {low} refused by the building rules ({e}); set anyway");
                s.Set(a, b);
            }
            var cells = s.CellsOf(a, b).ToList();
            Vector3 mid = cells.Aggregate(Vector3.Zero, (m, q) => m + new Vector3(q.X, q.Y, q.Z)) / cells.Count;
            labels.Add((Catalogue.StyledKey(t, style), new Vector3(mid.X, cells.Min(q => q.Y) - 0.5f, mid.Z), false));
        }
        // Quarters: the bunk along the west wall, its head to the front wall, used from the room; a chest by the desk; a locker in the corner; the desk on the back wall, its seat drawn up.
        P("bed", new Int3(0, 1, 0), Dir.PosZ);
        P("bed", new Int3(0, 2, 0), Dir.PosZ);
        P("locker", new Int3(0, 1, 3));
        P("desk-1x1x1", new Int3(1, 1, 3));
        P("seat", new Int3(1, 1, 2), Dir.PosZ);
        P("chest", new Int3(2, 1, 3));
        P("rug", new Int3(2, 1, 1));
        // The galley corner: counter and hob along the back wall, the L unit in the corner, the sink and fridge down the east wall.
        P("counter-1x1x1", new Int3(3, 1, 3));
        P("hob", new Int3(4, 1, 3));
        P("counter-1x1x1", new Int3(5, 1, 3));
        P("sink", new Int3(5, 1, 2), Dir.NegX);
        P("fridge", new Int3(5, 1, 1), Dir.NegX);
        GD.Print($"cabin: the galley's corner unit is form {s.Get(new Int3(5, 1, 3)).Shape % _cat.Type("counter-1x1x1").FormCount}");
        return (s, labels);
    }

    IEnumerable<int> Cabin()
    {
        _view.Size = new Vector2I(W, H);
        _cam.Projection = Camera3D.ProjectionType.Perspective;
        // Outside, the roof off: from the south-east, above; a person standing in the room.
        var (open, labels) = Furnished(false);
        Show(open);
        Person(new Vector3(2.5f, 0.5f, 0.6f));
        _lamp.Visible = false;
        _cam.Fov = 40f;
        Vector3 at = new(2.8f, 0.8f, 1.5f);
        _cam.LookAtFromPosition(at + new Vector3(-0.25f, 2.5f, -0.6f).Normalized() * 16f, at, Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(labels);
        for (int f = 0; f < 5; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "greyed-cabin-outside.png");

        // Inside, roofed and lit by a plain lamp under the ceiling: from just inside the door at 1.62 m over the floor.
        var (shut, _) = Furnished(true);
        Show(shut);
        _lamp.Visible = true;
        _cam.Fov = 58f;
        Vector3 eye = new(2.5f, 0.5f + 1.62f, -0.35f);
        _cam.LookAtFromPosition(eye, new Vector3(2.5f, 1.1f, 3.0f), Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(new List<(string, Vector3, bool)>());
        for (int f = 0; f < 5; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "greyed-cabin-inside.png");
    }

    /// <summary>The desks to picture: the lone ones and a run of five, or the L, in a room corner against its two walls (<paramref name="office"/>).</summary>
    Structure DeskSet(bool singles, bool office, List<(string, Vector3, bool)> labels)
    {
        var s = new Structure(_cat) { Name = "Desks", Mode = CoreMode.Base };
        void P(string id, Int3 low, Dir front = Dir.NegZ, string caption = null)
        {
            var (a, b) = LivingTest.At(s, _cat.Type(id), low, LivingTest.Facing(front));
            s.Set(a, b);
            if (caption != null) labels.Add((caption, new Vector3(low.X, -0.5f, low.Z - 0.6f), false));
        }
        if (singles)
        {
            P("desk-1x1x1", new Int3(0, 0, 0), caption: "desk-1x1x1");
            P("desk-2x1x1", new Int3(2, 0, 0), caption: "desk-2x1x1");
            for (int x = 5; x <= 9; x++) P("desk-1x1x1", new Int3(x, 0, 0), caption: x == 7 ? "desk-1x1x1 x5" : null);
            return s;
        }
        P("desk-1x1x1", new Int3(11, 0, 2), caption: office ? null : "desk-1x1x1 1 + corner + 1"); // each arm 2 m (owner, 13 Dec)
        P("desk-1x1x1", new Int3(12, 0, 2));
        P("desk-1x1x1", new Int3(12, 0, 1), Dir.NegX);
        if (office)
        {
            for (int x = 8; x <= 13; x++)
                for (int y = 0; y <= 2; y++) s.Set(new Int3(x, y, 3), Building.Make(s, _iron));
            for (int z = -2; z <= 2; z++)
                for (int y = 0; y <= 2; y++) s.Set(new Int3(13, y, z), Building.Make(s, _iron));
        }
        return s;
    }

    /// <summary>The rooms this test pictures, for the check on backs (BacksTest): the cabin and the desks' office corner.</summary>
    internal static List<Structure> RoomsOf(Catalogue cat)
    {
        var made = new GreySheetTest { _cat = cat, _iron = cat.Type("iron-plated") };
        try { return new List<Structure> { made.Furnished(true).S, made.DeskSet(false, true, new()) }; }
        finally { made.Free(); }
    }

    /// <summary>
    /// The desks close up (owner, 13 Dec, from a reference photo of an industrial L desk): a lone 1 x 1, a lone 2 x 1, a run of five
    /// (its back leg at the third joint) and an L of one, the corner and one (each arm 2 m), each from the front three-quarters and from above the
    /// front, greyed, a person beside; then the L in a room corner against its two walls, in colour, from 1.62 m.
    /// </summary>
    IEnumerable<int> Desks()
    {
        _view.Size = new Vector2I(W, H);
        _cam.Projection = Camera3D.ProjectionType.Perspective;
        _lamp.Visible = false;
        var labels = new List<(string, Vector3, bool)>();
        Structure Desks(bool singles, bool office) => DeskSet(singles, office, labels);
        var views = new (string Name, Vector3 At, Vector3 From, float Fov)[]
        {
            ("greyed-desks-front", new(4.2f, 0.2f, 0.1f), new(-0.45f, 0.38f, -1f), 40f),
            ("greyed-desks-above", new(4.2f, 0.2f, 0.1f), new(-0.3f, 1.3f, -1f), 40f),
            ("greyed-desks-l-front", new(11.7f, 0.2f, 1.6f), new(-0.6f, 0.42f, -1f), 34f),
            ("greyed-desks-l-above", new(11.7f, 0.2f, 1.6f), new(-0.45f, 1.4f, -1f), 34f),
        };
        foreach (var (name, at, from, fov) in views)
        {
            labels.Clear();
            bool l = name.Contains("-l-");
            Show(Desks(!l, false));
            Person(l ? new Vector3(13.9f, -0.5f, 0.4f) : new Vector3(-1.3f, -0.5f, 0.3f));
            _cam.Fov = fov;
            _cam.LookAtFromPosition(at + from.Normalized() * (l ? 5.5f : 10.5f), at, Vector3.Up);
            for (int f = 0; f < 2; f++) yield return 0;
            Captions(labels);
            for (int f = 0; f < 5; f++) yield return 0;
            Save(_view.GetTexture().GetImage(), name + ".png");
        }
        // The office corner, in its own colours: from 1.62 m over the floor, standing back from the L.
        Show(Desks(false, true), greyed: false);
        _lamp.Position = new Vector3(11.2f, 2.6f, 0.8f);
        _lamp.Visible = true;
        _cam.Fov = 58f;
        _cam.LookAtFromPosition(new Vector3(9.7f, -0.5f + 1.62f, -0.3f), new Vector3(12.0f, 0.0f, 1.9f), Vector3.Up);
        for (int f = 0; f < 2; f++) yield return 0;
        Captions(new List<(string, Vector3, bool)>());
        for (int f = 0; f < 5; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "desks-office-corner.png");
        // People at it (owner, 13 Dec: "How would it look with a person sitting at it?"): a seat drawn up at one arm (the
        // other's only cell is the same one), a sleeper in it in the game's own seated pose; three-quarters from 1.62 m, and from the
        // side a little raised and forward of the desk's end leg, so the leg and the shins stand apart.
        Structure office = Desks(false, true);
        var (a, b) = LivingTest.At(office, _cat.Type("seat"), new Int3(11, 0, 1), LivingTest.Facing(Dir.PosZ));
        office.Set(a, b);
        Show(office, greyed: false);
        // (Seated as anyone of the world is, owner 13 Dec: "use a regular default human npc model".)
        // (One that fits the seat: a body that doesn't is never seated, Vessel.Fits.)
        var rng = Rolls.Of(nameof(Desks));
        // (In a padded coat where one fits, owner 13 Dec: the elbows go out from a bulky coat, not into it.)
        Sitter person = Sitter.Of(SeatedTest.Person(rng));
        bool Coated(Sitter p) => p.Rig.Species.Figure.Padding >= 1.2f && p.Rig.Species.Figure.Wear.Overlaps(new[] { "coat", "parka", "oilskin" });
        for (int tries = 0; !Slice.Vessels.Vessel.Fits(office, b, person, a) || tries < 2000 && !Coated(person); tries++) person = Sitter.Of(SeatedTest.Person(rng));
        office.TryGetBlock(new Int3(11, 0, 2), out Int3 da, out Block db);
        Seated(person, SeatedTest.Seat(office, a, b, person, "the desk seat in desks-seated", (da, db)));
        foreach (var (name, from, at, fov) in new[]
        {
            ("desks-seated-34", new Vector3(9.5f, -0.5f + 1.62f, -0.4f), new Vector3(11.8f, -0.1f, 1.8f), 58f),
            ("desks-seated-side", new Vector3(8.6f, -0.5f + 1.9f, 0.85f), new Vector3(11.1f, -0.15f, 1.75f), 42f),
            ("desks-seated-arm", new Vector3(10.15f, 0.5f, 2.55f), new Vector3(11.5f, 0.35f, 1.35f), 50f), // front three-quarters at chest height: both upper arms against the coat
        })
        {
            _cam.Fov = fov;
            _cam.LookAtFromPosition(from, at, Vector3.Up);
            for (int f = 0; f < 7; f++) yield return 0;
            Save(_view.GetTexture().GetImage(), name + ".png");
        }
        // The command chair by the same rule, from the side.
        var deck = new Structure(_cat) { Name = "Chair", Mode = CoreMode.Base };
        deck.Set(new Int3(30, 0, 30), Building.Make(deck, _cat.CoreType)); // out of the view
        (a, b) = LivingTest.At(deck, _cat.Type("command-chair"), new Int3(11, 0, 0), LivingTest.Facing(Dir.NegZ));
        deck.Set(a, b);
        Show(deck, greyed: false);
        while (!Slice.Vessels.Vessel.Fits(deck, b, person, a)) person = Sitter.Of(SeatedTest.Person(rng));
        Seated(person, SeatedTest.Seat(deck, a, b, person, "the command chair in desks-chair-after"));
        _cam.Fov = 45f;
        _cam.LookAtFromPosition(new Vector3(8.2f, 1.0f, 0.4f), new Vector3(11f, 0.1f, 0.6f), Vector3.Up);
        for (int f = 0; f < 7; f++) yield return 0;
        Save(_view.GetTexture().GetImage(), "desks-chair-after.png");
        foreach (int x in Coats(rng)) yield return x;
        _lamp.Position = new Vector3(2.5f, 3.3f, 1.5f);
    }

    /// <summary>
    /// Dress rides the bones and seated arms rest as a person's would (owner, 14 Dec): an everyday body, a padded-coat body, a robed
    /// one, one in an apron and the bulkiest, standing (and the coat and robe mid-stride, its stride at its widest), in the command chair, at a desk
    /// and on the bench, each from the side, the front three-quarters and straight on, at chest height.
    /// </summary>
    IEnumerable<int> Coats(System.Random rng)
    {
        Wildlife.Species Rolled(Func<Wildlife.Species, bool> wanted)
        {
            Wildlife.Species body = SeatedTest.Person(rng);
            for (int tries = 0; tries < 4000 && !wanted(body); tries++) body = SeatedTest.Person(rng);
            return wanted(body) ? body : null;
        }
        var bodies = new (string Name, Wildlife.Species Body)[]
        {
            ("everyday", Rolled(s => s.Figure.Padding <= 1.1f && !s.Figure.Wear.Contains("coat") && !s.Figure.Wear.Contains("robe"))),
            ("coat", Rolled(s => s.Figure.Wear.Contains("coat") && s.Figure.Padding >= 1.2f)),
            ("robe", Rolled(s => s.Figure.Wear.Contains("robe"))),
            ("apron", Rolled(s => s.Figure.Wear.Contains("apron"))),
            ("bulkiest", SeatedTest.End(SeatedTest.Person(rng, Wildlife.Sex.Male), true, SeatedTest.Bulkiest)),
            ("tailed", SeatedTest.Tailed(Rolled(s => s.Figure.Padding <= 1.1f && !s.Figure.Wear.Contains("coat") && !s.Figure.Wear.Contains("robe")), rng.Next(2) == 0 ? "whip" : "bushy", true)),
            ("tailed-short", SeatedTest.Tailed(Rolled(s => s.Figure.Padding <= 1.1f && !s.Figure.Wear.Contains("coat") && !s.Figure.Wear.Contains("robe")), rng.Next(2) == 0 ? "stub" : "fan", false)),
        };
        foreach (var (garment, body) in bodies)
        {
            if (body == null) { GD.Print($"no body rolled for coats-{garment}"); continue; }
            GD.Print($"coats-{garment}: {body.Id}, {body.Figure.Height:F2} m, padding {body.Figure.Padding:F2}, wearing {string.Join(", ", body.Figure.Wear)}");
            Sitter who = Sitter.Of(body);
            float clock = 10f; // (the rig's clock only goes on: a pose from a clock gone back stands still)
            var poses = garment is "coat" or "robe" ? new[] { "standing", "stride", "command-chair", "desk-seat", "bench" } : new[] { "standing", "command-chair", "desk-seat", "bench" };
            foreach (string pose in poses)
            {
                bool seated = pose is "command-chair" or "desk-seat" or "bench";
                var deck = new Structure(_cat) { Name = pose, Mode = CoreMode.Base };
                deck.Set(new Int3(30, 0, 30), Building.Make(deck, _cat.CoreType)); // out of the view
                var (a, b) = LivingTest.At(deck, _cat.Type(pose switch { "desk-seat" => "seat", "bench" => "bench", _ => "command-chair" }), new Int3(11, 0, 0), LivingTest.Facing(Dir.NegZ));
                deck.Set(a, b);
                var near = new List<(Int3, Block)>();
                if (pose == "desk-seat")
                {
                    var (da, db) = LivingTest.At(deck, _cat.Type("desk-1x1x1"), new Int3(11, 0, -1), LivingTest.Facing(Dir.PosZ));
                    deck.Set(da, db);
                    near.Add((da, db));
                }
                Show(deck, greyed: false);
                var sat = SeatedTest.Seat(deck, a, b, who, $"the {pose} in coats-{garment}-{pose}", near.ToArray());
                if (seated && !sat.fits) { GD.Print($"{body.Id} in a {garment} is refused the {pose}"); continue; }
                var view = Seated(who, sat);
                Transform3D at = sat.place;
                if (!seated)
                {
                    // Beside the chair, standing, or walking on the spot to the stride's widest (where the thighs stop parting).
                    at = new Transform3D(at.Basis, at.Origin + at.Basis.X * 1.1f);
                    var walk = new Wildlife.Gesture { Speed = pose == "stride" ? 1.4f : 0f };
                    float was = -1f;
                    for (int k = 0; k <= 240; k++)
                    {
                        walk.Clock = clock += 1f / 60f;
                        walk.Walked = walk.Speed * walk.Clock;
                        who.Rig.Drive(walk);
                        float apart = (who.At("leg0l") - who.At("leg0u")).AngleTo(who.At("leg1l") - who.At("leg1u"));
                        if (pose == "standing" ? k == 120 : k > 60 && apart < was) break;
                        was = apart;
                    }
                    view.Sync();
                    view.GlobalTransform = at;
                }
                Vector3 chest = (who.At("arm0u") + who.At("arm1u")) / 2f + Vector3.Down * 0.12f;
                var views = new List<(string, Vector3)> { ("side", new Vector3(-2.2f, 0f, 0f)), ("three-quarter", new Vector3(1.55f, 0f, -1.55f)), ("front", new Vector3(0f, 0f, -2.2f)) };
                // (A tail, close from behind and above where it leaves the seat: over its edge, clear of it; and close from the side at the
                // seat, over the seat's sides, which shows whether the body sits on its pan.)
                if (seated && garment.StartsWith("tailed")) views.AddRange(new[] { ("tail", new Vector3(0.5f, 0.3f, 1.2f)), ("tail-side", new Vector3(-1.1f, 0.5f, 0.1f)) });
                foreach (var (name, eye) in views)
                {
                    _cam.Fov = 40f;
                    // (Straight on over the chair's console or the desk, so the hands in the lap show.)
                    Vector3 over = name == "front" && pose is "command-chair" or "desk-seat" ? Vector3.Up * 0.6f : Vector3.Zero;
                    Vector3 look = name.StartsWith("tail") ? who.At("tail0") : chest;
                    _cam.LookAtFromPosition(at * (look + eye + over), at * look, at.Basis.Y);
                    for (int f = 0; f < 7; f++) yield return 0;
                    Save(_view.GetTexture().GetImage(), $"coats-{garment}-{pose}-{name}.png");
                }
            }
        }
    }

    /// <summary>A body sitting by the one rule, posed and placed as SeatedTest checked it (<see cref="SeatedTest.Seat"/>), drawn as the people are.</summary>
    Wildlife.PersonView Seated(Sitter who, (Transform3D place, List<Vector3[]> tris, float drop, SitPose pose, bool fits) seated)
    {
        var view = new Wildlife.PersonView();
        _stage.AddChild(view);
        view.Build(who.Rig, byPiece: true);
        who.Pose(seated.drop, seated.pose);
        view.Sync();
        view.GlobalTransform = seated.place;
        return view;
    }

    // ---- the studio --------------------------------------------------------------------------------------------------

    void Studio()
    {
        _view = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X };
        AddChild(_view);
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.83f, 0.83f, 0.83f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.55f,
                TonemapMode = Godot.Environment.ToneMapper.Linear,
            },
        });
        // A white sun from the front left, high, with shadows over the whole of a strip; a weak fill from the back right.
        _sun = new DirectionalLight3D
        {
            LightEnergy = 0.9f, ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 140f,
        };
        _view.AddChild(_sun);
        _sun.LookAtFromPosition(new Vector3(3, 8, -4), Vector3.Zero);
        var fill = new DirectionalLight3D { LightEnergy = 0.25f };
        _view.AddChild(fill);
        fill.LookAtFromPosition(new Vector3(-4, 2, 3), Vector3.Zero);
        _lamp = new OmniLight3D { Position = new Vector3(2.5f, 3.3f, 1.5f), OmniRange = 12f, LightEnergy = 1.6f, ShadowEnabled = true, Visible = false };
        _view.AddChild(_lamp);
        // The floor: light grey, a line on every cell edge (cells are centred on whole metres).
        var grid = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode cull_disabled;
varying vec3 world;
void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 g = abs(fract(world.xz) - 0.5) / max(fwidth(world.xz), vec2(1e-4));
    float line = 1.0 - clamp(min(g.x, g.y) - 0.5, 0.0, 1.0);
    ALBEDO = mix(vec3(0.80), vec3(0.52), line);
    ROUGHNESS = 0.95;
}",
            },
        };
        _floor = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(800, 800) }, MaterialOverride = grid, Position = new Vector3(0, -0.502f, 0) };
        _view.AddChild(_floor);
        _cam = new Camera3D { Current = true, Near = 0.05f, Far = 300f };
        _view.AddChild(_cam);
        _stage = new Node3D { Name = "Stage" };
        _view.AddChild(_stage);
        _ui = new Control();
        _view.AddChild(_ui);
    }

    /// <summary>Shows a structure greyed (its glass a clear grey), or in its own colours, alone on the stage; its bounds.</summary>
    Aabb Show(Structure s, bool greyed = true)
    {
        foreach (Node n in _stage.GetChildren()) { _stage.RemoveChild(n); n.QueueFree(); }
        var (model, box) = ShapeSheet.Model(s, null);
        foreach (MeshInstance3D m in model.GetChildren().OfType<MeshInstance3D>().Where(_ => greyed))
            for (int i = 0; i < m.Mesh.GetSurfaceCount(); i++)
                m.SetSurfaceOverrideMaterial(i, m.Mesh.SurfaceGetMaterial(i) == BlockMaterials.Glass ? _clear : _grey);
        _stage.AddChild(model);
        return box;
    }

    /// <summary>The sleeper's body (1.8 m), greyed, standing with its feet on <paramref name="feet"/>, facing -z (+z turned); its bounds.</summary>
    Aabb Person(Vector3 feet, bool turned = false) => Person(feet, turned, out _);

    /// <summary>The sleeper's body as <see cref="Person(Vector3, bool)"/> stands it, and the figure itself.</summary>
    Aabb Person(Vector3 feet, bool turned, out Node3D figure)
    {
        Node3D body = figure = CharacterModel.Build();
        _stage.AddChild(body);
        if (turned) body.RotateY(Mathf.Pi);
        var meshes = new List<MeshInstance3D>();
        void Walk(Node n)
        {
            if (n is MeshInstance3D m) { m.MaterialOverride = _grey; meshes.Add(m); }
            foreach (Node c in n.GetChildren()) Walk(c);
        }
        Walk(body);
        Aabb Bounds() => meshes.Select(m => m.GlobalTransform * m.GetAabb()).Aggregate((a, b) => a.Merge(b));
        Aabb box = Bounds();
        body.Position += new Vector3(feet.X - box.GetCenter().X, feet.Y - box.Position.Y, feet.Z - box.GetCenter().Z);
        return Bounds();
    }

    /// <summary>Captions under pieces (centred on their point) and titles over ladders (from their point), on the viewport.</summary>
    void Captions(IEnumerable<(string Text, Vector3 At, bool Title)> labels)
    {
        foreach (Node n in _ui.GetChildren()) { _ui.RemoveChild(n); n.QueueFree(); }
        int k = 0;
        foreach (var (text, at, title) in labels)
        {
            Vector2 p = _cam.UnprojectPosition(at);
            if (title) Write(text, p + new Vector2(-10, -30), 19);
            else Write(text, p + new Vector2(0, 4 + 15 * (k++ % 2)), 14, centred: true);
        }
    }

    /// <summary>A line of text on the viewport, from <paramref name="at"/> (its top left) or centred on it.</summary>
    void Write(string text, Vector2 at, int size, bool centred = false)
    {
        var l = new Label { Text = text, Size = new Vector2(centred ? 400 : 220, 20), Position = centred ? at - new Vector2(200, 0) : at };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", new Color(0.08f, 0.08f, 0.1f));
        l.AddThemeColorOverride("font_outline_color", new Color(0.9f, 0.9f, 0.9f));
        l.AddThemeConstantOverride("outline_size", 4);
        if (centred) l.HorizontalAlignment = HorizontalAlignment.Center;
        _ui.AddChild(l);
    }

    void Save(Image image, string name)
    {
        _wanted++;
        string file = System.IO.Path.Combine(_dir, name);
        if (image.SavePng(file) == Error.Ok) { _saved++; GD.Print($"saved {file}"); }
        else GD.PrintErr($"could not save {file}");
    }
}
