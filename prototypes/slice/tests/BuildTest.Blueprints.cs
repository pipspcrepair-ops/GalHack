using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Game;
using Slice.Items;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The BLUEPRINTS tab and its starter set. Pure first: every starter loads, powers on and is fitted
/// for its mode; a saved structure loads back exactly; the frigate's hangar takes the Skiff. Then in
/// the world, through the tab's own widgets: Survival's PLACE waits on locked devices and starts the
/// projector; Creative's PLACE sets each starter down whole on clear ground (nothing of it in the
/// ground, no long frame), and each powers on and moves in its mode (the hover tank excepted: Large
/// Hover isn't in the game yet); SAVE keeps a structure you sit in under a typed name, under Yours.
/// </summary>
public partial class BuildTest
{
    const string TestFolder = "user://blueprints-test";

    void BlueprintChecks()
    {
        GameData data = GameData.Shared;
        float g = GalHack.Physics.Units.StandardGravity;
        var library = new BlueprintLibrary(data, g, TestFolder);
        Check(library.Starters.Count == data.Rules.Build.Library.Count,
            $"the starter set loads: {string.Join(", ", library.Starters.Select(e => $"{e.Name} ({BlueprintsSection.ModeLabel(e)})"))}");
        foreach (LibraryEntry e in library.Starters)
        {
            Structure s = e.Plan;
            StructureStats st = StructureStats.Compute(s);
            Check(s.Core != null && st.Powered && s.Claim == Claim.None,
                $"{e.Name}: {s.Count} blocks, {st.Mass:F1} t, powers on ({st.PowerOut:F2} MW out, {st.PowerUse:F2} MW at full load), a design nobody claims till it is placed");
            if (s.Mode == CoreMode.Base)
            {
                Check(st.Generators > 0 && st.Containers > 0 && BuildingBridge.MachinesOn(data.Items, s).Any(), $"{e.Name}: a constructor, a generator, and storage to hold its fuel");
                continue;
            }
            List<string> missing = ModeFit.Missing(s, s.Mode, data.Handling, g);
            HandlingStats h = e.Handling;
            Check(missing.Count == 0 && h.CanLiftOff && h.Accel(Direction.Forward) > 2f && h.TurnRate > 5f,
                $"{e.Name}: fitted for {BlueprintsSection.ModeLabel(e)} ({h.Accel(Direction.Forward):F1} m/s², {h.TurnRate:F0} °/s, {h.TopSpeed:F0} m/s, lift margin {h.LiftMargin:+0;-0} kN){(missing.Count > 0 ? $": missing {string.Join(", ", missing)}" : "")}");
        }
        LibraryEntry fighter = library.Starters.FirstOrDefault(e => e.Plan.Blocks().Any(b => e.Plan.TypeOf(b.block).Function == "weapon"));
        LibraryEntry shuttle = library.Starters.FirstOrDefault(e => e.Plan.Blocks().Count(b => e.Plan.TypeOf(b.block).IsCommandChair) >= 2);
        Check(fighter != null && shuttle != null && shuttle.Plan.Blocks().Count(b => shuttle.Plan.TypeOf(b.block).Function == "container") >= 4,
            $"the fighter carries guns ({fighter?.Name}), the shuttle two seats and cargo ({shuttle?.Name})");

        // Each frigate's hangar: an empty box open to the outside at one end, the Skiff standing on its legs inside with room round it.
        LibraryEntry skiff = library.Starters.First(e => e.File == data.Rules.Build.StarterBlueprint);
        float legs = new StructureVessel(skiff.Plan, data.Handling).LandingGear.Select(l => l.Length).DefaultIfEmpty(0f).Max();
        var need = new Vector3(skiff.Size.X, skiff.Size.Y + legs, skiff.Size.Z) + Vector3.One;
        foreach (string file in new[] { "frigate.gbp", "frigate-wide.gbp" })
        {
            string shut = "not on the list";
            LibraryEntry carrier = library.Starters.FirstOrDefault(e => e.File == file);
            Check(carrier != null && Hangar(carrier.Plan, need, out shut), $"a ready-made carrier's hangar takes the Skiff with a metre to spare, open at one end ({carrier?.Name ?? file}, {need.X:F1} x {need.Y:F1} x {need.Z:F1} m{(shut != null ? $": {shut}" : "")})");
        }

        ReadOnce(data, library, skiff, g);
        RoundTrip(data, skiff.Plan);
        RoundTrip(data, library.Starters.First(e => e.Plan.Mode == CoreMode.Base).Plan);
    }

