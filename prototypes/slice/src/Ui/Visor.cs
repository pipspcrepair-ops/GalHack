using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Theme;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Items;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using SurvivalVitals.Model;
using Slice.Surface;
using Survivor = Slice.Player.Survivor;
using Weather.Model;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>
/// The helmet visor, in the diegetic UI's style (its theme, fonts and glass shader): the sleeper's gauges at the bottom
/// left that flash while they are only a warning and turn red once they cost health (calm, they fade after a few
/// seconds), the temperature at the upper left, the toolbar at the bottom middle, a compass of headings with markers on
/// the things themselves (places, deposits, your vessels), the suit's assistant's lines, what the tool is
/// aimed at, and seated, a flight strip and the structure's gauges at the bottom right. Drawn every frame onto the main canvas.
/// </summary>
public partial class Visor : CanvasLayer
{
    static Palette C => UiTheme.Colors;

    public Game.Game Game;

    Control _hud;
    ShaderMaterial _glass;
    double _time;
    float _vitalsAlpha = 1f, _calm, _harm, _frost;
    readonly List<(string text, Color colour, double until)> _lines = new();
    readonly List<(Vector3 from, Vector3 to, bool hit, double until)> _tracers = new();
    double _threatUntil = -1, _hurtUntil = -1;
    Vector3 _threatFrom;
    readonly List<(string text, double until)> _xp = new();
    double _levelUntil = -1, _hitAt = -9;
    bool _hitKill;
    string _level = "";

    /// <summary>Is this alert flashing right now? (tests read it)</summary>
    public bool Flashing(Alert a) => (Game.Suit?.Last.Warnings & a) != 0;

    public bool ThreatShowing => _time < _threatUntil;
    /// <summary>Whether the visor's edge is reddened on the side a hit came from (tests).</summary>
    public bool HurtShowing => _time < _hurtUntil;

    /// <summary>Tests only: holds the glass's frost and red pulse at these levels (the visor staging view).</summary>
    public (float frost, float harm)? PinnedGlass;

    public override void _Ready()
    {
        Layer = 1;
        _glass = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/visor_glass.gdshader") };
        // No straight reflection streaks: across the sky a straight line reads as a seam.
        _glass.SetShaderParameter(PlanetSurface.Fx.Names.Of("streaks"), 0f);
        var glass = new ColorRect { Name = "Glass", MouseFilter = Control.MouseFilterEnum.Ignore, Material = _glass };
        glass.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(glass);
        _hud = new Control { Name = "Hud", MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _hud.Draw += Draw;
        AddChild(_hud);
    }

    // ---- What the game tells the visor -----------------------------------------------------------

    /// <summary>A line from VESTA, the suit's assistant, at the lower left.</summary>
    public void Say(string text, Color colour)
    {
        _lines.RemoveAll(l => l.text == text);
        _lines.Add((text, colour, _time + 5));
        if (_lines.Count > HudLayout.LinesShown) _lines.RemoveAt(0);
    }

    /// <summary>The local sleeper's experience earned: a short line under the notices at the upper right ("+0.2 XP ore").</summary>
    public void Xp(double amount, string why)
    {
        _xp.Add(($"+{amount:0.##} XP  {why}", _time + 2.2));
        if (_xp.Count > 4) _xp.RemoveAt(0);
    }

    /// <summary>A new level: news in the notices' slot (LEVEL · 4 · +1 PT), never on the suit's lines.</summary>
    public void LevelUp(int level, int points)
    {
        _level = $"{level} · +{points} PT";
        _levelUntil = _time + 4.0;
        Game.Notices?.Post(NoticeKind.Level, "LEVEL", _level);
    }

    /// <summary>How long the reticle's ring shows for a hit, and for a kill.</summary>
    public const double HitSeconds = 0.35, KillSeconds = 0.7;

    /// <summary>The player's hit landed: a ring flashes round the reticle; a kill rings twice, in the danger colour, crossed.</summary>
    public void Hit(bool kill = false)
    {
        // A kill isn't undone by a hit straight after it.
        if (!kill && RingShowing && _hitKill) return;
        _hitAt = _time;
        _hitKill = kill;
    }

    /// <summary>Whether the reticle's confirmation ring shows now, and whether it is a kill's (tests).</summary>
    public bool RingShowing => _time - _hitAt < (_hitKill ? KillSeconds : HitSeconds);
    public bool RingKill => RingShowing && _hitKill;

    public bool LevelUpShowing => _time < _levelUntil;
    /// <summary>The XP line's earnings showing now, oldest first (tests).</summary>
    public IEnumerable<string> XpLines => _xp.Select(x => x.text);

    /// <summary>Something is winding up to attack: the warning, on the side it is coming from.</summary>
    public void Threat(Vector3 from)
    {
        _threatFrom = from;
        _threatUntil = _time + 1.6;
    }

    public void Hurt(Vector3 from)
    {
        _threatFrom = from;
        _hurtUntil = _time + 0.6;
    }

    // ---- Every frame ---------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += delta;
        Suit suit = Game.Suit;
        if (suit != null)
        {
            bool calm = (suit.Last.Warnings & ~Alert.Fall) == Alert.None && !ThreatShowing; // a fall's alert is the suit's own: nothing on the glass
            _calm = calm ? _calm + dt : 0f;
            _vitalsAlpha = Mathf.MoveToward(_vitalsAlpha, _calm > 3f ? 0.25f : 1f, dt * (calm ? 0.8f : 4f));
            _harm = Mathf.MoveToward(_harm, suit.Last.Harm != Alert.None || _time < _hurtUntil ? 1f : 0f, dt * 2f);
            _frost = Mathf.MoveToward(_frost, (suit.Last.Warnings & Alert.Cold) != 0 ? 0.7f : 0f, dt * 0.2f);
        }
        if (PinnedGlass is var (pf, ph)) { _frost = pf; _harm = ph; }
        _glass.SetShaderParameter(PlanetSurface.Fx.Names.Of("harm"), _harm);
        _glass.SetShaderParameter(PlanetSurface.Fx.Names.Of("frost"), _frost);
        _glass.SetShaderParameter(PlanetSurface.Fx.Names.Of("aspect"), _hud.Size.X / Mathf.Max(1, _hud.Size.Y));
        _lines.RemoveAll(l => l.until < _time);
        _tracers.RemoveAll(t => t.until < _time);
        _xp.RemoveAll(x => x.until < _time);
        _hud.QueueRedraw();
    }

