using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using Slice.Player;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The ship weapons (T7.43 step 2, owner 12 Dec) in the game, on a fresh random world, through its own keys and mouse. An old
/// blueprint naming today's turret, gatling and rocket pod loads with them as the minigun turret, the gatling and the rocket launcher
/// (their "was"). A gunboat (an iron deck with a gatling, a cannon, a rocket launcher, a laser and a salvage laser along its front,
/// a minigun turret beside them, a chair, its power) is landed facing a wall of iron plates 20 m off: seated, the bar lists each gun
/// on a slot of its own, the salvage laser on MINING and the turret on TURRETS. Each gun picked and fired from its slot spends its own
/// ammo from core storage (the laser its power) and hits the wall; the gatling's barrels spin up while it fires, whirring, and coast
/// down once let go. The salvage laser in mine mode wears a plate in its reach, in repair mode mends it, its bill paid from core
/// storage. The turret is switched off and on from its slot (parked low, then up), and aims through its whole yaw and pitch, never
/// into its own structure.
///
/// Run: G:\GalHack-wt\blocks\tools\test.ps1 -Project prototypes/slice -Scene res://tests/WeaponsTest.tscn
/// (windowed with -Extra '--shots=DIR' it saves the gunboat, each gun firing, the salvage laser in each mode and the turret's sweep there.)
/// </summary>
public partial class WeaponsTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    string _shots;
    bool _alone; // (from when the world is up)
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        if (_shots != null) System.IO.Directory.CreateDirectory(_shots);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_alone) Harness.Alone(_game.Zone); // (its turret is live: it turned on a Husk 439 m off, held still but there)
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

    /// <summary>An old blueprint, written before the weapons were redone: a deck with today's turret, gatling and rocket pod on it.</summary>
    const string Old = @"schema galhack.blueprint
