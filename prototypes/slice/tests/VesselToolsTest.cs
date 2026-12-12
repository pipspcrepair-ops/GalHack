using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Items;
using Creature = Wildlife.Creature;
using Species = Wildlife.Species;
using RigKind = Wildlife.RigKind;
using PersonRole = Wildlife.PersonRole;
using Occupancy = Wildlife.Occupancy;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using TerrainDigging.Terrain;
using PlanetSurface.Terrain;
using N = System.Numerics;
using Int3 = GalHack.Structures.Int3;
using TInt3 = TerrainDigging.Terrain.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A vessel's working parts run from the chair bar (T4 device behaviour), on a fresh random world, through the game's own keys
/// and mouse. A hover rig (two drills and a mining laser hung through its deck pointing down, a harvester on its nose, its
/// bank of capacitors) is set down over the stoniest flat ground near the start: seated, the bar lists DRILL, LASER and
/// HARVEST at its left end. The drills' number picks them and the trigger held spins them up in a second, their whirr
/// sounds and they draw their power; what they bore out comes into core storage as stone or ore; let go, they spin down
/// in a second and a half and the whirr stops. The laser's number puts it in mine mode (violet light, a beam from its lens,
/// ground worn away), again in repair mode (green light): a damaged slab under it is mended, its bill paid from core
/// storage; again, off. Set beside a tree, its harvester chips the tree down into wood in core storage. A generated scout
/// fitted with each part lists them on its bar, and each spins, draws and works.
///
/// Run: G:\GalHack-wt\blocks\tools\test.ps1 -Project prototypes/slice -Scene res://tests/VesselToolsTest.tscn
/// (-Extra '--shots=DIR': windowed, it saves the drill, the laser in each mode and the harvester at work there.)
/// </summary>
public partial class VesselToolsTest : Node
{
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;
    string _shots;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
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

    /// <summary>The rig's chair, and the cells its drills, laser and harvester hang from (their footprints' low corners).</summary>
    static readonly Int3 Chair = new(0, 1, 0);
    static readonly Int3[] Drills = { new(-3, -1, -5), new(1, -1, -5) }, OneDrill = { Drills[1] }; // (one: a neighbour's bore never undermines a body under the other)
    static readonly Int3 Laser = new(0, -1, 3);

    /// <summary>The low corner of the part on the rig's nose facing ahead (a harvester, or a drill to compare): across its middle, just ahead of the deck.</summary>
    static Int3 Nose(Catalogue cat, string front)
    {
        Int3 size = Footprint.WorldSize(cat.Type(front), Facing(Dir.NegZ, Dir.PosY));
        return new Int3(-(size.X - 1) / 2, 0, -5 - size.Z);
    }

    /// <summary>A rotation turning a part's working face (-z) to <paramref name="face"/>.</summary>
    static int Facing(Dir face, Dir up)
    {
        for (int r = 0; r < 24; r++)
            if (Orientations.ToWorld(r, Dir.NegZ) == face && (face.Axis() == 1 || Orientations.ToWorld(r, Dir.PosY) == up)) return r;
        throw new InvalidOperationException($"no rotation faces {face}");
    }

    /// <summary>Sets a block with its footprint's low corner at <paramref name="low"/>; its anchor.</summary>
    static Int3 Hang(Structure s, string id, int rot, Int3 low)
    {
        BlockType t = s.Catalogue.Type(id);
        var (min, _) = Footprint.Box(t, rot);
        Int3 anchor = low - min;
        s.Set(anchor, Building.Make(s, t, null, rot));
        return anchor;
    }

    /// <summary>
    /// The rig: a 7 by 11 steel deck in Hover Mode, two drill T1s and a mining laser T2 hung through it pointing down (their
    /// working faces level with its hover plates' undersides, each capped over), a harvester T1 (or another part) on its nose facing ahead, a
    /// command chair, a container, a generator and a gyro on the deck, plates under it and a bank of capacitors that gives its
    /// full load.
    /// </summary>
    static Structure Rig(Catalogue cat, float gravity, string front = "harvester-t1", Int3[] drills = null)
    {
        var s = new Structure(cat) { Name = "Tool rig", Mode = CoreMode.Hover, GravityOn = true };
        Block steel = Building.Make(s, cat.Type("steel"));
        int down = Facing(Dir.NegY, Dir.PosZ), ahead = Facing(Dir.NegZ, Dir.PosY);
        var anchors = (drills ?? Drills).Select(d => Hang(s, "drill-t1", down, d)).Append(Hang(s, "mining-laser-t2", down, Laser)).ToList();
        for (int x = -3; x <= 3; x++)
            for (int z = -5; z <= 5; z++)
                if (!s.Has(new Int3(x, 0, z))) s.Set(new Int3(x, 0, z), steel);
        foreach (Int3 a in anchors)
        {
            Block b = s.Get(a);
            foreach (Int3 c in Footprint.Cells(a, s.TypeOf(b), b.Rot).Where(c => c.Y == 2)) s.Set(c + Int3.UnitY, steel); // the cap it hangs from
        }
        Hang(s, front, ahead, Nose(cat, front));
        s.SetCore(new Int3(-3, 1, 5), Building.Make(s, cat.CoreType), Claim.Sleepers);
        foreach (var (at, id) in new[] { (Chair, "command-chair"), (new Int3(-3, 1, 2), "container-t1"), (new Int3(3, 1, 4), "generator-t1"), (new Int3(-1, 1, 5), "gyro-t1") })
            if (Building.Place(s, at, Building.Make(s, cat.Type(id)), Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"the rig's {id} at {at}: {why}");
        CoreCraft.Plates(s, cat, gravity, -1);
        CoreCraft.Bank(s, cat, Enumerable.Range(-2, 8).SelectMany(z => new[] { 2, -2, 1, -1, 3, -3 }.Select(x => new Int3(x, 1, z))));
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>The rig set down with its origin over a point, heading so; seated, its bank full and fuel aboard.</summary>
    IEnumerable<int> SetDown(Structure s, Vector3 at, float heading, Action<Vessel> got)
    {
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), (at + Vector3.Up * 3f).ToNumerics(), heading, landed: true);
        v.Settle();
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        _game.Survivor.PlaceOutside((v.Body.Position + N.Vector3.UnitY * 4f).ToGodot().ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
        v.TakeChair(Chair);
        Check(_game.Survivor.Sit(v) && _game.Survivor.Seated == v, $"seated in {v.Name}'s command chair");
        foreach (int x in _drive.Wait(90)) yield return x; // up on its plates
        got(v);
    }

    /// <summary>Ahead along a heading, level.</summary>
    static Vector3 Ahead(float heading) => GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(heading), -N.Vector3.UnitZ).ToGodot();

