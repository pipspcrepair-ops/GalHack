using System.Collections.Generic;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>Whose shield bubbles a line goes through as though they weren't there.</summary>
public enum ShieldsPassed { None, Ours, All }

/// <summary>
/// The shield bubbles up in one world, every structure's alike (F32): what crosses one from outside is that bubble's to take, what
/// starts inside goes out free (owner, 21 Dec: "shots through shields are one way - outgoing passes but incoming doesn't"), a blast
/// outside one harms nothing inside it, and bubbles that touch both burst. Crashes and bodies pass them.
/// </summary>
public sealed class Shields
{
    readonly SurfaceZone _zone;
    readonly List<(Vessel Vessel, ShieldBubble Bubble, Ovaloid At)> _up = new();

    public Shields(SurfaceZone zone) => _zone = zone;

    ShieldShards _shards;

    /// <summary>The zone's bubble shards (<see cref="ShieldShards"/>): one pool, made the first time a bubble bursts.</summary>
    public ShieldShards Shards
    {
        get
        {
            if (_shards == null || !GodotObject.IsInstanceValid(_shards)) _zone.AddChild(_shards = new ShieldShards());
            return _shards;
        }
    }

    /// <summary>A bubble where it stands in its world now.</summary>
    public static Ovaloid At(Vessel v, ShieldBubble b) => new(v.Body.InParentPoint(b.Centre), v.Body.InParentRotation, b.Half);

    /// <summary>A bubble where it stands, at its full size.</summary>
    static Ovaloid Whole(Vessel v, ShieldBubble b) => new(v.Body.InParentPoint(b.Centre), v.Body.InParentRotation, b.Full);

    /// <summary>
    /// After its structures' power, once a tick: two bubbles that touch, on one structure or two, growing or standing, both burst, both
    /// generators fried (owner, 21 Dec: "It's only when the bubbles touch, both would burst a break the shields"). A bubble inside a
    /// bubble is safe ("A bubble inside a bubble is safe"): two that at their full sizes lie one wholly inside the other never burst,
    /// whichever comes up first or grows through the other, as a carrier's round a docked craft's does when both come back after a
    /// brownout. And each one up has its shell to be seen by.
    /// </summary>
    public void Tick()
    {
        _up.Clear();
        foreach (Vessel v in _zone.Vessels)
        {
            if (!v.Power.ShieldUp || !GodotObject.IsInstanceValid(v.Node)) continue;
            foreach (ShieldBubble b in v.Power.Bubbles)
            {
                if (!b.Up) continue;
                _up.Add((v, b, At(v, b)));
                ShellOf(v, b);
            }
        }
        for (int i = 0; i < _up.Count; i++)
            for (int j = i + 1; j < _up.Count; j++)
            {
                if (!_up[i].At.Meets(_up[j].At) || Whole(_up[i].Vessel, _up[i].Bubble).Nested(Whole(_up[j].Vessel, _up[j].Bubble))) continue;
                _up[i].Vessel.Hits.Fry(_up[i].Bubble);
                _up[j].Vessel.Hits.Fry(_up[j].Bubble);
            }
    }

    /// <summary>
    /// The first bubble a line goes into from outside, and how far along: never one of <paramref name="own"/>'s (a structure's own guns
    /// and beams), nor one <paramref name="passed"/> lets by. Its start is outside a moving bubble if it was a tick ago (<paramref name="dt"/>),
    /// so a round a fast ship's bubble sweeps over has met it all the same.
    /// </summary>
    public bool Along(N.Vector3 from, N.Vector3 dir, float reach, Vessel own, ShieldsPassed passed, float dt, out Vessel vessel, out ShieldBubble bubble, out float distance, out N.Vector3 normal)
    {
        (vessel, bubble, distance, normal) = (null, null, reach, default);
        if (passed == ShieldsPassed.All) return false;
        N.Vector3 to = from + dir * reach;
        for (int i = 0; i < _zone.Vessels.Count; i++) // (by index: no enumerator boxed per shot per tick)
        {
            Vessel v = _zone.Vessels[i];
            if (v == own || !v.Power.ShieldUp || passed == ShieldsPassed.Ours && v.Structure.Claim.Ours) continue;
            IReadOnlyList<ShieldBubble> bubbles = v.Power.Bubbles;
            for (int k = 0; k < bubbles.Count; k++)
            {
                ShieldBubble b = bubbles[k];
                if (!b.Up) continue;
                Ovaloid at = At(v, b);
                N.Vector3 start = from + v.Body.InParentPointVelocity(from) * dt;
                if (!at.Enters(start, to, out float share) || share * reach >= distance) continue;
                (vessel, bubble, distance) = (v, b, share * reach);
                normal = at.Out(N.Vector3.Lerp(start, to, share));
            }
        }
        return bubble != null;
    }

