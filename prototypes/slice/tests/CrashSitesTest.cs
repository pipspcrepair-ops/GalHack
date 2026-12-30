using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A crash site's wrecks are in play only while somebody is about (T4.10): once every sleeper is well past their reach they are let go of, vessels and structures both, and stand again for
/// whoever comes back: one nobody touched as its plan makes it, one play has changed as it was left, from its record, blocks, cargo and dressing (<c>--part=same</c>, <c>--part=changed</c>).
/// What players leave there is there when they come back: cargo, blocks built on, a locker's own, a bag, a machine; a parked bike and somebody aboard keep it in play (<c>--part=left</c>).
/// A wreck somebody claimed, or with a loose piece lying on it, stays in play (<c>--part=stays</c>), and one going to and fro over the edge of the reach has nothing built or freed
/// (<c>--part=edge</c>). No tick takes longer than a frame as they go or stand up (<c>--part=cost</c>).
///
/// The shortcuts, printed: the sleeper is put down where they go; blocks, cargo and dressing are changed by the wreck's own calls, no tool in hand; the core is set by the claim's own rule.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/CrashSitesTest.tscn   (-Window -Extra '--shots=dir': the site before and after)
/// </summary>
public partial class CrashSitesTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    Game.Game _game;
    Driver _drive;
    WorldTick _tick;
    PoiSite _site;
    SurfaceZone Zone => _game.Zone;
    List<Vessel> Down => Zone.Hulks.Down.GetValueOrDefault(_site);

    /// <summary>The longest a world's tick may take, ms: a frame at 30 a second.</summary>
    const double Frame = 33;

    /// <summary>A wreck as it stands: its blocks and their state, its dressing, what it holds and where it lies.</summary>
    sealed record Left(ulong Id, string Name, Dictionary<Int3, string> Blocks, List<string> Dressing, Bill Cargo, N.Vector3 At, N.Quaternion Turn);

    static Left Of(Vessel v) => new(v.Id, v.Name, v.Structure.Blocks().ToDictionary(b => b.pos, b => $"{v.Structure.TypeOf(b.block).Id}{(b.block.Broken ? " broken" : "")}{(b.block.Open ? " open" : "")} {b.block.Hp:F0} {b.block.Shape}.{b.block.Rot}"),
        v.Decos.Select(d => $"{d.Piece} at {d.Anchor}, {string.Join(" ", d.Coats.Select(c => c?.Base.ToString("x6") ?? "-"))}").OrderBy(x => x, StringComparer.Ordinal).ToList(), v.Cargo(),
        v.Lies().At, v.Lies().Turn);

    protected override IEnumerable<int> Scenario()
    {
        string part = Arg("part");
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World with { Places = new[] { HulkTest.Want(Arg("variant") is string pose ? int.Parse(pose) : null) } } };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the wrecks, not the body");
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        _site = HulkTest.SiteOf(_game);
        _tick = new WorldTick(this, from: -60, to: 90); // (all the game does in a tick, the crash sites' own and the engine's hand-over; not this test, at 100)
        foreach (int x in Near()) yield return x;
        if (!Check(Down is { Count: > 0 }, $"a crash site's wrecks are there once somebody comes near ({Down?.Count ?? 0}, {Down?.Sum(v => v.Structure.Count) ?? 0} blocks)")) yield break;
        foreach (int x in Shoot("1-first")) yield return x;
        if (part is null or "same") foreach (int x in Same()) yield return x;
        if (part is null or "changed") foreach (int x in Changed()) yield return x;
        if (part is null or "left") foreach (int x in LeftThere()) yield return x;
        if (part is null or "edge") foreach (int x in Edge()) yield return x;
        if (part is null or "cost") foreach (int x in Cost()) yield return x;
        if (part is null or "stays") foreach (int x in Stays()) yield return x; // (last: it claims one, and a site may have but the one)
    }

    // ---- Where the sleeper goes ------------------------------------------------------------------------------------

    float Off(Vector3 at)
    {
        var o = new Vector3(_site.Origin.X, 0f, _site.Origin.Z);
        Vector3 near = Zone.Planet.NearestCopy(at, o);
        return new Vector2(near.X - o.X, near.Z - o.Z).Length();
    }

    /// <summary>The sleeper put on dry ground so far from the site, in plan.</summary>
    void Put(float off)
    {
        for (int i = 0; i < 64; i++)
        {
            float a = i * 0.7f;
            Vector3 at = Zone.Grounds.NaturalAt(_site.Origin.X + MathF.Cos(a) * off, _site.Origin.Z + MathF.Sin(a) * off);
            if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _) || Math.Abs(Off(at) - off) > 5f) continue; // (a small world comes round again)
            _game.Survivor.PlaceOutside((at + Vector3.Up * 0.3f).ToNumerics());
            return;
        }
        throw new InvalidOperationException($"SET-UP MISS: no dry ground {off:F0} m off the crash site");
    }

    /// <summary>The sleeper at the site, its wrecks standing whole.</summary>
    IEnumerable<int> Near()
    {
        Put(Math.Max(60f, Math.Max(_site.Footprint.Max.X - _site.Footprint.Min.X, _site.Footprint.Max.Z - _site.Footprint.Min.Z) * 0.6f));
        for (int i = 0; i < 3600 && Down == null; i++) yield return 0;
        foreach (int x in _drive.UntilSettled()) yield return x;
        for (int i = 0; i < 3600 && Down?.Any(v => v.PendingDecos > 0 || v.PendingShapes > 0) == true; i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>The sleeper well past the reach, and time for what goes to go.</summary>
    IEnumerable<int> Away(int ticks = 1200)
    {
        Put(2300f);
        for (int i = 0; i < ticks && (Down != null || !Zone.Places.GoingDown.Idle); i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    // ---- The parts --------------------------------------------------------------------------------------------------

    /// <summary>What a site's wrecks are held by, weakly: each vessel and its structure.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    List<(string What, WeakReference Held)> Held() => Down.SelectMany(v => new[] { (v.Name, new WeakReference(v)), ($"{v.Name}'s structure", new WeakReference(v.Structure)) }).ToList();

    [MethodImpl(MethodImplOptions.NoInlining)]
    List<Left> Now() => Down?.Select(Of).ToList() ?? new();

    IEnumerable<int> Same()
    {
        GD.Print("-- nobody has touched them --");
        List<Left> was = Now();
        var held = Held();
        long nodes = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        foreach (int x in Away()) yield return x;
        Check(Down == null && !Zone.Vessels.Any(v => was.Any(w => w.Id == v.Id)), $"with everybody far off, the wrecks are let go of ({Zone.Vessels.Count(v => was.Any(w => w.Id == v.Id))} of {was.Count} still in play)");
        GD.Print($"  (freed over the frames after: {string.Join("; ", GoingDown.TakenDown.Where(t => was.Any(w => w.Name == t.Name)).Select(t => $"{t.Name} {t.Ms:F0} ms in {t.Pieces} pieces, the longest {t.Worst:F1}"))})");
        var kept = new List<string>();
        for (int i = 0; i < 8; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            kept = held.Where(h => h.Held.IsAlive).Select(h => h.What).ToList();
            if (kept.Count == 0) break;
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        if (kept.Count > 0) MemoryCensus.PrintHolders(held, GetTree().Root);
        Check(kept.Count == 0, $"nothing keeps them in memory once they are gone ({kept.Count} of {held.Count} still held: {string.Join(", ", kept.Take(6))})");
        foreach (int x in Near()) yield return x;
        Compare(was, "nobody's hand on it");
        foreach (int x in Shoot("2-back")) yield return x;
    }

    IEnumerable<int> Changed()
    {
        GD.Print("-- salvaged a little --");
        Vessel v = Down.OrderByDescending(w => w.Structure.Count).First();
        int out_ = TakeOut(v, 12), dressing = v.Decos.Count;
        if (dressing > 0) v.RemoveDeco(v.Decos[0]);
        Bill cargo = v.Cargo();
        string item = cargo.Select(i => i.Key).FirstOrDefault();
        int taken = item == null ? 0 : v.Storage.Remove(item, 1);
        Vector3 on = v.ToWorld(StructureBridge.CellCenter(v.Structure, v.Structure.Blocks().OrderByDescending(b => b.pos.Y).First().pos)) + Vector3.Up * 1.2f;
        Lootable bag = Zone.Loot.Spill(Bill.Of(("stone", 5)), on, Claim.Sleepers, _game.Local);
        foreach (int x in _drive.Wait(90)) yield return x;
        if (out_ < 12 || taken < 1) throw new InvalidOperationException($"SET-UP MISS: {out_} of 12 blocks taken out of {v.Name}, {taken} of its cargo ({item ?? "it holds nothing"})");
        GD.Print($"  (set-up: {out_} blocks, a piece of dressing and one {item} taken from {v.Name}, a bag of stone left on it)");
        List<Left> was = Now();
        var held = Held();
        ulong id = v.Id;
        v = null;
        Vector3 bagAt = bag.WorldPosition;
        foreach (int x in Away()) yield return x;
        Check(Down == null, "changed ones are let go of too, with everybody far off");
        if (_game.Worlds.Ledger.Of(Slice.Game.Seeds.Record(id)) is { } r) GD.Print($"  (its record: {GalHack.Persistence.RecordFile.Encode(r).Length} bytes for {was.First(w => w.Id == id).Blocks.Count} blocks)");
        Check(Zone.Loot.All.Contains(bag) && bag.WorldPosition.DistanceTo(bagAt) < 0.05f, $"the bag left on it is where it was ({(Zone.Loot.All.Contains(bag) ? bag.WorldPosition.DistanceTo(bagAt) : -1):F2} m off)");
        foreach (int x in Near()) yield return x;
        Compare(was, "salvaged and left");
        foreach (int x in Shoot("3-changed-back")) yield return x;
        // Again, from its own record this time.
        was = Now();
        foreach (int x in Away()) yield return x;
        Check(Down == null, "and again");
        foreach (int x in Near()) yield return x;
        Compare(was, "left a second time");
    }

    /// <summary>To and fro over the edge of the reach: near enough to have them, just past it, back.</summary>
    IEnumerable<int> Edge()
    {
        GD.Print("-- to and fro over the edge --");
        var held = Held();
        int gone = 0;
        for (int turn = 0; turn < 3; turn++)
        {
            Put(Zone.Hulks.Reach + 120f);
            for (int i = 0; i < 180; i++) { if (Down == null) gone++; yield return 0; }
            Put(Zone.Hulks.Reach - 120f);
            for (int i = 0; i < 180; i++) { if (Down == null) gone++; yield return 0; }
        }
        Check(gone == 0 && Down != null && held.All(h => h.Held.IsAlive), $"going 120 m past their reach and back three times lets none go ({gone} ticks without them)");
    }

    IEnumerable<int> Stays()
    {
        GD.Print("-- what holds a wreck in play --");
        foreach (int x in Near()) yield return x;
        Vessel v = Down.OrderByDescending(w => w.Structure.Count).First();
        // A loose plate on its top.
        var (_, hi) = v.Structure.Bounds();
        Vector3 top = v.ToWorld(StructureBridge.CellCenter(v.Structure, v.Structure.Blocks().OrderByDescending(b => v.ToWorld(StructureBridge.CellCenter(v.Structure, b.pos)).Y).First().pos));
        Vessel plate = Loose(Plate(), top + Vector3.Up * 1.5f, N.Quaternion.Identity);
        for (int i = 0; i < 600 && !plate.Body.Asleep; i++) yield return 0;
        float lies = plate.Body.WorldPosition.Y;
        ulong id = plate.Id;
        foreach (int x in Away(600)) yield return x;
        Check(Down != null && Zone.Vessels.Contains(plate) && MathF.Abs(plate.Body.WorldPosition.Y - lies) < 0.1f, $"a wreck with a loose piece lying on it stays, and the piece with it ({(Zone.Vessels.Contains(plate) ? plate.Body.WorldPosition.Y - lies : -99f):F2} m)");
        foreach (int x in Near()) yield return x;
        Zone.Remove(plate);
        foreach (int x in _drive.Wait(30)) yield return x;
        // One claimed: the site's other pieces lie with it, and it is a sleeper's own from now on.
        Vessel mine = Down.OrderBy(w => w.Structure.Count).First();
        Claimed(mine);
        ulong ours = mine.Id;
        int blocks = mine.Structure.Count;
        foreach (int x in Away(600)) yield return x;
        Check(Zone.Vessels.Any(w => w.Id == ours && w.IsPlayers && w.Structure.Count == blocks), $"a wreck claimed with a core stays in play, as any ship of ours ({Zone.Vessels.Count(w => w.Id == ours)} of it)");
        foreach (int x in Near()) yield return x;
        Check(Zone.Vessels.Count(w => w.Id == ours) == 1, $"and there is one of it when its sleeper comes back ({Zone.Vessels.Count(w => w.Id == ours)})");
    }

    /// <summary>
    /// What a site's wrecks cost to stand up and to let go of, over all the game does in a tick: the sleeper stays put between, 1650 m off, and the reach is moved past them and back, so
    /// no ground, place or creature comes or goes with it.
    /// </summary>
    IEnumerable<int> Cost()
    {
        GD.Print("-- what it costs --");
        foreach (int x in Near()) yield return x;
        Put(1650f);
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(300)) yield return x;
        float reach = Zone.Hulks.Reach;
        for (int turn = 0; turn < 3; turn++)
        {
            if (turn == 2 && Down is { Count: > 0 }) TakeOut(Down.OrderByDescending(w => w.Structure.Count).First(), 12); // (the last turn, one that comes back from its record)
            string of = turn == 2 ? "one of them from its record" : "as planned";
            Zone.Hulks.Reach = 1000f;
            GoingDown.TakenDown.Clear();
            _tick.Clear();
            for (int i = 0; i < 1800 && (Down != null || !Zone.Places.GoingDown.Idle); i++) yield return 0;
            foreach (int x in _drive.Wait(120)) yield return x;
            string freed = string.Join("; ", GoingDown.TakenDown.GroupBy(t => t.Name).Select(g => $"{g.Key} {g.Sum(t => t.Ms):F0} ms in {g.Sum(t => t.Pieces)} pieces, the longest {g.Max(t => t.Worst):F1}"));
            GD.Print($"  (going, {of}: the tick {_tick.Told(Frame)}; freed over the frames after: {freed})");
            Check(Down == null && _tick.Worst <= Frame, $"no tick takes more than {Frame} ms as a site's wrecks are let go of ({_tick.Worst:F1} at most)");
            Check(GoingDown.TakenDown.Count > 0 && GoingDown.TakenDown.Max(t => t.Worst) <= Frame, $"nor any one piece of them to free");
            Zone.Hulks.Reach = 1800f;
            _tick.Clear();
            for (int i = 0; i < 3600 && (Down == null || Down.Any(v => v.PendingDecos > 0 || v.PendingShapes > 0)); i++) yield return 0;
            foreach (int x in _drive.Wait(120)) yield return x;
            GD.Print($"  (standing up, {of}: {Down?.Sum(v => v.Structure.Count) ?? 0} blocks, the tick {_tick.Told(Frame)}; {Zone.Hulks.LastSetDownMs:F1} ms set down)");
            Check(Down is { Count: > 0 } && _tick.Worst <= Frame, $"no tick takes more than {Frame} ms as a site's wrecks stand up ({_tick.Worst:F1} at most)");
            Check(Zone.Hulks.LastBuiltShare is > 0 and < 1, $"and the worker that makes them is done before their tick comes ({Zone.Hulks.LastBuiltShare * 100:F0} % of the time it has in play)");
        }
        Zone.Hulks.Reach = reach;
    }

    // ---- What the parts share ------------------------------------------------------------------------------------------

    void Compare(List<Left> was, string what)
    {
        List<Left> now = Now();
        if (!Check(now.Count == was.Count && was.All(w => Zone.Vessels.Count(v => v.Id == w.Id) == 1), $"{what}: every one stands again, once ({now.Count} of {was.Count})")) return;
        int missing = 0, back = 0, dressing = 0, cargo = 0;
        float off = 0f, turned = 0f;
        foreach (Left w in was)
        {
            Left n = now.First(x => x.Id == w.Id);
            missing += w.Blocks.Count(b => !n.Blocks.TryGetValue(b.Key, out string t) || t != b.Value);
            back += n.Blocks.Keys.Count(k => !w.Blocks.ContainsKey(k));
            dressing += w.Dressing.Except(n.Dressing).Count() + Math.Abs(w.Dressing.Count - n.Dressing.Count);
            cargo += n.Cargo.Equals(w.Cargo) ? 0 : 1;
            off = MathF.Max(off, N.Vector3.Distance(n.At, w.At));
            turned = MathF.Max(turned, Mathf.RadToDeg(n.Turn.ToGodot().Normalized().AngleTo(w.Turn.ToGodot().Normalized())));
        }
        Check(missing == 0 && back == 0, $"{what}: every block as it was, its damage with it ({was.Sum(w => w.Blocks.Count)} blocks, {missing} missing or changed, {back} that were gone back again)");
        Check(dressing == 0, $"{what}: its dressing as it was ({was.Sum(w => w.Dressing.Count)} pieces, {dressing} not the same)");
        Check(cargo == 0, $"{what}: what it holds as it was ({was.Sum(w => w.Cargo.Total)} items, {cargo} wrecks holding something else)");
        Check(off < 0.05f && turned < 0.1f, $"{what}: where it lay ({off:F3} m off, turned {turned:F3} degrees at most)");
    }

    /// <summary>Blocks taken out of a wreck's inside, none that parts it.</summary>
    static int TakeOut(Vessel v, int n)
    {
        Structure s = v.Structure;
        int out_ = 0;
        foreach (Int3 p in s.Blocks().Where(b => s.TypeOf(b.block).Size.Equals(new Int3(1, 1, 1)) && Dirs.All.Count(d => s.Has(b.pos + d.Vec())) >= 4).Select(b => b.pos).ToList())
        {
            if (out_ == n) break;
            if (Dirs.All.Count(d => s.Has(p + d.Vec())) < 4) continue; // (a neighbour of one already out)
            s.Clear(p);
            out_++;
        }
        v.ApplyEdits();
        return out_;
    }

    /// <summary>A core set in a wreck by the claim's own rule, in the first cell on its hull that takes one.</summary>
    static void Claimed(Vessel v)
    {
        string why = "no free cell";
        foreach (Int3 cell in v.Structure.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !v.Structure.Has(p)).Distinct().Take(400).ToList())
            if ((why = v.ClaimWith(cell)) == null) return;
        throw new InvalidOperationException($"SET-UP MISS: no core seats in {v.Name}: {why}");
    }

    static readonly MethodInfo _spawnLoose = typeof(Vessel).GetMethod("SpawnLoose", BindingFlags.NonPublic | BindingFlags.Static);
    Vessel Loose(Structure s, Vector3 at, N.Quaternion turned) => (Vessel)_spawnLoose.Invoke(null, new object[] { Zone, s, at.ToNumerics(), turned, 0UL });

    Structure Plate()
    {
        var s = new Structure(Zone.Data.Catalogue) { Name = "Plate" };
        for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
        return s;
    }

    /// <summary>A picture of the site from beside and above it (windowed runs with <c>--shots</c>).</summary>
    IEnumerable<int> Shoot(string name)
    {
        if (DisplayServer.GetName() == "headless" || Arg("shots") is not { } dir) yield break;
        Vessel v = Down.OrderByDescending(w => w.Structure.Count).First();
        Vector3 look = v.Body.WorldPosition.ToGodot();
        float r = v.Body.Shape.Radius;
        Vector3 eye = look + new Vector3(r * 0.9f, r * 0.7f, r * 0.9f);
        foreach (int x in Harness.Noon(Zone, look)) yield return x;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(60)) yield return x;
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name + ".png");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
    }
}
