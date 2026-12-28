using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Ui;
using Slice.Vessels;
using SurvivalVitals.Model;
using Weather.Model;
using WeatherKind = Weather.Model.WeatherKind;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The UI round: hazards as symbols with a timer and no words, each by a sign of its own and never a
/// generic one, kept off every menu page's panels by a strip of the menu's header, a compass that starts
/// with only our structures (the bunker) and the place in view from its way out, the scanner's ping marking it for ten
/// seconds, every tech tab on one 1080p screen, and no two HUD labels on top of each other.
/// </summary>
public partial class BuildTest
{
    IEnumerable<int> UiRound()
    {
        GD.Print("-- the UI round --");
        foreach (int x in AlertChecks()) yield return x;
        AlertSignChecks();
        foreach (int x in ImpactChecks()) yield return x;
        foreach (int x in ScannerChecks()) yield return x;
        foreach (int x in HeldModelChecks()) yield return x;
        foreach (int x in MenuTextChecks()) yield return x;
        foreach (int x in EscapeRowChecks()) yield return x;
        HudBoxChecks();
        foreach (int x in HudCornerChecks()) yield return x;
        foreach (int x in TechFitChecks()) yield return x;
        foreach (int x in GalaxyNameChecks()) yield return x;
        foreach (int x in MachineScreenChecks()) yield return x;
        foreach (int x in MarkerChecks()) yield return x;
        foreach (int x in NoticeChecks()) yield return x;
        foreach (int x in WordChecks()) yield return x;
        Check(MenuRoot.Glass <= 0.6f && _game.Menu.Root.Gui.Backing < 1f && !_game.GetTree().Paused, $"the Tab menu is see-through (glass {MenuRoot.Glass:0.00}, backings {_game.Menu.Root.Gui.Backing:0.00}) and the world runs behind it");
    }

    /// <summary>
    /// The impact warning belongs to piloting: dropped from height on foot the suit raises its fall alert (its damage rules are
    /// unchanged) and the glass shows no IMPACT; in a cockpit it shows only for a vessel coming down fast, close to the ground.
    /// </summary>
    IEnumerable<int> ImpactChecks()
    {
        var s = _game.Survivor;
        Vector3 ground = _game.Zone.Grounds.NaturalAt(s.WorldFeet.X, s.WorldFeet.Z);
        s.PlaceOutside((ground + Vector3.Up * 40f).ToNumerics());
        bool alerted = false, shown = false;
        float fastest = 0f;
        for (int i = 0; i < 180 && s.WorldFeet.Y > ground.Y + 8f; i++)
        {
            yield return 0;
            alerted |= (_game.Suit.Last.Warnings & Alert.Fall) != 0;
            shown |= _game.Visor.ImpactWarning;
            fastest = MathF.Max(fastest, s.ImpactSpeed);
        }
        s.PlaceOutside((ground + Vector3.Up * 0.3f).ToNumerics()); // back down before it lands
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(alerted && !shown, $"on foot, falling at up to {fastest:F0} m/s the suit raises its fall alert (its damage rules stand) and the glass shows no IMPACT");
        Check(Visor.ImpactSoon(20f, 50f, 8f, out float seconds) && seconds < Visor.ImpactSeconds
              && !Visor.ImpactSoon(6f, 10f, 8f, out _) && !Visor.ImpactSoon(20f, 400f, 8f, out _) && !Visor.ImpactSoon(-5f, 10f, 8f, out _),
            $"a pilot's impact warning needs a vessel coming down faster than it can land (8 m/s) within {Visor.ImpactSeconds:F0} s of the ground: 20 m/s at 50 m is {seconds:F1} s away, slower, higher or rising is not");
    }

    /// <summary>The galaxy map: every star drawn, names off but for the picked star, a toggle for the near ones.</summary>
    IEnumerable<int> GalaxyNameChecks()
    {
        _game.Menu.OpenMap(MapLevel.Galaxy);
        foreach (int x in _drive.Wait(4)) yield return x;
        MapLevels levels = _game.Menu.Root.Map.Levels;
        bool before = levels.LabelNear;
        foreach (int x in _drive.ClickWidget("map:names-near")) yield return x;
        Check(!before && levels.LabelNear, "the galaxy map's names start off (the picked star keeps its own), and NEAR NAMES turns the near ones on");
        foreach (int x in _drive.ClickWidget("map:names-near")) yield return x;
        _game.Menu.Close();
    }

