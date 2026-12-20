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
/// starts inside goes out free, and bubbles whose edges meet fry generators. Crashes and bodies pass them.
/// </summary>
public sealed class Shields
{
    readonly SurfaceZone _zone;
    readonly List<(Vessel Vessel, ShieldBubble Bubble, Ovaloid At)> _up = new();

    public Shields(SurfaceZone zone) => _zone = zone;

    /// <summary>A bubble where it stands in its world now.</summary>
    public static Ovaloid At(Vessel v, ShieldBubble b) => new(v.Body.ToParent(b.Centre), v.Body.Rotation, b.Half);

    /// <summary>
    /// After its structures' power, once a tick: where two bubbles' edges meet, on one structure or two, one still growing fries and
    /// one that stands whole does not (owner, 14 Dec: "the shield unit fries"); two growing, or two whole brought together, both fry
    /// (owner, 12 Nov). And each one up has its shell to be seen by.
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
        System.Span<bool> young = _up.Count <= 64 ? stackalloc bool[_up.Count] : new bool[_up.Count];
        for (int i = 0; i < _up.Count; i++) young[i] = _up[i].Bubble.Grown < 1;
        for (int i = 0; i < _up.Count; i++)
            for (int j = i + 1; j < _up.Count; j++)
            {
                if (!_up[i].At.Meets(_up[j].At)) continue;
                bool first = young[i], second = young[j];
                if (first || !second) _up[i].Vessel.Hits.Fry(_up[i].Bubble);
                if (second || !first) _up[j].Vessel.Hits.Fry(_up[j].Bubble);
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
                N.Vector3 start = from + v.Body.PointVelocity(from) * dt;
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

    /// <summary>A blast a point gives off, as its world's bubbles leave it: each it reaches from outside takes it, the widest first, and covers what is inside.</summary>
    /// <param name="from">Where it came from, if not from its own middle (lightning: the sky).</param>
    public BlastCover Blast(N.Vector3 point, float radius, float amount, N.Vector3? from = null)
    {
        var cover = new BlastCover();
        if (amount <= 0f) return cover;
        _up.Clear();
        foreach (Vessel v in _zone.Vessels)
            if (v.Power.ShieldUp && GodotObject.IsInstanceValid(v.Node))
                foreach (ShieldBubble b in v.Power.Bubbles)
                    if (b.Up) _up.Add((v, b, At(v, b)));
        _up.Sort((a, b) => b.At.Half.Z.CompareTo(a.At.Half.Z));
        foreach (var (v, b, at) in _up)
        {
            if (at.Holds(from ?? point) || at.Away(point) >= radius) continue;
            float met = amount * cover.Share(at.Centre);
            if (met <= 0f) continue;
            float left = v.Hits.Absorb(b, met, point);
            cover.Add(at, left / met);
        }
        return cover;
    }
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
