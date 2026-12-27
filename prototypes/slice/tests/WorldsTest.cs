using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.View;
using Godot;
using PlanetSurface;
using Slice.Game;
using Slice.Orbit;
using Slice.Places;
using Slice.Worlds;
using Slice.Surface;
using Slice.Tools;
using Slice.Ui;
using Slice.Vessels;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Each world in play is its own Godot world (root-fix task T2.2, slice 1). On a fresh world: the start surface, its orbit and
/// its moon each have a World3D of their own, and the view draws the sleeper's; every world takes the sky's light, an inventory
/// icon and the paperdoll never (T1.14); nothing physical sits outside a world. Worlds run and park by their interest points
/// (T2.4): a second sleeper on another world keeps it running, so two running worlds never touch, nor see each other's bodies
/// by a ray, with bodies staged at the same coordinates in each, and the world they leave parks the same tick; parking a world
/// (its sleepers not connected) pauses its space and nothing in it moves or ticks, while every body keeps its layers, masks,
/// disable mode and space, and waking it resumes exactly, a rigid body in a cabin included, and cabins three deep step with the
/// sleeper's world; through a climb (the start world ticking on under the second sleeper), a descent stopped in its last 80 m,
/// a climb back out and a whole descent, what the seam draws of the other world is handed back each time; and twenty worlds let
/// go of under load are each freed only once their worker jobs are over. Then parking and waking timed. --minspec=1, windowed,
/// holds the timing to today's worst frames.
///
/// Run: .\tools\test.ps1 -Scene res://tests/WorldsTest.tscn  (timing: godot-q.ps1 -Console -After --minspec=1 --fixed-fps 60 --path prototypes/slice res://tests/WorldsTest.tscn)
/// </summary>
public partial class WorldsTest : Node
{
    const int WatchdogMinutes = 20;
    /// <summary>The layer the staged bodies are on, and all they touch or a ray here sees: nothing in the game uses it.</summary>
    const uint Staged = 1u << 29;

