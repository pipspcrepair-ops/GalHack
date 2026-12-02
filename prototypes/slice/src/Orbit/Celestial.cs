using System;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// One body with ground in the orbit zone: the start world or one of its moons. Its globe is drawn
/// from its own map (<see cref="Globe"/>), it stands where the system has it (<see cref="StarSystem"/>,
/// on the one clock), and under its crossing it has a surface of its own to land on (<see cref="Surface"/>).
///
/// <para><b>Frames.</b> Each body's globe frame is its own map's (<see cref="GlobeMap"/>), turning
/// with its spin. In the zone's world it stands at <c>world = Turn × globe + Shift</c>. The zone's own
/// body (<see cref="OrbitZone.Home"/>) is its fixed frame and holds still for good; the others move round
/// it as the system says, and whatever is within a moon's reach is carried along with it.</para>
/// </summary>
public sealed class Celestial
{
    /// <summary>The body in the system.</summary>
    public readonly Orbiter Body;

    /// <summary>The start world (the first body, which owns the system).</summary>
    public readonly bool IsHome;

    /// <summary>The world its surface is made from, once made.</summary>
    public PlanetWorld World { get; internal set; }

    /// <summary>The zone you land in: the start world's surface, or the moon's own.</summary>
    public SurfaceZone Surface { get; internal set; }

    public GlobeMap Map { get; internal set; }
    public Globe Globe { get; internal set; }
    public float GlobeRadius { get; internal set; }
    public float AtmosphereRadius { get; internal set; }

    /// <summary>Crossing under this radius is the descent onto it.</summary>
    public float ShellRadius { get; internal set; }

    /// <summary>Its surface's crossing height, m in its surface's frame.</summary>
    public float Ceiling { get; internal set; }

    /// <summary>Its sea's level in its surface's frame, m (its record's, <see cref="Planets.Gen.PlanetSpec.Sea"/>): where its globe's ground stands.</summary>
    public float Sea { get; internal set; }

    /// <summary>Within this distance of its centre it carries what is near it along and is the body below, m.</summary>
    public float Reach { get; internal set; }

    /// <summary>Its globe is set up and drawn.</summary>
    public bool Ready { get; internal set; }

    /// <summary>The globe's place in the world: world = Turn × globe + Shift.</summary>
    public N.Quaternion Turn { get; internal set; } = N.Quaternion.Identity;
    public N.Vector3 Shift { get; internal set; }

    /// <summary>Where it stood last tick (what it carries moves by the change).</summary>
    internal N.Quaternion TurnWas = N.Quaternion.Identity;
    internal N.Vector3 ShiftWas;
    internal bool Moved;

    /// <summary>The anchor of a touching orbit world this stands for, seen from another (<see cref="OrbitZone.See"/>), or null.</summary>
    public Celestial Across { get; init; }

    /// <summary>The system as seen from it (its own spin): the start world's own model for the start world.</summary>
    internal StarSystem Seen;

    /// <summary>The node its ring and other globe-framed things hang on.</summary>
    internal Node3D Sphere;

    /// <summary>A moon's globe being painted from its surface's map (off the main thread), then set up a piece a frame.</summary>
    internal System.Threading.Tasks.Task<GlobePaint> Painting;
    internal System.Collections.Generic.IEnumerator<int> SettingUp;

    public Celestial(Orbiter body, bool home)
    {
        Body = body;
        IsHome = home;
    }

    /// <summary>"world" for the start world (the system's own model sees from it); any other body by its name.</summary>
    public string Name => IsHome && Seen?.Origin == null ? "world" : Charts.Tidy(Body.Name);

    public N.Vector3 ToWorld(N.Vector3 globe) => Shift + N.Vector3.Transform(globe, Turn);
    public N.Vector3 ToGlobe(N.Vector3 world) => N.Vector3.Transform(world - Shift, N.Quaternion.Conjugate(Turn));

    /// <summary>Its centre in the world.</summary>
    public Vector3 Centre => Shift.ToGodot();

    /// <summary>Its surface's height at a point, m in its surface's frame (its globe's ground is its sea level).</summary>
    public float Height(Vector3 world) => SurfaceHeight(ToGlobe(world.ToNumerics()).Length());

    /// <summary>Height above its shell, m.</summary>
    public float AboveShell(Vector3 world) => ToGlobe(world.ToNumerics()).Length() - ShellRadius;

    public float SurfaceHeight(float radius) => radius - GlobeRadius + Sea;
    public float RadiusFor(float height) => GlobeRadius + height - Sea;

    /// <summary>The turn from a place on its map's own frame (east, up, south) to the zone's world.</summary>
    public N.Quaternion SurfaceTurn(double x, double z) => N.Quaternion.Normalize(Turn * Map.Frame(x, z));

    /// <summary>The point of the zone's world over a place on its map at a height in its surface's frame (a crossing's end in orbit).</summary>
    public N.Vector3 FromSurface(double x, double z, float height) => ToWorld(N.Vector3.Transform(new N.Vector3(0f, RadiusFor(height), 0f), Map.Frame(x, z)));

    /// <summary>The map place under a world point (map metres, east and south).</summary>
    public (double x, double z) Under(Vector3 world) => Map.MapPoint(ToGlobe(world.ToNumerics()));

    /// <summary>Its globe frame at a moment, in the system's frame: its own map's axes as they have turned.</summary>
    internal StarSystem.Orientation Orient(double days) => Seen.Orient(days);
}
