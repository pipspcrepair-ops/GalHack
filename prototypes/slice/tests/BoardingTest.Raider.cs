using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Arms;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// An armed raider after a sleeper on and off a base (Planning, 27 Dec): whose child a sleeper is says who can come at them (<see cref="Player.Survivor.Afoot"/>),
/// and what lives in the world is told of no change of it. The raider starts in the open 36 m or so off a base's room, awake and hostile, and is told of nobody. The
/// sleeper stands on the deck, in the base's one room with its door open, and back on the ground, walking between them by the keys.
/// </summary>
public partial class BoardingTest
{
    /// <summary>Where the sleeper stands on the base, m along its own line out: in the room, and on the deck.</summary>
    const float InRoom = -1f, OnDeck = 3.5f;

    /// <summary>
    /// How far off the room, the farthest place, it is set down at most, m, and as a share of how far it sees (40 m by day, most of them). Past its sight it forgets whom
    /// it is shooting at 8 s after it last knew of them, for a quarter of a second, and does the same to one on bare ground with no base there (dune 3286224237595469311).
    /// </summary>
    const float RaiderOff = 40f, OfItsSight = 0.9f;

    /// <summary>What the raider did while the sleeper stood in one place.</summary>
    sealed class Stood
    {
        public string Where;
        public int Shots, Hits, Dropped, Ticks, First = -1;
        public float Near = float.MaxValue, Far;
        public override string ToString() => $"{Shots} rounds, {Hits} hits, the first round after {(First < 0 ? "never" : $"{First / 60f:F1} s")} of {Ticks / 60f:F0}, {Near:F0} to {Far:F0} m off, {Dropped} bursts dropped with its rifle not come round";
    }

