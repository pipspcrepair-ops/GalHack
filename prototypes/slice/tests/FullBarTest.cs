using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using GalHack.Physics.Engine;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;

namespace Slice.Tests;

/// <summary>
/// A craft with more functions than its bar has slots (T7.39; DESIGN.md, the toolbar in a command chair: "Its slots fill from the devices
/// the structure has, and the pilot can arrange them"): every one of them is reached and worked from the pilot's chair by the pilot's own
/// keys, the numbers and the one that turns the bar's page; the Core tab lists them all, and one dragged from the list onto the bar works
/// from there and stays there through a save and a load. BarTest's rig, which one page holds, then with a deck behind it that carries one
/// device of every kind the bar knows and every kind of gun and turret; or the blueprint given.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FullBarTest.tscn [-Extra '--plan=file.gbp'] [-Window -Extra '--shots=DIR']
/// </summary>
public partial class FullBarTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    static readonly string[] Aboard = { "shield-t1", "drill-t1", "mining-laser-t2", "turret-flak", "turret-pd", "turret-plasma", "turret-rocket", "turret-artillery", "gun-cannon", "gun-laser", "gun-rocket", "harvester-t1" }; // (the harvester last: it is longer than the room each has)

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World, FreePower = true };
        AddChild(game);
        var drive = new Driver(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        game.Zone.Wildlife.Frozen = true;
        Harness.Spare(game, "the subject is the bar, not the body");
        Vector3 site = new Playthrough(game).FlatSpot(game.Start, 40f, span: 30f);
        game.Survivor.PlaceOutside((site + new Vector3(8f, 2f, 6f)).ToNumerics()); // (beside it, where the ground is solid)
        string plan = Arg("plan");
        Vessel v = plan == null ? BarTest.Rig(game, site, 0f, out _) : Given(game, plan, site);
        Structure s = v.Structure;
        if (s.Core is Int3 core) s.SetCore(core, s.Get(core), GalHack.Claims.Claim.Sleepers); // (ours, or its chair is nobody's to take)
        foreach (int x in drive.Wait(30)) yield return x;
        if (plan == null) v.TakeChair(BarTest.Chair);
        if (!game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the command chair (ours {v.IsPlayers}, claim {s.Claim}, a wreck {v.IsWreck}, core {s.Core}, {s.BlockCount} blocks, a chair {v.Seat != null})");
        foreach (int x in drive.Wait(30)) yield return x;
        StructureBar bar = v.Bar;
        if (plan == null)
        {
            string[] before = bar.Arranged().Select(f => f?.Key).ToArray();
            int had = bar.Functions.Count;
            foreach (int x in drive.Tap(Key.Y)) yield return x;
            foreach (int x in drive.Wait(3)) yield return x;
            foreach (int x in drive.Tap(Key.Key1)) yield return x;
            foreach (int x in drive.Wait(3)) yield return x;
            Check(had <= StructureBar.Slots && bar.Pages == 1 && bar.Page == 0 && bar.Arranged().Length == StructureBar.Slots && bar.Arranged().Select(f => f?.Key).SequenceEqual(before) && !bar.IsOn(bar.Arranged()[0]),
                $"a craft whose functions fit one page has only that one: its page key turns to no other ({had} functions, {bar.Pages} page; after the key, number 1 works {before[0]})");
            foreach (int x in drive.Tap(Key.Key1)) yield return x;
            foreach (int x in Listed(game, drive, v, "core-short")) yield return x;
            Deck(game, v);
            foreach (int x in drive.Wait(30)) yield return x;
        }
        else
        {
            if (bar.Pages < 2) Fail($"SET-UP MISS: {plan} is a craft of one page ({bar.Functions.Count} functions): what a craft of more does can't be told by it");
        }
        var functions = bar.Functions.ToList();
        int whole = plan == null ? 2 * StructureBar.Slots : StructureBar.Slots;
        if (functions.Count <= whole) throw new InvalidOperationException($"SET-UP MISS: the craft brings only {functions.Count} functions, no more than {whole}");

        // Every number of every page pressed, and what each did told by what changed: a switch, a pick, a mode, a scan. (Pressed on till it is back as it was.)
        var worked = new Dictionary<string, string>();
        string State(BarSlot f) => f.Act == BarAct.Run ? (game.ScanWait > 0 ? "scanning" : "") : $"{bar.IsOn(f)} {bar.Mode(f)}";
        int pages = (functions.Count + StructureBar.Slots - 1) / StructureBar.Slots;
        for (int page = 0; page < pages; page++)
        {
            foreach (int x in Shot($"bar-page-{page + 1}")) yield return x;
            for (int slot = 0; slot < StructureBar.Slots; slot++)
                for (int press = 0; press < 3; press++)
                {
                    var before = functions.ToDictionary(f => f.Key, State);
                    foreach (int x in drive.Tap(Key.Key1 + slot)) yield return x;
                    foreach (int x in drive.Wait(3)) yield return x;
                    foreach (BarSlot f in functions.Where(f => State(f) != before[f.Key])) worked.TryAdd(f.Key, $"{page + 1}·{slot + 1}");
                }
            foreach (int x in drive.Tap(Key.Y)) yield return x;
            foreach (int x in drive.Wait(3)) yield return x;
        }
        GD.Print($"  (the craft brings {functions.Count} functions, {pages} pages of {StructureBar.Slots}; worked: {string.Join(", ", worked.Select(w => $"{w.Key} by {w.Value}"))})");
        var lost = functions.Where(f => !worked.ContainsKey(f.Key)).Select(f => f.Key).ToList();
        Check(lost.Count == 0, $"every function of a craft with more than the bar's {StructureBar.Slots} slots is reached and worked from the pilot's chair ({functions.Count} of them; {(lost.Count == 0 ? "all" : $"not {string.Join(", ", lost)}")})");
        Check(bar.Page == 0, $"past the last page its key comes round to the first (page {bar.Page + 1} of {bar.Pages})");

        // A gun picked, and the page turned away from it: it is still on the trigger, and its page is marked so.
        if (bar.Functions.FirstOrDefault(f => f.Key == "guns.gun-gatling") is { } gatling)
        {
            int at = Array.FindIndex(bar.Arranged(), f => f?.Key == gatling.Key), on = at / StructureBar.Slots;
            v.Storage.Add("belt-12mm", 4);
            while (bar.Page != on) foreach (int x in drive.Tap(Key.Y).Concat(drive.Wait(3))) yield return x;
            bar.Picked.Clear();
            bool bare = !bar.PickedOn(on);
            foreach (int x in drive.Tap(Key.Key1 + at % StructureBar.Slots)) yield return x;
            foreach (int x in drive.Tap(Key.Y)) yield return x;
            foreach (int x in drive.Wait(3)) yield return x;
            int away = bar.Page, fired = game.Arms.MountedFired;
            bool marked = bar.PickedOn(on) && !bar.PickedOn(away);
            foreach (int x in Shot("bar-picked-elsewhere")) yield return x;
            game.Controls.PrimaryPressed = true;
            for (int i = 0; i < 90; i++) { game.Controls.Primary = true; yield return 0; }
            game.Controls.Primary = false;
            foreach (int x in drive.Wait(20)) yield return x;
            Check(away != on && bare && marked && game.Arms.MountedFired > fired,
                $"a gun picked on a page turned away from still fires with the trigger, and that page is marked ({gatling.Key} on page {on + 1}, page {away + 1} shown, marked {marked}: {game.Arms.MountedFired - fired} shots)");
            bar.Picked.Clear();
            while (bar.Page != 0) foreach (int x in drive.Tap(Key.Y).Concat(drive.Wait(3))) yield return x;
        }
        else Fail("SET-UP MISS: no gatling on the craft's bar to pick and turn away from");

        // The Core tab: every function in its list, and one of the last page dragged onto the first slot of the first.
        foreach (int x in Listed(game, drive, v, "core-long")) yield return x;
        BarSlot far = bar.Arranged().Last(f => f != null && f.Act != BarAct.Run), near = bar.Arranged()[0];
        int from = Array.FindIndex(bar.Arranged(), f => f?.Key == far.Key);
        foreach (int x in Play(game).OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        foreach (int x in Shot("core-list")) yield return x;
        var unlisted = functions.Where(f => game.Menu.RectOf($"core:function:{f.Key}") == null).Select(f => f.Key).ToList();
        Check(unlisted.Count == 0, $"the Core tab lists every function of it ({functions.Count}; {(unlisted.Count == 0 ? "all" : $"not {string.Join(", ", unlisted)}")})");
        if (unlisted.Count > 0) yield break;
        foreach (int x in drive.DragWidget($"core:function:{far.Key}", "core:bar:0")) yield return x;
        foreach (int x in drive.Wait(3)) yield return x;
        foreach (int x in Shot("core-dragged")) yield return x;
        foreach (int x in Play(game).CloseMenu()) yield return x;
        string was = State(far);
        foreach (int x in drive.Tap(Key.Key1)) yield return x;
        foreach (int x in drive.Wait(3)) yield return x;
        string[] now = bar.Arranged().Select(f => f?.Key).ToArray();
        Check(now[0] == far.Key && now[from] == near.Key && State(far) != was && now.Count(k => k != null) == functions.Count,
            $"dragged from the list onto the bar, a function of the last page works from there, and what stood there takes its place ({far.Key} from {from / StructureBar.Slots + 1}·{from % StructureBar.Slots + 1} to 1·1: \"{was}\" to \"{State(far)}\"; {near.Key} now at {Array.IndexOf(now, near.Key) + 1}; {now.Count(k => k != null)} of {functions.Count} on it)");

        // Saved and loaded, and built from it: the same bar, every page.
        Structure back = Blueprint.Load(Slice.Construction.BlueprintLibrary.Text(s, "Full Bar"), s.Catalogue, out List<string> errors);
        string[] kept = null;
        if (back != null)
        {
            Vessel copy = Vessel.Spawn(game.Zone, TestRows.Ours(back), v.Body.InParentPosition + new System.Numerics.Vector3(0f, 120f, 0f), 0f, landed: true);
            kept = copy.Bar.Arranged().Select(f => f?.Key).ToArray();
        }
        Check(errors.Count == 0 && kept != null && kept.SequenceEqual(now), $"built from its saved blueprint it has the same bar, every page of it ({string.Join("; ", errors)}{string.Join(" ", kept ?? Array.Empty<string>())})");
    }

    static Playthrough Play(Game.Game game) => new(game);

    /// <summary>The Core tab's manufacturing, under the bar's list however long it is: how many recipes a page shows, and the room left for the orders under them.</summary>
    IEnumerable<int> Listed(Game.Game game, Driver drive, Vessel v, string shot)
    {
        if (v.Machines.Count == 0) throw new InvalidOperationException("SET-UP MISS: the craft has no constructor");
        foreach (int x in Play(game).OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        foreach (int x in Shot(shot)) yield return x;
        int rows = game.Menu.Root.WidgetIds.Count(id => id.StartsWith("order:core:") && id.EndsWith(":10"));
        float under = game.Menu.RectOf("core:down") is Rect2 down ? Gui.Height - down.End.Y : -1f;
        const float Orders = 8 + 32 + 4 * 26; // its heading and four orders
        Check(rows >= 4 && under >= Orders, $"under a bar of {(v.Bar.Pages == 1 ? "one page" : "more pages")} the Core tab's manufacturing shows four recipes or more, and four orders fit under them ({v.Bar.Functions.Count} functions, {rows} recipes, {under:F0} px under the list, {Orders:F0} wanted)");
        foreach (int x in Play(game).CloseMenu()) yield return x;
        foreach (int x in drive.Wait(3)) yield return x;
    }

    /// <summary>A craft of the blueprint given, set down at a place.</summary>
    static Vessel Given(Game.Game game, string file, Vector3 site)
    {
        Structure s = Blueprint.Load(FileAccess.GetFileAsString(file), game.Zone.Data.Catalogue, out var errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: {file} doesn't load: {string.Join("; ", errors)}");
        return Vessel.Spawn(game.Zone, TestRows.Ours(s), new System.Numerics.Vector3(site.X, site.Y + 2f - s.Bounds().min.Y * s.Grid.CellSize, site.Z), 0f, landed: true);
    }

    /// <summary>A deck behind the rig, one device of every kind it lacks standing on it.</summary>
    static void Deck(Game.Game game, Vessel v)
    {
        Structure s = v.Structure;
        Catalogue cat = s.Catalogue;
        for (int x = -3; x <= 3; x++)
            for (int z = 4; z < 7 + 7 * Aboard.Length; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int i = 0; i < Aboard.Length; i++)
        {
            // Whichever way up it mounts on a deck (a drill by its back, a turret by its foot).
            var ways = from rot in Enumerable.Range(0, 24) from y in Enumerable.Range(1, 6) select (Rot: rot, At: new Int3(0, y, 7 + 7 * i));
            if (!ways.Any(w => Building.Place(s, w.At, Building.Make(s, cat.Type(Aboard[i]), rot: w.Rot), GalHack.Claims.Claim.Sleepers) == PlaceError.None))
                throw new InvalidOperationException($"SET-UP MISS: no way to stand a {Aboard[i]} ({cat.Type(Aboard[i]).Size}) on the deck: {string.Join(", ", ways.Select(w => Building.Check(s, w.At, Building.Make(s, cat.Type(Aboard[i]), rot: w.Rot))).Distinct())}");
        }
        v.ApplyEdits();
    }

    /// <summary>The frame as the visor shows it, saved to the folder asked for (--shots=DIR, in a window).</summary>
    IEnumerable<int> Shot(string name)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        for (int i = 0; i < 20; i++) yield return 0;
        System.IO.Directory.CreateDirectory(dir);
        Error err = GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        if (err != Error.Ok) throw new InvalidOperationException($"SET-UP MISS: no picture saved to {dir}/{name}.png ({err})");
    }
}
