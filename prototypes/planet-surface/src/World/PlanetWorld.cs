using System;
using System.Collections.Generic;
using System.Diagnostics;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.Terrain;
using TerrainDigging.Terrain;
using PoiSite = PlanetSurface.Poi.PoiSite;
using WorldProfile = PoiGenerator.Gen.WorldProfile;

namespace PlanetSurface.World;

/// <summary>
/// Everything about one planet that the surface needs, built off the main thread when you
/// arrive: the generator's world map, the POIs placed on it and the pads they sit on, the voxel
/// terrain source and store, the ground palette, and the sky its system gives it.
/// </summary>
public sealed partial class PlanetWorld
{
    public readonly PlanetSpec Spec;
    public readonly WorldMap Map;
    public readonly GroundPalette Palette;
    public readonly PlanetTerrainSource Source;
    /// <summary>The ground as everything but the start's bunker left it: what the bunker was sited on, and what is planned later reads, so nothing goes round it. <see cref="Source"/> itself on a world with none.</summary>
    public readonly PlanetTerrainSource Laid;
    public readonly GalHack.Terrain.Ground Terrain;
    public readonly LandingSite Landing;
    public readonly IReadOnlyList<PoiSite> Pois;
    public SkySystem Sky { get; private set; }
    public readonly WorldLook Look;

    /// <summary>Every plant on this world, rolled from its seed, climate, air and star: scatter, ruins, cover and weeds all read it.</summary>
    public readonly PlanetFlora Flora;

    /// <summary>
    /// The world's profile, rolled first from its seed: whether it was ever inhabited, its old
    /// population, starport and trade, and two tech levels (low, mid or high): before the collapse
    /// (the old world: ruins, POI families, infrastructure, wrecked traffic, decorations) and now
    /// (the living: settlements and faction places, their gear, defences and animals).
    /// </summary>
    public readonly WorldProfile Profile;

    /// <summary>How deep in the galaxy this world lies, 0 on the rim to 1 at the core, from its star's real place (-1 for a lone world).</summary>
    public float Depth { get; private set; } = -1f;

    /// <summary>The galaxy this world is in, and its star there (null and -1 for a lone world).</summary>
    public GalHack.Stars.Galaxy Catalogue => Context?.Share?.Catalogue;
    public int StarId => Context?.Share?.Star ?? -1;

    /// <summary>What this world rolled, layer by layer, lived on or not (null only for a world built without its places' catalogue, a tool's): its places are laid out from it.</summary>
    public PoiGenerator.Gen.WorldRoll Layers { get; private set; }

    /// <summary>How it was built: its place in its system, what the new game forced onto its roll, and its load's counts.</summary>
    public BuildContext Context { get; private set; }

    /// <summary>The POI library the world was built from (its dressing table among it); null where none was given.</summary>
    public PoiGenerator.Gen.PoiLibrary Library { get; private set; }

    /// <summary>
    /// What the rest of the world reads off its layers: its plants, creatures, paint and sound, and
    /// the hooks others read (<see cref="PoiGenerator.Gen.WorldReading.Age"/> and <see cref="PoiGenerator.Gen.WorldReading.Severity"/>
    /// for decay, <see cref="PoiGenerator.Gen.WorldReading.Storm"/> and <see cref="PoiGenerator.Gen.WorldReading.Dry"/> for the weather).
    /// </summary>
    public readonly PoiGenerator.Gen.WorldReading Reading;

    /// <summary>
    /// Every blast on this world, one record each (<see cref="PoiGenerator.Gen.Strike"/>): a blast site's
    /// own, and where a war's strikes came down on its targets. The craters in the ground, the decay of
    /// the places round them, the dead ash ground, the thinned plants and the map all read these, so
    /// they always agree. Empty on a world no blast touched.
    /// </summary>
    public readonly IReadOnlyList<PoiGenerator.Gen.Strike> Blasts;

