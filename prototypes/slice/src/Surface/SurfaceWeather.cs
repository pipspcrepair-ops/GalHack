using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using PlanetSurface.WeatherView;
using PlanetSurface.World;
using PlanetSurface.Terrain;
using Slice.Player;
using Weather.Model;
using Archetype = Planets.Gen.Archetype;

namespace Slice.Surface;

/// <summary>
/// The weather prototype's model on the planet, pushing bodies through the shared physics
/// module (the physics sandbox's <see cref="WeatherBridge"/>: wind by mass, tornadoes that
/// catch and fling), and what it looks like here: clouds and fog through planet-surface's sky
/// (<see cref="Atmosphere"/>), its lightning and tornado effects, rain, snow and dust around
/// the camera, and the ground getting wet, snowy or dusty through the shared shader globals.
/// </summary>
public partial class SurfaceWeather : Node3D, IWeatherScene
{
    public SurfaceZone Zone;

    /// <summary>The weather's forces on the one force path; also steps the model. Every world has one, from its facts (<see cref="SetWorld"/>).</summary>
    public WeatherBridge Bridge
    {
        get => _bridge ?? throw new InvalidOperationException($"weather {Name} was never given its world");
        private set => _bridge = value;
    }
    WeatherBridge _bridge;
    public WeatherSim Sim => Bridge.Sim;

    /// <summary>Where hazards happen: round each of the world's interest points (ARCHITECTURE.md 8), drawn or not.</summary>
    IReadOnlyList<PlanetSurface.Terrain.TerrainStreamer.Interest> Points => Zone.Game.Worlds.PointsOn(Zone);

    /// <summary>The world's first point (or its start with none): where its front, cells and dust storms form, and an undrawn world's funnels are placed from.</summary>
    Vector3 First => Points is { Count: > 0 } p ? p[0].At : Zone.Start;

    /// <summary>The bridge's points: the world's, in their fixed order.</summary>
    void FillPoints(List<(ulong Key, System.Numerics.Vector3 At)> into)
    {
        foreach (var p in Points) into.Add((p.Key, p.At.ToNumerics()));
    }

    /// <summary>Something happened (a strike, a funnel forming): the game warns and applies it.</summary>
    public event Action<WeatherEvent> Happened;

    public NoiseTexture2D CloudNoise { get; }
    public Texture2D SoftDot { get; }
    public Camera3D Camera => Zone.Camera;
    public Vector3 ToSun => Zone.Sky.ToSun;
    public float CloudBaseY => Zone.Sky.Air.CloudBase;
    public Vector2 Wind2D => Sim.Here.Wind; // the observer's: a dust storm's gale only inside it

    PlanetWorld _planet;

    /// <summary>The view's one lightning, while its world is the one drawn; null while it simulates undrawn (its strikes then show nothing).</summary>
    LightningFx _lightning => GalHack.View.Viewer.Of(this) != null ? Zone.Game.Lightning : null;
    readonly Dictionary<int, TornadoFx> _tornadoes = new();
    readonly List<Emitter> _emitters = new();
    Emitter _rain, _snow, _dust, _motes;
    GpuParticles3D _splash;
    GpuParticlesCollisionHeightField3D _stops;
    float _windTravel, _stopsTimer;
    int _lastStep = -1;

    /// <summary>The eye is shut in something that moves faster than the top-down picture follows: a ship in flight.</summary>
    public Func<bool> Enclosed = () => false;

    /// <summary>How much of what falls and blows gets near the eye, 0 to 1: nothing under water, in a ship in flight or where no sky reaches (a sealed room, a deep cave); by a door or a window the drops stop on what they hit.</summary>
    public float SkyAtEye
    {
        get
        {
            // The orbit's zone has no water and no sky light of its own: open space.
            if (Zone.Underwater?.CameraUnder == true || Enclosed()) return 0f;
            return Mathf.Clamp(((Zone.Light?.EyeOpen ?? 1f) - 0.01f) * 14f, 0f, 1f); // the eye's openness only ever eases towards nothing
        }
    }

    /// <summary>Drops, and their splashes, are being drawn around the eye (tests).</summary>
    public bool RainShown => _rain?.Node.Visible == true;
    public bool SplashShown => _splash?.Visible == true;

    /// <summary>A strike's real light right now, and one set off by hand (tests).</summary>
    public float StrikeLight => _lightning?.StrikeEnergy ?? 0f;
    public void StrikeAt(Vector3 at) => _lightning?.Strike(at);
    /// <summary>The lightning itself (tests and screenshots).</summary>
    public PlanetSurface.WeatherView.LightningFx Lightning => _lightning;

    /// <summary>The rain falling where the camera is, 0 to 1.</summary>
    public float RainHere => Camera == null ? 0f : Sim.RainAt(Camera.GlobalPosition);

    /// <summary>The storm towers this frame, and their rain shafts.</summary>
    readonly Vector4[] _towers = new Vector4[MostTowers];
    readonly float[] _funnels = new float[MostTowers];
    /// <summary>For tests: draw the towers without their rain shafts.</summary>
    public bool ShaftsHidden;
    readonly List<(MeshInstance3D node, ShaderMaterial draw)> _shafts = new();
    const int MostTowers = 4;
    float _flicker = 4f;
    readonly RandomNumberGenerator _rng = new() { Seed = 90125 };

    /// <summary>Thunder on its way: seconds yet, where the strike was, how far off.</summary>
    readonly List<(float left, Vector3 at, float distance)> _thunder = new();

    /// <summary>Thunders still on their way to the ear (tests).</summary>
    public int ThunderComing => _thunder.Count;

    /// <summary>How long a strike's thunder takes to arrive, seconds: sound crosses a kilometre in about three.</summary>
    public static float ThunderDelay(float metres) => metres / 343f;

    /// <summary>A strike was seen: its thunder arrives when the sound has come that far.</summary>
    public void Thunder(Vector3 at)
    {
        float distance = (Camera?.GlobalPosition ?? First).DistanceTo(at);
        _thunder.Add((ThunderDelay(distance), at, distance));
    }

