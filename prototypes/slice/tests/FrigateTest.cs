using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GalHack.Arms;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The open bay frigate (T7.39) out of its blueprint and set down whole on flat ground by Creative's PLACE: no block refused, its field over the
/// bay's mouth, every drawn room airtight, its weight, lift, power and cargo beside the drawing's, and flown empty and with every hold full.
///
/// The drawn rooms and figures are FrigateTest.json, written by tools/frigate-wide/export.py with the blueprint.
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/FrigateTest.tscn
/// (-Window -Extra '--shots=dir': pictures from every side and in every room, in daylight, and no flight)
/// </summary>
public partial class FrigateTest : FocusScene
{
    protected override double WatchdogMinutes => 35;

    sealed record Drawn(string Name, int Deck, int[] Box);
    sealed record Figures(double Empty, double Craft, double Full, double LiftEmpty, double LiftFull, double Cargo, double PowerMW, double BankMW);
    sealed record Outline(string Name, int[] Box);
    sealed record Seen(string Name, float[] Stand, float[] Look);
    sealed record Drawing(Figures Figures, List<Outline> Craft, List<Drawn> Rooms, int Decos, List<string[]> Joined, List<Seen> Views);

    const float G = 9.81f;
    readonly string _shots = Arg("shots");
    Game.Game _game;
    Driver _drive;
    Drawing _drawn;
    Vessel _v;