    /// <summary>What the war's blasts left in the ground here, RAD (a nuclear crater and its ring; 0 elsewhere): added to the world's background by the suit.</summary>
    public float RadiationAt(double x, double z)
    {
        float rad = 0f;
        foreach (PoiGenerator.Gen.Strike b in Blasts)
        {
            if (b.Rad <= 0f) continue;
            double dx = Mathx.WrapDelta(x - b.X, Map.WidthMeters), dz = Mathx.WrapDelta(z - b.Z, Map.HeightMeters);
            if (Math.Abs(dx) > b.Dead || Math.Abs(dz) > b.Dead) continue;
            rad = MathF.Max(rad, b.RadiationAt((float)Math.Sqrt(dx * dx + dz * dz)));
        }
        return rad;
    }

    /// <summary>
    /// The world round the places, when its code is compiled in (src/World/Infra: the infrastructure
    /// network, see PlanetWorld.Infra.cs). Projects that compile only this file build worlds without it.
    /// </summary>
    readonly object _around;
    public readonly double BuildMs;

    public double Width => Map.WidthMeters;

    /// <summary>This world's star and everything round it, seen from here: the one source of truth for the sky, in every view. A lone world has none.</summary>
    public StarSystem StarSystem => _system ??= Context?.Share is { } share ? share.System.SeenFrom(share.Body)
        : throw new InvalidOperationException($"{Spec} is a lone world, built with no system");
    StarSystem _system;
    public double Height => Map.HeightMeters;

    /// <summary>
    /// Trees felled on this planet, by scatter id (<see cref="Terrain.FarBuilder.ScatterId"/>): gone
    /// at every level of detail, through streaming, saves and loads, as terrain edits are. Broken ore
    /// tell rocks keep their (negative) ids here too.
    /// </summary>
    public readonly HashSet<long> Felled = new();

    /// <summary>Where the felled trees are saved: beside the terrain's save, written the same moment.</summary>
    public string FelledPath => SavePath + ".felled";

    /// <summary>The colour a place's rubble takes: the planet's own rock.</summary>
    public PoiGenerator.Gen.Rgb RubbleRock => new(Rgb.Byte(Palette.Rock.R), Rgb.Byte(Palette.Rock.G), Rgb.Byte(Palette.Rock.B));

    PoiGenerator.Gen.Rgb? _weed;
    bool _weedKnown;

    /// <summary>The colour weeds take in a place's cracks: the planet's own low growth, or null on a world where nothing grows.</summary>
    public PoiGenerator.Gen.Rgb? Weed
    {
        get
        {
            if (_weedKnown) return _weed;
            _weedKnown = true;
            if (Flora.AnyLowGrowth() is not Rgb low) return null;
            Rgb c = low.Saturate(0.8f) * 0.85f;
            return _weed = new PoiGenerator.Gen.Rgb(Rgb.Byte(c.R), Rgb.Byte(c.G), Rgb.Byte(c.B));
        }
    }

    /// <summary>The colour of what the tool knocks off a cell of ground at a point (frame coordinates): what that cell is made of, here.</summary>
    public Color ChipColor(CellMaterial material, Vector3 at)
    {
        double x = Mathx.WrapX(at.X, Width), z = Mathx.Wrap(at.Z, Height);
        var cell = new TerrainDigging.Terrain.Int3((int)Math.Floor(x), (int)Math.Floor(at.Y), (int)Math.Floor(z));
        return Palette.Chip(material, x, z, at.Y, material == CellMaterial.Ore ? Source.OreKindAt(cell) : DepositKind.Iron);
    }

