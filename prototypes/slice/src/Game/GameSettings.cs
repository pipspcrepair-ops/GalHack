using System;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.Terrain;

namespace Slice.Game;

/// <summary>How the game's window sits on the screen.</summary>
public enum WindowKind { Windowed, Borderless, Fullscreen }

/// <summary>How the 3D view's jagged edges are smoothed: none, a cheap screen-space pass (FXAA, SMAA) or multisampling.</summary>
public enum AntiAliasing { Off, Fxaa, Smaa, Msaa2x, Msaa4x }

/// <summary>
/// The game's one settings object (root-fix T1.3): the game's mode, the host's simulation, and the player's graphics, sound,
/// mouse and keys. One per game, read when acting: every world, machine and tool holds this same object and asks it, so
/// nothing is copied into a world or a machine. All but the mode are kept in one config file in user://, read at start; a
/// missing or broken file, or a value out of range, just means the default. Every field is plain data: the game applies them
/// (<see cref="Game.ApplySettings"/>) and the escape menu changes them.
/// </summary>
public sealed class GameSettings
{
    public const string DefaultPath = "user://settings.cfg";

    // ---- The game (chosen at its start, never written to the file) ----
    /// <summary>Survival or Creative: placement, every machine, the build and Sleeper tools, vessel damage and the tech tree read it when they act.</summary>
    public readonly GalHack.Items.GameRules Rules = new();

    // ---- Host simulation (the host's, never a client's display setting) ----
    /// <summary>How far round you life is kept and drawn, m, from <see cref="SpawnDefault"/> out toward the detail distance (<see cref="SpawnMost"/>): every world's wild patch and people's bodies take theirs from it (WildlifePatch.AroundYou).</summary>
    public float SpawnDistance = SpawnDefault;
    /// <summary>The spawn distance: the lively ring before it was a setting, the default, and the most, m.</summary>
    public const float SpawnOld = 250f, SpawnDefault = 400f, SpawnMost = 1200f;

    // ---- Building ----
    /// <summary>The BLUEPRINTS tab's last choice in Creative, where it is free: a blueprint comes with its cargo aboard, or empty.</summary>
    public bool Stocked = true;
    /// <summary>The same in Survival, where cargo is paid for: empty until it is chosen, so nobody pays for it by surprise.</summary>
    public bool StockedSurvival;

    // ---- Sound ----
    /// <summary>The four volumes and the sound direction marker.</summary>
    public readonly AudioSettings Audio = new();

    // ---- Graphics ----
    public WindowKind Window = WindowKind.Windowed;
    /// <summary>The window's size when windowed (full screen uses the screen's own).</summary>
    public Vector2I Resolution = new(1600, 900);
    public bool Vsync = true;
    /// <summary>Frames a second at most; 0 for no cap.</summary>
    public int FpsCap;
    /// <summary>The 3D view's resolution as a share of the window's, 0.5 to 1.</summary>
    public float RenderScale = 1f;
    /// <summary>Vertical field of view, degrees.</summary>
    public float Fov = 75f;
    /// <summary>The sun's shadows: how far they reach and how sharp they are (SunShadows). There is no "off": the sun's shadow is what keeps it out of rooms and under roofs.</summary>
    public ShadowLevel Shadows = ShadowLevel.High;
    /// <summary>MSAA 4x by default, the game's look before this was a setting.</summary>
    public AntiAliasing Aa = AntiAliasing.Msaa4x;
    /// <summary>How far the diggable ground streams round you, in 16 m columns each way; past it, the far land.</summary>
    public int GroundDetail = 5;
    /// <summary>How far land, flora, places and ruins draw in detail, m: from the default out to the horizon (DetailReach).</summary>
    public float DetailDistance = DetailReach.Default;
    /// <summary>How far trees and large plants draw, m: from <see cref="DetailReach.LeastTrees"/> up to the detail distance, which it follows down (the default is the most, so it follows the detail distance).</summary>
    public float TreeDistance = DetailReach.Most;
    /// <summary>How far the sun's real-time shadows reach, m; past it the far land shades itself (TerrainStreamer.FarShade).</summary>
    public float ShadowDistance = SunShadows.DefaultReach;
    /// <summary>The picture's gamma: above 1 lifts the shadows, below darkens them.</summary>
    public float Gamma = 1f;
    /// <summary>Where what is out there is marked: true in the scene on the things themselves (WORLD), false on the compass strip (COMPASS).</summary>
    public bool MarkersInWorld = true;