    /// <summary>Is it stone under a point's ground, a cell or two down: rock or ore?</summary>
    bool Stony(Vector3 p)
    {
        float y = _game.Zone.Grounds.Natural(p.X, p.Z);
        var terrain = _game.Zone.Planet.Terrain;
        for (int k = 1; k <= 2; k++)
            if (terrain.Material(new TInt3((int)MathF.Floor(p.X), (int)MathF.Floor(y) - k, (int)MathF.Floor(p.Z))) is CellMaterial.Rock or CellMaterial.Ore or CellMaterial.DeepRock) return true;
        return false;
    }

    /// <summary>Flat ground near the start for the rig (12 m across within half a metre), the stoniest first: stone a cell or two down if any.</summary>
    Vector3 RigSpot()
    {
        Vector3 start = _game.Start, any = default;
        bool found = false;
        for (int i = 0; i < 400; i++)
        {
            float a = i * 0.7f, r = 30f + i * 1.2f;
            Vector3 p = _game.Zone.Grounds.NaturalAt(start.X + MathF.Cos(a) * r, start.Z + MathF.Sin(a) * r);
            if (p.Y < _game.Zone.Planet.Source.WaterLevel + 1f) continue;
            bool flat = Enumerable.Range(0, 8).Select(k => Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f) * 7f)
                .All(d => MathF.Abs(_game.Zone.Grounds.Natural(p.X + d.X, p.Z + d.Z) - p.Y) < 0.6f);
            if (!flat || _game.Zone.Places.PlaceAt(p) != null) continue;
            if (Stony(p)) return p;
            if (!found) (any, found) = (p, true);
        }
        return found ? any : _play.FlatSpot(start, 40f, span: 14f);
    }

    int Slot(Vessel v, string key) => Array.FindIndex(v.Bar.Arranged(), f => f?.Key == key);

    IEnumerable<int> Press(Vessel v, string key) => _drive.Tap(Key.Key1 + Slot(v, key));

    /// <summary>Holds the trigger for some ticks (the mouse's left button), calling <paramref name="each"/> every tick.</summary>
    IEnumerable<int> Hold(int ticks, Action each = null)
    {
        for (int t = 0; t < ticks; t++)
        {
            _game.Controls.Primary = true;
            each?.Invoke();
            yield return 0;
        }
        _game.Controls.Primary = false;
    }

    void Shot(string name)
    {
        if (_shots == null) return;
        string file = System.IO.Path.Combine(_shots, name);
        Image view = GetViewport().GetTexture().GetImage();
        GD.Print(view.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }

    /// <summary>The camera set to look on a point from a little way off and above, the way the rig faces (pictures only).</summary>
    IEnumerable<int> Frame(Vector3 on, Vector3 from)
    {
        if (_shots == null) yield break;
        _game.Survivor.StandUp();
        _game.Survivor.PlaceOutside(from.ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x; // (settled on their feet first)
        foreach (int x in _drive.LookAt(on, 20)) yield return x;
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        if (_shots != null) foreach (int x in Harness.Noon(_game.Zone)) yield return x;
        var rules = _game.Zone.Data.Rules;
        Catalogue cat = _game.Zone.Data.Catalogue;
        float g = _game.Zone.Physics.Zone.Strength;

        Check(rules.Working.Keys.All(id => cat.Types.Any(t => t?.Id == id)) && rules.Working.Count == 6,
            $"slice.json's working parts are blocks of the catalogue: {string.Join(", ", rules.Working.Keys)}");

        foreach (int x in Drill(cat, g)) yield return x;
        float blades = float.NaN, beam = float.NaN;
        foreach (int x in Harvest(cat, g, "harvester-t1", "harvesters", y => blades = y)) yield return x;
        if (!float.IsNaN(blades)) foreach (int x in Harvest(cat, g, "mining-laser-t2", "lasers", y => beam = y)) yield return x;
        if (!float.IsNaN(beam)) Check(beam < blades, $"a mining laser takes less of a tree than a harvester ({beam:P0} of what it is worth, against {blades:P0})");
        foreach (int x in Consume(cat, g)) yield return x;
        foreach (int x in Comms(cat)) yield return x;
        foreach (int x in Generated(cat, g)) yield return x;
        foreach (int x in Painted(cat)) yield return x;
        foreach (int x in BankFlight(cat, g)) yield return x;
    }

    // ---- Painted devices -------------------------------------------------------------------------------------------

    /// <summary>
    /// A generator, a fabricator, a harvester and a door painted through the per-face paint (a bold base, an accent, hazard stripes on
    /// their sides, stripes on top, a stencilled number on their fronts), each beside an unpainted one: the body takes the paint, the
    /// accent, dark, glowing and hollowed pieces keep their own colours: a picture, with --shots.
    /// </summary>
    IEnumerable<int> Painted(Catalogue cat)
    {
        if (_shots == null) yield break;
        GD.Print("-- painted devices --");
        string[] ids = { "generator-t2", "fabricator-t1", "harvester-t2", "door-plain-2x2x1" };
        var s = new Structure(cat) { Name = "Paint shop", Mode = CoreMode.Base };
        Paint baseCoat = Paint.Solid(0xc8362b);
        ushort hazard = s.Palette.Intern(baseCoat.WithPattern(Pattern.Hazard, 0xf2c12e)), stripes = s.Palette.Intern(baseCoat.WithPattern(Pattern.Stripes, 0xf2c12e)),
            number = s.Palette.Intern(baseCoat.WithStencil('7', 0xf2c12e)), plain = s.Palette.Intern(baseCoat);
        var paint = new FacePaint { NX = hazard, PX = hazard, PY = stripes, NZ = number, PZ = plain, NY = plain };
        int x0 = 0;
        foreach (string id in ids)
        {
            BlockType t = cat.Type(id);
            Int3 size = Footprint.WorldSize(t, Orientations.Identity);
            var (min, _) = Footprint.Box(t, Orientations.Identity);
            foreach (bool coat in new[] { true, false })
            {
                Int3 anchor = new Int3(x0, 1, 0) - min;
                Block b = Building.Make(s, t);
                if (coat) b.Paint = paint;
                s.Set(anchor, b);
                x0 += size.X + 1;
            }
            x0 += 1;
        }
        for (int x = -2; x <= x0 + 1; x++)
            for (int z = -21; z <= 4; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        int mid = x0 / 2;
        s.SetCore(new Int3(x0, 1, 3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = _play.FlatSpot(_game.Start, 50f, span: (x0 + 4) * 0.6f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Down * 0.2f).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 middle = v.ToWorld(new N.Vector3(x0 * 0.5f - 1f, 1f, 0.5f));
        foreach (int x in Frame(middle, v.ToWorld(new N.Vector3(mid - 2f, 1.8f, -20f)))) yield return x; // on the deck, ahead and to one side: fronts and sides
        Shot("painted-devices.png");
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- A capacitor-only vessel in flight (pictures) ---------------------------------------------------------------

    /// <summary>A generated scout with its generator taken out, flying on its capacitor bank alone (T4.11), seen from outside (--shots).</summary>
    IEnumerable<int> BankFlight(Catalogue cat, float g)
    {
        if (_shots == null) yield break;
        GD.Print("-- a scout on its capacitors alone, in flight --");
        Structure scout = null;
        for (int seed = Random.Shared.Next(); scout == null; seed++) scout = SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed, g);
        foreach (Int3 p in scout.Blocks().Where(b => scout.TypeOf(b.block).Function == "generator").Select(b => b.pos).ToList()) scout.Clear(p);
        CoreCraft.Bank(scout, cat);
        Vector3 spot = _play.FlatSpot(_game.Start, 40f, span: 12f);
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(scout), (spot + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        _game.Survivor.PlaceOutside((v.Body.Position + N.Vector3.UnitY * 4f).ToGodot().ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
        bool sat = _game.Survivor.Sit(v);
        _game.Controls.Hold(Key.Space);
        for (int t = 0; t < 600 && v.AboveGround < 12f; t++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(sat && v.Powered && v.AboveGround > 8f && !v.Structure.Blocks().Any(b => v.Structure.TypeOf(b.block).Function == "generator"),
            $"{v.Name}, no generator aboard, flies on its {v.Power.CapacityMJ:F0} MJ bank: {v.AboveGround:F1} m up, {v.Power.ChargeMJ:F0} MJ left");
        Shot("capacitor-flight.png");
        _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- Drills and the laser ------------------------------------------------------------------------------------

    IEnumerable<int> Drill(Catalogue cat, float g)
    {
        GD.Print("-- drills and the mining laser on a hover rig --");
        var rules = _game.Zone.Data.Rules;
        Vector3 spot = RigSpot();
        bool stony = Stony(spot);
        GD.Print($"  (set-up: the rig over {(stony ? "stony" : "soil-deep")} ground {spot.DistanceTo(_game.Start):F0} m from the start)");
        Vessel v = null;
        foreach (int x in SetDown(Rig(cat, g), spot, 0f, got => v = got)) yield return x;
        if (v == null) yield break;
        Structure s = v.Structure;
        Check(v.Structure.Mode == CoreMode.Hover && v.AboveGround > 0.5f, $"the rig rides its plates ({v.AboveGround:F1} m up)");
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        BarShown?[] shown = _game.Visor.BarSlots(v);
        Check(keys.Take(3).SequenceEqual(new[] { "drills", "lasers", "harvesters" })
              && shown.Take(3).Select(b => b?.Icon).SequenceEqual(new HudIcon?[] { HudIcon.Drill, HudIcon.Laser, HudIcon.Harvester })
              && shown.Take(3).All(b => b?.Value == "OFF"),
            $"the bar lists the drills, the laser and the harvester at its left end, each with its icon, off: {string.Join(" | ", shown.Select(b => b is BarShown x ? $"{x.Label} {x.Icon} {x.Value}" : "-"))}");

        // ---- Drills: spin, whirr, draw and ore ----
        Int3[] drills = s.Blocks().Where(b => !b.block.IsFiller && s.TypeOf(b.block).Function == "drill").Select(b => b.pos).ToArray();
        float Speed() => drills.Average(a => s.SpoolAt(a)?.Speed ?? -1f);
        double idle = v.Power.DrawMW;
        var before = new Dictionary<string, int>(v.Bar.Work.Gathered);
        int dug = v.Bar.Work.Dug;
        foreach (int x in Press(v, "drills")) yield return x;
        Check(v.Bar.Picked.Contains("drills") && _game.Visor.BarSlots(v)[Slot(v, "drills")]?.Value == "ON", "the drills' number picks them (ON)");
        float rise = 0f;
        for (int t = 1; t <= 70; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
            if (rise == 0f && Speed() >= 0.999f) rise = t / 60f;
        }
        bool whirr = v.View.Whirring("drill");
        double drawing = v.Power.DrawMW;
        Check(rise > 0.8f && rise < 1.3f && whirr && drawing >= idle + 2 * 1.0 - 0.05,
            $"held, the drills spin up in {rise:F2} s (1 s), their whirr sounds ({whirr}) and they draw their 2 x 1 MW ({idle:F2} to {drawing:F2} MW)");
        for (int t = 0; t < 60 * 6 && v.Bar.Work.Dug - dug < 12; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
        }
        _game.Controls.Primary = false;
        var gathered = v.Bar.Work.Gathered.Where(kv => kv.Value > before.GetValueOrDefault(kv.Key)).Select(kv => $"{kv.Value - before.GetValueOrDefault(kv.Key)} {kv.Key}").ToList();
        int inStore = v.Bar.Work.Gathered.Sum(kv => v.Storage.Count(kv.Key));
        Check(v.Bar.Work.Dug > dug && (gathered.Count > 0 && inStore > 0 || !stony),
            $"they bore the ground out ({v.Bar.Work.Dug - dug} cells) into core storage: {(gathered.Count == 0 ? "nothing (all soil here)" : string.Join(", ", gathered))}");
        if (!stony) Check(false, "stone under the rig to show the ore and stone coming in (none a cell or two under any flat ground near the start)");
        for (int t = 1; t <= 150; t++)
        {
            yield return 0;
            if (t == 30) whirr = v.View.Whirring("drill");
        }
        Check(Speed() == 0f && !v.View.Whirring("drill") && !v.Bar.Firing(drills[0]) && v.Power.DrawMW < drawing - 1.9,
            $"let go, they spin down to still within 1.5 s and the whirr stops ({Speed():F2}, whirr {v.View.Whirring("drill")}, {v.Power.DrawMW:F2} MW)");
        foreach (int x in Press(v, "drills")) yield return x;
        Check(!v.Bar.Picked.Contains("drills"), "the number again lets them go");

        // ---- The laser: mine mode ----
        Int3 laser = s.Blocks().First(b => !b.block.IsFiller && s.TypeOf(b.block).Function == "mining-laser").pos;
        BlockType lt = s.TypeOf(s.Get(laser));
        string Light()
        {
            Block b = s.Get(laser);
            var lit = lt.Parts.Concat(lt.Detail).Where(p => (p.MainOnly || p.AltOnly) && p.Style == PartStyle.Glow && p.Shows(b)).ToList();
            return lit.Count == 0 ? "none" : lit.All(p => p.MainOnly) ? "mine" : lit.All(p => p.AltOnly) ? "repair" : "both";
        }
        foreach (int x in Press(v, "lasers")) yield return x;
        Check(v.Bar.Mode(v.Bar.Functions.First(f => f.Key == "lasers")) == "mine" && _game.Visor.BarSlots(v)[Slot(v, "lasers")]?.Value == "MINE" && !s.Get(laser).Alt && Light() == "mine",
            $"the laser's number picks it in mine mode: MINE on the bar, its violet light lit ({Light()})");
        dug = v.Bar.Work.Dug;
        int beams = _game.Shots.Beams;
        bool beam = false;
        foreach (int x in Hold(120, () => beam |= _game.Shots.BeamShowing)) yield return x;
        Check(beam && _game.Shots.Beams > beams && v.Bar.Work.Dug > dug, $"held, its beam shows from the lens ({_game.Shots.Beams - beams} drawn) and wears the ground away ({v.Bar.Work.Dug - dug} cells)");
        if (_shots != null)
        {
            Vector3 lens = v.ToWorld(new N.Vector3(0.5f, -1.5f, 3.5f));
            foreach (int x in Frame(lens + Vector3.Down, v.ToWorld(new N.Vector3(9f, -2f, 9f)))) yield return x;
            v.Bar.Picked.Add("lasers");
            for (int t = 0; t < 40; t++) { v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false); yield return 0; }
            Shot("laser-mine.png");
            Vector3 bit = v.ToWorld(new N.Vector3(-2f, -1.5f, -4f));
            v.Bar.Picked.Add("drills");
            for (int t = 0; t < 70; t++) { v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false); yield return 0; }
            foreach (int x in Frame(bit + Vector3.Down, v.ToWorld(new N.Vector3(-9f, -2f, -11f)))) yield return x;
            for (int t = 0; t < 30; t++) { v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false); yield return 0; }
            Shot("drill-terrain.png");
            v.Bar.Picked.Remove("drills");
            foreach (int x in _drive.Wait(100)) yield return x;
            _game.Survivor.Sit(v);
        }

        // ---- The laser: repair mode, on a damaged slab under it ----
        Vector3 face = v.ToWorld(new N.Vector3(0.5f, -1.5f, 3.5f));
        Vector3 under = face with { Y = _game.Zone.Grounds.Natural(face.X, face.Z) - 0.2f }; // on the ground as it lay, over the shaft the laser bored
        var slab = new Structure(cat) { Name = "Mend slab" };
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++) slab.Set(new Int3(x, 0, z), Building.Make(slab, cat.Type("steel")));
        slab.SetCore(new Int3(1, 1, 1), Building.Make(slab, cat.CoreType), Claim.Sleepers);
        slab.DirtyChunks.Clear();
        Vessel target = Vessel.SpawnBase(_game.Zone, slab, (under + Vector3.Up * 0.05f).ToNumerics(), 0f);
        foreach (int x in _drive.Wait(5)) yield return x;
        Structure ts = target.Structure;
        float max = ts.StatsOf(ts.Get(Int3.Zero)).MaxHp;
        foreach (var (p, _) in ts.Blocks().Where(b => ts.TypeOf(b.block).IsArmor).ToList()) target.Hits.Heal(p, max * 0.4f); // (its health set: here, worn to 40%)
        float Hp() => ts.Blocks().Where(b => ts.TypeOf(b.block).IsArmor).Sum(b => b.block.Hp);
        Check(Hp() < 9 * max * 0.41f, $"the slab under it worn to 40% ({Hp():F0} of {9 * max:F0})");
        Bill bill = new Mending(_game.Zone).BillOf(target, ts.Get(Int3.Zero));
        foreach (var (id, n) in bill) v.Storage.Add(id, n * 9);
        Bill held = v.Storage.Contents;
        foreach (int x in Press(v, "lasers")) yield return x;
        Check(v.Bar.Mode(v.Bar.Functions.First(f => f.Key == "lasers")) == "repair" && _game.Visor.BarSlots(v)[Slot(v, "lasers")]?.Value == "REPAIR" && s.Get(laser).Alt && Light() == "repair",
            $"its number again puts it in repair mode: REPAIR on the bar, its green light lit instead ({Light()})");
        float hp = Hp();
        int cellsBefore = v.Bar.Work.Dug;
        foreach (int x in Hold(150)) yield return x;
        float gained = Hp() - hp;
        var spent = bill.Select(kv => $"{held[kv.Key] - v.Storage.Count(kv.Key)} {kv.Key}").ToList();
        Check(gained > 0f && bill.Any(kv => v.Storage.Count(kv.Key) < held[kv.Key]) && v.Bar.Work.Dug == cellsBefore,
            $"held over the damaged slab, it mends it ({gained:F0} hit points, the {max * 0.6f:F0} the block it meets was missing, at {rules.Working["mining-laser-t2"].Repair} a second) and pays from core storage ({string.Join(", ", spent)}); it digs nothing"
            + $" (from its lens down: {_game.Arms.Probe(face, face + Vector3.Down * 12f)}; the slab at {target.ToWorld(N.Vector3.Zero)}, the lens at {face})");
        if (_shots != null)
        {
            foreach (int x in Frame(v.ToWorld(new N.Vector3(0.5f, -2.2f, 3.5f)), v.ToWorld(new N.Vector3(4.5f, -2f, 7.5f)))) yield return x;
            v.Bar.Picked.Add("lasers");
            for (int t = 0; t < 30; t++) { v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false); yield return 0; }
            Shot("laser-repair.png");
            _game.Survivor.Sit(v);
        }
        foreach (int x in Press(v, "lasers")) yield return x;
        Check(!v.Bar.Picked.Contains("lasers") && !s.Get(laser).Alt && _game.Visor.BarSlots(v)[Slot(v, "lasers")]?.Value == "OFF", "a third time, it is let go (OFF), back in its main mode");
        _game.Zone.Remove(target);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- The harvester ---------------------------------------------------------------------------------------------

    /// <summary>
    /// A tree eaten where it stands by the part on a hover rig's nose (<paramref name="front"/>, run from its bar slot): what it gave,
    /// as a share of what the whole tree is worth (<paramref name="yielded"/>).
    /// </summary>
    IEnumerable<int> Harvest(Catalogue cat, float g, string front, string slot, Action<float> yielded)
    {
        GD.Print($"-- a hover rig's {front} eats a tree into wood --");
        Vector3 feet = _game.Survivor.WorldFeet;
        // A tree on level ground, of the narrowest crown, the nearest; on a world with none, the nearest plant (a treeless world's harvest is biomass).
        var plants = _game.Zone.Streamer.FloraNear(feet, 300f)
            .Where(f => !SurfaceZone.IsBoulder(f.Kind) && f.Variant >= 0 && !_game.Zone.Planet.Felled.Contains(f.Id) && _game.Zone.Places.PlaceAt(f.Root) == null
                        && Enumerable.Range(0, 8).All(k => MathF.Abs(_game.Zone.Grounds.Natural(f.Root.X + MathF.Cos(k) * 6f, f.Root.Z + MathF.Sin(k) * 6f) - f.Root.Y) < 1.2f))
            .OrderBy(f => TreeFx.IsTree(f.Kind) ? 0 : 1).ThenBy(f => MathF.Round((_game.Zone.SpeciesOf(f.Plant)?.CrownRadius ?? 1f) * f.Scale)).ThenBy(f => f.Root.DistanceTo(feet)).ToList(); // (narrowest crowns first: a wide one reaches the rig's hull, which breaks it)
        if (plants.Count == 0)
        {
            Check(_game.Zone.Streamer.FloraNear(feet, 300f).All(f => SurfaceZone.IsBoulder(f.Kind)), $"a plant on level ground within 300 m to mow ({_game.World}: none, though it grows some)");
            GD.Print($"  (nothing grows within 300 m of this world's start ({_game.World}): no harvest to show here)");
            yield break;
        }
        float face = 0.5f - Nose(cat, front).Z; // (its working face, m ahead of the rig's middle)
        float standoff = Math.Clamp(_game.Zone.Data.Rules.Working[front].Reach - 1.5f, 0.5f, 4f); // (a long reach set back clear of the crown)
        float lateral = Nose(cat, front).X + (Footprint.WorldSize(cat.Type(front), Facing(Dir.NegZ, Dir.PosY)).X - 1) * 0.5f; // (its middle across)
        // The rig set down facing it, its nose's blades just short of it; a crown so wide the rig's body fells it setting down is passed for the next.
        TerrainStreamer.PlantSighting tree = default;
        Vector3 away = default;
        float trunk = 0f;
        Vessel v = null;
        foreach (var candidate in plants.Take(5))
        {
            tree = candidate;
            trunk = (_game.Zone.SpeciesOf(tree.Plant)?.TrunkRadius ?? 0.4f) * tree.Scale;
            // Every other tree and boulder round it felled, so only this one stands in the harvester's way.
            foreach (var (solid, off) in _game.Zone.Streamer.SolidsNear(tree.Root, face + standoff + 10f, canopies: true).ToList())
                if (solid.Id != tree.Id) _game.Zone.Fell(solid.Id, solid.Center + off);
            away = (feet - tree.Root) with { Y = 0f };
            away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Right;
            float heading = MathF.Atan2(away.X, away.Z); // facing the tree: ahead is -away
            Vector3 right = GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(heading), N.Vector3.UnitX).ToGodot();
            foreach (int x in SetDown(Rig(cat, g, front), tree.Root + away * (face + trunk + standoff) - right * lateral, heading, got => v = got)) yield return x;
            if (v != null && !_game.Zone.Planet.Felled.Contains(tree.Id)) break;
            GD.Print($"  (set-up: the rig set down beside a {tree.Kind} felled it; the next)");
            _game.Survivor.StandUp();
            if (v != null) _game.Zone.Remove(v);
            v = null;
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        if (!Check(v != null, $"the rig set down beside a plant without felling it ({plants.Count} near)")) yield break;
        bool isTree = TreeFx.IsTree(tree.Kind);
        string crop = isTree ? StructureWork.Wood : StructureWork.Biomass;
        if (!isTree) GD.Print($"  (no tree on level ground within 300 m of this world's start: a {tree.Kind} instead, for biomass)");
        Vector3 nose = v.ToWorld(new N.Vector3(lateral, 0f, -face));
        float gap = new Vector2(nose.X - tree.Root.X, nose.Z - tree.Root.Z).Length() - trunk;
        Check(gap < _game.Zone.Data.Rules.Working[front].Reach, $"its {front} {gap:F1} m from the {tree.Kind}'s trunk (scale {tree.Scale:F2})");
        int wood = v.Storage.Count(crop);
        foreach (int x in Press(v, slot)) yield return x;
        int Lying() => _game.Zone.Trees.GetChildren().OfType<FallingTree>().Count();
        int lying = Lying(); // (any the rig's hull broke setting down)
        bool Toppled() => Lying() > lying;
        bool Half() => _game.Zone.Gone(tree.Id) || _game.Zone.PlantHealth(tree).Hp < _game.Zone.PlantMax(tree) * 0.5f;
        if (_shots != null && slot == "harvesters")
        {
            // The picture: from beside the rig's nose, the blades spun up and the tree half eaten down where it stands.
            Vector3 side = Vector3.Up.Cross(away).Normalized();
            foreach (int x in Frame(tree.Root + Vector3.Up * 2f, tree.Root + side * 9f + away * 3f + Vector3.Up * 2f)) yield return x;
            // Fed till half eaten, then held a moment while the scatter is redrawn without the standing tree (its old drawing dissolves out).
            for (int k = 0, quiet = 0; k < 60 * 30 && quiet < 45; k++)
            {
                if (!Half()) v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false);
                quiet = Half() && _game.Zone.Streamer.Pending == 0 ? quiet + 1 : 0;
                yield return 0;
            }
            Shot("harvester-mow.png");
            _game.Survivor.Sit(v);
        }
        bool gone = _game.Zone.Gone(tree.Id);
        bool standing = true;
        var part = _game.Zone.Data.Rules.Working[front];
        float hold = 5f + 1.5f * _game.Zone.PlantMax(tree) / (part.Wear * part.Consume); // (time to eat it at its rate, and some)
        for (int t = 0; t < 60 * hold && !gone; t++)
        {
            _game.Controls.Primary = true;
            yield return 0;
            gone = _game.Zone.Gone(tree.Id);
            if (Half() && !gone && isTree) standing &= _game.Zone.Shredding.Any(p => p.Id == tree.Id) && !Toppled();
        }
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait(10)) yield return x;
        int got = v.Storage.Count(crop) - wood;
        float worth = MathF.Max(1f, MathF.Round(_game.Zone.Data.Rules.Materials.BiomassPerPlant * Math.Clamp(tree.Scale, 0.5f, 3f))) * (isTree ? _game.Zone.Data.Rules.Plants.TreeYield : 1f);
        Check(gone && v.Bar.Work.Felled > 0 && (got > 0 || slot != "harvesters"), $"held, it eats the {tree.Kind} ({gone}) into {crop} in core storage ({got} of the {worth:F1} it is worth; {(gone ? 0 : _game.Zone.PlantHealth(tree).Hp / _game.Zone.PlantMax(tree)):P0} of it left after {hold:F0} s)");
        if (isTree) Check(standing && !Toppled(), $"it is shredded where it stands, from where it bites down: still being eaten half way ({standing}), and nothing toppled ({!Toppled()})");
        yielded(isTree ? got / worth : float.NaN); // (a beam ahead passes over what grows low: trees only are compared)
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- Killing and consuming ---------------------------------------------------------------------------------------

    /// <summary>
    /// Owner, 12 Dec: harvesters "kill and consume people and wildlife"; a mining laser does too, "but not as effective"; the drill
    /// "can kill people, wildelife and trees, but doesn't consume them or take their stuff". A person's body and a living animal are
    /// consumed by the harvester's blades and then by the laser's beam, the laser taking less of each; a person under a drill's bit
    /// is killed and left lying, nothing of theirs taken.
    /// </summary>
    IEnumerable<int> Consume(Catalogue cat, float g)
    {
        GD.Print("-- a hover rig kills and consumes --");
        WildlifePatch patch = _game.Zone.Wildlife;
        Species kind = patch.Fauna.Species.Where(s => !s.Flies && !s.Burrows && s.Figure == null && !s.Husk && s.Rig != RigKind.Swarm && s.Drops.Meat > 0f && s.Body.Size <= 2.5f).MinBy(s => MathF.Abs(s.Body.Size - 0.8f)); // (one small enough to lie where it fell, under a laser's one beam)
        const float Heading = 0.7f;
        Vessel v = null;
        // (flat ground away from where the drills bored before)
        Vector3 spot = _play.FlatSpot(_game.Start, 70f, (float)Random.Shared.NextDouble() * MathF.Tau, span: 14f);
        foreach (int x in SetDown(Rig(cat, g, drills: OneDrill), spot, Heading, got => v = got)) yield return x;
        if (v == null) yield break;
        bool Lying(object who) => _game.Zone.Loot.All.Any(l => l.Owner == who);
        Vector3 Under(Vector3 at) => _game.Zone.Grounds.NaturalAt(at.X, at.Z);
        string[] goods = { "iron-bar", "copper-wire" };
        int Count(Vessel on, params string[] ids) => ids.Sum(on.Storage.Count);

        // A person killed where they stood, twelve known things on their body.
        Creature Dead(Vector3 at)
        {
            Species folk = patch.Life.People.Person((ulong)Random.Shared.NextInt64(), PersonRole.Worker, Occupancy.Friendly);
            Creature person = patch.Sim.Spawn(folk, patch.PatchLocal(at));
            patch.Damage(person, 9999f, _game.Local);
            Lootable body = _game.Zone.Loot.All.FirstOrDefault(l => l.Owner == person) ?? _game.Corpse(person.Species, new Bill().Add("stone", 1), patch.WorldOf(person), person, () => person.Removed);
            body.Storage.TryTake(body.Storage.Contents);
            body.Storage.AddAll(new Bill().Add("iron-bar", 8).Add("copper-wire", 4));
            body.Grid.Reconcile();
            return person;
        }

        // A person's body consumed where it lies by a rig's part; what came into core storage.
        IEnumerable<int> Body(Vessel on, string slot, Creature person, Action<int> took)
        {
            int had = Count(on, goods);
            foreach (int x in Press(on, slot)) yield return x;
            for (int t = 0; t < 60 * 6 && !person.Removed; t++) { _game.Controls.Primary = true; yield return 0; }
            _game.Controls.Primary = false;
            on.Bar.Picked.Remove(slot); // (let go)
            foreach (int x in _drive.Wait(10)) yield return x;
            int got = Count(on, goods) - had;
            Check(person.Removed && !Lying(person), $"by its {slot}, a person's body is consumed ({person.Removed}), nothing left lying ({!Lying(person)}): {got} of their 12 things into core storage");
            took(got);
        }

        // A living animal under a rig's part, killed and consumed; what came into core storage.
        IEnumerable<int> Beast(Vessel on, string slot, Vector3 at, Action<int> took)
        {
            Creature beast = patch.Sim.Spawn(kind, patch.PatchLocal(at));
            patch.Frozen = true; // (it stands where it was put: a living one would wander off the tool before it starts)
            int had = Count(on, "meat", "hide", "rare-tissue");
            foreach (int x in Press(on, slot)) yield return x;
            float harmed = on.Bar.Work.Harmed;
            for (int t = 0; t < 60 * 20 && !beast.Removed; t++) { _game.Controls.Primary = true; yield return 0; }
            bool died = beast.Dead && on.Bar.Work.Harmed > harmed; // (killed by it: consumed the pulse it dies)
            _game.Controls.Primary = false;
            patch.Frozen = false;
            on.Bar.Picked.Remove(slot);
            foreach (int x in _drive.Wait(10)) yield return x;
            int got = Count(on, "meat", "hide", "rare-tissue") - had;
            Check(died && beast.Removed && !Lying(beast), $"by its {slot}, a living {kind.Name} is killed ({died}) and consumed whole ({beast.Removed}), nothing left lying ({!Lying(beast)}): {got} meat and hide into core storage (health {beast.Health:F0}, harmed {on.Bar.Work.Harmed - harmed:F0}, size {kind.Body.Size:F1}, its middle {Carcass.At(_game.Zone, beast).DistanceTo(at):F1} m from where it was put)");
            took(got);
        }

        // The harvester: a body, then an animal, before its blades.
        Vector3 blades = Under(v.ToWorld(new N.Vector3(0f, 0f, Nose(cat, "harvester-t1").Z - 1.1f))); // (0.6 m ahead of its working face)
        int bodyBlades = 0, bodyBeam = 0, beastBlades = 0, beastBeam = 0;
        Creature first = Dead(blades);
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in Body(v, "harvesters", first, n => bodyBlades = n)) yield return x;
        if (kind != null) foreach (int x in Beast(v, "harvesters", blades, n => beastBlades = n)) yield return x;

        // The drill: kills, takes nothing.
        {
            Vector3 bit = Under(Middle(v, Drills[1]));
            Species folk = patch.Life.People.Person((ulong)Random.Shared.NextInt64(), PersonRole.Worker, Occupancy.Friendly);
            Creature person = patch.Sim.Spawn(folk, patch.PatchLocal(bit));
            patch.Frozen = true; // (they stand where they were put: hurt, they would run off the bit)
            foreach (int x in _drive.Wait(5)) yield return x;
            var held = new Bill(v.Storage.Contents);
            int taken = v.Bar.Work.Taken;
            foreach (int x in Press(v, "drills")) yield return x;
            bool died = false;
            for (int t = 0; t < 60 * 20; t++)
            {
                _game.Controls.Primary = true;
                if (!died && person.Dead) { died = true; t = 60 * 20 - 60; } // (held on over the body a second)
                yield return 0;
            }
            _game.Controls.Primary = false;
            patch.Frozen = false;
            v.Bar.Picked.Remove("drills");
            foreach (int x in _drive.Wait(10)) yield return x;
            Lootable left = _game.Zone.Loot.All.FirstOrDefault(l => l.Owner == person);
            // Nothing of theirs (what is on the body, a body's biomass, meat or hide) came in; the ground's stone and ore do, the bits boring on.
            bool same = (left?.Storage.Contents.Select(kv => kv.Key) ?? Enumerable.Empty<string>()).Concat(new[] { StructureWork.Biomass, "meat", "hide" })
                .All(id => v.Storage.Count(id) == held[id]);
            Check(died && !person.Removed && v.Bar.Work.Taken == taken && same,
                $"a person under a drill's bit is killed by it ({died}) and left lying ({!person.Removed}, {left?.Storage.Contents.Sum(kv => kv.Value) ?? 0} things on the body), nothing of theirs in core storage ({same}) (health {person.Health:F0}, {Carcass.At(_game.Zone, person).DistanceTo(bit):F1} m from where they were put)");
            patch.Sim.Remove(person);
        }

        // The mining laser: a body killed 20 m off, a second rig set down with its lens over it as it lies, then an animal under the lens.
        Vector3 lensOff = (Middle(v, Laser) - v.Body.WorldPosition.ToGodot()) with { Y = 0f };
        Vector3 side = GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(Heading), N.Vector3.UnitX).ToGodot();
        _game.Zone.Remove(v);
        Creature second = Dead(Under(spot + side * 20f));
        foreach (int x in _drive.Wait(90)) yield return x; // (lying still)
        Vector3 lie = Carcass.At(_game.Zone, second);
        Vessel w = null;
        foreach (int x in SetDown(Rig(cat, g, drills: OneDrill), Under(lie - lensOff), Heading, got => w = got)) yield return x;
        if (w == null) yield break;
        foreach (int x in Body(w, "lasers", second, n => bodyBeam = n)) yield return x;
        Check(bodyBlades == 12 && bodyBeam < bodyBlades, $"a mining laser takes less of a body than a harvester ({bodyBeam} of 12 things, against {bodyBlades})");
        if (kind == null) GD.Print("  (no small walking animal with meat on this world: the animals are not tried)");
        else
        {
            foreach (int x in Beast(w, "lasers", Under(Middle(w, Laser)), n => beastBeam = n)) yield return x;
            Check(beastBlades > 0 && beastBeam < beastBlades, $"a mining laser takes less of a {kind.Name} than a harvester ({beastBeam} meat and hide, against {beastBlades})");
        }
        _game.Zone.Remove(w);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>The middle of the rig's part hung from <paramref name="low"/>, world.</summary>
    static Vector3 Middle(Vessel v, Int3 low)
    {
        Structure s = v.Structure;
        var (anchor, b) = s.Blocks().First(e => Footprint.Cells(e.pos, s.TypeOf(e.block), e.block.Rot).Contains(low));
        return v.ToWorld(s.PointOf(anchor, b, N.Vector3.Zero) * s.Grid.CellSize);
    }

    // ---- Comms ---------------------------------------------------------------------------------------------------------

    /// <summary>A small powered base: a 5 by 5 deck, its core, a generator, a container, a capacitor bank and the comms block named (none: null).</summary>
    Vessel CommsBase(Catalogue cat, string comms, Vector3 at)
    {
        var s = new Structure(cat) { Name = comms ?? "No comms", Mode = CoreMode.Base };
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-2, 1, -2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        foreach (var (cell, id) in new[] { (new Int3(2, 1, 2), "generator-t1"), (new Int3(0, 1, 2), "container-t1"), (new Int3(2, 1, -2), comms) })
            if (id != null && Building.Place(s, cell, Building.Make(s, cat.Type(id)), Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"the base's {id}: {why}");
        CoreCraft.Bank(s, cat, Enumerable.Range(-2, 5).Select(x => new Int3(x, 1, 0)));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), (at with { Y = _game.Zone.Grounds.Natural(at.X, at.Z) - 0.2f }).ToNumerics(), 0f);
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    /// <summary>
    /// Comms T1 to T3: a structure's panels (its storage among them) reach you as far as its comms block, with power, and no further;
    /// without comms only in its own area. Its auto-transmit reaches Home as far.
    /// </summary>
    IEnumerable<int> Comms(Catalogue cat)
    {
        GD.Print("-- comms: panels and auto-transmit reach as far as the comms --");
        Vector3 feet = _game.Survivor.WorldFeet;
        float bearing = (float)Random.Shared.NextDouble() * MathF.Tau;
        Vector3 Out(float far, float turn) => feet + new Vector3(MathF.Cos(bearing + turn), 0f, MathF.Sin(bearing + turn)) * far;
        var bases = new[] { null, "comms-t1", "comms-t2", "comms-t3" }.Select((id, k) => CommsBase(cat, id, Out(300f, k * 0.4f))).ToArray();
        foreach (int x in _drive.Wait(30)) yield return x;
        var reached = _game.Reachable().ToHashSet();
        Check(!reached.Contains(bases[0]) && bases.Skip(1).All(reached.Contains) && bases.Skip(1).All(_game.CoresInReach.Contains),
            $"300 m off, past every area: a base without comms is out of reach ({reached.Contains(bases[0])}); with comms T1, T2 or T3 its panels and storage are in reach ({string.Join(", ", bases.Skip(1).Select(reached.Contains))})");

        // How far each reaches (the one rule the panels, a store's open panel and auto-transmit all ask).
        Vector3 at1 = bases[1].Body.WorldPosition.ToGodot();
        var z = _game.Zone;
        float metres = _game.Zone.Data.Rules.Comms["comms-t1"].Metres;
        bool t1 = _game.InComms(bases[1], z, at1 + Vector3.Right * (metres - 100f)) && !_game.InComms(bases[1], z, at1 + Vector3.Right * (metres + 100f));
        bool far = !_game.InComms(bases[1], z, at1 + Vector3.Right * 50000f) && _game.InComms(bases[2], z, at1 + Vector3.Right * 50000f) && _game.InComms(bases[3], z, at1 + Vector3.Right * 50000f);
        Check(t1 && far, $"T1 reaches {(metres - 100f) / 1000f:F1} km and not {(metres + 100f) / 1000f:F1} km ({t1}); 50 km over the same world, T2 and T3 do and T1 doesn't ({far})");
        var others = (_game.Worlds?.AllZones() ?? Enumerable.Empty<SurfaceZone>()).Where(o => o != z).ToList();
        if (others.Count == 0) GD.Print("  (no other zone in play: the orbit's and the system's reach are not tried across zones)");
        foreach (SurfaceZone o in others)
        {
            bool sameWorld = (o is Slice.Orbit.OrbitZone oz ? oz.Below : o.Planet) == z.Planet, sameSystem = _game.Worlds.SystemOf(o) == _game.Worlds.SystemOf(z);
            Check(!_game.InComms(bases[1], o, Vector3.Zero) && _game.InComms(bases[2], o, Vector3.Zero) == sameWorld && _game.InComms(bases[3], o, Vector3.Zero) == sameSystem,
                $"from {o.Name} ({(sameWorld ? "over this world" : sameSystem ? "elsewhere in the system" : "another system")}): T1 no, T2 {(sameWorld ? "yes" : "no")}, T3 {(sameSystem ? "yes" : "no")}");
        }

        // Without power, comms don't reach.
        bases[3].PowerOn = false;
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(!_game.Reachable().Contains(bases[3]), "switched off, a comms T3 base is out of reach");
        bases[3].PowerOn = true;

        // Auto-transmit: a base with comms T1 1.5 km and more from Home sends its storage there; switched off, it doesn't.
        var homes = _game.Zone.Vessels.Where(v => v.Home).ToList();
        foreach (Vessel h in homes) h.Home = false;
        Vessel home = CommsBase(cat, null, Out(1800f, MathF.PI));
        home.Home = true;
        Vessel sender = bases[1];
        sender.AutoTransmit = true;
        sender.Storage.Add("stone", 5);
        int had = home.Storage.Count("stone");
        foreach (int x in _drive.Wait(70)) yield return x;
        int sent = home.Storage.Count("stone") - had;
        sender.PowerOn = false;
        sender.Storage.Add("stone", 5);
        foreach (int x in _drive.Wait(70)) yield return x;
        int unpowered = home.Storage.Count("stone") - had - sent;
        float apart = sender.Body.WorldPosition.ToGodot().DistanceTo(home.Body.WorldPosition.ToGodot());
        Check(sent == 5 && unpowered == 0, $"auto-transmit across {apart / 1000f:F1} km by comms T1: {sent} of 5 stone to Home; switched off, {unpowered} of the next 5");
        foreach (Vessel v in bases.Append(home)) _game.Zone.Remove(v);
        foreach (Vessel h in homes) h.Home = true;
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- A generated craft fitted with each part --------------------------------------------------------------------

    IEnumerable<int> Generated(Catalogue cat, float g)
    {
        GD.Print("-- a generated scout fitted with each part --");
        Structure scout = null;
        for (int seed = Random.Shared.Next(); scout == null; seed++) scout = SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed, g);
        var fitted = new List<string>();
        foreach (string id in new[] { "drill-t1", "mining-laser-t2", "harvester-t1" })
        {
            BlockType t = cat.Type(id);
            var (lo, hi) = scout.Bounds();
            // The first spot, from its top down and front back, where it goes on as a player places it, facing out ahead or down.
            bool placed = false;
            foreach (Dir face in new[] { Dir.NegZ, Dir.NegY })
            {
                int rot = Facing(face, face == Dir.NegY ? Dir.PosZ : Dir.PosY);
                for (int y = hi.Y + 1; y >= lo.Y - 5 && !placed; y--)
                    for (int z = lo.Z - 5; z <= hi.Z && !placed; z++)
                        for (int x = lo.X - 3; x <= hi.X + 3 && !placed; x++)
                            placed = Building.Place(scout, new Int3(x, y, z), Building.Make(scout, t, null, rot), Claim.None) == PlaceError.None;
                if (placed) break;
            }
            if (placed) fitted.Add(id);
        }
        CoreCraft.Bank(scout, cat);
        Check(fitted.Count == 3, $"a {scout.Name} rolled and fitted with {string.Join(", ", fitted)}");
        Vector3 spot = _play.FlatSpot(_game.Start, 60f, span: 14f);
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(scout), (spot + Vector3.Up * 8f).ToNumerics(), 0f, landed: false);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(5)) yield return x;
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        Check(new[] { "drills", "lasers", "harvesters" }.All(keys.Contains), $"its bar lists each part: {string.Join(" | ", keys.Select(k => k ?? "-"))}");
        Structure s = v.Structure;
        var parts = s.Blocks().Where(b => !b.block.IsFiller && fitted.Contains(s.TypeOf(b.block).Id)).Select(b => (b.pos, s.TypeOf(b.block))).ToList();
        foreach (string k in new[] { "drills", "lasers", "harvesters" }) v.Bar.Picked.Add(k);
        double idle = v.Power.DrawMW;
        int beams = _game.Shots.Beams;
        for (int t = 0; t < 75; t++)
        {
            v.Bar.Fire(_game.Local, _game.Arms, 1f / 60f, true, false);
            yield return 0;
        }
        double use = parts.Sum(p => -p.Item2.Power);
        var spun = parts.Where(p => s.SpoolAt(p.pos) is Spooling sp ? sp.Speed > 0.99f : p.Item2.Function == "mining-laser").Select(p => p.Item2.Id).ToList();
        Check(spun.Count == parts.Count && v.Power.DrawMW >= idle + use - 0.05 && _game.Shots.Beams > beams,
            $"run, each spins up ({string.Join(", ", spun)}), they draw their {use:F1} MW ({idle:F2} to {v.Power.DrawMW:F2}) and the laser's beam shows");
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
