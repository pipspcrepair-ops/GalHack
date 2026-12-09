using System;
using Godot;

namespace Weather.Model;

/// <summary>
/// A storm you can see and walk out from under: its dark tower of cloud, the rain shaft below it,
/// and the strikes and funnels that come out of it. A cell is a place in the world's weather, read
/// from the seed and the galaxy clock (<see cref="WeatherSim.Cells"/>): it drifts on the wind, grows
/// and dies away. How much of a weather's rain is the cells' and how much falls everywhere is the
/// weather's <see cref="Param.Cellular"/>.
/// </summary>
public sealed class StormCell
{
    public int Id { get; internal set; }

    /// <summary>Under the middle of the tower, on the XZ plane (Y is 0), on the world's own map (any copy on a wrapping one).</summary>
    public Vector3 Position { get; internal set; }

    /// <summary>How far out its rain reaches, metres.</summary>
    public float Radius { get; internal set; }

    /// <summary>0 to 1: building up, fully grown, or dying away.</summary>
    public float Strength { get; internal set; }

    /// <summary>One of a front's cells: it rides the front, lined up along its leading edge.</summary>
    public bool OnFront { get; internal set; }

    /// <summary>How much of it lies over a point, 0 to 1: all of it in the core, nothing past its edge (on a wrapping world of this size, its nearest copy; zero: no wrap).</summary>
    public float Cover(Vector3 p, Vector2 world = default)
    {
        float d = DustStorm.Apart(p, Position, world).Length();
        float t = Math.Clamp((Radius - d) / (Radius * 0.5f), 0f, 1f);
        return Strength * t * t * (3f - 2f * t);
    }
}

/// <summary>How storm cells live, from data/weather.json.</summary>
public sealed class CellRules
{
    public int MaxCells { get; set; } = 4;

    /// <summary>A weather makes cells from this much rain (or its match in lightning).</summary>
    public float From { get; set; } = 0.15f;
    public float RadiusMin { get; set; } = 420f;
    public float RadiusMax { get; set; } = 800f;

    /// <summary>At full storm <see cref="MaxCells"/> stand within this far of anywhere, metres; a funnel forms only from a cell this near a point.</summary>
    public float Range { get; set; } = 2800f;

    /// <summary>A cell's speed as a share of the wind's.</summary>
    public float DriftShare { get; set; } = 0.7f;
    public float GrowSeconds { get; set; } = 30f;

    /// <summary>How long a cell lives, from the first of its growing to the last of its dying away, seconds.</summary>
    public float LifeSeconds { get; set; } = 600f;

    /// <summary>A front comes into sight (and forms) when it is this far from arriving, metres: the sky draws about this far.</summary>
    public float FrontSight { get; set; } = 15000f;

    /// <summary>The spacing of a front's cells along its edge, metres.</summary>
    public float FrontSpacing { get; set; } = 3400f;
}
