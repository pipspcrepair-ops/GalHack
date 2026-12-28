using System;
using System.Collections.Generic;
using GalHack.Stars;
using Godot;
using Planets.Look;
using PlanetSurface.World;

namespace PlanetSurface.Skies;

/// <summary>
/// Day and night, the sun and moons, and the environment: sky shader, fog, ambient light and
/// grading, all from the world's <see cref="SkySystem"/> and the current <see cref="AtmosphereState"/>.
///
/// The sun's path depends on latitude: the equator is the middle of the map and both map edges
/// are the pole (the planet is a torus), so near the edges the sun stays low all day. Moons rise
/// and set on their own periods and show phases; a neighbouring giant, if the system has one,
/// hangs almost still (the world orbits it) while its phase follows the sun.
/// </summary>
public partial class SkyRig : Node3D
{
    /// <summary>
    /// Where its days come from: a game's galaxy clock in its system's days, read, never kept (the slice's worlds). Unset, the sky
    /// keeps its own, set through <see cref="Days"/> by whoever runs it (planet-surface's viewer and tools).
    /// </summary>
    public Func<double> Clock;

    public SkySystem System { get; private set; }

    /// <summary>The system this sky looks out at.</summary>
    public StarSystem Model => _world?.StarSystem;

    /// <summary>Days since the system's day 0, its fraction the time of day: its <see cref="Clock"/>'s, or its own.</summary>
    public double Days
    {
        get => Clock?.Invoke() ?? _days;
        set => _days = Clock == null ? value : throw new InvalidOperationException("this sky reads its game's clock: set the clock, not the sky");
    }

    /// <summary>0 midnight, 0.25 sunrise-ish, 0.5 noon, 0.75 sunset-ish: <see cref="Days"/>' fraction.</summary>
    public double TimeOfDay
    {
        get => Days - Math.Floor(Days);
        set => Days = Math.Floor(Days) + value;
    }

    /// <summary>Takes this sky's directions (the world's, which at a point on the ground are east, up, south) to the star field's frame.</summary>
    public Basis SkyToStars { get; private set; } = Basis.Identity;

    /// <summary>Toward the star in the star field's frame.</summary>
    public Vector3 StarInField { get; private set; } = Vector3.Up;

    /// <summary>The radius of the sphere this world's own ring stands round, m: 0 for the true globe. Over the cap that is the curved sheet you can see.</summary>
    public float RingRadius;

    /// <summary>What every other body looks like from afar.</summary>
    public BodySurfaces Surfaces { get; private set; }

    /// <summary>The ring plane's normal of the giant this world circles, in this sky.</summary>
    public Vector3 NeighbourRing { get; private set; } = Vector3.Up;

    /// <summary>What this sky is drawing right now, for checking against the model: each body and its direction in this sky.</summary>
    public IReadOnlyList<(Orbiter Body, Vector3 Direction, float Angular)> Drawn => _drawn;
    public Godot.Environment Environment { get; private set; }
    public DirectionalLight3D Sun { get; private set; }
    public DirectionalLight3D NightLight { get; private set; }

    /// <summary>
    /// A small turn of the light that casts the shadows off the sun's true way (a game sets it, for
    /// something wrong nearby): the sun stays where it truly is in the sky, drawn by a light of its
    /// own that lights nothing, and only the shadows fall a little wrong. Identity is no turn.
    /// </summary>
    public Basis ShadowSkew = Basis.Identity;
    DirectionalLight3D _skySun;

    void Skew()
    {
        if (ShadowSkew.IsEqualApprox(Basis.Identity))
        {
            if (_skySun is { Visible: true })
            {
                _skySun.Visible = false;
                Sun.SkyMode = DirectionalLight3D.SkyModeEnum.LightAndSky;
            }
            return;
        }
        if (_skySun == null)
        {
            _skySun = new DirectionalLight3D { Name = "SkySun", SkyMode = DirectionalLight3D.SkyModeEnum.SkyOnly, ShadowEnabled = false };
            AddChild(_skySun);
        }
        _skySun.Visible = true;
        _skySun.GlobalBasis = Sun.GlobalBasis;
        _skySun.LightEnergy = Sun.LightEnergy;
        _skySun.LightColor = Sun.LightColor;
        Sun.SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly;
        Sun.GlobalBasis = ShadowSkew * Sun.GlobalBasis;
    }
    public Vector3 ToSun { get; private set; } = Vector3.Up;

    /// <summary>
    /// The turn from this sky's directions to the drawn world's: none on its own ground, whose axes are the local ones. A sky
    /// drawn in another world (lent to an orbit over the band) is worked out in the local frame of the place under the eye, as
    /// on the ground, and turned into that world's axes only where it meets them: its lights, the shadows its globe is told of,
    /// and the light and eye coming into its shader; its picture turns by its environment's sky rotation. Turned at once (into
    /// another world's frame at a crossing) its light all round is worked out again that frame, not over the next few (<see cref="Refresh"/>).
    /// </summary>
    public Basis SkyToWorld
    {
        get => _skyToWorld;
        set
        {
            _turned |= _skyToWorld.Y.Dot(value.Y) < TurnedAtOnce || _skyToWorld.Z.Dot(value.Z) < TurnedAtOnce;
            _skyToWorld = value;
            _sky?.SetShaderParameter(PlanetSurface.Fx.Names.Of("world_to_sky"), value.Transposed());
            if (Environment != null) Environment.SkyRotation = value.GetEuler();
        }
    }

    Basis _skyToWorld = Basis.Identity;

    /// <summary>More than about a degree in one go: the sky's frame left for another world's, not carried along with the eye.</summary>
    const float TurnedAtOnce = 0.9998f;

    bool _turned;

    /// <summary>
    /// Its light all round (the radiance its environment lights and reflects by) is worked out a layer a frame, as the sky moves
    /// slowly; the frame it is turned at once, all of it then, or a few frames would be lit from where the sky stood before.
    /// </summary>
    void Refresh()
    {
        Sky.ProcessModeEnum want = _turned ? Sky.ProcessModeEnum.Quality : Sky.ProcessModeEnum.Incremental;
        _turned = false;
        if (Environment?.Sky is { } sky && sky.ProcessMode != want) sky.ProcessMode = want;
    }