    Game.Game _game;
    Driver _drive;
    FrameWindow _frames;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    bool Windowed => DisplayServer.GetName() != "headless";
    Spaceflight Flight => _game.Spaceflight;
    WorldManager Worlds => _game.Worlds;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        if (Windowed) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
        ProcessPriority = 2_000_000; // after the probe's last edge: the frame's callbacks are in
        _run = Scenario().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        _frames?.Frame();
        if (_args.ContainsKey("minspec") && Engine.GetProcessFrames() % 30 == 0) MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        if (WorldChoice.Tested.WithMoon().FirstOrDefault() is not { } world) yield break; // (no moon in the start world's orbit world: the set-up miss, failed by name)
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "worlds-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World} ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        TreePausedOnlyToQuit();
        OneTileBookkeeping();
        for (int i = 0; i < 60 * 120 && !Flight.LoadOrbit(); i++) yield return 0;
        SurfaceZone surface = _game.Surface, moon = Flight.MoonSurface;
        OrbitZone orbit = _game.Orbit;
        orbit.Camera = _game.Camera; // as an arrival would have it (its weather's lightning reads its eye)
        if (!Check(orbit.Ready && moon != null, $"the orbit is made ({orbit.Ready}) with the start world's moon ({moon?.Name})")) yield break;
        if (!moon.Making) moon.Make();
        for (int i = 0; i < 60 * 180 && !moon.TryArrive(); i++) yield return 0;
        if (!Check(moon.Arrived, $"the moon's surface arrived ({moon.ArriveSteps})")) yield break;
        moon.Camera = _game.Camera;
        // A second sleeper beside the local one: the point (ARCHITECTURE.md 2) that keeps another world running where a check needs it.
        _secondFeet = _game.Survivor.WorldFeet + new Vector3(6f, 0f, 0f);
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), _secondFeet, s => _second = s)) yield return x;

        string only = _args.GetValueOrDefault("only");
        bool costOnly = only == "cost"; // --only=cost: the timing alone
        if (only == "two") // --only=two: two points far apart on one world, and the walk's frames (min-spec timing)
        {
            _frames = new FrameWindow(this);
            if (_args.ContainsKey("storm")) // --storm=1: the walk under a lightning storm (frame times in a storm)
            {
                surface.Weather.Sim.Snap(Weather.Model.WeatherKind.Thunderstorm);
                GD.Print($"  (setup: a lightning storm forced on {surface.Name} for the walk, as the debug key forces one)");
            }
            foreach (int x in FarApart(surface, timed: true)) yield return x;
            yield break;
        }
        if (!costOnly)
        {
            NothingPhysicalOutsideAWorld();
            WorldsOfTheirOwn(surface, orbit, moon);
            SkyLitByWorld(surface, orbit, moon);
            LightsByWorld(surface, moon);
            OwnRolls(surface, moon);
            PeopleByOwnWorld(surface, moon);
            foreach (int x in TwoWorlds(surface, orbit)) yield return x;
            foreach (int x in TwoWorlds(surface, moon)) yield return x;
            foreach (int x in DrawnBeside(surface, moon)) yield return x;
            PathsApart(surface, moon);
            EdgeHolds(orbit);
            foreach (int x in Parking(surface)) yield return x;
            foreach (int x in FarApart(surface, timed: false)) yield return x;
        }
        _frames = new FrameWindow(this);
        foreach (int x in Cost(surface, orbit)) yield return x;
        if (costOnly) yield break;
        foreach (int x in Seam(surface)) yield return x;
        foreach (int x in Changes()) yield return x;
    }

    Slice.Player.Sleeper _second;
    Vector3 _secondFeet;

    /// <summary>The second sleeper set in a world (on its ground, or in an orbit's space): a point on it from the next tick.</summary>
    Vector3 Occupy(SurfaceZone z, Vector3 at) => _drive.Harness.MoveSleeper(_second, z, at);

    /// <summary>Every sleeper connected or not, and the points settled at once: the worlds they are on run or park by them.</summary>
    void Connect(bool on)
    {
        foreach (Slice.Player.Sleeper s in _game.Sleepers) s.Connected = on;
        Worlds.Settle();
    }

    // ---- What a world is -----------------------------------------------------------------------

    /// <summary>The scene tree is held only to quit (Shutdown, which stops what a parked world would run then): a grep of every script.</summary>
    void TreePausedOnlyToQuit()
    {
        string repo = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var assign = new Regex(@"(?<who>[\w\.\(\)\?]*)\s*\.\s*(Paused\s*=(?!=)\s*(?<to>[^;]+)|SetPause\s*\((?<to>[^\)]*)\))");
        var held = new List<string>();
        int files = 0;
        foreach (string root in new[] { "prototypes", "shared" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(repo, root), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains(".godot")) continue;
                files++;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                    foreach (Match m in assign.Matches(lines[i]))
                    {
                        string who = m.Groups["who"].Value;
                        if (!who.Contains("tree", StringComparison.OrdinalIgnoreCase)) continue; // a sky's own pause, not the scene tree's
                        if (m.Groups["to"].Value.Trim() == "false") continue; // let go, never held
                        held.Add($"{Path.GetRelativePath(repo, file)}:{i + 1}");
                    }
            }
        Check(files > 100 && held.Count > 0 && held.All(h => h.Replace('\\', '/').StartsWith("shared/Bestiary/View/Shutdown.cs:")),
            $"the scene tree is held only by Shutdown, to quit ({string.Join(", ", held)}; {files} scripts read)");
    }

    /// <summary>
    /// The three layers that stream the map by tile, the ground's far chunks, the roads' tiles and the places' city tiles, keep their tiles
    /// by one bookkeeping type (code-audit #13), and what reads far chunks beside the streamer (the slice's flora solids) reads the
    /// streamer's: each reads <c>TileGrid</c> (or <c>FarTiles</c>), and none keeps a copy of its arithmetic (its own tile side, a wrap by
    /// hand, a tile's distance or copy worked out alone). A grep of their scripts.
    /// </summary>
    void OneTileBookkeeping()
    {
        string root = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..")), surface = Path.Combine(root, "planet-surface", "src");
        var own = new Regex(@"TileDistance|\(\s*\(?[\w.]+(?:\s*[+-]\s*[\w.]+)*\s*\)?\s*%\s*([\w.]+)\s*\)?\s*\+\s*\1\s*\)\s*%\s*\1|NearestCopy\([^;]*FarBuilder\.Size|WrapDelta\([^;]*TileSize|TileSize\s*=\s*\d");
        var layers = new[]
        {
            ("the ground's far chunks", Path.Combine(surface, "Terrain"), "TerrainStreamer"), ("the roads' tiles", Path.Combine(surface, "Infra"), "InfraLayer"),
            ("the places' city tiles", Path.Combine(surface, "Poi"), "PoiLayer"), ("the flora solids' far chunks", Path.Combine(root, "slice", "src", "Surface"), "ScatterSolids"),
        };
        var reading = new List<string>();
        var copies = new List<string>();
        foreach (var (what, folder, prefix) in layers)
        {
            bool reads = false;
            foreach (string file in Directory.EnumerateFiles(folder, prefix + "*.cs"))
            {
                string[] lines = File.ReadAllLines(file);
                reads |= lines.Any(l => l.Contains("TileGrid") || l.Contains("FarTiles"));
                for (int i = 0; i < lines.Length; i++)
                    if (own.IsMatch(lines[i])) copies.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
            if (reads) reading.Add(what);
        }
        Check(reading.Count == layers.Length && copies.Count == 0,
            $"the three streamers share one bookkeeping type, and the flora solids read the streamer's: {string.Join(", ", reading)} read TileGrid ({layers.Length} wanted), copies of its arithmetic: {(copies.Count == 0 ? "none" : string.Join(", ", copies))}");
    }

    /// <summary>Under the game, outside every world: the view only. Nothing that collides, casts a ray, or is moved by a body.</summary>
    void NothingPhysicalOutsideAWorld()
    {
        var moved = new HashSet<Node>();
        foreach (SurfaceZone z in Worlds.AllZones())
            if (z.IsNodeReady())
                foreach (BodyBinding b in z.Host.Bindings) moved.Add(b.Node);
        var outside = new List<string>();
        void Walk(Node n)
        {
            if (n is SubViewport { OwnWorld3D: true }) return; // a world of its own
            if (n is CollisionObject3D or RayCast3D or ShapeCast3D || moved.Contains(n)) outside.Add($"{n.Name} ({n.GetType().Name})");
            foreach (Node k in n.GetChildren()) Walk(k);
        }
        Walk(_game);
        Check(outside.Count == 0, $"nothing physical under the game outside a world: {(outside.Count == 0 ? "none" : $"{outside.Count}, among them " + string.Join(", ", outside.Take(6)))}");
    }

    /// <summary>The start surface, the orbit and the moon each a Godot world of its own; the view draws the sleeper's, from a camera outside them all.</summary>
    void WorldsOfTheirOwn(SurfaceZone surface, OrbitZone orbit, SurfaceZone moon)
    {
        World3D s = surface.GetWorld3D(), o = orbit.GetWorld3D(), m = moon.GetWorld3D();
        Check(s != o && s != m && o != m && s.Space != o.Space && s.Space != m.Space && o.Space != m.Space && s.Scenario != o.Scenario,
            "the start surface, its orbit and the moon each have a World3D of their own: their own physics space and scenario");
        Check(_game.GetViewport().World3D == s && _game.Camera.GetParent() == _game,
            $"the view draws the sleeper's world, the start surface's, from a camera outside every world (under {_game.Camera.GetParent()?.Name})");
        Check(Viewer.Of(surface.Sky) == _game.Camera && Viewer.Of(orbit.Space) == null && Viewer.Of(moon.Sky) == null && Viewer.Of(_game.Figure) == _game.Camera,
            "the view's camera is for the drawn world's nodes and the view's own; a node of a world not drawn has none (no viewer)");
    }

    // ---- The sky's light -----------------------------------------------------------------------

    /// <summary>
    /// Every world takes the sky's light (T1.14): the start surface's, its orbit's, the moon's and the bunker's cabin's lights are
    /// all filed by <see cref="SkyLit"/> and their meshes draw the sky field, a lamp and a plain block staged in each (a cabin
    /// holds none of its own); an inventory icon and the paperdoll, offscreen views of their own, are left alone, the same lamp
    /// and block staged in the icon too. Who decides is what a node belongs to, never the kind of viewport it sits in.
    /// </summary>
    void SkyLitByWorld(SurfaceZone surface, OrbitZone orbit, SurfaceZone moon)
    {
        var studio = new PictureStudio();
        ItemDef ore = _game.Zone.Data.Items.Items.FirstOrDefault(i => i.Category == ItemCategory.Raw && studio.SourceOf(i) == PictureStudio.Source.StandIn);
        CabinWorld cabin = _game.Bunker?.Ruin?.Cabin;
        SubViewport icon = ore == null ? null : studio.Render(ore);
        if (icon != null) _game.AddChild(icon);
        if (!Check(cabin != null && icon != null, $"a cabin to light, the bunker's ({cabin?.Name ?? "none"}), and an inventory icon to leave alone ({ore?.Id ?? "no ore drawn by its stand-in"})"))
        {
            icon?.Free();
            return;
        }
        var worlds = new (string Name, Node Holder)[] { ("surface", OwnWorld.Of(surface)), ("orbit", OwnWorld.Of(orbit)), ("moon", OwnWorld.Of(moon)), ("cabin", cabin) };
        var staged = new List<Node>();
        foreach (Node into in worlds.Select(w => w.Holder).Append(icon))
            foreach (Node n in new Node[] { new OmniLight3D { Name = "StagedLamp", Visible = false }, new MeshInstance3D { Name = "StagedBlock", Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D(), Visible = false } })
            {
                into.AddChild(n);
                staged.Add(n);
            }
        // Taken: every light among SkyLit's and no mesh drawing a plain material. Left alone: no light among them, and plain ones still plain.
        var bad = new List<string>();
        string Seen(string name, Node holder, bool taken)
        {
            List<Node> drawn = Drawn(holder).ToList();
            int lights = drawn.Count(n => n is Light3D), meshes = drawn.Count - lights;
            int lit = drawn.Count(n => n is Light3D l && SkyLit.Taken(l)), field = drawn.Count(n => n is GeometryInstance3D g && !MaterialsOf(g).Any(Plain));
            var missed = drawn.Where(n => n is Light3D l ? !SkyLit.Taken(l) : MaterialsOf((GeometryInstance3D)n).Any(Plain)).Take(3).Select(n => $"{n.GetParent().Name}/{n.Name}");
            if (taken ? lit < lights || field < meshes : lit > 0 || field == meshes) bad.Add(taken ? $"{name} ({string.Join(", ", missed)})" : name);
            return $"{name} {lit} of {lights} lights, {field} of {meshes} meshes";
        }
        string seen = string.Join("; ", worlds.Select(w => Seen(w.Name, w.Holder, true)));
        string apart = $"{Seen("icon", icon, false)}; {Seen("paperdoll", Paperdoll.Attach(_game), false)}";
        if (SkyLit.Taken(_game.Torch)) bad.Add("the view's head torch (a sleeper's torch is theirs, never a world's)");
        Check(bad.Count == 0,
            $"every world takes the sky's light, each light among SkyLit's and each mesh drawing the field ({seen}), the view's head torch not among a world's; an inventory icon's and the paperdoll's don't ({apart}){(bad.Count == 0 ? "" : "; wrong: " + string.Join(", ", bad))}");
        foreach (Node n in staged) n.Free();
        icon.Free();
    }

    /// <summary>
    /// Each world keeps its own light lookup (T2.4): a lamp lit on the start world at the very coordinates of a dark spot under the
    /// moon's ground leaves the moon's light there as it was, and the moon's lookup walks the moon's lights alone, never the start
    /// world's nor the view's (the moon isn't drawn).
    /// </summary>
    void LightsByWorld(SurfaceZone surface, SurfaceZone moon)
    {
        Vector3 feet = moon.Focus();
        var dark = new Vector3(feet.X, moon.Planet.Terrain.Natural(feet.X, feet.Z) - 20f, feet.Z);
        float before = moon.Light.LightAt(dark);
        var lamp = new OmniLight3D { Name = "StagedLamp", Position = dark, OmniRange = 12f, LightEnergy = 4f };
        OwnWorld.Of(surface).AddChild(lamp);
        float after = moon.Light.LightAt(dark);
        int walked = moon.Light.Walked, own = SkyLit.LightsOf(SkyLit.WorldOf(moon)).Count;
        float there = surface.Light.LightAt(dark);
        lamp.Free();
        Check(Mathf.IsEqualApprox(before, after) && walked == own && there > before + 1f,
            $"each world keeps its own light lookup: a lamp on the start world at the moon's dark spot {dark.Round()} leaves the moon's light there {before:F3} -> {after:F3}, " +
            $"its lookup walking {walked} lights, the moon's own {own}; on the start world the lamp lights it ({there:F3})");
    }

    /// <summary>
    /// Each world's flora and fauna come from its own layers (T2.4): the start world and the moon each read their own summed flora
    /// and creature bias, and the two, rolled apart, read different values (another star's world in FoldTest).
    /// </summary>
    void OwnRolls(SurfaceZone surface, SurfaceZone moon)
    {
        string a = RollRead(surface, out bool ownA, out string keyA), b = RollRead(moon, out bool ownB, out string keyB);
        Check(ownA && ownB && keyA != keyB, $"each world reads its own roll, and two rolled apart read apart: {a}; {b}");
    }

    /// <summary>
    /// Two loaded worlds' people fade in and arrive by their own world's settings (T2.4): a person dressed by the start world and one
    /// by the moon, each coming into view, are each counted by their own world alone, and fade through their own world's fade.
    /// </summary>
    void PeopleByOwnWorld(SurfaceZone surface, SurfaceZone moon)
    {
        WildlifePatch a = surface.Wildlife, b = moon.Wildlife;
        global::Wildlife.PersonView here = a.Dressed(new global::Wildlife.PersonView()), there = b.Dressed(new global::Wildlife.PersonView());
        int a0 = a.PeopleCameIn, b0 = b.PeopleCameIn;
        here.Fade(20f, 0.1f);
        there.Fade(20f, 0.1f);
        int da = a.PeopleCameIn - a0, db = b.PeopleCameIn - b0;
        bool fades = here.Fader == a.View.Fader && there.Fader == b.View.Fader;
        here.Free();
        there.Free();
        Check(da == 1 && db == 1 && fades,
            $"two loaded worlds' people arrive and fade by their own world's settings: the start world's person counted {da} on it, the moon's {db} on the moon; each through its own world's fade {fades}");
    }

    /// <summary>
    /// A world's roll as its plants and creatures read it: its layers rolled, its reading theirs, its flora's mood and its wildlife's
    /// conditions both from that reading. <paramref name="key"/> is the reading's values, to tell two worlds' apart.
    /// </summary>
    internal static string RollRead(SurfaceZone z, out bool own, out string key)
    {
        PlanetSurface.World.PlanetWorld p = z.Planet;
        PoiGenerator.Gen.WorldReading r = p.Reading, rolled = p.Layers == null ? null : PoiGenerator.Gen.WorldReading.Of(p.Layers);
        static string Key(PoiGenerator.Gen.WorldReading r) =>
            $"alien {r.Alien:F2}, overgrown {r.Overgrown:F2}, dead {r.Dead:F2}, swollen {r.Swollen:F2}, fungal {r.Fungal:F2}, burnt {r.Burnt:F2}, sparse {r.Sparse:F2}, " +
            $"stock {r.Stock:F2}, working {r.Working:F2}, ferals {r.Ferals:F2}, predators {r.Predators:F2}, density {r.Density:F2}, hollow {r.HollowWorld}";
        key = Key(r);
        GalHack.Plants.FloraMood mood = p.Flora.Book.Climate.Mood ?? GalHack.Plants.FloraMood.None;
        bool flora = mood == new GalHack.Plants.FloraMood(r.Overgrown, r.Dead, r.Swollen, r.Fungal, r.Burnt, r.Sparse);
        var w = z.Wildlife?.Life?.World;
        bool fauna = w != null && w.Stock == r.Stock && w.Working == r.Working && w.Ferals == r.Ferals && w.Predators == r.Predators && w.Density == r.Density && w.Bloom == r.HollowWorld;
        own = rolled != null && Key(rolled) == key && flora && fauna;
        return $"{z.Name} ({z.Spec.Archetype} {z.Spec.Seed:x}): layers {(p.Layers == null ? "none" : "rolled")}{(rolled != null && Key(rolled) != key ? " but read otherwise" : "")}, " +
               $"reading [{key}], its flora's mood {(flora ? "from it" : "not from it")}, its wildlife's conditions {(w == null ? "not rolled" : fauna ? "from it" : "not from it")}";
    }

    /// <summary>
    /// The lights (but suns) and meshes a viewport draws: a world's own and its cabins', never an offscreen view's held in it.
    /// </summary>
    static IEnumerable<Node> Drawn(Node n, bool top = true)
    {
        if (!top && n is Viewport and not OwnWorld) yield break;
        if (n is Light3D and not DirectionalLight3D || n is GeometryInstance3D) yield return n;
        foreach (Node k in n.GetChildren())
            foreach (Node d in Drawn(k, false)) yield return d;
    }

    /// <summary>The materials a mesh draws with.</summary>
    static IEnumerable<Material> MaterialsOf(GeometryInstance3D g)
    {
        Mesh mesh = g is MeshInstance3D m ? m.Mesh : (g as MultiMeshInstance3D)?.Multimesh?.Mesh;
        if (g.MaterialOverride != null) yield return g.MaterialOverride;
        else if (mesh != null)
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                yield return (g as MeshInstance3D)?.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i);
    }

    /// <summary>A plain lit StandardMaterial3D as it was made: what <see cref="SkyLit"/> swaps for one drawing the field.</summary>
    static bool Plain(Material m) => m is BaseMaterial3D
    {
        ShadingMode: BaseMaterial3D.ShadingModeEnum.PerPixel, BillboardMode: BaseMaterial3D.BillboardModeEnum.Disabled, EmissionEnabled: false, NormalEnabled: false,
        NoDepthTest: false, DistanceFadeMode: BaseMaterial3D.DistanceFadeModeEnum.Disabled, Transparency: BaseMaterial3D.TransparencyEnum.Disabled,
    };

    // ---- Two worlds running at once ------------------------------------------------------------

    /// <summary>
    /// Bodies at the same coordinates in two running worlds: a slab in the first with a box resting on it, and a box at the
    /// very place of that one in the second, falling. Neither world's bodies touch the other's, and no ray cast in one meets them.
    /// </summary>
    IEnumerable<int> TwoWorlds(SurfaceZone a, SurfaceZone b)
    {
        string pair = $"{a.Name} and {b.Name}";
        Vector3 p = _game.Survivor.WorldFeet + Vector3.Up * 400f;
        Occupy(b, p + new Vector3(60f, 0f, 0f)); // both running: the second sleeper on b
        for (int i = 0; i < 10; i++) yield return 0;
        GD.Print($"  staged in {pair}: P = 400 m over the sleeper's feet, {p:F1}; the slab in {a.Name} with its top 0.25 m over P, a box in each at P + 1.5 m up");
        var slab = (StaticBody3D)Box(a, p, new Vector3(4f, 0.5f, 4f), null);
        var resting = (RigidBody3D)Box(a, p + Vector3.Up * 1.5f, Vector3.One, Vector3.Zero);
        var falling = (RigidBody3D)Box(b, p + Vector3.Up * 1.5f, Vector3.One, Vector3.Zero);
        var touchedA = new HashSet<string>();
        var touchedB = new HashSet<string>();
        for (int i = 0; i < 90; i++)
        {
            yield return 0;
            foreach (Node3D n in resting.GetCollidingBodies()) touchedA.Add(n.Name);
            foreach (Node3D n in falling.GetCollidingBodies()) touchedB.Add(n.Name);
        }
        Check(touchedA.SetEquals(new[] { slab.Name.ToString() }) && MathF.Abs(resting.GlobalPosition.Y - (p.Y + 0.75f)) < 0.1f,
            $"{pair}: the box in {a.Name} came to rest on its slab, touching only it ({string.Join(", ", touchedA)}; {resting.GlobalPosition.Y - p.Y:F2} m over P)");
        Check(touchedB.Count == 0 && falling.GlobalPosition.Y < p.Y - 3f,
            $"{pair}: the box at the same place in {b.Name} touched nothing and fell on through P ({string.Join(", ", touchedB)}; {falling.GlobalPosition.Y - p.Y:F1} m from P)");
        // Rays through P from over it, each world's own box left out: one world's sees its slab, the other's sees nothing.
        Godot.Collections.Dictionary Ray(SurfaceZone z, CollisionObject3D own) =>
            z.GetWorld3D().DirectSpaceState.IntersectRay(new PhysicsRayQueryParameters3D { From = p + Vector3.Up * 5f, To = p + Vector3.Down * 5f, CollisionMask = Staged, Exclude = new Godot.Collections.Array<Rid> { own.GetRid() } });
        var inA = Ray(a, resting);
        var inB = Ray(b, falling);
        Check(inA.Count > 0 && (GodotObject)inA["collider"] == slab && inB.Count == 0,
            $"{pair}: a ray down through P meets the slab in {a.Name}'s world and nothing in {b.Name}'s ({(inB.Count > 0 ? ((Node)inB["collider"]).Name : "nothing")})");
        foreach (Node n in new Node[] { slab, resting, falling }) n.QueueFree();
        // Nobody on b any more: it parks the same tick, before anything in it ticks again.
        var ticks = new Ticker { Name = "Ticker" };
        b.AddChild(ticks);
        for (int i = 0; i < 3; i++) yield return 0;
        int was = ticks.Count;
        Occupy(a, _secondFeet);
        int left = ticks.Count;
        for (int i = 0; i < 30; i++) yield return 0;
        Check(was > 0 && Driver.Parked(b) && ticks.Count == left,
            $"{pair}: with nobody on {b.Name} its world parks the same tick: {ticks.Count - left} ticks in 30 frames after the second sleeper left it ({was} while they were on it)");
        ticks.QueueFree();
    }

    /// <summary>A staged box on the staged layer only: still (null velocity), or a rigid body moving at the velocity given.</summary>
    static CollisionObject3D Box(Node into, Vector3 at, Vector3 size, Vector3? velocity, bool weightless = false)
    {
        CollisionObject3D body = velocity is { } v
            ? new RigidBody3D { LinearVelocity = v, GravityScale = weightless ? 0f : 1f, ContactMonitor = true, MaxContactsReported = 8, CanSleep = false }
            : new StaticBody3D();
        body.Name = $"Staged{body.GetType().Name}{into.Name}";
        body.CollisionLayer = Staged;
        body.CollisionMask = Staged;
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        into.AddChild(body);
        ((Node3D)body).GlobalPosition = at;
        return body;
    }

    // ---- Parking -------------------------------------------------------------------------------

    /// <summary>The world a node is held in, for its space: the nearest viewport with a world of its own, else the view's.</summary>
    static World3D WorldOf(Node n) => n.GetViewport().FindWorld3D();

    /// <summary>
    /// The start surface parked, by its points (its sleepers not connected), with two rigid bodies drifting in it, one in its own
    /// world and one in the bunker's cabin, and a node that counts its ticks. Parked: its space and the cabin's stop, nothing
    /// moves or ticks, and every body keeps its layers, masks, disable mode and its place in its space. Woken: each goes on
    /// exactly as it was.
    /// </summary>
    IEnumerable<int> Parking(SurfaceZone s)
    {
        Vessel bunker = _game.Bunker.Ruin;
        Vector3 q = _game.Survivor.WorldFeet + Vector3.Up * 600f;
        var drifting = (RigidBody3D)Box(s, q, Vector3.One, new Vector3(2f, 0f, 0f), weightless: true);
        var aboard = (RigidBody3D)Box(bunker.Cabin, new Vector3(0f, 60f, 0f), Vector3.One, new Vector3(0f, 0f, 1f), weightless: true);
        GD.Print($"  staged in {s.Name}: Q = 600 m over the sleeper's feet, {q:F1}, a weightless box at Q drifting 2 m/s east; one 60 m over the bunker's cabin floor (cabin-local (0, 60, 0)) drifting 1 m/s south");
        var ticks = new Ticker { Name = "Ticker" };
        s.AddChild(ticks);
        for (int i = 0; i < 10; i++) yield return 0;
        // Every body of the world, its cabins' too, as it was.
        var bodies = new List<CollisionObject3D>();
        void Gather(Node n)
        {
            if (n is CollisionObject3D c) bodies.Add(c);
            foreach (Node k in n.GetChildren()) Gather(k);
        }
        Gather(s);
        string Was(CollisionObject3D c) => $"{c.CollisionLayer}/{c.CollisionMask}/{c.DisableMode}/{SpaceOf(c)}";
        var before = bodies.ToDictionary(c => c, Was);
        Rid space = WorldOf(s).Space, cabin = WorldOf(aboard).Space;
        Connect(false);
        yield return 0;
        var at = (Drifting: drifting.GlobalPosition, Aboard: aboard.Position, V: drifting.LinearVelocity, VAboard: aboard.LinearVelocity, Ticks: ticks.Count);
        for (int i = 0; i < 60; i++) yield return 0;
        var changed = bodies.Where(c => IsInstanceValid(c) && Was(c) != before[c]).Select(c => $"{c.Name}: {before[c]} -> {Was(c)}").ToList();
        Check(changed.Count == 0, $"parked, all {bodies.Count} bodies of {s.Name} and its cabins keep their layers, masks, disable mode and space ({(changed.Count == 0 ? "all" : $"{changed.Count} changed, among them " + string.Join("; ", changed.Take(4)))})");
        Check(!PhysicsServer3D.SpaceIsActive(space) && !PhysicsServer3D.SpaceIsActive(cabin) && space != cabin,
            $"parked, its physics space is paused ({(PhysicsServer3D.SpaceIsActive(space) ? "stepping" : "paused")}) and the bunker's cabin's with it ({(PhysicsServer3D.SpaceIsActive(cabin) ? "stepping" : "paused")})");
        Check(drifting.GlobalPosition == at.Drifting && aboard.Position == at.Aboard && ticks.Count == at.Ticks,
            $"parked, nothing moves or ticks for 60 ticks: drifted {drifting.GlobalPosition.DistanceTo(at.Drifting):F3} m, aboard {aboard.Position.DistanceTo(at.Aboard):F3} m, {ticks.Count - at.Ticks} ticks");
        Connect(true);
        Vector3 v = drifting.LinearVelocity, vAboard = aboard.LinearVelocity; // as it wakes, before its first step
        for (int i = 0; i < 31; i++) yield return 0;
        float went = drifting.GlobalPosition.DistanceTo(at.Drifting), wentAboard = aboard.Position.DistanceTo(at.Aboard);
        Check(v == at.V && vAboard == at.VAboard && MathF.Abs(went - 2f * 31f / 60f) < 0.1f && MathF.Abs(wentAboard - 31f / 60f) < 0.1f && ticks.Count > at.Ticks + 25,
            $"woken, each goes on exactly as it was: velocities {v} and {vAboard} (were {at.V} and {at.VAboard}), drifted {went:F2} m and {wentAboard:F2} m in 31 ticks, {ticks.Count - at.Ticks} ticks");
        foreach (Node n in new Node[] { drifting, aboard, ticks }) n.QueueFree();
    }

    static Rid SpaceOf(CollisionObject3D c) => c is Area3D ? PhysicsServer3D.AreaGetSpace(c.GetRid()) : PhysicsServer3D.BodyGetSpace(c.GetRid());

    /// <summary>A node that counts its physics ticks.</summary>
    partial class Ticker : Node
    {
        public int Count;
        public override void _PhysicsProcess(double delta) => Count++;
    }

    // ---- Two points on one world ---------------------------------------------------------------

    /// <summary>
    /// The second sleeper set 600 to 750 m off the local one on the start world, on dry ground, and both walking (ARCHITECTURE.md 2:
    /// "Collision streams around every interest point"): each has its ground's collision round it, streamed in on the world's ticks, and
    /// neither goes through the ground, with nothing let move where its collision wasn't live. Timed: twenty seconds of the walk's
    /// frames, by the main thread's CPU. Then life and hazards round each, the two sharing one square of life, and again set well
    /// beyond the squares' merging distance, in two; and places round each. Then the second sleeper is set back beside the local one.
    /// </summary>
    IEnumerable<int> FarApart(SurfaceZone surface, bool timed)
    {
        Vector3 here = _game.Survivor.WorldFeet;
        int alone = LifeRound(surface, here); // the local sleeper's life with the second beside them, before they part
        // Squares of life merge where two points' one-point squares would overlap, by the farther of x and z (WildlifePatch.Lay), give or take their 50 m snap.
        float merge = 2f * surface.Wildlife.PatchHalf;
        int ticks = timed ? 60 * 20 : 60 * 5, bothLive = 0, through = 0, baked = surface.Wildlife.Baked;
        // Each walks a way that stays on dry land the whole walk (at most its walking pace for the time, and a margin): never into the sea, lava or a river.
        float walk = ticks / 60f * 6f + 10f, yaw = DryWay(surface, here, walk, _game.Survivor.Yaw), farYaw = float.NaN;
        Vector3 far = DryOff(surface, here, 600f, 750f, (p, d) => d < merge - 150f && !float.IsNaN(farYaw = DryWay(surface, p, walk, yaw + MathF.PI * 0.5f)));
        Vector3 beyond = DryOff(surface, here, merge + 150f, merge + 600f, (_, d) => d > merge + 150f);
        if (!Check(!float.IsNaN(yaw) && far != Vector3.Zero && beyond != Vector3.Zero,
                $"two sleepers far apart on one world both have ground under them, and collision, from streaming: a way {walk:F0} m on dry land for the local sleeper to walk {(float.IsNaN(yaw) ? "nowhere" : "found")}; dry ground for the second one, with one, {(far == Vector3.Zero ? "nowhere" : $"{Flat(far, here):F0} m")} off the local sleeper, within the squares' merging distance ({merge:F0} m), and {(beyond == Vector3.Zero ? "nowhere" : $"{Flat(beyond, here):F0} m")} off, beyond it")) yield break;
        Vector3 feet = Occupy(surface, far);
        int unlive = surface.Streamer.EnteredUnlive, waited = 0;
        while (waited < 60 * 10 && !surface.Streamer.CollisionAround(feet, TerrainStreamerColumns)) { waited++; yield return 0; }
        // Both walk: the local sleeper by the keys, the second by its legs, each its own dry way.
        _game.Survivor.Yaw = yaw;
        _second.Body.Yaw = farYaw;
        var cpu = new List<double>();
        var swaps = new List<int>(); // (the walk's frames a layout of life was swapped in at)
        // Through the ground: under its face at the feet, the one over them from inside it (in the bunker, or anywhere dug, the dug floor under them).
        bool Through(Vector3 v) => v.Y < surface.Grounds.Top(v.X, v.Z, v.Y + 1f) - 1f;
        _game.Controls.Hold(Key.W);
        for (int t = 0; t < ticks; t++)
        {
            _second.Body.Legs.Move = new System.Numerics.Vector2(0f, -1f);
            yield return 0;
            if (timed) cpu.Add(_frames.Cpu);
            if (timed && surface.Wildlife.Baked != baked) swaps.Add(cpu.Count - 1);
            baked = surface.Wildlife.Baked;
            Vector3 a = _game.Survivor.WorldFeet, b = _second.Body.WorldFeet;
            if (surface.Streamer.CollisionAround(a, 1) && surface.Streamer.CollisionAround(b, 1)) bothLive++;
            if (Through(a) || Through(b)) through++;
        }
        _game.Controls.ReleaseAll();
        _second.Body.Legs.Move = default;
        float GroundGap(Vector3 v) => v.Y - surface.Grounds.Top(v.X, v.Z, v.Y + 1f);
        float apart = new Vector2(_game.Survivor.WorldFeet.X - _second.Body.WorldFeet.X, _game.Survivor.WorldFeet.Z - _second.Body.WorldFeet.Z).Length();
        Check(waited < 60 * 10 && bothLive == ticks && through == 0 && surface.Streamer.EnteredUnlive == unlive,
            $"two sleepers far apart on one world both have ground under them, and collision, from streaming: the second's in {waited} ticks, {apart:F0} m apart, both with live collision round them {bothLive} of {ticks} ticks walking, {through} ticks either fallen through (at the end the local sleeper {GroundGap(_game.Survivor.WorldFeet):F1} m over the ground's face, the second {GroundGap(_second.Body.WorldFeet):F1} m), {surface.Streamer.EnteredUnlive - unlive} moves where collision wasn't live");
        if (timed && cpu.Count > 0)
        {
            // A swap's frame: the worst of the one it is seen in and the two after (the frame it lands in, whichever is reported first).
            double swapWorst = swaps.Count == 0 ? 0 : swaps.Max(i => cpu.Skip(i).Take(3).Max());
            GD.Print($"FRAMECOST the swaps of life's layout while walking: {swaps.Count} swaps, worst {swapWorst:F1} ms of main thread CPU ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
            cpu.Sort();
            GD.Print($"FRAMECOST walking with two points on one world, {apart:F0} m apart: median {cpu[cpu.Count / 2]:F1} ms, p99 {cpu[(int)(cpu.Count * 0.99)]:F1} ms, worst {cpu[^1]:F1} ms of main thread CPU over {cpu.Count} frames ({(_args.ContainsKey("minspec") ? "min-spec stand-in, " + MinSpec.Report : "this machine")}, {(Windowed ? "windowed" : "headless")})");
        }
        foreach (int x in LifeRoundEach(surface, alone, merged: true)) yield return x;
        Occupy(surface, beyond);
        for (int i = 0; i < 60 * 10 && !surface.Streamer.CollisionAround(_second.Body.WorldFeet, 1); i++) yield return 0;
        foreach (int x in LifeRoundEach(surface, alone, merged: false)) yield return x;
        foreach (int x in PlacesRoundEach(surface)) yield return x;
        Occupy(surface, _secondFeet);
        for (int i = 0; i < 60 * 10 && !surface.Streamer.CollisionAround(_second.Body.WorldFeet, 1); i++) yield return 0;
    }

    const int TerrainStreamerColumns = PlanetSurface.Terrain.TerrainStreamer.Interest.Columns;

    /// <summary>
    /// Dry ground for the second sleeper off a spot (its nearest copy across the seam), from <paramref name="from"/> out to
    /// <paramref name="to"/> metres in 50 m rings of 32 bearings, that <paramref name="fits"/> (the spot, and its farther of x and z
    /// off the one it is from); zero: none on all of them, as on a world all sea.
    /// </summary>
    static Vector3 DryOff(SurfaceZone surface, Vector3 here, float from, float to, Func<Vector3, float, bool> fits)
    {
        for (float r = from; r <= to; r += 50f)
        for (int i = 0; i < 32; i++)
        {
            Vector3 off = new Vector3(MathF.Cos(i * MathF.Tau / 32f), 0f, MathF.Sin(i * MathF.Tau / 32f)) * r;
            Vector3 p = here + off;
            p += surface.WrapOf(p);
            if (Dry(surface, p) && fits(p, MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z)))) return p;
        }
        return Vector3.Zero;
    }

    /// <summary>Dry land at a column: ground over the sea's (or the lava's) level, and no river or other liquid over it.</summary>
    static bool Dry(SurfaceZone surface, Vector3 p) => surface.Grounds.Top(p.X, p.Z) > surface.Planet.Source.WaterLevel + 1f && !surface.Water.LiquidAt(p.X, p.Z, out _);

    /// <summary>
    /// A heading (a yaw, walking forward) from a spot whose way stays on dry land for <paramref name="length"/> metres, read every
    /// 4 m: of 32 round from <paramref name="prefer"/>, the first; NaN with none.
    /// </summary>
    static float DryWay(SurfaceZone surface, Vector3 from, float length, float prefer)
    {
        for (int i = 0; i < 32; i++)
        {
            float yaw = prefer + i * MathF.Tau / 32f;
            Vector3 ahead = new Basis(Vector3.Up, yaw) * Vector3.Forward;
            bool dry = true;
            for (float d = 0f; d <= length && dry; d += 4f) dry = Dry(surface, from + ahead * d);
            if (dry) return yaw;
        }
        return float.NaN;
    }

    /// <summary>Wild life alive within the spawn distance of a spot, in the patch holding it (-1: no patch holds it).</summary>
    static int LifeRound(SurfaceZone z, Vector3 at)
    {
        WildlifePatch wild = z.Wildlife;
        if (wild.Holder(at) is not { } p) return -1;
        return wild.WildAlive(p, p.PatchLocal(z.Planet.NearestCopy(at, p.Origin)), wild.AroundYou);
    }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    /// <summary>
    /// A lightning storm forced on a world, one cell kept over each spot every tick (and no other) so every bolt comes down round a
    /// point by that point's own charge, till one has landed within a bolt's reach of each spot or a minute has gone: the bolts near
    /// each, and all (an airless world's still sky has none, and isn't waited on).
    /// </summary>
    IEnumerable<int> Storm(SurfaceZone z, Func<Vector3>[] spots, int[] near)
    {
        Weather.Model.WeatherSim sky = z.Weather.Sim;
        float reach = sky.Data.Lightning.StrikeOffset + sky.Data.Lightning.Radius;
        void Struck(Weather.Model.WeatherEvent e)
        {
            if (e.Kind != Weather.Model.WeatherEventKind.LightningStrike) return;
            near[^1]++;
            var at = new Vector3(e.Position.X, e.Position.Y, e.Position.Z);
            for (int k = 0; k < spots.Length; k++)
                if (Flat(z.Planet.NearestCopy(at, spots[k]()), spots[k]()) <= reach) near[k]++;
        }
        z.Weather.Happened += Struck;
        bool fronts = sky.FrontsOff;
        sky.FrontsOff = true; // the storm's air over every spot, none of them ahead of a front's edge
        sky.Snap(Weather.Model.WeatherKind.Thunderstorm);
        for (int i = 0; i < 60 * 60 && !sky.IsStill && near.Take(spots.Length).Any(n => n == 0); i++)
        {
            sky.ClearCells();
            foreach (Func<Vector3> spot in spots) sky.AddCell(spot() with { Y = 0f }, 1f);
            yield return 0;
        }
        sky.ClearCells();
        z.Weather.Happened -= Struck;
        sky.Snap(Weather.Model.WeatherKind.Clear);
        sky.FrontsOff = fronts;
    }

    /// <summary>
    /// T2.4 slice 3a, two points far apart on one world: each sleeper has wild life round them in the patch that holds them, and is
    /// a target there, the local sleeper's no thinner than with the second beside them, both in one patch when
    /// <paramref name="merged"/>, else each in its own; and in a storm, bolts land round each, by each one's own charge
    /// (ARCHITECTURE.md 8: hazards near a point are simulated). Nothing of either stops the other's.
    /// </summary>
    IEnumerable<int> LifeRoundEach(SurfaceZone surface, int alone, bool merged)
    {
        WildlifePatch wild = surface.Wildlife;
        Slice.Player.Sleeper local = _game.Local;
        Vector3 A() => _game.Survivor.WorldFeet;
        Vector3 B() => _second.Body.WorldFeet;
        // A lifeless world (no air, or none rolled) keeps none round either: each still a target in the patch holding them.
        bool lifeless = !surface.HasLife || wild.Life == null;
        int a = 0, b = 0, waited = 0;
        bool targets = false, kept = false, laid = false;
        for (; waited < 60 * 20 && !kept; waited++) // (a merged square's ground bakes across the workers, as fast as a lone one's)
        {
            a = LifeRound(surface, A());
            b = LifeRound(surface, B());
            LifePatch pa = wild.Holder(A()), pb = wild.Holder(B());
            targets = pa != null && pa.Sim.Targets.Contains(local.Target) && pb != null && pb.Sim.Targets.Contains(_second.Target);
            laid = merged ? pa == pb : pa != pb;
            kept = targets && laid && (lifeless ? a == 0 && b == 0 : a > 0 && b > 0 && a * 2 >= alone);
            if (!kept) yield return 0;
        }
        Check(kept,
            $"two sleepers far apart on one world both have ground and life: {a} wild creatures within {wild.AroundYou:F0} m of the local sleeper ({alone} with the second beside them), {b} of the second {Flat(A(), B()):F0} m off, each a target in the patch holding them ({targets}), {(merged ? "one patch holding both" : "each held by its own")} ({(laid ? "so" : "not so")}; {wild.Patches.Count} patches), in {waited} ticks{(lifeless ? " (a lifeless world: none to keep)" : "")}");
        var near = new int[3];
        foreach (int x in Storm(surface, new Func<Vector3>[] { A, B }, near)) yield return x;
        bool still = surface.Weather.Sim.IsStill;
        Check(still ? !surface.HasAir && near[2] == 0 : near[0] > 0 && near[1] > 0,
            $"two sleepers far apart on one world both have weather hazards that can reach them: in a lightning storm {near[0]} bolts within reach of the local sleeper, {near[1]} of the second {Flat(A(), B()):F0} m off, of {near[2]}{(still ? " (an airless world's still sky: none)" : "")}");
    }

    /// <summary>
    /// T2.4 slice 3a, places stand round each point: the second sleeper set beside a place that isn't standing, well out of the local
    /// sleeper's reach, and it stands up round them, at its copy nearest them.
    /// </summary>
    IEnumerable<int> PlacesRoundEach(SurfaceZone surface)
    {
        PoiPlaces places = surface.Places;
        Vector3 here = _game.Survivor.WorldFeet, by = Vector3.Zero;
        float sea = surface.Planet.Source.WaterLevel;
        PlanetSurface.Poi.PoiSite site = null;
        foreach (PlanetSurface.Poi.PoiSite s in surface.Planet.Pois.Where(s => s.Layout != null && places.PlaceOf(s) == null && places.DistanceTo(s, here) > 1200f).OrderBy(s => places.DistanceTo(s, here)))
        {
            var lo = s.Footprint.Min;
            var hi = s.Footprint.Max;
            Vector3 c = surface.Planet.NearestCopy(new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f), here);
            float out_ = new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * 0.5f + 25f;
            for (int i = 0; i < 8 && by == Vector3.Zero; i++)
            {
                Vector3 p = c + new Vector3(MathF.Cos(i * MathF.Tau / 8f), 0f, MathF.Sin(i * MathF.Tau / 8f)) * out_;
                if (surface.Grounds.Top(p.X, p.Z) > sea + 1f) by = p;
            }
            if (by != Vector3.Zero) { site = s; break; }
        }
        if (!Check(site != null, "places stand round each point: a place with dry ground beside it over 1200 m off the local sleeper")) yield break;
        Occupy(surface, by);
        Place stood = null;
        int waited = 0;
        for (; waited < 60 * 60 && (stood = places.PlaceOf(site)) is not { Ready: true }; waited++) yield return 0;
        Vector3 b = _second.Body.WorldFeet;
        Check(stood is { Ready: true } && Flat(stood.GlobalPosition, b) < new Vector2(site.Footprint.Max.X - site.Footprint.Min.X + 1, site.Footprint.Max.Z - site.Footprint.Min.Z + 1).Length() + 60f,
            $"places stand round each point: the {site.Family.Name} {places.DistanceTo(site, b):F0} m from the second sleeper and {places.DistanceTo(site, here):F0} m from the local one stands built round them in {waited} ticks ({(stood == null ? "not begun" : stood.Ready ? $"at {Flat(stood.GlobalPosition, b):F0} m from them" : "still building")}; {places.Standing.Count} standing)");
    }

    // ---- The seam ------------------------------------------------------------------------------

    /// <summary>
    /// The Skiff flown up through the crossing, down the band to just over the cap and stopped there, back up out of the band,
    /// and all the way down. Each time, every drawn node of the surface's sky and the Skiff is in its own world's scenario, and
    /// the world drawn is the Skiff's.
    /// </summary>
    IEnumerable<int> Seam(SurfaceZone surface)
    {
        foreach (int x in _drive.Harness.Aboard()) yield return x;
        Vessel v = _game.Survivor.Seated;
        foreach (int x in ThreeDeep(v)) yield return x;
        var ticks = new Ticker { Name = "Ticker" };
        surface.AddChild(ticks);
        int underSky = 0, inBand = 0;
        foreach (int x in _drive.Harness.Climb(() =>
                 {
                     if (!_game.InOrbit || Flight.Band is <= 0.1f or >= 0.9f) return;
                     inBand++;
                     if (_game.GetViewport().World3D == _game.Orbit.GetWorld3D() && _game.GetViewport().World3D.Environment == surface.Sky.Environment) underSky++;
                 })) yield return x;
        OrbitZone orbit = _game.Orbit;
        if (!Check(_game.InOrbit && v.Zone == orbit, "the Skiff climbs out into orbit")) yield break;
        int ticked = ticks.Count;
        double running = 0, parked = 0;
        for (int i = 0; i < 60; i++) { yield return 0; running += _frames.Cpu; }
        Check(_second.Body.Zone == surface && !Driver.Parked(surface) && ticks.Count - ticked >= 55,
            $"with the local sleeper in orbit and a second sleeper on the start world, the start world keeps ticking: {ticks.Count - ticked} ticks in 60 frames ({(Driver.Parked(surface) ? "parked" : "running")})");
        ticks.QueueFree();
        OneOwner("in orbit, the start world stepping undrawn", surface);
        foreach (int x in Undrawn(surface)) yield return x;
        // The second sleeper logs off a while: the start world parks, and what it costs running is the difference.
        _second.Connected = false;
        double loggedOff = _game.Clock;
        for (int i = 0; i < 60; i++) { yield return 0; parked += _frames.Cpu; }
        GD.Print($"  timing the start world running undrawn: {(running - parked) / 60:F2} ms a frame of main thread CPU ({running / 60:F2} running, {parked / 60:F2} parked; its share is 1.5 ms)");
        // One galaxy clock (T2.4 slice 1c): the second sleeper's world sat parked through those frames, and its sky still tells the
        // game's day, the same as the local sleeper's orbit, so two sleepers on two worlds see one sky.
        double game = _game.DaysIn(surface.Seen), sat = _game.Clock - loggedOff;
        Check(Driver.Parked(surface) && sat > 0.5 && Math.Abs(surface.Sky.Days - game) < 1e-9 && Math.Abs(orbit.Days - _game.DaysIn(orbit.Seen)) < 1e-9 && Math.Abs(surface.Sky.Days - orbit.Days) < 1e-9,
            $"one galaxy clock: the start world's sky, parked {sat:F1} s of the clock, tells {surface.Sky.Days:F6} days, the orbit {orbit.Days:F6}, the game {game:F6}");
        _second.Connected = true; // back on: the start world runs under every descent from here (T2.4 slice 2), ticking with nobody drawing it
        Check(inBand > 0 && underSky == inBand, $"climbing the band the orbit is drawn under the surface's sky, lent to it: {underSky} of {inBand} ticks");
        foreach (int x in InOwnWorlds("over the band after the climb", surface, orbit, v)) yield return x;

        // Down to just over the cap, and stopped there.
        Celestial c = Flight.Here;
        float Height() => c.Height(v.Body.InParentPosition.ToGodot());
        foreach (int x in _drive.Harness.Descend(c, v, until: () => Height() < c.Ceiling + 150f)) yield return x;
        foreach (int x in _drive.Pilot.Stop()) yield return x;
        Check(_game.InOrbit && _game.GetViewport().World3D == orbit.GetWorld3D() && _game.GetViewport().World3D.Environment == surface.Sky.Environment
              && Flight.Lent.Nodes.Any(l => l.Node == surface.Sky),
            $"coming down the band ({Height():F0} m) the orbit is drawn under the surface's sky, lent to it ({string.Join(", ", Flight.Lent.Nodes.Select(l => l.Node.Name))})");
        OneOwner("coming down the band, the surface's sky lent to the orbit", surface);
        // Back up out of the band before the crossing.
        foreach (int x in _drive.Harness.Upright(v)) yield return x;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 60 * 120 && _game.InOrbit && Flight.Band < 1f; i++) yield return 0;
        for (int i = 0; i < 60 * 3; i++) yield return 0;
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.Pilot.Stop()) yield return x;
        Check(_game.InOrbit && Flight.Band >= 1f, $"the Skiff climbs back out of the band without crossing ({Height():F0} m)");
        foreach (int x in InOwnWorlds("climbed back out of the band", surface, orbit, v)) yield return x;

        // All the way down, onto the world the second sleeper keeps running: its ground streams under the descent, not round them.
        bool ranThrough = true;
        foreach (int x in _drive.Harness.Descend(Flight.Here, v)) { ranThrough &= !Driver.Parked(surface); yield return x; }
        Vector3 crossed = v.Body.InParentPosition.ToGodot();
        bool drawnUnder = surface.Streamer.ReadyAround(crossed, 1, needCollision: false); // what the crossing waited for
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 under = v.Body.InParentPosition.ToGodot();
        if (!Check(!_game.InOrbit && v.Zone == surface && ranThrough && _second.Connected && drawnUnder && surface.Streamer.CollisionAround(under, 1),
                $"a descent onto a world another connected sleeper keeps running comes down onto ground streamed under it ({(ranThrough ? "running" : "parked")} all the way down, {(v.Zone == surface ? "down" : "still in " + v.Zone.Name)}, its ground drawn under the crossing {drawnUnder}, collision round the Skiff half a second on {surface.Streamer.CollisionAround(under, 1)}, the second sleeper {_second.Body.WorldFeet.DistanceTo(under):F0} m off)")) yield break;
        foreach (int x in InOwnWorlds("down on the surface after the descent", surface, orbit, v)) yield return x;
        NothingPhysicalOutsideAWorld(); // and after the crossings, what goes with the sleeper included
    }

    /// <summary>
    /// T2.4 slice 3a, an undrawn world (the local sleeper in orbit; ARCHITECTURE.md rule 12: it simulates only): the life and hazards
    /// round the second sleeper on it go on, simulated, not drawn. The patch holding them steps on the world's ticks and holds wild life
    /// round them, a storm's bolts land round them, and the creatures' view is never synced.
    /// </summary>
    IEnumerable<int> Undrawn(SurfaceZone surface)
    {
        WildlifePatch wild = surface.Wildlife;
        Vector3 B() => _second.Body.WorldFeet;
        double viewMs = wild.ViewMs;
        bool drawn = surface.Drawing;
        bool lifeless = !surface.HasLife || wild.Life == null; // (none to keep: its patch still steps)
        LifePatch held = wild.Holder(B());
        float was = held?.Sim.Time ?? 0f;
        int life = 0, waited = 0;
        for (; waited < 60 * 20 && (waited < 60 || !lifeless && (life = LifeRound(surface, B())) <= 0); waited++) yield return 0;
        float stepped = (wild.Holder(B())?.Sim.Time ?? 0f) - was;
        Check(held != null && wild.Holder(B()) == held && stepped > 0.9f && (lifeless ? life == 0 : life > 0) && held.Sim.Targets.Contains(_second.Target),
            $"an undrawn world keeps its life round its sleeper: the patch holding the second sleeper stepped {stepped:F2} s in {waited} ticks, {life} wild creatures within {wild.AroundYou:F0} m of them, they its target ({held?.Sim.Targets.Contains(_second.Target)}), its drawing {(drawn ? "streaming" : "off")}{(lifeless ? " (a lifeless world: none to keep)" : "")}");
        var near = new int[2];
        int shown = _game.Lightning.Shown;
        foreach (int x in Storm(surface, new Func<Vector3>[] { B }, near)) yield return x;
        bool still = surface.Weather.Sim.IsStill;
        Check(still ? !surface.HasAir && near[1] == 0 : near[0] > 0,
            $"an undrawn world keeps its hazards round its sleeper: in a lightning storm {near[0]} bolts within reach of the second sleeper, of {near[1]}{(still ? " (an airless world's still sky: none)" : "")}");
        shown = _game.Lightning.Shown - shown;
        Check(_struckDrawn == 1 && shown == 0,
            $"lightning is drawn in the drawn world alone: a strike on {surface.Name} while it was drawn shown {_struckDrawn} time(s); of {near[1]} in a storm there while {_game.Drawn?.Name} is drawn, {shown} shown");
        foreach (int x in MachineUndrawn(surface)) yield return x;
        Check(!drawn && !surface.Drawing && wild.ViewMs == viewMs,
            $"an undrawn world is simulated, not drawn: its drawing {(drawn || surface.Drawing ? "streams" : "is off")} (the world drawn is {_game.Drawn?.Name}), its creatures' view synced for {wild.ViewMs - viewMs:F2} ms meanwhile");
    }

    // ---- The view's engine-wide state, and machines in a world not drawn (T2.7 slice 1a) ----------

    /// <summary>Strikes shown of the one made on the start world while it was drawn (<see cref="DrawnBeside"/>).</summary>
    int _struckDrawn = -1;

    /// <summary>
    /// The start world drawn with its moon stepping undrawn beside it (a world with weather drawn, one without running; the orbit's
    /// climb has them the other way round, <see cref="Seam"/>): the engine's render state is the drawn world's alone, a shadow settings
    /// change reaches every sky's lights, and a strike on the drawn world is drawn.
    /// </summary>
    IEnumerable<int> DrawnBeside(SurfaceZone surface, SurfaceZone moon)
    {
        Occupy(moon, _game.Survivor.WorldFeet + new Vector3(60f, 400f, 0f)); // the second sleeper on the moon: it steps, not drawn
        for (int i = 0; i < 10; i++) yield return 0;
        OneOwner($"on {surface.Name}, {moon.Name} stepping undrawn", moon);
        ShadowSettings();
        int shown = _game.Lightning.Shown;
        surface.Weather.StrikeAt(_game.Survivor.WorldFeet + new Vector3(40f, 0f, 0f));
        for (int i = 0; i < 3; i++) yield return 0;
        _struckDrawn = _game.Lightning.Shown - shown;
        Occupy(surface, _secondFeet);
        for (int i = 0; i < 3; i++) yield return 0;
    }

    /// <summary>
    /// Every engine-wide global and setting is what the drawn world's view set, with <paramref name="undrawn"/> stepping undrawn: each
    /// shader global the drawn picture's (its own, else its default), every sky light shaped by the shadow settings in force, and the
    /// sun's shadow map the drawn picture's alone, one light a star. Counts, not values.
    /// </summary>
    void OneOwner(string where, SurfaceZone undrawn)
    {
        var wrong = new List<string>();
        int globals = Render.Check(wrong);
        var lights = PlanetSurface.Skies.SunShadows.All.ToList();
        int unshaped = lights.Count(l => !PlanetSurface.Skies.SunShadows.HasSettings(l));
        var (casting, outside, doubled) = Driver.Casting(this);
        bool stepping = !Driver.Parked(undrawn) && _game.Drawn != undrawn;
        List<string> stray = StrayWriters();
        foreach (string w in wrong.Take(3).Concat(stray.Take(3))) GD.Print($"  (not the drawn world's view's: {w})");
        Check(stepping && wrong.Count == 0 && stray.Count == 0 && unshaped == 0 && outside == 0 && doubled == 0,
            $"one owner of the engine's render state, the drawn world's view, {where}: {globals} shader globals, {wrong.Count} otherwise, {stray.Count} engine-wide setters outside their owner; {lights.Count} sky lights, {unshaped} without the shadow settings; {casting} casting in the picture drawn, {outside} set to cast outside it, {doubled} stars casting twice; {undrawn.Name} {(stepping ? "stepping undrawn" : "not stepping undrawn")}");
    }

    /// <summary>
    /// Every engine-wide setter in the game's source outside its one owner, as file:line: the shader globals are Render's, the shadow
    /// atlases and filters SunShadows', the audio buses SliceAudio's (the local view's). The renderer can't be asked outside the editor
    /// what a global holds, so the source shows that nothing else writes one.
    /// </summary>
    static List<string> StrayWriters()
    {
        string repo = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var setter = new Regex(@"\b(?:GlobalShaderParameterSet|DirectionalShadowAtlasSetSize|DirectionalSoftShadowFilterSetQuality|PositionalSoftShadowFilterSetQuality)\s*\(|\bPositionalShadowAtlasSize\s*=(?!=)|\bAudioServer\.Set\w+\s*\(");
        var owners = new HashSet<string> { "shared/View/Render.cs", "prototypes/planet-surface/src/Sky/SunShadows.cs", "prototypes/slice/src/Game/SliceAudio.cs" };
        var stray = new List<string>();
        foreach (string root in new[] { "prototypes/slice/src", "prototypes/planet-surface/src", "shared" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(repo, root), "*.cs", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(repo, file).Replace('\\', '/');
                if (owners.Contains(rel) || rel.Contains("/obj/") || rel.Contains(".godot")) continue;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i];
                    int note = code.IndexOf("//", StringComparison.Ordinal);
                    if (note >= 0) code = code[..note];
                    if (setter.IsMatch(code)) stray.Add($"{rel}:{i + 1}");
                }
            }
        return stray;
    }

    /// <summary>A shadow settings change, and the change back, seen in every sky's lights in every world in play, drawn or not.</summary>
    void ShadowSettings()
    {
        var settings = _game.Settings;
        PlanetSurface.Skies.ShadowLevel was = settings.Shadows;
        settings.Shadows = was == PlanetSurface.Skies.ShadowLevel.Low ? PlanetSurface.Skies.ShadowLevel.High : PlanetSurface.Skies.ShadowLevel.Low;
        _game.ApplySettings();
        var lights = PlanetSurface.Skies.SunShadows.All.ToList();
        int worlds = lights.Select(l => l.GetViewport()).Distinct().Count();
        int changed = lights.Count(l => !PlanetSurface.Skies.SunShadows.HasSettings(l));
        settings.Shadows = was;
        _game.ApplySettings();
        int back = PlanetSurface.Skies.SunShadows.All.Count(l => !PlanetSurface.Skies.SunShadows.HasSettings(l));
        Check(worlds >= 3 && changed == 0 && back == 0,
            $"a shadow settings change reaches every sky's lights in every world: {lights.Count} lights in {worlds} worlds, {changed} without the new settings, {back} without them set back");
    }

    /// <summary>
    /// A powered machine in a world not drawn keeps working (T2.7: every world's machines tick with their world): a survival constructor
    /// set down beside the second sleeper on the start world, the local sleeper in orbit, makes what it was given the inputs for.
    /// </summary>
    IEnumerable<int> MachineUndrawn(SurfaceZone surface)
    {
        const string Made = "survival-replicator";
        const double Faster = 20;
        ItemCatalogue items = surface.Data.Items;
        items.TryGet(Made, out ItemDef item);
        Device fab = null;
        bool ordered = false;
        int waited = 0;
        if (item?.Recipe != null)
        {
            Vector3 b = _second.Body.WorldFeet;
            fab = Device.Place(surface, items.Machines.All.First(m => m.ItemId == "survival-constructor"), "survival-constructor", surface.Grounds.NaturalAt(b.X + 3f, b.Z), 0f, GalHack.Claims.Claim.Sleepers);
            foreach (var (input, n) in item.Recipe.Inputs) fab.Storage.Add(input.Id, n);
            bool open = _game.Progress.AllOpen;
            double scale = _game.CraftTimeScale;
            (_game.Progress.AllOpen, _game.CraftTimeScale) = (true, Faster);
            GD.Print($"  (set-up: every unlock open and craft time {Faster}x while a survival constructor on {surface.Name} works, its recipe's inputs given)");
            ordered = fab.Constructor.Order(Made, 1).Ok;
            for (; waited < 60 * 60 && fab.Storage.Count(Made) == 0; waited++) yield return 0;
            (_game.Progress.AllOpen, _game.CraftTimeScale) = (open, scale);
        }
        int made = fab?.Storage.Count(Made) ?? 0;
        Check(ordered && made == 1 && !surface.Drawing && _game.Drawn != surface,
            $"a machine in a world not drawn keeps working: a survival constructor on {surface.Name} beside the second sleeper, ordered {ordered}, made {made} in {waited} ticks, the world drawn {_game.Drawn?.Name}");
        if (fab != null) surface.TakeDown(fab);
    }

    // ---- Worlds let go of under load ------------------------------------------------------------

    /// <summary>
    /// Twenty worlds of the start system made and let go of while their worker jobs run (the smallest bodies' first), half the cores
    /// kept busy: none is freed while a job it started still runs, and nothing crashes. Two at most are on their way out at once.
    /// </summary>
    IEnumerable<int> Changes()
    {
        PlanetSurface.Skies.StarSystem model = Worlds.HomeSystem;
        var bodies = model.Bodies.Where(b => b.Spec != null && b != model.Home && Worlds.OrbitOf(b) == null).OrderBy(b => b.Spec.WidthMeters).Take(3).ToList();
        var going = new List<(SurfaceZone Zone, PlanetSurface.World.Generation Work)>();
        int made = 0, busy = 0, late = 0;
        void Watch()
        {
            for (int k = going.Count - 1; k >= 0; k--)
            {
                if (IsInstanceValid(going[k].Zone)) continue;
                if (!going[k].Work.Idle) late++; // freed while a job of its own still ran
                going.RemoveAt(k);
            }
        }
        using (new Load(Math.Max(1, System.Environment.ProcessorCount / 2)))
        {
            for (int i = 0; i < 20 && bodies.Count > 0; i++)
            {
                for (int t = 0; t < 60 * 60 && going.Count >= 2; t++) { Watch(); yield return 0; }
                Making m = Worlds.Make(bodies[i % bodies.Count], out bool started);
                if (m == null || !started) continue;
                for (int t = 0; t < 600 && (m.Surface == null || !m.Surface.Making) && !m.Ready; t++) { m.Step(); Watch(); yield return 0; }
                for (int t = 0; t < 5; t++) { m.Step(); yield return 0; }
                var zones = new[] { m.Surface, m.Orbit }.Where(z => z != null).ToList();
                if (zones.Any(z => !z.Generation.Idle)) busy++;
                Worlds.Unmake(m);
                going.AddRange(zones.Select(z => (z, z.Generation)));
                made++;
            }
            for (int t = 0; t < 60 * 120 && going.Count > 0; t++) { Watch(); yield return 0; }
        }
        Check(made == 20 && busy > 0 && late == 0 && going.Count == 0,
            $"20 worlds made and let go of under load, {busy} while their worker jobs ran: none freed while a job of its own still ran ({late} late, {going.Count} not freed after two minutes, {made} made, of {bodies.Count} bodies of the start system with no world made yet)");
    }

    /// <summary>Some cores kept busy, till it is disposed.</summary>
    sealed class Load : IDisposable
    {
        volatile bool _stop;

        public Load(int threads)
        {
            for (int i = 0; i < threads; i++)
                new System.Threading.Thread(() =>
                {
                    double x = 0;
                    while (!_stop) x = Math.Sqrt(x + 1.0);
                }) { IsBackground = true, Name = "Load" }.Start();
        }

        public void Dispose() => _stop = true;
    }

    /// <summary>
    /// The local sleeper at the Skiff's controls, in its cabin, with two cabins staged inside that one, three deep, a counter in the
    /// deepest: connected, the sleeper keeps their world running and every cabin up the chain steps with it; not connected (with
    /// the second sleeper), all of it parks. (The cabins past the first are staged worlds, no ship round them: each is told where it is, as a
    /// ship tells its own, since a look from the Skiff reads every cabin in its cabin that holds another.)
    /// </summary>
    IEnumerable<int> ThreeDeep(Vessel v)
    {
        var second = new OwnWorld { Name = "StagedCabin2" };
        var third = new OwnWorld { Name = "StagedCabin3" };
        var deep = new Ticker { Name = "DeepTicker" };
        second.InWorld = third.InWorld = v.Cabin.InWorld;
        v.Cabin.AddChild(second);
        second.AddChild(third);
        third.AddChild(deep);
        _second.Connected = false; // the local sleeper aboard is the only point
        for (int i = 0; i < 2; i++) yield return 0;
        int was = deep.Count;
        for (int i = 0; i < 10; i++) yield return 0;
        int connected = deep.Count - was;
        Connect(false);
        was = deep.Count;
        for (int i = 0; i < 10; i++) yield return 0;
        int off = deep.Count - was;
        Connect(true);
        second.QueueFree();
        Check(_game.Survivor.Aboard == v && connected >= 8 && off == 0,
            $"a connected sleeper in a cabin keeps every world up its chain in play, three deep: {connected} ticks of 10 in the deepest while they are, {off} while they aren't ({(_game.Survivor.Aboard == v ? "aboard" : "not aboard")} the Skiff)");
    }

    /// <summary>Every drawn piece of the surface's sky (its cloud deck shown for the look) and of the Skiff in its own world's scenario.</summary>
    IEnumerable<int> InOwnWorlds(string when, SurfaceZone surface, OrbitZone orbit, Vessel v)
    {
        bool deck = surface.Sky.CloudDeck.Visible;
        surface.Sky.CloudDeck.Visible = true;
        yield return 0;
        yield return 0; // drawn a frame
        var all = Geometry(surface.Sky).Concat(Geometry(v.Drawn)).ToList();
        var astray = all.Where(g => Rendered && !InScenario(g, g.GetWorld3D().Scenario)).Select(g => g.Name.ToString()).ToList();
        surface.Sky.CloudDeck.Visible = deck;
        Check(all.Count > 0 && astray.Count == 0 && surface.GetWorld3D() != orbit.GetWorld3D() && Flight.Lent.Count == 0,
            $"{when}: nothing lent ({Flight.Lent.Count}), all {all.Count} drawn pieces of the surface's sky and the Skiff in their own world's scenario, the surface's and the orbit's apart ({string.Join(", ", astray.Take(4))})");
    }

    /// <summary>Every shown geometry with something in it under a node, in its own world (a cabin's is never drawn).</summary>
    static IEnumerable<GeometryInstance3D> Geometry(Node n)
    {
        if (n is GeometryInstance3D g && g.IsVisibleInTree() && g.GetAabb().HasVolume()) yield return g;
        foreach (Node k in n.GetChildren())
            if (k is not SubViewport)
                foreach (GeometryInstance3D x in Geometry(k)) yield return x;
    }

    /// <summary>A renderer to ask (headless runs have none: their meshes have no bounds to find them by).</summary>
    static bool Rendered => RenderingServer.GetRenderingDevice() != null;

    /// <summary>Whether the renderer holds a node's instance in a scenario (its own bounds asked of that scenario).</summary>
    static bool InScenario(GeometryInstance3D g, Rid scenario)
    {
        Aabb box = (g.GlobalTransform * g.GetAabb()).Grow(2000f); // wide: what the renderer holds of a moving, displaced or custom-bounded piece is found too (only its own id counts)
        ulong id = g.GetInstanceId();
        foreach (long found in RenderingServer.InstancesCullAabb(box, scenario))
            if ((ulong)found == id) return true;
        return false;
    }

    // ---- The orbit's edge -----------------------------------------------------------------------

    /// <summary>
    /// Nothing in an orbit world goes past its edge, the rules' one radius round its fixed centre (owner, 2 Dec): a wreck put past
    /// it, drifting on out, is held at it with its way out taken off, as the cap holds a climb.
    /// </summary>
    void EdgeHolds(OrbitZone orbit)
    {
        Vessel w = orbit.Wrecks.FirstOrDefault();
        if (!Check(w != null, "the start orbit has a wreck to put past its edge")) return;
        float edge = orbit.Rules.Space.ZoneRadius;
        System.Numerics.Vector3 was = w.Body.InParentPosition, outward = System.Numerics.Vector3.Normalize(was);
        w.Body.InParentPosition = outward * (edge + 5000f);
        w.Body.InParentVelocity = outward * 50f;
        orbit.HoldAtEdge();
        float at = w.Body.InParentPosition.Length(), leaving = System.Numerics.Vector3.Dot(w.Body.InParentVelocity, outward);
        Check(MathF.Abs(at - edge) < 0.5f && leaving <= 0.001f, $"a wreck put {(edge + 5000f) / 1000:F0} km out, drifting on out at 50 m/s, is held at the orbit's edge: {at / 1000:F3} km from its centre, {leaving:F2} m/s outward");
        w.Body.InParentPosition = was;
        w.Body.InParentVelocity = System.Numerics.Vector3.Zero;
        w.Binding.Teleport();
    }

    // ---- Path grids ----------------------------------------------------------------------------

    /// <summary>
    /// Two worlds path at the same time (on two threads at once), and neither reads the other's (T2.2; nothing static shared
    /// between worlds): each world's searches through caves and places are counted and timed on that world alone, and its
    /// creatures' ground grid is its own.
    /// </summary>
    void PathsApart(SurfaceZone a, SurfaceZone b)
    {
        var room = new Wildlife.BlockSpace((x, y, z) => y < 0, new Vector3I(-12, -2, -12), new Vector3I(12, 4, 12));
        Wildlife.SpaceNav.Body walker = Wildlife.SpaceNav.Body.Of(false, 2);
        var wayA = new List<Vector3>();
        var wayB = new List<Vector3>();
        int a0 = SearchesOn(a), b0 = SearchesOn(b);
        bool foundA = false, foundB = false;
        System.Threading.Tasks.Parallel.Invoke(
            () => foundA = Search(a, room, new Vector3(-8f, 0.5f, 0f), new Vector3(8f, 0.5f, 0f), walker, wayA),
            () => foundB = Search(b, room, new Vector3(0f, 0.5f, -8f), new Vector3(0f, 0.5f, 8f), walker, wayB));
        int a1 = SearchesOn(a), b1 = SearchesOn(b);
        bool grids = a.Wildlife.Sim?.Nav == null || b.Wildlife.Sim?.Nav == null || a.Wildlife.Sim.Nav != b.Wildlife.Sim.Nav;
        Check(foundA && foundB && a1 - a0 == 1 && b1 - b0 == 1 && grids,
            $"{a.Name} and {b.Name} path at once, each on its own: a search on each counted on its own world alone ({a1 - a0} and {b1 - b0}), both found ({foundA}, {foundB}), their ground grids apart ({grids})");
    }

    /// <summary>A world's searches through caves and places so far.</summary>
    static int SearchesOn(SurfaceZone z) => z.Paths.Searches;

    /// <summary>A search through a world's own path searches.</summary>
    static bool Search(SurfaceZone z, Wildlife.ISolidSpace s, Vector3 from, Vector3 to, Wildlife.SpaceNav.Body body, List<Vector3> path) => z.Paths.FindPath(s, from, to, body, path);

    // ---- Park and wake cost --------------------------------------------------------------------

    const int Rounds = 5, Settle = 120;

    /// <summary>
    /// The orbit woken and parked, then the start surface parked and woken, five times, each on a physics tick inside the frame
    /// measured: the call's own time and the worst of the frames it is made in and the few after, by wall and by the main thread's
    /// CPU, beside as many with nothing done. With --minspec=1, windowed, no park or wake frame may take the main thread past the
    /// 16.7 ms frame budget (ARCHITECTURE.md 2b).
    /// </summary>
    IEnumerable<int> Cost(SurfaceZone surface, OrbitZone orbit)
    {
        for (int i = 0; i < 120; i++) yield return 0;
        GD.Print($"  nodes: the surface {Count(surface)}, the orbit {Count(orbit)}");
        // Each wakes and parks by its points: the second sleeper in the orbit (not connected yet), the local one on the surface.
        Occupy(orbit, _game.Survivor.WorldFeet + Vector3.Up * 400f);
        _second.Connected = false;
        Worlds.Settle();
        var call = new Dictionary<string, double>();
        for (int round = 1; round <= Rounds; round++)
            foreach (var (name, act) in new (string, Action)[]
                     {
                         ("nothing done", () => { }),
                         ("the points settled", () => Worlds.Settle()),
                         ("wake the orbit", () => { _second.Connected = true; Worlds.Settle(); }),
                         ("park the orbit", () => { _second.Connected = false; Worlds.Settle(); }),
                         ("park the surface", () => { _game.Local.Connected = false; Worlds.Settle(); }),
                         ("wake the surface", () => { _game.Local.Connected = true; Worlds.Settle(); }),
                         // What parking would pay if it reset interpolation under the world (the zone stands still, so it doesn't), and what a crossing's move pays for a vessel.
                         ("reset the surface's interpolation", () => surface.ResetPhysicsInterpolation()),
                         ("reset the bunker's interpolation", () => _game.Bunker.Ruin.Node.ResetPhysicsInterpolation()),
                     })
            {
                for (int i = 0; i < Settle; i++) yield return 0;
                _frames.Mark(name); // from the frame it is made in
                _onTick = act; // made on a physics tick, inside the frame's measured callbacks
                while (_onTick != null) yield return 0;
                for (int i = 0; i <= FrameWindow.Frames; i++) yield return 0;
                GD.Print($"  timing {name} (round {round}): the call {_callMs:F1} ms");
                call[name] = Math.Max(call.GetValueOrDefault(name), _callMs);
            }
        foreach (var (name, ms) in call)
            GD.Print($"  timing {name}, worst of {Rounds} rounds: the call {ms:F1} ms, worst frame {_frames.Worst[name]}");
        Occupy(surface, _secondFeet);
        _second.Connected = true;
        if (!_args.ContainsKey("minspec") || !Windowed) yield break;
        foreach (string name in new[] { "wake the orbit", "park the orbit", "park the surface", "wake the surface" })
            Check(_frames.Worst[name].Cpu <= 16.7, $"{name} on the min-spec stand-in: worst frame {_frames.Worst[name].Cpu:F1} ms of main thread CPU, within the 16.7 ms budget");
    }

    /// <summary>A call to make on the next physics tick (inside the frame probe's edges, so its frame counts it), and its time.</summary>
    Action _onTick;
    double _callMs;

    public override void _PhysicsProcess(double delta)
    {
        if (_onTick == null) return;
        var watch = Stopwatch.StartNew();
        _onTick();
        _callMs = watch.Elapsed.TotalMilliseconds;
        _onTick = null;
    }

    static int Count(Node n)
    {
        int c = 1;
        foreach (Node k in n.GetChildren()) c += Count(k);
        return c;
    }
}
