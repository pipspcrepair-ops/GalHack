using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>The ship's own diagram on a display (T7.40, step 2).</summary>
public partial class DisplayTest
{
    /// <summary>Hangs a ship display by the building rules, its lower left cell at <paramref name="at"/>.</summary>
    static void HangShip(Structure s, Int3 at, Dir front)
    {
        var (cell, b) = LivingTest.At(s, s.Catalogue.Type("display-ship"), at, LivingTest.Facing(front));
        PlaceError why = Building.Place(s, cell, b, GalHack.Claims.Claim.Sleepers);
        Set(why == PlaceError.None, $"a ship display won't hang at {at}: {why}");
    }

    /// <summary>Stands the cupboard with the ship on its glass by the building rules, its foot at <paramref name="at"/>.</summary>
    internal static void StandCupboard(Structure s, Int3 at, Dir front)
    {
        var (cell, b) = LivingTest.At(s, s.Catalogue.Type("shelf"), at, LivingTest.Facing(front), Array.FindIndex(s.Catalogue.Type("shelf").Styles, t => t.StyleId == "e"));
        PlaceError why = Building.Place(s, cell, b, GalHack.Claims.Claim.Sleepers);
        Set(why == PlaceError.None, $"the cupboard won't stand at {at}: {why}");
    }

    /// <summary>Two ship displays side by side in the room on a roof (<see cref="Roof"/>), and across from them the cupboard: their lower left cells, the cupboard's last.</summary>
    static Int3[] HangShips(Structure s, Int3 low)
    {
        Int3[] at = { low + new Int3(1, 2, 4), low + new Int3(4, 2, 4) };
        foreach (Int3 p in at) HangShip(s, p, Dir.NegZ);
        Int3 cupboard = low + new Int3(1, 1, 1);
        StandCupboard(s, cupboard, Dir.PosZ);
        return at.Append(cupboard).ToArray();
    }