    /// <summary>The colour the ground is drawn at a point of its surface (frame coordinates), what lies there being of this material: the undug land's own, or a cut's.</summary>
    public Color GroundColor(CellMaterial material, Vector3 at)
    {
        double x = Mathx.WrapX(at.X, Width), z = Mathx.Wrap(at.Z, Height);
        int cx = (int)Math.Floor(x / ChunkStore.Size), cz = (int)Math.Floor(z / ChunkStore.Size);
        if (material is CellMaterial.Soil or CellMaterial.Rock && VoxelMeshing.Undug(Source, Palette, Source.ColumnAt(cx, cz), (float)(x - cx * ChunkStore.Size), (float)(z - cz * ChunkStore.Size), x, z, at.Y, out Color drawn, out _)) return drawn;
        return Palette.Vertex(material, x, z, at.Y, out _, material == CellMaterial.Ore ? Source.OreKindAt(new TerrainDigging.Terrain.Int3((int)Math.Floor(x), (int)Math.Floor(at.Y), (int)Math.Floor(z))) : DepositKind.Iron);
    }

    /// <summary>Grit off the land at a point: its rock, half clear.</summary>
    public Color Grit(Vector3 at)
    {
        Color c = ChipColor(CellMaterial.Rock, at);
        return new Color(c.R, c.G, c.B, 0.5f);
    }

