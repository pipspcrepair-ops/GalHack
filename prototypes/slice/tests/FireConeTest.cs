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
/// A turret firing by itself holds its fire while a block of ours stands in its cone of fire (T7.55; owner, 23 Dec: "Just have to make sure
/// our turrets won't auto fire when their cone of fire is over one of our faction blocks"). On a fresh random world, a turret on a mast and a
/// Husk 50 m off held still: a parked craft of ours stands beside its line, before the Husk and behind it, and it holds its fire each time and
/// fires once the craft is gone; a stranger's there holds nothing; ours behind a stranger's wall, or under the ground, holds nothing; ours within a
/// rocket's burst of the Husk does. Then a fight beside a base and a parked craft: Husks let go at the turrets from all round, and no block of ours is hit
/// (<c>--part=fight</c> alone). Printed: how much of the fight the turrets were held, by what stood where, and what it cost.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/FireConeTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class FireConeTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Zone => _game.Zone;
    readonly HashSet<ulong> _ours = new();

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        Harness.Spare(_game, "the subject is the turrets' fire, not the body");
        Vector3 site = Play.FlatSpot(_game.Start, 60f, span: 34f);
        Playthrough.Clearing(Zone, site, 90f);
        if (Arg("part") is null or "line") foreach (int x in Lines(site)) yield return x;
        if (Arg("part") is null or "fight") foreach (int x in Fight(site)) yield return x;
        if (Arg("part") == "measure") foreach (int x in Measure(site)) yield return x;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>STAGING: only what the scene puts near is near.</summary>
    void Keep()
    {
        for (int i = 0; i < Zone.Wildlife.SimCount; i++)
        {
            WildSim sim = Zone.Wildlife.SimAt(i, out _);
            foreach (Creature c in sim.Creatures.ToList()) if (!c.Removed && !_ours.Contains(c.Born)) sim.Remove(c);
        }
    }

    Vector3 Ground(Vector3 at) => at with { Y = Zone.Grounds.Natural(at.X, at.Z) };

    Creature Husk(Vector3 at)
    {
        Creature c = Zone.Wildlife.Sim.Spawn(Husks.Turn(CharacterModel.Corpse(true), 7, DataFiles.LoadWildlife().Husks), Zone.Wildlife.PatchLocal(Ground(at)));
        _ours.Add(c.Born);
        return c;
    }

    Creature Now(Creature c) => Zone.Whose(c.Born) as Creature ?? c;

    /// <summary>A turret on a mast, powered and loaded, on a deck of ours.</summary>
    Vessel Deck(Vector3 site, float heading, string turret)
    {
        Vessel v = Vessel.SpawnBase(Zone, TestRows.Ours(TurretTest.Deck(Zone.Data.Catalogue, turret)), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        v.Storage.Add("biofuel", 20);
        v.Storage.Add(Zone.Data.Mounts.OfItem(turret).Ammo, 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    /// <summary>Iron plates in a box on someone's core, its middle at a point.</summary>
    Vessel Parked(string name, Claim whose, Vector3 mid, float heading, Int3 size)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = name };
        for (int x = 0; x < size.X; x++) for (int y = 0; y < size.Y; y++) for (int z = 0; z < size.Z; z++) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(0, 0, 0), Building.Make(s, cat.CoreType), whose);
        s.DirtyChunks.Clear();
        var half = new Vector3(size.X - 1, size.Y - 1, size.Z - 1) * 0.5f * cat.Grid.CellSize;
        return Vessel.SpawnBase(Zone, s, (mid - half.Rotated(Vector3.Up, heading)).ToNumerics(), heading);
    }

    /// <summary>How a Husk still up does, and how far it has gone.</summary>
    string Fares(Creature c, Vector3 from) => $"{Now(c).Health:F0} health, {Zone.NearestCopy(Zone.Wildlife.WorldOf(Now(c)), from).DistanceTo(from):F1} m from where it stood";

    static float Hp(Vessel v) => v.Structure.Blocks().Sum(b => b.block.Hp);

    IEnumerable<int> Lines(Vector3 site)
    {
        const float Off = 50f;
        float heading = BarTest.Clearest(_game, site, 80f);
        Vector3 ahead = BarTest.Ahead(heading), side = ahead.Cross(Vector3.Up).Normalized();
        _game.Survivor.PlaceOutside((Ground(site - ahead * 14f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Claim theirs = Claim.Of(Faction.Reavers);
        var one = new Int3(1, 3, 1);
        foreach (string turret in new[] { "turret-minigun", "turret-rocket" })
        {
            Vessel v = Deck(site, heading, turret);
            foreach (int x in _drive.Wait(30)) yield return x;
            Structure s = v.Structure;
            Block gun = s.Get(TurretTest.Gun);
            WeaponDef def = Zone.Data.Mounts.OfItem(turret);
            Vector3 eyes = v.ToWorld(s.PointOf(TurretTest.Gun, gun, Aiming.Of(s.LookOf(gun)).Value.Pitch.Pivot) * s.Grid.CellSize);
            Vector3 stand = Ground(site + ahead * Off), mark = stand + Vector3.Up, line = (mark - eyes).Normalized();
            float half = MathF.Tan(Mathf.DegToRad(def.Spread)); // (m off its line, a metre on)
            // A post of ours 1 m wide and 3 m high, its near side this share of the way from the line out to the cone's edge.
            Vector3 Beside(float along, float share) => eyes + line * along + side * (half * along * share + 0.5f);
            Vector3 behind = Ground(stand + ahead * 12f) + Vector3.Up * 1.5f;
            var cases = new List<(string What, bool Holds, Func<List<Vessel>> Put)>();
            void Case(string what, bool holds, params (string Name, Claim Whose, Vector3 At, Int3 Size)[] of) =>
                cases.Add((what, holds, () => of.Select(p => Parked(p.Name, p.Whose, p.At, heading, p.Size)).ToList()));
            if (def.Blast == null)
            {
                Case("a craft of ours beside its line, half way there", true, ("Ours beside", Claim.Sleepers, Beside(Off * 0.5f, 0.4f), one));
                Case("a craft of ours beside the Husk, in the cone", true, ("Ours at it", Claim.Sleepers, Beside(Off, 0.3f), one));
                Case("a stranger's beside its line", false, ("Theirs beside", theirs, Beside(Off * 0.5f, 0.4f), one));
                Case("a craft of ours well out of the cone", false, ("Ours clear", Claim.Sleepers, Beside(Off * 0.5f, 3f), one));
                Case("a craft of ours behind the Husk", true, ("Ours behind", Claim.Sleepers, behind, new Int3(3, 3, 3)));
                Case("a craft of ours behind the Husk, all of it past a stranger's wall", false, ("Ours behind", Claim.Sleepers, behind, new Int3(3, 3, 3)),
                    ("Their wall", theirs, Ground(stand + ahead * 6f) + Vector3.Up * 2f, new Int3(25, 9, 1)));
                Case("a base of ours under the ground by the Husk", false, ("Ours under", Claim.Sleepers, Ground(stand + ahead * 6f) + Vector3.Down * 7f, new Int3(5, 3, 5)));
            }
            else Case("a craft of ours out of the cone, but within its burst of the Husk", true,
                ("Ours in the burst", Claim.Sleepers, stand + Vector3.Up * 1.5f + side * (half * Off + def.Blast.Radius * 0.5f + 0.5f), one));
            foreach (var (what, holds, put) in cases)
            {
                Keep();
                List<Vessel> there = put();
                float whole = there.Sum(Hp);
                foreach (int x in _drive.Wait(20)) yield return x;
                Creature c = Husk(stand);
                int was = _game.Arms.MountedFired;
                var held = (v.Turrets.HeldBefore, v.Turrets.HeldBehind, v.Turrets.HeldUnknown, v.Turrets.Ready);
                int t = 0;
                for (; t < 60 * 6 && !Now(c).Dead; t++) { Keep(); yield return 0; if (holds && t >= 60 * 4) break; }
                int fired = _game.Arms.MountedFired - was;
                int kept = v.Turrets.HeldBefore + v.Turrets.HeldBehind + v.Turrets.HeldUnknown - held.HeldBefore - held.HeldBehind - held.HeldUnknown;
                if (!holds) // (what the shots do to the Husk is the guns' own tests': it walks, and spread does the rest)
                    Check(fired > 0 && kept <= 0.1f * (v.Turrets.Ready - held.Ready), $"a {turret} fires past {what} ({fired} rounds, the Husk {(Now(c).Dead ? $"down in {t / 60f:F1} s" : $"still up, {Fares(c, stand)}")}{Why(v, there, held)})");
                else
                {
                    bool up = !Now(c).Dead;
                    float left = there.Sum(Hp);
                    foreach (Vessel o in there) Zone.Remove(o);
                    there.Clear();
                    for (t = 0; t < 60 * 20 && !Now(c).Dead; t++) // (a rocket's reload is seconds long)
                    { Keep(); yield return 0; }
                    int after = _game.Arms.MountedFired - was - fired;
                    Check(fired == 0 && up && left >= whole - 0.01f && after > 0,
                        $"a {turret} holds its fire for {what} ({fired} rounds in 4 s, {whole - left:F0} hit points off it), and fires once it is gone ({after} rounds, the Husk {(Now(c).Dead ? $"down {t / 60f:F1} s on" : $"still up, {Fares(c, stand)}")})");
                }
                foreach (Vessel o in there) Zone.Remove(o);
                if (!Now(c).Dead) Zone.Wildlife.SimOf(Now(c), out _).Kill(Now(c), null);
                foreach (int x in _drive.Wait(5)) yield return x;
            }
            Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
    }

    /// <summary>What a turret was held for since a case began.</summary>
    static string Why(Vessel v, List<Vessel> there, (int Before, int Behind, int Unknown, int Ready) was) => $"; held for ours {v.Turrets.HeldBefore - was.Before} ticks before or beside, {v.Turrets.HeldBehind - was.Behind} behind, {v.Turrets.HeldUnknown - was.Unknown} not yet known, of {v.Turrets.Ready - was.Ready}; {string.Join(", ", there.Select(o => $"{o.Name} {Hp(o):F0} hit points left"))}";

    /// <summary>
    /// A fight beside a base: a flat-roofed base of ours and a craft parked by it, turrets on masts round them, and Husks let go from all round, a
    /// new one as each falls. Not one block of ours is hit by a turret's own aim.
    /// </summary>
    IEnumerable<int> Fight(Vector3 site)
    {
        Vector3 At(float x, float z) => Ground(site + new Vector3(x, 0f, z));
        var ours = new List<Vessel>
        {
            Parked("Base", Claim.Sleepers, At(0f, 0f) + Vector3.Up * 2.5f, 0f, new Int3(17, 5, 13)),
            Parked("Parked craft", Claim.Sleepers, At(22f, 4f) + Vector3.Up * 1.5f, 0.4f, new Int3(5, 3, 9)),
        };
        // Turrets standing low behind walls of ours on every side: their lines pass just over them.
        if (int.TryParse(Arg("walls"), out int tall))
            foreach (var (x, z, size) in new[] { (0f, -30f, new Int3(61, tall, 1)), (0f, 32f, new Int3(61, tall, 1)), (-31f, 1f, new Int3(1, tall, 61)), (31f, 1f, new Int3(1, tall, 61)) })
                ours.Add(Parked("Wall", Claim.Sleepers, At(x, z) + Vector3.Up * (tall * 0.5f), 0f, size));
        var decks = new List<Vessel>();
        foreach (var (x, z, turret) in new[] { (-20f, -14f, "turret-minigun"), (20f, -16f, "turret-flak"), (-18f, 18f, "turret-pd"), (14f, 22f, "turret-rocket") })
        {
            Vessel d = Deck(At(x, z), 0f, turret);
            decks.Add(d);
            ours.Add(d);
        }
        foreach (Vessel d in decks) // (how far each gun looks over the walls round it)
            GD.Print($"  ({d.Structure.TypeOf(d.Structure.Get(TurretTest.Gun)).Id}: its gun {string.Join(", ", ours.Where(o => o.Structure.Name == "Wall").Select(o => $"{d.ToWorld(TurretTest.Gun.ToVector3() + N.Vector3.UnitY * 0.7f).Y - o.ToWorld(new N.Vector3(0f, tall - 0.5f, 0f)).Y:F1}"))} m over the walls' tops)");
        _game.Survivor.PlaceOutside((At(0f, 10f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        var whole = ours.ToDictionary(o => o, Hp);
        Zone.Wildlife.Frozen = false;
        var husks = new List<Creature>();
        int put = 0, fired = _game.Arms.MountedFired, lines = 0;
        var ms = new List<double>();
        const int Seconds = 60;
        for (int t = 0; t < Seconds * 60; t++)
        {
            Keep();
            husks.RemoveAll(h => Now(h).Dead || Now(h).Removed);
            if (husks.Count < 8 && t % 20 == 0)
            {
                float round = (float)Rolled.NextDouble() * MathF.Tau, off = 45f + 25f * (float)Rolled.NextDouble();
                husks.Add(Husk(site + new Vector3(MathF.Cos(round), 0f, MathF.Sin(round)) * off));
                put++;
            }
            foreach (Vessel d in decks) d.Power.ChargeMJ = d.Power.CapacityMJ;
            yield return 0;
            ms.Add(decks.Sum(d => d.Turrets.Cone.Ms));
        }
        Zone.Wildlife.Frozen = true;
        fired = _game.Arms.MountedFired - fired;
        foreach (Vessel d in decks)
            GD.Print($"  ({d.Structure.TypeOf(d.Structure.Get(TurretTest.Gun)).Id}: on a target, its line clear, {d.Turrets.Ready} ticks of {Seconds * 60}; held for ours beside or before {d.Turrets.HeldBefore}, behind {d.Turrets.HeldBehind}, not yet known {d.Turrets.HeldUnknown}; {d.Turrets.Cone.Looked} lines and {d.Turrets.Cone.Listed} lists)");
        int ready = decks.Sum(d => d.Turrets.Ready), before = decks.Sum(d => d.Turrets.HeldBefore), behind = decks.Sum(d => d.Turrets.HeldBehind), wait = decks.Sum(d => d.Turrets.HeldUnknown);
        ms.Sort();
        GD.Print($"  (all {decks.Count}: held {100.0 * (before + behind + wait) / Math.Max(1, ready):F0}% of the time they would have fired: {100.0 * before / Math.Max(1, ready):F0}% for ours beside or before the target, {100.0 * behind / Math.Max(1, ready):F0}% for ours behind it, {100.0 * wait / Math.Max(1, ready):F0}% not yet known)");
        GD.Print($"  (what it cost them all together, a tick: {ms[ms.Count / 2]:F4} ms the middle, {ms[(int)(ms.Count * 0.99)]:F4} the 99th of 100, {ms[^1]:F3} the worst)");
        var hurt = ours.Select(o => (o.Name, Lost: whole[o] - Hp(o))).Where(o => o.Lost > 0.01f).ToList();
        // (A Husk's own claws harm no block: whatever is off ours is a turret's.)
        Check(fired > 50 && hurt.Count == 0, $"a minute's fight round a base of ours: {fired} rounds at {put} Husks, and not one block of ours hit by a turret's own aim ({(hurt.Count == 0 ? "none" : string.Join(", ", hurt.Select(h => $"{h.Name} {h.Lost:F0} hit points")))})");
        foreach (Vessel o in ours) Zone.Remove(o);
        Keep();
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