    /// <summary>The player's UI scale (1 is the default).</summary>
    public float UiScale = 1f;

    /// <summary>Where what is out there is marked: in the scene on the things themselves (WORLD), or on the compass strip (COMPASS). Option: MARKERS.</summary>
    public bool MarkersInWorld => Game.Settings == null || Game.Settings.MarkersInWorld;

    HudLayout Layout => HudLayout.Compute(_hud.Size, UiScale, !MarkersInWorld);
    float S => Layout.Scale;

    void Draw()
    {
        if (_hud.Size.Y < 100f) return; // headless: no window to draw on
        float s = S;
        Vector2 size = _hud.Size;
        if (Game.Fault != null)
        {
            Banner("PLANET FAILED", Game.Fault.Message, C.Danger);
            return;
        }
        if (Game.Phase == Phase.Generating)
        {
            Banner("GENERATING PLANET", Game.World == null ? "" : $"{Game.World.Name} · seed {Game.World.Seed}", C.Accent);
            return;
        }
        Survivor survivor = Game.Survivor;
        if (survivor == null) return;
        if (Game.Menu.IsOpen) return; // the Tab menu covers the view: the visor waits behind it
        DrawTracers();
        DrawHurtEdge();
        DrawMarkers();
        DrawCompass(survivor);
        DrawTarget();
        DrawLines();
        DrawProgress();
        DrawPeople();
        if (Game.Suit.Dead)
        {
            Banner($"{Game.Suit.Sim.Player.DeathCause?.ToUpperInvariant() ?? "DEAD"}", $"[R] RESPAWN", C.Danger);
            return;
        }
        HudLayout layout = Layout;
        DrawSleeper(layout);
        DrawSurroundings(layout);
        if (survivor.Seated is Vessel v)
        {
            DrawFlight(v);
            DrawAim(v);
            DrawStructure(layout, v);
            DrawBar(layout, v);
        }
        else
        {
            DrawCrosshair();
            DrawHand();
            DrawJetpack(survivor);
        }
    }

    /// <summary>The star picked on the galaxy map, bracketed where it stands in the sky.</summary>
    /// <summary>The jump target, a star or a body of the system (picked on the map or at a holo-table), framed where the sky shows it.</summary>
    void DrawTarget()
    {
        Slice.Orbit.JumpTarget target = Game.Spaceflight.Target;
        if (target == null || Game.Spaceflight.TargetDirection is not Vector3 toward) return;
        Camera3D camera = Game.Camera;
        Vector3 point = camera.GlobalPosition + toward * 1000f;
        if (camera.IsPositionBehind(point)) return;
        float s = S;
        Vector2 at = camera.UnprojectPosition(point), r = new(13f * s, 13f * s);
        _hud.Frame(new Rect2(at - r, r * 2f), C.Holo, 1.5f);
        string name = (target.Body != null ? Slice.Orbit.Charts.Tidy(target.Body.Name) : Game.Spaceflight.Stars.Galaxy.Name(target.Star)).ToUpperInvariant();
        _hud.TextIn(UiTheme.Label, (int)(15 * s), new Rect2(at + new Vector2(18f * s, -10f * s), new Vector2(260f * s, 22f * s)), name, C.Holo, HorizontalAlignment.Left);
    }

    void Banner(string title, string detail, Color colour)
    {
        float s = S;
        Vector2 size = _hud.Size;
        var band = new Rect2(0, size.Y * 0.4f, size.X, 110 * s);
        _hud.Block(band, new Color(C.Glass, 0.8f));
        _hud.Block(new Rect2(0, band.Position.Y, 18 * s, band.Size.Y), colour);
        _hud.TextIn(UiTheme.Display, (int)(40 * s), new Rect2(0, band.Position.Y + 8 * s, size.X, 56 * s), title, colour, HorizontalAlignment.Center);
        _hud.TextIn(UiTheme.Label, (int)(24 * s), new Rect2(0, band.Position.Y + 64 * s, size.X, 36 * s), detail, C.Text, HorizontalAlignment.Center);
    }

    /// <summary>How soon, seconds, a vessel coming down at an unsafe speed must be from the ground for the cockpit to warn of the impact.</summary>
    public const float ImpactSeconds = 4f;

    /// <summary>
    /// The cockpit's impact warning: the pilot of a vessel under way over the ground, coming down faster than it can safely touch
    /// it, within <see cref="ImpactSeconds"/> of it. Only a pilot gets it (seated, flying, not in space and not landed); on foot
    /// there is none.
    /// </summary>
    public bool CockpitImpact(Vessel v, out float seconds)
    {
        seconds = float.PositiveInfinity;
        if (Game.InSpace || v?.Flight == null || v.Controller == null || v.Controller.Frozen || Game.Survivor?.Seated != v) return false;
        return ImpactSoon(-v.Body.WorldVelocity.Y, v.AboveGround, Game.Zone.Physics.Rules.Contacts.SafeSpeed, out seconds);
    }

    /// <summary>Coming down at <paramref name="down"/> m/s, faster than the safe speed, with <paramref name="aboveGround"/> m left: how long, and whether that is within <see cref="ImpactSeconds"/>.</summary>
    public static bool ImpactSoon(float down, float aboveGround, float safeSpeed, out float seconds)
    {
        seconds = float.PositiveInfinity;
        if (down <= safeSpeed) return false;
        seconds = MathF.Max(0f, aboveGround) / down;
        return seconds < ImpactSeconds;
    }

    /// <summary>Whether the cockpit's impact warning is up right now (never on foot).</summary>
    public bool ImpactWarning => Game.Survivor?.Seated is Vessel v && CockpitImpact(v, out _);

