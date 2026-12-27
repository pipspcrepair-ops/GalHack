using System;
using GalHack.Physics.Engine;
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
    /// weather's own swing on top, the swing its light gives it (<see cref="WarmthAt"/>: colder the longer in shadow, warmer the longer
    /// lit) and colder with height; the world's air at the head; the world's
    /// background radiation; a running climate node near it holding its band (<see cref="OutsideC"/>). <paramref name="raw"/> is the
    /// temperature before the node. Lava is the body's, not the air's: none here.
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
        var here = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        // The world's air at the head; under water, nothing to breathe: the suit on its own oxygen (or held breath).
        var head = new Vector3((float)p.X, (float)p.Y + Slice.Player.Survivor.EyeHeight, (float)p.Z);
        var (oxygen, toxic) = Water.Under(head, out _) ? (0.0, false) : AirAt(head);
        // The world's background, and what a nuclear crater and its ring left in the ground here.
        double radiation = (climate.RadiationByArchetype.TryGetValue(planet.Spec.Archetype.ToString(), out double rad) ? rad : 0) + planet.RadiationAt(x, z)
            + StormFallout(planet, here);
        return new Exposure(OutsideC(p, time, out raw), oxygen, radiation, null, planet.Palette.BiomeAt(x, z).ToString(), double.PositiveInfinity, toxic);
    }

    /// <summary>The temperature of <see cref="Outside"/> alone, °C, and before a climate node's hold on it (<paramref name="raw"/>): all that food lying there needs.</summary>
    public virtual double OutsideC(Pos p, double time, out double raw)
    {
        if (SpaceStandIn != null) return raw = SpaceStandIn(p, time).Temperature;
        PlanetWorld planet = Planet;
        double x = Mathx.WrapX(p.X, planet.Width), z = Mathx.Wrap(p.Z, planet.Height);
        double baseline = planet.Map.Sample(planet.Map.Temperature, x, z);
        if (FieldStandIn != null) baseline = FieldStandIn(baseline);
        // The weather model's temperature is the world's base plus the weather's own change;
        // only the change is added here (the base is already in the field).
        double weather = Weather.Sim.Current.Temperature - Weather.Sim.BaseC;
        double light = WarmthAt(x, p.Y, z, baseline); // the world's own light there, not the sky's at the eye
        // The field is the ground's (its height's lapse in it): only the height over the ground there cools it more.
        double height = ClimateField.AtHeightC(0, Math.Max(0, p.Y - planet.Source.WaterLevel) - Math.Max(0, planet.Map.AboveSea(x, z)));
        raw = baseline + weather + light + height;
        var here = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        var rules = Data.Rules.ClimateNode;
        foreach (Device d in Devices)
            if (d.IsClimate && d.Running && d.GlobalPosition.DistanceSquaredTo(here) <= rules.Radius * rules.Radius) return Math.Clamp(raw, rules.LowC, rules.HighC);
        return raw;
    }

    /// <summary>A place's closed room's temperature, °C: its air's, held in a climate node's band where one runs in it (<paramref name="outside"/> and <paramref name="raw"/>: <see cref="OutsideC"/> there).</summary>
    public double ClosedRoomC(Slice.Player.RoomAir air, double outside, double raw) =>
        outside != raw ? Math.Clamp(air.Temperature, Data.Rules.ClimateNode.LowC, Data.Rules.ClimateNode.HighC) : air.Temperature;

    /// <summary>
    /// The temperature that reaches a thing lying at a point (its bottom, <paramref name="up"/> out of the face under it), °C: what a
    /// sleeper standing there feels, by the same sources (<see cref="Slice.Player.Suit.Exposure"/>): the air of the sealed room of the
    /// structure it is in, else of a place's closed room, else the world's own.
    /// </summary>
    public double TemperatureAt(Vector3 at, Vector3 up)
    {
        double outside = OutsideC(new Pos(at.X, at.Y, at.Z), Game.Clock, out double raw);
        System.Numerics.Vector3 above = (at + up * 0.5f).ToNumerics();
        foreach (Vessel v in Vessels)
            if (v.Structure.Core != null && v.RoomAt(above) is { } room) return v.AirOf(room)?.Temperature ?? outside;
        return Places.PlaceAt(at) is { Ready: true } place && place.AirAt(at) is { } air ? ClosedRoomC(air, outside, raw) : outside;
    }

    /// <summary>The rate food lying at a point ages at now, by the temperature there (<see cref="TemperatureAt"/>).</summary>
    public double FoodRate(Vector3 at, Vector3 up) => Data.Rules.Food.RateAt(TemperatureAt(at, up));

    /// <summary>The same, for what a bag, a body or a device holds.</summary>
    public double FoodRate(IPlaced thing) => Data.Rules.Food.RateAt(TemperatureAt(thing));

    /// <summary>The temperature that reaches a thing, °C, by its true place, whatever holds it.</summary>
    public double TemperatureAt(IPlaced thing)
    {
        Transform3D at = TruePlace(thing);
        return TemperatureAt(at.Origin, at.Basis.Y);
    }

    /// <summary>The cell a spot's light is read for (<see cref="WarmthAt"/>): metres across and up.</summary>
    public const double WarmthCell = 32, WarmthCellUp = 4;

    SpotWarmth _warmth;

    /// <summary>Its spots' warmth from their light (<see cref="SpotWarmth"/>), made with the world.</summary>
    public SpotWarmth Warmth => _warmth ??= new SpotWarmth(Seen, Planet.Spec.Sunlight.Habitable, Planet.Spec.Air.Thickness);

    /// <summary>
    /// The swing on the field at a point of the map (x and z wrapped) today, °C, from the world's light there (<see cref="SpotWarmth.At"/>):
    /// read for the middle of its cell, <see cref="WarmthCell"/> across and <see cref="WarmthCellUp"/> up, so a place's rooms and the
    /// structures round them share one search. <paramref name="fieldC"/> is the field's own reading there.
    /// </summary>
    public double WarmthAt(double x, double y, double z, double fieldC)
    {
        long i = (long)Math.Floor(x / WarmthCell), j = (long)Math.Floor(z / WarmthCell), k = (long)Math.Floor(y / WarmthCellUp);
        var middle = new Vector3((float)((i + 0.5) * WarmthCell), (float)((k + 0.5) * WarmthCellUp), (float)((j + 0.5) * WarmthCell));
        var (longitude, colatitude) = GlobeAt(middle);
        long cell = (i << 42) | ((j & 0x1FFFFF) << 21) | ((k + (1 << 20)) & 0x1FFFFF);
        return Warmth.At(cell, longitude, colatitude, middle.Y, Days, fieldC + 273.15);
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
