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
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>STAGING: only what the scene puts near is near.</summary>
    void Keep() => Harness.Alone(Zone, _ours);

    Vector3 Ground(Vector3 at) => at with { Y = Zone.Grounds.Natural(at.X, at.Z) };

    /// <summary>
    /// STAGING: till the wildlife's patch is laid round where the sleeper was put: a creature spawned in the one they came from ends at its edge,
    /// a kilometre off (barren 1364743332095373261).
    /// </summary>
    IEnumerable<int> Arrived()
    {
        for (int t = 0; t < 60 * 30 && !Zone.Wildlife.Settled; t++) yield return 0;
        if (!Zone.Wildlife.Settled) throw new InvalidOperationException("SET-UP MISS: no wildlife patch round the sleeper in 30 s");
    }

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

    /// <summary>
    /// Plates in a box on someone's core, its middle at a point: iron for ours, combat for a stranger's (a minigun's misses wore a way through 5 m of
    /// iron, meadow 4077928326774952579, and the craft of ours behind it was rightly in its line from then on).
    /// </summary>
    Vessel Parked(string name, Claim whose, Vector3 mid, float heading, Int3 size)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = name };
        for (int x = 0; x < size.X; x++) for (int y = 0; y < size.Y; y++) for (int z = 0; z < size.Z; z++) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type(whose.Ours ? "iron-plated" : "combat-plated")));
        s.SetCore(new Int3(0, 0, 0), Building.Make(s, cat.CoreType), whose);
        s.DirtyChunks.Clear();
        var half = new Vector3(size.X - 1, size.Y - 1, size.Z - 1) * 0.5f * cat.Grid.CellSize;
        return Vessel.SpawnBase(Zone, s, (mid - half.Rotated(Vector3.Up, heading)).ToNumerics(), heading);
    }

    static float Hp(Vessel v) => v.Structure.Blocks().Sum(b => b.block.Hp);

    /// <summary>
    /// STAGING: is nothing of ours that the world put here (the start bunker) in the cone of either turret firing this way from the site, its burst
    /// counted? One that is holds its fire, as it should (rainforest 828846359111937899: the bunker 68 m off, behind the Husk).
    /// </summary>
    bool Bare(Vector3 site, Vector3 way, Vessel but = null)
    {
        Vector3 from = Ground(site) + Vector3.Up * 3.5f;
        way = way.Normalized();
        foreach (Vessel o in Zone.Vessels)
        {
            if (o == but || !o.Structure.Claim.Ours || o.Structure.Count == 0) continue;
            var (low, high) = o.Structure.Bounds();
            float cell = o.Structure.Grid.CellSize, ball = (high.ToVector3() - low.ToVector3() + N.Vector3.One).Length() * 0.5f * cell;
            Vector3 to = Zone.NearestCopy(o.ToWorld((low.ToVector3() + high.ToVector3()) * 0.5f * cell), from) - from;
            float along = to.Dot(way), aside = (to - way * along).Length();
            foreach (string turret in new[] { "turret-minigun", "turret-rocket" })
            {
                WeaponDef def = Zone.Data.Mounts.OfItem(turret);
                float reach = def.Speed * def.Life, wide = (def.Blast?.Radius ?? 0f) + ball + 3f; // (a few metres over: the Husk moves, and the turret leads it)
                if (along > -wide && along < reach + wide && aside < MathF.Tan(Mathf.DegToRad(def.Spread + 1f)) * Math.Clamp(along + ball, 0f, reach) + wide) return false;
            }
        }
        return true;
    }

    /// <summary>How far off the Husk stands, how far past it the craft behind it does, and how far past it and how deep the buried base's middle is, m.</summary>
    const float Off = 50f, Past = 12f, By = 6f, Deep = 7f;

    /// <summary>
    /// STAGING: does the ground past the Husk lie as the cases say, going this way? The line to the Husk runs on over open ground into the craft behind it, and
    /// ground covers the whole buried base, two metres of it at the least. Where a cliff stood up behind the Husk the craft was on top of it,
    /// out of the line, and the base stuck out of its face: firing past the one and holding for the other was right (glacier 1695110640809077088).
    /// </summary>
    bool Lies(Vector3 site, Vector3 way)
    {
        Vector3 from = Ground(site) + Vector3.Up * 3.5f, mark = Ground(site + way * Off) + Vector3.Up, side = way.Cross(Vector3.Up).Normalized();
        float Line(float d) => from.Y + (mark.Y - from.Y) * d / Off;
        float Land(float d, float aside = 0f) => Ground(site + way * d + side * aside).Y;
        for (float d = Off; d < Off + Past; d += 0.5f) if (Line(d) < Land(d) + 0.3f) return false;
        if (Line(Off + Past) - Land(Off + Past) is < 0.4f or > 2.4f) return false; // (the craft is 3 m high)
        float top = Land(Off + By) - Deep + 1.5f;
        for (float d = -3f; d <= 3f; d += 0.5f) for (float a = -3f; a <= 3f; a += 0.5f) if (Land(Off + By + d, a) < top + 2f) return false;
        return true;
    }

    IEnumerable<int> Lines(Vector3 site)
    {
        float heading = 0f, clears = 0f;
        for (int k = 0; k < 10; k++)
        {
            if (k > 0) site = Play.FlatSpot(_game.Start, 60f + 35f * k, k * 1.3f, span: 34f);
            (heading, clears) = BarTest.Sighted(_game, site, Off, way => Bare(site, way) && Lies(site, way));
            if (clears >= 0.4f) { if (k > 0) Playthrough.Clearing(Zone, site, 90f); break; }
        }
        if (clears < 0.4f) throw new InvalidOperationException($"SET-UP MISS: at none of ten sites does a line clear the ground to a Husk {Off} m off and on into a craft behind it, over ground that covers a base, with nothing else of ours past it");
        Vector3 ahead = BarTest.Ahead(heading), side = ahead.Cross(Vector3.Up).Normalized();
        _game.Survivor.PlaceOutside((Ground(site - ahead * 14f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in Arrived()) yield return x;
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
            Vector3 behind = Ground(stand + ahead * Past) + Vector3.Up * 1.5f;
            var cases = new List<(string What, bool Holds, Func<List<Vessel>> Put)>();
            void Case(string what, bool holds, params (string Name, Claim Whose, Vector3 At, Int3 Size)[] of) =>
                cases.Add((what, holds, () => of.Select(p => Parked(p.Name, p.Whose, p.At, heading, p.Size)).ToList()));
            if (def.Blast == null)
            {
                Case("a craft of ours beside its line, half way there", true, ("Ours beside", Claim.Sleepers, Beside(Off * 0.5f, 0.4f), one));
                Case("a craft of ours beside the Husk, in the cone", true, ("Ours at it", Claim.Sleepers, Beside(Off, 0.3f), one));
                // (near the cone's edge: the turret aims at the Husk where it comes to stand, a step off its mark on a slope, and a post in that line does stop it: canyon 6127262682777683973)
                Case("a stranger's beside its line", false, ("Theirs beside", theirs, Beside(Off * 0.5f, 0.75f), one));
                Case("a craft of ours well out of the cone", false, ("Ours clear", Claim.Sleepers, Beside(Off * 0.5f, 3f), one));
                Case("a craft of ours behind the Husk", true, ("Ours behind", Claim.Sleepers, behind, new Int3(3, 3, 3)));
                Case("a craft of ours behind the Husk, all of it past a stranger's wall 5 m thick", false, ("Ours behind", Claim.Sleepers, behind, new Int3(3, 3, 3)),
                    ("Their wall", theirs, Ground(stand + ahead * 6f) + Vector3.Up * 2f, new Int3(25, 9, 5)));
                Case("a base of ours under the ground by the Husk", false, ("Ours under", Claim.Sleepers, Ground(stand + ahead * By) + Vector3.Down * Deep, new Int3(5, 3, 5)));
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
                int t = 0, shown = 0;
                for (; t < 60 * 6 && !Now(c).Dead; t++)
                {
                    Keep();
                    yield return 0;
                    if (Shows(v)) shown++;
                    if (holds && t >= 60 * 4) break;
                }
                int fired = _game.Arms.MountedFired - was;
                if (!Now(c).Dead && _game.Arms.Where(Now(c), out N.Vector3 aimed)) GD.Print($"  (the Husk stands {(aimed.ToGodot() - eyes).Dot(side):F2} m aside of the line to its mark, {(aimed.ToGodot() - mark).Y:F2} m over it; the cone is {half * Off:F2} m wide there)");
                if (!holds)
                {
                    Check(shown == 0, $"a {turret} shows no held fire past {what} ({shown} ticks shown)");
                    Check(fired > 0 && Now(c).Dead, $"a {turret} fires past {what} ({fired} rounds, the Husk {(Now(c).Dead ? $"down in {t / 60f:F1} s" : "still up")}{Why(v, there, c)})");
                }
                else
                {
                    bool up = !Now(c).Dead;
                    float left = there.Sum(Hp);
                    foreach (Vessel o in there) Zone.Remove(o);
                    there.Clear();
                    bool still = Shows(v), stays = false;
                    for (t = 0; t < 60 * 10 && !Now(c).Dead; t++) { Keep(); yield return 0; stays = Shows(v); }
                    Check(shown > 60 && still && !stays, $"a {turret} shows on its head and in its slot that it holds its fire for {what}, and not once it is gone ({shown / 60f:F1} s of 4 shown{(still ? "" : ", not at the end")}{(stays ? ", still shown after" : "")})");
                    int after = _game.Arms.MountedFired - was - fired;
                    Check(fired == 0 && up && left >= whole - 0.01f && after > 0 && (Now(c).Dead || def.Blast != null), // (a burst throws the Husk, often out of its sight: that it fires is enough)
                        $"a {turret} holds its fire for {what} ({fired} rounds in 4 s, {whole - left:F0} hit points off it), and fires once it is gone ({after} rounds, the Husk {(Now(c).Dead ? $"down {t / 60f:F1} s on" : "still up")})");
                }
                foreach (Vessel o in there) Zone.Remove(o);
                if (!Now(c).Dead) Zone.Wildlife.SimOf(Now(c), out _).Kill(Now(c), null);
                foreach (int x in _drive.Wait(5)) yield return x;
            }
            IEnumerable<int> TwoHusks()
            {
                // Two Husks: the nearer one past a craft of ours, the other off to a side, in plain sight.
                Vector3? open = null;
                float clearest = 0.4f; // (over the ground, of every such line the clearest: the Husk walks, and one a step behind a rise leaves only the other to hold for)
                foreach (int deg in Enumerable.Range(7, 24).SelectMany(k => new[] { k * 5, k * -5 }))
                {
                    Vector3 there = Ground(site + ahead.Rotated(Vector3.Up, Mathf.DegToRad(deg)) * (Off + 8f)), to = there + Vector3.Up - eyes;
                    float over = Enumerable.Range(1, 57).Min(i => (eyes + to * (i / 58f)).Y - Ground(eyes + to * (i / 58f)).Y);
                    if (over > clearest && Bare(site, to, v)) (open, clearest) = (there, over);
                }
                if (open is not Vector3 clear) throw new InvalidOperationException("SET-UP MISS: no line over the ground to a second Husk, with nothing of ours past it");
                Keep();
                Vessel post = Parked("Ours beside", Claim.Sleepers, Beside(Off * 0.5f, 0.4f), heading, one);
                float whole = Hp(post);
                foreach (int x in _drive.Wait(20)) yield return x;
                Creature near = Husk(stand), other = Husk(clear);
                int was = _game.Arms.MountedFired, shown = 0, t = 0;
                for (; t < 60 * 10 && !Now(other).Dead; t++) { Keep(); yield return 0; if (Shows(v) && !Now(other).Dead && shown++ == 0) GD.Print($"  (held at {t / 60f:F1} s with the other Husk{Line(v, Now(other))})"); }
                int fired = _game.Arms.MountedFired - was;
                bool down = Now(other).Dead;
                Check(down && fired > 0 && shown == 0, $"a {turret} whose nearest Husk is past a craft of ours fires on another it can see, and shows no held fire ({fired} rounds, {(down ? $"down in {t / 60f:F1} s" : "still up")}, {shown} ticks shown)");
                was = _game.Arms.MountedFired;
                for (int i = 0; i < 90; i++) { Keep(); yield return 0; }
                Check(Shows(v) && !Now(near).Dead && Hp(post) >= whole - 0.01f, $"a {turret} left with only the Husk past a craft of ours holds its fire, and shows it ({_game.Arms.MountedFired - was} rounds since, {whole - Hp(post):F0} hit points off it)");
                Zone.Remove(post);
                foreach (Creature c in new[] { near, other }) if (!Now(c).Dead) Zone.Wildlife.SimOf(Now(c), out _).Kill(Now(c), null);
                foreach (int x in _drive.Wait(5)) yield return x;
            }
            if (def.Blast == null) foreach (int x in TwoHusks()) yield return x; // (a gun without a burst: the minigun, on every world)
            Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
    }

    /// <summary>Its turret's stripe is amber, and its slot in the pilot's bar says it holds.</summary>
    static bool Shows(Vessel v) => v.View.Holds(TurretTest.Gun) && v.Bar.Functions.Any(f => v.Bar.Holding(f));

    string Why(Vessel v, List<Vessel> there, Creature c) => $"{(Now(c).Dead ? "" : Line(v, Now(c)))}; its last rounds met {_game.Arms.Recent()}; held for ours {v.Turrets.HeldBefore} ticks before or beside, {v.Turrets.HeldBehind} behind, of {v.Turrets.Ready}; {string.Join(", ", there.Select(o => $"{o.Name} {Hp(o):F0} hit points left"))}";

    /// <summary>What keeps one that should be down up: what the turret is on, and what a line from it to the Husk meets first.</summary>
    string Line(Vessel v, Creature c)
    {
        Structure s = v.Structure;
        Block gun = s.Get(TurretTest.Gun);
        Vector3 eyes = v.ToWorld(s.PointOf(TurretTest.Gun, gun, Aiming.Of(s.LookOf(gun)).Value.Pitch.Pivot) * s.Grid.CellSize);
        Vector3 mark = _game.Arms.Where(c, out N.Vector3 m) ? m.ToGodot() : Zone.Wildlife.WorldOf(c), on = (mark - eyes).Normalized();
        bool met = _game.Arms.Sweep(eyes.ToNumerics(), (mark + on).ToNumerics(), v.Bar.MountOf(TurretTest.Gun), 0, 0f, out ShotHit hit);
        return $"; the Husk {mark.DistanceTo(eyes):F1} m off, {(Zone.Wildlife.WorldOf(c) - Ground(Zone.Wildlife.WorldOf(c))).Y:F1} m over the ground, hostile {Turrets.Hostile(c)}, "
            + $"its line met by {(met ? $"{hit.Kind} at {hit.Distance:F1} m ({(hit.Thing == c ? "the Husk" : hit.Thing)})" : "nothing")}; the turret on {v.Turrets.TargetOf(TurretTest.Gun) ?? "no one"}, strays {v.Turrets.Strays(TurretTest.Gun)}, {v.Turrets.HeldUnknown} ticks not known, stopped by: {v.Turrets.Stops(TurretTest.Gun, c, _game.Arms)}";
    }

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
        var decks = new List<Vessel>();
        foreach (var (x, z, turret) in new[] { (-20f, -14f, "turret-minigun"), (20f, -16f, "turret-flak"), (-18f, 18f, "turret-pd"), (14f, 22f, "turret-rocket") })
        {
            Vessel d = Deck(At(x, z), 0f, turret);
            decks.Add(d);
            ours.Add(d);
        }
        _game.Survivor.PlaceOutside((At(0f, 10f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in Arrived()) yield return x;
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
