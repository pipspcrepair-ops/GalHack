using System;
using System.Collections.Generic;
using System.Linq;

namespace Planets.Gen;

/// <summary>
/// A body's sunlight, one fact of its record (T2.9, F11): its habitable distance, the light of every star it takes as one figure
/// (<see cref="Summed"/>; one star's is its true orbit over the square root of that star's brightness: sunlight is 1 / h²,
/// solar-systems.md section 4), its axial tilt against its orbit round its star, radians, and whether it is tidally locked, one face
/// always to its star. Its climate is made from it (<see cref="ClimateField"/>).
/// </summary>
public readonly record struct Sunlight(double Habitable, double Tilt, bool Locked)
{
    /// <summary>
    /// A world met alone, with no system round it: a tilt of 5 to 30 degrees, as a system's home world's, then an orbit where its star's
    /// light, its own air and that tilt give a field its type fits (<see cref="Archetypes.Place"/>; only the orbit is chosen, its
    /// temperature is the physics'), both rolled from its seed; never locked.
    /// </summary>
    public static Sunlight Home(ulong seed, ArchetypeDef type, double thickness)
    {
        var rng = new Rng(Hash.Of(seed, 0x53554E4C));
        float place = rng.Float(), tilt = rng.Float();
        double radians = (5.0 + 25.0 * tilt) * Math.PI / 180.0;
        return new Sunlight(Archetypes.Place(type, thickness, radians, place), radians, false);
    }

    /// <summary>
    /// The light of several stars as one habitable distance (owner, 15 Dec: a binary or multi-star world takes the light of every star):
    /// their light adds, Σ L/d², so 1/h² adds, h = 1/√(Σ 1/hᵢ²), each hᵢ that star's own. One star's is its own h. Each star's shade (the
    /// "Night is shadow" step) is to come off its own term here.
    /// </summary>
    public static double Summed(IEnumerable<double> habitables) => 1.0 / Math.Sqrt(habitables.Sum(h => 1.0 / (h * h)));

    /// <summary>Its temperature with no air, K, from its sunlight (solar-systems.md step 2): 278 K at h = 1.</summary>
    public static double AirlessKelvin(double habitable) => 278.0 / Math.Sqrt(habitable);
}

/// <summary>
/// What a world's fall did to its climate (world-layers.md, the climate layer's temp0/temp and water0/water, on the air0/air
/// pattern): its warmth, °C, and its wetness, as humidity, either way. None: the world is as it was.
/// </summary>
public readonly record struct ClimateShift(double Degrees, float Water)
{
    public static readonly ClimateShift None = default;

    /// <summary>How far one water word is from the next, in humidity (none, dry, some, wet, sea).</summary>
    public const float WaterStep = 0.15f;

    /// <summary>
    /// From a world's facts: its temperature and water words before its fall and today. A word before that is missing means the same
    /// as today (no shift); so does a missing today. The temperature moves its base into today's word's band, just inside it
    /// (<see cref="ClimateWords.Margin"/>), never further.
    /// </summary>
    public static ClimateShift Of(double baseBeforeC, string temp0, string temp, string water0, string water)
    {
        double degrees = 0;
        if (temp0 != null && temp != null && temp0 != temp)
        {
            var (low, high) = ClimateWords.BandOf(temp);
            double to = Math.Clamp(baseBeforeC, low + ClimateWords.Margin, high - ClimateWords.Margin);
            degrees = to - baseBeforeC;
        }
        float wet = water0 != null && water != null ? (ClimateWords.WaterIndex(water) - ClimateWords.WaterIndex(water0)) * WaterStep : 0f;
        return new ClimateShift(degrees, wet);
    }
}

/// <summary>The layers' words for a world's warmth and water (world-layers.md, the climate layer), and the warmth each names, °C.</summary>
public static class ClimateWords
{
    public static readonly string[] Temps = { "frozen", "cold", "mild", "hot", "scorch" };

    /// <summary>The climate labels a world is shown by (owner, 15 Dec: one set, from its temperature): its temperature word's, band for band.</summary>
    public static readonly string[] Labels = { "frozen", "cold", "temperate", "hot", "scorched" };
    public static readonly string[] Waters = { "none", "dry", "some", "wet", "sea" };

