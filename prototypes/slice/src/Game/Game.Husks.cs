using System;
using Godot;
using Slice.Player;
using Slice.Surface;
using SurvivalVitals.Model;
using Wildlife;
using N = System.Numerics;

namespace Slice.Game;

/// <summary>
/// A Husk has you by the head (wildlife's <see cref="Seizing"/>), pulled face to face for the worms
/// to find a way in. What happens is the suit's business:
/// - helmet open: the view is dragged onto its face and in, and you are dead in a moment or two
///   (a quick, horrible death; nothing infects you, and nothing lingers);
/// - helmet sealed: a struggle. The worms can't get in, but it hurts; mash Space or wrench your
///   view away from it to break the hold, and it is thrown back and staggers.
/// You are never infected: it is death or nothing.
/// </summary>
public partial class Game
{
    /// <summary>How far the view has been pulled in to its face, 0 to 1 (the camera reads it: the local sleeper's hold).</summary>
    public float CloseUp { get; private set; }

    /// <summary>Holds broken and deaths to a Husk with the helmet open (tests).</summary>
    public int HoldsBroken { get; private set; }
    public int HuskDeaths { get; private set; }

    void SetUpHusks()
    {
        // Its face is against yours: every shot and blow goes into it, and any one breaks contact.
        Tool.Seizer = () => Local.HeldBy;
        Tool.SeizerHit += husk =>
        {
            if (husk != Local.HeldBy) return;
            Seizing.Break(Local.HeldIn, husk);
            HoldsBroken++;
            ShotsFree++;
            EndHold(Local);
        };
    }

    /// <summary>Holds broken by a shot or a blow (tests).</summary>
    public int ShotsFree { get; private set; }

    /// <summary>A Husk has a sleeper by the head (the one the event names): the hold is theirs to play out.</summary>
    void OnSeized(SeizeEvent e, WildSim sim)
    {
        Sleeper s = SleeperTarget.Of(e.Victim);
        if (s.HeldBy != null || s.Suit.Dead)
        {
            Seizing.Finish(sim, e.Husk);
            return;
        }
        s.HeldBy = e.Husk;
        s.HeldIn = sim;
        s.HeldFor = 0f;
        s.Struggle = 0f;
        s.OpenHelmet = !s.Suit.Sim.Player.Gear.HelmetOn;
        // Their stance holds while it has them: crouched they stay crouched, standing they stay standing.
        s.CrouchedWhenSeized = s.Body.Crouched;
        s.Body.Dismount();
        if (s != Local) return;
        // The view's: the blow of it, where it is, and the key to struggle free while it holds you.
        WildlifePatch patch = s.Body.Zone.Wildlife;
        patch.Audio.PlayUi("hurt", -4f);
        Visor.Hurt(patch.WorldOf(e.Husk));
        Alerts.Attack("husk_hazard", patch.WorldOf(e.Husk));
    }

    void OnLetGo(SeizeEvent e)
    {
        Sleeper s = SleeperTarget.Of(e.Victim);
        if (e.Husk == s.HeldBy) EndHold(s);
    }

    void EndHold(Sleeper s)
    {
        // However it ended, a moment's grace: the next Husk in the ring can't take them straight away.
        WildlifePatch patch = s.Body.Zone.Wildlife;
        if (s.HeldBy != null) patch.Spare(s.Target, patch.Life.Data.Husks.SeizeCooldown);
        s.HeldBy = null;
        s.HeldIn = null;
        s.Struggle = 0f;
    }

