using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Arms;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Every ray and shape query through its world's one WorldQuery (root-fix task T2.2, slice 2). On a fresh world (a survivor town
/// forced near the start, for its people's eyes):
/// <list type="bullet">
/// <item>no game code outside WorldQuery casts a ray or a shape query, or makes a ray or shape-cast node (a read of every script);</item>
/// <item>E is one ordered query: the nearest usable thing along the look wins, the prompt and E pick the same thing, and nothing in
/// your hands has a say (a replicator beside you, a locker in the bunker with the tool and with a blueprint projected, and in orbit a
/// bag lying in front of a wreck's door, shut and open, and the door itself at 3 m with the tool and with a blueprint);</item>
/// <item>one sight: a townsperson and a raider judged on the same staged lines (behind a trunk, into a crown, and in the clear) see
/// alike and fire or hold alike (owner, 2 Dec: eyes see through leaves, nobody shoots through them), and a round fired into a crown
/// stops there.</item>
/// </list>
///
/// Run: .\tools\test.ps1 -Scene res://tests/QueryTest.tscn  (its cost on the min-spec stand-in: godot-q.ps1 -Console -After --minspec=1 --fixed-fps 60 --path prototypes/slice res://tests/QueryTest.tscn)
/// </summary>
public partial class QueryTest : Node
{
    const int WatchdogMinutes = 25;

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Random _rng = new();
    double _max;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        _run = Scenario().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        if (_args.ContainsKey("minspec") && Engine.GetProcessFrames() % 30 == 0) MinSpec.Hold();
        if (_game?.Suit != null && _max > 0) _game.Suit.Vitals.Health = _max; // (nothing here is about being hurt)
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        NoStrayQueryPath();
        PlanetSurface.Poi.PoiSiting.ForceFamily = "survivor_town";
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = WorldChoice.FromArgs(OS.GetCmdlineUserArgs(), WorldChoice.Fresh()) };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        PlanetSurface.Poi.PoiSiting.ForceFamily = null;
        _max = _game.Suit.Sim.Data.Vitals.Health.Max;
        _game.Zone.Weather.Bridge.Calm = true;
        GD.Print($"world: {_game.World} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")})");
        foreach (int x in UseInTheBunker()) yield return x;
        foreach (int x in UseBesideAReplicator()) yield return x;
        foreach (int x in OneSight()) yield return x;
        foreach (int x in Aboard()) yield return x;
        foreach (int x in UseInOrbit()) yield return x;
    }

    // ---- No query outside WorldQuery ----------------------------------------------------------------------------------------

    /// <summary>
    /// A read of every script and scene of game code (everything but tests): nothing calls a physics space's queries
    /// (DirectSpaceState, IntersectRay, IntersectShape, IntersectPoint, GetRestInfo, CollideShape, CastMotion) or makes a RayCast3D
    /// or ShapeCast3D, outside shared/Physics/Engine/WorldQuery.cs; and a mask is never made from bits by hand.
    /// </summary>
    void NoStrayQueryPath()
    {
        string repo = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var query = new Regex(@"\b(DirectSpaceState|IntersectRay|IntersectShape|IntersectPoint|GetRestInfo|CollideShape|CastMotion|SpaceGetDirectState|RayCast3D|ShapeCast3D)\b");
        var rules = new Regex(@"\bMask\.Rules\(([^()]*)\)");
        var stray = new List<string>();
        int files = 0;
        foreach (string root in new[] { "prototypes", "shared" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(repo, root), "*.*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(repo, file).Replace('\\', '/');
                bool cs = rel.EndsWith(".cs"), scene = rel.EndsWith(".tscn");
                if (!cs && !scene || rel.Contains("/obj/") || rel.Contains("/.godot/") || rel.Contains("/tests/") || rel.StartsWith("shared/Testing/")) continue;
                if (rel == "shared/Physics/Engine/WorldQuery.cs") continue;
                files++;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = cs ? Regex.Replace(lines[i], @"//.*$", "") : lines[i];
                    if (query.Match(code) is { Success: true } m) stray.Add($"{rel}:{i + 1} {m.Value}");
                    foreach (Match r in rules.Matches(code))
                        if (!Regex.IsMatch(r.Groups[1].Value.Trim(), @"^(GalHack\.Physics\.)?Layers\.\w+$") && rel != "shared/Physics/Engine/GodotQuery.cs")
                            stray.Add($"{rel}:{i + 1} a mask by hand: {r.Value}");
                }
            }
        Check(files > 300 && stray.Count == 0, $"no game code casts a ray or a shape query, or makes a ray node, outside its world's WorldQuery, and no mask is made by hand " +
            $"({files} scripts and scenes read; {(stray.Count == 0 ? "none" : $"{stray.Count}, among them " + string.Join(", ", stray.Take(8)))})");
    }

    // ---- E on the ground ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// In the bunker: the sleeper's own locker (its lootable cache, a block of the bunker's ruin) taken by E with the Sleeper tool in
    /// hand, and again with a blueprint projected: the prompt says so, and E opens it.
    /// </summary>
    IEnumerable<int> UseInTheBunker()
    {
        GD.Print("-- E in the bunker --");
        if (_game.Bunker?.Mine is Slice.Start.CryoPod { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Slice.Start.Bunker bunker = _game.Bunker;
        Lootable locker = bunker.MineLocker.Loot;
        Vector3 front = bunker.At(bunker.MineLocker.Front), stand = bunker.At(bunker.MineLocker.Stand);
        _game.Survivor.PlaceOutside(stand.ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        GD.Print($"  (staged: the sleeper at {stand}, their locker's door at {front}, {_game.Survivor.WorldEye().DistanceTo(front):F1} m from the eye)");
        foreach (int x in ToolInHand()) yield return x;
        foreach (bool blueprint in new[] { false, true })
        {
            if (blueprint) _game.Builder.Project();
            foreach (int x in _drive.LookAt(front, 6)) yield return x;
            string hand = blueprint ? $"a blueprint projected (projecting {_game.Builder.Projecting})" : $"the {_game.Pack.Hand} in hand";
            foreach (int x in E(hand, $"E  Open {locker.Name.ToLowerInvariant()}", () => _game.Opened?.Loot == locker, "opens the locker")) yield return x;
            if (blueprint) _game.Builder.StopProjecting();
        }
    }

    /// <summary>
    /// A replicator set down beside you and a bag on the ground ahead, looked at: the bag, the nearest usable thing along the look,
    /// is what the prompt names and what E opens (the replicator is used only when nothing along the look is).
    /// </summary>
    IEnumerable<int> UseBesideAReplicator()
    {
        GD.Print("-- E beside a replicator --");
        Vector3 outside = _game.Bunker.Outside;
        _game.Survivor.PlaceOutside(_game.Zone.GroundAt(outside.X, outside.Z).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Suit.Sim.Player.Inventory.Ore += 1000;
        int had = _game.Suit.Sim.Replicators.Count;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(10)) yield return x;
        if (!Check(_game.Suit.Sim.Replicators.Count > had, $"a replicator set down at the sleeper's feet ({_game.Suit.Sim.Replicators.Count - had}; {_game.Survivor.WorldFeet})")) yield break;
        Vector3 look = _game.Survivor.WorldLook();
        Vector3 ahead = _game.Survivor.WorldFeet + new Vector3(look.X, 0f, look.Z).Normalized() * 1.8f;
        var items = new Bill();
        items.Add("stone", 1);
        Lootable bag = _game.Zone.Loot.Bag(items, ahead + Vector3.Up * 0.3f, "Bag", Lootables.HideColour);
        foreach (int x in _drive.Wait(4)) yield return x;
        GD.Print($"  (staged: a bag at {bag.Position}, the replicator {_game.Suit.Sim.Replicators.Last().Position.X:F1},{_game.Suit.Sim.Replicators.Last().Position.Z:F1} at the feet)");
        foreach (int x in _drive.LookAt(bag.Position + bag.Up * 0.2f, 6)) yield return x;
        foreach (int x in E("a replicator in reach", "E  Open bag", () => _game.Opened?.Loot == bag, "opens the bag, not the replicator")) yield return x;
        _game.Zone.Loot.All.Remove(bag);
        bag.Node.QueueFree();
    }

    /// <summary>The Sleeper tool in the bag (the start kit is in the locker) and in hand.</summary>
    IEnumerable<int> ToolInHand()
    {
        if (_game.Pack["sleeper-tool"] == 0) _game.Pack.Add("sleeper-tool", 1);
        ItemGrid grid = _game.Pack.Grid;
        int at = Enumerable.Range(0, grid.Count).FirstOrDefault(i => grid[i].Item == "sleeper-tool", -1);
        if (at > 0) (grid[0].Item, grid[0].Count, grid[at].Item, grid[at].Count) = (grid[at].Item, grid[at].Count, grid[0].Item, grid[0].Count); // onto the toolbar's first slot
        foreach (int x in _drive.Tap(Key.Key1)) yield return x;
        GD.Print($"  (the Sleeper tool on the toolbar's first slot: {_game.Pack.Hand} in hand)");
    }

    /// <summary>The wildlife patch round the sleeper, after a long move, baked and settled: its sim the same for three seconds.</summary>
    IEnumerable<int> PatchSettled()
    {
        WildlifePatch patch = _game.Zone.Wildlife;
        for (int i = 0, same = 0; i < 60 * 20 && same < 180; i++)
        {
            WildSim was = patch.Sim;
            yield return 0;
            same = patch.Sim == was ? same + 1 : 0;
        }
    }

    /// <summary>The prompt read, E pressed, and what it did: the prompt names what E does, and E does it.</summary>
    IEnumerable<int> E(string where, string prompt, Func<bool> did, string what)
    {
        string said = _game.UsePrompt();
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        bool done = did();
        Check(said == prompt && done, $"{where}: the prompt says '{said}' (want '{prompt}') and E {what} ({done})");
        if (_game.Menu.IsOpen) foreach (int x in _drive.Tap(Key.Tab)) yield return x;
        _game.CloseContainer();
        foreach (int x in _drive.Wait(3)) yield return x;
    }

    // ---- One sight ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A townsperson's eyes and firing line and a raider's, judged on the same staged lines from the raider's muzzle to a target's
    /// chest: behind a trunk both lose sight and hold fire; into a crown (the target in its leaves) both see and both hold; in the
    /// clear both see and both fire. A round fired into the crown stops at it.
    /// </summary>
    IEnumerable<int> OneSight()
    {
        GD.Print("-- one sight --");
        var site = _game.Zone.Planet.Pois.FirstOrDefault(s => s.Family.Id == "survivor_town" && s.Instance?.Townsfolk != null);
        if (!Check(site != null, "a survivor town stands on this world")) yield break;
        Vector3 gate = _game.Zone.Planet.NearestCopy(new Vector3(site.Entrance.X + 0.5f, site.Entrance.Y, site.Entrance.Z + 0.5f), _game.Survivor.WorldFeet);
        _game.Survivor.PlaceOutside(Ground(gate + Vector3.Right * 30f).ToNumerics());
        for (int i = 0; i < 1800 && _game.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
        Town town = _game.Places.PlaceOf(site)?.Memory.Town;
        if (!Check(town != null, $"its town stands ({site.Name})")) yield break;
        MethodInfo seen = TownLine("Seen"), open = TownLine("Open");
        GD.Print($"  (the town's eyes: {seen.Name}, its firing line: {open.Name})");

        // A tree with a trunk and a crown out of the town, its colliders in: looked for round the town, further out each time.
        Vector3 feet = _game.Survivor.WorldFeet;
        List<(FloraSolid solid, Vector3 offset)> near = null, trees = null;
        string looked = "";
        for (int tries = 0; tries < 12; tries++)
        {
            if (tries > 0)
            {
                float turn = tries * 2.4f, far = 60f + tries * 40f;
                _game.Survivor.PlaceOutside(Ground(gate + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * far).ToNumerics());
                for (int i = 0; i < 120; i++) yield return 0;
                for (int i = 0; i < 600 && !_game.Zone.Streamer.SolidsReady; i++) yield return 0;
            }
            feet = _game.Survivor.WorldFeet;
            near = _game.Zone.Streamer.SolidsNear(feet, 70f, canopies: true).ToList();
            var all = near;
            trees = near.Where(t => t.solid.IsTrunk && t.solid.Fellable && t.solid.Extents.Y > 1.2f && all.Any(c => c.solid.IsCanopy && c.solid.Id == t.solid.Id) && !town.Covers(t.solid.Center + t.offset))
                .OrderBy(t => (t.solid.Center + t.offset).DistanceTo(feet)).ToList();
            looked += $"{near.Count} solids at {feet}; ";
            if (trees.Count > 0) break;
        }
        if (!Check(trees.Count > 0, $"a tree with a crown stands near the town ({looked})")) yield break;
        var (trunk, toff) = trees[0];
        var (crown, coff) = near.First(c => c.solid.IsCanopy && c.solid.Id == trunk.Id);
        // The crown's hull as the streamer builds its collider: the species' hull points through the part's shape transform.
        N.Vector3[] hull = _game.Zone.Streamer.World.Flora.Book.Plants[crown.Plant].Canopy[crown.Variant][crown.Part];
        Vector3 leaves = hull.Aggregate(Vector3.Zero, (sum, q) => sum + crown.ShapeTransform * new Vector3(q.X, q.Y, q.Z)) / hull.Length + coff;
        Vector3 axis = trunk.Center + toff, along = trunk.Basis.Y.Normalized(), foot = Ground(axis);
        Vector3 side = new Vector3(axis.X - gate.X, 0f, axis.Z - gate.Z).Normalized().Cross(Vector3.Up);
        // The sleeper stands off to one side (out of every line), near enough that the tree's colliders are in.
        _game.Survivor.PlaceOutside(Ground(foot + side * 14f).ToNumerics());
        for (int i = 0; i < 600 && !_game.Zone.Streamer.SolidsReady; i++) yield return 0;
        foreach (int x in PatchSettled()) yield return x;
        GD.Print($"  (staged: the tree {trunk.Id} standing at {foot}, its trunk's middle at {axis} along {along}, radius {trunk.Extents.X:F2} m and {trunk.Extents.Y * 2f:F1} m long; its crown's hull {crown.Part} round {leaves}; the sleeper at {_game.Survivor.WorldFeet})");

        // A raider with a rifle 10 m out from the trunk.
        WildlifePatch patch = _game.Zone.Wildlife;
        Species raider = patch.Life.People.Person((ulong)_rng.NextInt64(), PersonRole.Raider, Occupancy.Raider);
        raider.Figure.Prop = "rifle";
        Vector3 away = -side.Cross(Vector3.Up);
        List<Creature> band = Staging.PutBand(patch.Sim, raider, patch.PatchLocal(Ground(foot + away * 10f)), 1);
        if (!Check(band.Count == 1, "a raider with a rifle put down 10 m from the trunk")) yield break;
        Creature c = band[0];
        c.Herd.Home = c.Herd.Goal = c.Position;
        c.Herd.GoalTimer = 1e9f;
        foreach (int x in _drive.Wait(10)) yield return x;
        SimArms arms = _game.Arms.People;
        SimArms.Kit kit = arms.KitOf(c);
        if (!Check(kit != null, $"the raider carries a gun ({c.Species.Figure?.Prop})")) yield break;
        float off = new Vector2(patch.WorldOf(c).X - axis.X, patch.WorldOf(c).Z - axis.Z).Length();
        if (!Check(off < 15f, $"the raider stands {off:F1} m from the trunk, at {patch.WorldOf(c)}")) yield break;

        var dummy = new DummyTarget { Name = "staged target" };
        // Each case's line, from where the raider's muzzle is now to a target's chest.
        (bool raiderSees, bool raiderFires, bool townSees, bool townFires, Vector3 from, Vector3 to) Judge(Vector3 chest)
        {
            patch.SimOf(c, out Vector3 origin, out _);
            Vector3 from = arms.Muzzle(c, kit, origin);
            dummy.Position = patch.PatchLocal(chest - Vector3.Up * Arming.Chest(dummy));
            kit.LookedAt = -9f;
            bool fires = Arming.Reach(c, dummy) > 0f;
            Vector3 to = dummy.Position + origin + Vector3.Up * Arming.Chest(dummy);
            return (patch.SightClear(from, to), fires, (bool)seen.Invoke(town, new object[] { town.Local(from), town.Local(to) }),
                (bool)open.Invoke(town, new object[] { town.Local(from), town.Local(to) }), from, to);
        }
        string Said((bool rs, bool rf, bool ts, bool tf, Vector3 from, Vector3 to) j) =>
            $"raider {(j.rs ? "sees" : "blind")} and {(j.rf ? "fires" : "holds")}{(kit.Masked ? " (a body in the line)" : "")}, townsperson {(j.ts ? "sees" : "blind")} and {(j.tf ? "fires" : "holds")}; the line {j.from} to {j.to}";

        // Behind the trunk: the line from the muzzle through the trunk's axis (where it stands at the muzzle's height, else its
        // middle), on to a chest a metre past it.
        patch.SimOf(c, out Vector3 o0, out _);
        Vector3 muzzle = arms.Muzzle(c, kit, o0);
        float k0 = MathF.Abs(along.Y) > 0.3f ? Math.Clamp((muzzle.Y - axis.Y) / along.Y, -trunk.Extents.Y + 0.3f, trunk.Extents.Y - 0.3f) : 0f;
        Vector3 through = axis + along * k0, past = (through - muzzle).Normalized();
        var behind = Judge(through + past * (trunk.Extents.X + 1.0f));
        bool meets = Enumerable.Range(1, 99).Select(k => behind.from.Lerp(behind.to, k / 100f)).Any(p => trunk.Contains(p - toff));
        Check(meets && !behind.raiderSees && !behind.townSees && !behind.raiderFires && !behind.townFires,
            $"behind a trunk both lose sight and both hold fire (the line meets the trunk: {meets}): {Said(behind)}");

        // Into a crown: the target in its leaves, a third of a metre in from where the line from the muzzle meets them, and nothing
        // else between (no trunk or limb, no ground: the test's own probes). Each crown within 20 m and the points of its hull are
        // tried, outermost from its tree's trunk first, till a line meets leaves first and only leaves.
        PhysicsDirectSpaceState3D space = _game.Zone.GetWorld3D().DirectSpaceState;
        var book = _game.Zone.Streamer.World.Flora.Book.Plants;
        Vector3 entry = default, inLeaf = default;
        bool staged = false;
        foreach (var (cr, co) in near.Where(t => t.solid.IsCanopy && (t.solid.Center + t.offset).DistanceTo(muzzle) < 20f).OrderBy(t => (t.solid.Center + t.offset).DistanceTo(muzzle)))
        {
            Vector3 root = cr.Center + co;
            foreach (N.Vector3 q in book[cr.Plant].Canopy[cr.Variant][cr.Part].OrderByDescending(q => new Vector2(q.X, q.Z).LengthSquared()).Take(12))
            {
                Vector3 edge = cr.ShapeTransform * new Vector3(q.X, q.Y, q.Z) + co, toward = (edge - muzzle).Normalized();
                var leafHit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(muzzle, edge + toward * 2f, Layers.Canopy));
                if (leafHit.Count == 0) continue;
                entry = (Vector3)leafHit["position"];
                inLeaf = entry + toward * 0.33f;
                bool onlyLeaves = space.IntersectRay(PhysicsRayQueryParameters3D.Create(muzzle, inLeaf, Layers.World | Layers.Hull | Layers.Flora)).Count == 0;
                if (!onlyLeaves || near.Any(t => t.solid.IsTrunk && t.solid.Contains(inLeaf - t.offset))) continue;
                staged = true;
                GD.Print($"  (staged: into the crown of tree {cr.Id} rooted at {root}, its leaves met at {entry})");
                break;
            }
            if (staged) break;
        }
        if (!Check(staged, "a line from the raider's muzzle meets a crown's leaves first, and nothing else, within 20 m")) yield break;
        var crowned = Judge(inLeaf);
        Check(crowned.raiderSees && crowned.townSees && !crowned.raiderFires && !crowned.townFires,
            $"with leaves in between both see and both hold fire (the crown met {muzzle.DistanceTo(entry):F1} m out): {Said(crowned)}");

        // A round fired into the crown stops at it.
        _game.Arms.Sweep(crowned.from.ToNumerics(), (crowned.from + (crowned.to - crowned.from) * 2f).ToNumerics(), c, 1, 1f, out ShotHit shot);
        Check(shot.Kind == HitKind.Ground && MathF.Abs(shot.Distance - crowned.from.DistanceTo(entry)) < 0.3f,
            $"a round fired into the crown stops at its leaves ({shot.Kind} at {shot.Distance:F2} m; the crown {crowned.from.DistanceTo(entry):F2} m out)");

        // In the clear: the same distance out the other way from the raider, nothing between.
        Vector3 flat = new Vector3(past.X, 0f, past.Z).Normalized();
        Vector3 open3 = Ground(muzzle - flat * 8f) + Vector3.Up * 1.3f;
        var clear = Judge(open3);
        bool empty = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(clear.from, clear.to, uint.MaxValue)).Count == 0;
        if (empty) Check(clear.raiderSees && clear.townSees && clear.raiderFires && clear.townFires, $"in the clear both see and both fire: {Said(clear)}");
        else GD.Print($"  (the clear case was not clear here, so not judged: {Said(clear)})");

        // A boulder within 25 m of the raider, if one stands there: the line through it to a chest a metre beyond, as a trunk's.
        var rocks = near.Where(t => !t.solid.IsTrunk && !t.solid.IsCanopy && t.solid.Extents.Y > 0.5f && (t.solid.Center + t.offset).DistanceTo(muzzle) < 25f).ToList();
        if (rocks.Count == 0) GD.Print("  (no boulder within 25 m of the raider here: that case not judged)");
        foreach (var (rock, roff) in rocks.Take(1))
        {
            Vector3 r = rock.Center + roff, beyond = new Vector3(r.X - muzzle.X, 0f, r.Z - muzzle.Z).Normalized();
            var hid = Judge(r + beyond * (MathF.Max(rock.Extents.X, rock.Extents.Z) + 1f));
            bool hits = Enumerable.Range(1, 99).Select(k => hid.from.Lerp(hid.to, k / 100f)).Any(p => rock.Contains(p - roff));
            if (hits) Check(!hid.raiderSees && !hid.townSees && !hid.raiderFires && !hid.townFires, $"behind a boulder (at {r}) both lose sight and both hold fire: {Said(hid)}");
            else GD.Print($"  (the line past the boulder at {r} misses it, so not judged: {Said(hid)})");
        }
        foreach (Creature q in band) q.Removed = true;
    }

    /// <summary>The town's own line test by name, or the one it used for everything before (its eyes and its fire alike).</summary>
    static MethodInfo TownLine(string name) =>
        typeof(Town).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Vector3), typeof(Vector3) }, null)
        ?? typeof(Town).GetMethod("Clear", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Vector3), typeof(Vector3) }, null);

    Vector3 Ground(Vector3 at) => _game.Zone.GroundAt(at.X, at.Z) + Vector3.Up * 0.05f;

    // ---- E in orbit ---------------------------------------------------------------------------------------------------------

    /// <summary>Up into the start world's orbit in the Skiff, by the game's own climb (the harness).</summary>
    IEnumerable<int> Aboard()
    {
        GD.Print("-- aboard, and up --");
        var harness = new Harness(_drive);
        foreach (int x in harness.Aboard()) yield return x;
        foreach (int x in AboardChecks()) yield return x;
        foreach (int x in harness.ToOrbit()) yield return x;
    }

    /// <summary>
    /// A wreck's door in orbit: a bag lying in front of it, the door shut and then open, looked at through the bag's reach (the
    /// line over the sack meets the door behind it): E takes the bag. Then the door alone at 3 m, with the tool in hand and with a
    /// blueprint projected: the prompt offers the door and E forces it.
    /// </summary>
    IEnumerable<int> UseInOrbit()
    {
        GD.Print("-- E in orbit --");
        if (!Check(_game.InOrbit, $"in orbit ({_game.Zone.Name})")) yield break;
        foreach (int x in _drive.Tap(Key.F)) yield return x; // up from the seat
        foreach (int x in _drive.Wait(20)) yield return x;
        Vessel ship = null;
        for (int i = 0; i < 60 * 20 && ship == null; i++)
        {
            ship = _game.Zone.Vessels.Where(v => v.Derelict?.Door != null && OrbitTest.Boardable(v.Derelict.Site))
                .OrderBy(v => v.Body.Position.ToGodot().DistanceTo(_game.Survivor.WorldFeet)).FirstOrDefault();
            if (ship == null) yield return 0;
        }
        if (!Check(ship != null, $"a derelict with a door in orbit ({_game.Zone.Vessels.Count} vessels, {_game.Zone.Vessels.Count(v => v.Derelict != null)} derelicts, {_game.Zone.Vessels.Count(v => v.Derelict?.Door != null)} with a door)")) yield break;
        Int3 cell = ship.Derelict.Door.Value;
        Vector3 Door() => ship.ToWorld(StructureBridge.CellCenter(ship.Structure, cell));
        Vector3 Out() => MathX.Rotate(ship.Body.Rotation, N.Vector3.UnitX * Math.Sign(cell.X)).ToGodot();
        Vector3 Up() { Vector3 o = Out(), u = Vector3.Up - o * Vector3.Up.Dot(o); return u.LengthSquared() > 0.01f ? u.Normalized() : o.Cross(Vector3.Right).Normalized(); }
        bool Shut() => !ship.Structure.Get(cell).Open;
        void SetDoor(bool shut) { if (Shut() != shut) { Building.Toggle(ship.Structure, cell); ship.ApplyEdits(); } }
        IEnumerable<int> Stand(float off)
        {
            Vector3 eye = Door() + Out() * off;
            _game.Survivor.PlaceOutside((eye - Vector3.Up * Slice.Player.Survivor.EyeHeight).ToNumerics());
            for (int i = 0; i < 6; i++) yield return 0;
        }
        var items = new Bill();
        items.Add("stone", 1);
        foreach (bool shut in new[] { true, false })
        {
            SetDoor(shut);
            foreach (int x in Stand(3.0f)) yield return x;
            // The bag a metre and a fifth out from the door, its sack just under the line from the eye to the door: the line runs
            // through its reach and on to the door.
            Vector3 up = Up(), at = Door() + Out() * 1.2f - up * 0.6f;
            Lootable bag = _game.Zone.Loot.Bag(items, at, "Bag", Lootables.HideColour);
            bag.Flying = null;
            bag.Position = at;
            bag.Up = up;
            Vector3 x0 = up.Cross(Out()).Normalized();
            bag.Node.GlobalTransform = new Transform3D(new Basis(x0, up, x0.Cross(up)), at);
            GD.Print($"  (staged, door {(shut ? "shut" : "open")}: {ship.Name}'s door {cell} at {Door()}, the bag at {at}, the eye at {_game.Survivor.WorldEye()})");
            foreach (int x in _drive.LookAt(Door() + Out() * 1.2f, 6)) yield return x;
            bool was = Shut();
            foreach (int x in E($"a bag in front of a {(shut ? "shut" : "open")} wreck door", "E  Open bag", () => _game.Opened?.Loot == bag && Shut() == was, "opens the bag and leaves the door")) yield return x;
            _game.Zone.Loot.All.Remove(bag);
            bag.Node.QueueFree();
        }
        foreach (bool blueprint in new[] { false, true })
        {
            SetDoor(true);
            foreach (int x in Stand(3.0f)) yield return x;
            foreach (int x in ToolInHand()) yield return x;
            if (blueprint) _game.Builder.Project();
            foreach (int x in _drive.LookAt(Door(), 6)) yield return x;
            string hand = blueprint ? $"a blueprint projected (projecting {_game.Builder.Projecting})" : $"the {_game.Pack.Hand} in hand";
            foreach (int x in E($"{hand}, a wreck door 3 m off", "E  Force the door", () => !Shut(), "forces it open")) yield return x;
            if (blueprint) _game.Builder.StopProjecting();
        }
    }
}