    /// <summary>
    /// Each temperature word's band for a world's base (its mean at sea level), °C: frozen under −40, cold to 0, mild to 28, hot to 60,
    /// scorch past it. The ends are the coldest and hottest bases any world has: −90 (the deep's ice moons) and 100 (a lava world).
    /// </summary>
    static readonly (double Low, double High)[] Bands = { (-90, -40), (-40, 0), (0, 28), (28, 60), (60, 100) };

    /// <summary>How far inside today's band a fall leaves a world's base, °C.</summary>
    public const double Margin = 4;

    public static (double Low, double High) BandOf(string temp)
    {
        int i = Array.IndexOf(Temps, temp);
        if (i < 0) throw new ArgumentException($"'{temp}' is no temperature word ({string.Join(", ", Temps)})");
        return Bands[i];
    }

    /// <summary>The word for a base, °C: the first band holding it, the end bands running on beyond their ends.</summary>
    public static string TempOf(double c)
    {
        for (int i = 0; i < Bands.Length - 1; i++)
            if (c < Bands[i].High) return Temps[i];
        return Temps[^1];
    }

    /// <summary>The label for a base, °C (<see cref="Labels"/>): its temperature word's.</summary>
    public static string LabelOf(double c) => Labels[Array.IndexOf(Temps, TempOf(c))];

    /// <summary>
    /// How far a base, °C, is from the words a type allows: 0 inside one of them (the end bands running on, as <see cref="TempOf"/>
    /// reads them), else to the nearest edge of one.
    /// </summary>
    public static double Off(double c, IReadOnlyList<string> temps)
    {
        double off = double.PositiveInfinity;
        foreach (string word in temps)
        {
            int i = Array.IndexOf(Temps, word);
            if (i < 0) throw new ArgumentException($"'{word}' is no temperature word ({string.Join(", ", Temps)})");
            double low = i == 0 ? double.NegativeInfinity : Bands[i].Low, high = i == Bands.Length - 1 ? double.PositiveInfinity : Bands[i].High;
            off = Math.Min(off, c < low ? low - c : c > high ? c - high : 0);
        }
        return off;
    }

    /// <summary>
    /// Each water word's band of a world's water share, the share of its surface under its liquid (<see cref="PlanetSpec.Water"/>): none
    /// with no liquid; dry under 0.15, some to 0.4, wet to 0.6, sea past it.
    /// </summary>
    static readonly (float Low, float High)[] WaterBands = { (0f, 0f), (0f, 0.15f), (0.15f, 0.4f), (0.4f, 0.6f), (0.6f, 1f) };

    /// <summary>The word for a water share (<see cref="WaterBands"/>).</summary>
    public static string WaterOf(float share)
    {
        if (share <= 0) return Waters[0];
        for (int i = 1; i < WaterBands.Length - 1; i++)
            if (share < WaterBands[i].High) return Waters[i];
        return Waters[^1];
    }

    public static (float Low, float High) WaterBandOf(string water) => WaterBands[WaterIndex(water)];

    public static int WaterIndex(string water)
    {
        int i = Array.IndexOf(Waters, water);
        if (i < 0) throw new ArgumentException($"'{water}' is no water word ({string.Join(", ", Waters)})");
        return i;
    }

    /// <summary>
    /// The point of a type's range at a share of it, °C: 0 its coldest, 1 its warmest, along the bands its words allow end to end (a gap
    /// between them, metal's hot and cold, is stepped over).
    /// </summary>
    public static double At(double share, IReadOnlyList<string> temps)
    {
        var bands = temps.Select(BandOf).OrderBy(b => b.Low).ToList();
        double left = Math.Clamp(share, 0, 1) * bands.Sum(b => b.High - b.Low);
        foreach (var (low, high) in bands)
        {
            if (left <= high - low) return low + left;
            left -= high - low;
        }
        return bands[^1].High;
    }
}

