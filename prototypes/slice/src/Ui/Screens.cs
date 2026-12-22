using System;
using System.Collections.Generic;
using System.Linq;
using DiegeticUi.Screens;
using DiegeticUi.Theme;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Surface;
using Slice.Vessels;
using Palette = DiegeticUi.Theme.Palette;

namespace Slice.Ui;

/// <summary>A page that redraws only when what it shows has changed (the diegetic UI's rule: idle screens cost nothing).</summary>
public abstract partial class SlicePage : Control, IScreenPage
{
    protected static Palette C => UiTheme.Colors;
    string _shown = "";

    /// <summary>A short text that changes whenever the page would look different.</summary>
    protected abstract string Signature();

    public bool Refresh()
    {
        string now = Signature();
        if (now == _shown) return false;
        _shown = now;
        QueueRedraw();
        return true;
    }
}

/// <summary>
/// The cockpit console: a screen in front of the pilot's seat (the diegetic UI's in-world
/// screen) with the vessel's four readable numbers (acceleration per direction, turn rate, top
/// speed, lift margin) and what it is doing right now. It follows whichever seat you are in.
/// </summary>
public partial class CockpitConsole : Node3D
{
    public Game.Game Game;
    public WorldScreen Screen { get; private set; }
    ConsolePage _page;
    Vessel _on;

    public override void _Ready()
    {
        AddToGroup(SurfaceZone.Riders); // (riding a hull, never freed with it)
        Screen = new WorldScreen { Name = "Screen", Pixels = new Vector2I(960, 600), SizeMeters = new Vector2(0.48f, 0.30f), Pickable = false, MovesCamera = false, Bezel = 0.02f };
        AddChild(Screen);
        _page = new ConsolePage { Game = Game };
        Screen.SetContent(_page);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Vessel seated = Game.Survivor?.Seated;
        if (seated != _on)
        {
            _on = seated;
            _page.Vessel = seated;
            if (seated != null)
            {
                Reparent(seated.Drawn, false);
                // Standing on the chair's console, its bezel's back foot on the edge nearest the pilot,
                // turned to face the pilot's eye.
                Vector3 edge = seated.ConsoleEdge.ToGodot();
                Basis face = Basis.LookingAt(seated.Eye.ToGodot() - edge, seated.ChairBasis.Y, useModelFront: true);
                Transform = new Transform3D(face, edge + face.Y * (Screen.SizeMeters.Y / 2f + Screen.Bezel) + face.Z * 0.052f);
            }
            else if (Game.Zone != null) Reparent(Game.Zone, false); // out of the seat: off the hull, in the sleeper's world (the hull may be freed with its own)
            Visible = seated != null;
            Screen.MarkDirty();
        }
    }

    /// <summary>The console's page.</summary>
    public sealed partial class ConsolePage : SlicePage
    {
        public Vessel Vessel;
        public Game.Game Game;

        protected override string Signature()
        {
            if (Vessel?.Stats is not HandlingStats st) return Vessel == null ? "none" : $"pod|{Vessel.Structure.Mode}|{Vessel.ModeWarning}";
            VesselController c = Vessel.Controller;
            return $"{Vessel.Structure.Mode}|{Vessel.ModeWarning}|{st.Mass:F1}|{st.LiftMargin:F0}|{Vessel.Body.Velocity.Length():F0}|{Vessel.Body.Position.Y:F0}|{Vessel.Flight.Top:F0}|{c?.Gear?.Deployed}|{c?.Frozen}|{Vessel.Flight.State.Cruise}|{c?.ConsoleMessage}";
        }