    /// <summary>The cockpit warning: the sign of an impact (impact) where the set has one, flashing under the flight line; the word until it does.</summary>
    void DrawCockpitImpact(Vessel v)
    {
        if (!CockpitImpact(v, out _) || Mathf.PosMod((float)_time * 4f, 1f) >= 0.6f) return;
        float s = S;
        Vector2 size = _hud.Size;
        if (Alerts.Specific("impact") && Alerts.Sign("impact") is Texture2D sign)
        {
            float icon = 96 * s;
            _hud.DrawTextureRect(sign, new Rect2(size.X / 2f - icon / 2f, size.Y * 0.6f - icon / 2f, icon, icon), false);
        }
        else _hud.TextIn(UiTheme.Display, (int)(34 * s), new Rect2(0, size.Y * 0.6f, size.X, 50 * s), "IMPACT", C.Danger, HorizontalAlignment.Center);
    }

    /// <summary>
    /// The jetpack's charge: a slim upright bar at the right edge with its name above, no numbers. It
    /// shows while the pack is in use or filling and fades out once it is full and idle; it turns
    /// to the warning colour when nearly empty and to the danger colour while it is spent and recharging.
    /// </summary>
    void DrawJetpack(Survivor survivor)
    {
        WalkController legs = survivor.Legs;
        float share = Math.Clamp(legs.JetpackFuel / Math.Max(0.01f, legs.JetpackFuelMax), 0f, 1f);
        bool busy = legs.JetpackFiring || legs.JetpackSpent || share < 0.995f;
        _jetIdle = busy ? 0f : _jetIdle + (float)GetProcessDeltaTime();
        _jetAlpha = Mathf.MoveToward(_jetAlpha, busy || _jetIdle < 1.2f ? 1f : 0f, (float)GetProcessDeltaTime() * (busy ? 6f : 1.2f));
        if (_jetAlpha <= 0.01f) return;
        float a = _jetAlpha, s = S;
        Rect2 box = Layout.Jet;
        bool low = share < 0.2f || legs.JetpackSpent;
        Color tone = legs.JetpackSpent ? C.Danger : low ? C.Warn : C.Good;
        _hud.TextIn(UiTheme.Label, (int)(15 * s), new Rect2(box.Position, new Vector2(box.Size.X, 20 * s)), "JETPACK", new Color(low ? tone : C.Text, a * 0.9f), HorizontalAlignment.Center);
        float w = 14 * s;
        var bar = new Rect2(box.Position.X + (box.Size.X - w) / 2f, box.Position.Y + 28 * s, w, box.Size.Y - 28 * s);
        _hud.Block(bar, new Color(C.Glass, 0.6f * a));
        float h = bar.Size.Y * share;
        if (h > 0.5f) _hud.Block(new Rect2(bar.Position.X, bar.End.Y - h, w, h), new Color(tone, 0.9f * a));
        _hud.Frame(bar, new Color(tone, 0.55f * a), 1.5f * s);
    }

    float _jetAlpha, _jetIdle;

    /// <summary>A blow landed: the edge of the view reddens on the side it came from, in soft bands, and fades.</summary>
    void DrawHurtEdge()
    {
        if (_time >= _hurtUntil) return;
        float strength = (float)((_hurtUntil - _time) / 0.6);
        Vector3 local = Game.Camera.GlobalBasis.Inverse() * (_threatFrom - Game.Camera.GlobalPosition);
        var dir = new Vector2(local.X, local.Z); // on screen: right is right, ahead is the top edge
        dir = dir.LengthSquared() > 1e-4f ? dir.Normalized() : new Vector2(0f, -1f);
        Vector2 size = _hud.Size;
        float depth = size.Y * 0.16f;
        const int Bands = 7;
        void Edge(float share, Func<float, float, Rect2> band)
        {
            if (share <= 0.05f) return;
            for (int i = 0; i < Bands; i++)
            {
                float from = depth * i / Bands, across = depth / Bands;
                _hud.Block(band(from, across), new Color(C.Danger, 0.5f * strength * share * (1f - i / (float)Bands)));
            }
        }
        Edge(dir.Dot(Vector2.Right), (f, w) => new Rect2(size.X - f - w, 0, w, size.Y));
        Edge(dir.Dot(Vector2.Left), (f, w) => new Rect2(f, 0, w, size.Y));
        Edge(dir.Dot(Vector2.Up), (f, w) => new Rect2(0, f, size.X, w));
        Edge(dir.Dot(Vector2.Down), (f, w) => new Rect2(0, size.Y - f - w, size.X, w));
    }

    // ---- Compass ---------------------------------------------------------------------------------

    /// <summary>How much of a compass item shows at this offset (degrees) from the heading: full inside, fading over the outer 8% of the strip, gone at its end (a letter is under 4 degrees wide, so it fades before it is cut).</summary>
    public static float CompassFade(float off) => Mathf.Clamp((60f - MathF.Abs(off)) / (60f * 0.08f), 0f, 1f);

    /// <summary>The heading as the strip reads it: whole degrees, rounded down, so 359.9 is 359, never 360.</summary>
    public static string HeadingText(float heading) => ((int)heading % 360).ToString("000");

