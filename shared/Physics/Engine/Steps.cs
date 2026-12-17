using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// Stepping up onto anything up to a step tall (<see cref="PhysicsRules.WalkingData.StepHeight"/>),
/// for any character controller, whichever way up it stands: the shared module's walkers on
/// terrain, cabin floors and outer hulls, and any game's own walker. Blocked by a wall while
/// walking, the move is tried again lifted by the step height (or what headroom there is), on by
/// this tick's walk, and back down; if all three are clear and it comes down on a floor, the
/// character is up the step, still walking at the same speed. Anything taller stays a wall. And
/// the other way: walked off a ledge up to a step deep, it is down on the floor under it (<see cref="Down"/>).
/// </summary>
public static class Steps
{
    /// <summary>
    /// Call right after <see cref="CharacterBody3D.MoveAndSlide"/>, with the velocity the move
    /// wanted. If it was stopped by something no taller than <paramref name="height"/>, moves the
    /// character up onto it, sets its velocity to the walk along it and returns true.
    /// </summary>
    /// <param name="up">the character's up</param>
    /// <param name="radius">its capsule's radius: it always moves on at least a share of it</param>
    public static bool Up(CharacterBody3D character, Vector3 up, Vector3 wanted, float height, float radius, float dt)
    {
        Vector3 along = wanted - up * wanted.Dot(up);
        float speed = along.Length();
        if (speed < 0.3f || height <= 0f) return false;
        Vector3 dir = along / speed;
        bool blocked = false;
        for (int i = 0; i < character.GetSlideCollisionCount() && !blocked; i++)
        {
            Vector3 n = character.GetSlideCollision(i).GetNormal();
            blocked = Blocks(character, n, up) && dir.Dot(-n) > 0.3f;
        }
        if (!blocked) return false;

        Transform3D from = character.GlobalTransform;
        var hit = new KinematicCollision3D();
        Vector3 lift = up * height;
        if (character.TestMove(from, lift, hit)) lift = hit.GetTravel();
        Transform3D raised = from;
        raised.Origin += lift;
        // On by this tick's walk (at least a share of the radius), then further in even steps up to the radius, until it comes
        // down on walkable ground: a riser that curves or leans over (a quarter-round, a chamfer) is too steep where it is first
        // met and a floor further in.
        float first = Mathf.Max(speed * dt, radius * 0.4f), reach = Mathf.Max(first, radius);
        for (float d = first; d <= reach + 1e-4f; d += radius * 0.2f)
        {
            if (character.TestMove(raised, dir * d)) return false; // taller than a step: a wall
            Transform3D over = raised;
            over.Origin += dir * d;
            if (!character.TestMove(over, -lift - up * 0.05f, hit)) continue; // nothing to stand on here
            if (hit.GetNormal().Dot(up) < Mathf.Cos(character.FloorMaxAngle)) continue; // too steep here
            Vector3 landed = over.Origin + hit.GetTravel();
            if ((landed - from.Origin).Dot(up) < 0.02f) return false; // nothing to climb
            character.GlobalPosition = landed;
            character.Velocity = along; // on at the walking speed, nothing into the step
            return true;
        }
        return false;
    }

    /// <summary>
    /// Call right after <see cref="CharacterBody3D.MoveAndSlide"/> when the move took a walking character off its floor, not
    /// rising. Over a ledge no deeper than <paramref name="height"/> (a stair's tread, a kerb) it keeps its footing: down onto
    /// the floor under it. The controller's own floor snap meets the edge just walked off under the capsule's round foot, too
    /// steep for a floor, and lets go: then it is on just past that edge first, and down from there. Over anything deeper it
    /// falls. Returns true if it stepped down.
    /// </summary>
    public static bool Down(CharacterBody3D character, Vector3 up, Vector3 wanted, float height, float radius)
    {
        Vector3 along = wanted - up * wanted.Dot(up);
        float speed = along.Length();
        if (speed < 0.3f || height <= 0f || wanted.Dot(up) > 0f) return false;
        float floor = Mathf.Cos(character.FloorMaxAngle);
        Transform3D at = character.GlobalTransform;
        Vector3 down = -up * (height + 0.05f);
        var hit = new KinematicCollision3D();
        if (!character.TestMove(at, down, hit)) return false; // nothing within a step under it: a drop
        if (hit.GetNormal().Dot(up) < floor)
        {
            Vector3 dir = along / speed, edge = hit.GetPosition() - at.Origin;
            float on = radius + 0.02f + (edge - up * edge.Dot(up)).Dot(dir);
            if (on <= 0f || character.TestMove(at, dir * on)) return false;
            at.Origin += dir * on;
            if (!character.TestMove(at, down, hit) || hit.GetNormal().Dot(up) < floor) return false;
        }
        character.GlobalPosition = at.Origin + hit.GetTravel();
        character.Velocity = along;
        return true;
    }

    /// <summary>
    /// Whether a contact stops the walk: steeper than the controller walks up. A capsule meets a low
    /// edge on its rounded foot, so a kerb or a lip a hand or two tall pushes back at an angle
    /// between floor and wall (a 0.2 m edge against a 0.35 m foot: about 65 degrees). That is too
    /// steep to walk up, so it must count as a step, or anything from about 0.13 to 0.25 m tall
    /// stops the walker dead.
    /// </summary>
    public static bool Blocks(CharacterBody3D character, Vector3 normal, Vector3 up) => normal.Dot(up) < Mathf.Cos(character.FloorMaxAngle) - 0.01f;
}
