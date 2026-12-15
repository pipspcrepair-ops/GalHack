using System;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using Slice.Game;
using Slice.Vessels;
using SurvivalVitals.Model;

namespace Slice.Surface;

/// <summary>
/// The world's own air at a spot, whoever asks: a sleeper's suit out in it, and the rooms its structures and places hold, which ease
/// and drift toward it (root-fix T2.3: room air comes off the suit). T4.4 builds the one <c>Exposure(point)</c> query on this.
/// </summary>
public partial class SurfaceZone
{
    /// <summary>STAGING: tests' stand-in for space outside this world's rooms (as in orbit), or null: the world's own air.</summary>
    public Func<Pos, double, Exposure> SpaceStandIn;

    /// <summary>STAGING: tests' stand-in for the world's temperature field at a point, °C, from the field's own reading there; null: the field's.</summary>
    public Func<double, double> FieldStandIn;

    /// <summary>
    /// The planet at a place and time, as survival's model wants it: the world's temperature field today (its map's, °C), the
    /// weather's own swing on top, warmer by day and colder with height; the world's air at the head; the world's
    /// background radiation; a running climate node near it holding its band. <paramref name="raw"/> is the temperature before the
    /// node. Lava is the body's, not the air's: none here.
    /// </summary>
    public virtual Exposure Outside(Pos p, double time, out double raw)
    {
        if (SpaceStandIn != null)
        {
            Exposure space = SpaceStandIn(p, time);
            raw = space.Temperature;
            return space;
        }
        PlanetSurface.World.ClimateRules climate = Data.Rules.Climate;
        PlanetWorld planet = Planet;
        double x = Mathx.WrapX(p.X, planet.Width), z = Mathx.Wrap(p.Z, planet.Height);
        double baseline = planet.Map.Sample(planet.Map.Temperature, x, z);
        if (FieldStandIn != null) baseline = FieldStandIn(baseline);
        // The weather model's temperature is the world's base plus the weather's own change;
        // only the change is added here (the base is already in the field).
        double weather = Weather.Sim.Current.Temperature - Weather.Sim.BaseC;
        var here = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        double day = climate.DayNightSwing * Math.Clamp(ToSunAt(here).Y * 2f, -1f, 1f); // the world's sun there, not the sky's at the eye
        // The field is the ground's (its height's lapse in it): only the height over the ground there cools it more.
        double height = ClimateField.AtHeightC(0, Math.Max(0, p.Y - planet.Source.WaterLevel) - Math.Max(0, planet.Map.AboveSea(x, z)));
        // The world's air at the head; under water, nothing to breathe: the suit on its own oxygen (or held breath).
        var head = new Vector3((float)p.X, (float)p.Y + Slice.Player.Survivor.EyeHeight, (float)p.Z);
        var (oxygen, toxic) = Water.Under(head, out _) ? (0.0, false) : AirAt(head);
        // The world's background, and what a nuclear crater and its ring left in the ground here.
        double radiation = (climate.RadiationByArchetype.TryGetValue(planet.Spec.Archetype.ToString(), out double rad) ? rad : 0) + planet.RadiationAt(x, z)
            + StormFallout(planet, here);
        double temperature = baseline + weather + day + height;
        raw = temperature;
        var rules = Data.Rules.ClimateNode;
        foreach (Device d in Devices)
            if (d.IsClimate && d.Running && d.GlobalPosition.DistanceSquaredTo(here) <= rules.Radius * rules.Radius)
            {
                temperature = Math.Clamp(temperature, rules.LowC, rules.HighC);
                break;
            }
        return new Exposure(temperature, oxygen, radiation, null, planet.Palette.BiomeAt(x, z).ToString(), double.PositiveInfinity, toxic);
    }

    /// <summary>
    /// What a dust storm carries on a world a nuclear war blasted, RAD: the dust it lifts is the craters' fallout, a share of the
    /// strongest crater's reading, as deep as the point is in the storm. Nothing outside one, nothing on a world no blast touched.
    /// </summary>
    double StormFallout(PlanetWorld planet, Vector3 at)
    {
        float depth = Weather.Sim.DustDepth(at);
        if (depth <= 0f) return 0;
        float strongest = 0f;
        foreach (PoiGenerator.Gen.Strike b in planet.Blasts) strongest = MathF.Max(strongest, b.Rad);
        return depth * strongest * Data.Rules.Climate.DustFallout;
    }
}
