using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// A loose body's crash, by the rules alone (T4.8): the engine stops a wreck over several ticks and names no more than four of its contacts
/// on each, so what a crash costs may not hang on how many ticks it took, on which faces were named, or on whether a last corner came down.
/// The blows are those of WreckFallTest on lava_ocean 3833674098237439972 (23 Dec), where one and the same fall came to 16.2 or to 12.0.
/// </summary>
public partial class PhysicsTest
{
    /// <summary>One tick's blow: the speed it took, the face the engine named, and how many ticks after the last one, touching the thing all that while or clear of it.</summary>
    readonly record struct Blow(N.Vector3 Lost, N.Vector3 Face, int After = 0, bool Touching = false);

    /// <summary>A hull that writes down where each share of the harm fell.</summary>
    sealed class Hull : ILocatedDamageSink
    {
        public readonly List<(float Harm, N.Vector3 Into)> Struck = new();
        public float Take(Body body, float raw) => raw;
        public float TakeAt(Body body, float raw, N.Vector3 point, N.Vector3 into) { Struck.Add((raw, into)); return raw; }
    }

    static readonly N.Vector3 Floor = N.Vector3.UnitY, Side = N.Vector3.Normalize(new N.Vector3(-1f, 0.07f, -0.01f)), Wall = -N.Vector3.UnitX;

    /// <summary>The harm a wreck of 30 t (or so many) takes that comes in at <paramref name="coming"/> and is given these blows, falling at <paramref name="pull"/> m/s² between them.</summary>
    static float Crash(N.Vector3 coming, float pull, float tonnes, params Blow[] blows) => Crash(null, coming, pull, tonnes, blows);

    static float Crash(Hull hull, N.Vector3 coming, float pull, float tonnes, params Blow[] blows)
    {
        var w = new PhysicsWorld(Played);
        Body wreck = w.Register(new BodySpec { Kind = BodyKind.Wreck, Motion = Motion.Free, Mass = tonnes * 1000f, Velocity = coming, Label = "wreck" });
        wreck.DamageSink = hull;
        wreck.InParentComing = coming;
        foreach (Blow b in blows)
        {
            for (int t = 0; t < b.After; t++)
            {
                w.BeginTick();
                if (b.Touching) w.StillTouches(wreck, null);
                w.EndTick(Dt);
                wreck.InParentComing -= N.Vector3.UnitY * pull * Dt;
            }
            w.BeginTick();
            w.FreeBodyImpact(wreck, b.Lost, new[] { new Contact(-b.Face * 2f, b.Face, null, Surface.Ground, Push: 1f) });
            w.EndTick(Dt);
            wreck.InParentComing += b.Lost;
        }
        return wreck.Damage;
    }

    static float Crash(N.Vector3 coming, params Blow[] blows) => Crash(coming, 0f, 30f, blows);

    /// <summary>One tick of one loose body on another, both of so many tonnes: how fast each came down and was thrown up, m/s, and whether the upper was asked first. The harm each took from it.</summary>
    static (float Upper, float Lower) Two((float Tonnes, float Coming, float Blow) upper, (float Tonnes, float Coming, float Blow) lower, bool upperFirst = true, Motion lowerIs = Motion.Free)
    {
        var w = new PhysicsWorld(Played);
        Body Loose((float Tonnes, float Coming, float Blow) b, string name, Motion moves) => w.Register(new BodySpec { Kind = moves == Motion.Free ? BodyKind.Wreck : BodyKind.Vessel, Motion = moves, Mass = b.Tonnes * 1000f, Label = name });
        Body a = Loose(upper, "upper", Motion.Free), under = Loose(lower, "lower", lowerIs);
        (a.InParentComing, a.InParentBlow, under.InParentComing, under.InParentBlow) = (-Floor * upper.Coming, Floor * upper.Blow, -Floor * lower.Coming, Floor * lower.Blow);
        w.BeginTick();
        foreach (Body b in upperFirst ? new[] { a, under } : new[] { under, a })
            if (b.InParentBlow.Length() > Played.Contacts.EventSpeed) // (as the engine's side asks: PhysicsHost, FreeBinding.Strike)
                w.FreeBodyImpact(b, b.InParentBlow, new[] { b == a ? new Contact(default, Floor, under, Surface.Body, Push: 1f) : new Contact(default, -Floor, a, Surface.Body, Push: 1f) });
        w.EndTick(Dt);
        return (a.Damage, under.Damage);
    }

