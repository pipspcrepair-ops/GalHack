using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Physics;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using HitKind = GalHack.Arms.HitKind;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Shots hit any block in the way, our own included (T7.55; owner, 22 Dec: "Shots should hit any blocks in the way, ours included no
/// exception"): a gun behind a block of its own craft wears it and the aim cursor sits on it; one with a clear line harms nothing of its
/// own, standing or carried sideways and rolling as fast as craft go; a turret turned through every aim it can take never meets its own
/// craft where it may fire, and holds its fire where one straying shot would; every stock craft fires every gun with no harm to itself; a
/// sleeper's gun fired in a room hits the room's wall. On a fresh random world, its turret one of the catalogue's, picked from the seed.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/OwnShotsTest.tscn
/// </summary>
public partial class OwnShotsTest : FocusScene
{
    Game.Game _game;
    Driver _drive;

    protected override double WatchdogMinutes => 8;

    /// <summary>The gun behind a block, that block, the gun down a slot between two walls, the turret beside a post, the deck's chair.</summary>
    static readonly Int3 Blocked = new(-3, 1, 0), InWay = new(-3, 1, -6), Slotted = new(0, 1, 0), TurretAt = new(4, 1, 2), Chair = new(0, 1, 6);

    /// <summary>A deck with a gatling firing into a block of its own, a laser firing down a slot between two walls, and a turret by a post three blocks high.</summary>
    Structure Deck(string turret)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Own shots", Mode = CoreMode.Flight };
        Block Make(string id) => Building.Make(s, cat.Type(id));
        for (int x = -5; x <= 10; x++) for (int z = -8; z <= 13; z++) s.Set(new Int3(x, 0, z), Make("iron-plated"));
        s.Set(Blocked, Make("gun-gatling"));
        s.Set(InWay, Make("hardened-plated"));
        s.Set(Slotted, Make("gun-laser"));
        foreach (int x in new[] { -1, 1 }) for (int z = -8; z <= -1; z++) s.Set(new Int3(x, 1, z), Make("iron-plated"));
        s.Set(TurretAt, Make(turret));
        for (int y = 1; y <= 3; y++) s.Set(new Int3(5, y, -5), Make("iron-plated"));
        s.Set(Chair, Make("command-chair"));
        s.SetCore(new Int3(-4, 1, 7), Building.Make(s, cat.CoreType), Claim.Sleepers);
        Stores(s, new Int3(7, 1, 8)); // (clear of the biggest turret, 5 m a side)
        s.DirtyChunks.Clear();
        foreach (var (at, id) in new[] { (TurretAt, turret), (Blocked, "gun-gatling"), (InWay, "hardened-plated"), (Slotted, "gun-laser"), (Chair, "command-chair") })
            if (!s.Has(at) || s.TypeOf(s.Get(at)).Id != id) throw new InvalidOperationException($"SET-UP MISS: the {id} at {at} isn't on the test craft: something was set down over it");
        GD.Print($"  (set-up: the deck carries a {turret}, {cat.Type(turret).Size})");
        return s;
    }

    /// <summary>What its guns fire on: a generator, a locker beside it for fuel and ammunition, and a bank of capacitors, in three columns from a corner.</summary>
    static void Stores(Structure s, Int3 from)
    {
        Catalogue cat = s.Catalogue;
        s.Set(from, Building.Make(s, cat.Type("generator-t1")));
        s.Set(from + new Int3(0, 0, 3), Building.Make(s, cat.Type("container-t1")));
        CoreCraft.Bank(s, cat, Enumerable.Range(0, 4).Select(z => from + new Int3(2, 0, z)));
    }

    /// <summary>STAGING: its bank charged, its locker holding fuel and every gun's ammunition.</summary>
    void Supply(Vessel v)
    {
        v.Storage.Add("biofuel", 40);
        foreach (string ammo in _game.Zone.Data.Mounts.All.Select(d => d.Ammo).Where(a => a != "").Distinct()) v.Storage.Add(ammo, 20);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        _game.FreePower = true;
        Vector3 site = default;
        for (int k = 0; ; k++)
        {
            site = play.FlatSpot(_game.Start, 40f + 25f * (k / 6), k, span: 20f);
            Playthrough.Clearing(_game.Zone, site, 45f);
            // (Its ground is solid only round whoever is there, spires and all: looked at from afar, nothing stands anywhere.)
            _game.Survivor.PlaceOutside((site + Vector3.Up * 0.3f).ToNumerics());
            for (int t = 0; t < 900 && !Solid(site); t++) yield return 0;
            if (!Solid(site)) throw new InvalidOperationException($"SET-UP MISS: the ground round {site} never came");
            foreach (int x in _drive.Wait(30)) yield return x;
            if (Stands(site) is not { } thing) break;
            GD.Print($"  (set-up: not at {site}: {thing} within a blast's reach of the craft's deck)");
            if (k >= 23) throw new InvalidOperationException("SET-UP MISS: no spot with nothing standing round it in 24 looked at");
        }
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, site, 45f)} trees and boulders felled round {site}: a round that bursts on one beside it reaches the craft)");
        SameAnswers();
        foreach (int x in OnDeck(site)) yield return x;
        foreach (int x in Pair(site)) yield return x;
        foreach (int x in Walled(site)) yield return x;
        foreach (int x in Stock(site)) yield return x;
        foreach (int x in Room(site)) yield return x;
    }

    /// <summary>
    /// What stands up into a shot's way within 24 m of the deck's middle, by the shots' own look at the world, or null: a round that bursts on a
    /// spire three metres off the deck's end harms the craft, and should. It looks straight down every half metre: a crystal spire a metre thick
    /// passes between looks out from the middle (crystal 2525063697541336746).
    /// </summary>
    string Stands(Vector3 site)
    {
        const float Above = 45f; // (over the tallest: a look that starts inside a spire meets none of it)
        for (float x = -24f; x <= 24f; x += 0.5f)
            for (float z = -24f; z <= 24f; z += 0.5f)
            {
                if (x * x + z * z > 24f * 24f) continue;
                N.Vector3 from = (site + new Vector3(x, Above, z)).ToNumerics();
                if (_game.Arms.Sweep(from, from - N.Vector3.UnitY * (Above - 2.5f), null, 0ul, 1f, out var hit))
                    return $"{hit.Kind} {hit.Thing}, {MathF.Sqrt(x * x + z * z):F0} m off and up to {Above - hit.Distance:F1} m,";
            }
        return null;
    }

    /// <summary>The ground stands to a shot at a spot and all round it.</summary>
    bool Solid(Vector3 site) => Enumerable.Range(0, 9).All(i =>
    {
        N.Vector3 from = (site + (i == 0 ? Vector3.Zero : new Vector3(MathF.Cos(i * MathF.PI / 4f), 0f, MathF.Sin(i * MathF.PI / 4f)) * 24f) + Vector3.Up * 45f).ToNumerics();
        return _game.Arms.Sweep(from, from - N.Vector3.UnitY * 90f, null, 0ul, 1f, out _);
    });

    // ---- What a shot of a craft's hits of the craft itself ----------------------------------------------------------

    Vessel _own;
    int _ownHits;

    void Dealt(HitKind kind, object thing, float amount)
    {
        if (kind != HitKind.Block || thing != _own) return;
        if (_ownHits++ >= 3) return;
        GD.Print($"  (own hit: {amount:F0}, the craft {_own.AboveGround:F0} m up at {_own.Body.InParentVelocity:F0} m/s, turning {_own.Body.InParentAngularVelocity.Length():F2}; {_game.Arms.Blasts} blasts so far; its youngest shots {string.Join(", ", _game.Arms.Pool.Shots.Where(q => q.Def != null && q.Speed > 0f).OrderBy(q => q.Age).Take(4).Select(q => $"{q.Age:F2} s{(q.Live ? "" : ", spent")} at {_own.Body.InParentToLocal(q.Pos):F1} on {(q.LastHit is Slice.Arms.Mount ? "its gun" : q.LastHit?.ToString() ?? "nothing")}"))}; its guns aimed {string.Join(", ", _own.Structure.Devices().Select(d => _own.Structure.AimOf(d.Item1)).Where(a => a != null).Select(a => $"{Mathf.RadToDeg(a.Value.Item1):F0}\u00b0 {Mathf.RadToDeg(a.Value.Item2):F0}\u00b0"))})");
        // What the last round to burst met, by the shots' own look.
        var spent = _game.Arms.Pool.Shots.Where(q => q.Def != null && !q.Live && q.Speed > 0f).OrderBy(q => q.Age).Take(1).ToList();
        foreach (var q in spent)
        {
            N.Vector3 way = q.Vel.LengthSquared() > 1f ? N.Vector3.Normalize(q.Vel) : N.Vector3.Zero;
            string met = _game.Arms.Sweep(q.Pos - way * 3f, q.Pos + way * 3f, _own, 0ul, 1f, out var h) ? $"{h.Kind} {h.Thing}{(h.Thing is Node n ? " " + n.GetPath() : "")}" : "nothing";
            Vector3 at = q.Pos.ToGodot();
            GD.Print($"    (there: {met}; {_game.Arms.Probe(at - way.ToGodot() * 3f, at + way.ToGodot() * 3f)}; the ground {_game.Zone.Grounds.Natural(at.X, at.Z):F1} m, the round at {at.Y:F1})");
        }
    }

    void Watch(Vessel v)
    {
        _game.Arms.Dealt -= Dealt;
        (_own, _ownHits) = (v, 0);
        if (v != null) _game.Arms.Dealt += Dealt;
    }

    /// <summary>STAGING: a craft its guns' kicks have swung 10° off the course it is carried on, turned back onto it, its roll kept.</summary>
    static void OnCourse(Vessel v, N.Vector3 course)
    {
        N.Vector3 ahead = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation), round = N.Vector3.Cross(ahead, course);
        float off = MathF.Acos(Math.Clamp(N.Vector3.Dot(ahead, course), -1f, 1f));
        if (off > Mathf.DegToRad(10f)) v.Body.InParentRotation = N.Quaternion.Normalize(N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(round), off) * v.Body.InParentRotation);
    }

    /// <summary>
    /// STAGING: a craft rolling about its nose at a rate and turning no other way, as its controls hold it: the spin they carry on from tick to tick
    /// set with the one its body shows, or every kick of a gun fired faster than it cycles is left to add up in it unseen.
    /// </summary>
    static void Roll(Vessel v, float rate)
    {
        v.Controller.LocalSpin = -N.Vector3.UnitZ * rate;
        v.Body.InParentAngularVelocity = N.Vector3.Transform(v.Controller.LocalSpin, v.Body.InParentRotation);
    }

    /// <summary>In the open sky over a spot, clear of any peak a craft carried a kilometre on could meet.</summary>
    static N.Vector3 High(Vector3 site) => new(site.X, MathF.Max(site.Y + 150f, 800f), site.Z);

    /// <summary>One round from each bore of a gun, as it is aimed, now; or from one of them.</summary>
    void Volley(Vessel v, Int3 at, int? only = null)
    {
        Structure s = v.Structure;
        if (!s.TryGet(at, out Block b)) return; // (shot away: its craft's own hits tell it)
        WeaponDef def = _game.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id);
        for (int k = 0, bores = Math.Max(1, Bores.Of(s.LookOf(b)).Count); k < bores; k++)
        {
            if (only is int one && one % bores != k) continue;
            var (from, behind) = v.Bar.MuzzleOf(at, b, k);
            _game.Arms.FireMounted(def, from, (from - behind).Normalized(), v.Body.InParentVelocity.ToGodot(), v, null, at);
        }
    }

    float StrayOf(WeaponDef def) => Mathf.DegToRad(def.Spread + (def.Pellets is { Count: > 1 } p ? p.Spread : 0f));

    /// <summary>
    /// A turret through every aim it can take, 10° at a time round and its whole tilt in steps of about 10°, three rounds at each, bore after bore:
    /// at those where it may fire, or at those where one straying shot could meet its craft. How many aims, and its craft's own hits.
    /// </summary>
    IEnumerable<int> Sweep(Vessel v, Int3 at, bool strays, Action<int, int> done, Action each = null)
    {
        Structure s = v.Structure;
        _ownHits = 0;
        if (!s.Has(at)) throw new InvalidOperationException($"SET-UP MISS: the gun at {at} is gone before its sweep");
        // (Shot away by its own ship's shots, its sweep ends there with the hits it took.)
        bool Gone(int aim)
        {
            if (s.Has(at)) return false;
            string near = string.Join(", ", v.Zone.Vessels.Where(o => o != v).Select(o => $"{o.Name} {(o.Body.InParentPosition - v.Body.InParentPosition).Length():F0} m off"));
            GD.Print($"  (the gun at {at} was lost after {aim} aims, {_ownHits} hits of its own ship's: gone {string.Join(", ", v.Hits.Fallen.Select(f => $"{s.TypeOf(f.Value).Id} at {f.Key}"))}; {v.Hits.HitsTaken} hits taken, {v.Hits.ShotsTaken} of them shots or blasts; {s.Count} blocks, {v.Body.Kind}, at {v.Body.InParentPosition}, the ground there {_game.Zone.Grounds.Top(v.Body.InParentPosition.X, v.Body.InParentPosition.Z):F0}, {v.Body.InParentVelocity.Length():F1} m/s; {near})");
            return true;
        }
        Block b = s.Get(at);
        Aiming aim = Aiming.Of(s.LookOf(b)).Value;
        WeaponDef def = _game.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id);
        int tilts = Math.Max(2, (int)MathF.Ceiling((aim.Most - aim.Least) / 0.18f)), aims = 0;
        bool gone = false;
        for (int i = 0; i < 36 && !gone; i++)
            for (int k = 0; k <= tilts && !gone; k++)
            {
                float yaw = i * MathF.Tau / 36f, pitch = Mathf.Lerp(aim.Least, aim.Most, k / (float)tilts);
                if (gone = Gone(aims)) break;
                if (!s.Aim(at, yaw, pitch)) continue;
                each?.Invoke();
                if (v.Turrets.Strays(at) != strays) continue;
                aims++;
                // Three rounds, one at a time as the gun lets them go (all at once, their kick spins a light craft as no gun does).
                for (int n = 0; n < 3; n++)
                {
                    if (n > 0) each?.Invoke();
                    if (gone = Gone(aims)) break;
                    Volley(v, at, n);
                    yield return 0;
                }
            }
        for (int t = 0; t < 20; t++) { each?.Invoke(); yield return 0; }
        done(aims, _ownHits);
    }

    IEnumerable<int> OnDeck(Vector3 site)
    {
        string turret = Pick(_game.Zone.Data.Mounts.All.Select(d => d.Item).Where(i => i.StartsWith("turret-")).OrderBy(i => i, StringComparer.Ordinal).ToList());
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(Deck(turret)), (site + Vector3.Up * 2f).ToNumerics(), 0f, landed: true);
        Structure s = v.Structure;
        Supply(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.TakeChair(Chair);
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        Watch(v);
        float cell = s.Grid.CellSize, dt = 1f / 60f;

        // ---- Behind a block of its own
        v.Bar.Picked.Add("guns.gun-gatling");
        foreach (int x in _drive.Wait(2)) yield return x;
        N.Vector3 cursor = v.Bar.AimPoint(_game.Arms) is Vector3 p ? v.Body.InParentToLocal(p.ToNumerics()) / cell : default;
        Check(MathF.Abs(cursor.Z - (InWay.Z + 0.5f)) < 0.1f && MathF.Abs(cursor.X - InWay.X) < 0.5f,
            $"a gun behind a block of its own ship: the aim cursor sits on that block's face ({cursor.X:F2}, {cursor.Y:F2}, {cursor.Z:F2}; the block at {InWay}, its face at z {InWay.Z + 0.5f})");
        float whole = s.Get(InWay).Hp;
        for (int t = 0; t < 150 && s.Has(InWay); t++) { v.Bar.Shoot(Blocked, _game.Local, _game.Arms, dt, true, t == 0); yield return 0; }
        foreach (int x in _drive.Wait(10)) yield return x;
        float left = s.Has(InWay) ? s.Get(InWay).Hp : 0f;
        Check(_ownHits > 0 && left < whole, $"and fired, its rounds wear it down as anyone's would ({_ownHits} hits; {whole:F0} to {left:F0} hp)");
        v.Bar.Picked.Clear();

        // ---- With a clear line, standing
        _ownHits = 0;
        int fired = _game.Arms.MountedFired;
        for (int t = 0; t < 120; t++) { v.Bar.Shoot(Slotted, _game.Local, _game.Arms, dt, true, t == 0); yield return 0; }
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(_game.Arms.MountedFired > fired && _ownHits == 0, $"a gun firing down a slot between two walls of its ship harms neither ({_game.Arms.MountedFired - fired} shots, {_ownHits} hits of its own)");

        // ---- The turret, standing: every aim it may fire at, then those where one shot in its spread could meet its craft
        int clear = 0, own = 0, near = 0, met = 0;
        // (STAGING: a big gun's kick shifts a craft standing on the ground, and some 900 of them carried it up to a spire: it is put back.)
        N.Vector3 stood = v.Body.InParentPosition;
        float heading = MathX.Heading(v.Body.InParentRotation), carried = 0f;
        int back = 0;
        void Back()
        {
            float off = N.Vector3.Distance(v.Body.InParentPosition, stood);
            carried = MathF.Max(carried, off);
            if (off < 0.5f || v.Controller is not VesselController c) return;
            c.PlaceLanded(v.Body, stood, heading);
            v.Binding.Teleport();
            back++;
        }
        foreach (int x in Sweep(v, TurretAt, false, (a, h) => (clear, own) = (a, h), Back)) yield return x;
        GD.Print($"  (its kicks shifted it {carried:F1} m at most; put back {back} times)");
        Check(clear > 50 && own == 0, $"the {turret} turned through every aim it may fire at, three rounds a bore at each, never hits its own ship ({clear} aims, {own} hits)");
        WeaponDef row = _game.Zone.Data.Mounts.OfItem(turret);
        if (!s.Has(TurretAt)) throw new InvalidOperationException($"the {turret} was shot away by its own ship's shots: nothing left to hold its fire");
        Back();
        foreach (int x in Hold(v, row)) yield return x;
        if (row.Blast == null)
        {
            foreach (int x in Sweep(v, TurretAt, true, (a, h) => (near, met) = (a, h), Back)) yield return x;
            GD.Print($"  (made to fire at the {near} aims where a straying shot could, {met} rounds hit its own ship)");
        }
        _game.Survivor.StandUp();
        Watch(null);
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Zone.Remove(v);

        // ---- Carried sideways at a craft's top speed low over a world, and rolling
        v = Vessel.Spawn(_game.Zone, TestRows.Ours(Deck(turret)), High(site), 0f, landed: false);
        foreach (int x in _drive.Wait(5)) yield return x;
        Watch(v);
        N.Vector3 course = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation);
        void Go(float roll)
        {
            if (roll != 0f) OnCourse(v, course);
            N.Vector3 ahead = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation), side = N.Vector3.Transform(N.Vector3.UnitX, v.Body.InParentRotation);
            v.Body.InParentVelocity = roll == 0f ? side * 70f : ahead * 70f;
            Roll(v, roll);
        }
        foreach (float roll in new[] { 0f, Mathf.DegToRad(120f) })
        {
            _ownHits = 0;
            fired = _game.Arms.MountedFired;
            for (int t = 0; t < 90; t++)
            {
                Go(roll);
                if (t % 3 == 0) Volley(v, Slotted);
                yield return 0;
            }
            for (int t = 0; t < 10; t++) { Go(roll); yield return 0; }
            Check(_game.Arms.MountedFired > fired && _ownHits == 0,
                $"{(roll == 0f ? "carried sideways at 70 m/s" : "rolling at 120°/s at 70 m/s")} the gun down the slot harms neither wall ({_game.Arms.MountedFired - fired} shots, {_ownHits} hits of its own)");
        }
        foreach (int x in Sweep(v, TurretAt, false, (a, h) => (clear, own) = (a, h), () => Go(Mathf.DegToRad(120f)))) yield return x;
        Check(clear > 50 && own == 0, $"rolling, the {turret} at every aim it may fire at never hits its own ship ({clear} aims, {own} hits)");
        Watch(null);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>The gunner's trigger held on a mark whose line is clear but not of what strays, then on one clear of both.</summary>
    IEnumerable<int> Hold(Vessel v, WeaponDef def)
    {
        Structure s = v.Structure;
        Block b = s.Get(TurretAt);
        Aiming aim = Aiming.Of(s.LookOf(b)).Value;
        var guns = new List<Int3> { Blocked, Slotted, TurretAt };
        foreach (BarSlot f in v.Bar.Functions.Where(f => f.Type == s.TypeOf(b)).ToList()) v.Bar.Picked.Add(f.Key);
        var straying = new Straying(s, guns, 1f / s.Grid.CellSize);
        bool Meets(float yaw, float pitch, float by) => straying.Strays(TurretAt, yaw, pitch, by) == true;
        // Clear of both: the farthest off them of any aim it has (its own kick swings a light craft while the shot goes past it, and the gun
        // holds for that too: an artillery turret's and a plasma turret's are degrees of it).
        float Off(float yaw, float pitch) => Enumerable.Range(1, 30).Select(i => StrayOf(def) + 0.02f * i).TakeWhile(by => !Meets(yaw, pitch, by)).LastOrDefault();
        (float Yaw, float Pitch) Find(bool strays)
        {
            var open = Arcs.Arc(s, TurretAt, b).Where(a => a.Clear).Select(a => (a.Yaw, a.Pitch)).ToList();
            return strays ? open.Where(a => Meets(a.Yaw, a.Pitch, StrayOf(def) * 0.6f)).OrderBy(a => MathF.Abs(a.Pitch - 0.1f)).ThenBy(_ => Rolled.Next()).First()
                : open.OrderByDescending(a => Off(a.Yaw, a.Pitch)).ThenBy(a => MathF.Abs(a.Pitch - 0.1f)).ThenBy(_ => Rolled.Next()).First();
        }
        Vector3 from = default, mark = default;
        foreach (bool strays in new[] { true, false })
        {
            var (yaw, pitch) = Find(strays);
            var (bore, dir) = Arcs.Line(s, TurretAt, b, aim, yaw, pitch);
            (from, mark) = (v.ToWorld(bore * s.Grid.CellSize), v.ToWorld((bore + dir * 300f) * s.Grid.CellSize));
            int on = 0, shots = 0, fired = 0;
            for (int t = 0; t < 1500 && on < 900 && !(shots > 0); t++)
            {
                Trigger(from, mark, t % 30 == 0);
                yield return 0;
                bool there = s.AimOf(TurretAt) is var (y, h) && MathF.Abs(MathF.IEEERemainder(y - yaw, MathF.Tau)) < 0.03f && MathF.Abs(h - pitch) < 0.03f;
                if (!there) { fired = _game.Arms.MountedFired; continue; }
                on++;
                shots = _game.Arms.MountedFired - fired;
                if (strays && on >= 300) break;
            }
            Check(on > 0 && (strays ? shots == 0 : shots > 0), strays
                ? $"its gunner's trigger held on a mark it points at clear, where a straying shot would meet its ship or pass a gun, it holds its fire ({shots} shots in {on} ticks on it, at {Mathf.RadToDeg(yaw):F0}°, {Mathf.RadToDeg(pitch):F0}°)"
                : $"and on a mark clear of both it fires ({shots} shots in {on} ticks on it, at {Mathf.RadToDeg(yaw):F0}°, {Mathf.RadToDeg(pitch):F0}°)");
        }
        // Its looks for the tick spent, on that same mark, what it knew of its lines made out of date by a block taken out and put back:
        // it holds till it may look again.
        int lines = v.Turrets.Lines, spent = _game.Arms.MountedFired, back = -1;
        var (plain, was) = s.Blocks().Where(p => s.TypeOf(p.block).Function == "" && !s.TypeOf(p.block).Multi).First();
        v.Turrets.Lines = 0;
        s.Clear(plain);
        s.Set(plain, was);
        int reload = (int)(def.Reload * 60f) + 300;
        for (int t = 0; t < reload; t++) { Trigger(from, mark, t % 30 == 0); yield return 0; }
        int unseen = _game.Arms.MountedFired - spent;
        v.Turrets.Lines = lines;
        for (int t = 1; t <= 900 && back < 0; t++)
        {
            Trigger(from, mark, t % 30 == 0);
            yield return 0;
            if (_game.Arms.MountedFired > spent + unseen) back = t;
        }
        Check(unseen == 0 && back > 0, $"its looks spent, it lets nothing go down a line it hasn't judged, and fires once it may look again ({unseen} shots in {reload} ticks with the trigger held, then the first {back} ticks after)");
        LetGo();
        v.Bar.Picked.Clear();
    }

    /// <summary>The gunner looks from a point to a mark, the trigger held: the turrets they hold go onto what the view's middle is on.</summary>
    void Trigger(Vector3 eye, Vector3 mark, bool pressed)
    {
        _game.FixedCamera = new Transform3D(Basis.LookingAt(mark - eye, Vector3.Up), eye);
        (_game.Controls.Primary, _game.Controls.PrimaryPressed) = (true, pressed);
    }

    void LetGo() => (_game.FixedCamera, _game.Controls.Primary, _game.Controls.PrimaryPressed) = (null, false, false);

    /// <summary>
    /// A turret mounted facing a wall of its own ship, manned: it turns off the wall onto a mark to its open side and fires there, and lets
    /// nothing go at the wall on its way (the frigate's flak turrets, each facing its own hull, stood where they were mounted).
    /// </summary>
    IEnumerable<int> Walled(Vector3 site)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        string turret = Pick(_game.Zone.Data.Mounts.All.Select(d => d.Item).Where(i => i.StartsWith("turret-")).OrderBy(i => i, StringComparer.Ordinal).ToList());
        var s = new Structure(cat) { Name = "Own wall", Mode = CoreMode.Flight };
        Int3 size = cat.Type(turret).Size, at = new(-size.X / 2, 1, -size.Z / 2);
        int wall = at.Z - 2;
        for (int x = at.X - 3; x <= at.X + size.X + 7; x++) for (int z = wall; z <= 13; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = at.X - 1; x <= at.X + size.X; x++) for (int y = 1; y <= size.Y + 5; y++) s.Set(new Int3(x, y, wall), Building.Make(s, cat.Type("iron-plated")));
        s.Set(at, Building.Make(s, cat.Type(turret)));
        s.Set(Chair, Building.Make(s, cat.Type("command-chair")));
        s.SetCore(new Int3(at.X - 3, 1, 7), Building.Make(s, cat.CoreType), Claim.Sleepers);
        Stores(s, new Int3(at.X + size.X + 3, 1, 9));
        s.DirtyChunks.Clear();
        if (s.AimOf(at) is not var (yaw, pitch) || Arcs.Clear(s, at, yaw, pitch)) throw new InvalidOperationException($"SET-UP MISS: the {turret} doesn't face the wall as it is mounted");
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), (site + Vector3.Up * 2f).ToNumerics(), 0f, landed: true);
        Supply(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.TakeChair(Chair);
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        Watch(v);
        foreach (BarSlot f in v.Bar.Functions.Where(f => f.Type == cat.Type(turret)).ToList()) v.Bar.Picked.Add(f.Key);
        float high = v.Body.InParentToLocal(v.Bar.MuzzleOf(at, s.Get(at), 0).From.ToNumerics()).Y + 1f;
        // Up and off the wall, clear of the deck and the wall by more than any of them strays (a plasma turret's own kick swings a craft this
        // light by degrees while the shot goes past it: level along the wall it rightly holds, meadow 6683802100961030325).
        Vector3 eye = v.ToWorld(N.Vector3.UnitY * high), mark = v.ToWorld(new N.Vector3(1f, 0.4f, 0.3f) * 300f + N.Vector3.UnitY * high);
        int fired = _game.Arms.MountedFired, early = 0, shots = 0, turned = -1;
        for (int t = 0; t < 1500 && shots == 0; t++)
        {
            Trigger(eye, mark, t % 30 == 0);
            yield return 0;
            v.Power.ChargeMJ = v.Power.CapacityMJ; // STAGING: the bank kept full
            (yaw, pitch) = s.AimOf(at).Value;
            if (!Arcs.Clear(s, at, yaw, pitch)) early = _game.Arms.MountedFired - fired;
            else if (turned < 0) turned = t;
            shots = _game.Arms.MountedFired - fired - early;
        }
        LetGo();
        foreach (int x in _drive.Wait(300)) yield return x; // (what it let go lands)
        Check(shots > 0 && early == 0 && _ownHits == 0, $"a {turret} mounted facing a wall of its own ship turns off it onto its gunner's mark and fires there, nothing let go at the wall (clear of it after {turned} ticks, now at {Mathf.RadToDeg(yaw):F0}°, {Mathf.RadToDeg(pitch):F0}°; {early} shots before, {shots} after, {_ownHits} hits of its own)");
        _game.Survivor.StandUp();
        Watch(null);
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>Two turrets of a kind side by side, two blocks apart, manned: on a mark ahead both fire; on one to a side the turret with the other in its way holds and the other fires.</summary>
    IEnumerable<int> Pair(Vector3 site)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        string turret = Pick(_game.Zone.Data.Mounts.All.Select(d => d.Item).Where(i => i.StartsWith("turret-")).OrderBy(i => i, StringComparer.Ordinal).ToList());
        var s = new Structure(cat) { Name = "Own pair", Mode = CoreMode.Flight };
        Int3 size = cat.Type(turret).Size, left = new(-size.X - 1, 1, -size.Z / 2), right = new(1, 1, -size.Z / 2);
        for (int x = left.X - 1; x <= right.X + size.X; x++) for (int z = left.Z - 1; z <= 8; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        foreach (Int3 at in new[] { left, right }) s.Set(at, Building.Make(s, cat.Type(turret)));
        s.Set(Chair, Building.Make(s, cat.Type("command-chair")));
        s.SetCore(new Int3(left.X, 1, 7), Building.Make(s, cat.CoreType), Claim.Sleepers);
        for (int x = right.X; x <= right.X + 3; x++) for (int z = 9; z <= 13; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        Stores(s, new Int3(right.X, 1, 9));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), (site + Vector3.Up * 2f).ToNumerics(), 0f, landed: true);
        Supply(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.TakeChair(Chair);
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(30)) yield return x;
        Watch(v);
        foreach (BarSlot f in v.Bar.Functions.Where(f => f.Type == cat.Type(turret)).ToList()) v.Bar.Picked.Add(f.Key);
        foreach (var (name, way, want) in new[] { ("ahead", -N.Vector3.UnitZ, new[] { left, right }), ("to its right", N.Vector3.UnitX, new[] { right }), ("to its left", -N.Vector3.UnitX, new[] { left }) })
        {
            // What was let go at the mark before has landed or run out first (it flies long in thin air), so only this mark's shots count.
            for (int t = 0; t < 3600 && _game.Arms.Pool.Shots.Any(q => q.Live); t++) yield return 0;
            if (_game.Arms.Pool.Shots.Count(q => q.Live) is > 0 and var up) throw new InvalidOperationException($"SET-UP MISS: {up} shots still in the air a minute after the last was let go");
            // Level with the bores, so a turret's line to a side goes through the other.
            float high = v.Bar.MuzzleOf(left, s.Get(left), 0).From is var m ? v.Body.InParentToLocal(m.ToNumerics()).Y : 0f;
            Vector3 eye = v.ToWorld(N.Vector3.UnitY * high), mark = v.ToWorld(way * 300f + N.Vector3.UnitY * high);
            var fired = new HashSet<Int3>();
            double least = v.Power.ChargeMJ;
            GD.Print($"  (set-up: the bank at {least:F0} of {v.Power.CapacityMJ:F0} MJ)");
            for (int t = 0; t < 900 && (t < 600 || fired.Count == 0); t++)
            {
                Trigger(eye, mark, t % 30 == 0);
                yield return 0;
                (least, v.Power.ChargeMJ) = (Math.Min(least, v.Power.ChargeMJ), v.Power.CapacityMJ); // STAGING: the bank kept full (a plasma shot takes more than a small craft's makes)
                foreach (var shot in _game.Arms.Pool.Shots) if (shot.Live && shot.LastHit is Slice.Arms.Mount gun && gun.Vessel == v) fired.Add(gun.At);
            }
            GD.Print($"  (measured: the bank never under {least:F0} MJ)");
            LetGo();
            Check(fired.SetEquals(want) && _ownHits == 0, $"two {turret}s side by side, their gunner's mark {name}: {(want.Length == 2 ? "both fire" : "the one clear of the other fires, and the one behind it holds")} (fired: {string.Join(" and ", fired.Select(a => a == left ? "the left" : "the right"))}; {_ownHits} hits of their own ship)");
        }
        _game.Survivor.StandUp();
        Watch(null);
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Zone.Remove(v);
    }

    // ---- The stock craft and bases -------------------------------------------------------------------------------------

    IEnumerable<int> Stock(Vector3 site)
    {
        string folder = ProjectSettings.GlobalizePath("res://data/blueprints");
        int armed = 0;
        foreach (string file in Directory.GetFiles(folder, "*.gbp").OrderBy(f => f, StringComparer.Ordinal))
        {
            Structure s = Blueprint.Load(File.ReadAllText(file), _game.Zone.Data.Catalogue, out List<string> errors);
            var guns = s?.Devices().Where(d => _game.Zone.Data.Mounts.OfItem(s.TypeOf(d.Item2).Id) != null).Select(d => d.Item1).ToList() ?? new();
            string name = Path.GetFileNameWithoutExtension(file);
            if (guns.Count == 0) { GD.Print($"  ({name}: {(s == null ? string.Join("; ", errors) : "no guns")})"); continue; }
            armed++;
            Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), High(site), 0f, landed: false);
            s = v.Structure;
            foreach (int x in _drive.Wait(5)) yield return x;
            Watch(v);
            var stats = HandlingModel.Compute(new StructureVessel(s, _game.Zone.Data.Handling), new FlightConditions(_game.Zone.Physics.Zone.Strength, true), _game.Zone.Data.Handling);
            float rate = Mathf.DegToRad(MathF.Max(60f, stats.TurnRate));
            bool roll = false;
            void Go()
            {
                N.Vector3 ahead = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation);
                v.Body.InParentVelocity = roll ? ahead * 70f : default;
                Roll(v, roll ? rate : 0f);
            }
            foreach (bool rolling in new[] { false, true })
            {
                roll = rolling;
                int own = 0, shots = _game.Arms.MountedFired;
                foreach (Int3 at in guns)
                {
                    if (!s.Has(at)) continue; // (shot away: counted by the gun that did it)
                    if (Aiming.Of(s.LookOf(s.Get(at))) != null) { foreach (int x in Sweep(v, at, false, (_, h) => own += h, Go)) yield return x; continue; }
                    _ownHits = 0;
                    for (int t = 0; t < 60; t++) { Go(); if (t % 2 == 0) Volley(v, at); yield return 0; }
                    for (int t = 0; t < 10; t++) { Go(); yield return 0; }
                    own += _ownHits;
                }
                shots = _game.Arms.MountedFired - shots;
                Check(shots > 0 && own == 0, $"the {name}'s {guns.Count} guns, each fired {(rolling ? $"rolling at {Mathf.RadToDeg(rate):F0}°/s at 70 m/s" : "standing in the air")}, harm nothing of it ({shots} shots, {own} hits of its own)");
            }
            Watch(null);
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        if (armed == 0) throw new InvalidOperationException("SET-UP MISS: no stock craft carries a gun");
    }

    // ---- A gun fired in a room -------------------------------------------------------------------------------------------

    IEnumerable<int> Room(Vector3 site)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Own room" };
        for (int x = 0; x <= 5; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 5; z++)
            if (x is 0 or 5 || y is 0 or 4 || z is 0 or 5) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(1, 1, 1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (site + Vector3.Up * 2f).ToNumerics(), 0f);
        foreach (int x in _drive.Wait(20)) yield return x;
        _game.Survivor.PlaceOutside(v.ToWorld(new N.Vector3(3f, 0.6f, 3.6f)).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        Watch(v);
        WeaponDef rifle = _game.Arms.Table.All.First(d => d.Delivery == Delivery.Bolt && d.Blast == null && d.Blocks > 0f);
        Vector3 from = _game.Survivor.WorldEye(), wall = v.ToWorld(new N.Vector3(3f, 2f, 0f));
        for (int i = 0; i < 5; i++) { _game.Arms.FireFrom(rifle, from, wall - from, 0f, _game.Local); foreach (int x in _drive.Wait(3)) yield return x; }
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(_ownHits > 0, $"a sleeper's {rifle.Name} fired in a room hits the room's own wall ({_ownHits} hits of 5; {(_game.Survivor.Aboard == v ? "in its cabin" : "not aboard")})");
        Watch(null);
        _game.Zone.Remove(v);
    }
}