/// <summary>
/// A world's one temperature field (F11 slice a; decisions.md "Climate bands from physics"), read by everything that reads its warmth:
/// its ground and landforms, its weather, the suit, its air, its people and its old places. Made from its record alone:
/// <list type="bullet">
/// <item>its base, the mean at sea level, from physics only (owner, 15 Dec: decisions.md "Temperature comes from the star's distance, the
/// air and the shade; a world's type follows it, never sets it"): its star's light at its distance (<see cref="Sunlight.AirlessKelvin"/>)
/// times the share of it the ground takes in and its air's greenhouse (the World Builder's Handbook's product, research/world-builders-handbook.md
/// finding 1, fitted to Earth's 15 °C at h = 1 and air 1); no type's range holds it;</item>
/// <item>its belts from its axial tilt, as the year's mean sunlight by latitude (no seasons), or a locked world's day face, night face and
/// twilight ring round the point under its star;</item>
/// <item>how far that sunlight swings it, from its air: none or thin, a wide swing; thick, an even one;</item>
/// <item>its bands: steps of at most <see cref="StepC"/> from its warmest to its coldest, each at least <see cref="FloorKm"/> wide,
/// fewer and wider steps where the world is too small for more.</item>
/// </list>
/// Its fall moves it (<see cref="ClimateShift"/>): <see cref="BaseBeforeC"/> is the old world's, <see cref="BaseC"/> today's. The map's
/// own height and weather noise go on top where the map is made (<see cref="Climate"/>).
/// </summary>
public sealed class ClimateField
{
    /// <summary>The most one band of a world spans, °C: about the gap between neighbouring climates on the ground's own scale (frost, cold, cool, warm, hot).</summary>
    public const double StepC = 15;

    /// <summary>
    /// °C lost per km of height, everywhere it is read (the map, its landforms, the suit, the weather): the owner's scaled lapse
    /// (decisions.md "Heights cool on a scaled lapse, about 25 to 30 °C per km", 15 Dec). Our 1,060 m cap stands for a real range of 4 to 5 km;
    /// at 27 its top is 29 °C colder than the sea, a real 4.4 km at real air's 6.5 °C per km (the World Builder's Handbook's 5, finding 11).
    /// </summary>
    public const double LapseC = 27;

    /// <summary>A temperature at sea level, °C, carried up to a height over the sea, m (none below it).</summary>
    public static double AtHeightC(double seaLevelC, double overSea) => seaLevelC - LapseC * Math.Max(overSea, 0) / 1000;

    /// <summary>
    /// The share of its sunlight's warmth the ground keeps, as a factor on its temperature: fitted so a world at h = 1 with a normal
    /// world's air has Earth's 15 °C (288 K = 278 K x 0.942 x 1.10). Earth's own, with 30% reflected, is 0.70^¼ = 0.915; the book's runs 0.5 to 0.9.
    /// </summary>
    const double Absorbed = 0.942;
    /// <summary>
    /// The greenhouse factor, 1 + this x thickness^<see cref="GreenhousePower"/>: 1.00 with no air, 1.10 at a normal world's, 1.15 at twice
    /// it, the book's none, standard and dense (finding 1); growing with thickness as SpaceEngine's greenhouse does (lessons 15, rule 2).
    /// </summary>
    const double Greenhouse = 0.10, GreenhousePower = 0.63;

    /// <summary>A world's base, K, from its distance (h) and its air's thickness (0: none), all of its air that warms it.</summary>
    public static double BaseKelvin(double habitable, double thickness) => Sunlight.AirlessKelvin(habitable) * Warming(thickness);

    /// <summary>The distance (h) at which a world with air this thick has this base, °C: <see cref="BaseKelvin"/> turned round.</summary>
    public static double HabitableFor(double baseC, double thickness) => Math.Pow(Sunlight.AirlessKelvin(1) * Warming(thickness) / (baseC + 273.15), 2);

    static double Warming(double thickness) => Absorbed * (1 + Greenhouse * Math.Pow(thickness, GreenhousePower));

    /// <summary>The narrowest a band is, km: a band you cross in some ten minutes' walk, wide enough to be a region and not a stripe.</summary>
    public const double FloorKm = 1;

    /// <summary>
    /// How much the sunlight's swing moves a world's warmth, as a share of its base in kelvin, before air spreads it: fitted to Earth's
    /// yearly zonal means, northern hemisphere (0° 26 °C, 30° 20, 45° 10, 60° -1, 72° -10, 90° -18: Hartmann, Global Physical
    /// Climatology, and NOAA's; the south pole's -49 sits on 3 km of ice), the least-squares fit at Earth's tilt and air being base
    /// 14.8 °C, 59.8 °C per unit of sunlight (28, 19, 9, -3, -11, -15).
    /// </summary>
    const double Response = 0.241;
    /// <summary>How much each unit of air thickness spreads the heat poleward and nightward.</summary>
    const double AirSpread = 0.45;
    /// <summary>The eddies that carry heat grow fast with the difference they carry: the swing grows as the cube root of the sunlight's.</summary>
    const double Carry = 1.0 / 3.0;
    const int Rows = 181;

