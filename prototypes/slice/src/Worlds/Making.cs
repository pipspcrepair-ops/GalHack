using System.Collections.Generic;
using Godot;
using PlanetSurface.Skies;
using Slice.Orbit;
using Slice.Surface;

namespace Slice.Worlds;

/// <summary>
/// One world's making (ARCHITECTURE.md 2: the world manager makes each world once, and every asker waits on that one making): the
/// orbit world a body is in, its surface first where it has ground, set up a piece at a time. Whoever asks steps it; it goes on at
/// most one piece an engine iteration, however many ask.
/// </summary>
public sealed class Making
{
    internal Making(Orbiter root) => Root = root;

    /// <summary>The body whose orbit world it is (<see cref="WorldManager.RootOf"/>).</summary>
    public Orbiter Root { get; }

    /// <summary>Its orbit world, once made (null before).</summary>
    public OrbitZone Orbit { get; internal set; }

    /// <summary>Its own body's surface, for a body with ground (null before, and for a giant, the star or a belt).</summary>
    public SurfaceZone Surface { get; internal set; }

    /// <summary>Ready to be entered.</summary>
    public bool Ready { get; private set; }

    internal IEnumerator<bool> Steps;
    ulong _steppedOn = ulong.MaxValue;

    /// <summary>One piece of it, once an engine iteration whoever asks: true once it is ready.</summary>
    public bool Step()
    {
        if (Ready) return true;
        ulong now = Engine.GetProcessFrames();
        if (now == _steppedOn) return false;
        _steppedOn = now;
        Ready = !Steps.MoveNext() || Steps.Current;
        return Ready;
    }
}