version 1
name ""Old gunboat""
grid 1m
block -4..4 0 -4..4 iron-plated
block -4 1 4 core
block -3 1 -3 turret
block 2 1 -4 gatling
block 3 1 -4 rocketpod
";

    /// <summary>The gunboat's chair, its guns' low corners (muzzle end at the deck's front edge) and its turret's.</summary>
    static readonly Int3 Chair = new(0, 1, 2), Turret = new(2, 1, -4), Salvage = new(1, 1, -4);
    static readonly (string Id, Int3 At)[] Guns = { ("gun-gatling", new(-4, 1, -4)), ("gun-cannon", new(-3, 1, -4)), ("gun-rocket", new(-2, 1, -4)), ("gun-laser", new(-1, 1, -4)) };

    /// <summary>The gunboat: an 11 x 10 iron deck, its five guns along its front, a minigun turret beside them, a chair, core, generator, lockers and a bank.</summary>
    static Structure Gunboat(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Gunboat", Mode = CoreMode.Flight };
        Block Make(string id) => Building.Make(s, cat.Type(id));
        for (int x = -5; x <= 5; x++)
            for (int z = -4; z <= 5; z++) s.Set(new Int3(x, 0, z), Make("iron-plated"));
        foreach (var (id, at) in Guns) s.Set(at, Make(id));
        s.Set(Salvage, Make("gun-salvage"));
        s.Set(Turret, Make("turret-minigun"));
        s.Set(Chair, Make("command-chair"));
        s.SetCore(new Int3(5, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(5, 1, 2), Make("generator-t1"));
        s.Set(new Int3(4, 1, 2), Make("container-t1"));
        s.Set(new Int3(3, 1, 2), Make("container-t1"));
        CoreCraft.Bank(s, cat, Enumerable.Range(3, 3).SelectMany(z => new[] { -5, -3, 2, 4 }.Select(x => new Int3(x, 1, z))));
        s.DirtyChunks.Clear();
        return s;
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"-- {_game.World} --");
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        _alone = true;
        Catalogue cat = _game.Zone.Data.Catalogue;

        // ---- An old blueprint -------------------------------------------------------------------------------
        Structure old = Blueprint.Load(Old, cat, out List<string> errors);
        string Was(int x, int y, int z) => old != null && old.TryGet(new Int3(x, y, z), out Block b) ? old.TypeOf(b).Id : "-";
        Check(errors.Count == 0 && Was(-3, 1, -3) == "turret-minigun" && Was(2, 1, -4) == "gun-gatling" && Was(3, 1, -4) == "gun-rocket"
              && _game.Zone.Data.Items.BlockItem("gun-gatling")?.Id == _game.Zone.Data.Items.Current("gatling"),
            $"an old blueprint's turret, gatling and rocket pod load as {Was(-3, 1, -3)}, {Was(2, 1, -4)} and {Was(3, 1, -4)} ({string.Join("; ", errors)})");

        // ---- The gunboat, seated --------------------------------------------------------------------------
        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 34f);
        float heading = BarTest.Clearest(_game, site, 20f);
        _game.Survivor.PlaceOutside((site + new Vector3(9f, 2f, 7f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(Gunboat(cat)), (site + Vector3.Up * 2f).ToNumerics(), heading, landed: true);
        v.Storage.Add("biofuel", 40);
        Vessel wall = BarTest.Wall(_game, site, heading, 20f);
        Structure s = v.Structure;
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        v.TakeChair(Chair);
        Check(_game.Survivor.Sit(v) && _game.Survivor.Seated == v, "seated in the gunboat's command chair");
        foreach (int x in _drive.Wait(20)) yield return x;
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        Check(Guns.All(g => keys.Contains($"guns.{g.Id}")) && keys.Contains("lasers") && keys.Contains("turrets") && !keys.Any(k => k?.StartsWith("guns.turret") == true),
            $"the bar has a slot for each gun, MINING for the salvage laser and TURRETS for the turret: {string.Join(" | ", keys.Select(k => k ?? "-"))}");
        int Slot(string key) => Array.IndexOf(keys, key);
        IEnumerable<int> Press(string key) => _drive.Tap(Key.Key1 + Slot(key));
        Vector3 ahead = (v.ToWorld(N.Vector3.Zero) - v.ToWorld(N.Vector3.UnitZ)).Normalized(), side = ahead.Cross(Vector3.Up).Normalized();
        if (_shots != null)
        {
            Vector3 middle = v.ToWorld(new N.Vector3(0f, 1f, -1f) * s.Grid.CellSize), eye = middle + ahead * 9f - side * 7f + Vector3.Up * 5f;
            _game.FixedCamera = new Transform3D(Basis.LookingAt(middle - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(30)) yield return x;
            Shot("gunboat.png");
        }

        // ---- Fixed guns, each from its own slot -----------------------------------------------------------
        foreach (var (id, n) in new[] { ("belt-12mm", 6), ("shells-40mm", 4), ("rocket", 12) }) v.Storage.Add(id, n);
        int onTarget = 0;
        void Dealt(GalHack.Arms.HitKind kind, object thing, float amount)
        {
            if (kind == GalHack.Arms.HitKind.Block && thing == wall) onTarget++;
        }
        _game.Arms.Dealt += Dealt;
        Int3 gatling = Guns[0].At;
        foreach (var (id, at) in Guns)
        {
            var def = _game.Zone.Data.Mounts.OfItem(id);
            string ammo = def.Ammo;
            int stock = ammo == "" ? 0 : v.Storage.Count(ammo), fired = _game.Arms.MountedFired, hits = onTarget;
            foreach (int x in Press($"guns.{id}")) yield return x;
            bool own = false, spunUp = false;
            float rise = 0f;
            var muzzle = v.Bar.Muzzles().FirstOrDefault();
            _game.Controls.PrimaryPressed = true;
            for (int t = 1; t <= 120; t++)
            {
                _game.Controls.Primary = true;
                yield return 0;
                foreach (ref readonly GalHack.Arms.Shot shot in _game.Arms.Pool.Shots.AsSpan())
                    if (shot.Live && shot.Def.Item == id) own = true;
                if (id == "gun-gatling" && rise == 0f && s.SpoolAt(gatling)?.Speed >= 0.999f) rise = t / 60f;
                if (_shots != null && t == (id == "gun-gatling" ? 70 : 8))
                {
                    Vector3 eye = muzzle - side * 10f + Vector3.Up * 3f + ahead * 4f;
                    _game.FixedCamera = new Transform3D(Basis.LookingAt(muzzle + ahead * 8f - eye, Vector3.Up), eye);
                }
                if (_shots != null && t == (id == "gun-gatling" ? 73 : 11)) Shot($"fire-{id}.png");
            }
            bool whirr = v.View.Whirring("weapon");
            spunUp = rise > 0.8f && rise < 1.3f;
            _game.Controls.Primary = false;
            foreach (int x in _drive.Wait(40)) yield return x;
            int shots = _game.Arms.MountedFired - fired, spent = ammo == "" ? 0 : stock - v.Storage.Count(ammo);
            Check(own && shots >= 1 && onTarget > hits && (ammo == "" ? true : spent > 0),
                $"{id} from its slot: {shots} rounds ({def.Damage} each, {def.Rpm} rpm) along its facing, {onTarget - hits} hits on the wall 20 m ahead, "
                + (ammo == "" ? "no ammo: it draws power" : $"{spent} {ammo} from core storage"));
            if (id != "gun-gatling")
            {
                foreach (int x in Press($"guns.{id}")) yield return x;
                continue;
            }
            // The gatling (Guns[0], always on the gunboat): its barrels spool.
            Check(spunUp && whirr, $"held, the gatling's barrels spin up in {rise:F2} s (1 s) and whirr ({whirr})");
            float coast = s.SpoolAt(gatling)?.Speed ?? -1f; // 40 ticks after letting go
            foreach (int x in _drive.Wait(80)) yield return x;
            Check(coast > 0f && coast < 1f && s.SpoolAt(gatling)?.Speed == 0f && !v.View.Whirring("weapon"),
                $"let go, they coast down ({coast:F2} after 0.67 s) to still within 1.5 s, and the whirr stops");
            foreach (int x in Press($"guns.{id}")) yield return x;
        }
        _game.Arms.Dealt -= Dealt;

        // ---- The salvage laser: mine mode wears a plate, repair mode mends it --------------------------------
        Vector3 lens = v.ToWorld(s.PointOf(Salvage, s.Get(Salvage), new N.Vector3(0f, 0f, -0.5f)) * s.Grid.CellSize);
        var plate = new Structure(cat) { Name = "Salvage plate" };
        for (int x = -1; x <= 1; x++)
            for (int y = 0; y <= 2; y++)
                for (int z = -1; z <= 0; z++) plate.Set(new Int3(x, y, z), Building.Make(plate, cat.Type("iron-plated"))); // two deep: one worn through, the next behind it
        plate.SetCore(new Int3(1, 2, -2), Building.Make(plate, cat.CoreType), Claim.Sleepers);
        plate.DirtyChunks.Clear();
        Vector3 foot = lens + ahead * 5f;
        foot.Y = lens.Y - 1f * s.Grid.CellSize;
        Vessel target = Vessel.SpawnBase(_game.Zone, plate, foot.ToNumerics(), heading);
        foreach (int x in _drive.Wait(5)) yield return x;
        Structure ts = target.Structure;
        float Hp() => ts.Blocks().Where(b => ts.TypeOf(b.block).IsArmor).Sum(b => b.block.Hp);
        string Light()
        {
            Block b = s.Get(Salvage);
            BlockType lt = s.LookOf(b);
            var lit = lt.Parts.Concat(lt.Detail).Where(p => (p.MainOnly || p.AltOnly) && p.Style == PartStyle.Glow && p.Shows(b)).ToList();
            return lit.Count == 0 ? "none" : lit.All(p => p.MainOnly) ? "mine" : lit.All(p => p.AltOnly) ? "repair" : "both";
        }
        float full = Hp(), harmed = v.Bar.Work.Harmed;
        foreach (int x in Press("lasers")) yield return x;
        Check(v.Bar.Mode(v.Bar.Functions.First(f => f.Key == "lasers")) == "mine" && !s.Get(Salvage).Alt && Light() == "mine", $"the salvage laser's slot picks it in mine mode, its violet light lit ({Light()})");
        bool beam = false;
        if (_shots != null)
        {
            Vector3 eye = lens - side * 5f + Vector3.Up * 2.5f + ahead * 1.5f;
            _game.FixedCamera = new Transform3D(Basis.LookingAt(lens + ahead * 3f - eye, Vector3.Up), eye);
        }
        for (int t = 0; t < 150 && !(t > 6 && Hp() < full); t++) // (till it has worn some: worn through, the mend has nothing to take)
        {
            _game.Controls.Primary = true;
            beam |= _game.Shots.BeamShowing;
            yield return 0;
            if (t == 4) Shot("salvage-mine.png");
        }
        _game.Controls.Primary = false;
        Check(beam && Hp() < full && v.Bar.Work.Harmed > harmed, $"held, its beam wears the plate ahead ({full:F0} to {Hp():F0} hp)");
        float max = ts.StatsOf(ts.Get(Int3.Zero)).MaxHp;
        foreach (var (p, _) in ts.Blocks().Where(b => ts.TypeOf(b.block).IsArmor).ToList()) target.Hits.Heal(p, max * 0.4f); // (worn to 40% for the mend)
        float worn = Hp();
        Bill bill = GalHack.Items.Bridge.BuildingBridge.MendedWith(_game.Zone.Data.Items, ts, Int3.Zero, ts.Get(Int3.Zero));
        foreach (var (item, n) in bill) v.Storage.Add(item, n * 9);
        Bill held = v.Storage.Contents;
        float mended = v.Bar.Work.Mended;
        foreach (int x in Press("lasers")) yield return x;
        Check(v.Bar.Mode(v.Bar.Functions.First(f => f.Key == "lasers")) == "repair" && s.Get(Salvage).Alt && Light() == "repair", $"again: repair mode, its green light lit ({Light()})");
        for (int t = 0; t < 150; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
            if (t == 4) Shot("salvage-repair.png");
        }
        _game.Controls.Primary = false;
        Check(Hp() > worn && v.Bar.Work.Mended > mended && !v.Storage.Contents.Equals(held), $"held, it mends the plate ({worn:F0} to {Hp():F0} hp), its bill paid from core storage");
        foreach (int x in Press("lasers")) yield return x;
        _game.FixedCamera = null;

        // ---- The turret: switched from its slot, aimed through its range, never into its own structure ----------
        Aiming aim = Aiming.Of(s.LookOf(s.Get(Turret))).Value;
        Check(!s.Get(Turret).Off && s.AimOf(Turret) == (0f, 0f), "the turret is on, level on its zero bearing");
        foreach (int x in Press("turrets")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(s.Get(Turret).Off && s.AimOf(Turret)?.Pitch == aim.Least, $"its slot switches it off: its barrels parked at {Mathf.RadToDeg(aim.Least):F0}°");
        foreach (int x in Press("turrets")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(!s.Get(Turret).Off && s.AimOf(Turret)?.Pitch == 0f, "and on again: up level");
        var arc = Arcs.Arc(s, Turret, s.Get(Turret));
        int refused = arc.Count(a => !s.Aim(Turret, a.Yaw, a.Pitch)), blocked = arc.Count(a => !a.Clear);
        Check(refused == blocked && arc.Any(a => a.Clear), $"it takes every aim of its arc clear of its own structure and refuses the {blocked} of {arc.Count} into it");
        // Its sweep: round its whole bearing, barrels low to high, its rotary spinning as it would fire (the gatling's ramp and whirr).
        s.SpinInput(Turret, true);
        foreach (int x in _drive.Wait(75)) yield return x;
        Vector3 pivot = v.ToWorld(s.PointOf(Turret, s.Get(Turret), aim.Pitch.Pivot) * s.Grid.CellSize);
        var frames = new List<Image>();
        Vector3 view = pivot + ahead * 3.5f + side * 3f + Vector3.Up * 2.2f;
        if (_shots != null) _game.FixedCamera = new Transform3D(Basis.LookingAt(pivot - view, Vector3.Up), view);
        float[] yaws = { 0f, 1.6f, 3.1f, 4.7f };
        for (int k = 0; k < yaws.Length; k++)
        {
            float pitch = aim.Least + (aim.Most - aim.Least) * k / (yaws.Length - 1);
            bool took = s.Aim(Turret, yaws[k], pitch);
            foreach (int x in _drive.Wait(6)) yield return x;
            Check(took || !Arcs.Clear(s, Turret, yaws[k], pitch), $"aimed at {Mathf.RadToDeg(yaws[k]):F0}°, {Mathf.RadToDeg(pitch):F0}° ({(took ? "taken" : "refused: into its own structure")})");
            if (_shots != null) frames.Add(GetViewport().GetTexture().GetImage());
        }
        Check(s.SpoolAt(Turret) is { Speed: 1f } && v.View.Whirring("turret"), $"held, the minigun's rotary spins up and whirrs as it swings ({s.SpoolAt(Turret)?.Speed:F2})");
        s.SpinInput(Turret, false);
        if (frames.Count > 0)
        {
            // The middle of each frame (the turret, without the visor round it), side by side.
            Vector2I whole = frames[0].GetSize(), size = whole / 2;
            var strip = Image.CreateEmpty(size.X * frames.Count, size.Y, false, Image.Format.Rgba8);
            for (int k = 0; k < frames.Count; k++)
            {
                frames[k].Convert(Image.Format.Rgba8);
                strip.BlitRect(frames[k], new Rect2I((whole - size) / 2, size), new Vector2I(k * size.X, 0));
            }
            Save(strip, "turret-sweep.png");
        }
        _game.FixedCamera = null;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    void Shot(string name)
    {
        if (_shots != null) Save(GetViewport().GetTexture().GetImage(), name);
    }

    void Save(Image image, string name)
    {
        string file = System.IO.Path.Combine(_shots, name);
        GD.Print(image.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }
}