    /// <summary>
    /// A big ship's file takes a good part of a second to read, so each is read once: another world's gravity, or a blueprint saved, changed or thrown away, reads
    /// nothing else again, and the numbers are those of a library read afresh.
    /// </summary>
    void ReadOnce(GameData data, BlueprintLibrary library, LibraryEntry skiff, float g)
    {
        string folder = ProjectSettings.GlobalizePath(TestFolder);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        library.Refresh();
        LibraryEntry first = library.Save(skiff.Plan, "Kept", out _), second = library.Save(skiff.Plan, "Changed", out _), third = library.Save(skiff.Plan, "Thrown away", out _);
        string Numbers(LibraryEntry e) => $"{e.Name} {e.Blocks} {e.MassT:R} {e.Size} {(e.Handling is { } h ? $"{h.LiftMargin:R} {h.Weight:R} {h.TurnRate:R} {h.TopSpeed:R} {h.Accel(Direction.Forward):R}" : "stands")} {Cargo.All(e.Cargo)} {e.Cost}";
        List<LibraryEntry> before = library.All.ToList();
        float other = 0.3f * g;
        library.On(other);
        var fresh = new BlueprintLibrary(data, other, TestFolder);
        Check(library.All.SequenceEqual(before) && fresh.Gravity == other && fresh.All.Select(Numbers).SequenceEqual(library.All.Select(Numbers)),
            $"on another gravity no blueprint is read again, and each has the numbers it is read with there ({before.Count} blueprints)");
        library.On(g);
        File.WriteAllText(second.File, BlueprintLibrary.Text(skiff.Plan, "Changed since"));
        File.Delete(third.File);
        library.Refresh();
        Check(library.Starters.SequenceEqual(before.Take(library.Starters.Count)) && library.Yours.Contains(first) && !library.Yours.Contains(second) && library.Yours.Select(y => y.Name).SequenceEqual(new[] { "Changed since", "Kept" }),
            $"a blueprint changed or thrown away is the only one read again: under Yours {string.Join(", ", library.Yours.Select(y => y.Name))}");
        Check(library.All.All(e => e.Cost.Equals(BlueprintLibrary.Cost(data.Items, e.Plan))), "each has its bill counted");
        Directory.Delete(folder, true);
        library.Refresh();
    }

    /// <summary>Each ready-made design's page and ghost give the one count of its blocks, a block of many cells once; what it costs is told in items.</summary>
    IEnumerable<int> Counted()
    {
        var wrong = new List<string>();
        var said = new List<string>();
        foreach (int x in StandAt(_play.FlatSpot(_game.Start, 140f, 0f, 0.5f, span: 14f))) yield return x;
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        _game.Survivor.Pitch = -0.5f; // (the ghost stands where you look: on the open ground ahead)
        Gui.Measure = true;
        foreach (LibraryEntry e in Tab.Library.Starters.ToList())
        {
            foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
            foreach (int x in _drive.ClickWidget($"bp:entry:{Tab.Library.All.ToList().IndexOf(e)}")) yield return x;
            foreach (int x in _drive.Wait(3)) yield return x;
            List<string> page = _game.Menu.Root.Gui.Texts.Select(t => t.Text).ToList();
            foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
            for (int t = 0; t < 60 && !_game.Builder.PlanShown; t++) yield return 0;
            foreach (int x in _drive.Wait(2)) yield return x; // (shown, and its line written)
            string ghost = _game.Builder.Verdict ?? "";
            _game.Builder.StopProjecting();
            int blocks = e.Plan.Blocks().Count(), items = BlueprintLibrary.Cost(_game.Zone.Data.Items, e.Plan).Sum(kv => kv.Value);
            int at = page.IndexOf("BLOCKS");
            string number = at >= 0 && at + 1 < page.Count ? page[at + 1] : "no BLOCKS on its page";
            said.Add($"{e.Name} {number}, {items:N0} items");
            if (number != $"{blocks:N0}" || !page.Contains($"{items:N0} ITEMS") || page.Any(t => t.EndsWith(" BLOCKS")) || !ghost.StartsWith($"{e.Name} · {blocks} BLOCKS · ")) wrong.Add($"{e.Name}, {blocks} blocks and {items} items: \"{number}\", {string.Join(" / ", page.Where(t => t.EndsWith(" BLOCKS") || t.EndsWith(" ITEMS")))}, its ghost \"{ghost}\"");
        }
        Gui.Measure = false;
        _game.Survivor.Pitch = 0f;
        Check(wrong.Count == 0 && said.Count == Tab.Library.Starters.Count, $"each design's page and its ghost give the same count of its blocks, and its cost is in items ({string.Join("; ", wrong.Count > 0 ? wrong : said)})");
    }

