using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// What a sleeper leaves at another star's worlds is there when they come back (T4.3; DESIGN.md, "Find things as you left them"): in the
/// star's own space, round a world of it, on that world's ground and on its moon's, a ship, a ship shot up, a powered base with food in its
/// store, a bag, devices set down on their own and a hover bike. The sleeper folds home, that system is put away, and they fold back and
/// warp on to the world: three round trips (<c>--trips=n</c>), and after each everything is there once, where it stood, as it was left.
///
/// The shortcuts, printed: the ship set down whole (Harness); what is left set out at once, with no hand on it; the moon's ground made from
/// orbit, by the making a craft come near it starts.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/LeftThereTest.tscn
/// </summary>
public partial class LeftThereTest : FocusScene
{
    protected override double WatchdogMinutes => 45;

    Game.Game _game;
    Driver _drive;
    Spaceflight Flight => _game.Spaceflight;

    const string Ship = "ship", ShotUp = "ship shot up", Base = "powered base", Bag = "bag", Device_ = "device", Bike = "hover bike", Cellar = "base with a cellar", Work = "machine at work";

    /// <summary>One thing left: what it is and where, its ID (a bike's by its place), how it stood in its own world's frame, what it held.</summary>
    sealed record Left(string Kind, string Where, Slice.Game.WorldKey World, ulong Id, State Was);

    /// <summary>How a thing stands: its place and heading in its world's own frame (a ship's in orbit in the frame of the body carrying it), its blocks, what it holds, its bank's charge, its fuel (a device's), and what each of its containers holds alone (a structure's).</summary>
    sealed record State(N.Vector3 At, N.Quaternion Turn, Dictionary<Int3, string> Blocks, Bill Holds, double Charge, double Fuel, bool Fixed, bool Still, bool Wrecked = false, string Look = null, Dictionary<(int, int, int), Bill> Each = null);

    readonly List<Left> _left = new();