    IEnumerable<int> Hunted()
    {
        GD.Print("-- an armed raider after a sleeper on and off a base --");
        (Vector3 site, Vector3 way) = RaidersGround();
        foreach (int x in StandAt(_game, site)) yield return x;
        GD.Print($"  (set-up: {Playthrough.Clearing(_zone, site, 60f)} trees and boulders felled round {site})");
        // The other sleeper behind the base, further off than a band looks (60 m).
        Vector3 away = site - way * 40f;
        _b.Body.PlaceOutside((_zone.Grounds.NaturalAt(away.X, away.Z) + Vector3.Up * 0.2f).ToNumerics());
        Structure plan = Plan("Raided base", 2, 5, floor: true, fixedOne: true);
        Block door = Building.Make(plan, plan.Catalogue.Type("door-plain-3x3x1"));
        Int3 hung = Enumerable.Range(0, 9).Select(k => new Int3(k % 3 - 1, 1 + k / 3, 1)).FirstOrDefault(p => Building.Place(plan, p, door, Claim.None) == PlaceError.None);
        if (!plan.Has(new Int3(0, 1, 1))) throw new InvalidOperationException("SET-UP MISS: no door in the raided base's front");
        Building.Toggle(plan, hung);
        Vessel v = Put(plan, site, true, turned: MathF.Atan2(way.X, way.Z));
        foreach (int x in Ready(v)) yield return x;
        if (At(v, 0f, 0f, 10f).DistanceTo(site + way * 10f) > 2f) throw new InvalidOperationException("SET-UP MISS: the base doesn't face the raider's ground");
        _a.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, OnDeck));
        foreach (int x in WildlifeHere(_game)) yield return x;
        foreach (int x in Harness.Noon(_zone, site)) yield return x;

        WildlifePatch patch = _zone.Wildlife;
        WildSim sim = patch.Sim;
        ITarget you = _a.Target;
        Creature raider = PutRaider(patch, sim, _a.Body.WorldFeet, way, out float from);
        Party band = raider.Herd.Party;
        ArmsHost arms = _zone.Arms;
        var stood = new Stood();
        int sawAfter = -1, ticks = 0, lost = 0, changes = 0;
        GalHack.Physics.Body held = _a.Body.Body.Frame;
        string lostAt = "";
        void Fired(object who, Vector3 muzzle)
        {
            if (who != raider) return;
            stood.Shots++;
            if (stood.First < 0) stood.First = stood.Ticks;
        }
        void Struck(GalHack.Arms.HitKind kind, object who, float much) { if (who == _a) stood.Hits++; }
        int dropped = arms.People.Dropped, before = dropped;
        void Each()
        {
            // (TEST: turned to face them when it first comes to stand, and again whenever a burst is dropped: a raider whose body stands turned well away never
            // brings its rifle round, which is T7.44's to mend. How often is printed.)
            if (arms.People.Dropped > dropped) Turn(raider, you);
            dropped = arms.People.Dropped;
            // Nobody else about, and it never runs out (TEST: a run's worth of rounds).
            for (int i = 0; i < patch.SimCount; i++)
                foreach (Creature c in patch.SimAt(i, out _).Creatures.ToList()) if (c != raider && !c.Removed) patch.SimAt(i, out _).Remove(c);
            if (arms.People.KitOf(raider) is { } kit && kit.Clip.Items < 1) kit.Clip.Items = 2;
            float off = WildSim.Flat(patch.FromPatch(raider.Position) - _a.Body.WorldFeet).Length();
            (stood.Near, stood.Far) = (MathF.Min(stood.Near, off), MathF.Max(stood.Far, off));
            stood.Ticks++;
            ticks++;
            if (_a.Body.Body.Frame != held) { changes++; held = _a.Body.Body.Frame; }
            bool after = band.Foe == you;
            if (after && sawAfter < 0) sawAfter = ticks;
            if (sawAfter < 0 || after) return;
            if (lost++ == 0) lostAt = $" (first after it had been {stood.Where}, {stood.Ticks / 60f:F1} s, the sleeper held by {held?.Label ?? "the world"}, at {v.Body.FromWorld(_a.Body.Body.WorldPosition):F1} of the base, {off:F0} m off, attackable {you.Attackable}, dead {_a.Suit.Dead}; it {raider.State}, {(raider.Noticed == you ? "aware of them" : "not aware of them")}, {(raider.GaveUpOn == you ? $"having given up on them {sim.Time - raider.GaveUpAt:F1} s ago" : "not having given up")}, last knew of them {sim.Time - band.FoeSeen:F1} s ago; the band {band.Mood})";
        }
        arms.OtherFired += Fired;
        arms.Dealt += Struck;
        patch.Frozen = false;
        // It stands where it is set down till it has seen them; then three places, some seconds in each, till it has hit them there.
        stood.Where = "on the deck";
        Vector3 spot = raider.Position;
        for (int t = 0; t < 60 * 20 && sawAfter < 0; t++)
        {
            Each();
            (raider.Position, raider.Velocity) = (spot, Vector3.Zero);
            Turn(raider, you);
            yield return 0;
        }
        Check(sawAfter >= 0, $"an armed raider set down {from:F0} m off a base sees the sleeper on its deck and is after them ({(sawAfter < 0 ? $"not in {ticks / 60f:F0} s" : $"after {sawAfter / 60f:F1} s")}; it {raider.State}, the band {band.Mood}, {(patch.SightClear(patch.FromPatch(raider.Position) + Vector3.Up * 1.5f, _a.Body.WorldEye()) ? "a clear line" : "no clear line")} between them, you attackable {you.Attackable})");
        var all = new List<Stood>();
        foreach (var (where, to) in new[] { ("on a base's deck", Vector3.Zero), ("in its room, the door open", At(v, 0f, 0f, InRoom)), ("back on the ground outside", At(v, 0f, 0f, 9.5f)) })
        {
            if (to != Vector3.Zero) foreach (int x in Walk(to, 0.4f, Each)) yield return x;
            stood = new Stood { Where = where };
            all.Add(stood);
            before = arms.People.Dropped;
            Turn(raider, you);
            bool looked = false;
            for (int t = 0; t < 60 * 30 && !(stood.Shots >= 6 && stood.Hits >= 1 && t > 240); t++)
            {
                Each();
                yield return 0;
                if (looked || stood.Hits < 1 || all.Count > 2) continue;
                looked = true;
                foreach (int x in Look(patch, raider, all.Count == 1 ? "raider-deck" : "raider-room", Each)) yield return x;
            }
            stood.Dropped = arms.People.Dropped - before;
            Check(stood.Shots > 0 && stood.Hits > 0, $"{where}: a raider after a sleeper there fires at them, and hits ({stood})");
        }
        foreach (int x in Walk(At(v, 0f, 0f, OnDeck), 0.4f, Each)) yield return x;
        Check(sawAfter >= 0 && lost == 0 && changes >= 2, $"and it keeps them for its target as they step off the base and back on ({changes} changes of what holds them, {lost} ticks of {ticks} with another target or none{lostAt})");
        arms.OtherFired -= Fired;
        arms.Dealt -= Struck;
        patch.Frozen = true;
        sim.Remove(raider);
        foreach (int x in Gone(v)) yield return x;
    }

    /// <summary>
    /// A flat spot for a base, and a way out from it over which a person can see and walk 44 m: dry, no step steeper than a slope walked up, no rise into a line
    /// from the far end to the ground before the base, and level with it: from much below, the deck's own edge is in the line to one in the room (volcanic
    /// 4629459454303739985, 7 m below). None within reach is a set-up miss.
    /// </summary>
    (Vector3 Site, Vector3 Way) RaidersGround()
    {
        const float Step = 2f, End = RaiderOff + 4f, Level = 2f;
        for (int i = 0; i < 12; i++)
        {
            Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 70f + 40f * i, (float)Rolled.NextDouble() * MathF.Tau, span: 16f);
            int first = Rolled.Next(24);
            for (int k = 0; k < 24; k++)
            {
                float a = (first + k) * MathF.Tau / 24f;
                Vector3 way = new(MathF.Sin(a), 0f, MathF.Cos(a));
                float High(float far) => _zone.Grounds.Natural(site.X + way.X * far, site.Z + way.Z * far);
                float eye = High(End) + 1.4f, was = High(6f), level = High(0f);
                bool open = true;
                for (float far = 6f; far <= End && open; far += Step)
                {
                    float y = High(far);
                    open = y > 1f && MathF.Abs(y - was) < Step * 0.6f && MathF.Abs(y - level) < Level && _zone.Water?.LiquidAt(site.X + way.X * far, site.Z + way.Z * far, out _) != true && _zone.Places.PlaceAt(site + way * far + Vector3.Up * (y - site.Y)) == null;
                    // (The lowest line looked along: to the chest of one standing on the ground 9.5 m out; those to the deck and the room pass over it.)
                    float chest = High(9.5f) + 1.1f;
                    if (far > 9.5f) open &= y < Mathf.Lerp(chest, eye, (far - 9.5f) / (End - 9.5f)) - 0.4f;
                    was = y;
                }
                if (open) return (site, way);
            }
        }
        throw new InvalidOperationException("SET-UP MISS: no flat spot of twelve has 44 m of open, dry, level ground to one side");
    }

    /// <summary>One raider with a rifle, a band of its own, hostile, awake, facing the sleeper, told of nobody.</summary>
    Creature PutRaider(WildlifePatch patch, WildSim sim, Vector3 feet, Vector3 way, out float off)
    {
        Species kind = _game.Surface.Wildlife.Life.People.Person((ulong)Rolled.NextInt64(), PersonRole.Raider, Occupancy.Raider); // (a moon may have no people of its own)
        kind.Figure.Prop = "rifle";
        off = MathF.Min(RaiderOff, kind.Stats.Perception * OfItsSight) - (OnDeck - InRoom); // (from the deck)
        Vector3 at = feet + way * off, local = patch.PatchLocal(_zone.Grounds.NaturalAt(at.X, at.Z));
        var herd = new Herd { Home = local, Goal = local, Center = local, Spread = 3f, Party = Party.Roll(kind, (ulong)Rolled.NextInt64()) };
        herd.Party.Temper.Stance = Stance.Hostile;
        sim.Herds.Add(herd);
        Creature c = sim.Spawn(kind, local, herd);
        c.Nerve = 1f; // (one with the nerve to fight)
        Turn(c, _a.Target);
        GD.Print($"  (set-up: a hostile raider with a rifle {off:F0} m off the sleeper on the deck, facing them, {kind.Figure.Height:F2} m tall, sees {c.Stats.Perception:F0} m by day)");
        return c;
    }

    static void Turn(Creature c, ITarget to)
    {
        Vector3 way = to.Position - c.Position;
        c.Yaw = MathF.Atan2(-way.X, -way.Z);
    }

    /// <summary>With -Window: the raider from behind its shoulder, the sleeper it is after ahead, saved as a picture.</summary>
    IEnumerable<int> Look(WildlifePatch patch, Creature raider, string name, Action each)
    {
        if (FailShots == null) yield break;
        Camera3D was = GetViewport().GetCamera3D();
        var cam = new Camera3D { Fov = 30f, Far = 2000f };
        AddChild(cam);
        for (int i = 0; i < 8; i++)
        {
            Vector3 at = patch.FromPatch(raider.Position), to = _a.Body.WorldEye(), way = WildSim.Flat(to - at).Normalized();
            cam.LookAtFromPosition(at - way * 7f + way.Cross(Vector3.Up) * 1f + Vector3.Up * 2f, to);
            cam.MakeCurrent();
            each();
            yield return 0;
        }
        Shot(name);
        was?.MakeCurrent();
        cam.QueueFree();
    }
}
