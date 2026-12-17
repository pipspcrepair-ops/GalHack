using System;
using System.Collections.Generic;
using Godot;
using Planets.Gen;

namespace Wildlife;

/// <summary>How hot a world is, as far as bodies and clothes care.</summary>
public enum ClimateBand { Frozen, Cold, Mild, Hot, Scorching }

/// <summary>
/// What a world is like to live on: the numbers bodies, coats, lungs and eyes answer to. Plain
/// data. Everything alive comes out of these and the seed; nothing asks which world it is.
/// </summary>
public sealed class WorldConditions
{
    public ulong Seed;
    public float Alienness;
    /// <summary>A Hollow world: the fungus has its wildlife (most of it is Hollows). How often worlds are, the world's own layer decides.</summary>
    public bool Bloom;
    /// <summary>How far in toward the galaxy's core, 0 on the rim to 1 at the core: the Husks spread outward from there. The rim when nothing says.</summary>
    public float Coreward;
    /// <summary>Mean surface temperature, C.</summary>
    public float TempC = 15f;
    /// <summary>Oxygen in the air, percent: the world's one figure, as its world gives it (Earth's where none does).</summary>
    public float Oxygen = 21f;
    /// <summary>The air at sea level can't be breathed unaided (a mask outdoors, or a suit): its world reads it against the floor. A place's people read the air at its own height (<see cref="Locale.BadAir"/>).</summary>
    public bool BadAir;
    /// <summary>How thick the air is at sea level: 0 in vacuum, 0.4 thin to 2.4 dense (rolled inside the world's size's range).</summary>
    public float Thickness = 1f;
    /// <summary>No air to speak of: nothing that breathes lives out in it.</summary>
    public bool Vacuum;
    /// <summary>Background radiation, RAD (the suit warns above 3).</summary>
    public float Radiation;
    /// <summary>Fallout, a biolab agent, the Bloom's touch: how hard this world twists what lives on it, 0 to 1.</summary>
    public float Mutagen;
    /// <summary>What the world's history leaves living wild, each the chance (0 to 1) of a kind of it: stock grazing loose on a farmed world, working beasts, pets and stock gone feral where a city fell, predators twisted by a biohazard. The world's layers decide.</summary>
    public float Stock, Working, Ferals, Predators;
    /// <summary>How much life the world carries against its type's usual, 1 by default: a dead world's few hardy kinds and thin numbers.</summary>
    public float Density = 1f;
    /// <summary>The colour of the ground people stand on, roughly: what their clothes must read against.</summary>
    public Color Backdrop = new(0.32f, 0.38f, 0.22f);

    /// <summary>
    /// The world's story as its layers rolled it (empty where nobody ever lived): how it fell and the
    /// fall's group (war, disease, env, tech, social, cosmic, mystery, slow), its theme, and the other
    /// values of its roll as layer.id (creed.x, presence.y), which say who its people are now.
    /// </summary>
    public string Fall = "", FallGroup = "", Theme = "";
    public readonly HashSet<string> Story = new();
    /// <summary>Anyone lives on it now (a world everyone left or vanished from has nobody: only its wild, its machines and its changed).</summary>
    public bool Peopled = true;
    /// <summary>The old world's tech and the living's: 0 low, 1 mid, 2 high. They set gear, weapons and machines.</summary>
    public int Before = 1, Now = 1;
    /// <summary>The colours made things take on this world (its rolled palette, faded): uniforms and costumes. Empty: none.</summary>
    public readonly List<Color> Paint = new();

    public ClimateBand Climate => TempC switch
    {
        < -8f => ClimateBand.Frozen,
        < 6f => ClimateBand.Cold,
        < 27f => ClimateBand.Mild,
        < 42f => ClimateBand.Hot,
        _ => ClimateBand.Scorching,
    };

    /// <summary>Insects get by here: air to breathe, not frozen, and not a world where next to nothing lives (sterile).</summary>
    public bool Insects => !Vacuum && Climate != ClimateBand.Frozen && Density > 0.2f;

    /// <summary>How much oxygen the air holds against Earth's (its thickness and share): insects grow big only in rich air.</summary>
    public float Rich => Thickness * Oxygen / 21f;

    static float RadiationOf(Archetype a) => a switch
    {
        Archetype.Lava => 1.5f, Archetype.Alien => 2f, Archetype.Arid => 0.5f, Archetype.Ice => 0.2f, _ => 0f,
    };

    /// <summary>A world's conditions from its spec; the same spec always gives the same world. Its air's oxygen, and whether that is bad air, its world sets (<see cref="Oxygen"/>, <see cref="BadAir"/>).</summary>
    /// <param name="climate">its temperature field today (its map's); none given, its record's, no fall on it</param>
    public static WorldConditions Of(PlanetSpec spec, float alienness = 0.25f, bool bloom = false, ClimateField climate = null)
    {
        var rng = Rng.For(spec.Seed, "conditions");
        var w = new WorldConditions
        {
            Seed = spec.Seed,
            Alienness = alienness,
            Bloom = bloom,
            TempC = (float)(climate ?? ClimateField.Of(spec)).BaseC,
            Radiation = RadiationOf(spec.Archetype),
            // Its air as its record has it.
            Vacuum = spec.Airless,
            Thickness = spec.Air.Thickness,
        };
        w.Backdrop = w.Climate == ClimateBand.Frozen ? new Color(0.86f, 0.88f, 0.9f) : spec.Archetype switch
        {
            Archetype.Arid => new Color(0.74f, 0.6f, 0.4f), Archetype.Ice => new Color(0.8f, 0.83f, 0.86f), Archetype.Lava => new Color(0.18f, 0.15f, 0.14f), Archetype.Alien => new Color(0.3f, 0.32f, 0.38f), _ => new Color(0.32f, 0.38f, 0.22f),
        };
        // A few worlds are mutagenic, most of those alien; a high background count twists things a little anyway.
        float chance = spec.Archetype == Archetype.Alien ? 0.3f : 0.08f;
        w.Mutagen = rng.Chance(chance) ? rng.Range(0.35f, 1f) : 0f;
        w.Mutagen = MathF.Max(w.Mutagen, Math.Clamp((w.Radiation - 1f) * 0.2f, 0f, 0.3f));
        // (The fungus of a Hollow world takes animals; it twists nobody's body, so it adds no mutagen.)
        return w;
    }
}