    /// <summary>
    /// Whatever stands on a ready-made design, a player can put up by hand (the owner, 27 Dec): each block's and device's item has its place in the tech
    /// tree and is made somewhere, and the gallery offers each fitting and decoration, with the whole tree open. Every design in the folder, in the library or not.
    /// </summary>
    void BuiltByHand()
    {
        GameData data = _game.Zone.Data;
        ItemCatalogue items = data.Items;
        string theme = _game.Builder.DecoTheme;
        _game.Builder.DecoTheme = null; // (every theme's)
        List<BuildTool.DecoChoice> gallery = _game.Builder.DecoChoices();
        _game.Builder.DecoTheme = theme;
        HashSet<string> decos = gallery.Where(c => c.Piece != null).Select(c => c.Piece.Id).ToHashSet(), fittings = gallery.Where(c => c.Living != null).Select(c => c.Living.Id).ToHashSet();
        var not = new List<string>();
        string[] files = Directory.GetFiles(GameData.Own("data/blueprints"), "*.gbp").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        foreach (string file in files)
        {
            Structure s = data.Blueprint(file);
            IEnumerable<string> ids = BuildingBridge.BlocksOf(s).Select(b => b.BlockId).Concat(s.Fields.SelectMany(f => BuildingBridge.FieldItems(s, f)).Select(kv => kv.Key)).Distinct();
            foreach (string id in ids)
            {
                ItemDef item = items.BlockItem(id) ?? (items.TryGet(id, out ItemDef part) ? part : null); // (a force field's component is no block)
                string why = item == null ? "no item" : item.Ordered == null ? "made nowhere" : item.Unlock == null ? "not in the tech tree"
                    : item.Unlock.Parent is string under && _game.Progress.Node(under) == null ? $"under {under}, which is not in the tech tree" : null;
                if (why != null) not.Add($"{file}: {id} ({why})");
            }
            not.AddRange(s.Blocks().Select(b => s.TypeOf(b.block)).Where(t => t.Flavour).Select(t => (t.Head ?? t).Id).Distinct().Where(t => !fittings.Contains(t)).Select(t => $"{file}: {t} (not in the gallery)"));
            not.AddRange(s.Decos.Select(d => d.Piece).Distinct().Where(d => !decos.Contains(d)).Select(d => $"{file}: {d} (not in the gallery)"));
        }
        Check(files.Length > 0 && not.Count == 0,
            $"every block, device and decoration on the {files.Length} ready-made designs can be unlocked, made and put up by a player{(not.Count > 0 ? ": not " + string.Join("; ", not) : "")}");
    }

