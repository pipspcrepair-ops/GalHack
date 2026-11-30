using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The space round a body with no ground (a gas giant, the star, a belt): the same zone as any world's orbit, its frame
/// the body's own, the body drawn by space's sky and solid at its true radius, with no globe, no crossing and no surface.
/// A giant's moons are added to it as any world's are (<see cref="AddMoon"/>).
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

    /// <summary>Space's hour: the system's one clock's.</summary>
    public override double TimeOfDay => Days() - Math.Floor(Days());

    /// <summary>Space doesn't wrap: every point is its own nearest copy.</summary>
    public override Vector3 NearestCopy(Vector3 p, Vector3 to) => p;

    /// <summary>No ground in space: what's knocked off or blown up here is hull grey.</summary>
    public override Color ChipColor(TerrainDigging.Terrain.CellMaterial material, Vector3 at) => new(0.5f, 0.45f, 0.4f);

    public override Color Grit(Vector3 at) => ChipColor(TerrainDigging.Terrain.CellMaterial.Rock, at) with { A = 0.5f };

    /// <summary>Set up and complete (<see cref="Ready"/>): space arrives whole.</summary>
    public override bool Arrived => Ready;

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
        Anchor = Home;
        _preparedOf = Generation.Now;
        _preparing = Task.FromResult<(GlobePaint, List<DerelictPlan>)>((null, new List<DerelictPlan>()));
    }

    /// <summary>
    /// Everything in the zone moved by <paramref name="by"/> the other way, rigidly (the bodies, what floats, the globes): a
    /// point far out in it (an arrival by a giant's far moon, or in the star's high orbit) becomes its origin, where floats
    /// are finest. Nothing changes to the eye.
    /// </summary>
    public void Recentre(N.Vector3 by)
    {
        bool made = IsNodeReady(); // set up: its bodies and loot made
        if (made)
            foreach (Body b in Physics.Bodies)
            {
                if (b.Frame != null) continue; // riders stay where they are aboard
                b.Position -= by;
                BodyBinding binding = Host.BindingOf(b);
                binding?.Teleport();
                binding?.Node.ResetPhysicsInterpolation();
            }
        if (made)
            foreach (Slice.Items.Lootable l in Loot.All)
            {
                l.Position -= new Godot.Vector3(by.X, by.Y, by.Z);
                if (l.Node != null) l.Node.GlobalPosition = l.Position;
            }
        foreach (Celestial c in Bodies)
        {
            c.Shift -= by;
            c.ShiftWas -= by;
            Placed(c);
        }
        Move();
    }
}