using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Turrets that aim and fire by themselves (F58 slice 3), on a fresh random world: a powered iron deck with a minigun turret on its roof
/// and nobody at its controls. A grazer near it is left alone. Of two Husks behind it the turret takes the closer, turning there no
/// faster than its row's rate, kills it and goes on to the other; it never fires at one behind a wall, nor while a sleeper stands in
/// its line; switched off it stays parked. A rocket turret doesn't fire at a Husk its burst would reach its own deck from. And with the
/// wild let go, it hits a Husk on the run. Every ship weapon fires at its own rhythm and misses by its spread (TurretTest.Rhythm.cs).
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/TurretTest.tscn
/// (windowed with -After '--shots=DIR' it saves the turret turning and firing there.)
/// </summary>
public partial class TurretTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    string _shots;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    WildlifePatch _wild;
    readonly HashSet<ulong> _ours = new();
    readonly HashSet<Town> _peace = new();

    /// <summary>
    /// STAGING: only what the scene puts near is near, for the whole run, every frame: any other creature, living or dead, a native
    /// wandering in or one a patch brings as the sleeper moves, is taken away, so nothing but its own crosses a turret's line. A
    /// settlement whose people are hostile is left in peace with us: a turret rightly takes those of them who fight, the closer first.
    /// </summary>
    void Keep()
    {
        if (_wild == null) return;
        for (int i = 0; i < _wild.SimCount; i++)
        {
            WildSim sim = _wild.SimAt(i, out _);
            foreach (Creature c in sim.Creatures)
                if (!c.Removed && !_ours.Contains(c.Born)) sim.Remove(c);
        }
        SurfaceZone zone = _game.Zone;
        foreach (Town t in zone.Places.Towns.Where(t => t.Memory.Mood == PoiGenerator.Gen.Mood.Hostile))
        {
            var fight = t.People.Where(t.Hostile).Select(q => { Vector3 at = t.World(q.Pos); return zone.NearestCopy(at, _game.Survivor.WorldFeet).DistanceTo(_game.Survivor.WorldFeet); }).ToList();
            if (_peace.Add(t)) GD.Print($"  (set-up: a hostile settlement is left in peace with us: {fight.Count} of its {t.People.Count} people would fight, the nearest {(fight.Count > 0 ? $"{fight.Min():F0} m off" : "none")})");
            t.Memory.Mood = PoiGenerator.Gen.Mood.Peaceful;
        }
    }

    /// <summary>
    /// The one the scene put down as it is now: as the sleeper moves, the wildlife's patches are laid again and each living creature is
    /// carried into its new patch as a new one of the same ID, the old let go; a body is not carried, and stays as it was.
    /// </summary>
    Creature Now(Creature c) => _game.Zone.Whose(c.Born) as Creature ?? c;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        if (_shots != null) System.IO.Directory.CreateDirectory(_shots);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        Keep();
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

    /// <summary>The turret's anchor: on top of a two-block mast amidships, so it sees all round over its deck.</summary>
    internal static readonly Int3 Gun = new(0, 3, 0);

    /// <summary>A command chair on the deck, beside the mast (F40's gunner).</summary>
    internal static readonly Int3 Chair = new(-1, 1, -1);

    internal static Structure Deck(Catalogue cat, string turret, bool shield = false, bool chair = false)
    {
        var s = new Structure(cat) { Name = "Turret deck", Mode = GalHack.Structures.CoreMode.Base };
        Block Make(string id) => Building.Make(s, cat.Type(id));
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++) s.Set(new Int3(x, 0, z), Make("iron-plated"));
        Int3 size = cat.Type(turret).Size;
        for (int x = 0; x < size.X; x++)
            for (int y = 1; y <= 2; y++)
                for (int z = 0; z < size.Z; z++) s.Set(new Int3(x, y, z), Make("iron-plated"));
        s.Set(Gun, Make(turret));
        s.SetCore(new Int3(-3, 1, -3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(-3, 1, 3), Make("generator-t1"));
        s.Set(new Int3(-3, 1, 1), Make("container-t1"));
        if (shield) s.Set(new Int3(-2, 1, -2), Make("shield-t1"));
        if (chair) s.Set(Chair, Make("command-chair"));
        CoreCraft.Bank(s, cat, new[] { new Int3(3, 1, -3), new Int3(3, 1, -1), new Int3(3, 1, 1), new Int3(3, 1, 3) });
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
        SurfaceZone zone = _game.Zone;
        zone.Weather.Bridge.Calm = true;
        WildlifePatch wild = zone.Wildlife;
        wild.Frozen = true;
        Catalogue cat = zone.Data.Catalogue;
        if (OS.GetCmdlineUserArgs().Contains("--rhythm")) // the rhythm and inaccuracy part alone
        {
            foreach (int x in Rhythm(play)) yield return x;
            _game.QueueFree();
            foreach (int x in _drive.Wait(5)) yield return x;
            yield break;
        }

        // ---- Angles is Line the other way round, however the turret is set -----------------------------------
        float worst = 0f;
        foreach (BlockType t in cat.Types.Where(t => t?.Function == "turret"))
            for (byte rot = 0; rot < 24; rot++)
            {
                var one = new Structure(cat);
                one.Set(Int3.Zero, Building.Make(one, t) with { Rot = rot });
                Block b = one.Get(Int3.Zero);
                if (Aiming.Of(one.LookOf(b)) is not Aiming a) continue;
                for (float yaw = -3f; yaw <= 3f; yaw += 0.75f)
                    for (float pitch = a.Least; pitch <= a.Most; pitch += 0.4f)
                    {
                        var (y, p) = Arcs.Angles(one, b, a, Arcs.Line(one, Int3.Zero, b, a, yaw, pitch).Dir * 7f);
                        worst = MathF.Max(worst, MathF.Max(MathF.Abs(MathF.IEEERemainder(y - yaw, MathF.Tau)), MathF.Abs(p - pitch)));
                    }
            }
        Check(worst < 1e-3f, $"the aim worked out for a direction points every kind of turret along it, however it is set ({worst:E1} rad off at most)");

        // ---- The deck, nobody at its controls ---------------------------------------------------------------
        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 34f);
        float heading = BarTest.Clearest(_game, site, 34f);
        Vector3 ahead = BarTest.Ahead(heading), side = ahead.Cross(Vector3.Up).Normalized();
        Vector3 Ground(Vector3 at) => at with { Y = zone.Grounds.Natural(at.X, at.Z) };
        foreach (int x in Playthrough.ClearPad(zone, site, Deck(cat, "turret-minigun"))) yield return x; // (every deck of the run stands here)
        Vector3 aside = Ground(site + side * 12f) + Vector3.Up * 0.2f;
        _game.Survivor.PlaceOutside(aside.ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        _wild = wild;
        Keep(); // STAGING: only what is put here is near, for the whole run
        foreach (Vessel own in zone.Vessels.Where(o => o.Structure.Claim.Ours).ToList()) zone.Remove(own); // STAGING: and nothing of ours behind a mark, or a turret rightly holds its fire (crystal 6989815455166936025: 48.7 m off, past the Husk)
        Vessel v = Vessel.SpawnBase(zone, TestRows.Ours(Deck(cat, "turret-minigun")), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        Structure s = v.Structure;
        v.Storage.Add("biofuel", 20);
        v.Storage.Add("belt-12mm", 20);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        WeaponDef def = zone.Data.Mounts.OfItem("turret-minigun");
        Creature Put(Species sp, Vector3 at)
        {
            Creature c = wild.Sim.Spawn(sp, wild.PatchLocal(Ground(at)));
            _ours.Add(c.Born);
            return c;
        }
        Creature Husk(Vector3 at) => Put(Husks.Turn(CharacterModel.Corpse(true), 7, DataFiles.LoadWildlife().Husks), at);
        int Fired() => _game.Arms.MountedFired;
        // So far from the turret, as near a way as it can point at a body there and see it: not past its own deck's corner, and no trunk,
        // crystal or rise between.
        Vector3 eyes = v.ToWorld(s.PointOf(Gun, s.Get(Gun), Aiming.Of(s.LookOf(s.Get(Gun))).Value.Pitch.Pivot) * s.Grid.CellSize);
        Vector3 Open(Vector3 way, float off, float from = 0f)
        {
            for (int k = 0; k < 180; k++) // (the whole way round, the nearest to the way asked first)
            {
                Vector3 at = Ground(site + way.Rotated(Vector3.Up, from + Mathf.DegToRad(2f) * (k % 2 == 0 ? k / 2 : -(k + 1) / 2)) * off);
                if (zone.Water != null && zone.Water.LiquidAt(at.X, at.Z, out _)) continue; // (a body in a sea or a lake is under its surface)
                Block gun = v.Structure.Get(Gun);
                Aiming turn = Aiming.Of(v.Structure.LookOf(gun)).Value;
                var (yaw, pitch) = Arcs.Angles(v.Structure, gun, turn, GalHack.Physics.MathX.Unrotate(v.Body.InParentRotation, (at + Vector3.Up - eyes).ToNumerics()));
                if (pitch < turn.Least || pitch > turn.Most || !Arcs.Clear(v.Structure, Gun, yaw, pitch)) continue;
                if (Enumerable.Range(0, 4).All(h => !_game.Arms.Sweep(eyes.ToNumerics(), (at + Vector3.Up * (0.5f + 0.4f * h)).ToNumerics(), v, 0, 1f, out _))) return at;
            }
            throw new InvalidOperationException($"setup: nothing {off:F0} m off is in the turret's sight");
        }

        // What keeps one that should be down up: how far it is, and what its line meets.
        string Why(Creature c)
        {
            c = Now(c);
            if (c.Dead) return "";
            Vector3 mark = _game.Arms.Where(c, out N.Vector3 m) ? m.ToGodot() : wild.WorldOf(c);
            string wet = zone.Water != null && zone.Water.LiquidAt(mark.X, mark.Z, out float top) ? $", in liquid to {top - mark.Y:F1} m over its mark" : "";
            bool met = _game.Arms.Sweep(eyes.ToNumerics(), (mark + (mark - eyes).Normalized()).ToNumerics(), v, 0, 1f, out ShotHit hit);
            return $"; one still up {mark.DistanceTo(eyes):F1} m off{wet}, its line met by {(met ? $"{hit.Kind} at {hit.Distance:F1} m ({(hit.Thing is Node n ? $"{n.GetPath()} in {string.Join(",", n.GetGroups())}" : hit.Thing is Rid rid && zone.Streamer.SolidHit(rid, hit.CellX, out FloraSolid tree) ? $"a plant of kind {tree.Id}" : hit.Thing ?? "the voxel ground")}) {hit.Point.Y - eyes.Y:F1} m up from the gun" : "nothing")}; stopped by {string.Join(", ", v.Structure.Devices().Where(d => v.Structure.TypeOf(d.Item2).Function == "turret").Select(d => v.Turrets.Stops(d.Item1, c, _game.Arms)))}";
        }

        // ---- A grazer --------------------------------------------------------------------------------------
        Species grazer = CreatureShotTest.FaunaOf(_game).Species.Where(p => !p.Flies && p.Rig == RigKind.Legged && !p.Husk).OrderByDescending(p => p.Body.Size).First();
        Creature quiet = Put(grazer, Open(ahead, 20f));
        int was = Fired();
        foreach (int x in _drive.Wait(90)) yield return x;
        quiet = Now(quiet); // (as it is now: see Now)
        Check(v.Turrets.TargetOf(Gun) == null && Fired() == was && s.AimOf(Gun) == (0f, 0f) && !quiet.Dead, $"a {grazer.Name} 20 m ahead in plain sight, minding its own business: the turret doesn't stir");
        wild.SimOf(Now(quiet), out _).Kill(Now(quiet), null);

        // ---- Two Husks behind it: the closer first -----------------------------------------------------------
        Creature near = Husk(Open(-ahead, 18f, 0.15f)), far = Husk(Open(-ahead, 27f, -0.25f));
        var first = (object)null;
        float fastest = 0f, yawWas = s.AimOf(Gun).Value.Yaw, pitchWas = s.AimOf(Gun).Value.Pitch;
        int ticks = 0, firedAt = -1, nearAt = -1;
        was = Fired();
        if (_shots != null) View(v, site + side * 6f + ahead * 5f + Vector3.Up * 4.5f, v.ToWorld(s.PointOf(Gun, s.Get(Gun), N.Vector3.Zero) * s.Grid.CellSize) - ahead * 3f);
        for (; ticks < 60 * 12 && !(Now(near).Dead && Now(far).Dead); ticks++)
        {
            yield return 0;
            first ??= v.Turrets.TargetOf(Gun);
            var (yaw, pitch) = s.AimOf(Gun).Value;
            fastest = MathF.Max(fastest, MathF.Max(MathF.Abs(MathF.IEEERemainder(yaw - yawWas, MathF.Tau)), MathF.Abs(pitch - pitchWas)) * 60f);
            (yawWas, pitchWas) = (yaw, pitch);
            if (firedAt < 0 && Fired() > was) firedAt = ticks;
            if (nearAt < 0 && Now(near).Dead) nearAt = ticks;
            if (_shots != null && (ticks % 20 == 0 && ticks <= 120 || ticks == firedAt)) Shot($"turn-{ticks:000}.png");
        }
        (near, far) = (Now(near), Now(far)); // (as they are now: see Now)
        Check(first == near && near.Dead && far.Dead, $"two Husks behind it, 18 and 27 m off: it takes the closer, down {nearAt / 60f:F1} s on, then the other, {ticks / 60f:F1} s in all, with {Fired() - was} rounds{Why(near)}{Why(far)}");
        Check(firedAt > 0 && fastest <= def.Turn * 1.02f * MathF.PI / 180f && fastest > def.Turn * 0.5f * MathF.PI / 180f,
            $"it turns onto them, never at once: at most {Mathf.RadToDeg(fastest):F0}° a second (its row's {def.Turn:F0}), its first round {firedAt / 60f:F1} s after they came");
        _game.FixedCamera = null;

        // ---- Something in the way ------------------------------------------------------------------------
        Vector3 spot = Open(ahead, 26f);
        Vessel wall = BarTest.Wall(_game, site, heading + ahead.SignedAngleTo(new Vector3(spot.X - site.X, 0f, spot.Z - site.Z), Vector3.Up), 12f, rise: 8f);
        foreach (int x in _drive.Wait(20)) yield return x;
        Creature hidden = Husk(spot);
        was = Fired();
        foreach (int x in _drive.Wait(150)) yield return x;
        if (_shots != null) { View(v, site + side * 8f - ahead * 14f + Vector3.Up * 12f, spot); foreach (int x in _drive.Wait(3)) yield return x; Shot("wall.png"); _game.FixedCamera = null; }
        hidden = Now(hidden); // (as it is now: see Now)
        Check(Fired() == was && !hidden.Dead && v.Turrets.TargetOf(Gun) == null, $"a Husk behind a wall: it can't see it, and doesn't fire ({Fired() - was} rounds, {(hidden.Dead ? "the Husk down" : "the Husk up")}, its target {v.Turrets.TargetOf(Gun)?.ToString() ?? "none"})");
        zone.Remove(wall);
        v.SwitchBlocks(t => t.Function == "turret", false);
        // Stood where its line to the Husk's middle meets them nearest the chest (they stop it from 0.3 m over their feet to the top of their head, 1.95 m): on rough ground a fixed share of the way can put them in a dip, the line over their head.
        if (!_game.Arms.Where(Now(hidden), out N.Vector3 middle)) throw new InvalidOperationException("SET-UP MISS: the Husk behind the wall is gone");
        Vector3 toward = middle.ToGodot() - eyes;
        (Vector3 At, float High) stand = Enumerable.Range(0, 46).Select(k => eyes + toward * (0.95f - 0.01f * k)).Select(on => (At: Ground(on), High: on.Y - Ground(on).Y)).MinBy(p => MathF.Abs(p.High - 1.1f));
        if (MathF.Abs(stand.High - 1.1f) > 0.65f) throw new InvalidOperationException($"SET-UP MISS: nowhere on its line to the Husk does it cross a standing sleeper (nearest {stand.High:F2} m over the ground)");
        _game.Survivor.PlaceOutside(stand.At.ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(s.Get(Gun).Off && Fired() == was, "switched off, the wall gone: it doesn't fire");
        v.SwitchBlocks(t => t.Function == "turret", true);
        foreach (int x in _drive.Wait(150)) yield return x;
        hidden = Now(hidden); // (as it is now: see Now)
        GD.Print($"  (measured: its line {stand.High:F2} m over the sleeper's feet, {stand.At.DistanceTo(eyes):F0} m off; {Fired() - was} rounds)");
        Check(Fired() == was && !hidden.Dead, "on again, a sleeper standing in its line to the Husk: it holds its fire");
        _game.Survivor.PlaceOutside(aside.ToNumerics());
        for (int t = 0; t < 60 * 6 && !Now(hidden).Dead; t++) yield return 0;
        hidden = Now(hidden); // (as it is now: see Now)
        Check(hidden.Dead && Fired() > was, $"the sleeper out of the way: it fires, and the Husk is down ({Fired() - was} rounds)");

        // ---- Its own structure in the way --------------------------------------------------------------------
        spot = Open(ahead, 26f);
        var screen = new List<Int3>();
        const int z = -3; // (the deck's edge on that side)
        for (int x = -3; x <= 3; x++) for (int y = 1; y <= 7; y++) if (!s.Has(new Int3(x, y, z))) screen.Add(new Int3(x, y, z));
        foreach (Int3 c in screen) s.Set(c, Building.Make(s, cat.Type("iron-plated")));
        float sound = s.Blocks().Sum(b => b.block.Hp);
        foreach (int x in _drive.Wait(20)) yield return x;
        Creature past = Husk(spot);
        was = Fired();
        foreach (int x in _drive.Wait(150)) yield return x;
        bool held0 = Fired() == was && !Now(past).Dead && s.Blocks().Sum(b => b.block.Hp) >= sound - 0.01f;
        foreach (Int3 c in screen) s.Clear(c);
        for (int t = 0; t < 60 * 10 && !Now(past).Dead; t++) yield return 0;
        past = Now(past); // (as it is now: see Now)
        Check(held0 && past.Dead, $"a Husk past a wall of its own deck: it holds its fire ({held0}, no block of its own touched), and with the wall gone the Husk is down ({Fired() - was} rounds)");

        // ---- On the run ------------------------------------------------------------------------------------
        // Judged by the time it spends in the turret's sight: one that runs behind a trunk is rightly not shot at, so it is
        // taken away and another let go in the open.
        bool InSight(Creature c) => _game.Arms.Where(c, out N.Vector3 m)
            && !(_game.Arms.Sweep(eyes.ToNumerics(), m, v, 0, 1f, out ShotHit met) && met.Thing != c);
        Creature runner = null;
        int seen = 0, letGo = 0;
        float ran = 0f;
        was = Fired();
        for (; letGo < 5 && seen < 60 * 5 && runner?.Dead != true; letGo++)
        {
            wild.Frozen = true;
            if (runner != null) wild.SimOf(Now(runner), out _).Kill(Now(runner), null); // STAGING: the one out of sight
            runner = Husk(Open(letGo % 2 == 0 ? -ahead : ahead, 30f));
            wild.Frozen = false;
            Vector3 last = wild.WorldOf(runner);
            (seen, ran) = (0, 0f);
            for (int t = 0; t < 60 * 12 && seen < 60 * 5 && !Now(runner).Dead; t++)
            {
                yield return 0;
                if (Now(runner).Dead) break;
                ran += wild.WorldOf(runner).DistanceTo(last);
                last = wild.WorldOf(runner);
                if (InSight(runner)) seen++;
            }
        }
        runner = Now(runner); // (as it is now: see Now)
        Check(runner.Dead, $"a Husk let go 30 m off: down after {ran:F1} m of running, {Fired() - was} rounds; {seen / 60f:F1} s in the turret's sight, the {letGo}. let go{Why(runner)}");
        wild.Frozen = true;
        zone.Remove(v);

        // ---- A burst that would reach its own deck -----------------------------------------------------------
        v = Vessel.SpawnBase(zone, TestRows.Ours(Deck(cat, "turret-rocket")), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        v.Storage.Add("biofuel", 20);
        v.Storage.Add("rocket", 20);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        float burst = zone.Data.Mounts.OfItem("turret-rocket").Blast.Radius;
        Vector3 beyond = Open(ahead, 30f);
        Creature close = Husk(site + ahead * 5f);
        was = Fired();
        foreach (int x in _drive.Wait(150)) yield return x;
        bool held = Fired() == was && !Now(close).Dead;
        wild.SimOf(Now(close), out _).Kill(Now(close), null);
        Creature off = Husk(beyond);
        // It fires in pairs, 10 s apart, each rocket off its aim by up to its spread (owner, 21 Dec: no perfect shot at a person):
        // a magazine's four pairs, and the reload, to bring it down.
        for (int t = 0; t < 60 * 45 && !Now(off).Dead; t++) yield return 0;
        off = Now(off); // (as it is now: see Now)
        Check(held && off.Dead && Fired() - was >= 1 && v.Structure.Blocks().All(b => !b.block.Broken),
            $"a rocket turret ({burst:F0} m burst) holds its fire at a Husk by its own deck, and brings one 30 m off down with its pairs ({Fired() - was} rockets; {(held ? "held" : "not held")}, {v.Structure.Blocks().Count(b => b.block.Broken)} blocks broken{Why(off)})");
        // ---- Left alone for its own wait, nothing to fire at: it is ready for the next (T7.55) ----------------
        WeaponDef pairs = zone.Data.Mounts.OfItem("turret-rocket");
        float alone = MathF.Max(pairs.Pause, pairs.Reload);
        // Its pair finished first: with one of two still to go it owes the pair's own 0.4 s, not the wait between pairs, and that proves nothing.
        for (int more = 0; (Fired() - was) % pairs.Burst != 0; more++)
        {
            if (more == 8) throw new InvalidOperationException($"SET-UP MISS: the rocket turret never finished its pair ({Fired() - was} rockets)");
            int had = Fired();
            Creature rest = Husk(Open(ahead, 30f, Mathf.Pi));
            for (int t = 0; t < 900 && Fired() == had && !Now(rest).Dead; t++) yield return 0;
            wild.SimOf(Now(rest), out _).Kill(Now(rest), null);
            yield return 0;
        }
        for (int t = 0; t < (int)(alone * 60f) + 20; t++) { v.Power.ChargeMJ = v.Power.CapacityMJ; yield return 0; }
        was = Fired();
        Creature next = Husk(Open(ahead, 30f, Mathf.Pi / 2f)); // (off to one side: the first one's rockets left a hole, and its rim hides who stands in it)
        int ready = 0;
        while (ready < 900 && Fired() == was) { ready++; yield return 0; }
        Check(ready <= 120, $"a rocket turret left with nothing to fire at for its own wait, {alone:F1} s, fires by its own aim {ready / 60f:F1} s after the next Husk stands there, its last pair whole{Why(next)}");
        zone.Remove(v);

        // ---- A gunner's hand (F40): a sleeper in the chair takes the turret group, aims it and fires it; standing up hands it back --
        v = Vessel.SpawnBase(zone, TestRows.Ours(Deck(cat, "turret-minigun", chair: true)), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        v.Storage.Add("biofuel", 20);
        v.Storage.Add("belt-12mm", 40);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in Gunning(v, Gun, "a base", Open(side, 22f), Open(-side, 18f), Husk, Fired)) yield return x;
        // The kill is the gunner's: the view on a Husk, the trigger held till it is down.
        Creature mark = Husk(Open(side, 22f)); // (where it was turned to: the grazer still stands 20 m ahead)
        double earned = 0;
        void Earned(double amount, string why) { if (why.EndsWith("brought down")) earned += amount; }
        _game.Local.Progress.Earned += Earned;
        int kills = _game.Stats.Kills;
        var hits = new Dictionary<string, int>();
        void Dealt(GalHack.Arms.HitKind kind, object thing, float amount)
        {
            string k = thing == mark ? $"{kind} on it" : $"{kind} {thing?.GetType().Name}";
            hits[k] = hits.GetValueOrDefault(k) + 1;
        }
        _game.Arms.Dealt += Dealt;
        int ground0 = _game.Arms.GroundHits, blocks0 = _game.Arms.BlockHits;
        was = Fired();
        for (int t = 0; t < 60 * 10 && !Now(mark).Dead; t++)
        {
            Vector3 on = _game.Arms.Where(mark, out N.Vector3 m) ? m.ToGodot() : wild.WorldOf(mark) + Vector3.Up;
            View(v, eyes - (on - eyes).Normalized() * 1.5f, on); // (on the turret's own line: a trunk beside it isn't in the view's middle)
            _game.Controls.Primary = true;
            _game.Controls.PrimaryPressed = t == 0;
            yield return 0;
            if (t == 40) Shot("gunner-kill.png");
        }
        _game.Controls.Primary = false;
        if (!Now(mark).Dead)
        {
            Vector3 on = wild.WorldOf(mark);
            View(v, on + (eyes - on).Normalized() * 8f + side * 6f + Vector3.Up * 4f, on);
            yield return 0;
            yield return 0;
            Shot("gunner-kill-side.png");
        }
        _game.Arms.Dealt -= Dealt;
        mark = Now(mark); // (as it is now: see Now)
        Check(mark.Dead && _game.Stats.Kills > kills && earned > 0,
            $"the gunner's view on a Husk and the trigger held: it is down, the kill the gunner's ({Fired() - was} rounds, kills {_game.Stats.Kills - kills}, {earned:0} XP of its {mark.Species.Stats.Xp}){Why(mark)}{(mark.Dead ? "" : $"; hits: {string.Join(", ", hits.Select(h => $"{h.Value} {h.Key}"))}, {_game.Arms.GroundHits - ground0} on the ground, {_game.Arms.BlockHits - blocks0} on blocks, found by the arms {_game.Arms.Where(mark, out _)}, {mark.Species.CommonName} at {mark.Health:0.##} health")}");
        // Up out of the chair: the group is the AI's again, and its kill no one's.
        _game.Survivor.StandUp();
        _game.FixedCamera = null;
        foreach (int x in _drive.Wait(10)) yield return x;
        Creature after = Husk(Open(-side, 20f));
        earned = 0;
        kills = _game.Stats.Kills;
        for (int t = 0; t < 60 * 10 && !Now(after).Dead; t++) yield return 0;
        _game.Local.Progress.Earned -= Earned;
        after = Now(after); // (as it is now: see Now)
        Check(after.Dead && _game.Stats.Kills == kills && earned == 0 && v.Roles.Gunner == null,
            $"the gunner stood up: the turret's own AI takes a Husk again and brings it down, its kill no one's ({earned:0} XP, the role {(v.Roles.Gunner ?? "free")}){Why(after)}");
        zone.Remove(v);

        // ---- The same on a flown ship: the sleeper's own Skiff with a minigun turret on its roof, in the air ---------------------------
        Structure sk = CoreCraft.Skiff(zone.Data);
        Int3 top = Roof(sk, cat.Type("turret-minigun"));
        Vessel ship = Vessel.Spawn(zone, sk, (Ground(site + ahead * 30f) + Vector3.Up * 2f).ToNumerics(), heading, landed: true);
        ship.Storage.Add("energy-cell", 50);
        ship.Storage.Add("belt-12mm", 40);
        ship.Power.ChargeMJ = ship.Power.CapacityMJ;
        _game.Survivor.PlaceOutside(ship.Body.InParentPosition + N.Vector3.UnitY * 4f);
        bool aboard = _game.Survivor.Sit(ship);
        foreach (int x in _drive.Wait(10)) yield return x;
        _game.Controls.Hold(Key.Space);
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 over = ship.ToWorld(N.Vector3.Zero);
        Check(aboard && !ship.Body.OnFloor && ship.Roles.Pilot == Vessel.Player && ship.Roles.Gunner == Vessel.Player,
            $"one sleeper holds both roles on the {ship.Name}, flying {over.Y - zone.Grounds.Natural(over.X, over.Z):F1} m up (pilot {ship.Roles.Pilot}, gunner {ship.Roles.Gunner})");
        // A way off its side the turret can point (its own hull hides some), well round from where it points now; a Husk the other way.
        Block rt = sk.Get(top);
        Aiming rtAim = Aiming.Of(sk.LookOf(rt)).Value;
        Vector3 rtFrom = ship.ToWorld(sk.PointOf(top, rt, rtAim.Pitch.Pivot) * sk.Grid.CellSize);
        float rtYaw = (sk.AimOf(top) ?? (0f, 0f)).Yaw;
        Vector3 way = Enumerable.Range(0, 36).Select(k => side.Rotated(Vector3.Up, Mathf.DegToRad(10f * k)))
            .FirstOrDefault(w =>
            {
                var (y, p) = Arcs.Angles(sk, rt, rtAim, GalHack.Physics.MathX.Unrotate(ship.Body.InParentRotation, (w * 40f + Vector3.Up * 2f).ToNumerics()));
                return p >= rtAim.Least && p <= rtAim.Most && Arcs.Clear(sk, top, y, p) && MathF.Abs(MathF.IEEERemainder(y - rtYaw, MathF.Tau)) > 0.8f;
            });
        if (way == Vector3.Zero) throw new InvalidOperationException("setup: no way round the Skiff its turret can point");
        foreach (int x in Gunning(ship, top, "a flown ship", rtFrom + way * 40f + Vector3.Up * 2f, Ground(over - way * 16f), Husk, Fired)) yield return x;
        _game.Survivor.StandUp();
        _game.FixedCamera = null;
        zone.Remove(ship);
        _game.Survivor.PlaceOutside(aside.ToNumerics()); // (back where it stood, out of the turret's way)
        foreach (int x in _drive.Wait(20)) yield return x;

        // ---- Inside its own shield bubble: its rounds go out free (F32), and the bubble keeps its points ---------------------------
        v = Vessel.SpawnBase(zone, TestRows.Ours(Deck(cat, "turret-minigun", shield: true)), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        v.Storage.Add("biofuel", 20);
        v.Storage.Add("belt-12mm", 20);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        GalHack.Items.Bridge.ShieldBubble bubble = v.Power.Bubbles[0];
        v.Power.ShieldHp = 0; // STAGING: down while the spot is found, then up and whole at once
        Vector3 clearOf = Open(ahead, MathF.Max(bubble.Full.X, bubble.Full.Z) + 10f);
        v.Power.ShieldHp = v.Power.ShieldMaxHp;
        foreach (int x in _drive.Wait(2)) yield return x;
        double points = bubble.Hp;
        bool outside = !Shields.At(v, bubble).Holds((clearOf + Vector3.Up).ToNumerics());
        Creature beyond2 = Husk(clearOf);
        was = Fired();
        bool downOutside = false;
        for (int t = 0; t < 60 * 10 && !Now(beyond2).Dead; t++)
        {
            downOutside = !Shields.At(v, bubble).Holds((wild.WorldOf(Now(beyond2)) + Vector3.Up).ToNumerics());
            yield return 0;
        }
        beyond2 = Now(beyond2); // (as it is now: see Now)
        Check(outside && beyond2.Dead && downOutside && Fired() > was && v.Power.ShieldUp && Math.Abs(bubble.Hp - points) < 1e-6,
            $"a turret inside its own shield bubble fires out through it at a Husk outside, and the bubble keeps its points ({Fired() - was} rounds; the Husk {(beyond2.Dead ? "down" : "up")}{(downOutside ? " outside the bubble" : " inside it")}; {bubble.Hp:F0} of {points:F0} points{(v.Power.ShieldUp ? "" : ", the bubble down")}{Why(beyond2)})");
        zone.Remove(v);
        if (!Now(beyond2).Dead) wild.SimOf(Now(beyond2), out _).Kill(Now(beyond2), null); // STAGING: none left for the next deck's turrets to take

        // ---- Each gun's rhythm of fire and its inaccuracy (7g) ------------------------------------------------------
        foreach (int x in Rhythm(play)) yield return x;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>A turret set on a structure's roof, as high and as near its middle as it goes on: its cell.</summary>
    static Int3 Roof(Structure s, BlockType turret)
    {
        var (min, max) = s.Bounds();
        foreach (Int3 p in s.Blocks().Where(b => s.IsSolid(b.block)).Select(b => b.pos + Int3.UnitY).Where(p => !s.Has(p))
                     .OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(2 * p.X - min.X - max.X) + Math.Abs(2 * p.Z - min.Z - max.Z)))
            if (Building.Place(s, p, Building.Make(s, turret), Claim.None) == PlaceError.None) return p;
        throw new InvalidOperationException($"setup: no room on the {s.Name}'s roof for a {turret.Name}");
    }

    /// <summary>
    /// A sleeper in <paramref name="v"/>'s chair with its turret group picked on the bar, a Husk near (<paramref name="lure"/>) that its
    /// AI would take: the turret turns onto where the gunner's view is on (<paramref name="aim"/>, ground clear of the Husk) at no more
    /// than its own rate, fires nothing till the trigger and the Husk is left alone; on the trigger it fires there.
    /// </summary>
    IEnumerable<int> Gunning(Vessel v, Int3 gun, string what, Vector3 aim, Vector3 lure, Func<Vector3, Creature> husk, Func<int> fired)
    {
        Structure s = v.Structure;
        if (_game.Survivor.Seated != v)
        {
            _game.Survivor.PlaceOutside(v.Body.InParentPosition + N.Vector3.UnitY * 3f);
            _game.Survivor.Sit(v, Chair);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        string[] keys = v.Bar.Arranged().Select(f => f?.Key).ToArray();
        string group = $"gunner.{s.TypeOf(s.Get(gun)).Id}";
        foreach (int x in _drive.Tap(Key.Key1 + Array.IndexOf(keys, group))) yield return x;
        Check(v.Roles.Gunner == Vessel.Player && v.Bar.Holds(s.TypeOf(s.Get(gun))),
            $"{what}: seated, the sleeper is its gunner, and the turret group's number on the bar takes it ({group} in slot {Array.IndexOf(keys, group) + 1}; held {v.Bar.Holds(s.TypeOf(s.Get(gun)))})");
        Creature near = husk(lure);
        Block b = s.Get(gun);
        Aiming turn = Aiming.Of(s.LookOf(b)).Value;
        WeaponDef def = v.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id);
        Vector3 From() => v.ToWorld(s.PointOf(gun, s.Get(gun), turn.Pitch.Pivot) * s.Grid.CellSize);
        float Off()
        {
            var (yaw, pitch) = Arcs.Angles(s, s.Get(gun), turn, GalHack.Physics.MathX.Unrotate(v.Body.InParentRotation, (aim - From()).ToNumerics()));
            var (y, p) = s.AimOf(gun) ?? (0f, 0f);
            return MathF.Max(MathF.Abs(MathF.IEEERemainder(yaw - y, MathF.Tau)), MathF.Abs(Math.Clamp(pitch, turn.Least, turn.Most) - p));
        }
        int was = fired();
        float fastest = 0f, start = Off();
        var last = s.AimOf(gun) ?? (0f, 0f);
        for (int t = 0; t < 60 * 4; t++)
        {
            View(v, From() - (aim - From()).Normalized() * 1.5f, aim); // (the view's line through the turret's pivot: what it is on is the aim)
            yield return 0;
            var now = s.AimOf(gun) ?? (0f, 0f);
            fastest = MathF.Max(fastest, MathF.Max(MathF.Abs(MathF.IEEERemainder(now.Yaw - last.Yaw, MathF.Tau)), MathF.Abs(now.Pitch - last.Pitch)) * 60f);
            last = now;
        }
        float off = Off();
        var (wy, wp) = Arcs.Angles(s, s.Get(gun), turn, GalHack.Physics.MathX.Unrotate(v.Body.InParentRotation, (aim - From()).ToNumerics()));
        var (ay, ap) = s.AimOf(gun) ?? (0f, 0f);
        string angles = $"wanted {wy:F2}/{wp:F2}, at {ay:F2}/{ap:F2}, clear there {Arcs.Clear(s, gun, wy, Math.Clamp(wp, turn.Least, turn.Most))}";
        near = Now(near); // (as it is now: see Now)
        Check(off < 0.03f && start > 0.3f && fastest <= Mathf.DegToRad(def.Turn) * 1.02f && v.Turrets.TargetOf(gun) == null && fired() == was && !near.Dead,
            $"{what}: the gunner's view on the ground off to one side, a Husk the other way: the turret turns there at its own rate ({start:F2} rad to {off:F3}, at most {Mathf.RadToDeg(fastest):F0} of its {def.Turn:F0} deg/s; {angles}), its AI quiet (its target {(v.Turrets.TargetOf(gun) == null ? "none" : "taken")}), no round without the trigger ({fired() - was}), the Husk {(near.Dead ? "down" : "left alone")}");
        for (int t = 0; t < 60; t++)
        {
            View(v, From() - (aim - From()).Normalized() * 1.5f, aim); // (the view's line through the turret's pivot: what it is on is the aim)
            _game.Controls.Primary = true;
            _game.Controls.PrimaryPressed = t == 0;
            yield return 0;
        }
        _game.Controls.Primary = false;
        near = Now(near); // (as it is now: see Now)
        Check(fired() > was && !near.Dead && Off() < 0.03f, $"{what}: on the trigger it fires where the gunner aims ({fired() - was} rounds), the Husk still left alone");
        v.Zone.Wildlife.SimOf(Now(near), out _).Kill(Now(near), null);
    }

    void View(Vessel v, Vector3 eye, Vector3 at) => _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);

    void Shot(string name)
    {
        if (_shots == null) return;
        string file = System.IO.Path.Combine(_shots, name);
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }
}
