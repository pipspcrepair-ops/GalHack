using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The space round a body with no ground (a gas giant, the star, a belt): the same zone as any world's orbit, its axes the
/// body's own, the body drawn by space's sky and solid at its true radius where that comes within the zone, with no globe,
/// no crossing and no surface. Its high orbit is far out (40 km round the smallest giant, 300 km round any star), so its
/// fixed centre is the point of it the zone was made to arrive at (<see cref="Centre"/>).
/// </summary>
public partial class OrbitZone
{
    /// <summary>The sky its space is lit by when it has no world below of its own: its system's anchor world's (the one star).</summary>
    SkySystem _lit;

    /// <summary>The body below has ground: a world, with a globe and a surface under its crossing (the orbit itself has none: <see cref="HasGround"/>).</summary>
    public bool HasGlobe => Below != null;

    /// <summary>Space's facts: no ground, air, oxygen or water anywhere in it, so its systems hold nothing of them.</summary>
    public override bool HasGround => false;
    public override bool HasAir => false;
    public override double Oxygen => 0;
    public override bool Toxic => false;
    public override bool HasWater => false;

    /// <summary>Space's air outside its rooms: none (<see cref="OrbitRules.SpaceRules.Vacuum"/>).</summary>
    public override SurvivalVitals.Model.Exposure Outside(SurvivalVitals.Model.Pos p, double time, out double raw)
    {
        SurvivalVitals.Model.Exposure vacuum = Rules.Space.Vacuum;
        raw = vacuum.Temperature;
        return vacuum;
    }

    public override double OutsideC(SurvivalVitals.Model.Pos p, double time, out double raw) => raw = Rules.Space.Vacuum.Temperature;

    /// <summary>Its system, seen from its body: its days are its system's on the galaxy clock.</summary>
    public override StarSystem Seen => Home.Seen;

    /// <summary>Space doesn't wrap: every point is its own nearest copy.</summary>
    public override Vector3 NearestCopy(Vector3 p, Vector3 to) => p;

    /// <summary>No ground in space: what's knocked off or blown up here is hull grey.</summary>
    public override Color ChipColor(TerrainDigging.Terrain.CellMaterial material, Vector3 at) => new(0.5f, 0.45f, 0.4f);

    public override Color Grit(Vector3 at) => ChipColor(TerrainDigging.Terrain.CellMaterial.Rock, at) with { A = 0.5f };

    /// <summary>Set up and complete (<see cref="Ready"/>): space arrives whole.</summary>
    public override bool Arrived => Ready;

    /// <summary>Where its fixed centre stands from its body's, in the body's frame, m: given as it is made, never moved.</summary>
    public N.Vector3 Centre { init => Home.Shift = -value; }

    /// <summary>The space round <paramref name="frame"/>, a body of <paramref name="system"/>, lit as <paramref name="light"/> (its anchor world's sky) has it.</summary>
    public OrbitZone(Orbiter frame, StarSystem system, SkySystem light, GameData data, OrbitRules rules)
    {
        Name = "Orbit";
        Data = data;
        Rules = rules;
        Spec = system.Home.Spec;
        Gap = rules.Crossing.Gap;
        _lit = light;
        StarSystem model = system.SeenFrom(frame);
        float r = (float)Math.Max(frame.Radius, 1.0);
        Home = new Celestial(frame, home: true)
        {
            Seen = model, GlobeRadius = r, AtmosphereRadius = r, ShellRadius = r, Ceiling = 0f, Reach = float.PositiveInfinity,
            Map = new GlobeMap(Math.Tau * r, Math.PI * r, r),
        };
        Bodies.Add(Home);
        _preparedOf = Generation.Now;
        _preparing = Task.FromResult<(GlobePaint, List<DerelictPlan>)>((null, new List<DerelictPlan>()));
    }
}