    public readonly PlanetSpec Spec;
    public readonly ClimateShift Shift;

    /// <summary>Its base before its fall, °C: the mean of its sea-level field, its distance's and its air's.</summary>
    public readonly double BaseBeforeC;

    /// <summary>Its temperature word before its fall (<see cref="ClimateWords"/>): its base's, whether its type allows it or not.</summary>
    public string TempBefore => ClimateWords.TempOf(BaseBeforeC);
    /// <summary>Its base today, °C.</summary>
    public double BaseC => BaseBeforeC + Shift.Degrees;

    /// <summary>Its warmest point's sea-level warmth less its coldest's (an equator's less a pole's; a locked world's star point's less its night's), °C. Negative where the poles are the warmer.</summary>
    public readonly double Swing;

    /// <summary>The bands its swing makes at most, steps of <see cref="StepC"/>, before its size is allowed for.</summary>
    public readonly int Steps;
    /// <summary>Its bands, each at least <see cref="FloorKm"/> wide, and how many °C each spans.</summary>
    public readonly int Bands;
    public readonly double BandStepC;
    /// <summary>Its narrowest band, km (a band either side of the equator or the pole is one band).</summary>
    public readonly double NarrowestBandKm;

    readonly double _amp, _length;
    readonly double[] _light;

    ClimateField(PlanetSpec spec, ClimateShift shift)
    {
        Spec = spec;
        Shift = shift;
        Sunlight sun = spec.Sunlight;
        double air = spec.Air.Thickness;
        BaseBeforeC = BaseKelvin(sun.Habitable, air) - 273.15;
        _light = LightRows(sun);
        double range = _light.Max() - _light.Min();
        _amp = (BaseBeforeC + 273.15) * AmpShare(_light, air);
        Swing = _amp * (_light[0] - _light[^1]);

        // Its bands along the line from its warmest point to its coldest: the pole's quarter of the map, or a locked world's half.
        _length = sun.Locked ? spec.WidthMeters / 2000.0 : spec.HeightMeters / 2000.0;
        double span = _amp * range;
        Steps = Math.Max(1, (int)Math.Ceiling(span / StepC - 1e-9));
        int n = Steps;
        double narrowest = NarrowestKm(n);
        while (n > 1 && narrowest < FloorKm) narrowest = NarrowestKm(--n);
        Bands = n;
        BandStepC = span / n;
        NarrowestBandKm = narrowest;
    }

    /// <summary>
    /// The year's mean sunlight along its line from its warmest point to its far end, against the whole world's mean, 1: by latitude, or a
    /// locked world's by the angle from its star's point, four times its cosine on the day face, none at night, as its air and ground carry
    /// it round, its sharp edge at the twilight smoothed away (that light's first two terms, 1 + 2 cos: hottest under its star, coldest at
    /// the middle of its night).
    /// </summary>
    static double[] LightRows(Sunlight sun)
    {
        var light = new double[Rows];
        if (sun.Locked)
        {
            for (int r = 0; r < Rows; r++) light[r] = 1 + 2 * Math.Cos(Math.PI * r / (Rows - 1));
            return light;
        }
        var year = Year(sun.Tilt);
        for (int r = 0; r < Rows; r++) light[r] = YearLight(Math.PI / 2 * r / (Rows - 1), year);
        return light;
    }

    /// <summary>Its swing per kelvin of its base: what the sunlight's range moves it, before and after its air spreads it.</summary>
    static double AmpShare(double[] light, double air)
    {
        double range = light.Max() - light.Min();
        return range < 1e-6 ? 0 : Response * Math.Pow(range, Carry - 1) / (1 + AirSpread * air);
    }

    /// <summary>
    /// The caps' edge, a share of the way from the equator to the pole: the polar cap's (<see cref="PlanetSpec.PolarCap"/>), 72°, where
    /// Empyrion's PoleEdge band starts. Past it lie the caps, no places on them; short of it is the land a world's look is read on.
    /// </summary>
    public const double CapEdge = 1 - 2 * PlanetSpec.DefaultPolarCap;