    /// <summary>A bubble's shell, made the first time it comes up (its structure keeps it, whatever world it goes to).</summary>
    public static ShieldShell ShellOf(Vessel v, ShieldBubble b)
    {
        if (v.Shells.TryGetValue(b, out ShieldShell shell) && GodotObject.IsInstanceValid(shell) && !shell.IsQueuedForDeletion()) return shell;
        foreach (ShieldBubble gone in new List<ShieldBubble>(v.Shells.Keys))
            if (!GodotObject.IsInstanceValid(v.Shells[gone])) v.Shells.Remove(gone);
        return v.Shells[b] = ShieldShell.On(v, b);
    }

    (long Tick, N.Vector3 At) _bolt = (-1, default);
    BlastCover _boltCover;

    /// <summary>Lightning that struck at a point, from the sky, as the bubbles leave it: every structure near hears of the one strike, and the bubbles take it once.</summary>
    public BlastCover Lightning(N.Vector3 at, float radius, float amount)
    {
        if (_bolt == (_zone.Tick, at)) return _boltCover;
        _bolt = (_zone.Tick, at);
        return _boltCover = Blast(at, radius, amount, from: at + N.Vector3.UnitY * Sky);
    }

    /// <summary>How far up lightning comes from, m: over any bubble.</summary>
    const float Sky = 1000f;

    /// <summary>
    /// A blast a point gives off, as its world's bubbles leave it: each it reaches from outside takes it, the widest first, and nothing of it
    /// reaches what is inside, whatever is left of the bubble, even one it bursts (owner, 21 Dec: "Incoming shots with a blast radius do not
    /// damage anything inside the shield when exploding on the outside of the shield").
    /// </summary>
    /// <param name="from">Where it came from, if not from its own middle (lightning: the sky).</param>
    /// <param name="burst">The bubble, as it stood, that the round going off burst as it struck: what is inside it is kept from this blast all
    /// the same.</param>
    public BlastCover Blast(N.Vector3 point, float radius, float amount, N.Vector3? from = null, Ovaloid? burst = null)
    {
        var cover = new BlastCover();
        if (amount <= 0f) return cover;
        _up.Clear();
        foreach (Vessel v in _zone.Vessels)
            if (v.Power.ShieldUp && GodotObject.IsInstanceValid(v.Node))
                foreach (ShieldBubble b in v.Power.Bubbles)
                    if (b.Up) _up.Add((v, b, At(v, b)));
        _up.Sort((a, b) => Widest(b.At).CompareTo(Widest(a.At)));
        foreach (var (v, b, at) in _up)
        {
            if (at.Holds(from ?? point) || at.Away(point) >= radius) continue;
            float met = amount * cover.Share(at.Centre);
            if (met <= 0f) continue;
            v.Hits.Absorb(b, met, point);
            cover.Add(at, 0f);
        }
        if (burst is { } gone && !gone.Holds(from ?? point) && gone.Away(point) < radius) cover.Add(gone, 0f);
        return cover;
    }

    /// <summary>The widest half length of a bubble.</summary>
    static float Widest(in Ovaloid at) => System.MathF.Max(at.Half.X, System.MathF.Max(at.Half.Y, at.Half.Z));
}

/// <summary>The bubbles that took a blast, as they stood: the share of it left for what is inside each.</summary>
public sealed class BlastCover
{
    readonly List<(Ovaloid At, float Left)> _over = new();

    internal void Add(in Ovaloid at, float left) => _over.Add((at, left));

    public bool None => _over.Count == 0;

    /// <summary>The share of the blast that reaches a world point.</summary>
    public float Share(N.Vector3 point)
    {
        float share = 1f;
        foreach (var (at, left) in _over)
            if (at.Holds(point)) share *= left;
        return share;
    }
}
