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
/// bank of capacitors) is set down over the stoniest flat ground near the start: seated, the bar lists DRILL, MINING and
/// HARVEST at its left end. The drills' number picks them and the trigger held spins them up in a second, their whirr
/// sounds and they draw their power; what they bore out comes into core storage as stone or ore; let go, they spin down
/// in a second and a half and the whirr stops. The laser's number puts it in mine mode (violet light, a beam from its lens,
/// ground worn away), again in repair mode (green light): a damaged slab under it is mended, its bill paid from core
/// storage; again, off. Set beside a tree, its harvester chips the tree down into wood in core storage. A generated scout
/// fitted with each part lists them on its bar, and each spins, draws and works.
///
/// Run: G:\GalHack-wt\blocks\tools\test.ps1 -Project prototypes/slice -Scene res://tests/VesselToolsTest.tscn
/// (-Extra '--shots=DIR': windowed, it saves the drill, the laser in each mode and the harvesters at work there;
/// '--only=across': the harvesters' whole widths and nothing else; '--only=wood': the harvesters through a wood, and rammed into trees; '--time' with it, windowed: the frames they mow in.)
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
    static readonly Int3[] Drills = { new(-3, -1, -5), new(1, -1, -5) };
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
    /// <summary>Every tree, plant and boulder within <paramref name="radius"/> m of a point felled where it stands (nothing falls), but one.</summary>
    void Clear(Vector3 at, float radius, long keep = -1)
    {
        foreach (var (solid, off) in _game.Zone.Streamer.SolidsNear(at, radius, canopies: true).ToList())
            if (solid.Id != keep) _game.Zone.Fell(solid.Id, solid.Center + off);
    }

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
            var caps = Footprint.Cells(a, s.TypeOf(b), b.Rot).Where(c => c.Y == 2).Select(c => c + Int3.UnitY).ToList();
            foreach (Int3 c in caps) s.Set(c, steel); // the cap it hangs from
            // and a post from the cap down to the deck, astern of it, so the tool hangs from the structure (every block has its path
            // to the core: the placement check, Building.Legal)
            Int3 aft = caps.OrderByDescending(c => c.Z).ThenByDescending(c => c.X).First() + Int3.UnitZ;
            for (int y = 1; y <= aft.Y; y++) s.Set(new Int3(aft.X, y, aft.Z), steel);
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
    /// <summary>
    /// The sleeper on foot at a spot till the ground round it has streamed in and the wildlife's patches are laid round them (a seated
    /// sleeper moves neither): what is put down there stands on that ground, and a creature in the patch that holds it.
    /// </summary>
    IEnumerable<int> Arrive(Vector3 at)
    {
        _game.Survivor.PlaceOutside((at + Vector3.Up * 2f).ToNumerics());
        foreach (int x in _drive.Wait(2)) yield return x;
        foreach (int x in _drive.UntilSettled()) yield return x;
        for (int t = 0; t < 60 * 30 && !_game.Zone.Wildlife.Settled; t++) yield return 0;
    }

    IEnumerable<int> SetDown(Structure s, Vector3 at, float heading, Action<Vessel> got)
    {
        foreach (int x in Arrive(at)) yield return x;
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), (at + Vector3.Up * 3f).ToNumerics(), heading, landed: true);
        v.Settle();
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 4f).ToGodot().ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
        v.TakeChair(Chair);
        Check(_game.Survivor.Sit(v) && _game.Survivor.Seated == v, $"seated in {v.Name}'s command chair");
        foreach (int x in _drive.Wait(90)) yield return x; // up on its plates
        got(v);
    }

    /// <summary>Ahead along a heading, level.</summary>
    static Vector3 Ahead(float heading) => GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(heading), -N.Vector3.UnitZ).ToGodot();

    /// <summary>How far under a bit's face the first stone or ore lies that the bit digs (<see cref="GroundWork.Within"/> its reach), or null.</summary>
    float? StoneUnder(Vector3 face, float reach)
    {
        var terrain = _game.Zone.Planet.Terrain;
        int x = (int)MathF.Floor(face.X), z = (int)MathF.Floor(face.Z);
        for (int y = (int)MathF.Floor(face.Y); y > face.Y - reach - 1f; y--)
            if (GroundWork.Within(new TInt3(x, y, z), face, reach)
                && terrain.Material(new TInt3(x, y, z)) is CellMaterial.Rock or CellMaterial.Ore or CellMaterial.DeepRock) return face.Y - (y + 0.5f);
        return null;
    }

    /// <summary>The middle of a part's working face, world, its cell the part's lowest-numbered: where its ray starts.</summary>
    static Vector3 Face(Vessel v, Int3 low)
    {
        Structure s = v.Structure;
        var (anchor, b) = s.Blocks().First(e => Footprint.Cells(e.pos, s.TypeOf(e.block), e.block.Rot).Contains(low));
        return v.ToWorld(s.PointOf(anchor, b, new N.Vector3(0f, 0f, -0.5f)) * s.Grid.CellSize);
    }

    /// <summary>Is it stone under a point's ground, a cell or two down: rock or ore?</summary>
    bool Stony(Vector3 p)
    {
        float y = _game.Zone.Grounds.Natural(p.X, p.Z);
        var terrain = _game.Zone.Planet.Terrain;
        for (int k = 1; k <= 2; k++)
            if (terrain.Material(new TInt3((int)MathF.Floor(p.X), (int)MathF.Floor(y) - k, (int)MathF.Floor(p.Z))) is CellMaterial.Rock or CellMaterial.Ore or CellMaterial.DeepRock) return true;
        return false;
    }

    /// <summary>
    /// Flat ground near the start for the rig (12 m across within half a metre), nearest first: up to some with stone a cell or two
    /// down, or else the first flat.
    /// </summary>
    List<Vector3> RigSpots(int most)
    {
        Vector3 start = _game.Start, any = default;
        bool found = false;
        var stony = new List<Vector3>();
        for (int i = 0; i < 400 && stony.Count < most; i++)
        {
            float a = i * 0.7f, r = 30f + i * 1.2f;
            Vector3 p = _game.Zone.Grounds.NaturalAt(start.X + MathF.Cos(a) * r, start.Z + MathF.Sin(a) * r);
            if (p.Y < _game.Zone.Planet.Source.WaterLevel + 1f) continue;
            bool flat = Enumerable.Range(0, 8).Select(k => Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 8f) * 7f)
                .All(d => MathF.Abs(_game.Zone.Grounds.Natural(p.X + d.X, p.Z + d.Z) - p.Y) < 0.6f);
            if (!flat || _game.Zone.Places.PlaceAt(p) != null) continue;
            if (Stony(p)) stony.Add(p);
            else if (!found) (any, found) = (p, true);
        }
        return stony.Count > 0 ? stony : new List<Vector3> { found ? any : _play.FlatSpot(start, 40f, span: 14f) };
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

        Check(rules.Working.Keys.All(id => cat.Types.Any(t => t?.Id == id)) && rules.Working.Count == 8,
            $"slice.json's working parts are blocks of the catalogue: {string.Join(", ", rules.Working.Keys)}");

        if (OS.GetCmdlineUserArgs().Contains("--only=wood"))
        {
            foreach (int x in Wood(cat, g)) yield return x;
            yield break;
        }
        foreach (int x in Across(cat, g)) yield return x;
        if (OS.GetCmdlineUserArgs().Contains("--only=across")) yield break;
        foreach (int x in Drill(cat, g)) yield return x;
        float blades = float.NaN, beam = float.NaN;
        foreach (int x in Harvest(cat, g, "harvester-t1", "harvesters", y => blades = y)) yield return x;
        if (!float.IsNaN(blades)) foreach (int x in Harvest(cat, g, "mining-laser-t2", "lasers", y => beam = y)) yield return x;
        foreach (int x in Consume(cat, g)) yield return x;
        foreach (int x in Comms(cat)) yield return x;
        foreach (int x in Generated(cat, g)) yield return x;
        foreach (int x in Painted(cat)) yield return x;
        foreach (int x in BankFlight(cat, g)) yield return x;

        // A tree, for the harvester to shred where it stands and the mining laser to be compared with it: on a world with nothing growing
        // near its start (an airless one), a fresh world of another kind (WorldChoice.EveryKind, each kind once, never the run's own again),
        // played till one has a plant.
        string[] others = WorldChoice.Kinds.Where(k => k != WorldChoice.Search && k != WorldChoice.Tested.Kind).ToArray();
        int rolled = 0;
        foreach (WorldChoice world in WorldChoice.Tested.EveryKind().Take(WorldChoice.Kinds.Count).Where(w => others.Contains(w.Kind)).Take(float.IsNaN(beam) ? others.Length : 0))
        {
            rolled++;
            GD.Print($"  (set-up: nothing harvested on {_game.World}; a world of another kind, {world})");
            foreach (int x in Onto(world)) yield return x;
            blades = beam = float.NaN;
            foreach (int x in Harvest(_game.Zone.Data.Catalogue, _game.Zone.Physics.Zone.Strength, "harvester-t1", "harvesters", y => blades = y)) yield return x;
            if (!float.IsNaN(blades)) foreach (int x in Harvest(_game.Zone.Data.Catalogue, _game.Zone.Physics.Zone.Strength, "mining-laser-t2", "lasers", y => beam = y)) yield return x;
            if (!float.IsNaN(beam)) break;
        }
        if (float.IsNaN(beam)) Fail($"SET-UP MISS: nothing grows near the start of the run's world or of a world of any of the {rolled} other kinds, so no tree was shredded where it stands and the mining laser was never compared with a harvester");
        else Check(beam > 0f && beam < blades, $"a mining laser takes some of a tree, less than a harvester ({beam:P0} of what it is worth, against {blades:P0}{(rolled > 0 ? $"; on a world of another kind, {_game.World.Kind}" : "")})");
        foreach (int x in Wood(_game.Zone.Data.Catalogue, _game.Zone.Physics.Zone.Strength)) yield return x;
    }

    /// <summary>The game left for a fresh one on another world, played, its weather calm and its creatures still.</summary>
    IEnumerable<int> Onto(WorldChoice world)
    {
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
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
        // The painted ones in a row, their unpainted twins in a row behind; a stand of plates before them to look down from (tops too).
        int x0 = 0;
        foreach (string id in ids)
        {
            BlockType t = cat.Type(id);
            Int3 size = Footprint.WorldSize(t, Orientations.Identity);
            var (min, _) = Footprint.Box(t, Orientations.Identity);
            foreach (bool coat in new[] { true, false })
            {
                Block b = Building.Make(s, t);
                if (coat) b.Paint = paint;
                s.Set(new Int3(x0, 1, coat ? 0 : 6) - min, b);
            }
            x0 += size.X + 1;
        }
        int mid = x0 / 2;
        for (int x = -2; x <= x0 + 1; x++)
            for (int z = -10; z <= 10; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = mid - 1; x <= mid + 1; x++)
            for (int y = 1; y <= 2; y++)
                for (int z = -9; z <= -7; z++) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(x0, 1, 9), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = _play.FlatSpot(_game.Start, 50f, span: (x0 + 4) * 0.6f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Down * 0.2f).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 middle = v.ToWorld(new N.Vector3(x0 * 0.5f - 0.5f, 1f, 0.5f));
        foreach (int x in Frame(middle, v.ToWorld(new N.Vector3(mid + 0.5f, 3.1f, -7.5f)))) yield return x; // on the stand: fronts, sides and tops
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
        for (int seed = Rolls.Of(nameof(BankFlight)).Next(); scout == null; seed++) scout = SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed, g);
        foreach (Int3 p in scout.Blocks().Where(b => scout.TypeOf(b.block).Function == "generator").Select(b => b.pos).ToList()) scout.Clear(p);
        CoreCraft.Bank(scout, cat);
        Vector3 spot = _play.FlatSpot(_game.Start, 40f, span: 12f);
        Clear(spot, 40f); // (open sky round it: it climbs past where a forest's crowns stand)
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(scout), (spot + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 4f).ToGodot().ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
        bool sat = _game.Survivor.Sit(v);
        _game.Controls.Hold(Key.Space);
        for (int t = 0; t < 600 && v.AboveGround < 12f; t++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in _drive.Wait(60)) yield return x;
        double? cap = Slice.Ui.StructureReadout.Of(v).CapCharge;
        Check(sat && v.Powered && v.AboveGround > 8f && !v.Structure.Blocks().Any(b => v.Structure.TypeOf(b.block).Function == "generator") && cap is > 0 and <= 1,
            $"{v.Name}, no generator aboard, flies on its {v.Power.CapacityMJ:F0} MJ bank: {v.AboveGround:F1} m up, {v.Power.ChargeMJ:F0} MJ left, its CAP gauge at {cap:P0}");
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
        // Stone where the bits bore, as the rig stands: under a bit's face, within what it reaches (how high it rides is the rig's
        // own, so stone a cell or two down may lie past it): the next stony spot if none.
        float bitReach = rules.Working["drill-t1"].Reach;
        Vector3 spot = default;
        Vessel v = null;
        List<(Vector3 face, float? stone)> bits = null;
        foreach (Vector3 at in RigSpots(4))
        {
            if (v != null) { _game.Zone.Remove(v); v = null; foreach (int x in _drive.Wait(5)) yield return x; }
            spot = at;
            foreach (int x in SetDown(Rig(cat, g), spot, 0f, got => v = got)) yield return x;
            if (v == null) yield break;
            bits = Drills.Select(d => (Face(v, d), StoneUnder(Face(v, d), bitReach))).ToList();
            if (bits.Any(b => b.stone != null)) break;
        }
        Structure s = v.Structure;
        bool stony = bits.Any(b => b.stone != null);
        GD.Print($"  (set-up: the rig {spot.DistanceTo(_game.Start):F0} m from the start, its bits {string.Join(", ", bits.Select(b => $"{b.face.Y - _game.Zone.Grounds.Top(b.face.X, b.face.Z):F1} m over the ground, stone {(b.stone is float d ? $"{d:F1} m under the face" : "out of reach")}"))})");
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
        Bill bill = GalHack.Items.Bridge.BuildingBridge.MendedWith(_game.Zone.Data.Items, ts, Int3.Zero, ts.Get(Int3.Zero));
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

    /// <summary>How far from the start a plant is looked for, m: as far as the rig is set down to bore (<see cref="RigSpots"/>).</summary>
    const float Search = 600f;

    /// <summary>What a forward beam is tried on stands at least this tall, m: the laser on a hover rig's nose rides up to 4 m over the root, and passes over anything lower.</summary>
    const float BeamTall = 5f;

    /// <summary>
    /// A tree eaten where it stands by the part on a hover rig's nose (<paramref name="front"/>, run from its bar slot): what it gave,
    /// as a share of what the whole tree is worth (<paramref name="yielded"/>).
    /// </summary>
    IEnumerable<int> Harvest(Catalogue cat, float g, string front, string slot, Action<float> yielded)
    {
        GD.Print($"-- a hover rig's {front} eats a tree into wood --");
        Vector3 feet = _game.Survivor.WorldFeet;
        // Any plant, on any ground: a tree first, the narrowest crown (a wide one reaches the rig's hull, which breaks it), the levelest
        // ground, the nearest; on a world with no tree, the nearest plant (a treeless world's harvest is biomass). The rig is set down on
        // the side whose ground is nearest the root's height, so its blades and beam stand level with the plant and the rig rests on
        // its own plates, never on the plant's crown (on its uphill side over a steep drop the crown held its nose up, and as the first
        // bite took the tree the nose fell and the blades tipped off the root).
        Vector3 Toward(int k) => new(MathF.Cos(k * MathF.Tau / 8f), 0f, MathF.Sin(k * MathF.Tau / 8f));
        float Ground(Vector3 at) => _game.Zone.Grounds.Top(at.X, at.Z); // (the ground as it stands)
        float Rough(in TerrainStreamer.PlantSighting f) { Vector3 r = f.Root; return Enumerable.Range(0, 8).Max(k => MathF.Abs(Ground(r + Toward(k) * 6f) - r.Y)); }
        // (as far as the rig is set down to bore: the far chunks' scatter holds it, so a wider look costs nothing)
        var plants = _game.Zone.Streamer.FloraNear(feet, Search)
            .Where(f => !SurfaceZone.IsBoulder(f.Kind) && f.Variant >= 0 && !_game.Zone.Planet.Felled.Contains(f.Id) && _game.Zone.Places.PlaceAt(f.Root) == null
                && (slot != "lasers" || TreeFx.IsTree(f.Kind) && (_game.Zone.SpeciesOf(f.Plant)?.Height ?? 0f) * f.Scale >= BeamTall))
            .OrderBy(f => TreeFx.IsTree(f.Kind) ? 0 : 1).ThenBy(f => MathF.Round((_game.Zone.SpeciesOf(f.Plant)?.CrownRadius ?? 1f) * f.Scale))
            .ThenBy(f => MathF.Round(Rough(f))).ThenBy(f => f.Root.DistanceTo(feet)).ToList();
        if (plants.Count == 0 && slot == "lasers")
        {
            // A forward beam passes over what grows low: only a tall tree proves it eats the plant it meets. The scene's next world, of
            // another kind, is played for one (and says SET-UP MISS if none of them has one).
            GD.Print($"  (no tree {BeamTall:F0} m tall within {Search:F0} m of this world's start for a forward beam to meet: a world of another kind instead)");
            yielded(float.NaN);
            yield break;
        }
        if (plants.Count == 0)
        {
            Check(_game.Zone.Streamer.FloraNear(feet, 300f).All(f => SurfaceZone.IsBoulder(f.Kind)), $"a plant within 300 m to mow ({_game.World}: none, though it grows some)");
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
        Structure shape = Rig(cat, g, front, drills: Array.Empty<Int3>());
        var (lo, hi) = shape.Bounds();
        float span = new Vector3(hi.X - lo.X + 1, hi.Y - lo.Y + 1, hi.Z - lo.Z + 1).Length() * shape.Grid.CellSize; // (the rig corner to corner)
        // (three trees at most, then three smaller plants: a crown hanging low over the rig's hull breaks as it sets down, topples, and is passed)
        float Trunk(TerrainStreamer.PlantSighting f) => (_game.Zone.SpeciesOf(f.Plant)?.TrunkRadius ?? 0.4f) * f.Scale;
        // (A low plant's arms stand as low as the rig's nose: it is set down clear of them, not only of the stem, so one its blades reach from there.)
        float Off(TerrainStreamer.PlantSighting f) => TreeFx.IsTree(f.Kind) ? standoff : MathF.Max(standoff, (_game.Zone.SpeciesOf(f.Plant)?.CrownRadius ?? 0f) * f.Scale - Trunk(f) + 0.3f);
        float reach = _game.Zone.Data.Rules.Working[front].Reach;
        foreach (var candidate in plants.Where(f => TreeFx.IsTree(f.Kind)).Take(3).Concat(plants.Where(f => !TreeFx.IsTree(f.Kind) && Off(f) < reach - 0.2f).Take(3)))
        {
            tree = candidate;
            trunk = Trunk(tree);
            float clear = Off(tree);
            // Every other tree and boulder round it felled, out past the rig's far end by a crown, so only this one stands in the
            // harvester's way and no crown reaches its hull (one broken by it topples).
            Clear(tree.Root, face + standoff + span + 10f, tree.Id);
            Vector3 root = tree.Root;
            away = Toward(Enumerable.Range(0, 8).MinBy(k => MathF.Abs(Ground(root + Toward(k) * (face + standoff)) - root.Y)));
            float heading = MathF.Atan2(away.X, away.Z); // facing the tree: ahead is -away
            Vector3 right = GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(heading), N.Vector3.UnitX).ToGodot();
            Vector3 at = tree.Root + away * (face + trunk + clear) - right * lateral;
            foreach (int x in SetDown(Rig(cat, g, front, drills: Array.Empty<Int3>()), at with { Y = Ground(at) }, heading, got => v = got)) yield return x;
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
        if (!isTree) GD.Print($"  (no tree within {Search:F0} m of this world's start: a {tree.Kind} instead, for biomass)");
        Vector3 nose = v.ToWorld(new N.Vector3(lateral, 0f, -face));
        float gap = new Vector2(nose.X - tree.Root.X, nose.Z - tree.Root.Z).Length() - trunk;
        Check(gap < _game.Zone.Data.Rules.Working[front].Reach, $"its {front} {gap:F1} m from the {tree.Kind}'s trunk (scale {tree.Scale:F2})");
        int wood = v.Storage.Count(crop);
        foreach (int x in Press(v, slot)) yield return x;
        int Lying() => _game.Zone.Trees.GetChildren().OfType<FallingTree>().Count();
        int lying = Lying(); // (any the rig's hull broke setting down)
        bool Toppled() => Lying() > lying;
        bool Half() => _game.Zone.Gone(tree.Id) || _game.Zone.PlantHealth(tree).Hp < _game.Zone.PlantMax(tree) * 0.5f;
        if (_shots != null && slot == "harvesters" && !isTree) GD.Print("  (no picture: only a tree is drawn being shredded)");
        if (_shots != null && slot == "harvesters" && isTree)
        {
            // The picture: from beside the rig's nose, over the grass, the drum spun up and the whole tree half eaten down where it stands.
            Vector3 side = Vector3.Up.Cross(away).Normalized();
            Vector3 eye = tree.Root + side * 10f + away * 2f;
            foreach (int x in Frame(tree.Root + Vector3.Up * 2f, eye with { Y = MathF.Max(Ground(eye), tree.Root.Y) + 3f })) yield return x;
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
        double got = v.Storage.Count(crop) - wood + v.Bar.Work.Owed(crop); // (what it earned: put in storage, and the fraction carried to its next bite)
        float worth = MathF.Max(1f, MathF.Round(_game.Zone.Data.Rules.Materials.BiomassPerPlant * Math.Clamp(tree.Scale, 0.5f, 3f))) * (isTree ? _game.Zone.Data.Rules.Plants.TreeYield : 1f);
        Check(gone && v.Bar.Work.Felled > 0 && (got > 0 || slot != "harvesters"), $"held, it eats the {tree.Kind} ({gone}) into {crop} in core storage ({got:0.##} of the {worth:F1} it is worth, paid and carried; {(gone ? 0 : _game.Zone.PlantHealth(tree).Hp / _game.Zone.PlantMax(tree)):P0} of it left after {hold:F0} s)");
        if (isTree) Check(standing && !Toppled(), $"it is shredded where it stands, from where it bites down: still being eaten half way ({standing}), and nothing toppled ({!Toppled()})");
        else Check(!Toppled(), $"the {tree.Kind} is eaten where it grows, nothing toppled (a tree's shredding is judged on a world with one: Scenario rolls for it)");
        yielded(isTree ? (float)got / worth : float.NaN); // (a beam ahead passes over what grows low: trees only are compared)
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- Killing and consuming ---------------------------------------------------------------------------------------

    Vector3 Under(Vector3 at) => at with { Y = _game.Zone.Grounds.Top(at.X, at.Z) };

    /// <summary>One put down in the patch that holds the spot (not the one round the view, which may not reach it).</summary>
    Creature Put(Species s, Vector3 at) { LifePatch p = _game.Zone.Wildlife.PatchAt(at); return p.Sim.Spawn(s, p.PatchLocal(at)); }

    /// <summary>A person killed where they stood, twelve known things on their body.</summary>
    Creature Dead(Vector3 at)
    {
        WildlifePatch patch = _game.Zone.Wildlife;
        Creature person = Put(patch.Life.People.Person((ulong)Rolls.Of(nameof(Dead)).NextInt64(), PersonRole.Worker, Occupancy.Friendly), at);
        patch.Damage(person, 9999f, _game.Local);
        Lootable body = _game.Zone.Loot.All.FirstOrDefault(l => l.Owner == person) ?? _game.Corpse(_game.Zone, person.Species, new Bill().Add("stone", 1), patch.WorldOf(person), person, () => person.Removed);
        body.Storage.TryTake(body.Storage.Contents);
        body.Storage.AddAll(new Bill().Add("iron-bar", 8).Add("copper-wire", 4));
        body.Grid.Reconcile();
        return person;
    }

    /// <summary>
    /// Harvesters 8, 16 and 24 m wide (owner, 17 Dec): each tier on a rig's nose, set down in the thickest growth on flat ground near the
    /// start, a body laid before each end of its drum and its middle. Held, it takes all three and every plant its sweep covers, from end
    /// to end. With --time (a window), the frames it draws while it mows are timed against those just before.
    /// </summary>
    IEnumerable<int> Across(Catalogue cat, float g)
    {
        bool timed = OS.GetCmdlineUserArgs().Contains("--time");
        if (timed) RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        foreach (string id in timed ? new[] { "harvester-t3", "harvester-t1" } : new[] { "harvester-t1", "harvester-t2", "harvester-t3" })
        {
            GD.Print($"-- {id} mows its whole width --");
            float half = cat.Type(id).Size.X / 2f, lateral = Nose(cat, id).X + half - 0.5f, face = 0.5f - Nose(cat, id).Z, reach = _game.Zone.Data.Rules.Working[id].Reach;
            Vector3 start = _game.Start;
            float Natural(Vector3 p) => _game.Zone.Grounds.Natural(p.X, p.Z);
            // (flat as far as its drum reaches: the thickest growth of the flat spots, its nose over it)
            Vector3 spot = Enumerable.Range(0, 400).Select(i => _game.Zone.Grounds.NaturalAt(start.X + MathF.Cos(i * 0.7f) * (60f + i * 1.3f), start.Z + MathF.Sin(i * 0.7f) * (60f + i * 1.3f)))
                .Where(p => p.Y > _game.Zone.Planet.Source.WaterLevel + 1f && _game.Zone.Places.PlaceAt(p) == null
                    && Enumerable.Range(0, 16).All(k => MathF.Abs(Natural(p + Vector3.Right.Rotated(Vector3.Up, k * Mathf.Tau / 16f) * (half + 1f) * (k % 2 == 0 ? 1f : 0.5f)) - p.Y) < 0.8f))
                .OrderByDescending(p => _game.Zone.Streamer.FloraNear(p + Vector3.Forward * (face + reach * 0.5f), half).Count(f => !SurfaceZone.IsBoulder(f.Kind) && (timed || !TreeFx.IsTree(f.Kind))
                    && f.Root.Z < p.Z - face && f.Root.Z > p.Z - face - reach)).FirstOrDefault();
            if (spot == default) spot = _play.FlatSpot(start, 70f, span: half + 4f);
            // (trees and boulders would hold the rig up or topple on it, and anything under its deck: the smaller growth before its drum stays; timed, its trees too)
            var stays = _game.Zone.Streamer.FloraNear(spot, half + 12f).Where(p => !SurfaceZone.IsBoulder(p.Kind) && (timed || !TreeFx.IsTree(p.Kind)) && p.Root.Z < spot.Z - face + 0.5f).Select(p => p.Id).ToHashSet();
            foreach (var (solid, off) in _game.Zone.Streamer.SolidsNear(spot, half + 12f, canopies: true).ToList())
                if (!stays.Contains(solid.Id)) _game.Zone.Fell(solid.Id, solid.Center + off);
            Vessel v = null;
            foreach (int x in SetDown(Rig(cat, g, id, drills: Array.Empty<Int3>()), spot, 0f, got => v = got)) yield return x;
            if (v == null) yield break;
            Vector3 Ahead(float across, float on) => Under(v.ToWorld(new N.Vector3(lateral + across, 0f, -face - on)));
            N.Vector3 middle = v.ToWorld(new N.Vector3(lateral, 0f, -face)).ToNumerics(), along = N.Vector3.Normalize(v.ToWorld(new N.Vector3(lateral + 1f, 0f, -face)).ToNumerics() - middle);
            N.Vector3 front = N.Vector3.Normalize(v.ToWorld(new N.Vector3(lateral, 0f, -face - 1f)).ToNumerics() - middle);
            GD.Print($"  (at {spot.X:F0} {spot.Z:F0}: its drum {middle.Y - Natural(middle.ToGodot()):F1} m over the ground, tipped {Mathf.RadToDeg(MathF.Asin(along.Y)):F1} degrees across and {Mathf.RadToDeg(MathF.Asin(front.Y)):F1} nose up)");
            // (killed, one falls a metre and a half away from the pilot: stood that much nearer them, to lie before the blades)
            Vector3 pilot = Under(_game.Survivor.WorldFeet);
            var bodies = new[] { -half + 0.6f, 0f, half - 0.6f }.Select(at => (At: at, Who: Dead(Under(Ahead(at, 0.8f) - ((Ahead(at, 0.8f) - pilot) with { Y = 0f }).Normalized() * 1.5f)))).ToList();
            foreach (int x in _drive.Wait(90)) yield return x; // (lying still)
            float Off(Vector3 root) => N.Vector3.Dot(root.ToNumerics() - middle, along);
            float On(Vector3 root) => N.Vector3.Dot(root.ToNumerics() - middle, front);
            var growth = _game.Zone.Streamer.FloraNear(middle.ToGodot(), half + reach).Where(p => !SurfaceZone.IsBoulder(p.Kind) && !_game.Zone.Gone(p.Id)
                && MathF.Abs(Off(p.Root)) < half - 0.1f && On(p.Root) > 0.1f && On(p.Root) < reach - 0.2f).ToList();
            string Lies(Creature who) { N.Vector3 d = Carcass.At(_game.Zone, who).ToNumerics() - middle; return $"{N.Vector3.Dot(d, along):+0.0;-0.0} m across, {N.Vector3.Dot(d, front):F1} m ahead, {d.Y:F1} m up"; }
            string lay = string.Join("; ", bodies.Select(b => Lies(b.Who)));
            Vector3 beside = Under(middle.ToGodot() + front.ToGodot() * (half * 0.9f + 4f) + along.ToGodot() * half * 0.5f) + Vector3.Up * 3f;
            if (_shots != null)
            {
                foreach (int x in Frame(middle.ToGodot(), beside)) yield return x;
                Shot($"{id}-before.png");
                _game.Survivor.Sit(v);
            }
            if (timed)
            {
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
                foreach (int x in _drive.Wait(60)) yield return x; // (the window's own change over)
                _drawn = new List<double>();
                foreach (int x in _drive.Wait(240)) yield return x;
            }
            List<double> before = _drawn, driven = null;
            if (timed) GD.Print($"  (standing: {Went()})");
            foreach (int x in Press(v, "harvesters")) yield return x;
            if (_drawn != null) _drawn = new List<double>();
            _went.Clear();
            foreach (int x in Hold(60 * 4)) yield return x;
            List<double> during = _drawn?.ToList(); // (as long as the frames standing)
            if (timed) GD.Print($"  (mowing: {Went()})");
            foreach (int x in Hold(60 * 6)) yield return x;
            if (timed)
            {
                // (pushed on at 4 m/s, blades running, through what grows there: the rig has no engine of its own)
                int felled = v.Bar.Work.Felled;
                N.Vector3 from = v.Body.InParentPosition;
                _drawn = new List<double>();
                _went.Clear();
                foreach (int x in Hold(60 * 10, () => v.Body.InParentVelocity = front with { Y = 0f } * 4f + N.Vector3.UnitY * v.Body.InParentVelocity.Y)) yield return x;
                driven = _drawn.ToList();
                GD.Print($"  (driven {(v.Body.InParentPosition - from).Length():F0} m on, {v.Bar.Work.Felled - felled} plants mowed: {Went()})");
            }
            _drawn = null;
            v.Bar.Picked.Remove("harvesters");
            foreach (int x in _drive.Wait(10)) yield return x;
            var missed = bodies.Where(b => !b.Who.Removed).Select(b => $"the body at {b.At:+0.0;-0.0} m").ToList();
            int left = growth.Count(p => !_game.Zone.Gone(p.Id));
            string span = growth.Count > 0 ? $", from {growth.Min(p => Off(p.Root)):F1} to {growth.Max(p => Off(p.Root)):F1} m across it" : "";
            Check(missed.Count == 0 && left == 0, $"{id}, {2 * half:F0} m wide, takes the bodies before both ends of its drum and its middle{(missed.Count > 0 ? $", but not {string.Join(", ", missed)} (they lay {lay} from its drum's middle)" : "")}, and {growth.Count - left} of the {growth.Count} plants its sweep covers{span}");
            if (before != null)
            {
                static string Of(List<double> ms) => ms.Count == 0 ? "none" : $"middle {ms.Order().ElementAt(ms.Count / 2):F1}, slowest in twenty {ms.Order().ElementAt(ms.Count * 19 / 20):F1}, worst {ms.Max():F1} ms over {ms.Count} frames; past 16.7 ms: {string.Join(", ", ms.Select((m, i) => (Ms: m, At: ms.Take(i).Sum() / 1000.0)).Where(f => f.Ms > 16.7).Take(12).Select(f => $"{f.Ms:F0} at {f.At:F2} s"))}";
                GD.Print($"  frames standing: {Of(before)}");
                GD.Print($"  frames mowing:   {Of(during)}");
                GD.Print($"  mowing, driven:  {Of(driven)}");
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
            }
            foreach (int x in Frame(middle.ToGodot(), beside)) yield return x;
            Shot($"{id}-after.png");
            if (_game.Survivor.Seated != null) _game.Survivor.StandUp();
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
    }

    /// <summary>Each frame drawn while this is kept, ms from the one before.</summary>
    List<double> _drawn;
    /// <summary>Where those frames' time went, ms: the game's own and a physics tick's (the engine gives each second's worst), drawing on the processor and on the card.</summary>
    readonly List<(double Game, double Tick, double Cpu, double Gpu)> _went = new();

    string Went()
    {
        double Mid(Func<(double Game, double Tick, double Cpu, double Gpu), double> of) => _went.Count == 0 ? 0 : _went.Select(of).Order().ElementAt(_went.Count / 2);
        string s = $"each second's worst, game {Mid(w => w.Game):F1} and physics tick {Mid(w => w.Tick):F1}; drawing {Mid(w => w.Cpu):F1} on the processor and {Mid(w => w.Gpu):F1} on the card";
        _went.Clear();
        return s;
    }
    long _frame;

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        if (_frame != 0 && _drawn != null)
        {
            _drawn.Add(Stopwatch.GetElapsedTime(_frame, now).TotalMilliseconds);
            Rid view = GetViewport().GetViewportRid();
            _went.Add((Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0, Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0,
                RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu(), RenderingServer.ViewportGetMeasuredRenderTimeGpu(view)));
        }
        _frame = now;
    }

    /// <summary>
    /// Owner, 12 Dec: harvesters "kill and consume people and wildlife"; a mining laser does too, "but not as effective"; the drill
    /// "can kill people, wildelife and trees, but doesn't consume them or take their stuff". A person's body and a living animal are
    /// consumed by the harvester's blades, and a body by the laser's beam, the laser taking less. (A drill or laser on a living
    /// creature waits on its own set-up: this rig's downward tools ride 0.2 m off the ground, so nothing living stands in their reach.)
    /// </summary>
    IEnumerable<int> Consume(Catalogue cat, float g)
    {
        GD.Print("-- a hover rig kills and consumes --");
        WildlifePatch patch = _game.Zone.Wildlife;
        Species kind = patch.Fauna.Species.Where(s => !s.Flies && !s.Burrows && s.Figure == null && !s.Husk && s.Rig != RigKind.Swarm && s.Drops.Meat >= 2 && s.Body.Size <= 2.5f).MinBy(s => MathF.Abs(s.Body.Size - 0.8f)); // (a small one, under the harvester's blades)
        const float Heading = 0.7f;
        Vessel v = null;
        // (flat ground away from where the drills bored before)
        Vector3 spot = _play.FlatSpot(_game.Start, 70f, (float)Rolls.Of(nameof(Consume)).NextDouble() * MathF.Tau, span: 14f);
        foreach (int x in SetDown(Rig(cat, g), spot, Heading, got => v = got)) yield return x;
        if (v == null) yield break;
        bool Lying(object who) => _game.Zone.Loot.All.Any(l => l.Owner == who);
        // (on the ground as it stands: the drills and the laser have dug near the start, and the undug ground's height over a hole is air)
        string[] goods = { "iron-bar", "copper-wire" };
        int Count(Vessel on, params string[] ids) => ids.Sum(on.Storage.Count);

        // A person's body consumed where it lies by a rig's part; what came into core storage.
        IEnumerable<int> Body(Vessel on, string slot, Creature person, Action<int> took)
        {
            // (what the lens looks down on, should the body be missed: what its beam meets first, and how high the body's middle lies)
            Vector3 mid = Carcass.At(_game.Zone, person), lens = Middle(on, Laser);
            string below = _game.Arms.Sweep(lens.ToNumerics(), (lens + Vector3.Down * 15f).ToNumerics(), on, _game.Local.Id, 0f, out var met) ? $"{met.Kind} {met.Distance:F1} m down" : "nothing";
            float over = mid.Y - _game.Zone.Grounds.Top(mid.X, mid.Z), wide = new Vector2(mid.X - lens.X, mid.Z - lens.Z).Length();
            int had = Count(on, goods);
            foreach (int x in Press(on, slot)) yield return x;
            for (int t = 0; t < 60 * 6 && !person.Removed; t++) { _game.Controls.Primary = true; yield return 0; }
            _game.Controls.Primary = false;
            on.Bar.Picked.Remove(slot); // (let go)
            foreach (int x in _drive.Wait(10)) yield return x;
            int got = Count(on, goods) - had;
            Check(person.Removed && !Lying(person), $"by its {slot}, a person's body is consumed ({person.Removed}), nothing left lying ({!Lying(person)}): {got} of their 12 things into core storage{(person.Removed ? "" : $" (its middle {over:+0.00;-0.00} m over the ground, {wide:F1} m from under the lens; the lens's beam meets {below})")}");
            took(got);
        }

        // A living animal under a rig's part, killed and consumed; what came into core storage.
        IEnumerable<int> Beast(Vessel on, string slot, Vector3 at)
        {
            Creature beast = Put(kind, at);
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
            // (should it live: what a ray along the rig's line meets first, from 1.5 m short of the beast's middle, and how high that lies)
            Vector3 mid = Carcass.At(_game.Zone, beast), ahead = (on.ToWorld(-N.Vector3.UnitZ) - on.ToWorld(N.Vector3.Zero)).Normalized();
            string meets = beast.Removed ? "" : _game.Arms.Sweep((mid - ahead * 1.5f).ToNumerics(), (mid + ahead).ToNumerics(), on, _game.Local.Id, 0f, out var met)
                ? $"; the line to it meets {met.Kind} {met.Distance:F1} m on, its middle {mid.Y - _game.Zone.Grounds.Top(mid.X, mid.Z):+0.00;-0.00} m over the ground" : "; the line to it meets nothing";
            Check(died && beast.Removed && !Lying(beast), $"by its {slot}, a living {kind.Name} is killed ({died}) and consumed whole ({beast.Removed}), nothing left lying ({!Lying(beast)}): {got} meat and hide into core storage (health {beast.Health:F0}, harmed {on.Bar.Work.Harmed - harmed:F0}, size {kind.Body.Size:F1}, its middle {mid.DistanceTo(at):F1} m from where it was put{meets})");
        }

        // The harvester: a body, then an animal, before its blades.
        Vector3 blades = Under(v.ToWorld(new N.Vector3(0f, 0f, Nose(cat, "harvester-t1").Z - 1.1f))); // (0.6 m ahead of its working face)
        int bodyBlades = 0, bodyBeam = 0;
        Creature first = Dead(blades);
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in Body(v, "harvesters", first, n => bodyBlades = n)) yield return x;
        if (kind != null) foreach (int x in Beast(v, "harvesters", blades)) yield return x;

        // The mining laser: a body killed 20 m off, a second rig set down with its lens over it as it lies.
        Vector3 lensOff = (Middle(v, Laser) - v.Body.WorldPosition.ToGodot()) with { Y = 0f };
        Vector3 side = GalHack.Physics.MathX.Rotate(GalHack.Physics.MathX.Yaw(Heading), N.Vector3.UnitX).ToGodot();
        _game.Zone.Remove(v);
        Vector3 aside = Under(spot + side * 20f);
        Clear(aside, 6f); // (nothing standing over it)
        foreach (int x in Arrive(aside + side * 4f)) yield return x;
        Creature second = Dead(aside);
        foreach (int x in _drive.Wait(90)) yield return x; // (lying still)
        Vector3 lie = Carcass.At(_game.Zone, second);
        Vessel w = null;
        foreach (int x in SetDown(Rig(cat, g), Under(lie - lensOff), Heading, got => w = got)) yield return x;
        if (w == null) yield break;
        foreach (int x in Body(w, "lasers", second, n => bodyBeam = n)) yield return x;
        Check(bodyBlades == 12 && bodyBeam > 0 && bodyBeam < bodyBlades, $"a mining laser takes some of a body, less than a harvester ({bodyBeam} of 12 things, against {bodyBlades})");
        if (kind == null) GD.Print("  (no small walking animal with two meat or more on this world: the animals are not tried)");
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
    internal static Structure CommsBaseOf(Catalogue cat, string comms, bool pod)
    {
        var s = new Structure(cat) { Name = comms ?? "No comms", Mode = CoreMode.Base };
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-2, 1, -2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        foreach (var (cell, id) in new[] { (new Int3(2, 1, 2), "generator-t1"), (new Int3(0, 1, 2), "container-t1"), (new Int3(2, 1, -2), comms), (new Int3(0, 1, -2), pod ? "cryopod" : null) })
            if (id != null && Building.Place(s, cell, Building.Make(s, cat.Type(id)), Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"the base's {id}: {why}");
        CoreCraft.Bank(s, cat, Enumerable.Range(-2, 5).Select(x => new Int3(x, 1, 0)));
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>The comms' base (<see cref="CommsBaseOf"/>) set down at <paramref name="at"/>, charged and fuelled.</summary>
    Vessel CommsBase(Catalogue cat, string comms, Vector3 at, bool pod = false)
    {
        Structure s = CommsBaseOf(cat, comms, pod);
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
        float bearing = (float)Rolls.Of(nameof(Comms)).NextDouble() * MathF.Tau;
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
        // The far side of the wrapped world, the farthest anything on it can be (a straight-line 50 km would come round again).
        Vector3 across = at1 + new Vector3(z.Planet.Terrain.Width, 0f, z.Planet.Terrain.Height) * 0.5f;
        float round = z.NearestCopy(across, at1).DistanceTo(at1);
        bool far = _game.InComms(bases[1], z, across) == round <= metres && _game.InComms(bases[2], z, across) && _game.InComms(bases[3], z, across);
        Check(t1 && far, $"T1 reaches {(metres - 100f) / 1000f:F1} km and not {(metres + 100f) / 1000f:F1} km ({t1}); at the world's far side, {round / 1000f:F1} km round it, T2 and T3 do and T1 {(round <= metres ? "does" : "doesn't")} ({far})");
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

        // Auto-transmit: a base with comms T1 1.5 km and more from Home (the structure holding your home cryopod) sends its storage
        // there; switched off, it doesn't.
        Slice.Player.PodId? wasHome = _game.Local.Respawn.Home;
        Vessel home = CommsBase(cat, null, Out(1800f, MathF.PI), pod: true);
        bool flagged = _game.SetHome(_game.Local, home.Pods.Values.FirstOrDefault());
        Vessel isHome = _game.Home;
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
        Vector3 to = home.Body.WorldPosition.ToGodot();
        float apart = _game.Zone.NearestCopy(sender.Body.WorldPosition.ToGodot(), to).DistanceTo(to); // round the wrapped map, as comms reach
        Check(flagged && isHome == home && sent == 5 && unpowered == 0,
            $"auto-transmit across {apart / 1000f:F1} km by comms T1 to Home, the base holding the home cryopod (flagged {flagged}, Home {isHome?.Name ?? "none"}): {sent} of 5 stone there; switched off, {unpowered} of the next 5");
        foreach (Vessel v in bases.Append(home)) _game.Zone.Remove(v);
        _game.SetHome(_game.Local, wasHome is Slice.Player.PodId h ? _game.Pod(h) : null);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- A generated craft fitted with each part --------------------------------------------------------------------

    IEnumerable<int> Generated(Catalogue cat, float g)
    {
        GD.Print("-- a generated scout fitted with each part --");
        Structure scout = null;
        for (int seed = Rolls.Of(nameof(Generated)).Next(); scout == null; seed++) scout = SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed, g);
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