    /// <summary>The share of the sun's disc in sight from where you stand, 0 to 1 (an eclipse hides the rest): its light, the sky's and the shadows go with it.</summary>
    public float SunLit { get; private set; } = 1f;

    /// <summary>Where this sky is seen from, in the home globe's frame, m from its centre.</summary>
    public D3 Eye => _eye;

    /// <summary>
    /// The deepest eclipse seen from here with the sun up (its light at least <paramref name="up"/>
    /// over the horizon), searched over <paramref name="days"/> from now: when, and how much of the
    /// sun is hidden then (0: none found).
    /// </summary>
    public (double Days, double Covered) NextEclipse(double days, double up = 0.2)
    {
        StarSystem m = Model;
        if (m == null) return (Days, 0.0);
        double from = Days, best = from, most = 0.0;
        D3 zenith = _eye.Normalized;
        double Seen(double t) => m.See(m.Star, t, _eye).Direction.Dot(zenith) >= up ? m.Eclipse(t, _eye).Covered : 0.0;
        for (double t = from; t < from + days; t += 0.002)
        {
            double c = Seen(t);
            if (c > most) (most, best) = (c, t);
        }
        // Refined to its deepest.
        for (double step = 0.0005; step > 1e-6; step *= 0.5)
            foreach (double t in new[] { best - step, best + step })
                if (Seen(t) > most) (most, best) = (Seen(t), t);
        return (best, most);
    }

    /// <summary>Tests: false leaves eclipses out of the light, to measure against.</summary>
    public static bool Eclipses = true;
    public float Daylight { get; private set; } = 1f;

    /// <summary>The day's light by the sun's height (its way's up part): none below the horizon's band, full above it.</summary>
    public static float DaylightOf(float sunUp) => Smooth(-0.12f, 0.12f, sunUp);
    public AtmosphereState Air { get; private set; }

    ShaderMaterial _sky;
    NoiseTexture2D _noise;
    double _days = 0.3;
    Basis _skyToGlobe = Basis.Identity;
    D3 _eye = new(0, 1, 0);
    bool _stood;
    const int BodySlots = 10;
    readonly List<Sighting> _seen = new(), _inSlots = new();
    readonly List<(Orbiter Body, Vector3 Direction, float Angular)> _drawn = new();
    readonly Vector3[] _bodyDirs = new Vector3[BodySlots], _bodyLights = new Vector3[BodySlots], _bodyColors = new Vector3[BodySlots];
    readonly float[] _bodyRadii = new float[BodySlots], _bodySun = new float[BodySlots], _bodyRed = new float[BodySlots];
    readonly Vector4[] _bodyCasters = new Vector4[BodySlots];
    readonly int[] _bodyLayers = new int[BodySlots];
    readonly Vector3[] _bodyAxes = new Vector3[BodySlots], _bodyZeros = new Vector3[BodySlots];
    Vector3 _brightest = Vector3.Up;
    float _brightestEnergy = 0.06f;
    Vector2 _cloudDrift = new(1370f, 620f); // where the cloud pattern starts: its first cloud edges don't fall on the sky checks' sight lines
    PlanetWorld _world;

    /// <summary>The galaxy and the sky from where you are: the stars and nebulae the sky draws, and the star map reads.</summary>
    public GalaxySky Stars { get; private set; }

    /// <summary>The cloud layer from above: the sky draws clouds behind the ground, so from over them this mesh draws what is under you.</summary>
    public MeshInstance3D CloudDeck { get; private set; }
    ShaderMaterial _deck;

    /// <summary>How much of the cloud deck shows, on top of what the eye's height over it allows, 0 to 1 (the air thinning away).</summary>
    public float CloudDeckFade = 1f;

    /// <summary>How the cloud layer curves, 1 / m: nothing from the ground and at flight heights, then the ground's own bend as the climb brings the globe in.</summary>
    public float CloudBend;

