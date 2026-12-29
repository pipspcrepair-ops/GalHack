using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The structure's toolbar in a command chair (design: Visor HUD layout), on a fresh random world, through the game's
/// own keys and mouse. A landed vessel with two spotlights, two gatlings, a turret, a scanner, a portable fabricator,
/// an interior light and its core (gravity, life support): seated, the bar lists exactly those functions, equipment at
/// the left end and core systems at the right, and no doors, gear, force fields or shields. Each number switches the
/// real thing: the spotlights (not the light inside), the turrets, gravity, life support (the sealed air) and the
/// fabricators (a job waits where it stands and goes on). The scanner's slot scans; no shields slot without a shield. The gatlings' slot picked, the
/// trigger fires them: core storage's belts are spent, the shots leave the muzzles along the guns' facing at 600 m/s,
/// and they hit a wall ahead. Dragged on the Core tab, the arrangement is kept, survives a blueprint's save and load
/// (with the switches), and a structure built from it shows the same bar. Standing up brings back BAG.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/BarTest.tscn
/// </summary>
public partial class BarTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>The bar's default order on the rig: equipment from the left, core systems from the right.</summary>
    static readonly string[] Expected = { "spotlights", "guns.gun-gatling", "turrets", "gunner.turret-minigun", "scanner", null, "fabricators", "life-support", "gravity" };

    /// <summary>The rig's chair, the cells its guns, spotlights and fabricator stand on.</summary>
    public static readonly Int3 Chair = new(0, 1, -1), Fabricator = new(2, 1, 2), Light = new(-2, 1, 2), Turret = new(1, 1, -3);
    public static readonly Int3[] Guns = { new(-2, 1, -3), new(-1, 1, -3) }, Spots = { new(-1, 0, -4), new(1, 0, -4) };

    /// <summary>
    /// The test's vessel: a 7 x 7 iron floor, its core, generator and two containers at the back, a command chair facing
    /// ahead (-z), two spotlights and two gatlings on the floor's front edge, a turret and a scanner on its front corners,
    /// a portable fabricator and a light inside; landed near a site, heading north. With <paramref name="wall"/>,
    /// a target wall of iron plates eight deep on a base, that far ahead.
    /// </summary>
    public static Vessel Rig(Game.Game game, Vector3 site, float wall, out Vessel target)
    {
        float heading = Clearest(game, site, wall);
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Bar Skiff", Mode = CoreMode.Flight };
        Block Make(string id) => Building.Make(s, cat.Type(id));
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++) s.Set(new Int3(x, 0, z), Make("iron-plated"));
        s.Set(new Int3(-3, 1, 3), Building.Make(s, cat.CoreType));
        s.Set(new Int3(0, 1, 3), Make("capacitor-t1")); // (its gravity needs a bank: a core's own charge gives out too little)
        s.Set(new Int3(3, 1, 3), Make("generator-t1"));
        s.Set(new Int3(-3, 1, 1), Make("container-t1"));
        s.Set(new Int3(-3, 1, -2), Make("container-t1"));
        s.Set(new Int3(-3, 1, 0), Make("life-support-t1"));
        s.Set(Chair, Make("command-chair"));
        foreach (Int3 g in Guns) s.Set(g, Make("gun-gatling"));
        foreach (Int3 p in Spots) s.Set(p, Make("spotlight"));
        s.Set(Turret, Make("turret-minigun"));
        s.Set(new Int3(-3, 1, -3), Make("scanner-t1"));
        s.Set(Fabricator, Make("portable-fabricator"));
        s.Set(Light + new Int3(0, 0, 1), Make("iron-plated"));
        s.Set(Light, Make("light"));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.Spawn(game.Zone, TestRows.Ours(s), (site + Vector3.Up * 2f).ToNumerics(), heading, landed: true);
        v.Storage.Add("biofuel", 40); // its generator's fuel, in its containers
        target = wall > 0f ? Wall(game, site, heading, wall) : null;
        return v;
    }

    /// <summary>
    /// A target wall of iron plates eight deep on a base, <paramref name="wall"/> metres from a site along a heading, from under the
    /// ground at its foot to <paramref name="rise"/> m over the site's, wherever the ground between falls away.
    /// SETUP SHORTCUT (printed): whatever grows or lies between the site and it, as wide as it is, is felled: a crystal there took every shot
    /// meant for it. Read from the terrain's own scatter, so ground nobody is near is cleared the same.
    /// </summary>
    public static Vessel Wall(Game.Game game, Vector3 site, float heading, float wall, float rise = 6f)
    {
        Catalogue cat = game.Zone.Data.Catalogue;
        Vector3 at = site + Ahead(heading) * wall;
        float siteY = game.Zone.Grounds.Natural(site.X, site.Z), half = 6.5f * cat.Grid.CellSize;
        var between = game.Zone.Scatter.In(new Transform3D(new Basis(Vector3.Up, heading), site with { Y = siteY }), new Vector3(-half, -2f, -wall), new Vector3(half, rise, 0f));
        game.Zone.Uproot(between.Select(p => (p.Plant, p.Root)));
        if (between.Count > 0) GD.Print($"  (setup: {between.Count} trees and boulders between {site} and the wall {wall:F0} m from it felled)");
        at.Y = MathF.Min(game.Zone.Grounds.Natural(at.X, at.Z), siteY) - 2f;
        int top = (int)MathF.Ceiling((siteY + rise - at.Y) / cat.Grid.CellSize);
        var w = new Structure(cat) { Name = "Bar Target" };
        // Eight deep: a gatling's round takes an iron plated block (160 against 158), and the next goes on through the hole.
        for (int x = -6; x <= 6; x++)
            for (int y = 0; y <= top; y++)
                for (int z = 0; z < 8; z++) w.Set(new Int3(x, y, -z), Building.Make(w, cat.Type("iron-plated")));
        w.Set(new Int3(0, 0, 1), Building.Make(w, cat.CoreType));
        w.DirtyChunks.Clear();
        return Vessel.SpawnBase(game.Zone, w, at.ToNumerics(), heading);
    }

    /// <summary>Ahead along a heading, level.</summary>
    public static Vector3 Ahead(float heading) => GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(heading), -N.Vector3.UnitZ).ToGodot();

    /// <summary>Of sixteen headings from a site, the one whose ground rises least over the first <paramref name="reach"/> metres (the guns fire level, just above the ground).</summary>
    public static float Clearest(Game.Game game, Vector3 site, float reach)
    {
        float baseY = game.Zone.Grounds.Natural(site.X, site.Z), best = 0f, lowest = float.MaxValue;
        for (int k = 0; k < 16; k++)
        {
            float h = k * MathF.Tau / 16f, rise = float.MinValue;
            Vector3 ahead = Ahead(h);
            for (float d = 4f; d <= reach; d += 1f)
            {
                Vector3 p = site + ahead * d;
                rise = MathF.Max(rise, game.Zone.Grounds.Natural(p.X, p.Z) - baseY);
            }
            if (rise < lowest) (lowest, best) = (rise, h);
        }
        return best;
    }

    /// <summary>
    /// Of 32 headings from a site, the one along which a turret on a deck there (its gun 3.5 m up) has the clearest line to the chest of someone
    /// standing <paramref name="far"/> metres off, and how far that line clears the ground at its lowest (a rise between them takes every round); of
    /// those <paramref name="but"/> lets pass, if it is given (none: it clears by the least number there is).
    /// </summary>
    public static (float Heading, float Clears) Sighted(Game.Game game, Vector3 site, float far, Func<Vector3, bool> but = null)
    {
        float Ground(Vector3 at) => game.Zone.Grounds.Natural(at.X, at.Z);
        float best = 0f, most = float.MinValue;
        for (int k = 0; k < 32; k++)
        {
            float h = k * MathF.Tau / 32f, least = float.MaxValue;
            if (but != null && !but(Ahead(h))) continue;
            Vector3 to = site + Ahead(h) * far, from = site with { Y = Ground(site) + 3.5f };
            to.Y = Ground(to) + 1f;
            for (float d = 1f; d < far; d += 0.5f)
            {
                Vector3 p = from.Lerp(to, d / far);
                least = MathF.Min(least, p.Y - Ground(p));
            }
            if (least > most) (most, best) = (least, h);
        }
        return (best, most);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;

        foreach (var k in _game.Zone.Data.Rules.StructureBar.Kinds)
        {
            bool known = true;
            try { _ = Visor.IconOf(k); _ = StructureBar.ActOf(k); }
            catch (Exception) { known = false; }
            if (!known) Check(false, $"bar kind '{k.Id}' has an icon drawn by code and an act ({k.Icon}, {k.Act})");
        }
        Check(_game.Zone.Data.Rules.StructureBar.Kinds.All(k => k.Functions.All(f => f is not ("door" or "gear" or "field-emitter"))),
            "no doors, landing gear or force fields among the bar's kinds (owner: they stay off the bar)");

        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 34f);
        _game.Survivor.PlaceOutside((site + new Vector3(8f, 2f, 6f)).ToNumerics());
        Vessel v = Rig(_game, site, 20f, out Vessel target);
        Structure s = v.Structure;
        foreach (int x in _drive.Wait(30)) yield return x;
        v.TakeChair(Chair);
        Check(_game.Survivor.Sit(v) && _game.Survivor.Seated == v, "seated in the command chair");
        foreach (int x in _drive.Wait(20)) yield return x;

        // ---- What fills it ------------------------------------------------------------------------------
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        Check(keys.SequenceEqual(Expected), $"the bar lists exactly the rig's functions, equipment left and core systems right: {Show(keys)}");
        BarShown?[] shown = _game.Visor.BarSlots(v);
        Check(shown[1] is BarShown gun && gun.Label == "GATLING" && gun.Icon == HudIcon.Gun && shown[8] is BarShown grav && grav.Icon == HudIcon.Gravity && grav.Value == "ON",
            $"the visor shows each slot's label, icon and state ({string.Join(", ", shown.Select(b => b is BarShown x ? $"{x.Label} {x.Icon} {x.Value}" : "-"))})");
        Check(v.Bar.Functions.All(f => f.Kind.Id != "shields"), "no shields slot until the structure has a shield generator");

        int Slot(string key) => Array.IndexOf(keys, key);
        IEnumerable<int> Press(string key) => _drive.Tap(Key.Key1 + Slot(key));

        // ---- Toggles switch the real devices ------------------------------------------------------------
        bool SpotsLit() => Spots.All(p => !s.Get(p).Off);
        Check(SpotsLit() && !s.Get(Light).Off, "spotlights and the light inside are lit");
        foreach (int x in Press("spotlights")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(Spots.All(p => s.Get(p).Off) && !s.Get(Light).Off && _game.Visor.BarSlots(v)[Slot("spotlights")]?.Value == "OFF",
            "its number switches both spotlights off, and only them: the light inside stays lit");
        foreach (int x in Press("spotlights")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(SpotsLit(), "and on again");

        // A turret switched off parks its barrels at their lowest; on, they come up level.
        Aiming aim = Aiming.Of(s.LookOf(s.Get(Turret))).Value;
        string Barrels() => s.AimOf(Turret)?.Pitch == aim.Least ? "parked" : "run out";
        double use = v.StructureStats.PowerUse;
        Check(!s.Get(Turret).Off && Barrels() == "run out", "the turret is on, its barrels run out");
        foreach (int x in Press("turrets")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(s.Get(Turret).Off && Barrels() == "parked" && v.StructureStats.PowerUse < use && MountedNone(v),
            $"the turrets' number switches them off: barrels parked, {use - v.StructureStats.PowerUse:0.###} MW less drawn; they never fire from the trigger");
        foreach (int x in Press("turrets")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!s.Get(Turret).Off && Barrels() == "run out", "and on again, ready");

        foreach (int x in Press("gravity")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!s.GravityOn && v.Body.Core?.On == false, $"gravity off: the core's switch and its field ({v.Body.Core?.On})");
        foreach (int x in Press("gravity")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(s.GravityOn && v.Body.Core?.On == true, "gravity on again");

        Check(v.Powered && v.LifeSupportAir > 0 && v.LifeSupport, "life support runs on a powered structure with a unit");
        double airing = -s.Working().Select(w => s.TypeOf(w.block)).Where(t => t.IsLifeSupport).Sum(t => t.Power), drawn = v.Power.DrawMW;
        foreach (int x in Press("life-support")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!v.SystemOn(StructureBar.LifeSupport) && !v.LifeSupport && !_game.Suit.HoldsAir(v), "life support off: the structure's air is no longer kept");
        double without = v.Power.DrawMW;
        foreach (int x in Press("life-support")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(airing > 0 && Math.Abs(drawn - without - airing) < 1e-9 && Math.Abs(v.Power.DrawMW - drawn) < 1e-9,
            $"life support switched off draws nothing, and its units' power again once it is on ({airing:0.######} MW: {drawn:0.######}, {without:0.######} off, {v.Power.DrawMW:0.######} on again)");

        // The fabricator: a job under way waits where it stands while they are off, and goes on when they are on.
        Constructor fab = v.Machines.TryGetValue(Fabricator, out Constructor c) ? c : null;
        Check(fab != null, "the portable fabricator is the structure's constructor");
        if (fab != null)
        {
            fab.Lock = null;
            var item = _game.Zone.Data.Items.Items.FirstOrDefault(i => i.Recipe != null && fab.Knows(i) && i.Recipe.Seconds >= 3 && i.Recipe.Inputs.All(p => p.Item.Category == GalHack.Items.ItemCategory.Raw));
            if (item != null) foreach (var (input, n) in item.Recipe.Inputs) v.Storage.Add(input.Id, n * 4);
            OrderResult order = item == null ? default : fab.Order(item.Id, 2);
            Check(order.Ok, $"it takes an order for {item?.Name ?? "nothing it can make"} ({order.Message})");
            foreach (int x in play.WaitFor(() => fab.Current?.Progress > 0, 10)) yield return x;
            double making = -s.TypeOf(s.Get(Fabricator)).Power, busy = v.Power.DrawMW;
            foreach (int x in Press("fabricators")) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
            double held = fab.Current?.Progress ?? -1;
            foreach (int x in _drive.Wait(60)) yield return x;
            Check(held > 0 && fab.Current?.Progress == held && !v.SystemOn(StructureBar.Fabricators), $"fabricators off: the job waits where it stands ({held:F2})");
            Check(making > 0 && Math.Abs(busy - v.Power.DrawMW - making) < 1e-9,
                $"and a fabricator switched off with its job under way draws nothing ({making:0.######} MW: {busy:0.######}, {v.Power.DrawMW:0.######} off)");
            foreach (int x in Press("fabricators")) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            Check((fab.Current?.Progress ?? 99) > held || fab.Orders.Count == 0 || fab.Orders[0].RunsDone > 0, $"on again: it goes on ({fab.Current?.Progress:F2})");
        }

        // The scanner's slot runs the structure's scan at its scanner's range.
        double waitBefore = _game.ScanWait;
        foreach (int x in Press("scanner")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(waitBefore <= 0 && _game.ScanWait > 0 && _game.ScanRangeOf(v) > 0, $"the scanner's number runs a scan at its {_game.ScanRangeOf(v):F0} m ({_game.Pings.Count} places marked)");

        // ---- Firing ---------------------------------------------------------------------------------------
        const string Belt = "belt-12mm";
        v.Storage.Add(Belt, 6);
        int each = (int)Math.Ceiling(_game.Zone.Data.Mounts.OfItem("gun-gatling").Magazine / (double)_game.Zone.Data.Items.Item(Belt).Rounds);
        int belts = v.Storage.Count(Belt), fired = _game.Arms.MountedFired;
        int onTarget = 0, ground = _game.Arms.GroundHits, blocks = _game.Arms.BlockHits;
        var met = new List<string>();
        void Dealt(GalHack.Arms.HitKind kind, object thing, float amount)
        {
            if (kind == GalHack.Arms.HitKind.Block && thing == target) onTarget++;
            else if (met.Count < 4) met.Add($"{kind} {(thing as Vessel)?.Name ?? thing?.GetType().Name}");
        }
        _game.Arms.Dealt += Dealt;
        foreach (int x in _drive.Wait(1)) yield return x;
        _game.Controls.Primary = true;
        _game.Controls.PrimaryPressed = true;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Arms.MountedFired == fired, "with no gun picked, the trigger fires nothing");
        _game.Controls.Primary = false;
        foreach (int x in Press("guns.gun-gatling")) yield return x;
        Check(v.Bar.Picked.Contains("guns.gun-gatling") && _game.Visor.BarSlots(v)[Slot("guns.gun-gatling")]?.On == true, "the gatlings' number picks them");
        var muzzles = v.Bar.Muzzles().ToList();
        Vector3 ahead = v.ToWorld(N.Vector3.Zero) - v.ToWorld(new N.Vector3(0f, 0f, 1f));
        ahead = ahead.Normalized();
        _game.Controls.Primary = true;
        _game.Controls.PrimaryPressed = true;
        yield return 0;
        bool leftMuzzle = false;
        string where = "no shot seen";
        for (int t = 0; t < 4 && !leftMuzzle; t++)
        {
            _game.Controls.Primary = true;
            foreach (ref readonly Shot shot in _game.Arms.Pool.Shots.AsSpan())
            {
                if (!shot.Live || shot.Def.Item != "gun-gatling") continue;
                Vector3 p = shot.Pos.ToGodot(), vel = shot.Vel.ToGodot();
                foreach (Vector3 m in muzzles)
                {
                    Vector3 d = p - m;
                    float along = d.Dot(ahead), off = (d - ahead * along).Length();
                    where = $"{along:F1} m ahead of a muzzle, {off:F2} m off its line, {vel.Length():F0} m/s";
                    if (along >= 0f && along < 25f && off < 0.4f && Math.Abs(vel.Length() - 600f) < 15f && vel.Normalized().Dot(ahead) > 0.99f) { leftMuzzle = true; break; }
                }
                if (leftMuzzle) break;
            }
            yield return 0;
        }
        Check(leftMuzzle, $"the shots leave a gatling's muzzle along its facing at about 600 m/s ({where})");
        for (int t = 0; t < 70; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
        }
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait(20)) yield return x;
        _game.Arms.Dealt -= Dealt;
        int shots = _game.Arms.MountedFired - fired;
        Check(shots >= 8 && v.Storage.Count(Belt) == belts - 2 * each, $"a second's burst: {shots} rounds from the two gatlings, a magazine's belts ({each}) each from core storage ({belts} to {v.Storage.Count(Belt)})");
        Vector3 wallAt = target.ToWorld(new N.Vector3(0f, 3f, 0f));
        Check(onTarget >= shots / 2, $"and they hit the wall {target?.Name} 20 m ahead: {onTarget} of {shots} on its blocks"
            + $" (else {string.Join(", ", met)}; ground hits {_game.Arms.GroundHits - ground}, block hits {_game.Arms.BlockHits - blocks}; muzzle {muzzles[0]}, wall {wallAt}; from the muzzle ahead: {_game.Arms.Probe(muzzles[0], muzzles[0] + ahead * 40f)})");

        // ---- Arranging, saving and loading ----------------------------------------------------------------
        foreach (int x in play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in _drive.DragWidget($"core:bar:{Slot("spotlights")}", "core:bar:5")) yield return x;
        foreach (int x in play.CloseMenu()) yield return x;
        string[] moved = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        Check(moved[5] == "spotlights" && moved[0] == null && s.Bar != null && s.Bar[5] == "spotlights",
            $"dragged on the Core tab, the spotlights move to slot 6 and the arrangement is kept with the structure: {Show(moved)}");
        v.SwitchBlocks(t => t.IsTurret, false);
        v.SetSystem(StructureBar.Fabricators, false);
        string text = Slice.Construction.BlueprintLibrary.Text(s, "Bar Trip");
        Structure back = Blueprint.Load(text, s.Catalogue, out List<string> errors);
        Check(errors.Count == 0 && back != null && back.Bar.SequenceEqual(s.Bar) && back.SystemsOff.SetEquals(s.SystemsOff) && Blueprint.Save(back) == Blueprint.Save(Slice.Construction.BlueprintLibrary.Design(s, "Bar Trip")),
            $"the arrangement and the switches survive a blueprint's save and load ({string.Join("; ", errors)}; off: {string.Join(" ", back?.SystemsOff ?? new SortedSet<string>())})");
        if (back != null)
        {
            Vessel copy = Vessel.Spawn(_game.Zone, TestRows.Ours(back), (site + new Vector3(40f, 3f, 0f)).ToNumerics(), 0f, landed: true);
            foreach (int x in _drive.Wait(5)) yield return x;
            Check(copy.Bar.Arranged().Select(f => f?.Key).SequenceEqual(moved) && !copy.SystemOn(StructureBar.Fabricators) && copy.Structure.Get(Turret).Off, "a structure built from the blueprint shows the same bar and switches");
        }

        // ---- Standing up ---------------------------------------------------------------------------------
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(_game.Survivor.Seated == null && _game.Pack.Bar == Slice.Items.BarSource.Personal, "standing up brings back BAG");
    }

    /// <summary>No turret's slot is among the trigger's guns: a turret is switched, never fired from the chair (its aim is F33's).</summary>
    bool MountedNone(Vessel v) => !v.Bar.Arranged().Any(f => f?.Key?.StartsWith("guns.turret") == true);

    static string Show(string[] keys) => string.Join(" | ", keys.Select(k => k ?? "-"));
}