    /// <summary>
    /// Each tick while a sleeper is held: the hold has the body (true), and the struggle or the end plays out. The local sleeper
    /// fights it with <paramref name="c"/> (null for any other: their own input isn't simulated here).
    /// </summary>
    bool Held(Sleeper s, Controls c, float dt)
    {
        if (s == Local) CloseUp = Mathf.MoveToward(CloseUp, 0f, dt * 2f);
        if (s.HeldBy == null) return false;
        Creature h = s.HeldBy;
        Slice.Player.Survivor body = s.Body;
        WildlifePatch patch = body.Zone.Wildlife;
        s.HurtBy = h;
        s.HurtAt = Engine.GetPhysicsFrames();
        if (h.Removed || h.Dead || h.Phase != AttackPhase.Hold || s.Suit.Dead)
        {
            if (h.Phase == AttackPhase.Hold) Seizing.Finish(s.HeldIn, h);
            EndHold(s);
            return false;
        }
        HuskRules rules = patch.Life.Data.Husks;
        s.HeldFor += dt;
        body.Legs.Move = default;
        body.Legs.Jump = body.Legs.Jetpack = false;
        body.Legs.Sprint = false;
        // Nothing moves them: they stay where they stand, in the stance they were taken in (only the Husk comes to them).
        body.WantCrouch = s.CrouchedWhenSeized;
        // Its face, a hand's width from theirs.
        // (Its head, where its rig has it: a hunched one's is lower than its height.)
        Vector3 face = h.Rig != null && h.Rig.HitCount > 1
            ? patch.WorldOf(h) + new Vector3(h.Rig.Hits[1].X, h.Rig.Hits[1].Y, h.Rig.Hits[1].Z) - h.Position
            : patch.WorldOf(h) + Vector3.Up * h.Species.Figure.Height * 0.9f;
        Vector3 to = face - body.WorldEye();
        float yawTo = MathF.Atan2(-to.X, -to.Z);
        float pitchTo = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
        double max = s.Suit.Sim.Data.Vitals.Health.Max;
        if (s.OpenHelmet)
        {
            // Nothing between them and it: the view is dragged onto its face and in, and then it's over.
            float pull = 1f - MathF.Exp(-9f * dt);
            body.Yaw = Mathf.LerpAngle(body.Yaw, yawTo, pull);
            body.Pitch = Mathf.Lerp(body.Pitch, pitchTo, pull);
            if (s == Local) CloseUp = Math.Clamp(s.HeldFor / rules.OpenHelmetSeconds, 0f, 1f);
            if (s.HeldFor >= rules.OpenHelmetSeconds)
            {
                s.Hurt(max * 2.0, DamageKind.Hit, null);
                HuskDeaths++;
                Seizing.Finish(s.HeldIn, h);
                EndHold(s);
            }
            return true;
        }
        // Sealed: it can't get in, but it has them. Fight the pull of its hands to wrench the view away, or mash Space.
        if (c != null) Turn(body, c);
        float drag = 1f - MathF.Exp(-2.2f * dt);
        body.Yaw = Mathf.LerpAngle(body.Yaw, yawTo, drag);
        body.Pitch = Mathf.Lerp(body.Pitch, pitchTo, drag);
        if (s == Local) CloseUp = MathF.Max(CloseUp, 0.35f);
        if (MathF.Abs(Mathf.Wrap(body.Yaw - yawTo, -MathF.PI, MathF.PI)) > 0.9f) s.Struggle += rules.StrugglePerSecondAway * dt;
        if (c != null && c.WasPressed(Key.Space)) s.Struggle += rules.StrugglePerPress;
        s.Hurt(rules.HoldDamage / 100.0 * max * dt, DamageKind.Hit, null);
        if (s.Struggle >= 1f)
        {
            Seizing.Break(s.HeldIn, h);
            HoldsBroken++;
            EndHold(s);
        }
        return true;
    }

    /// <summary>The view's: a worm mass's worms have the local sleeper by the legs and body (in whichever sim).</summary>
    public bool InWorms => Local?.Worms != null;
    /// <summary>Seconds spent in a mass's grip, and how far it has hauled them all told, m, over every sleeper (tests).</summary>
    public float WormSeconds { get; private set; }
    public float WormHauled { get; private set; }

    /// <summary>
    /// A worm mass of their world has hold of a sleeper (wildlife's <see cref="WormMasses.Held"/>), after their input for the tick is
    /// set: their legs keep only a share of their pace, they are hauled toward it a step at a time, and it stings, steadily and no
    /// worse. Walk out of it against the pull, or shoot or cut the mass, and it lets go. It never infects: only a Husk's face could,
    /// and it can't get to them. The local sleeper's alerts name the mass that has them.
    /// </summary>
    void Tangled(Sleeper sleeper, float dt)
    {
        WormMass was = sleeper.Worms;
        sleeper.Worms = null;
        Slice.Player.Survivor s = sleeper.Body;
        WildlifePatch patch = s.Zone.Wildlife;
        if (s.Seated != null || sleeper.Suit.Dead) return;
        Vector3 toward = default;
        foreach (DeepSite site in patch.Sites)
            if (WormMasses.Held(site.Sim, site.FrameOf(sleeper.Target), out toward, out WormMass by))
            {
                sleeper.Worms = by;
                if (by != was && sleeper == Local) Alerts.Attack("husk_hazard", site.World(by.Middle));
                break;
            }
        if (sleeper.Worms == null) return;
        HuskRules rules = patch.Life.Data.Husks;
        s.Legs.Move *= rules.MassSlow;
        s.Legs.Sprint = false;
        s.Legs.Jump = s.Legs.Jetpack = false;
        // Hauled in: the legs dragged its way, as if walking there at the pull's pace (never a jump);
        // walking away, what's left of their pace fights it.
        var pull = new N.Vector3(toward.X, 0f, toward.Z) * (rules.MassPull / s.Legs.WalkSpeed);
        N.Vector3 local = N.Vector3.Transform(pull, N.Quaternion.Inverse(N.Quaternion.Normalize(s.Body.InParentRotation * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, s.Legs.Yaw))));
        s.Legs.Move += new N.Vector2(local.X, local.Z);
        WormHauled += rules.MassPull * dt;
        WormSeconds += dt;
        sleeper.Hurt(rules.MassDamage / 100.0 * sleeper.Suit.Sim.Data.Vitals.Health.Max * dt, DamageKind.Hit, null);
    }

    /// <summary>The camera pulled in to its face: a narrower view, and a tremor.</summary>
    Transform3D CloseUpView(Transform3D eye)
    {
        Camera.Fov = Settings.Fov * (1f - 0.4f * CloseUp); // 75 degrees comes in to 45
        if (CloseUp <= 0.01f) return eye;
        float t = (float)Time.GetTicksMsec() / 1000f;
        var shake = new Vector3(MathF.Sin(t * 37f), MathF.Sin(t * 29f + 1.3f), 0f) * 0.006f * CloseUp;
        return eye.TranslatedLocal(shake + Vector3.Forward * 0.12f * CloseUp);
    }
}
