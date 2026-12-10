using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using Planets.Gen;
using Planets.Look;

namespace PlanetSurface.Skies;

public enum OrbiterKind { Star, Planet, GasGiant, Moon, Belt }

/// <summary>A position or direction in metres, in doubles: a system is far too wide for floats.</summary>
public readonly record struct D3(double X, double Y, double Z)
{
    public static D3 operator +(D3 a, D3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static D3 operator -(D3 a, D3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static D3 operator *(D3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public double Dot(D3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public D3 Cross(D3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => Math.Sqrt(Dot(this));
    public D3 Normalized => this * (1.0 / Length);
}

/// <summary>
/// What a start system's bodies are marked as holding (the drive and ship materials; never a jump fuel). A drive's mark
/// sits on its real deposits (<see cref="DepositField.DriveKinds"/>): the warp drive's on the airless fuel moon, the fold
/// drive's on a high-gravity world.
/// </summary>
public static class Deposit
{
    // No marker for warp fuel or fold fuel, ever: they are found by going there.
    public const string WarpDrive = "warp-drive-materials";
    public const string FoldDriveMaterials = "fold-drive-materials";
    public const string CapitalMaterials = "capital-ship-materials";
}

/// <summary>
/// A body's ring, one fact of its record (T2.9): its inner and outer edges in the body's radii, its colour (its brightness is
/// in it) and the seed of its bands (0 to 1). It lies in the body's equator (<see cref="Orbiter.Axis"/>). Every view draws it
/// from here.
/// </summary>
public readonly record struct Ring(double Inner, double Outer, Rgb Color, float Band);

/// <summary>One real thing in a system: a star, a world, a moon, a belt. Anything seen in any sky is one of these.</summary>
public sealed record Orbiter
{
    public string Name { get; init; } = "";
    public OrbiterKind Kind { get; init; }
    /// <summary>What it circles; null for the star.</summary>
    public Orbiter Parent { get; init; }
    /// <summary>Its own radius, m. A belt has none: it is a band of rock at <see cref="Orbit"/>.</summary>
    public double Radius { get; internal set; }
    /// <summary>Its own seed, from the system's: the same for everyone.</summary>
    public ulong Seed { get; internal set; }
    /// <summary>The world you would land on: its type read from its zone. Null for what has no ground (the star, giants, belts).</summary>
    public PlanetSpec Spec { get; internal set; }
    /// <summary>What the star and the giants have instead of ground: bands, storms, spots. Null for everything else.</summary>
    public Geography Geography { get; internal set; }
    /// <summary>The radius of its orbit round <see cref="Parent"/>, m.</summary>
    public double Orbit { get; init; }
    /// <summary>Days per orbit, in the home world's days.</summary>
    public double Period { get; init; } = 1.0;
    /// <summary>Days per turn on its own axis, in the home world's days.</summary>
    public double DayLength { get; init; } = 1.0;
    /// <summary>Where on its orbit it stood at day 0, in turns.</summary>
    public double Phase0 { get; init; }
    public double Inclination { get; init; }
    public double Node { get; init; }
    /// <summary>A belt's width, m.</summary>
    public double BeltWidth { get; init; }
    /// <summary>Its habitable distance: its true orbit over the square root of its star's brightness. Sunlight is 1 / h².</summary>
    public double Habitable { get; init; }
    /// <summary>What it holds: <see cref="Deposit"/>.</summary>
    public List<string> Deposits { get; } = new();
    /// <summary>Its temperature with no air, K, from its sunlight.</summary>
    public double Temperature { get; init; }
    /// <summary>Its zone, 1 (furnace) to 8 (deep): <see cref="StarSystem.ZoneAt"/>. 4 is the heart of the habitable band.</summary>
    public int Zone { get; init; }
    public Rgb Color { get; init; }
    public Rgb Band { get; init; }
    /// <summary>Its ring, if it has one (a moon never has: owner, 17 Nov). Every view draws it from here.</summary>
    public Ring? Ring { get; internal set; }
    /// <summary>
    /// Its axis in the system's frame: it turns on it (<see cref="StarSystem.Turned"/>), and its equator is the plane its ring
    /// and its near moons lie in. A giant's is tilted from the system's pole (<see cref="StarSystem.GiantAxis"/>); the start
    /// world's is its own (<see cref="StarSystem.Axis"/>); every other world's and moon's is the pole.
    /// </summary>
    public D3 Axis { get; internal set; } = new(0, 1, 0);
}

/// <summary>A point on a world, resolved upward: which world, where on it, and where that is in the system at this moment.</summary>
public readonly record struct Whereabouts(Orbiter World, double Longitude, double Colatitude, double Altitude, D3 InSystem);

/// <summary>A body as seen from one eye at one moment. Every direction is in the home globe's frame.</summary>
public readonly record struct Sighting(Orbiter Body, D3 Direction, double Distance, float Angular, D3 ToItsLight);

/// <summary>
/// The one source of truth for where everything in a system is: the star, every world, every moon,
/// each on a real orbit, at any moment. The surface's sky and space's sky both read it, so a body is
/// in the same direction, at the same size and in the same phase from any eye: only the air between
/// changes how it looks. Nothing here is a backdrop, and nothing is placed by a crossing.
///
/// Frames: the system's own is fixed to the stars with the star at the origin, orbits round its Y
/// axis. The home globe's is the one <c>GlobeMap</c> uses (the map's north pole +Y): it turns in the
/// system's frame with the day. <see cref="Orient"/> is the turn between them: it is what makes the
/// map's clock true, so the clock's noon is noon at <see cref="NoonLongitude"/>.
///
/// It is live, and has no state of its own: every position comes from one clock, days since the
/// system's day 0, whose fraction is the time of day. A save holds that one number. Planets and
/// moons move along their orbits as it runs, with years short enough (<see cref="TemperateYearDays"/>)
/// that the movement shows in play.
///
/// It is the middle of a hierarchy that works both ways: <see cref="StarKey"/> names this star to the
/// galaxy's catalogue, <see cref="Bodies"/>, <see cref="Under"/> and <see cref="Position"/> feed the
/// system and high-orbit maps, and <see cref="Up"/> and <see cref="Locate"/> take any point on a
/// world up to its orbit, its place in the system and its star.
///
/// The build follows docs/solar-systems.md: everything is worked in h, the habitable distance, then
/// squeezed once for the chart, and bodies keep the 1:2,500 ruler of the worlds. Not yet in: the
/// 40 world types read from the zones, trojans, the system exceptions and binaries, and a start star
/// that doesn't still suit the planet (<c>SkySystem.PickStar</c> runs the old way round). Add to
/// <see cref="Bodies"/> however the recipe grows, and every view picks them up.
/// </summary>
public sealed class StarSystem
{
    /// <summary>
    /// A world's radius from its map's width, m: the map's width is its equator (true scale; the owner kept the globe
    /// as it is, 22 Nov). The one rule every body's <see cref="Orbiter.Radius"/> comes from.
    /// </summary>
    public static double RadiusOf(double widthMetres) => widthMetres / Math.Tau;

    /// <summary>One chart AU, m. Distances have their own ruler: the worlds' would put it at 60,000 km.</summary>
    public const double AuMetres = 4e6;

    /// <summary>Under this a body would be less than a pixel or so: it is drawn this size, in every view, as a point of light is.</summary>
    public const float LeastAngular = 0.0011f;

    /// <summary>The least ratio between two neighbouring orbits round the star, in h: a chain's own smallest step.</summary>
    public const double LeastOrbitStep = 1.45;

    /// <summary>The least ratio between two moons' orbits round one parent.</summary>
    public const double LeastMoonStep = 1.25;

    /// <summary>
    /// Where a start world's thruster moon stands, centre to centre, in the world's radii. Empyrion's
    /// scenarios put a planet's moon 8.3 to 12.3 km from the planet in its orbit playfield
    /// (Default Akua-Omicron's Sectors.yaml: Akua Moon 11.5 km, Omicron Moon 11.8 km, Oscutune Moon
    /// 8.3 km); for a 16 km start world and an 8 km moon this range leaves that much open space
    /// between the top of the world's crossing band and the moon's ground: about 45 s to a minute at
    /// a vessel's 200 m/s.
    /// </summary>
    public const double ThrusterMoonFrom = 5.5, ThrusterMoonTo = 7.0;

    /// <summary>The farthest the fuel moon may stand from a start world's centre, in its radii.</summary>
    public const double ThrusterReachRadii = ThrusterMoonTo;

    /// <summary>The radius of the biggest world you can land on (the largest width, <see cref="PlanetSpec.Widths"/>), m.</summary>
    public static readonly double LargestLandableRadius = RadiusOf(PlanetSpec.Widths[^1] * 1000.0);

    /// <summary>A giant's radius: eight to eleven of the home world's, and always bigger than the biggest world you could land on (so the star, bigger still, and every giant out-size every world).</summary>
    static double GiantRadius(double homeRadius, float roll) => Math.Max(homeRadius * (8.0 + 3.0 * roll), LargestLandableRadius * 1.5);

    /// <summary>The longitude whose solar time the game's clock tells, radians: the map's middle, where start sites stand.</summary>
    public const double NoonLongitude = Math.PI;

    /// <summary>A temperate world's year, game days: the one number that sets how fast the system runs (data: orbit.json).</summary>
    public static double TemperateYearDays = 24.0;

    /// <summary>
    /// How much bigger stars stand in the sky than at the chart's plain scale (data: orbit.json):
    /// a sun you notice, a sci-fi cover's. The one number every star's size in every sky comes
    /// from; its light is the world's own, never brighter for being bigger.
    /// </summary>
    public static double StarSkyScale = 3.0;

    /// <summary>The fastest a moon goes round its parent, m/s: slower than a vessel in space, so one can always be caught. Its month is lengthened to fit.</summary>
    public static double MoonSpeedCap = 50.0;

    /// <summary>
    /// How orbits tilt (owner, 22 Nov: "Moons don't necessarily orbit on the same plane, same with planets. Look at our
    /// solar system, it's not a flat plane"), in degrees and shares, after the solar system's own spread.
    /// </summary>
    public sealed record OrbitPlanes
    {
        /// <summary>Most worlds round the star lie within this of the system's plane.</summary>
        public double Planets { get; init; } = 7.0;
        /// <summary>The share of worlds past the frost line tilted further, and how far.</summary>
        public double OuterShare { get; init; } = 0.1;
        public double Outer { get; init; } = 20.0;
        /// <summary>The share of them that are wanderers, and how far out of the plane those go.</summary>
        public double WandererShare { get; init; } = 0.02;
        public double Wanderer { get; init; } = 40.0;
        /// <summary>Moons nearer than this many of their parent's radii are locked to it, on its equator (where its rings lie) within <see cref="NearMoons"/>.</summary>
        public double LockedRadii { get; init; } = 10.0;
        public double NearMoons { get; init; } = 3.0;
        /// <summary>Moons farther out spread up to this from the system's plane.</summary>
        public double FarMoons { get; init; } = 30.0;
        /// <summary>The share of far moons that are captured bodies, at this range of tilt: steep, or past 90 going round backwards.</summary>
        public double CapturedShare { get; init; } = 0.1;
        public double CapturedFrom { get; init; } = 45.0;
        public double CapturedTo { get; init; } = 170.0;
    }

    /// <summary>The one table every orbit's plane is rolled from.</summary>
    public static OrbitPlanes Planes = new();

    /// <summary>The galaxy catalogue's key for this star.</summary>
    public ulong StarKey { get; private set; }

    /// <summary>What its star is (<see cref="StarModel"/>): the catalogue's kind, kept through to every sky of the system.</summary>
    public StarKind Kind { get; private set; }

    public Orbiter Star { get; private set; }
    public Orbiter Home { get; private set; }
    /// <summary>The giant this world circles, if it is a moon of one.</summary>
    public Orbiter Neighbour { get; private set; }
    public IReadOnlyList<Orbiter> Bodies => _bodies;
    /// <summary>The moon a start can reach on thrusters alone, with warp fuel and what a warp drive takes.</summary>
    public Orbiter FuelMoon { get; private set; }
    public double Luminosity { get; private set; }
    /// <summary>The chart's spread for this star: chart distance = spread × h^0.7 AU.</summary>
    public double Spread { get; private set; }
    public double Tilt { get; private set; }

    /// <summary>A full day-night cycle on its anchor, real minutes: the clock every world of it keeps (its moons' months are capped by it).</summary>
    public float DayMinutes { get; private set; } = 24f;

    /// <summary>The globe's spin axis in the system's frame.</summary>
    public D3 Axis { get; private set; } = new(0, 1, 0);

    readonly List<Orbiter> _bodies = new();

    /// <summary>Seen from a body other than the start world: its globe turns by its own spin (<see cref="Turned"/>).</summary>
    bool _spun;

    /// <summary>The system as its start world sees it (itself, unless this is <see cref="SeenFrom"/> another body).</summary>
    public StarSystem Origin { get; private set; }

    /// <summary>
    /// The same system, the same bodies on the same clock, seen from another of its bodies: that
    /// body is <see cref="Home"/>, and its globe's frame is its own map's (its axis, its spin). A
    /// moon's surface sky reads this, so from the moon the start world hangs where it really is.
    /// </summary>
    public StarSystem SeenFrom(Orbiter body)
    {
        if (body == null || body == Home) return this;
        StarSystem origin = Origin ?? this;
        if (body == origin.Home) return origin;
        var s = new StarSystem
        {
            StarKey = StarKey, Kind = Kind, Star = Star, Home = body, FuelMoon = FuelMoon, Luminosity = Luminosity, Spread = Spread, Tilt = Tilt, DayMinutes = DayMinutes,
            Neighbour = body.Parent?.Kind == OrbiterKind.GasGiant ? body.Parent : null, Axis = body.Axis, _spun = true, Origin = origin,
        };
        s._bodies.AddRange(_bodies);
        return s;
    }

    // ---- Where things are ----------------------------------------------------------------------

    /// <summary>A body's position in the system's frame, m.</summary>
    public D3 Position(Orbiter b, double days)
    {
        D3 p = new(0, 0, 0);
        for (; b?.Parent != null; b = b.Parent)
        {
            // Moons go round the way every body turns (prograde, as Turned and Orient spin them): a near moon,
            // its month close to its world's day, keeps nearly still over it, a short flight off as Empyrion's are.
            double a = (days / b.Period + b.Phase0) * Math.Tau * (b.Parent.Kind == OrbiterKind.Star ? 1.0 : -1.0);
            double x = Math.Cos(a) * b.Orbit, z = Math.Sin(a) * b.Orbit;
            double y = z * Math.Sin(b.Inclination);
            z *= Math.Cos(b.Inclination);
            double cn = Math.Cos(b.Node), sn = Math.Sin(b.Node);
            p += new D3(x * cn + z * sn, y, z * cn - x * sn);
        }
        return p;
    }

    /// <summary>A body, then what it circles, on up to the star.</summary>
    public IEnumerable<Orbiter> Up(Orbiter b)
    {
        for (; b != null; b = b.Parent) yield return b;
    }

    /// <summary>What circles a body directly.</summary>
    public IEnumerable<Orbiter> Under(Orbiter parent)
    {
        foreach (Orbiter b in _bodies)
            if (b.Parent == parent) yield return b;
    }

    /// <summary>A point on the home world at a moment, taken up into the system.</summary>
    public Whereabouts Locate(double longitude, double colatitude, double altitude, double days)
    {
        var (_, up, _) = FrameAt(longitude, colatitude);
        return new Whereabouts(Home, longitude, colatitude, altitude, Position(Home, days) + Orient(days).ToSystem(up * (Home.Radius + altitude)));
    }

    /// <summary>How far a body has turned on its axis at a moment, radians.</summary>
    public static double SpinOf(Orbiter b, double days) => days / b.DayLength * Math.Tau;

    /// <summary>A body's axis and the way its map's zero longitude faces at a moment, in the system's frame.</summary>
    public (D3 Axis, D3 Zero) Turned(Orbiter b, double days)
    {
        D3 axis = b.Axis;
        D3 side = Math.Abs(axis.Y) > 0.9 ? new D3(1, 0, 0) : new D3(0, 1, 0);
        side = (side - axis * side.Dot(axis)).Normalized;
        double spin = SpinOf(b, days);
        return (axis, side * Math.Cos(spin) + axis.Cross(side) * Math.Sin(spin));
    }

    /// <summary>The home globe's axes in the system's frame.</summary>
    public readonly record struct Orientation(D3 X, D3 Y, D3 Z)
    {
        public D3 ToSystem(D3 g) => X * g.X + Y * g.Y + Z * g.Z;
        public D3 ToGlobe(D3 s) => new(X.Dot(s), Y.Dot(s), Z.Dot(s));
    }

    /// <summary>
    /// How the globe stands at a moment. <paramref name="days"/> counts days from noon-less day 0:
    /// its fraction is the time of day at <see cref="NoonLongitude"/>, 0.5 being noon, so the turn is
    /// worked from where the star is rather than kept as a spin of its own.
    /// </summary>
    public Orientation Orient(double days)
    {
        if (_spun)
        {
            // Another body's own spin, as its surface map and every sky that draws it have it (Turned).
            var (axis, zero) = Turned(Home, days);
            return new Orientation(axis.Cross(zero), axis, zero);
        }
        D3 a = Axis, toStar = (Position(Star, days) - Position(Home, days)).Normalized;
        D3 sub = (toStar - a * toStar.Dot(a)).Normalized; // the sub-solar meridian
        double hour = (days - Math.Floor(days) - 0.5) * Math.Tau;
        D3 east = a.Cross(sub);
        D3 m = sub * Math.Cos(hour) + east * Math.Sin(hour);
        D3 e = a.Cross(m);
        D3 z = m * Math.Cos(NoonLongitude) - e * Math.Sin(NoonLongitude);
        return new Orientation(a.Cross(z), a, z);
    }

    /// <summary>
    /// The star's disc, its angular radius: its real radius over the world's distance from it.
    /// The one size every sky draws the sun at (SkyRig.ShowSun), on the ground, through the climb
    /// and in orbit, so it never changes size on the way up.
    /// </summary>
    public float SunAngular => See(Star, 0.0, new D3(0, Home.Radius, 0)).Angular;

    // ---- Eclipses -----------------------------------------------------------------------------------

    /// <summary>
    /// How much of a disc of angular radius <paramref name="a"/> a disc of radius <paramref name="b"/>
    /// hides, their centres <paramref name="c"/> apart (radians; small angles): 0 to 1. The two
    /// circles' overlap over the first's area.
    /// </summary>
    public static double Covered(double a, double b, double c)
    {
        if (a <= 0.0 || b <= 0.0 || c >= a + b) return 0.0;
        if (c <= Math.Abs(b - a)) return b >= a ? 1.0 : b * b / (a * a);
        double a2 = a * a, b2 = b * b, c2 = c * c;
        double lens = a2 * Math.Acos(Math.Clamp((c2 + a2 - b2) / (2.0 * c * a), -1.0, 1.0))
                    + b2 * Math.Acos(Math.Clamp((c2 + b2 - a2) / (2.0 * c * b), -1.0, 1.0))
                    - 0.5 * Math.Sqrt(Math.Max(0.0, (-c + a + b) * (c + a - b) * (c - a + b) * (c + a + b)));
        return Math.Clamp(lens / (Math.PI * a2), 0.0, 1.0);
    }

    /// <summary>
    /// An eclipse at a point of the system (its frame, m): how much of the star's disc the bodies
    /// between hide (0 none, 1 total), and the one that hides the most. <paramref name="except"/>
    /// is the body the point is on or in. The one answer every view takes its light from: the
    /// ground's sun and sky, the orbit's sun, a moon in a world's shadow, the shadow on a globe.
    /// </summary>
    public (double Covered, Orbiter By) EclipseAt(double days, D3 at, Orbiter except = null)
    {
        D3 toStar = Position(Star, days) - at;
        double starDistance = toStar.Length;
        if (starDistance <= Star.Radius) return (0.0, null);
        D3 sunDir = toStar * (1.0 / starDistance);
        double sun = Math.Asin(Math.Min(Star.Radius / starDistance, 1.0)), open = 1.0, most = 0.0;
        Orbiter by = null;
        foreach (Orbiter b in _bodies)
        {
            if (b.Kind is OrbiterKind.Star or OrbiterKind.Belt || b == except || b.Radius <= 0.0) continue;
            D3 to = Position(b, days) - at;
            double distance = to.Length;
            if (distance <= b.Radius || distance >= starDistance) continue;
            double size = Math.Asin(Math.Min(b.Radius / distance, 1.0));
            double apart = Math.Acos(Math.Clamp(to.Dot(sunDir) / distance, -1.0, 1.0));
            if (apart >= sun + size) continue;
            double f = Covered(sun, size, apart);
            open *= 1.0 - f;
            if (f > most) (most, by) = (f, b);
        }
        return (1.0 - open, by);
    }

    /// <summary>
    /// What can shadow a body now, for drawing its eclipses point by point (an umbra with a soft
    /// penumbra): the bodies between it and the star whose shadow can fall somewhere on it, nearest
    /// the sun's line first, into <paramref name="into"/>. Returns the star's angular radius from the
    /// body. The one answer every view shades a body by: the sky's moons, space's far looks, the globes.
    /// </summary>
    public double Casters(Orbiter body, double days, List<Orbiter> into)
    {
        into.Clear();
        _gaps.Clear();
        D3 at = Position(body, days), toStar = Position(Star, days) - at;
        double starDistance = toStar.Length, R = body.Radius;
        D3 sunDir = toStar * (1.0 / starDistance);
        double sun = Math.Asin(Math.Min(Star.Radius / starDistance, 1.0));
        foreach (Orbiter b in _bodies)
        {
            if (b.Kind is OrbiterKind.Star or OrbiterKind.Belt || b == body || b.Radius <= 0.0) continue;
            D3 to = Position(b, days) - at;
            double distance = to.Length;
            if (distance >= starDistance || distance <= R) continue;
            // Its shadow can reach somewhere on the body: within the sun's radius plus their two sizes from there.
            double gap = Math.Acos(Math.Clamp(to.Dot(sunDir) / distance, -1.0, 1.0)) - Math.Asin(Math.Min((b.Radius + R) / distance, 1.0));
            if (gap < sun) _gaps.Add((gap, b));
        }
        _gaps.Sort((a, b) => a.Gap.CompareTo(b.Gap));
        foreach (var (_, b) in _gaps) into.Add(b);
        return sun;
    }

    readonly List<(double Gap, Orbiter Body)> _gaps = new();

    /// <summary>The eclipse seen from an eye in the home globe's frame (m from its centre).</summary>
    public (double Covered, Orbiter By) Eclipse(double days, D3 eye) => EclipseAt(days, Position(Home, days) + Orient(days).ToSystem(eye), Home);
    /// <summary>Whether a body casts a shadow reddened by its air (a moon in it glows dull red): a giant, or a world or moon whose record has air.</summary>
    /// <summary>Whether a body casts a shadow reddened by its air (a moon in it glows dull red): a world or a giant, not a bare moon.</summary>
    public static bool HasAir(Orbiter b) => b != null && (b.Kind == OrbiterKind.GasGiant || b.Spec is { Airless: false });

    /// <summary>How fierce the sun is at home, 0 to 1: 1 on a scorched world close in, 0 from a temperate world out (its corona, its glare, the shimmer under it).</summary>
    public float SunHeat => (float)Math.Clamp((0.95 - Home.Habitable) / 0.55, 0.0, 1.0);

    /// <summary>How a body looks from an eye, given in the home globe's frame in metres from its centre.</summary>
    public Sighting See(Orbiter b, double days, D3 eye, Orientation? turned = null)
    {
        Orientation o = turned ?? Orient(days);
        D3 at = Position(b, days), from = Position(Home, days) + o.ToSystem(eye);
        D3 to = at - from;
        double distance = to.Length;
        float angular = MathF.Max((float)Math.Asin(Math.Min(b.Radius / distance, 1.0)), LeastAngular); // a sphere's edge seen from outside
        D3 light = b.Kind == OrbiterKind.Star ? o.ToGlobe(to * (1.0 / distance)) : o.ToGlobe((Position(Star, days) - at).Normalized);
        return new Sighting(b, o.ToGlobe(to * (1.0 / distance)), distance, angular, light);
    }

    /// <summary>Toward the star from an eye, in the globe's frame.</summary>
    public D3 ToStar(double days, D3 eye) => See(Star, days, eye).Direction;

    /// <summary>The surface frame's east, up and south over a longitude and colatitude, in the globe's frame: as <c>GlobeMap.Frame</c>.</summary>
    public static (D3 East, D3 Up, D3 South) FrameAt(double longitude, double colatitude)
    {
        double sl = Math.Sin(longitude), cl = Math.Cos(longitude), sc = Math.Sin(colatitude), cc = Math.Cos(colatitude);
        return (new D3(cl, 0, -sl), new D3(sc * sl, cc, sc * cl), new D3(cc * sl, -sc, cc * cl));
    }

    // ---- The recipe (docs/solar-systems.md, sections 4 and 6) ------------------------------------

    /// <summary>The chart's spread for a star of this brightness: chart distance = spread × h^0.7 AU.</summary>
    static double SpreadOf(double brightness) => Math.Clamp(Math.Pow(brightness, 0.1), 0.75, 1.6);

    /// <summary>
    /// A star's radius as its system draws it, m (docs/solar-systems.md section 6, "Stars"): at h = 1 its disc's radius is
    /// 0.0095 rad × R / √L, its own radius and brightness in suns, times the one sun scale (<see cref="StarSkyScale"/>), and
    /// it falls as 1 / chart distance from there. A dim star stands close to its worlds, so it looks bigger: a red dwarf's
    /// temperate world has a huge dull sun, a blue star's a tiny fierce point.
    /// </summary>
    public static double StarRadius(StarKind kind)
    {
        StarModel m = StarModel.Of(kind);
        return 0.0095 * StarSkyScale * m.Radius / Math.Sqrt(m.Brightness) * SpreadOf(m.Brightness) * AuMetres;
    }

    /// <summary>The zone at a habitable distance: 1 furnace, 4 temperate, 8 deep.</summary>
    public static int ZoneAt(double h) => h < 0.4 ? 1 : h < 0.75 ? 2 : h < 0.95 ? 3 : h < 1.35 ? 4 : h < 1.7 ? 5 : h < 2.7 ? 6 : h < 10.0 ? 7 : 8;

    /// <summary>A world's temperature with no air, K.</summary>
    public static double TemperatureAt(double h) => 278.0 / Math.Sqrt(h);

    /// <summary>Where a world of this type belongs: position decides type, so its anchor's kind picks the slot it can only have come from.</summary>
    static double HomeHabitable(Archetype type, float roll) => type switch
    {
        Archetype.Temperate => 0.97 + 0.36 * roll,
        Archetype.Arid => 0.45 + 0.48 * roll,
        Archetype.Ice => 1.75 + 0.9 * roll,
        Archetype.Lava => 0.22 + 0.16 * roll,
        _ => 0.8 + 0.85 * roll,
    };

    /// <summary>The system of a catalogue star, carrying <paramref name="set"/>: the one way every star gets its system.</summary>
    public static StarSystem Of(Galaxy galaxy, int star, Requirements set) => Generate(galaxy.Stars[star].Kind, galaxy.SystemSeed(star), set);

    /// <summary>
    /// The one generator (T2.9; docs/solar-systems.md sections 4 and 6): a star's system from its kind and seed, carrying a
    /// set's fixed facts (<see cref="Requirements"/>; <see cref="Requirements.None"/>: a system as its star makes it), every
    /// other fact rolled. The same star, seed and set always give the same system. Its anchor, the world its frames hang on, is
    /// the set's kind or one its star suits (<see cref="AnchorTypes"/>), placed where a world of that kind can only have come
    /// from, the set's size or a rolled one.
    /// </summary>
    public static StarSystem Generate(StarKind kind, ulong seed, Requirements set)
    {
        var rng = new Rng(Hash.Of(seed, 0x535953));
        float next() => rng.NextFloat();
        StarModel model = StarModel.Of(kind);
        Archetype[] suits = AnchorTypes(kind);
        (Archetype Type, int Variant) anchorKind = set.Archetype is Archetype fixedType
            ? (fixedType, set.Variant ?? rng.Next(PlanetSpec.VariantCount)) : (suits[rng.Next(suits.Length)], rng.Next(PlanetSpec.VariantCount));
        int anchorWidth = set.WidthKm ?? PlanetSpec.RollWidthKm(Hash.Of(seed, 0x414E43));
        double L = model.Brightness, homeRadius = RadiusOf(anchorWidth * 1000.0), spread = SpreadOf(L);
        var s = new StarSystem { Kind = kind, Luminosity = L, StarKey = seed, Spread = spread, DayMinutes = 18f + 14f * next() };
        double chart(double h) => spread * Math.Pow(h, 0.7) * AuMetres;
        double year(double h) => TemperateYearDays * Math.Pow(h, 1.5);
        double rockMonth(double radii) => 3.8 * Math.Pow(radii / 16.0, 1.5);
        double giantMonth(double radii) => 7.6 * Math.Pow(radii / 16.0, 1.5);
        // A moon's month, no shorter than going round its orbit at the cap takes (days are the sky's, real minutes).
        double capped(double orbit, double month) => Math.Max(month, Math.Tau * orbit / (MoonSpeedCap * s.DayMinutes * 60.0));
        double phase() => next();
        double node() => next() * Math.Tau;
        double degrees(double d) => d * Math.PI / 180.0;
        // A world round the star: most near the system's plane, now and then one past the frost line tilted further,
        // rarely a wanderer well out of it.
        (double I, double Node) planetPlane(double h)
        {
            float roll = next();
            double most = h <= FrostLine ? Planes.Planets : roll < Planes.WandererShare ? Planes.Wanderer
                : roll < Planes.WandererShare + Planes.OuterShare ? Planes.Outer : Planes.Planets;
            return (degrees(most) * next(), node());
        }
        s.Tilt = (5.0 + 25.0 * next()) * Math.PI / 180.0;
        s.Axis = new D3(Math.Sin(s.Tilt), Math.Cos(s.Tilt), 0);
        // An orbit in the home globe's equator, near enough: within 5 degrees of it.
        double equator() => s.Tilt + (next() - 0.5f) * 0.17;
        double equatorNode() => -Math.PI / 2 + (next() - 0.5f) * 0.17;

        // Every body's seed is its place in the list, given as it is added; every world with ground has its size from
        // the start, so its moons are sized smaller and spaced round its true radius (owner, 22 Nov).
        var widths = new Dictionary<Orbiter, int>(ReferenceEqualityComparer.Instance); // by the body itself: a record's value changes as it is dressed
        // Facts fixed before the roll (Dress): air a requirement fixed (the anchor's, the vacuum moon's), the anchor's kind, and
        // which kinds the set fixed (the rest of an airless body turns barren); the size rule and the zone roll the rest.
        var airFixed = new Dictionary<Orbiter, bool>(ReferenceEqualityComparer.Instance);
        var kinds = new Dictionary<Orbiter, (Archetype, int)>(ReferenceEqualityComparer.Instance);
        var kindFixed = new HashSet<Orbiter>(ReferenceEqualityComparer.Instance);
        // The giants that rolled a ring as they were placed: what it is is decided once every moon is (Dress).
        var ringed = new HashSet<Orbiter>(ReferenceEqualityComparer.Instance);
        ulong upcoming() => Hash.Of(seed, 0x424F4459, s._bodies.Count);
        Orbiter add(Orbiter b)
        {
            b.Seed = upcoming();
            if (b.Kind == OrbiterKind.GasGiant) b.Axis = GiantAxis(b.Seed);
            s._bodies.Add(b);
            return b;
        }
        Orbiter ground(Orbiter b, int widthKm)
        {
            widths[b] = widthKm;
            b.Radius = RadiusOf(widthKm * 1000.0);
            return add(b);
        }
        // Rolled from the seed the moon is about to get: smaller than what it orbits, a giant's any size.
        int moonWidth(Orbiter parent) => PlanetSpec.RollWidthKm(upcoming(), WorldKind.Moon, parent.Kind == OrbiterKind.GasGiant ? int.MaxValue : widths[parent]);

        // Its size: the rule's for its kind (StarRadius), a yellow star at a temperate world about 3 degrees across, closer worlds' suns bigger as their distances say.
        var star = new Orbiter { Name = "the star", Kind = OrbiterKind.Star, Radius = StarRadius(kind), Color = StarModel.Colour(kind) };
        s.Star = star;
        add(star);

        // The chains, in h. Starting from the home world's slot keeps the whole chain's spacing.
        double homeH = HomeHabitable(anchorKind.Type, next());
        var inner = new List<double>();
        double ratio = 1.45 + 0.5 * next();
        for (double h = 0.28 + 0.14 * next(); h < 2.4; h *= ratio) inner.Add(h);
        int nearest = 0;
        for (int i = 1; i < inner.Count; i++)
            if (Math.Abs(Math.Log(inner[i] / homeH)) < Math.Abs(Math.Log(inner[nearest] / homeH))) nearest = i;
        double scale = homeH / inner[nearest];
        for (int i = 0; i < inner.Count; i++) inner[i] *= scale;
        inner[nearest] = homeH;
        var outer = new List<double>();
        // Past the home world, and with the belt that comes of it clear of any home outside the temperate band.
        double oh = Math.Max(3.4 + 2.1 * next(), homeH > 1.7 ? homeH * 2.75 : homeH * LeastOrbitStep);
        for (int i = 0, n = 1 + rng.Next(model.OuterMost); i < n && oh <= 18.0; i++, oh *= 1.5 + 0.7 * next()) outer.Add(oh);

        // The first giant out sets the rock belt, between its 4:1 and 2:1 resonances, clear of the temperate band.
        double beltFrom = outer[0] * 0.40, beltTo = outer[0] * 0.63;
        bool inBelt(double h) => h > beltFrom && h < beltTo && (h < 0.95 || h > 1.7);
        var rocks = new List<double>();
        for (int i = 0; i < inner.Count; i++)
            if (i != nearest && inner[i] >= 0.2 && inner[i] <= 3.0 && inner[i] * LeastOrbitStep <= outer[0] && !inBelt(inner[i])) rocks.Add(inner[i]);

        // A cold neighbour in reach, always: it takes its slot first, and the belt and the outer worlds stand past it. Its slot
        // is the lowest in the cold band a step clear of the home and every world inside it (pushed past those alone, it stays
        // under 1.7 × the step, inside the band); a world just past the band that crowds it is the neighbour, moved in. Pushed
        // past that world too, it once left the band (zone 7), and the system had no cold neighbour.
        if (!rocks.Exists(h => ZoneAt(h) is 5 or 6))
        {
            double coldH = Math.Max(homeH * 1.5, 1.8);
            foreach (double h in rocks.Append(homeH).OrderBy(h => h))
                if (h < coldH && coldH < h * LeastOrbitStep) coldH = h * LeastOrbitStep * 1.01;
            int crowding = rocks.FindIndex(h => h > coldH && h < coldH * LeastOrbitStep);
            if (crowding >= 0) rocks[crowding] = coldH;
            else rocks.Add(coldH);
            if (coldH * 2.2 > outer[0])
            {
                double push = coldH * 2.2 / outer[0];
                for (int i = 0; i < outer.Count; i++) outer[i] *= push;
            }
            beltFrom = Math.Max(outer[0] * 0.40, coldH * 1.15);
            beltTo = Math.Max(outer[0] * 0.63, beltFrom * 1.25);
            rocks.RemoveAll(inBelt);
        }

        // A rocky world's plain look until its own surface is painted (BodySurfaces): scorched, temperate or frozen.
        (Rgb, Rgb) plain(double t, float tone)
        {
            Rgb c = t > 330 ? Rgb.Lerp(Rgb.Hex("a07058"), Rgb.Hex("d8c8a8"), tone) : t > 210 ? Rgb.Lerp(Rgb.Hex("b89a80"), Rgb.Hex("7898b8"), tone) : Rgb.Lerp(Rgb.Hex("c8d8e8"), Rgb.Hex("9098a8"), tone);
            return (c, Rgb.Lerp(c, Rgb.Hex("5a4a3a"), 0.45f));
        }

        // A warm giant (step 5), whose moon the anchor is: now and then under a G, K or F star, its slot in the giant's band.
        Orbiter host = null;
        if (kind is StarKind.YellowDwarf or StarKind.OrangeDwarf or StarKind.WhiteStar && homeH >= 1.0 && homeH <= 1.6 && next() < WarmGiantChance)
        {
            double r = GiantRadius(homeRadius, next());
            var hostPlane = planetPlane(homeH);
            var (color, band) = SkySystem.Giant(next(), false);
            host = add(new Orbiter
            {
                Name = "the warm giant", Kind = OrbiterKind.GasGiant, Parent = star, Radius = r, Habitable = homeH, Orbit = chart(homeH), Period = year(homeH),
                DayLength = 0.4 + 0.3 * next(), Phase0 = phase(), Inclination = hostPlane.I, Node = hostPlane.Node, Temperature = TemperatureAt(homeH), Zone = ZoneAt(homeH),
                Color = color, Band = band,
            });
            if (next() < GiantRingChance) ringed.Add(host);
            s.Neighbour = host;
        }
        // On a warm giant the anchor circles it 6 to 10 of its radii out (step 6).
        double monthRadii = host != null ? 6.0 + 4.0 * next() : 0.0;
        var (homeColor, homeBand) = plain(TemperatureAt(homeH), next());
        Orbiter home = new()
        {
            Name = "world 1", Kind = host == null ? OrbiterKind.Planet : OrbiterKind.Moon, Parent = host ?? star, Radius = homeRadius, Habitable = homeH,
            Orbit = host == null ? chart(homeH) : host.Radius * monthRadii, Period = host == null ? year(homeH) : capped(host.Radius * monthRadii, giantMonth(monthRadii)), Phase0 = phase(),
            Inclination = host == null ? 0.0 : equator(), Node = host == null ? 0.0 : equatorNode(), Temperature = TemperatureAt(homeH), Zone = ZoneAt(homeH),
            Color = homeColor, Band = homeBand, Axis = s.Axis,
        };
        s.Home = home;
        widths[home] = anchorWidth;
        kinds[home] = anchorKind;
        if (set.Archetype != null) kindFixed.Add(home);
        if (set.Airless is bool anchorAirless) airFixed[home] = anchorAirless;
        add(home);

        // A parent's equator as an orbit's tilt and node: the plane its ring lies in.
        (double I, double Node) equatorOf(Orbiter parent)
        {
            D3 n = parent.Axis;
            double i = Math.Acos(Math.Clamp(n.Y, -1.0, 1.0));
            return (i, i < 1e-9 ? 0.0 : Math.Atan2(-n.X, -n.Z));
        }
        // A moon close in is locked to its parent, on its equator within a few degrees; one farther out spreads wider;
        // now and then a far one is a captured body, steep or going round backwards. Radii are the parent's.
        (double I, double Node) moonPlane(Orbiter parent, double radii)
        {
            if (radii < Planes.LockedRadii)
            {
                var (i, n) = equatorOf(parent);
                double near = degrees(Planes.NearMoons);
                return (i + near * (2.0 * next() - 1.0), n + near * (2.0 * next() - 1.0));
            }
            if (next() < Planes.CapturedShare) return (degrees(Planes.CapturedFrom + (Planes.CapturedTo - Planes.CapturedFrom) * next()), node());
            return (degrees(Planes.FarMoons) * next(), node());
        }

        // A clear place for a moon round a parent, out from the orbit asked for.
        double clearOrbit(Orbiter parent, double orbit)
        {
            for (bool moved = true; moved;)
            {
                moved = false;
                foreach (Orbiter b in s._bodies)
                    if (b.Parent == parent && orbit < b.Orbit * LeastMoonStep && b.Orbit < orbit * LeastMoonStep)
                    {
                        orbit = b.Orbit * LeastMoonStep * 1.01;
                        moved = true;
                    }
            }
            return orbit;
        }

        // The anchor's own moons (step 6), or on a warm giant's moon its siblings round the giant, by every giant's rule.
        if (host != null) giantMoons(host);
        else rockMoons(home);

        int number = 1;
        Orbiter world(double h, bool giant, bool ice)
        {
            float tone = next();
            double t = TemperatureAt(h);
            (Rgb color, Rgb band) = giant ? SkySystem.Giant(tone, ice) : plain(t, tone);
            var plane = planetPlane(h);
            var w = new Orbiter
            {
                Name = $"world {++number}", Kind = giant ? OrbiterKind.GasGiant : OrbiterKind.Planet, Parent = star, Habitable = h, Orbit = chart(h), Period = year(h),
                Radius = giant ? GiantRadius(homeRadius, next()) : 0.0, DayLength = giant ? 0.4 + 0.3 * next() : 0.7 + 2.0 * next(),
                Phase0 = phase(), Inclination = plane.I, Node = plane.Node, Temperature = t, Zone = ZoneAt(h), Color = color, Band = band,
            };
            return giant ? add(w) : ground(w, PlanetSpec.RollWidthKm(upcoming()));
        }
        Orbiter moonOf(Orbiter parent, double radii, double period)
        {
            double orbit = clearOrbit(parent, parent.Radius * radii);
            period = capped(orbit, period);
            var plane = moonPlane(parent, orbit / parent.Radius);
            return ground(new Orbiter
            {
                Name = $"a moon of {parent.Name}", Kind = OrbiterKind.Moon, Parent = parent, Orbit = orbit, Period = period, DayLength = period,
                Phase0 = phase(), Inclination = plane.I, Node = plane.Node, Habitable = parent.Habitable, Temperature = parent.Temperature, Zone = parent.Zone,
                Color = Rgb.Hex("b8b0a8"), Band = Rgb.Hex("b8b0a8"),
            }, moonWidth(parent));
        }
        // A giant's moons: two to five, from 3 of its radii out, each a step past the last.
        void giantMoons(Orbiter giant)
        {
            double radii = 3.0 + next();
            for (int m = 0, n = 2 + rng.Next(4); m < n && radii <= 30.0; m++, radii *= 1.4 + 0.5 * next())
                moonsOfMoon(moonOf(giant, radii, giantMonth(radii)));
        }
        void rockMoons(Orbiter parent)
        {
            if (parent.Zone == 1 || !PlanetSpec.HoldsMoons(widths[parent])) return;
            int n = parent.Zone == 2 ? (next() < 0.25f ? 1 : 0) : (new[] { 0, 0, 1, 1, 2 })[rng.Next(5)];
            for (int m = 0; m < n; m++)
            {
                double radii = 12.0 + 28.0 * next();
                moonOf(parent, radii, rockMonth(radii));
            }
        }
        // A giant's moon can have a moon of its own (owner, 22 Nov), smaller than it, well inside the reach of its pull
        // against the giant's: its Hill sphere, the two taken as the same rock so mass goes as radius cubed. Orbits
        // stay within half of that; a moon close in to its giant has no room for one.
        void moonsOfMoon(Orbiter moon)
        {
            if (!PlanetSpec.HoldsMoons(widths[moon]) || next() >= MoonOfMoonChance) return;
            double from = moon.Radius * 3.0, to = 0.5 * moon.Orbit * moon.Radius / moon.Parent.Radius / Math.Cbrt(3.0);
            if (to < from * 1.2) return;
            double orbit = from + (to - from) * next(), month = capped(orbit, rockMonth(orbit / moon.Radius));
            var plane = moonPlane(moon, orbit / moon.Radius);
            ground(new Orbiter
            {
                Name = $"a moon of {moon.Name}", Kind = OrbiterKind.Moon, Parent = moon, Orbit = orbit, Period = month, DayLength = month,
                Phase0 = phase(), Inclination = plane.I, Node = plane.Node, Habitable = moon.Habitable, Temperature = moon.Temperature, Zone = moon.Zone,
                Color = Rgb.Hex("b8b0a8"), Band = Rgb.Hex("b8b0a8"),
            }, moonWidth(moon));
        }

        var rockWorlds = new List<Orbiter>();
        foreach (double h in rocks) rockWorlds.Add(world(h, false, false));
        bool hasGiant = false;
        foreach (double h in outer)
        {
            bool giant = !hasGiant || next() < 0.55f;
            hasGiant |= giant;
            Orbiter w = world(h, giant, h > 6.0 && next() < 0.6f);
            if (giant && next() < GiantRingChance) ringed.Add(w);
            if (!giant)
            {
                rockWorlds.Add(w);
                continue;
            }
            giantMoons(w);
        }
        // A heavy world every system (owner, 13 Nov): if no roll gave one, a rock round the star grows to 32 km, now and
        // then 64. Before the rocks' moons are rolled, so theirs are sized and spaced round it.
        if (rockWorlds.Count > 0 && !widths.Any(p => p.Key != home && PlanetSpec.Heavy(p.Value)))
        {
            var heavyRng = new Rng(Hash.Of(seed, 0x4856));
            Orbiter heavy = rockWorlds[heavyRng.Next(rockWorlds.Count)];
            widths[heavy] = heavyRng.NextFloat() < 0.1f ? 64 : 32;
            heavy.Radius = RadiusOf(widths[heavy] * 1000.0);
        }
        foreach (Orbiter w in rockWorlds) rockMoons(w);
        void belt(string name, double from, double to)
        {
            // The band's true edges on the chart: its middle there isn't the middle of h.
            double orbit = (chart(from) + chart(to)) * 0.5, h = Math.Pow(orbit / chart(1.0), 1.0 / 0.7);
            add(new Orbiter
            {
                Name = name, Kind = OrbiterKind.Belt, Parent = star, Habitable = h, Orbit = orbit, BeltWidth = chart(to) - chart(from), Period = year(h),
                Temperature = TemperatureAt(h), Zone = ZoneAt(h),
            });
        }
        belt("the rock belt", beltFrom, beltTo);
        if (next() < 0.6f) belt("the ice belt", outer[^1] * 1.31, outer[^1] * 1.59);

        // The guarantees: added, never rerolled.
        int worlds() => s._bodies.FindAll(b => b.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant or OrbiterKind.Moon).Count;
        var hosts = s._bodies.FindAll(b => b.Kind == OrbiterKind.Planet && b.Habitable >= 0.75 && b != home && PlanetSpec.HoldsMoons(widths[b]));
        if (hosts.Count == 0) hosts = s._bodies.FindAll(b => b.Kind == OrbiterKind.GasGiant); // every system has one
        while (worlds() < 8)
        {
            double radii = 12.0 + 28.0 * next();
            moonOf(hosts[rng.Next(hosts.Count)], radii, rockMonth(radii));
        }

        // The set's vacuum moon: in reach of thrusters alone; on an anchor that is itself a moon, a sibling sharing its orbit a little ahead.
        Orbiter near = null;
        if (set.VacuumMoon && host == null)
            foreach (Orbiter b in s._bodies)
                if (b.Parent == home && b.Orbit <= homeRadius * ThrusterReachRadii && (near == null || b.Orbit < near.Orbit)) near = b;
        if (set.VacuumMoon && near == null)
        {
            double radii = ThrusterMoonFrom + (ThrusterMoonTo - ThrusterMoonFrom) * next(), chord = homeRadius * radii;
            var nearPlane = moonPlane(home, radii);
            // A sister keeps one small arc ahead on the same orbit, so she is always in reach: the one shared orbit.
            near = host == null
                ? new Orbiter
                {
                    Name = "the near moon", Kind = OrbiterKind.Moon, Parent = home, Orbit = chord, Period = capped(chord, rockMonth(radii)), DayLength = capped(chord, rockMonth(radii)),
                    Phase0 = phase(), Inclination = nearPlane.I, Node = nearPlane.Node, Habitable = homeH, Temperature = home.Temperature, Zone = home.Zone,
                    Color = Rgb.Hex("b8b0a8"), Band = Rgb.Hex("b8b0a8"),
                }
                : new Orbiter
                {
                    Name = "the sister moon", Kind = OrbiterKind.Moon, Parent = host, Orbit = home.Orbit, Period = home.Period, DayLength = home.Period,
                    Phase0 = home.Phase0 + Math.Asin(chord * 0.5 / home.Orbit) / Math.PI, Inclination = home.Inclination, Node = home.Node, Habitable = homeH, Temperature = home.Temperature,
                    Zone = home.Zone, Color = Rgb.Hex("b8b0a8"), Band = Rgb.Hex("b8b0a8"),
                };
            // The smallest kind; a sister round a giant could have rolled any size.
            // The start's promise outranks "smaller than what it orbits" only on a smallest world chosen to start on.
            ground(near, PlanetSpec.Widths[0]);
        }
        if (near != null)
        {
            s.FuelMoon = near;
            airFixed[near] = true; // a vacuum moon, fixed before its roll: warp fuel lies on vacuum worlds
            near.Deposits.Add(Deposit.WarpDrive);
        }
        s.Dress(widths, airFixed, kinds, kindFixed, ringed);

        // The way on out of the system, a warp away (owner, 22 Nov): fold drive materials on a dangerous high-gravity
        // world (every system has one: above), capital ship materials in the rock belt. The jump fuels are no marker:
        // warp fuel lies on every vacuum world (the fuel moon always is one), fold fuel on every high-gravity one.
        s._bodies.Find(b => b != home && b.Spec is { HighGravity: true })?.Deposits.Add(Deposit.FoldDriveMaterials);
        s._bodies.Find(b => b.Kind == OrbiterKind.Belt).Deposits.Add(Deposit.CapitalMaterials);
        return s;
    }

    /// <summary>
    /// The world types a star's light suits, by its temperature (<see cref="StarModel.Kelvin"/>), for an anchor no set fixed.
    /// The bands fall between the M, K, G, F and blue stars' temperatures.
    /// </summary>
    static Archetype[] AnchorTypes(StarKind star) => StarModel.Of(star).Kelvin switch
    {
        < 3850f => new[] { Archetype.Lava, Archetype.Alien },
        < 5100f => new[] { Archetype.Temperate, Archetype.Lava, Archetype.Ice },
        < 6400f => new[] { Archetype.Temperate, Archetype.Arid, Archetype.Alien },
        < 8000f => new[] { Archetype.Arid, Archetype.Ice, Archetype.Alien },
        _ => new[] { Archetype.Ice, Archetype.Alien },
    };

    /// <summary>The chance of a warm giant round a G, K or F star whose anchor's slot is in its band (step 5), and of a giant's ring.</summary>
    public const float WarmGiantChance = 0.2f, GiantRingChance = 0.45f;

    /// <summary>The chance a giant's moon, with room for one, has a moon of its own.</summary>
    public const double MoonOfMoonChance = 0.35;

    /// <summary>The frost line, in h: rock inside it, ice past it (docs/solar-systems.md section 3).</summary>
    public const double FrostLine = 2.7;


    /// <summary>
    /// A body's ring, if it <paramref name="has"/> one, from what the owner gave (22 Nov, from a NASA planetary scientist): past
    /// the frost line mostly ice, bright and broad; closer in rock and dust, and faint; a giant with several large moons
    /// (<see cref="CrowdingMoons"/> of 32 km or more) keeps only a small, faint ring, its moons pulling it apart. A rocky
    /// world's own ring is small too. <paramref name="tint"/> is the body's colour the ring takes a little of; its bands' seed is its own.
    /// </summary>
    Ring? RingOf(Orbiter b, bool has, Rgb tint, Dictionary<Orbiter, int> widths)
    {
        if (!has) return null;
        bool ice = b.Habitable > FrostLine;
        bool small = b.Kind != OrbiterKind.GasGiant || Under(b).Count(m => widths.TryGetValue(m, out int w) && PlanetSpec.Heavy(w)) >= CrowdingMoons;
        // Its brightness is in its colour, the one value every view draws a ring in.
        Rgb color = (ice ? Rgb.Lerp(Rgb.Hex("eef2f6"), tint, 0.15f) : Rgb.Lerp(Rgb.Hex("9a8672"), tint, 0.3f) * 0.55f) * (small ? 0.5f : 1f);
        return new Ring(RingInner, small ? SmallRing : ice ? IceRing : RockRing, color, Hash.Unit(Hash.Of(b.Seed, 0x52494E47)));
    }

    /// <summary>Where every ring starts, and where a small one, a rock and dust one and an ice one end, in its body's radii.</summary>
    public const double RingInner = 1.45, SmallRing = 1.75, RockRing = 2.1, IceRing = 2.42;

    /// <summary>A giant's axis, from its seed: tilted from the system's pole by 5 to 30 degrees (the start world's own range), toward any side.</summary>
    public static D3 GiantAxis(ulong seed)
    {
        var rng = new Rng(Hash.Of(seed, 0x41584953));
        double tilt = (5.0 + 25.0 * rng.NextFloat()) * Math.PI / 180.0, toward = rng.NextFloat() * Math.Tau;
        return new D3(Math.Sin(tilt) * Math.Cos(toward), Math.Cos(tilt), Math.Sin(tilt) * Math.Sin(toward));
    }

    /// <summary>How many large moons crowd a giant's ring down to a small, faint one.</summary>
    public const int CrowdingMoons = 3;

    /// <summary>
    /// Every body with ground becomes the world its zone makes it, the anchor too: one zone table, for what you see from afar and
    /// what you land on. Its size (rolled where it was placed, <paramref name="widths"/>) sets its gravity
    /// (<see cref="PlanetSpec.Gravities"/>), whether it has air (<see cref="PlanetSpec.RollsAirless"/>, unless a requirement fixed it:
    /// <paramref name="airFixed"/>) and how thick. Its kind is its zone's, or the anchor's (<paramref name="kinds"/>); an airless body
    /// whose kind no set fixed (<paramref name="kindFixed"/>) is barren. Every body is lit by the system's star. The star and the giants
    /// get their geography instead, and a giant that rolled one (<paramref name="ringed"/>) its ring. Every ring is decided here, once
    /// every moon is placed (<see cref="RingOf"/>).
    /// </summary>
    void Dress(Dictionary<Orbiter, int> widths, Dictionary<Orbiter, bool> airFixed, Dictionary<Orbiter, (Archetype, int)> kinds, HashSet<Orbiter> kindFixed, HashSet<Orbiter> ringed)
    {
        foreach (Orbiter b in _bodies)
        {
            b.Geography = Geography.Of(b);
            if (b.Kind == OrbiterKind.GasGiant) b.Ring = RingOf(b, ringed.Contains(b), b.Color, widths);
            if (!widths.TryGetValue(b, out int width)) continue;
            var (type, variant) = kinds.TryGetValue(b, out var placed) ? placed : TypeOf(b);
            // Vacuum or not: small bodies can't hold air. A body with none is barren (owner, 22 Nov: grey cratered
            // moonscapes, never dunes), icy out in the cold and metal on a heavy world; only a giant's tidally
            // heated moon, or a kind a set fixed, keeps its own kind without air.
            bool vacuum = airFixed.TryGetValue(b, out bool fixedAir) ? fixedAir : PlanetSpec.RollsAirless(b.Seed, width);
            if (vacuum && !kindFixed.Contains(b) && !TidallyHeated(b)) (type, variant) = (Archetype.Barren, Archetypes.BarrenVariant(b.Zone >= 5, PlanetSpec.Heavy(width)));
            PlanetSpec spec = PlanetSpec.Roll(b.Seed, type, variant, width, vacuum, Kind);
            // Its sky is the system's, so a ringed sky is no modifier here: a ring is the body's own (below).
            b.Spec = spec with { Modifiers = spec.Modifiers & ~Modifier.RingedSky };
            // A rocky world's ring, the start world's too: rare (only the ringed kinds, start-sized or bigger); a moon never has one (owner, 17 Nov).
            ArchetypeLook look = ArchetypeLook.For(b.Spec);
            b.Ring = RingOf(b, b.Kind == OrbiterKind.Planet && width >= PlanetSpec.StartWidthKm && look.Ring, look.RingColor, widths);
        }
    }

    /// <summary>The type a world's place makes it, from the zone table in docs/solar-systems.md, in the types the generator has.</summary>
    public static (Archetype Type, int Variant) TypeOf(Orbiter b)
    {
        var rng = new Rng(Hash.Of(b.Seed, 0x54595045));
        float roll = rng.NextFloat();
        int variant = rng.NextFloat() < 0.5f ? 0 : 1;
        if (b.Kind == OrbiterKind.Moon)
        {
            if (TidallyHeated(b)) return b.Orbit / b.Parent.Radius < 6.0 ? (Archetype.Lava, variant) : (Archetype.Ice, 1); // tides; farther out, warmed ice with geysers and hot springs
            if (b.Zone <= 2) return (Archetype.Arid, 0);
            return b.Zone >= 6 ? (Archetype.Ice, 0) : (Archetype.Arid, 0); // too small to hold air
        }
        return b.Zone switch
        {
            1 => (Archetype.Lava, variant),
            2 => (Archetype.Arid, variant),
            3 => roll < 0.08f ? (Archetype.Alien, 1) : roll < 0.55f ? (Archetype.Arid, variant) : (Archetype.Temperate, 1),
            4 => roll < 0.08f ? (Archetype.Alien, variant) : (Archetype.Temperate, variant),
            5 => roll < 0.08f ? (Archetype.Alien, variant) : roll < 0.4f ? (Archetype.Temperate, 1) : (Archetype.Ice, 1),
            _ => (Archetype.Ice, 0),
        };
    }

    /// <summary>A giant's close moon (within 12 of its radii), kneaded warm by its tides: lava close in, warmed ice past that.</summary>
    public static bool TidallyHeated(Orbiter b) => b.Kind == OrbiterKind.Moon && b.Parent.Kind == OrbiterKind.GasGiant && b.Orbit / b.Parent.Radius < 12.0;

    /// <summary>
    /// The first of a set's requirements this system doesn't hold, or null: its star's kind; its anchor's kind, air and size;
    /// its vacuum moon in thruster reach holding the warp drive's materials and warp fuel; and what every system holds (the
    /// recipe's guarantees: the fold drive's and the capital ship's materials a warp away, at least eight worlds, a giant out
    /// past the frost line, a belt, a cold neighbour). A start that doesn't meet its own set is a generator fault.
    /// </summary>
    public string Meets(Requirements set)
    {
        if (Array.Find(set.Places, w => Array.IndexOf(set.GroundWithout, w.Family) >= 0) is { } barred) return $"it wants a {barred.Family} its ground never holds";
        if (set.Stars.Length > 0 && Array.IndexOf(set.Stars, Kind) < 0) return $"its star a {Kind}, not one of {string.Join(", ", set.Stars)}";
        PlanetSpec a = Home.Spec;
        if (set.Archetype is Archetype t && (a.Archetype != t || set.Variant is int v && a.Variant != v)) return $"its world {a.Archetype} {a.Variant}, not {t} {set.Variant}";
        if (set.Airless is bool none && a.Airless != none) return none ? "its world has air" : "its world has no air";
        if (set.WidthKm is int w && a.WidthKm != w) return $"its world {a.WidthKm} km, not {w}";
        if (set.VacuumMoon)
        {
            if (FuelMoon is not { Spec.Airless: true } || !FuelMoon.Deposits.Contains(Deposit.WarpDrive) || !Holds(FuelMoon, DepositField.WarpKinds)) return "no vacuum moon holds warp fuel and the drive's materials";
            double reach = (Position(FuelMoon, 0.0) - Position(Home, 0.0)).Length;
            if (reach > Home.Radius * (ThrusterReachRadii + 1.0)) return $"its vacuum moon stands {reach / 1000.0:F0} km off, past thrusters";
        }
        if (!_bodies.Exists(b => b != Home && b != FuelMoon && b.Deposits.Contains(Deposit.FoldDriveMaterials) && Holds(b, DepositField.FoldKinds))) return $"no {Deposit.FoldDriveMaterials} anywhere a warp away";
        if (!_bodies.Exists(b => b != Home && b != FuelMoon && b.Deposits.Contains(Deposit.CapitalMaterials))) return $"no {Deposit.CapitalMaterials} anywhere a warp away";
        if (_bodies.Count(b => b.Kind is OrbiterKind.Planet or OrbiterKind.GasGiant or OrbiterKind.Moon) < 8) return "fewer than eight worlds";
        if (!_bodies.Exists(b => b.Parent == Star && b.Kind == OrbiterKind.GasGiant && b.Habitable > FrostLine)) return "no giant out past the frost line";
        if (!_bodies.Exists(b => b.Kind == OrbiterKind.Belt)) return "no belt";
        if (!_bodies.Exists(b => b.Zone is 5 or 6 && b.Kind != OrbiterKind.Belt && b.Kind != OrbiterKind.GasGiant)) return "no cold neighbour";
        return null;
    }

    /// <summary>Whether a body's ground holds these deposit kinds, by the generator's own rule for what it is.</summary>
    static bool Holds(Orbiter b, DepositKind[] kinds) => b.Spec != null && kinds.All(DepositField.DriveKinds(b.Spec).Contains);
}