    /// <summary>
    /// What the diagram costs (--part=diagram-cost --file=FILE.gbp): on that ship, and on the largest hull of twelve the game rolls at the largest size, four boards up in
    /// a room on the roof (--boards=cupboards: one, and four cupboards with it on their glass). The first drawing; one block hurt; one gone; and all still, then a fight all over it, each beside the
    /// same with no board told. Told, and no check.
    /// </summary>
    IEnumerable<int> DiagramCost(Playthrough play)
    {
        GD.Print("-- what the diagram costs --");
        Catalogue cat = _game.Zone.Data.Catalogue;
        string file = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--file="))["--file=".Length..];
        Random rng = GalHack.Testing.Rolls.Of(nameof(DiagramCost));
        Structure ship = GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(file), cat, out _), largest = null;
        foreach (Structure hull in Hulls(cat, rng))
        {
            if (largest == null || hull.Count > largest.Count) largest = hull;
            yield return 0;
        }
        static string Others() => $"{Process.GetProcesses().Count(p => p.ProcessName.Contains("godot", StringComparison.OrdinalIgnoreCase) && !p.ProcessName.Contains("console", StringComparison.OrdinalIgnoreCase)) - 1} other runs going";
        // (The ship twice: the first of all pays for code never run before.)
        foreach (Structure s in new[] { ship, largest, GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(file), cat, out _) })
        {
            (Vessel v, Int3 low) = Roofed(play, s);
            if (OS.GetCmdlineUserArgs().Contains("--boards=cupboards"))
            {
                HangShip(s, low + new Int3(2, 4, 4), Dir.NegZ);
                for (int x = 2; x <= 5; x++) StandCupboard(s, low + new Int3(x, 1, 4), Dir.NegZ);
            }
            else foreach (int x in new[] { 1, 4 }) foreach (int y in new[] { 2, 3 }) HangShip(s, low + new Int3(x, y, 4), Dir.NegZ);
            var source = v.View.DisplaySource;
            v.View.DisplaySource = null;
            v.ApplyEdits();
            _game.FixedCamera = v.View.GlobalTransform * new Transform3D(Basis.LookingAt(Vector3.Back, Vector3.Up), StructureBridge.CellCenter(s, low + new Int3(3, 2, 1)).ToGodot());
            for (int i = 0; i < 3600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
            void Charge() => v.Power.ChargeMJ = v.Power.CapacityMJ;
            for (int i = 0; i < 180; i++) { Charge(); yield return 0; }
            var (min, max) = s.Bounds();
            GD.Print($"  ({s.Name}: {s.Count} cells of blocks in {s.Chunks.Count} chunks, {(max - min).X + 1} x {(max - min).Y + 1} x {(max - min).Z + 1} m; powered {v.View.Powered}, {v.View.Displays.Count()} displays up)");
            Set(v.View.Powered && v.View.Diagram == null, "no power, or drawn already");

            (int Chunks, double ReadMs, double WorstReadMs, int Pictures, double WorkMs, double WorstWorkMs, double ShowMs, double WorstShowMs) was = default;
            string Since()
            {
                var w = v.View.Diagram.Work;
                string said = $"{w.Pictures - was.Pictures} pictures, {w.Chunks - was.Chunks} chunks read in {w.ReadMs - was.ReadMs:F2} ms of frames (the worst frame yet {w.WorstReadMs:F2}), drawn in {w.WorkMs - was.WorkMs:F1} ms on workers (worst {w.WorstWorkMs:F1}), shown in {w.ShowMs - was.ShowMs:F2} ms of frames (worst {w.WorstShowMs:F2})";
                was = w;
                return said;
            }
            IEnumerable<int> Until(string what)
            {
                int ticks = 0;
                long from = Stopwatch.GetTimestamp();
                while (v.View.Diagram is not { UpToDate: true } && ticks < 1200) { Charge(); ticks++; yield return 0; }
                GD.Print($"  ({what}: on the boards after {ticks} ticks, {Stopwatch.GetElapsedTime(from).TotalMilliseconds:F0} ms; {Since()})");
            }
            v.View.DisplaySource = source;
            foreach (int x in Until("the first drawing")) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--dir=")) is string dir) _game.GetViewport().GetTexture().GetImage().SavePng($"{dir["--dir=".Length..]}/cost-{(s == ship ? "ship" : "largest")}.png");
            var plates = s.Blocks().Where(b => s.TypeOf(b.block).Id.EndsWith("-plated") && !b.pos.Y.Equals(low.Y)).Select(b => b.pos).OrderBy(p => (p.X, p.Y, p.Z)).ToList();
            Int3 one = plates[rng.Next(plates.Count)];
            for (int i = 0; i < 4; i++)
            {
                v.Hits.Shot(one, StructureBridge.CellCenter(s, one), N.Vector3.UnitY, s.MaxHp(s.Get(one)) * 0.1f, DamageType.Kinetic);
                foreach (int x in _drive.Wait(2)) yield return x;
                foreach (int x in Until("one block hurt")) yield return x;
                foreach (int x in _drive.Wait(20)) yield return x;
            }
            for (int i = 0; i < 3; i++)
            {
                Block b = s.Get(one);
                s.Clear(one); v.ApplyEdits();
                foreach (int x in Until("one block taken away")) yield return x;
                s.Set(one, b); v.ApplyEdits();
                foreach (int x in Until("and set back")) yield return x;
            }
            // All still, and then a fight: four hits a tick anywhere on it, the frames' own time beside the same with no board told.
            Rid view = _game.GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            for (int turn = 0; turn < 12; turn++)
            {
                bool up = turn % 2 == 0, fight = turn >= 6;
                v.View.DisplaySource = up ? source : null;
                foreach (var (_, d) in v.View.Displays) d.Node.Visible = up;
                for (int i = 0; i < 30; i++) { Charge(); yield return 0; }
                Since();
                List<double> frames = new(), reading = new(), showing = new(), sums = new();
                var last = was;
                double process = 0, physics = 0, cpu = 0, gpu = 0;
                long at = Stopwatch.GetTimestamp();
                for (int i = 0; i < 300; i++)
                {
                    Charge();
                    for (int k = 0; fight && k < 4; k++)
                    {
                        Int3 p = plates[rng.Next(plates.Count)];
                        if (s.TryGetBlock(p, out _, out Block b)) v.Hits.Shot(p, StructureBridge.CellCenter(s, p), N.Vector3.UnitY, s.MaxHp(b) * 0.25f, DamageType.Kinetic);
                    }
                    yield return 0;
                    frames.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
                    // What the machine alone does to a quarter millisecond: a sum, which asks nothing of anyone.
                    long summed = Stopwatch.GetTimestamp();
                    double sum = 0;
                    for (int k = 0; k < 250_000; k++) sum += k * 0.5;
                    sums.Add(sum > 0 ? Stopwatch.GetElapsedTime(summed).TotalMilliseconds : 0);
                    at = Stopwatch.GetTimestamp();
                    if (up && v.View.Diagram.Work is var w)
                    {
                        if (w.Chunks > last.Chunks) reading.Add(w.ReadMs - last.ReadMs);
                        if (w.Pictures > last.Pictures) showing.Add(w.ShowMs - last.ShowMs);
                        last = w;
                    }
                    process += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000 / 300;
                    physics += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000 / 300;
                    cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) / 300;
                    gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) / 300;
                }
                foreach (var l in new[] { frames, reading, showing, sums }) l.Sort();
                static string Of(List<double> l) => l.Count == 0 ? "none" : $"{l.Count} frames, {l[l.Count / 2]:F2} ms the usual one, {l[^1]:F2} the worst";
                GD.Print($"  ({(fight ? "a fight" : "still")}, {(up ? "boards up" : "none     ")}: a tick and its frame {frames[150]:F2} ms the middle one, {frames[285]:F2} the 95th, {frames[^1]:F2} the worst; frames {process:F2}, ticks {physics:F2}, drawing {cpu:F2} and {gpu:F2} on the card; a sum beside it {Of(sums)}, {sums.Count(t => t > sums[sums.Count / 2] + 1)} of them over a millisecond late{(up ? $"; reading {Of(reading)}; showing {Of(showing)}; {Since()}" : "")}; {Others()})");
            }
            v.View.DisplaySource = source;
            _game.FixedCamera = null;
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(30)) yield return x;
        }
    }

    // ---- the diagram: its shape, its hurt, its plane -------------------------------------------------------

    /// <summary>The diagram's colours as the agreed drawing has them: the glass, a room, a door.</summary>
    static readonly (int R, int G, int B) Glass = (11, 15, 18), RoomDark = (17, 34, 42), DoorLight = (150, 226, 238);

    /// <summary>
    /// A diagram's picture held cell by cell against the blocks themselves, by the drawing's own rules worked out here again: the bow to the left, each view as large as its place allows, a cell
    /// lit where a block stands (in the cut's plane; anywhere in the column from above), a door light, a sealed room dark, and red where anything along the line of sight has lost health.
    /// </summary>
    static (int Right, List<string> Wrong, int Red) Held(Structure s, IEnumerable<Room> rooms, DiagramCut cut, ReadOnlySpan<uint> points)
    {
        var (min, max) = s.Bounds();
        Int3 size = max - min + new Int3(1, 1, 1);
        int nl = cut.AlongX ? size.X : size.Z, na = cut.AlongX ? size.Z : size.X, ny = size.Y;
        int L(Int3 p) => cut.AlongX ? max.X - p.X : p.Z - min.Z;
        int A(Int3 p) => cut.AlongX ? p.Z : p.X;
        int Down(Int3 p) => (cut.AlongX ? max.Z : max.X) - A(p);
        var plane = new Dictionary<(int, int), string>();
        var tops = new HashSet<(int, int)>();
        var hurtSide = new HashSet<(int, int)>();
        var hurtTop = new HashSet<(int, int)>();
        foreach (var (at, b) in s.Blocks())
            foreach (Int3 p in s.CellsOf(at, b))
            {
                tops.Add((L(p), Down(p)));
                if (A(p) == cut.Plane) plane[(L(p), max.Y - p.Y)] = s.TypeOf(b).IsDoor ? "door" : "block";
                if (b.Hp >= s.MaxHp(b) - 0.01f) continue;
                hurtSide.Add((L(p), max.Y - p.Y));
                hurtTop.Add((L(p), Down(p)));
            }
        foreach (Room room in rooms) if (room.Sealed) foreach (Int3 p in room.Cells) if (A(p) == cut.Plane) plane.TryAdd((L(p), max.Y - p.Y), "room");
        int right = 0, red = 0;
        var wrong = new List<string>();
        void Look(string view, ReadOnlySpan<uint> points, int x0, int y0, int wide, int high, bool middle, int down, Func<int, int, string> what, HashSet<(int, int)> hurt)
        {
            float each = Math.Min(wide / (float)nl, high / (float)down);
            float left = x0 + (middle ? (wide - nl * each) / 2 : 0), top = y0 + (high - down * each) / 2;
            for (int r = 0; r < down; r++)
                for (int l = 0; l < nl; l++)
                {
                    uint c = points[(int)(top + (r + 0.5f) * each) * Diagram.Width + (int)(left + (l + 0.5f) * each)];
                    (int R, int G, int B) is_ = ((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255));
                    bool isRed = is_.R > is_.G * 1.5f && is_.R > is_.B * 1.5f, meant = hurt.Contains((l, r));
                    string there = what(l, r);
                    bool ok = isRed == meant && (meant || there switch
                    {
                        "block" => is_ != Glass && is_ != RoomDark && is_ != DoorLight,
                        "door" => is_ == DoorLight,
                        "room" => is_ == RoomDark,
                        _ => view == "above" ? is_ == Glass : is_ == Glass || is_ == RoomDark,
                    });
                    if (isRed) red++;
                    if (ok) right++;
                    else wrong.Add($"{view} {l},{r}: {there}{(meant ? " hurt" : "")} shown {is_}");
                }
        }
        const float Fine = 0.75f;
        Look("cut", points, 0, 15, (int)(900 * Fine), (int)(600 * Fine), false, ny, (l, r) => plane.GetValueOrDefault((l, r), "nothing"), hurtSide);
        Look("above", points, (int)(900 * Fine) + 16, 0, (int)(740 * Fine), (int)(640 * Fine), true, na, (l, r) => tops.Contains((l, r)) ? "block" : "nothing", hurtTop);
        return (right, wrong, red);
    }

    /// <summary>Would the structure fall into pieces without this block?</summary>
    static bool HoldsMore(Structure s, Int3 without)
    {
        if (!s.Has(without)) return false;
        Int3 first = s.Cells().Select(c => c.pos).First(p => p != without);
        var seen = new HashSet<Int3> { first, without };
        var next = new Queue<Int3>(seen.Take(1));
        while (next.TryDequeue(out Int3 p))
            foreach (Dir d in Enum.GetValues<Dir>())
                if (s.Has(p + d.Vec()) && seen.Add(p + d.Vec())) next.Enqueue(p + d.Vec());
        return seen.Count < s.Count;
    }

    /// <summary>What a structure's boards show is itself, every cell of both views.</summary>
    static void Itself(Vessel v, string when)
    {
        StructureDiagram d = v.View.Diagram;
        Set(d?.Shown != null, $"{when} nothing is drawn");
        var (right, wrong, red) = Held(v.Structure, v.Rooms.Rooms, d.Shown.Cut, d.Painted);
        Check(wrong.Count == 0, $"{when} every cell of both views: {right} right, {wrong.Count} wrong, {red} red (cut at {d.Shown.Cut}){(wrong.Count > 0 ? ": " + string.Join("; ", wrong.Take(5)) : "")}");
    }

    /// <summary>
    /// The cupboard is handed the one picture the ship's boards have, and where in it the view from above lies: the least box round all that is drawn of it there, so on its glass the whole craft shows
    /// and as large as it goes.
    /// </summary>
    static void OnGlass(Vessel v, string when)
    {
        StructureDiagram d = v.View.Diagram;
        ShaderMaterial glass = d.Material(Display.Craft);
        int on = v.View.Displays.Count(x => x.Display.Pane.Shows == Display.Craft && x.Display.Node.MaterialOverride == glass);
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = 0; y < Diagram.Height; y++)
            for (int x = (int)(900 * 0.75f) + 16; x < Diagram.Width; x++)
            {
                uint c = d.Painted[y * Diagram.Width + x];
                if (((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255)) == Glass) continue;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            }
        var told = (Vector4)glass.GetShaderParameter("above");
        Check(on == 1 && glass.GetShaderParameter("views").AsGodotObject() is Texture2D one && one == d.Material(Display.Ship).GetShaderParameter("views").AsGodotObject(),
            $"{when} the cupboard's glass and the ship's boards have one picture between them ({on} cupboard)");
        Check(told == new Vector4(x0, y0, x1 - x0 + 1, y1 - y0 + 1), $"{when} the cupboard shows all of it from above and nothing round it (told {told}, drawn {x0},{y0} to {x1},{y1})");
    }

    IEnumerable<int> Diagrams(Playthrough play)
    {
        GD.Print("-- the ship's own diagram --");
        Planes();
        Random rng = GalHack.Testing.Rolls.Of(nameof(Diagrams));
        foreach (string file in new[] { "shuttle", "hauler", "outpost" })
        {
            Structure s = _game.Zone.Data.Blueprint(file + ".gbp");
            (Vessel v, Int3 low) = Roofed(play, s);
            Int3[] boards = HangShips(s, low);
            v.ApplyEdits();
            _game.FixedCamera = v.View.GlobalTransform * new Transform3D(Basis.LookingAt(Vector3.Back, Vector3.Up), StructureBridge.CellCenter(s, low + new Int3(3, 2, 1)).ToGodot());
            IEnumerable<int> Ticks(int n) { for (int i = 0; i < n; i++) { v.Power.ChargeMJ = v.Power.CapacityMJ; yield return 0; } }
            IEnumerable<int> Drawn() { foreach (int x in Ticks(20)) yield return x; for (int i = 0; i < 600 && v.View.Diagram is not { UpToDate: true }; i++) foreach (int x in Ticks(1)) yield return x; }
            IEnumerable<int> Shot(Int3 at, float share)
            {
                if (s.TryGetBlock(at, out Int3 anchor, out Block b)) v.Hits.Shot(at, v.ToWorld(StructureBridge.CellCenter(s, at)).ToNumerics(), N.Vector3.UnitY, s.MaxHp(b) * share, DamageType.Kinetic, wear: true);
                yield return 0;
            }
            // Dark till its own is drawn: no picture at all is handed to the boards before.
            int dark = 0, early = 0;
            for (int i = 0; i < 3600 && v.View.Diagram?.Shown == null; i++)
            {
                if (v.View.Diagram is { } making && making.Shown == null) { dark++; if (making.Material(Display.Ship).GetShaderParameter("views").VariantType != Variant.Type.Nil) early++; }
                foreach (int x in Ticks(1)) yield return x;
            }
            foreach (int x in Drawn()) yield return x;
            Set(v.View.Powered && v.View.Diagram is { UpToDate: true }, $"the {file}'s diagram isn't drawn");
            for (int i = 0; i < 1200 && v.PendingShapes > 0; i++) yield return 0;
            foreach (int x in Ticks(60)) yield return x;
            Check(dark > 0 && early == 0 && v.View.Diagram.Material(Display.Ship).GetShaderParameter("views").VariantType != Variant.Type.Nil, $"its boards show no picture till its own is drawn ({file}: {dark} ticks without one, {early} with another)");
            Itself(v, $"the {file}'s boards show the {file},");
            bool bow = s.Blocks().Any(b => s.TypeOf(b.block).IsThruster);
            var (min, max) = s.Bounds();
            DiagramCut cut = v.View.Diagram.Shown.Cut;
            Check(cut.Bow == bow && cut.AlongX == (!bow && max.X - min.X > max.Z - min.Z), $"what has thrusters is cut fore and aft, what has none along its longer side ({file}: {cut}, {max.X - min.X + 1} by {max.Z - min.Z + 1})");
            var panes = v.View.Displays.Where(d => d.Display.Pane.Shows == Display.Ship).ToList();
            Check(panes.Count == 2 && panes.All(d => d.Display.Node.MaterialOverride == v.View.Diagram.Material(Display.Ship)), $"two boards of one structure share one picture ({panes.Count})");

            OnGlass(v, $"whole ({file}),");
            Kept(s, file);

            // PLANNING's three hits: in the cut, off to the side of it, and low under whatever stands over it.
            int A(Int3 p) => cut.AlongX ? p.Z : p.X;
            var hull = s.Blocks().Where(b => s.TypeOf(b.block).Id.EndsWith("-plated") && !(b.pos.X >= low.X && b.pos.X <= low.X + 7 && b.pos.Y >= low.Y && b.pos.Z >= low.Z && b.pos.Z <= low.Z + 5)).Select(b => b.pos).ToList();
            Int3 inCut = hull.Where(p => A(p) == cut.Plane).OrderBy(_ => rng.Next()).First();
            Int3 aside = hull.OrderByDescending(p => Math.Abs(A(p) - cut.Plane)).First();
            Int3 under = hull.Where(p => A(p) != cut.Plane && Enumerable.Range(p.Y + 2, Math.Max(0, max.Y - p.Y - 1)).Any(y => s.Has(new Int3(p.X, y, p.Z)))).OrderBy(p => p.Y).ThenBy(_ => rng.Next()).First();
            foreach (var (where, at) in new[] { ("in the cut", inCut), ("off to the side of the cut", aside), ("low under a roof", under) })
            {
                foreach (int x in Shot(at, 0.4f)) yield return x;
                foreach (int x in Drawn()) yield return x;
                Set(s.TryGet(at, out Block hurt) && hurt.Hp < s.MaxHp(hurt) * 0.7f, $"the block {where} at {at} wasn't hurt, or is gone");
                Itself(v, $"a hit {where} shows red in both views, there and nowhere else,");
                v.Hits.Heal(at, s.MaxHp(s.Get(at)));
                foreach (int x in Drawn()) yield return x;
                Itself(v, $"mended, a hit {where} is no longer red,");
            }

            // A block more at its end, in the cut's plane; and one shot away.
            Int3 add = new Int3(cut.AlongX ? min.X - 1 : cut.Plane, inCut.Y, cut.AlongX ? cut.Plane : max.Z + 1);
            s.Set(add, Building.Make(s, s.Catalogue.Type("iron-plated")));
            v.ApplyEdits();
            foreach (int x in Drawn()) yield return x;
            Itself(v, "a block added shows,");
            OnGlass(v, $"a block longer ({file}),");
            s.Clear(add);
            v.ApplyEdits();
            for (int i = 0; i < 40 && s.Has(inCut); i++) foreach (int x in Shot(inCut, 0.5f)) yield return x;
            foreach (int x in Drawn()) yield return x;
            Set(!s.Has(inCut), $"the block at {inCut} won't be shot away");
            Itself(v, "a block shot away shows its hole,");
            // Its bars, a block gone and one hurt.
            foreach (int x in Shot(aside, 0.4f)) yield return x;
            foreach (int x in Drawn()) yield return x;
            foreach (int x in Ticks(30)) yield return x;
            float[] shown = panes[0].Display.Shown;
            double hp = 0, whole = v.Hits.Fallen.Sum(f => (double)s.MaxHp(f.Value)), air = 0, volume = 0;
            foreach (var (_, b) in s.Blocks()) (hp, whole) = (hp + Math.Min(b.Hp, s.MaxHp(b)), whole + s.MaxHp(b));
            var outside = Outside(v, panes[0].Display.Pane.Middle);
            foreach (Room r in v.Rooms.Rooms)
            {
                volume += r.Cells.Count;
                air += r.Cells.Count * (v.AirOf(r) is { } own ? Breath(own.Temperature, own.Oxygen, own.Toxic) : Breath(outside.Temperature, outside.OxygenPercent, outside.Toxic));
            }
            Set(v.Hits.Fallen.Count > 0 && volume > 0, "nothing has fallen, or it has no room");
            Check(Math.Abs(shown[(int)DisplayFigure.Hull] - hp / whole) < 1e-3 && hp < whole, $"its hull bar is the health of its blocks, those shot away counted ({file}: shows {shown[(int)DisplayFigure.Hull]:P2}, {hp / whole:P2})");
            Check(Math.Abs(shown[(int)DisplayFigure.Aboard] - air / volume) < 0.01, $"its air bar is how freely one breathes in its rooms, by their size ({file}: shows {shown[(int)DisplayFigure.Aboard]:F3}, {air / volume:F3})");

            // The cupboard's three, beside the same; its bank then half, and nearly empty.
            DeviceDraws.Showing cupboard = v.View.Displays.Select(d => d.Display).Single(d => d.Pane.Shows == Display.Craft);
            Check(Math.Abs(Of(cupboard, DisplayFigure.Hull) - hp / whole) < 1e-3 && Math.Abs(Of(cupboard, DisplayFigure.Aboard) - air / volume) < 0.01,
                $"the cupboard's bars are the same hull and air ({file}: hull {Of(cupboard, DisplayFigure.Hull):P2}, {hp / whole:P2}; air {Of(cupboard, DisplayFigure.Aboard):F3}, {air / volume:F3})");
            var bank = new List<string>();
            int right = 0;
            foreach (double share in new[] { 0.5, 0.03 })
            {
                for (int i = 0; i < 30; i++) { v.Power.ChargeMJ = v.Power.CapacityMJ * share; yield return 0; }
                bool ok = Math.Abs(Of(cupboard, DisplayFigure.Charge) - share) < 0.02 && Of(cupboard, DisplayFigure.Low) == (share < 0.1 ? 1 : 0);
                if (ok) right++;
                bank.Add($"at {share:P0} it shows {Of(cupboard, DisplayFigure.Charge):P0}, nearly empty {Of(cupboard, DisplayFigure.Low)}");
            }
            Check(right == 2, $"the cupboard's power bar is its bank's charge, and red when that is nearly gone ({file}: {string.Join("; ", bank)})");
            foreach (int x in Ticks(30)) yield return x;

            // Under fire without a pause, a block shot away most seconds (none that holds a piece on: the boards would go with it): drawn no oftener than the readings, and cut where it was.
            int pictures = v.View.Diagram.Work.Pictures, moved = 0, fallen = v.Hits.Fallen.Count;
            for (int i = 0; i < 600; i++)
            {
                Int3 at = hull[rng.Next(hull.Count)];
                foreach (int x in Shot(at, i % 60 == 0 && !HoldsMore(s, at) ? 4f : 0.1f)) yield return x;
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                if (v.View.Diagram?.Shown.Cut != cut) moved++;
            }
            Set(v.View.Diagram != null, $"its boards were shot loose ({s.Count} cells left, {v.View.Displays.Count()} displays, a board where it hung: {s.Has(boards[0])})");
            Set(v.Hits.Fallen.Count >= fallen + 5, $"under fire only {v.Hits.Fallen.Count - fallen} blocks fell");
            double often = (v.View.Diagram.Work.Pictures - pictures) / 10.0;
            Check(often is >= 1 and <= 4.2, $"hit every tick, it is drawn no oftener than four times a second ({file}: {often:F1})");
            Check(moved == 0, $"under fire it is cut where it was ({file}: {moved} of 600 ticks elsewhere, {v.Hits.Fallen.Count - fallen} blocks gone)");
            foreach (int x in Drawn()) yield return x;
            Itself(v, "shot all over, its boards show it as it stands,");

            // Far off nothing is drawn; near again it is.
            Transform3D eye = _game.FixedCamera.Value;
            _game.FixedCamera = new Transform3D(Basis.Identity, v.ToWorld((new Vector3(low.X, low.Y + 60, low.Z)).ToNumerics()));
            foreach (int x in Ticks(30)) yield return x;
            pictures = v.View.Diagram.Work.Pictures;
            foreach (int x in Shot(hull.First(s.Has), 0.1f)) yield return x;
            foreach (int x in Ticks(60)) yield return x;
            Check(v.View.Diagram.Work.Pictures == pictures, $"from sixty metres off it isn't drawn again ({file}: {v.View.Diagram.Work.Pictures - pictures} pictures)");
            _game.FixedCamera = eye;
            foreach (int x in Drawn()) yield return x;
            Itself(v, "near again, its boards show it as it stands,");

            // Without power dark; its boards gone, the picture is let go; hung again, it is drawn anew.
            bool Lit() => v.View.Displays.Where(d => d.Display.Pane.Shows.Views.Count > 0).Any(d => d.Display.Node.GetInstanceShaderParameter("powered") is var on && (on.VariantType == Variant.Type.Nil || (float)on > 0));
            Set(Lit(), "with power no board is lit");
            v.PowerOn = false;
            foreach (int x in _drive.Wait(30)) yield return x;
            Check(!Lit(), $"without power the ship's boards and the cupboard's are dark ({file})");
            v.PowerOn = true;
            foreach (int x in Ticks(30)) yield return x;
            // The cupboard alone: it is drawn for it too.
            foreach (Int3 at in boards.Take(2)) if (s.TryGetBlock(at, out Int3 anchor, out _)) s.Clear(anchor);
            v.ApplyEdits();
            foreach (int x in Ticks(40)) yield return x;
            foreach (int x in Shot(hull.First(s.Has), 0.3f)) yield return x;
            foreach (int x in Drawn()) yield return x;
            Set(v.View.Displays.Count(d => d.Display.Pane.Shows.Views.Count > 0) == 1, "the cupboard isn't the one display left with the ship on it");
            Itself(v, "the cupboard the last with it on, its glass shows it as it stands,");
            if (s.TryGetBlock(boards[2], out Int3 stood, out _)) s.Clear(stood);
            v.ApplyEdits();
            foreach (int x in Ticks(40)) yield return x;
            Check(v.View.Diagram == null, $"its last board gone, its picture is let go ({file})");
            HangShip(s, boards[0], Dir.NegZ);
            v.ApplyEdits();
            foreach (int x in Ticks(20)) yield return x;
            foreach (int x in Drawn()) yield return x;
            Itself(v, "a board lost and hung again shows it,");
            _game.FixedCamera = null;
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
    }

    /// <summary>The plane a structure is cut at: kept while it is shot to pieces, ball after ball, till a tenth of it is gone; and a new one when it is built into another shape.</summary>
    void Planes()
    {
        Random rng = GalHack.Testing.Rolls.Of(nameof(Planes));
        DiagramPart[] Read(Structure s) => s.Chunks.Keys.Select(k => DiagramPart.Read(s, k)).ToArray();
        int hits = 0;
        var moved = new List<string>();
        var stuck = new List<string>();
        foreach (string file in new[] { "dart", "frigate", "hauler", "outpost", "pod", "rover", "shuttle", "starter", "tank" })
        {
            Structure s = _game.Zone.Data.Blueprint(file + ".gbp");
            Diagram first = Diagram.Of(Read(s), Array.Empty<Int3>(), null), now = first;
            for (int all = s.Count, n = 0; s.Count > all * 0.9 && n < 40; n++, hits++)
            {
                var blocks = s.Blocks().Select(b => b.pos).ToList();
                Int3 at = blocks[rng.Next(blocks.Count)];
                foreach (Int3 p in blocks.Where(p => (p - at) is var d && d.X * d.X + d.Y * d.Y + d.Z * d.Z <= 2).ToList()) s.Clear(p);
                now = Diagram.Of(Read(s), Array.Empty<Int3>(), now);
                if (now.Cut != first.Cut) { moved.Add($"{file} from {first.Cut.Plane} to {now.Cut.Plane} with {100.0 * s.Count / all:F0} % left"); break; }
            }
            // A hall of four decks built on beside it (across the planes it is cut in), its own length and more.
            var (min, max) = s.Bounds();
            Block wall = Building.Make(s, s.Catalogue.Types.First(t => t != null && t.Id == "iron-plated"));
            bool alongX = now.Cut.AlongX;
            int from = (alongX ? max.Z : max.X) + 2, to = from + 8, start = alongX ? min.X : min.Z, back = Math.Max(alongX ? max.X : max.Z, start + 24);
            for (int a = from; a <= to; a++)
                for (int y = 0; y <= 16; y++)
                    for (int l = start; l <= back; l++)
                        if (a == from || a == to || l == start || l == back || y % 4 == 0) s.Set(alongX ? new Int3(l, min.Y + y, a) : new Int3(a, min.Y + y, l), wall);
            DiagramCut after = Diagram.Of(Read(s), Array.Empty<Int3>(), now).Cut;
            if (after.AlongX != alongX || after.Plane <= from || after.Plane >= to) stuck.Add($"{file}: {now.Cut} then {after}, the hall from {from} to {to}");
        }
        Check(moved.Count == 0, $"shot at till a tenth of it is gone, a structure is cut where it was ({hits} hits on nine): {string.Join("; ", moved.DefaultIfEmpty("all"))}");
        Check(stuck.Count == 0, $"built into another shape, it is cut anew, through what was built: {string.Join("; ", stuck.DefaultIfEmpty("all nine"))}");
    }
}
