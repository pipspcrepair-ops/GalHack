using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using SurvivalVitals.Model;
using Wildlife;
using static GalHack.Testing.Checks;
using S = GalHack.Structures;
using N = System.Numerics;
using PhysicsSandbox.Bridges;

namespace Slice.Tests;

/// <summary>
/// The four cryopods and respawn (T2.3 slice 3; owner decision 4; OW#1; #740). Two sleepers each wake in their own pod, their
/// locker blocks theirs, holding the kit, the other two held for their pods' sleepers, sealed. Each death leaves its own corpse,
/// labelled with the sleeper, and their bag of everything not on the Belt where they fell, in the world their body is in (open
/// ground, and the bunker under its roof); a second death leaves a second corpse. An emptied bag, and an emptied body, are gone the
/// moment the last thing is taken, the menu still open (owner, 7 Dec: "the sleepers back, or any bag for that matter, should
/// disappear once emptied"). Each sleeper wakes again standing in their own pod, in a new body, whatever lay loose in its stand
/// (their own death bag) set out at its front; one who flagged another pod as home wakes there. Standing in a working pod with
/// power heals gradually, drawing on its structure's power; a pod unpowered or dead heals nothing. A sleeper who dies on the start world's moon wakes in their own pod on the start world, the view with them,
/// their corpse and bag left on the moon. Every situation is set up here; nothing is rolled again.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/RespawnTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class RespawnTest : FocusScene
{
    protected override double WatchdogMinutes => 25;

    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    Sleeper _b;
    /// <summary>With --shots=, where the respawns by R are pictured, the view as they wake.</summary>
    readonly string _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8);

    void Pictured(string name)
    {
        if (_shots != null) GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name));
    }
    Sleeper A => _game.Local;

    /// <summary>Each death met (<see cref="Game.Game.Died"/>): who, their corpse and their bag.</summary>
    readonly List<(Sleeper Who, Creature Corpse, Lootable Bag)> _deaths = new();

    protected override IEnumerable<int> Scenario()
    {
        if (World.WithMoon().FirstOrDefault() is not { } world) yield break; // (a start system with no moon in its orbit world: the set-up miss, failed by name)
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Quiet(_game);
        _game.Died += (s, corpse, bag) => _deaths.Add((s, corpse, bag));
        foreach (int x in Pods()) yield return x;
        foreach (int x in Aimed()) yield return x;
        foreach (int x in Deaths()) yield return x;
        foreach (int x in Emptied()) yield return x;
        foreach (int x in Home()) yield return x;
        foreach (int x in Heal()) yield return x;
        foreach (int x in Built()) yield return x;
        foreach (int x in Tilted()) yield return x;
        foreach (int x in Lockers()) yield return x;
        foreach (int x in Settings()) yield return x;
        foreach (int x in Moon()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>Every living sleeper's air and health kept up: only the checks kill them.</summary>
    void TopUp()
    {
        foreach (Sleeper s in _game.Sleepers.Where(s => !s.Suit.Dead))
        {
            s.Suit.Vitals.Health = s.Suit.Sim.Data.Vitals.Health.Max;
            s.Suit.Vitals.Oxygen = s.Suit.Sim.OxygenCapacity;
        }
    }

    /// <summary>
    /// What a sleeper's health does by itself a second since a moment (<paramref name="was"/>), and what the harm their suit counts (a storm,
    /// cold, thin air) took from them a second meanwhile. The harm is put back, so a pod's healing reads the same wherever the pod
    /// and the ground it is set against stand and whatever the weather does between the two; what no harm accounts for still shows.
    /// </summary>
    (double Own, double Harm) Since((double Health, double Lost, double Clock) was, Sleeper s)
    {
        double secs = _game.Clock - was.Clock, harm = (s.Suit.TotalLost - was.Lost) / secs;
        return ((s.Suit.Vitals.Health - was.Health) / secs + harm, harm);
    }

    /// <summary>A sleeper's health, the harm their suit has counted and the clock, now (<see cref="Since"/>).</summary>
    (double Health, double Lost, double Clock) Now(Sleeper s) => (s.Suit.Vitals.Health, s.Suit.TotalLost, _game.Clock);

    /// <summary>Opens a pod's lid and waits while it swings out and slides round (under 2 s), till the pod stands open.</summary>
    static IEnumerable<int> LidOpen(CryoPod pod)
    {
        pod.OpenLid();
        for (int i = 0; i < 120 && !pod.Open; i++) yield return 0;
    }

    /// <summary>Waits while a body stood into its pod eases to its stand (about a second at most), till it stands still there.</summary>
    static IEnumerable<int> SteppedIn(Slice.Player.Survivor body)
    {
        for (int i = 0; i < 180 && body.Easing; i++) yield return 0;
    }

    /// <summary>Waits while a body steps out of its pod, eased to its front (under 1 s), till it is let go.</summary>
    static IEnumerable<int> SteppedOut(Slice.Player.Survivor body)
    {
        for (int i = 0; i < 180 && body.HeldIn != null; i++) yield return 0;
    }

    IEnumerable<int> Ticks(int n)
    {
        for (int i = 0; i < n; i++) { TopUp(); yield return 0; }
    }

    static string Who(Sleeper s, Sleeper a) => s == a ? "A" : "B";

    // ---- Two sleepers, each in their own pod --------------------------------------------------------------------------------

    IEnumerable<int> Pods()
    {
        GD.Print("-- two sleepers, each woken in their own cryopod --");
        // A pod that can't hold a body refuses it, loudly, and nobody wakes outside it: something standing in B's pod as B wakes.
        CryoPod next = _game.Bunker.NextPod();
        StaticBody3D plant = Plant(next);
        foreach (int x in Ticks(2)) yield return x;
        int had = _game.Sleepers.Count();
        string refused = null;
        try { _game.AddSleeper(); }
        catch (InvalidOperationException e) { refused = e.Message; }
        Sleeper woke = _game.Sleepers.Count() > had ? _game.Sleepers.Last() : null;
        Check(refused != null && woke == null && !next.Alive,
            $"a pod with something standing in it refuses a waking sleeper, loudly, and nobody wakes outside it ({refused ?? (woke == null ? "refused silently" : $"woke {woke.Body.WorldFeet.DistanceTo(next.Stand):F2} m from its stand")})");
        plant.QueueFree();
        foreach (int x in Ticks(2)) yield return x;
        _b = woke ?? _game.AddSleeper();
        foreach (int x in Ticks(30)) yield return x;
        CryoPod pa = _game.PodOf(A), pb = _game.PodOf(_b);
        Bunker bunker = _game.Bunker;
        Bill kit = new();
        foreach (var (id, n) in _game.Zone.Data.Rules.Materials.StartKit) kit.Add(id, n);
        // Each pod's locker, a locker block of the bunker's by slot: a sleeper's own, or held for its pod's sleeper (sealed to anyone else).
        Slice.Vessels.Vessel ruin = bunker.Ruin;
        bool Own(CryoPod p, Sleeper s) => p.Sleeper == s && ruin.OwnerOf(Bunker.LockerOf(p)) == s.Id && ruin.OpensTo(Bunker.LockerOf(p), s) && ruin.Hold(Bunker.LockerOf(p)) is { } l && l.Storage.Contents.Equals(kit);
        bool Sealed(CryoPod p) => ruin.OwnerOf(Bunker.LockerOf(p)) == p.Id.Block && !ruin.OpensTo(Bunker.LockerOf(p), A) && !ruin.OpensTo(Bunker.LockerOf(p), _b);
        string Whose(ulong o) => o == A.Id ? "A's" : o == _b.Id ? "B's" : $"owner {o:x}";
        string Pod(CryoPod p) => $"pod {p.Slot + 1}: {(p.Alive ? $"alive for {Who(p.Sleeper, A)}" : "dead")}, locker {(Sealed(p) ? "sealed, held for its pod" : $"{Whose(ruin.OwnerOf(Bunker.LockerOf(p)))}, holding {ruin.Hold(Bunker.LockerOf(p))?.Storage.Contents.Sum(kv => kv.Value) ?? -1}")}";
        Check(pa != null && pb != null && pa != pb && pa.Slot == 2 && pb.Slot == 1,
            $"A wakes in pod 3 and B in pod 2, each their start pod ({string.Join("; ", bunker.Pods.Select(Pod))})");
        Check(pa != null && pb != null && A.Body.WorldFeet.DistanceTo(pa.Stand) < 0.5f && _b.Body.WorldFeet.DistanceTo(pb.Stand) < 0.5f,
            $"each stands in their own pod (A {A.Body.WorldFeet.DistanceTo(pa?.Stand ?? default):F2} m, B {_b.Body.WorldFeet.DistanceTo(pb?.Stand ?? default):F2} m from its stand)");
        Check(pa != null && pb != null && Own(pa, A) && Own(pb, _b) && bunker.Pods.Count(p => p.Alive) == 2 && bunker.Pods.Count(Sealed) == 2,
            $"each one's locker is theirs, holding the kit, open to them; the other two pods are dead and their lockers held for them, sealed ({string.Join("; ", bunker.Pods.Select(Pod))})");

        // The pods are the cryopod block (F8): each one a cryopod on the bunker's structure, as it stands (A's open, B's shut, both
        // working; the dead two shut and in their other mode), with nothing drawn or collided by hand beside it. A's lid, opened as
        // they woke, swings out and slides round first (under 2 s).
        for (int i = 0; i < 120 && pa is { Open: false }; i++) yield return 0;
        string Block(CryoPod p)
        {
            bool on = bunker.Ruin.Structure.TryGet(p.Cell, out GalHack.Structures.Block b) && bunker.Ruin.Structure.TypeOf(b).IsCryopod && !b.IsFiller;
            // By hand: a collider anywhere under it, or a box of its own (its children are its marks, its light and its slumped sleeper).
            int hand = p.FindChildren("*", "CollisionObject3D", true, false).Count + p.GetChildren().Count(n => n is MeshInstance3D);
            return $"pod {p.Slot + 1}: {(on ? "a cryopod" : "no cryopod block")} at {p.Cell}, {(b.Open ? "open" : "shut")}, {(b.Alt ? "dead" : "working")}, {p.LidState}, {hand} hand-built";
        }
        bool Right(CryoPod p) => bunker.Ruin.Structure.TryGet(p.Cell, out GalHack.Structures.Block b) && bunker.Ruin.Structure.TypeOf(b).IsCryopod
            && b.Open == (p == pa) && b.Alt == !p.Alive && Block(p).EndsWith(" 0 hand-built");
        Check(pa != null && pb != null && bunker.Pods.Count == 4 && bunker.Pods.All(Right),
            $"the bunker's four pods are cryopod blocks on its structure, A's open, B's shut, the dead two frosted, none drawn or collided by hand ({string.Join("; ", bunker.Pods.Select(Block))})");
        // Counted, never numbered (owner, 15 Dec: "the block numbers we have for our symbols"): pod and locker 1 to 4 in bars.
        string Marks(Node3D m) => m == null ? "none" : string.Join("", m.GetChildren().Select(c => c.Name.ToString().StartsWith("Block") ? "B" : "|")) + $" = {CountedMarks.Read(m)}";
        bool Counted(Node3D m, int n) => m != null && CountedMarks.Read(m) == n && m.GetChildren().All(c => c.Name.ToString().StartsWith("Bar "));
        // A locker's marks are its owner's number: a sleeper's (their start pod's), or its pod's while held for its sleeper; its lamp
        // green to A where it opens to A (A's own), red where it is sealed to A.
        Slice.Vessels.LockerFace Face(CryoPod p) { Slice.Vessels.LockerFace f = ruin.FaceOf(Bunker.LockerOf(p)); f?.Refresh(); return f; }
        Check(bunker.Pods.Count == 4 && Enumerable.Range(0, 4).All(i => Counted(bunker.Pods[i].Marks, i + 1) && Counted(Face(bunker.Pods[i])?.Marks, i + 1))
                && bunker.Pods.All(p => Face(p)?.ShowsOpen == (p == pa)) && !bunker.Ruin.Drawn.FindChildren("*", "Label3D", true, false).Any(),
            $"the four pods and their lockers show 1 to 4 bars in order, and no numeral; only A's locker's lamp green to A (pods {string.Join(", ", bunker.Pods.Select(p => Marks(p.Marks)))}; lockers {string.Join(", ", bunker.Pods.Select(p => $"{Marks(Face(p)?.Marks)} {(Face(p)?.ShowsOpen == true ? "green" : "red")}"))})");
        if (pa == null || pb == null) yield break;

        // Stood in by the pod (a device built for a body to stand in), not set down by the open ground's search: each body clears its
        // pod's parts as they stand, its soles on the base; and the world's query sees the pod (a body put into its flank overlaps it).
        var shape = new GalHack.Physics.StuckShape(Slice.Player.Survivor.Height, Slice.Player.Survivor.Radius);
        string Gaps(CryoPod p, Sleeper s, out bool clear)
        {
            var (sides, under) = Clearance(p, s.Body.WorldFeet);
            bool sees = !p.Clear(p.Stand + (_game.Bunker.At(Vector3.Right) - _game.Bunker.At(Vector3.Zero)) * 0.2f, shape); // across it, toward a flank, whatever way the bunker faces
            clear = sides > 0f && MathF.Abs(under) <= 0.01f && sees;
            return $"pod {p.Slot + 1}: least gap to its sides, back, lid and roof {sides * 1000:F0} mm, soles {under * 1000:F0} mm over its base, the query {(sees ? "sees" : "doesn't see")} its flank";
        }
        string ga = Gaps(pa, A, out bool ca), gb = Gaps(pb, _b, out bool cb);
        Check(ca && cb, $"each body stands in its pod clear of every part of it, zero overlap ({ga}; {gb})");

        // Out of the open pod on foot to its front, never wedged: walking only, no hop and nothing dug.
        foreach (int x in _drive.WalkTo(pa.Front, 0.25f, 8f, sprint: false, dig: false, hop: false)) yield return x;
        float outside = A.Body.WorldFeet.DistanceTo(pa.Front);
        Check(outside < 0.3f && pa.Open,
            $"A walks out of their open pod to its front, not wedged ({outside:F2} m from its front)");
    }

    // ---- Aiming at a device names it -----------------------------------------------------------------------------------------

    /// <summary>
    /// Where to stand and what to aim at, from in front, for each face of each device block in the bunker a person sees from its
    /// room, in each cell it fills: an open pod's back (its lower and middle cells), flanks and base, a shut pod's lid (both), every
    /// pod's roof band (its top cell), and an open pod's back, flanks and roof from inside it; and the Life Support's two cells from
    /// the room. Each with the device's name.
    /// </summary>
    IEnumerable<(string Device, string Face, Vector3 Stand, Vector3 At)> Aims(Bunker b)
    {
        const float F = PlanetSurface.Poi.BuriedPlan.Floor, Z = PlanetSurface.Poi.BuriedPlan.PodZ * PlanetSurface.Poi.BuriedPlan.Cell;
        foreach (CryoPod p in b.Pods)
        {
            float x = p.Cell.X * PlanetSurface.Poi.BuriedPlan.Cell;
            var faces = new List<(string, Vector3)> { ("roof band", new Vector3(x, F + 2.185f, Z - 0.49f)) };
            if (p.Open)
                faces.AddRange(new[] { ("back, low", new Vector3(x, F + 0.6f, Z + 0.38f)), ("back, middle", new Vector3(x, F + 1.6f, Z + 0.38f)),
                    ("port flank", new Vector3(x + 0.41f, F + 1.0f, Z)), ("starboard flank", new Vector3(x - 0.41f, F + 1.0f, Z)), ("base", new Vector3(x, F + 0.05f, Z - 0.1f)) });
            else faces.AddRange(new[] { ("lid, low", new Vector3(x, F + 0.6f, Z - 0.465f)), ("lid, middle", new Vector3(x, F + 1.6f, Z - 0.465f)) });
            foreach (var (face, at) in faces) yield return ("Cryopod", $"pod {p.Slot + 1} {face}", p.Front, b.At(at));
            if (!p.Open) continue;
            // And from inside it, standing in it, as the owner did (15 Dec): its back ahead and at its corners, its flanks, its roof.
            float eye = F + GalHack.Structures.Looks.CryopodFloor + Slice.Player.Survivor.EyeHeight;
            var inside = new[] { ("back, ahead", new Vector3(x, eye, Z + 0.38f)), ("back, port corner", new Vector3(x + 0.40f, eye, Z + 0.38f)),
                ("back, starboard corner", new Vector3(x - 0.40f, eye, Z + 0.38f)), ("back, low", new Vector3(x, F + 0.4f, Z + 0.38f)),
                ("port flank", new Vector3(x + 0.41f, eye, Z + 0.1f)), ("starboard flank", new Vector3(x - 0.41f, eye, Z + 0.1f)), ("roof", new Vector3(x, F + 2.125f, Z + 0.1f)) };
            foreach (var (face, at) in inside) yield return ("Cryopod", $"pod {p.Slot + 1} inside, {face}", p.Stand, b.At(at));
        }
        const int lx = PlanetSurface.Poi.BuriedPlan.LifeX, lz = PlanetSurface.Poi.BuriedPlan.PodZ;
        Vector3 room = b.At(new Vector3(lx, F, lz - 1.6f)); // in front of it
        string life = _game.Zone.Data.Catalogue.Type("life-support-t1").Name;
        for (int k = 0; k < 2; k++) yield return (life, $"cell {k}", room, b.At(new Vector3(lx, 1 + k, lz)));
    }

    /// <summary>The Sleeper tool's readout, aimed at each face of each device block in the bunker from in front, names that device.</summary>
    IEnumerable<int> Aimed()
    {
        GD.Print("-- aiming at a device names that device --");
        Bunker bunker = _game.Bunker;
        GalHack.Structures.Structure s = bunker.Ruin.Structure;
        var wrong = new List<string>();
        int n = 0;
        foreach (var (device, face, stand, at) in Aims(bunker).ToList())
        {
            A.Body.PlaceOutside(stand.ToNumerics());
            foreach (int x in Ticks(4)) yield return x;
            foreach (int x in _drive.LookAt(at, 4)) yield return x;
            bool on = _game.Builder.AimTakeDown();
            string said = _game.Builder.Verdict;
            n++;
            // What the look met: the collider and its layers, where (the bunker's frame), and the cell and block it maps to.
            string met = "nothing";
            if (_game.Zone.Look(A.Body, 6f, Mask.Solid, out LookHit hit))
            {
                string col = hit.Collider is CollisionObject3D c ? $"{c.Name} layer {c.CollisionLayer:X}" : hit.Collider?.GetType().Name ?? "none";
                Vector3 local = bunker.Ruin.Body.InParentToLocal(hit.Point.ToNumerics()).ToGodot();
                string block = s.TryGet(hit.Cell, out GalHack.Structures.Block blk) ? $"{s.TypeOf(blk).Id}{(blk.IsFiller ? " filler" : "")}" : "empty";
                met = $"{col} shape {hit.Shape}, at {local.X:F2} {local.Y:F2} {local.Z:F2}, normal {hit.Normal.X:F1} {hit.Normal.Y:F1} {hit.Normal.Z:F1}, {(hit.Vessel == bunker.Ruin ? "the bunker" : hit.Vessel?.Structure.Name ?? "no vessel")} cell {hit.Cell}: {block}";
            }
            if (!on || !said.StartsWith(device)) wrong.Add($"{face}: \"{said}\" ({met})");
        }
        Check(n > 0 && wrong.Count == 0, $"aimed from in front at each face of each device in the bunker, the Sleeper tool's readout names that device ({n - wrong.Count} of {n}{(wrong.Count > 0 ? $"; {string.Join("; ", wrong)}" : "")})");
    }

    /// <summary>Something solid planted in a pod's stand, in the way of a body standing there as it stands (on the props' layer, which bodies collide with).</summary>
    StaticBody3D Plant(CryoPod p)
    {
        var body = new StaticBody3D { Name = "Planted", CollisionLayer = GalHack.Physics.Layers.Props, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.3f, 0.3f, 0.3f) } });
        p.World.AddChild(body);
        body.Position = p.Stand + p.Up * 0.9f; // up its middle, as a body stands in it
        return body;
    }

    /// <summary>
    /// A body's room in a pod with its feet here, m: the least gap from its capsule (the sleeper's, up its middle) to any of the pod's
    /// parts as they stand but the base under it, and how far its soles stand over that base (below 0, in it). In the structure's frame.
    /// </summary>
    static (float Sides, float Under) Clearance(CryoPod pod, Vector3 feetWorld)
    {
        GalHack.Structures.Structure s = pod.Vessel.Structure;
        float cell = s.Grid.CellSize;
        System.Numerics.Vector3 feet = pod.Vessel.Body.InParentToLocal(feetWorld.ToNumerics()) / cell;
        s.TryGet(pod.Cell, out GalHack.Structures.Block b);
        GalHack.Structures.BlockType t = s.TypeOf(b);
        float r = Slice.Player.Survivor.Radius / cell, h = Slice.Player.Survivor.Height / cell, sides = float.MaxValue, under = float.MaxValue;
        foreach (GalHack.Structures.Part p in t.Parts.Where(p => p.Shows(b)))
        {
            System.Numerics.Vector3 lo = pod.Cell.ToVector3() + GalHack.Structures.Footprint.PartPoint(t, p.Min), hi = pod.Cell.ToVector3() + GalHack.Structures.Footprint.PartPoint(t, p.Max);
            if (hi.Y <= feet.Y + 1e-3f && lo.Y < feet.Y - 0.01f) { under = MathF.Min(under, feet.Y - hi.Y); continue; } // the base it stands on
            for (float y = r; y <= h - r + 1e-4f; y += 0.01f)
            {
                var a = feet + new System.Numerics.Vector3(0f, y, 0f);
                var d = System.Numerics.Vector3.Max(System.Numerics.Vector3.Max(lo - a, a - hi), System.Numerics.Vector3.Zero);
                sides = MathF.Min(sides, d.Length() - r);
            }
        }
        return (sides * cell, under * cell);
    }

    // ---- Corpses and bags where they fell, and waking in their own pods -----------------------------------------------------

    /// <summary>A sleeper's things: what goes in their bag, and what stays (the Belt, slot for slot: a stack of two bars on it, the rest of the bars in the bag).</summary>
    Bill Load(Sleeper s, out Bill stays)
    {
        foreach (var (id, n) in new[] { ("iron-bar", 6), ("copper-wire", 5), ("trail-ration", 3) }) s.Pack.Storage.Add(id, n);
        s.Pack.Grid[3].Item = "iron-bar";
        s.Pack.Grid[3].Count = 2;
        s.Pack.Grid.Reconcile();
        stays = new Bill();
        for (int i = 0; i < s.Pack.Grid.Toolbar; i++) if (s.Pack.Grid[i].Item is { } item) stays.Add(item, s.Pack.Grid[i].Count);
        if (s.Pack[PlayerInventory.SleeperTool] > stays[PlayerInventory.SleeperTool]) stays.Add(PlayerInventory.SleeperTool, s.Pack[PlayerInventory.SleeperTool] - stays[PlayerInventory.SleeperTool]);
        var bag = new Bill();
        foreach (var (id, n) in s.Pack.Storage.Contents) if (n > stays[id]) bag.Add(id, n - stays[id]);
        return bag;
    }

    /// <summary>A sleeper killed where they stand: the death met, its corpse and bag (none if not met within a second).</summary>
    IEnumerable<int> Kill(Sleeper s, Action<(Creature Corpse, Lootable Bag)?> met)
    {
        int had = _deaths.Count;
        s.Hurt(s.Suit.Sim.Data.Vitals.Health.Max * 3, DamageKind.Hit, null);
        for (int i = 0; i < 60 && _deaths.Skip(had).All(d => d.Who != s); i++) { TopUp(); yield return 0; }
        var d = _deaths.Skip(had).FirstOrDefault(d => d.Who == s);
        met(d.Who == s ? (d.Corpse, d.Bag) : null);
    }

    /// <summary>One death's corpse and bag lie where the sleeper fell, in that world: the corpse labelled with them, in its wildlife; the bag theirs, holding what was off the Belt.</summary>
    void WhereTheyFell(string what, Sleeper s, (Creature Corpse, Lootable Bag)? met, SurfaceZone world, Vector3 feet, Bill bag, Bill stays)
    {
        Creature c = met?.Corpse;
        Lootable b = met?.Bag;
        WildlifePatch w = world.Wildlife;
        float off = c == null ? float.NaN : WildSim.Flat(w.WorldOf(c) - feet).Length();
        bool held = c != null && (w.Sim.Creatures.Contains(c) || w.Sites.Any(site => site.Sim.Creatures.Contains(c)));
        Check(met != null && c is { Dead: true } && c.BodyOf == s && held && off < 0.5f,
            $"{what}: their corpse lies where they fell, labelled with them, held by {world.Name}'s wildlife ({(met == null ? "the death was never met" : c == null ? "no corpse" : $"{off:F2} m off, label {(c.BodyOf is Sleeper o ? Who(o, A) : "none")}, held {held}")})");
        float side = b == null ? float.NaN : WildSim.Flat(b.Position - feet).Length();
        Check(b != null && b.Owner == s && b.Claim.Ours && world.Loot.All.Contains(b) && side < 1f && b.Storage.Contents.Equals(bag) && s.Pack.Storage.Contents.Equals(stays),
            $"{what}: their bag beside it in {world.Name}, labelled with them, the Sleepers' claim, holding all but the Belt and the tool ({(b == null ? "no bag" : $"{side:F2} m off across, {b.Position.Y - feet.Y:F2} m up, {(b.Flying != null ? "falling" : "resting")}, {Describe(b.Storage.Contents)}")}; expected {Describe(bag)}; kept {Describe(s.Pack.Storage.Contents)})");
    }

    string Describe(Bill b) => b == null || b.IsEmpty ? "nothing" : _game.Zone.Data.Items.Describe(b, 6);

    /// <summary>A sleeper woken again: alive, a new body, standing in the pod in that pod's world.</summary>
    IEnumerable<int> Wake(string what, Sleeper s, CryoPod pod)
    {
        Slice.Player.Survivor old = s.Body;
        bool asked = s == A ? true : _game.Respawn(s);
        if (s == A) foreach (int x in _drive.Tap(Key.R)) yield return x;
        foreach (int x in Ticks(20)) yield return x;
        float off = s.Body.WorldFeet.DistanceTo(pod.Stand);
        Check(asked && !s.Suit.Dead && s.Body != old && s.Body.Zone == pod.World && off < 0.3f && s.Suit.Vitals.Health >= s.Suit.Sim.Data.Vitals.Health.Max - 0.5,
            $"{what}: awake again in a new body standing in {pod.Name} ({pod.Id}) in {pod.World.Name} ({(s.Suit.Dead ? $"still dead{(pod.Busy(_game.Sleepers) ? ", another sleeper waking in it" : "")}" : $"{off:F2} m from its stand, in {s.Body.Zone.Name}, health {s.Suit.Vitals.Health:F0}")}{(s.Body == old ? ", the old body" : "")})");
    }

    IEnumerable<int> Deaths()
    {
        GD.Print("-- each death leaves its corpse and bag where they fell; each sleeper wakes in their own pod --");
        SurfaceZone world = _game.Zone;
        Vector3 open = _play.FlatSpot(_game.Start, 60f, Rolled.Next(6), span: 12f);
        foreach (int x in StandAt(_game, open)) yield return x;
        foreach (int x in WildlifeHere(_game)) yield return x;
        Vector3 feet = A.Body.WorldFeet;
        Bill bag = Load(A, out Bill stays);
        (Creature, Lootable)? met = null;
        foreach (int x in Kill(A, m => met = m)) yield return x;
        WhereTheyFell("A on open ground", A, met, world, feet, bag, stays);
        Creature first = met?.Item1;

        // B in the bunker, under its roof: in the mouth of their own open pod, facing in, so their bag falls in its stand (a body in
        // the stand itself keeps the bag out of it: the placement sets it down clear of the body).
        CryoPod bPod = _game.PodOf(_b);
        Vector3 inward = (bPod.Stand - bPod.Front).Normalized();
        foreach (int x in LidOpen(bPod)) yield return x;
        _b.Body.PlaceOutside((bPod.Stand - inward * 0.75f).ToNumerics());
        _b.Body.Yaw = MathF.Atan2(-inward.X, -inward.Z);
        foreach (int x in Ticks(10)) yield return x;
        Vector3 bFeet = _b.Body.WorldFeet;
        Bill bBag = Load(_b, out Bill bStays);
        foreach (int x in Kill(_b, m => met = m)) yield return x;
        WhereTheyFell("B in the bunker, under its roof, in their pod's mouth", _b, met, world, bFeet, bBag, bStays);
        Lootable left = met?.Item2;
        Vector3 Middle(Lootable l) => l.Position + Vector3.Up * (Lootables.BagHeight / 2f);
        bool inStand = left != null && bPod.In(Middle(left));

        foreach (int x in Wake("A, by R", A, _game.PodOf(A))) yield return x;
        foreach (int x in Wake("B, in the pod their bag lay in", _b, bPod)) yield return x;
        // A pod's stand is for its sleeper (no soft-lock): what lay loose in it is set out at its front as they wake in it.
        float before = left == null ? float.NaN : WildSim.Flat(Middle(left) - bPod.Front).Length();
        bool setOut = left != null && world.Loot.All.Contains(left) && !bPod.In(Middle(left)) && before < 1f && left.Storage.Contents.Equals(bBag);
        Check(inStand && setOut && !_b.Suit.Dead,
            $"B's death bag, lying in their pod's stand, is set out at its front as they wake in it, holding what it held ({(left == null ? "no bag" : $"{(inStand ? "in the stand" : "not in the stand")} as they died; now {(bPod.In(Middle(left)) ? "still in the stand" : $"{before:F2} m from its front")}, {Describe(left.Storage.Contents)}")})");

        // A second death on open ground: a second corpse, the first still lying.
        foreach (int x in StandAt(_game, open + new Vector3(6f, 0f, 3f))) yield return x;
        feet = A.Body.WorldFeet;
        bag = Load(A, out stays);
        foreach (int x in Kill(A, m => met = m)) yield return x;
        WhereTheyFell("A's second death", A, met, world, feet, bag, stays);
        int corpses = world.Wildlife.Sim.Creatures.Count(c => c.BodyOf == A && !c.Removed);
        Check(first != null && met?.Item1 != null && met?.Item1 != first && !first.Removed && corpses >= 2,
            $"two deaths leave two corpses, the first still lying ({corpses} of A's corpses in {world.Name}'s wildlife)");
        foreach (int x in Wake("A, again", A, _game.PodOf(A))) yield return x;
    }

    // ---- Emptied, gone ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens a container lying near the local sleeper and takes all with its menu open: whether it is gone that moment (the next tick),
    /// the menu still open.
    /// </summary>
    IEnumerable<int> TakeAll(Lootable l, Action<bool, string> said)
    {
        A.Body.PlaceOutside((l.Position + Vector3.Up * 0.3f + (A.Body.WorldFeet - l.Position).Normalized() * 1.2f).ToNumerics());
        foreach (int x in Ticks(30)) yield return x;
        _game.Open(new OpenContainer { Title = l.Name, Grid = l.Grid, Loot = l, Where = () => l.Position });
        foreach (int x in _drive.Wait(2)) yield return x;
        bool open = _game.Menu.IsOpen && _game.Opened?.Loot == l;
        foreach (int x in _drive.ClickWidget("box:take-all")) yield return x;
        bool empty = l.IsEmpty, menu = _game.Menu.IsOpen;
        yield return 0;
        said(open && empty && menu && !_game.Zone.Loot.All.Contains(l), $"opened {open}, emptied {empty}, the menu open {menu}, still lying {_game.Zone.Loot.All.Contains(l)}");
        _game.Menu.Close();
        _game.CloseContainer();
    }

    IEnumerable<int> Emptied()
    {
        GD.Print("-- an emptied bag, and an emptied body, are gone at once, the menu still open --");
        Lootable bag = _deaths.Last(d => d.Who == A).Bag;
        if (bag == null) { Check(false, "A's last death left a bag to empty"); yield break; }
        foreach (int x in TakeAll(bag, (ok, why) => Check(ok, $"A's death bag, emptied through the open container, is gone that moment ({why})"))) yield return x;

        // Any body: a creature killed here holds its meat and hide, searched as a body.
        WildlifePatch w = _game.Zone.Wildlife;
        Species walker = CreatureShotTest.FaunaOf(_game).Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && !s.Husk).OrderBy(s => MathF.Abs(s.Body.Size - 1f)).FirstOrDefault();
        if (walker == null) { Check(false, "a walking creature of this world's fauna to kill"); yield break; }
        Vector3 near = A.Body.WorldFeet + new Vector3(4f, 0f, 0f);
        Creature c = w.Sim.Spawn(walker, w.PatchLocal(_game.Zone.Grounds.NaturalAt(near.X, near.Z)));
        foreach (int x in Ticks(5)) yield return x;
        w.Sim.Kill(c, null);
        foreach (int x in Ticks(10)) yield return x;
        Lootable body = _game.Zone.Loot.All.FirstOrDefault(l => l.Kind == LootKind.Corpse && l.Creature == c);
        if (body == null) { Check(false, $"the {walker.CommonName} killed lies as a body holding its things"); yield break; }
        foreach (int x in TakeAll(body, (ok, why) => Check(ok && c.MeatLeft <= 0f, $"a {walker.CommonName}'s body, emptied, is gone that moment and its creature cleared away ({why}, meat left {c.MeatLeft:F1})"))) yield return x;
    }

    // ---- Home ---------------------------------------------------------------------------------------------------------------

    IEnumerable<int> Home()
    {
        GD.Print("-- B flags A's pod as home: B wakes there --");
        CryoPod home = _game.PodOf(A);
        foreach (int x in StandAt(_game, _play.FlatSpot(_game.Start, 50f, Rolled.Next(6), span: 8f))) yield return x; // A out of the way
        _b.Respawn.FlagHome(home.Id, _game.Clock);
        Check(_b.Respawn.Home == home.Id && _b.Respawn.HomeSetAt == _game.Clock && _b.Respawn.Start == _game.PodOf(_b).Id,
            $"B's record holds the home pod and when it was flagged ({_b.Respawn.Home}, at {_b.Respawn.HomeSetAt:F2} s; the clock {_game.Clock:F2} s), their start pod kept");
        foreach (int x in Kill(_b, _ => { })) yield return x;
        foreach (int x in Wake("B, home flagged", _b, home)) yield return x;
        _b.Body.PlaceOutside(_game.Bunker.BeforeDoor.ToNumerics()); // out of the way of the pods
        foreach (int x in Ticks(10)) yield return x;
    }

    // ---- Healing in a pod ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Standing in a working pod on a structure with power heals gradually (owner, 15 Dec), the pod drawing its power from the
    /// structure: B, hurt, in their own pod gains health at the pod's rate over and above what they would anyway, while the bunker's
    /// stored energy (its bank's, and its generator's fuel's) falls by the pod's draw over and above what it spends anyway (both measured with B hurt out of the pod first);
    /// with the bunker switched off, or in a dead pod, they gain no more than out of it.
    /// </summary>
    IEnumerable<int> Heal()
    {
        GD.Print("-- standing in a powered pod heals gradually, drawing the structure's power; unpowered or dead, none --");
        CryoPod pod = _game.PodOf(_b), dead = _game.Bunker.Pods.FirstOrDefault(p => !p.Alive);
        Slice.Vessels.Vessel v = pod.Vessel;
        double hurt = _b.Suit.Sim.Data.Vitals.Health.Max * 0.4;
        GalHack.Structures.BlockType t = v.Structure.TypeOf(v.Structure.TryGet(pod.Cell, out GalHack.Structures.Block b) ? b : default);
        double Stored() => v.Power.ChargeMJ + v.Power.FuelUnits * v.Power.Rules.FuelUnitMJ;
        // Its steam: its jets blowing, on how many of the ticks stayed (past the first few, as it starts and stops).
        bool Steam(CryoPod p) => p.Steaming && p.GetChildren().OfType<CpuParticles3D>().Count(j => j.Emitting) == 2;
        int steamed = 0;
        // Over n ticks with B's feet at a spot, hurt: health gained a second (any harm put back), energy spent a second (MW), seconds.
        (double Gained, double Spent, double Seconds) result = default;
        IEnumerable<int> Stay(Vector3 at, int n, bool full = false)
        {
            steamed = 0;
            _b.Body.PlaceOutside(at.ToNumerics());
            foreach (int x in Ticks(5)) yield return x;
            _b.Suit.Vitals.Health = full ? _b.Suit.Sim.Data.Vitals.Health.Max : hurt;
            var was = Now(_b);
            double c0 = Stored();
            for (int i = 0; i < n; i++)
            {
                _b.Suit.Vitals.Oxygen = _b.Suit.Sim.OxygenCapacity;
                if (full) _b.Suit.Vitals.Health = _b.Suit.Sim.Data.Vitals.Health.Max; // (kept full: what they lose to the air is healed back, a puff at a time)
                yield return 0;
                if (i >= 10 && _game.Bunker.Pods.Any(Steam)) steamed++;
            }
            double secs = _game.Clock - was.Clock;
            result = (Since(was, _b).Own, (c0 - Stored()) / secs, secs);
        }
        foreach (int x in Stay(_game.Bunker.BeforeDoor, 120)) yield return x;
        var idle = result;
        int outside = steamed;
        foreach (int x in Stay(pod.Stand, 120)) yield return x;
        var heal = result;
        int healing = steamed;
        foreach (int x in Stay(pod.Stand, 60, full: true)) yield return x;
        int atFull = steamed;
        double gain = heal.Gained - idle.Gained, extra = heal.Spent - idle.Spent, draw = -t.Power;
        Check(gain > t.Heal * 0.7 && gain < t.Heal * 1.3 && extra > draw * 0.7 && extra < draw * 1.3,
            $"hurt, standing in their working pod, B heals gradually while the bunker's stored energy falls by the pod's draw ({gain:F2} health a second over {idle.Gained:F2} out of it, {t.Heal:F1} asked, over {heal.Seconds:F2} s; {extra * 1000:F2} kW over the bunker's {idle.Spent * 1000:F2} kW, the pod's {draw * 1000:F2} kW; stored {Stored():F3} MJ)");

        v.PowerOn = false;
        foreach (int x in Stay(pod.Stand, 60)) yield return x;
        var off = result;
        int unpowered = steamed;
        v.PowerOn = true;
        v.Structure.TryGet(pod.Cell, out GalHack.Structures.Block sound);
        v.Structure.SetHp(pod.Cell, 1);
        bool broke = !pod.Alive;
        foreach (int x in Stay(pod.Stand, 60)) yield return x;
        int broken = steamed;
        v.Structure.SetHp(pod.Cell, sound.Hp);
        Check(healing == 110 && outside == 0 && atFull == 0 && unpowered == 0 && broke && broken == 0 && pod.Alive,
            $"steam jets from both sides of B's pod all the while it heals them ({healing} of 110 ticks), and none with them out of it ({outside}), at full health ({atFull}), with the bunker switched off ({unpowered}) or the pod {(broke ? "broken" : "still sound")} ({broken})");
        (double Gained, double Spent, double Seconds) inDead = (double.NaN, 0, 0);
        if (dead != null)
        {
            foreach (int x in Stay(dead.Stand, 60)) yield return x;
            inDead = result;
        }
        Check(off.Gained <= idle.Gained + 0.5 && inDead.Gained <= idle.Gained + 0.5,
            $"with the bunker switched off, standing in the pod heals no more than out of it ({off.Gained:F2} health a second, {idle.Gained:F2} out of it); nor does a dead pod with power ({(dead == null ? "no dead pod" : $"{inDead.Gained:F2} a second")})");
        _b.Body.PlaceOutside(_game.Bunker.BeforeDoor.ToNumerics());
        foreach (int x in Ticks(10)) yield return x;
    }

    // ---- A built pod ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A base of the Sleepers' set down on the ground at a point: a 5 by 5 floor, its core and a container (storage); with an island
    /// instead of the container, a 3 by 3 floor a block over its own (x -2 to 0, y 2, z 0 to 2), held by one spar (<see cref="Spar"/>) off a
    /// post on its edge, so once the spar is gone it drops onto the base's floor, clear of its core and the post, and comes to rest at
    /// whatever tilt it falls to there (the base set down on the ground as any is, the ground's rise through it and all).
    /// Throws if a block won't go on.
    /// </summary>
    Slice.Vessels.Vessel Base(Vector3 at, bool island = false)
    {
        S.Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = "Pod base", Mode = S.CoreMode.Base };
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++) s.Set(new S.Int3(x, 0, z), S.Building.Make(s, cat.Type("iron-plated")));
        if (island)
        {
            s.Set(new S.Int3(2, 1, 0), S.Building.Make(s, cat.Type("iron-plated")));
            s.Set(new S.Int3(2, 2, 0), S.Building.Make(s, cat.Type("iron-plated")));
            s.Set(Spar, S.Building.Make(s, cat.Type("iron-plated")));
            for (int x = -2; x <= 0; x++)
                for (int z = 0; z <= 2; z++) s.Set(new S.Int3(x, 2, z), S.Building.Make(s, cat.Type("iron-plated")));
        }
        s.SetCore(new S.Int3(-2, 1, -2), S.Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        if (!island && S.Building.Place(s, new S.Int3(0, 1, 2), S.Building.Make(s, cat.Type("container-t1")), GalHack.Claims.Claim.None) is var why && why != S.PlaceError.None)
            throw new InvalidOperationException($"the base's container: {why}");
        s.DirtyChunks.Clear();
        // STAGING: founded as the build tool founds a base set down whole (BuildTool.Whole): the plants under it and its head room
        // felled first, then the ground in its cells cleared (fungal 2006952502198669605: crystals left standing through its deck
        // leant into its pod's way out, and R rightly passed the pod over).
        var frame = new Transform3D(Basis.Identity, at with { Y = _game.Zone.Grounds.Natural(at.X, at.Z) - 0.2f });
        _game.Builder.FellUnder(s, frame);
        Slice.Vessels.Vessel v = Slice.Vessels.Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), frame.Origin.ToNumerics(), 0f);
        v.ClearGround();
        v.ApplyEdits();
        return v;
    }

    /// <summary>The one block holding a base's island to it (<see cref="Base"/>): shot away, the island is cut off.</summary>
    static readonly S.Int3 Spar = new(1, 2, 0);

    /// <summary>
    /// A cryopod A builds (F8): placed on a base of theirs through the build tool's own path, it registers its ID through the one registry
    /// the bunker's pods are in and is one of A's respawn choices; A dies and wakes in it; flagged as home, its base is Home and another
    /// base's auto-transmit lands there; the base captured as a blueprint and placed again, its pods are new ones, under new IDs; a home
    /// pod on a section cut away keeps its ID and stays home, and A wakes in it; the base kept in its record (the ledger's placing) and
    /// put back, the pod keeps its ID and A their home, and a dead pod on it stays dead under its ID; taken down, a pod is freed, A's
    /// home clears and A wakes in their start pod again. Each pod's ID is its block's own, never worked out from where it is.
    /// </summary>
    IEnumerable<int> Built()
    {
        GD.Print("-- a cryopod built: a respawn point, home, Home for auto-transmit, kept by its record, cut away, copied, freed when taken down --");
        SurfaceZone world = _game.Zone;
        S.Catalogue cat = world.Data.Catalogue;
        Vector3 spot = _play.FlatSpot(_game.Start, 40f, Rolled.Next(6), span: 10f);
        Slice.Vessels.Vessel v = Base(spot);
        foreach (int x in StandAt(_game, spot + new Vector3(5f, 0f, 5f))) yield return x;
        var cell = new S.Int3(0, 1, 0);
        S.Block block = S.Building.Make(v.Structure, cat.Type("cryopod"));
        string why = _game.Builder.Restore(v, cell, block, v.Structure.MaxHp(block));
        foreach (int x in Ticks(5)) yield return x;
        CryoPod pod = v.Pods.GetValueOrDefault(cell);
        List<CryoPod> choices = _game.Choices(A).ToList();
        string Ids(IEnumerable<CryoPod> pods) => string.Join(", ", pods.Select(p => p.Id));
        Check(why == null && pod != null && pod.Id.Block != 0 && pod.Id.Block == v.Structure.RecordAt(cell).Id && _game.Pod(pod.Id) == pod && choices.Contains(pod) && pod.Alive
                && _game.Bunker.Pods.All(p => p.Vessel.Pods.GetValueOrDefault(p.Cell) == p),
            $"a cryopod built on a base of ours registers its ID as it is placed, its block's own in its structure's record, found by it, one of A's respawn choices, in the one registry the bunker's pods are in ({why ?? "placed"}; {(pod == null ? "no pod" : $"{pod.Id}, its block's record {Slice.Game.Seeds.Record(v.Structure.RecordAt(cell).Id)}, found {_game.Pod(pod.Id)?.Id.ToString() ?? "nothing"}")}; A's choices {Ids(choices)}; the bunker's {string.Join(", ", _game.Bunker.Pods.Select(p => p.Vessel.Pods.GetValueOrDefault(p.Cell) == p ? "in its structure's" : "not in its structure's"))})");
        if (pod == null) yield break;
        PodId id = pod.Id;

        // The pod they built can't take them (B standing in it): R passes it over for the next of their choices, and says so, and why.
        foreach (int x in Kill(A, _ => { })) yield return x;
        Vector3 bWas = _b.Body.WorldFeet;
        _b.Body.PlaceOutside(pod.Stand.ToNumerics());
        foreach (int x in Ticks(5)) yield return x;
        string heard = null;
        void Heard(string text, Color _) => heard ??= text.Contains("CAN'T TAKE YOU") ? text : null;
        _game.Said += Heard;
        CryoPod next = _game.Choices(A).Skip(1).FirstOrDefault(p => p.Take(_game.Sleepers, new GalHack.Physics.StuckShape(Slice.Player.Survivor.Height, Slice.Player.Survivor.Radius)));
        string refused = pod.Refusal(_game.Sleepers, new GalHack.Physics.StuckShape(Slice.Player.Survivor.Height, Slice.Player.Survivor.Radius));
        foreach (int x in _drive.Tap(Key.R)) yield return x;
        foreach (int x in Ticks(20)) yield return x;
        _game.Said -= Heard;
        Pictured("respawn-passed-over.png");
        bool elsewhere = !A.Suit.Dead && next != null && A.Body.WorldFeet.DistanceTo(next.Stand) < 0.3f;
        Check(refused != null && elsewhere && heard != null && heard.Contains(pod.Vessel.Name.ToUpperInvariant()) && heard.Contains(next.Vessel.Name.ToUpperInvariant()),
            $"A, by R, the pod they built taken by B standing in it: awake in their next choice, and told which pod couldn't take them and why ({(A.Suit.Dead ? "still dead" : $"{(next == null ? "no next choice" : $"{A.Body.WorldFeet.DistanceTo(next.Stand):F2} m from {next.Vessel.Name}'s pod {next.Id}")}")}; the built pod: {refused ?? "takes them"}; heard: {heard ?? "nothing"})");
        _b.Body.PlaceOutside(bWas.ToNumerics());
        foreach (int x in Ticks(5)) yield return x;

        // A dies out here and wakes in the pod they built, the nearest of theirs (no home flagged).
        foreach (int x in Kill(A, _ => { })) yield return x;
        foreach (int x in Wake("A, by R, with a pod built", A, pod)) yield return x;
        if (_shots != null) foreach (int x in Ticks(30)) yield return x;
        Pictured("respawn-built-pod.png");

        // Home: flagged on the pod, its base is Home, and another base's auto-transmit sends its storage there.
        bool flagged = _game.SetHome(A, pod);
        Slice.Vessels.Vessel sender = Base(_play.FlatSpot(spot, 25f, Rolled.Next(6), span: 10f));
        sender.AutoTransmit = true;
        sender.Storage.Add("stone", 5);
        int had = v.Storage.Count("stone");
        foreach (int x in Ticks(70)) yield return x;
        int sent = v.Storage.Count("stone") - had;
        Check(flagged && A.Respawn.Home == id && A.Respawn.HomeSetAt > 0 && _game.Home == v && sent == 5 && sender.Storage.Count("stone") == 0,
            $"A flags the pod they built as home, in their record; its base is Home, and a base's auto-transmit lands its storage there (flagged {flagged}, A's home {A.Respawn.Home?.ToString() ?? "none"}, Home {_game.Home?.Name ?? "none"}{(_game.Home == v ? ", the pod's base" : "")}; {sent} of 5 stone sent, {sender.Storage.Count("stone")} left aboard)");

        // A second pod on the base, killed (its block in its other mode): it stays dead, under its ID, through the fold.
        var deadCell = new S.Int3(2, 1, -2);
        string whyDead = _game.Builder.Restore(v, deadCell, block, v.Structure.MaxHp(block));
        foreach (int x in Ticks(5)) yield return x;
        CryoPod dead = v.Pods.GetValueOrDefault(deadCell);
        dead?.Die();
        PodId deadId = dead?.Id ?? default;

        // Captured as a blueprint (BLUEPRINTS' save: a design) and placed as a structure of its own: its pods are new pods, under new IDs.
        // (Placed well away from the start: a base set down whole clears the ground under it, and the ground stays cleared.)
        foreach (int x in StandAt(_game, _play.FlatSpot(_game.Start, 200f, Rolled.Next(6), span: 10f))) yield return x;
        S.Structure plan = S.Blueprint.Load(Slice.Construction.BlueprintLibrary.Text(v.Structure, "Pod base copy"), cat, out List<string> errors);
        Slice.Vessels.Vessel copy = null;
        string whyCopy = plan == null ? string.Join("; ", errors) : null;
        if (plan != null) foreach (int x in _play.PlaceWhole(plan, (placed, refused) => (copy, whyCopy) = (placed, refused))) yield return x;
        foreach (int x in Ticks(5)) yield return x;
        var live = world.Vessels.Where(o => o != copy).SelectMany(o => o.Pods.Values).Select(p => p.Id).ToHashSet();
        List<CryoPod> copied = copy?.Pods.Values.ToList() ?? new List<CryoPod>();
        Check(copy != null && copied.Count == 2 && copied.All(p => p.Id.Block != 0 && !live.Contains(p.Id) && _game.Pod(p.Id) == p) && copied.Select(p => p.Id).Distinct().Count() == 2
                && A.Respawn.Home == id && _game.Pod(id)?.Vessel == v,
            $"the base captured as a blueprint and placed again: its pods are new pods under new IDs, none a live pod's, and A's home is still the original ({(copy == null ? $"not placed: {whyCopy}" : $"{copied.Count} pods: {Ids(copied)}; the originals {id}, {deadId}")}; A's home {A.Respawn.Home?.ToString() ?? "none"} {(_game.Pod(id)?.Vessel == v ? "on the original" : "elsewhere")})");
        if (copy != null) world.Remove(copy);

        // Cut away: a pod built on an island held to a base by one spar, flagged as home; the spar shot away, the island and the pod
        // on it are a wreck of their own, and the pod keeps its ID and is still A's home; A dies and wakes in it there.
        Vector3 at = _play.FlatSpot(spot, 30f, Rolled.Next(6), span: 16f);
        GD.Print($"  (set-up: {Playthrough.Clearing(world, at, 8f)} trees and boulders felled round the island's base: it drops onto its floor alone)");
        Slice.Vessels.Vessel isle = Base(at, island: true);
        var podCell = new S.Int3(-1, 3, 1);
        foreach (int x in StandAt(_game, at + new Vector3(-6f, 0f, 6f))) yield return x;
        string whyIsle = _game.Builder.Restore(isle, podCell, block, isle.Structure.MaxHp(block));
        foreach (int x in Ticks(5)) yield return x;
        CryoPod onIsle = isle.Pods.GetValueOrDefault(podCell);
        bool homed = onIsle != null && _game.SetHome(A, onIsle);
        PodId isleId = onIsle?.Id ?? default;
        N.Vector3 hitAt = isle.Body.InParentPoint(StructureBridge.CellCenter(isle.Structure, Spar) - N.Vector3.UnitZ * 0.5f);
        isle.Hits.Shot(Spar, hitAt, GalHack.Physics.MathX.Rotate(isle.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, S.DamageType.Kinetic);
        foreach (int x in Ticks(120)) yield return x;
        CryoPod cut = onIsle == null ? null : _game.Pod(isleId);
        if (cut != null) GD.Print($"  (the island came to rest with its pod tilted {Tilt(cut):F1} degrees)");
        Check(whyIsle == null && homed && cut != null && cut.Vessel != isle && cut.Vessel.Structure.Core == null && !isle.Structure.Has(podCell) && A.Respawn.Home == isleId && _game.Choices(A).FirstOrDefault() == cut,
            $"a home pod on a section cut away keeps its ID and is still A's home, their first choice ({whyIsle ?? "placed"}, home flagged {homed}; {isleId} {(cut == null ? "not found" : cut.Vessel == isle ? "still on its base" : $"on {cut.Vessel.Name}, {(cut.Vessel.Structure.Core == null ? "no core" : "a core")}")}; A's home {A.Respawn.Home?.ToString() ?? "none"}; A's first choice {_game.Choices(A).FirstOrDefault()?.Id.ToString() ?? "none"})");
        if (cut == null) yield break;
        foreach (int x in Kill(A, _ => { })) yield return x;
        foreach (int x in Wake("A, home cut away", A, cut)) yield return x;
        Slice.Vessels.Vessel wreck = cut.Vessel;
        _game.SetHome(A, pod); // home on the built pod again

        // Kept by its record and put back (the ledger's path for a world out of play): the pod keeps its ID, A their home.
        A.Body.PlaceOutside((spot + new Vector3(6f, 1f, 6f)).ToNumerics());
        foreach (int x in Ticks(10)) yield return x;
        Slice.Orbit.ZoneLedger.Placing kept = Slice.Worlds.WorldManager.PlacingOf(v, world);
        world.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
        bool away = _game.Pod(id) == null;
        Slice.Vessels.Vessel back = Slice.Worlds.WorldManager.PutBack(world, Slice.Game.Seeds.Record(kept.Id), kept, new GalHack.Items.Bill());
        foreach (int x in Ticks(10)) yield return x;
        CryoPod again = _game.Pod(id);
        Check(away && back != null && back.Id == kept.Id && again != null && again.Vessel == back && again.Cell == cell && A.Respawn.Home == id && _game.Home == back,
            $"its base kept by its record and put back, the pod keeps its ID and A their home ({(away ? "out of play, not found" : "still found out of play")}; back {(back == null ? "not" : Slice.Game.Seeds.Record(back.Id))}; {id} {(again == null ? "not found" : again.Vessel == back ? "on it" : "elsewhere")}; A's home {A.Respawn.Home?.ToString() ?? "none"}; Home {_game.Home?.Name ?? "none"})");
        if (back == null) yield break;
        CryoPod deadAgain = dead == null ? null : _game.Pod(deadId);
        Check(whyDead == null && dead != null && deadAgain != null && deadAgain.Vessel == back && deadAgain.Cell == deadCell && !deadAgain.Alive && deadAgain.Block.Alt,
            $"a dead pod on it, kept by its record and put back, is still dead under the same ID ({whyDead ?? "placed"}; {(dead == null ? "no pod" : $"{deadId} {(deadAgain == null ? "not found" : $"{(deadAgain.Vessel == back ? "on it" : "elsewhere")} at {deadAgain.Cell}, {(deadAgain.Alive ? "working" : "dead")}")}")})");

        // Taken down: freed, A's home clears, and A wakes in a pod they still hold (their start pod).
        _game.Builder.Remove(back, cell);
        foreach (int x in Ticks(5)) yield return x;
        Check(_game.Pod(id) == null && !back.Pods.ContainsKey(cell) && A.Respawn.Home == null && _game.Home != back && !_game.Choices(A).Any(p => p.Vessel == back),
            $"taken down, the pod is freed and A's home clears, Home and A's choices without it ({(_game.Pod(id) == null ? "not found" : "still found")}, {back.Pods.Count} pods on its base; A's home {A.Respawn.Home?.ToString() ?? "none"}; Home {_game.Home?.Name ?? "none"}; A's choices {Ids(_game.Choices(A))})");
        foreach (int x in Kill(A, _ => { })) yield return x;
        foreach (int x in Wake("A, their built pod taken down", A, _game.PodOf(A))) yield return x;
        world.Remove(back);
        world.Remove(sender);
        world.Remove(isle);
        world.Remove(wreck);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>
    /// Ground near a point where a bag set down stays where it lands: the placement's own spot for it, on every side within a bag's toss,
    /// is the point itself (a slope or a rock there shoves it aside to the nearest clear spot, on a crater's wall metres off). Null if none.
    /// </summary>
    Vector3? BagGround(Vector3 near)
    {
        for (int i = 0; i < 60; i++)
        {
            Vector3 g = _play.FlatSpot(near, 20f + 5f * i, i * 0.9f, span: 6f);
            bool steady = true;
            for (int k = 0; k < 4 && steady; k++)
            {
                Vector3 at = _game.Zone.Grounds.NaturalAt(g.X + MathF.Cos(k * MathF.PI / 2f) * 0.45f, g.Z + MathF.Sin(k * MathF.PI / 2f) * 0.45f);
                Vector3 spot = _game.Zone.Placement.Spot(at, null, Lootables.BagShape);
                steady = new Vector2(spot.X - at.X, spot.Z - at.Z).Length() < 0.2f;
            }
            if (steady) return g;
        }
        return null;
    }

    // ---- A pod at any tilt ---------------------------------------------------------------------------------------------------

    /// <summary>How far a pod stands from upright, degrees: its up against the world's.</summary>
    static float Tilt(CryoPod p) => Mathf.RadToDeg(p.Up.AngleTo(Vector3.Up));

    /// <summary>A body's gravity's up where it stands, in the world (what its up is when nothing holds it: CharacterBinding.Move).</summary>
    static Vector3 GravityUp(Slice.Player.Survivor b)
    {
        N.Vector3 g = b.Zone.Physics.GravityAt(b.Body);
        if (b.Body.Frame != null) g = GalHack.Physics.Riding.DirectionToWorld(b.Body.Frame, g);
        return -g.ToGodot().Normalized();
    }

    /// <summary>The sleeper's body made one of this shape (a big or small person's: the sleeper's own is typical), its capsule and its body's measure.</summary>
    internal static void Reshape(Slice.Player.Survivor s, GalHack.Physics.StuckShape shape)
    {
        CollisionShape3D cs = s.Node.GetChildren().OfType<CollisionShape3D>().First();
        var c = (CapsuleShape3D)cs.Shape;
        c.Height = shape.Height;
        c.Radius = shape.Radius;
        cs.Position = Vector3.Up * (shape.Height / 2f);
        s.Body.Shape = shape;
    }

    /// <summary>A pod's cabin: an 11 by 11 room, its machines and the cryopod with their backs to its walls, and a command chair.</summary>
    internal static S.Structure PodRoom(S.Catalogue cat, string name, bool ship, bool gravity, S.Int3 cell, S.Int3 chair)
    {
        var s = new S.Structure(cat) { Name = name, Mode = ship ? S.CoreMode.Flight : S.CoreMode.Base, GravityOn = gravity };
        // Its room: an 11 by 11 floor, walls four high and a roof, shut all round (a cabin, as a pod stands in one); its machines by its walls.
        for (int x = -5; x <= 5; x++)
            for (int y = 0; y <= 5; y++)
                for (int z = -5; z <= 5; z++)
                    if (y == 0 || y == 5 || Math.Abs(x) == 5 || Math.Abs(z) == 5) s.Set(new S.Int3(x, y, z), S.Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new S.Int3(-4, 1, -4), S.Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        foreach (var (c, id, front) in new[] { (new S.Int3(4, 1, -4), "generator-t1", S.Dir.PosZ), (new S.Int3(-4, 1, -2), "capacitor-t1", S.Dir.PosX), (new S.Int3(-4, 1, 2), "container-t1", S.Dir.PosX), (cell, "cryopod", S.Dir.NegZ), (chair, "command-chair", S.Dir.NegZ) })
        {
            var (at, block) = LivingTest.At(s, cat.Type(id), c, LivingTest.Facing(front));
            if (S.Building.Place(s, at, block, GalHack.Claims.Claim.None) is var why && why != S.PlaceError.None)
                throw new InvalidOperationException($"the tilted structure's {id}: {why}");
        }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>
    /// A pod holds its body at any tilt its structure stands at, and a held body leans with what holds it (PLANNING, 16 Dec): a small
    /// structure of ours with a pod by the back wall of its room (an 11 by 11 floor walled and roofed, room before the pod and at its sides for a body standing upright at a steep tilt, its core, a generator, a capacitor and a container of
    /// fuel, and a command chair), level, tilted a few degrees (2 to 5) and steeply (33 to 35, its pod tipped forward), each about a rolled way and heading: as a
    /// wreck lies and as a base stands (fixed, the world's gravity on its deck, <see cref="Slice.Vessels.Vessel.SpawnGroundWreck"/>,
    /// <see cref="Slice.Vessels.Vessel.SpawnBase"/>), and as a ship landed with its core's gravity off and on. Each time the pod takes a
    /// big, a typical and a small body standing as it stands, and refuses with something fixed in its stand and with another sleeper in
    /// it; B held in it stays at its stand, still, till B's legs move, and is set down out of its front; nothing is built in the cells before it,
    /// its own; with its lid shut, or something fixed before it, B stays held (and the pod refuses a body), till it is opened or taken away; a free body on its deck keeps its
    /// gravity's up; A sits in its chair leaning with it and stands up to their gravity's up; and, flagged home, A dies and wakes in it in
    /// a big, a small and a typical body, held standing as it stands, at its stand, heals in it from hurt to full at its full rate with its
    /// lid open, never leaving its stand, and steps out of its front with a step (PLANNING, 16 Dec: a pod holds its body still, as a seat
    /// does), their up their gravity's again.
    /// </summary>
    IEnumerable<int> Tilted()
    {
        GD.Print("-- a pod holds its body at any tilt its structure stands at, the body leaning with it --");
        SurfaceZone world = _game.Zone;
        S.Catalogue cat = world.Data.Catalogue;
        Vector3 back = A.Body.WorldFeet; // where A stands now, and stands again after (the moon's trip sets its ship down near A)
        // A big body (the tallest person, Figure.HeightCap), a small one (the shortest child) and a typical one (a sleeper's), last so A ends as they began.
        var bodies = new (string Name, GalHack.Physics.StuckShape Shape)[]
        {
            ("big", new GalHack.Physics.StuckShape(global::Wildlife.Figure.HeightCap, Slice.Player.Survivor.Radius)),
            ("small", new GalHack.Physics.StuckShape(1.05f, 0.2f)),
            ("typical", new GalHack.Physics.StuckShape(Slice.Player.Survivor.Height, Slice.Player.Survivor.Radius)),
        };
        string[] kinds = { "wreck lying", "base standing", "ship landed, its gravity off,", "ship landed, its gravity on," };
        var cases = kinds.SelectMany(k => new[] { 0f, 2f + (float)Rolled.NextDouble() * 3f, 33f + (float)Rolled.NextDouble() * 2f }.Select(t => (Kind: k, Tilt: t))).ToList();
        for (int n = 0; n < cases.Count; n++)
        {
            var (kind, tilt) = cases[n];
            bool ship = kind.StartsWith("ship"), gravity = kind.EndsWith("on,");
            S.Int3 cell = new(0, 1, 3), chair = new(3, 1, 1);
            S.Structure s = PodRoom(cat, $"Tilted pod {n}", ship, gravity, cell, chair);
            // Set down tilted about a rolled level way, on a rolled heading, its floor clear of the ground under it.
            Vector3 spot = _play.FlatSpot(_game.Start, 60f + 30f * n, Rolled.Next(6), span: 14f);
            Vector3 aside = spot + new Vector3(9f, 0f, 9f);
            foreach (int x in StandAt(_game, aside)) yield return x; // the ground and its trees there streamed in first, so the clearing finds them
            Playthrough.Clearing(world, spot, 20f); // its trees felled, a rainforest's wide crowns too
            // Steeply (33 to 35 degrees), always tipped forward, its pod's front dipping (a body held but simulating slid out of its front at 33.4,
            // hot_spring_ice 214677837); a few degrees, a rolled way.
            float way = (float)(Rolled.NextDouble() * Math.Tau), heading = (float)(Rolled.NextDouble() * Math.Tau);
            N.Quaternion headed = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, heading);
            s.TryGet(cell, out S.Block podBlock);
            N.Vector3 podAhead = S.Orientations.Matrix(podBlock.Rot).Apply(S.Dirs.Normal(s.LookOf(podBlock).Front ?? S.Dir.NegZ)), podFront = N.Vector3.Transform(podAhead, headed);
            S.Int3 before = cell + new S.Int3((int)MathF.Round(podAhead.X), (int)MathF.Round(podAhead.Y), (int)MathF.Round(podAhead.Z)); // the cell past its front ones
            N.Vector3 axis = tilt >= 20f ? N.Vector3.Normalize(N.Vector3.Cross(N.Vector3.UnitY, podFront with { Y = 0f })) : new N.Vector3(MathF.Cos(way), 0f, MathF.Sin(way));
            N.Quaternion turn = N.Quaternion.CreateFromAxisAngle(axis, Mathf.DegToRad(tilt)) * headed;
            float ground = Enumerable.Range(0, 121).Max(i => world.Grounds.Natural(spot.X + i % 11 - 5f, spot.Z + i / 11 - 5f));
            Vector3 at = spot with { Y = ground + 0.55f + 5.5f * MathF.Sin(Mathf.DegToRad(tilt)) };
            Slice.Vessels.Vessel v;
            if (kind.StartsWith("wreck")) v = Slice.Vessels.Vessel.SpawnGroundWreck(world, TestRows.Ours(s), at.ToNumerics(), turn);
            else
            {
                v = ship ? Slice.Vessels.Vessel.Spawn(world, TestRows.Ours(s), at.ToNumerics(), 0f, landed: true) : Slice.Vessels.Vessel.SpawnBase(world, TestRows.Ours(s), at.ToNumerics(), 0f);
                v.Body.InParentRotation = turn; // set down at that tilt, held where it stands
                v.Binding.Teleport();
            }
            v.Storage.Add("biofuel", 20); // its generator's fuel
            foreach (int x in Ticks(30)) yield return x;
            // A ship stands landed where it was set (as Vessel.Spawn landed leaves it); an edit to its blocks wakes it, and at 33 degrees
            // it would slide down the slope, so after one it is set landed again just as it stood.
            N.Vector3 stoodAt = v.Body.InParentPosition;
            N.Quaternion stoodAs = v.Body.InParentRotation;
            void StandAgain()
            {
                if (!ship) return;
                v.Controller.PlaceLanded(v.Body, stoodAt, 0f);
                v.Body.InParentRotation = stoodAs;
                v.Body.InParentVelocity = N.Vector3.Zero;
                v.Binding.Teleport();
            }
            CryoPod pod = v.Pods.GetValueOrDefault(cell);
            if (pod == null) throw new InvalidOperationException($"the tilted structure at {tilt:F1} degrees has no pod");
            Vector3 podOut = pod.Front - pod.Stand, podLevel = (podOut - pod.Up * podOut.Dot(pod.Up)).Normalized(); // its front, square to its up
            float dip = Mathf.RadToDeg(MathF.Asin(Mathf.Clamp(-podLevel.Y, -1f, 1f)));
            string where = $"on a {kind} tilted {Tilt(pod):F1} degrees{(dip > 1f ? $", its pod tipped forward {dip:F1}" : "")}";

            // Its hold, in its own frame: every body size, standing as it stands; refused for something fixed in its stand, and for a sleeper in it.
            var held = bodies.Select(b => (b.Name, Takes: pod.Take(_game.Sleepers, b.Shape), In: InTheWay(pod, b.Shape))).ToList();
            StaticBody3D plant = Plant(pod);
            foreach (int x in Ticks(2)) yield return x;
            bool blocked = !pod.Take(_game.Sleepers, bodies[2].Shape);
            plant.QueueFree();
            _b.Body.StandIn(pod.Holder);
            foreach (int x in Ticks(2)) yield return x;
            bool occupied = !pod.Take(_game.Sleepers, bodies[2].Shape);
            Check(held.All(h => h.Takes) && blocked && occupied,
                $"a pod {where} takes a big, a typical and a small body standing as it stands, and refuses one with something fixed in its stand or another sleeper in it ({string.Join(", ", held.Select(h => $"{h.Name} {(h.Takes ? "taken" : $"refused, its capsule in {h.In}")}"))}; something fixed in it {(blocked ? "refused" : "taken")}; B in it {(occupied ? "refused" : "taken")})");

            // Its lid still shut, B's move takes them nowhere: nobody steps out through the glass.
            foreach (int x in Ticks(10)) yield return x;
            bool shut = !pod.Open;
            _b.Body.Legs.Move = new N.Vector2(0f, -1f);
            foreach (int x in Ticks(10)) yield return x;
            _b.Body.Legs.Move = N.Vector2.Zero;
            float shutOff = _b.Body.WorldFeet.DistanceTo(pod.Stand);
            Check(shut && shutOff < 0.01f && _b.Body.HeldIn != null,
                $"the shut lid of the pod {where} keeps B in at their stand as they move to step out ({(shut ? "shut" : "open")}; {shutOff:F3} m off its stand, {(_b.Body.HeldIn != null ? "held" : "let go")})");

            // B held in it, its lid open: still at its stand till B's own legs move (not the keys: another sleeper's step is the same step), then set down out of its front.
            foreach (int x in LidOpen(pod)) yield return x;
            float bDrift = 0f;
            for (int i = 0; i < 60; i++) { bDrift = MathF.Max(bDrift, _b.Body.WorldFeet.DistanceTo(pod.Stand)); yield return 0; }
            bool bHeld = _b.Body.HeldIn != null;
            _b.Body.Legs.Move = new N.Vector2(0f, -1f);
            foreach (int x in Ticks(2)) yield return x;
            _b.Body.Legs.Move = N.Vector2.Zero;
            foreach (int x in SteppedOut(_b.Body)) yield return x;
            string bOut = Out(pod, _b.Body, v, out bool bClear);
            Check(bHeld && bDrift < 0.01f && bClear && _b.Body.HeldIn == null,
                $"B held in the pod {where}, its lid open, stays at its stand till B's legs move, then steps out of its front ({bDrift:F3} m off its stand at most over a second, {(bHeld ? "held" : "let go")}; stepped, {bOut}, {(_b.Body.HeldIn == null ? "let go" : "still held")})");

            // The cells before it are its own (owner, 18 Dec: "anything placed in future can't be placed in front of it"): a block and a thin wall
            // panel are refused in each, and a wall just past them leaves its way out clear.
            S.ShapeDef thin = cat.Shape("panel");
            S.Block solid = S.Building.Make(v.Structure, cat.Type("iron-plated"));
            S.Block[] walls = { solid, S.Building.Make(v.Structure, cat.Type("iron-plated"), thin, Enumerable.Range(0, 24).First(r => N.Vector3.Dot(S.Orientations.Matrix(r).Apply(-N.Vector3.UnitY), -podAhead) > 0.99f)) }; // its slab on the pod's side
            S.Int3 stepCell = PhysicsSandbox.Bridges.StructureBridge.CellAt(v.Structure, v.Body.InParentToLocal((pod.Step + pod.Up * 0.5f).ToNumerics())); // the lowest of them: where its step ends
            var refusals = walls.SelectMany(w => Enumerable.Range(0, 3).Select(y => _game.Builder.Restore(v, stepCell + S.Int3.UnitY * y, w, v.Structure.MaxHp(w)))).ToList();
            StandAgain();
            foreach (int x in Ticks(2)) yield return x;
            bool itsOwn = v.Pods.GetValueOrDefault(cell) == pod;
            var past = Enumerable.Range(0, 3).Select(y => before + S.Int3.UnitY * y).ToList();
            List<string> walled = past.Select(c => _game.Builder.Restore(v, c, solid, v.Structure.MaxHp(solid))).ToList();
            StandAgain();
            _b.Body.PlaceOutside(_game.Bunker.BeforeDoor.ToNumerics());
            foreach (int x in Ticks(5)) yield return x;
            bool takesWalled = pod.Take(_game.Sleepers, bodies[0].Shape);
            for (int y = past.Count - 1; y >= 0; y--) _game.Builder.Remove(v, past[y]); // from the top: nothing left hanging
            StandAgain();
            foreach (int x in Ticks(5)) yield return x;
            Check(refusals.All(r => r == "OCCUPIED") && itsOwn && walled.All(w => w == null) && takesWalled,
                $"nothing is built in the cells before the pod {where}, its own, a block or a wall panel ({string.Join(", ", refusals.Select(r => r ?? "built").Distinct())}); a wall just past them leaves its way out clear for the biggest body ({string.Join(", ", walled.Select(w => w ?? "built").Distinct())}, {(takesWalled ? "taken" : "refused")})");

            // Something fixed in its way out: B held in it can't step out through it and stays at their stand, and the pod refuses a body
            // (respawn never wakes anyone in a pod nobody can leave); taken away, both work again.
            {
                _b.Body.StandIn(pod.Holder);
                StaticBody3D bar = Plant(pod);
                bar.Position = pod.Step + pod.Up * 0.9f;
                foreach (int x in SteppedIn(_b.Body)) yield return x;
                foreach (int x in Ticks(10)) yield return x;
                _b.Body.Legs.Move = new N.Vector2(0f, -1f);
                foreach (int x in Ticks(10)) yield return x;
                _b.Body.Legs.Move = N.Vector2.Zero;
                float walledOff = _b.Body.WorldFeet.DistanceTo(pod.Stand);
                bool walledHeld = _b.Body.HeldIn != null;
                _b.Body.PlaceOutside(_game.Bunker.BeforeDoor.ToNumerics());
                foreach (int x in Ticks(2)) yield return x;
                bool walledRefused = !pod.Take(_game.Sleepers, bodies[2].Shape);
                bar.QueueFree();
                foreach (int x in Ticks(5)) yield return x;
                bool takenAgain = pod.Take(_game.Sleepers, bodies[2].Shape);
                _b.Body.StandIn(pod.Holder);
                foreach (int x in LidOpen(pod)) yield return x;
                foreach (int x in Ticks(10)) yield return x;
                _b.Body.Legs.Move = new N.Vector2(0f, -1f);
                foreach (int x in Ticks(2)) yield return x;
                _b.Body.Legs.Move = N.Vector2.Zero;
                foreach (int x in SteppedOut(_b.Body)) yield return x;
                string outAgain = Out(pod, _b.Body, v, out bool clearAgain) + $", {pod.LidState}{(_b.Body.Leaving ? ", leaving" : "")}";
                Check(walledHeld && walledOff < 0.01f && walledRefused && takenAgain && clearAgain && _b.Body.HeldIn == null,
                    $"something fixed before the pod {where} keeps B in at their stand as they move to step out, and the pod refuses a body; taken away, it takes one and B steps out ({walledOff:F3} m off its stand, {(walledHeld ? "held" : "let go")}; {(walledRefused ? "refused" : "taken")}; {(takenAgain ? "taken" : "refused")}; stepped, {outAgain}, {(_b.Body.HeldIn == null ? "let go" : "still held")})");
            }

            // A free body on its deck, two and a half cells out of the pod's front, clear of what leans over it: nothing holds it, so its up is its gravity's, as today.
            N.Vector3 deck = new(0f, 0.55f, cell.Z - 2.5f);
            if (ship) _b.Body.PlaceAboard(v, deck);
            else _b.Body.PlaceOutside(v.ToWorld(deck).ToNumerics());
            foreach (int x in Ticks(60)) yield return x;
            float freeOff = Mathf.RadToDeg(_b.Body.WorldUp().AngleTo(GravityUp(_b.Body))), freeLean = Mathf.RadToDeg(_b.Body.WorldUp().AngleTo(pod.Up));
            float freeMoved = _b.Body.WorldFeet.DistanceTo(v.ToWorld(deck));
            Check(_b.Body.HeldIn == null && freeOff < 0.5f && _b.Body.Body.OnFloor,
                $"a free body on the deck of the {kind} tilted {Tilt(pod):F1} degrees keeps its gravity's up ({freeOff:F1} degrees off it, {freeLean:F1} off the deck's; {(_b.Body.Body.OnFloor ? "on its feet" : "off its feet")} {freeMoved:F2} m from where it was set; {(_b.Body.HeldIn == null ? "held by nothing" : "held")}; {(_b.Body.Aboard == v ? "aboard" : "on it in the zone's world")})");
            _b.Body.PlaceOutside(_game.Bunker.BeforeDoor.ToNumerics());
            foreach (int x in Ticks(5)) yield return x;

            // A's seat on the same deck: held in it, A leans with it; stood up, their up is their gravity's again.
            var input = v.Flight?.Input;
            bool sat = A.Body.Sit(v, chair);
            foreach (int x in Ticks(10)) yield return x;
            Vector3 chairUp = OnIt(v, v.ChairBasis.Y);
            float seatLean = Mathf.RadToDeg(A.Body.WorldUp().AngleTo(chairUp));
            bool seated = A.Body.Seated == v && A.Body.HeldIn != null;
            A.Body.StandUp();
            if (v.Flight != null) v.Flight.Input = input.Value; // as it was: nobody flies it
            Vector3 rose = A.Body.WorldFeet;
            foreach (int x in Ticks(60)) yield return x;
            float stoodOff = Mathf.RadToDeg(A.Body.WorldUp().AngleTo(GravityUp(A.Body)));
            Check(sat && seated && seatLean < 0.5f && A.Body.Seated == null && A.Body.HeldIn == null && stoodOff < 0.5f && A.Body.Body.OnFloor,
                $"A's seat {where} holds them leaning with it, then stands them up to their gravity's up ({(sat ? $"{seatLean:F1} degrees off the chair's up seated, {(seated ? "held" : "not held")}; stood, {stoodOff:F1} off their gravity's, {(A.Body.Body.OnFloor ? "on their feet" : "off their feet")} {A.Body.WorldFeet.DistanceTo(rose):F2} m from where they rose, at {A.Body.Body.InParentVelocity.Length():F2} m/s, {(A.Body.HeldIn == null ? "let go" : "still held")}" : "refused the seat")})");

            // Out of it, hurt: what A heals a second with nothing holding them, to set what the pod adds against. Out there a storm may have
            // hold of them, as it hasn't in the pod's cabin, so on both sides the harm they take is put back; nothing else may touch their health.
            foreach (int x in StandAt(_game, aside)) yield return x;
            A.Suit.Vitals.Health = A.Suit.Sim.Data.Vitals.Health.Max * 0.4;
            var wasOut = Now(A);
            for (int i = 0; i < 60; i++) { A.Suit.Vitals.Oxygen = A.Suit.Sim.OxygenCapacity; yield return 0; }
            var outPod = Since(wasOut, A);
            TopUp();

            bool homed = _game.SetHome(A, pod);
            GalHack.Structures.BlockType t = v.Structure.TypeOf(pod.Block);
            for (int k = 0; k < bodies.Length; k++)
            {
                var (size, shape) = bodies[k];
                // Home: A dies out here and wakes in it, in a body of that size, held standing as it stands.
                foreach (int x in StandAt(_game, aside + new Vector3(0f, 0f, 2f * k))) yield return x;
                foreach (int x in Kill(A, _ => { })) yield return x;
                Slice.Player.Survivor old = A.Body;
                bool asked = _game.Respawn(A);
                Reshape(A.Body, shape);
                foreach (int x in Ticks(20)) yield return x;
                float lean = Mathf.RadToDeg(A.Body.WorldUp().AngleTo(pod.Up)), off = A.Body.WorldFeet.DistanceTo(pod.Stand);
                bool inIt = pod.StandsIn(A.Body.WorldFeet);
                Check(homed && asked && A.Body != old && !A.Suit.Dead && lean < 0.5f && off < 0.01f && inIt && A.Body.HeldIn != null,
                    $"flagged home, A dies and wakes in the pod {where} in a {size} body, held standing as it stands, at its stand ({(asked ? $"{lean:F1} degrees off its up and {off:F3} m from its stand a third of a second on, {(inIt ? "in it" : "not in it")}, {(A.Body.HeldIn != null ? "held" : "not held")}, up {Mathf.RadToDeg(A.Body.WorldUp().AngleTo(Vector3.Up)):F1} degrees off the world's" : "no respawn")})");

                // Healing in it, its lid open (nothing shuts it): hurt, A heals to full at its heal a second over what they gain out of it, held at its stand throughout.
                pod.OpenLid();
                double max = A.Suit.Sim.Data.Vitals.Health.Max;
                A.Suit.Vitals.Health = max * 0.85;
                var wasIn = Now(A);
                float drift = 0f;
                bool heldThrough = true;
                for (int i = 0; i < 30 * 60 && A.Suit.Vitals.Health < max; i++)
                {
                    A.Suit.Vitals.Oxygen = A.Suit.Sim.OxygenCapacity;
                    yield return 0;
                    drift = MathF.Max(drift, A.Body.WorldFeet.DistanceTo(pod.Stand));
                    heldThrough &= A.Body.HeldIn != null;
                }
                bool full = A.Suit.Vitals.Health >= max;
                var inPod = Since(wasIn, A);
                double gain = inPod.Own - outPod.Own, rate = t.Heal * v.Power.Supply;
                Check(full && heldThrough && drift < 0.01f && gain > rate * 0.7 && gain < rate * 1.3 && Math.Abs(outPod.Own) < 0.1,
                    $"hurt, held in the pod {where} in a {size} body, its lid open, A heals to full at its rate, at its stand throughout ({(full ? "full" : "not full")} after {_game.Clock - wasIn.Clock:F1} s, {gain:F2} health a second over {outPod.Own:F2} out of it, {rate:F2} asked, the harm put back: {inPod.Harm:F2} a second in it, {outPod.Harm:F2} out of it; {drift:F3} m off its stand at most, {(heldThrough ? "held throughout" : "let go")}; power {(v.Powered ? "on" : "off")})");
                TopUp();

                // A step out of its front (the keys, walking for its front): let go, set down out of it, never wedged; their up is their gravity's again.
                foreach (int x in _drive.WalkTo(pod.Front, 0.3f, 8f, sprint: false, dig: false, hop: false)) yield return x;
                foreach (int x in Ticks(10)) yield return x;
                float righted = Mathf.RadToDeg(A.Body.WorldUp().AngleTo(GravityUp(A.Body)));
                string aOut = Out(pod, A.Body, v, out bool outside);
                Check(outside && A.Body.HeldIn == null && righted < 0.5f,
                    $"A steps out of the front of the pod {where} in a {size} body, not wedged, let go to their gravity's up ({aOut}, {(A.Body.HeldIn == null ? "let go" : "still held")}, up {righted:F1} degrees off their gravity's, {Mathf.RadToDeg(A.Body.WorldUp().AngleTo(Vector3.Up)):F1} off the world's)");
            }
            TopUp();
            A.Respawn.ClearHome();
            foreach (int x in StandAt(_game, aside)) yield return x; // off it before it goes
            world.Remove(v);
            foreach (int x in Ticks(5)) yield return x;
        }
        foreach (int x in StandAt(_game, back)) yield return x;
    }

    /// <summary>
    /// Where a body stands against a pod after stepping out: clear of its front (out of it, over 0.6 m out along its front), and its feet
    /// in the pod's own frame (across, up, out of its front, from its stand).
    /// </summary>
    static string Out(CryoPod pod, Slice.Player.Survivor body, Slice.Vessels.Vessel v, out bool clear)
    {
        Vector3 front = (pod.Front - pod.Stand).Normalized(), up = pod.Up, across = up.Cross(front).Normalized(), d = body.WorldFeet - pod.Stand;
        float outward = d.Dot(front);
        bool inIt = pod.StandsIn(body.WorldFeet);
        clear = !inIt && outward > 0.6f;
        return $"{outward:F2} m out of its front, {(inIt ? "still in it" : "out of it")}, feet {d.Dot(across):F2} across, {d.Dot(up):F2} up, {outward:F2} out from its stand in its frame, {(body.Body.OnFloor ? "on their feet" : "off their feet")}, {(body.Aboard == v ? "aboard" : "off it")}";
    }

    /// <summary>What a body of this shape standing in a pod as it stands overlaps (<see cref="CryoPod.Clear"/>'s capsule), by name, and where up its up.</summary>
    static string InTheWay(CryoPod pod, GalHack.Physics.StuckShape shape)
    {
        Vector3 up = pod.Up, mid = pod.Stand + up * (shape.Height / 2f + 0.01f);
        var hits = pod.World.Query.Overlaps(new CapsuleShape3D { Radius = shape.Radius, Height = shape.Height }, new Transform3D(new Basis(new Quaternion(Vector3.Up, up)), mid), GalHack.Physics.Engine.Mask.Stand, 8);
        Vector3 top = pod.Stand + up * shape.Height;
        string ground = $"the ground {pod.Stand.Y - pod.World.Grounds.Natural(pod.Stand.X, pod.Stand.Z):F2} m under its stand, {top.Y - pod.World.Grounds.Natural(top.X, top.Z):F2} m under its top";
        return (hits.Count == 0 ? "nothing" : string.Join(", ", hits.Select(h => h["collider"].AsGodotObject() is Node n ? $"{n.Name} ({n.GetParent()?.Name})" : $"rid {h["rid"].AsRid().Id} id {h["collider_id"]} shape {h["shape"]}").Distinct())) + "; " + ground;
    }

    /// <summary>A direction on a structure (in its frame) in the world.</summary>
    static Vector3 OnIt(Slice.Vessels.Vessel v, Vector3 local) => GalHack.Physics.Riding.DirectionToWorld(v.Body, local.ToNumerics()).ToGodot().Normalized();

    // ---- A death on the moon ------------------------------------------------------------------------------------------------

    IEnumerable<int> Moon()
    {
        GD.Print("-- A dies on the start world's moon: awake in their own pod on the start world --");
        SurfaceZone start = _game.Zone;
        foreach (int x in _drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = _game.Zone;
        if (moon == start || A.Body.Zone != moon) { Check(false, $"set-up: A on the moon ({moon.Name}, A in {A.Body.Zone.Name})"); yield break; }
        foreach (int x in Ticks(30)) yield return x;
        if (BagGround(A.Body.WorldFeet) is not Vector3 open) { Fail("SET-UP MISS, no ground on the moon where a bag set down stays where it lands"); yield break; }
        foreach (int x in StandAt(_game, open)) yield return x;
        Vector3 feet = A.Body.WorldFeet;
        Bill bag = Load(A, out Bill stays);
        (Creature, Lootable)? met = null;
        foreach (int x in Kill(A, m => met = m)) yield return x;
        WhereTheyFell("A on the moon", A, met, moon, feet, bag, stays);
        CryoPod pod = _game.PodOf(A);
        foreach (int x in Wake("A, dead on the moon", A, pod)) yield return x;
        Check(pod.World == start && _game.Zone == start && A.Body.Zone == start && _game.Spaceflight.Below == start,
            $"A wakes on the start world, the view and the seam with them (view {_game.Zone.Name}, body {A.Body.Zone.Name}, below {_game.Spaceflight.Below?.Name})");
        Check(met?.Item1 is { Removed: false } c && moon.Wildlife.Sim.Creatures.Contains(c) && met?.Item2 is { } b && moon.Loot.All.Contains(b),
            "and their corpse and bag stay on the moon");
    }
}