    protected override IEnumerable<int> Scenario()
    {
        if (World.WithNeighbour().FirstOrDefault() is not { } world) { Fail("no start with a star in the fold drive's reach"); yield break; }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = Path.Combine(OS.GetUserDataDir(), "left-there-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is what is left behind, not the body");
        int home = Flight.StarHere;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        // A star in reach with a world that has a moon to stand on in its own space.
        var (star, body, moon) = Flight.Stars.Galaxy.Neighbours(home, (float)ship.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next())
            .SelectMany(s => _game.Worlds.Profile.System(s) is var sys ? sys.Bodies.Where(b => b.Spec != null && b.Parent == sys.Star && b.Kind != OrbiterKind.GasGiant)
                .SelectMany(b => sys.Under(b).Where(m => m.Spec != null && WorldManager.Stays(OrbitRules.Shared, b, m)).Select(m => (s, b.Anchor, m.Anchor))) : null)
            .FirstOrDefault((-1, default, default));
        if (star < 0) throw new InvalidOperationException("SET-UP MISS: no star in reach has a world with a moon to stand on");
        Orbiter Body(Anchor a) => Flight.SystemHere.Bodies.First(b => b.Anchor == a);

        if (Arg("trace") != null) GetTree().PhysicsFrame += Trace;
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        Leave(_game.Orbit, "the star's own space", _game.Survivor.WorldFeet + new Vector3(0f, 150f, 0f));
        foreach (int x in _drive.Harness.Arrive(Body(body))) yield return x;
        Leave(_game.Zone, "the ground", _game.Survivor.WorldFeet);
        foreach (int x in Settled("the ground")) yield return x;
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        Leave(_game.Orbit, "the orbit", _game.Survivor.WorldFeet + new Vector3(0f, 150f, 0f));
        BesideMoon(moon);
        foreach (int x in MoonGround(moon)) yield return x;
        SurfaceZone there = Moon(moon);
        Leave(there, "the moon", there.Start);
        foreach (int x in _drive.Wait(120)) yield return x;
        foreach (int x in Settled("the moon")) yield return x;
        // As each stands once it has settled: what the trips are held to. (The first is out of sight round the star, in the same system.)
        foreach (Vessel v in _game.Worlds.AllZones().Where(z => z != null).SelectMany(z => z.Vessels).Where(v => _left.Any(l => l.Id == v.Id) && !v.IsBase && v.Structure.Core == null))
            throw new InvalidOperationException($"SET-UP MISS: a ship left in {_left.First(l => l.Id == v.Id).Where} has no core as it stands ({v.Structure.BlockCount} blocks)");
        for (int i = 0; i < _left.Count; i++) _left[i] = _left[i] with { Was = Now(_left[i]).Single() };
        GD.Print($"  (set-up: at {Flight.Stars.Galaxy.Name(star)}, {_left.Count} things left: {string.Join("; ", _left.GroupBy(l => l.Where).Select(g => $"in {g.Key} {string.Join(", ", g.Select(l => l.Kind))}"))})");
        int records = _left.Where(l => l.Id != 0).Select(l => l.Id).Distinct().Count();

        int trips = int.TryParse(Arg("trips"), out int n) ? n : 3;
        var faults = new Dictionary<string, List<string>>();
        for (int trip = 1; trip <= trips; trip++)
        {
            SurfaceZone was = _game.Orbit;
            SetWorking();
            // (What draws power or burns fuel does while its system is in play: held to what it has as they leave.)
            for (int i = 0; i < _left.Count; i++)
                if (Now(_left[i]) is [var s]) _left[i] = _left[i] with { Was = _left[i].Was with { Charge = s.Charge, Fuel = s.Fuel } };
            foreach (int x in _drive.Harness.FoldTo(home)) yield return x;
            foreach (int x in _drive.Wait(120)) yield return x;
            if (IsInstanceValid(was)) throw new InvalidOperationException("SET-UP MISS: home again, the other star's system wasn't put away");
            int now = Kept(out string twice);
            if (now != records) Fault(faults, "count", $"trip {trip}: {now} records of the {records} things left there{twice}");
            if (trip == 1)
                GD.Print($"  (on the disk, whole: {string.Join("; ", _left.Where(l => l.Id != 0 && _game.Worlds.Ledger.Table.TryGet(Seeds.Record(l.Id), out _)).GroupBy(l => l.Kind).Select(g => $"{g.Key} {g.Average(Size):F0} bytes{(g.First().Was.Blocks is { } b ? $" of {b.Count} blocks" : "")}"))})");
            foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            Compare("the star's own space", trip, faults);
            foreach (int x in _drive.Harness.Arrive(Body(body))) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            Compare("the ground", trip, faults);
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
            Compare("the orbit", trip, faults);
            foreach (int x in MoonGround(moon)) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            Compare("the moon", trip, faults);
        }
        GD.Print($"  (the farthest anything was from where it was left: {_farthest:F3} m)");
        string Said(string kind) => faults.TryGetValue(kind, out var f) ? $"{f.Count} not: {string.Join("; ", f.Take(6))}" : $"{_left.Count(l => l.Kind == kind)} of them, {trips} times";
        Check(!faults.ContainsKey(Ship), $"a ship left at another star's worlds is there once when they come back, where it was, with its blocks, its cargo and its charge ({Said(Ship)})");
        Check(!faults.ContainsKey(ShotUp), $"and one shot up, as it was left ({Said(ShotUp)})");
        Check(!faults.ContainsKey(Base), $"a powered base left on the ground of another star's world is there, standing fixed, with its power and its food no fresher ({Said(Base)})");
        Check(!faults.ContainsKey(Cellar), $"a base with a cellar dug under it stands where it was, whole and fixed, the ground come back round it ({Said(Cellar)})");
        Check(!faults.ContainsKey(Work), $"a machine left at work holds what its run had taken when its queue goes with its world ({Said(Work)})");
        Check(!faults.ContainsKey(Bag), $"a bag left at another star's worlds is there, with what it held ({Said(Bag)})");
        Check(!faults.ContainsKey(Device_), $"a device set down on its own at another star's worlds is there, turned as it was, with what it held and its fuel ({Said(Device_)})");
        Check(!faults.ContainsKey(Bike), $"a hover bike parked on another star's world is there ({Said(Bike)})");
        Check(!faults.ContainsKey("count"), $"and nothing of that system is kept twice or lost by the ledger ({records} records; {(faults.TryGetValue("count", out var c) ? string.Join("; ", c) : "the same after each trip")})");
    }