    /// <summary>
    /// A world's field in three figures, °C at sea level before any fall, the weather's noise not on them: its base (its mean), and its
    /// warmest and coldest land short of the caps (<see cref="CapEdge"/>; a locked world's, its whole face and night). What a world's
    /// look is picked to fit (<see cref="Archetypes.Pick"/>).
    /// </summary>
    public readonly record struct Reach(double BaseC, double WarmestC, double ColdestC);

    /// <summary>How a world's sunlight and air spread its base into its warmest and coldest land, as shares of its base in kelvin.</summary>
    public readonly record struct Spread(double Warmest, double Coldest)
    {
        public Reach At(double baseC) => new(baseC, baseC + (baseC + 273.15) * Warmest, baseC + (baseC + 273.15) * Coldest);
    }

    /// <summary>Its spread from its sunlight's tilt (or lock) and its air's thickness (0: none), whatever its distance: the same for every orbit.</summary>
    public static Spread SpreadOf(Sunlight sun, double thickness)
    {
        double[] light = LightRows(sun);
        int land = sun.Locked ? Rows - 1 : (int)Math.Round(CapEdge * (Rows - 1));
        double share = AmpShare(light, thickness), max = double.MinValue, min = double.MaxValue;
        for (int r = 0; r <= land; r++)
        {
            max = Math.Max(max, light[r]);
            min = Math.Min(min, light[r]);
        }
        return new Spread(share * (max - 1), share * (min - 1));
    }

    /// <summary>A world's field in its three figures (<see cref="Reach"/>), from its sunlight and its air's thickness (0: none) alone.</summary>
    public static Reach ReachOf(Sunlight sun, double thickness) => SpreadOf(sun, thickness).At(BaseKelvin(sun.Habitable, thickness) - 273.15);

    /// <summary>A world's field before its fall and today, from its record and its fall's shift (none: as it was).</summary>
    public static ClimateField Of(PlanetSpec spec, ClimateShift shift = default) => new(spec, shift);

    /// <summary>The same world after a fall, its shift from its facts (<see cref="ClimateShift.Of"/>).</summary>
    public ClimateField With(ClimateShift shift) => new(Spec, shift);

    /// <summary>
    /// Its sea-level warmth at a point of its map, m, °C, with no height or weather on it: today's, or before its fall. The equator is
    /// the middle row, and both edges are its pole; a locked world's star stands over the middle of its equator.
    /// </summary>
    public double SeaLevelC(double x, double y, bool before = false)
    {
        double lat = Math.Abs(Mathx.Wrap(y, Spec.HeightMeters) / Spec.HeightMeters * 2 - 1) * Math.PI / 2;
        double light;
        if (Spec.Sunlight.Locked)
        {
            double lon = (Mathx.WrapX(x, Spec.WidthMeters) / Spec.WidthMeters - 0.5) * Math.Tau;
            double angle = Math.Acos(Math.Clamp(Math.Cos(lat) * Math.Cos(lon), -1, 1));
            light = Light(angle / Math.PI);
        }
        else light = Light(lat / (Math.PI / 2));
        return (before ? BaseBeforeC : BaseC) + _amp * (light - 1);
    }

    /// <summary>Its warmth at its pole at sea level, °C, today or before its fall: the field's alone, the weather's noise not on it.</summary>
    public double PoleSeaLevelC(bool before = false) => (before ? BaseBeforeC : BaseC) + _amp * ((Spec.Sunlight.Locked ? Light(0.5) : _light[^1]) - 1);

    /// <summary>
    /// The coldest its surface gets at its pole at sea level, °C, today or before its fall: its field there less the weather's noise
    /// (<see cref="Climate.NoiseC"/>). Its two poles are one (the map's top and bottom edges are the same pole, and the year's mean
    /// sunlight is the same at both), so this is each pole's. The polar band and the cap read it; height only takes it lower.
    /// </summary>
    public double PoleC(bool before = false) => PoleSeaLevelC(before) - Climate.NoiseC;

    /// <summary>Its warmth at its equator at sea level, °C (a locked world's: the point under its star).</summary>
    public double EquatorC(bool before = false) => (before ? BaseBeforeC : BaseC) + _amp * (_light[0] - 1);

    /// <summary>The coldest and warmest its ground gets at sea level, °C, today: its field's ends, the weather's noise either side.</summary>
    public (double Coldest, double Warmest) SeaLevelRange =>
        (BaseC + _amp * (_light.Min() - 1) - Climate.NoiseC, BaseC + _amp * (_light.Max() - 1) + Climate.NoiseC);

