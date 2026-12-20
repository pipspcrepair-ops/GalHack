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
/// starts inside goes out free, and bubbles whose edges meet fry their generators. Crashes and bodies pass them.
/// </summary>
public sealed class Shields
{
    readonly SurfaceZone _zone;
    readonly List<(Vessel Vessel, ShieldBubble Bubble, Ovaloid At)> _up = new();

    public Shields(SurfaceZone zone) => _zone = zone;

    /// <summary>A bubble where it stands in its world now.</summary>
    public static Ovaloid At(Vessel v, ShieldBubble b) => new(v.Body.ToParent(b.Centre), v.Body.Rotation, b.Half);

    /// <summary>
    /// After its structures' power, once a tick: every bubble whose edge meets another's, on one structure or two, fries with it
    /// (owner, 12 and 14 Dec), and each one up has its shell to be seen by.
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
                ShieldShell.Of(v, b);
            }
        }
        for (int i = 0; i < _up.Count; i++)
            for (int j = i + 1; j < _up.Count; j++)
            {
                if (!_up[i].At.Meets(_up[j].At)) continue;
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
                N.Vector3 start = from + v.Body.PointVelocity(from) * dt;
                if (!at.Enters(start, to, out float share) || share * reach >= distance) continue;
                (vessel, bubble, distance) = (v, b, share * reach);
                normal = at.Out(N.Vector3.Lerp(start, to, share));
            }
        }
        return bubble != null;
    }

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