    /// <summary>A structure saved and read back is the same structure: blocks, shapes, turns, paint, doors, lights; every block whole.</summary>
    void RoundTrip(GameData data, Structure plan)
    {
        Structure s = BlueprintLibrary.Design(plan, "Round Trip");
        // Wear one block, open a door, restyle a light: the design keeps all but the wear.
        var rng = Rolls.Of(nameof(RoundTrip));
        var cells = s.Blocks().Select(b => b.pos).ToList();
        Int3 worn = cells[rng.Next(cells.Count)];
        Block w = s.Get(worn);
        w.Hp *= 0.5f;
        s.Set(worn, w);
        var lamps = cells.Where(c => s.TypeOf(s.Get(c)).IsLight).ToList();
        if (lamps.Count > 0) s.SetLight(lamps[rng.Next(lamps.Count)], LightSettings.Make(LightSettings.Palette[rng.Next(LightSettings.Palette.Length)], LightAnim.Pulse, LightSettings.Speeds[1], rng.Next(64)));
        string text = BlueprintLibrary.Text(s, "Round Trip");
        Structure back = Blueprint.Load(text, data.Catalogue, out List<string> errors);
        bool same = back != null && back.Count == s.Count && s.Blocks().All(b =>
            back.TryGet(b.pos, out Block o) && o.Type == b.block.Type && o.Shape == b.block.Shape && o.Rot == b.block.Rot && o.Flags == b.block.Flags
            && Dirs.All.All(d => Building.PaintOf(back, b.pos, d) == Building.PaintOf(s, b.pos, d))
            && Math.Abs(o.Hp - s.StatsOf(b.block).MaxHp) < 0.06f);
        bool lights = back != null && s.Blocks().All(b => back.RecordAt(b.pos).Light == s.RecordAt(b.pos).Light);
        Check(errors.Count == 0 && same && lights && back.Mode == s.Mode && back.GravityOn == s.GravityOn && back.Name == "Round Trip" && Blueprint.Save(back) == text,
            $"{plan.Name} saved and read back exactly: {s.Count} blocks, their paint and lights, its mode; every block whole; saved again, the same text {string.Join("; ", errors.Take(3))}");
    }

    /// <summary>Is there an empty box of this size (m) in the structure, floored, with a roof somewhere over all of it, and open to the outside at one end along its length?</summary>
    static bool Hangar(Structure s, Vector3 need, out string shut)
    {
        string why = "no empty box that size with a floor and a roof";
        int best = -1;
        float cell = s.Grid.CellSize;
        int w = (int)MathF.Ceiling(need.X / cell), h = (int)MathF.Ceiling(need.Y / cell), l = (int)MathF.Ceiling(need.Z / cell);
        var (min, max) = s.Bounds();
        bool Roofed(Int3 c) { for (; c.Y <= max.Y; c += new Int3(0, 1, 0)) if (s.Has(c)) return true; return false; }
        for (int x = min.X; x + w - 1 <= max.X; x++)
            for (int y = min.Y + 1; y + h - 1 <= max.Y; y++)
                for (int z = min.Z; z + l - 1 <= max.Z; z++)
                {
                    bool fits = true;
                    int good = 0;
                    for (int i = 0; i < w && fits; i++)
                        for (int k = 0; k < l && fits; k++, good++)
                        {
                            Int3 c = new(x + i, y - 1, z + k);
                            fits = s.Has(c) && Roofed(c + new Int3(0, h + 1, 0));
                            for (int j = 0; j < h && fits; j++) fits = !s.TryGetBlock(c = new Int3(x + i, y + j, z + k), out _, out _);
                            if (!fits && good > best) { best = good; why = $"the nearest box ({x}, {y}, {z}) breaks at {c}: {(s.TryGetBlock(c, out Int3 at, out Block b) ? $"{s.TypeOf(b).Id} at {at}" : "nothing")}"; }
                        }
                    if (!fits) continue;
                    // Open behind it or ahead of it: nothing between that end and the outside.
                    bool Open(int from, int step)
                    {
                        for (int i = 0; i < w; i++)
                            for (int j = 0; j < h; j++)
                                for (int k = from; k >= min.Z && k <= max.Z; k += step)
                                    if (s.TryGetBlock(new Int3(x + i, y + j, k), out Int3 at, out Block b)) { why = $"shut {(step > 0 ? "behind" : "ahead")} by {s.TypeOf(b).Id} at {at}"; return false; }
                        return true;
                    }
                    if (Open(z + l, 1) || Open(z - 1, -1)) { shut = null; return true; }
                }
        shut = why;
        return false;
    }