    /// <summary>Every tech tab, every deco set: each node a tile inside the screen, none on another, none scrolled away, and tall enough to read at 1080p.</summary>
    IEnumerable<int> TechFitChecks()
    {
        TechSection tech = _game.Menu.Root.Tech;
        _game.Menu.Open(MenuTab.Tech);
        var screen = new Rect2(0, 0, Gui.Width, Gui.Height);
        const float Px = 1080f / Gui.Height; // design units to 1080p pixels
        foreach (string tab in Slice.Items.Progress.Tabs)
        {
            tech.Tab = tab;
            tech.Group = null;
            foreach (int x in _drive.Wait(3)) yield return x;
            var groups = _game.Progress.Nodes.Where(n => n.Tab == tab && n.Group != null).Select(n => n.Group).Distinct().ToList();
            foreach (string grp in groups.Count == 0 ? new string[] { null } : groups.ToArray())
            {
                if (grp != null) { tech.Group = grp; foreach (int x in _drive.Wait(3)) yield return x; }
                var want = _game.Progress.Nodes.Where(n => n.Tab == tab && (n.Group == null || n.Group == grp)).Select(n => n.Id).ToList();
                var tiles = tech.Placed;
                var missing = want.Where(id => !tiles.ContainsKey(id)).ToList();
                var outside = tiles.Where(kv => !screen.Encloses(kv.Value) || !tech.GridArea.Encloses(kv.Value)).Select(kv => kv.Key).ToList();
                var list = tiles.ToList();
                int overlaps = 0;
                for (int i = 0; i < list.Count; i++)
                    for (int k = i + 1; k < list.Count; k++)
                        if (list[i].Value.Intersects(list[k].Value)) overlaps++;
                float minH = tiles.Count == 0 ? 0 : tiles.Values.Min(r => r.Size.Y), minW = tiles.Count == 0 ? 0 : tiles.Values.Min(r => r.Size.X);
                string name = grp == null ? tab : $"{tab}, deco set {grp}";
                if (grp == null || grp == groups[0] || missing.Count + outside.Count + overlaps > 0 || minH < TechSection.MinTileH)
                    Check(missing.Count == 0 && outside.Count == 0 && overlaps == 0 && minH >= TechSection.MinTileH,
                        $"tech {name}: all {want.Count} nodes on one 1080p screen, tiles {minW * Px:F0} x {minH * Px:F0} px or larger, none overlapping{(missing.Count + outside.Count + overlaps == 0 ? "" : $": missing {missing.Count}, outside {outside.Count}, overlaps {overlaps}")}");
            }
        }
        var lay = new TechLayout(_game.Progress.Nodes.Where(n => n.Tab == "structures"), lanes: true);
        var lanes = lay.Lanes.Select(l => l.Name).ToList();
        int hover = lanes.IndexOf("HOVER");
        Check(lanes.Count == TechLayout.StructureLanes.Length && hover >= 0 && hover + 1 < lanes.Count && lanes[hover + 1] == "FLIGHT"
            && lay.ById["hover-t1"].Lane == "HOVER" && lay.ById["thruster-t1"].Lane == "FLIGHT",
            $"the Structures tab has a lane per device family, hover and flight side by side: {string.Join(", ", lanes)}");
        // A tier sits right of the one below on its row; any other child one column right of its parent.
        static (string Family, int Tier) TierOf(string id) => System.Text.RegularExpressions.Regex.Match(id, @"^(.+)-t(\d+)$") is { Success: true } m ? (m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : (id, 0);
        var askew = lay.Cells.Where(c => c.Parent?.Lane == c.Lane && (c.Col != c.Parent.Col + 1
            || TierOf(c.Node.Id) is var (f, t) && t > 1 && TierOf(c.Parent.Node.Id) == (f, t - 1) && c.Row != c.Parent.Row)).Select(c => c.Node.Id).ToList();
        // Its page has every name whole on its own tile, at the size the tiles are laid out for: none cut, none shrunk to fit.
        tech.Tab = "structures";
        Gui.Measure = true;
        foreach (int x in _drive.Wait(3)) yield return x;
        var written = _game.Menu.Root.Gui.Texts;
        var cut = lay.Cells.Where(c => !tech.Placed.TryGetValue(c.Node.Id, out Rect2 tile) || !written.Any(t => t.Text == c.Node.Name && !t.Overflow && t.Box.Size.Y >= TechSection.NameSize && tile.Encloses(t.Box)))
            .Select(c => c.Node.Name).ToList();
        // (And every family's name at the one size.)
        cut.AddRange(lay.Lanes.Select(l => l.Name).Where(n => !written.Any(t => t.Text == n && !t.Overflow && t.Box.Size.Y >= TechSection.FamilySize)));
        Gui.Measure = false;
        Check(lay.Cells.Count > 0 && cut.Count == 0, $"every name on the Structures tab whole on its own tile ({lay.Cells.Count} names{(cut.Count > 0 ? "; not " + string.Join(", ", cut) : "")})");
        Check(askew.Count == 0, $"each family's tiers read left to right in its lane{(askew.Count > 0 ? ": not " + string.Join(", ", askew) : "")}");
        _game.Menu.Close();
    }

    /// <summary>The visor's labels at 1080p and 1440p, measured from their boxes: none on another, none off the glass.</summary>
    void HudBoxChecks()
    {
        foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(2560, 1440) })
        {
            HudLayout l = HudLayout.Compute(size, 1f);
            string problem = l.Problem(size) ?? HudLayout.Compute(size, 1f, true).Problem(size);
            var cells = Alerts.RowCells(l.Alerts, l.Scale, Alerts.MostHazards);
            bool apart = cells.Select((c, i) => cells.Skip(i + 1).All(d => !c.Sign.Intersects(d.Sign) && !c.Timer.Intersects(d.Timer))).All(x => x);
            bool onLine = cells.All(c => c.Sign.End.Y < l.SleeperIcons.Position.Y && c.Sign.Position.X < l.Toolbar.Position.X && c.Sign.End.X <= l.Sleeper.End.X);
            Check(problem == null && cells.Count == Alerts.MostHazards && apart && onLine, $"HUD at {size.X}x{size.Y}: {l.Boxes.Count()} label boxes, none overlapping; room for {cells.Count} of {Alerts.MostHazards} alerts above the sleeper's gauges and icons at the far left, none on another{(problem == null ? "" : ": " + problem)}");
        }
    }

    /// <summary>
    /// The alerts' row (the visor's, which stays put over menus) against a menu panel on the page it is showing, at 1080p
    /// and 1440p: no line of text, widget or panel of the menu on it.
    /// </summary>
    static List<string> RowProblems(MenuPanel panel)
    {
        var problems = new List<string>();
        var design = new Vector2(Gui.Width, Gui.Height);
        foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(2560, 1440) })
        {
            float k = MathF.Min(size.X / design.X, size.Y / design.Y);
            Vector2 offset = (size - design * k) * 0.5f;
            Rect2 Px(Rect2 r) => new(offset + r.Position * k, r.Size * k);
            Rect2 box = HudLayout.Compute(size, 1f).MenuAlerts;
            string at = $"{size.X:0}x{size.Y:0}";
            foreach (var (text, rect, _) in panel.Gui.Texts)
                if (Px(rect).Grow(-1f).Intersects(box)) problems.Add($"{at}: \"{text}\" is on the alerts' row");
            foreach (var (id, rect) in panel.Gui.Rects)
                if (Px(rect).Intersects(box)) problems.Add($"{at}: widget {id} is on the alerts' row");
            foreach (Rect2 fill in panel.Gui.Fills)
                if (!Px(fill).Encloses(box) && Px(fill).Intersects(box)) problems.Add($"{at}: a panel {fill} is on the alerts' row");
        }
        return problems;
    }

    /// <summary>The escape menu's pages and its quit and new game questions: the alerts' row clear of every panel.</summary>
    IEnumerable<int> EscapeRowChecks()
    {
        Gui.Measure = true;
        EscapeMenu esc = _game.Escape;
        var pages = new List<(string name, Action set)> { ("the world", () => { esc.Root.Page = EscapePage.World; esc.Root.Confirming = false; }) };
        foreach (OptionsTab tab in Enum.GetValues<OptionsTab>())
            pages.Add(($"options: {tab}", () => { esc.Root.Page = EscapePage.Options; esc.Root.Options.Tab = tab; esc.Root.Confirming = false; }));
        pages.Add(("the quit question", () => { esc.Root.Page = EscapePage.World; esc.Root.Confirming = true; }));
        pages.Add(("the new game question", () => { esc.Root.Page = EscapePage.World; esc.Root.Asking = EscapeQuestion.NewGame; }));
        esc.Open();
        foreach (var (name, set) in pages)
        {
            set();
            foreach (int x in _drive.Wait(3)) yield return x;
            NoteLines($"escape menu, {name}", esc.Root);
            List<string> problems = RowProblems(esc.Root);
            problems.AddRange(SlotProblems(esc.Root));
            Check(problems.Count == 0 && esc.Root.Gui.Texts.Count > 0, $"the escape menu, {name}: the alerts' row is clear of every panel at 1080p and 1440p, and the notices' corner of its own text and widgets{(problems.Count == 0 ? "" : ": " + string.Join("; ", problems.Take(6)))}");
        }
        esc.Root.Confirming = false;
        esc.Root.Page = EscapePage.World;
        esc.Close();
        Gui.Measure = false;
        _game.Menu.Open(MenuTab.You);
        foreach (int x in _drive.Wait(2)) yield return x;
        Gui.Measure = true;
        _game.Menu.Root.Tab = MenuTab.Stats;
        foreach (int x in _drive.Wait(3)) yield return x;
        Gui.Measure = false;
        var title = _game.Menu.Root.Gui.Texts.FirstOrDefault(t => t.Text == "SUIT TERMINAL");
        float firstTab = _game.Menu.Root.Gui.Rects.Where(r => r.Key.StartsWith("tab:")).Select(r => r.Value.Position.X).DefaultIfEmpty(0f).Min();
        Check(title.Text != null && title.Box.End.X + 8f <= firstTab, $"the header's title ends ({title.Box.End.X:F0}) before the first tab ({firstTab:F0}) that now starts further left");
        _game.Menu.Close();
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    /// <summary>
    /// Every weather kind and every other kind of alert: it warns by a sign of its own (in the sign set, never the generic "!"),
    /// or it never warns. Clear skies, clouds and fog are no danger on foot and never do; an alert with no sign of its own is not shown.
    /// </summary>
    void AlertSignChecks()
    {
        var sim = _game.Zone.Weather.Sim;
        Vector3 feet = _game.Survivor.WorldFeet;
        var problems = new List<string>();
        int warns = 0, silent = 0;
        bool air = _game.Zone.HasAir; // (no air, no weather: there none of them may warn)
        foreach (WeatherKind kind in Enum.GetValues<WeatherKind>())
        {
            bool severe = _game.Zone.Data.Weather.State(kind).Severe;
            string sign = WeatherSim.SignOf(kind);
            // Where this weather can be itself: the region rules keep a dust storm off wet ground and a
            // tornado storm off broken land, so look from the nearest ground they allow it (the check is of
            // the warning, not the region rules).
            Vector3 at = feet;
            for (int k = 0; k < 600 && sim.LocalKind(kind, at) != kind; k++)
            {
                float a = k * 2.399f, r = 150f + k * 12f;
                at = feet + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
            }
            if (sim.LocalKind(kind, at) != kind)
            {
                GD.Print($"      ({kind}: no ground on this world within 7 km lets it be itself: a {sim.LocalKind(kind, feet)} here, warned as that)");
                at = feet;
            }
            bool possible = sim.LocalKind(kind, at) == kind;
            // Set round somebody standing there, a tick on from the last: a front's edge and a dust storm come to where they are, and
            // only who stands in the path of one is warned of it.
            sim.Step(1f, at);
            sim.Snap(kind);
            // (Ground can bear a dust storm and be too thin for one to form on: the warning is what is asked, so one is stood there.)
            if (kind == WeatherKind.DustStorm && possible && sim.DustStorms.Count == 0) sim.AddDustStorm(at, 1f);
            var list = new List<WarningEntry>();
            sim.GetWarnings(list, at);
            var own = list.Where(w => w.Kind == kind).ToList();
            if (!air)
            {
                if (list.Count > 0) problems.Add($"{kind} warns where there is no air ('{list[0].Sign ?? "none"}')");
                else silent++;
            }
            else if (severe && !possible) silent++;
            else if (severe)
            {
                if (!Alerts.Specific(sign)) problems.Add($"{kind} is severe but its sign '{sign ?? "none"}' is not a sign of its own");
                else if (own.Count != 1 || own[0].Sign != sign) problems.Add($"{kind} should raise one '{sign}' warning, raised {own.Count}");
                else warns++;
            }
            else if (own.Count > 0) problems.Add($"{kind} is no hazard but warns ('{own[0].Sign ?? "none"}')");
            else silent++;
            foreach (WarningEntry w in list)
                if (w.Level != WarningLevel.Advisory && !Alerts.Specific(w.Sign)) problems.Add($"{kind}: a warning with the sign '{w.Sign ?? "none"}'");
        }
        sim.Step(1f, feet);
        sim.Snap(WeatherKind.Clear);
        sim.ClearTornadoes();
        sim.ClearHazards();
        sim.ClearCells();
        Check(problems.Count == 0 && warns > 0 == air, $"every weather kind warns by a sign of its own or not at all: {warns} warn, {silent} never do{(air ? "" : " (a world with no air: none may)")}{(problems.Count == 0 ? "" : ": " + string.Join("; ", problems))}");
        Check(WeatherSim.SignOf(WeatherKind.Clear) == null && WeatherSim.SignOf(WeatherKind.Clouds) == null && WeatherSim.SignOf(WeatherKind.Fog) == null,
            "clear skies, clouds and fog name no sign: they cannot raise an alert");

        // The strikes, the funnel, lava and every attacker.
        var strikes = new List<WarningEntry>();
        sim.Strike(HazardKind.Lightning, feet + new Vector3(20f, 0f, 0f)); // hits are never warned: only the funnel is
        sim.Strike(HazardKind.Debris, feet + new Vector3(10f, 0f, 0f));
        sim.SpawnTornado(feet + new Vector3(0f, 0f, 220f), feet);
        sim.GetWarnings(strikes, feet);
        sim.ClearTornadoes();
        sim.ClearHazards();
        sim.ClearCells();
        var badStrike = strikes.Where(w => !Alerts.Specific(w.Sign)).Select(w => w.Sign ?? "none").ToList();
        Check(strikes.Count >= 1 && badStrike.Count == 0, $"a tornado warns by its own sign, and lightning and falling debris give no warning ({string.Join(", ", strikes.Select(w => w.Sign))}){(badStrike.Count == 0 ? "" : $", but {string.Join(", ", badStrike)} is not one")}");
        var badAttackers = _game.Zone.Wildlife.Fauna.Species.Where(s => !Alerts.Specific(Alerts.SignFor(s))).Select(s => s.CommonName).ToList();
        string[] others = { "storm", "lava", "husk_hazard", "hostile", "wildlife" };
        Check(badAttackers.Count == 0 && others.All(Alerts.Specific), $"every attacker of this world and the lightning strike and lava alerts have a sign of their own{(badAttackers.Count == 0 ? "" : $" (not {string.Join(", ", badAttackers)})")}");
        Check(!Alerts.Specific("hazard") && !Alerts.Specific(null) && !Alerts.Specific("no-such-sign"), "the generic hazard sign, no sign and a sign that is not there are not signs of their own");
        _game.Alerts.Attack("hazard", feet);
        _game.Alerts.Attack("no-such-sign", feet);
        Check(!_game.Alerts.Attacks.Any(), "and an alert asked for with one of those is skipped, not shown");
    }

    /// <summary>Every page of the Tab menu: no two lines of text on top of each other, and none cut short by its box.</summary>
    IEnumerable<int> MenuTextChecks()
    {
        Gui.Measure = true;
        var pages = new List<(string name, Action open)>
        {
            ("you: fabricator", () => { _game.Menu.Open(MenuTab.You); _game.Menu.Root.You.ShowBlocks = false; }),
            ("you: blocks", () => { _game.Menu.Open(MenuTab.You); _game.Menu.Root.You.ShowBlocks = true; }),
            ("stats", () => _game.Menu.Open(MenuTab.Stats)),
            ("core", () => _game.Menu.Open(MenuTab.Core)),
        };
        foreach (string tab in Slice.Items.Progress.Tabs) pages.Add(($"tech: {tab}", () => { _game.Menu.Open(MenuTab.Tech); _game.Menu.Root.Tech.Tab = tab; }));
        foreach (MapLevel level in Enum.GetValues<MapLevel>()) pages.Add(($"map: {level}", () => _game.Menu.OpenMap(level)));
        foreach (var entry in _game.Menu.Root.Blueprints.Library.Starters)
            pages.Add(($"blueprints: {entry.Name}", () => { _game.Menu.Open(MenuTab.Blueprints); _game.Menu.Root.Blueprints.Select(entry); }));
        // A vessel carrying everything the Core tab shows (lights and their styles, the pilot's bar, a fabricator), off on its
        // own ground: both pages of its settings column, which must end above the alerts' corner.
        Vector3 home = _game.Survivor.WorldFeet;
        Slice.Vessels.Vessel was = _game.Survivor.Aboard;
        System.Numerics.Vector3 wasAt = was?.Body.InParentToLocal(_game.Survivor.Body.WorldPosition) ?? default;
        Vector3 site = _play.FlatSpot(home, 150f, span: 14f);
        Slice.Vessels.Vessel full = BarTest.Rig(_game, site, 0f, out _);
        foreach (bool numbers in new[] { false, true })
            pages.Add(($"core: {full.Name}, {(numbers ? "numbers" : "settings")}", () =>
            {
                _game.Survivor.PlaceOutside((site + new Vector3(5f, 2f, 0f)).ToNumerics());
                _game.Menu.OpenCore(full);
                _game.Menu.Root.Core.Structure.ShowNumbers = numbers;
            }));
        foreach (var (name, open) in pages)
        {
            open();
            foreach (int x in _drive.Wait(3)) yield return x;
            NoteLines($"menu, {name}", _game.Menu.Root);
            List<string> problems = _game.Menu.Root.Gui.TextProblems();
            problems.AddRange(_game.Menu.Root.Gui.Texts.Where(t => t.Box.End.Y > Gui.Height).Select(t => $"\"{t.Text}\" is below the menu's bottom"));
            List<string> strip = RowProblems(_game.Menu.Root);
            strip.AddRange(SlotProblems(_game.Menu.Root));
            Check(problems.Count == 0 && strip.Count == 0 && _game.Menu.Root.Gui.Texts.Count > 0,
                $"the menu's {name} page: {_game.Menu.Root.Gui.Texts.Count} lines, none overlapping or cut short, and the alerts' row and the notices' corner clear of every panel at 1080p and 1440p{(problems.Count + strip.Count == 0 ? "" : ": " + string.Join("; ", problems.Concat(strip).Take(6)))}");
        }
        _game.Menu.Root.You.ShowBlocks = false;
        _game.Menu.Root.Core.Structure.ShowNumbers = false;
        _game.Menu.Close();
        Gui.Measure = false;
        if (was != null) _game.Survivor.PlaceAboard(was, wasAt);
        else _game.Survivor.PlaceOutside(home.ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>
    /// At the start, before any map mark or scan, only our structures are marked, the bunker among them (owner, 17 Nov: map marks, scans, and your structures and bag
    /// only; 16 Dec: the bunker is a core of ours like any other); the place in view from its way out is charted from the first moment, and where none is in view, none is.
    /// </summary>
    void CompassAtStart()
    {
        var marks = _game.Visor.Markers();
        var seen = _game.Bunker?.Poi;
        bool landmark = seen != null && _game.Bunker.Landmark != null;
        // Our structures are marked at their cores, under their own names (the bunker is one; the craft the sleeper is aboard is not marked on the HUD, a base is).
        var ours = _game.Zone.Vessels.Where(v => v.Structure.Claim.Ours && v.Structure.Core != null && (v != _game.Survivor.Aboard || v.IsBase)).ToList();
        bool AtCore(Visor.Marker m, Vessel v) => m.Tag == v.Name.ToUpperInvariant() && m.At.DistanceTo(v.ToWorld(StructureBridge.CellCenter(v.Structure, v.Structure.Core.Value))) < 0.05f;
        Check(ours.Contains(_game.Bunker.Ruin) && marks.Count == ours.Count && ours.All(v => marks.Count(m => AtCore(m, v)) == 1), $"at the start only our structures are marked, each at its core under its own name: no found place, no deposit ({string.Join(", ", marks.Select(m => $"{m.Kind} {m.Tag}"))}; the bunker is {_game.Bunker?.Ruin?.Name}, aboard {_game.Survivor.Aboard?.Name ?? "none"})");
        // Nothing promises a place in sight of the bunker (owner, 9 Dec: a start world is an ordinary world; real wilderness lies between
        // the settlement zones): the place in view is charted, or with none in view, none is (searched out from its way out, the nearest so far off).
        Vector3 exit = _game.Bunker.Outside;
        var nearest = _game.Zone.Planet.Pois.Where(p => p.Want == null && (p.Whole == null || p.Whole.Anchor == p))
            .Select(p => (p.Name, Off: Math.Sqrt(Math.Pow(p.Center.X - exit.X, 2) + Math.Pow(p.Center.Z - exit.Z, 2)))).OrderBy(p => p.Off).FirstOrDefault();
        int charted = _game.SleepersFaction.Charts.OfKind("place", _game.Worlds.WorldKeyOf(_game.Zone)).Count();
        Check(landmark ? _game.SleepersFaction.Charts.Has(_game.Worlds.WorldKeyOf(_game.Zone), _game.Spaceflight.StartPlaceKey ?? "") && charted == 1 : charted == 0 && _game.Spaceflight.StartPlaceKey == null,
            landmark ? $"the place in view from the bunker's way out is found from the first moment, on the map too, and it is the only place found ({charted})"
                     : $"with no place in view from the bunker's way out (the nearest is {nearest.Name ?? "none"} {nearest.Off:F0} m off), none is found from the first moment ({charted})");
    }

    /// <summary>The compass strip's items fade out at its ends: swept across each letter's edge, forward and back with jitter, opacity never jumps and nothing flips more than once per crossing.</summary>
    void CompassFadeSweep()
    {
        var rng = Rolls.Of(nameof(CompassFadeSweep));
        float maxJump = 0; int worstFlips = 0;
        foreach (int letter in new[] { 0, 90, 180, 270 })
            foreach (int dir in new[] { 1, -1 })
            {
                // Heading swept so the letter crosses the strip's end (off = +-60) and back out of it.
                float prev = -1; bool shown = false; int flips = 0;
                for (int i = -600; i <= 600; i++)
                {
                    float heading = letter - 60f - dir * i * 0.01f + (float)(rng.NextDouble() - 0.5) * 0.004f;
                    float off = Mathf.Wrap(letter - Mathf.PosMod(heading, 360f), -180f, 180f);
                    float a = Visor.CompassFade(off);
                    if (prev >= 0) maxJump = MathF.Max(maxJump, MathF.Abs(a - prev));
                    bool now = a > 0f;
                    if (prev >= 0 && now != shown) flips++;
                    shown = now; prev = a;
                }
                worstFlips = Math.Max(worstFlips, flips);
            }
        Check(maxJump <= 0.1f && worstFlips <= 1, $"compass items fade smoothly at the strip's ends: biggest opacity step {maxJump:F3}, most flips in a crossing {worstFlips}");
        Check(new[] { 0f, 90f, 180f, 270f, 359.9f }.Select(Visor.HeadingText).SequenceEqual(new[] { "000", "090", "180", "270", "359" }),
            "the heading reads right at 0, 90, 180, 270 and 359.9");
    }

    /// <summary>The handheld scanner: free in the suit fabricator; a click pings the ores far off onto the compass for ten seconds, fading, and nothing stays (places: PlaceScanTest).</summary>
    IEnumerable<int> ScannerChecks()
    {
        ItemDef scanner = Items.Item("scanner");
        Check(scanner.Recipe != null && scanner.Recipe.Inputs.Count == 0 && _game.Fabricator.Knows(scanner) && _game.Progress.ItemAllowed(scanner), "the handheld scanner is free in the suit fabricator from the start");
        foreach (int x in _play.OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in _play.Order("fab", "scanner", 1)) yield return x;
        foreach (int x in _play.WaitFor(() => Pack["scanner"] > 0, 15)) yield return x;
        foreach (int x in _play.ToToolbar("scanner", 8)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        foreach (int x in _play.Select(8)) yield return x;
        Check(Pack.Hand == HandKind.Scanner, "made, on the toolbar and in hand");
        int charted = _game.SleepersFaction.Charts.OfKind("deposit", _game.Worlds.WorldKeyOf(_game.Zone)).Count();
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        int pinged = _game.Visor.Markers().Count(m => m.Kind == "ping");
        double at = _game.Stats.Seconds;
        Check(pinged > 0 && _game.Pings.Count(p => p.Place == null) == pinged, $"a click pings {pinged} ores onto the compass ({string.Join(", ", _game.Pings.Select(p => p.Label ?? p.Place))})");
        foreach (int x in _play.WaitFor(() => _game.Stats.Seconds - at > 8.5, 12)) yield return x;
        var late = _game.Visor.Markers().Where(m => m.Kind == "ping").ToList();
        Check(late.Count == pinged && late.All(m => m.Alpha < 1f && m.Alpha > 0f), $"after 8.5 s they are still marked, fading (alpha {(late.Count > 0 ? late[0].Alpha : 0):F2})");
        foreach (int x in _play.WaitFor(() => _game.Stats.Seconds - at > 10.2, 5)) yield return x;
        Check(_game.Visor.Markers().All(m => m.Kind != "ping"), "after ten seconds the ore pings are gone");
        Check(_game.SleepersFaction.Charts.OfKind("deposit", _game.Worlds.WorldKeyOf(_game.Zone)).Count() == charted, "and nothing pinged stays charted: only going near a deposit marks it");
    }

    /// <summary>A tornado forming nearby: its sign on the left of the view with a timer, an arrow to it, and no sentence anywhere.</summary>
    IEnumerable<int> AlertChecks()
    {
        var sim = _game.Zone.Weather.Sim;
        string said = "";
        void Hear(string t, Color c) => said += t + "|";
        _game.Said += Hear;
        Vector3 site = _play.FlatSpot(_game.Survivor.WorldFeet, 30f, 0.6f, 0.4f, span: 14f);
        var (forecast, _) = CoreCraft.ForecastBase(_game.Zone, site); // warnings come only through a forecast block: stand in its area
        _game.Survivor.PlaceOutside((site + new Vector3(0f, 0.5f, 6f)).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 feet = _game.Survivor.WorldFeet;
        float angle = (float)Rolls.Of(nameof(AlertChecks)).NextDouble() * Mathf.Tau;
        sim.SpawnTornado(feet + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 220f, feet);
        foreach (int x in _drive.Wait(6)) yield return x;
        Alerts.Shown? t = _game.Alerts.Hazards.FirstOrDefault(h => h.Sign == "tornado");
        Check(t != null && t.Value.Seconds > 0 && t.Value.From != null && SignSet.Has("tornado"),
            $"a tornado forming raises its sign with a timer ({(t == null ? "none" : Alerts.Clock(t.Value.Seconds))}) and a bearing (forecast base powered {forecast.Powered}, {forecast.Power.FuelUnits:F0} fuel units; forecast reaches {_game.ForecastReaches}; signs {string.Join(", ", _game.Alerts.Hazards.Select(h => h.Sign))})");
        Check(said == "", $"and nothing is said about it{(said == "" ? "" : $": \"{said}\"")}");
        Check(typeof(Alerts.Shown).GetProperties().All(p => p.Name != "Text"), "an alert carries no text at all: a sign, a timer and a direction");
        Check(_game.Alerts.Layer > _game.Escape.Layer && _game.Alerts.Layer > _game.Menu.Layer && _game.Alerts.ProcessMode == Node.ProcessModeEnum.Always,
            "alerts draw over the Tab menu and the escape menu, and run while it is up");
        _game.Menu.Open(MenuTab.You);
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Alerts.Hazards.Any(h => h.Sign == "tornado"), "with the Tab menu open the tornado's sign is still up");
        _game.Menu.Close();
        sim.ClearTornadoes();
        sim.ClearHazards();
        sim.ClearCells();
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Alerts.Hazards.All(h => h.Sign != "tornado"), "and goes once the tornado has");
        _game.Said -= Hear;
    }
}