    /// <summary>Writes the felled trees atomically (a temporary file renamed over the old one).</summary>
    public void SaveFelled()
    {
        var ids = new List<long>(Felled);
        ids.Sort();
        var text = new System.Text.StringBuilder("galhack.felled 1\n");
        foreach (long id in ids) text.Append(id).Append('\n');
        string tmp = FelledPath + ".tmp";
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FelledPath));
        System.IO.File.WriteAllText(tmp, text.ToString());
        System.IO.File.Move(tmp, FelledPath, overwrite: true);
    }

    /// <summary>Reads the felled trees back (none if there is no file). False if the file is unreadable: nothing changes.</summary>
    public bool LoadFelled()
    {
        if (!System.IO.File.Exists(FelledPath))
        {
            Felled.Clear();
            return true;
        }
        string[] lines = System.IO.File.ReadAllLines(FelledPath);
        if (lines.Length == 0 || lines[0] != "galhack.felled 1") return false;
        var ids = new HashSet<long>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            if (!long.TryParse(lines[i], out long id)) return false;
            ids.Add(id);
        }
        Felled.Clear();
        Felled.UnionWith(ids);
        return true;
    }

    PlanetWorld(PlanetSpec spec, WorldProfile profile, WorldMap map, LandingSite landing, IReadOnlyList<PoiSite> pois, object around, PlanetTerrainSource laid, PlanetTerrainSource source, double ms, PoiGenerator.Gen.WorldReading reading,
        IReadOnlyList<PoiGenerator.Gen.Strike> blasts)
    {
        Spec = spec;
        Profile = profile;
        Reading = reading ?? PoiGenerator.Gen.WorldReading.Neutral;
        _around = around;
        Map = map;
        Landing = landing;
        Pois = pois;
        Blasts = blasts ?? Array.Empty<PoiGenerator.Gen.Strike>();
        Source = source;
        Laid = laid;
        Terrain = new GalHack.Terrain.Ground(source);
        // Its sky from its record: its star's light through its air, black space where it has none.
        Sky = SkySystem.For(spec);
        // What grows here: the type's, as its layers have shaped it (overgrown, dead, swollen, fungal, burned, sparse, stranger).
        var r = Reading;
        Flora = PlanetFlora.For(map, Sky, mood: new GalHack.Plants.FloraMood(r.Overgrown, r.Dead, r.Swollen, r.Fungal, r.Burnt, r.Sparse), lean: r.Alien);
        Palette = new GroundPalette(source.Sampler, Sky.Palette, Flora);
        // Every blast's dead zone shows in the ground's colour, fading back to the land's own, and nothing grows
        // in it (the scatter and the cover read the same zones); its crater shows on the map as in the ground.
        // An old shell hole's dead ground has all grown back: only its bowl is left.
        foreach (PoiGenerator.Gen.Strike b in Blasts)
        {
            if (b.Faded > 0f) Palette.DeadZones.Add((b.X, b.Z, b.Dead, b.Faded));
            if (b.Bowl) Palette.Craters.Add((b.X, b.Z, b.Crater, b.Depth, b.Rim, b.Burnt));
        }
        Palette.IndexBlasts();
        // The land comes back through the ruins as the planet's own flora, and their rubble is its rock.
        // As each place is built: its rubble the land's rock, its weeds the land's, and the trees through it (RuinGrowth).
        Palette.Planted = new System.Collections.Concurrent.ConcurrentDictionary<long, PlantedFlora>();
        foreach (PoiSite p in pois)
        {
            PoiSite site = p;
            site.Fit.Add(inst =>
            {
                RuinGrowth.Plant(site, inst, source, Palette, map.WidthMeters, map.HeightMeters);
                PoiGenerator.Gen.Growth.Earthen(inst, RubbleRock, Weed);
            });
        }
        Look = WorldLook.For(map, Sky);
        BuildMs = ms;
    }

    /// <summary>
    /// Generates the planet, finds where to land, places and seats its POIs. Runs on a worker. Everything about this one world
    /// (its place in its system and what its set requires, what was forced onto its roll, its load's counts) comes from
    /// <paramref name="context"/>, its own; none given: a lone world, nothing forced.
    /// </summary>
    /// <param name="catalog">its places' catalogue, which every game world is built with (T2.6: one build for every world); null only for a
    /// tool's or a test's bare ground (no roll, no places)</param>
    public static PlanetWorld Build(PlanetSpec spec, PoiCatalog catalog, BuildContext context = null)
    {
        context ??= new BuildContext();
        context.Phase = "terrain";
        var watch = Stopwatch.StartNew();
        BuildTimes times = context.Times;
        WorldProfile profile = ProfileOf(spec, context);
        // Where its star lies in the galaxy is part of what the world rolls from; a lone world's zone is rolled by the odds.
        float depth = context.Share?.Depth ?? -1f, rollDepth = depth;
        // Every world's one roll, lived on or not: its places, flora, creatures, sky and sound all read it, and its ground its fall's
        // change of climate.
        PoiGenerator.Gen.WorldRoll roll = catalog == null ? null : times.Time("places: roll", () => PoiSiting.LayersOf(catalog.Library, spec, profile, context, rollDepth));
        profile = profile.With(roll);
        WorldMap map = PlanetGenerator.Generate(spec, times: times, shift: PoiSiting.ShiftOf(roll, spec));
        LandingSite landing = times.Time("terrain: landing", () => Planets.Gen.Landing.Find(map, map.WidthMeters * 0.5, map.HeightMeters * 0.5));
        var bare = times.Time("terrain: bare ground", () => new PlanetTerrainSource(map, bare: true));
        context.Phase = "places";
        // What the world round the places reads of the bare land alone, read meanwhile on the cores the places leave idle.
        object ahead = null;
        ReadAhead(map, bare, profile, ref ahead);
        List<PoiSite> pois = catalog == null ? new List<PoiSite>() : PoiSiting.Place(catalog, map, bare, landing, context, profile, roll);
        // From here until the game first plays there, a place laid out or built because something read it unasked counts on this world's load.
        foreach (PoiSite p in pois) p.Load = context.Load;
        var stamps = new List<TerrainStamp>();
        var anchors = new List<TerrainDigging.Terrain.PoiSite>();
        var seated = new List<PoiSite>(pois);
        foreach (PoiSite p in pois)
        {
            stamps.AddRange(p.Stamps);   // the pad, then whatever grounds it (bowl, terraces, approach cut, tilt, furrow)
            anchors.Add(new TerrainDigging.Terrain.PoiSite(p.Name, p.Footprint));
        }
        // The world round the places: planned on the bare land, its stamps laid after the places' own,
        // then finished on the final ground (see PlanetWorld.Infra.cs; nothing when that isn't compiled in).
        // A war's strikes are planned there too, on its targets, with the craters they punched.
        object around = null;
        List<PoiGenerator.Gen.Strike> blasts = PoiSiting.SiteBlasts(pois);
        context.Phase = "infrastructure";
        PlanAround(spec, catalog, map, bare, pois, profile, landing, stamps, roll, blasts, context, ahead, ref around);
        // A ground burst in a town's middle took the places in its bowl: nothing holds the ground for them now.
        if (pois.Count != seated.Count || !seated.TrueForAll(pois.Contains))
        {
            var standing = new HashSet<PoiSite>(pois);
            var kept = new List<TerrainDigging.Terrain.PoiSite>();
            for (int i = 0; i < anchors.Count; i++) if (standing.Contains(seated[i])) kept.Add(anchors[i]);
            anchors = kept;
        }
        // Every place inside a blast's reach takes it, the city's buildings with the rest.
        context.Phase = "finishing";
        times.Time("finishing: blasts", () => PoiSiting.Blast(pois, blasts, map.WidthMeters, map.HeightMeters));
        var source = times.Time("finishing: ground", () => new PlanetTerrainSource(map, stamps, anchors));
        FinishAround(spec, source, pois, around, times);
        // Last of all, what brings its own ground (siting buried: the sleepers' bunker): sited on that finished ground, off everything laid
        // on the world, and its block laid over it.
        PlanetTerrainSource laid = source;
        for (int n = 0; catalog != null && n < context.Set.Places.Length; n++)
        {
            PlanetTerrainSource ground = source;
            bool Stands(double x, double z, float radius)
            {
                bool stands = false;
                StandsAround(map, ground, around, x, z, radius, ref stands);
                return stands;
            }
            if (PoiSiting.PlaceBuried(catalog, map, ground, landing, context, n, pois, Stands) is not { } last) continue;
            last.Load = context.Load;
            pois.Add(last);
            // (Lists of their own: the ground it was sited on keeps what it was made from.)
            stamps = new List<TerrainStamp>(stamps);
            stamps.AddRange(last.Stamps);
            anchors = new List<TerrainDigging.Terrain.PoiSite>(anchors) { new(last.Name, last.Footprint) };
            source = times.Time("finishing: its ground", () => new PlanetTerrainSource(map, stamps, anchors) { Grounds = ground.Grounds });
        }
        // What stands off a place's footprint goes by the real ground, now that it's known.
        foreach (PoiSite p in pois)
        {
            PoiSite site = p;
            site.Fit.Add(inst => PoiGenerator.Gen.StateTransforms.Settle(inst, (x, z) => source.SurfaceHeight(Mathx.WrapX(site.Origin.X + x + 0.5, source.Width), Mathx.Wrap(site.Origin.Z + z + 0.5, source.Height)) - site.Origin.Y, 3));
        }
        var world = times.Time("finishing: world", () => new PlanetWorld(spec, profile, map, landing, pois, around, laid, source, watch.Elapsed.TotalMilliseconds, PoiGenerator.Gen.WorldReading.Of(roll), blasts) { Depth = depth, Layers = roll, Library = catalog?.Library, Context = context });
        // Its clock is its system's, whichever world of it this is.
        if (context.Share != null) world.Sky = world.Sky with { DayMinutes = context.Share.System.DayMinutes };
        context.Phase = "built";
        return world;
    }

    /// <param name="blasts">the world's blasts so far (its blast sites'); a war's strikes are added to it</param>
    static partial void PlanAround(PlanetSpec spec, PoiCatalog catalog, WorldMap map, PlanetTerrainSource bare, List<PoiSite> pois, WorldProfile profile, LandingSite landing, List<TerrainStamp> stamps,
        PoiGenerator.Gen.WorldRoll roll, List<PoiGenerator.Gen.Strike> blasts, BuildContext context, object ahead, ref object around);
    /// <summary>Starts reading what the world round the places reads of the bare land (<paramref name="ahead"/>, given to <see cref="PlanAround"/>).</summary>
    static partial void ReadAhead(WorldMap map, PlanetTerrainSource bare, WorldProfile profile, ref object ahead);
    static partial void FinishAround(PlanetSpec spec, PlanetTerrainSource source, List<PoiSite> pois, object around, BuildTimes times);
    /// <summary>Whether anything laid on a world being built stands within a distance of a point: its finished ground's stamps, and what stands on it round the places.</summary>
    static partial void StandsAround(WorldMap map, PlanetTerrainSource ground, object around, double x, double z, float radius, ref bool stands);

    /// <summary>A world's profile as it is built: its roll, as its set and what a new game forced have it.</summary>
    public static WorldProfile ProfileOf(PlanetSpec spec, BuildContext context) =>
        context.Force.Apply(ProfileFor(spec, context.Force));

    public static WorldProfile ProfileFor(PlanetSpec spec, PoiGenerator.Gen.WorldForce force = null) =>
        WorldProfile.Roll(Hash.Of(spec.Seed, 0x50F1), spec.Archetype.ToString(), force?.Population, force?.PopulationNow);

    /// <summary>
    /// The folder planets' saves go in. Tests give each run a folder of its own: user:// is shared
    /// by every checkout of the repo on a machine (they share .tools, where it lives), so two test
    /// runs at once would otherwise load and delete each other's saves.
    /// </summary>
    public static string SaveDirectory = "user://planets";

    /// <summary>Where saves for this planet's edits live: one file per terrain generator id.</summary>
    public string SavePath
    {
        get
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in Source.GeneratorId) h = (h ^ c) * 1099511628211UL;
            return ProjectSettings.GlobalizePath($"{SaveDirectory}/{Spec.Archetype}-{Spec.Seed}-{h:x16}.ghs");
        }
    }

    /// <summary>A canonical position (x, z in [0, size)) moved by whole planets to the copy nearest a frame position.</summary>
    public Vector3 NearestCopy(Vector3 canonical, Vector3 near) => new(
        (float)TileGrid.NearestCopy(canonical.X, 0, near.X, Width),
        canonical.Y,
        (float)TileGrid.NearestCopy(canonical.Z, 0, near.Z, Height));

    /// <summary>A frame position wrapped onto the planet.</summary>
    public Vector3 Canonical(Vector3 p) => new((float)Mathx.WrapX(p.X, Width), p.Y, (float)Mathx.Wrap(p.Z, Height));

    /// <summary>
    /// The water surface over a point's column (the sea, a river), or null on dry ground. Water is
    /// a volume: anything under that surface is in it. A lava world's seas are lava, not water, and
    /// aren't entered.
    /// </summary>
    public float? WaterSurfaceAt(Vector3 p) =>
        !Look.Lava && Source.WaterSurfaceAt(Mathx.WrapX(p.X, Width), Mathx.Wrap(p.Z, Height), out float surface) ? surface : null;

    /// <summary>What a wetland's still water shows on this world: its mud, and the skin its own green grows over it.</summary>
    public void StillWater(ShaderMaterial water)
    {
        water.SetShaderParameter(Fx.Names.Of("mire"), new Color(Palette.Mire.R, Palette.Mire.G, Palette.Mire.B));
        if (Flora?.Book.Verdure is { } v) water.SetShaderParameter(Fx.Names.Of("skin"), new Color(v.R, v.G * 0.95f, v.B * 0.7f));
    }

    /// <summary>
    /// The sea mask for the water shader: the map's sea depth per cell (<see cref="WorldMap.SeaDepth"/>,
    /// negative on land), one texel a cell, so the shader's filtered read is the very bilinear blend the
    /// terrain and the physics take of the same cells. The sea is drawn where it is over
    /// <see cref="WorldMap.SeaFrom"/>, out in under the shore so the ground makes its edge; past that the
    /// ground is raised just clear of it, so no edge of it hangs over a dip. Half floats, never bytes. Green: how much of the
    /// ground there and in the cells round it is wetland, which its water's stain runs out into the sea and the lakes by.
    /// </summary>
    public ImageTexture SeaTexture()
    {
        var bytes = new byte[Map.Count * 4];
        for (int k = 0; k < Map.Count; k++)
        {
            float wet = 0f;
            for (int c = 0; c < 9; c++)
                if (Map.Has(Map.Index(k % Map.Width + c % 3 - 1, k / Map.Width + c / 3 - 1), CellFlags.Wetland)) wet += (2 - Math.Abs(c % 3 - 1)) * (2 - Math.Abs(c / 3 - 1)) / 16f;
            BitConverter.TryWriteBytes(new Span<byte>(bytes, k * 4, 2), (Half)Math.Clamp(Map.SeaDepth[k], -60000f, 60000f));
            BitConverter.TryWriteBytes(new Span<byte>(bytes, k * 4 + 2, 2), (Half)wet);
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(Map.Width, Map.Height, false, Image.Format.Rgh, bytes));
    }

    /// <summary>What the water shader reads at a point: the sea mask's texels blended as its linear filter blends them (tests).</summary>
    public static float SeaMaskAt(Image mask, double x, double z, double planetWidth, double planetHeight)
    {
        int w = mask.GetWidth(), h = mask.GetHeight();
        double gx = x / planetWidth * w - 0.5, gz = z / planetHeight * h - 0.5;
        int i0 = (int)Math.Floor(gx), j0 = (int)Math.Floor(gz);
        float tx = (float)(gx - i0), tz = (float)(gz - j0);
        float At(int i, int j) => mask.GetPixel(((i % w) + w) % w, ((j % h) + h) % h).R;
        return Mathf.Lerp(Mathf.Lerp(At(i0, j0), At(i0 + 1, j0), tx), Mathf.Lerp(At(i0, j0 + 1), At(i0 + 1, j0 + 1), tx), tz);
    }
}