    /// <summary>
    /// The old 0-to-1 warmth scale, from −45 °C (0) to 65 °C (1), clamped: kept as a view for the ground's own thresholds (biomes, flora,
    /// colours, landforms), which are written in it.
    /// </summary>
    public static float Warmth(double c) => (float)Math.Clamp((c - WarmthLowC) / WarmthSpanC, 0, 1);

    public const double WarmthLowC = -45, WarmthSpanC = 110;

    /// <summary>The sunlight at a share of the way along its line, 0 its warmest point (the equator, or the star's point), 1 the far end (the pole, or the night's middle).</summary>
    double Light(double t)
    {
        double f = Math.Clamp(t, 0, 1) * (Rows - 1);
        int i = Math.Min((int)f, Rows - 2);
        return _light[i] + (_light[i + 1] - _light[i]) * (f - i);
    }

    /// <summary>Its narrowest band, km, were its range cut in <paramref name="n"/> equal steps from its coldest, along the line from its warmest point to its coldest.</summary>
    public double NarrowestKm(int n)
    {
        double min = _light.Min(), span = _amp * (_light.Max() - min);
        if (n <= 1 || span <= 0) return _length * 2;
        double coldest = BaseC + _amp * (min - 1);
        return BandsKm(Enumerable.Range(1, n - 1).Select(i => coldest + span * i / n).ToArray()).Least;
    }

    /// <summary>
    /// Its bands between these lines (°C at sea level today, ascending) along its line from its warmest point to its coldest: each band's
    /// width, km, and the narrowest stretch any band makes and whose it is. A band that reaches either end runs on past it (the other side
    /// of the equator, or of the pole): one band, so counted twice. A band the line never meets is none wide.
    /// </summary>
    public (double[] Km, int Narrow, double Least) BandsKm(IReadOnlyList<double> lines)
    {
        const int samples = 720;
        var km = new double[lines.Count + 1];
        int Band(int s)
        {
            double c = BaseC + _amp * (Light(s / (double)samples) - 1);
            int b = 0;
            while (b < lines.Count && c >= lines[b]) b++;
            return b;
        }
        double least = double.MaxValue;
        int narrow = -1, start = 0, band = Band(0);
        void Run(int end)
        {
            double run = (end - start) / (double)samples * _length * (start == 0 ? 2 : 1) * (end == samples ? 2 : 1);
            km[band] += run;
            if (run < least) (least, narrow) = (run, band);
        }
        for (int s = 1; s <= samples; s++)
        {
            int b = Band(s);
            if (b == band) continue;
            Run(s);
            (start, band) = (s, b);
        }
        Run(samples);
        return (km, narrow, least);
    }

    /// <summary>
    /// The year's mean sunlight at a latitude, radians, on a world tilted by <paramref name="tilt"/>, against the whole world's mean
    /// (the daily mean averaged over the orbit's longitudes, a circular orbit). At no tilt the poles get none; past about 54° the
    /// poles get the most.
    /// </summary>
    public static double YearLight(double latitude, double tilt)
    {
        return YearLight(latitude, Year(tilt));
    }

    const int YearSteps = 96;

    /// <summary>The sun's declination through the year, as its sine, cosine and tangent at each step: worked once per tilt.</summary>
    static (double Sin, double Cos, double Tan)[] Year(double tilt)
    {
        var year = new (double, double, double)[YearSteps];
        for (int k = 0; k < YearSteps; k++)
        {
            double d = Math.Asin(Math.Sin(tilt) * Math.Sin(Math.Tau * (k + 0.5) / YearSteps));
            year[k] = (Math.Sin(d), Math.Cos(d), Math.Tan(d));
        }
        return year;
    }

    static double YearLight(double latitude, (double Sin, double Cos, double Tan)[] year)
    {
        double sinL = Math.Sin(latitude), cosL = Math.Cos(latitude), tanL = Math.Tan(latitude), sum = 0;
        foreach (var (sinD, cosD, tanD) in year)
        {
            double x = -tanL * tanD;
            double h0 = x >= 1 ? 0 : x <= -1 ? Math.PI : Math.Acos(x);
            sum += (h0 * sinL * sinD + cosL * cosD * Math.Sin(h0)) / Math.PI;
        }
        return sum / YearSteps * 4;
    }
}
