using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GalHack.Claims;

namespace GalHack.Structures;

/// <summary>One block statement from a blueprint, after range expansion. Names are kept as text until validation.</summary>
public sealed class BlueprintBlock
{
    public Int3 Pos;
    /// <summary>Its type's id, its shape (armour) or style (a component) as written, and its rot.</summary>
    public string Type, Shape, Rot;
    public string[] Paint; // six face paint names (+x -x +y -y +z -z), "-" for unpainted; null when unpainted
    public float? Hp;
    public BlockFlags Flags;
    public LightSettings? Light;
    /// <summary>A shield generator's bubble shape (shield=sphere|oval-x|oval-y|oval-z), null when left out (a sphere).</summary>
    public ShieldShape? Shield;
    public Linings Lined;
    /// <summary>A core's claim (claim=), none when left out.</summary>
    public Claim Claim;
    /// <summary>Its own ID (id=, its record's: <see cref="BlockRecord"/>), 0 when left out.</summary>
    public ulong Id;
    /// <summary>How it broke (broken=, its record's: <see cref="Breakage"/>), null for a whole one.</summary>
    public Breakage? Broke;
    /// <summary>Whose it is (owner=, a locker's sleeper: <see cref="BlockRecord.Owner"/>), 0 when left out (nobody's).</summary>
    public ulong Owner;
    /// <summary>What it holds of its own (held=id:n,id:n, a container's, a locker's or a fridge's contents, an aged one id:n@age: <see cref="BlockRecord.Held"/>), null when left out.</summary>
    public HeldItems Held;
    public int Line;
}

/// <summary>A parsed blueprint, before it is checked against the catalogue.</summary>
public sealed class BlueprintData
{
    public string Schema;
    public int Version;
    public string Name = "Unnamed";
    public string Grid = "1m";
    public CoreMode Mode = CoreMode.Flight;
    public bool Gravity = true;
    public double Cargo;
    /// <summary>The toolbar's arrangement ("bar", '-' an empty slot), or null; and the systems switched off ("off").</summary>
    public string[] Bar;
    public readonly List<string> Off = new();
    public readonly List<(string name, Paint paint, int line)> Paints = new();
    public readonly List<BlueprintBlock> Blocks = new();
    /// <summary>The deco pieces ("deco"): each, its six paint names (null when bare) and its line.</summary>
    public readonly List<(DecoRecord Piece, string[] Paint, int Line)> Decos = new();
    /// <summary>The holes harm left beside glass ("shattered", <see cref="Structure.ShatteredCells"/>): a window block as it stood, or (no type) the faces it hid.</summary>
    public readonly List<(BlueprintBlock Was, byte Hid)> Shattered = new();
    /// <summary>The force fields ("field"), each with its line; their emitters are blocks of their own.</summary>
    public readonly List<(ForceField Field, int Line)> Fields = new();
    public readonly List<string> Errors = new();
}

/// <summary>
/// The blueprint text format: a human-readable block list that people and agents can write by
/// hand and the game loads and saves. One statement per line; '#' starts a comment.
///
///   schema galhack.blueprint
///   version 1
///   name "Foss Lancer"
///   grid 1m                          # the one grid; old "large" and "small" files load on it as they are
///   mode flight                      # base, hover or flight (old capital and vessel read as flight)
///   bar spotlights guns.gatling - - - - life-support gravity   # the pilot's toolbar, a key per slot, '-' empty
///   off fabricators                  # systems switched off
///   paint hull base=e9dfc4 grime=1   # base accent pattern texture stencil grime
///   block 0 1 0 core claim=sleepers  # a core's claim, a faction's id (none when left out: a design is nobody's)
///   block -3..3 0 -8..8 steel paint=hull
///   block 4 1 0 hardened slope rot=+y+x paint=hull,stripe,hull,hull,hull,hull
///   block 2 1 0 generator-t1 b       # a component's style after its id, as armour's shape (A, the type itself, when left out)
///   block 0 1 2 cryopod alt id=9f3c0a51d2e47b68   # in its other mode (a dead pod); its own ID, its structure's record's only
///   block 3 1 0 locker rot=+y+x owner=00000000000a0002 held=iron-plate:12   # whose it is and what it holds, its structure's record's only
///   field 2..5 1..3 0 force-field-t1   # a force field: its cells, one of them deep, and its component; an emitter block stands in each corner
///   field 2..5 1..3 0 force-field-t1 strength=480 wait=12 up   # what is left of it, seconds until it regrows, and up: its structure's record's only
///
/// Coordinates are cells (x right, y up, -z forward) and a..b is an inclusive range. rot gives
/// where the block's up and forward point (default +y-z). paint is one name for all faces or six
/// (+x -x +y -y +z -z, '-' for bare); "+x=name" overrides a single face. Saving always writes the
/// canonical form (runs merged along x, defaults omitted), so save → load → save is byte-identical.
/// </summary>
public static class Blueprint
{
    public const string SchemaName = "galhack.blueprint";
    public const int CurrentVersion = 1;
    const int MaxBlocks = 2_000_000;
    const int MaxCoordinate = 100_000;

    // ---- Loading ----------------------------------------------------------------------------

    /// <summary>Parses, validates and builds. Returns null (and the errors) if the blueprint is bad.</summary>
    public static Structure Load(string text, Catalogue catalogue, out List<string> errors)
    {
        BlueprintData data = Parse(text);
        OldDoorTops(data, catalogue);
        errors = Validate(data, catalogue);
        return errors.Count > 0 ? null : Build(data, catalogue);
    }

    /// <summary>
    /// One a world kept as it stood (a wreck with no core, a ship shot half away): what stood stands again, so neither a core nor the
    /// placement check is asked of it. Null (and the errors) only where the text itself is bad.
    /// </summary>
    public static Structure LoadKept(string text, Catalogue catalogue, out List<string> errors)
    {
        BlueprintData data = Parse(text);
        errors = Validate(data, catalogue, kept: true);
        return errors.Count > 0 ? null : Build(data, catalogue);
    }