/// <summary>
/// How a world's ground and liquids look, beyond the palette: where snow lies, what dust looks
/// like, what glows, and what fills its seas.
/// </summary>
public sealed record WorldLook
{
    public float SnowAltitude { get; init; } = 100000f;
    public float BaseSnow { get; init; }
    public Color Dust { get; init; }
    public Color Glow { get; init; } = new("ff5212");
    public Color Shallow { get; init; }
    public Color Deep { get; init; }
    public bool Lava { get; init; }
    public float LiquidGlow { get; init; }
    /// <summary>What the life in a glowing sea shines with (<see cref="WorldPalette.Shine"/>).</summary>
    public Color Shine { get; init; }

    public static WorldLook For(WorldMap map, SkySystem sky)
    {
        ArchetypeDef def = map.Def;
        WorldLook look = (def.Archetype, def.Variant) switch
        {
            (Archetype.Temperate, 0) => new() { SnowAltitude = 380f },
            (Archetype.Temperate, _) => new() { SnowAltitude = 500f },
            (Archetype.Arid, _) => new() { SnowAltitude = 640f },
            (Archetype.Ice, 0) => new() { BaseSnow = 0.55f, SnowAltitude = 60f },
            (Archetype.Ice, _) => new() { BaseSnow = 0.35f, SnowAltitude = 150f, Glow = new("40fff0") },
            (Archetype.Lava, _) => new(),
            (Archetype.Alien, 0) => new() { SnowAltitude = 500f, Glow = new("c070ff") },
            (Archetype.Barren, _) => new(), // no snow and no water: its dust is regolith (the palette's hand table, WorldPalette.Hand)
            _ => new() { SnowAltitude = 500f, Glow = new("30ffc0") },
        };
        // Its seas are its record's liquid: lava is its own fire; every other kind's are the palette's, glowing where alien life is in them (Liquids).
        WorldPalette p = sky.Palette;
        look = look with { Dust = C(p.Dust) };
        float glow = Liquids.GlowOf(map.Spec);
        return map.Spec.Sea.Liquid == Liquid.Lava
            ? look with { Shallow = new("8a1a0a"), Deep = new("ff6a18"), Lava = true, LiquidGlow = glow }
            : look with { Shallow = C(p.Shallow), Deep = C(p.Deep), LiquidGlow = glow, Shine = C(p.Shine) };
    }

    static Color C(Rgb c) => new(c.R, c.G, c.B);
}