    /// <summary>What a thing's record takes on the disk, bytes.</summary>
    double Size(Left l) => _game.Worlds.Ledger.Table.TryGet(Seeds.Record(l.Id), out var record) ? GalHack.Persistence.RecordFile.Encode(record).Length : 0;

    /// <summary>A ship left adrift within a moon's reach: the moon carries it along on its way round.</summary>
    void BesideMoon(Anchor moon)
    {
        OrbitZone o = _game.Orbit;
        Celestial m = o.Bodies.FirstOrDefault(c => c.Body.Anchor == moon) ?? throw new InvalidOperationException("SET-UP MISS: the moon isn't in its world's orbit");
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), o.Data.Catalogue, out _));
        Vessel v = Vessel.Spawn(o, plan, m.ToWorld(N.Vector3.Normalize(new N.Vector3(0.5f, 1f, 0.3f)) * (m.ShellRadius + m.Reach) * 0.5f), 0.4f, landed: false);
        v.Storage.Add("iron-ore", 44);
        v.Power.ChargeMJ = v.Power.CapacityMJ * 0.6;
        _left.Add(new Left(Ship, "the orbit", _game.Worlds.WorldKeyOf(o), v.Id, new State(default, default, null, null, 0, 0, false, false)));
        GD.Print($"  (a ship beside {m.Name}, {(v.Body.InParentPosition.ToGodot() - m.Centre).Length() / 1000f:F1} km from its middle, {(m.Centre - o.Home.Centre).Length() / 1000f:F1} km round its world)");
    }

    int _ticks;

    /// <summary>Every five seconds, how each ship left on the ground is: what moves it, and what is left of it (<c>--trace=1</c>).</summary>
    /// <summary>STAGING: truly landed, its lowest foot (or its hull) on its ground: one put down "landed" in the air hovers there once a shot wakes it, on its own power till that is gone.</summary>
    static void SetDown(Vessel v)
    {
        float Over(N.Vector3 local) => v.Body.InParentPoint(local) is var p ? p.Y - v.Zone.Grounds.Top(p.X, p.Z) : 0f;
        float over = v.Spec?.Legs is { Length: > 0 } legs ? legs.Min(l => Over(l.Hip) - l.Length)
            : v.Structure.Cells().Min(c => Over(PhysicsSandbox.Bridges.StructureBridge.CellCenter(v.Structure, c.pos))) - v.Structure.Grid.CellSize * 0.5f;
        v.Controller.PlaceLanded(v.Body, v.Body.InParentPosition - N.Vector3.UnitY * over, GalHack.Physics.MathX.Heading(v.Body.InParentRotation));
        v.Binding.Teleport();
    }

    /// <summary>The ships left standing on a world stand: one a shot woke and left hanging on its own lift, nobody at its controls, is set down again.</summary>
    IEnumerable<int> Settled(string where)
    {
        List<Vessel> Up() => _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()).SelectMany(z => z.Vessels)
            .Where(v => _left.Any(l => l.Id == v.Id && l.Where == where && l.Kind is Ship or ShotUp) && v.Controller is { Frozen: false }).ToList();
        foreach (int x in _drive.Wait(30)) yield return x;
        for (int t = 0; t < 600 && Up().Count > 0; t++) yield return 0;
        foreach (Vessel v in Up())
        {
            GD.Print($"  (set-up: on {where} {v.Name} hangs {v.AboveGround:F1} m up, {v.Body.InParentVelocity.Length():F2} m/s: set down again)");
            SetDown(v);
        }
        foreach (int x in _drive.Wait(120)) yield return x;
        if (Up() is { Count: > 0 } up)
            throw new InvalidOperationException($"SET-UP MISS: on {where} {string.Join(", ", up.Select(v => $"{v.Name} at {v.Body.InParentPosition:F1}, {v.AboveGround:F1} m up, its feet touching {v.Controller.Gear?.Contact}, {v.Spec?.Legs?.Length ?? 0} legs"))} never came to rest");
    }

    void Trace()
    {
        if (_ticks++ % 300 != 0) return;
        foreach (Left l in _left.Where(l => l.Kind is Ship or ShotUp && l.Where is "the ground" or "the moon"))
            foreach (Vessel v in _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()).SelectMany(z => z.Vessels).Where(v => v.Id == l.Id))
                GD.Print($"  (trace {_ticks / 60} s: {l.Kind} on {l.Where}: at {v.Body.InParentPosition:F1}, {v.Body.InParentVelocity.Length():F2} m/s, at rest {v.Controller?.Frozen}, {v.Structure.BlockCount} blocks, a core {v.Structure.Core != null}, {v.Power.ChargeMJ:F1} of {v.Power.CapacityMJ:F0} MJ, power {v.PowerOn}, {v.Structure.Devices().Count(d => d.Item2.Broken)} devices broken, lift {v.Stats?.LiftMargin:F0} kN)");
    }

    static void Fault(Dictionary<string, List<string>> faults, string kind, string what)
    {
        if (!faults.TryGetValue(kind, out var list)) faults[kind] = list = new();
        list.Add(what);
        GD.Print($"  (not as it was: {kind}, {what})");
    }

    /// <summary>
    /// The ledger's records of what was left in the other star's system, now it is put away: each thing's own, and any other there of the same make under
    /// another ID (a device or bike set down, a structure of the same name, a bag holding the same), which is one of them kept twice.
    /// </summary>
    int Kept(out string twice)
    {
        ZoneLedger ledger = _game.Worlds.Ledger;
        var ours = _left.Where(l => l.Id != 0).Select(l => Seeds.Record(l.Id)).ToHashSet();
        var kept = _left.Select(l => l.World).Distinct().SelectMany(w => ledger.KeptIn(w)).ToList();
        static string Make(string type, ZoneLedger.Placing place, Bill items) => type switch
        {
            "structure" => "structure " + place.Blueprint?.Split('\n').FirstOrDefault(l => l.StartsWith("name ", StringComparison.Ordinal))?.Trim(),
            "device" => "device " + place.Item,
            _ => $"{type} {items}",
        };
        var makes = kept.Where(k => ours.Contains(k.Id)).Select(k => Make(k.Type, k.Place, k.Items)).ToHashSet();
        var copies = kept.Where(k => !ours.Contains(k.Id) && makes.Contains(Make(k.Type, k.Place, k.Items))).Select(k => Make(k.Type, k.Place, k.Items)).ToList();
        twice = copies.Count == 0 ? "" : $"; under another ID: {string.Join(", ", copies.Take(4))}";
        return kept.Count(k => ours.Contains(k.Id)) + copies.Count;
    }

    SurfaceZone Moon(Anchor moon) => _game.Orbit.Moons.First(c => c.Body.Anchor == moon).Surface;

    /// <summary>A moon's ground made and arrived, as it is when a craft comes near it, a piece a tick.</summary>
    IEnumerable<int> MoonGround(Anchor moon)
    {
        SurfaceZone m = Moon(moon);
        GD.Print($"  (set-up: {m.Name}'s ground made from orbit)");
        if (!m.Making) m.Make();
        for (int i = 0; i < 60 * 240 && !m.TryArrive(); i++) yield return 0;
        if (!m.Arrived) throw new InvalidOperationException($"SET-UP MISS: {m.Name}'s ground never arrived");
    }

    // ---- What is left ------------------------------------------------------------------------------

    void Leave(SurfaceZone zone, string where, Vector3 near)
    {
        Slice.Game.WorldKey world = _game.Worlds.WorldKeyOf(zone);
        void Add(string kind, ulong id, N.Vector3 at) => _left.Add(new Left(kind, where, world, id, new State(at, default, null, null, 0, 0, false, false)));
        bool space = zone is OrbitZone;
        // Apart, and clear of the ship the sleeper came in.
        Vector3 Spot(int i)
        {
            Vector3 at = near + new Vector3(MathF.Cos(i * MathF.Tau / 9f), 0f, MathF.Sin(i * MathF.Tau / 9f)) * 90f;
            return space ? at : new Vector3(at.X, Enumerable.Range(0, 64).Max(k => zone.Grounds.Natural(at.X - 8f + k % 8 * 2f, at.Z - 8f + k / 8 * 2f)) + 0.3f, at.Z);
        }
        Vessel Craft(int i)
        {
            Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), zone.Data.Catalogue, out _));
            Vessel v = Vessel.Spawn(zone, plan, (Spot(i) + Vector3.Up * (space ? 0f : 3f)).ToNumerics(), 0.4f + i, landed: !space);
            v.Storage.Add("iron-ore", 40 + i);
            v.Power.ChargeMJ = v.Power.CapacityMJ * 0.6;
            if (!space) SetDown(v);
            return v;
        }
        Vessel whole = Craft(0), shot = Craft(1);
        // STAGING: shot where no piece comes off it, worked out on a copy that has every hole before it (a shot lands on its world's next tick).
        int holes = 0;
        string holed = Blueprint.Save(shot.Structure);
        foreach (Int3 p in shot.Structure.Blocks().Where(b => !b.block.IsFiller && b.pos != shot.Structure.Core && shot.Structure.TypeOf(b.block).Function != "container").Select(b => b.pos).OrderBy(_ => Rolled.Next()).ToList())
        {
            if (holes == 5) break;
            Structure copy = Blueprint.Load(holed, zone.Data.Catalogue, out _) ?? throw new InvalidOperationException("SET-UP MISS: the ship to be shot isn't read back");
            if (!copy.Has(p)) continue;
            Connectivity.SplitOff(copy);
            copy.Clear(p);
            if (Connectivity.SplitOff(copy).Count > 0) continue;
            shot.Hits.Shot(p, shot.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(shot.Structure, p)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
            holed = Blueprint.Save(copy);
            holes++;
        }
        Add(Ship, whole.Id, default);
        Add(ShotUp, shot.Id, default);
        if (!space)
        {
            Catalogue cat = zone.Data.Catalogue;
            var s = new Structure(cat) { Name = "Outpost " + where, Mode = CoreMode.Base };
            for (int x = 0; x < 6; x++) for (int z = 0; z < 6; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            s.SetCore(new Int3(2, 1, 2), Building.Make(s, cat.CoreType), Claim.Sleepers);
            s.Set(new Int3(0, 1, 0), Building.Make(s, cat.Type("generator-t1")));
            s.Set(new Int3(4, 1, 0), Building.Make(s, cat.Type("capacitor-t1")));
            foreach (int x in new[] { 0, 1, 3, 4 }) s.Set(new Int3(x, 1, 4), Building.Make(s, cat.Type("container-t1")));
            s.DirtyChunks.Clear();
            Vessel stood = Vessel.SpawnBase(zone, s, Spot(2).ToNumerics(), 0.7f);
            stood.ClearGround();
            stood.Storage.Add(stood.Power.Rules.Fuels[^1].Id, 30);
            stood.Storage.AddAll(new Bill().Add("iron-ore", 25).Add(Food, 6, 0.3));
            foreach (var (part, i) in stood.Storage.Parts.Skip(1).Select((p, i) => (p, i))) stood.Storage.AddAll(new Bill().Add("stone", 3 + i).Add(Food, 4 + i, 0.05 + 0.2 * i), part); // (each container's food of an age of its own)
            stood.Power.ChargeMJ = stood.Power.CapacityMJ;
            Add(Base, stood.Id, default);
            Add(Cellar, Sunk(zone, Spot(7)).Id, default);
            Add(Bike, 0, zone.Bikes.Place(Spot(3), 1.1f, Slice.Vehicles.BikeModel.Styles[^1].Id).Position.ToNumerics());
        }
        zone.Loot.Spill(new Bill().Add("stone", 9).Add(Food, 3, 0.35), Spot(4), Claim.Sleepers, _game.Local);
        Add(Bag, zone.Loot.All.OrderByDescending(l => l.Position.DistanceTo(Spot(4))).Last().Id, default);
        Device pod = Device.PlaceKit(zone, zone.Data.Items.Item(Device.ClimateItem), Spot(5), 0.9f, Claim.Sleepers);
        pod.Storage.Add(whole.Power.Rules.Fuels[^1].Id, 2);
        Device maker = Device.Place(zone, zone.Data.Items.Machines.Get("survival"), "survival-constructor", Spot(6), 2.1f, Claim.Sleepers);
        maker.Storage.AddAll(new Bill().Add("iron-ore", 17).Add(Food, 2, 0.25));
        Add(Device_, pod.Id, default);
        Add(Device_, maker.Id, default);
        Device worker = Device.Place(zone, zone.Data.Items.Machines.Get("survival"), "survival-constructor", Spot(8), 0.3f, Claim.Sleepers);
        Add(Work, worker.Id, default);
    }

    /// <summary>What the machine left at work makes, and of what: one thing of one other, so what it holds counts the same however far it got.</summary>
    const string Makes = "iron-bar", From = "iron-ore";

    /// <summary>What a machine at work was given when it was last set going, in <see cref="From"/>.</summary>
    readonly Dictionary<ulong, int> _given = new();

    /// <summary>STAGING: every machine left at work set going afresh, before each trip away: its queue went with its world (T3.2's row), and it must still be at it when the sleeper folds.</summary>
    void SetWorking()
    {
        foreach (Left l in _left.Where(l => l.Kind == Work))
        {
            if (Worker(l) is not { } d) continue; // (its fault is told already)
            foreach (string id in new[] { Makes, From }) d.Storage.Remove(id, d.Storage.Count(id));
            d.Storage.Add(From, 400);
            foreach (Job j in d.Constructor.AllJobs.ToList()) d.Constructor.Cancel(j);
            _given[l.Id] = d.Storage.Count(From);
            if (_given[l.Id] < 200 || !d.Constructor.Order(Makes, _given[l.Id] / 2).Ok) throw new InvalidOperationException($"SET-UP MISS: the machine takes no order ({_given[l.Id]} {From} in it)");
        }
    }

    Device Worker(Left l) => _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()).SelectMany(z => z.Devices).FirstOrDefault(d => d.Id == l.Id);

    /// <summary>What a bill comes to in what the machine makes its things of.</summary>
    double Raw(Bill b)
    {
        Recipe r = _game.Zone.Data.Items.Item(Makes).Recipe;
        return b[From] + (double)b[Makes] / r.Count * r.InputsFor(1)[From];
    }

    /// <summary>STAGING: a base over a cellar four blocks deep, dug out as its builder would have.</summary>
    internal static Vessel Sunk(SurfaceZone zone, Vector3 spot)
    {
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Cellar", Mode = CoreMode.Base };
        for (int x = 0; x < 6; x++) for (int z = 0; z < 6; z++) for (int y = -5; y <= 0; y++)
            if (y is -5 or 0 || x is 0 or 5 || z is 0 or 5) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(2, 1, 2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(zone, s, spot.ToNumerics(), 0.7f);
        v.ClearGround();
        var dug = new HashSet<TerrainDigging.Terrain.Int3>();
        for (float x = 0.5f; x <= 4.5f; x += 0.5f) for (float y = -4.5f; y <= -0.5f; y += 0.5f) for (float z = 0.5f; z <= 4.5f; z += 0.5f)
            dug.Add(TerrainDigging.Terrain.Int3.Floor(v.ToWorld(new N.Vector3(x, y, z) * s.Grid.CellSize).ToNumerics()));
        zone.Edits.DigCells(dug.ToList());
        return v;
    }

    /// <summary>A food that spoils, slowly (its age is the share of its shelf life it has spent).</summary>
    const string Food = "trail-ration";

    // ---- As it stands ------------------------------------------------------------------------------

    /// <summary>Every one of a thing left there is now, in any world in play.</summary>
    List<State> Now(Left l)
    {
        var found = new List<State>();
        foreach (SurfaceZone z in _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()))
        {
            var o = z as OrbitZone;
            N.Vector3 At(N.Vector3 p) => o != null ? o.Home.ToGlobe(p) : p;
            N.Quaternion Turn(N.Quaternion q) => o != null ? N.Quaternion.Conjugate(o.Home.Turn) * q : q;
            if (l.Kind == Bike)
            {
                if (_game.Worlds.WorldKeyOf(z).Equals(l.World)) found.AddRange(z.Bikes.All.Select(b => new State(b.Position.ToNumerics(), GalHack.Physics.MathX.Yaw(b.Yaw), null, new Bill(), 0, 0, false, true, Look: b.Style)));
                continue;
            }
            foreach (Vessel v in z.Vessels.Where(v => v.Id == l.Id))
                found.Add(new State(o != null ? o.OwnerOf(v.Body.InParentPosition.ToGodot()).ToGlobe(v.Body.InParentPosition) : v.Body.InParentPosition,
                    o != null ? N.Quaternion.Conjugate(o.OwnerOf(v.Body.InParentPosition.ToGodot()).Turn) * v.Body.InParentRotation : v.Body.InParentRotation, v.Structure.Blocks().ToDictionary(b => b.pos, b => v.Structure.TypeOf(b.block).Id), v.Storage.Contents.Clone(), v.Power.ChargeMJ, 0,
                    v.IsBase, v.IsBase || v.Controller?.Frozen == true, !v.IsBase && v.Controller == null, Each: v.Storage.Parts.ToDictionary(p => p.At, p => new Bill(p))));
            foreach (Lootable b in z.Loot.All.Where(b => b.Id == l.Id)) found.Add(new State(At(b.Position.ToNumerics()), N.Quaternion.Identity, null, b.Storage.Contents.Clone(), 0, 0, false, true));
            foreach (Device d in z.Devices.Where(d => d.Id == l.Id))
                found.Add(new State(At(d.GlobalPosition.ToNumerics()), Turn(d.GlobalBasis.GetRotationQuaternion().ToNumerics()), null, d.Kit == DeviceKit.None ? d.Storage.Contents.Clone() : new Bill(), 0,
                    d.Kit == DeviceKit.None ? 0 : d.FuelLeft, true, true));
        }
        return found;
    }

    /// <summary>What was left in one of the four places, against how it was left.</summary>
    void Compare(string where, int trip, Dictionary<string, List<string>> faults)
    {
        foreach (Left l in _left.Where(l => l.Where == where))
        {
            var there = Now(l);
            if (l.Kind == Work) // (counted as it is asked for: it works on while its system is in play)
            {
                Device d = Worker(l);
                double held = d == null ? 0 : Raw(d.Storage.Contents) + Raw(d.Constructor.Current is { } j ? j.Recipe.InputsFor(1) : new Bill());
                if (d == null || Math.Abs(held - _given[l.Id]) > 1e-6) Fault(faults, Work, $"in {where}, trip {trip}: {(d == null ? "not there" : $"{held:F0} of its {_given[l.Id]} {From}, what it has made counted")}");
                continue;
            }
            string wrong = there.Count != 1 ? $"{there.Count} there" : Differs(l, there[0]);
            if (wrong != null) Fault(faults, l.Kind, $"in {where}, trip {trip}: {wrong}");
        }
    }

    /// <summary>The farthest anything was from where it was left, m.</summary>
    float _farthest;

    string Differs(Left l, State now)
    {
        State was = l.Was;
        SurfaceZone z = _game.Worlds.AllZones().First(z => z != null && z.IsNodeReady() && _game.Worlds.WorldKeyOf(z).Equals(l.World));
        N.Vector3 off = now.At - was.At;
        if (z is not OrbitZone) // (the map goes round: it is measured the short way)
            off = new((float)Math.IEEERemainder(off.X, z.Planet.Width), off.Y, (float)Math.IEEERemainder(off.Z, z.Planet.Height));
        float turned = 2f * MathF.Acos(Math.Clamp(MathF.Abs(N.Quaternion.Dot(now.Turn, was.Turn)), 0f, 1f)) * 180f / MathF.PI;
        _farthest = MathF.Max(_farthest, off.Length());
        if (off.Length() > 0.3f) return $"{off.Length():F2} m from where it was";
        if (turned > 1.5f) return $"turned {turned:F1}°";
        if (was.Blocks != null)
        {
            int wrong = was.Blocks.Count(b => !now.Blocks.TryGetValue(b.Key, out string t) || t != b.Value) + now.Blocks.Keys.Count(k => !was.Blocks.ContainsKey(k));
            if (wrong > 0) return $"{wrong} of its {was.Blocks.Count} blocks not as they were";
        }
        if (now.Wrecked != was.Wrecked)
        {
            Vessel v = z.Vessels.First(v => v.Id == l.Id);
            return $"{(now.Wrecked ? "a wreck with no controls now" : "whole again")}: {v.Body.Damage:F0} of its {v.Body.Integrity:F0} hull points gone, a core {v.Structure.Core != null}, {v.Structure.BlockCount} blocks, moving {v.Body.InParentVelocity.Length():F1} m/s";
        }
        if (now.Look != was.Look) return $"in look {now.Look}, in {was.Look} when left";
        if (now.Fixed != was.Fixed || now.Still != was.Still) return $"{(was.Fixed ? "standing fixed" : was.Still ? "set down" : "afloat")} then, {(now.Fixed ? "standing fixed" : now.Still ? "set down" : "afloat")} now";
        // (Fuel burns while a system is in play: what holds it may hold a little less.)
        foreach (var (id, count) in was.Holds)
        {
            bool fuel = z.Data.Items.Item(id).FuelUnits > 0;
            if (now.Holds[id] != count && !(fuel && now.Holds[id] < count && now.Holds[id] >= count * 0.8)) return $"{now.Holds[id]} of its {count} {id}";
            if (now.Holds.SpentOf(id) < was.Holds.SpentOf(id) - 0.001) return $"its {id} {now.Holds.SpentOf(id):P1} of the way to spoiling, {was.Holds.SpentOf(id):P1} when left";
        }
        // Each container its own again, its food as much older than it was as the first's (they stand in one place).
        double older = 0;
        foreach (var (at, had) in was.Each?.OrderBy(e => e.Key).ToList() ?? new())
        {
            if (!now.Each.TryGetValue(at, out Bill has)) return $"no container at {at}";
            foreach (var (id, count) in had)
                if (has[id] != count && !(z.Data.Items.Item(id).FuelUnits > 0 && has[id] < count)) return $"{has[id]} of the {count} {id} that lay in its container at {at}";
            if (had[Food] == 0) continue;
            double aged = has.SpentOf(Food) - had.SpentOf(Food);
            if (at == was.Each.Keys.Min()) older = aged;
            else if (Math.Abs(aged - older) > 0.01) return $"the {Food} in its container at {at} {has.SpentOf(Food):P1} of the way to spoiling, {had.SpentOf(Food):P1} when left, and the first one's {older:P1} on";
        }
        if (now.Holds.Any(i => was.Holds[i.Key] < i.Value)) return $"more in it than was left: {z.Data.Items.Describe(now.Holds, 6)}";
        if (was.Charge > 0 && Math.Abs(now.Charge - was.Charge) > was.Charge * 0.15) return $"its bank at {now.Charge:F1} MJ, {was.Charge:F1} when left";
        if (was.Fuel > 0 && (now.Fuel > was.Fuel + 1e-6 || now.Fuel < was.Fuel * 0.7)) return $"{now.Fuel:F1} units of fuel in it, {was.Fuel:F1} when left";
        return null;
    }
}
