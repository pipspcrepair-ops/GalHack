using System;
using System.Linq;
using Godot;
using Slice.Start;

namespace Slice.Game;

public partial class Game
{
    /// <summary>The third-person camera round a body: what it turns round, its turn about the body's up (yaw, pitch), how far it stands back, and how much it lifts for each metre of that.</summary>
    readonly record struct BodyOrbit(Vector3 At, float Yaw, float Pitch, float Far, float Lift)
    {
        public Basis Turn => new Basis(Vector3.Up, Yaw) * new Basis(Vector3.Right, Pitch);

        /// <summary>Part of the way to another, by a turn of <paramref name="yaw"/> round to its yaw.</summary>
        public BodyOrbit Toward(in BodyOrbit to, float yaw, float t) => new(At.Lerp(to.At, t), Yaw + yaw * t, Mathf.LerpAngle(Pitch, to.Pitch, t), Mathf.Lerp(Far, to.Far, t), Mathf.Lerp(Lift, to.Lift, t));
    }

    /// <summary>The cryopod holding the local sleeper, this tick; null on their way out of it.</summary>
    CryoPod _viewPod;

    /// <summary>The last third-person view of the body: its pod, its orbit, the eye then and the frame it was drawn in.</summary>
    CryoPod _orbitPod;
    BodyOrbit _orbit;
    Vector3 _orbitEye;
    ulong _orbitAt;

    /// <summary>The view a step into a pod or out of it is easing from (its middle from the eye) and its pod, and how far it has got, 0 to 1.</summary>
    BodyOrbit _easeFrom;
    CryoPod _easePod;
    float _eased = 1f;

    /// <summary>How far round that view turns, radians, as last reckoned: it keeps the way round it set off, the one with more room where both are about half a turn.</summary>
    float _easeTurn;

    /// <summary>
    /// Round a pod, m: the camera swings at most this far (radians) off its front, so within <see cref="PodNear"/> of the sleeper it is
    /// still in the cells the pod keeps clear before it, whatever stands past them or beside them.
    /// </summary>
    const float PodSwing = 0.33f, PodNear = 1.2f, PodLeast = 1.6f;

    /// <summary>Seconds the view takes to ease as they step in; and as they step out, longer, so it swings round behind them once they are clear of the pod.</summary>
    const float EaseIn = 0.8f, EaseOut = 1.8f;