    // ---- In the world ----------------------------------------------------------------------------

    BlueprintsSection Tab => _game.Menu.Root.Blueprints;

    IEnumerable<int> Blueprints()
    {
        GD.Print("-- the BLUEPRINTS tab: the library, PLACE, SAVE --");
        string folder = ProjectSettings.GlobalizePath(TestFolder);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        bool inTime = Tab.Read;
        ulong began = PlanetSurface.FrameProbe.Cycles();
        BlueprintLibrary read = Tab.Library;
        double ms = (PlanetSurface.FrameProbe.Cycles() - began) / PlanetSurface.FrameProbe.CyclesPerMs;
        Check(inTime && ms < 5, $"the library is read by the time the tab is first opened, off the main thread, which it costs a few ms at most ({(inTime ? "" : "not read yet, ")}{ms:F1} ms of its own work, {read.Starters.Sum(e => e.Blocks)} blocks in {read.Starters.Count} starters)");
        read.UseFolder(TestFolder);
        _game.Mode = GameMode.Survival;
        foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        int count = Tab.Library.Starters.Count;
        Check(_game.Menu.Tab == MenuTab.Blueprints && Enumerable.Range(0, count).All(i => _game.Menu.RectOf($"bp:entry:{i}") != null)
              && _game.Menu.RectOf("bp:place") != null && _game.Menu.RectOf("bp:save") != null && _game.Menu.RectOf("core:blueprint") == null,
            $"the BLUEPRINTS tab lists all {count} starters, with PLACE and SAVE; blueprints are nowhere else");

        // Survival: the projector, once the devices are unlocked.
        LibraryEntry skiff = Tab.Library.Starters.First(e => e.File == _game.Zone.Data.Rules.Build.StarterBlueprint);
        foreach (int x in _drive.ClickWidget($"bp:entry:{Tab.Library.All.ToList().IndexOf(skiff)}")) yield return x;
        List<string> locked = Tab.Locked(skiff);
        if (locked.Count > 0)
        {
            foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
            Check(!_game.Builder.Projecting && _game.Menu.IsOpen, $"in Survival PLACE waits for the Skiff's locked devices ({string.Join(", ", locked)})");
        }
        _game.Progress.AllOpen = true; // a shortcut: the whole tree open, still in Survival
        foreach (int x in _drive.Wait(1)) yield return x;
        foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
        Check(_game.Builder.Projecting && _game.Builder.Plan == skiff.Plan && _game.Builder.Underway == null && !_game.Menu.IsOpen,
            "with them unlocked, Survival's PLACE starts the projector on the Skiff and closes the menu");
        _game.Builder.StopProjecting();
        foreach (int x in Counted()) yield return x;
        BuiltByHand();
        _game.Progress.AllOpen = false;

        // Creative: each starter set down whole, then powered and moved in its mode.
        _game.Mode = GameMode.Creative;
        var placed = new Dictionary<string, Vessel>();
        int n = 0;
        foreach (LibraryEntry e in Tab.Library.Starters.ToList())
        {
            Vessel v = null;
            string why = null;
            var probe = new PlanetSurface.FrameProbe(this);
            double worst = 0, before = 0;
            WholePlacement job = null;
            RoomReport given = null;
            for (int attempt = 0; attempt < 6 && v == null; attempt++, n++)
            {
                // Level ground as wide as it is, and you a few metres short of it, facing it: PLACE puts it just ahead.
                float radius = 0.5f * new Vector2(e.Size.X, e.Size.Z).Length();
                Vector3 spot = _play.FlatSpot(_game.Start, 140f + 70f * (n % 5), n * 1.3f, 0.5f + attempt * 0.5f, span: MathF.Max(14f, radius));
                float yaw = n * 0.9f;
                Vector3 ahead = new Basis(Vector3.Up, yaw) * Vector3.Forward;
                foreach (int x in StandAt(spot - ahead * (radius + 4f))) yield return x;
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                _game.Survivor.Yaw = yaw;
                _game.Survivor.Pitch = 0f;
                foreach (int x in _drive.Wait(30)) yield return x;
                foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
                foreach (int x in _drive.ClickWidget($"bp:entry:{Tab.Library.All.ToList().IndexOf(e)}")) yield return x;
                // The frames before, for comparison: the world's own work (streaming round a new spot) is in every frame.
                before = 0;
                for (int t = 0; t < 60; t++)
                {
                    yield return 0;
                    before = Math.Max(before, probe.LastMs);
                }
                worst = 0;
                foreach (int x in _drive.ClickWidget("bp:place"))
                {
                    yield return x;
                    worst = Math.Max(worst, probe.LastMs);
                }
                job = _game.Builder.Placing;
                for (int t = 0; t < 600 && job != null && !job.Done; t++)
                {
                    worst = Math.Max(worst, probe.LastMs);
                    yield return 0;
                }
                v = job?.Vessel;
                given = v?.Rooms; // (as it stands up: once its fields come on they are worked out afresh)
                for (int t = 0; t < 20; t++)
                {
                    yield return 0;
                    worst = Math.Max(worst, probe.LastMs);
                }
                if (v == null)
                {
                    why = Tab.Why;
                    GD.Print($"  ({e.Name} would not go down near {spot}: {_game.Builder.Verdict}; the tab says {why})");
                    foreach (int x in _play.CloseMenu()) yield return x;
                }
            }
            probe.Remove();
            if (!Check(v != null && v.Name == e.Name && v.Structure.Count == e.Plan.Count && !_game.Menu.IsOpen,
                    $"Creative's PLACE sets the {e.Name} down whole: {v?.Structure.Count} of {e.Plan.Count} blocks, the menu closed")) continue;
            placed[e.File] = v;
            // Its own work is what it answers for; a headless frame also carries the world's own (streaming, the wildlife, the collector).
            Check(job.WorstTickMs < 33.4,
                $"{e.Name}: placed within the frame budget: the spot found in {job.SiteMs:F0} ms over several ticks, the body built in {job.SpawnMs:F0} ms, plants and ground cleared in {job.GroundMs:F0} ms; the most it took of any tick {job.WorstTickMs:F0} ms (the worst whole frame round it {worst:F0} ms, before it {before:F0} ms)");
            int buried = Buried(v), plants = PlantsUnder(v);
            Check(buried == 0 && plants == 0, $"{e.Name}: nothing of it in the ground ({buried} blocks in, {(v.IsBase ? "a base: the ground under it cleared flush" : "standing on its lowest point")}), and no plant left under it ({job.Felled} felled)");
            foreach (int x in _drive.Wait(20)) yield return x;
            // (A chunk of collision a tick and one of its look a frame, its hull and cabins after them: a big ship's take as long as it has chunks.)
            for (int t = 0, most = 3 * v.Structure.Chunks.Count; t < most && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
            Check(v.Powered && v.StructureStats.Powered, $"{e.Name}: powers on ({v.StructureStats.PowerOut:F2} MW)");
            // (A world builds one chunk of collision a tick, the structure nearest a sleeper first: whose stand before it in the list and still wait.)
            var others = _game.Zone.Vessels.TakeWhile(o => o != v).Where(o => o.PendingShapes > 0).Select(o => $"{o.Name}'s {o.PendingShapes}").ToList();
            Check(v.PendingShapes == 0 && v.View.Waiting == 0,
                $"{e.Name}: its collision and look all built ({v.PendingShapes} and {v.View.Waiting} chunks to come{(others.Count > 0 ? $", behind {string.Join(", ", others)}" : "")})");
            // What a worker made ready of it before it stood is of the blocks it stands with: the design's own, its fields not on yet.
            RoomReport now = GalHack.Structures.Rooms.Detect(e.Plan);
            Check(given.Rooms.Count == now.Rooms.Count && given.Sealed.Sum(r => r.Cells.Count) == now.Sealed.Sum(r => r.Cells.Count),
                $"{e.Name}: the rooms it was given as it stood up are those its blocks make ({given.Rooms.Count} of {now.Rooms.Count}, {given.Sealed.Sum(r => r.Cells.Count)} of {now.Sealed.Sum(r => r.Cells.Count)} cells sealed)");
            foreach (int x in Moves(e, v)) yield return x;
        }

        // SAVE: sitting in the Skiff placed above, typed a new name, kept under Yours, read back the same.
        if (placed.TryGetValue(skiff.File, out Vessel own))
        {
            _game.Survivor.Sit(own);
            foreach (int x in _drive.Wait(10)) yield return x;
            foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
            Check(Tab.SaveTarget() == own, $"SAVE's target is the structure you sit in ({Tab.SaveTarget()?.Name})");
            foreach (int x in _drive.ClickWidget("bp:save")) yield return x;
            Check(Tab.Saving && ItemViews.Focused == BlueprintsSection.NameBox && ItemViews.Get(BlueprintsSection.NameBox).Text == own.Name,
                "SAVE asks for a name, the structure's own in the box");
            string name = $"Test Skiff {Rolls.Of(nameof(Blueprints)).Next(100, 999)}";
            _game.Controls.Backspaces = 40;
            _game.Controls.Type(name);
            foreach (int x in _drive.Wait(2)) yield return x;
            foreach (int x in _drive.ClickWidget("bp:save-confirm")) yield return x;
            LibraryEntry saved = Tab.Library.Yours.FirstOrDefault(y => y.Name == name);
            Check(!Tab.Saving && saved != null && File.Exists(saved.File) && Tab.Selected == saved && _game.Menu.RectOf($"bp:entry:{Tab.Library.All.ToList().IndexOf(saved)}") != null,
                $"saved as \"{name}\" in {TestFolder}, listed under Yours and selected");
            bool same = saved != null && saved.Plan.Count == own.Structure.Count && own.Structure.Blocks().All(b =>
                saved.Plan.TryGet(b.pos, out Block o) && o.Type == b.block.Type && o.Shape == b.block.Shape && o.Rot == b.block.Rot);
            Check(same && saved.Plan.Mode == own.Structure.Mode, "and it reads back as the structure it was saved from");
            foreach (int x in _play.CloseMenu()) yield return x;
            _game.Survivor.StandUp();
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        _game.Mode = GameMode.Survival;
    }

    /// <summary>Plants still standing with their roots under a structure's footprint.</summary>
    int PlantsUnder(Vessel v)
    {
        var (min, max) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        Vector3 lo = new Vector3(min.X, min.Y, min.Z) * cell - Vector3.One * cell * 0.5f, hi = new Vector3(max.X, max.Y, max.Z) * cell + Vector3.One * cell * 0.5f;
        Transform3D toLocal = v.DrawTransform.AffineInverse();
        Vector3 mid = v.ToWorld(((lo + hi) * 0.5f).ToNumerics());
        return _game.Zone.Streamer.FloraNear(mid, new Vector2(hi.X - lo.X, hi.Z - lo.Z).Length() * 0.5f)
            .Count(p => toLocal * p.Root is Vector3 at && at.X > lo.X && at.X < hi.X && at.Z > lo.Z && at.Z < hi.Z);
    }

    /// <summary>
    /// A vessel's blocks whose middle is in the ground (natural or dug), or the middle of their lowest face; a base's with a face of the ground in them, as it is drawn and solid, or in earth
    /// nothing holds off them. (The ground's cells with their middle on a base's own faces stay: a pillar out from a wall has earth at all four corners and none in it.)
    /// </summary>
    int Buried(Vessel v)
    {
        var store = _game.Zone.Planet.Terrain.Store;
        float cell = v.Structure.Grid.CellSize;
        var solid = v.Structure.Blocks().Where(b => v.Structure.IsSolid(b.Item2)).Select(b => (Cell: b.Item1, Mid: StructureBridge.CellCenter(v.Structure, b.Item1))).ToList();
        if (!v.IsBase) return solid.Count(b => InEarth(b.Mid) || InEarth(b.Mid - N.Vector3.UnitY * cell * 0.45f));
        var at = solid.Select(b => v.ToWorld(b.Mid)).ToList();
        var faces = new GroundFaces(_game.Zone, at.Aggregate((a, b) => a.Min(b)) - Vector3.One * cell, at.Aggregate((a, b) => a.Max(b)) + Vector3.One * cell);
        return solid.Where((b, i) => Faced(at[i]) || InEarth(b.Mid) && _game.Zone.Edits.Held(v.GroundKey(b.Cell)) == null).Count();

        bool InEarth(N.Vector3 mid) => store.SampleDensity(v.Body.WorldPoint(mid)) > 0.25f;
        bool Faced(Vector3 mid) => new[] { Vector2.Zero, new(0.4f, 0.4f), new(-0.4f, 0.4f), new(0.4f, -0.4f), new(-0.4f, -0.4f) }
            .Any(o => faces.At(mid.X + o.X * cell, mid.Z + o.Y * cell).Any(y => MathF.Abs(y - mid.Y) < 0.45f * cell));
    }

    /// <summary>Into its seat, and does it move as its mode says: Flight climbs on its thrusters, Hover runs along the ground on its plates.</summary>
    IEnumerable<int> Moves(LibraryEntry e, Vessel v)
    {
        if (v.IsBase || e.Plan.Mode == CoreMode.Base)
        {
            Check(v.IsBase && v.Machines.Count > 0 && v.StructureStats.StorageCapacity > 0, $"{e.Name}: anchored as a base, its constructor ({v.Machines.Values.First().Def.Tag}) and storage ready");
            yield break;
        }
        Check(_game.Survivor.Sit(v), $"{e.Name}: in its seat");
        foreach (int x in _drive.Wait(10)) yield return x;
        Vector3 from = v.Body.InParentPosition.ToGodot();
        float high = v.AboveGround;
        if (v.Structure.Mode == CoreMode.Hover)
        {
            _game.Controls.Hold(Key.W);
            foreach (int x in _drive.Wait(60)) yield return x;
            _game.Controls.Hold(Key.W, false);
            foreach (int x in _drive.Wait(15)) yield return x;
            Vector3 to = v.Body.InParentPosition.ToGodot();
            // And brakes, before getting out.
            _game.Controls.Hold(Key.S);
            foreach (int x in _drive.Wait(45)) yield return x;
            _game.Controls.Hold(Key.S, false);
            foreach (int x in _drive.Wait(30)) yield return x;
            float run = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            Check(v.Controller.Hover != null && run > 4f && v.AboveGround < 8f, $"{e.Name}: Hover Mode runs along the ground on its plates ({run:F0} m, {v.AboveGround:F1} m up; carries {v.Body.Carried:F0} kg, parked on {v.Body.DockedTo?.Label ?? "nothing"}, frozen {v.Controller.Frozen}, top {v.Stats?.TopSpeed:F0} m/s, {v.Stats?.Accel(ShipHandling.Handling.Direction.Forward):F1} m/s² ahead, grounded {v.Controller.Hover?.Grounded}, slope refused {v.Controller.Hover?.SlopeRefused})");
        }
        else
        {
            _game.Controls.Hold(Key.Space);
            for (int t = 0; t < 60 * 6 && v.AboveGround < high + 6f; t++) yield return 0;
            _game.Controls.Hold(Key.Space, false);
            Check(v.AboveGround > high + 4f && !v.Controller.Frozen, $"{e.Name}: Flight Mode lifts it off on its thrusters ({high:F1} m up, then {v.AboveGround:F1} m)");
            // And down again before getting out.
            _game.Controls.Hold(Key.Ctrl);
            for (int t = 0; t < 60 * 10 && !v.Controller.Frozen && v.AboveGround > high + 0.6f; t++) yield return 0;
            _game.Controls.Hold(Key.Ctrl, false);
            foreach (int x in _drive.Wait(60)) yield return x;
        }
        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(10)) yield return x;
    }
}