    void DrawCompass(Survivor survivor)
    {
        float s = S;
        Vector2 size = _hud.Size;
        Vector3 look = Game.Spaceflight.Local(survivor.WorldLook()); // in orbit, north stays north
        // Near the Husks it drifts off true (and everything on it with it).
        float heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(look.X, -look.Z)) + Game.CompassDrift, 360f);
        float width = 640 * s, y = 34 * s, cx = size.X / 2;
        _hud.Block(new Rect2(cx - width / 2, y + 22 * s, width, 2 * s), new Color(C.Text, 0.5f));
        for (int d = 0; d < 360; d += 15)
        {
            float off = Mathf.Wrap(d - heading, -180f, 180f);
            float fade = CompassFade(off);
            if (fade <= 0f) continue;
            float x = cx + off / 60f * width / 2;
            bool major = d % 90 == 0;
            _hud.Block(new Rect2(x - s, y + (major ? 8 : 14) * s, 2 * s, (major ? 14 : 8) * s), new Color(C.Text, 0.7f * fade));
            if (major)
                _hud.TextIn(UiTheme.Display, (int)(16 * s), new Rect2(x - 20 * s, y - 14 * s, 40 * s, 20 * s), d switch { 0 => "N", 90 => "E", 180 => "S", _ => "W" }, new Color(C.Text, fade), HorizontalAlignment.Center);
        }
        _hud.Text(UiTheme.Mono, (int)(16 * s), new Vector2(cx - 18 * s, y + 28 * s), Garbled(HeadingText(heading), Game.WrongShown), C.Text);
        // WORLD markers: what is out there is marked where it is (DrawMarkers). COMPASS: marked on the strip, as it was.
        if (MarkersInWorld) return;
        Vector3 feet = survivor.WorldFeet;
        var labels = new List<(float x, int row)>();
        void Mark(Vector3 at, string tag, Color colour, float alpha)
        {
            colour = new Color(colour, alpha);
            Vector3 to = Game.Spaceflight.Local(at - feet);
            float bearing = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(to.X, -to.Z)), 360f);
            float off = Mathf.Clamp(Mathf.Wrap(bearing - heading, -180f, 180f), -60f, 60f);
            float x = cx + off / 60f * width / 2;
            float d = new Vector2(to.X, to.Z).Length();
            _hud.Block(new Rect2(x - 5 * s, y + 4 * s, 10 * s, 10 * s), colour);
            // The first row whose neighbourhood is free, so labels at the same bearing stack.
            int row = 0;
            while (labels.Exists(l => l.row == row && MathF.Abs(l.x - x) < 170 * s)) row++;
            if (row >= HudLayout.CompassRows) return; // the mark stays; its label would crowd the view
            labels.Add((x, row));
            _hud.TextIn(UiTheme.Label, (int)(13 * s), new Rect2(x - 110 * s, y + (44 + row * 16) * s, 220 * s, 16 * s), $"{(tag.Length > 20 ? tag[..19] + ".." : tag)} {d:F0}m", colour, HorizontalAlignment.Center);
        }
        foreach (Marker m in Markers()) Mark(m.At, m.Tag, m.Colour, m.Alpha);
    }

    /// <summary>A readout as the wrongness has it: now and then, the more the stronger it is, one digit comes up as another for a moment.</summary>
    string Garbled(string text, float wrong)
    {
        if (wrong < 0.05f || text.Length == 0) return text;
        int beat = (int)(_time * 9.0);
        var roll = new Rng(Hash.Of((ulong)beat, (ulong)text.Length));
        if (roll.Float() > wrong * 0.22) return text;
        char[] c = text.ToCharArray();
        int at = c.Length - 1; // the last digit only, so it still reads as a heading
        if (char.IsDigit(c[at])) c[at] = (char)('0' + (c[at] - '0' + 3 + roll.Below(6)) % 10);
        return new string(c);
    }

    /// <summary>One marker: its label, the point it marks in the world, its colour, how strongly it shows, and its kind (its icon).</summary>
    public readonly record struct Marker(string Tag, Vector3 At, Color Colour, float Alpha, string Kind);

    /// <summary>
    /// What is marked in the world (owner, 17 Nov): your structures (the bunker among them) and your bag, your own
    /// map marks, always; and a scan's results for as long as they last (ores by name, places by their icon, cores
    /// through the walls). Places and deposits you've found are not marked otherwise (the map shows them).
    /// </summary>
    public List<Marker> Markers()
    {
        var marks = new List<Marker>();
        Survivor survivor = Game.Survivor;
        if (survivor == null) return marks;
        Vector3 feet = survivor.WorldFeet;
        Vector3 Ground(Vector3 at, float lift)
        {
            float g = survivor.Zone.Grounds.Natural(at.X, at.Z);
            return float.IsFinite(g) ? new Vector3(at.X, g + lift, at.Z) : at;
        }
        // Your own: your structures, the bunker among them, each at its core (owner, 17 Nov: "we should always show the bag, our structures and the bunker if it's in the world we're on"; 16 Dec: the bunker is a core of ours like any other).
        foreach (StructureMarks.Mark m in StructureMarks.Of(Game.Zone))
            if (survivor.Aboard != m.Vessel || m.Vessel.IsBase) marks.Add(new(m.Name.ToUpperInvariant(), m.At, C.Good, 1f, m.Vessel.IsBase ? "base" : "vessel"));
        // Every bag of theirs (labelled with them) until it is emptied: whatever a sleeper drops follows the death bag's rule (DESIGN.md 705).
        foreach (Slice.Items.Lootable l in Game.Zone.Loot.All)
            if (l.Kind == Slice.Items.LootKind.Bag && l.Owner == Game.Local) marks.Add(new("BAG", l.WorldPosition, C.Danger, 1f, "bag"));
        // Your map marks on the body you're on.
        if (!Game.InOrbit && Game.Zone.Planet != null)
            foreach (Slice.Orbit.ChartMark m in Game.SleepersFaction.Charts.OfKind("mark", Game.Worlds.WorldKeyOf(Game.Zone)))
                marks.Add(new(m.Label.ToUpperInvariant(), Ground(Game.Zone.Planet.NearestCopy(new Vector3((float)m.X, feet.Y, (float)m.Z), feet), 2f), C.Danger, 1f, "mark"));
        // The scan's marks: an ore by name, a place by its icon and distance alone.
        foreach (Game.Game.Ping p in Game.Pings)
            marks.Add(p.Place == null ? new(p.Label.ToUpperInvariant(), p.At, C.Holo, Game.PingAlpha(p), "ping") : new("", Ground(p.At, PlaceLift), C.Accent, Game.PingAlpha(p), p.Place));
        // The handheld scanner's cores, through the walls: the visor draws over everything, so a marker on a core shows wherever it lies.
        foreach (var c in Game.CoresInRange(survivor.WorldEye())) marks.Add(new("", c.At, C.Accent2, c.Alpha, "core"));
        return marks;
    }

    /// <summary>How high over the ground a place's marker stands, m: over its roofs, on the place itself.</summary>
    public const float PlaceLift = 8f;

    // ---- Lines, warnings, aim -------------------------------------------------------------------

    void DrawLines()
    {
        HudLayout layout = Layout;
        float s = layout.Scale;
        float y = layout.Lines.End.Y - _lines.Count * 26 * s;
        foreach (var (text, colour, until) in _lines)
        {
            float a = (float)Math.Clamp(until - _time, 0, 1);
            _hud.Text(UiTheme.Label, (int)(19 * s), new Vector2(layout.Lines.Position.X, y), HudLayout.Fit(UiTheme.Label, (int)(19 * s), text, layout.Lines.Size.X), new Color(colour, a));
            y += 26 * s;
        }
    }

    /// <summary>The XP line: each earning a moment under the notices' slot, right-aligned, fading (a new level is news in the slot: <see cref="LevelUp"/>).</summary>
    void DrawProgress()
    {
        HudLayout layout = Layout;
        float s = layout.Scale, y = layout.Notices.End.Y + 6 * s;
        foreach (var (text, until) in _xp)
        {
            float a = (float)Math.Clamp(until - _time, 0, 1);
            _hud.TextIn(UiTheme.Label, (int)(17 * s), new Rect2(layout.Notices.Position.X, y, layout.Notices.Size.X, 22 * s), text, new Color(C.Accent2, a), HorizontalAlignment.Right);
            y += 22 * s;
        }
    }

    void DrawCrosshair()
    {
        float s = S;
        Vector2 c = _hud.Size / 2;
        _hud.DrawCircle(c, 3 * s, new Color(C.Text, 0.85f));
        DrawHitRing(c, s);
        // Only a prompt for what is in reach and usable (E or F), the ore the tool is on, or the
        // build tool's verdict: never where you are.
        string label = Game.UsePrompt();
        if (string.IsNullOrEmpty(label)) label = Game.Builder.Projecting ? Game.Builder.Verdict : Game.Pack.Hand switch
        {
            HandKind.Tool => Game.Tool.TargetLabel,
            HandKind.Plater or HandKind.Painter => Game.Builder.Verdict,
            HandKind.Block or HandKind.Core or HandKind.Device or HandKind.Blueprint => Game.Builder.Verdict,
            HandKind.Consumable => "[LMB] USE",
            HandKind.Vehicle => "[LMB] SET DOWN",
            HandKind.Scanner => Game.ScanWait > 0 ? $"{Game.ScanWait:F0}" : "[LMB] PING",
            HandKind.Weapon => WeaponLabel(),
            _ => "",
        };
        if (!string.IsNullOrEmpty(label))
        {
            Rect2 box = PromptBox(_hud.Size, UiScale, label);
            // (What is being placed or painted may stand before anything, or be any colour itself, so its label has a ground of its own.)
            if (NamedBox(_hud.Size) != null) _hud.Block(box.GrowIndividual(6 * s, 2 * s, 6 * s, 2 * s), new Color(C.Glass, 0.8f));
            _hud.TextIn(UiTheme.Label, (int)(18 * s), new Rect2(0, box.Position.Y, _hud.Size.X, 24 * s), label, C.Text, HorizontalAlignment.Center);
        }
        if (BlockHealth() is string hp)
            _hud.TextIn(UiTheme.Label, (int)(16 * s), new Rect2(0, c.Y - 34 * s, _hud.Size.X, 20 * s), hp, C.Text, HorizontalAlignment.Center);
    }

    /// <summary>In a vessel, the aim cursor where its picked guns' shots land (<see cref="StructureBar.AimPoint"/>): a ring with a dot, the hit ring round it.</summary>
    void DrawAim(Vessel v)
    {
        Camera3D cam = Game.Camera;
        if (v.Bar.AimPoint(Game.Arms) is not Vector3 point || cam.IsPositionBehind(point)) return;
        float s = S;
        Vector2 c = cam.UnprojectPosition(point);
        _hud.DrawArc(c, 11f * s, 0f, MathF.Tau, 32, new Color(C.Text, 0.85f), 1.5f * s, true);
        _hud.DrawCircle(c, 2f * s, new Color(C.Text, 0.85f));
        DrawHitRing(c, s);
    }

    /// <summary>The block the Sleeper tool is on: its hit points over its most, shown just above the reticle; null when it's on none.</summary>
    public string BlockHealth() =>
        Game.Pack.Hand == HandKind.Tool && !Game.Builder.Projecting && Game.Tool.BlockHealth is (float hp, float max) ? $"{MathF.Ceiling(hp):F0} / {max:F0}" : null;

    /// <summary>The hit ring's radius, and a kill's second thin ring's, in UI units (times the HUD scale: 8.4 and 10.8 px at 1080p).</summary>
    public const float RingRadius = 7f, KillRadius = 9f;

    /// <summary>The outermost ring's radius in pixels on a screen this size (tests).</summary>
    public static float RingPixels(Vector2 screen, bool kill) => (kill ? KillRadius : RingRadius) * HudLayout.Compute(screen).Scale;

    /// <summary>
    /// The confirmation when the player's hit lands: a small, tight ring hugging the reticle that
    /// fades; a kill is the same ring in the danger colour with a second thin ring just outside it.
    /// </summary>
    void DrawHitRing(Vector2 c, float s)
    {
        if (!RingShowing) return;
        float life = (float)((_time - _hitAt) / (_hitKill ? KillSeconds : HitSeconds));
        var tone = new Color(_hitKill ? C.Danger : C.Text, 1f - life * life);
        _hud.DrawArc(c, RingRadius * s, 0f, MathF.Tau, 32, tone, 1.6f * s, true);
        if (_hitKill) _hud.DrawArc(c, KillRadius * s, 0f, MathF.Tau, 32, tone, 1f * s, true);
    }

    /// <summary>Under the crosshair with a weapon in hand: reloading, out of ammo, or the charge stage reached.</summary>
    string WeaponLabel()
    {
        GalHack.Arms.Gun gun = Game.Local.Guns.InHand;
        if (gun == null) return "";
        if (gun.Reloading) return "RELOADING";
        if (gun.Loaded == 0) return gun.Reserve > 0 ? "RELOAD" : "NO AMMO";
        if (gun.Charging) return gun.Stage == 0 ? "CHARGING" : $"STAGE {gun.Stage}";
        return "";
    }

    /// <summary>What the toolbar's slot shows: a label, a count, whether it is empty or out, and a food's freshness (-1 for none).</summary>
    (string label, string count, bool empty, int fresh) SlotText(int i)
    {
        var items = Game.Zone.Data.Items;
        Slice.Items.PlayerInventory pack = Game.Pack;
        if (pack.ShowRemote)
        {
            if (pack.Remote[i] is not RemoteSlot rs) return ("", "", true, -1);
            string id = rs.ItemId;
            if (id == null) return ("", "", true, -1);
            int n = rs.Count;
            return (items.Item(id).ShortName, $"{n}", n == 0 || !pack.RemoteReady(i), n > 0 ? Slots.Freshness(items.Item(id), rs.Source) : -1);
        }
        Slice.Items.Slot slot = pack.Grid[i];
        if (slot.Block != null) return (items.TryGet(slot.Block, out var d) ? d.ShortName : slot.Block, "FREE", false, -1);
        if (slot.Item == null) return ("", "", true, -1);
        return (items.Item(slot.Item).ShortName, slot.Count > 1 ? $"{slot.Count}" : "", false, Slots.Freshness(items.Item(slot.Item), pack.Grid.Storage));
    }

    /// <summary>The selected item's line: name, mode or shape, count and source.</summary>
    public string ItemLine()
    {
        Slice.Items.PlayerInventory pack = Game.Pack;
        if (Game.ToolHint is string hint) return hint;
        var items = Game.Zone.Data.Items;
        string bar = pack.OnRemoteBar ? $"REMOTE · {pack.HandRemote?.Origin.ToUpperInvariant()} · " : "";
        if (pack.OnRemoteBar && !pack.HandUsable) return $"{bar}OUT OF RANGE";
        HandKind hand = Game.Builder.Projecting ? HandKind.Blueprint : pack.Hand;
        switch (hand)
        {
            case HandKind.Tool:
                string toolName = Game.Zone.Data.Rules.Tool.TierOf(pack.HandItem).Name.ToUpperInvariant();
                return Game.Tool.Mode == ToolMode.Repair ? $"{toolName} · REPAIR" : $"{toolName} · GATHER";
            case HandKind.Plater:
                return $"{items.Item(pack.HandItem).Name.ToUpperInvariant()} · {Game.Builder.PlateOf(Game.Builder.Plating).Name}";
            case HandKind.Painter:
                return $"{items.Item(pack.HandItem).Name.ToUpperInvariant()} · {Slice.Construction.BuildTool.Named(Game.Builder.Coat)}";
            case HandKind.Vehicle:
                return $"HOVER BIKE, {Slice.Vehicles.BikeModel.Styles.First(s => s.Id == Game.Builder.BikeStyle).Name}";
            case HandKind.Weapon when Game.Zone.Data.Arms.OfItem(pack.HandItem) is GalHack.Arms.WeaponDef w:
                // The gun's name and mode, then what's in it and what's left to load.
                GalHack.Arms.Gun held = Game.Local.Guns.InHand?.Base == w ? Game.Local.Guns.InHand : null;
                string mode = held != null && held.Def.Mode.Length > 0 ? $" · {held.Def.Mode}" : "";
                string ammo = items.TryGet((held?.Def ?? w).Ammo, out var ammoItem) ? ammoItem.ShortName : "";
                string count = held == null ? "" : w.Ammo == w.Item ? $" · {pack[w.Item]} LEFT" : $" · {held.Loaded}/{held.Def.Magazine} · {held.Reserve} {ammo}";
                return $"{bar}{w.Name.ToUpperInvariant()}{mode}{count}";
            case HandKind.Block when pack.HandItem is string id && items.TryGet(id, out var item):
                string shape = item.Family == GalHack.Items.BlockFamily.Armour ? $", {Game.Builder.Shape.Name}" : item.IsUniversalDeco ? $", {Game.Builder.CurrentDeco()?.Name ?? "no piece"}" : "";
                string where = Game.Mode == GalHack.Items.GameMode.Creative ? "FREE"
                    : pack.OnRemoteBar ? $"{pack.HandRemote?.Origin.ToUpperInvariant()} {pack.HandSource.Count(id)}"
                    : $"STACK {pack.InHand.Count}{(pack.Linked != null && pack.Linked.Count(id) > 0 ? $" · {pack.LinkedName.ToUpperInvariant()} {pack.Linked.Count(id)}" : "")}";
                return $"{bar}{item.Name}{shape} · {where}";
            case HandKind.Core: return $"{bar}{items.Item(pack.HandItem).Name}";
            case HandKind.Device: return $"{bar}{items.Item(pack.HandItem).Name}";
            case HandKind.Blueprint: return Game.Builder.Underway != null ? $"{Game.Builder.Underway.Name} · {(Game.Builder.AtCargo ? Game.Builder.Loading.Left : Game.Builder.Remaining.Count)} LEFT" : $"BLUEPRINT · {(Game.Builder.Plan?.Name ?? "Skiff").ToUpperInvariant()}";
            case HandKind.Consumable: return $"{bar}{items.Item(pack.HandItem).Name}";
            default: return pack.HandItem != null && items.TryGet(pack.HandItem, out var other) ? $"{bar}{other.Name}" : bar;
        }
    }

    /// <summary>The quiet line under the toolbar: level and game mode only. No key hints (owner, 16 Nov: the keys are in the controls settings).</summary>
    public string HintLine() => $"LVL {Game.Progress.Level}{(Game.Mode == GalHack.Items.GameMode.Creative ? "   CREATIVE · FREE BUILD" : "")}";

    /// <summary>The toolbar, the selected item's line, the key hints and, with the deco block in hand, the gallery.</summary>
    void DrawHand()
    {
        HudLayout layout = Layout;
        float s = layout.Scale;
        float cell = HudLayout.Cell * s, gap = HudLayout.CellGap * s;
        Slice.Items.PlayerInventory pack = Game.Pack;
        bool remote = pack.ShowRemote;
        var items = Game.Zone.Data.Items;
        for (int i = 0; i < Slice.Items.PlayerInventory.ToolbarSlots; i++)
        {
            bool on = pack.Selected == i && (pack.Bar == (remote ? BarSource.Remote : BarSource.Personal));
            var box = new Rect2(layout.Toolbar.Position + new Vector2(i * (cell + gap), 0), new Vector2(cell, cell));
            var (label, count, empty, fresh) = SlotText(i);
            // A remote slot is tinted, carries a pip in its core's colour, and greys out of reach.
            RemoteSlot rs = remote ? pack.Remote[i] : null;
            bool out_ = rs != null && !pack.RemoteReady(i);
            _hud.Block(box, new Color(on ? (remote ? C.Holo : C.Accent) : remote ? C.Holo.Darkened(0.55f) : C.Glass, on ? 0.9f : 0.55f));
            if (remote && !on) _hud.Frame(box, new Color(C.Holo, 0.6f), 1.5f * s);
            string iconId = remote ? rs?.ItemId : pack.Grid[i].Block ?? pack.Grid[i].Item;
            Texture2D icon = iconId == null ? null : ItemIcons.Shared.Get(iconId);
            Color ink = on ? C.Glass : empty || out_ ? C.Dim : C.Text;
            if (icon != null)
            {
                float side = cell - 14 * s;
                _hud.DrawTextureRect(icon, new Rect2(box.Position + new Vector2((cell - side) / 2, 2 * s), new Vector2(side, side)), false, new Color(1, 1, 1, out_ || empty ? 0.4f : 1f));
                _hud.TextIn(UiTheme.Label, (int)(9 * s), new Rect2(box.Position + new Vector2(1, cell - 14 * s), new Vector2(cell - 2, 13 * s)), HudLayout.Fit(UiTheme.Label, (int)(9 * s), label, cell - 3), ink, HorizontalAlignment.Center);
                if (count.Length > 0) _hud.TextIn(UiTheme.Mono, (int)(12 * s), new Rect2(box.Position + new Vector2(2, 2), new Vector2(cell - 5, 16 * s)), count, on ? C.Glass : out_ ? C.Dim : C.Accent2, HorizontalAlignment.Right);
                if (fresh >= 0) _hud.TextIn(UiTheme.Mono, (int)(10 * s), new Rect2(box.Position + new Vector2(2, cell - 27 * s), new Vector2(cell - 5, 13 * s)), $"{fresh}", on ? C.Glass : out_ ? C.Dim : Slots.FreshTone(fresh), HorizontalAlignment.Right);
            }
            else
            {
                _hud.TextIn(UiTheme.Label, (int)(11 * s), new Rect2(box.Position + new Vector2(2, 14 * s), new Vector2(cell - 4, 16 * s)), label, ink, HorizontalAlignment.Center);
                if (count.Length > 0) _hud.TextIn(UiTheme.Mono, (int)(12 * s), new Rect2(box.Position + new Vector2(2, cell - 18 * s), new Vector2(cell - 5, 16 * s)), count, on ? C.Glass : out_ ? C.Dim : C.Accent2, HorizontalAlignment.Right);
                if (fresh >= 0) _hud.TextIn(UiTheme.Mono, (int)(10 * s), new Rect2(box.Position + new Vector2(4, cell - 18 * s), new Vector2(cell - 5, 16 * s)), $"{fresh}", on ? C.Glass : out_ ? C.Dim : Slots.FreshTone(fresh), HorizontalAlignment.Left);
            }
            _hud.Text(UiTheme.Mono, (int)(11 * s), box.Position + new Vector2(3, 1), $"{i + 1}", on ? C.Glass : C.Dim);
            if (rs != null)
            {
                _hud.Block(new Rect2(box.Position + new Vector2(3 * s, cell - 10 * s), new Vector2(8 * s, 8 * s)), out_ ? new Color(YouSection.PipOf(pack.ColourOf(rs.Source)), 0.4f) : YouSection.PipOf(pack.ColourOf(rs.Source)));
                if (out_) _hud.TextIn(UiTheme.Label, (int)(10 * s), new Rect2(box.Position + new Vector2(0, cell * 0.38f), new Vector2(cell, 12 * s)), "OUT", C.Danger, HorizontalAlignment.Center);
            }
        }
        // Which bar this is: a label and the tint, at the toolbar's left.
        _hud.TextIn(UiTheme.Display, (int)(13 * s), layout.BarName, remote ? "REMOTE" : "BAG", remote ? C.Holo : C.Dim, HorizontalAlignment.Right);
        int itemSize = (int)(16 * s), hintSize = (int)(13 * s);
        _hud.TextIn(UiTheme.Label, itemSize, layout.ItemLine, HudLayout.Fit(UiTheme.Label, itemSize, ItemLine(), layout.ItemLine.Size.X), C.Text, HorizontalAlignment.Center);
        _hud.TextIn(UiTheme.Label, hintSize, layout.Hints, HudLayout.Fit(UiTheme.Label, hintSize, HintLine(), layout.Hints.Size.X), C.Dim, HorizontalAlignment.Center);
        if (pack.Hand == HandKind.Block && pack.HandItem == GalHack.Items.DecoCatalogue.UniversalItem) DrawGallery(layout);
    }

    /// <summary>
    /// The deco gallery, above the toolbar: the pieces on offer as small
    /// 3D icons with their names, the chosen one lit (the wheel steps through them), and the theme
    /// they are filtered to at the left (G changes it).
    /// </summary>
    void DrawGallery(HudLayout layout)
    {
        float s = layout.Scale;
        var builder = Game.Builder;
        var choices = builder.DecoChoices();
        var cur = builder.CurrentDeco();
        Rect2 r = layout.Gallery;
        var chip = new Rect2(r.Position, new Vector2(92 * s, r.Size.Y));
        string theme = builder.DecoTheme == null ? "ALL THEMES" : Slice.Places.Decor.Shared.Catalogue.Set(builder.DecoTheme).Name.ToUpperInvariant();
        _hud.Block(chip, new Color(C.Holo, 0.85f));
        _hud.TextIn(UiTheme.Label, (int)(10 * s), new Rect2(chip.Position + new Vector2(2, 3 * s), new Vector2(chip.Size.X - 4, 14 * s)), "THEME", C.Glass, HorizontalAlignment.Center);
        _hud.TextIn(UiTheme.Display, (int)(12 * s), new Rect2(chip.Position + new Vector2(2, 20 * s), new Vector2(chip.Size.X - 4, r.Size.Y - 22 * s)), HudLayout.Fit(UiTheme.Display, (int)(12 * s), theme, chip.Size.X - 6), C.Glass, HorizontalAlignment.Center);
        if (cur == null)
        {
            _hud.TextIn(UiTheme.Label, (int)(12 * s), new Rect2(r.Position.X + 98 * s, r.Position.Y, r.Size.X - 98 * s, r.Size.Y), "NONE UNLOCKED", C.Dim, HorizontalAlignment.Center);
            return;
        }
        float cw = 46 * s, gap = 3 * s;
        int fit = Math.Max(1, (int)((r.Size.X - 98 * s) / (cw + gap)));
        int at = Math.Max(0, choices.FindIndex(p => p.Id == cur.Id));
        int start = Math.Clamp(at - fit / 2, 0, Math.Max(0, choices.Count - fit));
        for (int i = 0; i < fit && start + i < choices.Count; i++)
        {
            var p = choices[start + i];
            var box = new Rect2(r.Position + new Vector2(98 * s + i * (cw + gap), 0), new Vector2(cw, r.Size.Y));
            bool on = p.Id == cur.Id;
            _hud.Block(box, new Color(on ? C.Accent2 : C.Glass, on ? 0.92f : 0.55f));
            Texture2D icon = ItemIcons.Shared.GetModel(p.Icon);
            float side = r.Size.Y - 16 * s;
            if (icon != null) _hud.DrawTextureRect(icon, new Rect2(box.Position + new Vector2((cw - side) / 2, 1 * s), new Vector2(side, side)), false);
            _hud.TextIn(UiTheme.Label, (int)(8 * s), new Rect2(box.Position + new Vector2(1, r.Size.Y - 14 * s), new Vector2(cw - 2, 13 * s)),
                HudLayout.Fit(UiTheme.Label, (int)(8 * s), p.Name.ToUpperInvariant(), cw - 3), on ? C.Glass : C.Text, HorizontalAlignment.Center);
        }
        string more = choices.Count > fit ? $"{at + 1}/{choices.Count}" : "";
        if (more.Length > 0) _hud.TextIn(UiTheme.Mono, (int)(10 * s), new Rect2(r.End.X - 60 * s, r.Position.Y - 12 * s, 60 * s, 12 * s), more, C.Dim, HorizontalAlignment.Right);
    }

    // ---- Flying --------------------------------------------------------------------------------

    void DrawFlight(Vessel v)
    {
        float s = S;
        Vector2 size = _hud.Size;
        DrawMode(v);
        DrawCockpitImpact(v);
        if (v.Flight == null || v.Stats == null) return;
        var c = v.Controller;
        string gear = c?.Gear == null ? "NO GEAR" : c.Gear.Deployed ? "GEAR DOWN" : "GEAR UP";
        string line = Game.InOrbit ? Game.Spaceflight.FlightLine(v)
            : $"{v.Body.WorldVelocity.Length():F0} m/s   ALT {v.Body.WorldPosition.Y:F0} m   AGL {v.AboveGround:F0} m   {gear}{(v.Flight.State.Cruise ? "   CRUISE" : "")}";
        // Under the compass, clear of the cockpit console.
        Rect2 flight = Layout.Flight;
        var band = new Rect2(flight.Position, new Vector2(flight.Size.X, 34 * s));
        _hud.Block(band, new Color(C.Glass, 0.6f));
        _hud.TextIn(UiTheme.Mono, (int)(19 * s), band, line, C.Text, HorizontalAlignment.Center);
        string message = c?.ConsoleMessageAge < 4f ? c.ConsoleMessage : v.Unanchored ? "UNANCHORED · ENGINES OFF" : v.ModeWarning ?? v.Stats.LiftWarning;
        if (!string.IsNullOrEmpty(message))
            _hud.TextIn(UiTheme.Label, (int)(20 * s), new Rect2(flight.Position.X, band.End.Y + 8 * s, flight.Size.X, 26 * s), HudLayout.Fit(UiTheme.Label, (int)(20 * s), message, flight.Size.X), C.Warn, HorizontalAlignment.Center);
    }

    /// <summary>
    /// While seated, always: the mode the core is in, as a lit plate with a picture of what it does.
    /// It sits left of the flight line and shows on a base too, where there is no flight line.
    /// </summary>
    void DrawMode(Vessel v)
    {
        float s = S;
        Vector2 size = _hud.Size;
        CoreMode mode = v.Structure.Mode;
        Color tone = mode switch { CoreMode.Base => C.Good, CoreMode.Hover => C.Holo, _ => C.Accent };
        Rect2 box = Layout.Mode;
        _hud.Block(box, new Color(C.Glass, 0.75f));
        _hud.Block(new Rect2(box.Position, new Vector2(5 * s, box.Size.Y)), tone);
        _hud.Frame(box, new Color(tone, 0.8f), 1.5f * s);
        Vector2 at = box.Position + new Vector2(30 * s, box.Size.Y / 2);
        DrawModeGlyph(mode, at, tone, s);
        _hud.TextIn(UiTheme.Label, (int)(17 * s), new Rect2(box.Position + new Vector2(54 * s, 0), new Vector2(box.Size.X - 58 * s, box.Size.Y)), ModeFit.Name(mode), tone, HorizontalAlignment.Left);
    }

    /// <summary>A little picture of the mode: a hull on hover lines, an anchored block, a craft climbing.</summary>
    void DrawModeGlyph(CoreMode mode, Vector2 at, Color tone, float s)
    {
        void Line(float x0, float y0, float x1, float y1) => _hud.DrawLine(at + new Vector2(x0, y0) * s, at + new Vector2(x1, y1) * s, tone, 2.2f * s);
        switch (mode)
        {
            case CoreMode.Hover:
                Line(-11, -6, 11, -6);
                Line(-11, -6, -7, -1);
                Line(11, -6, 7, -1);
                Line(-7, -1, 7, -1);
                Line(-10, 3, -4, 3);
                Line(4, 3, 10, 3);
                Line(-6, 8, 6, 8);
                break;
            case CoreMode.Base:
                Line(-8, -8, 8, -8);
                Line(-8, -8, -8, 3);
                Line(8, -8, 8, 3);
                Line(-12, 3, 12, 3);
                Line(-8, 3, -11, 9);
                Line(0, 3, 0, 9);
                Line(8, 3, 11, 9);
                break;
            default:
                Line(0, -9, -9, 8);
                Line(0, -9, 9, 8);
                Line(-9, 8, 0, 3);
                Line(9, 8, 0, 3);
                break;
        }
    }

    void DrawTracers()
    {
        Camera3D cam = Game.Camera;
        foreach (var (from, to, hit, _) in _tracers)
        {
            if (cam.IsPositionBehind(from) || cam.IsPositionBehind(to)) continue;
            _hud.DrawLine(cam.UnprojectPosition(from), cam.UnprojectPosition(to), hit ? C.Accent2 : C.Holo, 3 * S);
        }
    }
}