    void CrashChecks()
    {
        static float One(float speed) => Impacts.Damage(30000f, speed, Played.Contacts, BodyKind.Wreck);
        static bool Near(float a, float b, float share = 0.01f) => MathF.Abs(a - b) <= share * b + 0.001f;
        N.Vector3 up = N.Vector3.UnitY, down = up * -30.9f;
        float whole = One(30.9f);

        // The fall as it was recorded: each of its three ticks named as the floor or as a side of the wreck's, and its third touch never coming.
        N.Vector3[] lost = { new(0f, 7.1f, -0.3f), new(0.4f, 20.6f, 0.8f), new(-2.2f, 3.4f, 0f) };
        var named = Enumerable.Range(0, 8).Select(k => (Name: string.Concat(Enumerable.Range(0, 3).Select(i => (k >> i & 1) == 0 ? "F" : "s")),
            Harm: Crash(down, lost.Select((l, i) => new Blow(l, (k >> i & 1) == 0 ? Floor : Side)).ToArray()))).ToList();
        Check(named.All(n => Near(n.Harm, whole, 0.05f)), $"a wreck's crash costs what one hit at the speed it came in at does, whichever face is named on each of its ticks: {whole:F1}; " +
            string.Join(", ", named.Select(n => $"{n.Name} {n.Harm:F1}")));
        float two = Crash(down, new Blow(lost[0], Floor), new Blow(lost[1], Floor));
        Check(Near(two, whole, 0.05f), $"and as much when its last corner never strikes, but rocks down: {two:F1}");

        // Spread over any number of ticks; tipped, its far end landing after so many with the near one still on the ground.
        var spread = new[] { 1, 2, 3, 5 }.Select(k => Crash(down, Enumerable.Repeat(new Blow(-down / k, Floor), k).ToArray())).ToList();
        Check(spread.All(h => Near(h, whole)), $"and however many ticks it is spread over: {string.Join(", ", spread.Select(h => $"{h:F1}"))} in 1, 2, 3 and 5");
        var tipped = new[] { 3, 8, 13 }.Select(t => Crash(down, new Blow(-down * 0.25f, Floor), new Blow(-down * 0.75f, Floor, t, Touching: true))).ToList();
        Check(tipped.All(h => Near(h, whole)), $"and when it comes down on one end and the other follows: {string.Join(", ", tipped.Select(h => $"{h:F1}"))}, 3, 8 and 13 ticks after (10, 25 and 45 degrees)");

        // As volcanic 717812569480419045 gave it, tipped 42 degrees: its first corner breaks off, and it touches nothing for 11 ticks, still coming down at 13 m/s and more.
        float crumpled = Crash(down, 10f, 30f, new(up * 12.4f, Floor), new(up * 4.8f, Floor), new(up * 6.4f, Floor, 11), new(up * 5.6f, Floor, 4), new(up * 5.2f, Floor, 4));
        Check(Near(crumpled, whole, 0.05f), $"and when its first corner crumples, and it comes on clear of the ground for a while: {crumpled:F1}");
        float bigger = Crash(down, 0f, 30f, Enumerable.Range(0, 10).Select(k => new Blow(up * 3.09f, Floor, k == 0 ? 0 : 12, Touching: true)).ToArray());
        Check(Near(bigger, whole), $"and when it is long, and takes two seconds to come down its own length: {bigger:F1}");
        float past = Crash(down, 0f, 30f, new Blow(up * 10f, Floor), new Blow(up * 20.9f, Floor, 40));
        Check(Near(past, One(MathF.Sqrt(30.9f * 30.9f - 20.9f * 20.9f)) + One(20.9f)), $"but one that breaks a corner off on a ledge and falls on past it for more than half a second has hit twice: {past:F1}");

        // A slide: friction takes 0.8 of what the ground does, and none of that is harm.
        float slide = Crash(new N.Vector3(40f, -7.5f, 0f), new Blow(new N.Vector3(-6f, 7.5f, 0f), Floor)), graze = Crash(new N.Vector3(40f, -12f, 0f), new Blow(new N.Vector3(-9.6f, 12f, 0f), Floor));
        Check(slide == 0f && Near(graze, One(12f)), $"a slide at 40 m/s costs only what goes into the ground: {slide:F2} coming down at 7.5 m/s, {graze:F2} at 12, one hit at 12 being {One(12f):F2}");

        // Two faces at once.
        N.Vector3 aslant = new(20f, -30f, 0f);
        var hull = new Hull();
        float both = Crash(hull, aslant, 0f, 30f, new Blow(up * 30f, Floor), new Blow(Wall * 20f, Wall));
        float below = hull.Struck.Where(h => h.Into.Y > 0.7f).Sum(h => h.Harm), beside = hull.Struck.Where(h => h.Into.X < -0.7f).Sum(h => h.Harm);
        Check(both > One(30f) + One(20f) - 0.01f && both < One(aslant.Length()) + 0.01f,
            $"the ground and a wall together cost no less than each by itself and no more than one hit at its whole speed: {both:F1}, against {One(30f) + One(20f):F1} and {One(aslant.Length()):F1}");

        Check(below > One(30f) - 0.01f && beside > One(20f) && Near(below + beside, both), $"and each side that struck takes its share of it: {below:F1} from below, {beside:F1} from the wall");

        // Under the safe speed nothing, though its own spin gives some of the speed back to be lost again.
        float crate = Crash(up * -7.4f, 0f, 1f, new Blow(up * 5f, Floor), new Blow(new N.Vector3(-3f, 0.5f, 0f), Side), new Blow(up * 6f, Floor));
        Check(crate == 0f, $"a crate that comes in under the safe speed is none the worse, however its spin throws it about: {crate:F3}");

        // It has left what it struck: a bounce, a cliff's face and then the ground below it, a ledge.
        float low = Crash(down, 10f, 30f, new Blow(up * 20f, Floor), new Blow(up * 13.9f, Floor), new Blow(up * 3f, Floor, 36));
        float high = Crash(down, 10f, 30f, new Blow(up * 20f, Floor), new Blow(up * 25.9f, Floor), new Blow(up * 15f, Floor, 180));
        Check(Near(low, whole) && Near(high, whole + One(15f)),
            $"a wreck that bounces and comes down again has hit twice, each landing by its own speed: {low:F2} coming down again at 3 m/s, {high:F2} at 15, against {whole:F2} and {whole + One(15f):F2}");
        float cliff = Crash(new N.Vector3(25f, 0f, 0f), 10f, 30f, new Blow(Wall * 25f, Wall), new Blow(up * 20f, Floor, 120));
        Check(Near(cliff, One(25f) + One(20f)), $"so has one that strikes a cliff's face and falls clear of it to the ground: {cliff:F2}, against {One(25f):F2} and {One(20f):F2}");
        // One that clips a cliff's edge and comes on past it, the ground a third of a second below or two thirds: the same two hits either way.
        float[] clipped = new[] { 20, 40 }.Select(t => Crash(new N.Vector3(20f, -20f, 0f), new Blow(Wall * 8f, Wall), new Blow(up * 20f, Floor, t))).ToArray();
        Check(clipped.All(h => Near(h, One(16f) + One(20f))), $"and one that clips a cliff's edge, however soon it meets the ground below: {string.Join(" and ", clipped.Select(h => $"{h:F2}"))}, against {One(16f):F2} and {One(20f):F2}");
        float ledge = Crash(up * -20f, 10f, 30f, new Blow(up * 20f, Floor), new Blow(up * 20f, Floor, 120));
        Check(Near(ledge, 2f * One(20f)), $"and one that slides off a ledge onto the lower ground: {ledge:F2}, against twice {One(20f):F2}");

        // Lying there it is rattled about, 2.5 m/s lost and got back every twentieth of a second for eight seconds (a pull of 75 m/s²): nothing.
        const float pull = 75f;
        Blow rattle = new(up * 2.5f, Floor, 2, Touching: true);
        float lying = Crash(up * -2.5f, pull, 30f, Enumerable.Repeat(rattle, 160).ToArray()), landed = Crash(down, pull, 30f, Enumerable.Repeat(rattle, 160).Prepend(new Blow(-down, Floor)).ToArray());
        Check(lying == 0f && Near(landed, whole), $"one that lies there rattling takes nothing more: {lying:F3} of itself, {landed:F2} after a landing worth {whole:F2}");

        // It scrapes on along the ground, touching it all the way, and a second later meets a wall.
        float scraped = Crash(new N.Vector3(20f, -30.9f, 0f), pull, 30f, Enumerable.Repeat(rattle, 20).Prepend(new Blow(-down, Floor)).Append(new Blow(Wall * 20f, Wall, 2, Touching: true)).ToArray());
        Check(scraped > whole + One(20f) - 0.05f && scraped < whole + One(20.5f),
            $"and one that scrapes along the ground for a second and then meets a wall takes the wall's harm too: {scraped:F2}, against {whole:F2} and {One(20f):F2}");

        // Two loose ones. A pair alone trades what each loses; with the ground under them the lower one hardly moves, and all the upper one loses goes through it.
        static float Pair(float a, float b, float speed) => Impacts.Damage(Impacts.ReducedMass(a * 1000f, b * 1000f), speed, Played.Contacts, BodyKind.Wreck);
        var air = new[] { true, false }.Select(first => Two((30f, 30f, 15f), (30f, 0f, -15f), first)).Append(Two((30f, 30f, 2.5f), (2.7272727f, 0f, -27.5f))).ToList();
        Check(air.Take(2).All(h => Near(h.Upper, Pair(30f, 30f, 30f)) && Near(h.Lower, h.Upper)) && Near(air[2].Upper, Pair(30f, 2.7272727f, 30f)) && Near(air[2].Lower, air[2].Upper),
            $"two loose ones that meet in the air are each hurt by the speed between them, whichever is asked first: {string.Join(", ", air.Select(h => $"{h.Upper:F2} and {h.Lower:F2}"))}, against {Pair(30f, 30f, 30f):F2} for two alike and {Pair(30f, 2.7272727f, 30f):F2} for a light one");
        var lies = Two((30f, 30f, 30f), (30f, 0f, 0f));
        Check(Near(lies.Upper, One(30f)) && Near(lies.Lower, Pair(30f, 30f, 30f)), $"one that falls on another lying on the ground is hurt as by the ground, and the other as by a ram: {lies.Upper:F2} and {lies.Lower:F2}, against {One(30f):F2} and {Pair(30f, 30f, 30f):F2}");
        var block = Two((30f, 30.9f, 30.9f), (1.47f, 0f, 0f));
        Check(Near(block.Upper, whole) && Near(block.Lower, Pair(30f, 1.47f, 30.9f)), $"a wreck that comes down on a block it has just lost has struck the ground: {block.Upper:F2}, against {whole:F2}, and the block takes {block.Lower:F2}");
        var falls = Two((30f, 30.9f, 30.9f), (1.47f, 30.9f, 30.9f));
        Check(Near(falls.Upper, whole), $"and so it has when the block fell with it and stopped in the same tick: {falls.Upper:F2}, the block {falls.Lower:F2}");

        var along = Two((30f, 30.9f, 30.9f), (10f, 30.9f, 0f));
        Check(Near(along.Upper, whole) && along.Lower == 0f, $"and one that falls along with it, touching it, is not struck by it when the ground stops it: {along.Lower:F2}, the wreck {along.Upper:F2}");

        // The tick as the engine gave it on fungal 1113720573958692816: two blocks just broken off touch its side, the ground is under it, and no push is named for any.
        var w = new PhysicsWorld(Played);
        Body Falling(float tonnes) => w.Register(new BodySpec { Kind = BodyKind.Wreck, Motion = Motion.Free, Mass = tonnes * 1000f, Label = "wreck" });
        Body wreck = Falling(28f), one = Falling(1.37f), other = Falling(1.47f);
        wreck.InParentComing = new N.Vector3(-1f, -23.4f, -3f);
        one.InParentComing = other.InParentComing = new N.Vector3(-3f, -22.4f, -3.6f);
        w.BeginTick();
        w.FreeBodyImpact(wreck, wreck.InParentBlow = new N.Vector3(-6f, 15.5f, -2.2f), new[] { new Contact(default, -N.Vector3.UnitX, one, Surface.Body),
            new Contact(default, N.Vector3.Normalize(new N.Vector3(-0.03f, 1f, -0.07f)), null, Surface.Ground), new Contact(default, N.Vector3.Normalize(new N.Vector3(-1f, 0f, -1f)), other, Surface.Body) });
        w.EndTick(Dt);
        Check(wreck.Damage > Impacts.Damage(28000f, 15.5f, Played.Contacts, BodyKind.Wreck) && one.Damage == 0f && other.Damage == 0f,
            $"blocks that only touch its side as it lands are not what stopped it: {wreck.Damage:F2} to the wreck, {one.Damage:F2} and {other.Damage:F2} to them");

        // And one that comes down by a parked craft, touching it: the ground stopped it, whatever else it touches.
        w = new PhysicsWorld(Played);
        wreck = Falling(28f);
        Body parked = w.Register(new BodySpec { Kind = BodyKind.Vessel, Motion = Motion.Kinematic, Mass = 30000f, Label = "parked" });
        wreck.InParentComing = new N.Vector3(0f, -20f, 0f);
        w.BeginTick();
        w.FreeBodyImpact(wreck, wreck.InParentBlow = new N.Vector3(0f, 20f, 0f), new[] { new Contact(default, N.Vector3.UnitX, parked, Surface.Body), new Contact(default, N.Vector3.UnitY, null, Surface.Ground) });
        w.EndTick(Dt);
        Check(Near(wreck.Damage, Impacts.Damage(28000f, 20f, Played.Contacts, BodyKind.Wreck)) && parked.Damage == 0f,
            $"nor is a parked craft it comes down beside, touching it: {wreck.Damage:F2} to the wreck, {parked.Damage:F2} to the craft");

        // A crate dropped on a craft: never as if the ground had struck the craft, parked (which no loose thing moves) or a loose hull lying there.
        var onCraft = Two((1f, 20f, 20f), (30f, 0f, 0f), lowerIs: Motion.Kinematic);
        var onHull = Two((1f, 20f, 20f), (30f, 0f, 0f));
        Check(Near(onCraft.Lower, Pair(30f, 1f, 20f)) && Near(onHull.Lower, Pair(30f, 1f, 20f)) && onCraft.Upper <= Impacts.Damage(1000f, 20f, Played.Contacts, BodyKind.Wreck) * 1.001f,
            $"a crate of 1 t dropped on a craft of 30 at 20 m/s hurts it by the crate's weight, not its own: {onCraft.Lower:F3} parked, {onHull.Lower:F3} lying loose; the ground at that speed would be {One(20f):F2}");
    }
}