    /// <summary>
    /// On foot or on the bike: round the eye, behind it along its look (in the vessel's frame aboard one). Held in a cryopod, its walls
    /// behind them, the camera stands before it and looks in through its glass, the sleeper seen whole, and goes a little way round with
    /// their look; it eases there as they step in and back behind them as they step out.
    /// </summary>
    Transform3D BodyView(float dt, Func<Basis, Basis> turn)
    {
        Slice.Player.Survivor body = Local.Body;
        Transform3D eye = body.Eye();
        Basis b = turn(eye.Basis.Orthonormalized());
        Vector3 back = b * new Vector3(0f, 0.13f, 1f);
        CryoPod pod = body.Seated == null && IsInstanceValid(_viewPod) ? _viewPod : null;
        var upright = new Basis(new Quaternion(Vector3.Up, body.WorldUp().Normalized()));
        BodyOrbit Of(Basis view, Vector3 at, float far, float lift)
        {
            Vector3 z = (upright.Inverse() * view.Z).Normalized();
            return new(at, MathF.Atan2(z.X, z.Z), -MathF.Asin(Mathf.Clamp(z.Y, -1f, 1f)), far, lift);
        }
        BodyOrbit live;
        if (pod == null) live = Of(b, eye.Origin, Outside(eye.Origin, back, _zoomShown), 0.13f);
        else
        {
            // Before them, looking back at them; past the pod's own clear cells, short of what stands there.
            BodyOrbit front = Of(Basis.LookingAt(pod.Stand - pod.Front, pod.Up), pod.Stand + pod.Up * (body.Body.Shape.Height / 2f), 0f, 0f);
            BodyOrbit own = Of(eye.Basis.Orthonormalized(), front.At, 0f, 0f);
            BodyOrbit seen = Of(turn(upright * (front with { Yaw = own.Yaw + MathF.PI, Pitch = -own.Pitch }).Turn), front.At, 0f, 0f);
            live = front with { Yaw = front.Yaw + PodSwing * MathF.Sin(Mathf.AngleDifference(front.Yaw, seen.Yaw)), Pitch = Mathf.Clamp(seen.Pitch, front.Pitch - PodSwing, front.Pitch + PodSwing) };
            Vector3 way = (upright * live.Turn).Z;
            live = live with { Far = PodNear + Clear(Zone, body.Aboard, null, live.At + way * PodNear, way, MathF.Max(_zoomShown, PodLeast) - PodNear, 0.25f) };
        }
        ulong now = Engine.GetProcessFrames();
        if (pod != _orbitPod || _orbitAt + 1 < now)
        {
            // (Only from a view just shown, by a body that stepped: woken in a pod elsewhere, or switched to from first person, it is there at once.)
            _eased = pod != _orbitPod && _orbitAt + 1 >= now && _orbitEye.DistanceTo(eye.Origin) < 1f ? 0f : 1f;
            (_easeFrom, _easePod) = (_orbit with { At = _orbit.At - _orbitEye }, _orbitPod);
        }
        bool easing = _eased < 1f, starts = _eased == 0f;
        if (easing)
        {
            _eased = MathF.Min(1f, _eased + dt / (pod != null ? EaseIn : EaseOut));
            float round = Mathf.AngleDifference(_easeFrom.Yaw, live.Yaw);
            if (starts) _easeTurn = Roomier(pod ?? _easePod, round);
            _easeTurn = round + MathF.Tau * MathF.Round((_easeTurn - round) / MathF.Tau);
            // (Either way round is about as short: they face the room in the pod, the camera stands behind them out of it.)
            float Roomier(CryoPod p, float one)
            {
                float other = one - MathF.CopySign(MathF.Tau, one);
                if (MathF.Abs(other) > MathF.PI * 1.25f || !IsInstanceValid(p)) return one;
                Vector3 step = p.Step + p.Up * (eye.Origin - p.Stand).Dot(p.Up);
                float Room(float turned) => new[] { 0.2f, 0.35f, 0.5f }.Min(t => Outside(step, upright * (_easeFrom with { Yaw = _easeFrom.Yaw + turned * t }).Turn.Z, _easeFrom.Far));
                return Room(other) > Room(one) + 0.1f ? other : one;
            }
            live = (_easeFrom with { At = eye.Origin + _easeFrom.At }).Toward(live, _easeTurn, Mathf.SmoothStep(0f, 1f, _eased));
            Vector3 way = upright * live.Turn * new Vector3(0f, live.Lift, 1f);
            live = live with { Far = Outside(live.At, way, live.Far) };
            // Swinging round behind them, it keeps before the front of the pod they left, so it never meets the side of it or of what stands in line with it.
            if (pod == null && IsInstanceValid(_easePod)) live = live with { Far = Before(_easePod, live.At, way, live.Far) };
        }
        (_orbitPod, _orbit, _orbitEye, _orbitAt) = (pod, live, eye.Origin, now);
        if (pod == null && !easing) return new Transform3D(b, eye.Origin + back * live.Far);
        Basis at = upright * live.Turn;
        return new Transform3D(at, live.At + at * new Vector3(0f, live.Lift, 1f) * live.Far);
    }

    /// <summary>
    /// How many times <paramref name="way"/> out from a point the camera can stand, up to <paramref name="want"/>: short of what it meets
    /// (<see cref="Clear"/>), and before a cryopod standing open, never in it, where its lid would shut on it.
    /// </summary>
    float Outside(Vector3 from, Vector3 way, float want)
    {
        float far = Clear(Zone, Local.Body.Aboard, null, from, way, want * way.Length(), 0.3f) / way.Length();
        foreach (CryoPod p in Zone.Pods)
            if (p.In(from + way * far) && !p.In(from)) far = Before(p, from, way, far);
        return far;
    }

    /// <summary>That, short of a pod's front, 0.2 m before it: the point lies before it.</summary>
    static float Before(CryoPod p, Vector3 from, Vector3 way, float far)
    {
        Vector3 ahead = (p.Front - p.Stand).Normalized();
        float inward = -way.Dot(ahead);
        return inward > 0f ? MathF.Min(far, MathF.Max(0f, ((from - p.Stand).Dot(ahead) - 0.5f - 0.2f) / inward)) : far;
    }
}
