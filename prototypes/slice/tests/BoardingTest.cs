using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Whose child a sleeper is, and what pulls on them (T2.7, piece 2; ARCHITECTURE.md section 2, "Who is a child"), on foot and by the keys alone, no chair touched:
/// off the open deck of a landed craft and of a base onto the dirt and back, off the hull of a craft under way and back onto it, and in space out of
/// a cabin, off its deck and back. Each tick reads what holds them, the pull they feel and where they look. A deck pulls till the step off it and no further,
/// a hop changes nothing, each way is one change, and the second sleeper, in the cabin all along, sees none of it. Then a landed bay with walls, a roof
/// and no floor, walked into on the ground, and a craft standing on a base's deck, walked into and aboard.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/BoardingTest.tscn (-Extra '--type=dune', or '--start=moon', '--start=orbit')
/// </summary>
public partial class BoardingTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    Game.Game _game;
    SurfaceZone _zone;
    Vector3 _site;
    Sleeper _a, _b;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _zone = _game.Zone;
        Quiet(_game);
        Harness.Spare(_game, "a scene of steps on and off decks");
        _a = _game.Local;
        Vector3 by = _game.Survivor.WorldFeet;
        bool space = _zone is OrbitZone;
        _site = space ? by + new Vector3(0f, 60f, 60f) : Play.FlatSpot(by, 60f, span: 16f);
        if (!space) GD.Print($"  (set-up: {Playthrough.Clearing(_zone, _site, 60f)} trees and boulders felled round {_site})");
        foreach (int x in Play.Drive.Harness.AddSleeper(Play.Drive.Harness.Here(), by + new Vector3(4f, 0f, 3f), s => _b = s)) yield return x;
        Harness.Spare(_game, "the second sleeper too");
        _zone.Host.Twins.Prove = true; // (all through: where one search for all aboard finds nothing, each looks for itself too)

        foreach (bool fixedOne in new[] { false, true })
        {
            Vessel v = Put(Plan(fixedOne ? "Boarding base" : "Boarding craft", 2, 5, floor: true, fixedOne), _site, fixedOne);
            foreach (int x in Ready(v)) yield return x;
            foreach (int x in space ? OffInSpace(v) : OffAndBack(v)) yield return x;
            foreach (int x in Gone(v)) yield return x;
        }
        if (space)
        {
            Proved();
            yield break;
        }
        foreach (int x in NoFloor()) yield return x;
        foreach (int x in OnABase()) yield return x;
        foreach (int x in OverRubble()) yield return x;
        foreach (int x in UnderWay()) yield return x;
        foreach (int x in Company()) yield return x;
        Proved();
    }

    /// <summary>All the run's steps, on decks, in cabins, among crafts and by the ground: one search for all aboard never found nothing where one of them would have found something.</summary>
    void Proved()
    {
        Twins t = _zone.Host.Twins;
        Check(t.Spared > 100 && t.Missed == 0, $"all the while, where one search for everybody aboard found nothing near, none of them found anything searching for themselves ({t.Spared} searches it spares, {t.Missed} of them had found something)");
    }

    // ---- Staging --------------------------------------------------------------------------------------

    /// <summary>
    /// A cabin 3 m high with its front (+z) open onto a deck: walls at x ±<paramref name="wide"/>, 4 m deep, roofed, and from z 2 an open deck out to z
    /// <paramref name="deck"/> with a half block to step down by. <paramref name="floor"/> false: walls and a roof on the bare ground, no deck, its front walled too, with a door 3 m wide.
    /// </summary>
    Structure Plan(string name, int wide, int deck, bool floor, bool fixedOne)
    {
        Catalogue cat = _zone.Data.Catalogue;
        BlockType plate = cat.Type("iron-plated");
        var s = new Structure(cat) { Name = name, Mode = fixedOne ? CoreMode.Base : CoreMode.Flight, GravityOn = true };
        void Set(int x, int y, int z) => s.Set(new Int3(x, y, z), Building.Make(s, plate));
        for (int x = -wide; x <= wide; x++)
            for (int z = -3; z <= 1; z++)
                for (int y = 0; y <= 4; y++)
                    if (y == 4 || y == 0 && floor || Math.Abs(x) == wide || z == -3) Set(x, y, z);
        if (floor)
        {
            for (int x = -wide; x <= wide; x++)
                for (int z = 2; z <= deck; z++) Set(x, 0, z);
            for (int x = -1; x <= 1; x++) s.Set(new Int3(x, 0, deck + 1), Building.Make(s, plate, cat.Shape("half")));
        }
        else
        {
            Block door = Building.Make(s, cat.Type("door-plain-3x3x1"));
            Int3 stands = Enumerable.Range(0, 9).Select(k => new Int3(k % 3 - 1, k / 3, 1)).FirstOrDefault(p => Building.Place(s, p, door, Claim.None) == PlaceError.None);
            for (int x = -wide; x <= wide; x++)
                for (int y = 0; y < 4; y++) if (!s.Has(new Int3(x, y, 1))) Set(x, y, 1);
            if (!s.Has(new Int3(0, 0, 1)) || !s.Inside.Has(new Int3(0, 1, -1))) throw new InvalidOperationException($"SET-UP MISS: no door in the {name}'s front (put at {stands})");
            Building.Toggle(s, stands);
        }
        s.SetCore(new Int3(-1, 5, -2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        PlaceError bank = Building.Place(s, new Int3(0, 5, 0), Building.Make(s, cat.Type("capacitor-t1")), Claim.None); // (a core's own charge never runs its gravity)
        if (bank != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: no capacitor on the {name}'s roof ({bank})");
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>Set down at a spot, turned as the run rolls it, its bank full.</summary>
    Vessel Put(Structure s, Vector3 at, bool fixedOne, float up = 0.42f)
    {
        float heading = 0.4f + (float)Rolled.NextDouble() * 0.8f;
        N.Vector3 on = (at + Vector3.Up * up).ToNumerics();
        return fixedOne ? Vessel.SpawnBase(_zone, s, on, heading) : Vessel.Spawn(_zone, s, on, heading, landed: true);
    }

    IEnumerable<int> Ready(Vessel v)
    {
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        if (!v.Body.Core.On) throw new InvalidOperationException($"SET-UP MISS: the {v.Structure.Name}'s core pulls nothing (bank {v.Power.ChargeMJ:F1} of {v.Power.CapacityMJ:F1} MJ)");
    }

    /// <summary>The sleepers set down off it, and it is taken out of the world.</summary>
    IEnumerable<int> Gone(Vessel v)
    {
        Play.Drive.Controls.ReleaseAll();
        Vector3 off = _site + new Vector3(30f, 0f, 0f);
        foreach (Sleeper s in new[] { _a, _b })
        {
            s.Body.PlaceOutside((_zone is OrbitZone ? off : _zone.Grounds.NaturalAt(off.X, off.Z) + Vector3.Up * 0.2f).ToNumerics());
            off += new Vector3(3f, 0f, 0f);
        }
        _zone.Remove(v);
        foreach (Vessel piece in _loose) _zone.Remove(piece);
        _loose.Clear();
        foreach (int x in Play.Drive.Wait(10)) yield return x;
    }

    /// <summary>A point of a structure's own frame, in the world.</summary>
    static Vector3 At(Vessel v, float x, float y, float z) => v.Body.WorldPoint(new N.Vector3(x, y, z)).ToGodot();

    // ---- What is read each tick -------------------------------------------------------------------------

    /// <summary>What held a sleeper tick by tick, and whether what they felt and saw went with it.</summary>
    sealed class Watch
    {
        readonly Survivor _s;
        readonly Vessel _v;
        Body _held;
        Vector3 _eye, _look, _speed;

        /// <summary>Times what holds them changed, and ticks the pull they felt wasn't what holds them has (or, in the open air well off it, the world's).</summary>
        public int Changes, Wrong;

        /// <summary>At a change: how far their eye was from where its own speed (or a step up or down) took it, m, how far their look turned, °, how their speed changed, m/s, and how far past the deck's edge they were, m.</summary>
        public float Skip, Turn, Kick, Past;

        public string First = "";

        public Watch(Survivor s, Vessel v)
        {
            (_s, _v, _held) = (s, v, s.Body.Frame);
            (_eye, _look, _speed) = (s.WorldEye(), s.WorldLook(), s.Body.WorldVelocity.ToGodot());
        }

        public void Tick(Func<N.Vector3, float> past = null)
        {
            Body b = _s.Body;
            Vector3 eye = _s.WorldEye(), look = _s.WorldLook(), speed = b.WorldVelocity.ToGodot();
            if (b.Frame != _held)
            {
                Changes++;
                Vector3 skip = eye - (_eye + (speed + _speed) * 0.5f * (1f / 60f));
                Skip = MathF.Max(Skip, MathF.Max(new Vector2(skip.X, skip.Z).Length(), MathF.Abs(skip.Y) - _s.Zone.Physics.Rules.Walking.StepHeight)); // (a step up or down moves it as one within a space does)
                Turn = MathF.Max(Turn, Mathf.RadToDeg(look.AngleTo(_look)));
                Kick = MathF.Max(Kick, speed.DistanceTo(_speed));
                if (past != null) Past = past(_v.Body.FromWorld(b.WorldPosition));
                First += $"{(First == "" ? "" : ", ")}{_held?.Label ?? "the world"} to {b.Frame?.Label ?? "the world"}";
                _held = b.Frame;
            }
            (_eye, _look, _speed) = (eye, look, speed);

            N.Vector3 felt = Riding.DirectionToWorld(b.Frame, _s.Zone.Physics.GravityAt(b)), ship = Riding.DirectionToWorld(_v.Body, _v.Body.Core.Local);
            N.Vector3 middle = _v.Body.FromWorld(b.WorldPosition + b.WorldUp * 0.9f);
            bool off = b.Frame == null && !_v.Structure.Inside.Near(middle, 1.1f);
            if (b.Frame == _v.Body && N.Vector3.Distance(felt, ship) > 0.05f || off && N.Vector3.Distance(felt, _s.Zone.Physics.Zone.At(b.WorldPosition)) > 0.05f) Wrong++;
        }

        public override string ToString() => $"{Changes} change{(Changes == 1 ? "" : "s")}{(First == "" ? "" : $" ({First})")}, the pull wrong {Wrong} ticks";
    }

    /// <summary>The first sleeper walks to a point, straight, up over what stops them on the jetpack, till they are there (or time is up); <paramref name="over"/> false: never over it. <paramref name="each"/>: every tick. With <paramref name="done"/>, that says when, and where they look.</summary>
    IEnumerable<int> Walk(Vector3 to, float within, Action each, int ticks = 900, Func<bool> done = null, bool over = true)
    {
        var c = Play.Drive.Controls;
        Vector3 was = _a.Body.WorldFeet;
        int still = 0, up = 0;
        for (int t = 0; t < ticks; t++)
        {
            Vector3 feet = _a.Body.WorldFeet;
            if (done?.Invoke() ?? new Vector2(to.X - feet.X, to.Z - feet.Z).Length() < within && _a.Body.Body.OnFloor) break;
            still = feet.DistanceTo(was) < 0.01f ? still + 1 : 0;
            was = feet;
            if (done == null) Play.Drive.Face(new Vector3(to.X, _a.Body.WorldEye().Y, to.Z));
            c.Hold(Key.W);
            if (over && still > 15) up = 20;
            c.Hold(Key.Space, up-- > 0);
            yield return 0;
            each();
        }
        c.ReleaseAll();
        for (int i = 0; i < 20; i++)
        {
            yield return 0;
            each();
        }
    }

    /// <summary>Hops on the spot. The highest they went, m.</summary>
    IEnumerable<int> Hops(int n, Action each, Action<float> high)
    {
        float from = _a.Body.Body.InParentPosition.Y, top = 0f;
        for (int h = 0; h < n; h++)
        {
            for (int t = 0; t < 600 && (t < 6 || !_a.Body.Body.OnFloor); t++)
            {
                Play.Drive.Controls.Hold(Key.Space, t < 1); // (a tap: held, the jetpack takes them on up)
                yield return 0;
                each();
                top = MathF.Max(top, _a.Body.Body.InParentPosition.Y - from);
            }
            for (int t = 0; t < 10; t++) { yield return 0; each(); }
        }
        high(top);
    }

    // ---- Deck to dirt and back --------------------------------------------------------------------------

    IEnumerable<int> OffAndBack(Vessel v)
    {
        string what = v.IsBase ? "a base" : "a landed craft";
        GD.Print($"-- {what}: deck to dirt and back --");
        _b.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, -1f));
        _a.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, 3.5f));
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        var inside = new Watch(_b.Body, v);
        float felt = _zone.Physics.GravityAt(_a.Body.Body).Length(), high = 0f;
        bool onDeck = _a.Body.Aboard == v && _a.Body.Body.OnFloor && !_a.Body.Body.Roofed, under = _b.Body.Aboard == v && _b.Body.Body.Roofed;
        Check(onDeck && under && MathF.Abs(felt - v.Body.Core.Strength) < 0.05f,
            $"{what}: out on its open deck a sleeper is its own and under its pull, as the one in its cabin is ({felt:F2} m/s² of {v.Body.Core.Strength:F2}; the world's is {_zone.Physics.Zone.Strength:F2}; on the deck {onDeck}, in the cabin {under})");
        Check(_a.Body.Afoot && _b.Body.Afoot == v.IsBase,
            $"{what}: whatever lives there may come at one on its deck, and at one in its cabin only on a base (on the deck {_a.Body.Afoot}, in the cabin {_b.Body.Afoot})");

        var hops = new Watch(_a.Body, v);
        foreach (int x in Hops(3, () => { hops.Tick(); inside.Tick(); }, h => high = h)) yield return x;
        Check(hops.Changes == 0 && hops.Wrong == 0 && high > 0.8f, $"{what}: three hops on its deck, {high:F2} m high, change nothing ({hops})");

        var off = new Watch(_a.Body, v);
        float edge = v.Structure.Grid.CellSize * 6.5f; // (the half step's far side)
        Vector3 far = At(v, 0f, 0f, 12f);
        foreach (int x in Walk(far, 0.6f, () => { off.Tick(p => p.Z - edge); inside.Tick(); })) yield return x;
        N.Vector3 pull = _zone.Physics.GravityAt(_a.Body.Body), worlds = _zone.Physics.Zone.At(_a.Body.Body.WorldPosition);
        Check(off.Changes == 1 && off.Wrong == 0 && _a.Body.Aboard == null && _a.Body.Body.OnFloor && N.Vector3.Distance(pull, worlds) < 0.01f && off.Past is > -1.2f and < 1.3f,
            $"{what}: walked off its deck onto the dirt a sleeper is the world's within a stride ({off}; {off.Past:F2} m past its edge), and under the world's pull ({pull.Length():F2} m/s² of {worlds.Length():F2}; on the ground {_a.Body.Body.OnFloor})");

        var back = new Watch(_a.Body, v);
        foreach (int x in Walk(At(v, 0f, 0f, 1f), 0.4f, () => { back.Tick(); inside.Tick(); })) yield return x;
        felt = _zone.Physics.GravityAt(_a.Body.Body).Length();
        Check(back.Changes == 1 && back.Wrong == 0 && _a.Body.Aboard == v && _a.Body.Body.OnFloor && MathF.Abs(felt - v.Body.Core.Strength) < 0.05f,
            $"{what}: walked back aboard they are its own again, once, and under its pull ({back}; {felt:F2} m/s²; on its floor {_a.Body.Body.OnFloor})");
        Check(MathF.Max(off.Skip, back.Skip) < 0.12f && MathF.Max(off.Turn, back.Turn) < 6f,
            $"{what}: nothing jumps in their eyes as they step off and on (the eye {MathF.Max(off.Skip, back.Skip) * 100f:F1} cm from where its speed took it, the look turned {MathF.Max(off.Turn, back.Turn):F1}°)");
        Check(inside.Changes == 0 && inside.Wrong == 0 && _b.Body.Aboard == v, $"{what}: the sleeper in its cabin stays its own, under its pull, all the while ({inside})");
        foreach (int x in Resting(v, what)) yield return x;
        foreach (int x in Waking(v, what)) yield return x;
    }

    /// <summary>Whether the engine has a sleeper's body at rest: it steps a space only while something in it is active.</summary>
    bool Rests(Survivor s) => (bool)PhysicsServer3D.BodyGetState(((CollisionObject3D)_zone.Host.BindingOf(s.Body).Collider).GetRid(), PhysicsServer3D.BodyState.Sleeping);

    /// <summary>
    /// How far a sleeper is from where the engine has them, m, along their space's x: met from 1 m off at half their height (1: not met at all). Held, nothing
    /// meets them, and it is the engine's own word for where they are.
    /// </summary>
    float Off(Survivor s)
    {
        var body = (CollisionObject3D)_zone.Host.BindingOf(s.Body).Collider;
        if (s.HeldIn != null) return ((Transform3D)PhysicsServer3D.BodyGetState(body.GetRid(), PhysicsServer3D.BodyState.Transform)).Origin.DistanceTo(s.Body.InParentPosition.ToGodot());
        Vector3 at = (s.Body.InParentPosition + s.Body.InParentUp * (s.Body.Shape.Height * 0.5f)).ToGodot();
        return WorldQuery.Of(body).Ray(at + Vector3.Right, at, Mask.Rules(body.CollisionLayer), out QueryHit hit) ? MathF.Abs(hit.Distance - (1f - s.Body.Shape.Radius)) : 1f;
    }

    /// <summary>
    /// The second sleeper stands in the cabin, walks a few steps and stands again. One who stands still is at rest to the engine, and it has them where they
    /// are, still or walking.
    /// </summary>
    IEnumerable<int> Resting(Vessel v, string what)
    {
        Survivor s = _b.Body;
        s.PlaceAboard(v, new N.Vector3(-0.8f, 0.55f, -1f));
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        (bool stood, float still) = (Rests(s), Off(s));
        N.Vector3 own = MathX.Unrotate(s.WorldViewFrame, N.Vector3.Transform(N.Vector3.UnitX, v.Body.WorldRotation)), from = s.Body.InParentPosition;
        s.Yaw = MathF.Atan2(-own.X, -own.Z);
        s.Legs.Move = new N.Vector2(0f, -1f);
        float walking = 0f;
        int rested = 0;
        for (int i = 0; i < 14; i++)
        {
            yield return 0;
            if (i < 4) continue; // (getting under way)
            walking = MathF.Max(walking, Off(s));
            if (Rests(s)) rested++;
        }
        s.Legs.Move = N.Vector2.Zero;
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        float went = N.Vector3.Distance(from, s.Body.InParentPosition), again = Off(s);
        Check(stood && Rests(s) && rested == 0 && went > 0.2f,
            $"{what}: one standing still in its cabin is at rest to the engine, so its space needn't be stepped for them, and active as they walk (at rest {stood}, then {Rests(s)} after {went:F2} m; {rested} ticks at rest on the way)");
        Check(still < 0.01f && again < 0.01f && walking < 0.12f,
            $"{what}: and the engine has them where they stand, and within a tick's walk as they go ({still * 100f:F1} and {again * 100f:F1} cm off standing, {walking * 100f:F1} walking)");
    }

    // ---- What wakes one at rest ---------------------------------------------------------------------------

    /// <summary>One at rest to whom something is done: at rest before, ticks till the engine had them active, how far they went and fell (their craft's frame), the most the engine was off them, ticks it didn't meet them at all as they went from one space to another and at any other time, and at rest again.</summary>
    sealed class Woke
    {
        public bool Rested, Again;
        public int After = -1, Crossing, Missed;
        public float Went, Fell, Off;
        public override string ToString() => $"at rest {Rested}, active after {After} ticks, {Went:F2} m gone, {Fell:F2} down, the engine at most {Off * 100f:F1} cm off{(Crossing + Missed > 0 ? $", not meeting them for {Crossing} ticks as they changed spaces and {Missed} others" : "")}, at rest again {Again}";
    }

    /// <summary>A block out of a structure, as the game takes one: what it held up comes off with it, and its hull and its cabin have the edit at once.</summary>
    void Out(Vessel v, Int3 cell)
    {
        var were = _zone.Vessels.ToHashSet();
        foreach (Structure piece in Building.Remove(v.Structure, cell, null).Wrecks) v.Sever(piece);
        v.ApplyEdits();
        _loose.AddRange(_zone.Vessels.Where(o => !were.Contains(o)));
    }

    /// <summary>What came off a structure, taken out of the world with it (<see cref="Gone"/>).</summary>
    readonly List<Vessel> _loose = new();

    IEnumerable<int> Wake(Vessel v, Survivor s, Action done, Woke w, int ticks = 60)
    {
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        w.Rested = Rests(s);
        N.Vector3 from = v.Body.FromWorld(s.Body.WorldPosition);
        done();
        int since = 9;
        for (int i = 0; i < ticks; i++)
        {
            Body held = s.Body.Frame;
            yield return 0;
            since = s.Body.Frame != held ? 0 : since + 1;
            if (!Rests(s) && w.After < 0) w.After = i;
            N.Vector3 now = v.Body.FromWorld(s.Body.WorldPosition);
            w.Went = MathF.Max(w.Went, N.Vector3.Distance(from, now));
            w.Fell = MathF.Max(w.Fell, from.Y - now.Y);
            float off = Off(s);
            if (off < 1f) w.Off = MathF.Max(w.Off, off);
            else if (since < 2) w.Crossing++;
            else w.Missed++;
        }
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        w.Again = Rests(s);
    }

    /// <summary>
    /// The second sleeper at rest in the cabin, on their feet and then in a cryopod: struck, pushed, met by a sleeper thrown against them, the floor taken from under
    /// them, and the pod taken from round them.
    /// </summary>
    IEnumerable<int> Waking(Vessel v, string what)
    {
        Survivor s = _b.Body, other = _a.Body;
        Vector3 Its(float x, float y, float z) => N.Vector3.Transform(new N.Vector3(x, y, z), v.Body.WorldRotation).ToGodot();
        other.PlaceAboard(v, new N.Vector3(0f, 0.55f, 4.5f));
        s.PlaceAboard(v, new N.Vector3(0.9f, 0.55f, -1f));
        var blow = new Woke();
        foreach (int x in Wake(v, s, () => s.Knock(Its(-4f, 0f, 0f)), blow)) yield return x;
        Check(blow.Missed == 0 && blow.Rested && blow.After is 0 or 1 && blow.Went > 0.4f && blow.Off < 0.12f && blow.Again, $"{what}: one at rest in its cabin is thrown at once by a blow ({blow})");

        s.PlaceAboard(v, new N.Vector3(0.9f, 0.55f, -1f));
        var push = new Woke();
        N.Vector3 hard = Its(-4f, 0f, 0f).ToNumerics() * s.Body.Mass;
        foreach (int x in Wake(v, s, () => _zone.Physics.AddImpulse(s.Body, hard, ForceKind.Contact), push)) yield return x;
        Check(push.Missed == 0 && push.Rested && push.After is 0 or 1 && push.Went > 0.05f && push.Off < 0.12f && push.Again, $"{what}: and by a push on their body ({push})");

        s.PlaceAboard(v, new N.Vector3(0f, 0.55f, 0.2f));
        other.PlaceAboard(v, new N.Vector3(0f, 0.55f, -1.3f));
        var met = new Woke();
        float near = 9f;
        foreach (int x in Wake(v, s, () => other.Knock(Its(0f, 0f, 5f)), met)) { near = MathF.Min(near, N.Vector3.Distance(s.Body.InParentPosition with { Y = 0f }, other.Body.InParentPosition with { Y = 0f })); yield return x; }
        Check(met.Missed == 0 && met.Rested && near is > 0.65f and < 0.8f && met.Off < 0.01f, $"{what}: and stops one thrown against them, as anyone does ({near:F2} m off at the nearest; {met})");

        Structure st = v.Structure;
        other.PlaceAboard(v, new N.Vector3(-1f, 0.55f, 4.5f));
        s.PlaceAboard(v, new N.Vector3(1f, 0.55f, -1f));
        var floor = new Woke();
        foreach (int x in Wake(v, s, () => Out(v, new Int3(1, 0, -1)), floor, 90)) yield return x;
        Check(floor.Rested && floor.After is >= 0 and < 20 && floor.Fell > 0.3f && floor.Off < 0.12f && floor.Missed == 0, $"{what}: and falls when the floor under them is taken away ({floor})");

        // Asleep in a pod: the pod taken from round them, in the cabin; then one on the deck's edge, whose floor goes, and it falls with them in it.
        foreach (bool floorToo in new[] { false, true })
        {
            Int3 cell = floorToo ? new Int3(2, 1, 4) : new Int3(-1, 1, -2), under = cell - Int3.UnitY;
            Block block = Building.Make(st, _zone.Data.Catalogue.Type("cryopod"));
            string why = _game.Builder.Restore(v, cell, block, st.MaxHp(block));
            foreach (int x in Play.Drive.Wait(10)) yield return x;
            if (v.Pods.GetValueOrDefault(cell) is not { } pod) throw new InvalidOperationException($"SET-UP MISS: no cryopod on the {st.Name} at {cell} ({why ?? "placed"})");
            if (floorToo) Out(v, under); // (its back holds it to the block behind this one)
            s.PlaceAboard(v, pod.Holder.At);
            s.StandIn(pod.Holder);
            foreach (int x in Play.Drive.Wait(60)) yield return x; // (stepping in)
            bool held = s.HeldIn == pod.Holder;
            var freed = new Woke();
            foreach (int x in Wake(v, s, () => Out(v, floorToo ? under + new Int3(0, 0, 1) : cell), freed, 90)) yield return x;
            if (floorToo)
            {
                Check(held && freed.Rested && s.HeldIn is { } now && now.Vessel != v && (freed.Went > 0.2f || _zone is OrbitZone) && freed.Off < 0.02f && freed.Missed == 0,
                    $"{what}: and one whose pod falls as the floor under it is taken away goes with it, asleep in it still ({freed}; held by {s.HeldIn?.Vessel.Structure.Name ?? "nothing"})");
                continue;
            }
            bool woke = held && freed.Rested && s.HeldIn == null && freed.After is >= 0 and < 20 && freed.Off < 0.12f && freed.Missed == 0;
            blow = new Woke();
            foreach (int x in Wake(v, s, () => s.Knock(Its(4f, 0f, 0f)), blow)) yield return x;
            Check(woke && blow.Rested && blow.After is 0 or 1 && blow.Went > 0.4f && blow.Off < 0.12f && blow.Missed == 0,
                $"{what}: one asleep in a cryopod is at rest too, and stands on their own feet when it is taken away, thrown at once by a blow ({freed}; then {blow})");
        }
    }

    /// <summary>A cryopod built on a craft's hull, wherever one fits.</summary>
    CryoPod OnHull(Vessel v)
    {
        Structure s = v.Structure;
        Block block = Building.Make(s, _zone.Data.Catalogue.Type("cryopod"));
        string why = "";
        foreach (Int3 p in s.Blocks().Select(b => b.pos + Int3.UnitY).Where(p => !s.Has(p)).OrderByDescending(p => p.Y).ToList())
        {
            why = _game.Builder.Restore(v, p, block, s.MaxHp(block));
            if (why == null && v.Pods.GetValueOrDefault(p) is { } pod) return pod;
        }
        throw new InvalidOperationException($"SET-UP MISS: no cryopod fits on the {s.Name}'s hull ({why})");
    }

    /// <summary>
    /// The second sleeper at rest in a hovering craft as it sets off, on their feet and then in a cryopod on its hull: they go as it goes, the engine has them
    /// there, and a hop as they fly is a hop.
    /// </summary>
    IEnumerable<int> SetsOff(Vessel v)
    {
        Survivor s = _b.Body;
        _a.Body.StandUp();
        N.Vector3 behind = _a.Body.Body.InParentPosition; // (a step behind its seat)
        N.Vector3 top = HullTop(v);
        _a.Body.PlaceAboard(v, top);
        s.PlaceAboard(v, behind);
        if (!_a.Body.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in the {v.Structure.Name} again");
        CryoPod pod = null;
        foreach (string who in new[] { "standing", "in a cryopod" })
        {
            if (who != "standing")
            {
                pod = OnHull(v);
                foreach (int x in Play.Drive.Wait(10)) yield return x;
                s.PlaceAboard(v, pod.Holder.At);
                s.StandIn(pod.Holder);
            }
            for (int t = 0; t < 900 && (t < 60 || v.Body.InParentVelocity.Length() > 0.5f); t++) yield return 0;
            bool rested = Rests(s);
            float slow = v.Body.InParentVelocity.Length(), off = 0f, shift = 0f;
            N.Vector3 from = s.Body.InParentPosition, was = v.Body.WorldPosition;
            Play.Drive.Controls.Hold(Key.W);
            for (int t = 0; t < 600 && (v.Body.InParentVelocity.Length() < 8f || N.Vector3.Distance(was, v.Body.WorldPosition) < 10f); t++)
            {
                yield return 0;
                off = MathF.Max(off, Off(s));
                shift = MathF.Max(shift, N.Vector3.Distance(from, s.Body.InParentPosition));
            }
            float going = v.Body.InParentVelocity.Length(), gone = N.Vector3.Distance(was, v.Body.WorldPosition);
            Check(rested && slow < 0.5f && going > 7.5f && gone > 9f && s.Body.Frame == v.Body && shift < 0.03f && off < 0.01f,
                $"one at rest {who} in a craft goes with it as it sets off, and the engine has them there (at rest {rested}; from {slow:F1} to {going:F1} m/s over {gone:F0} m they moved {shift * 100f:F1} cm in it, the engine at most {off * 100f:F1} cm off)");
            var hop = new Woke();
            if (pod == null) foreach (int x in Wake(v, s, () => s.Knock(Vector3.Up * 3f), hop)) yield return x;
            else foreach (int x in Wake(v, s, () => Out(v, pod.Cell), hop)) yield return x;
            Play.Drive.Controls.ReleaseAll();
            if (pod == null) Check(hop.Missed == 0 && hop.Rested && hop.After is 0 or 1 && hop.Went > 0.15f && hop.Off < 0.12f && hop.Again, $"and as it flies a push throws them at once ({hop})");
            else
            {
                // On their feet on its hull now: a push moves them as it moves anyone.
                var push = new Woke();
                foreach (int x in Wake(v, s, () => s.Knock(Vector3.Up * 3f), push)) yield return x;
                Check(s.HeldIn == null && s.Body.Frame == v.Body && push.Rested && push.After is 0 or 1 && push.Went > 0.15f && push.Off < 0.12f, $"and let go as it flies they stand on its hull, and a push throws them at once ({hop}; then {push})");
            }
        }
        s.PlaceOutside((_zone.Grounds.NaturalAt(_site.X, _site.Z) + Vector3.Up * 0.2f).ToNumerics());
        _a.Body.StandUp();
        if (!_a.Body.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in the {v.Structure.Name} once more");
    }

    // ---- A bay with no floor ------------------------------------------------------------------------------

    /// <summary>Walls and a roof set down on the dirt: what stands in it stands on the ground, whoever's roof is over it.</summary>
    IEnumerable<int> NoFloor()
    {
        GD.Print("-- a landed bay with no floor --");
        Vessel v = Put(Plan("Floorless bay", 3, 0, floor: false, fixedOne: false), _site, false);
        foreach (int x in Ready(v)) yield return x;
        Vector3 start = At(v, 0f, 0f, 8f);
        _a.Body.PlaceOutside((_zone.Grounds.NaturalAt(start.X, start.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.Wait(40)) yield return x;
        int rescued = 0;
        float low = 0f, high = 0f;
        bool roofed = false;
        void Rescued(RescueInfo r) { if (r.Body == _a.Body.Body) rescued++; }
        _zone.Physics.Rescued += Rescued;
        var walk = new Watch(_a.Body, v);
        void Each()
        {
            walk.Tick();
            Vector3 feet = _a.Body.WorldFeet;
            float over = feet.Y - _zone.Grounds.NaturalAt(feet.X, feet.Z).Y;
            (low, high) = (MathF.Min(low, over), MathF.Max(high, over));
            roofed |= _a.Body.Body.Roofed;
        }
        foreach (int x in Walk(At(v, 0f, 0f, -1f), 0.5f, Each)) yield return x;
        N.Vector3 at = v.Body.FromWorld(_a.Body.Body.WorldPosition);
        float felt = _zone.Physics.GravityAt(_a.Body.Body).Length();
        bool stands = _a.Body.Body.OnFloor && _a.Body.Aboard == null && MathF.Abs(at.X) < 2f && at.Z is > -2.4f and < 0.5f;
        float high0 = 0f;
        var hop = new Watch(_a.Body, v);
        foreach (int x in Hops(1, () => { Each(); hop.Tick(); }, h => high0 = h)) yield return x;
        high -= MathF.Max(0f, high0);
        foreach (int x in Walk(start, 0.6f, Each)) yield return x;
        _zone.Physics.Rescued -= Rescued;
        bool outside = v.Body.FromWorld(_a.Body.Body.WorldPosition).Z > 6f && _a.Body.Body.OnFloor;
        Check(stands && roofed && outside && hop.Changes == 0 && high0 > 0.8f && rescued == 0 && low > -0.35f,
            $"walked into a landed craft's walled, roofed bay with no floor, a sleeper stands in it on the ground, neither through it nor stuck, hops there still the world's, and walks out again over its sill (inside {stands}, at {at:F1}; roofed {roofed}; out {outside}; the hop {high0:F2} m, {hop.Changes} changes; all the way {walk}; {low:F2} to {high:F2} m over the ground; pulled out of something {rescued} times)");
        Check(MathF.Abs(felt - v.Body.Core.Strength) < 0.05f, $"and under its roof its pull holds them, whatever they stand on ({felt:F2} m/s² of {v.Body.Core.Strength:F2})");
        foreach (int x in Gone(v)) yield return x;
    }

    // ---- A craft on a base --------------------------------------------------------------------------------

    /// <summary>A craft standing on a base's deck: one on the deck can't walk through it, and steps aboard it as off the ground.</summary>
    IEnumerable<int> OnABase()
    {
        GD.Print("-- a craft on a base's deck --");
        Vessel b = Put(Plan("Wide base", 4, 24, floor: true, fixedOne: true), _site, true, up: 4f); // (clear of the ground, which rises over a deck this long)
        foreach (int x in Ready(b)) yield return x;
        Structure plan = Plan("Deck craft", 2, 4, floor: true, fixedOne: false);
        float heading = MathX.Heading(b.Body.WorldRotation);
        Vessel v = Vessel.Spawn(_zone, plan, b.Body.WorldPoint(new N.Vector3(0f, 1.02f, 10f)), heading, landed: true);
        foreach (int x in Ready(v)) yield return x;
        _b.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, -1f));
        _a.Body.PlaceAboard(b, new N.Vector3(0f, 0.55f, 3f));
        foreach (int x in Play.Drive.Wait(30)) yield return x;

        // Its back wall is at z 7 of the base's deck.
        var walk = new Watch(_a.Body, b);
        float nearest = float.MaxValue;
        foreach (int x in Walk(At(b, 0f, 0f, 12f), 0.5f, () =>
        {
            walk.Tick();
            nearest = MathF.Min(nearest, -3.5f * plan.Grid.CellSize - v.Body.FromWorld(_a.Body.Body.WorldPosition).Z);
        }, ticks: 240, over: false)) yield return x;
        Check(nearest > 0.2f && nearest < 0.7f && walk.Changes == 0,
            $"a sleeper on a base's deck walks up to a craft standing there and no further, as on the ground ({nearest:F2} m from its wall; {walk})");

        _a.Body.PlaceAboard(b, new N.Vector3(0f, 0.55f, 16f));
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        var on = new Watch(_a.Body, v);
        foreach (int x in Walk(At(v, 0f, 0f, 1f), 0.4f, () => on.Tick())) yield return x;
        Check(on.Changes == 1 && _a.Body.Aboard == v && _a.Body.Body.OnFloor && _b.Body.Aboard == v, $"and steps aboard it, once, off the base's deck ({on}; the other sleeper aboard it {_b.Body.Aboard == v})");
        var off = new Watch(_a.Body, v);
        foreach (int x in Walk(At(b, 0f, 0f, 16f), 0.4f, () => off.Tick())) yield return x;
        Check(off.Changes == 1 && _a.Body.Aboard == b && MathF.Max(on.Turn, off.Turn) < 6f && MathF.Max(on.Skip, off.Skip) < 0.12f,
            $"and back onto the base's, once ({off}), with no jump in their eyes ({MathF.Max(on.Skip, off.Skip) * 100f:F1} cm, {MathF.Max(on.Turn, off.Turn):F1}°)");
        foreach (int x in Gone(v)) yield return x;
        foreach (int x in Gone(b)) yield return x;
    }

    // ---- Over ground as rough as rubble -------------------------------------------------------------------

    /// <summary>
    /// SETUP SHORTCUT (printed): sheets of small triangles in the thickness of a base's deck, more of them in a sleeper's reach than a search has room for, and a post of
    /// the world's through the deck. Whatever lies round it, the post is met.
    /// </summary>
    IEnumerable<int> OverRubble()
    {
        GD.Print("-- a base's deck over rubble --");
        Vessel b = Put(Plan("Base over rubble", 4, 24, floor: true, fixedOne: true), _site, true, up: 4f);
        foreach (int x in Ready(b)) yield return x;
        const float Fine = 0.1f, Half = 2.4f, Post = 0.4f;
        Vector3 post = At(b, 0f, 1f, 12f);
        var put = new List<StaticBody3D>();
        StaticBody3D Stand(string name, Shape3D shape, Transform3D at)
        {
            var body = new StaticBody3D { Name = name, CollisionLayer = Layers.World, CollisionMask = 0, Transform = at };
            body.AddChild(new CollisionShape3D { Shape = shape });
            _zone.AddChild(body);
            put.Add(body);
            return body;
        }
        var faces = new List<Vector3>();
        for (float x = -Half; x < Half - 0.01f; x += Fine)
            for (float z = -Half; z < Half - 0.01f; z += Fine)
            {
                Vector3 a = new(x, 0f, z), c = new(x + Fine, 0f, z + Fine), right = new(x + Fine, 0f, z), down = new(x, 0f, z + Fine);
                faces.AddRange(new[] { a, right, c, a, c, down });
            }
        var turned = new Basis(b.Body.WorldRotation.ToGodot());
        float[] along = { 10f, 11f, 13f, 14f }; // (either side of the post: the engine finds bodies in the order they lie, from one end or the other, so sheets come before it)
        for (int i = 0; i < 4; i++)
            Stand($"Rubble {i}", new ConcavePolygonShape3D { Data = faces.ToArray(), BackfaceCollision = true }, new Transform3D(turned, At(b, 0f, 0.3f - 0.02f * i, along[i])));
        Stand("Post", new BoxShape3D { Size = new Vector3(Post * 2f, 2.4f, Post * 2f) }, new Transform3D(turned, post));
        GD.Print($"  (set-up: 4 sheets of {faces.Count / 3} triangles in the {b.Structure.Name}'s deck, and a post through it at {post:F1})");
        _a.Body.PlaceAboard(b, new N.Vector3(0f, 0.55f, 9f));
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        var walk = new Watch(_a.Body, b);
        float nearest = float.MaxValue;
        foreach (int x in Walk(At(b, 0f, 0f, 16f), 0.5f, () =>
        {
            walk.Tick();
            nearest = MathF.Min(nearest, 12f - Post - b.Body.FromWorld(_a.Body.Body.WorldPosition).Z);
        }, ticks: 180, over: false)) yield return x;
        Check(nearest > 0.2f && nearest < 0.7f && walk.Changes == 0,
            $"a post of the world's stops a sleeper on a deck, however many triangles of rough ground lie nearer ({nearest:F2} m from its face; {walk})");
        foreach (StaticBody3D body in put) body.QueueFree();
        foreach (int x in Gone(b)) yield return x;
    }

    // ---- Off a craft under way -----------------------------------------------------------------------------

    IEnumerable<int> UnderWay()
    {
        GD.Print("-- a craft under way --");
        Vector3 at = _zone.Grounds.NaturalAt(_site.X, _site.Z) + Vector3.Up * 60f;
        GD.Print($"  (set-up: {Playthrough.Clearing(_zone, at, 200f)} trees and boulders felled round {at})");
        Vessel v = Vessel.Spawn(_zone, TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), _zone.Data.Catalogue, out _)), at.ToNumerics(), 0f, landed: false);
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 40);
        foreach (int x in Ready(v)) yield return x;
        if (!_a.Body.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in the {v.Structure.Name}");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        foreach (int x in SetsOff(v)) yield return x;
        var c = Play.Drive.Controls;
        c.Hold(Key.W);
        for (int t = 0; t < 600 && v.Body.InParentVelocity.Length() < 15f; t++) yield return 0;
        _game.Press(Key.C); // cruising
        c.ReleaseAll();
        yield return 0;
        _a.Body.StandUp();
        N.Vector3 top = HullTop(v);
        _a.Body.PlaceAboard(v, top);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        bool held = _a.Body.Aboard == v && _a.Body.Body.OnFloor;
        float going = v.Body.InParentVelocity.Length(), high = 0f;
        var hops = new Watch(_a.Body, v);
        foreach (int x in Hops(2, () => hops.Tick(), h => high = h)) yield return x;
        Check(held && hops.Changes == 0 && hops.Wrong == 0 && high > 0.8f && going > 10f, $"on the hull of a craft doing {going:F0} m/s two hops of {high:F2} m change nothing, and its pull holds them ({hops})");

        // Straight off its side.
        var off = new Watch(_a.Body, v);
        float side = v.Structure.Bounds().max.X * v.Structure.Grid.CellSize;
        foreach (int x in Walk(default, 0f, () => off.Tick(), ticks: 420, done: () => { Aim(v, side); return _a.Body.Aboard == null; })) yield return x;
        N.Vector3 pull = _zone.Physics.GravityAt(_a.Body.Body);
        Check(off.Changes == 1 && off.Wrong == 0 && _a.Body.Aboard == null && off.Kick < 1.5f && off.Turn < 6f && off.Skip < 0.12f && N.Vector3.Distance(pull, _zone.Physics.Zone.At(_a.Body.Body.WorldPosition)) < 0.01f,
            $"off its side they are the world's, once, going as they went ({off}; {off.Kick:F2} m/s changed, the eye {off.Skip * 100f:F1} cm off its way, the look turned {off.Turn:F1}°; the pull {pull.Length():F2} m/s²)");

        // Over it, in the world, and going with it: they come down on it.
        _a.Body.PlaceAboard(v, top + N.Vector3.UnitY * 2.5f);
        Riding.Move(_a.Body.Body, null);
        var on = new Watch(_a.Body, v);
        for (int t = 0; t < 180 && !_a.Body.Body.OnFloor; t++) { yield return 0; on.Tick(); }
        for (int t = 0; t < 30; t++) { yield return 0; on.Tick(); }
        Check(on.Changes == 1 && on.Wrong == 0 && _a.Body.Aboard == v && _a.Body.Body.OnFloor, $"and come down on its hull from the air they are its own, once ({on}; at {v.Body.InParentVelocity.Length():F0} m/s)");
        foreach (int x in Gone(v)) yield return x;
    }

    // ---- Several aboard ------------------------------------------------------------------------------------

    /// <summary>
    /// A Frigate under way, one sleeper on top of it, one by the door in its hangar, open astern, and a third in the world just beside it: with nothing near, one
    /// search does for both aboard; and a loose crate that goes along by the door stops the one there, and one on top the one on top, as it would one alone.
    /// </summary>
    IEnumerable<int> Company()
    {
        GD.Print("-- a Frigate under way, one on top of it, one by its hangar's door --");
        Sleeper beside = null;
        foreach (int x in Play.Drive.Harness.AddSleeper(Play.Drive.Harness.Here(), _site + new Vector3(30f, 0f, 6f), s => beside = s)) yield return x;
        Harness.Spare(_game, "the third sleeper too");
        Vector3 at = _zone.Grounds.NaturalAt(_site.X, _site.Z) + Vector3.Up * 120f;
        Vessel v = Vessel.Spawn(_zone, TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/frigate.gbp")), _zone.Data.Catalogue, out _)), at.ToNumerics(), 0f, landed: false);
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 40);
        foreach (int x in Ready(v)) yield return x;
        if (!_a.Body.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: the sleeper can't sit in the {v.Structure.Name}");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        Play.Drive.Controls.Hold(Key.W);
        for (int t = 0; t < 600 && v.Body.InParentVelocity.Length() < 10f; t++) yield return 0;
        _game.Press(Key.C); // cruising
        Play.Drive.Controls.ReleaseAll();
        yield return 0;
        _a.Body.StandUp();
        Int3 door = v.Structure.Devices().First(b => v.Structure.TypeOf(b.block).Id.StartsWith("door")).pos;
        N.Vector3 top = HullTop(v), by = StructureBridge.CellCenter(v.Structure, door) + new N.Vector3(0.5f, -0.45f, 2f);
        _a.Body.PlaceAboard(v, top);
        _b.Body.PlaceAboard(v, by);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        var both = new[] { (Who: _a.Body, Where: "on top"), (Who: _b.Body, Where: "by the door") };
        if (both.Any(o => o.Who.Aboard != v || !o.Who.Body.OnFloor)) throw new InvalidOperationException($"SET-UP MISS: not both on their feet on the {v.Structure.Name} ({_a.Body.Aboard?.Structure.Name ?? "the world"}, {_b.Body.Aboard?.Structure.Name ?? "the world"})");

        Twins twins = _zone.Host.Twins;
        const float Half = 0.3f;
        var crate = new StaticBody3D { Name = "Crate", CollisionLayer = Layers.Props, CollisionMask = 0, Position = at + Vector3.Up * 500f };
        crate.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * Half * 2f } });
        _zone.AddChild(crate);
        // A place that goes along with the ship, where it will have moved to in the coming tick.
        N.Vector3 Along(N.Vector3 own) => v.Body.WorldPoint(own) + v.Body.InParentVelocity * (1f / 60f);
        void Third()
        {
            // In the world, a hand's breadth off its side, at the height of the one on top.
            float side = (v.Structure.Bounds().max.X + 0.5f) * v.Structure.Grid.CellSize + 0.45f;
            if (beside.Body.Aboard != null) Riding.Move(beside.Body.Body, null);
            beside.Body.Body.InParentPosition = Along(new N.Vector3(side, top.Y, top.Z));
            beside.Body.Body.InParentVelocity = v.Body.InParentVelocity;
            beside.Body.Binding.Teleport();
        }

        int spared = twins.Spared, most = 0;
        for (int t = 0; t < 120; t++) { Third(); yield return 0; most = Math.Max(most, twins.Count); }
        spared = twins.Spared - spared;
        float going = v.Body.InParentVelocity.Length();
        Check(spared > 200 && twins.Missed == 0 && most == 0 && going > 5f, $"on a Frigate doing {going:F0} m/s with nothing near but a sleeper of the world's beside it, one search does for the two aboard ({spared} spared in 120 ticks, {twins.Missed} missed, {most} things met)");

        twins.Prove = false; // (as it is played)
        foreach (var (who, where) in both)
        {
            N.Vector3 from = who.Body.InParentPosition, stands = from + new N.Vector3(1.6f, 0.4f, 0f);
            N.Vector3 own = MathX.Unrotate(who.WorldViewFrame, N.Vector3.Transform(N.Vector3.UnitX, v.Body.WorldRotation));
            who.Yaw = MathF.Atan2(-own.X, -own.Z);
            float near = 9f;
            most = 0;
            for (int t = 0; t < 90; t++)
            {
                crate.GlobalTransform = new Transform3D(new Basis(v.Body.WorldRotation.ToGodot()), Along(stands).ToGodot());
                if (who == _a.Body) Play.Drive.Controls.Hold(Key.W, t < 70); // (the local one walks by the keys)
                else who.Legs.Move = t < 70 ? new N.Vector2(0f, -1f) : N.Vector2.Zero;
                yield return 0;
                near = MathF.Min(near, stands.X - who.Body.InParentPosition.X);
                most = Math.Max(most, twins.Count);
            }
            Check(near is > Half + 0.3f and < Half + 0.6f && most > 0 && who.Aboard == v, $"and a loose crate that goes along {where} stops the one {where}, wherever the other is ({near - Half:F2} m from its face at the nearest, their middle; {most} thing met)");
        }

        // Round about both of them, near and off again.
        twins.Prove = true;
        spared = twins.Spared;
        most = 0;
        for (int t = 0; t < 240; t++)
        {
            Third();
            N.Vector3 middle = both[t / 120].Who.Body.InParentPosition + N.Vector3.UnitY * 0.9f;
            float off = 0.8f + 7f * MathF.Abs(MathF.Sin(t * 0.05f)), turn = t * 0.13f;
            crate.GlobalTransform = new Transform3D(new Basis(v.Body.WorldRotation.ToGodot()), Along(middle + new N.Vector3(MathF.Cos(turn) * off, 0f, MathF.Sin(turn) * off)).ToGodot());
            yield return 0;
            most = Math.Max(most, twins.Count);
        }
        Check(twins.Spared > spared && twins.Missed == 0 && most > 0, $"and as it goes round each of them, near and off again, the one search finds whatever either's own does ({twins.Spared - spared} spared, {twins.Missed} missed, {most} thing met)");
        crate.QueueFree();
        beside.Body.PlaceOutside((_zone.Grounds.NaturalAt(_site.X + 30f, _site.Z + 6f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Gone(v)) yield return x;
    }

    /// <summary>Straight for the craft's starboard side, whichever way it goes.</summary>
    void Aim(Vessel v, float side)
    {
        N.Vector3 p = v.Body.FromWorld(_a.Body.Body.WorldPosition);
        Play.Drive.Face(At(v, side + 20f, p.Y + 1.6f, p.Z));
    }

    /// <summary>A spot to stand on top of a craft's hull, out in the open (its own frame), the nearest its middle.</summary>
    static N.Vector3 HullTop(Vessel v)
    {
        Structure s = v.Structure;
        foreach (Int3 p in s.Blocks().Select(b => b.pos).OrderBy(p => p.X * p.X + p.Z * p.Z).ThenByDescending(p => p.Y))
        {
            if (Enumerable.Range(1, 4).Any(n => s.Has(p + new Int3(0, n, 0)))) continue;
            N.Vector3 feet = StructureBridge.CellCenter(s, p) + N.Vector3.UnitY * (s.Grid.CellSize * 0.5f + 0.05f);
            if (!s.Inside.Roofed(feet + N.Vector3.UnitY * 0.9f)) return feet;
        }
        throw new InvalidOperationException($"SET-UP MISS: nowhere to stand on the {s.Name}'s hull");
    }

    // ---- In space ------------------------------------------------------------------------------------------

    /// <summary>Out of the cabin, along the deck, off its end into nothing and back in.</summary>
    IEnumerable<int> OffInSpace(Vessel v)
    {
        string what = v.IsBase ? "a base in space" : "a craft in space";
        GD.Print($"-- {what}: off its deck and back --");
        _b.Body.PlaceAboard(v, new N.Vector3(1f, 0.55f, -1f));
        _a.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, -1f));
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        var inside = new Watch(_b.Body, v);
        var out1 = new Watch(_a.Body, v);
        foreach (int x in Walk(At(v, 0f, 0f, 4f), 0.4f, () => { out1.Tick(); inside.Tick(); })) yield return x;
        Check(_a.Body.Aboard == v && out1.Changes == 0 && out1.Wrong == 0 && _a.Body.Body.OnFloor && !_a.Body.Body.Roofed, $"{what}: out of its cabin onto its open deck its pull holds all the way ({out1}; standing on it {_a.Body.Body.OnFloor}, under its roof {_a.Body.Body.Roofed})");

        var off = new Watch(_a.Body, v);
        float edge = v.Structure.Grid.CellSize * 6.5f;
        bool pulled = false;
        foreach (int x in Walk(At(v, 0f, 0f, 20f), 0.5f, () =>
        {
            off.Tick(p => p.Z - edge);
            inside.Tick();
            pulled |= _a.Body.Aboard == null && _zone.Physics.GravityAt(_a.Body.Body).Length() > 1e-4f;
        }, ticks: 240, done: () =>
        {
            Play.Drive.Face(At(v, 0f, 2.1f, 20f));
            return v.Body.FromWorld(_a.Body.Body.WorldPosition).Z > 10f;
        })) yield return x;
        Check(off.Changes == 1 && off.Wrong == 0 && !pulled && _a.Body.Aboard == null && off.Past < 1.3f && _a.Body.Legs.Floating,
            $"{what}: off its deck's end the pull is gone within a stride of it, on the tick it is no more theirs, no jump needed ({off}; {off.Past:F2} m past the edge; pulled after {pulled}; floating {_a.Body.Legs.Floating})");

        var back = new Watch(_a.Body, v);
        // Up over the deck's level first, then straight in at the cabin's mouth.
        bool level = false;
        foreach (int x in Walk(At(v, 0f, 0f, 0f), 0.6f, () => { back.Tick(); inside.Tick(); }, done: () =>
        {
            level |= v.Body.FromWorld(_a.Body.Body.WorldPosition).Y > 1.2f;
            Play.Drive.Face(level ? At(v, 0f, 2.6f, 0f) : At(v, 0f, 6f, 9f));
            return _a.Body.Aboard == v && _a.Body.Body.OnFloor;
        })) yield return x;
        Check(back.Changes == 1 && back.Wrong == 0 && _a.Body.Aboard == v && _a.Body.Body.OnFloor, $"{what}: floated back in they are its own, once, and stand on its floor ({back}; on it {_a.Body.Body.OnFloor}, at {v.Body.FromWorld(_a.Body.Body.WorldPosition):F1})");
        Check(MathF.Max(off.Skip, back.Skip) < 0.12f && MathF.Max(off.Turn, back.Turn) < 6f, $"{what}: nothing jumps in their eyes either way ({MathF.Max(off.Skip, back.Skip) * 100f:F1} cm, {MathF.Max(off.Turn, back.Turn):F1}°)");
        Check(inside.Changes == 0 && inside.Wrong == 0 && _b.Body.Aboard == v, $"{what}: the sleeper in its cabin stays its own, under its pull, all the while ({inside})");
        foreach (int x in Resting(v, what)) yield return x;
        foreach (int x in Waking(v, what)) yield return x;
    }
}