    // ---- Mouse ----
    /// <summary>On foot (and on a bike): a multiple of the base look speed.</summary>
    public float Sensitivity = 1f;
    public bool InvertY;
    /// <summary>Flying: how far a movement pushes the self-centring stick, a multiple of the base.</summary>
    public float FlightSensitivity = 1f;
    public bool InvertFlightY;

    // ---- Keys ----
    public readonly KeyBindings Keys = new();

    public const float MinScale = 0.5f, MinFov = 55f, MaxFov = 110f, MinGamma = 0.6f, MaxGamma = 1.6f, MinSense = 0.2f, MaxSense = 3f;
    public const int MinGround = 3, MaxGround = 7;
    public static readonly int[] FpsCaps = { 30, 60, 90, 120, 144, 240, 0 };
    public static readonly Vector2I[] Resolutions = { new(1280, 720), new(1366, 768), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160) };

    int _version;
    /// <summary>Goes up with every change, keys included: the game re-applies and the file is written again.</summary>
    public int Version => _version + Keys.Version;

    /// <summary>Call after changing a field.</summary>
    public void Changed() => _version++;

    /// <summary>Back to the defaults, one page at a time.</summary>
    public void ResetGraphics()
    {
        var d = new GameSettings();
        (Window, Resolution, Vsync, FpsCap, RenderScale, Fov, Shadows, Aa, GroundDetail, DetailDistance, TreeDistance, SpawnDistance, ShadowDistance, Gamma, MarkersInWorld) = (d.Window, d.Resolution, d.Vsync, d.FpsCap, d.RenderScale, d.Fov, d.Shadows, d.Aa, d.GroundDetail, d.DetailDistance, d.TreeDistance, d.SpawnDistance, d.ShadowDistance, d.Gamma, d.MarkersInWorld);
        Changed();
    }

    public void ResetMouse()
    {
        var d = new GameSettings();
        (Sensitivity, InvertY, FlightSensitivity, InvertFlightY) = (d.Sensitivity, d.InvertY, d.FlightSensitivity, d.InvertFlightY);
        Changed();
    }

    /// <summary>Settings read from the file; anything missing, unreadable or out of range keeps its default.</summary>
    public static GameSettings Load(string path) => new GameSettings().Read(path);

    /// <summary>Reads the file into these settings (the game's one object stays the one every world holds); anything missing, unreadable or out of range keeps what it is.</summary>
    public GameSettings Read(string path)
    {
        GameSettings s = this;
        var file = new ConfigFile();
        if (path == null || file.Load(path) != Error.Ok) return s;
        s.Window = Enum.TryParse(Str(file, "graphics", "window"), true, out WindowKind w) ? w : s.Window;
        if (file.GetValue("graphics", "resolution", s.Resolution).Obj is Vector2I r && r.X >= 640 && r.Y >= 360) s.Resolution = r;
        s.Vsync = Bool(file, "graphics", "vsync", s.Vsync);
        int cap = Int(file, "graphics", "fps_cap", s.FpsCap);
        if (Array.IndexOf(FpsCaps, cap) >= 0) s.FpsCap = cap;
        s.RenderScale = Math.Clamp(Float(file, "graphics", "render_scale", s.RenderScale), MinScale, 1f);
        s.Fov = Math.Clamp(Float(file, "graphics", "fov", s.Fov), MinFov, MaxFov);
        s.Shadows = Enum.TryParse(Str(file, "graphics", "shadows"), true, out ShadowLevel sh) ? sh : s.Shadows;
        s.Aa = Enum.TryParse(Str(file, "graphics", "aa"), true, out AntiAliasing aa) && Enum.IsDefined(aa) ? aa : s.Aa;
        s.GroundDetail = Math.Clamp(Int(file, "graphics", "ground_detail", s.GroundDetail), MinGround, MaxGround);
        s.DetailDistance = Math.Clamp(Float(file, "graphics", "detail_distance", s.DetailDistance), DetailReach.Default, DetailReach.Most);
        s.TreeDistance = Math.Clamp(Float(file, "graphics", "tree_distance", s.TreeDistance), DetailReach.LeastTrees, DetailReach.Most);
        s.ShadowDistance = Math.Clamp(Float(file, "graphics", "shadow_distance", s.ShadowDistance), SunShadows.DefaultReach, SunShadows.MostReach);
        s.SpawnDistance = Math.Clamp(Float(file, "simulation", "spawn_distance", s.SpawnDistance), SpawnDefault, SpawnMost);
        s.Stocked = Bool(file, "building", "stocked", s.Stocked);
        s.StockedSurvival = Bool(file, "building", "stocked_survival", s.StockedSurvival);
        foreach (string key in AudioSettings.Volumes) s.Audio.Set(key, Float(file, "audio", key, s.Audio.Get(key)));
        s.Audio.SoundDirection = Bool(file, "audio", AudioSettings.Direction, s.Audio.SoundDirection);
        s.Gamma = Math.Clamp(Float(file, "graphics", "gamma", s.Gamma), MinGamma, MaxGamma);
        s.MarkersInWorld = !string.Equals(Str(file, "graphics", "markers"), "compass", StringComparison.OrdinalIgnoreCase);
        s.Sensitivity = Math.Clamp(Float(file, "mouse", "sensitivity", s.Sensitivity), MinSense, MaxSense);
        s.InvertY = Bool(file, "mouse", "invert_y", s.InvertY);
        s.FlightSensitivity = Math.Clamp(Float(file, "mouse", "flight_sensitivity", s.FlightSensitivity), MinSense, MaxSense);
        s.InvertFlightY = Bool(file, "mouse", "invert_flight_y", s.InvertFlightY);
        if (file.HasSection("keys"))
            foreach (string id in file.GetSectionKeys("keys")) s.Keys.Restore(id, Str(file, "keys", id));
        return s;
    }

    public void Save(string path)
    {
        if (path == null) return;
        var file = new ConfigFile();
        file.SetValue("graphics", "window", Window.ToString().ToLowerInvariant());
        file.SetValue("graphics", "resolution", Resolution);
        file.SetValue("graphics", "vsync", Vsync);
        file.SetValue("graphics", "fps_cap", FpsCap);
        file.SetValue("graphics", "render_scale", RenderScale);
        file.SetValue("graphics", "fov", Fov);
        file.SetValue("graphics", "shadows", Shadows.ToString().ToLowerInvariant());
        file.SetValue("graphics", "aa", Aa.ToString().ToLowerInvariant());
        file.SetValue("graphics", "ground_detail", GroundDetail);
        file.SetValue("graphics", "detail_distance", DetailDistance);
        file.SetValue("graphics", "tree_distance", TreeDistance);
        file.SetValue("simulation", "spawn_distance", SpawnDistance);
        file.SetValue("building", "stocked", Stocked);
        file.SetValue("building", "stocked_survival", StockedSurvival);
        foreach (string key in AudioSettings.Volumes) file.SetValue("audio", key, Audio.Get(key));
        file.SetValue("audio", AudioSettings.Direction, Audio.SoundDirection);
        file.SetValue("graphics", "shadow_distance", ShadowDistance);
        file.SetValue("graphics", "gamma", Gamma);
        file.SetValue("graphics", "markers", MarkersInWorld ? "world" : "compass");
        file.SetValue("mouse", "sensitivity", Sensitivity);
        file.SetValue("mouse", "invert_y", InvertY);
        file.SetValue("mouse", "flight_sensitivity", FlightSensitivity);
        file.SetValue("mouse", "invert_flight_y", InvertFlightY);
        foreach (var (id, key) in Keys.Saved) file.SetValue("keys", id, key);
        Error err = file.Save(path);
        if (err != Error.Ok) GD.PushWarning($"Settings not saved to {path}: {err}");
    }

    static string Str(ConfigFile f, string section, string key) => f.GetValue(section, key, "").Obj as string ?? "";
    static bool Bool(ConfigFile f, string section, string key, bool fallback) => f.GetValue(section, key, fallback).Obj is bool b ? b : fallback;
    static int Int(ConfigFile f, string section, string key, int fallback) => f.GetValue(section, key, fallback).Obj switch { long l => (int)l, int i => i, double d => (int)d, _ => fallback };
    static float Float(ConfigFile f, string section, string key, float fallback)
    {
        float v = f.GetValue(section, key, fallback).Obj switch { double d => (float)d, float x => x, long l => l, int i => i, _ => fallback };
        return float.IsFinite(v) ? v : fallback;
    }
}
