using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CapitalBase.World;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Crashed capital ships and orbit's derelicts, one hull builder (HullVessel), redone from the Empyrion study
/// (docs/place-patterns.md 1.4, 5.2). First every capital site's hull on fresh seeds, built away from the world: a
/// ship's own plan, damaged, of the player's blocks, at Empyrion's sizes, 4 m decks (2 m only where crushed), rooms
/// dressed and lit for their purpose, corridors about 60% of the floor, machines and containers about 2.7 per
/// 100 m², the engines, power, gyros, warp drive, turrets, cargo and a cockpit, no fuel tanks, no core but a seat for
/// one, a tapered bow and sloped shoulders, and each hull its own. Then on a fresh world with a crashed freighter
/// forced near the start (any of its four poses): it is set down as coreless wrecks nobody waits in; a core set into
/// its core room claims it; Creative fills in what the crash and the years took; in Flight Mode nothing is missing,
/// its thrust beats its weight and it has power; and it lifts off along capital-base's clean lift-off, the ground it
/// lies in cut (within the 20,000 cells) and crumbling away. Last, a start system's derelict capital ship is the same
/// builder's, dressed.
/// </summary>
public partial class HulkTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        GalHack.Testing.Backstop.Limit(25);
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    /// <summary>A crashed freighter for a start to want, abandoned, in one of its four poses (a fresh pick each run unless given).</summary>
    public static PlanetSurface.Skies.PlaceWant Want(int? variant = null) =>
        new("crashed_freighter") { Variant = variant ?? Rolls.Of(nameof(Want)).Next(4), State = PoiState.Abandoned };

    public static PoiSite SiteOf(Game.Game game)
    {
        var all = game.Zone.Planet.Pois.Where(s => s.Family.Id == "crashed_freighter").ToList();
        PoiSite site = all.Where(s => s.Instance != null && CapitalHull.Of(s.Instance.Layout) != null).OrderBy(s => game.Zone.Places.DistanceTo(s, game.Survivor.WorldFeet)).FirstOrDefault();
        if (site == null) GD.PrintErr($"no crashed capital hulk: {all.Count} crashed freighter sites, {all.Count(s => s.Instance != null)} with a place, {all.Count(s => s.Instance != null && CapitalHull.Of(s.Instance.Layout) != null)} with a vessel plan; wanted {string.Join("; ", game.World.Places ?? System.Array.Empty<PlanetSurface.Skies.PlaceWant>())}");
        return site ?? throw new InvalidOperationException("no crashed capital hulk on this world");
    }

    /// <summary>Every block of the plan the wreck lacks, put back as Creative builds (repeatedly, as each needs a neighbour to hang on), and its broken devices mended.</summary>
    public static int Fill(Vessel v, Catalogue catalogue)
    {
        HullVessel.Result hull = v.Derelict.Hull;
        Structure intact = HullVessel.Build(hull.Plan, hull.Piece, catalogue, hull.State, hull.Seed, intact: true).Structure;
        int placed = 0;
        for (int pass = 0; pass < 8; pass++)
        {
            int before = placed;
            foreach (var (p, b) in intact.Blocks().ToList())
                if (!b.IsFiller && !v.Structure.Has(p) && GalHack.Structures.Building.Place(v.Structure, p, b, Claim.Sleepers) == PlaceError.None) placed++;
            if (placed == before) break;
        }
        foreach (var (p, b) in v.Structure.Devices().ToList()) v.Structure.SetHp(p, v.Structure.MaxHp(b));
        v.ApplyEdits();
        return placed;
    }

    IEnumerable<int> Scenarios()
    {
        string variant = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--variant="))?[10..];
        _game = new Game.Game { Interactive = false, SkipIntro = true, Mode = GalHack.Items.GameMode.Creative, World = WorldChoice.Tested with { Places = new[] { Want(variant != null ? int.Parse(variant) : null) } } };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..];
        if (only is null or "fresh") foreach (int x in Fresh()) yield return x;
        if (only is null or "fresh" or "doors") foreach (int x in HullDoors()) yield return x;
        if (only is null or "crashed") foreach (int x in Crashed()) yield return x;
        if (only is null or "adrift") foreach (int x in Adrift()) yield return x;
    }

    IEnumerable<int> Crashed()
    {
        PoiSite site = SiteOf(_game);
        CapitalHull.HullPlan plan = CapitalHull.Of(site.Instance.Layout);
        GD.Print($"-- {site.Family.Name} '{site.Instance.Layout.Variant?.Name}' ({site.Instance.State}), {plan.Pieces.Count} piece(s), {_game.Zone.Places.DistanceTo(site, _game.Survivor.WorldFeet):F0} m off --");
        Vector3 gate = _game.Zone.Planet.NearestCopy(new Vector3(site.Instance.Layout.EntranceCell.X + site.Origin.X + 0.5f, site.Origin.Y, site.Instance.Layout.EntranceCell.Z + site.Origin.Z + 0.5f), _game.Survivor.WorldFeet);
        gate.Y = _game.Zone.Grounds.Natural(gate.X, gate.Z) + 0.3f;
        _game.Survivor.PlaceOutside(gate.ToNumerics());
        for (int i = 0; i < 3600 && !_game.Zone.Hulks.Down.ContainsKey(site); i++) yield return 0;
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(_game.Zone.Hulks.Down.TryGetValue(site, out List<Vessel> wrecks) && wrecks.Count == plan.Pieces.Count, $"set down as {wrecks?.Count ?? 0} wreck(s) once the sleeper came near (built on a worker, {_game.Zone.Hulks.LastSetDownMs:F0} ms on the main thread, dressed a few pieces a tick)");
        if (wrecks == null || wrecks.Count == 0) yield break;
        Vessel v = wrecks.FirstOrDefault(w => w.Derelict.Hull?.CoreSlot != null) ?? wrecks[0];

        GD.Print("-- a coreless vessel of real blocks --");
        var stats = StructureStats.Compute(v.Structure);
        Check(wrecks.All(w => w.Structure.Core == null && w.IsDerelict), $"{v.Name}: no core, a wreck of {v.Structure.Count} blocks, {v.Decos.Count} pieces of dressing on its grid");
        var jobs = v.Structure.Devices().Where(d => v.Structure.TypeOf(d.block).Breaks).ToList();
        int Stand(string function) => jobs.Count(d => v.Structure.TypeOf(d.block).Function == function);
        Check(Stand("thruster") > 0 && Stand("generator") > 0 && stats.Containers > 0 && jobs.All(d => d.block.Broken) && stats.Thrusters + stats.Generators == 0,
            $"its devices stand broken, none counted as working: {Stand("thruster")} thrusters, {Stand("generator")} generators, {jobs.Count} in all, beside {stats.Containers} containers");
        int chairs = v.Structure.Blocks().Count(b => v.Structure.TypeOf(b.block).IsCommandChair);
        Check(wrecks.Sum(w => w.Structure.Blocks().Count(b => w.Structure.TypeOf(b.block).IsCommandChair)) >= 1, "command chairs came through");
        Check(!v.Storage.IsEmpty, "its holds carry salvage");
        int starsilver = wrecks.Sum(w => w.Storage.Count("starsilver-bar")), crystal = wrecks.Sum(w => w.Storage.Count("fold-crystal"));
        Check(starsilver > 0 && crystal > 0, $"#746: its holds carry its drives' materials: {starsilver} starsilver bars (its warp drive), {crystal} fold crystals (its fold drive)");
        float pitch = MathX.Angle(N.Vector3.Transform(N.Vector3.UnitY, v.Body.InParentRotation), N.Vector3.UnitY) * 180f / MathF.PI;
        float cell = v.Structure.Grid.CellSize, ground = site.Origin.Y;
        int buried = v.Structure.Blocks().Count(b => v.ToWorld(StructureBridge.CellCenter(v.Structure, b.pos)).Y + cell * 0.5f < ground);
        Check(buried > 100, $"it lies in the ground as it came down: pitched {pitch:F1} deg, {buried} blocks below the ground it came down on");
        // Nobody waits inside: whatever the place holds stands outside the hull (rule S2).
        int inside = 0;
        foreach (var e in site.Instance.Enemies)
        {
            Vector3 w = _game.Zone.Planet.NearestCopy(new Vector3(e.Cell.X + site.Origin.X + 0.5f, e.Cell.Y + site.Origin.Y + 0.5f, e.Cell.Z + site.Origin.Z + 0.5f), v.ToWorld(N.Vector3.Zero));
            foreach (Vessel x in wrecks)
            {
                var (lo, hi) = x.Structure.Bounds();
                N.Vector3 l = x.Body.InParentToLocal(w.ToNumerics()) / cell;
                if (l.X > lo.X && l.X < hi.X && l.Y > lo.Y && l.Y < hi.Y && l.Z > lo.Z && l.Z < hi.Z) inside++;
            }
        }
        Check(inside == 0, $"nobody waits inside: {site.Instance.Enemies.Count} of the place's occupants, {inside} within a hull");

        GD.Print("-- claimed with a core --");
        string why = v.Derelict.Hull?.CoreSlot is GalHack.Structures.Int3 slot ? v.ClaimWith(slot) : "no seat for a core";
        Check(why == null && v.Structure.Core != null && !v.IsDerelict, $"a core set into its core room claims it{(why != null ? ": " + why : "")}");

        GD.Print("-- what's missing filled in (Creative) --");
        int put = Fill(v, _game.Zone.Data.Catalogue);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.SwitchMode(GalHack.Structures.CoreMode.Flight);
        foreach (int x in _drive.Wait(30)) yield return x;
        // Left and come back to before it has lifted: from its record, and it is this one that lifts off below.
        var (lay, pose) = (v.Body.InParentPosition, v.Body.InParentRotation);
        v = Kept(v, site);
        foreach (int x in _drive.Wait(30)) yield return x;
        // Held where ground is in its blocks or over them, by a count of the test's own: the ground it lies on comes up to 10 cm into them and holds nothing.
        int deep = GroundIn(v, -0.25f), some = GroundIn(v, -0.1f);
        Check(v is { IsBase: false } && v.Held == v.LiesAsItFell && (v.Held ? some > 0 : deep == 0) && v.Structure.Mode == GalHack.Structures.CoreMode.Flight && N.Vector3.Distance(v.Body.InParentPosition, lay) < 0.05f && MathX.Angle(N.Vector3.Transform(N.Vector3.UnitY, v.Body.InParentRotation), N.Vector3.Transform(N.Vector3.UnitY, pose)) < 0.002f,
            $"claimed, switched to fly and left where it fell, it comes back from its record as it lay, held only by ground in or over its blocks (held {v.Held}: {deep} cells of ground in or over them by 25 cm or more, {some} by 10 cm; a base {v.IsBase}, {v.Structure.Mode}, {N.Vector3.Distance(v.Body.InParentPosition, lay):F3} m off)");
        var missingFor = v.MissingFor(GalHack.Structures.CoreMode.Flight);
        stats = StructureStats.Compute(v.Structure);
        double weight = stats.Mass * StructureStats.G * _game.Zone.Physics.Zone.Strength / 9.81;
        double up = stats.Thrust[(int)GalHack.Structures.Dir.PosY];
        Check(put > 0 && missingFor.Count == 0, $"{put} blocks put back; Flight Mode lacks nothing{(missingFor.Count > 0 ? ": " + string.Join(", ", missingFor) : "")}");
        Check(up > weight && stats.PowerFault(GalHack.Structures.CoreMode.Flight, StructureStats.G) is null,
            $"thrust {up / 1000:F0} MN up against {weight / 1000:F0} MN of weight, {stats.PowerOut:F0} MW of generators for {stats.HoverMW(GalHack.Structures.CoreMode.Flight, StructureStats.G):F0} of hover, {stats.BankMW:F0} from its bank for {stats.AtOnceMW(GalHack.Structures.CoreMode.Flight, StructureStats.G):F0} at once");

        for (int i = 0; i < 1800 && _game.Zone.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
        GD.Print($"-- lifted off, the ground crumbling away (its place stood up: {_game.Zone.Places.PlaceOf(site)?.Ready ?? false}) --");
        N.Vector3 start = v.Body.InParentPosition;
        // Its pilot throttles up: lifted by its engines, the ground it lies in crumbles through the spool-up and it climbs; with none in or over it, it flies straight off.
        bool keyed = v.Held;
        int whole = v.Structure.Count;
        _game.Survivor.Sit(v);
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 60 * 10 && v.Lifting == null && v.Body.InParentPosition.Y - start.Y < 10f; i++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        CapitalBase.Core.CutPlan cut = v.Lifting?.Plan ?? new CapitalBase.Core.CutPlan { Refusal = $"no lift-off: {v.Controller?.ConsoleMessage}" };
        Check(keyed ? cut.Ok && cut.Cells.Count > 0 && cut.InWay <= Vessel.LiftRules.MaxCells : v.Lifting == null && v.Body.InParentPosition.Y - start.Y >= 10f && v.Structure.Count == whole,
            $"throttled up, it leaves the ground it fell in, {(keyed ? "cut free of it" : $"with none in or over it: {v.Body.InParentPosition.Y - start.Y:F1} m up, {whole - v.Structure.Count} blocks lost")}; the cut: {cut.Cells.Count} cells of ground, {cut.InWay} in its way (the limit {Vessel.LiftRules.MaxCells}), a {cut.Climb:F1} m climb, buried {cut.DeepestBurial:F1} m deep{(cut.Ok || !keyed ? "" : ": " + cut.Refusal)}");
        if (!cut.Ok) yield break;
        int solid = cut.Cells.Count(c => _game.Zone.Planet.Terrain.Store.IsSolid(c));
        Check(solid == 0, $"every cell of the cut is gone ({solid} left)");
        for (int i = 0; i < 60 * 90 && v.Lifting.Phase != LiftOffPhase.Done; i++) yield return 0;
        LiftOff run = v.Lifting;
        Check(run.Phase == LiftOffPhase.Done && run.Climbed >= cut.Climb - 0.1f && run.Stalls == 0,
            $"it climbed {run.Climbed:F1} m straight up in {run.ClimbTicks / 60f:F1} s (waited {run.CuttingTicks} ticks for the ground), {run.Stalls} stalls, {run.Sideways:F2} m sideways, top rise {run.TopRise:F2} m/s");
        Check(v.Body.InParentPosition.Y - start.Y >= cut.Climb - 0.1f, $"clear of the ground: {v.Body.InParentPosition.Y - start.Y:F1} m up");

        GD.Print("-- left again, off the ground it fell in --");
        N.Vector3 up2 = v.Body.InParentPosition;
        _game.Survivor.PlaceOutside(gate.ToNumerics());
        v = Kept(v, site);
        Check(v is { LiesAsItFell: false, IsBase: false, Held: false, Controller: not null } && N.Vector3.Distance(v.Body.InParentPosition, up2) < 0.05f,
            $"once it has flown it comes back from its record a craft like any other, where it was (held {v.Held}, a base {v.IsBase}, {N.Vector3.Distance(v.Body.InParentPosition, up2):F3} m off)");
        yield return 0;
    }

    /// <summary>
    /// The cells of ground in a hull's blocks, or over them up to where there are 3 m of air, each block grown by so much: by points under a metre apart, not by the lift-off's own sweep.
    /// </summary>
    int GroundIn(Vessel v, float grown)
    {
        float half = v.Structure.Grid.CellSize * 0.5f + grown;
        int n = (int)MathF.Ceiling(half * 2f / 0.9f);
        var touched = new HashSet<(int X, int Y, int Z)>();
        foreach (var (p, _) in v.Structure.Cells())
            for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            for (int k = 0; k <= n; k++)
            {
                Vector3 w = v.ToWorld(StructureBridge.CellCenter(v.Structure, p) + new N.Vector3(i, j, k) * (half * 2f / n) - new N.Vector3(half));
                touched.Add((Mathf.FloorToInt(w.X), Mathf.FloorToInt(w.Y), Mathf.FloorToInt(w.Z)));
            }
        bool Ground(int x, int y, int z) => _game.Zone.Grounds.Material(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) != TerrainDigging.Terrain.CellMaterial.Air;
        var ground = new HashSet<(int, int, int)>();
        foreach (var (x, y, z) in touched)
        {
            if (Ground(x, y, z)) ground.Add((x, y, z));
            if (touched.Contains((x, y + 1, z))) continue;
            for (int up = y + 1, clear = 0; clear < 3 && up < y + 100; up++)
                if (Ground(x, up, z)) (clear, _) = (0, ground.Add((x, up, z)));
                else clear++;
        }
        return ground.Count;
    }

    /// <summary>A hulk as its record brings it back: taken away and set down again from what the ledger would keep of it, as when its world is entered again.</summary>
    Vessel Kept(Vessel v, PoiSite site)
    {
        Slice.Orbit.ZoneLedger.Placing kept = Slice.Worlds.WorldManager.PlacingOf(v, v.Zone);
        GalHack.Items.Bill held = v.Cargo();
        var plan = v.Derelict;
        v.Zone.Remove(v);
        Vessel back = Slice.Worlds.WorldManager.PutBack(_game.Zone, Slice.Game.Seeds.Record(kept.Id), kept, held);
        back.Derelict = plan;
        List<Vessel> down = _game.Zone.Hulks.Down[site]; // (as the site itself lists what it sets down)
        if (!down.Contains(back)) down.Add(back);
        back.Attached.OnDetach(() => down.Remove(back));
        return back;
    }
}
