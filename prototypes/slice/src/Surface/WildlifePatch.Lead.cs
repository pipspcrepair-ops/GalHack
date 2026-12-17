using System;
using Godot;
using Wildlife;

namespace Slice.Surface;

/// <summary>
/// The spawn lead grows with a point's speed: on a bike or flying low, something put down just past the
/// least spawn distance would come into view a second later, nearer than that. So the faster a sleeper
/// goes, the further out (and the more so ahead of them) anything is put down, so it is in place before
/// it could be seen. Each point's own speed on the world's tick (T2.4), never the drawn view's camera.
/// </summary>
public partial class WildlifePatch
{
    /// <summary>How many seconds of a point's travel the lead covers.</summary>
    const float LeadSeconds = 2.5f;

    /// <summary>Each point's speed followed, from where it stood the tick before.</summary>
    void TrackTravel(float dt)
    {
        if (dt <= 0f) return;
        foreach (Keeping k in _points)
        {
            if (k.Tracked)
            {
                Vector3 v = WildSim.Flat(k.At - k.LastAt) / dt;
                // A teleport or a wrap round the map is no speed.
                if (v.Length() < 400f) k.Velocity = k.Velocity.Lerp(v, MathF.Min(1f, dt * 4f));
            }
            k.LastAt = k.At;
            k.Tracked = true;
        }
    }

    /// <summary>The extra distance a spawn this way from a point (flat, normalised) must be put down at, m.</summary>
    static float Lead(Keeping k, Vector3 dir)
    {
        float speed = k.Velocity.Length();
        if (speed < 2f) return 0f;
        float ahead = k.Velocity.Dot(dir) / speed;
        return speed * LeadSeconds * MathF.Max(0.3f, ahead);
    }
}