    void Rumble(float dt, Vector3 camera)
    {
        for (int i = _thunder.Count - 1; i >= 0; i--)
        {
            var (left, at, distance) = _thunder[i];
            left -= dt;
            if (left > 0f)
            {
                _thunder[i] = (left, at, distance);
                continue;
            }
            _thunder.RemoveAt(i);
            Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Thunder, camera + (at - camera).Normalized() * 20f,
                1f - Mathf.Clamp(distance / 5000f, 0f, 0.3f), Mathf.Clamp(6f - distance / 60f, -14f, 6f));
        }
    }

    readonly List<StormCell> _near = new();
    readonly List<(int Id, Vector3 At, float Radius, float Strength, bool Funnel)> _drawn = new();

    /// <summary>The towers the sky drew this frame, where they stand near the camera (tests).</summary>
    public IReadOnlyList<(int Id, Vector3 At, float Radius, float Strength, bool Funnel)> Drawn => _drawn;

    /// <summary>
    /// The towers nearest the camera the sky draws: a storm funnel's own over it (its wall to the ground), then the storm's cells.
    /// </summary>
    void PickTowers(Vector3 camera)
    {
        _drawn.Clear();
        CellRules r = Sim.Data.Cells;
        foreach (Tornado t in Sim.Tornadoes)
        {
            if (_drawn.Count >= MostTowers) return;
            if (!t.Storm || t.Done || t.Kind == TornadoKind.DustDevil || (t.Kind == TornadoKind.Waterspout && t.Group != t.Id - 1)) continue; // a spout group's first
            float strength = MathF.Max(0.5f, Sim.LocalAt(t.Position).Cellular);
            _drawn.Add((t.Id, _planet.NearestCopy(_planet.Canonical(new Vector3(t.Position.X, 0f, t.Position.Z)), camera), r.RadiusMin + (r.RadiusMax - r.RadiusMin) * (t.Id * 0.6180339f % 1f), strength, true));
        }
        Sim.CellsNear(camera, _near, MostTowers - _drawn.Count);
        foreach (StormCell cell in _near)
            _drawn.Add((cell.Id, _planet.NearestCopy(_planet.Canonical(cell.Position), camera), cell.Radius, cell.Strength * Sim.Current.Cellular, false));
    }

    /// <summary>Tells the sky where the towers stand, hangs a rain shaft under each, and flickers them from within.</summary>
    void SyncCells(float dt, Vector3 camera)
    {
        int count = 0;
        Conditions c = Sim.Current;
        PickTowers(camera);
        foreach (var (id, towerAt, radius, strength, funnel) in _drawn)
        {
            Vector3 at = towerAt;
            _towers[count] = new Vector4(at.X, at.Z, radius, strength);
            _funnels[count] = funnel ? 1f : 0f;
            if (count >= _shafts.Count) _shafts.Add(AddShaft());
            var (node, draw) = _shafts[count];
            float baseY = at.Y - 10f, height = CloudBaseY + 100f - baseY, reach = radius * 0.85f; // up into the cloud: the shader ends the veil at the sky's own base
            Vector2 wind2 = Sim.Current.Wind;
            Vector2 lean = wind2 * 6f; if (lean.Length() > height * 0.3f) lean = lean.Normalized() * height * 0.3f;
            float bound = reach * 1.9f + lean.Length();
            node.Visible = !ShaftsHidden;
            node.GlobalTransform = new Transform3D(Basis.Identity.Scaled(new Vector3(bound * 1.2f, height * 1.3f, bound * 1.2f)), new Vector3(at.X + lean.X * 0.5f, baseY + height * 0.6f, at.Z + lean.Y * 0.5f));
            // The mesh stands taller than the volume, so a view ray can never skirt its rim and still cross the veil.
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("axis_base"), new Vector3(at.X, baseY, at.Z));
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("shaft_height"), height);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("reach"), reach);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("bound"), bound);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("lean"), lean);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("drift"), wind2 * 0.04f);
            Zone.Sky.ShareCloudBase(draw);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("towers"), _towers);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("tower_n"), Mathf.Min(MostTowers, 4));
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("tower_wall"), _funnels);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("skirt_amount"), Mathf.Clamp((c.Rain - 0.5f) * 2f, 0f, 1f) * strength);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("seed"), (id * 0.6180339f) % 1f);
            // Standing in it there's nothing to see of it: the falling rain has taken over.
            float away = new Vector2(camera.X - at.X, camera.Z - at.Z).Length();
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("amount"), 0.9f * strength * Mathf.Clamp((c.Rain + 0.25f) * 1.2f, 0f, 1f) * Mathf.Clamp((away - reach * 0.9f) / (reach * 0.4f), 0f, 1f));
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("to_sun"), ToSun);
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_glow"), new Color(1f, 0.82f, 0.55f).Lerp(new Color(1f, 1f, 1f), Mathf.Clamp(ToSun.Y * 3f, 0f, 1f)));
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("sun_amount"), Mathf.Clamp(ToSun.Y * 6f + 0.4f, 0f, 1f) * (0.3f + 0.7f * Zone.Sky.Daylight));
            draw.SetShaderParameter(PlanetSurface.Fx.Names.Of("tint"), new Color(0.3f, 0.33f, 0.38f) * (0.12f + 0.88f * Zone.Sky.Daylight));
            count++;
        }
        Zone.Sky.SetCells(_towers, count, _funnels);
        for (int i = count; i < _shafts.Count; i++) _shafts[i].node.Visible = false;

        if (count == 0 || c.LightningPerMinute < 0.1f || (_flicker -= dt) > 0f) return;
        _flicker = _rng.RandfRange(2.5f, 9f);
        Vector4 tower = _towers[_rng.RandiRange(0, count - 1)];
        _lightning?.CloudFlash(new Vector3(tower.X, CloudBaseY + 120f, tower.Y), _rng.RandfRange(0.25f, 0.6f));
    }

    /// <summary>Tells the sky where the front is: the copy of its line nearest the camera, the way it advances, its shape.</summary>
    void SyncFront(Vector3 camera)
    {
        Front f = Sim.Front;
        if (f == null || f.Strength < 0.005f)
        {
            Zone.Sky.SetFront(Vector4.Zero, Vector4.Zero, Vector4.Zero, Vector4.Zero);
            return;
        }
        Vector3 c = _planet.NearestCopy(_planet.Canonical(f.Centre), camera);
        Zone.Sky.SetFront(new Vector4(c.X, c.Z, f.Heading.X, f.Heading.Y), new Vector4(f.Strength, f.Period, f.Spacing, f.Depth),
            new Vector4(f.Shear, f.Bow, f.Bows, f.Bays), new Vector4(f.Kind == FrontKind.Storm ? 1f : 0f, f.Roll ? 1f : 0f, f.Seed, f.Severity));
    }

    readonly Dictionary<int, Storm> _storms = new();
    readonly List<int> _gone = new();
    float? _aerial;

    /// <summary>The drawn body of a dust storm (tests and screenshots), or null.</summary>
    public PlanetSurface.Fx.Volume StormOf(int id) => _storms.GetValueOrDefault(id)?.Body;

    /// <summary>Steps a dust storm's body is drawn in: enough for its heaps near the eye, few enough for the frame.</summary>
    const int StormSteps = 28;

    /// <summary>
    /// Each dust storm as a body of dust in the ground's own colour, lit by the sun, standing on the
    /// land up to its height (planet-surface's general volume, Fx.Volume), and the eye's fog turning to
    /// its murk as deep as the eye is in one: the fog draws the haze inside it, the body its wall and
    /// billows, so going in and coming out are one smooth change.
    /// </summary>
    void SyncDust(Vector3 camera, float open)
    {
        Godot.Environment env = Zone.Sky.Environment;
        Color haze = env.FogLightColor;
        // Tan, not orange. The body is lit by the engine as the land is; the murk inside it, which the eye's fog draws, is its
        // colour in the haze's light (the hour's), with a little of the sun's that gets in.
        Color dust = Muted(_planet.Look.Dust, 0.25f);
        Color sun = Muted(Zone.Sky.Sun.LightColor.SrgbToLinear() * Zone.Sky.Sun.LightEnergy, 0.5f);
        Color deep = Muted(dust, 0.45f).SrgbToLinear() * (Muted(haze.SrgbToLinear(), 0.5f) * env.AmbientLightEnergy * 0.8f + sun * 0.06f);
        // It is shaded away from the light that lights it most: the sun, or the night light once the sun is down.
        Vector3 toLight = ToSun.Y > -0.03f ? ToSun : Zone.Sky.NightLight.GlobalTransform.Basis.Z;
        // Deep in it the murk hides the sky and everything far off alike, in its own colour. The fog carries most of it, a
        // little less in a lull and more in a gust; the body's heaps add the rest, uneven, streaming past the eye.
        float inside = Sim.DustDepth(camera) * open;
        float mean = Sim.MeanWindAt(camera).Length(), gust = mean > 0.5f ? Mathf.Clamp(Sim.WindAt(camera).Length() / mean, 0.6f, 1.5f) : 1f;
        _aerial ??= env.FogAerialPerspective;
        env.FogLightColor = haze.Lerp(deep.LinearToSrgb(), inside);
        env.FogSkyAffect = Mathf.Lerp(env.FogSkyAffect, 1f, inside);
        env.FogAerialPerspective = Mathf.Lerp(_aerial.Value, 0f, inside);
        env.FogDensity *= Mathf.Lerp(1f, 0.5f * gust, inside);

        _gone.Clear();
        foreach (int id in _storms.Keys) _gone.Add(id);
        foreach (DustStorm d in Sim.DustStorms)
        {
            if (d.Strength < 0.005f || DustStorm.Apart(d.Position, camera, Sim.WorldSize).Length() > Sim.Data.DustStorms.Range) continue;
            _gone.Remove(d.Id);
            if (!_storms.TryGetValue(d.Id, out Storm s))
            {
                s = new Storm(new PlanetSurface.Fx.Volume { Name = $"DustStorm{d.Id}" });
                AddChild(s.Body);
                _storms[d.Id] = s;
            }
            Vector3 at = _planet.NearestCopy(_planet.Canonical(d.Position), camera);
            // It stands on the land: its floor under the lowest ground of its footprint, its top its height over the middle's.
            // The ground under it is looked at again only once it has gone a good way, not every frame.
            if (s.Laid.DistanceSquaredTo(at) > 150f * 150f)
            {
                var along = new Vector3(d.Heading.X, 0f, d.Heading.Y) * d.HalfLength;
                var across = new Vector3(-d.Heading.Y, 0f, d.Heading.X) * d.HalfWidth;
                s.Middle = s.Floor = Sim.GroundHeight(at.X, at.Z);
                for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    Vector3 p = at + along * i + across * j;
                    s.Floor = MathF.Min(s.Floor, Sim.GroundHeight(p.X, p.Z) - 40f);
                }
                s.Laid = at;
            }
            const float billow = 280f;
            s.Body.Shape(new Vector2(at.X, at.Z), d.Heading, new Vector2(d.HalfLength, d.HalfWidth), s.Floor, s.Middle + d.Height - s.Floor, 0.3f, billow);
            // As thick inside as its weather's visibility makes the fog (Atmosphere's rule), thinner up top; great lobes that
            // ride on it a little faster than it moves, climbing its face, so its front rolls. Its outline drawn crisper than
            // the model's ramp: the wall is seen as a wall, and inside the eye's fog carries most of the murk.
            s.Body.Look(dust, 2.3f * 0.85f / d.Air.Visibility, 0.35f, MathF.Min(d.Edge, 150f), 900f, d.Velocity * 1.15f, 2.5f, d.Strength);
            s.Body.Light(toLight, env.FogLightColor, env.FogDensity, StormSteps);
        }
        foreach (int id in _gone)
        {
            _storms[id].Body.QueueFree();
            _storms.Remove(id);
        }
    }

    /// <summary>A drawn dust storm, and the ground it was last stood on.</summary>
    sealed class Storm(PlanetSurface.Fx.Volume body)
    {
        public readonly PlanetSurface.Fx.Volume Body = body;
        public Vector3 Laid = new(float.MaxValue, 0f, 0f);
        public float Floor, Middle;
    }

    /// <summary>A colour moved toward its own grey by a share.</summary>
    static Color Muted(Color c, float share)
    {
        float grey = c.R * 0.2126f + c.G * 0.7152f + c.B * 0.0722f;
        return c.Lerp(new Color(grey, grey, grey, c.A), share);
    }

    (MeshInstance3D, ShaderMaterial) AddShaft()
    {
        var draw = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/rainshaft.gdshader") };
        var node = new MeshInstance3D
        {
            Name = "RainShaft", MaterialOverride = draw, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
            Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, CapTop = false, CapBottom = false, RadialSegments = 24, Rings = 1 },
        };
        AddChild(node);
        return (node, draw);
    }

    /// <summary>What falls stops on whatever is there (ground, roofs, ships, water): there is no other cover check.</summary>
    public bool FallStopsOnContact => _rain?.Process.CollisionMode == ParticleProcessMaterial.CollisionModeEnum.HideOnContact && _stops != null;

    /// <summary>How far over the eye the drops start, metres: above any ordinary roof, and half their life up.</summary>
    const float RainSheet = 16f;

    /// <summary>The top-down picture of what stands around the camera, this big, moved in steps of <see cref="StopsStep"/>.</summary>
    const float StopsSize = 112f, StopsHeight = 140f, StopsStep = 8f;

    sealed class Emitter
    {
        public GpuParticles3D Node;
        public ParticleProcessMaterial Process;
        public StandardMaterial3D Draw;
        public Vector3 Offset;
    }

    public SurfaceWeather()
    {
        CloudNoise = new NoiseTexture2D
        {
            Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Seed = 3, Frequency = 0.012f, FractalOctaves = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin },
        };
        SoftDot = new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.35f, 1f } },
        };
    }

    /// <summary>
    /// What falls and blows (rain, snow, dust, motes, splashes, and what stops them), made once the zone has a world
    /// with weather to show: a zone in space never pays for particles it can't have.
    /// </summary>
    void Dress()
    {
        if (_rain != null) return;
        // A top-down depth picture of everything around the camera: what falls dies on it.
        _stops = new GpuParticlesCollisionHeightField3D
        {
            Name = "Stops", Size = new Vector3(StopsSize, StopsHeight, StopsSize), Resolution = GpuParticlesCollisionHeightField3D.ResolutionEnum.Resolution256,
            UpdateMode = GpuParticlesCollisionHeightField3D.UpdateModeEnum.WhenMoved, Visible = false, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
            HeightfieldMask = 0xFFFFFFFFu & ~(1u << 1), // not the sleeper's own body
        };
        AddChild(_stops);
        _splash = AddSplash();
        // Fine soft streaks, of many lengths and brightnesses, that only come in a few metres from the eye.
        // Each starts on one sheet well overhead: a drop born under a roof would die, and splash, in mid-air.
        _rain = AddEmitter("Rain", 3400, 2.2f, new Vector3(18, 0.5f, 18), new Vector3(0, RainSheet, 0),
            new QuadMesh { Size = new Vector2(0.03f, 0.8f) }, new Color(0.82f, 0.88f, 0.94f, 0.5f), billboard: false, Streak());
        _rain.Process.ScaleMin = 0.5f;
        _rain.Process.ScaleMax = 1.35f;
        _rain.Process.ColorInitialRamp = new GradientTexture1D { Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 0.22f), new Color(1, 1, 1, 0.6f), new Color(1, 1, 1, 1f) }, Offsets = new[] { 0f, 0.6f, 1f } } };
        _rain.Draw.DistanceFadeMinDistance = 1.2f;
        _rain.Draw.DistanceFadeMaxDistance = 5f;
        _rain.Node.SubEmitter = _rain.Node.GetPathTo(_splash);
        _rain.Process.SubEmitterMode = ParticleProcessMaterial.SubEmitterModeEnum.AtCollision;
        _rain.Process.SubEmitterAmountAtCollision = 1;
        _snow = AddEmitter("Snow", 3200, 2.5f, new Vector3(16, 7, 16), new Vector3(0, 6, 0),
            new QuadMesh { Size = new Vector2(0.06f, 0.14f) }, new Color(1.3f, 1.35f, 1.45f, 1f), billboard: false);
        // Blowing dust: a low haze of big soft banks, drifting and slowly turning, and a few motes in it.
        _dust = AddEmitter("Dust", 96, 5f, new Vector3(26, 4, 26), new Vector3(0, 3, 0),
            new QuadMesh { Size = new Vector2(13f, 9f) }, new Color(0.42f, 0.2f, 0.08f, 0.2f), billboard: true, PlanetSurface.Fx.Debris.Haze);
        _dust.Process.AngleMax = 360f;
        _dust.Process.AngularVelocityMin = -7f;
        _dust.Process.AngularVelocityMax = 7f;
        _dust.Process.ScaleMin = 0.7f;
        _dust.Process.ScaleMax = 1.8f;
        _dust.Process.ColorRamp = new GradientTexture1D { Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.45f, 1f } } };
        _dust.Draw.DistanceFadeMinDistance = 1.5f;
        _dust.Draw.DistanceFadeMaxDistance = 7f;
        _motes = AddEmitter("Motes", 110, 2.6f, new Vector3(13, 3, 13), new Vector3(0, 1.8f, 0),
            new QuadMesh { Size = new Vector2(0.035f, 0.035f) }, new Color(0.8f, 0.65f, 0.48f, 0.55f), billboard: true);
        _motes.Process.ScaleMin = 0.5f;
        _motes.Process.ScaleMax = 1.5f;
        _motes.Draw.DistanceFadeMinDistance = 0.3f;
        _motes.Draw.DistanceFadeMaxDistance = 1.2f;
    }

    /// <summary>A rain streak: soft across, tapering at both ends.</summary>
    static Texture2D Streak()
    {
        const int W = 8, H = 48;
        Image image = Image.CreateEmpty(W, H, true, Image.Format.Rgba8);
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float across = 1f - MathF.Abs((x + 0.5f) / W * 2f - 1f), along = (y + 0.5f) / H;
            float a = across * across * Mathf.Pow(MathF.Sin(along * MathF.PI), 1.4f) * (0.55f + 0.45f * along);
            image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>What a drop does where it lands: a tiny crown of droplets, seen only close to.</summary>
    GpuParticles3D AddSplash()
    {
        var node = new GpuParticles3D
        {
            Name = "Splash", Amount = 340, Lifetime = 0.2f, LocalCoords = false,
            VisibilityAabb = new Aabb(new Vector3(-80, -60, -80), new Vector3(160, 120, 160)), Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
            ProcessMaterial = new ParticleProcessMaterial
            {
                Gravity = new Vector3(0f, -9f, 0f), Direction = Vector3.Up, Spread = 38f, InitialVelocityMin = 0.7f, InitialVelocityMax = 1.9f,
                EmissionShapeOffset = new Vector3(0f, 0.22f, 0f), ScaleMin = 0.5f, ScaleMax = 1.2f,
                ColorRamp = new GradientTexture1D { Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 0.9f), new Color(1, 1, 1, 0) } } },
            },
            DrawPass1 = new QuadMesh { Size = new Vector2(0.06f, 0.06f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                VertexColorUseAsAlbedo = true, AlbedoColor = new Color(0.84f, 0.9f, 0.95f, 0.5f), AlbedoTexture = SoftDot,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                // Past the minimum it's the far end that fades: gone beyond a dozen metres or so.
                DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha, DistanceFadeMinDistance = 14f, DistanceFadeMaxDistance = 7f,
            },
        };
        AddChild(node);
        return node;
    }

    /// <summary>
    /// The weather a kind of world gets, by the weather data's planet kinds (the same mapping
    /// planet-surface's weather rig uses).
    /// </summary>
    public static string ArchetypeFor(PlanetSpec spec)
    {
        if (spec.Has(Modifier.PerpetualStorm)) return "storm";
        if (spec.Has(Modifier.Archipelago) && spec.Archetype == Archetype.Temperate) return "ocean";
        return (spec.Archetype, spec.Variant) switch
        {
            (Archetype.Temperate, 0) => "temperate",
            (Archetype.Temperate, _) => "swamp",
            (Archetype.Arid, _) => "arid",
            (Archetype.Ice, _) => "ice",
            (Archetype.Lava, _) => "lava",
            (Archetype.Alien, 0) => "storm",
            _ => "swamp",
        };
    }

    /// <summary>Seconds of the opening with no severe weather: a sleeper's first job is the pod, not a tornado.</summary>
    public const double CalmOpening = 12 * 60;

    /// <summary>
    /// Starts the world's weather from its facts (ARCHITECTURE.md 8). With air: a quiet sky, and of the weather seeds that follow
    /// from the planet's, the first whose forecast keeps the opening free of severe weather; after that it is the planet's own
    /// weather, every storm warned before it arrives. With none (a vacuum body, space): still air, the same system with nothing in it.
    /// </summary>
    public void SetWorld()
    {
        // The last world's dust storms go with it.
        foreach (Storm s in _storms.Values) s.Body.QueueFree();
        _storms.Clear();
        WeatherData data = Zone.Data.Weather;
        Zone.Physics.ForceProviders.Clear();
        if (!Zone.HasAir)
        {
            World = WorldWeather.Neutral;
            Bridge = new WeatherBridge(WeatherSim.Still(data)) { Points = FillPoints, Clock = () => Zone.Game.Clock };
            return;
        }
        PlanetWorld planet = _planet = Zone.Planet;
        Dress();
        WeatherSim sim = Make(data, planet);
        World = sim.World;
        Bridge = new WeatherBridge(sim) { Points = FillPoints, Clock = () => Zone.Game.Clock };
        Zone.Physics.ForceProviders.Add(Bridge);
    }

    /// <summary>
    /// A world's weather from its facts alone: the same for the world itself and for anything reading it from outside at the same
    /// clock (the globe from orbit, a check).
    /// </summary>
    public static WeatherSim Make(WeatherData data, PlanetWorld planet)
    {
        string archetype = ArchetypeFor(planet.Spec);
        WorldWeather world = WorldOf(data, planet);
        WeatherSim sim = null;
        for (ulong k = 0; k < 1024; k++)
        {
            sim = new WeatherSim(data, archetype, Hash.Of(planet.Spec.Seed, k), WeatherKind.Clouds, world, (float)planet.Map.Climate.BaseC);
            sim.EnsureTimeline(CalmOpening);
            bool calm = true;
            foreach (Segment s in sim.Timeline)
                if (s.Start < CalmOpening && data.State(s.Kind).Severe) calm = false;
            if (calm) break;
        }
        // The surface a strike or a whirl stands on: the water's where there is water over the ground.
        sim.GroundHeight = (x, z) =>
        {
            float ground = planet.Terrain.Natural(x, z);
            return planet.WaterSurfaceAt(new Vector3(x, 0f, z)) is float water && water > ground ? water : ground;
        };
        sim.WorldSize = new Vector2((float)planet.Width, (float)planet.Height);
        sim.OpenWater = (x, z) => OpenWater(planet, x, z);
        sim.Land = LandOf(planet, data.Regions);
        return sim;
    }

    /// <summary>Under this density a world's sky has no air to speak of, and no weather.</summary>
    public const float NoAir = 0.05f;

    /// <summary>The drawn funnel of a tornado (tests), or null.</summary>
    public TornadoFx FunnelOf(int id) => _tornadoes.TryGetValue(id, out TornadoFx fx) ? fx : null;

    /// <summary>The game's own shelter at a point (a place's roof, a hole deep enough): no weather reaches there.</summary>
    public Func<Vector3, bool> Shelter = static _ => false;

    public bool ShelteredAt(Vector3 at) => Shelter(at);

    /// <summary>This world's own weather dials, rolled from its climate and weather layers.</summary>
    public WorldWeather World { get; private set; }

    /// <summary>A world's weather dials: its rolled facts (climate, water) and layers lean its type's weights.</summary>
    public static WorldWeather WorldOf(WeatherData data, PlanetWorld planet)
    {
        var roll = planet.Layers;
        var layers = new List<string>();
        if (roll != null) foreach (var l in roll.Rolled) layers.Add(l.Id);
        return WorldWeather.Roll(data.Worlds, roll?.Facts, layers, planet.Spec.Seed);
    }

    /// <summary>
    /// The land and climate at a point as the weather reads it, off the world map: its height, slope,
    /// humidity and temperature today (°C), its sea, and how wooded and how loose its ground is by biome (the weather
    /// data's tables).
    /// </summary>
    public static Func<float, float, Ground> LandOf(PlanetWorld planet, RegionRules rules) => LandOf(planet.Map, rules);

    public static Func<float, float, Ground> LandOf(WorldMap map, RegionRules rules)
    {
        var forest = new float[256];
        var loose = new float[256];
        foreach (Biome b in Enum.GetValues<Biome>())
        {
            forest[(int)b] = rules.Forest.TryGetValue(b.ToString(), out float f) ? f : 0f;
            loose[(int)b] = rules.Loose.TryGetValue(b.ToString(), out float l) ? l : 0f;
        }
        var mountain = new float[256];
        var rugged = new float[256];
        foreach (Landform l in Enum.GetValues<Landform>())
        {
            mountain[(int)l] = rules.Mountains.Contains(l.ToString()) ? 1f : 0f;
            rugged[(int)l] = LandformInfo.Openness(l) switch { Openness.Open => 0f, Openness.Rolling => 0.5f, _ => 1f };
        }
        return (x, z) =>
        {
            double px = Mathx.WrapX(x, map.WidthMeters), pz = Mathx.Wrap(z, map.HeightMeters);
            int cell = map.CellAt(px, pz);
            byte biome = map.Biome[cell], land = map.Landform[cell];
            return new Ground(map.AboveSea(px, pz), map.Sample(map.Slope, px, pz), forest[biome],
                map.Sample(map.Humidity, px, pz), map.Sample(map.Temperature, px, pz), map.Has(cell, CellFlags.Water), loose[biome],
                mountain[land], rugged[land]);
        };
    }

    /// <summary>A sea or a lake at a point, not a stream: water a metre and a half deep there and 60 m round it.</summary>
    static bool OpenWater(PlanetWorld planet, float x, float z)
    {
        for (int k = 0; k < 5; k++)
        {
            float px = x + (k == 1 ? 60f : k == 2 ? -60f : 0f), pz = z + (k == 3 ? 60f : k == 4 ? -60f : 0f);
            if (planet.WaterSurfaceAt(new Vector3(px, 0f, pz)) is not float water) return false;
            if (water - planet.Terrain.Natural(px, pz) < 1.5f) return false;
        }
        return true;
    }

    /// <summary>The air right now, for the sky.</summary>
    public AtmosphereState Air(float sunHeight) =>
        Atmosphere.Compute(Zone.Planet.Sky, Sim.IsStill ? Atmosphere.Clear() : AirHere(), sunHeight);

    /// <summary>
    /// The weather where the camera is: out from under a cell the air is clear and the sun comes
    /// through, with the storm standing in plain sight over there; under it, the weather in full.
    /// </summary>
    Conditions AirHere() => Camera == null ? Sim.Current : AirAt(Sim, Camera.GlobalPosition);

    /// <summary>The weather the sky over a point shows, as <see cref="AirHere"/> has it for the camera: the globe reads it for every place on the map.</summary>
    public static Conditions AirAt(WeatherSim sim, Vector3 p)
    {
        Conditions c = sim.LocalAt(p);
        // Ahead of a storm's front the sky is still the fair one: its deck stands over there, dark against it.
        if (sim.Front is { Kind: FrontKind.Storm } f)
        {
            float clear = f.Clear(p);
            c[Param.CloudCover] = Mathf.Lerp(c.CloudCover, MathF.Min(c.CloudCover, 0.4f), clear);
            c[Param.CloudDarkness] = Mathf.Lerp(c.CloudDarkness, MathF.Min(c.CloudDarkness, 0.2f), clear);
        }
        if (c.Cellular <= 0.01f) return c;
        float open = c.Cellular * (1f - sim.CellCover(p));
        c[Param.VisibilityLog] = Mathf.Lerp(c[Param.VisibilityLog], MathF.Max(c[Param.VisibilityLog], 3.95f), open);
        c[Param.GroundFog] *= 1f - open;
        c[Param.Solar] = Mathf.Lerp(c.Solar, MathF.Max(c.Solar, 0.75f), open);
        c[Param.Cellular] = open; // right under a tower the whole deck is the storm's
        return c;
    }

    // ---- Each tick: the model has stepped inside the physics host; pass on what happened ------

    /// <summary>Something happened in this world's weather: a strike is shown, and everything attached to the world hears it.</summary>
    public void Raise(WeatherEvent e)
    {
        if (e.Kind == WeatherEventKind.LightningStrike) _lightning?.Strike(e.Position); // drawn only in the world drawn
        Happened?.Invoke(e);
    }

    /// <summary>Whether a listener hears this world's weather events (tests).</summary>
    public bool Hears(object listener) => Happened?.GetInvocationList().Any(d => d.Target == listener) == true;

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.Arrived || Sim.IsStill) return; // its world not yet arrived (its one readiness signal), or no air: nothing happens in it
        if (Sim.Steps != _lastStep)
        {
            _lastStep = Sim.Steps;
            foreach (WeatherEvent e in Sim.Events) Raise(e);
        }
        SyncTornadoes();
        if ((_ravageTimer -= (float)delta) <= 0f)
        {
            _ravageTimer = 0.2f;
            foreach (Tornado t in Sim.Tornadoes)
                if (t.Touchdown && t.Strength > 0.25f && t.Kind != TornadoKind.DustDevil) Ravage(t);
        }
        Gust((float)delta);
        WindFells((float)delta);
    }

    float _ravageTimer;
    TreeFx _trees;
    readonly List<FloraSolid> _torn = new();

    /// <summary>Trees a tornado has torn up (tests).</summary>
    public int TreesTorn { get; private set; }

    /// <summary>The most trees one funnel tears up per pass: the ground's rebuild stays cheap.</summary>
    const int TornPerPass = 3;

    /// <summary>
    /// What a funnel does as it passes: the trees it reaches go down for good (the felled list, the
    /// stumps left behind) and creatures in it are flung, as players and vehicles are. Nothing
    /// sheltered is touched: a place's creatures live in their own sims, out of its reach.
    /// </summary>
    void Ravage(Tornado t)
    {
        Vector3 near = First;
        foreach (var p in Points)
            if (Wildlife.WildSim.Flat(_planet.NearestCopy(t.Position, p.At) - p.At).Length() < Wildlife.WildSim.Flat(_planet.NearestCopy(t.Position, near) - near).Length()) near = p.At;
        Vector3 at = _planet.NearestCopy(_planet.Canonical(t.Position), near);
        float reach = t.Rules.CaptureRadius * 1.6f;
        _torn.Clear();
        foreach (var (solid, offset) in Zone.Streamer.SolidsNear(at, reach))
        {
            Vector3 c = solid.Center + offset;
            if (!solid.Fellable || new Vector2(c.X - at.X, c.Z - at.Z).Length() > reach) continue;
            _torn.Add(solid);
            if (_torn.Count >= TornPerPass) break;
        }
        foreach (FloraSolid s in _torn) TearUp(s, at, t);
        ThrowCreatures(t, at, reach);
        Zone.Dust.Puff(at + Vector3.Up * 0.6f, new Color(_planet.Look.Dust, 1f), 3f);
    }

    /// <summary>Trees torn up whole and thrown, snapped (a stump left), and uprooted to fall (a root hole left) (tests).</summary>
    public int TreesThrown { get; private set; }
    public int TreesSnapped { get; private set; }
    public int TreesUprooted { get; private set; }

    /// <summary>The torn trees' effects: stumps, root holes, trunks falling, lying and flying (tests).</summary>
    public TreeFx Trees => _trees;

    /// <summary>The most trees in the air at once: the rest of what a funnel tears up falls where it stood.</summary>
    public const int MostFlyingTrees = 6;

    /// <summary>What a tree weighs, kg: its trunk's wood and its crown, by its real height as it stood.</summary>
    public static float TreeMass(FloraSolid tree, float height)
    {
        float r = MathF.Max(0.08f, tree.Extents.X), h = MathF.Max(1f, height);
        return MathF.PI * r * r * h * 700f * 1.6f;
    }

    /// <summary>The last tree thrown: its size as it stood, and the size of the body it flew as (tests: the same tree, the same size).</summary>
    public (Vector3 Standing, Vector3 Flying) LastThrown { get; private set; }

    // The tree being felled: its own mesh and its standing transform (turn and scale), and its standing size.
    Mesh _felledMesh;
    Basis _felledTurn = Basis.Identity;
    Vector3 _felledBounds;
    Color _felledTint;

    /// <summary>
    /// A tree in a funnel's reach goes, by its weight against the tornado's pull, by the force module's own
    /// rule for every body: one light enough for the updraft is pulled up whole, roots and all, and thrown
    /// (a root hole left); a heavier one is snapped, a stump left and its trunk thrown down, or blown over
    /// whole, its root plate torn out. Either way it is gone for good (the felled list).
    /// </summary>
    void TearUp(FloraSolid tree, Vector3 funnel, Tornado t)
    {
        if (!Fell(tree, funnel, out Vector3 root, out Vector3 away, out float height, out Color leaf)) return;
        float mass = TreeMass(tree, height);
        Vector3 radial = new Vector3(root.X - funnel.X, 0f, root.Z - funnel.Z);
        radial = radial.LengthSquared() > 1e-4f ? radial.Normalized() : Vector3.Right;
        var around = new Vector3(-radial.Z, 0f, radial.X);
        Vector3 throwV = TornadoThrow(t.Rules, mass, t.Strength, around, radial);
        if (throwV.Y > 6f && _trees.Flying < MostFlyingTrees)
        {
            TreesThrown++;
            _trees.Hole(root, MathF.Max(0.6f, tree.Extents.X * 3f));
            FlungTree flung = _trees.Throw(root, throwV + t.Velocity, height, tree.Extents.X, leaf, (x, z) => Zone.Grounds.Natural(x, z), Zone.Physics.Zone.Strength, _felledMesh, _felledTurn, _felledTint);
            LastThrown = (_felledBounds, flung.Bounds);
        }
        else Topple(tree, root, away, height, leaf);
        _trees.Leaves(root + Vector3.Up * height, leaf, 20, 2.2f);
    }

    /// <summary>A tree that goes over where it stands: a thin trunk snaps (a stump left), a thick one is torn out by its root plate (a hole left).</summary>
    void Topple(FloraSolid tree, Vector3 root, Vector3 away, float height, Color leaf)
    {
        bool snaps = tree.Extents.X < 0.08f * height; // slender for its height: the trunk gives before the roots
        if (snaps) TreesSnapped++;
        else
        {
            TreesUprooted++;
            _trees.Hole(root, MathF.Max(0.6f, tree.Extents.X * 3f));
        }
        _trees.Fell(root, away, height, tree.Extents.X, leaf, crown: true, body: _felledMesh, turn: _felledTurn, stump: snaps, custom: _felledTint, stilts: Zone.SpeciesOf(tree.Plant)?.Genome.Perched == true);
    }

    /// <summary>Takes a tree out of the world for good, and where it stood: false if it is already gone.</summary>
    bool Fell(FloraSolid tree, Vector3 from, out Vector3 root, out Vector3 away, out float height, out Color leaf)
    {
        root = away = default;
        height = 0f;
        leaf = default;
        if (_planet.Felled.Contains(tree.Id)) return false;
        Vector3 c = _planet.NearestCopy(_planet.Canonical(tree.Center), from);
        root = new(c.X, c.Y - tree.Extents.Y, c.Z);
        // The plant as it stands, before it goes: its own mesh, its turn and scale, and so its real size.
        _felledMesh = null;
        _felledTurn = Basis.Identity;
        _felledTint = default;
        // A plant is in the scatter twice, near and far: take its near self (its own variant, tint and glow);
        // the far stand-in only if the near one isn't built here, and then as its full near mesh.
        bool near = false;
        foreach (TerrainStreamer.PlantSighting s in Zone.Streamer.FloraNear(root, 4f))
        {
            if (s.Id != tree.Id || (near && s.Variant < 0)) continue;
            _felledMesh = Zone.Streamer.MeshOf(s);
            _felledTurn = s.Turn;
            _felledTint = s.OwnTint;
            root = s.Root;
            near = s.Variant >= 0;
            if (near) break;
        }
        Aabb stood = _felledMesh != null ? new Transform3D(_felledTurn, Vector3.Zero) * _felledMesh.GetAabb() : new Aabb(-tree.Extents, tree.Extents * 2f);
        _felledBounds = stood.Size;
        // Gone in the same tick its stand-in appears: never a gap, never two.
        _planet.Felled.Add(tree.Id);
        Zone.Streamer.Fell(tree.Id);
        TreesTorn++;
        if (_trees == null)
        {
            _trees = new TreeFx();
            Zone.AddChild(_trees);
        }
        away = root - from;
        away = new Vector3(-away.Z, 0f, away.X) + away * 0.4f; // round with the wind, and out
        if (away.LengthSquared() < 0.01f) away = Vector3.Right;
        leaf = TreeFx.LeafColour(tree.Kind);
        height = MathF.Max(2f, _felledMesh != null ? stood.End.Y : tree.Extents.Y * 2f);
        return true;
    }

    float _treeGust;

    /// <summary>
    /// Wind strong enough snaps or blows over trees near each point, the weaker ones first: a tree goes
    /// when the wind's push on its crown, by its size, beats what its trunk holds. A hurricane's gusts take
    /// the odd tree round you; a gale none. One at a time round each, a few a minute at most.
    /// </summary>
    void WindFells(float dt)
    {
        if ((_treeGust -= dt) > 0f) return;
        _treeGust = 1.5f;
        if (Bridge.Calm) return;
        foreach (var p in Points) FellNear(p.At);
    }

    void FellNear(Vector3 near)
    {
        float wind = Sim.WindAt(near).Length();
        if (wind < 30f) return;
        foreach (var (solid, offset) in Zone.Streamer.SolidsNear(near, 70f))
        {
            if (!solid.Fellable) continue;
            Vector3 at = solid.Center + offset;
            float w = Sim.WindAt(at).Length();
            float h = MathF.Max(1f, solid.Extents.Y * 2f), r = MathF.Max(0.08f, solid.Extents.X);
            // The crown's drag over the trunk's strength: tall slender trees go first, stout ones hold.
            float load = 0.5f * Weather.Forces.ForceModule.AirDensity * (h * h * 0.25f) * w * w * h * 0.6f;
            float holds = 1.2e7f * r * r * r;
            if (load < holds) continue;
            if (!Fell(solid, at - new Vector3(Sim.WindAt(at).X, 0f, Sim.WindAt(at).Z), out Vector3 root, out Vector3 away, out float height, out Color leaf)) continue;
            Vector3 downwind = Sim.WindAt(at);
            Topple(solid, root, new Vector3(downwind.X, 0f, downwind.Z), height, leaf);
            _trees.Leaves(root + Vector3.Up * height, leaf, 14, 2f);
            return;
        }
    }

    void ThrowCreatures(Tornado t, Vector3 at, float reach)
    {
        foreach (LifePatch patch in Zone.Wildlife.Patches)
        {
            Vector3 centre = patch.PatchLocal(_planet.NearestCopy(at, patch.Origin));
            if (patch.Outside(patch.FromPatch(centre)) > reach) continue;
            foreach (Wildlife.Creature c in patch.Sim.Creatures)
            {
                Vector3 d = c.Position - centre;
                var flat = new Vector2(d.X, d.Z);
                float r = flat.Length();
                if (c.Thrown || r > reach) continue;
                Vector2 radial = r > 0.01f ? flat / r : Vector2.Right;
                var around = new Vector3(-radial.Y, 0f, radial.X);
                var outward = new Vector3(radial.X, 0f, radial.Y);
                patch.Sim.Throw(c, TornadoThrow(t.Rules, Wildlife.Heft.Mass(c.Species), t.Strength, around, outward) + t.Velocity);
            }
        }
    }

    /// <summary>
    /// How a tornado throws a creature or a person of this mass: by the force module's own rule for
    /// players and vehicles. Its share of the pull falls past the tornado's mass limit (the same
    /// <see cref="Weather.Forces.ForceModule.MassShare"/>); it is carried up only as far as that share
    /// of the updraft beats its weight, to the release height at most, and flung out by its share of
    /// the fling. A light body flies far; a heavy one is only dragged a little way round.
    /// </summary>
    public static Vector3 TornadoThrow(TornadoRules rules, float mass, float strength, Vector3 around, Vector3 outward)
    {
        const float g = 9.8f, tumbleG = 18f * 0.6f; // a thrown creature falls on the Bestiary's tumble (Locomotion)
        float share = Weather.Forces.ForceModule.MassShare(mass, rules.LiftMassLimit) * strength;
        float updraft = rules.Response * rules.LiftSpeed;
        float climb = Math.Clamp((share * (updraft + g) - g) / updraft, 0f, 1f); // 1: carried all the way up
        float up = MathF.Sqrt(2f * tumbleG * rules.ReleaseHeight * climb);
        return (outward * rules.FlingSpeed + around * (rules.OrbitSpeed * 0.6f + rules.FlingSpeed * 0.6f)) * share + Vector3.Up * up;
    }

    float _gustTimer;

    /// <summary>
    /// Wind on creatures and people out in the open: the same drag and the same footing as a player's
    /// (<see cref="GalHack.Physics.WalkController.Footing"/>). Where it pushes a body harder than its
    /// feet hold, it is knocked off them and tumbles downwind; light ones in a gale, heavy ones never.
    /// </summary>
    void Gust(float dt)
    {
        _gustTimer -= dt;
        if (_gustTimer > 0f) return;
        _gustTimer = 0.5f;
        if (Bridge.Calm) return;
        foreach (LifePatch patch in Zone.Wildlife.Patches)
            foreach (Wildlife.Creature c in patch.Sim.Creatures)
            {
                if (c.Thrown || c.Dead || c.Space != null || c.Species.Flies) continue;
                Vector3 world = c.Position + patch.Origin;
                Vector3 wind = Sim.WindAt(world);
                float push = CreaturePush(c.Species, wind.Length());
                if (push <= Footing) continue;
                float speed = wind.Length();
                patch.Sim.Throw(c, wind / MathF.Max(speed, 0.1f) * (push - Footing) * 0.5f + Vector3.Up * 1.5f);
            }
    }

    /// <summary>The feet's hold against a push, m/s²: a walker's (the shared walk rules), for creatures and people alike.</summary>
    const float Footing = 5f;

    /// <summary>What a wind of this speed does to a creature or a person standing in it, m/s²: drag by its side-on area over its mass.</summary>
    public static float CreaturePush(Wildlife.Species s, float wind)
    {
        float area = MathF.Max(0.02f, s.BodyLength * s.BodyHeight * 0.7f) * 0.8f; // side on, a bluff body
        return 0.5f * Weather.Forces.ForceModule.AirDensity * area * wind * wind / MathF.Max(0.1f, Wildlife.Heft.Mass(s));
    }

    void SyncTornadoes()
    {
        var alive = new HashSet<int>();
        Vector3 eye = Camera?.GlobalPosition ?? First;
        foreach (Tornado t in Sim.Tornadoes)
        {
            alive.Add(t.Id);
            if (!_tornadoes.TryGetValue(t.Id, out TornadoFx fx))
            {
                fx = new TornadoFx { Name = $"Tornado{t.Id}", Fx = this, Rules = t.Rules, Soil = _planet.Look.Dust };
                AddChild(fx);
                _tornadoes[t.Id] = fx;
            }
            fx.Follow(t);
            fx.GlobalPosition = _planet.NearestCopy(_planet.Canonical(t.Position), eye);
            // Up into the lumpy bulge of the storm's dark base, at any distance and as it lowers; a fair-weather
            // spout into the flat base of its cumulus; a dust devil only as high as it whirls, into clear air.
            fx.ReachTo(t.Kind == TornadoKind.DustDevil ? t.Height : CloudBaseY - (t.Storm ? 150f : 10f) - fx.GlobalPosition.Y);
            Uproot(t, fx.GlobalPosition);
        }
        var gone = new List<int>();
        foreach (int id in _tornadoes.Keys) if (!alive.Contains(id)) gone.Add(id);
        foreach (int id in gone)
        {
            _tornadoes[id].QueueFree();
            _tornadoes.Remove(id);
        }
        SyncCumulus(eye);
    }

    readonly Vector4[] _cumulus = new Vector4[2];

    /// <summary>The growing cumulus a fair-weather waterspout hangs from: the sky swells a cloud with a flat dark base over each base of them.</summary>
    void SyncCumulus(Vector3 eye)
    {
        int n = 0;
        var seen = new HashSet<int>();
        foreach (Tornado t in Sim.Tornadoes)
        {
            if (t.Kind != TornadoKind.Waterspout || t.Storm || n >= _cumulus.Length || !seen.Add(t.Group)) continue;
            Vector3 at = _planet.NearestCopy(_planet.Canonical(t.Position), eye);
            float grown = Mathf.Clamp(0.4f + t.Age / 30f, 0f, 1f) * (t.Dissipating ? MathF.Max(t.Strength, 0.4f) : 1f);
            _cumulus[n++] = new Vector4(at.X, at.Z, 520f, grown);
        }
        Zone.Sky.SetCumulus(_cumulus, n);
    }

    /// <summary>
    /// A tornado leaves a trail: every tree in its core goes, whatever the species, by the same felling
    /// as the tool's, so it stays gone. Only what's loaded near the player is touched, and a few a pass.
    /// </summary>
    void Uproot(Tornado t, Vector3 at)
    {
        if (t.Age < t.Rules.FormSeconds) return;
        // Listed first: felling changes the very lists being read.
        var inCore = new List<long>();
        foreach (var (solid, _) in Zone.Streamer.SolidsNear(at, t.Rules.CoreRadius))
            if (solid.Fellable && inCore.Count < 3) inCore.Add(solid.Id);
        foreach (long id in inCore)
            if (_planet.Felled.Add(id)) Zone.Streamer.Fell(id);
    }

    // ---- Each frame: what you see -----------------------------------------------------------

    public override void _Process(double delta)
    {
        if (!Zone.Arrived || Sim.IsStill || Camera == null) return; // its world not yet arrived (its one readiness signal), no air, or nothing draws it
        float dt = (float)delta;
        Vector3 camera = Camera.GlobalPosition;
        Conditions c = Sim.LocalAt(camera); // the camera's region's weather, under its part of the front
        // Nothing of the sky reaches under the water or a sealed room. Everywhere else it falls until it hits something.
        float open = SkyAtEye;
        Vector3 wind = Sim.WindAt(camera);
        Drive(_rain, RainHere * open, wind + Vector3.Down * 14f, camera);
        Drive(_snow, MathF.Max(c.Snow, c.Embers * 0.5f) * open, wind * 0.9f + Vector3.Down * 2.2f, camera);
        Drive(_dust, c.Dust * open, wind * 0.8f, camera);
        Drive(_motes, c.Dust * open, wind + Vector3.Up * 0.25f, camera);
        _splash.Visible = _rain.Node.Visible;
        _splash.GlobalPosition = camera; // its drops live in the world: only its culling box goes with the eye
        Color dust = _planet.Look.Dust;
        _dust.Draw.AlbedoColor = new Color(dust.R * 0.8f, dust.G * 0.75f, dust.B * 0.7f, 0.2f);
        _motes.Draw.AlbedoColor = new Color(dust.R * 1.1f, dust.G * 1.05f, dust.B, 0.55f);
        KeepStops(camera, dt);
        SyncCells(dt, camera);
        SyncFront(camera);
        SyncDust(camera, open);
        Rumble(dt, camera);

        Vector2 w = c.Wind;
        float speed = w.Length();
        Vector2 dir = speed > 0.01f ? w / speed : Vector2.Right;
        _windTravel = (_windTravel + speed * dt) % 8000f;
        GroundCover g = Sim.Ground;
        // Engine-wide: offered as this world's, written by the view while it is the one drawn (T2.7).
        GalHack.View.Render.Global(this, WindGlobal, new Vector4(dir.X, dir.Y, speed, _windTravel));
        GalHack.View.Render.Global(this, GroundGlobal, new Vector4(g.Wetness, g.Snow, g.Dust, c.Solar));
        LightningFx bolt = _lightning;
        Vector3 flash = bolt?.FlashAt ?? Vector3.Zero; // where the cloud is lit from, in the world
        GalHack.View.Render.Global(this, FlashGlobal, new Vector4(flash.X, flash.Y, flash.Z, bolt?.Flash ?? 0f));
    }

    /// <summary>The weather's shader globals, and what they stand at where the drawn world has no weather to show (an airless world, space).</summary>
    public static readonly StringName WindGlobal = "weather_wind", GroundGlobal = "weather_ground", FlashGlobal = "weather_flash";

    /// <summary>A world with no weather shows none, whatever world was drawn before.</summary>
    public static void DeclareGlobals()
    {
        foreach (StringName name in new[] { WindGlobal, GroundGlobal, FlashGlobal }) GalHack.View.Render.Default(name, Vector4.Zero);
    }

    /// <summary>
    /// Keeps the top-down picture over the camera while anything falls. It is taken again only when
    /// it moves, a step at a time, and now and then for whatever has been built or flown in since.
    /// </summary>
    void KeepStops(Vector3 camera, float dt)
    {
        bool falling = _rain.Node.Visible || _snow.Node.Visible || _dust.Node.Visible;
        bool shown = _stops.Visible;
        _stops.Visible = falling;
        if (!falling) return;
        Vector3 at = (camera / StopsStep).Floor() * StopsStep;
        _stopsTimer -= dt;
        if (!shown || _stopsTimer <= 0f)
        {
            _stopsTimer = 4f;
            at.X += 0.01f; // any move takes the picture again
        }
        if (at != _stops.GlobalPosition) _stops.GlobalPosition = at;
    }

    Emitter AddEmitter(string name, int amount, float lifetime, Vector3 extents, Vector3 offset, QuadMesh mesh, Color color, bool billboard, Texture2D texture = null)
    {
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = extents,
            Gravity = Vector3.Zero, Direction = Vector3.Down, Spread = 3f, InitialVelocityMin = 10f, InitialVelocityMax = 12f,
            CollisionMode = ParticleProcessMaterial.CollisionModeEnum.HideOnContact,
            ColorRamp = new GradientTexture1D
            {
                Gradient = new Gradient
                {
                    Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 1), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) },
                    Offsets = new[] { 0f, 0.12f, 0.8f, 1f },
                },
            },
        };
        var draw = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true, AlbedoColor = color, AlbedoTexture = texture ?? (billboard ? SoftDot : null),
            BillboardMode = billboard ? BaseMaterial3D.BillboardModeEnum.Particles : BaseMaterial3D.BillboardModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha, DistanceFadeMinDistance = 0.6f, DistanceFadeMaxDistance = billboard ? 2.5f : 4f,
        };
        var node = new GpuParticles3D
        {
            Name = name, Amount = amount, Lifetime = lifetime, Preprocess = lifetime, ProcessMaterial = process, DrawPass1 = mesh,
            MaterialOverride = draw, LocalCoords = false, AmountRatio = 0f, Visible = false, CollisionBaseSize = 0.05f,
            VisibilityAabb = new Aabb(new Vector3(-60, -40, -60), new Vector3(120, 80, 120)),
            TransformAlign = billboard ? GpuParticles3D.TransformAlignEnum.Disabled : GpuParticles3D.TransformAlignEnum.ZBillboardYToVelocity,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(node);
        var emitter = new Emitter { Node = node, Process = process, Draw = draw, Offset = offset };
        _emitters.Add(emitter);
        return emitter;
    }

    /// <summary>An emitter's share, velocity and box: upwind of the camera by half a lifetime of drift.</summary>
    static void Drive(Emitter e, float amount, Vector3 velocity, Vector3 camera)
    {
        e.Node.AmountRatio = Mathf.Clamp(amount, 0f, 1f);
        e.Node.Visible = amount > 0.005f;
        if (!e.Node.Visible) return;
        float speed = velocity.Length();
        e.Process.Direction = speed > 0.01f ? velocity / speed : Vector3.Down;
        e.Process.InitialVelocityMin = speed * 0.9f;
        e.Process.InitialVelocityMax = speed * 1.1f;
        var horizontal = new Vector3(velocity.X, 0, velocity.Z);
        e.Node.GlobalPosition = camera + e.Offset - horizontal * ((float)e.Node.Lifetime * 0.5f);
    }
}