    /// <summary>
    /// Keeps the cloud deck under an eye: it sits in the layer, shows once the eye is climbing
    /// through it, and is lit as the sky's clouds are.
    /// </summary>
    public void PlaceCloudDeck(Vector3 eye)
    {
        AtmosphereState air = Air;
        float seen = Smooth(air.CloudBase, air.CloudBase + air.CloudThickness * 0.7f, eye.Y) * CloudDeckFade;
        CloudDeck.Visible = seen > 0.002f && air.CloudCover > 0.02f;
        InCloud(eye, air, seen);
        if (!CloudDeck.Visible) return;
        CloudDeck.GlobalPosition = new Vector3(eye.X, air.CloudBase + air.CloudThickness * 0.45f, eye.Z);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("seen"), seen);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("bend"), CloudBend);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("cover"), air.CloudCover);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("dark"), air.CloudDarkness);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("drift"), _cloudDrift);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("scale"), CloudScale);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("noise"), _noise);
        _deck.SetShaderParameter(PlanetSurface.Fx.Names.Of("light"), Daylight * (0.35f + 0.65f * Smooth(0f, 0.3f, ToSun.Y)));
    }

    /// <summary>How thick the cloud is around the eye, 0 to 1.</summary>
    public float EyeInCloud { get; private set; }

    /// <summary>
    /// The sky draws clouds behind everything, so a vessel or a peak in cloud needs the air itself
    /// to thicken: one sample of the sky's own cloud at the eye turns the fog to a whiteout, and a
    /// fog gathering upward from the cloud base softens peaks that stand up into the layer.
    /// </summary>
    void InCloud(Vector3 eye, AtmosphereState air, float seen)
    {
        Environment.FogHeightDensity = air.ValleyFog < 0.05f ? -0.0045f * air.CloudCover * (1f - seen) : Environment.FogHeightDensity;
        if (air.ValleyFog < 0.05f) Environment.FogHeight = air.CloudBase + air.CloudThickness * 0.2f;
        Clouds ??= CloudCoverage.Of(_noise);
        float d = Clouds?.Density(eye.X, eye.Y, eye.Z, air.CloudCover, air.CloudBase, air.CloudThickness, _cloudDrift, CloudScale) ?? 0f;
        EyeInCloud = Mathf.Lerp(EyeInCloud, d, 0.2f);
        if (EyeInCloud < 0.01f) return;
        Environment.FogDensity = MathF.Max(Environment.FogDensity, 0.03f * EyeInCloud);
        Environment.FogLightColor = Environment.FogLightColor.Lerp(new Color(0.8f, 0.82f, 0.86f) * (0.25f + 0.75f * Daylight), EyeInCloud);
        Environment.FogSkyAffect = MathF.Max(Environment.FogSkyAffect, EyeInCloud);
    }

    /// <summary>The sky's cloud noise on the CPU, once it has been generated.</summary>
    public CloudCoverage Clouds { get; private set; }

    /// <summary>The world metres a tile of the cloud noise covers.</summary>
    public Vector2 CloudScale => (Vector2)_sky.GetShaderParameter("cloud_scale");

    /// <summary>The clouds' drift so far, metres.</summary>
    public Vector2 CloudDrift => _cloudDrift;

    public override void _Ready()
    {
        _deck = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/clouddeck.gdshader") };
        CloudDeck = new MeshInstance3D
        {
            Name = "CloudDeck", Mesh = new PlaneMesh { Size = new Vector2(24000f, 24000f), SubdivideWidth = 31, SubdivideDepth = 31 }, MaterialOverride = _deck, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
        };
        AddChild(CloudDeck);
        _noise = new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
            Noise = CloudNoiseSource(),
        };
        GalaxyShader.Register();
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_noise"), _noise);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_detail"), new NoiseTexture3D
        {
            Width = 64, Height = 64, Depth = 64, Seamless = true,
            Noise = new FastNoiseLite { Seed = 5, Frequency = 0.06f, FractalOctaves = 3, NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin },
        });
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Incremental },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogAerialPerspective = 0.35f,
            // Glow only from what is really bright (the sun's disc, lightning, lava), so a low sun's
            // bright sky and lit haze never bloom over the whole picture.
            GlowEnabled = true,
            GlowIntensity = 0.5f,
            GlowBloom = 0.02f,
            GlowHdrThreshold = 2.0f,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.06f,
        };
        AddChild(new WorldEnvironment { Environment = Environment });

        AddChild(Sun = SunShadows.Light("Sun", true));
        NightLight = SunShadows.Light("NightLight", false);
        (NightLight.LightEnergy, NightLight.SkyMode) = (0f, DirectionalLight3D.SkyModeEnum.LightOnly);
        AddChild(NightLight);
        Air = Atmosphere.Compute(SkySystem.For(Planets.Gen.PlanetSpec.Roll(1, Planets.Gen.Archetype.Temperate, 0) with { Modifiers = 0 }), Atmosphere.Clear(), 0.5f);
    }

    /// <param name="surfaces">The far looks another sky of the same system already paints (a moon's sky takes its world's), or null to paint them.</param>
    public void SetWorld(PlanetWorld world, BodySurfaces surfaces = null)
    {
        _world = world;
        System = world.Sky;
        SkySystem s = System;
        SunShadows.Shows(Sun, StarOf(s));
        SunShadows.Shows(NightLight, StarOf(s)); // it stands in for the sun's shadows once it has set: one of the two at a time
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("zenith_day"), C(s.Zenith));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("horizon_day"), C(s.Horizon));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("band_day"), C(s.Palette?.Band ?? s.Horizon));
        // Today's look keeps its sky as it was, with no band of its own; a vivid sky brings its deep zenith down toward the horizon,
        // so its grading reads in a level view; an earthy one's pale horizon reaches well up.
        bool today = s.Palette?.Today ?? false, vivid = s.Palette?.VividParts.HasFlag(Planets.Look.Parts.Sky) ?? false;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("band_share"), today ? 0f : 0.8f);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sky_curve"), today ? 0.42f : vivid ? 0.45f : 0.75f);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("zenith_night"), C(s.NightZenith));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sunset"), C(s.Sunset));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("haze"), C(s.Haze));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("star_color"), C(s.StarColor));
        ShowSun(_sky, world.StarSystem, s);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_energy"), s.SunEnergy);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("density"), s.Density);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("stars_by_day"), s.StarsByDay);
        // The galaxy is the world's system's, its star the system's, and it stands by the system's seed: one frame for every world of it.
        Stars = new GalaxySky(world.Catalogue, world.StarId, world.StarSystem.StarKey);
        Stars.Bind(_sky);
        // The noise tile must divide the planet both ways, so clouds join across the seams.
        float W = (float)world.Width, H = (float)world.Height;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_scale"), new Vector2(W / MathF.Max(1, MathF.Round(W / 8000f)), H / MathF.Max(1, MathF.Round(H / 8000f))));
        Orbiter giant = world.StarSystem.Neighbour;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant"), giant != null);
        if (giant != null)
        {
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_color"), C(giant.Color));
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_band"), C(giant.Band));
        }
        ShowRing("rings", "ring", giant?.Ring);
        FindLitPlaces(world);
        Surfaces = surfaces ?? new BodySurfaces(world.StarSystem, new D3(0, world.StarSystem.Home.Radius, 0));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("surfaces"), Surfaces.Texture);
        ShowRing("home_ring", "home_ring", world.StarSystem.Home.Ring);
        Sun.LightColor = C(s.StarColor);
        Grade.Apply(Environment);
    }

    // ---- Lamps under the clouds ---------------------------------------------------------------------

    const int GlowSlots = 4;

    /// <summary>The glow of a place's lamps on the cloud base at night, at the most (a town's full of them).</summary>
    public const float PlaceGlow = 0.05f;

    /// <summary>This world's lit places: where each stands (canonical x, z), how far its glow reaches, its lamps' light and their colour.</summary>
    readonly List<(Vector2 At, float Reach, float Lamps, Vector3 Colour)> _litPlaces = new();
    readonly Vector4[] _glow = new Vector4[GlowSlots];
    readonly Vector3[] _glowColours = new Vector3[GlowSlots];
    readonly float[] _glowLamps = new float[GlowSlots];
    Vector2 _glowEye = new(float.MaxValue, float.MaxValue);
    int _glowCount;

    /// <summary>How many lit places light the clouds over the eye now (tests).</summary>
    public int GlowingPlaces => _glowCount;

    /// <summary>Every place with lamps that still work above its ground: a town's glow on the cloud over it.</summary>
    void FindLitPlaces(PlanetWorld world)
    {
        _litPlaces.Clear();
        _glowEye = new Vector2(float.MaxValue, float.MaxValue);
        foreach (Poi.PoiSite site in world.Pois)
        {
            if (site.Pending || site.Layout == null) continue;
            float lamps = 0f;
            Vector3 colour = Vector3.Zero;
            // As spawned, or as laid out until it is (a state's dead lamps only show once it is built).
            foreach (PoiGenerator.Gen.LightSpot l in site.Built?.Lights ?? site.Layout.Extras.Lights)
            {
                if (l.Mode is PoiGenerator.Gen.LightMode.Dead or PoiGenerator.Gen.LightMode.Bloom || l.Cell.Y < 0) continue;
                lamps += l.Energy;
                colour += new Vector3(l.Color.R, l.Color.G, l.Color.B) / 255f * l.Energy;
            }
            if (lamps <= 0f) continue;
            var (x, z) = site.Center;
            float size = MathF.Max((float)(site.Stamp.MaxX - site.Stamp.MinX), (float)(site.Stamp.MaxZ - site.Stamp.MinZ));
            _litPlaces.Add((new Vector2((float)x, (float)z), size * 0.5f + 500f + 45f * MathF.Sqrt(lamps), lamps, colour / lamps));
        }
    }

    /// <summary>The nearest lit places to the eye light the cloud over them, by night: their reach and their lamps' light.</summary>
    void GlowUnder(float night)
    {
        Camera3D camera = GalHack.View.Viewer.Of(this);
        if (camera == null || _world == null || _litPlaces.Count == 0 || night <= 0.01f)
        {
            if (_glowCount != 0) _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("glow_count"), 0);
            _glowCount = 0;
            _glowEye = new Vector2(float.MaxValue, float.MaxValue);
            return;
        }
        var eye = new Vector2(camera.GlobalPosition.X, camera.GlobalPosition.Z);
        if (eye.DistanceSquaredTo(_glowEye) > 150f * 150f)
        {
            // Into the eye's own frame, the near way round the planet: the glow sits over the place wherever the frame is.
            _glowEye = eye;
            double w = _world.Width, h = _world.Height;
            var near = new List<(float Gap, Vector2 At, float Reach, float Lamps, Vector3 Colour)>();
            foreach (var (at, reach, lamps, colour) in _litPlaces)
            {
                var to = new Vector2((float)Planets.Gen.Mathx.WrapDelta(at.X - eye.X, w), (float)Planets.Gen.Mathx.WrapDelta(at.Y - eye.Y, h));
                float gap = to.Length() - reach;
                if (gap < 9000f) near.Add((gap, eye + to, reach, lamps, colour));
            }
            near.Sort((a, b) => a.Gap.CompareTo(b.Gap));
            _glowCount = Math.Min(near.Count, GlowSlots);
            for (int i = 0; i < _glowCount; i++)
            {
                _glow[i] = new Vector4(near[i].At.X, near[i].At.Y, near[i].Reach, 0f);
                _glowLamps[i] = near[i].Lamps;
                _glowColours[i] = near[i].Colour;
            }
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("ground_glow_color"), _glowColours);
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("glow_count"), _glowCount);
        }
        // A camp's few lamps barely touch it; a town's many light it as much as it gets.
        for (int i = 0; i < _glowCount; i++) _glow[i].W = PlaceGlow * night * (1f - MathF.Exp(-_glowLamps[i] / 25f));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("ground_glow"), _glow);
    }

    /// <summary>The storm towers to draw: (x, z, radius, strength) in the frame, up to four.</summary>
    public void SetCells(Vector4[] cells, int count, float[] funnels = null)
    {
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("tower_wall"), funnels ?? new float[4]);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("tower"), cells);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("tower_count"), count);
    }

    /// <summary>
    /// The front to draw (zeros for none): <paramref name="line"/> a point of its edge's straight line (x, z, the copy
    /// nearest the eye) and the way it advances; <paramref name="shape"/> its strength, period along the line, spacing
    /// of its copies and depth; <paramref name="wave"/> the next copy's shift along, its bows' depth, bows and bays;
    /// <paramref name="kind"/> a shelf cloud along it (1), a roll cloud ahead (1), its seed and severity.
    /// </summary>
    public void SetFront(Vector4 line, Vector4 shape, Vector4 wave, Vector4 kind)
    {
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("front_line"), line);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("front_shape"), shape);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("front_wave"), wave);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("front_kind"), kind);
    }

    /// <summary>
    /// The noise the clouds are cut from: smooth simplex under one gentle warp, with nothing in it finer than
    /// about sixteen texels (the 3D detail is the fine grain, and it varies with height). The warp is one octave:
    /// FastNoiseLite's default is five, each six times the last, and the top three ran far past the texture's
    /// own resolution and scratched it at every texel, wrinkles the sky drew straight up into columns.
    /// </summary>
    public static FastNoiseLite CloudNoiseSource() => new()
    {
        Seed = 11, Frequency = 0.008f, FractalOctaves = 4, FractalGain = 0.5f, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
        DomainWarpEnabled = true, DomainWarpType = FastNoiseLite.DomainWarpTypeEnum.SimplexReduced, DomainWarpAmplitude = 30f, DomainWarpFrequency = 0.012f,
        DomainWarpFractalType = FastNoiseLite.DomainWarpFractalTypeEnum.None,
    };

    /// <summary>Growing cumulus to swell over fair-weather waterspouts: (x, z, radius, how far grown), up to two.</summary>
    public void SetCumulus(Vector4[] cells, int count)
    {
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cumulus"), cells);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cumulus_count"), count);
    }

    /// <summary>Hands a rain shaft the sky's own cloud-base inputs, so its top meets the underside the sky draws.</summary>
    public void ShareCloudBase(ShaderMaterial m)
    {
        m.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_noise"), _noise);
        m.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_scale"), _sky.GetShaderParameter("cloud_scale"));
        m.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_drift"), _sky.GetShaderParameter("cloud_drift"));
        m.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_base"), _sky.GetShaderParameter("cloud_base"));
    }

    /// <summary>Screenshots: 1 shows cloud coverage, 2 cloud colour, 0 the normal sky.</summary>
    public void DebugView(int view) => _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("debug_view"), view);

    /// <summary>Draws it at its <see cref="Days"/> with the weather's air for this frame (it keeps no clock: see <see cref="Clock"/>). <paramref name="latitude"/> is -1 (one pole) to 1 (the other): where you stand, unless <see cref="Stand"/> has said better.</summary>
    public void Advance(double delta, float latitude, AtmosphereState air, Vector2 wind)
    {
        if (System == null) return;
        if (!_stood) Stand(StarSystem.NoonLongitude, (latitude + 1f) * 0.5 * Math.PI, 0.0);
        Air = air;
        _cloudDrift += wind * (float)delta * 1.8f;
        if (wind.LengthSquared() > 0.01f) _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("storm_wind"), wind.Normalized());
        Apply();
    }

    /// <summary>Where this sky is seen from: a point of the map at a height over it, so east, up and south are the ground's there.</summary>
    public void Stand(double longitude, double colatitude, double height)
    {
        if (Model == null) return;
        var (e, u, n) = StarSystem.FrameAt(longitude, colatitude);
        _skyToGlobe = new Basis(V(e), V(u), V(n));
        _eye = u * (Model.Home.Radius + height);
        _stood = true;
    }

    /// <summary>Where this sky is seen from, up in orbit: its directions are the zone's, and <paramref name="eye"/> is in the globe's frame.</summary>
    public void Stand(Basis worldToGlobe, D3 eye)
    {
        _skyToGlobe = worldToGlobe;
        _eye = eye;
        _stood = true;
    }

    static Vector3 V(D3 d) => new((float)d.X, (float)d.Y, (float)d.Z);

    Vector3 InSky(D3 globe) => (_skyToGlobe.Inverse() * V(globe)).Normalized();

    /// <summary>The direction to the sun at a time of day (0 midnight, 0.5 noon) from where you stand.</summary>
    public Vector3 SunAt(double timeOfDay) => InSky(Model.ToStar(Math.Floor(Days) + timeOfDay, _eye));

    /// <summary>Puts the sun, the moons, the giant and the stars where the system has them this moment, from where you stand.</summary>
    public void Track()
    {
        Refresh();
        StarSystem m = Model;
        double days = Days;
        StarSystem.Orientation o = m.Orient(days);
        Surfaces?.Pump();
        (Vector3 Axis, Vector3 Zero) Turned(Orbiter b)
        {
            var (axis, zero) = m.Turned(b, days);
            return (InSky(o.ToGlobe(axis)), InSky(o.ToGlobe(zero)));
        }
        Basis system = new Basis(V(o.X), V(o.Y), V(o.Z)); // the globe's axes in the system's frame
        SkyToStars = system * _skyToGlobe;
        Vector3 toSun = InSky(m.See(m.Star, days, _eye, o).Direction);
        ToSun = toSun;
        SunLit = (float)(1.0 - m.EclipseAt(days, m.Position(m.Home, days) + o.ToSystem(_eye), m.Home).Covered);
        StarInField = (V(m.Position(m.Star, days) - m.Position(m.Home, days))).Normalized();
        Vector3 sunWay = SkyToWorld * toSun;
        Sun.LookAt(Sun.GlobalPosition - sunWay, MathF.Abs(sunWay.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        Skew();
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("star_turn"), Stars.Field * SkyToStars);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sky_to_globe"), _skyToGlobe);
        // The eye against the sphere the ring stands round, at the height it really is over it.
        double ringSphere = RingRadius > 0f ? RingRadius : m.Home.Radius;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("home_ring_eye"), V(_eye.Normalized * (1.0 + (_eye.Length - m.Home.Radius) / ringSphere)));

        _seen.Clear();
        foreach (Orbiter b in m.Bodies)
            if (b.Kind != OrbiterKind.Star && b.Kind != OrbiterKind.Belt && b != m.Home) _seen.Add(m.See(b, days, _eye, o));
        _seen.Sort((a, b) => b.Angular.CompareTo(a.Angular));
        _drawn.Clear();
        _brightest = Vector3.Up;
        _brightestEnergy = 0.06f; // starlight
        double giantAt = -1.0;
        _inSlots.Clear();
        foreach (Sighting s in _seen)
        {
            if (s.Body != m.Neighbour)
            {
                if (_inSlots.Count < BodySlots) _inSlots.Add(s);
                continue;
            }
            Vector3 dir = InSky(s.Direction), light = InSky(s.ToItsLight);
            giantAt = s.Distance;
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_dir"), dir);
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_radius"), s.Angular);
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_light"), light);
            var (giantAxis, giantZero) = Turned(s.Body);
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_layer"), Surfaces?.LayerOf(s.Body) ?? -1);
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_zero"), giantZero);
            NeighbourRing = giantAxis;
            _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("ring_normal"), NeighbourRing);
            float lit = Math.Clamp(-dir.Dot(light) * 0.5f + 0.5f, 0f, 1f);
            if (dir.Y > 0f && 0.25f * lit > _brightestEnergy) (_brightestEnergy, _brightest) = (0.25f * lit, dir);
            _drawn.Add((s.Body, dir, s.Angular));
        }
        _inSlots.Sort((a, b) => b.Distance.CompareTo(a.Distance));
        int slot = 0, behindGiant = 0;
        foreach (Sighting s in _inSlots)
        {
            Vector3 dir = InSky(s.Direction), light = InSky(s.ToItsLight);
            if (s.Distance > giantAt) behindGiant++;
            _bodyDirs[slot] = dir;
            _bodyLights[slot] = light;
            _bodyRadii[slot] = s.Angular;
            (_bodyAxes[slot], _bodyZeros[slot]) = Turned(s.Body);
            _bodyLayers[slot] = Surfaces?.LayerOf(s.Body) ?? -1;
            // Another body's shadow on it, drawn point by point (an umbra in a soft penumbra), dull red behind a world with air.
            if (Umbrae(s.Body, _bodyCasters, slot, 1, out _bodySun[slot]) == 0) _bodyCasters[slot] = Vector4.Zero;
            _bodyRed[slot] = _casters.Count > 0 && StarSystem.HasAir(_casters[0]) ? 1f : 0f;
            _bodyColors[slot++] = new Vector3(s.Body.Color.R, s.Body.Color.G, s.Body.Color.B);
            float phase = Math.Clamp(-dir.Dot(light) * 0.5f + 0.5f, 0f, 1f); // full when opposite the sun
            float e = 0.22f * phase * Smooth(-0.02f, 0.2f, dir.Y) * (s.Angular / 0.03f);
            if (e > _brightestEnergy) (_brightestEnergy, _brightest) = (e, dir);
            _drawn.Add((s.Body, dir, s.Angular));
        }
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("giant_at"), behindGiant);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_count"), slot);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_dir"), _bodyDirs);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_light"), _bodyLights);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_radius"), _bodyRadii);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_color"), _bodyColors);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_layer"), _bodyLayers);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_axis"), _bodyAxes);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_zero"), _bodyZeros);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_caster"), _bodyCasters);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_sun"), _bodySun);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("moon_red"), _bodyRed);
    }

    /// <summary>Recomputes lights and the sky from the current time and air (screenshots call it directly).</summary>
    public void Apply()
    {
        SkySystem s = System;
        Track();
        Vector3 toSun = ToSun;
        float day = DaylightOf(toSun.Y);
        Daylight = day;
        AtmosphereState air = Air;

        // The sun: star-coloured, warming toward the horizon, dimmed by weather and, low down, by
        // the long path its light takes through the air (to under half near the horizon).
        // With no air (a vacuum world) nothing reddens or dims it on its way down: a hard white disc to the horizon.
        bool vacuum = !s.Air.Present;
        float low = vacuum ? 0f : Smooth(0.35f, 0f, toSun.Y);
        Rgb light = Rgb.Lerp(s.StarColor, s.Sunset, low * 0.7f);
        // An eclipse: the light goes with the share of the disc still in sight, cooler as it goes,
        // and the shadows fade as the sun thins to a ring.
        float lit = Eclipses ? SunLit : 1f;
        light = Rgb.Lerp(light, new Rgb(0.6f, 0.68f, 0.86f), (1f - lit) * 0.55f);
        Sun.LightColor = C(light);
        Sun.LightEnergy = s.SunEnergy * Smooth(-0.05f, 0.1f, toSun.Y) * (vacuum ? 1f : AirMass(toSun.Y)) * air.SunScale * lit;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_lit"), lit);
        // The sun stays the sky's light even below the horizon (the shader reads its direction for
        // twilight); it just gives no light and casts no shadows then. Whether it is drawn casting is the view's (SunShadows).
        bool sunCasts = toSun.Y > -0.03f;
        SunShadows.Want(Sun, sunCasts, Math.Clamp(0.25f + air.SunScale, 0f, 1f) * Smooth(0.02f, 0.35f, lit));

        // Night light: the brightest moon (or the giant's reflected light, or starlight), so night is dark but playable.
        // It takes over the sun's shadows once the sun has none, so it stops at walls and roofs too: one
        // shadowed light at a time, and it stays out until the sun has gone so the two never leak past each other.
        SunShadows.Want(NightLight, !sunCasts);
        NightLight.LightEnergy = Smooth(-0.03f, -0.08f, toSun.Y) * Math.Clamp(_brightestEnergy, 0.06f, 0.35f) * air.SunScale;
        NightLight.LightColor = new Color(0.62f, 0.7f, 0.95f);
        Vector3 nightWay = _brightest.Y > 0.1f ? _brightest : new Vector3(0.3f, 1f, 0.2f).Normalized();
        nightWay = SkyToWorld * nightWay;
        NightLight.LookAt(NightLight.GlobalPosition - nightWay, MathF.Abs(nightWay.Z) > 0.99f ? Vector3.Up : Vector3.Forward);
        // The clouds are lit by night as the ground is, from the same way in the same colour (over the clouds,
        // with none of them in the way); and from under them by the lamps of lit places nearby.
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("night_light"), new Vector4(nightWay.X, nightWay.Y, nightWay.Z, Math.Clamp(_brightestEnergy, 0.06f, 0.35f)));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("night_color"), NightLight.LightColor);
        GlowUnder(1f - day);
        Stars.Poll();
        GalaxySky.SetPixel(_sky, this);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_time"), SunTime);

        // Clouds and overcast from the weather.
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_cover"), air.CloudCover);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_dark"), air.CloudDarkness);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_base"), air.CloudBase);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_thick"), air.CloudThickness);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_drift"), _cloudDrift);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("overcast"), air.Overcast);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("stratus"), air.Stratus);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cirrus"), air.Cirrus);
        // Overcast keeps the air's own hue under its cloud: it changes the sky's colour, never drains it (today's look greys
        // it, its clouds and its haze as it did, and keeps its grade's saturation).
        bool today = s.Palette?.Today ?? false;
        float greyed = today ? 0.7f : 0.35f;
        Rgb grey = Rgb.Lerp(Rgb.Lerp(s.Horizon, new Rgb(0.62f, 0.64f, 0.66f), greyed), new Rgb(0.2f, 0.21f, 0.24f), air.CloudDarkness);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("overcast_color"), C(grey));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_lit"), C(Rgb.Lerp(new Rgb(1f, 1f, 1f), s.StarColor, 0.12f) * s.CloudTint));
        // Ash over lava glows red from underneath, more so as daylight fades.
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_underglow"), s.Air.Kind == Planets.Gen.AirKind.Ash ? new Color(0.55f, 0.16f, 0.05f) * (0.35f + 0.65f * (1f - day)) : new Color(0, 0, 0));
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("cloud_shade"), C(Rgb.Lerp(Rgb.Lerp(s.Zenith, new Rgb(0.55f, 0.58f, 0.62f), today ? 0.6f : 0.35f) * s.CloudTint, new Rgb(0.16f, 0.17f, 0.2f), air.CloudDarkness)));

        // Fog: the air's haze colour, lit by the sun, greyed by overcast, dark at night. It is lit
        // as the ground is: by a sun that has climbed clear of the horizon's air, so haze and
        // valley fog under a low sun are dim and warm, never a white wall. The glow toward the sun
        // (sun scatter) is kept modest: a low sun shines through the haze, it doesn't blind.
        float fogLight = Smooth(-0.16f, 0.25f, toSun.Y);
        Rgb fog = Rgb.Lerp(s.Haze, grey, (today ? air.Overcast : Smooth(0.5f, 1f, air.Overcast)) * 0.8f) * (0.08f + 0.92f * fogLight); // the haze keeps its air's colour until the sky is really overcast
        fog = Rgb.Lerp(fog, s.Sunset * (0.8f * fogLight), low * day * 0.35f);
        Environment.FogLightColor = C(fog);
        Environment.FogDensity = air.FogDensity;
        Environment.FogSkyAffect = air.FogSkyAffect;
        // The scatter toward the sun and the glitter off water are the sun's own light: a low sun has
        // little left to give them, or the haze and the sea go white under it.
        float climbed = Smooth(0.02f, 0.38f, toSun.Y);
        Environment.FogSunScatter = (0.08f + 0.12f * s.Density) * (1f - air.Overcast) * (0.25f + 0.75f * climbed);
        Sun.LightSpecular = 0.2f + 0.8f * climbed;
        // Ash worlds are lit as much by their lava as their sun: never quite black.
        float floor = s.Air.Kind == Planets.Gen.AirKind.Ash ? 0.45f : 0.25f;
        Environment.AmbientLightEnergy = (floor + (1f - floor) * day) * air.AmbientScale;
        (Environment.AmbientLightColor, Environment.AmbientLightSkyContribution) = ShadeOf(s, day);
        Environment.AdjustmentSaturation = today ? air.Saturation : 1f;
        // No air, no sky light: a vacuum sky's radiance is black space, its stars and the bodies in it (the planet overhead
        // lighting the shade); what else reaches a shadow is the sunlit ground's bounce, as strong as its grey rock throws back,
        // in the shade's own colour opposite the star (owner: "deep grey moons, but saturated").
        if (vacuum && _world != null)
        {
            Color ground = _world.Look.Dust.SrgbToLinear(), shade = C(s.Shade).SrgbToLinear();
            float bounce = GroundBounce * Sun.LightEnergy * Math.Max(0f, toSun.Y) / ((1f - VacuumSkyShare) * Math.Max(0.05f, Environment.AmbientLightEnergy));
            float thrown = (0.2126f * ground.R * light.R + 0.7152f * ground.G * light.G + 0.0722f * ground.B * light.B) * bounce * VacuumShadeLift;
            Environment.AmbientLightColor = (shade * (thrown / Math.Max(1e-4f, 0.2126f * shade.R + 0.7152f * shade.G + 0.0722f * shade.B))).LinearToSrgb();
        }
        // A deposit keeps its colour: the terrain shader takes the shade light's own colour back off its ore (its grey stays).
        Color fill = Environment.AmbientLightColor.SrgbToLinear() * Environment.AmbientLightEnergy * (1f - Environment.AmbientLightSkyContribution);
        float luma = 0.2126f * fill.R + 0.7152f * fill.G + 0.0722f * fill.B;
        GalHack.View.Render.Global(this, ShadeFill, new Vector3(fill.R - luma, fill.G - luma, fill.B - luma)); // offered: the view writes the drawn world's (T2.7)
        SunShadows.Resolve(); // (a headless run draws no frame to settle it before)
    }

    /// <summary>The star a sky's sun shows, the same from every sky of its system (its lights share the star's one place in the shadow map).</summary>
    public static object StarOf(SkySystem s) => (s.Star, s.StarColor);

    static readonly StringName ShadeFill = "shade_fill";

    /// <summary>
    /// What lights shade under a sky at so much daylight (<see cref="Daylight"/>): the light's own colour (<see cref="SkySystem.Shade"/>), which
    /// goes with the daylight as the sky's light does, so night keeps its dark; and the share of it that is the sky's radiance instead
    /// (<see cref="SkySystem.SkyShare"/>). Under a strongly coloured sky of any hue both are softer by day, so paint keeps nearer its own
    /// colour there (owner, 28 Dec: "Go with B"): the own colour goes toward its grey and the sky's share comes down, by <see cref="SkySystem.ShadeSoftness"/>.
    /// </summary>
    public static (Color Own, float Sky) ShadeOf(SkySystem s, float day)
    {
        Color own = C(s.Shade * (0.06f + 0.94f * day));
        float sky = s.Air.Present ? s.SkyShare : VacuumSkyShare, soft = s.ShadeSoftness * day;
        if (soft <= 0f) return (own, sky);
        Color lit = own.SrgbToLinear();
        float grey = 0.2126f * lit.R + 0.7152f * lit.G + 0.0722f * lit.B;
        return (lit.Lerp(new Color(grey, grey, grey), SoftGrey * soft).LinearToSrgb(), sky * (1f - SoftSky * soft));
    }

    /// <summary>At the softest, how far the shade's own colour goes to its grey, and how much of the sky's share goes: look B's figures.</summary>
    const float SoftGrey = 0.85f, SoftSky = 0.56f;

    /// <summary>The share of a vacuum world's shade light its sky's radiance gives (the planet overhead), the rest the ground's bounce.</summary>
    const float VacuumSkyShare = 0.5f;

    /// <summary>
    /// How much brighter than the ground's bounce a vacuum world's shade is drawn: enough that its colour opposite the star shows (deep
    /// violet, blue or magenta shadows on grey rock: owner, 23 Nov, "deep grey moons, but saturated"), the shade still deep.
    /// </summary>
    const float VacuumShadeLift = 3f;

    /// <summary>How much of the sunlight on the ground comes back up into a shadow: a dim fill, the shade still near black.</summary>
    const float GroundBounce = 0.08f;

    /// <summary>
    /// Pools valley fog below a height: the low ground around the player plus the fog's depth. Godot's
    /// height fog thickens below that plane, so valleys fill and ridges stand clear.
    ///
    /// Morning fog forms overnight and burns off as the sun climbs: after noon only the weather's own
    /// ground fog lies in the valleys, so a setting sun brings none. And height fog thickens with how
    /// deep a point lies, not how far it is: seen from inside the bank, the ground at your feet would
    /// be as white as the far side of the valley. So once the camera is down in it, the layer gives
    /// way to plain distance fog: you see through it near you, and it closes in with distance.
    /// </summary>
    public void SetValleyFog(float floor, AtmosphereState air)
    {
        float valley = TimeOfDay < 0.5 ? air.ValleyFog : MathF.Min(air.ValleyFog, air.GroundFog);
        float depth = Atmosphere.ValleyFogDepthOf(valley);
        float top = floor + depth;
        Camera3D camera = GalHack.View.Viewer.Of(this);
        float inside = camera == null ? 0f : Math.Clamp((top - camera.GlobalPosition.Y) / depth, 0f, 1f);
        float layer = 1f - Smooth(0f, 0.3f, inside);
        Environment.FogHeight = top;
        Environment.FogHeightDensity = valley * 0.09f * layer;
        // The haze lies low: from high up the far land is seen through less of it (Atmosphere.FogFrom).
        float over = camera == null ? 0f : camera.GlobalPosition.Y - floor;
        // The weather's fog lies in the layer: full density inside it, fading out over a band above its top.
        float inFog = camera == null ? 1f : 1f - Smooth(0f, depth * 0.5f, camera.GlobalPosition.Y - top);
        Environment.FogDensity = Atmosphere.FogFrom(air.AirFog, over) + (air.FogDensity - air.AirFog) * inFog + valley * 0.004f * (1f - layer);
        // So does its wash over the sky: out of the layer the sky is fogged only as much as the air's own murk fogs it.
        Environment.FogSkyAffect = Mathf.Lerp(Atmosphere.SkyAffectOf(2.3f * 0.85f / MathF.Max(air.AirFog, 1e-7f)), air.FogSkyAffect, inFog);
    }

    /// <summary>
    /// How much of the sun's light gets through the air to the ground, by its height (the y of the
    /// direction to it): all of it from about 17° up, under half at the horizon.
    /// </summary>
    public static float AirMass(float sunY) => 0.45f + 0.55f * Smooth(0.02f, 0.3f, sunY);

    static Color C(Rgb c) => new(c.R, c.G, c.B);

    /// <summary>A ring as its body's record has it (none, or its edges, bands and colour), into the sky's uniforms: <paramref name="shown"/> and those named from <paramref name="name"/>.</summary>
    void ShowRing(string shown, string name, Ring? ring)
    {
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of(shown), ring != null);
        if (ring is not Ring r) return;
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of(name + "_inner"), (float)r.Inner);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of(name + "_outer"), (float)r.Outer);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of(name + "_band"), r.Band);
        _sky.SetShaderParameter(PlanetSurface.Fx.Names.Of(name + "_color"), C(r.Color));
    }

    /// <summary>How bright the sun's disc is high in a clear sky, times its energy: the same with no air in the way.</summary>
    public const float DiscEnergy = 18f;

    /// <summary>
    /// The sun as a sky draws it, this sky or space's (GalaxyShader's <c>sun_disc</c> and
    /// <c>sun_in_space</c>): one size, its real one (<see cref="StarSystem.SunAngular"/>), and with
    /// no air in the way one light, the star's colour as bright as a high sun's disc here. The
    /// air's glow round it and the screen's bloom go on top.
    /// </summary>
    public static void ShowSun(ShaderMaterial sky, StarSystem model, SkySystem system)
    {
        sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_radius"), model.SunAngular);
        Rgb disc = system.Palette?.Disc ?? system.StarColor; // the disc in its own colour: the eye adapts to its light, not to it
        sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_disc_light"), new Vector3(disc.R, disc.G, disc.B) * system.SunEnergy * DiscEnergy);
        sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_rim"), RimOf(system.Star));
        sky.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_heat"), model.SunHeat);
    }

    /// <summary>
    /// The colour at a star's limb, round its white-hot core, by its temperature (<see cref="StarModel.Kelvin"/>): deep orange-red
    /// for a cool star, pale for a hot one, blue past the white stars. Between the five temperatures it is set at, it blends.
    /// </summary>
    public static Vector3 RimOf(StarKind star)
    {
        float k = StarModel.Of(star).Kelvin;
        int i = 1;
        while (i < RimAt.Length - 1 && k > RimAt[i].Kelvin) i++;
        var (k0, c0) = RimAt[i - 1];
        var (k1, c1) = RimAt[i];
        return c0.Lerp(c1, Math.Clamp((k - k0) / (k1 - k0), 0f, 1f));
    }

    static readonly (float Kelvin, Vector3 Rim)[] RimAt =
    {
        (3300f, new Vector3(1f, 0.32f, 0.12f)), (4400f, new Vector3(1f, 0.46f, 0.18f)), (5800f, new Vector3(1f, 0.6f, 0.28f)),
        (7000f, new Vector3(1f, 0.86f, 0.68f)), (9000f, new Vector3(0.78f, 0.88f, 1f)),
    };

    /// <summary>
    /// What could shadow this world now, for its globe seen from orbit: the bodies nearest the
    /// sun's direction from it, up to <paramref name="into"/>'s length, each where it stands from
    /// the globe's centre in this sky's directions in globe radii (xyz) and its radius in globe
    /// radii (w); <paramref name="sun"/> the sun's angular radius. The globe darkens under each
    /// by the share of the sun it hides there (the eclipse's own sum, <see cref="StarSystem.Covered"/>).
    /// </summary>
    public int Umbrae(Vector4[] into, out float sun)
    {
        sun = 0f;
        StarSystem m = Model;
        return m == null ? 0 : Umbrae(m.Home, into, 0, into.Length, out sun);
    }

    readonly List<Orbiter> _casters = new();

    /// <summary>The star's light on other bodies and the dark of space round them: the light their globes get up close, so a body in this sky is lit as it is there.</summary>
    public void LightBodies(float energy, Color ambient)
    {
        _sky.SetShaderParameter("body_energy", energy);
        _sky.SetShaderParameter("body_ambient", ambient);
    }

    /// <summary>
    /// What could shadow a body (<see cref="StarSystem.Casters"/>), at most <paramref name="most"/> from <paramref name="at"/> in <paramref name="into"/>:
    /// each where it stands from the body's centre in this sky's directions, in the body's radii (xyz), and its
    /// radius in them (w). How many; <paramref name="sun"/> is the sun's angular radius from the body.
    /// </summary>
    int Umbrae(Orbiter body, Vector4[] into, int at, int most, out float sun)
    {
        StarSystem m = Model;
        double days = Days, R = body.Radius;
        sun = (float)m.Casters(body, days, _casters);
        StarSystem.Orientation o = m.Orient(days);
        D3 from = m.Position(body, days);
        int n = Math.Min(_casters.Count, most);
        for (int i = 0; i < n; i++)
        {
            Orbiter b = _casters[i];
            Vector3 p = _skyToGlobe.Inverse() * V(o.ToGlobe(m.Position(b, days) - from) * (1.0 / R));
            into[at + i] = new Vector4(p.X, p.Y, p.Z, (float)(b.Radius / R));
        }
        return n;
    }

    /// <summary>The sun's slow churn, seconds: wrapped so the shader never loses its precision.</summary>
    public static float SunTime => (float)(Time.GetTicksMsec() % 3_600_000UL) / 1000f;

    static float Smooth(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
