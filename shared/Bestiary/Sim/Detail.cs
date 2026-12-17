using System;
using System.Collections.Generic;
using Godot;

namespace Wildlife;

/// <summary>
/// How much of the sim each creature gets, from where the sleepers are (<see cref="WildSim.Eyes"/>, set on the world's tick): who
/// sleeps, how often it thinks and is posed, who casts rays, and whose body counts as shown. Decided on the sim's own step, never
/// by drawing (ARCHITECTURE.md rules 4 and 12): an undrawn world's creatures are judged the same, and two runs of one seed match.
/// A sim with none keeps every creature about, as it always was.
/// </summary>
public sealed class Detail
{
    public float NearDistance = 60f, MidDistance = 120f, FarDistance = 220f;

    /// <summary>
    /// The harmless (<see cref="Importance.Ambient"/>) are about to here, m, and of those near and in sight only the nearest
    /// <see cref="AmbientBudget"/> are stepped: a land's grazers and scavengers cost the step what a few do. A threat past the
    /// far distance sleeps where it is (<see cref="ThreatsSleep"/>).
    /// </summary>
    public float AmbientDistance = float.PositiveInfinity;
    public int AmbientBudget = int.MaxValue;
    public bool ThreatsSleep;

    /// <summary>Within this of a sleeper one is about whichever way they look (they hear it), m.</summary>
    const float AmbientAround = 20f;

    /// <summary>
    /// How far a creature's body is shown from a sleeper, m: giants further; the harmless no further than they are about, and
    /// in sight not at all asleep; people and machines, and a danger shot at lately, wherever the patch has them.
    /// </summary>
    public float ShownTo(WildSim sim, Creature c, bool about, bool inSight)
    {
        Importance rank = c.Species.Importance;
        if (rank == Importance.Person || Arming.Fights(c.Species) || rank != Importance.Ambient && c.ProvokedBy != null && sim.Time - c.ProvokedAt < 10f)
            return float.PositiveInfinity;
        return rank != Importance.Ambient ? Far(c) : about || !inSight ? MathF.Min(Far(c), AmbientDistance) : 0f;
    }

    float Far(Creature c) => c.Species.Plan == BodyPlan.Giant ? FarDistance * 2.5f : FarDistance;

    /// <summary>Stirred up (fighting, wary, hurt lately, held, thrown), falling, or in the water till it is out: awake and shown wherever it is.</summary>
    public static bool Stirred(WildSim sim, Creature c) =>
        c.Attacking || c.Alert > 0f || c.HeldBy != null || c.Holding != null || c.Thrown || c.Falling || c.ShorewardReach > 0f || c.ProvokedBy != null && sim.Time - c.ProvokedAt < 10f;

    readonly List<(Creature C, float D)> _ambient = new();

    /// <summary>Each creature's share of the step, from the nearest sleeper and what each looks at (the sim's frame).</summary>
    public void Apply(WildSim sim)
    {
        float cone = MathF.Cos(Mathf.DegToRad(sim.Data.Spawning.ViewConeDegrees));
        HashSet<Creature> awake = sim.AmbientAwake;
        foreach (Creature c in sim.Creatures)
        {
            if (c.Removed) continue;
            float d = float.PositiveInfinity;
            bool seen = false;
            foreach (var (at, look) in sim.Eyes)
            {
                Vector3 to = WildSim.Flat(c.Position - at);
                float e = to.Length();
                d = MathF.Min(d, e);
                Vector3 flat = WildSim.Flat(look);
                seen |= e < AmbientAround || flat.LengthSquared() < 1e-4f || e > 1e-3f && flat.Normalized().Dot(to / e) > cone;
            }
            bool stirred = Stirred(sim, c);
            float far = Far(c);
            bool about = true;
            if (c.Species.Importance == Importance.Ambient)
            {
                // The harmless, near and in a sleeper's sight: the nearest of them (last step's pick) are stepped; out of sight they hold still.
                bool candidate = d < AmbientDistance && seen;
                if (candidate) _ambient.Add((c, d));
                about = stirred || candidate && awake.Contains(c);
                c.Dormant = !about;
            }
            // A threat sleeps past where it is shown, unless something has it up; people are always about.
            else c.Dormant = ThreatsSleep && c.Species.Importance == Importance.Threat && d > far && !stirred;
            // Past the near ring (unless it is in a fight) nothing casts a line through the world's collision for it; the harmless never do.
            c.NoRays = c.Species.Importance == Importance.Ambient || d > NearDistance && !stirred;
            c.RigInterval = d < NearDistance ? 1 : d < MidDistance ? 2 : d < far ? 4 : 12;
            c.ThinkScale = d < MidDistance || stirred ? 1f : d < far ? 2f : 3f;
            // Nothing attacks a sleeper from a body that isn't shown to them.
            c.Shown = d < ShownTo(sim, c, about, d < AmbientDistance && seen);
        }
        awake.Clear();
        _ambient.Sort(static (a, b) => a.D.CompareTo(b.D));
        for (int i = 0; i < _ambient.Count && i < AmbientBudget; i++) awake.Add(_ambient[i].C);
        _ambient.Clear();
    }
}