        public override void _Draw()
        {
            float w = Size.X;
            this.Block(new Rect2(Vector2.Zero, Size), C.Glass);
            if (Vessel == null) return;
            HandlingStats st = Vessel.Stats;
            if (st == null || Vessel.Spec?.Thrusters.Count == 0)
            {
                if (Vessel.Structure.Core != null)
                {
                    // A core with nothing to fly on: what it is set to, and what its mode lacks.
                    this.Header(w, Vessel.Name.ToUpperInvariant(), ModeFit.Name(Vessel.Structure.Mode), C.Accent2);
                    this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, 120), Vessel.ModeWarning ?? "ANCHORED · NO FLIGHT", Vessel.ModeWarning == null ? C.Text : C.Warn);
                    this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, 160), "MODE · [TAB] CORE", C.Dim);
                    return;
                }
                this.Header(w, Vessel.Name.ToUpperInvariant(), "BEACON", C.Accent2);
                this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, 120), "DISTRESS BEACON · ON", C.Text);
                this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, 160), "ENGINES · NONE", C.Dim);
                this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, 200), "LOCKER · [E] GREEN LAMP", C.Dim);
                return;
            }
            this.Header(w, Vessel.Name.ToUpperInvariant(), ModeFit.Name(Vessel.Structure.Mode));
            float y = 112;
            void Row(string label, string value, Color colour)
            {
                this.Text(UiTheme.Label, UiTheme.SizeLabel, new Vector2(30, y), label, C.Dim);
                this.Text(UiTheme.Mono, 30, new Vector2(330, y - 2), value, colour);
                y += 46;
            }
            Row("ACCEL F / B", $"{st.Accel(Direction.Forward):F1} / {st.Accel(Direction.Back):F1} m/s²", C.Text);
            Row("ACCEL UP / SIDE", $"{st.Accel(Direction.Up):F1} / {st.Accel(Direction.Right):F1} m/s²", C.Text);
            Row("TURN", $"{st.TurnRate:F0} °/s", C.Text);
            Row("TOP SPEED", $"{Vessel.Flight.Top:F0} m/s", C.Text);
            Row("LIFT MARGIN", $"{st.LiftMargin:+0;-0} kN · {st.SpareLift:F1} t SPARE", st.CanLiftOff ? C.Good : C.Danger);
            Row("MASS", $"{st.Mass:F2} t", C.Text);
            y += 6;
            this.Block(new Rect2(0, y, w, 4), C.Rule);
            y += 18;
            VesselController c = Vessel.Controller;
            // Over the cap you are in space: the HUD's own flight line there.
            string state = c == null ? "" : c.Frozen ? "LANDED" : c.Gear?.Deployed == true ? "GEAR DOWN" : "FLYING";
            string line = Vessel.Zone is Slice.Orbit.OrbitZone ? Game.Spaceflight.FlightLine(Vessel)
                : $"{Vessel.Body.Velocity.Length():F0} m/s   ALT {Vessel.Body.Position.Y:F0} m   {state}{(Vessel.Flight.State.Cruise ? "  CRUISE" : "")}";
            this.Text(UiTheme.Mono, 28, new Vector2(30, y), line, C.Text);
            string message = c?.ConsoleMessageAge < 4f ? c.ConsoleMessage : st.LiftWarning;
            if (!string.IsNullOrEmpty(message)) this.Text(UiTheme.Label, UiTheme.SizeSmall, new Vector2(30, y + 44), message, C.Warn);
        }
    }
}

/// <summary>A text overlay of the numbers behind everything (F3), for testing and tuning.</summary>
public partial class DebugHud : CanvasLayer
{
    public Game.Game Game;
    Label _label;

    public override void _Ready()
    {
        Layer = 2;
        _label = new Label { Position = new Vector2(12, 120), Modulate = new Color(1, 1, 1, 0.9f) };
        _label.AddThemeFontSizeOverride("font_size", 14);
        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        if (!Visible || Game?.Survivor == null) return;
        var z = Game.Zone;
        var b = Game.Survivor.Body;
        var lines = new List<string>
        {
            $"{Engine.GetFramesPerSecond()} fps   {z.Planet.Spec}   {z.Planet.Sky.Summary}",
            $"feet {b.WorldPosition.X:F1} {b.WorldPosition.Y:F1} {b.WorldPosition.Z:F1}   on floor {b.OnFloor}   frame {(b.Frame == null ? "world" : Game.Survivor.Aboard?.Name)}{(b.OnOuterHull ? " (hull)" : "")}",
            $"weather {z.Weather.Sim.Dominant}   wind {z.Weather.Wind2D.Length():F1} m/s   time {z.Sky.TimeOfDay:F3}",
            $"exposure {Game.Suit.Last.Exposure}",
            $"terrain {z.Streamer.MeshedChunks} chunks, {z.Streamer.CollisionBodies} with collision, queue {z.Streamer.Pending}, main thread {z.Streamer.LastFrameMs:F2} ms",
            $"physics step {z.Host.LastStepMs:F2} ms, {z.Physics.Bodies.Count} bodies, creatures {z.Wildlife.Sim?.Creatures.Count}",
        };
        foreach (Vessel v in z.Vessels)
            lines.Add($"{v.Name}: {v.Structure.Count} blocks, {v.Body.Mass:F0} kg, {(v.Controller?.Frozen == true ? "landed" : "flying")} at {v.Body.Position.Y:F0} m, storage {v.Storage.UsedSu:F0} SU");
        _label.Text = string.Join("\n", lines);
    }
}
