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
/// wild let go, it hits a Husk on the run.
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
    static readonly Int3 Gun = new(0, 3, 0);

    static Structure Deck(Catalogue cat, string turret, bool shield = false)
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
        Vector3 aside = Ground(site + side * 12f) + Vector3.Up * 0.2f;
        _game.Survivor.PlaceOutside(aside.ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        for (int i = 0; i < wild.SimCount; i++)
            foreach (Creature c in wild.SimAt(i, out _).Creatures.ToList()) wild.SimAt(i, out _).Kill(c, null); // STAGING: only what is put here is near
        Vessel v = Vessel.SpawnBase(zone, TestRows.Ours(Deck(cat, "turret-minigun")), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        Structure s = v.Structure;
        v.Storage.Add("biofuel", 20);
        v.Storage.Add("belt-12mm", 20);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        WeaponDef def = zone.Data.Mounts.OfItem("turret-minigun");
        Creature Put(Species sp, Vector3 at) => wild.Sim.Spawn(sp, wild.PatchLocal(Ground(at)));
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
                Block gun = v.Structure.Get(Gun);
                Aiming turn = Aiming.Of(v.Structure.LookOf(gun)).Value;
                var (yaw, pitch) = Arcs.Angles(v.Structure, gun, turn, GalHack.Physics.MathX.Unrotate(v.Body.Rotation, (at + Vector3.Up - eyes).ToNumerics()));
                if (pitch < turn.Least || pitch > turn.Most || !Arcs.Clear(v.Structure, Gun, yaw, pitch)) continue;
                if (Enumerable.Range(0, 4).All(h => !_game.Arms.Sweep(eyes.ToNumerics(), (at + Vector3.Up * (0.5f + 0.4f * h)).ToNumerics(), v, 0, 1f, out _))) return at;
            }
            throw new InvalidOperationException($"setup: nothing {off:F0} m off is in the turret's sight");
        }

        // What keeps one that should be down up: how far it is, and what its line meets.
        string Why(Creature c)
        {
            if (c.Dead) return "";
            Vector3 mark = _game.Arms.Where(c, out N.Vector3 m) ? m.ToGodot() : wild.WorldOf(c);
            bool met = _game.Arms.Sweep(eyes.ToNumerics(), (mark + (mark - eyes).Normalized()).ToNumerics(), v, 0, 1f, out ShotHit hit);
            return $"; one still up {mark.DistanceTo(eyes):F1} m off, its line met by {(met ? $"{hit.Kind} at {hit.Distance:F1} m ({(hit.Thing is Node n ? $"{n.GetPath()} in {string.Join(",", n.GetGroups())}" : hit.Thing is Rid rid && zone.Streamer.SolidHit(rid, hit.CellX, out FloraSolid tree) ? $"a plant of kind {tree.Id}" : hit.Thing ?? "the voxel ground")}) {hit.Point.Y - eyes.Y:F1} m up from the gun" : "nothing")}";
        }

        // ---- A grazer --------------------------------------------------------------------------------------
        Species grazer = CreatureShotTest.FaunaOf(_game).Species.Where(p => !p.Flies && p.Rig == RigKind.Legged && !p.Husk).OrderByDescending(p => p.Body.Size).First();
        Creature quiet = Put(grazer, Open(ahead, 20f));
        int was = Fired();
        foreach (int x in _drive.Wait(90)) yield return x;
        Check(v.Turrets.TargetOf(Gun) == null && Fired() == was && s.AimOf(Gun) == (0f, 0f) && !quiet.Dead, $"a {grazer.Name} 20 m ahead in plain sight, minding its own business: the turret doesn't stir");
        wild.Sim.Kill(quiet, null);

        // ---- Two Husks behind it: the closer first -----------------------------------------------------------
        Creature near = Husk(Open(-ahead, 18f, 0.15f)), far = Husk(Open(-ahead, 27f, -0.25f));
        var first = (object)null;
        float fastest = 0f, yawWas = s.AimOf(Gun).Value.Yaw, pitchWas = s.AimOf(Gun).Value.Pitch;
        int ticks = 0, firedAt = -1, nearAt = -1;
        was = Fired();
        if (_shots != null) View(v, site + side * 6f + ahead * 5f + Vector3.Up * 4.5f, v.ToWorld(s.PointOf(Gun, s.Get(Gun), N.Vector3.Zero) * s.Grid.CellSize) - ahead * 3f);
        for (; ticks < 60 * 12 && !(near.Dead && far.Dead); ticks++)
        {
            yield return 0;
            first ??= v.Turrets.TargetOf(Gun);
            var (yaw, pitch) = s.AimOf(Gun).Value;
            fastest = MathF.Max(fastest, MathF.Max(MathF.Abs(MathF.IEEERemainder(yaw - yawWas, MathF.Tau)), MathF.Abs(pitch - pitchWas)) * 60f);
            (yawWas, pitchWas) = (yaw, pitch);
            if (firedAt < 0 && Fired() > was) firedAt = ticks;
            if (nearAt < 0 && near.Dead) nearAt = ticks;
            if (_shots != null && (ticks % 20 == 0 && ticks <= 120 || ticks == firedAt)) Shot($"turn-{ticks:000}.png");
        }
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
        Check(Fired() == was && !hidden.Dead && v.Turrets.TargetOf(Gun) == null, $"a Husk behind a wall: it can't see it, and doesn't fire ({Fired() - was} rounds, {(hidden.Dead ? "the Husk down" : "the Husk up")}, its target {v.Turrets.TargetOf(Gun)?.ToString() ?? "none"})");
        zone.Remove(wall);
        Vector3 toward = wild.WorldOf(hidden) + Vector3.Up * 0.9f - eyes;
        v.SwitchBlocks(t => t.Function == "turret", false);
        _game.Survivor.PlaceOutside(Ground(eyes + toward * 0.9f).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(s.Get(Gun).Off && Fired() == was, "switched off, the wall gone: it doesn't fire");
        v.SwitchBlocks(t => t.Function == "turret", true);
        foreach (int x in _drive.Wait(150)) yield return x;
        Check(Fired() == was && !hidden.Dead, "on again, a sleeper standing in its line to the Husk: it holds its fire");
        _game.Survivor.PlaceOutside(aside.ToNumerics());
        for (int t = 0; t < 60 * 6 && !hidden.Dead; t++) yield return 0;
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
        bool held0 = Fired() == was && !past.Dead && s.Blocks().Sum(b => b.block.Hp) >= sound - 0.01f;
        foreach (Int3 c in screen) s.Clear(c);
        for (int t = 0; t < 60 * 10 && !past.Dead; t++) yield return 0;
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
            if (runner != null) wild.SimAt(0, out _).Kill(runner, null); // STAGING: the one out of sight
            runner = Husk(Open(letGo % 2 == 0 ? -ahead : ahead, 30f));
            wild.Frozen = false;
            Vector3 last = wild.WorldOf(runner);
            (seen, ran) = (0, 0f);
            for (int t = 0; t < 60 * 12 && seen < 60 * 5 && !runner.Dead; t++)
            {
                yield return 0;
                if (runner.Dead) break;
                ran += wild.WorldOf(runner).DistanceTo(last);
                last = wild.WorldOf(runner);
                if (InSight(runner)) seen++;
            }
        }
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
        bool held = Fired() == was && !close.Dead;
        wild.Sim.Kill(close, null);
        Creature off = Husk(beyond);
        for (int t = 0; t < 60 * 10 && !off.Dead; t++) yield return 0;
        Check(held && off.Dead && Fired() - was == 1 && v.Structure.Blocks().All(b => !b.block.Broken),
            $"a rocket turret ({burst:F0} m burst) holds its fire at a Husk by its own deck, and takes one 30 m off with its first ({Fired() - was} rockets; {(held ? "held" : "not held")}, {v.Structure.Blocks().Count(b => b.block.Broken)} blocks broken{Why(off)})");
        zone.Remove(v);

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
        for (int t = 0; t < 60 * 10 && !beyond2.Dead; t++)
        {
            downOutside = !Shields.At(v, bubble).Holds((wild.WorldOf(beyond2) + Vector3.Up).ToNumerics());
            yield return 0;
        }
        Check(outside && beyond2.Dead && downOutside && Fired() > was && v.Power.ShieldUp && Math.Abs(bubble.Hp - points) < 1e-6,
            $"a turret inside its own shield bubble fires out through it at a Husk outside, and the bubble keeps its points ({Fired() - was} rounds; the Husk {(beyond2.Dead ? "down" : "up")}{(downOutside ? " outside the bubble" : " inside it")}; {bubble.Hp:F0} of {points:F0} points{(v.Power.ShieldUp ? "" : ", the bubble down")}{Why(beyond2)})");
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    void View(Vessel v, Vector3 eye, Vector3 at) => _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);

    void Shot(string name)
    {
        if (_shots == null) return;
        string file = System.IO.Path.Combine(_shots, name);
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }
}