    protected override IEnumerable<int> Scenario()
    {
        _drawn = JsonSerializer.Deserialize<Drawing>(File.ReadAllText(ProjectSettings.GlobalizePath("res://tests/FrigateTest.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        var cat = GameData.Shared.Catalogue;
        string text = File.ReadAllText(Arg("file") ?? GameData.Own("data/blueprints/frigate-wide.gbp")); // (--file=: a copy with a change to try, before it is drawn into the ship)
        Structure plan = Blueprint.Load(text, cat, out List<string> errors);
        if (!Check(plan != null && errors.Count == 0, $"the blueprint loads, no block refused{(errors.Count > 0 ? $": {errors.Count}, {string.Join("; ", errors.Take(6))}" : $" ({plan?.BlockCount} blocks)")}")) yield break;
        string saved = Blueprint.Save(plan), again = Blueprint.Save(Blueprint.Load(saved, cat, out _));
        Check(saved == again && saved.Contains("\nfield "), "saved, loaded and saved again it is the same file, its field in it");
        plan.DirtyChunks.Clear();

        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the ship");
        Quiet(_game);
        _game.Mode = GameMode.Creative;
        string why = null;
        foreach (int x in new Playthrough(_game).PlaceWhole(TestRows.Ours(plan), (v, refused) => (_v, why) = (v, refused), Arg("rooms") != null || _shots != null ? 0.1f : 0.5f)) yield return x; // (pictures ask for flatter ground)
        if (!Check(_v != null, $"set down whole by Creative's PLACE{(_v == null ? $": {why}" : "")}")) yield break;
        float placed = _v.Body.WorldPosition.Y;
        _v.Controller?.Wake(_v.Body);
        foreach (int x in _drive.Wait(300)) yield return x;
        float tilt = Mathf.RadToDeg(MathF.Acos(Math.Clamp(MathX.Up(_v.Body.WorldRotation).Y, -1f, 1f)));
        var (gaps, belly) = Feet("as PLACE set it down");
        foreach (int x in FootView(gaps)) yield return x;
        Check(_v.Structure.BlockCount == plan.BlockCount && tilt < 3f && (gaps.Max() <= LandingGear.Touch || belly <= LandingGear.Touch),
            $"PLACE leaves it whole and standing, every foot within {LandingGear.Touch} m of the ground, or its hull, which lets it down no further (LandingTest's rule: the widest gap {gaps.Max():F2} m, its hull {belly:F2} m over the ground; {_v.Structure.BlockCount} of {plan.BlockCount} blocks, {placed - _v.Body.WorldPosition.Y:F2} m lower, leaning {tilt:F1}°, its legs {(_v.Controller?.Gear?.Attached == true ? "attached" : "not attached")})");

        _v.Storage.Add(_v.Power.Rules.Fuels[^1].Id, 200); // STAGING: fuel and a full bank
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (Arg("part") == "ramp")
        {
            foreach (int x in Sun(true)) yield return x;
            _game.ClockScale = 0;
            Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 90f); // STAGING: the trees and boulders round it felled, for the walk and the pictures
            _game.Mode = GameMode.Survival;
            foreach (int x in Board("placed")) yield return x;
            foreach (int x in Flight("empty")) yield return x;
            foreach (int x in Board("landed")) yield return x;
            foreach (int x in Lamps()) yield return x;
            if (_shots != null) foreach (int x in Outside()) yield return x;
            yield break;
        }
        if (Arg("part") == "decos")
        {
            foreach (int x in Decos()) yield return x;
            yield break;
        }
        if (Arg("part") == "crawl")
        {
            if (_shots != null) { foreach (int x in CrawlViews()) yield return x; yield break; }
            foreach (int x in LiftPane()) yield return x;
            foreach (int x in Crawl()) yield return x;
            yield break;
        }
        if (Arg("part") == "roof")
        {
            foreach (int x in _shots != null ? RoofViews() : Arg("case") == "space" ? RoofInSpace() : Roof()) yield return x;
            yield break;
        }
        if (Arg("part") is "doors" or "airlock")
        {
            foreach (int x in Arg("part") == "doors" ? Doors() : AirlockWays()) yield return x;
            yield break;
        }
        if (Arg("part") == "walk")
        {
            foreach (int x in Arg("case") == "rooms" ? RoomWalk() : Arg("case") == "bay" ? BayWalk() : HoldWalk()) yield return x;
            yield break;
        }
        if (Arg("part") == "use")
        {
            foreach (int x in Use()) yield return x;
            yield break;
        }
        if (Arg("part") == "crew")
        {
            foreach (int x in Pane()) yield return x;
            foreach (int x in Crew()) yield return x;
            yield break;
        }
        if (Arg("part") is "built" or "proof" or "rooms")
        {
            if (Arg("save") is string to) { File.WriteAllText(to, BlueprintLibrary.Text(_v.Structure, "Frigate, open bay")); GD.Print($"SAVED {to}"); }
            if (Arg("part") == "proof") foreach (int x in Decos()) yield return x; // (what is built after it is the ship that came back out of its file)
            if (Arg("rooms") is string rooms)
            {
                if (Arg("places") is string places) { foreach (int x in Places(places, rooms)) yield return x; yield break; }
                foreach (int x in Rooms(rooms)) yield return x;
                if (Arg("only") == null) foreach (int x in Spots(rooms)) yield return x;
                if (Arg("only") is not string some || some.Split(',').Contains("boards")) foreach (int x in Boards(rooms)) yield return x;
            }
            if (Arg("part") != "rooms") foreach (int x in Built()) yield return x;
            if (Arg("part") == "proof")
            {
                foreach (int x in LiftPane()) yield return x;
                foreach (int x in Crawl()) yield return x;
                foreach (int x in Roof()) yield return x;
                foreach (int x in Use()) yield return x;
            }
            yield break;
        }
        foreach (int x in Air()) yield return x;
        if (_shots == null) foreach (int x in Pane()) yield return x;
        Weigh("empty", _drawn.Figures.Empty, _drawn.Figures.LiftEmpty);
        if (_shots != null) { foreach (int x in Pictures()) yield return x; yield break; }

        _game.Mode = GameMode.Survival;
        foreach (int x in Flight("empty")) yield return x;
        // STAGING: every hold filled to the brim with iron plates, four kilograms to a storage unit where the drawing counts one: so it is held against the drawn ship and what was put in it.
        var steel = _game.Zone.Data.Items.Item("iron-plate");
        int n = _v.Storage.Add(steel.Id, (int)(_v.Storage.FreeSu / steel.VolumeSu));
        foreach (int x in _drive.Wait(30)) yield return x;
        double full = _drawn.Figures.Empty + _v.Storage.Count(steel.Id) * steel.MassKg / 1000.0;
        GD.Print($"  (set-up: {n} {steel.Id} put in its holds: {_v.Storage.UsedSu:F0} of {_v.Storage.CapacitySu:F0} SU)");
        Weigh("with every hold full", full, _drawn.Figures.LiftEmpty * _drawn.Figures.Empty / full);
        foreach (int x in Flight("with every hold full")) yield return x;
    }

    /// <summary>A point given in the blueprint's cells (cell middles on whole numbers), in the world.</summary>
    Vector3 At(float x, float y, float z) => _v.ToWorld(new N.Vector3(x, y, z) * _v.Structure.Grid.CellSize);

    // ---- Air -----------------------------------------------------------------------------------------

    static IEnumerable<Int3> Cells(int[] b)
    {
        for (int x = b[0]; x <= b[1]; x++) for (int y = b[2]; y <= b[3]; y++) for (int z = b[4]; z <= b[5]; z++) yield return new Int3(x, y, z);
    }

    /// <summary>The drawn rooms with any of their open cells in no sealed room.</summary>
    List<string> Leaking()
    {
        RoomReport r = _v.Rooms;
        return _drawn.Rooms.Where(d => Cells(d.Box).Any(c => !_v.Structure.TryGetBlock(c, out _, out _) && r.At(c) is not { Sealed: true })).Select(d => d.Name).ToList();
    }

    IEnumerable<int> Air()
    {
        ForceField f = _v.Structure.Fields.SingleOrDefault();
        for (int i = 0; i < 600 && f is { Holding: false }; i++) yield return 0;
        int emitters = f == null ? 0 : Enumerable.Range(0, 4).Count(i => _v.Structure.TryGetBlock(f.Corner(i), out _, out Block b) && _v.Structure.TypeOf(b).Function == "field-emitter");
        if (!Check(f is { Holding: true } && f.Width * f.Height == 400 && emitters == 4, $"its field stands over the bay's mouth ({f?.Width} by {f?.Height}, {f?.Tier}, strength {f?.Strength:F0}, holding {f?.Holding}, {emitters} emitters in its corners)")) yield break;
        var leak = Leaking();
        Check(leak.Count == 0, $"with the field on all {_drawn.Rooms.Count} rooms hold their air{Said(leak)}");
        int inside = _v.Rooms.Sealed.Sum(r => r.Cells.Count);
        Check(_v.AirLevel >= 1 - 1e-9, $"its life support airs them in full ({_v.LifeSupportAir:F0} m³ for {inside} m³ sealed, air {_v.AirLevel:P0})");
        _game.Fields.TimeScale = 0f; // STAGING: no regrowth while it is looked at
        ForceFields.Hit(_v, f, 1e9f);
        foreach (int x in _drive.Wait(30)) yield return x;
        leak = Leaking();
        Check(!f.Holding && leak.SequenceEqual(new[] { "Open bay" }), $"with the field down only the bay loses its air{Said(leak)}");
        _game.Fields.TimeScale = 1f;
        // Its tier's own rule: down for its delay, then growing back over its regrowth, holding air from the first of it. The limit is when it is whole again.
        var tier = _game.Zone.Data.Rules.ForceFields.TierOf(f.Tier);
        int whole = Regrowth(f), up = -1, air = -1;
        float early = 0f;
        for (int i = 0; i <= whole && air < 0; i++)
        {
            if (f.Holding && up < 0) (up, early) = (i, f.Strength);
            if (up >= 0 && Leaking().Count == 0) air = i;
            else yield return 0;
        }
        string At60(int n) => n < 0 ? "never" : $"{n / (float)Engine.PhysicsTicksPerSecond:F2} s";
        Check(up >= 0 && air >= 0, $"the field grows back and the bay holds its air again: holding after {At60(up)} (strength {early:F0}), all rooms' air held after {At60(air)}; its tier's rule {tier.RegrowDelay} s down, then {tier.RegrowSeconds} s to its whole {tier.Strength:F0}{Said(Leaking())}");
    }

    /// <summary>
    /// The bay empty of air and one pane of the gallery's glass shot out: the rooms behind a shut door keep their own air. The gallery and what stands
    /// open to it lose theirs. Then the same with a pane of the lift's shaft (owner, 23 Dec: hangar-facing glass along it): its doors keep every
    /// deck's air, so only the bay and the shaft lose theirs. Each pane is put back after.
    /// </summary>
    IEnumerable<int> Pane()
    {
        foreach (int x in GalleryPane()) yield return x;
        foreach (int x in LiftPane()) yield return x;
    }

    IEnumerable<int> GalleryPane()
    {
        int[] b = _drawn.Rooms.Single(r => r.Name == "Bay gallery").Box;
        Int3 pane = Cells(new[] { b[0], b[1], b[2] + 1, b[2] + 1, b[4] - 1, b[4] - 1 }).FirstOrDefault(c => _v.Structure.TryGetBlock(c, out _, out Block g) && _v.Structure.TypeOf(g).Transparent);
        var leak = new List<string>();
        foreach (int x in Smashed(pane, "the gallery has glass on the bay", leak)) yield return x;
        if (leak.Count == 0) yield break;
        var keep = new[] { "Bridge", "Bridge landing", "Cabin 1", "Cabin 2", "Cabin 3", "Cabin 4", "Cabin passage", "Medbay", "Core room" };
        Check(leak.Contains("Bay gallery") && !leak.Any(keep.Contains),
            $"with the bay empty and a gallery pane broken the bridge, the cabins, the medbay and the core room keep their own air ({leak.Count} of {_drawn.Rooms.Count} rooms lose theirs: {string.Join(", ", leak)}; "
            + $"{_drawn.Rooms.Count - leak.Count} keep it: {string.Join(", ", _drawn.Rooms.Select(d => d.Name).Except(leak))})");
    }

    IEnumerable<int> LiftPane()
    {
        int[] b = _drawn.Rooms.Single(r => r.Name == "Grav shaft 2").Box;
        Int3 pane = Cells(new[] { b[0], b[1], b[2] + 1, b[2] + 1, b[4] - 1, b[4] - 1 }).FirstOrDefault(c => _v.Structure.TryGetBlock(c, out _, out Block g) && _v.Structure.TypeOf(g).Transparent);
        var leak = new List<string>();
        foreach (int x in Smashed(pane, "the lift's shaft has glass on the bay", leak)) yield return x;
        if (leak.Count == 0) yield break;
        Check(leak.All(r => r == "Open bay" || r.StartsWith("Grav shaft")) && leak.Count == 4, $"with the bay empty and a pane of the lift's shaft broken only the bay and the shaft lose their air{Said(leak)}");
    }

    /// <summary>The longest a broken field may take to be whole again, ticks: its tier's delay, then its regrowth.</summary>
    int Regrowth(ForceField f)
    {
        var tier = _game.Zone.Data.Rules.ForceFields.TierOf(f.Tier);
        return (int)((tier.RegrowDelay + tier.RegrowSeconds) * Engine.PhysicsTicksPerSecond) + 1;
    }

    /// <summary>The bay's field down and one pane broken: the rooms that have no air (<paramref name="leak"/>, none if there is no pane to break). Then the pane put back and the field up again.</summary>
    IEnumerable<int> Smashed(Int3 pane, string has, List<string> leak)
    {
        ForceField f = _v.Structure.Fields.SingleOrDefault();
        bool glass = _v.Structure.TryGet(pane, out Block was) && _v.Structure.TypeOf(was).Transparent;
        if (!Check(glass && f != null, $"{has} ({(glass ? $"a pane at {pane}" : "none found")})")) yield break;
        _game.Fields.TimeScale = 0f; // STAGING: no regrowth while it is looked at
        ForceFields.Hit(_v, f, 1e9f);
        foreach (int x in _drive.Wait(30)) yield return x;
        _v.Hits.Shot(pane, At(pane.X, pane.Y, pane.Z - 0.5f).ToNumerics(), N.Vector3.Transform(-N.Vector3.UnitZ, _v.Body.WorldRotation), 1e6f, DamageType.Kinetic, wear: true); // STAGING: one shot that breaks it
        for (int i = 0; i < 120 && _v.Structure.Has(pane); i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(!_v.Structure.Has(pane) && !f.Holding, $"one shot breaks the pane at {pane}, the bay's field down");
        leak.AddRange(Leaking());
        _v.Structure.Set(pane, was); // STAGING: the pane put back, and the field let grow
        _game.Fields.TimeScale = 1f;
        int most = Regrowth(f), waited = 0; // (a room that leaks for another reason fails here by the field's own rule, not after minutes)
        for (; waited <= most && !(f.Holding && Leaking().Count == 0); waited++) yield return 0;
        List<string> leaking = Leaking();
        Check(leaking.Count == 0, $"the pane put back and the field up again, every room holds its air{Said(leaking)}{(waited > most ? $" (looked at for {most / (float)Engine.PhysicsTicksPerSecond:F0} s, its tier's whole regrowth; holding {f.Holding})" : "")}");
    }

    // ---- Decos ---------------------------------------------------------------------------------------

    /// <summary>The ship in use: people and craft in the bay, its mining laser on its own bar, then every turret from the gunners' chairs.</summary>
    IEnumerable<int> Use()
    {
        _game.ClockScale = 1;
        _game.Mode = GameMode.Survival;
        Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 90f); // STAGING: the trees and boulders round it felled, for the craft and the laser
        N.Vector3 placed = _v.Body.WorldPosition; // (where PLACE left it: the laser and the crew fly it off again)
        float heading = MathX.Heading(_v.Body.WorldRotation);
        _asPlaced = _v.Body.InParentRotation;
        string only = Arg("only"); // one of them alone, quickly: a craft's name, laser, or stick
        if (only == "stick")
        {
            foreach (int x in Stick(placed, heading)) yield return x;
            yield break;
        }
        if (only != "laser") foreach (int x in Bay(only, placed, heading)) yield return x;
        if (only is null or "laser") foreach (int x in Laser()) yield return x;
        if (only == null) foreach (int x in Crew()) yield return x;
        if (only == null) foreach (int x in Stick(placed, heading)) yield return x; // last: until T4.5 it drags the ship into the ground
    }

    /// <summary>A craft on its stand in the bay, fuelled, a sleeper in its pilot's chair.</summary>
    IEnumerable<int> Parked(string name, string file, Action<Vessel> got)
    {
        Structure s = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own($"data/blueprints/{file}.gbp")), GameData.Shared.Catalogue, out _));
        var (lo, _) = s.Bounds();
        int[] box = _drawn.Craft.FirstOrDefault(o => o.Name == name)?.Box; // (the Shuttle takes the middle, where the fighter's outline is)
        Vector3 at = box != null ? At(box[0] - lo.X, box[2] - 0.5f, box[4] - lo.Z) : At(0f, 1.5f, -32f - lo.Z);
        Vessel c = Vessel.Spawn(_game.Zone, s, at.ToNumerics() + N.Vector3.UnitY * 1.5f, MathX.Heading(_v.Body.WorldRotation), landed: true); // STAGING: parked, fuelled, its pilot in the chair
        float feet = c.Body.Shape.FeetBelowOrigin;
        if (c.Spec != null) foreach (var g in c.Spec.LandingGear) feet = MathF.Max(feet, -g.Position.Y + g.Length);
        c.Controller.PlaceLanded(c.Body, at.ToNumerics() + MathX.Up(_v.Body.WorldRotation) * (feet + 0.02f), MathX.Heading(_v.Body.WorldRotation));
        c.Body.InParentRotation = _v.Body.WorldRotation; // (in orbit she lies any way up)
        c.Storage.Add(c.Power.Rules.Fuels[^1].Id, 40);
        c.Power.ChargeMJ = c.Power.CapacityMJ;
        foreach (int x in _drive.Wait(60)) yield return x;
        bool sat = Check(_game.Survivor.Sit(c), $"a sleeper sits in the {name}, parked in the bay");
        foreach (int x in _drive.Wait(60)) yield return x;
        if (sat) got(c); else _game.Zone.Remove(c);
    }

    /// <summary>What hangs from the bay's ceiling (its lamps, its rib) over a craft standing on its legs there, and over its straight way to the field, by the blocks: which, and how far over the craft's own top in that line.</summary>
    string Room(Vessel c)
    {
        var tops = new Dictionary<int, float>(); // across the bay, m: the craft's highest point in that metre
        float aft = float.NegativeInfinity;
        foreach (var (cell, _) in c.Structure.Cells())
        {
            N.Vector3 p = MathX.Unrotate(_v.Body.WorldRotation, c.ToWorld(StructureBridge.CellCenter(c.Structure, cell)).ToNumerics() - At(0f, 0f, 0f).ToNumerics());
            int x = (int)MathF.Round(p.X);
            tops[x] = MathF.Max(tops.GetValueOrDefault(x, float.NegativeInfinity), p.Y + 0.5f);
            aft = MathF.Max(aft, p.Z + 0.5f);
        }
        var over = _v.Structure.Cells().Where(k => k.pos.Y is 10 or 11 && k.pos.Z > -34 && k.pos.Z < aft && tops.ContainsKey(k.pos.X)).Select(k => (k.pos, Id: _v.Structure.TypeOf(k.block).Id, Clear: k.pos.Y - 0.5f - tops[k.pos.X])).OrderBy(k => k.Clear).ToList();
        return over.Count == 0 ? "nothing hangs there" : $"{over.Count} hang there ({string.Join(", ", over.GroupBy(o => o.Id).Select(g => $"{g.Count()} {g.Key}"))}), counted as whole metres the lowest leaves {over[0].Clear:F2} m over it ({over[0].Id} {over[0].pos})";
    }

    /// <summary>
    /// A craft that touches the bay's ceiling comes free again when its pilot flies on, and the ship is never parked on it nor moved by it: the Shuttle lifted
    /// into the ceiling, let go of, then flown on, with the ship as PLACE left it, stood on its legs, hovering, and in orbit (the last two with nobody at its
    /// controls and a second sleeper aboard; --case=placed, legs, hover or orbit runs one, or several with commas). Each half second it prints what holds the two: the gear leg by leg, the controllers, who is parked on whom, the lift left, and what each hull is on.
    /// Waits for T4.5: the ceiling coming down on the Shuttle counts as the ship standing on it, so the whole ship is parked on the Shuttle.
    /// </summary>
    IEnumerable<int> Stick(N.Vector3 placed, float heading)
    {
        string[] cases = Arg("case")?.Split(',') ?? new[] { "placed", "legs", "hover", "orbit" };
        if (cases.Contains("placed"))
        {
            PutBack(placed, heading); // STAGING: put back where PLACE left it, as whatever came before may have left it in the air
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (int x in Knock("the ship as PLACE left it", false)) yield return x;
        }
        if (cases.Contains("legs"))
        {
            foreach (int x in Settled(placed, heading)) yield return x;
            foreach (int x in Knock("the ship on its legs", true)) yield return x;
        }
        if (!cases.Contains("hover") && !cases.Contains("orbit")) yield break;

        Slice.Player.Sleeper second = null;
        Vector3 beside = _game.Survivor.WorldFeet;
        _v.Controller.Place(_v.Body, placed + N.Vector3.UnitY * 500f, heading); // STAGING: 500 m up over where it stood, flying, nobody at its controls
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(180)) yield return x;
        if (cases.Contains("hover"))
        {
            foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), beside, s => second = s)) yield return x;
            second.Body.PlaceAboard(_v, new N.Vector3(6f, 1.55f, -11f));
            foreach (int x in _drive.Wait(60)) yield return x;
            Check(second.Body.Aboard == _v && _v.Body.DockedTo == null && !_v.Controller.Frozen && _v.Powered && _v.Body.WorldPosition.Y - placed.Y > 490f && _v.Body.WorldVelocity.Length() < 0.1f,
                $"staged: the ship hovers with nobody at its controls and a second sleeper aboard ({_v.Body.WorldPosition.Y - placed.Y:F1} m up, {_v.Body.WorldVelocity.Length():F2} m/s, powered {_v.Powered}, aboard {second.Body.Aboard == _v})");
            foreach (int x in Knock("the ship hovering", false, second)) yield return x;
        }
        if (!cases.Contains("orbit")) yield break;

        if (second != null) _drive.Harness.MoveSleeper(second, _game.Zone, beside); // (left on the ground for the climb)
        foreach (int x in ToSpace(placed + N.Vector3.UnitY * 500f, heading)) yield return x; // (level again, whatever the last knock did)
        if (!_game.InOrbit) yield break;
        _game.Survivor.PlaceAboard(_v, new N.Vector3(0f, 1.55f, -12f));
        Vector3 off = At(60f, 0f, 0f);
        if (second == null) foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), off, s => second = s)) yield return x;
        else _drive.Harness.MoveSleeper(second, _game.Zone, off);
        second.Body.PlaceAboard(_v, new N.Vector3(6f, 1.55f, -11f));
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(second.Body.Aboard == _v && _v.Body.DockedTo == null && !_v.Controller.Frozen && _v.Powered && _game.InOrbit && _v.Body.WorldVelocity.Length() < 0.1f,
            $"staged: the ship is still in orbit, as she came, her up {MathF.Acos(Math.Clamp(MathX.Up(_v.Body.WorldRotation).Y, -1f, 1f)) * 57.3f:F0}° from the zone's, with nobody at its controls and a second sleeper aboard ({_v.Body.WorldVelocity.Length():F2} m/s, powered {_v.Powered}, aboard {second.Body.Aboard == _v})");
        foreach (int x in Knock("the ship in orbit, as she came", false, second)) yield return x;
        _v.Controller.Place(_v.Body, _v.Body.WorldPosition, 0f); // STAGING: still again, and turned so her up is the zone's: a pilot may point her any way
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(second.Body.Aboard == _v && _v.Body.DockedTo == null && !_v.Controller.Frozen && _v.Body.WorldVelocity.Length() < 0.1f && MathX.Up(_v.Body.WorldRotation).Y > 0.99f, "staged: the ship is still in orbit, turned so her up is the zone's");
        foreach (int x in Knock("the ship in orbit, her up the zone's", false, second)) yield return x;
    }

    IEnumerable<int> Knock(string how, bool legs, Slice.Player.Sleeper second = null)
    {
        Vessel c = null;
        foreach (int x in Parked("Shuttle", "shuttle", v => c = v)) yield return x;
        if (c == null) yield break;
        new Pilot(_game, _drive).Seated();
        LandingGear gear = _v.Controller.Gear;
        bool Ground() { gear.Probe(_game.Zone.Physics, _v.Body); return gear.FootFound.All(f => f); }
        for (int i = 0; i < 60 * 20 && second == null && !Ground(); i++) yield return 0; // (the ground under its far legs is there to stand on once somebody is near)
        if (second == null) GD.Print($"  (measured: {how}, ground found under {gear.FootFound.Count(f => f)} of its {gear.Count} feet, the nearest {gear.FootAltitude:F2} m over it, its gear holding {gear.Attached})");
        if (legs) Check(gear.Attached && _v.Controller.Frozen, $"staged: the ship stands on its legs, at rest as the game settled it (holding {gear.Attached}, at rest {_v.Controller.Frozen})");
        N.Vector3 from = c.Body.WorldPosition, ship = _v.Body.WorldPosition;
        string Who(GalHack.Physics.Body b) => b == null ? "nothing" : b == c.Body ? "the Shuttle" : b == _v.Body ? "the frigate" : b.Kind.ToString();
        string Legs(Vessel v) => v.Controller.Gear is not LandingGear g ? "no gear" : $"gear holding {g.Attached} (out {g.Extension:F1}): " + string.Join(", ", Enumerable.Range(0, g.Count).Select(i => $"leg {i} {(g.Touching(i) ? "on" : "off")} {(g.FootFound[i] ? g.FootBody[i] == null ? "the ground" : Who(g.FootBody[i]) : "nothing")}{(g.FootFound[i] ? $" {v.Body.WorldPoint(g.Leg(i).Hip).Y - g.FootGround[i].Y - g.Leg(i).Length:F2} m under its foot" : "")}"));
        string How(Vessel v, N.Vector3 was) => $"moved {v.Body.WorldPosition - was:F2}, at {v.Body.WorldVelocity:F1} m/s, turning {v.Body.WorldAngularVelocity.Length() * 57.3f:F1}°/s, leaning {MathF.Acos(Math.Clamp(MathX.Up(v.Body.WorldRotation).Y, -1f, 1f)) * 57.3f:F1}°, landed {v.Controller.Parked}, frozen {v.Controller.Frozen}, settling {v.Controller.Settling}, held {v.Controller.Held}, asleep {v.Body.Asleep}, on a floor {v.Body.OnFloor}, underfoot {Who(v.Body.Underfoot)}, hull rests on {Who(v.Controller.RestsOn)}, parked on {Who(v.Body.DockedTo)}, carries {v.Body.Carried / 1000f:F0} t over its own {v.Body.Mass / 1000f:F0} t, can lift off {v.Controller.Stats.CanLiftOff}";
        N.Vector3 gone = N.Vector3.Zero; // (afloat, by her own speed: an orbit's zone carries all in it along with its body)
        int whole = _v.Structure.BlockCount, since = 0;
        long ran = _v.Controller.SimulatedTicks;
        float hull = _v.Body.Integrity;
        bool knocked = false, free = false;
        string parked = null, out_ = null, touched = "never touched";
        string stands = null; // how the ship stood as the last tick ended: a touch has woken it by the time it is told of
        void Stands() => stands = $"{(_v.Controller.Frozen ? "landed, at rest" : _v.Controller.Parked ? "landed, awake" : "in the air")}, its gear holding {gear.Attached}, the nearest foot {gear.FootAltitude:F2} m over the ground";
        Stands();
        float moved = 0f, load = 0f, spin = 0f;
        // Afloat, what a knock may give her: the Shuttle's mass times its closing speed over her own, twice that if it bounces clean off, and as much again
        // for one tick of its own lift, as the closing speed is a tick old. Her speed is taken from just before each knock to her most before the next.
        float most = 0f, worst = float.NegativeInfinity, gained = 0f, may = 0f, closing = 0f;
        N.Vector3 before = N.Vector3.Zero, last = N.Vector3.Zero;
        void Hit(ImpactInfo hit)
        {
            if (!(hit.Body == c.Body && hit.Other == _v.Body || hit.Body == _v.Body && hit.Other == c.Body)) return;
            if (!knocked) touched = $"at the first touch it was {stands}";
            knocked = true;
            before = last;
            closing = hit.Speed;
            most = 2f * c.Body.Mass / _v.Body.Mass * (hit.Speed + c.Stats.Accel(ShipHandling.Handling.Direction.Up) / 60f);
        }
        N.Vector3 Aboard() => MathX.Unrotate(_v.Body.WorldRotation, c.Body.WorldPosition - _v.Body.WorldPosition);
        _game.Zone.Physics.Impact += Hit;
        float tail = c.Structure.Bounds().Item2.Z + 0.5f;
        foreach (var (what, key, ticks) in new (string, Key?, int)[] { ("standing", null, 30), ("SPACE", Key.Space, 180), ("nothing", null, 180), ("W", Key.W, second == null ? 300 : 900), ("CTRL, down", Key.Ctrl, 300), ("nothing again", null, 120), ("SPACE again", Key.Space, 120) })
        {
            if (free) break;
            _game.Controls.ReleaseAll();
            if (key is Key k) _game.Controls.Hold(k);
            N.Vector3 was = Aboard();
            for (int t = 0; t < ticks && !(free && (second == null || out_ != null)); t++)
            {
                if (t % (what == "SPACE" ? 10 : 30) == 0)
                {
                    GD.Print($"  (stick, {how}: {what} {t / 60f:F1} s: SHUTTLE {How(c, from)}; asked {c.Flight.Input.Move:F1}, thrust {((IFlightRules)c.Flight).AnyThrust}, lift {c.Stats.Accel(ShipHandling.Handling.Direction.Up):F1} and forward {c.Stats.Accel(ShipHandling.Handling.Direction.Forward):F1} m/s², {-Aboard().Z:F1} m along the ship to its bow and {Aboard().Y:F2} m up it, says {c.Controller.ConsoleMessage ?? "nothing"}; {Legs(c)})");
                    GD.Print($"  (stick, {how}: {what} {t / 60f:F1} s: FRIGATE {How(_v, ship)}; her engines ran {_v.Controller.SimulatedTicks - ran} of the last {since} ticks{(_v.Controller.SimulatedTicks == ran ? ", no lift" : $", carrying {_v.Flight.Lifting[(int)ShipHandling.Handling.Direction.Up] * _v.Stats.Thrust[(int)ShipHandling.Handling.Direction.Up]:F0} kN of her {_v.Stats.Weight:F0} kN")}; {Legs(_v)})");
                }
                if (t % (what == "SPACE" ? 10 : 30) == 0) (ran, since) = (_v.Controller.SimulatedTicks, 0);
                yield return 0;
                since++;
                if (_v.Body.DockedTo == c.Body) parked ??= $"{what} {t / 60f:F1} s";
                gone += _v.Body.WorldVelocity / 60f;
                moved = MathF.Max(moved, (second == null ? _v.Body.WorldPosition - ship : gone).Length());
                last = _v.Body.WorldVelocity;
                if (!knocked) Stands();
                float gain = (last - before).Length();
                if (knocked && gain - most > worst) (worst, gained, may) = (gain - most, gain, most);
                load = MathF.Max(load, c.Body.Carried);
                spin = MathF.Max(spin, _v.Body.WorldAngularVelocity.Length() * 57.3f);
                free |= what == "W" && (Aboard() - was).Length() > 3f;
                if (what == "W" && out_ == null && Aboard().Z + tail < -34.5f) out_ = $"{t / 60f:F1} s"; // (its tail past the field)
            }
        }
        _game.Controls.ReleaseAll();
        float drift = 0f; // (at rest: under 0.02 m/s, our own figure)
        if (second != null)
            for (int t = 0; t < 60 * 10; t++) // (her engines bring her to rest, and she stays: the last five seconds)
            {
                yield return 0;
                gone += _v.Body.WorldVelocity / 60f;
                if (t >= 60 * 5) drift = MathF.Max(drift, _v.Body.WorldVelocity.Length());
            }
        _game.Zone.Physics.Impact -= Hit;
        if (second != null) GD.Print($"  (measured: {how}: W took the Shuttle {(out_ == null ? "NOT out through the field" : $"out through the field in {out_}")}; the ship moved {moved:F2} m at most, turned at {spin:F2}°/s at most, and is now at {_v.Body.WorldVelocity.Length():F2} m/s, {gone.Length():F2} m from where it was, frozen {_v.Controller.Frozen}, {_v.Structure.BlockCount} of {whole} blocks, hull {_v.Body.Integrity:F0} of {hull:F0}; the Shuttle at {Aboard():F1} in it; the second sleeper aboard {second.Body.Aboard == _v})");
        string whom = $"at the end the ship is parked on {Who(_v.Body.DockedTo)}, the Shuttle on {Who(c.Body.DockedTo)}";
        Check(knocked && free && parked == null && load == 0f,
            $"{how}: a craft that touches the bay's ceiling comes free again when its pilot flies on, and the ship is never parked on it (touched {knocked}, W {(free ? "flew it on" : "did nothing")}, the ship {(parked == null ? "never parked on it" : $"parked on it from {parked}")}, {load / 1000f:F0} t counted on it at most, it says {c.Controller.ConsoleMessage ?? "nothing"}; {whom})");
        if (second == null)
            Check(knocked && moved < 0.01f, $"{how}: the ship isn't moved by a craft that touches its bay's ceiling (moved {moved:F3} m at most, the limit 0.01 m: the push is under half of what a landed ship's weight gives in a tick; {touched}; {whom})");
        else
            Check(knocked && worst <= 0f && drift < 0.02f, $"{how}: a craft that touches its bay's ceiling gives the ship no more speed than its knock can, and she comes to rest and stays (the most against its limit: {gained:F3} m/s of {may:F3}, the limit twice the Shuttle's {c.Body.Mass / 1000f:F0} t over her {_v.Body.Mass / 1000f:F0} t times its closing speed and a tick of its lift; the last knock closed at {closing:F1} m/s; in the last five seconds {drift:F3} m/s at most, our own figure for at rest 0.02; {whom})");
        _game.Survivor.StandUp();
        _game.Survivor.PlaceAboard(_v, new N.Vector3(0f, 1.55f, -12f));
        _game.Zone.Remove(c); // STAGING: the Shuttle gone, for what comes next
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>How far a craft is lifted off the bay's floor to leave it, m.</summary>
    const float Low = 0.45f;

    /// <summary>A point of the plan (x to starboard, up, z from the stern to the bow, m) in the world.</summary>
    Vector3 Plan(float x, float y, float z) => At(x - 0.5f, y - 0.5f, 13.5f - z);

    N.Quaternion _asPlaced; // (leaning as PLACE stood it: put back level at that height, it would hang over its slope)

    /// <summary>The ship back where PLACE left it, at rest and leaning as it did.</summary>
    void PutBack(N.Vector3 placed, float heading)
    {
        _v.Controller.PlaceLanded(_v.Body, placed, heading);
        _v.Body.InParentRotation = _asPlaced;
        _v.Binding.Teleport();
    }

    /// <summary>
    /// STAGING: the ship put back where PLACE left it, knocked awake as any touch wakes it, and left to come to rest by the game's own rule
    /// (VesselController.Settle), as it lies when a player has landed it: what moves it after that is what is done to it. (Set down by its nearest foot
    /// instead, it stood 0.66 m too high where PLACE had left its legs folded, and the first touch brought it down.)
    /// </summary>
    IEnumerable<int> Settled(N.Vector3 placed, float heading)
    {
        PutBack(placed, heading);
        foreach (int x in _drive.Wait(60)) yield return x;
        _v.Controller.Wake(_v.Body);
        for (int i = 0; i < 60 * 20 && !_v.Controller.Frozen; i++) yield return 0;
        GD.Print($"  (measured: woken where PLACE left it, the ship came to rest {placed.Y - _v.Body.WorldPosition.Y:F2} m lower, at rest {_v.Controller.Frozen})");
    }

    /// <summary>
    /// The bay with its side walls dressed (PLANNING, 23 Dec): the doors beside the posts open and a sleeper walks past what stands along the walls and through
    /// each; then the Skiff, the Rover and the Shuttle go out of the bay and back in under their own controls, nothing of them or the ship broken.
    /// </summary>
    IEnumerable<int> Bay(string only, N.Vector3 placed, float heading)
    {
        foreach (var (what, z, z1, side, from) in new[] { ("port hold", 25, 27, -1, 23.6f), ("vehicle workshop", 30, 35, -1, 23.6f), ("armoury", 31, 33, 1, 23f), ("suit room", 22, 24, 1, 30.5f) })
        {
            if (only != null) break;
            float mid = (z + z1) / 2f, lane = side < 0 ? -18.3f : 18.2f, wall = side < 0 ? -20.5f : 20.5f;
            N.Vector3 start = new(lane - 0.5f, 1.55f, 13.5f - from);
            _game.Survivor.PlaceAboard(_v, start);
            foreach (int x in _drive.Wait(90)) yield return x;
            var leaves = _v.Structure.Devices().Where(d => _v.Structure.TypeOf(d.block).IsDoor && d.pos.X == (side < 0 ? -21 : 20) && d.pos.Z <= 13 - z && d.pos.Z > 13 - z1).Select(d => d.pos).ToList();
            foreach (int x in _drive.WalkStraight(Plan(lane, 2f, mid), 0.35f, 60 * 8)) yield return x;
            bool there = _game.Survivor.WorldFeet.DistanceTo(Plan(lane, 2f, mid)) < 1f;
            foreach (int x in _drive.WalkStraight(Plan(wall - side * 1.2f, 2f, mid), 0.3f, 60 * 3)) yield return x; // (up to the door)
            foreach (int x in _drive.Wait(45)) yield return x;
            bool open = leaves.Count > 0 && leaves.All(c => _v.Structure.Get(c).Open);
            foreach (int x in _drive.WalkStraight(Plan(wall + side * 1.8f, 2f, mid), 0.4f, 60 * 6)) yield return x;
            bool through = _game.Survivor.WorldFeet.DistanceTo(Plan(wall + side * 1.8f, 2f, mid)) < 1f;
            foreach (int x in _drive.WalkStraight(Plan(lane, 2f, mid), 0.4f, 60 * 6)) yield return x;
            bool back = _game.Survivor.WorldFeet.DistanceTo(Plan(lane, 2f, mid)) < 1f;
            Check(there && open && through && back, $"a sleeper walks along the bay's {(side < 0 ? "port" : "starboard")} wall to the {what}'s door, it opens whole, and they go through it and back (there {there}, {leaves.Count} door blocks, open {open}, through {through}, back {back})");
        }

        N.Vector3 In(Vessel c) => MathX.Unrotate(_v.Body.WorldRotation, c.Body.WorldPosition - At(0f, 0f, 0f).ToNumerics());
        // The ship at rest on its legs as the game settles it, as a player lands it, and then as PLACE leaves it.
        LandingGear gear = _v.Controller.Gear;
        for (int i = 0; i < 60 * 20; i++)
        {
            gear.Probe(_game.Zone.Physics, _v.Body);
            if (gear.FootFound.All(f => f)) break;
            yield return 0;
        }
        float gap = gear.FootAltitude;
        Check(gear.FootFound.All(f => f), $"ground is found under every foot of the ship ({gear.FootFound.Count(f => f)} of {gear.Count}, the nearest {gap:F2} m over it)");
        foreach (bool onLegs in new[] { true, false })
        foreach (var (name, file) in new[] { ("Rover", "rover"), ("Skiff", "starter"), ("Shuttle", "shuttle") })
        {
            if (only != null && only != name) continue;
            string how = onLegs ? "the ship on its legs" : "the ship as PLACE left it";
            // Flown out low, then by a pilot who presses it along the floor, then with one second of full lift where it stands and again just inside the field, then pressed along the ceiling (PLANNING, 23 Dec). Each starts afresh: a craft caught in one mustn't count against the next.
            foreach (var (full, press) in onLegs ? new[] { (false, 0), (false, -1), (true, 0), (false, 1) } : new[] { (true, 0) })
            {
            if (press != 0 && name == "Rover") continue; // (it rides its cushion)
            int ship = _v.Structure.BlockCount;
            if (onLegs) foreach (int x in Settled(placed, heading)) yield return x;
            else PutBack(placed, heading); // STAGING: put back where PLACE left it
            foreach (int x in _drive.Wait(60)) yield return x;
            gear.Probe(_game.Zone.Physics, _v.Body);
            GD.Print($"  (measured: {how}, for the {name}: its nearest foot {gear.FootAltitude:F2} m over the ground, holding {gear.Attached})");
            Vessel c = null;
            foreach (int x in Parked(name, file, v => c = v)) yield return x;
            if (c == null) continue;
            int blocks = c.Structure.BlockCount, t = 0;
            float hull = c.Body.Integrity;
            N.Vector3 stood = In(c);
            bool flies = c.Structure.Mode == CoreMode.Flight;
            var pilot = new Pilot(_game, _drive);
            pilot.Seated();
            // The gaps between the craft and the ship over and under it, m, by the shapes that collide: from the top and the foot of each column of its blocks.
            var tops = new Dictionary<(int X, int Z), (int Low, int High)>();
            foreach (var (cell, _) in c.Structure.Cells()) tops[(cell.X, cell.Z)] = tops.TryGetValue((cell.X, cell.Z), out var q) ? (Math.Min(q.Low, cell.Y), Math.Max(q.High, cell.Y)) : (cell.Y, cell.Y);
            var ends = new Dictionary<(int Y, int Z), (int Low, int High)>();
            foreach (var (cell, _) in c.Structure.Cells()) ends[(cell.Y, cell.Z)] = ends.TryGetValue((cell.Y, cell.Z), out var q) ? (Math.Min(q.Low, cell.X), Math.Max(q.High, cell.X)) : (cell.X, cell.X);
            string Named(N.Vector3 point) // the ship's block at a point on it
            {
                N.Vector3 at = MathX.Unrotate(_v.Body.WorldRotation, point - At(0f, 0f, 0f).ToNumerics());
                Int3 cell = new((int)MathF.Round(at.X), (int)MathF.Round(at.Y), (int)MathF.Round(at.Z));
                return $"{(_v.Structure.TryGetBlock(cell, out _, out Block b) ? _v.Structure.TypeOf(b).Id : "something")} {cell}";
            }
            bool Reaches(N.Vector3 from, N.Vector3 to, out RayHit hit) // what a ray in the world meets first from the craft, which asks, as every query does, in the space it is in: the bay's while it stands there
            {
                GalHack.Physics.Body holder = c.Body.Frame;
                N.Vector3 There(N.Vector3 p) => holder == null ? p : holder.FromWorld(p);
                bool met = _game.Zone.Physics.Query.Ray(There(from), There(to), Layers.ProbeMask, c.Body, out hit);
                if (met && holder != null) hit = hit with { Point = holder.WorldPoint(hit.Point) };
                return met;
            }
            (float Port, string AtPort, float Starboard, string AtStarboard) Sides() // the gaps beside it, from the outermost block of each of its rows
            {
                (float Port, string AtPort, float Starboard, string AtStarboard) got = (float.PositiveInfinity, "nothing", float.PositiveInfinity, "nothing");
                foreach (var (yz, q) in ends)
                    foreach (int side in new[] { -1, 1 })
                    {
                        N.Vector3 World(float x) => c.ToWorld(new N.Vector3(x, yz.Y, yz.Z) * c.Structure.Grid.CellSize).ToNumerics();
                        N.Vector3 from = World(side < 0 ? q.Low - 0.5f : q.High + 0.5f), way = N.Vector3.Normalize(World(side) - World(0f));
                        if (!Reaches(from - way * 0.02f, from + way * 40f, out RayHit hit) || hit.Body != _v.Body) continue;
                        float gap0 = N.Vector3.Dot(hit.Point - from, way);
                        if (side < 0 && gap0 < got.Port) (got.Port, got.AtPort) = (gap0, Named(hit.Point + way * 0.05f));
                        if (side > 0 && gap0 < got.Starboard) (got.Starboard, got.AtStarboard) = (gap0, Named(hit.Point + way * 0.05f));
                    }
                return got;
            }
            (float Over, float Under, string Where) Gap()
            {
                float over = float.PositiveInfinity, under = float.PositiveInfinity;
                string where = "nothing";
                foreach (var (xz, q) in tops)
                    foreach (var (ox, oz) in new[] { (0f, 0f), (0.45f, 0.45f), (-0.45f, 0.45f), (0.45f, -0.45f), (-0.45f, -0.45f) })
                    {
                        N.Vector3 World(float y) => c.ToWorld(new N.Vector3(xz.X + ox, y, xz.Z + oz) * c.Structure.Grid.CellSize).ToNumerics();
                        N.Vector3 top = World(q.High + 0.5f), foot = World(q.Low - 0.5f);
                        if (Reaches(top - N.Vector3.UnitY * 0.02f, top + N.Vector3.UnitY * 12f, out RayHit up) && up.Body == _v.Body && up.Point.Y - top.Y < over)
                        {
                            over = up.Point.Y - top.Y;
                            where = Named(up.Point + N.Vector3.UnitY * 0.05f);
                        }
                        if (Reaches(foot + N.Vector3.UnitY * 0.02f, foot - N.Vector3.UnitY * 12f, out RayHit down) && down.Body == _v.Body) under = MathF.Min(under, foot.Y - down.Point.Y);
                    }
                if (c.Controller.Gear is { Extension: > 0.5f } g && g.FootBody.Any(b => b == _v.Body)) under = MathF.Min(under, g.FootAltitude); // (its legs are out: its feet are its lowest)
                return (over, under, where);
            }
            var legs = Gap();
            if (!full) GD.Print($"  (measured: the {name} on its legs on its stand: {legs.Over:F2} m clear over it, to {legs.Where}; {legs.Under:F2} m under its {(flies ? "feet" : "hull")})");
            N.Vector3 berth = _v.Body.WorldPosition;
            var held = new List<string>();
            IEnumerable<int> Lift(string where) // SPACE held a full second, as far as it takes it
            {
                float y0 = In(c).Y, top = 0f;
                for (int k = 0; k < 180; k++)
                {
                    _game.Controls.Hold(Key.Space, k < 60);
                    top = MathF.Max(top, In(c).Y - y0);
                    yield return 0;
                }
                held.Add($"{where}: {top:F2} m up at most, {c.Body.Carried / 1000f:F0} t counted on it after, can lift off {c.Controller.Stats.CanLiftOff}, the ship moved {(_v.Body.WorldPosition - berth).Length():F2} m");
            }
            if (full) foreach (int x in Lift("on its stand")) yield return x;
            else if (flies)
            {
                _game.Controls.Hold(Key.Space);
                var way = new List<string>();
                for (; t < 60 * 10 && In(c).Y < stood.Y + Low; t++) // just clear of the floor, as in any hangar (the Shuttle has a rib a metre over it)
                {
                    if (t % (t < 60 ? 10 : 60) == 0) way.Add($"{t / 60f:F1} s {In(c).Y - stood.Y:F2} m up, {c.Body.WorldVelocity.Y:F1} m/s, parked {c.Controller.Frozen}, gear out {c.Controller.Gear?.Extension:F1}, holding {c.Controller.Gear?.Attached}, foot {c.Controller.Gear?.FootAltitude:F2} m over what is under it, lift {c.Stats.Accel(ShipHandling.Handling.Direction.Up):F1}");
                    yield return 0;
                }
                GD.Print($"  (measured: the {name} lifting, SPACE held: {string.Join("; ", way)})");
                _game.Controls.Hold(Key.Space, false);
                foreach (int x in _drive.Wait(60)) yield return x;
            }
            if (flies) GD.Print($"  (measured: the {name} rose {In(c).Y - stood.Y:F2} m in {t / 60f:F1} s; lift {c.Stats.Accel(ShipHandling.Handling.Direction.Up):F1} against {c.Stats.PlanetGravity:F1} m/s², forward {c.Stats.Accel(ShipHandling.Handling.Direction.Forward):F1} m/s², charge {c.Power.ChargeMJ:F0} of {c.Power.CapacityMJ:F0} MJ, powered {c.Powered}, still parked {c.Controller.Frozen}, gear holding {c.Controller.Gear?.Attached})");
            var met = new List<string>();
            void Met(ImpactInfo hit)
            {
                if ((hit.Body == c.Body || hit.Other == c.Body) && met.Count < 8) met.Add($"{(hit.Other == null ? hit.Surface.ToString() : hit.Body == _v.Body || hit.Other == _v.Body ? "the ship" : "another body")} at {MathX.Unrotate(_v.Body.WorldRotation, hit.Point - At(0f, 0f, 0f).ToNumerics()):F1} at {hit.Speed:F1} m/s");
            }
            string Near() // the ship's blocks against or in the craft's own
            {
                var against = new HashSet<string>();
                foreach (var (cell, _) in c.Structure.Cells())
                {
                    N.Vector3 p = MathX.Unrotate(_v.Body.WorldRotation, c.ToWorld(StructureBridge.CellCenter(c.Structure, cell)).ToNumerics() - At(0f, 0f, 0f).ToNumerics());
                    Int3 at0 = new((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z));
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    {
                        Int3 n = new(at0.X + dx, at0.Y + dy, at0.Z + dz);
                        if (MathF.Max(MathF.Abs(n.X - p.X), MathF.Max(MathF.Abs(n.Y - p.Y), MathF.Abs(n.Z - p.Z))) < 1.03f && _v.Structure.TryGetBlock(n, out _, out Block b)) against.Add($"{_v.Structure.TypeOf(b).Id} {n}");
                    }
                }
                return against.Count == 0 ? "nothing of the ship within 3 cm of it" : $"{against.Count} of the ship's blocks against it: {string.Join("; ", against.Take(5))}";
            }
            string Hands() => $"pilot {c.Roles.Pilot}, the sleeper seated in it {_game.Survivor.Seated == c}, in chair {c.Chair} of {string.Join(" and ", c.Chairs)}, flying {c.Flight != null}, parked {c.Controller.Frozen}, power {c.Powered}, {c.Power.ChargeMJ:F0} of {c.Power.CapacityMJ:F0} MJ";
            _game.Zone.Physics.Impact += Met;
            if (flies) GD.Print($"  (measured: the {name}, risen: {Hands()}; {Near()})");
            var least = (Over: float.PositiveInfinity, Under: float.PositiveInfinity, Where: "", Z: 0f);
            var flank = Sides();
            bool homeward = false;
            float lane = float.PositiveInfinity; // (the free height the craft has in all, over and under it together, whatever height it is flown at)
            void Watch(int tick)
            {
                if (tick % 6 != 0) return;
                var g = Gap();
                if (g.Over < least.Over) (least.Over, least.Where, least.Z) = (g.Over, g.Where, In(c).Z);
                least.Under = MathF.Min(least.Under, g.Under);
                lane = MathF.Min(lane, g.Over + g.Under);
                var beside = Sides();
                if (beside.Port < flank.Port) (flank.Port, flank.AtPort) = (beside.Port, beside.AtPort);
                if (beside.Starboard < flank.Starboard) (flank.Starboard, flank.AtStarboard) = (beside.Starboard, beside.AtStarboard);
            }
            void Level() // held just clear of the floor, by the lift keys; or its lift key held the wrong way for as long as it is in the bay, till its tail is out from under the ceiling or its nose over the ramp, and again once it is back in
            {
                if (press != 0 && In(c).Z > (homeward ? -33f : press > 0 ? -43f : -36f))
                {
                    _game.Controls.Hold(Key.Space, press > 0);
                    _game.Controls.Hold(Key.Ctrl, press < 0);
                    return;
                }
                float off = stood.Y + Low - In(c).Y;
                _game.Controls.Hold(Key.Space, off > 0.12f && c.Body.WorldVelocity.Y < 0.3f);
                _game.Controls.Hold(Key.Ctrl, off < -0.12f && c.Body.WorldVelocity.Y > -0.3f);
            }
            if (full) GD.Print($"  (measured: over the {name} and its way out: {Room(c)})");
            var lifted = Gap();
            bool again = false;
            float inside = -33f - c.Structure.Bounds().Item1.Z; // (its nose just past the field)
            if (!flies) // (a hover craft parked is down off its cushion: a touch of its throttle wakes it, and it goes out and comes back riding at the height it rises to)
            {
                _game.Controls.Hold(Key.W);
                foreach (int x in _drive.Wait(5)) yield return x;
                _game.Controls.ReleaseAll();
                foreach (int x in _drive.Wait(180)) yield return x;
            }
            float level = flies ? stood.Y : In(c).Y;
            Vector3 mouth = At(stood.X, 0f, -58f);
            for (t = 0; t < 60 * 60 && In(c).Z > -52f; t++)
            {
                Watch(t);
                if (flies) { pilot.Creep(c, mouth, true); Level(); } else _game.Controls.Hold(Key.W, t % 20 < 10);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(120)) yield return x;
            N.Vector3 outside = In(c);
            GD.Print($"  (measured: the {name} after its way out: at {outside:F1} from {stood:F1}; {Hands()}; {Near()}; met {(met.Count == 0 ? "nothing" : string.Join("; ", met))})");
            bool went = outside.Z < -48f;
            homeward = true;
            for (t = 0; flies && t < 60 * 30 && MathF.Abs(stood.Y + Low - In(c).Y) > 0.15f; t++) { Level(); yield return 0; } // (back at the height it goes in at, or a craft that rose outside comes home over the roof)
            _game.Controls.ReleaseAll();
            for (t = 0; t < 60 * 60 && In(c).Z < stood.Z - 1.5f; t++)
            {
                Watch(t);
                if (full && !again && In(c).Z > MathF.Min(inside, stood.Z - 2f)) { again = true; _game.Controls.ReleaseAll(); foreach (int x in Lift("just inside the field")) yield return x; }
                if (flies) { pilot.Creep(c, At(stood.X, 0f, stood.Z), true); Level(); } else _game.Controls.Hold(Key.S, t % 20 < 10);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            string home = $"let go after {t / 60f:F1} s, {stood.Z - In(c).Z:F1} m short, at {c.Body.WorldVelocity.Length():F2} m/s";
            if (flies)
            {
                foreach (int x in _drive.Wait(90)) yield return x;
                for (t = 0; t < 60 * 20 && c.Controller is { Frozen: false }; t++) { _game.Controls.Hold(Key.Ctrl, c.Body.WorldVelocity.Y > -0.6f && In(c).Y > stood.Y + 0.15f); yield return 0; }
                _game.Controls.ReleaseAll();
            }
            foreach (int x in _drive.Wait(120)) yield return x;
            N.Vector3 end = In(c);
            GD.Print($"  (measured: the {name}'s way back: {home}; it came to rest {stood.Z - end.Z:F1} m short, the ship's up {MathF.Acos(Math.Clamp(MathX.Up(_v.Body.WorldRotation).Y, -1f, 1f)) * 57.3f:F1}° off)");
            _game.Zone.Physics.Impact -= Met;
            GD.Print($"  (measured: the {name}'s room in the bay: {(flies ? "lifted" : "on its cushion")} {lifted.Over:F2} m over it ({lifted.Where}) and {lifted.Under:F2} m under it; the least on its way out and back in {least.Over:F2} m over it ({least.Where}, its middle at {least.Z:F0}) and {least.Under:F2} m under it, never less than {lane:F2} m in all, and beside it {flank.Port:F2} m to port ({flank.AtPort}) and {flank.Starboard:F2} m to starboard ({flank.AtStarboard}); back {end.Y - level:F2} m over the height it left at; met {(met.Count == 0 ? "nothing" : string.Join("; ", met))})");
            float off = new N.Vector2(end.X - stood.X, end.Z - stood.Z).Length();
            float moved = (_v.Body.WorldPosition - berth).Length(); // (what a knock does to the ship is the ceiling check's, Stick)
            bool down = MathF.Abs(end.Y - level) < 0.3f;
            if (press != 0)
            {
                float touched = press > 0 ? least.Over : least.Under;
                bool blocksWhole = c.Structure.BlockCount == blocks && _v.Structure.BlockCount == ship;
                string flown = $"{(went ? "out" : "NOT out")} to {outside.Z:F0}, back {off:F1} m from where it stood ({end.X - stood.X:F1} across the bay, {end.Z - stood.Z:F1} toward the stern), within {touched:F2} m of it, {c.Structure.BlockCount} of {blocks} blocks, hull {c.Body.Integrity:F0} of {hull:F0}, the ship {_v.Structure.BlockCount} of {ship}";
                if (press > 0)
                    Check(went && off < 2f && down && touched < 0.1f && moved < 0.05f && blocksWhole,
                        $"{how}: the {name}, pressed against the bay's ceiling by its pilot, slides along it out of the bay and back onto its own stand: it never sticks, no block is lost and the ship isn't shoved ({flown}, down {down}, moved {moved:F2} m)");
                else
                {
                    // How it ends is told, not asked: pressed down it comes to rest on its belly, and the game's own rule leaves it so on a deck that may
                    // be moving (VesselController.GetsUp). The shove is a check of its own: it waits for T4.5's "a landed craft's legs hold nothing once it's awake".
                    string rests = down ? "on its legs" : $"on its belly, {level - end.Y:F2} m lower";
                    Check(went && off < 2f && touched < 0.1f && blocksWhole,
                        $"{how}: the {name}, pressed against the bay's floor by its pilot, slides along it out of the bay and back to its own stand's place: it never sticks and no block is lost ({flown}, at rest {rests})");
                    Check(touched < 0.1f && moved < 0.05f,
                        $"{how}: the ship isn't shoved by a craft pressed against its bay's floor (the {name}, within {touched:F2} m of it: moved {moved:F2} m, the limit 0.05 m)");
                }
            }
            else
            {
            if (full) GD.Print($"  (measured: {how}, the {name}, a second of full lift {string.Join("; ", held)})");
            Check(went && off < 2f && down && c.Structure.BlockCount == blocks && c.Body.Integrity >= hull - 0.01f && _v.Structure.BlockCount == ship,
                $"{how}: the {name} {(flies ? "flies" : "drives")} out of the bay and back onto its own stand{(full ? ", given a second of full lift on its stand and again just inside the field" : "")}, whole, and so is the ship ({(went ? "out" : "NOT out")} to {outside.Z:F0}, back {off:F1} m from where it stood, down {down}, {c.Structure.BlockCount} of {blocks} blocks, hull {c.Body.Integrity:F0} of {hull:F0}, the ship {_v.Structure.BlockCount} of {ship}, moved {moved:F2} m)");
            }
            _game.Survivor.StandUp();
            _game.Survivor.PlaceAboard(_v, new N.Vector3(0f, 1.55f, -12f));
            _game.Zone.Remove(c);
            foreach (int x in _drive.Wait(30)) yield return x;
            }
        }
    }

    /// <summary>
    /// The mining laser from the pilot's chair, on the bar the blueprint gives the ship: picked by its number, the ship held over the ground with its nose down,
    /// the trigger held; ground is dug and what it was goes into the holds.
    /// </summary>
    IEnumerable<int> Laser()
    {
        string[] keys = _v.Bar.Arranged().Select(f => f?.Key).ToArray();
        int slot = Array.IndexOf(keys, "lasers");
        if (!Check(_v.Structure.Bar != null && slot >= 0, $"the mining laser is on the bar the ship comes with, at {slot + 1} ({string.Join(", ", keys)})")) yield break;
        Structure s = _v.Structure;
        Int3 laser = s.Devices().First(d => s.TypeOf(d.block).Function == "mining-laser").pos;
        float reach = _game.Zone.Data.Rules.Working[s.TypeOf(s.Get(laser)).Id].Reach;
        Vector3 Lens() => At(-25f, 8f, -42.5f);
        Vector3 Nose() => (_v.Body.WorldRotation.ToBasis() * Vector3.Forward).Normalized();
        float Away() // along the beam to the ground
        {
            for (float d = 0f; d < 120f; d += 0.5f) { Vector3 p = Lens() + Nose() * d; if (_game.Zone.Grounds.Natural(p.X, p.Z) > p.Y) return d; }
            return 120f;
        }
        if (!Check(_game.Survivor.Sit(_v, Pilots), "a sleeper sits in the pilot's chair for the mining laser")) yield break;
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 home = _v.Body.WorldPosition.ToGodot();
        float ground = Height();
        var pilot = new Pilot(_game, _drive);
        pilot.Seated();
        Controls c = _game.Controls;
        for (int t = 0; t < 60 * 40 && Height() < ground + 30f; t++) { c.Hold(Key.Space, _v.Body.WorldVelocity.Y < 4f); yield return 0; }
        c.ReleaseAll();
        for (int t = 0; t < 900 && _v.Body.WorldVelocity.Length() > 0.5f; t++) yield return 0;
        float most = MathF.Asin(MathF.Min(1f, _v.Stats.Accel(ShipHandling.Handling.Direction.Back) / _v.Stats.PlanetGravity)); // (the steepest its braking thrusters hold it at)
        float down = MathF.Min(0.9f * most, Mathf.DegToRad(45f)), aimed = reach - 5f;
        // Where the beam is to meet the ground, worked out before it turns: the flattest dry ground of 24 ways round it, at the length the beam is to have.
        Vector3 Ahead(float yaw) => new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        Vector3 Mark(float yaw)
        {
            Basis turned = Basis.LookingAt(Ahead(yaw) * MathF.Cos(down) + Vector3.Down * MathF.Sin(down), Vector3.Up);
            Vector3 lens = _v.Body.WorldPosition.ToGodot() + turned * (_v.Body.WorldRotation.ToBasis().Inverse() * (Lens() - _v.Body.WorldPosition.ToGodot())), at = lens + Ahead(yaw) * aimed * MathF.Cos(down);
            return at with { Y = _game.Zone.Grounds.Natural(at.X, at.Z) };
        }
        float Rough(Vector3 at) => at.Y <= 1f ? 1000f : Enumerable.Range(0, 24).Max(i => MathF.Abs(_game.Zone.Grounds.Natural(at.X + MathF.Cos(i) * (4f + i), at.Z + MathF.Sin(i) * (4f + i)) - at.Y));
        float way = Enumerable.Range(0, 24).Select(i => i * MathF.Tau / 24f).OrderBy(y => Rough(Mark(y))).First();
        Vector3 mark = Mark(way), flat = Ahead(way), nose = flat * MathF.Cos(down) + Vector3.Down * MathF.Sin(down), up = flat * MathF.Sin(down) + Vector3.Up * MathF.Cos(down);
        Playthrough.Clearing(_game.Zone, mark, 45f); // STAGING: nothing grows between the beam and the ground
        GD.Print($"  (set-up: the beam is to meet the ground at {mark:F0}, {aimed:F0} m along it, the lens {aimed * MathF.Sin(down):F1} m over it, the nose {Mathf.RadToDeg(down):F0}° down (its braking thrusters hold up to {Mathf.RadToDeg(most):F0}°); within 28 m of there the ground is {Rough(mark):F1} m off level at most)");
        var trace = new List<string>();
        void Told(string when) => trace.Add($"{when}: {Height() - ground:F0} m up, nose {Mathf.RadToDeg(MathF.Asin(-Nose().Y)):F0}° down, lens {Lens().Y - _game.Zone.Grounds.Natural(Lens().X, Lens().Z):F1} m over its ground, ground {Away():F1} m along the beam, {_v.Body.WorldVelocity.Length():F1} m/s");
        Told("level");
        foreach (int x in pilot.TurnTo(_v, flat, Vector3.Up)) yield return x;
        foreach (int x in pilot.TurnTo(_v, nose, up)) yield return x;
        Told("turned");
        for (int t = 0; t < 60 * 90 && Away() > aimed; t++) // down until the ground is in the beam, slower the nearer
        {
            pilot.Aim(_v, nose, up);
            float sink = -Math.Clamp((Away() - aimed) * 0.2f, 0.8f, 5f);
            c.Hold(Key.Ctrl, _v.Body.WorldVelocity.Y > sink + 0.3f);
            c.Hold(Key.Space, _v.Body.WorldVelocity.Y < sink - 0.5f);
            if (t % 240 == 0) Told($"{t / 60} s down");
            yield return 0;
        }
        c.ReleaseAll();
        foreach (int x in _drive.Wait(60)) yield return x;
        float before = Away();
        Told("ready to dig");
        GD.Print($"  (measured: the way down to the ground, asked {Mathf.RadToDeg(down):F0}°: {string.Join("; ", trace)}; met the ground {(Lens() + Nose() * before - mark).Length():F1} m from the mark)");
        var had = new Dictionary<string, int>(_v.Bar.Work.Gathered);
        Bill held = _v.Storage.Contents;
        int dug = _v.Bar.Work.Dug;
        _v.Bar.Picked.Clear();
        foreach (int x in _drive.Tap(Key.Key1 + slot)) yield return x;
        bool picked = _v.Bar.Picked.Contains("lasers");
        for (int t = 0; t < 60 * 15; t++)
        {
            pilot.Aim(_v, nose, up);
            (c.Primary, c.PrimaryPressed) = (true, t == 0);
            yield return 0;
        }
        (c.Primary, c.PrimaryPressed) = (false, false);
        c.ReleaseAll();
        var got = _v.Bar.Work.Gathered.Select(g => (g.Key, N: g.Value - had.GetValueOrDefault(g.Key))).Where(g => g.N > 0).ToList();
        bool aboard = got.Count > 0 && got.All(g => _v.Storage.Count(g.Key) - held[g.Key] == g.N);
        Check(before <= reach && picked && _v.Bar.Work.Dug > dug && aboard,
            $"picked by its number and fired from the pilot's chair, the mining laser digs the ground {before:F1} m along its beam, and all it takes is in the holds: {_v.Bar.Work.Dug - dug} m³ dug in 15 s; {(got.Count == 0 ? "nothing taken" : string.Join(", ", got.Select(g => $"{g.N} {g.Key} taken, {_v.Storage.Count(g.Key) - held[g.Key]} more of it in the holds")))} (nose {Mathf.RadToDeg(MathF.Asin(-Nose().Y)):F0}° down, picked {picked}, reach {reach:F0} m)");
        _v.Bar.Picked.Clear();
        foreach (int x in pilot.TurnTo(_v, flat, Vector3.Up)) yield return x;
        foreach (int x in pilot.Land(_v, home)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        GD.Print($"  (measured: landed again {(_v.Body.WorldPosition.ToGodot() - home).Length():F1} m from where it stood)");
        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>The pilot's chair: the middle one of the bridge's three.</summary>
    Int3 Pilots => _v.Chairs.OrderBy(c => c.X).ElementAt(_v.Chairs.Count() / 2);

    /// <summary>
    /// Three command chairs on one core (PLANNING, 23 Dec): a sleeper sits in each gunner's and a turret turns onto what they look at; the pilot's flies it with
    /// the other two taken. The slice has one player, so the other two sit in the crew's roles only.
    /// </summary>
    IEnumerable<int> Crew()
    {
        Structure s = _v.Structure;
        _game.Mode = GameMode.Survival;
        _game.ClockScale = 1; // (the pictures stop the clock, and a turret turns by it)
        Int3 pilots = Pilots;
        var gunners = _v.Chairs.Where(c => c != pilots).OrderBy(c => c.X).ToList();
        if (!Check(gunners.Count == 2, $"two gunners' command chairs stand beside the pilot's ({_v.Chairs.Count()} chairs)")) yield break;
        var shut = s.Devices().Where(d => s.TypeOf(d.block).Function == "turret").Select(d => (d.pos, Id: s.TypeOf(d.block).Id, At: s.AimOf(d.pos) ?? (0f, 0f))).Where(t => !Arcs.Clear(s, t.pos, t.At.Item1, t.At.Item2)).ToList();
        GD.Print($"  (measured: of the ship's {s.Devices().Count(d => s.TypeOf(d.block).Function == "turret")} turrets, resting with our own hull in their line: {(shut.Count == 0 ? "none" : string.Join(", ", shut.Select(t => $"{t.Id} at {t.pos}")))})");
        // (A gun holds its fire where a shot straying could meet the ship or pass by another gun: Turrets, by the same looks.)
        var straying = new Straying(s, s.Devices().Where(d => _game.Zone.Data.Mounts.OfItem(s.TypeOf(d.block).Id) != null).Select(d => d.pos).ToList(), 1f / s.Grid.CellSize);
        foreach (Int3 chair in gunners)
        {
            bool sat = _game.Survivor.Sit(_v, chair);
            foreach (int x in _drive.Wait(20)) yield return x;
            Check(sat && _game.Survivor.Seated == _v && _v.Chair == chair && _v.Roles.Gunner == Vessel.Player, $"a sleeper sits in the gunner's chair at {chair} and holds the turrets (gunner {_v.Roles.Gunner}, chair {_v.Chair})");
            List<string> all = _v.Bar.Functions.Select(f => f.Key).ToList(), groups = all.Where(k => k.StartsWith("gunner.")).ToList();
            if (chair == gunners[0]) GD.Print($"  (measured: the ship brings {all.Count} functions to a bar of {StructureBar.Slots} slots; without a slot: {string.Join(", ", all.Except(_v.Bar.Arranged().Select(f => f?.Key)))})");
            string[] own = s.Bar;
            s.Bar = groups.Take(StructureBar.Slots).ToArray(); // STAGING: the bar arranged as a blueprint's bar line can, the turret groups first
            string[] keys = _v.Bar.Arranged().Select(f => f?.Key).ToArray();
            int kinds = s.Devices().Select(d => s.TypeOf(d.block).Id).Where(d => d.StartsWith("turret-")).Distinct().Count();
            if (!Check(groups.Count == kinds && groups.All(keys.Contains), $"with the turret groups put first, all {kinds} kinds of turret aboard are on the bar ({string.Join(", ", keys)})")) yield break;
            foreach (string key in groups)
            {
                var guns = s.Devices().Where(d => "gunner." + s.TypeOf(d.block).Id == key).Select(d => d.pos).ToList();
                BlockType type = s.TypeOf(s.Get(guns[0]));
                string ammo = _game.Zone.Data.Mounts.OfItem(type.Id).Ammo;
                if (ammo != "" && _v.Storage.Count(ammo) < 10) GD.Print($"  (set-up: {_v.Storage.Add(ammo, 20)} {ammo} put in the holds for the {type.Id})");
                _v.Bar.Picked.Clear();
                _v.Bar.Press(_game, Array.IndexOf(keys, key));
                Int3 gun = guns[0];
                Aiming aim = Aiming.Of(s.LookOf(s.Get(gun))).Value;
                Vector3 From() => _v.ToWorld(s.PointOf(gun, s.Get(gun), aim.Pitch.Pivot) * s.Grid.CellSize);
                (float Yaw, float Pitch) Want(Vector3 to) { var (y, q) = Arcs.Angles(s, s.Get(gun), aim, MathX.Unrotate(_v.Body.WorldRotation, to.ToNumerics())); return (y, q); }
                float Off(Vector3 to) { var (y, q) = Want(to); var (ay, aq) = s.AimOf(gun) ?? (0f, 0f); return MathF.Max(MathF.Abs(MathF.IEEERemainder(y - ay, MathF.Tau)), MathF.Abs(q - aq)); }
                WeaponDef gunned = _game.Zone.Data.Mounts.OfItem(type.Id);
                float strays = Mathf.DegToRad(gunned.Spread + (gunned.Pellets is { Count: > 1 } shot ? shot.Spread : 0f) + 2f); // (and the turn its own shot gives the ship)
                bool Free(float y, float q) => straying.Off(gun, y, q) > strays;
                Vector3 way = default;
                foreach (Int3 g in guns)
                {
                    gun = g;
                    way = Enumerable.Range(0, 72).Select(i => (_v.Body.WorldRotation.ToBasis() * new Vector3(MathF.Cos(i * MathF.Tau / 36f), i < 36 ? 0.35f : -0.35f, MathF.Sin(i * MathF.Tau / 36f))).Normalized())
                        .FirstOrDefault(w => Want(w) is var (y, q) && q > aim.Least && q < aim.Most && Off(w) is > 0.6f and < 1.5f && Arcs.Clear(s, gun, y, q) && Free(y, q));
                    if (way != default) break;
                }
                if (!Check(way != default, $"{type.Id} at {gun} has somewhere clear to turn to")) continue;
                float before = Off(way);
                double charge = _v.Power.ChargeMJ;
                var clear = Arcs.Arc(s, gun, s.Get(gun)).Where(a => a.Clear).Select(a => ((int)MathF.Round(a.Yaw / Arcs.Step), (int)MathF.Round((a.Pitch - aim.Least) / Arcs.Step))).ToHashSet();
                (int Y, int P) Cell(float y, float q) => (((int)MathF.Round(y / Arcs.Step) + 720) % 72, (int)MathF.Round((q - aim.Least) / Arcs.Step));
                var rest = s.AimOf(gun) ?? (0f, 0f);
                var reach = new HashSet<(int, int)>();
                int held = Arcs.Arc(s, gun, s.Get(gun)).Count(a => a.Clear && !Free(a.Yaw, a.Pitch));
                var todo = new Queue<(int Y, int P)>();
                todo.Enqueue(Cell(rest.Yaw, rest.Pitch));
                while (todo.Count > 0) // what it can turn to from where it points, 5° at a time, its barrels never into the ship
                {
                    var (y, q) = todo.Dequeue();
                    foreach (var n in new[] { ((y + 1) % 72, q), ((y + 71) % 72, q), (y, q + 1), (y, q - 1) }) if (clear.Contains(n) && reach.Add(n)) todo.Enqueue(n);
                }
                var (wy, wq) = Want(way);
                GD.Print($"  (measured: {type.Id} at {gun}, of {guns.Count}, tilts {Mathf.RadToDeg(aim.Least):F0}° to {Mathf.RadToDeg(aim.Most):F0}° and turns all round at {_game.Zone.Data.Mounts.OfItem(type.Id).Turn:F0}°/s; our own hull in the mark's line {!Arcs.Clear(s, gun, wy, wq)}; it points {Mathf.RadToDeg(rest.Yaw):F0}° round, {Mathf.RadToDeg(rest.Pitch):F0}° up, that way clear {Arcs.Clear(s, gun, rest.Yaw, rest.Pitch)}; {clear.Count} of its bearings clear, its fire held at {held} of them for what strays, {reach.Count} of them reached from there, the mark {(reach.Contains(Cell(wy, wq)) ? "among them" : "NOT among them")} ({Mathf.RadToDeg(wy):F0}° round, {Mathf.RadToDeg(wq):F0}° up))");
                _game.FixedCamera = new Transform3D(Basis.LookingAt(way, Vector3.Up), From() + way * 6f); // STAGING: the view, turned where the turret can see
                for (int t = 0; t < 60 * 12 && Off(way) > 0.01f; t++) yield return 0;
                Check(Off(way) < 0.06f, $"and from it the {type.Id} at {gun} turns onto what they look at ({before:F2} rad off, {Off(way):F2} after)");
                Gun Loaded(Int3 at) => ((Dictionary<Int3, Gun>)typeof(StructureBar).GetField("_loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_v.Bar)).GetValueOrDefault(at);
                string State(Int3 at) => Loaded(at) is not Gun g ? "not loaded yet" : $"{g.Loaded} in it, {MathF.Max(0f, g.Cooldown):F1} s to its next shot, {g.ReloadLeft:F1} s of loading, {g.BuildLeft:F1} s of building left{(s.Get(at).Broken || s.Get(at).Off ? ", OFF OR BROKEN" : "")}";
                float left = guns.Select(at => Loaded(at) is Gun g ? MathF.Max(0f, g.Cooldown) + g.ReloadLeft : 0f).Min();
                var pulls = new List<string>();
                int was = _game.Arms.MountedFired, waited = 0;
                for (; waited < 60 * (5 + left) && _game.Arms.MountedFired == was; waited++) // (a gun still between two shots has that to wait first)
                {
                    if (waited % 30 == 0) pulls.Add($"{waited / 60f:F1} s: {_v.Power.ChargeMJ:F0} MJ, {string.Join(" / ", guns.Select(State))}");
                    (_game.Controls.Primary, _game.Controls.PrimaryPressed) = (true, waited % 30 == 0);
                    yield return 0;
                }
                (_game.Controls.Primary, _game.Controls.PrimaryPressed) = (false, false);
                GD.Print($"  (measured: {type.Id}, a shot costs {_game.Zone.Data.Mounts.OfItem(type.Id).Energy:F1} MJ, {_game.Zone.Data.Mounts.OfItem(type.Id).SecondsPerShot:F1} s apart; {_game.Zone.Tick / 60f:F0} s on the clock; at each pull, {string.Join("; ", pulls)}; after, {string.Join(" / ", guns.Select(State))})");
                Check(_game.Arms.MountedFired > was, $"and the {type.Id} fires on their trigger ({_game.Arms.MountedFired - was} shots, {waited / 60f:F1} s after it is pulled; {(ammo == "" ? "on the ship's power" : $"{_v.Storage.Count(ammo)} {ammo} left")}; the ship's charge {charge:F0} to {_v.Power.ChargeMJ:F0} of {_v.Power.CapacityMJ:F0} MJ{(_v.Turrets.Holding(gun) ? $"; it holds its fire, as a shot straying could meet our own structure or guns: {Mathf.RadToDeg((s.AimOf(gun) ?? (0f, 0f)).Item1):F1}° round, {Mathf.RadToDeg((s.AimOf(gun) ?? (0f, 0f)).Item2):F1}° up, turning {_v.Body.WorldAngularVelocity.Length():F4} rad/s" : "")})");
                _game.FixedCamera = null;
                foreach (int x in _drive.Wait(20)) yield return x;
            }
            _v.Bar.Picked.Clear();
            s.Bar = own;
            _game.Survivor.StandUp();
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        foreach (bool first in new[] { true, false })
        {
            void Others() { for (int i = 0; i < 2; i++) _v.Roles.Sat($"crew {i + 1}", gunners[i]); }
            if (!first) Others(); // STAGING: the crew's two others, in the roles only
            bool sat = _game.Survivor.Sit(_v, pilots);
            if (first) Others();
            foreach (int x in _drive.Wait(60)) yield return x;
            string holds = $"pilot {_v.Roles.Pilot}, gunner {_v.Roles.Gunner}";
            float ground = Height();
            _game.Controls.Hold(Key.Space);
            for (int t = 0; t < 60 * 20 && Height() < ground + 5f; t++) yield return 0;
            _game.Controls.Hold(Key.Space, false);
            string said = $"{(first ? "the pilot sits down first, then the gunners: in the pilot's chair" : "the gunners sit down first, then the pilot: in the pilot's chair")} a sleeper {(Height() >= ground + 5f ? "lifts the ship 5 m" : $"doesn't fly it ({Height() - ground:F2} m up in 20 s)")} ({holds})";
            if (first) Check(sat && Height() >= ground + 5f, said);
            else GD.Print($"  (measured: {said})");
            foreach (int x in _drive.Wait(120)) yield return x;
            _game.Survivor.StandUp();
            for (int i = 0; i < 2; i++) _v.Roles.Stood($"crew {i + 1}");
            foreach (int x in _drive.Wait(30)) yield return x;
        }
    }

    /// <summary>
    /// The ship as it stands, for the figures set beside the plan's (its lines are traced on the file --save writes): every turret's clear share by the
    /// game's own rule, its air, its weight empty and with every hold full of iron ore, and the drawings' four views when pictures are asked for.
    /// </summary>
    IEnumerable<int> Built()
    {
        Structure s = _v.Structure;
        foreach (var (at, b) in s.Devices().ToList())
        {
            BlockType t = s.TypeOf(b);
            var arc = Arcs.Arc(s, at, b);
            if (arc.Count > 0) GD.Print($"  (measured, by the game's rule: {t.Id} at {at} is clear of its own ship over {arc.Where(a => a.Clear).Sum(a => MathF.Cos(a.Pitch)) / arc.Sum(a => MathF.Cos(a.Pitch)):P1} of its sweep)");
            else if (t.Id.StartsWith("gun-")) Check(Arcs.LineOfFire(s, at, b), $"{t.Id} at {at} has a clear line of fire past its own ship");
        }
        foreach (int x in Air()) yield return x;
        Weigh("empty", _drawn.Figures.Empty, _drawn.Figures.LiftEmpty);
        if (_shots != null) foreach (int x in Views()) yield return x;
        var ore = _game.Zone.Data.Items.Item("iron-ore");
        int n = _v.Storage.Add(ore.Id, (int)(_v.Storage.FreeSu / ore.VolumeSu)); // STAGING: every hold filled with iron ore
        foreach (int x in _drive.Wait(30)) yield return x;
        GD.Print($"FIGURES full of iron ore: {n} in its holds, {_v.Storage.UsedSu:F0} of {_v.Storage.CapacitySu:F0} SU; it weighs {_v.Stats.Mass:F1} t, body {_v.Body.Mass / 1000f:F1} t, lift {_v.Stats.UpwardThrust / (_v.Stats.Mass * G):F2} g");
        _v.Storage.Remove(ore.Id, n); // (and taken out again: the crew's check needs room for the turrets' rounds)
    }

    /// <summary>The drawings' four views in daylight, flat as they are drawn (no perspective): the front, above, the port side and the port bow.</summary>
    IEnumerable<int> Views()
    {
        Directory.CreateDirectory(_shots);
        foreach (int x in Sun(true)) yield return x;
        _game.ClockScale = 0;
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 130f)} trees and boulders felled round it for the pictures)");
        _game.Visor.Visible = false;
        Vector3 Way(float x, float y, float z) => (_v.Body.WorldRotation.ToBasis() * new Vector3(x, y, z)).Normalized();
        Vector3 aside = At(75f, 0f, 60f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(aside.X, aside.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(180)) yield return x;
        foreach (var (name, way, mid, tall) in new[] {
            ("front", Way(0f, 0f, -1f), At(-2f, 12f, -14.5f), 40f), ("above", Way(0f, 1f, 0.001f), At(-2f, 6.5f, -13.5f), 66f),
            ("port", Way(-1f, 0f, 0f), At(-0.5f, 12f, -11.5f), 40f), ("quarter", Way(-0.506f, 0.469f, -0.723f), At(-2f, 9.5f, -13.5f), 55f) })
            foreach (bool flat in new[] { true, false })
            {
                Vector3 eye = mid + way * (flat ? 70f : name == "above" ? 75f : 62f), up = way.Y > 0.98f ? Way(0f, 0f, -1f) : Vector3.Up;
                if (!flat && up == Vector3.Up) eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.7f);
                _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, up), eye);
                foreach (int x in _drive.Wait(20)) yield return x;
                Camera3D cam = GetViewport().GetCamera3D();
                for (int i = 0; i < 40; i++)
                {
                    if (flat) (cam.Projection, cam.Size) = (Camera3D.ProjectionType.Orthogonal, tall);
                    yield return 0;
                }
                Save($"{name}{(flat ? "" : "-as-seen")}");
                cam.Projection = Camera3D.ProjectionType.Perspective;
            }
        // The mining laser in the port bow, close, from outside its nose: where its body meets the hull.
        foreach (var (at, b) in _v.Structure.Devices().Where(d => _v.Structure.TypeOf(d.block).Id.StartsWith("mining-laser")).ToList())
            foreach (var (name, off) in new[] { ("laser-close", new Vector3(-4f, 1.5f, -8f)), ("laser-close-other-side", new Vector3(5f, 2.5f, -7f)) })
            {
                Vector3 mid = _v.ToWorld(StructureBridge.BlockCenter(_v.Structure, at, b)), eye = mid + _v.Body.WorldRotation.ToBasis() * off;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
                foreach (int x in _drive.Wait(60)) yield return x;
                Save(name);
            }
        _game.FixedCamera = null;
    }

    /// <summary>
    /// The save proof of its rooms' dressing: every piece of the blueprint's stands on the ship, and five more go in by the player's own way, on the floor, a wall and the ceiling of one room,
    /// one of them painted; saved, loaded, set down
    /// whole and saved again. Each file reads the same and the room looks the same from the same spot.
    /// </summary>
    IEnumerable<int> Decos()
    {
        int[] b = _drawn.Rooms.Single(r => r.Name == "Main hold").Box;
        for (int i = 0; i < 600 && _v.PendingDecos > 0; i++) yield return 0;
        Check(_v.Decos.Count == _drawn.Decos && _drawn.Decos > 0, $"every decoration of its rooms stands on the ship ({_v.Decos.Count} of {_drawn.Decos})");
        int all = _v.Decos.Count + 5;
        var used = new HashSet<Int3>();
        var said = new List<string>();
        foreach (var (id, way, paint) in new[] {
            ("cargo-crate", new Int3(0, -1, 0), true), ("gas-cylinders", new Int3(0, -1, 0), false), ("tool-rack", new Int3(1, 0, 0), false), ("junction-box", new Int3(-1, 0, 0), false), ("strip-light", new Int3(0, 1, 0), false) })
        {
            if (!Decor.Shared.Catalogue.TryGet(id, out DecoPiece piece)) { said.Add($"NO {id}"); continue; }
            bool stood = false;
            foreach (Int3 place in Cells(b).OrderBy(c => MathF.Abs(c.X + 6.5f) + MathF.Abs(c.Z + 4f)))
            {
                Int3 target = new(place.X + way.X, place.Y + way.Y, place.Z + way.Z);
                if (way.X != 0 && place.Y != b[2] + 1 || _v.Structure.Has(place) || !_v.Structure.Has(target)) continue;
                int turns = way.X != 0 ? 0 : id == "cargo-crate" ? 1 : 0;
                var how = _v.PlanDeco(piece, target, place, turns);
                if (how.Why != null || how.Cells.Any(c => used.Contains(c) || c.X < b[0] || c.X > b[1] || c.Y < b[2] || c.Y > b[3] || c.Z < b[4] || c.Z > b[5])) continue;
                DecoPlaced d = _v.AddDeco(piece.Id, place, how.Yaw, how.Cells, how.Local, on: Dirs.Closest((place - target).ToVector3()));
                if (paint) for (int i = 0; i < 6; i++) _v.PaintDeco(d, (Dir)i, i % 2 == 0 ? Paint.Solid(0xc1121f) : Paint.Solid(0x2a6f97) with { Pattern = Pattern.Hazard, Grime = 2 });
                used.UnionWith(how.Cells);
                said.Add($"{id} at {place}{(paint ? ", painted" : "")}");
                stood = true;
                break;
            }
            if (!stood) said.Add($"NO PLACE for {id}");
        }
        GD.Print($"  (set-up: {string.Join("; ", said)})");
        if (!Check(_v.Decos.Count == all, $"five more of five kinds stand in the main hold, on its floor, two walls and its ceiling, one painted ({_v.Decos.Count} aboard)")) yield break;
        foreach (int x in Sun(true)) yield return x;
        _game.ClockScale = 0;
        _game.Visor.Visible = false;
        var (stand, look) = Corner(b);
        Image before = null, after = null;
        foreach (int x in Look(stand, look, b, "decos-1-dressed", i => before = i)) yield return x;

        // Out beside the ship, not far off at once: its doors work for whoever is within its reach (BlockDoors), so one left open by a sleeper put 85 m away stays open.
        Vector3 beside = At(42f, 0f, -4f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(beside.X, beside.Z) + Vector3.Up * 0.3f).ToNumerics());
        List<Int3> Ajar() => _v.Structure.Devices().Where(d => _v.Structure.TypeOf(d.block).IsDoor && d.block.Open).Select(d => d.pos).ToList();
        for (int i = 0; i < 900 && (i < 60 || Ajar().Count > 0); i++) yield return 0;
        if (!Check(Ajar().Count == 0, $"its doors shut behind the sleeper ({string.Join(", ", Ajar())})")) yield break;
        var cat = _v.Structure.Catalogue;
        string first = BlueprintLibrary.Text(_v.Structure, "Frigate, open bay");
        Structure plan = Blueprint.Load(first, cat, out List<string> errors);
        Vector3 off = _v.Body.WorldPosition.ToGodot() + new Vector3(60f, 0f, 60f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(off.X, off.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        string second = plan == null ? "" : Blueprint.Save(plan);
        Check(plan != null && errors.Count == 0 && plan.Decos.Count == all && second == first, $"saved as a blueprint, loaded and saved again, the two files read the same ({plan?.Decos.Count} pieces, {first.Length} characters{Differ(first, second)}{string.Join("; ", errors.Take(4))})");
        if (plan == null) yield break;
        _game.Zone.Remove(_v);
        foreach (int x in _drive.Wait(20)) yield return x;
        string why = null;
        Vessel again = null;
        foreach (int x in new Playthrough(_game).PlaceWhole(plan, (v, refused) => (again, why) = (v, refused))) yield return x;
        if (!Check(again != null, $"the loaded blueprint is set down whole{(again == null ? $": {why}" : "")}")) yield break;
        _v = again;
        _v.Controller?.Wake(_v.Body);
        for (int i = 0; i < 600 && _v.PendingDecos > 0; i++) yield return 0;
        _v.Storage.Add(_v.Power.Rules.Fuels[^1].Id, 200); // STAGING: fuel and a full bank, as the first had
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(420)) yield return x;
        string third = BlueprintLibrary.Text(_v.Structure, "Frigate, open bay");
        Check(_v.Decos.Count == all && third == first, $"and saved from the ship set down from it, the file still reads the same ({_v.Decos.Count} pieces{Differ(first, third)})");
        foreach (int x in Look(stand, look, b, "decos-2-loaded", i => after = i)) yield return x;
        if (before == null || after == null) yield break;
        byte[] p = before.GetData(), q = after.GetData();
        double mean = p.Length == q.Length ? p.Zip(q, (u, w) => Math.Abs(u - w)).Average() : 255;
        double off20 = p.Length == q.Length ? p.Zip(q, (u, w) => Math.Abs(u - w) > 20 ? 1.0 : 0.0).Average() : 1;
        GD.Print($"  (measured: the two pictures differ by {mean:F2} of 255 a channel on average; {off20:P1} of it by more than 20)");
    }

    /// <summary>A sleeper stands in the room and looks across it; its picture when they are asked for.</summary>
    IEnumerable<int> Look(Vector3 stand, Vector3 look, int[] b, string name, Action<Image> took)
    {
        _game.Survivor.PlaceAboard(_v, new N.Vector3(stand.X, b[2] - 0.45f, stand.Z));
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in _drive.LookAt(At(look.X, look.Y, look.Z), 90)) yield return x;
        if (_shots == null) yield break;
        Directory.CreateDirectory(_shots);
        Image i = GetViewport().GetTexture().GetImage();
        i.Convert(Image.Format.Rgb8);
        took(i);
        Save(name);
    }

    /// <summary>The first lines two files differ in, for a failure's text.</summary>
    static string Differ(string a, string b)
    {
        if (a == b) return "";
        string[] p = a.Split('\n'), q = b.Split('\n');
        var odd = p.Except(q).Take(4).Select(l => $"lost \"{l}\"").Concat(q.Except(p).Take(4).Select(l => $"new \"{l}\""));
        return $"; {p.Length} lines and {q.Length}: {string.Join(", ", odd)}";
    }

    /// <summary>How far over the ground each leg's underside and the ramp's foot are, as it stands now.</summary>
    (List<float> Gaps, float Belly) Feet(string when)
    {
        float over(Vector3 p) => p.Y - _game.Zone.Grounds.Top(p.X, p.Z);
        LandingGear gear = _v.Controller.Gear;
        // A leg reaches down to the ground under it, no further than its length: what is left under its foot is its gap.
        var legs = Enumerable.Range(0, gear.Count).Select(i => (Face: over(_v.Body.WorldPoint(gear.Leg(i).Hip).ToGodot()), gear.Leg(i).Length)).ToList();
        var gaps = legs.Select(l => MathF.Max(0f, l.Face - l.Length)).ToList();
        var foot = Enumerable.Range(-20, 40).Select(x => over(At(x, -1.5f, -31))).ToList();
        GD.Print($"  (measured {when}: the ramp's foot {foot.Min():F2} to {foot.Max():F2} m over the ground under it, drawn 0.4; its legs' faces {string.Join(", ", legs.Select(l => l.Face.ToString("F2")))} m up, so {string.Join(", ", gaps.Select(l => l.ToString("F2")))} m under its feet, {(gear.Attached ? "attached" : "not attached")})");
        for (int i = 0; i < gear.Count; i++)
        {
            GearLeg leg = gear.Leg(i);
            Vector3 hip = _v.Body.WorldPoint(leg.Hip).ToGodot();
            float ground = _game.Zone.Grounds.Top(hip.X, hip.Z);
            GD.Print($"    (leg {i} at {leg.Hip.X:F1}, {leg.Hip.Y:F1}, {leg.Hip.Z:F1}: its face {legs[i].Face:F2} m over the ground, its reach {leg.Length:F2} m full out, so out {Math.Clamp(legs[i].Face, 0f, leg.Length):F2} of it ({Math.Clamp(legs[i].Face / leg.Length, 0f, 1f):P0}); gap {gaps[i]:F2}; the ground there {ground:F2} m up)");
        }
        // The ground under all of it, and how steep it is there: over any 8 m of it, and from its lowest point to its highest.
        var (lo, hi) = _v.Structure.Bounds();
        float Ground(float x, float z) { Vector3 p = At(x, 0f, z); return _game.Zone.Grounds.Top(p.X, p.Z); }
        var under = (from x in Enumerable.Range(0, (hi.X - lo.X) / 2 + 1) from z in Enumerable.Range(0, (hi.Z - lo.Z) / 2 + 1) select (X: lo.X + 2f * x, Z: lo.Z + 2f * z, Y: Ground(lo.X + 2f * x, lo.Z + 2f * z))).ToList();
        float steepest = under.Max(q => MathF.Max(MathF.Abs(Ground(q.X + 8f, q.Z) - q.Y), MathF.Abs(Ground(q.X, q.Z + 8f) - q.Y)));
        GD.Print($"    (the ground under its {hi.X - lo.X + 1} by {hi.Z - lo.Z + 1} m: {under.Min(q => q.Y):F2} to {under.Max(q => q.Y):F2} m up, a rise of {under.Max(q => q.Y) - under.Min(q => q.Y):F2} m; the steepest 8 m of it rise {steepest:F2} m, {Mathf.RadToDeg(MathF.Atan(steepest / 8f)):F1}°)");
        PlaceOnLegsTest.Stood on = PlaceOnLegsTest.Look(_game.Zone, _v);
        GD.Print($"    (its hull's lowest underside {on.Belly:F2} m over the ground, at {_v.Body.InParentToLocal(on.Lowest.ToNumerics()):F1} of it)");
        return (gaps, on.Belly);
    }

    /// <summary>With --legs=DIR: the foot that hangs highest and the hull's lowest underside, each from beside it.</summary>
    IEnumerable<int> FootView(List<float> gaps)
    {
        if (Arg("legs") is not string dir) yield break;
        _game.Visor.Visible = false;
        PlaceOnLegsTest.Stood on = PlaceOnLegsTest.Look(_game.Zone, _v);
        Vector3 middle = _v.Body.WorldPosition.ToGodot(), hip = _v.Body.WorldPoint(_v.Controller.Gear.Leg(gaps.IndexOf(gaps.Max())).Hip).ToGodot();
        foreach (var (name, at) in new[] { ("foot", hip), ("hull", on.Lowest) })
            foreach (float turn in new[] { -0.5f, 0.5f })
            {
                Vector3 mark = at with { Y = _game.Zone.Grounds.Top(at.X, at.Z) + 0.6f };
                Vector3 eye = mark + ((at - middle) with { Y = 0f }).Normalized().Rotated(Vector3.Up, turn) * 6f;
                eye.Y = _game.Zone.Grounds.Top(eye.X, eye.Z) + 0.9f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(mark - eye, Vector3.Up), eye);
                foreach (int x in _drive.Wait(60)) yield return x;
                GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}{(turn < 0f ? "-a" : "-b")}.png");
            }
        // The ramp's foot: from ahead of its middle, from each end along it, as one walking up to it sees it.
        foreach (var (name, x, z, to) in new[] { ("ramp-ahead", 0f, -44f, 0f), ("ramp-port", -27f, -39f, -14f), ("ramp-starboard", 27f, -39f, 14f) })
        {
            Vector3 eye = At(x, 0f, z), mark = At(to, -1f, -33f);
            eye.Y = _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.6f;
            _game.FixedCamera = new Transform3D(Basis.LookingAt(mark - eye, Vector3.Up), eye);
            foreach (int x2 in _drive.Wait(60)) yield return x2;
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    static string Said(List<string> l) => l.Count == 0 ? "" : $" (leaking: {string.Join(", ", l)})";

    // ---- Figures -------------------------------------------------------------------------------------

    void Weigh(string how, double mass, double lift)
    {
        Figures d = _drawn.Figures;
        StructureStats st = StructureStats.Compute(_v.Structure);
        double g = _v.Stats.UpwardThrust / (_v.Stats.Mass * G);
        double cargo = st.CargoMass;
        GD.Print($"FIGURES {how}: {_v.Stats.Mass:F1} t ({cargo:F1} t of it in its holds), drawn {mass:F1}; lift {g:F2} g, drawn {lift:F2}; body {_v.Body.Mass / 1000f:F1} t; "
            + $"holds {_v.Storage.CapacitySu:F0} SU, drawn {d.Cargo:F0}; generators {st.PowerOut:F1} MW, drawn {d.PowerMW:F1}; bank {st.BankMW:F1} MW, drawn {d.BankMW:F1}; hover at 1 g {st.HoverMW(CoreMode.Flight, G):F1} MW; "
            + $"forward {_v.Stats.Accel(ShipHandling.Handling.Direction.Forward):F1} m/s², brakes {_v.Stats.Accel(ShipHandling.Handling.Direction.Back):F1}, turns {_v.Stats.TurnRate:F1}°/s; here {_v.Stats.PlanetGravity:F2} m/s²");
        bool near(double a, double b, double by) => Math.Abs(a - b) <= by;
        Check(near(_v.Stats.Mass - (how == "empty" ? cargo : 0), mass, 2) && near(g * (how == "empty" ? _v.Stats.Mass / (_v.Stats.Mass - cargo) : 1), lift, 0.015) && near(_v.Storage.CapacitySu, d.Cargo, 1) && near(st.PowerOut, d.PowerMW, 0.5) && near(st.BankMW, d.BankMW, 0.5),
            $"{how} it weighs, lifts, powers and carries what the drawing says");
    }

    // ---- Flight --------------------------------------------------------------------------------------

    float Height() => _v.Body.WorldPosition.Y - _game.Zone.Grounds.Natural(_v.Body.WorldPosition.X, _v.Body.WorldPosition.Z);

    /// <summary>Under the game's own keys: up 60 m (over the trees), hands off, a second of W and a stop, back over its spot and down.</summary>
    IEnumerable<int> Flight(string how)
    {
        Controls c = _game.Controls;
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        if (!Check(_game.Survivor.Sit(_v, Pilots), $"{how}: a sleeper sits in its command chair")) yield break;
        foreach (int x in _drive.Wait(60)) yield return x;
        int blocks = _v.Structure.BlockCount;
        float hull = _v.Body.Integrity, ground = Height(), was = 0f, best = 0f;
        Vector3 start = _v.Body.WorldPosition.ToGodot();
        double charge = _v.Power.ChargeMJ;
        c.Hold(Key.Space);
        int t = 0;
        for (; t < 1800 && Height() < ground + 60f; t++)
        {
            if (t % 15 == 0) (best, was) = (MathF.Max(best, (_v.Body.WorldVelocity.Y - was) * 4f), _v.Body.WorldVelocity.Y);
            yield return 0;
        }
        c.Hold(Key.Space, false);
        Check(Height() >= ground + 60f, $"{how}: it lifts off and climbs 60 m in {t / 60f:F1} s (at most {best:F1} m/s², so {(best + _v.Stats.PlanetGravity) / G:F2} g of lift used; {_v.Controller?.ConsoleMessage})");
        for (t = 0; t < 900 && MathF.Abs(_v.Body.WorldVelocity.Y) > 0.3f; t++) yield return 0;
        float held = Height();
        foreach (int x in _drive.Wait(300)) yield return x;
        Check(MathF.Abs(Height() - held) < 1f && _v.GravityHolds, $"{how}: hands off it hovers ({Height() - held:+0.00;-0.00} m in 5 s), its gravity on; bank {_v.Power.ChargeMJ:F0} of {_v.Power.CapacityMJ:F0} MJ, from {charge:F0}, supply {_v.Power.Supply:P0}");
        c.Hold(Key.W);
        foreach (int x in _drive.Wait(60)) yield return x;
        c.Hold(Key.W, false);
        float fast = _v.Body.WorldVelocity.Length();
        for (t = 0; t < 1800 && _v.Body.WorldVelocity.Length() > 1f; t++) yield return 0;
        Check(fast > 5f && t < 1800 && _v.Structure.BlockCount == blocks, $"{how}: it flies forward to {fast:F0} m/s in a second and stops {t / 60f:F1} s after letting go, whole");
        var pilot = new Pilot(_game, _drive);
        for (t = 0; t < 60 * 90; t++)
        {
            Vector3 p = _v.Body.WorldPosition.ToGodot();
            if (new Vector2(p.X - start.X, p.Z - start.Z).Length() < 1.5f && _v.Body.WorldVelocity.Length() < 0.5f) break;
            pilot.Creep(_v, start, true);
            yield return 0;
        }
        c.ReleaseAll();
        var heights = new Queue<float>();
        for (t = 0; t < 150 * 60 && !_v.Controller.Frozen; t++)
        {
            float agl = Height() - ground;
            heights.Enqueue(agl);
            float wanted = agl > 25f ? -6f : agl > 6f ? -2.5f : -1f, vy = heights.Count > 30 ? (agl - heights.Dequeue()) * 2f : wanted;
            bool down = heights.Count >= 30 && MathF.Abs(vy) < 0.2f;
            c.Hold(Key.Ctrl, !down && _v.Body.WorldVelocity.Y > wanted + 0.5f);
            c.Hold(Key.Space, !down && _v.Body.WorldVelocity.Y < 2f * wanted - 1f);
            yield return 0;
        }
        c.ReleaseAll();
        Check(_v.Controller.Frozen && _v.Controller.Gear.Attached && MathX.Up(_v.Body.WorldRotation).Y > 0.97f && _v.Structure.BlockCount == blocks && _v.Body.Integrity >= hull - 0.01f,
            $"{how}: it lands on its legs and settles upright, whole (up {MathX.Up(_v.Body.WorldRotation).Y:F3}, {Height() - ground:+0.00;-0.00} m against where it stood, {_v.Structure.BlockCount} of {blocks} blocks, hull {_v.Body.Integrity:F0} of {hull:F0})");
        Feet($"{how}, landed");
        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    // ---- The ramp ------------------------------------------------------------------------------------

    /// <summary>
    /// A sleeper gets into the bay from the open ground ahead, where the ramp's foot is lowest over the ground and where it is highest: walking with
    /// nothing but W, then jumping at it, then on the jetpack.
    /// </summary>
    IEnumerable<int> Board(string how)
    {
        N.Vector3 Mine(Vector3 p) => N.Vector3.Transform(p.ToNumerics() - _v.Body.WorldPosition, N.Quaternion.Inverse(_v.Body.WorldRotation)) - N.Vector3.Transform(At(0, 0, 0).ToNumerics() - _v.Body.WorldPosition, N.Quaternion.Inverse(_v.Body.WorldRotation));
        float gap(float x) => Enumerable.Range(0, 4).Max(k => At(x, -1.5f, -31.7f - 0.3f * k).Y - _game.Zone.Grounds.Top(At(x, 0, -31.7f - 0.3f * k).X, At(x, 0, -31.7f - 0.3f * k).Z));
        var lanes = Enumerable.Range(-17, 34).Select(x => (float)x).OrderBy(gap).ToList();
        foreach (var (lane, where) in new[] { (lanes[0], "lowest"), (lanes[^1], "highest") })
        {
            string by = null;
            Vector3 eye = At(lane + 8f, 1.5f, -39f), mid = At(lane, 0f, -31f);
            eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.2f);
            foreach (string way in new[] { "walking", "jumping", "on the jetpack" })
            {
                Vector3 from = At(lane, 0f, -40f);
                _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(from.X, from.Z) + Vector3.Up * 0.3f).ToNumerics());
                foreach (int x in _drive.UntilSettled(20)) yield return x;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
                int t = 0, shot = 0;
                foreach (int x in _drive.WalkStraight(At(lane, 1.5f, -19f), 0.6f, 60 * 12))
                {
                    N.Vector3 at = Mine(_game.Survivor.WorldFeet);
                    if (way == "jumping") _game.Controls.Hold(Key.Space, t % 60 < 4 && at.Z < -31.5f && at.Z > -35f);
                    if (way == "on the jetpack") _game.Controls.Hold(Key.Space, at.Z > -35f && at.Z < -28f && at.Y < 0.5f);
                    t++;
                    yield return x;
                    if (_shots != null && (shot == 0 && at.Z > -33f || shot == 1 && at.Z > -29.5f)) Save($"ramp-{how}-{where}-{way.Split(' ')[^1]}-{(shot++ == 0 ? "at-its-foot" : "on-it")}");
                }
                _game.Controls.Hold(Key.Space, false);
                foreach (int x in _drive.Wait(20)) yield return x;
                N.Vector3 got = Mine(_game.Survivor.WorldFeet);
                bool aboard = got.Z > -22f && got.Y > 1.3f;
                if (!aboard && shot < 2 && _shots != null) Save($"ramp-{how}-{where}-{way.Split(' ')[^1]}-stopped");
                GD.Print($"  (measured, {how}, the ramp's foot at its {where}, {gap(lane):F2} m up: {way}, {(aboard ? "aboard" : "not aboard")}, the feet at {got.X:F1}, {got.Y:F1}, {got.Z:F1} of the ship)");
                _game.FixedCamera = null;
                if (aboard) { by = way; break; }
            }
            Check(by != null, $"{how}: a sleeper gets into the bay from the ground where the ramp's foot is {where}, {gap(lane):F2} m up: {by ?? "no way in"}");
        }
        if (_shots == null) yield break;
        foreach (var (name, x, z) in new[] { ("front-starboard", 45f, -50f), ("starboard", 62f, 0f) })
        {
            Vector3 eye = At(x, 6f, z), mid = At(0f, 4f, -4f);
            eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.7f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
            foreach (int n in _drive.Wait(40)) yield return n;
            Save($"ramp-{how}-{name}");
        }
        _game.FixedCamera = null;
    }

    // ---- Lamps ---------------------------------------------------------------------------------------

    /// <summary>
    /// How many of a room's lamps throw light while a sleeper stands in it, where its picture is taken from. A structure lights the few lamps nearest
    /// whoever looks (StructureMesh.UpdateLights), so a big room's others only glow. Measured, no bar on it: more at once is the ship lights' own job.
    /// </summary>
    IEnumerable<int> Lamps()
    {
        foreach (string name in new[] { "Open bay", "Main hold", "Air plant", "Boarding hall", "Bay gallery", "Cabin 2", "Ready room", "Bridge" })
        {
            Drawn d = _drawn.Rooms.Single(r => r.Name == name);
            int[] b = d.Box;
            var (stand, look) = Corner(b);
            _game.Survivor.PlaceAboard(_v, new N.Vector3(stand.X, b[2] - 0.45f, stand.Z));
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in _drive.LookAt(At(look.X, look.Y, look.Z), 60)) yield return x;
            var own = _v.Structure.Devices().Where(p => _v.Structure.TypeOf(p.block).IsLight).Select(p => p.pos)
                .Where(p => p.X >= b[0] && p.X <= b[1] && p.Y >= b[2] && p.Y <= b[3] + 1 && p.Z >= b[4] && p.Z <= b[5]).ToList();
            var lit = _v.View.FindChildren("*", "OmniLight3D", true, false).Cast<OmniLight3D>().Where(l => l.IsVisibleInTree() && l.LightEnergy > 0.01f).ToList();
            var here = lit.Where(l => own.Any(p => At(p.X, p.Y, p.Z).DistanceTo(l.GlobalPosition) < 0.9f)).ToList();
            float drop = own.Count == 0 ? 0f : own.Max(p => p.Y) - (b[2] - 0.5f);
            GD.Print($"  (measured, lamps in {name}: {own.Count}, of which {here.Count} throw light; {lit.Count} throw light on the whole ship; reach {(here.Count == 0 ? 0f : here.Min(l => l.OmniRange)):F1} to {(here.Count == 0 ? 0f : here.Max(l => l.OmniRange)):F1} m, the floor {drop:F1} m under them)");
        }
    }

    // ---- The outside ---------------------------------------------------------------------------------

    /// <summary>STAGING: the three craft the bay is drawn for, set down on its floor in their drawn outlines, noses to the mouth.</summary>
    List<Vessel> ParkCraft()
    {
        var parked = new List<Vessel>();
        foreach (Outline o in _drawn.Craft)
        {
            string file = o.Name switch { "Light fighter" => "dart", "Skiff" => "starter", "Rover" => "rover", _ => throw new InvalidOperationException(o.Name) };
            Structure s = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own($"data/blueprints/{file}.gbp")), GameData.Shared.Catalogue, out _));
            var (lo, hi) = s.Bounds();
            bool fits = hi.X - lo.X == o.Box[1] - o.Box[0] && hi.Z - lo.Z == o.Box[5] - o.Box[4];
            Vector3 at = At(o.Box[0] - lo.X, o.Box[2] - 0.5f, o.Box[4] - lo.Z);
            Vessel c = Vessel.Spawn(_game.Zone, s, at.ToNumerics() + N.Vector3.UnitY * 4f, MathX.Heading(_v.Body.WorldRotation), landed: true);
            float feet = c.Body.Shape.FeetBelowOrigin;
            if (c.Spec != null) foreach (var g in c.Spec.LandingGear) feet = MathF.Max(feet, -g.Position.Y + g.Length);
            c.Controller.PlaceLanded(c.Body, at.ToNumerics() + N.Vector3.UnitY * (feet + 0.02f), MathX.Heading(_v.Body.WorldRotation));
            parked.Add(c);
            GD.Print($"  (set-up: the {c.Name} put on the bay's floor in the {o.Name}'s outline, {(fits ? "its size as drawn" : "NOT its drawn size")})");
        }
        return parked;
    }

    /// <summary>The outside set, after a landing: a sleeper beside the ramp for size, the three craft in the bay, the side in shade, night, and space.</summary>
    IEnumerable<int> Outside()
    {
        IEnumerable<int> Shot(string name, Vector3 eye, Vector3 mid, bool ground = true)
        {
            if (ground) eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.7f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(40)) yield return x;
            Save(name);
        }
        _game.Visor.Visible = false;
        Vector3 by = At(22.5f, 0f, -33f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(by.X, by.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        foreach (int x in Shot("50-sleeper-by-the-ramp", At(33f, 2f, -50f), At(10f, 4f, -28f))) yield return x;

        List<Vessel> parked = ParkCraft();
        foreach (int x in _drive.Wait(120)) yield return x;
        foreach (int x in Shot("51-three-craft-front", At(0f, 6f, -58f), At(0f, 5f, -20f))) yield return x;
        foreach (int x in Shot("52-three-craft-close", At(-12f, 5f, -40f), At(3f, 4f, -14f))) yield return x;
        GD.Print($"  (measured: after two seconds the craft are {string.Join(", ", parked.Select(c => $"{c.Name} {c.Body.WorldPosition.Y - At(0, 1.5f, 0).Y:F2} m over the floor"))})");
        foreach (Vessel c in parked) _game.Zone.Remove(c);
        foreach (int x in _drive.Wait(20)) yield return x;

        Vector3 mid = At(0f, 5f, -4f), sun = _game.Zone.Sky.ToSun;
        Vector3 away = new Vector3(-sun.X, 0f, -sun.Z).Normalized();
        foreach (int x in Shot("53-shade", mid + away * 78f + Vector3.Up * 10f, mid)) yield return x;
        foreach (int x in Sun(false)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        foreach (int x in Shot("54-night-front-starboard", At(45f, 12f, -58f), mid)) yield return x;
        foreach (int x in Shot("55-night-back-port", At(-50f, 14f, 55f), mid)) yield return x;

        foreach (int x in Sun(true)) yield return x;
        _game.FixedCamera = null;
        if (!Check(_game.Survivor.Sit(_v, Pilots), "a sleeper sits in its command chair for the climb")) yield break;
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Controls.Hold(Key.Space);
        int t = 0;
        for (; t < 60 * 150 && !_game.InOrbit; t++) yield return 0;
        for (int i = 0; i < 60 * 8 && _game.InOrbit; i++) yield return 0;
        _game.Controls.ReleaseAll();
        if (!Check(_game.InOrbit && _v.Structure.BlockCount > 0, $"it climbs from the ground into orbit, empty, in {t / 60f:F0} s ({_v.Controller?.ConsoleMessage})")) yield break;
        for (int i = 0; i < 60 * 30 && _v.Body.WorldVelocity.Length() > 1f; i++) yield return 0;
        // Moving with it, as it may still drift: each eye is taken from where it is as the picture is.
        foreach (var (name, x, y, z) in new[] { ("56-space-front-starboard", 52f, 22f, -62f), ("57-space-back-port", -54f, 20f, 60f), ("58-space-below", 30f, -48f, -40f) })
        {
            for (int i = 0; i < 40; i++)
            {
                Vector3 eye = At(x, y, z);
                _game.FixedCamera = new Transform3D(Basis.LookingAt(At(0f, 5f, -4f) - eye, _v.Body.WorldRotation.ToBasis() * Vector3.Up), eye);
                yield return 0;
            }
            Save(name);
        }
        _game.FixedCamera = null;
    }

    // ---- Pictures ------------------------------------------------------------------------------------

    IEnumerable<int> Pictures()
    {
        Directory.CreateDirectory(_shots);
        var lost = new List<string>(); // (the pictures that didn't reach the disk)
        foreach (int x in Sun(true)) yield return x;
        _game.ClockScale = 0;
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 130f)} trees and boulders felled round it for the pictures)");
        _game.Visor.Visible = false;
        var (lo, hi) = _v.Structure.Bounds();
        Vector3 mid = At((lo.X + hi.X) / 2f, 8f, (lo.Z + hi.Z) / 2f);
        Vector3 Way(float x, float y, float z) => (_v.Body.WorldRotation.ToBasis() * new Vector3(x, y, z)).Normalized();
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(mid.X + 55f, mid.Z + 55f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(180)) yield return x;
        // The bow is -z: named for where the camera is.
        foreach (var (name, way, off) in new[] {
            ("01-front", Way(0f, 0.16f, -1f), 78f), ("02-front-starboard", Way(0.75f, 0.42f, -1f), 84f), ("03-starboard", Way(1f, 0.16f, 0f), 80f), ("04-back-starboard", Way(0.75f, 0.42f, 1f), 84f),
            ("05-back", Way(0f, 0.16f, 1f), 78f), ("06-back-port", Way(-0.75f, 0.42f, 1f), 84f), ("07-port", Way(-1f, 0.16f, 0f), 80f), ("08-front-port", Way(-0.75f, 0.42f, -1f), 84f), ("09-above", Way(0f, 1f, 0.001f), 92f) })
        {
            Vector3 eye = mid + way * off, up = way.Y > 0.98f ? Way(0f, 0f, -1f) : Vector3.Up;
            if (up == Vector3.Up) eye.Y = MathF.Max(eye.Y, _game.Zone.Grounds.Top(eye.X, eye.Z) + 1.7f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, up), eye);
            foreach (int x in _drive.Wait(40)) yield return x;
            if (!Save(name)) lost.Add(name);
        }
        _game.FixedCamera = null;
        // Inside: a sleeper stands in the corner of each room that sees the most of it, and looks across it.
        int k = 10;
        string[] first = { "Open bay", "Bridge", "Corridor" }; // (the ones asked for first)
        foreach (Drawn d in _drawn.Rooms.OrderBy(d => (Array.IndexOf(first, d.Name) + first.Length + 1) % (first.Length + 1)))
        {
            var (stand, look) = Corner(d.Box);
            _game.Survivor.PlaceAboard(_v, new N.Vector3(stand.X, d.Box[2] - 0.45f, stand.Z));
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (int x in _drive.LookAt(At(look.X, look.Y, look.Z), 60)) yield return x;
            string name = $"{k++}-deck{d.Deck}-{d.Name.ToLowerInvariant().Replace(' ', '-')}";
            if (!Save(name)) lost.Add(name);
        }
        Check(lost.Count == 0 && k == 10 + _drawn.Rooms.Count, $"pictures of {k - 10} rooms and 9 sides in {_shots}{(lost.Count > 0 ? $"; not saved: {string.Join(", ", lost)}" : "")}");
    }

    /// <summary>
    /// Each dressed room from its door, at a standing sleeper's eyes: by day and at night, each also with every lamp outside the room off, which shows
    /// whether its own light it. One folder a room.
    /// </summary>
    IEnumerable<int> Rooms(string into)
    {
        _game.ClockScale = 0;
        _game.Visor.Visible = false;
        string[] only = Arg("only")?.Split(',') ?? []; // --only=Medbay,Reactor room: just these
        Structure s = _v.Structure;
        var lamps = s.Devices().Where(p => s.TypeOf(p.block).IsLight).Select(p => (p.pos, set: s.LightAt(p.pos))).ToList();
        foreach (bool day in new[] { true, false })
        {
            foreach (int x in Sun(day)) yield return x;
            foreach (var room in _drawn.Views.GroupBy(v => v.Name).Where(g => only.Length == 0 || only.Contains(g.Key)))
            {
                string dir = Path.Combine(into, room.Key.ToLowerInvariant().Replace(' ', '-'));
                Directory.CreateDirectory(dir);
                string[] one = _drawn.Joined.Where(j => j.Contains(room.Key)).SelectMany(j => j).Append(room.Key).ToArray(); // (a room joined to another on purpose has both rooms' lamps)
                var boxes = _drawn.Rooms.Where(r => one.Contains(r.Name)).Select(r => r.Box).ToList();
                var others = lamps.Where(l => boxes.All(b => l.pos.X < b[0] - 1 || l.pos.X > b[1] + 1 || l.pos.Y < b[2] || l.pos.Y > b[3] + 1 || l.pos.Z < b[4] - 1 || l.pos.Z > b[5] + 1)).ToList(); // (its own: in its box, in the bays of its walls or set into its ceiling)
                foreach (bool alone in new[] { false, true })
                {
                    if (alone) foreach (var l in others) s.SetLight(l.pos, l.set with { Color = 0, Color2 = 0 });
                    foreach (var (v, i) in room.Select((v, i) => (v, i)))
                    {
                        _game.Survivor.PlaceAboard(_v, new N.Vector3(v.Stand[0], v.Stand[1] - 0.45f, v.Stand[2]));
                        foreach (int x in _drive.Wait(40)) yield return x;
                        foreach (int x in _drive.LookAt(At(v.Look[0], v.Look[1], v.Look[2]), 60)) yield return x;
                        string file = Path.Combine(dir, $"{(i switch { 0 => "", 1 => "second-view-", 2 => "third-view-", _ => $"view-{i + 1}-" })}{(day ? "day" : "night")}{(alone ? "-own-lamps-only" : "")}.png");
                        Image shot = GetViewport().GetTexture().GetImage();
                        bool saved = shot.SavePng(file) == Error.Ok;
                        shot.Convert(Image.Format.Rgb8);
                        GD.Print($"  (measured: {room.Key}{(i == 0 ? "" : ", second view")}, {(day ? "day" : "night")}{(alone ? ", its own lamps only" : "")}: brightness {shot.GetData().Average(p => (double)p):F0} of 255{(saved ? "" : "; NOT SAVED")})");
                    }
                    if (alone) foreach (var l in others) s.SetLight(l.pos, l.set);
                }
            }
        }
        foreach (int x in Sun(true)) yield return x;
        if (only.Length > 0) yield break;
        if (!Check(_game.Survivor.Sit(_v, Pilots), "a sleeper sits in its command chair for the pilot's own view")) yield break;
        foreach (int x in _drive.Wait(20)) yield return x;
        _game.ThirdPerson = false; // (a seat opens the view from behind; V changes it)
        foreach (int x in _drive.Wait(90)) yield return x;
        Directory.CreateDirectory(Path.Combine(into, "bridge"));
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(into, "bridge", "pilots-view.png")) == Error.Ok ? "SHOT the pilot's view" : "could not save the pilot's view");
        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>The signs from where they are read, and the bay's two sides, at a standing sleeper's eyes: where one stands and what one looks at, in the plan's cells (z to the bow).</summary>
    IEnumerable<int> Spots(string into)
    {
        foreach (var (name, x, y, z, at) in new[] {
            ("sign-lift-deck-2", 7, 7, 18, new Vector3(7f, 8.3f, 21f)), ("sign-bridge", 7, 13, 35, new Vector3(8f, 14f, 39f)), ("sign-main-hold", -9, 2, 27, new Vector3(-9f, 4f, 21f)), ("sign-teleporter", 15, 2, 27, new Vector3(15.5f, 4f, 21f)), ("sign-main-hold-from-the-reactor", -5, 2, 8, new Vector3(-5f, 3f, 12f)),
            ("sign-workshop", -15, 2, 32, new Vector3(-21f, 4f, 33f)), ("sign-workshop-second-door", -15, 2, 25, new Vector3(-21f, 4f, 26f)), ("sign-hangar-from-the-utility", 23, 2, 22, new Vector3(20f, 3.5f, 23f)), ("sign-utility-from-the-hall", 17, 2, 19, new Vector3(20f, 3.5f, 20f)), ("sign-utility-forward", 16, 2, 32, new Vector3(20f, 3.5f, 32f)),
            ("out-of-the-lift-deck-2", 7, 7, 22, new Vector3(7f, 7.9f, 17f)), ("sign-core-from-the-medbay-door", -17, 7, 16, new Vector3(-12.5f, 8.6f, 16f)), ("sign-lounge", -14, 7, 19, new Vector3(-21f, 8f, 19.5f)), ("bay-port-side", 2, 2, 34, new Vector3(-20f, 4.5f, 34f)), ("bay-starboard-side", -2, 2, 34, new Vector3(20f, 4.5f, 34f)), ("bay-back-wall", 0, 2, 36, new Vector3(0f, 4.5f, 22f)), ("bay-mouth-inside", 0, 2, 25, new Vector3(0f, 6f, 47f)), ("bay-mouth-outside", 0, 2, 76, new Vector3(0f, 6f, 47f)),
            ("sign-utility-aft", 16, 2, 23, new Vector3(20f, 3.5f, 23f)), ("beam-port-end", 7, 13, 44, new Vector3(3f, 14.8f, 49.5f)), ("beam-starboard-end", 10, 13, 45, new Vector3(14f, 14.8f, 49.5f)),
            ("room-cabin-passage", 22, 7, 17, new Vector3(21.5f, 8.2f, 35f)), ("room-lift-lobby", 9, 2, 18, new Vector3(0f, 3.4f, 20f)), ("room-fuel-store", 0, 2, 16, new Vector3(5f, 3.2f, 14.4f)), ("room-plant-passage", 8, 2, 19, new Vector3(8f, 3.2f, 13f)), ("room-roof-airlock", 4, 13, 33, new Vector3(3f, 14f, 35f)),
            ("covering-ends-at-the-ready-room", 8, 13, 32, new Vector3(9.2f, 14.4f, 33.6f)) })
        {
            string dir = Path.Combine(into, name.StartsWith("bay") ? "open-bay" : name.StartsWith("beam") ? "bridge" : name.StartsWith("room") || name.StartsWith("covering") ? "other-rooms" : "signs");
            Directory.CreateDirectory(dir);
            if (name.EndsWith("outside")) _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(At(x, y, 13f - z).X, At(x, y, 13f - z).Z) + Vector3.Up * 0.3f).ToNumerics()); // (on the ground before it)
            else _game.Survivor.PlaceAboard(_v, new N.Vector3(x, y - 0.45f, 13f - z));
            foreach (int t in _drive.Wait(40)) yield return t;
            foreach (int t in _drive.LookAt(At(at.X, at.Y, 13f - at.Z), 60)) yield return t;
            GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png")) == Error.Ok ? $"SHOT {name}" : $"could not save {name}");
        }
    }

    /// <summary>For the pictures of what its screens show in use: up 20 m on its own lift and left to hover there, with a stocked one's stores aboard, from which its shields charge by themselves.</summary>
    IEnumerable<int> Hover()
    {
        _v.Storage.AddAll(Slice.Construction.Stores.For(_v.Structure, _game.Zone.Data, _game.Zone.Physics.Zone.Strength).Items); // STAGING: what one set down stocked comes with (BuildTool.Whole.cs)
        double had = _v.Power.ShieldHp;
        int full = 0;
        for (; full < 3600 && _v.Power.ShieldHp < _v.Power.ShieldMaxHp * 0.999; full++) yield return 0;
        GD.Print($"stocked: {_v.Storage.Contents["fold-crystal"]} fold crystal left, shield from {had:F0} to {_v.Power.ShieldHp:F0} of {_v.Power.ShieldMaxHp:F0} by itself in {full / 60f:F0} s");
        if (!_game.Survivor.Sit(_v, Pilots)) throw new InvalidOperationException("SET-UP MISS: nobody sits in its command chair");
        foreach (int x in _drive.Wait(60)) yield return x;
        float up = Height() + 20f;
        _game.Controls.Hold(Key.Space);
        for (int t = 0; t < 1800 && Height() < up; t++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in _drive.Wait(600)) yield return x;
        GD.Print($"hovering at {Height():F0} m: made {_v.Power.OutputMW:F1} of {_v.Power.GeneratorMW:F1} MW, used {_v.Power.DrawMW:F1}, bank {_v.Power.ChargeMJ / _v.Power.CapacityMJ:P0}, shield {_v.Power.ShieldHp / _v.Power.ShieldMaxHp:P0}");
    }

    /// <summary>
    /// Pictures at a standing sleeper's eyes, every lamp aboard on, from a list (--places=FILE): a line each, the picture's name, where one stands and what
    /// one looks at in the ship file's cells, and the lens in degrees. A line "@ day" or "@ night" sets the hour for those after it (night to begin with),
    /// "@ craft" parks the three craft in the bay, "@ empty" takes them out, "@ sides" is the ship's outside, and "@ from" with
    /// a name, a side, where the camera is and what it looks at, and the lens is one picture of the outside at the hour the sun is most on that side. Where one couldn't stand there it says so.
    /// </summary>
    IEnumerable<int> Places(string list, string into)
    {
        Directory.CreateDirectory(into);
        if (Arg("hover") == null) _game.ClockScale = 0; // (its power, its bank and its shields run on the clock: in use, it goes on)
        _game.Visor.Visible = false;
        float lens = _game.Settings.Fov;
        GetWindow().Size = new Vector2I(1920, 1080);
        foreach (int x in Sun(false)) yield return x;
        if (Arg("hover") != null) foreach (int x in Hover()) yield return x;
        List<Vessel> parked = [];
        foreach (string line in File.ReadLines(list).Where(l => l.Length > 0 && l[0] != '#'))
        {
            string[] t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t[0] == "@")
            {
                if (t[1] is "day" or "night") foreach (int x in Sun(t[1] == "day")) yield return x;
                else if (t[1] == "craft") { parked = ParkCraft(); foreach (int x in _drive.Wait(120)) yield return x; }
                else if (t[1] == "empty") { foreach (Vessel c in parked) _game.Zone.Remove(c); parked = []; }
                else if (t[1] == "sides") foreach (int x in Sides(into)) yield return x;
                else if (t[1] == "from") foreach (int x in From(t, into)) yield return x;
                else throw new InvalidOperationException($"SET-UP MISS: no such line in {list}: {line}");
                continue;
            }
            float[] n = t.Skip(1).Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _game.Settings.Fov = n[6];
            _game.Camera.Fov = n[6];
            _game.Survivor.PlaceAboard(_v, new N.Vector3(n[0], n[1] - 0.45f, n[2]));
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (int x in _drive.LookAt(At(n[3], n[4], n[5]), 60)) yield return x;
            Vector3 off = MathX.Unrotate(_v.Body.WorldRotation, (_game.Survivor.WorldFeet - At(n[0], n[1] - 0.45f, n[2])).ToNumerics()).ToGodot();
            if (off.Length() > 0.3f || !_game.Survivor.Body.OnFloor) GD.Print($"NOT ON FREE FLOOR {t[0]}: it stands {off:F2} m from there{(_game.Survivor.Body.OnFloor ? "" : ", on no floor")}");
            Image shot = GetViewport().GetTexture().GetImage();
            GD.Print(shot.SavePng(Path.Combine(into, t[0] + ".png")) == Error.Ok ? $"SHOT {t[0]}, {shot.GetWidth()} x {shot.GetHeight()}, lens {_game.Camera.Fov:F0}" : $"could not save {t[0]}");
        }
        _game.Settings.Fov = lens;
    }

    /// <summary>One picture of the outside, from a list's line: "@ from name side x y z x y z lens", in the ship file's cells, the sun where Sides has it for that side.</summary>
    IEnumerable<int> From(string[] t, string into)
    {
        float[] n = t.Skip(4).Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 130f);
        _game.Zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        Vector3 way = t[3] switch { "front" => Vector3.Forward, "starboard" => Vector3.Right, "back" => Vector3.Back, "port" => Vector3.Left, _ => throw new InvalidOperationException($"SET-UP MISS: no side {t[3]}") };
        Vector3 off = ((_v.Body.WorldRotation.ToBasis() * way) with { Y = 0f }).Normalized(), eye = At(n[0], n[1], n[2]);
        Harness.TimeOfDay(_game.Zone, Enumerable.Range(0, 96).Select(k => k / 96.0).Where(k => _game.Zone.Sky.SunAt(k).Y > 0.3f).MaxBy(k => _game.Zone.Sky.SunAt(k).Dot(off)));
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(At(0f, 0f, 60f).X, At(0f, 0f, 60f).Z) + Vector3.Up * 0.3f).ToNumerics());
        _game.Settings.Fov = _game.Camera.Fov = n[6];
        _game.FixedCamera = new Transform3D(Basis.LookingAt(At(n[3], n[4], n[5]) - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(150)) yield return x;
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(into, t[2] + ".png")) == Error.Ok
            ? $"SHOT {t[2]}: the sun {Mathf.RadToDeg(MathF.Asin(_game.Zone.Sky.ToSun.Y)):F0}° up, {_game.Zone.Sky.ToSun.Dot(off):F2} of it straight onto the {t[3]}" : $"could not save {t[2]}");
        _game.FixedCamera = null;
    }

    /// <summary>The ship's four sides from the ground 80 m off, at a standing person's eyes: each at the hour the sun is most on it, at the hour it is most in its own shade, and at night; then the whole of it from the sunnier front corner, a little over its roof. The lens is set so the ship fills three quarters of the picture's width.</summary>
    IEnumerable<int> Sides(string into)
    {
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, _v.Body.WorldPosition.ToGodot(), 130f)} trees and boulders felled round it for the pictures)");
        _game.Zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        var (lo, hi) = _v.Structure.Bounds();
        Vector3 mid = At((lo.X + hi.X) / 2f, 8f, (lo.Z + hi.Z) / 2f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(mid.X + 55f, mid.Z + 55f) + Vector3.Up * 0.3f).ToNumerics());
        var hours = Enumerable.Range(0, 96).Select(k => k / 96.0).Where(k => _game.Zone.Sky.SunAt(k).Y > 0.3f).ToList();
        var cells = _v.Structure.Cells().Select(c => At(c.pos.X, c.pos.Y, c.pos.Z)).ToArray();
        void Frame(Vector3 eye) // the camera there, turned to the middle of what it sees of the ship, its lens as wide as that needs
        {
            Basis look = Basis.LookingAt(mid - eye, Vector3.Up);
            float across = 0f, up = 0f;
            for (int turn = 0; turn < 3; turn++)
            {
                Basis back = look.Inverse();
                float left = float.PositiveInfinity, right = float.NegativeInfinity, low = float.PositiveInfinity, high = float.NegativeInfinity;
                foreach (Vector3 cell in cells)
                {
                    Vector3 p = back * (cell - eye);
                    (left, right) = (MathF.Min(left, p.X / -p.Z), MathF.Max(right, p.X / -p.Z));
                    (low, high) = (MathF.Min(low, p.Y / -p.Z), MathF.Max(high, p.Y / -p.Z));
                }
                (across, up) = ((right - left) / 2f, (high - low) / 2f);
                if (turn < 2) look = Basis.LookingAt(look * new Vector3((left + right) / 2f, (low + high) / 2f, -1f), Vector3.Up);
            }
            Vector2I size = GetWindow().Size;
            _game.Settings.Fov = _game.Camera.Fov = Mathf.RadToDeg(2f * MathF.Atan(MathF.Max(across / 0.75f * size.Y / size.X, up / 0.85f)));
            _game.FixedCamera = new Transform3D(look, eye);
        }
        foreach (var (name, way) in new[] { ("front", Vector3.Forward), ("starboard", Vector3.Right), ("back", Vector3.Back), ("port", Vector3.Left) })
        {
            Vector3 off = (_v.Body.WorldRotation.ToBasis() * way) with { Y = 0f }, eye = mid + off.Normalized() * 80f;
            eye.Y = _game.Zone.Grounds.Top(eye.X, eye.Z) + Slice.Player.Survivor.EyeHeight;
            float On(double k) => _game.Zone.Sky.SunAt(k).Dot(off.Normalized());
            foreach (string light in new[] { "sun", "shade", "night" })
            {
                double hour = light == "sun" ? hours.MaxBy(On) : light == "shade" ? hours.MinBy(On) : Enumerable.Range(0, 96).Select(k => k / 96.0).MinBy(k => _game.Zone.Sky.SunAt(k).Y);
                Harness.TimeOfDay(_game.Zone, hour);
                Frame(eye);
                foreach (int x in _drive.Wait(150)) yield return x;
                GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(into, $"outside-{name}-{light}.png")) == Error.Ok
                    ? $"SHOT outside-{name}-{light}: the sun {Mathf.RadToDeg(MathF.Asin(_game.Zone.Sky.ToSun.Y)):F0}° up, {On(hour):F2} of it straight onto that side" : $"could not save outside-{name}-{light}");
            }
        }
        Basis ship = _v.Body.WorldRotation.ToBasis();
        var (corner, best) = new[] { new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) }.SelectMany(w => hours, (w, k) => ((ship * w).Normalized(), k)).MaxBy(c => _game.Zone.Sky.SunAt(c.k).Dot(c.Item1));
        Vector3 over = mid + corner * 80f;
        over.Y = At(0f, hi.Y + 8f, 0f).Y;
        Harness.TimeOfDay(_game.Zone, best);
        Frame(over);
        foreach (int x in _drive.Wait(150)) yield return x;
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(into, "outside-corner-sun.png")) == Error.Ok
            ? $"SHOT outside-corner-sun: the sun {Mathf.RadToDeg(MathF.Asin(_game.Zone.Sky.ToSun.Y)):F0}° up, {_game.Zone.Sky.SunAt(best).Dot(corner):F2} of it straight onto that corner, lens {_game.Camera.Fov:F0}" : "could not save outside-corner-sun");
        _game.FixedCamera = null;
    }

    /// <summary>
    /// The junctions' framed boards at a standing sleeper's eyes, by day and at night: each from where one first needs it and from close by, the bay's with
    /// the three craft parked, from beside each that shows it. Where one stands and what one looks at, in the ship file's cells.
    /// </summary>
    IEnumerable<int> Boards(string into)
    {
        string dir = Path.Combine(into, "boards");
        Directory.CreateDirectory(dir);
        _game.ClockScale = 0;
        _game.Visor.Visible = false;
        List<Vessel> parked = ParkCraft();
        foreach (int x in _drive.Wait(120)) yield return x;
        foreach (bool day in new[] { true, false })
        {
            foreach (int x in Sun(day)) yield return x;
            foreach (var (name, stand, look) in new[] {
                ("a-from-the-airlock", new Vector3(19f, 2f, -5f), new Vector3(16f, 3f, -7.4f)), ("a-close", new Vector3(16f, 2f, -5.5f), new Vector3(16f, 3f, -7.4f)),
                ("bp-from-the-fighter-port", new Vector3(-9f, 2f, -28f), new Vector3(-12f, 3f, -8.7f)), ("bp-from-the-skiff-starboard", new Vector3(-11f, 2f, -27f), new Vector3(-12f, 3f, -8.7f)), ("bp-from-4-m", new Vector3(-12f, 2f, -12.7f), new Vector3(-12f, 3f, -8.7f)),
                ("bs-from-the-fighter-starboard", new Vector3(8f, 2f, -28f), new Vector3(11f, 3f, -8.7f)), ("bs-from-the-rover-port", new Vector3(10f, 2f, -26f), new Vector3(11f, 3f, -8.7f)), ("bs-from-4-m", new Vector3(11f, 2f, -12.7f), new Vector3(11f, 3f, -8.7f)),
                ("c-from-the-reactor-room", new Vector3(-4f, 2f, -1f), new Vector3(-3f, 3f, -7.4f)), ("c-close", new Vector3(-3f, 2f, -5.5f), new Vector3(-3f, 3f, -7.4f)),
                ("d-out-of-the-lift", new Vector3(7f, 7f, -7f), new Vector3(11f, 8f, -4.6f)), ("d-close", new Vector3(11f, 7f, -6f), new Vector3(11f, 8f, -4.6f)),
                ("e-out-of-the-lift", new Vector3(7f, 13f, -13f), new Vector3(8.4f, 14f, -16f)), ("e-close", new Vector3(7f, 13f, -16f), new Vector3(8.4f, 14f, -16f)),
                ("g-out-of-the-lift", new Vector3(7f, 7f, -7f), new Vector3(2f, 8f, -4.6f)), ("g-close", new Vector3(2f, 7f, -6f), new Vector3(2f, 8f, -4.6f)),
                ("container-port", new Vector3(-13.5f, 2f, -11.2f), new Vector3(-13.5f, 2.1f, -9.4f)), ("container-starboard", new Vector3(-11.5f, 2f, -11.2f), new Vector3(-11.5f, 2.1f, -9.4f)),
                ("containers", new Vector3(-9f, 2f, -14f), new Vector3(-12.5f, 2.4f, -9f)), ("consoles", new Vector3(-1.5f, 2f, -12f), new Vector3(-1.5f, 2.6f, -9f)) })
            {
                _game.Survivor.PlaceAboard(_v, new N.Vector3(stand.X, stand.Y - 0.45f, stand.Z));
                foreach (int x in _drive.Wait(40)) yield return x;
                foreach (int x in _drive.LookAt(At(look.X, look.Y, look.Z), 60)) yield return x;
                string file = $"{name}-{(day ? "day" : "night")}";
                GD.Print(GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, file + ".png")) == Error.Ok ? $"SHOT {file}" : $"could not save {file}");
                if (!name.StartsWith("container-")) continue;
                foreach (int x in _drive.Tap(Key.E)) yield return x;
                GD.Print($"  (measured: E at the {name}, stood in the bay, opens {_game.Opened?.Title ?? "nothing"})");
                if (_game.Opened != null) foreach (int x in _drive.Tap(Key.Escape)) yield return x;
            }
        }
        foreach (Vessel c in parked) _game.Zone.Remove(c);
        foreach (int x in Sun(true)) yield return x;
    }

    /// <summary>
    /// Clear weather and the sky at a little before its brightest hour, or at its darkest, by the harness's one sum for it: the drawn sun only moves when a
    /// frame is drawn, so in a windowed run, several ticks a frame, it can't be read a tick after the clock is set.
    /// </summary>
    IEnumerable<int> Sun(bool up)
    {
        var w = _game.Zone;
        w.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        double hour = Harness.SunHour(w, up);
        Harness.TimeOfDay(w, up ? hour - 0.04 : hour);
        foreach (int x in _drive.Wait(120)) yield return x;
        GD.Print($"  (measured: {(up ? "day" : "night")}: {w.TimeOfDay * 24:F1} of 24 hours, the sun {Mathf.RadToDeg(MathF.Asin(w.Sky.ToSun.Y)):F0}° over the horizon, daylight {w.Sky.Daylight:F2})");
    }

    /// <summary>The open floor cell of a room a standing sleeper sees most of its open cells from, and the middle of what they see there.</summary>
    (Vector3 Stand, Vector3 Look) Corner(int[] b)
    {
        Structure s = _v.Structure;
        bool Free(Int3 c) => !s.TryGetBlock(c, out _, out _);
        bool Sees(Vector3 a, Vector3 z)
        {
            int n = (int)MathF.Ceiling(a.DistanceTo(z) * 3f);
            for (int i = 1; i < n; i++) { Vector3 p = a.Lerp(z, i / (float)n); if (!Free(new Int3(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z)))) return false; }
            return true;
        }
        var open = Cells(b).Where(Free).ToList();
        var marks = open.Where((_, i) => i % Math.Max(1, open.Count / 400) == 0).Select(c => new Vector3(c.X, c.Y, c.Z)).ToList();
        (Vector3, Vector3) best = default;
        float most = -1f;
        foreach (Int3 c in open.Where(c => c.Y == b[2] && Free(new Int3(c.X, c.Y + 1, c.Z))))
        {
            Vector3 eye = new(c.X, c.Y + 1.15f, c.Z);
            var seen = marks.Where(m => m.DistanceTo(eye) > 1f && Sees(eye, m)).ToList();
            if (seen.Count == 0) continue;
            Vector3 look = seen.Aggregate(Vector3.Zero, (a, m) => a + m) / seen.Count;
            look.Y = MathF.Min(look.Y, eye.Y - 0.1f);
            float score = seen.Count(m => (m - eye).AngleTo(look - eye) < 0.75f) + 0.02f * eye.DistanceTo(look);
            if (score > most) (most, best) = (score, (new Vector3(c.X, c.Y, c.Z), look));
        }
        return best;
    }

    bool Save(string name)
    {
        string file = Path.Combine(_shots, name + ".png");
        bool saved = GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok;
        GD.Print(saved ? $"SHOT {file}" : $"could not save {file}");
        return saved;
    }
}
