using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>Two craft nose to nose, one flown at the other: what holds each of them (a deck of its own, the same deck, the ground) changes nothing of it.</summary>
public partial class EdgeTest
{
    IEnumerable<int> Decks()
    {
        foreach (var (name, second) in new[] { ("shuttle", "on a deck of its own"), ("shuttle", "on the same deck"), ("shuttle", "on the ground"), ("rover", "on a pad of its own") })
        {
            Structure one = Legless(name), two = Legless(name);
            float front = -one.Bounds().min.Z + 0.5f;
            const float Gap = 1.5f;
            float apart = 2f * front + Gap;
            int half = Math.Min(6, (int)front - 2); // (its nose stands out over the edge)
            Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 40f), way = Vector3.Forward.Rotated(Vector3.Up, Rolled.NextSingle() * Mathf.Tau), mid = at + way * apart * 0.5f, there = at + way * apart;
            foreach (int x in StandAt(_game, mid + way.Cross(Vector3.Up) * 26f)) yield return x;
            Playthrough.Clearing(Zone, mid, apart + 14f);
            float ground = High(mid, apart + 6f), top = ground + 0.6f;
            var decks = new List<Vessel>();
            if (second == "on the same deck") decks.Add(Deck(mid, top, (int)(apart / 2f) + half, 5, HeadingOf(way)));
            else decks.Add(Deck(at, top, half, 6, HeadingOf(way)));
            if (second.EndsWith("of its own")) decks.Add(Deck(there, top, half, 6, HeadingOf(way)));
            Vessel other = null, v = null;
            foreach (int x in OnDeck(two, there, second == "on the ground" ? ground : top, -way, s => other = s, seated: false)) yield return x;
            foreach (int x in Play.Drive.Wait(400)) yield return x; // (parked a while, its seat empty: nothing waits for it any more)
            foreach (int x in OnDeck(one, at, top, way, s => v = s)) yield return x;
            Body holds = v.Body.Frame, its = other.Body.Frame;
            bool staged = holds == decks[0].Body && (second == "on the same deck" ? its == holds : second == "on the ground" ? its == null : its == decks[1].Body);
            if (!staged) Fail($"SET-UP MISS: two craft nose to nose, the other {second}: {v.Name} is held by {holds?.Label ?? "the world"} {holds?.Id}, the other by {its?.Label ?? "the world"} {its?.Id}");
            if (name != "rover") Hang(v); // (a rover floats already)
            N.Vector3 from = v.Body.WorldCenterOfMass, was = other.Body.WorldCenterOfMass;
            int held = 0, ticks = 0, brushed = 0;
            float most = 0f;
            float rose = 0f, aside = 0f;
            for (; ticks < 360 && N.Vector3.Distance(v.Body.WorldCenterOfMass, from) < 6f; ticks++)
            {
                Play.Drive.Pilot.Creep(v, from.ToGodot() + way * 9f, true);
                yield return 0;
                if (v.Body.Frame != null) held++;
                if (v.Body.Frame == other.Body && !Over(v, other)) brushed++;
                most = MathF.Max(most, Overlap.Deep(v, other));
                Vector3 off = (v.Body.WorldCenterOfMass - from).ToGodot();
                (rose, aside) = (MathF.Max(rose, off.Y), MathF.Max(aside, MathF.Abs(off.Dot(way.Cross(Vector3.Up)))));
            }
            _game.Controls.ReleaseAll();
            float went = N.Vector3.Distance(v.Body.WorldCenterOfMass, from), pushed = N.Vector3.Distance(other.Body.WorldCenterOfMass, was);
            Check(staged && most < 0.05f && went > Gap - 0.3f, $"two craft nose to nose, the other {second}, and one flown at it: it comes up against it and never into it ({name}s {Gap:F1} m apart; went {went:F1} m on in {ticks / 60f:F1} s, "
                + $"held {held} of {ticks} ticks; {most * 100f:F1} cm in it at the most; the other pushed {pushed:F2} m; it rose {rose:F2} m and went {aside:F2} aside)");
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside((mid + way.Cross(Vector3.Up) * 26f + Vector3.Up * 2f).ToNumerics());
            Zone.Remove(v);
            Zone.Remove(other);
            foreach (Vessel d in decks) Zone.Remove(d);
            Check(staged && brushed == 0, $"and flown over the other's nose it is never that one's while its middle is not over it ({name}s, the other {second}: {brushed} of {ticks} ticks)");
            foreach (int x in Play.Drive.Wait(20)) yield return x;
        }
    }

    /// <summary>A hovercraft on a pad and another craft parked on one of its own beside it, their noses out over the edge: turned at that, it comes up against it, or rides up over one lower than it hovers.</summary>
    IEnumerable<int> Pads()
    {
        foreach (var (parked, higher) in new[] { ("shuttle", 2.5f), ("rover", 2.5f), ("rover", 0f) }) // (a rover floats 2.5 m over its pad: over what is parked level with it, and at what stands that much higher)
        {
            Structure one = Legless("rover"), two = Legless(parked);
            float Wide(Structure s) => s.Bounds().max.X - s.Bounds().min.X + 1f;
            int Half(Structure s) => Math.Min((int)(Wide(s) / 2f - 0.5f), -s.Bounds().min.Z - 1); // (a metre of its nose out over the edge at the least)
            float apart = (Wide(one) + Wide(two)) / 2f + 1f;
            Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 30f), way = Vector3.Forward.Rotated(Vector3.Up, Rolled.NextSingle() * Mathf.Tau), side = way.Cross(Vector3.Up), there = at + side * apart, mid = at + side * apart * 0.5f;
            foreach (int x in StandAt(_game, mid - way * 24f)) yield return x;
            Playthrough.Clearing(Zone, mid, apart + 14f);
            float ground = High(mid, apart + 8f), top = ground + 0.6f;
            Vessel pad = Deck(at, top, Half(one), 6, HeadingOf(way)), beside = Deck(there, top + higher, Half(two), 6 + Mathf.CeilToInt(higher), HeadingOf(way)), other = null, v = null;
            foreach (int x in OnDeck(two, there, top + higher, way, s => other = s, seated: false)) yield return x;
            foreach (int x in Play.Drive.Wait(400)) yield return x; // (parked a while, its seat empty: nothing waits for it any more)
            foreach (int x in OnDeck(one, at, top, way, s => v = s)) yield return x;
            bool staged = v.Body.Frame == pad.Body && other.Body.Frame == beside.Body && Overlap.Deep(v, other) < 0.05f;
            if (!staged) Fail($"SET-UP MISS: a rover and a {parked} side by side: held by {v.Body.Frame?.Label ?? "the world"} and {other.Body.Frame?.Label ?? "the world"}, {Overlap.Deep(v, other) * 100f:F1} cm in it");
            N.Vector3 from = v.Body.WorldCenterOfMass, was = other.Body.WorldCenterOfMass;
            int held = 0, ticks = 0;
            float turned = 0f, rose = 0f, most = 0f;
            for (; ticks < 300; ticks++)
            {
                // (A touch on the stick starts a parked one: a little on, as much back, and round.)
                _game.Controls.Hold(Key.W, ticks < 6);
                _game.Controls.Hold(Key.S, ticks is >= 6 and < 12);
                Play.Drive.Pilot.Aim(v, side, Vector3.Up);
                yield return 0;
                if (v.Body.Frame != null) held++;
                most = MathF.Max(most, Overlap.Deep(v, other));
                turned = MathF.Max(turned, Mathf.RadToDeg(way.AngleTo(MathX.Forward(v.Body.WorldRotation).ToGodot())));
                rose = MathF.Max(rose, v.Body.WorldCenterOfMass.Y - from.Y);
            }
            _game.Controls.ReleaseAll();
            Check(staged && most < 0.05f && turned > 5f, $"a hovercraft on a pad, turned at what is parked on a pad of its own beside it: it comes up against it or rides up over it, and never into it (a rover at a {parked}, 1 m between them, its pad {higher:F1} m the higher, their noses out over the edge; "
                + $"turned {turned:F0} degrees in {ticks / 60f:F0} s, held {held} of {ticks} ticks; {most * 100f:F1} cm in it at the most; the other pushed {N.Vector3.Distance(other.Body.WorldCenterOfMass, was):F2} m; it rose {rose:F2} m)");
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside((mid - way * 24f + Vector3.Up * 2f).ToNumerics());
            foreach (Vessel gone in new[] { v, other, pad, beside }) Zone.Remove(gone);
            foreach (int x in Play.Drive.Wait(20)) yield return x;
        }
    }

    /// <summary>Whether the middle of the one is over the other, in its own axes: it could stand on it there.</summary>
    static bool Over(Vessel v, Vessel other)
    {
        N.Vector3 middle = other.Body.FromWorld(v.Body.WorldCenterOfMass);
        Aabb box = other.HullShapes.Bounds;
        return middle.X > box.Position.X && middle.X < box.End.X && middle.Z > box.Position.Z && middle.Z < box.End.Z;
    }

    Structure Legless(string name)
    {
        Structure s = TestRows.Ours(Blueprint.Load(System.IO.File.ReadAllText(GameData.Own($"data/blueprints/{name}.gbp")), Zone.Data.Catalogue, out _));
        Bare(s);
        return s;
    }
}