    public static BlueprintData Parse(string text)
    {
        var data = new BlueprintData();
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        int total = 0;
        for (int li = 0; li < lines.Length; li++)
        {
            int line = li + 1;
            List<string> t;
            try { t = Tokenize(lines[li]); }
            catch (FormatException e) { data.Errors.Add($"line {line}: {e.Message}"); continue; }
            if (t.Count == 0) continue;

            void Error(string what) => data.Errors.Add($"line {line}: {what}");
            string Arg(int i) => i < t.Count ? t[i] : null;

            switch (t[0])
            {
                case "schema": data.Schema = Arg(1); break;
                case "version":
                    if (!int.TryParse(Arg(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out data.Version)) Error("bad version");
                    break;
                case "name": data.Name = Arg(1) ?? ""; break;
                case "grid": data.Grid = Arg(1); break;
                case "mode":
                    if (CoreModes.TryParse(Arg(1), out CoreMode mode)) data.Mode = mode;
                    else Error($"mode must be base, hover or flight, not '{Arg(1)}'");
                    break;
                case "gravity":
                    if (Arg(1) is "on" or "off") data.Gravity = Arg(1) == "on";
                    else Error("gravity must be on or off");
                    break;
                case "cargo": break; // an older file's: the space its cargo filled, which says nothing of its weight
                case "cargo-t":
                    if (!double.TryParse(Arg(1), NumberStyles.Float, CultureInfo.InvariantCulture, out data.Cargo) || data.Cargo < 0)
                        Error("bad cargo amount");
                    break;
                case "bar":
                    if (t.Count < 2 || t.Skip(1).Any(k => k != "-" && !IsName(k))) Error("bar needs a slot key or '-' for each slot");
                    else data.Bar = t.Skip(1).Select(k => k == "-" ? null : k).ToArray();
                    break;
                case "off":
                    if (t.Skip(1).Any(k => !IsName(k))) Error("off needs system names");
                    else data.Off.AddRange(t.Skip(1));
                    break;
                case "paint": ParsePaint(t, line, data, Error); break;
                case "shattered":
                    if (t.Count == 5 && t[4].StartsWith("hid=") && byte.TryParse(t[4][4..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte hid) && hid is > 0 and < 64
                        && TryRange(t[1], out int hx, out int hx1) && TryRange(t[2], out int hy, out int hy1) && TryRange(t[3], out int hz, out int hz1) && (hx, hy, hz) == (hx1, hy1, hz1))
                        data.Shattered.Add((new BlueprintBlock { Pos = new Int3(hx, hy, hz), Line = line }, hid));
                    else
                    {
                        var glass = new BlueprintData();
                        ParseBlock(t, line, glass, Error, 0);
                        foreach (BlueprintBlock was in glass.Blocks) data.Shattered.Add((was, 0));
                    }
                    break;
                case "block": total += ParseBlock(t, line, data, Error, total); break;
                case "deco": ParseDeco(t, line, data, Error); break;
                case "field": ParseField(t, line, data, Error); break;
                default: Error($"unknown statement '{t[0]}'"); break;
            }
        }
        return data;
    }

    static void ParsePaint(List<string> t, int line, BlueprintData data, Action<string> error)
    {
        if (t.Count < 2 || !IsName(t[1])) { error("paint needs a name (letters, digits, _ - .)"); return; }
        uint? baseColor = null;
        var p = Paint.Solid(0);
        foreach (string kv in t.Skip(2))
        {
            string[] parts = kv.Split('=', 2);
            if (parts.Length != 2) { error($"expected key=value, got '{kv}'"); continue; }
            string v = parts[1];
            switch (parts[0])
            {
                case "base":
                    if (Paint.TryParseHex(v, out uint b)) baseColor = b; else error($"bad colour '{v}' (use rrggbb)");
                    break;
                case "accent":
                    if (Paint.TryParseHex(v, out uint a)) p = p with { Accent = a }; else error($"bad colour '{v}' (use rrggbb)");
                    break;
                case "pattern":
                    if (Enum.TryParse(v, true, out Pattern pat) && !int.TryParse(v, out _)) p = p with { Pattern = pat };
                    else error($"unknown pattern '{v}'");
                    break;
                case "texture": break; // old paint lines named a surface; the plating owns that now
                case "stencil":
                    // A name, then how far it is turned clockwise: stencil=arrow:90.
                    string[] on = v.Split(':', 2);
                    int turn = on.Length < 2 ? 0 : on[1] switch { "90" => 1, "180" => 2, "270" => 3, _ => -1 };
                    if (!Stencils.TryFind(on[0], out ushort stencil)) error($"unknown stencil '{on[0]}' (a digit, or a name in Stencils.cs)");
                    else if (turn < 0 || turn > 0 && stencil < Stencils.First) error($"bad stencil turn '{v}' (90, 180 or 270, and a digit never turns)");
                    else p = p with { Stencil = stencil, StencilTurn = (byte)turn };
                    break;
                case "lamp":
                    if (Enum.TryParse(v, true, out LampShape shape) && shape != LampShape.None && !int.TryParse(v, out _)) p = p with { Shape = shape };
                    else error($"unknown lamp shape '{v}' (full strip panel border)");
                    break;
                case "light":
                    if (LightSettings.TryParse(v, out LightSettings ls)) p = p with { Lamp = ls };
                    else error($"bad light '{v}'");
                    break;
                case "grime":
                    if (byte.TryParse(v, out byte g) && g <= 3) p = p with { Grime = g };
                    else error("grime must be 0 to 3");
                    break;
                default: error($"unknown paint key '{parts[0]}'"); break;
            }
        }
        if (baseColor == null) { error("paint needs base=rrggbb"); return; }
        if (data.Paints.Any(x => x.name == t[1])) { error($"paint '{t[1]}' defined twice"); return; }
        data.Paints.Add((t[1], p with { Base = baseColor.Value }, line));
    }

    static void ParseField(List<string> t, int line, BlueprintData data, Action<string> error)
    {
        if (t.Count < 5 || !IsName(t[4])) { error("field needs x y z and a force field component"); return; }
        if (!TryRange(t[1], out int x0, out int x1) || !TryRange(t[2], out int y0, out int y1) || !TryRange(t[3], out int z0, out int z1))
        {
            error("bad coordinate (use an integer or a..b)");
            return;
        }
        var (min, max) = (new Int3(x0, y0, z0), new Int3(x1, y1, z1));
        int[] deep = Enumerable.Range(0, 3).Where(a => min[a] == max[a]).ToArray();
        if (deep.Length != 1) { error("a field is flat: one cell deep one way, two or more each other way"); return; }
        var field = new ForceField(min, max, deep[0], t[4]) { Strength = ForceField.Full };
        foreach (string token in t.Skip(5))
        {
            string[] kv = token.Split('=', 2);
            float n = 0f;
            bool number = kv.Length == 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out n) && float.IsFinite(n) && n >= 0f;
            if (kv[0] == "strength" && number) field.Strength = n;
            else if (kv[0] == "wait" && number) field.Wait = n;
            else if (token == "up") field.Holding = true;
            else error($"unexpected '{token}' (a field takes strength=, wait= and up)");
        }
        data.Fields.Add((field, line));
    }

    /// <summary>deco PIECE X Y Z [on=SIDE] [turn=90|180|270] [paint=...]: a piece the game doesn't know is the game's to say, as it stands it up.</summary>
    static void ParseDeco(List<string> t, int line, BlueprintData data, Action<string> error)
    {
        if (t.Count < 5 || !IsName(t[1])) { error("deco needs a piece and x y z"); return; }
        if (!TryRange(t[2], out int x, out int x1) || !TryRange(t[3], out int y, out int y1) || !TryRange(t[4], out int z, out int z1) || (x, y, z) != (x1, y1, z1))
        {
            error("bad coordinate (a deco takes one integer each way)");
            return;
        }
        var deco = new DecoRecord { Piece = t[1], At = new Int3(x, y, z) };
        string[] paint = null;
        foreach (string token in t.Skip(5))
        {
            string[] kv = token.Split('=', 2);
            string v = kv.Length == 2 ? kv[1] : "";
            if (kv[0] == "on" && Dirs.TryParse(v, out Dir on)) deco.On = on;
            else if (kv[0] == "turn" && v is "90" or "180" or "270") deco.Turns = v == "90" ? 1 : v == "180" ? 2 : 3;
            else if (kv[0] == "paint" && v.Split(',') is { Length: 1 or 6 } names) paint = names.Length == 6 ? names : Enumerable.Repeat(v, 6).ToArray();
            else error($"unexpected '{token}' (a deco takes on=SIDE, turn=90, 180 or 270, and paint=NAME or six names)");
        }
        data.Decos.Add((deco, paint, line));
    }

    static int ParseBlock(List<string> t, int line, BlueprintData data, Action<string> error, int total)
    {
        if (t.Count < 5) { error("block needs x y z and a type"); return 0; }
        if (!TryRange(t[1], out int x0, out int x1) || !TryRange(t[2], out int y0, out int y1) || !TryRange(t[3], out int z0, out int z1))
        {
            error("bad coordinate (use an integer or a..b)");
            return 0;
        }

        var proto = new BlueprintBlock { Type = t[4], Line = line };
        string[] paint = null;
        foreach (string token in t.Skip(5))
        {
            string[] kv = token.Split('=', 2);
            if (kv.Length == 1)
            {
                if (token == "open") proto.Flags |= BlockFlags.Open;
                else if (token == "off") proto.Flags |= BlockFlags.Off;
                else if (token == "alt") proto.Flags |= BlockFlags.Alt;
                else if (token == "broken") (proto.Flags, proto.Broke) = (proto.Flags | BlockFlags.Broken, new Breakage(0));
                else if (proto.Shape == null) proto.Shape = token;
                else error($"unexpected '{token}'");
                continue;
            }
            string key = kv[0], v = kv[1];
            if (key == "rot") proto.Rot = v;
            else if (key == "id")
            {
                if (ulong.TryParse(v, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong id) && id != 0) proto.Id = id;
                else error($"bad id '{v}' (hex digits, not 0)");
            }
            else if (key == "owner")
            {
                if (ulong.TryParse(v, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong owner) && owner != 0) proto.Owner = owner;
                else error($"bad owner '{v}' (hex digits, not 0)");
            }
            else if (key == "held")
            {
                proto.Held = new HeldItems();
                foreach (string pair in v.Split(','))
                {
                    string[] item = pair.Split(':', 2);
                    string[] aged = item.Length == 2 ? item[1].Split('@', 2) : null;
                    double spent = 0;
                    if (item.Length == 2 && item[0].Length > 0 && int.TryParse(aged[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0
                        && (aged.Length == 1 || double.TryParse(aged[1], NumberStyles.Float, CultureInfo.InvariantCulture, out spent) && spent >= 0 && spent < 1))
                        proto.Held.Add(item[0], n, spent);
                    else error($"bad held '{pair}' (item:count, count above 0, or item:count@age, its age 0 to 1)");
                }
            }
            else if (key == "claim")
            {
                if (Claim.TryParse(v, out Claim claim) && claim != Claim.None) proto.Claim = claim;
                else error($"bad claim '{v}' (a faction's id)");
            }
            else if (key == "hp")
            {
                if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float hp)) proto.Hp = hp;
                else error($"bad hp '{v}'");
            }
            else if (key == "broken")
            {
                string[] broke = v.Split(':', 2);
                double charge = 0;
                if (byte.TryParse(broke[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte lot) && lot < Breakage.Lots
                    && (broke.Length == 1 || double.TryParse(broke[1], NumberStyles.Float, CultureInfo.InvariantCulture, out charge) && charge >= 0))
                    (proto.Flags, proto.Broke) = (proto.Flags | BlockFlags.Broken, new Breakage(lot, broke.Length == 1 ? null : charge));
                else error($"bad broken '{v}' (its draw, below {Breakage.Lots}, and the charge locked in it, MJ, if any)");
            }
            else if (key == "frame")
            {
                if (Enum.TryParse(v, true, out WindowFrame frame) && Enum.IsDefined(frame) && !int.TryParse(v, out _)) proto.Flags |= new Block { Frame = frame }.Flags;
                else error($"bad frame '{v}' (a window's: rounded, slim or splayed)");
            }
            else if (key == "light")
            {
                if (LightSettings.TryParse(v, out LightSettings ls)) proto.Light = ls;
                else error($"bad light '{v}' (use rrggbb:mode:speed:seed, modes steady pulse flicker strobe fade)");
            }
            else if (key == "shield")
            {
                if (ShieldShapes.TryParse(v, out ShieldShape sh)) proto.Shield = sh;
                else error($"bad shield '{v}' (use sphere, oval-x, oval-y or oval-z)");
            }
            else if (key == "lined")
            {
                if (Linings.TryParse(v, out Linings lined)) proto.Lined = lined;
                else error($"bad lined '{v}' (each covered face with s, h or c and where its sheets begin, as +z:h02, or carpet, on a floor alone, as +y:k00)");
            }
            else if (key == "paint")
            {
                string[] names = v.Split(',');
                if (names.Length == 1) paint = Enumerable.Repeat(names[0], 6).ToArray();
                else if (names.Length == 6) paint = names;
                else error("paint takes one name or six (+x,-x,+y,-y,+z,-z)");
            }
            else if (Dirs.TryParse(key, out Dir face))
            {
                paint ??= Enumerable.Repeat("-", 6).ToArray();
                paint[(int)face] = v;
            }
            else error($"unknown block key '{key}'");
        }
        proto.Paint = paint;

        long count = (long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1);
        if (total + count > MaxBlocks) { error($"more than {MaxBlocks} blocks"); return 0; }
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    data.Blocks.Add(new BlueprintBlock
                    {
                        Pos = new Int3(x, y, z), Type = proto.Type, Shape = proto.Shape, Rot = proto.Rot,
                        Paint = proto.Paint, Hp = proto.Hp, Flags = proto.Flags, Broke = proto.Broke, Light = proto.Light, Shield = proto.Shield, Lined = proto.Lined, Claim = proto.Claim, Id = proto.Id, Owner = proto.Owner, Held = proto.Held, Line = line,
                    });
        return (int)count;
    }

    /// <summary>
    /// Rejects bad data: syntax errors, a missing or second core, overlapping blocks, unknown
    /// ids, and blocks the one placement check refuses (<see cref="Building.Refusals"/>), each with its rule.
    /// An old grid's data is first made to fit the 1 m grid, in place: see <see cref="OldGrids"/>.
    /// </summary>
    /// <param name="kept">As it stood in a world (<see cref="LoadKept"/>): it needn't have a core, and what it stood with isn't refused.</param>
    public static List<string> Validate(BlueprintData data, Catalogue catalogue, bool kept = false)
    {
        var errors = new List<string>(data.Errors);
        if (data.Schema != SchemaName) errors.Add($"schema must be '{SchemaName}' (found '{data.Schema ?? "nothing"}')");
        if (data.Version != CurrentVersion) errors.Add($"unsupported version {data.Version} (expected {CurrentVersion})");
        bool old = OldGrids.Contains(data.Grid);
        if (data.Grid != catalogue.Grid.Id && !old) { errors.Add($"unknown grid '{data.Grid}'"); return errors; }
        if (old) OldCellsMakeRoom(data, catalogue);

        var paintNames = new HashSet<string>(data.Paints.Select(p => p.name));
        var scratch = new Structure(catalogue);
        var lineOf = new Dictionary<Int3, int>();
        var cellLine = new Dictionary<Int3, int>();
        var ids = new HashSet<ulong>();
        int cores = 0;
        foreach (var (was, hid) in data.Shattered)
            if (hid == 0 && !(catalogue.TryGetType(was.Type, out BlockType glass) && glass.IsArmor && glass.Transparent)) errors.Add($"line {was.Line}: only a window block shatters, not '{was.Type}'");
            else if (hid == 0 && Form(catalogue, was, catalogue.Type(was.Type), out _, out _) is string bad) errors.Add($"line {was.Line}: {bad}");
            else if (hid == 0 && was.Rot != null && !Orientations.TryParse(was.Rot, out _)) errors.Add($"line {was.Line}: bad rot '{was.Rot}'");
        foreach (BlueprintBlock b in data.Blocks)
        {
            void Error(string what) => errors.Add($"line {b.Line}: {what}");
            if (!catalogue.TryGetType(b.Type, out BlockType type)) { Error($"unknown block id '{b.Type}'"); continue; }
            if (Form(catalogue, b, type, out ShapeDef shape, out int style) is string wrong) { Error(wrong); continue; }
            int rot = Orientations.Identity;
            if (b.Rot != null && !Orientations.TryParse(b.Rot, out rot)) { Error($"bad rot '{b.Rot}' (up then forward, e.g. +y-z)"); continue; }
            if (b.Paint != null)
                foreach (string name in b.Paint.Where(n => n != "-" && !paintNames.Contains(n)).Distinct())
                    Error($"unknown paint '{name}'");
            if ((b.Flags & BlockFlags.Open) != 0 && !type.Opens) Error($"only doors and cryopods can be open, not '{b.Type}'");
            if ((b.Flags & (BlockFlags.FrameSlim | BlockFlags.FrameSplayed)) != 0 && !(type.IsArmor && type.Transparent)) Error($"only windows have frames, not '{b.Type}'");
            if ((b.Flags & BlockFlags.Off) != 0 && !type.Switches) Error($"only lights and turrets can be off, not '{b.Type}'");
            if ((b.Flags & BlockFlags.Broken) != 0 && !type.Breaks) Error($"only a device that does a job breaks, not '{b.Type}'");
            if (b.Claim != Claim.None && !type.IsCore) Error($"only a core takes a claim, not '{b.Type}'");
            if (b.Id != 0 && !ids.Add(b.Id)) Error($"id {b.Id:x16} is given to more than one block");
            if (b.Owner != 0 && !type.IsLocker) Error($"only a locker takes an owner, not '{b.Type}'");
            if (b.Held != null && !type.HoldsOwn && !type.IsContainer) Error($"only a container, a locker or a fridge holds things, not '{b.Type}'");
            if (Math.Abs(b.Pos.X) > MaxCoordinate || Math.Abs(b.Pos.Y) > MaxCoordinate || Math.Abs(b.Pos.Z) > MaxCoordinate)
                Error("coordinate out of range");

            Block block = Building.Make(scratch, type, shape, rot, style);
            // An old id's hit points were the old block's: over today's full they load full (Build caps them).
            if (b.Hp is float hp && (hp <= 0 || hp > block.Hp + 0.05f && b.Type == type.Id)) Error($"hp {hp} is outside 0..{block.Hp:0.#}");
            // A block spanning several cells is saved at its anchor; its other cells are rebuilt here,
            // and any of them landing on another block's cell is an error, never a silent overwrite.
            int other = -1;
            foreach (Int3 cell in scratch.CellsOf(b.Pos, block))
                if (cellLine.TryGetValue(cell, out int taken)) { other = taken; break; }
            if (other >= 0)
            {
                Error($"block at {b.Pos}{(type.Multi ? $" ({type.Size.X}x{type.Size.Y}x{type.Size.Z} cells)" : "")} overlaps the one from line {other}");
                continue;
            }
            foreach (Int3 cell in scratch.CellsOf(b.Pos, block)) cellLine[cell] = b.Line;
            lineOf[b.Pos] = b.Line;
            if (type.IsCore) cores++;
            scratch.Set(b.Pos, block);
        }

        for (int i = 0; i < data.Fields.Count; i++)
        {
            var (field, line) = data.Fields[i];
            var corners = Enumerable.Range(0, 4).Select(field.Corner).ToList();
            foreach (Int3 c in corners)
                if (!scratch.TryGet(c, out Block b) || !scratch.TypeOf(b).IsFieldEmitter) errors.Add($"line {line}: the field has no emitter in its corner {c}");
            foreach (var (cell, by) in cellLine)
                if (field.Contains(cell) && !corners.Contains(cell)) { errors.Add($"line {line}: the field runs through the block from line {by}"); break; }
            foreach (var (other, by) in data.Fields.Take(i))
                if (Meet(field, other)) { errors.Add($"line {line}: the field runs through the one from line {by}"); break; }
        }

        var stood = new HashSet<Int3>();
        foreach (var (deco, paint, line) in data.Decos)
        {
            foreach (string name in (paint ?? Array.Empty<string>()).Where(n => n != "-" && !paintNames.Contains(n)).Distinct()) errors.Add($"line {line}: unknown paint '{name}'");
            if (cellLine.TryGetValue(deco.At, out int by)) errors.Add($"line {line}: the deco at {deco.At} is inside the block from line {by}");
            else if (!stood.Add(deco.At)) errors.Add($"line {line}: a second deco at {deco.At}");
        }

        if (cores == 0 && !kept) errors.Add("no core: every structure needs exactly one core block");
        if (cores > 1) errors.Add($"{cores} cores: a structure has exactly one");
        if (cores == 1 && !kept)
        {
            // The one placement check (Building.Refusals), each refused block with its rule.
            var refused = Building.Refusals(scratch).OrderBy(r => lineOf[r.At]).ToList();
            // An old grid's block may have hung on one that gave way to a bigger block (OldCellsMakeRoom): it goes with it.
            if (old)
            {
                var gone = refused.Where(r => r.Rule is PlaceError.NotAttached or PlaceError.NoSharedFace or PlaceError.NoPathToCore).Select(r => r.At).ToHashSet();
                data.Blocks.RemoveAll(b => gone.Contains(b.Pos));
                refused.RemoveAll(r => gone.Contains(r.At));
            }
            foreach (var (p, rule) in refused.Take(8))
                errors.Add($"line {lineOf[p]}: {scratch.TypeOf(scratch.Get(p)).Id} at {p} is refused: {rule}");
            if (refused.Count > 8) errors.Add($"... and {refused.Count - 8} more refused blocks");
        }
        return errors;
    }

    /// <summary>Do two fields share a cell?</summary>
    static bool Meet(ForceField a, ForceField b) => Enumerable.Range(0, 3).All(i => a.Min[i] <= b.Max[i] && b.Min[i] <= a.Max[i]);

    /// <summary>
    /// A block statement's form: armour's shape (the cube when it names none; an old id that is a shape now, that shape), a
    /// component's style (A when it names none). The error, or null.
    /// </summary>
    static string Form(Catalogue catalogue, BlueprintBlock b, BlockType type, out ShapeDef shape, out int style)
    {
        (shape, style) = (null, 0);
        if (!type.IsArmor) return b.Shape == null || Catalogue.TryGetStyle(type, b.Shape, out style) ? null : $"'{b.Type}' has no style '{b.Shape}'";
        return catalogue.TryGetShape(b.Type, b.Shape, out shape) ? null : $"unknown shape '{b.Shape}'";
    }

    /// <summary>Builds a structure from validated data.</summary>
    public static Structure Build(BlueprintData data, Catalogue catalogue)
    {
        var s = new Structure(catalogue)
        {
            Name = data.Name,
            Mode = data.Mode,
            GravityOn = data.Gravity,
            CargoMass = data.Cargo,
            Bar = data.Bar,
        };
        s.SystemsOff.UnionWith(data.Off);
        var slots = new Dictionary<string, ushort> { ["-"] = 0 };
        foreach (var (name, paint, _) in data.Paints) slots[name] = s.Palette.Intern(paint, name);

        foreach (BlueprintBlock b in data.Blocks)
        {
            BlockType type = catalogue.Type(b.Type);
            Form(catalogue, b, type, out ShapeDef shape, out int style);
            Orientations.TryParse(b.Rot ?? "+y-z", out int rot);
            Block block = Building.Make(s, type, shape, rot, style);
            block.Flags = b.Flags;
            if (b.Hp is float hp) block.Hp = MathF.Min(hp, block.Hp);
            if (b.Paint != null)
                foreach (Dir d in Dirs.All) block.Paint[d] = slots[b.Paint[(int)d]];
            if (type.IsCore) s.SetCore(b.Pos, block, b.Claim); // the core brings its claim: a record's, or none for a design
            else s.Set(b.Pos, block);
            s.SetRecord(b.Pos, new BlockRecord(b.Id, b.Owner, b.Held, b.Light, b.Broke, b.Shield, b.Lined));
        }
        foreach (var (deco, paint, _) in data.Decos)
        {
            DecoRecord kept = deco.Copy();
            if (paint != null) foreach (Dir d in Dirs.All) kept.Paint[d] = slots[paint[(int)d]];
            s.Decos.Add(kept);
        }
        foreach (var (was, hid) in data.Shattered)
        {
            if (hid != 0) { s.Remember(was.Pos, new Shattered(default, hid)); continue; }
            Form(catalogue, was, catalogue.Type(was.Type), out ShapeDef shape, out int style);
            Orientations.TryParse(was.Rot ?? "+y-z", out int rot);
            Block stood = Building.Make(s, catalogue.Type(was.Type), shape, rot, style);
            (stood.Flags, stood.Hp) = (was.Flags, 0f);
            s.Remember(was.Pos, new Shattered(stood, 0));
        }
        foreach (var (f, _) in data.Fields)
        {
            ForceField field = f.Fresh();
            (field.Strength, field.Wait, field.Holding) = (f.Strength, f.Wait, f.Holding);
            s.Fields.Add(field);
        }
        // Old small-grid blueprints said "capital" with hover pads aboard, and those craft rode them.
        if (data.Grid == "small" && data.Mode == CoreMode.Flight && s.Blocks().Any(x => s.TypeOf(x.block).Function == "hover"))
            s.Mode = CoreMode.Hover;
        return s;
    }

    // ---- Old grids ----------------------------------------------------------------------------
    // Blueprints from the 2 m and 0.5 m grids load on the 1 m grid as they are, a cell for a cell.
    // Some of their one-cell blocks are bigger now (a door is 1x2x1), so they may run into their
    // neighbours: a device keeps its cells and the armour in its way gives way; a block running
    // into a device, or armour into armour, is left out, and so is whatever hung only on what was
    // left out. These files are replaced, not converted.

    /// <summary>The grids blueprints were saved on before the one 1 m grid.</summary>
    public static readonly string[] OldGrids = { "large", "small" };

    static void OldCellsMakeRoom(BlueprintData data, Catalogue catalogue)
    {
        var scratch = new Structure(catalogue);
        var owner = new Dictionary<Int3, BlueprintBlock>();
        var cellsOf = new Dictionary<BlueprintBlock, List<Int3>>();
        var dropped = new HashSet<BlueprintBlock>();
        foreach (BlueprintBlock b in data.Blocks)
        {
            if (!catalogue.TryGetType(b.Type, out BlockType type) || !Orientations.TryParse(b.Rot ?? "+y-z", out int rot)) continue;
            List<Int3> cells = scratch.CellsOf(b.Pos, Building.Make(scratch, type, null, rot)).ToList();
            var inWay = cells.Where(owner.ContainsKey).Select(c => owner[c]).Distinct().ToList();
            if (inWay.Count > 0 && (type.IsArmor || inWay.Any(o => !catalogue.Type(o.Type).IsArmor)))
            {
                dropped.Add(b);
                continue;
            }
            foreach (BlueprintBlock o in inWay)
            {
                dropped.Add(o);
                foreach (Int3 c in cellsOf[o]) owner.Remove(c);
            }
            cellsOf[b] = cells;
            foreach (Int3 c in cells) owner[c] = b;
        }
        data.Blocks.RemoveAll(dropped.Contains);
    }

    // ---- Doors two cells tall, for a while -----------------------------------------------------
    // For a short while (design 702 to 708) a large door was two cells, a 3 m leaf under a top cell ("door-head")
    // that took the place of the wall over it. The door is one block again; a blueprint saved then still loads,
    // its door with the wall block over it once more.

    /// <summary>A door's top named in a blueprint becomes the wall block it was: steel, its paint kept, whole.</summary>
    static void OldDoorTops(BlueprintData data, Catalogue catalogue)
    {
        if (catalogue.TryGetType("door-head", out _)) return;
        foreach (BlueprintBlock b in data.Blocks.Where(b => b.Type == "door-head"))
        {
            b.Type = "steel";
            b.Hp = null;
            b.Flags &= ~BlockFlags.Open;
        }
    }

    // ---- Saving -----------------------------------------------------------------------------

    /// <summary>Writes the canonical text: header, the paints in use, then blocks sorted by y, z, x with runs along x merged.</summary>
    public static string Save(Structure s)
    {
        var sb = new StringBuilder();
        void Line(string text) => sb.Append(text).Append('\n');

        Line("# GalHack blueprint. One statement per line; '#' starts a comment.");
        Line("# block <x> <y> <z> <type> [shape | style] [frame=slim | splayed] [rot=<up><forward>] [paint=<name> | paint=<+x>,<-x>,<+y>,<-y>,<+z>,<-z>] [hp=<n>] [open] [off] [alt] [broken=<draw>[:<MJ>]] [id=<hex>] [owner=<hex>] [held=<item>:<n>,...] [light=<rrggbb[+rrggbb]>:<mode>:<hz>:<seed>]");
        Line("# Cells: x right, y up, -z forward; a..b is an inclusive range. rot defaults to +y-z; '-' is bare metal.");
        if (s.Fields.Count > 0) Line("# field <x> <y> <z> <component> [strength=<n>] [wait=<seconds>] [up]: a force field over those cells, an emitter block in each corner.");
        if (s.Decos.Count > 0) Line("# deco <piece> <x> <y> <z> [on=<side>, +y left out] [turn=90 | 180 | 270] [paint=as a block's, in its own frame]");
        Line($"schema {SchemaName}");
        Line($"version {CurrentVersion}");
        Line($"name {Quote(s.Name)}");
        Line($"grid {s.Grid.Id}");
        Line($"mode {s.Mode.ToString().ToLowerInvariant()}");
        Line($"gravity {(s.GravityOn ? "on" : "off")}");
        if (s.CargoMass > 0) Line($"cargo-t {Num(s.CargoMass)}");
        if (s.Bar != null) Line($"bar {string.Join(" ", s.Bar.Select(k => k ?? "-"))}");
        if (s.SystemsOff.Count > 0) Line($"off {string.Join(" ", s.SystemsOff)}");

        BlockLines lines = LinesOf(s);
        var used = new SortedSet<ushort>(lines.Paints);
        foreach (DecoRecord deco in s.Decos)
            foreach (Dir d in Dirs.All)
                if (deco.Paint[d] != 0) used.Add(deco.Paint[d]);
        if (used.Count > 0) Line("");
        foreach (ushort slot in used) Line(PaintLine(s.Palette.NameOf(slot), s.Palette[slot]));

        Line("");
        foreach (var (text, row) in lines.Parts)
            if (text != null) sb.Append(text);
            else WriteRow(s, row, sb);
        foreach (ForceField f in s.Fields.OrderBy(f => f.Min.Y).ThenBy(f => f.Min.Z).ThenBy(f => f.Min.X).ThenBy(f => f.Axis))
        {
            string Span(int a) => f.Min[a] == f.Max[a] ? I(f.Min[a]) : $"{I(f.Min[a])}..{I(f.Max[a])}";
            Line($"field {Span(0)} {Span(1)} {Span(2)} {f.Tier}{(float.IsFinite(f.Strength) ? $" strength={Num(f.Strength)}" : "")}{(f.Wait > 0.0005f ? $" wait={Num(f.Wait)}" : "")}{(f.Holding ? " up" : "")}");
        }
        foreach (DecoRecord d in s.Decos.OrderBy(d => d.At.Y).ThenBy(d => d.At.Z).ThenBy(d => d.At.X))
            Line($"deco {d.Piece} {I(d.At.X)} {I(d.At.Y)} {I(d.At.Z)}{(d.On == Dir.PosY ? "" : $" on={d.On.Name()}")}{(d.Turns == 0 ? "" : $" turn={d.Turns * 90}")}{PaintTail(s, d.Paint)}");
        foreach (var (p, was) in s.ShatteredCells.OrderBy(x => x.Key.Y).ThenBy(x => x.Key.Z).ThenBy(x => x.Key.X))
            Line($"shattered {I(p.X)} {I(p.Y)} {I(p.Z)} {(was.IsGlass ? GlassTail(s, was.Glass) : $"hid={was.Hid:x2}")}");
        return sb.ToString();
    }

    /// <summary>
    /// A structure's block lines as last written, with the paints its blocks wear: kept with it, and written again only once a block of it
    /// has changed (<see cref="Structure.Touched"/>) or its claim. A wreck of 100,000 blocks takes some 43 ms to write.
    /// </summary>
    /// <param name="Parts">In order: text as it stands, or a row of blocks to write each time, as something in it holds items: what a
    /// container holds, and its food's age, change with no edit to the structure.</param>
    internal sealed record BlockLines(int Touched, string Claim, ushort[] Paints, List<(string Text, (Int3 pos, Block block)[] Row)> Parts);

    static BlockLines LinesOf(Structure s)
    {
        if (s.Lines is { } kept && kept.Touched == s.Touched && kept.Claim == s.Claim.Key) return kept;
        var blocks = s.Blocks().OrderBy(x => x.pos.Y).ThenBy(x => x.pos.Z).ThenBy(x => x.pos.X).ToArray();
        var used = new HashSet<ushort>();
        foreach (var (_, b) in blocks)
            foreach (Dir d in Dirs.All)
                if (b.Paint[d] != 0) used.Add(b.Paint[d]);
        var parts = new List<(string, (Int3, Block)[])>();
        var sb = new StringBuilder();
        for (int i = 0, j; i < blocks.Length; i = j)
        {
            // (A whole row side by side: runs merge along it and never past its ends, so each is written on its own.)
            bool holds = s.RecordAt(blocks[i].pos).Held != null;
            for (j = i + 1; j < blocks.Length && blocks[j].pos == blocks[i].pos + new Int3(j - i, 0, 0); j++) holds |= s.RecordAt(blocks[j].pos).Held != null;
            if (!holds)
            {
                WriteRow(s, blocks.AsSpan(i, j - i), sb);
                continue;
            }
            if (sb.Length > 0) parts.Add((sb.ToString(), null));
            sb.Clear();
            parts.Add((null, blocks[i..j]));
        }
        if (sb.Length > 0) parts.Add((sb.ToString(), null));
        return s.Lines = new BlockLines(s.Touched, s.Claim.Key, used.ToArray(), parts);
    }

    /// <summary>
    /// The lines of blocks side by side along x. Runs merge on the written text, so blocks that print the same always merge the same way
    /// (two damaged blocks rounding to the same hp merge on the first save, not only the second).
    /// </summary>
    static void WriteRow(Structure s, ReadOnlySpan<(Int3 pos, Block block)> row, StringBuilder sb)
    {
        string tail = BlockTail(s, row[0].block, row[0].pos);
        for (int i = 0, j; i < row.Length; i = j)
        {
            string run = tail;
            for (j = i + 1; j < row.Length && (tail = BlockTail(s, row[j].block, row[j].pos)) == run; j++) { }
            Int3 start = row[i].pos;
            int end = start.X + (j - i - 1);
            sb.Append("block ").Append(I(start.X));
            if (end != start.X) sb.Append("..").Append(I(end));
            sb.Append(' ').Append(I(start.Y)).Append(' ').Append(I(start.Z)).Append(' ').Append(run).Append('\n');
        }
    }

    static string PaintLine(string name, Paint p)
    {
        var sb = new StringBuilder($"paint {name} base={Paint.Hex(p.Base)}");
        if (p.Accent != Paint.DefaultAccent) sb.Append($" accent={Paint.Hex(p.Accent)}");
        if (p.Pattern != Pattern.None) sb.Append($" pattern={p.Pattern.ToString().ToLowerInvariant()}");
        if (p.Stencil != 0) sb.Append($" stencil={Stencils.NameOf(p.Stencil)}{(p.StencilTurn == 0 ? "" : $":{p.StencilTurn * 90}")}");
        if (p.Grime != 0) sb.Append($" grime={p.Grime}");
        if (p.IsLamp) sb.Append($" lamp={p.Shape.ToString().ToLowerInvariant()} light={p.Lamp.Value.ToText()}");
        return sb.ToString();
    }

    /// <summary>A window block as it stood, on a "shattered" line: its type, shape, frame and turn, all its frame goes by.</summary>
    static string GlassTail(Structure s, Block b) =>
        s.TypeOf(b).Id + (b.Shape != 0 ? $" {s.ShapeOf(b).Id}" : "") + (b.Frame != default ? $" frame={b.Frame.ToString().ToLowerInvariant()}" : "") + (b.Rot != Orientations.Identity ? $" rot={Orientations.Name(b.Rot)}" : "");

    static string PaintTail(Structure s, FacePaint paint) =>
        !paint.Uniform ? " paint=" + string.Join(",", Dirs.All.Select(d => s.Palette.NameOf(paint[d]))) : paint.PX != 0 ? " paint=" + s.Palette.NameOf(paint.PX) : "";

    /// <summary>Everything on a block line after its coordinates.</summary>
    static string BlockTail(Structure s, Block b, Int3 pos)
    {
        BlockType t = s.TypeOf(b);
        var sb = new StringBuilder(t.Id);
        if (b.Shape != 0) sb.Append(' ').Append(t.IsArmor ? s.ShapeOf(b).Id : s.LookOf(b).StyleId);
        if (b.Frame != default) sb.Append(" frame=").Append(b.Frame.ToString().ToLowerInvariant());
        if (b.Rot != Orientations.Identity) sb.Append(" rot=").Append(Orientations.Name(b.Rot));
        sb.Append(PaintTail(s, b.Paint));
        if (b.Hp < s.StatsOf(b).MaxHp - 0.05f) sb.Append(" hp=").Append(Num(Math.Round(b.Hp, 1)));
        if (b.Open) sb.Append(" open");
        if (b.Off) sb.Append(" off");
        if (b.Alt) sb.Append(" alt");
        BlockRecord record = s.RecordAt(pos);
        if (b.Broken)
        {
            sb.Append(" broken=").Append((record.Broke?.Lot ?? 0).ToString(CultureInfo.InvariantCulture));
            if (record.Broke?.Charge is double locked) sb.Append(':').Append(Num(locked));
        }
        if (record.Id != 0) sb.Append(" id=").Append(record.Id.ToString("x16", CultureInfo.InvariantCulture));
        if (record.Owner != 0) sb.Append(" owner=").Append(record.Owner.ToString("x16", CultureInfo.InvariantCulture));
        IAged ages = record.Held as IAged;
        if (record.Held?.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key}:{kv.Value}" + (ages?.SpentOf(kv.Key) is > 0 and var age ? "@" + Math.Min(age, Oldest).ToString("0.######", CultureInfo.InvariantCulture) : "")).ToList() is { Count: > 0 } held)
            sb.Append(" held=").Append(string.Join(",", held));
        if (record.Light is LightSettings light) sb.Append(" light=").Append(light.ToText());
        if (record.Shield is ShieldShape shape) sb.Append(" shield=").Append(ShieldShapes.Text(shape));
        if (!record.Lined.None) sb.Append(" lined=").Append(record.Lined.Text());
        if (pos == s.Core && s.Claim.Key is string claim) sb.Append(" claim=").Append(claim);
        return sb.ToString();
    }

    // ---- Text helpers -----------------------------------------------------------------------

    /// <summary>The oldest a held thing is written: one a moment from spoiling hasn't spoilt, and an age of 1 is none a text may give.</summary>
    const double Oldest = 0.999999;

    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
    static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static bool IsName(string s) => s.Length > 0 && s != "-" && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    static bool TryRange(string s, out int a, out int b)
    {
        int dots = s.IndexOf("..", StringComparison.Ordinal);
        if (dots < 0)
        {
            bool ok = int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out a);
            b = a;
            return ok;
        }
        b = 0;
        return int.TryParse(s[..dots], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out a)
            && int.TryParse(s[(dots + 2)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out b)
            && a <= b;
    }

    /// <summary>Splits a line into tokens; "quoted strings" may hold spaces. '#' outside quotes ends the line.</summary>
    static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false, inToken = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '\\' && i + 1 < line.Length) sb.Append(line[++i]);
                else if (c == '"') quoted = false;
                else sb.Append(c);
                continue;
            }
            if (c == '#') break;
            if (c == '"') { quoted = true; inToken = true; continue; }
            if (char.IsWhiteSpace(c))
            {
                if (inToken) tokens.Add(sb.ToString());
                sb.Clear();
                inToken = false;
                continue;
            }
            sb.Append(c);
            inToken = true;
        }
        if (quoted) throw new FormatException("unclosed quote");
        if (inToken) tokens.Add(sb.ToString());
        return tokens;
    }
}
