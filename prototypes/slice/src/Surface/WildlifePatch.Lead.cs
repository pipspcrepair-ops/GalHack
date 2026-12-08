using System;
using Godot;
using Wildlife;

namespace Slice.Surface;

/// <summary>
/// The spawn lead grows with your speed: on a bike or flying low, something put down just past the
/// least spawn distance would come into view a second later, nearer than that. So the faster the eye
/// goes, the further out (and the more so ahead of it) anything is put down, so it is in place before
/// it could be seen.
/// </summary>
public partial class WildlifePatch
{
    /// <summary>How many seconds of your travel the lead covers.</summary>
    const float LeadSeconds = 2.5f;

    Vector3 _velocity, _lastWorld;
    bool _tracked;

    /// <summary>The eye's speed followed (it is the eye nothing new may be put in front of: <see cref="Clear"/>); nothing on a world nothing draws.</summary>
    void TrackTravel(float dt)
    {
        if (Zone.Camera is not { } eye || dt <= 0f) return;
        Vector3 at = eye.GlobalPosition;
        if (_tracked)
        {
            Vector3 v = WildSim.Flat(at - _lastWorld) / dt;
            // A teleport or a patch shift is no speed.
            if (v.Length() < 400f) _velocity = _velocity.Lerp(v, MathF.Min(1f, dt * 4f));
        }
        _lastWorld = at;
        _tracked = true;
    }

    /// <summary>The extra distance a spawn this way from you (flat, normalised) must be put down at, m.</summary>
    public float Lead(Vector3 dir)
    {
        float speed = _velocity.Length();
        if (speed < 2f) return 0f;
        float ahead = _velocity.Dot(dir) / speed;
        return speed * LeadSeconds * MathF.Max(0.3f, ahead);
    }
}
